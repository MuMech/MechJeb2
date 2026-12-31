/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    public enum TakeoffPhase
    {
        /// <summary>The engines start to push against the brakes.</summary>
        CHECK,
        ROLL,

        /// <summary>The nose comes up, until the wheels leave the ground.</summary>
        ROTATE,
        CLIMB_OUT,

        /// <summary>The engine died in the climb, or can't hold the plane up: it lands straight ahead.  It climbs on if the engine comes back.</summary>
        COMES_DOWN,

        /// <summary>High enough for the holds.</summary>
        DONE,

        /// <summary>Broken off: it brakes on the runway.</summary>
        ABORT,
        STOPPED
    }

    /// <summary>Why a takeoff was broken off.</summary>
    public enum AbortReason
    {
        NONE,
        NO_THRUST,
        TOO_SLOW,
        ENGINE_DIED,
        BESIDE_THE_LINE,
        DOES_NOT_LIFT,
        ASKED
    }

    /// <summary>Takes off along a runway: full throttle on the middle line, the nose up at the right speed, and a climb straight on.</summary>
    public sealed class Takeoff : IPlaneProcedure
    {
        /// <summary>Over the stall speed.</summary>
        private const double ROTATION_SPEED = 1.1;
        private const double SAFE_SPEED     = 1.2;
        private const double CLIMB_SPEED    = 1.6;

        /// <summary>The nose stays this far under the angle at which the tail touches [rad].</summary>
        private static readonly double _tailMargin = Deg2Rad(2);

        private static readonly double _rotationRate = Deg2Rad(3);

        private const double CHECK_THROTTLE = 0.3;

        /// <summary>The engines respond when they give this share of the thrust of that throttle, before this time is over [s].</summary>
        private const double RESPONSE_SHARE = 0.7;
        private const double LONGEST_CHECK  = 20;

        /// <summary>The thrust still rises as long as it goes up by this share of the full one in that time [s].</summary>
        private const double RISING_SHARE = 0.01;
        private const double RISING_TIME  = 3;

        /// <summary>The acceleration is looked at when the plane reaches this share of the rotation speed, or after this time [s].</summary>
        private const double LOOK_AT_SPEED = 0.3;
        private const double LONGEST_START = 40;

        /// <summary>The least acceleration there, over what the thrust alone would give.</summary>
        private const double LEAST_ACCELERATION = 0.5;

        /// <summary>An engine has died when the full thrust falls below this share of itself in one step.</summary>
        private const double SUDDEN_LOSS = 0.8;

        /// <summary>A plane whose nose is still down this long after the rotation speed may not be able to lift it [s].</summary>
        private const double TIME_TO_LIFT_THE_NOSE = 6;

        /// <summary>The nose counts as down below this share of the way up.</summary>
        private const double NOSE_IS_UP = 0.5;

        /// <summary>A plane that rolls away from the line gives up this far from it, over the width of the runway.</summary>
        private const double FARTHEST_ASIDE = 0.25;

        /// <summary>The same for a plane that turns away from the line by this much, once it is fast enough to steer [m/s].</summary>
        private static readonly double _turnsAway = Deg2Rad(5);
        private const double FAST_ENOUGH_TO_STEER = 10;

        /// <summary>What the brakes are trusted with [m/s²].</summary>
        private const double BRAKING = 2;

        /// <summary>The runway counts as short when the plane needs more than this share of it.</summary>
        private const double SHORT_SHARE = 0.85;

        /// <summary>Without a touch of the wheels for this long, the plane flies [s].</summary>
        private const double AIR_TIME = 0.5;

        private const double GEAR_UP_HEIGHT = 15;
        private const double DONE_HEIGHT    = 300;

        /// <summary>
        ///     The share of the spare thrust that goes into the climb at the safe speed.  The rest is for more speed.  All of it is for
        ///     the climb at this much above the safe speed.
        /// </summary>
        private const double SHARE_FOR_CLIMB  = 0.5;
        private const double ALL_FOR_CLIMB_AT = 0.15;
        private static readonly double _steepestClimb    = Deg2Rad(12);
        private static readonly double _shallowestClimb  = Deg2Rad(1);
        private static readonly double _bankInClimb      = Deg2Rad(15);
        private static readonly double _bankNearTheGround = Deg2Rad(5);

        /// <summary>Some physics steps, so that a single bad one isn't it: after that long without thrust the engine is dead [s].</summary>
        private const double TIME_TO_DIE = 0.1;

        /// <summary>
        ///     It counts again when it runs for this long.  An engine that only coughs doesn't, and the plane has the speed for a climb as
        ///     long as it dives [s].
        /// </summary>
        private const double TIME_TO_COME_BACK = 1;

        /// <summary>
        ///     A plane that can't hold the speed of its climb for this long, level and at full thrust, won't climb any more.  The pull of
        ///     the lift-off and flaps that go in cost speed for less long [s].
        /// </summary>
        private const double TIME_TOO_WEAK = 5;

        /// <summary>
        ///     An engine that was too weak has to give this much more before the plane climbs again.  In a dive the wings carry less, so
        ///     that the same thrust looks like enough.
        /// </summary>
        private const double STRONGER_AGAIN = 1.1;

        /// <summary>No plane flies this slowly: after some seconds it lies in the water or on its belly [m/s], [s].</summary>
        private const double SPEED_AT_REST = 5;
        private const double TIME_AT_REST  = 3;

        private readonly Runway            _runway;
        private readonly PathFollower      _follower = new PathFollower();
        private readonly DownStraightAhead _wayDown;

        private Rollout _rollout = new Rollout();

        /// <summary>It has left the ground and come down again.</summary>
        private bool _hasComeDown;

        /// <summary>The full thrust that wasn't enough for the climb [kN].</summary>
        private double _tooLittleThrust;

        /// <summary>On the way down: for how long it has hardly moved [s].</summary>
        private double _restTime;

        /// <summary>In the climb: for how long the engine gives no thrust, and for how long it runs without a break [s].</summary>
        private double _deadTime, _runningTime;

        /// <summary>For how long full thrust hasn't been enough to hold the speed of the climb [s].</summary>
        private double _weakTime;

        private bool   _started;
        private double _startOfPhase;
        private double _highestThrust;
        private double _lastRise;
        private double _standingPitch;
        private double _lastFullThrust;
        private double _airTime;
        private double _climbAngle;
        private bool   _hasLooked;

        /// <param name="runway">In the direction of the takeoff.  The plane may stand anywhere on it.</param>
        public Takeoff(Runway runway)
        {
            _runway  = runway;
            _wayDown = new DownStraightAhead(runway);
        }

        public TakeoffPhase Phase  { get; private set; } = TakeoffPhase.CHECK;
        public AbortReason  Reason { get; private set; } = AbortReason.NONE;

        /// <summary>Equivalent airspeeds [m/s].  They mean nothing until the plane rolls at a tenth of them.</summary>
        public double RotationSpeed { get; private set; }
        public double SafeSpeed { get; private set; }

        /// <summary>The equivalent airspeed that the climb is flown at [m/s].</summary>
        private double ClimbSpeed => CLIMB_SPEED / SAFE_SPEED * SafeSpeed;

        /// <summary>The plane needs most of the runway, or more than there is.  A warning: it goes on.</summary>
        public bool RunwayIsShort { get; private set; }

        private PlaneConfiguration _configuration = new PlaneConfiguration { GearDown = true };
        public  PlaneConfiguration? Configuration => _configuration;

        public bool IsNearTheGround => Phase != TakeoffPhase.DONE && (Phase != TakeoffPhase.CLIMB_OUT || _configuration.GearDown);

        public void Restart() { }

        /// <summary>Stops the plane on the runway.  Too late once it has left the ground.</summary>
        public void Abort()
        {
            bool isOnTheGround = Phase == TakeoffPhase.CHECK || Phase == TakeoffPhase.ROLL || Phase == TakeoffPhase.ROTATE;
            if (isOnTheGround)
                BreakOff(AbortReason.ASKED);
        }

        public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            targets.ProcedureMovesFlaps = true;
            if (!_started)
                Start(state);

            FindSpeeds(state, autopilot);
            _follower.Update(state, autopilot.TurnLead, ref targets);

            switch (Phase)
            {
                case TakeoffPhase.CHECK:
                    CheckTheEngines(state, ref targets);
                    break;
                case TakeoffPhase.ROLL:
                    Roll(state, autopilot, ref targets);
                    break;
                case TakeoffPhase.ROTATE:
                    Rotate(state, autopilot, ref targets);
                    break;
                case TakeoffPhase.CLIMB_OUT:
                case TakeoffPhase.DONE:
                    ClimbOut(state, autopilot, ref targets);
                    break;
                case TakeoffPhase.COMES_DOWN:
                    ComeDown(state, autopilot, ref targets);
                    break;
                default:
                    Stop(state, autopilot, ref targets);
                    break;
            }

            _lastFullThrust = state.FullThrust;
        }

        private void Start(in PlaneState state)
        {
            _started        = true;
            _startOfPhase   = state.Time;
            _highestThrust  = 0;
            _lastFullThrust = state.FullThrust;

            const double PAST_THE_ENDS = 20000;
            V3 before = _runway.PlaceAt(Min(_runway.Along(state.Place), 0) - 100);
            V3 after = _runway.PlaceAt(_runway.Length + PAST_THE_ENDS);
            _follower.Start(new[] { PathLeg.Line(before, after) });
        }

        /// <summary>
        ///     The model works the stall speed out from the lift at the present speed.  A plane that hardly moves has none to speak of,
        ///     and the speeds then come out low, but always well above the present one.
        /// </summary>
        private void FindSpeeds(in PlaneState state, PlaneAutopilot autopilot)
        {
            autopilot.Model.AngleAtGround = autopilot.Undercarriage.TailAngle - _tailMargin;
            bool changes = Phase == TakeoffPhase.CHECK || Phase == TakeoffPhase.ROLL || Phase == TakeoffPhase.ROTATE;
            if (!changes)
                return;

            double toEquivalent = ToEquivalent(state);
            double stallSpeed = autopilot.Model.StallSpeed * toEquivalent;
            double tailSpeed = autopilot.Model.SpeedAtGroundAngle * toEquivalent;
            RotationSpeed = Max(ROTATION_SPEED * stallSpeed, tailSpeed);
            SafeSpeed     = Max(SAFE_SPEED * stallSpeed, SAFE_SPEED / ROTATION_SPEED * tailSpeed);
        }

        private static double ToEquivalent(in PlaneState state) => Sqrt(state.Density / AirState.REFERENCE_DENSITY);

        private static double GroundSpeed(in PlaneState state) => Sqrt(state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y);

        private static double EquivalentSpeed(in PlaneState state) => state.Velocity.magnitude * ToEquivalent(state);

        private static double PitchAngle(in PlaneState state) => SafeAsin(-(state.Attitude * V3.forward).z);

        private double RunwayLeft(in PlaneState state) => _runway.Length - _runway.Along(state.Place);

        // ---- on the ground ----

        private void CheckTheEngines(in PlaneState state, ref GuidanceTargets targets)
        {
            _standingPitch = PitchAngle(state);
            KeepTheNoseDown(ref targets);
            targets.Throttle           = CHECK_THROTTLE;
            _configuration.WheelBrakes = 1;

            bool respond = state.FullThrust > 0 && state.Thrust > RESPONSE_SHARE * CHECK_THROTTLE * state.FullThrust;
            if (respond)
                GoTo(TakeoffPhase.ROLL, state);
            else if (state.Time - _startOfPhase > LONGEST_CHECK && !IsThrustRising(state))
                BreakOff(AbortReason.NO_THRUST);
        }

        /// <summary>Large turbofans take half a minute.</summary>
        private bool IsThrustRising(in PlaneState state)
        {
            if (state.Thrust > _highestThrust + RISING_SHARE * state.FullThrust)
            {
                _highestThrust = state.Thrust;
                _lastRise      = state.Time;
            }

            return state.Time - _lastRise < RISING_TIME;
        }

        private void KeepTheNoseDown(ref GuidanceTargets targets)
        {
            targets.OnWheels       = true;
            targets.SpeedMode      = SpeedMode.OFF;
            targets.PitchAngle     = _standingPitch;
            targets.PitchRateLimit = _rotationRate;
        }

        private void Roll(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            KeepTheNoseDown(ref targets);
            targets.Throttle           = 1;
            _configuration.WheelBrakes = 0;

            LookAtTheAcceleration(state);

            // what they do can't be told before there is some air to measure it in
            if (_hasLooked)
                autopilot.Flaps.PutOut(state.Velocity.magnitude);
            if (Phase == TakeoffPhase.ROLL && !IsRollingWell(state))
                return;
            if (Phase == TakeoffPhase.ROLL && EquivalentSpeed(state) > RotationSpeed)
                GoTo(TakeoffPhase.ROTATE, state);
        }

        /// <summary>Once, early in the roll: brakes that hold, a wheel that is stuck, or a hill.</summary>
        private void LookAtTheAcceleration(in PlaneState state)
        {
            if (_hasLooked)
                return;

            bool isFastEnough = EquivalentSpeed(state) > LOOK_AT_SPEED * RotationSpeed;
            bool tookTooLong = state.Time - _startOfPhase > LONGEST_START;
            if (!isFastEnough && !tookTooLong)
                return;

            _hasLooked = true;
            double acceleration = AccelerationAlong(state);
            double expected = state.Thrust / state.Mass;
            if (tookTooLong || acceleration < LEAST_ACCELERATION * expected)
            {
                BreakOff(AbortReason.TOO_SLOW);
                return;
            }

            double speed = GroundSpeed(state);
            double safeSpeed = SafeSpeed / ToEquivalent(state);
            double distance = (safeSpeed * safeSpeed - speed * speed) / (2 * Max(acceleration, 0.1));
            RunwayIsShort = distance > SHORT_SHARE * RunwayLeft(state);
        }

        private static double AccelerationAlong(in PlaneState state)
        {
            V3 along = state.Velocity.safeNormalized;
            V3 force = state.Attitude * state.SpecificForce;
            return V3.Dot(force, along) + state.Gravity * along.z;
        }

        private bool IsRollingWell(in PlaneState state)
        {
            bool engineDied = state.FullThrust <= 0 || state.FullThrust < SUDDEN_LOSS * _lastFullThrust;
            if (engineDied)
                BreakOff(AbortReason.ENGINE_DIED);
            else if (IsLeavingTheRunway(state))
                BreakOff(AbortReason.BESIDE_THE_LINE);
            return Phase == TakeoffPhase.ROLL;
        }

        private bool IsLeavingTheRunway(in PlaneState state)
        {
            double across = _runway.Across(state.Place);
            double courseError = ClampPi(Atan2(state.Velocity.y, state.Velocity.x) - _runway.Course(state.Place));
            bool goesFartherAway = across * courseError > 0;
            bool isFarAside = Abs(across) > FARTHEST_ASIDE * _runway.Width;
            bool turnsAway = Abs(courseError) > _turnsAway && GroundSpeed(state) > FAST_ENOUGH_TO_STEER;
            return goesFartherAway && (isFarAside || turnsAway);
        }

        private void Rotate(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            targets.OnWheels       = true;
            targets.SpeedMode      = SpeedMode.OFF;
            targets.Throttle       = 1;
            targets.PitchAngle     = Min(autopilot.Model.HighestAngle, autopilot.Model.AngleAtGround);
            targets.PitchRateLimit = _rotationRate;

            _airTime = state.WheelsTouch ? 0 : _airTime + state.Step;
            if (_airTime > AIR_TIME)
            {
                _climbAngle = _shallowestClimb;
                GoTo(TakeoffPhase.CLIMB_OUT, state);
                return;
            }

            double wayUp = targets.PitchAngle - _standingPitch;
            bool noseIsDown = PitchAngle(state) < _standingPitch + NOSE_IS_UP * wayUp;
            bool shouldBeUp = state.Time - _startOfPhase > TIME_TO_LIFT_THE_NOSE;
            double speed = GroundSpeed(state);
            double wayToStop = speed * speed / (2 * BRAKING);
            bool mustStopNow = wayToStop > RunwayLeft(state);
            if (state.WheelsTouch && state.FullThrust <= 0)
                BreakOff(AbortReason.ENGINE_DIED);
            else if (shouldBeUp && noseIsDown && mustStopNow)
                BreakOff(AbortReason.DOES_NOT_LIFT);
            else if (shouldBeUp && RunwayLeft(state) < 0)
                BreakOff(AbortReason.DOES_NOT_LIFT);
        }

        private void Stop(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            if (HasBounced(state))
            {
                FlareAgain(state, autopilot, ref targets);
                return;
            }

            // the drag isn't known here, and the brakes may be pressed harder as the plane slows down: it stops earlier than this
            double speed = GroundSpeed(state);
            double hardestBraking = Rollout.HardestBraking(speed, state.Mass, state.Gravity, autopilot.Undercarriage);
            double shortestStop = speed * speed / (2 * hardestBraking);
            _rollout.Update(state, RunwayLeft(state), shortestStop, autopilot.Undercarriage, ref targets, ref _configuration);
            targets.PitchAngle = _standingPitch;

            // the rudder alone brings it back then
            targets.WheelsStraight = Reason == AbortReason.BESIDE_THE_LINE;
            if (_rollout.HasStopped)
                Phase = TakeoffPhase.STOPPED;
        }

        private bool HasBounced(in PlaneState state)
        {
            // the height over the ground alone can be wrong for a step, while the wheels roll
            bool isInTheAir = state.WheelHeight > StopOnTheRunway.BOUNCE_HEIGHT && !state.WheelsTouch;
            return _hasComeDown && isInTheAir && Phase == TakeoffPhase.ABORT;
        }

        /// <summary>The brakes and the reversed thrust are off again.</summary>
        private void FlareAgain(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            _rollout       = new Rollout();
            _configuration = new PlaneConfiguration { GearDown = true };
            GoTo(TakeoffPhase.COMES_DOWN, state);
            ComeDown(state, autopilot, ref targets);
        }

        // ---- in the air ----

        private void ClimbOut(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            bool isLow = state.WheelHeight < GEAR_UP_HEIGHT && _configuration.GearDown;
            autopilot.Limits.Bank = Min(autopilot.Limits.Bank, isLow ? _bankNearTheGround : _bankInClimb);

            targets.Vertical   = VerticalMode.CLIMB_ANGLE;
            targets.ClimbAngle = ClimbAngle(state);
            targets.Throttle   = 1;
            targets.SpeedMode  = isLow ? SpeedMode.OFF : SpeedMode.EQUIVALENT;
            targets.Speed      = ClimbSpeed;

            if (!isLow)
            {
                _configuration.GearDown = false;
                autopilot.Flaps.TakeIn(state.Velocity.magnitude);

                // from here on it speeds up to fly without them
                double safeWithoutFlaps = SAFE_SPEED * autopilot.Flaps.StallSpeedWithout * ToEquivalent(state);
                SafeSpeed = Max(SafeSpeed, safeWithoutFlaps);
            }

            if (state.WheelHeight > DONE_HEIGHT)
                Phase = TakeoffPhase.DONE;
            else if (HasLostItsEngine(state) || IsTooWeakToClimb(state))
                StartToComeDown(state);
        }

        private bool HasLostItsEngine(in PlaneState state)
        {
            WatchTheEngine(state);
            return _deadTime > TIME_TO_DIE;
        }

        private void WatchTheEngine(in PlaneState state)
        {
            bool runs = state.FullThrust > 0;
            _deadTime    = runs ? 0 : _deadTime + state.Step;
            _runningTime = runs ? _runningTime + state.Step : 0;
        }

        private bool IsTooWeakToClimb(in PlaneState state)
        {
            // a faster plane has more drag, and may well climb once it has slowed down
            bool isAtItsClimbSpeed = EquivalentSpeed(state) < ClimbSpeed;
            bool losesSpeed = isAtItsClimbSpeed && SustainedClimb(state) < 0;
            _weakTime = losesSpeed ? _weakTime + state.Step : 0;
            return _weakTime > TIME_TOO_WEAK;
        }

        /// <summary>The engine runs again, and is strong enough for the climb.</summary>
        private bool CanClimbAgain(in PlaneState state)
        {
            WatchTheEngine(state);
            bool isStronger = state.FullThrust > STRONGER_AGAIN * _tooLittleThrust;
            return isStronger && _runningTime > TIME_TO_COME_BACK && SustainedClimb(state) > _shallowestClimb;
        }

        private void StartToComeDown(in PlaneState state)
        {
            _wayDown.Start();
            _weakTime        = 0;
            _restTime        = 0;
            _tooLittleThrust = state.FullThrust;
            GoTo(TakeoffPhase.COMES_DOWN, state);
        }

        private void ComeDown(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            double touchdownSpeed = FinalWithEngine.TOUCHDOWN_SPEED * autopilot.Model.StallSpeed * ToEquivalent(state);
            _wayDown.Fly(state, autopilot, touchdownSpeed, ref targets, ref _configuration);
            if (_wayDown.IsDown)
            {
                _hasComeDown = true;
                BreakOff(AbortReason.ENGINE_DIED);
            }
            else if (LiesStill(state))
            {
                Reason = AbortReason.ENGINE_DIED;
                Phase  = TakeoffPhase.STOPPED;
            }
            else if (CanClimbAgain(state) && !_wayDown.Flares)
                GoTo(TakeoffPhase.CLIMB_OUT, state);
        }

        /// <summary>In the water or on its belly, where no wheel touches.</summary>
        private bool LiesStill(in PlaneState state)
        {
            bool hardlyMoves = state.Velocity.magnitude < SPEED_AT_REST;
            _restTime = hardlyMoves ? _restTime + state.Step : 0;
            return _restTime > TIME_AT_REST;
        }

        /// <summary>A share of what the thrust could hold.  It changes slowly, as the pull for a steeper climb costs speed too.</summary>
        private double ClimbAngle(in PlaneState state)
        {
            const double FILTER = 2;
            double aboveSafeSpeed = EquivalentSpeed(state) / SafeSpeed - 1;
            double share = SHARE_FOR_CLIMB + (1 - SHARE_FOR_CLIMB) * Clamp01(aboveSafeSpeed / ALL_FOR_CLIMB_AT);
            double wanted = Clamp(share * SustainedClimb(state), _shallowestClimb, _steepestClimb);
            _climbAngle += (wanted - _climbAngle) * Min(state.Step / FILTER, 1);
            return _climbAngle;
        }

        /// <summary>The climb angle at which full thrust would hold the present speed, below 0 when it is too weak for level flight.</summary>
        private static double SustainedClimb(in PlaneState state)
        {
            var flight = new FlightAngles(state);
            double notUsedYet = (state.FullThrust - state.Thrust) / (state.Mass * state.Gravity);
            return SafeAsin(Clamp(notUsedYet + flight.Excess, -1, 1));
        }

        private void GoTo(TakeoffPhase phase, in PlaneState state)
        {
            Phase         = phase;
            _startOfPhase = state.Time;
        }

        private void BreakOff(AbortReason reason)
        {
            Reason = reason;
            Phase  = TakeoffPhase.ABORT;
        }
    }
}
