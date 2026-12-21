extern alias JetBrainsAnnotations;
using System;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using MechJebLib.PSG;
using UnityEngine;
using UnityEngine.Profiling;

namespace MuMech
{
    public class MechJebModuleAscentMenu : DisplayModule
    {
        internal readonly string[] _ascentPathList = { Localizer.Format("#MechJeb_Ascent_ascentPathList1"), Localizer.Format("#MechJeb_Ascent_ascentPathList3") }; // "Classic Ascent Profile", "PSG (RSS/RO)"

        public MechJebModuleAscentMenu(MechJebCore core) : base(core) { }

        #region Delegators

        internal bool _launchingToPlane
        {
            get => _ascentSettings.LaunchingToPlane;
            set => _ascentSettings.LaunchingToPlane = value;
        }

        internal bool _launchingToMatchLan
        {
            get => _ascentSettings.LaunchingToMatchLan;
            set => _ascentSettings.LaunchingToMatchLan = value;
        }

        internal bool _launchingToLan
        {
            get => _ascentSettings.LaunchingToLan;
            set => _ascentSettings.LaunchingToLan = value;
        }

        #endregion

        internal bool _launchingWithAnyPlaneControl => _launchingToPlane || _launchingToMatchLan || _launchingToLan;

        internal IAscentAutopilot                   _autopilot       => Core.Ascent;

        /// <summary>Whether the Ascent window shows the steps of PSG's first solve: with PSG selected, while one runs.</summary>
        internal bool ShowsSolveSteps => _ascentSettings.AscentType == AscentType.PSG && Core.PSGSimulation.ProgressSteps > 0;

        protected override bool AutopilotEngaged => Core.Ascent != null && Core.Ascent.Enabled;
        internal MechJebModuleAscentSettings        _ascentSettings  => Core.AscentSettings;
        internal MechJebModuleAscentClassicPathMenu _classicPathMenu => Core.GetComputerModule<MechJebModuleAscentClassicPathMenu>();
        internal MechJebModuleAscentSettingsMenu    _settingsMenu    => Core.GetComputerModule<MechJebModuleAscentSettingsMenu>();

        internal EditableDouble InclinationSetting => Core.LaunchCountdown.InclinationSetting;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool _lastSettingsMenuEnabled;

        // the kOS bindings still set it with the ascent type; there is no PSG Settings window to open any more
        [UsedImplicitly]
        public bool _lastPSGSettingsEnabled;

        /// <summary>The launches Engage can start from the ground (LaunchChoice).</summary>
        internal enum LaunchKind { NOW, PLANE_OF_TARGET, TARGET_LAN, LAN }

        // the launch Ascent Guidance's Engage starts while landed (a LaunchKind)
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int LaunchChoice;

        // whether Ascent Guidance's GUIDANCE DETAILS fold is open
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool GuidanceDetailsOpen;

        /// <summary>The launch choices the current ascent type has: a launch to the target's LAN or to a LAN is PSG's.</summary>
        internal bool LaunchChoiceAvailable(LaunchKind kind) =>
            kind == LaunchKind.NOW || kind == LaunchKind.PLANE_OF_TARGET || _ascentSettings.AscentType == AscentType.PSG;

        /// <summary>The choice Engage starts: Now off the ground, or when the saved one is not one of this ascent type's.</summary>
        internal LaunchKind EffectiveLaunchChoice =>
            Vessel != null && Vessel.LandedOrSplashed && LaunchChoiceAvailable((LaunchKind)LaunchChoice) ? (LaunchKind)LaunchChoice : LaunchKind.NOW;

        /// <summary>Whether Engage can start the chosen launch: the two target choices need a target around this body.</summary>
        internal bool LaunchChoiceReady => EffectiveLaunchChoice switch
        {
            LaunchKind.PLANE_OF_TARGET => AutoWarpTargetExists,
            LaunchKind.TARGET_LAN      => AutoWarpTargetExists,
            _                          => true
        };

        /// <summary>Starts the chosen launch's countdown, if it is a timed one, and engages the ascent autopilot.</summary>
        internal void Engage()
        {
            if (!LaunchChoiceReady) return;
            switch (EffectiveLaunchChoice)
            {
                case LaunchKind.PLANE_OF_TARGET:
                    LaunchToPlaneOfTarget();
                    break;
                case LaunchKind.TARGET_LAN:
                    LaunchToTargetLan();
                    break;
                case LaunchKind.LAN:
                    LaunchToLan();
                    break;
            }

            _autopilot.Users.Add(this);
        }

        // whether PSG Stages was open when this window closed: it opens again with it, as Ascent Settings does
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool _lastStagesMenuEnabled;

        internal MechJebModuleAscentPSGStagesMenu _stagesMenu => Core.GetComputerModule<MechJebModuleAscentPSGStagesMenu>();

        protected override void OnModuleEnabled()
        {
            _settingsMenu.Enabled = _lastSettingsMenuEnabled;
            // the saved state is global, the ascent type per vessel type: the PSG window only reopens for a PSG ascent
            _stagesMenu.Enabled = _lastStagesMenuEnabled && Core.AscentSettings.AscentType == AscentType.PSG;
        }

        // a closed window leaves the launch mode alone: the countdown and the guidance still fly it
        protected override void OnModuleDisabled()
        {
            _lastSettingsMenuEnabled = _settingsMenu.Enabled;
            _settingsMenu.Enabled = false;
            _lastStagesMenuEnabled = _stagesMenu.Enabled;
            _stagesMenu.Enabled = false;
        }

        // Keeps the PSG LogicalPlan, and the FlightPlan built from it, current while this window is open with PSG selected,
        // whichever UI draws it. Both are locked once the autopilot is engaged or the vessel leaves the ground (PSGSimulation.PlanLocked).
        // Without this window, the PSG ascent autopilot builds them itself when it is engaged (kOS launches).
        public override void OnFixedUpdate()
        {
            if (_ascentSettings.AscentType != AscentType.PSG || !Vessel.isActiveVessel || Core.PSGSimulation.Enabled)
                return;

            Core.StageStats.RequestUpdate();
            Core.PSGSimulation.UpdateLogicalPlan();
        }

        internal const string InclinationCurrentTooltip =
            "Sets inclination to launch site latitude (for due-east launch). Lower inclinations require a costly plane change.";

        // shared with the new UI
        internal void SetInclinationToLatitude(EditableDouble inclinationSetting) => inclinationSetting.Val = Math.Round(VesselState.Latitude, 3);

        internal double InclinationBelowLatitude(EditableDouble inclinationSetting) =>
            PSGFeedback.InclinationBelowLatitude(VesselState.Latitude, inclinationSetting);

        private string UnreachableCause() =>
            PSGFeedback.UnreachableCause(Core.PSGSimulation.LastFailureMessage, InclinationBelowLatitude(Core.PSGSimulation.Inc));

        internal bool AutoWarpTargetExists => Core.Target.NormalTargetExists && Core.Target.TargetOrbit?.referenceBody == MainBody;

        internal void LaunchToPlaneOfTarget() => Core.LaunchCountdown.StartToPlaneOfTarget();

        internal void LaunchToTargetLan() => Core.LaunchCountdown.StartToTargetLan();

        internal void LaunchToLan() => Core.LaunchCountdown.StartToLan();

        // Abort cancels the launch, not only its timer: an autopilot left engaged would launch at once from a landed vessel, or
        // after T-0 without the plane. Disengaging ends the countdown too.
        internal void AbortTimedLaunch()
        {
            if (Core.Ascent is { Enabled: true } autopilot)
                autopilot.Users.Clear();
            Core.LaunchCountdown.Abort();
        }

        // Time.unscaledTime: the local clock can step back (a daylight saving change) and stop the refresh
        private float _lastRefresh = float.NegativeInfinity;
        internal string vgo, heading, tgo, pitch, label26, label27, label28, n, label29, znorm, label30, launchTimer, autopilotStatus;

        // the severity that goes with autopilotStatus, which MechJeb2.UI turns into a colour
        internal AscentStatusLevel autopilotStatusLevel;

        // the Ascent window's lines under the phase strip (IAscentAutopilot.FillLines): what the phase does, the number to watch, what
        // comes next. The status takes the first line where the autopilot has nothing for it, and the last one while it is a warning or
        // an error, so a warning never pushes a line out. No "Autopilot status:" before it: the lines read the same either way
        internal readonly string[] AscentLines = new string[MuMech.AscentLines.COUNT];

        // which of AscentLines is the autopilot's status, which takes the status's colour, or -1
        internal int AscentStatusLine = -1;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public EditableInt _refreshRate = 10;

        // the persisted rate is the one source: a loaded value counts as much as an edited one
        private TimeSpan RefreshInterval => TimeSpan.FromSeconds(1d / Math.Max(_refreshRate, 1));

        internal void UpdateStrings()
        {
            float now = Time.unscaledTime;
            if (now <= _lastRefresh + RefreshInterval.TotalSeconds) return;

            _lastRefresh = now;
            Profiler.BeginSample("MJ.GUIWindow.UpdateStrings.StringOps");
            // the guidance rows are only shown for a PSG ascent, so the classic one builds no strings for them
            if (_ascentSettings.AscentType == AscentType.PSG)
            {
                vgo = $"vgo: {Core.PSGAutopilot.Vgo:F1}";
                heading = $"heading: {Core.PSGAutopilot.Heading:F1}";
                tgo = $"tgo: {Core.PSGAutopilot.Tgo:F3}";
                pitch = $"pitch: {Core.PSGAutopilot.Pitch:F1}";
                label26 = $"{CachedLocalizer.Instance.MechJebAscentLabel26}{Core.PSGAutopilot.State}";
                label27 = $"{CachedLocalizer.Instance.MechJebAscentLabel27}{Core.PSGSimulation.SuccessfulConverges}";
                label28 = $"{CachedLocalizer.Instance.MechJebAscentLabel28}{Core.PSGSimulation.LastLmStatus}";
                n = $"n: {Core.PSGSimulation.LastLmIterations}({Core.PSGSimulation.MaxLmIterations})";
                label29 = $"{CachedLocalizer.Instance.MechJebAscentLabel29} {GuiUtils.TimeToDHMS(Core.PSGSimulation.Staleness)}";
                znorm = $"infeasibility: {Core.PSGSimulation.LastInfeasibility:G5}";
                if (Core.PSGSimulation.LastFailureMessage != null)
                    label30 = $"{CachedLocalizer.Instance.MechJebAscentLabel30}{Core.PSGSimulation.LastFailureMessage}{UnreachableCause()}";
                // the optimizer only runs while the autopilot (or kOS) uses it: no line before the autopilot is engaged
                optimizerState = Core.PSGSimulation.Enabled
                    ? Core.PSGAutopilot.Solution == null && Core.PSGSimulation.ProgressDetail != null
                        ? "Optimizer: " + Core.PSGSimulation.ProgressDetail
                        : PSGFeedback.OptimizerStateText(Core.PSGSimulation.State, Core.PSGSimulation.StateSeconds, Core.PSGAutopilot.Solution == null, Core.PSGAutopilot.IsCoasting,
                            Core.PSGSimulation.LastFailureMessage != null ? Core.PSGSimulation.Staleness : 0)
                    : null;
                // the figures belong to the last solve: kept in flight after the ascent ended (they say why), but not on the pad with the
                // autopilot off, where the player may have changed the rocket or the target since
                ReachWarning = Core.PSGSimulation.Enabled || (Vessel != null && !Vessel.LandedOrSplashed)
                    ? PSGFeedback.ReachWarning(Core.PSGSimulation.DeltaVShortfall, Core.PSGSimulation.SuborbitalPeriapsis, MainBody.atmosphere)
                    : null;
            }
            else
            {
                ReachWarning = null;
            }

            if (_launchingToPlane) launchTimer = CachedLocalizer.Instance.MechJebAscentMsg2; //Launching to target plane
            else if (_launchingToMatchLan) launchTimer = CachedLocalizer.Instance.MechJebAscentLaunchingToTargetLAN; //Launching to target LAN
            else if (_launchingToLan) launchTimer = CachedLocalizer.Instance.MechJebAscentLaunchingToManualLAN; //Launching to manual LAN
            else launchTimer = string.Empty;
            if (Core.LaunchCountdown.TMinus > 3 * VesselState.DeltaT)
                launchTimer += $": T-{GuiUtils.TimeToDHMS(Core.LaunchCountdown.TMinus, 1)}";

            autopilotStatus      = CachedLocalizer.Instance.MechJebAscentLabel35 + _autopilot.Status.Text;
            autopilotStatusLevel = _autopilot.Status.Severity;
            _autopilot.FillLines(AscentLines);
            AscentStatusLine = -1;
            if (AscentLines[0] == null)
            {
                AscentLines[0]   = _autopilot.Status.Text;
                AscentStatusLine = 0;
            }

            if (autopilotStatusLevel != AscentStatusLevel.NORMAL && AscentLines[0] != _autopilot.Status.Text)
            {
                AscentStatusLine              = AscentLines.Length - 1;
                AscentLines[AscentStatusLine] = _autopilot.Status.Text;
            }
            else if (AscentLines[0] == _autopilot.Status.Text)
            {
                AscentStatusLine = 0;
            }
            UpdatePhaseLines();
            Profiler.EndSample();
        }

        /// <summary>"Optimizer: …": what the PSG optimizer is doing, or why it is not solving, so that a climbing staleness reads as a pause.</summary>
        internal string optimizerState;

        /// <summary>Why the PSG plan can't reach orbit with this rocket, in words, or null.</summary>
        internal string ReachWarning;

        // The PSG status lines (one per burn/coast phase, then the terminal conditions, one per line), for the new UI whose rows are fixed
        internal const int MAX_PHASE_LINES = 15;
        internal readonly string[] PhaseLines = new string[MAX_PHASE_LINES];
        internal int PhaseLineCount;

        private void UpdatePhaseLines()
        {
            PhaseLineCount = 0;
            if (_ascentSettings.AscentType != AscentType.PSG || Core.PSGAutopilot.Solution == null) return;

            Solution solution = Core.PSGAutopilot.Solution;
            string[] terminal = solution.TerminalLines();
            for (int psgPhase = solution.Segments - 1; psgPhase >= 0 && PhaseLineCount < MAX_PHASE_LINES - terminal.Length; psgPhase--)
                PhaseLines[PhaseLineCount++] = PhaseString(solution, VesselState.MET, psgPhase);
            foreach (string line in terminal)
                PhaseLines[PhaseLineCount++] = line;
        }

        internal void RefreshRateChanged(int oldRate)
        {
            if (oldRate != _refreshRate)
                _refreshRate = Math.Max(_refreshRate, 1);
        }

        private string PhaseString(Solution solution, double t, int psgPhase)
        {
            int mjPhase = solution.MJPhase(psgPhase);
            int kspStage = solution.KSPStage(psgPhase);

            if (solution.CoastPhase(psgPhase))
                return $"coast: {kspStage} {solution.Tgo(t, psgPhase):F1}s";

            double stageDeltaV = 0;

            if (mjPhase < Core.StageStats.VacStats.Count)
                stageDeltaV = Core.StageStats.VacStats[mjPhase].DeltaV;

            // a coast during a stage splits it into two burns of the same MJ phase, and so do the rise, the pitchover and the
            // gravity turn, so subtract every burn of this stage up to and including this one to show what is left after it
            double usedDV = 0;
            for (int i = 0; i <= psgPhase; i++)
                if (!solution.CoastPhase(i) && solution.MJPhase(i) == mjPhase)
                    usedDV += solution.DV(t, i);

            double excessDV = stageDeltaV - usedDV;

            // eliminate some of the noise
            if (Math.Abs(excessDV) < 2.5) excessDV = 0;

            return $"{BurnName(solution.Phases[psgPhase])}: {kspStage} {solution.Tgo(t, psgPhase):F1}s {solution.DV(t, psgPhase):F1}m/s ({excessDV:F1}m/s)";
        }

        // what the burn is, for its line
        private static string BurnName(Phase phase)
        {
            if (phase.Rise) return "rise";
            if (phase.Pitchover) return "pitchover";
            if (phase.ZeroLift) return "gravity turn";
            return phase.Unguided ? "unguided" : "guided";
        }

        public override string GetName() => CachedLocalizer.Instance.MechJebAscentTitle; //"Ascent Guidance"

        public override string IconName() => "Ascent Guidance";
    }
}
