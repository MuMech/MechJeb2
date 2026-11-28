/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The scroll area's position, extents and rules (<see cref="ScrollAreaModel"/>).</summary>
    public class ScrollAreaModelTests
    {
        private static ScrollAreaModel Make(float content = 500, float viewport = 200)
        {
            var m = new ScrollAreaModel { Label = "Rows" };
            m.SetExtents(content, viewport);
            return m;
        }

        private static List<PartDescription> Parts(ScrollAreaModel m)
        {
            var parts = new List<PartDescription>();
            m.Describe(parts);
            return parts;
        }

        [Fact]
        public void AContentTallerThanItsViewportOverflowsAndShowsTheScrollbar()
        {
            ScrollAreaModel m = Make(500, 200);
            Assert.True(m.Overflows);
            Assert.True(m.ScrollbarVisible);
            Assert.Equal(300f, m.MaxOffset);
        }

        [Fact]
        public void AContentThatFitsDoesNotScrollAndHasNoScrollbar()
        {
            ScrollAreaModel m = Make(150, 200);
            Assert.False(m.Overflows);
            Assert.False(m.ScrollbarVisible);
            Assert.Equal(0f, m.MaxOffset);
            Assert.False(m.ScrollBy(40, ChangeSource.Pointer));
            Assert.Equal(0f, m.Offset);
        }

        [Fact]
        public void AContentOnlyWithinTheToleranceTallerDoesNotOverflow()
        {
            Assert.False(Make(200.005f, 200).Overflows);
            Assert.True(Make(200.05f, 200).Overflows);
        }

        [Fact]
        public void TheOffsetStaysBetweenTheTopAndTheEnd()
        {
            ScrollAreaModel m = Make();
            Assert.True(m.SetOffset(1000, ChangeSource.Program));
            Assert.Equal(300f, m.Offset);
            Assert.True(m.SetOffset(-5, ChangeSource.Program));
            Assert.Equal(0f, m.Offset);
        }

        [Fact]
        public void AScrollThatLeavesTheOffsetWhereItWasDoesNothing()
        {
            ScrollAreaModel m = Make();
            int version = m.Version;
            int events = 0;
            m.ValueChanged += _ => events++;
            Assert.False(m.SetOffset(0, ChangeSource.Program));
            Assert.False(m.ScrollBy(-10, ChangeSource.Pointer));
            Assert.Equal(version, m.Version);
            Assert.Equal(0, events);
        }

        [Fact]
        public void TheFractionIsHowFarDownTheContentTheViewportIs()
        {
            ScrollAreaModel m = Make();
            Assert.Equal(0f, m.Fraction);
            m.SetFraction(0.5f, ChangeSource.Program);
            Assert.Equal(150f, m.Offset);
            Assert.Equal(0.5f, m.Fraction);
            m.SetFraction(7, ChangeSource.Program);
            Assert.Equal(300f, m.Offset);
            Assert.Equal(1f, m.Fraction);
        }

        [Fact]
        public void TheFractionOfAContentThatFitsIsZero()
        {
            Assert.Equal(0f, Make(100, 200).Fraction);
        }

        [Fact]
        public void ScrollByMovesDownByItsDeltaAndUpByANegativeOne()
        {
            ScrollAreaModel m = Make();
            m.ScrollBy(120, ChangeSource.Agent);
            Assert.Equal(120f, m.Offset);
            m.ScrollBy(-20, ChangeSource.Agent);
            Assert.Equal(100f, m.Offset);
        }

        [Fact]
        public void ANotchOfTheWheelUpScrollsTowardTheTopByTheWheelStep()
        {
            ScrollAreaModel m = Make();
            m.SetOffset(100, ChangeSource.Program);
            Assert.Equal(25f, m.WheelStep);
            Assert.True(m.Wheel(1, ChangeSource.Pointer));
            Assert.Equal(75f, m.Offset);
            Assert.True(m.Wheel(-2, ChangeSource.Pointer));
            Assert.Equal(125f, m.Offset);
            Assert.Equal(ChangeReason.Wheel, m.LastReason);
        }

        [Fact]
        public void AWheelStepSetByTheOwnerIsWhatANotchScrolls()
        {
            ScrollAreaModel m = Make();
            m.WheelStep = 40;
            m.Wheel(-1, ChangeSource.Pointer);
            Assert.Equal(40f, m.Offset);
            m.WheelStep = -3;
            Assert.Equal(0f, m.WheelStep);
        }

        [Fact]
        public void ASpanBelowTheViewportIsBroughtInAsTheAlignmentSays()
        {
            ScrollAreaModel m = Make(1000, 200);
            m.ScrollIntoView(500, 20, ScrollAlign.Start, ChangeSource.Program);
            Assert.Equal(500f, m.Offset);
            m.ScrollIntoView(100, 20, ScrollAlign.Center, ChangeSource.Program);
            Assert.Equal(10f, m.Offset);
            m.ScrollIntoView(300, 20, ScrollAlign.End, ChangeSource.Program);
            Assert.Equal(120f, m.Offset);
        }

        [Fact]
        public void NearestMovesNothingForASpanInViewAndTheLeastForOneOutside()
        {
            ScrollAreaModel m = Make(1000, 200);
            m.SetOffset(100, ChangeSource.Program);
            Assert.False(m.ScrollIntoView(150, 20, ScrollAlign.Nearest, ChangeSource.Keyboard));
            Assert.Equal(100f, m.Offset);
            m.ScrollIntoView(400, 20, ScrollAlign.Nearest, ChangeSource.Keyboard);
            Assert.Equal(220f, m.Offset);
            m.ScrollIntoView(50, 20, ScrollAlign.Nearest, ChangeSource.Keyboard);
            Assert.Equal(50f, m.Offset);
        }

        [Fact]
        public void ASpanTallerThanTheViewportNearestStartsAtItsTop()
        {
            ScrollAreaModel m = Make(1000, 200);
            m.ScrollIntoView(300, 400, ScrollAlign.Nearest, ChangeSource.Program);
            Assert.Equal(300f, m.Offset);
        }

        [Fact]
        public void AVirtualListPutsRow40OfTwentyHighRowsWhereTheAlignmentSays()
        {
            // 100 rows of 20 in a viewport of 200: row 40 spans 800 to 820
            var list = new VirtualListModel(100, 20, 200);
            Assert.Equal(800f, list.ScrollTo(40, ScrollAlign.Start));
            list.SetOffset(0, ChangeSource.Program);
            Assert.Equal(710f, list.ScrollTo(40, ScrollAlign.Center));
            list.SetOffset(0, ChangeSource.Program);
            Assert.Equal(620f, list.ScrollTo(40, ScrollAlign.End));
            list.SetOffset(0, ChangeSource.Program);
            Assert.Equal(620f, list.ScrollTo(40, ScrollAlign.Nearest));
            Assert.Equal(620f, list.ScrollTo(40, ScrollAlign.Nearest));
        }

        [Fact]
        public void EveryScrollCommandFirstAsksTheViewToBringTheModelUpToDate()
        {
            ScrollAreaModel m = Make();
            int reads = 0;
            m.Reading += () => reads++;
            m.SetOffset(10, ChangeSource.Program);
            m.SetFraction(0.2f, ChangeSource.Program);
            m.ScrollBy(5, ChangeSource.Program);
            m.Wheel(1, ChangeSource.Pointer);
            m.ScrollIntoView(100, 20, ScrollAlign.Nearest, ChangeSource.Program);
            Assert.Equal(5, reads);
        }

        [Fact]
        public void AViewThatMovedTheContentItselfIsTakenIntoAccountByTheCommandThatFollows()
        {
            ScrollAreaModel m = Make();
            bool reading = false;
            m.Reading += () =>
            {
                if (reading) return; // the view's own guard
                reading = true;
                m.SetOffset(120, ChangeSource.Program);
                reading = false;
            };
            Assert.False(m.ScrollBy(0, ChangeSource.Agent));
            Assert.Equal(120f, m.Offset);
        }

        [Fact]
        public void AWheelStepChangeIsAnnouncedOnce()
        {
            ScrollAreaModel m = Make();
            int seen = 0;
            m.WheelStepChanged += () => seen++;
            m.WheelStep = 40;
            m.WheelStep = 40;
            Assert.Equal(1, seen);
            Assert.Equal(40f, m.WheelStep);
        }

        [Fact]
        public void AChangeIsReportedWithItsOldAndNewOffsetItsSourceAndItsReason()
        {
            ScrollAreaModel m = Make();
            var seen = new List<ValueChange<float>>();
            m.ValueChanged += seen.Add;
            m.SetOffset(60, ChangeSource.Agent, ChangeReason.Drag);
            m.ScrollBy(10, ChangeSource.Keyboard);
            Assert.Equal(2, seen.Count);
            Assert.Equal(0f, seen[0].Old);
            Assert.Equal(60f, seen[0].New);
            Assert.Equal(ChangeSource.Agent, seen[0].Source);
            Assert.Equal(ChangeReason.Drag, seen[0].Reason);
            Assert.Equal(ChangeSource.Keyboard, seen[1].Source);
            Assert.Equal(ChangeReason.Unspecified, seen[1].Reason);
            Assert.Equal(2, m.Version);
            Assert.Equal(ChangeSource.Keyboard, m.LastSource);
        }

        [Fact]
        public void AProgramsScrollWithNoReasonIsProgrammatic()
        {
            ScrollAreaModel m = Make();
            m.SetOffset(20, ChangeSource.Program);
            Assert.Equal(ChangeReason.Programmatic, m.LastReason);
        }

        [Fact]
        public void AShorterContentMovesAnOffsetPastTheEndBackAsAProgramChange()
        {
            ScrollAreaModel m = Make(500, 200);
            m.SetOffset(300, ChangeSource.Pointer);
            var seen = new List<ValueChange<float>>();
            m.ValueChanged += seen.Add;
            m.SetExtents(350, 200);
            Assert.Equal(150f, m.Offset);
            Assert.Single(seen);
            Assert.Equal(ChangeSource.Program, seen[0].Source);
            Assert.Equal(ChangeReason.Programmatic, seen[0].Reason);
        }

        [Fact]
        public void AViewportThatGrowsToTheContentScrollsBackToTheTop()
        {
            ScrollAreaModel m = Make(500, 200);
            m.SetOffset(100, ChangeSource.Pointer);
            m.SetExtents(500, 600);
            Assert.False(m.Overflows);
            Assert.Equal(0f, m.Offset);
        }

        [Fact]
        public void TheScrollbarIsADescribedPartOnlyWhileTheContentOverflows()
        {
            ScrollAreaModel m = Make(500, 200);
            List<PartDescription> parts = Parts(m);
            Assert.Equal(2, parts.Count);
            Assert.Equal("viewport", parts[0].Name);
            Assert.Equal(PartRole.Region, parts[0].Role);
            Assert.Equal("Rows", parts[0].Label);
            Assert.Equal("scrollbar", parts[1].Name);
            Assert.Equal(PartRole.Slider, parts[1].Role);
            Assert.Equal("Rows scrollbar", parts[1].Label);
            m.SetExtents(100, 200);
            Assert.Single(Parts(m));
        }

        [Fact]
        public void ThePartsVersionMovesWhenTheScrollbarAppearsOrGoesAndNotWhenTheOffsetMoves()
        {
            ScrollAreaModel m = Make(100, 200);
            int version = m.PartsVersion;
            int events = 0;
            m.PartsChanged += () => events++;
            m.SetExtents(500, 200);
            Assert.Equal(version + 1, m.PartsVersion);
            m.SetOffset(50, ChangeSource.Pointer);
            m.SetExtents(600, 200);
            Assert.Equal(version + 1, m.PartsVersion);
            m.SetExtents(100, 200);
            Assert.Equal(version + 2, m.PartsVersion);
            Assert.Equal(2, events);
        }

        [Fact]
        public void ThePartsTakeNoPressHoverOrKey()
        {
            ScrollAreaModel m = Make();
            for (int s = 0; s < m.SlotCount; s++)
            {
                Assert.False(m.Press(s, 0, ChangeSource.Agent));
                Assert.False(m.Hover(s, 0, true, ChangeSource.Pointer));
                Assert.False(m.Key(s, 0, PartKey.Down, ChangeSource.Keyboard));
            }
            Assert.Equal(0f, m.Offset);
        }

        [Fact]
        public void TheCallsAFrameMakesAllocateNothing()
        {
            ScrollAreaModel m = Make();
            m.ValueChanged += _ => { };
            m.SetExtents(500, 200);
            m.SetOffset(10, ChangeSource.Pointer);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                m.SetExtents(500, 200);
                m.SetOffset(i % 300, ChangeSource.Pointer, ChangeReason.Wheel);
                m.ScrollBy(1, ChangeSource.Program);
                m.Wheel(1, ChangeSource.Pointer);
                m.ScrollIntoView(i, 20, ScrollAlign.Nearest, ChangeSource.Program);
                if (m.ItemCount(1) != 1 || m.Flags(1, 0) != PartFlags.None || m.LabelOf(1, 0) == null) throw new InvalidOperationException();
            }
            Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // ---- the agent's scroll (ControlActions.Scroll) ----

        [Fact]
        public void TheAgentsScrollMovesByPixelsDownAndIsTheAgents()
        {
            ScrollAreaModel m = Make(500, 200);
            Assert.Null(ControlActions.Scroll(m, new[] { "40" }));
            Assert.Equal(40f, m.Offset);
            Assert.Null(ControlActions.Scroll(m, new[] { "-15.5" }));
            Assert.Equal(24.5f, m.Offset);
            Assert.Equal(ChangeSource.Agent, m.LastSource);
        }

        [Fact]
        public void TheAgentsScrollGoesToTheTopTheBottomAnOffsetAndAFraction()
        {
            ScrollAreaModel m = Make(500, 200);
            Assert.Null(ControlActions.Scroll(m, new[] { "bottom" }));
            Assert.Equal(300f, m.Offset);
            Assert.Null(ControlActions.Scroll(m, new[] { "TOP" }));
            Assert.Equal(0f, m.Offset);
            Assert.Null(ControlActions.Scroll(m, new[] { "to", "120" }));
            Assert.Equal(120f, m.Offset);
            Assert.Null(ControlActions.Scroll(m, new[] { "fraction", "0.5" }));
            Assert.Equal(150f, m.Offset);
        }

        [Fact]
        public void TheAgentsNotchesAreTheWheelsUpIsPositiveAndTheReasonIsWheel()
        {
            ScrollAreaModel m = Make(500, 200);
            m.SetOffset(100, ChangeSource.Program);
            Assert.Null(ControlActions.Scroll(m, new[] { "notches", "-2" }));
            Assert.Equal(150f, m.Offset);
            Assert.Equal(ChangeReason.Wheel, m.LastReason);
            Assert.Null(ControlActions.Scroll(m, new[] { "notches", "1" }));
            Assert.Equal(125f, m.Offset);
        }

        [Fact]
        public void TheAgentsScrollIsClampedAndAScrollAtTheEndIsNoError()
        {
            ScrollAreaModel m = Make(500, 200);
            Assert.Null(ControlActions.Scroll(m, new[] { "9999" }));
            Assert.Equal(300f, m.Offset);
            Assert.Null(ControlActions.Scroll(m, new[] { "10" }));
            Assert.Null(ControlActions.Scroll(m, new[] { "to", "-50" }));
            Assert.Equal(0f, m.Offset);
        }

        [Fact]
        public void TheAgentsScrollRefusesAListThatFitsAndAWrongArgument()
        {
            Assert.Equal("the list fits its view: nothing to scroll", ControlActions.Scroll(Make(100, 200), new[] { "10" }));
            ScrollAreaModel m = Make(500, 200);
            Assert.NotNull(ControlActions.Scroll(m, new string[0]));
            Assert.NotNull(ControlActions.Scroll(m, new[] { "down" }));
            Assert.NotNull(ControlActions.Scroll(m, new[] { "NaN" }));
            Assert.NotNull(ControlActions.Scroll(m, new[] { "to" }));
            Assert.NotNull(ControlActions.Scroll(m, new[] { "fraction", "half" }));
            Assert.Equal(0f, m.Offset);
            Assert.Equal("no scroll list", ControlActions.Scroll(null, new[] { "10" }));
        }

        [Fact]
        public void AScrollListsValueIsItsOffsetOfTheMostItScrollsInPixels()
        {
            ScrollAreaModel m = Make(500, 200);
            m.SetOffset(25.04f, ChangeSource.Program);
            Assert.Equal("25 of 300", ControlActions.ScrollValue(m));
            Assert.Equal("0..300", ControlActions.ScrollRange(m));
            Assert.Equal("0 of 0", ControlActions.ScrollValue(Make(100, 200)));
        }
    }
}
