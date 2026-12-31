/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using MechJebLib.Planes.Gliding;
using MechJebLib.Primitives;
using Xunit;
using static System.Math;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PlaneSim
{
    public partial class GlideTests
    {
        /// <summary>
        ///     The orbiter where an entry ends: high, on its way down, with the nose far above its path.  At twice this speed the planned
        ///     first turn is too tight for the plane, and it may miss the runway: that isn't covered.
        /// </summary>
        [PlaneTheory]
        [InlineData(13, -10, 335, 0)]
        [InlineData(20, -10, 285, 0)]
        [InlineData(27, -10, 335, 0)]
        [InlineData(27, -25, 285, 0)]
        [InlineData(35, -15, 300, 0)]
        [InlineData(23, -14, 288, 3)]
        [InlineData(19, -22, 340, -32)]
        public void U16_TakesOverFromAnEntry(double angleOfAttack, double climbAngle, double speed, double bank)
        {
            const double HEIGHT = 19600;
            const double DISTANCE = 14000;
            double course = Deg2Rad(60);

            Plane plane = Fleet.Orbiter();
            var report = new ScenarioReport(_output, $"U16 angle {angleOfAttack} path {climbAngle} speed {speed} bank {bank}");
            RoundWorld world = RoundWorld.Kerbin();
            var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(200), DISTANCE), course, HEIGHT, 1);
            StartFromAnEntry(landing.Flight, plane, HEIGHT, speed, Deg2Rad(angleOfAttack), Deg2Rad(climbAngle), course, Deg2Rad(bank));
            landing.Fly(report);

            var first = landing.Flight.Record.Where(s => s.Time < 20).ToList();
            foreach (double time in new[] { 0.0, 1, 2, 3, 5, 7, 10, 15, 19 })
            {
                FlightSample s = first.First(each => each.Time >= time - 1e-6);
                report.Line(plane, $"t {time,3:F0} angle {s.AngleOfAttack,5:F1} of {s.HighestAngle,5:F1} rate {s.Rate.y,6:F1} load {s.LoadFactor,5:F2} pitch {s.Controls.y,5:F2} "
                    + $"climb {s.ClimbAngle,5:F1} bank {s.Bank,5:F1} speed {s.Speed,4:F0} height {s.Height,6:F0} stalled {s.Stalled}");
            }

            report.Line(plane, $"fastest nose down {-first.Min(s => s.Rate.y):F1} deg/s, lowest angle {first.Min(s => s.AngleOfAttack):F1}");
            report.Line(plane, landing.Describe());
            report.AtMost(plane, "fastest nose down", -first.Min(s => s.Rate.y), 5);
            report.IsTrue(plane, "lands well", landing.IsGood);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     The entry leaves the plane turning, in air so thin that it needs its whole rudder.  A rudder sent past its stall turns the
        ///     plane less, and the slip then grows from one side to the other.
        /// </summary>
        [PlaneFact]
        public void U17_KeepsTheRudderBelowItsStall()
        {
            const double HEIGHT = 19600;
            const double DISTANCE = 14000;
            double course = Deg2Rad(60);
            var turning = new V3(Deg2Rad(2.7), Deg2Rad(0.6), Deg2Rad(-2.2));

            Plane plane = Fleet.LongRudder();
            var report = new ScenarioReport(_output, "U17");
            RoundWorld world = RoundWorld.Kerbin();
            var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(200), DISTANCE), course, HEIGHT, 1);
            StartFromAnEntry(landing.Flight, plane, HEIGHT, 300, Deg2Rad(27), Deg2Rad(-15), course, 0);
            landing.Flight.Simulator.Disturb(Q3.identity, turning);
            landing.Fly(report);

            double largestSlip = landing.Flight.Record.Where(s => s.Time < 60).Max(s => Abs(s.Sideslip));
            report.AtMost(plane, "largest slip", largestSlip, 3);
            report.IsTrue(plane, "lands well", landing.IsGood);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Asked for so fast that the round world takes a part of the weight.  The speeds of the final are those of a plane that has
        ///     all of it again.
        /// </summary>
        [PlaneTheory]
        [InlineData(90)]
        [InlineData(270)]
        public void U55_AskedForWhenFast(double course)
        {
            const double HEIGHT = 20000;
            const double SPEED  = 1000;

            // in reach of the steepest glider
            const double DISTANCE = 60000;

            // the table finds a stall speed in steps of 2 %
            const double MOST_ERROR = 0.02;

            var report = new ScenarioReport(_output, $"U55 course {course}");
            RoundWorld world = RoundWorld.Kerbin();
            foreach (Plane plane in Gliders(false))
            {
                GlideTable right = SimulatedGlideTable.For(plane, false, 1);
                right.Prepare(plane.Mass, world.Pull(RUNWAY_HEIGHT));
                double glideSpeed = right.TrueSpeed(HEIGHT, right.GlideSpeed(HEIGHT));
                V3 place = PlaceFrom(world, Deg2Rad(course + 180), DISTANCE);
                var landing = new Landing(plane, false, world, place, Deg2Rad(course), HEIGHT, 1, SPEED / glideSpeed);
                landing.Fly(report);

                double rightStall = right.StallSpeed(RUNWAY_HEIGHT);
                double error = landing.Table.StallSpeed(RUNWAY_HEIGHT) / rightStall - 1;
                report.Line(plane, $"stall speed {100 * error:F1} % off | {landing.Describe()}");
                report.AtMost(plane, "error of the stall speed", Abs(error), MOST_ERROR);
                report.IsTrue(plane, "lands well", landing.IsGood);
            }

            report.AssertAllPassed();
        }

        private static void StartFromAnEntry(TestFlight flight, Plane plane, double height, double speed, double angleOfAttack, double climbAngle,
            double course, double bank)
        {
            var analysis = new PlaneAnalysis(plane, flight.Simulator.Aerodynamics, height);
            double pitch = analysis.PitchTrim(speed, angleOfAttack);
            // an entry holds a higher angle with thrusters
            flight.Simulator.Command = new V3(0, double.IsNaN(pitch) ? 1 : pitch, 0);
            flight.Simulator.Start(height, speed, angleOfAttack, climbAngle);
            flight.Simulator.TurnTo(course);
            flight.Simulator.Disturb(Q3.AngleAxis(bank, flight.Simulator.Velocity.normalized), V3.zero);
            flight.Adapter.StartLag(flight.Simulator.Command);
            flight.Autopilot.StartAfterAnEntry(flight.Simulator.Command, flight.Adapter.ReadState());
            flight.Commands.Controls = flight.Simulator.Command;
        }
    }
}
