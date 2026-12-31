/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Linq;
using MechJebLib.Planes;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Height, speed and course holds, and the limits that protect the plane.</summary>
    [ParallelTestMethods]
    public class HoldTests
    {
        private const double START = 5;

        private readonly ITestOutputHelper _output;

        public HoldTests(ITestOutputHelper output) => _output = output;

        /// <summary>A plane in height hold at its start height, flown for a few seconds.</summary>
        private static TestFlight InHeightHold(Plane plane, FlightSetup setup)
        {
            var flight = new TestFlight(plane, setup);
            flight.Targets.Vertical = VerticalMode.HEIGHT;
            flight.FlyUntil(START);
            return flight;
        }

        private static List<FlightSample> After(TestFlight flight, double time) => flight.Record.Where(s => s.Time >= time).ToList();

        private static List<FlightSample> LastSeconds(TestFlight flight, double seconds) => After(flight, flight.Simulator.Time - seconds);

        /// <summary>How far the speed was under the lowest one at the worst moment [m/s].</summary>
        private static double LowestReserve(TestFlight flight) => flight.Record.Max(s => s.LowestSpeed - s.Speed);

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void H1_Height(bool far)
        {
            var report = new ScenarioReport(_output, $"H1 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                TestFlight flight = InHeightHold(plane, new FlightSetup { Far = far });
                bool littlePower = ScenarioReport.IsProp(plane);
                flight.Targets.ClimbRateLimit = 10;
                flight.Targets.Height         = 1500;
                flight.FlyUntil(littlePower ? 600 : 130);

                double overshoot = flight.Record.Max(s => s.Height) - 1500;
                double error = Abs(LastSeconds(flight, 2).Average(s => s.Height) - 1500);
                double climbRate = flight.Record.Max(s => s.Speed * Sin(Deg2Rad(s.ClimbAngle)));
                report.Line(plane, $"overshoot {overshoot,6:F1} m  error {error,6:F2} m  climb rate {climbRate,5:F1} m/s");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "overshoot", overshoot, 10);
                report.AtMost(plane, "error", error, 2);
                report.AtMost(plane, "climb rate", climbRate, 10.6);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void H2_HeightOutOfReach(bool far)
        {
            var report = new ScenarioReport(_output, $"H2 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                TestFlight flight = InHeightHold(plane, new FlightSetup { Far = far });
                flight.Targets.Height         = 30000;
                flight.Targets.ClimbRateLimit = 50;
                flight.FlyUntil(700);

                double under = LowestReserve(flight);
                List<FlightSample> end = LastSeconds(flight, 20);
                double swing = end.Max(s => s.ClimbAngle) - end.Min(s => s.ClimbAngle);
                report.Line(plane, $"under the lowest speed by {under,5:F1} m/s  climb angle moves {swing,5:F1}  height {end[0].Height,6:F0}  lost {flight.Lost}");
                report.IsTrue(plane, "lost", !flight.Lost);
                // Near Mach 1 the lowest speed changes faster than the plane can follow.  What counts is that there is always more
                // lift to have than the weight.
                double leastLift = flight.Record.Min(s => s.HighestLoad);
                report.IsTrue(plane, $"only {leastLift:F2} g to have", leastLift > 1.05);
                report.AtMost(plane, "swing of the climb angle", swing, 5);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void H3_H4_Speed(bool far, bool withHeight)
        {
            var report = new ScenarioReport(_output, $"H3/H4 far {far}, with a new height {withHeight}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                // It hasn't the power for a fifth more speed.
                if (ScenarioReport.IsProp(plane))
                    continue;
                TestFlight flight = InHeightHold(plane, new FlightSetup { Far = far });
                double wanted = 1.2 * flight.StartSpeed;
                double height = withHeight ? 1500 : 1000;
                flight.Targets.Speed  = wanted;
                flight.Targets.Height = height;
                flight.FlyUntil(150);

                double overshoot = flight.Record.Max(s => s.Speed) / wanted - 1;
                double error = Abs(LastSeconds(flight, 2).Average(s => s.Speed) / wanted - 1);
                double heightError = withHeight
                    ? Abs(LastSeconds(flight, 2).Average(s => s.Height) - height)
                    : flight.Record.Max(s => Abs(s.Height - height));
                report.Line(plane, $"overshoot {100 * overshoot,5:F1} %  error {100 * error,5:F1} %  height error {heightError,5:F1} m  throttle {flight.Commands.Throttle:F2}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "overshoot", overshoot, 0.03);
                report.AtMost(plane, "error", error, 0.01);
                report.AtMost(plane, "height error", heightError, withHeight ? 4 : 15);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false, 90)]
        [InlineData(false, 179)]
        [InlineData(true, 90)]
        [InlineData(true, 179)]
        public void H5_Course(bool far, double course)
        {
            var report = new ScenarioReport(_output, $"H5 far {far}, course {course}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                TestFlight flight = InHeightHold(plane, new FlightSetup { Far = far });
                flight.Targets.Lateral = LateralMode.COURSE;
                flight.Targets.Course  = Deg2Rad(course);
                flight.FlyUntil(150);

                List<double> past = After(flight, START).Select(s => Rad2Deg(ClampPi(Deg2Rad(s.Course - course)))).ToList();
                int arrived = past.FindIndex(error => Abs(error) < 5);
                double overshoot = arrived < 0 ? double.PositiveInfinity : past.Skip(arrived).Max();
                double heightError = flight.Record.Max(s => Abs(s.Height - 1000));
                double end = Abs(past[past.Count - 1]);
                report.Line(plane, $"overshoot {overshoot,5:F2}  error {end,5:F2}  height error {heightError,5:F1} m  bank {flight.Record.Max(s => s.Bank),5:F1}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "overshoot", overshoot, 2);
                report.AtMost(plane, "error", end, 0.5);
                report.AtMost(plane, "height error", heightError, 15);
            }

            report.AssertAllPassed();
        }

        /// <summary>The shaking must not reach the wanted bank: the guard against bending would slow the pitch loop too.</summary>
        [PlaneFact]
        public void CourseWithAShakingSideForceKeepsTheHeight()
        {
            var report = new ScenarioReport(_output, "course +90 with a shaking side force");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(false))
            {
                TestFlight flight = InHeightHold(plane, new FlightSetup());
                flight.Adapter.SideLoadShake = 0.015;
                flight.Targets.Lateral = LateralMode.COURSE;
                flight.Targets.Course  = Deg2Rad(90);
                flight.FlyUntil(150);

                double heightError = flight.Record.Max(s => Abs(s.Height - 1000));
                double lowestGain = flight.Record.Min(s => s.RateGain / flight.Record[0].RateGain);
                report.Line(plane, $"height error {heightError,5:F1} m  lowest rate gain {lowestGain,4:F2} of the first");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "height error", heightError, 15);
                report.IsTrue(plane, "rate gain kept", lowestGain > 0.8);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void H6_ClimbAtConstantSpeed(bool far)
        {
            var report = new ScenarioReport(_output, $"H6 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far, SpeedOverStall = 2 });
                double wanted = flight.StartSpeed * Sqrt(Atmosphere.At(1000).Density / AirState.REFERENCE_DENSITY);
                flight.Targets.Vertical  = VerticalMode.SPEED;
                flight.Targets.SpeedMode = SpeedMode.EQUIVALENT;
                flight.Targets.Speed     = wanted;
                flight.Targets.Throttle  = 1;
                while (flight.Simulator.Height < 8000 && flight.Simulator.Time < 600 && !flight.Lost)
                    flight.Tick();

                // Higher up the lowest speed comes near the wanted one, and then it goes first.
                double error = After(flight, 20)
                    .TakeWhile(s => s.LowestSpeed < 0.9 * s.Speed)
                    .Max(s => Abs(s.Speed * Sqrt(Atmosphere.At(s.Height).Density / AirState.REFERENCE_DENSITY) / wanted - 1));
                report.Line(plane, $"error {100 * error,5:F1} %  height {flight.Simulator.Height,5:F0} m after {flight.Simulator.Time,4:F0} s");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "speed error", error, 0.03);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void H7_MachInClimb(bool far)
        {
            var report = new ScenarioReport(_output, $"H7 far {far}");
            foreach (Plane plane in new[] { Fleet.Fighter(), Fleet.Tailless(), Fleet.WheelHeavy() })
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far, Height = 3000, Speed = 0.8 * Atmosphere.At(3000).SpeedOfSound });
                flight.Targets.Vertical  = VerticalMode.SPEED;
                flight.Targets.SpeedMode = SpeedMode.MACH;
                flight.Targets.Speed     = 0.8;
                flight.Targets.Throttle  = 1;
                flight.FlyUntil(80);

                // The Mach number droops while the path steepens, and comes back once the climb is steady.
                // Higher up the lowest speed comes near the wanted one, and then it goes first.
                List<double> errors = After(flight, 20)
                    .TakeWhile(s => s.LowestSpeed < 0.9 * s.Speed)
                    .Select(s => Abs(s.Speed / Atmosphere.At(s.Height).SpeedOfSound - 0.8))
                    .ToList();
                double droop = errors.Max();
                double steady = errors[errors.Count - 1];
                report.Line(plane, $"largest error {droop:F4}  at the end {steady:F4}  height {flight.Simulator.Height:F0} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "Mach error while the path steepens", droop, 0.05);
                report.AtMost(plane, "Mach error in the steady climb", steady, 0.01);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false, 1.3)]
        [InlineData(false, 2)]
        [InlineData(false, 4)]
        [InlineData(true, 1.3)]
        [InlineData(true, 2)]
        [InlineData(true, 4)]
        public void P1_PullTooHard(bool far, double speedOverStall)
        {
            var report = new ScenarioReport(_output, $"P1 far {far}, speed {speedOverStall}");
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far, SpeedOverStall = speedOverStall });
                flight.FlyUntil(2);
                flight.Targets.Vertical   = VerticalMode.LOAD_FACTOR;
                flight.Targets.LoadFactor = 10;
                double over = double.NegativeInfinity;
                while (flight.Simulator.Time < 5 && !flight.Lost)
                {
                    flight.Tick();
                    double limit = Rad2Deg(flight.Autopilot.Model.HighestAngle);
                    over = Max(over, flight.Record[flight.Record.Count - 1].AngleOfAttack - limit);
                }

                double load = After(flight, 2).Max(s => s.LoadFactor);
                report.Line(plane, $"alpha over its limit {over,6:F1}  load factor {load:F2}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "angle of attack over the limit", over, 1.5);
                report.AtMost(plane, "load factor", load, flight.Autopilot.Limits.LoadFactor + 0.2);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void P2_TooMuchBank(bool far)
        {
            var report = new ScenarioReport(_output, $"P2 far {far}");
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far, SpeedOverStall = 2 });
                flight.Targets.Bank = Deg2Rad(80);
                flight.FlyUntil(15);
                double bank = flight.Record.Max(s => s.Bank);
                report.Line(plane, $"bank {bank:F1}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "bank", bank, 47);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void P3_EngineOut(bool far)
        {
            // The table model knows the loads at the present Mach number only, so the lowest speed it gives at a higher speed is a
            // little low, and rises while the plane slows down.
            double mostUnder = far ? 3 : 1;

            var report = new ScenarioReport(_output, $"P3 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                TestFlight flight = InHeightHold(plane, new FlightSetup { Far = far, Height = 3000 });
                plane.FullThrust = 0;
                flight.FlyUntil(START + 60);
                double under = LowestReserve(flight);
                report.Line(plane, $"under the lowest speed by {under,5:F1} m/s  height lost {3000 - flight.Simulator.Height,5:F0} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "speed under the lowest", under, mostUnder);
            }

            report.AssertAllPassed();
        }
    }
}
