/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Runtime.CompilerServices;
using JetBrains.Annotations;
using MechJebLib.Rootfinding;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

// ReSharper disable InconsistentNaming
namespace MechJebLib.Functions
{
    /// <summary>
    ///     Conversions between the true anomaly (nu), the mean anomaly (M), and the eccentric (E, ecc &lt; 1), parabolic (D, ecc = 1)
    ///     and hyperbolic (F, ecc &gt; 1) anomalies.  All are 0 at periapsis.  NuFromE, NuFromD, NuFromF and EFromNu return an angle
    ///     between -π and π.
    /// </summary>
    public static class Angles
    {
        [UsedImplicitly]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double KeplerEquation(double E, double M, double ecc)
        {
            CheckDebug.Finite(E);
            CheckDebug.Finite(M);
            CheckDebug.NonNegativeFinite(ecc);

            return MFromE(E, ecc) - M;
        }

        [UsedImplicitly]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double KeplerEquationPrime(double E, double M, double ecc)
        {
            CheckDebug.Finite(E);
            CheckDebug.Finite(M);
            CheckDebug.NonNegativeFinite(ecc);

            // 1 - ecc cos E, without the cancellation where both are close to 1
            double s = Sin(0.5 * E);
            return 1 - ecc + 2 * ecc * s * s;
        }

        [UsedImplicitly]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double KeplerEquationHyper(double F, double M, double ecc)
        {
            CheckDebug.Finite(F);
            CheckDebug.Finite(M);
            CheckDebug.NonNegativeFinite(ecc);

            return MFromF(F, ecc) - M;
        }

        [UsedImplicitly]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double KeplerEquationPrimeHyper(double F, double M, double ecc)
        {
            CheckDebug.Finite(F);
            CheckDebug.Finite(M);
            CheckDebug.NonNegativeFinite(ecc);

            // ecc cosh F - 1, without the cancellation where both are close to 1
            double s = Sinh(0.5 * F);
            return ecc - 1 + 2 * ecc * s * s;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double NuFromD(double D)
        {
            CheckDebug.Finite(D);

            return 2.0 * Atan(D);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double DFromNu(double nu)
        {
            CheckDebug.Finite(nu);

            return Tan(nu / 2.0);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double EFromNu(double nu, double ecc)
        {
            CheckDebug.Finite(nu);
            CheckDebug.NonNegativeFinite(ecc);

            return 2 * Atan(Sqrt((1 - ecc) / (1 + ecc)) * Tan(nu / 2));
        }

        /// <summary>
        ///     Hyperbolic anomaly from the true anomaly, NaN for a true anomaly past the asymptote.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double FFromNu(double nu, double ecc)
        {
            CheckDebug.Finite(nu);
            CheckDebug.NonNegativeFinite(ecc);

            return 2 * Atanh(Sqrt((ecc - 1) / (ecc + 1)) * Tan(nu / 2));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double NuFromE(double E, double ecc)
        {
            CheckDebug.Finite(E);
            CheckDebug.NonNegativeFinite(ecc);

            return 2 * Atan(Sqrt((1 + ecc) / (1 - ecc)) * Tan(E / 2));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double NuFromF(double F, double ecc)
        {
            CheckDebug.Finite(F);
            CheckDebug.NonNegativeFinite(ecc);

            return 2 * Atan(Sqrt((ecc + 1) / (ecc - 1)) * Tanh(F / 2));
        }

        /// <summary>
        ///     Solves Kepler's equation M = E - ecc sin E.  E is in the same revolution as M, so between -π and π if M is.
        /// </summary>
        public static double EFromM(double M, double ecc)
        {
            CheckDebug.Finite(M);
            CheckDebug.NonNegativeFinite(ecc);
            CheckDebug.True(ecc < 1);

            // E - M is odd and repeats every revolution, which leaves an M between 0 and π, and E is then too.  The rounding of
            // revs can leave M an ulp more than π.
            double revs = TAU * Round(M / TAU);
            double m = Min(Abs(M - revs), PI);

            // The equation is convex between 0 and π, so from a guess that is too high Newton only comes down to the root: it
            // can't cycle or land where the derivative is flat.  These are all too high: sin E is at most 1 and at most E, and
            // E - sin E is at least E³/π².  The last one is what is close when ecc is close to 1 and m is small.
            double guess = Min(Min(m + ecc, m / (1 - ecc)), Pow(PI * PI * m, 1.0 / 3.0));

            double E = Newton.Solve((x, _) => KeplerEquation(x, m, ecc), (x, _) => KeplerEquationPrime(x, m, ecc), 0, PI, null,
                tol: EPS2 * guess, guess: guess);

            return M < revs ? revs - E : revs + E;
        }

        /// <summary>
        ///     Solves Kepler's equation for a hyperbola, M = ecc sinh F - F.
        /// </summary>
        public static double FFromM(double M, double ecc)
        {
            CheckDebug.Finite(M);
            CheckDebug.NonNegativeFinite(ecc);
            CheckDebug.True(ecc > 1);

            double m = Abs(M);

            // Convex for F > 0, so again Newton comes down from a guess that is too high: sinh F is at least F, and sinh F - F is
            // at least F³/6.  As ecc sinh F = m + F, a high F on the right gives a closer one, still too high, on the left.
            double guess = Min(Asinh(m / (ecc - 1)), Pow(6 * m, 1.0 / 3.0));
            guess = Asinh((m + guess) / ecc);

            // one more than the guess, which roundoff can put on the wrong side of the root
            double F = Newton.Solve((x, _) => KeplerEquationHyper(x, m, ecc), (x, _) => KeplerEquationPrimeHyper(x, m, ecc), 0, guess + 1,
                null, tol: EPS2 * guess, guess: guess);

            return M < 0 ? -F : F;
        }

        /// <summary>
        ///     Solves Barker's equation M = D + D³/3.
        /// </summary>
        public static double DFromM(double M)
        {
            CheckDebug.Finite(M);

            double B = 3.0 * M / 2.0;
            // the sign of B turns A into 1/A, which gives the same D, but cancels for a negative B
            double A = Pow(Abs(B) + Sqrt(1.0 + Pow(B, 2)), 2.0 / 3.0);
            return 2.0 * A * B / (1.0 + A + Pow(A, 2));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double MFromE(double E, double ecc)
        {
            CheckDebug.Finite(E);
            CheckDebug.NonNegativeFinite(ecc);

            // close to periapsis on an orbit close to a parabola the terms cancel to all but the last few digits, or none
            return Abs(E) > 1 ? E - ecc * Sin(E) : (1 - ecc) * E + ecc * XMinusSin(E);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double MFromF(double F, double ecc)
        {
            CheckDebug.Finite(F);
            CheckDebug.NonNegativeFinite(ecc);

            return Abs(F) > 1 ? ecc * Sinh(F) - F : (ecc - 1) * F + ecc * SinhMinusX(F);
        }

        // x - sin(x) for x between -1 and 1, from its Taylor series: x³/3! - x⁵/5! + ... + x¹⁷/17!
        private static double XMinusSin(double x)
        {
            double y = x * x;
            return x * y / 6 * (1 - y / 20 * (1 - y / 42 * (1 - y / 72 * (1 - y / 110 * (1 - y / 156 * (1 - y / 210 * (1 - y / 272)))))));
        }

        // sinh(x) - x for x between -1 and 1, the same series with only plus signs
        private static double SinhMinusX(double x)
        {
            double y = x * x;
            return x * y / 6 * (1 + y / 20 * (1 + y / 42 * (1 + y / 72 * (1 + y / 110 * (1 + y / 156 * (1 + y / 210 * (1 + y / 272)))))));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double MFromD(double D)
        {
            CheckDebug.Finite(D);

            return D + Pow(D, 3) / 3.0;
        }

        /// <summary>
        ///     Mean anomaly from the true anomaly, on any conic: between -π and π for an ellipse.  Past the asymptote of a hyperbola
        ///     there is none.
        /// </summary>
        public static double MFromNu(double nu, double ecc)
        {
            CheckDebug.Finite(nu);
            CheckDebug.NonNegativeFinite(ecc);

            if (ecc < 1)
                return MFromE(EFromNu(nu, ecc), ecc);

            if (ecc > 1)
                return MFromF(FFromNu(nu, ecc), ecc);

            return MFromD(DFromNu(nu));
        }
    }
}
