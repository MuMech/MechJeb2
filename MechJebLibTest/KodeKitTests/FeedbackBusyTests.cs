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
    /// <summary>Busy (the feedback group): a gauge with an unknown value, and a button whose action is pending, both opt-in.</summary>
    public class FeedbackBusyTests
    {
        // ---- the gauge ----

        [Fact]
        public void ANanGaugeIsNotAvailableAndNotBusyByDefault()
        {
            var g = new GaugeModel(() => double.NaN) { Label = "Acceleration" };
            Assert.False(g.NanIsBusy);
            Assert.False(g.Busy);
            Assert.False(g.Available);
            var parts = new List<PartDescription>();
            g.Describe(parts);
            Assert.Equal(PartFlags.Invalid, parts[0].Flags);
        }

        [Fact]
        public void AnUnknownValueIsBusyWhenTheGaugeSaysNanMeansBusy()
        {
            var g = new GaugeModel(() => double.NaN) { Label = "Acceleration", NanIsBusy = true };
            g.Sync();
            Assert.True(g.Busy);
            Assert.False(g.Available);
            Assert.Equal(0, g.Fraction);
        }

        [Fact]
        public void ABusyGaugesPartIsBusyAndNotInvalid()
        {
            var g = new GaugeModel(() => double.NaN) { Label = "Acceleration", NanIsBusy = true };
            var parts = new List<PartDescription>();
            g.Describe(parts);
            Assert.Equal(PartFlags.Busy, parts[0].Flags);
        }

        [Fact]
        public void AnInfiniteValueIsStillNotAvailableNotBusy()
        {
            var g = new GaugeModel(() => double.PositiveInfinity) { NanIsBusy = true };
            Assert.False(g.Busy);
            Assert.False(g.Available);
        }

        [Fact]
        public void TheGaugeStopsBeingBusyWhenAValueArrivesAndSyncSaysSoBothWays()
        {
            double v = double.NaN;
            var g = new GaugeModel(() => v) { NanIsBusy = true };
            Assert.True(g.Busy);
            // the option was set after the first read: the first sync sees busy begin, the next nothing
            Assert.True(g.Sync());
            Assert.False(g.Sync());
            v = 0.5;
            Assert.True(g.Sync());
            Assert.False(g.Busy);
            Assert.True(g.Available);
            v = double.NaN;
            Assert.True(g.Sync());
            Assert.True(g.Busy);
        }

        [Fact]
        public void TurningTheOptionOnOverAValueThatIsAlreadyNanIsAChangeTheNextSyncReports()
        {
            var g = new GaugeModel(() => double.NaN);
            Assert.False(g.Sync());
            g.NanIsBusy = true;
            Assert.True(g.Busy);
            Assert.True(g.Sync());
            Assert.False(g.Sync());
            g.NanIsBusy = false;
            Assert.True(g.Sync());
        }

        [Fact]
        public void ABusyGaugesSentenceSaysItIsWorking()
        {
            var g = new GaugeModel(() => double.NaN) { Label = "Acceleration", NanIsBusy = true };
            Assert.Equal("Acceleration: working", g.Describe());
            Assert.Equal("Acceleration: not available", new GaugeModel(() => double.NaN) { Label = "Acceleration" }.Describe());
        }

        [Fact]
        public void ABusyGaugeIsBusyEvenWithNoScale()
        {
            var g = new GaugeModel(() => double.NaN, () => 1, () => 0) { NanIsBusy = true };
            Assert.False(g.HasScale);
            Assert.True(g.Busy);
        }

        [Fact]
        public void ReadingABusyGaugeAllocatesNothing()
        {
            var g = new GaugeModel(() => double.NaN) { NanIsBusy = true };
            g.Sync();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) g.Sync();
            });
        }

        [Fact]
        public void AGaugeWithANumberIsNotBusyWhateverTheOption()
        {
            var g = new GaugeModel(() => 0.25) { NanIsBusy = true };
            Assert.False(g.Busy);
            Assert.Equal(0.25, g.Fraction);
        }

        // ---- the button ----

        [Fact]
        public void AButtonIsNeverPendingByDefaultAndPressesRun()
        {
            int n = 0;
            var b = new ButtonModel(() => n++) { Label = "Go" };
            Assert.Null(b.Pending);
            Assert.False(b.IsPending);
            Assert.True(b.Press(0, 0, ChangeSource.Pointer));
            b.Activate(ChangeSource.Pointer);
            Assert.Equal(2, n);
            Assert.Equal(PartFlags.None, b.Flags(0, 0));
        }

        [Fact]
        public void APendingButtonRefusesAClickAPressAndShowsBusy()
        {
            int n = 0;
            bool pending = true;
            var b = new ButtonModel(() => n++) { Label = "Go", Pending = () => pending };
            b.Activate(ChangeSource.Pointer);
            Assert.False(b.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(0, n);
            Assert.Equal(PartFlags.Busy, b.Flags(0, 0));
            pending = false;
            Assert.Equal(PartFlags.None, b.Flags(0, 0));
            Assert.True(b.Press(0, 0, ChangeSource.Agent));
            Assert.Equal(1, n);
        }

        [Fact]
        public void APendingButtonDoesNotRaisePressedForARefusedClick()
        {
            var seen = new List<ChangeSource>();
            var b = new ButtonModel(() => { }) { Pending = () => true };
            b.Pressed += seen.Add;
            b.Activate(ChangeSource.Pointer);
            Assert.Empty(seen);
        }

        [Fact]
        public void APendingButtonKeepsItsOtherFlagsBesideBusy()
        {
            var b = new ButtonModel(null, () => false) { Pending = () => true };
            b.SetSelected(true);
            Assert.Equal(PartFlags.On | PartFlags.Disabled | PartFlags.Busy, b.Flags(0, 0));
        }

        [Fact]
        public void APendingButtonRefusesTheStartOfAHoldToConfirm()
        {
            int n = 0;
            bool pending = true;
            var b = new ButtonModel(() => n++) { HoldToConfirm = true, Pending = () => pending };
            Assert.False(b.BeginHold(0, ChangeSource.Pointer));
            Assert.False(b.Holding);
            pending = false;
            Assert.True(b.BeginHold(0, ChangeSource.Pointer));
        }

        [Fact]
        public void AHoldThatIsRunningWhenTheActionTurnsPendingEndsWithNoAction()
        {
            int n = 0;
            bool pending = false;
            var b = new ButtonModel(() => n++) { HoldToConfirm = true, HoldSeconds = 1, Pending = () => pending };
            b.BeginHold(0, ChangeSource.Pointer);
            b.Tick(0.5);
            pending = true;
            Assert.False(b.Tick(2));
            Assert.False(b.Holding);
            Assert.Equal(0, n);
        }

        [Fact]
        public void APendingRepeatButtonRefusesItsPress()
        {
            int n = 0;
            var b = new ButtonModel(null) { Pending = () => true };
            b.AttachHold(new HoldRepeat(() => n++));
            Assert.False(b.Press(0, 0, ChangeSource.Pointer));
            Assert.Equal(0, n);
        }

        [Fact]
        public void ARepeatHoldEndsAtItsNextRepeatWhenTheViewHandsItNotIsPending()
        {
            // RepeatTrigger: Refuse (RepeatButton sets it to IsPending) stops a press, and a hold that runs is handed !IsPending
            int n = 0;
            bool pending = false;
            var hold = new HoldRepeat(() => n++);
            var b = new ButtonModel(null) { Pending = () => pending };
            b.AttachHold(hold);
            hold.Begin(0, ChangeSource.Pointer);
            Assert.Equal(1, n);
            pending = true;
            Assert.True(hold.Due(0.3f));
            hold.Repeat(0.3f, !b.IsPending);
            Assert.False(hold.Held);
            Assert.Equal(1, n);
        }

        [Fact]
        public void ReadingAPendingButtonsFlagsAllocatesNothing()
        {
            var b = new ButtonModel(null) { Pending = () => true };
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++) b.Flags(0, 0);
            });
        }

        // ---- the look ----

        [Fact]
        public void TheBusyFlagReachesTheStyleAndEverySkinShowsTheBusyPartsOnlyWhileBusy()
        {
            Assert.Equal(StyleFlags.Busy, StyleStates.From(PartFlags.Busy));
            Assert.True((StyleStates.FromModel & StyleFlags.Busy) != 0);
            foreach (StyleSheet s in Skins.All())
            {
                foreach (string part in new[] { StyleParts.BusyBar, StyleParts.Spinner })
                {
                    Assert.True(s.Resolve(part, StyleFlags.None).Hidden, s.Name + " " + part);
                    Assert.False(s.Resolve(part, StyleFlags.Busy).Hidden, s.Name + " " + part);
                    Assert.False(s.Resolve(part, StyleFlags.Busy | StyleFlags.Hover).Hidden, s.Name + " " + part);
                }
            }
        }

        [Fact]
        public void TheBusyPartFlagIsAFlagOfItsOwnApartFromTheSortOrdersTwo()
        {
            var all = ((PartFlags[])System.Enum.GetValues(typeof(PartFlags))).Select(f => (int)f).Where(v => v != 0).ToArray();
            Assert.Equal(all.Length, all.Distinct().Count());
            Assert.Equal(8192, (int)PartFlags.Busy);
            Assert.All(all, v => Assert.Equal(1, System.Linq.Enumerable.Range(0, 31).Count(b => (v & 1 << b) != 0)));
        }
    }
}
