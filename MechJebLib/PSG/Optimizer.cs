/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Threading;
using MechJebLib.ODE;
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

                if (phase.Pitchover)
                    thisPhase.U.First = OldPitchoverOffset(oldSolution, thisPhase);
                else if (phase.FixedControl)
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
            // both clocks are MET, so this problem's start is the same instant on the old solution's normalized clock, no earlier
            // than the old solution's own phases (after its vertical rise, which the optimizer never solves)
            double oldtBar = Clamp(Problem.T0 * oldToNewScale.TimeScale, oldSolution.StartTime(oldSolution.FirstSolved), oldSolution.Tf);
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

            FillPitchOffsets();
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
                // pick roughly the midpoint, or for the pitchover its last collocation point, near the thrust it ends at (at the
                // end itself the old solution is already the next phase's): only a heading for the pitchover's guess, whose
                // control is its pitch program's turn (IntegratePitchoverGuess, OldPitchoverOffset)
                if (phase.Pitchover ? k <= K - 2 : k < K / 2)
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

        /// <summary>
        ///     The old phase each of these phases is transcribed from, and whether it takes only the start of what is left of it.
        ///     A phase that carries its stage on into the next phase here (PhaseCollection.ContinuesStage) where the old phase
        ///     ends its stage is split from the old phase: it takes the start of it, and the phases after it the rest, up to the
        ///     one that ends the stage as the old phase did.  That is the first stage split into the pitchover and the rest of
        ///     it (Ascent.SplitForPitchover), a gravity turn or a steered stage split into the gravity turn and guidance after it
        ///     (Ascent.SplitForGuidance), or both at once out of a single stage.  Otherwise the phases are the old ones, one for
        ///     one, whatever their steering.  Null when the phases don't line up so.
        /// </summary>
        internal static (int Old, bool Start)[]? AlignPhases(PhaseCollection phases, IList<Phase> oldPhases)
        {
            var alignment = new (int Old, bool Start)[phases.Count];
            int q = 0;

            for (int p = 0; p < phases.Count; p++)
            {
                if (q >= oldPhases.Count)
                    return null;

                bool start = phases.ContinuesStage(p) && !PhaseCollection.ContinuesStage(oldPhases, q);
                alignment[p] = (q, start);

                if (!start)
                    q++;
            }

            return q == oldPhases.Count ? alignment : null;
        }

        /// <summary>
        ///     The old solution's phases line up with this optimizer's for TranscribePreviousBootSolution (AlignPhases): coasts
        ///     where the coasts are, and the same kinds of phase except for the parts of a phase split here.
        /// </summary>
        public bool BootCompatible(Solution oldSolution)
        {
            (int Old, bool Start)[]? alignment = AlignPhases(Phases, SolvedPhases(oldSolution));

            if (alignment == null)
                return false;

            for (int p = 0; p < Phases.Count; p++)
            {
                int oldp = alignment[p].Old + oldSolution.FirstSolved;

                if (Phases[p].Coast != oldSolution.CoastPhase(oldp))
                    return false;

                // the parts of a split phase are new kinds of phase, the others are as they were
                if (alignment[p].Start || (p > 0 && alignment[p - 1].Start))
                    continue;

                if (Phases[p].Pitchover != oldSolution.Phases[oldp].Pitchover || Phases[p].ZeroLift != oldSolution.Phases[oldp].ZeroLift)
                    return false;
            }

            return true;
        }

        // the old solution's phases that line up with an optimizer's: its own, after its vertical rise (Solution.FirstSolved)
        private static List<Phase> SolvedPhases(Solution oldSolution) =>
            oldSolution.Phases.GetRange(oldSolution.FirstSolved, oldSolution.Segments - oldSolution.FirstSolved);

        // The phases in the old solution must line up with the phases in this optimizer (AlignPhases).  Variables on the phases
        // may change, and so may their steering (a stage turned into a gravity turn takes the old steered stage's states), but
        // the order of the phases must not, except for phases split here but not in the old solution: each part but the last
        // takes the start of what is left of the old phase, and the last the rest.  The pitchover split from a phase takes its
        // Bt, at most half of it, and is integrated (IntegratePitchoverGuess); the gravity turn guidance takes over from takes
        // its Bt, up to the handover, and guidance the rest of it, steering along it.
        public void TranscribePreviousBootSolution(Solution oldSolution)
        {
            Check.True(oldSolution.Normalized, "warm start needs the normalized Solution");

            (int Old, bool Start)[] alignment = AlignPhases(Phases, SolvedPhases(oldSolution)) ??
                throw new ArgumentException("the old solution's phases must line up with the optimizer's");

            _xGuess = new double[_vars.TotalVariables];
            _vars.WrapVars(_xGuess);

            Scale oldToNewScale = oldSolution.Scale.ConvertTo(Problem.Scale);

            int first = oldSolution.FirstSolved;
            double t0 = Problem.T0;
            double oldt0 = oldSolution.StartTime(first) / oldToNewScale.TimeScale;
            for (int p = 0; p < Phases.Count; p++)
            {
                Phase phase = Phases[p];
                PhaseProxy thisPhase = _vars[p];
                int oldp = alignment[p].Old + first;
                bool start = alignment[p].Start;

                // the rest of the old phase, or the start of it for a phase split from it: the pitchover's Bt, at most half of
                // what is left, or the gravity turn's, up to the handover
                double oldEnd = oldSolution.EndTime(oldp) / oldToNewScale.TimeScale;
                if (start)
                    oldEnd = oldt0 + Min(phase.Bt, (phase.Pitchover ? 0.5 : 1.0) * (oldEnd - oldt0));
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

                if (start && phase.Pitchover)
                    IntegratePitchoverGuess(thisPhase, phase, bt);
                else if (phase.Pitchover)
                    thisPhase.U.First = OldPitchoverOffset(oldSolution, thisPhase);
                else if (phase.FixedControl)
                    thisPhase.U.First = thisPhase.U.First.normalized;

                thisPhase.Bt() = bt;

                t0 += bt;
                oldt0 += oldbt;
            }

            FillPitchOffsets();
        }

        // The pitch program's turn of the old solution's pitchover (Solution.PitchoverOffset), turned with it to this problem's
        // launch site, or the guess of one (PitchoverOffsetGuess) if it has none, from the transcribed phase.
        private V3 OldPitchoverOffset(Solution oldSolution, PhaseProxy thisPhase)
        {
            V3 offset = oldSolution.PitchoverOffset;
            return offset.IsFinite() ? offset : PitchoverOffsetGuess(thisPhase);
        }

        // Each zero-lift gravity turn's copy of the pitch program's turn at its start, from the phase before it: the pitchover's
        // own, or the gravity turn of the stage before, decayed through it (AscentProblem.ContinuityConstraints), so that the
        // guess meets their ties.
        private void FillPitchOffsets()
        {
            for (int p = 1; p < Phases.Count; p++)
            {
                if (!Phases[p].ZeroLift)
                    continue;

                PhaseProxy prev = _vars[p - 1];
                double decay = Phases[p - 1].ZeroLift ? Exp(-prev.Bt() * Problem.Scale.TimeScale / AscentProblem.PITCH_OFFSET_DECAY_TIME) : 1;
                _vars[p].U.First = prev.U.First * decay;
            }
        }

        // The kick, the pitch program's turn from the velocity, that the guess of a pitchover split from a guided first phase
        // ramps to.  The guided phase is no guide to it: steered without an aerodynamic limit, it tilts the thrust tens of
        // degrees at the top of the rise, and a kick guessed from it (up to 33°, as a ramp from straight up) crawled or never
        // converged before a zero-lift gravity turn.  The solve converges faster from a kick under the converged one, which is
        // 0.7-6° from the velocity on the atmospheric test rockets: Falcon9ExpendableGeoStationary's pitchover pass takes 17
        // iterations from 2° and 63 from 5°.  Steered after it in vacuum the kick converges to about 40°, about as fast.
        private const double PITCHOVER_KICK_GUESS = 2 * DEG2RAD;

        // The guess of the pitch program's turn (AscentProblem.OffsetDirection) of a pitchover transcribed from a phase whose
        // R.Last and V.Last hold the old state at the pitchover's end and whose U.First holds the old thrust there:
        // PITCHOVER_KICK_GUESS, about the horizontal axis that tilts straight up towards the heading of the velocity relative
        // to the surface there, or failing that of the thrust, or east.
        private V3 PitchoverOffsetGuess(PhaseProxy thisPhase)
        {
            V3 up = Problem.R0.normalized;

            static V3 Horizontal(V3 x, V3 up) => x - V3.Dot(x, up) * up;

            V3 heading = Horizontal(AscentProblem.ZeroLiftDirection(Problem.W, thisPhase.R.Last, thisPhase.V.Last), up);
            if (!heading.IsFinite() || heading.magnitude < 1e-6)
                heading = Horizontal(thisPhase.U.First, up);
            if (!heading.IsFinite() || heading.magnitude < 1e-6)
                heading = V3.Cross(V3.northpole, up);

            return PITCHOVER_KICK_GUESS * V3.Cross(up, heading).normalized;
        }

        /// <summary>
        ///     The guess of a pitchover split from a guided first phase, whose R.Last and V.Last hold the old phase's state at
        ///     the pitchover's end: the turn of PitchoverOffsetGuess, and the states integrated through the pitchover's pitch
        ///     program from the problem's initial state at full throttle, so that the pitchover's dynamics already hold.  The
        ///     rest of the stage after it is still transcribed from the old phase, so the continuity between the two does not.
        /// </summary>
        private void IntegratePitchoverGuess(PhaseProxy thisPhase, Phase phase, double bt)
        {
            V3 up = Problem.R0.normalized;
            V3 offset = PitchoverOffsetGuess(thisPhase);
            thisPhase.U.First = offset;
            thisPhase.T.First = 1.0;

            double invDensityR0 = AscentProblem.InvDensityR0(Problem);

            void Rhs(Vec yin, double t, Vec dyout)
            {
                var y = InterpolantLayout.CreateFrom(yin);
                V3 u = AscentProblem.PitchoverDirection(Problem.W, up, y.R, y.V, offset, t / bt);

                var dy = new InterpolantLayout
                {
                    R = y.V,
                    V = AscentProblem.FullThrottleAcceleration(Problem, phase, invDensityR0, y.R, y.V, y.M, u),
                    M = -phase.Mdot
                };

                dy.CopyTo(dyout);
            }

            using var y0 = Vec.Rent(InterpolantLayout.INTERPOLANT_LAYOUT_LEN);
            using var yf = Vec.Rent(InterpolantLayout.INTERPOLANT_LAYOUT_LEN);
            new InterpolantLayout { R = Problem.R0, V = Problem.V0, M = phase.M0, U = up, T = 1 }.CopyTo(y0);

            var solver = new Tsit5 { Rtol = 1e-10, Atol = 1e-10 };
            double h = bt / N;
            double tPrev = 0;

            for (int k = 0; k < K; k++)
            {
                double tk = (k / 3 + _tau[k % 3]) * h;
                if (tk > tPrev)
                {
                    solver.Solve(Rhs, y0, yf, tPrev, tk);
                    yf.CopyTo(y0);
                    tPrev = tk;
                }

                var y = InterpolantLayout.CreateFrom(y0);
                thisPhase.R[k] = y.R;
                thisPhase.V[k] = y.V;
                thisPhase.M[k] = y.M;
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
                    else if (k == thisPhase.M.Length - 1 && !Phases[p].AllowShutdown && !Phases.ContinuesStage(p))
                    {
                        // pin the terminal mass if we aren't allowed to shut it down early (the pitchover, and the gravity
                        // turn guidance takes over from, never burn their stage out: its last part does)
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

            // the handover to guidance after the gravity turn: the dynamic pressure over QGuidance, and its rate over itself
            for (int p = 0; p < Phases.Count; p++)
            {
                if (!Phases.HandsOverToGuidance(p))
                    continue;

                _nl[ci] = double.NegativeInfinity;
                _nu[ci++] = 1;
                _nl[ci] = double.NegativeInfinity;
                _nu[ci++] = 0;
            }

            // minimum radius inequality constraints
            for (int p = 0; p < Phases.Count; p++)
                for (int k = 0; k < K; k++)
                {
                    if (!Phases.HoldsMinRadius(p, k))
                        continue;

                    _nl[ci] = Phases[p].MinRadius;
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
