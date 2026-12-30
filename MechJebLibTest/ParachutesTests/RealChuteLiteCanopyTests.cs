/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Parachutes;
using Xunit;

namespace MechJebLibTest.ParachutesTests
{
    public class RealChuteLiteCanopyTests
    {
        private static readonly RealChuteLiteSettings _settings = new RealChuteLiteSettings
        {
            PreDeployedDiameter = 4,
            DeployedDiameter = 20,
            DragCoefficient = 1.5,
            MinPressureAtm = 0.04,
            FullDeployAltitude = 1000,
            PreDeployTime = 2,
            DeployTime = 6,
            MaxTemperature = 493
        };

        private static RealChuteLiteCanopy Canopy(CanopyState state = CanopyState.Stowed, bool active = true, double timer = 0, double randomDelay = 0)
        {
            var canopy = new RealChuteLiteCanopy();
            canopy.Set(_settings, state, active, timer, randomDelay, 0);
            return canopy;
        }

        private static ChuteConditions Air(double altitude, double pressureAtm = 0.5, double temperature = 300) =>
            new ChuteConditions { Altitude = altitude, PressureAtm = pressureAtm, Temperature = temperature, VerticalSpeed = -100 };

        private static double DragArea(double diameter) => 1.5 * Math.PI * diameter * diameter / 4;

        [Fact]
        public void OpensOnPressure()
        {
            RealChuteLiteCanopy canopy = Canopy();
            canopy.Step(Air(20000, 0.039), 0);
            Assert.Equal(CanopyState.Stowed, canopy.State);
            Assert.True(canopy.Step(Air(19000, 0.041), 1));
            Assert.Equal(CanopyState.PreDeployed, canopy.State);
        }

        [Fact]
        public void WaitsForItsRandomDelay()
        {
            RealChuteLiteCanopy canopy = Canopy(randomDelay: 0.8);
            canopy.Step(Air(5000), 10);
            canopy.Step(Air(5000), 10.7);
            Assert.Equal(CanopyState.Stowed, canopy.State);
            canopy.Step(Air(5000), 10.9);
            Assert.Equal(CanopyState.PreDeployed, canopy.State);
        }

        [Fact]
        public void ItsDiameterGrowsEvenly()
        {
            RealChuteLiteCanopy canopy = Canopy();
            canopy.Step(Air(5000), 10);
            Assert.Equal(0, canopy.DragArea(10), 9);
            Assert.Equal(DragArea(2), canopy.DragArea(11), 9);
            Assert.Equal(DragArea(4), canopy.DragArea(12), 9);
            Assert.Equal(DragArea(4), canopy.DragArea(50), 9);

            canopy.Step(Air(999), 60);
            Assert.Equal(CanopyState.Deployed, canopy.State);
            Assert.Equal(DragArea(4), canopy.DragArea(60), 9);
            Assert.Equal(DragArea(12), canopy.DragArea(63), 9);
            Assert.Equal(DragArea(20), canopy.DragArea(66), 9);
            Assert.Equal(DragArea(20), canopy.DragArea(100), 9);
        }

        [Fact]
        public void OpensInTwoStepsEvenBelowItsFullAltitude()
        {
            RealChuteLiteCanopy canopy = Canopy();
            canopy.Step(Air(500), 10);
            Assert.Equal(CanopyState.PreDeployed, canopy.State);
            canopy.Step(Air(450), 11.9);
            Assert.Equal(CanopyState.PreDeployed, canopy.State);
            canopy.Step(Air(440), 12);
            Assert.Equal(CanopyState.Deployed, canopy.State);
        }

        [Fact]
        public void IsOpeningUntilItsDiameterIsReached()
        {
            RealChuteLiteCanopy canopy = Canopy();
            Assert.True(canopy.Step(Air(5000), 10));
            Assert.True(canopy.Step(Air(5000), 11.9));
            Assert.False(canopy.Step(Air(5000), 12));
            Assert.True(canopy.Step(Air(900), 20));
            Assert.False(canopy.Step(Air(800), 26));
        }

        [Fact]
        public void AnOpenOneGoesOnFromItsTimer()
        {
            var canopy = new RealChuteLiteCanopy();
            canopy.Set(_settings, CanopyState.Deployed, true, 3, 0, 100);
            Assert.Equal(DragArea(12), canopy.DragArea(100), 9);
            Assert.Equal(DragArea(20), canopy.DragArea(103), 9);
        }

        [Fact]
        public void TheVacuumCutsIt()
        {
            RealChuteLiteCanopy canopy = Canopy(CanopyState.PreDeployed, timer: 10);
            canopy.Step(Air(90000, 0), 1);
            Assert.Equal(CanopyState.Cut, canopy.State);
            Assert.Equal(0, canopy.DragArea(1));
            Assert.Equal(0, canopy.FullDeployAltitude);
            Assert.Equal(0, canopy.LandingDragArea);
            Assert.Equal(0, canopy.HighestOpeningAltitude(pressureAtm => 400 / pressureAtm));
        }

        [Fact]
        public void CanOpenAsHighAsItsPressure()
        {
            RealChuteLiteCanopy canopy = Canopy();

            Assert.Equal(10000, canopy.HighestOpeningAltitude(pressureAtm => 400 / pressureAtm));
        }

        [Fact]
        public void AnInactiveOneOpensForTheAutopilotOnly()
        {
            RealChuteLiteCanopy canopy = Canopy(active: false);
            canopy.Step(Air(2000), 1);
            Assert.Equal(CanopyState.Stowed, canopy.State);
            Assert.False(canopy.WouldChange(Air(2000)));

            canopy.AutopilotAltitude = 3000;
            Assert.False(canopy.WouldChange(Air(3001)));
            Assert.True(canopy.WouldChange(Air(2999)));
            canopy.Step(Air(2999), 2);
            Assert.Equal(CanopyState.PreDeployed, canopy.State);
        }

        [Fact]
        public void TheAutopilotLeavesItClosedInHotOrThinAir()
        {
            RealChuteLiteCanopy canopy = Canopy(active: false);
            canopy.AutopilotAltitude = 30000;
            Assert.False(canopy.WouldChange(Air(20000, 0.05, 494)));
            Assert.False(canopy.WouldChange(Air(20000, 0.03)));
            Assert.True(canopy.WouldChange(Air(20000, 0.05, 493)));
            Assert.False(canopy.WouldOpenSafely(Air(20000, 0.05, 494)));
            Assert.True(canopy.WouldOpenSafely(Air(20000, 0.05, 493)));
        }

        [Fact]
        public void AShieldedOneStaysClosed()
        {
            RealChuteLiteCanopy canopy = Canopy();
            canopy.Shielded = true;
            canopy.Step(Air(2000), 1);
            Assert.Equal(CanopyState.Stowed, canopy.State);
            Assert.False(canopy.WouldOpenSafely(Air(2000)));
        }

        [Fact]
        public void WouldChangeChangesNothing()
        {
            RealChuteLiteCanopy canopy = Canopy();
            Assert.True(canopy.WouldChange(Air(2000)));
            Assert.Equal(CanopyState.Stowed, canopy.State);
            Assert.Equal(0, canopy.DragArea(5));
        }

        [Fact]
        public void LandsUnderItsFullArea()
        {
            RealChuteLiteCanopy canopy = Canopy();
            Assert.Equal(DragArea(20), canopy.LandingDragArea, 9);
            Assert.Equal(1000, canopy.FullDeployAltitude);
        }
    }
}
