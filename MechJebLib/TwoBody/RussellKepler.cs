/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using static System.Math;

/*
 * Russell's universal variable propagator for the Kepler problem.
 *
 * Written from the equations and algorithms of:
 *
 *   Russell, R. P. "Complete Kepler Propagator Including Second-Order Sensitivities."
 *   Journal of Guidance, Control, and Dynamics (2026), doi:10.2514/1.G009657.
 *
 * Section, equation, algorithm and table numbers in the comments are those of the paper.
 * Russell's pKep was only used to identify constants and as a numerical source of truth.
 * Only the first order sensitivities are implemented, and only with time as the independent
 * variable.  The differences from the paper and from pKep are:
 *
 * - The 1/n! of the Taylor series is missing from the published correction terms (Eq. 24), and
 *   is restored here.  See RussellKeplerRoot.
 * - The correction terms are evaluated in the ratios F_i/F_1 instead of over powers of F_1,
 *   the largest of which can overflow.
 * - The correction series is cut off at the first term which is larger than the Newton step.
 *   This guard is not in the paper.  pKep uses the same criterion.
 * - Up to 20 iterations are allowed instead of the 5 of pKep, for orbits close to rectilinear.
 * - The initial guess for an ellipse does not step off the parabola, which would shorten the
 *   period of an ellipse very close to one.  See RussellKeplerGuess.
 * - pKep refuses inputs which are out of the range it considers reasonable (the state, time of
 *   flight, eccentricity and number of revolutions).  There are no such limits here.
 * - pKep reports a root solve which runs out of iterations as an error.  Here that is optional
 *   (strict), and otherwise the last iterate is used, since most of the callers are optimizers
 *   that will back away from there anyway.
 */

namespace MechJebLib.TwoBody
{
    /// <summary>
    ///     Propagates a Keplerian orbit using Russell's universal variable formulation.  It has no singularities other than an
    ///     initial or final position at the origin, so it is good for all conics, including the parabola and orbits close to it.
    /// </summary>
    /// <remarks>
    ///     The inputs are normalized so that |r0| = 1 and mu = 1, the universal variable X comes from the root solve of Kepler's
    ///     equation (<see cref="RussellKeplerRoot" />, seeded by <see cref="RussellKeplerGuess" />), and everything else is then
    ///     an explicit function of X and the initial state.
    /// </remarks>
    public static class RussellKepler
    {
        /// <summary>
        ///     Propagates the state over a time of flight.
        /// </summary>
        /// <param name="mu">Gravitational parameter</param>
        /// <param name="tau">Time of flight, negative to propagate backwards</param>
        /// <param name="ri">Initial position vector</param>
        /// <param name="vi">Initial velocity vector</param>
        /// <param name="strict">
        ///     Throw if the root solve runs out of iterations, instead of returning the state for its last iterate.
        /// </param>
        /// <returns>The final position and velocity vectors</returns>
        /// <exception cref="InvalidOperationException">If there is no solution at all, e.g. for non-finite inputs or ri = 0.</exception>
        /// <exception cref="ConvergenceException">With strict, if the root solve does not converge.</exception>
        public static (V3 rf, V3 vf) Solve(double mu, double tau, V3 ri, V3 vi, bool strict = false)
        {
            (double sigma, double vsq, double alpha, double lu, double tu, double vu) = Normalize(mu, ri, vi);

            double x = RussellKeplerRoot.Solve(sigma, alpha, vsq, tau / tu, strict);

            RussellKeplerRoot.UniversalFunctions(x, alpha, out double s0, out double s1, out double s2, out double _);

            V3 r0 = ri / lu;
            V3 v0 = vi / vu;

            double rmag = s0 + sigma * s1 + s2; // Eq. (12)

            // Eq. (10), with T - s3 = s1 + sigma s2 substituted into g
            double f = 1.0 - s2;
            double g = sigma * s2 + s1;
            double fDot = -s1 / rmag;
            double gDot = 1.0 - s2 / rmag;

            // Eq. (9)
            V3 rf = f * r0 + g * v0;
            V3 vf = fDot * r0 + gDot * v0;

            return (rf * lu, vf * vu);
        }

        /// <summary>
        ///     Propagates the state over a time of flight, with derivatives with respect to only the time of flight.
        /// </summary>
        /// <param name="mu">Gravitational parameter</param>
        /// <param name="tau">Time of flight, negative to propagate backwards</param>
        /// <param name="ri">Initial position vector</param>
        /// <param name="vi">Initial velocity vector</param>
        /// <param name="strict">Throw if the root solve runs out of iterations (see the other overload)</param>
        /// <returns>The final position and velocity vectors, with derivatives along the dual part of the time of flight</returns>
        public static (DualV3 rf, DualV3 vf) Solve(double mu, Dual tau, V3 ri, V3 vi, bool strict = false)
        {
            (V3 rfM, V3 vfM) = Solve(mu, tau.M, ri, vi, strict);
            double rfM3 = rfM.sqrMagnitude * rfM.magnitude;
            var rf = new DualV3(rfM, vfM * tau.D);
            var vf = new DualV3(vfM, -mu * rfM / rfM3 * tau.D);
            return (rf, vf);
        }

        /// <summary>
        ///     Propagates the state over a time of flight, and computes the state transition matrix, decomposed into 3x3 matrices:
        ///     <code>
        ///  [ 𝛿rf ] = [ stmRfR0 stmRfV0 ] [ 𝛿r0 ]
        ///  [ 𝛿vf ]   [ stmVfR0 stmVfV0 ] [ 𝛿v0 ]
        ///     </code>
        /// </summary>
        /// <remarks>
        ///     Section IV gives the partial derivatives at a fixed X (asynchronous), so neighboring trajectories are compared at
        ///     different times.  Section V then maps them to a fixed time of flight (synchronous), which is the usual STM, with the
        ///     derivatives of the time of flight at a fixed X.
        ///
        ///     In the normalized problem the final state only depends on the initial one through the vectors r0 and v0 and the scalars
        ///     sigma and alpha.  The derivatives of sigma are v0 and r0, and those of alpha are 2 r0 and 2 v0 (Eq. (5) at |r0| = mu
        ///     = 1).  sigma only enters through f and g, so its terms are folded into theirs below.  alpha also enters through the
        ///     universal functions (Eq. (8)), and its terms are the outer products with 2 r0 and 2 v0.
        /// </remarks>
        /// <param name="mu">Gravitational parameter</param>
        /// <param name="tau">Time of flight, negative to propagate backwards</param>
        /// <param name="ri">Initial position vector</param>
        /// <param name="vi">Initial velocity vector</param>
        /// <param name="strict">Throw if the root solve runs out of iterations (see <see cref="Solve(double,double,V3,V3,bool)" />)</param>
        /// <returns>The final position and velocity vectors, and the four blocks of the state transition matrix</returns>
        public static (V3 rf, V3 vf, M3 stmRfR0, M3 stmRfV0, M3 stmVfR0, M3 stmVfV0) Solve2(double mu, double tau, V3 ri, V3 vi,
            bool strict = false)
        {
            (double sigma, double vsq, double alpha, double lu, double tu, double vu) = Normalize(mu, ri, vi);

            double x = RussellKeplerRoot.Solve(sigma, alpha, vsq, tau / tu, strict);

            UniversalFunctions(x, alpha, out double s0, out double s1, out double s2, out double s3, out double s4, out double s5);

            V3 r0 = ri / lu;
            V3 v0 = vi / vu;

            double rmag = s0 + sigma * s1 + s2; // Eq. (12)

            // Eq. (10), with T - s3 = s1 + sigma s2 substituted into g
            double f = 1.0 - s2;
            double g = sigma * s2 + s1;
            double fDot = -s1 / rmag;
            double gDot = 1.0 - s2 / rmag;

            // derivatives with respect to alpha, Eq. (8), where the one of s0 is recursive
            double s1Alpha = (x * s2 - s3) * 0.5;
            double s2Alpha = (x * s3 - 2.0 * s4) * 0.5;
            double s3Alpha = (x * s4 - 3.0 * s5) * 0.5;
            double s0Alpha = s2 + alpha * s2Alpha;

            double gAlpha = s1Alpha + sigma * s2Alpha;
            double tAlpha = gAlpha + s3Alpha; // of the time of flight, Eq. (1)
            double rmagAlpha = s0Alpha + sigma * s1Alpha + s2Alpha;
            double fDotAlpha = (s1 * rmagAlpha / rmag - s1Alpha) / rmag;
            double gDotAlpha = (s2 * rmagAlpha / rmag - s2Alpha) / rmag;

            V3 rfAlpha = -s2Alpha * r0 + gAlpha * v0;
            V3 vfAlpha = fDotAlpha * r0 + gDotAlpha * v0;

            // derivatives of g and of the final radius with respect to r0 and v0, at a fixed alpha and X
            V3 gR0 = s1 * r0 + s2 * v0;
            V3 gV0 = s2 * r0;
            V3 rmagR0 = s0 * r0 + s1 * v0;
            V3 rmagV0 = s1 * r0;

            double s1OverR = s1 / rmag;
            double s1OverR2 = s1OverR / rmag;
            double s2OverR2 = s2 / (rmag * rmag);

            // The asynchronous STM, Eq. (37), from differentiating Eq. (9): the coefficient itself on the diagonal, an outer product
            // for the derivative of each coefficient, and the term of alpha.
            M3 stmRfR0 = M3.Diagonal(f)
                + s2 * V3.Outer(r0, r0)
                + V3.Outer(v0, gR0)
                + 2.0 * V3.Outer(rfAlpha, r0);

            M3 stmRfV0 = M3.Diagonal(g)
                + V3.Outer(v0, gV0)
                + 2.0 * V3.Outer(rfAlpha, v0);

            M3 stmVfR0 = M3.Diagonal(fDot)
                + V3.Outer(r0, s1OverR2 * rmagR0 + s1OverR * r0)
                + V3.Outer(v0, s2OverR2 * rmagR0)
                + 2.0 * V3.Outer(vfAlpha, r0);

            M3 stmVfV0 = M3.Diagonal(gDot)
                + V3.Outer(r0, s1OverR2 * rmagV0)
                + V3.Outer(v0, s2OverR2 * rmagV0)
                + 2.0 * V3.Outer(vfAlpha, v0);

            // derivatives of the time of flight at a fixed X, Eq. (40).  It is g + s3, so other than alpha they are those of g.
            V3 tR0 = 2.0 * tAlpha * r0 + gR0;
            V3 tV0 = 2.0 * tAlpha * v0 + gV0;

            // Eq. (9)
            V3 rf = f * r0 + g * v0;
            V3 vf = fDot * r0 + gDot * v0;

            // back to the units of the caller
            rf *= lu;
            vf *= vu;
            stmRfV0 *= tu;
            stmVfR0 /= tu;
            tR0 *= tu / lu;
            tV0 *= tu * tu / lu;

            // to a fixed time of flight, Eq. (38), with the equations of motion at the final state from Eq. (42)
            V3 af = -mu / (rf.sqrMagnitude * rf.magnitude) * rf;

            stmRfR0 -= V3.Outer(vf, tR0);
            stmRfV0 -= V3.Outer(vf, tV0);
            stmVfR0 -= V3.Outer(af, tR0);
            stmVfV0 -= V3.Outer(af, tV0);

            return (rf, vf, stmRfR0, stmRfV0, stmVfR0, stmVfV0);
        }

        /// <summary>
        ///     The scalars of the problem normalized to |r0| = 1 and mu = 1, and the units of length, time and velocity to get there.
        /// </summary>
        /// <returns>sigma = r0 . v0, v0^2, alpha = v0^2 - 2 = -1/a (Eq. (5)), and the units</returns>
        private static (double sigma, double vsq, double alpha, double lu, double tu, double vu) Normalize(double mu, V3 ri, V3 vi)
        {
            double sqrtmu = Sqrt(mu);
            double lu = ri.magnitude;
            double sqrtLu = Sqrt(lu);
            double tu = lu * sqrtLu / sqrtmu;

            double toLu = 1.0 / lu;
            double toVu = sqrtLu / sqrtmu;
            double vu = 1.0 / toVu;

            double sigma = V3.Dot(ri, vi) * toLu * toVu;
            double vsq = vi.sqrMagnitude * toVu * toVu;
            double alpha = vsq - 2.0;

            return (sigma, vsq, alpha, lu, tu, vu);
        }

        /// <summary>
        ///     The universal functions s0 through s5 of Eq. (4), computed like the "time+state+STM" column of Table 1.
        /// </summary>
        /// <remarks>
        ///     Away from the parabola s2 and s3 come from the Stumpff functions, like they do in
        ///     <see cref="RussellKeplerRoot.UniversalFunctions" />, and s4 and s5 from them.  That divides by alpha, which is zero on
        ///     the parabola, so close to it s4 and s5 come from their series instead, and s2 and s3 from them.
        /// </remarks>
        private static void UniversalFunctions(double x, double alpha, out double s0, out double s1, out double s2, out double s3,
            out double s4, out double s5)
        {
            double x2 = x * x;
            double x3 = x2 * x;
            double z = -x2 * alpha; // Eq. (16)

            if (Abs(z) > RussellKeplerRoot.EPS_P)
            {
                RussellKeplerRoot.StumpffFunctions(z, x2, x3, out s2, out s3);

                // Eq. (17)
                s4 = (s2 - x2 / 2.0) / alpha;
                s5 = (s3 - x3 / 6.0) / alpha;
            }
            else
            {
                // The series of Eq. (4) in Horner form, on w = alpha x^2 = -z:
                //   s4 = x^4 sum_j w^j / (2j+4)!    s5 = x^5 sum_j w^j / (2j+5)!
                double w = alpha * x2;

                double c4 = 1.0 / 2432902008176640000.0; // 1/20!
                c4 = c4 * w + 1.0 / 6402373705728000.0; // 1/18!
                c4 = c4 * w + 1.0 / 20922789888000.0; // 1/16!
                c4 = c4 * w + 1.0 / 87178291200.0; // 1/14!
                c4 = c4 * w + 1.0 / 479001600.0; // 1/12!
                c4 = c4 * w + 1.0 / 3628800.0; // 1/10!
                c4 = c4 * w + 1.0 / 40320.0; // 1/8!
                c4 = c4 * w + 1.0 / 720.0; // 1/6!
                c4 = c4 * w + 1.0 / 24.0; // 1/4!

                double c5 = 1.0 / 51090942171709440000.0; // 1/21!
                c5 = c5 * w + 1.0 / 121645100408832000.0; // 1/19!
                c5 = c5 * w + 1.0 / 355687428096000.0; // 1/17!
                c5 = c5 * w + 1.0 / 1307674368000.0; // 1/15!
                c5 = c5 * w + 1.0 / 6227020800.0; // 1/13!
                c5 = c5 * w + 1.0 / 39916800.0; // 1/11!
                c5 = c5 * w + 1.0 / 362880.0; // 1/9!
                c5 = c5 * w + 1.0 / 5040.0; // 1/7!
                c5 = c5 * w + 1.0 / 120.0; // 1/5!

                s4 = x2 * x2 * c4;
                s5 = x2 * x3 * c5;

                // Eq. (6)
                s2 = alpha * s4 + x2 / 2.0;
                s3 = alpha * s5 + x3 / 6.0;
            }

            // Eq. (6)
            s0 = alpha * s2 + 1.0;
            s1 = alpha * s3 + x;
        }
    }
}
