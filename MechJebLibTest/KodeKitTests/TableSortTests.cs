/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The opt-in sorting and column resizing of <see cref="TableModel"/> (the existing facts are in TableModelTests).</summary>
    public class TableSortTests
    {
        // rows of a name and a number; column 0 shows the owner's row index, 1 the number, 2 the name's length (many ties)
        private sealed class Data
        {
            public double[] Numbers = { 30, 10, 20, 10, 40, 20 };
            public int Rows = 6;
            public long Version;
            public int Current = -1;
            public readonly List<int> FormattedRows = new List<int>();

            public TableModel Make(bool sortable = true, bool resizable = false, bool withVersion = false, bool keys = false)
            {
                var t = new TableModel(() => Rows, Format) { Label = "Data" }.WithHighlight(() => Current);
                if (withVersion) t.WithVersion(() => Version);
                if (keys) t.WithRowKeys(r => 100 + r);
                if (resizable) t.WithResizableColumns(30);
                TableColumn index = t.AddColumn(0, "Row");
                TableColumn value = t.AddColumn(1, "Value");
                TableColumn ties = t.AddColumn(2, "Tied", TableWidthRule.Fixed, 50);
                if (sortable)
                {
                    index.SortWith((a, b) => a.CompareTo(b));
                    value.SortWithKey(r => Numbers[r]);
                    ties.SortWith((a, b) => (Numbers[a] >= 20 ? 1 : 0).CompareTo(Numbers[b] >= 20 ? 1 : 0));
                }
                t.Sync();
                return t;
            }

            private void Format(int row, int key, CharBuffer into, ref string unit)
            {
                FormattedRows.Add(row);
                if (key == 0) into.AppendInt(row);
                else if (key == 1) into.AppendInt((int)Numbers[row]);
                else into.AppendInt(Numbers[row] >= 20 ? 1 : 0);
            }
        }

        private static string Col(TableModel t, int col)
        {
            var parts = new List<string>();
            for (int r = 0; r < t.RowCount; r++) parts.Add(t.Cell(r, col).ToString());
            return string.Join(",", parts);
        }

        // ---- sorting ----

        [Fact]
        public void ATableWithNoComparisonDoesNotSortAndKeepsItsOrder()
        {
            TableModel t = new Data().Make(sortable: false);
            Assert.False(t.SortBy(1, ChangeSource.Pointer));
            Assert.False(t.IsSorted);
            Assert.Equal("30,10,20,10,40,20", Col(t, 1));
        }

        [Fact]
        public void APressCyclesAscendingDescendingNone()
        {
            TableModel t = new Data().Make();
            Assert.True(t.SortBy(1, ChangeSource.Pointer));
            Assert.True(t.IsSorted);
            Assert.False(t.SortDescending);
            Assert.Equal(1, t.SortColumn);
            Assert.Equal(1, t.SortKey);
            Assert.True(t.SortBy(1, ChangeSource.Pointer));
            Assert.True(t.SortDescending);
            Assert.True(t.SortBy(1, ChangeSource.Pointer));
            Assert.False(t.IsSorted);
            Assert.Equal(-1, t.SortColumn);
            Assert.Equal(-1, t.SortKey);
        }

        [Fact]
        public void AnotherColumnStartsAscending()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            t.SortBy(1, ChangeSource.Pointer); // descending
            t.SortBy(2, ChangeSource.Pointer);
            Assert.Equal(2, t.SortColumn);
            Assert.False(t.SortDescending);
        }

        [Fact]
        public void TheRowsShowInTheSortedOrder()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Equal("10,10,20,20,30,40", Col(t, 1));
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Equal("40,30,20,20,10,10", Col(t, 1));
        }

        [Fact]
        public void TheFormatterIsGivenTheOwnersRowNotTheShownOne()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Equal("1,3,2,5,0,4", Col(t, 0));
        }

        [Fact]
        public void TiesKeepTheOwnersOrderAscending()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            // the two 10s are rows 1 and 3, the two 20s rows 2 and 5
            Assert.Equal("1,3,2,5,0,4", Col(t, 0));
        }

        [Fact]
        public void TiesKeepTheOwnersOrderDescendingToo()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Equal("4,0,2,5,1,3", Col(t, 0)); // not the ascending order reversed (3,1,5,2,...)
        }

        [Fact]
        public void AColumnOfTwoValuesLeavesEachGroupInTheOwnersOrder()
        {
            TableModel t = new Data().Make();
            t.SortBy(2, ChangeSource.Pointer);
            Assert.Equal("1,3,0,2,4,5", Col(t, 0));
        }

        [Fact]
        public void APressOnTheIndexColumnOfAnUnsortedTableGivesTheSameOrderAsNone()
        {
            TableModel t = new Data().Make();
            t.SortBy(0, ChangeSource.Pointer);
            Assert.Equal("0,1,2,3,4,5", Col(t, 0));
            Assert.Equal(0, t.SourceRow(0));
        }

        [Fact]
        public void SourceRowAndDisplayRowAreEachOthersInverse()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            for (int r = 0; r < t.RowCount; r++)
            {
                Assert.Equal(r, t.DisplayRow(t.SourceRow(r)));
                Assert.Equal(r, t.SourceRow(t.DisplayRow(r)));
            }
            Assert.Equal(1, t.SourceRow(0));
            Assert.Equal(4, t.DisplayRow(0));
        }

        [Fact]
        public void WithNoSortTheRowsAreTheOwnersAndNothingChangesOrder()
        {
            var d = new Data();
            TableModel t = d.Make();
            int version = t.OrderVersion;
            for (int r = 0; r < t.RowCount; r++)
            {
                Assert.Equal(r, t.SourceRow(r));
                Assert.Equal(r, t.DisplayRow(r));
            }
            Assert.Equal(version, t.OrderVersion);
            Assert.Equal(TableChange.None, t.Sync() & TableChange.Order);
        }

        [Fact]
        public void TheHighlightedRowFollowsTheOwnersRowThroughASort()
        {
            var d = new Data { Current = 4 }; // the 40
            TableModel t = d.Make();
            Assert.Equal(4, t.Highlight);
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Equal(5, t.Highlight);
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Equal(0, t.Highlight);
            d.Current = 1;
            t.Sync();
            Assert.Equal(4, t.Highlight);
        }

        [Fact]
        public void ASelectedRowStaysSelectedThroughASortBecauseItsKeyIsTheOwnersRows()
        {
            TableModel t = new Data().Make();
            t.Selection.ToggleRow(4, ChangeSource.Agent); // the 40
            t.SortBy(1, ChangeSource.Pointer);
            Assert.True(t.Selection.IsRowSelected(5));
            Assert.False(t.Selection.IsRowSelected(4));
            Assert.Equal(1, t.Selection.RowCount);
        }

        [Fact]
        public void TheOwnersRowKeysAreAskedForTheOwnersRow()
        {
            TableModel t = new Data().Make(keys: true);
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Equal(101, t.KeyOf(0));
            Assert.Equal(104, t.KeyOf(5));
        }

        [Fact]
        public void TheCopiesWriteTheRowsInTheShownOrder()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            t.SortBy(1, ChangeSource.Pointer);
            var sb = new System.Text.StringBuilder();
            t.CopyRows(sb, false);
            Assert.StartsWith("4\t40\t1\n", sb.ToString().Replace("\r", ""));
        }

        [Fact]
        public void ASortRaisesChangedWithOrderAndMovesTheOrderVersion()
        {
            TableModel t = new Data().Make();
            TableChange seen = TableChange.None;
            t.Changed += c => seen |= c;
            int version = t.OrderVersion;
            t.SortBy(1, ChangeSource.Pointer);
            Assert.True((seen & TableChange.Order) != 0);
            Assert.True((seen & TableChange.Values) != 0);
            Assert.True(t.OrderVersion > version);
            Assert.Equal(ChangeSource.Pointer, t.LastSource);
        }

        [Fact]
        public void ASortThatLeavesTheOrderAsItWasRaisesNoOrderChange()
        {
            TableModel t = new Data().Make();
            t.SortBy(0, ChangeSource.Pointer); // already in the owners order
            int version = t.OrderVersion;
            TableChange seen = TableChange.None;
            t.Changed += c => seen |= c;
            t.Invalidate();
            t.Sync();
            Assert.Equal(version, t.OrderVersion);
            Assert.Equal(TableChange.None, seen & TableChange.Order);
        }

        [Fact]
        public void ClearingTheSortGivesTheOwnersOrderBack()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            Assert.True(t.ClearSort(ChangeSource.Agent));
            Assert.Equal("30,10,20,10,40,20", Col(t, 1));
            Assert.Equal(3, t.SourceRow(3));
            Assert.False(t.ClearSort(ChangeSource.Agent));
        }

        [Fact]
        public void ValuesThatChangeAreSortedAgainAtTheNextSyncWithoutAVersion()
        {
            var d = new Data();
            TableModel t = d.Make();
            t.SortBy(1, ChangeSource.Pointer);
            d.Numbers[0] = 5;
            t.Sync();
            Assert.Equal("5,10,10,20,20,40", Col(t, 1));
        }

        [Fact]
        public void WithASourceVersionTheOrderIsMadeAgainOnlyWhenItMoves()
        {
            var d = new Data();
            TableModel t = d.Make(withVersion: true);
            t.SortBy(1, ChangeSource.Pointer);
            d.Numbers[0] = 5;
            t.Sync();
            Assert.Equal("10,10,20,20,30,40", Col(t, 1)); // the version didn't move
            d.Version++;
            t.Sync();
            Assert.Equal("5,10,10,20,20,40", Col(t, 1));
        }

        [Fact]
        public void ARowCountThatChangesSortsTheNewRowsIn()
        {
            var d = new Data();
            TableModel t = d.Make();
            t.SortBy(1, ChangeSource.Pointer);
            d.Numbers = new double[] { 30, 10, 20, 10, 40, 20, 25 };
            d.Rows = 7;
            t.Sync();
            Assert.Equal("10,10,20,20,25,30,40", Col(t, 1));
            d.Rows = 3;
            t.Sync();
            Assert.Equal("10,20,30", Col(t, 1));
        }

        [Fact]
        public void AColumnWithNoComparisonCannotBeSorted()
        {
            var t = new TableModel(() => 2, (int r, int k, CharBuffer b, ref string u) => b.AppendInt(r));
            t.AddColumn(0, "A");
            Assert.False(t.SetSort(0, false, ChangeSource.Agent));
            Assert.False(t.SortBy(7, ChangeSource.Agent));
        }

        [Fact]
        public void ANumberThatIsNotOneSortsLast()
        {
            var values = new[] { 3.0, double.NaN, 1.0 };
            var t = new TableModel(() => 3, (int r, int k, CharBuffer b, ref string u) => b.AppendInt(r));
            t.AddColumn(0, "A").SortWithKey(r => values[r]);
            t.Sync();
            t.SortBy(0, ChangeSource.Pointer);
            Assert.Equal("2,0,1", Col(t, 0));
        }

        [Fact]
        public void TheSortedColumnsHeaderIsDescribedAscendingOrDescending()
        {
            TableModel t = new Data().Make();
            var parts = new List<PartDescription>();
            t.Describe(parts);
            Assert.All(parts, p => Assert.Equal(PartFlags.None, p.Flags & (PartFlags.SortedAscending | PartFlags.SortedDescending)));
            t.SortBy(1, ChangeSource.Pointer);
            parts.Clear();
            t.Describe(parts);
            Assert.Equal(PartFlags.SortedAscending, parts.Find(p => p.Name == "column.1").Flags);
            Assert.Equal(PartFlags.None, parts.Find(p => p.Name == "column.0").Flags);
            t.SortBy(1, ChangeSource.Pointer);
            parts.Clear();
            t.Describe(parts);
            Assert.Equal(PartFlags.SortedDescending, parts.Find(p => p.Name == "column.1").Flags);
        }

        [Fact]
        public void ASortedTableIsStillAWellFormedDescription()
        {
            TableModel t = new Data().Make(resizable: true);
            t.SortBy(1, ChangeSource.Pointer);
            Assert.Empty(Patterns.Check(t));
        }

        [Fact]
        public void SyncingASortedTableAllocatesNothingOnceItHasSortedOnce()
        {
            var d = new Data();
            TableModel t = d.Make();
            t.SortBy(1, ChangeSource.Pointer);
            d.FormattedRows.Capacity = 100000; // the fixture's own log must not grow
            int flip = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                d.FormattedRows.Clear();
                d.Numbers[0] = 15 + flip++ % 3 * 20; // a new order each sync
                t.Sync();
                d.Numbers[0] = 30;
            });
        }

        [Fact]
        public void PressingTheSortAllocatesNothingOnceItHasRun()
        {
            var d = new Data();
            TableModel t = d.Make();
            t.SortBy(1, ChangeSource.Pointer);
            t.SortBy(1, ChangeSource.Pointer);
            t.SortBy(1, ChangeSource.Pointer);
            d.FormattedRows.Capacity = 100000;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                d.FormattedRows.Clear();
                t.SortBy(1, ChangeSource.Pointer);
                t.SortBy(1, ChangeSource.Pointer);
                t.SortBy(1, ChangeSource.Pointer);
            });
        }

        [Fact]
        public void ASortOfAThousandRowsIsRightAndStable()
        {
            var rnd = new Random(7);
            var values = new double[1000];
            for (int i = 0; i < values.Length; i++) values[i] = rnd.Next(0, 30);
            var t = new TableModel(() => values.Length, (int r, int k, CharBuffer b, ref string u) => b.AppendInt(r));
            t.AddColumn(0, "Row").SortWithKey(r => values[r]);
            t.Sync();
            t.SortBy(0, ChangeSource.Pointer);
            for (int r = 1; r < t.RowCount; r++)
            {
                double a = values[t.SourceRow(r - 1)], b = values[t.SourceRow(r)];
                Assert.True(a < b || a == b && t.SourceRow(r - 1) < t.SourceRow(r), "out of order at " + r);
            }
            t.SortBy(0, ChangeSource.Pointer);
            for (int r = 1; r < t.RowCount; r++)
            {
                double a = values[t.SourceRow(r - 1)], b = values[t.SourceRow(r)];
                Assert.True(a > b || a == b && t.SourceRow(r - 1) < t.SourceRow(r), "descending out of order at " + r);
            }
        }

        // ---- column resize ----

        [Fact]
        public void ATableThatDidNotAskForResizingRefusesIt()
        {
            TableModel t = new Data().Make();
            Assert.False(t.ColumnsResizable);
            Assert.False(t.ResizeColumn(1, 80, ChangeSource.Agent));
            Assert.False(t.BeginColumnDrag(1, 60));
            Assert.False(t.FitColumn(1, 40, ChangeSource.Pointer));
            Assert.Equal(0f, t.Columns[1].UserWidth);
        }

        [Fact]
        public void AResizedColumnTakesTheUsersWidthAndNeverLessThanTheMinimum()
        {
            TableModel t = new Data().Make(resizable: true);
            Assert.True(t.ResizeColumn(1, 80, ChangeSource.Agent));
            Assert.Equal(80f, t.Columns[1].UserWidth);
            Assert.True(t.ResizeColumn(1, 5, ChangeSource.Agent));
            Assert.Equal(30f, t.Columns[1].UserWidth);
            Assert.Equal(30f, t.MinColumnWidth);
        }

        [Fact]
        public void ASetToTheWidthItHasChangesNothing()
        {
            TableModel t = new Data().Make(resizable: true);
            t.ResizeColumn(1, 80, ChangeSource.Agent);
            int version = t.UserWidthVersion;
            Assert.False(t.ResizeColumn(1, 80, ChangeSource.Agent));
            Assert.False(t.ResizeColumn(1, float.NaN, ChangeSource.Agent));
            Assert.Equal(version, t.UserWidthVersion);
        }

        [Fact]
        public void ADragIsMeasuredFromTheWidthItBeganAtAndEndsWithOneEvent()
        {
            TableModel t = new Data().Make(resizable: true);
            var resized = new List<string>();
            t.ColumnResized += (c, s) => resized.Add(c.Key + ":" + s);
            Assert.True(t.BeginColumnDrag(1, 60));
            Assert.True(t.ResizingColumn);
            t.DragColumnBy(15);
            Assert.Equal(75f, t.Columns[1].UserWidth);
            t.DragColumnBy(-10);
            Assert.Equal(50f, t.Columns[1].UserWidth);
            t.DragColumnBy(-100);
            Assert.Equal(30f, t.Columns[1].UserWidth);
            Assert.Empty(resized);
            Assert.True(t.EndColumnDrag());
            Assert.False(t.ResizingColumn);
            Assert.Equal(new[] { "1:Pointer" }, resized);
        }

        [Fact]
        public void ADragThatChangedNothingRaisesNoEvent()
        {
            TableModel t = new Data().Make(resizable: true);
            int raised = 0;
            t.ColumnResized += (c, s) => raised++;
            t.BeginColumnDrag(1, 60);
            t.DragColumnBy(0);
            t.EndColumnDrag();
            Assert.Equal(0f, t.Columns[1].UserWidth); // the column still follows its width rule
            Assert.Equal(0, raised);
        }

        [Fact]
        public void AColumnNotResizableOrHiddenRefusesTheDrag()
        {
            var visible = new[] { true, true, true };
            var t = new TableModel(() => 2, (int r, int k, CharBuffer b, ref string u) => b.AppendInt(r)).WithResizableColumns().WithColumnState(k => visible[k], null);
            t.AddColumn(0, "A");
            t.AddColumn(1, "B").Resizable = false;
            t.AddColumn(2, "C");
            t.Sync();
            visible[2] = false;
            t.Sync();
            Assert.False(t.BeginColumnDrag(1, 50));
            Assert.False(t.BeginColumnDrag(2, 50));
            Assert.True(t.BeginColumnDrag(0, 50));
        }

        [Fact]
        public void OnlyOneDragIsOpenAtATimeAndNothingElseResizesDuringIt()
        {
            TableModel t = new Data().Make(resizable: true);
            Assert.True(t.BeginColumnDrag(0, 50));
            Assert.False(t.BeginColumnDrag(1, 50));
            Assert.False(t.ResizeColumn(1, 90, ChangeSource.Agent));
            Assert.False(t.FitColumn(1, 40, ChangeSource.Pointer));
            Assert.Same(t.Columns[0], t.DraggedColumn);
            t.EndColumnDrag();
            Assert.False(t.EndColumnDrag());
            Assert.False(t.DragColumnBy(5));
        }

        [Fact]
        public void TheUserWidthVersionAndAWidthsChangeAnnounceEveryWidthMove()
        {
            TableModel t = new Data().Make(resizable: true);
            TableChange seen = TableChange.None;
            t.Changed += c => seen |= c;
            int version = t.UserWidthVersion;
            t.BeginColumnDrag(1, 60);
            t.DragColumnBy(10);
            t.DragColumnBy(20);
            t.EndColumnDrag();
            Assert.Equal(version + 2, t.UserWidthVersion);
            Assert.True((seen & TableChange.Widths) != 0);
        }

        [Fact]
        public void ResetWidthsTakesBackTheUsersWidthsAndKeepingThemIsOptional()
        {
            TableModel t = new Data().Make(resizable: true);
            t.ResizeColumn(1, 90, ChangeSource.Agent);
            int widths = t.WidthVersion;
            t.ResetWidths(false);
            Assert.Equal(90f, t.Columns[1].UserWidth);
            Assert.True(t.WidthVersion > widths);
            int version = t.UserWidthVersion;
            t.ResetWidths();
            Assert.Equal(0f, t.Columns[1].UserWidth);
            Assert.True(t.UserWidthVersion > version);
        }

        [Fact]
        public void FittingAContentColumnHandsItBackToItsWidestCell()
        {
            TableModel t = new Data().Make(resizable: true);
            t.ResizeColumn(1, 90, ChangeSource.Agent);
            Assert.True(t.FitColumn(1, 55, ChangeSource.Pointer));
            Assert.Equal(0f, t.Columns[1].UserWidth);
            Assert.False(t.FitColumn(1, 55, ChangeSource.Pointer)); // nothing left to drop
        }

        [Fact]
        public void FittingAFixedColumnGivesItTheMeasuredWidth()
        {
            TableModel t = new Data().Make(resizable: true);
            Assert.True(t.FitColumn(2, 64, ChangeSource.Pointer));
            Assert.Equal(64f, t.Columns[2].UserWidth);
            Assert.False(t.FitColumn(2, float.NaN, ChangeSource.Pointer));
        }

        [Fact]
        public void EveryResizableHeaderHasAResizePartAndTheDraggedOneIsGrabbed()
        {
            TableModel t = new Data().Make(resizable: true);
            var parts = new List<PartDescription>();
            t.Describe(parts);
            Assert.Equal(3, parts.FindAll(p => p.Name.StartsWith("resize.")).Count);
            Assert.All(parts.FindAll(p => p.Name.StartsWith("resize.")), p => Assert.Equal(PartRole.Separator, p.Role));
            t.BeginColumnDrag(1, 50);
            parts.Clear();
            t.Describe(parts);
            Assert.Equal(PartFlags.Grabbed, parts.Find(p => p.Name == "resize.1").Flags);
            Assert.Equal(PartFlags.None, parts.Find(p => p.Name == "resize.0").Flags);
            Assert.Equal("resize Value", parts.Find(p => p.Name == "resize.1").Label);
        }

        [Fact]
        public void ATableWithNoOptionsDescribesNoResizeParts()
        {
            var parts = new List<PartDescription>();
            new Data().Make(sortable: false).Describe(parts);
            Assert.DoesNotContain(parts, p => p.Name.StartsWith("resize."));
        }

        [Fact]
        public void ADragMoveAllocatesNothing()
        {
            TableModel t = new Data().Make(resizable: true);
            t.BeginColumnDrag(1, 60);
            float at = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    at += 2;
                    t.DragColumnBy(at % 40 - 10);
                }
            });
            t.EndColumnDrag();
        }

        [Fact]
        public void ADragThatReturnsToTheWidthItBeganAtLeavesAColumnOnItsWidthRuleWithNoEvent()
        {
            TableModel t = new Data().Make(resizable: true);
            int raised = 0;
            t.ColumnResized += (c, s) => raised++;
            t.BeginColumnDrag(1, 60);
            t.DragColumnBy(30);
            Assert.Equal(90f, t.Columns[1].UserWidth);
            t.DragColumnBy(0);
            int version = t.UserWidthVersion;
            t.EndColumnDrag();
            Assert.Equal(0f, t.Columns[1].UserWidth); // not stuck at the press width
            Assert.True(t.UserWidthVersion > version); // the host sizes the column by its rule again
            Assert.Equal(0, raised);
        }

        [Fact]
        public void ADragThatReturnsToAUserWidthItBeganAtKeepsItAndRaisesNoEvent()
        {
            TableModel t = new Data().Make(resizable: true);
            t.ResizeColumn(1, 80, ChangeSource.Agent);
            int raised = 0;
            t.ColumnResized += (c, s) => raised++;
            t.BeginColumnDrag(1, 80);
            t.DragColumnBy(20);
            t.DragColumnBy(0);
            t.EndColumnDrag();
            Assert.Equal(80f, t.Columns[1].UserWidth);
            Assert.Equal(0, raised);
        }

        [Fact]
        public void ADragThatEndsAtAnotherWidthRaisesOneEventAndKeepsIt()
        {
            TableModel t = new Data().Make(resizable: true);
            int raised = 0;
            t.ColumnResized += (c, s) => raised++;
            t.BeginColumnDrag(1, 60);
            t.DragColumnBy(30);
            t.DragColumnBy(10);
            t.EndColumnDrag();
            Assert.Equal(70f, t.Columns[1].UserWidth);
            Assert.Equal(1, raised);
        }

        [Fact]
        public void ANumberThatIsNotOneSortsLastDescendingToo()
        {
            var values = new[] { 3.0, double.NaN, 1.0, double.NaN };
            var t = new TableModel(() => 4, (int r, int k, CharBuffer b, ref string u) => b.AppendInt(r));
            t.AddColumn(0, "A").SortWithKey(r => values[r]);
            t.Sync();
            t.SortBy(0, ChangeSource.Pointer);
            Assert.Equal("2,0,1,3", Col(t, 0));
            t.SortBy(0, ChangeSource.Pointer);
            Assert.True(t.SortDescending);
            Assert.Equal("0,2,1,3", Col(t, 0)); // the NaNs last, in the owner's order
        }

        [Fact]
        public void ACellRangeIsClearedWhenASortMovesTheRowsButSelectedRowsFollowTheirRows()
        {
            TableModel t = new Data().Make();
            t.Selection.ToggleRow(4, ChangeSource.Agent);
            t.Selection.SelectCells(0, 1, 2, 1, ChangeSource.Pointer);
            Assert.True(t.Selection.HasRange);
            TableChange seen = TableChange.None;
            t.Changed += c => seen |= c;
            t.SortBy(1, ChangeSource.Pointer);
            Assert.False(t.Selection.HasRange);
            Assert.True((seen & TableChange.Selection) != 0);
            Assert.True(t.Selection.IsRowSelected(5));
            t.Selection.SelectCells(0, 1, 2, 1, ChangeSource.Pointer);
            t.ClearSort(ChangeSource.Pointer);
            Assert.False(t.Selection.HasRange);
        }

        [Fact]
        public void ACellRangeStaysWhenASyncLeavesTheOrderAsItWas()
        {
            TableModel t = new Data().Make();
            t.SortBy(1, ChangeSource.Pointer);
            t.Selection.SelectCells(0, 1, 2, 1, ChangeSource.Pointer);
            t.Sync();
            Assert.True(t.Selection.HasRange);
        }

        [Fact]
        public void SyncingASortableTableThatIsNotSortedAllocatesNothing()
        {
            var d = new Data();
            TableModel t = d.Make();
            d.FormattedRows.Capacity = 100000; // the fixture's own log must not grow
            for (int i = 0; i < 10; i++) t.Sync();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 100; i++) t.Sync();
            });
            t.SortBy(1, ChangeSource.Pointer);
            t.ClearSort(ChangeSource.Pointer);
            for (int i = 0; i < 10; i++) t.Sync();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 100; i++) t.Sync();
            });
        }
    }
}
