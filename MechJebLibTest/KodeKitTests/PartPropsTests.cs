/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>ui-sdk's part props: each model's parts declared once (flags, labels, intents), and its description derived from them.</summary>
    public class PartPropsTests
    {
        // every model the pattern checks sample, plus the states they don't draw (disabled, read-only, a list box's options, an edited
        // field, a dialog's third button)
        private static IEnumerable<KeyValuePair<string, IDescribeParts>> AllSamples()
        {
            foreach (KeyValuePair<Type, Func<IDescribeParts[]>> e in PatternChecksTests.Samples.OrderBy(k => k.Key.Name, StringComparer.Ordinal))
            {
                IDescribeParts[] all = e.Value();
                for (int i = 0; i < all.Length; i++) yield return new KeyValuePair<string, IDescribeParts>(e.Key.Name + " " + i, all[i]);
            }
            IDescribeParts[] extra = Extra();
            for (int i = 0; i < extra.Length; i++) yield return new KeyValuePair<string, IDescribeParts>("Extra " + i, extra[i]);
        }

        private static IDescribeParts[] Extra()
        {
            int v = 1;
            var off = new ChoiceModel(3, () => v, i => v = i) { Label = "Mode", ItemLabels = new[] { "a", "b", "c" }, EnabledWhen = () => false };
            var list = new ChoiceModel(3, () => v, i => v = i) { Label = "List", ItemLabels = new[] { "a", "b", "c" }, ItemRole = PartRole.Option };
            var stepper = new StepperModel(() => "1", _ => { }, _ => { }, () => 1, () => true) { Label = "Alt", EnabledWhen = () => false };
            var combo = new ComboModel(() => v, (i, s) => v = i) { Label = "Body", EnabledWhen = () => false };
            combo.SetItems(new[] { "Kerbin", "Duna" });
            var toggle = new ToggleModel(ToggleKind.Switch, () => true, (b, s) => { }, () => false) { Label = "Auto" };
            var ro = new ToggleModel(ToggleKind.CheckBox, () => true, (b, s) => { }) { Label = "Auto" };
            ro.Value.ReadOnlyWhen = () => true;
            var sw3 = new Switch3Model(new[] { "Off", "Auto", "On" }, () => 1, (x, s) => { }, () => false) { Label = "Mode" };
            var slider = new SliderModel(() => 0.5f, (x, s) => { }, 0, 1, 0, null, null, () => false) { Label = "Opacity" };
            var field = new TextFieldModel(() => "1", (s, src) => { }, TextCommit.AsTyped, null, () => true) { Label = "Altitude" };
            field.Begin();
            var dialog = new DialogModel("Delete window?", "It can't be undone.") { ConfirmText = "Delete", Destructive = true, OtherText = "Keep" };
            return new IDescribeParts[] { off, list, stepper, combo, toggle, ro, sw3, slider, field, dialog };
        }

        private static string Format(IDescribeParts m)
        {
            var parts = new List<PartDescription>();
            m.Describe(parts);
            var sb = new StringBuilder();
            foreach (PartDescription p in parts)
                sb.Append(p.Name).Append('|').Append(p.Role).Append('|').Append(p.Label ?? "~").Append('|').Append(p.Flags).Append('|')
                    .Append(p.Focusable ? "F" : "-").Append('|').Append(string.Join(",", p.Keys)).Append('\n');
            return sb.ToString();
        }

        // The descriptions every model wrote by hand before its parts were declared (MechJeb2 a66a8d46), in Format's lines.
        private const string HandWritten = @"[ChoiceModel 0]
group|Group|Mode|None|-|
item.0|Radio|item 0|On, Focus|F|Left,Right,Home,End,Enter,Space
[ChoiceModel 1]
group|Group|Mode|None|-|
item.0|Radio|item 0|None|F|Left,Right,Home,End,Enter,Space
item.1|Radio|item 1|On, Focus|F|Left,Right,Home,End,Enter,Space
[ChoiceModel 2]
group|Group|Mode|None|-|
item.0|Radio|item 0|None|F|Left,Right,Home,End,Enter,Space
item.1|Radio|item 1|None|F|Left,Right,Home,End,Enter,Space
item.2|Radio|item 2|None|F|Left,Right,Home,End,Enter,Space
item.3|Radio|item 3|None|F|Left,Right,Home,End,Enter,Space
item.4|Radio|item 4|On, Focus|F|Left,Right,Home,End,Enter,Space
[ChoiceModel 3]
group|Group|Node|None|-|
item.0|Radio|#0|None|F|Left,Right,Home,End,Enter,Space
item.1|Radio|#1|None|F|Left,Right,Home,End,Enter,Space
item.2|Radio|#2|On, Focus|F|Left,Right,Home,End,Enter,Space
[BreadcrumbModel 0]
breadcrumb|Navigation|Folder|None|-|
crumb.0|Link|a|None|-|
crumb.1|Link|b|On, Current|-|
[BreadcrumbModel 1]
breadcrumb|Navigation|Folder|None|-|
crumb.0|Link|a|None|-|
crumb.4|Link|e|None|-|
crumb.5|Link|f|On, Current|-|
more|Button|…|Expanded|-|
[CanvasModel 0]
canvas|Region|Graph|None|-|
node.a|Button|Throttle|None|-|
node.b|Button|Engine|None|-|
link.ab|Button|a.out → b.in|None|-|
port.a.out|Button|Throttle out|None|-|
port.b.in|Button|Engine in|None|-|
port.b.out|Button|Engine out|None|-|
[CanvasModel 1]
canvas|Region|Graph|None|-|
node.a|Button|Throttle|None|-|
node.b|Button|Engine|On|-|
link.ab|Button|a.out → b.in|None|-|
port.a.out|Button|Throttle out|None|-|
port.b.in|Button|Engine in|None|-|
port.b.out|Button|Engine out|On|-|
[ColorModel 0]
picker|Group|Background|None|-|
area|Slider|saturation and brightness Background|None|-|
hue|Slider|hue Background|None|-|
swatch|Figure|preview Background|None|-|
red|Slider|red Background|None|-|
green|Slider|green Background|None|-|
blue|Slider|blue Background|None|-|
alpha|Slider|alpha Background|None|-|
[ColorModel 1]
picker|Group|Background|None|-|
area|Slider|saturation and brightness Background|None|-|
hue|Slider|hue Background|Grabbed|-|
swatch|Figure|preview Background|None|-|
red|Slider|red Background|None|-|
green|Slider|green Background|None|-|
blue|Slider|blue Background|None|-|
alpha|Slider|alpha Background|None|-|
[ColorModel 2]
picker|Group|Background|None|-|
area|Slider|saturation and brightness Background|None|-|
hue|Slider|hue Background|None|-|
swatch|Figure|preview Background|None|-|
red|Slider|red Background|None|-|
green|Slider|green Background|None|-|
blue|Slider|blue Background|None|-|
alpha|Slider|alpha Background|None|-|
preset.0|Button|Red|None|-|
preset.1|Button|#0000FFFF|None|-|
recent.0|Button|#FF8000FF|None|-|
[ComboModel 0]
button|ComboBox|Body|None|-|
[ComboModel 1]
button|ComboBox|Body|Expanded|-|
list|ListBox|Body|None|F|Up,Down,PageUp,PageDown,Home,End,Enter,Escape
option.0|Option|Kerbin|None|-|
option.1|Option|Duna|On, Focus|-|
option.2|Option|Mun|None|-|
option.3|Option|Minmus|None|-|
[ComboModel 2]
button|ComboBox|Body|Expanded|-|
filter|TextBox|filter Body|None|F|Up,Down,PageUp,PageDown,Enter,Escape
list|ListBox|Body|None|-|Up,Down,PageUp,PageDown,Enter,Escape
option.0|Option|Kerbin|None|-|
option.1|Option|Duna|On, Focus|-|
option.2|Option|Mun|None|-|
option.3|Option|Minmus|None|-|
[ComboModel 3]
button|ComboBox|Body|Expanded|-|
list|ListBox|Body|None|F|Up,Down,PageUp,PageDown,Home,End,Enter,Escape
header.0|Group|Planets|None|-|
option.0|Option|Kerbin|None|-|
option.1|Option|Duna|On, Focus|-|
header.3|Group|Moons|None|-|
option.2|Option|Mun|None|-|
option.3|Option|Minmus|None|-|
[ComboModel 4]
button|ComboBox|Bodies|Expanded|-|
filter|TextBox|filter Bodies|None|F|Up,Down,PageUp,PageDown,Enter,Escape,Backspace
list|ListBox|Bodies|None|-|Up,Down,PageUp,PageDown,Enter,Escape
option.0|CheckBox|Kerbin|None|-|
option.1|CheckBox|Duna|On, Highlighted|-|
option.2|CheckBox|Mun|None|-|
option.3|CheckBox|Minmus|On|-|
chip.0|Button|Duna|None|-|
chip.1|Button|Minmus|None|-|
[ComboModel 5]
button|ComboBox|Bodies|Expanded, Busy|-|
list|ListBox|Bodies|None|F|Up,Down,PageUp,PageDown,Home,End,Enter,Escape
status|Status|Loading...|None|-|
[ComboModel 6]
button|ComboBox|Body|Expanded|-|
filter|TextBox|filter Body|None|F|Up,Down,PageUp,PageDown,Enter,Escape
list|ListBox|Body|None|-|Up,Down,PageUp,PageDown,Enter,Escape
option.0|Option|Kerbin|None|-|
option.1|Option|Duna|None|-|
option.2|Option|Mun|None|-|
option.3|Option|Minmus|None|-|
[ComboModel 7]
button|ComboBox|Body|None|-|
[DialogModel 0]
dialog|Dialog|Delete window?|None|-|
confirm|Button|Delete|None|F|Enter,Escape,Tab,Left,Right
cancel|Button|Cancel|Focus|F|Enter,Escape,Tab,Left,Right
[DialogModel 1]
dialog|Dialog|Rename|None|-|
input|TextBox|Name:|Focus|F|Enter,Escape,Tab
confirm|Button|OK|None|F|Enter,Escape,Tab,Left,Right
cancel|Button|Cancel|None|F|Enter,Escape,Tab,Left,Right
[DialogModel 2]
dialog|Dialog|Rename|None|-|
input|TextBox|Name:|Focus, Invalid|F|Enter,Escape,Tab
confirm|Button|OK|Disabled|F|Enter,Escape,Tab,Left,Right
cancel|Button|Cancel|None|F|Enter,Escape,Tab,Left,Right
[ButtonModel 0]
button|Button|Create new node|None|-|
[ButtonModel 1]
button|Button|Create new node|Disabled|-|
[ButtonModel 2]
button|Button|Stage 1|On|-|
[ButtonModel 3]
button|Button|+|Pressed|-|
[ButtonModel 4]
button|Button|Disengage|Pressed|-|
hold|Meter|Disengage|On|-|
[ButtonModel 5]
button|Button|Disengage|None|-|
hold|Meter|Disengage|None|-|
[ButtonModel 6]
button|Button|Create new node|Busy|-|
[FilePickerModel 0]
tree|Tree|Choose a file|None|-|
node.ships/VAB|TreeItem|VAB|None|-|
node.ships/a.craft|TreeItem|a.craft|None|-|
path|Navigation|Folder|None|-|
confirm|Button|OK|Disabled|-|
[FilePickerModel 1]
tree|Tree|Choose a file|None|-|
node.ships/VAB|TreeItem|VAB|Expanded|-|
node.ships/VAB/b.craft|TreeItem|b.craft|On|-|
node.ships/a.craft|TreeItem|a.craft|None|-|
path|Navigation|Folder|None|-|
confirm|Button|OK|None|-|
[FoldModel 0]
header|Button|Orbit|Expanded|-|
panel|Region|Orbit|None|-|
[FoldModel 1]
header|Button|Orbit|None|-|
[FormModel 0]
form|Group|Settings|None|-|
apply|Button|Apply|Disabled|-|
revert|Button|Revert|Disabled|-|
defaults|Button|Defaults|None|-|
[FormModel 1]
form|Group|Settings|None|-|
apply|Button|Apply|None|-|
revert|Button|Revert|None|-|
defaults|Button|Defaults|None|-|
[FormModel 2]
form|Group|Settings|Invalid|-|
error|Status|min must be below max|Invalid|-|
error.name|Status|a name is required|Invalid|-|
apply|Button|Apply|Disabled|-|
revert|Button|Revert|None|-|
defaults|Button|Defaults|None|-|
[GaugeModel 0]
meter|Meter|Throttle|None|-|
[GaugeModel 1]
meter|Meter|Acceleration|Invalid|-|
[GaugeModel 2]
meter|Meter|Acceleration|Busy|-|
[InlineEditModel 0]
readout|Button|Altitude|None|-|
[InlineEditModel 1]
field|TextBox|Altitude|Focus|F|Enter,Escape
[InlineEditModel 2]
field|TextBox|Altitude|Focus, Invalid|F|Enter,Escape
[InputLockModel 0]
input-lock|Status|Ascent Guidance|None|-|
[InputLockModel 1]
input-lock|Status|Ascent Guidance|On|-|
[MenuModel 0]
menu|Menu|Apoapsis|Expanded|-|
entry0|Group|Apoapsis|None|-|
entry1|MenuItem|Copy value|None|-|
entry2|Separator|~|None|-|
entry3|MenuItem|Orbit Info|Disabled|-|
entry4|MenuItem|Locked|On|-|
[MenuModel 1]
menu|Menu|View|Expanded|-|
entry0|MenuItem|Reload|None|-|
entry1|MenuItem|Units|Expanded|-|
entry2|MenuItem|Empty|Disabled|-|
submenu|Menu|Units|Expanded|-|
[MenubarModel 0]
menubar|Group|Main menu|None|-|
trigger.0|Button|File|None|-|
trigger.1|Button|Edit|Disabled|-|
[MenubarModel 1]
menubar|Group|Main menu|None|-|
trigger.0|Button|File|Expanded|-|
trigger.1|Button|Edit|Disabled|-|
[NumberModel 0]
field|TextBox|Ullage lead|None|F|Enter,Escape,Up,Down
[NumberModel 1]
field|TextBox|Ullage lead|Focus, Invalid|F|Enter,Escape,Up,Down
[OrbitModel 0]
view|Figure|Topographic Map|None|F|Left,Right,Up,Down,PageUp,PageDown,Home
[PaletteModel 0]
palette|Dialog|Command palette|Expanded|-|
query|TextBox|Search|None|F|Up,Down,PageUp,PageDown,Enter,Escape
results|ListBox|Commands|None|-|
window:Ascent|Option|Ascent Guidance|Focus|-|
ascent:engage|Option|Engage ascent autopilot|None|-|
node:one|Option|Execute next node|Disabled|-|
[PaletteModel 1]
palette|Dialog|Command palette|Expanded|-|
query|TextBox|Search|None|F|Up,Down,PageUp,PageDown,Enter,Escape
results|ListBox|Commands|None|-|
window:Ascent|Option|Ascent Guidance|None|-|
ascent:engage|Option|Engage ascent autopilot|Focus|-|
node:one|Option|Execute next node|Disabled|-|
status|Status|Engage ascent autopilot|None|-|
[PipsModel 0]
pips|Meter|Rating: 3.5 of 5|None|-|
pip.0|Figure|~|On|-|
pip.1|Figure|~|On|-|
pip.2|Figure|~|On|-|
pip.3|Figure|~|On, Mixed|-|
pip.4|Figure|~|None|-|
[PipsModel 1]
pips|Meter|Crew: 1 of 2|None|-|
pip.0|Figure|~|On|-|
pip.1|Figure|~|None|-|
[RangeModel 0]
point.0|Slider|point 1 Altitude|On|-|
[RangeModel 1]
start|Slider|range start Altitude|None|-|
end|Slider|range end Altitude|None|-|
point.0|Slider|point 1 Altitude|On|-|
[RangeSliderModel 0]
slider|Group|Altitude|None|-|
thumb.0|Slider|minimum Altitude|None|-|
thumb.1|Slider|maximum Altitude|None|-|
track|Figure|Altitude|None|-|
[RangeSliderModel 1]
slider|Group|Altitude|None|-|
thumb.0|Slider|minimum Altitude|None|-|
thumb.1|Slider|maximum Altitude|Grabbed, Highlighted|-|
track|Figure|Altitude|None|-|
[ResizeModel 0]
grip|Separator|resize Ascent Guidance|None|-|
[ResizeModel 1]
grip|Separator|resize Ascent Guidance|Grabbed|-|
[PopoverModel 0]
trigger|Button|Filters|None|-|
[PopoverModel 1]
trigger|Button|Filters|Expanded|-|
panel|Dialog|Filters|None|-|
[ScrollAreaModel 0]
viewport|Region|Rows|None|-|
scrollbar|Slider|Rows scrollbar|None|-|
[ScrollAreaModel 1]
viewport|Region|Rows|None|-|
[ScrollAreaModel 2]
viewport|Region|Rows|None|-|
scrollbar|Slider|Rows scrollbar|None|-|
jump|Button|New lines|None|-|
[SliderModel 0]
slider|Slider|Opacity|None|-|
[SplitButtonModel 0]
button|Button|Save|None|-|
arrow|Button|More actions|None|-|
[SplitButtonModel 1]
button|Button|Save|None|-|
arrow|Button|More actions|Expanded|-|
[SplitModel 0]
split|Group|Panels|None|-|
panel.0|Region|Panels panel 1|None|-|
panel.1|Region|Panels panel 2|None|-|
panel.2|Region|Panels panel 3|None|-|
handle.0|Separator|Panels splitter 1|Expanded|F|Left,Right,Home,End,Enter,Tab
handle.1|Separator|Panels splitter 2|Expanded|F|Left,Right,Home,End,Enter,Tab
[SplitModel 1]
split|Group|Panels|None|-|
panel.0|Region|Panels panel 1|None|-|
panel.1|Region|Panels panel 2|None|-|
panel.2|Region|Panels panel 3|None|-|
handle.0|Separator|Panels splitter 1|None|F|Left,Right,Home,End,Enter,Tab
handle.1|Separator|Panels splitter 2|Expanded, Grabbed|F|Left,Right,Home,End,Enter,Tab
[StatusModel 0]
status|Status|Guidance|None|-|
[StatusModel 1]
status|Status|Guidance|Invalid|-|
[StepperModel 0]
dec|Button|decrease Altitude|None|-|
field|SpinButton|Altitude|None|F|Up,Down,PageUp,PageDown
inc|Button|increase Altitude|None|-|
[StepperModel 1]
dec|Button|decrease Altitude|None|-|
field|SpinButton|Altitude|Invalid|F|Up,Down,PageUp,PageDown
inc|Button|increase Altitude|None|-|
[StepperModel 2]
dec|Button|decrease Altitude|None|-|
field|SpinButton|Altitude|None|F|Up,Down,PageUp,PageDown
inc|Button|increase Altitude|None|-|
scrub|Slider|scrub Altitude|Grabbed|-|
[Switch3Model 0]
group|Group|Mode|None|-|
position.0|Radio|Off|On|-|
position.1|Radio|Auto|None|-|
position.2|Radio|On|None|-|
[Switch3Model 1]
group|Group|Mode|None|-|
position.0|Radio|Off|None|-|
position.1|Radio|Auto|None|-|
position.2|Radio|On|On|-|
[TabPanelModel 0]
group|Group|Mode|None|-|
item.0|Tab|Orbit|On, Focus|F|Left,Right,Home,End,Enter,Space
item.1|Tab|Surface|None|F|Left,Right,Home,End,Enter,Space
item.2|Tab|Target|None|F|Left,Right,Home,End,Enter,Space
panel|Region|Orbit|None|-|
[TabPanelModel 1]
group|Group|Mode|None|-|
item.0|Tab|Orbit|None|F|Left,Right,Home,End,Enter,Space
item.1|Tab|Surface|None|F|Left,Right,Home,End,Enter,Space
item.2|Tab|Target|On, Focus|F|Left,Right,Home,End,Enter,Space
panel|Region|Target|None|-|
[TableModel 0]
table|Table|Stage stats|None|-|
column.0|ColumnHeader|Stage|None|-|
column.1|ColumnHeader|ΔV|None|-|
row.0|Row|0|None|-|
row.1|Row|10|Current|-|
[TableModel 1]
table|Table|Stage stats|None|-|
column.0|ColumnHeader|Stage|None|-|
column.1|ColumnHeader|ΔV|None|-|
row.0|Row|0|On|-|
row.1|Row|10|Current|-|
cell.0.0|Cell|0|On|-|
cell.0.1|Cell|1 m/s|On|-|
cell.1.0|Cell|10|On|-|
cell.1.1|Cell|11 m/s|On|-|
[TableModel 2]
table|Table|Stage stats|None|-|
column.0|ColumnHeader|Stage|SortedDescending|-|
resize.0|Separator|resize Stage|None|-|
column.1|ColumnHeader|ΔV|None|-|
resize.1|Separator|resize ΔV|None|-|
column.2|ColumnHeader|2|None|-|
resize.2|Separator|resize 2|None|-|
row.0|Row|10|Current|-|
row.1|Row|0|None|-|
[TextFieldModel 0]
field|TextBox|Altitude|None|F|Enter,Escape
[TextFieldModel 1]
field|TextBox|Altitude|Invalid|F|Enter,Escape
[TimeFieldModel 0]
field|TextBox|Time to node|None|F|Up,Down,Left,Right,Enter,Escape
[TimeFieldModel 1]
field|TextBox|Time to node|Focus|F|Up,Down,Left,Right,Enter,Escape
segment.y|SpinButton|year|None|-|
segment.d|SpinButton|day|Highlighted|-|
segment.h|SpinButton|hour|None|-|
segment.m|SpinButton|minute|None|-|
segment.s|SpinButton|second|None|-|
[TimeFieldModel 2]
field|TextBox|Time to node|Focus, Invalid|F|Up,Down,Left,Right,Enter,Escape
segment.y|SpinButton|year|Highlighted|-|
segment.d|SpinButton|day|None|-|
segment.h|SpinButton|hour|None|-|
segment.m|SpinButton|minute|None|-|
segment.s|SpinButton|second|None|-|
[TimelineModel 0]
timeline|ListBox|Events|None|-|
item.1|Option|Burn 1|None|-|
item.2|Option|Staging|On|-|
[ToastQueue 0]
toasts|Group|Notifications|None|-|
toast.1|Status|Window deleted.|None|-|
toast.2|Status|Copied.|None|-|
[ToggleGroupModel 0]
group|Group|Filters|None|-|
item.0|Button|Orbit|None|F|Left,Right,Home,End,Enter,Space
item.1|Button|Surface|On|F|Left,Right,Home,End,Enter,Space
item.2|Button|Target|None|F|Left,Right,Home,End,Enter,Space
item.3|Button|Maneuver|None|F|Left,Right,Home,End,Enter,Space
[ToggleGroupModel 1]
group|Group|Filters|None|-|
item.0|Button|Orbit|None|F|Left,Right,Home,End,Enter,Space
item.1|Button|Surface|On|F|Left,Right,Home,End,Enter,Space
item.2|Button|Target|None|F|Left,Right,Home,End,Enter,Space
item.3|Button|Maneuver|On|F|Left,Right,Home,End,Enter,Space
[ToggleGroupModel 2]
group|Group|Filters|None|-|
item.0|Button|Orbit|None|F|Left,Right,Up,Down,Home,End,Enter,Space
item.1|Button|Surface|On|F|Left,Right,Up,Down,Home,End,Enter,Space
item.2|Button|Target|None|F|Left,Right,Up,Down,Home,End,Enter,Space
item.3|Button|Maneuver|None|F|Left,Right,Up,Down,Home,End,Enter,Space
[ToggleGroupModel 3]
group|Group|Filters|None|-|
item.0|Button|Orbit|None|F|Left,Right,Home,End,Enter,Space
item.1|Button|Surface|None|F|Left,Right,Home,End,Enter,Space
item.2|Button|Target|None|F|Left,Right,Home,End,Enter,Space
item.3|Button|Maneuver|None|F|Left,Right,Home,End,Enter,Space
[ToggleModel 0]
switch|Switch|Autostage|On|-|
[ToggleModel 1]
checkbox|CheckBox|Autostage|None|-|
[ToggleModel 2]
chip|Button|Autostage|On|-|
[ToolbarModel 0]
toolbar|Group|Planner actions|None|-|
danger.0|Button|Remove ALL nodes|Disabled|-|
primary.0|Button|Create new node|None|-|
[ToolbarModel 1]
toolbar|Group|Planner actions|None|-|
danger.0|Button|Remove ALL nodes|None|-|
normal.0|Button|Create and execute|None|-|
primary.0|Button|Create new node|None|-|
[TooltipModel 0]
trigger|Group|Tooltips|None|-|
[TooltipModel 1]
trigger|Group|Tooltips|Expanded|-|
tip|Tooltip|Engage the ascent autopilot|None|-|
[TooltipModel 2]
trigger|Group|Tooltips|Expanded|-|
tip|Tooltip|Apoapsis|None|-|
[TreeCollection`1 0]
tree|Tree|Items|None|-|
node.orbit|TreeItem|Orbit|Expanded, Mixed|-|
node.orbit/ap|TreeItem|Apoapsis|On|-|
node.orbit/pe|TreeItem|Periapsis|None|-|
[TreeCollection`1 1]
tree|Tree|Items|None|-|
node.orbit|TreeItem|Orbit|On|-|
[TreeCollection`1 2]
tree|Tree|Items|None|-|
node.orbit|TreeItem|Orbit|Expanded, Mixed|-|
node.orbit/pe|TreeItem|Periapsis|None|-|
[ViewportModel 0]
plot|Figure|Altitude|None|-|
scroll|Slider|scroll Altitude|None|-|
[WindowFrameModel 0]
window|Window|Ascent Guidance|None|-|
[WindowFrameModel 1]
window|Window|Ascent Guidance|Grabbed|-|
[ZoomStepsModel 0]
in|Button|+|Disabled|-|
auto|Switch|Auto size|On|-|
out|Button|-|None|-|
[ZoomStepsModel 1]
in|Button|+|None|-|
auto|Switch|Auto size|None|-|
out|Button|-|Disabled|-|
[Extra 0]
group|Group|Mode|Disabled|-|
item.0|Radio|a|Disabled|F|Left,Right,Home,End,Enter,Space
item.1|Radio|b|On, Focus, Disabled|F|Left,Right,Home,End,Enter,Space
item.2|Radio|c|Disabled|F|Left,Right,Home,End,Enter,Space
[Extra 1]
group|ListBox|List|None|-|
item.0|Option|a|None|F|Up,Down,Home,End,Enter,Space
item.1|Option|b|On, Focus|F|Up,Down,Home,End,Enter,Space
item.2|Option|c|None|F|Up,Down,Home,End,Enter,Space
[Extra 2]
dec|Button|decrease Alt|None|-|
field|SpinButton|Alt|Disabled|F|Up,Down,PageUp,PageDown
inc|Button|increase Alt|None|-|
[Extra 3]
button|ComboBox|Body|Disabled|-|
[Extra 4]
switch|Switch|Auto|On, Disabled|-|
[Extra 5]
checkbox|CheckBox|Auto|On|-|
[Extra 6]
group|Group|Mode|Disabled|-|
position.0|Radio|Off|Disabled|-|
position.1|Radio|Auto|On, Disabled|-|
position.2|Radio|On|Disabled|-|
[Extra 7]
slider|Slider|Opacity|Disabled|-|
[Extra 8]
field|TextBox|Altitude|Focus|F|Enter,Escape
[Extra 9]
dialog|Dialog|Delete window?|None|-|
confirm|Button|Delete|None|F|Enter,Escape,Tab,Left,Right
other|Button|Keep|None|F|Enter,Escape,Tab,Left,Right
cancel|Button|Cancel|Focus|F|Enter,Escape,Tab,Left,Right
";

        // what the part props change on purpose, besides an option's or a radio's Focus now being Highlighted
        private static readonly Dictionary<string, PartFlags> Fixes = new Dictionary<string, PartFlags>
        {
            // a disabled stepper's − and + are disabled with its field
            ["Extra 2/dec"] = PartFlags.Disabled,
            ["Extra 2/inc"] = PartFlags.Disabled,
            // a read-only value says so
            ["Extra 5/checkbox"] = PartFlags.ReadOnly
        };

        // a choice's entries (a segmented bar, tabs, a list box) show the keys' cursor only after a key: none of these samples had one
        private static bool NoCursorAtRest(string sample) =>
            sample.StartsWith("ChoiceModel ", StringComparison.Ordinal) || sample.StartsWith("TabPanelModel ", StringComparison.Ordinal)
            || sample == "Extra 0" || sample == "Extra 1";

        private static string Expected(string sample, string line)
        {
            string[] f = line.Split('|');
            var flags = (PartFlags)Enum.Parse(typeof(PartFlags), f[3]);
            if ((f[1] == "Radio" || f[1] == "Tab" || f[1] == "Option") && (flags & PartFlags.Focus) != 0)
                flags = flags & ~PartFlags.Focus | (NoCursorAtRest(sample) ? PartFlags.None : PartFlags.Highlighted);
            if (Fixes.TryGetValue(sample + "/" + f[0], out PartFlags add)) flags |= add;
            f[3] = flags.ToString();
            return string.Join("|", f);
        }

        [Fact]
        public void EveryDerivedDescriptionIsTheHandWrittenOneWithTheHighlightApartFromFocus()
        {
            var expected = new Dictionary<string, List<string>>();
            List<string> current = null;
            string sample = null;
            foreach (string raw in HandWritten.Replace("\r", "").Split('\n'))
            {
                if (raw.Length == 0) continue;
                if (raw[0] == '[')
                {
                    sample = raw.Substring(1, raw.Length - 2);
                    expected[sample] = current = new List<string>();
                    continue;
                }
                current.Add(Expected(sample, raw));
            }
            var wrong = new List<string>();
            int seen = 0;
            foreach (KeyValuePair<string, IDescribeParts> s in AllSamples())
            {
                seen++;
                Assert.True(expected.ContainsKey(s.Key), "no hand-written description of " + s.Key);
                string[] now = Format(s.Value).TrimEnd('\n').Split('\n');
                if (!now.SequenceEqual(expected[s.Key])) wrong.Add(s.Key + ":\n  " + string.Join("\n  ", now) + "\nexpected\n  " + string.Join("\n  ", expected[s.Key]));
            }
            Assert.Equal(expected.Count, seen);
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }

        private static readonly Type[] Declared =
        {
            typeof(ToggleModel), typeof(Switch3Model), typeof(ChoiceModel), typeof(SliderModel), typeof(TextFieldModel), typeof(InlineEditModel),
            typeof(StepperModel), typeof(ComboModel), typeof(PaletteModel), typeof(MenuModel), typeof(DialogModel), typeof(RangeSliderModel),
            typeof(ToggleGroupModel), typeof(PopoverModel), typeof(SplitButtonModel), typeof(MenubarModel)
        };

        [Fact]
        public void TheWidgetsWithAViewOnThePartBinderDeclareTheirParts()
        {
            foreach (Type t in Declared) Assert.True(typeof(IPartProps).IsAssignableFrom(t), t.Name + " declares no part props");
        }

        [Fact]
        public void ReadingEveryPartsFlagsAllocatesNothing()
        {
            foreach (KeyValuePair<string, IDescribeParts> s in AllSamples())
            {
                if (!(s.Value is IPartProps m)) continue;
                AssertionExtensions.ShouldNotAllocate(() =>
                {
                    for (int slot = 0; slot < m.SlotCount; slot++)
                    {
                        PartSlot unused = m.Slot(slot);
                        int n = m.ItemCount(slot);
                        for (int i = 0; i < n; i++) m.Flags(slot, i);
                    }
                    PartProps.RootFlags(m);
                });
            }
        }

        [Fact]
        public void ALabelIsAStringTheModelHoldsNotOneMadeWhenAsked()
        {
            foreach (KeyValuePair<string, IDescribeParts> s in AllSamples())
            {
                if (!(s.Value is IPartProps m)) continue;
                for (int slot = 0; slot < m.SlotCount; slot++)
                {
                    // a palette's status names its command, whose label the command makes (a description reads it, a binder doesn't)
                    if (m is PaletteModel && slot == PaletteModel.StatusSlot) continue;
                    int n = m.ItemCount(slot);
                    for (int i = 0; i < n; i++) Assert.Same(m.LabelOf(slot, i), m.LabelOf(slot, i));
                }
            }
        }

        [Fact]
        public void TheRootsFlagsAreTheControlsStateAndSayWhetherItCanBeUsed()
        {
            bool on = true;
            var c = new ChoiceModel(2, () => 0, i => { }) { EnabledWhen = () => on };
            Assert.True(PartProps.Enabled(c));
            on = false;
            Assert.Equal(PartFlags.Disabled, PartProps.RootFlags(c));
            Assert.False(PartProps.Enabled(c));
        }

        [Fact]
        public void APressOnADisabledPartDoesNothing()
        {
            int v = 0, calls = 0;
            var choice = new ChoiceModel(3, () => v, i => { v = i; calls++; }) { EnabledWhen = () => false };
            Assert.False(choice.Press(ChoiceModel.ItemSlot, 2, ChangeSource.Agent));
            var toggle = new ToggleModel(ToggleKind.Switch, () => false, (b, s) => calls++, () => false);
            Assert.False(toggle.Press(0, 0, ChangeSource.Agent));
            double added = 0;
            var stepper = new StepperModel(() => "1", (s, src) => { }, (d, src) => added += d, () => 1) { EnabledWhen = () => false };
            Assert.False(stepper.Press(StepperModel.IncSlot, 0, ChangeSource.Agent));
            Assert.Equal(0, calls);
            Assert.Equal(0, v);
            Assert.Equal(0, added);
        }

        [Fact]
        public void AStepperPartPressOnTheClassIsThePartIntent()
        {
            var added = new List<double>();
            var stepper = new StepperModel(() => "1", (s, src) => { }, (d, src) => added.Add(d), () => 5);
            Assert.True(stepper.Press(StepperModel.DecSlot, 0, ChangeSource.Agent));
            Assert.False(stepper.Press(StepperModel.FieldSlot, 0, ChangeSource.Agent));
            Assert.True(stepper.Press(StepperModel.IncSlot, 0, ChangeSource.Agent));
            Assert.Equal(new[] { -5.0, 5.0 }, added);
            Assert.Equal(ChangeSource.Agent, stepper.LastSource);
        }

        [Fact]
        public void APressRunsThePartsIntentWithItsSource()
        {
            int v = 0;
            var choice = new ChoiceModel(3, () => v, (i, s) => v = i);
            Assert.True(choice.Press(ChoiceModel.ItemSlot, 2, ChangeSource.Agent));
            Assert.Equal(2, v);
            Assert.Equal(ChangeSource.Agent, choice.LastSource);
            Assert.Equal(ChangeReason.ItemPress, choice.LastReason);

            bool on = false;
            var toggle = new ToggleModel(ToggleKind.Switch, () => on, (b, s) => on = b);
            Assert.True(toggle.Press(0, 0, ChangeSource.Agent));
            Assert.True(on);
            Assert.Equal(ChangeSource.Agent, toggle.LastSource);

            int at = 0;
            var sw3 = new Switch3Model(new[] { "Off", "Auto", "On" }, () => at, (x, s) => at = x);
            Assert.True(sw3.Press(Switch3Model.PositionSlot, 2, ChangeSource.Agent));
            Assert.Equal(2, at);

            double added = 0;
            IPartProps stepper = new StepperModel(() => "1", (s, src) => { }, (d, src) => added += d, () => 5);
            Assert.True(stepper.Press(StepperModel.DecSlot, 0, ChangeSource.Agent));
            Assert.Equal(-5, added);

            int body = 0;
            var combo = new ComboModel(() => body, (i, s) => body = i);
            combo.SetItems(new[] { "Kerbin", "Duna", "Mun" });
            combo.Open();
            Assert.True(combo.Press(ComboModel.RowSlot, 2, ChangeSource.Agent));
            Assert.Equal(2, body);
            Assert.Equal(ChangeSource.Agent, combo.LastSource);

            ChangeSource ran = ChangeSource.Program;
            var menu = new MenuModel();
            menu.Open("row", new[] { MenuEntry.Item("Copy", s => ran = s) }, 0);
            Assert.True(menu.Press(MenuModel.EntrySlot, 0, ChangeSource.Agent));
            Assert.Equal(ChangeSource.Agent, ran);

            var dialog = new DialogModel("Delete?", "Sure?");
            Assert.True(dialog.Press(DialogModel.StopSlot, 0, ChangeSource.Agent)); // Confirm, the first stop
            Assert.Equal(DialogResult.Confirmed, dialog.Result);
        }

        [Fact]
        public void APressOnAPartWithNoClickDoesNothing()
        {
            var combo = new ComboModel(() => 0, (i, s) => { });
            combo.SetItems(new[] { "Kerbin", "Duna" });
            Assert.False(combo.Press(ComboModel.ButtonSlot, 0, ChangeSource.Agent));
            Assert.False(combo.IsOpen);
            var slider = new SliderModel(() => 0.5f, (x, s) => { }, 0, 1);
            Assert.False(slider.Press(0, 0, ChangeSource.Agent));
            var prompt = new DialogModel("Rename", "Name:").MakePrompt("x");
            Assert.False(prompt.Press(DialogModel.StopSlot, 0, ChangeSource.Agent)); // the input
            Assert.Equal(DialogResult.None, prompt.Result);
        }

        [Fact]
        public void ThePartsVersionMovesWhenAnEnabledStateFlipsAtTheSyncAndOnlyThen()
        {
            bool on = true;
            int raised = 0;
            var choice = new ChoiceModel(3, () => 0, i => { }) { EnabledWhen = () => on };
            var toggle = new ToggleModel(ToggleKind.Switch, () => true, (b, s) => { }, () => on);
            var stepper = new StepperModel(() => "1", _ => { }, _ => { }, () => 1) { EnabledWhen = () => on };
            var combo = new ComboModel(() => 0, (i, s) => { }) { EnabledWhen = () => on };
            var models = new IPartProps[] { choice, toggle, stepper, combo };
            foreach (IPartProps m in models) m.PartsChanged += () => raised++;
            int[] before = models.Select(m => m.PartsVersion).ToArray();
            choice.Sync();
            toggle.Sync();
            stepper.Sync();
            combo.Sync();
            Assert.Equal(before, models.Select(m => m.PartsVersion).ToArray());
            Assert.Equal(0, raised);
            on = false;
            choice.Sync();
            toggle.Sync();
            stepper.Sync();
            combo.Sync();
            Assert.Equal(before.Select(b => b + 1).ToArray(), models.Select(m => m.PartsVersion).ToArray());
            Assert.Equal(4, raised);
            Assert.True(models.All(m => (PartProps.RootFlags(m) & PartFlags.Disabled) != 0 || m is StepperModel));
        }

        [Fact]
        public void ThePartsVersionMovesWithTheHighlightAndTheValueAtOnce()
        {
            int v = 0;
            var choice = new ChoiceModel(3, () => v, i => v = i);
            int version = choice.PartsVersion;
            choice.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.True(choice.PartsVersion > version);
            Assert.Equal(PartFlags.On | PartFlags.Highlighted, choice.Flags(ChoiceModel.ItemSlot, 1));

            var combo = new ComboModel(() => 0, (i, s) => { });
            combo.SetItems(new[] { "Kerbin", "Duna", "Mun" });
            combo.Open();
            version = combo.PartsVersion;
            combo.Handle(ScopeKeys.Down);
            Assert.True(combo.PartsVersion > version);
            Assert.Equal(PartFlags.Highlighted, combo.Flags(ComboModel.RowSlot, 1));
            Assert.Equal(PartFlags.On, combo.Flags(ComboModel.RowSlot, 0));
        }

        [Fact]
        public void ASyncThatSeesNoChangeAllocatesNothing()
        {
            int v = 1;
            var choice = new ChoiceModel(3, () => v, i => v = i) { EnabledWhen = () => true };
            var toggle = new ToggleModel(ToggleKind.Switch, () => true, (b, s) => { });
            var sw3 = new Switch3Model(new[] { "a", "b", "c" }, () => 1, (x, s) => { });
            var slider = new SliderModel(() => 0.5f, (x, s) => { }, 0, 1);
            var stepper = new StepperModel(() => "1", _ => { }, _ => { }, () => 1);
            var field = new TextFieldModel(() => "1", (s, src) => { }, TextCommit.AsTyped);
            var combo = new ComboModel(() => v, (i, s) => { });
            combo.SetItems(new[] { "Kerbin", "Duna" });
            var dialog = new DialogModel("Delete?", "Sure?");
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                choice.Sync();
                toggle.Sync();
                sw3.Sync();
                slider.Sync();
                stepper.Sync();
                field.Sync();
                combo.Sync();
                dialog.Sync();
            });
        }

        [Fact]
        public void ADialogsSyncAsksItsValidatorOnlyWhenTheInputMoved()
        {
            int asked = 0;
            DialogModel d = new DialogModel("Rename", "Name:").MakePrompt("x", s =>
            {
                asked++;
                return s.Length > 0;
            });
            d.Sync();
            int before = asked, version = d.PartsVersion;
            for (int i = 0; i < 10; i++) d.Sync();
            Assert.Equal(before, asked);
            d.Input = "";
            Assert.True(d.Sync());
            Assert.True(d.PartsVersion > version);
            Assert.Equal(PartFlags.Disabled, d.Flags(DialogModel.StopSlot, 1) & PartFlags.Disabled); // Confirm, after the input
        }

        [Fact]
        public void ADescriptionNamesARepeatedSlotsPartsByIndexOrByTheSlotsNamer()
        {
            var slot = new PartSlot("item", PartRole.Radio, true);
            Assert.Equal("item.3", slot.PartName(3));
            Assert.Equal("item", new PartSlot("item", PartRole.Radio).PartName(3));
            Assert.Equal("entry3", new PartSlot("entry", PartRole.MenuItem, true, false, null, i => "entry" + i).PartName(3));
        }

        [Fact]
        public void TheClockMovesOnlyWhenTheStampChanges()
        {
            var c = new PartsClock();
            int raised = 0;
            c.Changed += () => raised++;
            Assert.False(c.Touch(5)); // the first stamp is where it starts
            Assert.False(c.Touch(5));
            Assert.True(c.Touch(6));
            Assert.Equal(1, c.Version);
            c.Bump();
            Assert.Equal(2, c.Version);
            Assert.Equal(2, raised);
        }
    }
}
