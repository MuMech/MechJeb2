/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     Where a plane stops by the prediction, against one that brakes as hard as it may after the touchdown.  A landing on a long
    ///     runway brakes more gently, so its stop says nothing about the prediction.
    /// </summary>
    [ParallelTestMethods]
    public class StopTests
    {
        /// <summary>From the touchdown to the stop, the plane may need this much more than predicted [m].</summary>
        private const double MOST_LATER_ROLL = 100;

        /// <summary>And this much less, as a share of the way.</summary>
        private const double MOST_EARLIER_ROLL = 0.2;

        /// <summary>
        ///     After a prediction in the air, the plane may stop this share of <see cref="TouchdownPrediction.StopMargin" /> later: that
        ///     margin keeps a plane that isn't warned on the runway, and a bounce needs a part of it too.
        /// </summary>
        private const double MOST_LATER_STOP_OVER_MARGIN = 0.5;

        /// <summary>Of the lowest wheel over the start of the runway when the landing is predicted [m].</summary>
        private const double HEIGHT_OF_PREDICTION = 140;

        private readonly ITestOutputHelper _output;

        public StopTests(ITestOutputHelper output) => _output = output;

        /// <summary>A rollout as if the runway ended right ahead: the brakes are always as hard as they may be.</summary>
        private sealed class HardestRollout : IPlaneProcedure
        {
            private readonly Rollout _rollout = new Rollout();
            private readonly Runway  _runway;

            private PlaneConfiguration _configuration = new PlaneConfiguration { GearDown = true };

            public HardestRollout(Runway runway) => _runway = runway;

            public bool HasStopped => _rollout.HasStopped;

            public PlaneConfiguration? Configuration => _configuration;

            public bool IsNearTheGround => true;

            public void Restart() { }

            public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
            {
                targets.Lateral    = LateralMode.COURSE;
                targets.Course     = _runway.Course(state.Place);
                targets.CourseRate = 0;
                _rollout.Update(state, 0, double.PositiveInfinity, autopilot.Undercarriage, ref targets, ref _configuration);
            }
        }

        /// <summary>Brakes a plane that has touched down, and compares its stop with the predicted ones.</summary>
        /// <param name="report"></param>
        /// <param name="flight"></param>
        /// <param name="runway"></param>
        /// <param name="table">For the plane as it is on the ground.</param>
        /// <param name="predicted">Before the touchdown.</param>
        private static void BrakeAndCompare(ScenarioReport report, TestFlight flight, Runway runway, GlideTable table,
            in TouchdownPrediction predicted)
        {
            PlaneSimulator simulator = flight.Simulator;
            Plane plane = simulator.Plane;
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            double touchdown = runway.Along(simulator.Place);
            double speed = simulator.Velocity.magnitude;
            double predictedRoll = Rollout.LengthToStop(speed, simulator.Height, 0, table, simulator.Wheels!.Shape);

            var rollout = new HardestRollout(runway);
            flight.Procedure = rollout;
            while (!rollout.HasStopped && !flight.Lost)
                flight.Tick();

            double stop = runway.Along(simulator.Place);
            double roll = stop - touchdown;
            double earlierRoll = predictedRoll - roll;
            double laterStop = stop - predicted.StopsAt;
            double mostLaterStop = MOST_LATER_STOP_OVER_MARGIN * TouchdownPrediction.StopMargin(speed);
            bool isWarned = !predicted.StopsOn(runway.Length);
            report.Line(plane, $"{speed,5:F1} m/s | rolls {roll,5:F0} m, {earlierRoll,5:F0} less than predicted"
                + $" | stops at {stop,5:F0} m, {laterStop,5:F0} later than predicted in the air, at most {mostLaterStop:F0}"
                + $", reliable {predicted.IsReliable}, warned {isWarned}");
            report.AtMost(plane, "rolls farther than predicted", -earlierRoll, MOST_LATER_ROLL);
            report.AtMost(plane, "rolls less far than predicted, as a share", earlierRoll / roll, MOST_EARLIER_ROLL);
            if (predicted.IsReliable)
                report.AtMost(plane, "stops later than predicted", laterStop, mostLaterStop);
            if (!isWarned)
                report.IsTrue(plane, "stops on the runway without a warning", rollout.HasStopped && stop <= runway.Length);
        }

        /// <summary>On a long runway, and on one that asks for a slow touchdown.</summary>
        [PlaneTheory]
        [InlineData(false, 8000)]
        [InlineData(false, 1000)]
        [InlineData(true, 8000)]
        [InlineData(true, 2800)]
        public void WithAnEngine(bool far, double length)
        {
            var report = new ScenarioReport(_output, $"stop far {far} length {length}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Runway runway = LandingTests.MakeRunway(far, itsLength: length);
                LandingTests.Landing landing = LandingTests.OnFinal(plane, far, runway);
                TouchdownPrediction? prediction = null;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    double height = simulator.Height - runway.StartHeight - simulator.Wheels!.Shape.StandingHeight;
                    bool isOnTheFinal = now.Procedure.Phase == LandingPhase.FINAL;
                    if (prediction == null && isOnTheFinal && height < HEIGHT_OF_PREDICTION)
                        prediction = now.Procedure.PredictFromHere(now.Flight.Adapter.ReadState(), now.Flight.Autopilot);
                    now.EndsHere = now.Procedure.Phase == LandingPhase.ROLLOUT;
                });
                BrakeAndCompare(report, landing.Flight, runway, SimulatedGlideTable.For(plane, far, 1), prediction!.Value);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     With a short nose gear a plane stands with its nose below the horizon.  The nose has to go down all the way before the brakes
        ///     come on, no faster than for other planes, and the elevator holds nothing against it once it is there.
        /// </summary>
        /// <param name="noseDown">[deg]</param>
        /// <param name="wheelIsBroken">Nothing tells that the nose is on the ground, so the brakes come on later than predicted.</param>
        /// <param name="longestToTheBrakes">From the touchdown [s].</param>
        [PlaneTheory]
        [InlineData(4, false, Rollout.TIME_TO_BRAKE)]
        [InlineData(4, true, 6)]
        [InlineData(0, true, 6)]
        public void WithTheNoseLow(double noseDown, bool wheelIsBroken, double longestToTheBrakes)
        {
            const double LENGTH          = 4000;
            const double FASTEST_DOWN    = 2.5;
            const double ELEVATOR_AT_END = 0.05;

            var report = new ScenarioReport(_output, $"stop with the nose {noseDown}° down, its wheel broken {wheelIsBroken}");
            Plane plane = Fleet.Airliner();
            plane.StandsNoseDown    = Deg2Rad(noseDown);
            plane.NoseWheelIsBroken = wheelIsBroken;
            Runway runway = LandingTests.MakeRunway(false, itsLength: LENGTH);
            LandingTests.Landing landing = LandingTests.OnFinal(plane, false, runway);
            landing.Fly(report, now => now.EndsHere = now.Procedure.Phase == LandingPhase.ROLLOUT);

            TestFlight flight = landing.Flight;
            PlaneSimulator simulator = flight.Simulator;
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            double touchdown = runway.Along(simulator.Place);
            double timeOfTouchdown = simulator.Time;
            double speed = simulator.Velocity.magnitude;
            double predictedRoll = Rollout.LengthToStop(speed, simulator.Height, 0, table, simulator.Wheels!.Shape);

            var rollout = new HardestRollout(runway);
            flight.Procedure = rollout;
            double timeToTheBrakes = double.PositiveInfinity;
            double fastestDown = 0;
            while (!rollout.HasStopped && !flight.Lost)
            {
                flight.Tick();
                if (simulator.Wheels.Brakes > 0)
                    timeToTheBrakes = Min(timeToTheBrakes, simulator.Time - timeOfTouchdown);
                else
                    fastestDown = Max(fastestDown, -Rad2Deg(simulator.Rate.y));
            }

            double roll = runway.Along(simulator.Place) - touchdown;
            double laterBrakes = longestToTheBrakes - Rollout.TIME_TO_BRAKE;
            double mostLaterRoll = MOST_LATER_ROLL + speed * laterBrakes;
            double elevator = flight.Commands.Controls.y;
            report.Line(plane, $"brakes after {timeToTheBrakes:F1} s, nose down at {fastestDown:F1}°/s, elevator at the end {elevator:F2}"
                + $" | rolls {roll:F0} m, predicted {predictedRoll:F0} m");
            report.IsTrue(plane, "stops", rollout.HasStopped);
            report.AtMost(plane, "time to the brakes", timeToTheBrakes, longestToTheBrakes);
            report.AtMost(plane, "nose comes down", fastestDown, FASTEST_DOWN);
            report.AtMost(plane, "elevator at the end", Abs(elevator), ELEVATOR_AT_END);
            report.AtMost(plane, "rolls farther than predicted", roll - predictedRoll, mostLaterRoll);
            report.AtMost(plane, "rolls less far than predicted, as a share", (predictedRoll - roll) / roll, MOST_EARLIER_ROLL);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     A bump throws the nose up again while it comes down.  The brakes would drop it on its wheel from there, so they wait until it is
        ///     down.
        /// </summary>
        [PlaneFact]
        public void WithABumpWhileTheNoseComesDown()
        {
            const double TIME_OF_BUMP = 0.5;
            double bump = Deg2Rad(15);

            var report = new ScenarioReport(_output, "stop with a bump that throws the nose up");
            Plane plane = Fleet.Airliner();
            Runway runway = LandingTests.MakeRunway(false, itsLength: 4000);
            LandingTests.Landing landing = LandingTests.OnFinal(plane, false, runway);
            landing.Fly(report, now => now.EndsHere = now.Procedure.Phase == LandingPhase.ROLLOUT);

            PlaneSimulator simulator = landing.Flight.Simulator;
            double touchdown = simulator.Time;
            bool wasThrownUp = false;
            BrakeWithTheNoseDown(report, landing.Flight, runway, () =>
            {
                if (wasThrownUp || simulator.Time < touchdown + TIME_OF_BUMP)
                    return;
                simulator.Knock(new V3(0, bump, 0));
                wasThrownUp = true;
            });
            report.AssertAllPassed();
        }

        /// <summary>
        ///     The air holds the nose of a tail-heavy plane up, against the full elevator, until the plane is slower.  It brakes then, and not
        ///     while the nose stands still up there.
        /// </summary>
        [PlaneFact]
        public void WithTheNoseHeldUpByTheAir()
        {
            // of the air at the touchdown, over the weight and the size of the plane: more than the elevator has
            const double MOMENT_UP = 0.36;

            var report = new ScenarioReport(_output, "stop of a tail-heavy plane");
            Plane plane = Fleet.Airliner();
            Runway runway = LandingTests.MakeRunway(false, itsLength: 8000);
            LandingTests.Landing landing = LandingTests.OnFinal(plane, false, runway);
            landing.Fly(report, now => now.EndsHere = now.Procedure.Phase == LandingPhase.ROLLOUT);

            PlaneSimulator simulator = landing.Flight.Simulator;
            double speedOfTouchdown = simulator.Velocity.magnitude;
            double size = Sqrt(plane.Inertia.y / plane.Mass);
            double momentAtTouchdown = MOMENT_UP * size * plane.Mass * PlaneSimulator.GRAVITY;
            BrakeWithTheNoseDown(report, landing.Flight, runway, () =>
            {
                double shareOfSpeed = simulator.Velocity.magnitude / speedOfTouchdown;
                simulator.HiddenTorque = new V3(0, momentAtTouchdown * shareOfSpeed * shareOfSpeed, 0);
            });
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Brakes a plane that has touched down and stands level, and checks that its brakes come on only with the nose down, and that a
        ///     hop doesn't put the nose down in the air.
        /// </summary>
        /// <param name="report"></param>
        /// <param name="flight"></param>
        /// <param name="runway"></param>
        /// <param name="disturb">Before each step.</param>
        private static void BrakeWithTheNoseDown(ScenarioReport report, TestFlight flight, Runway runway, Action disturb)
        {
            const double HIGHEST_WITH_BRAKES = 2.1;
            const double LOWEST_BEFORE       = -0.5;

            PlaneSimulator simulator = flight.Simulator;
            Plane plane = simulator.Plane;
            double touchdown = simulator.Time;
            var rollout = new HardestRollout(runway);
            flight.Procedure = rollout;
            double highest = double.NegativeInfinity;
            double timeToTheBrakes = double.PositiveInfinity;
            double noseAtTheBrakes = double.PositiveInfinity;
            while (!rollout.HasStopped && !flight.Lost)
            {
                disturb();
                flight.Tick();
                double noseUp = Rad2Deg(SafeAsin(-(simulator.Attitude * V3.forward).z));
                highest = Max(highest, noseUp);
                bool brakesComeOn = simulator.Wheels!.Brakes > 0 && double.IsInfinity(timeToTheBrakes);
                if (!brakesComeOn)
                    continue;
                timeToTheBrakes = simulator.Time - touchdown;
                noseAtTheBrakes = noseUp;
            }

            report.Line(plane, $"nose up to {highest:F1}°, brakes after {timeToTheBrakes:F1} s with the nose at {noseAtTheBrakes:F1}°");
            report.IsTrue(plane, "stops", rollout.HasStopped);
            report.AtMost(plane, "nose when the brakes come on", noseAtTheBrakes, HIGHEST_WITH_BRAKES);
            report.AtMost(plane, "nose below the horizon then", -noseAtTheBrakes, -LOWEST_BEFORE);
        }

        /// <summary>With FAR most of the planes glide too badly to land without an engine.</summary>
        [PlaneTheory]
        [InlineData(false, 10)]
        [InlineData(true, 4)]
        public void WithoutAnEngine(bool far, int leastCompared)
        {
            const double HEIGHT              = 5000;
            const double USE                 = 0.2;
            const double LENGTH              = 4000;
            const double BEFORE_THE_PULL_OUT = 50;

            var report = new ScenarioReport(_output, $"stop without an engine far {far}");
            int compared = 0;
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                plane.FullThrust = 0;
                RoundWorld world = RoundWorld.Kerbin();
                V3 place = GlideTests.PlaceFrom(world, Deg2Rad(270), GlideTests.DistanceFor(plane, far, HEIGHT, USE));
                var landing = new GlideTests.Landing(plane, far, world, place, Deg2Rad(90), HEIGHT, 1, runwayLength: LENGTH);
                Runway runway = landing.Runway;
                var predictor = new TouchdownPredictor(runway, landing.Table);
                TouchdownPrediction? prediction = null;
                bool hasTouched = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    Undercarriage wheels = simulator.Wheels!.Shape;
                    double height = simulator.Height - runway.StartHeight - wheels.StandingHeight;
                    double heightOfPrediction = Max(HEIGHT_OF_PREDICTION, now.Procedure.PullOutHeight + BEFORE_THE_PULL_OUT);
                    if (prediction == null && height < heightOfPrediction)
                    {
                        FinalShape shape = predictor.PullOutFor(now.Procedure.TouchdownSpeed, Deployment.Clean, wheels, out _);
                        prediction = predictor.From(StateOf(simulator, runway), shape, wheels);
                    }

                    if (hasTouched || now.Procedure.Phase != LandingPhase.ROLLOUT)
                        return;

                    hasTouched = true;
                    if (!now.IsGood)
                        return;

                    compared++;
                    BrakeAndCompare(report, now.Flight, runway, SimulatedGlideTable.For(plane, far, 1), prediction!.Value);
                    now.Flight.Procedure = now.Procedure;
                });
            }

            report.AssertAllPassed();
            Assert.InRange(compared, leastCompared, int.MaxValue);
        }

        private static FinalState StateOf(PlaneSimulator simulator, Runway runway) => new FinalState
        {
            Along            = runway.Along(simulator.Place),
            Height           = simulator.Height,
            Speed            = simulator.Velocity.magnitude,
            Sink             = simulator.Velocity.z,
            AirbrakePosition = simulator.Airbrake
        };
    }
}
