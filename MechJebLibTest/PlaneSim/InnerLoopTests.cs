/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Primitives;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>The bank, pitch and yaw laws on every plane of the fleet, with one set of gains.</summary>
    public class InnerLoopTests
    {
        /// <summary>Where the surface of I9 is stuck, in ranges: it rolls the plane to the left.</summary>
        private const double STUCK_ACTION = 0.5;

        private readonly ITestOutputHelper _output;

        public InnerLoopTests(ITestOutputHelper output) => _output = output;

        [PlaneTheory]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        [InlineData(false, false, true)]
        [InlineData(true, false, false)]
        [InlineData(true, true, false)]
        [InlineData(true, false, true)]
        public void I1_BankStep(bool far, bool climbInTurn, bool flaps)
        {
            var report = new ScenarioReport(_output, $"I1 far {far}, climb in turn {climbInTurn}, flaps {flaps}", BankStepResult.HEADER);
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                if (flaps)
                    plane.FlapPair(-0.3, 1.5, 0, 0.05 * plane.Mass, 20, 0.5);

                // with FAR the prop has too little power to keep its speed, and the bank is limited near the lowest speed
                bool slowsDown = far && ScenarioReport.IsProp(plane);
                var setup = new FlightSetup { Far = far, SpeedOverStall = slowsDown ? 1.8 : 1.5 };
                BankStepResult result = BankStep.Fly(plane, setup, climbInTurn);
                report.Line(plane, result.ToString());

                bool slow = plane.Name == Fleet.WeakControls().Name;
                bool withoutRudder = plane.Name == Fleet.Tailless().Name;
                report.IsTrue(plane, "lost", result.Flown);
                report.AtMost(plane, "overshoot", result.Overshoot, 2);
                report.AtMost(plane, "rise time", result.RiseTime, slow ? 6 : 2.5);
                report.AtMost(plane, "sideslip", result.Sideslip, withoutRudder ? 5 : 3);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void I2_LoadFactorStep(bool far)
        {
            var report = new ScenarioReport(_output, $"I2 far {far}");
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far, SpeedOverStall = 2 });
                flight.FlyUntil(5);
                double before = flight.Record[flight.Record.Count - 1].LoadFactor;
                flight.Targets.Vertical   = VerticalMode.LOAD_FACTOR;
                flight.Targets.LoadFactor = before + 0.5;
                flight.FlyUntil(8);

                double most = flight.Record.Where(s => s.Time > 5).Max(s => s.LoadFactor);
                double end = flight.Record.Where(s => s.Time > 7).Average(s => s.LoadFactor);
                double overshoot = (most - before - 0.5) / 0.5;
                double error = Abs(end - before - 0.5);
                report.Line(plane, $"overshoot {100 * overshoot,6:F1} %  error {error:F3} g");
                report.AtMost(plane, "overshoot", overshoot, 0.15);

                // The pull costs speed, and the angle of attack follows the fading lift with a lag.  The loops outside this one
                // take that out.
                report.AtMost(plane, "error", error, far ? 0.3 : 0.15);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void I3_Upset(bool far)
        {
            var report = new ScenarioReport(_output, $"I3 far {far}");
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                // The upset takes it to twice the angle of attack that full nose down can hold.
                if (ScenarioReport.IsTooUnstable(plane))
                    continue;
                var flight = new TestFlight(plane, new FlightSetup { Far = far });
                flight.FlyUntil(2);
                Q3 noseUp = Q3.AngleAxis(Deg2Rad(20), V3.yaxis);
                Q3 banked = Q3.AngleAxis(Deg2Rad(60), V3.xaxis);
                V3 rate = Deg2Rad(20) * V3.one / Sqrt(3);
                flight.Simulator.Disturb(noseUp * banked, rate);
                flight.FlyUntil(25);

                List<FlightSample> after = flight.Record.Where(s => s.Time > 2).ToList();
                FlightSample lastTilted = after.LastOrDefault(s => Abs(s.Bank) > 5);
                double levelAfter = lastTilted.Time > 0 ? lastTilted.Time - 2 : 0;
                double highest = after.Where(s => s.Time > 5).Select(s => s.AngleOfAttack).DefaultIfEmpty(double.PositiveInfinity).Max();
                double limit = Rad2Deg(flight.Autopilot.Model.HighestAngle);
                report.Line(plane, $"wings level after {levelAfter,5:F1} s  alpha {highest,5:F1} of {limit:F1}  lost {flight.Lost}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "time to level", levelAfter, 12);
                report.AtMost(plane, "angle of attack", highest, limit + 2);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false, 0.5)]
        [InlineData(false, 0.7)]
        [InlineData(false, 1.5)]
        [InlineData(false, 3)]
        [InlineData(true, 0.5)]
        [InlineData(true, 0.7)]
        [InlineData(true, 1.5)]
        [InlineData(true, 3)]
        public void I4_WrongModel(bool far, double effect)
        {
            FlyBankSteps($"I4 far {far}, effect {effect}", 5, far, () => new FlightSetup { Far = far, EffectError = effect });
        }

        [PlaneTheory]
        [InlineData(false, 1.2)]
        [InlineData(false, 3)]
        [InlineData(true, 1.2)]
        [InlineData(true, 3)]
        public void I5_OtherSpeeds(bool far, double speedOverStall)
        {
            FlyBankSteps($"I5 far {far}, speed {speedOverStall}", double.PositiveInfinity, far,
                () => new FlightSetup { Far = far, SpeedOverStall = speedOverStall });
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void I5_Supersonic(bool far)
        {
            var report = new ScenarioReport(_output, $"I5 Mach 1.5 at 12 km, far {far}", BankStepResult.HEADER);
            foreach (Plane plane in new[] { Fleet.Fighter(), Fleet.Tailless(), Fleet.WheelHeavy() })
            {
                BankStepResult result = BankStep.Fly(plane, new FlightSetup { Far = far, Height = 12000, Speed = 1.5 * Atmosphere.At(12000).SpeedOfSound });
                report.Line(plane, result.ToString());
                report.IsTrue(plane, "lost", result.Flown);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false, 1, 0.02)]
        [InlineData(false, 3, 0.02)]
        [InlineData(false, 1, 0.04)]
        [InlineData(false, 1, 0.08)]
        [InlineData(true, 1, 0.02)]
        [InlineData(true, 3, 0.02)]
        [InlineData(true, 1, 0.04)]
        [InlineData(true, 1, 0.08)]
        public void I6_DelayAndStep(bool far, int delay, double step)
        {
            FlyBankSteps($"I6 far {far}, delay {delay}, step {step}", 4, far, () => new FlightSetup { Far = far, Delay = delay, Step = step });
        }

        /// <summary>
        ///     At 0.8 Hz the strength of 3 isn't flown.  Bending of that strength cancels the motion of the plane in the measured rate
        ///     at half its frequency, and 0.4 Hz is where the loops outside the rate loop work.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 0.8, 1)]
        [InlineData(false, 1.5, 1)]
        [InlineData(false, 1.5, 3)]
        [InlineData(false, 3, 1)]
        [InlineData(false, 3, 3)]
        [InlineData(true, 0.8, 1)]
        [InlineData(true, 1.5, 1)]
        [InlineData(true, 1.5, 3)]
        [InlineData(true, 3, 1)]
        [InlineData(true, 3, 3)]
        public void I7_Bending(bool far, double frequency, double strength)
        {
            var report = new ScenarioReport(_output, $"I7 far {far}, {frequency} Hz, strength {strength}", BankStepResult.HEADER);
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                // It needs a fast rate loop to stay in the air at all, and joints this slow or this soft need a slow one.
                bool needsSlowLoop = frequency < 1 || frequency < 2 && strength > 1;
                if (needsSlowLoop && ScenarioReport.IsTooUnstable(plane))
                    continue;
                BankStepResult result = BankStep.Fly(plane, new FlightSetup { Far = far, FlexFrequency = frequency, FlexStrength = strength });
                report.Line(plane, result.ToString());
                report.IsTrue(plane, "lost", result.Flown);
                report.AtMost(plane, "activity", result.Activity, 0.025);
                report.AtMost(plane, "rate at the end", result.LateRate, 8);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void I8_MassAndTorqueChange(bool far)
        {
            var report = new ScenarioReport(_output, $"I8 far {far}");
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far });
                flight.FlyUntil(5);
                double fullMass = plane.Mass;
                int steps = (int)Round(1 / flight.Simulator.Step);
                for (int i = 1; i <= steps; i++)
                {
                    double done = i / (double)steps;
                    plane.Mass = fullMass * (1 - 0.3 * done);
                    plane.MoveMassBack(0.2 / steps);
                    flight.Simulator.HiddenTorque = new V3(0, 0.1 * plane.FullThrust * done, 0);
                    flight.Tick();
                }

                flight.FlyUntil(20);
                double before = flight.Record.Last(s => s.Time < 5).AngleOfAttack;
                double most = flight.Record.Where(s => s.Time > 5).Max(s => s.AngleOfAttack) - before;
                report.Line(plane, $"alpha rises by {most:F1}  lost {flight.Lost}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "rise of the angle of attack", most, 3);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void I9_StuckSurface(bool far)
        {
            var report = new ScenarioReport(_output, $"I9 far {far}");
            foreach (Plane plane in ScenarioReport.Planes(far).Where(plane => !ScenarioReport.HasOnlyElevons(plane)))
            {
                if (far && ScenarioReport.IsProp(plane))
                {
                    report.Line(plane, "left out: it has too little power to stay fast enough to hold the roll of the stuck surface");
                    continue;
                }

                int stuck = plane.Surfaces.FindIndex(surface => (surface.Axes & Axes.ROLL) != 0);
                var flight = new TestFlight(plane, new FlightSetup { Far = far });
                flight.FlyUntil(5);
                double rollLeft = RollLeft(plane, far, flight, stuck, STUCK_ACTION);
                if (rollLeft < 0.05)
                {
                    report.Line(plane, $"left out: no more than {rollLeft:F2} rad/s² of roll against the stuck surface, at any command");
                    continue;
                }

                flight.Simulator.StuckSurface = stuck;
                flight.Simulator.StuckAction  = STUCK_ACTION;
                flight.FlyUntil(30);
                double mostBank = flight.Record.Max(s => Abs(s.Bank));
                double bank = flight.Record.Where(s => s.Time > 20).Max(s => Abs(s.Bank));
                V3 commands = flight.Commands.Controls;
                report.Line(plane, $"roll left {rollLeft,5:F2}  most bank {mostBank,5:F1}  bank {bank,5:F1}  commands {commands.x,5:F2} {commands.y,5:F2} {commands.z,5:F2}  lost {flight.Lost}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "bank", bank, 5);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The most roll acceleration away from the side to which the stuck surface rolls, over all roll commands [rad/s²].
        ///     In the FAR form a surface that goes far stalls and gives less, so full command isn't always the most.
        /// </summary>
        private static double RollLeft(Plane plane, bool far, TestFlight flight, int stuck, double stuckAction)
        {
            AirSample air = Atmosphere.At(flight.Simulator.Height);
            double most = double.MinValue;
            for (int tenths = 0; tenths <= 10; tenths++)
            {
                var command = new V3(0.1 * tenths, flight.Commands.Controls.y, 0);
                Aerodynamics aerodynamics = far ? (Aerodynamics)new FarLikeAerodynamics(plane) : new StockAerodynamics(plane);
                var actions = new double[plane.Surfaces.Count];
                for (int i = 0; i < actions.Length; i++)
                    actions[i] = plane.Surfaces[i].Moves ? aerodynamics.Target(plane.Surfaces[i], command) : 0;
                actions[stuck] = stuckAction;

                aerodynamics.RememberStall(flight.Simulator.BodyVelocity, V3.zero, actions);
                aerodynamics.Loads(flight.Simulator.BodyVelocity, V3.zero, air, actions, 0, out _, out V3 moment);
                double ofWheels = command.x * plane.ReactionWheels.x;
                most = Max(most, (moment.x + ofWheels) / plane.Inertia.x);
            }

            return most;
        }

        /// <summary>Every plane flown through the bank steps without being lost.</summary>
        private void FlyBankSteps(string title, double overshoot, bool far, Func<FlightSetup> setup)
        {
            var report = new ScenarioReport(_output, title, BankStepResult.HEADER);
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                // Twelve looks a second are too few for a plane that doubles its error eight times in that time.
                bool tooFewLooks = setup().Step > 0.05;
                if (tooFewLooks && ScenarioReport.IsTooUnstable(plane))
                    continue;
                BankStepResult result = BankStep.Fly(plane, setup());
                report.Line(plane, result.ToString());
                report.IsTrue(plane, "lost", result.Flown);
                report.AtMost(plane, "overshoot", result.Overshoot, overshoot);
            }

            report.AssertAllPassed();
        }
    }
}
