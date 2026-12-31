/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Procedures;
using Xunit;
using Xunit.Abstractions;

namespace MechJebLibTest.PlaneSim
{
    public class EngineRuleTests
    {
        private readonly ITestOutputHelper _output;

        public EngineRuleTests(ITestOutputHelper output) => _output = output;

        private static PlaneState StateWith(Plane plane, double thrust) => new PlaneState
        {
            Mass       = plane.Mass,
            Gravity    = PlaneSimulator.GRAVITY,
            FullThrust = thrust
        };

        private static GlideTable TableOf(Plane plane)
        {
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            return table;
        }

        /// <summary>In level flight with the gear down, over the weight.</summary>
        private static double Drag(GlideTable table, double speed) =>
            (1 + TouchdownPredictor.GEAR_DRAG) * table.DragOverWeight(0, speed, 1);

        /// <summary>One that can barely climb doesn't count as one that can.</summary>
        [Theory]
        [InlineData(-0.01, false)]
        [InlineData(0.03, false)]
        [InlineData(0.05, true)]
        public void NeedsAClimb(double climb, bool canClimb)
        {
            const double SPEED = 90;
            Plane plane = Fleet.Airliner();
            GlideTable table = TableOf(plane);
            double thrust = (Drag(table, SPEED) + climb) * plane.Mass * PlaneSimulator.GRAVITY;

            Assert.Equal(canClimb, EngineRule.CanClimb(StateWith(plane, thrust), table, SPEED));
        }

        /// <summary>In stock air the propeller plane hardly climbs with its gear down, at any speed: it can't count on a go-around.</summary>
        [Fact]
        public void ThePropellerPlaneBarelyClimbs()
        {
            const double SLOWEST    = 45;
            const double FASTEST    = 75;
            const double SPEED_STEP = 1;

            Plane plane = Fleet.Prop();
            GlideTable table = TableOf(plane);
            double best = double.NegativeInfinity;
            for (double speed = SLOWEST; speed <= FASTEST; speed += SPEED_STEP)
            {
                double thrust = plane.PropellerPower / speed;
                double climb = thrust / (plane.Mass * PlaneSimulator.GRAVITY) - Drag(table, speed);
                best = Math.Max(best, climb);
                Assert.False(EngineRule.CanClimb(StateWith(plane, thrust), table, speed));
            }

            _output.WriteLine($"best climb {100 * best:F1} %");
            Assert.InRange(best, 0, 0.02);
        }
    }
}
