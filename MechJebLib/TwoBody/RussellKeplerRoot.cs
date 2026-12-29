/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.TwoBody
{
    /// <summary>
    ///     The root solve of Kepler's equation for <see cref="RussellKepler" />, which has the references (Section III.A of the
    ///     paper).  Everything is normalized to |r0| = 1 and mu = 1, and this finds the universal variable X for which (Eq. (18)):
    ///     <code>F = s1 + sigma s2 + s3 - T = 0</code>
    ///     The derivatives of F are cheap (Eqs. (20) and (21)), so every iteration takes a correction of up to ninth order, instead
    ///     of a Newton step.  It is summed one order at a time, and stops as soon as they make no difference to X (Eq. (25)).
    /// </summary>
    internal static class RussellKeplerRoot
    {
        /// <summary>
        ///     Almost everything converges in one or two iterations.  Orbits close to rectilinear take more, where the correction is
        ///     cut short and the convergence gets closer to that of Newton's method.
        /// </summary>
        private const int MAX_ITERS = 20;

        /// <summary>eps_P, the |z| below which the universal functions come from their series (Table 1)</summary>
        internal const double EPS_P = 1.25;

        /// <summary>
        ///     Solves for the universal variable X.
        /// </summary>
        /// <param name="sigma">r0 . v0, Eq. (5)</param>
        /// <param name="alpha">v0^2 - 2 = -1/a, Eq. (5)</param>
        /// <param name="v0Sq">v0^2</param>
        /// <param name="t">Time of flight, of any sign</param>
        /// <param name="strict">Throw if this runs out of iterations, instead of returning the last iterate</param>
        internal static double Solve(double sigma, double alpha, double v0Sq, double t, bool strict) =>
            SolveFromGuess(sigma, alpha, t, RussellKeplerGuess.Guess(t, sigma, alpha, v0Sq), strict);

        /// <summary>
        ///     Solves for the universal variable X, from the given initial guess.
        /// </summary>
        internal static double SolveFromGuess(double sigma, double alpha, double t, double guess, bool strict)
        {
            double x = guess;

            for (int i = 0; i < MAX_ITERS; i++)
            {
                UniversalFunctions(x, alpha, out double s0, out double s1, out double s2, out double s3);

                double r = s0 + sigma * s1 + s2; // Eq. (12)

                // Eq. (18) and its derivatives from Eqs. (20) and (21), where the first one is r
                double f0 = s1 + sigma * s2 + s3 - t;
                double f2 = sigma * s0 + (alpha + 1.0) * s1;
                double f3 = alpha * r + 1.0;
                double f4 = alpha * f2;
                double f5 = alpha * f3;
                double f6 = alpha * f4;
                double f7 = alpha * f5;
                double f8 = alpha * f6;
                double f9 = alpha * f7;

                bool converged = Correction(x, f0, r, f2, f3, f4, f5, f6, f7, f8, f9, out double dx);

                x += dx;

                if (converged)
                    return x;
            }

            // A NaN never converges, so every unusable input ends up here, and so does an iterate at the singularity (r = 0).
            if (!IsFinite(x))
                throw new InvalidOperationException($"RussellKepler: no solution for sigma={sigma} alpha={alpha} t={t} guess={guess}");

            if (strict)
                throw new ConvergenceException(
                    $"RussellKepler: no convergence in {MAX_ITERS} iterations for sigma={sigma} alpha={alpha} t={t} guess={guess}");

            return x;
        }

        /// <summary>
        ///     The correction to X of Eqs. (23) and (24), up to ninth order.  The numerators of Eq. (24) are divided through by the
        ///     power of F1 in the denominator, so every term is a product of the ratios b_i = F_i/F1.
        /// </summary>
        /// <remarks>
        ///     The 1/n! from the Taylor series of Eq. (22) is missing from the published Eq. (24): delta_2 there is -F2 F0^2 / F1^3,
        ///     but the reversion of the series gives -F2 F0^2 / (2 F1^3), and so on.  It is part of a^n/n! below.  Without it only
        ///     delta_1 is right, and the iteration is worse than Newton's method.
        /// </remarks>
        /// <returns>If the correction converged, which is when Eq. (25) was met</returns>
        private static bool Correction(double x, double f0, double f1, double f2, double f3, double f4, double f5,
            double f6, double f7, double f8, double f9, out double dx)
        {
            double invF1 = 1.0 / f1;

            double a = f0 * invF1;
            double b2 = f2 * invF1;
            double b3 = f3 * invF1;
            double b4 = f4 * invF1;
            double b5 = f5 * invF1;
            double b6 = f6 * invF1;
            double b7 = f7 * invF1;
            double b8 = f8 * invF1;
            double b9 = f9 * invF1;

            // delta_1 = -F0/F1, Newton's step.
            double an = a; // a^n / n!
            dx = -an;

            // Eq. (25) with k = 0; delta_1 is already in dx.
            double tol = EPS * Max(SQRT_EPS, Abs(x + dx));

            double mag1 = Abs(dx); // |delta_1|, the magnitude every later order is judged against
            bool stop;

            // delta_2
            an *= a / 2.0;
            double delta = -an * b2;
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            // delta_3
            double b2_2 = b2 * b2;
            an *= a / 3.0;
            delta = an * (b3 - 3.0 * b2_2);
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            // delta_4
            double b2_3 = b2_2 * b2;
            an *= a / 4.0;
            delta = -an * (b4 - 10.0 * b2 * b3 + 15.0 * b2_3);
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            // delta_5
            double b2_4 = b2_2 * b2_2;
            double b3_2 = b3 * b3;
            an *= a / 5.0;
            delta = an * (b5 - 15.0 * b2 * b4 - 10.0 * b3_2 + 105.0 * b2_2 * b3 - 105.0 * b2_4);
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            // delta_6
            double b2_5 = b2_4 * b2;
            an *= a / 6.0;
            delta = -an * (b6 - 21.0 * b2 * b5 - 35.0 * b3 * b4 + 210.0 * b2_2 * b4 + 280.0 * b2 * b3_2
                - 1260.0 * b2_3 * b3 + 945.0 * b2_5);
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            // delta_7 = (k1 + k2) / F1^6
            double b2_6 = b2_3 * b2_3;
            double b3_3 = b3_2 * b3;
            double b4_2 = b4 * b4;
            an *= a / 7.0;
            double k1 = b7 - 28.0 * b2 * b6 - 56.0 * b3 * b5 - 35.0 * b4_2 + 378.0 * b2_2 * b5
                + 1260.0 * b2 * b3 * b4;
            double k2 = 280.0 * b3_3 - 3150.0 * b2_3 * b4 - 6300.0 * b2_2 * b3_2 + 17325.0 * b2_4 * b3
                - 10395.0 * b2_6;
            delta = an * (k1 + k2);
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            // delta_8 = (k3 + k4 + k5) / F1^7
            double b2_7 = b2_6 * b2;
            an *= a / 8.0;
            double k3 = b8 - 36.0 * b2 * b7 - 84.0 * b3 * b6 - 126.0 * b4 * b5 + 630.0 * b2_2 * b6
                + 2520.0 * b2 * b3 * b5;
            double k4 = 1575.0 * b2 * b4_2 + 2100.0 * b3_2 * b4 - 6930.0 * b2_3 * b5 - 34650.0 * b2_2 * b3 * b4
                - 15400.0 * b2 * b3_3;
            double k5 = 51975.0 * b2_4 * b4 + 138600.0 * b2_3 * b3_2 - 270270.0 * b2_5 * b3 + 135135.0 * b2_7;
            delta = -an * (k3 + k4 + k5);
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            // delta_9 = (k6 + k7 + k8 + k9) / F1^8
            double b2_8 = b2_4 * b2_4;
            double b3_4 = b3_2 * b3_2;
            double b5_2 = b5 * b5;
            an *= a / 9.0;
            double k6 = b9 - 45.0 * b2 * b8 - 120.0 * b3 * b7 - 210.0 * b4 * b6 - 126.0 * b5_2
                + 990.0 * b2_2 * b7 + 4620.0 * b2 * b3 * b6;
            double k7 = 6930.0 * b2 * b4 * b5 + 4620.0 * b3_2 * b5 + 5775.0 * b3 * b4_2 - 13860.0 * b2_3 * b6
                - 83160.0 * b2_2 * b3 * b5;
            double k8 = -51975.0 * b2_2 * b4_2 - 138600.0 * b2 * b3_2 * b4 - 15400.0 * b3_4
                + 135135.0 * b2_4 * b5 + 900900.0 * b2_3 * b3 * b4;
            double k9 = 600600.0 * b2_2 * b3_3 - 945945.0 * b2_5 * b4 - 3153150.0 * b2_4 * b3_2
                + 4729725.0 * b2_6 * b3 - 2027025.0 * b2_8;
            delta = an * (k6 + k7 + k8 + k9);
            if (AddOrder(ref dx, mag1, delta, tol, out stop)) return stop;

            return false;
        }

        /// <summary>
        ///     Adds one order to the correction, and decides if the series stops there.
        /// </summary>
        /// <remarks>
        ///     Other than for Eq. (25) it stops at a term which is larger than delta_1, which is not in the paper (see
        ///     <see cref="RussellKepler" />).  This is a series in delta_1 = -F0/F1, which diverges when delta_1 is too large for the
        ///     ratios b_i.  That happens close to the singularity, where F1 = r goes to zero.  The higher orders then overshoot by
        ///     orders of magnitude, while delta_1 is still a good Newton step.  So that term is dropped and the next iteration starts
        ///     from what there is.  The terms before it don't have to decrease, only to stay under delta_1: with a bad initial guess
        ///     they are needed even when they don't.
        /// </remarks>
        /// <returns>True to stop, and then <paramref name="converged" /> is whether it was for Eq. (25)</returns>
        private static bool AddOrder(ref double dx, double mag1, double delta, double tol, out bool converged)
        {
            double mag = Abs(delta);

            // Eq. (25): the higher orders are smaller still
            if (mag < tol)
            {
                dx += delta;
                converged = true;
                return true;
            }

            converged = false;

            if (mag > mag1)
                return true;

            dx += delta;
            return false;
        }

        /// <summary>
        ///     The universal functions s0 through s3 of Eq. (4), computed like the "time+state" column of Table 1: s2 and s3 from the
        ///     Stumpff functions, or from their series close to the parabola, and then s0 and s1 from them.
        /// </summary>
        internal static void UniversalFunctions(double x, double alpha, out double s0, out double s1, out double s2, out double s3)
        {
            double x2 = x * x;
            double x3 = x2 * x;
            double z = -x2 * alpha; // Eq. (16)

            if (Abs(z) > EPS_P)
            {
                StumpffFunctions(z, x2, x3, out s2, out s3);
            }
            else
            {
                // The series of Eq. (4) in Horner form, on w = alpha x^2 = -z:
                //   s2 = x^2 sum_j w^j / (2j+2)!    s3 = x^3 sum_j w^j / (2j+3)!
                double w = alpha * x2;

                double c2 = 1.0 / 6402373705728000.0; // 1/18!
                c2 = c2 * w + 1.0 / 20922789888000.0; // 1/16!
                c2 = c2 * w + 1.0 / 87178291200.0; // 1/14!
                c2 = c2 * w + 1.0 / 479001600.0; // 1/12!
                c2 = c2 * w + 1.0 / 3628800.0; // 1/10!
                c2 = c2 * w + 1.0 / 40320.0; // 1/8!
                c2 = c2 * w + 1.0 / 720.0; // 1/6!
                c2 = c2 * w + 1.0 / 24.0; // 1/4!
                c2 = c2 * w + 1.0 / 2.0; // 1/2!

                double c3 = 1.0 / 121645100408832000.0; // 1/19!
                c3 = c3 * w + 1.0 / 355687428096000.0; // 1/17!
                c3 = c3 * w + 1.0 / 1307674368000.0; // 1/15!
                c3 = c3 * w + 1.0 / 6227020800.0; // 1/13!
                c3 = c3 * w + 1.0 / 39916800.0; // 1/11!
                c3 = c3 * w + 1.0 / 362880.0; // 1/9!
                c3 = c3 * w + 1.0 / 5040.0; // 1/7!
                c3 = c3 * w + 1.0 / 120.0; // 1/5!
                c3 = c3 * w + 1.0 / 6.0; // 1/3!

                s2 = x2 * c2;
                s3 = x3 * c3;
            }

            // Eq. (6): s_i = alpha s_{i+2} + x^i / i!
            s0 = alpha * s2 + 1.0;
            s1 = alpha * s3 + x;
        }

        /// <summary>
        ///     s2 = C x^2 and s3 = S x^3 from the Stumpff functions C and S, Eqs. (13) - (15).  They are indeterminate at z = 0.
        /// </summary>
        internal static void StumpffFunctions(double z, double x2, double x3, out double s2, out double s3)
        {
            double zBar = Sqrt(Abs(z));
            double cTilde, sTilde;

            if (z > 0.0)
            {
                cTilde = Cos(zBar);
                sTilde = Sin(zBar);
            }
            else
            {
                cTilde = Cosh(zBar);
                sTilde = Sinh(zBar);
            }

            s2 = (1.0 - cTilde) / z * x2;
            s3 = (zBar - sTilde) / (z * zBar) * x3;
        }
    }
}
