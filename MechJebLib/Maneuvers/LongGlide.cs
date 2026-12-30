/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.Maneuvers
{
    /// <summary>
    ///     What a push does to a landing more than half a turn ahead, which a vessel reaches with a long glide after its vacuum flight. A push
    ///     to the side turns the plane of the orbit about the vessel. So it moves the orbit to that side for half a turn, and to the other
    ///     side for the next half: the landing moves the other way than the end of the vacuum flight does. All places are from the body's
    ///     center.
    /// </summary>
    public static class LongGlide
    {
        // Near half a turn and near a full one a push to the side moves the landing very little. Counting at least this share of its largest
        // effect keeps the correction there from growing without limit.
        private const double LEAST_SIDEWAYS_EFFECT = 0.5;

        /// <summary>Whether the vacuum flight ends less than half a turn ahead, and the landing is between half a turn and a full one.</summary>
        /// <param name="position">Of the vessel</param>
        /// <param name="velocity">Of the vessel</param>
        /// <param name="vacuumEnd">Where the vacuum flight ends</param>
        /// <param name="landing">Where the vessel lands, on the body as it is turned at the end of the vacuum flight</param>
        public static bool LandsPastHalfTurn(V3 position, V3 velocity, V3 vacuumEnd, V3 landing)
        {
            double vacuumFlight = AngleAhead(position, velocity, vacuumEnd);
            double landingAhead = AngleAhead(position, velocity, landing);

            double glide = landingAhead - vacuumFlight;
            if (glide > 180)
                glide -= 360;
            else if (glide < -180)
                glide += 360;

            double flightLength = DeorbitHeading.FlightLength(vacuumFlight, glide);
            return vacuumFlight < 180 && flightLength > 180 && flightLength < 360;
        }

        /// <summary>How far a push moves a landing for which <see cref="LandsPastHalfTurn" /> is true.</summary>
        /// <param name="position">Of the vessel</param>
        /// <param name="velocity">Of the vessel</param>
        /// <param name="push">The change of velocity</param>
        /// <param name="vacuumEnd">Where the vacuum flight ends without the push</param>
        /// <param name="vacuumEndShift">How far the push moves that place</param>
        /// <param name="landing">Where the vessel lands without the push, on the body as it is turned at the end of the vacuum flight</param>
        public static V3 LandingShift(V3 position, V3 velocity, V3 push, V3 vacuumEnd, V3 vacuumEndShift, V3 landing)
        {
            V3 orbitNormal = V3.Cross(position, velocity).normalized;

            // along the track, the landing moves as far as the end of the vacuum flight
            V3 trackAtVacuumEnd = V3.Cross(orbitNormal, vacuumEnd).normalized;
            V3 trackAtLanding = V3.Cross(orbitNormal, landing).normalized;
            double alongTrack = V3.Dot(vacuumEndShift, trackAtVacuumEnd);

            // to the side, it moves with the plane of the orbit
            double horizontalSpeed = V3.ProjectOnPlane(velocity, position.normalized).magnitude;
            double planeTurn = V3.Dot(push, orbitNormal) / horizontalSpeed;
            double effect = Math.Sin(Deg2Rad(AngleAhead(position, velocity, landing)));
            double countedEffect = Math.Min(effect, -LEAST_SIDEWAYS_EFFECT);
            double sideways = landing.magnitude * planeTurn * countedEffect;

            return alongTrack * trackAtLanding + sideways * orbitNormal;
        }

        // how far ahead of the vessel a place is, along the orbit: 0 to 360 degrees
        private static double AngleAhead(V3 position, V3 velocity, V3 place)
        {
            V3 up = position.normalized;
            V3 forward = V3.ProjectOnPlane(velocity, up).normalized;
            double angle = Rad2Deg(Math.Atan2(V3.Dot(place, forward), V3.Dot(place, up)));
            return angle < 0 ? angle + 360 : angle;
        }
    }
}
