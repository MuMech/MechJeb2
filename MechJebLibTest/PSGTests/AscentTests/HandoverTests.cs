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
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PSGTests.AscentTests
{
    /// <summary>
    ///     Guidance flies the pitchover and the gravity turn of a Solution computed on the ground by speed (PadPath), with no
    ///     optimizer, and starts the optimizer again, closed loop, as it takes over: from where the vessel is, with the rocket's
    ///     own stages (no PadStart), warm started by MET from the pad Solution (Optimizer.TranscribePreviousSolution).  Each test
    ///     solves a pad problem, then that in-flight problem at the plan's handover, with the clock on time and 5 s early or
    ///     late (a vessel ahead of or behind the plan reaches the handover speed at another MET), and each converges to the
    ///     plan's tail.  Then from the plan's state 10 s before its handover, where a vessel whose own dynamic pressure falls
    ///     to the threshold first hands over (AscentStateMachine.QHandoverDue), which does no worse than the plan from there.
    /// </summary>
    [ParallelTestMethods]
    public class HandoverTests
    {
        // guidance's default pitch start height, which the PSG simulation rises to straight up from the pad before it solves
        private const double RISE = 100;

        // the dynamic pressure guidance takes over at from the zero-lift gravity turn, past max Q, in Pa
        private const double Q_GUIDANCE = 2500;

        // how much earlier than the plan the early handover is (SolvesAgainAtTheHandover), in s
        private const double EARLY_HANDOVER = 10;

        // a stage of the rocket as the pad problem has it (its KSP stage is its MJ phase too), or its coast
        private sealed class Stage
        {
            public double M0, Mf, Thrust, Isp;
            public double IspCurrent    = -1;
            public double MinThrottle   = 1;
            public int    KSPStage;
            public bool   AllowShutdown = true;

            // a coast of up to this long
            public double CoastMaxT = -1;

            public bool Coast => CoastMaxT >= 0;

            public void AddTo(Ascent.AscentBuilder builder, double m0, double ispCurrent)
            {
                if (Coast)
                    builder.AddCoast(m0, m0, 0, CoastMaxT, KSPStage, KSPStage);
                else
                    builder.AddStage(m0, Mf, Thrust, Isp, KSPStage, KSPStage, allowShutdown: AllowShutdown, ispCurrent: ispCurrent,
                        minThrottle: MinThrottle);
            }
        }

        /// <summary>
        ///     Solves the pad problem, then the in-flight one at its handover (the end of the path, phase handoverPhase): from
        ///     the plan's state there, with the stages from the one guidance takes over in up, that one from the plan's mass
        ///     there, and each with the exhaust velocity the plan's engines have there (they blend from ispCurrent on the pad to
        ///     Isp in vacuum by the density, AscentProblem.VDot).  setup adds the target and the atmosphere.
        /// </summary>
        private static void SolvesAgainAtTheHandover(string name, V3 r0, V3 v0, V3 u0, double mu, double rbody, Stage[] stages,
            Func<Ascent.AscentBuilder, Ascent.AscentBuilder> setup, int handoverPhase)
        {
            Ascent.AscentBuilder padBuilder = setup(Ascent.Builder().Initial(r0, v0, u0, 0, mu, rbody)).PadStart(RISE, qGuidance: Q_GUIDANCE);
            foreach (Stage s in stages)
                s.AddTo(padBuilder, s.M0, s.IspCurrent);

            Ascent ascent = padBuilder.Build();
            ascent.Run();

            // the progress line's count, made before the solve, is the passes it ran: the gravity turn carried through each
            // stage it is in adds one as it goes
            SolveProgress progress = ascent.GetProgress();
            progress.Pass.ShouldEqual(progress.PassCount);

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            Solution padNormalized = psg.Solution ?? throw new Exception("null solution");
            using Solution plan = padNormalized.DeNormalized();
            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            PadPath path = PadPath.From(plan) ?? throw new Exception("no path");
            Assert.True(path.HasGravityTurn);
            path.HandoverPhase.ShouldEqual(handoverPhase);
            PadPathTests.FollowsThePlan(plan, path);
            ThrustDirectionChecks.ShouldFollowThePlan(plan);
            QIsTracedFromTheModelAtmosphere(plan, path);

            double th = path.HandoverTime;
            InterpolantLayout x = plan.State(path.HandoverPhase, th);
            int kspStage = plan.KSPStage(path.HandoverPhase);
            double vgo = plan.Vgo(th);
            path.HandoverSpeed.ShouldEqual(path.Speed(x.R, x.V), 1e-12);

            (V3 rf, V3 vf) = plan.TerminalStateVectors();
            (double sma, double ecc, double inc, double lan, _, _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);

            Logger.Print($"{name}: handover at MET {th:F2} s, {(x.R.magnitude - rbody) / 1000:F1} km, {path.HandoverSpeed:F1} m/s, " +
                $"{plan.Aero.DynamicPressure(x.R, x.V):F0} Pa, KSP stage {kspStage}, Vgo {vgo:F3} m/s");

            foreach (double late in new[] { 0.0, -5, 5 })
            {
                double met = th + late;

                (Optimizer psg2, Solution solved) = SolveInFlight(x, met);
                using Solution flown = solved;

                Logger.Print($"{name}: MET {late:+0;-0;0} s off the plan: {psg2.Iterations} iterations, initial primal feasibility " +
                    $"{psg2.InitialPrimalFeasibility:E2}, Vgo {flown.Vgo(met):F3} m/s ({flown.Vgo(met) - vgo:+0.000;-0.000} m/s)");

                psg2.Success().ShouldBeTrue();
                psg2.PrimalFeasibility.ShouldBeZero(1e-5);
                ThrustDirectionChecks.ShouldFollowThePlan(flown);
                // warm started from the pad plan, but closed loop with no pitchover: no heading to fly one at, and no path
                Assert.True(double.IsNaN(flown.PitchoverHeading));
                Assert.Null(PadPath.From(flown));
                // loose: the counts are 1 to 7 on time and 9 to 22 off it, and move with the platform
                Assert.InRange(psg2.Iterations, 0, late == 0 ? 15 : 50);
                flown.Vgo(met).ShouldEqual(vgo, 1e-4);

                (V3 rf2, V3 vf2) = flown.TerminalStateVectors();
                (double sma2, double ecc2, double inc2, double lan2, _, _, _) = Astro.KeplerianFromStateVectors(mu, rf2, vf2);
                sma2.ShouldEqual(sma, 1e-6);
                ecc2.ShouldEqual(ecc, 1e-5);
                inc2.ShouldEqual(inc, 1e-6);
                // an equatorial orbit has no node
                if (inc > 1e-3)
                    ClampPi(lan2 - lan).ShouldBeZero(1e-4);
            }

            // A vessel whose own dynamic pressure falls past max Q to the threshold before the plan's (whose model atmosphere is
            // thicker than the real one up there) hands over earlier in the gravity turn (AscentStateMachine.QHandoverDue).  From
            // the plan's own state EARLY_HANDOVER seconds before its handover, on time, the plan's open-loop rest of the gravity
            // turn is one way to fly the guided rest of the stage, so guidance can only do better.
            {
                double met = th - EARLY_HANDOVER;
                Assert.True(met > plan.StartTime(path.HandoverPhase));
                InterpolantLayout early = plan.State(path.HandoverPhase, met);
                double planVgo = plan.Vgo(met);

                (Optimizer psg3, Solution solved) = SolveInFlight(early, met);
                using Solution flown = solved;

                double qEarly = plan.Aero.DynamicPressure(early.R, early.V);
                Logger.Print($"{name}: {EARLY_HANDOVER} s early, at the plan's {qEarly:F0} Pa: " +
                    $"{psg3.Iterations} iterations, initial primal feasibility {psg3.InitialPrimalFeasibility:E2}, Vgo " +
                    $"{flown.Vgo(met):F3} m/s (the plan's {planVgo:F3}, {flown.Vgo(met) - planVgo:+0.000;-0.000} m/s)");

                psg3.Success().ShouldBeTrue();
                psg3.PrimalFeasibility.ShouldBeZero(1e-5);
                ThrustDirectionChecks.ShouldFollowThePlan(flown);
                Assert.InRange(psg3.Iterations, 0, 50);
                Assert.True(flown.Vgo(met) <= planVgo + 1e-4);
            }

            // the in-flight problem guidance solves as it takes over at MET met, from at, the plan's state somewhere on its path
            (Optimizer, Solution) SolveInFlight(InterpolantLayout at, double met)
            {
                double densityThere = plan.Aero.RelativeDensity(at.R) / plan.Aero.RelativeDensity(r0);
                Ascent.AscentBuilder builder = setup(Ascent.Builder().Initial(at.R, at.V, at.U.normalized, met, mu, rbody))
                   .OldSolution(padNormalized);
                bool first = true;
                foreach (Stage s in stages)
                {
                    if (s.KSPStage > kspStage)
                        continue;

                    double ispHere = s.IspCurrent >= 0 ? s.Isp - (s.Isp - s.IspCurrent) * densityThere : -1;
                    s.AddTo(builder, first ? at.M : s.M0, ispHere);
                    first = false;
                }

                Ascent again = builder.Build();
                again.Run();

                Optimizer optimizer = again.GetOptimizer() ?? throw new Exception("null optimizer");
                return (optimizer, (optimizer.Solution ?? throw new Exception("null solution")).DeNormalized());
            }
        }

        // The plan's trace (the PSG Solution window's) has its dynamic pressure from the plan's model atmosphere, and its Qα that
        // times the angle of attack in radians; it hands over at the closed loop threshold, past max Q, as planned.
        private static void QIsTracedFromTheModelAtmosphere(Solution plan, PadPath path)
        {
            var trace = new SolutionTrace();
            trace.Sample(plan);

            int handoverEnd = -1;
            for (int row = 0; row < trace.Count; row++)
            {
                int p = (int)trace[SolutionTrace.Column.PHASE, row];
                InterpolantLayout x = plan.State(p, trace[SolutionTrace.Column.MET, row]);
                double q = trace[SolutionTrace.Column.Q, row];
                q.ShouldEqual(plan.Aero.DynamicPressure(x.R, x.V), 1e-12);
                trace[SolutionTrace.Column.Q_ALPHA, row].ShouldEqual(q * Deg2Rad(trace[SolutionTrace.Column.AOA, row]), 1e-12);
                if (p == path.HandoverPhase)
                    handoverEnd = row;
            }

            trace[SolutionTrace.Column.Q, handoverEnd].ShouldEqual(Q_GUIDANCE, 0.5);
            Assert.True(trace.Range(SolutionTrace.Column.Q).max > 2 * Q_GUIDANCE);
        }

        // TheStandardTests.TheStandardGuidedUpperPeriapsis: the pitchover, the gravity turn and guidance in the booster stage,
        // then a burn, a coast and the upper stage
        [Fact]
        public void TheStandard()
        {
            double peR = 6.371e+6 + 185e+3;
            double apR = 6.371e+6 + 10e+6;
            double incT = Deg2Rad(28.608);

            Stage[] stages =
            {
                new Stage
                {
                    M0 = 49119.7842689869, Mf = 7114.2513992454, Isp = 288.000034332275, KSPStage = 3,
                    Thrust = Astro.ThrustFromMassesIspBurntime(49119.7842689869, 7114.2513992454, 288.000034332275, 170.308460385726)
                },
                new Stage
                {
                    M0 = 2848.62586760223, Mf = 1363.71123994759, Isp = 270.15767003304, KSPStage = 1,
                    Thrust = Astro.ThrustFromMassesIspBurntime(2848.62586760223, 1363.71123994759, 270.15767003304, 116.391834883409)
                },
                new Stage { M0 = 678.290157913434, KSPStage = 1, CoastMaxT = 450 },
                new Stage
                {
                    M0 = 678.290157913434, Mf = 177.582604389742, Isp = 230.039271734103, KSPStage = 0, AllowShutdown = false,
                    Thrust = Astro.ThrustFromMassesIspBurntime(678.290157913434, 177.582604389742, 230.039271734103, 53.0805126571005)
                }
            };

            SolvesAgainAtTheHandover(nameof(TheStandard),
                new V3(-521765.111703417, -5568874.59934707, 3050608.87783524),
                new V3(406.088016257895, -38.0495807832894, 0.000701038889818476),
                new V3(-0.0820737379089317, -0.874094973679233, 0.478771328926086), 3.986004418e+14, 6.371e+6, stages,
                b => b.AerodynamicConstants(0.5, 10, 1.225, 7200, 7.29211585e-5 * V3.northpole)
                   .SetTarget(peR, apR, peR, incT, 0, 0, 0, true, false, false), 2);
        }

        // BuggyTests.Falcon9WithSRBSTest: the gravity turn is carried on from the boosters into the core stage, where guidance
        // takes over
        [Fact]
        public void Falcon9WithSRBS()
        {
            Stage[] stages =
            {
                new Stage
                {
                    M0 = 1033328.31931524, Mf = 404698.49103155, Thrust = 18844594.8472217, Isp = 282.998725869868,
                    IspCurrent = 257.600546549178, MinThrottle = 0.72102981734908, KSPStage = 5, AllowShutdown = false
                },
                new Stage
                {
                    M0 = 324854.597006168, Mf = 163764.142614619, Thrust = 8227080.17044208, Isp = 311.000003911686,
                    IspCurrent = 288.783758490671, MinThrottle = 0.361002936935094, KSPStage = 4, AllowShutdown = false
                },
                new Stage
                {
                    M0 = 138224.102979586, Mf = 31554.6610762891, Thrust = 934120.169945651, Isp = 348.000064517226,
                    IspCurrent = 228.526012939348, MinThrottle = 0.385389461457581, KSPStage = 1
                }
            };

            SolvesAgainAtTheHandover(nameof(Falcon9WithSRBS),
                new V3(-4450586.1613649148, -3387777.1061104261, 3050615.9472641465),
                new V3(247.04060855067507, -324.54186700561797, -5.8305065009617646E-07),
                new V3(-0.69859864900017787, -0.5316864130313963, 0.47882089018821716), 398600435436096, 6371000, stages,
                b => b.SetTarget(6551000, 6551000, 6551000, 0.499303792410538, 0, 0, 0, false, false, false)
                   .AerodynamicConstants(0.5, 30, 1.2494765593625, 7566.61914736748, new V3(0, 0, 7.2921151467069236E-05)), 3);
        }

        // PitchoverTests.ASingleStageHandsOverToGuidanceInItsOnlyStage: the Mainsail Tin Can's one stage from Kerbin's pad to
        // an 80 km circular orbit, the pitchover, the gravity turn and guidance in it
        [Fact]
        public void SingleStage()
        {
            const double KERBIN_R = 600000;
            const double PE_R = KERBIN_R + 80000;

            Stage[] stages =
            {
                new Stage
                {
                    M0 = 79699.9986022711, Mf = 15700.0014199451, Thrust = 1500000.09246676, Isp = 310.000018173591,
                    IspCurrent = 285.387620615011, MinThrottle = 0, KSPStage = 0
                }
            };

            SolvesAgainAtTheHandover(nameof(SingleStage),
                new V3(365592.912061998, -475862.737003702, -1017.92554628857),
                new V3(138.749920001822, 106.593409136045, 5.05460467277035E-06),
                new V3(0.608250428397881, -0.793743408918215, -0.00172494351863861), 3531600000000, KERBIN_R, stages,
                b => b.AerodynamicConstants(0.5, 19.6, 1.22497705725583, 6797.80562531277, new V3(0, 0, 0.000291570900559802))
                   .SetTarget(PE_R, PE_R, PE_R, 0, 0, 0, 0, false, false, false), 2);
        }
    }
}
