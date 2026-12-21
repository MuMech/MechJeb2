/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// The widget state audit (reports/Widget state audit goal.md in MechJeb2_UI): every state a KodeKit widget's parts can reach,
    /// in every skin, must look different from the same state without it, and no state may leave a value behind when it ends.
    /// <list type="bullet">
    /// <item><see cref="Sites"/> is every place KodeKit paints a styled part: which flags reach it (its Selectable's pointer, focus and
    /// interactable, a binder's mask over its model's flags, a widget's own <c>Set</c>) and which channels its <c>StyledPart</c> writes
    /// (an image's fill, tint, sprite and visibility; labels' colour and weight; the opacity). <see cref="TheAuditTableListsEveryPaintingSite"/>
    /// fails when a new site appears in the sources, so it must be added here.</item>
    /// <item>A look is compared as painted: a colour at alpha 0, or a hidden image, draws nothing whatever its other values; a channel
    /// the part doesn't write is left out.</item>
    /// <item>Each open finding is in <see cref="Known"/>, each equality the skins mean in <see cref="ByDesign"/>: the test is green with
    /// those lists and fails when a finding appears or is fixed (take it out of the list).</item>
    /// </list>
    /// </summary>
    public class WidgetStateAuditTests
    {
        // the channels a StyledPart writes for its part: the image's (fill, tint, sprite, hidden), the labels' and icons' (colour,
        // weight); the opacity is always one (a CanvasGroup made when it first leaves 1)
        [Flags]
        private enum Ch { Alpha = 0, Image = 1, Text = 2 }

        private const StyleFlags H = StyleFlags.Hover, P = StyleFlags.Press, F = StyleFlags.Focus, O = StyleFlags.On, D = StyleFlags.Disabled,
            I = StyleFlags.Invalid, L = StyleFlags.Highlighted, B = StyleFlags.Busy, N = StyleFlags.None;

        private const StyleFlags Selectable = H | P | F | D, Pointer = H | P, Persistent = O | I | L | B, All = StyleStates.FromModel;

        private sealed class Site
        {
            public string Widget, Part, Source;
            public Ch Channels;

            // the flags the part's Selectable gives it (pointer, focus, interactable with its CanvasGroups), or only the pointer's
            public StyleFlags Own;

            // the flags its model or widget raises for it, and the binder's mask over them
            public StyleFlags Raised, Mask;

            // the binder writes the control's interactable from Disabled (a Disabled the mask leaves out still shows through it)
            public bool Control;

            // a follower: its owner's flags without the pointer's (the widget's first site is its owner)
            public bool Follower;

            public StyleFlags Reach;

            // the flags something outside the sheet shows (the theme's own transition, a selection bar, a knob's place, a field's text
            // colour): checked in game only
            public StyleFlags Outside;
            public string OutsideNote;

            public Site Shows(StyleFlags f, string note)
            {
                Outside = f;
                OutsideNote = note;
                return this;
            }
        }

        private const string ThemeTransition = "the theme's own transition on the button", FieldText = "EditField's text in the bad tone",
            ThemeTransitionBox = "the theme's own transition on the box", ThemeTransitionField = "the theme's own transition on the field",
            FieldLooks = "the theme's own transition on the field; its frame shows Focus, its text part Invalid";

        private static Site S(string widget, string part, Ch ch, StyleFlags own, StyleFlags raised, StyleFlags mask, string source, bool control = false) =>
            new Site { Widget = widget, Part = part, Channels = ch, Own = own, Raised = raised, Mask = mask, Control = control, Source = source };

        private static Site Follow(string widget, string part, Ch ch, string source) =>
            new Site { Widget = widget, Part = part, Channels = ch, Follower = true, Source = source };

        private const Ch IT = Ch.Image | Ch.Text, Img = Ch.Image, Txt = Ch.Text;

        /// <summary>Every place KodeKit paints a styled part (MechJeb2.UI/KodeKit, at dev 65ea5c8d), grouped by the widget it belongs to.</summary>
        private static readonly Site[] Sites =
        {
            // buttons: a plain one's look is the theme's, its "button" part only fades it (Fade); a role makes the part whole
            S("Button (plain)", StyleParts.Button, Ch.Alpha, Selectable, N, N, "KodeWindow.cs Button: StyledPart.Fade").Shows(H | P, ThemeTransition),
            S("Button (Normal role)", StyleParts.ButtonNormal, IT, Selectable, N, N, "KodeWindow.Layouts.cs RolePart (BindRole)"),
            S("Button (Primary)", StyleParts.ButtonPrimary, IT, Selectable, N, N, "KodeWindow.Layouts.cs RolePart"),
            S("Button (Danger)", StyleParts.ButtonDanger, IT, Selectable, N, N, "KodeWindow.Layouts.cs RolePart"),
            S("Button (Selected)", StyleParts.ButtonSelected, IT, Selectable, N, N, "KodeWindow.Layouts.cs RolePart (BindRole)"),
            S("Split button main", StyleParts.ButtonNormal, IT, Selectable, D, All | L, "KodeWindow.MenuWidgets.cs SplitButton", true),
            S("Split button arrow", StyleParts.ButtonNormal, IT, Selectable, L, All | L, "KodeWindow.MenuWidgets.cs SplitButton (Expanded as Highlighted)"),
            S("Popover trigger (plain button)", StyleParts.Button, Ch.Alpha, Selectable, L, All | L, "KodeWindow.MenuWidgets.cs Popover: the trigger's own Fade part").Shows(H | P, ThemeTransition),
            S("Popover trigger (role button)", StyleParts.ButtonNormal, IT, Selectable, L, All | L, "KodeWindow.MenuWidgets.cs Popover"),
            S("Hold-to-confirm button", StyleParts.Button, Ch.Alpha, Selectable, N, N, "KodeWindow.MenuWidgets.cs HoldButton: the button").Shows(H | P, ThemeTransition),
            S("Hold-to-confirm button", StyleParts.HoldFill, Img, N, O, O, "KodeWindow.MenuWidgets.cs HoldButton: HoldFill (On while held)"),
            S("Pending button", StyleParts.Button, Ch.Alpha, Selectable, N, N, "KodeWindow.Feedback.cs Pending: the button").Shows(H | P, ThemeTransition),
            S("Pending button", StyleParts.Spinner, Img, N, B, B, "KodeWindow.Feedback.cs Pending: its spinner (Busy)"),

            // switches: the track from the model (On, Disabled with its control), the knob follows
            S("Switch", StyleParts.Switch, Img, Selectable, O | D, All, "KodeWindow.Layouts.cs Switch", true),
            Follow("Switch", StyleParts.SwitchKnob, Img, "KodeWindow.Layouts.cs Switch: knob"),
            // Switch3's model reads its button, so its binder holds no control (Disabled is painted, never written back)
            S("Switch3", StyleParts.Switch, Img, Selectable, O | D, All, "KodeWindow.Layouts.cs Switch3 (On: right position)"),
            Follow("Switch3", StyleParts.SwitchKnob, Img, "KodeWindow.Layouts.cs Switch3: knob"),

            // a check box: its look is the theme's (Toggle style), its "check-box" part only fades the box with its tick (Fade)
            S("Check box", StyleParts.CheckBox, Ch.Alpha, Selectable, O | D, All, "KodeWindow.cs CheckBox: StyledPart.Fade, bound without its control")
                .Shows(H | P | O, ThemeTransitionBox + "; the toggle's tick shows On"),

            // a choice's cells and a toggle group's: On, Disabled (with the cell's button) and Highlighted (the keys' item) from the model
            S("Choice (Joined)", StyleParts.Segment, IT, Selectable, O | D | L, All, "KodeWindow.Layouts.cs Choice", true),
            S("Choice (Tabs)", StyleParts.Tab, IT, Selectable, O | D | L, All, "KodeWindow.Layouts.cs Choice", true),
            Follow("Choice (Tabs)", StyleParts.TabLine, Img, "KodeWindow.Layouts.cs Choice: underline"),
            S("Choice (Tabs, attention)", StyleParts.TabAttention, IT, Selectable, O | D | L, All, "KodeWindow.Layouts.cs Choice: attention(i)", true),
            Follow("Choice (Tabs, attention)", StyleParts.TabLine, Img, "KodeWindow.Layouts.cs Choice: underline"),
            S("Choice (Pills)", StyleParts.Pill, IT, Selectable, O | D | L, All, "KodeWindow.Layouts.cs Choice", true),
            S("Toggle group (Joined)", StyleParts.Segment, IT, Selectable, O | D | L, All, "KodeWindow.Choices.cs ToggleGroup", true),
            S("Toggle group (Chips)", StyleParts.Chip, IT, Selectable, O | D | L, All, "KodeWindow.Choices.cs ToggleGroup", true),
            S("Chip", StyleParts.Chip, IT, Selectable, O | D, All, "KodeWindow.Layouts.cs Chip (binder without its control)"),
            Follow("Chip", StyleParts.ChipDot, Img, "KodeWindow.Layouts.cs Chip: the legend dot (its series colour its own fill)"),
            // a selection grid's cells: the plain button's look and fade, the fill green on the chosen one (PaintFill)
            S("Selection grid", StyleParts.ButtonChosen, Img, Selectable, O | D, All, "KodeWindow.cs SelectionGrid: the cell's Fade part with PaintFill", true)
                .Shows(H | P, ThemeTransition),

            // a stepper: its field (the field's Invalid is its text part's, from the field's own model) and its two buttons; the
            // stepper's binder paints the three parts and writes their controls' interactable from the model's Disabled
            S("Stepper field", StyleParts.StepperField, Img, Selectable, D | I, All, "KodeWindow.Layouts.cs Stepper: field", true).Shows(I, FieldText),
            S("Stepper button", StyleParts.StepperButton, IT, Selectable, D, All, "KodeWindow.Layouts.cs StepButton", true),

            // title-bar buttons
            S("Title icon", StyleParts.TitleIcon, IT, Selectable, N, N, "KodeWindow.Layouts.cs TitleButton"),
            S("Title close", StyleParts.TitleClose, IT, Selectable, N, N, "KodeWindow.Layouts.cs TitleButton (close)"),
            S("Title box", StyleParts.TitleBox, IT, Selectable, N, N, "KodeWindow.Layouts.cs TitleButton (its part set to title-box)"),
            S("Canvas node remove", StyleParts.TitleClose, IT, Selectable, N, N, "NodeCanvas.cs MakeRemove"),

            // list rows: On from the row's own model (mask On); Disabled from the button's interactable (#2874)
            S("List row", StyleParts.ListRow, IT, Selectable, O, O, "KodeWindow.cs ListRow"),
            S("Header button", StyleParts.HeaderButton, IT, Selectable, O, O, "KodeWindow.cs HeaderButton"),
            S("Tree row (branch)", StyleParts.TreeBranch, IT, Selectable, O, O, "TreeList.cs Bind: a branch's row").Shows(O, "the row's SelectBar"),
            S("File picker row", StyleParts.ListRow, IT, Selectable, O | D, O, "FilePicker.cs Build: mask On over the picker's node flags"),
            S("Palette result", StyleParts.PaletteRow, IT, Selectable, L | D, All, "CommandPalette.cs: rows bound without their control"),
            Follow("Palette result", StyleParts.PaletteBar, Img, "CommandPalette.cs: bar"),
            S("Menu entry", StyleParts.MenuEntry, IT, Selectable, O | D | L, All | L, "MenuPopup.cs: entry (Expanded as Highlighted)", true),
            S("Menu entry", StyleParts.MenuBar, Img, N, O | D | L, All | L, "MenuPopup.cs: its bar, bound beside the entry"),
            S("Menu bar trigger", StyleParts.MenuEntry, IT, Selectable, D | L, All | L, "KodeWindow.MenuWidgets.cs MenuBar trigger", true),
            S("Breadcrumb crumb", StyleParts.Crumb, IT, Selectable, O | D, All, "Breadcrumb.cs: crumbs (On: the place now)", true),
            S("Breadcrumb more", StyleParts.Crumb, IT, Selectable, D | L, All | L, "Breadcrumb.cs: the … crumb (Expanded as Highlighted)", true),

            // the focus frame: an edit field's (Set) and a dialog stop's (mask Focus; Confirm's Disabled through its button)
            // an edit field: its model's Focus and Invalid (mask F | I; Disabled is the field's own) paint its fade part, its text part
            // (Invalid: the bad tone) and its frame (Focus), made the first time the model is focused
            S("Edit field", StyleParts.Field, Ch.Alpha, Selectable, F | I, F | I, "EditField.cs: StyledPart.Fade, BindField").Shows(H | P | F | I, FieldLooks),
            S("Edit field", StyleParts.FieldText, Txt, N, F | I, F | I, "EditField.cs BindField: the field's text"),
            S("Edit field", StyleParts.FocusFrame, Img, N, F | I, F | I, "EditField.cs BindField: the frame (Focus)"),
            // an inline edit's text: Focus while editing, Invalid with it (set in the window's sync)
            S("Inline edit", StyleParts.InlineText, Txt, N, F | I, F | I, "InlineEdit.cs: the text (Look sets Focus while editing, Invalid with it)"),
            // a table's cells: the row of now (Set)
            S("Table cell", StyleParts.TableCell, Txt, N, L, L, "TableGrid.cs: cells (Highlighted: the row of now)"),
            // the tones: no flag, the part's name is its tone's variant (StyleParts.Toned), switched when the tone changes
            S("Status bar", StyleParts.Status, Img, N, N, N, "KodeWindow.Layouts.cs StatusBar: the tint (its tone's variant)"),
            S("Status bar", StyleParts.StatusEdge, Img, N, N, N, "KodeWindow.Layouts.cs StatusBar: the edge (its tone's variant)"),
            S("Badge", StyleParts.Badge, IT, N, N, N, "KodeWindow.Layouts.cs Badge: the pill and its text (its tone's variant)"),
            S("Tone text", StyleParts.ToneText, Txt, N, N, N, "KodeWindow.Layouts.cs TonePart: a toned text (its tone's variant)"),
            S("Tone text (button)", StyleParts.ButtonToneText, Txt, N, N, N, "KodeWindow.Layouts.cs TonePart: a button's toned text"),
            S("Dialog button", StyleParts.FocusFrame, Img, N, F | D, F, "Dialog.cs: stop frames (mask Focus), Confirm's interactable", true),
            S("Dialog button", StyleParts.ButtonPrimary, IT, Selectable, N, N, "Dialog.cs: the stop's button"),
            S("Dialog input", StyleParts.FocusFrame, Img, N, F | I, F, "Dialog.cs: the input's frame (mask Focus; Invalid is EditField's text colour)").Shows(I, FieldText),

            // drop-downs: rows (their sprite, fill and label: the skin's button keeps its pointer states), the multi-select's check,
            // its chips and the status line
            S("Drop-down row", StyleParts.ComboRow, IT, Pointer, O | L, All, "ComboBox.cs: rows (On: the value now)").Shows(H | P, ThemeTransition),
            S("Drop-down row (multi)", StyleParts.ComboRow, IT, Pointer, O | L, All, "ComboBox.cs: rows (On: picked)").Shows(H | P, ThemeTransition),
            Follow("Drop-down row (multi)", StyleParts.ComboCheck, Img, "ComboBox.cs: check"),
            S("Drop-down chip", StyleParts.ComboChip, IT, Selectable, D, All, "ComboBox.cs: chips (bound without their control)"),
            S("Drop-down status", StyleParts.ListStatus, Txt, N, I, All, "ComboBox.cs: status line (Invalid: failed)"),
            S("Drop-down caret", StyleParts.ComboCaret, Img, N, I, All, "ComboBox.cs: the button's caret (Invalid: the list failed)"),
            S("Drop-down spinner", StyleParts.Spinner, Img, N, B, All, "ComboBox.cs ListStates: the button's spinner (Busy: the list is loading)"),
            S("List status", StyleParts.ListStatus, Txt, N, I, I, "VirtualList.cs: statusPart.Set(Invalid)"),

            // a range slider: the root's fade (Disabled from the model and from the groups above, FollowGroups), the thumbs'
            // Highlighted (the keys' thumb), the pointer's states on a thumb
            S("Range slider", StyleParts.RangeSlider, Ch.Alpha, D, D, All, "KodeWindow.Numbers.cs RangeSlider: root"),
            S("Range thumb", StyleParts.RangeThumb, Img, Pointer, L, All, "KodeWindow.Numbers.cs RangeSlider: thumbs"),

            // a slider: its handle painted as a range thumb from the slider's root (the whole slider takes the pointer), the root fading it all
            S("Slider", StyleParts.Slider, Img, Selectable, D, All, "KodeWindow.cs Slider: the handle, StyledPart.Add on the root (binder without its control)"),

            // a folding section's chevron: right while folded, down while open (Expanded as Highlighted)
            S("Fold section", StyleParts.FoldHeader, Img, N, L, All | L, "KodeWindow.Layouts.cs FoldSection: chevron"),

            // an action bar's buttons: Disabled read from each button (no control), painted on its role part by emphasis
            S("Action bar button", StyleParts.ButtonPrimary, IT, Selectable, D, All, "KodeWindow.Layouts.cs ActionBarRow (BindRows)"),

            // feedback
            S("Busy meter", StyleParts.BusyBar, Img, N, B, B, "KodeWindow.Feedback.cs BusyMeter: driver Set(Busy)"),
            S("Spinner", StyleParts.Spinner, Img, N, B, B, "KodeWindow.Feedback.cs Spinner"),
            S("Pips", StyleParts.Pip, Img, N, N, N, "KodeWindow.Feedback.cs Pips: track"),
            S("Pips", StyleParts.PipFill, Img, N, O, O, "KodeWindow.Feedback.cs Pips: fill (On: full or half)"),
            S("Colour swatch", StyleParts.Swatch, Img, Selectable, D, All, "Graphs.cs ColorPicker swatches (ColorModel's Disabled)", true),
            S("Key chip", StyleParts.Kbd, IT, N, N, N, "KodeWindow.MenuWidgets.cs KbdChip"),

            // a split's handles: the pointer's, and Disabled from the model and from the groups above (FollowGroups)
            S("Split handle", StyleParts.SplitHandle, Img, Pointer | D, D, All, "KodeWindow.Split.cs: handles"),

            // a tree's check boxes: On (all), Mixed painted as Highlighted (some); its press Selectable
            S("Tree check box", StyleParts.TreeCheck, Img, Selectable, O | L, All, "TreeList.cs MakeCheck (FromCheck)"),
            Follow("Tree check box", StyleParts.TreeCheckTick, Img, "TreeList.cs MakeCheck: tick"),
            Follow("Tree check box", StyleParts.TreeCheckDash, Img, "TreeList.cs MakeCheck: dash"),

            // a node canvas: nodes Disabled from the groups above (FollowGroups) and with the canvas; ports fade with their node
            S("Canvas area", StyleParts.CanvasArea, Img, N, N, N, "NodeCanvas.cs: background"),
            S("Canvas node", StyleParts.CanvasNode, IT, Pointer | D, O | D, All, "NodeCanvas.cs: nodes (On: selected; Disabled with the canvas)"),
            S("Canvas port", StyleParts.CanvasPort, Img, Pointer, O, All, "NodeCanvas.cs: ports (On: a link starts here)"),
            S("Canvas link", StyleParts.CanvasLink, Img, N, O, All, "NodeCanvas.cs: links (On: selected; Set at make)")
        };

        static WidgetStateAuditTests()
        {
            var owners = new Dictionary<string, Site>();
            foreach (Site s in Sites)
            {
                if (s.Follower) continue;
                if (!owners.ContainsKey(s.Widget)) owners[s.Widget] = s;
                StyleFlags fromModel = s.Raised & s.Mask;
                s.Reach = s.Own | fromModel;
            }
            foreach (Site s in Sites.Where(x => x.Follower))
                s.Reach = owners[s.Widget].Reach & ~Pointer;
        }

        // ---- painted looks ----

        private static string Q(float v) => Math.Round(v, 2).ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>What a part paints in a look, through the channels its StyledPart writes: equal strings draw the same pixels.</summary>
        private static string Painted(StyleLook l, Ch ch)
        {
            float alpha = l.SetsAlpha ? l.Alpha : 1;
            var sb = new StringBuilder();
            sb.Append("a").Append(Q(alpha));
            if (alpha <= 0.004f) return "nothing";
            if ((ch & Ch.Image) != 0)
            {
                StyleColor c = l.Fill * l.Tint;
                float a = c.A * alpha;
                if (l.SetsHidden && l.Hidden || a <= 0.004f) sb.Append(" img:none");
                else
                    sb.Append(" img:").Append(l.SetsSprite ? l.Sprite ?? "solid" : "own").Append(' ').Append(Q(c.R)).Append(',').Append(Q(c.G)).Append(',')
                        .Append(Q(c.B)).Append(',').Append(Q(c.A));
            }
            if ((ch & Ch.Text) != 0)
            {
                sb.Append(" text:").Append(l.SetsText ? Q(l.Text.R) + "," + Q(l.Text.G) + "," + Q(l.Text.B) + "," + Q(l.Text.A) : "own");
                sb.Append(l.SetsBold ? l.Bold ? " bold" : " regular" : " own-weight");
            }
            return sb.ToString();
        }

        private static IEnumerable<Site> SitesOf(string widget) => Sites.Where(s => s.Widget == widget);

        private static string Painted(StyleSheet sheet, string widget, StyleFlags state) =>
            string.Join(" | ", SitesOf(widget).Select(s => s.Part + "=" + Painted(sheet.Resolve(s.Part, state & s.Reach), s.Channels)));

        private static StyleFlags ReachOf(string widget) => SitesOf(widget).Aggregate(N, (f, s) => f | s.Reach);

        private static IEnumerable<StyleFlags> Bits(StyleFlags f)
        {
            for (int b = 1; b < StyleStates.Count; b <<= 1)
                if (((int)f & b) != 0)
                    yield return (StyleFlags)b;
        }

        private static IEnumerable<StyleFlags> Subsets(StyleFlags f)
        {
            // every subset of f's bits, the empty one first
            int m = (int)f;
            var list = new List<StyleFlags>();
            for (int s = m;; s = (s - 1) & m)
            {
                list.Add((StyleFlags)s);
                if (s == 0) break;
            }
            return list.OrderBy(x => StyleStates.Bits(x)).ThenBy(x => (int)x);
        }

        private static string Name(StyleFlags f) => f == N ? "rest" : f.ToString().Replace(", ", "|");

        /// <summary>
        /// Each state change a widget can make, in every skin: a flag added over a base state. The bases are the model's lasting states
        /// (On, Invalid, Highlighted, Busy and their pairs), also while disabled; Press is tried over Hover, as the pointer gives it.
        /// </summary>
        private static IEnumerable<(string widget, StyleFlags from, StyleFlags to, string flag)> Changes()
        {
            foreach (string widget in Sites.Select(s => s.Widget).Distinct())
            {
                StyleFlags reach = ReachOf(widget);
                var bases = Subsets(reach & Persistent).ToList();
                foreach (StyleFlags b in bases)
                foreach (StyleFlags x in Bits(reach & ~b))
                {
                    if (x == P) yield return (widget, b | H, b | H | P, "Press");
                    else yield return (widget, b, b | x, Name(x));
                }
                // what a disabled widget still has to show: which item is on, which one the keys are on, a refused or busy value
                if ((reach & D) != 0)
                    foreach (StyleFlags b in bases)
                    foreach (StyleFlags x in Bits(reach & Persistent & ~b))
                        yield return (widget, b | D, b | D | x, Name(x) + " while Disabled");
            }
        }

        private sealed class Audit
        {
            // "widget: flag over state" → the skins it is invisible in
            public readonly SortedDictionary<string, SortedSet<string>> Invisible = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            public readonly SortedSet<string> Stuck = new SortedSet<string>(StringComparer.Ordinal);
            public readonly SortedSet<string> Gaps = new SortedSet<string>(StringComparer.Ordinal);
            public readonly SortedDictionary<string, string> Matrix = new SortedDictionary<string, string>(StringComparer.Ordinal);
        }

        private static Audit Run()
        {
            var audit = new Audit();
            // the four skins; COMPACT's sheets are their skins' (SkinsTests checks it), so they add nothing here
            List<StyleSheet> sheets = Skins.Names.Select(Skins.For).ToList();
            foreach ((string widget, StyleFlags from, StyleFlags to, string flag) in Changes())
            {
                string key = widget + ": " + flag + " over " + Name(from & ~D & ~H) + ((from & H) != 0 && flag == "Press" ? " (hovered)" : "");
                Site outside = SitesOf(widget).FirstOrDefault(s => (s.Outside & (to & ~from)) != 0);
                if (outside != null)
                {
                    audit.Matrix[key] = "in game: " + outside.OutsideNote;
                    continue;
                }
                var bad = new List<string>();
                foreach (StyleSheet sheet in sheets)
                    if (Painted(sheet, widget, from) == Painted(sheet, widget, to))
                        bad.Add(sheet.Name);
                audit.Matrix[key] = bad.Count == 0 ? "pass" : bad.Count == sheets.Count ? "unchanged" : "unchanged in " + string.Join(", ", bad);
                if (bad.Count > 0) audit.Invisible[key] = new SortedSet<string>(bad, StringComparer.Ordinal);
            }

            // a value one reachable state sets and another doesn't stays painted after the state that set it ends
            foreach (Site s in Sites)
            foreach (StyleSheet sheet in sheets)
            {
                List<StyleFlags> states = Subsets(s.Reach).ToList();
                void Check(string what, Func<StyleLook, bool> sets)
                {
                    List<StyleFlags> setting = states.Where(f => sets(sheet.Resolve(s.Part, f))).ToList();
                    if (setting.Count == 0 || setting.Count == states.Count) return;
                    audit.Stuck.Add(s.Widget + " (" + s.Part + "): " + what + " set in " + Name(setting.First()) + ", not at " +
                                    Name(states.First(f => !setting.Contains(f))) + ": it stays when the state ends");
                }
                Check("opacity", l => l.SetsAlpha);
                if ((s.Channels & Ch.Text) != 0)
                {
                    Check("text colour", l => l.SetsText);
                    Check("text weight", l => l.SetsBold);
                }
                if ((s.Channels & Ch.Image) != 0)
                {
                    Check("visibility", l => l.SetsHidden);
                    Check("sprite", l => l.SetsSprite);
                }
            }

            // a flag the model raises that the binder's mask drops (a Disabled whose control the binder turns off still shows)
            foreach (Site s in Sites.Where(x => !x.Follower))
            {
                StyleFlags dropped = s.Raised & ~s.Mask & ~s.Own & ~s.Outside;
                if (s.Control) dropped &= ~D;
                if ((s.Raised & D & ~s.Mask) != 0 && !s.Control) dropped |= D;
                if (dropped != N) audit.Gaps.Add(s.Widget + " (" + s.Part + "): " + Name(dropped) + " raised by the model, never painted");
            }
            return audit;
        }

        // ---- the lists: open findings, and the equalities the skins mean ----

        /// <summary>The findings open on dev: each one a state that doesn't show, a value left behind, or a flag never painted.</summary>
        private static readonly string[] Known =
        {
            "invisible: Canvas node remove: Press over rest (hovered)",
            "invisible: Canvas port: Hover over On",
            "invisible: Canvas port: Press over On (hovered)",
            "invisible: Canvas port: Press over rest (hovered)",
            "invisible: Chip: Press over On (hovered)",
            "invisible: Chip: Press over rest (hovered)",
            "invisible: Choice (Pills): Press over Highlighted (hovered)",
            "invisible: Choice (Pills): Press over rest (hovered)",
            "invisible: Choice (Tabs): Highlighted over On",
            "invisible: Choice (Tabs): Highlighted over rest",
            "invisible: Choice (Tabs): Highlighted while Disabled over On",
            "invisible: Choice (Tabs): Highlighted while Disabled over rest",
            "invisible: Choice (Tabs, attention): Highlighted over On",
            "invisible: Choice (Tabs, attention): Highlighted over rest",
            "invisible: Choice (Tabs, attention): Highlighted while Disabled over On",
            "invisible: Choice (Tabs, attention): Highlighted while Disabled over rest",
            "invisible: Colour swatch: Press over rest (hovered)",
            "invisible: Menu bar trigger: Hover over Highlighted",
            "invisible: Menu bar trigger: Press over Highlighted (hovered)",
            "invisible: Menu entry: Hover over Highlighted",
            "invisible: Menu entry: Hover over On|Highlighted",
            "invisible: Menu entry: Press over Highlighted (hovered)",
            "invisible: Menu entry: Press over On|Highlighted (hovered)",
            "invisible: Popover trigger (plain button): Highlighted over rest",
            "invisible: Popover trigger (plain button): Highlighted while Disabled over rest",
            "invisible: Popover trigger (role button): Highlighted while Disabled over rest",
            "invisible: Split button arrow: Highlighted while Disabled over rest",
            "invisible: Title close: Press over rest (hovered)",
            "invisible: Title icon: Press over rest (hovered)",
            "invisible: Toggle group (Chips): Press over Highlighted (hovered)",
            "invisible: Toggle group (Chips): Press over On (hovered)",
            "invisible: Toggle group (Chips): Press over On|Highlighted (hovered)",
            "invisible: Toggle group (Chips): Press over rest (hovered)",
            "invisible: Tree check box: Hover over Highlighted",
            "invisible: Tree check box: Hover over On",
            "invisible: Tree check box: Hover over On|Highlighted",
            "invisible: Tree check box: Press over Highlighted (hovered)",
            "invisible: Tree check box: Press over On (hovered)",
            "invisible: Tree check box: Press over On|Highlighted (hovered)",
            "invisible: Tree check box: Press over rest (hovered)",
            "gap: File picker row (list-row): Disabled raised by the model, never painted"
        };

        /// <summary>
        /// The equalities the skins mean (Skins' summary): a focused part keeps its tint at rest (uGUI's selected is the button just
        /// clicked); the user decides whether they stay.
        /// </summary>
        private static readonly string[] ByDesign =
        {
            "invisible: Action bar button: Focus over rest",
            "invisible: Check box: Focus over On",
            "invisible: Stepper field: Focus over Invalid",
            "invisible: Breadcrumb crumb: Focus over On",
            "invisible: Breadcrumb crumb: Focus over rest",
            "invisible: Breadcrumb more: Focus over Highlighted",
            "invisible: Breadcrumb crumb: Hover over On",
            "invisible: Breadcrumb crumb: Press over On (hovered)",
            "invisible: Breadcrumb more: Focus over rest",
            "invisible: Button (Danger): Focus over rest",
            "invisible: Button (Normal role): Focus over rest",
            "invisible: Button (Primary): Focus over rest",
            "invisible: Button (Selected): Focus over rest",
            "invisible: Button (plain): Focus over rest",
            "invisible: Selection grid: Focus over On",
            "invisible: Selection grid: Focus over rest",
            // the edit starting shows in the field itself; its text keeps the read-out's colour where a skin's field text is the text
            "invisible: Inline edit: Focus over rest",
            "invisible: Inline edit: Focus over Invalid",
            "invisible: Canvas node remove: Focus over rest",
            "invisible: Check box: Focus over rest",
            "invisible: Chip: Focus over On",
            "invisible: Chip: Focus over rest",
            "invisible: Choice (Joined): Focus over Highlighted",
            "invisible: Choice (Joined): Focus over On",
            "invisible: Choice (Joined): Focus over On|Highlighted",
            "invisible: Choice (Joined): Focus over rest",
            "invisible: Choice (Pills): Focus over Highlighted",
            "invisible: Choice (Pills): Focus over On",
            "invisible: Choice (Pills): Focus over On|Highlighted",
            "invisible: Choice (Pills): Focus over rest",
            "invisible: Choice (Tabs): Focus over Highlighted",
            "invisible: Choice (Tabs): Focus over On",
            "invisible: Choice (Tabs): Focus over On|Highlighted",
            "invisible: Choice (Tabs): Focus over rest",
            "invisible: Choice (Tabs): Hover over Highlighted",
            "invisible: Choice (Tabs): Hover over On",
            "invisible: Choice (Tabs): Hover over On|Highlighted",
            "invisible: Choice (Tabs): Hover over rest",
            "invisible: Choice (Tabs): Press over Highlighted (hovered)",
            "invisible: Choice (Tabs): Press over On (hovered)",
            "invisible: Choice (Tabs): Press over On|Highlighted (hovered)",
            "invisible: Choice (Tabs): Press over rest (hovered)",
            "invisible: Choice (Tabs, attention): Focus over Highlighted",
            "invisible: Choice (Tabs, attention): Focus over On",
            "invisible: Choice (Tabs, attention): Focus over On|Highlighted",
            "invisible: Choice (Tabs, attention): Focus over rest",
            "invisible: Choice (Tabs, attention): Hover over Highlighted",
            "invisible: Choice (Tabs, attention): Hover over On",
            "invisible: Choice (Tabs, attention): Hover over On|Highlighted",
            "invisible: Choice (Tabs, attention): Hover over rest",
            "invisible: Choice (Tabs, attention): Press over Highlighted (hovered)",
            "invisible: Choice (Tabs, attention): Press over On (hovered)",
            "invisible: Choice (Tabs, attention): Press over On|Highlighted (hovered)",
            "invisible: Choice (Tabs, attention): Press over rest (hovered)",
            "invisible: Drop-down chip: Focus over rest",
            "invisible: File picker row: Focus over On",
            "invisible: File picker row: Focus over rest",
            "invisible: Header button: Focus over On",
            "invisible: Header button: Focus over rest",
            "invisible: Hold-to-confirm button: Focus over On",
            "invisible: Hold-to-confirm button: Focus over rest",
            "invisible: List row: Focus over On",
            "invisible: List row: Focus over rest",
            "invisible: Menu bar trigger: Focus over Highlighted",
            "invisible: Menu bar trigger: Focus over rest",
            "invisible: Menu entry: Focus over Highlighted",
            "invisible: Menu entry: Focus over On",
            "invisible: Menu entry: Focus over On|Highlighted",
            "invisible: Menu entry: Focus over rest",
            "invisible: Palette result: Focus over Highlighted",
            "invisible: Palette result: Focus over rest",
            "invisible: Pending button: Focus over Busy",
            "invisible: Pending button: Focus over rest",
            "invisible: Popover trigger (plain button): Focus over Highlighted",
            "invisible: Popover trigger (plain button): Focus over rest",
            "invisible: Popover trigger (role button): Focus over Highlighted",
            "invisible: Popover trigger (role button): Focus over rest",
            "invisible: Split button arrow: Focus over Highlighted",
            "invisible: Split button arrow: Focus over rest",
            "invisible: Slider: Focus over rest",
            "invisible: Split button main: Focus over rest",
            "invisible: Stepper button: Focus over rest",
            "invisible: Stepper field: Focus over rest",
            "invisible: Switch3: Focus over On",
            "invisible: Switch3: Focus over rest",
            "invisible: Switch: Focus over On",
            "invisible: Switch: Focus over rest",
            "invisible: Title box: Focus over rest",
            "invisible: Title close: Focus over rest",
            "invisible: Title icon: Focus over rest",
            "invisible: Toggle group (Chips): Focus over Highlighted",
            "invisible: Toggle group (Chips): Focus over On",
            "invisible: Toggle group (Chips): Focus over On|Highlighted",
            "invisible: Toggle group (Chips): Focus over rest",
            "invisible: Toggle group (Joined): Focus over Highlighted",
            "invisible: Toggle group (Joined): Focus over On",
            "invisible: Toggle group (Joined): Focus over On|Highlighted",
            "invisible: Toggle group (Joined): Focus over rest",
            "invisible: Tree check box: Focus over Highlighted",
            "invisible: Tree check box: Focus over On",
            "invisible: Tree check box: Focus over On|Highlighted",
            "invisible: Tree check box: Focus over rest",
            "invisible: Tree row (branch): Focus over On",
            "invisible: Tree row (branch): Focus over rest"
        };

        // a focused part keeps its tint at rest (Skins: uGUI's selected is the button just clicked); the breadcrumb's place now is plain
        // text, no link (Skins: crumb); a tab has no cell, so the pointer changes nothing (the chosen one's bold text and its underline say
        // which it is)
        private static bool IsByDesign(string finding) =>
            finding.StartsWith("invisible: ") && (finding.Contains(": Focus over ") ||
                                                  finding.StartsWith("invisible: Choice (Tabs") &&
                                                  (finding.Contains(": Hover over ") || finding.Contains(": Press over ")) ||
                                                  finding.StartsWith("invisible: Breadcrumb crumb: Hover over On") ||
                                                  finding.StartsWith("invisible: Breadcrumb crumb: Press over On"));

        private static List<string> Findings(Audit a) =>
            a.Invisible.Select(kv => "invisible: " + kv.Key + (kv.Value.Count == Skins.Names.Length ? "" : " [" + string.Join(", ", kv.Value) + "]"))
                .Concat(a.Stuck.Select(x => "stuck: " + x)).Concat(a.Gaps.Select(x => "gap: " + x)).ToList();

        [Fact]
        public void EveryStateOfEveryWidgetShowsAndGoesBackInEverySkinBarTheKnownFindings()
        {
            List<string> all = Findings(Run());
            List<string> design = all.Where(IsByDesign).ToList(), open = all.Where(f => !IsByDesign(f)).ToList();
            string Diff(IEnumerable<string> actual, IEnumerable<string> listed, string what)
            {
                string[] added = actual.Except(listed).ToArray(), gone = listed.Except(actual).ToArray();
                if (added.Length == 0 && gone.Length == 0) return "";
                return what + ": new (" + added.Length + "):\n  \"" + string.Join("\",\n  \"", added) + "\"\nno longer found (" + gone.Length + "):\n  \"" +
                       string.Join("\",\n  \"", gone) + "\"\n";
            }
            string msg = Diff(open, Known, "findings") + Diff(design, ByDesign, "by design");
            Assert.True(msg.Length == 0, msg);
        }

        [Fact]
        public void TheAuditTableCoversEveryStylePartAndNamesOnlyStyleParts()
        {
            string[] listed = Sites.Select(s => s.Part).Distinct().ToArray();
            Assert.Empty(StyleParts.All.Except(listed));
            Assert.Empty(listed.Except(StyleParts.All));
            // a follower's owner comes first in its widget
            foreach (Site f in Sites.Where(s => s.Follower))
                Assert.False(Sites.First(s => s.Widget == f.Widget).Follower, f.Widget);
        }

        // the painting sites per file: StyledPart.Add, Fade, FocusFrame, Follower, KodeWindow's Part helper, and every binder made
        private static readonly Dictionary<string, int> SitesPerFile = new Dictionary<string, int>
        {
            { "Breadcrumb.cs", 2 },
            { "ComboBox.cs", 7 },
            { "CommandPalette.cs", 2 },
            { "Dialog.cs", 2 },
            { "EditField.cs", 4 },
            { "FilePicker.cs", 1 },
            { "Graphs.cs", 1 },
            { "InlineEdit.cs", 1 },
            { "KodeWindow.Choices.cs", 1 },
            { "KodeWindow.Feedback.cs", 7 },
            { "KodeWindow.Forms.cs", 1 },
            { "KodeWindow.Layouts.cs", 21 },
            { "KodeWindow.MenuWidgets.cs", 6 },
            { "KodeWindow.Numbers.cs", 3 },
            { "KodeWindow.Split.cs", 2 },
            { "KodeWindow.cs", 8 },
            { "MenuPopup.cs", 2 },
            { "NodeCanvas.cs", 6 },
            // the binder's own bind: it adds the part a slot declares (PartSlot.Style), whose looks are its widget's sites above
            { "PartBinding.cs", 1 },
            { "TableGrid.cs", 1 },
            { "TreeList.cs", 4 },
            { "VirtualList.cs", 1 }
        };

        private static string UiFolder([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "MechJeb2.UI", "KodeKit"));

        [Fact]
        public void TheAuditTableListsEveryPaintingSite()
        {
            string ui = UiFolder();
            if (!Directory.Exists(ui)) return; // the sources are not next to this build
            var site = new Regex(@"StyledPart\.(Add|Fade|FocusFrame)\(|\.Follower\(|\bPart\([^)]*StyleParts|new (Headless\.)?PartBinder\(");
            var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string file in Directory.GetFiles(ui, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "Headless" + Path.DirectorySeparatorChar)) continue;
                int n = site.Matches(File.ReadAllText(file)).Count;
                if (n > 0) found[Path.GetFileName(file)] = n;
            }
            string actual = string.Join("\n", found.Select(kv => "{ \"" + kv.Key + "\", " + kv.Value + " },"));
            string listed = string.Join("\n", SitesPerFile.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => "{ \"" + kv.Key + "\", " + kv.Value + " },"));
            Assert.True(actual == listed,
                "the painting sites changed: add the new ones to Sites (or take out the gone ones), then update SitesPerFile to:\n" + actual);
        }

        /// <summary>Writes the audit's matrix (widget: state change → pass or unchanged, by skin) to WIDGET_AUDIT_OUT when it is set.</summary>
        [Fact]
        public void WritesTheMatrixWhenAsked()
        {
            string path = Environment.GetEnvironmentVariable("WIDGET_AUDIT_OUT");
            if (string.IsNullOrEmpty(path)) return;
            Audit a = Run();
            var sb = new StringBuilder();
            sb.AppendLine("| Widget: change | Classic, Flat, Glass, ZTheme |").AppendLine("|---|---|");
            foreach (KeyValuePair<string, string> kv in a.Matrix) sb.Append("| ").Append(kv.Key).Append(" | ").Append(kv.Value).AppendLine(" |");
            sb.AppendLine().AppendLine("Stuck:").AppendLine();
            foreach (string s in a.Stuck) sb.Append("- ").AppendLine(s);
            sb.AppendLine().AppendLine("Gaps:").AppendLine();
            foreach (string s in a.Gaps) sb.Append("- ").AppendLine(s);
            sb.AppendLine().AppendLine("Sites:").AppendLine();
            foreach (Site s in Sites)
                sb.Append("- ").Append(s.Widget).Append(" / ").Append(s.Part).Append(": reach ").Append(Name(s.Reach)).Append(" (").Append(s.Source).AppendLine(")");
            File.WriteAllText(path, sb.ToString());
        }
    }
}
