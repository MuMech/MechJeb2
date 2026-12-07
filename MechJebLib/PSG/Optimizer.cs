/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Threading;
using MechJebLib.Primitives;
using MechJebLib.PSG.Terminal;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.PSG
{
    public class Optimizer
    {
        public enum ObjectiveType { MIN_MASS_BURNED, MAX_ENERGY, MIN_THRUST_ACCEL, MIN_TIME }

        public readonly Problem Problem;
        public readonly PhaseCollection Phases;
        // the snapshot the AscentBuilder took, which nothing changes, so it is safe to read on the worker thread
        public readonly FlightPlan? FlightPlan;
        public readonly ITerminal Terminal;
        public readonly ObjectiveType Objective;
        private readonly VariableProxy _vars;

        private readonly alglib.minnlcreport _rep = new alglib.minnlcreport();
        private readonly alglib.ndimensional_sjac _constraintHandle;
        private readonly FsqpKktStop _kktStop = new FsqpKktStop();
        private alglib.minnlcstate _state = new alglib.minnlcstate();

        /// <summary>
        ///     External cancellation (e.g. the owning job being stopped).  Unlike the per-run timeout this aborts Run() with an
        ///     OperationCanceledException instead of returning null.
        /// </summary>
        public CancellationToken CancellationToken { get; set; }

        // the per-run timeout linked with CancellationToken, checked on every constraint evaluation
        public CancellationToken RunToken;

        public int Iterations;
        public int TerminationType;
        public double PrimalFeasibility;
        public double DualFeasibility;
        public double Complementarity;
        public double InitialPrimalFeasibility;
        public double Cost;
        public Solution? Solution;

        // the last Run() stopped at OptimizerTimeout rather than converging or failing
        public bool TimedOut;

        public const int DEFAULT_TIMEOUT = 120_000; // milliseconds

        public int    K                   => 3 * N + 1;
        public int    N                   { get; set; } = 7;
        public int    Maxits              { get; set; } = 4000;
        public double SQPTrustRegionLimit { get; set; } = 1e-6;
        public double Epsf                { get; set; } = 1e-9;
        public double ConstraintTolerance { get; set; } = 3e-9;
        public double OptimalityTolerance { get; set; } = FsqpKktStop.DEFAULT_OPTIMALITY_TOLERANCE; // zero never stops on this
        public double Diffstep            { get; set; } = 1e-9;
        public double Stpmax              { get; set; } = 10;
        public int    OptimizerTimeout    { get; set; } = DEFAULT_TIMEOUT; // milliseconds, per Run()
        public double ZeroCoastTime       { get; set; } = 1; // seconds, minimum coast of a burn-coast-burn with a nonzero first burn
        public double ZeroCoastMu         { get; set; } = 1e-6;

        public Optimizer(Problem problem, PhaseCollection phases, FlightPlan? flightPlan, ITerminal terminal, ObjectiveType objective)
        {
            Phases = phases.DeepCopy();
            Phases.SetControlContinuity();
            FlightPlan = flightPlan;
            Terminal = terminal;
            Objective = objective;
            _vars = new VariableProxy(Phases, Terminal, N);
            Problem = problem;
            _ascentProblem = new AscentProblem(this);
            _constraintHandle = (x, f, j, o) => _ascentProblem.ConstraintFunction(f, j, x, o);
            _xGuess = Array.Empty<double>();
            _nu = Array.Empty<double>();
            _nl = Array.Empty<double>();
        }

        // the root sum square of the violations of the nonlinear constraints f (the cost is f[0]) and of the box constraints
        // bndl and bndu on the variables x (ALGLIB starts from a guess outside the box constraints, such as a warm start
        // from a trajectory that does not begin at the initial position)
        private void CalculatePrimalFeasibility(double[] f, double[] x, double[] bndl, double[] bndu, bool debug = false)
        {
            Cost = f[0];
            PrimalFeasibility = 0;
            for (int i = 1; i < f.Length; i++)
            {
                double upper = f[i] - _nu[i - 1];
                double lower = _nl[i - 1] - f[i];

                if (upper > 0)
                {
                    if (upper > 1e-5 && debug)
                        PrintDebug($"constraint violation {i}: {f[i]} upper limit: {_nu[i - 1]} ({_ascentProblem.ConstraintNames[i]})");
                    PrimalFeasibility += upper * upper;
                }
                else if (lower > 0)
                {
                    if (lower > 1e-5 && debug)
                        PrintDebug($"constraint violation {i}: {f[i]} lower limit: {_nl[i - 1]} ({_ascentProblem.ConstraintNames[i]})");
                    PrimalFeasibility += lower * lower;
                }
            }

            for (int i = 0; i < x.Length; i++)
            {
                double upper = x[i] - bndu[i];
                double lower = bndl[i] - x[i];

                if (upper > 0)
                {
                    if (upper > 1e-5 && debug)
                        PrintDebug($"box constraint violation on variable {i}: {x[i]} upper limit: {bndu[i]}");
                    PrimalFeasibility += upper * upper;
                }
                else if (lower > 0)
                {
                    if (lower > 1e-5 && debug)
                        PrintDebug($"box constraint violation on variable {i}: {x[i]} lower limit: {bndl[i]}");
                    PrimalFeasibility += lower * lower;
                }
            }

            PrimalFeasibility = Sqrt(PrimalFeasibility);
        }

        private (double t0, double oldt0) TranscribePhasesFromOldSolution(int phaseStart, int phaseLimit, double t0, Solution oldSolution, Scale oldToNewScale,
            double oldt0, double oldtf)
        {
            double tbt = 0;
            double oldtbt = oldtf - oldt0;
            double frac = 1.0;

            if (!Phases[phaseStart].Coast)
            {
                for (int p = phaseStart; p < phaseLimit; p++)
                    tbt += Phases[p].Bt;

                frac = oldtbt > tbt ? oldtbt / tbt : 1.0;
            }

            for (int p = phaseStart; p < phaseLimit; p++)
            {
                Phase phase = Phases[p];
                PhaseProxy thisPhase = _vars[p];

                double m0 = phase.MassContinuity ? oldSolution.M(oldt0 * oldToNewScale.TimeScale) / oldToNewScale.MassScale : phase.M0;

                oldtbt = oldtf - oldt0;
                double bt = Phases[p].Coast ? oldtbt : Clamp(phase.Bt, 0, oldtbt / frac);
                double oldbt = bt * frac;
                oldbt = Min(oldbt, oldtf - oldt0);

                double h = bt / N;
                double oldh = oldbt / N;

                for (int k = 0; k < K; k++)
                {
                    int n = k / 3;
                    double dt = (n + _tau[k % 3]) * h;
                    double olddt = (n + _tau[k % 3]) * oldh;

                    TranscribePoint(oldSolution, oldToNewScale, k, thisPhase, phase, m0, oldt0 + olddt, dt);
                }

                if (phase.Coast)
                    thisPhase.M.First = m0;

                if (phase.FixedControl)
                    thisPhase.U.First = thisPhase.U.First.normalized;

                thisPhase.Bt() = bt;

                t0 += bt;
                oldt0 += oldbt;
            }

            return (t0, oldt0);
        }

        // this makes no assumptions about the phases in the old solution, just that
        // we must be doing burn / coast-burn or / burn-coast-burn, where the burns
        // may be multi-stage.  times on the old solution's timeline are MET in this problem's time units.
        // the old solution must be normalized, though it may have been normalized with a different Scale.
        public void TranscribePreviousSolution(Solution oldSolution)
        {
            Check.True(oldSolution.Normalized, "warm start needs the normalized Solution");

            _xGuess = new double[_vars.TotalVariables];
            _vars.WrapVars(_xGuess);

            Scale oldToNewScale = oldSolution.Scale.ConvertTo(Problem.Scale);
            // both clocks are MET, so this problem's start is the same instant on the old solution's normalized clock
            double oldtBar = Clamp(Problem.T0 * oldToNewScale.TimeScale, oldSolution.T0, oldSolution.Tf);
            (double oldburn1, double oldcoast, double oldburn2) = oldSolution.TgoSplit(oldtBar);

            double oldt0 = oldtBar / oldToNewScale.TimeScale;
            oldburn1 /= oldToNewScale.TimeScale;
            oldcoast /= oldToNewScale.TimeScale;
            oldburn2 /= oldToNewScale.TimeScale;

            int coastPhaseIndex = -1;

            for (int p = 0; p < Phases.Count; p++)
                if (Phases[p].Coast)
                    coastPhaseIndex = p;

            double t0 = Problem.T0;

            if (coastPhaseIndex > 0)
            {
                // transcribe the first burn phase(s)
                // FIXME: if there's no coast in the oldSolution, guess a coast?
                double oldtf1 = oldt0 + oldburn1;
                (t0, oldt0) = TranscribePhasesFromOldSolution(0, coastPhaseIndex, t0, oldSolution, oldToNewScale, oldt0, oldtf1);
            }
            else
            {
                // there's no new first burn phase, so skip any first burn phase in the old solution.
                oldt0 += oldburn1;
            }

            if (coastPhaseIndex >= 0)
            {
                // transcribe the coast phase
                double oldtf2 = oldt0 + oldcoast;
                (t0, oldt0) = TranscribePhasesFromOldSolution(coastPhaseIndex, coastPhaseIndex + 1, t0, oldSolution, oldToNewScale, oldt0, oldtf2);
            }
            else
            {
                // there's no new coast phase, so skip any coast phase in the old solution.
                oldt0 += oldcoast;
            }

            // transcribe the last burn phase(s)
            double oldtf3 = oldt0 + oldburn2;
            TranscribePhasesFromOldSolution(coastPhaseIndex + 1, Phases.Count, t0, oldSolution, oldToNewScale, oldt0, oldtf3);
        }

        // oldt is on the old solution's timeline in this problem's time units, the old solution is sampled in its own units
        // and converted to this problem's units.
        private void TranscribePoint(Solution oldSolution, Scale oldToNewScale, int k, PhaseProxy thisPhase, Phase phase, double m0, double oldt, double dt)
        {
            double oldtBar = oldt * oldToNewScale.TimeScale;
            V3 r = oldSolution.R(oldtBar) / oldToNewScale.LengthScale;
            V3 v = oldSolution.V(oldtBar) / oldToNewScale.VelocityScale;
            V3 u = oldSolution.U(oldtBar);

            thisPhase.R[k] = r;
            thisPhase.V[k] = v;

            if (!phase.Coast)
                thisPhase.M[k] = m0 - phase.Mdot * dt;

            if (phase.NoControl)
            {
                // no points to set
            }
            else if (phase.FixedControl)
            {
                // pick roughly the midpoint, or the end of the pitchover's ramp, its kick
                if (phase.Pitchover || k < K / 2)
                    thisPhase.U.First = u.normalized;
                thisPhase.T.First = phase.Coast ? 0.0 : 1.0;
            }
            else
            {
                if (k % 3 != 0)
                {
                    thisPhase.U[k] = u.normalized;
                    thisPhase.T[k] = 1.0;
                }
            }
        }

        private readonly double[] _tau = { 0, 0.5 - Sqrt(3) / 6, 0.5 + Sqrt(3) / 6 };

        // The first stage split into the pitchover and the zero-lift gravity turn (Ascent.SplitForPitchover) here, but not
        // yet in the old solution, which has it as its first phase.
        private bool SplitsFirstPhase(Solution oldSolution) => Phases[0].Pitchover && !oldSolution.Phases[0].Pitchover;

        /// <summary>
        ///     The old solution's phases line up with this optimizer's for TranscribePreviousBootSolution: the same phases, coasts
        ///     where the coasts are, or the same with the first stage not yet split into the pitchover and the gravity turn.
        /// </summary>
        public bool BootCompatible(Solution oldSolution)
        {
            int offset = SplitsFirstPhase(oldSolution) ? 1 : 0;

            if (oldSolution.Segments != Phases.Count - offset)
                return false;

            for (int p = 0; p < Phases.Count; p++)
            {
                int oldp = p > 0 ? p - offset : 0;

                if (Phases[p].Coast != oldSolution.CoastPhase(oldp))
                    return false;

                if (offset == 0 && Phases[p].Pitchover != oldSolution.Phases[oldp].Pitchover)
                    return false;
            }

            return true;
        }

        // the phases in the old solution must match the phases in this optimizer.
        // variables on the phases may change, but the number and order of phases must not.  The one exception is the first
        // stage split into the pitchover and the zero-lift gravity turn here but not in the old solution: the pitchover is
        // transcribed from the start of the old first phase, Phases[0].Bt of it, and the gravity turn from the rest of it.
        public void TranscribePreviousBootSolution(Solution oldSolution)
        {
            Check.True(oldSolution.Normalized, "warm start needs the normalized Solution");

            bool split = SplitsFirstPhase(oldSolution);

            Check.True(oldSolution.Segments == Phases.Count - (split ? 1 : 0), "the old solution's phases must match the optimizer's");

            _xGuess = new double[_vars.TotalVariables];
            _vars.WrapVars(_xGuess);

            Scale oldToNewScale = oldSolution.Scale.ConvertTo(Problem.Scale);

            double t0 = Problem.T0;
            double oldt0 = oldSolution.T0 / oldToNewScale.TimeScale;
            for (int p = 0; p < Phases.Count; p++)
            {
                Phase phase = Phases[p];
                PhaseProxy thisPhase = _vars[p];
                int oldp = split && p > 0 ? p - 1 : p;

                // the rest of the old phase, or the start of it for the pitchover split from it
                double oldEnd = oldSolution.EndTime(oldp) / oldToNewScale.TimeScale;
                if (split && p == 0)
                    oldEnd = oldt0 + Min(phase.Bt, 0.5 * (oldEnd - oldt0));
                double oldbt = oldEnd - oldt0;
                double m0 = phase.MassContinuity ? oldSolution.M(oldt0 * oldToNewScale.TimeScale) / oldToNewScale.MassScale : phase.M0;

                double bt = oldbt;
                if (!phase.Coast)
                    bt = Min(oldbt, phase.MaxT);

                double h = bt / N;
                double oldh = oldbt / N;

                for (int k = 0; k < K; k++)
                {
                    int n = k / 3;
                    double dt = (n + _tau[k % 3]) * h;
                    double olddt = (n + _tau[k % 3]) * oldh;

                    TranscribePoint(oldSolution, oldToNewScale, k, thisPhase, phase, m0, oldt0 + olddt, dt);
                }

                if (phase.Coast)
                    thisPhase.M.First = m0;

                // the pitchover split from a guided first phase kicks towards the velocity relative to the surface at its end,
                // where the zero-lift gravity turn after it starts
                if (split && phase.Pitchover)
                    thisPhase.U.First = AscentProblem.ZeroLiftDirection(Problem.W, thisPhase.R.Last, thisPhase.V.Last);

                if (phase.FixedControl)
                    thisPhase.U.First = thisPhase.U.First.normalized;

                thisPhase.Bt() = bt;

                t0 += bt;
                oldt0 += oldbt;
            }
        }

        private double[] _xGuess;
        private double[] _nu;
        private double[] _nl;
        private readonly AscentProblem _ascentProblem;

        private Solution UnSafeRun()
        {
            double[] x = new double[_vars.TotalVariables];
            double[] bndl = new double[_vars.TotalVariables];
            double[] bndu = new double[_vars.TotalVariables];
            bool[] boxConstrained = new bool[_vars.TotalVariables];
            _nl = new double[_vars.TotalConstraints];
            _nu = new double[_vars.TotalConstraints];
            double[] f = new double[_vars.TotalConstraints + 1];

            for (int i = 0; i < bndu.Length; i++)
            {
                bndu[i] = double.PositiveInfinity;
                bndl[i] = double.NegativeInfinity;
            }

            // box constraints on initial conditions

            PhaseProxy firstPhase = _vars[0];
            (int r0X, int r0Y, int r0Z) = firstPhase.R.Idx(0);
            (int v0X, int v0Y, int v0Z) = firstPhase.V.Idx(0);

            bndu[r0X] = bndl[r0X] = Problem.R0.x;
            bndu[r0Y] = bndl[r0Y] = Problem.R0.y;
            bndu[r0Z] = bndl[r0Z] = Problem.R0.z;
            bndu[v0X] = bndl[v0X] = Problem.V0.x;
            bndu[v0Y] = bndl[v0Y] = Problem.V0.y;
            bndu[v0Z] = bndl[v0Z] = Problem.V0.z;

            boxConstrained[r0X] = true;
            boxConstrained[r0Y] = true;
            boxConstrained[r0Z] = true;
            boxConstrained[v0X] = true;
            boxConstrained[v0Y] = true;
            boxConstrained[v0Z] = true;

            // box constraints on burntime
            for (int p = 0; p < Phases.Count; p++)
            {
                PhaseProxy thisPhase = _vars[p];
                int idx = thisPhase.BtIdx();

                bndl[idx] = Phases[p].MinT;
                bndu[idx] = Phases[p].MaxT;

                if (bndu[idx] <= bndl[idx])
                    boxConstrained[idx] = true;
            }

            for (int p = 0; p < Phases.Count; p++)
            {
                PhaseProxy thisPhase = _vars[p];

                Phase phase = Phases[p];

                if (phase.NoControl)
                    continue;

                if (phase.FixedControl)
                {
                    (int idxX, int idxY, int idxZ) = thisPhase.U.Idx(0);
                    bndl[idxX] = bndl[idxY] = bndl[idxZ] = -1.2;
                    bndu[idxX] = bndu[idxY] = bndu[idxZ] = 1.2;
                    continue;
                }

                for (int k = 0; k < K; k++)
                {
                    // skip non-collocated points
                    if (k % 3 == 0)
                        continue;
                    (int idxX, int idxY, int idxZ) = thisPhase.U.Idx(k);

                    bndl[idxX] = bndl[idxY] = bndl[idxZ] = -1.2;
                    bndu[idxX] = bndu[idxY] = bndu[idxZ] = 1.2;
                }
            }

            // box constraints on stage masses
            for (int p = 0; p < Phases.Count; p++)
            {
                PhaseProxy thisPhase = _vars[p];

                for (int k = 0; k < thisPhase.M.Length; k++)
                {
                    int idx = thisPhase.M.Idx(k);

                    bool doingContinuity = p > 0 && Phases[p].MassContinuity;

                    if (k == 0 && !doingContinuity)
                    {
                        // pin the initial mass if we aren't carrying over from a prior burn-coast-burn
                        bndu[idx] = bndl[idx] = Phases[p].M0;
                        boxConstrained[idx] = true;
                    }
                    else if (k == thisPhase.M.Length - 1 && !Phases[p].AllowShutdown && !Phases[p].Pitchover)
                    {
                        // pin the terminal mass if we aren't allowed to shut it down early (the pitchover never burns its
                        // stage out: the gravity turn after it does)
                        bndu[idx] = bndl[idx] = Phases[p].MinM;
                        boxConstrained[idx] = true;
                    }
                    else
                    {
                        bndu[idx] = Phases[p].M0;
                        bndl[idx] = Phases[p].MinM;
                    }
                }
            }

            // Initialize constraints to equality constraints
            for (int i = 0; i < _nl.Length; i++)
                _nu[i] = _nl[i] = 0;

            int ci = 0;

            // thrust magnitude inequality constraints
            foreach (Phase phase in Phases)
            {
                if (phase.NoControl)
                    continue;

                if (phase.FixedControl)
                {
                    _nl[ci] = phase.MinThrottle;
                    _nu[ci++] = 1.0;
                }
                else
                {
                    for (int i = 0; i < K; i++)
                    {
                        // only at collocation points
                        if (i % 3 == 0)
                            continue;
                        _nl[ci] = phase.MinThrottle;
                        _nu[ci++] = 1.0;
                    }
                }
            }

            // zero coast inequality constraints
            for (int p = 0; p < Phases.Count; p++)
            {
                if (!Phases.IsDuringCoast(p))
                    continue;

                _nl[ci] = 0;
                _nu[ci++] = double.PositiveInfinity;
            }

            alglib.sparsecreatecrsempty(_vars.TotalVariables, out alglib.sparsematrix j2);
            _ascentProblem.ConstraintFunction(f, j2, _xGuess, new AscentProblem.ConstraintArgs(true));

            CalculatePrimalFeasibility(f, _xGuess, bndl, bndu, true);

            PrintDebug($"Initial Cost: {Cost}");
            PrintDebug($"Initial PrimalFeasibility: {PrimalFeasibility}");
            InitialPrimalFeasibility = PrimalFeasibility;

            alglib.minnlccreate(_vars.TotalVariables, _xGuess, out _state);
            alglib.minnlcsetbc(_state, bndl, bndu);
            alglib.minnlcsetnlc2(_state, _nl, _nu);
            //alglib.minnlcsetstpmax(_state, Stpmax);
            alglib.minnlcsetalgosqp(_state);
            //alglib.minnlcsetalgogipm2(_state);
            alglib.minnlcsetcond3(_state, Epsf, SQPTrustRegionLimit, Maxits);

#if DEBUG && !NO_OPTGUARD
            alglib.minnlcoptguardgradient(_state, Diffstep);
            alglib.minnlcoptguardsmoothness(_state, 1);
#endif
            //alglib.trace_file("SQP,SQP.PROBINGONFAILURE,PREC.F6", "/tmp/trace.log");

            alglib.minnlcoptimize(_state, _constraintHandle, _kktStop.Attach(_state, ConstraintTolerance, OptimalityTolerance), null);
            alglib.minnlcresultsbuf(_state, ref x, _rep);

            TerminationType = _rep.terminationtype;
            Iterations = _rep.iterationscount;
            DualFeasibility = _kktStop.DualInfeasibility;
            Complementarity = _kktStop.Complementarity;

            PrintDebug("terminationtype: " + TerminationType);
            PrintDebug("iterations: " + Iterations);
            PrintDebug($"DualFeasibility: {DualFeasibility}");
            PrintDebug($"Complementarity: {Complementarity}");

            alglib.minnlcoptguardresults(_state, out alglib.optguardreport ogrep);

            if (ogrep.badgradsuspected)
                if (!DoubleMatrixSparsityValidation(ogrep.badgraduser, ogrep.badgradnum, boxConstrained, 5e-2))
                    throw new Exception(
                        $"badgradsuspected:\nuser:\n{DoubleMatrixString(ogrep.badgraduser)}\nnumerical:\n{DoubleMatrixString(ogrep.badgradnum)}\nsparsity check:\n{DoubleMatrixSparsityCheck(ogrep.badgraduser, ogrep.badgradnum, _ascentProblem.ConstraintNames, boxConstrained, 1e-2)}");

            if (ogrep.nonc0suspected)
                throw new Exception("nonc0suspected");

            if (ogrep.nonc1suspected)
                throw new Exception("nonc1suspected");

            alglib.sparsecreatecrsempty(_vars.TotalVariables, out alglib.sparsematrix jac);

            _ascentProblem.ConstraintFunction(f, jac, x, null);
            CalculatePrimalFeasibility(f, x, bndl, bndu, true);

            PrintDebug($"Cost: {Cost}");
            PrintDebug($"PrimalFeasibility: {PrimalFeasibility}");

            _vars.WrapVars(x);
            Solution solution = new SolutionBuilder(N, _vars, Problem, Phases, FlightPlan, _ascentProblem).Build();

            return solution;
        }

        public Solution? Run()
        {
            foreach (Phase phase in Phases)
                PrintDebug(phase.ToString());

            using var runCts = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
            runCts.CancelAfter(OptimizerTimeout);
            RunToken = runCts.Token;
            TimedOut = false;

            try
            {
                Solution = UnSafeRun();
                return Solution;
            }
            catch (OperationCanceledException) when (!CancellationToken.IsCancellationRequested)
            {
                // timed out, return null so bootstrapping can fall back to the previous stage
                TimedOut = true;
            }
            catch (alglib.alglibexception) when (RunToken.IsCancellationRequested)
            {
                // ALGLIB rewraps the OperationCanceledException thrown from our callback as a "non-ALGLIB exception".  A
                // timeout returns null, an external cancel aborts.
                CancellationToken.ThrowIfCancellationRequested();
                TimedOut = true;
            }
            catch (alglib.alglibexception e)
            {
                // alglibexception never passes its message to the base constructor, so Message is useless
                throw new Exception(e.msg, e);
            }

            return null;
        }

        public bool Success() => PrimalFeasibility <= 1e-4;

        /// <summary>Iterations of the run in progress, read from another thread while it runs.</summary>
        public int LiveIterations => _kktStop.Iterations;

        /// <summary>Largest constraint violation of the run in progress, in the solver's scaled units, NaN before the first iterate.</summary>
        public double LiveInfeasibility => _kktStop.PrimalInfeasibility;
    }
}
