/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>The ground below and ahead of a plane, over a round world.</summary>
    [ParallelTestMethods]
    public class TerrainTests
    {
        private const double HEIGHT       = 1000;
        private const double PHYSICS_STEP = 0.02;

        private readonly ITestOutputHelper _output;

        public TerrainTests(ITestOutputHelper output) => _output = output;

        private static readonly V3 _start = Globe.Place(Deg2Rad(30), Deg2Rad(10));

        private static TestFlight Flight(Plane plane, bool far, RoundWorld world)
        {
            var flight = new TestFlight(plane, new FlightSetup { Far = far, World = world, Place = _start, Height = HEIGHT });
            flight.Targets.Vertical = VerticalMode.HEIGHT;
            return flight;
        }

        private static V3 Offset(double north, double east, RoundWorld world)
        {
            double length = Sqrt(north * north + east * east);
            return Globe.Move(_start, Globe.Direction(_start, Atan2(east, north)), length / (world.Radius + HEIGHT));
        }

        /// <summary>Ground whose height depends on the distance flown to the north.</summary>
        private sealed class Slope : ITerrain
        {
            private readonly double _distance;
            private readonly Func<double, double> _heightAfter;

            public Slope(RoundWorld world, Func<double, double> heightAfter)
            {
                _distance    = world.Radius + HEIGHT;
                _heightAfter = heightAfter;
            }

            public double HeightAt(V3 place) => _heightAfter(_distance * (Globe.Latitude(place) - Globe.Latitude(_start)));
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void G1_HeightAboveTheGround(bool far)
        {
            const double ABOVE = 400;
            var report = new ScenarioReport(_output, $"G1 far {far}");
            RoundWorld world = RoundWorld.Kerbin();

            // up a 5 % slope from 3 km on, a step at 12 km, level, and down again
            var ground = new Slope(world, x =>
            {
                double slope = 0.05 * (Clamp(x, 3000, 10000) - 3000);
                double step = x > 12000 ? 200 : 0;
                double down = 0.05 * (Max(x, 18000) - 18000);
                return HEIGHT - ABOVE + slope + step - down;
            });
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                // it can't climb as steep as this slope
                if (ScenarioReport.IsProp(plane))
                    continue;

                TestFlight flight = Flight(plane, far, world);
                var watch = new TerrainWatch(ground);
                double lowest = double.PositiveInfinity;
                double highest = 0;
                flight.Targets.ClimbRateLimit = 40;
                flight.Guidance = (in PlaneState state, ref GuidanceTargets targets) =>
                {
                    double above = state.Height - ground.HeightAt(state.Place);
                    lowest         = Min(lowest, above);
                    highest        = Max(highest, above);
                    watch.Update(state);
                    targets.Height = watch.HeightAboveGround(ABOVE);
                };
                flight.FlyUntil(26000 / flight.StartSpeed);
                report.Line(plane, $"between {lowest,5:F0} and {highest,5:F0} m above the ground, for {ABOVE:F0}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.IsTrue(plane, $"only {lowest:F0} m above the ground", lowest >= ABOVE / 2);
            }

            report.AssertAllPassed();
        }

        [PlaneFact]
        public void G2_TerrainWarning()
        {
            const double RIDGE = 20000;
            RoundWorld world = RoundWorld.Kerbin();
            var ridge = new TerrainWatch(new Slope(world, x => x > RIDGE ? 1100 : 0));
            var flat = new TerrainWatch(new Slope(world, x => 0));
            var state = new PlaneState { PlanetRadius = world.Radius, Height = HEIGHT, Velocity = new V3(200, 0, 0) };

            double warnedAt = double.PositiveInfinity;
            for (double x = 0; x < RIDGE && double.IsInfinity(warnedAt); x += 200 * PHYSICS_STEP)
            {
                state.Time  = x / 200;
                state.Place = Offset(x, 0, world);
                ridge.Update(state);
                if (!double.IsInfinity(ridge.TimeToGround))
                    warnedAt = (RIDGE - x) / 200;
            }

            Assert.InRange(warnedAt, 20, 35);

            // a normal approach: 3 degrees at 75 m/s, down to the runway
            V3 runway = Offset(10000, 0, world);
            state.Velocity = 75 * new V3(Cos(Deg2Rad(3)), 0, Sin(Deg2Rad(3)));
            flat.Start();
            for (double x = 0; x < 10000; x += 75 * PHYSICS_STEP)
            {
                state.Time   = x / 75;
                state.Place  = Offset(x, 0, world);
                state.Height = (10000 - x) * Tan(Deg2Rad(3));
                flat.Update(state, runway, 1500);
                Assert.True(double.IsInfinity(flat.TimeToGround), $"a warning {10000 - x:F0} m before the runway");
            }
        }
    }
}
