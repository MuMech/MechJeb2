/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Climbs away from the runway along its course, high enough for another try.  A plane without the thrust for that comes down
    ///     again: another phase takes over then, in time for its flare.
    /// </summary>
    public sealed class GoAround : ILandingPhase
    {
        /// <summary>Over the runway [m].</summary>
        private const double HIGH_ENOUGH = 300;

        private const int MOST_TRIES = 3;

        private const double PULL = 1.4;
        private static readonly double _climb = Deg2Rad(5);

        /// <summary>The path of a usual final: the flare can end it from any speed of a landing [rad].</summary>
        private static readonly double _gentleDescent = Deg2Rad(3);

        /// <summary>
        ///     A go-around that begins slow and low needs all the lift there is.  Below the first height of the wheels it may use more of
        ///     the elevator, and from the second one on no more than usual [m].
        /// </summary>
        private const double MOST_ELEVATOR_BELOW  = 60;
        private const double USUAL_ELEVATOR_ABOVE = 120;

        /// <summary>It flies faster than the speed its flaps need to go in, by this factor.</summary>
        private const double FASTER_THAN_FLAPS_NEED = 1.05;

        /// <summary>
        ///     The gear stays down below this height of the wheels [m], and above it while the ground is less than this time away [s]: a
        ///     gear takes some seconds to come down, and the engine can die at any moment.
        /// </summary>
        private const double GEAR_UP_HEIGHT    = 100;
        private const double TIME_FOR_THE_GEAR = 10;

        /// <summary>Reversers open within this time.  Those that don't are stuck, and the engine is as good as dead [s].</summary>
        private const double TIME_TO_OPEN_REVERSERS = 3;

        /// <summary>A pull of 0.4 g ends the sink of a final in about a second.  A plane that sinks for longer than this can't end it [s].</summary>
        private const double TIME_TO_END_THE_SINK = 3;

        private readonly SpeedsWithEngine _speeds;
        private readonly EngineOnTheFinal _engine;

        /// <summary>Of this go-around, without a break [s].</summary>
        private double _timeReversed, _timeSinking;

        /// <summary>From <see cref="EngineRule.SteadyClimb" />, with the last thrust that wasn't missing for a moment only.</summary>
        private double _steadyClimb;

        public GoAround(SpeedsWithEngine speeds, EngineOnTheFinal engine)
        {
            _speeds = speeds;
            _engine = engine;
        }

        /// <summary>The engine can't take the plane away from the ground.</summary>
        private bool IsTooWeak => _steadyClimb < EngineRule.LEAST_CLIMB;

        public GoAroundReason LastReason { get; private set; } = GoAroundReason.NONE;

        /// <summary>How many there were.</summary>
        public int Count { get; private set; }

        /// <summary>One of them was for a landing that wouldn't have stopped on the runway.</summary>
        public bool WasForTheStop { get; private set; }

        /// <summary>The landings that went wrong, and why the last of them did.  One that the player broke off is none.</summary>
        private int            _failures;
        private GoAroundReason _lastFailure = GoAroundReason.NONE;

        /// <summary>
        ///     After so many failures the plane stays before the final and leaves the landing to the player.  One that only wouldn't have
        ///     stopped on the runway lands the next time.
        /// </summary>
        public bool HasGivenUp => _failures >= MOST_TRIES && _lastFailure != GoAroundReason.CANT_STOP;

        /// <summary>Breaks the landing off.</summary>
        /// <returns>The phase of the next physics step.</returns>
        public LandingPhase Begin(GoAroundReason reason, LandingContext landing)
        {
            LastReason    =  reason;
            WasForTheStop |= reason == GoAroundReason.CANT_STOP;
            Count++;
            if (reason == GoAroundReason.ASKED)
            {
                _engine.ForgetThatItWasLost();
            }
            else
            {
                _failures++;
                _lastFailure = reason;
            }

            _timeReversed = 0;
            _timeSinking  = 0;

            // strong until the first look at its thrust
            _steadyClimb = double.PositiveInfinity;

            landing.TakeBackReverseThrustAndWheelBrakes();
            landing.Configuration.Airbrakes              = 0;
            landing.Configuration.SplitRuddersStayClosed = false;
            return LandingPhase.GO_AROUND;
        }

        public void Start(in PlaneState state, LandingContext landing) { }

        public LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            PlaneAutopilot autopilot = landing.Autopilot;

            // straight on along the runway's course, not back to its line
            targets.Lateral    = LateralMode.COURSE;
            targets.Course     = landing.Runway.Course(state.Place);
            targets.CourseRate = 0;

            // after a bounce the engines take a moment to turn their thrust back
            targets.Throttle = state.ThrustIsReversed ? 0 : 1;
            AllowMoreElevatorNearTheGround(state, landing);

            bool climbs = state.Velocity.z < -1;
            MeasureTheClimb(state, landing);
            Climb(state, landing, climbs, ref targets);

            // a plane that a bounce throws up rises without thrust, and may come down on its wheels again
            bool climbsWithThrust = climbs && !state.ThrustIsReversed;
            HoldTheSpeed(state, autopilot, climbsWithThrust, ref targets);
            if (climbsWithThrust)
                autopilot.Flaps.TakeIn(state.Velocity.magnitude);
            MoveTheGear(state, climbsWithThrust, landing);

            bool isHighEnough = state.Height > landing.Runway.HeightAt(landing.Aim) + HIGH_ENOUGH;
            if (isHighEnough)
                return LandingPhase.TO_THE_FINAL;

            // with a weak one that comes down before the runway the flare is that of a glide
            _engine.LookAtIt(state, flight, landing);
            KeepTheTimes(state);
            if (HasNoThrust(state))
                return WhereItComesDown(state, flight, landing);
            return ComesDown(state, flight, landing) ? LandingPhase.FLARE : LandingPhase.GO_AROUND;
        }

        private void MeasureTheClimb(in PlaneState state, LandingContext landing)
        {
            // dead for a moment, or turned round
            bool saysNothing = EngineOnTheFinal.IsDead(state) && !_engine.IsLost;
            if (!saysNothing)
                _steadyClimb = EngineRule.SteadyClimb(state, landing.TableNow, _speeds.SpeedBeforeTheFinal);
        }

        /// <summary>
        ///     A strong engine at full throttle would send the plane far too fast into its next approach.  With one that is too weak the
        ///     plane may have to land, and comes to its touchdown at the approach speed, as from any final.
        /// </summary>
        private void HoldTheSpeed(in PlaneState state, PlaneAutopilot autopilot, bool climbsWithThrust, ref GuidanceTargets targets)
        {
            double speedToClimb = Max(_speeds.TrueSpeedBeforeTheFinal(state), FASTER_THAN_FLAPS_NEED * autopilot.Flaps.SlowestIn);
            targets.Speed = IsTooWeak ? _speeds.TrueApproachSpeed(state) : speedToClimb;

            // a strong plane that still sinks takes all the thrust there is
            bool holdsIt = climbsWithThrust || (IsTooWeak && !state.ThrustIsReversed);
            targets.SpeedMode = holdsIt ? SpeedMode.TRUE : SpeedMode.OFF;
        }

        /// <summary>
        ///     A plane that sinks pulls first.  One whose engine is too weak would only lose its speed by that, and needs it for its
        ///     touchdown: it climbs or sinks as the thrust allows at a steady speed.  Until the reversers are open it flies level.
        /// </summary>
        private void Climb(in PlaneState state, LandingContext landing, bool climbs, ref GuidanceTargets targets)
        {
            targets.Vertical = VerticalMode.CLIMB_ANGLE;
            if (state.ThrustIsReversed)
            {
                targets.ClimbAngle = 0;
                return;
            }

            if (IsTooWeak)
            {
                targets.ClimbAngle = ReachesTheGroundGently(state, landing) ? -_gentleDescent : SafeAsin(_steadyClimb);
                return;
            }

            targets.ClimbAngle = _climb;
            if (climbs)
                return;

            targets.Vertical   = VerticalMode.LOAD_FACTOR;
            targets.LoadFactor = PULL;
        }

        /// <summary>
        ///     Near the ground a plane that comes down needn't push its nose down for its speed, and would have no height to end that again.
        ///     It keeps to the path of a usual final when it still has its touchdown speed at the end of it.
        /// </summary>
        private bool ReachesTheGroundGently(in PlaneState state, LandingContext landing)
        {
            double slope = Sin(_gentleDescent);
            double steeper = -_steadyClimb - slope;
            if (steeper <= 0)
                return false;

            double speed = state.Velocity.magnitude;
            double timeLeft = landing.WheelHeight(state) / (speed * slope);
            double speedAtTheGround = speed - steeper * state.Gravity * timeLeft;
            return speedAtTheGround > landing.TrueTouchdownSpeed(state);
        }

        private static void MoveTheGear(in PlaneState state, bool climbsWithThrust, LandingContext landing)
        {
            double lowest = Max(GEAR_UP_HEIGHT, TIME_FOR_THE_GEAR * state.Velocity.z);
            if (state.WheelHeight < lowest)
                landing.Configuration.GearDown = true;
            else if (climbsWithThrust)
                landing.Configuration.GearDown = false;
        }

        // ---- without the thrust for it ----

        private void KeepTheTimes(in PlaneState state)
        {
            bool sinks = state.Velocity.z > 0;
            _timeSinking  = sinks ? _timeSinking + state.Step : 0;
            _timeReversed = state.ThrustIsReversed ? _timeReversed + state.Step : 0;
        }

        private bool HasNoThrust(in PlaneState state)
        {
            if (state.ThrustIsReversed)
                return _timeReversed > TIME_TO_OPEN_REVERSERS;
            return _engine.IsLost;
        }

        /// <summary>
        ///     The plane has to flare for the ground, or rolls on it already.  A strong one that touches for a moment, after a bounce or a
        ///     throw, climbs away from there: it only comes down when it can't end its sink.
        /// </summary>
        private bool ComesDown(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            // until the reversers are open the thrust says nothing about the climb
            bool isWeak = IsTooWeak && !state.ThrustIsReversed;
            bool keepsSinking = _timeSinking > TIME_TO_END_THE_SINK;
            bool mayComeDown = isWeak || keepsSinking;
            bool isAtTheGround = state.WheelsTouch || landing.PlanTheFlare(state, flight);
            return mayComeDown && isAtTheGround;
        }

        /// <summary>
        ///     Back to the final, whose dive gives the speed for the pull-out, unless the glide goes on past the end of the runway.  A
        ///     landing that was planned as a glide has no such dive.
        /// </summary>
        private static LandingPhase WhereItComesDown(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            double speed = landing.Table.EquivalentSpeed(state.Height, flight.Speed);
            double lossPerMetre = landing.TableNow.DragOverWeight(state.Height, speed, 1);
            double glide = landing.WheelHeight(state) / lossPerMetre;
            bool endsOnTheRunway = landing.Runway.Along(state.Place) + glide < landing.Runway.Length;
            bool hasAFinal = landing.Plan != null && landing.Plan.HasEngine;
            return hasAFinal && endsOnTheRunway ? LandingPhase.FINAL : LandingPhase.SHORT;
        }

        private static void AllowMoreElevatorNearTheGround(in PlaneState state, LandingContext landing)
        {
            double height = landing.WheelHeight(state);
            double shareOfUsual = Clamp01((height - MOST_ELEVATOR_BELOW) / (USUAL_ELEVATOR_ABOVE - MOST_ELEVATOR_BELOW));
            landing.Autopilot.Limits.PitchShare = Lerp(CraftModel.MOST_PITCH_SHARE, CraftModel.PITCH_SHARE, shareOfUsual);
        }
    }
}
