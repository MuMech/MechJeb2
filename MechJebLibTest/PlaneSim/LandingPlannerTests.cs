/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>The plans of landings, with and without an engine.  Nothing is flown here.</summary>
    [ParallelTestMethods]
    public class LandingPlannerTests
    {
        private const double STEP = 0.02;

        /// <summary>A search may take this long, as the plane flies on meanwhile [s].</summary>
        private const double LONGEST_SEARCH = 5;

        /// <summary>A path with more use than this leaves too little for what the plan gets wrong.</summary>
        private const double MOST_USE_WITH_AN_ENGINE = 0.55;

        private const double GLIDE_ANGLE = 3;

        private readonly ITestOutputHelper _output;

        public LandingPlannerTests(ITestOutputHelper output) => _output = output;

        private static readonly RoundWorld _world = RoundWorld.Kerbin();

        /// <summary>A plane above the surroundings of a runway, and the planner for it.</summary>
        private sealed class Arrival
        {
            private readonly Plane _plane;

            public readonly Runway         Runway;
            public readonly GlideTable     Table;
            public readonly LandingPlanner Planner;

            public PlaneState State;

            /// <summary>How long the last search took [s].</summary>
            public double SearchTime;

            /// <summary>Of the work of one step of the last search [ms].</summary>
            public double LongestStep;

            public Arrival(Plane plane, bool far)
            {
                _plane = plane;
                Runway = LandingTests.MakeRunway(far);
                Table  = SimulatedGlideTable.For(plane, far, 1);
                Table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
                Planner = new LandingPlanner(Runway, Table, new TouchdownPredictor(Runway, Table)) { Wheels = new Wheels(plane).Shape };
            }

            /// <summary>Of the touchdown on the runway, an equivalent airspeed [m/s].</summary>
            public double TouchdownSpeed(double overStall) => overStall * Table.StallSpeed(Runway.StartHeight);

            /// <summary>At its glide speed.</summary>
            /// <param name="along">From the start of the runway [m].</param>
            /// <param name="aside">To the right of it [m].</param>
            /// <param name="course">To the right of the one of the runway [rad].</param>
            /// <param name="height">[m]</param>
            public void PutAt(double along, double aside, double course, double height)
            {
                V3 onTheLine = Runway.PlaceAt(along);
                V3 place = Globe.Move(onTheLine, Globe.RightOf(onTheLine, Runway.DirectionAt(onTheLine)), aside / (_world.Radius + height));
                double courseFromNorth = Runway.Course(onTheLine) + course;
                double speed = Table.TrueSpeed(height, Planner.Energy.GlideSpeed(height));
                AirSample air = Atmosphere.At(height);
                State = new PlaneState
                {
                    Step         = STEP,
                    Height       = height,
                    WheelHeight  = height,
                    Place        = place,
                    PlanetRadius = _world.Radius,
                    Velocity     = new V3(speed * Cos(courseFromNorth), speed * Sin(courseFromNorth), 0),
                    Mass         = _plane.Mass,
                    Gravity      = PlaneSimulator.GRAVITY,
                    Density      = air.Density,
                    SpeedOfSound = air.SpeedOfSound,
                    FullThrust   = _plane.FullThrust
                };
            }

            public LandingPlan? PlanWithEngine(double degrees = GLIDE_ANGLE, LandingPlan? present = null)
            {
                StartWithEngine(degrees);
                return Search(present);
            }

            public LandingPlan? PlanWithoutEngine(LandingPlan? present = null)
            {
                StartWithoutEngine();
                return Search(present);
            }

            public void StartWithEngine(double degrees = GLIDE_ANGLE)
            {
                const double OVER_STALL = 1.2;
                Planner.Start(State, true, Deg2Rad(degrees), TouchdownSpeed(OVER_STALL));
            }

            public void StartWithoutEngine()
            {
                const double OVER_STALL = 1.3;
                Planner.Start(State, false, 0, TouchdownSpeed(OVER_STALL));
            }

            /// <summary>Until the search ends.  The plane stays where it is.</summary>
            public LandingPlan? Search(LandingPlan? present)
            {
                SearchTime  = 0;
                LongestStep = 0;
                LandingPlan? plan = present;
                do
                {
                    var watch = Stopwatch.StartNew();
                    plan        =  Planner.Continue(State, plan);
                    LongestStep =  Max(LongestStep, watch.Elapsed.TotalMilliseconds);
                    SearchTime  += STEP;
                } while (Planner.IsSearching);

                return plan;
            }
        }

        private static string Describe(LandingPlan? plan, Arrival arrival)
        {
            if (plan == null)
                return $"no plan, {arrival.SearchTime:F2} s, {arrival.LongestStep:F1} ms";
            GlidePath path = plan.Path;
            return $"use {plan.Use,5:F2} length {path.Length / 1000,6:F1} km final {path.FinalLength / 1000,4:F1} km rounds {path.Rounds,5:F2}"
                + $" | touches at {plan.Touchdown.Along,5:F0} with {plan.Touchdown.Speed,5:F1} reliable {plan.Touchdown.IsReliable}"
                + $" | {arrival.SearchTime:F2} s, {arrival.LongestStep:F1} ms";
        }

        /// <summary>The way that a landing with an engine takes: no round, and no detour.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void WithAnEngineItTakesTheShortestWay(bool far)
        {
            const double HEIGHT       = 1000;
            const int    STARTS       = 10;
            const double NEAREST      = 25000;
            const double FARTHEST     = 60000;
            const double MOST_FARTHER = 1.02;

            var random = new Random(1);
            var report = new ScenarioReport(_output, $"the shortest way, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                var arrival = new Arrival(plane, far);

                // once a search began the planner has the glide speeds of this landing
                arrival.PutAt(-FARTHEST, 0, 0, HEIGHT);
                arrival.StartWithEngine();
                for (int i = 0; i < STARTS; i++)
                {
                    double distance = Lerp(NEAREST, FARTHEST, random.NextDouble());
                    double bearing = TAU * random.NextDouble();
                    arrival.PutAt(distance * Cos(bearing), distance * Sin(bearing), TAU * random.NextDouble(), HEIGHT);
                    LandingPlan? plan = arrival.PlanWithEngine();
                    report.Line(plane, Describe(plan, arrival));
                    report.IsTrue(plane, "no plan", plan != null);
                    if (plan == null)
                        continue;

                    double turnRadius = plan.Energy.TurnRadius(HEIGHT);
                    double overShortest = plan.Path.Length / ShortestWay(arrival, plan, turnRadius);
                    report.AtMost(plane, "over the shortest way", overShortest, MOST_FARTHER);
                    report.AtMost(plane, "rounds", plan.Path.Rounds, 1);
                    report.IsTrue(plane, "has no engine", plan.HasEngine);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>The same near the runway, where the circles overlap and some ways need a third turn.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void NearTheRunwayItTakesTheShortestWayToo(bool far)
        {
            const double HEIGHT       = 350;
            const int    STARTS       = 100;
            const double FARTHEST     = 15000;
            const double MOST_FARTHER = 1.05;

            var random = new Random(3);
            var report = new ScenarioReport(_output, $"the shortest way near the runway, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                var arrival = new Arrival(plane, far);
                arrival.PutAt(-FARTHEST, 0, 0, HEIGHT);
                arrival.StartWithEngine();
                int detours = 0;
                double worst = 0;
                string worstWay = "";
                for (int i = 0; i < STARTS; i++)
                {
                    double x = Lerp(-FARTHEST, FARTHEST, random.NextDouble());
                    double y = Lerp(-FARTHEST, FARTHEST, random.NextDouble());
                    double course = TAU * random.NextDouble();
                    arrival.PutAt(x, y, course, HEIGHT);
                    LandingPlan? plan = arrival.PlanWithEngine();
                    Assert.NotNull(plan);

                    // so near the ground the glide speed changes much with the height, and the radius by the height alone is too small
                    double turnRadius = plan!.Energy.TurnRadius(HEIGHT, arrival.State.Velocity.magnitude);
                    double overShortest = plan.Path.Length / ShortestWay(arrival, plan, turnRadius);
                    if (overShortest > MOST_FARTHER)
                        detours++;
                    if (overShortest <= worst)
                        continue;
                    worst    = overShortest;
                    worstWay = $"from {x:F0}, {y:F0} at {Rad2Deg(course):F0} degrees: {Describe(plan, arrival)}";
                }

                report.Line(plane, $"{detours} detours, the worst {worst:F2} {worstWay}");
                report.AtMost(plane, "over the shortest way", worst, MOST_FARTHER);
            }

            report.AssertAllPassed();
        }

        /// <summary>A plane on the course of the runway, near the start of the final or on the slope, flies straight in.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void APlaneThatIsLinedUpFliesStraightIn(bool far)
        {
            const double MOST_FARTHER = 1.02;

            var report = new ScenarioReport(_output, $"lined up, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                var arrival = new Arrival(plane, far);
                arrival.PutAt(-30000, 0, 0, 500);
                LandingPlan? first = arrival.PlanWithEngine();
                double end = first!.Final.EndAlong;
                double startOfFinal = end - first.Path.FinalLength;
                double joining = first.HeightAt(startOfFinal);
                foreach (double beforeTheFinal in new[] { 2000.0, 100, 0, -1000 })
                {
                    foreach (double tooHigh in new[] { -50.0, 0, 50, 100 })
                        CheckTheWay(startOfFinal - beforeTheFinal, joining + tooHigh, 0);
                    CheckTheWay(startOfFinal - beforeTheFinal, joining, 50);
                }

                foreach (double toTheEnd in new[] { 5000.0, 3000 })
                {
                    CheckTheWay(end - toTheEnd, first.HeightAt(end - toTheEnd), 0);
                    CheckTheWay(end - toTheEnd, first.HeightAt(end - toTheEnd) + 30, 20);
                }

                void CheckTheWay(double along, double height, double aside)
                {
                    arrival.PutAt(along, aside, 0, height);
                    LandingPlan? plan = arrival.PlanWithEngine();
                    string start = $"{end - along:F0} m before the end, {height - joining:F0} m over the start of the final, {aside} m aside";
                    report.Line(plane, $"{start}: {Describe(plan, arrival)}");
                    report.AtMost(plane, $"way from {start}", (plan?.Path.Length ?? 1e9) / (end - along), MOST_FARTHER);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>On the course of the runway but far beside its line, the path begins where the plane is and not on the line.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void APlaneFarBesideTheLineTurnsToIt(bool far)
        {
            const double HEIGHT       = 1000;
            const double MOST_BESIDE  = 100;
            const double LEAST_LENGTH = 0.98;

            var report = new ScenarioReport(_output, $"beside the line, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                var arrival = new Arrival(plane, far);
                foreach (double distance in new[] { 30000.0, 60000 })
                {
                    foreach (double aside in new[] { 3000.0, 6000, 12000 })
                    {
                        arrival.PutAt(-distance, aside, 0, HEIGHT);
                        LandingPlan? plan = arrival.PlanWithEngine();
                        Assert.NotNull(plan);
                        double turnRadius = plan!.Energy.TurnRadius(HEIGHT);
                        if (aside < turnRadius)
                            continue;

                        double beside = Abs(plan.Path.CrossTrack);
                        double overShortest = plan.Path.Length / ShortestWay(arrival, plan, turnRadius);
                        string start = $"{distance:F0} m out, {aside:F0} m aside";
                        report.Line(plane, $"{start}: begins {beside:F0} m beside, {overShortest:F3} of the shortest way");
                        report.AtMost(plane, $"beside the path from {start}", beside, MOST_BESIDE);
                        report.IsTrue(plane, $"shorter than the shortest way from {start}", overShortest > LEAST_LENGTH);
                    }
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>However high the plane is on its final: another path would be a round.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void ASettledFinalIsKept(bool far)
        {
            const double TO_THE_END = 3000;

            var report = new ScenarioReport(_output, $"settled, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                foreach (double tooHigh in new[] { 0.0, 60, 150, 300 })
                {
                    var arrival = new Arrival(plane, far);
                    arrival.PutAt(-20000, 0, 0, 500);
                    LandingPlan? present = arrival.PlanWithEngine();
                    Assert.NotNull(present);
                    double along = present!.Final.EndAlong - TO_THE_END;
                    arrival.PutAt(along, 0, 0, present.HeightAt(along) + tooHigh);
                    arrival.StartWithEngine();
                    LandingPlan? kept = arrival.Search(present);
                    Assert.True(LandingPlanner.IsSettled(present, arrival.State));
                    report.IsTrue(plane, $"gives up its final {tooHigh:F0} m too high: {Describe(kept, arrival)}", kept == present);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>The last fifth of a round is the last turn, also on a circle that is wider than the glider has to fly.</summary>
        [PlaneFact]
        public void TheLastTurnIsSettledOnAWideCircleToo()
        {
            const double BETWEEN     = 10;
            const double ON_THE_TURN = 0.18;
            const double BEFORE_IT   = 0.22;

            var arrival = new Arrival(Fleet.Glider(), false);
            arrival.PutAt(-9000, 3000, PI, 3000);
            LandingPlan? plan = arrival.PlanWithoutEngine();
            Assert.NotNull(plan);
            double radius = 0;
            for (double ahead = 0; ahead < plan!.Path.Length; ahead += BETWEEN)
            {
                Assert.True(plan.Path.PlaceAhead(BETWEEN, out MapPoint next));
                arrival.PutAt(next.X, next.Y, next.Course, 500);
                arrival.Planner.LookAgain(arrival.State, plan);
                double roundsLeft = plan.Path.RoundsLeft;
                if (roundsLeft > BEFORE_IT)
                    Assert.False(LandingPlanner.IsSettled(plan, arrival.State), $"settled with {roundsLeft:F2} rounds left");
                if (roundsLeft <= 0 || roundsLeft > ON_THE_TURN)
                    continue;

                Assert.True(LandingPlanner.IsSettled(plan, arrival.State), $"not settled with {roundsLeft:F2} rounds left");
                radius = 1 / Abs(plan.Path.CurvatureAhead(0));
                if (roundsLeft < 0.5 * ON_THE_TURN)
                    break;
            }

            _output.WriteLine($"circle of {radius:F0} m, tightest {plan.Energy.TurnRadius(500):F0} m");
            Assert.True(radius > 1.5 * plan.Energy.TurnRadius(500));
        }

        /// <summary>What it can't lose on the final keeps a plane from flying straight in.</summary>
        [PlaneFact]
        public void FarTooHighItDoesNotFlyStraightIn()
        {
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Arrival arrival = AtTheFix(plane, false, 1000);
                LandingPlan? plan = arrival.PlanWithEngine();
                Assert.NotNull(plan);
                _output.WriteLine($"{plane.Name}: {Describe(plan, arrival)}");
                Assert.True(plan!.Path.Length > 12000, plane.Name);
                Assert.True(plan.Use < MOST_USE_WITH_AN_ENGINE, plane.Name);
            }
        }

        /// <summary>To the start of the final by the planner of the flights along waypoints, and the final [m].</summary>
        private static double ShortestWay(Arrival arrival, LandingPlan plan, double turnRadius)
        {
            PlaneState state = arrival.State;
            var planner = new PathPlanner(turnRadius, state.PlanetRadius + arrival.Runway.StartHeight);
            var here = new PathPoint(state.Place, Globe.Direction(state.Place, Atan2(state.Velocity.y, state.Velocity.x)));
            V3 startOfFinal = arrival.Runway.PlaceAt(plan.Final.EndAlong - plan.Path.FinalLength);
            var fix = new PathPoint(startOfFinal, arrival.Runway.DirectionAt(startOfFinal));
            return planner.Length(planner.Shortest(here, fix)) + plan.Path.FinalLength;
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TooHighWithAnEngineItGoesRound(bool far)
        {
            const double HEIGHT = 6000;

            var report = new ScenarioReport(_output, $"too high with an engine, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Arrival arrival = AtTheFix(plane, far, HEIGHT);
                LandingPlan? plan = arrival.PlanWithEngine();
                report.Line(plane, Describe(plan, arrival));
                report.IsTrue(plane, "no plan", plan != null);
                if (plan == null)
                    continue;

                report.IsTrue(plane, $"turns {TurnsOf(plan.Path):F2} times", TurnsOf(plan.Path) > 0.99);
                report.AtMost(plane, "use", plan.Use, MOST_USE_WITH_AN_ENGINE);
                CheckThatNoRoundIsTooMany(report, plane, arrival, plan);
            }

            report.AssertAllPassed();
        }

        /// <summary>The path isn't longer than the energy asks for by so much that it would do with a round less.</summary>
        private static void CheckThatNoRoundIsTooMany(ScenarioReport report, Plane plane, Arrival arrival, LandingPlan plan)
        {
            GlideEnergy energy = plan.Energy;
            GlidePath path = plan.Path;
            double has = energy.Usable(arrival.State.Height, arrival.State.Velocity.magnitude, GlidePlanner.BEST_USE);
            double needs = path.EnergyNeeded(energy, GlidePlanner.BEST_USE, path.Length);
            double perDistance = (needs - energy.AtTheEnd) / path.Length;
            double tooLong = (needs - has) / perDistance;
            report.AtMost(plane, "too long, of a round", tooLong / LastRound(arrival, plan), 1);
        }

        /// <summary>
        ///     What the path would be shorter by with a round less [m]: the highest circle, where the plane is now.  With only one round the
        ///     plane turns around and comes back, so there it is twice the way back to the start of the final too.
        /// </summary>
        private static double LastRound(Arrival arrival, LandingPlan plan)
        {
            double circle = TAU * plan.Energy.TurnRadius(arrival.State.Height);
            if (plan.Path.Rounds > 1)
                return circle;

            double startOfFinal = plan.Final.EndAlong - plan.Path.FinalLength;
            double back = Max(arrival.Runway.Along(arrival.State.Place) - startOfFinal, 0);
            return circle + 2 * back;
        }

        /// <summary>
        ///     How many times the plane turns through a whole circle on its way: in the rounds before the final, and in the first turn,
        ///     which can be most of a round itself.
        /// </summary>
        private static double TurnsOf(GlidePath path)
        {
            const double BETWEEN = 10;

            path.StartToFollow();
            path.Follow(path.X, path.Y);
            double turned = 0;
            for (double ahead = 0; ahead < path.Length; ahead += BETWEEN)
                turned += Abs(path.CurvatureAhead(ahead)) * BETWEEN;
            return turned / TAU;
        }

        /// <summary>At the start of the final of a plane with an engine, on the course of the runway.</summary>
        private static Arrival AtTheFix(Plane plane, bool far, double height)
        {
            const double ABOUT_THE_FIX = -9000;
            var arrival = new Arrival(plane, far);
            arrival.PutAt(ABOUT_THE_FIX, 0, 0, height);
            return arrival;
        }

        /// <summary>On its way straight to the runway, from where a glide with some height to spare gets there.</summary>
        private static Arrival WithinReach(Plane plane, bool far, double height)
        {
            const double USE = 0.3;
            return At(plane, far, height, USE);
        }

        /// <summary>The same, from where a glide with this use gets there.</summary>
        private static Arrival At(Plane plane, bool far, double height, double use)
        {
            var arrival = new Arrival(plane, far);
            arrival.PutAt(-GlideTests.DistanceFor(plane, far, height, use), 0, 0, height);
            return arrival;
        }

        private static Arrival LowAndFarAway(Plane plane)
        {
            const double DISTANCE = 30000;
            const double HEIGHT   = 500;
            var arrival = new Arrival(plane, false);
            arrival.PutAt(-DISTANCE, 0, 0, HEIGHT);
            return arrival;
        }

        [PlaneFact]
        public void TooLowWithAnEngineIsNoObstacle()
        {
            var report = new ScenarioReport(_output, "too low with an engine");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Arrival arrival = LowAndFarAway(plane);
                LandingPlan? plan = arrival.PlanWithEngine();
                report.Line(plane, Describe(plan, arrival));
                report.IsTrue(plane, "no plan", plan != null);
                report.IsTrue(plane, "doesn't say that it needs thrust", plan?.Use < 0);
            }

            report.AssertAllPassed();
        }

        [PlaneFact]
        public void TooLowWithoutOneIs()
        {
            const double LEAST_MISSING = 5000;

            var report = new ScenarioReport(_output, "too low without an engine");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Arrival arrival = LowAndFarAway(plane);
                LandingPlan? plan = arrival.PlanWithoutEngine();
                report.Line(plane, $"{Describe(plan, arrival)}, {arrival.Planner.MissingDistance:F0} m short");
                report.IsTrue(plane, "has a plan", plan == null);
                report.IsTrue(plane, "doesn't say how far it is short", arrival.Planner.MissingDistance > LEAST_MISSING);
            }

            report.AssertAllPassed();
        }

        /// <summary>A plan that is a little out of reach says how much nearer the plane would have to be.</summary>
        [PlaneFact]
        public void ABarelyMissedPlanSaysHowFarItIsShort()
        {
            const double HEIGHT      = 3000;
            const double STEP_AWAY   = 100;
            const double FARTHEST    = 100000;
            const double SHORT_AT    = -0.15;
            const double MOST_OFF    = 0.25;

            var report = new ScenarioReport(_output, "barely missed");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                var arrival = new Arrival(plane, false);
                double farthestInReach = 0;
                double missingInReach = 0;
                double shortFrom = double.NaN;
                double missing = double.NaN;
                for (double away = 0.9 * GlideTests.DistanceFor(plane, false, HEIGHT, 0); away < FARTHEST; away += STEP_AWAY)
                {
                    arrival.PutAt(-away, 0, 0, HEIGHT);
                    LandingPlan? plan = arrival.PlanWithoutEngine();
                    if (plan == null)
                        break;

                    arrival.Planner.TellHowShortItIs(plan, arrival.State);
                    if (plan.Use >= 0)
                    {
                        farthestInReach = away;
                        missingInReach  = Max(missingInReach, arrival.Planner.MissingDistance);
                    }

                    if (plan.Use > SHORT_AT)
                        continue;
                    shortFrom = away;
                    missing   = arrival.Planner.MissingDistance;
                    break;
                }

                double outOfReach = shortFrom - farthestInReach;
                report.Line(plane, $"in reach from {farthestInReach:F0} m, from {shortFrom:F0} m it says {missing:F0} m short");
                report.IsTrue(plane, "is never a little short", !double.IsNaN(missing));
                report.AtMost(plane, "says it is short when it isn't", missingInReach, STEP_AWAY);
                report.AtMost(plane, "error of the distance", Abs(missing - outOfReach), MOST_OFF * outOfReach + STEP_AWAY);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The rounds of a plan are as many as the energy asks for, for planes that come from high up.  With an engine one round less
        ///     would be too few.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 12000)]
        [InlineData(false, 18000)]
        [InlineData(true, 12000)]
        public void HighUpWithAnEngineItGoesRoundManyTimes(bool far, double height)
        {
            const double LEAST_ROUNDS = 3;

            var report = new ScenarioReport(_output, $"many rounds with an engine, far {far} from {height} m");
            int most = 0;
            foreach (Plane plane in PlanesThatTurnTightly(far))
            {
                Arrival arrival = AtTheFix(plane, far, height);
                LandingPlan? plan = arrival.PlanWithEngine();
                report.Line(plane, Describe(plan, arrival));
                report.IsTrue(plane, "no plan", plan != null);
                if (plan == null)
                    continue;

                most = Max(most, (int)plan.Path.Rounds);
                report.AtMost(plane, "use", plan.Use, MOST_USE_WITH_AN_ENGINE);
                CheckThatNoRoundIsTooMany(report, plane, arrival, plan);
                report.AtMost(plane, "length of the search", arrival.SearchTime, LONGEST_SEARCH);
            }

            report.AssertAllPassed();
            Assert.True(most >= LEAST_ROUNDS, $"at most {most} rounds");
        }

        /// <summary>
        ///     High up the others need so much room for one round that it uses up all their height.  With FAR only the glider turns tightly
        ///     enough, and only a light one: it flies so near to its stall speed that the autopilot allows it a small bank.
        /// </summary>
        private static IEnumerable<Plane> PlanesThatTurnTightly(bool far)
        {
            const double LIGHT = 0.7;

            Plane glider = Fleet.Glider();
            glider.FullThrust = 5;
            if (far)
                glider.Mass *= LIGHT;
            return far ? new[] { glider } : new[] { glider, Fleet.Prop(), Fleet.Fighter(), Fleet.WheelHeavy() };
        }

        [PlaneTheory]
        [InlineData(false, 18000)]
        [InlineData(true, 18000)]
        public void HighUpWithoutOneItGoesRoundManyTimes(bool far, double height)
        {
            const double LEAST_ROUNDS = 3;
            const double LEAST_USE    = 0.1;
            const double MOST_USE     = 1.1;

            var report = new ScenarioReport(_output, $"many rounds without an engine, far {far} from {height} m");
            int most = 0;
            foreach (Plane plane in PlanesThatTurnTightly(far))
            {
                Arrival arrival = AtTheFix(plane, far, height);
                LandingPlan? plan = arrival.PlanWithoutEngine();
                report.Line(plane, Describe(plan, arrival));
                report.IsTrue(plane, "no plan", plan != null);
                if (plan == null)
                    continue;

                most = Max(most, (int)plan.Path.Rounds);
                report.IsTrue(plane, "has an engine", !plan.HasEngine);
                report.IsTrue(plane, $"use {plan.Use}", plan.Use > LEAST_USE && plan.Use < MOST_USE);
                report.AtMost(plane, "length of the search", arrival.SearchTime, LONGEST_SEARCH);
            }

            report.AssertAllPassed();
            Assert.True(most >= LEAST_ROUNDS, $"at most {most} rounds");
        }

        /// <summary>In level flight, at the best speed from that of an approach to the present one [kN].</summary>
        private static double LeastDrag(Arrival arrival)
        {
            const double APPROACH = 1.3;
            const int    SPEEDS   = 200;

            PlaneState state = arrival.State;
            double approach = APPROACH * arrival.Table.StallSpeed(state.Height);
            double present = arrival.Table.EquivalentSpeed(state.Height, state.Velocity.magnitude);
            double least = double.PositiveInfinity;
            for (int i = 0; i <= SPEEDS; i++)
            {
                double speed = Lerp(approach, present, (double)i / SPEEDS);
                least = Min(least, arrival.Table.DragOverWeight(state.Height, speed, 1));
            }

            return least * state.Mass * state.Gravity;
        }

        private static double LeastDragWithGear(Arrival arrival) => (1 + TouchdownPredictor.GEAR_DRAG) * LeastDrag(arrival);

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void AWeakEngineCountsAsNone(bool far)
        {
            const double TOO_LITTLE = 0.98;
            const double ENOUGH     = 1.02;

            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                foreach (double overGlideSpeed in new[] { 0.8, 1, 1.5 })
                {
                    Arrival arrival = AtTheFix(plane, far, 3000);
                    arrival.State.Velocity *= overGlideSpeed;
                    arrival.State.FullThrust = TOO_LITTLE * LeastDragWithGear(arrival);
                    Assert.False(LandingPlanner.HasEnoughEngine(arrival.State, arrival.Table), $"{plane.Name}, too little");
                    arrival.State.FullThrust = ENOUGH * LeastDragWithGear(arrival);
                    Assert.True(LandingPlanner.HasEnoughEngine(arrival.State, arrival.Table), $"{plane.Name}, enough");
                }
            }
        }

        /// <summary>
        ///     With a quarter of their thrust these planes sink on the way to the runway, so a plan must not count on it.  They get a glide.
        /// </summary>
        [PlaneFact]
        public void AQuarterOfTheThrustIsTooLittleForSomePlanes()
        {
            const double LEFT     = 0.25;
            const double MOST_USE = 1.1;

            var report = new ScenarioReport(_output, "a quarter of the thrust");
            foreach (Plane plane in new[] { Fleet.Tailless(), Fleet.WeakControls() })
            {
                foreach (double height in new[] { 8000.0, 12000 })
                {
                    Arrival arrival = WithinReach(plane, true, height);
                    arrival.State.FullThrust *= LEFT;
                    double overDrag = arrival.State.FullThrust / LeastDrag(arrival);
                    bool hasEnough = LandingPlanner.HasEnoughEngine(arrival.State, arrival.Table);
                    LandingPlan? plan = arrival.PlanWithoutEngine();
                    report.Line(plane, $"{height,5:F0} m, {overDrag:F2} of the least drag, {Describe(plan, arrival)}");
                    report.IsTrue(plane, $"counts on the engine at {height:F0} m", !hasEnough);
                    report.IsTrue(plane, $"no glide from {height:F0} m", plan != null && !plan.HasEngine && plan.Use < MOST_USE);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     A propeller has less thrust the faster the plane flies, and the full thrust that is known is that at the present speed.  So
        ///     the answer is right near the speed of the approach, and a plane that is faster than that seems to have too little.
        /// </summary>
        /// <param name="height">[m]</param>
        /// <param name="overBest">The speed over that of the best glide.</param>
        /// <param name="hasEnough"></param>
        [PlaneTheory]
        [InlineData(100, 0.8, true)]
        [InlineData(100, 1, false)]
        [InlineData(100, 2, false)]
        [InlineData(4000, 0.8, false)]
        public void APropellerIsJudgedNearTheSpeedOfTheApproach(double height, double overBest, bool hasEnough)
        {
            Plane plane = Fleet.Prop();
            Arrival arrival = AtTheFix(plane, false, height);
            double speed = overBest * arrival.Table.TrueSpeed(height, arrival.Table.BestSpeed(height));
            arrival.State.Velocity   = speed * arrival.State.Velocity.normalized;
            arrival.State.FullThrust = Min(plane.FullThrust, plane.PropellerPower / speed);
            _output.WriteLine($"{speed:F0} m/s: {arrival.State.FullThrust:F1} kN, the least drag is {LeastDrag(arrival):F1} kN");
            Assert.Equal(hasEnough, LandingPlanner.HasEnoughEngine(arrival.State, arrival.Table));
        }

        /// <summary>
        ///     Most of the thrust is lost on the way: the plan that counts on it is given up, and the plane glides.  Where a glide doesn't
        ///     get to the runway there is no plan.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnEngineThatGotTooWeakMeansAGlide(bool far)
        {
            const double LEFT    = 0.8;
            const double HEIGHT  = 4000;
            const double TOO_LOW = 400;

            var report = new ScenarioReport(_output, $"too weak, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                // with FAR some planes lose so little on purpose that they would be too high from where they have height to spare
                Arrival arrival = At(plane, far, HEIGHT, 0);
                LandingPlan? withEngine = arrival.PlanWithEngine();
                report.IsTrue(plane, "no plan with the engine", withEngine != null && withEngine.HasEngine);

                arrival.State.FullThrust = LEFT * LeastDrag(arrival);
                Assert.False(LandingPlanner.HasEnoughEngine(arrival.State, arrival.Table));
                LandingPlan? glide = arrival.PlanWithoutEngine(withEngine);
                report.Line(plane, Describe(glide, arrival));
                report.IsTrue(plane, "no glide", glide != null && !glide.HasEngine && glide.Use > 0);

                arrival.PutAt(-20000, 0, 0, TOO_LOW);
                report.IsTrue(plane, "counts on the engine", arrival.PlanWithoutEngine(withEngine) == null);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     A search for the other engine state, and one for another touchdown speed, have their own speeds and their own end.  The plan
        ///     that is flown meanwhile needs the same as before.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void ASearchChangesNothingInThePresentPlan(bool far)
        {
            const double FASTER = 1.2;

            var report = new ScenarioReport(_output, $"the present plan during a search, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Arrival arrival = WithinReach(plane, far, 4000);
                LandingPlan? plan = arrival.PlanWithEngine();
                Assert.NotNull(plan);
                arrival.Planner.LookAgain(arrival.State, plan!);
                double before = plan!.Use;

                arrival.StartWithoutEngine();
                arrival.Planner.LookAgain(arrival.State, plan);
                report.Line(plane, $"use {before:F3}, {plan.Use:F3} during a search for a glide");
                report.IsTrue(plane, "another use during a search for a glide", plan.Use == before);

                arrival.Planner.Start(arrival.State, true, Deg2Rad(GLIDE_ANGLE), FASTER * arrival.TouchdownSpeed(1.2));
                arrival.Planner.LookAgain(arrival.State, plan);
                report.IsTrue(plane, "another use during a search for a faster touchdown", plan.Use == before);
            }

            report.AssertAllPassed();
        }

        /// <summary>With another mass, bank and loss the plan of a glide ends as a new one would, on the same path.</summary>
        [PlaneFact]
        public void APlanWithANewEndIsLikeANewPlan()
        {
            const double HEIGHT  = 5000;
            const double LIGHTER = 0.8;

            Plane plane = Fleet.AirlinerWithFlaps();
            Arrival arrival = WithinReach(plane, false, HEIGHT);
            LandingPlan? plan = arrival.PlanWithoutEngine();
            Assert.NotNull(plan);
            GlidePath path = plan!.Path;
            double speedBefore = plan.Final.EndSpeed;

            int prepared = arrival.Table.TimesPrepared;
            arrival.Table.Prepare(LIGHTER * plane.Mass, PlaneSimulator.GRAVITY);
            Assert.Equal(prepared + 1, arrival.Table.TimesPrepared);
            arrival.State.Mass           = LIGHTER * plane.Mass;
            arrival.Planner.LargestBank  = Deg2Rad(30);
            arrival.Planner.MeasuredLoss = 1.1;
            double touchdown = arrival.TouchdownSpeed(1.3);
            arrival.Planner.RenewTheEnd(plan, touchdown);
            arrival.Planner.LookAgain(arrival.State, plan);
            Assert.Same(path, plan.Path);
            Assert.True(plan.Final.EndSpeed < speedBefore);

            LandingPlan? another = arrival.PlanWithoutEngine();
            Assert.NotNull(another);
            Assert.NotSame(another!.Energy, plan.Energy);
            Assert.Equal(another.Final.EndSpeed, plan.Final.EndSpeed);
            Assert.Equal(another.Final.EndHeight, plan.Final.EndHeight);
            Assert.Equal(another.Energy.GlideSpeed(1000), plan.Energy.GlideSpeed(1000));
            Assert.Equal(another.Energy.Loss(1000, 1e-4, 0.5), plan.Energy.Loss(1000, 1e-4, 0.5));
            Assert.Equal(another.Energy.TurnRadius(1000), plan.Energy.TurnRadius(1000));
        }

        /// <summary>The end of a glide can be asked for before any search, and with another one the plan that is flown stays as it is.</summary>
        [PlaneFact]
        public void TheEndIsKnownWithoutASearch()
        {
            Arrival arrival = WithinReach(Fleet.Airliner(), false, 5000);
            FinalShape end = arrival.Planner.EndWithoutEngine(arrival.TouchdownSpeed(1.3));
            Assert.False(arrival.Planner.IsTooSteep);
            Assert.False(arrival.Planner.IsSearching);
            Assert.Equal(end.EndSpeed, arrival.Planner.Energy.GlideSpeed(end.EndHeight), 9);

            LandingPlan? plan = arrival.PlanWithoutEngine();
            Assert.Equal(end.EndSpeed, plan!.Final.EndSpeed);
            arrival.Planner.EndWithoutEngine(arrival.TouchdownSpeed(1.6));
            Assert.Equal(end.EndSpeed, plan.Energy.GlideSpeed(end.EndHeight), 9);
        }

        [PlaneFact]
        public void ASearchCanBeStopped()
        {
            Arrival arrival = WithinReach(Fleet.Airliner(), false, 5000);
            arrival.StartWithEngine();
            Assert.True(arrival.Planner.IsSearching);
            arrival.Planner.StopSearch();
            Assert.False(arrival.Planner.IsSearching);
            Assert.Null(arrival.Planner.Continue(arrival.State, null));
        }

        /// <summary>The places ahead on the path follow each other, and on the ground they are where the map says.</summary>
        [PlaneFact]
        public void ThePathCanBeSeenAhead()
        {
            const double BETWEEN = 20;

            Arrival arrival = AtTheFix(Fleet.Fighter(), false, 6000);
            LandingPlan? plan = arrival.PlanWithEngine();
            GlidePath path = plan!.Path;
            arrival.Planner.LookAgain(arrival.State, plan);
            Assert.True(path.PlaceAhead(0, out MapPoint before));
            MapPoint plane = RunwayMap.PlaceOf(arrival.State, arrival.Runway);
            Assert.Equal(plane.X, before.X, 1);
            Assert.Equal(plane.Y, before.Y + path.CrossTrack, 1);
            Assert.Equal(path.CourseHere, before.Course, 9);
            for (double ahead = BETWEEN; ahead < path.DistanceToGo; ahead += BETWEEN)
            {
                Assert.True(path.PlaceAhead(ahead, out MapPoint here));
                double flown = Sqrt((here.X - before.X) * (here.X - before.X) + (here.Y - before.Y) * (here.Y - before.Y));
                double course = Atan2(here.Y - before.Y, here.X - before.X);
                double halfway = before.Course + 0.5 * ClampPi(here.Course - before.Course);
                Assert.True(Abs(flown - BETWEEN) < 0.1, $"{flown:F2} m from {ahead:F0} m ahead");
                Assert.True(Abs(ClampPi(course - halfway)) < 0.01, $"course {course:F3}, not {halfway:F3}");

                arrival.State.Place = RunwayMap.PlaceAt(here, arrival.Runway, _world.Radius);
                MapPoint again = RunwayMap.PlaceOf(arrival.State, arrival.Runway);
                Assert.Equal(here.X, again.X, 3);
                Assert.Equal(here.Y, again.Y, 3);
                before = here;
            }

            Assert.False(path.PlaceAhead(path.DistanceToGo + 1, out _));
        }

        /// <summary>
        ///     Before the final the autopilot keeps the speed a tenth over 1.2 times the stall speed of the turn.  The turns are planned with
        ///     three quarters of the bank that leaves.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheLastTurnsFitTheBankThatTheAutopilotAllows(bool far)
        {
            var report = new ScenarioReport(_output, $"the last turns with an engine, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Arrival arrival = WithinReach(plane, far, 3000);
                LandingPlan? plan = arrival.PlanWithEngine();
                Assert.NotNull(plan);

                double height = plan!.Final.EndHeight;
                double equivalentSpeed = 1.1 * plan.Final.ApproachSpeed;
                Assert.Equal(equivalentSpeed, plan.Energy.GlideSpeed(height), 9);

                double speed = arrival.Table.TrueSpeed(height, equivalentSpeed);
                double overSafeSpeed = equivalentSpeed / (1.1 * 1.2 * arrival.Table.StallSpeed(height));
                double allowed = Max(SafeAcos(1 / Max(overSafeSpeed * overSafeSpeed, 1)), Deg2Rad(15));
                double bank = Atan2(speed * speed, PlaneSimulator.GRAVITY * plan.Energy.TurnRadius(height, speed));
                report.Line(plane, $"allowed {Rad2Deg(allowed):F1}, planned {Rad2Deg(bank):F1} degrees");
                report.AtMost(plane, "bank over that", bank / (0.75 * allowed), 1 + 1e-9);
            }

            report.AssertAllPassed();
        }

        /// <summary>For a plane that is at the start of the final and can't fly it yet, with an engine and without one.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnotherRoundBeginsAndEndsAtTheStartOfTheFinal(bool hasEngine)
        {
            const double RADIUS = 2500;

            Arrival arrival = AtTheFix(Fleet.Fighter(), false, 5000);
            LandingPlan? plan = hasEngine ? arrival.PlanWithEngine() : arrival.PlanWithoutEngine();
            Assert.NotNull(plan);

            LandingPlan round = arrival.Planner.RoundBeforeTheFinal(plan!, RADIUS);
            double startOfFinal = plan!.Final.EndAlong - plan.Path.FinalLength;
            Assert.Equal(startOfFinal, round.Path.X, 3);
            Assert.Equal(0, round.Path.Y, 3);
            Assert.Equal(1, round.Path.Rounds, 9);
            Assert.Equal(plan.Path.FinalLength, round.Path.FinalLength);
            Assert.Equal(plan.Path.FinalLength + TAU * RADIUS, round.Path.Length, 3);
            Assert.Equal(plan.HeightAt(startOfFinal), round.HeightAt(startOfFinal));

            arrival.PutAt(startOfFinal, 0, 0, plan.HeightAt(startOfFinal) + 500);
            arrival.Planner.LookAgain(arrival.State, round);
            Assert.Equal(round.Path.Length, round.Path.DistanceToGo, 0);
            Assert.True(round.Path.IsOnTheCircle);
        }

        /// <summary>
        ///     From high up over the fix and across the line of the runway a plane without an engine gets a glide that it can fly, or
        ///     hears that it is too high: every way is too short for it, or needs a round that is too long.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TooHighForEveryWayIsNoPlan(bool far)
        {
            const double MOST_USE = 1.1;
            const double ACROSS   = PI / 3;

            var report = new ScenarioReport(_output, $"too high for every glide, far {far}");
            int timesTooHigh = 0;
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                foreach (double height in new[] { 6000.0, 9000, 12000, 15000, 18000 })
                {
                    Arrival arrival = AtTheFix(plane, far, height);
                    arrival.PutAt(arrival.Runway.Along(arrival.State.Place), 0, ACROSS, height);
                    LandingPlan? plan = arrival.PlanWithoutEngine();
                    LandingPlanner planner = arrival.Planner;
                    report.Line(plane, $"from {height:F0} m: {Describe(plan, arrival)}, too high {planner.IsTooHigh}, {planner.MissingDistance:F0} m short");
                    if (plan != null)
                    {
                        report.IsTrue(plane, $"doesn't say how it ends from {height:F0} m", plan.EndsTooHigh == plan.Use > MOST_USE);
                        report.IsTrue(plane, $"the planner says something else from {height:F0} m", planner.IsTooHigh == plan.EndsTooHigh);
                        continue;
                    }

                    report.IsTrue(plane, $"isn't too high from {height:F0} m", planner.IsTooHigh);
                    report.IsTrue(plane, $"is short from {height:F0} m", planner.MissingDistance == 0);
                    timesTooHigh++;
                }
            }

            report.AssertAllPassed();
            Assert.True(timesTooHigh > 0);
        }

        /// <summary>
        ///     Without an engine a plane on the line of the runway that is too high for it and too low for a round goes straight in, and
        ///     the plan says that it ends too high.  That holds until it is too near for the shortest usual final too.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TooHighOnTheLineItGoesStraightIn(bool far)
        {
            const double MOST_FARTHER = 1.02;

            var report = new ScenarioReport(_output, $"too high on the line, far {far}");
            int timesTooHigh = 0;
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                CheckTheWay(18000, 5000);
                CheckTheWay(9000, 6000);
                CheckTheWay(9000, 12000);
                CheckTheWay(5400, 850);
                CheckTheWay(4000, 650);

                void CheckTheWay(double distance, double height)
                {
                    var arrival = new Arrival(plane, far);
                    arrival.PutAt(-distance, 0, 0, height);
                    LandingPlan? plan = arrival.PlanWithoutEngine();
                    string start = $"{distance:F0} m before the runway at {height:F0} m";
                    report.Line(plane, $"{start}: {Describe(plan, arrival)}, too high {arrival.Planner.IsTooHigh}");
                    if (plan == null)
                    {
                        // some planes glide too steeply to get there from so low
                        report.IsTrue(plane, $"too high and no plan {start}", !arrival.Planner.IsTooHigh);
                        return;
                    }

                    report.IsTrue(plane, $"doesn't say how it ends {start}", plan.EndsTooHigh == arrival.Planner.IsTooHigh);
                    if (!plan.EndsTooHigh)
                        return;

                    timesTooHigh++;
                    double toTheEnd = plan.Final.EndAlong + distance;
                    report.AtMost(plane, $"way {start}", plan.Path.Length / toTheEnd, MOST_FARTHER);

                    // the next search finds nothing better, and the plan stays the same one
                    arrival.StartWithoutEngine();
                    report.IsTrue(plane, $"another plan {start}", arrival.Search(plan) == plan);
                }
            }

            report.AssertAllPassed();
            Assert.True(timesTooHigh > 0);
        }

        /// <summary>
        ///     Without an engine a plane that gets too high on its way round to the final, or is already when it looks for a way, has a plan
        ///     all the same.  On any other way it would end beside the runway.
        /// </summary>
        [PlaneFact]
        public void TooHighBesideTheLineItStillHasAPath()
        {
            const double HEIGHT   = 3000;
            const double HIGHER   = 50;
            const double TOO_HIGH = 1.2;
            const double AHEAD    = -9000;
            const double ASIDE    = 3000;
            const double COURSE   = -PI / 2;

            var report = new ScenarioReport(_output, "too high beside the line");
            int timesTooHigh = 0;
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                var arrival = new Arrival(plane, false);
                arrival.PutAt(AHEAD, ASIDE, COURSE, HEIGHT);
                LandingPlan? present = arrival.PlanWithoutEngine();
                if (present == null)
                {
                    report.Line(plane, "has no way round from this start");
                    continue;
                }

                double height = HEIGHT;
                while (present.Use < TOO_HIGH)
                {
                    height += HIGHER;
                    arrival.PutAt(AHEAD, ASIDE, COURSE, height);
                    arrival.Planner.LookAgain(arrival.State, present);
                }

                arrival.StartWithoutEngine();
                LandingPlan? next = arrival.Search(present);
                report.Line(plane, $"from {height:F0} m: use {present.Use:F2}, then {Describe(next, arrival)}");
                report.IsTrue(plane, "gives up its path", next != null);
                report.IsTrue(plane, "doesn't say how it ends", next == null || arrival.Planner.IsTooHigh == next.EndsTooHigh);

                LandingPlan? first = arrival.PlanWithoutEngine();
                report.IsTrue(plane, "has no first plan", first != null);
                if (first != null && first.EndsTooHigh)
                    timesTooHigh++;
            }

            report.AssertAllPassed();
            Assert.True(timesTooHigh > 0);
        }

        /// <summary>Over the runway with height to spare the plane isn't short, whatever its course.  Low down and far behind it, it isn't too high.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void OverTheRunwayAPlaneIsNeverShort(bool far)
        {
            var report = new ScenarioReport(_output, $"over the runway, far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                var arrival = new Arrival(plane, far);
                foreach (double course in new[] { 0, PI / 2, PI })
                {
                    arrival.PutAt(500, 0, course, 2000);
                    LandingPlan? plan = arrival.PlanWithoutEngine();
                    report.Line(plane, $"course {course:F1}: {Describe(plan, arrival)}, {arrival.Planner.MissingDistance:F0} m short");
                    report.IsTrue(plane, $"is short at a course of {course:F1}", plan != null || arrival.Planner.IsTooHigh);
                }

                arrival.PutAt(20000, 0, 0, 500);
                Assert.Null(arrival.PlanWithoutEngine());
                report.IsTrue(plane, "is too high far behind the runway", !arrival.Planner.IsTooHigh);
            }

            report.AssertAllPassed();
        }

        /// <summary>The engine works again on the last turn or on the final of a glide that gets there: the plane goes on with it.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void AGlideNearItsEndIsKeptWhenTheEngineComesBack(bool isOnTheFinal)
        {
            foreach (Plane plane in new[] { Fleet.Airliner(), Fleet.Fighter(), Fleet.WeakControls() })
            {
                Arrival arrival = WithinReach(plane, false, 4000);
                LandingPlan? glide = arrival.PlanWithoutEngine();
                Assert.NotNull(glide);
                Assert.False(LandingPlanner.IsSettled(glide!, arrival.State));

                double toTheEnd = glide!.Path.FinalLength * (isOnTheFinal ? 0.7 : 1.05);
                double along = glide.Final.EndAlong - toTheEnd;
                double energy = glide.Path.EnergyNeeded(glide.Energy, 0.3, toTheEnd);
                arrival.PutAt(along, 0, 0, glide.Energy.HeightOf(energy, 0, 1000));
                LandingPlan? plan = arrival.PlanWithEngine(present: glide);
                _output.WriteLine($"{plane.Name}: use {glide.Use:F2}, {glide.Path.DistanceToGo:F0} m to go");
                Assert.True(LandingPlanner.IsSettled(glide, arrival.State));
                Assert.Same(glide, plan);

                // too low for it the engine is needed
                arrival.PutAt(along, 0, 0, glide.Final.EndHeight + 5);
                Assert.True(arrival.PlanWithEngine(present: glide)!.HasEngine);
            }
        }

        /// <summary>The engine works again: the plane needs no glide any more, and takes the shortest way.</summary>
        [PlaneFact]
        public void AnEngineThatComesBackIsUsed()
        {
            Arrival arrival = WithinReach(Fleet.Airliner(), false, 4000);
            LandingPlan? glide = arrival.PlanWithoutEngine();
            Assert.NotNull(glide);
            LandingPlan? plan = arrival.PlanWithEngine(present: glide);
            Assert.NotNull(plan);
            Assert.True(plan!.HasEngine);
        }

        /// <summary>
        ///     The search begins where the plane is far too high for its present plan, and the plane loses that height while it goes on.
        ///     From there the longer path that is found would be the better one.  From where the plane is now the present one is.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void ComparesBothPlansFromThePresentPlace(bool hasEngine)
        {
            const double HEIGHT   = 4000;
            const double HIGHER   = 100;
            const double TOO_HIGH = 1.5;
            const double FLOWN    = 500;
            const double LOST     = 150;

            foreach (Plane plane in new[] { Fleet.Airliner(), Fleet.Fighter(), Fleet.WeakControls() })
            {
                Arrival arrival = WithinReach(plane, false, HEIGHT);
                double start = arrival.Runway.Along(arrival.State.Place);
                LandingPlan? present = hasEngine ? arrival.PlanWithEngine() : arrival.PlanWithoutEngine();
                Assert.NotNull(present);

                double height = HEIGHT;
                while (present!.Use < TOO_HIGH)
                {
                    height += HIGHER;
                    arrival.PutAt(start, 0, 0, height);
                    arrival.Planner.LookAgain(arrival.State, present);
                }

                double before = present.Use;
                if (hasEngine)
                    arrival.StartWithEngine();
                else
                    arrival.StartWithoutEngine();
                arrival.PutAt(start + FLOWN, 0, 0, HEIGHT - LOST);
                LandingPlan? kept = arrival.Search(present);
                _output.WriteLine($"{plane.Name}: use {before:F2} from {height:F0} m, {present.Use:F2} after");
                Assert.Same(present, kept);
                Assert.True(present.Use < before, "the present plan isn't looked at again");
            }
        }

        [PlaneTheory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(5)]
        public void TheFinalHasThePlayersSlope(double degrees)
        {
            const double FARTHEST_FROM_THE_AIM = 150;
            const double ALONG_THE_SLOPE       = 1000;

            var report = new ScenarioReport(_output, $"slope {degrees}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Arrival arrival = AtTheFix(plane, false, 3000);
                LandingPlan? plan = arrival.PlanWithEngine(degrees);
                report.Line(plane, Describe(plan, arrival));
                Assert.NotNull(plan);

                double end = plan!.Final.EndAlong;
                double rise = plan.HeightAt(end - ALONG_THE_SLOPE) - plan.HeightAt(end);
                double startOfFinal = end - plan.Path.FinalLength;
                Assert.Equal(degrees, Rad2Deg(Atan2(rise, ALONG_THE_SLOPE)), 6);
                Assert.Equal(plan.Final.EndHeight + FinalWithEngine.JOINING_HEIGHT, plan.HeightAt(startOfFinal), 6);

                // the path itself counts with the same height at least
                double height = plan.HeightAt(end - ALONG_THE_SLOPE);
                GlideEnergy energy = plan.Energy;
                double needed = plan.Path.EnergyNeeded(energy, 0, ALONG_THE_SLOPE);
                Assert.Equal(energy.Of(height, energy.TrueGlideSpeed(height)), needed, 6);

                report.AtMost(plane, "from the aim", Abs(plan.Touchdown.Along - arrival.Planner.Aim), FARTHEST_FROM_THE_AIM);
                report.IsTrue(plane, "isn't reliable", plan.Touchdown.IsReliable);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The slope of the final without an engine follows from the energy.  The plan predicts its touchdown: see
        ///     <see cref="TouchdownPrediction.IsReliable" /> for planes with little drag.
        /// </summary>
        [PlaneFact]
        public void TheFinalOfAGlideFollowsFromTheEnergy()
        {
            const double FARTHEST_FROM_THE_AIM = 400;

            var report = new ScenarioReport(_output, "final of a glide");
            foreach (Plane plane in new[] { Fleet.Fighter(), Fleet.Orbiter(), Fleet.WeakControls(), Fleet.Airliner() })
            {
                Arrival arrival = AtTheFix(plane, false, 5000);
                LandingPlan? plan = arrival.PlanWithoutEngine();
                report.Line(plane, $"slope {Rad2Deg(plan?.Final.Slope ?? 0):F1} {Describe(plan, arrival)}");
                Assert.NotNull(plan);

                double startOfFinal = plan!.Final.EndAlong - plan.Path.FinalLength;
                GlideEnergy energy = plan.Energy;
                double height = plan.HeightAt(startOfFinal);
                double needed = plan.Path.EnergyNeeded(energy, 0, plan.Path.FinalLength);
                double most = plan.Path.EnergyNeeded(energy, 1, plan.Path.FinalLength);
                double planned = energy.Of(height, energy.TrueGlideSpeed(height));
                report.IsTrue(plane, $"energy {planned:F0} not in {needed:F0} to {most:F0}", planned > needed - 1 && planned < most + 1);
                report.AtMost(plane, "from the aim", Abs(plan.Touchdown.Along - arrival.Planner.Aim), FARTHEST_FROM_THE_AIM);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     <see cref="GlideEnergy.EnergyFor" /> is <see cref="GlideEnergy.Fit" /> the other way round, also for a plane that has more
        ///     than it can lose.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheEnergyForAUseFitsThatUse(bool hasAirbrakes)
        {
            const double MOST_USE = 2;
            const double STEP_USE = 0.1;
            const double SAME     = 1e-6;

            Plane plane = Fleet.Orbiter();
            if (!hasAirbrakes)
                plane.AirbrakeArea = 0;
            Arrival arrival = AtTheFix(plane, false, 5000);
            LandingPlan? plan = arrival.PlanWithoutEngine();
            Assert.NotNull(plan);
            Assert.Equal(hasAirbrakes, arrival.Table.HasAirbrakes);

            var report = new ScenarioReport(_output, $"energy for a use, airbrakes {hasAirbrakes}");
            GlideEnergy energy = plan!.Energy;
            foreach (double distance in new[] { plan.Path.FinalLength, plan.Path.Length })
            {
                for (double use = 0; use < MOST_USE + 0.5 * STEP_USE; use += STEP_USE)
                {
                    double has = energy.EnergyFor(plan.Path, use, distance);
                    double fits = energy.Fit(plan.Path, has, distance);
                    report.AtMost(plane, $"use {use:F1} at {distance:F0} m gives {fits:F2}, error", Abs(fits - use), SAME);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>The same as <see cref="GlideTests.U11_PlansInManySteps" /> for both plans, from near and far, high and low.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U11_PlansInManyStepsWithAnEngine(bool far)
        {
            var report = new ScenarioReport(_output, $"U11 with an engine, far {far}");
            foreach (double height in new[] { 700.0, 5000, 9000, 15000 })
            {
                foreach (double distance in new[] { 1000.0, 5000, 20000, 80000 })
                {
                    foreach (Plane plane in ScenarioReport.LandingPlanes(far))
                    {
                        var arrival = new Arrival(plane, far);
                        arrival.PutAt(distance * Cos(2), distance * Sin(2), 4, height);
                        LandingPlan? plan = arrival.PlanWithEngine();
                        report.Line(plane, $"h {height,5:F0} d {distance / 1000,3:F0} km: {Describe(plan, arrival)}");
                        report.IsTrue(plane, "no plan", plan != null);
                        report.AtMost(plane, "length of the search", arrival.SearchTime, LONGEST_SEARCH);
                        report.AtMost(plane, "use", plan?.Use ?? 0, MOST_USE_WITH_AN_ENGINE);
                    }
                }
            }

            report.AssertAllPassed();
        }

        [PlaneFact]
        public void FollowingAPlanMakesNoGarbage()
        {
            Arrival arrival = AtTheFix(Fleet.Fighter(), false, 6000);
            LandingPlan? plan = arrival.PlanWithEngine();
            Assert.NotNull(plan);

            AssertionExtensions.ShouldNotAllocate(() =>
            {
                arrival.Planner.Continue(arrival.State, plan);
                arrival.Planner.LookAgain(arrival.State, plan!);
                LandingPlanner.HasEnoughEngine(arrival.State, arrival.Table);
            });
        }
    }
}
