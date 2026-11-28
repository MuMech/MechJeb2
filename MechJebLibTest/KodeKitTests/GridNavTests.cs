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
    /// <summary>The 2-D highlight a grid of choices or toggles moves through (model only: no view routes arrows to it).</summary>
    public class GridNavTests
    {
        private sealed class Cells
        {
            public int Count;
            public int Columns;
            public readonly HashSet<int> Skipped = new HashSet<int>();
            public readonly GridNav Nav;
            public readonly List<ChangeReason> Raised = new List<ChangeReason>();

            public Cells(int count, int columns, params int[] skipped)
            {
                Count = count;
                Columns = columns;
                foreach (int s in skipped) Skipped.Add(s);
                Nav = new GridNav(() => Count, () => Columns, c => Skipped.Contains(c));
                Nav.HighlightChanged += r => Raised.Add(r);
            }
        }

        [Fact]
        public void RightMovesOneCellAlongTheRow()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(0);
            Assert.True(g.Nav.Key(PartKey.Right));
            Assert.Equal(1, g.Nav.Highlight);
            Assert.Equal(0, g.Nav.Row);
            Assert.Equal(1, g.Nav.Column);
        }

        [Fact]
        public void LeftMovesOneCellBackAlongTheRow()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(5);
            Assert.True(g.Nav.Key(PartKey.Left));
            Assert.Equal(4, g.Nav.Highlight);
        }

        [Fact]
        public void DownMovesOneRowAlongTheColumn()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(1);
            Assert.True(g.Nav.Key(PartKey.Down));
            Assert.Equal(4, g.Nav.Highlight);
        }

        [Fact]
        public void UpMovesOneRowBackAlongTheColumn()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(7);
            Assert.True(g.Nav.Key(PartKey.Up));
            Assert.Equal(4, g.Nav.Highlight);
        }

        [Fact]
        public void HomeGoesToTheFirstCellOfTheRow()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(5);
            Assert.True(g.Nav.Key(PartKey.Home));
            Assert.Equal(3, g.Nav.Highlight);
        }

        [Fact]
        public void EndGoesToTheLastCellOfTheRow()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(3);
            Assert.True(g.Nav.Key(PartKey.End));
            Assert.Equal(5, g.Nav.Highlight);
        }

        [Fact]
        public void EndOnAShortLastRowGoesToTheLastCell()
        {
            var g = new Cells(8, 3);
            g.Nav.Reset(6);
            Assert.True(g.Nav.Key(PartKey.End));
            Assert.Equal(7, g.Nav.Highlight);
        }

        [Fact]
        public void LeftAtTheRowStartDoesNotWrapToTheRowAbove()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(3);
            Assert.False(g.Nav.Key(PartKey.Left));
            Assert.Equal(3, g.Nav.Highlight);
        }

        [Fact]
        public void RightAtTheRowEndDoesNotWrapToTheRowBelow()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(2);
            Assert.False(g.Nav.Key(PartKey.Right));
            Assert.Equal(2, g.Nav.Highlight);
        }

        [Fact]
        public void UpInTheFirstRowStays()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(1);
            Assert.False(g.Nav.Key(PartKey.Up));
            Assert.Equal(1, g.Nav.Highlight);
        }

        [Fact]
        public void DownInTheLastRowStays()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(7);
            Assert.False(g.Nav.Key(PartKey.Down));
            Assert.Equal(7, g.Nav.Highlight);
        }

        [Fact]
        public void DownIntoAShortLastRowGoesToItsLastCell()
        {
            var g = new Cells(8, 3);
            g.Nav.Reset(5);
            Assert.True(g.Nav.Key(PartKey.Down));
            Assert.Equal(7, g.Nav.Highlight);
        }

        [Fact]
        public void DownFromAColumnTheShortRowLacksGoesToItsLastCell()
        {
            // 10 cells in 4 columns: rows 0-1 are full, row 2 holds cells 8 and 9; from cell 3 Down goes to 7, then to 9 (its last)
            var g = new Cells(10, 4);
            g.Nav.Reset(3);
            Assert.True(g.Nav.Key(PartKey.Down));
            Assert.Equal(7, g.Nav.Highlight);
            Assert.True(g.Nav.Key(PartKey.Down));
            Assert.Equal(9, g.Nav.Highlight);
        }

        [Fact]
        public void ASkippedCellIsPassedInTheDirectionOfTheMove()
        {
            var g = new Cells(9, 3, 1);
            g.Nav.Reset(0);
            Assert.True(g.Nav.Key(PartKey.Right));
            Assert.Equal(2, g.Nav.Highlight);
            Assert.True(g.Nav.Key(PartKey.Left));
            Assert.Equal(0, g.Nav.Highlight);
        }

        [Fact]
        public void ASkippedCellAtTheEndOfTheLineLeavesTheHighlightWhereItIs()
        {
            var g = new Cells(9, 3, 2);
            g.Nav.Reset(1);
            Assert.False(g.Nav.Key(PartKey.Right));
            Assert.Equal(1, g.Nav.Highlight);
        }

        [Fact]
        public void ASkippedCellInTheColumnIsPassedGoingDown()
        {
            var g = new Cells(9, 3, 4);
            g.Nav.Reset(1);
            Assert.True(g.Nav.Key(PartKey.Down));
            Assert.Equal(7, g.Nav.Highlight);
        }

        [Fact]
        public void HomeAndEndSkipSkippedCellsOfTheRow()
        {
            var g = new Cells(9, 3, 3, 5);
            g.Nav.Reset(4);
            Assert.False(g.Nav.Key(PartKey.Home));
            Assert.False(g.Nav.Key(PartKey.End));
            Assert.Equal(4, g.Nav.Highlight);
            g.Nav.Reset(7);
            Assert.True(g.Nav.Key(PartKey.Home));
            Assert.Equal(6, g.Nav.Highlight);
        }

        [Fact]
        public void FromNoHighlightAnyMoveGoesToTheFirstCellThatCanBeHighlighted()
        {
            var g = new Cells(9, 3, 0);
            Assert.True(g.Nav.Key(PartKey.Left));
            Assert.Equal(1, g.Nav.Highlight);
        }

        [Fact]
        public void AnOtherKeyChangesNothing()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(4);
            Assert.False(g.Nav.Key(PartKey.Enter));
            Assert.False(g.Nav.Key(PartKey.PageDown));
            Assert.Equal(4, g.Nav.Highlight);
        }

        [Fact]
        public void AMoveRaisesTheHighlightChangeWithItsReason()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(0);
            g.Nav.Key(PartKey.Right, ChangeReason.Enter);
            Assert.Equal(new[] { ChangeReason.Enter }, g.Raised.ToArray());
        }

        [Fact]
        public void AMoveThatChangesNothingRaisesNothing()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(0);
            g.Nav.Key(PartKey.Left);
            Assert.Empty(g.Raised);
        }

        [Fact]
        public void AGridWithNoCellsHasNothingToHighlight()
        {
            var g = new Cells(0, 3);
            Assert.False(g.Nav.Key(PartKey.Right));
            Assert.Equal(-1, g.Nav.Highlight);
        }

        [Fact]
        public void TheColumnsFollowTheDelegate()
        {
            var g = new Cells(9, 3);
            g.Nav.Reset(0);
            g.Columns = 2;
            Assert.True(g.Nav.Key(PartKey.Down));
            Assert.Equal(2, g.Nav.Highlight);
            Assert.Equal(5, g.Nav.Rows);
        }

        [Fact]
        public void AKeyAllocatesNothing()
        {
            var g = new Cells(9, 3, 4);
            g.Nav.Reset(0);
            // the test's own event log grows too: size it first
            g.Raised.Capacity = 64;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                g.Nav.Key(PartKey.Right);
                g.Nav.Key(PartKey.Down);
                g.Nav.Key(PartKey.Left);
                g.Nav.Key(PartKey.Up);
                g.Nav.Key(PartKey.End);
                g.Nav.Key(PartKey.Home);
            });
        }
    }
}
