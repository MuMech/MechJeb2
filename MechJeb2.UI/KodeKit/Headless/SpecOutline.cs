#nullable disable
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>Where <see cref="SpecOutline"/> writes: the JSON calls of the agent bridge's writer it needs.</summary>
    public interface IOutlineWriter
    {
        /// <summary>A string in the array open now (a control's ref).</summary>
        void Value(string s);

        /// <summary>An object, in the array open now.</summary>
        void OpenObject();

        void CloseObject();

        /// <summary>An array: a property of the object open now, or (null) an element of the array open now.</summary>
        void OpenArray(string name);

        void CloseArray();

        void Prop(string name, string value);

        void Prop(string name, bool value);

        void Prop(string name, int value);
    }

    /// <summary>What <see cref="SpecOutline"/> reads beside the tree: the texts as shown, whether a view shows, and a text's look.</summary>
    public interface IOutlineSource
    {
        /// <summary>A node's text as shown now (its value, else its localized text), rich-text tags out; "" or null: none.</summary>
        string TextOf(SpecNode n);

        /// <summary>
        /// Whether the view of <paramref name="n"/> is shown, for a view hidden outside the tree's visibility conditions (a pooled row set
        /// inactive); true when it has no view.
        /// </summary>
        bool Shown(SpecNode n);

        /// <summary>
        /// Writes, in the object open now, how the text or space <paramref name="n"/> sits in its row: its view's when it has one, else the
        /// node's own (<see cref="SpecOutline.WriteLook"/>).
        /// </summary>
        void Look(IOutlineWriter j, SpecNode n);

    }

    /// <summary>
    /// A window's outline in screen order, from its description (<see cref="WindowSpec"/>): the agent bridge's "layout" (see
    /// <c>UiAgent.WriteLayout</c> for the shapes). The controls are placed by the node each one is (<see cref="Anchor"/>); a control with
    /// no node of its own is part of what another node draws, and is not placed. Shown nodes only, by their
    /// visibility conditions. Kept between windows: <see cref="Clear"/> it first.
    /// </summary>
    [NotAWidget("data: writes a window's description as the agent bridge's outline")]
    public sealed class SpecOutline
    {
        readonly Dictionary<SpecNode, string> refs = new Dictionary<SpecNode, string>();
        readonly HashSet<SpecNode> holders = new HashSet<SpecNode>();
        IOutlineSource source;

        // shown: not removed, its visibility conditions met, and its view shown
        bool On(SpecNode n) => !n.Removed && n.VisibleNow && source.Shown(n);

        public void Clear()
        {
            refs.Clear();
            holders.Clear();
        }

        /// <summary><paramref name="n"/> is the control <paramref name="r"/> (the first one given for a node keeps it).</summary>
        public void Anchor(SpecNode n, string r)
        {
            if (n == null || r == null || refs.ContainsKey(n)) return;
            refs.Add(n, r);
            Above(n.Parent);
        }

        // n and its parents hold a control, up to the root or a popover's panel (which lies elsewhere on screen)
        void Above(SpecNode n)
        {
            for (; n != null; n = n.Parent)
            {
                if (!holders.Add(n)) return;
                if (IsPopover(n)) return;
            }
        }

        /// <summary>The ref of the control <paramref name="n"/> is (null: none).</summary>
        public string RefOf(SpecNode n) => n != null && refs.TryGetValue(n, out string r) ? r : null;

        /// <summary>Whether a control is drawn inside <paramref name="n"/> (it is written as a box of its contents when it is one itself).</summary>
        public bool Holds(SpecNode n) => n != null && holders.Contains(n);

        /// <summary>A popover's panel: a node under its trigger's that is drawn elsewhere, while open.</summary>
        public static bool IsPopover(SpecNode n) => n != null && n.Kind == SpecKinds.Panel && n.Model is PopoverModel;

        static bool IsText(string kind) => kind == SpecKinds.Label || kind == SpecKinds.Paragraph || kind == SpecKinds.Readout || kind == SpecKinds.Header;

        /// <summary>A tone's name in the layout and in a control's "tone" (null: normal, which isn't written).</summary>
        public static string ToneName(StatusTone t)
        {
            switch (t)
            {
                case StatusTone.Good: return "good";
                case StatusTone.Warn: return "warn";
                case StatusTone.Bad: return "bad";
                case StatusTone.Dim: return "dim";
                case StatusTone.Caution: return "caution";
                default: return null;
            }
        }

        /// <summary>A side's name in the layout: "left", "right" or "center".</summary>
        public static string SideName(TableAlignment a) => a == TableAlignment.Right ? "right" : a == TableAlignment.Center ? "center" : "left";

        /// <summary>
        /// Writes how <paramref name="n"/> sits in its row, in the object open now: "grow" it takes the width left, "w" the width its view gave it,
        /// "align" its text's side ("left", "right" or "center"), "wrap" its text wraps, "tone" its text's tone. Each only when it isn't the default.
        /// </summary>
        public static void WriteLook(IOutlineWriter j, SpecNode n)
        {
            if (n.Grows) j.Prop("grow", true);
            if (n.PlacedWidth >= 1) j.Prop("w", (int)Math.Round(n.PlacedWidth));
            if (n.Align is TableAlignment side) j.Prop("align", SideName(side));
            if (n.Wraps || n.Kind == SpecKinds.Paragraph) j.Prop("wrap", true);
            string tone = ToneName(n.ToneNow);
            if (tone != null) j.Prop("tone", tone);
        }

        /// <summary>
        /// Writes "layout": the title bar's controls (the children of <paramref name="titleBar"/>, a node of the root; null: the root's
        /// nodes marked <see cref="SpecNode.InTitle"/>), the root's other nodes, then each open popover's panel.
        /// </summary>
        public void Write(IOutlineWriter j, SpecNode root, SpecNode titleBar, IOutlineSource src)
        {
            source = src ?? throw new ArgumentNullException(nameof(src));
            j.OpenArray("layout");
            IReadOnlyList<SpecNode> top = root.Children;
            IReadOnlyList<SpecNode> bar = titleBar != null ? titleBar.Children : top;
            bool open = titleBar != null;
            if (open) OpenBar(j);
            for (int i = 0; i < bar.Count; i++)
            {
                if (titleBar == null && !bar[i].InTitle) continue;
                string r = RefOf(bar[i]);
                if (r == null || !On(bar[i])) continue;
                if (!open) OpenBar(j);
                open = true;
                j.Value(r);
            }
            if (open)
            {
                j.CloseArray();
                j.CloseObject();
            }
            for (int i = 0; i < top.Count; i++)
                if (top[i] != titleBar && !top[i].InTitle)
                    Node(j, top[i], false);
            foreach (SpecNode p in root.Descendants())
            {
                if (!IsPopover(p) || !On(p)) continue;
                j.OpenObject();
                j.OpenArray("popover");
                Children(j, p, false);
                j.CloseArray();
                j.CloseObject();
            }
            j.CloseArray();
            source = null;
        }

        static void OpenBar(IOutlineWriter j)
        {
            j.OpenObject();
            j.OpenArray("bar");
        }

        void Children(IOutlineWriter j, SpecNode n, bool inRow)
        {
            IReadOnlyList<SpecNode> c = n.Children;
            for (int i = 0; i < c.Count; i++) Node(j, c[i], inRow);
        }

        void Node(IOutlineWriter j, SpecNode n, bool inRow)
        {
            if (!On(n) || IsPopover(n)) return;
            string r = RefOf(n);
            if (r != null)
            {
                if (HeaderOpen(n) is bool open)
                {
                    Fold(j, n, r, open);
                    return;
                }
                if (!Holds(n))
                {
                    if (n.ShowsText) WithText(j, n, r);
                    else if (inRow && n.PlacedWidth >= 1 && (n.Kind == "CheckBox" || n.Kind == "Switch"))
                    {
                        // a check box alone in a cell of a hand-made column: the cell keeps its width
                        j.OpenObject();
                        Place(j, n);
                        j.OpenArray("row");
                        j.Value(r);
                        j.CloseArray();
                        j.CloseObject();
                    }
                    else j.Value(r);
                    return;
                }
                // its contents in its own group (a table grid's cells, a split's panels)
                j.OpenObject();
                j.Prop("box", r);
                j.OpenArray("items");
                if (n.Children.Count > 0) Group(j, n, false);
                j.CloseArray();
                j.CloseObject();
                return;
            }
            string kind = n.Kind;
            if (n.AddsTo != null)
            {
                string list = RefOf(n.AddsTo);
                if (list == null) return;
                j.OpenObject();
                j.Prop("sources", list);
                j.CloseObject();
                return;
            }
            if (kind == SpecKinds.Rule)
            {
                j.OpenObject();
                j.Prop("rule", true);
                j.CloseObject();
                return;
            }
            if (IsText(kind))
            {
                string s = source.TextOf(n);
                if (string.IsNullOrEmpty(s))
                {
                    // an empty cell of a given width keeps the next ones in their columns
                    if (inRow && n.PlacedWidth >= 1) Space(j, n);
                    return;
                }
                j.OpenObject();
                // a header drops the colon of its text, as drawn
                if (kind == SpecKinds.Header) j.Prop("header", s.TrimEnd(':', ' ', '\u00A0'));
                else j.Prop("text", s);
                source.Look(j, n);
                j.CloseObject();
                return;
            }
            if (kind == SpecKinds.Space)
            {
                // room in a row (its width, or the width left); elsewhere it holds nothing
                if (inRow) Space(j, n);
                return;
            }
            if (kind == SpecKinds.Badge && n.Children.Count == 0)
            {
                // a pill around its text
                j.OpenObject();
                j.OpenArray("row");
                string s = source.TextOf(n);
                if (!string.IsNullOrEmpty(s))
                {
                    j.OpenObject();
                    j.Prop("text", s);
                    source.Look(j, n);
                    j.CloseObject();
                }
                j.CloseArray();
                j.CloseObject();
                return;
            }
            // a button the bridge doesn't list, holding none
            if (kind == SpecKinds.Button && !Holds(n)) return;
            // a node of a kind not laid out here (a widget made of parts, a mod's) is written by what it holds, as a plain container
            Group(j, n, inRow);
        }

        // a row's or a column's place in the row it is in
        void Place(IOutlineWriter j, SpecNode n)
        {
            if (n.Grows) j.Prop("grow", true);
            int width = (int)Math.Round(n.PlacedWidth);
            if (width > 0) j.Prop("w", width);
        }

        void Space(IOutlineWriter j, SpecNode n)
        {
            j.OpenObject();
            j.Prop("space", true);
            source.Look(j, n);
            j.CloseObject();
        }

        // a switch or a check box with its text beside it, as a drawn one's row
        void WithText(IOutlineWriter j, SpecNode n, string r)
        {
            string s = source.TextOf(n);
            if (string.IsNullOrEmpty(s))
            {
                j.Value(r);
                return;
            }
            j.OpenObject();
            Place(j, n);
            j.OpenArray("row");
            j.Value(r);
            j.OpenObject();
            j.Prop("text", s);
            string tone = ToneName(n.ToneNow);
            if (tone != null) j.Prop("tone", tone);
            j.CloseObject();
            j.CloseArray();
            j.CloseObject();
        }

        // the kinds whose children are written here, by the shape of their kind
        static bool Laid(string kind) =>
            kind == SpecKinds.Row || kind == SpecKinds.Flow || kind == SpecKinds.Bar || kind == SpecKinds.Grid || kind == SpecKinds.Columns || kind == SpecKinds.Box
            || kind == SpecKinds.Column || kind == SpecKinds.Panel || kind == SpecKinds.Scroll || kind == SpecKinds.Section || kind == SpecKinds.Group
            || kind == SpecKinds.Status || kind == SpecKinds.Window;

        /// <summary>
        /// Whether the section <paramref name="n"/> heads shows its body, when its model opens and closes it (<see cref="IAgentNode.Open"/>:
        /// a folding header, KodeKit's or a mod's); null when it heads none.
        /// </summary>
        public static bool? HeaderOpen(SpecNode n) => n.Body != n && n.Model is IAgentNode a ? a.Open : null;

        // a folding header: the controls in its header row (a summary read-out), then its body's when open
        void Fold(IOutlineWriter j, SpecNode n, string r, bool open)
        {
            j.OpenObject();
            j.Prop("fold", r);
            bool head = false;
            IReadOnlyList<SpecNode> c = n.Children;
            for (int i = 0; i < c.Count; i++)
                if (c[i] != n.Body)
                    HeadRefs(j, c[i], ref head);
            if (head) j.CloseArray();
            j.OpenArray("items");
            SpecNode body = n.Body;
            if (open && On(body)) Children(j, body, false);
            j.CloseArray();
            j.CloseObject();
        }

        void HeadRefs(IOutlineWriter j, SpecNode n, ref bool head)
        {
            if (!On(n)) return;
            string r = RefOf(n);
            if (r != null)
            {
                if (!head) j.OpenArray("head");
                head = true;
                j.Value(r);
            }
            IReadOnlyList<SpecNode> c = n.Children;
            for (int i = 0; i < c.Count; i++) HeadRefs(j, c[i], ref head);
        }

        // a node's children in the shape of its kind: a row, a grid, a property grid's table, a box's frame, a column inside a row, else spliced
        void Group(IOutlineWriter j, SpecNode n, bool inRow)
        {
            switch (n.Kind)
            {
                case SpecKinds.Columns:
                    Table(j, n);
                    return;
                case SpecKinds.Row:
                case SpecKinds.Flow:
                case SpecKinds.Bar:
                    j.OpenObject();
                    // a flow's cells wrap at its width
                    if (n.Kind == SpecKinds.Flow) j.Prop("wrap", true);
                    if (inRow) Place(j, n);
                    j.OpenArray("row");
                    Children(j, n, true);
                    j.CloseArray();
                    j.CloseObject();
                    return;
                case SpecKinds.Grid:
                    j.OpenObject();
                    if (n.Columns > 0) j.Prop("cols", n.Columns);
                    j.OpenArray("grid");
                    IReadOnlyList<SpecNode> cells = n.Children;
                    for (int i = 0; i < cells.Count; i++)
                        // an empty cell keeps its place (a compass's corner)
                        if (On(cells[i]) && (cells[i].Kind == SpecKinds.Space || cells[i].Kind == SpecKinds.Panel && cells[i].Children.Count == 0)) Space(j, cells[i]);
                        else Node(j, cells[i], false);
                    j.CloseArray();
                    j.CloseObject();
                    return;
                case SpecKinds.Box:
                    j.OpenObject();
                    j.OpenArray("frame");
                    Children(j, n, false);
                    j.CloseArray();
                    j.CloseObject();
                    return;
                case SpecKinds.Column:
                case SpecKinds.Panel:
                case SpecKinds.Scroll:
                case SpecKinds.Status:
                case SpecKinds.Section:
                case SpecKinds.Group:
                    if (inRow)
                    {
                        j.OpenObject();
                        Place(j, n);
                        j.OpenArray("col");
                        Children(j, n, false);
                        j.CloseArray();
                        j.CloseObject();
                    }
                    else Children(j, n, false);
                    return;
                default:
                    Children(j, n, inRow);
                    return;
            }
        }

        // rows of cells in shared columns: each shown row's cells, a hidden cell empty (it keeps its column)
        void Table(IOutlineWriter j, SpecNode n)
        {
            j.OpenObject();
            j.Prop("flex", n.FlexColumn);
            j.OpenArray("table");
            IReadOnlyList<SpecNode> rows = n.Children;
            for (int r = 0; r < rows.Count; r++)
            {
                SpecNode row = rows[r];
                if (!On(row)) continue;
                j.OpenObject();
                // a row that is a control itself (a meter's): its ref, its cells the label and value around it
                string rr = RefOf(row);
                if (rr != null) j.Prop("control", rr);
                j.OpenArray("cells");
                IReadOnlyList<SpecNode> cells = row.Children;
                for (int i = 0; i < cells.Count; i++)
                    {
                        j.OpenArray(null);
                        if (On(cells[i]) && cells[i].Kind != SpecKinds.Space) Node(j, cells[i], true);
                        j.CloseArray();
                    }
                j.CloseArray();
                j.CloseObject();
            }
            j.CloseArray();
            j.CloseObject();
        }

        // ---- what the outline shows beside the controls ----

        /// <summary>
        /// A number for the plain texts the outline of <paramref name="n"/> writes as they are now (which are shown, their text and tone;
        /// not the controls and read-outs, which a client follows by ref): the outline is out of date when it changed. No string is made.
        /// </summary>
        public static int TextStamp(SpecNode n)
        {
            unchecked
            {
                if (n.Removed || !n.VisibleNow) return 1;
                int h = 17;
                if (n.Value == null && n.Target == null && (IsText(n.Kind) || n.Kind == SpecKinds.Badge))
                {
                    h = h * 31 + (n.Text == null ? 0 : n.Text.GetHashCode());
                    h = h * 31 + (int)n.ToneNow;
                }
                IReadOnlyList<SpecNode> c = n.Children;
                for (int i = 0; i < c.Count; i++) h = h * 31 + TextStamp(c[i]);
                return h;
            }
        }

        // ---- labels from the tree ----

        static bool Horizontal(string kind) => kind == SpecKinds.Row || kind == SpecKinds.Bar || kind == SpecKinds.Badge;

        /// <summary>
        /// A read-out's or an icon button's label from its place in the tree: the text before it in its row, else after it; in a column,
        /// the text right above (none: ""). In a folding header (a summary), the header's title. <paramref name="textOf"/> reads a
        /// node's text as shown.
        /// </summary>
        public static string LabelNear(SpecNode anchor, Func<SpecNode, string> textOf)
        {
            SpecNode row = anchor?.Parent;
            if (row == null) return "";
            bool header = HeaderOpen(row).HasValue;
            if (header && anchor != row.Body)
            {
                // the header row: its title comes first
                string title = textOf(row);
                if (!string.IsNullOrEmpty(title)) return title;
            }
            IReadOnlyList<SpecNode> c = row.Children;
            int at = -1;
            for (int i = 0; i < c.Count; i++)
                if (c[i] == anchor)
                    at = i;
            if (at < 0) return "";
            if (Horizontal(row.Kind) || header)
            {
                for (int i = at - 1; i >= 0; i--)
                {
                    string s = PlainText(c[i], textOf);
                    if (s != null) return s;
                }
                for (int i = at + 1; i < c.Count; i++)
                {
                    if (c[i] == row.Body) continue;
                    string s = PlainText(c[i], textOf);
                    if (s != null) return s;
                }
            }
            else if (at > 0) return PlainText(c[at - 1], textOf) ?? "";
            return "";
        }

        /// <summary>
        /// A plain label's text in <paramref name="n"/> (null: none): its own when it is a label, else the first text inside it, hidden
        /// ones included; none when that is a control's (a button's, a field's) or a read-out's own node.
        /// </summary>
        public static string PlainText(SpecNode n, Func<SpecNode, string> textOf)
        {
            if (n.Kind == SpecKinds.Readout || IsControl(n)) return null;
            bool stop = false;
            SpecNode first = FirstText(n, ref stop);
            if (first == null) return null;
            string s = textOf(first);
            return string.IsNullOrEmpty(s) ? null : s;
        }

        static bool IsControl(SpecNode n) => n.Kind == SpecKinds.Button || n.Target != null;

        // depth first, the first node with a text; a control met first ends the search with none (the first text is its own)
        static SpecNode FirstText(SpecNode n, ref bool stop)
        {
            if (n.Removed) return null;
            // a label's own text; a badge's, a meter's label and a folding header's title come first in theirs
            if (IsText(n.Kind) || n.Kind == SpecKinds.Badge || n.Kind == SpecKinds.Meter || HeaderOpen(n).HasValue) return n;
            IReadOnlyList<SpecNode> c = n.Children;
            for (int i = 0; i < c.Count && !stop; i++)
            {
                if (c[i].Removed) continue;
                if (IsControl(c[i]))
                {
                    stop = true;
                    return null;
                }
                SpecNode t = FirstText(c[i], ref stop);
                if (t != null) return t;
            }
            return null;
        }
    }
}
