/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// KodeKit's chip (a <see cref="ToggleModel"/> of kind Chip), selection grid and arrow selector (a <see cref="ChoiceModel"/> with
    /// <see cref="ChoiceModel.Step"/>), and what a host sees of them through <see cref="ControlInfo"/> and <see cref="ControlActions"/>.
    /// </summary>
    public class ChoicesTests
    {
        private sealed class Host
        {
            public readonly CommitPath   Path    = new CommitPath("Window", () => 0);
            public readonly List<Commit> Settled = new List<Commit>();

            public Host() => Path.Settled += Settled.Add;
        }

        // ---- the chip ----

        [Fact]
        public void AChipFlipsThroughTheSetterOnceWithItsSource()
        {
            bool on      = false;
            var  sources = new List<ChangeSource>();
            var  chip    = new ToggleModel(ToggleKind.Chip, () => on, (v, s) =>
            {
                on = v;
                sources.Add(s);
            });
            Assert.True(chip.Flip(ChangeSource.Pointer));
            Assert.True(on);
            Assert.True(chip.On);
            chip.Press(0, 0, ChangeSource.Agent);
            Assert.False(on);
            AssertionExtensions.EqualSequence(new[] { ChangeSource.Pointer, ChangeSource.Agent }, sources);
        }

        [Fact]
        public void AChipIsOneButtonThatIsOnWhileOn()
        {
            bool on   = true;
            var  chip = new ToggleModel(ToggleKind.Chip, () => on, (v, s) => on = v) { Label = "Altitude" };
            Assert.Empty(Patterns.Check(chip));
            var parts = new List<PartDescription>();
            chip.Describe(parts);
            Assert.Single(parts);
            Assert.Equal(PartRole.Button, parts[0].Role);
            Assert.Equal("chip", parts[0].Name);
            Assert.True(parts[0].Has(PartFlags.On));
            on = false;
            chip.Sync();
            parts.Clear();
            chip.Describe(parts);
            Assert.False(parts[0].Has(PartFlags.On));
        }

        [Fact]
        public void AChipsPartsChangeWhenItsValueChangesInTheProgram()
        {
            bool on      = false;
            var  chip    = new ToggleModel(ToggleKind.Chip, () => on, (v, s) => on = v);
            int  changed = 0;
            chip.PartsChanged += () => changed++;
            on = true;
            chip.Sync();
            Assert.Equal(1, changed);
        }

        [Fact]
        public void AChipIsListedToAHostAsAChipWithFlipAndSet()
        {
            var  h = new Host();
            bool v = false;
            CommitTarget<bool> t = h.Path.Target("Chip", () => v, x => v = x, "Stages");
            t.Model = new ToggleModel(ToggleKind.Chip, () => v, t.Set) { Label = "Stages" };
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("chip", c.Kind);
            Assert.Equal("chip", ControlInfo.KindOf(t));
            Assert.Equal("Stages", c.Label);
            Assert.Equal("false", c.Value);
            Assert.Null(c.Items);
            Assert.Equal(new[] { "flip", "set" }, c.Actions);
        }

        [Fact]
        public void AnAgentsFlipAndSetOnAChipAreOneCommitEachAsTheAgent()
        {
            var  h = new Host();
            bool v = false;
            CommitTarget<bool> t = h.Path.Target("Chip", () => v, x => v = x, "Stages");
            t.Model = new ToggleModel(ToggleKind.Chip, () => v, t.Set) { Label = "Stages" };
            Assert.Null(ControlActions.Run(t, "flip", null));
            Assert.True(v);
            Assert.Single(h.Settled);
            Assert.Equal(ChangeSource.Agent, h.Settled[0].Source);
            Assert.Null(ControlActions.Run(t, "set", new[] { "true" }));
            Assert.Single(h.Settled);
            Assert.Null(ControlActions.Run(t, "set", new[] { "false" }));
            Assert.False(v);
            Assert.Equal(2, h.Settled.Count);
            Assert.Contains("no action \"select\"", ControlActions.Run(t, "select", new[] { "#1" }));
        }

        // ---- the arrow selector ----

        private static (ChoiceModel c, Func<int> n, List<int> sets, Ref v) Arrow(int count, int value)
        {
            var r    = new Ref { V = value };
            var cnt  = new Ref { V = count };
            var sets = new List<int>();
            var c = new ChoiceModel(() => cnt.V, () => r.V, (i, s) =>
            {
                r.V = i;
                sets.Add(i);
            });
            return (c, () => cnt.V, sets, r);
        }

        private sealed class Ref
        {
            public int V;
        }

        [Fact]
        public void AStepMovesByOneAndWrapsAtBothEnds()
        {
            (ChoiceModel c, Func<int> _, List<int> sets, Ref v) = Arrow(3, 2);
            Assert.True(c.Step(1, true, ChangeSource.Pointer));
            Assert.Equal(0, v.V);
            Assert.True(c.Step(-1, true, ChangeSource.Pointer));
            Assert.Equal(2, v.V);
            Assert.True(c.Step(-1, true, ChangeSource.Pointer));
            Assert.Equal(1, v.V);
            AssertionExtensions.EqualSequence(new[] { 0, 2, 1 }, sets);
        }

        [Fact]
        public void AStepWithoutWrapStopsAtTheEndAndStillCallsTheSetter()
        {
            (ChoiceModel c, Func<int> _, List<int> sets, Ref v) = Arrow(3, 2);
            Assert.True(c.Step(1, false, ChangeSource.Pointer));
            Assert.Equal(2, v.V);
            AssertionExtensions.EqualSequence(new[] { 2 }, sets);
        }

        [Fact]
        public void AStepStartsFromTheValueClampedIntoTheEntries()
        {
            (ChoiceModel c, Func<int> _, _, Ref v) = Arrow(3, 9);
            c.Step(1, true, ChangeSource.Pointer);
            Assert.Equal(0, v.V); // 9 counts as the last entry, 2, so one step on wraps to 0
            v.V = -4;
            c.Step(-1, true, ChangeSource.Pointer);
            Assert.Equal(2, v.V); // -4 counts as the first entry, so one step back wraps to the last
        }

        [Fact]
        public void AOneEntryListStepsOntoItselfAndStillCallsTheSetter()
        {
            (ChoiceModel c, Func<int> _, List<int> sets, _) = Arrow(1, 0);
            Assert.True(c.Step(1, true, ChangeSource.Pointer));
            Assert.True(c.Step(-1, true, ChangeSource.Pointer));
            AssertionExtensions.EqualSequence(new[] { 0, 0 }, sets);
        }

        [Fact]
        public void AStepOverNoEntriesCallsNothing()
        {
            (ChoiceModel c, _, List<int> sets, _) = Arrow(0, 0);
            Assert.False(c.Step(1, true, ChangeSource.Pointer));
            Assert.Empty(sets);
        }

        [Fact]
        public void AStepIsRefusedWhileDisabledOrWhenAllowRefuses()
        {
            (ChoiceModel c, _, List<int> sets, _) = Arrow(3, 0);
            c.Allow = (i, s) => false;
            Assert.False(c.Step(1, true, ChangeSource.Agent));
            c.Allow = null;
            c.EnabledWhen = () => false;
            Assert.False(c.Step(1, true, ChangeSource.Agent));
            Assert.Empty(sets);
        }

        [Fact]
        public void AStepIsRecordedWithTheReasonStepAndTheSourceItWasGiven()
        {
            (ChoiceModel c, _, _, _) = Arrow(3, 0);
            c.Step(1, true, ChangeSource.Agent);
            Assert.Equal(ChangeSource.Agent, c.LastSource);
            Assert.Equal(ChangeReason.Step, c.LastReason);
            // a press on an entry is still an item press
            c.Select(0, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.ItemPress, c.LastReason);
        }

        [Fact]
        public void AStepHidesTheKeysCursorAsAPressDoes()
        {
            (ChoiceModel c, _, _, _) = Arrow(3, 0);
            c.Key(ChoiceModel.ItemSlot, 0, PartKey.Right, ChangeSource.Keyboard);
            Assert.True(c.CursorShown);
            c.Step(1, true, ChangeSource.Pointer);
            Assert.False(c.CursorShown);
        }

        [Fact]
        public void TheEntryCountFollowsTheFunctionItWasMadeWith()
        {
            (ChoiceModel c, Func<int> _, _, Ref v) = Arrow(3, 2);
            Assert.Equal(3, c.Count);
            Assert.Equal(2, c.Shown);
            c.Select(1, ChangeSource.Pointer);
            Assert.Equal(1, v.V);
            Assert.Equal(1, c.Shown);
            // made with a function, a value that is no entry selects nothing
            var past = new ChoiceModel(() => 1, () => 1, (i, s) => { });
            Assert.Equal(-1, past.Shown);
        }

        [Fact]
        public void ACountThatChangesChangesThePartsAndTheEntriesTheShownOneIsFoundIn()
        {
            int n = 3;
            int at = 2;
            var c = new ChoiceModel(() => n, () => at, (i, s) => at = i) { Label = "Node" };
            int version = c.PartsVersion;
            n = 2;
            c.Sync();
            Assert.NotEqual(version, c.PartsVersion);
            Assert.Equal(2, c.Count);
            Assert.Equal(-1, c.Shown);
            Assert.Equal(2, c.ItemCount(ChoiceModel.ItemSlot));
            n = -5;
            Assert.Equal(0, c.Count);
        }

        [Fact]
        public void AHighlightPastAShrunkListIsResetEvenWhenTheShownEntryDidNotChange()
        {
            int n  = 5;
            int at = 9; // outside the entries: nothing shown
            var c  = new ChoiceModel(() => n, () => at, (i, s) => at = i) { Allow = (i, s) => false };
            c.Key(PartKey.Right, ChangeSource.Keyboard); // the highlight moves though the pick is refused
            Assert.Equal(1, c.Highlight);
            int version = c.PartsVersion;
            n = 1;
            c.Sync();
            Assert.Equal(-1, c.Shown);
            Assert.Equal(-1, c.Highlight);
            Assert.NotEqual(version, c.PartsVersion);
        }

        [Fact]
        public void AnArrowSelectorsEntriesAreNamedByTheirNumberAndPassThePatternChecks()
        {
            int at = 2;
            var c  = new ChoiceModel(() => 3, () => at, (i, s) => at = i) { Label = "Node", ItemLabel = i => "#" + i };
            Assert.Empty(Patterns.Check(c));
            Assert.Equal("#0", c.LabelOf(ChoiceModel.ItemSlot, 0));
            Assert.Equal("#2", c.LabelOf(ChoiceModel.ItemSlot, 2));
            Assert.Null(c.LabelOf(ChoiceModel.ItemSlot, 3));
            var withTexts = new ChoiceModel(3, () => 0, i => { }) { ItemLabels = new[] { "a", "b", "c" }, ItemLabel = i => "#" + i };
            Assert.Equal("b", withTexts.LabelOf(ChoiceModel.ItemSlot, 1)); // the texts win
        }

        [Fact]
        public void AChipAndAGridPressAreCommitsWithTheReasonItemPressAndAStepWithTheReasonStep()
        {
            var h = new Host();
            bool on = false;
            int  at = 0;
            CommitTarget<bool> chip = h.Path.Target("Chip", () => on, x => on = x, "Stages");
            var chipModel = new ToggleModel(ToggleKind.Chip, () => on, chip.Set);
            chip.Model = chipModel;
            CommitTarget<int> grid = h.Path.Target("SelectionGrid", () => at, x => at = x, "Mode");
            var choice = new ChoiceModel(4, () => at, grid.Set);
            grid.Model = choice;
            chipModel.Flip(ChangeSource.Pointer);
            choice.Press(ChoiceModel.ItemSlot, 2, ChangeSource.Pointer);
            choice.Step(1, true, ChangeSource.Pointer);
            Assert.Equal(3, h.Settled.Count);
            foreach (Commit c in h.Settled) Assert.Equal(ChangeSource.Pointer, c.Source);
            Assert.Equal(new[] { ChangeReason.ItemPress, ChangeReason.ItemPress, ChangeReason.Step }, h.Settled.Select(c => c.Reason).ToArray());
        }

        [Fact]
        public void ASyncAStepAndALabelAllocateNothingOnceMade()
        {
            int n = 4, at = 1;
            var c = new ChoiceModel(() => n, () => at, (i, s) => at = i) { Label = "Node", ItemLabel = i => "#" + i };
            c.Sync();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                c.Sync();
                c.Step(i % 2 == 0 ? 1 : -1, true, ChangeSource.Pointer);
                if (c.LabelOf(ChoiceModel.ItemSlot, i % 4) == null) throw new InvalidOperationException();
            }
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void AListThatGrowsGetsItsEntryNamesFromTheSyncThatSeesIt()
        {
            int n = 2;
            var c = new ChoiceModel(() => n, () => 0, (i, s) => { }) { ItemLabel = i => "#" + i };
            n = 5;
            c.Sync();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                if (c.LabelOf(ChoiceModel.ItemSlot, 4) == null) throw new InvalidOperationException();
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void AnEntrysNameIsAskedAgainWhenASyncSeesTheCountChange()
        {
            var nodes = new List<string> { "Burn 1", "Burn 2", "Burn 3" };
            var c = new ChoiceModel(() => nodes.Count, () => 0, (i, s) => { }) { ItemLabel = i => nodes[i] };
            Assert.Equal("Burn 1", c.LabelOf(ChoiceModel.ItemSlot, 0));
            nodes.RemoveAt(0);
            c.Sync();
            Assert.Equal("Burn 2", c.LabelOf(ChoiceModel.ItemSlot, 0));
            Assert.Equal("Burn 3", c.LabelOf(ChoiceModel.ItemSlot, 1));
            Assert.Null(c.LabelOf(ChoiceModel.ItemSlot, 2));
            nodes.Add("Burn 4");
            nodes.Add("Burn 5");
            c.Sync();
            Assert.Equal("Burn 5", c.LabelOf(ChoiceModel.ItemSlot, 3));
        }

        [Fact]
        public void ASetOnAChipActsOnTheLiveValueNotTheLastSyncedOne()
        {
            var h = new Host();
            bool v = true;
            CommitTarget<bool> t = h.Path.Target("Chip", () => v, x => v = x, "Stages");
            var m = new ToggleModel(ToggleKind.Chip, () => v, t.Set) { Label = "Stages" };
            t.Model = m;
            v = false; // changed by the program since the sync: the model still shows On
            Assert.True(m.On);
            Assert.Null(ControlActions.Run(t, "set", new[] { "true" }));
            Assert.True(v);
            Assert.Single(h.Settled);
            Assert.Null(ControlActions.Run(t, "set", new[] { "true" }));
            Assert.Single(h.Settled);
        }

        [Fact]
        public void AFixedCountIsUnchangedByTheNewConstructor()
        {
            var c = new ChoiceModel(3, () => 1, i => { });
            Assert.Equal(3, c.Count);
            Assert.Equal(1, c.Shown);
        }

        // ---- what a host sees of an arrow selector and a selection grid ----

        // the model as the factory of that kind makes it: an arrow selector's lists itself as a cycle, a selection grid's as a grid
        private static (Host h, CommitTarget<int> t, ChoiceModel m, Ref v) ArrowTarget(string kind, int count, int value)
        {
            var h = new Host();
            var v = new Ref { V = value };
            CommitTarget<int> t = h.Path.Target(kind, () => v.V, x => v.V = x, "Node");
            ChoiceListing listing = kind == "ArrowSelector" ? ChoiceListing.Cycle : kind == "SelectionGrid" ? ChoiceListing.Grid : ChoiceListing.Entries;
            var m = new ChoiceModel(count, () => v.V, t.Set) { Label = "Node", Listing = listing };
            t.Model = m;
            return (h, t, m, v);
        }

        [Fact]
        public void AnArrowSelectorIsListedAsACycleWithNoItemsAndTheRawValue()
        {
            (_, CommitTarget<int> t, _, Ref v) = ArrowTarget("ArrowSelector", 3, 7);
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("cycle", c.Kind);
            Assert.Equal("cycle", ControlInfo.KindOf(t));
            Assert.Null(c.Items);
            Assert.Equal("7", c.Value); // the model's value as it is, though it is no entry
            Assert.Equal("Node", c.Label);
            Assert.Equal(new[] { "select", "next", "previous" }, c.Actions);
            v.V = 1;
            Assert.Equal("1", ControlInfo.Of(t).Value);
        }

        [Fact]
        public void ASelectionGridIsListedAsAGridWithNoItems()
        {
            (_, CommitTarget<int> t, ChoiceModel m, _) = ArrowTarget("SelectionGrid", 3, 2);
            m.ItemLabels = new[] { "a", "b", "c" };
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("grid", c.Kind);
            Assert.Equal("grid", ControlInfo.KindOf(t));
            Assert.Null(c.Items);
            Assert.Equal("2", c.Value);
            Assert.Equal(new[] { "select" }, c.Actions);
        }

        [Fact]
        public void ASegmentedOnAChoiceModelIsStillAChoiceWithItsItems()
        {
            (_, CommitTarget<int> t, ChoiceModel m, _) = ArrowTarget("Segmented", 3, 1);
            m.ItemLabels = new[] { "a", "b", "c" };
            ControlInfo c = ControlInfo.Of(t);
            Assert.Equal("choice", c.Kind);
            Assert.Equal(new[] { "a", "b", "c" }, c.Items);
            Assert.Equal("b", c.Value);
        }

        [Fact]
        public void ASelectByIndexOnAnArrowSelectorIsOneAgentCommitAndRefusedPastTheEntries()
        {
            (Host h, CommitTarget<int> t, _, Ref v) = ArrowTarget("ArrowSelector", 3, 0);
            Assert.Null(ControlActions.Run(t, "select", new[] { "#2" }));
            Assert.Equal(2, v.V);
            Assert.Single(h.Settled);
            Assert.Equal(ChangeSource.Agent, h.Settled[0].Source);
            Assert.Contains("3 items", ControlActions.Run(t, "select", new[] { "#99999" }));
            Assert.Equal(2, v.V);
            Assert.Single(h.Settled);
            Assert.Contains("#n", ControlActions.Run(t, "select", new[] { "second" }));
            Assert.Single(h.Settled);
        }

        [Fact]
        public void ASelectOnASelectionGridPicksTheEntryAndChecksTheCount()
        {
            (Host h, CommitTarget<int> t, _, Ref v) = ArrowTarget("SelectionGrid", 4, 0);
            Assert.Null(ControlActions.Run(t, "select", new[] { "#3" }));
            Assert.Equal(3, v.V);
            Assert.Contains("4 items", ControlActions.Run(t, "select", new[] { "#4" }));
            Assert.Single(h.Settled);
        }

        [Fact]
        public void ASelectOfTheEntryAlreadyPickedStillCallsTheSetter()
        {
            (Host h, CommitTarget<int> t, _, _) = ArrowTarget("SelectionGrid", 3, 1);
            Assert.Null(ControlActions.Run(t, "select", new[] { "#1" }));
            Assert.Single(h.Settled);
        }

        [Fact]
        public void ADisabledGridRefusesAnAgentsSelect()
        {
            (Host h, CommitTarget<int> t, ChoiceModel m, Ref v) = ArrowTarget("SelectionGrid", 3, 0);
            m.EnabledWhen = () => false;
            Assert.Equal("the control is disabled", ControlActions.Run(t, "select", new[] { "#2" }));
            Assert.Equal(0, v.V);
            Assert.Empty(h.Settled);
        }
    }
}
