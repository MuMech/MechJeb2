extern alias JetBrainsAnnotations;
using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Staging;
using MechJebLibBindings;
using Smooth.Slinq;
using UnityEngine;
using LibStagingRules = MechJebLib.Staging.StagingRules;

namespace MuMech
{
    public class MechJebModuleStagingController : ComputerModule, IStagingRules
    {
        public MechJebModuleStagingController(MechJebCore core)
            : base(core)
        {
            Priority = 1000;
        }

        //adjustable parameters:
        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble AutostagePreDelay = EditableRanges.Min(new EditableDouble(0.0), 0);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble AutostagePostDelay = EditableRanges.Min(new EditableDouble(PhysicsGlobals.StagingCooldownTimer), 0);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableInt AutostageLimit = EditableRanges.Min(new EditableInt(0), 0);

        // each fairing jettison condition can be switched off, which skips that check entirely
        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool FairingMaxDynamicPressureEnabled = true;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult FairingMaxDynamicPressure = EditableRanges.Min(new EditableDoubleMult(5000, 1000), 0);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool FairingMinAltitudeEnabled = true;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult FairingMinAltitude = new EditableDoubleMult(50000, 1000);

        // fraction of available thrust required before launch clamps are released.  Stored as a fraction (0.99 == 99%);
        // the UI text box edits it as a percentage.
        [Persistent(pass = (int)Pass.TYPE)]
        public readonly EditableDoubleMult ClampAutoStageThrustPct = EditableRanges.Of(new EditableDoubleMult(0.99, 0.01), 0, 1);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool FairingMaxAerothermalFluxEnabled = true;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult FairingMaxAerothermalFlux = EditableRanges.Min(new EditableDoubleMult(1135), 0);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool HotStaging;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble HotStagingLeadTime = EditableRanges.Min(new EditableDouble(2.0), 0);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool DropSolids;

        // fraction of the whole rocket's current TWR that a booster stack must drop to before the solids are
        // jettisoned early.  Stored as a fraction (0.50 == 50%); the UI text box edits it as a percentage.
        // (Space shuttle actual value was something close to 37%)
        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult DropSolidsTwrPct = new EditableDoubleMult(0.50, 0.01);

        // the fields above are the general staging rules (Utilities): the controller is also their IStagingRules
        EditableDouble IStagingRules.AutostagePreDelay => AutostagePreDelay;
        EditableDouble IStagingRules.AutostagePostDelay => AutostagePostDelay;
        EditableInt IStagingRules.AutostageLimit => AutostageLimit;
        bool IStagingRules.FairingMaxDynamicPressureEnabled { get => FairingMaxDynamicPressureEnabled; set => FairingMaxDynamicPressureEnabled = value; }
        EditableDoubleMult IStagingRules.FairingMaxDynamicPressure => FairingMaxDynamicPressure;
        bool IStagingRules.FairingMinAltitudeEnabled { get => FairingMinAltitudeEnabled; set => FairingMinAltitudeEnabled = value; }
        EditableDoubleMult IStagingRules.FairingMinAltitude => FairingMinAltitude;
        EditableDoubleMult IStagingRules.ClampAutoStageThrustPct => ClampAutoStageThrustPct;
        bool IStagingRules.FairingMaxAerothermalFluxEnabled { get => FairingMaxAerothermalFluxEnabled; set => FairingMaxAerothermalFluxEnabled = value; }
        EditableDoubleMult IStagingRules.FairingMaxAerothermalFlux => FairingMaxAerothermalFlux;
        bool IStagingRules.HotStaging { get => HotStaging; set => HotStaging = value; }
        EditableDouble IStagingRules.HotStagingLeadTime => HotStagingLeadTime;
        bool IStagingRules.DropSolids { get => DropSolids; set => DropSolids = value; }
        EditableDoubleMult IStagingRules.DropSolidsTwrPct => DropSolidsTwrPct;

        private IStagingRules _rulesOverride;

        /// <summary>The module whose own staging rules apply now (SetRulesOverride), null while the general ones do.</summary>
        public object RulesOverrideUser { get; private set; }

        /// <summary>The staging rules that apply now: an engaged autopilot's own set, or the general ones (this controller's fields).</summary>
        public IStagingRules Rules => _rulesOverride ?? this;

        /// <summary>
        ///     An autopilot's own staging rules apply instead of the general ones until it calls ClearRulesOverride. The general
        ///     values are not written. The last call wins.
        /// </summary>
        public void SetRulesOverride(object user, IStagingRules rules)
        {
            RulesOverrideUser = user;
            _rulesOverride    = rules;
            _shouldDropSolids = null;
        }

        public void ClearRulesOverride(object user)
        {
            if (!ReferenceEquals(RulesOverrideUser, user)) return;
            RulesOverrideUser = null;
            _rulesOverride    = null;
            _shouldDropSolids = null;
        }

        public bool AutostagingOnce;

        private bool _waitingForFirstStaging;

        // the stage limits the autopilots request, the post delay and the pre-delay's countdown
        private readonly StageTimer _timer = new StageTimer();

        public void AutoStageLimitRequest(int stage, object user) => _timer.LimitRequest(user, stage);

        public void AutoStageLimitRemove(object user) => _timer.LimitRemove(user);

        private int ActiveAutoStageModuleLimit() => _timer.ActiveModuleLimit();

        private static LibStagingRules ToLib(IStagingRules r) =>
            new LibStagingRules
            {
                AutostageLimit                   = r.AutostageLimit,
                AutostagePreDelay                = r.AutostagePreDelay,
                AutostagePostDelay               = r.AutostagePostDelay,
                FairingMaxDynamicPressureEnabled = r.FairingMaxDynamicPressureEnabled,
                FairingMaxDynamicPressure        = r.FairingMaxDynamicPressure,
                FairingMinAltitudeEnabled        = r.FairingMinAltitudeEnabled,
                FairingMinAltitude               = r.FairingMinAltitude,
                FairingMaxAerothermalFluxEnabled = r.FairingMaxAerothermalFluxEnabled,
                FairingMaxAerothermalFlux        = r.FairingMaxAerothermalFlux,
                ClampAutoStageThrustPct          = r.ClampAutoStageThrustPct,
                HotStaging                       = r.HotStaging,
                HotStagingLeadTime               = r.HotStagingLeadTime,
                DropSolids                       = r.DropSolids,
                DropSolidsTwrPct                 = r.DropSolidsTwrPct
            };

        private readonly List<ModuleEngines> _activeModuleEngines = new List<ModuleEngines>(16);
        private readonly List<ModuleEngines> _allModuleEngines = new List<ModuleEngines>(16);
        private readonly List<PartModule> _allDecouplers = new List<PartModule>(16);
        private readonly List<int> _burnedResources = new List<int>(16);
        private readonly List<Part> _partsDroppedInNextStage = new List<Part>(64);
        private bool _partsDroppedInNextStageStale = true;
        private readonly Dictionary<int, bool> _inverseStageHasEngines = new Dictionary<int, bool>(16);
        private readonly Dictionary<int, bool> _inverseStageFiresDecouplerCache = new Dictionary<int, bool>(16);
        private readonly Dictionary<int, bool> _inverseStageReleasesClampsCache = new Dictionary<int, bool>(16);
        private readonly Dictionary<int, bool> _hasStayingChutesCache = new Dictionary<int, bool>(16);
        private readonly Dictionary<int, bool> _hasFairingCache = new Dictionary<int, bool>(16);
        private MechJebModuleStageStats _stats    => Core.GetComputerModule<MechJebModuleStageStats>();
        private List<FuelStats>         _vacStats => _stats.VacStats;

        private enum RemoteStagingState
        {
            DISABLED,
            WAITING_FOCUS,
            FOCUS_FINISHED
        }

        private RemoteStagingState _remoteStagingStatus = RemoteStagingState.DISABLED;

        public override void OnStart(PartModule.StartState state)
        {
            if (Vessel != null && Vessel.situation == Vessel.Situations.PRELAUNCH)
                _waitingForFirstStaging = true;

            GameEvents.onStageActivate.Add(StageActivate);
            GameEvents.onVesselResumeStaging.Add(VesselResumeStage);
        }

        private void RegenerateCaches()
        {
            ClearCaches();
            BuildEnginesCache(_allModuleEngines);
            BuildDecouplersCache(_allDecouplers);
        }

        private void OnGUIStageSequenceModified() => RegenerateCaches();

        private void OnVesselModified(Vessel v)
        {
            if (Vessel == v) RegenerateCaches();
        }

        private void BuildEnginesCache(List<ModuleEngines> engines)
        {
            engines.Clear();
            foreach (Part p in Vessel.Parts)
                if (p.IsEngine() && !p.IsSepratron())
                    engines.AddRange(p.FindModulesImplementing<ModuleEngines>());
        }

        private void BuildDecouplersCache(List<PartModule> decouplers)
        {
            decouplers.Clear();
            foreach (Part p in Vessel.Parts)
                if (p.IsDecoupler())
                    foreach (PartModule pm in p.Modules)
                        if (pm is ModuleDecouplerBase || pm is ModuleDockingNode || pm.moduleName == "ProceduralFairingDecoupler")
                            decouplers.Add(pm);
        }

        private void ClearCaches()
        {
            _inverseStageHasEngines.Clear();
            _inverseStageFiresDecouplerCache.Clear();
            _inverseStageReleasesClampsCache.Clear();
            _hasStayingChutesCache.Clear();
            _hasFairingCache.Clear();
            _payloadFairingOnlyStageCache.Clear();
            _fairingsStale = true;
        }

        private void VesselResumeStage(Vessel data)
        {
            if (_remoteStagingStatus == RemoteStagingState.WAITING_FOCUS)
            {
                _remoteStagingStatus = RemoteStagingState.FOCUS_FINISHED;
            }
        }

        public override void OnDestroy()
        {
            GameEvents.onStageActivate.Remove(StageActivate);
            GameEvents.onVesselResumeStaging.Remove(VesselResumeStage);
            GameEvents.onVesselWasModified.Remove(OnVesselModified);
            GameEvents.StageManager.OnGUIStageSequenceModified.Remove(OnGUIStageSequenceModified);
        }

        private void StageActivate(int data) => _waitingForFirstStaging = false;

        // The Autostage switch (Utilities): the controller as its own user, which keeps autostaging with the window closed and
        // which ReleaseControl keeps. Saved per vessel; it was saved as the Utilities window's autostageSavedState, which
        // that window's OnLoad still reads.
        [Persistent(pass = (int)Pass.LOCAL)]
        public bool AutostageSwitch;

        /// <summary>
        ///     The Autostage switch: on while the controller is its own user, also while that is a pending "autostage once"
        ///     (Autostage once). Turning it on makes a pending "once" of the switch permanent; turning it off ends it.
        /// </summary>
        public bool Autostage
        {
            get => Users.Contains(this);
            set
            {
                if (_autostageOnceUsers.Remove(this) && _autostageOnceUsers.Count == 0)
                    AutostagingOnce = false;

                if (value) Users.Add(this);
                else Users.Remove(this);
            }
        }

        /// <summary>The value saved for the switch: on, but not for a pending "autostage once".</summary>
        public bool AutostageSaved => Users.Contains(this) && !IsAutostageOnceUser(this);

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);

            if (AutostageSwitch && !Users.Contains(this))
                Users.Add(this);

            // the file of the vessel's name is the choice's: no node (no file, or a vessel separated under a new name) is a rocket
            // nobody chose for, which is guessed; the choice of the vessel loaded before is not carried over
            ConfigNode fairings = type?.GetNode(PAYLOAD_FAIRINGS_NODE);
            _payloadFairingChoice.Load(fairings != null ? fairings.GetValues(PAYLOAD_FAIRINGS_VALUE) : System.Array.Empty<string>());
            ApplyPayloadFairingChoice();
        }

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            if (HighLogic.LoadedSceneIsFlight)
                AutostageSwitch = AutostageSaved;

            base.OnSave(local, type, global);

            if (type != null && _payloadFairingChoice.Count > 0)
            {
                ConfigNode fairings = type.AddNode(PAYLOAD_FAIRINGS_NODE);
                foreach (string entry in _payloadFairingChoice.Entries())
                    fairings.AddValue(PAYLOAD_FAIRINGS_VALUE, entry);
            }
        }

        // the users that AutostageOnce added, which the next staging removes
        private readonly List<object> _autostageOnceUsers = new List<object>();

        /// <summary>
        ///     "Autostage once" of the Utilities window and the toolbar: under the switch's user, so it does nothing while the
        ///     switch is on.
        /// </summary>
        public void AutostageOnce() => AutostageOnce(this);

        public void AutostageOnce(object user)
        {
            // a user that already autostages keeps autostaging
            if (user == null || Users.Contains(user))
                return;

            Users.Add(user);
            _autostageOnceUsers.Add(user);
            AutostagingOnce = true;
        }

        public bool IsAutostageOnceUser(object user) => AutostagingOnce && user != null && _autostageOnceUsers.Contains(user);

        // ends the pending "autostage once" requests without staging: only their users leave, the others keep autostaging
        public void CancelAutostageOnce()
        {
            AutostagingOnce = false;
            // copied first: the last removal disables the module, and OnModuleDisabled clears the list
            object[] onceUsers = _autostageOnceUsers.ToArray();
            _autostageOnceUsers.Clear();
            foreach (object user in onceUsers)
                Users.Remove(user);
        }

        protected override void OnModuleEnabled() => _timer.ClearLimits();

        protected override void OnModuleDisabled()
        {
            AutostagingOnce = false;
            _autostageOnceUsers.Clear();
            Core.RCS?.Users.Remove(this);
        }

        internal readonly string _sFairingMaxDynamicPressure = $"  {CachedLocalizer.Instance.MechJebAscentLabel39} <";
        internal readonly string _sFairingMinAltitude = $"  {CachedLocalizer.Instance.MechJebAscentLabel40} >";
        internal readonly string _sFairingMaxAerothermalFlux = $"  {CachedLocalizer.Instance.MechJebAscentLabel41} <";

        private readonly string _sHotstaging =
            $"{CachedLocalizer.Instance.MechJebAscentHotStaging} {CachedLocalizer.Instance.MechJebAscentLeadTime}";

        private readonly string _sDropSolids =
            $"{CachedLocalizer.Instance.MechJebAscentDropSolids} {CachedLocalizer.Instance.MechJebAscentLeadTime}";

        internal readonly string _sLeadTime = $"{CachedLocalizer.Instance.MechJebAscentLeadTime}: ";

        [GeneralInfoItem("#MechJeb_AutostagingSettings", InfoItem.Category.Misc)] //Autostaging settings
        public void AutostageSettingsInfoItem() { }

        [ValueInfoItem("#MechJeb_Autostagingstatus", InfoItem.Category.Misc)] //Autostaging status
        public string AutostageStatus()
        {
            if (!Enabled) return CachedLocalizer.Instance.MechJebAscentStatus9; //"Autostaging off"
            if (AutostagingOnce) return CachedLocalizer.Instance.MechJebAscentStatus10; //"Will autostage next stage only"
            return CachedLocalizer.Instance.MechJebAscentStatus11 + (int)Rules.AutostageLimit; //"Autostaging until stage #"
        }

        [GeneralInfoItem("#MechJeb_ClampAutostageThrust", InfoItem.Category.Misc)] //Clamp Autostage Thrust
        private void ClampAutostageThrust() { }

        //internal state:
        private bool? _shouldDropSolids;

        // lazily computed (and cached) once per fixed update, only when first needed
        private bool _droppingSolids => _shouldDropSolids ??= ShouldDropSolids();
        private Vessel _currentActiveVessel;
        private bool _initializedOnce;

        // StageTick has many exits: the RCS group it holds for the ullage is held only on the ticks it asks for it
        private bool _ullageRcs;

        public override void OnFixedUpdate()
        {
            _ullageRcs = false;
            StageTick();
            if (_ullageRcs) Core.RCS.Users.Add(this);
            else Core.RCS.Users.Remove(this);
        }

        private void StageTick()
        {
            if (!_initializedOnce)
            {
                if (HighLogic.LoadedSceneIsFlight)
                {
                    GameEvents.onVesselWasModified.Add(OnVesselModified);
                    GameEvents.StageManager.OnGUIStageSequenceModified.Add(OnGUIStageSequenceModified);
                }

                _initializedOnce = true;
                RegenerateCaches();
            }

            RefreshPayloadFairings();

            // enforce hard limits on staging.
            IStagingRules rules = Rules;
            if (_waitingForFirstStaging || Vessel.currentStage <= 0 || Vessel.currentStage <= rules.AutostageLimit)
                return;

            // this is for PSG preventing staging doing coasts, possibly it should be more specific of an API
            // (e.g. bool PSGIsCoasting) since it is getting tightly coupled.
            if (Vessel.currentStage <= ActiveAutoStageModuleLimit())
            {
                // force staging once if fairing conditions are met in the next stage, when it fires payload fairings only. Not on
                // rails, where a coast can meet them: the vessel is packed, so the fairing waits for the warp to end
                if (IsPayloadFairingOnlyStage(Vessel.currentStage - 1) && !WaitingForFairing() && MuUtils.PhysicsRunning())
                {
                    Stage();
                }

                return;
            }

            UpdateActiveModuleEngines(_allModuleEngines);
            UpdateBurnedResources();
            _shouldDropSolids = null; // invalidate the cache; _droppingSolids recomputes lazily if needed this update
            _partsDroppedInNextStageStale = true;

            // don't decouple active or idle engines or tanks
            if (InverseStageDecouplesActiveOrIdleEngineOrTank(Vessel.currentStage - 1, _burnedResources, _activeModuleEngines) &&
                !InverseStageReleasesClamps(Vessel.currentStage - 1))
            {
                return;
            }

            // prevent staging if we have unstable ullage and we have RCS
            if (InverseStageHasUnstableEngines(Vessel.currentStage - 1) && Core.Thrust.Limits.AutoRCSUllaging && Vessel.hasEnabledRCSModules() &&
                Core.Thrust.LastThrottle > 0)
            {
                _ullageRcs = true;
                return;
            }

            // Don't fire a stage that will activate a parachute, unless that parachute gets decoupled (checked before the
            // no-active-engines rule below, or a stage that runs dry in orbit fires the recovery chutes)
            if (HasStayingChutes(Vessel.currentStage - 1))
            {
                return;
            }

            // always stage if we have no active engines
            if (!InverseStageHasActiveEngines(Vessel.currentStage))
            {
                Stage();
                return;
            }

            // only fire a stage with payload fairings if the dynamic pressure, altitude, and aerothermal flux conditions are
            // respected: whatever else the stage drops waits with them, the dead engines and tanks below included
            if (WaitingForFairing())
            {
                return;
            }

            // prevent staging when the current stage has active engines and the next stage has any engines (but not decouplers or clamps)
            if (rules.HotStaging && InverseStageHasEngines(Vessel.currentStage - 1) &&
                !InverseStageFiresDecoupler(Vessel.currentStage - 1) && !InverseStageReleasesClamps(Vessel.currentStage - 1) &&
                LastNonZeroDVStageBurnTime() > rules.HotStagingLeadTime)
            {
                return;
            }

            // Always drop deactivated engines or tanks
            if (InverseStageDecouplesDeactivatedEngineOrTank(Vessel.currentStage - 1))
            {
                Stage();
                return;
            }

            // only release launch clamps if we're at nearly full thrust and no failed engines. The thrust is the whole thrust, not its
            // part along the control forward, and no thrust at all holds the clamps
            double maxThrust = VesselState.ThrustVectorMaxThrottle.magnitude;
            bool lowThrust = maxThrust <= 0 || VesselState.ThrustVectorLastFrame.magnitude / maxThrust < rules.ClampAutoStageThrustPct;
            if ((lowThrust || AnyFailedEngines(_allModuleEngines)) &&
                InverseStageReleasesClamps(Vessel.currentStage - 1))
            {
                // continually reset the PIDs while we have launch clamps to avoid integral windup
                Core.Attitude.Controller.Reset();
                return;
            }

            Stage();
        }

        // The fairing conditions protect the payload from the air, so they apply only on a body with an atmosphere. The
        // no-active-engines rule in OnFixedUpdate runs before them and stages a fairing whatever they say: with no thrust, the
        // next engines come first. An autopilot's stage limit (PSG's coasts) returns before that rule.
        private bool WaitingForFairing()
        {
            if (!HasPayloadFairing(Vessel.currentStage - 1) || !MainBody.atmosphere)
            {
                return false;
            }

            IStagingRules rules = Rules;
            if (rules.FairingMaxDynamicPressureEnabled && Core.VesselState.DynamicPressure > rules.FairingMaxDynamicPressure)
            {
                return true;
            }

            if (rules.FairingMinAltitudeEnabled && Core.VesselState.AltitudeASL < rules.FairingMinAltitude)
            {
                return true;
            }

            if (rules.FairingMaxAerothermalFluxEnabled && Core.VesselState.FreeMolecularAerothermalFlux > rules.FairingMaxAerothermalFlux)
            {
                return true;
            }

            return false;
        }

        // bypasses staging delays and other checks and immediately stages
        public void ImmediateStage()
        {
            // KSP refuses a stage during its staging cooldown: nothing is staged then, so the countdown and "Autostage once"
            // stay for the next call
            if (Vessel.isActiveVessel && !StageManager.CanSeparate)
                return;

            if (InverseStageFiresDecoupler(Vessel.currentStage - 1))
            {
                // the post delay starts
                _timer.DecouplerStaged(VesselState.Time);
            }

            if (!Vessel.isActiveVessel)
            {
                _currentActiveVessel = FlightGlobals.ActiveVessel;
                Debug.Log($"Mechjeb Autostage: Switching from {FlightGlobals.ActiveVessel.name} to vessel {Vessel.name} to stage");

                // the switch is done within the call (onVesselResumeStaging moves the status on); a refused switch leaves
                // the status as it was, and the next call tries again. The stage itself waits for the next call.
                _remoteStagingStatus = RemoteStagingState.WAITING_FOCUS;
                if (!FlightGlobals.ForceSetActiveVessel(Vessel))
                    _remoteStagingStatus = RemoteStagingState.DISABLED;
                return;
            }
            else
            {
                Debug.Log($"Mechjeb Autostage: Executing next stage on {FlightGlobals.ActiveVessel.name}");

                switch (_remoteStagingStatus)
                {
                    case RemoteStagingState.DISABLED:
                        StageManager.ActivateNextStage();
                        break;
                    // this vessel is active now: the switch is done, whether or not its event came
                    case RemoteStagingState.WAITING_FOCUS:
                    case RemoteStagingState.FOCUS_FINISHED:
                        StageManager.ActivateNextStage();
                        FlightGlobals.ForceSetActiveVessel(_currentActiveVessel);
                        Debug.Log($"Mechjeb Autostage: Has switching back to {FlightGlobals.ActiveVessel.name} ");
                        _remoteStagingStatus = RemoteStagingState.DISABLED;
                        break;
                }
            }

            _timer.Fired();

            if (AutostagingOnce)
                CancelAutostageOnce();
        }

        // stages once the timer allows it: not with no stage left, at or below the user's limit, or in the post delay (the
        // checks of OnFixedUpdate again, for other callers), and only once the pre-delay has run with Stage() asked every tick
        public void Stage()
        {
            if (_timer.Request(VesselState.Time, TimeWarp.fixedDeltaTime, Vessel.currentStage, ToLib(Rules)))
                ImmediateStage();
        }

        //determine whether it's safe to activate inverseStage
        private bool InverseStageDecouplesActiveOrIdleEngineOrTank(int inverseStage, List<int> tankResources, List<ModuleEngines> activeModuleEngines)
        {
            foreach (PartModule pm in _allDecouplers)
                if (pm.part.inverseStage == inverseStage &&
                    pm.IsUnfiredDecoupler(out Part decoupledPart) &&
                    HasActiveOrIdleEngineOrTankDescendant(decoupledPart, tankResources, activeModuleEngines))
                    return true;
            return false;
        }

        // An empty stage list (a failed stats run) is unknown, not zero: infinity, which keeps hot staging waiting.
        private double LastNonZeroDVStageBurnTime()
        {
            _stats.RequestUpdate();
            if (_vacStats.Count == 0)
                return double.PositiveInfinity;

            int kspStage = -1;
            int mjPhase;
            double dt = 0f;

            // Find the last MJ phase and corresponding KSP stage with non-zero burn time
            for (mjPhase = _vacStats.Count - 1; mjPhase >= 0; mjPhase--)
                if (_vacStats[mjPhase].DeltaTime > 0)
                {
                    kspStage = _vacStats[mjPhase].KSPStage;
                    break;
                }

            // Sum the burn time of all MJ phases with the same KSP stage number
            for (; mjPhase >= 0 && _vacStats[mjPhase].KSPStage == kspStage; mjPhase--)
                dt += _vacStats[mjPhase].DeltaTime;

            return dt;
        }

        // allModuleEngines => IsEngine() && !IsSepratron()
        private bool InverseStageHasActiveEngines(int inverseStage)
        {
            foreach (ModuleEngines engine in _allModuleEngines)
                if (engine.part.inverseStage >= inverseStage && engine.EngineHasFuel())
                    return true;
            return false;
        }

        private bool InverseStageHasEngines(int inverseStage)
        {
            if (_inverseStageHasEngines.TryGetValue(inverseStage, out bool result))
                return result;
            result = _allModuleEngines.FirstOrDefault(me => me.part.inverseStage == inverseStage) != null;
            _inverseStageHasEngines.Add(inverseStage, result);
            return result;
        }

        private bool InverseStageHasUnstableEngines(int inverseStage)
        {
            // don't just blindly add caching here because this value is volatile and changes with ullage status
            foreach (ModuleEngines engine in _allModuleEngines)
                if (engine.part.inverseStage == inverseStage && engine.part.UnstableUllage())
                    return true;

            return false;
        }

        private bool AnyFailedEngines(List<ModuleEngines> allEngines)
        {
            foreach (ModuleEngines engine in allEngines)
            {
                Part p = engine.part;
                if (p.inverseStage >= Vessel.currentStage && !p.IsDecoupledInStage(Vessel.currentStage - 1) && engine.isEnabled &&
                    !engine.EngineIgnited && engine.allowShutdown)
                    return true;
            }

            return false;
        }

        private void UpdateActiveModuleEngines(List<ModuleEngines> allEngines)
        {
            _activeModuleEngines.Clear();
            foreach (ModuleEngines engine in allEngines)
            {
                Part p = engine.part;
                // a flamed out engine cannot burn anything, so it must not keep tanks alive: an LFO booster that has run its
                // oxidizer dry still has leftover LF, and a burned out SRB is still isEnabled
                if (p.inverseStage < Vessel.currentStage || !engine.isEnabled || engine.getFlameoutState)
                    continue;

                // an engine which is being dropped only keeps tanks alive while it is running, since a running engine with
                // drop tanks is held by those tanks rather than by itself (see EnginesHaveDropTanks)
                if (p.IsDecoupledInStage(Vessel.currentStage - 1) && (!engine.EngineHasFuel() || engine.IsUnrestartableDeadEngine()))
                    continue;

                _activeModuleEngines.Add(engine);
            }
        }

        // the parts the decouplers of the next stage drop, lazily collected once per fixed update
        private List<Part> PartsDroppedInNextStage()
        {
            if (!_partsDroppedInNextStageStale)
                return _partsDroppedInNextStage;

            _partsDroppedInNextStage.Clear();
            foreach (PartModule pm in _allDecouplers)
                if (pm.part.inverseStage == Vessel.currentStage - 1 && pm.IsUnfiredDecoupler(out Part decoupledPart))
                    AddPartAndDescendants(decoupledPart, _partsDroppedInNextStage);

            _partsDroppedInNextStageStale = false;
            return _partsDroppedInNextStage;
        }

        private static void AddPartAndDescendants(Part p, List<Part> parts)
        {
            if (p is null)
                return;

            parts.Add(p);

            for (int i = 0; i < p.children.Count; i++)
                AddPartAndDescendants(p.children[i], parts);
        }

        // a running engine with drop tanks does not hold the stage itself, its drop tanks do (it keeps them alive in
        // _activeModuleEngines) until they are empty.  so a booster which crossfeeds from the core after its own tanks run dry
        // is still dropped, while engines with no tanks of their own (like the Atlas booster engines) are held until they
        // burn out.
        private bool EnginesHaveDropTanks(Part p)
        {
            bool found = false;

            foreach (ModuleEngines engine in _activeModuleEngines)
            {
                if (engine.part != p)
                    continue;
                if (!EngineHasDropTanks(engine))
                    return false;
                found = true;
            }

            return found;
        }

        // true if the engine can draw on a tank which is dropped along with it in the next stage, whether or not that tank is
        // empty yet.  this uses the capacity, so that the engine still has its drop tanks after it has drained them.
        private bool EngineHasDropTanks(ModuleEngines engine)
        {
            List<Part> dropped = PartsDroppedInNextStage();

            foreach (Propellant propellant in engine.propellants)
            {
                if (propellant.id == PartResourceLibrary.ElectricityHashcode)
                    continue;

                bool noFlow = propellant.GetFlowMode() == ResourceFlowMode.NO_FLOW;

                for (int i = 0; i < dropped.Count; i++)
                {
                    Part t = dropped[i];

                    if (!t.Resources.Contains(propellant.id))
                        continue;
                    if (t.Resources.Get(propellant.id).maxAmount <= t.resourceRequestRemainingThreshold)
                        continue;

                    if (noFlow ? engine.part == t : engine.part.crossfeedPartSet.ContainsPart(t))
                        return true;
                }
            }

            return false;
        }

        // Find resources burned by the active engines, which includes running engines with drop tanks that are being dropped
        // themselves (so we wait until tanks are empty before releasing drop tanks)
        private void UpdateBurnedResources()
        {
            _burnedResources.Clear();
            _activeModuleEngines.Slinq().SelectMany(eng => eng.propellants.Slinq()).Select(prop => prop.id).AddTo(_burnedResources);
        }

        // detect if this part is an SRB, will be dropped in the next stage, and the boosters being dropped are no
        // longer pulling their weight (their TWR has fallen to or below the whole rocket's TWR)
        private bool IsBurnedOutSrbDecoupledInNextStage(Part p) => Rules.DropSolids && p.IsThrottleLockedEngine() && p.IsDecoupledInStage(Vessel.currentStage - 1) && _droppingSolids;

        // Drop boosters once the highest-TWR stack that will be decoupled in the next stage has dropped to or below
        // DropSolidsTwrPct of the whole rocket's current TWR (gravity cancels, so we compare thrust/mass
        // accelerations directly).  Comparing each booster stack against the whole-rocket TWR is equivalent to
        // comparing it against the remaining core TWR, since the whole-rocket TWR is the mass-weighted average of
        // the stacks and the core.
        private bool ShouldDropSolids()
        {
            IStagingRules rules = Rules;
            if (!rules.DropSolids)
                return false;

            double referenceAccel = VesselState.CurrentThrustAcceleration * rules.DropSolidsTwrPct;
            double maxStackAccel = 0;

            foreach (PartModule pm in _allDecouplers)
            {
                if (pm.part.inverseStage != Vessel.currentStage - 1)
                    continue;
                if (!pm.IsUnfiredDecoupler(out Part decoupledPart))
                    continue;

                double thrust = 0;
                double mass = 0;
                SumStackThrustAndMass(decoupledPart, ref thrust, ref mass);

                if (mass <= 0)
                    continue;

                double accel = thrust / mass;
                if (accel > maxStackAccel)
                    maxStackAccel = accel;
            }

            return maxStackAccel <= referenceAccel;
        }

        // recursively sum the current thrust and mass of a decoupled subtree (one detached stack)
        private static void SumStackThrustAndMass(Part p, ref double thrust, ref double mass)
        {
            if (p is null)
                return;

            mass += p.mass + p.GetResourceMass();

            for (int i = 0; i < p.Modules.Count; i++)
                if (p.Modules[i] is ModuleEngines engine)
                    thrust += engine.finalThrust;

            for (int i = 0; i < p.children.Count; i++)
                SumStackThrustAndMass(p.children[i], ref thrust, ref mass);
        }

        //detect if a part is above an active or idle engine in the part tree
        private bool HasActiveOrIdleEngineOrTankDescendant(Part p, List<int> tankResources, List<ModuleEngines> activeModuleEngines)
        {
            if (p is null)
                return false;

            if (!IsBurnedOutSrbDecoupledInNextStage(p))
            {
                // a sepratron is not an engine that holds the stage, but its part can still be a drop tank feeding engines
                // that are (a booster tank with a built-in separation motor, e.g. the R-7 blocks B/V/G/D).  Running engines
                // with drop tanks defer to those tanks (EnginesHaveDropTanks), so skipping the tanks here as well would leave
                // nothing holding the stage.  A real sepratron's own fuel is never matched below: its engine is not in
                // activeModuleEngines.
                if (!p.IsSepratron() && (p.State == PartStates.ACTIVE || p.State == PartStates.IDLE) && p.EngineHasFuel() &&
                    !p.IsUnrestartableDeadEngine() && !EnginesHaveDropTanks(p))
                {
                    return true; // TODO: properly check if ModuleEngines is active
                }

                foreach (ModuleEngines engine in activeModuleEngines)
                {
                    foreach (Propellant propellant in engine.propellants)
                    {
                        if (!p.Resources.Contains(propellant.id))
                            continue;
                        PartResource r = p.Resources.Get(propellant.id);

                        if (r.amount <= p.resourceRequestRemainingThreshold)
                            continue;
                        if (r.info.id == PartResourceLibrary.ElectricityHashcode)
                            continue;
                        if (!tankResources.Contains(r.info.id))
                            continue;

                        if (propellant.GetFlowMode() == ResourceFlowMode.NO_FLOW)
                        {
                            if (engine.part == p)
                                return true;
                        }
                        else
                        {
                            if (engine.part.crossfeedPartSet.ContainsPart(p))
                                return true;
                        }
                    }
                }
            }

            for (int i = 0; i < p.children.Count; i++)
            {
                if (HasActiveOrIdleEngineOrTankDescendant(p.children[i], tankResources, activeModuleEngines))
                {
                    return true;
                }
            }

            return false;
        }

        //determine whether activating inverseStage will fire any sort of decoupler. This
        //is used to tell whether we should delay activating the next stage after activating inverseStage
        private bool InverseStageFiresDecoupler(int inverseStage)
        {
            if (_inverseStageFiresDecouplerCache.TryGetValue(inverseStage, out bool result))
                return result;
            result = Vessel.Parts.FirstOrDefault(p => p.inverseStage == inverseStage && p.IsUnfiredDecoupler(out Part _)) != null;
            _inverseStageFiresDecouplerCache.Add(inverseStage, result);
            return result;
        }

        //determine whether activating inverseStage will release launch clamps
        private bool InverseStageReleasesClamps(int inverseStage)
        {
            if (_inverseStageReleasesClampsCache.TryGetValue(inverseStage, out bool result))
                return result;
            result = Vessel.Parts.FirstOrDefault(p => p.inverseStage == inverseStage && p.IsLaunchClamp()) != null;
            _inverseStageReleasesClampsCache.Add(inverseStage, result);
            return result;
        }

        //determine whether inverseStage sheds a dead engine
        private bool InverseStageDecouplesDeactivatedEngineOrTank(int inverseStage)
        {
            foreach (PartModule pm in _allDecouplers)
                if (pm.part.inverseStage == inverseStage && pm.IsUnfiredDecoupler(out Part decoupledPart) &&
                    HasDeactivatedEngineOrTankDescendant(decoupledPart))
                    return true;
            return false;
        }

        //detect if a part is above a deactivated engine or fuel tank
        private static bool HasDeactivatedEngineOrTankDescendant(Part p)
        {
            if (p is null)
                return false;

            if (p.State == PartStates.DEACTIVATED && p.IsEngine() && !p.IsSepratron())
            {
                return true; // TODO: yet more ModuleEngine lazy checks
            }

            //check if this is a new-style fuel tank that's run out of resources:
            bool hadResources = false;
            bool hasResources = false;
            for (int i = 0; i < p.Resources.Count; i++)
            {
                PartResource r = p.Resources[i];
                if (r.info.id == PartResourceLibrary.ElectricityHashcode) continue;
                if (r.maxAmount > p.resourceRequestRemainingThreshold) hadResources = true;
                if (r.amount > p.resourceRequestRemainingThreshold) hasResources = true;
            }

            if (hadResources && !hasResources) return true;

            if (p.IsEngine() && !p.EngineHasFuel()) return true;

            for (int i = 0; i < p.children.Count; i++)
            {
                if (HasDeactivatedEngineOrTankDescendant(p.children[i]))
                    return true;
            }

            return false;
        }

        //determine if there are chutes being fired that wouldn't also get decoupled
        private bool HasStayingChutes(int inverseStage)
        {
            if (_hasStayingChutesCache.TryGetValue(inverseStage, out bool result))
                return result;
            result = Vessel.Parts.FirstOrDefault(p => p.inverseStage == inverseStage && p.IsParachute() && !p.IsDecoupledInStage(inverseStage)) !=
                null;
            _hasStayingChutesCache.Add(inverseStage, result);
            return result;
        }

        // ---- payload fairings ----
        //
        // The fairing conditions hold back a stage with a payload fairing in it. Which parts are payload fairings is the
        // player's choice over MechJeb's guess (MechJebLib.Staging.PayloadFairings): a stock fairing capped with a nose, a
        // Procedural Fairings side on a Payload base, and a decoupler named a fairing that carries nothing (RSB's PLFs) are
        // guessed. Any other decoupler that releases only itself and carries nothing (a mod's shroud halves) is offered,
        // never guessed. The choice is saved in the file of the vessel's name (TYPE), so the next launch of the rocket keeps
        // it, by the parts' craftIDs, which every launch of a craft keeps.

        private const string PAYLOAD_FAIRINGS_NODE  = "PayloadFairings";
        private const string PAYLOAD_FAIRINGS_VALUE = "part";

        /// <summary>A row of the choice: the parts of one fairing (its halves, a base's sides), chosen together.</summary>
        internal sealed class PayloadFairingGroup
        {
            public readonly List<Part>   Parts = new List<Part>();
            public readonly List<string> Keys  = new List<string>();
            public          FairingKind  Kind;
            public          bool         Interstage;
            public          string       Title;

            /// <summary>A stock fairing left open (no nose, no part above it): not guessed, and no interstage either.</summary>
            public bool Open;

            /// <summary>The stage that fires it, read now: the player may move it in the staging list.</summary>
            public int Stage => Parts.Count > 0 && Parts[0] != null ? Parts[0].inverseStage : -1;
        }

        private readonly PayloadFairingChoice      _payloadFairingChoice = new PayloadFairingChoice();
        private readonly List<PayloadFairingGroup> _payloadFairingGroups = new List<PayloadFairingGroup>();
        private readonly HashSet<Part>             _payloadFairingParts  = new HashSet<Part>();
        // the chosen parts that drop other parts with them, which no autopilot's stage limit lets through
        private readonly HashSet<Part>                 _payloadFairingDropParts = new HashSet<Part>();
        private readonly List<FairingCandidate>        _fairingCandidates       = new List<FairingCandidate>();
        private readonly List<Part>                    _fairingCandidateParts   = new List<Part>();
        private readonly List<ModuleProceduralFairing> _stockFairingCandidates  = new List<ModuleProceduralFairing>();
        private readonly Dictionary<int, bool>         _payloadFairingOnlyStageCache = new Dictionary<int, bool>(16);

        // what the candidates were found on: a change of any rescans them. The staging hash (every part's stage and staging
        // switch) catches a part moved in the staging list or its staging turned off, which fire no event this module hears
        // before autostage first runs; it is read once a frame
        private bool   _fairingsStale = true;
        private Vessel _fairingsVessel;
        private int    _fairingsPartCount = -1;
        private int    _fairingsCurrentStage = int.MinValue;
        private int    _fairingsStagingHash;
        private int    _fairingsHashFrame = -1;

        /// <summary>Moves on each rescan of the candidates and each change of the choice: a view remakes its texts only then.</summary>
        internal int PayloadFairingsVersion { get; private set; }

        /// <summary>The vessel's fairings and fairing-like decouplers not staged yet, one row per fairing, the first to fire first.</summary>
        internal IReadOnlyList<PayloadFairingGroup> PayloadFairingGroups
        {
            get
            {
                RefreshPayloadFairings();
                return _payloadFairingGroups;
            }
        }

        /// <summary>Whether the row's fairing is a payload fairing: the player's choice, else MechJeb's guess.</summary>
        internal bool PayloadFairingChosen(int group)
        {
            IReadOnlyList<PayloadFairingGroup> groups = PayloadFairingGroups;
            return group >= 0 && group < groups.Count && GroupChosen(groups[group]);
        }

        /// <summary>The player's choice for every part of the row's fairing.</summary>
        internal void ChoosePayloadFairing(int group, bool chosen)
        {
            IReadOnlyList<PayloadFairingGroup> groups = PayloadFairingGroups;
            if (group < 0 || group >= groups.Count)
                return;

            foreach (string key in groups[group].Keys)
                _payloadFairingChoice.Choose(key, chosen);

            Dirty = true;
            ApplyPayloadFairingChoice();
        }

        /// <summary>Forgets the player's choice: every fairing is guessed again.</summary>
        internal void GuessPayloadFairings()
        {
            _payloadFairingChoice.Clear();
            Dirty = true;
            ApplyPayloadFairingChoice();
        }

        /// <summary>Whether no fairing on the vessel was chosen by the player: what is shown is MechJeb's guess.</summary>
        internal bool PayloadFairingsGuessed
        {
            get
            {
                // by index: the view asks every frame, and an interface's enumerator is boxed
                RefreshPayloadFairings();
                for (int i = 0; i < _payloadFairingGroups.Count; i++)
                foreach (string key in _payloadFairingGroups[i].Keys)
                    if (_payloadFairingChoice.HasDecision(key))
                        return false;
                return true;
            }
        }

        /// <summary>
        ///     Whether the rocket has any decision of the player's saved, a jettisoned part's or an older design's of the same
        ///     name included: Guess again forgets them all.
        /// </summary>
        internal bool PayloadFairingsDecided => _payloadFairingChoice.Count > 0;

        private bool GroupChosen(PayloadFairingGroup g) => _payloadFairingChoice.IsChosen(g.Keys, g.Kind, g.Interstage);

        // rescans the candidates when the vessel, its parts, its stage or its staging changed, or a stock fairing was jettisoned
        // by hand; cheap otherwise (the view asks every frame)
        private void RefreshPayloadFairings()
        {
            Vessel v = Vessel;
            if (v == null)
            {
                if (_payloadFairingGroups.Count > 0 || _fairingsVessel != null)
                {
                    _fairingsVessel = null;
                    _payloadFairingGroups.Clear();
                    ApplyPayloadFairingChoice();
                }

                return;
            }

            if (!_fairingsStale && ReferenceEquals(v, _fairingsVessel) && v.parts.Count == _fairingsPartCount && v.currentStage == _fairingsCurrentStage &&
                !StagingChanged(v))
                return;

            ScanPayloadFairings(v);
            // fresh only once scanned: a scan that threw is tried again
            _fairingsStale        = false;
            _fairingsVessel       = v;
            _fairingsPartCount    = v.parts.Count;
            _fairingsCurrentStage = v.currentStage;
            _fairingsStagingHash  = StagingHash(v);
            _fairingsHashFrame    = Time.frameCount;
            ApplyPayloadFairingChoice();
        }

        private bool StagingChanged(Vessel v)
        {
            if (_fairingsHashFrame == Time.frameCount)
                return false;
            _fairingsHashFrame = Time.frameCount;

            foreach (ModuleProceduralFairing stock in _stockFairingCandidates)
                if (stock == null || !stock.CanMove)
                    return true;

            return StagingHash(v) != _fairingsStagingHash;
        }

        private static int StagingHash(Vessel v)
        {
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < v.parts.Count; i++)
                {
                    Part p = v.parts[i];
                    hash = hash * 31 + ((p.inverseStage << 1) | (p.stagingOn ? 1 : 0));
                }

                return hash;
            }
        }

        private void ScanPayloadFairings(Vessel v)
        {
            _fairingCandidates.Clear();
            _fairingCandidateParts.Clear();
            _stockFairingCandidates.Clear();

            foreach (Part p in v.parts)
            {
                // a stage already fired (a stock fairing's base stays after its panels went), or a part staging never fires (its
                // staging turned off: it shows its parent's stage, and the player deploys it by hand or an action group)
                if (p.partInfo == null || p.inverseStage >= v.currentStage || !p.stagingOn || !p.hasStagingIcon)
                    continue;

                FairingKind kind;
                bool interstage;
                try
                {
                    if (!FairingCandidateOf(p, out kind, out interstage))
                        continue;
                }
                catch (System.Exception e)
                {
                    // one broken part (a mod's) is no fairing; the vessel's other fairings still are
                    Debug.LogWarning($"[MechJeb2] Autostage: skipping part {p.partInfo.name} looking for payload fairings: {e}");
                    continue;
                }

                if (kind == FairingKind.Stock)
                    _stockFairingCandidates.Add(p.FindModuleImplementing<ModuleProceduralFairing>());
                _fairingCandidateParts.Add(p);
                _fairingCandidates.Add(new FairingCandidate(PayloadFairings.Key(p.craftID, p.partInfo.name), p.parent != null ? p.parent.craftID : 0,
                    p.partInfo.name, p.inverseStage, kind, interstage));
            }

            _payloadFairingGroups.Clear();
            foreach (List<int> members in PayloadFairings.Group(_fairingCandidates))
            {
                FairingCandidate first = _fairingCandidates[members[0]];
                Part firstPart = _fairingCandidateParts[members[0]];
                var g = new PayloadFairingGroup { Kind = first.Kind, Interstage = first.Interstage, Title = firstPart.partInfo.title };
                if (first.Kind == FairingKind.Stock && first.Interstage)
                    g.Open = !firstPart.FindModuleImplementing<ModuleProceduralFairing>().IsInterstage();
                foreach (int i in members)
                {
                    g.Parts.Add(_fairingCandidateParts[i]);
                    g.Keys.Add(_fairingCandidates[i].Key);
                }

                _payloadFairingGroups.Add(g);
            }
        }

        private static bool FairingCandidateOf(Part p, out FairingKind kind, out bool interstage)
        {
            ModuleProceduralFairing stock = p.FindModuleImplementing<ModuleProceduralFairing>();
            if (stock != null)
            {
                // a base with no fairing built, or one deployed already (by staging, or by hand), jettisons nothing when staged.
                // One closed onto a part above it, or left open, isn't guessed
                kind       = FairingKind.Stock;
                interstage = !stock.ClosesOverAPayload();
                return stock.CanMove && stock.HasPanels();
            }

            if (p.IsProceduralFairing())
            {
                // a side on an adapter, or on no base at all, isn't guessed
                kind       = FairingKind.Procedural;
                interstage = p.ProceduralFairingMode() != "Payload";
                return true;
            }

            // a panel carries nothing; a decoupler that releases itself with parts hanging from it (a fairing adapter, or a stack
            // decoupler in a rocket built from the top down) drops them too
            interstage = p.children.Count > 0;
            return p.IsFairingDecouplerCandidate(out kind);
        }

        // the chosen parts, which the stage checks read
        private void ApplyPayloadFairingChoice()
        {
            _payloadFairingParts.Clear();
            _payloadFairingDropParts.Clear();
            foreach (PayloadFairingGroup g in _payloadFairingGroups)
            {
                if (!GroupChosen(g))
                    continue;
                bool drops = PayloadFairings.DropsOtherParts(g.Kind, g.Interstage);
                foreach (Part p in g.Parts)
                {
                    _payloadFairingParts.Add(p);
                    if (drops) _payloadFairingDropParts.Add(p);
                }
            }

            _hasFairingCache.Clear();
            _payloadFairingOnlyStageCache.Clear();
            PayloadFairingsVersion++;
        }

        /// <summary>
        ///     Whether the stage fires a chosen payload fairing, which waits for the fairing conditions: the whole stage waits,
        ///     whatever else it fires or drops. In OnFixedUpdate, the checks that hold a stage (engines or tanks still running,
        ///     unstable ullage, staying parachutes) and the no-active-engines rule run before it; hot staging, the drop of dead
        ///     engines and tanks, and clamp release wait with it. The player who wants a stage to go unhindered unchecks its
        ///     fairing.
        /// </summary>
        private bool HasPayloadFairing(int inverseStage)
        {
            if (_hasFairingCache.TryGetValue(inverseStage, out bool result))
                return result;

            result = false;
            foreach (Part p in _payloadFairingParts)
                if (p != null && p.inverseStage == inverseStage)
                {
                    result = true;
                    break;
                }

            _hasFairingCache.Add(inverseStage, result);
            return result;
        }

        /// <summary>Whether the next stage fires chosen payload fairings and nothing else, with autostaging on or off.</summary>
        internal bool NextStageIsPayloadFairingOnly
        {
            get
            {
                RefreshPayloadFairings();
                return IsPayloadFairingOnlyStage(Vessel.currentStage - 1);
            }
        }

        /// <summary>
        ///     Whether the stage fires chosen payload fairings and nothing else, which an autopilot's stage limit lets through
        ///     once the fairing conditions are met: such a stage can't light an engine or drop a stage in a coast. A chosen
        ///     decoupler that carries other parts makes no such stage. A part whose staging is off fires with no stage.
        /// </summary>
        private bool IsPayloadFairingOnlyStage(int inverseStage)
        {
            if (_payloadFairingOnlyStageCache.TryGetValue(inverseStage, out bool result))
                return result;

            result = HasPayloadFairing(inverseStage);
            if (result)
                foreach (Part p in Vessel.parts)
                    if (p.hasStagingIcon && p.stagingOn && p.inverseStage == inverseStage &&
                        (!_payloadFairingParts.Contains(p) || _payloadFairingDropParts.Contains(p)))
                    {
                        result = false;
                        break;
                    }

            _payloadFairingOnlyStageCache.Add(inverseStage, result);
            return result;
        }
    }
}
