/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Functions;
using MechJebLib.Maneuvers;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.ManeuversTests
{
    public class LongGlideTests
    {
        private const double MU = 2.2078e13;
        private const double BODY_RADIUS = 1500000;

        // the vessel is over the x axis and flies towards y, with z across its orbit
        private static readonly V3 _position = new V3(1650000, 0, 0);

        // with its periapsis in the air, it comes down to the air's upper half 120 degrees ahead
        private const double SHALLOW_SPEED = 3593;
        private const double SHALLOW_VACUUM_END = 1564000;

        // steep entries, down to the ground
        private const double STEEP_SPEED = 3270;
        private const double STEEPEST_SPEED = 2955;

        private static V3 Place(double ahead)
        {
            double angle = Deg2Rad(ahead);
            return BODY_RADIUS * new V3(Math.Cos(angle), Math.Sin(angle), 0);
        }

        // where an orbit from the vessel's position comes down to a radius
        private static V3 VacuumEnd(V3 velocity, double radius)
        {
            double trueAnomaly = -Astro.TrueAnomalyFromRadius(MU, _position, velocity, radius);
            (V3 end, _) = Astro.StateVectorsAtTrueAnomaly(MU, _position, velocity, trueAnomaly);
            return end;
        }

        // The glide has the same length whatever the push was, and stays in the plane of the orbit
        private static V3 Landing(V3 velocity, double radius, double glide)
        {
            V3 orbitNormal = V3.Cross(_position, velocity).normalized;
            V3 end = VacuumEnd(velocity, radius).normalized;
            V3 track = V3.Cross(orbitNormal, end);
            double angle = Deg2Rad(glide);
            return BODY_RADIUS * (Math.Cos(angle) * end + Math.Sin(angle) * track);
        }

        // how far MechJeb takes a push of 1 m/s to move the landing
        private static V3 EstimatedShift(V3 velocity, double radius, V3 push, V3 landing)
        {
            V3 end = VacuumEnd(velocity, radius);
            V3 endShift = VacuumEnd(velocity + push, radius) - end;
            if (LongGlide.LandsPastHalfTurn(_position, velocity, end, landing))
                return LongGlide.LandingShift(_position, velocity, push, end, endShift, landing);

            V3 orbitNormal = V3.Cross(_position, velocity).normalized;
            double alongTrack = V3.Dot(endShift, V3.Cross(orbitNormal, end).normalized);
            double sideways = V3.Dot(endShift, orbitNormal);
            return alongTrack * V3.Cross(orbitNormal, landing).normalized + sideways * orbitNormal;
        }

        private static V3 Correction(V3 velocity, double radius, V3 landing, V3 target)
        {
            V3 forward = velocity.normalized;
            V3 side = V3.Cross(_position, velocity).normalized;
            V3 forwardShift = EstimatedShift(velocity, radius, forward, landing);
            V3 sideShift = EstimatedShift(velocity, radius, side, landing);
            V3 miss = target - landing;

            var shifts = new M2(
                forwardShift.sqrMagnitude, V3.Dot(forwardShift, sideShift),
                V3.Dot(forwardShift, sideShift), sideShift.sqrMagnitude);
            V2 speeds = shifts.inverse * new V2(V3.Dot(miss, forwardShift), V3.Dot(miss, sideShift));
            return speeds.x * forward + speeds.y * side;
        }

        [Theory]
        [InlineData(60, STEEPEST_SPEED, BODY_RADIUS)]
        [InlineData(120, STEEP_SPEED, BODY_RADIUS)]
        [InlineData(179, SHALLOW_SPEED, SHALLOW_VACUUM_END)]
        [InlineData(181, SHALLOW_SPEED, SHALLOW_VACUUM_END)]
        [InlineData(270, SHALLOW_SPEED, SHALLOW_VACUUM_END)]
        [InlineData(304, SHALLOW_SPEED, SHALLOW_VACUUM_END)]
        public void ACorrectionMakesTheMissSmaller(double ahead, double speed, double vacuumEndRadius)
        {
            const double TO_THE_SIDE = 500;
            foreach (double side in new[] { TO_THE_SIDE, -TO_THE_SIDE })
            {
                var velocity = new V3(0, speed, 0);
                V3 end = VacuumEnd(velocity, vacuumEndRadius);
                double vacuumFlight = Rad2Deg(Math.Atan2(end.y, end.x));
                double glide = ahead - vacuumFlight;
                V3 landing = Landing(velocity, vacuumEndRadius, glide);
                V3 target = Place(ahead) + new V3(0, 0, side);

                V3 correction = Correction(velocity, vacuumEndRadius, landing, target);
                V3 corrected = Landing(velocity + correction, vacuumEndRadius, glide);

                double before = V3.Distance(landing, target);
                double after = V3.Distance(corrected, target);
                Assert.True(after < before, $"{side:F0} m to the side: {before:F1} m became {after:F1} m");
            }
        }

        // away from half a turn and a full one. The push is small: a push of 1 m/s forward already moves the landing by more than a degree.
        [Theory]
        [InlineData(225)]
        [InlineData(270)]
        [InlineData(304)]
        public void TheShiftIsTheOneTheOrbitGives(double ahead)
        {
            var velocity = new V3(0, SHALLOW_SPEED, 0);
            var push = new V3(0, 0.006, 0.008);
            V3 end = VacuumEnd(velocity, SHALLOW_VACUUM_END);
            double glide = ahead - Rad2Deg(Math.Atan2(end.y, end.x));
            V3 landing = Landing(velocity, SHALLOW_VACUUM_END, glide);
            V3 endShift = VacuumEnd(velocity + push, SHALLOW_VACUUM_END) - end;

            V3 shift = LongGlide.LandingShift(_position, velocity, push, end, endShift, landing);
            V3 actual = Landing(velocity + push, SHALLOW_VACUUM_END, glide) - landing;

            Assert.InRange(shift.z / actual.z, 0.99, 1.01);
            Assert.InRange(V3.Dot(shift, actual) / actual.sqrMagnitude, 0.9, 1.1);
        }

        [Theory]
        [InlineData(95, 90, false)]
        [InlineData(120, 179, false)]
        [InlineData(120, 181, true)]
        [InlineData(120, 304, true)]
        [InlineData(120, 359, true)]
        [InlineData(120, 1, false)]
        // an orbit that itself ends past half a turn has the landing's side already
        [InlineData(200, 210, false)]
        // right under the vessel, the air's own wind can carry the landing behind it
        [InlineData(0.1, 359.9, false)]
        public void OnlyALongGlideLandsPastHalfTurn(double vacuumFlight, double landing, bool expected) =>
            Assert.Equal(expected, LongGlide.LandsPastHalfTurn(_position, new V3(20, SHALLOW_SPEED, 0), Place(vacuumFlight), Place(landing)));

        // near half a turn the effect is counted as larger than it is, never as nothing
        [Fact]
        public void TheEffectIsNeverCountedAsNothing()
        {
            var push = new V3(0, 0, 1);
            V3 shift = LongGlide.LandingShift(_position, new V3(0, SHALLOW_SPEED, 0), push, Place(120), V3.zero, Place(180.001));

            Assert.Equal(-0.5 * BODY_RADIUS / SHALLOW_SPEED, shift.z, 6);
        }
    }
}
