using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using Tone = KodeKit.KodeWindow.Tone;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleAscentSettingsMenu ("Ascent Settings") in KodeKit.
    /// The thrust limiter rows and the autostage settings are the ones of the Utilities window, bound to the ascent's own
    /// values (AscentSettings.ThrustLimits, StagingRules, Autowarp), which apply while an ascent autopilot is engaged.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleAscentSettingsMenu))]
    public class AscentSettingsView : KodeView
    {
        readonly MechJebModuleAscentSettingsMenu menu;
        MechJebModuleAscentClassicAutopilot classic;

        public AscentSettingsView(MechJebModuleAscentSettingsMenu menu) : base(menu) => this.menu = menu;

        protected override float MinWidth => 275;

        MechJebCore Core => menu.Core;
        MechJebModuleAscentSettings Settings => Core.AscentSettings;
        MechJebModuleAscentClassicAutopilot Classic => classic ??= Core.GetComputerModule<MechJebModuleAscentClassicAutopilot>();
        MechJebModuleThrustController Thrust => Core.Thrust;
        MechJebModulePSGSimulation Psgs => Core.PSGSimulation;

        const string ArefNote = "#MechJeb_NewUI_ArefZeroNote"; //Aref is 0: PSG plans the ascent with no drag. Set the rocket's cross-section area.

        bool psg;

        // the ascent's own limits are the ones that apply while an ascent autopilot is engaged
        bool OwnValuesApply() => Thrust.LimitsOverrideUser != null && ReferenceEquals(Thrust.LimitsOverrideUser, Core.Ascent);

        protected override void BeforeSync()
        {
            psg = Settings.AscentType == AscentType.PSG;
            if (psg) UpdateAero();
        }

        // what AutoAero filled Cd and Aref with. Rebuilt only when they change.
        string aeroCd = "", aeroAref = "";
        double aeroKey = double.NaN;

        void UpdateAero()
        {
            if (!Psgs.AutoAero)
                return;

            if (HighLogic.LoadedSceneIsFlight)
                Psgs.UpdateAutoAero();

            double key = Psgs.Cd * 7919 + Psgs.Aref;
            if (key == aeroKey) return;
            aeroKey = key;

            aeroCd = Psgs.Cd.Val.ToString("0.###");
            aeroAref = Psgs.Aref.Val.ToString("0.###");
        }

        // "° (x.x°)" after the AoA field, formatted when the tenth changes
        long aoaKey = long.MinValue;
        string aoaText;

        string CurrentMaxAoA()
        {
            double v = Settings.CurrentMaxAoA;
            long key = (long)Math.Round(v * 10);
            if (key != aoaKey || aoaText == null)
            {
                aoaKey = key;
                aoaText = $"° ({v:F1}°)";
            }

            return aoaText;
        }

        // About 25 options in five folding groups, each a property grid with the switches on the left
        protected override void BuildContents(KodeWindow w)
        {
            IPart r = KodeWindow.PartOf(w.Root);

            IPart g = w.Group(r, "#MechJeb_NewUI_ThrottleLimits"); //Throttle limits
            OptionRows.ThrustLimits(w, KodeWindow.UI(g), Thrust, Settings.ThrustLimits, OwnValuesApply, () => psg, false);

            g = w.Group(r, "#MechJeb_NewUI_Steering"); //Steering
            KodeWindow.PropertyGrid steer = w.Properties(g);
            // [switch] Force roll [turn roll] °, the field dimmed while the switch is off; Classic's climb roll and the height it
            // starts at on rows of their own
            IPart forceRoll = KodeWindow.PartOf(OptionRows.Switch(steer, "#MechJeb_Ascent_checkbox2", () => Settings.ForceRoll, v => Settings.ForceRoll = v,
                Settings.TurnRoll, "°", 50)); //Force Roll
            KodeWindow.Tooltip(forceRoll, "#MechJeb_NewUI_ForceRollTurn_tooltip");
            IPart climb = KodeWindow.PartOf(OptionRows.Field(steer, "#MechJeb_NewUI_ForceRollClimb", Settings.VerticalRoll, "°", 50)); //climb:
            IPart alt = KodeWindow.PartOf(OptionRows.Field(steer, "#MechJeb_NewUI_ForceRollAlt", Settings.RollAltitude, "m", 50)); //Alt:
            foreach (IPart row in new[] { climb, alt })
                w.Visible(row, () => Settings.VerticalRollShown);

            // [switch] Limit AoA to [max] ° (x.x°): the unit cell shows the current limit
            IPart aoa = KodeWindow.PartOf(OptionRows.Switch(steer, "#MechJeb_Ascent_checkbox3", () => Classic.LimitAoA, v => Classic.LimitAoA = v,
                tone: () => Settings.LimitingAoA ? Tone.Good : Tone.Normal)); //Limit AoA to
            TMPro.TMP_InputField maxAoA = EditFields.Field(w, KodeWindow.UI(aoa), () => Classic.MaxAoA.Text, s => Classic.MaxAoA.Text = s, 50,
                () => Classic.MaxAoA.IsParsed, range: EditUi.Range(Classic.MaxAoA));
            IPart current = w.BoundLabel(aoa, "° (99.9°)", CurrentMaxAoA);
            // the part is the label's cell
            steer.Dim(maxAoA.gameObject, KodeWindow.ObjectOf(current), () => !Classic.LimitAoA);
            IPart fadeout = KodeWindow.PartOf(OptionRows.Field(steer, "#MechJeb_Ascent_label24", Classic.AOALimitFadeoutPressure, "Pa", 60)); //Dynamic Pressure Fadeout
            w.Visible(aoa, () => !psg);
            w.Visible(fadeout, () => !psg && Classic.LimitAoA);

            IPart corrective = KodeWindow.PartOf(OptionRows.Switch(steer, "#MechJeb_Ascent_checkbox4", () => Classic.CorrectiveSteering,
                v => Classic.CorrectiveSteering = v)); //Corrective steering
            IPart gain = KodeWindow.PartOf(OptionRows.Field(steer, "#MechJeb_Ascent_label25", Classic.CorrectiveSteeringGain, "", 50)); // Gain
            w.Visible(corrective, () => Settings.AscentType == AscentType.CLASSIC);
            w.Visible(gain, () => Settings.AscentType == AscentType.CLASSIC && Classic.CorrectiveSteering);

            // PSG: the Qα limit (PSG's angle-of-attack limit, beside Classic's), the height of the vertical rise off the pad
            // and the dynamic pressure past max Q where closed-loop guidance takes over from the gravity turn
            IPart qaRow = KodeWindow.PartOf(OptionRows.Field(steer, "#MechJeb_Ascent_label17", Psgs.LimitQa, "Pa-rad", 60)); //Qα limit
            KodeWindow.Tooltip(qaRow, "#MechJeb_NewUI_PsgQaLimit_tooltip");
            w.Attention(KodeWindow.ObjectOf(qaRow).GetComponent<Layout>(), () => PsgAttention.QaClamped(Core));
            IPart pitchStart = KodeWindow.PartOf(OptionRows.Field(steer, "#MechJeb_Ascent_label13", Settings.PitchStartHeight, "m", 50)); //Vertical rise
            KodeWindow.Tooltip(pitchStart, "#MechJeb_NewUI_PsgPitchStart_tooltip");
            IPart closedLoop = KodeWindow.PartOf(OptionRows.Field(steer, "#MechJeb_NewUI_PsgClosedLoopThreshold", Psgs.ClosedLoopThreshold, "Pa", 60)); //Closed loop threshold
            KodeWindow.Tooltip(closedLoop, "#MechJeb_NewUI_PsgClosedLoopThreshold_tooltip");
            foreach (IPart row in new[] { qaRow, pitchStart, closedLoop })
                w.Visible(row, () => psg);
            bool Clamped() => Psgs.LimitQa < 0 || Psgs.LimitQa > 10000;
            IPart qa = w.StatusBar(g, () => Clamped() ? Tone.Bad : Tone.Warn);
            IPart clamped = KodeWindow.PartOf(GuidanceUi.Wrapped(KodeWindow.UI(qa), "#MechJeb_NewUI_PsgQaClamped")); //Qα limit has been clamped to between 0 and 10000 Pa-rad
            w.Visible(clamped, Clamped);
            IPart recommended = KodeWindow.PartOf(GuidanceUi.Wrapped(KodeWindow.UI(qa), "#MechJeb_Ascent_label20")); //Qα limit is recommended to be 1000 to 4000 Pa-rad
            w.Visible(recommended, () => !Clamped());
            w.Visible(qa, () => psg && (Psgs.LimitQa < 1000 || Psgs.LimitQa > 4000));

            // PSG: the drag model it plans with, header and all in a panel that only PSG shows
            IPart dragModel = KodeWindow.Panel(r);
            w.Visible(dragModel, () => psg);
            g = w.Group(dragModel, "#MechJeb_NewUI_DragModel"); //Drag model
            KodeWindow.PropertyGrid aero = w.Properties(g);
            OptionRows.Switch(aero, "#MechJeb_NewUI_PsgAutoAero", () => Psgs.AutoAero, v => Psgs.AutoAero = v); //Cd and Aref from the vessel
            IPart cdField = KodeWindow.PartOf(OptionRows.Field(aero, "Cd", Psgs.Cd, "", 50));
            IPart arefField = KodeWindow.PartOf(OptionRows.Field(aero, "Aref", Psgs.Aref, "m²", 50));
            w.Attention(KodeWindow.ObjectOf(arefField).GetComponent<Layout>(), () => PsgAttention.ArefUnset(Core));
            w.Visible(cdField, () => !Psgs.AutoAero);
            w.Visible(arefField, () => !Psgs.AutoAero);
            // sized from templates: the values are still empty when the window is made under Classic or with the switch off
            IPart cdValue = KodeWindow.PartOf(aero.Value("Cd", () => aeroCd, null, "0.000"));
            IPart arefValue = KodeWindow.PartOf(aero.Value("Aref", () => aeroAref, "m²", "000.000"));
            w.Visible(cdValue, () => Psgs.AutoAero);
            w.Visible(arefValue, () => Psgs.AutoAero);
            KodeWindow.Tooltip(cdField, "#MechJeb_NewUI_PsgCd_tooltip");
            KodeWindow.Tooltip(cdValue, "#MechJeb_NewUI_PsgCd_tooltip");
            KodeWindow.Tooltip(arefField, "#MechJeb_NewUI_PsgAref_tooltip");
            KodeWindow.Tooltip(arefValue, "#MechJeb_NewUI_PsgAref_tooltip");
            IPart arefNote = KodeWindow.PartOf(aero.Note(ArefNote));
            KodeWindow.ToneText(arefNote, Tone.Caution);
            KodeWindow.WrapToWidth(arefNote);
            // the note's row, which holds the note across the grid
            w.Visible(KodeWindow.PartOf(KodeWindow.ObjectOf(arefNote).transform.parent), () => PsgAttention.ArefUnset(Core));

            g = w.Group(r, "#MechJeb_NewUI_Autostage"); //Autostage
            w.SwitchRow(g, "#MechJeb_Ascent_checkbox5", () => Settings.Autostage, v => Settings.Autostage = v); //Autostage
            IPart autostage = KodeWindow.Panel(g);
            OptionRows.AutostageSettings(w, KodeWindow.UI(autostage), Core.Staging, Settings.StagingRules);
            w.Visible(autostage, () => Settings.Autostage);

            g = w.Group(r, "#MechJeb_NewUI_Deployment"); //Deployment
            w.SwitchRow(g, "#MechJeb_Ascent_checkbox6", () => Settings.AutoDeploySolarPanels, v => Settings.AutoDeploySolarPanels = v); //Auto-deploy solar panels
            w.SwitchRow(g, "#MechJeb_Ascent_checkbox7", () => Settings.AutoDeployAntennas, v => Settings.AutoDeployAntennas = v); //Auto-deploy antennas

            g = w.Group(r, "#MechJeb_NewUI_Other"); //Other
            w.SwitchRow(g, "#MechJeb_Ascent_checkbox8", () => Settings.Autowarp, v => Settings.Autowarp = v); //Auto-warp
            IPart skip = w.SwitchRow(g, "#MechJeb_Ascent_checkbox9", () => Classic.SkipCircularization,
                v => Classic.SkipCircularization = v); //Skip Circularization
            w.Visible(skip, () => !psg);
            IPart trajectory = w.SwitchRow(g, "#MechJeb_NewUI_PsgDrawTrajectory", () => Core.PSGAutopilot.ShouldDrawTrajectory, //Draw trajectory on map
                v => Core.PSGAutopilot.ShouldDrawTrajectory = v);
            w.Visible(trajectory, () => psg);
            // the global setting (also in Settings), read by both ascent types: shown for both, its label says it is global
            IPart rss = w.SwitchRow(g, "#MechJeb_NewUI_RssModeGlobal", () => Core.Settings.RssMode, v => Core.Settings.RssMode = v); //Module disabling does not kill throttle (global: the tooltip says so)
            KodeWindow.Tooltip(rss, "#MechJeb_NewUI_RssModeGlobal_tooltip");
        }
    }
}
