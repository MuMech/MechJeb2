/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>ui-sdk's pattern checks (labels, roles, one item on, keys handled) on every model of the headless folder.</summary>
    public class PatternChecksTests
    {
        private static ChoiceModel Choice(int count, int value, string label = "Mode", bool itemLabels = true)
        {
            int v = value;
            return new ChoiceModel(count, () => v, i => v = i)
            {
                Label      = label,
                ItemLabels = itemLabels ? Enumerable.Range(0, count).Select(i => "item " + i).ToArray() : null
            };
        }

        // an arrow selector's choice: its entries counted by a function
        private static ChoiceModel Stepped(int count, int value)
        {
            int v = value;
            // built as the arrow selector builds it: no entry texts, the number names each
            return new ChoiceModel(() => count, () => v, (i, s) => v = i) { Label = "Node", ItemLabel = i => "#" + i };
        }

        private static StepperModel Stepper(string label, bool valid = true) =>
            new StepperModel(() => "1", _ => { }, _ => { }, () => 1, () => valid) { Label = label };

        // a stepper with its scrub area, scrubbed now
        private static StepperModel ScrubbedStepper()
        {
            StepperModel s = Stepper("Altitude");
            s.Scrub = true;
            s.BeginScrub();
            return s;
        }

        // a range slider with its low thumb idle and, after the first sample, its high thumb dragged
        private static RangeSliderModel RangeSlider(bool dragging)
        {
            var m = new RangeSliderModel(() => new FloatRange(20, 60), (v, s) => { }, 0, 100, 0, 5) { Label = "Altitude" };
            if (dragging) m.BeginDrag(1);
            return m;
        }

        // a breadcrumb over a path of two, or of six (folded), the fold's menu open
        private static BreadcrumbModel Crumbs(bool folded)
        {
            var m = new BreadcrumbModel(4) { Label = "Folder" };
            m.SetPath(folded ? new[] { "a", "b", "c", "d", "e", "f" } : new[] { "a", "b" });
            if (folded) m.SetMoreOpen(true);
            return m;
        }

        // a picker over a small disk: just opened, then with a folder open and a file selected
        private static FilePickerModel Picker(bool chosen)
        {
            IEnumerable<FileEntry> List(string folder) =>
                folder == "ships" ? new[] { new FileEntry("VAB", true), new FileEntry("a.craft", false) } : new[] { new FileEntry("b.craft", false) };
            var m = new FilePickerModel("ships", List, ".craft") { Label = "Choose a file" };
            if (!chosen) return m;
            m.Tree.Open("ships/VAB", ChangeSource.Pointer);
            m.Select("ships/VAB/b.craft", ChangeSource.Pointer);
            return m;
        }

        // a canvas of two nodes with a port each and a link between them; busy: the second node selected, a link pending from the first
        private static CanvasModel Canvas(bool busy)
        {
            var a = new CanvasNode { Id = "a", Label = "Throttle", X = 0, Y = 0, Width = 100, Height = 50 };
            a.Ports.Add(new CanvasPort { Id = "a.out", Label = "Throttle out", Output = true, X = 100, Y = 25 });
            var b = new CanvasNode { Id = "b", Label = "Engine", X = 200, Y = 0, Width = 100, Height = 50 };
            b.Ports.Add(new CanvasPort { Id = "b.in", Label = "Engine in", Output = false, X = 0, Y = 25 });
            b.Ports.Add(new CanvasPort { Id = "b.out", Label = "Engine out", Output = true, X = 100, Y = 25 });
            var links = new List<CanvasLink> { new CanvasLink { Id = "ab", From = "a.out", To = "b.in" } };
            var m = new CanvasModel(new List<CanvasNode> { a, b }, links, (n, x, y, s) => { }) { Label = "Graph" };
            m.SetView(400, 300);
            if (!busy) return m;
            m.SelectNode(1, ChangeSource.Pointer);
            m.BeginLink(m.FindPort("b.out"));
            return m;
        }

        // a split of three panels in a row; busy: the first one collapsed and the second handle held
        private static SplitModel Split(bool busy)
        {
            var m = new SplitModel(3, true) { Label = "Panels" }.Limit(0, 40, float.PositiveInfinity, true);
            m.SetExtent(312, 6);
            if (busy)
            {
                m.ToggleCollapse(0, ChangeSource.Pointer);
                m.BeginDrag(1);
            }
            return m;
        }

        // a table sorted descending by its first column, whose headers can be resized; its last column has no header and no name
        private static TableModel SortedTable()
        {
            var t = new TableModel(() => 2, (int r, int k, CharBuffer b, ref string u) => b.AppendInt(r * 10 + k)) { Label = "Stage stats" }
                .WithHighlight(() => 1).WithResizableColumns();
            t.AddColumn(0, "Stage").SortWith((a, b) => a.CompareTo(b));
            t.AddColumn(1, "ΔV", TableWidthRule.Content, 0, " m/s");
            t.AddColumn(2, "");
            t.Sync();
            t.SortBy(0, ChangeSource.Pointer);
            t.SortBy(0, ChangeSource.Pointer);
            return t;
        }

        private static ComboModel Combo(bool open, bool filterable = false, bool grouped = false)
        {
            int v = 1;
            var c = new ComboModel(() => v, (i, s) => v = i) { Label = "Body", Filterable = filterable };
            if (grouped) c.Group = i => i < 2 ? "Planets" : "Moons";
            c.SetItems(new[] { "Kerbin", "Duna", "Mun", "Minmus" });
            if (open) c.Open();
            return c;
        }

        // drawn as an arrow selector: the bridge's next and previous
        private static ComboModel ArrowCombo()
        {
            ComboModel c = Combo(false);
            c.Arrows = true;
            return c;
        }

        // the choices group's extras: chips, a status row, a toggle group
        private static ComboModel MultiCombo()
        {
            var c = new ComboModel(() => 0, (i, s) => { }) { Label = "Bodies", MultiSelect = true, Filterable = true };
            c.SetItems(new[] { "Kerbin", "Duna", "Mun", "Minmus" });
            c.ToggleItem(1, ChangeSource.Program);
            c.ToggleItem(3, ChangeSource.Program);
            c.Open();
            return c;
        }

        private static ComboModel FreeCombo()
        {
            string text = "Kerb";
            var c = new ComboModel(() => -1, (i, s) => { }) { Label = "Body", FreeText = true };
            c.UseText(() => text, (t, s) => text = t);
            c.SetItems(new[] { "Kerbin", "Duna", "Mun", "Minmus" });
            c.Open();
            return c;
        }

        private static ComboModel LoadingCombo()
        {
            var c = new ComboModel(() => 0, (i, s) => { }) { Label = "Bodies", State = ListState.Loading };
            c.SetItems(new[] { "Kerbin", "Duna" });
            c.Open();
            return c;
        }

        private static ToggleGroupModel ToggleGroup(bool multiple, int columns = 0, bool none = false)
        {
            var m = new ToggleGroupModel(4) { Label = "Filters", Multiple = multiple, Columns = columns, ItemLabels = new[] { "Orbit", "Surface", "Target", "Maneuver" } };
            if (none) return m;
            m.Toggle(1, ChangeSource.Program);
            if (multiple) m.Toggle(3, ChangeSource.Program);
            return m;
        }

        private static InlineEditModel Inline(bool editing, bool valid = true)
        {
            string value = "100";
            var m = new InlineEditModel(() => value, (s, src) => value = s, s => valid) { Label = "Altitude" };
            if (editing) m.Begin();
            return m;
        }

        private static RangeModel Range(bool withRange)
        {
            var r = new RangeModel(new ViewportModel(0, 100)) { Label = "Altitude" };
            if (withRange) r.Select(10, 20, ChangeSource.Pointer);
            r.AddPoint(50, ChangeSource.Pointer);
            return r;
        }

        private static TimelineModel Timeline()
        {
            var t = new TimelineModel(new ViewportModel(0, 100)) { Label = "Events", LaneCount = 2 };
            t.Set(1, 0, 10, 0, 0, "Burn 1");
            t.Set(2, 20, double.NaN, 1, 0, "Staging");
            t.SelectId(2, ChangeSource.Pointer);
            return t;
        }

        // 0: open, one leaf checked; 1: closed, all its leaves checked; 2: open, a search showing one leaf
        private static TreeCollection<string> Tree(int state = 0)
        {
            var t = new TreeCollection<string> { Label = "Items" };
            t.AddBranch("orbit", "Orbit");
            t.Add("orbit/ap", "Apoapsis", "ap", "orbit");
            t.Add("orbit/pe", "Periapsis", "pe", "orbit");
            t.Open("orbit");
            t.Check("orbit/ap", true);
            if (state == 1)
            {
                t.Check("orbit", true);
                t.Close("orbit");
            }
            else if (state == 2) t.Find("per");
            return t;
        }

        private static ToastQueue Toasts()
        {
            var q = new ToastQueue { Label = "Notifications" };
            q.Show("Window deleted.", ToastSeverity.Info, 0);
            q.Show("Copied.", ToastSeverity.Success, 0);
            return q;
        }

        // a number field in its range, and one with a draft below it
        private static NumberModel Number(bool valid)
        {
            var m = new NumberModel(() => "20", (s, src) => { }) { Min = 0, Label = "Ullage lead" };
            if (!valid)
            {
                m.Begin();
                m.Type("-5", ChangeSource.Keyboard);
            }
            return m;
        }

        private static TextFieldModel Text(bool valid) =>
            new TextFieldModel(() => "1", (s, src) => { }, TextCommit.AsTyped, null, () => valid) { Label = "Altitude" };

        // a time field not edited, edited with the day focused, and with a text that doesn't parse
        private static TimeFieldModel TimeField(int state)
        {
            var m = new TimeFieldModel(() => 3600, (v, s) => { }, KspCalendar.Kerbin, TimeFieldMode.Duration) { Label = "Time to node" };
            if (state == 0) return m;
            m.Begin();
            if (state == 1) m.Move(1);
            else m.Type("banana", ChangeSource.Keyboard);
            return m;
        }

        // a settings form clean, with a valid draft, and submitted with an empty name and min above max (a field's and the form-wide error)
        private static FormModel Form(int state)
        {
            int min = 10, max = 90;
            string name = "Ascent";
            var form = new FormModel { Label = "Settings" };
            var n = new ValueModel<string>(() => name, v => name = v);
            var lo = new ValueModel<int>(() => min, v => min = v);
            var hi = new ValueModel<int>(() => max, v => max = v);
            n.Draft(form, "name", v => string.IsNullOrEmpty(v) ? "a name is required" : null, () => "Default");
            lo.Draft(form, "min");
            hi.Draft(form, "max");
            form.AddRule(() => lo.Value < hi.Value ? null : "min must be below max");
            if (state == 0) return form;
            lo.Set(20, ChangeSource.Pointer);
            if (state == 1) return form;
            n.Set("", ChangeSource.Keyboard);
            lo.Set(95, ChangeSource.Pointer);
            form.Apply(ChangeSource.Pointer);
            return form;
        }

        // a plain button, a disabled one, a selected list row, and a repeat button while held
        private static ButtonModel Button(int state)
        {
            var m = new ButtonModel(null, () => state != 1) { Label = state == 0 || state == 1 || state == 6 ? "Create new node" : state == 2 ? "Stage 1" : state == 3 ? "+" : "Disengage" };
            if (state == 2) m.SetSelected(true);
            // the feedback group: 6 has its action pending
            if (state == 6) m.Pending = () => true;
            if (state == 4 || state == 5)
            {
                // hold to confirm: 4 held half way, 5 not held
                m.HoldToConfirm = true;
                if (state == 4)
                {
                    m.BeginHold(0, ChangeSource.Pointer);
                    m.Tick(0.5);
                }
            }
            if (state == 3)
            {
                var hold = new HoldRepeat(() => { });
                m.AttachHold(hold);
                hold.Begin(0f, ChangeSource.Pointer);
            }
            return m;
        }

        private static FoldModel Fold(bool open) => new FoldModel(new Disclosure<string>(remembersClosed: true), "Ascent/Orbit", open) { Label = "Orbit" };

        private static ScrollAreaModel Scroll(float content)
        {
            var m = new ScrollAreaModel { Label = "Rows" };
            m.SetExtents(content, 200);
            return m;
        }

        // the feedback group: an area that sticks to its end, scrolled up while content was added (its jump button is there)
        private static ScrollAreaModel ScrollWithNewContent()
        {
            var m = new ScrollAreaModel { Label = "Rows", JumpLabel = "New lines", StickToBottom = true };
            m.SetExtents(500, 200);
            m.SetOffset(300, ChangeSource.Program);
            m.SetOffset(0, ChangeSource.Pointer);
            m.SetExtents(600, 200);
            return m;
        }

        private static GaugeModel BusyGauge() => new GaugeModel(() => double.NaN) { Label = "Acceleration", NanIsBusy = true };

        // the feedback group: swatches, named and not, and a recent colour
        private static ColorModel ColourWithSwatches()
        {
            var history = new InputHistory();
            history.Record("bg", "#FF8000FF");
            var m = new ColorModel(() => new StyleColor(1, 0.5f, 0), (c, s) => { }) { Label = "Background" };
            m.SetPresets(new[] { new StyleColor(1, 0, 0), new StyleColor(0, 0, 1) }, new[] { "Red", null });
            m.SetRecent(history, "bg");
            return m;
        }

        private static TabPanelModel Tabs(int shown)
        {
            var at = new TabIndex { Value = shown };
            return new TabPanelModel(new ChoiceModel(3, at.Get, at.Set) { Label = "Mode", ItemLabels = new[] { "Orbit", "Surface", "Target" } });
        }

        private static WindowFrameModel DraggedFrame()
        {
            var f = new WindowFrameModel { Label = "Ascent Guidance" };
            f.Load(0, 0, 300, 200, 1, new FrameBox(-960, 540, 960, -540));
            f.BeginDrag();
            return f;
        }

        private static InputLockModel InputLock(bool locked)
        {
            var m = new InputLockModel { Label = "Ascent Guidance" };
            if (locked)
            {
                m.SetHovered(true);
                m.Step(true, false);
            }
            return m;
        }

        private static ResizeModel DraggedGrip()
        {
            var r = new ResizeModel { Label = "Ascent Guidance" };
            r.Begin(290, 190, 300, 200);
            return r;
        }

        private static ColorModel Colour(bool dragging)
        {
            var m = new ColorModel(() => new StyleColor(1, 0.5f, 0), (c, s) => { }) { Label = "Background" };
            if (dragging) m.BeginDrag(ColorPart.Hue);
            return m;
        }

        private static ToolbarModel Bar(bool all)
        {
            bool removeOn = all, executeShown = all;
            var m = new ToolbarModel { Label = "Planner actions" };
            m.Add(ToolbarEmphasis.Danger, () => "Remove ALL nodes", () => removeOn, null, () => { });
            m.Add(ToolbarEmphasis.Normal, () => "Create and execute", null, () => executeShown, () => { });
            m.Add(ToolbarEmphasis.Primary, () => "Create new node", null, null, () => { });
            return m;
        }

        private static TooltipModel Tip(int state)
        {
            var m = new TooltipModel { Label = "Tooltips" };
            if (state == 1) m.TipOpened("Engage the ascent autopilot");
            if (state == 2) m.CardOpened(new TooltipTarget(), "Apoapsis");
            return m;
        }

        private static ToggleModel Toggle(ToggleKind kind, bool on) => new ToggleModel(kind, () => on, (v, s) => { }) { Label = "Autostage" };

        private static Switch3Model Switch3(int at) =>
            new Switch3Model(new[] { "Off", "Auto", "On" }, () => at, (v, s) => { }) { Label = "Mode" };

        private static TableModel Table(bool selected)
        {
            var t = new TableModel(() => 2, (int r, int k, CharBuffer b, ref string u) => b.AppendInt(r * 10 + k)) { Label = "Stage stats" }.WithHighlight(() => 1);
            t.AddColumn(0, "Stage");
            t.AddColumn(1, "ΔV", TableWidthRule.Content, 0, " m/s");
            t.Sync();
            if (selected)
            {
                t.Selection.ToggleRow(0, ChangeSource.Pointer);
                t.Selection.SelectCells(0, 0, 1, 1, ChangeSource.Pointer);
            }
            return t;
        }

        private static MenuModel Menu()
        {
            var m = new MenuModel { Label = "Apoapsis" };
            m.Open("row", new[] { MenuEntry.Caption("Apoapsis"), MenuEntry.Item("Copy value", s => { }), MenuEntry.Separator(),
                MenuEntry.Item("Orbit Info", s => { }, () => false), MenuEntry.Item("Locked", s => { }, null, () => true) }, 0);
            return m;
        }

        // a menu with a submenu (radio entries) open beside its entry
        private static MenuModel SubMenu()
        {
            var m = new MenuModel { Label = "View" };
            m.Open("bar", new[]
            {
                MenuEntry.Item("Reload", s => { }),
                MenuEntry.Sub("Units", new[]
                {
                    MenuEntry.Radio("Metric", "units", s => { }, () => true), MenuEntry.Radio("Imperial", "units", s => { }, () => false)
                }),
                MenuEntry.Sub("Empty", new[] { MenuEntry.Caption("Nothing here") })
            }, 0);
            m.OpenSub(1, ChangeSource.Pointer);
            return m;
        }

        private static PopoverModel Popover(bool open)
        {
            var m = new PopoverModel { Label = "Filters" };
            if (open) m.Open("trigger", ChangeSource.Pointer);
            return m;
        }

        private static SplitButtonModel SplitButton(bool open)
        {
            var m = new SplitButtonModel(new[] { MenuEntry.Item("Save", s => { }), MenuEntry.Item("Save as", s => { }) }) { Label = "Save" };
            if (open) m.OpenMenu(ChangeSource.Pointer);
            return m;
        }

        private static MenubarModel Menubar(bool open)
        {
            var m = new MenubarModel { Label = "Main menu" };
            m.AddMenu("File", () => new[] { MenuEntry.Item("Open", s => { }) });
            m.AddMenu("Edit", () => new[] { MenuEntry.Item("Undo", s => { }) }, () => false);
            if (open) m.Open(0, ChangeSource.Pointer);
            return m;
        }

        private static PaletteModel Palette(bool armed)
        {
            var m = new PaletteModel { Label = "Command palette" };
            m.Open(new[]
            {
                new PaletteCommand("window:Ascent", () => "Ascent Guidance", "AscentMenu", s => { }),
                new PaletteCommand("ascent:engage", () => "Engage ascent autopilot", null, s => { }).Confirm(() => "Engages it"),
                new PaletteCommand("node:one", () => "Execute next node", null, s => { }).When(() => false, () => "No node")
            });
            if (armed)
            {
                m.Move(1);
                m.Enter(ChangeSource.Keyboard);
            }
            return m;
        }

        private static DialogModel Prompt(string text) => new DialogModel("Rename", "Name:").MakePrompt(text, s => s.Length > 0);

        // One labelled, well-formed example of each widget model, in the states it is drawn in; a widget model added to the folder
        // needs an entry here (a generic model under its generic definition).
        internal static readonly Dictionary<Type, Func<IDescribeParts[]>> Samples = new Dictionary<Type, Func<IDescribeParts[]>>
        {
            [typeof(ChoiceModel)]      = () => new IDescribeParts[] { Choice(1, 0), Choice(2, 1), Choice(5, 4), Stepped(3, 2) },
            [typeof(StepperModel)]     = () => new IDescribeParts[] { Stepper("Altitude"), Stepper("Altitude", false), ScrubbedStepper() },
            [typeof(RangeSliderModel)] = () => new IDescribeParts[] { RangeSlider(false), RangeSlider(true) },
            [typeof(ComboModel)]       = () => new IDescribeParts[] { Combo(false), Combo(true), Combo(true, true), Combo(true, false, true), MultiCombo(), LoadingCombo(), FreeCombo(), ArrowCombo() },
            [typeof(DialogModel)]      = () => new IDescribeParts[] { new DialogModel("Delete window?", "It can't be undone.") { ConfirmText = "Delete", Destructive = true }, Prompt("Ascent"), Prompt("") },
            [typeof(InlineEditModel)]  = () => new IDescribeParts[] { Inline(false), Inline(true), Inline(true, false) },
            [typeof(ViewportModel)]    = () => new IDescribeParts[] { new ViewportModel(0, 100) { Label = "Altitude" } },
            [typeof(RangeModel)]       = () => new IDescribeParts[] { Range(false), Range(true) },
            [typeof(TimelineModel)]    = () => new IDescribeParts[] { Timeline() },
            [typeof(WindowFrameModel)] = () => new IDescribeParts[] { new WindowFrameModel { Label = "Ascent Guidance" }, DraggedFrame() },
            [typeof(ResizeModel)]      = () => new IDescribeParts[] { new ResizeModel { Label = "Ascent Guidance" }, DraggedGrip() },
            [typeof(TreeCollection<>)] = () => new IDescribeParts[] { Tree(), Tree(1), Tree(2) },
            [typeof(ToastQueue)]       = () => new IDescribeParts[] { Toasts() },
            [typeof(TextFieldModel)]   = () => new IDescribeParts[] { Text(true), Text(false) },
            [typeof(NumberModel)]      = () => new IDescribeParts[] { Number(true), Number(false) },
            [typeof(ToggleModel)]      = () => new IDescribeParts[] { Toggle(ToggleKind.Switch, true), Toggle(ToggleKind.CheckBox, false), Toggle(ToggleKind.Chip, true) },
            [typeof(Switch3Model)]     = () => new IDescribeParts[] { Switch3(0), Switch3(2) },
            [typeof(SliderModel)]      = () => new IDescribeParts[] { new SliderModel(() => 0.5f, (v, s) => { }, 0, 1) { Label = "Opacity" } },
            [typeof(SplitModel)]       = () => new IDescribeParts[] { Split(false), Split(true) },
            [typeof(BreadcrumbModel)]  = () => new IDescribeParts[] { Crumbs(false), Crumbs(true) },
            [typeof(FilePickerModel)]  = () => new IDescribeParts[] { Picker(false), Picker(true) },
            [typeof(CanvasModel)]      = () => new IDescribeParts[] { Canvas(false), Canvas(true) },
            [typeof(TableModel)]       = () => new IDescribeParts[] { Table(false), Table(true), SortedTable() },
            [typeof(MenuModel)]        = () => new IDescribeParts[] { Menu(), SubMenu() },
            [typeof(OrbitModel)]       = () => new IDescribeParts[] { new OrbitModel(new OrbitView(22, 38, 1), 0, 90, 0.4, 2) { Label = "Topographic Map" } },
            [typeof(ZoomStepsModel)]   = () => new IDescribeParts[]
            {
                new ZoomStepsModel(6, new ZoomSteps(true, 2)) { Shown = 0, Label = "Map size", InLabel = "+", AutoLabel = "Auto size", OutLabel = "-" },
                new ZoomStepsModel(6, new ZoomSteps(false, 5)) { Label = "Map size", InLabel = "+", AutoLabel = "Auto size", OutLabel = "-" }
            },
            [typeof(GaugeModel)]       = () => new IDescribeParts[] { new GaugeModel(() => 0.5) { Label = "Throttle" }, new GaugeModel(() => double.NaN) { Label = "Acceleration" }, BusyGauge() },
            [typeof(PaletteModel)]     = () => new IDescribeParts[] { Palette(false), Palette(true) },
            [typeof(ButtonModel)]      = () => new IDescribeParts[] { Button(0), Button(1), Button(2), Button(3), Button(4), Button(5), Button(6) },
            [typeof(FoldModel)]        = () => new IDescribeParts[] { Fold(true), Fold(false) },
            [typeof(TooltipModel)]     = () => new IDescribeParts[] { Tip(0), Tip(1), Tip(2) },
            [typeof(TabPanelModel)]    = () => new IDescribeParts[] { Tabs(0), Tabs(2) },
            [typeof(ScrollAreaModel)]  = () => new IDescribeParts[] { Scroll(500), Scroll(100), ScrollWithNewContent() },
            [typeof(ToolbarModel)]     = () => new IDescribeParts[] { Bar(false), Bar(true) },
            [typeof(ColorModel)]       = () => new IDescribeParts[] { Colour(false), Colour(true), ColourWithSwatches() },
            [typeof(StatusModel)]      = () => new IDescribeParts[] { new StatusModel(() => StatusTone.Normal) { Label = "Guidance" }, new StatusModel(() => StatusTone.Bad) { Label = "Guidance" } },
            [typeof(InputLockModel)]   = () => new IDescribeParts[] { InputLock(false), InputLock(true) },
            [typeof(TimeFieldModel)]   = () => new IDescribeParts[] { TimeField(0), TimeField(1), TimeField(2) },
            [typeof(FormModel)]        = () => new IDescribeParts[] { Form(0), Form(1), Form(2) },
            [typeof(ToggleGroupModel)] = () => new IDescribeParts[] { ToggleGroup(false), ToggleGroup(true), ToggleGroup(false, 2), ToggleGroup(false, 0, true) },
            // the menus group
            [typeof(PopoverModel)]     = () => new IDescribeParts[] { Popover(false), Popover(true) },
            [typeof(SplitButtonModel)] = () => new IDescribeParts[] { SplitButton(false), SplitButton(true) },
            [typeof(MenubarModel)]     = () => new IDescribeParts[] { Menubar(false), Menubar(true) },
            // the feedback group
            [typeof(PipsModel)]        = () => new IDescribeParts[] { new PipsModel(() => 3.5, 5, true) { Label = "Rating" }, new PipsModel(() => 1, 2) { Label = "Crew" } }
        };

        // every class of the headless folder that can be made: static classes, attributes, delegate types and nested types are not models
        private static Type[] FolderClasses() =>
            typeof(ChoiceModel).Assembly.GetTypes()
                .Where(t => t.Namespace == "KodeKit.Headless" && t.IsClass && t.IsPublic && !t.IsNested && !t.IsAbstract &&
                            !typeof(Attribute).IsAssignableFrom(t) && !typeof(Delegate).IsAssignableFrom(t))
                .ToArray();

        private static bool Describes(Type t) => typeof(IDescribeParts).IsAssignableFrom(t);

        private static NotAWidgetAttribute NotAWidget(Type t) =>
            (NotAWidgetAttribute)Attribute.GetCustomAttribute(t, typeof(NotAWidgetAttribute), false);

        [Fact]
        public void EveryClassInTheFolderDescribesItsPartsOrSaysWhyNot()
        {
            Type[] classes = FolderClasses();
            Assert.True(classes.Length > 20, "found " + classes.Length + " classes");
            string[] neither = classes.Where(t => !Describes(t) && NotAWidget(t) == null).Select(t => t.Name).ToArray();
            Assert.True(neither.Length == 0, "classes that neither describe their parts nor carry [NotAWidget]: " + string.Join(", ", neither));
        }

        [Fact]
        public void NoClassBothDescribesItsPartsAndSaysItIsNoWidget()
        {
            string[] both = FolderClasses().Where(t => Describes(t) && NotAWidget(t) != null).Select(t => t.Name).ToArray();
            Assert.True(both.Length == 0, "both: " + string.Join(", ", both));
        }

        [Fact]
        public void EveryNotAWidgetMarkSaysWhy()
        {
            string[] silent = FolderClasses().Where(t => NotAWidget(t) != null && string.IsNullOrWhiteSpace(NotAWidget(t).Why)).Select(t => t.Name).ToArray();
            Assert.Empty(silent);
        }

        [Fact]
        public void EveryDescribingModelHasASampleHere()
        {
            Type[] all = FolderClasses().Where(Describes).ToArray();
            string[] missing = all.Where(t => !Samples.ContainsKey(t)).Select(t => t.Name).ToArray();
            Assert.True(all.Length >= 12 && missing.Length == 0, "models without a sample in PatternChecksTests.Samples: " + string.Join(", ", missing));
        }

        [Fact]
        public void EverySampleHasALabelAndAtLeastOnePart()
        {
            foreach (KeyValuePair<Type, Func<IDescribeParts[]>> e in Samples)
            foreach (IDescribeParts m in e.Value())
            {
                Assert.False(string.IsNullOrEmpty(m.Label), e.Key.Name + " has no label");
                var parts = new List<PartDescription>();
                m.Describe(parts);
                Assert.NotEmpty(parts);
            }
        }

        [Fact]
        public void AnOpenDropDownDescribesItsListAndHighlightsOneOption()
        {
            ComboModel c = Combo(true);
            var parts = new List<PartDescription>();
            c.Describe(parts);
            Assert.True(parts[0].Has(PartFlags.Expanded));
            Assert.Single(parts, p => p.Role == PartRole.ListBox);
            Assert.Equal(4, parts.Count(p => p.Role == PartRole.Option));
            Assert.Single(parts, p => p.Role == PartRole.Option && p.Has(PartFlags.On) && p.Label == "Duna");
            Assert.Single(parts, p => p.Role == PartRole.Option && p.Has(PartFlags.Highlighted));
            Assert.DoesNotContain(parts, p => p.Role == PartRole.Option && p.Has(PartFlags.Focus));
            c.Close();
            parts.Clear();
            c.Describe(parts);
            Assert.Single(parts);
            Assert.False(parts[0].Has(PartFlags.Expanded));
        }

        [Fact]
        public void ADialogDescribesItsStopsInFocusOrderAndItsInvalidInput()
        {
            var parts = new List<PartDescription>();
            Prompt("").Describe(parts);
            Assert.Equal(new[] { "dialog", "input", "confirm", "cancel" }, parts.Select(p => p.Name).ToArray());
            Assert.True(parts[1].Has(PartFlags.Invalid) && parts[1].Has(PartFlags.Focus));
            Assert.True(parts[2].Has(PartFlags.Disabled));
            Assert.Equal("Rename", parts[0].Label);
        }

        [Fact]
        public void ATreeDescribesItsOpenAndCheckedRows()
        {
            var parts = new List<PartDescription>();
            Tree().Describe(parts);
            PartDescription orbit = parts.Single(p => p.Name == "node.orbit");
            Assert.True(orbit.Has(PartFlags.Expanded));
            Assert.True(orbit.Has(PartFlags.Mixed));
            Assert.True(parts.Single(p => p.Name == "node.orbit/ap").Has(PartFlags.On));
        }

        [Fact]
        public void TwoHighlightedOptionsFail()
        {
            var list = new Listed(new PartDescription { Name = "a", Role = PartRole.Option, Label = "a", Flags = PartFlags.Highlighted },
                new PartDescription { Name = "b", Role = PartRole.Option, Label = "b", Flags = PartFlags.Highlighted | PartFlags.On },
                new PartDescription { Name = "c", Role = PartRole.Option, Label = "c", Flags = PartFlags.On });
            List<string> f = Patterns.Check(list);
            Assert.Contains(f, x => x.Contains("2 options highlighted"));
            Assert.Contains(f, x => x.Contains("2 options on"));
        }

        [Fact]
        public void TwoFocusedOptionsFailApartFromTheHighlight()
        {
            var list = new Listed(new PartDescription { Name = "a", Role = PartRole.Option, Label = "a", Flags = PartFlags.Focus | PartFlags.Highlighted },
                new PartDescription { Name = "b", Role = PartRole.Option, Label = "b", Flags = PartFlags.Focus });
            List<string> f = Patterns.Check(list);
            Assert.Contains(f, x => x.Contains("2 options focused"));
            Assert.DoesNotContain(f, x => x.Contains("highlighted"));
        }

        [Fact]
        public void TwoHighlightedRadiosFail()
        {
            var group = new Listed(new PartDescription { Name = "a", Role = PartRole.Radio, Label = "a", Flags = PartFlags.Highlighted | PartFlags.On },
                new PartDescription { Name = "b", Role = PartRole.Radio, Label = "b", Flags = PartFlags.Highlighted });
            Assert.Contains(Patterns.Check(group), x => x.Contains("2 items highlighted"));
        }

        private sealed class Listed : IDescribeParts
        {
            private readonly PartDescription[] parts;

            public Listed(params PartDescription[] parts) => this.parts = parts;

            public string Label { get; set; } = "List";

            public void Describe(List<PartDescription> into) => into.AddRange(parts);
        }

        [Fact]
        public void EverySampleOfEveryModelPassesTheChecks()
        {
            var failures = new List<string>();
            foreach (KeyValuePair<Type, Func<IDescribeParts[]>> e in Samples)
            foreach (IDescribeParts m in e.Value())
            foreach (string f in Patterns.Check(m))
                failures.Add(e.Key.Name + ": " + f);
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }

        [Fact]
        public void ARadioGroupWithoutAnItemOnFails()
        {
            ChoiceModel c = Choice(3, 7); // a value that is no entry selects nothing
            Assert.Contains(Patterns.Check(c), f => f.Contains("0 items on, not 1"));
        }

        [Fact]
        public void AnUnlabelledControlAndItsPartsFail()
        {
            List<string> f = Patterns.Check(Choice(2, 0, null, false));
            Assert.Contains("the control has no label", f);
            Assert.Contains("part group: group without a label", f);
            Assert.Contains("part item.0: focusable without a label", f);
            List<string> s = Patterns.Check(Stepper(null));
            Assert.Contains("part field: focusable without a label", s);
            Assert.Contains("part dec: button without a label", s);
        }

        [Fact]
        public void AFocusablePartThatHandlesNoKeyFails()
        {
            Assert.Contains(Patterns.Check(new Custom(p => p.Keys = new PartKey[0])), f => f.Contains("handles no key"));
        }

        [Fact]
        public void TwoFocusedRadiosAndRepeatedNamesFail()
        {
            List<string> f = Patterns.Check(new Custom(p => { }, true));
            Assert.Contains(f, x => x.Contains("2 items focused"));
            Assert.Contains(f, x => x.Contains("the name is used twice"));
        }

        [Fact]
        public void ChoiceKeysItDescribesAreKeysItHandles()
        {
            ChoiceModel c = Choice(3, 1);
            var parts = new List<PartDescription>();
            c.Describe(parts);
            var map = new HashSet<PartKey> { PartKey.Left, PartKey.Right, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Space };
            foreach (PartKey k in parts.SelectMany(p => p.Keys).Distinct())
                Assert.True(map.Contains(k) && c.Key(k, ChangeSource.Keyboard), "key " + k);
        }

        [Fact]
        public void ListOptionKeysItDescribesAreKeysItHandles()
        {
            ChoiceModel c = Choice(3, 1);
            c.ItemRole = PartRole.Option;
            var parts = new List<PartDescription>();
            c.Describe(parts);
            var map = new HashSet<PartKey> { PartKey.Up, PartKey.Down, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Space };
            foreach (PartKey k in parts.SelectMany(p => p.Keys).Distinct())
                Assert.True(map.Contains(k) && c.Key(k, ChangeSource.Keyboard), "key " + k);
        }

        [Fact]
        public void StepperKeysItDescribesAreKeysItHandles()
        {
            StepperModel s = Stepper("Altitude");
            var parts = new List<PartDescription>();
            s.Describe(parts);
            var map = new HashSet<PartKey> { PartKey.Up, PartKey.Down, PartKey.PageUp, PartKey.PageDown };
            foreach (PartKey k in parts.SelectMany(p => p.Keys).Distinct())
                Assert.True(map.Contains(k) && s.Key(k, ChangeSource.Keyboard), "key " + k);
        }

        [Fact]
        public void TheDescriptionFollowsTheModel()
        {
            int v = 0;
            var c = new ChoiceModel(3, () => v, i => v = i) { Label = "Mode", ItemLabels = new[] { "a", "b", "c" } };
            c.Select(2, ChangeSource.Pointer);
            var parts = new List<PartDescription>();
            c.Describe(parts);
            Assert.Equal(4, parts.Count);
            Assert.True(parts[3].Has(PartFlags.On));
            Assert.False(parts[3].Has(PartFlags.Highlighted)); // a press shows no keys' cursor
            Assert.False(parts[1].Has(PartFlags.On));
            Assert.Empty(Patterns.Check(c));
        }

        [Fact]
        public void AnInvalidStepperFieldReportsIt()
        {
            var parts = new List<PartDescription>();
            Stepper("Altitude", false).Describe(parts);
            Assert.True(parts.Single(p => p.Name == "field").Has(PartFlags.Invalid));
        }

        private static CommitTarget<bool> Check(CommitPath p, string label)
        {
            bool on = false;
            CommitTarget<bool> t = p.Target("CheckBox", () => on, x => on = x);
            t.Model = new ToggleModel(ToggleKind.CheckBox, () => on, t.Set) { Label = label };
            return t;
        }

        [Fact]
        public void TwoControlsOfOneKindWithOneLabelInAWindowFailTheUniqueLabelCheck()
        {
            var p = new CommitPath("PSG Stages", () => 0);
            // a twin stage's two rows named by their KSP stage alone
            List<string> failures = Patterns.CheckLabelsUnique(new CommitTarget[] { Check(p, "Guided (stage 3)"), Check(p, "Guided (stage 3)") });
            Assert.Single(failures);
            Assert.Contains("Guided (stage 3)", failures[0]);
        }

        [Fact]
        public void ATwinStagesRowsNamedByTheirPartPassTheUniqueLabelCheck()
        {
            var p = new CommitPath("PSG Stages", () => 0);
            Assert.Empty(Patterns.CheckLabelsUnique(new CommitTarget[] { Check(p, "Guided (stage 3, boosters)"), Check(p, "Guided (stage 3, core)") }));
        }

        [Fact]
        public void OneLabelOnTwoKindsOfControlPassesTheUniqueLabelCheck()
        {
            // a switch and its field on one row (Smart A.S.S.'s smooth control): the action tells them apart
            var p = new CommitPath("Window", () => 0);
            bool on = false;
            CommitTarget<bool> sw = p.Target("Switch", () => on, x => on = x);
            sw.Model = new ToggleModel(ToggleKind.Switch, () => on, sw.Set) { Label = "Smooth Control" };
            string text = "1";
            CommitTarget<string> field = p.Target("Field", () => text, x => text = x);
            field.Model = new TextFieldModel(() => text, field.Set, TextCommit.AsTyped) { Label = "Smooth Control" };
            Assert.Empty(Patterns.CheckLabelsUnique(new CommitTarget[] { sw, field }));
        }

        private sealed class Custom : IDescribeParts
        {
            private readonly Action<PartDescription> edit;
            private readonly bool                    extra;

            public Custom(Action<PartDescription> edit, bool extra = false)
            {
                this.edit  = edit;
                this.extra = extra;
            }

            public string Label { get; set; } = "Custom";

            public void Describe(List<PartDescription> into)
            {
                var a = new PartDescription { Name = "a", Role = PartRole.Radio, Label = "a", Focusable = true, Flags = PartFlags.On | PartFlags.Focus, Keys = new[] { PartKey.Enter } };
                edit(a);
                into.Add(a);
                if (extra)
                    into.Add(new PartDescription { Name = "a", Role = PartRole.Radio, Label = "b", Focusable = true, Flags = PartFlags.Focus, Keys = new[] { PartKey.Enter } });
            }
        }
    }
}
