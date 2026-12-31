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
    ///     Two heights on the final of a plane with an engine at which everything has to be right.  What isn't is a reason to go around;
    ///     whether the plane can do that is for others to say.
    /// </summary>
    public sealed class LandingGates
    {
        /// <summary>Above the runway [m].</summary>
        private const double FIRST_GATE  = 60;
        private const double SECOND_GATE = 30;

        /// <summary>
        ///     How much too slow, as a share, and how far below its path [m] a plane may be there.  Also how much too fast and too high,
        ///     when its landing can't be predicted well.
        /// </summary>
        private const double GATE_SPEED  = 0.1;
        private const double GATE_HEIGHT = 10;

        private static readonly double _gateCourse = Deg2Rad(3);
        private static readonly double _gateBank   = Deg2Rad(5);

        /// <summary>From the first gate to the flare a plane that is too slow for this long goes around [s].</summary>
        private const double TOO_SLOW_TIME = 0.3;

        private readonly Runway           _runway;
        private readonly SpeedsWithEngine _speeds;

        private double _next = FIRST_GATE;
        private double _timeTooSlow;

        public LandingGates(Runway runway, SpeedsWithEngine speeds)
        {
            _runway = runway;
            _speeds = speeds;
        }

        public void Start()
        {
            _next        = FIRST_GATE;
            _timeTooSlow = 0;
        }

        /// <summary>The plane is above both of them.</summary>
        public bool IsAboveBoth => _next >= FIRST_GATE;

        /// <summary>One of them is still to come.</summary>
        public bool HasOneLeft => _next >= SECOND_GATE;

        /// <summary>The plane has come down to the next one.</summary>
        public bool IsAtOne(in PlaneState state) => _speeds.AboveTheRunway(state) < _next;

        public void PassOne() => _next = IsAboveBoth ? SECOND_GATE : double.NegativeInfinity;

        /// <summary>From the first gate on, and not for a plane that is too slow for a moment only.  To call each step.</summary>
        public bool StaysTooSlow(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            bool isTooSlow = !IsAboveBoth && IsTooSlow(state, flight, landing);
            _timeTooSlow = isTooSlow ? _timeTooSlow + state.Step : 0;
            return _timeTooSlow >= TOO_SLOW_TIME;
        }

        /// <summary>
        ///     The prediction only looks along the runway, and takes for granted that the engine brings back a speed or a height that is
        ///     missing.  So what is wrong across the runway, and a plane that is too slow or too low, are looked at first.
        /// </summary>
        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="landing">Gets the prediction for the landing from here.</param>
        /// <param name="abovePath">Of the glide path [m].</param>
        public GoAroundReason WhatIsWrong(in PlaneState state, in FlightAngles flight, LandingContext landing, double abovePath)
        {
            double courseError = ClampPi(flight.Course - _runway.Course(state.Place));
            if (Abs(_runway.Across(state.Place)) > _runway.Width / 4)
                return GoAroundReason.BESIDE_THE_RUNWAY;
            if (Abs(courseError) > _gateCourse)
                return GoAroundReason.WRONG_COURSE;
            if (Abs(flight.Bank) > _gateBank)
                return GoAroundReason.BANKED;
            if (abovePath < -GATE_HEIGHT)
                return GoAroundReason.WRONG_HEIGHT;
            if (IsTooSlow(state, flight, landing))
                return GoAroundReason.WRONG_SPEED;

            landing.Present = _speeds.PredictFromHere(state, landing.Autopilot);
            TouchdownPrediction planned = _speeds.Planned;
            bool canBeCompared = _speeds.PlannedIsForThisPlane(landing.Autopilot) && landing.Present.IsReliable && planned.IsReliable;
            return canBeCompared
                ? GoAroundRule.Judge(landing.Present, planned, _runway.Length)
                : HasTooMuchEnergy(state, flight, landing, abovePath);
        }

        private bool IsTooSlow(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            double wanted = TrueSpeed(state, _speeds.OnTheFinal(_speeds.AboveTheRunway(state)));
            double slowest = Max(wanted, landing.Autopilot.SafeSpeed);
            return flight.Speed < (1 - GATE_SPEED) * slowest;
        }

        /// <summary>For a landing whose end can't be predicted well: the plane may not be far above its path, or much too fast.</summary>
        private GoAroundReason HasTooMuchEnergy(in PlaneState state, in FlightAngles flight, LandingContext landing, double abovePath)
        {
            if (abovePath > GATE_HEIGHT)
                return GoAroundReason.WRONG_HEIGHT;

            // for a short runway it slows down here, which a plane with little drag can't: its approach speed is still a good one
            double fastest = Max(TrueSpeed(state, _speeds.ApproachSpeed), landing.Autopilot.SafeSpeed);
            bool isTooFast = flight.Speed > (1 + GATE_SPEED) * fastest;
            return isTooFast ? GoAroundReason.WRONG_SPEED : GoAroundReason.NONE;
        }

        private static double TrueSpeed(in PlaneState state, double equivalentSpeed) =>
            equivalentSpeed * Sqrt(AirState.REFERENCE_DENSITY / state.Density);
    }
}
