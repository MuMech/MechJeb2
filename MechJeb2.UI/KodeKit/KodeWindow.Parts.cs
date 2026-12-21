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
        public IPart ToggleGroup(IPart parent, string[] items, out Headless.ToggleGroupModel model, bool multiple = false, bool deselectable = false, ToggleGroupStyle style = ToggleGroupStyle.Joined, int columns = 0, bool loop = false, string label = null) => PartOf(ToggleGroup(UIOf(parent, "ToggleGroup"), items, out model, multiple, deselectable, style, columns, loop, label));

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, int columns, out Headless.ChoiceModel model, int padding = 0, string label = null) => PartOf(SelectionGrid(UIOf(parent, "SelectionGrid"), items, get, set, columns, out model, padding, label));

        // ---- KodeWindow.Feedback.cs ----

        /// <summary>Spinner on a part: see the <see cref="UIObject"/> overload.</summary>
        public static SpinnerView Spinner(IPart parent) => Spinner(UIOf(parent, "Spinner"));

        /// <summary>Pips on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Pips(IPart parent, Headless.PipsModel model) => PartOf(Pips(UIOf(parent, "Pips"), model));

        /// <summary>Pips on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Pips(IPart parent, Func<double> value, int count, out Headless.PipsModel model, bool halves = false, string label = null) => PartOf(Pips(UIOf(parent, "Pips"), value, count, out model, halves, label));

        // ---- KodeWindow.Forms.cs ----

        /// <summary>Form on a part: see the <see cref="UIObject"/> overload.</summary>
        public FormView Form(IPart parent, out Headless.FormModel model, string label = null) => Form(UIOf(parent, "Form"), out model, label);

        // ---- KodeWindow.Layouts.cs ----

        /// <summary>Header on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Header(IPart parent, string text, bool always = false) =>
            InHeadless(parent) ? HeaderHeadless(parent, text, always) : PartOf(Header(UI(parent), text, always));

        /// <summary>Rule on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Rule(IPart parent) =>
            InHeadless(parent) ? RuleHeadless(parent) : PartOf(Rule(UI(parent)));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, ButtonRole role, bool flexible = false) =>
            InHeadless(parent) ? ButtonHeadless(parent, text, onClick, role, flexible) : PartOf(Button(UI(parent), text, onClick, role, flexible));

        /// <summary>Switch on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Switch(IPart parent, Func<bool> get, Action<bool> set, string label = null) =>
            InHeadless(parent) ? SwitchHeadless(parent, get, set, label) : PartOf(Switch(UI(parent), get, set, label));

        /// <summary>Switch3 on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Switch3(IPart parent, string[] names, Func<int> get, Action<int> set, string label = null) => PartOf(Switch3(UIOf(parent, "Switch3"), names, get, set, label));

        /// <summary>SwitchRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SwitchRow(IPart parent, string text, Func<bool> get, Action<bool> set) =>
            InHeadless(parent) ? SwitchRowHeadless(parent, text, get, set) : PartOf(SwitchRow(UI(parent), text, get, set));

        /// <summary>Group on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Group(IPart parent, string title, bool open = true) =>
            InHeadless(parent) ? GroupHeadless(parent, title, open) : PartOf(Group(UI(parent), title, open));

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style = ChoiceStyle.Joined, string label = null) =>
            InHeadless(parent) ? SegmentedHeadless(parent, items, get, set, style, label) : PartOf(Segmented(UI(parent), items, get, set, style, label));

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, out Headless.ChoiceModel model, string label = null) =>
            InHeadless(parent) ? SegmentedHeadless(parent, items, get, set, style, out model, label) : PartOf(Segmented(UI(parent), items, get, set, style, out model, label));

        /// <summary>Segmented on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Segmented(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, Func<int, bool> attention, string label = null) =>
            InHeadless(parent) ? SegmentedHeadless(parent, items, get, set, style, attention, label) : PartOf(Segmented(UI(parent), items, get, set, style, attention, label));

        /// <summary>Stepper on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Stepper(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid = null, bool repeat = false, string label = null) =>
            InHeadless(parent) ? StepperHeadless(parent, text, setText, add, step, width, valid, repeat, label) : PartOf(Stepper(UI(parent), text, setText, add, step, width, valid, repeat, label));

        /// <summary>Stepper on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Stepper(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid, bool repeat, string label, out Headless.StepperModel model) =>
            InHeadless(parent) ? StepperHeadless(parent, text, setText, add, step, width, valid, repeat, label, out model) : PartOf(Stepper(UI(parent), text, setText, add, step, width, valid, repeat, label, out model));

        /// <summary>Chip on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Chip(IPart parent, string text, Func<bool> get, Action<bool> set, Color? dot = null) => PartOf(Chip(UIOf(parent, "Chip"), text, get, set, dot));

        /// <summary>Badge on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Badge(IPart parent, string text, Tone tone) =>
            InHeadless(parent) ? BadgeHeadless(parent, text, tone) : PartOf(Badge(UI(parent), text, tone));

        /// <summary>StatusBar on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart StatusBar(IPart parent, Func<Tone> tone) =>
            InHeadless(parent) ? StatusBarHeadless(parent, tone) : PartOf(StatusBar(UI(parent), tone));

        /// <summary>Meter on a part: see the <see cref="UIObject"/> overload.</summary>
        public MeterHandle Meter(IPart parent, string label, Headless.GaugeModel model, string template = "000 % high") =>
            InHeadless(parent) ? MeterHeadless(parent, label, model, template) : Meter(UI(parent), label, model, template);

        /// <summary>ActionBar on a part: see the <see cref="UIObject"/> overload.</summary>
        public static ActionBarRow ActionBar(IPart parent) => ActionBar(UIOf(parent, "ActionBar"));

        /// <summary>ActionBar on a part: see the <see cref="UIObject"/> overload.</summary>
        public static ActionBarRow ActionBar(IPart parent, KodeWindow window) => ActionBar(UIOf(parent, "ActionBar"), window);

        /// <summary>UniformGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart UniformGrid(IPart parent, int columns, float spacing = 2) =>
            InHeadless(parent) ? UniformGridHeadless(parent, columns, spacing) : PartOf(UniformGrid(UI(parent), columns, spacing));

        /// <summary>FlowWrap on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart FlowWrap(IPart parent, float spacing = 4) =>
            InHeadless(parent) ? FlowWrapHeadless(parent, spacing) : PartOf(FlowWrap(UI(parent), spacing));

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
            InHeadless(parent) ? SliderHeadless(parent, get, set, min, max, label) : PartOf(Slider(UI(parent), get, set, min, max, label));

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, Headless.ScaleKind scale) =>
            InHeadless(parent) ? SliderHeadless(parent, get, set, min, max, label, scale) : PartOf(Slider(UI(parent), get, set, min, max, label, scale));

        /// <summary>Slider on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Slider(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, Headless.ScaleKind scale, out Headless.SliderModel model) =>
            InHeadless(parent) ? SliderHeadless(parent, get, set, min, max, label, scale, out model) : PartOf(Slider(UI(parent), get, set, min, max, label, scale, out model));

        /// <summary>Panel on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Panel(IPart parent) =>
            InHeadless(parent) ? PanelHeadless(parent) : PartOf(Panel(UI(parent)));

        /// <summary>ScrollList on a part: see the <see cref="UIObject"/> overload.</summary>
        public static ScrollView ScrollList(IPart parent, float height, out Layout content, int spacing = 0, bool fitWidth = false) => ScrollList(UIOf(parent, "ScrollList"), height, out content, spacing, fitWidth);

        /// <summary>ListBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListBox(IPart parent) =>
            InHeadless(parent) ? ListBoxHeadless(parent) : PartOf(ListBox(UI(parent)));

        /// <summary>ListRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListRow(IPart parent, string text, Action onClick) => PartOf(ListRow(UIOf(parent, "ListRow"), text, onClick));

        /// <summary>ListRow on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart ListRow(IPart parent, string text, Action onClick, out Headless.ButtonModel model) => PartOf(ListRow(UIOf(parent, "ListRow"), text, onClick, out model));

        /// <summary>HeaderButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart HeaderButton(IPart parent, string text, Action onClick) => PartOf(HeaderButton(UIOf(parent, "HeaderButton"), text, onClick));

        /// <summary>LazyPanel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart LazyPanel(IPart parent, Func<bool> visible, Action<Layout> build) => PartOf(LazyPanel(UIOf(parent, "LazyPanel"), visible, build));

        /// <summary>Section on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Section(IPart parent, string title, bool open, Action<Layout> build, string key = null) => PartOf(Section(UIOf(parent, "Section"), title, open, build, key));

        /// <summary>Section on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Section(IPart parent, string title, bool open, Action<Layout> build, string key, Func<string> summary) => PartOf(Section(UIOf(parent, "Section"), title, open, build, key, summary));

        /// <summary>Section on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Section(IPart parent, string title, bool open = true, string key = null) =>
            InHeadless(parent) ? SectionHeadless(parent, title, open, key) : PartOf(Section(UI(parent), title, open, key));

        /// <summary>Paragraph on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Paragraph(IPart parent, string text) =>
            InHeadless(parent) ? ParagraphHeadless(parent, text) : PartOf(Paragraph(UI(parent), text));

        /// <summary>Row on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Row(IPart parent) =>
            InHeadless(parent) ? RowHeadless(parent) : PartOf(Row(UI(parent)));

        /// <summary>Box on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Box(IPart parent) =>
            InHeadless(parent) ? BoxHeadless(parent) : PartOf(Box(UI(parent)));

        /// <summary>FlexibleSpace on a part: see the <see cref="UIObject"/> overload.</summary>
        public static void FlexibleSpace(IPart parent)
        {
            if (InHeadless(parent)) FlexibleSpaceHeadless(parent);
            else FlexibleSpace(UI(parent));
        }

        /// <summary>Space on a part: see the <see cref="UIObject"/> overload.</summary>
        public static void Space(IPart parent, float w)
        {
            if (InHeadless(parent)) SpaceHeadless(parent, w);
            else Space(UI(parent), w);
        }

        /// <summary>Label on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Label(IPart parent, string text, bool flexible = false) =>
            InHeadless(parent) ? LabelHeadless(parent, text, flexible) : PartOf(Label(UI(parent), text, flexible));

        /// <summary>LiveLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart LiveLabel(IPart parent, string template, bool flexible) =>
            InHeadless(parent) ? LiveLabelHeadless(parent, template, flexible) : PartOf(LiveLabel(UI(parent), template, flexible));

        /// <summary>BoundLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart BoundLabel(IPart parent, string template, Func<string> value, bool flexible = false) =>
            InHeadless(parent) ? BoundLabelHeadless(parent, template, value, flexible) : PartOf(BoundLabel(UI(parent), template, value, flexible));

        /// <summary>BoundLabel on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart BoundLabel(IPart parent, Func<string> value, bool flexible = false) =>
            InHeadless(parent) ? BoundLabelHeadless(parent, value, flexible) : PartOf(BoundLabel(UI(parent), value, flexible));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, bool flexible = false) =>
            InHeadless(parent) ? ButtonHeadless(parent, text, onClick, flexible) : PartOf(Button(UI(parent), text, onClick, flexible));

        /// <summary>Button on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart Button(IPart parent, string text, Action onClick, bool flexible, out Headless.ButtonModel model) =>
            InHeadless(parent) ? ButtonHeadless(parent, text, onClick, flexible, out model) : PartOf(Button(UI(parent), text, onClick, flexible, out model));

        /// <summary>IconButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart IconButton(IPart parent, Sprite icon, Action onClick) => PartOf(IconButton(UIOf(parent, "IconButton"), icon, onClick));

        /// <summary>RepeatButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart RepeatButton(IPart parent, string text, Action action) => PartOf(RepeatButton(UIOf(parent, "RepeatButton"), text, action));

        /// <summary>RepeatButton on a part: see the <see cref="UIObject"/> overload.</summary>
        public static IPart RepeatButton(IPart parent, string text, Action action, out Headless.ButtonModel model) => PartOf(RepeatButton(UIOf(parent, "RepeatButton"), text, action, out model));

        /// <summary>Toggle on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Toggle(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            InHeadless(parent) ? ToggleHeadless(parent, text, get, set, tone) : PartOf(Toggle(UI(parent), text, get, set, tone));

        /// <summary>CheckBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart CheckBox(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            InHeadless(parent) ? CheckBoxHeadless(parent, text, get, set, tone) : PartOf(CheckBox(UI(parent), text, get, set, tone));

        /// <summary>Toggle on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart Toggle(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null) =>
            InHeadless(parent) ? ToggleHeadless(parent, text, get, set, green) : PartOf(Toggle(UI(parent), text, get, set, green));

        /// <summary>CheckBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart CheckBox(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null, string name = null) =>
            InHeadless(parent) ? CheckBoxHeadless(parent, text, get, set, green, name) : PartOf(CheckBox(UI(parent), text, get, set, green, name));

        /// <summary>SelectBox on a part: see the <see cref="UIObject"/> overload.</summary>
        public IPart SelectBox(IPart parent, Func<bool> get, Action<bool> set, string name, string text = null) => PartOf(SelectBox(UIOf(parent, "SelectBox"), get, set, name, text));

        /// <summary>ArrowSelector on a part: see the <see cref="UIObject"/> overload.</summary>
        public void ArrowSelector(IPart parent, Func<int> get, Action<int> set, int count, Func<string> label, string name = null) => ArrowSelector(UIOf(parent, "ArrowSelector"), get, set, count, label, name);

        /// <summary>ArrowSelector on a part: see the <see cref="UIObject"/> overload.</summary>
        public void ArrowSelector(IPart parent, Func<int> get, Action<int> set, Func<int> count, Func<string> label, string name = null) => ArrowSelector(UIOf(parent, "ArrowSelector"), get, set, count, label, name);

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public void SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, int padding = 0, string label = null) => SelectionGrid(UIOf(parent, "SelectionGrid"), items, get, set, padding, label);

        /// <summary>SelectionGrid on a part: see the <see cref="UIObject"/> overload.</summary>
        public void SelectionGrid(IPart parent, string[] items, Func<int> get, Action<int> set, out Headless.ChoiceModel model, int padding = 0, string label = null) => SelectionGrid(UIOf(parent, "SelectionGrid"), items, get, set, out model, padding, label);

        // ---- NodeCanvas.cs ----

        /// <summary>NodeCanvas on a part: see the <see cref="UIObject"/> overload.</summary>
        public NodeCanvasView NodeCanvas(IPart parent, float height, IReadOnlyList<CanvasNode> nodes, IReadOnlyList<CanvasLink> links, Action<CanvasNode, float, float, ChangeSource> move, Func<CanvasPort, CanvasPort, bool> canConnect, Action<CanvasPort, CanvasPort, ChangeSource> connect, Action<CanvasSelection, string, ChangeSource> remove, out CanvasModel model, string label = null, Func<bool> enabled = null) => NodeCanvas(UIOf(parent, "NodeCanvas"), height, nodes, links, move, canConnect, connect, remove, out model, label, enabled);

        /// <summary>NodeCanvas on a part: see the <see cref="UIObject"/> overload.</summary>
        public NodeCanvasView NodeCanvas(IPart parent, float height, CanvasModel model) => NodeCanvas(UIOf(parent, "NodeCanvas"), height, model);

    }
}
