using System;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    // What a view asks of a part's look, on a part. A look is written on the part's node, the same for both kinds of window: a drawn
    // window's renderer puts it on the part's object (SpecLooks), a page reads what it can use from the node.
    public partial class KodeWindow
    {
        /// <summary>
        /// Refuses input on <paramref name="part"/> and all it holds while <paramref name="locked"/> holds, its tooltips still shown:
        /// its controls turn off (they fade with their own disabled look) and it keeps catching the pointer.
        /// <see cref="EnableWhen"/> lets the pointer through as well.
        /// </summary>
        public void LockWhen(IPart part, Func<bool> locked)
        {
            if (part == null) throw NoPart(nameof(part));
            if (locked == null) throw new ArgumentNullException(nameof(locked));
            part.Node.GateWhen(() => !locked(), Gate.Lock);
        }

        /// <summary>
        /// A part that keeps its own width and height in its parent's layout, where it would take the room left by default (a grid, a
        /// row); a look only.
        /// </summary>
        public static IPart NoStretch(IPart part)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.Body.Stretch = false;
            return part;
        }

        /// <summary>A compass's nine places as parts (<see cref="CompassOf"/>): put a widget in one, leave the others empty.</summary>
        public sealed class CompassParts
        {
            readonly IPart[] slots;

            /// <summary>The grid itself.</summary>
            public readonly IPart Part;

            internal CompassParts(IPart grid, IPart[] slots)
            {
                Part = grid;
                this.slots = slots;
            }

            public IPart this[Dir d] => slots[(int)d];
        }

        /// <summary>
        /// Up to eight cells around a centre, all the same size (the SmartASS navball cross, the landing nudge pad), each place a part.
        /// <paramref name="cell"/>: the smallest cell size in a drawn window (0: the widgets' own). An empty place keeps its room.
        /// </summary>
        public static CompassParts CompassOf(IPart parent, float cell = 0)
        {
            if (parent == null) throw NoPart(nameof(parent));
            var slots = new IPart[9];
            IPart grid = UniformGrid(parent, 3);
            // each a node of its own, so the window's description keeps an empty place's room
            for (int i = 0; i < 9; i++)
                slots[i] = Render(SpecRecorders.Container(grid, SpecKinds.Panel),
                    new SpecArgs { Shape = GroupShape.CompassSlot, Name = "Slot" + (Dir)i, Width = cell });
            return new CompassParts(grid, slots);
        }

        /// <summary>
        /// The width of <paramref name="text"/> in the window's font plus <paramref name="padding"/>, for a field's or a cell's width
        /// given at build; 0 in a headless window, which has no font and sizes nothing.
        /// </summary>
        public float TextWidth(string text, float padding = 0) =>
            IsHeadlessWindow ? 0 : TextMeasure.Measure(text, Behaviour.Theme).x + padding;

        /// <summary>
        /// A colour to edit: a drawn window's picker (<see cref="ColorPicker"/>: a square, bars and a hex field); a headless one's
        /// #RRGGBBAA text field named <paramref name="label"/>, the same value for a page or an agent.
        /// </summary>
        public IPart ColorField(IPart parent, Func<Color> get, Action<Color> set, string label = null)
        {
            if (parent == null) throw NoPart(nameof(parent));
            // the colour's text, made again only when the colour changes
            Color shown = Color.clear;
            string text = null;
            string Text()
            {
                Color c = get();
                if (text != null && c == shown) return text;
                shown = c;
                return text = "#" + ColorUtility.ToHtmlStringRGBA(c);
            }
            void SetText(string s)
            {
                if (ColorUtility.TryParseHtmlString(s, out Color c)) set(c);
            }
            Render(SpecRecorders.Field(parent, Text, SetText, null, label, null), new SpecArgs
            {
                Text = ValueBinding.Of<string>(Text, SetText), Width = 90, FieldKind = FieldKind.Text, Picked = ValueBinding.Of(get, set), Name = label
            });
            return parent;
        }

        /// <summary>
        /// A window width less the window's side padding, for rows given a width at build; 0 in a headless window, which has no
        /// padding and sizes nothing.
        /// </summary>
        public float InnerWidth(float windowWidth) => IsHeadlessWindow ? 0 : windowWidth - 2 * Behaviour.Theme.Padding;

        /// <summary>
        /// A picture of a fixed size, which <paramref name="draw"/> fills: lines, textures, markers. A canvas node on its size
        /// (<see cref="PictureModel"/>); <paramref name="draw"/> runs once the renderer made its surface (<see cref="Graphs.Surface"/>),
        /// so never in a headless window, whose page shows no picture.
        /// </summary>
        public static IPart Picture(IPart parent, float width, float height, string name, Action<RectTransform> draw)
        {
            if (parent == null) throw NoPart(nameof(parent));
            if (draw == null) throw new ArgumentNullException(nameof(draw));
            RectTransform surface = null;
            IPart picture = Render(SpecRecorders.Canvas(parent, new PictureModel(width, height, name)), new SpecArgs
            {
                Build = (ui, n) => (surface = Graphs.Surface(ui, width, height, name)).gameObject
            });
            if (surface != null) draw(surface);
            return picture;
        }

        /// <summary>
        /// Sets a part's text as it is, a '#' at its start included (<see cref="SetText(IPart, string)"/> reads one as a key): a text
        /// the view made, which changes while the window is open. A button's, a header's or a label's.
        /// </summary>
        public static void SetRawText(IPart part, string text)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.SetShownText(text, true);
        }

        /// <summary>
        /// The character buffer a label part shows, for a view that fills it every frame (<see cref="CharText"/>): its node reads the
        /// buffer, and a drawn label's text shows it.
        /// </summary>
        public static CharText CharsOf(IPart label)
        {
            if (label == null) throw NoPart(nameof(label));
            var chars = new CharText(TextOf(label));
            label.Node.ReadsChars(chars.Chars);
            return chars;
        }

        /// <summary>
        /// A column that doesn't stretch what it holds (a column of a table made by hand), with no gap between its rows;
        /// <paramref name="flexible"/>: it takes the width left.
        /// </summary>
        public static IPart TightColumn(IPart parent, bool flexible)
        {
            if (parent == null) throw NoPart(nameof(parent));
            SpecNode n = SpecRecorders.Container(parent, SpecKinds.Column);
            n.Grow = flexible;
            return Render(n, new SpecArgs { Shape = GroupShape.TightColumn, Flexible = flexible });
        }

        /// <summary>A row for columns side by side over the window's width, each its share, from the top: put a <see cref="Panel(IPart)"/> in it for each column.</summary>
        public static IPart ColumnsRow(IPart parent)
        {
            if (parent == null) throw NoPart(nameof(parent));
            return Render(SpecRecorders.Container(parent, SpecKinds.Row), new SpecArgs { Shape = GroupShape.ColumnsRow });
        }

        /// <summary>A column that takes the width left in its row and gives each of its rows its whole width (controls stacked beside another).</summary>
        public static IPart StretchColumn(IPart parent)
        {
            if (parent == null) throw NoPart(nameof(parent));
            SpecNode n = SpecRecorders.Container(parent, SpecKinds.Column);
            n.Grow = true;
            return Render(n, new SpecArgs { Shape = GroupShape.StretchColumn });
        }

        /// <summary>A part of exactly this size (a placeholder as large as the picture it stands for).</summary>
        public static IPart FixedSize(IPart part, float width, float height)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.SetSize(width, height);
            return part;
        }

        /// <summary>
        /// A width the player sets for this window, with a grip in its corner: <paramref name="setWidth"/> takes the width dragged to,
        /// <paramref name="whenDragged"/> runs at the drag's end, the grip shows while <paramref name="gripShown"/> holds. Call the
        /// result's <see cref="WindowWidth.Apply"/> each frame.
        /// </summary>
        public WindowWidth ResizableWidth(Action<int> setWidth, Action whenDragged, Func<bool> gripShown = null) =>
            new WindowWidth(this, setWidth, whenDragged, gripShown);

        /// <summary>
        /// A theme of this window's own (null from <paramref name="theme"/>: the shared one), applied to the frame at once. A look: a
        /// headless window has none.
        /// </summary>
        public void OwnTheme(Func<Theme> theme) => Spec.Root.SetTheme(theme);

        /// <summary>The title bar's text follows <paramref name="title"/> (a window the player renames while it is open).</summary>
        public void TitleFollows(Func<string> title) => Spec.Root.TitleFrom(title);

        /// <summary>A part that keeps its own width when its row has width left (a switch's row, which would take it).</summary>
        public static IPart NoGrow(IPart part)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.Grow = false;
            part.Node.KeepsWidth = true;
            return part;
        }

        /// <summary>
        /// A part that takes an equal share of its row with the others marked so, whatever it holds (the two sides of a row with
        /// something centred between them).
        /// </summary>
        public static IPart EqualShare(IPart part)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.Grow = true;
            part.Node.Body.Share = true;
            return part;
        }

        /// <summary>A row whose parts sit on its bottom edge.</summary>
        public static IPart AlignBottom(IPart row)
        {
            if (row == null) throw NoPart(nameof(row));
            row.Node.VAlign = VerticalAlign.Bottom;
            return row;
        }

        /// <summary>A row whose parts sit at its right end.</summary>
        public static IPart PackRight(IPart row)
        {
            if (row == null) throw NoPart(nameof(row));
            row.Node.Align = TableAlignment.Right;
            return row;
        }

        /// <summary>
        /// A column that scrolls past <paramref name="height"/> and holds parts (rows, groups); in a headless window, which has no
        /// height to scroll in, a column. With <paramref name="fitWidth"/> the list asks for its rows' width, so a long row widens
        /// the window.
        /// </summary>
        public static IPart ScrollColumn(IPart parent, float height, int spacing = 0, bool fitWidth = false, string label = null)
        {
            if (parent == null) throw NoPart(nameof(parent));
            return Render(SpecRecorders.Container(parent, SpecKinds.Column),
                new SpecArgs { Shape = GroupShape.Scroll, Height = height, Spacing = spacing, FitWidth = fitWidth, Name = label });
        }

        /// <summary>Scrolls a <see cref="ScrollColumn"/> back to its top; nothing in a headless window.</summary>
        public static void ScrollToTop(IPart scrollColumn)
        {
            if (scrollColumn == null) throw NoPart(nameof(scrollColumn));
            scrollColumn.Node.ScrollToTop();
        }

        /// <summary>
        /// The window's title as a text the view writes while the window is open (a title with live numbers): the title bar's in a
        /// drawn window; in a headless one, which has no title bar, a read-out heading the window. Call it before the window's
        /// other parts.
        /// </summary>
        public CharText LiveTitle() =>
            IsHeadlessWindow ? LiveText(RootPart, "", true) : new CharText(TitleText.tmpText);

        /// <summary>
        /// A key held to change what the window's buttons do (Alt: "Add" becomes "Reverse"). A drawn window reads the key,
        /// <paramref name="held"/>. A headless window's user holds no key: a switch (<paramref name="text"/>,
        /// <paramref name="tooltip"/>, kept by <paramref name="get"/> and <paramref name="set"/>) stands for it. Returns whether the
        /// key counts as held now.
        /// </summary>
        public Func<bool> HeldKeySwitch(IPart parent, string text, string tooltip, Func<bool> held, Func<bool> get, Action<bool> set)
        {
            if (parent == null) throw NoPart(nameof(parent));
            if (!InHeadless(parent)) return held;
            IPart toggle = Toggle(parent, text, get, set);
            if (tooltip != null) SwitchTooltip(toggle, tooltip);
            return () => get() || held();
        }

        /// <summary>
        /// The word for a state that a drawn row shows by a colour (the selected row, the current one): in a headless window, a
        /// label on <paramref name="row"/> shown while <paramref name="on"/> holds; nothing in a drawn one.
        /// </summary>
        public void StateMark(IPart row, string textOrKey, Func<bool> on)
        {
            if (row == null) throw NoPart(nameof(row));
            if (InHeadless(row)) Visible(Label(row, textOrKey), on);
        }

        /// <summary>
        /// Shows a group's or a section's body while <paramref name="visible"/> holds (its header goes with its last row); a headless
        /// group whole.
        /// </summary>
        public void VisibleBody(IPart group, Func<bool> visible)
        {
            if (group == null) throw NoPart(nameof(group));
            if (InHeadless(group)) Visible(group, visible);
            else Visible(UI(group).gameObject, visible);
        }

        /// <summary>A label that ends in "..." where it has no room, and shows <paramref name="full"/> in its tooltip then.</summary>
        public static IPart EllipsisTooltip(IPart label, string full)
        {
            if (label == null) throw NoPart(nameof(label));
            label.Node.EllipsisTip = full;
            return label;
        }

        /// <summary>
        /// A shortcut's key on a row. Drawn: a button showing <paramref name="chord"/>, named <paramref name="name"/>, whose click
        /// starts <paramref name="capture"/> of the next key pressed. Headless, where no key can be pressed: a field of key names on
        /// <paramref name="key"/>, labelled <paramref name="label"/>, with why the last names typed were refused on a line in
        /// <paramref name="under"/> (shown while <paramref name="shown"/> holds).
        /// </summary>
        public IPart ShortcutKeyPart(IPart row, IPart under, ShortcutKeyModel key, string label, Func<string> chord, Action capture, string name,
            Func<bool> shown = null)
        {
            if (row == null) throw NoPart(nameof(row));
            if (InHeadless(row))
            {
                IPart field = SpecRecorders.ShortcutKey(row, key, label);
                IPart refused = BoundLabel(under, () => key.LastRefusal ?? "", true);
                ToneText(refused, Tone.Bad);
                Visible(refused, () => (shown == null || shown()) && !string.IsNullOrEmpty(key.LastRefusal));
                return field;
            }
            IPart button = Button(row, chord(), capture);
            // its text is the chord bound: named by what it is
            NameButton(button, name);
            string shownText = null;
            AddSync(() =>
            {
                string s = chord();
                if (ReferenceEquals(s, shownText)) return;
                shownText = s;
                SetRawText(button, s);
            });
            return button;
        }

        /// <summary>
        /// The options of a row (<see cref="OptionList"/>), listed by <paramref name="build"/>. Drawn: a button
        /// (<paramref name="text"/>, <paramref name="tooltip"/>) on <paramref name="row"/> that opens them in a popover labelled
        /// <paramref name="label"/>; returns the button. Headless: the same controls on lines in <paramref name="under"/>, shown while
        /// <paramref name="shown"/> holds; returns null.
        /// </summary>
        public IPart Options(IPart row, IPart under, string text, string tooltip, string label, Func<bool> shown, Action<OptionList> build,
            string objectName = null)
        {
            if (row == null) throw NoPart(nameof(row));
            var list = new OptionList();
            build(list);
            return TwoForms(row, () =>
            {
                list.BuildInline(this, under, shown);
                return null;
            }, () =>
            {
                IPart button = Button(row, text, null);
                if (objectName != null) ObjectName(button, objectName);
                if (tooltip != null) Tooltip(button, tooltip);
                Popover(ObjectOf(button).GetComponent<UIButton>(), p => list.BuildPopover(this, p), label: label);
                return button;
            });
        }

        /// <summary>A row that doesn't take the width left in its parent's row (a field with its unit, kept together).</summary>
        public static IPart TightRow(IPart parent)
        {
            if (parent == null) throw NoPart(nameof(parent));
            return Render(SpecRecorders.Container(parent, SpecKinds.Row), new SpecArgs { Shape = GroupShape.TightRow });
        }

        /// <summary>
        /// An empty cell in a property grid's row, for a column this row has nothing in (the grid's switch column); a headless row
        /// has no columns to keep.
        /// </summary>
        public static void EmptyCell(IPart row)
        {
            if (row == null) throw NoPart(nameof(row));
            if (InHeadless(row)) return;
            Render(SpecRecorders.Container(row, SpecKinds.Space), new SpecArgs { Shape = GroupShape.EmptyCell });
        }

        /// <summary>The text of the label right before where the next part of <paramref name="parent"/> goes (a field's name); null: none.</summary>
        public static string LabelBeforeIn(IPart parent)
        {
            if (parent == null) throw NoPart(nameof(parent));
            return SpecRecorders.LabelBefore(parent);
        }

        /// <summary>
        /// A part's text in a colour of its own (data: a window's chosen colour), read each frame, over its skin's; null: the skin's
        /// again. <paramref name="button"/>: the text is a button's.
        /// </summary>
        public void OwnTextColor(IPart part, Func<Color?> color, bool button = false)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.SetTextColor(color, button);
        }

        /// <summary>
        /// A context menu on a part (a right-click on it), declared on its node (<see cref="ContextMenuOf"/>): a pointer's gesture, for
        /// which a headless window has no pointer. Each of its actions must also be on a button or an icon, which a page has.
        /// </summary>
        public static void ContextMenuOn(IPart part, Func<string> label, Func<System.Collections.Generic.List<MenuEntry>> entries)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.Behave(new ContextMenuOf(label, entries));
        }

        /// <summary>
        /// A drag on the rows of a list's part moves a row in it (<see cref="ListDrag"/>); <paramref name="label"/> gives a row's text for
        /// the label by the pointer. Declared on the list's node: the result's <see cref="RowDrag.Cancel"/> ends a drag in progress in
        /// every window, drawn or not.
        /// </summary>
        public static ReorderDrag ReorderRows(IPart list, ReorderModel model, Func<int, string> label)
        {
            if (list == null) throw NoPart(nameof(list));
            var drag = new ReorderDrag(model, label);
            list.Node.Behave(drag);
            return drag;
        }

        /// <summary>
        /// A drag on the rows of a list's part drops a row in the list <paramref name="into"/>, made before; see <see cref="ReorderRows"/>.
        /// </summary>
        public static TransferDrag TransferRows(IPart list, IPart into, TransferModel model, Func<int, string> label)
        {
            if (list == null) throw NoPart(nameof(list));
            if (into == null) throw NoPart(nameof(into));
            var drag = new TransferDrag(model, into.Node, label);
            list.Node.Behave(drag);
            return drag;
        }

        /// <summary>
        /// A hover card on each row of a list's part, beside the window: <paramref name="fill"/> fills it with the row's index each time
        /// it opens. It closes when a scroll or a new binding gives its row another index. A pointer's: what a card says that a page
        /// needs is on a part too.
        /// </summary>
        public static void CardsOnRows(IPart list, Action<int, HoverCard> fill)
        {
            if (list == null) throw NoPart(nameof(list));
            list.Node.Behave(new RowCards(fill));
        }

        /// <summary>
        /// Shows and hides <paramref name="part"/> by hand, for a part a view keeps in a pool: call the result with true or false
        /// (cheap when nothing changes). For a part whose visibility follows a condition, use <see cref="Visible(IPart, Func{bool})"/>.
        /// </summary>
        public static Action<bool> Shower(IPart part)
        {
            if (part == null) throw NoPart(nameof(part));
            return part.Node.ShowByHand();
        }

        /// <summary>The gap between the parts of a row or a column, in place of the theme's.</summary>
        public static IPart Spacing(IPart group, float spacing)
        {
            if (group == null) throw NoPart(nameof(group));
            group.Node.Spacing = spacing;
            return group;
        }

        /// <summary>A row whose parts stand at its top, not at its middle (blocks of different heights side by side).</summary>
        public static IPart AlignTop(IPart row)
        {
            if (row == null) throw NoPart(nameof(row));
            row.Node.VAlign = VerticalAlign.Top;
            return row;
        }

        /// <summary>
        /// A label's text struck through while <paramref name="struck"/> holds.
        /// </summary>
        public IPart StrikeWhen(IPart label, Func<bool> struck)
        {
            if (label == null) throw NoPart(nameof(label));
            label.Node.StrikeWhen(struck);
            return label;
        }

        /// <summary>A label's text runs past its cell in place of being cut (a note over the next, empty cells).</summary>
        public static IPart Overflow(IPart label)
        {
            if (label == null) throw NoPart(nameof(label));
            label.Node.Overflows = true;
            return label;
        }

        /// <summary>A live label's cell shows nothing until its first fill, in place of its template.</summary>
        public static IPart ClearText(IPart label)
        {
            if (label == null) throw NoPart(nameof(label));
            label.Node.ClearText();
            return label;
        }

        /// <summary>
        /// A part as wide as the widest of <paramref name="texts"/> in the theme's font plus <paramref name="padding"/>, measured again
        /// on a restyle (a button whose text changes, a two-digit count).
        /// </summary>
        public static IPart WidthOfTexts(IPart part, float padding, params string[] texts)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.SetWidthOfTexts(padding, texts);
            return part;
        }

        /// <summary>
        /// The width of the cell <paramref name="element"/> stands in, in the row <paramref name="row"/> made by hand: fixed, so the
        /// cells of rows drawn one by one line up in columns. The cell is what stands for the element in the row: itself, or what
        /// holds it there. <paramref name="atLeast"/> false: the width the cell asks for, which a tight row may still squeeze.
        /// </summary>
        public static IPart CellWidth(IPart element, IPart row, float width, bool atLeast = true)
        {
            if (element == null) throw NoPart(nameof(element));
            element.Node.SetWidth(width, !atLeast, row?.Node);
            return element;
        }

        /// <summary>
        /// A part that keeps at least <paramref name="width"/> (a grid's flexible column, made by hand).
        /// </summary>
        public static IPart MinWidth(IPart part, float width)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.MinWidth = width;
            return part;
        }

        /// <summary>
        /// A tooltip on the text of a part (a read-out's label inside its cell, which the pointer is over), with the text catching the
        /// pointer.
        /// </summary>
        public static IPart TextTooltip(IPart part, string textOrKey)
        {
            if (part == null) throw NoPart(nameof(part));
            Tip(part, textOrKey, TipPlace.Text);
            return part;
        }

        /// <summary>
        /// The commit target of a switch or a check box from its part, which is its row: its node's, as <see cref="TargetOf(IPart)"/>.
        /// </summary>
        public CommitTarget ToggleTarget(IPart toggle) => TargetOf(toggle);

        /// <summary>
        /// A cell of a fixed width in a row, for a widget that would otherwise stretch (a switch's row in a grid row): a row of its own
        /// in the description, so the widget in it stays one cell.
        /// </summary>
        public static IPart FixedCell(IPart row, float width)
        {
            if (row == null) throw NoPart(nameof(row));
            SpecNode cell = SpecRecorders.Container(row, SpecKinds.Row);
            cell.Width = width;
            return Render(cell, new SpecArgs { Shape = GroupShape.FixedCell });
        }

        /// <summary>
        /// An icon before a button's text, as high as the text, in <paramref name="color"/> (read again on a restyle) and named
        /// <paramref name="name"/> (a look's rule can tell it from the button's other images).
        /// </summary>
        public static IPart LeadingIcon(IPart button, Sprite icon, Func<Color> color, string name = null)
        {
            if (button == null) throw NoPart(nameof(button));
            button.Node.SetLeadIcon(icon, color, name);
            return button;
        }

        /// <summary>A button's or a label's text flush left (a button in a list of names).</summary>
        public static IPart AlignLeft(IPart part)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.Align = TableAlignment.Left;
            return part;
        }

        /// <summary>
        /// A button whose text changes (a key held, a state): <paramref name="text"/> is read every frame, a '#key' or a literal, and the
        /// key's tooltip (<see cref="TooltipFor"/>) follows the text shown. A drawn button's cell has the fixed
        /// <paramref name="width"/> (0: none), so the text never drives the layout.
        /// </summary>
        public IPart KeyedButton(IPart parent, Func<string> text, Action click, float width = 0, bool flexible = false)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            string shown = text();
            IPart part = Render(Placed(SpecRecorders.Button(parent, shown, click, StyleParts.Button, out _), flexible),
                new SpecArgs { Width = width > 0 ? width : (float?)null });
            // on its text, whose own tooltip is the first text's
            Func<string> tip = () => TooltipFor?.Invoke(shown);
            part.Node.SetTip(tip, tip, TipPlace.Text);
            AddSync(() =>
            {
                string s = text();
                if ((object)s == shown || s == shown) return;
                shown = s;
                SetRawText(part, Loc(s));
            });
            // after the label's own relocalize, which puts back the first text's key
            OnRelocalize(() => SetRawText(part, Loc(shown)));
            return part;
        }

        /// <summary>
        /// A row or a column with its own room round what it holds, in canvas units, in place of its kind's; a look only.
        /// </summary>
        public static IPart Insets(IPart group, int left, int right, int top, int bottom)
        {
            if (group == null) throw NoPart(nameof(group));
            group.Node.SetInsets(left, right, top, bottom);
            return group;
        }

        /// <summary>
        /// A part exactly as wide as <paramref name="width"/> gives for a theme, read again on a restyle (a header over a column of
        /// live values, a column of names as wide as the widest); a look only. For the widest of some texts, use
        /// <see cref="WidthOfTexts"/>.
        /// </summary>
        public static IPart ThemedWidth(IPart part, Func<Theme, float> width)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.SetThemedWidth(width);
            return part;
        }

        /// <summary>
        /// A button whose text keeps the width of the widest of <paramref name="labels"/> ('#keys' or literals), the texts it shows in
        /// turn, so its row keeps its width when the text changes; a look only.
        /// </summary>
        public static IPart WidestLabel(IPart button, params string[] labels)
        {
            if (button == null) throw NoPart(nameof(button));
            button.Node.SetLabels(labels);
            return button;
        }

        /// <summary>
        /// A part out of its parent's layout, at a corner or an edge of it (<see cref="FloatPlace"/>): a button over a picture, a small
        /// button in a window's corner. A look only: a page lists it where it was made.
        /// </summary>
        public static IPart FloatAt(IPart part, FloatPlace place)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.FloatAt(place);
            return part;
        }

        /// <summary>An arrow on each side of a button's text, both pointing where <paramref name="direction"/> says, read each frame; a look only.</summary>
        public static IPart SideArrows(IPart button, Func<Sprites.Direction> direction)
        {
            if (button == null) throw NoPart(nameof(button));
            button.Node.SetSideArrows(direction);
            return button;
        }

        /// <summary>
        /// Runs <paramref name="pressed"/> when the right button goes down on a part, declared on its node (<see cref="RightPress"/>): a
        /// pointer's gesture, for what goes on while the button is held (moving a part). A menu is <see cref="ContextMenuOn"/>.
        /// </summary>
        public static void OnRightPress(IPart part, Action pressed)
        {
            if (part == null) throw NoPart(nameof(part));
            part.Node.Behave(new RightPress(pressed));
        }

        /// <summary>A label's text catches the pointer, for a tooltip on its part (a label is drawn through otherwise).</summary>
        public static IPart CatchPointer(IPart label)
        {
            if (label == null) throw NoPart(nameof(label));
            label.Node.CatchesPointer = true;
            return label;
        }
    }
}
