/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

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
    /// <summary>What is predicted on the final, against the landing that follows.</summary>
    [ParallelTestMethods]
    public class TouchdownPredictorTests
    {
        /// <summary>Of the lowest wheel over the start of the runway when the landing is predicted [m].</summary>
        private const double HEIGHT_OF_PREDICTION = 150;

        /// <summary>How far the prediction of the touchdown may be from the place [m], and from the speed as a share of it.</summary>
        private const double FARTHEST_OFF      = 150;
        private const double LARGEST_SPEED_OFF = 0.07;

        /// <summary>
        ///     The same without an engine.  The lift comes late in the pull-out, so the plane floats about a second longer than
        ///     predicted, and loses more speed.
        /// </summary>
        private const double FARTHEST_OFF_IN_A_GLIDE      = 175;
        private const double LARGEST_SPEED_OFF_IN_A_GLIDE = 0.09;

        /// <summary>[m]</summary>
        private const double FARTHEST_STOP_OFF = 250;

        /// <summary>
        ///     After a faster touchdown the plane rolls so far that a small error of its deceleration makes a large one of the predicted
        ///     place [m/s].
        /// </summary>
        private const double FAST_TOUCHDOWN              = 120;
        private const double FARTHEST_STOP_OFF_WHEN_FAST = 600;

        /// <summary>A plane that touches down like that hasn't stalled [m/s].</summary>
        private const double HARDEST_SINK = 3;

        /// <summary>Of the landings without an engine, two for each plane.  Those with little drag come in fast.</summary>
        private const int MOST_NOT_RELIABLE          = 5;
        private const int MOST_NOT_RELIABLE_WITH_FAR = 11;

        /// <summary>Long enough to stop with the brakes pressed a little [m].</summary>
        private const double RUNWAY_LENGTH     = 2500;
        private const double FAR_RUNWAY_LENGTH = 4000;

        /// <summary>A plane touches down slower on a shorter runway, so the length that is just enough takes a few attempts.</summary>
        private const int MOST_RUNWAYS = 4;

        private readonly ITestOutputHelper _output;

        public TouchdownPredictorTests(ITestOutputHelper output) => _output = output;

        /// <summary>A landing as it was predicted and as it was flown.</summary>
        private struct Comparison
        {
            public TouchdownPrediction Predicted;
            public double              RunwayLength, Aim, Along, Speed, Sink, StopsAt;

            /// <summary>
            ///     With its margin it hardly fits on the runway, so it has to brake as hard as it can.  With more room it brakes gently, and
            ///     stops later.
            /// </summary>
            public bool NeedsTheWholeRunway => !Predicted.StopsOn(0.9 * RunwayLength);
        }

        private static FinalState StateOf(PlaneSimulator simulator, Runway runway) => new FinalState
        {
            Along            = runway.Along(simulator.Place),
            Height           = simulator.Height,
            Speed            = simulator.Velocity.magnitude,
            Sink             = simulator.Velocity.z,
            AirbrakePosition = simulator.Airbrake
        };

        /// <summary>Of the lowest wheel over the start of the runway [m].</summary>
        private static double HeightOverTheRunway(PlaneSimulator simulator, Runway runway) =>
            simulator.Height - runway.StartHeight - simulator.Wheels!.Shape.StandingHeight;

        /// <summary>A runway on which the plane has to brake as hard as it can, since that is what is predicted [m].</summary>
        private static double LengthThatIsJustEnough(in Comparison usual)
        {
            const double AIM_SHARE    = 0.15;
            const double NEAREST_AIM  = 100;
            const double FARTHEST_AIM = 400;

            // a shorter runway has a nearer aim
            double pastTheAim = usual.Predicted.StopsAt - usual.Aim;
            double newAim = Clamp(AIM_SHARE / (1 - AIM_SHARE) * pastTheAim, NEAREST_AIM, FARTHEST_AIM);
            return newAim + pastTheAim;
        }

        /// <summary>With the prediction that the landing itself makes, for its gates.</summary>
        private static Comparison LandWithTheEngine(ScenarioReport report, Plane plane, bool far, double runwayLength)
        {
            // from 150 m on it may use more of the elevator for a short runway, and only then finds how slowly it can fly
            const double BELOW_THE_CHANGE = 140;

            Runway runway = LandingTests.MakeRunway(far, itsLength: runwayLength);
            LandingTests.Landing landing = LandingTests.OnFinal(plane, far, runway);
            TouchdownPrediction? prediction = null;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                bool isLowEnough = HeightOverTheRunway(simulator, runway) < BELOW_THE_CHANGE;
                if (prediction == null && now.Procedure.Phase == LandingPhase.FINAL && isLowEnough)
                    prediction = now.Procedure.PredictFromHere(now.Flight.Adapter.ReadState(), now.Flight.Autopilot);
            });

            return new Comparison
            {
                Predicted    = prediction!.Value,
                RunwayLength = runwayLength,
                Aim          = landing.Procedure.Aim,
                Along        = landing.Along + landing.Procedure.Aim,
                Speed        = landing.TouchdownSpeed,
                Sink         = landing.Sink,
                StopsAt      = runway.Along(landing.Flight.Simulator.Place)
            };
        }

        /// <param name="report"></param>
        /// <param name="plane"></param>
        /// <param name="far"></param>
        /// <param name="runwayLength">[m]</param>
        /// <param name="use">Of what it can lose on purpose, from where it starts.</param>
        private static Comparison LandWithoutAnEngine(ScenarioReport report, Plane plane, bool far, double runwayLength, double use)
        {
            const double HEIGHT = 5000;

            // a plane with much drag pulls out from higher than the usual height of the prediction
            const double BEFORE_THE_PULL_OUT = 50;

            plane.FullThrust = 0;
            RoundWorld world = RoundWorld.Kerbin();
            double distance = GlideTests.DistanceFor(plane, far, HEIGHT, use);
            V3 place = GlideTests.PlaceFrom(world, Deg2Rad(270), distance);
            var landing = new GlideTests.Landing(plane, far, world, place, Deg2Rad(90), HEIGHT, 1, runwayLength: runwayLength);
            Runway runway = landing.Runway;
            var predictor = new TouchdownPredictor(runway, landing.Table);
            TouchdownPrediction? prediction = null;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                double height = Max(HEIGHT_OF_PREDICTION, now.Procedure.PullOutHeight + BEFORE_THE_PULL_OUT);
                if (prediction != null || HeightOverTheRunway(simulator, runway) > height)
                    return;
                Undercarriage wheels = simulator.Wheels!.Shape;
                FinalShape shape = predictor.PullOutFor(now.Procedure.TouchdownSpeed, Deployment.Clean, wheels, out _);
                prediction = predictor.From(StateOf(simulator, runway), shape, wheels);
            });
            report.Line(plane, landing.Describe());

            return new Comparison
            {
                Predicted    = prediction!.Value,
                RunwayLength = runwayLength,
                Aim          = landing.Procedure.Aim,
                Along        = landing.Along,
                Speed        = landing.TouchdownSpeed,
                Sink         = landing.Sink,
                StopsAt      = runway.Along(landing.Flight.Simulator.Place)
            };
        }

        /// <summary>Of the airliner over the runway, on its way down to a flare from 15 m.</summary>
        private static FinalShape FinalOfTheAirliner(Runway runway) => new FinalShape
        {
            EndAlong       = -200,
            EndHeight      = runway.StartHeight + 15,
            Slope          = Deg2Rad(3),
            EndSpeed       = 95,
            ApproachSpeed  = 95,
            Deployment    = Deployment.Clean,
            HasEngine      = true,
            TouchdownSpeed = 85
        };

        private static TouchdownPredictor PredictorForTheAirliner(Runway runway)
        {
            Plane plane = Fleet.CleanAirliner();
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            return new TouchdownPredictor(runway, table);
        }

        private static FinalState OneKilometreOut(Runway runway, double height) =>
            new FinalState { Along = -1000, Height = runway.StartHeight + height, Speed = 100, Sink = 5 };

        [Fact]
        public void NeverStopsWithoutBrakes()
        {
            Runway runway = LandingTests.MakeRunway(false);
            TouchdownPredictor predictor = PredictorForTheAirliner(runway);
            var wheels = new Undercarriage { StandingHeight = 2 };

            TouchdownPrediction prediction = predictor.From(OneKilometreOut(runway, 55), FinalOfTheAirliner(runway), wheels);

            Assert.Equal(double.PositiveInfinity, prediction.StopsAt);
            Assert.InRange(prediction.Along, 0, 1000);
            Assert.InRange(prediction.Speed, 80, 100);
            Assert.False(prediction.Stalls);
        }

        /// <summary>With an engine it flies level until it is on its path again, and doesn't stay level for ever.</summary>
        [Fact]
        public void ComesDownFromBelowThePath()
        {
            Runway runway = LandingTests.MakeRunway(false);
            TouchdownPredictor predictor = PredictorForTheAirliner(runway);
            var wheels = new Undercarriage { StandingHeight = 2, MainBrakingForce = 1000 };

            TouchdownPrediction onThePath = predictor.From(OneKilometreOut(runway, 55), FinalOfTheAirliner(runway), wheels);
            FinalState levelAndLow = OneKilometreOut(runway, 14);
            levelAndLow.Sink = 0;
            TouchdownPrediction below = predictor.From(levelAndLow, FinalOfTheAirliner(runway), wheels);

            Assert.InRange(below.Along - onThePath.Along, -100, 100);
            Assert.InRange(below.StopsAt - onThePath.StopsAt, -100, 100);
        }

        /// <summary>No speed is fast enough for its pull-out: that isn't a place that is no number.</summary>
        [Fact]
        public void APlaneThatStopsInTheAirIsTooSteep()
        {
            const double DRAG_OVER_THAT_OF_THE_AIRLINER = 100;
            Plane plane = Fleet.CleanAirliner();
            GlideTable table = SimulatedGlideTable.For(plane, false, DRAG_OVER_THAT_OF_THE_AIRLINER);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            var predictor = new TouchdownPredictor(LandingTests.MakeRunway(false), table);

            FinalShape shape = predictor.PullOutFor(85, Deployment.Clean, new Undercarriage { StandingHeight = 2 }, out bool isTooSteep);

            Assert.True(isTooSteep);
            Assert.True(IsFinite(shape.EndAlong));
            Assert.True(IsFinite(shape.EndHeight));
            Assert.True(IsFinite(shape.EndSpeed));
        }

        [Fact]
        public void AllocatesNothing()
        {
            Runway runway = LandingTests.MakeRunway(false);
            TouchdownPredictor predictor = PredictorForTheAirliner(runway);
            var wheels = new Undercarriage { StandingHeight = 2, MainBrakingForce = 1000 };
            FinalShape final = FinalOfTheAirliner(runway);
            FinalState start = OneKilometreOut(runway, 55);
            predictor.From(start, final, wheels);
            predictor.PullOutFor(85, Deployment.Clean, wheels, out _);

            AssertionExtensions.ShouldNotAllocate(() =>
            {
                predictor.From(start, final, wheels);
                predictor.PullOutFor(85, Deployment.Clean, wheels, out _);
            });
        }

        /// <summary>
        ///     P1, predicted below 150 m.  Higher up the landing doesn't use more of the elevator yet, so the model finds a slowest
        ///     speed that is too high.  A warning of a short runway from there is too strict: it can go away further down.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void PredictsTheLandingWithTheEngine(bool far)
        {
            var report = new ScenarioReport(_output, $"P1 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Comparison usual = LandWithTheEngine(report, plane, far, far ? FAR_RUNWAY_LENGTH : RUNWAY_LENGTH);
                Comparison withFullBrakes = usual;
                for (int i = 0; i < MOST_RUNWAYS && !withFullBrakes.NeedsTheWholeRunway; i++)
                    withFullBrakes = LandWithTheEngine(report, plane, far, LengthThatIsJustEnough(withFullBrakes));

                Print(report, plane, usual);
                Print(report, plane, withFullBrakes);
                CheckStall(report, plane, usual);
                CheckStall(report, plane, withFullBrakes);
                CheckTouchdown(report, plane, usual, FARTHEST_OFF, LARGEST_SPEED_OFF);
                CheckTouchdown(report, plane, withFullBrakes, FARTHEST_OFF, LARGEST_SPEED_OFF);
                CheckStop(report, plane, withFullBrakes);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void PredictsTheLandingWithoutAnEngine(bool far)
        {
            // with FAR most of these planes glide badly, and arrive much too fast from the second start
            int mostNotReliable = far ? MOST_NOT_RELIABLE_WITH_FAR : MOST_NOT_RELIABLE;
            double usualLength = far ? FAR_RUNWAY_LENGTH : RUNWAY_LENGTH;

            var report = new ScenarioReport(_output, $"P2 far {far}");
            int notReliable = 0;
            foreach (double use in new[] { 0.2, 0.5 })
            foreach (Plane plane in ScenarioReport.Planes(far))
            {
                Comparison usual = LandWithoutAnEngine(report, plane, far, usualLength, use);
                Print(report, plane, usual);
                CheckStall(report, plane, usual);
                if (!usual.Predicted.IsReliable)
                {
                    notReliable++;
                    continue;
                }

                CheckTouchdown(report, plane, usual, FARTHEST_OFF_IN_A_GLIDE, LARGEST_SPEED_OFF_IN_A_GLIDE);

                Comparison withFullBrakes = usual;
                for (int i = 0; i < MOST_RUNWAYS && !withFullBrakes.NeedsTheWholeRunway; i++)
                    withFullBrakes = LandWithoutAnEngine(report, plane, far, LengthThatIsJustEnough(withFullBrakes), use);

                Print(report, plane, withFullBrakes);
                CheckStall(report, plane, withFullBrakes);
                if (!withFullBrakes.Predicted.IsReliable)
                    continue;

                CheckTouchdown(report, plane, withFullBrakes, FARTHEST_OFF_IN_A_GLIDE, LARGEST_SPEED_OFF_IN_A_GLIDE);
                CheckStop(report, plane, withFullBrakes);
            }

            _output.WriteLine($"{notReliable} not reliable");
            report.AssertAllPassed();
            Assert.InRange(notReliable, 0, mostNotReliable);
        }

        /// <summary>A plane without an engine that is slow on its final dives to get its speed back, and lands all the same.</summary>
        [PlaneFact]
        public void PredictsAGlideThatIsTooSlow()
        {
            const double SHARE         = 0.9;
            const double ABOVE_THE_END = 600;
            const int    LEAST         = 6;

            var report = new ScenarioReport(_output, "P3");
            int compared = 0;
            foreach (Plane plane in ScenarioReport.Planes(false))
            {
                Comparison? slow = LandFromASlowFinal(report, plane, SHARE, ABOVE_THE_END);
                if (slow == null)
                    continue;

                compared++;
                Print(report, plane, slow.Value);
                CheckStall(report, plane, slow.Value);
                if (slow.Value.Predicted.IsReliable)
                    CheckTouchdown(report, plane, slow.Value, FARTHEST_OFF_IN_A_GLIDE, LARGEST_SPEED_OFF_IN_A_GLIDE);
            }

            report.AssertAllPassed();
            Assert.InRange(compared, LEAST, int.MaxValue);
        }

        /// <summary>Null when the landing finds that it can't get to the runway, and flies no final.</summary>
        /// <param name="report"></param>
        /// <param name="plane"></param>
        /// <param name="share">Of the speed planned for the end of the final.</param>
        /// <param name="aboveTheEnd">Where it starts, on the line of the final [m].</param>
        private static Comparison? LandFromASlowFinal(ScenarioReport report, Plane plane, double share, double aboveTheEnd)
        {
            plane.FullThrust = 0;
            RoundWorld world = RoundWorld.Kerbin();
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);

            // a first landing only for its runway and its wheels
            var first = new GlideTests.Landing(plane, false, world, GlideTests.PlaceFrom(world, Deg2Rad(270), 5000), Deg2Rad(90), 2000, 1);
            Undercarriage wheels = first.Flight.Simulator.Wheels!.Shape;
            Runway runway = first.Runway;
            var predictor = new TouchdownPredictor(runway, table);
            double ground = runway.HeightAt(predictor.Aim) + wheels.StandingHeight;
            FinalShape shape = predictor.PullOutFor(1.3 * table.StallSpeed(ground), Deployment.Clean, wheels, out _);

            double height = shape.EndHeight + aboveTheEnd;
            double distance = aboveTheEnd / Tan(shape.Slope) - shape.EndAlong;
            double overGlideSpeed = share * shape.EndSpeed / table.GlideSpeed(height);
            V3 place = GlideTests.PlaceFrom(world, Deg2Rad(270), distance);
            var landing = new GlideTests.Landing(plane, false, world, place, Deg2Rad(90), height, 1, overGlideSpeed);
            TouchdownPrediction? prediction = null;
            landing.Fly(report, now =>
            {
                if (prediction == null && now.Procedure.Phase == LandingPhase.FINAL)
                    prediction = predictor.From(StateOf(now.Flight.Simulator, runway), shape, wheels);
            });
            report.Line(plane, landing.Describe());
            if (prediction == null)
                return null;

            return new Comparison
            {
                Predicted    = prediction.Value,
                RunwayLength = runway.Length,
                Aim          = landing.Procedure.Aim,
                Along        = landing.Along,
                Speed        = landing.TouchdownSpeed,
                Sink         = landing.Sink,
                StopsAt      = runway.Along(landing.Flight.Simulator.Place)
            };
        }

        /// <summary>However slow the plane is, there is an end to the landing or the prediction says that it found none.</summary>
        [Fact]
        public void AlwaysEnds()
        {
            Plane[] planes = { Fleet.CleanAirliner(), Fleet.Fighter(), Fleet.Glider(), Fleet.Prop() };
            foreach (Plane plane in planes)
            {
                GlideTable table = SimulatedGlideTable.For(plane, false, 1);
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
                Runway runway = LandingTests.MakeRunway(false);
                var predictor = new TouchdownPredictor(runway, table);
                var wheels = new Undercarriage { StandingHeight = 2, MainBrakingForce = 1000 };
                FinalShape shape = predictor.PullOutFor(1.3 * table.StallSpeed(runway.StartHeight), Deployment.Clean, wheels, out _);
                foreach (double above in new[] { 0.0, 150, 600 })
                foreach (double share in new[] { 0.5, 0.6, 0.7, 0.8, 0.9, 1 })
                foreach (double angle in new[] { -20.0, 0, 10, 90 })
                {
                    FinalState start = AboveTheEnd(table, shape, above, share, Deg2Rad(angle));
                    CheckItEnds(predictor.From(start, shape, wheels), $"{plane.Name}, {above} m above, {share} of the speed, {angle}° down");
                }
            }
        }

        [Theory]
        [InlineData(0, 3)]
        [InlineData(0.01, 3)]
        [InlineData(1, 0)]
        [InlineData(1, -3)]
        public void FindsNoEndWithoutSpeedOrSlope(double share, double slope)
        {
            Runway runway = LandingTests.MakeRunway(false);
            FinalShape shape = FinalOfTheAirliner(runway);
            shape.Slope = Deg2Rad(slope);
            FinalState start = OneKilometreOut(runway, 14);
            start.Speed *= share;
            start.Sink  =  0;

            TouchdownPrediction prediction = PredictorForTheAirliner(runway).From(start, shape, new Undercarriage { StandingHeight = 2 });

            Assert.False(prediction.IsReliable);
            Assert.True(double.IsNaN(prediction.Along));
        }

        private static FinalState AboveTheEnd(GlideTable table, in FinalShape shape, double above, double share, double angle)
        {
            double height = shape.EndHeight + above;
            double speed = table.TrueSpeed(height, share * shape.EndSpeed);
            return new FinalState
            {
                Along  = shape.EndAlong - above / Tan(shape.Slope),
                Height = height,
                Speed  = speed,
                Sink   = speed * Sin(angle)
            };
        }

        private static void CheckItEnds(in TouchdownPrediction prediction, string start)
        {
            bool isANumber = IsFinite(prediction.Along) && IsFinite(prediction.Speed) && IsFinite(prediction.StopsAt);
            bool foundNone = double.IsNaN(prediction.Along) && !prediction.IsReliable;
            Assert.True(isANumber || foundNone, start);
            Assert.False(prediction.Speed < 0, start);
        }

        /// <summary>For every landing: a stall makes the prediction one that isn't reliable, so the other checks don't see it.</summary>
        private static void CheckStall(ScenarioReport report, Plane plane, in Comparison it)
        {
            bool landsWell = it.Sink < HARDEST_SINK;
            report.IsTrue(plane, "doesn't stall", !it.Predicted.Stalls || !landsWell);
        }

        private static void CheckTouchdown(ScenarioReport report, Plane plane, in Comparison it, double farthestOff, double largestSpeedOff)
        {
            double along = it.Predicted.Along - it.Along;
            double speed = it.Predicted.Speed / it.Speed - 1;
            report.AtMost(plane, "distance of the touchdown", Abs(along), farthestOff);
            report.AtMost(plane, "speed of the touchdown", Abs(speed), largestSpeedOff);
        }

        /// <summary>The prediction is the shortest stop, so this is for a landing that has to brake as hard as it can.</summary>
        private static void CheckStop(ScenarioReport report, Plane plane, in Comparison it)
        {
            double stop = it.Predicted.StopsAt - it.StopsAt;
            report.AtMost(plane, "stops later than predicted", -stop, FARTHEST_STOP_OFF);
            double farthestTooFar = it.Speed < FAST_TOUCHDOWN ? FARTHEST_STOP_OFF : FARTHEST_STOP_OFF_WHEN_FAST;
            report.AtMost(plane, "stops earlier than predicted", stop, farthestTooFar);
        }

        private static void Print(ScenarioReport report, Plane plane, in Comparison it)
        {
            TouchdownPrediction predicted = it.Predicted;
            double along = predicted.Along - it.Along;
            double speed = predicted.Speed / it.Speed;
            double stop = predicted.StopsAt - it.StopsAt;
            report.Line(plane, $"along {predicted.Along,5:F0} flown {it.Along,5:F0} ({along,5:F0})"
                + $" | speed {predicted.Speed,5:F1} flown {it.Speed,5:F1} (x{speed:F3})"
                + $" | sink flown {it.Sink,4:F2}"
                + $" | stops {predicted.StopsAt,5:F0} flown {it.StopsAt,5:F0} ({stop,5:F0}) | stalls {predicted.Stalls}, reliable {predicted.IsReliable}");
        }
    }
}
