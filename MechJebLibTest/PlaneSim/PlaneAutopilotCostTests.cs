/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Diagnostics;
using MechJebLib.Planes;
using Xunit;
using Xunit.Abstractions;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>What the autopilot costs: no garbage, and flights quick enough to run with the unit tests.</summary>
    public class PlaneAutopilotCostTests
    {
        private const int TICKS_PER_SECOND = 50;

        private readonly ITestOutputHelper _output;

        public PlaneAutopilotCostTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void UpdateMakesNoGarbage(bool far)
        {
            TestFlight flight = InTurn(far);
            flight.FlyUntil(5);
            PlaneState state = flight.Adapter.ReadState();
            PlaneCommands commands = flight.Commands;

            // One second of ticks, so that the looks at the aerodynamics are in it.
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < TICKS_PER_SECOND; i++)
                {
                    state.Time += state.Step;
                    flight.Autopilot.Update(state, flight.Targets, ref commands);
                }
            });
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void AMinuteFliesInAFewSeconds(bool far)
        {
            // it takes well under a second alone, and longer under Mono with other tests beside it
            const int LONGEST = 5000; // ms

            InTurn(far).FlyUntil(1);

            TestFlight flight = InTurn(far);
            var watch = Stopwatch.StartNew();
            flight.FlyUntil(60);
            watch.Stop();

            _output.WriteLine($"far {far}: 60 s flown in {watch.ElapsedMilliseconds} ms");
            Assert.False(flight.Lost);
            Assert.True(watch.ElapsedMilliseconds < LONGEST, $"{watch.ElapsedMilliseconds} ms");
        }

        private static TestFlight InTurn(bool far)
        {
            var flight = new TestFlight(Fleet.Airliner(), new FlightSetup { Far = far });
            flight.Targets.Vertical = VerticalMode.HEIGHT;
            flight.Targets.Lateral  = LateralMode.COURSE;
            flight.Targets.Course   = 3;
            return flight;
        }
    }
}
