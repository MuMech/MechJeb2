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
    // A pad start (AscentBuilder.PadStart) flies a pitchover at the start of the first stage, and in an atmosphere a zero-lift
    // gravity turn through the rest of it (Ascent.SplitForPitchover)
    public partial class SolutionTests
    {
        // The first stage split into the pitchover and the rest of the stage, the gravity turn with zeroLift, without changing
        // the phases it splits.  Both stages are unguided, so without the gravity turn each burn has its control tied to the
        // one before it.
        [Theory]
        [InlineData(true, true)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public void SplitForPitchover(bool allowShutdown, bool zeroLift)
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

            PhaseCollection split = Ascent.SplitForPitchover(phases, PITCHOVER_TIME, zeroLift);

            // the phases it split are untouched
            phases.Count.ShouldEqual(2);
            Assert.False(phases[0].Pitchover || phases[0].ZeroLift || phases[0].MassContinuity);
            Assert.True(phases[0].Unguided);
            phases[0].Bt.ShouldEqual(bt, 0);
            phases.LastShutdownStage.ShouldEqual(1);

            split.Count.ShouldEqual(3);
            Phase pitchover = split[0];
            Phase rest = split[1];

            Assert.True(pitchover.Pitchover && !pitchover.ZeroLift && !pitchover.MassContinuity && !pitchover.Unguided);
            Assert.True(pitchover.FixedControl && !pitchover.NoControl);
            Assert.True(!rest.Pitchover && rest.MassContinuity);
            Assert.Equal(allowShutdown, pitchover.AllowShutdown);
            Assert.Equal(allowShutdown, rest.AllowShutdown);

            // the gravity turn has no control of its own, and otherwise the rest is steered as the stage was
            if (zeroLift)
                Assert.True(rest.ZeroLift && !rest.Unguided && rest.NoControl && !rest.FixedControl);
            else
                Assert.True(!rest.ZeroLift && rest.Unguided && !rest.NoControl && rest.FixedControl);

            // the pitchover burns for its fixed time, and the rest for any time up to the stage's, from the guess of the rest of
            // the stage
            pitchover.Bt.ShouldEqual(PITCHOVER_TIME, 0);
            pitchover.MinT.ShouldEqual(PITCHOVER_TIME, 0);
            pitchover.MaxT.ShouldEqual(PITCHOVER_TIME, 0);
            (pitchover.Bt + rest.Bt).ShouldEqual(bt, 1e-15);
            rest.MinT.ShouldEqual(0, 0);
            rest.MaxT.ShouldEqual(maxT, 0);
            pitchover.M0.ShouldEqual(phases[0].M0, 0);
            pitchover.MinM.ShouldEqual(minM, 0);
            rest.MinM.ShouldEqual(minM, 0);

            // the last shutdown stage moved with the insert
            split.LastShutdownStage.ShouldEqual(2);
            Assert.True(split.IsLastShutdownStage(split[2]));

            // the rest starts where the pitchover ends: the gravity turn carries on its pitch program's turn, and otherwise the
            // rest's thrust starts at the pitchover's last.  Nothing ties the next stage to the gravity turn, and otherwise it
            // starts where the rest ends
            split.SetControlContinuity();
            Assert.True(split[1].ControlContinuity);
            Assert.Equal(!zeroLift, split[2].ControlContinuity);
        }

        // A pad start's gravity turn: when the aerodynamic constants describe an atmosphere, whatever the stages (guidance takes
        // over in the last one that steers at the latest), unless it is forced either way
        [Theory]
        [InlineData(null, true, true)]
        [InlineData(null, false, false)]
        [InlineData(true, false, true)]
        [InlineData(false, true, false)]
        public void ZeroLiftDefault(bool? zeroLift, bool atmosphere, bool expected)
        {
            double rho0CdAref = atmosphere ? 0.5 * 19.6 * 1.225 : 0;
            double h0 = atmosphere ? 7200 : 0;

            Assert.Equal(expected, Ascent.AscentBuilder.ZeroLift(zeroLift, rho0CdAref, h0));

            // each of cd, aRef and rho0 (in their product) and h0 is needed for an atmosphere
            if (zeroLift == null && atmosphere)
            {
                Assert.False(Ascent.AscentBuilder.ZeroLift(null, 0, h0));
                Assert.False(Ascent.AscentBuilder.ZeroLift(null, rho0CdAref, 0));
            }
        }

        // a stage burning for less than twice the pitchover's time pitches over for half of it
        [Fact]
        public void ThePitchoverTakesAtMostHalfTheStage()
        {
            var phases = new PhaseCollection { NewBurn(1, 1, 4096, 1024, 300, 6), NewBurn(0, 0, 768, 256, 300, 64) };

            PhaseCollection split = Ascent.SplitForPitchover(phases, 5 / TIME_SCALE, true);

            split[0].Bt.ShouldEqual(3 / TIME_SCALE, 1e-15);
            split[0].MinT.ShouldEqual(split[0].Bt, 0);
            split[0].MaxT.ShouldEqual(split[0].Bt, 0);
            split[1].Bt.ShouldEqual(3 / TIME_SCALE, 1e-15);
        }

        // The gravity turn split where guidance takes over the rest of its stage, without changing the phases it splits: the
        // gravity turn burns zeroLiftBt of the stage and guidance, steered, the rest, with the stage's end.  The last shutdown
        // stage is the upper stage, or with a shutdown only in the booster the steered end of the booster.
        [Theory]
        [InlineData(true, true, 3)]
        [InlineData(false, true, 3)]
        [InlineData(true, false, 2)]
        [InlineData(false, false, -1)]
        public void SplitForGuidance(bool boosterShutdown, bool upperShutdown, int lastShutdownStage)
        {
            var phases = new PhaseCollection { NewBurn(1, 1, 4096, 1024, 300, 64, boosterShutdown), NewBurn(0, 0, 768, 256, 300, 64, upperShutdown) };
            phases.FixLastShutdownStage();
            PhaseCollection pitchover = Ascent.SplitForPitchover(phases, 5 / TIME_SCALE, true);

            double restBt = pitchover[1].Bt;
            double maxT = pitchover[1].MaxT;
            double minM = pitchover[1].MinM;
            int pitchoverLastShutdown = pitchover.LastShutdownStage;
            double zeroLiftBt = 0.25 * restBt;

            PhaseCollection split = Ascent.SplitForGuidance(pitchover, zeroLiftBt);

            // the phases it split are untouched
            pitchover.Count.ShouldEqual(3);
            pitchover[1].Bt.ShouldEqual(restBt, 0);
            Assert.False(pitchover.ContinuesStage(1) || pitchover.HandsOverToGuidance(1));
            pitchover.LastShutdownStage.ShouldEqual(pitchoverLastShutdown);

            split.Count.ShouldEqual(4);
            Phase gravityTurn = split[1];
            Phase guided = split[2];

            Assert.True(split[0].Pitchover);
            Assert.True(gravityTurn.ZeroLift && gravityTurn.NoControl);
            Assert.True(!guided.ZeroLift && !guided.Pitchover && !guided.Unguided && guided.MassContinuity);
            Assert.True(!guided.NoControl && !guided.FixedControl);
            Assert.Equal(boosterShutdown, guided.AllowShutdown);
            guided.KSPStage.ShouldEqual(1);

            // the gravity turn burns its part of the stage and guidance the rest, for any time up to the stage's
            gravityTurn.Bt.ShouldEqual(zeroLiftBt, 0);
            (gravityTurn.Bt + guided.Bt).ShouldEqual(restBt, 1e-15);
            gravityTurn.MinT.ShouldEqual(0, 0);
            guided.MinT.ShouldEqual(0, 0);
            guided.MaxT.ShouldEqual(maxT, 0);
            guided.MinM.ShouldEqual(minM, 0);

            // the stage carries on from the pitchover and from the gravity turn, which hands over to guidance, which ends it
            Assert.True(split.ContinuesStage(0) && split.ContinuesStage(1));
            Assert.False(split.ContinuesStage(2) || split.ContinuesStage(3));
            Assert.True(split.HandsOverToGuidance(1));
            Assert.False(split.HandsOverToGuidance(0) || split.HandsOverToGuidance(2) || split.HandsOverToGuidance(3));
            split.LastShutdownStage.ShouldEqual(lastShutdownStage);
            if (lastShutdownStage >= 0)
                Assert.True(split.IsLastShutdownStage(split[lastShutdownStage]));

            // the gravity turn carries on the pitchover's pitch program, and nothing ties guidance's thrust to it
            split.SetControlContinuity();
            Assert.True(split[1].ControlContinuity);
            Assert.False(split[2].ControlContinuity || split[3].ControlContinuity);

            // guidance takes over from a gravity turn that ends its stage
            Assert.Throws<ArgumentException>(() => Ascent.SplitForGuidance(split, zeroLiftBt));
            Assert.Throws<ArgumentException>(() => Ascent.SplitForGuidance(phases, zeroLiftBt));
        }

        // the burn before a coast-during is no part of a stage carrying on into the next phase: a coast follows it
        [Fact]
        public void TheBurnBeforeACoastDuringEndsItsPart()
        {
            var phases = new PhaseCollection { NewBurn(0, 0, 768, 512, 300, 32), NewCoast(0, 0, 512), NewBurn(0, 0, 512, 256, 300, 32) };
            phases[1].MassContinuity = true;
            phases[2].MassContinuity = true;

            Assert.True(phases.IsDuringCoast(1));
            for (int p = 0; p < phases.Count; p++)
                Assert.False(phases.ContinuesStage(p) || phases.HandsOverToGuidance(p));
        }

        // a dynamic pressure that peaks at 4 at t = 1
        private static double PeakedQ(double t) => 4 * t * Math.Exp(1 - t);

        // the handover is where the dynamic pressure has fallen past its maximum to qGuidance
        [Theory]
        [InlineData(1)]
        [InlineData(0.2)]
        [InlineData(3.99)]
        public void TheHandoverIsPastMaxQ(double qGuidance)
        {
            double t = Ascent.HandoverTime(PeakedQ, 0, 6, qGuidance, out double qMax);

            Assert.InRange(t, 1, 6);
            PeakedQ(t).ShouldEqual(qGuidance, 1e-12);
            qMax.ShouldEqual(4, 1e-3);
        }

        // guidance takes over at max Q when the dynamic pressure never gets over qGuidance, and never when it never falls to it,
        // as for a zero qGuidance or a dynamic pressure still rising at the end, under qGuidance or not: max Q is still ahead
        [Fact]
        public void TheHandoverIsAtMaxQOrNever()
        {
            const double SPACING = 6.0 / 256;

            Assert.InRange(Ascent.HandoverTime(PeakedQ, 0, 6, 5, out _), 1 - SPACING, 1 + SPACING);
            Assert.True(double.IsNaN(Ascent.HandoverTime(PeakedQ, 0, 6, 0, out _)));
            Assert.True(double.IsNaN(Ascent.HandoverTime(PeakedQ, 0, 0.5, 1, out double qMax)));
            qMax.ShouldEqual(PeakedQ(0.5), 1e-15);
            Assert.True(double.IsNaN(Ascent.HandoverTime(PeakedQ, 0, 0.5, 5, out _)));
        }

        // The gravity turn carried on through the whole stage after it: flagged ZeroLift, unguided or not, with no control of its
        // own, and nothing else changed.  It carries on only from the gravity turn, into a new stage that burns.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CarryGravityTurn(bool unguided)
        {
            var phases = new PhaseCollection
            {
                NewBurn(2, 2, 8192, 4096, 300, 64, false), NewBurn(1, 1, 4096, 1024, 300, 64, false, unguided),
                NewBurn(0, 0, 768, 256, 300, 64)
            };
            phases.FixLastShutdownStage();
            PhaseCollection pitchover = Ascent.SplitForPitchover(phases, 5 / TIME_SCALE, true);
            double bt = pitchover[2].Bt;

            PhaseCollection carried = Ascent.CarryGravityTurn(pitchover, 2);

            // the phases it carried on through are untouched
            Assert.False(pitchover[2].ZeroLift);
            Assert.Equal(unguided, pitchover[2].Unguided);

            carried.Count.ShouldEqual(4);
            carried.LastShutdownStage.ShouldEqual(pitchover.LastShutdownStage);
            Assert.True(carried[1].ZeroLift && carried[2].ZeroLift && !carried[3].ZeroLift);
            Assert.True(!carried[2].Unguided && carried[2].NoControl && !carried[2].FixedControl && !carried[2].MassContinuity);
            carried[2].Bt.ShouldEqual(bt, 0);

            // each gravity turn ends its own stage, carrying on the pitch program of the one before it, and nothing ties the next
            // stage's control to it
            Assert.True(carried.ContinuesStage(0));
            Assert.False(carried.ContinuesStage(1) || carried.ContinuesStage(2) || carried.HandsOverToGuidance(1) || carried.HandsOverToGuidance(2));
            carried.SetControlContinuity();
            Assert.True(carried[1].ControlContinuity && carried[2].ControlContinuity);
            Assert.False(carried[3].ControlContinuity);

            // not past a phase that isn't the gravity turn
            Assert.Throws<ArgumentException>(() => Ascent.CarryGravityTurn(pitchover, 3));

            // guidance takes over from the last of them
            PhaseCollection split = Ascent.SplitForGuidance(carried, 0.25 * bt);
            split.Count.ShouldEqual(5);
            Assert.True(split[1].ZeroLift && split[2].ZeroLift && !split[3].ZeroLift && split[3].MassContinuity);
            split[2].Bt.ShouldEqual(0.25 * bt, 0);

            // The stage has no shutdown, so it burns all of its time, which held the handover at its end when the gravity turn
            // kept it as its least burn time: either part burns for any time up to the stage's, and the steered part's pinned
            // end mass burns it all.
            carried[2].MinT.ShouldEqual(bt, 0);
            split[2].MinT.ShouldEqual(0, 0);
            split[3].MinT.ShouldEqual(0, 0);
            split[3].MaxT.ShouldEqual(carried[2].MaxT, 0);
            Assert.True(split.HandsOverToGuidance(2) && !split.HandsOverToGuidance(1));
        }

        // the gravity turn never carries on into a coast, or into a burn that carries on its stage rather than starting a new one
        [Fact]
        public void TheGravityTurnStopsAtACoast()
        {
            var coast = new PhaseCollection { NewBurn(1, 1, 4096, 1024, 300, 64), NewCoast(0, 0, 768), NewBurn(0, 0, 768, 256, 300, 64) };
            var carriedOn = new PhaseCollection { NewBurn(1, 1, 4096, 2048, 300, 64), NewBurn(1, 1, 2048, 1024, 300, 32) };
            carriedOn[1].MassContinuity = true;

            Assert.Throws<ArgumentException>(() => Ascent.CarryGravityTurn(Ascent.SplitForPitchover(coast, 5 / TIME_SCALE, true), 2));
            Assert.Throws<ArgumentException>(() => Ascent.CarryGravityTurn(Ascent.SplitForPitchover(carriedOn, 5 / TIME_SCALE, true), 2));
        }

        // The end of the rocket is the last phase that steers to the target: no guided burn follows it, past coasts and
        // unguided stages.
        [Theory]
        [InlineData(false, false, false, true)]
        [InlineData(true, false, false, true)]
        [InlineData(true, true, false, false)]
        [InlineData(true, false, true, false)]
        [InlineData(true, true, true, false)]
        public void EndOfRocket(bool upper, bool upperGuided, bool coastDuring, bool expected)
        {
            var phases = new PhaseCollection { NewBurn(2, 2, 8192, 4096, 300, 64) };

            if (coastDuring)
            {
                phases.Add(NewCoast(2, 2, 4096));
                phases.Add(NewBurn(2, 2, 4096, 3072, 300, 16));
                phases[2].MassContinuity = true;
            }

            if (upper)
                phases.Add(NewBurn(1, 1, 768, 256, 300, 64, true, !upperGuided));

            Assert.Equal(expected, Ascent.EndOfRocket(phases, 0));
            Assert.True(Ascent.EndOfRocket(phases, phases.Count - 1));
        }

        // The phases a warm start transcribes from the old ones: one for one, whatever their steering, except for the parts of a
        // phase split here (the pitchover, the handover to guidance, or both out of one stage), which take it between them.
        [Fact]
        public void AlignPhases()
        {
            var phases = new PhaseCollection { NewBurn(2, 2, 8192, 4096, 300, 64, false), NewBurn(1, 1, 4096, 1024, 300, 64), NewCoast(1, 1, 1024), NewBurn(0, 0, 768, 256, 300, 64) };
            phases.FixLastShutdownStage();
            const double PITCHOVER = 5 / TIME_SCALE;

            PhaseCollection pitchover = Ascent.SplitForPitchover(phases, PITCHOVER, true);
            PhaseCollection booster = Ascent.SplitForGuidance(pitchover, 0.5 * pitchover[1].Bt);
            PhaseCollection carried = Ascent.CarryGravityTurn(pitchover, 2);
            PhaseCollection upper = Ascent.SplitForGuidance(carried, 0.5 * carried[2].Bt);
            PhaseCollection steered = Ascent.SplitForPitchover(phases, PITCHOVER, false);

            Assert.Equal(new[] { (0, false), (1, false), (2, false), (3, false) }, Optimizer.AlignPhases(phases, phases));
            Assert.Equal(new[] { (0, false), (1, false), (2, false), (3, false), (4, false), (5, false) }, Optimizer.AlignPhases(booster, booster));

            // the pitchover, out of a steered first stage
            Assert.Equal(new[] { (0, true), (0, false), (1, false), (2, false), (3, false) }, Optimizer.AlignPhases(pitchover, phases));
            // guidance after the gravity turn, out of the gravity turn or the steered rest of the stage after the pitchover
            Assert.Equal(new[] { (0, false), (1, true), (1, false), (2, false), (3, false), (4, false) }, Optimizer.AlignPhases(booster, pitchover));
            Assert.Equal(new[] { (0, false), (1, true), (1, false), (2, false), (3, false), (4, false) }, Optimizer.AlignPhases(booster, steered));
            // all three out of a steered first stage
            Assert.Equal(new[] { (0, true), (0, true), (0, false), (1, false), (2, false), (3, false) }, Optimizer.AlignPhases(booster, phases));
            // the gravity turn carried through the next stage, out of it steered, and guidance taking over in it
            Assert.Equal(new[] { (0, false), (1, false), (2, false), (3, false), (4, false) }, Optimizer.AlignPhases(carried, pitchover));
            Assert.Equal(new[] { (0, false), (1, false), (2, true), (2, false), (3, false), (4, false) }, Optimizer.AlignPhases(upper, carried));
            Assert.Equal(new[] { (0, false), (1, false), (2, true), (2, false), (3, false), (4, false) }, Optimizer.AlignPhases(upper, pitchover));

            // phases that don't line up
            Assert.Null(Optimizer.AlignPhases(phases, pitchover));
            Assert.Null(Optimizer.AlignPhases(booster, booster.GetRange(0, 4)));
        }

        // TheStandardPeriapsis (TheStandardRisesThroughTheAtmosphere's fixture), with its first stage flown as a pitchover and a
        // zero-lift gravity turn, until guidance takes over the rest of it past max Q
        [Fact]
        public void TheStandardFliesAPitchoverAndAGravityTurnToGuidance()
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

            Ascent.AscentBuilder Builder() => Ascent.Builder()
               .Initial(r0, v0, u0, 0, MU, RBODY)
               .AerodynamicConstants(0.5, 10, 1.225, 7200, 7.29211585e-5 * V3.northpole)
               .SetTarget(PE_R, AP_R, PE_R, incT, 0, 0, 0, true, false, false)
               .AddStage(49119.7842689869, 7114.2513992454, thrust1, 288.000034332275, 3, 3, ispCurrent: 260)
               .AddStage(2848.62586760223, 1363.71123994759, thrust2, 270.15767003304, 1, 1)
               .AddCoast(678.290157913434, 678.290157913434, 0, 450, 1, 1)
               .AddStage(678.290157913434, 177.582604389742, thrust3, 230.039271734103, 0, 0, true, false)
               .PadStart(RISE, qGuidance: Q_GUIDANCE);

            Ascent ascent = Builder().Build();
            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            LogPitchover(psg, solution);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            ThrustDirectionChecks.ShouldFollowThePlan(solution);

            // the rise, the pitchover, the gravity turn and guidance in the first stage, then the rocket's other phases
            solution.Segments.ShouldEqual(7);
            solution.Phases[0].Rise.ShouldBeTrue();
            Assert.True(solution.Phases[1].Pitchover && !solution.Phases[1].ZeroLift);
            Assert.True(solution.Phases[2].ZeroLift && !solution.Phases[2].Pitchover);
            for (int p = 3; p < solution.Segments; p++)
                Assert.False(solution.Phases[p].Pitchover || solution.Phases[p].ZeroLift);
            Assert.True(solution.Phases[3].MassContinuity && !solution.Phases[3].Unguided);
            for (int p = 0; p < 4; p++)
                solution.KSPStage(p).ShouldEqual(3);
            Assert.False(solution.Phases[1].PropellantLeft || solution.Phases[2].PropellantLeft);

            // the mass carries across from the pitchover to the gravity turn, and from it to guidance
            solution.State(2, solution.StartTime(2)).M.ShouldEqual(solution.State(1, solution.EndTime(1)).M, 1e-6);
            solution.State(3, solution.StartTime(3)).M.ShouldEqual(solution.State(2, solution.EndTime(2)).M, 1e-6);

            // guidance takes over where the dynamic pressure has fallen past max Q to Q_GUIDANCE, and steers off the velocity
            InterpolantLayout handover = solution.State(2, solution.EndTime(2));
            double qHandover = solution.Aero.DynamicPressure(handover.R, handover.V);
            InterpolantLayout before = solution.State(2, solution.EndTime(2) - 1);
            Assert.InRange(qHandover, Q_GUIDANCE * (1 - 1e-3), Q_GUIDANCE * (1 + 1e-4));
            Assert.True(solution.Aero.DynamicPressure(before.R, before.V) > qHandover);
            var guidedKnots = new List<double>();
            solution.Knots(3, guidedKnots);
            double maxAoA = 0;
            foreach (double t in guidedKnots)
            {
                InterpolantLayout x = solution.State(3, t);
                maxAoA = Math.Max(maxAoA, solution.Aero.AngleOfAttack(x.R, x.V, x.U));
            }

            Logger.Print($"guided booster max AoA {Rad2Deg(maxAoA):F3}°");
            Assert.True(maxAoA > Deg2Rad(0.1));

            // The pitchover burns for its 5 s, the thrust turned by an angle growing linearly to its kick, about the horizontal
            // axis of its pitch program's turn, from a direction moving from straight up, where the vertical rise ends, to the
            // velocity relative to the surface, which the rise leaves off straight up by its drift (AscentProblem.
            // PitchoverDirection).
            (solution.EndTime(1) - solution.StartTime(1)).ShouldEqual(5, 1e-9);
            V3 up = solution.R(solution.StartTime(1)).normalized;
            V3 offset = solution.PitchoverOffset;
            double kickAngle = offset.magnitude;
            Assert.InRange(kickAngle, Deg2Rad(0.1), Deg2Rad(10));
            V3.Dot(offset.normalized, up).ShouldBeZero(1e-9);
            InterpolantLayout top = solution.State(1, solution.StartTime(1));
            top.U.normalized.ShouldEqual(up, 1e-9);
            double riseDrift = V3.Angle(solution.Aero.SurfaceVelocity(top.R, top.V), up);
            Logger.Print($"the rise ends with the velocity {Rad2Deg(riseDrift):F3}° from straight up");
            Assert.InRange(riseDrift, Deg2Rad(0.1), Deg2Rad(0.5));
            for (int i = 0; i <= 10; i++)
            {
                double t = solution.StartTime(1) + 5.0 * i / 10;
                InterpolantLayout x = solution.State(1, t);
                V3 along = ((10 - i) * up + i * solution.Aero.SurfaceVelocity(x.R, x.V).normalized).normalized;
                x.U.normalized.ShouldEqual(Q3.AngleAxis(kickAngle * i / 10, offset) * along, 1e-9);
            }

            // The heading the rise is flown at is the one the pitchover's thrust leaves straight up in, which the copies keep: the
            // turn's tilt and the velocity's drift.  A turn about the pole to the launch site (RotateToLaunchSite) turns the turn
            // with it, and leaves the heading as it is, as headings are local.
            V3 drift = solution.Aero.SurfaceVelocity(top.R, top.V).normalized;
            solution.PitchoverHeading.ShouldEqual(Astro.ECIToPitchHeading(up, V3.Cross(offset, up) + drift - V3.Dot(drift, up) * up).heading, 1e-9);
            solution.PitchoverHeading.ShouldEqual(psg.Solution!.PitchoverHeading, 0);
            double endHeading = Astro.ECIToPitchHeading(up, solution.State(1, solution.EndTime(1)).U).heading;
            Logger.Print($"the pitchover ends heading {Rad2Deg(ClampPi(endHeading - solution.PitchoverHeading)):E2}° from its kick");
            using (Solution turned = solution.DeepCopy())
            {
                turned.RotateToLaunchSite(Q3.AngleAxis(Deg2Rad(10), V3.northpole) * turned.R(turned.T0));
                turned.PitchoverHeading.ShouldEqual(solution.PitchoverHeading, 0);
                V3 turnedUp = turned.R(turned.StartTime(1)).normalized;
                Assert.True((turnedUp - up).magnitude > 0.1);
                turned.PitchoverOffset.magnitude.ShouldEqual(kickAngle, 1e-12);
                V3.Dot(turned.PitchoverOffset, turnedUp).ShouldBeZero(1e-9 * kickAngle);
                Astro.ECIToPitchHeading(turnedUp, V3.Cross(turned.PitchoverOffset, turnedUp)).heading
                   .ShouldEqual(Astro.ECIToPitchHeading(up, V3.Cross(offset, up)).heading, 1e-9);
                Astro.ECIToPitchHeading(turnedUp, turned.State(1, turned.EndTime(1)).U).heading.ShouldEqual(endHeading, 1e-9);
            }

            // the gravity turn flies turned from the velocity by the turn decayed from the kick at its start
            var knots = new List<double>();
            solution.Knots(2, knots);
            foreach (double t in knots)
            {
                InterpolantLayout x = solution.State(2, t);
                double decayed = kickAngle * Math.Exp(-(t - solution.EndTime(1)) / AscentProblem.PITCH_OFFSET_DECAY_TIME);
                V3 along = solution.Aero.SurfaceVelocity(x.R, x.V).normalized;
                x.U.normalized.ShouldEqual(Q3.AngleAxis(decayed, offset) * along, 1e-9);
                x.T.ShouldEqual(1, 1e-12);
            }

            (V3 rf, V3 vf) = solution.TerminalStateVectors();
            (double smaf, double eccf, double incf, _, _, _, _) = Astro.KeplerianFromStateVectors(MU, rf, vf);
            smaf.ShouldEqual((PE_R + AP_R) / 2, 1e-4);
            eccf.ShouldEqual((AP_R - PE_R) / (AP_R + PE_R), 1e-4);
            incf.ShouldEqual(incT, 1e-4);

            // as the solver does between solves on the pad: warm started from the pitchover, the gravity turn and guidance, with
            // the pitch program's turn
            Ascent again = Builder().OldSolution(psg.Solution!).Build();
            again.Run();

            Optimizer psg2 = again.GetOptimizer() ?? throw new Exception("null optimizer");
            psg2.Success().ShouldBeTrue();
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-5);
            Assert.InRange(psg2.Iterations, 0, 10);
        }

        // KerbinTests' Mainsail Tin Can as one burn from Kerbin's pad to an 80 km circular orbit.  Its only stage is the end of
        // the rocket, so the pitchover pass flies the gravity turn and guidance after it in that stage at once.
        [Fact]
        public void ASingleStageHandsOverToGuidanceInItsOnlyStage()
        {
            const double KERBIN_MU = 3531600000000;
            const double KERBIN_R = 600000;
            const double PE_R = KERBIN_R + 80000;

            Ascent.AscentBuilder Builder() => Ascent.Builder()
               .AddStage(79699.9986022711, 15700.0014199451, 1500000.09246676, 310.000018173591, 0, 0, allowShutdown: true,
                    ispCurrent: 285.387620615011, minThrottle: 0.0)
               .Initial(new V3(365592.912061998, -475862.737003702, -1017.92554628857), new V3(138.749920001822, 106.593409136045, 5.05460467277035E-06),
                    new V3(0.608250428397881, -0.793743408918215, -0.00172494351863861), 0, KERBIN_MU, KERBIN_R)
               .AerodynamicConstants(0.5, 19.6, 1.22497705725583, 6797.80562531277, new V3(0, 0, 0.000291570900559802))
               .SetTarget(PE_R, PE_R, PE_R, 0, 0, 0, 0, false, false, false)
               .PadStart(RISE, qGuidance: Q_GUIDANCE);

            Ascent ascent = Builder().Build();
            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();

            LogPitchover(psg, solution);

            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            ThrustDirectionChecks.ShouldFollowThePlan(solution);

            // the rise, the pitchover, the gravity turn and guidance, all in the one stage
            solution.Segments.ShouldEqual(4);
            solution.Phases[0].Rise.ShouldBeTrue();
            Assert.True(solution.Phases[1].Pitchover);
            Assert.True(solution.Phases[2].ZeroLift && solution.Phases[2].MassContinuity);
            Assert.True(!solution.Phases[3].ZeroLift && !solution.Phases[3].Unguided && solution.Phases[3].MassContinuity);
            for (int p = 0; p < 4; p++)
                solution.KSPStage(p).ShouldEqual(0);

            // guidance takes over where the dynamic pressure has fallen past max Q to Q_GUIDANCE
            InterpolantLayout handover = solution.State(2, solution.EndTime(2));
            InterpolantLayout before = solution.State(2, solution.EndTime(2) - 1);
            double qHandover = solution.Aero.DynamicPressure(handover.R, handover.V);
            Assert.InRange(qHandover, Q_GUIDANCE * (1 - 1e-3), Q_GUIDANCE * (1 + 1e-4));
            Assert.True(solution.Aero.DynamicPressure(before.R, before.V) > qHandover);

            (V3 rf, V3 vf) = solution.TerminalStateVectors();
            (double smaf, double eccf, double incf, _, _, _, _) = Astro.KeplerianFromStateVectors(KERBIN_MU, rf, vf);
            smaf.ShouldEqual(PE_R, 1e-5);
            eccf.ShouldBeZero(1e-5);
            incf.ShouldBeZero(1e-5);

            // as the solver does between solves on the pad, warm started from the pitchover, the gravity turn and guidance
            Ascent again = Builder().OldSolution(psg.Solution!).Build();
            again.Run();

            Optimizer psg2 = again.GetOptimizer() ?? throw new Exception("null optimizer");
            psg2.Success().ShouldBeTrue();
            psg2.InitialPrimalFeasibility.ShouldBeZero(1e-5);
            Assert.InRange(psg2.Iterations, 0, 10);
        }

        // a pad solve in vacuum flies the pitchover with no gravity turn after it: the rest of the first stage is steered, from
        // the thrust the pitchover ends at
        [Fact]
        public void NoGravityTurnInVacuum()
        {
            Ascent ascent = Titan2Builder().Build();
            ascent.Run();

            Optimizer psg = ascent.GetOptimizer() ?? throw new Exception("null optimizer");
            psg.PrimalFeasibility.ShouldBeZero(1e-5);
            using Solution solution = (psg.Solution ?? throw new Exception("null solution")).DeNormalized();
            LogPitchover(psg, solution);
            ThrustDirectionChecks.ShouldFollowThePlan(solution);

            solution.HasRise.ShouldBeTrue();
            solution.Segments.ShouldEqual(4);
            Assert.True(solution.Phases[1].Pitchover);
            foreach (Phase phase in solution.Phases)
                Assert.False(phase.ZeroLift);

            // the rest of the stage burns, and its control starts at the thrust the pitchover ends at: its first control is at its
            // first collocation point, which the solution passes through, tied to the pitchover's pitch program at the state
            // they share
            Assert.True(solution.EndTime(2) - solution.StartTime(2) > 60);
            var knots = new List<double>();
            solution.Knots(2, knots);
            solution.State(2, knots[0]).U.normalized.ShouldEqual(solution.State(1, solution.EndTime(1)).U.normalized, 1e-3);
        }

        // the kick, its heading and the pitchover time, for the report on the atmospheric solves
        internal static void LogPitchover(Optimizer psg, Solution solution)
        {
            int o = solution.FirstSolved;
            if (!solution.Phases[o].Pitchover)
            {
                Logger.Print($"no pitchover: iterations {psg.Iterations} primal feasibility {psg.PrimalFeasibility}");
                return;
            }

            // the kick is the pitch program's turn from the velocity relative to the surface, the pitch where the pitchover's
            // thrust ends up from straight up at its start, and the handover the jump in the thrust direction from it to the next
            // phase's
            InterpolantLayout start = solution.State(o, solution.StartTime(o));
            InterpolantLayout end = solution.State(o, solution.EndTime(o));
            InterpolantLayout turn = solution.State(o + 1, solution.StartTime(o + 1));
            double kick = solution.PitchoverOffset.magnitude;
            double pitch = SafeAcos(V3.Dot(end.U.normalized, start.R.normalized));
            double heading = Astro.HeadingForVelocity(start.R, end.U);
            double handover = SafeAcos(V3.Dot(end.U.normalized, turn.U.normalized));
            double pitchover = solution.EndTime(o) - solution.StartTime(o);
            double gravityTurn = solution.EndTime(o + 1) - solution.StartTime(o + 1);

            Logger.Print(
                $"pitchover: kick {Rad2Deg(kick):F3}° to {Rad2Deg(pitch):F3}° from up, heading {Rad2Deg(heading):F3}° time {pitchover:F3} s, " +
                $"handover {Rad2Deg(handover):E2}°, " +
                $"gravity turn {gravityTurn:F3} s, " +
                $"rise {solution.StartTime(o) - solution.T0:F3} s, Vgo {solution.Vgo(0):F3} m/s, Tgo {solution.Tgo(0):F3} s, iterations {psg.Iterations}, " +
                $"primal feasibility {psg.PrimalFeasibility}");

            // and where guidance takes over from the gravity turn: its dynamic pressure, and the jump in the thrust direction
            if (!PhaseCollection.ContinuesStage(solution.Phases, o + 1))
                return;

            InterpolantLayout turnEnd = solution.State(o + 1, solution.EndTime(o + 1));
            InterpolantLayout guided = solution.State(o + 2, solution.StartTime(o + 2));
            double q = solution.Aero.DynamicPressure(turnEnd.R, turnEnd.V);
            double jump = SafeAcos(V3.Dot(turnEnd.U.normalized, guided.U.normalized));

            Logger.Print(
                $"guidance: takes over at MET {solution.EndTime(o + 1):F3} s, altitude {turnEnd.R.magnitude - solution.Aero.RBody:F1} m, Q {q:F3} Pa, " +
                $"thrust jump {Rad2Deg(jump):F3}°, guided {solution.EndTime(o + 2) - solution.StartTime(o + 2):F3} s");
        }
    }
}
