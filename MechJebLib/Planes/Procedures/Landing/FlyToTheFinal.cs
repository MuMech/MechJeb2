/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Along the path of the plan, with its rounds, to the start of the final.  A plane with an engine goes down to the height at which
    ///     it joins the glide path and holds that.  One without loses just what the plan has too much of.
    /// </summary>
    public sealed class FlyToTheFinal : ILandingPhase
    {
        /// <summary>The use changes in jumps, and a plane that follows them goes up and down [s].</summary>
        private const double USE_TIME = 5;

        /// <summary>How hard a plane with an engine slows down on the way to the final [m/s²].</summary>
        private const double SLOWING_DOWN = 0.3;

        /// <summary>The speed follows late: it should be there this long before the final [s].</summary>
        private const double SLOW_EARLY = 15;

        /// <summary>With an engine the gear comes down this long before the final [s].</summary>
        private const double GEAR_TIME = 20;

        /// <summary>
        ///     With an engine the plane does one more round when it is higher at the start of the final than it can get down from on this
        ///     share of it, with the steepest correction.  Rounds don't help where high ground keeps it up: it then comes back as high each
        ///     time.
        /// </summary>
        private const double SHARE_TO_GET_DOWN = 0.5;

        /// <summary>The same for a plane faster than this, over the speed it should have there.</summary>
        private const double TOO_FAST = 1.15;

        private static readonly double _courseOfFinal = Deg2Rad(10);

        private readonly GlideTable       _table;
        private readonly LandingPlanner   _planner;
        private readonly SpeedsWithEngine _speeds;
        private readonly GoAround         _goAround;
        private readonly GlideSpeedHold   _speedHold;

        private double _smoothUse = GlidePlanner.BEST_USE;

        /// <summary>
        ///     Without a plan: the plane was near the ground for its sink.  Out of the dive it sinks slower, and it would dive again if
        ///     this were forgotten before there is a plan.
        /// </summary>
        private bool _hasEndedItsDive;

        /// <summary>
        ///     With an engine: the gear is out, and stays out in a round before the final.  So are the flaps, unless the engine is too weak
        ///     to stay level with them.
        /// </summary>
        private bool _isNearTheFinal;

        /// <param name="table">Filled in, for the plane as it will land.</param>
        /// <param name="planner"></param>
        /// <param name="speeds">With an engine.</param>
        /// <param name="goAround">Knows how many there were.</param>
        /// <param name="speedHold">Without an engine.</param>
        public FlyToTheFinal(GlideTable table, LandingPlanner planner, SpeedsWithEngine speeds, GoAround goAround, GlideSpeedHold speedHold)
        {
            _table     = table;
            _planner   = planner;
            _speeds    = speeds;
            _goAround  = goAround;
            _speedHold = speedHold;
        }

        public void Start(in PlaneState state, LandingContext landing)
        {
            _smoothUse       = GlidePlanner.BEST_USE;
            _hasEndedItsDive = false;
            _isNearTheFinal  = false;
            _speedHold.Start();
        }

        public LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            LandingPlan? plan = landing.Plan;
            if (plan == null)
            {
                return landing.CountsOnTheEngine
                    ? FlyStraightOn(state, flight, landing, ref targets)
                    : GlideWithoutAPlan(state, flight, landing, ref targets);
            }

            _hasEndedItsDive = false;
            return plan.HasEngine
                ? FlyThePath(state, flight, landing, plan, ref targets)
                : GlideAlongThePath(state, flight, landing, plan, ref targets);
        }

        // ---- with an engine ----

        /// <summary>Until there is a plan.  A plane that is too high for one goes down as steeply as it can, and has one lower down.</summary>
        private LandingPhase FlyStraightOn(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            targets.Lateral   = LateralMode.BANK;
            targets.Bank      = 0;
            targets.SpeedMode = SpeedMode.TRUE;
            targets.Speed     = Max(flight.Speed, _speeds.TrueSpeedBeforeTheFinal(state));
            targets.Vertical  = VerticalMode.HEIGHT;
            targets.Height    = state.Height;
            landing.Configuration.Airbrakes = 0;
            if (!landing.IsTooHigh)
                return LandingPhase.TO_THE_FINAL;

            targets.Speed  = _table.TrueSpeed(state.Height, _planner.Energy.Speed(state.Height, 1));
            targets.Height = _speeds.HeightBeforeTheFinal;
            GoDown(state, flight, landing, double.PositiveInfinity, ref targets);
            return LandingPhase.TO_THE_FINAL;
        }

        private LandingPhase FlyThePath(in PlaneState state, in FlightAngles flight, LandingContext landing, LandingPlan plan,
            ref GuidanceTargets targets)
        {
            PlaneAutopilot autopilot = landing.Autopilot;
            landing.FollowThePlan(state, flight, ref targets);
            double toTheFinal = plan.Path.DistanceToGo - plan.Path.FinalLength;
            targets.SpeedMode = SpeedMode.TRUE;
            targets.Speed     = SpeedOnTheWay(state, flight, plan, toTheFinal);
            targets.Vertical  = VerticalMode.HEIGHT;
            targets.Height    = _speeds.HeightBeforeTheFinal;

            // the line from the plane down to the start of the final
            double tooHigh = state.Height - _speeds.HeightBeforeTheFinal;
            GoDown(state, flight, landing, tooHigh / Max(toTheFinal, 1), ref targets);

            _isNearTheFinal |= toTheFinal < GEAR_TIME * flight.Speed;
            landing.Configuration.GearDown = _isNearTheFinal;
            if (_isNearTheFinal && LandingPlanner.CanStayLevelWithFlaps(state, _table))
                autopilot.Flaps.PutOut(state.Velocity.magnitude);

            if (toTheFinal > 0)
                return LandingPhase.TO_THE_FINAL;
            if (!NeedsAnotherRound(state, flight, landing, plan))
                return LandingPhase.FINAL;

            landing.Plan = _planner.RoundBeforeTheFinal(plan, autopilot.TurnRadius(state));
            return LandingPhase.TO_THE_FINAL;
        }

        /// <summary>
        ///     The player's speed as long as there is the way to slow down: for the circle before the final, and for the final itself.
        /// </summary>
        private double SpeedOnTheWay(in PlaneState state, in FlightAngles flight, LandingPlan plan, double toTheFinal)
        {
            double atTheFinal = _speeds.TrueSpeedBeforeTheFinal(state);
            double onTheCircle = Max(plan.Energy.TrueGlideSpeed(state.Height), atTheFinal);
            double toTheCircle = plan.Path.DistanceToGo - plan.Path.LengthWithCircle;
            double highestForTheFinal = HighestSpeed(atTheFinal, toTheFinal - SLOW_EARLY * atTheFinal);
            double highestForTheCircle = HighestSpeed(onTheCircle, toTheCircle - SLOW_EARLY * onTheCircle);
            double wanted = Max(flight.Speed, atTheFinal);
            return Min(wanted, Min(highestForTheFinal, highestForTheCircle));
        }

        /// <summary>From which the plane slows down to a speed on its way to a place.</summary>
        private static double HighestSpeed(double speedThere, double way) => Sqrt(speedThere * speedThere + 2 * SLOWING_DOWN * Max(way, 0));

        /// <summary>
        ///     Goes down as fast as the player's limit allows, or faster when the slope asks for it: then the engine idles, and the
        ///     airbrakes keep the speed from rising.
        /// </summary>
        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="landing"></param>
        /// <param name="slope">What the plane has to lose for each metre of its way.</param>
        /// <param name="targets"></param>
        private void GoDown(in PlaneState state, in FlightAngles flight, LandingContext landing, double slope, ref GuidanceTargets targets)
        {
            landing.Configuration.Airbrakes = 0;
            bool isWithinTheLimit = slope * flight.Speed <= targets.ClimbRateLimit;
            if (isWithinTheLimit)
                return;

            double speed = _table.EquivalentSpeed(state.Height, flight.Speed);
            double drag = _table.DragOverWeight(state.Height, speed, 1);
            double dragOfBrakes = _table.BrakesOverWeight(state.Height, speed);
            double steepest = drag + dragOfBrakes;
            double flown = Min(slope, steepest);
            targets.ClimbRateLimit = Max(targets.ClimbRateLimit, flown * flight.Speed);
            if (dragOfBrakes > 0)
                landing.Configuration.Airbrakes = Clamp01((flown - drag) / dragOfBrakes);
        }

        /// <summary>At the start of the final: the plane couldn't fly it from here, or has given up.</summary>
        private bool NeedsAnotherRound(in PlaneState state, in FlightAngles flight, LandingContext landing, LandingPlan plan)
        {
            double canGetDown = SHARE_TO_GET_DOWN * plan.Path.FinalLength * Tan(SpeedsWithEngine.SteepestCorrection);
            bool isTooHigh = state.Height > _speeds.HeightBeforeTheFinal + canGetDown;

            double usualSpeed = Max(_speeds.TrueSpeedBeforeTheFinal(state), landing.Autopilot.SafeSpeed);
            bool isTooFast = flight.Speed > TOO_FAST * usualSpeed;
            return _goAround.HasGivenUp || isTooHigh || isTooFast;
        }

        // ---- without an engine ----

        /// <summary>
        ///     Until there is a plan: straight on during the first search.  A plane that is too high for one loses all it can, and has one
        ///     lower down.  It stays near the runway meanwhile, and out of a dive that it couldn't end above the ground.
        /// </summary>
        private LandingPhase GlideWithoutAPlan(in PlaneState state, in FlightAngles flight, LandingContext landing,
            ref GuidanceTargets targets)
        {
            targets.Lateral = LateralMode.BANK;
            targets.Bank    = 0;
            if (landing.IsTooHigh)
                landing.FlyTowardsTheRunway(state, ref targets);

            _hasEndedItsDive |= LandingContext.EndsItsDive(state);
            bool mayDive = landing.IsTooHigh && !_hasEndedItsDive;
            double use = mayDive ? 1 : 0;
            landing.Configuration.Airbrakes = _planner.Energy.Airbrakes(use);
            _speedHold.GoTo(state, flight, _planner.Energy.Speed(state.Height, use), ref targets);
            return landing.PlanThePullOutOverTheGround(state, flight) ? LandingPhase.FLARE : LandingPhase.TO_THE_FINAL;
        }

        /// <summary>Airbrakes and speed lose what the plan has too much of.</summary>
        private LandingPhase GlideAlongThePath(in PlaneState state, in FlightAngles flight, LandingContext landing, LandingPlan plan,
            ref GuidanceTargets targets)
        {
            landing.FollowThePlan(state, flight, ref targets);
            _smoothUse += (Clamp01(plan.Use) - _smoothUse) * state.Step / USE_TIME;
            double speed = plan.Use > 0 ? plan.Energy.Speed(state.Height, _smoothUse) : SpeedWhenShort(state, plan);
            _speedHold.GoTo(state, flight, speed, ref targets);
            landing.Configuration.Airbrakes = plan.Energy.Airbrakes(_smoothUse);

            if (state.WheelHeight < ShortOfTheRunway.STRAIGHT_ON_HEIGHT)
                AimAtTheEndOfThePath(state, flight, plan, ref targets);
            if (landing.PlanThePullOutOverTheGround(state, flight))
                return LandingPhase.FLARE;

            bool isAlongTheRunway = Abs(landing.Place.Course) < _courseOfFinal;
            bool isAtTheFinal = plan.Path.DistanceToGo < plan.Path.FinalLength && isAlongTheRunway;
            return isAtTheFinal ? LandingPhase.FINAL : LandingPhase.TO_THE_FINAL;
        }

        /// <summary>A plane that is a little too low flies nearer to the speed of the best glide, which is over the one for the final.</summary>
        private double SpeedWhenShort(in PlaneState state, LandingPlan plan)
        {
            const double BEST_AT_USE = -0.05;

            double usual = plan.Energy.GlideSpeed(state.Height);
            double best = Max(_table.BestSpeed(state.Height), usual);
            return Lerp(usual, best, Clamp01(plan.Use / BEST_AT_USE));
        }

        /// <summary>
        ///     Near the ground the height counts, not only the energy: the speed over that of the final is worth some way, and the plane
        ///     that has it flies less steeply and slows down.
        /// </summary>
        private void AimAtTheEndOfThePath(in PlaneState state, in FlightAngles flight, LandingPlan plan, ref GuidanceTargets targets)
        {
            double speed = _table.EquivalentSpeed(state.Height, flight.Speed);
            double slowest = TouchdownPredictor.SlowestOnFinal(plan.Energy.GlideSpeed(state.Height), _table.StallSpeed(state.Height));
            if (speed < slowest)
            {
                targets.Speed = slowest;
                return;
            }

            double angle = Atan2(state.Height - plan.Final.EndHeight, Max(plan.Path.DistanceToGo, 1));
            targets.Vertical   = VerticalMode.CLIMB_ANGLE;
            targets.ClimbAngle = -Clamp(angle, 0, TouchdownPredictor.SteepestFinal);

            // an engine that is too weak to count on stays at idle
            targets.SpeedMode = SpeedMode.OFF;
        }
    }
}
