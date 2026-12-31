/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Keeps the way to the final right until the plane is there: looks at the plan each second, and asks for another one when it
    ///     doesn't fit any more, or when the engine has become too weak to count on or strong enough again.
    /// </summary>
    public sealed class PlanKeeper
    {
        /// <summary>Between two looks at the plan, and between two searches [s].</summary>
        private const double TIME_BETWEEN_LOOKS    = 1;
        private const double TIME_BETWEEN_SEARCHES = 4;

        /// <summary>
        ///     A plan is kept as long as the use it needs is between these.  Outside them there is still enough left for a better one:
        ///     near the ground it is too late.  With an engine only the second one counts, as thrust makes up for what is missing.
        /// </summary>
        private const double LEAST_USE = 0.25;
        private const double MOST_USE  = 0.75;

        /// <summary>The use of the first plan that a plane takes which was short, and flew on all the thrust of a weak engine.</summary>
        private const double LEAST_USE_AFTER_THE_THRUST = 0.1;

        /// <summary>The limit of the holds is one for comfort: a turn that wide costs a plane without an engine too much height.</summary>
        public static readonly double BankInAGlide = Deg2Rad(45);

        private readonly GlideTable       _table;
        private readonly LandingPlanner   _planner;
        private readonly EndOfTheGlide    _end;
        private readonly SpeedsWithEngine _speeds;
        private readonly bool             _mayUseEngine;
        private readonly double           _glideAngle;

        /// <summary>It looks once a second, so low down it believes what it sees at once.</summary>
        private readonly EngineToCountOn _engine = new EngineToCountOn();

        private double _lastLook   = double.NegativeInfinity;
        private double _lastSearch = double.NegativeInfinity;

        /// <param name="table">For the plane as it flies to the final.</param>
        /// <param name="planner"></param>
        /// <param name="end">Of a landing without an engine.</param>
        /// <param name="speeds">Of one with an engine.</param>
        /// <param name="mayUseEngine"></param>
        /// <param name="glideAngle">Of the final with an engine [rad].</param>
        public PlanKeeper(GlideTable table, LandingPlanner planner, EndOfTheGlide end, SpeedsWithEngine speeds, bool mayUseEngine,
            double glideAngle)
        {
            _table        = table;
            _planner      = planner;
            _end          = end;
            _speeds       = speeds;
            _mayUseEngine = mayUseEngine;
            _glideAngle   = glideAngle;
        }

        /// <summary>How many times a plan was looked for.</summary>
        public int Searches { get; private set; }

        /// <summary>The plane doesn't get to the runway.  Then there is no plan.</summary>
        public bool IsShort { get; private set; }

        /// <summary>The next step looks for a plan from where the plane is.</summary>
        public void StartAgain(LandingContext landing)
        {
            landing.Plan      = null;
            landing.Present   = default;
            landing.IsTooHigh = false;
            IsShort           = false;
            _lastLook         = double.NegativeInfinity;
            _engine.Forget();
            SearchAtOnce();
        }

        /// <summary>Not after the usual time, and not with what a search that runs was told.</summary>
        private void SearchAtOnce()
        {
            _lastSearch = double.NegativeInfinity;
            _planner.StopSearch();
        }

        /// <summary>One physics step on the way to the final.</summary>
        public void Update(in PlaneState state, LandingContext landing)
        {
            if (state.Time - _lastLook >= TIME_BETWEEN_LOOKS)
            {
                _lastLook = state.Time;
                LookAtThePlan(state, landing);
            }

            ContinueTheSearch(state, landing);
        }

        private void LookAtThePlan(in PlaneState state, LandingContext landing)
        {
            bool needsAnotherPlan = _engine.Look(state, IsEngineEnough(state));
            landing.CountsOnTheEngine = _engine.Counts;
            if (needsAnotherPlan)
                SearchAtOnce();

            if (landing.Plan != null)
                _planner.LookAgain(state, landing.Plan);

            if (landing.CountsOnTheEngine)
                LookWithEngine(state, landing);
            else
                LookWithoutEngine(state, landing);
        }

        private bool IsEngineEnough(in PlaneState state)
        {
            if (!_mayUseEngine)
                return false;
            return _engine.Counts ? LandingPlanner.CanStayLevel(state, _table) : LandingPlanner.HasEnoughEngine(state, _table);
        }

        private void LookWithEngine(in PlaneState state, LandingContext landing)
        {
            LandingPlan? plan = landing.Plan;
            IsShort = false;

            // also a glide, whatever the engine can do again
            bool isKept = KeepsASettledPlan(plan, state);
            bool fits = plan != null && plan.HasEngine && plan.Use < MOST_USE;
            if (isKept || fits || !MaySearch(state))
                return;

            // while the plane still glides it loses what was measured just now
            bool stillGlides = plan != null && !plan.HasEngine;

            CountTheSearch(state);
            _planner.LargestBank  = landing.BankOfTheHolds;
            _planner.MeasuredLoss = stillGlides ? landing.LossFactor : 1;
            _planner.Wheels       = landing.Autopilot.Undercarriage;
            _planner.Flaps        = _speeds.FlapsNow(landing.Autopilot);
            _planner.StallSpeed   = _speeds.StallSpeed;
            _planner.Aim          = _speeds.Aim;
            _planner.Start(state, true, _glideAngle, _speeds.TouchdownSpeed);
        }

        private void LookWithoutEngine(in PlaneState state, LandingContext landing)
        {
            // one that counts on the engine is no plan any more
            LandingPlan? glide = landing.Plan != null && !landing.Plan.HasEngine ? landing.Plan : null;

            bool isTooLowForAnotherPath = state.WheelHeight < ShortOfTheRunway.STRAIGHT_ON_HEIGHT;
            if (isTooLowForAnotherPath)
            {
                _planner.StopSearch();
                if (glide == null || glide.Use < LandingPlanner.LEAST_USE_ON_THE_PATH)
                    GiveUpTheRunway(landing);
                return;
            }

            bool isKept = KeepsASettledPlan(glide, state);
            bool fits = glide != null && glide.Use > LEAST_USE && glide.Use < MOST_USE;
            if (isKept || fits || !MaySearch(state))
                return;

            CountTheSearch(state);
            _planner.LargestBank  = BankInAGlide;
            _planner.MeasuredLoss = landing.LossFactor;
            _end.Update(landing, true);
            _end.TellThePlanner(landing.Autopilot.Undercarriage);
            _planner.Start(state, false, _glideAngle, _end.TouchdownSpeed);
        }

        /// <summary>A good plan that is nearly at its end isn't changed any more, not even by the search that runs.</summary>
        private bool KeepsASettledPlan(LandingPlan? plan, in PlaneState state)
        {
            if (plan == null)
                return false;

            bool getsThere = plan.HasEngine || plan.Use >= LandingPlanner.LEAST_USE_ON_THE_PATH;
            bool isSettled = getsThere && LandingPlanner.IsSettled(plan, state);
            if (isSettled)
                _planner.StopSearch();
            return isSettled;
        }

        private bool MaySearch(in PlaneState state) => !_planner.IsSearching && state.Time - _lastSearch >= TIME_BETWEEN_SEARCHES;

        private void CountTheSearch(in PlaneState state)
        {
            _lastSearch = state.Time;
            Searches++;
        }

        private void ContinueTheSearch(in PlaneState state, LandingContext landing)
        {
            if (!_planner.IsSearching)
                return;

            LandingPlan? better = _planner.Continue(state, landing.Plan);
            if (_planner.IsSearching)
                return;

            // Too low for a round and too high to go straight in: the way it is on ends nearer to the runway than one straight on.
            bool isAGlide = !landing.CountsOnTheEngine && landing.Plan != null && !landing.Plan.HasEngine;
            bool hasNothingBetter = better == null && _planner.IsTooHigh;
            if (isAGlide && hasNothingBetter)
                return;

            // on the thrust of a weak engine it gets nearer, and it needs height to get to the speed of a glide
            bool fliesOnTheThrust = IsShort && landing.UsesTheEngine && !landing.CountsOnTheEngine;
            bool isBarelyInReach = better != null && better.Use < LEAST_USE_AFTER_THE_THRUST;
            if (fliesOnTheThrust && isBarelyInReach)
            {
                _planner.TellHowShortItIs(better!, state);
                return;
            }

            // without a plan the plane is too high for one, or it doesn't get to the runway
            landing.IsTooHigh = better == null && _planner.IsTooHigh;
            bool isOutOfReach = better == null && !landing.CountsOnTheEngine && !landing.IsTooHigh;
            if (isOutOfReach)
            {
                GiveUpTheRunway(landing);
                return;
            }

            landing.Plan = better;
            IsShort      = false;
            if (better != null)
                landing.Present = better.Touchdown;
        }

        private void GiveUpTheRunway(LandingContext landing)
        {
            landing.Plan      = null;
            landing.IsTooHigh = false;
            IsShort           = true;
        }
    }
}
