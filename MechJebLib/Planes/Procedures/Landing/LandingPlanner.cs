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
    ///     Makes the plan of a landing from where the plane is: the path to the final, with as many rounds as it takes to lose the
    ///     height, the final, and how the landing will end.  With an engine it is the shortest way on which the plane gets down, and the
    ///     final has the slope that is asked for.  Without one the way has to match the energy of the plane, and so does the slope.
    /// </summary>
    public sealed class LandingPlanner
    {
        /// <summary>
        ///     A plane without an engine that needs less than this on its path doesn't get to the end of it.  A little too low is no
        ///     reason to leave a path: the measured loss changes by as much.
        /// </summary>
        public const double LEAST_USE_ON_THE_PATH = -0.3;

        /// <summary>From the present speed to that of the approach, to find the one with the least drag.</summary>
        private const int STEPS_TO_THE_APPROACH = 20;

        private readonly Runway             _runway;
        private readonly GlideTable         _table;
        private readonly TouchdownPredictor _predictor;
        private readonly FinalWithEngine    _finalWithEngine;
        private readonly GlidePlanner       _search = new GlidePlanner();

        /// <summary>The one that the last search was for.</summary>
        private FinalShape _final;

        /// <summary>A plan that was made has it: the next search needs another one.</summary>
        private bool _planHasTheEnergy;

        private double _measuredLoss = 1;

        /// <summary>
        ///     What the plane has to lose on the way to the last final that was asked for.  Each search changes it: a plan has its own,
        ///     see <see cref="LandingPlan.Energy" />.
        /// </summary>
        public GlideEnergy Energy { get; private set; }

        /// <summary>
        ///     What the plane was measured to lose, over what the table says.  The search and the plans to come count with it.  The plan
        ///     that is flown has its own, see <see cref="GlideEnergy.PlanWithTheMeasuredLoss" />.
        /// </summary>
        public double MeasuredLoss
        {
            get => _measuredLoss;
            set
            {
                _measuredLoss = value;
                Energy.PlanWithTheMeasuredLoss(value);
            }
        }

        /// <summary>Of the plans to come [rad].</summary>
        public double LargestBank = Deg2Rad(45);

        public Undercarriage Wheels;

        /// <summary>For the touchdown: out only with a table that has them.</summary>
        public FlapPosition Flaps = FlapPosition.IN;

        /// <summary>
        ///     The lowest equivalent airspeed at which the touchdown with an engine can carry the plane [m/s].  0: the stall speed of the
        ///     table.
        /// </summary>
        public double StallSpeed;

        /// <summary>
        ///     Where the wheels of a plane with an engine should touch, from the start of the runway [m].  Without one it is always the
        ///     aim of the predictor.
        /// </summary>
        public double Aim;

        /// <param name="runway"></param>
        /// <param name="table">Filled in for the plane as it will land.  It has to be prepared for its mass when a search starts.</param>
        /// <param name="predictor">For the same runway and table.</param>
        public LandingPlanner(Runway runway, GlideTable table, TouchdownPredictor predictor)
        {
            _runway          = runway;
            _table           = table;
            _predictor       = predictor;
            _finalWithEngine = new FinalWithEngine(runway, table);
            Energy           = new GlideEnergy(table);
            Aim              = predictor.Aim;
        }

        public bool IsSearching => _search.IsSearching;

        /// <summary>
        ///     How much of the best path is left where the plane comes down, when the last search found no plan [m].  0 when it
        ///     <see cref="IsTooHigh" />, and when the plane is far too low for every path.
        /// </summary>
        public double MissingDistance { get; private set; }

        /// <summary>
        ///     The last search found no way that fits, and the plane is too high: near the runway the ways are too short to lose the height
        ///     on, and one with another round is too long.  Without an engine there can be a plan all the same, on which the plane touches
        ///     down late: see <see cref="LandingPlan.EndsTooHigh" />.
        /// </summary>
        public bool IsTooHigh { get; private set; }

        /// <summary>
        ///     The plane would stall before it is level, or dive: with the last end without an engine that was asked for it can't land.
        ///     Never with an engine.
        /// </summary>
        public bool IsTooSteep { get; private set; }

        private GlideTable TableForLanding => Flaps == FlapPosition.OUT ? _table.WithFlaps! : _table;

        /// <summary>
        ///     The engine can bring the plane to the runway in level flight, at some speed between that of the approach and the present
        ///     one.  Whether it can go around is another question: see <see cref="EngineRule.CanClimb" />.  The full thrust is that at the
        ///     present speed.  A propeller has less of it the faster the plane flies, so a fast one may have more engine than this says.
        ///     The engine has to be enough for the drag of the gear too.  Before the gear is down this is what the plane has to spare in
        ///     its turns.  The flaps don't count: they come out for the final, whose slope carries a part of the weight.
        /// </summary>
        /// <param name="state"></param>
        /// <param name="table">For the plane as it flies to the final.</param>
        public static bool HasEnoughEngine(in PlaneState state, GlideTable table)
        {
            double withGear = (1 + TouchdownPredictor.GEAR_DRAG) * LeastDragOverWeight(state, table);
            return ThrustOverWeight(state, table) >= withGear;
        }

        /// <summary>
        ///     The same with nothing to spare, and without the gear.  A way that counts on the engine is kept that long: the drag
        ///     changes a little with the speed and the height, and one that is barely enough would come and go with it.
        /// </summary>
        public static bool CanStayLevel(in PlaneState state, GlideTable table) =>
            ThrustOverWeight(state, table) >= LeastDragOverWeight(state, table);

        /// <summary>
        ///     The same with the gear and the flaps out.  One that can't has to wait with its flaps for the slope of the final.  True when
        ///     the table doesn't know the plane with them.
        /// </summary>
        public static bool CanStayLevelWithFlaps(in PlaneState state, GlideTable table) =>
            table.WithFlaps == null || HasEnoughEngine(state, table.WithFlaps);

        /// <summary>The weight near the ground, as for the drag: a fast plane over a round world weighs less for a while.</summary>
        private static double ThrustOverWeight(in PlaneState state, GlideTable table) => state.FullThrust / (state.Mass * table.Gravity);

        private static double LeastDragOverWeight(in PlaneState state, GlideTable table)
        {
            double present = table.EquivalentSpeed(state.Height, state.Velocity.magnitude);
            double approach = FinalWithEngine.APPROACH_SPEED * table.StallSpeed(state.Height);
            double leastDrag = double.PositiveInfinity;
            for (int i = 0; i <= STEPS_TO_THE_APPROACH; i++)
            {
                double speed = Lerp(present, approach, (double)i / STEPS_TO_THE_APPROACH);
                double dragOverWeight = table.DragOverWeight(state.Height, speed, 1);
                leastDrag = Min(leastDrag, dragOverWeight);
            }

            return leastDrag;
        }

        /// <summary>Begins to look for a plan from here.  A search that still runs is given up.</summary>
        /// <param name="state"></param>
        /// <param name="hasEngine">The landing may use the engine, and <see cref="HasEnoughEngine" />.</param>
        /// <param name="glideAngle">Of the final with an engine [rad].</param>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        public void Start(in PlaneState state, bool hasEngine, double glideAngle, double touchdownSpeed)
        {
            MapPoint place = RunwayMap.PlaceOf(state, _runway);
            double speed = state.Velocity.magnitude;
            if (hasEngine)
                StartWithEngine(place, state.Height, speed, glideAngle, touchdownSpeed);
            else
                StartWithoutEngine(place, state.Height, speed, touchdownSpeed);
        }

        /// <summary>Gives up the search that runs.</summary>
        public void StopSearch() => _search.StopSearch();

        /// <summary>
        ///     Plans the end of a landing without an engine, and no way to it: whether the plane can land so is known without a search,
        ///     see <see cref="IsTooSteep" />.  A search that still runs is given up.
        /// </summary>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        public FinalShape EndWithoutEngine(double touchdownSpeed)
        {
            PrepareTheEnergy();
            _final = PullOutFor(touchdownSpeed);
            Energy.EndAtThePullOut(_final, TableForLanding, HeightAtThePullOut);
            return _final;
        }

        /// <summary>
        ///     The table was filled in anew, or the flaps have changed: the plan of a glide gets another end and other speeds, and keeps its
        ///     path.  A search goes on with the old ones.  With an engine the plane flies to its final at the speeds of
        ///     <see cref="SpeedsWithEngine" />, which follow the table by themselves.
        /// </summary>
        /// <param name="plan">Without an engine.</param>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        public void RenewTheEnd(LandingPlan plan, double touchdownSpeed)
        {
            FinalShape final = PullOutFor(touchdownSpeed);
            plan.Energy.LargestBank = LargestBank;
            plan.Energy.PlanWithTheMeasuredLoss(_measuredLoss);
            plan.Energy.EndAtThePullOut(final, TableForLanding, HeightAtThePullOut);
            plan.Renew(PlanTheFinal(plan.Path, plan.Energy, final, plan.Use));
        }

        /// <summary>
        ///     The final of a plan with one round before it, for a plane that is at its start and can't fly it yet.  It takes over the
        ///     energy of the plan, whose end it has.  A search that still runs is given up.
        /// </summary>
        /// <param name="plan"></param>
        /// <param name="radius">[m]</param>
        public LandingPlan RoundBeforeTheFinal(LandingPlan plan, double radius)
        {
            StopSearch();
            return plan.OnAnotherPath(plan.Path.RoundBeforeTheFinal(radius));
        }

        private void PrepareTheEnergy()
        {
            StopSearch();
            if (_planHasTheEnergy)
                Energy = new GlideEnergy(_table);
            _planHasTheEnergy  = false;
            Energy.LargestBank = LargestBank;
            Energy.PlanWithTheMeasuredLoss(_measuredLoss);
        }

        /// <summary>Of the centre of mass of a plane that stands where a landing without an engine touches down [m].</summary>
        private double HeightAtThePullOut => _runway.HeightAt(_predictor.Aim) + Wheels.StandingHeight;

        private FinalShape PullOutFor(double touchdownSpeed)
        {
            FinalShape final = _predictor.PullOutFor(touchdownSpeed, new Deployment(Flaps, false), Wheels, out bool isTooSteep);
            IsTooSteep = isTooSteep;
            return final;
        }

        private FinalShape GlidePathFor(double glideAngle, double touchdownSpeed)
        {
            double ground = _runway.HeightAt(Aim);
            double usualStall = TableForLanding.StallSpeed(ground);
            double stallSpeed = StallSpeed > 0 ? StallSpeed : usualStall;
            FinalShape final = _finalWithEngine.ShapeFor(glideAngle, Aim, touchdownSpeed, stallSpeed, Flaps, Wheels);

            // for a slow touchdown on a short runway the plane slows down only near the ground
            double usualTouchdown = FinalWithEngine.TOUCHDOWN_SPEED * usualStall;
            double usualSpeed = _finalWithEngine.SpeedHeldFor(usualTouchdown, usualStall, ground, Flaps);
            final.ApproachSpeed = Max(final.EndSpeed, usualSpeed);
            IsTooSteep          = false;
            return final;
        }

        private void StartWithEngine(in MapPoint place, double height, double speed, double glideAngle, double touchdownSpeed)
        {
            PrepareTheEnergy();
            _final = GlidePathFor(glideAngle, touchdownSpeed);
            Energy.EndAtTheFlare(_final);

            double heightBefore = _final.EndHeight + FinalWithEngine.JOINING_HEIGHT;
            double speedBefore = FinalWithEngine.SPEED_BEFORE_FINAL * _table.TrueSpeed(heightBefore, _final.ApproachSpeed);
            FinalOnASlope final = FinalWithEngine.OnASlope(glideAngle, speedBefore);
            double shortestFinal = FinalWithEngine.ShortestLength(glideAngle, speedBefore);
            _search.StartSearchWithEngine(Energy, _final.EndAlong, final, shortestFinal, place, height, speed);
        }

        private void StartWithoutEngine(in MapPoint place, double height, double speed, double touchdownSpeed)
        {
            EndWithoutEngine(touchdownSpeed);
            _search.StartSearch(Energy, _final.EndAlong, place, height, speed);
        }

        /// <summary>
        ///     The plane is so near to the final that its path isn't changed any more: no search from the last turn on.  By where
        ///     <see cref="LookAgain" /> saw it last.
        /// </summary>
        public static bool IsSettled(LandingPlan plan, in PlaneState state)
        {
            const double SHARE_OF_A_ROUND = 0.2;

            // the circle of the path can be wider than the tightest turn
            bool isOnTheLastTurn = plan.Path.IsOnTheCircle && plan.Path.RoundsLeft < SHARE_OF_A_ROUND;
            double tightestTurn = SHARE_OF_A_ROUND * TAU * plan.Energy.TurnRadius(state.Height);
            return isOnTheLastTurn || plan.Path.DistanceToGo < plan.Path.FinalLength + tightestTurn;
        }

        /// <summary>Does the search's work of one physics step.  At its end the better plan is the one to fly.</summary>
        /// <param name="state"></param>
        /// <param name="present">The plan that is flown, or null.</param>
        /// <returns>
        ///     The present plan as long as the search goes on.  At its end null when the plane can't fly any way.  With an engine it
        ///     <see cref="IsTooHigh" /> then.  Without one it is too low, see <see cref="MissingDistance" />, or too low for a round and too
        ///     high for the rest.
        /// </returns>
        public LandingPlan? Continue(in PlaneState state, LandingPlan? present)
        {
            if (!_search.IsSearching || !_search.ContinueSearch())
                return present;

            MissingDistance = 0;
            IsTooHigh       = false;
            if (present == null)
                return TheFoundOne(state);

            LookAgain(state, present);
            if (present.HasEngine == _final.HasEngine)
                return TheBetterOf(present, state);

            // the engine works again: a glide is a detour then, unless it is nearly at its end
            bool fits = GetsThere(present.Use, present.HasEngine) && !EndsTooHigh(present.Use);
            bool isAGoodGlide = !present.HasEngine && fits && IsSettled(present, state);
            return isAGoodGlide ? present : TheFoundOne(state);
        }

        /// <summary>Both from where the plane is now: it has flown on during the search.</summary>
        private LandingPlan? TheBetterOf(LandingPlan present, in PlaneState state)
        {
            // so near to the final another path would be a round
            if (IsSettled(present, state) && GetsThere(present.Use, present.HasEngine))
            {
                IsTooHigh = present.EndsTooHigh;
                return present;
            }

            if (_search.HasPath)
            {
                PathFit found = FitFound(state);
                var kept = new PathFit(present.Use, present.Path.DistanceToGo);
                if (GetsThere(found.Use, _final.HasEngine) && _search.IsBetter(found, kept))
                    return TheFoundOne(state);
            }

            return CanBeFlown(present.Path, present.Energy, present.Use, state) ? present : TheFoundOne(state);
        }

        private LandingPlan? TheFoundOne(in PlaneState state)
        {
            if (_search.HasPath)
            {
                double use = FitFound(state).Use;
                if (CanBeFlown(_search.Found, Energy, use, state))
                    return MakePlan(state, use);
            }
            else
                IsTooHigh = _search.IsTooHighForTheLine;

            return TheWayStraightIn(state);
        }

        /// <summary>
        ///     For a plane without an engine that doesn't get to the end of any other way.  On the line of the runway it goes straight in
        ///     even if it is too high for that: it touches down late, and that is better than beside the runway.
        /// </summary>
        /// <returns>Null when it isn't lined up, or too low.</returns>
        private LandingPlan? TheWayStraightIn(in PlaneState state)
        {
            if (_final.HasEngine || !_search.TakeTheWayStraightIn(state.Height))
                return null;

            double use = FitFound(state).Use;
            if (!GetsThere(use, false))
            {
                // it is the shortest way, so no other one is less short
                IsTooHigh       = false;
                MissingDistance = DistanceShort(_search.Found, Energy, state);
                return null;
            }

            IsTooHigh       = EndsTooHigh(use);
            MissingDistance = 0;
            return MakePlan(state, use);
        }

        /// <summary>
        ///     The plane gets to the end of the path.  Without an engine it may be too high there: on any other way it would end beside the
        ///     runway.  With one it can always go round once more.  Notes whether the plane is too high, or how far it is short.
        /// </summary>
        /// <param name="path"></param>
        /// <param name="glide"></param>
        /// <param name="use">Of the path.</param>
        /// <param name="state"></param>
        private bool CanBeFlown(GlidePath path, GlideEnergy glide, double use, in PlaneState state)
        {
            MissingDistance = 0;
            if (GetsThere(use, _final.HasEngine))
            {
                IsTooHigh = EndsTooHigh(use);
                return !IsTooHigh || !_final.HasEngine;
            }

            // too low for a round, and too high for the straight line to the end: the plane isn't short
            IsTooHigh = _search.IsTooHighForTheLine;
            if (!IsTooHigh)
                MissingDistance = DistanceShort(path, glide, state);
            return false;
        }

        /// <summary>With an engine it always does.</summary>
        private static bool GetsThere(double use, bool hasEngine) => hasEngine || use > LEAST_USE_ON_THE_PATH;

        private static bool EndsTooHigh(double use) => use > PathWithoutEngine.MOST_USE;

        private PathFit FitFound(in PlaneState state) =>
            _search.FitFound(RunwayMap.PlaceOf(state, _runway), state.Height, state.Velocity.magnitude);

        private static double DistanceShort(GlidePath path, GlideEnergy glide, in PlaneState state)
        {
            double energy = glide.Usable(state.Height, state.Velocity.magnitude, 0);
            return Max(path.DistanceToGo - path.LongestGlide(glide, energy), 0);
        }

        /// <summary>For a plan that isn't flown because it is barely in reach: goes to <see cref="MissingDistance" />.</summary>
        public void TellHowShortItIs(LandingPlan plan, in PlaneState state) =>
            MissingDistance = DistanceShort(plan.Path, plan.Energy, state);

        /// <summary>Finds the plane on the path of a plan, and what the plan needs from there.</summary>
        public void LookAgain(in PlaneState state, LandingPlan plan)
        {
            MapPoint place = RunwayMap.PlaceOf(state, _runway);
            plan.Path.Follow(place.X, place.Y);
            double energy = plan.Energy.Usable(state.Height, state.Velocity.magnitude, Clamp01(plan.Use));
            plan.Use             = plan.Energy.Fit(plan.Path, energy, plan.Path.DistanceToGo);
            plan.MissingDistance = plan.FallsShort ? DistanceShort(plan.Path, plan.Energy, state) : 0;
        }

        // ---- the plan for the path that was found ----

        private LandingPlan MakePlan(in PlaneState state, double use)
        {
            GlidePath path = _search.Found.Copy();
            MapPoint place = RunwayMap.PlaceOf(state, _runway);
            path.Follow(place.X, place.Y);
            _planHasTheEnergy = true;
            return new LandingPlan(path, Energy, PlanTheFinal(path, Energy, _final, use), use);
        }

        /// <summary>The final of a path, and how it will end.</summary>
        /// <param name="path"></param>
        /// <param name="glide">For the end of this final.</param>
        /// <param name="final"></param>
        /// <param name="use">Of the path.</param>
        private PlannedFinal PlanTheFinal(GlidePath path, GlideEnergy glide, in FinalShape final, double use) =>
            final.HasEngine ? FinalOnTheGlidePath(final) : FinalOfAGlide(path, glide, final, use);

        private PlannedFinal FinalOnTheGlidePath(in FinalShape final)
        {
            FinalState start = _finalWithEngine.WhereItBeginsToSlow(final);
            return new PlannedFinal
            {
                Shape          = final,
                Touchdown      = _predictor.From(start, final, Wheels),
                Aim            = Aim,
                HeightAtTheAim = _runway.HeightAt(Aim) + Wheels.StandingHeight
            };
        }

        /// <summary>
        ///     Its slope follows from what the plane loses on it.  The touchdown is predicted for the energy the plane comes with, which
        ///     can be more than that.
        /// </summary>
        private PlannedFinal FinalOfAGlide(GlidePath path, GlideEnergy glide, FinalShape final, double use)
        {
            // a use beyond that of the airbrakes asks for more speed, and the final is flown at its own
            double useOnFinal = Min(Clamp01(use), glide.UseOfBrakes);
            double needed = path.EnergyNeeded(glide, useOnFinal, path.FinalLength);
            double heightNeeded = glide.HeightOf(needed, useOnFinal, final.EndHeight);
            final.Slope = Atan2(heightNeeded - final.EndHeight, path.FinalLength);

            double energy = EnergyAtTheFinal(path, glide, use);
            double height = glide.HeightOf(energy, use, final.EndHeight);
            double speed = _table.TrueSpeed(height, glide.Speed(height, use));
            var start = new FinalState
            {
                Along  = final.EndAlong - path.FinalLength,
                Height = height,
                Speed  = speed,
                Sink   = speed * Sin(final.Slope)
            };
            return new PlannedFinal
            {
                Shape          = final,
                Touchdown      = _predictor.From(start, final, Wheels),
                Aim            = _predictor.Aim,
                HeightAtTheAim = HeightAtThePullOut
            };
        }

        /// <summary>What a plane with this use still has when its final begins, with all that it can't lose on the way there [m].</summary>
        private static double EnergyAtTheFinal(GlidePath path, GlideEnergy glide, double use)
        {
            double energy = glide.EnergyFor(path, Clamp01(use), path.FinalLength);
            bool hasTooMuch = use > 1;
            if (!hasTooMuch)
                return energy;

            // on the whole path it loses as much as it can, and what is over that stays
            double has = glide.EnergyFor(path, use, path.DistanceToGo);
            double canLose = glide.EnergyFor(path, 1, path.DistanceToGo);
            return energy + has - canLose;
        }
    }
}
