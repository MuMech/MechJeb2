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

    /// <summary>What <see cref="SpecOutline"/> reads beside the tree: the texts as shown, and what only a renderer's view holds.</summary>
    public interface IOutlineSource
    {
        /// <summary>A node's text as shown now (its value, else its localized text), rich-text tags out; "" or null: none.</summary>
        string TextOf(SpecNode n);

        /// <summary>
        /// Writes what the view of <paramref name="n"/> holds, for a node whose inside the tree doesn't describe (a widget made of parts, the
        /// rows a list draws, a control drawn inside a node): the node itself (<paramref name="asNode"/>), or only what it holds. False: it
        /// has no view, and the outline writes what the tree has.
        /// </summary>
        bool Interior(IOutlineWriter j, SpecNode n, bool inRow, bool asNode);

        /// <summary>Writes the cells of a <see cref="SpecKinds.Columns"/> row whose cells are no nodes (a meter's) from its view; false: none.</summary>
        bool Cells(IOutlineWriter j, SpecNode row);

        /// <summary>
        /// Whether the view of <paramref name="n"/> is shown, for a view hidden outside the tree's visibility conditions (a pooled row set
        /// inactive); true when it has no view.
        /// </summary>
        bool Shown(SpecNode n);
    }

    /// <summary>
    /// A window's outline in screen order, from its description (<see cref="WindowSpec"/>): the agent bridge's "layout" (see
    /// <c>UiAgent.WriteLayout</c> for the shapes). The controls are placed by the node each one is (<see cref="Anchor"/>); a control drawn
    /// inside a node with no node of its own (<see cref="Inside"/>) is written with that node's view. Shown nodes only, by their
    /// visibility conditions. Kept between windows: <see cref="Clear"/> it first.
    /// </summary>
    [NotAWidget("data: writes a window's description as the agent bridge's outline")]
    public sealed class SpecOutline
    {
        readonly Dictionary<SpecNode, string> refs = new Dictionary<SpecNode, string>();
        readonly HashSet<SpecNode> holders = new HashSet<SpecNode>();
        readonly HashSet<SpecNode> inside = new HashSet<SpecNode>();
        IOutlineSource source;

        // shown: not removed, its visibility conditions met, and its view shown
        bool On(SpecNode n) => !n.Removed && n.VisibleNow && source.Shown(n);

        public void Clear()
        {
            refs.Clear();
            holders.Clear();
            inside.Clear();
        }

        /// <summary><paramref name="n"/> is the control <paramref name="r"/> (the first one given for a node keeps it).</summary>
        public void Anchor(SpecNode n, string r)
        {
            if (n == null || r == null || refs.ContainsKey(n)) return;
            refs.Add(n, r);
            Above(n.Parent);
        }

        /// <summary>A control with no node of its own is drawn inside <paramref name="n"/> (a check box in its row, a button a table draws).</summary>
        public void Inside(SpecNode n)
        {
            if (n == null) return;
            inside.Add(n);
            Above(n);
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

        /// <summary>
        /// Writes "layout": the title bar's controls (<paramref name="titleBar"/>, a node of the root; null: none), the root's other nodes,
        /// then each open popover's panel.
        /// </summary>
        public void Write(IOutlineWriter j, SpecNode root, SpecNode titleBar, IOutlineSource src)
        {
            source = src ?? throw new ArgumentNullException(nameof(src));
            j.OpenArray("layout");
            if (titleBar != null)
            {
                j.OpenObject();
                j.OpenArray("bar");
                IReadOnlyList<SpecNode> bar = titleBar.Children;
                for (int i = 0; i < bar.Count; i++)
                {
                    string r = RefOf(bar[i]);
                    if (r != null && On(bar[i])) j.Value(r);
                }
                j.CloseArray();
                j.CloseObject();
            }
            IReadOnlyList<SpecNode> top = root.Children;
            for (int i = 0; i < top.Count; i++)
                if (top[i] != titleBar)
                    Node(j, top[i], false);
            foreach (SpecNode p in root.Descendants())
            {
                if (!IsPopover(p) || !On(p)) continue;
                j.OpenObject();
                j.OpenArray("popover");
                if (!source.Interior(j, p, false, false)) Children(j, p, false);
                j.CloseArray();
                j.CloseObject();
            }
            j.CloseArray();
            source = null;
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
                    j.Value(r);
                    return;
                }
                // its contents in its own group (a table grid's cells, a split's panels)
                j.OpenObject();
                j.Prop("box", r);
                j.OpenArray("items");
                if (n.Children.Count > 0) Group(j, n, false);
                else source.Interior(j, n, false, false);
                j.CloseArray();
                j.CloseObject();
                return;
            }
            string kind = n.Kind;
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
                if (string.IsNullOrEmpty(s)) return;
                j.OpenObject();
                j.Prop(kind == SpecKinds.Header ? "header" : "text", s);
                j.CloseObject();
                return;
            }
            if (kind == SpecKinds.Space) return;
            if (kind == SpecKinds.Badge && n.Children.Count == 0 && !inside.Contains(n))
            {
                // a pill around its text
                j.OpenObject();
                j.OpenArray("row");
                string s = source.TextOf(n);
                if (!string.IsNullOrEmpty(s))
                {
                    j.OpenObject();
                    j.Prop("text", s);
                    j.CloseObject();
                }
                j.CloseArray();
                j.CloseObject();
                return;
            }
            // a button the bridge doesn't list, holding none
            if (kind == SpecKinds.Button && !Holds(n)) return;
            // what the tree doesn't describe: a node of a kind not laid out here (a widget made of parts, a mod's), one with no nodes inside
            // that isn't a plain container, or one a control is drawn in
            bool described = Laid(kind) && !inside.Contains(n);
            if (!described && source.Interior(j, n, inRow, true)) return;
            Group(j, n, inRow);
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
                    j.OpenArray("row");
                    Children(j, n, true);
                    j.CloseArray();
                    j.CloseObject();
                    return;
                case SpecKinds.Grid:
                    j.OpenObject();
                    j.OpenArray("grid");
                    Children(j, n, false);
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
                if (cells.Count > 0 || !source.Cells(j, row))
                    for (int i = 0; i < cells.Count; i++)
                    {
                        j.OpenArray(null);
                        if (On(cells[i])) Node(j, cells[i], true);
                        j.CloseArray();
                    }
                j.CloseArray();
                j.CloseObject();
            }
            j.CloseArray();
            j.CloseObject();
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
