#nullable enable

using MechJebLib.Control;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public class MechJebModuleHoverslamAutopilot : ComputerModule
    {
        public MechJebModuleHoverslamAutopilot(MechJebCore core) : base(core)
        {
        }

        [ActionInfoItem("#MechJeb_HoverslamEngage", InfoItem.Category.Hoverslam, tooltip = "#MechJeb_HoverslamEngage_tooltip",
            engagedName = "#MechJeb_HoverslamDisengage")] //Engage hoverslam, Disengage hoverslam
        public void ToggleEnabled() => Enabled = !Enabled;

        [EditableInfoItem("#MechJeb_HoverslamIgnitionLead", InfoItem.Category.Hoverslam, width = 50, rightLabel = "s", expandWidth = true, tooltip = "#MechJeb_HoverslamIgnitionLead_tooltip"), Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))] //Ignition lead
        public readonly EditableDouble IgnitionLead = new EditableDouble(0.0);

        [EditableInfoItem("#MechJeb_HoverslamTouchdownSpeed", InfoItem.Category.Hoverslam, width = 50, rightLabel = "m/s", expandWidth = true, tooltip = "#MechJeb_HoverslamTouchdownSpeed_tooltip"), Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))] //Touchdown speed
        public readonly EditableDouble TouchdownSpeed = new EditableDouble(0);

        [ToggleInfoItem("#MechJeb_HoverslamAutoWarp", InfoItem.Category.Hoverslam, tooltip = "#MechJeb_HoverslamAutoWarp_tooltip"), Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))] //Hoverslam auto-warp
        public bool AutoWarp = true;

        // whether the coast asked the warp controller for a warp
        private bool _warping;

        [ToggleInfoItem("#MechJeb_HoverslamHoldUpright", InfoItem.Category.Hoverslam, tooltip = "#MechJeb_HoverslamHoldUpright_tooltip"), Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))] //Hold upright after touchdown
        public bool HoldUpright;

        [ToggleInfoItem("#MechJeb_HoverslamAutostage", InfoItem.Category.Hoverslam, tooltip = "#MechJeb_HoverslamAutostage_tooltip"), Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))] //Autostage while the autopilot is engaged
        public bool Autostage = true;

        [ValueInfoItem("#MechJeb_HoverslamState", InfoItem.Category.Hoverslam, tooltip = "#MechJeb_HoverslamState_tooltip")] //Hoverslam state
        public string HoverslamState => TechLocked ? "Locked" : !Enabled ? "Disabled" : _state.ToString();

        // what HoverslamState shows, as a number: a view remakes the text only when it changes
        internal int StateKey => TechLocked ? -2 : !Enabled ? -1 : (int)_state;

        // tech-gated (unlockTechs in the part cfgs) and gated on the tracking station the same as MechJebModuleLandingGuidance
        protected override bool IsSpaceCenterUpgradeUnlocked() => Vessel.patchedConicsUnlocked();

        private const double DEFAULT_MIN_ON_TIME = 0.50;

        [EditableInfoItem("#MechJeb_HoverslamPWMPulseWidth", InfoItem.Category.Hoverslam, width = 50, rightLabel = "s", expandWidth = true, tooltip = "#MechJeb_HoverslamPWMPulseWidth_tooltip"), Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))] //PWM time width
        public readonly EditableDouble PWMPulseWidth = new EditableDouble(DEFAULT_MIN_ON_TIME);

        protected override void OnModuleEnabled()
        {
            Reset();
            // engaged anew, it may warp again even after the player stopped the last warp
            Core.Warp.ClearStop();
            // the simulation runs while it has a user: it turns on here if the prediction was off, with no result yet (Init)
            Core.Hoverslam.Users.Add(this);
            Core.Thrust.Users.Add(this);
            Core.Attitude.Users.Add(this);
            if (Autostage) Core.Staging.Users.Add(this);
            TransitionTo(DetermineState(State.Align));
        }

        protected override void OnModuleDisabled()
        {
            Reset();
            // only a warp the coast started: one the player started by hand goes on
            if (_warping && Core.Warp.MechJebWarping)
                Core.Warp.MinimumWarp(true);
            _warping = false;
            Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            Core.Attitude.Users.Remove(this);
            Core.Staging.Users.Remove(this);
            Core.Hoverslam.Users.Remove(this);
        }

        private void Reset()
        {
            _lastAdjV = new Vector3d(double.NaN, double.NaN, double.NaN);
            _descended = false;
        }

        public override void OnFixedUpdate()
        {
            UpdateAdjV();
            UpdateState();
            TickState();
            _lastAdjV = _adjV;
        }

        private enum State { Init, Align, Coast, Burn, Vertical, Finished }

        private State _state;
        private Vector3d _lastAdjV;
        private Vector3d _adjV;
        private bool _descended;

        private void UpdateAdjV() => _adjV = VesselState.SurfaceVelocity + Core.Hoverslam.FinalDescentSpeed * VesselState.Up;

        // tested on what INERTIAL_COT turns onto the ignition attitude: the thrust line, or the control forward with differential throttle
        private bool AlignedForBurn() =>
            SafeAcos(Vector3d.Dot(Core.Thrust.DifferentialThrottle ? VesselState.Forward : VesselState.ThrustAxis, Core.Hoverslam.IgnitionAttitude)) < Deg2Rad(1) &&
            Vessel.angularVelocity.magnitude < 0.001;

        private State DetermineState(State desired)
        {
            // Once burning, the autopilot flies without the simulation. The simulation stops and resets IgnitionUT when the
            // apoapsis falls below the vertical phase's altitude, which it does in the last metres of every landing: going
            // back to Init there would cut the thrust.
            if (!IsFinite(Core.Hoverslam.IgnitionUT) && desired != State.Burn && desired != State.Vertical)
                return State.Init;

            if (desired == State.Init)
                desired = State.Align;
            if (desired == State.Align && AlignedForBurn())
                desired = State.Coast;
            double countdown = Core.Hoverslam.IgnitionCountdown;
            if ((desired == State.Coast || desired == State.Align) && IsFinite(countdown) && countdown <= Time.fixedDeltaTime + IgnitionLead)
                desired = State.Burn;
            if (desired == State.Burn && !double.IsNaN(_lastAdjV[0]) && Vector3d.Angle(_lastAdjV, _adjV) > 10.0)
                desired = State.Vertical;
            if (desired == State.Burn || desired == State.Vertical)
            {
                // a burn that starts on the way up, before the apoapsis, has not stopped a descent until there was one
                if (Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Up) < 0.0)
                    _descended = true;
                else if (_descended)
                    desired = State.Finished;
                if (!Vessel.VesselOffGround())
                    desired = State.Finished;
            }

            return desired;
        }

        private void UpdateState()
        {
            State desired = DetermineState(_state);
            if (desired != _state) TransitionTo(desired);
        }

        private void TransitionTo(State next)
        {
            _state = next;
            // the throttle is the autopilot's from the alignment on; waiting in Init, on the ground before a hop or for a first plan,
            // it leaves the throttle to the player
            if (next != State.Init)
                Core.Thrust.Users.Add(this);
            switch (next)
            {
                case State.Init:     OnEnterInit(); break;
                case State.Align:    OnEnterAligning(); break;
                case State.Coast:    OnEnterCoast(); break;
                case State.Burn:     OnEnterBurn(); break;
                case State.Vertical: OnEnterFinalDescent(); break;
                case State.Finished: OnEnterFinished(); break;
            }
        }

        private void TickState()
        {
            switch (_state)
            {
                case State.Init:     TickInit(); break;
                case State.Align:    TickAligning(); break;
                case State.Coast:    TickCoast(); break;
                case State.Burn:     TickBurn(); break;
                case State.Vertical: TickFinalDescent(); break;
                case State.Finished: TickFinished(); break;
            }
        }

        private void OnEnterInit()
        {
            Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            // with no plan, the coast's warp would go on to a burn start that is no longer planned; one the player started goes on
            if (_warping && Core.Warp.MechJebWarping)
                Core.Warp.MinimumWarp(true);
            _warping = false;
        }

        private void TickInit()
        {
        }

        private void OnEnterAligning() => Core.Thrust.ThrustOff();

        private void TickAligning()
        {
            Core.Attitude.AttitudeTo(Core.Hoverslam.IgnitionAttitude, AttitudeReference.INERTIAL_COT, this);
            if (!MuUtils.PhysicsRunning() && VesselState.Time + TimeWarp.fixedDeltaTime > Core.Hoverslam.IgnitionUT)
                Core.Warp.MinimumWarp(true);
        }

        private void OnEnterCoast() => Core.Thrust.ThrustOff();

        private void TickCoast()
        {
            Core.Attitude.AttitudeTo(Core.Hoverslam.IgnitionAttitude, AttitudeReference.INERTIAL_COT, this);
            // the burn starts IgnitionLead before the ignition time, and the warp has to be over by then
            if (AutoWarp)
            {
                Core.Warp.AutopilotWarpToUT(Core.Hoverslam.IgnitionUT - IgnitionLead);
                _warping = true;
            }
            else if (_warping || (!MuUtils.PhysicsRunning() && VesselState.Time + TimeWarp.fixedDeltaTime > Core.Hoverslam.IgnitionUT - IgnitionLead))
            {
                // Auto-warp unticked while warping ends the warp MechJeb started, as at ignition
                _warping = false;
                Core.Warp.MinimumWarp(true);
            }
        }

        // on rails the engines do not thrust: the burn ends the warp the coast asked for, and any warp on rails, at once. With auto-warp
        // off, a physics warp the player started goes on.
        private void OnEnterBurn()
        {
            if (_warping || !MuUtils.PhysicsRunning())
                Core.Warp.MinimumWarp(true);
            _warping = false;
            Core.Thrust.TargetThrottle = 1.0f;
        }

        private void TickBurn() => Core.Attitude.AttitudeTo(-_adjV, AttitudeReference.INERTIAL_COT, this);

        private void OnEnterFinalDescent()
        {
            _pwm.Reset();
            Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, this);
        }

        private readonly DeltaSigmaThrottleModulator _pwm = new DeltaSigmaThrottleModulator(0.02, DEFAULT_MIN_ON_TIME);

        private void TickFinalDescent()
        {
            if (Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Up) >= -1.0)
                Core.Attitude.AttitudeTo(Vector3d.up, AttitudeReference.SURFACE_NORTH, this);

            double v2 = VesselState.SurfaceVelocity.sqrMagnitude;
            double g = Vessel.graviticAcceleration.magnitude;
            double h = VesselState.AltitudeBottom;
            double vf = TouchdownSpeed;

            double accel = g + 0.5 * (v2 - vf * vf) / h;

            _pwm.MinOnTime = PWMPulseWidth;
            _pwm.MinOffTime = TimeWarp.fixedDeltaTime;
            float throttle = _pwm.ThrottleCommand(accel, VesselState.MinThrustAcceleration, VesselState.MaxThrustAcceleration, TimeWarp.fixedDeltaTime);
            if (throttle > 0)
                Core.Thrust.TargetThrottle = throttle;
            else
                Core.Thrust.ThrustOff();
        }

        private void OnEnterFinished()
        {
            if (HoldUpright)
            {
                Core.SmartASS.mode = MechJebModuleSmartASS.Mode.SURFACE;
                Core.SmartASS.target = MechJebModuleSmartASS.Target.VERTICAL_PLUS;
                Core.SmartASS.Engage();
            }

            Enabled = false;
        }

        private void TickFinished() { }
    }
}
