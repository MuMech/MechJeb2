/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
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
        /// <summary>A ridge beside the runway, across the way of planes that come to its start from beyond its end.</summary>
        private sealed class Ridge : ITerrain
        {
            private const double HEIGHT    = 1000;
            private const double STEEPNESS = 0.4;
            private const double CREST     = 1000;
            private const double NEAREST   = 1500;

            private readonly Runway _runway;

            public Ridge(Runway runway) => _runway = runway;

            public double HeightAt(V3 place)
            {
                double along = _runway.Along(place);
                double across = Abs(_runway.Across(place));
                double overTheRunway = HEIGHT - STEEPNESS * Abs(along - CREST);
                if (across < NEAREST || overTheRunway < 0)
                    return _runway.HeightAt(along);
                return _runway.StartHeight + overTheRunway;
            }
        }

        /// <summary>High ground up to where the final begins: planes come to it higher than they should.</summary>
        private sealed class HighGroundBeforeTheFinal : ITerrain
        {
            private const double HEIGHT     = 320;
            private const double STEEPNESS  = 0.4;
            private const double GLIDE_PATH = 5700;
            private const double LEVEL_TIME = 30;

            private readonly Runway _runway;

            /// <summary>Where the final begins depends on the speed of the approach.</summary>
            public LandingProcedure? Landing;

            public HighGroundBeforeTheFinal(Runway runway) => _runway = runway;

            public double HeightAt(V3 place)
            {
                double along = _runway.Along(place);
                double edge = -GLIDE_PATH - LEVEL_TIME * (Landing?.ApproachSpeed ?? 0);
                double overTheRunway = HEIGHT - STEEPNESS * Max(along - edge, 0);
                return overTheRunway > 0 ? _runway.StartHeight + overTheRunway : _runway.HeightAt(along);
            }
        }

        /// <summary>A landing that keeps over the ground on its way, as in the game.</summary>
        private sealed class LandingOverGround : IPlaneProcedure
        {
            private readonly LandingProcedure _landing;
            private readonly ITerrain         _ground;
            private readonly TerrainWatch     _straightAhead;
            private readonly RouteTerrain     _onTheWay;

            public double LowestOnTheWay = double.PositiveInfinity;

            public LandingOverGround(LandingProcedure landing, ITerrain ground)
            {
                _landing       = landing;
                _ground        = ground;
                _straightAhead = new TerrainWatch(ground);
                _onTheWay      = new RouteTerrain(ground);
            }

            public PlaneConfiguration? Configuration => _landing.Configuration;

            public bool IsNearTheGround => _landing.IsNearTheGround;

            public void Restart() => _landing.Restart();

            public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
            {
                _landing.Update(state, autopilot, ref targets);
                _straightAhead.Update(state);
                _onTheWay.Update(state, _landing.PathToTheFinal);
                if (targets.Vertical == VerticalMode.HEIGHT)
                    targets.Height = Max(_straightAhead.HeightOverObstacles(targets.Height), _onTheWay.LeastHeight);

                if (_landing.PathToTheFinal != null)
                    LowestOnTheWay = Min(LowestOnTheWay, state.Height - _ground.HeightAt(state.Place));
            }
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L8_RidgeOnTheWay(bool far)
        {
            var report = new ScenarioReport(_output, $"L8 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Runway runway = MakeRunway(far);
                var ridge = new Ridge(runway);
                V3 beyondTheEnd = runway.PlaceAt(20000);
                V3 toTheRight = Globe.RightOf(beyondTheEnd, runway.DirectionAt(beyondTheEnd));
                V3 place = Globe.Move(beyondTheEnd, toTheRight, 8000 / (_world.Radius + RUNWAY_HEIGHT));
                double course = runway.Course(place) + PI;

                var landing = new Landing(plane, far, runway, place, course, RUNWAY_HEIGHT + 400, ground: ridge);
                var overGround = new LandingOverGround(landing.Procedure, ridge);
                landing.Flight.Procedure = overGround;
                landing.Fly(report);

                report.Line(plane, $"at least {overGround.LowestOnTheWay,5:F0} m over the ground | {landing.Describe()}");
                report.IsTrue(plane, $"only {overGround.LowestOnTheWay:F0} m over the ground", overGround.LowestOnTheWay >= 50);
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>Hills whose tops come up to a little less than the height at which the gear goes down, and their valleys to a little more.</summary>
        private sealed class HillsBelowThePlane : ITerrain
        {
            private const double UNDER = 100;
            private const double SWING = 30;
            private const double WIDTH = 2000;

            /// <summary>They end this far before the runway [m].</summary>
            private const double END = 15_000;

            private readonly Runway         _runway;
            private readonly PlaneSimulator _simulator;

            public HillsBelowThePlane(Runway runway, PlaneSimulator simulator)
            {
                _runway    = runway;
                _simulator = simulator;
            }

            public double HeightAt(V3 place)
            {
                double along = _runway.Along(place);
                if (along > -END)
                    return _runway.HeightAt(along);
                return _simulator.Height - UNDER + SWING * Sin(TAU * along / WIDTH);
            }
        }

        /// <summary>Low over hills the gear goes down once and stays down there, and goes in when the hills are over.</summary>
        [PlaneFact]
        public void L45_GearOverHills()
        {
            const double START = -30000;
            const double ABOVE = 300;
            const int    MOVES = 3;

            var report = new ScenarioReport(_output, "L45");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(false))
            {
                Runway runway = MakeRunway(false);
                V3 place = runway.PlaceAt(START);
                var landing = new Landing(plane, false, runway, place, runway.Course(place), RUNWAY_HEIGHT + ABOVE);
                landing.Flight.Simulator.Ground = new HillsBelowThePlane(runway, landing.Flight.Simulator);
                landing.Fly(report);

                report.Line(plane, $"{landing.Gear.Moves} moves of the gear | {landing.Describe()}");
                report.IsTrue(plane, $"{landing.Gear.Moves} moves of the gear", landing.Gear.Moves == MOVES);
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L13_HighGroundBeforeTheFinal(bool far)
        {
            const double START       = -30000;
            const double START_ABOVE = 600;

            var report = new ScenarioReport(_output, $"L13 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Runway runway = MakeRunway(far);
                var ground = new HighGroundBeforeTheFinal(runway);
                V3 place = runway.PlaceAt(START);
                var landing = new Landing(plane, far, runway, place, runway.Course(place), RUNWAY_HEIGHT + START_ABOVE, ground: ground);
                ground.Landing           = landing.Procedure;
                landing.Flight.Procedure = new LandingOverGround(landing.Procedure, ground);

                double heightAtTheFinal = double.NaN;
                bool held = false;
                landing.Fly(report, now =>
                {
                    bool isOnTheWay = now.Procedure.Phase == LandingPhase.TO_THE_FINAL;
                    held         |= isOnTheWay && now.Procedure.Step == LandingStep.SPIRAL;
                    now.EndsHere =  held;
                    if (now.Procedure.Phase == LandingPhase.FINAL && double.IsNaN(heightAtTheFinal))
                        heightAtTheFinal = now.Flight.Simulator.Height - now.Procedure.HeightOnFinal(runway.Along(now.Flight.Simulator.Place));
                });

                report.Line(plane, $"{heightAtTheFinal,5:F0} m too high at the start of the final | {landing.Describe()}");
                report.IsTrue(plane, "did rounds", !held);
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     A plane whose load follows late comes to the final too high: it must not swing about the glide path.  With FAR it still
        ///     touches down too hard, at 2 m/s: it sinks fast on the final, and its lift follows too late for the flare.
        ///     It is too fast to stop on this runway.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L14_VeryStablePlaneTooHigh(bool far)
        {
            const double START       = -30000;
            const double START_ABOVE = 600;

            var report = new ScenarioReport(_output, $"L14 far {far}");
            Plane plane = Fleet.VeryStable();
            Runway runway = MakeRunway(far);
            var ground = new HighGroundBeforeTheFinal(runway);
            V3 place = runway.PlaceAt(START);
            var landing = new Landing(plane, far, runway, place, runway.Course(place), RUNWAY_HEIGHT + START_ABOVE, ground: ground);
            ground.Landing           = landing.Procedure;
            landing.Flight.Procedure = new LandingOverGround(landing.Procedure, ground);

            double farthestBelow = 0;
            double aboveAgain = 0;
            landing.Fly(report, now =>
            {
                if (now.Procedure.Phase != LandingPhase.FINAL)
                    return;
                farthestBelow = Min(farthestBelow, now.Procedure.AbovePath);
                if (farthestBelow < 0)
                    aboveAgain = Max(aboveAgain, now.Procedure.AbovePath);
            });

            report.Line(plane, $"{farthestBelow:F1} m under the path, then {aboveAgain:F1} m over it | {landing.Describe()}");
            report.AtMost(plane, "under the path", -farthestBelow, 10);
            report.AtMost(plane, "over the path again", aboveAgain, 10);
            report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            if (!far)
            {
                report.AtMost(plane, "sink", landing.Sink, 1.5);
                report.AtMost(plane, "along", Abs(landing.Along), landing.AlongLimit);
            }

            report.AssertAllPassed();
        }
    }
}
