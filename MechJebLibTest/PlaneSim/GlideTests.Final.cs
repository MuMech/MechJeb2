/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Procedures;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    public partial class GlideTests
    {
        /// <summary>In the game the height over the ground can be that of the terrain far below the runway.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U18_MeasuresTheTerrainBelowTheRunway(bool far)
        {
            const double HEIGHT        = 2500;
            const double TERRAIN_BELOW = 20;
            const double SINK_LIMIT    = 2;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U18 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                double distance = DistanceFor(plane, far, HEIGHT, 0.5);
                var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
                landing.Fly(report, now =>
                {
                    double along = now.Runway.Along(now.Flight.Simulator.Place);
                    bool isOverTheRunway = along > 0 && along < now.Runway.Length;
                    now.Flight.Adapter.WheelHeightError = isOverTheRunway ? TERRAIN_BELOW : 0;
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "stopped", landing.Procedure.Phase == LandingPhase.LANDED);
                report.AtMost(plane, "sink", landing.Sink, SINK_LIMIT);
            }

            report.AssertAllPassed();
        }

        /// <summary>A plane that is much too low says how far from the runway it will come down.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U19_SaysHowFarItFallsShort(bool far)
        {
            const double HEIGHT   = 2500;
            const double DISTANCE = 80000;
            const double ALLOWED  = 0.15;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U19 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), DISTANCE), Deg2Rad(90), HEIGHT, 1);
                double said = 0;
                landing.Fly(report, now => said = said > 0 ? said : now.Procedure.MissingDistance);

                double isShortBy = -landing.Along;
                report.Line(plane, $"says {said / 1000:F1} km, comes down {isShortBy / 1000:F1} km before the runway");
                report.IsTrue(plane, "doesn't come down", landing.Touched);
                report.AtMost(plane, "error of the distance", Abs(said - isShortBy) / isShortBy, ALLOWED);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The table is right, so the measured loss stays that of the table.  It is measured with the brakes as they stand, and doesn't
        ///     change with the share that is asked of them.
        /// </summary>
        [PlaneFact]
        public void U20_TheBrakesDontChangeTheMeasuredLoss()
        {
            const double HEIGHT  = 10000;
            const double SETTLED = 30;
            const double ALLOWED = 0.15;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, "U20");
            foreach (Plane plane in new[] { DeadFighter(), Fleet.Orbiter() })
            {
                double distance = DistanceFor(plane, false, HEIGHT, 0.5);
                var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
                double least = double.PositiveInfinity;
                double most = double.NegativeInfinity;
                int moves = 0;
                double lastCommand = 0;
                landing.Fly(report, now =>
                {
                    double command = now.Flight.Simulator.AirbrakeCommand;
                    bool isGliding = now.Procedure.Phase == LandingPhase.TO_THE_FINAL || now.Procedure.Phase == LandingPhase.FINAL;
                    if (isGliding && command != lastCommand)
                        moves++;
                    lastCommand = command;
                    if (!isGliding || now.Flight.Simulator.Time < SETTLED)
                        return;

                    least = Min(least, now.Procedure.Factor);
                    most  = Max(most, now.Procedure.Factor);
                });

                report.Line(plane, $"loss {least:F2} to {most:F2} of the table's, the brakes move {moves} times, {landing.Describe()}");
                report.IsTrue(plane, "the brakes never move", moves > 0);
                report.AtMost(plane, "change of the measured loss", most - least, ALLOWED);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     Before the final it is searched for obstacles along the shallowest way down.  The plane never gets lower than that on
        ///     its way to the pull-out.  Not every plane is near enough before its final begins.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U13_StaysOverTheShallowestFinal(bool far)
        {
            const double HEIGHT  = 2500;
            const double ALLOWED = 15;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U13 far {far}");
            int measured = 0;
            foreach (Plane plane in Gliders(far))
            {
                double distance = DistanceFor(plane, far, HEIGHT, 0.5);
                var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
                double deepest = double.NegativeInfinity;
                landing.Fly(report, now =>
                {
                    double along = now.Runway.Along(now.Flight.Simulator.Place);
                    bool isBeforeTheFinal = now.Procedure.Phase == LandingPhase.TO_THE_FINAL && -along < now.Procedure.FinalLeft;
                    if (isBeforeTheFinal && along < now.Procedure.PullOutX)
                        deepest = Max(deepest, now.Procedure.HeightOnFinal(along) - now.Flight.Simulator.Height);
                });
                report.IsTrue(plane, "nothing is left of it on the runway", landing.Procedure.FinalLeft == 0);
                if (double.IsNegativeInfinity(deepest))
                    continue;

                measured++;
                report.Line(plane, $"under it by {deepest:F1} m at most");
                report.AtMost(plane, "under the shallowest final", deepest, ALLOWED);
            }

            report.AssertAllPassed();
            Assert.True(measured > 0, "no plane came near the runway before its final");
        }
    }
}
