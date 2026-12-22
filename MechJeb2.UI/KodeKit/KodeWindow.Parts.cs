// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    // The factories on parts: each takes the part its widget goes in and returns the widget's part (IPart), where its UIObject overload takes
    // and returns uGUI objects. One line per factory, kept in step with it (KodeKitTests checks that every UIObject factory has one).
    public partial class KodeWindow
    {
        // ---- Breadcrumb.cs ----

        /// <summary>
        /// <see cref="Breadcrumb(IPart, BreadcrumbModel)"/> on a model made here: a path longer than <paramref name="maxShown"/> entries
        /// folds its middle. Null in a headless window, whose breadcrumb is its node.
        /// </summary>
        public BreadcrumbView Breadcrumb(IPart parent, out BreadcrumbModel model, int maxShown = 4, string label = null, Func<bool> enabled = null)
        {
            model = new BreadcrumbModel(maxShown, enabled) { Label = ShownLabel(label ?? SpecRecorders.LabelBefore(parent)) };
            return Breadcrumb(parent, model);
        }

        /// <summary>Breadcrumb on a part: see the <see cref="UIObject"/> overload. Null in a headless window, whose breadcrumb is its node.</summary>
        public BreadcrumbView Breadcrumb(IPart parent, BreadcrumbModel model)
        {
            SpecNode n = SpecRecorders.Breadcrumb(parent, model);
            model.MoreLabel = Loc(KodeKitHost.LocPrefix + "BreadcrumbMore");
            BreadcrumbView view = null;
            RenderCustom(n, ui => view = BreadcrumbFrom(ui, model, n));
            return view;
        }

        // ---- KodeWindow.Choices.cs ----

        /// <summary>ToggleGroup on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart ToggleGroup(IPart parent, string[] items, out Headless.ToggleGroupModel model, bool multiple = false, bool deselectable = false, ToggleGroupStyle style = ToggleGroupStyle.Joined, int columns = 0, bool loop = false, string label = null)
        {
            IPart drawn = Render(SpecRecorders.ToggleGroup(parent, items, multiple, deselectable, loop, columns, ItemStyleOf(style), label, out model),
                new SpecArgs { Items = items, Multiple = multiple, Deselectable = deselectable, GroupStyle = style, Columns = columns, Loop = loop });
            model = drawn.Node.Model as Headless.ToggleGroupModel ?? model;
            return drawn;
        }

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, int columns, out Headless.ChoiceModel model, int padding = 0, string label = null)
        {
            IPart drawn = Render(SpecRecorders.Grid(parent, items, get, set, label, Math.Max(1, columns), out model),
                new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Columns = Math.Max(1, columns), Padding = padding });
            model = drawn.Node.Model as Headless.ChoiceModel ?? model;
            return drawn;
        }

        // ---- KodeWindow.Feedback.cs ----

        /// <summary>
        /// Spinner on a part: see the <see cref="UIObject"/> overload. Null in a headless window: the spinner's node says nothing a page
        /// could show (what turns is the picture, and whether it does is its owner's: a pending button's model says so).
        /// </summary>
        public static SpinnerView Spinner(IPart parent)
        {
            SpinnerView view = null;
            SpecNode n = SpecRecorders.Container(parent, SpecKinds.Custom);
            RenderCustom(n, ui =>
            {
                view = Spinner(ui);
                WindowOf(ui)?.Bind(n, view.gameObject);
            });
            return view;
        }

        /// <summary>Pips on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Pips(IPart parent, Headless.PipsModel model) => Render(SpecRecorders.Pips(parent, model));

        /// <summary>Pips of <paramref name="count"/> with <paramref name="value"/> filled, and their model.</summary>
        public IPart Pips(IPart parent, Func<double> value, int count, out Headless.PipsModel model, bool halves = false, string label = null)
        {
            model = PipsModelOf(value, count, halves, label);
            return Pips(parent, model);
        }

        // ---- KodeWindow.Forms.cs ----

        /// <summary>
        /// A form in <paramref name="parent"/>: its fields (<see cref="FormView.Field"/>, <see cref="FormView.Stepper"/>,
        /// <see cref="FormView.Switch"/>, <see cref="FormView.Slider"/>, or any existing widget given <c>.InForm(this, form, name)</c>)
        /// write a draft that shows, with an error line under each field, until the footer's Apply
        /// (<see cref="FormView.Footer"/>) writes them all as one change. The model is on the window's commit path (one undo step per Apply).
        /// </summary>
        public FormView Form(IPart parent, out Headless.FormModel model, string label = null)
        {
            // the body is where the fields go: they nest in it
            IPart drawn = Render(SpecRecorders.Form(parent, label, out model));
            return new FormView(this, ObjectIn<Layout>(drawn, "Form"), model);
        }

        // the view a factory returns, in the object drawn for its node; none (a headless window): the error naming that factory
        static T ObjectIn<T>(IPart drawn, string factory) where T : Component
        {
            GameObject go = ObjectOf(drawn);
            T view = go != null ? go.GetComponentInChildren<T>(true) : null;
            if (view != null) return view;
            SpecNode n = drawn.Node;
            if (n.Target != null) n.Target.Path.Remove(n.Target);
            n.Remove();
            throw SpecRecorders.Unsupported(factory);
        }

        // ---- KodeWindow.Layouts.cs ----

        /// <summary>Header on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Header(IPart parent, string text, bool always = false) =>
            Render(SpecRecorders.Header(parent, text, always || ShowHeaders), new SpecArgs { Always = always });

        /// <summary>Rule on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Rule(IPart parent) => Render(SpecRecorders.Container(parent, SpecKinds.Rule));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, ButtonRole role, bool flexible = false) =>
            Render(Placed(SpecRecorders.Button(parent, text, onClick, RolePartName(role), out _), flexible));

        /// <summary>Switch on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Switch(IPart parent, Func<bool> get, Action<bool> set, string label = null) =>
            Render(SpecRecorders.Toggle(parent, "Switch", label, get, set, StyleParts.Switch), new SpecArgs { Bool = ValueBinding.Of(get, set) });

        /// <summary>Switch3 on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Switch3(IPart parent, string[] names, Func<int> get, Action<int> set, string label = null)
        {
            IPart drawn = Render(SpecRecorders.Switch3(parent, names, get, set, label, out Headless.Switch3Model model), new SpecArgs { Items = names, Int = ValueBinding.Of(get, set) });
            // the position's name, beside it
            Headless.Switch3Model shown = drawn.Node.Model as Headless.Switch3Model ?? model;
            BoundLabel(parent, () => shown.ShownName);
            return drawn;
        }

        /// <summary>A switch on the left and its label (a click on the label flips it too).</summary>
        public IPart SwitchRow(IPart parent, string text, Func<bool> get, Action<bool> set) =>
            Render(WithText(SpecRecorders.Toggle(parent, "Switch", text, get, set, StyleParts.Switch), text, null),
                new SpecArgs { Bool = ValueBinding.Of(get, set), Row = true, Caption = text });

        /// <summary>Group on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Group(IPart parent, string title, bool open = true) =>
            // with the "Section headers" setting off there is no header and no fold: a plain column that carries the group's title
            ShowHeaders
                ? Render(SpecRecorders.Fold(parent, SpecKinds.Group, title, sectionState, Commits.Name + "/" + title, open, out _), new SpecArgs { Open = open })
                : Render(SpecRecorders.Container(parent, SpecKinds.Column, title), new SpecArgs { Plain = true });

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style = ChoiceStyle.Joined, string label = null) =>
            SegmentedPart(parent, items, get, set, style, null, label, out _);

        /// <summary>A segmented choice that also hands out the model it draws.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, out Headless.ChoiceModel model, string label = null) =>
            SegmentedPart(parent, items, get, set, style, null, label, out model);

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, Func<int, bool> attention, string label = null)
        {
            if (style != ChoiceStyle.Tabs) throw new ArgumentException("only Tabs have an attention look", nameof(style));
            return SegmentedPart(parent, items, get, set, style, attention, label, out _);
        }

        // a segmented choice's node, its items' role and style part as its style's, drawn; a tab's attention is its look only
        IPart SegmentedPart(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, Func<int, bool> attention, string label,
            out Headless.ChoiceModel model)
        {
            PartRole role = style == ChoiceStyle.Tabs ? PartRole.Tab : PartRole.Radio;
            string itemStyle = style == ChoiceStyle.Joined ? StyleParts.Segment : style == ChoiceStyle.Tabs ? StyleParts.Tab : StyleParts.Pill;
            SpecNode n = SpecRecorders.Choice(parent, "Segmented", items, get, set, label, role, itemStyle, out model);
            n.Part = itemStyle;
            // a segmented bar shares the row's free width, unless its view says it keeps its own (NoStretch, NoGrow)
            n.Grow = true;
            IPart drawn = Render(n, new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Style = style, Attention = attention });
            model = drawn.Node.Model as Headless.ChoiceModel ?? model;
            return drawn;
        }

        /// <summary>Stepper on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Stepper(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid = null, bool repeat = false, string label = null) =>
            Stepper(parent, text, setText, add, step, width, valid, repeat, label, out _);

        /// <summary>Stepper on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Stepper(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid, bool repeat, string label, out Headless.StepperModel model)
        {
            IPart drawn = Render(SpecRecorders.Stepper(parent, text, setText, add, step, valid, label, out model), StepperArgs(text, setText, add, step, width, valid, repeat));
            model = drawn.Node.Model as Headless.StepperModel ?? model;
            return drawn;
        }

        static SpecArgs StepperArgs(Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid, bool repeat) =>
            new SpecArgs { Text = ValueBinding.Of(text, setText), Add = add, Step = step, Width = width, Valid = valid, Repeat = repeat };

        /// <summary>Chip on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Chip(IPart parent, string text, Func<bool> get, Action<bool> set, Color? dot = null) =>
            Render(SpecRecorders.Toggle(parent, "Chip", text, get, set, StyleParts.Chip), new SpecArgs { Bool = ValueBinding.Of(get, set), Dot = dot });

        /// <summary>Badge on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Badge(IPart parent, string text, Tone tone)
        {
            SpecNode n = SpecRecorders.Badge(parent, text);
            n.Tone = () => (StatusTone)tone;
            return Render(n, new SpecArgs { FixedTone = tone });
        }

        /// <summary>StatusBar on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart StatusBar(IPart parent, Func<Tone> tone) =>
            Render(SpecRecorders.Status(parent, () => (StatusTone)tone(), out _), new SpecArgs { Tone = tone });

        /// <summary>Meter on a part: see the <see cref="UIObject"/> overload.</summary>
        public MeterHandle Meter(IPart parent, string label, Headless.GaugeModel model, string template = MeterTemplate) =>
            HandleOf(MeterPart(parent, label, model, template, GroupShape.None));

        // a meter's node, drawn; in a property grid, one of its rows
        static IPart MeterPart(IPart parent, string label, Headless.GaugeModel model, string template, GroupShape shape)
        {
            SpecNode n = SpecRecorders.Meter(parent, label, model);
            n.Template = template;
            return Render(n, new SpecArgs { Shape = shape });
        }

        // a meter's handle is its uGUI parts: null for one with no object (its node carries the model)
        static MeterHandle HandleOf(IPart meter)
        {
            GameObject go = ObjectOf(meter);
            return go != null ? go.GetComponentInChildren<MeterHandle>(true) : null;
        }

        /// <summary>An action bar with no window to follow its buttons from: see <see cref="ActionBar(IPart, KodeWindow)"/>.</summary>
        public static ActionBarRow ActionBar(IPart parent) => ActionBarOn(parent, null);

        /// <summary>
        /// ActionBar on a part: see the <see cref="UIObject"/> overload. In a headless window the bar's buttons are parts only: add them
        /// with <see cref="ActionBarRow.DangerPart"/>, <see cref="ActionBarRow.NormalPart"/> and <see cref="ActionBarRow.PrimaryPart"/>.
        /// </summary>
        public static ActionBarRow ActionBar(IPart parent, KodeWindow window) => ActionBarOn(parent, window);

        /// <summary>UniformGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart UniformGrid(IPart parent, int columns, float spacing = 2)
        {
            SpecNode n = SpecRecorders.Container(parent, SpecKinds.Grid);
            n.Columns = columns;
            return Render(n, new SpecArgs { Columns = columns, Spacing = spacing });
        }

        /// <summary>FlowWrap on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart FlowWrap(IPart parent, float spacing = 4) => Render(SpecRecorders.Container(parent, SpecKinds.Flow), new SpecArgs { Spacing = spacing });

        /// <summary>
        /// Up to eight cells around a centre, all the same size (the SmartASS navball cross, the landing nudge pad).
        /// <paramref name="cell"/>: the smallest cell size (0: the widgets' own).
        /// </summary>
        public static CompassGrid Compass(IPart parent, float cell = 0)
        {
            CompassParts c = CompassOf(parent, cell);
            Layout grid = ObjectIn<Layout>(c.Part, "Compass");
            var slots = new Layout[9];
            for (int i = 0; i < 9; i++) slots[i] = UI(c[(Dir)i]) as Layout;
            return new CompassGrid(grid, slots);
        }

        /// <summary>A property grid: rows whose switch, label, field and unit line up in columns (<see cref="PropertyGrid"/>).</summary>
        public PropertyGrid Properties(IPart parent) => new PropertyGrid(this, Render(SpecRecorders.Container(parent, SpecKinds.Columns)).Node);

        /// <summary>
        /// One window, several pages: underlined tabs over one panel per page, only the selected one shown. Returns the
        /// pages. Without get/set the window keeps the selection itself. The tabs are a <see cref="Headless.ChoiceModel"/> (tab
        /// items); the pages follow its shown entry, so a pick shows its page in the same frame.
        /// </summary>
        public IPart[] Tabs(IPart parent, string[] titles, Func<int> get = null, Action<int> set = null, string label = null) => Tabs(parent, titles, get, set, out _, out _, label);

        /// <summary>Tabs that also hand out their model.</summary>
        public IPart[] Tabs(IPart parent, string[] titles, Func<int> get, Action<int> set, out Headless.ChoiceModel model, string label = null) => Tabs(parent, titles, get, set, out _, out model, label);

        /// <summary>Tabs that also hand out their <see cref="Headless.TabPanelModel"/> (the shown page and the parts).</summary>
        public IPart[] Tabs(IPart parent, string[] titles, Func<int> get, Action<int> set, out Headless.TabPanelModel tabs, out Headless.ChoiceModel model, string label = null)
        {
            if (get == null || set == null)
            {
                var own = new Headless.TabIndex();
                get = get ?? own.Get;
                set = set ?? own.Set;
            }
            SpecNode strip = SegmentedPart(parent, titles, get, set, ChoiceStyle.Tabs, null, label, out model).Node;
            // the tab list and the shown page are one model: the control's description (and the bridge's) has the page's panel
            var panels = new Headless.TabPanelModel(model);
            strip.Model = panels;
            if (strip.Target != null) strip.Target.Model = panels;
            tabs = panels;
            var pages = new IPart[titles.Length];
            for (int i = 0; i < titles.Length; i++)
            {
                pages[i] = Panel(parent);
                // a page is a panel shown while its tab is
                int page = i;
                pages[i].Node.AddVisible(() => panels.IsShown(page));
            }
            // the pages' objects follow at once: a pick shows its page in the same frame
            void Pages()
            {
                for (int i = 0; i < pages.Length; i++)
                {
                    GameObject go = ObjectOf(pages[i]);
                    bool on = panels.IsShown(i);
                    if (go != null && go.activeSelf != on) go.SetActive(on);
                }
            }
            Pages();
            panels.PageChanged += _ => Pages();
            return pages;
        }

        /// <summary>
        /// A list on the left, the selected item's details on the right (the planner's operations). Consecutive items
        /// with the same group are listed under its header. Returns the details panel. The list is a
        /// <see cref="Headless.ChoiceModel"/> of options (nothing selected is allowed): a click picks through it, and its shown
        /// entry marks the row.
        /// </summary>
        public IPart MasterDetail(IPart parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group, Func<int> get, Action<int> set) =>
            MasterDetail(parent, listWidth, height, count, name, group, get, set, out _);

        /// <summary>
        /// A list and its details that also hands out the list's model. Its nodes: a row of the scroll with the list's choice in it, and
        /// the details panel, which is returned.
        /// </summary>
        public IPart MasterDetail(IPart parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group, Func<int> get, Action<int> set, out Headless.ChoiceModel model)
        {
            // the label before the row is added: the row is the last thing in the parent then, not the text
            string label = MasterLabel(SpecRecorders.LabelBefore(parent), count, group);
            IPart row = AlignTop(Row(parent));
            MasterList(label, row, listWidth, height, count, name, group, get, set, false, out model);
            IPart detail = Panel(row);
            detail.Node.Body.SetFlex(true, false);
            return detail;
        }

        /// <summary>
        /// A list and its details in a <see cref="Split(IPart, int, bool, float, out Headless.SplitModel, string, string, Func{string, float[]}, Action{string, float[], Headless.ChangeSource, Headless.ChangeReason}, Func{bool})"/>:
        /// a drag on the handle between them resizes the two, and a double-click on it collapses the list (<paramref name="minList"/> is
        /// its least width, and a drag below half of it collapses the list) or restores it. The list starts <paramref name="listWidth"/>
        /// wide unless <paramref name="load"/> gives saved sizes under <paramref name="id"/> (<paramref name="save"/> is told each drag).
        /// Hands out the list's model and the split's. Its nodes: a split of two panels, the scroll with the list's
        /// choice in the first; the second, for the details, is returned.
        /// </summary>
        public IPart MasterDetail(IPart parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group, Func<int> get, Action<int> set, out Headless.ChoiceModel model, out Headless.SplitModel split, float minList = 80, float minDetail = 120, string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null)
        {
            string before = SpecRecorders.LabelBefore(parent);
            string label = MasterLabel(before, count, group);
            SpecNode n = SpecRecorders.Split(parent, 2, true, id, load, save, null, out split);
            split.Label = Loc(before ?? Behaviour?.Frame.Label);
            IPart drawn = Render(n, new SpecArgs { Height = height });
            split.Limit(0, minList, float.PositiveInfinity, true).Limit(1, minDetail).Initial(0, listWidth);
            // the panels its renderer drew; a split with no view has none yet
            while (drawn.Node.Children.Count < 2) SpecRecorders.Container(drawn, SpecKinds.Panel);
            MasterList(label, drawn.Node.Children[0], listWidth, height, count, name, group, get, set, true, out model);
            return drawn.Node.Children[1];
        }

        // ---- KodeWindow.MenuWidgets.cs ----

        /// <summary>KbdChip on a part: see the <see cref="UIObject"/> overload. Its node is one badge with the keys as its text.</summary>
        public static IPart KbdChip(IPart parent, string text) => Render(SpecRecorders.Badge(parent, text), new SpecArgs { KeyChips = true });

        /// <summary>
        /// A menu bar (<see cref="Headless.MenubarModel"/>): a row of triggers, each opening a menu under it (<see cref="MenubarView.Add"/>).
        /// While a menu is open, resting the pointer on another trigger moves it there. Pointer only: the arrows are not routed (they
        /// would be KSP's camera keys while the window is only hovered). Null in a headless window, whose bar is its node: a menu is added to
        /// it with <see cref="Headless.MenubarModel.AddMenu"/>.
        /// </summary>
        public MenubarView Menubar(IPart parent, out Headless.MenubarModel model, string label = null)
        {
            string shown = label ?? SpecRecorders.LabelBefore(parent);
            Headless.MenubarModel m = model = MenubarModelOf(shown);
            SpecNode n = SpecRecorders.Custom(parent, m, label);
            MenubarView view = null;
            RenderCustom(n, ui => view = MenubarFrom(ui, m, shown, label, n));
            return view;
        }

        /// <summary>
        /// A split button (<see cref="Headless.SplitButtonModel"/>): a main action and an arrow that opens a menu of all the entries
        /// under the two. The main part shows the default entry's label and runs it; with <paramref name="remembersLast"/> an entry
        /// picked from the menu becomes the default.
        /// </summary>
        public IPart SplitButton(IPart parent, IEnumerable<MenuEntry> entries, out Headless.SplitButtonModel model, bool remembersLast = false, int defaultIndex = 0, string label = null)
        {
            Headless.SplitButtonModel split = model = SplitButtonModelOf(entries, remembersLast, defaultIndex, label);
            SpecNode n = SpecRecorders.Custom(parent, split, label);
            return RenderCustom(n, ui => SplitButtonFrom(ui, split, label, n));
        }

        // ---- KodeWindow.Numbers.cs ----

        /// <summary>RangeSlider on a part: see the <see cref="UIObject"/> overload. Null in a headless window, whose range slider is its node.</summary>
        public RangeSliderView RangeSlider(IPart parent, Func<Headless.FloatRange> get, Action<Headless.FloatRange> set, float min, float max, float step = 0, float minGap = 0, string label = null, Headless.ScaleKind scale = Headless.ScaleKind.Linear, Func<bool> enabled = null) =>
            RangeSlider(parent, get, set, min, max, step, minGap, label, scale, out _, enabled);

        /// <summary>RangeSlider on a part: see the <see cref="UIObject"/> overload. Null in a headless window, whose range slider is its node.</summary>
        public RangeSliderView RangeSlider(IPart parent, Func<Headless.FloatRange> get, Action<Headless.FloatRange> set, float min, float max, float step, float minGap, string label, Headless.ScaleKind scale, out Headless.RangeSliderModel model, Func<bool> enabled = null)
        {
            IPart drawn = Render(Placed(SpecRecorders.RangeSlider(parent, get, set, min, max, step, minGap, label, scale, enabled, out model), true), new SpecArgs
            {
                Span = ValueBinding.Of(get, set), Min = min, Max = max, StepSize = step, MinGap = minGap, Scale = scale, Enabled = enabled
            });
            model = drawn.Node.Model as Headless.RangeSliderModel ?? model;
            GameObject go = ObjectOf(drawn);
            return go != null ? go.GetComponentInChildren<RangeSliderView>(true) : null;
        }

        // ---- KodeWindow.Split.cs ----

        /// <summary>
        /// Resizable panels: <paramref name="panels"/> panels side by side (<paramref name="horizontal"/>) or one above the other,
        /// <paramref name="height"/> units high, with a handle between each pair that a drag moves. The panels' content roots are
        /// <see cref="SplitView.PanelOf"/>. Each panel's least and most size and whether it collapses are the model's
        /// (<see cref="Headless.SplitModel.Limit"/>): a double-click on a handle collapses or restores a collapsible neighbour.
        /// The sizes are saved through <paramref name="save"/> (once per drag) under <paramref name="id"/> and read back through
        /// <paramref name="load"/>. A split is pointer-only in game: its keys are the model's, for the bridge and the tests.
        /// </summary>
        public SplitView Split(IPart parent, int panels, bool horizontal, float height, string label = null, string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null, Func<bool> enabled = null) => Split(parent, panels, horizontal, height, out _, label, id, load, save, enabled);

        /// <summary>A split that also gives the model it draws.</summary>
        public SplitView Split(IPart parent, int panels, bool horizontal, float height, out Headless.SplitModel model, string label = null, string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null, Func<bool> enabled = null)
        {
            string name = label ?? SpecRecorders.LabelBefore(parent) ?? Behaviour?.Frame.Label;
            SpecNode n = SpecRecorders.Split(parent, panels, horizontal, id, load, save, enabled, out model);
            model.Label = Loc(name);
            return ObjectIn<SplitView>(Render(n, new SpecArgs { Height = height }), "Split");
        }

        // ---- KodeWindow.cs ----

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min = 0, float max = 1, string label = null) =>
            Slider(parent, get, set, min, max, label, Headless.ScaleKind.Linear, out _);

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, Headless.ScaleKind scale) =>
            Slider(parent, get, set, min, max, label, scale, out _);

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, Headless.ScaleKind scale, out Headless.SliderModel model)
        {
            IPart drawn = Render(Placed(SpecRecorders.Slider(parent, get, set, min, max, label, scale, out model), true),
                new SpecArgs { Float = ValueBinding.Of(get, set), Min = min, Max = max, Scale = scale });
            model = drawn.Node.Model as Headless.SliderModel ?? model;
            return drawn;
        }

        /// <summary>Panel on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Panel(IPart parent) => Render(SpecRecorders.Container(parent, SpecKinds.Panel));

        /// <summary>ScrollList on a part: see the <see cref="UIObject"/> overload.</summary>
        public static ScrollView ScrollList(IPart parent, float height, out Layout content, int spacing = 0, bool fitWidth = false)
        {
            IPart drawn = Render(SpecRecorders.Container(parent, SpecKinds.Scroll), new SpecArgs { Height = height, Spacing = spacing, FitWidth = fitWidth });
            ScrollView view = ObjectIn<ScrollView>(drawn, "ScrollList");
            content = view.Content;
            return view;
        }

        /// <summary>ListBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListBox(IPart parent) => Render(SpecRecorders.Container(parent, SpecKinds.Column));

        /// <summary>ListRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListRow(IPart parent, string text, Action onClick) => ListRow(parent, text, onClick, out _);

        /// <summary>ListRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListRow(IPart parent, string text, Action onClick, out Headless.ButtonModel model) =>
            ButtonPart(SpecRecorders.Button(parent, text, onClick, StyleParts.ListRow, out model), new SpecArgs { Click = onClick }, ref model);

        /// <summary>HeaderButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart HeaderButton(IPart parent, string text, Action onClick) =>
            Render(SpecRecorders.Button(parent, text, onClick, StyleParts.HeaderButton, out _), new SpecArgs { Click = onClick });

        /// <summary>
        /// A panel shown while <paramref name="visible"/> holds, its contents made by <paramref name="build"/> the first time
        /// it shows rather than with the window: a window with many alternative panels (the planner's operations, the
        /// attitude controllers) then builds only the one in view when it opens.
        /// </summary>
        public IPart LazyPanel(IPart parent, Func<bool> visible, Action<Layout> build)
        {
            UIOf(parent, "LazyPanel");
            return LazyPanelPart(parent, visible, p => build((Layout)UI(p)));
        }

        /// <summary>A collapsible section whose contents are made the first time it is open (a folded section costs nothing until then).</summary>
        public IPart Section(IPart parent, string title, bool open, Action<Layout> build, string key = null) => Section(parent, title, open, build, key, null);

        /// <summary>
        /// A collapsible section made the first time it is open, whose header ends in a line of <paramref name="summary"/>: what
        /// is inside, read while it is folded. The line takes the header's width after the title, never more, and is cut with
        /// "…"; a click on it folds or unfolds as one on the title does. The getter is called every frame: return cached strings.
        /// </summary>
        public IPart Section(IPart parent, string title, bool open, Action<Layout> build, string key, Func<string> summary)
        {
            // its body is a uGUI layout: none in a headless window (SectionPart builds on a part)
            UIOf(parent, "Section");
            return SectionPart(parent, title, open, p => build((Layout)UI(p)), key, summary);
        }

        /// <summary>
        /// A collapsible section: a header row ("-"/"+" and the title) and a content panel it shows or hides. Returns the
        /// content panel. The open/closed state is remembered per key for the session (key defaults to the title).
        /// </summary>
        public IPart Section(IPart parent, string title, bool open = true, string key = null) =>
            Render(SpecRecorders.Fold(parent, SpecKinds.Section, title, sectionState, key ?? title, open, out _), new SpecArgs { Open = open, Key = key });

        /// <summary>Paragraph on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Paragraph(IPart parent, string text) => Render(SpecRecorders.Label(parent, text, SpecKinds.Paragraph));

        /// <summary>Row on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Row(IPart parent) => Render(SpecRecorders.Container(parent, SpecKinds.Row));

        /// <summary>Box on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Box(IPart parent) => Render(SpecRecorders.Container(parent, SpecKinds.Box));

        /// <summary>FlexibleSpace on a part: see the <see cref="UIObject"/> overload.</summary>
        public static void FlexibleSpace(IPart parent) => Render(Placed(SpecRecorders.Container(parent, SpecKinds.Space), true));

        /// <summary>Space on a part: see the <see cref="UIObject"/> overload.</summary>
        public static void Space(IPart parent, float w) => Render(SpecRecorders.Container(parent, SpecKinds.Space), new SpecArgs { Width = w });

        /// <summary>Label on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Label(IPart parent, string text, bool flexible = false) => Render(Placed(SpecRecorders.Label(parent, text), flexible));

        /// <summary>LiveLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart LiveLabel(IPart parent, string template, bool flexible) =>
            Render(Placed(SpecRecorders.Chars(parent, template, new CharBuffer()), flexible), true);

        /// <summary>BoundLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart BoundLabel(IPart parent, string template, Func<string> value, bool flexible = false) =>
            Render(Placed(SpecRecorders.Readout(parent, template, value), flexible));

        /// <summary>BoundLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart BoundLabel(IPart parent, Func<string> value, bool flexible = false) =>
            Render(Placed(SpecRecorders.Readout(parent, null, value), flexible));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, bool flexible = false) => Button(parent, text, onClick, flexible, out _);

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, bool flexible, out Headless.ButtonModel model)
        {
            IPart drawn = Render(Placed(SpecRecorders.Button(parent, text, onClick, StyleParts.Button, out model), flexible));
            // a replaced renderer may have drawn another button in its place: the model is the drawn one's
            model = drawn.Node.Model as Headless.ButtonModel ?? model;
            return drawn;
        }

        /// <summary>IconButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart IconButton(IPart parent, Sprite icon, Action onClick)
        {
            SpecNode n = SpecRecorders.Button(parent, null, onClick, StyleParts.Button, out _);
            n.Icon = icon;
            return Render(n, new SpecArgs { Click = onClick, Icon = icon });
        }

        /// <summary>RepeatButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart RepeatButton(IPart parent, string text, Action action) => RepeatButton(parent, text, action, out _);

        /// <summary>RepeatButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart RepeatButton(IPart parent, string text, Action action, out Headless.ButtonModel model) =>
            ButtonPart(SpecRecorders.RepeatButton(parent, text, action, StyleParts.Button, out model), new SpecArgs { Click = action, Repeat = true }, ref model);

        // draws a button's node and hands out the model of what was drawn (a replaced renderer may have drawn another)
        static IPart ButtonPart(SpecNode n, SpecArgs args, ref Headless.ButtonModel model)
        {
            IPart drawn = Render(n, args);
            model = drawn.Node.Model as Headless.ButtonModel ?? model;
            return drawn;
        }

        /// <summary>Toggle on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Toggle(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            Render(WithText(SpecRecorders.Toggle(parent, "Switch", text, get, set, StyleParts.Switch), text, StatusOf(tone)),
                new SpecArgs { Bool = ValueBinding.Of(get, set), Row = true, Tone = tone, Caption = text });

        /// <summary>CheckBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart CheckBox(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            Render(WithText(SpecRecorders.Toggle(parent, "CheckBox", CheckLabel(text, null), get, set, StyleParts.CheckBox), text, StatusOf(tone)),
                new SpecArgs { Bool = ValueBinding.Of(get, set), Tone = tone, Caption = text });

        /// <summary>Toggle on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Toggle(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null) =>
            Render(WithText(SpecRecorders.Toggle(parent, "Switch", text, get, set, StyleParts.Switch), text, StatusOf(green)),
                new SpecArgs { Bool = ValueBinding.Of(get, set), Row = true, Green = green, Caption = text });

        /// <summary>CheckBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart CheckBox(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null, string name = null) =>
            Render(WithText(SpecRecorders.Toggle(parent, "CheckBox", CheckLabel(text, name), get, set, StyleParts.CheckBox), text, StatusOf(green)),
                new SpecArgs { Bool = ValueBinding.Of(get, set), Green = green, Name = name, Caption = text });

        /// <summary>SelectBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SelectBox(IPart parent, Func<bool> get, Action<bool> set, string name, string text = null) =>
            Render(WithText(SpecRecorders.Toggle(parent, "CheckBox", CheckLabel(text, name), get, set, StyleParts.CheckBox, false), text, null),
                new SpecArgs { Bool = ValueBinding.Of(get, set), Name = name, Select = true, Caption = text });

        // what a check box is called: its text, or with none the name given; null (the label right before it) with neither
        static string CheckLabel(string text, string name) => !string.IsNullOrEmpty(text) ? text : string.IsNullOrEmpty(name) ? null : name;

        /// <summary>
        /// [&lt;] label [&gt;]: steps through <paramref name="count"/> entries, wrapping around. <paramref name="name"/> names the control
        /// (a '#key' or a text; null: the label right before it, <see cref="LabelBefore"/>); <paramref name="label"/> is the entry shown.
        /// </summary>
        public void ArrowSelector(IPart parent, Func<int> get, Action<int> set, int count, Func<string> label, string name = null) =>
            Render(SpecRecorders.Arrows(parent, get, set, count, null, label, name, out _), new SpecArgs { Int = ValueBinding.Of(get, set), Count = count, Shown = label });

        /// <summary>ArrowSelector over a list whose length changes (e.g. maneuver nodes).</summary>
        public void ArrowSelector(IPart parent, Func<int> get, Action<int> set, Func<int> count, Func<string> label, string name = null) =>
            Render(SpecRecorders.Arrows(parent, get, set, 0, count ?? throw new ArgumentNullException(nameof(count)), label, name, out _),
                new SpecArgs { Int = ValueBinding.Of(get, set), CountOf = count, Shown = label });

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public void SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, int padding = 0, string label = null) =>
            SelectionGrid(parent, items, get, set, out _, padding, label);

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public void SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, out Headless.ChoiceModel model, int padding = 0, string label = null)
        {
            IPart drawn = Render(SpecRecorders.Grid(parent, items, get, set, label, 0, out model), new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Padding = padding });
            model = drawn.Node.Model as Headless.ChoiceModel ?? model;
        }

        // ---- NodeCanvas.cs ----

        /// <summary>
        /// A node canvas over the host's nodes and links: <paramref name="height"/> units high, nodes as panels, ports as dots, links as
        /// curves. <paramref name="move"/> is told the new corner of a dragged node (once, at the release), <paramref name="canConnect"/>
        /// whether an output may be linked to an input, <paramref name="connect"/> to add a link, <paramref name="remove"/> to delete the
        /// selected node or link (a × on it); the host calls <see cref="CanvasModel.DataChanged"/> after it changes its data. The canvas is
        /// pointer-only in game (no key, no Delete). The model is enabled while <paramref name="enabled"/> and the CanvasGroups above the
        /// canvas allow it (<see cref="NodeCanvasView.GroupsAllowed"/>). Null in a headless window, whose canvas is its node: its nodes and
        /// links are read and edited through <paramref name="model"/>.
        /// </summary>
        public NodeCanvasView NodeCanvas(IPart parent, float height, IReadOnlyList<CanvasNode> nodes, IReadOnlyList<CanvasLink> links, Action<CanvasNode, float, float, ChangeSource> move, Func<CanvasPort, CanvasPort, bool> canConnect, Action<CanvasPort, CanvasPort, ChangeSource> connect, Action<CanvasSelection, string, ChangeSource> remove, out CanvasModel model, string label = null, Func<bool> enabled = null)
        {
            NodeCanvasView view = null;
            SpecNode node = null;
            model = new CanvasModel(nodes, links, move, canConnect, connect, remove,
                () => (enabled == null || enabled()) && (view != null ? view.GroupsAllowed : node == null || node.EnabledNow))
                { Label = ShownLabel(label ?? SpecRecorders.LabelBefore(parent)) };
            node = SpecRecorders.Canvas(parent, model, Headless.StyleParts.CanvasArea);
            view = NodeCanvasOn(node, height, model);
            return view;
        }

        /// <summary>
        /// NodeCanvas on a part: see the <see cref="UIObject"/> overload. Null where no canvas is drawn: in a headless window, whose canvas
        /// is its node, or by a replaced renderer that makes none.
        /// </summary>
        public NodeCanvasView NodeCanvas(IPart parent, float height, CanvasModel model) =>
            NodeCanvasOn(SpecRecorders.Canvas(parent, model, Headless.StyleParts.CanvasArea), height, model);

        NodeCanvasView NodeCanvasOn(SpecNode n, float height, CanvasModel model)
        {
            NodeCanvasView view = null;
            Render(n, new SpecArgs
            {
                Build = (ui, from) =>
                {
                    view = NodeCanvasFrom(ui, height, model, from);
                    return from.View as GameObject;
                }
            });
            return view;
        }

    }
}
