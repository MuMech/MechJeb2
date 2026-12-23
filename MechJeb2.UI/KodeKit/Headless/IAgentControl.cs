#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KodeKit.Headless
{
    /// <summary>
    /// What the agent bridge may read of a model and do with it (ui-sdk's <c>agent</c> key): the model declares its own surface, so
    /// <see cref="ControlInfo.Of(CommitTarget)"/> and <see cref="ControlActions.Run"/> ask it instead of a central list of types.
    /// <list type="bullet">
    /// <item>A commit target's model (<see cref="CommitTarget.Model"/>, or what it draws: a tab panel's tab list) is asked with that
    /// target; a model the bridge lists with no target (a table, a split, a button, a folding header) is asked with null.</item>
    /// <item>A model of another mod that implements it joins the bridge with no KodeKit edit: on a commit target as KodeKit's own, or on a
    /// node of a kind registered with <see cref="AgentKinds.Register(string, SpecNeeds)"/>.</item>
    /// <item>The shared parsing and refusal texts are <see cref="AgentControl"/>'s (net48 and Unity's Mono have no runtime support for default interface members).</item>
    /// <item>Asked when a host reads or acts (a snapshot, a step), never per frame.</item>
    /// </list>
    /// </summary>
    public interface IAgentControl
    {
        /// <summary>
        /// The control's kind as the bridge lists it (switch, choice, stepper…), from the model alone: no value is read or formatted (a
        /// change feed asks it on every commit). <paramref name="target"/> may be null.
        /// </summary>
        string Kind(CommitTarget target);

        /// <summary>
        /// Writes what the bridge lists into <paramref name="into"/>, which comes reset (no kind, label, value, items, actions, range or
        /// error; enabled), or, for a node kind's model (<see cref="AgentKinds.Register(string, SpecNeeds)"/>), filled with what the
        /// node gives (its kind, its text as the label, its value), which stays where the model leaves the field empty; a model a node
        /// stands for with no target (a button, a folding header, a meter) comes with its node's text as the label the same way: the
        /// kind, the label as the model holds it, the value as text, the entries, the actions it takes now, the range, whether its text
        /// is invalid and whether it is busy. Enabled and the form error are the caller's (the root part's Disabled, the field's form).
        /// </summary>
        void Read(CommitTarget target, ControlInfo into);

        /// <summary>
        /// Runs <paramref name="action"/> as <paramref name="source"/> (the caller has opened <c>CommitPath.As(source)</c>). False: the
        /// model doesn't take that action at all, and the caller answers for it (a plain value's flip or set, or what the control has).
        /// True: done when <paramref name="refusal"/> is null, else what a person is told.
        /// </summary>
        bool Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal);
    }

    /// <summary>
    /// What the model of a node tells the bridge besides <see cref="IAgentControl"/>, for its outline and its kept snapshot: the text it
    /// shows now, and whether it heads a section whose body it opens and closes. Optional: a model with neither (a meter) needs it not;
    /// a mod's model on a node of its own implements it to be read as KodeKit's button and folding header are.
    /// </summary>
    public interface IAgentNode
    {
        /// <summary>
        /// The text it shows now (a button's label), the same string while it doesn't change: the bridge compares it by reference, so
        /// reading it allocates nothing. Null: none (its node's text stands for it).
        /// </summary>
        string ShownText { get; }

        /// <summary>
        /// Whether its section's body shows, when it heads a section whose body it opens and closes (a folding header: the outline nests
        /// the body under it, and its title loses its trailing colon); null when it heads none.
        /// </summary>
        bool? Open { get; }
    }

    /// <summary>
    /// A field's model that can say why it refuses a text (a number below its minimum): the bridge's real-input set, which types into the
    /// field, tells the host that instead of only "the field does not accept". Optional.
    /// </summary>
    public interface IAgentField
    {
        /// <summary>Why the field refuses <paramref name="text"/>, for a person.</summary>
        string RefusalOf(string text);
    }

    /// <summary>
    /// The code the models' <see cref="IAgentControl"/> share: the action lists, a value as text, an entry by its text or "#n", a nudge's
    /// count, and a text with its rich-text tags out.
    /// </summary>
    public static class AgentControl
    {
        /// <summary>The action lists the bridge sends (shared: never changed).</summary>
        public static readonly string[] SwitchActions = { "flip", "set" };

        public static readonly string[] SelectActions = { "select" };
        public static readonly string[] CycleActions = { "select", "next", "previous" };
        public static readonly string[] StepperActions = { "nudge", "set" };
        public static readonly string[] SetActions = { "set" };
        public static readonly string[] SelectAndSetActions = { "select", "set" };
        public static readonly string[] ColourActions = { "set", "channel" };
        public static readonly string[] ListActions = { "select", "move", "add" };
        public static readonly string[] FormActions = { "apply", "revert", "defaults" };
        public static readonly string[] PressActions = { "press" };
        public static readonly string[] FoldActions = { "expand", "collapse", "toggle" };
        public static readonly string[] ScrollActions = { "scroll" };
        public static readonly string[] SplitActions = { "size", "collapse" };
        public static readonly string[] NoActions = new string[0];

        /// <summary>A value as the bridge writes it: true or false, a number in the invariant culture, "" for none.</summary>
        public static string Text(object v)
        {
            if (v == null) return "";
            if (v is bool b) return b ? "true" : "false";
            if (v is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return v.ToString();
        }

        /// <summary>The entry <paramref name="i"/> of <paramref name="items"/>, or its number when there is none.</summary>
        public static string ItemText(string[] items, int i) =>
            items != null && i >= 0 && i < items.Length ? items[i] : i.ToString(CultureInfo.InvariantCulture);

        /// <summary>"low..high" with G4 numbers, as a slider's range is listed.</summary>
        public static string Range(double min, double max) =>
            min.ToString("G4", CultureInfo.InvariantCulture) + ".." + max.ToString("G4", CultureInfo.InvariantCulture);

        /// <summary>"refused" when <paramref name="ok"/> is false, else null.</summary>
        public static string Refused(bool ok) => ok ? null : "refused";

        /// <summary>A plain value's write: null when it took, else why not.</summary>
        public static string Written(bool ok) => ok ? null : "the value is not of the control's type";

        /// <summary>"#n" (n ≥ 0) as n.</summary>
        public static bool TryIndex(string s, out int k)
        {
            k = -1;
            return s != null && s.Length > 1 && s[0] == '#' && int.TryParse(s.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out k) && k >= 0;
        }

        /// <summary>
        /// The entry a select names (<paramref name="args"/>[0]): by its text (<see cref="IndexOf"/>), or with no entries known only "#n",
        /// below <paramref name="count"/> when it is known (≥ 0). Null with <paramref name="k"/> set, else the refusal.
        /// </summary>
        public static string Pick(string[] items, int count, string[] args, out int k)
        {
            k = -1;
            if (args.Length < 1) return "select takes an item";
            if (items == null)
            {
                if (!TryIndex(args[0], out k)) return "select takes \"#n\" here (the entries are not known)";
                if (count >= 0 && k >= count) return "no item " + args[0] + " (" + count + " items)";
                return null;
            }
            k = IndexOf(items, args[0], out string error);
            return k < 0 ? error : null;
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

        /// <summary>Whether <paramref name="action"/> is a nudge (nudge, increment, decrement).</summary>
        public static bool IsNudge(string action) => action == "nudge" || action == "increment" || action == "decrement";

        /// <summary>
        /// A nudge's count word: a number (decrement: its negative), up or +, down or -. False: not one of them.
        /// </summary>
        public static bool NudgeWord(string action, string a, ref int n)
        {
            if (int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)) n = action == "decrement" ? -Math.Abs(c) : c;
            else if (a == "up" || a == "+") n = Math.Abs(n);
            else if (a == "down" || a == "-") n = -Math.Abs(n);
            else return false;
            return true;
        }

        /// <summary>A nudge's count checked: 0 and more than <see cref="ControlActions.MaxNudges"/> steps are refused (null: fine).</summary>
        public static string NudgeCount(int n)
        {
            if (n == 0) return "nudge by 0";
            if (Math.Abs((long)n) > ControlActions.MaxNudges) return "nudge takes at most " + ControlActions.MaxNudges + " steps";
            return null;
        }

        /// <summary>A text as a person reads it: rich-text tags and zero-width spaces out, trimmed ("" for null).</summary>
        public static string Clean(string s)
        {
            if (s == null) return "";
            s = s.Replace("\u200B", "");
            if (s.IndexOf('<') < 0) return s.Trim();
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                int end = s[i] == '<' ? TagEnd(s, i) : -1;
                if (end < 0) sb.Append(s[i]);
                else i = end;
            }
            return sb.ToString().Trim();
        }

        // the '>' that ends the tag opening at i (<b>, </color>, <#FF8800>, <alpha=#80>), or -1: a "<" that opens none is a character of
        // the text ("limit < 1 °"), as TMP shows it
        static int TagEnd(string s, int i)
        {
            if (i + 1 >= s.Length || !(char.IsLetter(s[i + 1]) || s[i + 1] == '/' || s[i + 1] == '#')) return -1;
            for (int k = i + 1; k < s.Length; k++)
            {
                if (s[k] == '>') return k;
                if (s[k] == '<') return -1;
            }
            return -1;
        }

        /// <summary>
        /// A range's text kept until its bounds change (a model keeps one, so a snapshot that reads it again makes no string).
        /// </summary>
        public sealed class RangeText
        {
            double min = double.NaN, max = double.NaN;
            string text;

            /// <summary>The text for these bounds: <paramref name="format"/> applied to each, made again only when one changed.</summary>
            public string Of(double lo, double hi, Func<double, string> format)
            {
                if (text == null || lo != min || hi != max)
                {
                    min = lo;
                    max = hi;
                    text = format == null ? Range(lo, hi) : format(lo) + ".." + format(hi);
                }
                return text;
            }
        }
    }
}
