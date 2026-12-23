#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest, whose build would fail on
// a Unity type. Widgets' behaviour lives here and is tested without KSP; KodeKit's factories only draw it.
namespace KodeKit.Headless
{
    /// <summary>How a table column's width is decided.</summary>
    public enum TableWidthRule
    {
        /// <summary>A fixed width (<see cref="TableColumn.Width"/>, in layout units), whatever the texts.</summary>
        Fixed,

        /// <summary>
        /// As wide as its header and its widest cell so far (<see cref="TableColumn.ContentChars"/>), never narrower than
        /// <see cref="TableColumn.Width"/>: it only grows, so changing values never lay the table out again.
        /// </summary>
        Content
    }

    /// <summary>Where the parts of a row stand in its height.</summary>
    public enum VerticalAlign { Top, Middle, Bottom }

    /// <summary>Where a table column's header and cells sit in it, and its Markdown copy's alignment.</summary>
    public enum TableAlignment
    {
        /// <summary>At the right end: numbers, whose digits then line up (the default).</summary>
        Right,

        /// <summary>At the left end: names and other text, where leading spaces show as an indent.</summary>
        Left,

        /// <summary>In the middle.</summary>
        Center
    }

    /// <summary>What a <see cref="TableModel.Sync"/> changed, for the host that draws it.</summary>
    [Flags]
    public enum TableChange
    {
        None = 0,

        /// <summary>The cells that exist: the row count, a column shown or hidden, a header's text (<see cref="TableModel.ShapeVersion"/>).</summary>
        Shape = 1,

        /// <summary>The cells' texts were formatted again.</summary>
        Values = 2,

        /// <summary>A content column's <see cref="TableColumn.ContentChars"/> changed: the host measures it again.</summary>
        Widths = 4,

        /// <summary>The highlighted row (<see cref="TableModel.Highlight"/>).</summary>
        Highlight = 8,

        /// <summary>The selection (<see cref="TableModel.Selection"/>).</summary>
        Selection = 16,

        /// <summary>The rows are in another order (<see cref="TableModel.OrderVersion"/>): a sort was set or cleared, or the values sorted differently.</summary>
        Order = 32,

        /// <summary>A row was emphasised or no longer is (<see cref="TableModel.IsEmphasised"/>).</summary>
        Emphasis = 64
    }

    /// <summary>
    /// Formats the cell of row <paramref name="row"/> in the column whose key is <paramref name="key"/>: the value into
    /// <paramref name="value"/> (empty, reused), and its unit, which starts as the column's <see cref="TableColumn.Unit"/>, into
    /// <paramref name="unit"/> (a constant string: nothing is allocated per cell).
    /// </summary>
    public delegate void TableCellFormat(int row, int key, CharBuffer value, ref string unit);

    /// <summary>One column of a <see cref="TableModel"/>: its key, header, unit, visibility and width rule.</summary>
    [NotAWidget("data: a column of a TableModel, which describes it")]
    public sealed class TableColumn
    {
        internal readonly List<CharBuffer> Cells = new List<CharBuffer>();
        internal readonly List<int> ValueLengths = new List<int>();

        internal TableColumn(int index, int key, string header, TableWidthRule rule, float width, string unit)
        {
            Index = index;
            Key = key;
            Header = header ?? "";
            WidthRule = rule;
            Width = width;
            Unit = unit;
        }

        /// <summary>The column's place in <see cref="TableModel.Columns"/>.</summary>
        public int Index { get; }

        /// <summary>The owner's id of the column (an enum value), passed to the formatter and the owner's callbacks.</summary>
        public int Key { get; }

        /// <summary>A name for the column's objects (null: its key), and its description's label when its header is empty.</summary>
        public string Name { get; set; }

        /// <summary>The header's text as shown (pulled from the owner at each sync when the table has a header source).</summary>
        public string Header { get; internal set; }

        /// <summary>What the column means, for a tooltip (null: none).</summary>
        public string Tooltip { get; set; }

        /// <summary>The unit its cells start with (the formatter can change it per cell); null or empty: none.</summary>
        public string Unit { get; set; }

        public TableWidthRule WidthRule { get; }

        /// <summary>
        /// Where its header and cells sit: <see cref="TableAlignment.Right"/> (numbers) unless set; a text column is
        /// <see cref="TableAlignment.Left"/>. Set it while the table is made: the grid reads it when it is built. The Markdown copy
        /// follows it.
        /// </summary>
        public TableAlignment Alignment { get; set; } = TableAlignment.Right;

        /// <summary>A fixed column's width; a content column's least width (layout units).</summary>
        public float Width { get; }

        /// <summary>The widest cell so far, in characters (value and unit, markup left out); 0 after its header changed.</summary>
        public int ContentChars { get; internal set; }

        /// <summary>Shown (pulled from the owner at each sync when the table has a visibility source).</summary>
        public bool Visible { get; internal set; } = true;

        /// <summary>Whether the copies (<see cref="TableModel.CopyRows"/>, <see cref="TableModel.CopyMarkdown"/>) write it (false: a column of buttons).</summary>
        public bool Copied { get; set; } = true;

        /// <summary>Whether <see cref="TableModel.Hide"/> may hide it (a table's key column stays).</summary>
        public bool Hideable { get; set; } = true;

        internal Comparison<int> Compare;

        // set by SortWithKey: whether a row has no number (NaN); such rows go last in either direction
        internal Func<int, bool> Unordered;

        /// <summary>Whether the table sorts by this column (<see cref="SortWith"/> gave it a comparison).</summary>
        public bool Sortable => Compare != null;

        /// <summary>
        /// Makes the column sortable: <paramref name="compare"/> orders two rows of the owner's data, given as the row indexes the
        /// owner's formatter gets (negative: the first comes first, as <see cref="Comparison{T}"/>). Ties keep the source order.
        /// Set once while the table is made; returns the column.
        /// </summary>
        public TableColumn SortWith(Comparison<int> compare)
        {
            Compare = compare;
            Unordered = null;
            return this;
        }

        /// <summary>Makes the column sortable by a number the owner gives per row (smallest first); a NaN sorts last, ascending and descending.</summary>
        public TableColumn SortWithKey(Func<int, double> key)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            Unordered = r => double.IsNaN(key(r));
            Compare = (a, b) =>
            {
                double x = key(a), y = key(b);
                bool nx = double.IsNaN(x), ny = double.IsNaN(y);
                return nx || ny ? (nx ? 1 : 0) - (ny ? 1 : 0) : x.CompareTo(y);
            };
            return this;
        }

        /// <summary>Whether the user may drag the column's width (<see cref="TableModel.WithResizableColumns"/> must be on); false: a column of buttons.</summary>
        public bool Resizable { get; set; } = true;

        /// <summary>The width the user dragged the column to, in layout units; 0: none, the width rule decides. Overrides the rule until <see cref="TableModel.ResetWidths()"/>.</summary>
        public float UserWidth { get; internal set; }
    }

    /// <summary>
    /// A table of rows × columns without Unity: the behaviour of MechJeb's Delta-V Stats grid and PSG Stages table, which KodeKit
    /// draws. The owner gives the row count, the cell formatter, and optionally a source version, the highlighted row, the columns'
    /// visibility and headers, the rows' keys and what hiding a column does; <see cref="Sync"/> pulls them (once a refresh) and
    /// formats the cells into reused buffers.
    /// <list type="bullet">
    /// <item>Columns are added once (<see cref="AddColumn"/>), in display order; a column's key is the owner's id for it.</item>
    /// <item>The shape (row count, visible columns, header texts) has a version, <see cref="ShapeVersion"/>, bumped when it
    /// changes: the host makes or shows cells then, and draws the values otherwise.</item>
    /// <item>Only visible columns are formatted. Without a source version the cells are formatted at every sync (live values);
    /// with one, only when it or the shape changed.</item>
    /// <item>A cell is its value, then, when its unit is not empty, <see cref="UnitMarkup"/> and the unit (KodeKit dims the unit
    /// with a TMP tag). Formatting allocates nothing: each cell keeps its buffer.</item>
    /// <item>A content column's width only grows: <see cref="TableColumn.ContentChars"/> is its widest cell so far, reset when
    /// its header changes (and by <see cref="ResetWidths"/>).</item>
    /// <item>The highlighted row (<see cref="Highlight"/>, -1 for none) is the owner's: a value outside the rows highlights none.</item>
    /// <item>Emphasised rows (<see cref="WithEmphasis"/>: a heading, a total) are the owner's, read with the cells, so a row's
    /// emphasis always matches its values; KodeKit draws them bold. The copies write them as plain text.</item>
    /// <item><see cref="Hide"/> hides a column through the owner (Delta-V Stats: a click on its header); a column that isn't
    /// hideable, or a table without a hide callback, refuses.</item>
    /// <item>The selection (<see cref="Selection"/>: rows toggled, a cell range) is kept by row key; rows that vanish leave it.
    /// <see cref="CopyText"/> writes the selected cells as shown, tab and newline separated; <see cref="CopyRows"/> (a Copy button)
    /// every row's when nothing is selected; <see cref="CopyMarkdown"/> the same rows as a Markdown table.</item>
    /// <item><see cref="Changed"/> fires with what changed, whoever changed it.</item>
    /// <item>Sorting is opt-in per column (<see cref="TableColumn.SortWith"/>). <see cref="SortBy"/> cycles a column ascending,
    /// descending, none, and another column starts ascending. The rows then show in a permutation the model keeps
    /// (<see cref="SourceRow"/>, <see cref="DisplayRow"/>): everything the table hands out (<see cref="Cell"/>, <see cref="Highlight"/>,
    /// the selection, <see cref="RowCount"/>'s rows, the copies, the description) is in the shown order, and everything the owner
    /// gives or is given as a row (the formatter's row, the row keys, the highlight source, the comparison) is its own row. Ties keep
    /// the owner's order, also when descending. The order is made again whenever the cells are formatted, by a stable merge sort
    /// over arrays reused once they are big enough: no garbage after the first sort of a table that doesn't grow.</item>
    /// <item>Column resize is opt-in (<see cref="WithResizableColumns"/>): a dragged width (<see cref="BeginColumnDrag"/>,
    /// <see cref="DragColumnBy"/>, <see cref="EndColumnDrag"/>, or <see cref="ResizeColumn"/>) is a <see cref="TableColumn.UserWidth"/>,
    /// never below <see cref="MinColumnWidth"/>, that overrides the width rule until <see cref="ResetWidths()"/>;
    /// <see cref="FitColumn"/> (a double-click on the edge) hands a content column back to its widest cell, and gives a fixed one the
    /// width the view measured.</item>
    /// </list>
    /// </summary>
    public sealed class TableModel : IDescribeParts, IAgentControl
    {
        // ---- the agent bridge: a table, its visible headers as the items, its rows (tab-separated, "(selected)" marked, the first 4000
        // characters) as the value; select <row>, hide <header>, and sort <header> [asc|desc|none] and resize <header> <width> when a
        // column opted in (resize fit is the grid's: it measures the cells as drawn) ----

        string IAgentControl.Kind(CommitTarget target) => "table";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "table";
            into.Label = Label;
            var cols = new List<string>();
            for (int i = 0; i < Columns.Count; i++)
                if (Columns[i].Visible) cols.Add(Columns[i].Header ?? Columns[i].Name ?? "");
            var rows = new StringBuilder();
            for (int row = 0; row < RowCount && rows.Length < 4000; row++)
            {
                if (row > 0) rows.Append('\n');
                bool first = true;
                for (int col = 0; col < Columns.Count; col++)
                {
                    if (!Columns[col].Visible) continue;
                    if (!first) rows.Append('\t');
                    first = false;
                    string cell = Cell(row, col).ToString();
                    if (!string.IsNullOrEmpty(UnitMarkup)) cell = cell.Replace(UnitMarkup, " ");
                    rows.Append(AgentControl.Clean(cell));
                }
                if (Selection.IsRowSelected(row)) rows.Append("\t(selected)");
            }
            into.Items = cols.ToArray();
            into.Value = rows.ToString();
            // select and hide, and sort and resize when a column opted in
            bool sort = false;
            for (int i = 0; i < Columns.Count; i++) sort |= Columns[i].Sortable;
            if (sort && ColumnsResizable) into.Actions = new[] { "select", "hide", "sort", "resize" };
            else if (sort) into.Actions = new[] { "select", "hide", "sort" };
            else into.Actions = ColumnsResizable ? new[] { "select", "hide", "resize" } : new[] { "select", "hide" };
        }

        /// <summary>
        /// Where each shown column's header and cells sit, a letter each in the order of the agent's items: r (right), l (left) or c (centre).
        /// </summary>
        public string AlignmentLetters()
        {
            var s = new StringBuilder(Columns.Count);
            for (int i = 0; i < Columns.Count; i++)
                if (Columns[i].Visible)
                    s.Append(Columns[i].Alignment == TableAlignment.Right ? 'r' : Columns[i].Alignment == TableAlignment.Left ? 'l' : 'c');
            return s.ToString();
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = AgentRun(action, args, source);
            return true;
        }

        string AgentRun(string action, string[] args, ChangeSource source)
        {
            if (args.Length < 1)
            {
                if (action == "sort") return "sort takes a column's header, then asc, desc or none (omitted: the next in the press's cycle)";
                if (action == "resize") return "resize takes a column's header, then a width in layout units or fit";
                if (action == "hide") return "hide takes a column's header";
                if (action == "select") return "select takes a row number";
                return "a table takes select, hide, sort or resize";
            }
            if (action == "select")
            {
                if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int row) || row < 0 || row >= RowCount)
                    return "no row " + args[0] + " (" + RowCount + " rows)";
                // selects (adds the row to the selection); a row already selected stays selected
                Selection.SelectRows(row, row, source);
                return null;
            }
            if (action == "hide")
            {
                for (int i = 0; i < Columns.Count; i++)
                    if (Columns[i].Visible && string.Equals(Columns[i].Header ?? Columns[i].Name, args[0], StringComparison.OrdinalIgnoreCase))
                        return Hide(i, source) ? null : "the column can't be hidden";
                return "no visible column \"" + args[0] + "\"";
            }
            if (action == "sort")
            {
                // a header's text, then asc, desc or none (omitted: the next in the press's cycle)
                int col = VisibleColumn(args[0]);
                if (col < 0) return "no visible column \"" + args[0] + "\"";
                string how = args.Length > 1 ? args[1].ToLowerInvariant() : null;
                if (how == null) return SortBy(col, source) ? null : "the column is not sortable";
                if (how == "none") return ClearSort(source) || !IsSorted ? null : "the sort stays";
                if (how != "asc" && how != "desc") return "sort takes a header and asc, desc or none";
                return SetSort(col, how == "desc", source) ? null : "the column is not sortable";
            }
            if (action == "resize")
            {
                // a header's text, then a width in layout units ("fit" is the grid's, which measures the header and cells as drawn)
                int col = VisibleColumn(args[0]);
                if (col < 0) return "no visible column \"" + args[0] + "\"";
                if (args.Length > 1 && args[1] == "fit") return "the column can't be fitted here (fit needs the drawn grid)";
                if (args.Length < 2 || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float width)) return "resize takes a header and a width or fit";
                return ResizeColumn(col, width, source) ? null : "the column can't be resized to " + args[1];
            }
            return "a table takes select, hide, sort or resize";
        }

        /// <summary>The visible column whose header (or name) is <paramref name="header"/>, case-insensitive; -1: none.</summary>
        public int VisibleColumn(string header)
        {
            for (int i = 0; i < Columns.Count; i++)
                if (Columns[i].Visible && string.Equals(Columns[i].Header ?? Columns[i].Name, header, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        readonly Func<int> rowCount;
        readonly TableCellFormat format;
        readonly List<TableColumn> columns = new List<TableColumn>();
        Func<long> version;
        Func<int> highlight;
        Func<int, bool> emphasis;
        bool[] emphasised = new bool[0]; // by shown row, made with the cells
        Func<int, bool> visible;
        Func<int, string> header;
        Func<int, long> rowKey;
        Action<int, ChangeSource> hide;
        long formattedVersion;
        bool formatted, dirty;

        // the sort: the column index (-1: none), the shown order (display row -> owner's row, valid while orderCount == RowCount),
        // its inverse, and the spare arrays the merge sort works in
        int sortColumn = -1;
        bool sortDescending, orderStale;
        int[] order = new int[0], rank = new int[0], workA = new int[0], workB = new int[0];
        int orderCount;

        public TableModel(Func<int> rowCount, TableCellFormat format)
        {
            this.rowCount = rowCount ?? throw new ArgumentNullException(nameof(rowCount));
            this.format = format ?? throw new ArgumentNullException(nameof(format));
            Selection = new TableSelection(this);
        }

        // ---- the owner's sources, set once while the table is made ----

        /// <summary>The source's version: cells are formatted again only when it changes (or the shape does).</summary>
        public TableModel WithVersion(Func<long> source)
        {
            version = source;
            return this;
        }

        /// <summary>The highlighted row (-1: none), pulled at each sync.</summary>
        public TableModel WithHighlight(Func<int> row)
        {
            highlight = row;
            return this;
        }

        /// <summary>
        /// Whether a row of the owner's is emphasised (a heading, a subtotal: drawn bold), read for every row whenever the cells are
        /// formatted, so with a source version it is read again only when the version changes.
        /// </summary>
        public TableModel WithEmphasis(Func<int, bool> row)
        {
            emphasis = row;
            return this;
        }

        /// <summary>Whether the table has an emphasis source (<see cref="WithEmphasis"/>): the host then sizes its columns for bold text.</summary>
        public bool HasEmphasis => emphasis != null;

        /// <summary>Whether a shown row is emphasised (false outside the rows, and for every row of a table without an emphasis source).</summary>
        public bool IsEmphasised(int row) => row >= 0 && row < RowCount && row < emphasised.Length && emphasised[row];

        /// <summary>Each column's visibility and header text by key, pulled at each sync (null: the column's own).</summary>
        public TableModel WithColumnState(Func<int, bool> isVisible, Func<int, string> headerText)
        {
            visible = isVisible;
            header = headerText;
            return this;
        }

        /// <summary>A key per row, so the selection follows a row when rows above it come or go (default: the row's index).</summary>
        public TableModel WithRowKeys(Func<int, long> key)
        {
            rowKey = key;
            return this;
        }

        /// <summary>What hiding a column does (by its key); without it <see cref="Hide"/> refuses.</summary>
        public TableModel WithHide(Action<int, ChangeSource> hideColumn)
        {
            hide = hideColumn;
            return this;
        }

        public TableColumn AddColumn(int key, string headerText, TableWidthRule rule = TableWidthRule.Content, float width = 0, string unit = null)
        {
            var c = new TableColumn(columns.Count, key, headerText, rule, width, unit);
            columns.Add(c);
            dirty = true;
            return c;
        }

        // ---- state ----

        /// <summary>What the table is called, for <see cref="IDescribeParts"/>.</summary>
        public string Label { get; set; }

        /// <summary>Inserted between a cell's value and a non-empty unit (null: nothing).</summary>
        public string UnitMarkup { get; set; }

        public IReadOnlyList<TableColumn> Columns => columns;

        public int RowCount { get; private set; }

        /// <summary>The highlighted row, -1 for none.</summary>
        public int Highlight { get; private set; } = -1;

        /// <summary>Bumped whenever the shape changes (row count, a column shown or hidden, a header's text).</summary>
        public int ShapeVersion { get; private set; }

        public TableSelection Selection { get; }

        // ---- sorting ----

        /// <summary>The column index the rows are sorted by, -1 for none.</summary>
        public int SortColumn => sortColumn;

        /// <summary>The <see cref="TableColumn.Key"/> of the sorted column; -1 when <see cref="IsSorted"/> is false.</summary>
        public int SortKey => sortColumn >= 0 ? columns[sortColumn].Key : -1;

        /// <summary>Whether a sort is set.</summary>
        public bool IsSorted => sortColumn >= 0;

        /// <summary>True when the sort is descending (meaningless while none is set).</summary>
        public bool SortDescending => sortColumn >= 0 && sortDescending;

        /// <summary>Bumped whenever the shown order changes.</summary>
        public int OrderVersion { get; private set; }

        /// <summary>
        /// The owner's row that is shown as row <paramref name="row"/> (the same index while no sort is set, or before the first sort has
        /// run). The formatter, the row keys and a row card's owner want this one.
        /// </summary>
        public int SourceRow(int row) => sortColumn >= 0 && row >= 0 && row < orderCount && orderCount == RowCount ? order[row] : row;

        /// <summary>The shown row of the owner's row <paramref name="sourceRow"/>: the inverse of <see cref="SourceRow"/>.</summary>
        public int DisplayRow(int sourceRow) => sortColumn >= 0 && sourceRow >= 0 && sourceRow < orderCount && orderCount == RowCount ? rank[sourceRow] : sourceRow;

        /// <summary>
        /// A press on a column's header: that column ascending; on the sorted column, ascending then descending then none. Runs a sync, so the
        /// cells are in their new order on return. False when the column doesn't exist or isn't sortable.
        /// </summary>
        public bool SortBy(int column, ChangeSource source)
        {
            if (column < 0 || column >= columns.Count || !columns[column].Sortable) return false;
            if (column != sortColumn) return SetSort(column, false, source);
            return sortDescending ? ClearSort(source) : SetSort(column, true, source);
        }

        /// <summary>Sorts by a column in a direction. False when the column doesn't exist or isn't sortable.</summary>
        public bool SetSort(int column, bool descending, ChangeSource source)
        {
            if (column < 0 || column >= columns.Count || !columns[column].Sortable) return false;
            sortColumn = column;
            sortDescending = descending;
            return Resorted(source);
        }

        /// <summary>Back to the owner's order. False when no sort was set.</summary>
        public bool ClearSort(ChangeSource source)
        {
            if (sortColumn < 0) return false;
            sortColumn = -1;
            sortDescending = false;
            return Resorted(source);
        }

        bool Resorted(ChangeSource source)
        {
            LastSource = source;
            orderStale = true;
            dirty = true;
            Sync();
            return true;
        }

        // ---- column widths ----

        bool resizable;
        float minColumnWidth = 24, dragStart;
        TableColumn dragged;
        float pressUserWidth;

        /// <summary>Lets the user drag a column's width (a drag zone on each header's edge); <paramref name="minWidth"/> is the narrowest (layout units).</summary>
        public TableModel WithResizableColumns(float minWidth = 24)
        {
            resizable = true;
            minColumnWidth = minWidth > 0 && !float.IsInfinity(minWidth) ? minWidth : 24;
            return this;
        }

        /// <summary>Whether the user may resize the columns that are <see cref="TableColumn.Resizable"/>.</summary>
        public bool ColumnsResizable => resizable;

        /// <summary>The narrowest a column may be dragged to.</summary>
        public float MinColumnWidth => minColumnWidth;

        /// <summary>Bumped whenever a column's <see cref="TableColumn.UserWidth"/> changes (a drag move, a fit, a reset): the host sizes the columns again.</summary>
        public int UserWidthVersion { get; private set; }

        /// <summary>Whether a column drag is open.</summary>
        public bool ResizingColumn => dragged != null;

        /// <summary>The column being dragged, or null.</summary>
        public TableColumn DraggedColumn => dragged;

        /// <summary>A column's width was set by the user (a drag's release, <see cref="ResizeColumn"/>, <see cref="FitColumn"/>), once per gesture.</summary>
        public event Action<TableColumn, ChangeSource> ColumnResized;

        bool CanResize(int column) => resizable && column >= 0 && column < columns.Count && columns[column].Resizable && columns[column].Visible;

        /// <summary>
        /// Sets a column's width as the user's (at least <see cref="MinColumnWidth"/>), once. False when columns aren't resizable, the
        /// column isn't shown or can't be, the width isn't a number, or it is the width already.
        /// </summary>
        public bool ResizeColumn(int column, float width, ChangeSource source)
        {
            if (!CanResize(column) || dragged != null || !SetUserWidth(columns[column], width)) return false;
            LastSource = source;
            ColumnResized?.Invoke(columns[column], source);
            return true;
        }

        /// <summary>
        /// A drag on a column's edge begins; <paramref name="currentWidth"/> is the width it has now (the view's measure), where the drag
        /// is counted from. False when one is open or the column can't be resized.
        /// </summary>
        public bool BeginColumnDrag(int column, float currentWidth)
        {
            if (dragged != null || !CanResize(column) || float.IsNaN(currentWidth)) return false;
            dragged = columns[column];
            dragStart = currentWidth;
            pressUserWidth = dragged.UserWidth;
            return true;
        }

        /// <summary>The pointer is <paramref name="units"/> from where it pressed (right is wider): the width that gives. Allocates nothing. False outside a drag.</summary>
        public bool DragColumnBy(float units)
        {
            if (dragged == null || float.IsNaN(units)) return false;
            // a drag that has not moved the edge sets nothing: the column keeps following its width rule
            if (dragged.UserWidth == 0 && Math.Max(minColumnWidth, dragStart + units) == dragStart) return true;
            SetUserWidth(dragged, dragStart + units);
            return true;
        }

        /// <summary>
        /// The drag ends: <see cref="ColumnResized"/> once when the width at the end differs from the one at the press. A column that
        /// followed its width rule and is back at the width it had at the press follows the rule again (no user width, no event). False
        /// when none was open.
        /// </summary>
        public bool EndColumnDrag(ChangeSource source = ChangeSource.Pointer)
        {
            if (dragged == null) return false;
            TableColumn c = dragged;
            dragged = null;
            if (pressUserWidth == 0 && c.UserWidth != 0 && c.UserWidth == dragStart)
            {
                c.UserWidth = 0;
                Widened();
                return true;
            }
            if (c.UserWidth == pressUserWidth) return true;
            LastSource = source;
            ColumnResized?.Invoke(c, source);
            return true;
        }

        /// <summary>
        /// A double-click on a column's edge: the column fits its content. A content column drops its user width and follows its widest
        /// cell again; a fixed column takes <paramref name="contentWidth"/>, the width of its header and cells the view measured.
        /// False when the column can't be resized or nothing changed.
        /// </summary>
        public bool FitColumn(int column, float contentWidth, ChangeSource source)
        {
            if (!CanResize(column) || dragged != null) return false;
            TableColumn c = columns[column];
            bool changed;
            if (c.WidthRule == TableWidthRule.Content)
            {
                changed = c.UserWidth != 0;
                c.UserWidth = 0;
                if (changed) Widened();
            }
            else changed = !float.IsNaN(contentWidth) && SetUserWidth(c, contentWidth);
            if (!changed) return false;
            LastSource = source;
            ColumnResized?.Invoke(c, source);
            return true;
        }

        bool SetUserWidth(TableColumn c, float width)
        {
            if (float.IsNaN(width) || float.IsInfinity(width)) return false;
            float w = Math.Max(minColumnWidth, width);
            if (w == c.UserWidth) return false;
            c.UserWidth = w;
            Widened();
            return true;
        }

        void Widened()
        {
            UserWidthVersion++;
            Changed?.Invoke(TableChange.Widths);
        }

        /// <summary>The source of the last <see cref="Hide"/> or selection change.</summary>
        public ChangeSource LastSource { get; internal set; } = ChangeSource.Program;

        /// <summary>Fires with what changed, at a sync or a call that changed something.</summary>
        public event Action<TableChange> Changed;

        /// <summary>Fires at the end of each <see cref="Sync"/>, whether or not anything changed: what draws the table draws it then.</summary>
        public event Action Synced;

        public int VisibleColumns
        {
            get
            {
                int n = 0;
                for (int i = 0; i < columns.Count; i++)
                    if (columns[i].Visible) n++;
                return n;
            }
        }

        /// <summary>The first column with this key, or null.</summary>
        public TableColumn ColumnOf(int key)
        {
            for (int i = 0; i < columns.Count; i++)
                if (columns[i].Key == key) return columns[i];
            return null;
        }

        /// <summary>
        /// The buffer of a cell (column by index): its value and unit as last formatted. A hidden column isn't formatted, so its
        /// cells keep the text of their last format (empty if it never was shown).
        /// </summary>
        public CharBuffer Cell(int row, int column)
        {
            TableColumn c = columns[column];
            Ensure(c, row + 1);
            return c.Cells[row];
        }

        /// <summary>A shown row's key: the owner's key of its row, which is its index unless the owner gave keys (so a selection follows a row through a sort).</summary>
        public long KeyOf(int row)
        {
            int source = SourceRow(row);
            return rowKey != null ? rowKey(source) : source;
        }

        /// <summary>The next sync formats the cells even if the source's version didn't change.</summary>
        public void Invalidate() => dirty = true;

        /// <summary>
        /// Bumped by <see cref="ResetWidths"/>: a host that measured columns at their widest cell measures them all again (a column
        /// may now be narrower than it was).
        /// </summary>
        public int WidthVersion { get; private set; }

        /// <summary>
        /// Forgets every content column's widest cell (a restyle) and every width the user dragged: the next sync measures them afresh and
        /// the width rules decide again.
        /// </summary>
        public void ResetWidths() => ResetWidths(true);

        /// <summary>
        /// <see cref="ResetWidths()"/>, keeping the widths the user dragged when <paramref name="userWidths"/> is false (a restyle of a
        /// table whose widths the user set).
        /// </summary>
        public void ResetWidths(bool userWidths)
        {
            for (int i = 0; i < columns.Count; i++) columns[i].ContentChars = 0;
            WidthVersion++;
            dirty = true;
            if (!userWidths) return;
            bool any = false;
            for (int i = 0; i < columns.Count; i++)
            {
                any |= columns[i].UserWidth != 0;
                columns[i].UserWidth = 0;
            }
            if (any) UserWidthVersion++;
        }

        /// <summary>Pulls the owner's state and formats what is needed. Returns what changed (<see cref="Changed"/> fired with it).</summary>
        public TableChange Sync()
        {
            TableChange change = TableChange.None;
            int rows = Math.Max(0, rowCount());
            bool shape = rows != RowCount;
            RowCount = rows;
            for (int i = 0; i < columns.Count; i++)
            {
                TableColumn c = columns[i];
                bool v = visible == null || visible(c.Key);
                if (v != c.Visible)
                {
                    c.Visible = v;
                    shape = true;
                }
                string h = header?.Invoke(c.Key);
                if (h != null && h != c.Header)
                {
                    c.Header = h;
                    c.ContentChars = 0; // fit to the new header
                    shape = true;
                    change |= TableChange.Widths;
                }
            }
            if (shape)
            {
                ShapeVersion++;
                change |= TableChange.Shape;
            }

            int hl = highlight != null ? highlight() : -1;
            if (hl < 0 || hl >= rows) hl = -1;

            long ver = version != null ? version() : 0;
            bool format = version == null || shape || dirty || !formatted || ver != formattedVersion;
            // the order is made again with the cells: the values it sorts by may have changed
            if (sortColumn >= 0 && columns[sortColumn].Sortable && (format || orderStale))
            {
                orderStale = false;
                if (Reorder(rows)) change |= TableChange.Order;
                format = true;
            }
            else if (sortColumn >= 0 && orderStale) orderStale = false;
            else if (sortColumn < 0 && orderCount != 0)
            {
                // a sort cleared: the identity order, and the cells in the owner's order
                orderCount = 0;
                OrderVersion++;
                change |= TableChange.Order;
                format = true;
            }
            if (sortColumn >= 0 && !columns[sortColumn].Sortable) orderCount = 0;
            if (sortColumn < 0) orderStale = false;

            if (hl >= 0) hl = DisplayRow(hl);
            if (hl != Highlight)
            {
                Highlight = hl;
                change |= TableChange.Highlight;
            }

            if (format)
            {
                formattedVersion = ver;
                formatted = true;
                dirty = false;
                if (Format()) change |= TableChange.Widths;
                if (ReadEmphasis(rows)) change |= TableChange.Emphasis;
                change |= TableChange.Values;
            }

            // a cell range is of the rows as shown: when they move it would cover other data
            if ((change & TableChange.Order) != 0 && Selection.ClearRange()) change |= TableChange.Selection;
            if (Selection.Prune()) change |= TableChange.Selection;
            if (change != TableChange.None) Changed?.Invoke(change);
            Synced?.Invoke();
            return change;
        }

        // The shown order by the sorted column: a stable bottom-up merge sort of 0..rows-1 in the spare arrays (no delegate, closure or
        // array made once they are big enough), ties broken by the owner's row index, so a descending sort keeps its ties in the owner's
        // order. True when the order changed.
        bool Reorder(int rows)
        {
            if (workA.Length < rows)
            {
                int size = Math.Max(rows, workA.Length * 2);
                workA = new int[size];
                workB = new int[size];
                rank = new int[size];
                int[] bigger = new int[size];
                Array.Copy(order, bigger, Math.Min(orderCount, order.Length));
                order = bigger;
            }
            Comparison<int> compare = columns[sortColumn].Compare;
            Func<int, bool> unordered = columns[sortColumn].Unordered;
            bool down = sortDescending;
            int[] src = workA, dst = workB;
            for (int i = 0; i < rows; i++) src[i] = i;
            for (int width = 1; width < rows; width *= 2)
            {
                for (int lo = 0; lo < rows; lo += 2 * width)
                {
                    int mid = Math.Min(lo + width, rows), hi = Math.Min(lo + 2 * width, rows);
                    int a = lo, b = mid, k = lo;
                    while (a < mid && b < hi)
                    {
                        // the right-hand row goes first only when it is strictly less (greater, descending): ties keep the left's
                        int c = compare(src[b], src[a]);
                        if (down && unordered != null)
                        {
                            // a row with no number goes last in this direction too: the ascending comparison puts it after the rest, which
                            // descending would turn into first
                            bool ub = unordered(src[b]), ua = unordered(src[a]);
                            if (ub || ua) c = (ua ? 1 : 0) - (ub ? 1 : 0);
                        }
                        if (down ? c > 0 : c < 0) dst[k++] = src[b++];
                        else dst[k++] = src[a++];
                    }
                    while (a < mid) dst[k++] = src[a++];
                    while (b < hi) dst[k++] = src[b++];
                }
                int[] t = src;
                src = dst;
                dst = t;
            }
            bool changed = orderCount != rows;
            for (int i = 0; i < rows && !changed; i++) changed = order[i] != src[i];
            if (changed)
            {
                // the sorted array becomes the order, the old order a spare
                if (ReferenceEquals(src, workA)) workA = order;
                else workB = order;
                order = src;
                OrderVersion++;
            }
            orderCount = rows;
            for (int i = 0; i < rows; i++) rank[order[i]] = i;
            return changed;
        }

        // every visible cell, its value then its unit; true when a content column's widest cell grew
        bool Format()
        {
            bool grew = false;
            int rows = RowCount;
            string markup = UnitMarkup;
            for (int i = 0; i < columns.Count; i++)
            {
                TableColumn c = columns[i];
                if (!c.Visible) continue;
                Ensure(c, rows);
                for (int r = 0; r < rows; r++)
                {
                    CharBuffer b = c.Cells[r].Clear();
                    string unit = c.Unit;
                    format(SourceRow(r), c.Key, b, ref unit);
                    int valueLength = b.Length;
                    c.ValueLengths[r] = valueLength;
                    int length = valueLength + (unit?.Length ?? 0);
                    if (!string.IsNullOrEmpty(unit))
                    {
                        if (markup != null) b.Append(markup);
                        b.Append(unit);
                    }
                    if (length > c.ContentChars)
                    {
                        c.ContentChars = length;
                        grew = true;
                    }
                }
            }
            return grew;
        }

        // each shown row's emphasis, from the owner's row; true when one changed. Entries past the rows are left as they are:
        // IsEmphasised ignores them, and a row that comes back is read again
        bool ReadEmphasis(int rows)
        {
            if (emphasis == null) return false;
            if (emphasised.Length < rows)
            {
                var bigger = new bool[Math.Max(rows, emphasised.Length * 2)];
                Array.Copy(emphasised, bigger, emphasised.Length);
                emphasised = bigger;
            }
            bool changed = false;
            for (int r = 0; r < rows; r++)
            {
                bool e = emphasis(SourceRow(r));
                if (e == emphasised[r]) continue;
                emphasised[r] = e;
                changed = true;
            }
            return changed;
        }

        static void Ensure(TableColumn c, int rows)
        {
            while (c.Cells.Count < rows)
            {
                c.Cells.Add(new CharBuffer(16));
                c.ValueLengths.Add(0);
            }
        }

        /// <summary>
        /// A column of any table was hidden (<see cref="Hide"/>, a saved setting), with its source: for an observer of the whole UI (the
        /// agent bridge's change feed).
        /// </summary>
        public static event Action<TableModel, TableColumn, ChangeSource> AnyHidden;

        /// <summary>Hides a column through the owner. True when the owner was asked (the next sync shows the result, run here).</summary>
        public bool Hide(int column, ChangeSource source)
        {
            if (column < 0 || column >= columns.Count || hide == null) return false;
            TableColumn c = columns[column];
            if (!c.Hideable || !c.Visible) return false;
            LastSource = source;
            hide(c.Key, source);
            Sync();
            AnyHidden?.Invoke(this, c, source);
            return true;
        }

        internal void RaiseSelection()
        {
            Changed?.Invoke(TableChange.Selection);
        }

        /// <summary>A cell's text as shown (value and unit, markup left out, trailing spaces trimmed), appended to <paramref name="into"/>.</summary>
        public void AppendShown(StringBuilder into, int row, int column)
        {
            TableColumn c = columns[column];
            if (row < 0 || row >= RowCount || row >= c.Cells.Count) return;
            CharBuffer b = c.Cells[row];
            int valueLength = c.ValueLengths[row];
            int start = into.Length;
            into.Append(b.Chars, 0, Math.Min(valueLength, b.Length));
            int unitStart = valueLength + (UnitMarkup != null && b.Length > valueLength ? UnitMarkup.Length : 0);
            if (unitStart < b.Length) into.Append(b.Chars, unitStart, b.Length - unitStart);
            int end = into.Length;
            while (end > start && into[end - 1] == ' ') end--;
            into.Length = end;
        }

        /// <summary>
        /// The selected cells as shown: one line per row with a selected cell, the visible columns that have one, separated by tabs
        /// (an unselected cell inside that block is empty). With <paramref name="headers"/>, a first line of their headers.
        /// </summary>
        public void CopyText(StringBuilder into, bool headers = false)
        {
            bool any = false;
            if (headers)
            {
                for (int col = 0; col < columns.Count; col++)
                {
                    if (!ColumnSelected(col)) continue;
                    if (any) into.Append('\t');
                    into.Append(columns[col].Header.Trim()); // a header padded for its width (Delta-V Stats) is written without its spaces
                    any = true;
                }
                if (any) into.Append('\n');
            }
            for (int r = 0; r < RowCount; r++)
            {
                if (!RowHasSelection(r)) continue;
                bool first = true;
                for (int col = 0; col < columns.Count; col++)
                {
                    if (!ColumnSelected(col)) continue;
                    if (!first) into.Append('\t');
                    first = false;
                    if (Selection.Contains(r, col)) AppendShown(into, r, col);
                }
                into.Append('\n');
            }
        }

        /// <summary>
        /// The Copy button's text: the selected cells as <see cref="CopyText"/> writes them, or, when nothing is selected, every row's
        /// visible cells (a first line of headers with <paramref name="headers"/>). Returns the number of rows written.
        /// </summary>
        public int CopyRows(StringBuilder into, bool headers = true)
        {
            bool all = NothingSelected;
            if (headers)
            {
                bool first = true;
                for (int col = 0; col < columns.Count; col++)
                {
                    if (!CopiedColumn(col, all)) continue;
                    if (!first) into.Append('\t');
                    first = false;
                    into.Append(columns[col].Header.Trim()); // a header padded for its width (Delta-V Stats) is written without its spaces
                }
                if (!first) into.Append('\n');
            }
            int rows = 0;
            for (int r = 0; r < RowCount; r++)
            {
                if (!all && !RowHasSelection(r)) continue;
                bool first = true;
                for (int col = 0; col < columns.Count; col++)
                {
                    if (!CopiedColumn(col, all)) continue;
                    if (!first) into.Append('\t');
                    first = false;
                    if (all || Selection.Contains(r, col)) AppendShown(into, r, col);
                }
                into.Append('\n');
                rows++;
            }
            return rows;
        }

        /// <summary>
        /// The Copy as Markdown button's text: the rows <see cref="CopyRows"/> copies (the selected ones, every row when nothing is
        /// selected) as a GitHub-flavoured Markdown table (<see cref="MarkdownTable"/>): the copied columns' headers, an alignment row
        /// with each column's <see cref="TableColumn.Alignment"/> (<c>---:</c>, <c>:---</c> or <c>:---:</c>, as the grid draws its
        /// cells), one line per row; cells as shown, units kept, an unselected cell inside the block empty. Returns the number of rows
        /// written (nothing at all when no column is shown).
        /// </summary>
        public int CopyMarkdown(StringBuilder into)
        {
            bool all = NothingSelected;
            var headerTexts = new List<string>();
            var alignments = new List<TableAlignment>();
            for (int col = 0; col < columns.Count; col++)
                if (CopiedColumn(col, all))
                {
                    headerTexts.Add(columns[col].Header);
                    alignments.Add(columns[col].Alignment);
                }
            if (headerTexts.Count == 0) return 0;
            MarkdownTable.Header(into, headerTexts, alignments);
            var cells = new string[headerTexts.Count];
            var cell = new StringBuilder();
            int rows = 0;
            for (int r = 0; r < RowCount; r++)
            {
                if (!all && !RowHasSelection(r)) continue;
                int k = 0;
                for (int col = 0; col < columns.Count; col++)
                {
                    if (!CopiedColumn(col, all)) continue;
                    cell.Length = 0;
                    if (all || Selection.Contains(r, col)) AppendShown(cell, r, col);
                    cells[k++] = cell.ToString();
                }
                MarkdownTable.Row(into, cells);
                rows++;
            }
            return rows;
        }

        bool NothingSelected => Selection.RowCount == 0 && !Selection.HasRange;

        // a column the copies write: every shown one when nothing is selected, else the shown ones with a selected cell
        bool CopiedColumn(int col, bool all) => columns[col].Copied && (all ? columns[col].Visible : ColumnSelected(col));

        bool ColumnSelected(int col)
        {
            if (!columns[col].Visible) return false;
            for (int r = 0; r < RowCount; r++)
                if (Selection.Contains(r, col)) return true;
            return false;
        }

        bool RowHasSelection(int r)
        {
            for (int col = 0; col < columns.Count; col++)
                if (Selection.Contains(r, col)) return true;
            return false;
        }

        /// <summary>The table, its visible columns' headers, its rows (On: selected; Current: highlighted) and the cells of a selected range.</summary>
        public void Describe(List<PartDescription> into)
        {
            into.Add(new PartDescription { Name = "table", Role = PartRole.Table, Label = Label });
            int first = -1;
            for (int i = 0; i < columns.Count; i++)
            {
                TableColumn c = columns[i];
                if (!c.Visible) continue;
                if (first < 0) first = i;
                // a column without a header text (PSG Stages' buttons) is described by its name, else by its key
                string shown = !string.IsNullOrEmpty(c.Header) ? c.Header : c.Name ?? c.Key.ToString(CultureInfo.InvariantCulture);
                PartFlags sort = i != sortColumn ? PartFlags.None : sortDescending ? PartFlags.SortedDescending : PartFlags.SortedAscending;
                into.Add(new PartDescription { Name = "column." + c.Key, Role = PartRole.ColumnHeader, Label = shown, Flags = sort });
                if (resizable && c.Resizable)
                    into.Add(new PartDescription
                    {
                        Name = "resize." + c.Key, Role = PartRole.Separator, Label = "resize " + shown.Trim(),
                        Flags = dragged == c ? PartFlags.Grabbed : PartFlags.None
                    });
            }
            var text = new StringBuilder();
            for (int r = 0; r < RowCount; r++)
            {
                text.Length = 0;
                if (first >= 0) AppendShown(text, r, first);
                PartFlags flags = (Selection.IsRowSelected(r) ? PartFlags.On : PartFlags.None) | (r == Highlight ? PartFlags.Current : PartFlags.None);
                into.Add(new PartDescription { Name = "row." + r, Role = PartRole.Row, Label = text.ToString(), Flags = flags });
            }
            if (!Selection.HasRange) return;
            for (int r = Selection.Top; r <= Selection.Bottom && r < RowCount; r++)
            for (int col = Selection.Left; col <= Selection.Right && col < columns.Count; col++)
            {
                if (!columns[col].Visible) continue;
                text.Length = 0;
                AppendShown(text, r, col);
                into.Add(new PartDescription { Name = "cell." + r + "." + columns[col].Key, Role = PartRole.Cell, Label = text.ToString(), Flags = PartFlags.On });
            }
        }
    }

    /// <summary>
    /// The selection of a <see cref="TableModel"/>, for select-and-copy (roadmap item 21, redesigned with no modifier key: a toggle
    /// per row and a cell range set by two picks).
    /// <list type="bullet">
    /// <item>Selected rows are kept by key (<see cref="TableModel.KeyOf"/>): a row that vanishes leaves the selection; one that
    /// moves keeps it.</item>
    /// <item>A range of rows (<see cref="SelectRows"/>) follows the table's order, whichever end is given first.</item>
    /// <item>A cell range is an anchor and a focus cell (row, column index); it is clamped to the rows that are left, and cleared when the
    /// shown order changes (a sort), since it is by shown row.</item>
    /// <item>Every change records its source and fires the table's <see cref="TableModel.Changed"/> with
    /// <see cref="TableChange.Selection"/>, and <see cref="Changed"/>.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the selected rows and cells of a TableModel, which describes them")]
    public sealed class TableSelection
    {
        readonly TableModel table;
        readonly List<long> keys = new List<long>();
        int anchorRow = -1, anchorColumn, focusRow, focusColumn;

        internal TableSelection(TableModel table) => this.table = table;

        /// <summary>The selection changed.</summary>
        public event Action Changed;

        /// <summary>How many rows are selected.</summary>
        public int RowCount => keys.Count;

        public bool HasRange => anchorRow >= 0;
        public int Top => Math.Min(anchorRow, focusRow);
        public int Bottom => Math.Max(anchorRow, focusRow);
        public int Left => Math.Min(anchorColumn, focusColumn);
        public int Right => Math.Max(anchorColumn, focusColumn);

        public bool IsRowSelected(int row) => row >= 0 && row < table.RowCount && keys.Contains(table.KeyOf(row));

        /// <summary>The cell is selected: its row is, or it is in the range; a hidden column's cells never are.</summary>
        public bool Contains(int row, int column)
        {
            if (row < 0 || row >= table.RowCount || column < 0 || column >= table.Columns.Count || !table.Columns[column].Visible) return false;
            if (IsRowSelected(row)) return true;
            return HasRange && row >= Top && row <= Bottom && column >= Left && column <= Right;
        }

        public void ToggleRow(int row, ChangeSource source)
        {
            if (row < 0 || row >= table.RowCount) return;
            long k = table.KeyOf(row);
            if (!keys.Remove(k)) keys.Add(k);
            Done(source);
        }

        /// <summary>Selects rows <paramref name="from"/> to <paramref name="to"/>, both included, in the table's order.</summary>
        public void SelectRows(int from, int to, ChangeSource source)
        {
            int a = Math.Max(0, Math.Min(from, to)), b = Math.Min(table.RowCount - 1, Math.Max(from, to));
            for (int r = a; r <= b; r++)
            {
                long k = table.KeyOf(r);
                if (!keys.Contains(k)) keys.Add(k);
            }
            Done(source);
        }

        public void SelectAll(ChangeSource source) => SelectRows(0, table.RowCount - 1, source);

        /// <summary>A cell range from the anchor cell to the focus cell (column indexes of <see cref="TableModel.Columns"/>).</summary>
        public void SelectCells(int anchorRow, int anchorColumn, int focusRow, int focusColumn, ChangeSource source)
        {
            if (table.RowCount == 0 || table.Columns.Count == 0) return;
            this.anchorRow = Clamp(anchorRow, table.RowCount);
            this.anchorColumn = Clamp(anchorColumn, table.Columns.Count);
            this.focusRow = Clamp(focusRow, table.RowCount);
            this.focusColumn = Clamp(focusColumn, table.Columns.Count);
            Done(source);
        }

        /// <summary>Moves the range's focus cell (a second pick); without a range, starts one there.</summary>
        public void ExtendTo(int row, int column, ChangeSource source)
        {
            if (!HasRange)
            {
                SelectCells(row, column, row, column, source);
                return;
            }
            SelectCells(anchorRow, anchorColumn, row, column, source);
        }

        public void Clear(ChangeSource source)
        {
            keys.Clear();
            anchorRow = -1;
            Done(source);
        }

        static int Clamp(int v, int count) => v < 0 ? 0 : v >= count ? count - 1 : v;

        void Done(ChangeSource source)
        {
            table.LastSource = source;
            Changed?.Invoke();
            table.RaiseSelection();
        }

        // the shown order changed: a cell range is by shown row, so it goes (rows selected by key follow their rows). True when there was one.
        internal bool ClearRange()
        {
            if (!HasRange) return false;
            anchorRow = -1;
            Changed?.Invoke();
            return true;
        }

        // after the rows changed: keys of rows that are gone leave, the range is clamped to the rows left. True when it changed.
        internal bool Prune()
        {
            bool changed = false;
            for (int i = keys.Count - 1; i >= 0; i--)
            {
                bool found = false;
                for (int r = 0; r < table.RowCount && !found; r++) found = table.KeyOf(r) == keys[i];
                if (found) continue;
                keys.RemoveAt(i);
                changed = true;
            }
            if (HasRange)
            {
                if (table.RowCount == 0) anchorRow = -1;
                else
                {
                    int a = Clamp(anchorRow, table.RowCount), f = Clamp(focusRow, table.RowCount);
                    if (a != anchorRow || f != focusRow) changed = true;
                    anchorRow = a;
                    focusRow = f;
                }
                if (table.RowCount == 0) changed = true;
            }
            if (changed) Changed?.Invoke();
            return changed;
        }
    }
}
