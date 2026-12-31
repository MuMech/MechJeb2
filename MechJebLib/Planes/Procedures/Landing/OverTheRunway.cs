/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     The ground that a plane flares over: the runway, also while the plane is still before it, or the ground below for a plane
    ///     that doesn't get to the runway.  The landing says which of the two it is.
    /// </summary>
    public sealed class OverTheRunway
    {
        private readonly Runway _runway;

        public OverTheRunway(Runway runway) => _runway = runway;

        public bool IsBeforeTheStart(in PlaneState state) => _runway.Along(state.Place) < 0;

        /// <summary>Past the start, near the middle line and before the end.</summary>
        public bool IsOver(in PlaneState state) => !IsBeforeTheStart(state) && IsOnTheLineBeforeTheEnd(state);

        /// <summary>A plane on its way to a planned pull-out touches down on the runway, or it is over it already.</summary>
        /// <param name="state"></param>
        /// <param name="pullOutAlong">Where the pull-out begins, from the start of the runway [m].</param>
        public bool Reaches(in PlaneState state, double pullOutAlong)
        {
            bool isNearThePullOut = _runway.Along(state.Place) > pullOutAlong - _runway.Length;
            return isNearThePullOut && IsOnTheLineBeforeTheEnd(state);
        }

        private bool IsOnTheLineBeforeTheEnd(in PlaneState state)
        {
            bool isOnTheLine = Abs(_runway.Across(state.Place)) < _runway.Width;
            return isOnTheLine && _runway.Along(state.Place) < _runway.Length;
        }

        /// <summary>Of the wheels over the ground that the flare is for [m].</summary>
        /// <param name="state"></param>
        /// <param name="wheels"></param>
        /// <param name="reaches">The plane gets to the runway.</param>
        public double WheelHeight(in PlaneState state, in Undercarriage wheels, bool reaches) =>
            reaches ? _runway.WheelHeight(state, wheels.StandingHeight) : state.WheelHeight;

        /// <summary>How fast that ground comes up below the plane [m/s].  What isn't runway is taken as level.</summary>
        /// <param name="state"></param>
        /// <param name="reaches">The plane gets to the runway.</param>
        public double GroundRise(in PlaneState state, bool reaches)
        {
            double along = _runway.Along(state.Place);
            if (!reaches || along > _runway.Length)
                return 0;

            double groundSpeed = Sqrt(state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y);
            return groundSpeed * _runway.SlopeAt(along);
        }
    }
}
