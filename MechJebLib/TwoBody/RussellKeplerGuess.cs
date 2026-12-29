/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.TwoBody
{
    /// <summary>
    ///     The initial guess for the universal variable X in <see cref="RussellKeplerRoot" />, from Algorithms 1-4 (Section III.B)
    ///     of the paper that <see cref="RussellKepler" /> references:
    ///     Alg. 1  <see cref="Guess" />   guess for X    given {T*, sigma, alpha}
    ///     Alg. 2  <see cref="HyperbolicAnomaly" />   guess for H    given {M, e}
    ///     Alg. 3  <see cref="EccentricAnomaly" />    guess for E    given {M, e}
    ///     Alg. 4  <see cref="NearParabola" />        guess for E|H  given {M, e ~ 1}
    ///     They are only good to about one digit by design.
    /// </summary>
    internal static class RussellKeplerGuess
    {
        /// <summary>Sign that never returns zero.</summary>
        private static int Sign(double x) => x < 0 ? -1 : 1;

        /// <summary>
        ///     Algorithm 1. Initial guess X* for the universal variable root solve.
        /// </summary>
        /// <param name="tStar">T*, time of flight [TU]. Any sign, -inf &lt; T* &lt; inf.</param>
        /// <param name="sigma">sigma = r0 . v0 [LU^2/TU].</param>
        /// <param name="v0Sq">v0^2 [LU^2/TU^2]</param>
        /// <returns>Initial guess X* for Eq. (22)/(26).</returns>
        /// <remarks>
        ///     Inputs must be normalized so that |r0| = 1 LU and mu = 1 LU^3/TU^2.
        /// </remarks>
        internal static double Guess(double tStar, double sigma, double alpha, double v0Sq)
        {
            const double EPS_T = 1.0e-2; // eps_T : "r not changing fast / T* small" test
            const double EPS_A = 1.0e-12; // eps_a : closest allowed |1/a| to the parabola, hyperbola side
            const double EPS_C = 1.0e-14; // eps_c : near-circular cutoff

            double p = Max(0.0, v0Sq - sigma * sigma); // p = h^2/mu
            double aInv = -alpha; // 1/a

            // First two terms of the Taylor series for the change in radius.
            double rho = Abs(sigma * tStar) + Abs((p - 1.0) * tStar * tStar / 2.0);

            double xStar;

            if (rho < EPS_T)
            {
                // Exact in the limit T* -> 0:  X = (r0/sqrt(mu)) T* = T*.
                return tStar;
            }

            if (aInv < EPS)
            {
                // ---- hyperbola guess, inclusive of the parabola -------------------------
                // Steps off the parabola, and is what makes 1/a negative at all for the sliver of
                // genuine ellipses with 0 <= 1/a < eps that are routed here.
                aInv = Min(-EPS_A, aInv);
                double e = Sqrt(Max(0.0, 1.0 - p * aInv)); // pg 28 of [22] (the max is defensive)
                double aS = Sqrt(1.0 / -aInv); // sqrt(|a|)
                double oneOverNm = aS * aS * aS; // 1 / mean motion

                double h0 = Acosh(Max(1.0, (1.0 - aInv) / e)); // r0 = a(1 + e cosh H0)
                if (sigma < 0.0) h0 = -h0; // inbound

                double tp = (e * Sinh(h0) - h0) * oneOverNm + tStar; // time past periapse at the end
                double m = Abs(tp) / oneOverNm; // |M|, Eq. (27)

                double hf = HyperbolicAnomaly(m, e);
                hf = Sign(tp) * hf;
                xStar = aS * (hf - h0); // Eq. (28)
            }
            else
            {
                // ---- ellipse guess ------------------------------------------------------
                // No step off the parabola here, deliberately: the branch above already took
                // everything below eps, so 1/a >= eps and sqrt(a), the mean motion and the period
                // are all finite without help.  Clamping to eps_a as the hyperbola side does would
                // only ever raise a legitimate 1/a, and it shortens the period by (eps_a a)^(3/2) -
                // up to five orders of magnitude for the near-parabolic ellipses.  Below the
                // clamped period that is a harmless perturbation of a one-digit guess, but T*
                // beyond it is divided by the wrong period, and the whole revolutions the guess
                // reports are ones the orbit never made.
                double e = Sqrt(Max(0.0, 1.0 - p * aInv)); // pg 28 of [22] (the max is defensive)
                double aS = Sqrt(1.0 / aInv); // sqrt(a)
                double oneOverNm = aS * aS * aS; // 1 / mean motion

                double tp0, e0;
                if (e < EPS_C)
                {
                    tp0 = 0.0; // near-circular
                    e0 = 0.0;
                }
                else
                {
                    e0 = SafeAcos((1.0 - aInv) / e); // r0 = a(1 - e cos E0)
                    if (sigma < 0.0) e0 = -e0; // inbound
                    tp0 = (e0 - e * Sin(e0)) * oneOverNm; // time past periapse at the start
                }

                double tp = tp0 + tStar; // time past periapse at the end
                double tpHat = Abs(tp);
                double t1 = TAU * oneOverNm; // period
                double n = Floor(tpHat / t1); // whole revolutions
                tpHat -= n * t1;
                double m = tpHat / oneOverNm; // |M|, Eq. (27)

                bool wrapped = m > PI;
                if (wrapped) m = TAU - m; // force -pi < M <= pi

                double ef = EccentricAnomaly(m, e);
                if (wrapped) ef = TAU - ef;
                ef = Sign(tp) * (ef + TAU * n);
                xStar = aS * (ef - e0); // Eq. (28)
            }

            // Can occur when far from periapse and T* ~ 0.
            if (Sign(tStar) != Sign(xStar))
                xStar = Sign(tStar) * EPS;

            return xStar;
        }

        private const double E_BIG = 25.0;
        private const double H_SMALL = 2.0e-8;
        private const double H_BOT = 1.25;
        private const double H_MID = 2.35;
        private const double H_TOP = 3.25;
        private const double H_BIG = 4.0;

        private static readonly double _sinhHBig = Sinh(H_BIG);
        private static readonly double _sinhHSmall = Sinh(H_SMALL);
        private static readonly double _sinhHBot = Sinh(H_BOT);
        private static readonly double _sinhHTop = Sinh(H_TOP);
        private static readonly double _sinhHMid = Sinh(H_MID);
        private static readonly double _coshHMid = Cosh(H_MID);

        /// <summary>
        ///     Algorithm 2. Initial guess for the hyperbolic anomaly H solving M = e sinh H - H, Eq. (27).
        /// </summary>
        private static double HyperbolicAnomaly(double m, double e)
        {
            // sinh(H) ~ H for small H
            if (e * _sinhHSmall - H_SMALL - m > 0.0)
                return m / (e - 1.0);
            // exponential form of sinh with exp(-H) ~ 0 and H ~ 0 for big H
            if (e * _sinhHBig - H_BIG - m < 0.0)
                return Log(2.0 * m / e);
            // |H| << sinh|H| for large H
            if (e * _sinhHTop - H_TOP - m < 0.0 || e > E_BIG)
                return Asinh(m / e);
            // analytic parabola solution
            if (e * _sinhHBot - H_BOT - m > 0.0)
                return NearParabola(m, e);

            // First-order Taylor series of H(M, e) about H_mid.
            double mMid = e * _sinhHMid - H_MID;
            return H_MID + (m - mMid) / (e * _coshHMid - 1.0);
        }

        private const double E_TOP_STAR = 2.2;
        private const double E_TOP = 1.6;
        private const double E_MID_STAR = 1.02;
        private const double E_MID = 0.77;
        private const double E_BOT_STAR = 0.54;
        private const double E_BOT = 0.42;
        private const double EL = 0.55; // e_L : upper eccentricity for the Lagrange series
        private const double M_TOP = 3.07;

        private static readonly double _sinETop = Sin(E_TOP);
        private static readonly double _sinEMid = Sin(E_MID);
        private static readonly double _sinEBot = Sin(E_BOT);

        private static readonly double _sinETopStar = Sin(E_TOP_STAR);
        private static readonly double _cosETopStar = Cos(E_TOP_STAR);
        private static readonly double _sinEMidStar = Sin(E_MID_STAR);
        private static readonly double _cosEMidStar = Cos(E_MID_STAR);
        private static readonly double _sinEBotStar = Sin(E_BOT_STAR);
        private static readonly double _cosEBotStar = Cos(E_BOT_STAR);

        /// <summary>
        ///     Algorithm 3. Initial guess for the eccentric anomaly E solving M = E - e sin E, Eq. (27).
        ///     Assumes M &gt;= 0 (and M &lt;= pi as called from Alg. 1) and 0 &lt;= e &lt; 1 on entry. Cases 1 .. 6.
        /// </summary>
        private static double EccentricAnomaly(double m, double e)
        {
            // Fifth-order Lagrange series, Eq. (29).
            if (e < EL)
                return LagrangeSeries(m, e);

            // E -> M as M -> pi
            if (m > M_TOP)
                return m;

            // Eq. (31) about E* = E_top*
            if (E_TOP - e * _sinETop - m < 0.0)
                return InvertedTaylor(m, e, E_TOP_STAR, _sinETopStar, _cosETopStar);

            // Eq. (31) about E* = E_mid*
            if (E_MID - e * _sinEMid - m < 0.0)
                return InvertedTaylor(m, e, E_MID_STAR, _sinEMidStar, _cosEMidStar);

            // Eq. (31) about E* = E_bot*
            if (E_BOT - e * _sinEBot - m < 0.0)
                return InvertedTaylor(m, e, E_BOT_STAR, _sinEBotStar, _cosEBotStar);

            // analytic parabola solution
            return NearParabola(m, e);
        }

        private static readonly double _sqrtOneEigth = Sqrt(1.0 / 8.0);
        private static readonly double _sqrtTwo = Sqrt(2.0);

        /// <summary>
        ///     Algorithm 4. Initial guess for E (ellipse) or H (hyperbola) near the parabola, via the
        ///     analytic (Cardano) solution of Barker's equation.
        /// </summary>
        private static double NearParabola(double m, double e)
        {
            const double EPS_E = 10 * EPS; // eps_e : avoids the exact e = 1 singularity

            double t1 = Max(EPS_E, Sqrt(Abs(e - 1.0))); // avoid the exact e = 1 singularity
            double mP = m * _sqrtOneEigth / (t1 * t1 * t1); // parabolic mean anomaly, Eq. (34)

            // Barker's equation by the classical Cardano algorithm: given M_P, compute P = tan(nu/2).
            double q = 2.0 * mP;
            double xi = (3.0 * q + Sqrt(9.0 * q * q + 4.0)) / 2.0;
            double xi3 = Cbrt(xi);
            double pAnomaly = xi3 - 1.0 / xi3;

            return t1 * _sqrtTwo * pAnomaly; // Eq. (33)
        }

        /// <summary>Eq. (29): fifth-order Lagrange series for E(M, e), evaluated in Horner form on e.</summary>
        private static double LagrangeSeries(double m, double e)
        {
            const double FIVE_THIRDS = 5.0 / 3.0;
            const double ELEVEN_THIRDS = 11.0 / 3.0;
            const double THIRTEEN_TWENTYFOURTHS = 13.0 / 24.0;

            double s = Sin(m);
            double c = Cos(m);
            double s2 = s * s;
            double s3 = s2 * s;
            double c2 = c * c;

            double k5 = s * c2 * c2 - ELEVEN_THIRDS * s3 * c2 + THIRTEEN_TWENTYFOURTHS * s3 * s2;
            double k4 = s * c2 * c - FIVE_THIRDS * s3 * c;
            double k3 = s * c2 - 0.5 * s3;
            double k2 = s * c;
            double k1 = s;

            return m + e * (k1 + e * (k2 + e * (k3 + e * (k4 + e * k5))));
        }

        /// <summary>
        ///     Eq. (31): inversion of the second-order Taylor series of Kepler's equation, Eq. (30),
        ///     expanded about the reference eccentric anomaly <paramref name="eStar" />, with
        ///     <paramref name="sinEStar" /> = sin(E*) and <paramref name="cosEStar" /> = cos(E*) precomputed.
        /// </summary>
        private static double InvertedTaylor(double m, double e, double eStar, double sinEStar, double cosEStar)
        {
            double c0 = eStar - e * sinEStar - m;
            double c1 = 1.0 - e * cosEStar;
            double c2 = e * sinEStar / 2.0;

            double disc = Max(0.0, c1 * c1 - 4.0 * c2 * c0);
            return eStar + (-c1 + Sqrt(disc)) / (2.0 * c2);
        }
    }
}
