/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Primitives;

namespace MechJebLib.Maneuvers
{
    /// <summary>The horizontal direction a deorbit burn leaves in, for the landing to be at the target. All angles are in degrees.</summary>
    public static class DeorbitHeading
    {
        // This near the point under the vessel, or the one opposite to it on the body, the horizontal direction to the target has almost no
        // length and can point sideways: steering along it changes the plane by tens of degrees.
        private const double NO_DIRECTION = 30;

        // the drag never brings a vessel down as far as this before the end of its vacuum flight
        private const double MOST_SHORT = 90;

        /// <summary>How far the vessel flies from the burn to its landing, along the ground track. It can be more than a full orbit.</summary>
        /// <param name="vacuumFlight">From the burn to where the orbit reaches the ground, or its periapsis above the ground: 0 to 360</param>
        /// <param name="glide">
        ///     From there to the landing, as an angle between two directions gives it: -180 to 180. A glide longer than half an orbit comes as
        ///     a negative one.
        /// </param>
        public static double FlightLength(double vacuumFlight, double glide)
        {
            double wholeGlide = glide < -MOST_SHORT ? glide + 360 : glide;
            return vacuumFlight + wholeGlide;
        }

        /// <summary>
        ///     The unit vector to fly along. It points away from the target when the vessel flies the long way round, with both its landing and
        ///     the target more than half an orbit (180 degrees) ahead, and at the target otherwise. Where that direction is poor it is the
        ///     orbit's own, and a later correction has to bring the landing to the target.
        /// </summary>
        /// <param name="position">Of the vessel, from the body's center</param>
        /// <param name="velocity">Of the vessel</param>
        /// <param name="target">From the body's center, where it will be at the end of the vacuum flight</param>
        /// <param name="targetAhead">How far ahead of the vessel the target is, along the orbit: 0 to 360</param>
        /// <param name="flightLength">Of <see cref="FlightLength" /></param>
        public static V3 ToTarget(V3 position, V3 velocity, V3 target, double targetAhead, double flightLength)
        {
            V3 up = position.normalized;
            V3 alongOrbit = V3.ProjectOnPlane(velocity, up).normalized;

            bool targetIsOpposite = Math.Abs(targetAhead - 180) < NO_DIRECTION;
            bool landsAfterFullOrbit = Math.Abs(flightLength - 360) < NO_DIRECTION;
            if (targetIsOpposite || landsAfterFullOrbit)
                return alongOrbit;

            V3 shortWay = V3.ProjectOnPlane(target - position, up).normalized;
            bool fliesLongWay = flightLength > 180 && flightLength < 360;
            bool targetIsPastHalfOrbit = targetAhead > 180;
            return fliesLongWay && targetIsPastHalfOrbit ? -shortWay : shortWay;
        }
    }
}
