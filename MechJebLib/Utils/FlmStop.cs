/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static System.Math;

namespace MechJebLib.Utils
{
    /// <summary>
    ///     Stops ALGLIB's Levenberg-Marquardt solver (minlm) once the residuals are under a tolerance, for using it to solve a
    ///     system of nonlinear equations.  ALGLIB itself can only stop on the step size, the iteration count, or when it can no
    ///     longer reduce the sum of squares.
    ///     The measure is the 2-norm of the residuals, in the caller's units, taken from the sum of squares that each report is
    ///     passed, together with any violation of the box constraints.  Nothing else is read from the solver state, so this
    ///     holds at every report: the starting point, each accepted step, and the final report when the solver stops itself.
    ///     There is no optimality to settle, and the point returned is the one which was measured, so the first point under
    ///     the tolerance stops it.
    /// </summary>
    internal sealed class FlmStop
    {
        public const double DEFAULT_CONSTRAINT_TOLERANCE = 1e-9;

        private readonly alglib.ndimensional_rep _reportHandle;

        private alglib.minlmstate? _state;
        private double _constraintTolerance;
        private bool _seenStartingPoint;

        /// <summary>2-norm of the residuals and of any bound violations at the last reported point, NaN until the first report.</summary>
        public double PrimalInfeasibility { get; private set; } = double.NaN;

        /// <summary>Points reported so far, after the starting point.</summary>
        public int Iterations { get; private set; }

        /// <summary>True once termination has been requested from the solver.</summary>
        public bool StopRequested { get; private set; }

        public FlmStop() => _reportHandle = (x, func, obj) => Report(x, func);

        /// <summary>
        ///     Starts over for a new solve, turns on iteration reports for the state, and returns the callback to pass to
        ///     minlmoptimize.  One of these can be kept and attached to each solve in turn, which allocates nothing.
        /// </summary>
        /// <param name="state">the solver state</param>
        /// <param name="constraintTolerance">largest allowed 2-norm of the residuals</param>
        public alglib.ndimensional_rep Attach(alglib.minlmstate state, double constraintTolerance = DEFAULT_CONSTRAINT_TOLERANCE)
        {
            _state = state;
            _constraintTolerance = constraintTolerance;
            _seenStartingPoint = false;
            PrimalInfeasibility = double.NaN;
            Iterations = 0;
            StopRequested = false;

            alglib.minlmsetxrep(state, true);
            return _reportHandle;
        }

        /// <summary>Lets go of the solver state, for when this is going to outlive it.</summary>
        public void Detach() => _state = null;

        private void Report(double[] x, double func)
        {
            alglib.minlmstate state = _state!;

            if (_seenStartingPoint)
                Iterations++;
            _seenStartingPoint = true;

            PrimalInfeasibility = Measure(state.innerobj, x, func);

            // NaN never passes
            if (StopRequested || !(PrimalInfeasibility <= _constraintTolerance))
                return;

            // at the starting point this is acted on at once.  After that it is only acted on once the solver has refreshed
            // its Jacobian and tried the next step, but it then discards those and returns the point being reported here.
            StopRequested = true;
            alglib.minlmrequesttermination(state);
        }

        // func is the minlm objective, the sum of squares of the residuals at x.  ALGLIB clips the starting point into the box
        // and its steps are box constrained, so the bound term ought to stay zero, but it costs next to nothing to check.
        private static double Measure(alglib.minlm.minlmstate s, double[] x, double func)
        {
            // none of the callers have linear constraints, which minlm only satisfies approximately, and which would need
            // measuring from s.cleic
            CheckDebug.True(s.nec + s.nic == 0);

            double sumsq = func;

            for (int i = 0; i < s.n; i++)
            {
                if (s.havebndl[i] && x[i] < s.bndl[i])
                    sumsq += (s.bndl[i] - x[i]) * (s.bndl[i] - x[i]);
                if (s.havebndu[i] && x[i] > s.bndu[i])
                    sumsq += (x[i] - s.bndu[i]) * (x[i] - s.bndu[i]);
            }

            return Sqrt(sumsq);
        }
    }
}
