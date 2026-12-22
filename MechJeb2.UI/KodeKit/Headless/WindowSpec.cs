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

    /// <summary>Which look of a node was written (<see cref="WindowSpec.LookTouched"/>): what its renderer has to put on its object.</summary>
    public enum Look
    {
        /// <summary>A look that is no field of the node, or one its object doesn't follow (<see cref="SpecNode.Grow"/>).</summary>
        Other,

        /// <summary>Its place in its parent's layout: its widths, its size, what it takes of the room left.</summary>
        Place,

        /// <summary>A row's or a column's gap and where its parts stand in its height.</summary>
        Group,

        /// <summary><see cref="SpecNode.Align"/>: a row's parts, or a text's side.</summary>
        Align,

        /// <summary><see cref="SpecNode.Wraps"/>.</summary>
        Wrap,

        /// <summary><see cref="SpecNode.SetWrap"/>.</summary>
        WrapKind,

        /// <summary>Its text's overflow and whether it catches the pointer.</summary>
        Text,

        Tone,
        Strike,
        Color,
        Tip,
        Visible,
        Gate,
        Padding,

        /// <summary><see cref="SpecNode.SetShownText"/>.</summary>
        ShownText,

        /// <summary><see cref="SpecNode.ClearText"/>.</summary>
        Clear,

        /// <summary><see cref="SpecNode.SetWidthOfTexts"/>.</summary>
        WidthOfTexts,

        /// <summary><see cref="SpecNode.EllipsisTip"/>.</summary>
        Ellipsis,

        /// <summary><see cref="SpecNode.SetLeadIcon"/>.</summary>
        LeadIcon,

        /// <summary><see cref="SpecNode.ObjectName"/>.</summary>
        ObjectName,

        /// <summary><see cref="SpecNode.ScrollToTop"/>.</summary>
        ScrollTop,

        /// <summary><see cref="SpecNode.SetRole"/>.</summary>
        Role,

        /// <summary><see cref="SpecNode.SetName"/>.</summary>
        Name,

        /// <summary><see cref="SpecNode.OnEditEnd"/>.</summary>
        EditEnd,

        /// <summary><see cref="SpecNode.ShowByHand"/>.</summary>
        Shown,

        /// <summary><see cref="SpecNode.SetToneOfTexts"/>.</summary>
        ToneOfTexts,

        /// <summary><see cref="SpecNode.SetTheme"/>.</summary>
        Theme,

        /// <summary><see cref="SpecNode.TitleFrom"/>.</summary>
        Title,

        /// <summary><see cref="SpecNode.DrawnBefore"/>.</summary>
        Order,

        /// <summary><see cref="SpecNode.Insets"/>.</summary>
        Insets,

        /// <summary><see cref="SpecNode.ThemedWidth"/>.</summary>
        ThemedWidth,

        /// <summary><see cref="SpecNode.Labels"/>.</summary>
        Labels,

        /// <summary><see cref="SpecNode.Floats"/>.</summary>
        Float,

        /// <summary><see cref="SpecNode.SideArrows"/>.</summary>
        SideArrows,

        /// <summary><see cref="SpecNode.Behave"/>: a gesture its renderer attaches to its object.</summary>
        Behaviour
    }

    /// <summary>Where a part floats over what holds it, out of its layout (<see cref="SpecNode.FloatAt"/>).</summary>
    [NotAWidget("data: a place, a look of the part put there")]
    public sealed class FloatPlace
    {
        /// <param name="anchorX">0: at the left edge, 1: at the right, of what holds it and of itself.</param>
        /// <param name="anchorY">0: at the bottom edge, 1: at the top.</param>
        /// <param name="x">Its offset from there, to the right.</param>
        /// <param name="y">Its offset from there, up.</param>
        public FloatPlace(float anchorX, float anchorY, float x, float y)
        {
            AnchorX = anchorX;
            AnchorY = anchorY;
            X = x;
            Y = y;
        }

        public float AnchorX { get; }
        public float AnchorY { get; }
        public float X { get; }
        public float Y { get; }

        /// <summary>Its size (0: as large as what it holds).</summary>
        public float Width { get; set; }

        public float Height { get; set; }

        /// <summary>The part it is drawn on, in place of its parent (a picture its buttons are over; null: its parent).</summary>
        public SpecNode Over { get; set; }
    }

    /// <summary>At which width a text wraps (<see cref="SpecNode.SetWrap"/>).</summary>
    public enum WrapKind
    {
        /// <summary>Not said: at the width it is given.</summary>
        None,

        /// <summary>At the window's width: it asks for no width of its own and takes what its row has.</summary>
        ToWidth,

        /// <summary>At its cell's width, the cell growing in height with its lines.</summary>
        Cell
    }

    /// <summary>Where a part's tooltip is shown from (<see cref="SpecNode.SetTip"/>).</summary>
    public enum TipPlace
    {
        /// <summary>The whole part.</summary>
        Part,

        /// <summary>Its text, which catches the pointer.</summary>
        Text,

        /// <summary>A switch row's switch.</summary>
        Switch,

        /// <summary>A switch row's text.</summary>
        SwitchLabel,

        /// <summary>What holds a switch and its text.</summary>
        SwitchAround,

        /// <summary>A property grid row's label, its second cell.</summary>
        GridLabel
    }

    /// <summary>How a part that takes no input shows it (<see cref="SpecNode.GateWhen"/>).</summary>
    public enum Gate
    {
        /// <summary>The part and all it holds, the pointer let through.</summary>
        Group,

        /// <summary>The part and all it holds, which still catch the pointer (their tooltips show).</summary>
        Lock,

        /// <summary>One control of the part, in its skin's disabled look.</summary>
        Control,

        /// <summary>Every button of the part.</summary>
        Buttons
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
            Column, Grid, Flow, Space, Section, Group, Columns, Bar, Scroll, Split, "Form",
            Badge, Status, Pips, Meter,
            "Switch3", "Segmented", "SelectionGrid", "ArrowSelector", "Chip", "ToggleGroup", "Slider", "Stepper", "ComboBox",
            "InlineEdit", "TimeField", "RangeSlider", "ColorPicker",
            Table, List, Canvas, "MasterDetail"
        };

        /// <summary>
        /// The kinds KodeKit's factories record that its uGUI renderer does not draw from a node, and why: each is drawn by its
        /// factory alone.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> NotDrawn = new Dictionary<string, string>
        {
            { Window, "the window's root, built by the window itself, not by a factory in a parent" },
            { Custom, "a widget of its own drawn by its factory (a breadcrumb, a menu bar, a split button, a resize grip, a spinner): a hook by design" }
        };

        /// <summary>
        /// The <c>IPart</c> factories that record a kind in <see cref="Drawn"/> but always build through their own code, never through
        /// that kind's renderer once a mod replaced it, and why. The rest of the kind's factories go to the renderer.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> NotRouted = new Dictionary<string, string>
        {
            { "LiveLabel", "a Readout whose text the caller writes into the returned label later: a replaced renderer gives no label to write" },
            { "LineGraph", "a Canvas its view draws on (the series, the marks): a replaced renderer gives no graph to add them to" },
            { "OrbitInput", "a Canvas whose figure the view makes itself and drives: a replaced renderer gives no figure to drive" }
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
        /// <see cref="ReadsChars(CharBuffer)"/> for a drawn read-out: until a fill of the characters is committed, its value is
        /// <paramref name="whileUnfilled"/>'s (the text its view set on its object itself).
        /// </summary>
        public SpecNode ReadsChars(CharBuffer chars, Func<string> whileUnfilled)
        {
            if (whileUnfilled == null) throw new ArgumentNullException(nameof(whileUnfilled));
            ReadsChars(chars);
            Value = () => chars.EverReady ? chars.ToString() : whileUnfilled();
            return this;
        }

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

        // ---- how it is laid out and shown, for a client that draws a headless window (a drawn window's are its objects') ----

        /// <summary>Its icon, opaque here (the uGUI renderer's Sprite; null: none). A button with one shows it in place of its text.</summary>
        public object Icon { get; set; }

        /// <summary>Whether it sits in the window's title bar (a node of the root: a title icon or button).</summary>
        public bool InTitle { get; set; }

        /// <summary>For <see cref="SpecKinds.Grid"/>: how many equal columns it has (0: not given).</summary>
        public int Columns { get; set; }

        /// <summary>
        /// The width its view gave it, in canvas units (0: none, as wide as what it holds): a cell of a hand-made column, which lines up
        /// with the cells above and under it. Given, never measured.
        /// </summary>
        public float Width
        {
            get => width;
            set
            {
                if (width == value) return;
                width = value;
                Touch(Look.Place);
            }
        }

        /// <summary>Whether it takes the width left in its row.</summary>
        public bool Grow
        {
            get => grow;
            set
            {
                if (grow == value) return;
                grow = value;
                Touch(Look.Other);
            }
        }

        /// <summary>Where its text sits in its width (null: as its kind's: a button's in the middle, any other text on the left).</summary>
        public TableAlignment? Align
        {
            get => align;
            set
            {
                if (align == value) return;
                align = value;
                Touch(Look.Align);
            }
        }

        /// <summary>Whether its text wraps at the width it is given (a paragraph always does).</summary>
        public bool Wraps
        {
            get => wraps;
            set
            {
                if (wraps == value) return;
                wraps = value;
                Touch(Look.Wrap);
            }
        }

        /// <summary>Whether it takes the width its column gives it (false: it keeps its own width, a switch's row in a wider column).</summary>
        public bool Stretch
        {
            get => stretch;
            set
            {
                if (stretch == value) return;
                stretch = value;
                Touch(Look.Place);
            }
        }

        /// <summary>The gap between its parts, a row's or a column's (-1: its kind's).</summary>
        public float Spacing
        {
            get => spacing;
            set
            {
                if (spacing == value) return;
                spacing = value;
                Touch(Look.Group);
            }
        }

        /// <summary>Where its parts stand in its height, a row's (null: its kind's).</summary>
        public VerticalAlign? VAlign
        {
            get => vAlign;
            set
            {
                if (vAlign == value) return;
                vAlign = value;
                Touch(Look.Group);
            }
        }

        /// <summary>The least width it keeps (0: none).</summary>
        public float MinWidth
        {
            get => minWidth;
            set
            {
                if (minWidth == value) return;
                minWidth = value;
                Touch(Look.Place);
            }
        }

        float width, spacing = -1, minWidth;
        bool grow, wraps, stretch = true;
        TableAlignment? align;
        VerticalAlign? vAlign;

        /// <summary>Moves whenever one of its looks changes: a renderer that drew it puts the looks on its object again.</summary>
        public int LooksVersion { get; private set; }

        /// <summary>Marks its looks as changed (a look a renderer reads that is no field here).</summary>
        public void TouchLooks() => Touch(Look.Other);

        /// <summary>
        /// Set while its renderer builds its object: a look written then is not handed to <see cref="WindowSpec.LookTouched"/>, and
        /// is kept for the renderer to put on the finished object (<see cref="TakeRenderLooks"/>).
        /// </summary>
        internal bool Rendering;

        List<Look> renderLooks;

        static readonly Look[] noLooks = new Look[0];

        /// <summary>The looks written while its renderer built its object, once each in the order first written; they are forgotten.</summary>
        internal Look[] TakeRenderLooks()
        {
            if (renderLooks == null) return noLooks;
            Look[] looks = renderLooks.ToArray();
            renderLooks = null;
            return looks;
        }

        // a look of a node that has a view goes to the window's renderer at once (WindowSpec.LookTouched); with none, to the list of
        // touched nodes
        void Touch(Look look)
        {
            LooksVersion++;
            if (Rendering)
            {
                if (renderLooks == null) renderLooks = new List<Look>();
                if (!renderLooks.Contains(look)) renderLooks.Add(look);
                return;
            }
            if (View == null) return;
            if (Spec.LookTouched != null) Spec.LookTouched(this, look);
            else Spec.QueueLooks(this);
        }

        // ---- looks a renderer puts on its object and the layout sent to a page leaves out ----

        /// <summary>Whether its view said it takes the width left (true) or not (false); null: as its kind's. With <see cref="SetFlex"/>.</summary>
        public bool? TakesWidth { get; private set; }

        /// <summary>Whether its view said it takes the height left; null: as its kind's.</summary>
        public bool? TakesHeight { get; private set; }

        /// <summary>Says whether it takes the width and the height left in its parent's layout.</summary>
        public void SetFlex(bool width, bool height)
        {
            TakesWidth = width;
            TakesHeight = height;
            Touch(Look.Place);
        }

        /// <summary>Whether it keeps its own width when its row has width left (a switch's row, which would take it).</summary>
        public bool KeepsWidth
        {
            get => keepsWidth;
            set
            {
                if (keepsWidth == value) return;
                keepsWidth = value;
                Touch(Look.Place);
            }
        }

        /// <summary>Whether it takes an equal share of its row with the others marked so, whatever it holds.</summary>
        public bool Share
        {
            get => share;
            set
            {
                if (share == value) return;
                share = value;
                Touch(Look.Place);
            }
        }

        /// <summary>Whether <see cref="Width"/> is the width it asks for, which its row may still squeeze (false: the width it has).</summary>
        public bool WidthLoose { get; private set; }

        /// <summary>
        /// The row its <see cref="Width"/> is a cell's width in, when its view gave one (the cell is what stands for it in that row:
        /// itself, or what holds it there); null: the width is its own.
        /// </summary>
        public SpecNode WidthIn { get; private set; }

        /// <summary>
        /// Gives its <see cref="Width"/> with how it holds: <paramref name="loose"/> (see <see cref="WidthLoose"/>) and, for a cell of
        /// a row made by hand, the row (<see cref="WidthIn"/>).
        /// </summary>
        public void SetWidth(float value, bool loose, SpecNode cellOf = null)
        {
            width = value;
            WidthLoose = loose;
            WidthIn = cellOf;
            Touch(Look.Place);
        }

        /// <summary>Whether its view gave it an exact size (<see cref="SetSize"/>).</summary>
        public bool HasSize { get; private set; }

        /// <summary>The exact width its view gave it (<see cref="HasSize"/>).</summary>
        public float SizeWidth { get; private set; }

        /// <summary>The exact height its view gave it (<see cref="HasSize"/>).</summary>
        public float SizeHeight { get; private set; }

        /// <summary>Gives it an exact size (a placeholder as large as the picture it stands for).</summary>
        public void SetSize(float sizeWidth, float sizeHeight)
        {
            HasSize = true;
            SizeWidth = sizeWidth;
            SizeHeight = sizeHeight;
            Touch(Look.Place);
        }

        /// <summary>Whether its text runs past its cell in place of being cut.</summary>
        public bool Overflows
        {
            get => overflows;
            set
            {
                if (overflows == value) return;
                overflows = value;
                Touch(Look.Text);
            }
        }

        /// <summary>Whether its text catches the pointer, for a tooltip on it (a label is drawn through otherwise).</summary>
        public bool CatchesPointer
        {
            get => catchesPointer;
            set
            {
                if (catchesPointer == value) return;
                catchesPointer = value;
                Touch(Look.Text);
            }
        }

        /// <summary>How its text wraps, when its view said how (<see cref="SetWrap"/>).</summary>
        public WrapKind WrapKind { get; private set; }

        /// <summary>Makes its text wrap (<see cref="Wraps"/>), <paramref name="kind"/> saying at which width.</summary>
        public void SetWrap(WrapKind kind)
        {
            wraps = true;
            WrapKind = kind;
            Touch(Look.WrapKind);
        }

        /// <summary>Whether its text is struck through now (null: never). With <see cref="StrikeWhen"/>.</summary>
        public Func<bool> Struck { get; private set; }

        /// <summary>Strikes its text through while <paramref name="struck"/> holds.</summary>
        public void StrikeWhen(Func<bool> struck)
        {
            Struck = struck ?? throw new ArgumentNullException(nameof(struck));
            Touch(Look.Strike);
        }

        /// <summary>A colour of its text's own, opaque here (the uGUI renderer's function of a colour); null: its skin's.</summary>
        public object TextColor { get; private set; }

        /// <summary>Whether its toned or coloured text is a button's (<see cref="SetTone(Func{StatusTone}, bool)"/>, <see cref="SetTextColor"/>).</summary>
        public bool TextOfButton { get; private set; }

        /// <summary>Gives its text a colour of its own (<see cref="TextColor"/>).</summary>
        public void SetTextColor(object color, bool button)
        {
            TextColor = color ?? throw new ArgumentNullException(nameof(color));
            TextOfButton = button;
            Touch(Look.Color);
        }

        /// <summary>The tone its text keeps, when its view gave a fixed one (<see cref="SetTone(StatusTone)"/>); null: none, or one read each frame.</summary>
        public StatusTone? FixedTone { get; private set; }

        /// <summary>Gives its text a tone read each frame (<see cref="Tone"/>).</summary>
        public void SetTone(Func<StatusTone> tone, bool button)
        {
            Tone = tone;
            FixedTone = null;
            TextOfButton = button;
            Touch(Look.Tone);
        }

        /// <summary>Gives its text a fixed tone.</summary>
        public void SetTone(StatusTone tone)
        {
            Tone = () => tone;
            FixedTone = tone;
            Touch(Look.Tone);
        }

        /// <summary>Gives every text in it a fixed tone: its own and that of each node it holds, one look of the part.</summary>
        public void SetToneOfTexts(StatusTone tone)
        {
            Func<StatusTone> read = () => tone;
            foreach (SpecNode n in Descendants())
            {
                n.Tone = read;
                n.FixedTone = tone;
            }
            Touch(Look.ToneOfTexts);
        }

        /// <summary>
        /// A window's own theme, on its root: opaque here (the uGUI renderer's function of a theme); null: the shared one. A look alone,
        /// which a page doesn't read.
        /// </summary>
        public object Theme { get; private set; }

        /// <summary>Gives the window its own theme (<see cref="Theme"/>).</summary>
        public void SetTheme(object theme)
        {
            Theme = theme;
            Touch(Look.Theme);
        }

        /// <summary>Reads what a window's title bar shows, on its root (null: the title it was made with).</summary>
        public Func<string> Title { get; private set; }

        /// <summary>Has the window's title bar follow <paramref name="title"/> (<see cref="Title"/>).</summary>
        public void TitleFrom(Func<string> title)
        {
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Touch(Look.Title);
        }

        /// <summary>What its tooltip was given as (a '#key' or a text, or a function of one), for the renderer that shows it.</summary>
        public object TipSource { get; private set; }

        /// <summary>Where its tooltip is shown from (<see cref="SetTip"/>).</summary>
        public TipPlace TipPlace { get; private set; }

        /// <summary>Gives its tooltip: <paramref name="tip"/> reads its text, <paramref name="source"/> is what the view gave.</summary>
        public void SetTip(Func<string> tip, object source, TipPlace place = TipPlace.Part)
        {
            Tip = tip;
            TipSource = source;
            TipPlace = place;
            Touch(Look.Tip);
        }

        /// <summary>The condition last given with <see cref="ShowWhen"/>.</summary>
        public Func<bool> ShownWhen { get; private set; }

        /// <summary>Whether <see cref="ShownWhen"/> hides its text alone, its cell keeping its place.</summary>
        public bool ShownWhenText { get; private set; }

        /// <summary>Shows it only while <paramref name="condition"/> holds (<see cref="AddVisible"/>), its renderer told at once.</summary>
        public void ShowWhen(Func<bool> condition, bool textOnly = false)
        {
            AddVisible(condition);
            ShownWhen = condition;
            ShownWhenText = textOnly;
            Touch(Look.Visible);
        }

        /// <summary>Whether the function <see cref="ShowByHand"/> gave last showed it (true: it was not called, or there is none).</summary>
        public bool ShownByHand { get; private set; } = true;

        /// <summary>
        /// Lets its view show and hide it by hand (a part kept in a pool): the function to call with true or false. One of its conditions
        /// from then on (<see cref="AddVisible"/>), its renderer told when it changes.
        /// </summary>
        public Action<bool> ShowByHand()
        {
            AddVisible(() => ShownByHand);
            return on =>
            {
                if (ShownByHand == on) return;
                ShownByHand = on;
                Touch(Look.Shown);
            };
        }

        /// <summary>The condition last given with <see cref="GateWhen"/>.</summary>
        public Func<bool> GatedWhen { get; private set; }

        /// <summary>How <see cref="GatedWhen"/> shows on its object.</summary>
        public Gate Gate { get; private set; }

        /// <summary>The control <see cref="GatedWhen"/> is for, opaque here (the uGUI renderer's); null: the first in the part.</summary>
        public object GateControl { get; private set; }

        /// <summary>
        /// Takes input only while <paramref name="enabled"/> holds (<see cref="EnableWhen"/>), its renderer told at once how
        /// (<paramref name="gate"/>).
        /// </summary>
        public void GateWhen(Func<bool> enabled, Gate gate, object control = null)
        {
            EnableWhen(enabled);
            GatedWhen = enabled;
            Gate = gate;
            GateControl = control;
            Touch(Look.Gate);
        }

        /// <summary>Its button's padding, when its view gave one (-1: its kind's).</summary>
        public int Padding
        {
            get => padding;
            set
            {
                if (padding == value) return;
                padding = value;
                Touch(Look.Padding);
            }
        }

        /// <summary>Whether its text was last set as it is (<see cref="SetShownText"/>), a '#' at its start not read as a key.</summary>
        public bool TextIsRaw { get; private set; }

        /// <summary>
        /// Sets the text it shows while its window is open (<see cref="Text"/>): a '#key' or a literal, or with <paramref name="raw"/>
        /// a text taken as it is.
        /// </summary>
        public void SetShownText(string text, bool raw)
        {
            Text = text;
            TextIsRaw = raw;
            Touch(Look.ShownText);
        }

        /// <summary>A live label's cell shows nothing until its first fill, in place of its template.</summary>
        public void ClearText() => Touch(Look.Clear);

        /// <summary>Scrolls a column that scrolls back to its top (nothing in a headless window, which has no height to scroll in).</summary>
        public void ScrollToTop() => Touch(Look.ScrollTop);

        /// <summary>A button's style part, a role's (<see cref="StyleParts.ButtonPrimary"/>…), which its object is painted as from then on.</summary>
        public void SetRole(string part)
        {
            Part = part;
            Touch(Look.Role);
        }

        /// <summary>Names it for the agent bridge (<see cref="Name"/>), its object with it.</summary>
        public void SetName(string name)
        {
            Name = name;
            Touch(Look.Name);
        }

        /// <summary>Runs when an edit of its field ends (Enter, or the field loses focus); null: nothing does. A node with no object has no field.</summary>
        public Action EditEnded { get; private set; }

        /// <summary>Sets <see cref="EditEnded"/>.</summary>
        public void OnEditEnd(Action ended)
        {
            EditEnded = ended ?? throw new ArgumentNullException(nameof(ended));
            Touch(Look.EditEnd);
        }

        /// <summary>The texts it is as wide as the widest of (<see cref="SetWidthOfTexts"/>); null: none.</summary>
        public string[] WidthTexts { get; private set; }

        /// <summary>The room added to the widest of <see cref="WidthTexts"/>.</summary>
        public float WidthTextsPadding { get; private set; }

        /// <summary>Makes it as wide as the widest of <paramref name="texts"/> in the theme's font plus <paramref name="padding"/>.</summary>
        public void SetWidthOfTexts(float padding, string[] texts)
        {
            WidthTexts = texts;
            WidthTextsPadding = padding;
            Touch(Look.WidthOfTexts);
        }

        /// <summary>The whole text its tooltip shows while its own ends in "..." for want of room; null: it is not cut that way.</summary>
        public string EllipsisTip
        {
            get => ellipsisTip;
            set
            {
                ellipsisTip = value;
                Touch(Look.Ellipsis);
            }
        }

        /// <summary>An icon before its button's text, opaque here (the uGUI renderer's Sprite); null: none.</summary>
        public object LeadIcon { get; private set; }

        /// <summary>Reads the colour of <see cref="LeadIcon"/>, opaque here (the uGUI renderer's function of a colour); null: its own.</summary>
        public object LeadIconColor { get; private set; }

        /// <summary>The name of <see cref="LeadIcon"/>, which a look's rule can tell it by; null: none.</summary>
        public string LeadIconName { get; private set; }

        /// <summary>Puts an icon before its button's text (<see cref="LeadIcon"/>).</summary>
        public void SetLeadIcon(object icon, object color, string name)
        {
            LeadIcon = icon;
            LeadIconColor = color;
            LeadIconName = name;
            Touch(Look.LeadIcon);
        }

        /// <summary>Its object's name, for a test or a log (the agent bridge names controls by <see cref="Name"/>); null: its kind's.</summary>
        public string ObjectName
        {
            get => objectName;
            set
            {
                objectName = value;
                Touch(Look.ObjectName);
            }
        }

        /// <summary>
        /// The node of its parent it is drawn just before (<see cref="SetDrawnBefore"/>), wherever it is among its parent's
        /// <see cref="Children"/>; null: it is drawn where it was made.
        /// </summary>
        public SpecNode DrawnBefore { get; private set; }

        /// <summary>Draws it just before <paramref name="sibling"/>, a node of the same parent (a row made later, above the window's action bar).</summary>
        public void SetDrawnBefore(SpecNode sibling)
        {
            if (sibling == null) throw new ArgumentNullException(nameof(sibling));
            if (sibling == this || sibling.Parent != Parent) throw new ArgumentException("not a node of the same parent", nameof(sibling));
            DrawnBefore = sibling;
            Touch(Look.Order);
        }

        /// <summary>
        /// The index that puts a child at index <paramref name="own"/> just before its sibling at index <paramref name="sibling"/>: the
        /// child leaves its place first, so a sibling after it comes one down.
        /// </summary>
        public static int IndexBefore(int own, int sibling) => own < sibling ? sibling - 1 : sibling;

        /// <summary>The room kept round what a row or a column holds, in canvas units: left, right, top, bottom (null: its kind's).</summary>
        public int[] Insets { get; private set; }

        /// <summary>Gives its <see cref="Insets"/>.</summary>
        public void SetInsets(int left, int right, int top, int bottom)
        {
            Insets = new[] { left, right, top, bottom };
            Touch(Look.Insets);
        }

        /// <summary>
        /// Reads the exact width it has in a theme, opaque here (the uGUI renderer's function of a theme and a width), measured again on
        /// a restyle; null: none.
        /// </summary>
        public object ThemedWidth { get; private set; }

        /// <summary>Gives its <see cref="ThemedWidth"/>.</summary>
        public void SetThemedWidth(object width)
        {
            ThemedWidth = width ?? throw new ArgumentNullException(nameof(width));
            Touch(Look.ThemedWidth);
        }

        /// <summary>The texts its button has the width of the widest of, in the style its text is shown in (<see cref="SetLabels"/>); null: none.</summary>
        public string[] Labels { get; private set; }

        /// <summary>
        /// The '#keys' or literals its button shows in turn: its text keeps the width of the widest, measured again when its font, its
        /// size or the language changes.
        /// </summary>
        public void SetLabels(string[] labels)
        {
            Labels = labels ?? throw new ArgumentNullException(nameof(labels));
            Touch(Look.Labels);
        }

        /// <summary>Where it floats over its parent, out of the layout (null: it is laid out).</summary>
        public FloatPlace Floats { get; private set; }

        /// <summary>Takes it out of its parent's layout, at <paramref name="place"/>.</summary>
        public void FloatAt(FloatPlace place)
        {
            Floats = place ?? throw new ArgumentNullException(nameof(place));
            Touch(Look.Float);
        }

        /// <summary>
        /// Reads which way the arrows on both sides of its button's text point, opaque here (the uGUI renderer's function of a
        /// direction); null: it has none.
        /// </summary>
        public object SideArrows { get; private set; }

        /// <summary>Puts an arrow on each side of its button's text (<see cref="SideArrows"/>).</summary>
        public void SetSideArrows(object direction)
        {
            SideArrows = direction ?? throw new ArgumentNullException(nameof(direction));
            Touch(Look.SideArrows);
        }

        static readonly NodeBehaviour[] noBehaviours = new NodeBehaviour[0];

        List<NodeBehaviour> behaviours;

        /// <summary>The pointer's gestures declared on it, in the order declared (<see cref="Behave"/>).</summary>
        public IReadOnlyList<NodeBehaviour> Behaviours => behaviours ?? (IReadOnlyList<NodeBehaviour>)noBehaviours;

        /// <summary>
        /// Declares a pointer's gesture on it (a drag of its rows, a menu on a right-click): a drawn window's renderer attaches it to the
        /// object, at once when it is drawn, else once it is. A gesture is one node's.
        /// </summary>
        public void Behave(NodeBehaviour behaviour)
        {
            if (behaviour == null) throw new ArgumentNullException(nameof(behaviour));
            if (behaviour.Node != null) throw new InvalidOperationException("the gesture is declared on a node already");
            behaviour.Node = this;
            if (behaviours == null) behaviours = new List<NodeBehaviour>();
            behaviours.Add(behaviour);
            Touch(Look.Behaviour);
        }

        /// <summary>Moves its gestures to <paramref name="kept"/>, the node that stands for its object in its place, whose renderer is told.</summary>
        internal void MoveBehaviours(SpecNode kept)
        {
            if (behaviours == null || kept == this) return;
            List<NodeBehaviour> moved = behaviours;
            behaviours = null;
            foreach (NodeBehaviour b in moved)
            {
                b.Node = null;
                kept.Behave(b);
            }
        }

        bool keepsWidth, share, overflows, catchesPointer;
        int padding = -1;
        string ellipsisTip, objectName;

        internal bool LooksQueued;

        /// <summary>Reads its value as <paramref name="other"/> does: the same characters, the same function.</summary>
        public SpecNode ReadsAs(SpecNode other)
        {
            Chars = other.Chars;
            Value = other.Value;
            return this;
        }

        /// <summary>For a drawn button: reads the text its object shows now (a view may set it as it runs); null: its <see cref="Text"/>.</summary>
        public Func<string> ShownText { get; private set; }

        /// <summary>Gives the function a drawn button's shown text is read with (<see cref="ShownText"/>).</summary>
        public SpecNode ReadsShownText(Func<string> shown)
        {
            ShownText = shown;
            return this;
        }

        bool measured, measuredGrows;
        float measuredWidth;

        /// <summary>
        /// What a drawn part's object says of its place in its row, as the layout writer measured it: whether it takes the width left,
        /// and the width it was given (0: none). No look: nothing is written back to the object.
        /// </summary>
        public void Measure(bool grows, float width)
        {
            measured = true;
            measuredGrows = grows;
            measuredWidth = width;
        }

        /// <summary>
        /// Whether it takes the width left in its row: as measured on its object (<see cref="Measure"/>), else <see cref="Grow"/>
        /// while it is stretched (<see cref="Stretch"/>).
        /// </summary>
        public bool Grows => measured ? measuredGrows : Grow && Stretch;

        /// <summary>The width it has in its row: as measured on its object (<see cref="Measure"/>), else <see cref="Width"/>.</summary>
        public float PlacedWidth => measured && measuredWidth >= 1 ? measuredWidth : Width;

        /// <summary>What the renderer that drew it keeps for it (the looks it last put on its object).</summary>
        public object RenderState { get; set; }

        /// <summary>
        /// What its factory was given besides what the node holds, for the renderer that draws it (KodeKit's <c>SpecArgs</c>: a
        /// spacing, a tone, the value's get and set); null: nothing more.
        /// </summary>
        public object Args { get; set; }

        /// <summary>Whether its text is shown beside it, as a switch's (else it only names it).</summary>
        public bool ShowsText { get; set; }

        /// <summary>
        /// For a <see cref="SpecKinds.List"/>: the list whose add sources are shown here (<see cref="ListEdits.SourceRows"/>, a registry
        /// clicked to add to it); null: it is a list of its own.
        /// </summary>
        public SpecNode AddsTo { get; set; }

        /// <summary>Reads its text's tone now (null: normal).</summary>
        public Func<StatusTone> Tone { get; set; }

        /// <summary>Its text's tone now.</summary>
        public StatusTone ToneNow => Tone != null ? Tone() : StatusTone.Normal;

        /// <summary>Whether it shows faded, with all it holds, while it still takes input (a setting without effect now); null: never.</summary>
        public Func<bool> Faded { get; set; }

        /// <summary>Whether it, or a part it is in, shows faded now.</summary>
        public bool FadedNow
        {
            get
            {
                for (SpecNode n = this; n != null; n = n.Parent)
                    if (n.Faded != null && n.Faded())
                        return true;
                return false;
            }
        }

        Func<bool> enabledWhen;

        /// <summary>
        /// The condition its control takes input on, beside its model's own (a button off while it can't run, a field locked while a
        /// warp runs); null: always. Several conditions given all must hold.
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

        /// <summary>
        /// A drawn window's description (<paramref name="headless"/> false): the same recorders make its nodes, on its window's
        /// <paramref name="commits"/>, and a renderer draws each one.
        /// </summary>
        public WindowSpec(string title, CommitPath commits, bool headless) : this(title, commits)
        {
            Headless = headless;
        }

        public SpecNode Root { get; }

        /// <summary>Whether no renderer draws it (<see cref="WindowSpec(string, CommitPath)"/>): its nodes have no <see cref="SpecNode.View"/>.</summary>
        public bool Headless { get; }

        /// <summary>The window's commit path, where its widgets' targets are made (null: a description made with a title alone).</summary>
        public CommitPath Commits { get; }

        readonly List<Action> syncs = new List<Action>();
        HashSet<Action> failed;

        /// <summary>Adds a per-frame update of a headless window: a model's sync, a read-out's fill (<see cref="Sync"/> runs them).</summary>
        public void AddSync(Action sync)
        {
            if (sync == null) throw new ArgumentNullException(nameof(sync));
            // a drawn window's updates are its window's own: what draws a node adds them there
            if (!Headless) return;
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

        /// <summary>
        /// The renderer of a drawn window: told at once of each look written on a node that has a view (the node, the look). Null:
        /// the nodes go in <see cref="TouchedLooks"/>.
        /// </summary>
        internal Action<SpecNode, Look> LookTouched;

        /// <summary>
        /// The window that draws a description of its own whose objects are outside it (a popover's content), opaque here; null: found
        /// from the objects.
        /// </summary>
        internal object Owner;

        readonly List<SpecNode> touchedLooks = new List<SpecNode>();

        /// <summary>The drawn nodes whose looks changed since <see cref="ClearTouchedLooks"/>, each once: what a renderer has to apply again.</summary>
        public IReadOnlyList<SpecNode> TouchedLooks => touchedLooks;

        internal void QueueLooks(SpecNode n)
        {
            if (n.LooksQueued) return;
            n.LooksQueued = true;
            touchedLooks.Add(n);
        }

        /// <summary>Empties <see cref="TouchedLooks"/>, once the renderer applied them.</summary>
        public void ClearTouchedLooks()
        {
            for (int i = 0; i < touchedLooks.Count; i++) touchedLooks[i].LooksQueued = false;
            touchedLooks.Clear();
        }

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
