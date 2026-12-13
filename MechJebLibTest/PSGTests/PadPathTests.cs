/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using MechJebLib.Utils;
using Xunit;
using static MechJebLibTest.PSGTests.SolutionTests;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PSGTests
{
    /// <summary>
    ///     PadPath on synthetic Solutions shaped like one computed on the ground: SolutionTests' trajectory, whose speed grows
    ///     linearly (they have no atmosphere, so the speed is the inertial one), with the thrust turning from straight out along
    ///     x to a heading of 60°, in the pitchover (8 s), the zero-lift gravity turn (24 s), the guided rest of the stage and an
    ///     upper stage.  FollowsThePlan checks it on the Solutions the optimizer computes on the ground (HandoverTests).
    /// </summary>
    public class PadPathTests
    {
        private const double PITCHOVER = 8;
        private const double TURN      = 24;

        // the horizontal the thrust turns to: heading 60°, as x is on the equator, with y east and z north
        private static readonly V3 _horizontal = new V3(0, Math.Sin(Math.PI / 3), Math.Cos(Math.PI / 3));

        private static V3 Turned(double degrees) => _xHat * Math.Cos(Deg2Rad(degrees)) + _horizontal * Math.Sin(Deg2Rad(degrees));

        // the normalized state at tbar on SolutionTests' trajectory, its velocity scaled by speed
        private static InterpolantLayout State(double tbar, double m, V3 u, double speed = 1) =>
            new InterpolantLayout { R = new V3(1, tbar / 8, 0), V = new V3(0, 1 + tbar / 4, 0) * speed, M = m / MASS_SCALE, U = u, T = 1 };

        /// <summary>
        ///     The pitchover (turning from straight out to 20°), the zero-lift gravity turn (on to 60°) unless there is none, the
        ///     guided rest of the stage, and the upper stage.  With dip the gravity turn starts that much slower than the
        ///     pitchover ends.  The gravity turn's U is only its interpolant's: the Solution's thrust there is along the velocity
        ///     relative to the surface (Solution.State), which on this trajectory is nearly horizontal and east.
        /// </summary>
        private static Solution PathSolution(bool pitchover = true, bool gravityTurn = true, double dip = 0)
        {
            double tp = PITCHOVER / TIME_SCALE;
            double tz = gravityTurn ? tp + TURN / TIME_SCALE : tp;
            const double TG = 0.5;
            const double TU = 0.75;

            Phase first = NewBurn(1, 1, 8192, 4096, 300, 64, false);
            first.Pitchover = pitchover;
            Phase turn = NewBurn(1, 1, 8192, 4096, 300, 64, false);
            turn.ZeroLift = true;
            turn.MassContinuity = true;
            Phase guided = NewBurn(1, 1, 8192, 4096, 300, 64, false);
            guided.MassContinuity = true;
            Phase upper = NewBurn(0, 0, 1024, 512, 300, 32, false);
            upper.TerminalStage = true;

            var pitchoverSeg = new Seg(first, 0, tp, State(0, 8192, _xHat), State(tp, 7680, Turned(20)));
            var turnSeg = new Seg(turn, tp, tz, State(tp, 7680, Turned(20), 1 - dip), State(tz, 6144, Turned(60)));
            var guidedSeg = new Seg(guided, tz, TG, State(tz, 6144, Turned(60)), State(TG, 4096, _yHat));
            var upperSeg = new Seg(upper, TG, TU, State(TG, 1024, _yHat), State(TU, 512, _yHat));

            return gravityTurn ? Build(null, pitchoverSeg, turnSeg, guidedSeg, upperSeg) : Build(null, pitchoverSeg, guidedSeg, upperSeg);
        }

        private static double SpeedAt(Solution solution, PadPath path, int p, double t)
        {
            InterpolantLayout x = solution.State(p, t);
            return path.Speed(x.R, x.V);
        }

        // the speed names the plan's time along the path (the speed grows linearly, so exactly), held at its ends
        [Fact]
        public void TheSpeedNamesThePlansTime()
        {
            using Solution solution = PathSolution();
            PadPath path = PadPath.From(solution) ?? throw new Exception("no path");

            path.HandoverPhase.ShouldEqual(1);
            Assert.True(path.HasGravityTurn);
            path.PitchoverEnd.ShouldEqual(T0 + PITCHOVER, 1e-12);
            path.HandoverTime.ShouldEqual(T0 + PITCHOVER + TURN, 1e-12);
            path.HandoverSpeed.ShouldEqual(VELOCITY_SCALE * (1 + (PITCHOVER + TURN) / TIME_SCALE / 4), 1e-12);
            // the vessel flies straight up to the plan's speed where the pitchover starts
            path.PitchoverSpeed.ShouldEqual(SpeedAt(solution, path, 0, solution.StartTime(0)), 1e-12);
            path.PitchoverSpeed.ShouldEqual(VELOCITY_SCALE, 1e-12);

            for (int i = 0; i <= 100; i++)
            {
                double t = T0 + (PITCHOVER + TURN) * i / 100;
                int p = t < solution.EndTime(0) ? 0 : 1;
                path.TimeAt(SpeedAt(solution, path, p, t)).ShouldEqual(t, 1e-12);
            }

            path.TimeAt(0).ShouldEqual(T0, 1e-12);
            path.TimeAt(VELOCITY_SCALE * 10).ShouldEqual(path.HandoverTime, 1e-12);
        }

        // At a speed the path flies the plan's pitch, and its heading, which in the pitchover is the heading it kicks to (the
        // Solution's PitchoverHeading): its first instants are straight up, with no heading of their own
        [Fact]
        public void ItFliesThePlansAttitudeAtThatSpeed()
        {
            using Solution solution = PathSolution();
            PadPath path = PadPath.From(solution) ?? throw new Exception("no path");

            // the kick's heading where the ramp starts, straight up, in the plane it ramps over in
            double kickHeading = Astro.ECIToPitchHeading(solution.State(0, solution.StartTime(0)).R, solution.State(0, solution.EndTime(0)).U)
               .heading;
            solution.PitchoverHeading.ShouldEqual(kickHeading, 1e-12);
            path.PitchoverHeading.ShouldEqual(solution.PitchoverHeading, 0);
            Assert.InRange(Rad2Deg(kickHeading), 55, 65);

            for (int i = 0; i <= 100; i++)
            {
                double t = T0 + (PITCHOVER + TURN) * i / 100;
                int p = t < solution.EndTime(0) ? 0 : 1;
                InterpolantLayout x = solution.State(p, t);
                (double pitch, double heading) = Astro.ECIToPitchHeading(x.R, x.U);
                if (p == 0)
                    heading = kickHeading;

                (double flownPitch, double flownHeading, double throttle) = path.At(path.Speed(x.R, x.V), 0);
                flownPitch.ShouldEqual(pitch, 1e-9);
                flownHeading.ShouldEqual(heading, 1e-9);
                throttle.ShouldEqual(1, 1e-12);
            }

            // straight up as the pitchover starts, and along the velocity relative to the surface as guidance takes over
            path.At(0, 0).pitch.ShouldEqual(Math.PI / 2, 1e-6);
            InterpolantLayout end = solution.State(1, path.HandoverTime);
            V3 surfaceVelocity = solution.Aero.SurfaceVelocity(end.R, end.V);
            path.At(path.HandoverSpeed, 0).pitch.ShouldEqual(Astro.ECIToPitchHeading(end.R, end.U).pitch, 1e-12);
            path.At(path.HandoverSpeed, 0).pitch.ShouldEqual(Astro.ECIToPitchHeading(end.R, surfaceVelocity).pitch, 1e-12);
        }

        // in a vacuum the pitchover is the whole path, and guidance takes over at its end
        [Fact]
        public void InAVacuumThePathIsThePitchover()
        {
            using Solution solution = PathSolution(gravityTurn: false);
            PadPath path = PadPath.From(solution) ?? throw new Exception("no path");

            path.HandoverPhase.ShouldEqual(0);
            Assert.False(path.HasGravityTurn);
            path.HandoverTime.ShouldEqual(path.PitchoverEnd, 0);
            path.HandoverSpeed.ShouldEqual(SpeedAt(solution, path, 0, solution.EndTime(0)), 1e-12);
            path.TimeAt(VELOCITY_SCALE * 10).ShouldEqual(T0 + PITCHOVER, 1e-12);
        }

        // a Solution computed in flight starts with no pitchover, and has no path, nor a pitchover heading
        [Fact]
        public void NoPitchoverNoPath()
        {
            using Solution solution = PathSolution(false);
            Assert.Null(PadPath.From(solution));
            Assert.True(double.IsNaN(solution.PitchoverHeading));
        }

        // a pitchover without its heading (as a Solution solved in flight has none) is never flown: no heading is made up for it
        [Fact]
        public void APitchoverWithoutAHeadingIsRefused()
        {
            using Solution solution = PathSolution();
            solution.PitchoverHeading = double.NaN;
            Assert.Throws<ArgumentException>(() => PadPath.From(solution));
        }

        // The gravity turn starts 1% slower than the pitchover ends (the rounding at a phase boundary, much exaggerated): the
        // speeds it passes again name the first time the plan had them, at the end of the pitchover, and the path's time never
        // goes back as the speed grows.
        [Fact]
        public void ASpeedDipIsPassedOver()
        {
            using Solution solution = PathSolution(dip: 0.01);
            PadPath path = PadPath.From(solution) ?? throw new Exception("no path");

            double pitchoverEnd = SpeedAt(solution, path, 0, solution.EndTime(0));
            Assert.True(SpeedAt(solution, path, 1, solution.StartTime(1)) < pitchoverEnd);
            path.TimeAt(pitchoverEnd).ShouldEqual(solution.EndTime(0), 1e-12);
            Assert.True(path.TimeAt(pitchoverEnd * (1 - 0.005)) < solution.EndTime(0));

            double last = double.NegativeInfinity;
            double v0 = SpeedAt(solution, path, 0, solution.StartTime(0));
            for (int i = 0; i <= 1000; i++)
            {
                double t = path.TimeAt(v0 + (path.HandoverSpeed - v0) * i / 1000);
                Assert.True(t >= last);
                last = t;
            }

            last.ShouldEqual(path.HandoverTime, 1e-12);
        }

        /// <summary>
        ///     PadPath on a Solution the optimizer computed on the ground: its speed relative to the surface grows all along the
        ///     path, which names the plan's time to a twentieth of a second from the samples, so the path flies the plan's
        ///     attitude to a twentieth of a degree, from straight up at the start of the pitchover.  At the ends of the phases the
        ///     speed names either, and the plan's thrust jumps from the pitchover's kick to along the velocity relative to the
        ///     surface, where the gravity turn starts, which is logged.
        /// </summary>
        internal static void FollowsThePlan(Solution plan, PadPath path)
        {
            // the pitchover, after the vertical rise
            int o = path.PitchoverPhase;
            o.ShouldEqual(plan.FirstSolved);
            InterpolantLayout kick = plan.State(o, path.PitchoverEnd);
            V3 up = plan.State(o, plan.StartTime(o)).R;

            // the optimizer's kick (Solution.PitchoverHeading) is the heading the ramp ends at, its interpolant the kick to its
            // rounding (the ramp is in one plane)
            path.PitchoverHeading.ShouldEqual(plan.PitchoverHeading, 0);
            plan.PitchoverHeading.ShouldEqual(Astro.ECIToPitchHeading(up, kick.U).heading, 1e-9);

            // straight up at the plan's speed where the pitchover starts
            path.PitchoverSpeed.ShouldEqual(SpeedAt(plan, path, o, plan.StartTime(o)), 1e-12);

            for (int p = o; p <= path.HandoverPhase; p++)
            {
                for (int i = 0; i <= 50; i++)
                {
                    double t = plan.StartTime(p) + (plan.EndTime(p) - plan.StartTime(p)) * i / 50;
                    InterpolantLayout x = plan.State(p, t);
                    double speed = path.Speed(x.R, x.V);
                    speed.ShouldEqual(plan.Aero.SurfaceVelocity(x.R, x.V).magnitude, 0);

                    Assert.InRange(path.TimeAt(speed) - t, -0.05, 0.05);
                    if (i == 0 || i == 50)
                        continue;

                    (double pitch, double heading, _) = path.At(speed, 0);
                    double planPitch = Astro.ECIToPitchHeading(x.R, x.U).pitch;
                    double planHeading = p == o ? plan.PitchoverHeading : Astro.ECIToPitchHeading(x.R, x.U).heading;
                    Assert.InRange(Rad2Deg(pitch - planPitch), -0.05, 0.05);
                    Assert.InRange(Rad2Deg(ClampPi(heading - planHeading)), -0.05, 0.05);
                }
            }

            if (path.HasGravityTurn)
            {
                double turn = Astro.ECIToPitchHeading(kick.R, plan.State(o + 1, path.PitchoverEnd).U).pitch;
                Logger.Print($"the pitchover kicks to {Rad2Deg(Astro.ECIToPitchHeading(kick.R, kick.U).pitch):F2}°, and the gravity " +
                    $"turn starts at {Rad2Deg(turn):F2}°, along the velocity relative to the surface");
            }

            InterpolantLayout start = plan.State(o, plan.StartTime(o));
            path.At(path.Speed(start.R, start.V), 0).pitch.ShouldEqual(Math.PI / 2, 1e-4);
            path.HandoverSpeed.ShouldEqual(SpeedAtEnd(plan, path), 1e-12);
        }

        private static double SpeedAtEnd(Solution plan, PadPath path)
        {
            InterpolantLayout x = plan.State(path.HandoverPhase, path.HandoverTime);
            return path.Speed(x.R, x.V);
        }
    }
}
