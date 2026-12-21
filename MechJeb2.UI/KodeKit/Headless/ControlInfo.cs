#if !CSHARP_7_3
#nullable disable
#endif
using System;

namespace KodeKit.Headless
{
    /// <summary>
    /// One control of a window as an agent, a test or an accessibility tree sees it, read from its commit target and the model that
    /// draws it (<see cref="CommitTarget.Model"/>): what kind of control it is, its label and description, its value, its entries and
    /// the actions it takes.
    /// <list type="bullet">
    /// <item>The model says what it is (<see cref="IAgentControl.Read"/>: a <see cref="ToggleModel"/> is a switch or a check box, a
    /// <see cref="ChoiceModel"/> a choice, tabs or a list); a target with no such model is listed by its widget kind.</item>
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

        /// <summary>The values the control takes, as text ("0..100"; null: none given).</summary>
        public string Range;

        /// <summary>The text shown is one the control doesn't take (a field's draft that doesn't parse).</summary>
        public bool Invalid;

        /// <summary>The target's widget kind (<see cref="CommitTarget.Kind"/>).</summary>
        public string Widget;

        /// <summary>The target's id (<see cref="CommitTarget.Id"/>; null: none) and its key in this window instance.</summary>
        public string Id, Key;

        /// <summary>The model whose state a target's control shows: a tab panel's tab list (the tabs' items, shown entry and presses), else its model.</summary>
        internal static object Drawn(CommitTarget t) => t.Model is TabPanelModel panels ? panels.Tabs : t.Model;

        /// <summary>What the bridge asks for <paramref name="t"/>'s control: the model it draws, when that model declares it (null: none).</summary>
        public static IAgentControl AgentOf(CommitTarget t) => t == null ? null : Drawn(t) as IAgentControl;

        /// <summary>Every field back to a reset control's: no kind, label, value, entries, actions, range or error; enabled.</summary>
        public void Clear()
        {
            Kind = Label = Value = Error = Range = null;
            Items = Sources = Actions = null;
            Invalid = false;
            Enabled = true;
        }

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
            c.Clear();
            c.Widget = t.Kind;
            c.Id = t.Id;
            c.Key = key;
            c.Description = description;
            IAgentControl model = AgentOf(t);
            if (model != null) model.Read(t, c);
            else
            {
                // no model that declares itself: the widget's kind and the raw value (a chip, an arrow selector, a list with no model)
                c.Kind = WidgetKind(t.Kind);
                c.Value = AgentControl.Text(t.Read());
                c.Actions = ActionsOf(c.Kind);
            }
            if (c.Actions == null) c.Actions = AgentControl.NoActions;
            // a field of a form: the error its form shows under it
            if (t.FormError != null) c.Error = t.FormError.Shown;
            // whether it can be used: its root part's Disabled, the flag its view paints (one source of truth)
            if (t.Model is IPartProps parts) c.Enabled = PartProps.Enabled(parts);
            // a widget with no model (a chip, an arrow selector, a selection grid, a list): the target's label, as shown
            if (string.IsNullOrEmpty(c.Label)) c.Label = t.Label != null && t.Path.ShowLabel != null ? t.Path.ShowLabel(t.Label) ?? t.Label : t.Label;
            return c;
        }

        /// <summary>
        /// The kind <see cref="Of"/> gives <paramref name="t"/>, read from its model alone (<see cref="IAgentControl.Kind"/>): nothing is
        /// formatted or listed (a change feed records it on every commit, a slider's drag included).
        /// </summary>
        public static string KindOf(CommitTarget t)
        {
            if (t == null) return "";
            IAgentControl model = AgentOf(t);
            return model != null ? model.Kind(t) ?? WidgetKind(t.Kind) : WidgetKind(t.Kind);
        }

        // an arrow selector and a selection grid are choices on a model, listed to a host as they were without one
        internal static bool IsCountOnly(CommitTarget t) => t != null && (t.Kind == "ArrowSelector" || t.Kind == "SelectionGrid");

        /// <summary>The kind a widget with no model is listed as: its widget kind in lower case, or cycle, grid, chip, items, colour.</summary>
        internal static string WidgetKind(string widget)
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

        /// <summary>The actions of a widget with no model, by the kind <see cref="WidgetKind"/> gave it.</summary>
        internal static string[] ActionsOf(string kind)
        {
            switch (kind)
            {
                case "chip": return AgentControl.SwitchActions;
                case "cycle": return AgentControl.CycleActions;
                case "grid": return AgentControl.SelectActions;
                default: return AgentControl.NoActions;
            }
        }
    }
}
