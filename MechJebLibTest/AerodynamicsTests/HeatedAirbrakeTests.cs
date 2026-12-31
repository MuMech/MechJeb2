/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Aerodynamics;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class HeatedAirbrakeTests
    {
        private const double LIMIT = 1200;
        private const double COOL  = 300;

        private static HeatedAirbrake Open()
        {
            var airbrake = new HeatedAirbrake(LIMIT);
            airbrake.Follow(true, COOL, COOL);
            Assert.True(airbrake.IsOpen);
            return airbrake;
        }

        private static HeatedAirbrake ShutByTheHeat()
        {
            HeatedAirbrake airbrake = Open();
            airbrake.Follow(true, COOL, LIMIT);
            Assert.False(airbrake.IsOpen);
            return airbrake;
        }

        [Theory]
        [InlineData(LIMIT, COOL)]
        [InlineData(COOL, LIMIT)]
        public void ShutsAtTheLimit(double airTemperature, double skinTemperature)
        {
            HeatedAirbrake airbrake = Open();

            airbrake.Follow(true, airTemperature, skinTemperature);

            Assert.False(airbrake.IsOpen);
        }

        [Theory]
        [InlineData(LIMIT - 49, COOL)]
        [InlineData(COOL, LIMIT - 49)]
        [InlineData(LIMIT - 49, LIMIT - 51)]
        [InlineData(LIMIT - 51, LIMIT - 49)]
        public void StaysShutUntilAirAndSkinAreWellBelowTheLimit(double airTemperature, double skinTemperature)
        {
            HeatedAirbrake airbrake = ShutByTheHeat();

            airbrake.Follow(true, airTemperature, skinTemperature);

            Assert.False(airbrake.IsOpen);
        }

        [Fact]
        public void OpensAgainWellBelowTheLimit()
        {
            HeatedAirbrake airbrake = ShutByTheHeat();

            airbrake.Follow(true, LIMIT - 51, LIMIT - 51);

            Assert.True(airbrake.IsOpen);
        }

        [Fact]
        public void TheHeatIsRememberedWhileItIsntWantedOpen()
        {
            HeatedAirbrake airbrake = ShutByTheHeat();

            airbrake.Follow(false, LIMIT - 49, LIMIT - 49);
            airbrake.Follow(true, LIMIT - 49, LIMIT - 49);

            Assert.False(airbrake.IsOpen);
        }

        [Fact]
        public void OpensJustBelowTheLimitWhenTheHeatHasntShutIt()
        {
            var airbrake = new HeatedAirbrake(LIMIT);

            airbrake.Follow(true, LIMIT + 1, LIMIT + 1);
            Assert.False(airbrake.IsOpen);
            airbrake.Follow(true, LIMIT - 1, LIMIT - 1);
            Assert.True(airbrake.IsOpen);
        }

        [Fact]
        public void IsShutWhenItIsntWantedOpen()
        {
            HeatedAirbrake airbrake = Open();

            airbrake.Follow(false, COOL, COOL);
            Assert.False(airbrake.IsOpen);
            airbrake.Follow(true, LIMIT - 1, LIMIT - 1);
            Assert.True(airbrake.IsOpen);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        public void WithoutALimitNoHeatShutsIt(double noLimit)
        {
            var airbrake = new HeatedAirbrake(noLimit);

            airbrake.Follow(true, 5000, 5000);

            Assert.True(airbrake.IsOpen);
        }
    }
}
