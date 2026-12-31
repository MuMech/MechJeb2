/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Primitives;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Whether the flaps of a plane are used, and what they give.</summary>
    public class FlapTests
    {
        private readonly ITestOutputHelper _output;

        public FlapTests(ITestOutputHelper output) => _output = output;

        /// <summary>The airliner with two flaps on each wing, as the Mallard has them.</summary>
        internal static Plane AirlinerWithFlaps(double whenOut = 1) => Fleet.Airliner().MovingFlapPair(0.2, 6, 0, 1.72, 15, whenOut);

        internal static Plane AirlinerWithTwoFlapPairs() => AirlinerWithFlaps().MovingFlapPair(-0.4, 3, 0, 0.8, 15, 1);

        internal static Plane PropWithFlaps(double whenOut = 1) => Fleet.Prop().MovingFlapPair(-0.2, 1.6, 0, 0.18, 20, whenOut);

        internal static Plane WeakControlsWithFlaps(double whenOut = 1) => Fleet.WeakControls().MovingFlapPair(0.2, 3, 0, 0.8, 15, whenOut);

        /// <summary>In the FAR form the propeller plane has too little power.</summary>
        internal static Plane[] PoweredPlanes(bool far, double whenOut = 1) =>
            far
                ? new[] { AirlinerWithFlaps(whenOut), WeakControlsWithFlaps(whenOut) }
                : new[] { AirlinerWithFlaps(whenOut), WeakControlsWithFlaps(whenOut), PropWithFlaps(whenOut) };

        private static TestFlight Level(Plane plane, double overStall = 1.5)
        {
            var flight = new TestFlight(plane, new FlightSetup { Height = 500, SpeedOverStall = overStall });
            flight.FlyUntil(3);
            return flight;
        }

        private void Print(Plane plane, Flaps flaps) =>
            _output.WriteLine($"{plane.Name}: stalls at {flaps.StallSpeedWithout:F1} m/s without, {flaps.StallSpeedWith:F1} with flaps, help {flaps.Help}");

        [PlaneFact]
        public void TheyHelpAPlaneThatLiftsMoreWithThem()
        {
            foreach (Plane plane in PoweredPlanes(false))
            {
                TestFlight flight = Level(plane);
                Print(plane, flight.Autopilot.Flaps);
                Assert.True(flight.Autopilot.Flaps.Help, plane.Name);
            }
        }

        [PlaneFact]
        public void SpoilersAreNoFlaps()
        {
            TestFlight flight = Level(AirlinerWithFlaps(-1));
            Print(flight.Simulator.Plane, flight.Autopilot.Flaps);
            Assert.False(flight.Autopilot.Flaps.Help);
        }

        /// <summary>F3</summary>
        [PlaneFact]
        public void OneFlapOfAPairIsNotUsed()
        {
            Plane plane = AirlinerWithFlaps();
            plane.Surfaces.RemoveAt(plane.Surfaces.Count - 1);
            TestFlight flight = Level(plane);
            Print(plane, flight.Autopilot.Flaps);
            Assert.False(flight.Autopilot.Flaps.Help);
        }

        [PlaneFact]
        public void APlaneWithoutFlapsHasNone() => Assert.False(Level(Fleet.Airliner()).Autopilot.Flaps.Help);

        /// <summary>F4: they go out and in while the plane holds its height.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void F4_MovingThemInLevelFlight(bool far)
        {
            var report = new ScenarioReport(_output, $"F4 far {far}");
            foreach (Plane plane in PoweredPlanes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Height = 500, SpeedOverStall = 1.5, Far = far });
                flight.Targets.Vertical = VerticalMode.HEIGHT;
                flight.FlyUntil(20);
                double farthest = 0;
                double mostBank = 0;
                flight.FlyUntil(80, time =>
                {
                    plane.FlapsOut = time > 25 && time < 55;
                    farthest       = Max(farthest, Abs(flight.Simulator.Height - 500));
                    mostBank       = Max(mostBank, Abs(new FlightAngles(flight.Adapter.ReadState()).Bank));
                });
                report.Line(plane, $"height off by {farthest:F1} m, bank {Rad2Deg(mostBank):F2}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "height", farthest, 15);
                report.AtMost(plane, "bank", Rad2Deg(mostBank), 3);
            }

            report.AssertAllPassed();
        }

        /// <summary>F6: slower than the plane may fly without them, and fast again.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void F6_SlowHold(bool far)
        {
            var report = new ScenarioReport(_output, $"F6 far {far}");
            foreach (Plane plane in PoweredPlanes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Height = 500, SpeedOverStall = 1.6, Far = far });
                flight.Targets.Vertical = VerticalMode.HEIGHT;
                double stallSpeed = flight.StallSpeed;
                double farthest = 0;

                flight.Targets.Speed = 1.15 * stallSpeed;
                flight.FlyUntil(150, time => farthest = Max(farthest, Abs(flight.Simulator.Height - 500)));
                double slowest = flight.Simulator.Velocity.magnitude / flight.Autopilot.Flaps.StallSpeedWithout;
                bool wereOut = plane.FlapsOut;

                flight.Targets.Speed = 1.6 * stallSpeed;
                flight.FlyUntil(300, time => farthest = Max(farthest, Abs(flight.Simulator.Height - 500)));

                report.Line(plane, $"slows down to {slowest:F2} Vs, height off by {farthest:F1} m, flaps out {wereOut}, then {plane.FlapsOut}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.IsTrue(plane, "out when slow", wereOut);
                report.IsTrue(plane, "in when fast", !plane.FlapsOut);
                report.AtMost(plane, "height", farthest, 15);

                // The slowest a plane flies without flaps is 1.32 times its stall speed.  With the FAR-like form the gain of these flaps
                // is about 3 %, less than the stall speed measured on the way changes with the speed.
                double slowestAllowed = far ? 1.33 : 1.29;
                report.AtMost(plane, "speed over the stall speed without flaps", slowest, slowestAllowed);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     F8: with FAR the plane is known only as it is, so flaps that make it stall earlier are put out once.  The stall speed
        ///     measured then has to bring them in again, for good.
        /// </summary>
        [PlaneFact]
        public void F8_FlapsThatHarmGoInAgain()
        {
            Plane plane = AirlinerWithFlaps(-1);
            var flight = new TestFlight(plane, new FlightSetup { Height = 500, SpeedOverStall = 1.6, Far = true });
            flight.Targets.Vertical = VerticalMode.HEIGHT;
            flight.Targets.Speed    = 1.15 * flight.StallSpeed;
            int timesPutOut = 0;
            double timeOut = 0;
            double farthest = 0;
            double lastTime = 0;
            bool wereOut = false;
            flight.FlyUntil(200, time =>
            {
                if (plane.FlapsOut && !wereOut)
                    timesPutOut++;
                if (plane.FlapsOut)
                    timeOut += time - lastTime;
                wereOut  = plane.FlapsOut;
                lastTime = time;
                farthest = Max(farthest, Abs(flight.Simulator.Height - 500));
            });
            Print(plane, flight.Autopilot.Flaps);
            _output.WriteLine($"put out {timesPutOut} times, for {timeOut:F0} s, height off by {farthest:F1} m");

            Assert.False(flight.Lost);
            Assert.Equal(1, timesPutOut);
            Assert.False(plane.FlapsOut);
            Assert.False(flight.Autopilot.Flaps.Help);
            Assert.True(farthest < 15);
        }

        /// <summary>A look at the other position leaves the plane as it was.</summary>
        [PlaneFact]
        public void LookingAtTheFlapsMovesNothing()
        {
            Plane plane = AirlinerWithFlaps();
            TestFlight flight = Level(plane);
            Assert.True(flight.Autopilot.Flaps.Help);
            var air = new AirState(new V3(80, 0, 8), V3.zero, 1, 340);
            List<double> before = flight.Adapter.Effectors.ConvertAll(effector => effector.Deployed);

            flight.Adapter.SettledLoads(air, V3.zero, new Deployment(FlapPosition.OUT, false), out _, out _);

            Assert.Equal(before, flight.Adapter.Effectors.ConvertAll(effector => effector.Deployed));
            Assert.False(plane.FlapsOut);
            foreach (Surface surface in plane.Surfaces)
                Assert.Equal(0, surface.Deployed);

            StockPlaneModel model = StockPlaneModelTests.ModelOf(plane, new StockAerodynamics(plane));
            model.SettledLoads(air, V3.zero, new Deployment(FlapPosition.OUT, false), out _, out _);

            foreach (Effector effector in model.Effectors)
                Assert.Equal(0, effector.Deployed);
        }

        /// <summary>The player left one of two pairs out.</summary>
        private static TestFlight WithOneFlapPairOut(Plane plane, double overStall)
        {
            plane.Surfaces[plane.Surfaces.Count - 1].Deployed = 1;
            plane.Surfaces[plane.Surfaces.Count - 2].Deployed = 1;
            var flight = new TestFlight(plane, new FlightSetup { Height = 500, SpeedOverStall = overStall });
            flight.Targets.Vertical = VerticalMode.HEIGHT;
            return flight;
        }

        private static int FlapsOut(Plane plane) =>
            plane.Surfaces.FindAll(surface => surface.DeployedWhenOut != 0 && surface.Deployed != 0).Count;

        [PlaneFact]
        public void FlapsPartlyOutAllGoOutForSlowFlight()
        {
            Plane plane = AirlinerWithTwoFlapPairs();
            TestFlight flight = WithOneFlapPairOut(plane, 1.6);
            flight.Targets.Speed = 1.15 * flight.StallSpeed;
            flight.FlyUntil(150);

            Assert.Equal(4, FlapsOut(plane));
            Assert.False(flight.Lost);
        }

        /// <summary>The flaps that would go out with a lone one on one side aren't those that are out, and they would roll the plane.</summary>
        [PlaneFact]
        public void ALoneFlapThatIsInStaysInWithTheOthersOut()
        {
            Plane plane = AirlinerWithTwoFlapPairs();
            plane.Surfaces.RemoveAt(plane.Surfaces.Count - 1);
            Surface lone = plane.Surfaces[plane.Surfaces.Count - 1];
            plane.Surfaces[plane.Surfaces.Count - 2].Deployed = 1;
            plane.Surfaces[plane.Surfaces.Count - 3].Deployed = 1;
            var flight = new TestFlight(plane, new FlightSetup { Height = 500, SpeedOverStall = 1.6 });
            flight.Targets.Vertical = VerticalMode.HEIGHT;
            flight.Targets.Speed    = 1.15 * flight.StallSpeed;
            flight.FlyUntil(150);

            Assert.False(flight.Autopilot.Flaps.Help);
            Assert.Equal(0, lone.Deployed);
            Assert.Equal(2, FlapsOut(plane));
            Assert.False(flight.Lost);
        }

        [PlaneFact]
        public void FlapsPartlyOutAreAllTakenInWhenFast()
        {
            Plane plane = AirlinerWithTwoFlapPairs();
            TestFlight flight = WithOneFlapPairOut(plane, 1.8);
            flight.Targets.Speed = 1.8 * flight.StallSpeed;
            flight.FlyUntil(30);

            Assert.Equal(0, FlapsOut(plane));
            Assert.False(flight.Lost);
        }

        [PlaneFact]
        public void ATableKnowsOnlyThePresentPosition()
        {
            var table = new TablePlaneModel(FarLikeAerodynamics.SURFACE_LAG) { Present = new Deployment(FlapPosition.OUT, false) };
            Assert.True(table.Knows(new Deployment(FlapPosition.OUT, false)));
            Assert.False(table.Knows(Deployment.Clean));
            Assert.False(table.Knows(new Deployment(FlapPosition.OUT, true)));

            table.Present = new Deployment(FlapPosition.PARTLY_OUT, false);
            Assert.False(table.Knows(new Deployment(FlapPosition.OUT, false)));
            Assert.False(table.Knows(Deployment.Clean));
        }
    }
}
