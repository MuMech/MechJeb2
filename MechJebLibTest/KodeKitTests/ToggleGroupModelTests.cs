/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>KodeKit's toggle group (a joined bar or chips), without KSP or Unity.</summary>
    public class ToggleGroupModelTests
    {
        private sealed class Host
        {
            public readonly ToggleGroupModel Model;
            public int Changes;

            public Host(int count = 4, bool multiple = false, bool deselectable = false, bool loop = false, int columns = 0)
            {
                Model = new ToggleGroupModel(count)
                {
                    Multiple = multiple, Deselectable = deselectable, Loop = loop, Columns = columns, Label = "Mode",
                    ItemLabels = Enumerable.Range(0, count).Select(i => "item " + i).ToArray()
                };
                Model.ValueChanged += () => Changes++;
            }

            public int[] On => Model.Selection.Keys.OrderBy(k => k).ToArray();
        }

        // ---- single ----

        [Fact]
        public void ASinglePressTurnsTheItemOn()
        {
            var h = new Host();
            Assert.True(h.Model.Toggle(2, ChangeSource.Pointer));
            Assert.Equal(new[] { 2 }, h.On);
        }

        [Fact]
        public void ASinglePressOnAnotherItemTurnsTheFirstOffInTheSameChange()
        {
            var h = new Host();
            h.Model.Toggle(1, ChangeSource.Pointer);
            h.Changes = 0;
            Assert.True(h.Model.Toggle(3, ChangeSource.Pointer));
            Assert.Equal(new[] { 3 }, h.On);
            Assert.Equal(1, h.Changes);
        }

        [Fact]
        public void ASinglePressOnTheItemThatIsOnChangesNothingWithoutDeselectable()
        {
            var h = new Host();
            h.Model.Toggle(1, ChangeSource.Pointer);
            h.Changes = 0;
            Assert.False(h.Model.Toggle(1, ChangeSource.Pointer));
            Assert.Equal(new[] { 1 }, h.On);
            Assert.Equal(0, h.Changes);
        }

        [Fact]
        public void ADeselectableSinglePressOnTheItemThatIsOnTurnsItOff()
        {
            var h = new Host(deselectable: true);
            h.Model.Toggle(1, ChangeSource.Pointer);
            Assert.True(h.Model.Toggle(1, ChangeSource.Pointer));
            Assert.Empty(h.On);
        }

        // ---- multiple ----

        [Fact]
        public void AMultiplePressTurnsAnItemToTheOtherState()
        {
            var h = new Host(multiple: true);
            h.Model.Toggle(0, ChangeSource.Pointer);
            h.Model.Toggle(2, ChangeSource.Pointer);
            Assert.Equal(new[] { 0, 2 }, h.On);
            h.Model.Toggle(0, ChangeSource.Pointer);
            Assert.Equal(new[] { 2 }, h.On);
        }

        [Fact]
        public void TurningMultipleOffKeepsTheFirstItemThatIsOn()
        {
            var h = new Host(multiple: true);
            h.Model.Toggle(2, ChangeSource.Pointer);
            h.Model.Toggle(0, ChangeSource.Pointer);
            h.Model.Multiple = false;
            Assert.Equal(new[] { 2 }, h.On);
        }

        // ---- set ----

        [Fact]
        public void SetReplacesTheSelectionInOneChange()
        {
            var h = new Host(multiple: true);
            h.Model.Toggle(0, ChangeSource.Pointer);
            h.Changes = 0;
            Assert.True(h.Model.Set(new[] { 1, 3 }, ChangeSource.Agent));
            Assert.Equal(new[] { 1, 3 }, h.On);
            Assert.Equal(1, h.Changes);
            Assert.Equal(ChangeSource.Agent, h.Model.LastSource);
        }

        [Fact]
        public void SetOnASingleGroupKeepsTheFirstKeyThatIsAnItem()
        {
            var h = new Host();
            Assert.True(h.Model.Set(new[] { 9, 2, 1 }, ChangeSource.Program));
            Assert.Equal(new[] { 2 }, h.On);
        }

        [Fact]
        public void SetWithTheSelectionItAlreadyHasChangesNothing()
        {
            var h = new Host(multiple: true);
            h.Model.Set(new[] { 1, 2 }, ChangeSource.Program);
            h.Changes = 0;
            Assert.False(h.Model.Set(new[] { 2, 1 }, ChangeSource.Program));
            Assert.Equal(0, h.Changes);
        }

        [Fact]
        public void ANegativeOrTooLargeItemIsIgnored()
        {
            var h = new Host(multiple: true);
            Assert.False(h.Model.Toggle(-1, ChangeSource.Pointer));
            Assert.False(h.Model.Toggle(4, ChangeSource.Pointer));
            h.Model.Set(new[] { -2, 7 }, ChangeSource.Program);
            Assert.Empty(h.On);
        }

        // ---- source and reason ----

        [Fact]
        public void APressRecordsItsSourceAndTheReasonItemPress()
        {
            var h = new Host();
            h.Model.Toggle(1, ChangeSource.Agent);
            Assert.Equal(ChangeSource.Agent, h.Model.LastSource);
            Assert.Equal(ChangeReason.ItemPress, h.Model.LastReason);
        }

        [Fact]
        public void ASubscriberHearsTheChangeInsideTheReasonScope()
        {
            var path = new CommitPath("W");
            int v = 0;
            CommitTarget<int> target = path.Target("Mirror", () => v, x => v = x);
            var h = new Host();
            h.Model.ValueChanged += () => target.Set(h.Model.Selection.Keys[0], ChangeSource.Keyboard);
            h.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            h.Model.Key(PartKey.Space, ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.Enter, path.Last.Reason);
        }

        [Fact]
        public void AChangeMadeToTheSelectionFromOutsideRaisesValueChanged()
        {
            var h = new Host();
            h.Model.Selection.Set(2, true, ChangeSource.Program);
            Assert.Equal(1, h.Changes);
        }

        [Fact]
        public void AGroupOverASelectionTheHostHoldsShowsIt()
        {
            var set = new SelectionSet<int>(() => 4, i => i);
            set.Set(3, true, ChangeSource.Program);
            var m = new ToggleGroupModel(4, set);
            Assert.True(m.IsOn(3));
            Assert.Same(set, m.Selection);
        }

        // ---- keys ----

        [Fact]
        public void RightMovesTheHighlightWithoutTogglingAnything()
        {
            var h = new Host();
            Assert.True(h.Model.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(1, h.Model.Highlight);
            Assert.Empty(h.On);
        }

        [Fact]
        public void TheHighlightStartsOnTheFirstItemThatIsOn()
        {
            var h = new Host(multiple: true);
            h.Model.Toggle(2, ChangeSource.Pointer);
            h.Model.Selection.Clear(ChangeSource.Program);
            h.Model.Toggle(3, ChangeSource.Pointer);
            var fresh = new ToggleGroupModel(4, h.Model.Selection);
            fresh.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(3, fresh.Highlight);
        }

        [Fact]
        public void SpaceTogglesTheHighlightedItem()
        {
            var h = new Host(multiple: true);
            h.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.True(h.Model.Key(PartKey.Space, ChangeSource.Keyboard));
            Assert.Equal(new[] { 1 }, h.On);
            Assert.Equal(ChangeReason.Enter, h.Model.LastReason);
            Assert.Equal(ChangeSource.Keyboard, h.Model.LastSource);
        }

        [Fact]
        public void EnterTogglesTheHighlightedItem()
        {
            var h = new Host(multiple: true);
            h.Model.Key(PartKey.Left, ChangeSource.Keyboard);
            h.Model.Key(PartKey.Enter, ChangeSource.Keyboard);
            Assert.True(h.Model.IsOn(h.Model.Highlight));
        }

        [Fact]
        public void LeftAtTheFirstItemStaysWithoutLoop()
        {
            var h = new Host();
            Assert.False(h.Model.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(0, h.Model.Highlight);
        }

        [Fact]
        public void LeftAtTheFirstItemWrapsToTheLastWithLoop()
        {
            var h = new Host(loop: true);
            Assert.True(h.Model.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(3, h.Model.Highlight);
        }

        [Fact]
        public void RightAtTheLastItemWrapsToTheFirstWithLoop()
        {
            var h = new Host(loop: true);
            h.Model.Key(PartKey.End, ChangeSource.Keyboard);
            Assert.True(h.Model.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(0, h.Model.Highlight);
        }

        [Fact]
        public void HomeAndEndJumpToTheFirstAndLastItem()
        {
            var h = new Host();
            h.Model.Key(PartKey.End, ChangeSource.Keyboard);
            Assert.Equal(3, h.Model.Highlight);
            h.Model.Key(PartKey.Home, ChangeSource.Keyboard);
            Assert.Equal(0, h.Model.Highlight);
        }

        [Fact]
        public void AGridMovesByRowWithUpAndDownAndNeverWraps()
        {
            var h = new Host(9, columns: 3, loop: true);
            h.Model.Key(PartKey.Home, ChangeSource.Keyboard);
            Assert.True(h.Model.Key(PartKey.Down, ChangeSource.Keyboard));
            Assert.Equal(3, h.Model.Highlight);
            Assert.True(h.Model.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(4, h.Model.Highlight);
            h.Model.Key(PartKey.End, ChangeSource.Keyboard);
            Assert.Equal(5, h.Model.Highlight);
            Assert.False(h.Model.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(5, h.Model.Highlight);
        }

        [Fact]
        public void UpAndDownDoNothingInARow()
        {
            var h = new Host();
            Assert.False(h.Model.Key(PartKey.Down, ChangeSource.Keyboard));
        }

        [Fact]
        public void AnOtherKeyIsNotTaken()
        {
            var h = new Host();
            Assert.False(h.Model.Key(PartKey.Escape, ChangeSource.Keyboard));
            Assert.False(h.Model.Key(PartKey.PageDown, ChangeSource.Keyboard));
        }

        // ---- enabled ----

        [Fact]
        public void ADisabledGroupRefusesPressesAndKeys()
        {
            var h = new Host();
            h.Model.EnabledWhen = () => false;
            Assert.False(h.Model.Toggle(1, ChangeSource.Pointer));
            Assert.False(h.Model.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.False(h.Model.Set(new[] { 1 }, ChangeSource.Agent));
            Assert.Empty(h.On);
        }

        // ---- parts ----

        [Fact]
        public void ItsPartsAreTheGroupAndOneItemPerEntry()
        {
            var h = new Host(3);
            h.Model.Toggle(1, ChangeSource.Pointer);
            var parts = new List<PartDescription>();
            h.Model.Describe(parts);
            Assert.Equal(new[] { "group", "item.0", "item.1", "item.2" }, parts.Select(p => p.Name).ToArray());
            Assert.Equal(PartRole.Group, parts[0].Role);
            Assert.All(parts.Skip(1), p => Assert.Equal(PartRole.Button, p.Role));
            Assert.Equal(PartFlags.On, parts[2].Flags & PartFlags.On);
            Assert.Equal("item 1", parts[2].Label);
        }

        [Fact]
        public void AGroupWithNothingOnPassesThePatternChecks()
        {
            var h = new Host(3, deselectable: true);
            h.Model.Toggle(1, ChangeSource.Pointer);
            h.Model.Toggle(1, ChangeSource.Pointer);
            Assert.Empty(h.On);
            Assert.Empty(Patterns.Check(h.Model));
        }

        [Fact]
        public void TheHighlightedItemCarriesTheHighlightedFlag()
        {
            var h = new Host();
            h.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(PartFlags.Highlighted, h.Model.Flags(ToggleGroupModel.ItemSlot, 1) & PartFlags.Highlighted);
            Assert.Equal(PartFlags.None, h.Model.Flags(ToggleGroupModel.ItemSlot, 0) & PartFlags.Highlighted);
        }

        [Fact]
        public void ADisabledGroupsPartsAreDisabled()
        {
            var h = new Host();
            h.Model.EnabledWhen = () => false;
            Assert.Equal(PartFlags.Disabled, h.Model.Flags(0, 0) & PartFlags.Disabled);
            Assert.Equal(PartFlags.Disabled, h.Model.Flags(ToggleGroupModel.ItemSlot, 2) & PartFlags.Disabled);
        }

        [Fact]
        public void APressOnAnItemPartToggleIt()
        {
            var h = new Host();
            Assert.True(h.Model.Press(ToggleGroupModel.ItemSlot, 2, ChangeSource.Agent));
            Assert.True(h.Model.IsOn(2));
            Assert.False(h.Model.Press(0, 0, ChangeSource.Agent));
        }

        [Fact]
        public void ThePartsVersionMovesWhenAnItemTurnsOn()
        {
            var h = new Host();
            int before = h.Model.PartsVersion;
            h.Model.Toggle(1, ChangeSource.Pointer);
            Assert.NotEqual(before, h.Model.PartsVersion);
        }

        [Fact]
        public void AGridsItemsTakeTheArrowKeysAsWell()
        {
            var h = new Host(9, columns: 3);
            Assert.Contains(PartKey.Down, h.Model.Slot(ToggleGroupModel.ItemSlot).Keys);
            var row = new Host();
            Assert.DoesNotContain(PartKey.Down, row.Model.Slot(ToggleGroupModel.ItemSlot).Keys);
        }

        // ---- allocation ----

        [Fact]
        public void AKeyAndAPressAllocateNothing()
        {
            var h = new Host(9, multiple: true, columns: 3);
            h.Model.Key(PartKey.Home, ChangeSource.Keyboard);
            h.Model.Toggle(0, ChangeSource.Pointer);
            h.Model.Toggle(0, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                h.Model.Key(PartKey.Right, ChangeSource.Keyboard);
                h.Model.Key(PartKey.Down, ChangeSource.Keyboard);
                h.Model.Key(PartKey.Space, ChangeSource.Keyboard);
                h.Model.Key(PartKey.Space, ChangeSource.Keyboard);
                h.Model.Key(PartKey.Left, ChangeSource.Keyboard);
                h.Model.Key(PartKey.Up, ChangeSource.Keyboard);
                h.Model.Toggle(5, ChangeSource.Pointer);
                h.Model.Toggle(5, ChangeSource.Pointer);
            });
        }

        [Fact]
        public void ASinglePressAllocatesNothing()
        {
            var h = new Host(4, deselectable: true);
            h.Model.Toggle(0, ChangeSource.Pointer);
            h.Model.Toggle(1, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                h.Model.Toggle(2, ChangeSource.Pointer);
                h.Model.Toggle(2, ChangeSource.Pointer);
                h.Model.Toggle(3, ChangeSource.Pointer);
            });
        }

        private static int HighlightedItems(ToggleGroupModel g)
        {
            int n = 0;
            for (int i = 0; i < g.Count; i++)
                if ((g.Flags(ToggleGroupModel.ItemSlot, i) & PartFlags.Highlighted) != 0) n++;
            return n;
        }

        [Fact]
        public void AToggleGroupShowsNoCursorUntilAKeyMovesIt()
        {
            var h = new Host(multiple: true);
            h.Model.Sync();
            Assert.Equal(0, HighlightedItems(h.Model));
            h.Model.Set(new[] { 2 }, ChangeSource.Program);
            h.Model.Sync();
            Assert.Equal(0, HighlightedItems(h.Model));
            h.Model.Press(ToggleGroupModel.ItemSlot, 1, ChangeSource.Pointer);
            h.Model.Sync();
            Assert.Equal(0, HighlightedItems(h.Model));
            int version = h.Model.PartsVersion;
            h.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(1, HighlightedItems(h.Model));
            Assert.Equal(PartFlags.Highlighted, h.Model.Flags(ToggleGroupModel.ItemSlot, 2) & PartFlags.Highlighted);
            Assert.True(h.Model.PartsVersion > version);
            version = h.Model.PartsVersion;
            h.Model.Press(ToggleGroupModel.ItemSlot, 2, ChangeSource.Pointer);
            Assert.Equal(0, HighlightedItems(h.Model));
            Assert.True(h.Model.PartsVersion > version);
            h.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(1, HighlightedItems(h.Model));
            h.Model.Set(new[] { 0 }, ChangeSource.Program);
            Assert.Equal(0, HighlightedItems(h.Model));
            h.Model.Key(PartKey.Space, ChangeSource.Keyboard);
            Assert.Equal(1, HighlightedItems(h.Model));
            h.Model.Selection.Set(1, true, ChangeSource.Program); // a change from outside
            Assert.Equal(0, HighlightedItems(h.Model));
        }

        [Fact]
        public void ASyncPlacesNoHighlightAndTheFirstKeyStartsFromTheFirstItemOn()
        {
            var h = new Host();
            h.Model.Selection.Set(2, true, ChangeSource.Program); // from outside: the highlight isn't placed yet
            h.Model.Sync();
            Assert.Equal(-1, h.Model.Highlight);
            h.Model.Key(PartKey.Right, ChangeSource.Keyboard); // the first key starts from the first item that is on
            Assert.Equal(3, h.Model.Highlight);
        }

        [Fact]
        public void OnlyAKeyOfTheModelsShowsTheCursorAlsoAtAnEdge()
        {
            // a row group: Up and Down are not its keys; Left on the first item moves nothing but shows the cursor
            var h = new Host();
            Assert.False(h.Model.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.False(h.Model.Key(PartKey.Escape, ChangeSource.Keyboard));
            Assert.Equal(0, HighlightedItems(h.Model));
            Assert.False(h.Model.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(PartFlags.Highlighted, h.Model.Flags(ToggleGroupModel.ItemSlot, 0) & PartFlags.Highlighted);

            // a choice drawn as a grid: Right on the row's last cell picks nothing but shows the cursor
            int v = 2;
            var c = new ChoiceModel(6, () => v, i => v = i) { Columns = 3 };
            Assert.False(c.Key(PartKey.Escape, ChangeSource.Keyboard));
            Assert.False(c.CursorShown);
            Assert.False(c.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(2, v);
            Assert.Equal(PartFlags.On | PartFlags.Highlighted, c.Flags(ChoiceModel.ItemSlot, 2));
        }
    }
}
