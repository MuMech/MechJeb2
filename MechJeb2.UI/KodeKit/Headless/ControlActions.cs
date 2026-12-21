#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>
    /// The edits of a list a view hands its host on the list's commit target (<see cref="CommitTarget.Model"/>): its rows' labels, the
    /// row selected (what the view's buttons act on), its reorder, and its transfer from another list with that list's labels.
    /// </summary>
    [NotAWidget("a holder of a list's rows, selection, reorder and transfer for a host (the agent bridge); the list's rows are the widgets")]
    public sealed class ListEdits : IAgentControl
    {
        string IAgentControl.Kind(CommitTarget target) => "items";

        // its rows as the items, the row selected as the value, its add's rows as the sources
        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "items";
            into.Items = Rows();
            into.Sources = SourceRows();
            int sel = Selected?.Invoke() ?? -1;
            into.Value = into.Items != null && sel >= 0 && sel < into.Items.Length ? into.Items[sel] : "";
            into.Actions = AgentControl.ListActions;
        }

        // select row (no commit: the selection is view state), move row to, add source-row [at]
        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            string error;
            refusal = null;
            switch (action)
            {
                case "select":
                    if (Select == null) refusal = "the list has no selection";
                    else if (args.Length < 1) refusal = "select takes a row";
                    else
                    {
                        int k = ControlActions.Row(Rows(), args[0], out error);
                        if (k >= 0) Select(k);
                        refusal = error;
                    }
                    return true;
                case "move":
                    if (Reorder == null) return false;
                    if (args.Length < 2)
                    {
                        refusal = "move takes a row and its new place";
                        return true;
                    }
                    int from = ControlActions.Row(Rows(), args[0], out error);
                    if (from < 0) refusal = error;
                    else if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int to) && !AgentControl.TryIndex(args[1], out to))
                        refusal = "move's place is a number";
                    else refusal = Reorder.Move(from, to, source) ? null : "nothing moved";
                    return true;
                case "add":
                    if (Transfer == null) return false;
                    if (args.Length < 1)
                    {
                        refusal = "add takes a source row (its label or #n) and a place";
                        return true;
                    }
                    int src = ControlActions.Row(SourceRows(), args[0], out error);
                    int at = int.MaxValue;
                    if (src < 0) refusal = error;
                    else if (args.Length > 1 && !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out at)) refusal = "add's place is a number";
                    else refusal = AgentControl.Refused(Transfer.Transfer(src, at, source).Done);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The rows' count and labels (null: not listed).</summary>
        public Func<int> Count;
        public Func<int, string> Label;

        /// <summary>The row selected (-1: none) and how to select one (a click on it: no commit, the selection is view state).</summary>
        public Func<int> Selected;
        public Action<int> Select;

        /// <summary>The rows <see cref="Transfer"/> adds from (the registry), by label.</summary>
        public Func<int> SourceCount;
        public Func<int, string> SourceLabel;

        /// <summary>The rows' labels now (null when the view gave none).</summary>
        public string[] Rows() => Labels(Count, Label);

        /// <summary>The source rows' labels now (null when the view gave none).</summary>
        public string[] SourceRows() => Labels(SourceCount, SourceLabel);

        static string[] Labels(Func<int> count, Func<int, string> label)
        {
            if (count == null || label == null) return null;
            var a = new string[Math.Max(0, count())];
            for (int i = 0; i < a.Length; i++) a[i] = label(i) ?? "";
            return a;
        }

        /// <summary>Moves the list's rows (null: none).</summary>
        public ReorderModel Reorder;

        /// <summary>Adds rows from another list (null: none).</summary>
        public TransferModel Transfer;
    }

    /// <summary>
    /// The number of entries of a choice a host draws without a model of its own, on its commit target
    /// (<see cref="CommitTarget.Model"/>): a host's select by "#n" is refused past it. KodeKit's arrow selector and selection
    /// grid are <see cref="ChoiceModel"/>s now and no longer use it.
    /// </summary>
    [NotAWidget("the entry count of a model-less choice (arrow selector, selection grid) for a host; the widget's buttons are the parts")]
    public sealed class IndexChoice
    {
        readonly Func<int> count;

        public IndexChoice(Func<int> count) => this.count = count;

        /// <summary>The entries now.</summary>
        public int Count => count?.Invoke() ?? 0;
    }

    /// <summary>
    /// What an agent does to a control, through the model that draws it, as the agent (<see cref="ChangeSource.Agent"/>, also as the
    /// imposed source of <see cref="CommitPath.As"/>): the actions <see cref="ControlInfo.Actions"/> lists.
    /// <list type="bullet">
    /// <item>flip, set true|false: a switch, a check box or a chip; set to the value it has changes nothing.</item>
    /// <item>select item: a choice, tabs, a list, a three-way switch, a drop-down, a selection grid: the item by its text (exact,
    /// case-insensitive, else the one item it begins) or "#n" (0-based). A choice picked again still calls its setter, as a click
    /// does.</item>
    /// <item>nudge [+n|-n] [big]: a stepper's − or + (n times, each a commit; big: ×10). set text: a stepper's, a field's or an inline
    /// edit's text, as one edit (begin, type, submit: one commit); a text the field doesn't take is an error, the edit cancelled.</item>
    /// <item>set number: a slider, constrained to its range.</item>
    /// <item>A time field (<see cref="TimeFieldModel"/>): set text ("1y 23d 4:05:06", "4:05:06", "3600" seconds, "-" for none), one edit;
    /// nudge [+n|-n] [year|day|hour|minute|second]: a segment's step, n times (the seconds when none is named), each a commit.</item>
    /// <item>set colour: a colour picker takes #rrggbb, #rrggbbaa, r,g,b[,a] from 0 to 1 (also as separate arguments) or the RGBA(...)
    /// text its value shows; a text without alpha keeps the colour's alpha. channel name value: one channel from 0 to 1 (r, g, b, a
    /// with the others as they are; h, s, v with the other two of the picker).</item>
    /// <item>select row, move row to, add source-row [at]: a list's rows (<see cref="ListEdits"/>), a row by its label, "#n" or its
    /// number; add takes a row of the list it adds from (the registry) and its place (default: the end). A select is no commit.</item>
    /// <item>scroll pixels|top|bottom|to offset|fraction f|notches n: a scroll list a view named for the agent
    /// (<see cref="Scroll"/>, not a commit target: a scroll is view state, no commit). Pixels are signed, positive down; notches are
    /// wheel notches, positive up, as the wheel reports them.</item>
    /// <item>apply, revert, defaults: a form (<see cref="FormModel"/>): Apply writes every draft as one change and says why it
    /// didn't (invalid, nothing to write); Revert drops the drafts; Defaults drafts the defaults.</item>
    /// <item>A nudge takes at most <see cref="MaxNudges"/> steps: a count past it is an error (each step is a commit on the main thread).</item>
    /// <item>A disabled control, a removed target, an unknown action or a wrong argument is an error message; null is success.</item>
    /// </list>
    /// </summary>
    public static class ControlActions
    {
        /// <summary>The most steps one nudge takes.</summary>
        public const int MaxNudges = 1000;

        /// <summary>
        /// Runs <paramref name="action"/> on <paramref name="t"/>: through the model it draws (<see cref="IAgentControl.Run"/>), else as
        /// a plain value (a flip or a set of a bool, a select of an index). Null on success, else what went wrong.
        /// </summary>
        public static string Run(CommitTarget t, string action, string[] args)
        {
            if (t == null) return "no control";
            if (t.Removed) return "the control is gone";
            args = args ?? new string[0];
            ControlInfo info = ControlInfo.Of(t);
            if (!info.Enabled) return "the control is disabled";
            using (CommitPath.As(Agent))
            {
                // what every control refuses the same way, before its model is asked
                if (action == "set" && args.Length < 1) return "set takes a value";
                // a ref skips the bridge's action filter: a kind with no select (a chip, a field) refuses it here
                if (action == "select" && Array.IndexOf(info.Actions, "select") < 0) return NoAction(info, action);
                IAgentControl model = ControlInfo.AgentOf(t);
                if (model != null && model.Run(t, action, args, Agent, out string refusal)) return refusal;
                return Plain(t, info, action, args);
            }
        }

        const ChangeSource Agent = ChangeSource.Agent;

        /// <summary>
        /// Runs <paramref name="action"/> on a model with no commit target (a node kind's, <see cref="AgentKinds.Register(string, SpecNeeds)"/>,
        /// or a control the bridge lists from its model), after the refusal <see cref="Run"/> gives every control first: a set
        /// with no value (a model's set reads its first argument). False: the model doesn't take the action, and the caller answers.
        /// </summary>
        public static bool RunModel(IAgentControl model, string action, string[] args, out string refusal)
        {
            args = args ?? new string[0];
            if (action == "set" && args.Length < 1)
            {
                refusal = "set takes a value";
                return true;
            }
            using (CommitPath.As(Agent))
                return model.Run(null, action, args, Agent, out refusal);
        }

        // an action the model doesn't take (or a target with no model): a plain value's flip, set and select, else the refusal
        static string Plain(CommitTarget t, ControlInfo info, string action, string[] args)
        {
            switch (action)
            {
                case "flip":
                case "toggle":
                    return t.Read() is bool b ? AgentControl.Written(t.Write(!b, Agent)) : NotFor(t, "flip");
                case "set":
                    if (t.Read() is bool && bool.TryParse(args[0] ?? "", out bool on)) return Equals(t.Read(), on) ? null : AgentControl.Written(t.Write(on, Agent));
                    return NotFor(t, "set");
                case "select":
                    // no entries known (an arrow selector with no model): only "#n", within the count it has
                    string error = AgentControl.Pick(info.Items, t.Model is IndexChoice ic ? ic.Count : -1, args, out int k);
                    return error ?? AgentControl.Written(t.Write(k, Agent));
                case "channel":
                case "apply":
                case "revert":
                case "defaults":
                case "nudge":
                case "increment":
                case "decrement":
                case "move":
                case "add":
                    return NotFor(t, action);
                default:
                    return NoAction(info, action);
            }
        }

        static string NoAction(ControlInfo info, string action) => $"no action \"{action}\" on {info.Kind} \"{info.Label}\"; it has {string.Join(", ", info.Actions)}";

        /// <summary>Why a number field refuses <paramref name="s"/>.</summary>
        public static string NumberRefusal(NumberModel m, string s)
        {
            switch (m.Check(s, out _))
            {
                case NumberProblem.BelowMin: return $"the field does not accept \"{s}\": below its minimum {m.TextOf(m.Min)}";
                case NumberProblem.AboveMax: return $"the field does not accept \"{s}\": above its maximum {m.TextOf(m.Max)}";
                default: return $"the field does not accept \"{s}\"";
            }
        }

        /// <summary>A list's row (<see cref="ListEdits"/>): its label, "#n", or a plain number; -1 with the error.</summary>
        internal static int Row(string[] rows, string s, out string error)
        {
            error = null;
            if (rows == null)
            {
                if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || AgentControl.TryIndex(s, out n)) return n;
                error = "the rows are not known: give #n";
                return -1;
            }
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int k))
            {
                if (k >= 0 && k < rows.Length) return k;
                error = "no row " + s + " (" + rows.Length + " rows)";
                return -1;
            }
            return IndexOf(rows, s, out error);
        }

        // ---- a file picker in a dialog (no commit target) ----

        /// <summary>The verbs <see cref="Picker"/> takes, for a dialog whose <see cref="DialogModel.Subject"/> is a file picker.</summary>
        public static readonly string[] PickerActions = { "select", "open", "go" };

        const string PickerUsage = "a file picker takes select <file key|label|#n>, open <folder key|label|#n> or go <crumb label|key|#n>";

        /// <summary>
        /// A file picker's verbs as the agent: <c>select file</c> (the file by key, name or "#n" of the rows shown: it is selected and its
        /// folder becomes the one in use), <c>open folder</c> (the folder is opened and becomes the one in use) and <c>go crumb</c> (the
        /// path cut after that place: its label, key or "#n" of the path, 0 the root). A name that begins several rows is an error
        /// listing them. A folder given to select, a file to open, an unlisted row or a disabled picker is an error; a place that is
        /// already the one in use is not. Null on success.
        /// </summary>
        public static string Picker(FilePickerModel m, string action, string[] args)
        {
            if (m == null) return "no file picker";
            args = args ?? new string[0];
            if (action != "select" && action != "open" && action != "go") return PickerUsage;
            if (args.Length < 1) return action + " takes " + (action == "go" ? "a place of the path" : action == "open" ? "a folder" : "a file");
            if (!m.Enabled) return "the file picker is disabled";
            using (CommitPath.As(Agent))
            {
                if (action == "go")
                {
                    int index = PathIndex(m.Path, args[0], out string e);
                    if (index < 0) return e;
                    return index == m.Path.Count - 1 || m.Path.Go(index, Agent) ? null : "the place can't be reached";
                }
                string key = PickerRow(m, args[0], out string error);
                if (key == null) return error;
                TreeNode<FileEntry> n = m.Tree.Get(key);
                if (action == "select")
                {
                    if (n.IsBranch) return "\"" + n.Label + "\" is a folder: open it";
                    // as a click: only a row that shows (a file under a closed folder needs that folder opened first)
                    if (!m.IsShown(key)) return "\"" + n.Label + "\" is in a closed folder: open " + (n.Parent != null ? n.Parent.Key : m.Root) + " first";
                    return m.Select(key, Agent) || m.Selected == key ? null : "the file can't be selected";
                }
                if (!n.IsBranch) return "\"" + n.Label + "\" is a file: select it";
                return m.Go(key, Agent) ? null : "the folder can't be opened";
            }
        }

        // a row of the tree by its key, its name or "#n" of the rows shown; null with the error
        static string PickerRow(FilePickerModel m, string s, out string error)
        {
            error = null;
            TreeNode<FileEntry> n = m.Tree.Get(s);
            if (n != null && !n.Value.IsPlaceholder) return n.Key;
            IReadOnlyList<TreeRow<FileEntry>> rows = m.Tree.VisibleRows;
            var labels = new List<string>(rows.Count);
            var keys = new List<string>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Node.Value.IsPlaceholder) continue;
                labels.Add(rows[i].Node.Label);
                keys.Add(rows[i].Node.Key);
            }
            int k = IndexOf(labels.ToArray(), s, out error);
            return k < 0 ? null : keys[k];
        }

        // a place of the path by its key, its label or "#n"
        static int PathIndex(BreadcrumbModel path, string s, out string error)
        {
            error = null;
            var labels = new string[path.Count];
            for (int i = 0; i < labels.Length; i++)
            {
                if (path.KeyAt(i) == s) return i;
                labels[i] = path.LabelAt(i) ?? path.KeyAt(i);
            }
            return IndexOf(labels, s, out error);
        }

        /// <summary>
        /// What a file picker shows an agent, in a dialog's description: the folder in use, the file selected, the places of the path and
        /// the rows shown ("key (folder, open)" or "key"), at most <c>maxRows</c>.
        /// </summary>
        public static string PickerSummary(FilePickerModel m, int maxRows = 200)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("folder: ").Append(m.Current).Append("; selected: ").Append(m.Selected ?? "none").Append("; path:");
            for (int i = 0; i < m.Path.Count; i++) sb.Append(i == 0 ? " " : " > ").Append(m.Path.LabelAt(i) ?? m.Path.KeyAt(i));
            sb.Append("; rows:");
            IReadOnlyList<TreeRow<FileEntry>> rows = m.Tree.VisibleRows;
            int shown = 0;
            for (int i = 0; i < rows.Count && shown < maxRows; i++)
            {
                TreeNode<FileEntry> n = rows[i].Node;
                if (n.Value.IsPlaceholder) continue;
                sb.Append(shown++ == 0 ? " " : ", ").Append(n.Key);
                if (n.IsBranch) sb.Append(rows[i].Open ? " (folder, open)" : " (folder)");
            }
            if (shown == 0) sb.Append(" none");
            return sb.ToString();
        }

        // ---- a node canvas (no commit target) ----

        /// <summary>The verbs <see cref="Canvas"/> takes.</summary>
        public static readonly string[] CanvasActions = { "select", "link", "move", "remove", "zoom", "pan", "reset" };

        const string CanvasUsage = "a node canvas takes select node|link <id>|none, link <port id> <port id>, move <node id> <x> <y>, remove, zoom <factor> [x y], pan <dx> <dy> or reset";

        /// <summary>The canvas's value as an agent reads it: the selection, "node id" or "link id", or "" for none.</summary>
        public static string CanvasValue(CanvasModel m) =>
            m.SelectedKind == CanvasSelection.None ? "" : (m.SelectedKind == CanvasSelection.Node ? "node " : "link ") + m.SelectedId;

        /// <summary>
        /// The canvas's items as an agent reads them, with the ids its verbs take: each node (<c>node id "label" x,y</c>, its top-left
        /// corner in world units; a quote in the label is written <c>\"</c>) followed by its ports (<c>port id out|in</c>), then each
        /// link (<c>link id from -> to</c>, port ids). Made when a snapshot is read, never per frame.
        /// </summary>
        public static string[] CanvasItems(CanvasModel m)
        {
            var items = new List<string>();
            IReadOnlyList<CanvasNode> nodes = m.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                CanvasNode n = nodes[i];
                items.Add("node " + n.Id + " \"" + (n.Label ?? n.Id).Replace("\"", "\\\"") + "\" " + n.X.ToString("0.##", CultureInfo.InvariantCulture) + "," +
                    n.Y.ToString("0.##", CultureInfo.InvariantCulture));
                for (int k = 0; k < n.Ports.Count; k++)
                    items.Add("port " + n.Ports[k].Id + (n.Ports[k].Output ? " out" : " in"));
            }
            IReadOnlyList<CanvasLink> links = m.Links;
            for (int i = 0; i < links.Count; i++)
                items.Add("link " + links[i].Id + " " + links[i].From + " -> " + links[i].To);
            return items.ToArray();
        }

        /// <summary>
        /// A node canvas's verbs as the agent, through the model's own calls:
        /// <list type="bullet">
        /// <item><c>select node|link id</c> (or <c>select none</c>): <see cref="CanvasModel.SelectNode"/>, <see cref="CanvasModel.SelectLink"/>,
        /// <see cref="CanvasModel.ClearSelection"/>; the item already selected is not an error.</item>
        /// <item><c>link outputPortId inputPortId</c> (either order): <see cref="CanvasModel.BeginLink"/> then <see cref="CanvasModel.LinkTo"/>
        /// (a pending link is dropped first); a refused link is an error saying <see cref="CanvasModel.LastRefusal"/>.</item>
        /// <item><c>move nodeId x y</c>: the node's top-left corner in world units: <see cref="CanvasModel.BeginNodeDrag"/>,
        /// <see cref="CanvasModel.DragNodeBy"/> (held inside the world), <see cref="CanvasModel.EndNodeDrag"/>: the host's move runs once.
        /// A node already there is not an error.</item>
        /// <item><c>remove</c>: the selected node or link, <see cref="CanvasModel.RemoveSelected"/>.</item>
        /// <item><c>zoom factor [x y]</c>: <see cref="CanvasModel.ZoomAt"/> about the point of the view (default: its middle); <c>pan dx dy</c>:
        /// the window moves as a drag of dx, dy view units does; <c>reset</c>: <see cref="CanvasModel.Reset"/>. A view that is already
        /// there is not an error.</item>
        /// </list>
        /// Null on success.
        /// </summary>
        public static string Canvas(CanvasModel m, string action, string[] args)
        {
            if (m == null) return "no node canvas";
            args = args ?? new string[0];
            if (Array.IndexOf(CanvasActions, action) < 0) return CanvasUsage;
            if (!m.Enabled) return "the node canvas is disabled";
            using (CommitPath.As(Agent))
            {
                switch (action)
                {
                    case "select":
                        return CanvasSelect(m, args);
                    case "remove":
                        return m.RemoveSelected(Agent) ? null : "nothing is selected to remove (or the host can't remove it)";
                    case "reset":
                        m.Reset(Agent);
                        return null;
                    case "link":
                        return CanvasLinkPorts(m, args);
                    case "move":
                        return CanvasMove(m, args);
                    case "zoom":
                        if (args.Length < 1 || !Number(args[0], out float factor) || factor <= 0) return "zoom takes a factor above 0 and optionally a point of the view";
                        float px = m.ViewWidth / 2, py = m.ViewHeight / 2;
                        if (args.Length > 1 && (args.Length < 3 || !Number(args[1], out px) || !Number(args[2], out py))) return "zoom takes a factor, then x and y of the view";
                        if (m.ViewWidth <= 0) return "the canvas has no view yet";
                        m.ZoomAt(factor, px, py, Agent);
                        return null;
                    default:
                        if (args.Length < 2 || !Number(args[0], out float dx) || !Number(args[1], out float dy)) return "pan takes dx and dy in view units";
                        if (!m.BeginPan()) return "the canvas has no view yet";
                        m.PanDragBy(dx, dy);
                        m.EndPan();
                        return null;
                }
            }
        }

        static string CanvasSelect(CanvasModel m, string[] args)
        {
            if (args.Length == 1 && args[0] == "none")
            {
                m.ClearSelection(Agent);
                return null;
            }
            if (args.Length < 2 || args[0] != "node" && args[0] != "link") return "select takes node or link and an id, or none";
            bool node = args[0] == "node";
            int i = node ? m.FindNode(args[1]) : m.FindLink(args[1]);
            if (i < 0) return "no " + args[0] + " \"" + args[1] + "\"";
            bool done = node ? m.SelectNode(i, Agent) : m.SelectLink(i, Agent);
            return done || m.SelectedId == args[1] && m.SelectedKind == (node ? CanvasSelection.Node : CanvasSelection.Link) ? null : "can't select it";
        }

        static string CanvasLinkPorts(CanvasModel m, string[] args)
        {
            if (args.Length < 2) return "link takes two port ids";
            PortRef a = m.FindPort(args[0]), b = m.FindPort(args[1]);
            if (a.IsNone) return "no port \"" + args[0] + "\"";
            if (b.IsNone) return "no port \"" + args[1] + "\"";
            m.CancelLink();
            if (!m.BeginLink(a)) return "the link can't begin there";
            if (m.LinkTo(b, Agent)) return null;
            return "the link is refused: " + m.LastRefusal;
        }

        static string CanvasMove(CanvasModel m, string[] args)
        {
            if (args.Length < 3 || !Number(args[1], out float x) || !Number(args[2], out float y)) return "move takes a node id, x and y";
            int i = m.FindNode(args[0]);
            if (i < 0) return "no node \"" + args[0] + "\"";
            if (m.ScaleX <= 0 || m.ScaleY <= 0) return "the canvas has no view yet";
            CanvasNode n = m.Nodes[i];
            if (!m.BeginNodeDrag(i, Agent)) return "the node can't be moved (the canvas has no move, or a drag is on)";
            // DragNodeBy takes view units: the world's distance at the view's scale
            m.DragNodeBy((float)((x - n.X) * m.ScaleX), (float)((y - n.Y) * m.ScaleY));
            m.EndNodeDrag();
            return null;
        }

        // ---- a scroll list (no commit target) ----

        const string ScrollUsage = "scroll takes pixels (signed, + down), top, bottom, to <offset>, fraction <0..1> or notches <n> (+ up)";

        /// <summary>
        /// Scrolls <paramref name="m"/> as the agent: <c>pixels</c> (signed, positive down), <c>top</c>, <c>bottom</c>,
        /// <c>to offset</c>, <c>fraction f</c> (0 the top, 1 the end) or <c>notches n</c> (the wheel's, positive up). The offset is
        /// clamped. A list that fits its view, a missing or wrong number is an error; a scroll already at its end is not. Null on success.
        /// </summary>
        public static string Scroll(ScrollAreaModel m, string[] args)
        {
            if (m == null) return "no scroll list";
            args = args ?? new string[0];
            if (args.Length < 1) return ScrollUsage;
            if (!m.Overflows) return "the list fits its view: nothing to scroll";
            const ChangeSource agent = ChangeSource.Agent;
            string a = (args[0] ?? "").Trim().ToLowerInvariant();
            switch (a)
            {
                case "top":
                    m.SetOffset(0, agent);
                    return null;
                case "bottom":
                    m.SetOffset(m.MaxOffset, agent);
                    return null;
                case "to":
                case "fraction":
                case "notches":
                    if (args.Length < 2 || !Number(args[1], out float v)) return a + " takes a number: " + ScrollUsage;
                    if (a == "to") m.SetOffset(v, agent);
                    else if (a == "fraction") m.SetFraction(v, agent);
                    else m.Wheel(v, agent);
                    return null;
                default:
                    if (!Number(args[0], out float d)) return ScrollUsage;
                    m.ScrollBy(d, agent);
                    return null;
            }
        }

        /// <summary>A scroll list's value for a host: its offset and the most it scrolls, in pixels ("25 of 300"; "0 of 0" when it fits).</summary>
        public static string ScrollValue(ScrollAreaModel m) => Pixels(m.Offset) + " of " + Pixels(m.MaxOffset);

        /// <summary>A scroll list's range for a host ("0..300").</summary>
        public static string ScrollRange(ScrollAreaModel m) => "0.." + Pixels(m.MaxOffset);

        static string Pixels(float v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

        static bool Number(string s, out float v) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        static string NotFor(CommitTarget t, string action) => $"{ControlInfo.Of(t).Kind} has no action \"{action}\"";

        /// <summary>
        /// The item by its text: exact (case-insensitive), else the one item it begins; "#n" picks the n-th item (0-based). A text that
        /// begins several items is an error listing them: "10" in [100, 1000] picks neither (<see cref="AgentControl.IndexOf"/>).
        /// </summary>
        public static int IndexOf(string[] items, string s, out string error) => AgentControl.IndexOf(items, s, out error);
    }
}
