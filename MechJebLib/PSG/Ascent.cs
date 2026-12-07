/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Linq;
using MechJebLib.PSG.Terminal;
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

        // On the pad in an atmosphere the first stage flies the pitchover and then the zero-lift gravity turn (SplitForPitchover).
        // A rocket with no burn after its first would be left with nothing to steer to the target, and is solved without it.
        private bool PadPitchover => _problem.PadStart && _problem.H0 > 0 && !_phases[0].Coast && _phases.Skip(1).Any(p => !p.Coast);

        /// <summary>
        ///     The phases with the first stage split into the pitchover and the zero-lift gravity turn.  A copy of the first phase,
        ///     flagged Pitchover, goes in front of it, and the first phase itself is flagged ZeroLift, with mass continuity from the
        ///     pitchover.  The pitchover burns for pitchoverTime (normalized), or half the stage if that is shorter, and the
        ///     gravity turn for the rest of the stage (all of it for a stage without a shutdown, whose end mass stays pinned): its
        ///     Bt is only the guess the warm start reads.  The phases passed in are not changed.
        /// </summary>
        internal static PhaseCollection SplitForPitchover(PhaseCollection phases, double pitchoverTime)
        {
            Check.True(phases.Count > 0 && !phases[0].Coast, "the pitchover splits a first phase that burns");

            PhaseCollection split = phases.DeepCopy();

            Phase gravityTurn = split[0];
            Phase pitchover = gravityTurn.DeepCopy();

            pitchover.Pitchover = true;
            pitchover.Unguided = false;
            pitchover.Bt = pitchover.MinT = pitchover.MaxT = Min(pitchoverTime, 0.5 * gravityTurn.Bt);

            gravityTurn.ZeroLift = true;
            gravityTurn.Unguided = false;
            gravityTurn.MassContinuity = true;
            gravityTurn.Bt -= pitchover.Bt;
            gravityTurn.MinT = 0;

            split.Insert(0, pitchover);

            if (split.LastShutdownStage >= 0)
                split.LastShutdownStage++;

            return split;
        }

        private PhaseCollection PitchoverPhases() => SplitForPitchover(_phases, PITCHOVER_TIME / _problem.Scale.TimeScale);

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

            // On the pad the pitchover is solved again with the rest, warm started phase by phase from the pad solution before
            // (which has it already) when the phases still line up.  In flight the phases are the rocket's, unsplit.
            bool padPitchover = PadPitchover;
            var psg = NewOptimizer(_problem, padPitchover ? PitchoverPhases() : _phases, _problem.Terminal, cost);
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

            return PadPitchover ? AddPitchover(psg2, Optimizer.ObjectiveType.MAX_ENERGY) : psg2;
        }

        private Optimizer InitialBootstrappingOptimized()
        {
            Optimizer psg = InitialBootstrappingGuided();

            if (PadPitchover)
                psg = AddPitchover(psg, Optimizer.ObjectiveType.MIN_TIME);

            Solution? solution = psg.Solution;

            // The MIN_TIME objective effectively disables throttling, so run with MIN_THRUST_ACCEL to add it back
            if (psg.Objective == Optimizer.ObjectiveType.MIN_THRUST_ACCEL || solution == null)
                return psg;

            StartPass("adding throttling");
            var psg2 = NewOptimizer(_problem, psg.Phases, _problem.Terminal, Optimizer.ObjectiveType.MIN_THRUST_ACCEL);
            psg2.TranscribePreviousBootSolution(solution);
            Solution? solution2 = RunPass(psg2);

            if (!psg2.Success() || solution2 == null)
                return psg;

            return psg2;
        }

        // The first stage flies the pitchover and then the zero-lift gravity turn, warm started from the solution with every
        // stage steered, whose first phase the pitchover is split from.
        private Optimizer AddPitchover(Optimizer psg, Optimizer.ObjectiveType objective)
        {
            Solution solution = psg.Solution ?? throw new Exception("PSG internal error: no solution to add the pitchover to");

            PrintDebug("*** ADDING THE PITCHOVER AND ZERO-LIFT GRAVITY TURN ***");
            StartPass("adding the pitchover and gravity turn");
            var psg2 = NewOptimizer(_problem, PitchoverPhases(), _problem.Terminal, objective);
            psg2.TranscribePreviousBootSolution(solution);
            Solution? solution2 = RunPass(psg2);

            if (!psg2.Success() || solution2 == null)
                throw Failed(psg2, "Target unreachable with the pitchover and gravity turn");

            return psg2;
        }

        private Optimizer InitialBootstrappingGuided()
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

            return psg;
        }

        public static AscentBuilder Builder() => new AscentBuilder();
    }
}
