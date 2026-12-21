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
    /// <summary>
    /// One part identity (ui-sdk's <c>data-slot</c>): each model's slot names the style part its widget paints it with
    /// (<see cref="PartSlot.Style"/>), and the description, the binder and the agent bridge read that one name.
    /// </summary>
    public class PartIdentityTests
    {
        private static IEnumerable<IPartProps> Models()
        {
            foreach (Func<IDescribeParts[]> make in PatternChecksTests.Samples.Values)
                foreach (IDescribeParts d in make())
                    if (d is IPartProps m)
                        yield return m;
            // the looks a view gives a choice's or a toggle group's items (ItemStyle)
            foreach (string s in new[] { StyleParts.Segment, StyleParts.Tab, StyleParts.Pill, StyleParts.Button, StyleParts.ListRow })
                yield return new ChoiceModel(3, () => 0, i => { }) { ItemStyle = s };
            yield return new ToggleGroupModel(3) { ItemStyle = StyleParts.Chip };
        }

        // the parts a view paints with no slot of their own: a title bar's, a list's header and branch rows, the followers and marks a
        // slot's own part carries (painted from the same flags: a pip's empty track under its fill), the key chip, the busy meter
        // (GaugeModel has no part props)
        private static readonly string[] ViewOnly =
        {
            StyleParts.ButtonSelected, StyleParts.TitleIcon, StyleParts.TitleClose, StyleParts.TitleBox, StyleParts.HeaderButton, StyleParts.TreeBranch,
            StyleParts.SwitchKnob, StyleParts.TabAttention, StyleParts.TabLine, StyleParts.PaletteBar, StyleParts.ComboCheck, StyleParts.MenuBar,
            StyleParts.Pip, StyleParts.Spinner, StyleParts.TreeCheck, StyleParts.TreeCheckTick, StyleParts.TreeCheckDash, StyleParts.Kbd,
            StyleParts.BusyBar, StyleParts.FieldText,
            // a chosen grid cell or the current waypoint (a selection grid's choice declares it per instance), a chip's legend dot, an
            // inline edit's text, a table's cells (TableModel has no part props)
            StyleParts.ButtonChosen, StyleParts.ChipDot, StyleParts.InlineText, StyleParts.TableCell,
            // the toned parts: a tone is the part's variant, not a flag, and StatusModel's one slot paints both a bar and a text
            StyleParts.Status, StyleParts.StatusEdge, StyleParts.Badge, StyleParts.ToneText, StyleParts.ButtonToneText
        };

        [Fact]
        public void EverySlotsStyleIsAStylePartWithRulesInEverySkin()
        {
            List<StyleSheet> sheets = Skins.All();
            var wrong = new List<string>();
            foreach (IPartProps m in Models())
                for (int s = 0; s < m.SlotCount; s++)
                {
                    string style = m.Slot(s).Style;
                    if (style == null) continue;
                    if (!StyleParts.All.Contains(style)) wrong.Add(m.GetType().Name + "/" + m.Slot(s).Name + ": " + style + " is no StyleParts name");
                    foreach (StyleSheet sheet in sheets)
                        if (!sheet.Styles(style))
                            wrong.Add(m.GetType().Name + "/" + m.Slot(s).Name + ": " + style + " has no rule in " + sheet.Name);
                }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong.Distinct()));
        }

        [Fact]
        public void EveryStylePartIsSomeSlotsStyleOrPaintedByAViewOnly()
        {
            var styles = new HashSet<string>();
            foreach (IPartProps m in Models())
                for (int s = 0; s < m.SlotCount; s++)
                    if (m.Slot(s).Style != null)
                        styles.Add(m.Slot(s).Style);
            string[] orphans = StyleParts.All.Where(p => !styles.Contains(p) && !ViewOnly.Contains(p)).ToArray();
            Assert.True(orphans.Length == 0, "style parts no slot declares and not view-only: " + string.Join(", ", orphans));
            string[] both = ViewOnly.Where(styles.Contains).ToArray();
            Assert.True(both.Length == 0, "view-only parts a slot declares (take them off the list): " + string.Join(", ", both));
        }

        // each model's slots and their style parts as declared (a slot with none: "~"), the shared slots of a default instance
        private const string Declared = @"BreadcrumbModel: breadcrumb=~ crumb=crumb more=crumb
ButtonModel: button=button hold=hold-fill
CanvasModel: canvas=canvas-area node=canvas-node link=canvas-link port=canvas-port
ChoiceModel: group=~ item=segmented
ColorModel: picker=~ area=~ hue=~ swatch=~ bar=~ preset=swatch recent=swatch
ComboModel: button=combo-caret filter=~ list=~ row=combo-row chip=combo-chip status=list-status
DialogModel: dialog=~ stop=focus-frame
FilePickerModel: tree=~ node=list-row path=~ confirm=button
FoldModel: header=fold-header panel=~
FormModel: form=~ error=~ apply=button revert=button defaults=button
InlineEditModel: readout=~ field=field
InputLockModel: input-lock=~
MenuModel: menu=~ entry=list-row.menu submenu=~
MenubarModel: menubar=~ trigger=list-row.menu
NumberModel: field=field
PaletteModel: palette=~ query=~ results=~ result=list-row.palette status=~
PipsModel: pips=~ pip=pip-fill
PopoverModel: trigger=button panel=~
RangeSliderModel: slider=range-slider thumb=range-thumb track=~
ResizeModel: grip=~
ScrollAreaModel: viewport=~ scrollbar=~ jump=~
SliderModel: slider=slider
SplitButtonModel: button=button arrow=button
SplitModel: split=~ panel=~ handle=split-handle
StatusModel: status=~
StepperModel: dec=stepper-button field=stepper-field inc=stepper-button scrub=~
Switch3Model: group=~ position=switch
TabPanelModel: group=~ item=segmented panel=~
TextFieldModel: field=field
TimeFieldModel: field=field segment.y=~ segment.d=~ segment.h=~ segment.m=~ segment.s=~
ToggleGroupModel: group=~ item=segmented
ToggleModel: switch=switch
ToolbarModel: toolbar=~ danger=button.danger normal=button.normal primary=button.primary
TooltipModel: trigger=~ tip=~
TreeCollection`1: tree=~ node=list-row
WindowFrameModel: window=~";

        [Fact]
        public void EachModelDeclaresTheStylePartItsWidgetPaints()
        {
            var lines = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (Func<IDescribeParts[]> make in PatternChecksTests.Samples.Values)
            {
                // the sample with the most slots (a colour picker with its swatches)
                IPartProps m = make().OfType<IPartProps>().OrderByDescending(p => p.SlotCount).FirstOrDefault();
                if (m == null) continue;
                var sb = new StringBuilder(m.GetType().Name).Append(':');
                for (int s = 0; s < m.SlotCount; s++)
                {
                    PartSlot slot = m.Slot(s);
                    if (slot == null) continue;
                    sb.Append(' ').Append(slot.Name).Append('=').Append(slot.Style ?? "~");
                }
                lines[m.GetType().Name] = sb.ToString();
            }
            string now = string.Join("\n", lines.Values);
            Assert.True(Declared.Replace("\r", "") == now, "the declared styles are now:\n" + now);
        }

        [Fact]
        public void ADescriptionCarriesEachPartsStyle()
        {
            var combo = new ComboModel(() => 0, (i, s) => { }) { Label = "Body" };
            combo.SetItems(new[] { "Kerbin", "Duna" });
            combo.Open(ChangeSource.Pointer);
            var parts = new List<PartDescription>();
            combo.Describe(parts);
            Assert.Equal(StyleParts.ComboCaret, parts.Single(p => p.Name == "button").Style);
            Assert.Equal(StyleParts.ComboRow, parts.Single(p => p.Name == "option.1").Style);
            Assert.Null(parts.Single(p => p.Name == "list").Style);

            var tabs = new ChoiceModel(2, () => 0, i => { }) { ItemRole = PartRole.Tab, ItemStyle = StyleParts.Tab, ItemLabels = new[] { "a", "b" } };
            parts.Clear();
            tabs.Describe(parts);
            Assert.Equal(StyleParts.Tab, parts.Single(p => p.Name == "item.1").Style);
            Assert.Equal(PartRole.Tab, parts.Single(p => p.Name == "item.1").Role);
        }

        [Fact]
        public void AViewsItemStyleKeepsTheSharedSlotsRoleAndKeysAndIsMadeOnce()
        {
            var plain = new ChoiceModel(3, () => 0, i => { });
            var pills = new ChoiceModel(3, () => 0, i => { }) { ItemStyle = StyleParts.Pill };
            PartSlot shared = plain.Slot(ChoiceModel.ItemSlot), mine = pills.Slot(ChoiceModel.ItemSlot);
            Assert.NotSame(shared, mine);
            Assert.Equal(StyleParts.Pill, mine.Style);
            Assert.Equal(shared.Name, mine.Name);
            Assert.Equal(shared.Role, mine.Role);
            Assert.Same(shared.Keys, mine.Keys);
            Assert.Equal(shared.Focusable, mine.Focusable);
            Assert.Equal(shared.Repeated, mine.Repeated);
            Assert.Same(mine, pills.Slot(ChoiceModel.ItemSlot));
            AssertionExtensions.ShouldNotAllocate(() => pills.Slot(ChoiceModel.ItemSlot));
            // a new role makes it again, on the new shared slot
            pills.ItemRole = PartRole.Option;
            PartSlot option = pills.Slot(ChoiceModel.ItemSlot);
            Assert.Equal(PartRole.Option, option.Role);
            Assert.Equal(StyleParts.Pill, option.Style);
            // no part on screen: no style
            var arrows = new ChoiceModel(3, () => 0, i => { }) { ItemStyle = null };
            Assert.Null(arrows.Slot(ChoiceModel.ItemSlot).Style);
            // a button drawn as a list row
            var row = new ButtonModel(() => { }) { Style = StyleParts.ListRow };
            Assert.Equal(StyleParts.ListRow, row.Slot(0).Style);
            Assert.Equal(StyleParts.Button, new ButtonModel(() => { }).Slot(0).Style);
            Assert.Equal(StyleParts.HoldFill, row.Slot(ButtonModel.HoldSlot).Style);
        }

        private sealed class Tagged : IPartPaint, IBoundPart
        {
            public IPartProps Model;
            public int Slot = -1, Item = -1;

            public void SetWidgetFlags(StyleFlags set, StyleFlags mask) { }

            public void BoundTo(IPartProps model, int slot, int item)
            {
                Model = model;
                Slot = slot;
                Item = item;
            }
        }

        [Fact]
        public void TheBinderTellsEachPaintedPartWhichPartOfWhichModelItShows()
        {
            var combo = new ComboModel(() => 0, (i, s) => { }) { Label = "Body" };
            combo.SetItems(new[] { "Kerbin", "Duna", "Eve" });
            combo.Open(ChangeSource.Pointer);
            var caret = new Tagged();
            var rows = new[] { new Tagged(), new Tagged(), new Tagged() };
            var binder = new PartBinder(combo).Bind(ComboModel.ButtonSlot, 0, caret).BindRows(ComboModel.RowSlot, i => i < rows.Length ? rows[i] : null);
            Assert.Same(combo, caret.Model);
            Assert.Equal(ComboModel.ButtonSlot, caret.Slot);
            Assert.Equal("button", combo.Slot(caret.Slot).PartName(caret.Item));
            for (int i = 0; i < rows.Length; i++)
            {
                Assert.Equal(ComboModel.RowSlot, rows[i].Slot);
                Assert.Equal("option." + i, combo.Slot(rows[i].Slot).PartName(rows[i].Item));
            }
            // a pooled row painted for another item now shows that item
            binder.PaintItem(ComboModel.RowSlot, 2, rows[0]);
            Assert.Equal(2, rows[0].Item);
            // and a repaint tags allocating nothing
            AssertionExtensions.ShouldNotAllocate(binder.Repaint);
        }
    }
}
