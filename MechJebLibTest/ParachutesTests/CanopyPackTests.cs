/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Parachutes;
using Xunit;

namespace MechJebLibTest.ParachutesTests
{
    public class CanopyPackTests
    {
        private const double COOL = 300;

        // opens at 5000 m, fully at 1000 m
        private static CanopySettings Main() => new CanopySettings
        {
            PreDeployedArea = 10,
            DeployedArea = 200,
            DragCoefficient = 1,
            MinDeployAltitude = 5000,
            FullDeployAltitude = 1000,
            CutAltitude = -1,
            PreDeployTime = 2,
            DeployTime = 4,
            MaxTemperature = 500
        };

        // opens at 0.01 atm, is cut at 3000 m
        private static CanopySettings Drogue() => new CanopySettings
        {
            PreDeployedArea = 2,
            DeployedArea = 8,
            DragCoefficient = 1.5,
            OpensOnPressure = true,
            MinPressureAtm = 0.01,
            FullDeployAltitude = 6000,
            CutAltitude = 3000,
            PreDeployTime = 1,
            DeployTime = 2,
            MaxTemperature = 1000
        };

        private static CanopyPack ActivePack(params CanopySettings[] canopies)
        {
            var pack = new CanopyPack { Active = true };
            foreach (CanopySettings settings in canopies)
                pack.Add(settings, CanopyState.Stowed, 0, false, 0);
            return pack;
        }

        private static ChuteConditions Air(double altitude, double pressureAtm = 0.5, double temperature = COOL, double verticalSpeed = -100) =>
            new ChuteConditions { Altitude = altitude, PressureAtm = pressureAtm, Temperature = temperature, VerticalSpeed = verticalSpeed };

        // the share of an opening of length duration done after elapsed seconds
        private static double Growth(double elapsed, double duration) => Math.Exp(elapsed - duration) * elapsed / duration;

        [Fact]
        public void TheAutopilotWaitsForItsAltitude()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Active            = false;
            pack.AutopilotAltitude = 3000;

            Assert.False(pack.WouldChange(Air(3001)));
            pack.Step(Air(3001), 0);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            Assert.True(pack.WouldChange(Air(2999)));
            pack.Step(Air(2999), 1);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void ThePartOpensAsHighAsItsHighestCanopy()
        {
            CanopyPack pack = ActivePack(Main(), Drogue());

            Assert.Equal(6000, pack.FullDeployAltitude);
            Assert.Equal(30000, pack.HighestOpeningAltitude(pressureAtm => 300 / pressureAtm));
        }

        [Fact]
        public void ACutCanopyHasNoOpeningAltitude()
        {
            var pack = new CanopyPack { Active = true };
            pack.Add(Main(), CanopyState.Stowed, 0, false, 0);
            pack.Add(Drogue(), CanopyState.Cut, 0, false, 0);

            Assert.Equal(1000, pack.FullDeployAltitude);
            Assert.Equal(5000, pack.HighestOpeningAltitude(pressureAtm => 300 / pressureAtm));
        }

        [Fact]
        public void OpensAtItsAltitude()
        {
            CanopyPack pack = ActivePack(Main());

            pack.Step(Air(5001), 0);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(5000), 1);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void OpensAtItsPressure()
        {
            CanopyPack pack = ActivePack(Drogue());

            pack.Step(Air(20000, 0.0099), 0);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(19000, 0.01), 1);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void GrowsToThePreDeployedAreaThenToTheFullOne()
        {
            CanopyPack pack = ActivePack(Main());

            Assert.True(pack.Step(Air(4000), 10));
            Assert.Equal(0, pack.DragArea(10), 9);
            Assert.Equal(10 * Growth(1, 2), pack.DragArea(11), 9);
            Assert.Equal(10, pack.DragArea(12), 9);

            Assert.False(pack.Step(Air(2000), 20));
            Assert.True(pack.Step(Air(1000), 30));
            Assert.Equal(CanopyState.Deployed, pack.StateOf(0));
            Assert.Equal(10, pack.DragArea(30), 9);
            Assert.Equal(10 + 190 * Growth(2, 4), pack.DragArea(32), 9);
            Assert.Equal(200, pack.DragArea(34), 9);
        }

        // the first opening's animation has to end before the second one starts its own timer
        [Fact]
        public void FullOpeningDuringTheFirstOneStartsAgainWhenThatEnds()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Step(Air(1100), 0);
            pack.Step(Air(1000), 1);

            Assert.Equal(CanopyState.Deployed, pack.StateOf(0));
            Assert.Equal(10 + 190 * Growth(1.5, 4), pack.DragArea(1.5), 9);
            Assert.Equal(10, pack.DragArea(2), 9);
            Assert.Equal(10 + 190 * Growth(1, 4), pack.DragArea(3), 9);
            Assert.Equal(200, pack.DragArea(6), 9);
        }

        [Fact]
        public void OpensStraightToTheFullAreaBelowTheFullAltitude()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Step(Air(900), 0);

            Assert.Equal(CanopyState.LowDeployed, pack.StateOf(0));
            Assert.Equal(200 * Growth(1, 6), pack.DragArea(1), 9);
            // the timer starts again when the first animation ends
            Assert.Equal(200 * Growth(3, 6), pack.DragArea(5), 9);
            Assert.Equal(200, pack.DragArea(8), 9);
        }

        [Fact]
        public void DragAreaCountsTheDragCoefficient()
        {
            CanopyPack pack = ActivePack(Drogue());
            pack.Step(Air(10000), 0);

            Assert.Equal(1.5 * 2, pack.DragArea(1), 9);
        }

        [Fact]
        public void DrogueIsCutAndTheMainOpensAfterIt()
        {
            CanopySettings main = Main();
            main.MinDeployAltitude = 2500;
            CanopyPack pack = ActivePack(Drogue(), main);

            pack.Step(Air(10000), 0);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
            Assert.Equal(CanopyState.Stowed, pack.StateOf(1));

            pack.Step(Air(3001), 100);
            Assert.Equal(CanopyState.Deployed, pack.StateOf(0));

            pack.Step(Air(3000), 101);
            Assert.Equal(CanopyState.Cut, pack.StateOf(0));

            // above its full altitude the main still waits for its own condition
            Assert.Equal(CanopyState.Stowed, pack.StateOf(1));

            pack.Step(Air(2500), 110);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(1));
        }

        [Fact]
        public void MainOpensBelowItsFullAltitudeOnceTheDrogueIsCut()
        {
            CanopySettings main = Main();
            main.MinDeployAltitude = 500;
            main.FullDeployAltitude = 3500;
            CanopyPack pack = ActivePack(Drogue(), main);

            pack.Step(Air(3400), 0);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(1));

            pack.Step(Air(3000), 5);
            Assert.Equal(CanopyState.LowDeployed, pack.StateOf(1));
        }

        [Fact]
        public void WithoutACutAltitudeItStaysOpenToTheGround()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Step(Air(900), 0);
            pack.Step(Air(0), 100);

            Assert.Equal(CanopyState.LowDeployed, pack.StateOf(0));
        }

        [Fact]
        public void IsCutWhenItLeavesTheAtmosphere()
        {
            CanopyPack pack = ActivePack(Drogue());
            pack.Step(Air(20000, 0.02), 0);
            pack.Step(Air(90000, 0), 100);

            Assert.Equal(CanopyState.Cut, pack.StateOf(0));
            Assert.Equal(0, pack.DragArea(100), 9);
        }

        [Fact]
        public void WaitsForItsRandomDelay()
        {
            var pack = new CanopyPack { Active = true };
            pack.Add(Main(), CanopyState.Stowed, 0, false, 0.5);

            pack.Step(Air(5000), 10);
            pack.Step(Air(4950), 10.4);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(4930), 10.5);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void AnInactivePackStaysPacked()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Active = false;

            Assert.False(pack.WouldChange(Air(900)));
            pack.Step(Air(900), 0);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));
        }

        [Fact]
        public void TheAutopilotOpensItOnceItIsSafe()
        {
            CanopyPack pack = ActivePack(Drogue());
            pack.Active = false;
            pack.AutopilotAltitude = 40000;

            ChuteConditions hot = Air(30000, 0.02, 1001);
            Assert.False(pack.WouldOpenSafely(hot));
            Assert.False(pack.WouldChange(hot));
            pack.Step(hot, 0);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            ChuteConditions cool = Air(25000, 0.03, 1000);
            Assert.True(pack.WouldOpenSafely(cool));
            Assert.True(pack.WouldChange(cool));
            pack.Step(cool, 10);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        // RealChute opens an armed canopy hot or not
        [Fact]
        public void APackThePlayerArmedOpensEvenHot()
        {
            CanopyPack pack = ActivePack(Drogue());
            pack.Step(Air(30000, 0.02, 1500), 0);

            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void IsNotSafeWhileACanopyThatWouldOpenIsTooHot()
        {
            CanopySettings main = Main();
            main.MinDeployAltitude = 30000;
            CanopyPack pack = ActivePack(Drogue(), main);
            pack.Active = false;

            // the drogue stands 1000 K, the main 500 K, and both would open
            Assert.False(pack.WouldOpenSafely(Air(20000, 0.05, 700)));
            Assert.True(pack.WouldOpenSafely(Air(20000, 0.05, 499)));
        }

        [Fact]
        public void IsNotOpenedBeforeItWouldOpenAtOnce()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Active = false;

            Assert.False(pack.WouldOpenSafely(Air(5001)));
            Assert.True(pack.WouldOpenSafely(Air(5000)));
        }

        [Fact]
        public void WaitsUntilItGoesDown()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Waiting = true;
            pack.MustGoDown = true;

            pack.Step(Air(3000, verticalSpeed: 10), 0);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(3100, verticalSpeed: -1), 5);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void AnArmedPartThatWaitsToGoDownChangesNothingYet()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Waiting    = true;
            pack.MustGoDown = true;

            Assert.False(pack.WouldChange(Air(900, verticalSpeed: 100)));
            Assert.True(pack.WouldChange(Air(900, verticalSpeed: -100)));
        }

        [Fact]
        public void TheTimerRunsWhileThePartWaitsToGoDown()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Waiting    = true;
            pack.MustGoDown = true;
            pack.Timer      = 5;

            pack.Step(Air(900, verticalSpeed: 100), 0);
            pack.Step(Air(900, verticalSpeed: 100), 6);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(900, verticalSpeed: -10), 6.1);
            Assert.Equal(CanopyState.LowDeployed, pack.StateOf(0));
        }

        [Fact]
        public void TheAutopilotArmsItEarlierByTheFallDuringItsTimer()
        {
            var pack = new CanopyPack { AutopilotAltitude = 1500, Timer = 10 };
            pack.Add(Main(), CanopyState.Stowed, 0, false, 0);

            Assert.False(pack.WouldChange(Air(2501, verticalSpeed: -100)));
            Assert.True(pack.WouldChange(Air(2499, verticalSpeed: -100)));
            // it doesn't fall
            Assert.False(pack.WouldChange(Air(1501, verticalSpeed: 100)));
        }

        [Fact]
        public void TheTimerAloneNeverMakesTheAutopilotOpenIt()
        {
            var pack = new CanopyPack { AutopilotAltitude = 0, Timer = 10 };
            pack.Add(Main(), CanopyState.Stowed, 0, false, 0);

            Assert.False(pack.WouldChange(Air(500, verticalSpeed: -100)));
        }

        [Fact]
        public void IsNotSafeWithACanopyOpenAndAnotherTooHot()
        {
            CanopySettings tooHot = Main();
            tooHot.MaxTemperature = 100;
            var pack = new CanopyPack();
            pack.Add(Main(), CanopyState.PreDeployed, 1, false, 0);
            pack.Add(tooHot, CanopyState.Stowed, 0, false, 0);

            Assert.False(pack.WouldOpenSafely(Air(2000)));
        }

        [Fact]
        public void WaitsForItsTimerFromWhenItCouldOpen()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Waiting = true;
            pack.Timer = 3;

            pack.Step(Air(6000), 0);
            pack.Step(Air(5000), 10);
            pack.Step(Air(4800), 12.9);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(4700), 13);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void StartsFromACanopyAlreadyOpening()
        {
            var pack = new CanopyPack { Active = true };
            pack.Add(Main(), CanopyState.PreDeployed, 1, false, 0, 100);
            Assert.Equal(10 * Growth(1, 2), pack.DragArea(100), 9);

            pack.Clear();
            pack.Add(Main(), CanopyState.Deployed, 3, true, 0, 100);
            Assert.Equal(10 + 190 * Growth(3, 4), pack.DragArea(100), 9);
            Assert.Equal(200, pack.DragArea(101), 9);
        }

        // RealChute loads an open canopy as stowed with its timer, and opens it again
        [Fact]
        public void GoesOnFromItsTimerAfterAQuickload()
        {
            var pack = new CanopyPack { Active = true };
            pack.Add(Main(), CanopyState.Stowed, 3, false, 0, 100);
            pack.Step(Air(800), 100);

            Assert.Equal(CanopyState.LowDeployed, pack.StateOf(0));
            Assert.Equal(200 * Growth(3, 6), pack.DragArea(100), 9);
            Assert.Equal(200 * Growth(5.5, 6), pack.DragArea(102.5), 9);
            Assert.Equal(200, pack.DragArea(103), 9);
        }

        [Fact]
        public void WouldChangeChangesNothing()
        {
            CanopyPack pack = ActivePack(Main());

            Assert.True(pack.WouldChange(Air(900)));
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));
        }

        [Fact]
        public void KnowsTheAreaItLandsWith()
        {
            CanopyPack pack = ActivePack(Drogue(), Main());

            // the drogue is cut before the ground
            Assert.Equal(200, pack.LandingDragArea, 9);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        [InlineData(0.5)]
        public void AMainCutAtTheGroundCountsForTheLanding(double cutAltitude)
        {
            CanopySettings main = Main();
            main.CutAltitude = cutAltitude;

            Assert.Equal(200, ActivePack(main).LandingDragArea, 9);
        }

        [Fact]
        public void ACutCanopyDoesNotCountForTheLanding()
        {
            var pack = new CanopyPack();
            pack.Add(Main(), CanopyState.Cut, 0, false, 0);

            Assert.Equal(0, pack.LandingDragArea, 9);
        }

        // RealChute's drag presets open below 50 m and fully below 10 m; one with no deployment altitude opens on the ground only
        [Theory]
        [InlineData(50, 10)]
        [InlineData(0, 700)]
        public void ARunwayChuteIsNotPartOfTheDescent(double minDeployAltitude, double fullDeployAltitude)
        {
            CanopySettings runway = Main();
            runway.MinDeployAltitude  = minDeployAltitude;
            runway.FullDeployAltitude = fullDeployAltitude;

            CanopyPack alone = ActivePack(runway);
            Assert.Equal(0, alone.LandingDragArea, 9);
            Assert.Equal(0, alone.FullDeployAltitude, 9);
            Assert.Equal(0, alone.HighestOpeningAltitude(pressureAtm => 300 / pressureAtm), 9);

            CanopyPack withAMain = ActivePack(runway, Main());
            Assert.Equal(200, withAMain.LandingDragArea, 9);
            Assert.Equal(1000, withAMain.FullDeployAltitude, 9);
            Assert.Equal(5000, withAMain.HighestOpeningAltitude(pressureAtm => 300 / pressureAtm), 9);
        }

        [Fact]
        public void ThePartsTimerStartsAgainInAPackUsedAgain()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Waiting = true;
            pack.Timer = 3;
            pack.Step(Air(5000), 10);

            pack.Clear();
            pack.Active = true;
            pack.Waiting = true;
            pack.Timer = 3;
            pack.Add(Main(), CanopyState.Stowed, 0, false, 0, 20);
            pack.Step(Air(5000), 20);
            pack.Step(Air(4900), 22.9);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(4800), 23);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }

        [Fact]
        public void ThePartsTimerRunsAfterTheAutopilotOpensIt()
        {
            CanopyPack pack = ActivePack(Main());
            pack.Active = false;
            pack.AutopilotAltitude = 3000;
            pack.Timer = 2;

            pack.Step(Air(2900), 10);
            Assert.Equal(CanopyState.Stowed, pack.StateOf(0));

            pack.Step(Air(2700), 12);
            Assert.Equal(CanopyState.PreDeployed, pack.StateOf(0));
        }
    }
}
