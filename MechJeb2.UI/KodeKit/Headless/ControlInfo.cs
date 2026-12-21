#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>
    /// One control of a window as an agent, a test or an accessibility tree sees it, read from its commit target and the model that
    /// draws it (<see cref="CommitTarget.Model"/>): what kind of control it is, its label and description, its value, its entries and
    /// the actions it takes.
    /// <list type="bullet">
    /// <item>The kind comes from the model when there is one (a <see cref="ToggleModel"/> is a switch or a check box, a
    /// <see cref="ChoiceModel"/> a choice, tabs or a list), else from the target's widget kind.</item>
    /// <item>The label is the model's (as shown), else the target's own, shown through the path's <see cref="CommitPath.ShowLabel"/>;
    /// the description is the target's
    /// (<see cref="CommitTarget.Description"/>, the control's tooltip in KodeKit).</item>
    /// <item>The actions are the model's verbs: flip and set for a switch, select for one of several, nudge and set for a stepper, set
    /// for a field or a slider, next and previous for an arrow selector.</item>
    /// <item>Made when asked: it allocates, so it is never made per frame.</item>
    /// </list>
    /// </summary>
    [NotAWidget("data: one control as an agent sees it, read from its target and model")]
    public sealed class ControlInfo
    {
        /// <summary>switch, checkbox, choice, tabs, list, switch3, stepper, text, inline, combo, slider, cycle, grid, chip, items, colour, or the widget kind in lower case.</summary>
        public string Kind;

        /// <summary>The control's label as shown (null: none).</summary>
        public string Label;

        /// <summary>What the control does (null: no tooltip).</summary>
        public string Description;

        /// <summary>The value as text (a choice: its entry's text; a switch: true or false).</summary>
        public string Value;

        /// <summary>The entries of a choice, a drop-down or a three-way switch (null for the others).</summary>
        public string[] Items;

        /// <summary>The rows a list's add takes from (its registry), for a list (null for the others).</summary>
        public string[] Sources;

        /// <summary>The actions the control takes.</summary>
        public string[] Actions;

        /// <summary>False while the model refuses a change (a disabled control).</summary>
        public bool Enabled = true;

        /// <summary>
        /// The error a form shows under the control (<see cref="FieldError.Shown"/>: its validator's text once the field is touched), or
        /// for a form the form-wide error; null when there is none. Optional: protocol 2 holds without it.
        /// </summary>
        public string Error;

        /// <summary>The target's widget kind (<see cref="CommitTarget.Kind"/>).</summary>
        public string Widget;

        /// <summary>The target's id (<see cref="CommitTarget.Id"/>; null: none) and its key in this window instance.</summary>
        public string Id, Key;

        static readonly string[] SwitchActions = { "flip", "set" };
        static readonly string[] SelectActions = { "select" };
        static readonly string[] CycleActions = { "select", "next", "previous" };
        static readonly string[] StepperActions = { "nudge", "set" };
        static readonly string[] SetActions = { "set" };
        static readonly string[] SelectAndSetActions = { "select", "set" };
        static readonly string[] TimeActions = { "nudge", "set" };
        static readonly string[] ColourActions = { "set", "channel" };
        static readonly string[] ListActions = { "select", "move", "add" };
        static readonly string[] FormActions = { "apply", "revert", "defaults" };
        static readonly string[] NoActions = new string[0];

        /// <summary>The model whose state a target's control shows: a tab panel's tab list (the tabs' items, shown entry and presses), else its model.</summary>
        internal static object Drawn(CommitTarget t) => t.Model is TabPanelModel panels ? panels.Tabs : t.Model;

        /// <summary>The control behind <paramref name="t"/>.</summary>
        public static ControlInfo Of(CommitTarget t) => Of(t, t?.Description, t?.Key, null);

        /// <summary>
        /// <see cref="Of(CommitTarget)"/> with the description and key given (a caller that keeps them: the one is looked up, the other
        /// made, on each read), written into <paramref name="into"/> when given (every field set again), so a caller that reads the
        /// same control often keeps one.
        /// </summary>
        public static ControlInfo Of(CommitTarget t, string description, string key, ControlInfo into)
        {
            if (t == null) throw new ArgumentNullException(nameof(t));
            ControlInfo c = into ?? new ControlInfo();
            c.Kind = c.Label = c.Value = c.Error = null;
            c.Items = c.Sources = c.Actions = null;
            c.Enabled = true;
            c.Widget = t.Kind;
            c.Id = t.Id;
            c.Key = key;
            c.Description = description;
            object v = t.Read();
            switch (Drawn(t))
            {
                case ToggleModel m:
                    c.Kind = ToggleName(m);
                    c.Label = m.Label;
                    c.Value = m.On ? "true" : "false";
                    c.Actions = SwitchActions;
                    break;
                case Switch3Model m:
                    c.Kind = "switch3";
                    c.Label = m.Label;
                    c.Items = m.Names;
                    c.Value = m.ShownName;
                    c.Actions = SelectActions;
                    break;
                case ChoiceModel m when IsCountOnly(t):
                    // an arrow selector or a selection grid: a host picks by "#n" (the entries are not listed) and sees the raw value
                    c.Kind = KindOf(t.Kind);
                    c.Label = m.Label;
                    c.Value = Text(v);
                    c.Actions = ActionsOf(c.Kind);
                    break;
                case ChoiceModel m:
                    c.Kind = m.ItemRole == PartRole.Tab ? "tabs" : m.ItemRole == PartRole.Option ? "list" : "choice";
                    c.Label = m.Label;
                    c.Items = m.ItemLabels;
                    c.Value = ItemText(m.ItemLabels, m.Shown);
                    c.Actions = SelectActions;
                    break;
                case StepperModel m:
                    c.Kind = "stepper";
                    c.Label = m.Label;
                    c.Value = m.Text;
                    c.Actions = StepperActions;
                    break;
                case InlineEditModel m:
                    c.Kind = "inline";
                    c.Label = m.Label;
                    c.Value = m.Value;
                    c.Actions = SetActions;
                    break;
                case NumberModel m:
                    c.Kind = "number";
                    c.Label = m.Label;
                    c.Value = m.Shown;
                    c.Actions = m.Step > 0 ? StepperActions : SetActions;
                    break;
                case TextFieldModel m:
                    c.Kind = "text";
                    c.Label = m.Label;
                    c.Value = m.Value;
                    c.Actions = SetActions;
                    break;
                case TimeFieldModel m:
                    c.Kind = "time";
                    c.Label = m.Label;
                    c.Value = m.ShownText;
                    c.Actions = TimeActions;
                    break;
                case ComboModel m:
                    c.Kind = "combo";
                    c.Label = m.Label;
                    c.Items = m.Entries;
                    // chips: the entries chosen; a free text: the text; else the entry the value picks
                    c.Value = m.MultiSelect ? ChipsText(m) : m.FreeText ? m.Text : v is int i ? ItemText(c.Items, i) : Text(v);
                    c.Actions = m.FreeText ? SelectAndSetActions : SelectActions;
                    break;
                case ToggleGroupModel m:
                    c.Kind = "toggles";
                    c.Label = m.Label;
                    c.Items = m.ItemLabels;
                    c.Value = m.NamesText;
                    c.Actions = SelectAndSetActions;
                    break;
                case SliderModel m:
                    c.Kind = "slider";
                    c.Label = m.Label;
                    c.Value = m.Shown.ToString("G4", CultureInfo.InvariantCulture);
                    c.Actions = SetActions;
                    break;
                case RangeSliderModel m:
                    c.Kind = "range";
                    c.Label = m.Label;
                    // "low..high", as "set" takes it back
                    c.Value = m.Shown.Low.ToString("G4", CultureInfo.InvariantCulture) + ".." + m.Shown.High.ToString("G4", CultureInfo.InvariantCulture);
                    c.Actions = SetActions;
                    break;
                case ColorModel m:
                    c.Kind = "colour";
                    c.Label = m.Label;
                    // the live colour (the target's getter, not the model's last sync), written as Unity's Color writes it, which "set" takes back
                    c.Value = v is StyleColor sc ? ColorModel.ToText(sc) : Text(v);
                    c.Actions = ColourActions;
                    break;
                case FormModel m:
                    c.Kind = "form";
                    c.Label = m.Label;
                    // clean or dirty (validity is not in the value: the error says what refuses, and Apply's refusal why), the form-wide
                    // error when shown, else the first field's
                    c.Value = m.Dirty ? "dirty" : "clean";
                    c.Error = m.FormErrorShown ?? FirstShown(m);
                    c.Actions = FormActions;
                    break;
                case ListEdits e:
                    c.Kind = "items";
                    c.Items = e.Rows();
                    c.Sources = e.SourceRows();
                    int sel = e.Selected?.Invoke() ?? -1;
                    c.Value = c.Items != null && sel >= 0 && sel < c.Items.Length ? c.Items[sel] : "";
                    c.Actions = ListActions;
                    break;
                default:
                    c.Kind = KindOf(t.Kind);
                    c.Value = Text(v);
                    c.Actions = ActionsOf(c.Kind);
                    break;
            }
            // a field of a form: the error its form shows under it
            if (t.FormError != null) c.Error = t.FormError.Shown;
            // whether it can be used: its root part's Disabled, the flag its view paints (one source of truth)
            if (t.Model is IPartProps parts) c.Enabled = PartProps.Enabled(parts);
            // a widget with no model (a chip, an arrow selector, a selection grid, a list): the target's label, as shown
            if (string.IsNullOrEmpty(c.Label)) c.Label = t.Label != null && t.Path.ShowLabel != null ? t.Path.ShowLabel(t.Label) ?? t.Label : t.Label;
            return c;
        }

        // the first field's shown error (null: none)
        static string FirstShown(FormModel m)
        {
            for (int i = 0; i < m.Fields.Count; i++)
            {
                string e = m.Fields[i].Error.Shown;
                if (e != null) return e;
            }
            return null;
        }

        /// <summary>
        /// The kind <see cref="Of"/> gives <paramref name="t"/>, read from its model alone: nothing is formatted or listed (a change
        /// feed records it on every commit, a slider's drag included).
        /// </summary>
        public static string KindOf(CommitTarget t)
        {
            if (t == null) return "";
            switch (Drawn(t))
            {
                case FormModel _: return "form";
                case ToggleModel m: return ToggleName(m);
                case Switch3Model _: return "switch3";
                case ChoiceModel _ when IsCountOnly(t): return KindOf(t.Kind);
                case ChoiceModel m: return m.ItemRole == PartRole.Tab ? "tabs" : m.ItemRole == PartRole.Option ? "list" : "choice";
                case StepperModel _: return "stepper";
                case InlineEditModel _: return "inline";
                case NumberModel _: return "number";
                case TextFieldModel _: return "text";
                case TimeFieldModel _: return "time";
                case ComboModel _: return "combo";
                case ToggleGroupModel _: return "toggles";
                case SliderModel _: return "slider";
                case RangeSliderModel _: return "range";
                case ColorModel _: return "colour";
                case ListEdits _: return "items";
                default: return KindOf(t.Kind);
            }
        }

        // a multi-select drop-down's chips as text, in the order they were chosen
        static string ChipsText(ComboModel m)
        {
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; i < m.ChipCount; i++) parts.Add(m.ChipText(i));
            return string.Join(", ", parts);
        }

        static string ToggleName(ToggleModel m) => m.Kind == ToggleKind.CheckBox ? "checkbox" : m.Kind == ToggleKind.Chip ? "chip" : "switch";

        // an arrow selector and a selection grid are choices on a model, listed to a host as they were without one
        static bool IsCountOnly(CommitTarget t) => t.Kind == "ArrowSelector" || t.Kind == "SelectionGrid";

        static string KindOf(string widget)
        {
            switch (widget)
            {
                case "ArrowSelector": return "cycle";
                case "SelectionGrid": return "grid";
                case "Chip": return "chip";
                case "ItemList": return "items";
                case "ColorPicker": return "colour";
                default: return (widget ?? "").ToLowerInvariant();
            }
        }

        static string[] ActionsOf(string kind)
        {
            switch (kind)
            {
                case "chip": return SwitchActions;
                case "cycle": return CycleActions;
                case "grid": return SelectActions;
                case "colour": return NoActions;
                default: return NoActions;
            }
        }

        static string ItemText(string[] items, int i) =>
            items != null && i >= 0 && i < items.Length ? items[i] : i.ToString(CultureInfo.InvariantCulture);

        static string Text(object v)
        {
            if (v == null) return "";
            if (v is bool b) return b ? "true" : "false";
            if (v is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return v.ToString();
        }
    }
}
