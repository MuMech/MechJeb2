#if !CSHARP_7_3
#nullable disable
#endif
using System;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// A highlight over the cells of a grid (ui-sdk's roving focus over a 2-D list), without Unity: <see cref="ListNav"/>'s 2-D
    /// sibling. It is a primitive that a model holds (<see cref="ChoiceModel"/> on a grid, <see cref="ToggleGroupModel"/>); its keys
    /// serve the agent bridge and the tests, and no view routes the arrows to it (the arrows stay KSP's camera keys).
    /// <list type="bullet">
    /// <item>Cells are 0 to the count the constructor's delegate gives, laid out row by row in as many columns as the columns
    /// delegate gives (at least 1); the last row may be short. A cell the skip delegate names is never highlighted. -1 is "no
    /// highlight".</item>
    /// <item>Left/Right move one cell along the row, Up/Down one row along the column; there is no wrap: at an edge a move changes
    /// nothing (false). A move over skipped cells goes on in its direction to the next cell that can be highlighted, and stays when
    /// the line has none.</item>
    /// <item>Down from a column the last, short row lacks goes to that row's last cell; Up and Down never leave the grid.</item>
    /// <item>Home and End go to the first and last cell of the highlighted row that can be highlighted.</item>
    /// <item>From no highlight, any move goes to the first cell that can be highlighted.</item>
    /// <item><see cref="Set"/> and the moves raise <see cref="HighlightChanged"/> with their reason when the cell changed;
    /// <see cref="Reset"/> sets it without an event.</item>
    /// <item>Nothing here allocates: the delegates are made once by the owner.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the highlight over a grid's cells (the model that holds it describes the grid)")]
    public sealed class GridNav
    {
        readonly Func<int> count;
        readonly Func<int> columns;
        readonly Func<int, bool> skip;

        /// <param name="count">The cells now (asked on each move).</param>
        /// <param name="columns">The cells of a full row (at least 1 is used).</param>
        /// <param name="skip">Cells that can't be highlighted (null: none).</param>
        public GridNav(Func<int> count, Func<int> columns, Func<int, bool> skip = null)
        {
            this.count = count ?? throw new ArgumentNullException(nameof(count));
            this.columns = columns ?? throw new ArgumentNullException(nameof(columns));
            this.skip = skip;
        }

        /// <summary>The cells now.</summary>
        public int Count => Math.Max(0, count());

        /// <summary>The cells of a full row.</summary>
        public int Columns => Math.Max(1, columns());

        /// <summary>The rows now (the last may be short).</summary>
        public int Rows => (Count + Columns - 1) / Columns;

        /// <summary>The highlighted cell (-1: none).</summary>
        public int Highlight { get; private set; } = -1;

        /// <summary>The highlighted cell's row (-1: none).</summary>
        public int Row => Highlight < 0 ? -1 : Highlight / Columns;

        /// <summary>The highlighted cell's column (-1: none).</summary>
        public int Column => Highlight < 0 ? -1 : Highlight % Columns;

        /// <summary>Why the highlight last changed through <see cref="Set"/> or a move.</summary>
        public ChangeReason LastReason { get; private set; }

        /// <summary>The highlight moved (through <see cref="Set"/> or a move, not <see cref="Reset"/>), with the reason.</summary>
        public event Action<ChangeReason> HighlightChanged;

        /// <summary>Whether a cell exists and isn't skipped.</summary>
        public bool CanHighlight(int cell) => cell >= 0 && cell < Count && (skip == null || !skip(cell));

        /// <summary>The first cell that can be highlighted (-1: none).</summary>
        public int FirstCell()
        {
            int n = Count;
            for (int c = 0; c < n; c++)
                if (skip == null || !skip(c)) return c;
            return -1;
        }

        /// <summary>
        /// Where a move of <paramref name="dRow"/> rows and <paramref name="dColumn"/> columns from <paramref name="from"/> (-1: none)
        /// goes; <paramref name="from"/> itself when it can't move. Either delta is -1, 0 or 1 (a move is one cell or one row).
        /// </summary>
        public int Target(int from, int dRow, int dColumn)
        {
            int n = Count, cols = Columns;
            if (dRow == 0 && dColumn == 0) return from;
            if (from < 0 || from >= n) return FirstCell();
            int row = from / cols, col = from % cols;
            int r = row + dRow, c = col + dColumn;
            while (true)
            {
                if (r < 0 || r >= Rows || c < 0 || c >= cols) return from;
                int cell = r * cols + c;
                // a short last row: the column it lacks ends at the row's last cell
                if (cell >= n)
                {
                    if (dRow == 0) return from;
                    cell = n - 1;
                    if (cell / cols != r) return from;
                    c = cell % cols;
                }
                if (skip == null || !skip(cell)) return cell;
                r += dRow;
                c += dColumn;
            }
        }

        /// <summary>Moves one cell left (-1) or right (1). True when it moved.</summary>
        public bool MoveColumn(int by, ChangeReason reason = ChangeReason.ListNavigation) => Set(Target(Highlight, 0, by < 0 ? -1 : 1), reason);

        /// <summary>Moves one row up (-1) or down (1). True when it moved.</summary>
        public bool MoveRow(int by, ChangeReason reason = ChangeReason.ListNavigation) => Set(Target(Highlight, by < 0 ? -1 : 1, 0), reason);

        /// <summary>
        /// The first cell of <paramref name="from"/>'s row that can be highlighted (Home's target): the first cell of the grid with no
        /// <paramref name="from"/>, <paramref name="from"/> itself when its row has none.
        /// </summary>
        public int StartOf(int from)
        {
            if (from < 0 || from >= Count) return FirstCell();
            int cols = Columns, start = from / cols * cols;
            for (int c = start; c < start + cols && c < Count; c++)
                if (CanHighlight(c)) return c;
            return from;
        }

        /// <summary>The last cell of <paramref name="from"/>'s row that can be highlighted (End's target); see <see cref="StartOf"/>.</summary>
        public int EndOf(int from)
        {
            if (from < 0 || from >= Count) return FirstCell();
            int cols = Columns, start = from / cols * cols;
            for (int c = Math.Min(start + cols, Count) - 1; c >= start; c--)
                if (CanHighlight(c)) return c;
            return from;
        }

        /// <summary>Highlights the first cell of the highlighted row that can be (Home). True when it moved.</summary>
        public bool RowStart(ChangeReason reason = ChangeReason.ListNavigation) => Set(StartOf(Highlight), reason);

        /// <summary>Highlights the last cell of the highlighted row that can be (End). True when it moved.</summary>
        public bool RowEnd(ChangeReason reason = ChangeReason.ListNavigation) => Set(EndOf(Highlight), reason);

        /// <summary>
        /// Where a key moves the highlight from <paramref name="from"/> (a pure lookup: the four arrows, Home, End); <paramref name="from"/>
        /// itself for another key or when it can't move.
        /// </summary>
        public int KeyTarget(int from, PartKey key)
        {
            switch (key)
            {
                case PartKey.Left: return Target(from, 0, -1);
                case PartKey.Right: return Target(from, 0, 1);
                case PartKey.Up: return Target(from, -1, 0);
                case PartKey.Down: return Target(from, 1, 0);
                case PartKey.Home: return StartOf(from);
                case PartKey.End: return EndOf(from);
                default: return from;
            }
        }

        /// <summary>
        /// A key on the grid: the four arrows, Home and End. True when the highlight moved; false for another key, an edge or no cell.
        /// </summary>
        public bool Key(PartKey key, ChangeReason reason = ChangeReason.ListNavigation)
        {
            return IsGridKey(key) && Set(KeyTarget(Highlight, key), reason);
        }

        /// <summary>Whether <paramref name="key"/> is one the grid reads (the four arrows, Home, End).</summary>
        public static bool IsGridKey(PartKey key) =>
            key == PartKey.Left || key == PartKey.Right || key == PartKey.Up || key == PartKey.Down || key == PartKey.Home || key == PartKey.End;

        /// <summary>Highlights <paramref name="cell"/> (-1: none) and raises <see cref="HighlightChanged"/>. False when it is the highlight already, or a cell that can't be highlighted.</summary>
        public bool Set(int cell, ChangeReason reason)
        {
            if (cell == Highlight || cell != -1 && !CanHighlight(cell)) return false;
            Highlight = cell;
            LastReason = reason;
            HighlightChanged?.Invoke(reason);
            return true;
        }

        /// <summary>Sets the highlight with no check and no event (-1: none).</summary>
        public void Reset(int cell = -1) => Highlight = cell;
    }
}
