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
    ///     Straight down to the runway, to the flare.  With an engine the line is that of the plan and the throttle holds the speed.
    ///     Without one the line goes from where the plane is, and the brakes hold the speed.
    /// </summary>
    public sealed class FlyTheFinal : ILandingPhase
    {
        /// <summary>The nose goes down this long before the glide path is there, as the climb angle follows late [s].</summary>
        private const double DESCENT_LEAD = 4;

        private const double PATH_GAIN = 0.08;

        /// <summary>
        ///     The height is corrected for where the plane will be this much later [s].  The load of a very stable plane follows late, and
        ///     without this it swings about the glide path.
        /// </summary>
        private const double PATH_LEAD = 5;

        /// <summary>How hard the airbrakes work on the speed [1/s].</summary>
        private const double SPEED_GAIN = 0.3;

        private static readonly double _mostBank         = Deg2Rad(20);
        private static readonly double _mostBankInAGlide = Deg2Rad(30);

        private readonly GlideTable       _table;
        private readonly EndOfTheGlide    _end;
        private readonly SpeedsWithEngine _speeds;
        private readonly double           _glideAngle;
        private readonly LandingGates     _gates;
        private readonly EngineOnTheFinal _engine;
        private readonly GoAround         _goAround;

        /// <param name="table">Filled in, for the plane as it will land.</param>
        /// <param name="end">Of a final without an engine.</param>
        /// <param name="speeds">On a final with one.</param>
        /// <param name="glideAngle">With an engine [rad].</param>
        /// <param name="gates"></param>
        /// <param name="engine"></param>
        /// <param name="goAround"></param>
        public FlyTheFinal(GlideTable table, EndOfTheGlide end, SpeedsWithEngine speeds, double glideAngle, LandingGates gates,
            EngineOnTheFinal engine, GoAround goAround)
        {
            _table      = table;
            _end        = end;
            _speeds     = speeds;
            _glideAngle = glideAngle;
            _gates      = gates;
            _engine     = engine;
            _goAround   = goAround;
        }

        /// <summary>
        ///     How steeply a plane without an engine goes down to where the pull-out begins, from where it is [rad].  Before its final it
        ///     is the shallowest that is flown.
        /// </summary>
        public double AngleOfTheGlide { get; private set; } = TouchdownPredictor.ShallowestFinal;

        /// <summary>How far above the glide path a plane with an engine is [m].</summary>
        public double AbovePath { get; private set; }

        public void Start(in PlaneState state, LandingContext landing)
        {
            AngleOfTheGlide = TouchdownPredictor.ShallowestFinal;
            _gates.Start();
            _engine.Start(state);
        }

        public LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            LandingPlan plan = landing.Plan!;
            return plan.HasEngine
                ? FlyDownTheGlidePath(state, flight, landing, ref targets)
                : Glide(state, flight, landing, plan, ref targets);
        }

        // ---- with an engine ----

        private LandingPhase FlyDownTheGlidePath(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            PlaneAutopilot autopilot = landing.Autopilot;
            landing.SteerForTheMiddleLine(state, flight, ref targets);
            autopilot.Limits.Bank = Min(autopilot.Limits.Bank, _mostBank);

            HoldTheGlidePath(state, flight, landing, ref targets);
            double aboveTheRunway = _speeds.AboveTheRunway(state);
            targets.SpeedMode = SpeedMode.EQUIVALENT;
            targets.Speed     = _speeds.OnTheFinal(aboveTheRunway);
            if (aboveTheRunway < SpeedsWithEngine.BEGIN_TO_SLOW)
                Touchdown.AllowTheTouchdownSpeed(state, landing);

            landing.Configuration.GearDown  = true;
            landing.Configuration.Airbrakes = 0;
            if (_engine.IsLost)
                ShortOfTheRunway.DiveForSpeed(state, flight, landing.WheelHeight(state), _speeds.ApproachSpeed, ref targets);

            // an engine that died, or the last moments: moving them costs height
            else if (_gates.IsAboveBoth && MayHaveTheFlapsOut(state, flight, landing))
                autopilot.Flaps.PutOut(state.Velocity.magnitude);

            _engine.LookAtIt(state, flight, landing);
            bool mustFlare = landing.PlanTheFlare(state, flight);
            GoAroundReason reason = ReasonToGoAround(state, flight, landing, mustFlare);
            if (reason != GoAroundReason.NONE)
                return _goAround.Begin(reason, landing);
            return mustFlare ? LandingPhase.FLARE : LandingPhase.FINAL;
        }

        /// <summary>A weak engine can't hold the plane level with them, and on the slope a part of the weight does its work.</summary>
        private bool MayHaveTheFlapsOut(in PlaneState state, in FlightAngles flight, LandingContext landing) =>
            GoesDown(state, flight, landing) || LandingPlanner.CanStayLevelWithFlaps(state, _table);

        /// <summary>The level part of the final is over.</summary>
        private bool GoesDown(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            double along = landing.Runway.Along(state.Place);
            double groundSpeed = flight.Speed * Cos(flight.ClimbAngle);
            double heightSoon = _speeds.HeightOnTheFinal(along + DESCENT_LEAD * groundSpeed);
            return heightSoon < _speeds.HeightBeforeTheFinal;
        }

        private void HoldTheGlidePath(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            double along = landing.Runway.Along(state.Place);
            double pathAngle = GoesDown(state, flight, landing) ? -_glideAngle : 0;

            AbovePath = state.Height - _speeds.HeightOnTheFinal(along);
            double climbsFromPath = flight.Speed * Sin(flight.ClimbAngle - pathAngle);
            double aboveSoon = AbovePath + PATH_LEAD * climbsFromPath;
            double steepest = SpeedsWithEngine.SteepestCorrection;
            double correction = Clamp(-PATH_GAIN * aboveSoon / flight.Speed, -steepest, steepest);
            targets.Vertical   = VerticalMode.CLIMB_ANGLE;
            targets.ClimbAngle = pathAngle + correction;
        }

        /// <summary>At the gates, and for a plane that stays too slow after the first one.</summary>
        /// <returns>None too when the engine is too weak for a second try.</returns>
        private GoAroundReason ReasonToGoAround(in PlaneState state, in FlightAngles flight, LandingContext landing, bool mustFlare)
        {
            // one that sinks very fast has to flare above a gate: it is looked at before that
            bool flaresAboveAGate = mustFlare && _gates.HasOneLeft;
            if (_gates.IsAtOne(state) || flaresAboveAGate)
            {
                _gates.PassOne();
                if (!_engine.CanClimb)
                {
                    SayWhetherItStops(state, landing);
                    return GoAroundReason.NONE;
                }

                GoAroundReason atTheGate = ReasonAtAGate(state, flight, landing);
                if (atTheGate != GoAroundReason.NONE)
                    return atTheGate;
            }

            bool isTooSlow = _gates.StaysTooSlow(state, flight, landing);
            return isTooSlow && _engine.CanClimb ? GoAroundReason.WRONG_SPEED : GoAroundReason.NONE;
        }

        /// <summary>
        ///     A plane that can't go around lands in any case, and the player should know how that ends.  Nothing can be said for one that
        ///     falls short of the runway.
        /// </summary>
        private void SayWhetherItStops(in PlaneState state, LandingContext landing)
        {
            if (!landing.HasEngine)
                return;

            landing.Present = _speeds.PredictFromHere(state, landing.Autopilot);
            _speeds.WarnIfItRunsOff(landing.Present);
        }

        private GoAroundReason ReasonAtAGate(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            GoAroundReason reason = _gates.WhatIsWrong(state, flight, landing, AbovePath);

            // the next try was no better than this one will be, so the predictions are wrong: another one would end the same
            bool wouldEndTheSame = reason == GoAroundReason.CANT_STOP && _goAround.WasForTheStop;
            if (!wouldEndTheSame)
                return reason;

            _speeds.LandAsSlowlyAsItCan(landing.Present);
            return GoAroundReason.NONE;
        }

        // ---- without an engine ----

        private LandingPhase Glide(in PlaneState state, in FlightAngles flight, LandingContext landing, LandingPlan plan,
            ref GuidanceTargets targets)
        {
            PlaneAutopilot autopilot = landing.Autopilot;
            landing.FollowThePlan(state, flight, ref targets);
            autopilot.Limits.Bank = Min(autopilot.Limits.Bank, _mostBankInAGlide);

            // so near to it the direction says nothing any more, and the pull-out itself can begin a little later than planned
            double toThePullOut = Max(plan.Final.EndAlong - landing.Place.X, 1);
            if (toThePullOut > TouchdownPredictor.ANGLE_KEPT_TIME * flight.Speed)
            {
                double toTheEnd = Atan2(state.Height - plan.Final.EndHeight, toThePullOut);
                AngleOfTheGlide = Clamp(toTheEnd, TouchdownPredictor.ShallowestFinal, TouchdownPredictor.SteepestFinal);
            }

            double reference = plan.Energy.GlideSpeed(state.Height);
            double speed = _table.EquivalentSpeed(state.Height, flight.Speed);
            double slowest = TouchdownPredictor.SlowestOnFinal(reference, _table.StallSpeed(state.Height));

            targets.Vertical   = VerticalMode.CLIMB_ANGLE;
            targets.ClimbAngle = -AngleOfTheGlide;
            if (speed < slowest)
            {
                targets.Vertical  = VerticalMode.SPEED;
                targets.SpeedMode = SpeedMode.EQUIVALENT;
                targets.Speed     = slowest;
            }

            landing.Configuration.Airbrakes = BrakesForSpeed(state, flight, landing, speed, reference);
            bool isNearThePullOut = toThePullOut < TouchdownPredictor.GEAR_TIME * flight.Speed;
            landing.Configuration.GearDown |= isNearThePullOut;
            if (isNearThePullOut)
                _end.PutTheFlapsOut(state, autopilot);

            double sink = landing.GroundRise(state) + state.Velocity.z;
            bool mustPullOut = landing.PlanThePullOut(state, flight, landing.WheelHeight(state), sink);
            return mustPullOut ? LandingPhase.FLARE : LandingPhase.FINAL;
        }

        /// <summary>The brakes that bring the speed to the reference on the present path.</summary>
        private double BrakesForSpeed(in PlaneState state, in FlightAngles flight, LandingContext landing, double speed, double reference)
        {
            double effect = _table.BrakesOverWeight(state.Height, speed);
            if (effect <= 0)
                return 0;

            double tooFast = _table.TrueSpeed(state.Height, speed - reference);
            double sine = Sin(-flight.ClimbAngle);
            double airGetsDenser = flight.Speed * flight.Speed * sine / (2 * state.Gravity * _table.ScaleHeight(state.Height));
            double wantedLoss = sine + airGetsDenser + SPEED_GAIN * tooFast / state.Gravity;
            double loss = landing.LossFactor * landing.TableNow.DragOverWeight(state.Height, speed, flight.LoadFactor);
            return Clamp01((wantedLoss - loss) / effect);
        }
    }
}
