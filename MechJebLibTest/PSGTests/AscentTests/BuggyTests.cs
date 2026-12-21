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
    // test from buggy rockets that people have given me
    [ParallelTestMethods]
    public class BuggyTests
    {
        // guidance's default pitch start height, which the PSG simulation rises to straight up from the pad before it solves
        private const double RISE = 100;

        // the dynamic pressure guidance takes over the first stage at from the zero-lift gravity turn, past max Q, in Pa
        private const double Q_GUIDANCE = 2500;

        // Very short burn time suborbital rocket that had trouble with a high altitude convergence
        // Tested against N=20, eps=0
        [Fact]
        public void ExtremeSuborbitalCoast()
        {
            var r0 = new V3(-4821814.88567718, 2840684.21567451, 3044792.18285841);
            var v0 = new V3(-207.145959092742, -351.61231101642, -6.44113221332937E-06);
            var u0 = new V3(-0.756795136086477, 0.44594494863847, 0.477906107902527);
            double t0 = 0;
            double mu = 398600435436096;
            double rbody = 6371010;
            double attR = rbody + 250000;

            double thrust1 = Astro.ThrustFromMassesIspBurntime(23796.5132378765, 3243.62653856172, 241.889217870454, 127.294984318196);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(438.273627540912, 200.596948133534, 220.000025355962, 5.82703026766676);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(124.617032384849, 59.7961198192007, 220.000054043093, 5.82703000157093);
            double thrust4 = Astro.ThrustFromMassesIspBurntime(41.1652332654921, 19.558262410276, 220.00004748658, 5.82703000157093);

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .SetTarget(attR, attR, attR, 0.498274048151861, 0, 0, 0, true, false, false)
               .AddStage(23796.5132378765, 3243.62653856172, thrust1, 241.889217870454, 4, 4)
               .AddCoast(438.273627540912, 438.273627540912, 0, 450, 3, 3)
               .AddStage(438.273627540912, 200.596948133534, thrust2, 220.000025355962, 2, 2, true, false)
               .AddStage(124.617032384849, 59.7961198192007, thrust3, 220.000054043093, 1, 1, true, false)
               .AddStage(41.1652332654921, 19.558262410276, thrust4, 220.00004748658, 0, 0, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");

            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-4);

            solution.Tgo(solution.T0, 0).ShouldEqual(118.31907500900883, 1e-2);
            solution.Tgo(solution.T0, 1).ShouldEqual(208.65944623583906, 1e-1);
            solution.Tgo(solution.T0, 2).ShouldEqual(5.8270302676667614, 1e-6);
            solution.Tgo(solution.T0, 3).ShouldEqual(5.8270300015709351, 1e-6);
            solution.Tgo(solution.T0, 4).ShouldEqual(5.8270300015709351, 1e-6);

            // the booster before the coast gets the precise shutdown, not the coast
            solution.OptimizeKSPStage().ShouldEqual(4);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(0);
            solution.CoastKSPStage().ShouldEqual(3);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(2);
            solution.IndexForKSPStage(2, false).ShouldEqual(2);
            solution.IndexForKSPStage(1, false).ShouldEqual(3);
            solution.IndexForKSPStage(0, false).ShouldEqual(4);
            solution.IndexForKSPStage(3, true).ShouldEqual(1);
        }

        // A suborbital Thor that had convergence issues on the pad
        // Tested against N=20, eps=0
        [Fact]
        public void SubOrbitalThor()
        {
            var r0 = new V3(1470817.12150277, -5396417.72296515, 3050610.07863681);
            var v0 = new V3(393.513790634158, 107.250777770179, 0.00161788515083675);
            var u0 = new V3(0.23076841882078, -0.846631607518583, 0.47954249382019);
            double t0 = 0;
            double mu = 398600435436096;
            double rbody = 6371000;

            double incT = 0.499303792410538;

            double thrust1 = Astro.ThrustFromMassesIspBurntime(52831.1138786043, 6373.37509359599, 287.450291861922, 187.198692023839);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(2517.01227921406, 738.314292468521, 270.157637827755, 139.419410735907);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(81.5125042572618, 74.8691843417473, 250.000044703484, 0.678632409425986);

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .SetTarget(6556000, 6557000, 6556000, 0.499303792410538, 0, 0, 0, true, false, false)
               .AddStage(52831.1138786043, 6373.37509359599, thrust1, 287.450291861922, 3, 3, allowShutdown: false)
               .AddStage(2517.01227921406, 738.314292468521, thrust2, 270.157637827755, 1, 1, allowShutdown: false)
               .AddStage(81.5125042572618, 74.8691843417473, thrust3, 250.000044703484, 0, 0, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // all fixed burn time stages with no coast, so no stage needs a precise shutdown
            solution.OptimizeKSPStage().ShouldEqual(-1);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(0);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(3, false).ShouldEqual(0);
            solution.IndexForKSPStage(2, false).ShouldEqual(1);
            solution.IndexForKSPStage(1, false).ShouldEqual(1);
            solution.IndexForKSPStage(0, false).ShouldEqual(2);
            solution.IndexForKSPStage(0, true).ShouldEqual(-1);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(t0).ShouldEqual(r0, 1e-6);
            solution.V(t0).ShouldEqual(v0, 1e-6);
            solution.M(t0).ShouldEqual(52831.1138786043, 1e-6);
            solution.Vgo(t0).ShouldEqual(9419.6763414588168, 1e-9);
            solution.U(t0).ShouldEqual(new V3(0.75137961801287534, -0.53341140218376049, 0.38845970917867412).normalized, 1e-2);

            smaf.ShouldEqual(8404523.5714891925, 1e-2);
            eccf.ShouldEqual(0.21994388566652009, 1e-1);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(3.4079327119886518, 1e-2);
            argpf.ShouldEqual(1.7698684967908385, 2e-2);
            ClampPi(tanof).ShouldBeZero(1e-6);
        }

        [Fact]
        // this is a buggy rocket, not an actual delta4 heavy, but it is being used to test that
        // some of the worst possible targets still converge.
        // TODO: synch back up with PVG numbers
        private void BuggyDelta4ExtremelyHeavy()
        {
            var r0 = new V3(5591854.96465599, 126079.439022067, 3050616.55737457);
            var v0 = new V3(-9.1936944030452, 407.764494724287, 0.000353003400966649);
            var u0 = new V3(0.877712545724556, 0.0197197822130759, 0.478781640529633);
            double t0 = 0;
            double mu = 398600435436096;
            double rbody = 6371000;

            double decmass = 2403; // can be decreased to add more payload

            double thrust1 = Astro.ThrustFromMassesIspBurntime(731995.326793174 - decmass, 328918.196876464 - decmass, 408.091742854086, 159.080051443926);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(268744.821741949 - decmass, 168530.570801559 - decmass, 408.091702159863, 118.652885602609);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(40763.8839289468 - decmass, 13796.4420050909 - decmass, 465.500076480742, 1118.13132581707);

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .SetTarget(6571000, 6571000, 6571000, 0.558505360638185, 0, 0, 0.349065850398866, true, false, false)
               .AddStage(731995.326793174 - decmass, 328918.196876464 - decmass, thrust1, 408.091742854086, 4, 4)
               .AddStage(268744.821741949 - decmass, 168530.570801559 - decmass, thrust2, 408.091702159863, 2, 2)
               .AddStage(40763.8839289468 - decmass, 13796.4420050909 - decmass, thrust3, 465.500076480742, 1, 1)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");

            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(1);
            solution.TerminalMJPhase().ShouldEqual(1);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(2, false).ShouldEqual(1);
            solution.IndexForKSPStage(1, false).ShouldEqual(2);
            solution.IndexForKSPStage(0, false).ShouldEqual(-1);
            solution.IndexForKSPStage(1, true).ShouldEqual(-1);
        }

        // TODO: synch back up with PVG values
        [Fact]
        private void BiggerEarlyRocketMaybe()
        {
            var r0 = new V3(-4230937.57027061, -3658393.88789034, 3050613.04457008);
            var v0 = new V3(266.772640873606, -308.526291373473, 0.00117499917444357);
            var u0 = new V3(-0.664193346276844, -0.574214958863673, 0.478669494390488);
            double t0 = 0;
            double mu = 398600435436096;
            double rbody = 6371000;

            double thrust1 = Astro.ThrustFromMassesIspBurntime(51814.6957082437, 12381.5182945184, 277.252333393375, 139.843831752395);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(9232.92402212159, 887.216491554419, 252.019434034823, 529.378964006269);

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, rbody)
               .SetTarget(6621000, 6623000, 6621000, 0.558505360638185, 0, 0, 0.349065850398866, false, false, false)
               .AddStage(51814.6957082437, 12381.5182945184, thrust1, 277.252333393375, 2, 2)
               .AddStage(9232.92402212159, 887.216491554419, thrust2, 252.019434034823, 1, 1)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");

            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(1);
            solution.TerminalMJPhase().ShouldEqual(1);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(2, false).ShouldEqual(0);
            solution.IndexForKSPStage(1, false).ShouldEqual(1);
            solution.IndexForKSPStage(0, false).ShouldEqual(-1);
            solution.IndexForKSPStage(1, true).ShouldEqual(-1);
        }

        [Fact]
        // This tests a 4 stage rocket that only needs 2 stages to orbit
        // TODO: get numbers from PVG
        private void FourStagesNeedsTwo()
        {
            double thrust1 = Astro.ThrustFromMassesIspBurntime(176568.069166482, 33739.9978121645, 294.100105371403, 150.314019929573);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(22640.1444759873, 7657.9646078915, 427.000116464637, 470.292183477623);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(5155.6086446711, 1421.59054825615, 427.000111546093, 234.42243240551);
            double thrust4 = Astro.ThrustFromMassesIspBurntime(529.255624515231, 306.288652498034, 279.000062751027, 17.4300000004006);

            Ascent ascent = Ascent.Builder()
               .Initial(new V3(-2750001.81262551, -4870536.29021665, 3050610.57762817), new V3(355.169076284135, -200.527924207868, -0.00280072807318912), new V3(-0.431553114381181, -0.764704888551875, 0.478527367115021), 0, 398600435436096, 6371000)
               .SetTarget(6551000, 6551000, 6551000, 0.499303792410538, 0, 0, 0, false, false, false)
                //.SetTarget(8051000, 8051000, 8051000, 0.499303792410538, 0, 0, false, false)
               .AddStage(176568.069166482, 33739.9978121645, thrust1, 294.100105371403, 7, 7)
               .AddStage(22640.1444759873, 7657.9646078915, thrust2, 427.000116464637, 4, 4)
               .AddStage(5155.6086446711, 1421.59054825615, thrust3, 427.000111546093, 2, 2)
               .AddStage(529.255624515231, 306.288652498034, thrust4, 279.000062751027, 0, 0)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");

            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            solution.Tgo(0, 0).ShouldEqual(150.314019929573, 1e-4);
            solution.Tgo(0, 1).ShouldEqual(399.27103168733788, 1e-3);
            solution.Tgo(0, 2).ShouldBeZero(1e-2);
            solution.Tgo(0, 3).ShouldBeZero(1e-2);

            solution.TerminalKSPStage().ShouldEqual(4);
            solution.OptimizeKSPStage().ShouldEqual(4);
            solution.TerminalMJPhase().ShouldEqual(4);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(7, false).ShouldEqual(0);
            solution.IndexForKSPStage(4, false).ShouldEqual(1);
            // the stages after the terminal stage are pruned (skipped), so guidance has no phase to fly in them
            solution.Skip(2).ShouldBeTrue();
            solution.Skip(3).ShouldBeTrue();
            solution.IndexForKSPStage(2, false).ShouldEqual(-1);
            solution.IndexForKSPStage(0, false).ShouldEqual(-1);
            solution.IndexForKSPStage(0, true).ShouldEqual(-1);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
        }

        // Tests a 3 stage rocket with a solid upper stage after a coast, where the user flips the upper stage to unguided in the UI.
        // This threw an exception in bootstrapping the old solution.
        [Fact]
        private void MakingUpperStageUnguided()
        {
            const double PER = 7571000;

            double thrust1 = Astro.ThrustFromMassesIspBurntime(176568.069166482, 33739.9978121645, 294.100108674295, 150.314019929573);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(22640.1444759873, 7657.9646078915, 427.000108671115, 470.292183477623);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(529.255624515231, 306.288652498034, 279.000106442456, 17.4300000004006);

            Ascent ascent = Ascent.Builder()
               .Initial(new V3(-3255967.18116409, -4547891.60302231, 3050610.57695918), new V3(331.637492561945, -237.428880310986, 7.25192369772431E-06), new V3(-0.511086312614353, -0.713789180806743, 0.478848457336426), 0, 398600435436096, 6371000)
               .SetTarget(PER, 6371000, PER, 0.499303792410538, 0, 0, 0, false, false, false)
               .AddStage(176568.069166482, 33739.9978121645, thrust1, 294.100108674295, 7, 7)
               .AddStage(22640.1444759873, 7657.9646078915, thrust2, 427.000108671115, 4, 4)
               .AddCoast(529.255624515231, 529.255624515231, 200, 2000, 1, 0)
               .AddStage(529.255624515231, 306.288652498034, thrust3, 279.000106442456, 0, 0, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // the booster before the coast gets the precise shutdown, not the coast
            solution.OptimizeKSPStage().ShouldEqual(4);
            solution.TerminalKSPStage().ShouldEqual(0);
            solution.TerminalMJPhase().ShouldEqual(0);
            solution.CoastKSPStage().ShouldEqual(1);
            solution.IndexForKSPStage(7, false).ShouldEqual(0);
            solution.IndexForKSPStage(4, false).ShouldEqual(1);
            solution.IndexForKSPStage(1, false).ShouldEqual(3);
            solution.IndexForKSPStage(0, false).ShouldEqual(3);
            solution.IndexForKSPStage(1, true).ShouldEqual(2);

            Ascent ascent2 = Ascent.Builder()
               .Initial(new V3(-3255967.18116409, -4547891.60302231, 3050610.57695918), new V3(331.637492561945, -237.428880310986, 7.25192369772431E-06), new V3(-0.511086312614353, -0.713789180806743, 0.478848457336426), 0, 398600435436096, 6371000)
               .SetTarget(PER, 6371000, PER, 0.499303792410538, 0, 0, 0, false, false, false)
               .AddStage(176568.069166482, 33739.9978121645, thrust1, 294.100108674295, 7, 7)
               .AddStage(22640.1444759873, 7657.9646078915, thrust2, 427.000108671115, 4, 4)
               .AddCoast(529.255624515231, 529.255624515231, 200, 2000, 1, 0)
               .AddStage(529.255624515231, 306.288652498034, thrust3, 279.000106442456, 0, 0, true, false)
               .OldSolution(psg.Solution ?? throw new Exception("null solution"))
               .Build();

            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
        }

        // A Falcon 9 (with SRBs) style 3-stage rocket where every stage has a deep, fractional
        // minThrottle (0.72 / 0.36 / 0.39), exercising the throttle path, in an atmosphere from the pad.
        [Fact]
        public void Falcon9WithSRBSTest()
        {
            var r0 = new V3(-4450586.1613649148, -3387777.1061104261, 3050615.9472641465);
            var v0 = new V3(247.04060855067507, -324.54186700561797, -5.8305065009617646E-07);
            var u0 = new V3(-0.69859864900017787, -0.5316864130313963, 0.47882089018821716);
            double m0 = 1033328.31931524;
            double t0 = 0;
            double mu = 398600435436096;
            double incT = 0.499303792410538;

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, t0, mu, 6371000)
               .PadStart(RISE, qGuidance: Q_GUIDANCE)
               .SetTarget(6551000, 6551000, 6551000, incT, 0, 0, 0, false, false, false)
               .AerodynamicConstants(0.5, 30, 1.2494765593625, 7566.61914736748,
                    new V3(0, 0, 7.2921151467069236E-05))
               .AddStage(1033328.31931524, 404698.49103155, 18844594.8472217, 282.998725869868, 5, 5,
                    ispCurrent: 257.600546549178, minThrottle: 0.72102981734908, allowShutdown: false)
               .AddStage(324854.597006168, 163764.142614619, 8227080.17044208, 311.000003911686, 4, 4,
                    ispCurrent: 288.783758490671, minThrottle: 0.361002936935094, allowShutdown: false)
               .AddStage(138224.102979586, 31554.6610762891, 934120.169945651, 348.000064517226, 1, 1,
                    ispCurrent: 228.526012939348, minThrottle: 0.385389461457581)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // The boosters burn out still well over Q_GUIDANCE, so the gravity turn carries on into the core stage, where
            // guidance takes over once the dynamic pressure has fallen past max Q to it: the rise, the pitchover and the gravity
            // turn in the booster stage, the gravity turn and guidance in the core stage, and the upper stage.
            solution.Segments.ShouldEqual(6);
            Assert.True(solution.Phases[1].Pitchover);
            Assert.True(solution.Phases[2].ZeroLift && solution.Phases[3].ZeroLift && !solution.Phases[3].MassContinuity);
            Assert.True(!solution.Phases[4].ZeroLift && solution.Phases[4].MassContinuity && !solution.Phases[5].ZeroLift);
            solution.KSPStage(2).ShouldEqual(5);
            solution.KSPStage(3).ShouldEqual(4);
            solution.KSPStage(4).ShouldEqual(4);

            InterpolantLayout boosterBurnout = solution.State(2, solution.EndTime(2));
            InterpolantLayout handover = solution.State(3, solution.EndTime(3));
            InterpolantLayout before = solution.State(3, solution.EndTime(3) - 1);
            double qHandover = solution.Aero.DynamicPressure(handover.R, handover.V);
            Assert.True(solution.Aero.DynamicPressure(boosterBurnout.R, boosterBurnout.V) > 4 * Q_GUIDANCE);
            Assert.InRange(qHandover, Q_GUIDANCE * (1 - 1e-3), Q_GUIDANCE * (1 + 1e-4));
            Assert.True(solution.Aero.DynamicPressure(before.R, before.V) > qHandover);

            solution.OptimizeKSPStage().ShouldEqual(1);
            solution.TerminalKSPStage().ShouldEqual(1);
            solution.TerminalMJPhase().ShouldEqual(1);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(5, false).ShouldEqual(0);
            solution.IndexForKSPStage(4, false).ShouldEqual(3);
            solution.IndexForKSPStage(1, false).ShouldEqual(5);
            solution.IndexForKSPStage(0, false).ShouldEqual(-1);
            solution.IndexForKSPStage(1, true).ShouldEqual(-1);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(t0).ShouldEqual(r0, 1e-6);
            solution.V(t0).ShouldEqual(v0, 1e-6);
            solution.M(t0).ShouldEqual(m0, 1e-6);
            solution.Vgo(t0).ShouldEqual(8639.9105323008553, 1e-3);
            // the thrust at the pitchover's end, turned from the surface velocity by the kick, which the gravity turn starts from
            solution.State(1, solution.EndTime(1)).U.normalized.ShouldEqual(new V3(-0.57417252790035134, -0.66804178832550809, 0.473335058130472), 1e-2);

            smaf.ShouldEqual(6551000.0104806134, 1e-2);
            eccf.ShouldEqual(0, 1e-1);
            incf.ShouldEqual(incT, 1e-6);
            ClampPi(lanf + argpf + tanof).ShouldEqual(-2.1590305952177342, 1e-2);
        }
    }
}
