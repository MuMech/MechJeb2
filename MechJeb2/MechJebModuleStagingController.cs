extern alias JetBrainsAnnotations;
using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using MechJebLib.FuelFlowSimulation;
using MechJebLibBindings;
using Smooth.Slinq;
using UnityEngine;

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
        public readonly EditableInt AutostageLimit = 0;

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

        private readonly Dictionary<object, int> _autoStageModuleLimit = new Dictionary<object, int>();

        public void AutoStageLimitRequest(int stage, object user) => _autoStageModuleLimit[user] = stage;

        public void AutoStageLimitRemove(object user)
        {
            if (_autoStageModuleLimit.ContainsKey(user))
                _autoStageModuleLimit.Remove(user);
        }

        private int ActiveAutoStageModuleLimit()
        {
            int limit = 0;
            foreach (int value in _autoStageModuleLimit.Values)
            {
                if (value > limit)
                    limit = value;
            }

            return limit;
        }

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
        // which ReleaseControl keeps. Saved per vessel; dev saved it as the Utilities window's autostageSavedState, which
        // FormerLocalValues reads until this module saved its own.
        [Persistent(pass = (int)Pass.LOCAL)]
        public bool AutostageSwitch;

        public override (string Module, string Name, string NewName)[] FormerLocalValues { get; } =
            { ("MechJebModuleThrustWindow", "autostageSavedState", nameof(AutostageSwitch)) };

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
        }

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            if (HighLogic.LoadedSceneIsFlight)
                AutostageSwitch = AutostageSaved;

            base.OnSave(local, type, global);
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

        protected override void OnModuleEnabled() => _autoStageModuleLimit.Clear();

        protected override void OnModuleDisabled()
        {
            AutostagingOnce = false;
            _autostageOnceUsers.Clear();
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
        private double _lastStageTime;
        private bool? _shouldDropSolids;
        private bool _countingDown;

        // lazily computed (and cached) once per fixed update, only when first needed
        private bool _droppingSolids => _shouldDropSolids ??= ShouldDropSolids();
        private double _stageCountdownStart;
        private double _lastStageRequestTime;
        private Vessel _currentActiveVessel;
        private bool _initializedOnce;

        public override void OnFixedUpdate()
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

            // enforce hard limits on staging.
            IStagingRules rules = Rules;
            if (_waitingForFirstStaging || Vessel.currentStage <= 0 || Vessel.currentStage <= rules.AutostageLimit)
                return;

            // this is for PSG preventing staging doing coasts, possibly it should be more specific of an API
            // (e.g. bool PSGIsCoasting) since it is getting tightly coupled.
            if (Vessel.currentStage <= ActiveAutoStageModuleLimit())
            {
                // force staging once if fairing conditions are met in the next stage
                if (HasFairing(Vessel.currentStage - 1) && !WaitingForFairing())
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
                if (!Vessel.ActionGroups[KSPActionGroup.RCS])
                    Vessel.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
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

            // only decouple fairings if the dynamic pressure, altitude, and aerothermal flux conditions are respected
            if (WaitingForFairing())
            {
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
        // no-active-engines rule in OnFixedUpdate runs before them and stages a fairing whatever they say.
        private bool WaitingForFairing()
        {
            if (!HasFairing(Vessel.currentStage - 1) || !MainBody.atmosphere)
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
                // track the last stage time for the post delay
                _lastStageTime = VesselState.Time;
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

            _countingDown = false;

            if (AutostagingOnce)
                CancelAutostageOnce();
        }

        public void Stage()
        {
            // do not stage if:  1. we have no more stages or 2. we've hit the user configured limit or 3. we're still in the post delay
            // (this deliberately duplicates checks from OnFixedUpdate() for other callers)
            IStagingRules rules = Rules;
            if (Vessel.currentStage <= 0 || Vessel.currentStage <= rules.AutostageLimit || VesselState.Time - _lastStageTime < rules.AutostagePostDelay)
                return;

            // enforce the predelay: the countdown runs while Stage() is asked every tick; a tick without the request (the
            // condition stopped holding, or the module was off) starts it over
            if (!_countingDown || VesselState.Time - _lastStageRequestTime > 1.5 * TimeWarp.fixedDeltaTime)
            {
                _countingDown = true;
                _stageCountdownStart = VesselState.Time;
            }

            _lastStageRequestTime = VesselState.Time;

            if (VesselState.Time - _stageCountdownStart >= rules.AutostagePreDelay)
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

        // determine if there is a fairing to be deployed
        private bool HasFairing(int inverseStage)
        {
            if (_hasFairingCache.TryGetValue(inverseStage, out bool result))
                return result;
            result = HasFairingUncached(inverseStage);
            _hasFairingCache.Add(inverseStage, result);
            return result;
        }

        private readonly List<Part> _partsInStage = new List<Part>();

        private bool HasFairingUncached(int inverseStage)
        {
            _partsInStage.Clear();
            Vessel.parts.Slinq().Where((p, s) => p.hasStagingIcon && p.inverseStage == s, inverseStage).AddTo(_partsInStage);

            // proc parts are reasonably easy, but all the parts in the stage must be payload fairings for them to
            // be treated as payload fairings here.  a payload fairing and a stack decoupler will bypass the fairing
            // checks which will then cause it to be detatched normally when the stack decouples, fixing the issue where
            // fairings block stack separation.

            // ReSharper disable once SuggestVarOrType_Elsewhere
            if (_partsInStage.Slinq().Any(p => p.IsProceduralFairing()))
                // if we have any PF in the stage we must have ALL payload fairings, and we do not do the
                // decoupler check below
                return _partsInStage.Slinq().All(p => p.IsProceduralFairingPayloadFairing());

            // this is simple, but subtle:
            //   1. we do not identify fairings as separate from decouplers here because of part mods like RSB
            //      which only put a stock decoupler in the staging.
            //   2. if we see ONLY decouplers with no child parts and no other parts we assume payload fairing
            //   3. an interstage fairing mixed with a stack decoupler will not be identified as a fairing.
            //   4. a stack decoupler alone in the stage (like RO hotstaging) will not be identified as a fairing
            //      (stack decouplers have children).
            //   5. a payload fairing placed in a stage with a stack decoupler will also not be identified as a
            //      payload fairing now (fixing payload fairings causing stacks to not decouple).
            // if a user requires an interstage fairing that is alone in a stage with no stack decoupler, engine, or
            // anything else in the stage (for cinematics?) then the user MUST use proc fairings.
            return _partsInStage.Slinq().All(p => ((p.IsDecoupler() && p.children.Count == 0) || p.HasModule<ModuleProceduralFairing>()) && !p.IsLaunchClamp());
        }
    }
}
