using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using MechJebLib.PSG;
using UnityEngine;
using Tone = KodeKit.KodeWindow.Tone;

namespace MuMech.UI
{
    /// <summary>Small widget helpers shared by the four Ascent views (label, field and unit rows).</summary>
    internal static class AscentUi
    {
        /// <summary>A text in a state colour (MechJeb's Green/Yellow/Red labels).</summary>
        public static UIText ToneText(UIObject parent, string text, Tone tone, bool flexible = false)
        {
            UIText t = KodeWindow.Label(parent, text, flexible);
            KodeWindow.ToneText(t, tone);
            return t;
        }

        /// <summary>label [field] unit. Returns the row (null when not framed).</summary>
        public static Layout SimpleBox(KodeWindow w, UIObject parent, string left, IEditable ed, string unit = null, float width = 100,
            bool framing = true, Func<Tone> leftTone = null, string history = null)
        {
            Layout row = framing ? KodeWindow.Row(parent) : null;
            UIObject p = framing ? row : parent;
            if (!string.IsNullOrEmpty(left))
            {
                UIText label = KodeWindow.Label(p, left);
                if (leftTone != null) w.ToneText(label, leftTone);
            }

            EditUi.Field(w, p, ed, width, label: left).History(history);
            if (!string.IsNullOrEmpty(unit)) KodeWindow.Label(p, unit);
            return row;
        }

        /// <summary>[x] label [field] unit</summary>
        public static Layout ToggledBox(KodeWindow w, UIObject parent, string key, Func<bool> get, Action<bool> set, IEditable ed, string unit,
            float width, Func<Tone> tone = null)
        {
            Layout row = KodeWindow.Row(parent);
            if (tone != null) w.Toggle(row, key, get, set, tone);
            else w.Toggle(row, key, get, set);
            EditUi.Field(w, row, ed, width, label: key);
            if (!string.IsNullOrEmpty(unit)) KodeWindow.Label(row, unit);
            return row;
        }

        /// <summary>[button] [field] unit</summary>
        public static Layout ButtonBox(KodeWindow w, UIObject parent, string key, Action action, IEditable ed, string unit, float width)
        {
            Layout row = KodeWindow.Row(parent);
            KodeWindow.Button(row, key, action);
            EditUi.Field(w, row, ed, width, label: key);
            if (!string.IsNullOrEmpty(unit)) KodeWindow.Label(row, unit);
            return row;
        }


    }

    /// <summary>
    /// MechJebModuleAscentMenu ("Ascent Guidance") in KodeKit, top to bottom: the ascent type, TARGET, LAUNCH (on the ground: the
    /// launch Engage starts and the countdown), Engage, the buttons of the ascent's windows, PSG's solver numbers in a fold, and
    /// the status bars last. Both ascent types are built once; the rows that only apply to one of them are shown or hidden.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleAscentMenu))]
    public class AscentView : KodeView
    {
        readonly MechJebModuleAscentMenu menu;

        public AscentView(MechJebModuleAscentMenu menu) : base(menu) => this.menu = menu;

        protected override float MinWidth => 275;

        MechJebCore Core => menu.Core;
        MechJebModuleAscentSettings Settings => Core.AscentSettings;
        MechJebModulePSGSimulation Psgs => Core.PSGSimulation;

        // per-frame facts, computed once in BeforeSync
        bool psg;
        bool optimize;
        bool landed;
        bool anyPlaneControl;
        bool targetExists;
        double incDelta;

        bool HasVessel => Core.vessel != null;
        double BodyRadius => HasVessel && Core.vessel.mainBody != null ? Core.vessel.mainBody.Radius : 0;

        // the module's per-frame work, before the bindings
        protected override void BeforeSync()
        {
            menu.UpdateStrings();
            psg = Settings.AscentType == AscentType.PSG;
            optimize = psg && Settings.OptimizeStageFlag;
            landed = HasVessel && Core.vessel.LandedOrSplashed;
            if (psg) Core.StageStats.RequestUpdate();

            anyPlaneControl = menu._launchingWithAnyPlaneControl;
            targetExists = landed && menu.AutoWarpTargetExists;
            incDelta = HasVessel ? menu.InclinationBelowLatitude(menu.InclinationSetting) : 0;
        }

        // "inc {0:F1}° below current latitude", formatted only when the shown tenth changes
        long deltaKey = long.MinValue;
        string deltaText;

        string DeltaText()
        {
            long key = (long)Math.Round(incDelta * 10);
            if (key != deltaKey || deltaText == null)
            {
                deltaKey = key;
                deltaText = KSP.Localization.Localizer.Format("#MechJeb_Ascent_label7", incDelta.ToString("F1"));
            }

            return deltaText;
        }

        // flying a Solution, or still waiting for one (or done)
        Tone GuidanceTone() => Core.PSGAutopilot.HasSolution && !Core.PSGAutopilot.IsFinished ? Tone.Good : Tone.Caution;

        // the autopilot status line: plain, yellow or red with the autopilot's severity (read with the text, by UpdateStrings)
        Tone StatusTone() => menu.autopilotStatusLevel switch
        {
            AscentStatusLevel.ERROR => Tone.Bad,
            AscentStatusLevel.WARNING => Tone.Warn,
            _ => Tone.Normal
        };

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = KodeWindow.PartOf(w.Root);
            // the strings of the status labels exist before the first sync (the cells are sized from them)
            menu.UpdateStrings();

            // the ascent type first: it decides every row below, and which windows the buttons open
            BuildType(w, r);
            BuildTargeting(w, r);
            BuildLaunch(w, r);

            IPart engageRow = KodeWindow.Row(r);
            IPart disengage = KodeWindow.Button(engageRow, "#MechJeb_Ascent_button1", () => menu._autopilot.Users.Clear(), true); //Disengage autopilot: whoever engaged it (a kOS script too)
            w.Visible(disengage, () => menu._autopilot.Enabled);
            IPart engage = KodeWindow.Button(engageRow, "#MechJeb_Ascent_button2", menu.Engage, true); //Engage autopilot
            w.Visible(engage, () => !menu._autopilot.Enabled);
            GuidanceUi.Enable(w, ButtonOf(engage), () => menu.LaunchChoiceReady);
            KodeWindow.Role(ButtonOf(engage), ButtonRole.Primary);
            KodeWindow.Role(ButtonOf(disengage), ButtonRole.Danger);

            // the ascent's windows and the solver's numbers, then the status bars at the end of the window, where they stay put
            BuildWindowButtons(w, r);
            BuildGuidanceDetails(w, r);

            // RefreshRateGUI
            IPart refresh = KodeWindow.Row(r);
            KodeWindow.Label(refresh, "#MechJeb_NewUI_UpdateInterval"); //Update Interval
            EditFields.Field(w, KodeWindow.UI(refresh), () => menu._refreshRate.Text, s =>
            {
                int old = menu._refreshRate;
                menu._refreshRate.Text = s;
                menu.RefreshRateChanged(old);
            }, 100);
            KodeWindow.Label(refresh, "Hz");
            w.Visible(refresh, () => GuiUtils.ShowAdvancedWindowSettings);

            // the autopilot's phase and state, and the avionics warning, in status bars
            IPart statusBar = w.StatusBar(r, StatusTone);
            w.Visible(statusBar, () => menu._autopilot.Enabled);
            BuildPhaseStrip(w, statusBar);
            // what the phase does, the number to watch, what comes next; the status where the autopilot has none, or as the last line
            // while it is a warning or an error. Each line is short enough for one line: the wrap only keeps a long translation whole
            for (int i = 0; i < menu.AscentLines.Length; i++)
            {
                int k = i;
                IPart line = w.Wrap(w.BoundLabel(statusBar, () => menu.AscentLines[k] ?? " ", true));
                w.ToneText(line, () => k == menu.AscentStatusLine ? StatusTone() : Tone.Normal);
                if (k > 0) w.Visible(line, () => menu.AscentLines[k] != null);
            }
            BuildSolveSteps(w, statusBar);

            IPart disabledBar = w.StatusBar(r, () => KodeWindow.Tone.Bad);
            w.Visible(disabledBar, () => Core.DeactivateControl);
            AscentUi.ToneText(KodeWindow.UI(disabledBar), "#MechJeb_Ascent_label36", Tone.Bad); //CONTROL DISABLED (AVIONICS)

            IPart noTracking = KodeWindow.Paragraph(r, "#MechJeb_Ascent_label37"); //unable to circularize without an upgraded Tracking Station
            w.Visible(noTracking, () => HasVessel && !Core.vessel.patchedConicsUnlocked() && !psg);

            BuildGuidanceStatus(w, r);
        }

        static UIButton ButtonOf(IPart part) => KodeWindow.ObjectOf(part).GetComponent<UIButton>();

        static readonly string[] phaseKeys =
        {
            "#MechJeb_NewUI_AscentPhaseLaunch", "#MechJeb_NewUI_AscentPhaseRise", "#MechJeb_NewUI_AscentPhaseTurn",
            "#MechJeb_NewUI_AscentPhaseCoast", "#MechJeb_NewUI_AscentPhaseOrbit"
        }; //Launch, Rise, Turn, Coast, Orbit

        /// <summary>
        /// The ascent's phases as a strip, the same for both ascent types: the one flown now stands out, those done plain, those to
        /// come dim, and one the ascent won't fly struck through. The autopilot's status and own state, for a bug report, are in the
        /// bar's tooltip.
        /// </summary>
        void BuildPhaseStrip(KodeWindow w, IPart bar)
        {
            IPart strip = KodeWindow.Row(bar);
            for (int i = 0; i < phaseKeys.Length; i++)
            {
                var phase = (AscentPhase)(i + 1);
                IPart t = KodeWindow.Label(strip, phaseKeys[i], true);
                // the label's text, its style written by the sync below
                TMPro.TMP_Text text = KodeWindow.TextOf(t);
                text.alignment = TMPro.TextAlignmentOptions.Center;
                w.ToneText(t, () =>
                {
                    AscentPhase now = menu._autopilot.Phase;
                    return now == phase ? Tone.Good : now > phase ? Tone.Normal : Tone.Dim;
                });
                // read against the label's own style each frame, so a restyle that resets it is struck through again
                w.AddSync(() =>
                {
                    bool s = menu._autopilot.Skips(phase);
                    if (s == ((text.fontStyle & TMPro.FontStyles.Strikethrough) != 0)) return;
                    if (s) text.fontStyle |= TMPro.FontStyles.Strikethrough;
                    else text.fontStyle &= ~TMPro.FontStyles.Strikethrough;
                });
            }

            KodeWindow.Tooltip(bar, () => menu.autopilotStatus + "\n" + menu._autopilot.Diagnostics);
        }

        /// <summary>
        /// PSG's first solve, under the status line that says which step runs: a pip per step, done ones full, the one running half,
        /// and what that step does. Shown only while a first solve runs.
        /// </summary>
        void BuildSolveSteps(KodeWindow w, IPart bar)
        {
            IPart steps = KodeWindow.Row(bar);
            w.Visible(steps, () => menu.ShowsSolveSteps);
            var model = new KodeKit.Headless.PipsModel(() => Psgs.ProgressStepsDone, () => Psgs.ProgressSteps, true)
            {
                Label = KodeWindow.Loc("#MechJeb_NewUI_AscentSolveSteps") //Steps
            };
            w.Behaviour.AddRelocalize(() => model.Label = KodeWindow.Loc("#MechJeb_NewUI_AscentSolveSteps"));
            w.Pips(steps, model);
            IPart name = w.BoundLabel(steps, () => Psgs.ProgressStepName ?? " ", true);
            KodeWindow.ToneText(name, Tone.Dim);
        }

        // [ Classic | PSG ]: a change of type turns the engaged autopilot off, so the type is fixed while the ascent is engaged
        void BuildType(KodeWindow w, IPart r)
        {
            string[] names = { KodeWindow.Loc("#MechJeb_NewUI_AscentClassic"), KodeWindow.Loc("#MechJeb_NewUI_AscentPSG") }; //Classic, PSG
            IPart type = w.Segmented(r, names, () => (int)Settings.AscentType, i =>
            {
                if (!menu._autopilot.Enabled) Settings.AscentType = (AscentType)i;
            }, label: "#MechJeb_NewUI_Label_AscentType"); //Ascent type
            KodeWindow.Tooltip(type, () => menu._autopilot.Enabled
                ? KodeWindow.Loc("#MechJeb_NewUI_AscentTypeLocked") //The ascent type can't change while the ascent autopilot is engaged.
                : KodeWindow.Loc("#MechJeb_NewUI_AscentTypeTooltip")); //Classic: the Classic Ascent Profile. PSG: Polynomial SQP Guidance (RSS/RO).
            // locked: the group turns the cells' interaction off, and the cells fade themselves (their skin's disabled look)
            GameObject typeObject = KodeWindow.ObjectOf(type);
            CanvasGroup group = typeObject.GetComponent<CanvasGroup>() ?? typeObject.AddComponent<CanvasGroup>();
            bool locked = false;
            w.AddSync(() =>
            {
                bool l = menu._autopilot.Enabled;
                if (l == locked) return;
                locked = l;
                group.interactable = !l;
            });
        }

        // ShowTargetingGUIElements
        void BuildTargeting(KodeWindow w, IPart r)
        {
            KodeWindow.Header(r, "#MechJeb_NewUI_Target"); //Target
            IPart box = KodeWindow.Box(r);

            // PSG with an optimized stage: periapsis, apoapsis, attach altitude, argument of periapsis and their warnings
            IPart opt = KodeWindow.Panel(box);
            w.Visible(opt, () => optimize);
            // their recent values with Up and Down (the classic orbit altitude shares the periapsis's: both are the target altitude)
            AscentUi.SimpleBox(w, KodeWindow.UI(opt), "#MechJeb_Ascent_label1", Psgs.PeriapsisAltitude, "km", history: "ascent.altitude"); //Target Periapsis
            AscentUi.SimpleBox(w, KodeWindow.UI(opt), "#MechJeb_Ascent_label2", Psgs.ApoapsisAltitude, "km", history: "ascent.apoapsis"); //Target Apoapsis:

            // as the PSG simulation reads them: a negative apoapsis asks for a hyperbola, a lower positive one for a circle. The
            // circle is the default (apoapsis 0), so the note is dim, not a warning
            bool ApLtPe() => Psgs.ApoapsisAltitude >= 0 && Psgs.ApoapsisAltitude < Psgs.PeriapsisAltitude;
            IPart l3 = KodeWindow.PartOf(AscentUi.ToneText(KodeWindow.UI(opt), "#MechJeb_Ascent_label3", Tone.Dim)); //Ap < Pe: circularizing orbit
            w.Visible(l3, ApLtPe);

            AscentUi.ToggledBox(w, KodeWindow.UI(opt), "#MechJeb_Ascent_attachAlt", () => Psgs.BurnoutAltitudeFlag, v => Psgs.BurnoutAltitudeFlag = v,
                Psgs.BurnoutAltitude, "km", 100);
            AscentUi.ToggledBox(w, KodeWindow.UI(opt), "#MechJeb_NewUI_ArgPeriapsis", () => Psgs.ArgPFlag, v => Psgs.ArgPFlag = v, Psgs.ArgP, "°", 100); //Arg Periapsis:

            IPart high = KodeWindow.PartOf(AscentUi.ToneText(KodeWindow.UI(opt), "#MechJeb_Ascent_warnAttachAltHigh", Tone.Caution)); //Attach > Ap: apoapsis insertion
            w.Visible(high, () => Psgs.ApoapsisAltitude >= 0 && !ApLtPe() && Psgs.BurnoutAltitudeFlag &&
                Psgs.BurnoutAltitude > Psgs.ApoapsisAltitude);
            IPart l4 = KodeWindow.PartOf(AscentUi.ToneText(KodeWindow.UI(opt), "#MechJeb_Ascent_label4", Tone.Caution)); //Hyperbolic target orbit (neg Ap)
            w.Visible(l4, () => Psgs.ApoapsisAltitude < 0 && !TooShallow());
            // a negative apoapsis is the hyperbola's apoapsis radius, which has to be under minus the periapsis radius
            bool TooShallow() => Psgs.ApoapsisAltitude < 0 && Psgs.ApoapsisAltitude >= -(BodyRadius + Psgs.PeriapsisAltitude);
            IPart shallow = KodeWindow.PartOf(AscentUi.ToneText(KodeWindow.UI(opt), "#MechJeb_NewUI_NegApTooShallow", Tone.Bad)); //Neg Ap must be below -(Pe + radius)
            w.Visible(shallow, TooShallow);
            IPart low = KodeWindow.PartOf(AscentUi.ToneText(KodeWindow.UI(opt), "#MechJeb_Ascent_warnAttachAltLow", Tone.Caution)); //Attach < Pe: periapsis insertion
            w.Visible(low, () => Psgs.BurnoutAltitudeFlag && Psgs.BurnoutAltitude < Psgs.PeriapsisAltitude);

            // PSG without: flight path angle (unless a plane is controlled) and attach altitude
            IPart fixedPlan = KodeWindow.Panel(box);
            w.Visible(fixedPlan, () => psg && !optimize);
            IPart fpa = KodeWindow.PartOf(AscentUi.SimpleBox(w, KodeWindow.UI(fixedPlan), "#MechJeb_NewUI_FlightPathAngle", Psgs.FPA, "°")); //Flight Path Angle
            w.Visible(fpa, () => !anyPlaneControl);
            AscentUi.SimpleBox(w, KodeWindow.UI(fixedPlan), "#MechJeb_Ascent_attachAlt", Psgs.BurnoutAltitude, "km");
            // why Pe and Ap are gone: nothing can be shut down early, so there is no orbit to aim at, only the energy to maximize
            IPart fixedNote = KodeWindow.PartOf(AscentUi.ToneText(KodeWindow.UI(fixedPlan), "#MechJeb_NewUI_FixedBurnNote", Tone.Dim, true)); //Every stage has a fixed burn time: ...
            KodeWindow.WrapToWidth(fixedNote);

            // Classic
            IPart classic = KodeWindow.Panel(box);
            w.Visible(classic, () => !psg);
            AscentUi.SimpleBox(w, KodeWindow.UI(classic), "#MechJeb_Ascent_label5", Settings.DesiredOrbitAltitude, "km", history: "ascent.altitude"); //Orbit altitude

            // ShowInclinationGUIElement
            IPart inc = KodeWindow.Row(box);
            KodeWindow.Label(inc, "#MechJeb_Ascent_label6"); //Orbit inc.
            // the edited setting is the PSG one or the classic one
            EditFields.Field(w, KodeWindow.UI(inc), () => menu.InclinationSetting.Text, s => menu.InclinationSetting.Text = s, 75,
                () => menu.InclinationSetting.IsParsed, range: EditUi.Range(menu.InclinationSetting)).History("ascent.inclination");
            KodeWindow.Label(inc, "°");
            IPart current = KodeWindow.Button(inc, "#MechJeb_Ascent_button13", () => menu.SetInclinationToLatitude(menu.InclinationSetting)); //Current
            KodeWindow.Tooltip(current, MechJebModuleAscentMenu.InclinationCurrentTooltip);

            IPart below = w.BoundLabel(box, DeltaText, true);
            KodeWindow.ToneText(below, Tone.Bad);
            w.Visible(below, () => 2.001 < incDelta);
            w.Attention(KodeWindow.ObjectOf(inc).GetComponent<Layout>(), () => 2.001 < incDelta);
        }

        // ---- LAUNCH: on the ground, the launch Engage starts ----

        static readonly MechJebModuleAscentMenu.LaunchKind[] launchKinds =
        {
            MechJebModuleAscentMenu.LaunchKind.NOW, MechJebModuleAscentMenu.LaunchKind.PLANE_OF_TARGET,
            MechJebModuleAscentMenu.LaunchKind.TARGET_LAN, MechJebModuleAscentMenu.LaunchKind.LAN
        };

        // the drop-down's entries: Now and Into the target's plane for both types, the two LAN launches for PSG
        string[] launchNames, launchNamesClassic, launchNamesPsg;

        string[] LaunchNames()
        {
            if (launchNames == null)
            {
                launchNames = new[]
                {
                    KodeWindow.Loc("#MechJeb_NewUI_LaunchNow"), //Now
                    KodeWindow.Loc("#MechJeb_NewUI_LaunchPlaneOfTarget"), //Into the target's plane
                    KodeWindow.Loc("#MechJeb_NewUI_LaunchTargetLan"), //To the target's LAN
                    KodeWindow.Loc("#MechJeb_NewUI_LaunchLan") //To a LAN
                };
                launchNamesClassic = new[] { launchNames[0], launchNames[1] };
                launchNamesPsg = launchNames;
            }

            return psg ? launchNamesPsg : launchNamesClassic;
        }

        // what each launch does, by LaunchKind
        static readonly string[] LaunchTooltips =
        {
            "#MechJeb_NewUI_LaunchNow_tooltip", "#MechJeb_NewUI_LaunchPlaneOfTarget_tooltip", "#MechJeb_NewUI_LaunchTargetLan_tooltip",
            "#MechJeb_NewUI_LaunchLan_tooltip"
        };

        MechJebModuleAscentMenu.LaunchKind Choice => menu.EffectiveLaunchChoice;

        bool TargetChoice => Choice == MechJebModuleAscentMenu.LaunchKind.PLANE_OF_TARGET || Choice == MechJebModuleAscentMenu.LaunchKind.TARGET_LAN;

        // ShowAutoWarpGUIElements (only when landed)
        void BuildLaunch(KodeWindow w, IPart r)
        {
            IPart header = KodeWindow.Header(r, "#MechJeb_NewUI_Launch"); //Launch
            w.Visible(header, () => landed);
            IPart box = KodeWindow.Box(r);
            w.Visible(box, () => landed);

            // nothing being launched: what Engage will start
            IPart idle = KodeWindow.Panel(box);
            w.Visible(idle, () => !anyPlaneControl);
            IPart choiceRow = KodeWindow.Row(idle);
            IPart choiceLabel = KodeWindow.Label(choiceRow, "#MechJeb_NewUI_Launch"); //Launch
            var choice = new ComboBox(w, KodeWindow.UI(choiceRow), () => (int)Choice, i => menu.LaunchChoice = (int)launchKinds[i], LaunchNames);
            w.Behaviour.AddRelocalize(() => launchNames = null);
            // each entry's card in the open list, and the chosen one's text on the row (its label's key is the header's too)
            choice.EntryCard = (i, card) => card.Text(LaunchTooltips[(int)launchKinds[i]]);
            KodeWindow.TextOf(choiceLabel).raycastTarget = true;
            KodeWindow.Tooltip(choiceLabel, () => LaunchTooltips[(int)Choice]);
            Tooltips.Add(choice.Button.gameObject, () => LaunchTooltips[(int)Choice]);

            IPart offset = KodeWindow.PartOf(AscentUi.SimpleBox(w, KodeWindow.UI(idle), "#MechJeb_NewUI_LanOffset", Settings.LaunchLANDifference, "°", 60)); //LAN offset
            w.Visible(offset, () => TargetChoice);
            IPart lan = KodeWindow.PartOf(AscentUi.SimpleBox(w, KodeWindow.UI(idle), "#MechJeb_NewUI_Lan", Psgs.LAN, "°", 60)); //LAN
            w.Visible(lan, () => Choice == MechJebModuleAscentMenu.LaunchKind.LAN);

            IPart invalid = KodeWindow.PartOf(AscentUi.ToneText(KodeWindow.UI(idle), "#MechJeb_Ascent_warnInvalidTarget", Tone.Caution, true)); // Target must be in the same sphere of influence.
            KodeWindow.WrapToWidth(invalid);
            w.Visible(invalid, () => TargetChoice && !targetExists && Core.Target.NormalTargetExists);
            IPart select = KodeWindow.Paragraph(idle, "#MechJeb_Ascent_label34"); //No target: select one for a timed launch.
            KodeWindow.ToneText(select, Tone.Dim);
            w.Visible(select, () => TargetChoice && !Core.Target.NormalTargetExists);

            IPart overrideWarp = w.SwitchRow(idle, "#MechJeb_NewUI_LaunchAtOnce", () => Settings.OverrideWarpToPlane,
                v => Settings.OverrideWarpToPlane = v); //Launch at once (its _tooltip key adds the tooltip)
            w.Visible(overrideWarp, () => Choice != MechJebModuleAscentMenu.LaunchKind.NOW);

            // the countdown: where warp stops before T-0, and under PSG when guidance starts
            IPart countdown = KodeWindow.PartOf(AscentUi.SimpleBox(w, KodeWindow.UI(box), "#MechJeb_NewUI_Countdown", Settings.WarpCountDown, "s", 60)); //Countdown
            KodeWindow.Tooltip(countdown, "#MechJeb_NewUI_CountdownTooltip");

            // launching: timer and abort
            IPart launching = KodeWindow.Panel(box);
            w.Visible(launching, () => anyPlaneControl);
            w.BoundLabel(launching, () => string.IsNullOrEmpty(menu.launchTimer) ? " " : menu.launchTimer, true);
            IPart abort = KodeWindow.Button(launching, "#MechJeb_Ascent_button17", menu.AbortTimedLaunch); //Abort
            KodeWindow.Role(ButtonOf(abort), ButtonRole.Danger);
        }

        // PSG: guidance's status and its last failure stay in view; the solver's numbers fold away (BuildGuidanceDetails)
        void BuildGuidanceStatus(KodeWindow w, IPart r)
        {
            // only while the ascent flies, or when guidance failed: on the pad, before anything runs, it has nothing to say
            IPart bar = w.StatusBar(r, GuidanceTone);
            w.Visible(bar, () => psg && (menu._autopilot.Enabled || Psgs.LastFailureMessage != null));
            IPart status = w.BoundLabel(bar, () => menu.label26 ?? " ", true); //Guidance Status:
            w.ToneText(status, GuidanceTone);

            // the warnings, each in a red status bar like the avionics one
            IPart reachBar = w.StatusBar(r, () => Tone.Bad);
            w.Visible(reachBar, () => psg && menu.ReachWarning != null);
            IPart reach = w.Wrap(w.BoundLabel(reachBar, () => menu.ReachWarning ?? " ", true));
            KodeWindow.ToneText(reach, Tone.Bad);

            IPart failureBar = w.StatusBar(r, () => Tone.Bad);
            w.Visible(failureBar, () => psg && Psgs.LastFailureMessage != null);
            IPart failure = w.Wrap(w.BoundLabel(failureBar, () => menu.label30 ?? " ", true)); //LAST FAILURE:
            KodeWindow.ToneText(failure, Tone.Bad);
        }

        // the windows of the ascent: Settings for both types, Stages and Solution for PSG, Path for Classic
        void BuildWindowButtons(KodeWindow w, IPart r)
        {
            // one row across the window, the buttons sharing its width
            IPart buttons = KodeWindow.Row(r);
            // the PSG warnings on the button of the window that has their setting
            IPart settingsButton = WindowButton(w, buttons, "#MechJeb_NewUI_AscentSettingsButton", menu._settingsMenu); //Settings
            w.Badge(ButtonOf(settingsButton), () => psg && (PsgAttention.ArefUnset(Core) || PsgAttention.QaClamped(Core)));
            IPart stages = WindowButton(w, buttons, "#MechJeb_NewUI_Stages", Core.GetComputerModule<MechJebModuleAscentPSGStagesMenu>()); //Stages
            w.Visible(stages, () => psg);
            w.Badge(ButtonOf(stages), () => PsgAttention.CoastTimesInverted(Core) || PsgAttention.CoastNoRelight(Core));
            IPart solution = WindowButton(w, buttons, "#MechJeb_NewUI_SolutionButton", Core.GetComputerModule<MechJebModulePSGSolutionGraph>()); //Solution
            w.Visible(solution, () => psg);
            IPart path = WindowButton(w, buttons, "#MechJeb_NewUI_PathButton", menu._classicPathMenu); //Path
            w.Visible(path, () => !psg);
        }

        /// <summary>A button that opens or closes another window, selected while that window is open.</summary>
        static IPart WindowButton(KodeWindow w, IPart parent, string text, DisplayModule window)
        {
            IPart b = KodeWindow.Button(parent, text, () => window.Enabled = !window.Enabled, true);
            w.BindRole(ButtonOf(b), () => window.Enabled ? ButtonRole.Selected : ButtonRole.Normal);
            return b;
        }

        // ShowStatusGUIElements (PSG only): the solver's numbers, in a fold whose state is saved
        void BuildGuidanceDetails(KodeWindow w, IPart r)
        {
            IPart fold = KodeWindow.Panel(r);
            w.Visible(fold, () => psg);
            IPart box = w.Section(fold, "#MechJeb_NewUI_GuidanceDetails", menu.GuidanceDetailsOpen); //Guidance details
            // the fold read from its body, as before the parts
            GameObject boxBody = KodeWindow.UI(box).gameObject;
            // the fold's state is the module's saved one: follow the header's clicks into it
            w.AddSync(() =>
            {
                bool open = boxBody.activeSelf;
                if (menu.GuidanceDetailsOpen != open) menu.GuidanceDetailsOpen = open;
            });

            for (int i = 0; i < MechJebModuleAscentMenu.MAX_PHASE_LINES; i++)
            {
                int k = i;
                IPart line = w.BoundLabel(box, () => k < menu.PhaseLineCount ? menu.PhaseLines[k] ?? "-" : "-", true);
                w.Visible(line, () => k < menu.PhaseLineCount);
            }

            IPart vgo = KodeWindow.Row(box);
            w.BoundLabel(vgo, "vgo: 99999.9", () => menu.vgo ?? " ");
            w.BoundLabel(vgo, "heading: 360.0", () => menu.heading ?? " ", true);
            IPart tgo = KodeWindow.Row(box);
            w.BoundLabel(tgo, "tgo: 999.999", () => menu.tgo ?? " ");
            w.BoundLabel(tgo, "pitch: -90.0", () => menu.pitch ?? " ", true);

            IPart conv = KodeWindow.Row(box);
            w.BoundLabel(conv, "converges: 999", () => menu.label27 ?? " "); //converges:
            w.BoundLabel(conv, "staleness: 99d 99h 99m 99s", () => menu.label29 ?? " ", true); //staleness:
            IPart optimizer = w.Wrap(w.BoundLabel(box, () => menu.optimizerState ?? " ", true));
            w.Visible(optimizer, () => menu.optimizerState != null);
            w.ToneText(optimizer, () => Psgs.State == OptimizerState.NO_PLAN || Psgs.State == OptimizerState.RETRYING ? Tone.Bad
                : Psgs.LastFailureMessage != null && Psgs.Staleness > 3 && Core.PSGAutopilot.Solution != null ? Tone.Warn : Tone.Normal);

            IPart n = KodeWindow.Row(box);
            w.BoundLabel(n, "n: 100(100)", () => menu.n ?? " ");
            w.BoundLabel(n, "infeasibility: -1.2345E-05", () => menu.znorm ?? " ", true);
        }
    }
}
