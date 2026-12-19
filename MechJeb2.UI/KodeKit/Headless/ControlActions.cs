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
    public sealed class ListEdits
    {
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
        /// <summary>Runs <paramref name="action"/> on <paramref name="t"/>. Null on success, else what went wrong.</summary>
        /// <summary>The most steps one nudge takes.</summary>
        public const int MaxNudges = 1000;

        public static string Run(CommitTarget t, string action, string[] args)
        {
            if (t == null) return "no control";
            if (t.Removed) return "the control is gone";
            args = args ?? new string[0];
            ControlInfo info = ControlInfo.Of(t);
            if (!info.Enabled) return "the control is disabled";
            using (CommitPath.As(ChangeSource.Agent))
            {
                switch (action)
                {
                    case "flip":
                    case "toggle":
                        return Flip(t);
                    case "set":
                        return Set(t, info, args);
                    case "select":
                        if (t.Model is ListEdits le) return SelectRow(le, args);
                        // a ref skips the bridge's action filter: a kind with no select (a chip, a field) refuses it here
                        if (Array.IndexOf(info.Actions, "select") < 0) return $"no action \"select\" on {info.Kind} \"{info.Label}\"; it has {string.Join(", ", info.Actions)}";
                        return Select(t, info, args);
                    case "channel":
                        return Channel(t, args);
                    case "apply":
                    case "revert":
                    case "defaults":
                        return Form(t, action);
                    case "nudge" when t.Model is TimeFieldModel:
                    case "increment" when t.Model is TimeFieldModel:
                    case "decrement" when t.Model is TimeFieldModel:
                        return NudgeTime((TimeFieldModel)t.Model, action, args);
                    case "nudge":
                    case "increment":
                    case "decrement":
                        return Nudge(t, action, args);
                    case "move":
                    case "add":
                        return ListEdit(t, action, args);
                    default:
                        return $"no action \"{action}\" on {info.Kind} \"{info.Label}\"; it has {string.Join(", ", info.Actions)}";
                }
            }
        }

        const ChangeSource Agent = ChangeSource.Agent;

        static string Form(CommitTarget t, string action)
        {
            if (!(t.Model is FormModel m)) return NotFor(t, action);
            switch (action)
            {
                case "apply":
                    if (m.Apply(Agent)) return null;
                    if (!m.Valid) return "the form is not valid" + (m.FormErrorShown != null ? ": " + m.FormErrorShown : "");
                    if (!m.Dirty) return "nothing to apply";
                    string blocked = m.BlockedField;
                    return blocked != null ? "the field " + blocked + " can't be written now (disabled or read-only)" : "refused";
                case "revert":
                    return m.Revert(Agent) ? null : "nothing to revert";
                default:
                    return m.Defaults(Agent) ? null : "no default changes anything";
            }
        }

        static string Flip(CommitTarget t)
        {
            switch (t.Model)
            {
                case ToggleModel m:
                    // the toggle's press, as a click
                    return m.Press(0, 0, Agent) ? null : "refused";
                default:
                    return t.Read() is bool b ? Written(t.Write(!b, Agent)) : NotFor(t, "flip");
            }
        }

        static string Set(CommitTarget t, ControlInfo info, string[] args)
        {
            if (args.Length < 1) return "set takes a value";
            string a = args[0] ?? "";
            switch (t.Model)
            {
                case ToggleModel m:
                    if (!bool.TryParse(a, out bool on)) return "set takes true or false";
                    // a chip's state is read live (a program may have changed it since the last sync)
                    bool now = m.Kind == ToggleKind.Chip && t.Read() is bool live ? live : m.On;
                    return now == on || m.Set(on, Agent) ? null : "refused";
                case StepperModel m:
                    m.Type(a, Agent);
                    return m.Valid ? null : $"the field does not accept \"{a}\"";
                case NumberModel m:
                    return m.SetText(a, Agent) ? null : NumberRefusal(m, a);
                case TextFieldModel m:
                    return SetText(m, a);
                // the items that are on, by name or "#n", separated by commas
                case ToggleGroupModel m:
                    return m.SetNames(string.Join(",", args), Agent) ? null : $"set takes item names or \"#n\" of this group, separated by commas";
                case ComboModel m when m.FreeText:
                    return m.SetText(string.Join(" ", args), Agent) ? null : "refused";
                case TimeFieldModel m:
                    // the whole text, as one edit: "1y 23d 4:05:06", "4:05:06", "3600" (seconds), "-" for none
                    return m.SetText(string.Join(" ", args), Agent) ? null : $"the field does not accept \"{string.Join(" ", args)}\"";
                case SliderModel m:
                    if (!double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return "set takes a number";
                    return m.Set((float)d, Agent) || Math.Abs(m.Shown - m.Constrain((float)d)) < 1e-6f ? null : "refused";
                case RangeSliderModel m:
                    // "low..high", or "low,high" or two arguments
                    string both = string.Join(",", args);
                    string[] ends = both.Contains("..") ? both.Split(new[] { ".." }, StringSplitOptions.None) : both.Split(',');
                    if (ends.Length != 2 || !float.TryParse(ends[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float low) ||
                        !float.TryParse(ends[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float high))
                        return "set takes low..high (two numbers)";
                    return m.Set(new FloatRange(low, high), Agent) || m.Shown == m.Constrain(new FloatRange(low, high)) ? null : "refused";
                case ColorModel m:
                    // "r,g,b" given as several arguments is one text
                    string text = string.Join(",", args);
                    if (!ColorModel.TryParse(text, m.Value.Value.A, out _)) return "set takes #rrggbb, #rrggbbaa or r,g,b[,a] from 0 to 1";
                    return m.SetText(text, Agent) ? null : "refused";
                default:
                    if (t.Read() is bool && bool.TryParse(a, out bool b)) return Equals(t.Read(), b) ? null : Written(t.Write(b, Agent));
                    return NotFor(t, "set");
            }
        }

        // one edit: open, the text, Enter; a text it doesn't take ends the edit as Escape would
        static string SetText(TextFieldModel m, string s)
        {
            // more lines than a multi-line field takes: refused before any edit, as the field refuses that text when typed
            if (m.TooManyLines(s)) return $"the field takes at most {m.MaxLines} lines";
            bool opened = m.Begin();
            m.Type(s, Agent);
            TextEditEnd end = m.Submit(Agent);
            if (m.Editing)
            {
                m.Cancel(Agent);
                return $"the field does not accept \"{s}\"";
            }
            if (!opened && end == TextEditEnd.None && (!m.Enabled || m.ReadOnly)) return "the field is read-only";
            return m.ParsesNow() ? null : $"the field does not accept \"{s}\"";
        }

        static string Select(CommitTarget t, ControlInfo info, string[] args)
        {
            if (args.Length < 1) return "select takes an item";
            string[] items = info.Items;
            int k;
            string error;
            if (items == null)
            {
                // no entries known (an arrow selector): only "#n", within the count it has
                if (!TryIndex(args[0], out k)) return "select takes \"#n\" here (the entries are not known)";
                if (t.Model is IndexChoice ic && k >= ic.Count) return "no item " + args[0] + " (" + ic.Count + " items)";
                if (ControlInfo.Drawn(t) is ChoiceModel cm && k >= cm.Count) return "no item " + args[0] + " (" + cm.Count + " items)";
            }
            else if ((k = IndexOf(items, args[0], out error)) < 0) return error;
            switch (ControlInfo.Drawn(t))
            {
                // the item's press, as a click on it
                case ChoiceModel m:
                    return m.Press(ChoiceModel.ItemSlot, k, Agent) ? null : "refused";
                case Switch3Model m:
                    return m.Shown == k || m.Press(Switch3Model.PositionSlot, k, Agent) ? null : "refused";
                // a toggle group's item turns over, as a press on it
                case ToggleGroupModel m:
                    return m.Press(ToggleGroupModel.ItemSlot, k, Agent) ? null : "refused";
                // chips: the entry turns over; a free text: the entry's text is the text
                case ComboModel m when m.MultiSelect:
                    return m.ToggleItem(k, Agent) ? null : "refused";
                case ComboModel m when m.FreeText:
                    return m.SetText(items[k], Agent) ? null : "refused";
                default:
                    return Written(t.Write(k, Agent));
            }
        }

        // channel name value: one channel of a colour, 0 to 1 (r, g, b, a; h, s, v)
        static string Channel(CommitTarget t, string[] args)
        {
            if (!(t.Model is ColorModel m)) return NotFor(t, "channel");
            if (args.Length != 2) return "channel takes a name (r, g, b, a, h, s, v) and a number from 0 to 1, and nothing else";
            if (!ColorModel.TryChannel(args[0], out ColorChannel ch)) return $"no channel \"{args[0]}\" (r, g, b, a, h, s, v)";
            if (!double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsNaN(d) || double.IsInfinity(d) || d < 0 || d > 1) return "channel takes a number from 0 to 1";
            return m.SetChannel(ch, (float)d, Agent) ? null : "refused";
        }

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

        static string Nudge(CommitTarget t, string action, string[] args)
        {
            if (t.Model is NumberModel nm) return NudgeNumber(nm, action, args);
            if (!(t.Model is StepperModel m)) return NotFor(t, action);
            int n = action == "decrement" ? -1 : 1;
            bool big = false;
            foreach (string a in args)
            {
                if (a == "big") big = true;
                else if (int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)) n = action == "decrement" ? -Math.Abs(c) : c;
                else if (a == "up" || a == "+") n = Math.Abs(n);
                else if (a == "down" || a == "-") n = -Math.Abs(n);
                else return "nudge takes a count (+3, -1) and \"big\"";
            }
            if (n == 0) return "nudge by 0";
            if (Math.Abs((long)n) > MaxNudges) return "nudge takes at most " + MaxNudges + " steps";
            for (int i = 0; i < Math.Abs(n); i++)
                if (!m.Nudge(Math.Sign(n), big, Agent)) return "refused";
            return null;
        }

        // nudge [+n|-n]: a number field's step, n times, each a commit; it stops at the range's end
        static string NudgeNumber(NumberModel m, string action, string[] args)
        {
            if (m.Step <= 0) return "the field has no step";
            int n = action == "decrement" ? -1 : 1;
            foreach (string a in args)
            {
                if (int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)) n = action == "decrement" ? -Math.Abs(c) : c;
                else if (a == "up" || a == "+") n = Math.Abs(n);
                else if (a == "down" || a == "-") n = -Math.Abs(n);
                else return "nudge takes a count (+3, -1)";
            }
            if (n == 0) return "nudge by 0";
            if (Math.Abs((long)n) > MaxNudges) return "nudge takes at most " + MaxNudges + " steps";
            for (int i = 0; i < Math.Abs(n); i++)
                if (!m.Nudge(Math.Sign(n), Agent)) return i > 0 ? null : "refused";
            return null;
        }

        // nudge [+n|-n] [year|day|hour|minute|second]: a time field's segment (the seconds when none is named), n times, each a commit
        static string NudgeTime(TimeFieldModel m, string action, string[] args)
        {
            int n = action == "decrement" ? -1 : 1;
            TimeSegment segment = TimeSegment.Second;
            foreach (string a in args)
            {
                string word = (a ?? "").ToLowerInvariant();
                if (word == "year" || word == "y") segment = TimeSegment.Year;
                else if (word == "day" || word == "d") segment = TimeSegment.Day;
                else if (word == "hour" || word == "h") segment = TimeSegment.Hour;
                else if (word == "minute" || word == "m") segment = TimeSegment.Minute;
                else if (word == "second" || word == "s") segment = TimeSegment.Second;
                else if (int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)) n = action == "decrement" ? -Math.Abs(c) : c;
                else if (word == "up" || word == "+") n = Math.Abs(n);
                else if (word == "down" || word == "-") n = -Math.Abs(n);
                else return "nudge takes a count (+3, -1) and a segment (year, day, hour, minute, second)";
            }
            if (n == 0) return "nudge by 0";
            if (Math.Abs((long)n) > MaxNudges) return "nudge takes at most " + MaxNudges + " steps";
            for (int i = 0; i < Math.Abs(n); i++)
                if (!m.Step(segment, Math.Sign(n), Agent)) return "refused";
            return null;
        }

        static string ListEdit(CommitTarget t, string action, string[] args)
        {
            if (!(t.Model is ListEdits e)) return NotFor(t, action);
            if (action == "move")
            {
                if (e.Reorder == null) return NotFor(t, action);
                if (args.Length < 2) return "move takes a row and its new place";
                int from = Row(e.Rows(), args[0], out string error);
                if (from < 0) return error;
                if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int to) && !TryIndex(args[1], out to))
                    return "move's place is a number";
                return e.Reorder.Move(from, to, Agent) ? null : "nothing moved";
            }
            if (e.Transfer == null) return NotFor(t, action);
            if (args.Length < 1) return "add takes a source row (its label or #n) and a place";
            int src = Row(e.SourceRows(), args[0], out string err);
            if (src < 0) return err;
            int at = int.MaxValue;
            if (args.Length > 1 && !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out at)) return "add's place is a number";
            return e.Transfer.Transfer(src, at, Agent).Done ? null : "refused";
        }

        // a list's row: its label, "#n", or a plain number
        static int Row(string[] rows, string s, out string error)
        {
            error = null;
            if (rows == null)
            {
                if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) || TryIndex(s, out n)) return n;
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

        static string SelectRow(ListEdits e, string[] args)
        {
            if (e.Select == null) return "the list has no selection";
            if (args.Length < 1) return "select takes a row";
            int k = Row(e.Rows(), args[0], out string error);
            if (k < 0) return error;
            e.Select(k);
            return null;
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

        // ---- an orbiting camera (no commit target: view state) ----

        /// <summary>The verbs <see cref="Orbit"/> takes.</summary>
        public static readonly string[] OrbitActions = { "set", "drag", "wheel", "key", "reset", "click" };

        const string OrbitUsage =
            "a 3D view takes set <yaw> <pitch> <zoom>, drag <dx> <dy>, wheel <notches>, key left|right|up|down|pageup|pagedown|home, reset or click <u> <v>";

        /// <summary>
        /// A 3D view's verbs as the agent, through the model's own calls: <c>set yaw pitch zoom</c> (<see cref="OrbitModel.Set"/>, held to
        /// its limits), <c>drag dx dy</c> in px, y up (<see cref="OrbitModel.Drag"/>), <c>wheel notches</c> (<see cref="OrbitModel.Wheel"/>),
        /// <c>key name</c> (<see cref="OrbitModel.Key"/>), <c>reset</c> (<see cref="OrbitModel.Reset"/>) and <c>click u v</c>, fractions of
        /// the figure from its bottom-left corner (<see cref="OrbitModel.Click"/>). A view that is already there is not an error. Null on
        /// success.
        /// </summary>
        public static string Orbit(OrbitModel m, string action, string[] args)
        {
            if (m == null) return "no 3D view";
            args = args ?? new string[0];
            if (Array.IndexOf(OrbitActions, action) < 0) return OrbitUsage;
            if (!m.Enabled) return "the 3D view is disabled";
            switch (action)
            {
                case "set":
                    if (args.Length < 3 || !Number(args[0], out double yaw) || !Number(args[1], out double pitch) || !Number(args[2], out double zoom))
                        return "set takes yaw, pitch and zoom";
                    m.Set(new OrbitView(yaw, pitch, zoom), Agent);
                    return null;
                case "drag":
                    if (args.Length < 2 || !Number(args[0], out double dx) || !Number(args[1], out double dy)) return "drag takes dx and dy in px";
                    m.Drag(dx, dy, Agent);
                    return null;
                case "wheel":
                    if (args.Length < 1 || !Number(args[0], out double notches)) return "wheel takes a number of notches (positive: closer)";
                    m.Wheel(notches, Agent);
                    return null;
                case "key":
                    if (args.Length < 1 || !Enum.TryParse(args[0], true, out PartKey key)) return OrbitUsage;
                    m.Key(key, Agent);
                    return null;
                case "click":
                    if (args.Length < 2 || !Number(args[0], out double u) || !Number(args[1], out double v)) return "click takes u and v, fractions of the view";
                    return m.Click(u, v, Agent) ? null : "click takes u and v between 0 and 1";
                default:
                    m.Reset(Agent);
                    return null;
            }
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

        static bool Number(string s, out double v) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);

        static string Written(bool ok) => ok ? null : "the value is not of the control's type";

        static string NotFor(CommitTarget t, string action) => $"{ControlInfo.Of(t).Kind} has no action \"{action}\"";

        static bool TryIndex(string s, out int k)
        {
            k = -1;
            return s != null && s.Length > 1 && s[0] == '#' && int.TryParse(s.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out k) && k >= 0;
        }

        /// <summary>
        /// The item by its text: exact (case-insensitive), else the one item it begins; "#n" picks the n-th item (0-based). A text that
        /// begins several items is an error listing them: "10" in [100, 1000] picks neither.
        /// </summary>
        public static int IndexOf(string[] items, string s, out string error)
        {
            error = null;
            s = s ?? "";
            if (TryIndex(s, out int k))
            {
                if (k < items.Length) return k;
                error = "no item " + s + " (" + items.Length + " items)";
                return -1;
            }
            for (int i = 0; i < items.Length; i++)
                if (string.Equals(items[i], s, StringComparison.OrdinalIgnoreCase)) return i;
            int found = -1;
            var begun = new List<string>();
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null && items[i].StartsWith(s, StringComparison.OrdinalIgnoreCase))
                {
                    found = i;
                    begun.Add(items[i]);
                }
            if (begun.Count == 1) return found;
            error = begun.Count == 0
                ? "no item \"" + s + "\" (items: " + string.Join(", ", items) + ")"
                : "\"" + s + "\" begins several items: " + string.Join(", ", begun);
            return -1;
        }
    }
}
