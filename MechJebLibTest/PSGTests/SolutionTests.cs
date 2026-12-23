/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Threading;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Functions;
using MechJebLib.Interpolants;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using MechJebLib.PSG.Terminal;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PSGTests
{
    public partial class SolutionTests
    {
        private const int SAMPLES = 64;

        // the Titan2Tests launch site, 28.6 degrees north, where v0 is the Earth's turning (w × r0, about the pole on z)
        private static readonly V3 _titan2R0 = new V3(5593203.65707947, 0, 3050526.81522927);
        private static readonly V3 _titan2V0 = new V3(0, 407.862893197274, 0);

        private const double EARTH_MU    = 3.986004418e+14;
        private const double EARTH_RBODY = 6.371e+6;
        private const double TITAN2_PE_R = EARTH_RBODY + 185e+3;

        private static readonly double _titan2Inc = Deg2Rad(28.608);

        // Titan2Tests.Circular: a booster and an optimized upper stage to a 185 km circular orbit, in vacuum, with the LAN
        // free, so the problem is symmetric about the pole.  With coast it is Titan2Tests.CircularCoast, which coasts between
        // the booster and the upper stage, and with a plan the phases are built from its stages 2, 1 and 0 (see
        // Titan2FlightPlan).  met0 is the MET of the initial state, and turn turns the initial state (the launch site turning
        // with the planet when it turns about the pole).  The initial state is on the pad, so the solve starts at the top of
        // a vertical rise of rise meters, as the PSG simulation's does on the ground, and with a null rise it is a solve in
        // flight.
        private static Ascent.AscentBuilder Titan2Builder(FlightPlan? plan = null, double met0 = 0, Q3? turn = null, double? rise = RISE,
            bool coast = false)
        {
            bool hasPlan = plan != null;
            Q3 q = turn ?? Q3.identity;
            V3 r0 = q * _titan2R0;

            Ascent.AscentBuilder builder = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4, flightPlanIndex: hasPlan ? 2 : -1);

            if (coast)
                builder.AddCoast(32758.6353093992, 32758.6353093992, 0, 450, 3, 3, flightPlanIndex: hasPlan ? 1 : -1);

            builder.AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, flightPlanIndex: hasPlan ? 0 : -1)
               .Initial(r0, q * _titan2V0, r0.normalized, met0, EARTH_MU, EARTH_RBODY)
               .SetTarget(TITAN2_PE_R, TITAN2_PE_R, TITAN2_PE_R, _titan2Inc, Deg2Rad(270), 0, 0, false, false, false);

            if (rise != null)
                builder.PadStart(rise.Value);

            if (plan != null)
                builder.FlightPlan(plan);

            return builder;
        }

        // The plan for Titan2Builder with its coast, listed from the top of the rocket down as FlightPlan.FromLogicalPlan does:
        // the upper stage, the coast before it, and the booster.  Below the booster is a stage that has already burned out,
        // so no phase is built from it and the phases don't line up with the plan's positions.
        private static FlightPlan Titan2FlightPlan()
        {
            var plan = new FlightPlan();
            plan.Stages.Add(new FlightPlanStage(0, new FuelStats(), false, true, StageType.BURN, 3, false, -1));
            plan.Stages.Add(new FlightPlanStage(0, new FuelStats(), false, true, StageType.COAST_BEFORE, 3, false, -1));
            plan.Stages.Add(new FlightPlanStage(1, new FuelStats(), false, true, StageType.BURN, 4, true, -1));
            plan.Stages.Add(new FlightPlanStage(2, new FuelStats(), false, false, StageType.BURN, 5, true, -1) { Done = true });
            return plan;
        }

        // the solver warm starts from its normalized solution while guidance flies the SI copy, which must survive the original
        // being disposed; and a copy of either has to agree bit-for-bit and survive the original being disposed
        [Fact]
        public void DeepCopyIsIndependent()
        {
            double t0 = 0;

            Ascent ascent = Titan2Builder().Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            Solution normalized = psg.Solution ?? throw new Exception("null solution");
            Solution solution = normalized.DeNormalized();
            normalized.Dispose();

            Solution copy = solution.DeepCopy();

            solution.Normalized.ShouldBeFalse();
            copy.Normalized.ShouldBeFalse();
            copy.Segments.ShouldEqual(solution.Segments);
            copy.T0.ShouldEqual(solution.T0, 0);
            copy.Tf.ShouldEqual(solution.Tf, 0);
            copy.Vgo(t0).ShouldEqual(solution.Vgo(t0), 0);
            copy.Tgo(t0).ShouldEqual(solution.Tgo(t0), 0);

            for (int p = 0; p < solution.Segments; p++)
            {
                copy.StartTime(p).ShouldEqual(solution.StartTime(p), 0);
                copy.EndTime(p).ShouldEqual(solution.EndTime(p), 0);
                (copy.CoastPhase(p) == solution.CoastPhase(p)).ShouldBeTrue();
                copy.KSPStage(p).ShouldEqual(solution.KSPStage(p));
                copy.MJPhase(p).ShouldEqual(solution.MJPhase(p));

                // built without a FlightPlan
                copy.FlightPlanIndex(p).ShouldEqual(-1);
                Assert.Null(copy.FlightPlanStage(p));
            }

            Assert.Null(solution.FlightPlan);
            Assert.Null(copy.FlightPlan);

            // the stage flags SolutionBuilder set come along with the phases
            copy.TerminalKSPStage().ShouldEqual(solution.TerminalKSPStage());
            copy.TerminalMJPhase().ShouldEqual(solution.TerminalMJPhase());
            copy.OptimizeKSPStage().ShouldEqual(solution.OptimizeKSPStage());
            copy.CoastKSPStage().ShouldEqual(solution.CoastKSPStage());

            var r = new V3[SAMPLES + 1];
            var v = new V3[SAMPLES + 1];
            var u = new V3[SAMPLES + 1];
            double[] m  = new double[SAMPLES + 1];
            double[] dv = new double[SAMPLES + 1];
            double tf = solution.Tf;

            for (int i = 0; i <= SAMPLES; i++)
            {
                double t = t0 + (tf - t0) * i / SAMPLES;
                r[i]  = solution.R(t);
                v[i]  = solution.V(t);
                u[i]  = solution.U(t);
                m[i]  = solution.M(t);
                dv[i] = solution.DV(t);

                copy.R(t).ShouldEqual(r[i], 0);
                copy.V(t).ShouldEqual(v[i], 0);
                copy.U(t).ShouldEqual(u[i], 0);
                copy.M(t).ShouldEqual(m[i], 0);
                copy.DV(t).ShouldEqual(dv[i], 0);
            }

            (V3 rf, V3 vf) = solution.TerminalStateVectors();
            (V3 rfCopy, V3 vfCopy) = copy.TerminalStateVectors();
            rfCopy.ShouldEqual(rf, 0);
            vfCopy.ShouldEqual(vf, 0);

            solution.Dispose();

            for (int i = 0; i <= SAMPLES; i++)
            {
                double t = t0 + (tf - t0) * i / SAMPLES;
                copy.R(t).ShouldEqual(r[i], 0);
                copy.V(t).ShouldEqual(v[i], 0);
                copy.U(t).ShouldEqual(u[i], 0);
                copy.M(t).ShouldEqual(m[i], 0);
            }

            copy.Dispose();
        }

        // The Solution carries the snapshot of the FlightPlan that the builder took, which every optimizer of the solve shares,
        // and each phase finds the plan stage it was built from.  Copies and warm starts get their own plans.  It solves from the
        // pad, so the vertical rise and the pitchover come first, and both are the booster's stage of the plan, as the rest of
        // the booster is.
        [Fact]
        public void FlightPlanFollowsTheSolution()
        {
            int[] index = { 2, 2, 2, 1, 0 };
            FlightPlan plan = Titan2FlightPlan();

            Ascent ascent = Titan2Builder(plan, coast: true).OptimizerTimeout(Timeout.Infinite).Build();

            // the main thread keeps changing its plan (ReconcileStages) while the job runs, which mustn't reach the solve
            plan.Stages[2].Done = true;

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = psg.Solution ?? throw new Exception("null solution");
            FlightPlan snapshot = solution.FlightPlan ?? throw new Exception("null flight plan");

            Assert.NotSame(plan, snapshot);
            Assert.Same(psg.FlightPlan, snapshot);
            snapshot.Stages.Count.ShouldEqual(plan.Stages.Count);
            snapshot.Stages[2].Done.ShouldBeFalse();
            snapshot.Stages[3].Done.ShouldBeTrue();

            solution.Segments.ShouldEqual(index.Length);
            for (int p = 0; p < solution.Segments; p++)
            {
                solution.FlightPlanIndex(p).ShouldEqual(index[p]);
                FlightPlanStage stage = solution.FlightPlanStage(p) ?? throw new Exception("null flight plan stage");
                Assert.Same(snapshot.Stages[index[p]], stage);
                Assert.Equal(solution.CoastPhase(p), stage.StageType == StageType.COAST_BEFORE);
            }

            // a copy has its own deep copy of the plan, and its phases find their stages in it
            using Solution copy = solution.DeepCopy();
            FlightPlan copyPlan = copy.FlightPlan ?? throw new Exception("null flight plan");

            Assert.NotSame(snapshot, copyPlan);
            copyPlan.Stages.Count.ShouldEqual(snapshot.Stages.Count);
            for (int p = 0; p < copy.Segments; p++)
            {
                copy.FlightPlanIndex(p).ShouldEqual(index[p]);
                FlightPlanStage stage = copy.FlightPlanStage(p) ?? throw new Exception("null flight plan stage");
                Assert.Same(copyPlan.Stages[index[p]], stage);
                Assert.NotSame(snapshot.Stages[index[p]], stage);
                Assert.NotSame(snapshot.Stages[index[p]].FuelStats, stage.FuelStats);
                Assert.Equal(snapshot.Stages[index[p]].StageType, stage.StageType);
            }

            // and so does the SI copy guidance flies
            using Solution si = solution.DeNormalized();
            FlightPlan siPlan = si.FlightPlan ?? throw new Exception("null flight plan");

            Assert.NotSame(snapshot, siPlan);
            Assert.NotSame(copyPlan, siPlan);
            for (int p = 0; p < si.Segments; p++)
            {
                si.FlightPlanIndex(p).ShouldEqual(index[p]);
                FlightPlanStage stage = si.FlightPlanStage(p) ?? throw new Exception("null flight plan stage");
                Assert.Same(siPlan.Stages[index[p]], stage);
                Assert.NotSame(snapshot.Stages[index[p]], stage);
            }

            // a warm start is built with the current plan, and its solution has the snapshot of that plan rather than the old
            // solution's
            FlightPlan plan2 = Titan2FlightPlan();
            Ascent ascent2 = Titan2Builder(plan2, coast: true).OptimizerTimeout(Timeout.Infinite).OldSolution(solution).Build();
            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = psg2.Solution ?? throw new Exception("null solution");
            FlightPlan snapshot2 = solution2.FlightPlan ?? throw new Exception("null flight plan");

            Assert.NotSame(plan2, snapshot2);
            Assert.NotSame(snapshot, snapshot2);
            for (int p = 0; p < solution2.Segments; p++)
            {
                solution2.FlightPlanIndex(p).ShouldEqual(index[p]);
                Assert.Same(snapshot2.Stages[index[p]], solution2.FlightPlanStage(p));
            }
        }

        // A fixed booster can burn out a little before the frozen solution predicts, so the vessel is in the upper stage while
        // the clock is still in the booster phase.  Guidance tracks the vessel into the upper stage's phase by its engines, and
        // must then see that phase's whole burn ahead of it (terminal guidance waits for its end, not the booster's: hotstaging
        // puts the vessel ahead of the booster end state, which used to end the ascent and kill the throttle at separation), and
        // steer the start of that phase.
        [Fact]
        public void StagingAheadOfTheClock()
        {
            // Titan2Tests.FlightPathAngle4Elliptical with a fixed booster and an optimized upper stage, from the pad: the
            // vertical rise (phase 0) and the pitchover (1) come before the rest of the booster (2) and the upper stage (3)
            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4, allowShutdown: false)
               .AddStage(31980, 6125.823788668185, 443700, 315, 2, 2)
               .Initial(_titan2R0, _titan2V0, _titan2R0.normalized, 0, EARTH_MU, EARTH_RBODY)
               .PadStart(RISE)
               .SetTarget(TITAN2_PE_R, TITAN2_PE_R, TITAN2_PE_R, _titan2Inc, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            solution.OptimizeKSPStage().ShouldEqual(2);
            solution.TerminalKSPStage().ShouldEqual(2);

            // terminal guidance flies the upper stage: the last phase, with a precise shutdown; the fixed booster burns out
            solution.TerminalIndex().ShouldEqual(3);
            solution.Phases[3].PreciseShutdown.ShouldBeTrue();
            solution.Phases[2].PropellantLeft.ShouldBeFalse();

            double boosterEnd = solution.EndTime(2);
            double upperBurn  = solution.EndTime(3) - solution.StartTime(3);

            // the clock is still in the booster phase, but the upper stage burn is all ahead of us
            solution.Tgo(boosterEnd - 0.1, 3).ShouldEqual(upperBurn, 1e-9);
            solution.Tgo(boosterEnd + 0.1, 3).ShouldEqual(upperBurn - 0.1, 1e-9);
            solution.Tgo(boosterEnd - 0.1, 2).ShouldEqual(0.1, 1e-9);
            // burned past the end of the booster
            solution.Tgo(boosterEnd + 0.1, 2).ShouldBeZero();

            // the upper stage steers from the start of its phase
            (V3 u, _)      = solution.InertialGuidance(3, boosterEnd - 0.1, 0);
            (V3 uStart, _) = solution.InertialGuidance(3, solution.StartTime(3), 0);
            u.ShouldEqual(uStart, 1e-12);
        }

        // The clock is MET, and a solve started after liftoff starts at the MET of its initial state, here on the ground with
        // its rise, as off a moon.  The optimizer and the rise don't depend on absolute time, so the same problem started at
        // MET 100 is the MET 0 trajectory moved 100 s later.  Moving the clock only changes the round-off, and the two solves
        // take the same iterations and agree to ~1e-12 (relative); the tolerance leaves room for the round-off tipping the
        // optimizer onto another path to the same optimum, which only agrees to its convergence (~2e-7, see
        // WarmStartFromATurnedLaunchSite), while a clock that is off by a millisecond already fails.  This needs a
        // well-conditioned solve: on the Mainsail Tin Can's burn-coast-burn to a circular orbit the shift moved the end of the
        // trajectory by up to 0.7 ms, and by more with the round-off of another platform.
        [Fact]
        public void StartMetShiftsTheTrajectory()
        {
            const double MET0      = 100;
            const double SOLVE_TOL = 1e-6;

            Ascent ascent  = Titan2Builder().OptimizerTimeout(Timeout.Infinite).Build();
            Ascent shifted = Titan2Builder(met0: MET0).OptimizerTimeout(Timeout.Infinite).Build();
            ascent.Run();
            shifted.Run();

            using Solution s0 = (ascent.GetOptimizer()?.Solution ?? throw new Exception("null solution")).DeNormalized();
            using Solution s1 = (shifted.GetOptimizer()?.Solution ?? throw new Exception("null solution")).DeNormalized();

            // the shifted trajectory starts at its initial state at MET0, and rises from there
            s0.T0.ShouldBeZero();
            s1.T0.ShouldEqual(MET0, 1e-12);
            s1.StartTime(1).ShouldEqual(s0.StartTime(1) + MET0, 1e-12);
            s1.R(MET0).ShouldEqual(_titan2R0, 1e-6);
            s1.V(MET0).ShouldEqual(_titan2V0, 1e-6);

            s1.Segments.ShouldEqual(s0.Segments);
            s1.Tf.ShouldEqual(s0.Tf + MET0, SOLVE_TOL);

            for (int p = 0; p < s0.Segments; p++)
            {
                s1.StartTime(p).ShouldEqual(s0.StartTime(p) + MET0, SOLVE_TOL);
                s1.EndTime(p).ShouldEqual(s0.EndTime(p) + MET0, SOLVE_TOL);
            }

            // short of the end, where Tgo and Vgo go to zero and the comparison would become an absolute one; the end is
            // checked by Tf and the terminal state
            double tf = s0.Tf;
            for (int i = 0; i < SAMPLES; i++)
            {
                double t = tf * i / SAMPLES;
                s1.R(MET0 + t).ShouldEqual(s0.R(t), SOLVE_TOL);
                s1.V(MET0 + t).ShouldEqual(s0.V(t), SOLVE_TOL);
                s1.M(MET0 + t).ShouldEqual(s0.M(t), SOLVE_TOL);
                s1.Tgo(MET0 + t).ShouldEqual(s0.Tgo(t), SOLVE_TOL);
                s1.Vgo(MET0 + t).ShouldEqual(s0.Vgo(t), SOLVE_TOL);
            }

            (V3 rf0, V3 vf0) = s0.TerminalStateVectors();
            (V3 rf1, V3 vf1) = s1.TerminalStateVectors();
            rf1.ShouldEqual(rf0, SOLVE_TOL);
            vf1.ShouldEqual(vf0, SOLVE_TOL);
        }

        // how far the launch site turns about the pole in the RotateToLaunchSite tests, about 137 s of the Earth's rotation
        private const double TURN = 0.01;

        // A solution computed on the ground is turned about the pole to follow the launch site, which turns every vector it
        // returns and nothing else, and carries its initial state onto the moved launch site.  Only the direction of r0
        // matters, so the normalized solution turns the same with r0 in meters, and each call replaces the last turn.
        [Fact]
        public void RotateToLaunchSiteTurnsAboutThePole()
        {
            Q3 turn = Q3.AngleAxis(TURN, V3.northpole);
            V3 r0   = turn * _titan2R0;

            Ascent ascent = Titan2Builder().Build();
            ascent.Run();

            Solution normalized = ascent.GetOptimizer()?.Solution ?? throw new Exception("null solution");
            using Solution solution = normalized.DeNormalized();
            using Solution turned   = normalized.DeNormalized();

            turned.RotateToLaunchSite(r0);

            // a copy carries the turn, and so does the SI copy of the normalized solution turned with r0 in meters
            using Solution copy = turned.DeepCopy();
            normalized.RotateToLaunchSite(r0);
            using Solution turnedSI = normalized.DeNormalized();

            turned.T0.ShouldBeZero();
            turned.R(0).ShouldEqual(r0, 1e-6);
            turned.V(0).ShouldEqual(turn * _titan2V0, 1e-6);

            double tf = solution.Tf;
            for (int i = 0; i <= SAMPLES; i++)
            {
                double t = tf * i / SAMPLES;

                turned.R(t).ShouldEqual(turn * solution.R(t), 1e-12);
                turned.V(t).ShouldEqual(turn * solution.V(t), 1e-12);
                turned.U(t).ShouldEqual(turn * solution.U(t), 1e-12);

                (V3 r, V3 v) = turned.StateVectors(t);
                r.ShouldEqual(turned.R(t), 0);
                v.ShouldEqual(turned.V(t), 0);

                for (int p = 0; p < turned.Segments; p++)
                {
                    (V3 u, double throttle) = turned.InertialGuidance(p, t, 0.25);
                    (V3 u0, double throttle0) = solution.InertialGuidance(p, t, 0.25);
                    u.ShouldEqual(turn * u0, 1e-12);
                    throttle.ShouldEqual(throttle0, 0);
                }

                turned.M(t).ShouldEqual(solution.M(t), 0);
                turned.DV(t).ShouldEqual(solution.DV(t), 0);
                turned.Tgo(t).ShouldEqual(solution.Tgo(t), 0);
                turned.Vgo(t).ShouldEqual(solution.Vgo(t), 0);

                copy.R(t).ShouldEqual(turned.R(t), 0);
                copy.V(t).ShouldEqual(turned.V(t), 0);
                copy.U(t).ShouldEqual(turned.U(t), 0);

                turnedSI.R(t).ShouldEqual(turned.R(t), 1e-14);
                turnedSI.V(t).ShouldEqual(turned.V(t), 1e-14);
                turnedSI.U(t).ShouldEqual(turned.U(t), 1e-14);
            }

            (V3 rf, V3 vf) = turned.TerminalStateVectors();
            (V3 rf0, V3 vf0) = solution.TerminalStateVectors();
            rf.ShouldEqual(turn * rf0, 1e-12);
            vf.ShouldEqual(turn * vf0, 1e-12);

            for (int p = 0; p < solution.Segments; p++)
            {
                turned.StartTime(p).ShouldEqual(solution.StartTime(p), 0);
                turned.EndTime(p).ShouldEqual(solution.EndTime(p), 0);
            }

            // the same r0 again changes nothing, and the launch site it was solved at undoes the turn (to round-off, as the
            // solution keeps its initial position in its own units)
            turned.RotateToLaunchSite(r0);
            turned.RotateToLaunchSite(r0);
            for (int i = 0; i <= SAMPLES; i++)
            {
                double t = tf * i / SAMPLES;
                turned.R(t).ShouldEqual(copy.R(t), 0);
                turned.V(t).ShouldEqual(copy.V(t), 0);
            }

            turned.RotateToLaunchSite(_titan2R0);
            for (int i = 0; i <= SAMPLES; i++)
            {
                double t = tf * i / SAMPLES;
                turned.R(t).ShouldEqual(solution.R(t), 1e-15);
                turned.V(t).ShouldEqual(solution.V(t), 1e-15);
                turned.U(t).ShouldEqual(solution.U(t), 1e-15);
            }
        }

        // a solution computed in flight has nothing to follow, so it is never turned
        [Fact]
        public void RotateToLaunchSiteIgnoresAFlightSolution()
        {
            const double MET0 = 100;

            Ascent ascent = Titan2Builder(met0: MET0, rise: null).Build();
            ascent.Run();

            using Solution solution = (ascent.GetOptimizer()?.Solution ?? throw new Exception("null solution")).DeNormalized();
            using Solution turned   = solution.DeepCopy();

            turned.RotateToLaunchSite(Q3.AngleAxis(TURN, V3.northpole) * _titan2R0);

            for (int i = 0; i <= SAMPLES; i++)
            {
                double t = MET0 + (solution.Tf - MET0) * i / SAMPLES;
                turned.R(t).ShouldEqual(solution.R(t), 0);
                turned.V(t).ShouldEqual(solution.V(t), 0);
                turned.U(t).ShouldEqual(solution.U(t), 0);
            }
        }

        // Warm starting on the pad from a solution solved before the launch site turned, as the solver does between solves on
        // the pad.  Titan2Builder is in vacuum with the LAN free, so it is symmetric about the pole: the old solution turned
        // to the launch site warm starts the problem there as well as it does on the pad it was solved at, and the solve lands
        // on the old trajectory turned.  The warm start starts at a primal feasibility of 1.4e-6 and takes 3 iterations, and
        // lands on the turned trajectory to its convergence (~2e-7, as it solves with MIN_TIME where the cold start finished
        // with MIN_THRUST_ACCEL).  Without the turn the guess misses the box constraints pinning the initial state, so
        // InitialPrimalFeasibility is 9e-3 instead, and the solve takes 24 iterations to move the whole trajectory onto the
        // launch site.
        [Fact]
        public void WarmStartFromATurnedLaunchSite()
        {
            const double SOLVE_TOL = 1e-5;

            Q3 turn = Q3.AngleAxis(TURN, V3.northpole);

            Ascent ascent = Titan2Builder().OptimizerTimeout(Timeout.Infinite).Build();
            ascent.Run();

            Solution old = ascent.GetOptimizer()?.Solution ?? throw new Exception("null solution");
            using Solution s0 = old.DeNormalized();

            old.RotateToLaunchSite(turn * _titan2R0);

            Ascent warm = Titan2Builder(turn: turn).OptimizerTimeout(Timeout.Infinite).OldSolution(old).Build();
            warm.Run();

            Optimizer psg = warm.GetOptimizer() ?? throw new Exception("null optimizer");
            psg.Success().ShouldBeTrue();
            psg.InitialPrimalFeasibility.ShouldBeZero(1e-5);
            Assert.InRange(psg.Iterations, 0, 5);
            using Solution s1 = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            // the rise from the turned launch site is the same, to the integrator's round-off
            s1.T0.ShouldBeZero();
            s1.StartTime(1).ShouldEqual(s0.StartTime(1), 1e-9);
            s1.Segments.ShouldEqual(s0.Segments);
            s1.Tf.ShouldEqual(s0.Tf, SOLVE_TOL);

            for (int p = 0; p < s0.Segments; p++)
            {
                s1.StartTime(p).ShouldEqual(s0.StartTime(p), SOLVE_TOL);
                s1.EndTime(p).ShouldEqual(s0.EndTime(p), SOLVE_TOL);
            }

            // short of the end, where Vgo goes to zero and the comparison would become an absolute one
            double tf = s0.Tf;
            for (int i = 0; i < SAMPLES; i++)
            {
                double t = tf * i / SAMPLES;
                s1.R(t).ShouldEqual(turn * s0.R(t), SOLVE_TOL);
                s1.V(t).ShouldEqual(turn * s0.V(t), SOLVE_TOL);
                s1.M(t).ShouldEqual(s0.M(t), SOLVE_TOL);
                s1.Vgo(t).ShouldEqual(s0.Vgo(t), SOLVE_TOL);
            }

            (V3 rf0, V3 vf0) = s0.TerminalStateVectors();
            (V3 rf1, V3 vf1) = s1.TerminalStateVectors();
            rf1.ShouldEqual(turn * rf0, SOLVE_TOL);
            vf1.ShouldEqual(turn * vf0, SOLVE_TOL);
        }

        /*
         * Synthetic solutions, built straight from hand-made segments instead of an optimizer run.  Every component of every
         * segment is linear in time, so each accessor has an exact expected value.  They are built normalized, like the
         * optimizer's, and the tests mostly check the DeNormalized() copy guidance flies.  Every scale is a power of two, so
         * denormalizing is exact, and a phase's StartTime and EndTime are exactly its normalized bounds times 128 s.  The
         * trajectories start in flight at MET 4096 s (normalized 32), so the segments' tbar is the normalized time since then.
         */

        internal const double LENGTH_SCALE   = 1 << 20;
        internal const double VELOCITY_SCALE = 1 << 13;
        internal const double MASS_SCALE     = 1 << 10;
        internal const double TIME_SCALE     = LENGTH_SCALE / VELOCITY_SCALE;
        internal const double T0             = 4096;
        internal const double TBAR0          = T0 / TIME_SCALE;
        private const double MU             = 4e14;
        private const double RBODY          = 6e6;

        private static readonly Scale _scale = new Scale(LENGTH_SCALE, VELOCITY_SCALE, MASS_SCALE);

        internal static readonly V3 _xHat = new V3(1, 0, 0);
        internal static readonly V3 _yHat = new V3(0, 1, 0);
        internal static readonly V3 _zHat = new V3(0, 0, 1);

        // the normalized time since the start of the trajectory, for the MET t
        private static double Tbar(double t) => (t - T0) / TIME_SCALE;

        private static double Vex(double isp) => isp * G0;

        // R and V are one linear function of normalized time across the whole trajectory, so they are continuous across the
        // phases and r × v = (0, 0, 1 + tbar / 4) grows strictly
        internal static V3 RBarAt(double tbar) => new V3(1, tbar / 8, 0);
        private static V3 VBarAt(double tbar) => new V3(0, 1 + tbar / 4, 0);

        internal static V3 ExpectedR(double t) => RBarAt(Tbar(t)) * LENGTH_SCALE;
        internal static V3 ExpectedV(double t) => VBarAt(Tbar(t)) * VELOCITY_SCALE;

        // a normalized burn phase for a stage that burns from m0 to mf (kg) in bt seconds at full throttle
        internal static Phase NewBurn(int kspStage, int mjPhase, double m0, double mf, double isp, double bt, bool allowShutdown = true,
            bool unguided = false, double minThrottle = 1.0)
        {
            using var phase = Phase.NewStage(m0, mf, Astro.ThrustFromMassesIspBurntime(m0, mf, isp, bt), isp, kspStage, mjPhase,
                unguided, allowShutdown, minThrottle: minThrottle);
            return phase.Rescale(_scale);
        }

        internal static Phase NewCoast(int kspStage, int mjPhase, double m)
        {
            using var phase = Phase.NewCoast(m, m, 0, 1000, kspStage, mjPhase);
            return phase.Rescale(_scale);
        }

        internal readonly struct Seg
        {
            public readonly Phase             Phase;
            public readonly double            Tbar0;
            public readonly double            Tbar1;
            public readonly InterpolantLayout Y0;
            public readonly InterpolantLayout Y1;

            // a segment from the normalized state y0 at tbar0 to y1 at tbar1
            public Seg(Phase phase, double tbar0, double tbar1, InterpolantLayout y0, InterpolantLayout y1)
            {
                Phase = phase;
                Tbar0 = tbar0;
                Tbar1 = tbar1;
                Y0 = y0;
                Y1 = y1;
            }

            // a segment on the shared R and V, with its mass (kg), thrust direction and throttle going from the first value to
            // the second
            public Seg(Phase phase, double tbar0, double tbar1, double m0, double mf, V3 u0, V3 u1, double throttle0, double throttle1)
                : this(phase, tbar0, tbar1, State(tbar0, m0, u0, throttle0), State(tbar1, mf, u1, throttle1))
            {
            }

            private static InterpolantLayout State(double tbar, double m, V3 u, double throttle) =>
                new InterpolantLayout { R = RBarAt(tbar), V = VBarAt(tbar), M = m / MASS_SCALE, U = u, T = throttle };
        }

        // the SI copy of the normalized solution
        private static Solution Build(params Seg[] segs) => Build(null, segs);

        // the SI copy of the normalized solution, built from the flight plan (the phases' FlightPlanIndex index its stages)
        internal static Solution Build(FlightPlan? plan, params Seg[] segs) => Build(plan, V3.zero, segs);

        // on a planet that rotates at w (rad/s)
        internal static Solution Build(FlightPlan? plan, V3 w, params Seg[] segs)
        {
            using Solution normalized = BuildNormalized(plan, null, segs, w);
            return normalized.DeNormalized();
        }

        private static Solution BuildNormalized(params Seg[] segs) => BuildNormalized(null, segs);

        private static Solution BuildNormalized(FlightPlan? plan, params Seg[] segs) => BuildNormalized(plan, null, segs);

        /// <summary>
        ///     The SI copy of the normalized solution with a vertical rise in front of its phases (Solution.HasRise), as a
        ///     solution computed on the ground has: its first phase, on the shared R and V from riseTbar0 to the first segment's
        ///     start, burning the first segment's stage from riseM0 (kg) down to its mass there, at full throttle straight out
        ///     along R.
        /// </summary>
        internal static Solution BuildWithRise(FlightPlan? plan, double riseTbar0, double riseM0, params Seg[] segs)
        {
            Seg first = segs[0];
            var rise = new Seg(first.Phase, riseTbar0, first.Tbar0, riseM0, first.Y0.M * MASS_SCALE, RBarAt(riseTbar0).normalized,
                RBarAt(first.Tbar0).normalized, 1, 1);
            using Solution normalized = BuildNormalized(plan, rise, segs);
            return normalized.DeNormalized();
        }

        // each segment is a single cubic Hermite node whose end slopes are both the chord's, so it interpolates linearly; the
        // rise is in the first segment's stage
        private static Solution BuildNormalized(FlightPlan? plan, Seg? rise, Seg[] segs, V3 w = default)
        {
            InterpolantLayout x0 = segs[0].Y0;
            var problem = new Problem(_scale, x0.R, x0.V, x0.U, x0.M, TBAR0, MU, RBODY / LENGTH_SCALE, 0, 0, w * TIME_SCALE,
                new Kepler3(1, 0, 0), rise.HasValue ? LinearInterpolant(rise.Value) : null, rise.HasValue ? RisePhase(rise.Value.Phase) : null);
            var solution = new Solution(problem, plan);
            // the solution keeps its own copy
            problem.Rise?.Dispose();

            foreach (Seg seg in segs)
            {
                solution.AddSegment(LinearInterpolant(seg), seg.Phase);

                // the heading the pitchover tilts towards, its thrust's where it ends.  These trajectories' velocities are no
                // ascent's, so the solution has no pitch program (Solution.SetPitchover) and flies their interpolants' thrust in
                // the pitchover, and in a gravity turn along the velocity relative to the surface
                if (seg.Phase.Pitchover)
                    solution.PitchoverHeading = Astro.ECIToPitchHeading(seg.Y0.R, seg.Y1.U).heading;
            }

            return solution;
        }

        // the first segment's stage flown up from the ground, as VerticalRise makes it
        private static Phase RisePhase(Phase first)
        {
            Phase phase = first.DeepCopy();
            phase.Rise = true;
            phase.Pitchover = false;
            phase.ZeroLift = false;
            phase.Unguided = false;
            phase.MassContinuity = false;
            phase.PreciseShutdown = false;
            phase.TerminalStage = false;
            phase.Skip = false;
            return phase;
        }

        private static VecInterpolant LinearInterpolant(Seg seg)
        {
            using var y    = Vec.Rent(InterpolantLayout.INTERPOLANT_LAYOUT_LEN);
            using var ynew = Vec.Rent(InterpolantLayout.INTERPOLANT_LAYOUT_LEN);
            using var dy   = Vec.Rent(InterpolantLayout.INTERPOLANT_LAYOUT_LEN);

            double h = seg.Tbar1 - seg.Tbar0;
            // a zero-length segment (a pruned stage) has no slope, and CubicHermiteVecNode makes it a constant
            double invH = h > 0 ? 1 / h : 0;
            var slope = new InterpolantLayout
            {
                R = (seg.Y1.R - seg.Y0.R) * invH,
                V = (seg.Y1.V - seg.Y0.V) * invH,
                M = (seg.Y1.M - seg.Y0.M) * invH,
                U = (seg.Y1.U - seg.Y0.U) * invH,
                T = (seg.Y1.T - seg.Y0.T) * invH
            };

            seg.Y0.CopyTo(y);
            seg.Y1.CopyTo(ynew);
            slope.CopyTo(dy);

            // the solution's clock is normalized MET
            var interpolant = VecInterpolant.Rent();
            interpolant.Append(CubicHermiteVecNode.Rent(TBAR0 + seg.Tbar0, h, y, dy, ynew, dy), TBAR0 + seg.Tbar0, TBAR0 + seg.Tbar1);
            return interpolant;
        }

        /*
         * Shaped like TheStandard (burn, precise shutdown burn, coast, fixed upper stage) behind a fixed booster, with a fairing
         * jettison in KSP stage 3, so no phase has that stage.  The MJ phases differ from the KSP stages so the two can't get
         * mixed up.
         *
         *   p  phase                            KSP  MJ   t (s)       mass (kg)       throttle
         *   0  unguided fixed booster            4    7   4096-4160   8192 -> 4096    1
         *   1  burn, 50% minimum throttle        2    5   4160-4192   2048 -> 1024    1 -> 0.25
         *   2  burn, precise shutdown            1    3   4192-4224    512 ->  384    1
         *   3  coast                             1    3   4224-4352    384            0
         *   4  fixed upper, terminal stage       0    1   4352-4384    256 ->  128    1
         *
         * The thrust direction is x in the booster, turns from x to y in p1, and turns from y to z in the coast.
         */
        // with rise, the vertical rise of a solution computed on the ground is in front of it, 32 s (4064-4096 s) from 16384 kg
        private static Solution TheStandardLike(bool normalized = false, bool rise = false)
        {
            Phase booster = NewBurn(4, 7, 8192, 4096, 256, 64, false, true);
            Phase burn1   = NewBurn(2, 5, 2048, 1024, 320, 32, minThrottle: 0.5);
            Phase burn2   = NewBurn(1, 3, 512, 384, 384, 32);
            burn2.PreciseShutdown = true;
            Phase coast = NewCoast(1, 3, 384);
            Phase upper = NewBurn(0, 1, 256, 128, 448, 32, false);
            upper.TerminalStage = true;

            Seg[] segs =
            {
                new Seg(booster, 0, 0.5, 8192, 4096, _xHat, _xHat, 1, 1),
                new Seg(burn1, 0.5, 0.75, 2048, 1024, _xHat, _yHat, 1, 0.25),
                new Seg(burn2, 0.75, 1, 512, 384, _yHat, _yHat, 1, 1),
                new Seg(coast, 1, 2, 384, 384, _yHat, _zHat, 0, 0),
                new Seg(upper, 2, 2.25, 256, 128, _zHat, _zHat, 1, 1)
            };

            if (rise)
                return BuildWithRise(null, -0.25, 16384, segs);
            return normalized ? BuildNormalized(segs) : Build(segs);
        }

        // a fixed booster (KSP stage 1, 4096-4160 s) and a fixed upper stage (KSP stage 0, 4160-4224 s) with no coast.  Without the
        // terminal flag it is like an AscentGuesser solution, which never went through SolutionBuilder.AnalyzeStages.
        private static Solution AllFixed(bool terminal = true)
        {
            Phase booster = NewBurn(1, 1, 4096, 2048, 300, 64, false);
            Phase upper   = NewBurn(0, 0, 1024, 512, 300, 64, false);
            upper.TerminalStage = terminal;

            return Build(
                new Seg(booster, 0, 0.5, 4096, 2048, _xHat, _xHat, 1, 1),
                new Seg(upper, 0.5, 1, 1024, 512, _xHat, _xHat, 1, 1));
        }

        // a solution computed during a coast-during coast: the rest of the coast (4096-4160 s), then the precise shutdown burn
        // (4160-4224 s), both in KSP stage 1
        private static Solution CoastFirst()
        {
            Phase coast = NewCoast(1, 1, 512);
            Phase burn  = NewBurn(1, 1, 512, 256, 300, 64);
            burn.PreciseShutdown = true;
            burn.TerminalStage = true;

            return Build(
                new Seg(coast, 0, 0.5, 512, 512, _yHat, _yHat, 0, 0),
                new Seg(burn, 0.5, 1, 512, 256, _yHat, _yHat, 1, 1));
        }

        /*
         * A coast-during the optimizer shrank to nothing, which shrinks the burn before it to nothing too (the zero coast
         * constraint), behind a fixed booster and ahead of a pruned stage.  SolutionBuilder.AnalyzeStages marks the phases
         * guidance never flies as Skip.
         *
         *   p  phase                              KSP  t (s)       mass (kg)
         *   0  fixed booster                       2   4096-4160   4096 -> 2048
         *   1  burn before the coast, skipped      1   4160         768
         *   2  coast, skipped                      1   4160         768
         *   3  burn, precise shutdown, terminal    1   4160-4224    768 ->  512
         *   4  pruned stage, skipped               0   4224         256
         */
        private static Solution ZeroCoastDuring()
        {
            Phase booster = NewBurn(2, 2, 4096, 2048, 300, 64, false);
            Phase burn1 = NewBurn(1, 1, 768, 512, 300, 64);
            burn1.Skip = true;
            Phase coast = NewCoast(1, 1, 768);
            coast.Skip = true;
            Phase burn2 = NewBurn(1, 1, 768, 512, 300, 64);
            burn2.PreciseShutdown = true;
            burn2.TerminalStage = true;
            Phase pruned = NewBurn(0, 0, 256, 128, 300, 64);
            pruned.Skip = true;

            return Build(
                new Seg(booster, 0, 0.5, 4096, 2048, _xHat, _xHat, 1, 1),
                new Seg(burn1, 0.5, 0.5, 768, 768, _xHat, _xHat, 1, 1),
                new Seg(coast, 0.5, 0.5, 768, 768, _xHat, _xHat, 0, 0),
                new Seg(burn2, 0.5, 1, 768, 512, _xHat, _xHat, 1, 1),
                new Seg(pruned, 1, 1, 256, 256, _xHat, _xHat, 1, 1));
        }

        // a coast-before the optimizer shrank to nothing: the burn cut before it (KSP stage 2, 4096-4160 s), the skipped coast
        // in KSP stage 1 at 4160 s, and the fixed last stage (KSP stage 1, 4160-4224 s)
        private static Solution ZeroCoastBefore()
        {
            Phase burn = NewBurn(2, 2, 4096, 1024, 300, 64);
            burn.PropellantLeft = true;
            burn.PreciseShutdown = true;
            Phase coast = NewCoast(1, 1, 768);
            coast.Skip = true;
            Phase upper = NewBurn(1, 1, 768, 512, 300, 64, false);
            upper.TerminalStage = true;

            return Build(
                new Seg(burn, 0, 0.5, 4096, 2048, _xHat, _xHat, 1, 1),
                new Seg(coast, 0.5, 0.5, 768, 768, _xHat, _xHat, 0, 0),
                new Seg(upper, 0.5, 1, 768, 512, _xHat, _xHat, 1, 1));
        }

        // a single burn that ends in the state (rf, vf), in m and m/s
        private static Solution EndingAt(V3 rf, V3 vf)
        {
            Phase burn = NewBurn(0, 0, 1024, 512, 300, 64);
            burn.TerminalStage = true;

            var y1 = new InterpolantLayout { R = rf / LENGTH_SCALE, V = vf / VELOCITY_SCALE, M = 0.5, U = _xHat, T = 1 };
            InterpolantLayout y0 = y1;
            y0.M = 1;

            return Build(new Seg(burn, 0, 0.5, y0, y1));
        }

        [Fact]
        public void PhaseTimesAndMetadata()
        {
            using Solution solution = TheStandardLike();

            solution.Normalized.ShouldBeFalse();
            solution.Segments.ShouldEqual(5);
            // the clock is MET in seconds
            solution.T0.ShouldEqual(T0, 0);
            solution.Tf.ShouldEqual(4384, 0);

            double[] start    = { 4096, 4160, 4192, 4224, 4352 };
            double[] end      = { 4160, 4192, 4224, 4352, 4384 };
            int[]    kspStage = { 4, 2, 1, 1, 0 };
            int[]    mjPhase  = { 7, 5, 3, 3, 1 };

            for (int p = 0; p < solution.Segments; p++)
            {
                solution.StartTime(p).ShouldEqual(start[p], 0);
                solution.EndTime(p).ShouldEqual(end[p], 0);
                solution.KSPStage(p).ShouldEqual(kspStage[p]);
                solution.MJPhase(p).ShouldEqual(mjPhase[p]);
                Assert.Equal(p == 3, solution.CoastPhase(p));
            }
        }

        // AddSegment keeps its own copy of the phase, so the caller can reuse or dispose of the one it passed
        [Fact]
        public void AddSegmentCopiesThePhase()
        {
            Phase burn = NewBurn(1, 1, 2048, 1024, 320, 64);
            using Solution solution = Build(new Seg(burn, 0, 0.5, 2048, 1024, _xHat, _xHat, 1, 1));

            burn.KSPStage = 9;
            burn.Mdot = 0;

            solution.KSPStage(0).ShouldEqual(1);
            solution.CoastPhase(0).ShouldBeFalse();
        }

        [Fact]
        public void StateAccessors()
        {
            using Solution solution = TheStandardLike();

            // R and V follow the shared line through every phase, including the ends of the trajectory
            foreach (double t in new double[] { 4096, 4128, 4176, 4208, 4288, 4368, 4384 })
            {
                solution.R(t).ShouldEqual(ExpectedR(t), 1e-12);
                solution.V(t).ShouldEqual(ExpectedV(t), 1e-12);
                (V3 r, V3 v) = solution.StateVectors(t);
                r.ShouldEqual(ExpectedR(t), 1e-12);
                v.ShouldEqual(ExpectedV(t), 1e-12);
            }

            (V3 rf, V3 vf) = solution.TerminalStateVectors();
            rf.ShouldEqual(ExpectedR(4384), 1e-12);
            vf.ShouldEqual(ExpectedV(4384), 1e-12);

            // the mass follows each phase's own line, and holds through the coast
            solution.M(T0).ShouldEqual(8192, 1e-12);
            solution.M(4128).ShouldEqual(6144, 1e-12);
            solution.M(4208).ShouldEqual(448, 1e-12);
            solution.M(4288).ShouldEqual(384, 1e-12);
            solution.M(4384).ShouldEqual(128, 1e-12);

            // a phase boundary belongs to the later phase, so the staging drop in mass happens right at the end time
            solution.M(4159).ShouldEqual(4160, 1e-12);
            solution.M(4160).ShouldEqual(2048, 1e-12);
            solution.M(4351).ShouldEqual(384, 1e-12);
            solution.M(4352).ShouldEqual(256, 1e-12);

            // the thrust direction is interpolated and not renormalized
            solution.U(4128).ShouldEqual(_xHat, 1e-12);
            solution.U(4176).ShouldEqual(new V3(0.5, 0.5, 0), 1e-12);
            solution.U(4288).ShouldEqual(new V3(0, 0.5, 0.5), 1e-12);

            // the trajectory extrapolates past both ends: guidance keeps flying it when a burn runs long
            solution.R(4000).ShouldEqual(ExpectedR(4000), 1e-12);
            solution.V(4000).ShouldEqual(ExpectedV(4000), 1e-12);
            solution.R(4500).ShouldEqual(ExpectedR(4500), 1e-12);
            solution.V(4500).ShouldEqual(ExpectedV(4500), 1e-12);
            solution.M(4392).ShouldEqual(96, 1e-12);
        }

        [Fact]
        public void DeltaV()
        {
            using Solution solution = TheStandardLike();

            double dv0   = Vex(256) * Math.Log(2);
            double dv1   = Vex(320) * Math.Log(2);
            double dv2   = Vex(384) * Math.Log(512.0 / 384);
            double dv4   = Vex(448) * Math.Log(2);
            double total = dv0 + dv1 + dv2 + dv4;

            // the delta-v used since T0, which carries across the staging drops in mass and holds through the coast
            solution.DV(T0).ShouldBeZero();
            solution.DV(4128).ShouldEqual(Vex(256) * Math.Log(8192.0 / 6144), 1e-12);
            solution.DV(4160).ShouldEqual(dv0, 1e-12);
            solution.DV(4176).ShouldEqual(dv0 + Vex(320) * Math.Log(2048.0 / 1536), 1e-12);
            solution.DV(4208).ShouldEqual(dv0 + dv1 + Vex(384) * Math.Log(512.0 / 448), 1e-12);
            solution.DV(4224).ShouldEqual(dv0 + dv1 + dv2, 1e-12);
            solution.DV(4288).ShouldEqual(dv0 + dv1 + dv2, 1e-12);
            solution.DV(4384).ShouldEqual(total, 1e-12);

            solution.Vgo(T0).ShouldEqual(total, 1e-12);
            solution.Vgo(4208).ShouldEqual(Vex(384) * Math.Log(448.0 / 384) + dv4, 1e-12);
            solution.Vgo(4384).ShouldBeZero();

            // DV(t, n) is what is left of phase n: all of it before the phase starts, the rest of it during it, and none after it
            solution.DV(T0, 1).ShouldEqual(dv1, 1e-12);
            solution.DV(4176, 1).ShouldEqual(Vex(320) * Math.Log(1536.0 / 1024), 1e-12);
            solution.DV(4176, 0).ShouldBeZero();
            solution.DV(4000, 4).ShouldEqual(dv4, 1e-12);
            solution.DV(4500, 4).ShouldBeZero();
            // a coast has none
            solution.DV(T0, 3).ShouldBeZero();
            solution.DV(4288, 3).ShouldBeZero();

            double sum = 0;
            for (int p = 0; p < solution.Segments; p++)
                sum += solution.DV(T0, p);
            sum.ShouldEqual(solution.Vgo(T0), 1e-12);
        }

        [Fact]
        public void BurnTimes()
        {
            using Solution solution = TheStandardLike();

            double[] duration = { 64, 32, 32, 128, 32 };

            for (int p = 0; p < solution.Segments; p++)
            {
                // all of the phase is left before it starts, including before T0
                solution.Tgo(4000, p).ShouldEqual(duration[p], 0);
                solution.Tgo(T0, p).ShouldEqual(duration[p], 0);
                // and none of it once it is over, including past Tf
                solution.Tgo(4384, p).ShouldBeZero();
                solution.Tgo(4500, p).ShouldBeZero();
            }

            // part way through p1
            solution.Tgo(4176, 0).ShouldBeZero();
            solution.Tgo(4176, 1).ShouldEqual(16, 0);
            solution.Tgo(4176, 2).ShouldEqual(32, 0);

            // Tgo(t) runs negative past Tf, when a burn runs long
            solution.Tgo(T0).ShouldEqual(288, 0);
            solution.Tgo(4176).ShouldEqual(208, 0);
            solution.Tgo(4384).ShouldBeZero();
            solution.Tgo(4400).ShouldEqual(-16, 0);
        }

        private static void ShouldSplit(Solution solution, double t, double burn1, double coast, double burn2)
        {
            (double actualBurn1, double actualCoast, double actualBurn2) = solution.TgoSplit(t);
            actualBurn1.ShouldEqual(burn1, 0);
            actualCoast.ShouldEqual(coast, 0);
            actualBurn2.ShouldEqual(burn2, 0);
        }

        // the burn time left before the coast, the coast time left, and the burn time after the coast
        [Fact]
        public void TgoSplitAroundTheCoast()
        {
            using Solution solution = TheStandardLike();

            ShouldSplit(solution, T0, 128, 128, 32);
            ShouldSplit(solution, 4176, 48, 128, 32);
            ShouldSplit(solution, 4224, 0, 128, 32);
            ShouldSplit(solution, 4288, 0, 64, 32);
            // past the coast everything left is the burn after it
            ShouldSplit(solution, 4368, 0, 0, 16);
            ShouldSplit(solution, 4384, 0, 0, 0);

            // with no coast, every burn counts as the burn after it
            using Solution allFixed = AllFixed();
            ShouldSplit(allFixed, T0, 0, 0, 128);
            ShouldSplit(allFixed, 4192, 0, 0, 32);

            // the optimizer's warm start splits the normalized solution in normalized MET
            using Solution normalized = TheStandardLike(true);
            ShouldSplit(normalized, TBAR0, 1.0, 1.0, 0.25);
            ShouldSplit(normalized, TBAR0 + 0.625, 0.375, 1.0, 0.25);
        }

        [Fact]
        public void CoastAndUnguidedQueries()
        {
            using Solution solution = TheStandardLike();

            double[] mid      = { 4128, 4176, 4208, 4288, 4368 };
            bool[]   coast    = { false, false, false, true, false };
            bool[]   unguided = { true, false, false, false, false };

            for (int p = 0; p < solution.Segments; p++)
            {
                Assert.Equal(coast[p], solution.CoastPhase(p));
                Assert.Equal(unguided[p], solution.Unguided(mid[p]));
            }

            // the coast comes before the last stage: the burns before it, the coast, and the burn after it
            solution.CoastIndex().ShouldEqual(3);
            solution.TerminalIndex().ShouldEqual(4);

            // before T0 the clock is in the first phase, and past Tf in the last
            solution.Unguided(4000).ShouldBeTrue();
            solution.Unguided(4500).ShouldBeFalse();

            // a solution computed during the coast starts with it
            using Solution coastFirst = CoastFirst();
            coastFirst.CoastIndex().ShouldEqual(0);
            coastFirst.TerminalIndex().ShouldEqual(1);

            using Solution allFixed = AllFixed();
            allFixed.CoastIndex().ShouldEqual(-1);
            allFixed.TerminalIndex().ShouldEqual(1);
        }

        [Fact]
        public void StageQueries()
        {
            using Solution solution = TheStandardLike();

            solution.CoastKSPStage().ShouldEqual(1);
            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(1);

            // fixed burn time stages only: nothing to shut down precisely, and no coast
            using Solution allFixed = AllFixed();
            allFixed.OptimizeKSPStage().ShouldEqual(-1);
            allFixed.CoastKSPStage().ShouldEqual(-1);
            allFixed.TerminalKSPStage().ShouldEqual(0);
            allFixed.TerminalMJPhase().ShouldEqual(0);

            // asking a solution with no terminal stage for it is a bug
            using Solution unflagged = AllFixed(false);
            Assert.Throws<ArgumentException>(() => unflagged.TerminalKSPStage());
            Assert.Throws<ArgumentException>(() => unflagged.TerminalMJPhase());
        }

        [Fact]
        public void IndexForKSPStage()
        {
            using Solution solution = TheStandardLike();

            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            // the fairing jettison stage has no phase of its own, so it gets the next burn
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(2, false).ShouldEqual(1);
            // stage 1 burns and then coasts, and the burn is the earlier of its phases
            solution.IndexForKSPStage(1, false).ShouldEqual(2);
            solution.IndexForKSPStage(0, false).ShouldEqual(4);
            // a stage above every phase is still on the first phase, and a stage below every phase has none
            solution.IndexForKSPStage(5, false).ShouldEqual(0);
            solution.IndexForKSPStage(-1, false).ShouldEqual(-1);
            // coasting is the coast, whatever the stage
            solution.IndexForKSPStage(1, true).ShouldEqual(3);
            solution.IndexForKSPStage(4, true).ShouldEqual(3);

            using Solution allFixed = AllFixed();
            allFixed.IndexForKSPStage(1, false).ShouldEqual(0);
            allFixed.IndexForKSPStage(0, false).ShouldEqual(1);
            allFixed.IndexForKSPStage(0, true).ShouldEqual(-1);
        }

        // The phases guidance flies pass over the skipped ones: the skipped coast is no coast, the booster goes on to the burn
        // after it, and the pruned stage has no phase to fly.
        [Fact]
        public void SkippedPhasesAreNotFlown()
        {
            using Solution solution = ZeroCoastDuring();

            bool[] skip = { false, true, true, false, true };
            for (int p = 0; p < solution.Segments; p++)
                Assert.Equal(skip[p], solution.Skip(p));

            solution.CoastIndex().ShouldEqual(-1);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.TerminalIndex().ShouldEqual(3);

            solution.NextPhase(0).ShouldEqual(3);
            solution.NextPhase(1).ShouldEqual(3);
            solution.NextPhase(2).ShouldEqual(3);
            solution.NextPhase(3).ShouldEqual(-1);
            solution.NextPhase(4).ShouldEqual(-1);

            solution.IndexForKSPStage(2, false).ShouldEqual(0);
            // stage 1 burns in the burn after the skipped coast, and has no coast to fly
            solution.IndexForKSPStage(1, false).ShouldEqual(3);
            solution.IndexForKSPStage(1, true).ShouldEqual(-1);
            // the pruned stage is never flown
            solution.IndexForKSPStage(0, false).ShouldEqual(-1);

            // the skipped coast-before is no coast either: the burn cut before it goes on to the last stage
            using Solution before = ZeroCoastBefore();
            before.CoastIndex().ShouldEqual(-1);
            before.CoastKSPStage().ShouldEqual(-1);
            before.NextPhase(0).ShouldEqual(2);
            before.IndexForKSPStage(1, false).ShouldEqual(2);
            before.IndexForKSPStage(1, true).ShouldEqual(-1);

            // without skipped phases the next phase is the one after it
            using Solution standard = TheStandardLike();
            for (int p = 0; p < standard.Segments - 1; p++)
                standard.NextPhase(p).ShouldEqual(p + 1);
            standard.NextPhase(standard.Segments - 1).ShouldEqual(-1);
        }

        // A skipped phase is still part of the trajectory: its times, its kind and the state along it are what the optimizer
        // solved, and the warm start's split still splits at a skipped coast (the burns before it are mapped onto the burns
        // before the coast of the next problem).
        [Fact]
        public void SkippedPhasesStayInTheTrajectory()
        {
            using Solution solution = ZeroCoastDuring();

            solution.Segments.ShouldEqual(5);
            solution.T0.ShouldEqual(T0, 0);
            solution.Tf.ShouldEqual(4224, 0);

            double[] start = { 4096, 4160, 4160, 4160, 4224 };
            double[] end   = { 4160, 4160, 4160, 4224, 4224 };
            for (int p = 0; p < solution.Segments; p++)
            {
                solution.StartTime(p).ShouldEqual(start[p], 0);
                solution.EndTime(p).ShouldEqual(end[p], 0);
                Assert.Equal(p == 2, solution.CoastPhase(p));
            }

            foreach (double t in new double[] { 4128, 4160, 4192, 4224 })
            {
                solution.R(t).ShouldEqual(ExpectedR(t), 1e-9);
                solution.V(t).ShouldEqual(ExpectedV(t), 1e-9);
            }

            ShouldSplit(solution, T0, 64, 0, 64);
            ShouldSplit(solution, 4128, 32, 0, 64);
            // past the skipped coast everything left is the burn after it
            ShouldSplit(solution, 4192, 0, 0, 32);

            using Solution before = ZeroCoastBefore();
            ShouldSplit(before, T0, 64, 0, 64);
        }

        [Fact]
        public void InertialGuidance()
        {
            using Solution solution = TheStandardLike();

            // halfway through p1 the direction is between x and y, and comes back normalized
            (V3 u, double throttle) = solution.InertialGuidance(1, 4176, 0);
            u.ShouldEqual(new V3(1, 1, 0).normalized, 1e-12);
            // the throttle there is 0.625, mapped onto the KSP throttle range above the engines' minimum
            throttle.ShouldEqual(0.625, 1e-12);
            solution.InertialGuidance(1, 4176, 0.5).Item2.ShouldEqual(0.25, 1e-12);
            // engines that can't throttle down that far get the 1% floor rather than a shutdown
            solution.InertialGuidance(1, 4176, 0.75).Item2.ShouldEqual(0.01, 0);
            // and engines that can't throttle at all run at full
            solution.InertialGuidance(1, 4176, 1).Item2.ShouldEqual(1, 0);

            // late in p1 the interpolated throttle (0.34375) is below the phase's 50% minimum, and the minimum wins
            solution.InertialGuidance(1, 4188, 0).Item2.ShouldEqual(0.5, 1e-12);
            solution.InertialGuidance(1, 4188, 0.5).Item2.ShouldEqual(0.01, 0);

            // a full throttle phase runs at full whatever the engines' minimum
            solution.InertialGuidance(0, 4128, 0).Item2.ShouldEqual(1, 0);
            solution.InertialGuidance(0, 4128, 0.5).Item2.ShouldEqual(1, 0);

            // the coast commands no thrust, which comes out as the floor (guidance cuts the engines in a coast)
            (V3 uCoast, double coastThrottle) = solution.InertialGuidance(3, 4288, 0);
            uCoast.ShouldEqual(new V3(0, 1, 1).normalized, 1e-12);
            coastThrottle.ShouldEqual(0.01, 0);
        }

        // Guidance flies the phase the vessel is in, which residuals put ahead of or behind the clock, so the time is clamped to
        // that phase rather than the phase the clock is in being flown.
        [Fact]
        public void InertialGuidanceClampsToThePhase()
        {
            using Solution solution = TheStandardLike();

            // the booster burned out early: with the clock still in the booster, p1 starts from its start (x, full throttle)
            (V3 uEarly, double throttleEarly) = solution.InertialGuidance(1, 4150, 0);
            uEarly.ShouldEqual(new V3(1, 0, 0), 1e-12);
            throttleEarly.ShouldEqual(1, 1e-12);

            // p1 burns past its predicted end: it holds its end (y, with the 50% minimum over the 0.25 the interpolant ends at),
            // not the start of the burn after it or its own extrapolation
            (V3 uLate, double throttleLate) = solution.InertialGuidance(1, 4200, 0);
            uLate.ShouldEqual(new V3(0, 1, 0), 1e-12);
            throttleLate.ShouldEqual(0.5, 1e-12);

            // the clock in the coast while the vessel still burns p2 holds the end of p2
            solution.InertialGuidance(2, 4288, 0).Item1.ShouldEqual(new V3(0, 1, 0), 1e-12);
        }

        [Fact]
        [InvariantCulture]
        public void TerminalLines()
        {
            const double PE_R = 6.2e6;
            const double AP_R = 7.0e6;
            double sma = (PE_R + AP_R) / 2;
            double ecc = (AP_R - PE_R) / (AP_R + PE_R);
            (V3 rf, V3 vf) = Astro.StateVectorsFromKeplerian(MU, sma * (1 - ecc * ecc), ecc, Deg2Rad(30), Deg2Rad(45), Deg2Rad(60), Deg2Rad(90));

            using Solution solution = EndingAt(rf, vf);

            // 90° past periapsis: r = 6575.8 km, v = 7813.6 m/s and the flight path angle is atan(ecc) = 3.47°
            Assert.Equal(new[]
            {
                "Orbit: 200.0 km x 1.000 Mm",
                "rT: 575.8 km vT: 7.814 km/s FPA: 3.5°",
                "sma: 6.600 Mm ecc: 0.061 inc: 30.0°",
                "lan: 45.0° argp: 60.0° ta: 90.0°"
            }, solution.TerminalLines());

            // at periapsis with 1.5 times the escape energy the orbit is hyperbolic: sma = -r, ecc = 2, and the apoapsis is negative,
            // so it is printed as a radius rather than as an altitude
            const double R = 7e6;
            using Solution hyperbolic = EndingAt(new V3(R, 0, 0), new V3(0, Math.Sqrt(3 * MU / R), 0));
            string[] terminal = hyperbolic.TerminalLines();
            terminal[0].ShouldEqual("Orbit: 1.000 Mm x -21.00 Mm");
            terminal[2].ShouldEqual("sma: -7.000 Mm ecc: 2.000 inc: 0.0°");
        }

        // like BuggyTests.FourStagesNeedsTwo: the optimizer left the last stage unburned, so it is a zero-length phase and the
        // burn before it is the terminal stage
        [Fact]
        public void ZeroLengthTrailingPhase()
        {
            Phase burn = NewBurn(2, 2, 2048, 1024, 300, 64);
            burn.PreciseShutdown = true;
            burn.TerminalStage = true;
            Phase pruned = NewBurn(1, 1, 512, 256, 300, 64);

            using Solution solution = Build(
                new Seg(burn, 0, 0.5, 2048, 1024, _xHat, _xHat, 1, 1),
                new Seg(pruned, 0.5, 0.5, 512, 512, _xHat, _xHat, 1, 1));

            solution.Segments.ShouldEqual(2);
            solution.StartTime(1).ShouldEqual(4160, 0);
            solution.EndTime(1).ShouldEqual(4160, 0);
            solution.Tf.ShouldEqual(4160, 0);

            solution.Tgo(T0, 1).ShouldBeZero();
            solution.DV(T0, 1).ShouldBeZero();
            solution.IndexForKSPStage(1, false).ShouldEqual(1);

            // the burn is the last stage, which terminal guidance flies: the pruned stage after it is never flown
            solution.TerminalIndex().ShouldEqual(0);

            solution.TerminalKSPStage().ShouldEqual(2);
            solution.OptimizeKSPStage().ShouldEqual(2);

            // the burn is the whole trajectory
            solution.Tgo(T0).ShouldEqual(64, 0);
            solution.Vgo(T0).ShouldEqual(Vex(300) * Math.Log(2), 1e-12);
            (V3 rf, V3 vf) = solution.TerminalStateVectors();
            rf.ShouldEqual(ExpectedR(4160), 1e-12);
            vf.ShouldEqual(ExpectedV(4160), 1e-12);
        }

        // the fields Rescale and DeNormalize convert
        private static void ShouldBeSamePhase(Phase actual, Phase expected)
        {
            Assert.Equal(expected.Normalized, actual.Normalized);
            actual.VexVacuum.ShouldEqual(expected.VexVacuum, 0);
            actual.VexCurrent.ShouldEqual(expected.VexCurrent, 0);
            actual.Mdot.ShouldEqual(expected.Mdot, 0);
            actual.Bt.ShouldEqual(expected.Bt, 0);
            actual.MinT.ShouldEqual(expected.MinT, 0);
            actual.MaxT.ShouldEqual(expected.MaxT, 0);
            actual.M0.ShouldEqual(expected.M0, 0);
            actual.Mf.ShouldEqual(expected.Mf, 0);
            actual.MinM.ShouldEqual(expected.MinM, 0);
        }

        // the optimizer works in the normalized solution, whose clock is normalized MET and whose accessors are all in normalized
        // units, and guidance flies its DeNormalized() copy
        [Fact]
        public void NormalizedAccessors()
        {
            Solution solution = TheStandardLike(true);

            solution.Normalized.ShouldBeTrue();
            solution.T0.ShouldEqual(TBAR0, 0);
            solution.Tf.ShouldEqual(TBAR0 + 2.25, 0);
            solution.StartTime(1).ShouldEqual(TBAR0 + 0.5, 0);
            solution.EndTime(3).ShouldEqual(TBAR0 + 2, 0);

            // 4128 s and 4176 s
            solution.R(TBAR0 + 0.25).ShouldEqual(RBarAt(0.25), 1e-12);
            solution.V(TBAR0 + 0.25).ShouldEqual(VBarAt(0.25), 1e-12);
            solution.M(TBAR0 + 0.25).ShouldEqual(6144 / MASS_SCALE, 1e-12);
            solution.U(TBAR0 + 0.625).ShouldEqual(new V3(0.5, 0.5, 0), 1e-12);

            double dv0 = Vex(256) * Math.Log(2) / VELOCITY_SCALE;
            solution.DV(TBAR0 + 0.5).ShouldEqual(dv0, 1e-12);
            solution.DV(TBAR0, 0).ShouldEqual(dv0, 1e-12);
            solution.Tgo(TBAR0).ShouldEqual(2.25, 0);
            solution.Tgo(TBAR0 + 0.625, 1).ShouldEqual(0.125, 0);
            solution.Tgo(TBAR0, 0).ShouldEqual(0.5, 0);
            solution.Tgo(TBAR0 + 1.5, 3).ShouldEqual(0.5, 0);
            solution.CoastIndex().ShouldEqual(3);

            solution.Phases[0].Normalized.ShouldBeTrue();
            solution.Phases[0].VexVacuum.ShouldEqual(Vex(256) / VELOCITY_SCALE, 0);
            solution.Phases[0].M0.ShouldEqual(8, 0);
            solution.Phases[0].Bt.ShouldEqual(0.5, 0);

            // a copy stays normalized
            using (Solution copy = solution.DeepCopy())
            {
                copy.Normalized.ShouldBeTrue();
                copy.R(TBAR0 + 0.25).ShouldEqual(solution.R(TBAR0 + 0.25), 0);
                copy.DV(TBAR0 + 0.5).ShouldEqual(dv0, 1e-12);
            }

            // the terminal string is in SI units
            Assert.Throws<ArgumentException>(() => solution.TerminalLines());

            using Solution si = solution.DeNormalized();

            // the direction and the throttle have no units, and are the same at the same instant
            (V3 u, double throttle) = solution.InertialGuidance(1, TBAR0 + 0.625, 0.5);
            (V3 siU, double siThrottle) = si.InertialGuidance(1, 4176, 0.5);
            siU.ShouldEqual(u, 0);
            siThrottle.ShouldEqual(throttle, 0);

            // guidance's copy outlives the solver's
            solution.Dispose();

            si.Normalized.ShouldBeFalse();
            Assert.Equal(_scale, si.Scale);
            si.T0.ShouldEqual(T0, 0);
            si.Tf.ShouldEqual(4384, 0);
            si.R(4128).ShouldEqual(ExpectedR(4128), 1e-12);
            si.V(4128).ShouldEqual(ExpectedV(4128), 1e-12);
            si.M(4128).ShouldEqual(6144, 1e-12);
            si.DV(4160).ShouldEqual(Vex(256) * Math.Log(2), 1e-12);
            si.Tgo(4176, 1).ShouldEqual(16, 0);

            // its phases are back in SI units, exactly as they were built
            using (Phase booster = Phase.NewStage(8192, 4096, Astro.ThrustFromMassesIspBurntime(8192, 4096, 256, 64), 256, 4, 7, true, false))
                ShouldBeSamePhase(si.Phases[0], booster);
            using (Phase coast = Phase.NewCoast(384, 384, 0, 1000, 1, 3))
                ShouldBeSamePhase(si.Phases[3], coast);

            // and it is already in SI units
            Assert.Throws<ArgumentException>(() => si.DeNormalized());
        }

        // a copy keeps the clock and the phases' flags, and outlives the original
        [Fact]
        public void DeepCopyKeepsThePhases()
        {
            Solution solution = TheStandardLike();

            using Solution copy = solution.DeepCopy();
            solution.Dispose();

            copy.Normalized.ShouldBeFalse();
            copy.T0.ShouldEqual(T0, 0);
            copy.Tf.ShouldEqual(4384, 0);
            copy.R(4128).ShouldEqual(ExpectedR(4128), 1e-12);
            copy.M(4128).ShouldEqual(6144, 1e-12);
            copy.DV(4160).ShouldEqual(Vex(256) * Math.Log(2), 1e-12);
            copy.Unguided(4128).ShouldBeTrue();
            copy.InertialGuidance(1, 4188, 0).Item2.ShouldEqual(0.5, 1e-12);
            copy.TerminalKSPStage().ShouldEqual(0);
            copy.TerminalMJPhase().ShouldEqual(1);
            copy.OptimizeKSPStage().ShouldEqual(1);
            copy.CoastKSPStage().ShouldEqual(1);
        }

        // disposing clears the interpolants, so disposing twice doesn't hand them back to their pool twice
        [Fact]
        public void DisposeTwice()
        {
            Solution solution = TheStandardLike();
            solution.Dispose();
            solution.Dispose();
        }
    }
}
