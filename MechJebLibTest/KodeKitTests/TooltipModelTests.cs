/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The tooltip's model: its hover through <see cref="HoverModel"/>, what it shows, the follow text, the live timer, its parts.</summary>
    public class TooltipModelTests
    {
        private static TooltipTarget Tip() => new TooltipTarget { Text = () => "tip" };

        private static TooltipTarget Card(object key = null) => new TooltipTarget { HasCard = true, Key = key };

        private static List<HoverChange> Heard(TooltipModel m)
        {
            var seen = new List<HoverChange>();
            m.Changed += seen.Add;
            return seen;
        }

        [Fact]
        public void ATargetIsKnownToTheHoverByItsKeyElseItsOwnerElseItself()
        {
            var key = new object();
            var owner = new object();
            var t = new TooltipTarget();
            Assert.Same(t, t.HoverKey);
            t.Owner = owner;
            Assert.Same(owner, t.HoverKey);
            t.Key = key;
            Assert.Same(key, t.HoverKey);
        }

        [Fact]
        public void ATooltipOpensAfterTheDelayAndClosesAsThePointerLeaves()
        {
            var m = new TooltipModel();
            List<HoverChange> seen = Heard(m);
            TooltipTarget t = Tip();
            m.Enter(t, 10, 1, 0.15);
            Assert.Empty(seen);
            Assert.Equal(HoverChange.None, m.Tick(10.5));
            Assert.Equal(HoverChange.Opened, m.Tick(11));
            Assert.Equal(HoverChange.Closed, m.Leave(t, 12));
            Assert.Equal(new[] { HoverChange.Opened, HoverChange.Closed }, seen.ToArray());
        }

        [Fact]
        public void ACardStaysForItsCloseDelayAfterTheLeave()
        {
            var m = new TooltipModel();
            TooltipTarget t = Card();
            m.Enter(t, 0, 1, 0.15);
            m.Tick(1);
            Assert.Equal(HoverChange.None, m.Leave(t, 2));
            Assert.True(m.Timing.IsShown);
            Assert.Equal(HoverChange.Closed, m.Tick(2.15));
        }

        [Fact]
        public void ATargetThatSharesTheKeyKeepsTheCardWhenThePointerMovesToIt()
        {
            var m = new TooltipModel();
            var row = new object();
            TooltipTarget a = Card(row), b = Card(row);
            m.Enter(a, 0, 1, 0.15);
            m.Tick(1);
            m.Leave(a, 2);
            m.Enter(b, 2.05, 1, 0.15);
            Assert.Equal(HoverChange.None, m.Tick(3));
            Assert.True(m.Timing.IsShown);
            Assert.Same(b, m.Entered);
        }

        [Fact]
        public void ACancelCountsOnlyForTheTargetEnteredLastOrTheOneWhoseCardIsShown()
        {
            var m = new TooltipModel();
            var row = new object();
            TooltipTarget a = Card(row), b = Card(row);
            m.Enter(a, 0, 1, 0.15);
            m.Enter(b, 0.1, 1, 0.15);
            Assert.Equal(HoverChange.None, m.Cancel(a));
            Assert.True(m.Timing.Waiting);
            Assert.Equal(HoverChange.None, m.Cancel(null));
            m.Cancel(b);
            Assert.False(m.Timing.Waiting);

            m.Enter(a, 5, 1, 0.15);
            m.Tick(6);
            m.CardOpened(a, "Row");
            m.Enter(b, 6.1, 1, 0.15);
            Assert.Equal(HoverChange.Closed, m.Cancel(a));
        }

        [Fact]
        public void APressClosesWhatIsShownAndNothingOpensUntilThePointerEntersAgain()
        {
            var m = new TooltipModel();
            TooltipTarget t = Tip();
            m.Enter(t, 0, 1, 0.15);
            m.Tick(1);
            Assert.Equal(HoverChange.Closed, m.Press(1.5));
            Assert.Equal(HoverChange.None, m.Tick(9));
            m.Leave(t, 10);
            m.Enter(t, 10, 1, 0.15);
            Assert.Equal(HoverChange.Opened, m.Tick(11));
        }

        [Fact]
        public void ADeclinedTooltipIsTriedAgainAtTheNextTick()
        {
            var m = new TooltipModel();
            List<HoverChange> seen = Heard(m);
            m.Enter(Tip(), 0, 1, 0.15);
            m.Tick(1);
            m.Decline();
            Assert.Equal(HoverChange.Opened, m.Tick(1.02));
            Assert.Equal(2, seen.Count);
        }

        [Fact]
        public void AWithdrawnTooltipDoesNotOpenAgainWhileThePointerStays()
        {
            var m = new TooltipModel();
            List<HoverChange> seen = Heard(m);
            m.Enter(Tip(), 0, 1, 0.15);
            m.Tick(1);
            m.Withdraw();
            Assert.Equal(HoverChange.None, m.Tick(5));
            Assert.Single(seen);
        }

        [Fact]
        public void TheShownTextAndTheOpenStateAreWhatTheHostReported()
        {
            var m = new TooltipModel();
            Assert.False(m.IsOpen);
            Assert.Null(m.ShownText);
            m.TipOpened("Altitude");
            Assert.True(m.IsTipOpen);
            Assert.True(m.IsOpen);
            Assert.Equal("Altitude", m.ShownText);
            m.TipHidden();
            Assert.False(m.IsOpen);
            TooltipTarget t = Card();
            m.CardOpened(t, "Apoapsis");
            Assert.True(m.IsCardOpen);
            Assert.True(m.IsOpen);
            Assert.Same(t, m.CardOwner);
            Assert.Equal("Apoapsis", m.CardLabel);
            m.CardClosed();
            Assert.False(m.IsOpen);
            Assert.Null(m.CardOwner);
        }

        [Fact]
        public void TheCardThatFollowsThePointerIsShownInTheModelUntilItCloses()
        {
            var m = new TooltipModel();
            var owner = new object();
            int version = m.PartsVersion;
            m.FollowCardOpened(owner, "Altitude");
            Assert.True(m.IsCardOpen);
            Assert.True(m.CardFollows);
            Assert.Same(owner, m.CardOwner.Owner);
            Assert.True(m.CardOwner.HasCard);
            Assert.Equal(1, m.ItemCount(TooltipModel.TipSlot));
            Assert.Equal("Altitude", m.LabelOf(TooltipModel.TipSlot, 0));
            Assert.Equal(PartFlags.Expanded, m.Flags(0, 0) & PartFlags.Expanded);
            Assert.NotEqual(version, m.PartsVersion);
            m.CardClosed();
            Assert.False(m.IsOpen);
            Assert.False(m.CardFollows);
            Assert.Equal(0, m.ItemCount(TooltipModel.TipSlot));
        }

        [Fact]
        public void AHoverCardIsNotTheOneThatFollowsThePointer()
        {
            var m = new TooltipModel();
            m.FollowCardOpened(new object(), null);
            m.CardOpened(Card(), "Row");
            Assert.False(m.CardFollows);
        }

        [Fact]
        public void FollowSetsTheTextAndOnlyAClearOfASetTextHidesTheTooltip()
        {
            var m = new TooltipModel();
            Assert.False(m.Follow(null));
            Assert.False(m.Follow("Pick a target"));
            Assert.Equal("Pick a target", m.FollowText);
            Assert.False(m.Follow("Pick another"));
            Assert.True(m.Follow(null));
            Assert.Null(m.FollowText);
            Assert.False(m.Follow(null));
        }

        [Fact]
        public void LiveValuesAreDueOncePerIntervalFromTheOpen()
        {
            var m = new TooltipModel();
            m.StartLive(10, 0.25);
            Assert.False(m.LiveDue(10.2, 0.25));
            Assert.True(m.LiveDue(10.25, 0.25));
            Assert.False(m.LiveDue(10.4, 0.25));
            Assert.True(m.LiveDue(10.6, 0.25));
            Assert.Equal(10.85, m.NextLive, 6);
        }

        [Fact]
        public void ThePartsAreTheTriggerAlwaysAndTheTipOnlyWhileOpen()
        {
            var m = new TooltipModel { Label = "Tooltips" };
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Single(parts);
            Assert.Equal("trigger", parts[0].Name);
            Assert.False(parts[0].Has(PartFlags.Expanded));

            m.TipOpened("Altitude");
            parts.Clear();
            m.Describe(parts);
            Assert.Equal(2, parts.Count);
            Assert.True(parts[0].Has(PartFlags.Expanded));
            Assert.Equal(PartRole.Tooltip, parts[1].Role);
            Assert.Equal("Altitude", parts[1].Label);
        }

        [Fact]
        public void ACardsTipIsLabelledByItsTitleElseTheTooltipsLabel()
        {
            var m = new TooltipModel { Label = "Tooltips" };
            m.CardOpened(Card(), null);
            Assert.Equal("Tooltips", m.LabelOf(TooltipModel.TipSlot, 0));
            m.CardOpened(Card(), "Apoapsis");
            Assert.Equal("Apoapsis", m.LabelOf(TooltipModel.TipSlot, 0));
        }

        [Fact]
        public void AnEmptyTitleOrTextFallsBackToTheTooltipsLabel()
        {
            var m = new TooltipModel { Label = "Tooltips" };
            m.CardOpened(Card(), "");
            Assert.Equal("Tooltips", m.LabelOf(TooltipModel.TipSlot, 0));
            m.CardClosed();
            m.TipOpened("");
            Assert.Equal("Tooltips", m.LabelOf(TooltipModel.TipSlot, 0));
        }

        [Fact]
        public void ThePointerEnteringATargetDoesNotMoveThePartsVersion()
        {
            var m = new TooltipModel();
            m.Enter(Tip(), 0, 1, 0.15);
            m.Leave(Tip(), 0.1);
            Assert.Equal(0, m.PartsVersion);
        }

        [Fact]
        public void ThePartsVersionMovesWhenTheTipOpensChangesAndClosesNotWhenItIsReportedAgain()
        {
            var m = new TooltipModel();
            int moved = 0;
            m.PartsChanged += () => moved++;
            m.TipOpened("a");
            m.TipOpened("a");
            Assert.Equal(1, moved);
            m.TipOpened("b");
            m.TipHidden();
            m.TipHidden();
            Assert.Equal(3, moved);
            Assert.Equal(3, m.PartsVersion);
        }

        [Fact]
        public void APressOnTheTriggerClosesTheTipAndSaysItActed()
        {
            double now = 0;
            var m = new TooltipModel { Clock = () => now };
            TooltipTarget t = Tip();
            m.Enter(t, 0, 1, 0.15);
            now = 1;
            m.Tick(now);
            Assert.True(m.Press(0, 0, ChangeSource.Agent));
            Assert.False(m.Timing.IsShown);
            Assert.False(m.Press(TooltipModel.TipSlot, 0, ChangeSource.Agent));
            Assert.False(m.Hover(0, 0, true, ChangeSource.Agent));
            Assert.False(m.Key(0, 0, PartKey.Escape, ChangeSource.Agent));
        }

        [Fact]
        public void TheCallsAFrameMakesAllocateNothing()
        {
            var m = new TooltipModel();
            TooltipTarget t = Card();
            m.Changed += _ => { };
            m.Enter(t, 0, 1, 0.15);
            m.Tick(1);
            m.CardOpened(t, "Apoapsis");
            double now = 1;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                now += 0.016;
                m.Tick(now);
                m.LiveDue(now, 0.25);
                string unused = m.FollowText;
                bool open = m.IsOpen;
            });
        }

        [Fact]
        public void ResetClosesWhatIsShownAndForgetsTheWait()
        {
            var m = new TooltipModel();
            List<HoverChange> seen = Heard(m);
            m.Enter(Tip(), 0, 1, 0.15);
            m.Tick(1);
            Assert.Equal(HoverChange.Closed, m.Reset());
            Assert.Null(m.Timing.Hovered);
            Assert.Equal(HoverChange.None, m.Reset());
            Assert.Equal(2, seen.Count);
        }
    }
}
