#nullable disable
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>A part of a window as a view holds it: the <see cref="SpecNode"/> its factory recorded.</summary>
    public interface IPart
    {
        SpecNode Node { get; }
    }

    /// <summary>What a node of a kind must carry for its description to be complete (<see cref="SpecNode.Missing"/>).</summary>
    [Flags]
    public enum SpecNeeds
    {
        None = 0,

        /// <summary>The headless model the factory made (a value widget's, a button's, a fold's).</summary>
        Model = 1,

        /// <summary>The commit target the widget's edits take.</summary>
        Target = 2,

        /// <summary>Its text: a '#key' or a literal (a label's, a button's, a section's title).</summary>
        Text = 4,

        /// <summary>The style part its look is painted as.</summary>
        Part = 8,

        /// <summary>Its value now, as shown (a read-out).</summary>
        Value = 16
    }

    /// <summary>
    /// The node kinds a window's factories record, and what each must carry. A value widget's kind is its commit target's
    /// (<see cref="CommitTarget.Kind"/>); the rest are named here. Another mod registers its own kind with <see cref="Register"/>.
    /// </summary>
    public static class SpecKinds
    {
        public const string Window = "window";
        public const string Row = "row";
        public const string Column = "column";
        public const string Box = "box";
        public const string Grid = "grid";

        /// <summary>Cells left to right that wrap at the width (a flow): a row that wraps.</summary>
        public const string Flow = "flow";

        /// <summary>Rows of cells in shared columns (a property grid): each child a row, each of its children a cell (<see cref="SpecNode.FlexColumn"/>).</summary>
        public const string Columns = "columns";

        public const string Section = "section";
        public const string Group = "group";
        public const string Panel = "panel";
        public const string Scroll = "scroll";
        public const string Label = "label";
        public const string Header = "header";
        public const string Paragraph = "paragraph";
        public const string Readout = "readout";
        public const string Rule = "rule";
        public const string Space = "space";
        public const string Button = "button";
        public const string Bar = "bar";
        public const string Meter = "meter";
        public const string Pips = "pips";
        public const string Status = "status";
        public const string Badge = "badge";
        public const string Table = "table";

        /// <summary>A virtual list: its rows are pooled views of its model's items, not nodes of their own.</summary>
        public const string List = "list";
        public const string Split = "split";
        public const string Canvas = "canvas";
        public const string Custom = "custom";

        static readonly Dictionary<string, SpecNeeds> needs = new Dictionary<string, SpecNeeds>
        {
            { Window, SpecNeeds.Text },
            { Row, SpecNeeds.None },
            { Column, SpecNeeds.None },
            { Box, SpecNeeds.None },
            { Grid, SpecNeeds.None },
            { Flow, SpecNeeds.None },
            { Columns, SpecNeeds.None },
            { Section, SpecNeeds.Model | SpecNeeds.Text | SpecNeeds.Part },
            { Group, SpecNeeds.Model | SpecNeeds.Text | SpecNeeds.Part },
            { Panel, SpecNeeds.None },
            { Scroll, SpecNeeds.None },
            { Label, SpecNeeds.Text },
            { Header, SpecNeeds.Text },
            { Paragraph, SpecNeeds.Text },
            { Readout, SpecNeeds.Value },
            { Rule, SpecNeeds.None },
            { Space, SpecNeeds.None },
            { Button, SpecNeeds.Model | SpecNeeds.Part },
            { Bar, SpecNeeds.Model },
            { Meter, SpecNeeds.Model },
            { Pips, SpecNeeds.Model },
            { Status, SpecNeeds.Model },
            { Badge, SpecNeeds.Text },
            { Table, SpecNeeds.Model },
            { List, SpecNeeds.Model },
            { Split, SpecNeeds.Model },
            { Canvas, SpecNeeds.Model },
            { Custom, SpecNeeds.None }
        };

        /// <summary>What a node of <paramref name="kind"/> must carry; a value widget (any kind not named here) needs its model and target.</summary>
        public static SpecNeeds Needs(string kind) =>
            kind != null && needs.TryGetValue(kind, out SpecNeeds n) ? n : SpecNeeds.Model | SpecNeeds.Target;

        /// <summary>Whether <paramref name="kind"/> is a structural or display kind named here (else a value widget's or a mod's).</summary>
        public static bool IsNamed(string kind) => kind != null && needs.ContainsKey(kind);

        /// <summary>The kinds named here.</summary>
        public static IEnumerable<string> Named => needs.Keys;

        /// <summary>
        /// The kinds KodeKit's uGUI renderer draws (its <c>SpecRenderers</c>, one function each): <c>KodeWindow.Draw</c> draws each from
        /// a node, and the kind's factories that return a part draw through that function once a mod replaced it. The kinds a
        /// factory records that are not here are in <see cref="NotDrawn"/>, with the reason.
        /// </summary>
        public static readonly IReadOnlyList<string> Drawn = new[]
        {
            Label, Header, Paragraph, Readout, Rule, Row, Panel, Box, Button, "Switch", "CheckBox", "Field",
            Column, Grid, Flow, Space, Section, Group,
            Badge, Status, Pips,
            "Switch3", "Segmented", "SelectionGrid", "ArrowSelector", "Chip", "ToggleGroup", "Slider", "Stepper"
        };

        /// <summary>
        /// The kinds KodeKit's factories record that its uGUI renderer does not draw from a node, and why: each is drawn by its
        /// factory alone.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> NotDrawn = new Dictionary<string, string>
        {
            { Window, "the window's root, built by the window itself, not by a factory in a parent" },
            { Custom, "a widget of its own drawn by its factory (a breadcrumb, a menu bar, a split button, a resize grip): a hook by design" },
            { Scroll, "its factory returns the scroll view and its content, which the view fills with uGUI objects" },
            { Columns, "its factory returns a property grid, which the view adds rows to" },
            { Meter, "its factory returns a handle the view sizes and reads (MeterHandle)" },
            { Bar, "its factory returns the action bar's two button rows (ActionBarRow), which the view fills" },
            { Table, "its factory returns the table (TableGrid), whose columns and rows the view adds" },
            { List, "its factory returns the virtual list, whose rows the view binds" },
            { Split, "its factory returns the split view, whose panels the view fills" },
            { Canvas, "a graph, a node canvas or a timeline: its factory returns the view the caller draws on" },
            { "RangeSlider", "its factory returns the range slider's view (RangeSliderView)" },
            { "ComboBox", "built by the ComboBox class, which the view holds" },
            { "TimeField", "its factory returns the input field" },
            { "InlineEdit", "its factory returns the input field" },
            { "ColorPicker", "built by the ColorPicker class, which the view holds" },
            { "Form", "its factory returns the form's view, whose fields the view adds" },
            { "MasterDetail", "its factory returns the detail panel the view builds in, beside the list it draws" }
        };

        /// <summary>
        /// The <c>IPart</c> factories that record a kind in <see cref="Drawn"/> but always build through their own code, never through
        /// that kind's renderer once a mod replaced it, and why. The rest of the kind's factories go to the renderer.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> NotRouted = new Dictionary<string, string>
        {
            { "LiveLabel", "a Readout whose text the caller writes into the returned label later: a replaced renderer gives no label to write" },
            { "KbdChip", "a Badge of several key chips, one styled part each, not the one text a Badge node holds" },
            { "LazyPanel", "a Panel whose contents a callback builds into a Layout when first shown" },
            { "Section (with a build callback)", "a Section whose body a callback builds into a Layout when first opened" }
        };

        static readonly HashSet<string> builtIn = new HashSet<string>(needs.Keys);

        /// <summary>Whether <paramref name="kind"/> is one of KodeKit's own kinds named here (not one a mod registered).</summary>
        public static bool IsBuiltIn(string kind) => kind != null && builtIn.Contains(kind);

        /// <summary>Registers a mod's own node kind and what it must carry (a kind already named keeps its needs).</summary>
        public static void Register(string kind, SpecNeeds what)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("a kind needs a name", nameof(kind));
            if (!needs.ContainsKey(kind)) needs.Add(kind, what);
        }
    }

    /// <summary>
    /// One node of a <see cref="WindowSpec"/>: what a factory made (its kind, model, commit target, style part, text and
    /// visibility) and the nodes inside it, in order. It holds no Unity type: a renderer keeps its own object in
    /// <see cref="View"/>, opaque here.
    /// </summary>
    [NotAWidget("data: one node of a window's description, which a renderer draws")]
    public sealed class SpecNode : IPart
    {
        readonly List<SpecNode> children = new List<SpecNode>();
        Func<bool>[] visible = Array.Empty<Func<bool>>();

        internal SpecNode(WindowSpec spec, SpecNode parent, string kind)
        {
            Spec = spec;
            Parent = parent;
            Kind = kind ?? throw new ArgumentNullException(nameof(kind));
            Serial = spec.NextSerial();
        }

        SpecNode IPart.Node => this;

        public WindowSpec Spec { get; }

        /// <summary>Its number in its window: the root's is 0, each node recorded after takes the next, never given to another.</summary>
        public int Serial { get; }

        /// <summary>The node it sits in (null: the window's root).</summary>
        public SpecNode Parent { get; private set; }

        public string Kind { get; }

        public IReadOnlyList<SpecNode> Children => children;

        /// <summary>Moves this node just before <paramref name="sibling"/> among their parent's children, as a uGUI object moved with
        /// SetSiblingIndex (a title-bar button before the close button). Nothing happens when they don't share a parent.</summary>
        public void MoveBefore(SpecNode sibling)
        {
            if (sibling == null || sibling == this || Parent == null || sibling.Parent != Parent) return;
            List<SpecNode> list = Parent.children;
            list.Remove(this);
            list.Insert(list.IndexOf(sibling), this);
            Spec.Changed();
        }

        /// <summary>
        /// Moves this node, with what is inside it, to the end of <paramref name="parent"/>'s children in the same window (a widget a
        /// renderer built inside its own, whose node the drawn node adopts). Nothing happens across windows, onto a removed node, or into
        /// itself or a node inside it.
        /// </summary>
        public void MoveInto(SpecNode parent)
        {
            if (parent == null || parent == this || parent.Spec != Spec || parent.Removed || Removed) return;
            for (SpecNode p = parent; p != null; p = p.Parent)
                if (p == this)
                    return;
            Parent?.children.Remove(this);
            Parent = parent;
            parent.children.Add(this);
            Spec.Changed();
        }

        /// <summary>The headless model its factory made (null: none).</summary>
        public object Model { get; set; }

        /// <summary>The commit target its edits take (null: none).</summary>
        public CommitTarget Target { get; set; }

        /// <summary>The style part its look is painted as (<see cref="StyleParts"/>; null: none).</summary>
        public string Part { get; set; }

        /// <summary>Its text: a '#key' (localized where it is drawn) or a literal.</summary>
        public string Text { get; set; }

        /// <summary>For a fixed-width cell, the text its width is sized from (a '#key' or a literal; null: sized by its text).</summary>
        public string Template { get; set; }

        /// <summary>Reads its value now, as shown (a read-out's text; null: none). Set with <see cref="ReadsValue"/>.</summary>
        public Func<string> Value { get; private set; }

        /// <summary>Gives the function its value is read with (a read-out's text as shown).</summary>
        public SpecNode ReadsValue(Func<string> value)
        {
            Value = value;
            Chars = null;
            return this;
        }

        /// <summary>The characters its value is pushed from, when a <see cref="CharBuffer"/> fills it (null: read through <see cref="Value"/>).</summary>
        public CharBuffer Chars { get; private set; }

        /// <summary>
        /// Its value is what <paramref name="chars"/> holds (a read-out a view fills with characters, never a string): <see cref="Value"/>
        /// makes the string, and a reader that only compares (the agent bridge's kept lists) reads the characters with none made.
        /// </summary>
        public SpecNode ReadsChars(CharBuffer chars)
        {
            if (chars == null) throw new ArgumentNullException(nameof(chars));
            Chars = chars;
            Value = chars.ToString;
            return this;
        }

        /// <summary>
        /// Its name for the agent bridge (a button's id before numbering: <c>KodeWindow.NameButton</c>, a '#key' or a text the same in
        /// every language, with its build scope); null: none given.
        /// </summary>
        public string Name { get; set; }

        /// <summary>The '#key' its text was last set from after it was built (a button relabelled); null: none.</summary>
        public string TextKey { get; set; }

        /// <summary>Reads its tooltip's text as shown (a '#key' or a text; null: none). Set with <see cref="ReadsTip"/>.</summary>
        public Func<string> Tip { get; private set; }

        /// <summary>Gives the function its tooltip's text is read with (the one its object's tooltip shows).</summary>
        public SpecNode ReadsTip(Func<string> tip)
        {
            Tip = tip;
            return this;
        }

        /// <summary>For <see cref="SpecKinds.Columns"/>: the column that takes the width left (-1: none).</summary>
        public int FlexColumn { get; set; } = 1;

        Func<bool> enabledWhen;

        /// <summary>
        /// In a headless window (<see cref="WindowSpec.Headless"/>), the condition its control takes input on, beside its model's own
        /// (a button off while it can't run, a field locked while a warp runs); null: always. Several conditions given all must hold.
        /// </summary>
        public void EnableWhen(Func<bool> condition)
        {
            if (condition == null) throw new ArgumentNullException(nameof(condition));
            Func<bool> before = enabledWhen;
            enabledWhen = before == null ? condition : () => before() && condition();
        }

        /// <summary>
        /// Whether <see cref="EnableWhen"/>'s conditions hold now, its own and every parent's (none: true), as a uGUI CanvasGroup turns a
        /// whole panel's interaction off. A headless model's enabled reads it.
        /// </summary>
        public bool EnabledNow
        {
            get
            {
                for (SpecNode n = this; n != null; n = n.Parent)
                    if (n.enabledWhen != null && !n.enabledWhen())
                        return false;
                return true;
            }
        }

        Func<bool> enabledNowFunc;

        /// <summary><see cref="EnabledNow"/> as a function, made once: what a headless model is given as its enabled.</summary>
        public Func<bool> EnabledNowFunc => enabledNowFunc ?? (enabledNowFunc = () => EnabledNow);

        /// <summary>The renderer's own object for it (the uGUI renderer's GameObject; null: not drawn).</summary>
        public object View { get; set; }

        SpecNode body;

        /// <summary>
        /// The node its children go in: itself, or for a section the body under its header (shown while the section is open).
        /// </summary>
        public SpecNode Body
        {
            get => body ?? this;
            set => body = value == this ? null : value;
        }

        /// <summary>Whether it was removed from its window (a rebuilt section's old content).</summary>
        public bool Removed { get; private set; }

        /// <summary>Whether its own visibility conditions hold now (none: shown). Its parents' are <see cref="Shown"/>'s.</summary>
        public bool VisibleNow
        {
            get
            {
                for (int i = 0; i < visible.Length; i++)
                    if (!visible[i]())
                        return false;
                return true;
            }
        }

        /// <summary>Whether it is shown now: not removed, and its visibility and every parent's hold.</summary>
        public bool Shown
        {
            get
            {
                for (SpecNode n = this; n != null; n = n.Parent)
                    if (n.Removed || !n.VisibleNow)
                        return false;
                return true;
            }
        }

        /// <summary>Whether a visibility condition was given (<see cref="AddVisible"/>).</summary>
        public bool HasVisibility => visible.Length > 0;

        /// <summary>Adds a condition it is shown on (all must hold).</summary>
        public void AddVisible(Func<bool> condition)
        {
            if (condition == null) throw new ArgumentNullException(nameof(condition));
            var v = new Func<bool>[visible.Length + 1];
            Array.Copy(visible, v, visible.Length);
            v[visible.Length] = condition;
            visible = v;
        }

        /// <summary>Records a node of <paramref name="kind"/> as its last child.</summary>
        public SpecNode Add(string kind)
        {
            var n = new SpecNode(Spec, this, kind);
            children.Add(n);
            Spec.Changed();
            return n;
        }

        /// <summary>Takes it and everything inside it out of its window (a section rebuilt, a row destroyed).</summary>
        public void Remove()
        {
            if (Removed) return;
            MarkRemoved();
            Parent?.children.Remove(this);
            Spec.Changed();
        }

        void MarkRemoved()
        {
            Removed = true;
            foreach (SpecNode c in children) c.MarkRemoved();
        }

        /// <summary>What a node of its kind must carry and it doesn't (<see cref="SpecKinds.Needs"/>; None: its description is complete).</summary>
        public SpecNeeds Missing
        {
            get
            {
                SpecNeeds need = SpecKinds.Needs(Kind), missing = SpecNeeds.None;
                if ((need & SpecNeeds.Model) != 0 && Model == null) missing |= SpecNeeds.Model;
                if ((need & SpecNeeds.Target) != 0 && Target == null) missing |= SpecNeeds.Target;
                // a text the view sets as it runs is read through Value
                if ((need & SpecNeeds.Text) != 0 && string.IsNullOrEmpty(Text) && Value == null) missing |= SpecNeeds.Text;
                if ((need & SpecNeeds.Part) != 0 && string.IsNullOrEmpty(Part)) missing |= SpecNeeds.Part;
                if ((need & SpecNeeds.Value) != 0 && Value == null) missing |= SpecNeeds.Value;
                return missing;
            }
        }

        /// <summary>Its position from the root, as child indexes ("" for the root, "0/2/1" below it).</summary>
        public string Path
        {
            get
            {
                if (Parent == null) return "";
                string up = Parent.Path;
                int i = Parent.children.IndexOf(this);
                return up.Length == 0 ? i.ToString(System.Globalization.CultureInfo.InvariantCulture) : up + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        /// <summary>It and every node inside it, depth first, in order.</summary>
        public IEnumerable<SpecNode> Descendants()
        {
            yield return this;
            foreach (SpecNode c in children)
            foreach (SpecNode d in c.Descendants())
                yield return d;
        }

        public override string ToString() => Kind + (Text != null ? " \"" + Text + "\"" : "") + (Part != null ? " [" + Part + "]" : "");
    }

    /// <summary>
    /// What a window contains, as data: the tree its factories record, each node with its kind, model, commit target, style part,
    /// text and visibility. Built once with the window (never per frame); a renderer draws it, the agent bridge and the web page
    /// read it. It holds no Unity type.
    /// </summary>
    [NotAWidget("data: a window's description, which a renderer draws")]
    public sealed class WindowSpec
    {
        public WindowSpec(string title)
        {
            Root = new SpecNode(this, null, SpecKinds.Window) { Text = title };
        }

        /// <summary>
        /// A headless window's description: no renderer draws it. Its factories record each node with the model, the commit target on
        /// <paramref name="commits"/> and the syncs a uGUI widget would have (<see cref="SpecRecorders"/>), and build nothing; the
        /// agent bridge and the web page read it, and its host runs <see cref="Sync"/> each frame the window is open.
        /// </summary>
        public WindowSpec(string title, CommitPath commits) : this(title)
        {
            Commits = commits ?? throw new ArgumentNullException(nameof(commits));
            Headless = true;
        }

        public SpecNode Root { get; }

        /// <summary>Whether no renderer draws it (<see cref="WindowSpec(string, CommitPath)"/>): its nodes have no <see cref="SpecNode.View"/>.</summary>
        public bool Headless { get; }

        /// <summary>A headless window's commit path, where its widgets' targets are made (null: a drawn window's, which its window holds).</summary>
        public CommitPath Commits { get; }

        readonly List<Action> syncs = new List<Action>();
        HashSet<Action> failed;

        /// <summary>Adds a per-frame update of a headless window: a model's sync, a read-out's fill (<see cref="Sync"/> runs them).</summary>
        public void AddSync(Action sync)
        {
            if (sync == null) throw new ArgumentNullException(nameof(sync));
            syncs.Add(sync);
        }

        /// <summary>How many per-frame updates it holds.</summary>
        public int SyncCount => syncs.Count;

        /// <summary>
        /// An update that threw, reported the first time only; the others still run, and it still runs each frame (it recovers when
        /// its cause goes), as a drawn window's.
        /// </summary>
        public event Action<Exception> SyncFailed;

        /// <summary>Runs the per-frame updates, in the order added (one added while running runs this frame). Allocates nothing.</summary>
        public void Sync()
        {
            for (int i = 0; i < syncs.Count; i++)
            {
                try
                {
                    syncs[i]();
                }
                catch (Exception e)
                {
                    if (failed == null) failed = new HashSet<Action>();
                    if (failed.Add(syncs[i])) SyncFailed?.Invoke(e);
                }
            }
        }

        /// <summary>Moves whenever a node is added or removed.</summary>
        public int Version { get; private set; }

        internal void Changed() => Version++;

        int serials;

        internal int NextSerial() => serials++;

        /// <summary>Every node, depth first.</summary>
        public IEnumerable<SpecNode> All => Root.Descendants();

        /// <summary>The node whose model is <paramref name="model"/> (null: none).</summary>
        public SpecNode Find(object model)
        {
            if (model == null) return null;
            foreach (SpecNode n in All)
                if (ReferenceEquals(n.Model, model))
                    return n;
            return null;
        }

        /// <summary>The node whose commit target is <paramref name="target"/> (null: none).</summary>
        public SpecNode FindTarget(CommitTarget target)
        {
            if (target == null) return null;
            foreach (SpecNode n in All)
                if (ReferenceEquals(n.Target, target))
                    return n;
            return null;
        }
    }
}
