/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Aerodynamics;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class AirbrakeOpeningTests
    {
        // stock's airbrake: 1,200 K once open, 70° at 20° per second
        private const double LIMIT  = 1200;
        private const double TRAVEL = 3.5;

        private const double COOL = 1199;
        private const double HOT  = 1201;

        private static bool Opens(double limit, double temperature, bool slowingDown) =>
            new AirbrakeOpening(limit, TRAVEL).WillChange(temperature, slowingDown, 100);

        [Fact]
        public void StaysShutInHotAir() => Assert.False(Opens(LIMIT, HOT, true));

        [Fact]
        public void OpensInCoolAirWhenSlowing() => Assert.True(Opens(LIMIT, COOL, true));

        [Fact]
        public void StaysShutWhileSpeedingUp() => Assert.False(Opens(LIMIT, 300, false));

        [Fact]
        public void CanOpenWithCoolAirAndSkin() => Assert.True(AirbrakeOpening.CanOpen(LIMIT, COOL, COOL));

        [Fact]
        public void AHotSkinKeepsItShutInCoolAir() => Assert.False(AirbrakeOpening.CanOpen(1200, 300, 1500));

        [Fact]
        public void HotAirKeepsItShutWithACoolSkin() => Assert.False(AirbrakeOpening.CanOpen(LIMIT, HOT, 300));

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        public void NoLimitOpensWhenSlowing(double noLimit)
        {
            Assert.True(Opens(noLimit, 5000, true));
            Assert.False(Opens(noLimit, 5000, false));
        }

        [Fact]
        public void BrakesFromHalfwayThroughItsTravel()
        {
            var opening = new AirbrakeOpening(LIMIT, TRAVEL);

            opening.Step(COOL, true, 100);
            Assert.False(opening.Brakes);
            opening.Step(COOL, true, 101.7);
            Assert.False(opening.Brakes);
            opening.Step(COOL, true, 101.8);
            Assert.True(opening.Brakes);
        }

        [Fact]
        public void StaysOpenOnceOpened()
        {
            var opening = new AirbrakeOpening(LIMIT, TRAVEL);

            opening.Step(COOL, true, 100);
            opening.Step(2000, false, 110);

            Assert.True(opening.Brakes);
        }

        [Fact]
        public void WarnsOfItsOpeningAndOfItsBraking()
        {
            var opening = new AirbrakeOpening(LIMIT, TRAVEL);

            Assert.False(opening.WillChange(HOT, true, 100));
            Assert.True(opening.WillChange(COOL, true, 100));

            opening.Step(COOL, true, 100);
            Assert.False(opening.WillChange(COOL, true, 101));
            Assert.True(opening.WillChange(COOL, true, 102));

            opening.Step(COOL, true, 102);
            Assert.False(opening.WillChange(COOL, true, 103));
        }
    }
}
