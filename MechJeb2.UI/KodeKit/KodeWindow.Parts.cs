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

        /// <summary>Breadcrumb on a part: see the <see cref="UIObject"/> overload.</summary>
        public BreadcrumbView Breadcrumb(IPart parent, out BreadcrumbModel model, int maxShown = 4, string label = null, Func<bool> enabled = null) => Breadcrumb(UIOf(parent, "Breadcrumb"), out model, maxShown, label, enabled);

        /// <summary>Breadcrumb on a part: see the <see cref="UIObject"/> overload.</summary>
        public BreadcrumbView Breadcrumb(IPart parent, BreadcrumbModel model) => Breadcrumb(UIOf(parent, "Breadcrumb"), model);

        // ---- KodeWindow.Choices.cs ----

        /// <summary>ToggleGroup on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart ToggleGroup(IPart parent, string[] items, out Headless.ToggleGroupModel model, bool multiple = false, bool deselectable = false, ToggleGroupStyle style = ToggleGroupStyle.Joined, int columns = 0, bool loop = false, string label = null)
        {
            if (SpecRenderers.Replaced("ToggleGroup") && DrawnBy(parent, "ToggleGroup", new SpecArgs { Items = items, Multiple = multiple, Deselectable = deselectable, GroupStyle = style, Columns = columns, Loop = loop }, label, out IPart d))
            {
                model = ModelOf<Headless.ToggleGroupModel>(d, "ToggleGroup");
                return d;
            }
            return PartOf(ToggleGroup(UIOf(parent, "ToggleGroup"), items, out model, multiple, deselectable, style, columns, loop, label));
        }

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, int columns, out Headless.ChoiceModel model, int padding = 0, string label = null)
        {
            if (SpecRenderers.Replaced("SelectionGrid") && DrawnBy(parent, "SelectionGrid", new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Columns = Math.Max(1, columns), Padding = padding }, label, out IPart d))
            {
                model = ModelOf<Headless.ChoiceModel>(d, "SelectionGrid");
                return d;
            }
            return PartOf(SelectionGrid(UIOf(parent, "SelectionGrid"), items, get, set, columns, out model, padding, label));
        }

        // ---- KodeWindow.Feedback.cs ----

        /// <summary>Spinner on a part: see the <see cref="UIObject"/> overload.</summary>
        public static SpinnerView Spinner(IPart parent) => Spinner(UIOf(parent, "Spinner"));

        /// <summary>Pips on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Pips(IPart parent, Headless.PipsModel model) =>
            InHeadless(parent) ? Headless.SpecRecorders.Pips(parent, model)
            : SpecRenderers.Replaced(SpecKinds.Pips) && DrawnBy(parent, SpecKinds.Pips, new SpecArgs { Pips = model }, null, out IPart d) ? d
            : PartOf(Pips(UIOf(parent, "Pips"), model));

        /// <summary>Pips on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Pips(IPart parent, Func<double> value, int count, out Headless.PipsModel model, bool halves = false, string label = null)
        {
            if (!InHeadless(parent) && !SpecRenderers.Replaced(SpecKinds.Pips)) return PartOf(Pips(UIOf(parent, "Pips"), value, count, out model, halves, label));
            model = PipsModelOf(value, count, halves, label);
            return Pips(parent, model);
        }

        // ---- KodeWindow.Forms.cs ----

        /// <summary>Form on a part: see the <see cref="UIObject"/> overload.</summary>
        public FormView Form(IPart parent, out Headless.FormModel model, string label = null) => Form(UIOf(parent, "Form"), out model, label);

        // ---- KodeWindow.Layouts.cs ----

        /// <summary>Header on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Header(IPart parent, string text, bool always = false) =>
            InHeadless(parent) ? HeaderHeadless(parent, text, always)
            : SpecRenderers.Replaced(SpecKinds.Header) && DrawnBy(parent, SpecKinds.Header, new SpecArgs { Always = always }, text, out IPart d) ? d
            : PartOf(Header(UI(parent), text, always));

        /// <summary>Rule on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Rule(IPart parent) =>
            InHeadless(parent) ? RuleHeadless(parent)
            : SpecRenderers.Replaced(SpecKinds.Rule) && DrawnBy(parent, SpecKinds.Rule, new SpecArgs(), null, out IPart d) ? d
            : PartOf(Rule(UI(parent)));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, ButtonRole role, bool flexible = false) =>
            InHeadless(parent) ? ButtonHeadless(parent, text, onClick, role, flexible)
            : SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = onClick, Role = role, Flexible = flexible }, text, out IPart d, StyleParts.Button) ? d
            : PartOf(Button(UI(parent), text, onClick, role, flexible));

        /// <summary>Switch on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Switch(IPart parent, Func<bool> get, Action<bool> set, string label = null) =>
            InHeadless(parent) ? SwitchHeadless(parent, get, set, label)
            : SpecRenderers.Replaced("Switch") && DrawnBy(parent, "Switch", new SpecArgs { Bool = ValueBinding.Of(get, set) }, label ?? LabelBefore(UI(parent)), out IPart d) ? d
            : PartOf(Switch(UI(parent), get, set, label));

        /// <summary>Switch3 on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Switch3(IPart parent, string[] names, Func<int> get, Action<int> set, string label = null) =>
            SpecRenderers.Replaced("Switch3") && DrawnBy(parent, "Switch3", new SpecArgs { Items = names, Int = ValueBinding.Of(get, set) }, label ?? LabelBefore(UI(parent)), out IPart d) ? d
            : PartOf(Switch3(UIOf(parent, "Switch3"), names, get, set, label));

        /// <summary>SwitchRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SwitchRow(IPart parent, string text, Func<bool> get, Action<bool> set) =>
            InHeadless(parent) ? SwitchRowHeadless(parent, text, get, set)
            : SpecRenderers.Replaced("Switch") && DrawnBy(parent, "Switch", new SpecArgs { Bool = ValueBinding.Of(get, set), Row = true }, text, out IPart d, StyleParts.Switch) ? d
            : PartOf(SwitchRow(UI(parent), text, get, set));

        /// <summary>Group on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Group(IPart parent, string title, bool open = true) =>
            InHeadless(parent) ? GroupHeadless(parent, title, open)
            : SpecRenderers.Replaced(SpecKinds.Group) && DrawnBy(parent, SpecKinds.Group, new SpecArgs { Open = open }, title, out IPart d) ? d
            : PartOf(Group(UI(parent), title, open));

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style = ChoiceStyle.Joined, string label = null) =>
            InHeadless(parent) ? SegmentedHeadless(parent, items, get, set, style, label)
            : SpecRenderers.Replaced("Segmented") && DrawnBy(parent, "Segmented", new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Style = style }, label ?? LabelBefore(UI(parent)), out IPart d) ? d
            : PartOf(Segmented(UI(parent), items, get, set, style, label));

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, out Headless.ChoiceModel model, string label = null)
        {
            if (InHeadless(parent)) return SegmentedHeadless(parent, items, get, set, style, out model, label);
            if (SpecRenderers.Replaced("Segmented") && DrawnBy(parent, "Segmented", new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Style = style }, label ?? LabelBefore(UI(parent)), out IPart d))
            {
                model = ModelOf<Headless.ChoiceModel>(d, "Segmented");
                return d;
            }
            return PartOf(Segmented(UI(parent), items, get, set, style, out model, label));
        }

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, Func<int, bool> attention, string label = null) =>
            InHeadless(parent) ? SegmentedHeadless(parent, items, get, set, style, attention, label)
            : SpecRenderers.Replaced("Segmented") && DrawnBy(parent, "Segmented", new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Style = style, Attention = attention }, label ?? LabelBefore(UI(parent)), out IPart d) ? d
            : PartOf(Segmented(UI(parent), items, get, set, style, attention, label));

        /// <summary>Stepper on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Stepper(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid = null, bool repeat = false, string label = null) =>
            InHeadless(parent) ? StepperHeadless(parent, text, setText, add, step, width, valid, repeat, label)
            : SpecRenderers.Replaced("Stepper") && DrawnBy(parent, "Stepper", StepperArgs(text, setText, add, step, width, valid, repeat), label ?? LabelBefore(UI(parent)), out IPart d) ? d
            : PartOf(Stepper(UI(parent), text, setText, add, step, width, valid, repeat, label));

        /// <summary>Stepper on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Stepper(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid, bool repeat, string label, out Headless.StepperModel model)
        {
            if (InHeadless(parent)) return StepperHeadless(parent, text, setText, add, step, width, valid, repeat, label, out model);
            if (SpecRenderers.Replaced("Stepper") && DrawnBy(parent, "Stepper", StepperArgs(text, setText, add, step, width, valid, repeat), label ?? LabelBefore(UI(parent)), out IPart d))
            {
                model = ModelOf<Headless.StepperModel>(d, "Stepper");
                return d;
            }
            return PartOf(Stepper(UI(parent), text, setText, add, step, width, valid, repeat, label, out model));
        }

        static SpecArgs StepperArgs(Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid, bool repeat) =>
            new SpecArgs { Text = ValueBinding.Of(text, setText), Add = add, Step = step, Width = width, Valid = valid, Repeat = repeat };

        /// <summary>Chip on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Chip(IPart parent, string text, Func<bool> get, Action<bool> set, Color? dot = null) =>
            // headless: a chip's toggle (its dot is its look)
            InHeadless(parent) ? SpecRecorders.Toggle(parent, "Chip", text, get, set, StyleParts.Chip)
            : SpecRenderers.Replaced("Chip") && DrawnBy(parent, "Chip", new SpecArgs { Bool = ValueBinding.Of(get, set), Dot = dot }, text, out IPart d, StyleParts.Chip) ? d
            : PartOf(Chip(UIOf(parent, "Chip"), text, get, set, dot));

        /// <summary>Badge on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Badge(IPart parent, string text, Tone tone) =>
            InHeadless(parent) ? BadgeHeadless(parent, text, tone)
            : SpecRenderers.Replaced(SpecKinds.Badge) && DrawnBy(parent, SpecKinds.Badge, new SpecArgs { FixedTone = tone }, text, out IPart d) ? d
            : PartOf(Badge(UI(parent), text, tone));

        /// <summary>StatusBar on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart StatusBar(IPart parent, Func<Tone> tone) =>
            InHeadless(parent) ? StatusBarHeadless(parent, tone)
            : SpecRenderers.Replaced(SpecKinds.Status) && DrawnBy(parent, SpecKinds.Status, new SpecArgs { Tone = tone }, null, out IPart d) ? d
            : PartOf(StatusBar(UI(parent), tone));

        /// <summary>Meter on a part: see the <see cref="UIObject"/> overload.</summary>
        public MeterHandle Meter(IPart parent, string label, Headless.GaugeModel model, string template = "000 % high") =>
            InHeadless(parent) ? MeterHeadless(parent, label, model, template) : Meter(UI(parent), label, model, template);

        /// <summary>ActionBar on a part: see the <see cref="UIObject"/> overload.</summary>
        public static ActionBarRow ActionBar(IPart parent) => InHeadless(parent) ? ActionBarHeadless(parent, null) : ActionBar(UI(parent));

        /// <summary>
        /// ActionBar on a part: see the <see cref="UIObject"/> overload. In a headless window the bar's buttons are parts only: add them
        /// with <see cref="ActionBarRow.DangerPart"/>, <see cref="ActionBarRow.NormalPart"/> and <see cref="ActionBarRow.PrimaryPart"/>.
        /// </summary>
        public static ActionBarRow ActionBar(IPart parent, KodeWindow window) => InHeadless(parent) ? ActionBarHeadless(parent, window) : ActionBar(UI(parent), window);

        /// <summary>UniformGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart UniformGrid(IPart parent, int columns, float spacing = 2) =>
            InHeadless(parent) ? UniformGridHeadless(parent, columns, spacing)
            : SpecRenderers.Replaced(SpecKinds.Grid) && DrawnBy(parent, SpecKinds.Grid, new SpecArgs { Columns = columns, Spacing = spacing }, null, out IPart d) ? d
            : PartOf(UniformGrid(UI(parent), columns, spacing));

        /// <summary>FlowWrap on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart FlowWrap(IPart parent, float spacing = 4) =>
            InHeadless(parent) ? FlowWrapHeadless(parent, spacing)
            : SpecRenderers.Replaced(SpecKinds.Flow) && DrawnBy(parent, SpecKinds.Flow, new SpecArgs { Spacing = spacing }, null, out IPart d) ? d
            : PartOf(FlowWrap(UI(parent), spacing));

        /// <summary>Compass on a part: see the <see cref="UIObject"/> overload.</summary>
        public static CompassGrid Compass(IPart parent, float cell = 0) => Compass(UIOf(parent, "Compass"), cell);

        /// <summary>Properties on a part: see the <see cref="UIObject"/> overload.</summary>
        public PropertyGrid Properties(IPart parent) =>
            InHeadless(parent) ? PropertiesHeadless(parent) : Properties(UI(parent));

        /// <summary>Tabs on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart[] Tabs(IPart parent, string[] titles, Func<int> get = null, Action<int> set = null, string label = null) => PartsOf(Tabs(UIOf(parent, "Tabs"), titles, get, set, label));

        /// <summary>Tabs on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart[] Tabs(IPart parent, string[] titles, Func<int> get, Action<int> set, out Headless.ChoiceModel model, string label = null) => PartsOf(Tabs(UIOf(parent, "Tabs"), titles, get, set, out model, label));

        /// <summary>Tabs on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart[] Tabs(IPart parent, string[] titles, Func<int> get, Action<int> set, out Headless.TabPanelModel tabs, out Headless.ChoiceModel model, string label = null) => PartsOf(Tabs(UIOf(parent, "Tabs"), titles, get, set, out tabs, out model, label));

        /// <summary>MasterDetail on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart MasterDetail(IPart parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group, Func<int> get, Action<int> set) => PartOf(MasterDetail(UIOf(parent, "MasterDetail"), listWidth, height, count, name, group, get, set));

        /// <summary>MasterDetail on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart MasterDetail(IPart parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group, Func<int> get, Action<int> set, out Headless.ChoiceModel model) => PartOf(MasterDetail(UIOf(parent, "MasterDetail"), listWidth, height, count, name, group, get, set, out model));

        /// <summary>MasterDetail on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart MasterDetail(IPart parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group, Func<int> get, Action<int> set, out Headless.ChoiceModel model, out Headless.SplitModel split, float minList = 80, float minDetail = 120, string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null) => PartOf(MasterDetail(UIOf(parent, "MasterDetail"), listWidth, height, count, name, group, get, set, out model, out split, minList, minDetail, id, load, save));

        // ---- KodeWindow.MenuWidgets.cs ----

        /// <summary>KbdChip on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart KbdChip(IPart parent, string text) => PartOf(KbdChip(UIOf(parent, "KbdChip"), text));

        /// <summary>Menubar on a part: see the <see cref="UIObject"/> overload.</summary>
        public MenubarView Menubar(IPart parent, out Headless.MenubarModel model, string label = null) => Menubar(UIOf(parent, "Menubar"), out model, label);

        /// <summary>SplitButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SplitButton(IPart parent, IEnumerable<MenuEntry> entries, out Headless.SplitButtonModel model, bool remembersLast = false, int defaultIndex = 0, string label = null) => PartOf(SplitButton(UIOf(parent, "SplitButton"), entries, out model, remembersLast, defaultIndex, label));

        // ---- KodeWindow.Numbers.cs ----

        /// <summary>RangeSlider on a part: see the <see cref="UIObject"/> overload.</summary>
        public RangeSliderView RangeSlider(IPart parent, Func<Headless.FloatRange> get, Action<Headless.FloatRange> set, float min, float max, float step = 0, float minGap = 0, string label = null, Headless.ScaleKind scale = Headless.ScaleKind.Linear, Func<bool> enabled = null) => RangeSlider(UIOf(parent, "RangeSlider"), get, set, min, max, step, minGap, label, scale, enabled);

        /// <summary>RangeSlider on a part: see the <see cref="UIObject"/> overload.</summary>
        public RangeSliderView RangeSlider(IPart parent, Func<Headless.FloatRange> get, Action<Headless.FloatRange> set, float min, float max, float step, float minGap, string label, Headless.ScaleKind scale, out Headless.RangeSliderModel model, Func<bool> enabled = null) => RangeSlider(UIOf(parent, "RangeSlider"), get, set, min, max, step, minGap, label, scale, out model, enabled);

        // ---- KodeWindow.Split.cs ----

        /// <summary>Split on a part: see the <see cref="UIObject"/> overload.</summary>
        public SplitView Split(IPart parent, int panels, bool horizontal, float height, string label = null, string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null, Func<bool> enabled = null) => Split(UIOf(parent, "Split"), panels, horizontal, height, label, id, load, save, enabled);

        /// <summary>Split on a part: see the <see cref="UIObject"/> overload.</summary>
        public SplitView Split(IPart parent, int panels, bool horizontal, float height, out Headless.SplitModel model, string label = null, string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null, Func<bool> enabled = null) => Split(UIOf(parent, "Split"), panels, horizontal, height, out model, label, id, load, save, enabled);

        // ---- KodeWindow.cs ----

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min = 0, float max = 1, string label = null) =>
            InHeadless(parent) ? SliderHeadless(parent, get, set, min, max, label)
            : SpecRenderers.Replaced("Slider") && DrawnBy(parent, "Slider", new SpecArgs { Float = ValueBinding.Of(get, set), Min = min, Max = max }, label ?? LabelBefore(UI(parent)), out IPart d, StyleParts.Slider) ? d
            : PartOf(Slider(UI(parent), get, set, min, max, label));

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, Headless.ScaleKind scale) =>
            InHeadless(parent) ? SliderHeadless(parent, get, set, min, max, label, scale)
            : SpecRenderers.Replaced("Slider") && DrawnBy(parent, "Slider", new SpecArgs { Float = ValueBinding.Of(get, set), Min = min, Max = max, Scale = scale }, label ?? LabelBefore(UI(parent)), out IPart d, StyleParts.Slider) ? d
            : PartOf(Slider(UI(parent), get, set, min, max, label, scale));

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, Headless.ScaleKind scale, out Headless.SliderModel model)
        {
            if (InHeadless(parent)) return SliderHeadless(parent, get, set, min, max, label, scale, out model);
            if (SpecRenderers.Replaced("Slider") && DrawnBy(parent, "Slider", new SpecArgs { Float = ValueBinding.Of(get, set), Min = min, Max = max, Scale = scale }, label ?? LabelBefore(UI(parent)), out IPart d, StyleParts.Slider))
            {
                model = ModelOf<Headless.SliderModel>(d, "Slider");
                return d;
            }
            return PartOf(Slider(UI(parent), get, set, min, max, label, scale, out model));
        }

        /// <summary>Panel on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Panel(IPart parent) =>
            InHeadless(parent) ? PanelHeadless(parent)
            : SpecRenderers.Replaced(SpecKinds.Panel) && DrawnBy(parent, SpecKinds.Panel, new SpecArgs(), null, out IPart d) ? d
            : PartOf(Panel(UI(parent)));

        /// <summary>ScrollList on a part: see the <see cref="UIObject"/> overload.</summary>
        public static ScrollView ScrollList(IPart parent, float height, out Layout content, int spacing = 0, bool fitWidth = false) => ScrollList(UIOf(parent, "ScrollList"), height, out content, spacing, fitWidth);

        /// <summary>ListBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListBox(IPart parent) =>
            InHeadless(parent) ? ListBoxHeadless(parent)
            : SpecRenderers.Replaced(SpecKinds.Column) && DrawnBy(parent, SpecKinds.Column, new SpecArgs(), null, out IPart d) ? d
            : PartOf(ListBox(UI(parent)));

        /// <summary>ListRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListRow(IPart parent, string text, Action onClick) =>
            SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = onClick }, text, out IPart d, StyleParts.ListRow) ? d
            : PartOf(ListRow(UIOf(parent, "ListRow"), text, onClick));

        /// <summary>ListRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListRow(IPart parent, string text, Action onClick, out Headless.ButtonModel model)
        {
            if (SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = onClick }, text, out IPart d, StyleParts.ListRow))
            {
                model = ModelOf<Headless.ButtonModel>(d, SpecKinds.Button);
                return d;
            }
            return PartOf(ListRow(UIOf(parent, "ListRow"), text, onClick, out model));
        }

        /// <summary>HeaderButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart HeaderButton(IPart parent, string text, Action onClick) =>
            SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = onClick }, text, out IPart d, StyleParts.HeaderButton) ? d
            : PartOf(HeaderButton(UIOf(parent, "HeaderButton"), text, onClick));

        /// <summary>LazyPanel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart LazyPanel(IPart parent, Func<bool> visible, Action<Layout> build) => PartOf(LazyPanel(UIOf(parent, "LazyPanel"), visible, build));

        /// <summary>Section on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Section(IPart parent, string title, bool open, Action<Layout> build, string key = null) => PartOf(Section(UIOf(parent, "Section"), title, open, build, key));

        /// <summary>Section on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Section(IPart parent, string title, bool open, Action<Layout> build, string key, Func<string> summary) => PartOf(Section(UIOf(parent, "Section"), title, open, build, key, summary));

        /// <summary>Section on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Section(IPart parent, string title, bool open = true, string key = null) =>
            InHeadless(parent) ? SectionHeadless(parent, title, open, key)
            : SpecRenderers.Replaced(SpecKinds.Section) && DrawnBy(parent, SpecKinds.Section, new SpecArgs { Open = open, Key = key }, title, out IPart d, StyleParts.FoldHeader) ? d
            : PartOf(Section(UI(parent), title, open, key));

        /// <summary>Paragraph on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Paragraph(IPart parent, string text) =>
            InHeadless(parent) ? ParagraphHeadless(parent, text)
            : SpecRenderers.Replaced(SpecKinds.Paragraph) && DrawnBy(parent, SpecKinds.Paragraph, new SpecArgs(), text, out IPart d) ? d
            : PartOf(Paragraph(UI(parent), text));

        /// <summary>Row on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Row(IPart parent) =>
            InHeadless(parent) ? RowHeadless(parent)
            : SpecRenderers.Replaced(SpecKinds.Row) && DrawnBy(parent, SpecKinds.Row, new SpecArgs(), null, out IPart d) ? d
            : PartOf(Row(UI(parent)));

        /// <summary>Box on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Box(IPart parent) =>
            InHeadless(parent) ? BoxHeadless(parent)
            : SpecRenderers.Replaced(SpecKinds.Box) && DrawnBy(parent, SpecKinds.Box, new SpecArgs(), null, out IPart d) ? d
            : PartOf(Box(UI(parent)));

        /// <summary>FlexibleSpace on a part: see the <see cref="UIObject"/> overload.</summary>
        public static void FlexibleSpace(IPart parent)
        {
            if (InHeadless(parent)) FlexibleSpaceHeadless(parent);
            else if (!(SpecRenderers.Replaced(SpecKinds.Space) && DrawnBy(parent, SpecKinds.Space, new SpecArgs(), null, out _))) FlexibleSpace(UI(parent));
        }

        /// <summary>Space on a part: see the <see cref="UIObject"/> overload.</summary>
        public static void Space(IPart parent, float w)
        {
            if (InHeadless(parent)) SpaceHeadless(parent, w);
            else if (!(SpecRenderers.Replaced(SpecKinds.Space) && DrawnBy(parent, SpecKinds.Space, new SpecArgs { Width = w }, null, out _))) Space(UI(parent), w);
        }

        /// <summary>Label on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Label(IPart parent, string text, bool flexible = false) =>
            InHeadless(parent) ? LabelHeadless(parent, text, flexible)
            : SpecRenderers.Replaced(SpecKinds.Label) && DrawnBy(parent, SpecKinds.Label, new SpecArgs { Flexible = flexible }, text, out IPart d) ? d
            : PartOf(Label(UI(parent), text, flexible));

        /// <summary>LiveLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart LiveLabel(IPart parent, string template, bool flexible) =>
            InHeadless(parent) ? LiveLabelHeadless(parent, template, flexible) : PartOf(LiveLabel(UI(parent), template, flexible));

        /// <summary>BoundLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart BoundLabel(IPart parent, string template, Func<string> value, bool flexible = false) =>
            InHeadless(parent) ? BoundLabelHeadless(parent, template, value, flexible)
            : SpecRenderers.Replaced(SpecKinds.Readout) && DrawnBy(parent, SpecKinds.Readout, new SpecArgs { Flexible = flexible }, template, out IPart d, value: value) ? d
            : PartOf(BoundLabel(UI(parent), template, value, flexible));

        /// <summary>BoundLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart BoundLabel(IPart parent, Func<string> value, bool flexible = false) =>
            InHeadless(parent) ? BoundLabelHeadless(parent, value, flexible)
            : SpecRenderers.Replaced(SpecKinds.Readout) && DrawnBy(parent, SpecKinds.Readout, new SpecArgs { Flexible = flexible }, null, out IPart d, value: value) ? d
            : PartOf(BoundLabel(UI(parent), value, flexible));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, bool flexible = false) =>
            InHeadless(parent) ? ButtonHeadless(parent, text, onClick, flexible)
            : SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = onClick, Flexible = flexible }, text, out IPart d, StyleParts.Button) ? d
            : PartOf(Button(UI(parent), text, onClick, flexible));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, bool flexible, out Headless.ButtonModel model)
        {
            if (InHeadless(parent)) return ButtonHeadless(parent, text, onClick, flexible, out model);
            if (SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = onClick, Flexible = flexible }, text, out IPart d, StyleParts.Button))
            {
                model = ModelOf<Headless.ButtonModel>(d, SpecKinds.Button);
                return d;
            }
            return PartOf(Button(UI(parent), text, onClick, flexible, out model));
        }

        /// <summary>IconButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart IconButton(IPart parent, Sprite icon, Action onClick) =>
            SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = onClick, Icon = icon }, null, out IPart d, StyleParts.Button) ? d
            : PartOf(IconButton(UIOf(parent, "IconButton"), icon, onClick));

        /// <summary>RepeatButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart RepeatButton(IPart parent, string text, Action action) =>
            SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = action, Repeat = true }, text, out IPart d, StyleParts.Button) ? d
            : PartOf(RepeatButton(UIOf(parent, "RepeatButton"), text, action));

        /// <summary>RepeatButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart RepeatButton(IPart parent, string text, Action action, out Headless.ButtonModel model)
        {
            if (SpecRenderers.Replaced(SpecKinds.Button) && DrawnBy(parent, SpecKinds.Button, new SpecArgs { Click = action, Repeat = true }, text, out IPart d, StyleParts.Button))
            {
                model = ModelOf<Headless.ButtonModel>(d, SpecKinds.Button);
                return d;
            }
            return PartOf(RepeatButton(UIOf(parent, "RepeatButton"), text, action, out model));
        }

        /// <summary>Toggle on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Toggle(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            InHeadless(parent) ? ToggleHeadless(parent, text, get, set, tone)
            : SpecRenderers.Replaced("Switch") && DrawnBy(parent, "Switch", new SpecArgs { Bool = ValueBinding.Of(get, set), Row = true, Tone = tone }, text, out IPart d, StyleParts.Switch) ? d
            : PartOf(Toggle(UI(parent), text, get, set, tone));

        /// <summary>CheckBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart CheckBox(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            InHeadless(parent) ? CheckBoxHeadless(parent, text, get, set, tone)
            : SpecRenderers.Replaced("CheckBox") && DrawnBy(parent, "CheckBox", new SpecArgs { Bool = ValueBinding.Of(get, set), Tone = tone, Name = CheckName(parent, text, null) }, text, out IPart d, StyleParts.CheckBox) ? d
            : PartOf(CheckBox(UI(parent), text, get, set, tone));

        /// <summary>Toggle on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Toggle(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null) =>
            InHeadless(parent) ? ToggleHeadless(parent, text, get, set, green)
            : SpecRenderers.Replaced("Switch") && DrawnBy(parent, "Switch", new SpecArgs { Bool = ValueBinding.Of(get, set), Row = true, Green = green }, text, out IPart d, StyleParts.Switch) ? d
            : PartOf(Toggle(UI(parent), text, get, set, green));

        /// <summary>CheckBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart CheckBox(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null, string name = null) =>
            InHeadless(parent) ? CheckBoxHeadless(parent, text, get, set, green, name)
            : SpecRenderers.Replaced("CheckBox") && DrawnBy(parent, "CheckBox", new SpecArgs { Bool = ValueBinding.Of(get, set), Green = green, Name = CheckName(parent, text, name) }, text, out IPart d, StyleParts.CheckBox) ? d
            : PartOf(CheckBox(UI(parent), text, get, set, green, name));

        /// <summary>SelectBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SelectBox(IPart parent, Func<bool> get, Action<bool> set, string name, string text = null) =>
            SpecRenderers.Replaced("CheckBox") && DrawnBy(parent, "CheckBox", new SpecArgs { Bool = ValueBinding.Of(get, set), Name = CheckName(parent, text, name), Select = true }, text, out IPart d, StyleParts.CheckBox) ? d
            : PartOf(SelectBox(UIOf(parent, "SelectBox"), get, set, name, text));

        // a check box's name when it has no text: the one given, or the label right before it (as its factory names it)
        static string CheckName(IPart parent, string text, string name) => string.IsNullOrEmpty(text) ? name ?? LabelBefore(UI(parent)) : name;

        /// <summary>ArrowSelector on a part: see the <see cref="UIObject"/> overload.</summary>
        public void ArrowSelector(IPart parent, Func<int> get, Action<int> set, int count, Func<string> label, string name = null)
        {
            if (!(SpecRenderers.Replaced("ArrowSelector") && DrawnBy(parent, "ArrowSelector", new SpecArgs { Int = ValueBinding.Of(get, set), Count = count, Shown = label, Name = name ?? LabelBefore(UI(parent)) }, null, out _)))
                ArrowSelector(UIOf(parent, "ArrowSelector"), get, set, count, label, name);
        }

        /// <summary>ArrowSelector on a part: see the <see cref="UIObject"/> overload.</summary>
        public void ArrowSelector(IPart parent, Func<int> get, Action<int> set, Func<int> count, Func<string> label, string name = null)
        {
            if (!(SpecRenderers.Replaced("ArrowSelector") && DrawnBy(parent, "ArrowSelector", new SpecArgs { Int = ValueBinding.Of(get, set), CountOf = count ?? throw new ArgumentNullException(nameof(count)), Shown = label, Name = name ?? LabelBefore(UI(parent)) }, null, out _)))
                ArrowSelector(UIOf(parent, "ArrowSelector"), get, set, count, label, name);
        }

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public void SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, int padding = 0, string label = null)
        {
            if (!(SpecRenderers.Replaced("SelectionGrid") && DrawnBy(parent, "SelectionGrid", new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Padding = padding }, label ?? LabelBefore(UI(parent)), out _)))
                SelectionGrid(UIOf(parent, "SelectionGrid"), items, get, set, padding, label);
        }

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public void SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, out Headless.ChoiceModel model, int padding = 0, string label = null)
        {
            if (SpecRenderers.Replaced("SelectionGrid") && DrawnBy(parent, "SelectionGrid", new SpecArgs { Items = items, Int = ValueBinding.Of(get, set), Padding = padding }, label ?? LabelBefore(UI(parent)), out IPart d))
            {
                model = ModelOf<Headless.ChoiceModel>(d, "SelectionGrid");
                return;
            }
            SelectionGrid(UIOf(parent, "SelectionGrid"), items, get, set, out model, padding, label);
        }

        // ---- NodeCanvas.cs ----

        /// <summary>NodeCanvas on a part: see the <see cref="UIObject"/> overload.</summary>
        public NodeCanvasView NodeCanvas(IPart parent, float height, IReadOnlyList<CanvasNode> nodes, IReadOnlyList<CanvasLink> links, Action<CanvasNode, float, float, ChangeSource> move, Func<CanvasPort, CanvasPort, bool> canConnect, Action<CanvasPort, CanvasPort, ChangeSource> connect, Action<CanvasSelection, string, ChangeSource> remove, out CanvasModel model, string label = null, Func<bool> enabled = null) => NodeCanvas(UIOf(parent, "NodeCanvas"), height, nodes, links, move, canConnect, connect, remove, out model, label, enabled);

        /// <summary>NodeCanvas on a part: see the <see cref="UIObject"/> overload.</summary>
        public NodeCanvasView NodeCanvas(IPart parent, float height, CanvasModel model) => NodeCanvas(UIOf(parent, "NodeCanvas"), height, model);

    }
}
