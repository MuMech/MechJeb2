// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System.Collections.Generic;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// Draws a <see cref="Headless.TableModel"/> as a retained grid (Delta-V Stats): one vertical layout per column, built once,
    /// its header a flat <see cref="KodeWindow.HeaderButton"/> that hides the column (<see cref="Headless.TableModel.Hide"/>), then
    /// a pool of cells, aligned as the column says (<see cref="Headless.TableColumn.Alignment"/>: right unless set), that only grows. A shape change (<see cref="Headless.TableModel.ShapeVersion"/>) shows and
    /// hides columns and cells; each <see cref="Draw"/> pushes the cells' buffers with <see cref="CharText.Commit"/> (nothing
    /// allocated when nothing changed), widens a content column to its widest cell and its header, paints the highlighted
    /// row in the theme's accent and draws the emphasised rows (<see cref="Headless.TableModel.WithEmphasis"/>) bold.
    /// <para>
    /// A column the model made sortable (<see cref="Headless.TableColumn.SortWith"/>) sorts on a press of its header instead of hiding
    /// (<see cref="Headless.TableModel.SortBy"/>) and shows a ▲ or ▼ (a sprite: KSP's fonts have none) while it is the sorted one;
    /// with <see cref="Headless.TableModel.WithResizableColumns"/> each resizable header has a drag zone on its right edge (a drag
    /// sets <see cref="Headless.TableColumn.UserWidth"/>, a double-click fits the column to its content). Both are read when the grid is
    /// made: set them on the model first. A resized column keeps its width whatever its cells hold: its texts end in an ellipsis. A resizable table's columns
    /// are not flexible: each is drawn at exactly its own width (its <see cref="Headless.TableColumn.UserWidth"/>, its fixed width, or its
    /// widest content), so the grid may be narrower or wider than its parent, where a table without resizing fills it.
    /// </para>
    /// </summary>
    public sealed class TableGrid
    {
        sealed class Column
        {
            public Headless.TableColumn Model;
            public Layout Root;
            public UIButton Header;
            public string HeaderShown;
            public int MeasuredChars;
            public LayoutElement Size;
            public readonly List<UIText> Cells = new List<UIText>();
            public readonly List<CharText> Texts = new List<CharText>();
            public readonly List<StyledPart> Parts = new List<StyledPart>();
            public Image SortMark;
            public int SortShown;
            public RectTransform Edge;
            public bool Truncating;
            public float AppliedUserWidth; // the model's UserWidth as last applied to Size
        }

        readonly Headless.TableModel model;
        readonly List<Column> columns = new List<Column>();
        int builtShape = -1, builtWidths, builtUserWidths;

        /// <summary>The grid's row of columns.</summary>
        public Layout Root { get; }

        public Headless.TableModel Model => model;

        /// <summary>A grid on <paramref name="model"/> in <paramref name="parent"/>: its owner calls <see cref="Draw"/> after each sync of the model.</summary>
        public TableGrid(UIObject parent, Headless.TableModel model) : this(parent, model, null)
        {
        }

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal TableGrid(UIObject parent, Headless.TableModel model, Headless.SpecNode from)
        {
            this.model = model;
            Root = KodeWindow.BuildRow(parent);
            // the row of columns is the table's node (no window is at hand here: found from the parent); the cells nest in it
            KodeWindow.RecordedIn(from, parent, Root.gameObject, KodeKit.Headless.SpecKinds.Table, model);
            // columns at the top: a row's default centres them, so one shorter than the others would sit half a row lower
            Root.Spacing(0).ChildAlignment(TextAnchor.UpperLeft);
            // the grid has no scroll: in a parent shorter than its rows (a split's panel) it keeps their height and the parent clips
            // it, where the rows (no least height of their own) would be squashed to nothing and the header's line drawn through its text
            Root.gameObject.AddComponent<KeepPreferredHeight>();
            for (int i = 0; i < model.Columns.Count; i++) columns.Add(BuildColumn(model.Columns[i]));
            // what finds the grid from its window: a test, the agent bridge
            Root.gameObject.AddComponent<TableGridHandle>().Grid = this;
        }

        Column BuildColumn(Headless.TableColumn m)
        {
            var c = new Column { Model = m };
            c.Root = Root.Add<Layout>("Col_" + (m.Name ?? m.Key.ToString()));
            c.Root.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(0);
            c.Root.Finish();
            c.Size = c.Root.gameObject.AddComponent<LayoutElement>();
            if (m.WidthRule == Headless.TableWidthRule.Fixed) c.Size.minWidth = c.Size.preferredWidth = m.Width;
            // a column's header button and cells are flexible, which would make the column flexible too and share the row's spare width
            // between every column: a column's drawn width then isn't its own, a drag moves the columns before it, and a resized column
            // is drawn wider than its UserWidth. A resizable table draws each column at its own width.
            if (model.ColumnsResizable) c.Size.flexibleWidth = 0;
            int index = m.Index;
            // a sortable column sorts on a press (it can still be hidden through the model); any other hides, as it always did
            c.Header = KodeWindow.HeaderButton(c.Root, m.Header, () =>
            {
                if (m.Sortable)
                {
                    if (model.SortBy(index, KodeWindow.Pointer)) Draw();
                }
                else if (model.Hide(index, KodeWindow.Pointer)) Draw();
            });
            TMP_Text text = c.Header.GetComponentInChildren<TMP_Text>();
            text.alignment = AlignmentOf(m);
            text.enableWordWrapping = false; // one line, so the rows of every column line up
            c.HeaderShown = m.Header;
            if (!string.IsNullOrEmpty(m.Tooltip)) Tooltips.Add(c.Header.gameObject, m.Tooltip);
            if (m.Sortable) c.SortMark = BuildSortMark(c);
            if (model.ColumnsResizable && m.Resizable) c.Edge = BuildEdge(c);
            return c;
        }

        // a column's header and cells as its model aligns them
        static TextAlignmentOptions AlignmentOf(Headless.TableColumn m) =>
            m.Alignment == Headless.TableAlignment.Left ? TextAlignmentOptions.Left :
            m.Alignment == Headless.TableAlignment.Center ? TextAlignmentOptions.Center : TextAlignmentOptions.Right;

        // the ▲ or ▼ at the header's end away from its text (the left end; the right one for a left-aligned column), a sprite tinted
        // with the text colour; shown while the column is the sorted one
        Image BuildSortMark(Column c)
        {
            var go = new GameObject("SortMark", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = c.Header.gameObject.layer };
            go.transform.SetParent(c.Header.transform, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            bool atRight = c.Model.Alignment == Headless.TableAlignment.Left;
            rt.anchorMin = rt.anchorMax = new Vector2(atRight ? 1 : 0, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            Image img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.enabled = false;
            KodeWindow.Styled(go, th =>
            {
                float size = Mathf.Round(th.FontSize * MarkScale);
                rt.sizeDelta = new Vector2(size, size);
                float x = 4 + size / 2;
                rt.anchoredPosition = new Vector2(atRight ? -x : x, 0);
                img.color = th.Text;
            });
            return img;
        }

        const float MarkScale = 0.7f;

        // a drag zone on the header's right edge: invisible, it takes the press, the drag and the double-click before the button does
        RectTransform BuildEdge(Column c)
        {
            var go = new GameObject("ResizeEdge", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = c.Header.gameObject.layer };
            go.transform.SetParent(c.Header.transform, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 0.5f);
            rt.sizeDelta = new Vector2(EdgeWidth, 0);
            rt.anchoredPosition = Vector2.zero;
            Image img = go.GetComponent<Image>();
            img.color = new Color(0, 0, 0, 0);
            var edge = go.AddComponent<ColumnEdge>();
            edge.Grid = this;
            edge.ColumnIndex = c.Model.Index;
            return rt;
        }

        const float EdgeWidth = 6;

        // ---- a column's width by the user ----

        // the width of a column's header and cells as they are: what a double-click on its edge fits to
        float ContentWidth(Column c)
        {
            float value = MeasureCells(c.Model.ContentChars);
            return Mathf.Max(value, HeaderWidth(c));
        }

        // the width of a cell of so many characters; in bold when the table has emphasised rows, which are wider
        float MeasureCells(int chars)
        {
            string zeros = new string('0', chars);
            return TextMeasure.Measure(model.HasEmphasis ? "<b>" + zeros + "</b>" : zeros, Theme.Current).x;
        }

        float HeaderWidth(Column c) =>
            TextMeasure.Measure(c.HeaderShown, Theme.Current).x + 12 + (c.SortMark != null ? Mathf.Round(Theme.Current.FontSize * MarkScale) + 6 : 0);

        // a user width takes over the column's own sizing; its texts end in an ellipsis, so a narrow column keeps its rows aligned
        void ApplyUserWidth(Column c)
        {
            float w = c.Model.UserWidth;
            c.AppliedUserWidth = w;
            if (w > 0)
            {
                c.Size.minWidth = c.Size.preferredWidth = w;
                if (!c.Truncating)
                {
                    c.Truncating = true;
                    TruncateText(c.Header.GetComponentInChildren<TMP_Text>());
                    foreach (UIText t in c.Cells) TruncateText(t.tmpText);
                }
                return;
            }
            // back to the width rule: a fixed column its width, a content column its widest cell (measured again at the next draw)
            if (c.Model.WidthRule == Headless.TableWidthRule.Fixed) c.Size.minWidth = c.Size.preferredWidth = c.Model.Width;
            else
            {
                c.Size.minWidth = -1;
                c.Size.preferredWidth = -1;
                c.MeasuredChars = 0;
            }
        }

        static void TruncateText(TMP_Text t)
        {
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
        }

        // the edge's drag: the model counts it from where the pointer pressed, in the column's own units
        internal void BeginEdge(int index, PointerEventData e, out float pressX)
        {
            Column c = columns[index];
            pressX = LocalX(c, e.position, e.pressEventCamera);
            model.BeginColumnDrag(index, c.Root.rectTransform.rect.width);
        }

        internal void DragEdge(int index, PointerEventData e, float pressX)
        {
            if (!model.ResizingColumn || !Displays.SameDisplay(e)) return;
            model.DragColumnBy(LocalX(columns[index], e.position, e.pressEventCamera) - pressX);
            Draw();
        }

        internal void EndEdge()
        {
            model.EndColumnDrag(KodeWindow.Pointer);
        }

        internal void FitEdge(int index) => FitColumn(index, KodeWindow.Pointer);

        /// <summary>
        /// Fits a column (by index in the model) to its content as a double-click on its edge does: a content column follows its widest
        /// cell again, a fixed one takes the width of its header and cells as drawn. False when the column can't be resized or nothing changed.
        /// </summary>
        public bool FitColumn(int column, Headless.ChangeSource source)
        {
            if (column < 0 || column >= columns.Count) return false;
            if (!model.FitColumn(column, ContentWidth(columns[column]), source)) return false;
            Draw();
            return true;
        }

        // the edge's column ends its drag when the edge goes away (the grid hidden): another column's drag is not its to end
        internal void EndEdge(int index)
        {
            if (model.DraggedColumn?.Index == index) EndEdge();
        }

        // an event's raw screen position's x from the column's left edge (the edge doesn't move while the column's width does)
        static float LocalX(Column c, Vector2 raw, Camera cam)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(c.Root.rectTransform, Displays.Pointer(raw), cam, out Vector2 p);
            return p.x - c.Root.rectTransform.rect.xMin;
        }

        void EnsureCells(Column c, int rows)
        {
            while (c.Cells.Count < rows)
            {
                UIText t = KodeWindow.LiveLabel(c.Root, "0", true);
                t.tmpText.alignment = AlignmentOf(c.Model);
                if (c.Truncating) TruncateText(t.tmpText);
                c.Cells.Add(t);
                // its colour is the skin's: the text, the accent on the row of now (Highlighted); the part sits on a holder under the
                // cell, off the pointer's path (a StyledPart handles pointer-down, the window's drag needs it)
                c.Parts.Add(StyledPart.Add(StyledPart.Holder(t.transform), Headless.StyleParts.TableCell, null, null, new[] { t.tmpText }));
                c.Texts.Add(new CharText(t.tmpText, model.Cell(c.Cells.Count - 1, c.Model.Index)));
                if (rowCard != null) AttachRowCard(t, c.Cells.Count - 1);
            }
        }

        // ---- a hover card per row ----

        System.Action<int, HoverCard> rowCard;
        readonly List<object> rowKeys = new List<object>();

        /// <summary>
        /// A hover card on each row: <paramref name="build"/> fills it with the row's details when it opens. Every cell of a row
        /// shares the row's card (moving along the row keeps it; to the next row switches at once), which opens beside the window
        /// at the row's height. The row <paramref name="build"/> is given is the shown one: with a sort,
        /// <see cref="Headless.TableModel.SourceRow"/> gives the owner's.
        /// </summary>
        public void RowCards(System.Action<int, HoverCard> build)
        {
            rowCard = build;
            foreach (Column c in columns)
                for (int i = 0; i < c.Cells.Count; i++) AttachRowCard(c.Cells[i], i);
        }

        /// <summary>What the hover is on for a row's cells (<see cref="TooltipTrigger.Key"/>): one key per row.</summary>
        public object RowKey(int row)
        {
            while (rowKeys.Count <= row) rowKeys.Add(new RowHover(rowKeys.Count));
            return rowKeys[row];
        }

        void AttachRowCard(UIText cell, int row) =>
            Tooltips.Add(cell.gameObject, card => rowCard?.Invoke(row, card), RowKey(row), Tooltips.BesideWindow(KodeWindow.CellOf(cell).GetComponent<RectTransform>()));

        /// <summary>A row's hover key: its index (tests read it).</summary>
        public sealed class RowHover
        {
            public RowHover(int row) => Row = row;
            public int Row { get; }
        }

        /// <summary>Draws the model after each of its syncs, until the grid is destroyed (a table drawn from its node: its owner only syncs the model).</summary>
        internal void DrawWhenSynced()
        {
            void OnSynced()
            {
                if (Root == null) model.Synced -= OnSynced;
                else Draw();
            }
            model.Synced += OnSynced;
        }

        /// <summary>
        /// Draws the model as its last <see cref="Headless.TableModel.Sync"/> left it. A new shape is drawn only once the grid is
        /// shown (TMP set up under an inactive parent misses Awake); until then nothing is drawn.
        /// </summary>
        public void Draw()
        {
            int rows = model.RowCount;
            if (model.ShapeVersion != builtShape)
            {
                if (!Root.gameObject.activeInHierarchy) return;
                foreach (Column c in columns)
                {
                    bool visible = c.Model.Visible;
                    // create cells while the column is active: TMP set up under an inactive parent misses Awake
                    if (visible && !c.Root.gameObject.activeSelf) c.Root.gameObject.SetActive(true);
                    if (visible) EnsureCells(c, rows);
                    if (c.Root.gameObject.activeSelf != visible) c.Root.gameObject.SetActive(visible);
                    if (c.Model.Header != c.HeaderShown)
                    {
                        c.HeaderShown = c.Model.Header;
                        c.Header.Text(c.HeaderShown);
                        c.MeasuredChars = 0; // re-fit to the new header
                    }
                    for (int i = 0; i < c.Cells.Count; i++)
                    {
                        bool on = i < rows;
                        // the cell, not its text: the cell holds the row's height in the column
                        GameObject cell = KodeWindow.CellOf(c.Cells[i]);
                        if (cell.activeSelf != on) cell.SetActive(on);
                    }
                }
                // only once every column has its cells: a rebuild that threw half way is tried again at the next draw
                builtShape = model.ShapeVersion;
            }

            // the model forgot its widest cells (ResetWidths): measure every column again, so one can narrow
            if (model.WidthVersion != builtWidths)
            {
                builtWidths = model.WidthVersion;
                foreach (Column c in columns) c.MeasuredChars = 0;
            }

            // the user dragged, fitted or reset a width: every column takes its width again
            if (model.UserWidthVersion != builtUserWidths)
            {
                builtUserWidths = model.UserWidthVersion;
                // only a column whose width changed (a drag move changes one): the others keep their sizing and measure
                foreach (Column c in columns)
                    if (c.AppliedUserWidth != c.Model.UserWidth) ApplyUserWidth(c);
            }

            int current = model.Highlight;
            foreach (Column c in columns)
            {
                if (!c.Model.Visible) continue;
                if (c.SortMark != null) ShowSort(c);
                if (c.Model.WidthRule == Headless.TableWidthRule.Content && c.Model.UserWidth <= 0 && c.Model.ContentChars > c.MeasuredChars) FitWidth(c);
                for (int row = 0; row < rows && row < c.Texts.Count; row++)
                {
                    c.Texts[row].Commit();
                    c.Parts[row].Set(Headless.StyleFlags.Highlighted, row == current);
                    TMP_Text t = c.Cells[row].tmpText;
                    FontStyles style = model.IsEmphasised(row) ? t.fontStyle | FontStyles.Bold : t.fontStyle & ~FontStyles.Bold;
                    if (t.fontStyle != style) t.fontStyle = style;
                }
            }
        }

        // the header's mark: none, ▲ (ascending) or ▼ (descending), set only when the sort changed
        void ShowSort(Column c)
        {
            int state = model.SortColumn != c.Model.Index ? 0 : model.SortDescending ? 2 : 1;
            if (state == c.SortShown) return;
            c.SortShown = state;
            c.SortMark.enabled = state != 0;
            if (state != 0) c.SortMark.sprite = Sprites.Arrow(state == 1 ? Sprites.Direction.Up : Sprites.Direction.Down);
        }

        /// <summary>Column width = max(header, widest value so far); only grows, so changing values never re-lay out.</summary>
        void FitWidth(Column c)
        {
            c.MeasuredChars = c.Model.ContentChars;
            float value = MeasureCells(c.MeasuredChars);
            float header = HeaderWidth(c); // + button padding, + the sort mark's room
            c.Size.preferredWidth = Mathf.Max(Mathf.Max(value, header), c.Model.Width);
        }

        // ---- for tests and an agent ----

        /// <summary>The header button of a column (by index in the model).</summary>
        public UIButton HeaderOf(int column) => columns[column].Header;

        /// <summary>The cell of a row in a column (by index in the model), or null when it isn't made yet.</summary>
        public UIText CellAt(int row, int column) => row < columns[column].Cells.Count ? columns[column].Cells[row] : null;

        /// <summary>The sort mark of a column (by index in the model), or null when it isn't sortable.</summary>
        public Image SortMarkOf(int column) => columns[column].SortMark;

        /// <summary>The drag zone on a column's header edge (by index in the model), or null when it can't be resized.</summary>
        public RectTransform EdgeOf(int column) => columns[column].Edge;

        /// <summary>The columns shown now.</summary>
        public int VisibleColumns
        {
            get
            {
                int n = 0;
                foreach (Column c in columns)
                    if (c.Root.gameObject.activeSelf) n++;
                return n;
            }
        }
    }

    /// <summary>
    /// A header's drag zone (<see cref="TableGrid"/>): a press and a drag set the column's width, a double-click fits it. It takes the press
    /// itself, so the header button under it neither sorts nor hides.
    /// </summary>
    sealed class ColumnEdge : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IPointerClickHandler
    {
        public TableGrid Grid;
        public int ColumnIndex;
        float pressX;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && Grid != null) Grid.BeginEdge(ColumnIndex, e, out pressX);
        }

        public void OnDrag(PointerEventData e)
        {
            if (Grid != null) Grid.DragEdge(ColumnIndex, e, pressX);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && Grid != null) Grid.EndEdge();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && e.clickCount == 2 && Grid != null) Grid.FitEdge(ColumnIndex);
        }

        void OnDisable() => Grid?.EndEdge(ColumnIndex);
    }

    /// <summary>
    /// The least height of its object is the preferred height its layout group computed, so a parent with less room gives it that
    /// height anyway (and clips it) instead of squashing what it holds. A <see cref="TableGrid"/>'s root.
    /// </summary>
    sealed class KeepPreferredHeight : UIBehaviour, ILayoutElement
    {
        LayoutGroup group;

        LayoutGroup Group => group != null ? group : group = GetComponent<LayoutGroup>();

        public float minHeight => Group != null ? Group.preferredHeight : -1;
        public float minWidth => -1;
        public float preferredWidth => -1;
        public float flexibleWidth => -1;
        public float preferredHeight => -1;
        public float flexibleHeight => -1;
        // above a LayoutElement's (1): a least height a host sets on the grid's root is overridden, since the grid can't be squashed
        public int layoutPriority => 2;

        public void CalculateLayoutInputHorizontal() { }

        public void CalculateLayoutInputVertical() { }
    }

    /// <summary>On a <see cref="TableGrid"/>'s root: the grid, for whoever finds it in a window (a test, the agent bridge).</summary>
    public sealed class TableGridHandle : MonoBehaviour
    {
        public TableGrid Grid { get; internal set; }
    }
}
