extern alias JetBrainsAnnotations;
using System.Collections.Generic;
using KSP.UI.Screens;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Staging;
using MechJebLibBindings.FuelFlowSimulation;
using UnityEngine;

namespace MuMech
{
    public class MechJebModuleStagingController : ComputerModule, IStagingRules
    {
        public MechJebModuleStagingController(MechJebCore core)
            : base(core)
        {
            Priority      = 1000;
            _lastBurnTime = LastNonZeroDVStageBurnTime;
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
        }

        public void ClearRulesOverride(object user)
        {
            if (!ReferenceEquals(RulesOverrideUser, user)) return;
            RulesOverrideUser = null;
            _rulesOverride    = null;
        }

        public bool AutostagingOnce;

        private bool _waitingForFirstStaging;

        // the rules and their timer: the stage limits the autopilots request, the post delay and the pre-delay's countdown
        private readonly StagingController _staging = new StagingController();

        public void AutoStageLimitRequest(int stage, object user) => _staging.Timer.LimitRequest(user, stage);

        public void AutoStageLimitRemove(object user) => _staging.Timer.LimitRemove(user);

        private int ActiveAutoStageModuleLimit() => _staging.Timer.ActiveModuleLimit();

        private static StagingRuleSettings ToLib(IStagingRules r) =>
            new StagingRuleSettings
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

        private MechJebModuleStageStats _stats    => Core.GetComputerModule<MechJebModuleStageStats>();
        private List<FuelStats>         _vacStats => _stats.VacStats;

        // the vessel as the staging rules read it: rebuilt when the vessel or its staging changes, refreshed each tick past a
        // hard limit and by ImmediateStage. Made on the first refresh, so a vessel that never stages has none
        private SimVesselManager _stagingVessel;
        private bool _stagingVesselStale = true;

        // the failure of the staging vessel's refresh in ImmediateStage is logged once, until a refresh succeeds again
        private bool _stagingVesselFailureLogged;

        // the staging rules' answers per stage and buffers, kept between ticks, and the chosen payload fairings
        private readonly StagingPredicateCache _predicateCache = new StagingPredicateCache(PartResourceLibrary.ElectricityHashcode);

        // LastNonZeroDVStageBurnTime as a delegate made once, so that a tick makes none
        private readonly System.Func<double> _lastBurnTime;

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
            _stagingVesselStale = true;
        }

        // built again when an event marked it stale, or when its Update() finds a part KSP moved to another stage or a resource
        // on a part built with none and no module (SimVesselManager.StagingChanged)
        private void RefreshStagingVessel()
        {
            _stagingVessel ??= new SimVesselManager(fillStagingFacts: true);

            if (!_stagingVesselStale)
            {
                _stagingVessel.Update();
                if (!_stagingVessel.StagingChanged)
                {
                    _stagingVesselFailureLogged = false;
                    return;
                }
            }

            // the crossfeed sets the build copies: KSP rebuilds them after a fuel line change only when they are next asked for
            Vessel.UpdateResourceSetsIfDirty();
            // a Build() that throws leaves a vessel built in part: the next tick builds it again
            _stagingVesselStale = true;
            _stagingVessel.Build(Vessel);
            _stagingVesselStale         = false;
            _stagingVesselFailureLogged = false;
            // the answers per stage follow the old numbering when KSP moved a part to another stage, and the buffers hold the
            // old vessel's parts; the chosen payload fairings stay
            _predicateCache.Clear();
        }

        private void OnGUIStageSequenceModified() => RegenerateCaches();

        private void OnVesselModified(Vessel v)
        {
            if (Vessel == v) RegenerateCaches();
        }

        // KSP makes neither of these a vessel modification: a part's priority (its stage or its resource priority) and a
        // crossfeed toggle (the crossfeed sets). The SimVessel reads both only when it is built.
        private void OnPartStagingOrFlowChanged(Part p)
        {
            if (p != null && p.vessel == Vessel) _stagingVesselStale = true;
        }

        // a fuel line connected or cut: the crossfeed sets change, with no vessel modification
        private void OnPartFuelLookupChanged(GameEvents.HostedFromToAction<bool, Part> data) => OnPartStagingOrFlowChanged(data.from);

        private void ClearCaches()
        {
            _predicateCache.Clear();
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
            GameEvents.onPartPriorityChanged.Remove(OnPartStagingOrFlowChanged);
            GameEvents.onPartCrossfeedStateChange.Remove(OnPartStagingOrFlowChanged);
            GameEvents.onPartFuelLookupStateChange.Remove(OnPartFuelLookupChanged);
            _stagingVessel?.Dispose();
            _stagingVessel = null;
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

        protected override void OnModuleEnabled() => _staging.Timer.ClearLimits();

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
        private Vessel _currentActiveVessel;
        private bool _initializedOnce;

        // the RCS group is held for the ullage only on the ticks StagingDecision answers HOLD_FOR_ULLAGE_RCS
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
                    GameEvents.onPartPriorityChanged.Add(OnPartStagingOrFlowChanged);
                    GameEvents.onPartCrossfeedStateChange.Add(OnPartStagingOrFlowChanged);
                    GameEvents.onPartFuelLookupStateChange.Add(OnPartFuelLookupChanged);
                }

                _initializedOnce = true;
                RegenerateCaches();
            }

            RefreshPayloadFairings();

            // under a hard limit (the pad before the first stage, the autostage limit) the rules decide nothing and ask no part
            // question: the inputs, the rules and the staging vessel aren't read, and a stale vessel is built on the next tick
            // past the limit
            if (StagingDecision.HardLimitHolds(_waitingForFirstStaging, Vessel.currentStage, Rules.AutostageLimit))
                return;

            StagingRuleSettings rules  = ToLib(Rules);
            StagingInputs       inputs = ReadStagingInputs();

            RefreshStagingVessel();

            // the rule order and the timer are MechJebLib.Staging.StagingController's, the part questions
            // MechJebLib.Staging.SimVesselPredicates'
            SimVesselPredicates p = StagingPredicates(rules);
            StagingCommand command = _staging.Step(ref p, inputs, rules, VesselState.Time, TimeWarp.fixedDeltaTime);

            if (command.StageNow)
                ImmediateStage();

            _ullageRcs = command.UllageRcs;

            // continually reset the PIDs while we have launch clamps to avoid integral windup
            if (command.ResetAttitude)
                Core.Attitude.Controller.Reset();
        }

        private StagingInputs ReadStagingInputs() =>
            new StagingInputs
            {
                CurrentStage           = Vessel.currentStage,
                WaitingForFirstStaging = _waitingForFirstStaging,
                ActiveModuleLimit      = ActiveAutoStageModuleLimit(),
                OnRails                = !MuUtils.PhysicsRunning(),
                HasAtmosphere          = MainBody.atmosphere,
                DynamicPressure        = VesselState.DynamicPressure,
                AltitudeASL            = VesselState.AltitudeASL,
                AerothermalFlux        = VesselState.FreeMolecularAerothermalFlux,
                ThrustLastFrame        = VesselState.ThrustVectorLastFrame.magnitude,
                ThrustMaxThrottle      = VesselState.ThrustVectorMaxThrottle.magnitude,
                AutoRcsUllaging        = Core.Thrust.Limits.AutoRCSUllaging,
                LastThrottle           = Core.Thrust.LastThrottle
            };

        // the staging rules' part questions, answered from the staging vessel as it is now
        private SimVesselPredicates StagingPredicates(in StagingRuleSettings rules) =>
            new SimVesselPredicates(_stagingVessel.Vessel, _predicateCache, Vessel.currentStage, rules, VesselState.CurrentThrustAcceleration,
                _lastBurnTime);

        // bypasses staging delays and other checks and immediately stages
        public void ImmediateStage()
        {
            // KSP refuses a stage during its staging cooldown: nothing is staged then, so the countdown and "Autostage once"
            // stay for the next call
            if (Vessel.isActiveVessel && !StageManager.CanSeparate)
                return;

            if (FiresDecoupler(Vessel.currentStage - 1))
            {
                // the post delay starts
                _staging.Timer.DecouplerStaged(VesselState.Time);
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

            _staging.Timer.Fired();

            if (AutostagingOnce)
                CancelAutostageOnce();
        }

        // whether the stage fires a decoupler, which starts the post delay: asked of the staging vessel. ImmediateStage is
        // called outside StageTick too (PSG, kOS), and the tick skips the staging vessel under a hard limit: it is refreshed
        // here, and always built while the controller has never ticked, since it then listens to no event. A staging is rare,
        // so the extra Update() on a tick that already refreshed costs little. A refresh that throws (a mod's part the build
        // can't read) doesn't stop the stage: the parts are asked as KspPartFacts answers, and the vessel is built again next time
        private bool FiresDecoupler(int stage)
        {
            try
            {
                if (!_initializedOnce)
                    _stagingVesselStale = true;
                RefreshStagingVessel();
                return StagingPredicates(ToLib(Rules)).FiresDecoupler(stage);
            }
            catch (System.Exception e)
            {
                _stagingVesselStale = true;
                if (!_stagingVesselFailureLogged)
                {
                    _stagingVesselFailureLogged = true;
                    Debug.LogError($"[MechJeb2] Autostage: the staging vessel of {Vessel.vesselName} could not be built, staging without it: {e}");
                }
            }

            foreach (Part p in Vessel.parts)
                if (p.inverseStage == stage && p.IsUnfiredDecoupler(out Part _))
                    return true;

            return false;
        }

        // stages once the timer allows it: not with no stage left, at or below the user's limit, or in the post delay (the
        // hard limits of StagingDecision again, for other callers), and only once the pre-delay has run with Stage() asked every tick
        public void Stage()
        {
            if (_staging.Timer.Request(VesselState.Time, TimeWarp.fixedDeltaTime, Vessel.currentStage, ToLib(Rules)))
                ImmediateStage();
        }

        // over the vacuum stage stats as they are, with an update asked for; +∞ with no stats
        internal double LastNonZeroDVStageBurnTime()
        {
            _stats.RequestUpdate();
            return StagingBurnTime.LastNonZeroDV(_vacStats);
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
        private readonly List<FairingCandidate>       _fairingCandidates       = new List<FairingCandidate>();
        private readonly List<Part>                    _fairingCandidateParts   = new List<Part>();
        private readonly List<ModuleProceduralFairing> _stockFairingCandidates  = new List<ModuleProceduralFairing>();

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

        // the chosen parts, which the stage checks read (SimVesselPredicates, by their persistentIds: the player's choice is
        // kept by craftID, which two docked copies of a craft share)
        private void ApplyPayloadFairingChoice()
        {
            _predicateCache.ClearPayloadFairings();
            foreach (PayloadFairingGroup g in _payloadFairingGroups)
            {
                if (!GroupChosen(g))
                    continue;
                bool drops = PayloadFairings.DropsOtherParts(g.Kind, g.Interstage);
                foreach (Part p in g.Parts)
                    if (p != null)
                        _predicateCache.AddPayloadFairing(p.persistentId, drops);
            }

            PayloadFairingsVersion++;
        }

        /// <summary>
        ///     Whether the next stage fires chosen payload fairings and nothing else, with autostaging on or off: PSG asks it each
        ///     tick. It is SimVesselPredicates.IsPayloadFairingOnlyStage asked of KSP's parts, since the staging vessel is kept up
        ///     to date only while the controller autostages.
        /// </summary>
        internal bool NextStageIsPayloadFairingOnly
        {
            get
            {
                RefreshPayloadFairings();

                if (_predicateCache.PayloadFairings.Count == 0)
                    return false;

                int  stage = Vessel.currentStage - 1;
                bool fires = false;
                foreach (Part p in Vessel.parts)
                {
                    if (p.inverseStage != stage)
                        continue;

                    bool chosen = _predicateCache.PayloadFairings.Contains(p.persistentId);
                    if (p.hasStagingIcon && p.stagingOn && (!chosen || _predicateCache.PayloadFairingDrops.Contains(p.persistentId)))
                        return false;

                    fires |= chosen;
                }

                return fires;
            }
        }
    }
}
