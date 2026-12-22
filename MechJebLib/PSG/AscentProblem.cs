/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Primitives;
using static System.Math;
using static MechJebLib.Utils.AutoDiff;

namespace MechJebLib.PSG
{
    public class AscentProblem
    {
        private readonly Optimizer _optimizer;
        private readonly VariableProxy _vars;
        public readonly Dictionary<int, string> ConstraintNames = new Dictionary<int, string>();
        private bool _firstPass;

        // floor on the optimizer's throttle: letting the throttle reach zero at collocation points makes a burn degenerate
        // with a coast, in particular the burn ahead of a coast-during (burn-coast-burn) coast
        public const double CLAMPED_MINTHROTTLE = 0.05;

        // The time constant, in seconds, of the gravity turn's pitch offset from the velocity relative to the surface, which
        // decays as exp(-t / PITCH_OFFSET_DECAY_TIME) from the end of the pitchover (OffsetDirection): it halves every 4 s.
        public static readonly double PITCH_OFFSET_DECAY_TIME = 4 / Log(2);

        // the two collocation points of a segment, as fractions of it
        private static readonly double TAU1 = 0.5 - Sqrt(3) / 6, TAU2 = 0.5 + Sqrt(3) / 6;

        // atmospheric (drag and back-pressure) dynamics instead of vacuum dynamics
        private readonly bool _atmosphere;

        // ambient pressure relative to the launch site, assuming pressure scales with density
        private readonly double _invDensityR0;

        public AscentProblem(Optimizer optimizer)
        {
            _optimizer = optimizer;
            _vars = new VariableProxy(_optimizer.Phases, _optimizer.Terminal, _optimizer.N);

            Problem problem = _optimizer.Problem;
            _atmosphere = HasAtmosphere(problem);
            _invDensityR0 = InvDensityR0(problem);
        }

        // whether the dynamics have drag and back pressure (VDotAtmo) or are in vacuum (VDotVacuum)
        internal static bool HasAtmosphere(Problem problem) => problem.H0 > 0 && problem.Rho0CdAref > 0;

        // one over the density at the problem's initial position, which the engines' back pressure is relative to (0 without
        // an atmosphere): their VexCurrent is the exhaust velocity there
        internal static double InvDensityR0(Problem problem) =>
            problem.H0 > 0 ? 1.0 / NormalizedDensity(problem.R0.magnitude, problem.RBody, problem.H0).M : 0;

        /// <summary>
        ///     VDot at full throttle in doubles, for the AscentGuesser and the VerticalRise, with the drag written so that it is
        ///     still finite at zero airspeed on the pad.  Normalized units.
        /// </summary>
        internal static V3 FullThrottleAcceleration(Problem problem, Phase phase, double invDensityR0, V3 r, V3 v, double m, V3 u)
        {
            double rm = r.magnitude;
            V3 gravity = -r / (rm * rm * rm);

            if (!HasAtmosphere(problem))
                return gravity + phase.VacThrust / m * u;

            double density = NormalizedDensity(rm, problem.RBody, problem.H0).M;
            V3 vr = v - V3.Cross(problem.W, r);
            V3 drag = 0.5 * problem.Rho0CdAref * density * vr.magnitude * vr;
            double thrust = phase.Mdot * (phase.VexCurrent + (phase.VexVacuum - phase.VexCurrent) * (1.0 - density * invDensityR0));
            return gravity + thrust / m * u - drag / m;
        }

        public readonly struct ConstraintArgs
        {
            public readonly bool FirstPass;

            public ConstraintArgs(bool firstPass)
            {
                FirstPass = firstPass;
            }
        }

        private readonly ConstraintArgs _defaultArgs = new ConstraintArgs(false);

        public void ConstraintFunction(double[] f, alglib.sparsematrix j, double[] x, object? o)
        {
            ConstraintArgs args = (ConstraintArgs?)o ?? _defaultArgs;

            _firstPass = args.FirstPass;

            _optimizer.RunToken.ThrowIfCancellationRequested();
            _vars.WrapVars(x);

            int ci = 0;

            ci = ObjectiveFunction(f, j, ci);

            ci = ThrustMagnitudeConstraints(f, j, ci);

            ci = ZeroCoastConstraint(f, j, ci);

            ci = HandoverConstraints(f, j, ci);

            ci = MinRadiusConstraints(f, j, ci);

            ci = ControlNormConstraints(f, j, ci);

            for (int p = 0; p < _optimizer.Phases.Count; p++)
            {
                ci = DynamicConstraints(f, j, ci, p);
                ci = StagingConstraints(f, j, ci, p);
                ci = ContinuityConstraints(f, j, ci, p);
            }

            PhaseProxy lastPhase = _vars[-1];

            int start = ci;

            _optimizer.Terminal.Constraints(x, lastPhase.R.LastIdx, lastPhase.V.LastIdx, f, j, ref ci);

            if (_firstPass)
                for (int i = start; i < ci; i++)
                    ConstraintNames[i] = $"Terminal Constraint number {i - start + 1}";

            if (ci != _vars.TotalConstraints + 1)
                throw new Exception($"Constraint num mismatch {ci} != {_vars.TotalConstraints + 1}");

            if (_firstPass)
                for (int i = 0; i < _vars.TotalConstraints + 1; i++)
                    if (!ConstraintNames.ContainsKey(i))
                        throw new Exception($"Missing constraint in dictionary: {i}");
        }

        private int ThrustMagnitudeConstraints(double[] f, alglib.sparsematrix j, int ci)
        {
            for (int p = 0; p < _optimizer.Phases.Count; p++)
            {
                PhaseProxy thisPhase = _vars[p];

                if (_optimizer.Phases[p].NoControl)
                    continue;

                if (_optimizer.Phases[p].FixedControl)
                {
                    int k = 0;

                    if (_firstPass) ConstraintNames[ci] = $"Thrust magnitude inequality constraint for phase {p} grid {k}";

                    ci = ApplyScalarConstraint(f, j, ci, x => x[0], new[] { thisPhase.T[k] }, new[] { thisPhase.T.Idx(k) });

                    continue;
                }

                for (int k = 0; k < _optimizer.K; k++)
                {
                    if (k % 3 == 0)
                        continue;

                    if (_firstPass) ConstraintNames[ci] = $"Thrust magnitude inequality constraint for phase {p} grid {k}";

                    ci = ApplyScalarConstraint(f, j, ci, x => x[0], new[] { thisPhase.T[k] }, new[] { thisPhase.T.Idx(k) });
                }
            }

            return ci;
        }

        // This is another smoothed Fischer-Burmeister complementarity constraint to drive the first burn in a burn-coast-burn
        // to zero as the coast length goes to zero.  When the coast is zero the problem is degenerate and without a gradient
        // to follow the optimizer can stall.
        // FIXME: it seems that some problems which do have a coast solution can take longer to solve with these constraints
        // active--which is likely a bug in the AscentGuesser where the guess is so bad they shrink the coast to zero and
        // bounce around until it expands again, and these constraints become pure additional cost.
        private int ZeroCoastConstraint(double[] f, alglib.sparsematrix j, int ci)
        {
            for (int p = 0; p < _optimizer.Phases.Count; p++)
            {
                if (!_optimizer.Phases.IsDuringCoast(p))
                    continue;

                if (_firstPass) ConstraintNames[ci] = $"Zero coast constraint for phase {p}";

                double eps = Min(_optimizer.ZeroCoastTime / _optimizer.Problem.Scale.TimeScale, 0.5 * _optimizer.Phases[p].MaxT);

                if (eps <= 0)
                {
                    f[ci++] = 0;
                    alglib.sparseappendemptyrow(j);
                    continue;
                }

                PhaseProxy burnPhase = _vars[p - 1];
                PhaseProxy coastPhase = _vars[p];
                double btRef = _optimizer.Phases[p - 1].Bt;

                // fraction of the stage burned before the coast
                double a = burnPhase.Bt() / btRef;
                // positive when the coast is shorter than the minimum coast
                double b = 1.0 - coastPhase.Bt() / eps;
                double sqrtU = Sqrt(a * a + b * b + 2 * _optimizer.ZeroCoastMu);

                f[ci++] = sqrtU - (a + b);
                alglib.sparseappendemptyrow(j);
                alglib.sparseappendelement(j, burnPhase.BtIdx(), (a / sqrtU - 1) / btRef);
                alglib.sparseappendelement(j, coastPhase.BtIdx(), (1 - b / sqrtU) / eps);
            }

            return ci;
        }

        // Guidance takes over from the zero-lift gravity turn (Ascent.SplitForGuidance) past max Q, where the dynamic pressure
        // has fallen to Problem.QGuidance: two inequalities at the gravity turn's end, the dynamic pressure over QGuidance (at
        // most 1) and its rate of change over itself (at most 0, past max Q).  Without the second the handover could slide back
        // to before max Q, where the dynamic pressure is under QGuidance too, just after the pitchover.  The gravity turn's
        // thrust is a function of its state, so the rate is exact at the end point, from the gravity turn's own dynamics there.
        private int HandoverConstraints(double[] f, alglib.sparsematrix j, int ci)
        {
            Problem problem = _optimizer.Problem;

            for (int p = 0; p < _optimizer.Phases.Count; p++)
            {
                if (!_optimizer.Phases.HandsOverToGuidance(p))
                    continue;

                if (problem.QGuidance <= 0)
                    throw new Exception("PSG internal error: guidance takes over from the gravity turn at no dynamic pressure");

                Phase phase = _optimizer.Phases[p];
                PhaseProxy thisPhase = _vars[p];
                double rho0InvQ = problem.Rho0 / problem.QGuidance;

                if (_firstPass) ConstraintNames[ci] = $"Handover dynamic pressure constraint for phase {p}";

                ci = ApplyScalarConstraintV3(f, j, ci, QOverQGuidance, new[] { thisPhase.R.Last, thisPhase.V.Last },
                    new[] { thisPhase.R.LastIdx, thisPhase.V.LastIdx });

                if (_firstPass) ConstraintNames[ci] = $"Handover dynamic pressure rate constraint for phase {p}";

                (int rx, int ry, int rz) = thisPhase.R.LastIdx;
                (int vx, int vy, int vz) = thisPhase.V.LastIdx;
                (int qx, int qy, int qz) = thisPhase.U.FirstIdx;
                V3 r = thisPhase.R.Last;
                V3 v = thisPhase.V.Last;
                V3 q = thisPhase.U.First;

                ci = ApplyScalarConstraint(f, j, ci, QDotOverQ, new[] { r.x, r.y, r.z, v.x, v.y, v.z, thisPhase.M.Last, q.x, q.y, q.z, thisPhase.Bt() },
                    new[] { rx, ry, rz, vx, vy, vz, thisPhase.M.LastIdx, qx, qy, qz, thisPhase.BtIdx() });

                Dual QOverQGuidance(DualV3[] x)
                {
                    DualV3 vr = x[1] - DualV3.Cross(problem.W, x[0]);
                    return 0.5 * rho0InvQ * NormalizedDensity(x[0].magnitude, problem.RBody, problem.H0) * vr.sqrMagnitude;
                }

                // d(ln Q)/dt = 2 v_r·(dv_r/dt) / |v_r|² + d(ln ρ)/dr ṙ, with dv_r/dt = a - ω × v, and the thrust the gravity
                // turn's pitch program at its end, its turn decayed through it (OffsetDirection)
                Dual QDotOverQ(Dual[] x)
                {
                    var rd = new DualV3(x[0], x[1], x[2]);
                    var vd = new DualV3(x[3], x[4], x[5]);
                    Dual m = x[6];
                    var qd = new DualV3(x[7], x[8], x[9]);

                    DualV3 vr = vd - DualV3.Cross(problem.W, rd);
                    DualV3 a = VDot(phase, rd, vd, m, OffsetDirection(problem.W, rd, vd, qd * OffsetDecay(x[10])), 1.0);
                    DualV3 ar = a - DualV3.Cross(problem.W, vd);
                    Dual rm = rd.magnitude;

                    return 2 * DualV3.Dot(vr, ar) / vr.sqrMagnitude + LogDensitySlope(rm, problem.RBody, problem.H0) * DualV3.Dot(rd, vd) / rm;
                }
            }

            return ci;
        }

        // The distance from the planet's center where a phase has a least one (PhaseCollection.HoldsMinRadius), an inequality
        // bounded by Phase.MinRadius.  Its linearization is a plane outside the sphere, so a step that meets it meets the limit.
        private int MinRadiusConstraints(double[] f, alglib.sparsematrix j, int ci)
        {
            for (int p = 0; p < _optimizer.Phases.Count; p++)
            {
                PhaseProxy thisPhase = _vars[p];

                for (int k = 0; k < _optimizer.K; k++)
                {
                    if (!_optimizer.Phases.HoldsMinRadius(p, k))
                        continue;

                    if (_firstPass) ConstraintNames[ci] = $"Minimum radius constraint for phase {p} grid {k}";

                    ci = ApplyScalarConstraintV3(f, j, ci, x => x[0].magnitude, new[] { thisPhase.R[k] }, new[] { thisPhase.R.Idx(k) });
                }
            }

            return ci;
        }

        // The first control of a phase with control continuity is tied to the last control of the previous phase, which
        // already has unit norm (directly or through its own continuity), or to the thrust the pitchover ends at, a unit vector
        // by construction, so it gets no unit norm constraint of its own: that would be linearly dependent with the continuity
        // constraints (LICQ).  The pitchover's control is a turn, not a direction (OffsetDirection), and the gravity turn has
        // none of its own.
        private int ControlNormConstraints(double[] f, alglib.sparsematrix j, int ci)
        {
            for (int p = 0; p < _optimizer.Phases.Count; p++)
            {
                PhaseProxy thisPhase = _vars[p];
                Phase phase = _optimizer.Phases[p];

                if (phase.NoControl)
                    continue;

                // the pitch program's turn is horizontal where the pitchover starts, a turn about an axis across its kick's
                // heading (OffsetDirection), in place of a unit vector
                if (phase.Pitchover)
                {
                    V3 up = _optimizer.Problem.R0.normalized;

                    if (_firstPass) ConstraintNames[ci] = $"Pitch program turn horizontal constraint for phase {p}";

                    ci = ApplyScalarConstraintV3(f, j, ci, x => DualV3.Dot(x[0], up), new[] { thisPhase.U.First }, new[] { thisPhase.U.FirstIdx });

                    continue;
                }

                if (phase.FixedControl)
                {
                    if (phase.ControlContinuity)
                        continue;

                    int k = 0;

                    if (_firstPass) ConstraintNames[ci] = $"Control unit vector constraint for phase {p} grid {k}";

                    ci = ApplyScalarConstraintV3(f, j, ci, x => x[0].magnitude - 1, new[] { thisPhase.U[k] }, new[] { thisPhase.U.Idx(k) });

                    continue;
                }

                for (int k = 0; k < _optimizer.K; k++)
                {
                    if (k % 3 == 0)
                        continue;

                    if (k == 1 && phase.ControlContinuity)
                        continue;

                    if (_firstPass) ConstraintNames[ci] = $"Control unit vector constraint for phase {p} grid {k}";

                    ci = ApplyScalarConstraintV3(f, j, ci, x => x[0].magnitude - 1, new[] { thisPhase.U[k] }, new[] { thisPhase.U.Idx(k) });
                }
            }

            return ci;
        }

        // The direction of the velocity relative to the surface, the zero-lift gravity turn's thrust once its pitch program has
        // decayed (OffsetDirection).  It is never evaluated at rest: the pitch program starts at the top of the vertical rise.
        internal static DualV3 ZeroLiftDirection(V3 w, DualV3 r, DualV3 v) => (v - DualV3.Cross(w, r)).normalized;

        internal static V3 ZeroLiftDirection(V3 w, V3 r, V3 v) => (v - V3.Cross(w, r)).normalized;

        /// <summary>
        ///     The thrust direction of a pad start's pitch program: the velocity relative to the surface turned by q, a rotation
        ///     vector (its axis, and its angle in radians).  The pitchover's control is one horizontal q where it starts, |q|
        ///     its kick, about one axis across the kick's heading (PitchoverDirection).  Each zero-lift gravity turn after it
        ///     turns by its own copy of q, which decays through it as exp(-t / PITCH_OFFSET_DECAY_TIME) from where the pitchover
        ///     ends (ContinuityConstraints).  So the thrust is the same on both sides of every boundary between them: continuous
        ///     by construction.
        /// </summary>
        internal static DualV3 OffsetDirection(V3 w, DualV3 r, DualV3 v, DualV3 q) => Rotate(ZeroLiftDirection(w, r, v), q);

        internal static V3 OffsetDirection(V3 w, V3 r, V3 v, V3 q) => Rotate(ZeroLiftDirection(w, r, v), q);

        /// <summary>
        ///     The thrust direction of the pitchover, fraction of the way through it, from up, straight up where it starts, with
        ///     q its pitch program's turn (OffsetDirection).  It turns by fraction q, so the angle from the velocity relative to
        ///     the surface (the flight path angle less the pitch) grows linearly from nothing to the kick, from a direction that
        ///     moves linearly from up to that velocity: the vertical rise thrusts straight up, and leaves the velocity off it by
        ///     its drift (0.25° on Earth at 28.6°, from the planet's turning), so the pitchover starts where the rise ends and
        ///     ends where the gravity turn starts.
        /// </summary>
        internal static DualV3 PitchoverDirection(V3 w, V3 up, DualV3 r, DualV3 v, DualV3 q, double fraction) =>
            Rotate(((1 - fraction) * up + fraction * ZeroLiftDirection(w, r, v)).normalized, fraction * q);

        internal static V3 PitchoverDirection(V3 w, V3 up, V3 r, V3 v, V3 q, double fraction) =>
            Rotate(((1 - fraction) * up + fraction * ZeroLiftDirection(w, r, v)).normalized, fraction * q);

        // x turned by q, a rotation vector, by Rodrigues' formula.  The coefficients are functions of θ² = q·q, with their
        // series near zero, so that the derivatives hold at any turn.
        private static DualV3 Rotate(DualV3 x, DualV3 q)
        {
            Dual theta2 = q.sqrMagnitude;
            Dual a, b;

            if (theta2.M < ROTATION_SERIES_LIMIT)
            {
                a = 1 - theta2 / 6 + theta2 * theta2 / 120;
                b = 0.5 - theta2 / 24 + theta2 * theta2 / 720;
            }
            else
            {
                Dual theta = Dual.Sqrt(theta2);
                Dual half = Dual.Sin(theta / 2) / (theta / 2);
                a = Dual.Sin(theta) / theta;
                b = 0.5 * half * half;
            }

            // cos θ = 1 - θ² (1 - cos θ) / θ², and (1 - cos θ) / θ² = 2 sin²(θ/2) / θ², which has no cancellation
            return (1 - theta2 * b) * x + a * DualV3.Cross(q, x) + b * DualV3.Dot(q, x) * q;
        }

        private static V3 Rotate(V3 x, V3 q)
        {
            double theta2 = q.sqrMagnitude;
            double a, b;

            if (theta2 < ROTATION_SERIES_LIMIT)
            {
                a = 1 - theta2 / 6 + theta2 * theta2 / 120;
                b = 0.5 - theta2 / 24 + theta2 * theta2 / 720;
            }
            else
            {
                double theta = Sqrt(theta2);
                double half = Sin(theta / 2) / (theta / 2);
                a = Sin(theta) / theta;
                b = 0.5 * half * half;
            }

            return (1 - theta2 * b) * x + a * V3.Cross(q, x) + b * V3.Dot(q, x) * q;
        }

        // the squared angle under which Rotate takes the series of its coefficients, whose first terms left out are under 1e-18
        // there
        private const double ROTATION_SERIES_LIMIT = 1e-6;

        // the gravity turn's decay of the pitch program's turn over t, in normalized time (PITCH_OFFSET_DECAY_TIME)
        private Dual OffsetDecay(Dual t) => Dual.Exp(-t * _optimizer.Problem.Scale.TimeScale / PITCH_OFFSET_DECAY_TIME);

        private int ContinuityConstraints(double[] f, alglib.sparsematrix j, int ci, int p)
        {
            // skip the first phase, nothing to link to
            if (p == 0)
                return ci;

            // state continuity
            if (_firstPass)
            {
                ConstraintNames[ci] = $"Continuity constraint for phase {p} and phase {p - 1}: Rx";
                ConstraintNames[ci + 1] = $"Continuity constraint for phase {p} and phase {p - 1}: Ry";
                ConstraintNames[ci + 2] = $"Continuity constraint for phase {p} and phase {p - 1}: Rz";
                ConstraintNames[ci + 3] = $"Continuity constraint for phase {p} and phase {p - 1}: Vx";
                ConstraintNames[ci + 4] = $"Continuity constraint for phase {p} and phase {p - 1}: Vy";
                ConstraintNames[ci + 5] = $"Continuity constraint for phase {p} and phase {p - 1}: Vz";
            }

            PhaseProxy thisPhase = _vars[p];
            PhaseProxy prevPhase = _vars[p - 1];

            ci = ApplyVectorConstraintV3(f, j, ci, VecDiff, new[] { prevPhase.R.Last, thisPhase.R.First }, new[] { prevPhase.R.LastIdx, thisPhase.R.FirstIdx });
            ci = ApplyVectorConstraintV3(f, j, ci, VecDiff, new[] { prevPhase.V.Last, thisPhase.V.First }, new[] { prevPhase.V.LastIdx, thisPhase.V.FirstIdx });

            // PhaseCollection.SetControlContinuity decides, and PhaseProxy counts the rows from the same flag
            if (_optimizer.Phases[p].ControlContinuity)
            {
                if (_firstPass)
                {
                    ConstraintNames[ci] = $"Continuity constraint for phase {p} and phase {p - 1}: Ux";
                    ConstraintNames[ci + 1] = $"Continuity constraint for phase {p} and phase {p - 1}: Uy";
                    ConstraintNames[ci + 2] = $"Continuity constraint for phase {p} and phase {p - 1}: Uz";
                }

                Phase prev = _optimizer.Phases[p - 1];
                Phase phase = _optimizer.Phases[p];

                if (phase.ZeroLift && prev.ZeroLift)
                {
                    // the pitch program's turn carries on from the gravity turn of the stage before, decayed through it
                    V3 q = prevPhase.U.Last;
                    (int, int, int) qIdx = prevPhase.U.LastIdx;
                    V3 next = thisPhase.U.First;
                    (int, int, int) nextIdx = thisPhase.U.FirstIdx;
                    double bt = prevPhase.Bt();
                    int btIdx = prevPhase.BtIdx();

                    ci = ApplyScalarConstraint(f, j, ci, Decayed, new[] { q.x, bt, next.x }, new[] { qIdx.Item1, btIdx, nextIdx.Item1 });
                    ci = ApplyScalarConstraint(f, j, ci, Decayed, new[] { q.y, bt, next.y }, new[] { qIdx.Item2, btIdx, nextIdx.Item2 });
                    ci = ApplyScalarConstraint(f, j, ci, Decayed, new[] { q.z, bt, next.z }, new[] { qIdx.Item3, btIdx, nextIdx.Item3 });
                }
                else if (prev.Pitchover && !phase.ZeroLift)
                {
                    // a burn after the pitchover starts at the thrust the pitchover ends at, from the state they share
                    V3 w = _optimizer.Problem.W;

                    ci = ApplyVectorConstraintV3(f, j, ci, x => x[3] - OffsetDirection(w, x[1], x[2], x[0]),
                        new[] { prevPhase.U.Last, thisPhase.R.First, thisPhase.V.First, thisPhase.U.First },
                        new[] { prevPhase.U.LastIdx, thisPhase.R.FirstIdx, thisPhase.V.FirstIdx, thisPhase.U.FirstIdx });
                }
                else
                {
                    // the same control, or the gravity turn carrying on the pitchover's turn (OffsetDirection)
                    ci = ApplyVectorConstraintV3(f, j, ci, VecDiff, new[] { prevPhase.U.Last, thisPhase.U.First },
                        new[] { prevPhase.U.LastIdx, thisPhase.U.FirstIdx });
                }
            }

            // mass continuity for coast-within-phase
            if (p <= 0 || !_optimizer.Phases[p].MassContinuity) return ci;

            if (_firstPass) ConstraintNames[ci] = $"Continuity constraint for phase {p} and phase {p - 1}: M";

            ci = ApplyScalarConstraint(f, j, ci, Diff, new[] { prevPhase.M.Last, thisPhase.M.First }, new[] { prevPhase.M.LastIdx, thisPhase.M.FirstIdx });

            return ci;

            DualV3 VecDiff(DualV3[] x) => x[0] - x[1];

            // x[2] is x[0] decayed through a gravity turn x[1] long
            Dual Decayed(Dual[] x) => x[2] - x[0] * OffsetDecay(x[1]);

            Dual Diff(Dual[] x) => x[0] - x[1];
        }

        private int NextAdjustableBurn(int p)
        {
            for (int p2 = p + 1; p2 < _optimizer.Phases.Count; p2++)
            {
                if (_optimizer.Phases[p2].Coast || !_optimizer.Phases[p2].AllowShutdown)
                    continue;

                return p2;
            }

            return -1;
        }

        private int StagingConstraints(double[] f, alglib.sparsematrix j, int ci, int p)
        {
            if (_firstPass) ConstraintNames[ci] = $"Staging constraint for phase {p}";

            Phase phase = _optimizer.Phases[p];

            // The pitchover, the zero-lift gravity turn or the steered rest after it, and the guidance after the gravity turn
            // are one stage, whose staging constraint is its last part's, as it was the unsplit stage's: the mass continuity of
            // a part after the first is not the second burn of a coast-during (PhaseCollection.ContinuesStage).
            bool partOfStage = p > 0 && _optimizer.Phases.ContinuesStage(p - 1);
            if (phase.Coast || !phase.AllowShutdown || _optimizer.Phases.ContinuesStage(p) || (phase.MassContinuity && !partOfStage))
            {
                f[ci++] = 0;
                alglib.sparseappendemptyrow(j);
                return ci;
            }

            int nextBurnPhaseIndex = NextAdjustableBurn(p);

            if (nextBurnPhaseIndex < 0)
            {
                f[ci++] = 0;
                alglib.sparseappendemptyrow(j);
                return ci;
            }

            int nextNextBurnPhaseIndex = NextAdjustableBurn(nextBurnPhaseIndex);

            if (nextNextBurnPhaseIndex < 0 && _optimizer.Phases[nextBurnPhaseIndex].MassContinuity)
            {
                f[ci++] = 0;
                alglib.sparseappendemptyrow(j);
                return ci;
            }

            bool combiningThisBurn = nextNextBurnPhaseIndex > 0 && _optimizer.Phases[nextBurnPhaseIndex].MassContinuity;
            bool combiningNextBurn = nextNextBurnPhaseIndex > 0 && !combiningThisBurn && _optimizer.Phases[nextNextBurnPhaseIndex].MassContinuity;

            // The complementarity is between the burn ending at preIdx and the burn starting
            // at postIdx. When burns are combined across a mass-continuity coast, we step to
            // the far side of the combined burn for the relevant endpoint.
            int preIdx = combiningThisBurn ? nextBurnPhaseIndex : p;
            int postIdx = combiningThisBurn || combiningNextBurn ? nextNextBurnPhaseIndex : nextBurnPhaseIndex;

            PhaseProxy prePhase = _vars[preIdx];
            PhaseProxy postPhase = _vars[postIdx];

            double preMf = _optimizer.Phases[preIdx].MinM;
            double postM0 = _optimizer.Phases[postIdx].M0;

            // fractional propellant remaining at the end of the burn, ending here
            double b = prePhase.M.Last / preMf - 1.0;
            // fractional propellant consumed by the burn starting next
            double a = 1.0 - postPhase.M.Last / postM0;
            double u = a * a + b * b + 2e-6;

            // smoothed Fischer-Burmeister constraint on burned/unburned mass
            f[ci++] = Sqrt(u) - (a + b);
            alglib.sparseappendemptyrow(j);
            alglib.sparseappendelement(j, prePhase.M.LastIdx, (b / Sqrt(u) - 1) / preMf);
            alglib.sparseappendelement(j, postPhase.M.LastIdx, (1 - a / Sqrt(u)) / postM0);

            return ci;
        }

        // Density relative to the surface. Typical exponential model with a scale height of h0, but changing to a
        // scale height of roughly rBody under the surface. The transition is c0/c1-smooth for the SQP solver.
        // This keeps the model from spitting out numerically crazy numbers (~e^(rBody/h0)) under the surface.
        // FIXME: should probably be combined with a |r| > rBody constraint
        // FIXME: AscentGuesser should not provide nonsense
        public static Dual NormalizedDensity(Dual r, double rBody, double h0)
        {
            Dual x = (r - rBody) / h0;

            if (x.M >= 0)
                return Dual.Exp(-x);

            double a = h0 / rBody;

            return Dual.Exp(-a * x - (1 - a) * (Dual.Exp(x) - 1));
        }

        // d(ln NormalizedDensity)/dr: -1 / h0 above the surface, and the blend to a scale height of rBody under it
        public static Dual LogDensitySlope(Dual r, double rBody, double h0)
        {
            Dual x = (r - rBody) / h0;

            if (x.M >= 0)
                return new Dual(-1 / h0);

            double a = h0 / rBody;

            return -(a + (1 - a) * Dual.Exp(x)) / h0;
        }

        private int DynamicConstraints(double[] f, alglib.sparsematrix j, int ci, int p)
        {
            PhaseProxy thisPhase = _vars[p];
            Phase phase = _optimizer.Phases[p];

            double mdot = phase.Mdot;

            // dynamical constraints per phase
            for (int n = 0; n < _optimizer.N; n++)
            {
                if (_firstPass)
                {
                    ConstraintNames[ci] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotX midpoint1";
                    ConstraintNames[ci + 1] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotY midpoint1";
                    ConstraintNames[ci + 2] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotZ midpoint1";
                    ConstraintNames[ci + 3] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotX midpoint2";
                    ConstraintNames[ci + 4] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotY midpoint2";
                    ConstraintNames[ci + 5] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotZ midpoint2";
                    ConstraintNames[ci + 6] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotX endpoint";
                    ConstraintNames[ci + 7] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotY endpoint";
                    ConstraintNames[ci + 8] = $"Dynamical Constraints for phase {p} {n}th constraint: RDotZ endpoint";
                    ConstraintNames[ci + 9] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotX midpoint1";
                    ConstraintNames[ci + 10] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotY midpoint1";
                    ConstraintNames[ci + 11] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotZ midpoint1";
                    ConstraintNames[ci + 12] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotX midpoint2";
                    ConstraintNames[ci + 13] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotY midpoint2";
                    ConstraintNames[ci + 14] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotZ midpoint2";
                    ConstraintNames[ci + 15] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotX endpoint";
                    ConstraintNames[ci + 16] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotY endpoint";
                    ConstraintNames[ci + 17] = $"Dynamical Constraints for phase {p} {n}th constraint: VDotZ endpoint";
                }

                int idx = 3 * n;

                double m0, m1, m2, m3;
                int m0Idx, m1Idx, m2Idx, m3Idx;

                if (_optimizer.Phases[p].Coast)
                {
                    m0 = m1 = m2 = m3 = thisPhase.M.First;
                    m0Idx = m1Idx = m2Idx = m3Idx = thisPhase.M.FirstIdx;
                }
                else
                {
                    m0 = thisPhase.M[idx];
                    m1 = thisPhase.M[idx + 1];
                    m2 = thisPhase.M[idx + 2];
                    m3 = thisPhase.M[idx + 3];
                    m0Idx = thisPhase.M.Idx(idx);
                    m1Idx = thisPhase.M.Idx(idx + 1);
                    m2Idx = thisPhase.M.Idx(idx + 2);
                    m3Idx = thisPhase.M.Idx(idx + 3);
                }

                V3 u1, u2;
                (int, int, int) u1Idx, u2Idx;
                double t1, t2;
                int t1Idx, t2Idx;

                if (_optimizer.Phases[p].FixedControl)
                {
                    u1 = u2 = thisPhase.U.First;
                    u1Idx = u2Idx = thisPhase.U.FirstIdx;
                    // TODO: we could support fully collocated thrust for throtlleable solids
                    // TODO: unguided coasts shouldn't have throttle
                    t1 = t2 = thisPhase.T.First;
                    t1Idx = t2Idx = thisPhase.T.FirstIdx;
                }
                else if (_optimizer.Phases[p].GuidedCoast)
                {
                    u1 = u2 = V3.zero;
                    t1 = t2 = 0;
                    u1Idx = u2Idx = (-1, -1, -1);
                    t1Idx = t2Idx = -1;
                }
                else if (_optimizer.Phases[p].ZeroLift)
                {
                    // the thrust direction is the velocity's turned by the pitch program's turn at the phase's start, decayed
                    // (PointVDot), at the full throttle the mass equations use, which is not a decision variable
                    u1 = u2 = thisPhase.U.First;
                    u1Idx = u2Idx = thisPhase.U.FirstIdx;
                    t1 = t2 = 1;
                    t1Idx = t2Idx = -1;
                }
                else
                {
                    u1 = thisPhase.U[idx + 1];
                    u2 = thisPhase.U[idx + 2];
                    u1Idx = thisPhase.U.Idx(idx + 1);
                    u2Idx = thisPhase.U.Idx(idx + 2);
                    t1 = thisPhase.T[idx + 1];
                    t2 = thisPhase.T[idx + 2];
                    t1Idx = thisPhase.T.Idx(idx + 1);
                    t2Idx = thisPhase.T.Idx(idx + 2);
                }

                var point = new GaussLegendreSegment
                {
                    Fraction1 = (n + TAU1) / _optimizer.N,
                    Fraction2 = (n + TAU2) / _optimizer.N,
                    R0 = thisPhase.R[idx],
                    R1 = thisPhase.R[idx + 1],
                    R2 = thisPhase.R[idx + 2],
                    R3 = thisPhase.R[idx + 3],
                    V0 = thisPhase.V[idx],
                    V1 = thisPhase.V[idx + 1],
                    V2 = thisPhase.V[idx + 2],
                    V3 = thisPhase.V[idx + 3],
                    M0 = m0,
                    M1 = m1,
                    M2 = m2,
                    M3 = m3,
                    U1 = u1,
                    U2 = u2,
                    T1 = t1,
                    T2 = t2,
                    Bt = thisPhase.Bt()
                };

                var indexes = new GaussLegendreIndexes
                {
                    R0Idx = thisPhase.R.Idx(idx),
                    R1Idx = thisPhase.R.Idx(idx + 1),
                    R2Idx = thisPhase.R.Idx(idx + 2),
                    R3Idx = thisPhase.R.Idx(idx + 3),
                    V0Idx = thisPhase.V.Idx(idx),
                    V1Idx = thisPhase.V.Idx(idx + 1),
                    V2Idx = thisPhase.V.Idx(idx + 2),
                    V3Idx = thisPhase.V.Idx(idx + 3),
                    M0Idx = m0Idx,
                    M1Idx = m1Idx,
                    M2Idx = m2Idx,
                    M3Idx = m3Idx,
                    U1Idx = u1Idx,
                    U2Idx = u2Idx,
                    T1Idx = t1Idx,
                    T2Idx = t2Idx,
                    BtIdx = thisPhase.BtIdx()
                };

                ci = ApplyGaussLegendreDynamics(f, j, ci, PointVDot, point, indexes, _optimizer.N);

                if (!_optimizer.Phases[p].Coast)
                {
                    if (_firstPass)
                    {
                        ConstraintNames[ci] = $"Dynamical Constraints for phase {p} {n}th constraint: MDot midpoint1";
                        ConstraintNames[ci + 1] = $"Dynamical Constraints for phase {p} {n}th constraint: MDot midpoint2";
                        ConstraintNames[ci + 2] = $"Dynamical Constraints for phase {p} {n}th constraint: MDot continuity";
                    }

                    ci = ApplyMDotDynamics(f, j, ci, mdot, point, indexes, _optimizer.N);
                }
            }

            return ci;

            DualV3 PointVDot(ref GaussLegendreDualPoint d)
            {
                // the pitch program (OffsetDirection): the gravity turn's turn decays from its start, the pitchover's grows
                // (PitchoverDirection)
                if (phase.ZeroLift)
                    return VDot(phase, d.R, d.V, d.M, OffsetDirection(_optimizer.Problem.W, d.R, d.V, d.U * OffsetDecay(d.Fraction * d.Bt)), 1.0);
                if (phase.Pitchover)
                    return VDot(phase, d.R, d.V, d.M, PitchoverDirection(_optimizer.Problem.W, _optimizer.Problem.R0.normalized, d.R, d.V, d.U, d.Fraction), d.T);
                return VDot(phase, d.R, d.V, d.M, d.U, d.T);
            }
        }

        // Vehicle acceleration (gravity + thrust - drag) in the given phase, with u the thrust direction and t the throttle.
        // Shared with the SolutionBuilder, which evaluates it with constant duals for the Hermite derivatives so that the
        // dense output uses exactly the dynamics that the NLP converged on.
        public DualV3 VDot(Phase phase, DualV3 r, DualV3 v, Dual m, DualV3 u, Dual t) =>
            _atmosphere ? VDotAtmo(phase, r, v, m, u, t) : VDotVacuum(phase, r, m, u, t);

        private static DualV3 VDotVacuum(Phase phase, DualV3 r, Dual m, DualV3 u, Dual t)
        {
            Dual r3 = r.sqrMagnitude * r.magnitude;
            return -r / r3 + phase.VacThrust / m * u * t;
        }

        private DualV3 VDotAtmo(Phase phase, DualV3 r, DualV3 v, Dual m, DualV3 u, Dual t)
        {
            Problem problem = _optimizer.Problem;

            Dual rm = r.magnitude;
            Dual r3 = r.sqrMagnitude * rm;
            DualV3 vr = v - DualV3.Cross(problem.W, r);
            Dual normAtmosphere = NormalizedDensity(rm, problem.RBody, problem.H0);
            Dual normAtmosphere2 = normAtmosphere * _invDensityR0;
            DualV3 drag = 0.5 * problem.Rho0CdAref * normAtmosphere * vr.sqrMagnitude * vr.normalized;
            //T = ṁ [v_e_sl + (v_e_vac - v_e_sl)(1 - p_amb/p₀)]
            Dual thrust = phase.Mdot * (phase.VexCurrent + (phase.VexVacuum - phase.VexCurrent) * (1.0 - normAtmosphere2));
            return -r / r3 + thrust / m * u * t - drag / m;
        }

        private int ObjectiveFunction(double[] f, alglib.sparsematrix j, int ci)
        {
            PhaseProxy lastPhase = _vars[-1];

            if (_firstPass) ConstraintNames[ci] = "Objective Function";

            double val = 0;

            // cost metric
            switch (_optimizer.Objective)
            {
                case Optimizer.ObjectiveType.MIN_TIME: // this doesn't work for throttleable stages
                    alglib.sparseappendemptyrow(j);

                    for (int p = 0; p < _optimizer.Phases.Count; p++)
                    {
                        if (_optimizer.Phases[p].Coast || !_optimizer.Phases[p].AllowShutdown)
                            continue;

                        PhaseProxy thisPhase = _vars[p];

                        val += thisPhase.Bt();

                        alglib.sparseappendelement(j, thisPhase.BtIdx(), 1.0);
                    }

                    f[ci++] = val;

                    break;
                case Optimizer.ObjectiveType.MIN_MASS_BURNED: // seems slower than MIN_THRUST_ACCEL in tests

                    alglib.sparseappendemptyrow(j);

                    double sum = 0;

                    for (int p = 0; p < _optimizer.Phases.Count; p++)
                    {
                        if (_optimizer.Phases[p].Coast || !_optimizer.Phases[p].AllowShutdown)
                            continue;
                        PhaseProxy thisPhase = _vars[p];

                        sum += thisPhase.M.First - thisPhase.M.Last;
                        alglib.sparseappendelement(j, thisPhase.M.FirstIdx, 1.0);
                        alglib.sparseappendelement(j, thisPhase.M.LastIdx, -1.0);
                    }

                    f[ci++] = sum;

                    break;
                case Optimizer.ObjectiveType.MAX_ENERGY:
                    V3 rf = lastPhase.R.Last;
                    V3 vf = lastPhase.V.Last;
                    (int, int, int) ri = lastPhase.R.LastIdx;
                    (int, int, int) vi = lastPhase.V.LastIdx;

                    ci = ApplyScalarConstraintV3(f, j, ci, MaxOrbitalEnergyObjective, new[] { rf, vf }, new[] { ri, vi });

                    break;
                case Optimizer.ObjectiveType.MIN_THRUST_ACCEL:
                    {
                        using var jac = Vec.Rent(_vars.TotalVariables, true);

                        for (int p = 0; p < _optimizer.Phases.Count; p++)
                        {
                            if (_optimizer.Phases[p].Coast || !_optimizer.Phases[p].AllowShutdown)
                                continue;

                            Phase phase = _optimizer.Phases[p];
                            double maxThrust = phase.VacThrust;
                            PhaseProxy thisPhase = _vars[p];
                            double bt = thisPhase.Bt();
                            double h2 = 0.5 * bt / _optimizer.N;

                            for (int k = 0; k < _optimizer.K; k += 1)
                            {
                                if (k % 3 == 0)
                                    continue;

                                // a phase without a throttle at each collocation point counts as full throttle
                                bool collocatedThrottle = !phase.FixedControl && !phase.ZeroLift;
                                double mk = thisPhase.M[k];
                                double tk = collocatedThrottle ? thisPhase.T[k] : 1.0;

                                val += h2 * tk * maxThrust / mk;

                                jac[thisPhase.M.Idx(k)] = -h2 * tk * maxThrust / (mk * mk);
                                if (collocatedThrottle)
                                    jac[thisPhase.T.Idx(k)] = h2 * maxThrust / mk;
                                jac[thisPhase.BtIdx()] += 0.5 * tk * maxThrust / mk / _optimizer.N;
                            }
                        }

                        f[ci++] = val;

                        alglib.sparseappendemptyrow(j);

                        for (int k = 0; k < _vars.TotalVariables; k++)
                            if (jac[k] != 0)
                                alglib.sparseappendelement(j, k, jac[k]);
                    }

                    break;
                default:
                    throw new Exception("code should not be reachable");
            }

            return ci;

            Dual MaxOrbitalEnergyObjective(DualV3[] p) => -(0.5 * DualV3.Dot(p[1], p[1]) - 1.0 / p[0].magnitude);
        }
    }
}
