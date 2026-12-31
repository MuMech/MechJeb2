/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>What the plane does on its way to the final.</summary>
    public enum LandingStep
    {
        /// <summary>It has no path yet, and flies straight on.</summary>
        PLANNING,
        STRAIGHT,
        TURN,

        /// <summary>Round and round, to use up its height.</summary>
        SPIRAL,

        /// <summary>The last part of the circle, that ends on the final.</summary>
        LAST_TURN
    }

    /// <summary>
    ///     Lands a plane on a runway from any height, with its engine or without.  A plan says which way it takes and how the landing will
    ///     end, and one small class flies each phase.  An engine that is too weak to count on stays at idle until the flare, unless the
    ///     runway is out of reach of a glide.
    /// </summary>
    public sealed class Landing : IPlaneProcedure, IFinal
    {
        /// <summary>The nose stays this far under the angle at which the tail touches [rad].</summary>
        private static readonly double _tailMargin = Deg2Rad(2);

        private readonly Runway           _runway;
        private readonly GlideTable       _table;
        private readonly bool             _mayUseEngine;
        private readonly LandingContext   _landing;
        private readonly LandingPlanner   _planner;
        private readonly PlanKeeper       _keeper;
        private readonly PathOfThePlan    _pathOfThePlan;
        private readonly SpeedsWithEngine _speeds;
        private readonly EngineOnTheFinal _engine;
        private readonly LandingGates     _gates;
        private readonly EndOfTheGlide    _end;
        private readonly MeasuredLoss     _loss = new MeasuredLoss();
        private readonly GlideSpeedHold   _speedHold;

        private readonly GearNearTheGround _gear = new GearNearTheGround();

        private readonly FallUntilItFlies _fall;
        private readonly FlyToTheFinal    _toTheFinal;
        private readonly ShortOfTheRunway _short;
        private readonly FlyTheFinal      _final;
        private readonly Touchdown        _touchdown;
        private readonly StopOnTheRunway  _stop;
        private readonly GoAround         _goAround;

        /// <param name="runway"></param>
        /// <param name="table">Filled in, for the plane as it will land.</param>
        /// <param name="mayUseEngine">Without it the plane glides, whatever its engine can do.</param>
        /// <param name="glideAngle">Of the final with an engine [rad].</param>
        public Landing(Runway runway, GlideTable table, bool mayUseEngine, double glideAngle = 3 * PI / 180)
        {
            _runway       = runway;
            _table        = table;
            _mayUseEngine = mayUseEngine;
            Phase         = mayUseEngine ? LandingPhase.TO_THE_FINAL : LandingPhase.WAITING;

            var predictor = new TouchdownPredictor(runway, table);
            _speedHold     = new GlideSpeedHold(table);
            _landing       = new LandingContext(runway, table) { Aim = predictor.Aim, CountsOnTheEngine = mayUseEngine };
            _planner       = new LandingPlanner(runway, table, predictor);
            _pathOfThePlan = new PathOfThePlan(_landing);
            _speeds        = new SpeedsWithEngine(runway, table, predictor, glideAngle);
            _engine        = new EngineOnTheFinal(runway, table, _speeds);
            _gates         = new LandingGates(runway, _speeds);
            _end           = new EndOfTheGlide(runway, table, _planner, predictor.Aim);
            _keeper        = new PlanKeeper(table, _planner, _end, _speeds, mayUseEngine, glideAngle);

            _fall       = new FallUntilItFlies(table, _planner);
            _goAround   = new GoAround(_speeds, _engine);
            _toTheFinal = new FlyToTheFinal(table, _planner, _speeds, _goAround, _speedHold);
            _short      = new ShortOfTheRunway(table, _end, _speeds, _speedHold);
            _final      = new FlyTheFinal(table, _end, _speeds, glideAngle, _gates, _engine, _goAround);
            _touchdown  = new Touchdown();
            _stop       = new StopOnTheRunway(_touchdown);
        }

        // ---- where it is ----

        public LandingPhase Phase { get; private set; }

        /// <summary>For the way to the final.</summary>
        public LandingStep Step
        {
            get
            {
                // with fewer rounds left than this it turns onto the final, and doesn't spiral any more
                const double LAST_TURN_ROUNDS = 0.5;

                if (Plan == null)
                    return LandingStep.PLANNING;

                GlidePath path = Plan.Path;
                if (path.RoundsLeft > LAST_TURN_ROUNDS)
                    return LandingStep.SPIRAL;
                if (path.DistanceToGo < path.LengthWithCircle)
                    return LandingStep.LAST_TURN;
                return path.IsStraightHere ? LandingStep.STRAIGHT : LandingStep.TURN;
            }
        }

        private bool IsOnTheWay => Phase == LandingPhase.TO_THE_FINAL || Phase == LandingPhase.SHORT;

        private bool IsBeforeTheFinal => Phase == LandingPhase.WAITING || IsOnTheWay;

        /// <summary>The plane glides, or would with the next plan.</summary>
        private bool IsWithoutEngine
        {
            get
            {
                if (Phase == LandingPhase.GO_AROUND)
                    return false;
                return Plan == null ? !_landing.CountsOnTheEngine : !Plan.HasEngine;
            }
        }

        /// <summary>On a final with an engine, above the gates.</summary>
        private bool IsHighOnTheFinal => Phase == LandingPhase.FINAL && !IsWithoutEngine && _gates.IsAboveBoth;

        /// <summary>On a final with an engine, from the first gate on.</summary>
        private bool IsLowOnTheFinal => Phase == LandingPhase.FINAL && !IsWithoutEngine && !_gates.IsAboveBoth;

        /// <summary>The wheels may still touch for a moment: the gear stays out until the plane is well above the ground.</summary>
        private bool IsLowInAGoAround => Phase == LandingPhase.GO_AROUND && _landing.Configuration.GearDown;

        public bool IsNearTheGround =>
            IsLowOnTheFinal || IsLowInAGoAround
            || Phase == LandingPhase.FLARE || Phase == LandingPhase.ROLLOUT || Phase == LandingPhase.LANDED;

        public PlaneConfiguration? Configuration => _landing.Configuration;

        // ---- the plan ----

        /// <summary>The way that is flown, or null as long as there is none.</summary>
        public LandingPlan? Plan => _landing.Plan;

        /// <summary>The path to the start of the final, or null when the plane isn't on it.</summary>
        public IPathAhead? PathToTheFinal => Phase == LandingPhase.TO_THE_FINAL && Plan != null ? _pathOfThePlan : null;

        /// <summary>How the landing will end, by the last look at it: that of the plan, or the one from where the plane was at a gate.</summary>
        public TouchdownPrediction Present => _landing.Present;

        /// <summary>How many times it still goes round before the final.</summary>
        public double RoundsLeft => Plan?.Path.RoundsLeft ?? 0;

        /// <summary>
        ///     How much of what it can lose on purpose the plane has to.  Below 0 energy is missing: an engine makes up for that, and
        ///     without one the runway may be out of reach.
        /// </summary>
        public double Use => Plan?.Use ?? -1;

        /// <summary>
        ///     The plane has more height than any way to the runway can use up.  It loses height as fast as it can, and has a plan lower
        ///     down, or lands late on the way straight in.
        /// </summary>
        public bool IsTooHigh => Phase == LandingPhase.TO_THE_FINAL && (Plan?.EndsTooHigh ?? _landing.IsTooHigh);

        /// <summary>
        ///     The plane doesn't get to the runway.  It has no plan then, or still flies one that costs much more than it has, because
        ///     there is no other way.
        /// </summary>
        public bool FallsShort => Phase == LandingPhase.SHORT || HasAPlanThatFallsShort;

        private bool HasAPlanThatFallsShort => Phase == LandingPhase.TO_THE_FINAL && Plan != null && Plan.FallsShort;

        /// <summary>How much of its path is left where the plane comes down [m].  0 when it gets there.</summary>
        public double MissingDistance
        {
            get
            {
                if (HasAPlanThatFallsShort)
                    return Plan!.MissingDistance;
                return Phase == LandingPhase.SHORT ? _planner.MissingDistance : 0;
            }
        }

        /// <summary>How many times a plan was looked for.</summary>
        public int Plans => _keeper.Searches;

        /// <summary>It looks for a plan, and flies the one before it meanwhile, or straight on.</summary>
        public bool IsPlanning => _planner.IsSearching;

        /// <summary>The measured loss of a glide over the one of the table.</summary>
        public double Factor => _landing.LossFactor;

        // ---- the touchdown ----

        /// <summary>Equivalent airspeeds [m/s].  The first one is for a final with an engine.</summary>
        public double ApproachSpeed => _speeds.ApproachSpeed;
        public double TouchdownSpeed => _landing.TouchdownSpeed;

        /// <summary>With an engine, see <see cref="SpeedsWithEngine.StallSpeed" />.</summary>
        public double StallSpeedAtTouchdown => _speeds.StallSpeed;

        /// <summary>Where the wheels should touch, from the start of the runway [m].</summary>
        public double Aim => _landing.Aim;

        /// <summary>A glide is planned with the flaps out for the pull-out.</summary>
        public bool UsesFlaps => _end.UsesFlaps;

        /// <summary>The plane glides so steeply that it would stall before it is level: it can't land without an engine.</summary>
        public bool IsTooSteep => _planner.IsTooSteep;

        /// <summary>The brakes can't stop the plane on the runway.  A warning: it lands all the same.</summary>
        public bool RunwayIsTooShort => IsWithoutEngine ? MissingRunwayOfAGlide > 0 : _speeds.RunwayIsTooShort;

        /// <summary>By how much, with some to spare [m].  0 when it is long enough, and infinite when it isn't known.</summary>
        public double MissingRunway => IsWithoutEngine ? MissingRunwayOfAGlide : _speeds.MissingRunway;

        private double MissingRunwayOfAGlide => Plan == null ? _end.MissingRunway : _end.MissingRunwayFor(Plan.Touchdown);

        /// <summary>Where the pull-out of a glide begins: from the start of the runway, and above the runway [m].</summary>
        public double PullOutX => _end.Final.EndAlong;
        public double PullOutHeight => _end.Final.EndHeight - _runway.StartHeight;

        /// <summary>
        ///     Until the first gate, or until the final of a glide.  The table may be filled in anew only while this is true: the speeds
        ///     are found again from it then, and later only predictions are made with it.
        /// </summary>
        public bool SpeedsMayChange => IsBeforeTheFinal || IsHighOnTheFinal;

        /// <summary>How many landings were predicted, to choose the touchdown speed with an engine and to decide on a go-around.</summary>
        public int Predictions => _speeds.Predictions;

        /// <summary>The landing with an engine from where the plane is.</summary>
        public TouchdownPrediction PredictFromHere(in PlaneState state, PlaneAutopilot autopilot) => _speeds.PredictFromHere(state, autopilot);

        public GoAroundReason LastReason => _goAround.LastReason;
        public int            GoArounds  => _goAround.Count;

        /// <summary>
        ///     After too many tries the plane only circles before the final, and leaves the landing to the player.  Without its engine it
        ///     can't, and lands.
        /// </summary>
        public bool HasGivenUp => Phase == LandingPhase.TO_THE_FINAL && !IsWithoutEngine && _goAround.HasGivenUp;

        // ---- the final ----

        /// <summary>How far above the glide path a plane with an engine is [m].</summary>
        public double AbovePath => _final.AbovePath;

        public double FinalLeft
        {
            get
            {
                // before the final of a glide its length isn't settled: this is a usual one
                const double USUAL_LENGTH = 3000;

                switch (Phase)
                {
                    case LandingPhase.TO_THE_FINAL:
                        return IsWithoutEngine ? USUAL_LENGTH : Max(-_speeds.StartOfFinal, 0);
                    case LandingPhase.GO_AROUND:
                        return Max(-_speeds.StartOfFinal, 0);
                    case LandingPhase.FINAL:
                        return Max(-_landing.Place.X, 0);
                    default:
                        return 0;
                }
            }
        }

        public double HeightOnFinal(double along) => IsWithoutEngine ? HeightOnAGlide(along) : _speeds.HeightOnTheFinal(along);

        /// <summary>Down to the pull-out, and from there to the aim.  Before the final it is the shallowest one the plane can fly.</summary>
        private double HeightOnAGlide(double along)
        {
            FinalShape final = _end.Final;
            double ground = _runway.HeightAt(Aim);
            if (along > final.EndAlong)
                return Lerp(final.EndHeight, ground, Clamp01((along - final.EndAlong) / (Aim - final.EndAlong)));

            double bestGlideSlope = _table.DragOverWeight(final.EndHeight, _table.BestSpeed(final.EndHeight), 1);
            double slope = Phase == LandingPhase.FINAL ? Tan(_final.AngleOfTheGlide) : bestGlideSlope;
            return final.EndHeight + (final.EndAlong - along) * slope;
        }

        // ---- what the player does ----

        public void Restart()
        {
            if (IsBeforeTheFinal)
                _keeper.StartAgain(_landing);
        }

        /// <summary>
        ///     Breaks the landing off and comes back for another one, also with an engine that is too weak to climb: the player decides.
        ///     Does nothing before the landing has found its speeds, and never for a landing that may not use the engine.
        /// </summary>
        public void GoAround()
        {
            bool isInTheAir = IsOnTheWay || Phase == LandingPhase.FINAL || Phase == LandingPhase.FLARE;
            if (_mayUseEngine && _speeds.AreKnown && isInTheAir)
                Phase = _goAround.Begin(GoAroundReason.ASKED, _landing);
        }

        // ---- each step ----

        public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            targets.ProcedureMovesFlaps   = true;
            autopilot.Model.AngleAtGround = autopilot.Undercarriage.TailAngle - _tailMargin;
            _landing.Autopilot            = autopilot;
            _landing.Place                = RunwayMap.PlaceOf(state, _runway);
            _landing.PlanetRadius         = state.PlanetRadius;
            _landing.BankOfTheHolds       = autopilot.Limits.Bank;

            if (_mayUseEngine)
                FindTheSpeeds(state, autopilot);
            else
                PrepareTheTable(state);

            // they are known after some steps, and the place of the final depends on them
            if (_mayUseEngine && !_speeds.AreKnown)
            {
                PutTheGearDownWhenLow(state);
                return;
            }

            var flight = new FlightAngles(state);
            _loss.FollowTheBrakes(state, _landing);
            if (IsWithoutEngine)
                PrepareTheGlide(state, flight, ref targets);
            else
                PrepareTheLandingWithEngine(state);
            if (IsOnTheWay)
                KeepThePlan(state);

            LetTheGearGoIn();
            LandingPhase next = FlierOf(Phase).Fly(state, flight, _landing, ref targets);
            bool needsAnotherPlan = next == LandingPhase.TO_THE_FINAL || next == LandingPhase.SHORT;
            if (Phase == LandingPhase.GO_AROUND && needsAnotherPlan)
                _keeper.StartAgain(_landing);
            GoTo(next, state);
            PutTheGearDownWhenLow(state);
        }

        // ---- the gear before the flare ----

        /// <summary>It goes in again behind high ground, unless the phase or the height wants it down.  On a final with an engine it stays.</summary>
        private void LetTheGearGoIn()
        {
            bool mayGoIn = IsBeforeTheFinal || GlidesByAPlan;
            if (mayGoIn)
                _landing.Configuration.GearDown = false;
        }

        /// <summary>The gear is down before the flare can begin, whatever the phase wants.  A go-around has its own rule.</summary>
        private void PutTheGearDownWhenLow(in PlaneState state)
        {
            if (Phase == LandingPhase.GO_AROUND)
                return;

            if (GlidesByAPlan)
                KeepTheGearDownNearTheEnd(state);
            else
                _gear.ForgetTheEnd();
            _gear.LookAtTheHeight(state.WheelHeight, LowestWithoutGear(state));
            _landing.Configuration.GearDown |= _gear.MustBeDown;
        }

        private bool GlidesByAPlan => Plan != null && IsWithoutEngine && (Phase == LandingPhase.TO_THE_FINAL || Phase == LandingPhase.FINAL);

        private void KeepTheGearDownNearTheEnd(in PlaneState state)
        {
            bool isNearTheEnd = Plan!.Path.DistanceToGo < TouchdownPredictor.GEAR_TIME * state.Velocity.magnitude;
            bool finalWantsIt = Phase == LandingPhase.FINAL && _landing.Configuration.GearDown;
            if (isNearTheEnd || finalWantsIt)
                _gear.KeepItDown();
        }

        /// <summary>The height of the wheels below which the gear must be down [m].</summary>
        private double LowestWithoutGear(in PlaneState state)
        {
            // a plane with an engine holds some height over the runway: below this one it has just been told to land
            const double LOW_WITH_ENGINE = 100;

            // Over the ground a plane that sinks away from its path has less time than along it.  Enough for the gear to come down [s].
            const double SHORTEST_GEAR_TIME = 5;

            if (Phase == LandingPhase.TO_THE_FINAL && !IsWithoutEngine)
                return LOW_WITH_ENGINE;

            // the gear would cost a glider kilometres from higher up, and the plan has it down only near its end
            if (GlidesByAPlan)
                return SHORTEST_GEAR_TIME * state.Velocity.z;

            // a steep glide is through the usual height in some seconds
            double heightForTheGear = TouchdownPredictor.GEAR_TIME * state.Velocity.z;
            return Max(ShortOfTheRunway.STRAIGHT_ON_HEIGHT, heightForTheGear);
        }

        // ---- the phases ----

        private void KeepThePlan(in PlaneState state)
        {
            _keeper.Update(state, _landing);
            bool isTooSlowToGlide = IsWithoutEngine && Plan == null && !_fall.Flies(state);
            if (isTooSlowToGlide)
                GoTo(LandingPhase.WAITING, state);
            else if (_keeper.IsShort)
                GoTo(LandingPhase.SHORT, state);
            else
                GoTo(LandingPhase.TO_THE_FINAL, state);
        }

        /// <summary>A phase that begins forgets what it knew.  Those on the wheels are one to the class that flies them.</summary>
        private void GoTo(LandingPhase next, in PlaneState state)
        {
            ILandingPhase before = FlierOf(Phase);
            ILandingPhase after = FlierOf(next);
            Phase = next;
            if (after != before)
                after.Start(state, _landing);
        }

        private ILandingPhase FlierOf(LandingPhase phase)
        {
            switch (phase)
            {
                case LandingPhase.WAITING:
                    return _fall;
                case LandingPhase.TO_THE_FINAL:
                    return _toTheFinal;
                case LandingPhase.SHORT:
                    return _short;
                case LandingPhase.FINAL:
                    return _final;
                case LandingPhase.FLARE:
                    return _touchdown;
                case LandingPhase.ROLLOUT:
                case LandingPhase.LANDED:
                    return _stop;
                case LandingPhase.GO_AROUND:
                    return _goAround;
                default:
                    throw new ArgumentOutOfRangeException(nameof(phase), phase, null);
            }
        }

        // ---- before each step, with an engine ----

        /// <summary>They follow the weight and the gear until the first gate, and then stay.  This prepares the table too.</summary>
        private void FindTheSpeeds(in PlaneState state, PlaneAutopilot autopilot)
        {
            if (_speeds.AreKnown && !SpeedsMayChange)
                return;

            // the gate makes a prediction of its own, and one step has the time for only one, or for a part of a search
            bool isAtAGate = Phase == LandingPhase.FINAL && _gates.IsAtOne(state);
            _speeds.Update(state, autopilot, Phase == LandingPhase.FINAL, !isAtAGate && !_planner.IsSearching);
        }

        private void PrepareTheLandingWithEngine(in PlaneState state)
        {
            _landing.TouchdownSpeed = _speeds.TouchdownSpeed;
            _landing.Shortage       = _speeds.Shortage;
            _landing.Aim            = _speeds.Aim;
            _engine.Watch(state);
            _engine.SayWhereItGets(state, _landing);

            // for a glide that comes later
            _loss.ForgetTheLastStep();
            _speedHold.Start();
        }

        // ---- before each step, without an engine ----

        private void PrepareTheTable(in PlaneState state)
        {
            if (!_table.IsPreparedFor(state.Mass))
                _table.Prepare(state.Mass, state.GravityNearTheGround);
        }

        private void PrepareTheGlide(in PlaneState state, in FlightAngles flight, ref GuidanceTargets targets)
        {
            PlaneAutopilot autopilot = _landing.Autopilot;
            autopilot.Limits.Bank = PlanKeeper.BankInAGlide;
            _planner.LargestBank  = PlanKeeper.BankInAGlide;

            _loss.KeepForANewTable(state, _landing);
            _end.Update(_landing, IsBeforeTheFinal);
            _landing.TouchdownSpeed   = _end.TouchdownSpeed;
            _landing.Shortage         = 0;
            _landing.Aim              = _end.Aim;
            _landing.HasEngine        = false;
            _landing.UsesTheEngine    = _mayUseEngine && !EngineOnTheFinal.IsDead(state);
            _landing.ReachesTheRunway = _landing.Ground.Reaches(state, _end.Final.EndAlong);

            if (IsOnTheWay || Phase == LandingPhase.FINAL)
                _loss.Measure(state, flight, _landing);
            _planner.MeasuredLoss = Factor;
            Plan?.Energy.PlanWithTheMeasuredLoss(Factor);

            targets.SpeedMode = SpeedMode.OFF;
            targets.Throttle  = 0;
            TakeInFlapsOfAHold(state, autopilot);
        }

        /// <summary>The way to the final is planned without them, and they go out with the gear.</summary>
        private void TakeInFlapsOfAHold(in PlaneState state, PlaneAutopilot autopilot)
        {
            bool flapsAreOut = _table.WithFlaps != null && autopilot.Flaps.AreOut;
            if (IsBeforeTheFinal && flapsAreOut && !_landing.Configuration.GearDown)
                autopilot.Flaps.TakeIn(state.Velocity.magnitude);
        }
    }
}
