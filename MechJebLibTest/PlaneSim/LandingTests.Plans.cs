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

namespace MechJebLibTest.PlaneSim
{
    /// <summary>The way to the final of planes with an engine, and the table that it is planned with.</summary>
    public partial class LandingTests
    {
        /// <summary>
        ///     FAR gives no loads any more once the final has begun.  The flaps are out by then, and the plane lands with the last table
        ///     that it has.
        /// </summary>
        [PlaneFact]
        public void L19_KeepsTheOldTableWithoutAnAnswer()
        {
            var report = new ScenarioReport(_output, "L19 the old table");
            foreach (Plane plane in ScenarioReport.LandingPlanes(true))
            {
                Landing landing = OnFinal(plane, true, MakeRunway(true), 15000);
                landing.Fly(report, now => now.TableIsFrozen |= now.Procedure.Phase == LandingPhase.FINAL);
                report.Line(plane, landing.Describe());
                landing.CheckAll(report);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The propeller plane has little more thrust than it needs to stay level.  It gets round its turns to the final all the same,
        ///     from each side of the runway.  With FAR it can't stay level at all.
        /// </summary>
        [PlaneFact]
        public void L39_AWeakPlaneGetsRoundItsTurns()
        {
            const double AWAY   = 12000;
            const double ABOVE  = 600;
            const int    STARTS = 6;

            var report = new ScenarioReport(_output, "L39");
            Plane plane = Fleet.Prop();
            for (int i = 0; i < STARTS; i++)
            {
                Runway runway = MakeRunway(false);
                double bearing = TAU * i / STARTS;
                V3 place = Globe.Move(_threshold, Globe.Direction(_threshold, bearing), AWAY / (_world.Radius + RUNWAY_HEIGHT));

                // across the way to the runway
                double course = bearing + 0.5 * PI;
                var landing = new Landing(plane, false, runway, place, course, RUNWAY_HEIGHT + ABOVE);
                bool hasGlided = false;
                landing.Fly(report, now => hasGlided |= now.Procedure.Plan != null && !now.Procedure.Plan.HasEngine);

                report.Line(plane, $"from {Rad2Deg(bearing),3:F0}° | {landing.Describe()}");
                report.IsTrue(plane, "counts on its engine", !hasGlided);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>It has little drag, is slow and turns tightly, so it makes many rounds.  Its engine is small.</summary>
        private static Plane GliderWithAnEngine()
        {
            const double SMALL_ENGINE = 5;

            Plane plane = Fleet.Glider();
            plane.FullThrust   = SMALL_ENGINE;
            plane.AirbrakeArea = 0;
            return plane;
        }

        /// <summary>High over the start of the final.</summary>
        private static Landing HighOverTheRunway(Plane plane, double above)
        {
            const double DISTANCE = 4000;

            Runway runway = MakeRunway(false);
            V3 place = runway.PlaceAt(-DISTANCE);
            return new Landing(plane, false, runway, place, runway.Course(place), RUNWAY_HEIGHT + above);
        }

        /// <summary>
        ///     High over the start of its final a plane has too much height for one round: it does as many as it takes, and then lands.
        ///     This one has little drag, is slow and turns tightly.  Faster ones lose all their height on one circle.  Its rounds are
        ///     no go-arounds.  From the highest place it glides first, its engine too weak for the thin air, and that way takes most of the
        ///     height: how many rounds are left after it says nothing, so it only has to land.
        /// </summary>
        /// <param name="above">[m]</param>
        /// <param name="moreThan">Rounds that are flown one way, with its engine and without.</param>
        [PlaneTheory]
        [InlineData(18000, 3)]
        [InlineData(26000, 0)]
        public void L40_AsManyRoundsAsItTakes(double above, double moreThan)
        {
            // a search on the way may find a slightly longer way, and never another round
            const double MOST_ADDED = 0.5;

            var report = new ScenarioReport(_output, $"L40 from {above} m");
            Plane plane = GliderWithAnEngine();
            Landing landing = HighOverTheRunway(plane, above);

            // a round goes one way: turns to the other side are no part of it
            double flownRight = 0;
            double flownLeft = 0;
            double courseBefore = landing.Runway.Course(landing.Flight.Simulator.Place);
            double rounds = 0;
            double leastLeft = double.PositiveInfinity;
            double added = 0;
            landing.Fly(report, now =>
            {
                V3 velocity = now.Flight.Simulator.Velocity;
                double course = Atan2(velocity.y, velocity.x);
                double toTheRight = ClampPi(course - courseBefore) / TAU;
                courseBefore = course;
                if (!now.Touched)
                {
                    flownRight += Max(toTheRight, 0);
                    flownLeft  += Max(-toTheRight, 0);
                }

                bool countsOnTheEngine = now.Procedure.Plan != null && now.Procedure.Plan.HasEngine;
                double left = now.Procedure.RoundsLeft;
                if (!countsOnTheEngine || left <= 0)
                    return;

                rounds    = Max(rounds, left);
                leastLeft = Min(leastLeft, left);
                added     = Max(added, left - leastLeft);
            });

            double flown = Max(flownRight, flownLeft);
            report.Line(plane, $"{flownRight:F2} rounds flown to the right, {flownLeft:F2} to the left, {rounds:F1} with its engine, {added:F1} added | {landing.Describe()}");
            report.IsTrue(plane, $"only {flown:F2} rounds one way", flown > moreThan);
            report.IsTrue(plane, "no round with its engine", rounds > 0);
            report.AtMost(plane, "rounds added on the way", added, MOST_ADDED);
            report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            report.IsTrue(plane, "doesn't touch the runway", TouchesTheRunway(landing));
            landing.CheckAll(report);
            report.AssertAllPassed();
        }
    }
}
