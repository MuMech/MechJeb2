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
using static System.Math;

namespace MechJebLibTest.PSGTests.AscentTests
{
    [ParallelTestMethods]
    public class Titan2Tests
    {
        // this is a forced periapsis attachment problem, which chooses an ApR such that it winds up burning the whole rocket.
        [Fact]
        public void FlightPathAngle4Elliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, true, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(153180, 1e-6);

            solution.U(0).normalized.ShouldEqual(new V3(0.68052484128120905, 0.6317658413531414, 0.37115746267392064), 1e-2);
            solution.Vgo(0).ShouldEqual(9369.7098971395462, 1e-3);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            smaf.ShouldEqual(8616511.1913318466, 1e-5);
            eccf.ShouldEqual(0.23913520746130185, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.7643342507444935, 1e-2);
            tanof.ShouldBeZeroRadians(1e-5);
        }

        // this is FlightPathAngle4Elliptical but with fixed burn time.  FlightPathAngle4Elliptical lets its last stage burn
        // slightly past depletion, so this reaches a slightly lower orbit.
        [Fact]
        public void FlightPathAngle3EnergyElliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4, allowShutdown: false)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3, allowShutdown: false)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, true, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(153180, 1e-6);
            solution.Tgo(solution.T0, 0).ShouldEqual(156, 1e-6);
            solution.Tgo(solution.T0, 1).ShouldEqual(180, 1e-6);

            // all fixed burn time stages with no coast, so no stage needs a precise shutdown
            solution.OptimizeKSPStage().ShouldEqual(-1);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            solution.U(0).normalized.ShouldEqual(new V3(0.68052484128120905, 0.6317658413531414, 0.37115746267392064), 1e-3);
            solution.Vgo(0).ShouldEqual(9369.7098971395462, 1e-3);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            smaf.ShouldEqual(8614160.805091612, 1e-5);
            eccf.ShouldEqual(0.23892760440170616, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.7643342507444935, 1e-2);
            tanof.ShouldBeZeroRadians(1e-5);
        }

        // all fixed burn time stages with a coast between them: the coast is AllowShutdown but must not take the PreciseShutdown
        // flag, so there is still no precise shutdown stage and the guidance controller's fixed burntime termination applies.
        [Fact]
        public void FlightPathAngle3EnergyEllipticalCoast()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4, allowShutdown: false)
               .AddCoast(31980, 31980, 0, 450, 3, 3)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3, allowShutdown: false)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, true, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(-1);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(3);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(2);
            solution.IndexForKSPStage(3, true).ShouldEqual(1);

            solution.Tgo(solution.T0, 0).ShouldEqual(156, 1e-6);
            solution.Tgo(solution.T0, 1).ShouldEqual(43.991685211719087, 1e-2);
            solution.Tgo(solution.T0, 2).ShouldEqual(180, 1e-6);
            solution.Vgo(0).ShouldEqual(9369.7101019898018, 1e-3);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            smaf.ShouldEqual(8716713.6265901383, 1e-5);
            eccf.ShouldEqual(0.24788168100301983, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.7884827346201035, 1e-2);
            tanof.ShouldBeZeroRadians(1e-5);
        }

        [Fact]
        public void FlightPathAngle5Elliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, true, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(153180, 1e-6);

            solution.U(0).normalized.ShouldEqual(new V3(0.68052484128120905, 0.6317658413531414, 0.37115746267392064), 1e-2);
            solution.Vgo(0).ShouldEqual(9369.7098971395462, 1e-3);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            smaf.ShouldEqual(8616511.1913318466, 1e-6);
            eccf.ShouldEqual(0.23913520746130185, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.7643342507444935, 1e-2);
            tanof.ShouldBeZeroRadians(1e-5);
        }

        [Fact]
        public void FlightPathAngle4EnergyElliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4, allowShutdown: false)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3, allowShutdown: false)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, true, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(153180, 1e-6);
            solution.Tgo(solution.T0, 0).ShouldEqual(156, 1e-6);
            solution.Tgo(solution.T0, 1).ShouldEqual(180, 1e-6);

            solution.U(0).normalized.ShouldEqual(new V3(0.68052484128120905, 0.6317658413531414, 0.37115746267392064), 1e-3);
            solution.Vgo(0).ShouldEqual(9369.7098971395462, 1e-3);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // all fixed burn time stages with no coast, so no stage needs a precise shutdown
            solution.OptimizeKSPStage().ShouldEqual(-1);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            smaf.ShouldEqual(8614160.805091612, 1e-6);
            eccf.ShouldEqual(0.23892760440170616, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.7643342507444935, 1e-2);
            tanof.ShouldBeZeroRadians(1e-5);
        }

        // attaching above periapsis gives a non-zero target flight path angle
        [Fact]
        public void FlightPathAngle4EllipticalAbovePeriapsis()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 1500e+3;
            double AttR = 6.371e+6 + 385e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, AttR, incT, Deg2Rad(270), 0, 0, true, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, _, _, _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);
            (double smaT, double eccT) = Astro.SmaEccFromApsides(PeR, ApR);
            (_, double gammaT) = Astro.FPATargetFromApsides(PeR, ApR, AttR, mu);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            gammaT.ShouldBePositive();
            rf.magnitude.ShouldEqual(AttR, 1e-6);
            Astro.FlightPathAngle(rf, vf).ShouldEqual(gammaT, 1e-6);
            smaf.ShouldEqual(smaT, 1e-6);
            eccf.ShouldEqual(eccT, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
        }

        [Fact]
        public void FlightPathAngle5EllipticalAbovePeriapsis()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 1500e+3;
            double AttR = 6.371e+6 + 385e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, AttR, incT, Deg2Rad(270), 0, 0, true, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, _, _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);
            (double smaT, double eccT) = Astro.SmaEccFromApsides(PeR, ApR);
            (_, double gammaT) = Astro.FPATargetFromApsides(PeR, ApR, AttR, mu);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            gammaT.ShouldBePositive();
            rf.magnitude.ShouldEqual(AttR, 1e-6);
            Astro.FlightPathAngle(rf, vf).ShouldEqual(gammaT, 1e-6);
            smaf.ShouldEqual(smaT, 1e-6);
            eccf.ShouldEqual(eccT, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-6);
        }

        // fixed burn time (no shutdown) with a non-zero desired flight path angle
        [Fact]
        public void FlightPathAngle3EnergyNonZeroFPA()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double AttR = 6.371e+6 + 300e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double fpaT = Deg2Rad(5);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4, allowShutdown: false)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3, allowShutdown: false)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, PeR, AttR, incT, Deg2Rad(270), 0, fpaT, true, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (_, _, double incf, _, _, _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // all fixed burn time stages with no coast, so no stage needs a precise shutdown
            solution.OptimizeKSPStage().ShouldEqual(-1);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            rf.magnitude.ShouldEqual(AttR, 1e-6);
            Astro.FlightPathAngle(rf, vf).ShouldEqual(fpaT, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
        }

        [Fact]
        public void FlightPathAngle4EnergyNonZeroFPA()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double AttR = 6.371e+6 + 300e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double fpaT = Deg2Rad(5);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(153180, 35248.993172173155, 2194400, 296, 4, 4, allowShutdown: false)
               .AddStage(31980, 6125.823788668185, 443700, 315, 3, 3, allowShutdown: false)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, PeR, AttR, incT, Deg2Rad(270), 0, fpaT, true, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (_, _, double incf, double lanf, _, _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // all fixed burn time stages with no coast, so no stage needs a precise shutdown
            solution.OptimizeKSPStage().ShouldEqual(-1);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            rf.magnitude.ShouldEqual(AttR, 1e-6);
            Astro.FlightPathAngle(rf, vf).ShouldEqual(fpaT, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-6);
        }

        [Fact]
        public void Kepler3Elliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            solution.Vgo(0).ShouldEqual(9334.0379052112639, 1e-3);
            solution.U(0).normalized.ShouldEqual(new V3(0.67311315112262493, 0.64198533000545521, 0.36711513431559445), 1e-2);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);
            solution.CoastIndex().ShouldEqual(-1);

            smaf.ShouldEqual(8616511.1913318466, 1e-6);
            eccf.ShouldEqual(0.23913520746130185, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.6625138637074874, 1e-2);
            ClampPi(tanof).ShouldEqual(0.095809701921327317, 1e-2);
        }

        // launches from 0.5 degrees north, so the guess is at 0.5 degrees inclination and the rocket has to dogleg slightly
        [Fact]
        public void Kepler3EllipticalEquatorial()
        {
            var r0 = new V3(6370757.411841836, 0, 55596.757660140334);
            var v0 = new V3(0, 464.5630141793475, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = 0.0;
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            solution.Vgo(0).ShouldEqual(9297.8638266388862, 1e-3);
            solution.U(0).normalized.ShouldEqual(new V3(0.76488059901505068, 0.63826715097728237, -0.087021337807001872), 1e-2);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            smaf.ShouldEqual(8616510.99994895, 1e-6);
            eccf.ShouldEqual(0.2391351905624024, 1e-6);
            incf.ShouldBeZero(1e-7);
            // the LAN is undefined for equatorial orbits, but the longitude of periapsis is not
            Clamp2Pi(lanf + argpf).ShouldEqual(0.09276699518963305, 1e-2);
            ClampPi(tanof).ShouldEqual(0.096644488139039988, 1e-2);
        }

        [Fact]
        public void Kepler4Elliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, true, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            solution.Vgo(0).ShouldEqual(9334.0379052112639, 1e-3);
            solution.U(0).normalized.ShouldEqual(new V3(0.67311315112262493, 0.64198533000545521, 0.36711513431559445), 1e-2);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            smaf.ShouldEqual(8616511.1913318466, 1e-6);
            eccf.ShouldEqual(0.23913520746130185, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.6625138637074874, 1e-2);
            ClampPi(tanof).ShouldEqual(0.095809701921327317, 1e-2);
        }

        // The two below aim at low inclinations, where the inclination row and Kepler4Argp's eccentricity rows have to be divided
        // by sin(incT) for the optimizer to get anywhere: without it these take over a thousand iterations, or time out.

        // a dogleg from 1 degree of latitude down to 0.1 degrees of inclination, just above where it counts as equatorial
        [Fact]
        public void Kepler3LowInclinationDogleg()
        {
            double lat = Deg2Rad(1.0);
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(0.1);
            double mu = 3.986004418e+14;
            V3 r0 = rbody * new V3(Cos(lat), 0, Sin(lat));
            var v0 = new V3(0, 464.58 * Cos(lat), 0);

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, 0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, 0, 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, _, _, _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            Assert.InRange(psg.Iterations, 1, 200);

            solution.Tgo(0).ShouldEqual(330.17860224122268, 1e-5);

            Astro.PeriapsisFromKeplerian(smaf, eccf).ShouldEqual(PeR, 1e-6);
            Astro.ApoapsisFromKeplerian(smaf, eccf).ShouldEqual(ApR, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
        }

        // 1 degree of inclination from KSC's latitude, with the periapsis 20 degrees short of where the rocket would put it
        [Fact]
        public void Kepler4ArgpLowInclination()
        {
            double lat = Deg2Rad(0.0972);
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(1.0);
            double argpT = Deg2Rad(350);
            double mu = 3.986004418e+14;
            V3 r0 = rbody * new V3(Cos(lat), 0, Sin(lat));
            var v0 = new V3(0, 464.58 * Cos(lat), 0);

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, 0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, 0, argpT, 0, false, false, true)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            Assert.InRange(psg.Iterations, 1, 200);

            solution.Tgo(0).ShouldEqual(329.46172432788313, 1e-5);

            Astro.PeriapsisFromKeplerian(smaf, eccf).ShouldEqual(PeR, 1e-6);
            Astro.ApoapsisFromKeplerian(smaf, eccf).ShouldEqual(ApR, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            argpf.ShouldEqual(argpT, 1e-6);
            // not a target: where the optimizer puts it
            lanf.ShouldEqual(0.2568425708540365, 1e-2);
        }

        // Kepler5Elliptical with the LAN free: its LAN is where the rocket goes by itself, so this is the same trajectory
        [Fact]
        public void Kepler4ArgpElliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, 0, 1.6625138637074874, 0, false, false, true)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            solution.Vgo(0).ShouldEqual(9334.0379052112639, 1e-3);
            solution.U(0).normalized.ShouldEqual(new V3(0.67311315112262493, 0.64198533000545521, 0.36711513431559445), 1e-2);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            smaf.ShouldEqual(8616511.1913318466, 1e-6);
            eccf.ShouldEqual(0.23913520746130185, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.6625138637074874, 1e-2);
            ClampPi(tanof).ShouldEqual(0.095809701921327317, 1e-2);
        }

        [Fact]
        public void Kepler5Elliptical()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 4306022;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 1.6625138637074874, 0, false, true, true)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            solution.Vgo(0).ShouldEqual(9334.0379052112639, 1e-3);
            solution.U(0).normalized.ShouldEqual(new V3(0.67311315112262493, 0.64198533000545521, 0.36711513431559445), 1e-2);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            smaf.ShouldEqual(8616511.1913318466, 1e-6);
            eccf.ShouldEqual(0.23913520746130185, 1e-6);
            incf.ShouldEqual(incT, 1e-6);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
            argpf.ShouldEqual(1.6625138637074874, 1e-2);
            ClampPi(tanof).ShouldEqual(0.095809701921327317, 1e-2);
        }

        /*
                // extreme 1130 x 1132 with free attachment
                [Fact]
                public void Kepler3ExtremeElliptical()
                {
                    var    r0    = new V3(5593203.65707947, 0, 3050526.81522927);
                    var    v0    = new V3(0, 407.862893197274, 0);
                    double t0    = 0;
                    double PeR   = 6.371e+6 + 1.130e+6;
                    double ApR   = 6.371e+6 + 1.132e+6;
                    double rbody = 6.371e+6;
                    double incT  = Deg2Rad(28.608);
                    double mu    = 3.986004418e+14;

                    Ascent ascent = Ascent.Builder()
                .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
           .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
                        .Initial(r0, v0, r0.normalized, t0, mu, rbody)
                        .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, false, false)
                        .Build();

                    ascent.Run();

                    Optimizer      psg      = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
                    using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

                    (V3 rf, V3 vf) = solution.TerminalStateVectors();

                    (double smaf, double eccf, double incf, double lanf, double argpf, double tanof, _) =
                        Astro.KeplerianFromStateVectors(mu, rf, vf);

                    solution.R(0).ShouldEqual(r0, 1e-6);
                    solution.V(0).ShouldEqual(v0, 1e-6);
                    solution.M(0).ShouldEqual(157355.487476332, 1e-6);

                    // this is 0.12 seconds before tau with an 18 kg final mass
                    solution.Vgo(0).ShouldEqual(27198.789343451925, 1e-3);

                    tanof.ShouldEqual(0.0063452857807080321, 0.1);

                    solution.U(0).normalized.ShouldEqual(new V3(0.87754205429590737, 0.029189246151212624, 0.47861041657202014), 1e-2);

                    double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
                    double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

                    perf.ShouldEqual(PeR, 1e-6);
                    aprf.ShouldEqual(ApR, 1e-6);

                    psg.PrimalFeasibility.ShouldBeZero(1e-5);
                    smaf.ShouldEqual(7502000.0002534958, 1e-6);
                    eccf.ShouldEqual(0.00013329824589634466, 1e-6);
                    incf.ShouldEqual(incT, 1e-6);
                    lanf.ShouldEqual(Deg2Rad(270), 1e-2);
                    argpf.ShouldEqual(1.5965429879704516, 1e-2);
                }
                */

        [Fact]
        public void Circular()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            psg.InitialPrimalFeasibility.ShouldBeLessThan(1.0);
            ThrustDirectionChecks.ShouldFollowThePlan(solution);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            solution.Vgo(0).ShouldEqual(8518.1366714811684, 1e-3);
            solution.DV(0, 0).ShouldEqual(4034.1207426276151, 1e-3);
            solution.DV(0, 1).ShouldEqual(4483.5493109058016, 1e-3);

            solution.U(0).normalized.ShouldEqual(new V3(0.69734975209707417, 0.6074944955387559, 0.38033374967291772), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(6556000, 1e-5);
            eccf.ShouldEqual(0, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);

            Ascent ascent2 = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .OldSolution(psg.Solution ?? throw new Exception("null solution"))
               .Build();

            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-3);
        }

        // launches from 0.5 degrees north, so the guess is at 0.5 degrees inclination and the rocket has to dogleg slightly
        [Fact]
        public void CircularEquatorial()
        {
            var r0 = new V3(6370757.411841836, 0, 55596.757660140334);
            var v0 = new V3(0, 464.5630141793475, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = 0.0;
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            // the LAN is undefined for equatorial orbits
            (double smaf, double eccf, double incf, double _, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            psg.InitialPrimalFeasibility.ShouldBeLessThan(1.0);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            solution.Vgo(0).ShouldEqual(8488.0759353442518, 1e-3);
            solution.DV(0, 0).ShouldEqual(4034.1207312126335, 1e-3);
            solution.DV(0, 1).ShouldEqual(4453.9552041316174, 1e-3);

            solution.U(0).normalized.ShouldEqual(new V3(0.792248028862705, 0.60239243312017887, -0.097295515224028031), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(6556000, 1e-5);
            eccf.ShouldEqual(0, 1e-5);
            incf.ShouldBeZero(1e-7);

            Ascent ascent2 = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .OldSolution(psg.Solution ?? throw new Exception("null solution"))
               .Build();

            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-3);
        }

        // Circular, with the launch site turning with the Earth for a minute before the warm start, as it does between solves
        // on the pad.  The old solution is turned about the pole to the launch site, which keeps its inclination, so it warm
        // starts the solve there as well as it does on the pad it was solved at.
        [Fact]
        public void CircularTurnedLaunchSite()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            // v0 is the launch site's velocity, w × r0
            Q3 turn = Q3.AngleAxis(60 * v0.magnitude / r0.x, V3.northpole);

            Ascent.AscentBuilder Builder(V3 r, V3 v) =>
                Ascent.Builder()
                   .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
                   .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
                   .Initial(r, v, r.normalized, t0, mu, rbody)
                   .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false);

            Ascent ascent = Builder(r0, v0).Build();
            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            Solution old = psg.Solution ?? throw new Exception("null solution");

            old.RotateToLaunchSite(turn * r0);

            // the warm start's guess starts on the turned launch site.  Without the turn the guess misses the box constraints
            // pinning the initial state, so InitialPrimalFeasibility is 3.8e-3 instead of 1.4e-6, and the solve has to move the
            // whole trajectory onto the launch site, which takes 15 iterations instead of 2.
            (old.R(0) * old.Scale.LengthScale).ShouldEqual(turn * r0, 1e-6);
            (old.V(0) * old.Scale.VelocityScale).ShouldEqual(turn * v0, 1e-6);

            Ascent ascent2 = Builder(turn * r0, turn * v0).OldSolution(old).Build();
            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-3);
            Assert.InRange(psg2.Iterations, 0, 5);

            solution2.R(0).ShouldEqual(turn * r0, 1e-6);
            solution2.V(0).ShouldEqual(turn * v0, 1e-6);

            (V3 rf, V3 vf) = solution2.TerminalStateVectors();

            (double smaf, double eccf, double incf, double _, double _, double _, _) = Astro.KeplerianFromStateVectors(mu, rf, vf);

            Astro.PeriapsisFromKeplerian(smaf, eccf).ShouldEqual(PeR, 1e-5);
            Astro.ApoapsisFromKeplerian(smaf, eccf).ShouldEqual(ApR, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
        }

        [Fact]
        public void CircularOptimizedBooster()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, allowShutdown: false)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(4);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(-1);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(-1);

            // the optimizer shuts the booster down with propellant left, so guidance cuts it at its planned end and stages
            solution.Phases[0].PropellantLeft.ShouldBeTrue();
            solution.Phases[1].PropellantLeft.ShouldBeFalse();
            solution.TerminalIndex().ShouldEqual(1);
            solution.CoastIndex().ShouldEqual(-1);

            solution.Vgo(0).ShouldEqual(8562.0125605993326, 1e-3);

            solution.U(0).normalized.ShouldEqual(new V3(0.71091349069509358, 0.58674209774568975, 0.38773150436958898), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(6556000, 1e-5);
            eccf.ShouldEqual(0, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
        }

        [Fact]
        public void CircularCoast()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddCoast(32758.6353093992, 32758.6353093992, 0, 450, 3, 3)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            psg.InitialPrimalFeasibility.ShouldBeLessThan(1.0);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(3);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(2);
            solution.IndexForKSPStage(3, true).ShouldEqual(1);

            solution.Vgo(0).ShouldEqual(8474.9669267192712, 1e-3);

            solution.Tgo(solution.T0, 0).ShouldBePositive();
            solution.Tgo(solution.T0, 1).ShouldEqual(46.192475615255354, 1e-2);
            solution.Tgo(solution.T0, 2).ShouldBePositive();

            solution.U(0).normalized.ShouldEqual(new V3(0.67428533585626949, 0.64038742246275127, 0.36775431336792186), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(6556000, 1e-5);
            eccf.ShouldEqual(0, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);

            Ascent ascent2 = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddCoast(32758.6353093992, 32758.6353093992, 0, 450, 3, 3)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .OldSolution(psg.Solution ?? throw new Exception("null solution"))
               .Build();

            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-3);
        }

        [Fact]
        public void CircularCoastOptimizedBooster()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddCoast(32758.6353093992, 32758.6353093992, 0, 450, 3, 3)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, allowShutdown: false)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            solution.Tgo(solution.T0, 0).ShouldBePositive();
            solution.Tgo(solution.T0, 1).ShouldEqual(15.113269375351896, 1e-2);
            solution.Tgo(solution.T0, 2).ShouldBePositive();
            solution.Vgo(0).ShouldEqual(8557.8736963926785, 1e-3);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // the booster before the coast gets the precise shutdown, not the coast
            solution.OptimizeKSPStage().ShouldEqual(4);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(3);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(2);
            solution.IndexForKSPStage(3, true).ShouldEqual(1);

            // a coast is never a burn with propellant left, and the fixed upper stage burns out
            solution.Phases[1].PropellantLeft.ShouldBeFalse();
            solution.Phases[2].PropellantLeft.ShouldBeFalse();
            solution.TerminalIndex().ShouldEqual(2);
            solution.CoastIndex().ShouldEqual(1);

            solution.U(0).normalized.ShouldEqual(new V3(0.70743037652982543, 0.59217914188368692, 0.38583173311790908), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(6556000, 1e-5);
            eccf.ShouldEqual(0, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
        }

        [Fact]
        public void CircularCoastWithinStage()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .AddCoast(32758.6353093992, 6384.144733613521, 0, 450, 3, 3, massContinuity: true)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, massContinuity: true)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            psg.InitialPrimalFeasibility.ShouldBeLessThan(1.0);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(3);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(2);

            solution.Tgo(solution.T0, 0).ShouldEqual(148.10238013870301, 1e-2);
            solution.Tgo(solution.T0, 1).ShouldEqual(153.53757758636579, 1e-2);
            solution.Tgo(solution.T0, 2).ShouldEqual(449.99973855863101, 1e-2);
            solution.Tgo(solution.T0, 3).ShouldEqual(9.1537185650994335, 1e-2);

            solution.Vgo(0).ShouldEqual(8101.193073142621, 1e-3);

            solution.U(0).normalized.ShouldEqual(new V3(0.46268355846501641, 0.84975061932167251, 0.25268124126769614), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(6556000, 1e-5);
            eccf.ShouldEqual(0, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);

            Ascent ascent2 = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4, allowShutdown: false)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .AddCoast(32758.6353093992, 6384.144733613521, 0, 450, 3, 3, massContinuity: true)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, massContinuity: true)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .OldSolution(psg.Solution ?? throw new Exception("null solution"))
               .Build();

            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-3);

            solution2.Vgo(0).ShouldEqual(8101.193073142621, 1e-3);
        }

        // Re-solves from mid-flight after staging, so the new Problem has a different length/time/mass scale than the old
        // solution (MassScale drops ~4.8x), which the warm start must convert between.
        [Fact]
        public void CircularCoastWithinStageResolveAfterStaging()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 185e+3;
            double ApR = 6.371e+6 + 185e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .AddCoast(32758.6353093992, 6384.144733613521, 0, 450, 3, 3, massContinuity: true)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, massContinuity: true)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(3);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(2);

            // just after the stage 4 burnout at ~148s
            double t1 = 160;
            double m1 = solution.M(t1);

            Ascent ascent2 = Ascent.Builder()
               .AddStage(m1, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .AddCoast(m1, 6384.144733613521, 0, 450, 3, 3, massContinuity: true)
               .AddStage(m1, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, massContinuity: true)
               .Initial(solution.R(t1), solution.V(t1), solution.U(t1).normalized, t1, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .OldSolution(psg.Solution ?? throw new Exception("null solution"))
               .Build();

            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution2.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
            // ~0.33 when the warm start doesn't convert between the old and new scales
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-3);

            solution2.Vgo(t1).ShouldEqual(solution.Vgo(t1), 1e-4);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(6556000, 1e-5);
            eccf.ShouldEqual(0, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
        }

        // CircularCoastWithinStage's rocket, its coast and last burn held above minRadius
        private static Ascent CircularCoastAbove(double minRadius)
        {
            const double R_BODY = 6.371e+6, R_T = R_BODY + 185e+3;
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);

            return Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .AddCoast(32758.6353093992, 6384.144733613521, 0, 450, 3, 3, massContinuity: true, minRadius: minRadius)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, massContinuity: true, minRadius: minRadius)
               .Initial(r0, new V3(0, 407.862893197274, 0), r0.normalized, 0, 3.986004418e+14, R_BODY)
               .SetTarget(R_T, R_T, R_T, Deg2Rad(28.608), Deg2Rad(270), 0, 0, false, false, false)
               .Build();
        }

        // the coast starts at 46.6 km and climbs from there, so a limit under that is never reached and changes nothing
        [Fact]
        public void MinRadiusUnderThePathChangesNothing()
        {
            Ascent ascent = CircularCoastAbove(6.371e+6 + 40e+3);
            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            // CircularCoastWithinStage's pins
            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            solution.Tgo(solution.T0, 1).ShouldEqual(153.53757758636579, 1e-2);
            solution.Tgo(solution.T0, 2).ShouldEqual(449.99973855863101, 1e-2);
            solution.Vgo(0).ShouldEqual(8101.193073142621, 1e-3);
        }

        // A limit over the path raises the coast to it, for more delta-v, and a re-solve after staging, warm started from that
        // solution on other scales, holds the same limit and lands on the same trajectory.
        [Fact]
        public void MinRadiusOverThePathRaisesIt()
        {
            const double R_BODY = 6.371e+6, R_T = R_BODY + 185e+3, MIN_R = R_BODY + 145e+3;

            Ascent ascent = CircularCoastAbove(MIN_R);
            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            // the burn before the coast isn't held, and flies up through the limit
            solution.State(1, solution.StartTime(1)).R.magnitude.ShouldBeLessThan(MIN_R);
            MinRadiusChecks.LowestHeld(solution, 2, true).ShouldEqual(MIN_R, 1e-7);
            MinRadiusChecks.LowestHeld(solution, 3, false).ShouldBeGreaterThan(MIN_R);
            solution.Vgo(0).ShouldEqual(8305.263, 1e-3);

            // just after the stage 4 burnout at ~148s
            const double T1 = 160;
            double m1 = solution.M(T1);

            Ascent ascent2 = Ascent.Builder()
               .AddStage(m1, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .AddCoast(m1, 6384.144733613521, 0, 450, 3, 3, massContinuity: true, minRadius: MIN_R)
               .AddStage(m1, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, massContinuity: true, minRadius: MIN_R)
               .Initial(solution.R(T1), solution.V(T1), solution.U(T1).normalized, T1, 3.986004418e+14, R_BODY)
               .SetTarget(R_T, R_T, R_T, Deg2Rad(28.608), Deg2Rad(270), 0, 0, false, false, false)
               .OldSolution(psg.Solution ?? throw new Exception("null solution"))
               .Build();

            ascent2.Run();

            Optimizer psg2 = ascent2.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution2 = (psg2.Solution ?? throw new Exception("null solution")).DeNormalized();

            psg2.PrimalFeasibility.ShouldBeZero(1e-5);
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-3);
            MinRadiusChecks.LowestHeld(solution2, 1, true).ShouldEqual(MIN_R, 1e-7);
            solution2.Vgo(T1).ShouldEqual(solution.Vgo(T1), 1e-4);
        }

        // This started off as a test of the Fischer-Burmeister constraint that collapses the first burn in
        // a burn-coast-burn with zero coast--but a better initial guess turned up a more optimal
        // solution, so it is now a test of the AscentGuesser.
        [Fact]
        public void HighlyEllipticalCoastWithinStage()
        {
            var r0 = new V3(5593203.65707947, 0, 3050526.81522927);
            var v0 = new V3(0, 407.862893197274, 0);
            double t0 = 0;
            double PeR = 6.371e+6 + 140e+3;
            double ApR = 6.371e+6 + 18500e+3;
            double rbody = 6.371e+6;
            double incT = Deg2Rad(28.608);
            double mu = 3.986004418e+14;

            Ascent ascent = Ascent.Builder()
               .AddStage(157355.487476332, 40267.56108456338, 2340000, 301.817977905273, 4, 4)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3)
               .AddCoast(32758.6353093992, 32758.6353093992, 0, 450, 3, 3, massContinuity: true)
               .AddStage(32758.6353093992, 6384.144733613521, 456100.006103516, 315.000112652779, 3, 3, massContinuity: true)
               .Initial(r0, v0, r0.normalized, t0, mu, rbody)
               .SetTarget(PeR, ApR, PeR, incT, Deg2Rad(270), 0, 0, false, false, false)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            (V3 rf, V3 vf) = solution.TerminalStateVectors();

            (double smaf, double eccf, double incf, double lanf, double _, double _, _) =
                Astro.KeplerianFromStateVectors(mu, rf, vf);

            solution.R(0).ShouldEqual(r0, 1e-6);
            solution.V(0).ShouldEqual(v0, 1e-6);
            solution.M(0).ShouldEqual(157355.487476332, 1e-6);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            psg.InitialPrimalFeasibility.ShouldBeLessThan(1.0);

            solution.OptimizeKSPStage().ShouldEqual(3);
            solution.TerminalKSPStage().ShouldEqual(3);
            solution.TerminalMJPhase().ShouldEqual(3);
            solution.CoastKSPStage().ShouldEqual(3);
            solution.IndexForKSPStage(4, false).ShouldEqual(0);
            solution.IndexForKSPStage(3, false).ShouldEqual(1);
            solution.IndexForKSPStage(3, true).ShouldEqual(2);

            solution.Vgo(0).ShouldEqual(9949.1675404048201, 1e-3);

            solution.Tgo(solution.T0, 0).ShouldBePositive();
            solution.Tgo(solution.T0, 1).ShouldEqual(176.13643532153222, 1e-2);
            solution.Tgo(solution.T0, 2).ShouldEqual(449.99999999922886, 1e-2);
            solution.Tgo(solution.T0, 3).ShouldEqual(13.03613615732877, 1e-2);

            solution.U(0).normalized.ShouldEqual(new V3(0.38075918032302986, 0.9006976112150552, 0.20920387126252593), 1e-2);

            double aprf = Astro.ApoapsisFromKeplerian(smaf, eccf);
            double perf = Astro.PeriapsisFromKeplerian(smaf, eccf);

            perf.ShouldEqual(PeR, 1e-5);
            aprf.ShouldEqual(ApR, 1e-5);
            smaf.ShouldEqual(15691000, 1e-5);
            eccf.ShouldEqual(0.58504875412073198, 1e-5);
            incf.ShouldEqual(incT, 1e-5);
            lanf.ShouldEqual(Deg2Rad(270), 1e-2);
        }
    }
}
