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
        private static readonly V3 _velocity = new V3(0, 3593, 0);
        private const double VACUUM_END_RADIUS = 1564000;

        private static V3 Place(double ahead)
        {
            double angle = Deg2Rad(ahead);
            return BODY_RADIUS * new V3(Math.Cos(angle), Math.Sin(angle), 0);
        }

        // where an orbit from the vessel's position ends its vacuum flight
        private static V3 VacuumEnd(V3 velocity)
        {
            double trueAnomaly = -Astro.TrueAnomalyFromRadius(MU, _position, velocity, VACUUM_END_RADIUS);
            (V3 end, _) = Astro.StateVectorsAtTrueAnomaly(MU, _position, velocity, trueAnomaly);
            return end;
        }

        private static double GlideTo(double ahead) => ahead - LongGlide.AngleAhead(_position, _velocity, VacuumEnd(_velocity));

        // The glide stays in the plane of the orbit and keeps its length whatever the push was. A real glide gets longer with a push forward,
        // so these tests don't show the error of the shift along the track.
        private static V3 Landing(V3 velocity, double glide)
        {
            V3 orbitNormal = V3.Cross(_position, velocity).normalized;
            V3 end = VacuumEnd(velocity).normalized;
            V3 track = V3.Cross(orbitNormal, end);
            double angle = Deg2Rad(glide);
            return BODY_RADIUS * (Math.Cos(angle) * end + Math.Sin(angle) * track);
        }

        private static V3 EstimatedShift(V3 push, V3 landing)
        {
            V3 end = VacuumEnd(_velocity);
            V3 endShift = VacuumEnd(_velocity + push) - end;
            return LongGlide.LandingShift(_position, _velocity, push, end, endShift, landing);
        }

        [Theory]
        [InlineData(215, 500)]
        [InlineData(215, -500)]
        [InlineData(270, 500)]
        [InlineData(270, -500)]
        [InlineData(304, 500)]
        [InlineData(304, -500)]
        [InlineData(325, 500)]
        [InlineData(325, -500)]
        public void ACorrectionToTheSideTakesTheMissAway(double ahead, double miss)
        {
            double glide = GlideTo(ahead);
            var side = new V3(0, 0, 1);
            V3 landing = Landing(_velocity, glide);

            double speed = miss / EstimatedShift(side, landing).z;
            V3 corrected = Landing(_velocity + speed * side, glide);

            Assert.InRange(Math.Abs(miss - corrected.z), 0, 0.01 * Math.Abs(miss));
        }

        // the push is small: one of 1 m/s forward already moves the landing by more than a degree
        [Theory]
        [InlineData(195)]
        [InlineData(225)]
        [InlineData(270)]
        [InlineData(304)]
        [InlineData(345)]
        public void TheShiftIsTheOneTheOrbitGives(double ahead)
        {
            var push = new V3(0, 0.006, 0.008);
            double glide = GlideTo(ahead);
            V3 landing = Landing(_velocity, glide);

            V3 shift = EstimatedShift(push, landing);
            V3 actual = Landing(_velocity + push, glide) - landing;

            Assert.InRange(shift.z / actual.z, 0.99, 1.01);
            Assert.InRange(V3.Dot(shift, actual) / actual.sqrMagnitude, 0.9, 1.1);
        }

        [Theory]
        [InlineData(120, 304, 304)]
        [InlineData(120, 1, 361)]
        [InlineData(95, 90, 90)]
        [InlineData(0.1, 359.9, -0.1)]
        public void TheFlightCanBeMoreThanAFullOrbit(double vacuumFlight, double landingAhead, double expected) =>
            Assert.Equal(expected, LongGlide.FlightLength(vacuumFlight, landingAhead), 9);

        [Theory]
        // capsules, and an airless body, also with the two places on either side of half an orbit
        [InlineData(50, 60, false)]
        [InlineData(95, 90, false)]
        [InlineData(110, 120, false)]
        [InlineData(179, 181, false)]
        [InlineData(170, 179, false)]
        // an orbit that itself ends past half an orbit has the landing's side already
        [InlineData(200, 240, false)]
        // right under the vessel, the air's own wind can carry the landing behind it
        [InlineData(0.1, 359.9, false)]
        [InlineData(60, 120, true)]
        [InlineData(120, 179, true)]
        [InlineData(120, 304, true)]
        public void OnlyALongGlideIsLong(double vacuumFlight, double landingAhead, bool expected) =>
            Assert.Equal(expected, LongGlide.IsLong(vacuumFlight, LongGlide.FlightLength(vacuumFlight, landingAhead)));

        [Theory]
        [InlineData(60, 120, false)]
        [InlineData(120, 179, false)]
        [InlineData(120, 181, true)]
        [InlineData(120, 304, true)]
        [InlineData(179, 181, false)]
        public void TheShiftChangesSidePastHalfAnOrbit(double vacuumFlight, double landingAhead, bool expected) =>
            Assert.Equal(expected, LongGlide.LandsPastHalfOrbit(vacuumFlight, LongGlide.FlightLength(vacuumFlight, landingAhead)));

        [Theory]
        [InlineData(60, 120, false)]
        [InlineData(100, 149, false)]
        [InlineData(100, 151, true)]
        [InlineData(120, 179, true)]
        [InlineData(120, 195, true)]
        [InlineData(120, 209, true)]
        [InlineData(120, 211, false)]
        [InlineData(120, 270, false)]
        [InlineData(120, 304, false)]
        [InlineData(120, 329, false)]
        [InlineData(120, 345, true)]
        [InlineData(120, 10, true)]
        // a capsule that comes down near half an orbit
        [InlineData(170, 179, false)]
        public void NoPushToTheSideNearHalfAnOrbitAndAFullOne(double vacuumFlight, double landingAhead, bool expected) =>
            Assert.Equal(expected, LongGlide.HasNoSidewaysEffect(vacuumFlight, LongGlide.FlightLength(vacuumFlight, landingAhead)));

        // four RAPIERs at a hundredth of their thrust, and a prediction that shows a burn after about half a second
        private const double LEAST_THRUST = 7.2;
        private const double BURN_TIME = 0.47;

        [Theory]
        [InlineData(76.05, 0.569, true)]
        [InlineData(76.05, 0.102, true)]
        [InlineData(76.05, 0.063, false)]
        [InlineData(76.05, 0.049, false)]
        [InlineData(30.53, 0.188, true)]
        [InlineData(30.53, 0.150, false)]
        [InlineData(30.53, 0.062, false)]
        [InlineData(76.05, 0, false)]
        public void ASmallCorrectionIsNotWorthABurn(double mass, double correction, bool expected) =>
            Assert.Equal(expected, LongGlide.IsWorthABurn(correction, LEAST_THRUST / mass, BURN_TIME));

        // The landing moves 2.6 times as far as counted. Every correction that is worth the shortest burn leaves less to correct after it.
        [Fact]
        public void AWorthwhileBurnLeavesLessToCorrect()
        {
            const double ACTUAL_OVER_COUNTED = 2.6;
            const double LEAST_ACCELERATION = LEAST_THRUST / 76.05;
            const double SHORTEST_BURN = LEAST_ACCELERATION * BURN_TIME;

            for (double correction = 0.001; correction < 0.5; correction += 0.001)
            {
                double leftToCorrect = Math.Abs(correction - ACTUAL_OVER_COUNTED * SHORTEST_BURN);
                if (LongGlide.IsWorthABurn(correction, LEAST_ACCELERATION, BURN_TIME))
                    Assert.True(leftToCorrect < correction, $"{correction:F3} m/s became {leftToCorrect:F3} m/s");
            }
        }
    }
}
