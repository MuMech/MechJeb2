/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>From the touchdown to a stop on the middle line: the nose comes down gently, then the brakes come on.</summary>
    public sealed class Rollout
    {
        /// <summary>From the touchdown until the brakes are on [s].</summary>
        public const double TIME_TO_BRAKE = 4;

        /// <summary>
        ///     The share of the hardest braking that a landing counts on: the brakes follow with a delay, and at a high speed the lift
        ///     takes more weight off the wheels than <see cref="HardestBraking" /> counts.
        /// </summary>
        public const double SHARE_OF_BRAKES = 0.9;

        /// <summary>
        ///     The nose is as low as it goes when it has come no lower for this long [s].  A broken nose wheel never tells that it touches,
        ///     and the plane has to brake all the same.  Right after the touchdown the nose can stay up for about 1 s.
        /// </summary>
        public const double NOSE_STOPS_TIME = 1.5;

        private const double SLOWEST_TO_STEER = 5;

        /// <summary>The plane stops in this share of the runway that is left.</summary>
        private const double SHARE_TO_STOP_IN = 0.8;

        /// <summary>It brakes at least this hard, not to roll for minutes on a long runway [m/s²].</summary>
        private const double LEAST_BRAKING = 2;

        /// <summary>And at most this hard, even if the runway is too short: planes spin round under hard braking [m/s²].</summary>
        private const double MOST_BRAKING = 5;

        /// <summary>How fast the brakes go to the wanted deceleration: a share per second, for each m/s² missing.</summary>
        private const double BRAKE_GAIN = 0.3;

        /// <summary>
        ///     The most that wheels brake at a high speed, over the weight they carry.  Every plane has such a limit: braking moves weight
        ///     from the main wheels to the nose wheel, whose grip then turns the plane round, and the nose swings more each time until it
        ///     spins.  Where the limit lies depends on the plane.  This is a careful value for all of them, measured in the game on one,
        ///     light and heavy: it rolls straight at 0.20, and spins at 0.24 and 0.34.
        /// </summary>
        private const double BRAKING_OVER_LOAD = 0.2;

        /// <summary>The share of the weight that is on each kind of wheel.  The rest is lift.</summary>
        private const double WEIGHT_ON_MAIN = 0.8;
        private const double WEIGHT_ON_NOSE = 0.15;

        /// <summary>The most the brakes are pressed at a high speed as long as their force isn't known.</summary>
        private const double MOST_WHEN_UNKNOWN = 0.5;

        /// <summary>From this speed on those limits hold [m/s].</summary>
        private const double FAST = 100;

        /// <summary>Below this one the brakes may be pressed fully [m/s].</summary>
        private const double SLOW = 60;

        /// <summary>Above this equivalent airspeed the engines may be reversed [m/s].</summary>
        private const double SLOWEST_REVERSE = 40;

        private static readonly double _nosePitchRate = Deg2Rad(2);

        /// <summary>A plane that stands with its nose lower than this doesn't ease it down to level.</summary>
        private static readonly double _standsNoseLow = Deg2Rad(-1);

        /// <summary>
        ///     One that stands with its nose higher than this has a tail wheel.  The wheels ahead of its centre of mass count as nose wheels,
        ///     and its nose must not go below level.
        /// </summary>
        private static readonly double _standsNoseHigh = Deg2Rad(5);

        /// <summary>The nose can rest on the ground up to this much above the angle that the plane stands at.</summary>
        private static readonly double _nearStanding = Deg2Rad(2);

        /// <summary>Below this the nose is level, and if the nose wheel doesn't touch yet, it is still in the air.</summary>
        private static readonly double _noseIsLevel = Deg2Rad(0.2);

        /// <summary>As a target it is never reached: the nose goes down at its usual rate until the ground holds it.</summary>
        private static readonly double _downToTheGround = Deg2Rad(-90);

        /// <summary>The nose has come lower when it is lower by this.</summary>
        private static readonly double _comesLower = Deg2Rad(0.05);

        /// <summary>The brakes press a nose that rests down by less than this: some centimetres on the length of a plane.</summary>
        private static readonly double _pressedDown = Deg2Rad(0.5);

        /// <summary>What it leaves of the runway when the brakes are strong enough, by the speed at which it begins [m].</summary>
        private double _margin;

        private double _lastSpeed;
        private double _brakes, _noseBrakes;
        private double _deceleration;
        private bool   _started;

        private double _lowestPitch = double.PositiveInfinity;
        private double _timeNotLower;

        /// <summary>Where the nose came to rest [rad].</summary>
        private double _restsAt;

        private bool   _noseGoesToTheGround;

        /// <summary>The nose doesn't come lower any more, though the nose wheel hasn't touched.</summary>
        private bool _noseRests;

        public bool HasStopped { get; private set; }

        /// <summary>Sets everything but the course.</summary>
        /// <param name="state"></param>
        /// <param name="runwayLeft">[m]</param>
        /// <param name="shortestStop">What the plane needs from here with its brakes as hard as they may go [m].</param>
        /// <param name="wheels"></param>
        /// <param name="targets"></param>
        /// <param name="configuration"></param>
        public void Update(in PlaneState state, double runwayLeft, double shortestStop, in Undercarriage wheels,
            ref GuidanceTargets targets, ref PlaneConfiguration configuration)
        {
            double speed = Sqrt(state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y);
            if (!_started)
                _margin = TouchdownPrediction.StopMargin(speed);
            MeasureDeceleration(state.Step, speed);

            V3 nose = state.Attitude * V3.forward;
            double pitchAngle = SafeAsin(-nose.z);
            LetTheNoseDown(state, pitchAngle, wheels);
            WatchForRest(state, speed, pitchAngle, wheels);
            bool noseIsDown = state.NoseWheelTouches || _noseRests;

            targets.OnWheels       = true;
            targets.SpeedMode      = SpeedMode.OFF;
            targets.PitchAngle     = _noseGoesToTheGround && state.WheelsTouch ? _downToTheGround : 0;
            targets.PitchRateLimit = _nosePitchRate;
            targets.NoseRests      = _noseRests;

            HasStopped = speed < SLOWEST_TO_STEER;
            if (HasStopped)
                _brakes = 1;
            else if (noseIsDown)
                Brake(state.Step, speed, runwayLeft - _margin, shortestStop, state.Mass * state.Gravity, wheels);

            configuration.WheelBrakes            = _brakes;
            configuration.NoseWheelBrakes        = _noseBrakes;
            configuration.Airbrakes              = 1;
            configuration.SplitRuddersStayClosed = false;
            configuration.ReverseThrust          = noseIsDown && EquivalentSpeed(state, speed) > SLOWEST_REVERSE;

            // the engines take a moment to turn their thrust round
            targets.Throttle = configuration.ReverseThrust && state.ThrustIsReversed ? 1 : 0;
        }

        /// <summary>
        ///     The nose eases down to level.  A plane that stands lower has to let it go on down: held level, its nose wheel stays in the
        ///     air until the elevator is too slow to hold it, and the brakes wait for that.
        /// </summary>
        private void LetTheNoseDown(in PlaneState state, double pitchAngle, in Undercarriage wheels)
        {
            bool standsOnATailWheel = wheels.StandingAngle > _standsNoseHigh;
            if (standsOnATailWheel)
                return;

            bool standsNoseLow = wheels.StandingAngle < _standsNoseLow;
            bool hangsInTheAir = state.WheelsTouch && pitchAngle < _noseIsLevel;
            if (standsNoseLow || hangsInTheAir || state.NoseWheelTouches)
                _noseGoesToTheGround = true;
        }

        /// <summary>
        ///     Finds whether the nose rests on the ground without its wheel.  A nose that is still high doesn't, even if it stands still: a
        ///     bump throws it up, and the air can hold it there.
        /// </summary>
        private void WatchForRest(in PlaneState state, double speed, double pitchAngle, in Undercarriage wheels)
        {
            if (!state.WheelsTouch)
            {
                _lowestPitch  = double.PositiveInfinity;
                _timeNotLower = 0;
                _noseRests    = false;
                return;
            }

            // the wheels roll along the ground, so the path has its slope
            double slope = Atan2(-state.Velocity.z, speed);
            bool isLow = pitchAngle < wheels.StandingAngle + slope + _nearStanding;

            // a nose that a bump throws up comes down anew
            if (!isLow)
                _lowestPitch = double.PositiveInfinity;
            bool comesLower = pitchAngle < _lowestPitch - _comesLower;
            if (comesLower)
                _lowestPitch = pitchAngle;

            bool standsStill = isLow && !comesLower && !state.NoseWheelTouches;
            _timeNotLower = standsStill ? _timeNotLower + state.Step : 0;
            bool comesToRest = _timeNotLower > NOSE_STOPS_TIME;
            if (comesToRest && !_noseRests)
                _restsAt = pitchAngle;

            // the brakes press it down, and it comes up again
            bool isStillThere = isLow && !state.NoseWheelTouches && pitchAngle > _restsAt - _pressedDown;
            _noseRests = comesToRest || (_noseRests && isStillThere);
        }

        private void MeasureDeceleration(double step, double speed)
        {
            const double FILTER = 0.3;
            if (_started)
                _deceleration += ((_lastSpeed - speed) / step - _deceleration) * Min(step / FILTER, 1);
            _started   = true;
            _lastSpeed = speed;
        }

        private void Brake(double step, double speed, double lengthToStopIn, double shortestStop, double weight, in Undercarriage wheels)
        {
            double needed = speed * speed / (2 * SHARE_TO_STOP_IN * Max(lengthToStopIn, 1));
            double wanted = Clamp(needed, LEAST_BRAKING, MOST_BRAKING);

            // The drag slows a fast plane down hard enough, but not for long: weak brakes couldn't make up for it later.  When their force
            // isn't known, neither is the shortest stop.
            bool needsAllItsBrakes = HasBrakes(wheels) && shortestStop >= lengthToStopIn;
            if (needsAllItsBrakes)
                wanted = MOST_BRAKING;

            double most = MostPressed(speed, WEIGHT_ON_MAIN * weight, wheels.MainBrakingForce);
            double mostOfNose = MostPressed(speed, WEIGHT_ON_NOSE * weight, wheels.NoseBrakingForce);

            double both = _brakes + _noseBrakes + BRAKE_GAIN * (wanted - _deceleration) * step;
            _brakes     = Clamp(both, 0, most);
            _noseBrakes = Clamp(both - most, 0, mostOfNose);
        }

        /// <summary>How hard the brakes can slow a plane down at a speed [m/s²].</summary>
        public static double HardestBraking(double speed, double mass, double gravity, in Undercarriage wheels)
        {
            double weight = mass * gravity;
            double ofMain = MostPressed(speed, WEIGHT_ON_MAIN * weight, wheels.MainBrakingForce) * wheels.MainBrakingForce;
            double ofNose = MostPressed(speed, WEIGHT_ON_NOSE * weight, wheels.NoseBrakingForce) * wheels.NoseBrakingForce;
            return Min((ofMain + ofNose) / mass, MOST_BRAKING);
        }

        /// <summary>
        ///     From the touchdown to a stop with the brakes as hard as they may go, and the drag [m].  Infinity without brakes.  On a
        ///     long runway the plane brakes more gently and stops later.  Reversed thrust isn't counted.
        /// </summary>
        /// <param name="speed">At the touchdown, over the ground [m/s].</param>
        /// <param name="height">Of the runway [m].</param>
        /// <param name="slope">How much the runway rises for each metre along it.</param>
        /// <param name="table">Prepared, for the plane with its flaps as they are on the ground.</param>
        /// <param name="wheels"></param>
        public static double LengthToStop(double speed, double height, double slope, GlideTable table, in Undercarriage wheels)
        {
            // on average, while the nose comes down
            const double LOAD_BEFORE_BRAKES = 0.5;

            double slowingAtFirst = Drag(speed, height, LOAD_BEFORE_BRAKES, table) + slope * table.Gravity;
            double speedWithBrakes = Max(speed - slowingAtFirst * TIME_TO_BRAKE, 0);
            double lengthBefore = 0.5 * (speed + speedWithBrakes) * TIME_TO_BRAKE;
            return lengthBefore + LengthWithBrakes(speedWithBrakes, height, slope, table, wheels);
        }

        /// <summary>The same from the moment when the brakes are on [m].</summary>
        /// <param name="speed">At that moment, over the ground [m/s].</param>
        /// <param name="height">Of the runway [m].</param>
        /// <param name="slope">How much the runway rises for each metre along it.</param>
        /// <param name="table">Prepared, for the plane with its flaps as they are on the ground.</param>
        /// <param name="wheels"></param>
        public static double LengthWithBrakes(double speed, double height, double slope, GlideTable table, in Undercarriage wheels)
        {
            const double SPEED_STEP = 5;

            if (!HasBrakes(wheels))
                return double.PositiveInfinity;

            // the brakes may be pressed harder as the plane slows down, and the drag gets less
            double pullOfSlope = slope * table.Gravity;
            double length = 0;
            double faster = speed;
            while (faster > 0)
            {
                double slower = Max(faster - SPEED_STEP, 0);
                double middle = 0.5 * (faster + slower);
                double equivalentSpeed = table.EquivalentSpeed(height, middle);
                double airbrakes = table.BrakesOverWeight(height, equivalentSpeed) * table.Gravity;
                double drag = Drag(middle, height, 0, table);
                double wheelsOff = drag + airbrakes + pullOfSlope;
                double wheelBrakes = SHARE_OF_BRAKES * HardestBraking(middle, table.Mass, table.Gravity, wheels);

                // the wheel brakes are eased when all of it together slows the plane down harder than it may
                double wheelsOn = Min(wheelsOff + wheelBrakes, MOST_BRAKING);
                double deceleration = Max(wheelsOff, wheelsOn);
                if (deceleration <= 0)
                    return double.PositiveInfinity;

                length += (faster * faster - slower * slower) / (2 * deceleration);
                faster =  slower;
            }

            return length;
        }

        /// <summary>How hard the air slows down a plane with its gear down and its airbrakes shut [m/s²].</summary>
        /// <param name="speed">[m/s]</param>
        /// <param name="height">[m]</param>
        /// <param name="load">What the wings carry, over the weight.</param>
        /// <param name="table"></param>
        private static double Drag(double speed, double height, double load, GlideTable table)
        {
            double dragOverWeight = table.DragOverWeight(height, table.EquivalentSpeed(height, speed), load);
            return (1 + TouchdownPredictor.GEAR_DRAG) * dragOverWeight * table.Gravity;
        }

        private static bool HasBrakes(in Undercarriage wheels) => wheels.MainBrakingForce + wheels.NoseBrakingForce > 0;

        /// <summary>How far the limits of a high speed hold, 0..1.</summary>
        private static double ShareOfFast(double speed) => Clamp01((speed - SLOW) / (FAST - SLOW));

        /// <summary>The most to press the brakes of some wheels at a speed, 0..1.</summary>
        /// <param name="speed">[m/s]</param>
        /// <param name="load">On those wheels [kN].</param>
        /// <param name="fullForce">With their brakes fully on [kN].</param>
        private static double MostPressed(double speed, double load, double fullForce) =>
            Lerp(1, MostWhenFast(load, fullForce), ShareOfFast(speed));

        /// <summary>The same at a high speed.</summary>
        /// <param name="load">On those wheels [kN].</param>
        /// <param name="fullForce">With their brakes fully on [kN].</param>
        private static double MostWhenFast(double load, double fullForce)
        {
            if (fullForce <= 0)
                return MOST_WHEN_UNKNOWN;
            return Min(BRAKING_OVER_LOAD * load / fullForce, 1);
        }

        private static double EquivalentSpeed(in PlaneState state, double speed) => speed * Sqrt(state.Density / AirState.REFERENCE_DENSITY);
    }
}
