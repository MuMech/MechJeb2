/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Linq;
using MechJebLib.Primitives;
using MechJebLib.PSG.Terminal;
using MechJebLib.Rootfinding;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.PSG
{
    public partial class Ascent : AsyncJob
    {
        private readonly Problem _problem;
        private Optimizer? _optimizer;
        private readonly PhaseCollection _phases;
        private readonly FlightPlan? _flightPlan;
        private readonly bool _fixedBurnTime;
        private readonly int _optimizerTimeout;
        private readonly AscentGuesser _guesser;

        // the time the pitchover ramps the thrust from straight up to the kick, in seconds
        // FIXME: fixed, not taken from the rocket
        private const double PITCHOVER_TIME = 5;

        private Ascent(Problem problem, PhaseCollection phases, FlightPlan? flightPlan, Solution? oldSolution, bool fixedBurnTime, int optimizerTimeout)
        {
            _problem = problem;
            _phases = phases;
            _flightPlan = flightPlan;
            _solution = oldSolution;
            _fixedBurnTime = fixedBurnTime;
            _optimizerTimeout = optimizerTimeout;
            _guesser = new AscentGuesser(_problem, _flightPlan);
        }

        // A pad start (AscentBuilder.PadStart) flies the pitchover at the start of its first stage (SplitForPitchover), and with
        // Problem.ZeroLift the zero-lift gravity turn after it, carried up the rocket a stage at a time (CarryGravityTurn) until
        // guidance takes over the rest of a stage past max Q (SplitForGuidance).  Without one every stage is steered.
        private bool PadPitchover => _problem.PadStart && !_phases[0].Coast;

        private bool PadZeroLift => PadPitchover && _problem.ZeroLift;

        // Guidance takes over from the gravity turn in passes after the pitchover's (AddGravityTurns), or in the pitchover's own
        // pass when the first stage is the end of the rocket.
        private bool HandoverAfterPitchover => PadZeroLift && !EndOfRocket(_phases, 0);

        /// <summary>
        ///     The phases with the first stage split into the pitchover and the rest of the stage.  A copy of the first phase,
        ///     flagged Pitchover, goes in front of it, and the first phase itself carries on with mass continuity from the
        ///     pitchover: flagged ZeroLift with zeroLift, otherwise steered as the stage was, with its control starting where the
        ///     pitchover's ends (PhaseCollection.SetControlContinuity).  The pitchover burns for pitchoverTime (normalized), or
        ///     half the stage if that is shorter, and the rest of the stage after it (all of it for a stage without a shutdown,
        ///     whose end mass stays pinned): its Bt is only the guess the warm start reads.  The phases passed in are not
        ///     changed.
        /// </summary>
        internal static PhaseCollection SplitForPitchover(PhaseCollection phases, double pitchoverTime, bool zeroLift)
        {
            Check.True(phases.Count > 0 && !phases[0].Coast, "the pitchover splits a first phase that burns");

            PhaseCollection split = phases.DeepCopy();

            Phase rest = split[0];
            Phase pitchover = rest.DeepCopy();

            pitchover.Pitchover = true;
            pitchover.Unguided = false;
            pitchover.Bt = pitchover.MinT = pitchover.MaxT = Min(pitchoverTime, 0.5 * rest.Bt);

            if (zeroLift)
            {
                rest.ZeroLift = true;
                rest.Unguided = false;
            }

            rest.MassContinuity = true;
            rest.Bt -= pitchover.Bt;
            rest.MinT = 0;

            split.Insert(0, pitchover);

            if (split.LastShutdownStage >= 0)
                split.LastShutdownStage++;

            return split;
        }

        private PhaseCollection PitchoverPhases() => SplitForPitchover(_phases, PITCHOVER_TIME / _problem.Scale.TimeScale, PadZeroLift);

        /// <summary>
        ///     The phases with the zero-lift gravity turn's last phase split where guidance takes over the rest of its stage: a
        ///     copy of the gravity turn, steered, follows it with mass continuity from it, and the gravity turn burns for
        ///     zeroLiftBt (normalized) of the stage, the steered part the rest.  The handover is held past max Q at
        ///     Problem.QGuidance (AscentProblem.HandoverConstraints), and the stage's end, its staging and its end mass are the
        ///     steered part's (PhaseCollection.ContinuesStage), and either part burns for any time up to the stage's.  Nothing
        ///     ties the steered part's thrust to the gravity turn's at the handover.  As in SplitForPitchover the Bts are only
        ///     the guess the warm start reads, and the phases passed in are not changed.
        /// </summary>
        internal static PhaseCollection SplitForGuidance(PhaseCollection phases, double zeroLiftBt)
        {
            int z = phases.FindLastIndex(p => p.ZeroLift);
            Check.True(z >= 0 && !phases.ContinuesStage(z), "guidance takes over from a zero-lift gravity turn that ends its stage");

            PhaseCollection split = phases.DeepCopy();

            Phase gravityTurn = split[z];
            Phase guided = gravityTurn.DeepCopy();

            guided.ZeroLift = false;
            guided.Unguided = false;
            guided.MassContinuity = true;
            guided.MinT = 0;
            guided.Bt = Max(gravityTurn.Bt - zeroLiftBt, 0);

            // either part burns for any time up to the stage's: the stage's own least burn time (all of it for a stage without
            // a shutdown, whose end mass stays pinned at the steered part's end) would hold the handover at the stage's end
            gravityTurn.MinT = 0;
            gravityTurn.Bt = Min(zeroLiftBt, gravityTurn.Bt);

            split.Insert(z + 1, guided);

            // the steered part ends the stage now
            if (split.LastShutdownStage >= z)
                split.LastShutdownStage++;

            return split;
        }

        /// <summary>
        ///     The time in [t0, t1] at which the dynamic pressure q has fallen past its maximum to qGuidance: the first root
        ///     after the largest of samples + 1 evenly spaced samples (Brent preferring the side of it where q is no more than
        ///     qGuidance), or the time of that sample when q is no more than qGuidance there already.  NaN when q stays over
        ///     qGuidance from its maximum to t1, or is still rising at t1 (its largest sample is the last), where a handover
        ///     would be before max Q.  qMax is the largest sample.
        /// </summary>
        internal static double HandoverTime(Func<double, double> q, double t0, double t1, double qGuidance, out double qMax, int samples = 256)
        {
            double[] qs = new double[samples + 1];
            int max = 0;

            for (int i = 0; i <= samples; i++)
            {
                qs[i] = q(Time(i));
                if (qs[i] > qs[max])
                    max = i;
            }

            qMax = qs[max];

            for (int i = max; i <= samples; i++)
            {
                if (qs[i] > qGuidance)
                    continue;

                if (i == max)
                    return max < samples ? Time(max) : double.NaN;

                return BrentRoot.Solve((t, _) => q(t) - qGuidance, Time(i - 1), Time(i), qs[i - 1] - qGuidance, qs[i] - qGuidance, null,
                    sign: -1);
            }

            return double.NaN;

            double Time(int i) => i == samples ? t1 : t0 + (t1 - t0) * i / samples;
        }

        // The burn time (normalized, in this problem's units) of the optimizer's phase n of the old solution (its own phase
        // n + FirstSolved, after its vertical rise) from its start to where its dynamic pressure has fallen past max Q to
        // Problem.QGuidance (HandoverTime), along its own trajectory, flown as the gravity turn or steered: NaN when it doesn't,
        // with the largest dynamic pressure on it and the one at its end (normalized).
        private double HandoverBurnTime(Solution oldSolution, int n, out double qMax, out double qEnd)
        {
            Check.True(oldSolution.Normalized, "the handover is found on the normalized Solution");

            int p = n + oldSolution.FirstSolved;
            Scale oldToNewScale = oldSolution.Scale.ConvertTo(_problem.Scale);
            AeroModel aero = AeroModel.From(_problem);
            double t0 = oldSolution.StartTime(p);
            double t1 = oldSolution.EndTime(p);

            double handover = HandoverTime(Q, t0, t1, _problem.QGuidance, out qMax);
            qEnd = Q(t1);

            return (handover - t0) / oldToNewScale.TimeScale;

            // the dynamic pressure on the phase's own interpolant at t, normalized in this problem's units
            double Q(double t)
            {
                InterpolantLayout x = oldSolution.State(p, t);
                return aero.DynamicPressure(x.R / oldToNewScale.LengthScale, x.V / oldToNewScale.VelocityScale);
            }
        }

        // the last stage's dynamic pressure never falls past max Q to Problem.QGuidance, for guidance to take over
        private Exception NeverSlows(double qMax, double qEnd)
        {
            double pa = _problem.Scale.PressureScale;
            return new Exception($"the gravity turn never slows to {_problem.QGuidance * pa:F0} Pa of dynamic pressure, where guidance takes " +
                $"over (max Q {qMax * pa:F0} Pa, {qEnd * pa:F0} Pa when the last stage burns out)");
        }

        /// <summary>
        ///     The phases with the zero-lift gravity turn carried on through all of phase n, the stage after the gravity turn's:
        ///     flagged ZeroLift, with no control of its own, and with nothing else about it changed (its burn, its staging and
        ///     its shutdown are the stage's).  Nothing ties the next stage's control to it.  The phases passed in are not
        ///     changed.
        /// </summary>
        internal static PhaseCollection CarryGravityTurn(PhaseCollection phases, int n)
        {
            Check.True(n > 0 && n < phases.Count && phases[n - 1].ZeroLift && !phases[n].Coast && !phases[n].MassContinuity,
                "the gravity turn carries on through the whole stage after it");

            PhaseCollection carried = phases.DeepCopy();

            carried[n].ZeroLift = true;
            carried[n].Unguided = false;

            return carried;
        }

        // Phase n is the end of the rocket: no guided burn after it steers to the target, so the gravity turn is never carried
        // through all of it, and guidance takes over in it.  A single stage is its own end.
        internal static bool EndOfRocket(PhaseCollection phases, int n) => !phases.Skip(n + 1).Any(p => !p.Coast && !p.Unguided);

        // the pad start's phases with the gravity turn through phase z: the rest of the first stage after the pitchover, and
        // each whole stage after it up to z (CarryGravityTurn)
        private PhaseCollection GravityTurnPhases(int z)
        {
            PhaseCollection phases = SplitForPitchover(_phases, PITCHOVER_TIME / _problem.Scale.TimeScale, true);

            for (int n = 2; n <= z; n++)
                phases = CarryGravityTurn(phases, n);

            return phases;
        }

        // the phases can carry the gravity turn through phase z: each whole stage up to it is one burn
        private static bool CanCarryGravityTurn(PhaseCollection phases, int z) =>
            z < phases.Count && Enumerable.Range(2, Max(z - 1, 0)).All(n => !phases[n].Coast && !phases[n].MassContinuity);

        // The phases of a re-solve on the pad, warm started from oldSolution: the first stage split into the pitchover and the
        // rest of it, and with PadZeroLift the gravity turn carried as far as the old solution's, where guidance takes over
        // after the same burn time.  An old solution without the handover is only transcribed by burn time
        // (Optimizer.TranscribePreviousSolution), so guidance taking over half way through the rest of the first stage is a
        // guess.
        private PhaseCollection PadPhases(Solution oldSolution)
        {
            PhaseCollection phases = PitchoverPhases();
            if (!PadZeroLift)
                return phases;

            // the old solution's last gravity turn that guidance takes over from, as the optimizer's phase (after the rise)
            int first = oldSolution.FirstSolved;
            int h = -1;
            for (int p = first; p < oldSolution.Segments; p++)
                if (oldSolution.Phases[p].ZeroLift && PhaseCollection.ContinuesStage(oldSolution.Phases, p))
                    h = p - first;

            if (h < 1 || !CanCarryGravityTurn(phases, h))
                return SplitForGuidance(phases, 0.5 * phases[1].Bt);

            double timeScale = oldSolution.Scale.ConvertTo(_problem.Scale).TimeScale;

            return SplitForGuidance(GravityTurnPhases(h),
                (oldSolution.EndTime(h + first) - oldSolution.StartTime(h + first)) / timeScale);
        }

        // The phases of the pitchover pass: the first stage split into the pitchover and the rest of it, which flies the
        // gravity turn with PadZeroLift.  When the first stage is the end of the rocket guidance takes over the rest of it in
        // the same pass, from the handover along the old solution's steered first stage.
        private PhaseCollection PadPitchoverPhases(Solution oldSolution)
        {
            PhaseCollection phases = PitchoverPhases();
            if (!PadZeroLift || HandoverAfterPitchover)
                return phases;

            double handover = HandoverBurnTime(oldSolution, 0, out double qMax, out double qEnd);
            if (!IsFinite(handover))
                throw NeverSlows(qMax, qEnd);

            return SplitForGuidance(phases, Max(handover - phases[0].Bt, 0));
        }

        private Optimizer NewOptimizer(Problem problem, PhaseCollection phases, ITerminal terminal, Optimizer.ObjectiveType objective) =>
            new Optimizer(problem, phases, _flightPlan, terminal, objective) { OptimizerTimeout = _optimizerTimeout, CancellationToken = CancelToken };

        private readonly Solution? _solution;

        public override void Run(object? o = null)
        {
            if (_solution == null)
            {
                _passCount = CountPasses();
                _optimizer = _fixedBurnTime
                    ? InitialBootstrappingFixed()
                    : InitialBootstrappingOptimized();
            }
            else
            {
                _optimizer = ConvergedOptimization(_solution);
            }
        }

        public Optimizer? GetOptimizer() => _optimizer;

        // a failed run, saying so when it was the per-run time limit that stopped it rather than the problem
        private Exception Failed(Optimizer psg, string what) => new Exception(FailureText(what, psg.TimedOut, _optimizerTimeout));

        internal static string FailureText(string what, bool timedOut, int timeoutMilliseconds) =>
            timedOut ? $"{what}: the optimizer timed out after {timeoutMilliseconds / 1000.0:F0} s" : what;

        private Optimizer ConvergedOptimization(Solution oldSolution)
        {
            Optimizer.ObjectiveType cost = _fixedBurnTime ? Optimizer.ObjectiveType.MAX_ENERGY : Optimizer.ObjectiveType.MIN_TIME;

            // On the pad the pitchover (and the gravity turn and the handover to guidance) is solved again with the rest, warm
            // started phase by phase from the pad solution before (which has them already) when the phases still line up.  In
            // flight the phases are the rocket's, unsplit.
            bool padPitchover = PadPitchover;
            var psg = NewOptimizer(_problem, padPitchover ? PadPhases(oldSolution) : _phases, _problem.Terminal, cost);
            if (padPitchover && psg.BootCompatible(oldSolution))
                psg.TranscribePreviousBootSolution(oldSolution);
            else
                psg.TranscribePreviousSolution(oldSolution);
            Solution? solution = psg.Run();

            if (!psg.Success() || solution == null)
                throw Failed(psg, "the re-solve did not converge, guidance keeps the last plan");

            return psg;
        }

        private Optimizer InitialBootstrappingFixed()
        {
            PhaseCollection bootPhases = _phases.DeepCopy();

            foreach (Phase p in bootPhases)
                p.Unguided = false;

            Solution solution = _guesser.InitialGuess(bootPhases, CancelToken);

            StartPass("every stage guided");
            var psg = NewOptimizer(_problem, bootPhases, _problem.Terminal, Optimizer.ObjectiveType.MAX_ENERGY);
            psg.TranscribePreviousBootSolution(solution);
            Solution? solution2 = RunPass(psg);

            if (!psg.Success() || solution2 == null)
                throw Failed(psg, "Target unreachable (fixed bootstrapping)");

            PhaseCollection bootphases2 = _phases.DeepCopy();

            StartPass("adding the unguided stages");
            var psg2 = NewOptimizer(_problem, bootphases2, _problem.Terminal, Optimizer.ObjectiveType.MAX_ENERGY);
            psg2.TranscribePreviousBootSolution(solution2);
            Solution? solution3 = RunPass(psg2);

            if (!psg2.Success() || solution3 == null)
                throw Failed(psg2, "Target unreachable");

            if (!PadPitchover)
                return psg2;

            Optimizer psg3 = AddPitchover(psg2, Optimizer.ObjectiveType.MAX_ENERGY);

            return HandoverAfterPitchover ? AddGravityTurns(psg3, Optimizer.ObjectiveType.MAX_ENERGY) : psg3;
        }

        // The first stage flies the pitchover and then the rest of the stage (the zero-lift gravity turn with PadZeroLift, and
        // guidance after it when the first stage is the end of the rocket), warm started from the solution with the first stage
        // steered, whose first phase the pitchover is split from.
        private Optimizer AddPitchover(Optimizer psg, Optimizer.ObjectiveType objective)
        {
            Solution solution = psg.Solution ?? throw new Exception("PSG internal error: no solution to add the pitchover to");

            string what = PadZeroLift ? "the pitchover and gravity turn" : "the pitchover";

            PrintDebug($"*** ADDING {what.ToUpperInvariant()} ***");
            StartPass($"adding {what}");
            var psg2 = NewOptimizer(_problem, PadPitchoverPhases(solution), _problem.Terminal, objective);
            psg2.TranscribePreviousBootSolution(solution);
            Solution? solution2 = RunPass(psg2);

            if (!psg2.Success() || solution2 == null)
                throw Failed(psg2, $"Target unreachable with {what}");

            return psg2;
        }

        // After the pitchover pass guidance takes over from the gravity turn in the first stage whose dynamic pressure falls past
        // max Q to Problem.QGuidance (AddGuidance).  Until it does the gravity turn is carried on through the whole of each
        // stage in turn and solved again (AddGravityTurnStage), except for the end of the rocket (EndOfRocket), where guidance
        // takes over at once, from the handover along its steered trajectory.  The gravity turn reaching a coast first, or the
        // end of the rocket never slowing to Problem.QGuidance, is beyond it.
        private Optimizer AddGravityTurns(Optimizer psg, Optimizer.ObjectiveType objective)
        {
            for (int z = 1;; z++)
            {
                Solution solution = psg.Solution ?? throw new Exception("PSG internal error: no solution to carry the gravity turn on from");

                double bt = HandoverBurnTime(solution, z, out _, out double qEnd);
                if (IsFinite(bt))
                    return AddGuidance(psg, z, bt, objective);

                int n = z + 1;
                PhaseCollection phases = GravityTurnPhases(z);
                Check.True(n < phases.Count, "PSG internal error: the gravity turn carried on past the end of the rocket");

                if (phases[n].Coast)
                {
                    double pa = _problem.Scale.PressureScale;
                    throw new Exception($"the gravity turn reaches a coast before slowing to {_problem.QGuidance * pa:F0} Pa of dynamic " +
                        $"pressure, where guidance takes over ({qEnd * pa:F0} Pa at the end of stage {phases[z].KSPStage})");
                }

                if (EndOfRocket(phases, n))
                {
                    bt = HandoverBurnTime(solution, n, out double qMax, out qEnd);
                    if (!IsFinite(bt))
                        throw NeverSlows(qMax, qEnd);

                    return AddGuidance(psg, n, bt, objective);
                }

                psg = AddGravityTurnStage(psg, n, objective);
            }
        }

        // The gravity turn carried on through the whole of stage n (CarryGravityTurn), warm started from the solution with the
        // stage steered.
        private Optimizer AddGravityTurnStage(Optimizer psg, int n, Optimizer.ObjectiveType objective)
        {
            Solution solution = psg.Solution ?? throw new Exception("PSG internal error: no solution to carry the gravity turn on from");

            PhaseCollection phases = GravityTurnPhases(n);
            int kspStage = phases[n].KSPStage;

            PrintDebug($"*** CARRYING THE GRAVITY TURN INTO STAGE {kspStage} ***");
            _passCount++;
            StartPass($"carrying the gravity turn into stage {kspStage}");
            var psg2 = NewOptimizer(_problem, phases, _problem.Terminal, objective);
            psg2.TranscribePreviousBootSolution(solution);
            Solution? solution2 = RunPass(psg2);

            if (!psg2.Success() || solution2 == null)
                throw Failed(psg2, $"Target unreachable with the gravity turn through stage {kspStage}");

            return psg2;
        }

        // Guidance steers the rest of stage z after the zero-lift gravity turn, from where the gravity turn's dynamic pressure
        // has fallen past max Q to Problem.QGuidance, zeroLiftBt into the stage, warm started from the solution with the stage
        // flown as the gravity turn or steered, which it is split from (SplitForGuidance).
        private Optimizer AddGuidance(Optimizer psg, int z, double zeroLiftBt, Optimizer.ObjectiveType objective)
        {
            Solution solution = psg.Solution ?? throw new Exception("PSG internal error: no solution to hand over to guidance");

            PrintDebug("*** HANDING OVER TO GUIDANCE AFTER MAX Q ***");
            StartPass("handing over to guidance after max Q");
            var psg2 = NewOptimizer(_problem, SplitForGuidance(GravityTurnPhases(z), zeroLiftBt), _problem.Terminal, objective);
            psg2.TranscribePreviousBootSolution(solution);
            Solution? solution2 = RunPass(psg2);

            if (!psg2.Success() || solution2 == null)
                throw Failed(psg2, "Target unreachable with guidance after max Q");

            return psg2;
        }

        private Optimizer InitialBootstrappingOptimized()
        {
            // only the first pass has every stage guided, the passes after it are on the real phases
            PhaseCollection bootPhases = _phases.DeepCopy();

            foreach (Phase p in bootPhases)
                p.Unguided = false;

            Solution? solution = _guesser.InitialGuess(bootPhases, CancelToken);

            PrintDebug("*** PHASE 1: DOING INITIAL ALL-GUIDED ROCKET ***");
            StartPass("every stage guided");
            var psg = NewOptimizer(_problem, bootPhases, _problem.Terminal, Optimizer.ObjectiveType.MIN_TIME);
            psg.TranscribePreviousBootSolution(solution);
            solution = RunPass(psg);

            if (!psg.Success() || solution == null)
                throw Failed(psg, "Target unreachable (bootstrapping)");

            if (_phases.Exists(p => p.Unguided))
            {
                PrintDebug("*** PHASE 4: ADDING BACK UNGUIDED STAGES ***");
                StartPass("adding the unguided stages");
                psg = NewOptimizer(_problem, _phases, _problem.Terminal, Optimizer.ObjectiveType.MIN_TIME);
                psg.TranscribePreviousBootSolution(solution);
                solution = RunPass(psg);

                if (!psg.Success() || solution == null)
                    throw Failed(psg, "Target unreachable (re-adding unguided stages)");
            }

            if (PadPitchover)
                psg = AddPitchover(psg, Optimizer.ObjectiveType.MIN_TIME);

            if (HandoverAfterPitchover)
                psg = AddGravityTurns(psg, Optimizer.ObjectiveType.MIN_TIME);

            return psg;
        }

        public static AscentBuilder Builder() => new AscentBuilder();
    }
}
