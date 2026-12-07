/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using MechJebLib.Utils;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PSGTests
{
    // On the pad in an atmosphere the first stage flies a pitchover and then a zero-lift gravity turn (Ascent.SplitForPitchover)
    public partial class SolutionTests
    {
        // The first stage split into the pitchover and the gravity turn, without changing the phases it splits.  Both stages are
        // unguided, so without the gravity turn each burn would have its control tied to the one before it.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SplitForPitchover(bool allowShutdown)
        {
            var phases = new PhaseCollection
            {
                NewBurn(1, 1, 4096, 1024, 300, 64, allowShutdown, true),
                NewBurn(0, 0, 768, 256, 300, 64, true, true)
            };
            phases.FixLastShutdownStage();
            phases.LastShutdownStage.ShouldEqual(1);

            double bt = phases[0].Bt;
            double maxT = phases[0].MaxT;
            double minM = phases[0].MinM;
            const double PITCHOVER_TIME = 5 / TIME_SCALE;

            PhaseCollection split = Ascent.SplitForPitchover(phases, PITCHOVER_TIME);

            // the phases it split are untouched
            phases.Count.ShouldEqual(2);
            Assert.False(phases[0].Pitchover || phases[0].ZeroLift || phases[0].MassContinuity);
            Assert.True(phases[0].Unguided);
            phases[0].Bt.ShouldEqual(bt, 0);
            phases.LastShutdownStage.ShouldEqual(1);

            split.Count.ShouldEqual(3);
            Phase pitchover = split[0];
            Phase gravityTurn = split[1];

            Assert.True(pitchover.Pitchover && !pitchover.ZeroLift && !pitchover.MassContinuity && !pitchover.Unguided);
            Assert.True(pitchover.FixedControl && !pitchover.NoControl);
            Assert.True(gravityTurn.ZeroLift && !gravityTurn.Pitchover && gravityTurn.MassContinuity && !gravityTurn.Unguided);
            Assert.True(gravityTurn.NoControl && !gravityTurn.FixedControl);
            Assert.Equal(allowShutdown, pitchover.AllowShutdown);
            Assert.Equal(allowShutdown, gravityTurn.AllowShutdown);

            // the pitchover burns for its fixed time, and the gravity turn for any time up to the stage's, from the guess of the
            // rest of the stage
            pitchover.Bt.ShouldEqual(PITCHOVER_TIME, 0);
            pitchover.MinT.ShouldEqual(PITCHOVER_TIME, 0);
            pitchover.MaxT.ShouldEqual(PITCHOVER_TIME, 0);
            (pitchover.Bt + gravityTurn.Bt).ShouldEqual(bt, 1e-15);
            gravityTurn.MinT.ShouldEqual(0, 0);
            gravityTurn.MaxT.ShouldEqual(maxT, 0);
            pitchover.M0.ShouldEqual(phases[0].M0, 0);
            pitchover.MinM.ShouldEqual(minM, 0);
            gravityTurn.MinM.ShouldEqual(minM, 0);

            // the last shutdown stage moved with the insert
            split.LastShutdownStage.ShouldEqual(2);
            Assert.True(split.IsLastShutdownStage(split[2]));

            // nothing is tied to the gravity turn, which has no control of its own
            split.SetControlContinuity();
            Assert.False(split[1].ControlContinuity);
            Assert.False(split[2].ControlContinuity);
        }

        // a stage burning for less than twice the pitchover's time pitches over for half of it
        [Fact]
        public void ThePitchoverTakesAtMostHalfTheStage()
        {
            var phases = new PhaseCollection { NewBurn(1, 1, 4096, 1024, 300, 6), NewBurn(0, 0, 768, 256, 300, 64) };

            PhaseCollection split = Ascent.SplitForPitchover(phases, 5 / TIME_SCALE);

            split[0].Bt.ShouldEqual(3 / TIME_SCALE, 1e-15);
            split[0].MinT.ShouldEqual(split[0].Bt, 0);
            split[0].MaxT.ShouldEqual(split[0].Bt, 0);
            split[1].Bt.ShouldEqual(3 / TIME_SCALE, 1e-15);
        }

        // TheStandardPeriapsis (TheStandardRisesThroughTheAtmosphere's fixture), with its first stage flown as a pitchover and a
        // zero-lift gravity turn
        [Fact]
        public void TheStandardFliesAPitchoverAndAGravityTurn()
        {
            var r0 = new V3(-521765.111703417, -5568874.59934707, 3050608.87783524);
            var v0 = new V3(406.088016257895, -38.0495807832894, 0.000701038889818476);
            var u0 = new V3(-0.0820737379089317, -0.874094973679233, 0.478771328926086);
            const double MU = 3.986004418e+14;
            const double RBODY = 6.371e+6;

            const double PE_R = 6.371e+6 + 185e+3;
            const double AP_R = 6.371e+6 + 10e+6;
            double incT = Deg2Rad(28.608);

            double thrust1 = Astro.ThrustFromMassesIspBurntime(49119.7842689869, 7114.2513992454, 288.000034332275, 170.308460385726);
            double thrust2 = Astro.ThrustFromMassesIspBurntime(2848.62586760223, 1363.71123994759, 270.15767003304, 116.391834883409);
            double thrust3 = Astro.ThrustFromMassesIspBurntime(678.290157913434, 177.582604389742, 230.039271734103, 53.0805126571005);

            Ascent ascent = Ascent.Builder()
               .Initial(r0, v0, u0, 0, MU, RBODY)
               .AerodynamicConstants(0.5, 10, 1.225, 7200, 7.29211585e-5 * V3.northpole)
               .SetTarget(PE_R, AP_R, PE_R, incT, 0, 0, 0, true, false, false)
               .AddStage(49119.7842689869, 7114.2513992454, thrust1, 288.000034332275, 3, 3, ispCurrent: 260)
               .AddStage(2848.62586760223, 1363.71123994759, thrust2, 270.15767003304, 1, 1)
               .AddCoast(678.290157913434, 678.290157913434, 0, 450, 1, 1)
               .AddStage(678.290157913434, 177.582604389742, thrust3, 230.039271734103, 0, 0, true, false)
               .VerticalRise(RISE)
               .Build();

            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            LogPitchover(psg, solution);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);

            // the pitchover and the gravity turn, then the rocket's other phases
            solution.Segments.ShouldEqual(5);
            Assert.True(solution.Phases[0].Pitchover && !solution.Phases[0].ZeroLift);
            Assert.True(solution.Phases[1].ZeroLift && !solution.Phases[1].Pitchover);
            for (int p = 2; p < solution.Segments; p++)
                Assert.False(solution.Phases[p].Pitchover || solution.Phases[p].ZeroLift);
            solution.KSPStage(0).ShouldEqual(3);
            solution.KSPStage(1).ShouldEqual(3);
            Assert.False(solution.Phases[0].PropellantLeft);

            // the mass carries across from the pitchover to the gravity turn
            solution.State(1, solution.StartTime(1)).M.ShouldEqual(solution.State(0, solution.EndTime(0)).M, 1e-6);

            // The pitchover burns for its 5 s, ramping the thrust from straight up to its kick at a nearly constant rate, in one
            // plane.  Nothing ties the kick to the gravity turn, which takes over along the velocity relative to the surface.
            (solution.EndTime(0) - solution.StartTime(0)).ShouldEqual(5, 1e-9);
            V3 up = solution.R(solution.StartTime(0)).normalized;
            V3 kick = solution.State(0, solution.EndTime(0)).U.normalized;
            double kickAngle = SafeAcos(V3.Dot(kick, up));
            Assert.InRange(kickAngle, Deg2Rad(0.1), Deg2Rad(10));
            SafeAcos(V3.Dot(solution.State(0, solution.StartTime(0)).U.normalized, up)).ShouldBeZero(1e-6);
            for (int i = 1; i < 10; i++)
            {
                double t = solution.StartTime(0) + 5.0 * i / 10;
                V3 u = solution.State(0, t).U.normalized;
                SafeAcos(V3.Dot(u, up)).ShouldEqual(kickAngle * i / 10, 1e-3 * kickAngle);
                V3.Dot(u, V3.Cross(up, kick).normalized).ShouldBeZero(1e-9);
            }

            // the gravity turn flies at zero angle of attack at its collocation points
            var knots = new List<double>();
            solution.Knots(1, knots);
            foreach (double t in knots)
            {
                InterpolantLayout x = solution.State(1, t);
                solution.Aero.AngleOfAttack(x.R, x.V, x.U).ShouldBeZero(1e-9);
                x.T.ShouldEqual(1, 1e-12);
            }

            (V3 rf, V3 vf) = solution.TerminalStateVectors();
            (double smaf, double eccf, double incf, _, _, _, _) = Astro.KeplerianFromStateVectors(MU, rf, vf);
            smaf.ShouldEqual((PE_R + AP_R) / 2, 1e-4);
            eccf.ShouldEqual((AP_R - PE_R) / (AP_R + PE_R), 1e-4);
            incf.ShouldEqual(incT, 1e-4);
        }

        // a pad solve in vacuum has no pitchover
        [Fact]
        public void NoPitchoverInVacuum()
        {
            Ascent ascent = Titan2Builder().Build();
            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            solution.HasRise.ShouldBeTrue();
            solution.Segments.ShouldEqual(2);
            foreach (Phase phase in solution.Phases)
                Assert.False(phase.Pitchover || phase.ZeroLift);
        }

        // the kick, its heading and the pitchover time, for the report on the atmospheric solves
        internal static void LogPitchover(Optimizer psg, Solution solution)
        {
            if (!solution.Phases[0].Pitchover)
            {
                Logger.Print($"no pitchover: iterations {psg.Iterations} primal feasibility {psg.PrimalFeasibility}");
                return;
            }

            // the kick is where the pitchover's thrust ends up, from straight up at its start, and the handover the jump in the
            // thrust direction from it to the gravity turn's
            InterpolantLayout start = solution.State(0, solution.StartTime(0));
            InterpolantLayout end = solution.State(0, solution.EndTime(0));
            InterpolantLayout turn = solution.State(1, solution.StartTime(1));
            double kick = SafeAcos(V3.Dot(end.U.normalized, start.R.normalized));
            double heading = Astro.HeadingForVelocity(start.R, end.U);
            double handover = SafeAcos(V3.Dot(end.U.normalized, turn.U.normalized));
            double pitchover = solution.EndTime(0) - solution.StartTime(0);
            double gravityTurn = solution.EndTime(1) - solution.StartTime(1);

            Logger.Print(
                $"pitchover: kick {Rad2Deg(kick):F3}° heading {Rad2Deg(heading):F3}° time {pitchover:F3} s, handover {Rad2Deg(handover):F3}°, " +
                $"gravity turn {gravityTurn:F3} s, " +
                $"rise {solution.T0:F3} s, Vgo {solution.Vgo(0):F3} m/s, Tgo {solution.Tgo(0):F3} s, iterations {psg.Iterations}, " +
                $"primal feasibility {psg.PrimalFeasibility}");
        }
    }
}
