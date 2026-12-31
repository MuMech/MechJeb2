/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Landings without an engine that put the flaps out near the end of the final.</summary>
    public partial class GlideTests
    {
        private static Plane[] GlidersWithFlaps(double whenOut = 1) => new[]
        {
            WithoutEngine(FlapTests.AirlinerWithFlaps(whenOut)),
            WithoutEngine(FlapTests.WeakControlsWithFlaps(whenOut))
        };

        private static Plane WithoutEngine(Plane plane)
        {
            plane.FullThrust = 0;
            return plane;
        }

        private static Landing FromTheFinal(ScenarioReport report, Plane plane, bool allowed)
        {
            const double HEIGHT = 2500;

            RoundWorld world = RoundWorld.Kerbin();
            double distance = DistanceFor(plane, false, HEIGHT, 0.5);
            var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
            landing.Flight.Autopilot.Flaps.Allowed = allowed;
            landing.Fly(report);
            return landing;
        }

        /// <summary>The same final with and without the flaps: they have to make the touchdown slower.</summary>
        [PlaneFact]
        public void F9_FlapsOnTheFinal()
        {
            const double LEAST_GAIN = 0.02;

            var report = new ScenarioReport(_output, "F9");
            Plane[] withoutFlaps = GlidersWithFlaps();
            Plane[] withFlaps = GlidersWithFlaps();
            for (int i = 0; i < withFlaps.Length; i++)
            {
                Plane plane = withFlaps[i];
                Landing without = FromTheFinal(report, withoutFlaps[i], false);
                Landing with = FromTheFinal(report, plane, true);
                report.Line(plane, $"without {without.TouchdownSpeed:F1} m/s, {without.Describe()}");
                report.Line(plane, $"with    {with.TouchdownSpeed:F1} m/s, {with.Describe()} | planned {with.Procedure.UsesFlaps}, out {plane.FlapsOut}");
                report.IsTrue(plane, "lands well without", without.IsGood);
                report.IsTrue(plane, "stays in when not allowed", !withoutFlaps[i].FlapsOut);
                report.IsTrue(plane, "lands well with", with.IsGood);
                report.IsTrue(plane, "out", plane.FlapsOut);
                report.AtMost(plane, "touchdown speed", with.TouchdownSpeed, (1 - LEAST_GAIN) * without.TouchdownSpeed);
            }

            report.AssertAllPassed();
        }

        /// <summary>Flaps that lift less when they are out stay in.</summary>
        [PlaneFact]
        public void F10_FlapsThatHarmStayInInAGlide()
        {
            Plane plane = WithoutEngine(FlapTests.AirlinerWithFlaps(-1));
            Landing landing = FromTheFinal(new ScenarioReport(_output, "F10"), plane, true);
            _output.WriteLine(landing.Describe());
            Assert.True(landing.IsGood);
            Assert.False(plane.FlapsOut);
            Assert.False(landing.Procedure.UsesFlaps);
        }

        /// <summary>
        ///     The player puts one of two pairs out on the final, and the landing may not move them.  The plane loses more than one
        ///     without flaps, and has to be measured that way: against all of them out it would seem to lose less than it should.
        /// </summary>
        [PlaneFact]
        public void FlapsPartlyOutAreMeasuredAsMoreLoss()
        {
            const double HEIGHT = 2500;

            Plane plane = WithoutEngine(FlapTests.AirlinerWithTwoFlapPairs());
            RoundWorld world = RoundWorld.Kerbin();
            double distance = DistanceFor(plane, false, HEIGHT, 0.5);
            var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
            Flaps flaps = landing.Flight.Autopilot.Flaps;
            flaps.Allowed = false;
            double before = double.NaN;
            double after = double.NaN;
            landing.Fly(new ScenarioReport(_output, "flaps partly out"), now =>
            {
                if (now.Procedure.Phase != LandingPhase.FINAL)
                    return;

                if (double.IsNaN(before))
                {
                    before = now.Procedure.Factor;
                    plane.Surfaces[plane.Surfaces.Count - 1].Deployed = 1;
                    plane.Surfaces[plane.Surfaces.Count - 2].Deployed = 1;
                    flaps.Start();
                }

                after = now.Procedure.Factor;
            });
            _output.WriteLine($"factor {before:F3} before and {after:F3} after, {landing.Describe()}");

            Assert.Equal(FlapPosition.PARTLY_OUT, flaps.Position);
            Assert.True(after > before);
        }

        /// <summary>The runway is out of reach and the flaps are out already: they go in for the way, and out once near the ground.</summary>
        [PlaneFact]
        public void F12_FlapsAreInWhileTheRunwayIsOutOfReach()
        {
            const double HEIGHT = 3000;

            Plane plane = WithoutEngine(FlapTests.AirlinerWithFlaps());
            RoundWorld world = RoundWorld.Kerbin();
            double distance = 2 * DistanceFor(plane, false, HEIGHT, 0);
            var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
            bool wasShort = false;
            bool wereOut = false;
            int moves = 0;
            landing.Fly(new ScenarioReport(_output, "F12"), now =>
            {
                // as after a slow flight: they are out when the plane finds that it can't get there
                if (now.Procedure.Phase == LandingPhase.SHORT && !wasShort)
                {
                    wasShort       = true;
                    wereOut        = true;
                    plane.FlapsOut = true;
                    now.Flight.Autopilot.Flaps.Start();
                }

                if (plane.FlapsOut != wereOut)
                    moves++;
                wereOut = plane.FlapsOut;
            });
            _output.WriteLine($"{moves} moves, {landing.Describe()}");

            Assert.True(wasShort);
            Assert.True(plane.FlapsOut);
            Assert.Equal(2, moves);
            Assert.False(landing.Flight.Lost);
        }

        /// <summary>
        ///     From anywhere around the runway, each start with and without the flaps.  These planes have no airbrakes, so as many have
        ///     to land well as in <see cref="U5_WithoutAirbrakes" />, and the touchdowns have to be slower with the flaps.
        /// </summary>
        [PlaneTheory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void F11_FlapsFromAnywhere(int seed)
        {
            const int    STARTS = 8;
            const double NEEDED = 0.7;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"F11 seed {seed}", seed: seed);
            var random = new Random(seed);
            int goodWith = 0;
            int goodWithout = 0;
            double speedWith = 0;
            double speedWithout = 0;
            int tried = 0;
            while (tried < STARTS)
            {
                int which = random.Next(GlidersWithFlaps().Length);
                Plane plane = GlidersWithFlaps()[which];
                double height = 5000 + 10000 * random.NextDouble();
                double farthest = DistanceFor(plane, false, height, 0.25);
                double distance = farthest * (0.15 + 0.6 * random.NextDouble());
                double bearing = TAU * random.NextDouble();
                double course = TAU * random.NextDouble();
                if (WayNeeded(plane, false, height, distance, bearing, course) > 0.8 * farthest)
                    continue;

                tried++;
                V3 place = PlaceFrom(world, bearing, distance);
                var without = new Landing(GlidersWithFlaps()[which], false, world, place, course, height, 1);
                without.Flight.Autopilot.Flaps.Allowed = false;
                without.Fly(report);
                var with = new Landing(plane, false, world, place, course, height, 1);
                with.Fly(report);
                goodWithout += without.IsGood ? 1 : 0;
                goodWith    += with.IsGood ? 1 : 0;
                speedWithout += without.TouchdownSpeed / STARTS;
                speedWith    += with.TouchdownSpeed / STARTS;
                report.Line(plane, $"{height,6:F0} m {distance / 1000,3:F0} km, without {without.TouchdownSpeed:F1} m/s {without.Describe()}");
                report.Line(plane, $"{height,6:F0} m {distance / 1000,3:F0} km, with    {with.TouchdownSpeed:F1} m/s {with.Describe()}, flaps {plane.FlapsOut}");
            }

            Plane any = GlidersWithFlaps()[0];
            report.Line(any, $"touchdown on average {speedWithout:F1} m/s without and {speedWith:F1} with, good {goodWithout} and {goodWith} of {STARTS}");
            report.IsTrue(any, $"good {goodWith} of {STARTS}", goodWith >= NEEDED * STARTS);
            report.AtMost(any, "touchdown speed", speedWith, speedWithout);
            report.AssertAllPassed();
        }
    }
}
