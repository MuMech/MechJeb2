/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

// ReSharper disable CompareOfFloatsByEqualityOperator
namespace MechJebLib.Rootfinding
{
    using RootFunc = Func<double, object?, double>;

    public static class Newton
    {
        /// <summary>
        ///     Newton's method search with fallback to Bisection.
        /// </summary>
        /// <param name="f">1 dimensional function</param>
        /// <param name="df">function derivative</param>
        /// <param name="a">minimum bounds</param>
        /// <param name="b">maximum bounds</param>
        /// <param name="o">state object to pass to function</param>
        /// <param name="maxiter">maximum iterations</param>
        /// <param name="tol">tolerance</param>
        /// <param name="guess">where to start, clamped to the bounds, or halfway between them if there is none</param>
        /// <returns>value for which the function evaluates to zero</returns>
        /// <exception cref="ArgumentException">guess does not bracket the root</exception>
        public static double Solve(RootFunc f, RootFunc df, double a, double b, object? o, int maxiter = 100, double tol = EPS,
            double? guess = null)
        {
            CheckDebug.Finite(a);
            CheckDebug.Finite(b);
            CheckDebug.NonNegative(tol);

            double fa = f(a, o);
            double fb = f(b, o);

            if (fa == 0)
                return a;

            if (fb == 0)
                return b;

            // signs, not a product: the product of two tiny values underflows to 0
            if ((fa > 0) == (fb > 0))
                throw new ArgumentException("Newton's rootfinding method: guess does not bracket the root");

            double c = guess.HasValue ? Clamp(guess.Value, Min(a, b), Max(a, b)) : 0.5 * (a + b);

            if (fa > 0)
                (a, b) = (b, a);

            double dxold = Abs(b - a);
            double dx = dxold;
            for (int i = 0; i < maxiter; i++)
            {
                double fc = f(c, o);

                // an exact root: at a multiple root the derivative is zero too, and the newton step would be 0/0
                if (fc == 0)
                    return c;

                if (fc < 0.0)
                    a = c;
                else
                    b = c;

                double dfc = df(c, o);

                if (((c - b) * dfc - fc) * ((c - a) * dfc - fc) > 0.0 // jumping out of range
                    || Abs(2.0 * fc) > Abs(dxold * dfc)) // not making enough progress
                {
                    // bisection
                    dxold = dx;
                    dx = 0.5 * (b - a);
                    c = a + dx;
                    // the bounds are neighbouring doubles, and halfway between them rounds to either one
                    if (c == a || c == b)
                        return c;
                }
                else
                {
                    // newton
                    dxold = dx;
                    dx = fc / dfc;
                    double oldc = c;
                    c -= dx;
                    if (oldc == c)
                        return c;
                }

                if (Abs(dx) < tol)
                    return c;
            }

            throw new InvalidOperationException("Newton's method: maximum iterations exceeded");
        }
    }
}
