#nullable enable

using MechJebLib.Control;
using MechJebLibBindings;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public class MechJebModuleHoverslamAutopilot : ComputerModule
    {
        public MechJebModuleHoverslamAutopilot(MechJebCore core) : base(core)
        {
        }

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public readonly EditableDouble IgnitionLead = new EditableDouble(0.0);

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public readonly EditableDouble TouchdownSpeed = new EditableDouble(0);

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public bool AutoWarp = true;

        // whether the coast asked the warp controller for a warp
        private bool _warping;

        // hold the vessel upright after touchdown
        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public bool HoldUpright;

        // autostage while the autopilot is engaged
        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public bool Autostage = true;

        public string HoverslamState => TechLocked ? "Locked" : !Enabled ? "Disabled" : _state.ToString();

        // what HoverslamState shows, as a number: a view remakes the text only when it changes
        internal int StateKey => TechLocked ? -2 : !Enabled ? -1 : (int)_state;

        /// <summary>Engaged and burning: the burn or the vertical descent, which fly on without the simulation.</summary>
        internal bool Braking => Enabled && (_state == State.Burn || _state == State.Vertical);

        // tech-gated (unlockTechs in the part cfgs) and gated on the tracking station the same as MechJebModuleLandingGuidance
        protected override bool IsSpaceCenterUpgradeUnlocked() => Vessel.patchedConicsUnlocked();

        private const double DEFAULT_MIN_ON_TIME = 0.50;

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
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
            ClearSteerTarget();
            EndCoastWarp();
            Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            Core.Attitude.Users.Remove(this);
            Core.Staging.Users.Remove(this);
            Core.Hoverslam.Users.Remove(this);
        }

        // only a warp the coast started: one the player started by hand goes on
        private void EndCoastWarp()
        {
            if (_warping && Core.Warp.MechJebWarping)
                Core.Warp.MinimumWarp(true);
            _warping = false;
        }

        private void Reset()
        {
            _lastAdjV = new Vector3d(double.NaN, double.NaN, double.NaN);
            _descended = false;
            _steerAccel = Vector3d.zero;
            _errorRate = Vector3d.zero;
            _lastErrorUT = double.NaN;
        }

        // The landing site the burn and the vertical phase steer to: Land at target sets it while the hoverslam brakes for it, and it
        // goes when the hoverslam disengages. NaN: no steering, the burn flies its plan alone.
        private double _targetLat = double.NaN, _targetLng = double.NaN;

        private bool HasSteerTarget => IsFinite(_targetLat) && IsFinite(_targetLng);

        internal void SetSteerTarget(double lat, double lng)
        {
            _targetLat = lat;
            _targetLng = lng;
        }

        private void ClearSteerTarget() => _targetLat = _targetLng = double.NaN;

        // the target's offset from the given world position, on the horizontal plane there
        private Vector3d TargetOffsetFrom(Vector3d position) =>
            Vector3d.Exclude(VesselState.Up, MainBody.GetWorldSurfacePosition(_targetLat, _targetLng, 0) - position);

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

        private bool FallsThroughTheAir =>
            MainBody.atmosphere && VesselState.AltitudeASL < MainBody.atmosphereDepth && VesselState.SpeedVertical < 0;

        // how long before the ignition a coast through the air turns to the ignition attitude
        private const double AIR_TURN_TIME = 10;

        // Through the air the vessel coasts tail first along the airflow: the ignition attitude is fixed in space, and until shortly
        // before the ignition it can be far off it.
        private bool CoastsAlongTheAirflow => FallsThroughTheAir && Core.Hoverslam.IgnitionCountdown > IgnitionLead + AIR_TURN_TIME;

        private void HoldCoastAttitude()
        {
            if (CoastsAlongTheAirflow)
                Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, this);
            else
                Core.Attitude.AttitudeTo(Core.Hoverslam.IgnitionAttitude, AttitudeReference.INERTIAL_COT, this);
        }

        // the air never lets the vessel rest
        private const double AIRFLOW_ALIGNED_DEGREES = 5;

        private bool AlignedForBurn()
        {
            if (CoastsAlongTheAirflow)
                return Vector3d.Angle(VesselState.Forward, -VesselState.SurfaceVelocity) < AIRFLOW_ALIGNED_DEGREES;

            // what INERTIAL_COT turns onto the ignition attitude: the thrust line, or the control forward with differential throttle
            Vector3d pointing = Core.Thrust.DifferentialThrottle ? VesselState.Forward : VesselState.ThrustAxis;
            double offTheIgnitionAttitude = SafeAcos(Vector3d.Dot(pointing, Core.Hoverslam.IgnitionAttitude));
            return offTheIgnitionAttitude < Deg2Rad(1) && Vessel.angularVelocity.magnitude < 0.001;
        }

        // how far ahead of its plan, in seconds, a burning vessel goes back to the coast
        private const double COAST_AGAIN_LEAD = 5;

        // High up and well ahead of the plan, burning on would fly the vessel down on its engine: the plan has time to fall first. The
        // burn started with the countdown over, so a countdown now is from a run since then. Not with RealFuels, whose engines may
        // have no ignition left for the next burn.
        private bool CanCoastAgain() =>
            Core.Hoverslam.IgnitionCountdown > IgnitionLead + COAST_AGAIN_LEAD && VesselState.AltitudeTrue > BurnSteerHeight &&
            VesselState.SpeedVertical < 0 && !ReflectionUtils.IsLoadedRealFuels;

        // how long the vertical phase's braking law allows for the throttle and the engines to respond: it brakes as if the ground
        // were that many seconds of descent nearer
        private const double VERTICAL_REACTION_TIME = 0.3;

        // the vertical phase's height for its braking law: the bottom of the vessel above the ground, less the reaction distance
        private double VerticalBrakingHeight() =>
            System.Math.Max(VesselState.AltitudeBottom - VERTICAL_REACTION_TIME * System.Math.Abs(VesselState.SpeedVertical), 0.1);

        // The burn is over, by the plan or by the state, before its velocity error turns over: the vessel is down to the vertical
        // phase's height, or it is falling nearly straight down and the vertical braking already needs the deceleration the plan
        // gives the vertical phase (from which FinalDescentSpeed is made); gravity is in both and cancels.
        private bool VerticalPhaseDue()
        {
            double vs = VesselState.SpeedVertical;
            if (vs >= 0) return false;
            if (VesselState.AltitudeTrue <= Core.Hoverslam.VerticalAltitude) return true;

            double vfm = Core.Hoverslam.FinalDescentSpeed;
            if (vfm <= 0 || VesselState.SpeedSurfaceHorizontal > 0.2 * -vs) return false;
            double vf = TouchdownSpeed;
            return (vs * vs - vf * vf) / VerticalBrakingHeight() >= vfm * vfm / Core.Hoverslam.VerticalAltitude;
        }

        // The air alone brakes the vessel to the final descent speed: the burn is over before it starts, and its velocity error points at
        // the ground.
        private bool BrakedByTheAir() => FallsThroughTheAir && VesselState.SpeedSurface <= Core.Hoverslam.FinalDescentSpeed;

        // the burn has nulled it, and pushes it the other way
        private bool VelocityErrorTurnedOver() => !double.IsNaN(_lastAdjV[0]) && Vector3d.Angle(_lastAdjV, _adjV) > 10.0;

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
            if (desired == State.Burn && (VelocityErrorTurnedOver() || VerticalPhaseDue() || BrakedByTheAir()))
                desired = State.Vertical;
            if (desired == State.Burn || desired == State.Vertical)
            {
                // the coast's warp has to wait until the vessel points the right way
                if (CanCoastAgain())
                    return State.Align;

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
                case State.Align:
                case State.Coast:    Core.Thrust.ThrustOff(); break;
                case State.Burn:     OnEnterBurn(); break;
                case State.Vertical: OnEnterFinalDescent(); break;
                case State.Finished: OnEnterFinished(); break;
            }
        }

        private void TickState()
        {
            switch (_state)
            {
                case State.Align:    TickAligning(); break;
                case State.Coast:    TickCoast(); break;
                case State.Burn:     TickBurn(); break;
                case State.Vertical: TickFinalDescent(); break;
            }
        }

        private void OnEnterInit()
        {
            Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            // with no plan, the coast's warp would go on to a burn start that is no longer planned
            EndCoastWarp();
        }

        private void TickAligning()
        {
            HoldCoastAttitude();
            if (!MuUtils.PhysicsRunning() && VesselState.Time + TimeWarp.fixedDeltaTime > Core.Hoverslam.IgnitionUT)
                Core.Warp.MinimumWarp(true);
        }

        private void TickCoast()
        {
            HoldCoastAttitude();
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
            _burnThrottle = Core.Hoverslam.TooLate ? 1 : Core.Hoverslam.PlannedThrottle;
            _burnRuns = Core.Hoverslam.RunsPublished;
            Core.Thrust.TargetThrottle = (float)_burnThrottle;
        }

        // how much the burn's throttle changes per second the vessel is ahead of (down) or behind (up) the plan: with the plan's
        // runs about a second apart, a lead closes in about 5 s
        private const double BURN_LEAD_GAIN = 0.2;

        private double _burnThrottle = 1;
        private int    _burnRuns;

        // The plan burns at PlannedThrottle. Each run the simulation publishes during the burn re-plans from the vessel's state: its
        // ignition against that state's time says how far the vessel is ahead of the plan or behind it, and the throttle follows
        // that, between 1 and as far below the plan as the reserve is above it. A run that is too late has no ignition to compare: full
        // throttle. With no reserve (throttle-locked engines, or the reserve set to 0) the burn is at full throttle. Low down the runs
        // plan less than the vertical phase's height away, so the throttle stays as it was.
        private void TickBurn()
        {
            double f = Core.Hoverslam.PlannedThrottle;
            if (Core.Hoverslam.RunsPublished != _burnRuns)
            {
                _burnRuns = Core.Hoverslam.RunsPublished;
                bool runsValid = VesselState.AltitudeTrue > BurnSteerHeight;
                double lead = Core.Hoverslam.PlanLead;
                if (Core.Hoverslam.TooLate && runsValid)
                    _burnThrottle = 1;
                else if (f < 1 && IsFinite(lead) && runsValid)
                    _burnThrottle = Clamp(f - BURN_LEAD_GAIN * lead, 2 * f - 1, 1);
                // too low for the runs: the last steering stays, and BurnSteerFade takes it out
                if (runsValid) UpdateBurnSteering(f >= 1);
            }

            if (f >= 1)
                _burnThrottle = 1;

            Core.Attitude.AttitudeTo(BurnDirection(), AttitudeReference.INERTIAL_COT, this);
            Core.Thrust.TargetThrottle = (float)_burnThrottle;
        }

        // the most the burn's steering tilts the thrust off the velocity error
        private const double BURN_STEER_MAX_TILT = 5;

        // the shortest time to go the steering divides by: near the burn's end the runs plan too short a way to correct anything
        private const double BURN_STEER_MIN_TGO = 3;

        // the horizontal acceleration the burn adds to its thrust to bring the plan's end point onto the target, world frame
        private Vector3d _steerAccel;

        // the height above the ground from which the runs are valid and the steering is at full strength
        private double BurnSteerHeight => 3 * Core.Hoverslam.VerticalAltitude;

        // the burn's steering gain on the miss it predicts at the burn's end: the added acceleration is this many times the miss over
        // t_go². 2 would close it with a constant acceleration; the burn takes back part of the horizontal velocity it adds
        private const double BURN_STEER_GAIN = 3;

        // how much of each new rate of the error the smoothed rate takes
        private const double BURN_STEER_RATE_SMOOTHING = 1.0 / 3;

        // the last run's error, its time, and the error's smoothed rate, world frame
        private Vector3d _lastError;
        private double   _lastErrorUT = double.NaN;
        private Vector3d _errorRate;

        // Each run re-plans the burn from the vessel's state against the velocity error alone, so its end point is where the vessel
        // lands if it stops steering now. That point keeps drifting during the burn (whatever the plan and the flight differ by,
        // with the throttle holding the timing), so the error is carried on at its smoothed rate to the burn's end, and that
        // predicted miss is closed over the time left by an added horizontal acceleration BURN_STEER_GAIN miss / t_go². Without a
        // thrust reserve the throttle has nothing left to make up a shallower burn, which ends lower: only the cross-track part and
        // the along-track part that brakes less sideways (a steeper burn) are kept.
        private void UpdateBurnSteering(bool noReserve)
        {
            _steerAccel = Vector3d.zero;
            if (!HasSteerTarget || !IsFinite(Core.Hoverslam.LandingUT)) return;

            double tGo = System.Math.Max(Core.Hoverslam.LandingUT - VesselState.Time, BURN_STEER_MIN_TGO);
            Vector3d error = TargetOffsetFrom(MainBody.GetWorldSurfacePosition(Core.Hoverslam.Lat, Core.Hoverslam.Lng, 0));

            double dt = VesselState.Time - _lastErrorUT;
            if (dt > 0.1)
                _errorRate = Vector3d.Lerp(_errorRate, (error - _lastError) / dt, BURN_STEER_RATE_SMOOTHING);
            _lastError = error;
            _lastErrorUT = VesselState.Time;

            Vector3d along = Vector3d.Exclude(VesselState.Up, VesselState.SurfaceVelocity);
            along = along.sqrMagnitude > 1e-6 ? along.normalized : error.normalized;

            Vector3d miss = Vector3d.Exclude(VesselState.Up, error + _errorRate * tGo);
            Vector3d accel = BURN_STEER_GAIN * miss / (tGo * tGo);
            if (noReserve)
            {
                double alongAccel = Vector3d.Dot(accel, along);
                if (alongAccel < 0) accel -= alongAccel * along;
            }

            double max = System.Math.Sin(Deg2Rad(BURN_STEER_MAX_TILT)) * _burnThrottle * VesselState.MaxThrustAcceleration;
            if (accel.magnitude > max) accel = accel.normalized * max;
            _steerAccel = accel;
        }

        // the steering fades out from 3 to 1.5 vertical phase heights: lower down the runs mean nothing (they no longer update it),
        // and the burn has to end on its velocity error
        private double BurnSteerFade()
        {
            double h = BurnSteerHeight;
            return h > 0 ? Clamp01((VesselState.AltitudeTrue - 0.5 * h) / (0.5 * h)) : 0;
        }

        private Vector3d BurnDirection()
        {
            double a = _burnThrottle * VesselState.MaxThrustAcceleration;
            if (a <= 0) return -_adjV;
            return -_adjV.normalized * a + BurnSteerFade() * _steerAccel;
        }

        // the vertical phase turned upright (nearly stopped): it stays so to the ground
        private bool _verticalUpright;

        private void OnEnterFinalDescent()
        {
            _pwm.Reset();
            _verticalUpright = false;
            Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, this);
        }

        private readonly DeltaSigmaThrottleModulator _pwm = new DeltaSigmaThrottleModulator(0.02, DEFAULT_MIN_ON_TIME);

        // the vertical phase's steering to the target: the horizontal velocity it asks for is at most this share of the descent speed
        private const double VERTICAL_STEER_MAX = 0.3;

        // and it fades out between these heights, so the touchdown is vertical
        private const double VERTICAL_STEER_FADE_TOP    = 40;
        private const double VERTICAL_STEER_FADE_BOTTOM = 20;

        // nor does it steer while the braking needs more than this share of the most thrust: tilting would take from the braking
        private const double VERTICAL_STEER_MAX_LOAD = 0.9;

        // The horizontal velocity the vertical phase flies to reach the target as it lands: the offset over the time left at the
        // descent speed, at most VERTICAL_STEER_MAX of it, faded out near the ground. Zero without a target.
        private Vector3d VerticalSteerVelocity(double accel)
        {
            double down = -VesselState.SpeedVertical;
            double alt = VesselState.AltitudeTrue;
            if (!HasSteerTarget || down < 1 || alt <= VERTICAL_STEER_FADE_BOTTOM) return Vector3d.zero;
            if (accel > VERTICAL_STEER_MAX_LOAD * VesselState.MaxThrustAcceleration) return Vector3d.zero;

            Vector3d wanted = TargetOffsetFrom(VesselState.CoM) * (down / alt);
            double max = VERTICAL_STEER_MAX * down;
            if (wanted.magnitude > max) wanted = wanted.normalized * max;
            return wanted * Clamp01((alt - VERTICAL_STEER_FADE_BOTTOM) / (VERTICAL_STEER_FADE_TOP - VERTICAL_STEER_FADE_BOTTOM));
        }

        // The share of the most thrust, for a braking without drag, from which the vertical phase counts less and less on the drag, down
        // to none at full thrust. The drag fades as the vessel slows down, and the engines then have to give the whole braking.
        private const double VERTICAL_DRAG_MAX_LOAD = 0.9;

        private void TickFinalDescent()
        {
            double v2 = VesselState.SurfaceVelocity.sqrMagnitude;
            double g = Vessel.graviticAcceleration.magnitude;
            double h = VerticalBrakingHeight();
            double vf = TouchdownSpeed;

            double braking = 0.5 * (v2 - vf * vf) / h;
            double needed = g + braking;

            // With the drag on top of a full braking thrust, a long vertical phase would slow down far too early and hang on its engines.
            double load = needed / VesselState.MaxThrustAcceleration;
            double dragShare = Clamp01((1 - load) / (1 - VERTICAL_DRAG_MAX_LOAD));
            double accel = needed - dragShare * VesselState.DragAcceleration;

            if (Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Up) >= -1.0)
            {
                Core.Attitude.AttitudeTo(Vector3d.up, AttitudeReference.SURFACE_NORTH, this);
                _verticalUpright = true;
            }
            else if (!_verticalUpright)
            {
                // against the velocity error: against the surface velocity, as OnEnterFinalDescent set, when there is no steering
                Vector3d steer = VerticalSteerVelocity(accel);
                if (steer != Vector3d.zero)
                    Core.Attitude.AttitudeTo(-(VesselState.SurfaceVelocity - steer), AttitudeReference.INERTIAL_COT, this);
                else
                    Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, this);
            }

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
    }
}
