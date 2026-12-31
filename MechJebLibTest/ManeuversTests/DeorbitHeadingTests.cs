/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Maneuvers;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.ManeuversTests
{
    public class DeorbitHeadingTests
    {
        // the vessel is over the x axis and flies towards y, with z across its orbit
        private static readonly V3 _position = new V3(1650000, 0, 0);
        private static readonly V3 _velocity = new V3(20, 3600, 0);

        private const double BODY_RADIUS = 1500000;

        // a periapsis above the ground is half an orbit after the burn
        private const double TO_PERIAPSIS = 180;

        // the target's distance from the plane of the orbit
        private const double OFF_PLANE = 5;

        private static V3 Target(double ahead, double offPlane)
        {
            double along = Deg2Rad(ahead);
            double across = Deg2Rad(offPlane);
            return BODY_RADIUS * new V3(Math.Cos(across) * Math.Cos(along), Math.Cos(across) * Math.Sin(along), Math.Sin(across));
        }

        // the glide as an angle between two directions: a long one is negative
        private static double Measured(double glide) => glide > 180 ? glide - 360 : glide;

        // as the burn starts: the target is where the vessel will land, on one side of its orbit
        private static V3 HeadingAtBurn(double vacuumFlight, double glide, double offPlane)
        {
            double ahead = (vacuumFlight + glide) % 360;
            double length = DeorbitHeading.FlightLength(vacuumFlight, Measured(glide));
            return DeorbitHeading.ToTarget(_position, _velocity, Target(ahead, offPlane), ahead, length);
        }

        private static double PlaneChange(V3 heading) => Rad2Deg(V3.Angle(new V3(0, 1, 0), heading));

        [Theory]
        [InlineData(180, -11, 169)]
        [InlineData(180, 0, 180)]
        [InlineData(180, 123.5, 303.5)]
        [InlineData(180, 179, 359)]
        [InlineData(180, -179, 361)]
        [InlineData(180, -90, 90)]
        [InlineData(180, -91, 449)]
        public void ALongGlideIsMeasuredAsNegative(double vacuumFlight, double glide, double expected) =>
            Assert.Equal(expected, DeorbitHeading.FlightLength(vacuumFlight, glide), 9);

        [Theory]
        [InlineData(90)]
        [InlineData(123.5)]
        [InlineData(179)]
        [InlineData(181)]
        [InlineData(269)]
        [InlineData(271)]
        public void TheBurnGoesForwardForAnyGlide(double glide)
        {
            V3 heading = HeadingAtBurn(TO_PERIAPSIS, glide, OFF_PLANE);

            Assert.Equal(1, heading.magnitude, 9);
            Assert.Equal(0, heading.x, 9);
            Assert.True(PlaneChange(heading) < 15, $"{PlaneChange(heading):F1} degrees of plane change");
        }

        // The great circle the vessel leaves on goes over the target. It is the same one for the opposite direction, which this doesn't check.
        [Theory]
        [InlineData(90)]
        [InlineData(123.5)]
        [InlineData(270)]
        public void TheTargetIsInTheNewPlane(double glide)
        {
            V3 heading = HeadingAtBurn(TO_PERIAPSIS, glide, OFF_PLANE);
            V3 normal = V3.Cross(_position, heading).normalized;
            V3 target = Target((TO_PERIAPSIS + glide) % 360, OFF_PLANE).normalized;

            Assert.Equal(0, V3.Dot(normal, target), 9);
        }

        // the direction to a target that is nearly under the vessel can be square to the orbit
        [Theory]
        [InlineData(179)]
        [InlineData(181)]
        public void KeepsThePlaneAfterAFullOrbit(double glide) =>
            Assert.Equal(0, PlaneChange(HeadingAtBurn(TO_PERIAPSIS, glide, OFF_PLANE)), 6);

        [Theory]
        [InlineData(155)]
        [InlineData(180)]
        [InlineData(205)]
        public void KeepsThePlaneForAnOppositeTarget(double landing) =>
            Assert.Equal(0, PlaneChange(HeadingAtBurn(TO_PERIAPSIS, landing - TO_PERIAPSIS, OFF_PLANE)), 6);

        [Fact]
        public void ASteepEntryPointsAtTheTarget()
        {
            const double LANDING = 95;
            V3 heading = HeadingAtBurn(LANDING, 0, OFF_PLANE);
            V3 toTarget = V3.ProjectOnPlane(Target(LANDING, OFF_PLANE) - _position, _position.normalized).normalized;

            Assert.Equal(0, (heading - toTarget).magnitude, 9);
        }

        // a short flight can't reach it: it would have to turn back, and the burn waits for the next pass
        [Fact]
        public void ATargetJustPassedIsBehind()
        {
            V3 heading = DeorbitHeading.ToTarget(_position, _velocity, Target(359, 0), 359, 95);

            Assert.Equal(180, PlaneChange(heading), 6);
        }

        // the target is a few degrees nearer than the landing: the burn is late, and still goes forward
        [Fact]
        public void ALateBurnGoesForwardTheLongWay()
        {
            V3 heading = DeorbitHeading.ToTarget(_position, _velocity, Target(300, OFF_PLANE), 300, 303.5);

            Assert.True(PlaneChange(heading) < 15, $"{PlaneChange(heading):F1} degrees of plane change");
        }

        // a late burn whose glide gets longer while it goes on: the landing is past half an orbit, the target isn't
        [Fact]
        public void ALongerGlideDoesNotTurnTheBurnRound()
        {
            V3 heading = DeorbitHeading.ToTarget(_position, _velocity, Target(145, 3), 145, 185);

            Assert.True(PlaneChange(heading) < 15, $"{PlaneChange(heading):F1} degrees of plane change");
        }
    }
}
