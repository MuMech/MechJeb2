/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using MechJebLib.Functions;
using MechJebLib.Interpolants;
using MechJebLib.Minimization;
using MechJebLib.ODE;
using MechJebLib.Primitives;
using MechJebLib.PSG.Terminal;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.PSG
{
    /// <summary>
    ///     The initial guess for the optimizer, by indirect single shooting.  The stages are flown in order at full throttle
    ///     in vacuum, steering along the primer vector u = normalize(pv), with a single cutoff which may land in any stage.
    ///     Levenberg-Marquardt (with finite difference Jacobians) solves for the starting costates pr and pv and the cutoff
    ///     time which put it into a circular orbit at the target's GuessRadius() and inclination, with the transversality
    ///     conditions for the free LAN and argument of periapsis.  The first shot steers 45 degrees up on the heading for the
    ///     target inclination and burns the entire rocket.
    ///     Coasts are flown ballistically with the costates still propagating.  When there is a coast between stages
    ///     Brent's method picks its length within [MinT, MaxT] to minimize the burntime that Levenberg-Marquardt solves
    ///     for; the energy objective holds the coast at MinT for now.  A stage with a coast within it flies 75% of its
    ///     burntime before the coast and the rest after.  The atmosphere, unguided stages, shutdown flags and throttling
    ///     are ignored: all of that is left to the optimizer, this only has to produce a roughly feasible path.
    /// </summary>
    public class AscentGuesser
    {
        private const double DIFFSTEP = 1e-6;
        private const double EPSX = 1e-9;
        private const int MAXITS = 100;
        private const double CONSTRAINT_TOLERANCE = 1e-8;

        // a coast length's solve counts as converged under this, and Brent stops on the coast length to this (normalized)
        private const double COAST_CONVERGED = 1e-6;
        private const double COAST_RTOL = 1e-3;

        // the fraction of a stage's burntime flown before a coast within it, the rest is flown after
        private const double PRE_COAST_FRACTION = 0.75;

        private readonly Problem _problem;
        private readonly FlightPlan? _flightPlan;

        // the integration tolerances are tight to keep the step size selection noise well under the finite differences
        private readonly Tsit5 _solver = new Tsit5
        {
            Rtol = 1e-10,
            Atol = 1e-10,
            MaxEvals = 100000,
            ThrowOnMaxEvals = false,
            ThrowOnMinStep = false
        };

        private readonly FlmStop _lmStop = new FlmStop();

        // the problem being guessed
        private PhaseCollection _phases = null!;
        private double _rT;
        private double _vT;
        private double _gammaT;
        private double _incT;
        private bool _energyCost;

        // NLP variables, costate and burntime
        private V3 _pr;
        private V3 _pv;
        private double _bt;

        // the coast whose length Brent optimizes (-1 for none) and its length
        private int _coast = -1;
        private double _tc;

        // the adjustable burntime the last shot actually flew, after the clamps
        private double _flownBt;

        // the smallest radius of the last shot: exact on the coasts, the smallest the integrator evaluated on the burns
        private double _rmin;

        // the state of the shot
        // ReSharper disable once NullableWarningSuppressionIsUsed
        private Phase _phase = null!;
        private IndirectLayout _yf;

        public AscentGuesser(Problem problem, FlightPlan? flightPlan)
        {
            _problem = problem;
            _flightPlan = flightPlan;
        }

        private void Rhs(Vec yin, double t, Vec dyout)
        {
            CheckDebug.True(_phase.Normalized);

            var y = IndirectLayout.CreateFrom(yin);
            var dy = new IndirectLayout();

            V3 u = y.Pv.normalized;

            double rm = y.R.magnitude;
            double rm3 = rm * rm * rm;
            double rm5 = rm3 * rm * rm;
            V3 gravity = -y.R / rm3;

            _rmin = Min(_rmin, rm);

            dy.R = y.V;
            dy.V = gravity + _phase.VacThrust / y.M * u;
            dy.M = -_phase.Mdot;
            dy.Pr = y.Pv / rm3 - 3 * V3.Dot(y.Pv, y.R) * y.R / rm5;
            dy.Pv = -y.Pr;

            dy.CopyTo(dyout);
        }

        // the old guess: 45 degrees up on the heading for the target inclination
        private V3 FortyFiveDegreesUp(V3 r)
        {
            V3 enu = Astro.ENUHeadingForInclination(_incT, r);
            enu.z = 1.0;
            return Astro.ENUToECI(r, enu).normalized;
        }

        // the smallest radius on a Kepler arc shorter than a period: the periapsis when the arc passes it (approaching it
        // at the start, true anomaly in (pi, 2pi), and past it at the end), otherwise the nearer end
        private static double CoastMinRadius(V3 r0, V3 v0, V3 rf, V3 vf) =>
            V3.Dot(r0, v0) < 0 && V3.Dot(rf, vf) >= 0 ? Astro.PeriapsisFromStateVectors(1.0, r0, v0) : Min(r0.magnitude, rf.magnitude);

        /// <summary>
        ///     Flies the stack from the initial state, with one segment per phase recorded into the solution if there is one.
        /// </summary>
        private void Shoot(Solution? solution)
        {
            using var y0 = Vec.Rent(IndirectLayout.INDIRECT_LAYOUT_LEN);
            using var yf = Vec.Rent(IndirectLayout.INDIRECT_LAYOUT_LEN);

            var y = new IndirectLayout
            {
                R = _problem.R0,
                V = _problem.V0,
                M = _problem.M0,
                Pr = _pr,
                Pv = _pv
            };
            double t = _problem.T0;
            double tbt = 0;
            double postCoastBt = 0;
            _rmin = double.PositiveInfinity;

            for (int p = 0; p < _phases.Count; p++)
            {
                Phase phase = _phases[p];
                _phase = phase;

                if (!phase.MassContinuity)
                    y.M = phase.M0;

                double bt;
                if (phase.Coast)
                {
                    bt = p == _coast ? _tc : phase.MinT;
                }
                else if (_phases.IsDuringCoast(p - 1))
                {
                    // the second half of a stage split around a coast: the rest of what the first half was given
                    bt = postCoastBt;
                }
                else if (_phase.AllowShutdown)
                {
                    // a stage split around a coast burns to the end of its second half
                    bool split = p + 2 < _phases.Count && _phases.IsDuringCoast(p + 1);
                    bt = _phases.IsLastShutdownStage(split ? _phases[p + 2] : _phase) ? _phase.TauFromMass(y.M) : _phase.BurnTimeFromMass(y.M);
                    bt = Clamp(bt, 0, _bt - tbt);

                    tbt += bt;

                    if (split)
                    {
                        postCoastBt = (1 - PRE_COAST_FRACTION) * bt;
                        bt -= postCoastBt;
                    }
                }
                else
                {
                    bt = _phase.Bt;
                }

                double tf = t + bt;

                VecInterpolant? interpolant = solution != null ? VecInterpolant.Rent() : null;

                V3 r0 = y.R;
                V3 v0 = y.V;

                y.CopyTo(y0);
                _solver.Solve(Rhs, y0, yf, t, tf, interpolant);
                y.CopyFrom(yf);

                if (phase.Coast)
                    _rmin = Min(_rmin, CoastMinRadius(r0, v0, y.R, y.V));

                if (interpolant != null)
                    solution!.AddSegment(interpolant, phase);

                t = tf;
            }

            _flownBt = tbt;
            _yf = y;
        }

        private int NumVariables()   => _energyCost ? 6 : 7;
        private int NumConstraints() => _energyCost ? 6 : 7;

        private double[] PackVariables()
        {
            double[] x = new double[NumVariables()];

            _pr.CopyTo(x);
            _pv.CopyTo(x, 3);
            if (!_energyCost)
                x[6] = _bt;

            return x;
        }

        private void UnpackVariables(double[] x)
        {
            _pr = new V3(x[0], x[1], x[2]);
            _pv = new V3(x[3], x[4], x[5]);
            if (!_energyCost)
                _bt = x[6];
        }

        // seven residuals in the seven variables, which Levenberg-Marquardt drives to zero
        private void NLPFunctionFree(double[] x, double[] fi)
        {
            UnpackVariables(x);

            Shoot(null);

            V3 rf = _yf.R;
            V3 vf = _yf.V;
            var hf = V3.Cross(rf, vf);
            V3 prf = _yf.Pr;
            V3 pvf = _yf.Pv;
            int ci = 0;

            fi[ci++] = V3.Dot(rf, rf) / (_rT * _rT) - 1; // altitude
            fi[ci++] = V3.Dot(vf, vf) / (_vT * _vT) - 1; // velocity
            fi[ci++] = V3.Dot(rf, vf) / (_rT * _vT) - Sin(_gammaT); // FPA

            if (InclinationConstraints.IsEquatorial(_incT))
            {
                fi[ci++] = rf.z;
                fi[ci++] = vf.z;
                // free LAN (degenerate with Argp)
                fi[ci++] = V3.Dot(V3.Cross(prf, rf) + V3.Cross(pvf, vf), V3.northpole);
            }
            else
            {
                fi[ci++] = V3.Cross(rf, vf).normalized.z - Cos(Abs(_incT));
                // free LAN and free ArgP
                fi[ci++] = V3.Dot(V3.Cross(prf, rf) + V3.Cross(pvf, vf), V3.northpole);
                fi[ci++] = V3.Dot(V3.Cross(prf, rf) + V3.Cross(pvf, vf), hf);
            }

            // substituted for H=0 for the burntime transversality constraint
            fi[ci] = _pr.sqrMagnitude + _pv.sqrMagnitude - 1;
        }

        private void NLPFunctionEnergy(double[] x, double[] fi)
        {
            UnpackVariables(x);

            Shoot(null);

            V3 rf = _yf.R;
            V3 vf = _yf.V;
            var hf = V3.Cross(rf, vf);
            var rn = V3.Cross(rf, V3.northpole);
            var vn = V3.Cross(vf, V3.northpole);
            V3 prf = _yf.Pr;
            V3 pvf = _yf.Pv;
            int ci = 0;

            fi[ci++] = V3.Dot(rf, rf) / (_rT * _rT) - 1; // altitude
            fi[ci++] = V3.Dot(rf, vf) / (_rT * vf.magnitude) - Sin(_gammaT); // FPA

            if (InclinationConstraints.IsEquatorial(_incT))
            {
                fi[ci++] = rf.z;
                fi[ci++] = vf.z;
            }
            else
            {
                fi[ci++] = V3.Cross(rf, vf).normalized.z - Cos(Abs(_incT));
                fi[ci++] = V3.Dot(hf, prf) * V3.Dot(hf, rn) + V3.Dot(hf, pvf) * V3.Dot(hf, vn);
            }

            fi[ci++] = V3.Dot(vf, prf) * rf.sqrMagnitude - V3.Dot(rf, pvf) * vf.sqrMagnitude +
                V3.Dot(rf, vf) * (vf.sqrMagnitude - V3.Dot(rf, prf));
            fi[ci] = V3.Dot(vf, pvf) - vf.sqrMagnitude;
        }

        private void NLPFunction(double[] x, double[] fi, object? o)
        {
            if (_energyCost)
                NLPFunctionEnergy(x, fi);
            else
                NLPFunctionFree(x, fi);
        }

        private void InitialVariables()
        {
            _pr = V3.zero;
            _pv = FortyFiveDegreesUp(_problem.R0);
            _bt = 0;
            foreach (Phase phase in _phases)
                if (!phase.Coast && phase.AllowShutdown && !phase.Infinite && !phase.MassContinuity)
                    _bt += phase.Bt;
        }

        /// <summary>
        ///     Levenberg-Marquardt for the costates (and the burntime) from their current values, at the current coast length.
        ///     The result is left in the variables, and an abnormal termination is returned rather than thrown.
        /// </summary>
        private (double pf, int terminationType) SolveCostates(CancellationToken cancellationToken)
        {
            double[] x0 = PackVariables();

            alglib.minlmcreatev(NumConstraints(), x0, DIFFSTEP, out alglib.minlmstate state);
            alglib.minlmsetnumdiff(state, 3);
            alglib.minlmsetcond(state, EPSX, MAXITS);

            try
            {
                alglib.minlmoptimize(state, NLPFunction, _lmStop.Attach(state, CONSTRAINT_TOLERANCE), null);
            }
            catch (alglib.alglibexception) when (cancellationToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }
            catch (alglib.alglibexception e)
            {
                throw new Exception(e.msg, e);
            }
            finally
            {
                _lmStop.Detach();
            }

            alglib.minlmresults(state, out double[] x, out alglib.minlmreport rep);

            PrintDebug($"AscentGuesser: terminationtype: {rep.terminationtype} iterations: {rep.iterationscount} primal infeasibility: {_lmStop.PrimalInfeasibility}");

            UnpackVariables(x);

            return (_lmStop.PrimalInfeasibility, rep.terminationtype);
        }

        /// <summary>
        ///     Brent's method on the length of the coast, minimizing the adjustable burntime of the costate solve at each
        ///     length.  The solve at MinT has already been done and is passed in, since Brent never evaluates the ends of the
        ///     bracket.  The best length and its variables are left in place.
        /// </summary>
        private (double pf, int terminationType) OptimizeCoast(double pf0, int terminationType0, CancellationToken cancellationToken)
        {
            Phase coast = _phases[_coast];

            // worse than any feasible burntime, so an unconverged or underground length always loses but still has a finite cost
            double btMax = 0;
            foreach (Phase phase in _phases)
                if (!phase.Coast && phase.AllowShutdown && !phase.MassContinuity)
                    btMax += phase.MaxT;

            var evals = new List<CoastEval>();

            evals.Add(Evaluate(pf0, terminationType0));

            BrentMin.Solve(Cost, coast.MinT, coast.MaxT, null, COAST_RTOL);

            CoastEval best = evals[0];
            foreach (CoastEval e in evals)
                if (e.Cost < best.Cost)
                    best = e;

            _tc = best.Tc;
            UnpackVariables(best.X);

            PrintDebug(
                $"AscentGuesser: coast: {_tc * _problem.Scale.TimeScale} s burntime: {best.Cost * _problem.Scale.TimeScale} s lowest altitude: {(best.Rmin - _problem.RBody) * _problem.Scale.LengthScale} m evaluations: {evals.Count} primal infeasibility: {best.Pf}");

            return (best.Pf, best.TerminationType);

            double Cost(double tc, object? o)
            {
                _tc = tc;

                // Brent jumps around the bracket, so warm start from the nearest length which converged
                int nearest = -1;
                for (int i = 0; i < evals.Count; i++)
                    if (evals[i].Converged && (nearest < 0 || Abs(evals[i].Tc - tc) < Abs(evals[nearest].Tc - tc)))
                        nearest = i;

                if (nearest >= 0)
                    UnpackVariables(evals[nearest].X);
                else
                    InitialVariables();

                (double pf, int terminationType) = SolveCostates(cancellationToken);

                CoastEval e = Evaluate(pf, terminationType);
                evals.Add(e);
                return e.Cost;
            }

            CoastEval Evaluate(double pf, int terminationType)
            {
                // the last shot was a finite difference, so fly the solved variables for their burntime and lowest point
                Shoot(null);

                bool converged = terminationType > 0 && pf <= COAST_CONVERGED;

                // FIXME: no margin above the ground, so the best length can skim it
                double depth = Max(_problem.RBody - _rmin, 0);
                double penalty = (converged ? 0 : pf) + depth;
                if (!IsFinite(penalty))
                    penalty = 1.0;

                double cost = penalty > 0 ? btMax + penalty : _flownBt;

                return new CoastEval(_tc, PackVariables(), pf, terminationType, converged, _rmin, cost);
            }
        }

        // one length of the coast tried by OptimizeCoast
        private readonly struct CoastEval
        {
            public readonly double   Tc;
            public readonly double[] X;
            public readonly double   Pf;
            public readonly int      TerminationType;
            public readonly bool     Converged;
            public readonly double   Rmin;
            public readonly double   Cost;

            public CoastEval(double tc, double[] x, double pf, int terminationType, bool converged, double rmin, double cost)
            {
                Tc              = tc;
                X               = x;
                Pf              = pf;
                TerminationType = terminationType;
                Converged       = converged;
                Rmin            = rmin;
                Cost            = cost;
            }
        }

        public Solution InitialGuess(PhaseCollection phases, CancellationToken cancellationToken = default)
        {
            _phases = phases;
            _solver.CancellationToken = cancellationToken;
            _rT = _problem.Terminal.GuessRadius();
            _vT = _problem.Terminal.GuessVelocity();
            _gammaT = _problem.Terminal.GuessFPA();
            _incT = _problem.Terminal.IncT();
            if (_vT < 0)
            {
                _vT = Astro.CircularVelocity(1.0, _rT);
                _energyCost = true;
            }

            // FIXME: the energy objective holds its coast at MinT
            _coast = -1;
            for (int p = 0; p < _phases.Count && !_energyCost; p++)
            {
                Phase phase = _phases[p];
                if (!phase.Coast || phase.MaxT <= phase.MinT)
                    continue;

                _coast = p;
                _tc = phase.MinT;
                break;
            }

            InitialVariables();

            (double pf, int terminationType) = SolveCostates(cancellationToken);

            if (_coast >= 0)
                (pf, terminationType) = OptimizeCoast(pf, terminationType, cancellationToken);

            if (terminationType < 0)
                throw new Exception($"AscentGuesser: Levenberg-Marquardt solver terminated abnormally: {terminationType}");

            var solution = new Solution(_problem, _flightPlan);

            Shoot(solution);

            return solution;
        }
    }
}
