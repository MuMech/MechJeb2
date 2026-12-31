extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using System.Globalization;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using MechJebLib.Primitives;
using MechJebLib.Throttle;
using MechJebLibBindings;
using UnityEngine;
// the module's DifferentialThrottle setting hides the lib's class of that name
using DiffThrottleSolver = MechJebLib.Throttle.DifferentialThrottle;

namespace MuMech
{
    public class MechJebModuleThrustController : ComputerModule, IThrustLimits
    {
        // MechJebLib.Throttle.DifferentialThrottleStatus has the same names: the module maps one to the other by name
        public enum DifferentialThrottleStatus
        {
            SUCCESS,
            ALL_ENGINES_OFF,
            MORE_ENGINES_REQUIRED,
            SOLVER_FAILED
        }

        // the lib's enums and the module's public ones (read by name by other mods), matched by name once: a name one side lacks
        // maps to the safe value given, and is logged as an error at start
        private static readonly LimitMode[] _limitModes = EnumByName<MechJebLib.Throttle.LimitMode, LimitMode>(LimitMode.NONE);
        private static readonly SpeedHoldMode[] _speedHoldModes = EnumByName<TMode, SpeedHoldMode>(SpeedHoldMode.OFF);
        private static readonly DifferentialThrottleStatus[] _diffThrottleStatuses =
            EnumByName<MechJebLib.Throttle.DifferentialThrottleStatus, DifferentialThrottleStatus>(DifferentialThrottleStatus.SOLVER_FAILED);

        // indexed by the value of each TFrom member
        private static TTo[] EnumByName<TFrom, TTo>(TTo missing) where TFrom : struct, Enum where TTo : struct, Enum
        {
            var values = (TFrom[])Enum.GetValues(typeof(TFrom));
            int size = 0;
            foreach (TFrom v in values)
                size = Math.Max(size, Convert.ToInt32(v) + 1);

            var map = new TTo[size];
            foreach (TFrom v in values)
            {
                string name = v.ToString();
                if (Enum.TryParse(name, out TTo to) && Enum.IsDefined(typeof(TTo), to))
                    map[Convert.ToInt32(v)] = to;
                else
                {
                    map[Convert.ToInt32(v)] = missing;
                    Debug.LogError($"MechJeb: {typeof(TTo).FullName} has no member {name} of {typeof(TFrom).FullName}, read as {missing}");
                }
            }

            return map;
        }

        public MechJebModuleThrustController(MechJebCore core)
            : base(core)
        {
            Priority = 200;
        }

        public float TransSpdAct;
        public bool TransKillH = false;

        // Kill H/S brings the horizontal surface velocity to this instead of to 0: the landing's final descent steers to its target
        // with it. Its user puts it back to zero.
        public Vector3d TransHorizontalTarget = Vector3d.zero;

        // Set by the PANIC abort from its engage until its decouplers have fired: the throttle stays at 0 whatever another
        // autopilot asks for
        public bool PanicCut;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool LimitDynamicPressure;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDouble MaxDynamicPressure = EditableRanges.Min(new EditableDouble(20000), 0);

        [GeneralInfoItem("#MechJeb_LimittoMaxQ", InfoItem.Category.Thrust)] //Limit to Max Q
        public void LimitToMaxDynamicPressureInfoItem() { }

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool LimitToPreventOverheats;

        [GeneralInfoItem("#MechJeb_PreventEngineOverheats", InfoItem.Category.Thrust)] //Prevent engine overheats
        public void LimitToPreventOverheatsInfoItem() { }

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public bool LimitToPreventFlameout;

        [GeneralInfoItem("#MechJeb_PreventJetFlameout", InfoItem.Category.Thrust)] //Prevent jet flameout
        public void LimitToPreventFlameoutInfoItem() { }

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool LimitToPreventUnstableIgnition;

        [GeneralInfoItem("#MechJeb_PreventUnstableIgnition", InfoItem.Category.Thrust)] //Prevent unstable ignition
        public void LimitToPreventUnstableIgnitionInfoItem() { }

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool AutoRCSUllaging = true;

        [GeneralInfoItem("#MechJeb_UseRCStoullage", InfoItem.Category.Thrust)] //Use RCS to ullage
        public void AutoRCsUllageInfoItem() { }

        // 5% safety margin on flameouts
        [Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDouble FlameoutSafetyPct = EditableRanges.Of(new EditableDouble(5), 0, 100); // a plain percent

        [ToggleInfoItem("#MechJeb_ManageAirIntakes", InfoItem.Category.Thrust), Persistent(pass = (int)Pass.GLOBAL)] //Manage air intakes
        public bool ManageIntakes;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool LimitAcceleration;

        [UsedImplicitly, Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDouble MaxAcceleration = EditableRanges.Min(new EditableDouble(40), 0);

        [GeneralInfoItem("#MechJeb_LimitAcceleration", InfoItem.Category.Thrust)] //Limit Acceleration
        public void LimitAccelerationInfoItem() { }

        [Persistent(pass = (int)Pass.LOCAL)]
        public bool LimitThrottle;

        [UsedImplicitly, Persistent(pass = (int)Pass.LOCAL)]
        public readonly EditableDoubleMult MaxThrottle = EditableRanges.Of(new EditableDoubleMult(1, 0.01), 0, 1);

        [GeneralInfoItem("#MechJeb_LimitThrottle", InfoItem.Category.Thrust)] //Limit throttle
        public void LimitThrottleInfoItem() { }

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool LimiterMinThrottle;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult MinThrottle = EditableRanges.Of(new EditableDoubleMult(0.05, 0.01), 0, 1);

        [GeneralInfoItem("#MechJeb_LowerThrottleLimit", InfoItem.Category.Thrust)] //Lower throttle limit
        public void LimiterMinThrottleInfoItem() { }

        [UsedImplicitly, Persistent(pass = (int)Pass.TYPE)]
        public bool DifferentialThrottle;

        [GeneralInfoItem("#MechJeb_DifferentialThrottle", InfoItem.Category.Thrust)] //Differential throttle
        public void DifferentialThrottleMenu() { }

        public Vector3d DifferentialThrottleDemandedTorque;

        public DifferentialThrottleStatus DifferentialThrottleSuccess = DifferentialThrottleStatus.SUCCESS;

        // Differential throttle temporarily writes ModuleEngines.thrustPercentage.  Keep the
        // user's value so disabling the controller does not leave a vessel with the last
        // solver output as its permanent thrust limit.
        private readonly Dictionary<ModuleEngines, float> _thrustLimitsBeforeDifferentialThrottle =
            new Dictionary<ModuleEngines, float>();

        // The differential throttle's engines and ratios, reused from tick to tick
        private readonly List<DiffEngine> _diffEngines = new List<DiffEngine>();
        private double[] _diffRatios = new double[0];

        [Persistent(pass = (int)Pass.LOCAL)]
        public bool ElectricThrottle;

        [UsedImplicitly, Persistent(pass = (int)Pass.LOCAL)]
        public readonly EditableDoubleMult ElectricThrottleLo = EditableRanges.Of(new EditableDoubleMult(0.05, 0.01), 0, 1);

        [UsedImplicitly, Persistent(pass = (int)Pass.LOCAL)]
        public readonly EditableDoubleMult ElectricThrottleHi = EditableRanges.Of(new EditableDoubleMult(0.15, 0.01), 0, 1);

        // the fields above are the general throttle limits (Utilities): the controller is also their IThrustLimits
        bool IThrustLimits.LimitToPreventOverheats { get => LimitToPreventOverheats; set => LimitToPreventOverheats = value; }
        bool IThrustLimits.LimitDynamicPressure { get => LimitDynamicPressure; set => LimitDynamicPressure = value; }
        EditableDouble IThrustLimits.MaxDynamicPressure => MaxDynamicPressure;
        bool IThrustLimits.LimitAcceleration { get => LimitAcceleration; set => LimitAcceleration = value; }
        EditableDouble IThrustLimits.MaxAcceleration => MaxAcceleration;
        bool IThrustLimits.LimitThrottle { get => LimitThrottle; set => LimitThrottle = value; }
        EditableDoubleMult IThrustLimits.MaxThrottle => MaxThrottle;
        bool IThrustLimits.LimiterMinThrottle { get => LimiterMinThrottle; set => LimiterMinThrottle = value; }
        EditableDoubleMult IThrustLimits.MinThrottle => MinThrottle;
        bool IThrustLimits.ElectricThrottle { get => ElectricThrottle; set => ElectricThrottle = value; }
        EditableDoubleMult IThrustLimits.ElectricThrottleLo => ElectricThrottleLo;
        EditableDoubleMult IThrustLimits.ElectricThrottleHi => ElectricThrottleHi;
        bool IThrustLimits.LimitToPreventUnstableIgnition { get => LimitToPreventUnstableIgnition; set => LimitToPreventUnstableIgnition = value; }
        bool IThrustLimits.AutoRCSUllaging { get => AutoRCSUllaging; set => AutoRCSUllaging = value; }

        private IThrustLimits _limitsOverride;

        /// <summary>The module whose own throttle limits apply now (SetLimitsOverride), null while the general ones do.</summary>
        public object LimitsOverrideUser { get; private set; }

        /// <summary>The throttle limits that apply now: an engaged autopilot's own set, or the general ones (this controller's fields).</summary>
        public IThrustLimits Limits => _limitsOverride ?? this;

        /// <summary>
        ///     An autopilot's own throttle limits apply instead of the general ones until it calls ClearLimitsOverride. The general
        ///     values are not written. The last call wins.
        /// </summary>
        public void SetLimitsOverride(object user, IThrustLimits limits)
        {
            LimitsOverrideUser = user;
            _limitsOverride    = limits;
        }

        public void ClearLimitsOverride(object user)
        {
            if (!ReferenceEquals(LimitsOverrideUser, user)) return;
            LimitsOverrideUser = null;
            _limitsOverride    = null;
        }

        [GeneralInfoItem("#MechJeb_ElectricLimit", InfoItem.Category.Thrust)] //Electric limit
        public void LimitElectricInfoItem() { }

        // MechJebLib.Throttle.LimitMode has the same names: Drive maps one to the other by name (_limitModes)
        public enum LimitMode
        {
            NONE, TEMPERATURE, FLAMEOUT, ACCELERATION, THROTTLE, DYNAMIC_PRESSURE, MIN_THROTTLE, ELECTRIC, UNSTABLE_IGNITION,
            AUTO_RCS_ULLAGE
        }

        public LimitMode Limiter = LimitMode.NONE;

        public float TargetThrottle;

        // the decisions: the speed hold (the Translatron's modes and Kill H/S), the limiters, the differential throttle and the
        // "Gimbals before RCS" latch, which is set once the gimbals out-torque the thrusters and kept until the engines stop (with the
        // flags off the thrusters' torque reads 0)
        private readonly ThrustController _thrust = new ThrustController();

        public float LastThrottle;
        private bool _userCommandingRotation => _userCommandingRotationSmoothed > 0;
        private int _userCommandingRotationSmoothed;
        // 0: the thrusters rotate, 1: no pitch or yaw (the gimbals do it), 2: no rotation
        private int _lastRcsRotationOff;

        public enum TMode
        {
            OFF,
            KEEP_ORBITAL,
            KEEP_SURFACE,
            KEEP_VERTICAL,
            DIRECT
        }

        private TMode _tmode = TMode.OFF;

        public TMode Tmode
        {
            get => _tmode;
            set
            {
                if (_tmode != value)
                {
                    _tmode = value;
                    _thrust.ModeChanged();
                }
            }
        }

        private ScreenMessage _preventingUnstableIgnitionsMessage;

        private MechJebModuleHoverslamAutopilot _hoverslamAutopilot;

        // The landing autopilot and the hoverslam brake towards the ground, where the dynamic pressure limit, a setting for the ascent,
        // would cut the thrust they need to stop.
        private bool BrakingToLand =>
            (Core.Landing != null && Core.Landing.Enabled) || (_hoverslamAutopilot != null && _hoverslamAutopilot.Enabled);

        // the unstable-ignition limiter held the throttle at 0 on the last tick
        private bool _preventingIgnition;

        public override void OnStart(PartModule.StartState state)
        {
            _preventingUnstableIgnitionsMessage =
                new ScreenMessage(Localizer.Format("#MechJeb_Ascent_srcmsg1"), 2f,
                    ScreenMessageStyle.UPPER_CENTER); //"<color=orange>[MechJeb]: Killing throttle to prevent unstable ignition</color>"
            _hoverslamAutopilot = Core.GetComputerModule<MechJebModuleHoverslamAutopilot>();
            _thrust.SpeedHold.ResetPid();
            // Permanent self-pin: keep this module always Enabled so its throttle limiters and
            // auto-RCS-ullaging run every tick as an always-on safety service, even when no autopilot
            // is driving the throttle (e.g. the player is flying manually). Active throttle control is
            // gated separately on there being a *second* user (see Users.Count > 1 in Drive()). If the
            // R&D tech is missing (unlockTechs in the part cfgs) the module is TechLocked and stays disabled.
            Users.Add(this);

            GameEvents.onProtoVesselSave.Add(OnProtoVesselSave);
            GameEvents.onProtoVesselSave.Add(SaveThrustLimits);
            GameEvents.onProtoVesselSave.Add(SaveClosedIntakes);

            base.OnStart(state);
        }

        public void ThrustOff()
        {
            if (Vessel == null || Vessel.ctrlState == null)
                return;

            LastThrottle = 0;
            TargetThrottle = 0;
            Vessel.ctrlState.mainThrottle = 0;
            Tmode = TMode.OFF;
            SetFlightGlobals(0);
        }

        public void RequestActiveThrottle(float target, bool enforceMinimum = true, bool allowZero = false)
        {
            IThrustLimits limits = Limits;
            // the minimum goes in as the float the throttle compares with: the result is one of the two floats
            TargetThrottle = (float)SpeedHold.ActiveThrottle(target, enforceMinimum, allowZero, limits.LimiterMinThrottle, (float)limits.MinThrottle);
        }

        private void SetFlightGlobals(double throttle)
        {
            if (!(FlightGlobals.ActiveVessel is null) && Vessel == FlightGlobals.ActiveVessel)
            {
                FlightInputHandler.state.mainThrottle = (float)throttle; //so that the on-screen throttle gauge reflects the autopilot throttle
            }
        }

        // Call this function to set the throttle for a burn with dV delta-V remaining.
        // timeConstant controls how quickly we throttle down toward the end of the burn.
        // This function is nice because it will correctly handle engine spool-up/spool-down times.
        public void ThrustForDv(double dV, double timeConstant) => ThrustForDv(dV, timeConstant, VesselState.Forward);

        // The same, for a burn along axis (a unit vector): the thrust counts along that axis, so a burn that aims the engines'
        // thrust (INERTIAL_COT) throttles on that thrust, not on its part along the control forward.
        public void ThrustForDv(double dV, double timeConstant, Vector3d axis) =>
            TargetThrottle = (float)SpeedHold.ThrottleForDv(dV, timeConstant, VesselState.MaxEngineResponseTime,
                VesselState.MaxThrustAccelerationAlong(axis), VesselState.CurrentThrustAccelerationAlong(axis));

        /// <summary>The acceleration at the lowest throttle <see cref="ThrustForDv(double, double)" /> sets, in m/s².</summary>
        internal double LeastBurnAcceleration => VesselState.ThrustAccel(SpeedHold.LEAST_BURN_THROTTLE);

        /* the current throttle limit, this may include transient condition such as limiting to zero due to unstable propellants in RF */
        [UsedImplicitly]
        public float ThrottleLimit { get; set; } = 1;

        /* the fixed throttle limit (i.e. user limited in the GUI), does not include transient conditions as limiting to zero due to unstable propellants in RF */
        [UsedImplicitly]
        public float ThrottleFixedLimit { get; set; } = 1;

        public override void Drive(FlightCtrlState s)
        {
            const float THRESHOLD = 0.1F;
            bool userCommandingRotation = !(Mathfx.Approx(s.pitch, s.pitchTrim, THRESHOLD)
                && Mathfx.Approx(s.yaw, s.yawTrim, THRESHOLD)
                && Mathfx.Approx(s.roll, s.rollTrim, THRESHOLD));
            bool userCommandingTranslation = !(Math.Abs(s.X) < THRESHOLD
                && Math.Abs(s.Y) < THRESHOLD
                && Math.Abs(s.Z) < THRESHOLD);

            if (userCommandingRotation && !userCommandingTranslation)
            {
                _userCommandingRotationSmoothed = 2;
            }
            else if (_userCommandingRotationSmoothed > 0)
            {
                _userCommandingRotationSmoothed--;
            }

            var holdInputs = new SpeedHoldInputs
            {
                Mode                    = (uint)Tmode < (uint)_speedHoldModes.Length ? _speedHoldModes[(int)Tmode] : SpeedHoldMode.OFF,
                KillH                   = TransKillH,
                TargetSpeed             = TransSpdAct,
                HorizontalTarget        = TransHorizontalTarget.WorldToV3Rotated(),
                DeltaTime               = TimeWarp.fixedDeltaTime,
                SpeedOrbital            = VesselState.SpeedOrbital,
                SpeedSurface            = VesselState.SpeedSurface,
                SpeedVertical           = VesselState.SpeedVertical,
                SurfaceVelocity         = VesselState.SurfaceVelocityV3,
                OrbitalVelocity         = VesselState.OrbitalVelocityV3,
                Up                      = VesselState.UpV3,
                Forward                 = VesselState.ForwardV3,
                AltitudeASL             = VesselState.AltitudeASL,
                AltitudeTrue            = VesselState.AltitudeTrue,
                GeeASL                  = MainBody.GeeASL,
                ThrustVectorMaxThrottle = VesselState.ThrustVectorMaxThrottleV3,
                ThrustAvailable         = VesselState.ThrustAvailable,
                Mass                    = VesselState.Mass,
                MaxThrustAcceleration   = VesselState.MaxThrustAcceleration,
                GimbalTorqueX           = VesselState.TorqueGimbal.Positive.x,
                GimbalTorqueZ           = VesselState.TorqueGimbal.Positive.z,
                AvailableTorqueX        = VesselState.TorqueAvailable.x,
                AvailableTorqueZ        = VesselState.TorqueAvailable.z,
                DiffThrottleTorqueX     = VesselState.TorqueDifferentialThrottle.x,
                DiffThrottleTorqueZ     = VesselState.TorqueDifferentialThrottle.z,
                DifferentialThrottle    = DifferentialThrottle
            };

            // Only command the throttle if an actual consumer is engaged; otherwise leave it to the
            // player or other mods. The module self-pins one permanent user in OnStart (to stay always
            // Enabled for the limiter/ullage service), so "a consumer is driving" means Count > 1, not > 0.
            ThrustRequest request = _thrust.RequestStep(new ThrustRequestInputs
            {
                SpeedHold      = holdInputs,
                Driving        = Users.Count > 1,
                TargetThrottle = TargetThrottle,
                PlayerThrottle = s.mainThrottle,
                PanicCut       = PanicCut
            });

            SpeedHoldResult hold = request.SpeedHold;
            if (hold.AimThrust)
            {
                // Aim the engines' thrust, not the control forward. The target is the whole attitude: the vessel's own, turned by what takes
                // its thrust to the wanted direction. A forward direction alone leaves roll to the controller, and with the thrust off the
                // forward axis any roll moves the thrust. When the thrust is on the wanted direction this is the current attitude, so it
                // holds; with the engines on the forward axis it aims the control forward.
                Transform t = Vessel.GetTransform();
                QuaternionD current = QuaternionD.LookRotation(t.up, -t.forward);
                Core.Attitude.AttitudeTo(MathExtensions.FromToRotation(hold.ThrustDirection.V3ToWorldRotated(), hold.WantedDirection.V3ToWorldRotated()) * current,
                    AttitudeReference.INERTIAL, null);
            }

            // float values: the casts are exact
            if (hold.Active)
                TargetThrottle = (float)request.TargetThrottle;

            // the target or the player's throttle, 0 on the panic cut, 0 for NaN. Written to the controls before the limiters run, so
            // that if one throws (MechJebCore catches it) the tick still carries the request and the panic cut's 0
            float requested = (float)request.RequestedThrottle;
            s.mainThrottle = requested;

            IThrustLimits limits = Limits;

            if (!(LimitToPreventFlameout && ManageIntakes) && _intakesClosedByMechJeb.Count > 0)
                ReopenIntakes();

            // FlameoutSafetyThrottle also opens and closes the intakes when "Manage air intakes" is on
            float flameoutThrottle = LimitToPreventFlameout ? FlameoutSafetyThrottle() : 1;

            // MuMech.ThrustLimits is another type
            var thrustLimits = new MechJebLib.Throttle.ThrustLimits
            {
                LimitThrottle                  = limits.LimitThrottle,
                MaxThrottle                    = limits.MaxThrottle,
                LimitDynamicPressure           = limits.LimitDynamicPressure,
                MaxDynamicPressure             = limits.MaxDynamicPressure,
                LimitToPreventOverheats        = limits.LimitToPreventOverheats,
                LimitAcceleration              = limits.LimitAcceleration,
                MaxAcceleration                = limits.MaxAcceleration,
                ElectricThrottle               = limits.ElectricThrottle,
                ElectricThrottleLo             = limits.ElectricThrottleLo,
                ElectricThrottleHi             = limits.ElectricThrottleHi,
                LimitToPreventFlameout         = LimitToPreventFlameout,
                LimiterMinThrottle             = limits.LimiterMinThrottle,
                MinThrottle                    = limits.MinThrottle,
                LimitToPreventUnstableIgnition = limits.LimitToPreventUnstableIgnition,
                AutoRCSUllaging                = limits.AutoRCSUllaging
            };

            var inputs = new LimiterInputs { FlameoutThrottle = flameoutThrottle };
            if (limits.LimitDynamicPressure)
            {
                inputs.DynamicPressure = VesselState.DynamicPressure;
                inputs.BrakingToLand   = BrakingToLand;
            }

            if (limits.LimitToPreventOverheats)
                inputs.MaxTempRatio = VesselState.MaxEngineTempRatio;
            if (limits.LimitAcceleration)
            {
                inputs.MinThrustAcceleration = VesselState.MinThrustAcceleration;
                inputs.MaxThrustAcceleration = VesselState.MaxThrustAcceleration;
            }

            if (limits.ElectricThrottle && ElectricEngineRunning())
            {
                inputs.ElectricEngineRunning = true;
                inputs.ElectricAmount        = Vessel.TotalResourceAmount(PartResourceLibrary.ElectricityHashcode);
                inputs.ElectricCapacity      = Vessel.MaxResourceAmount(PartResourceLibrary.ElectricityHashcode);
            }

            // the RCS thrust the ullage would give, whether the group is on or not: the ullage's own hold switches the group, so
            // taking it as zero while the group is off would hold it one tick and release it the next, every other tick
            var ullage = new UllageInputs
            {
                RealFuelsLoaded = ReflectionUtils.IsLoadedRealFuels,
                LowestUllage    = VesselState.LowestUllage,
                RcsThrustUp     = VesselState.RCSThrustAvailable.Up,
                ThrustCurrent   = VesselState.ThrustCurrent,
                ThrustAvailable = VesselState.ThrustAvailable,
                ThrustMinimum   = VesselState.ThrustMinimum,
                LastThrottle    = LastThrottle
            };
            // a part walk, read only for a request over 0: it still runs when an earlier limiter has capped the throttle at 0, where the
            // ullage hold ignores it
            if (ullage.RealFuelsLoaded && limits.AutoRCSUllaging && requested > 0)
                ullage.HasEnabledRcs = Vessel.hasEnabledRCSModules();

            LimiterResult result = _thrust.LimitStep(requested, inputs, ullage, thrustLimits);

            ThrottleLimit      = (float)result.ThrottleLimit;
            ThrottleFixedLimit = (float)result.ThrottleFixedLimit;
            Limiter            = _limitModes[(int)result.Limiter];

            // the ullage keeps the RCS group on through the RCS controller for the ticks it fires, which gives it back after
            if (result.UllageRcs)
            {
                s.Z = -1.0F;
                Core.RCS.Users.Add(this);
            }
            else
            {
                Core.RCS.Users.Remove(this);
            }

            bool wasPreventingIgnition = _preventingIgnition;
            _preventingIgnition = result.IgnitionPrevented;
            if (_preventingIgnition)
            {
                // re-posting the same message keeps it on screen; the log line once as the cut starts
                ScreenMessages.PostScreenMessage(_preventingUnstableIgnitionsMessage);
                if (!wasPreventingIgnition)
                    Debug.Log("MechJeb Unstable Ignitions: preventing ignition in state: " + VesselState.LowestUllage);
            }

            // RssMode ("Module disabling does not kill throttle"). KSP builds each tick's FlightCtrlState from the pilot's throttle,
            // FlightInputHandler.state, and FlightInputHandler.FixedUpdate starts each tick from that same value. An autopilot sets
            // only s.mainThrottle, for this tick, so when it disengages the throttle falls back to the pilot's setting (often 0): with
            // RO's limited ignitions that cut can cost an engine. With RssMode on, the ascent autopilots skip ThrustOff() when they
            // disengage, and while a consumer drives the throttle its requested throttle (before the limits below) is copied into
            // FlightInputHandler.state every tick. The last driven tick's value stays there as the pilot's throttle, so the burn goes
            // on, whatever the launch throttle (PRELAUNCH_DEFAULT_THROTTLE) was. While nothing drives (Users.Count == 1, the self-pin)
            // there is no copy: s.mainThrottle is then this tick's snapshot of FlightInputHandler.state, and copying it back would
            // undo a throttle another mod wrote there earlier in the OnFlyByWire chain (kRPC 0.8.0, #2870).
            if (Core.RssMode && Users.Count > 1)
                SetFlightGlobals(requested);

            s.mainThrottle = (float)result.Throttle;


            if (s.Z == 0 && Core.RCS.rcsThrottle && VesselState.RCSThrust) s.Z = -s.mainThrottle;

            LastThrottle = s.mainThrottle;

            if (!Core.Attitude.Enabled)
            {
                DifferentialThrottleDemandedTorque = DiffThrottleSolver.DemandedTorque(new V3(s.pitch, s.yaw, s.roll),
                    VesselState.TorqueDifferentialThrottle.ToV3(), s.mainThrottle).ToVector3d();
            }
        }

        public override void OnFixedUpdate()
        {
            if (DifferentialThrottle)
            {
                DifferentialThrottleSuccess = ComputeDifferentialThrottle(DifferentialThrottleDemandedTorque);
            }
            else
            {
                DisableDifferentialThrottle();
                DifferentialThrottleSuccess = DifferentialThrottleStatus.SUCCESS;
            }
        }

        // Docking and undocking move engines between vessels.  Restore their original
        // limits before the next differential-throttle solve sees the new topology.
        public override void OnVesselWasModified(Vessel v) => DisableDifferentialThrottle();

        // OnFixedUpdate stops running once we are disabled (e.g. tech-locked), so restore the limits now.
        protected override void OnModuleDisabled()
        {
            DisableDifferentialThrottle();
            Core.RCS?.Users.Remove(this);
            ReopenIntakes();
        }

        // Another core is master now and this one's Drive no longer runs: the intakes it closed would stay closed
        public override void OnControlLost()
        {
            ReopenIntakes();
            base.OnControlLost();
        }

        public override void OnDestroy()
        {
            DisableDifferentialThrottle();
            GameEvents.onProtoVesselSave.Remove(OnProtoVesselSave);
            RestoreRcsRotation();
            GameEvents.onProtoVesselSave.Remove(SaveThrustLimits);
            GameEvents.onProtoVesselSave.Remove(SaveClosedIntakes);
            base.OnDestroy();
        }

        // thrustPercentage is persistent: a save while the differential throttle holds it writes the engines' own limits instead, or a
        // load would take the last solution for them. KSP snapshots the parts when it builds the ProtoVessel from the live vessel, then
        // fires this with no node. The dictionary is keyed by engine, so any vessel's snapshot is patched.
        private void SaveThrustLimits(GameEvents.FromToAction<ProtoVessel, ConfigNode> data)
        {
            if (_thrustLimitsBeforeDifferentialThrottle.Count == 0 || data.from == null || data.to != null)
                return;

            foreach (ProtoPartSnapshot part in data.from.protoPartSnapshots)
            foreach (ProtoPartModuleSnapshot module in part.modules)
            {
                if (!(module.moduleRef is ModuleEngines engine) || module.moduleValues == null ||
                    !_thrustLimitsBeforeDifferentialThrottle.TryGetValue(engine, out float limit))
                    continue;
                module.moduleValues.SetValue("thrustPercentage", limit.ToString(CultureInfo.InvariantCulture));
            }
        }

        // The intakes OptimizeIntakes closed: they are opened again when it stops managing them
        private readonly HashSet<ModuleResourceIntake> _intakesClosedByMechJeb = new HashSet<ModuleResourceIntake>();

        private void ReopenIntakes()
        {
            foreach (ModuleResourceIntake intake in _intakesClosedByMechJeb)
            {
                // a destroyed part's module compares equal to null; one now on another vessel is left as it is
                if (intake != null && intake.vessel == Vessel && !intake.intakeEnabled)
                    intake.Activate();
            }

            _intakesClosedByMechJeb.Clear();
        }

        // intakeEnabled is persistent and the set of intakes closed is not: a save while they are held closed writes them open, or after
        // a load they would stay closed with no one to open them. Same snapshot hook as SaveThrustLimits.
        private void SaveClosedIntakes(GameEvents.FromToAction<ProtoVessel, ConfigNode> data)
        {
            if (_intakesClosedByMechJeb.Count == 0 || data.from == null || data.to != null)
                return;

            foreach (ProtoPartSnapshot part in data.from.protoPartSnapshots)
            foreach (ProtoPartModuleSnapshot module in part.modules)
            {
                if (module.moduleRef is ModuleResourceIntake intake && module.moduleValues != null && _intakesClosedByMechJeb.Contains(intake))
                    module.moduleValues.SetValue("intakeEnabled", bool.TrueString);
            }
        }

        // Buffers of OptimizeIntakes
        private readonly List<List<ModuleResourceIntake>> _intakeGroups = new List<List<ModuleResourceIntake>>();
        private readonly Dictionary<ModuleResourceIntake, int> _intakeGroupIds = new Dictionary<ModuleResourceIntake, int>();
        private readonly HashSet<Part> _intakeVisited = new HashSet<Part>();
        private readonly Dictionary<ModuleResourceIntake, VesselState.ResourceInfo.IntakeData> _intakeData =
            new Dictionary<ModuleResourceIntake, VesselState.ResourceInfo.IntakeData>();
        private readonly Stack<Part> _intakeStack = new Stack<Part>();
        private readonly List<int> _intakeOrder = new List<int>();

        // The intakes for the planner, group after group, each group in its DFS order: their flow, each group's first index, and the
        // plan
        private readonly List<double> _intakeFlow = new List<double>();
        private readonly List<int> _intakeGroupStart = new List<int>();
        private bool[] _intakeOpen = new bool[8];

        private float FlameoutSafetyThrottle()
        {
            float throttle = 1;

            // the limit is on the main throttle, which every engine shares
            bool otherEngineLit = VesselState.ThrottledEngineWithoutIntakeLit;

            // the lowest of the limits of every resource that intakes provide
            foreach (VesselState.ResourceInfo resource in VesselState.Resources.Values)
            {
                // no intake provides this resource
                if (resource.Intakes.Count == 0)
                    continue;

                var r = new IntakeResource
                {
                    RequiredAtMaxThrottle = resource.RequiredAtMaxThrottle,
                    Required              = resource.Required,
                    IntakeAvailable       = resource.IntakeAvailable
                };

                double safeRequirement = IntakePlanner.SafeRequirement(r, FlameoutSafetyPct);

                if (ManageIntakes)
                    OptimizeIntakes(resource, safeRequirement);

                if (IntakePlanner.NoLimit(r, otherEngineLit))
                    continue;

                // read after OptimizeIntakes, which opens and closes intakes
                r.IntakeProvided = resource.IntakeProvided;

                // a starving limit is 0: the minimum with a throttle so far in [0, 1], or NaN, is 0
                throttle = Mathf.Min(throttle, (float)IntakePlanner.FlameoutThrottle(r, safeRequirement));
            }

            return throttle;
        }

        // Open and close intakes so that they provide the required flow but no
        // more.
        private void OptimizeIntakes(VesselState.ResourceInfo info, double requiredFlow)
        {
            // The highly imperfect algorithm here is:
            // - group intakes by symmetry
            // - sort the groups by their size
            // - open a group at a time until we have enough airflow
            // - close the remaining groups

            // TODO: improve the algorithm:
            // 1. Take cost-benefit into account.  We want to open ram intakes
            //    before any others, and we probably never want to open
            //    nacelles.  We need more info to know how much thrust we lose
            //    for losing airflow, versus how much drag we gain for opening
            //    an intake.
            // 2. Take the center of drag into account.  We don't need to open
            //    symmetry groups all at once; we just need the center of drag
            //    to be in a good place.  Symmetry in the SPH also doesn't
            //    guarantee anything; we could be opening all pairs that are
            //    above the plane through the center of mass and none below,
            //    which makes control harder.
            // Even just point (1) means we want to solve knapsack.

            // Group intakes by symmetry, and collect the information by intake.
            // The containers are fields, cleared here, so the 50 Hz call allocates nothing once they have grown
            List<List<ModuleResourceIntake>> groups = _intakeGroups;
            Dictionary<ModuleResourceIntake, int> groupIds = _intakeGroupIds;
            HashSet<Part> visited = _intakeVisited;
            Dictionary<ModuleResourceIntake, VesselState.ResourceInfo.IntakeData> data = _intakeData;
            Stack<Part> stack = _intakeStack;
            int groupCount = 0;
            groupIds.Clear();
            visited.Clear();
            data.Clear();
            stack.Clear();
            foreach (VesselState.ResourceInfo.IntakeData intakeData in info.Intakes)
                data[intakeData.Intake] = intakeData;

            foreach (VesselState.ResourceInfo.IntakeData intakeData in info.Intakes)
            {
                ModuleResourceIntake intake = intakeData.Intake;
                if (groupIds.ContainsKey(intake)) { continue; }

                // Create a group for this symmetry
                int grpId = groupCount++;
                if (grpId == groups.Count)
                    groups.Add(new List<ModuleResourceIntake>());

                List<ModuleResourceIntake> intakes = groups[grpId];
                intakes.Clear();

                // In DFS order, get all the symmetric parts.
                // We can't rely on symmetryCounterparts; see issue #52 by tavert:
                // https://github.com/MuMech/MechJeb2/issues/52
                stack.Push(intake.part);
                while (stack.Count > 0)
                {
                    Part part = stack.Pop();
                    if (!visited.Add(part))
                    {
                        continue;
                    }

                    // Only the intakes of this resource: a part can hold several intakes, and the first one may be another resource
                    PartModuleList modules = part.Modules;
                    for (int i = 0; i < modules.Count; i++)
                    {
                        if (modules[i] is ModuleResourceIntake partIntake && data.ContainsKey(partIntake) && !groupIds.ContainsKey(partIntake))
                        {
                            groupIds[partIntake] = grpId;
                            intakes.Add(partIntake);
                        }
                    }

                    List<Part> counterparts = part.symmetryCounterparts;
                    for (int i = 0; i < counterparts.Count; i++)
                    {
                        stack.Push(counterparts[i]);
                    }
                }
            }

            // The intakes group after group, each group in its DFS order: the planner adds the flows of a group in index order
            List<double> flow = _intakeFlow;
            List<int> start = _intakeGroupStart;
            flow.Clear();
            start.Clear();
            for (int g = 0; g < groupCount; g++)
            {
                start.Add(flow.Count);
                foreach (ModuleResourceIntake intake in groups[g])
                    flow.Add(data.TryGetValue(intake, out VesselState.ResourceInfo.IntakeData intakeData) ? intakeData.PredictedMassFlow : 0);
            }

            if (_intakeOpen.Length < flow.Count)
                _intakeOpen = new bool[Math.Max(flow.Count, 2 * _intakeOpen.Length)];
            bool[] open = _intakeOpen;

            List<int> order = _intakeOrder;
            IntakePlanner.Plan(flow, start, requiredFlow, order, open);

            // Open or close each group in the planner's order, its intakes in their DFS order
            for (int o = 0; o < order.Count; o++)
            {
                int g = order[o];
                List<ModuleResourceIntake> grp = groups[g];
                for (int k = 0; k < grp.Count; k++)
                {
                    ModuleResourceIntake intake = grp[k];
                    if (open[start[g] + k])
                    {
                        if (!intake.intakeEnabled)
                        {
                            intake.Activate();
                            _intakesClosedByMechJeb.Remove(intake);
                        }
                    }
                    else if (intake.intakeEnabled)
                    {
                        intake.Deactivate();
                        _intakesClosedByMechJeb.Add(intake);
                    }
                }
            }
        }

        // also read every frame by the new UI (the "engine running" green of the electric limit), so no LINQ and no allocations
        internal bool ElectricEngineRunning()
        {
            Vessel vessel = Vessel;
            if (vessel == null) return false;

            List<Part> parts = vessel.parts;
            int electricity = PartResourceLibrary.ElectricityHashcode;
            for (int i = 0; i < parts.Count; i++)
            {
                Part p = parts[i];
                if (p.inverseStage < vessel.currentStage || !p.IsEngine() || p.IsSepratron()) continue;

                PartModuleList modules = p.Modules;
                for (int j = 0; j < modules.Count; j++)
                {
                    if (!(modules[j] is ModuleEngines eng) || !eng.isEnabled) continue;

                    List<Propellant> propellants = eng.propellants;
                    for (int k = 0; k < propellants.Count; k++)
                        if (propellants[k].id == electricity)
                            return true;
                }
            }

            return false;
        }

        // Neutral controls for this vessel when the player flies it, with the player's trims kept. SetNeutralControls acts on the
        // active vessel, whichever vessel's MechJeb changed mode. The trims are the player's input state, which KSP copies into the
        // active vessel's controls every FixedUpdate.
        private void NeutralizeControlsKeepTrims()
        {
            if (Vessel != FlightGlobals.ActiveVessel)
                return;

            FlightCtrlState old = FlightInputHandler.state;

            FlightInputHandler.SetNeutralControls();

            FlightCtrlState state = FlightInputHandler.state;
            state.pitchTrim         = old.pitchTrim;
            state.yawTrim           = old.yawTrim;
            state.rollTrim          = old.rollTrim;
            state.wheelSteerTrim    = old.wheelSteerTrim;
            state.wheelThrottleTrim = old.wheelThrottleTrim;
        }

        public override void OnUpdate()
        {
            // The speed hold is reset after a mode change. "Gimbals before RCS": while the engines burn and their gimbals give far more
            // pitch and yaw torque than the thrusters, MechJeb's attitude control leaves pitch and yaw to the gimbals. The thrusters keep
            // roll, and get everything back when the engines stop or the gimbals no longer give far more, or while another mod has taken
            // MechJeb's controls (RP-1 without enough avionics)
            ThrustUpdateCommand command = _thrust.UpdateStep(new ThrustUpdateInputs
            {
                LastThrottle      = LastThrottle,
                RcsGimbalOnly     = Core.RCS.rcsGimbalOnly,
                AttitudeEnabled   = Core.Attitude.Enabled,
                DeactivateControl = Core.DeactivateControl,
                CurrentThrust     = VesselState.ThrustCurrent,
                GimbalX           = VesselState.TorqueGimbal.Positive.x,
                RcsX              = VesselState.RCSTorquePotential.Positive.x,
                GimbalZ           = VesselState.TorqueGimbal.Positive.z,
                RcsZ              = VesselState.RCSTorquePotential.Positive.z,
                Threshold         = Core.RCS.rcsGimbalThreshold
            });

            if (command.ResetDone)
                NeutralizeControlsKeepTrims();

            // "Use RCS for rotation" off: the thrusters don't rotate the vessel, whether the pilot or the attitude controller (SmartASS and
            // every autopilot) does the turning
            bool autopilotTurns = Core.Attitude.Enabled || Core.Plane.Enabled;
            bool disableThrusters = (_userCommandingRotation || autopilotTurns) && !Core.RCS.rcsForRotation;

            int rcsRotationOff = disableThrusters ? 2 : command.GimbalOnly ? 1 : 0;
            if (rcsRotationOff != _lastRcsRotationOff || (rcsRotationOff > 0 && Vessel.parts.Count != _rcsPartCount))
            {
                _lastRcsRotationOff = rcsRotationOff;
                if (rcsRotationOff > 0)
                    DisableRcsRotation(rcsRotationOff == 1);
                else
                    RestoreRcsRotation();
            }
        }

        // The rotation flags of the thrusters MechJeb turned off, with their own values (an editor setting) to give back, and the
        // controller that turned them off. Shared by every core: a thruster that leaves with an undock keeps its own values when the
        // other vessel's MechJeb turns it off in turn, and the save of any vessel can write them.
        private static readonly Dictionary<ModuleRCS, (bool pitch, bool yaw, bool roll, MechJebModuleThrustController owner)> _rcsRotationSaved =
            new Dictionary<ModuleRCS, (bool pitch, bool yaw, bool roll, MechJebModuleThrustController owner)>();

        private static readonly List<ModuleRCS> _rcsToRestore = new List<ModuleRCS>();

        // the part count when the flags were last turned off: thrusters that come with a docking or go with staging or an undock
        // are caught again
        private int _rcsPartCount = -1;

        // A thruster's own rotation flags: the saved ones while MechJeb has them off, else the ones it has now
        internal static (bool pitch, bool yaw, bool roll) OwnRcsRotation(ModuleRCS rcs)
        {
            if (_rcsRotationSaved.TryGetValue(rcs, out (bool pitch, bool yaw, bool roll, MechJebModuleThrustController owner) saved))
                return (saved.pitch, saved.yaw, saved.roll);

            return (rcs.enablePitch, rcs.enableYaw, rcs.enableRoll);
        }

        private void DisableRcsRotation(bool keepRoll = false)
        {
            // thrusters that left this vessel get their own flags back, unless the other vessel's MechJeb has already taken them over
            RestoreRcsRotation(true);

            _rcsPartCount = Vessel.parts.Count;
            foreach (ModuleRCS pm in Vessel.FindPartModulesImplementing<ModuleRCS>())
            {
                if (!_rcsRotationSaved.TryGetValue(pm, out (bool pitch, bool yaw, bool roll, MechJebModuleThrustController owner) v))
                    v = (pm.enablePitch, pm.enableYaw, pm.enableRoll, this);
                _rcsRotationSaved[pm] = (v.pitch, v.yaw, v.roll, this);
                pm.enablePitch = pm.enableYaw = false;
                pm.enableRoll  = keepRoll && v.roll;
            }
        }

        // Gives back the flags of the thrusters this controller turned off; with onlyDeparted, only of those no longer on its vessel.
        // Entries of destroyed thrusters are dropped.
        private void RestoreRcsRotation(bool onlyDeparted = false)
        {
            _rcsToRestore.Clear();
            foreach (KeyValuePair<ModuleRCS, (bool pitch, bool yaw, bool roll, MechJebModuleThrustController owner)> kv in _rcsRotationSaved)
            {
                if (kv.Key == null || (kv.Value.owner == this && (!onlyDeparted || kv.Key.part == null || kv.Key.part.vessel != Vessel)))
                    _rcsToRestore.Add(kv.Key);
            }

            foreach (ModuleRCS pm in _rcsToRestore)
            {
                if (pm != null)
                {
                    (bool pitch, bool yaw, bool roll, MechJebModuleThrustController owner) v = _rcsRotationSaved[pm];
                    pm.enablePitch = v.pitch;
                    pm.enableYaw   = v.yaw;
                    pm.enableRoll  = v.roll;
                }

                _rcsRotationSaved.Remove(pm);
            }

            _rcsToRestore.Clear();
            if (!onlyDeparted)
                _rcsPartCount = -1;
        }

        // The flags are persistent: a save while they are off writes the thrusters' own values instead, or the vessel would keep them off.
        // KSP snapshots the parts when it builds the ProtoVessel from the live vessel, then fires this with no node. Any vessel's
        // snapshot is patched, so a thruster that left with an undock is saved with its own values too.
        private void OnProtoVesselSave(GameEvents.FromToAction<ProtoVessel, ConfigNode> data)
        {
            if (_rcsRotationSaved.Count == 0 || data.from == null || data.to != null)
                return;

            foreach (ProtoPartSnapshot part in data.from.protoPartSnapshots)
            foreach (ProtoPartModuleSnapshot module in part.modules)
            {
                if (!(module.moduleRef is ModuleRCS rcs) || module.moduleValues == null ||
                    !_rcsRotationSaved.TryGetValue(rcs, out (bool pitch, bool yaw, bool roll, MechJebModuleThrustController owner) v))
                    continue;
                module.moduleValues.SetValue("enablePitch", v.pitch.ToString());
                module.moduleValues.SetValue("enableYaw", v.yaw.ToString());
                module.moduleValues.SetValue("enableRoll", v.roll.ToString());
            }
        }


        private DifferentialThrottleStatus ComputeDifferentialThrottle(Vector3d torque)
        {
            List<VesselState.EngineWrapper> wrappers = VesselState.EngineWrappers;
            int nbEngines = wrappers.Count;

            _diffEngines.Clear();
            for (int i = 0; i < nbEngines; i++)
            {
                VesselState.EngineWrapper w = wrappers[i];
                _diffEngines.Add(new DiffEngine
                {
                    ConstantTorque    = w.ConstantTorque.ToV3(),
                    MaxVariableTorque = w.MaxVariableTorque.ToV3(),
                    MaxVariableForce  = w.MaxVariableForce.ToV3(),
                    ThrottleLocked    = w.Engine.throttleLocked
                });
            }

            if (_diffRatios.Length < nbEngines)
                _diffRatios = new double[nbEngines];

            DifferentialThrottleStatus status =
                _diffThrottleStatuses[(int)_thrust.FixedStep(_diffEngines, torque.ToV3(), Vessel.ctrlState.mainThrottle, _diffRatios)];

            // Every other status gives the limits back: the engines would keep the last solution.
            if (status != DifferentialThrottleStatus.SUCCESS)
            {
                DisableDifferentialThrottle();
                return status;
            }

            for (int i = 0; i < nbEngines; i++)
            {
                // a throttle-locked engine keeps its own limit
                if (double.IsNaN(_diffRatios[i]))
                    continue;

                ModuleEngines engine = wrappers[i].Engine;
                if (!_thrustLimitsBeforeDifferentialThrottle.ContainsKey(engine))
                    _thrustLimitsBeforeDifferentialThrottle.Add(engine, engine.thrustPercentage);

                wrappers[i].ThrustRatio = (float)_diffRatios[i];
            }

            return DifferentialThrottleStatus.SUCCESS;
        }

        internal void DisableDifferentialThrottle() // internal: also called by the uGUI Utilities view (MechJeb2.UI)
        {
            foreach (KeyValuePair<ModuleEngines, float> entry in _thrustLimitsBeforeDifferentialThrottle)
            {
                if (entry.Key != null)
                    entry.Key.thrustPercentage = entry.Value;
            }

            _thrustLimitsBeforeDifferentialThrottle.Clear();
        }
    }
}
