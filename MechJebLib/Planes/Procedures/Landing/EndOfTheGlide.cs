/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Where a plane without an engine pulls out of its glide, how fast it is there, and whether it does that with its flaps out.
    ///     It is found again when the table or the use of the flaps changes.
    /// </summary>
    public sealed class EndOfTheGlide
    {
        private const double TOUCHDOWN_OVER_STALL = 1.3;

        /// <summary>The plane may be a little faster than planned when the flaps go out.</summary>
        private const double SHARE_OF_FASTEST = 0.95;

        private readonly Runway         _runway;
        private readonly GlideTable     _table;
        private readonly LandingPlanner _planner;

        /// <summary>Where the wheels should touch, from the start of the runway [m].</summary>
        public readonly double Aim;

        private bool _couldUseFlaps;

        /// <summary>Of the table, when the end was found.</summary>
        private int _timesPrepared;

        /// <param name="runway"></param>
        /// <param name="table">Filled in, for the plane as it will land.</param>
        /// <param name="planner">For the same runway and table: it is told where the plans end.</param>
        /// <param name="aim">Where the wheels should touch, from the start of the runway [m].</param>
        public EndOfTheGlide(Runway runway, GlideTable table, LandingPlanner planner, double aim)
        {
            _runway  = runway;
            _table   = table;
            _planner = planner;
            Aim      = aim;
        }

        public FinalShape Final { get; private set; }

        /// <summary>An equivalent airspeed [m/s].</summary>
        public double TouchdownSpeed { get; private set; }

        /// <summary>The landing is planned with the flaps out for the pull-out.</summary>
        public bool UsesFlaps { get; private set; }

        /// <summary>
        ///     By how much the runway is too short for the brakes after the usual touchdown [m].  0 when it is long enough, infinite
        ///     without brakes.
        /// </summary>
        public double MissingRunway { get; private set; }

        /// <summary>
        ///     The same for the touchdown of a plan [m].  A plane without airbrakes can't lose all it has too much of, and touches down
        ///     later and faster than usual.  Infinite too when the touchdown is only a guess and the runway is too short for it.
        /// </summary>
        public double MissingRunwayFor(in TouchdownPrediction planned)
        {
            // a plane that floats far touches down later than predicted, by up to about the usual margin: a guess needs it twice
            const double MARGINS_FOR_A_GUESS = 2;

            if (!planned.HasAnEnd)
                return MissingRunway;

            double margins = planned.IsReliable ? 1 : MARGINS_FOR_A_GUESS;
            double needed = planned.StopsAt + margins * TouchdownPrediction.StopMargin(planned.Speed);
            double missing = needed - _runway.Length;
            if (missing <= MissingRunway)
                return MissingRunway;
            return planned.IsReliable ? missing : double.PositiveInfinity;
        }

        /// <summary>The plane as it is for the pull-out and the touchdown.</summary>
        private GlideTable TableForLanding => UsesFlaps ? _table.WithFlaps! : _table;

        /// <summary>To call each step of a glide, with a table that is prepared.</summary>
        /// <param name="landing"></param>
        /// <param name="mayChangeFlaps">The plane isn't on its final yet: from there on they stay as they were planned.</param>
        public void Update(LandingContext landing, bool mayChangeFlaps)
        {
            bool canUseFlaps = _table.WithFlaps != null && landing.Autopilot.Flaps.Help;
            bool flapsChanged = mayChangeFlaps && canUseFlaps != _couldUseFlaps;
            bool tableIsNew = _table.TimesPrepared != _timesPrepared;
            if (!flapsChanged && !tableIsNew)
                return;

            _timesPrepared = _table.TimesPrepared;
            if (mayChangeFlaps)
                _couldUseFlaps = canUseFlaps;
            Undercarriage wheels = landing.Autopilot.Undercarriage;
            FindWithTheRightFlaps(wheels);
            if (landing.Plan != null && !landing.Plan.HasEngine)
                _planner.RenewTheEnd(landing.Plan, TouchdownSpeed);

            double ground = _runway.HeightAt(Aim);
            double touchdown = _table.TrueSpeed(ground, TouchdownSpeed);
            double toStop = Rollout.LengthToStop(touchdown, ground, _runway.Slope, TableForLanding, wheels);
            double needed = Aim + toStop + TouchdownPrediction.StopMargin(touchdown);
            MissingRunway = Max(needed - _runway.Length, 0);
        }

        /// <summary>With the flaps if they can be used, unless the plane has to come in too fast for them.</summary>
        private void FindWithTheRightFlaps(in Undercarriage wheels)
        {
            UsesFlaps = _couldUseFlaps;
            Find(wheels);
            double fastest = SHARE_OF_FASTEST * Flaps.FASTEST_OUT * _table.StallSpeed(Final.EndHeight);
            bool isTooFastForFlaps = UsesFlaps && (Final.EndSpeed > fastest || _planner.IsTooSteep);
            if (!isTooFastForFlaps)
                return;

            UsesFlaps = false;
            Find(wheels);
        }

        private void Find(in Undercarriage wheels)
        {
            double ground = _runway.HeightAt(Aim) + wheels.StandingHeight;
            TouchdownSpeed = TOUCHDOWN_OVER_STALL * TableForLanding.StallSpeed(ground);
            TellThePlanner(wheels);
            Final = _planner.EndWithoutEngine(TouchdownSpeed);
        }

        /// <summary>To call before a search without an engine: one with an engine lands with other flaps.</summary>
        public void TellThePlanner(in Undercarriage wheels)
        {
            _planner.Wheels = wheels;
            _planner.Flaps  = UsesFlaps ? FlapPosition.OUT : FlapPosition.IN;
        }

        /// <summary>When the plane is slow enough for them.</summary>
        public void PutTheFlapsOut(in PlaneState state, PlaneAutopilot autopilot)
        {
            if (UsesFlaps)
                autopilot.Flaps.PutOut(state.Velocity.magnitude);
        }
    }
}
