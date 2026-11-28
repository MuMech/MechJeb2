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
    /// <summary>A button that needs a hold (ButtonModel.HoldToConfirm): opt-in, pointer only, runs once at full.</summary>
    public class ButtonHoldToConfirmTests
    {
        private static ButtonModel Hold(out List<string> log, float seconds = 1f, bool enabled = true)
        {
            var l = log = new List<string>();
            var m = new ButtonModel(() => l.Add("ran"), () => enabled) { Label = "Disengage", HoldToConfirm = true, HoldSeconds = seconds };
            m.Pressed += s => l.Add("pressed:" + s);
            return m;
        }

        [Fact]
        public void ItIsOffByDefaultAndAClickStillRunsTheAction()
        {
            var log = new List<string>();
            var m = new ButtonModel(() => log.Add("ran"));
            Assert.False(m.HoldToConfirm);
            Assert.False(m.BeginHold(0, ChangeSource.Pointer));
            Assert.True(m.Press(0, 0, ChangeSource.Pointer));
            m.Activate(ChangeSource.Pointer);
            Assert.Equal(new[] { "ran", "ran" }, log.ToArray());
            Assert.False(m.Tick(100));
        }

        [Fact]
        public void HoldingForTheWholeTimeRunsTheActionOnce()
        {
            ButtonModel m = Hold(out List<string> log);
            Assert.True(m.BeginHold(10, ChangeSource.Pointer));
            Assert.False(m.Tick(10.5));
            Assert.Empty(log);
            Assert.True(m.Tick(11));
            Assert.Equal(new[] { "pressed:Pointer", "ran" }, log.ToArray());
            Assert.False(m.Tick(12));
            Assert.False(m.Tick(13));
            Assert.Equal(2, log.Count);
            Assert.False(m.Holding);
        }

        [Fact]
        public void ProgressFollowsTheTimeHeldFromZeroToJustUnderOne()
        {
            ButtonModel m = Hold(out _, 2f);
            Assert.Equal(0f, m.Progress);
            m.BeginHold(5, ChangeSource.Pointer);
            Assert.Equal(0f, m.Progress);
            m.Tick(5.5);
            Assert.Equal(0.25f, m.Progress, 3);
            m.Tick(6);
            Assert.Equal(0.5f, m.Progress, 3);
            m.Tick(6.9);
            Assert.Equal(0.95f, m.Progress, 3);
        }

        [Fact]
        public void AReleaseBeforeTheEndCancelsWithNoAction()
        {
            ButtonModel m = Hold(out List<string> log);
            m.BeginHold(0, ChangeSource.Pointer);
            m.Tick(0.9);
            Assert.True(m.CancelHold());
            Assert.False(m.Holding);
            Assert.Equal(0f, m.Progress);
            Assert.False(m.Tick(5));
            Assert.Empty(log);
            Assert.False(m.CancelHold());
        }

        [Fact]
        public void AReleaseAfterTheActionRanDoesNothingMore()
        {
            ButtonModel m = Hold(out List<string> log);
            m.BeginHold(0, ChangeSource.Pointer);
            m.Tick(1);
            Assert.False(m.CancelHold());
            Assert.Equal(2, log.Count);
        }

        [Fact]
        public void ATickLongAfterTheEndStillRunsItOnceAndNotTwice()
        {
            ButtonModel m = Hold(out List<string> log, 0.5f);
            m.BeginHold(0, ChangeSource.Pointer);
            Assert.True(m.Tick(100));
            Assert.False(m.Tick(101));
            Assert.Equal(1, log.Count(s => s == "ran"));
        }

        [Fact]
        public void WithATickCapALongFrameCountsOnlyTheCapOfHeldTime()
        {
            ButtonModel m = Hold(out List<string> log, 1f);
            m.MaxTickStep = 0.25;
            m.BeginHold(0, ChangeSource.Pointer);
            m.Tick(0.1);
            // a 3 s hitch: one tick counts a quarter second, the hold is not done
            Assert.False(m.Tick(3.1));
            Assert.True(m.Holding);
            Assert.Equal(0.35f, m.Progress, 3);
            // held on at a frame rate: done once a whole second of frames is counted
            double t = 3.1;
            bool ran = false;
            while (!ran && t < 10) ran = m.Tick(t += 0.05);
            Assert.True(ran);
            Assert.InRange(t, 3.7, 3.85);
            Assert.Equal(1, log.Count(s => s == "ran"));
        }

        [Fact]
        public void AClickDoesNotConfirm()
        {
            ButtonModel m = Hold(out List<string> log);
            m.Activate(ChangeSource.Pointer);
            Assert.Empty(log);
        }

        [Fact]
        public void ThePartsPressIntentDoesNotConfirmForAnySourceButTheAgent()
        {
            ButtonModel m = Hold(out List<string> log);
            foreach (ChangeSource s in System.Enum.GetValues(typeof(ChangeSource)))
                if (s != ChangeSource.Agent)
                    Assert.False(m.Press(0, 0, s));
            m.Activate(ChangeSource.Pointer);
            m.Activate(ChangeSource.Keyboard);
            Assert.Empty(log);
        }

        [Fact]
        public void AnAgentPressOnAHoldToConfirmButtonRunsTheActionAtOnce()
        {
            ButtonModel m = Hold(out List<string> log);
            Assert.True(m.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(new[] { "pressed:Agent", "ran" }, log.ToArray());
            Assert.False(m.Holding);
            log.Clear();
            m.Activate(ChangeSource.Agent);
            Assert.Equal(new[] { "pressed:Agent", "ran" }, log.ToArray());
        }

        [Fact]
        public void AnAgentPressStillNeedsTheButtonToBeEnabled()
        {
            bool enabled = false;
            var log = new List<string>();
            var m = new ButtonModel(() => log.Add("ran"), () => enabled) { HoldToConfirm = true };
            Assert.False(m.Press(0, 0, ChangeSource.Agent));
            Assert.Empty(log);
            enabled = true;
            Assert.True(m.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(new[] { "ran" }, log.ToArray());
        }

        [Fact]
        public void TheHoldPartIsOnWhileAHoldRunsAndOffOtherwise()
        {
            ButtonModel m = Hold(out _);
            Assert.Equal(PartFlags.None, m.Flags(ButtonModel.HoldSlot, 0));
            m.BeginHold(0, ChangeSource.Pointer);
            Assert.Equal(PartFlags.On, m.Flags(ButtonModel.HoldSlot, 0));
            m.CancelHold();
            Assert.Equal(PartFlags.None, m.Flags(ButtonModel.HoldSlot, 0));
            m.BeginHold(0, ChangeSource.Pointer);
            m.Tick(5);
            Assert.Equal(PartFlags.None, m.Flags(ButtonModel.HoldSlot, 0));
        }

        [Fact]
        public void NoKeyRunsItOrStartsAHoldNotEvenEnterOrSpace()
        {
            ButtonModel m = Hold(out List<string> log);
            foreach (PartKey k in System.Enum.GetValues(typeof(PartKey)))
            {
                Assert.False(m.Key(0, 0, k, ChangeSource.Keyboard));
                Assert.False(m.Key(1, 0, k, ChangeSource.Keyboard));
            }
            Assert.False(m.Holding);
            Assert.Empty(log);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.All(parts, p => Assert.Empty(p.Keys));
            Assert.All(parts, p => Assert.False(p.Focusable));
        }

        [Fact]
        public void ADisabledButtonStartsNoHoldAndAHoldEndsWhenItTurnsDisabled()
        {
            bool enabled = false;
            var log = new List<string>();
            var m = new ButtonModel(() => log.Add("ran"), () => enabled) { HoldToConfirm = true };
            Assert.False(m.BeginHold(0, ChangeSource.Pointer));
            enabled = true;
            Assert.True(m.BeginHold(0, ChangeSource.Pointer));
            enabled = false;
            Assert.False(m.Tick(5));
            Assert.False(m.Holding);
            Assert.Empty(log);
        }

        [Fact]
        public void ASecondBeginWhileHeldChangesNothing()
        {
            ButtonModel m = Hold(out _);
            Assert.True(m.BeginHold(0, ChangeSource.Pointer));
            Assert.False(m.BeginHold(0.5, ChangeSource.Pointer));
            m.Tick(0.6);
            Assert.Equal(0.6f, m.Progress, 3);
        }

        [Fact]
        public void TurningTheOptionOffEndsAHoldWithNoAction()
        {
            ButtonModel m = Hold(out List<string> log);
            m.BeginHold(0, ChangeSource.Pointer);
            m.HoldToConfirm = false;
            Assert.False(m.Holding);
            Assert.False(m.Tick(5));
            Assert.Empty(log);
            m.Activate(ChangeSource.Pointer);
            Assert.Equal(new[] { "pressed:Pointer", "ran" }, log.ToArray());
        }

        [Fact]
        public void TheActionRunsUnderThePressesSourceAndAnItemPressReason()
        {
            var ctx = new List<string>();
            var m = new ButtonModel(() =>
            {
                ChangeSource source = CommitPath.Resolve(ChangeSource.Program);
                ctx.Add(source + "/" + CommitPath.ReasonFor(source));
            }) { HoldToConfirm = true, HoldSeconds = 0.2f };
            m.BeginHold(0, ChangeSource.Agent);
            m.Tick(1);
            Assert.Equal(new[] { "Agent/ItemPress" }, ctx.ToArray());
            Assert.Equal(ChangeSource.Agent, m.LastSource);
        }

        [Fact]
        public void ThePartIsPressedWhileHeldAndTheHoldPartIsThereOnlyWithTheOption()
        {
            var plain = new ButtonModel(null) { Label = "Go" };
            Assert.Equal(0, plain.ItemCount(ButtonModel.HoldSlot));
            ButtonModel m = Hold(out _);
            Assert.Equal(1, m.ItemCount(ButtonModel.HoldSlot));
            Assert.False(m.Flags(0, 0).HasFlag(PartFlags.Pressed));
            m.BeginHold(0, ChangeSource.Pointer);
            Assert.True(m.Flags(0, 0).HasFlag(PartFlags.Pressed));
            m.CancelHold();
            Assert.False(m.Flags(0, 0).HasFlag(PartFlags.Pressed));
        }

        [Fact]
        public void ThePartsMoveWhenAHoldStartsAndEnds()
        {
            ButtonModel m = Hold(out _);
            int v = m.PartsVersion;
            m.BeginHold(0, ChangeSource.Pointer);
            Assert.True(m.PartsVersion > v);
            v = m.PartsVersion;
            m.Tick(0.5);
            Assert.Equal(v, m.PartsVersion);
            m.Tick(1);
            Assert.True(m.PartsVersion > v);
        }

        [Fact]
        public void HoldSecondsHasAFloor()
        {
            var m = new ButtonModel(null) { HoldSeconds = 0 };
            Assert.Equal(0.05f, m.HoldSeconds);
        }

        [Fact]
        public void TickAllocatesNothingWhileHeldAndWhileNot()
        {
            ButtonModel m = Hold(out _, 100f);
            m.Tick(0);
            double t = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) m.Tick(t += 0.01);
            });
            m.BeginHold(0, ChangeSource.Pointer);
            m.Tick(0.1);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) m.Tick(t += 0.01);
            });
            m.CancelHold();
        }

        [Fact]
        public void ARepeatButtonAndAListRowKeepTheirBehaviourWithTheOptionOff()
        {
            int n = 0;
            var m = new ButtonModel(() => n++);
            var hold = new HoldRepeat(() => n++);
            m.AttachHold(hold);
            Assert.True(m.Press(0, 0, ChangeSource.Pointer));
            Assert.Equal(1, n);
            var row = new ButtonModel(null);
            Assert.True(row.SetSelected(true));
            Assert.True(row.Flags(0, 0).HasFlag(PartFlags.On));
        }
    }
}
