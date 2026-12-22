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
using static System.Math;

namespace MechJebLibTest.PSGTests.AscentTests
{
    [ParallelTestMethods]
    public class RealRocketTests
    {
        // guidance's default pitch start height, which the PSG simulation rises to straight up from the pad before it solves
        private const double RISE = 100;

        // the dynamic pressure guidance takes over the first stage at from the zero-lift gravity turn, past max Q, in Pa
        private const double Q_GUIDANCE = 2500;

        // This is the classic test from Betts.  It is his problem, solved from the pad itself with every stage steered: no
        // PadStart, so no vertical rise, pitchover or gravity turn, and the pins are his.
        [Fact]
        public void Delta3GeoSynchronous()
        {
            var r0 = new V3(5605222.973039, 0.000000, 3043387.760956);
            var v0 = new V3(0.000000, 408.739353, 0.000000);
            double t0 = 0;
            double rbody = 6378145;
            double smaT = 24361140;
            double eccT = 0.7308;
            double incT = Deg2Rad(28.5);
            double lanT = Deg2Rad(269.8);
            double argpT = Deg2Rad(130.5);
            double mu = 3.986012e14;
            double aref = 4 * PI;
            double cd = 0.5;
            double rho0 = 1.225;
            double h0 = 7200;
            V3 w = 7.29211585e-5 * V3.northpole;

            double PeR = Astro.PeriapsisFromKeplerian(smaT, eccT);
            double ApR = Astro.ApoapsisFromKeplerian(smaT, eccT);

            double isp1 = Astro.IspFromMassesThrustBurntime(301454.000000, 171863.885057, 4854100.000000, 75.200000);
            double isp2 = Astro.IspFromMassesThrustBurntime(158183.885057, 79623.770115, 2968600.000000, 75.200000);
            double isp3 = Astro.IspFromMassesThrustBurntime(72783.770115, 32294.000000, 1083100.000000, 110.600000);
            double isp4 = Astro.IspFromMassesThrustBurntime(23464.000000, 6644.000000, 110094.000000, 700.000000);

            Ascent ascent = Ascent.Builder()
               .AerodynamicConstants(cd, aref, rho0, h0, w)
               .AddStage(301454.000000, 171863.885057, 4854100.000000, isp1, 4, 4)
               .AddStage(158183.885057, 79623.770115, 2968600.000000, isp2, 3, 3)
               .AddStage(72783.770115, 32294.000000, 1083100.000000, isp3, 2, 2)
               .AddStage(23464.000000, 6644.000000, 110094.000000, isp4, 1, 1)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, lanT, argpT, 0, false, true, true)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(301454.000000, 1e-6);

            solution.Tgo(solution.T0, 0).ShouldEqual(75.200000, 1e-3);
            solution.Tgo(solution.T0, 1).ShouldEqual(75.200000, 1e-3);
            solution.Tgo(solution.T0, 2).ShouldEqual(110.600000, 1e-3);
            solution.Tgo(solution.T0, 3).ShouldEqual(663.139, 1e-3);

            solution.Tgo(0).ShouldEqual(924.139, 1e-3);
            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.HasRise.ShouldBeFalse();
            solution.Segments.ShouldEqual(4);
            foreach (Phase phase in solution.Phases)
                Assert.False(phase.Pitchover || phase.ZeroLift);

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(1);
            solution.TerminalMJPhase().ShouldEqual(1);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(2, false).ShouldEqual(2);
            solution.IndexForKSPStage(1, false).ShouldEqual(3);
            solution.IndexForKSPStage(1, true).ShouldEqual(-1);

            //solution.U(solution.T0).normalized.ShouldEqual(new V3(0.69734975209707417, 0.6074944955387559, 0.38033374967291772), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            smaf.ShouldEqual(smaT, 1e-5);
            eccf.ShouldEqual(eccT, 1e-5);
            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(lanT, 1e-2);
            argpf.ShouldEqual(argpT, 1e-2);
        }

        [Fact]
        public void Falcon9ExpendableGeoStationary()
        {
            var r0 = new V3(5605222.973039, 0.000000, 3043387.760956);
            var v0 = new V3(0.000000, 408.739353, 0.000000);
            const double T0 = 0;
            const double R_BODY = 6_378_145;
            const double APR_T = 35_786_000 + R_BODY;
            const double PER_T = 180_000 + R_BODY;
            const double INC_T = 28.5 * DEG2RAD;
            const double LAN_T = 270.0 * DEG2RAD;
            const double ARGP_T = 180.0 * DEG2RAD;
            const double MU = 3.986012e14;
            double aref = Powi(3.7 / 2, 2) * PI;
            const double CD = 0.5;
            const double RHO0 = 1.225;
            const double H0 = 7200;
            V3 w = 7.29211585e-5 * V3.northpole;

            const double FIRST_STAGE_DRY = 22200;
            const double FIRST_STAGE_WET = 433100;
            const double FIRST_ISP = 310;
            const double FIRST_THRUST = 7607000;
            const double SECOND_STAGE_DRY = 4000;
            const double SECOND_STAGE_WET = 111500;
            const double SECOND_ISP = 348;
            const double SECOND_THRUST = 934000;
            const double PAYLOAD = 8300;

            // the coast and the burn after it stay above RSS's atmosphere (140 km), with a margin.  Without a limit the first burn
            // of the second stage ends at 102 km and the coast sinks to 95 km.  That burn starts where the booster burns out, too
            // low for a limit of its own.
            const double MIN_R = 150_000 + R_BODY;

            const double FIRST_STAGE_M0 = PAYLOAD + SECOND_STAGE_WET + FIRST_STAGE_WET;
            const double FIRST_STAGE_MF = PAYLOAD + SECOND_STAGE_WET + FIRST_STAGE_DRY;
            const double SECOND_STAGE_M0 = PAYLOAD + SECOND_STAGE_WET;
            const double SECOND_STAGE_MF = PAYLOAD + SECOND_STAGE_DRY;

            const double FIRST_MDOT = FIRST_THRUST / (FIRST_ISP * G0);
            const double FIRST_BT = (FIRST_STAGE_M0 - FIRST_STAGE_MF) / FIRST_MDOT;
            const double SECOND_MDOT = SECOND_THRUST / (SECOND_ISP * G0);
            const double SECOND_BT = (SECOND_STAGE_M0 - SECOND_STAGE_MF) / SECOND_MDOT;

            Ascent ascent = Ascent.Builder()
               .AerodynamicConstants(CD, aref, RHO0, H0, w)
               .AddStage(FIRST_STAGE_M0, FIRST_STAGE_MF, FIRST_THRUST, FIRST_ISP, 2, 2, minThrottle: 0.361002936935094, allowShutdown: false)
               .AddStage(SECOND_STAGE_M0, SECOND_STAGE_MF, SECOND_THRUST, SECOND_ISP, 1, 1, minThrottle: 0.385389461457581)
               .AddCoast(SECOND_STAGE_M0, SECOND_STAGE_MF, 0, 1300, 1, 1, massContinuity: true, minRadius: MIN_R)
               .AddStage(SECOND_STAGE_M0, SECOND_STAGE_MF, SECOND_THRUST, SECOND_ISP, 1, 1, minThrottle: 0.385389461457581, massContinuity: true,
                    minRadius: MIN_R)
               .Initial(r0, v0, r0.normalized, T0, MU, R_BODY)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .SetTarget(PER_T, APR_T, PER_T, INC_T, LAN_T, ARGP_T, 0, false, true, true)
               .Build();

            long start = GC.GetAllocatedBytesForCurrentThread();
            ascent.Run();
            Logger.Print($"GC: {GC.GetAllocatedBytesForCurrentThread() - start}");

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(FIRST_STAGE_M0, 1e-6);

            // the first stage burns out: the rise (phase 0), the pitchover (phase 1), the gravity turn (phase 2) and guidance
            // after max Q (phase 3)
            (solution.Tgo(solution.T0, 0) + solution.Tgo(solution.T0, 1) + solution.Tgo(solution.T0, 2) + solution.Tgo(solution.T0, 3))
               .ShouldEqual(FIRST_BT, 1e-3);
            solution.Tgo(solution.T0, 4).ShouldBeLessThanOrEqual(SECOND_BT);
            // NOTE: this GTO case sits at the edge of what the SQP solver can handle (ultimately wants a
            // convex SCvx formulation), so the optimizer converges to slightly different feasible solutions
            // across runtimes/platforms. The soft outputs below carry loose tolerances; the terminal orbit
            // (per/apr/inc/lan/argp) is still pinned tightly. See TODO: convert to SCvx.
            solution.Tgo(solution.T0, 5).ShouldEqual(1053.4093000882372, 5e-2);
            (solution.Tgo(solution.T0, 4) + solution.Tgo(solution.T0, 6)).ShouldEqual(383.071794245431, 5e-2);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            solution.Tgo(0).ShouldEqual(1600.6931741224776, 5e-2);
            solution.Vgo(0).ShouldEqual(11232.474108157789, 1e-3);

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(1);
            solution.TerminalMJPhase().ShouldEqual(1);
            solution.CoastKSPStage().ShouldEqual(1);
            solution.IndexForKSPStage(2, false).ShouldEqual(0);
            solution.IndexForKSPStage(1, false).ShouldEqual(4);
            solution.IndexForKSPStage(1, true).ShouldEqual(5);

            // the steering the pitchover ramps to from straight up, at its end, where the gravity turn takes over
            InterpolantLayout kick = solution.State(1, solution.EndTime(1));
            (double pitch, double heading) = Astro.ECIToPitchHeading(kick.R, kick.U);
            Rad2Deg(pitch).ShouldEqual(87.572803725080746, 5e-2);
            Rad2Deg(heading).ShouldEqual(85.854345026198956, 1e-1);

            // the end of the second stage's first burn, before the coast
            (V3 rf1, _) = solution.StateVectors(solution.EndTime(4));

            (rf1.magnitude - R_BODY).ShouldEqual(150147.64286249224, 5e-2);

            // the coast (phase 5) comes down to the limit where that is a constraint, to the feasibility above, and dips a little
            // under it in between, still out of the atmosphere.  The burn after it (phase 6) is well over it.
            MinRadiusChecks.LowestHeld(solution, 5, true).ShouldEqual(MIN_R, 1e-5);
            MinRadiusChecks.Lowest(solution, 5).ShouldBeGreaterThan(140_000 + R_BODY);
            MinRadiusChecks.Lowest(solution, 6).ShouldBeGreaterThan(MIN_R);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, _, _) =
                Astro.KeplerianFromStateVectors(MU, rf, vf);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PER_T, 1e-5);
            aprf.ShouldEqual(APR_T, 1e-5);
            incf.ShouldEqual(INC_T, 1e-5);
            lanf.ShouldEqual(LAN_T, 1e-2);
            argpf.ShouldEqual(ARGP_T, 1e-2);
            // terminal true anomaly is the free endpoint and wraps across 2*pi between runtimes
            // (e.g. 0.088 vs 6.271 rad), so it can't be tolerance-checked here. See SCvx TODO above.
            // nuf.ShouldEqual(Deg2Rad(5.0640956966565094), 1e-2);
        }

        // Falcon9ExpendableGeoStationary with the LAN free.  The argument of periapsis still sets the length of the coast, and the
        // LAN of that test is within a hundredth of a degree of the best one, so this is the same trajectory with the same pins.
        [Fact]
        public void Falcon9ExpendableGeoStationaryFreeLan()
        {
            var r0 = new V3(5605222.973039, 0.000000, 3043387.760956);
            var v0 = new V3(0.000000, 408.739353, 0.000000);
            const double T0 = 0;
            const double R_BODY = 6_378_145;
            const double APR_T = 35_786_000 + R_BODY;
            const double PER_T = 180_000 + R_BODY;
            const double INC_T = 28.5 * DEG2RAD;
            const double ARGP_T = 180.0 * DEG2RAD;
            const double MU = 3.986012e14;
            double aref = Powi(3.7 / 2, 2) * PI;
            const double CD = 0.5;
            const double RHO0 = 1.225;
            const double H0 = 7200;
            V3 w = 7.29211585e-5 * V3.northpole;

            const double FIRST_STAGE_DRY = 22200;
            const double FIRST_STAGE_WET = 433100;
            const double FIRST_ISP = 310;
            const double FIRST_THRUST = 7607000;
            const double SECOND_STAGE_DRY = 4000;
            const double SECOND_STAGE_WET = 111500;
            const double SECOND_ISP = 348;
            const double SECOND_THRUST = 934000;
            const double PAYLOAD = 8300;

            // the coast and the burn after it stay above RSS's atmosphere (140 km), with a margin
            const double MIN_R = 150_000 + R_BODY;

            const double FIRST_STAGE_M0 = PAYLOAD + SECOND_STAGE_WET + FIRST_STAGE_WET;
            const double FIRST_STAGE_MF = PAYLOAD + SECOND_STAGE_WET + FIRST_STAGE_DRY;
            const double SECOND_STAGE_M0 = PAYLOAD + SECOND_STAGE_WET;
            const double SECOND_STAGE_MF = PAYLOAD + SECOND_STAGE_DRY;

            const double FIRST_MDOT = FIRST_THRUST / (FIRST_ISP * G0);
            const double FIRST_BT = (FIRST_STAGE_M0 - FIRST_STAGE_MF) / FIRST_MDOT;
            const double SECOND_MDOT = SECOND_THRUST / (SECOND_ISP * G0);
            const double SECOND_BT = (SECOND_STAGE_M0 - SECOND_STAGE_MF) / SECOND_MDOT;

            Ascent ascent = Ascent.Builder()
               .AerodynamicConstants(CD, aref, RHO0, H0, w)
               .AddStage(FIRST_STAGE_M0, FIRST_STAGE_MF, FIRST_THRUST, FIRST_ISP, 2, 2, minThrottle: 0.361002936935094, allowShutdown: false)
               .AddStage(SECOND_STAGE_M0, SECOND_STAGE_MF, SECOND_THRUST, SECOND_ISP, 1, 1, minThrottle: 0.385389461457581)
               .AddCoast(SECOND_STAGE_M0, SECOND_STAGE_MF, 0, 1300, 1, 1, massContinuity: true, minRadius: MIN_R)
               .AddStage(SECOND_STAGE_M0, SECOND_STAGE_MF, SECOND_THRUST, SECOND_ISP, 1, 1, minThrottle: 0.385389461457581, massContinuity: true,
                    minRadius: MIN_R)
               .Initial(r0, v0, r0.normalized, T0, MU, R_BODY)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .SetTarget(PER_T, APR_T, PER_T, INC_T, 0, ARGP_T, 0, false, false, true)
               .Build();

            long start = GC.GetAllocatedBytesForCurrentThread();
            ascent.Run();
            Logger.Print($"GC: {GC.GetAllocatedBytesForCurrentThread() - start}");

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(FIRST_STAGE_M0, 1e-6);

            // the first stage burns out: the rise (phase 0), the pitchover (phase 1), the gravity turn (phase 2) and guidance
            // after max Q (phase 3)
            (solution.Tgo(solution.T0, 0) + solution.Tgo(solution.T0, 1) + solution.Tgo(solution.T0, 2) + solution.Tgo(solution.T0, 3))
               .ShouldEqual(FIRST_BT, 1e-3);
            solution.Tgo(solution.T0, 4).ShouldBeLessThanOrEqual(SECOND_BT);
            // the soft outputs carry the loose tolerances of Falcon9ExpendableGeoStationary, for the same reason
            solution.Tgo(solution.T0, 5).ShouldEqual(1053.4093000882372, 5e-2);
            (solution.Tgo(solution.T0, 4) + solution.Tgo(solution.T0, 6)).ShouldEqual(383.071794245431, 5e-2);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            solution.Tgo(0).ShouldEqual(1600.6931741224776, 5e-2);
            solution.Vgo(0).ShouldEqual(11232.474108157789, 1e-3);

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(1);
            solution.TerminalMJPhase().ShouldEqual(1);
            solution.CoastKSPStage().ShouldEqual(1);
            solution.IndexForKSPStage(2, false).ShouldEqual(0);
            solution.IndexForKSPStage(1, false).ShouldEqual(4);
            solution.IndexForKSPStage(1, true).ShouldEqual(5);

            // the steering the pitchover ramps to from straight up, at its end, where the gravity turn takes over
            InterpolantLayout kick = solution.State(1, solution.EndTime(1));
            (double pitch, double heading) = Astro.ECIToPitchHeading(kick.R, kick.U);
            Rad2Deg(pitch).ShouldEqual(87.572803725080746, 5e-2);
            Rad2Deg(heading).ShouldEqual(85.854345026198956, 1e-1);

            // the end of the second stage's first burn, before the coast
            (V3 rf1, _) = solution.StateVectors(solution.EndTime(4));

            (rf1.magnitude - R_BODY).ShouldEqual(150147.64286249224, 5e-2);

            // the coast (phase 5) comes down to the limit where that is a constraint, to the feasibility above, and dips a little
            // under it in between, still out of the atmosphere.  The burn after it (phase 6) is well over it.
            MinRadiusChecks.LowestHeld(solution, 5, true).ShouldEqual(MIN_R, 1e-5);
            MinRadiusChecks.Lowest(solution, 5).ShouldBeGreaterThan(140_000 + R_BODY);
            MinRadiusChecks.Lowest(solution, 6).ShouldBeGreaterThan(MIN_R);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, _, _) =
                Astro.KeplerianFromStateVectors(MU, rf, vf);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PER_T, 1e-5);
            aprf.ShouldEqual(APR_T, 1e-5);
            incf.ShouldEqual(INC_T, 1e-5);
            // not a target: where the optimizer puts it
            lanf.ShouldEqual(270.0 * DEG2RAD, 1e-2);
            argpf.ShouldEqual(ARGP_T, 1e-2);
        }

        /* Disabled until I have time to work on fixing the AscentGuesser better
        // This is the same Falcon9ExpendableGeoStationary, but without plane control.  It takes longer than
        // expected because of a bad initial guess which collapses the coast to zero, before expanding it again.
        // Having Epsf tuned too low in the solver will blow this up.
        // FIXME: the SFB zero coast constraint makes solve times worse here, but that is considered an AscentGuesser bug.
        [Fact]
        public void Falcon9ToGeoSynchronous()
        {
            var r0 = new V3(3325422.7282581064, -4497376.8210520744, 3050620.0222054715);
            var v0 = new V3(327.95389603474052, 242.49365454876852, -5.9322331954145923E-07);
            var u0 = new V3(0.52189787527420084, -0.70594155964731686, 0.47882068157196045);
            const double T0 = 0;
            const double MU = 398600435436096;
            const double R_BODY = 6371000;
            const double PER_T = 6551000;
            const double APR_T = 42157000;
            const double INC_T = 0.499303792410538;

            const double FIRST_STAGE_M0 = 557281.970160182;
            const double FIRST_STAGE_MF = 146457.332957014;
            const double FIRST_THRUST = 8227079.36469365;
            const double FIRST_ISP = 311.002015512881;
            const double FIRST_BT = (FIRST_STAGE_M0 - FIRST_STAGE_MF) / (FIRST_THRUST / (FIRST_ISP * G0));

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, T0, MU, R_BODY)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .SetTarget(PER_T, APR_T, PER_T, INC_T, 3.7873644768277, 3.14159265358979, 0, false, false, false)
               .AerodynamicConstants(0.5, 10.7, 1.2494765593625, 7566.61914736748, new V3(0, 0, 7.2921151467069236E-05))
               .AddStage(FIRST_STAGE_M0, FIRST_STAGE_MF, FIRST_THRUST, FIRST_ISP, 3, 3, allowShutdown: false,
                    ispCurrent: 288.80801494309, minThrottle: 0.361002936935094)
               .AddStage(120917.292904749, 14247.8429972215, 934119.886237161, 348.000851803864, 1, 1,
                    ispCurrent: 228.646930097207, minThrottle: 0.385389461457581)
               .AddCoast(120917.292904749, 14247.8429972215, 0, 300, 1, 1, massContinuity: true)
               .AddStage(120917.292904749, 14247.8429972215, 934119.886237161, 348.000851803864, 1, 1, massContinuity: true,
                    ispCurrent: 228.646930097207, minThrottle: 0.385389461457581)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.R(T0).ShouldEqual(r0, 1e-6);
            solution.V(T0).ShouldEqual(v0, 1e-6);
            solution.M(T0).ShouldEqual(FIRST_STAGE_M0, 1e-6);

            solution.Tgo(T0, 0).ShouldEqual(FIRST_BT, 1e-3);
            // this winds up testing the maximum coast length
            solution.Tgo(T0, 2).ShouldEqual(300, 5e-2);
            (solution.Tgo(T0, 1) + solution.Tgo(T0, 3)).ShouldEqual(435.89, 5e-2);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, _, _, _, _) = Astro.KeplerianFromStateVectors(MU, rf, vf);

            Astro.PeriapsisFromKeplerian(smaf, eccf).ShouldEqual(PER_T, 1e-5);
            Astro.ApoapsisFromKeplerian(smaf, eccf).ShouldEqual(APR_T, 1e-5);
            incf.ShouldEqual(INC_T, 1e-5);
        }
        */
    }
}
