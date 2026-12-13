/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PSGTests.AscentTests
{
    [ParallelTestMethods]
    public class TheStandardTests
    {
        // guidance's default pitch start height, which the PSG simulation rises to straight up from the pad before it solves
        private const double RISE = 100;

        // the dynamic pressure guidance takes over the first stage at from the zero-lift gravity turn, past max Q, in Pa
        private const double Q_GUIDANCE = 2500;

        // Carnasa's TheStandard rocket (ish).
        // This tests optimality of a burn-optimizedBurn-coast-burn with all stages guided with periapsis attachment, in an
        // atmosphere from the pad: the first stage flies the pitchover and the zero-lift gravity turn
        [Fact]
        public void TheStandardGuidedUpperPeriapsis()
        {
            var r0 = new V3(-521765.111703417, -5568874.59934707, 3050608.87783524);
            var v0 = new V3(406.088016257895, -38.0495807832894, 0.000701038889818476);
            var u0 = new V3(-0.0820737379089317, -0.874094973679233, 0.478771328926086);
            double t0 = 0;
            double mu = 3.986004418e+14;
            double rbody = 6.371e+6;

            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 10e+6;
            double incT = Deg2Rad(28.608);

            double thrust1 = Astro.ThrustFromMassesIspBurntime(49119.7842689869, 7114.2513992454, 288.000034332275, 170.308460385726);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(2848.62586760223, 1363.71123994759, 270.15767003304, 116.391834883409);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(678.290157913434, 177.582604389742, 230.039271734103, 53.0805126571005);

            double aref = 10;
            const double CD = 0.5;
            const double RHO0 = 1.225;
            const double H0 = 7200;
            V3 w = 7.29211585e-5 * V3.northpole;

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .AerodynamicConstants(CD, aref, RHO0, H0, w)
               .SetTarget(PeR, ApR, PeR, incT, 0, 0, 0, true, false, false)
               .AddStage(49119.7842689869, 7114.2513992454, thrust1, 288.000034332275, 3, 3)
               .AddStage(2848.62586760223, 1363.71123994759, thrust2, 270.15767003304, 1, 1)
               .AddCoast(678.290157913434, 678.290157913434, 0, 450, 1, 1)
               .AddStage(678.290157913434, 177.582604389742, thrust3, 230.039271734103, 0, 0, allowShutdown: false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            solution.Vgo(t0).ShouldEqual(10520.726466244851, 1e-3);

            // the rise, then the pitchover, the gravity turn, guidance after max Q, the burn, the coast and the last burn
            solution.Tgo(solution.T0, 0).ShouldBePositive();
            solution.Tgo(solution.T0, 1).ShouldBePositive();
            solution.Tgo(solution.T0, 2).ShouldBePositive();
            solution.Tgo(solution.T0, 3).ShouldBePositive();
            solution.Tgo(solution.T0, 4).ShouldBePositive();
            solution.Tgo(solution.T0, 5).ShouldEqual(132.20660456817319, 1e-3);
            solution.Tgo(solution.T0, 6).ShouldBePositive();

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(0);
            solution.CoastKSPStage().ShouldEqual(1);
            solution.IndexForKSPStage(3, false).ShouldEqual(0);
            solution.IndexForKSPStage(2, false).ShouldEqual(4);
            solution.IndexForKSPStage(1, false).ShouldEqual(4);
            solution.IndexForKSPStage(0, false).ShouldEqual(6);
            solution.IndexForKSPStage(1, true).ShouldEqual(5);

            // pitchover-gravity turn-guided booster-burn-coast-burn: the coast sits between the burns before it and the last
            // stage, and nothing is unguided
            solution.CoastIndex().ShouldEqual(5);
            solution.TerminalIndex().ShouldEqual(6);
            for (int p = 0; p < solution.Segments; p++)
            {
                Assert.Equal(p == 5, solution.CoastPhase(p));
                solution.Unguided((solution.StartTime(p) + solution.EndTime(p)) / 2).ShouldBeFalse();
            }

            // the delta-v left in each phase adds up to the delta-v to go
            double dv = 0;
            for (int p = 0; p < solution.Segments; p++)
                dv += solution.DV(t0, p);
            dv.ShouldEqual(solution.Vgo(t0), 1e-9);

            // guidance takes over at the top of the rise, on the pitchover's steering
            (V3 u, _) = solution.InertialGuidance(1, solution.StartTime(1), 0);
            u.ShouldEqual(solution.U(solution.StartTime(1)).normalized, 1e-12);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(t0).ShouldEqual(r0, 1e-6);
            solution.V(t0).ShouldEqual(v0, 1e-6);
            solution.M(t0).ShouldEqual(49119.7842689869, 1e-6);
            // the steering the pitchover ramps to from straight up, at its end, where the gravity turn takes over
            solution.State(1, solution.EndTime(1)).U.normalized.ShouldEqual(new V3(-0.034944188798444797, -0.87426038413549878, 0.48419798058280772), 1e-2);

            smaf.ShouldEqual(11463499.98898875, 1e-4);
            eccf.ShouldEqual(0.4280978753095433, 1e-4);
            incf.ShouldEqual(incT, 1e-4);
            lanf.ShouldEqual(3.0518417856716988, 1e-2);
            argpf.ShouldEqual(1.8875616808057618, 1e-2);
            tanof.ShouldBeZeroRadians(1e-2);
        }

        // Carnasa's TheStandard rocket (ish).
        // This tests optimality of a burn-optimizedBurn-coast-burn with all stages guided with free attachment, in an
        // atmosphere from the pad: the first stage flies the pitchover and the zero-lift gravity turn
        [Fact]
        public void TheStandardGuidedUpperFree()
        {
            var r0 = new V3(-521765.111703417, -5568874.59934707, 3050608.87783524);
            var v0 = new V3(406.088016257895, -38.0495807832894, 0.000701038889818476);
            var u0 = new V3(-0.0820737379089317, -0.874094973679233, 0.478771328926086);
            double t0 = 0;
            double mu = 3.986004418e+14;
            double rbody = 6.371e+6;

            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 10e+6;
            double incT = Deg2Rad(28.608);

            const double OPTIMUMVGO = 10520.291182433803;

            double thrust1 = Astro.ThrustFromMassesIspBurntime(49119.7842689869, 7114.2513992454, 288.000034332275, 170.308460385726);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(2848.62586760223, 1363.71123994759, 270.15767003304, 116.391834883409);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(678.290157913434, 177.582604389742, 230.039271734103, 53.0805126571005);

            double aref = 10;
            const double CD = 0.5;
            const double RHO0 = 1.225;
            const double H0 = 7200;
            V3 w = 7.29211585e-5 * V3.northpole;

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .AerodynamicConstants(CD, aref, RHO0, H0, w)
               .SetTarget(PeR, ApR, PeR, incT, 0, 0, 0, false, false, false)
               .AddStage(49119.7842689869, 7114.2513992454, thrust1, 288.000034332275, 3, 3)
               .AddStage(2848.62586760223, 1363.71123994759, thrust2, 270.15767003304, 1, 1)
               .AddCoast(678.290157913434, 678.290157913434, 0, 450, 1, 1)
               .AddStage(678.290157913434, 177.582604389742, thrust3, 230.039271734103, 0, 0, allowShutdown: false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            // the rise, then the pitchover, the gravity turn, guidance after max Q, the burn, the coast and the last burn
            solution.Tgo(solution.T0, 0).ShouldBePositive();
            solution.Tgo(solution.T0, 1).ShouldBePositive();
            solution.Tgo(solution.T0, 2).ShouldBePositive();
            solution.Tgo(solution.T0, 3).ShouldBePositive();
            solution.Tgo(solution.T0, 4).ShouldBePositive();
            solution.Tgo(solution.T0, 5).ShouldEqual(113.55781675528476, 1e-2);
            solution.Tgo(solution.T0, 6).ShouldBePositive();

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(0);
            solution.CoastKSPStage().ShouldEqual(1);
            solution.IndexForKSPStage(3, false).ShouldEqual(0);
            solution.IndexForKSPStage(2, false).ShouldEqual(4);
            solution.IndexForKSPStage(1, false).ShouldEqual(4);
            solution.IndexForKSPStage(0, false).ShouldEqual(6);
            solution.IndexForKSPStage(1, true).ShouldEqual(5);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(t0).ShouldEqual(r0, 1e-6);
            solution.V(t0).ShouldEqual(v0, 1e-6);
            solution.M(t0).ShouldEqual(49119.7842689869, 1e-6);
            solution.Vgo(t0).ShouldEqual(OPTIMUMVGO, 1e-2);
            // the steering the pitchover ramps to from straight up, at its end, where the gravity turn takes over
            solution.State(1, solution.EndTime(1)).U.normalized.ShouldEqual(new V3(-0.034926822659073979, -0.87425704468324017, 0.48420526316911144), 1e-2);

            smaf.ShouldEqual(11463499.98898875, 1e-4);
            eccf.ShouldEqual(0.4280978753095433, 1e-4);
            incf.ShouldEqual(incT, 1e-4);
            lanf.ShouldEqual(3.0522295946993867, 1e-2);
            argpf.ShouldEqual(1.8398597587490402, 1e-2);
            tanof.ShouldEqual(0.029506513938294177, 1e-2);
        }

        // Carnasa's TheStandard rocket.
        // This tests optimality of a burn-optimizedBurn-coast-burn with all stages guided with periapsis attachment
        // optimum:  ctmin: 236.563629014638 dvmin: 9673.89237593156
        [Fact]
        public void TheStandardPeriapsis()
        {
            var r0 = new V3(-521765.111703417, -5568874.59934707, 3050608.87783524);
            var v0 = new V3(406.088016257895, -38.0495807832894, 0.000701038889818476);
            var u0 = new V3(-0.0820737379089317, -0.874094973679233, 0.478771328926086);
            double t0 = 0;
            double mu = 3.986004418e+14;
            double rbody = 6.371e+6;

            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 10e+6;
            double incT = Deg2Rad(28.608);

            double thrust1 = Astro.ThrustFromMassesIspBurntime(49119.7842689869, 7114.2513992454, 288.000034332275, 170.308460385726);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(2848.62586760223, 1363.71123994759, 270.15767003304, 116.391834883409);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(678.290157913434, 177.582604389742, 230.039271734103, 53.0805126571005);

            double aref = 10;
            const double CD = 0.5;
            const double RHO0 = 1.225;
            const double H0 = 7200;
            V3 w = 7.29211585e-5 * V3.northpole;

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .AerodynamicConstants(aref, CD, RHO0, H0, w)
               .SetTarget(PeR, ApR, PeR, incT, 0, 0, 0, true, false, false)
               .AddStage(49119.7842689869, 7114.2513992454, thrust1, 288.000034332275, 3, 3)
               .AddStage(2848.62586760223, 1363.71123994759, thrust2, 270.15767003304, 1, 1)
               .AddCoast(678.290157913434, 678.290157913434, 0, 450, 1, 1)
               .AddStage(678.290157913434, 177.582604389742, thrust3, 230.039271734103, 0, 0, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            // the rise, then the pitchover, the gravity turn, guidance after max Q, the burn, the coast and the last burn
            solution.Tgo(solution.T0, 0).ShouldBePositive();
            solution.Tgo(solution.T0, 1).ShouldBePositive();
            solution.Tgo(solution.T0, 2).ShouldBePositive();
            solution.Tgo(solution.T0, 3).ShouldBePositive();
            solution.Tgo(solution.T0, 4).ShouldBePositive();
            solution.Tgo(solution.T0, 5).ShouldEqual(133.49395628020631, 1e-2);
            solution.Tgo(solution.T0, 6).ShouldBePositive();

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(0);
            solution.CoastKSPStage().ShouldEqual(1);
            solution.IndexForKSPStage(3, false).ShouldEqual(0);
            solution.IndexForKSPStage(2, false).ShouldEqual(4);
            solution.IndexForKSPStage(1, false).ShouldEqual(4);
            solution.IndexForKSPStage(0, false).ShouldEqual(6);
            solution.IndexForKSPStage(1, true).ShouldEqual(5);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(t0).ShouldEqual(r0, 1e-6);
            solution.V(t0).ShouldEqual(v0, 1e-6);
            solution.M(t0).ShouldEqual(49119.7842689869, 1e-6);
            solution.Vgo(t0).ShouldEqual(10521.492236990627, 1e-3);
            // the steering the pitchover ramps to from straight up, at its end, where the gravity turn takes over
            solution.State(1, solution.EndTime(1)).U.normalized.ShouldEqual(new V3(-0.034956656361661946, -0.8742549927031612, 0.4842068152242473), 1e-2);

            smaf.ShouldEqual(11463499.98898875, 1e-4);
            eccf.ShouldEqual(0.4280978753095433, 1e-4);
            incf.ShouldEqual(incT, 1e-4);
            lanf.ShouldEqual(3.0522581288166224, 1e-2);
            argpf.ShouldEqual(1.8884119834673605, 1e-2);
            tanof.ShouldBeZeroRadians(1e-3);
        }

        // tests an unguided upper stage that is allowed to shutdown
        [Fact]
        public void TheStandardPeriapsisUpperStageShutdown()
        {
            var r0 = new V3(-521765.111703417, -5568874.59934707, 3050608.87783524);
            var v0 = new V3(406.088016257895, -38.0495807832894, 0.000701038889818476);
            var u0 = new V3(-0.0820737379089317, -0.874094973679233, 0.478771328926086);
            double t0 = 0;
            double mu = 3.986004418e+14;
            double rbody = 6.371e+6;

            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 10e+6;
            double incT = Deg2Rad(28.608);

            double thrust1 = Astro.ThrustFromMassesIspBurntime(49119.7842689869, 7114.2513992454, 288.000034332275, 170.308460385726);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(2848.62586760223, 1363.71123994759, 270.15767003304, 116.391834883409);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(678.290157913434, 177.582604389742, 230.039271734103, 53.0805126571005);

            double aref = 10;
            const double CD = 0.5;
            const double RHO0 = 1.225;
            const double H0 = 7200;
            V3 w = 7.29211585e-5 * V3.northpole;

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .AerodynamicConstants(aref, CD, RHO0, H0, w)
               .SetTarget(PeR, ApR, PeR, incT, 0, 0, 0, true, false, false)
               .AddStage(49119.7842689869, 7114.2513992454, thrust1, 288.000034332275, 3, 3)
               .AddStage(2848.62586760223, 1363.71123994759, thrust2, 270.15767003304, 1, 1)
               .AddCoast(678.290157913434, 678.290157913434, 0, 450, 1, 1)
               .AddStage(678.290157913434, 177.582604389742, thrust3, 230.039271734103, 0, 0, true)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();


            // the rise, then the pitchover, the gravity turn, guidance after max Q, the burn, the coast and the last burn
            solution.Tgo(solution.T0, 0).ShouldBePositive();
            solution.Tgo(solution.T0, 1).ShouldBePositive();
            solution.Tgo(solution.T0, 2).ShouldBePositive();
            solution.Tgo(solution.T0, 3).ShouldBePositive();
            solution.Tgo(solution.T0, 4).ShouldBePositive();
            solution.Tgo(solution.T0, 5).ShouldEqual(129.02553220733529, 1e-2);
            solution.Tgo(solution.T0, 6).ShouldBePositive();

            solution.OptimizeKSPStage().ShouldEqual(0);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(0);
            solution.CoastKSPStage().ShouldEqual(1);
            solution.IndexForKSPStage(3, false).ShouldEqual(0);
            solution.IndexForKSPStage(2, false).ShouldEqual(4);
            solution.IndexForKSPStage(1, false).ShouldEqual(4);
            solution.IndexForKSPStage(0, false).ShouldEqual(6);
            solution.IndexForKSPStage(1, true).ShouldEqual(5);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(t0).ShouldEqual(r0, 1e-6);
            solution.V(t0).ShouldEqual(v0, 1e-6);
            solution.M(t0).ShouldEqual(49119.7842689869, 1e-6);
            solution.Vgo(t0).ShouldEqual(10522.372680006591, 1e-3);
            // the steering the pitchover ramps to from straight up, at its end, where the gravity turn takes over
            solution.State(1, solution.EndTime(1)).U.normalized.ShouldEqual(new V3(-0.035015181620089035, -0.87425154702818664, 0.48420880782461467), 1e-2);

            smaf.ShouldEqual(11463499.98898875, 1e-4);
            eccf.ShouldEqual(0.4280978753095433, 1e-4);
            incf.ShouldEqual(incT, 1e-4);
            lanf.ShouldEqual(3.0523219247921891, 1e-2);
            argpf.ShouldEqual(1.8791070027965722, 1e-2);
            tanof.ShouldBeZeroRadians(1e-3);
        }
    }
}
