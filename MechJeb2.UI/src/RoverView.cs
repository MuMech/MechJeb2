using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleRoverWindow ("Rover Autopilot") in KodeKit.
    /// The registry items it draws (toggles, editable fields, values) are rebuilt from the same InfoItems.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleRoverWindow), Headless = true)]
    public class RoverView : KodeView
    {
        readonly MechJebModuleRoverWindow window;

        public RoverView(MechJebModuleRoverWindow window) : base(window) => this.window = window;

        protected override float MinWidth => 200;

        MechJebCore Core => window.Core;
        MechJebModuleRoverController Ap => window.autopilot;

        static bool Alt => GameSettings.MODIFIER_KEY.GetKey();

        bool HasTarget() => Core.Target != null && Core.Target.Target != null;

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            w.TitleButtonPart("?", window.OpenHelp);
            MechJebModuleCustomWindowEditor ed = Core.GetComputerModule<MechJebModuleCustomWindowEditor>();

            KodeWindow.Header(r, "#MechJeb_NewUI_RoverHeading"); //Heading
            RoverUi.ToggleRow(w, r, ed, "Toggle:RoverController.ControlHeading", () => Ap != null && Ap.ControlHeading);
            // steppers (Right Shift or Left Alt: ×10)
            RoverUi.StepperRow(w, r, ed, "Editable:RoverController.heading", d => Ap.heading.Val += d);

            RoverUi.ValueRow(w, r, ed, "Value:RoverController.headingErr", () => Ap?.headingErr ?? 0, "-180.0 °");
            KodeWindow.Header(r, "#MechJeb_NewUI_RoverSpeed"); //Speed
            RoverUi.ToggleRow(w, r, ed, "Toggle:RoverController.ControlSpeed", () => Ap != null && Ap.ControlSpeed);
            RoverUi.StepperRow(w, r, ed, "Editable:RoverController.speed", d => Ap.speed.Val += d);

            RoverUi.ValueRow(w, r, ed, "Value:RoverController.speedErr", () => Ap?.speedErr ?? 0, "-999.9 m/s");

            // the speed the controller asks for now (the setting, slowed for turns and slopes)
            IPart tgt = KodeWindow.Row(r);
            KodeWindow.Label(tgt, "#MechJeb_NewUI_RoverCommandedSpeed", true); //Commanded speed
            CharText tgtText = KodeWindow.LiveText(tgt, "000.0", false, out IPart tgtValue);
            KodeWindow.AlignRight(tgtValue);
            w.AddSync(() =>
            {
                tgtText.Clear().Append(Ap?.tgtSpeed ?? 0, 1);
                tgtText.Commit();
            });

            KodeWindow.Header(r, "#MechJeb_NewUI_RoverSafety"); //Safety
            RoverUi.ToggleRow(w, r, ed, "Toggle:RoverController.StabilityControl", () => Ap != null && Ap.StabilityControl);

            IPart eject = RoverUi.ToggleRow(w, r, ed, "Toggle:RoverController.BrakeOnEject", () => Ap != null && Ap.BrakeOnEject);
            if (eject != null) w.Visible(eject, () => !Core.Settings.HideBrakeOnEject);

            RoverUi.ToggleRow(w, r, ed, "Toggle:RoverController.BrakeOnEnergyDepletion", () => Ap != null && Ap.BrakeOnEnergyDepletion);
            IPart daylight = RoverUi.ToggleRow(w, r, ed, "Toggle:RoverController.WarpToDaylight", () => Ap != null && Ap.WarpToDaylight);
            if (daylight != null) w.Visible(daylight, () => Ap != null && Ap.BrakeOnEnergyDepletion);

            // "Waypoint  n of m", the target's buttons, then Drive / Stop and the waypoint list
            KodeWindow.Header(r, "#MechJeb_Rover_label2"); //Waypoints
            IPart index = KodeWindow.Row(r);
            KodeWindow.Label(index, "#MechJeb_NewUI_RoverWaypoint", true); //Waypoint
            CharText indexText = KodeWindow.LiveText(index, "000 of 000", false, out IPart indexValue);
            KodeWindow.AlignRight(indexValue);
            w.AddSync(() =>
            {
                indexText.Clear();
                if (Ap != null) indexText.AppendInt(Ap.WaypointIndex + 1).Append(" of ").AppendInt(Ap.Waypoints.Count);
                else indexText.Append("0 of 0");
                indexText.Commit();
            });

            IPart targets = KodeWindow.Row(r);
            KodeWindow.Button(targets, "#MechJeb_Rover_button1", () => window.ToTarget(Alt), true); // "To Target"
            KodeWindow.Button(targets, "#MechJeb_Rover_button2", window.AddTarget, true);          // "Add Target"
            w.Visible(targets, HasTarget);

            IPart drive = KodeWindow.Row(r);
            IPart go = KodeWindow.Button(drive, "#MechJeb_Rover_button3", () => window.Drive(Alt), ButtonRole.Primary, true); // "Drive"
            w.Visible(go, () => Ap != null && Ap.Waypoints.Count > 0 && (!Ap.ControlHeading || !Ap.ControlSpeed));
            IPart stop = KodeWindow.Button(drive, "#MechJeb_Rover_button4", window.Stop, ButtonRole.Danger, true); // "Stop"
            w.Visible(stop, () => Ap != null && Ap.Waypoints.Count > 0 && Ap.ControlHeading && Ap.ControlSpeed);
            KodeWindow.Button(drive, "#MechJeb_Rover_button5", window.ToggleWaypointWindow, true); // "Waypoints"
        }
    }

    /// <summary>Widget helpers shared by the rover and waypoint windows: registry items (InfoItems) and a scroll list.</summary>
    internal static class RoverUi
    {
        /// <summary>
        /// A button whose text changes (Alt held, state): the cell has a fixed width so the text never drives the layout. The text
        /// is a '#key' or a literal; a key's tooltip (key + "_tooltip") follows the text shown.
        /// </summary>
        public static IPart DynButton(KodeWindow w, IPart parent, Func<string> text, Action click, float width, bool flexible = false)
        {
            string shown = text();
            IPart part = KodeWindow.Button(parent, shown, click, flexible);
            if (KodeWindow.InHeadless(part))
            {
                // the node's text and tip follow the text shown (the width is the drawn cell's look)
                SpecNode node = part.Node;
                node.ReadsTip(() => TooltipTexts.For(shown));
                w.AddSync(() =>
                {
                    string s = text();
                    if ((object)s == shown || s == shown) return;
                    shown = s;
                    node.Text = KodeWindow.Loc(s);
                });
                w.OnRelocalize(() => node.Text = KodeWindow.Loc(shown));
                return part;
            }
            UIButton b = KodeWindow.ObjectOf(part).GetComponent<UIButton>();
            if (width > 0) b.PreferredWidth(width);
            TMP_Text label = b.GetComponentInChildren<TMP_Text>();
            label.raycastTarget = true;
            Tooltips.Add(label.gameObject, () => TooltipTexts.For(shown));
            w.AddSync(() =>
            {
                string s = text();
                if ((object)s == shown || s == shown) return;
                shown = s;
                b.Text(KodeWindow.Loc(s));
            });
            // after the label's own relocalize, which puts back the first text's key
            w.Behaviour.AddRelocalize(() => b.Text(KodeWindow.Loc(shown)));
            return part;
        }

        /// <summary>A button with left-aligned text whose colour follows a state (MechJeb's green "active" button style).</summary>
        public static UIButton StateButton(KodeWindow w, IPart parent, string text, Action click, Func<bool> active, bool flexible = true)
        {
            IPart part = KodeWindow.Button(parent, text, click, flexible);
            // in a headless window: the button's node (its tone and alignment are its look)
            if (KodeWindow.InHeadless(part)) return null;
            UIButton b = KodeWindow.ObjectOf(part).GetComponent<UIButton>();
            b.Content.ChildAlignment(TextAnchor.MiddleLeft);
            TMP_Text label = b.GetComponentInChildren<TMP_Text>();
            label.alignment = TextAlignmentOptions.Left;
            w.ToneText(label, () => active() ? KodeWindow.Tone.Good : KodeWindow.Tone.Normal, true);
            return b;
        }

        // ---- registry items (InfoItems) ----

        static InfoItem Find(MechJebModuleCustomWindowEditor ed, string id) => ed?.registry.Find(i => i.id == id);

        /// <summary>
        /// A ToggleInfoItem (its key as the label, so it follows a language switch); the
        /// value is read through <paramref name="get"/>, or the item's compiled getter. Returns its row.
        /// </summary>
        public static IPart ToggleRow(KodeWindow w, IPart parent, MechJebModuleCustomWindowEditor ed, string id, Func<bool> get = null)
        {
            if (!(Find(ed, id) is ToggleInfoItem item)) return null;
            IPart row = w.Toggle(parent, item.name, get ?? (() => item.Value), v => item.Value = v);
            KodeWindow.SwitchTooltip(row, item.localizedTooltip, true);
            return row;
        }

        /// <summary>An EditableInfoItem with nudges: label [−][field][+] unit; − and + add ∓1 (×10 with Right Shift or Left Alt).</summary>
        public static IPart StepperRow(KodeWindow w, IPart parent, MechJebModuleCustomWindowEditor ed, string id, Action<double> add)
        {
            if (!(Find(ed, id) is EditableInfoItem item) || item.Editable == null) return null;
            IEditable e = item.Editable;
            var parsed = e as EditableDoubleMult;
            IPart row = KodeWindow.Row(parent);
            IPart label = KodeWindow.Label(row, item.name, true);
            KodeWindow.Tooltip(label, item.localizedTooltip);
            w.Stepper(row, () => e.Text, s => e.Text = s, add, () => 1, Math.Max(item.width, 45),
                parsed != null ? (Func<bool>)(() => parsed.IsParsed) : null).Range(EditUi.Range(e));
            if (!string.IsNullOrEmpty(item.rightLabel)) KodeWindow.Label(row, item.rightLabel);
            return row;
        }

        /// <summary>An EditableInfoItem: label, field, right label. Returns the row so buttons can be added.</summary>
        public static IPart EditableRow(KodeWindow w, IPart parent, MechJebModuleCustomWindowEditor ed, string id)
        {
            if (!(Find(ed, id) is EditableInfoItem item) || item.Editable == null) return null;
            IEditable e = item.Editable;
            var parsed = e as EditableDoubleMult;
            IPart row = KodeWindow.Row(parent);
            IPart label = KodeWindow.Label(row, item.name, true);
            KodeWindow.Tooltip(label, item.localizedTooltip);
            EditUi.Field(w, row, e, item.width);
            if (!string.IsNullOrEmpty(item.rightLabel)) KodeWindow.Label(row, item.rightLabel);
            return row;
        }

        /// <summary>A ValueInfoItem: label and the formatted value (garbage-free).</summary>
        public static void ValueRow(KodeWindow w, IPart parent, MechJebModuleCustomWindowEditor ed, string id, Func<double> get, string template)
        {
            if (!(Find(ed, id) is ValueInfoItem item)) return;
            IPart row = KodeWindow.Row(parent);
            IPart label = KodeWindow.Label(row, item.name, true);
            CharText text = KodeWindow.LiveText(row, template, false, out IPart value);
            KodeWindow.AlignRight(value);
            KodeWindow.Tooltip(label, item.localizedTooltip);

            string units = item.Units ?? "";
            string format = item.Format ?? "";
            bool si = format == ValueInfoItem.SI;
            int decimals = format.Length >= 2 && format[0] == 'F' && int.TryParse(format.Substring(1), out int d) ? d : -1;
            int sigFigs = item.SiSigFigs, maxPrecision = item.SiMaxPrecision;
            double scale = item.Scale;
            w.AddSync(() =>
            {
                double v = scale * get();
                text.Clear();
                if (si) text.AppendSI(v, sigFigs, maxPrecision).Append(units);
                else if (decimals >= 0) text.Append(v, decimals).Append(' ').Append(units);
                else text.Append(v.ToString(format)).Append(' ').Append(units);
                text.Commit();
            });
        }
    }
}
