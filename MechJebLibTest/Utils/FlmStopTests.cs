/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Utils;
using Xunit;
using static System.Math;

namespace MechJebLibTest.Utils
{
    // FlmStop measures the sum of squares that minlm passes to its report callback, which is documented, and the box bounds,
    // which it reads from the solver state.  These pin down that the sum of squares is of the residuals at the reported
    // point, and that the bounds only count when they are violated.
    public class FlmStopTests
    {
        private const int N = 2;

        //     x0^2 + x1^2 = 1
        //     x0 = x1             with a root at (sqrt(1/2), sqrt(1/2))
        private static readonly double[] _x0 = { 2.0, 0.5 };

        private static void Function(double[] x, double[] fi, double[,] jac, object? obj = null)
        {
            Residuals(x, fi);

            jac[0, 0] = 2 * x[0];
            jac[0, 1] = 2 * x[1];
            jac[1, 0] = 1;
            jac[1, 1] = -1;
        }

        private static void Residuals(double[] x, double[] fi)
        {
            fi[0] = x[0] * x[0] + x[1] * x[1] - 1;
            fi[1] = x[0] - x[1];
        }

        private static double ResidualNorm(double[] x)
        {
            double[] fi = new double[2];
            Residuals(x, fi);
            return Sqrt(fi[0] * fi[0] + fi[1] * fi[1]);
        }

        private static alglib.minlmstate Create(double[] x0)
        {
            alglib.minlmcreatevj(2, x0, out alglib.minlmstate state);
            alglib.minlmsetcond(state, 1e-15, 100);
            return state;
        }

        private static alglib.minlmstate Create() => Create(_x0);

        [Fact]
        public void StopsAtTheReportedPoint()
        {
            // loose enough that it stops well short of where the solver would stop itself
            const double TOLERANCE = 1e-3;

            alglib.minlmstate state = Create();
            var stop = new FlmStop();
            alglib.ndimensional_rep report = stop.Attach(state, TOLERANCE);

            double[]? requestedAt = null;
            alglib.minlmoptimize(state, (x, fi, obj) => Residuals(x, fi), Function, (x, func, obj) =>
            {
                report(x, func, obj);
                if (stop.StopRequested && requestedAt == null)
                    requestedAt = (double[])x.Clone();
            }, null);
            alglib.minlmresults(state, out double[] xf, out alglib.minlmreport rep);

            rep.terminationtype.ShouldEqual(8);
            Assert.NotNull(requestedAt);

            // the point the stop was decided on is what comes back, not the step that was tried after it
            for (int i = 0; i < N; i++)
                xf[i].ShouldEqual(requestedAt![i], 0);

            Assert.True(stop.PrimalInfeasibility <= TOLERANCE);
            Assert.True(stop.PrimalInfeasibility > 0);

            // the sum of squares minlm reports is of the residuals at the reported point
            stop.PrimalInfeasibility.ShouldEqual(ResidualNorm(xf), 1e-15);

            // running to the bitter end goes further
            alglib.minlmstate full = Create();
            alglib.minlmoptimize(full, (x, fi, obj) => Residuals(x, fi), Function, null, null);
            alglib.minlmresults(full, out double[] xfull, out alglib.minlmreport repfull);

            Assert.NotEqual(8, repfull.terminationtype);
            Assert.True(rep.iterationscount < repfull.iterationscount);
            Assert.True(ResidualNorm(xfull) < ResidualNorm(xf));
        }

        [Fact]
        public void AFeasibleStartReturnsAtOnce()
        {
            double[] root = { Sqrt(0.5), Sqrt(0.5) };
            Assert.True(ResidualNorm(root) <= FlmStop.DEFAULT_CONSTRAINT_TOLERANCE);

            alglib.minlmstate state = Create(root);
            var stop = new FlmStop();
            alglib.minlmoptimize(state, (x, fi, obj) => Residuals(x, fi), Function, stop.Attach(state), null);
            alglib.minlmresults(state, out double[] xf, out alglib.minlmreport rep);

            rep.terminationtype.ShouldEqual(8);
            rep.iterationscount.ShouldEqual(0);
            rep.nfunc.ShouldEqual(1);
            rep.njac.ShouldEqual(0);
            stop.Iterations.ShouldEqual(0);
            Assert.True(stop.StopRequested);

            for (int i = 0; i < N; i++)
                xf[i].ShouldEqual(root[i], 0);
        }

        [Fact]
        public void BoundsOnlyCountWhenViolated()
        {
            // the root is outside the box, so this ends up on x1 = 0.5 short of it.  the bounds which are nowhere near would
            // add around 10^2 if their sign was the wrong way round.
            alglib.minlmstate state = Create();
            alglib.minlmsetbc(state, new[] { -10.0, -10.0 }, new[] { 10.0, 0.5 });

            var stop = new FlmStop();
            alglib.minlmoptimize(state, (x, fi, obj) => Residuals(x, fi), Function, stop.Attach(state), null);
            alglib.minlmresults(state, out double[] xf, out alglib.minlmreport rep);

            Assert.True(rep.terminationtype > 0);
            Assert.NotEqual(8, rep.terminationtype);
            Assert.False(stop.StopRequested);

            xf[1].ShouldEqual(0.5, 0);
            Assert.True(stop.PrimalInfeasibility > 0.01);
            stop.PrimalInfeasibility.ShouldEqual(ResidualNorm(xf), 1e-15);
        }

        // the guesser keeps one of these and attaches it to each solve
        [Fact]
        public void ReattachingStartsOver()
        {
            var stop = new FlmStop();

            alglib.minlmstate first = Create();
            alglib.ndimensional_rep report = stop.Attach(first);
            alglib.minlmoptimize(first, (x, fi, obj) => Residuals(x, fi), Function, report, null);
            alglib.minlmresults(first, out double[] x1, out alglib.minlmreport rep1);

            rep1.terminationtype.ShouldEqual(8);
            Assert.True(stop.StopRequested);
            Assert.True(stop.Iterations > 0);

            stop.Detach();

            alglib.minlmstate second = Create();
            Assert.Same(report, stop.Attach(second));

            Assert.False(stop.StopRequested);
            Assert.True(double.IsNaN(stop.PrimalInfeasibility));
            stop.Iterations.ShouldEqual(0);

            alglib.minlmoptimize(second, (x, fi, obj) => Residuals(x, fi), Function, report, null);
            alglib.minlmresults(second, out double[] x2, out alglib.minlmreport rep2);

            // anything left over from the first solve would stop this one at a different point
            rep2.terminationtype.ShouldEqual(8);
            rep2.iterationscount.ShouldEqual(rep1.iterationscount);
            for (int i = 0; i < N; i++)
                x2[i].ShouldEqual(x1[i], 0);
        }
    }
}
