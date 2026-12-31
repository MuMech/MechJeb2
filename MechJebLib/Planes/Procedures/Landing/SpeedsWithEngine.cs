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
    ///     How fast a plane with an engine flies its final and touches down, and so where its final lies.  The speeds follow the weight
    ///     and the gear until the first gate.  On a short runway the plane touches down slower and nearer to its start: how much is
    ///     found by predictions.
    /// </summary>
    public sealed class SpeedsWithEngine
    {
        /// <summary>The touchdown speed over the stall speed on a runway that is too short for the usual one.</summary>
        private const double SLOWEST_TOUCHDOWN = 1.08;

        /// <summary>Between these heights over the runway the plane slows down for that [m].</summary>
        public const  double BEGIN_TO_SLOW     = 150;
        private const double SLOW_FROM_HERE_ON = 40;

        /// <summary>How much steeper than its glide path a plane that is too high goes down to it, at most [rad].</summary>
        public static readonly double SteepestCorrection = Deg2Rad(2.5);

        /// <summary>The aim on a runway that is too short for the usual touchdown speed [m].</summary>
        private const double AIM_WHEN_SHORT = 150;

        /// <summary>Between the starts of two searches for the touchdown speed, on the final and before it [s].</summary>
        private const double SEARCH_ON_FINAL     = 1;
        private const double SEARCH_BEFORE_FINAL = 5;

        private readonly Runway               _runway;
        private readonly GlideTable           _table;
        private readonly double               _glideAngle;
        private readonly FinalWithEngine      _final;
        private readonly TouchdownPredictor   _predictor;
        private readonly TouchdownSpeedSearch _search = new TouchdownSpeedSearch();

        /// <summary>The usual touchdown speed and stall speed, and the slowest ones.  Equivalent airspeeds [m/s].</summary>
        private double _usualTouchdown, _slowestTouchdown;
        private double _usualStall,     _slowestStall;

        private double _lastSearch = double.NegativeInfinity;
        private bool   _tableIsPrepared;

        /// <summary>The planned landing was found for another mass or another position of the flaps.</summary>
        private bool         _planIsOld;
        private FlapPosition _flapsOfPlan;

        /// <summary>At a gate it wouldn't stop on the runway, and it doesn't go around for that: a second try, or an engine too weak.</summary>
        private bool _failsToStop;

        /// <summary>The landing that was predicted there.</summary>
        private TouchdownPrediction _failure;

        /// <param name="runway"></param>
        /// <param name="table">Filled in, for the plane as it will land.</param>
        /// <param name="predictor">For the same runway and table.</param>
        /// <param name="glideAngle">Of the final [rad].</param>
        public SpeedsWithEngine(Runway runway, GlideTable table, TouchdownPredictor predictor, double glideAngle)
        {
            _runway     = runway;
            _table      = table;
            _predictor  = predictor;
            _glideAngle = glideAngle;
            _final      = new FinalWithEngine(runway, table);
            Aim         = UsualAim;
        }

        /// <summary>The first search has ended.  The others are without meaning before that.</summary>
        public bool AreKnown { get; private set; }

        /// <summary>Equivalent airspeeds [m/s].</summary>
        public double ApproachSpeed { get; private set; }
        public double TouchdownSpeed { get; private set; }

        /// <summary>
        ///     The stall speed with as much of the elevator as the touchdown may use: more of it on a short runway.  An equivalent
        ///     airspeed [m/s].
        /// </summary>
        public double StallSpeed { get; private set; }

        /// <summary>Where the wheels should touch, from the start of the runway [m].</summary>
        public double Aim { get; private set; }

        /// <summary>From 0, the runway is long enough for the usual touchdown speed, to 1, it needs the slowest one.</summary>
        public double Shortage { get; private set; }

        /// <summary>The brakes can't stop the plane on it, even from the slowest touchdown.</summary>
        public bool RunwayIsTooShort => _search.RunwayIsTooShort || _failsToStop;

        /// <summary>
        ///     By how much it is too short for them, with the usual margin [m].  0 when it is long enough.  Infinite when that isn't known:
        ///     the prediction is only a guess, or there are no brakes.
        /// </summary>
        public double MissingRunway
        {
            get
            {
                if (!RunwayIsTooShort)
                    return 0;

                TouchdownPrediction landing = _failsToStop ? _failure : Planned;
                double needed = landing.StopsAt + TouchdownPrediction.StopMargin(landing.Speed);
                bool isKnown = landing.IsReliable && needed > _runway.Length;
                return isKnown ? needed - _runway.Length : double.PositiveInfinity;
            }
        }

        /// <summary>The landing of a plane that flies as planned.</summary>
        public TouchdownPrediction Planned => _search.Planned;

        /// <summary>How many landings were predicted.</summary>
        public int Predictions { get; private set; }

        /// <summary>It was found for the mass and the flaps that the plane has.</summary>
        public bool PlannedIsForThisPlane(PlaneAutopilot autopilot) => !_planIsOld && _table.IsFor(autopilot.Flaps.Present);

        private double UsualAim => _predictor.Aim;

        private double AimFor(double shortage) => Lerp(UsualAim, Min(UsualAim, AIM_WHEN_SHORT), shortage);

        private double TouchdownSpeedFor(double shortage) => Lerp(_usualTouchdown, _slowestTouchdown, shortage);

        /// <summary>With more of the elevator than usual on a short runway.</summary>
        private double StallSpeedFor(double shortage) => Lerp(_usualStall, _slowestStall, shortage);

        // ---- the final ----

        /// <summary>Where the straight glide path meets the runway, and the height of the centre of mass there [m].</summary>
        private double _endOfPath;
        private double _heightAtEndOfPath;

        /// <summary>From the start of the runway, below 0 before it [m].</summary>
        public double StartOfFinal { get; private set; }

        /// <summary>The plane comes to the final at this height [m].</summary>
        public double HeightBeforeTheFinal { get; private set; }

        /// <summary>Of the wheels over the place where the glide path meets the runway [m].</summary>
        public double AboveTheRunway(in PlaneState state) => state.Height - _heightAtEndOfPath;

        /// <summary>Level until it meets the glide path, then down to the runway.  The flare isn't in it [m].</summary>
        /// <param name="along">From the start of the runway, below 0 before it [m].</param>
        public double HeightOnTheFinal(double along)
        {
            double onTheSlope = _heightAtEndOfPath + Max(_endOfPath - along, 0) * Tan(_glideAngle);
            return Min(onTheSlope, HeightBeforeTheFinal);
        }

        /// <summary>On the way to the final and in a go-around, an equivalent airspeed [m/s].</summary>
        public double SpeedBeforeTheFinal => FinalWithEngine.SPEED_BEFORE_FINAL * ApproachSpeed;

        /// <summary>The same as a true airspeed [m/s].</summary>
        public double TrueSpeedBeforeTheFinal(in PlaneState state) => SpeedBeforeTheFinal * Sqrt(AirState.REFERENCE_DENSITY / state.Density);

        /// <summary><see cref="ApproachSpeed" /> as a true airspeed [m/s].</summary>
        public double TrueApproachSpeed(in PlaneState state) => ApproachSpeed * Sqrt(AirState.REFERENCE_DENSITY / state.Density);

        /// <summary>
        ///     The approach speed, until the plane slows down for a short runway: high up it needs the speed if an engine dies.  An
        ///     equivalent airspeed [m/s].
        /// </summary>
        /// <param name="aboveRunway">Of the wheels [m].</param>
        public double OnTheFinal(double aboveRunway) =>
            OnTheFinal(aboveRunway, ApproachSpeed, FinalWithEngine.SpeedAtFlareFor(TouchdownSpeed));

        /// <param name="aboveRunway">Of the wheels [m].</param>
        /// <param name="approachSpeed">Down to where it begins to slow down.</param>
        /// <param name="speedAtFlare">Where the flare begins.</param>
        public static double OnTheFinal(double aboveRunway, double approachSpeed, double speedAtFlare)
        {
            double shareOfApproach = Clamp01((aboveRunway - SLOW_FROM_HERE_ON) / (BEGIN_TO_SLOW - SLOW_FROM_HERE_ON));
            return Lerp(speedAtFlare, approachSpeed, shareOfApproach);
        }

        // ---- finding the speeds ----

        /// <summary>One step of keeping the speeds right.  To call as long as they may change.</summary>
        /// <param name="state"></param>
        /// <param name="autopilot"></param>
        /// <param name="isOnTheFinal"></param>
        /// <param name="mayPredict">This physics step has the time for a prediction.</param>
        public void Update(in PlaneState state, PlaneAutopilot autopilot, bool isOnTheFinal, bool mayPredict)
        {
            CraftModel model = autopilot.Model;
            bool hasAngleAtGround = model.AngleAtGround > 0;
            bool isKnown = model.StallSpeed > 0 && (model.SlowestStallSpeed > 0 || !hasAngleAtGround);
            if (!isKnown)
                return;

            double toEquivalent = Sqrt(state.Density / AirState.REFERENCE_DENSITY);
            double tailSpeed = model.SpeedAtGroundAngle * toEquivalent;
            _usualStall       = model.StallSpeed * toEquivalent;
            _usualTouchdown   = Max(FinalWithEngine.TOUCHDOWN_SPEED * _usualStall, tailSpeed);
            _slowestStall     = hasAngleAtGround ? Min(model.SlowestStallSpeed * toEquivalent, _usualStall) : _usualStall;
            _slowestTouchdown = Min(SLOWEST_TOUCHDOWN * _slowestStall, _usualTouchdown);

            double timeBetween = isOnTheFinal ? SEARCH_ON_FINAL : SEARCH_BEFORE_FINAL;
            SearchTheTouchdownSpeed(state, autopilot, timeBetween, mayPredict);
            TakeTheShortage(_search.Shortage);
            Aim           = AimFor(Shortage);
            ApproachSpeed = FinalWithEngine.SpeedAtFlareFor(_usualTouchdown);
            _failsToStop  = false;
            AreKnown      = _search.HasResult;
            if (AreKnown)
                PlaceTheFinal(autopilot);
        }

        private void PlaceTheFinal(PlaneAutopilot autopilot)
        {
            double standingHeight = autopilot.Undercarriage.StandingHeight;
            double ground = _runway.HeightAt(Aim);
            double speedAtFlare = _table.TrueSpeed(ground, FinalWithEngine.SpeedAtFlareFor(TouchdownSpeed));
            _endOfPath           = _final.EndOfPath(_glideAngle, Aim, speedAtFlare);
            _heightAtEndOfPath   = _runway.SurfaceHeight(_endOfPath) + standingHeight;
            HeightBeforeTheFinal = ground + standingHeight + FinalWithEngine.JOINING_HEIGHT;

            double speedBefore = FinalWithEngine.SPEED_BEFORE_FINAL * _table.TrueSpeed(HeightBeforeTheFinal, ApproachSpeed);
            StartOfFinal = _endOfPath - FinalWithEngine.Length(_glideAngle, speedBefore);
        }

        private void TakeTheShortage(double shortage)
        {
            Shortage       = shortage;
            TouchdownSpeed = TouchdownSpeedFor(shortage);
            StallSpeed     = StallSpeedFor(shortage);
        }

        /// <summary>
        ///     For a plane that doesn't stop on the runway and won't go around for it.  So low it keeps its aim: another one would only
        ///     bring it off its path.
        /// </summary>
        /// <param name="failure">How the landing would end from where the plane is.</param>
        public void LandAsSlowlyAsItCan(in TouchdownPrediction failure)
        {
            WarnOfTheEnd(failure);
            TakeTheShortage(TouchdownSpeedSearch.SLOWEST);
        }

        /// <summary>The plane lands in any case.  An earlier warning is taken back when it stops on the runway after all.</summary>
        /// <param name="landing">How it would end from where the plane is.</param>
        public void WarnIfItRunsOff(in TouchdownPrediction landing)
        {
            if (!landing.IsReliable)
                return;

            if (landing.StopsOn(_runway.Length))
                _failsToStop = false;
            else
                WarnOfTheEnd(landing);
        }

        private void WarnOfTheEnd(in TouchdownPrediction failure)
        {
            _failsToStop = true;
            _failure     = failure;
        }

        /// <summary>
        ///     One prediction per step, or one height of the table prepared for a new mass.  A search is some predictions.  The next one
        ///     begins some seconds later, as the speeds change on the way, or at once when the mass, the table or the flaps change.
        /// </summary>
        private void SearchTheTouchdownSpeed(in PlaneState state, PlaneAutopilot autopilot, double timeBetween, bool mayPredict)
        {
            // a table that was filled in anew has no mass yet
            bool massChanged = !_table.IsPreparedFor(state.Mass);
            if (massChanged)
            {
                _table.StartToPrepare(state.Mass, state.GravityNearTheGround);
                _tableIsPrepared = false;
            }

            FlapPosition flaps = autopilot.Flaps.Present;
            bool flapsMoved = flaps != _flapsOfPlan;
            if (massChanged || flapsMoved)
            {
                _planIsOld   = true;
                _flapsOfPlan = flaps;
                StartTheSearch(state);
            }

            if (!_tableIsPrepared)
            {
                _tableIsPrepared = _table.PrepareNextRow();
                return;
            }

            if (!_search.IsRunning && state.Time - _lastSearch >= timeBetween)
                StartTheSearch(state);
            if (!_search.IsRunning || !mayPredict)
                return;

            _search.Take(PredictAsPlanned(_search.Asked, autopilot), _runway.Length);
            if (!_search.IsRunning)
                _planIsOld = false;
        }

        private void StartTheSearch(in PlaneState state)
        {
            _search.Start();
            _lastSearch = state.Time;
        }

        // ---- how it will end ----

        /// <summary>The landing of a plane that is on its path, at its speed, where it begins to slow down for the runway.</summary>
        private TouchdownPrediction PredictAsPlanned(double shortage, PlaneAutopilot autopilot)
        {
            FinalShape final = FinalFor(shortage, AimFor(shortage), autopilot);
            return Predict(_final.WhereItBeginsToSlow(final), final, autopilot);
        }

        /// <summary>The landing of the plane from where it is.</summary>
        public TouchdownPrediction PredictFromHere(in PlaneState state, PlaneAutopilot autopilot)
        {
            var here = new FinalState
            {
                Along  = _runway.Along(state.Place),
                Height = state.Height,
                Speed  = state.Velocity.magnitude,
                Sink   = state.Velocity.z
            };
            return Predict(here, FinalFor(Shortage, Aim, autopilot), autopilot);
        }

        private TouchdownPrediction Predict(in FinalState start, in FinalShape final, PlaneAutopilot autopilot)
        {
            Predictions++;
            return _predictor.From(start, final, autopilot.Undercarriage);
        }

        private FinalShape FinalFor(double shortage, double aim, PlaneAutopilot autopilot)
        {
            FlapPosition flaps = FlapsNow(autopilot);
            FinalShape final = _final.ShapeFor(_glideAngle, aim, TouchdownSpeedFor(shortage), StallSpeedFor(shortage), flaps,
                autopilot.Undercarriage);
            final.ApproachSpeed = _final.SpeedHeldFor(TouchdownSpeedFor(0), StallSpeedFor(0), _runway.HeightAt(aim), flaps);
            return final;
        }

        /// <summary>As the table knows them: it may have none for flaps.</summary>
        public FlapPosition FlapsNow(PlaneAutopilot autopilot)
        {
            bool hasTableWithFlaps = _table.WithFlaps != null;
            return hasTableWithFlaps && autopilot.Flaps.Position == FlapPosition.OUT ? FlapPosition.OUT : FlapPosition.IN;
        }
    }
}
