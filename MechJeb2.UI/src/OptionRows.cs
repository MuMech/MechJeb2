using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using MechJebLib.Staging;
using MechJebLibBindings;
using UnityEngine;
using Tone = KodeKit.KodeWindow.Tone;
using static MuMech.MechJebModuleThrustController;

namespace MuMech.UI
{
    /// <summary>
    /// The option blocks shared by several windows: the thrust limiters (Utilities, Ascent Settings) and
    /// the autostage settings, as property grids with the switches on the left. Each is bound to a set of values: the
    /// controller's general ones (Utilities) or a module's own (Ascent Settings).
    /// </summary>
    internal static class OptionRows
    {
        /// <summary>[switch] label [field] unit on an IEditable; the field dims while the switch is off.</summary>
        public static IPart Switch(KodeWindow.PropertyGrid g, string label, Func<bool> get, Action<bool> set, IEditable ed = null,
            string unit = null, float width = 60, Func<Tone> tone = null) =>
            KodeWindow.PartOf(ed == null
                ? g.Switch(label, get, set, tone: tone)
                : g.Switch(label, get, set, () => ed.Text, s => ed.Text = s, width, unit, EditUi.Valid(ed), tone, range: EditUi.Range(ed)));

        /// <summary>
        /// The hoverslam autopilot's and simulation's settings, one row each: the Hoverslam window, and Landing Guidance's Hoverslam
        /// braking mode, which flies its braking with them.
        /// </summary>
        public static void HoverslamSettings(KodeWindow.PropertyGrid g, Func<MechJebModuleHoverslamAutopilot> ap,
            Func<MechJebModuleHoverslamSimulation> sim)
        {
            g.Switch("#MechJeb_HoverslamAutoWarp", () => ap() != null && ap().AutoWarp, v => //Auto-warp
            {
                if (ap() != null) ap().AutoWarp = v;
            });
            EditUi.Grid(g, "#MechJeb_HoverslamTouchdownSpeed", () => ap()?.TouchdownSpeed, "m/s", 50); //Touchdown speed
            EditUi.Grid(g, "#MechJeb_HoverslamIgnitionLead", () => ap()?.IgnitionLead, "s", 50); //Ignition lead
            EditUi.Grid(g, "#MechJeb_HoverslamVerticalAltitude", () => sim()?.VerticalAltitude, "m", 50); //Vertical phase altitude
            EditUi.Grid(g, "#MechJeb_HoverslamVerticalAuthority", () => sim()?.VerticalAuthority, "%", 50); //Vertical phase authority
            EditUi.Grid(g, "#MechJeb_HoverslamThrustReserve", () => sim()?.ThrustReserve, "%", 50); //Thrust reserve
            EditUi.Grid(g, "#MechJeb_HoverslamPWMPulseWidth", () => ap()?.PWMPulseWidth, "s", 50); //PWM pulse width
            EditUi.Grid(g, "#MechJeb_HoverslamSimRecalcInterval", () => sim()?.SimRecalcInterval, "s", 50); //Simulation recalc interval
            g.Switch("#MechJeb_HoverslamAutostage", () => ap() != null && ap().Autostage, v => //Autostage
            {
                if (ap() != null) ap().Autostage = v;
            });
            g.Switch("#MechJeb_HoverslamHoldUpright", () => ap() != null && ap().HoldUpright, v => //Hold upright after touchdown
            {
                if (ap() != null) ap().HoldUpright = v;
            });
        }

        /// <summary>
        /// label [field] unit on an IEditable. A '#key' is passed on as it is, so the row follows a language switch and gets the
        /// key's tooltip; a literal text is trimmed (MechJeb's built strings often end with ": ").
        /// </summary>
        public static IPart Field(KodeWindow.PropertyGrid g, string label, IEditable ed, string unit, float width = 60) =>
            KodeWindow.PartOf(g.Field(IsKey(label) ? label : label?.Trim(), () => ed.Text, s => ed.Text = s, width, unit, EditUi.Valid(ed), FieldKind.Number,
                EditUi.Range(ed)));

        static bool IsKey(string label) => label != null && label.Length > 1 && label[0] == '#';

        /// <summary>
        /// The thrust limiters of <paramref name="l"/> (the controller's general ones, or a module's own), one switch row each,
        /// the label green while that limiter acts and <paramref name="l"/> applies now (<paramref name="applies"/>).
        /// <paramref name="psg"/>: PSG ascents fly without the throttle and electric limits, so those rows hide.
        /// </summary>
        public static KodeWindow.PropertyGrid ThrustLimits(KodeWindow w, IPart parent, MechJebModuleThrustController t, IThrustLimits l,
            Func<bool> applies, Func<bool> psg = null, bool jets = true) => ThrustLimits(w, parent, t, l, applies, out _, psg, jets);

        /// <summary>As above, with the "Keep limited throttle over" row in <paramref name="minThrottle"/>.</summary>
        public static KodeWindow.PropertyGrid ThrustLimits(KodeWindow w, IPart parent, MechJebModuleThrustController t, IThrustLimits l,
            Func<bool> applies, out IPart minThrottle, Func<bool> psg = null, bool jets = true)
        {
            KodeWindow.PropertyGrid g = w.Properties(parent);
            Switch(g, "#MechJeb_Ascent_checkbox12", () => l.LimitToPreventOverheats, v => l.LimitToPreventOverheats = v,
                tone: LimiterTones.For(t, LimitMode.TEMPERATURE, applies)); //"Prevent engine overheats"
            Switch(g, "#MechJeb_Ascent_checkbox11", () => l.LimitDynamicPressure, v => l.LimitDynamicPressure = v, l.MaxDynamicPressure, "Pa", 55,
                LimiterTones.For(t, LimitMode.DYNAMIC_PRESSURE, applies)); //Limit to Max Q
            Switch(g, "#MechJeb_Ascent_checkbox16", () => l.LimitAcceleration, v => l.LimitAcceleration = v, l.MaxAcceleration, "m/s²", 55,
                LimiterTones.For(t, LimitMode.ACCELERATION, applies)); //"Limit acceleration to"
            IPart throttle = Switch(g, "#MechJeb_Ascent_checkbox17", () => l.LimitThrottle, v => l.LimitThrottle = v, l.MaxThrottle, "%", 55,
                () => LimiterTones.Throttle(t, l, applies)); //"Limit throttle to"
            minThrottle = MinThrottle(g, t, l, applies, 55); //"Keep limited throttle over"

            IPart electric = ElectricLimit(w, g, t, l, applies, 55, out IPart hi);

            if (psg != null)
            {
                w.Visible(throttle, () => !psg());
                w.Visible(electric, () => !psg());
                w.Visible(hi, () => !psg());
            }

            if (jets)
                Switch(g, "#MechJeb_Ascent_checkbox13", () => t.LimitToPreventFlameout, v => t.LimitToPreventFlameout = v,
                    tone: LimiterTones.For(t, LimitMode.FLAMEOUT)); //"Prevent jet flameout"
            if (ReflectionUtils.IsLoadedRealFuels)
            {
                // does nothing in stock, so it is not shown if RF is not loaded
                Switch(g, "#MechJeb_Ascent_checkbox14", () => l.LimitToPreventUnstableIgnition, v => l.LimitToPreventUnstableIgnition = v,
                    tone: LimiterTones.For(t, LimitMode.UNSTABLE_IGNITION, applies)); //"Prevent unstable ignition"
                Switch(g, "#MechJeb_Ascent_checkbox15", () => l.AutoRCSUllaging, v => l.AutoRCSUllaging = v,
                    tone: LimiterTones.For(t, LimitMode.AUTO_RCS_ULLAGE, applies)); //"Use RCS to ullage"
            }
            return g;
        }

        /// <summary>
        /// The electric limit on two grid rows, so the unit column stays one unit wide; "Lo" and "Hi" are right-aligned in the
        /// label column, next to their fields:
        /// <code>
        /// [switch] Electric limit    Lo [lo] %
        ///                            Hi [hi] %
        /// </code>
        /// Returns the first row; <paramref name="hi"/> is the second. Both dim while the switch is off.
        /// </summary>
        public static IPart ElectricLimit(KodeWindow w, KodeWindow.PropertyGrid g, MechJebModuleThrustController t, IThrustLimits l,
            Func<bool> applies, float width, out IPart hi)
        {
            IPart electric = KodeWindow.PartOf(g.Switch("#MechJeb_NewUI_ElectricLimit", () => l.ElectricThrottle, v => l.ElectricThrottle = v,
                tone: LimiterTones.Electric(t, applies), suffix: "#MechJeb_NewUI_ElectricLoRow")); //Electric limit, Lo
            TMPro.TMP_InputField lo = EditFields.Field(w, KodeWindow.UI(electric), () => l.ElectricThrottleLo.Text, s => l.ElectricThrottleLo.Text = s, width,
                () => l.ElectricThrottleLo.IsParsed, label: "#MechJeb_NewUI_Label_ElectricLo", range: EditUi.Range(l.ElectricThrottleLo)); //Electric limit, low
            IPart loUnit = KodeWindow.Label(electric, "%");
            hi = KodeWindow.PartOf(g.Row());
            KodeWindow.Label(hi, "");
            IPart hiLabel = KodeWindow.Label(hi, "#MechJeb_NewUI_ElectricHiRow"); //Hi
            KodeWindow.TextOf(hiLabel).alignment = TMPro.TextAlignmentOptions.Right;
            EditUi.Field(w, hi, () => l.ElectricThrottleHi, width, label: "#MechJeb_NewUI_Label_ElectricHi"); //Electric limit, high
            KodeWindow.Label(hi, "%");
            g.Dim(lo.gameObject, KodeWindow.ObjectOf(loUnit), () => !l.ElectricThrottle);
            g.Dim(KodeWindow.ObjectOf(hi), null, () => !l.ElectricThrottle);
            return electric;
        }

        /// <summary>[switch] Keep limited throttle over [min] %, yellow when the setting looks wrong for the fuel model.</summary>
        public static IPart MinThrottle(KodeWindow.PropertyGrid g, MechJebModuleThrustController t, IThrustLimits l, Func<bool> applies,
            float width) =>
            Switch(g, "#MechJeb_Ascent_checkbox18", () => l.LimiterMinThrottle, v => l.LimiterMinThrottle = v, l.MinThrottle, "%", width,
                () => LimiterTones.MinThrottle(t, l, applies)); //"Keep limited throttle over"

        /// <summary>The general limits apply while no autopilot has given the controller its own.</summary>
        public static Func<bool> GeneralLimitsApply(MechJebModuleThrustController t) => () => t.LimitsOverrideUser == null;

        /// <summary>The clamp field's setter: the rules keep the clamped value apart from the text.</summary>
        public static void SetClamp(IStagingRules r, string text)
        {
            r.ClampAutoStageThrustPct.Text = text;
            StagingRules.ClampThrustPct(r);
        }

        /// <summary>
        /// StagingController.AutostageSettingsInfoItem on <paramref name="r"/> (the controller's general rules, or a module's own):
        /// limit, delays, clamp, hot staging, solids, fairings, and under the grid the vessel's payload fairings.
        /// </summary>
        public static KodeWindow.PropertyGrid AutostageSettings(KodeWindow w, IPart parent, MechJebModuleStagingController s, IStagingRules r)
        {
            KodeWindow.PropertyGrid g = w.Properties(parent);
            Field(g, "#MechJeb_Ascent_label42", r.AutostageLimit, "", 40); //"Stop at stage #"
            Field(g, "#MechJeb_NewUI_PreDelay", r.AutostagePreDelay, "s", 50); //Delay before staging
            Field(g, "#MechJeb_NewUI_PostDelay", r.AutostagePostDelay, "s", 50); //Delay after staging
            g.Field("#MechJeb_Ascent_label44", () => r.ClampAutoStageThrustPct.Text, x => SetClamp(r, x), 50, "%",
                () => r.ClampAutoStageThrustPct.IsParsed, FieldKind.Number, EditUi.Range(r.ClampAutoStageThrustPct)); //"Clamp AutoStage Thrust "

            Switch(g, "#MechJeb_Ascent_hotStaging", () => r.HotStaging, v => r.HotStaging = v); //"Support hotstaging"
            IPart lead = Field(g, "#MechJeb_Ascent_leadTime", r.HotStagingLeadTime, "s", 50); //lead time
            g.Dim(KodeWindow.ObjectOf(lead), null, () => !r.HotStaging);
            Switch(g, "#MechJeb_Ascent_dropSolids", () => r.DropSolids, v => r.DropSolids = v, r.DropSolidsTwrPct, "% rocket accel", 50); //"Drop solids early"

            // last, so that the payload fairings below follow them
            g.Note("#MechJeb_Ascent_label38"); //"Stage fairings when:"
            Switch(g, "#MechJeb_NewUI_FairingMaxQ", () => r.FairingMaxDynamicPressureEnabled, v => r.FairingMaxDynamicPressureEnabled = v,
                r.FairingMaxDynamicPressure, "kPa", 50); //dynamic pressure <
            Switch(g, "#MechJeb_NewUI_FairingMinAltitude", () => r.FairingMinAltitudeEnabled, v => r.FairingMinAltitudeEnabled = v,
                r.FairingMinAltitude, "km", 50); //altitude >
            Switch(g, "#MechJeb_NewUI_FairingMaxFlux", () => r.FairingMaxAerothermalFluxEnabled, v => r.FairingMaxAerothermalFluxEnabled = v,
                r.FairingMaxAerothermalFlux, "W/m²", 50); //aerothermal flux <

            PayloadFairings(w, parent, s);
            return g;
        }

        /// <summary>
        /// The vessel's payload fairings, under the grid: a folded section whose header shows the first one chosen. Open, a check
        /// box per fairing (StagingController.PayloadFairingGroups), whether MechJeb guessed them, and Guess again. The choice
        /// is the vessel's, not a rule: it is outside the grid, so it isn't dimmed with the rules an autopilot overrides.
        /// <code>
        /// > Payload fairings  AE-FF2 Airstream Protective Sh…
        ///
        /// v Payload fairings  AE-FF2 Airstream Protective Sh…
        ///   [x] S3  AE-FF2 Airstream Protective Shell
        ///   [ ] S5  AE-FF2 Airstream Protective Shell (interstage)
        ///   Guessed by MechJeb               [Guess again]
        /// </code>
        /// </summary>
        static void PayloadFairings(KodeWindow w, IPart parent, MechJebModuleStagingController s)
        {
            var texts = new PayloadFairingTexts(s);
            w.Section(parent, "#MechJeb_NewUI_PayloadFairings", false, content => PayloadFairingRows(w, KodeWindow.PartOf(content), s, texts),
                w.Root.name + "/PayloadFairings", texts.Summary); //Payload fairings
        }

        static void PayloadFairingRows(KodeWindow w, IPart content, MechJebModuleStagingController s, PayloadFairingTexts texts)
        {
            IPart list = KodeWindow.Panel(content);
            IPart empty = KodeWindow.Label(content, "#MechJeb_NewUI_PayloadFairingsEmpty"); //No fairings on this vessel
            w.Visible(empty, () => s.PayloadFairingGroups.Count == 0);

            IPart bar = KodeWindow.Row(content);
            w.BoundLabel(bar, Localizer.Format("#MechJeb_NewUI_PayloadFairingsGuessed"), texts.Status, true); //Guessed by MechJeb
            UIButton again = null;
            again = KodeWindow.ObjectOf(KodeWindow.Button(bar, "#MechJeb_NewUI_PayloadFairingsGuessAgain", () => Dialogs.Confirm(again.gameObject,
                "#MechJeb_NewUI_PayloadFairingsGuessAgain", "#MechJeb_NewUI_PayloadFairingsGuessAgainAsk", "#MechJeb_NewUI_PayloadFairingsGuessAgain",
                s.GuessPayloadFairings))).GetComponent<UIButton>(); //Guess again
            GuidanceUi.Enable(w, again, () => s.PayloadFairingsDecided);

            // a row per fairing, from a pool: the fairings change with each staging and vessel switch. Row i shows fairing i.
            GameObject listObject = KodeWindow.ObjectOf(list);
            int made = 0;
            w.AddSync(() =>
            {
                int n = s.PayloadFairingGroups.Count;
                for (; made < n && listObject.activeInHierarchy; made++)
                    PayloadFairingRow(w, list, s, texts, made);
            });
        }

        static void PayloadFairingRow(KodeWindow w, IPart list, MechJebModuleStagingController s, PayloadFairingTexts texts, int i)
        {
            IPart row = KodeWindow.Row(list);
            IPart box = w.CheckBox(row, "", () => s.PayloadFairingChosen(i), v => s.ChoosePayloadFairing(i, v),
                name: Localizer.Format("#MechJeb_NewUI_Label_PayloadFairing", i + 1)); //Payload fairing 1
            // the box's own row (with its empty label) keeps its size: the fairing's text follows the box, and the space beside
            // the box toggles nothing (the box's part is that row)
            KodeWindow.ObjectOf(box).GetComponent<UIObject>().FlexibleLayout(false, false);
            w.BoundLabel(row, () => texts.Row(i), true);
            w.Visible(row, () => i < s.PayloadFairingGroups.Count);
        }

        /// <summary>
        /// The payload fairings' texts, made again only when the controller's version, a fairing's stage or the language changes:
        /// the getters are called every frame.
        /// </summary>
        sealed class PayloadFairingTexts
        {
            readonly MechJebModuleStagingController s;
            readonly List<string> rows = new List<string>();
            readonly List<int> stages = new List<int>();
            int version = -1;
            string language;
            string summary, status;

            public PayloadFairingTexts(MechJebModuleStagingController s) => this.s = s;

            public string Summary()
            {
                Refresh();
                return summary;
            }

            public string Status()
            {
                Refresh();
                return status;
            }

            public string Row(int i)
            {
                Refresh();
                return i < rows.Count ? rows[i] : "";
            }

            void Refresh()
            {
                IReadOnlyList<MechJebModuleStagingController.PayloadFairingGroup> groups = s.PayloadFairingGroups;
                if (version == s.PayloadFairingsVersion && ReferenceEquals(language, Localizer.CurrentLanguage) && SameStages(groups))
                    return;

                version  = s.PayloadFairingsVersion;
                language = Localizer.CurrentLanguage;
                rows.Clear();
                stages.Clear();

                int chosen = 0;
                string first = null;
                for (int i = 0; i < groups.Count; i++)
                {
                    MechJebModuleStagingController.PayloadFairingGroup g = groups[i];
                    stages.Add(g.Stage);

                    string title = g.Parts.Count > 1 ? Localizer.Format("#MechJeb_NewUI_PayloadFairingCount", g.Title, g.Parts.Count) : g.Title;
                    if (g.Interstage)
                        title = Localizer.Format(g.Open ? "#MechJeb_NewUI_PayloadFairingOpen" //(open)
                            : g.Kind == FairingKind.Stock || g.Kind == FairingKind.Procedural ? "#MechJeb_NewUI_PayloadFairingInterstage" //(interstage)
                            : "#MechJeb_NewUI_PayloadFairingCarries", title); //(carries parts)
                    rows.Add(Localizer.Format("#MechJeb_NewUI_PayloadFairingRow", g.Stage, title)); //S3  AE-FF2 Airstream Protective Shell

                    if (!s.PayloadFairingChosen(i)) continue;
                    if (chosen++ == 0) first = Localizer.Format("#MechJeb_NewUI_PayloadFairingsSummary", g.Title, g.Stage); //AE-FF2 (S3)
                }

                summary = first == null ? Localizer.Format("#MechJeb_NewUI_PayloadFairingsNone") //none
                    : chosen > 1 ? Localizer.Format("#MechJeb_NewUI_PayloadFairingsMore", first, chosen - 1) //AE-FF2 (S3) +1
                    : first;
                status = Localizer.Format(s.PayloadFairingsGuessed ? "#MechJeb_NewUI_PayloadFairingsGuessed" : "#MechJeb_NewUI_PayloadFairingsChosen");
            }

            bool SameStages(IReadOnlyList<MechJebModuleStagingController.PayloadFairingGroup> groups)
            {
                if (groups.Count != stages.Count) return false;
                for (int i = 0; i < groups.Count; i++)
                    if (groups[i].Stage != stages[i]) return false;
                return true;
            }
        }
    }
}
