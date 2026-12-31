/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using Xunit;
using Xunit.Abstractions;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>The glide table that the game fills from its model of the craft, against the one from the simulator's own loads.</summary>
    public class GlideTableTests
    {
        private readonly ITestOutputHelper _output;

        public GlideTableTests(ITestOutputHelper output) => _output = output;

        public static IEnumerable<object[]> Planes()
        {
            yield return new object[] { Fleet.Glider() };
            yield return new object[] { Fleet.Fighter() };
            yield return new object[] { Fleet.Orbiter() };
        }

        [PlaneFact]
        public void OnlyTheDragOfTheBodiesChangesWithTheFlow()
        {
            Plane plane = Fleet.Glider();
            GlideTable plain = SimulatedGlideTable.For(plane, false, 1);
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);
            const double BODY_DRAG = 0.02;
            for (int row = 0; row < GlideTable.MachCount; row++)
            for (int angle = 0; angle < GlideTable.ANGLES; angle++)
                table.SetBodyDrag(row, angle, BODY_DRAG);
            table.BodyDragFactor = flow => flow > 150 ? 0.8 : 1;
            plain.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);

            // at sea level the density is 1.2 kg/m³: 80 m/s is below 150, 160 m/s over it
            double slow = plain.DragOverWeight(0, 80, 1) - table.DragOverWeight(0, 80, 1);
            double fast = plain.DragOverWeight(0, 160, 1) - table.DragOverWeight(0, 160, 1);
            double pressure = 0.5 * AirState.REFERENCE_DENSITY * 160 * 160 / 1000;
            double expected = 0.2 * BODY_DRAG * pressure / (plane.Mass * PlaneSimulator.GRAVITY);
            Assert.Equal(0, slow, 9);
            Assert.Equal(expected, fast, 9);
        }

        [PlaneTheory]
        [MemberData(nameof(Planes))]
        public void TheModelGivesTheSameGlide(Plane plane)
        {
            GlideTable known = SimulatedGlideTable.For(plane, false, 1);
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);
            var flight = new TestFlight(plane, new FlightSetup { Height = 3000, Speed = 150 });
            var filler = new GlideTableFiller();
            for (int row = 0; row < GlideTable.MachCount; row++)
                filler.FillRow(table, row, flight.Adapter, flight.Adapter.Present, plane.Mass, PlaneSimulator.GRAVITY);

            known.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            foreach (double height in new[] { 0.0, 5000, 12000 })
            {
                double speed = known.GlideSpeed(height);
                double drag = table.DragOverWeight(height, speed, 1) / known.DragOverWeight(height, speed, 1);
                double stall = table.StallSpeed(height) / known.StallSpeed(height);
                _output.WriteLine($"{plane.Name} at {height:F0} m: drag x{drag:F3}, stall speed x{stall:F3}");
                Assert.True(Abs(drag - 1) < 0.05, $"drag {drag:F3} at {height:F0} m");
                Assert.True(Abs(stall - 1) < 0.08, $"stall speed {stall:F3} at {height:F0} m");
            }
        }
    }
}
