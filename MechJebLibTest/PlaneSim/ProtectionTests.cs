/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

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
    /// <summary>Recovery from a stall, the highest speed, unstable planes, little pitch control left, and the loads on the wings.</summary>
    public class ProtectionTests
    {
        /// <summary>The force on its area that FAR lets a wing and a control surface take [kPa], from FARAeroStress.cfg.</summary>
        private const double WING_STRENGTH = 70, CONTROL_STRENGTH = 140;

        private readonly ITestOutputHelper _output;

        public ProtectionTests(ITestOutputHelper output) => _output = output;

        private static Aerodynamics NewAerodynamics(Plane plane, bool far) =>
            far ? (Aerodynamics)new FarLikeAerodynamics(plane) : new StockAerodynamics(plane);

        /// <summary>The plane falls with its wings stalled; level flight at 1.5 times the stall speed is asked for.</summary>
        [PlaneTheory]
        [InlineData(false, 35, 0)]
        [InlineData(false, 35, 40)]
        [InlineData(true, 25, 0)]
        [InlineData(true, 25, 40)]
        [InlineData(true, 40, 0)]
        public void P4_Stalled(bool far, double angleOfAttack, double bank)
        {
            const double HEIGHT = 3000;

            var report = new ScenarioReport(_output, $"P4 far {far}, alpha {angleOfAttack}, bank {bank}");
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far, Height = HEIGHT });
                if (!CanComeBack(plane, far, flight.StallSpeed, HEIGHT, angleOfAttack))
                {
                    report.Line(plane, "left out: full nose down can't bring it back from there");
                    continue;
                }

                flight.Simulator.Start(HEIGHT, flight.StallSpeed, Deg2Rad(angleOfAttack));
                flight.Simulator.Disturb(Q3.AngleAxis(Deg2Rad(bank), V3.xaxis), V3.zero);
                flight.FlyUntil(40);

                // A plane without power goes on down, so only the height until it flies again counts.  That is by the simulator's own
                // stall speed: the autopilot's is an estimate.
                List<FlightSample> record = flight.Record;
                int lastSeparated = record.FindLastIndex(s => s.Stalled || s.AngleOfAttack > s.HighestAngle + 1);
                int lastSlow = record.FindLastIndex(s => s.Speed < flight.StallSpeed);
                int last = Max(lastSeparated, lastSlow);
                double lost = HEIGHT - record[last].Height;
                report.Line(plane, $"flow attached after {record[lastSeparated].Time,5:F1} s  flies after {record[last].Time,5:F1} s  height lost {lost,5:F0} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.IsTrue(plane, "still stalled", last < record.Count - 1);

                // only a dive gives the orbiter its speed back: it has no engine, and flies fast for its drag
                bool dives = plane.Name == Fleet.Orbiter().Name;
                report.AtMost(plane, "height lost", lost, dives ? 900 : 100);
            }

            report.AssertAllPassed();
        }

        /// <summary>The pitch command can turn the nose down at every angle of attack up to this one.</summary>
        private static bool CanComeBack(Plane plane, bool far, double speed, double height, double angleOfAttack)
        {
            var analysis = new PlaneAnalysis(plane, NewAerodynamics(plane, far), height);
            for (double angle = 5; angle <= angleOfAttack; angle++)
            {
                analysis.Loads(speed, Deg2Rad(angle), new V3(0, -1, 0), V3.zero, out _, out _, out V3 ofFullDown);
                analysis.Loads(speed, Deg2Rad(angle), new V3(0, 1, 0), V3.zero, out _, out _, out V3 ofFullUp);

                // Far beyond the stall a surface can work the other way round.
                if (Min(ofFullDown.y, ofFullUp.y) >= 0)
                    return false;
            }

            return true;
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void P5_DiveAtTopSpeed(bool far)
        {
            var report = new ScenarioReport(_output, $"P5 dive, far {far}");
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far, Height = 6000 });
                double highest = 1.2 * Equivalent(flight.StartSpeed, 6000);
                flight.Autopilot.Limits.HighestSpeed = highest;
                flight.Targets.Vertical              = VerticalMode.CLIMB_ANGLE;
                flight.Targets.ClimbAngle            = Deg2Rad(-30);
                while (flight.Simulator.Time < 60 && flight.Simulator.Height > 1000 && !flight.Lost)
                    flight.Tick();
                CheckTopSpeed(report, plane, flight, highest);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void P5_FasterThanAllowed(bool far)
        {
            var report = new ScenarioReport(_output, $"P5 speed asked for, far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far });
                double highest = 1.2 * Equivalent(flight.StartSpeed, 1000);
                flight.Autopilot.Limits.HighestSpeed = highest;
                flight.Targets.Vertical              = VerticalMode.HEIGHT;
                flight.Targets.Speed                 = 2 * flight.StartSpeed;
                flight.FlyUntil(120);
                CheckTopSpeed(report, plane, flight, highest);
                report.AtMost(plane, "height error", Abs(flight.Simulator.Height - 1000), 15);
            }

            report.AssertAllPassed();
        }

        private static double Equivalent(double speed, double height) =>
            speed * Sqrt(Atmosphere.At(height).Density / AirState.REFERENCE_DENSITY);

        private static void CheckTopSpeed(ScenarioReport report, Plane plane, TestFlight flight, double highest)
        {
            double fastest = flight.Record.Max(s => Equivalent(s.Speed, s.Height));
            double steepest = flight.Record.Min(s => s.ClimbAngle);
            report.Line(plane, $"top speed {100 * fastest / highest,6:F1} %  steepest {steepest,5:F1}  height {flight.Simulator.Height,5:F0}");
            report.IsTrue(plane, "lost", !flight.Lost);
            report.AtMost(plane, "speed over the highest", fastest / highest, 1.02);
        }

        /// <summary>The fighter is flown without a warning in stock, but not with FAR's lag.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void P6_Stability(bool far)
        {
            // with FAR the damping is an estimate
            double leastError = far ? 0.15 : 0.1;

            var report = new ScenarioReport(_output, $"P6 far {far}");
            foreach (Plane plane in Fleet.All())
            {
                var flight = new TestFlight(plane, new FlightSetup { Far = far });
                flight.Tick();
                double real = new PlaneAnalysis(plane, NewAerodynamics(plane, far), 1000).LeastStablePole(flight.StartSpeed);
                double found = flight.Autopilot.Model.UnstablePole;
                bool flagged = flight.Autopilot.Model.TooUnstable;
                bool expected = ScenarioReport.IsTooUnstable(plane) || (far && plane.Name == Fleet.Fighter().Name);
                report.Line(plane, $"pole {found,6:F2}  real {real,6:F2}  flagged {flagged}");
                report.AtMost(plane, "error of the pole", Abs(found - real), Max(0.2 * Abs(real), leastError));
                report.IsTrue(plane, $"flagged {flagged}", flagged == expected);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     Elevons do pitch and roll with one travel.  Here most of it goes into holding the nose up, with the mass moved
        ///     forward, while the plane rolls from one side to the other.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 1.35)]
        [InlineData(false, 1.6)]
        [InlineData(true, 1.35)]
        [InlineData(true, 1.6)]
        public void P8_LittlePitchLeft(bool far, double speedOverStall)
        {
            const double PERIOD = 8;

            var report = new ScenarioReport(_output, $"P8 far {far}, speed {speedOverStall}");
            foreach (Plane plane in new[] { Fleet.Tailless(), Fleet.Orbiter(), Fleet.WheelHeavy() })
            {
                plane.MoveMassBack(-0.3);
                var flight = new TestFlight(plane, new FlightSetup { Far = far, SpeedOverStall = speedOverStall });
                double trim = flight.Commands.Controls.y;
                double bankError = 0;
                for (int turn = 0; turn < 4; turn++)
                {
                    flight.Targets.Bank = Deg2Rad(turn % 2 == 0 ? 45 : -45);
                    flight.FlyUntil((turn + 1) * PERIOD);
                    bankError = Max(bankError, Abs(Rad2Deg(flight.Autopilot.WantedBank) - flight.Record[flight.Record.Count - 1].Bank));
                }

                double over = flight.Record.Max(s => s.AngleOfAttack - s.HighestAngle);
                double climbError = flight.Record.Max(s => Abs(s.ClimbAngle));
                double most = flight.Record.Max(s => Abs(s.Controls.y));
                double wanted = Abs(Rad2Deg(flight.Autopilot.WantedBank));
                report.Line(plane, $"trim {trim:F2}  most pitch {most:F2}  bank {wanted:F0} error {bankError:F2}  alpha over its limit {over,5:F1}  climb error {climbError:F1}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "bank error", bankError, 2);
                report.AtMost(plane, "angle of attack over the limit", over, 1.5);
                if (plane.FullThrust > 0)
                    report.AtMost(plane, "climb angle error", climbError, 2.5);
            }

            report.AssertAllPassed();
        }

        /// <summary>FAR breaks wings.  The plane rolls from side to side and pulls to its highest load factor, fast and low.</summary>
        [PlaneTheory]
        [InlineData(200)]
        [InlineData(300)]
        public void P9_LoadsOnTheWings(double speed)
        {
            var report = new ScenarioReport(_output, $"P9 speed {speed}");
            foreach (Plane plane in ScenarioReport.Planes(true))
            {
                var setup = new FlightSetup { Far = true, Speed = speed };
                var flight = new TestFlight(plane, setup);
                double byAutopilot = 0;
                while (flight.Simulator.Time < 12 && !flight.Lost)
                {
                    double time = flight.Simulator.Time;
                    flight.Targets.Bank       = Deg2Rad(time % 6 < 3 ? 45 : -45);
                    flight.Targets.Vertical   = time < 6 ? VerticalMode.CLIMB_ANGLE : VerticalMode.LOAD_FACTOR;
                    flight.Targets.LoadFactor = 3;
                    flight.Tick();
                    byAutopilot = Max(byAutopilot, ShareOfStrength(flight.Simulator));
                }

                double byFullRoll = LoadOfCommand(plane, setup, new V3(1, 0, 0));
                double byFullPull = LoadOfCommand(plane, setup, new V3(0, 1, 0));
                double command = flight.Record.Max(s => Max(Abs(s.Controls.x), Abs(s.Controls.y)));
                report.Line(plane, $"load over strength {byAutopilot:F2}  most command {command:F2}  full roll {byFullRoll:F2}  full pull {byFullPull:F2}");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "load over the strength", byAutopilot, 0.8);
            }

            report.AssertAllPassed();
        }

        /// <summary>The largest load over strength in half a second of a command held by hand.</summary>
        private static double LoadOfCommand(Plane plane, FlightSetup setup, V3 command)
        {
            var flight = new TestFlight(plane, setup);
            double largest = 0;
            while (flight.Simulator.Time < 0.5)
            {
                flight.Simulator.Command = command;
                flight.Simulator.Advance();
                largest = Max(largest, ShareOfStrength(flight.Simulator));
            }

            return largest;
        }

        /// <summary>The force square to the most loaded surface, over what FAR lets it take.</summary>
        private static double ShareOfStrength(PlaneSimulator simulator)
        {
            double largest = 0;
            for (int i = 0; i < simulator.Plane.Surfaces.Count; i++)
            {
                Surface surface = simulator.Plane.Surfaces[i];
                V3 force = simulator.Aerodynamics.ForceOfSurface(i, simulator.BodyVelocity, simulator.Rate, Atmosphere.At(simulator.Height),
                    simulator.Actions[i]);
                double area = surface.Size * FarLikeAerodynamics.AREA_PER_SIZE;
                double strength = Lerp(WING_STRENGTH, CONTROL_STRENGTH, surface.MovingShare);
                largest = Max(largest, Abs(V3.Dot(force, surface.Normal)) / area / strength);
            }

            return largest;
        }
    }
}
