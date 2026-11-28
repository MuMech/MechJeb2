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
    /// <summary>The highlight over a list's rows that the drop-down, palette, choice, timeline and dialog move through.</summary>
    public class ListNavTests
    {
        private sealed class Rows
        {
            public int Count;
            public readonly HashSet<int> Skipped = new HashSet<int>();
            public readonly ListNav Nav;
            public readonly List<ChangeReason> Raised = new List<ChangeReason>();

            public Rows(int count, params int[] skipped)
            {
                Count = count;
                foreach (int s in skipped) Skipped.Add(s);
                Nav = new ListNav(() => Count, r => Skipped.Contains(r));
                Nav.HighlightChanged += r => Raised.Add(r);
            }
        }

        // ---- clamp ----

        [Fact]
        public void AClampedMoveStopsAtTheLastRow()
        {
            var l = new Rows(5);
            l.Nav.Reset(3);
            Assert.True(l.Nav.Move(1));
            Assert.Equal(4, l.Nav.Highlight);
            Assert.False(l.Nav.Move(1));
            Assert.Equal(4, l.Nav.Highlight);
        }

        [Fact]
        public void AClampedMoveStopsAtTheFirstRow()
        {
            var l = new Rows(5);
            l.Nav.Reset(1);
            Assert.True(l.Nav.Move(-3));
            Assert.Equal(0, l.Nav.Highlight);
            Assert.False(l.Nav.Move(-1));
        }

        [Fact]
        public void AMoveSkipsRowsInItsDirection()
        {
            var l = new Rows(6, 2, 3);
            l.Nav.Reset(1);
            Assert.True(l.Nav.Move(1));
            Assert.Equal(4, l.Nav.Highlight);
            Assert.True(l.Nav.Move(-1));
            Assert.Equal(1, l.Nav.Highlight);
        }

        [Fact]
        public void AMovePastTheEndOntoASkippedRowComesBackToTheNearestRow()
        {
            var l = new Rows(6, 5);
            l.Nav.Reset(2);
            Assert.True(l.Nav.Move(10));
            Assert.Equal(4, l.Nav.Highlight);
        }

        [Fact]
        public void AMoveWithNothingBetweenItAndASkippedEndStays()
        {
            var l = new Rows(4, 0, 1);
            l.Nav.Reset(2);
            Assert.False(l.Nav.Move(-1));
            Assert.Equal(2, l.Nav.Highlight);
        }

        [Fact]
        public void APageMovesByThePageStepAndClamps()
        {
            var l = new Rows(20);
            l.Nav.Reset(0);
            Assert.True(l.Nav.Page(1));
            Assert.Equal(ListNav.DefaultPageStep, l.Nav.Highlight);
            l.Nav.PageStep = 15;
            Assert.True(l.Nav.Page(1));
            Assert.Equal(19, l.Nav.Highlight);
            Assert.True(l.Nav.Page(-1));
            Assert.Equal(4, l.Nav.Highlight);
        }

        // ---- from none ----

        [Fact]
        public void FromNoHighlightDownGoesToTheFirstRowAndUpToTheLast()
        {
            var l = new Rows(5, 0, 4);
            Assert.True(l.Nav.Move(1));
            Assert.Equal(1, l.Nav.Highlight);
            l.Nav.Reset();
            Assert.True(l.Nav.Move(-1));
            Assert.Equal(3, l.Nav.Highlight);
        }

        [Fact]
        public void FromNoHighlightToFirstGoesToTheFirstRowEitherWay()
        {
            var l = new Rows(5) { };
            l.Nav.FromNoneToFirst = true;
            Assert.True(l.Nav.Move(-1));
            Assert.Equal(0, l.Nav.Highlight);
        }

        [Fact]
        public void WithNoRowThatCanBeHighlightedNothingMoves()
        {
            var l = new Rows(3, 0, 1, 2);
            Assert.False(l.Nav.Move(1));
            Assert.False(l.Nav.First());
            Assert.Equal(-1, l.Nav.Highlight);
            Assert.Equal(-1, new Rows(0).Nav.Target(-1, 1));
        }

        [Fact]
        public void AMoveByZeroMovesNothing()
        {
            var l = new Rows(5);
            l.Nav.Reset(2);
            Assert.False(l.Nav.Move(0));
            Assert.Equal(2, l.Nav.Target(2, 0));
        }

        // ---- wrap ----

        [Fact]
        public void AWrappingMovePastTheLastRowGoesToTheFirst()
        {
            var l = new Rows(4);
            l.Nav.Wrap = true;
            l.Nav.Reset(3);
            Assert.True(l.Nav.Move(1));
            Assert.Equal(0, l.Nav.Highlight);
            Assert.True(l.Nav.Move(-1));
            Assert.Equal(3, l.Nav.Highlight);
        }

        [Fact]
        public void AWrappingMoveIsStepsOfOneEachPastTheSkippedRows()
        {
            var l = new Rows(5, 1);
            l.Nav.Wrap = true;
            Assert.Equal(3, l.Nav.Target(0, 2));
            Assert.Equal(4, l.Nav.Target(2, -2));
            Assert.Equal(2, l.Nav.Target(4, 2));
        }

        // ---- Home and End ----

        [Fact]
        public void HomeAndEndJumpToTheFirstAndLastRowsThatCanBeHighlighted()
        {
            var l = new Rows(6, 0, 5);
            Assert.True(l.Nav.Last());
            Assert.Equal(4, l.Nav.Highlight);
            Assert.True(l.Nav.First());
            Assert.Equal(1, l.Nav.Highlight);
        }

        [Fact]
        public void WithoutHomeEndFirstAndLastDoNothing()
        {
            var l = new Rows(6);
            l.Nav.HomeEnd = false;
            l.Nav.Reset(3);
            Assert.False(l.Nav.First());
            Assert.False(l.Nav.Last());
            Assert.Equal(3, l.Nav.Highlight);
        }

        // ---- set, reset and the event ----

        [Fact]
        public void SetRaisesTheEventWithItsReasonOnlyWhenTheRowChanged()
        {
            var l = new Rows(5);
            Assert.True(l.Nav.Set(2, ChangeReason.Typeahead));
            Assert.False(l.Nav.Set(2, ChangeReason.Filter));
            Assert.Equal(new[] { ChangeReason.Typeahead }, l.Raised.ToArray());
            Assert.Equal(ChangeReason.Typeahead, l.Nav.LastReason);
        }

        [Fact]
        public void SetRefusesASkippedRowOrOneOutOfRangeButTakesNone()
        {
            var l = new Rows(5, 1);
            l.Nav.Reset(0);
            Assert.False(l.Nav.Set(1, ChangeReason.Programmatic));
            Assert.False(l.Nav.Set(5, ChangeReason.Programmatic));
            Assert.True(l.Nav.Set(-1, ChangeReason.Programmatic));
            Assert.Equal(-1, l.Nav.Highlight);
        }

        [Fact]
        public void ResetMovesTheHighlightWithoutAnEvent()
        {
            var l = new Rows(5);
            l.Nav.Reset(4);
            l.Nav.Reset();
            Assert.Empty(l.Raised);
            Assert.Equal(-1, l.Nav.Highlight);
        }

        [Fact]
        public void AMoveRaisesListNavigationByDefault()
        {
            var l = new Rows(5);
            l.Nav.Move(1);
            Assert.Equal(new[] { ChangeReason.ListNavigation }, l.Raised.ToArray());
        }

        [Fact]
        public void TheRowCountIsAskedOnEachMoveSoRowsThatCameOrWentCount()
        {
            var l = new Rows(2);
            l.Nav.Reset(1);
            Assert.False(l.Nav.Move(1));
            l.Count = 4;
            Assert.True(l.Nav.Move(1));
            Assert.Equal(2, l.Nav.Highlight);
        }

        [Fact]
        public void AMoveAllocatesNothing()
        {
            var l = new Rows(50, 3, 7);
            l.Nav.Move(1);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                l.Nav.Move(1);
                l.Nav.Page(1);
                l.Nav.Move(-1);
                l.Nav.First();
                l.Nav.Last();
            });
        }
    }
}
