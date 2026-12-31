/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;
using LandingProcedure = MechJebLib.Planes.Procedures.Landing;

namespace MechJebLibTest.PlaneSim
{
    public partial class LandingTests
    {
        /// <summary>Of the first of the two heights at which the landing looks at itself [m].</summary>
        private const double FIRST_GATE = 60;

        /// <summary>A landing whose targets are looked at each step.</summary>
        private sealed class WatchedTargets : IPlaneProcedure
        {
            private readonly LandingProcedure _landing;

            public WatchedTargets(LandingProcedure landing) => _landing = landing;

            public bool AreNumbers { get; private set; } = true;

            public PlaneConfiguration? Configuration => _landing.Configuration;

            public bool IsNearTheGround => _landing.IsNearTheGround;

            public void Restart() => _landing.Restart();

            public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
            {
                _landing.Update(state, autopilot, ref targets);
                bool verticalIsGood = IsFinite(targets.ClimbAngle) && IsFinite(targets.VerticalSpeed) && IsFinite(targets.Height)
                                      && IsFinite(targets.LoadFactor);
                bool lateralIsGood = IsFinite(targets.Bank) && IsFinite(targets.Course) && IsFinite(targets.CourseRate);
                bool speedIsGood = IsFinite(targets.Speed) && IsFinite(targets.Throttle);
                AreNumbers &= verticalIsGood && lateralIsGood && speedIsGood;
            }
        }

        /// <summary>A plane without brakes never stops by the prediction: it warns, and lands once.</summary>
        [PlaneFact]
        public void L17_WithoutBrakes()
        {
            var report = new ScenarioReport(_output, "L17");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                plane.HasWheelBrakes = false;
                Landing landing = OnFinal(plane, false, MakeRunway(false));
                var watched = new WatchedTargets(landing.Procedure);
                landing.Flight.Procedure = watched;
                landing.Fly(report);

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "no warning", landing.Procedure.RunwayIsTooShort);
                report.IsTrue(plane, "says how much runway is missing", double.IsPositiveInfinity(landing.Procedure.MissingRunway));
                report.IsTrue(plane, "a target is no number", watched.AreNumbers);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                report.IsTrue(plane, "never stopped", landing.HasStopped);
                report.AtMost(plane, "sink", landing.Sink, 1.5);
            }

            report.AssertAllPassed();
        }

        /// <summary>Lifted far above its path close to a long runway: it touches down a little later, and that is good enough.</summary>
        [PlaneFact]
        public void L18_TooHighAtTheGateButGoodEnough()
        {
            const double LIFTED        = 60;
            const double LIFTED_AT     = 65;
            const double HIGH          = 25;
            const double RUNWAY        = 4000;

            var report = new ScenarioReport(_output, "L18");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Landing landing = OnFinal(plane, false, MakeRunway(false, itsLength: RUNWAY));
                bool isLifted = false;
                double aboveAtTheGate = double.NaN;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    double height = simulator.Wheels!.LowestHeight;
                    if (!isLifted && simulator.Time > 1 && height < LIFTED_AT)
                    {
                        isLifted = true;
                        simulator.Lift(LIFTED);
                        return;
                    }

                    if (isLifted && double.IsNaN(aboveAtTheGate) && height < FIRST_GATE)
                        aboveAtTheGate = now.Procedure.AbovePath;
                });

                report.Line(plane, $"{aboveAtTheGate,4:F0} m above the path at the gate | {landing.Describe()}");
                report.AtMost(plane, "too near to the path at the gate", HIGH, aboveAtTheGate);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                report.IsTrue(plane, "stops on it", landing.HasStopped && landing.Runway.Along(landing.Flight.Simulator.Place) < RUNWAY);
                report.AtMost(plane, "sink", landing.Sink, 1.5);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     So fast at the first gate that no prediction can be believed: the limits of its speed and height send it round.  The
        ///     propeller plane barely climbs, so it lands all the same.
        /// </summary>
        [PlaneFact]
        public void L19_FarTooFastAtTheGate()
        {
            const double FASTER    = 1.6;
            const double FASTER_AT = 65;

            var report = new ScenarioReport(_output, "L19");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Landing landing = OnFinal(plane, false, MakeRunway(false));
                bool isFaster = false;
                GoAroundReason firstReason = GoAroundReason.NONE;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (!isFaster && simulator.Time > 1 && simulator.Wheels!.LowestHeight < FASTER_AT)
                    {
                        isFaster = true;
                        simulator.SpeedUp(FASTER);
                    }

                    if (now.Procedure.GoArounds == 1)
                        firstReason = now.Procedure.LastReason;
                });

                report.Line(plane, $"first {firstReason} | {landing.Describe()}");
                bool isByALimit = firstReason == GoAroundReason.WRONG_SPEED || firstReason == GoAroundReason.WRONG_HEIGHT;
                if (ScenarioReport.IsProp(plane))
                    report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                else
                    report.IsTrue(plane, "went around by a limit", isByALimit);
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>The shortest runway that brings no warning is one on which the plane stops.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L20_StopsWhereItDoesNotWarn(bool far)
        {
            var report = new ScenarioReport(_output, $"L20 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                double length = ShortestWithoutAWarning(plane, far);
                Landing landing = OnFinal(plane, far, MakeRunway(far, itsLength: length));
                landing.Fly(report);

                double left = length - landing.Runway.Along(landing.Flight.Simulator.Place);
                report.Line(plane, $"{length,5:F0} m long, {left,4:F0} m left | {landing.Describe()}");
                report.IsTrue(plane, "stopped", landing.HasStopped);
                report.AtMost(plane, "past the end", -left, 0);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            }

            report.AssertAllPassed();
        }

        /// <summary>What each step of a landing takes, and whether it made a prediction.</summary>
        private sealed class TimedSteps : IPlaneProcedure
        {
            private readonly LandingProcedure _landing;

            public TimedSteps(LandingProcedure landing) => _landing = landing;

            /// <summary>In milliseconds.</summary>
            public List<double> WithAPrediction { get; } = new List<double>();

            /// <summary>In milliseconds.</summary>
            public List<double> Without { get; } = new List<double>();

            public int MostPredictionsInAStep { get; private set; }

            public PlaneConfiguration? Configuration => _landing.Configuration;

            public bool IsNearTheGround => _landing.IsNearTheGround;

            public void Restart() => _landing.Restart();

            public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
            {
                int before = _landing.Predictions;
                var watch = Stopwatch.StartNew();
                _landing.Update(state, autopilot, ref targets);
                double time = watch.Elapsed.TotalMilliseconds;
                int predictions = _landing.Predictions - before;

                MostPredictionsInAStep = Max(MostPredictionsInAStep, predictions);
                if (predictions > 0)
                    WithAPrediction.Add(time);
                else
                    Without.Add(time);
            }
        }

        /// <summary>
        ///     A step makes one prediction at most, on a long runway and on one that the search has to work for.  The times are only
        ///     printed: they depend on what else the computer does.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 8000)]
        [InlineData(false, 1500)]
        [InlineData(true, 8000)]
        [InlineData(true, 3900)]
        public void L21_OnePredictionInAStep(bool far, double length)
        {
            var report = new ScenarioReport(_output, $"L21 far {far} length {length}");
            Plane plane = Fleet.Airliner();
            Landing landing = OnFinal(plane, far, MakeRunway(far, itsLength: length), 12000);
            var steps = new TimedSteps(landing.Procedure);
            landing.Flight.Procedure = steps;
            landing.Fly(report);

            // the first ones wait for the compiler
            const int FIRST_ONES = 5;
            List<double> predicting = steps.WithAPrediction.Skip(FIRST_ONES).OrderBy(time => time).ToList();
            List<double> others = steps.Without.Skip(FIRST_ONES).OrderBy(time => time).ToList();
            _output.WriteLine($"{landing.Procedure.Predictions} predictions in {steps.WithAPrediction.Count + steps.Without.Count} steps of a "
                + $"landing from 12 km | with one: median {predicting[predicting.Count / 2]:F2} ms, 95 % {predicting[predicting.Count * 95 / 100]:F2}, "
                + $"worst {predicting.Last():F2} | without: median {others[others.Count / 2]:F3}, worst {others.Last():F2}");
            report.Line(plane, landing.Describe());
            PrintTheTimeToPrepare(plane, far);
            Assert.True(landing.HasStopped);
            Assert.Equal(1, steps.MostPredictionsInAStep);
        }

        /// <summary>The table is prepared on a step without a prediction, when the mass has changed.</summary>
        private void PrintTheTimeToPrepare(Plane plane, bool far)
        {
            const int TIMES = 20;

            GlideTable table = SimulatedGlideTable.For(plane, far, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < TIMES; i++)
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            double wholeTable = watch.Elapsed.TotalMilliseconds / TIMES;
            _output.WriteLine($"prepares the table in {wholeTable:F2} ms, and one height in {wholeTable / GlideTable.HEIGHTS:F2} ms");
        }

        /// <summary>
        ///     Before the final a search every five seconds is enough.  When the plane loses some of its mass, or its flaps move, the
        ///     next one begins at once.
        /// </summary>
        [PlaneFact]
        public void L26_SearchesSeldomBeforeTheFinal()
        {
            const double USUAL_TIME = 5;
            const double ONE_STEP   = 0.021;
            const double LIGHTER    = 0.95;

            // some steps go by while the table is prepared for the new mass
            const double TIME_TO_PREPARE = 0.7;

            // so long that a search needs one prediction only
            Plane plane = FlapTests.AirlinerWithFlaps();
            Landing landing = OnFinal(plane, false, MakeRunway(false, itsLength: LONG_RUNWAY), 25000);
            FlyTheFirstSeconds(landing);

            TimeToTheNextPrediction(landing);
            Assert.InRange(TimeToTheNextPrediction(landing), USUAL_TIME - ONE_STEP, USUAL_TIME + ONE_STEP);

            plane.FlapsOut = true;
            Assert.InRange(TimeToTheNextPrediction(landing), 0, 2 * ONE_STEP);
            Assert.InRange(TimeToTheNextPrediction(landing), USUAL_TIME - ONE_STEP, USUAL_TIME + ONE_STEP);

            plane.Mass *= LIGHTER;
            Assert.InRange(TimeToTheNextPrediction(landing), 0, TIME_TO_PREPARE);
            Assert.Equal(LandingPhase.TO_THE_FINAL, landing.Procedure.Phase);
        }

        private static double TimeToTheNextPrediction(Landing landing)
        {
            double start = landing.Flight.Simulator.Time;
            int before = landing.Procedure.Predictions;
            while (landing.Procedure.Predictions == before)
                landing.Flight.Tick();
            return landing.Flight.Simulator.Time - start;
        }

        /// <summary>Some seconds of the final, with their searches, and the prediction of a gate.</summary>
        [PlaneFact]
        public void L22_SearchesWithoutGarbage()
        {
            const int SECONDS = 3;
            const int LEAST   = 10;

            Landing landing = OnFinal(Fleet.Airliner(), false, MakeRunway(false, itsLength: 1500));
            FlyTheFirstSeconds(landing);
            LandingProcedure procedure = landing.Procedure;
            PlaneAutopilot autopilot = landing.Flight.Autopilot;
            PlaneState state = landing.Flight.Adapter.ReadState();
            GuidanceTargets targets = landing.Flight.Targets;
            int before = procedure.Predictions;

            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (double time = 0; time < SECONDS; time += state.Step)
                {
                    state.Time += state.Step;
                    procedure.Update(state, autopilot, ref targets);
                }

                procedure.PredictFromHere(state, autopilot);
            });

            Assert.InRange(procedure.Predictions - before, LEAST, int.MaxValue);
        }

        /// <summary>By its warning in the first seconds of the final [m].</summary>
        private double ShortestWithoutAWarning(Plane plane, bool far)
        {
            const double CLOSE_ENOUGH = 10;

            double tooShort = 100;
            double longEnough = LONG_RUNWAY;
            while (longEnough - tooShort > CLOSE_ENOUGH)
            {
                double middle = 0.5 * (tooShort + longEnough);
                Landing landing = OnFinal(plane, far, MakeRunway(far, itsLength: middle));
                FlyTheFirstSeconds(landing);
                if (landing.Procedure.RunwayIsTooShort)
                    tooShort = middle;
                else
                    longEnough = middle;
            }

            return longEnough;
        }
    }
}
