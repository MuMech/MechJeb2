// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// Builds the uGUI of <paramref name="node"/> in <paramref name="parent"/> (<see cref="KodeWindow.UI(IPart)"/> is the object its
    /// children go in) and returns the GameObject that stands for it. <paramref name="node"/> is already recorded there, with the kind,
    /// model, text, style part and value its recorder or <see cref="KodeWindow.Draw"/> gave it; the renderer reads them. A renderer that builds through
    /// a factory returns the factory's object, and the node the factory recorded takes the drawn node's place.
    /// </summary>
    public delegate GameObject SpecRenderer(KodeWindow window, IPart parent, SpecNode node);

    /// <summary>
    /// The uGUI renderer, one function per node kind: <see cref="KodeWindow.Draw"/> draws a node of a kind through the function
    /// registered for it, and so do KodeKit's factories that return a part, each from the node its recorder made
    /// (<see cref="SpecRecorders"/>); a mod draws a kind its way with <see cref="Replace"/>. KodeKit registers its own
    /// kinds here (<see cref="SpecKinds.Drawn"/>; each calls the factory that builds that widget, so what it makes is the factory's,
    /// object for object); a mod registers its own kind with <see cref="Register"/>, beside its agent hooks
    /// (<see cref="AgentKinds.Register"/>). Main thread. What each of KodeKit's kinds is drawn from (<see cref="ArgsOf"/>: what its
    /// factory was given, or the model <see cref="KodeWindow.Draw"/> was given, read as a <see cref="SpecArgs"/>) and its text:
    /// <list type="bullet">
    /// <item><c>label</c> (Flexible), <c>header</c> (Always), <c>paragraph</c>: the node's text (a '#key' or a literal).</item>
    /// <item><c>readout</c>: its value (<c>value:</c>, read each sync), sized from its text when given (the widest text it shows); Flexible;
    /// Build for a cell that is a class of its own (<see cref="ValueCell"/>).</item>
    /// <item><c>rule</c>, <c>row</c>, <c>panel</c>, <c>box</c>, <c>column</c> (a list's backdrop): nothing.</item>
    /// <item><c>columns</c> (a property grid's table: draw a <c>row</c> with Shape GridRow in it per row): nothing. <c>bar</c> (an
    /// action bar's row): nothing.</item>
    /// <item><c>meter</c>: a <see cref="GaugeModel"/>, its label as text, the node's template (the widest value text).</item>
    /// <item><c>scroll</c>: Height, Spacing, FitWidth. <c>split</c>: a <see cref="SplitModel"/>. <c>Form</c>: a <see cref="FormModel"/>.</item>
    /// <item><c>grid</c>: Columns, Spacing. <c>flow</c>: Spacing. <c>space</c>: Width (null: flexible).</item>
    /// <item><c>section</c>, <c>group</c>: the title as text; Open, Key and Lazy (a section's; no key: the title).</item>
    /// <item><c>button</c>: its text; Click; Flexible, Role, Icon (no text), Title, Repeat; the node's part <c>ListRow</c> or <c>HeaderButton</c>
    /// for those rows.</item>
    /// <item><c>badge</c>: its text, FixedTone, KeyChips.<c>status</c>: Tone. <c>pips</c>: Pips.</item>
    /// <item><c>Switch</c>: Bool, its text as label; Row (with its label in a row), Green or Tone. <c>CheckBox</c>: Bool, its text;
    /// Green or Tone, Name, Select.</item>
    /// <item><c>Field</c>: Text, Width, Valid, FieldKind, Range, its text as label. <c>InlineEdit</c>, and a <c>Field</c> on an
    /// <see cref="InlineEditModel"/>: Text, Width, Parses, Enabled, ReadOutColor, Normalise, FieldKind. <c>TimeField</c>: Seconds, Calendar,
    /// TimeMode, AllowNone, Width.</item>
    /// <item><c>ColorPicker</c>: Picked, Enabled, the text as label. A <c>Field</c> with Picked (a colour's text) is drawn as one, named by
    /// Name. <c>RangeSlider</c>: Span, Min, Max, StepSize, MinGap, Scale, Enabled, the text as label.</item>
    /// <item><c>Switch3</c>, <c>Segmented</c>, <c>SelectionGrid</c>: Items, Int, the text as label; Style, Attention (Segmented);
    /// Padding, Columns (SelectionGrid). <c>ArrowSelector</c>: Int, Count or CountOf, Shown, Name. <c>Chip</c>: its text, Bool, Dot.
    /// <c>ToggleGroup</c>: Items, Multiple, Deselectable, GroupStyle, Columns, Loop, the text as label.</item>
    /// <item><c>Slider</c>: Float, Min, Max, Scale, the text as label. <c>Stepper</c>: Text, Add, Step, Width, Valid, Repeat, the text
    /// as label.</item>
    /// <item><c>ComboBox</c>: Int, Entries, Flexible, Dots, Enabled, GroupOf, Filter, Keys, the text as label; the <see cref="ComboBox"/> it
    /// made is left in <see cref="SpecArgs.ComboBox"/>.</item>
    /// <item><c>table</c>: a <see cref="TableModel"/>, drawn after each of its syncs; RowCard; the <see cref="TableGrid"/> it made is left
    /// in <see cref="SpecArgs.TableGrid"/>. <c>list</c>: Build, which makes its view (a <see cref="VirtualList{TRow}"/>'s, a
    /// <see cref="TreeList{T}"/>'s) and returns it. <c>canvas</c>: its model, and Build, which makes its picture (a <see cref="Timeline"/>'s
    /// strip, a <see cref="LineGraph"/>'s row) and returns it. <c>MasterDetail</c>: a <see cref="ChoiceModel"/>, and Build, which makes the
    /// list's rows.</item>
    /// </list>
    /// </summary>
    public static class SpecRenderers
    {
        static readonly SpecRegistry<SpecRenderer> registry = new SpecRegistry<SpecRenderer>();

        // the height of a split drawn from its model alone (Draw): its factory gives one
        const float DrawnSplitHeight = 200;

        static SpecRenderers()
        {
            Own(SpecKinds.Label, (w, p, n) => Label(p, n));
            Own(SpecKinds.Header, (w, p, n) => KodeWindow.Header(KodeWindow.UI(p), n.Text, ArgsOf(n).Always, From(n)).gameObject);
            Own(SpecKinds.Paragraph, (w, p, n) => KodeWindow.Paragraph(KodeWindow.UI(p), n.Text, From(n)).gameObject);
            Own(SpecKinds.Readout, (w, p, n) =>
            {
                // a cell that builds and fills itself (ValueCell)
                if (n.Args is SpecArgs given && given.Build != null) return given.Build(KodeWindow.UI(p), n);
                // a read-out whose node holds its characters: its text follows them
                if (n.Chars != null)
                {
                    UIText live = KodeWindow.BuildLiveLabel(KodeWindow.UI(p), n.Template, n.Grow);
                    w.ShowChars(n, new CharText(live.tmpText, n.Chars));
                    // a view that sets the text itself and never fills the characters: the value is the text as shown
                    TMPro.TMP_Text shown = live.tmpText;
                    n.ReadsChars(n.Chars, () => shown != null ? shown.text : null);
                    return KodeWindow.CellOf(live);
                }
                if (n.Value == null) throw new ArgumentException("a readout is drawn from its value (Draw's value:)");
                // a bound label's node: sized from its template when it has one, else from its first value
                if (From(n) != null)
                    return KodeWindow.CellOf(n.Template != null
                        ? w.BoundLabel(KodeWindow.UI(p), n.Template, n.Value, n.Grow, n)
                        : w.BoundLabel(KodeWindow.UI(p), n.Value, n.Grow, n));
                bool flexible = ArgsOf(n).Flexible;
                return KodeWindow.CellOf(n.Text != null
                    ? w.BoundLabel(KodeWindow.UI(p), n.Text, n.Value, flexible)
                    : w.BoundLabel(KodeWindow.UI(p), n.Value, flexible));
            });
            Own(SpecKinds.Rule, (w, p, n) => KodeWindow.Rule(KodeWindow.UI(p), From(n)).gameObject);
            Own(SpecKinds.Row, (w, p, n) =>
            {
                // bound here, as the other containers bind theirs: a replacement that draws it inside an object of its own keeps it
                // as the body its children go in
                SpecArgs a = ArgsOf(n);
                GameObject row = a.Shape != GroupShape.None ? Shaped(KodeWindow.UI(p), a) : KodeWindow.BuildRow(KodeWindow.UI(p)).gameObject;
                w?.Bind(n, row);
                return row;
            });
            Own(SpecKinds.Panel, (w, p, n) =>
            {
                SpecArgs a = n.Args as SpecArgs ?? n.Model as SpecArgs ?? SpecArgs.None;
                if (a.Shape != GroupShape.CompassSlot) return KodeWindow.Panel(KodeWindow.UI(p), From(n)).gameObject;
                Layout slot = KodeWindow.UI(p).Add<Layout>(a.Name ?? "Slot");
                slot.Vertical().ControlChildSize(true, true).ChildForceExpand(true, true);
                slot.Finish();
                w.Bind(n, slot.gameObject);
                if (a.Width > 0)
                {
                    var le = slot.gameObject.AddComponent<LayoutElement>();
                    le.minWidth = le.minHeight = a.Width.Value;
                }
                return slot.gameObject;
            });
            Own(SpecKinds.Box, (w, p, n) => KodeWindow.Box(KodeWindow.UI(p), From(n)).gameObject);
            Own(SpecKinds.Button, Button);
            Own("Switch", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<bool> b = Need(a.Bool, n, "Bool");
                UIObject ui = KodeWindow.UI(p);
                SpecNode from = From(n);
                if (!a.Row) return w.Switch(ui, b.Get, b.Set, n.Text, from).gameObject;
                if (from != null) return Made(w.ToggleFrom(ui, from, a.Caption, b.Get, b.Set, a.Tone, a.Green, false, null, false));
                return Made(a.Tone != null ? w.Toggle(ui, n.Text, b.Get, b.Set, a.Tone) : w.Toggle(ui, n.Text, b.Get, b.Set, a.Green));
            });
            Own("CheckBox", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<bool> b = Need(a.Bool, n, "Bool");
                UIObject ui = KodeWindow.UI(p);
                if (From(n) != null) return Made(w.ToggleFrom(ui, n, a.Caption, b.Get, b.Set, a.Tone, a.Green, true, a.Name, a.Select));
                if (a.Select) return Made(w.SelectBox(ui, b.Get, b.Set, a.Name, n.Text));
                return Made(a.Tone != null ? w.CheckBox(ui, n.Text, b.Get, b.Set, a.Tone) : w.CheckBox(ui, n.Text, b.Get, b.Set, a.Green, a.Name));
            });
            Own("Field", (w, p, n) => n.Model is InlineEditModel ? InlineEdit(w, p, n) : Field(w, p, n));
            Own("InlineEdit", InlineEdit);
            Own("TimeField", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<double> b = Need(a.Seconds, n, "Seconds");
                KspCalendar calendar = From(n) != null || a.Calendar.IsSet ? a.Calendar : EditFields.CurrentCalendar;
                return EditFields.TimeFieldFrom(w, KodeWindow.UI(p), n.Text, b.Get, b.Set, calendar, a.TimeMode, out _, a.Width ?? 150, a.AllowNone, From(n)).gameObject;
            });

            // containers
            Own(SpecKinds.Column, (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                if (a.Shape == GroupShape.None)
                    return a.Plain ? KodeWindow.Panel(KodeWindow.UI(p), From(n)).gameObject : KodeWindow.ListBox(KodeWindow.UI(p), From(n)).gameObject;
                if (a.Shape == GroupShape.Scroll)
                {
                    ScrollView sv = KodeWindow.BuildScroll(KodeWindow.UI(p), a.Height, out Layout content, (int)a.Spacing, a.FitWidth);
                    // the scroll area's name for an agent, where the window has several
                    if (a.Name != null) ScrollAreaView.ModelOf(sv).Label = a.Name;
                    w.Bind(n, sv.gameObject);
                    n.Body = w.Record(sv, content.gameObject, SpecKinds.Column);
                    return sv.gameObject;
                }
                GameObject column = Shaped(KodeWindow.UI(p), a);
                w?.Bind(n, column);
                return column;
            });
            Own(SpecKinds.Grid, (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                return KodeWindow.UniformGrid(KodeWindow.UI(p), a.Columns, a.Spacing, From(n)).gameObject;
            });
            Own(SpecKinds.Flow, (w, p, n) => KodeWindow.FlowWrap(KodeWindow.UI(p), ArgsOf(n).Spacing, From(n)).gameObject);
            Own(SpecKinds.Space, (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                if (a.Shape == GroupShape.EmptyCell)
                {
                    UIEmpty e = KodeWindow.UI(p).Add<UIEmpty>("Empty");
                    e.Finish();
                    return e.gameObject;
                }
                float? width = a.Width;
                return width.HasValue ? KodeWindow.Space(KodeWindow.UI(p), width.Value, From(n)) : KodeWindow.FlexibleSpace(KodeWindow.UI(p), From(n));
            });
            Own(SpecKinds.Section, (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                return Made(w.FoldSection(KodeWindow.UI(p), n.Text, a.Open, a.Key ?? n.Text, a.Lazy, null, SpecKinds.Section, From(n)));
            });
            Own(SpecKinds.Group, (w, p, n) => Made(w.Group(KodeWindow.UI(p), n.Text, ArgsOf(n).Open, From(n))));
            Own(SpecKinds.Scroll, (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                return KodeWindow.BuildScroll(KodeWindow.UI(p), a.Height, out _, (int)a.Spacing, a.FitWidth).gameObject;
            });
            Own(SpecKinds.Split, (w, p, n) =>
            {
                SplitModel model = n.Model as SplitModel ?? throw new ArgumentException("a split is drawn from a SplitModel as its model, not "
                                                                                       + (n.Model == null ? "none" : n.Model.GetType().Name));
                return w.SplitOn(KodeWindow.UI(p), model, From(n) != null ? ArgsOf(n).Height : DrawnSplitHeight, n, n.EnableWhen).gameObject;
            });
            Own("Form", (w, p, n) =>
            {
                Layout body = KodeWindow.FormBody(KodeWindow.UI(p));
                if (n.Target == null) n.Target = (n.Model as FormModel)?.Target;
                if (n.Target != null) n.Target.Control = body;
                w.Bind(n, body.gameObject);
                return body.gameObject;
            });
            Own(SpecKinds.Columns, (w, p, n) => KodeWindow.GridTable(KodeWindow.UI(p), From(n)).gameObject);
            Own(SpecKinds.Bar, (w, p, n) =>
            {
                // the bar's row; its two button rows and the room between them are nodes of their own
                GameObject row = KodeWindow.BuildRow(KodeWindow.UI(p)).gameObject;
                w?.Bind(n, row);
                return row;
            });

            // display
            Own(SpecKinds.Badge, (w, p, n) => ArgsOf(n).KeyChips
                ? KodeWindow.KbdChip(KodeWindow.UI(p), n.Text, From(n)).gameObject
                : w.Badge(KodeWindow.UI(p), n.Text, ArgsOf(n).FixedTone, From(n)).gameObject);
            Own(SpecKinds.Status, (w, p, n) => Made(w.StatusBar(KodeWindow.UI(p), Need(ArgsOf(n).Tone, n, "Tone"), From(n))));
            Own(SpecKinds.Pips, (w, p, n) => w.Pips(KodeWindow.UI(p), Need(ArgsOf(n).Pips, n, "Pips"), From(n)).gameObject);
            Own(SpecKinds.Meter, (w, p, n) =>
            {
                GaugeModel model = n.Model as GaugeModel ?? throw new ArgumentException("a meter is drawn from a GaugeModel as its model, not "
                                                                                        + (n.Model == null ? "none" : n.Model.GetType().Name));
                SpecNode from = From(n);
                bool gridRow = from != null && ArgsOf(n).Shape == GroupShape.GridRow;
                return w.Meter(KodeWindow.UI(p), n.Text, model, n.Template ?? KodeWindow.MeterTemplate, gridRow, from).gameObject;
            });

            // choices and values
            Own("Switch3", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                return Made(w.Switch3(KodeWindow.UI(p), Need(a.Items, n, "Items"), b.Get, b.Set, n.Text, From(n)));
            });
            Own("Segmented", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                string[] items = Need(a.Items, n, "Items");
                UIObject ui = KodeWindow.UI(p);
                if (From(n) != null) return Made(w.SegmentedCore(ui, items, b.Get, b.Set, a.Style, out _, out _, n.Text, a.Attention, n));
                return Made(a.Attention != null
                    ? w.Segmented(ui, items, b.Get, b.Set, a.Style, a.Attention, n.Text)
                    : w.Segmented(ui, items, b.Get, b.Set, a.Style, n.Text));
            });
            Own("SelectionGrid", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                string[] items = Need(a.Items, n, "Items");
                UIObject ui = KodeWindow.UI(p);
                if (a.Columns > 0) return Made(w.SelectionGrid(ui, items, b.Get, b.Set, a.Columns, out _, a.Padding, n.Text, From(n)));
                return w.SelectionGrid(ui, items, b.Get, b.Set, out _, a.Padding, n.Text, From(n));
            });
            Own("ArrowSelector", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                UIObject ui = KodeWindow.UI(p);
                Func<string> shown = Need(a.Shown, n, "Shown");
                return w.ArrowCore(ui, b.Get, b.Set, a.Count, a.CountOf, shown, a.Name, From(n));
            });
            Own("Chip", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<bool> b = Need(a.Bool, n, "Bool");
                return w.Chip(KodeWindow.UI(p), n.Text, b.Get, b.Set, a.Dot, From(n)).gameObject;
            });
            Own("ToggleGroup", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                return Made(w.ToggleGroup(KodeWindow.UI(p), Need(a.Items, n, "Items"), out _, a.Multiple, a.Deselectable, a.GroupStyle, a.Columns, a.Loop, n.Text, From(n)));
            });
            Own("Slider", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<float> b = Need(a.Float, n, "Float");
                return w.Slider(KodeWindow.UI(p), b.Get, b.Set, a.Min, a.Max, n.Text, a.Scale, out _, From(n)).gameObject;
            });
            Own("Stepper", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<string> b = Need(a.Text, n, "Text");
                return Made(w.Stepper(KodeWindow.UI(p), b.Get, b.Set, Need(a.Add, n, "Add"), Need(a.Step, n, "Step"), a.Width ?? 60, a.Valid, a.Repeat,
                    n.Text, null, null, out _, From(n)));
            });
            Own("RangeSlider", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<FloatRange> b = Need(a.Span, n, "Span");
                return w.RangeSlider(KodeWindow.UI(p), b.Get, b.Set, a.Min, a.Max, a.StepSize, a.MinGap, n.Text, a.Scale, out _, a.Enabled, From(n)).gameObject;
            });
            Own("ColorPicker", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<Color> b = Need(a.Picked, n, "Picked");
                return new ColorPicker(w, KodeWindow.UI(p), b.Get, b.Set, n.Text, a.Enabled).Object;
            });
            Own("ComboBox", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                var box = new ComboBox(w, KodeWindow.UI(p), b.Get, b.Set, Need(a.Entries, n, "Entries"), a.Flexible, a.Dots, n.Text, From(n)) { Enabled = a.Enabled };
                if (a.GroupOf != null) box.Group = a.GroupOf;
                if (a.Filter) box.Filter = true;
                if (a.Keys != null) box.Keys = a.Keys;
                a.ComboBox = box;
                return box.Button.gameObject;
            });
            Own(SpecKinds.Table, (w, p, n) =>
            {
                TableModel model = n.Model as TableModel ?? throw new ArgumentException("a table is drawn from a TableModel as its model, not "
                                                                                        + (n.Model == null ? "none" : n.Model.GetType().Name));
                // the grid shows no title: the table is called by its model's label
                n.Text = null;
                var grid = new TableGrid(KodeWindow.UI(p), model, n);
                grid.DrawWhenSynced();
                if (n.Args is SpecArgs a && a != SpecArgs.None)
                {
                    if (a.RowCard != null) grid.RowCards(a.RowCard);
                    a.TableGrid = grid;
                }
                return grid.Root.gameObject;
            });
            // a virtual list's rows are of the type its owner gave it: the list builds its own view
            Own(SpecKinds.List, (w, p, n) => Need(ArgsOf(n).Build, n, "Build")(KodeWindow.UI(p), n));
            // a canvas's picture is made by the class its model is drawn by (a graph, a timeline, a node canvas), or by its view (a 3D figure)
            Own(SpecKinds.Canvas, (w, p, n) => Need(ArgsOf(n).Build, n, "Build")(KodeWindow.UI(p), n));
            // a master-detail's list: the rows in the scroll list its factory drew around it
            Own("MasterDetail", (w, p, n) => Need(ArgsOf(n).Build, n, "Build")(KodeWindow.UI(p), n));
        }

        static GameObject Label(IPart p, SpecNode n)
        {
            // Draw gave what a label takes as its model; a factory's node has none
            bool flexible = n.Grow || n.Model is SpecArgs a && a.Flexible;
            if (n.Model is SpecArgs) n.Model = null;
            UIText t = KodeWindow.BuildLabel(KodeWindow.UI(p), n.Text, flexible);
            KodeWindow.ShowsItsText(n, t.tmpText);
            if (!(n.Args is SpecArgs given)) return t.gameObject;
            GameObject flips = KodeWindow.ObjectOf(given.Flips);
            Toggle toggle = flips != null ? flips.GetComponentInChildren<Toggle>(true) : null;
            if (toggle != null) KodeWindow.LabelFlips(t, toggle);
            if (given.DimText) KodeWindow.Styled(t.gameObject, th => th.ApplyText(t.tmpText, th.Dim));
            return t.gameObject;
        }

        static GameObject Field(KodeWindow w, IPart p, SpecNode n)
        {
            SpecArgs a = ArgsOf(n);
            // a colour's field: the game draws the colour's picker, whose node and target take the field's place
            if (a.Picked != null) return KodeWindow.ObjectOf(w.Draw(p, "ColorPicker", new SpecArgs { Picked = a.Picked, Enabled = a.Enabled }, a.Name));
            ValueBinding<string> b = Need(a.Text, n, "Text");
            return EditFields.FieldFrom(w, KodeWindow.UI(p), b.Get, b.Set, a.Width ?? 60, a.Valid, n.Text, a.FieldKind, a.Range, From(n)).gameObject;
        }

        static GameObject InlineEdit(KodeWindow w, IPart p, SpecNode n)
        {
            SpecArgs a = ArgsOf(n);
            ValueBinding<string> b = Need(a.Text, n, "Text");
            return EditFields.InlineEditFrom(w, KodeWindow.UI(p), b.Get, b.Set, a.Width ?? 60, a.Parses, a.Enabled, a.ReadOutColor, a.Normalise, n.Text, a.FieldKind,
                From(n)).gameObject;
        }

        static GameObject Button(KodeWindow w, IPart p, SpecNode n)
        {
            UIObject ui = KodeWindow.UI(p);
            // a node its recorder gave a model: the button is pressed through it, in the form its part and what its factory was given name
            if (n.Model is ButtonModel)
            {
                SpecArgs given = n.Args as SpecArgs ?? SpecArgs.None;
                if (n.Part == StyleParts.ListRow) return KodeWindow.ListRow(ui, n.Text, given.Click, out _, n).gameObject;
                if (n.Part == StyleParts.HeaderButton) return KodeWindow.HeaderButton(ui, n.Text, given.Click, n).gameObject;
                if (given.Icon != null)
                {
                    // the object shows no text, and the node of a drawn button says what it shows: the text its recorder named it by goes,
                    // a title bar's icon has it as its tooltip and takes its name from that
                    string name = n.Text;
                    n.Text = given.Title ? "" : null;
                    n.Name = null;
                    return (given.Title ? w.TitleIcon(given.Icon, name, given.Click, n) : KodeWindow.IconButton(ui, given.Icon, given.Click, n)).gameObject;
                }
                if (given.Title) return w.TitleButton(n.Text, given.Click, n).gameObject;
                if (given.Repeat) return KodeWindow.RepeatButton(ui, n.Text, given.Click, out _, n).gameObject;
                UIButton made = KodeWindow.ButtonFrom(ui, n);
                if (given.Width is float width) made.PreferredWidth(width);
                return made.gameObject;
            }
            SpecArgs a = ArgsOf(n);
            Action click = Need(a.Click, n, "Click");
            if (n.Part == StyleParts.ListRow) return KodeWindow.ListRow(ui, n.Text, click).gameObject;
            if (n.Part == StyleParts.HeaderButton) return KodeWindow.HeaderButton(ui, n.Text, click).gameObject;
            if (a.Icon != null) return KodeWindow.IconButton(ui, a.Icon, click).gameObject;
            if (a.Repeat) return KodeWindow.RepeatButton(ui, n.Text, click).gameObject;
            return (a.Role.HasValue ? KodeWindow.Button(ui, n.Text, click, a.Role.Value, a.Flexible) : KodeWindow.Button(ui, n.Text, click, a.Flexible))
                .gameObject;
        }

        static void Own(string kind, SpecRenderer render) => registry.Own(kind, render);

        // the node a factory builds on: one its recorder made (drawn through KodeWindow.Render); null for one Draw recorded with what a
        // factory takes, which the factory records itself
        static SpecNode From(SpecNode n) => n.Args != null ? n : null;

        // the object a factory's node stands on (a switch row's, a section's header): the factory returned a part inside it
        static GameObject Made(Component c) => KodeWindow.ObjectOf(KodeWindow.PartOf(c));

        static T Need<T>(T value, SpecNode n, string field) where T : class =>
            value ?? throw new ArgumentException("a " + n.Kind + " is drawn from a SpecArgs with its " + field + " as its model, not "
                                                 + (n.Model == null ? "none" : n.Model.GetType().Name));

        /// <summary>
        /// What a node of one of KodeKit's kinds is drawn from: its model as a <see cref="SpecArgs"/>, or read as one (a
        /// <see cref="ValueBinding{T}"/> of bool, int, float or string as its value, an <see cref="Action"/> as a click, a
        /// <see cref="PipsModel"/> as the pips'; no model: the defaults).
        /// </summary>
        public static SpecArgs ArgsOf(SpecNode node)
        {
            if (node?.Args is SpecArgs given && given != SpecArgs.None) return given;
            switch (node?.Model)
            {
                case SpecArgs a: return a;
                case null: return new SpecArgs { Flexible = node.Grow };
                case ButtonModel pressed: return new SpecArgs { Click = () => pressed.Activate(KodeWindow.Pointer), Flexible = node.Grow, Role = KodeWindow.RoleOfPart(node.Part) };
                case ValueBinding<bool> b: return new SpecArgs { Bool = b };
                case ValueBinding<int> i: return new SpecArgs { Int = i };
                case ValueBinding<float> f: return new SpecArgs { Float = f };
                case ValueBinding<string> s: return new SpecArgs { Text = s };
                case Action click: return new SpecArgs { Click = click };
                case PipsModel pips: return new SpecArgs { Pips = pips };
                default:
                    throw new ArgumentException("a " + node.Kind + " is drawn from a SpecArgs (or a ValueBinding, an Action) as its model, not "
                                                + node.Model.GetType().Name);
            }
        }

        /// <summary>
        /// Registers how the uGUI renderer draws a node of <paramref name="kind"/>, and what its nodes must carry
        /// (<see cref="SpecKinds.Register"/>). KodeKit's own kinds can't be taken (<see cref="Replace"/> replaces one's renderer);
        /// registering a kind again replaces its renderer.
        /// </summary>
        public static void Register(string kind, SpecNeeds needs, SpecRenderer render) => registry.Register(kind, needs, render);

        /// <summary>Takes a mod's <paramref name="kind"/> off the renderer (what it drew stays; KodeKit's own kinds stay).</summary>
        public static void Unregister(string kind) => registry.Unregister(kind);

        /// <summary>
        /// Replaces the renderer of one of KodeKit's kinds (<see cref="SpecKinds.Drawn"/>): from now on <see cref="KodeWindow.Draw"/> and the
        /// kind's factories that return a part draw its nodes with <paramref name="render"/>, from a node that carries what the factory
        /// was given (<see cref="SpecArgs"/>), until <see cref="Restore"/>. Windows built before keep what they drew. The replacement may
        /// draw KodeKit's own over it (<see cref="Default"/>); one that makes the widget's model sets it on the node (<see cref="SpecArgs"/>).
        /// </summary>
        public static void Replace(string kind, SpecRenderer render) => registry.Replace(kind, render);

        /// <summary>Puts KodeKit's own renderer of <paramref name="kind"/> back (nothing happens when it was not replaced).</summary>
        public static void Restore(string kind) => registry.Restore(kind);

        /// <summary>Whether a mod replaced the renderer of KodeKit's <paramref name="kind"/>.</summary>
        public static bool IsReplaced(string kind) => registry.IsReplaced(kind);

        /// <summary>Whether a node of <paramref name="kind"/> can be drawn (<see cref="KodeWindow.Draw"/>).</summary>
        public static bool Has(string kind) => registry.Has(kind);

        /// <summary>Whether <paramref name="kind"/> is one of KodeKit's own (a named kind, or one KodeKit draws), which no mod can register.</summary>
        public static bool IsOwn(string kind) => registry.IsOwn(kind);

        /// <summary>The kinds that can be drawn.</summary>
        public static IEnumerable<string> Kinds => registry.Kinds;

        /// <summary>The kinds KodeKit draws (<see cref="SpecKinds.Drawn"/>).</summary>
        public static IEnumerable<string> OwnKinds => registry.OwnKinds;

        /// <summary>KodeKit's own renderer of <paramref name="kind"/>, replaced or not (null: none).</summary>
        public static SpecRenderer Default(string kind) => registry.Default(kind);

        internal static SpecRenderer Of(string kind) => registry.Of(kind);

        // a row or a column of a table laid out by hand
        static GameObject Shaped(UIObject parent, SpecArgs a)
        {
            Layout l;
            switch (a.Shape)
            {
                case GroupShape.TightColumn:
                    l = parent.Add<Layout>("Column");
                    l.Vertical().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(0);
                    if (a.Flexible) l.FlexibleLayout(true, false);
                    break;
                case GroupShape.GridRow:
                    return KodeWindow.GridRow(parent).gameObject;
                case GroupShape.StretchColumn:
                    l = parent.Add<Layout>("Column");
                    l.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false);
                    l.FlexibleLayout(true, false);
                    break;
                case GroupShape.TightRow:
                    l = parent.Add<Layout>("Group");
                    l.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(4).ChildAlignment(TextAnchor.MiddleLeft);
                    break;
                case GroupShape.ColumnsRow:
                    l = parent.Add<Layout>("Columns");
                    l.Horizontal().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(4).ChildAlignment(TextAnchor.UpperLeft);
                    l.FlexibleLayout(true, false);
                    break;
                default:
                    // a fixed cell: its width is its node's
                    l = parent.Add<Layout>("Column");
                    l.Horizontal().ControlChildSize(true, true).ChildForceExpand(true, false);
                    break;
            }
            l.Finish();
            return l.gameObject;
        }
    }
}
