/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     From heights, speeds and courses to a load factor, a bank and a throttle.  Climb and acceleration share the measured
    ///     excess of thrust over drag; neither drag nor trim has to be known.
    /// </summary>
    public sealed class PathLoops
    {
        private const double SPEED_GAIN            = 0.1;
        private const double SPEED_LIMIT_GAIN      = 0.3;
        private const double LARGEST_ACCELERATION  = 0.15;
        private const double EXCESS_FILTER         = 0.5;

        /// <summary>
        ///     The measured side force jumps from step to step on a craft that bends.  Straight into the wanted bank, it would shake
        ///     the craft.
        /// </summary>
        private const double SIDE_LOAD_FILTER      = 0.5;
        private const double WANTED_THRUST_TIME    = 1.5;
        private const double HEIGHT_GAIN           = 0.1;
        private const double LEVEL_OFF             = 0.1;
        private const double CLIMB_ANGLE_LOAD      = 0.5;

        /// <summary>
        ///     How many times slower than the rate loop the climb angle is.  On a very stable craft the load follows the wanted one
        ///     1.3 s late, and a faster climb angle overshoots.
        /// </summary>
        private const double CLIMB_ANGLE_SLOWER    = 10;

        /// <summary>The same below the stall speed, where only height brings the speed back.</summary>
        private const double PUSH_OVER_LOAD        = 1;
        private const double COURSE_GAIN           = 0.2;
        private const double SMALLEST_BANK_COSINE  = 0.35;
        private const double CLIMB_ANGLE_LEAD      = 2 * PI / 180;

        /// <summary>The lift that must be there to have, over the weight, unless the limits allow a speed that gives less.</summary>
        private const double LEAST_LIFT_RESERVE    = 1.25;

        /// <summary>The throttle and the bank keep the speed this much above the lowest one.</summary>
        public const  double SPEED_RESERVE         = 1.1;
        private const double SMALLEST_BANK_LIMIT   = 15 * PI / 180;
        private const double STEEPEST_SINE         = 0.7;

        /// <summary>The share of the load for changes of the climb angle that the way to the highest speed counts on.</summary>
        private const double PULL_OUT_SHARE        = 0.5;

        private double _excess, _thrust, _sideLoad;
        private double _climbAngle;

        /// <summary>The highest speed of the limits as a true airspeed.</summary>
        private double _highestSpeed;
        private bool   _started;

        public double LoadFactor { get; private set; }
        public double Bank { get; private set; }
        public double Throttle { get; private set; }

        /// <summary>Lowest true airspeed the pitch may go down to at the present load.</summary>
        public double LowestSpeed { get; private set; }

        /// <summary>
        ///     The most bank it may fly at the present speed [rad].  Near the lowest speed that is much less than the limit of the player.
        /// </summary>
        public double HighestBank { get; private set; } = double.PositiveInfinity;

        /// <summary>A lower wanted speed than this isn't followed [m/s].</summary>
        public double SafeSpeed => SPEED_RESERVE * LowestSpeed;

        /// <summary>The lift that must be there to have at the lowest speed, over the weight.</summary>
        /// <param name="lowestOverStall">The lowest speed of the limits over the stall speed.</param>
        private static double LiftAtLowestSpeed(double lowestOverStall) => Min(LEAST_LIFT_RESERVE, lowestOverStall * lowestOverStall);

        /// <summary>The same at <see cref="SafeSpeed" />: with its wings level a plane flies no slower than where it has this lift.</summary>
        public static double LiftAtSafeSpeed(double lowestOverStall) => SPEED_RESERVE * SPEED_RESERVE * LiftAtLowestSpeed(lowestOverStall);

        public void Start()
        {
            _started = false;
        }

        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="model"></param>
        /// <param name="targets"></param>
        /// <param name="limits"></param>
        /// <param name="rateGain">The gain of the rate loop [1/s].  The climb angle must stay slower than it.</param>
        public void Update(in PlaneState state, in FlightAngles flight, CraftModel model, in GuidanceTargets targets, in PlaneLimits limits,
            double rateGain)
        {
            double weight = state.Mass * state.Gravity;

            // The excess of a steady path.  A pull adds drag for a moment; counting that as less climb would ask for a push, and
            // the two would swing against each other.
            double loadOfTurn = 1 / Max(Cos(flight.Bank), SMALLEST_BANK_COSINE);
            double steadyLoad = Cos(flight.ClimbAngle) * loadOfTurn;
            double excess = flight.Excess + model.DragPerLift * (flight.LoadFactor - steadyLoad);
            if (!_started)
            {
                _started    = true;
                _excess     = excess;
                _thrust     = state.Thrust / weight;
                _sideLoad   = flight.SideLoad;
                _climbAngle = flight.ClimbAngle;
            }

            double share = Min(state.Step / EXCESS_FILTER, 1);
            _excess   += (excess - _excess) * share;
            _thrust   += (state.Thrust / weight - _thrust) * share;
            _sideLoad += (flight.SideLoad - _sideLoad) * Min(state.Step / SIDE_LOAD_FILTER, 1);

            // For the same reason with the load of a level turn at this bank, not the measured one.
            // Past Mach 1 the lift can fall while the speed rises, which the stall speed doesn't tell; the lift to be had now does.
            double overStall = limits.LowestOverStall * model.StallSpeed;
            double withEnoughLift = flight.Speed * Sqrt(LiftAtLowestSpeed(limits.LowestOverStall) / model.HighestLoad);
            LowestSpeed   = Max(overStall, withEnoughLift) * Sqrt(loadOfTurn);
            _highestSpeed = limits.HighestSpeed * Sqrt(AirState.REFERENCE_DENSITY / state.Density);

            // The throttle works for the climb of the mode.  Working for the limited one, it would never bring the speed that
            // lifts the limit.
            double climbAngleOfMode = ClimbAngleOfMode(state, flight, targets);
            Throttle = WantedThrottle(state, flight, targets, climbAngleOfMode, weight);
            double climbAngle = KeepSpeedInLimits(climbAngleOfMode, state, flight);

            double loadOfChange = flight.Speed < model.StallSpeed ? PUSH_OVER_LOAD : CLIMB_ANGLE_LOAD;
            double largestChange = loadOfChange * state.Gravity / flight.Speed * state.Step;
            _climbAngle += Clamp(climbAngle - _climbAngle, -largestChange, largestChange);
            double climbAngleGain = rateGain / CLIMB_ANGLE_SLOWER;
            double curve = flight.Speed / state.Gravity * climbAngleGain * (_climbAngle - flight.ClimbAngle);

            Bank = WantedBank(state, flight, model, targets, limits, curve);

            double lift = Cos(flight.ClimbAngle) + curve + _sideLoad * Sin(flight.Bank);
            LoadFactor = lift / Max(Cos(flight.Bank), SMALLEST_BANK_COSINE);
            if (targets.Vertical == VerticalMode.LOAD_FACTOR)
                LoadFactor = targets.LoadFactor;
        }

        /// <summary>The climb angle nearest to the wanted one at which the speed stays inside its limits.</summary>
        private double KeepSpeedInLimits(double wanted, in PlaneState state, in FlightAngles flight)
        {
            // The acceleration of a dive goes down no faster than the climb angle changes, so it has to begin early enough.
            double pullOut = PULL_OUT_SHARE * CLIMB_ANGLE_LOAD * state.Gravity * state.Gravity / flight.Speed;
            double toHighest = InnerLoops.Approach(_highestSpeed - flight.Speed, SPEED_LIMIT_GAIN, pullOut);
            double held = HeldAcceleration(state, flight, SpeedMode.EQUIVALENT);
            double steepest = AngleOf(_excess - SPEED_LIMIT_GAIN * (LowestSpeed - flight.Speed) / state.Gravity - held);
            double shallowest = AngleOf(_excess - toHighest / state.Gravity - held);
            return Min(Max(wanted, shallowest), steepest);
        }

        private double ClimbAngleOfMode(in PlaneState state, in FlightAngles flight, in GuidanceTargets targets)
        {
            switch (targets.Vertical)
            {
                case VerticalMode.VERTICAL_SPEED:
                    return AngleOf(targets.VerticalSpeed / flight.Speed);
                case VerticalMode.HEIGHT:
                    double rate = InnerLoops.Approach(targets.Height - state.Height, HEIGHT_GAIN, LEVEL_OFF * state.Gravity);
                    rate = Clamp(rate, -targets.ClimbRateLimit, targets.ClimbRateLimit);
                    return AngleOf(rate / flight.Speed);
                case VerticalMode.SPEED:
                    return AngleOf(_excess - WantedAcceleration(state, flight, targets));
                case VerticalMode.LOAD_FACTOR:
                    return flight.ClimbAngle;
                default:
                    return targets.ClimbAngle;
            }
        }

        /// <summary>
        ///     The wanted acceleration along the path, in g.  A wanted speed too near the lowest one isn't followed: the speed then
        ///     stays a little above the lowest one, which rises with height like an equivalent airspeed.  Of a wanted speed above
        ///     the highest one, only the highest is followed.
        /// </summary>
        private double WantedAcceleration(in PlaneState state, in FlightAngles flight, in GuidanceTargets targets)
        {
            double wantedSpeed = TrueSpeed(state, targets);
            SpeedMode held = targets.SpeedMode;
            if (wantedSpeed > _highestSpeed)
            {
                wantedSpeed = _highestSpeed;
                held        = SpeedMode.EQUIVALENT;
            }

            if (wantedSpeed < SafeSpeed)
            {
                wantedSpeed = SafeSpeed;
                held        = SpeedMode.EQUIVALENT;
            }

            double error = wantedSpeed - flight.Speed;
            return ClosingAcceleration(error, state.Gravity) + HeldAcceleration(state, flight, held);
        }

        /// <summary>The acceleration along the path, in g, with which a speed goes to the wanted one.</summary>
        /// <param name="error">The wanted speed less the present one [m/s].</param>
        /// <param name="gravity">[m/s²]</param>
        public static double ClosingAcceleration(double error, double gravity) =>
            Clamp(SPEED_GAIN * error / gravity, -LARGEST_ACCELERATION, LARGEST_ACCELERATION);

        /// <summary>The speed asked for, as a true airspeed [m/s].</summary>
        public static double TrueSpeed(in PlaneState state, in GuidanceTargets targets)
        {
            switch (targets.SpeedMode)
            {
                case SpeedMode.EQUIVALENT:
                    return targets.Speed * Sqrt(AirState.REFERENCE_DENSITY / state.Density);
                case SpeedMode.MACH:
                    return targets.Speed * state.SpeedOfSound;
                default:
                    return targets.Speed;
            }
        }

        /// <summary>
        ///     The change of true airspeed that comes with height when an equivalent airspeed or a Mach number is held, in g.
        /// </summary>
        private static double HeldAcceleration(in PlaneState state, in FlightAngles flight, SpeedMode mode)
        {
            double climbRate = flight.Speed * Sin(flight.ClimbAngle);
            switch (mode)
            {
                case SpeedMode.EQUIVALENT:
                    return flight.Speed * climbRate / (2 * state.DensityScaleHeight * state.Gravity);
                case SpeedMode.MACH:
                    return flight.Speed / state.SpeedOfSound * state.SpeedOfSoundGradient * climbRate / state.Gravity;
                default:
                    return 0;
            }
        }

        private double WantedThrottle(in PlaneState state, in FlightAngles flight, in GuidanceTargets targets, double climbAngle, double weight)
        {
            if (targets.SpeedMode == SpeedMode.OFF)
                return targets.Throttle;

            // no throttle of an engine that pulls back holds a speed
            if (state.ThrustIsReversed)
                return 0;
            if (state.FullThrust <= 0)
                return targets.Throttle;

            // Pitch holds the speed.  The thrust comes no faster than the path can steepen, and stops at the steepest climb.
            if (targets.Vertical == VerticalMode.SPEED)
            {
                double steepestSoon = Min(_climbAngle + CLIMB_ANGLE_LEAD, SafeAsin(STEEPEST_SINE));
                double throttleForIt = ThrottleFor(state, flight, targets, steepestSoon, weight);
                return Min(targets.Throttle, throttleForIt);
            }

            return ThrottleFor(state, flight, targets, climbAngle, weight);
        }

        /// <summary>The throttle that holds the wanted speed on a path of this climb angle.</summary>
        private double ThrottleFor(in PlaneState state, in FlightAngles flight, in GuidanceTargets targets, double climbAngle, double weight)
        {
            double missing = Sin(climbAngle) + WantedAcceleration(state, flight, targets) - _excess;
            double full = state.FullThrust / weight;
            double level = state.Thrust / state.FullThrust;
            double wantedLevel = Clamp01((_thrust + missing) / full);

            // The lever goes further than the engine must, while the engine spools.
            double spool = wantedLevel > level ? state.SpoolUp : state.SpoolDown;
            double lead = Max(1 / (spool * WANTED_THRUST_TIME), 1);
            return Clamp01(level + (wantedLevel - level) * lead);
        }

        private double WantedBank(in PlaneState state, in FlightAngles flight, CraftModel model, in GuidanceTargets targets,
            in PlaneLimits limits, double curve)
        {
            double bank = targets.Bank;
            if (targets.Lateral == LateralMode.COURSE)
            {
                double courseRate = targets.CourseRate + COURSE_GAIN * ClampPi(targets.Course - flight.Course);
                double side = flight.Speed * Cos(flight.ClimbAngle) * courseRate / state.Gravity;
                side -= state.SidePull / state.Gravity;
                side -= _sideLoad * Cos(flight.Bank);
                bank =  Atan2(side, Max(Cos(flight.ClimbAngle) + curve, 0.1));
            }

            // Not more bank than leaves the speed above the lowest one, which rises with the load.  A plane without the thrust
            // for a turn slows down until its bank fits, and keeps its height.
            double overSafeSpeed = flight.Speed / (SPEED_RESERVE * limits.LowestOverStall * model.StallSpeed);
            HighestBank = Min(BankLimitFor(overSafeSpeed, limits.LoadFactor), limits.Bank);
            return Clamp(bank, -HighestBank, HighestBank);
        }

        /// <summary>The bank that leaves the speed above the lowest one [rad].</summary>
        /// <param name="overSafeSpeed">The speed over <see cref="SafeSpeed" />.</param>
        /// <param name="largestLoad">Of the limits.</param>
        public static double BankLimitFor(double overSafeSpeed, double largestLoad)
        {
            double available = Min(overSafeSpeed * overSafeSpeed, largestLoad);
            return Max(SafeAcos(1 / Max(available, 1)), SMALLEST_BANK_LIMIT);
        }

        private static double AngleOf(double sine) => SafeAsin(Clamp(sine, -STEEPEST_SINE, STEEPEST_SINE));
    }
}
