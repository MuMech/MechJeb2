/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The press flash timing, the hold-repeat timer and the button model (item 37, buttons).</summary>
    public class ButtonModelTests
    {
        // ---- PressFlash ----

        [Fact]
        public void AFlashIsIdleUntilItBegins()
        {
            var f = new PressFlash();
            Assert.False(f.Active);
            Assert.True(f.Begin(10f));
            Assert.True(f.Active);
        }

        [Fact]
        public void ARetriggerRestartsTheTimeAndSaysItWasRunning()
        {
            var f = new PressFlash();
            f.Begin(10f);
            Assert.False(f.Begin(10.2f));
            // 0.3 s after the second start the flash still runs (it would be over 0.3 s after the first, at 10.35)
            Assert.True(f.Step(10.5f) >= 0);
        }

        [Fact]
        public void TheWeightOfTheBaseColourIsTheEasedTime()
        {
            var f = new PressFlash();
            f.Begin(2f);
            Assert.Equal(0f, f.Step(2f));
            float t = 0.175f / PressFlash.Duration;
            Assert.Equal(t * t, f.Step(2.175f), 5);
        }

        [Fact]
        public void TheFlashEndsAtItsDurationAndStaysEnded()
        {
            var f = new PressFlash();
            f.Begin(1f);
            Assert.True(f.Step(1f + PressFlash.Duration * 0.99f) >= 0);
            Assert.Equal(-1f, f.Step(1f + PressFlash.Duration));
            Assert.False(f.Active);
        }

        [Fact]
        public void EndStopsAFlashAtOnce()
        {
            var f = new PressFlash();
            f.Begin(1f);
            f.End();
            Assert.False(f.Active);
            Assert.True(f.Begin(5f));
        }

        // ---- HoldRepeat ----

        [Fact]
        public void APressRunsTheActionAtOnceAndTheFirstRepeatComesAnIntervalLater()
        {
            int runs = 0;
            var h = new HoldRepeat(() => runs++);
            h.Begin(10f, ChangeSource.Pointer);
            Assert.Equal(1, runs);
            Assert.True(h.Held);
            Assert.False(h.Due(10f + HoldRepeat.Interval - 0.01f));
            Assert.True(h.Due(10f + HoldRepeat.Interval));
        }

        [Fact]
        public void ARepeatIsScheduledAnIntervalAfterItsOwnTimeNotAfterTheLastDueTime()
        {
            int runs = 0;
            var h = new HoldRepeat(() => runs++);
            h.Begin(0f, ChangeSource.Pointer);
            h.Repeat(0.5f, true);
            Assert.Equal(2, runs);
            Assert.False(h.Due(0.69f));
            Assert.True(h.Due(0.7f));
        }

        [Fact]
        public void ARepeatRunsUnderThePressesSource()
        {
            ChangeSource seen = ChangeSource.Program, first = ChangeSource.Program;
            int n = 0;
            var h = new HoldRepeat(() =>
            {
                if (n++ == 0) first = CommitPath.Resolve(ChangeSource.Pointer);
                else seen = CommitPath.Resolve(ChangeSource.Pointer);
            });
            using (CommitPath.As(ChangeSource.Agent))
                h.Begin(0f, CommitPath.Resolve(ChangeSource.Pointer));
            h.Repeat(1f, true);
            Assert.Equal(ChangeSource.Agent, h.Source);
            Assert.Equal(ChangeSource.Agent, seen);
            Assert.Equal(ChangeSource.Agent, first);
        }

        [Fact]
        public void TheFirstActionRunsInTheCallersOwnScope()
        {
            ChangeSource first = ChangeSource.Program;
            var h = new HoldRepeat(() => first = CommitPath.Resolve(ChangeSource.Pointer));
            h.Begin(0f, ChangeSource.Agent);
            Assert.Equal(ChangeSource.Pointer, first);
        }

        [Fact]
        public void AButtonThatTurnedOffEndsTheHoldInsteadOfRepeating()
        {
            int runs = 0;
            var h = new HoldRepeat(() => runs++);
            h.Begin(0f, ChangeSource.Pointer);
            h.Repeat(1f, false);
            Assert.False(h.Held);
            Assert.Equal(1, runs);
            Assert.False(h.Due(5f));
        }

        [Fact]
        public void NothingIsDueWhenNothingIsHeld()
        {
            var h = new HoldRepeat(() => { });
            Assert.False(h.Due(1000f));
            h.Begin(0f, ChangeSource.Pointer);
            h.Release();
            Assert.False(h.Due(1000f));
            h.Release();
        }

        [Fact]
        public void ANewPressEndsTheHoldBeforeItAndStartsTheRunCountAgain()
        {
            int changes = 0;
            var h = new HoldRepeat(() => { });
            h.Changed += () => changes++;
            h.Begin(0f, ChangeSource.Pointer);
            h.Repeat(1f, true);
            h.Begin(2f, ChangeSource.Pointer);
            // began, ended, began
            Assert.Equal(3, changes);
            Assert.Equal(1, h.Runs);
        }

        // ---- ButtonModel ----

        [Fact]
        public void AClickReportsItsSourceThenRunsTheAction()
        {
            var order = new List<string>();
            var m = new ButtonModel(() => order.Add("action"));
            m.Pressed += s => order.Add("pressed " + s);
            m.Activate(ChangeSource.Agent);
            Assert.Equal(new[] { "pressed Agent", "action" }, order);
            Assert.Equal(ChangeSource.Agent, m.LastSource);
        }

        [Fact]
        public void APressIntentOfADisabledButtonDoesNothing()
        {
            int n = 0;
            bool on = false;
            var m = new ButtonModel(() => n++, () => on);
            Assert.False(m.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(0, n);
            on = true;
            Assert.True(m.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(1, n);
        }

        [Fact]
        public void APressIntentRunsTheActionUnderItsSource()
        {
            ChangeSource seen = ChangeSource.Program;
            // the factories' actions resolve the pointer's source through the commit path, as KodeWindow.Pointer does
            var m = new ButtonModel(() => seen = CommitPath.Resolve(ChangeSource.Pointer));
            Assert.True(m.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(ChangeSource.Agent, seen);
            Assert.Equal(0, CommitPath.OpenScopes);
        }

        [Fact]
        public void APressIntentOfARepeatButtonRunsItsHoldsActionOnceInItsGroup()
        {
            var order = new List<string>();
            var path = new CommitPath("Window", () => 0);
            CommitTarget t = path.Target("Value", () => 0, _ => { });
            var hold = new HoldRepeat(() => order.Add("action " + CommitPath.Resolve(ChangeSource.Pointer) + (t.Grouping ? " in its group" : ""))) { Group = t };
            var m = new ButtonModel(() => order.Add("click"));
            m.AttachHold(hold);
            m.Pressed += s => order.Add("pressed " + s);
            int parts = 0;
            m.PartsChanged += () => parts++;
            Assert.True(m.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(new[] { "pressed Agent", "action Agent in its group" }, order);
            Assert.Equal(1, hold.Runs);
            Assert.False(hold.Held);
            Assert.False(t.Grouping);
            Assert.Equal(ChangeSource.Agent, m.LastSource);
            Assert.Equal(2, parts); // held, then released
            Assert.Equal(0, CommitPath.OpenScopes);
        }

        [Fact]
        public void APressIntentOfARepeatButtonEndsItsHoldWhenTheActionThrows()
        {
            var path = new CommitPath("Window", () => 0);
            CommitTarget t = path.Target("Value", () => 0, _ => { });
            var hold = new HoldRepeat(() => throw new InvalidOperationException("no vessel")) { Group = t };
            var m = new ButtonModel(null);
            m.AttachHold(hold);
            Assert.Throws<InvalidOperationException>(() => m.Press(0, 0, ChangeSource.Agent));
            Assert.False(hold.Held);
            Assert.False(t.Grouping);
            Assert.Equal(0, CommitPath.OpenScopes);
        }

        [Fact]
        public void APressIntentOfARepeatButtonHeldByThePlayerIsRefusedAndTheHoldGoesOn()
        {
            int runs = 0;
            var hold = new HoldRepeat(() => runs++);
            var m = new ButtonModel(null);
            m.AttachHold(hold);
            hold.Begin(1f, ChangeSource.Pointer);
            Assert.False(m.Press(0, 0, ChangeSource.Agent));
            Assert.True(hold.Held);
            Assert.Equal(1, runs);
            Assert.Equal(ChangeSource.Pointer, hold.Source);
        }

        [Fact]
        public void APressOnAPartTheButtonDoesNotHaveDoesNothing()
        {
            int n = 0;
            var m = new ButtonModel(() => n++);
            Assert.False(m.Press(1, 0, ChangeSource.Agent));
            Assert.False(m.Press(0, 1, ChangeSource.Agent));
            Assert.Equal(0, n);
        }

        [Fact]
        public void ASelectedRowIsOnAndSelectingTwiceChangesNothing()
        {
            var m = new ButtonModel(null) { Label = "Row" };
            int moved = 0, drawn = 0;
            m.PartsChanged += () => moved++;
            m.SelectedChanged += _ => drawn++;
            Assert.True(m.SetSelected(true));
            Assert.False(m.SetSelected(true));
            Assert.Equal(PartFlags.On, m.Flags(0, 0));
            Assert.Equal(1, moved);
            Assert.Equal(1, drawn);
            Assert.True(m.SetSelected(false));
            Assert.Equal(PartFlags.None, m.Flags(0, 0));
        }

        [Fact]
        public void ARepeatButtonIsPressedWhileItsHoldRuns()
        {
            var m = new ButtonModel(() => { }) { Label = "+" };
            var h = new HoldRepeat(() => { });
            m.AttachHold(h);
            int moved = 0;
            m.PartsChanged += () => moved++;
            h.Begin(0f, ChangeSource.Pointer);
            Assert.Equal(PartFlags.Pressed, m.Flags(0, 0));
            h.Release();
            Assert.Equal(PartFlags.None, m.Flags(0, 0));
            Assert.Equal(2, moved);
        }

        [Fact]
        public void ADisabledButtonDescribesDisabledAndItsLabelFollowsItsText()
        {
            string text = "Create";
            bool on = false;
            var m = new ButtonModel(null, () => on, () => text);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Equal("button|Button|Create|Disabled", parts[0].Name + "|" + parts[0].Role + "|" + parts[0].Label + "|" + parts[0].Flags);
            text = "Replace";
            on = true;
            parts.Clear();
            m.Describe(parts);
            Assert.Equal("Replace", parts[0].Label);
            Assert.Equal(PartFlags.None, parts[0].Flags);
        }

        [Fact]
        public void TheControlIsNamedByItsShownTextLikeItsPart()
        {
            string text = "Delete";
            var m = new ButtonModel(null, null, () => text) { Label = "Row" };
            Assert.Equal("Delete", m.Label);
            Assert.Equal("Delete", m.LabelOf(0, 0));
            Assert.Empty(Patterns.Check(m));
            text = "Remove";
            Assert.Equal("Remove", m.Label);
        }

        [Fact]
        public void AButtonWhoseTextIsEmptyOrNullIsNamedByTheLabelSet()
        {
            string text = "";
            var m = new ButtonModel(null, null, () => text) { Label = "Empty row" };
            Assert.Equal("Empty row", m.Label);
            Assert.Equal("Empty row", m.LabelOf(0, 0));
            text = null;
            Assert.Equal("Empty row", m.Label);
            Assert.Empty(Patterns.Check(m));
        }

        [Fact]
        public void AButtonWithNoTextAndNoLabelSetHasNoLabel()
        {
            var m = new ButtonModel(null, null, () => "");
            Assert.Null(m.Label);
            Assert.Null(m.LabelOf(0, 0));
            Assert.Contains("the control has no label", Patterns.Check(m));
        }

        [Fact]
        public void TheTimersAndTheFlagsAllocateNothingPerCall()
        {
            var f = new PressFlash();
            var h = new HoldRepeat(() => { });
            // built with the enabled and text functions a view gives, so the delegate calls are measured too
            string shown = "Go";
            bool on = true;
            var m = new ButtonModel(null, () => on, () => shown);
            m.AttachHold(h);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                f.Begin(i);
                f.Step(i + 0.1f);
                h.Due(i);
                m.Flags(0, 0);
                m.LabelOf(0, 0);
                if (!m.Enabled) throw new System.InvalidOperationException();
            }
            Assert.Equal(before, System.GC.GetAllocatedBytesForCurrentThread());
        }
    }
}
