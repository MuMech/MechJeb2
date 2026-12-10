extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using System.Globalization;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    public class MechJebModuleThrustController : ComputerModule, IThrustLimits
    {
        public enum DifferentialThrottleStatus
        {
            SUCCESS,
            ALL_ENGINES_OFF,
            MORE_ENGINES_REQUIRED,
            SOLVER_FAILED
        }

        public MechJebModuleThrustController(MechJebCore core)
            : base(core)
        {
            Priority = 200;
        }

        public float TransSpdAct;
        private float _transPrevThrust;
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

        // Buffers of the differential throttle solve, reused while the engine count stays the same
        private readonly List<VesselState.EngineWrapper> _diffEngines = new List<VesselState.EngineWrapper>();
        private double[,] _diffA = new double[0, 0];
        private double[] _diffB = new double[0];
        private double[] _diffBoundL = new double[0];
        private double[] _diffBoundU = new double[0];

        // The solver, its solution and its report, reused with the buffers above: created again only when the engine count changes
        private alglib.minqpstate _diffState;
        private double[] _diffX = new double[0];
        private readonly alglib.minqpreport _diffReport = new alglib.minqpreport();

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

        public enum LimitMode
        {
            NONE, TEMPERATURE, FLAMEOUT, ACCELERATION, THROTTLE, DYNAMIC_PRESSURE, MIN_THROTTLE, ELECTRIC, UNSTABLE_IGNITION,
            AUTO_RCS_ULLAGE
        }

        public LimitMode Limiter = LimitMode.NONE;

        public float TargetThrottle;

        private bool _tmodeChanged;

        private PIDController _pid;

        public float LastThrottle;
        private bool _userCommandingRotation => _userCommandingRotationSmoothed > 0;
        private int _userCommandingRotationSmoothed;
        // 0: the thrusters rotate, 1: no pitch or yaw (the gimbals do it), 2: no rotation
        private int _lastRcsRotationOff;

        // set once the gimbals out-torque the thrusters, kept until the engines stop: with the flags off the thrusters' torque reads 0
        private bool _gimbalOnly;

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
                    _tmodeChanged = true;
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
            _pid = new PIDController(0.05, 0.000001, 0.05);
            _hoverslamAutopilot = Core.GetComputerModule<MechJebModuleHoverslamAutopilot>();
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
            if (enforceMinimum && limits.LimiterMinThrottle)
                if (allowZero && target == 0)
                    TargetThrottle = 0;
                else
                    TargetThrottle = Mathf.Max(target, (float)limits.MinThrottle);
            else
                TargetThrottle = target;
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
        public void ThrustForDv(double dV, double timeConstant, Vector3d axis)
        {
            timeConstant += VesselState.MaxEngineResponseTime;
            double maxAcceleration = VesselState.MaxThrustAccelerationAlong(axis);
            double spooldownDv = VesselState.CurrentThrustAccelerationAlong(axis) * VesselState.MaxEngineResponseTime;
            double desiredAcceleration = (dV - spooldownDv) / timeConstant;

            // with no thrust along the axis there is no ratio to take: full throttle while dV is wanted, as a ratio over a tiny
            // positive thrust gives, and never NaN or a throttle stuck at the floor from a tiny negative one
            if (maxAcceleration <= 0)
            {
                TargetThrottle = desiredAcceleration > 0 ? 1.00f : 0.01f;
                return;
            }

            TargetThrottle = Mathf.Clamp((float)(desiredAcceleration / maxAcceleration), 0.01f, 1.00f);
        }

        /* the current throttle limit, this may include transient condition such as limiting to zero due to unstable propellants in RF */
        [UsedImplicitly]
        public float ThrottleLimit { get; set; } = 1;

        /* the fixed throttle limit (i.e. user limited in the GUI), does not include transient conditions as limiting to zero due to unstable propellants in RF */
        [UsedImplicitly]
        public float ThrottleFixedLimit { get; set; } = 1;

        /* This is an API for limits which are "temporary" or "conditional" (things like ullage status which will change very soon).
           This will often be temporarily zero, which means the computed accelleration of the ship will be zero, which would cause
           consumers (like the NodeExecutor) to compute infinite burntime, so this value should not be used by those consumers */
        private void SetTempLimit(float limit, LimitMode mode)
        {
            ThrottleLimit = limit;
            Limiter = mode;
        }

        /* This is an API for limits which are not temporary (like the throttle limit set in the GUI)
           The throttleFixedLimit is what consumers like the NodeExecutor should use to compute acceleration and burntime.
           This deliberately sets both values.  The actually applied throttle limit may be lower than thottleFixedLimit
           (i.e. there may be a more limiting temp limit) */
        private void SetFixedLimit(float limit, LimitMode mode)
        {
            if (ThrottleLimit > limit)
            {
                ThrottleLimit = limit;
            }

            ThrottleFixedLimit = limit;
            Limiter = mode;
        }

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

            // ThrustAvailable is the thrust along the control forward: on a control point that faces away from the engines it is 0 or
            // negative, and Kill H/S, which aims the engines themselves, must run there too
            bool killH = Tmode == TMode.KEEP_VERTICAL && TransKillH;
            if (Tmode != TMode.OFF && (killH ? VesselState.ThrustVectorMaxThrottle.sqrMagnitude > 0 : VesselState.ThrustAvailable > 0))
            {
                double spd = 0;
                // Kill H/S: the angle between the thrust and where it's wanted, and whether the horizontal speed calls for full throttle
                double aimError = 0;
                bool killHFull = false;

                switch (Tmode)
                {
                    case TMode.KEEP_ORBITAL:
                        spd = VesselState.SpeedOrbital;
                        break;
                    case TMode.KEEP_SURFACE:
                        spd = VesselState.SpeedSurface;
                        break;
                    case TMode.KEEP_VERTICAL:
                        spd = VesselState.SpeedVertical;
                        if (TransKillH)
                        {
                            // the horizontal velocity still to cancel: all of it, or what is past TransHorizontalTarget
                            var hsdir = Vector3.ProjectOnPlane(VesselState.SurfaceVelocity - TransHorizontalTarget, VesselState.Up);
                            Vector3 dir = -hsdir + VesselState.Up * Math.Max(Math.Abs(spd), 20 * MainBody.GeeASL);
                            Vector3d rot;
                            // High and fast: full throttle straight against the horizontal velocity. Decided every tick, so once the horizontal
                            // speed is down the vertical speed is held again, and the mode stays KEEP_VERTICAL throughout
                            if (Math.Min(VesselState.AltitudeASL, VesselState.AltitudeTrue) > 5000 &&
                                hsdir.magnitude > Math.Max(Math.Abs(spd), 100 * MainBody.GeeASL) * 2)
                            {
                                killHFull = true;
                                rot = -hsdir;
                            }
                            else
                            {
                                rot = dir.normalized;
                            }

                            // Aim the engines' thrust along rot, not the control forward, which a control point can turn away from the engines (a
                            // lander can's "forward" or "reverse" point). The target is the whole attitude: the vessel's own, turned by what takes
                            // its thrust to rot. A forward direction alone leaves roll to the controller, and with the thrust off the forward axis
                            // any roll moves the thrust. When the thrust is on rot this is the current attitude, so it holds; with the engines on
                            // the forward axis it aims the control forward. The thrust is not zero: this block only runs when the engines give some
                            Vector3d thrustDir = VesselState.ThrustVectorMaxThrottle;
                            Transform t = Vessel.GetTransform();
                            QuaternionD current = QuaternionD.LookRotation(t.up, -t.forward);
                            Core.Attitude.AttitudeTo(MathExtensions.FromToRotation(thrustDir, rot) * current, AttitudeReference.INERTIAL, null);

                            // The throttle waits on the thrust's own error. The attitude controller's error is the control forward's, which
                            // under-reads it on a control point off the engine axis: with the forward on the turn's axis it reads 0 whatever the
                            // thrust error
                            aimError = Vector3d.Angle(thrustDir, rot);
                        }

                        break;
                }

                // Kill H/S aims the thrust itself (above), so its full magnitude counts: MaxThrustAcceleration is the part along the control
                // forward, which is 0 or negative on a control point turned away from the engines
                double maxAccel = Tmode == TMode.KEEP_VERTICAL && TransKillH
                    ? VesselState.ThrustVectorMaxThrottle.magnitude / VesselState.Mass
                    : VesselState.MaxThrustAcceleration;
                double tErr = (TransSpdAct - spd) / maxAccel;
                if ((Tmode == TMode.KEEP_ORBITAL && Vector3d.Dot(VesselState.Forward, VesselState.OrbitalVelocity) < 0) ||
                    (Tmode == TMode.KEEP_SURFACE && Vector3d.Dot(VesselState.Forward, VesselState.SurfaceVelocity) < 0))
                {
                    //allow thrust to declerate
                    tErr *= -1;
                }

                double tAct = _pid.Compute(tErr);

                if (Tmode != TMode.KEEP_VERTICAL
                    || !TransKillH
                    || aimError < 2
                    || (Math.Min(VesselState.AltitudeASL, VesselState.AltitudeTrue) < 1000 && aimError < 90))
                {
                    if (Tmode == TMode.DIRECT)
                    {
                        _transPrevThrust = TargetThrottle = TransSpdAct / 100.0F;
                    }
                    else if (killHFull)
                    {
                        _transPrevThrust = TargetThrottle = 1;
                    }
                    else
                    {
                        _transPrevThrust = TargetThrottle = Mathf.Clamp01(_transPrevThrust + (float)tAct);
                    }
                }
                else
                {
                    bool useGimbal = VesselState.TorqueGimbal.Positive.x > VesselState.TorqueAvailable.x * 10 ||
                        VesselState.TorqueGimbal.Positive.z > VesselState.TorqueAvailable.z * 10;

                    bool useDiffThrottle = VesselState.TorqueDifferentialThrottle.x > VesselState.TorqueAvailable.x * 10 ||
                        VesselState.TorqueDifferentialThrottle.z > VesselState.TorqueAvailable.z * 10;

                    if (useGimbal || (useDiffThrottle && Core.Thrust.DifferentialThrottle))
                    {
                        _transPrevThrust = TargetThrottle = 0.1F;
                    }
                    else
                    {
                        _transPrevThrust = TargetThrottle = 0;
                    }
                }
            }

            // Only command the throttle if an actual consumer is engaged; otherwise leave it to the
            // player or other mods. The module self-pins one permanent user in OnStart (to stay always
            // Enabled for the limiter/ullage service), so "a consumer is driving" means Count > 1, not > 0.
            if (Users.Count > 1)
                s.mainThrottle = TargetThrottle;

            if (PanicCut)
                s.mainThrottle = 0;

            // before any comparison or Mathf.Min, which turn a NaN request into the throttle limit (often full throttle)
            if (float.IsNaN(s.mainThrottle)) s.mainThrottle = 0;

            ThrottleLimit = 1;
            ThrottleFixedLimit = 1;

            Limiter = LimitMode.NONE;

            IThrustLimits limits = Limits;
            if (limits.LimitThrottle)
            {
                if (limits.MaxThrottle < ThrottleLimit)
                {
                    SetFixedLimit((float)limits.MaxThrottle, LimitMode.THROTTLE);
                }
            }

            if (limits.LimitDynamicPressure && !BrakingToLand)
            {
                float limit = MaximumDynamicPressureThrottle();
                if (limit < ThrottleLimit)
                {
                    SetFixedLimit(limit, LimitMode.DYNAMIC_PRESSURE);
                }
            }

            if (limits.LimitToPreventOverheats)
            {
                float limit = (float)TemperatureSafetyThrottle();
                if (limit < ThrottleLimit)
                {
                    SetFixedLimit(limit, LimitMode.TEMPERATURE);
                }
            }

            if (limits.LimitAcceleration)
            {
                float limit = AccelerationLimitedThrottle();
                if (limit < ThrottleLimit)
                {
                    SetFixedLimit(limit, LimitMode.ACCELERATION);
                }
            }

            if (limits.ElectricThrottle && ElectricEngineRunning())
            {
                float limit = ElectricThrottleLimit();
                if (limit < ThrottleLimit)
                {
                    SetFixedLimit(limit, LimitMode.ELECTRIC);
                }
            }

            if (!(LimitToPreventFlameout && ManageIntakes) && _intakesClosedByMechJeb.Count > 0)
                ReopenIntakes();

            if (LimitToPreventFlameout)
            {
                // This clause benefits being last: if we don't need much air
                // due to prior limits, we can close some intakes.
                float limit = FlameoutSafetyThrottle();
                if (limit < ThrottleLimit)
                {
                    SetFixedLimit(limit, LimitMode.FLAMEOUT);
                }
            }

            // Any limiters which can limit to non-zero values must come before this, any
            // limiters (like ullage) which enforce zero throttle should come after.  The
            // minThrottle setting has authority over any other limiter that sets non-zero throttle.
            if (limits.LimiterMinThrottle && Limiter != LimitMode.NONE)
            {
                if (limits.MinThrottle > ThrottleFixedLimit)
                {
                    SetFixedLimit((float)limits.MinThrottle, LimitMode.MIN_THROTTLE);
                }

                if (limits.MinThrottle > ThrottleLimit)
                {
                    SetTempLimit((float)limits.MinThrottle, LimitMode.MIN_THROTTLE);
                }
            }

            // the ullage keeps the RCS group on through the RCS controller for the ticks it fires, which gives it back after
            _ullageRcs = false;
            ProcessUllage(s);
            if (_ullageRcs) Core.RCS.Users.Add(this);
            else Core.RCS.Users.Remove(this);

            /* prevent unstable ignitions */
            // prevent ignition if there is any chance of failure
            bool wasPreventingIgnition = _preventingIgnition;
            _preventingIgnition = limits.LimitToPreventUnstableIgnition && s.mainThrottle > 0.0F && ThrottleLimit > 0.0F &&
                                  VesselState.LowestUllage < 0.996;
            if (_preventingIgnition)
            {
                // re-posting the same message keeps it on screen; the log line once as the cut starts
                ScreenMessages.PostScreenMessage(_preventingUnstableIgnitionsMessage);
                if (!wasPreventingIgnition)
                    Debug.Log("MechJeb Unstable Ignitions: preventing ignition in state: " + VesselState.LowestUllage);

                SetTempLimit(0.0F, LimitMode.UNSTABLE_IGNITION);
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
                SetFlightGlobals(s.mainThrottle);

            if (double.IsNaN(ThrottleLimit)) ThrottleLimit = 1.0F;
            ThrottleLimit = Mathf.Clamp01(ThrottleLimit);

            /* we do not _apply_ the "fixed" limit, the actual throttleLimit should always be the more limited and lower one */
            /* the purpose of the "fixed" limit is for external consumers like the node executor to consume */
            if (double.IsNaN(ThrottleFixedLimit)) ThrottleFixedLimit = 1.0F;
            ThrottleFixedLimit = Mathf.Clamp01(ThrottleFixedLimit);

            if (s.mainThrottle < ThrottleLimit) Limiter = LimitMode.NONE;

            s.mainThrottle = Mathf.Min(s.mainThrottle, ThrottleLimit);

            s.mainThrottle = Mathf.Clamp01(s.mainThrottle);


            if (s.Z == 0 && Core.RCS.rcsThrottle && VesselState.RCSThrust) s.Z = -s.mainThrottle;

            LastThrottle = s.mainThrottle;

            if (!Core.Attitude.Enabled)
            {
                var act = new Vector3d(s.pitch, s.yaw, s.roll);
                DifferentialThrottleDemandedTorque = -Vector3d.Scale(act.xzy, VesselState.TorqueDifferentialThrottle * s.mainThrottle * 0.5f);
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

        //A throttle setting that throttles down when the dynamic pressure exceed a set value
        private float MaximumDynamicPressureThrottle()
        {
            double maxQ = Limits.MaxDynamicPressure;
            if (maxQ <= 0) return 1.0F;

            double pressureRatio = VesselState.DynamicPressure / maxQ;

            if (pressureRatio < 1.0) return 1.0F; //full throttle if under maximum dynamic pressure

            //throttle down quickly as we exceed maximum dynamic pressure:
            const double FALLOFF = 15.0;
            return Mathf.Clamp((float)(1.0 - FALLOFF * (pressureRatio - 1.0)), 0.0F, 1.0F);
        }

        //a throttle setting that throttles down if a running engine is close to overheating: the throttle cools only the engines,
        //and another hot part (a heat shield, an ISRU) would cut it for nothing
        private double TemperatureSafetyThrottle()
        {
            double maxTempRatio = VesselState.MaxEngineTempRatio;

            //reduce throttle as the max temp. ratio approaches 1 within the safety margin
            const double TEMP_SAFETY_MARGIN = 0.05f;
            if (maxTempRatio < 1 - TEMP_SAFETY_MARGIN) return 1.0F;
            return (1 - maxTempRatio) / TEMP_SAFETY_MARGIN;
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

        private float FlameoutSafetyThrottle()
        {
            float throttle = 1;

            // the limit is on the main throttle, which every engine shares
            bool otherEngineLit = VesselState.ThrottledEngineWithoutIntakeLit;

            // For every resource that is provided by intakes, find how
            // much we need at full throttle, add a safety margin, and
            // that's the max throttle for that resource.  Take the min of
            // the max throttles.
            foreach (VesselState.ResourceInfo resource in VesselState.Resources.Values)
            {
                if (resource.Intakes.Count == 0)
                {
                    // No intakes provide this resource; not our problem.
                    continue;
                }

                // Compute the amount of air we will need, plus a safety
                // margin.  Make sure it's at least enough for last frame's
                // requirement, since it takes time for engines to spin down.
                // Note: this could be zero, e.g. if we have intakes but no
                // jets.

                double margin = 1 + 0.01 * FlameoutSafetyPct;
                double safeRequirement = margin * resource.RequiredAtMaxThrottle;
                safeRequirement = Math.Max(safeRequirement, resource.Required);

                // Open the right number of intakes.
                if (ManageIntakes)
                {
                    OptimizeIntakes(resource, safeRequirement);
                }

                // No intake can take any of it in, open or closed (vacuum, or air too thin for every intake): the engines that
                // need it give no thrust at any throttle, and a limit would only stop the other engines. With a rocket lit, a limit
                // would starve it to keep the jets lit.
                if (resource.IntakeAvailable <= 0 || otherEngineLit)
                    continue;

                double provided = resource.IntakeProvided;
                if (resource.Required >= provided)
                {
                    // We must cut throttle immediately, otherwise we are
                    // flaming out immediately.  Continue doing the rest of the
                    // loop anyway, but we'll be at zero throttle.
                    throttle = 0;
                }
                else
                {
                    double maxthrottle = provided / safeRequirement;
                    throttle = Mathf.Min(throttle, (float)maxthrottle);
                }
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

            // For each group in sorted order, if we need more air, open any
            // closed intakes.  If we have enough air, close any open intakes.
            // OrderBy is stable, so we'll always be opening the same intakes.
            double airFlowSoFar = 0;
            // Stable insertion sort on the group size, so we always open the same intakes
            List<int> order = _intakeOrder;
            order.Clear();
            for (int g = 0; g < groupCount; g++)
            {
                int pos = order.Count;
                while (pos > 0 && groups[order[pos - 1]].Count > groups[g].Count)
                    pos--;
                order.Insert(pos, g);
            }

            for (int o = 0; o < order.Count; o++)
            {
                List<ModuleResourceIntake> grp = groups[order[o]];
                if (airFlowSoFar < requiredFlow)
                {
                    foreach (ModuleResourceIntake intake in grp)
                    {
                        double airFlowThisIntake = data.TryGetValue(intake, out VesselState.ResourceInfo.IntakeData intakeData) ? intakeData.PredictedMassFlow : 0;
                        if (!intake.intakeEnabled)
                        {
                            intake.Activate();
                            _intakesClosedByMechJeb.Remove(intake);
                        }

                        airFlowSoFar += airFlowThisIntake;
                    }
                }
                else
                {
                    foreach (ModuleResourceIntake intake in grp)
                    {
                        if (intake.intakeEnabled)
                        {
                            intake.Deactivate();
                            _intakesClosedByMechJeb.Add(intake);
                        }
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

        private float ElectricThrottleLimit()
        {
            double totalElectric = Vessel.MaxResourceAmount(PartResourceLibrary.ElectricityHashcode);
            double lowJuice = totalElectric * Limits.ElectricThrottleLo;
            double highJuice = totalElectric * Limits.ElectricThrottleHi;
            double curElectric = Vessel.TotalResourceAmount(PartResourceLibrary.ElectricityHashcode);

            if (curElectric <= lowJuice)
                return 0;
            if (curElectric >= highJuice)
                return 1;
            // Avoid divide by zero
            if (Math.Abs(highJuice - lowJuice) < 0.01)
                return 1;
            return Mathf.Clamp((float)((curElectric - lowJuice) / (highJuice - lowJuice)), 0, 1);
        }

        // The lowest throttle the acceleration limit gives: at 0 a RealFuels engine shuts down and spends an ignition, so a limit under
        // the engines' minimum thrust keeps them at their minimum instead (a stock engine gives its minimum thrust at 0 as well)
        private const float MIN_ACCELERATION_LIMITED_THROTTLE = 0.01f;

        //The throttle setting that will give an acceleration of maxAcceleration
        private float AccelerationLimitedThrottle()
        {
            double range = VesselState.MaxThrustAcceleration - VesselState.MinThrustAcceleration;

            // no throttle range (throttle-locked SRBs, engines that can't throttle): the throttle can only shut them down, so it is not limited
            if (range <= 0)
                return 1;

            double throttleForMaxAccel = (Limits.MaxAcceleration - VesselState.MinThrustAcceleration) / range;
            return Mathf.Clamp((float)throttleForMaxAccel, MIN_ACCELERATION_LIMITED_THROTTLE, 1);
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
            if (_tmodeChanged)
            {
                _pid.Reset();
                _transPrevThrust = LastThrottle;
                _tmodeChanged = false;
                NeutralizeControlsKeepTrims();
            }

            // "Use RCS for rotation" off: the thrusters don't rotate the vessel, whether the pilot or the attitude controller (SmartASS and
            // every autopilot) does the turning
            bool disableThrusters = (_userCommandingRotation || Core.Attitude.Enabled) && !Core.RCS.rcsForRotation;

            // "Gimbals before RCS": while the engines burn and their gimbals give far more pitch and yaw torque than the thrusters, MechJeb's
            // attitude control leaves pitch and yaw to the gimbals. The thrusters keep roll, and get everything back when the engines stop,
            // or while another mod has taken MechJeb's controls (RP-1 without enough avionics)
            _gimbalOnly = Core.RCS.rcsGimbalOnly && Core.Attitude.Enabled && !Core.DeactivateControl && VesselState.ThrustCurrent > 0 && (_gimbalOnly ||
                GimbalOutTorquesRcs(VesselState.TorqueGimbal.Positive.x, VesselState.RCSTorqueAvailable.Positive.x) &&
                GimbalOutTorquesRcs(VesselState.TorqueGimbal.Positive.z, VesselState.RCSTorqueAvailable.Positive.z));

            int rcsRotationOff = disableThrusters ? 2 : _gimbalOnly ? 1 : 0;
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

        private bool GimbalOutTorquesRcs(double gimbal, double rcs) => gimbal > 0 && rcs < gimbal * Core.RCS.rcsGimbalThreshold;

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

        /// <summary>
        ///     Handles auto-RCS ullaging up to very stable.
        /// </summary>
        /// <param name="s"></param>
        private void ProcessUllage(FlightCtrlState s)
        {
            // because we don't always return when ullage is stable below, we have to
            // explicitly check for RF being loaded.
            if (!ReflectionUtils.IsLoadedRealFuels)
                return;

            if (!Limits.AutoRCSUllaging || s.mainThrottle <= 0F || ThrottleLimit <= 0F)
                return;

            if (!Vessel.hasEnabledRCSModules())
                return;

            bool stableUllage = VesselState.LowestUllage >= 0.996;

            // the RCS thrust the ullage would give, whether the group is on or not: the ullage's own hold switches the group, so
            // taking it as zero while the group is off would hold it one tick and release it the next, every other tick
            double rcsThrustUp = VesselState.RCSThrustAvailable.Up;

            // ullage may dramatically drop below stable (by as much as to 0.76 in a single tick) so
            // we cannot "detect" low ullage and compensate, but must apply RCS until thrust has come
            // up sufficiently.
            if (stableUllage && VesselState.ThrustCurrent > rcsThrustUp)
                return;

            // if desiredThrust is less than the RCS thrust then don't worry about ullage.  avoids RCS
            // being applied when the user is doing dribble throttle (unlikely with RF loaded, but possible).
            double desiredThrust = (VesselState.ThrustAvailable - VesselState.ThrustMinimum) * s.mainThrottle + VesselState.ThrustMinimum;

            if (stableUllage && desiredThrust < rcsThrustUp)
                return;

            // limit the throttle only if we aren't already burning (don't waste ignitions)
            if (LastThrottle <= 0 && !stableUllage)
                SetTempLimit(0.0F, LimitMode.AUTO_RCS_ULLAGE);

            _ullageRcs = true;

            s.Z = -1.0F;
        }

        // ProcessUllage fires the RCS this tick
        private bool _ullageRcs;

        private DifferentialThrottleStatus ComputeDifferentialThrottle(Vector3d torque)
        {
            //var stopwatch = new  Stopwatch();
            //stopwatch.Start();

            float mainThrottle = Vessel.ctrlState.mainThrottle;

            if (mainThrottle == 0)
            {
                torque = Vector3d.zero;
                mainThrottle = 1;
            }

            int nbEngines = VesselState.EngineWrappers.Count;

            double torqueScale = 0;
            double forceScale = 0;
            var force = new Vector3d();

            for (int i = 0; i < nbEngines; i++)
            {
                torque -= VesselState.EngineWrappers[i].ConstantTorque;
                torqueScale += VesselState.EngineWrappers[i].MaxVariableTorque.magnitude;

                force += Vector3d.Dot(mainThrottle * VesselState.EngineWrappers[i].MaxVariableForce, Vector3d.up) * Vector3d.up;
                forceScale += VesselState.EngineWrappers[i].MaxVariableForce.magnitude * 10;
            }

            List<VesselState.EngineWrapper> engines = _diffEngines;
            engines.Clear();
            for (int i = 0; i < nbEngines; i++)
            {
                if (!VesselState.EngineWrappers[i].Engine.throttleLocked)
                    engines.Add(VesselState.EngineWrappers[i]);
            }

            int n = engines.Count;

            // Every early return gives the limits back: the engines left in the list would keep the last solution.
            if (nbEngines == 0)
            {
                DisableDifferentialThrottle();
                return DifferentialThrottleStatus.ALL_ENGINES_OFF;
            }

            if (nbEngines == 1 || n == 0)
            {
                DisableDifferentialThrottle();
                return DifferentialThrottleStatus.MORE_ENGINES_REQUIRED;
            }

            // No variable torque or force: the matrix would be 0/0 and minqpsetquadraticterm would throw
            if (torqueScale <= 0 || forceScale <= 0)
            {
                DisableDifferentialThrottle();
                return DifferentialThrottleStatus.SOLVER_FAILED;
            }


            if (_diffB.Length != n || _diffState == null)
            {
                _diffA = new double[n, n];
                _diffB = new double[n];
                _diffBoundL = new double[n];
                _diffBoundU = new double[n];
                _diffX = new double[n];
                alglib.minqpcreate(n, out _diffState);
                alglib.minqpsetalgodensegenipm(_diffState, 0.0);
            }

            double[,] a = _diffA;
            double[] b = _diffB;
            double[] boundL = _diffBoundL;
            double[] boundU = _diffBoundU;

            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    a[i, j] = Vector3d.Dot(engines[i].MaxVariableTorque, engines[j].MaxVariableTorque) / (torqueScale * torqueScale)
                        + Vector3d.Dot(engines[i].MaxVariableForce, engines[j].MaxVariableForce) / (forceScale * forceScale);
                }

                b[i] = -Vector3d.Dot(engines[i].MaxVariableTorque, torque) / (torqueScale * torqueScale)
                    - Vector3d.Dot(engines[i].MaxVariableForce, force) / (forceScale * forceScale);

                boundL[i] = 0;
                boundU[i] = mainThrottle;
            }

            alglib.minqpstate state = _diffState;
            alglib.minqpsetquadraticterm(state, a, false);
            alglib.minqpsetlinearterm(state, b);
            alglib.minqpsetbc(state, boundL, boundU);
            //var t1 = stopwatch.ElapsedMilliseconds;
            alglib.minqpoptimize(state);
            //var t2 = stopwatch.ElapsedMilliseconds;
            alglib.minqpresultsbuf(state, ref _diffX, _diffReport);
            double[] x = _diffX;
            //var t3 = stopwatch.ElapsedMilliseconds;
            //UnityEngine.Debug.LogFormat("[DiffThrottle] t1: {0}, t2: {1}, t3: {2}", t1, t2 - t1, t3 - t2);

            if (HasNaN(x))
            {
                DisableDifferentialThrottle();
                return DifferentialThrottleStatus.SOLVER_FAILED;
            }

            for (int i = 0; i < n; i++)
            {
                if (!_thrustLimitsBeforeDifferentialThrottle.ContainsKey(engines[i].Engine))
                    _thrustLimitsBeforeDifferentialThrottle.Add(engines[i].Engine, engines[i].Engine.thrustPercentage);

                engines[i].ThrustRatio = (float)(x[i] / mainThrottle);
            }

            return DifferentialThrottleStatus.SUCCESS;
        }

        private static bool HasNaN(double[] x)
        {
            for (int i = 0; i < x.Length; i++)
            {
                if (double.IsNaN(x[i]))
                    return true;
            }

            return false;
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
