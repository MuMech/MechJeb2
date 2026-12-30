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
    ///     The course correction of a vessel that glides far after its vacuum flight. A push to the side turns the plane of the orbit about
    ///     the vessel. So it moves the orbit to that side for the next half orbit (180 degrees around the body), and to the other side for
    ///     the half after that: a landing more than half an orbit ahead moves the other way than the end of the vacuum flight does. Places
    ///     are from the body's center, and angles are in degrees.
    /// </summary>
    public static class LongGlide
    {
        // a capsule comes down a few degrees past the end of its vacuum flight on a steep entry, and can go further than this on a shallow one
        private const double SHORTEST_LONG_GLIDE = 30;

        // this near half an orbit or a full one, a push to the side moves the landing less than half as far as it does a quarter orbit ahead
        private const double NO_SIDEWAYS_EFFECT = 30;

        // A push along the track can move the landing about 2.6 times as far as it moves the end of the vacuum flight, since the glide gets
        // longer too. The shortest burn then makes the miss larger when the correction is less than 1.3 times that burn.
        private const double LEAST_BURNS_TO_CORRECT = 1.5;

        /// <summary>How far ahead of the vessel a place is, along the orbit: 0 to 360.</summary>
        public static double AngleAhead(V3 position, V3 velocity, V3 place)
        {
            V3 up = position.normalized;
            V3 forward = V3.ProjectOnPlane(velocity, up).normalized;
            double angle = Rad2Deg(Math.Atan2(V3.Dot(place, forward), V3.Dot(place, up)));
            return angle < 0 ? angle + 360 : angle;
        }

        /// <summary>How far the vessel flies to its landing, along the ground track. It can be more than a full orbit.</summary>
        /// <param name="vacuumFlight">How far ahead the vacuum flight ends: 0 to 360</param>
        /// <param name="landingAhead">How far ahead the landing is, on the body as it is turned at the end of the vacuum flight: 0 to 360</param>
        public static double FlightLength(double vacuumFlight, double landingAhead)
        {
            double glide = landingAhead - vacuumFlight;
            if (glide > 180)
                glide -= 360;
            else if (glide < -180)
                glide += 360;

            return DeorbitHeading.FlightLength(vacuumFlight, glide);
        }

        /// <summary>Whether the glide is a long one, after a vacuum flight that ends less than half an orbit ahead.</summary>
        public static bool IsLong(double vacuumFlight, double flightLength) =>
            vacuumFlight < 180 && flightLength - vacuumFlight > SHORTEST_LONG_GLIDE;

        /// <summary>Whether a long glide ends more than half an orbit ahead: <see cref="LandingShift" /> gives what a push does there.</summary>
        public static bool LandsPastHalfOrbit(double vacuumFlight, double flightLength) =>
            IsLong(vacuumFlight, flightLength) && flightLength > 180;

        /// <summary>
        ///     Whether a long glide ends so near half an orbit or a full one that a push to the side hardly moves the landing. The landing
        ///     gets nearer as the vessel flies on, and such a push gets its effect by itself.
        /// </summary>
        public static bool HasNoSidewaysEffect(double vacuumFlight, double flightLength)
        {
            bool isNearHalfOrbit = Math.Abs(flightLength - 180) < NO_SIDEWAYS_EFFECT;
            bool isNearFullOrbit = Math.Abs(flightLength - 360) < NO_SIDEWAYS_EFFECT;
            return IsLong(vacuumFlight, flightLength) && (isNearHalfOrbit || isNearFullOrbit);
        }

        /// <summary>How far a push moves the landing after a long glide.</summary>
        /// <param name="position">Of the vessel</param>
        /// <param name="velocity">Of the vessel</param>
        /// <param name="push">The change of velocity</param>
        /// <param name="vacuumEnd">Where the vacuum flight ends without the push</param>
        /// <param name="vacuumEndShift">How far the push moves that place</param>
        /// <param name="landing">Where the vessel lands without the push, on the body as it is turned at the end of the vacuum flight</param>
        public static V3 LandingShift(V3 position, V3 velocity, V3 push, V3 vacuumEnd, V3 vacuumEndShift, V3 landing)
        {
            V3 orbitNormal = V3.Cross(position, velocity).normalized;

            // along the track, the landing is taken to move as far as the end of the vacuum flight
            V3 trackAtVacuumEnd = V3.Cross(orbitNormal, vacuumEnd).normalized;
            V3 trackAtLanding = V3.Cross(orbitNormal, landing).normalized;
            double alongTrack = V3.Dot(vacuumEndShift, trackAtVacuumEnd);

            // to the side, it moves with the plane of the orbit
            double horizontalSpeed = V3.ProjectOnPlane(velocity, position.normalized).magnitude;
            double planeTurn = V3.Dot(push, orbitNormal) / horizontalSpeed;
            double landingAhead = Deg2Rad(AngleAhead(position, velocity, landing));
            double sideways = landing.magnitude * planeTurn * Math.Sin(landingAhead);

            return alongTrack * trackAtLanding + sideways * orbitNormal;
        }

        /// <summary>Whether a burn can bring the landing nearer to the target after a long glide: for a small correction it is too coarse.</summary>
        /// <param name="correction">The change of speed asked, in m/s</param>
        /// <param name="leastAcceleration">At the lowest throttle of a burn, in m/s²</param>
        /// <param name="shortestBurnTime">In seconds</param>
        public static bool IsWorthABurn(double correction, double leastAcceleration, double shortestBurnTime)
        {
            double shortestBurn = leastAcceleration * shortestBurnTime;
            return correction > LEAST_BURNS_TO_CORRECT * shortestBurn;
        }
    }
}
