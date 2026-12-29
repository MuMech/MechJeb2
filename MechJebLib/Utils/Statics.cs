/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Utils
{
    /// <summary>
    ///     Static class for helpers which are common enough that they're used as syntactic sugar.
    /// </summary>
    public static class Statics
    {
        public const double TAU = 2 * PI;

        /// <summary>
        ///     Normal machine epsilon.  The Double.Epsilon in C# is one ULP above zero, not one.
        /// </summary>
        public const double EPS = 2.2204460492503131e-16;

        /// <summary>
        ///     Square root of machine epsilon.
        /// </summary>
        public const double SQRT_EPS = 1.4901161193847656e-08;

        /// <summary>
        ///     Machine epsilon squared.
        /// </summary>
        public const double EPS_SQ = EPS * EPS;

        /// <summary>
        ///     Twice machine epsilon.
        /// </summary>
        public const double EPS2 = EPS * 2;

        /// <summary>
        ///     The natural log of 2.
        /// </summary>
        public const double LN2 = 0.69314718055994530941723212146;

        /// <summary>
        ///     The square root of 2.
        /// </summary>
        public const double SQRT2 = 1.4142135623730951;

        /// <summary>
        ///     Value of the standard gravity constant in m/s.
        /// </summary>
        public const float G0 = 9.80665f;

        public const double DEG2RAD = PI / 180.0;
        public const double RAD2DEG = 180.0 / PI;

        private static readonly string[] _posPrefix = { " ", "k", "M", "G", "T", "P", "E", "Z", "Y", "R", "Q" };
        private static readonly string[] _negPrefix = { " ", "m", "μ", "n", "p", "f", "a", "z", "y", "r", "q" };

        /// <summary>
        ///     Clamp first value between min and max by truncating.
        /// </summary>
        /// <param name="x">Value to clamp</param>
        /// <param name="min">Min value</param>
        /// <param name="max">Max value</param>
        /// <returns>Clamped value</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Clamp(double x, double min, double max) => x < min ? min : x > max ? max : x;

        /// <summary>
        ///     Clamp first value between min and max by truncating.
        /// </summary>
        /// <param name="x">Value to clamp</param>
        /// <param name="min">Min value</param>
        /// <param name="max">Max value</param>
        /// <returns>Clamped value</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Clamp(int x, int min, int max) => x < min ? min : x > max ? max : x;

        /// <summary>
        ///     Clamps the value between 0 and 1.
        /// </summary>
        /// <param name="x">Value to clamp</param>
        /// <returns>Clamped value</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Clamp01(double x) => Clamp(x, 0, 1);

        /// <summary>
        ///     Convert Degrees to Radians.
        /// </summary>
        /// <param name="deg">degrees</param>
        /// <returns>radians</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Deg2Rad(double deg) => deg * DEG2RAD;

        /// <summary>
        ///     Linear interpolation.
        /// </summary>
        /// <param name="a">starting value</param>
        /// <param name="b">ending value</param>
        /// <param name="t">fraction between start and end</param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Lerp(double a, double b, double t) => a + (b - a) * Clamp01(t);

        /// <summary>
        ///     Convert Radians to Degrees.
        /// </summary>
        /// <param name="rad">Radians</param>
        /// <returns>Degrees</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Rad2Deg(double rad) => rad * RAD2DEG;

        /// <summary>
        ///     Safe inverse cosine that clamps its input.
        /// </summary>
        /// <param name="x">Cosine value</param>
        /// <returns>Radians</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double SafeAcos(double x) => !IsFinite(x) ? double.NaN : Acos(Clamp(x, -1.0, 1.0));

        /// <summary>
        ///     Safe inverse sine that clamps its input.
        /// </summary>
        /// <param name="x">Sine value</param>
        /// <returns>Radians</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double SafeAsin(double x) => !IsFinite(x) ? double.NaN : Asin(Clamp(x, -1.0, 1.0));

        /// <summary>
        ///     The natural logarithm of one plus the input.
        /// </summary>
        /// <param name="x"></param>
        /// <returns></returns>
        public static double Log1P(double x)
        {
            double y = 1 + x;
            double z = y - 1;
            return Log(y) - (z - x) / y;
        }

        /// <summary>
        ///     Inverse hyperbolic cosine function.
        /// </summary>
        /// <param name="x"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Acosh(double x)
        {
            if (x > 1.0 / SQRT_EPS)
                return Log(x) + LN2;

            if (x > 2)
                return Log(2 * x - 1 / (Sqrt(x * x - 1) + x));

            if (x > 1)
            {
                double t = x - 1;
                return Log1P(t + Sqrt(2 * t + t * t));
            }

            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (x == 1)
                return 0;

            return double.NaN;
        }

        /// <summary>
        ///     Inverse hyperbolic sine function.
        /// </summary>
        /// <param name="x"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Asinh(double x)
        {
            double a = Abs(x);
            double s = x < 0 ? -1 : 1;

            if (a > 1 / SQRT_EPS)
                return s * (Log(a) + LN2);

            if (a > 2)
                return s * Log(2 * a + 1 / (a + Sqrt(a * a + 1)));

            if (a > SQRT_EPS)
            {
                double a2 = a * a;
                return s * Log1P(a + a2 / (1 + Sqrt(1 + a2)));
            }

            return x;
        }

        /// <summary>
        ///     Inverse hyperbolic tangent function.
        /// </summary>
        /// <param name="x"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Atanh(double x)
        {
            double a = Abs(x);
            double s = x < 0 ? -1 : 1;

            if (a > 1)
                return double.NaN;

            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (a == 1)
                return x < 0 ? double.NegativeInfinity : double.PositiveInfinity;

            if (a >= 0.5)
                return s * 0.5 * Log1P(2 * a / (1 - a));

            if (a > EPS)
                return s * 0.5 * Log1P(2 * a + 2 * a * a / (1 - a));

            return x;
        }

        /*
         * Cbrt() is the simplified version in Go's math package (Copyright 2009 The Go Authors, BSD-3-Clause) of FreeBSD's
         * lib/msun/src/s_cbrt.c, which came with this notice:
         *
         * Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
         *
         * Developed at SunPro, a Sun Microsystems, Inc. business.
         * Permission to use, copy, modify, and distribute this
         * software is freely granted, provided that this notice
         * is preserved.
         */

        /// <summary>
        ///     Cube root, to within 0.667 ulps.  There is no Math.Cbrt() in the .NET Framework.
        /// </summary>
        /// <param name="x"></param>
        /// <returns></returns>
        public static double Cbrt(double x)
        {
            const ulong B1 = 715094163UL << 32; // (682-0.03306235651)*2**20
            const ulong B2 = 696219795UL << 32; // (664-0.03306235651)*2**20

            const double C = 5.42857142857142815906e-01; //  19/35
            const double D = -7.05306122448979611050e-01; // -864/1225
            const double E = 1.41428571428571436819e+00; //  99/70
            const double F = 1.60714285714285720630e+00; //  45/28
            const double G = 3.57142857142857150787e-01; //  5/14

            const double SMALLEST_NORMAL = 2.22507385850720138309e-308; // 2**-1022

            if (x == 0 || !IsFinite(x))
                return x;

            double a = Abs(x);

            // to 5 bits
            double t = FromBits(ToBits(a) / 3 + B1);
            if (a < SMALLEST_NORMAL)
                t = FromBits(ToBits(18014398509481984.0 * a) / 3 + B2); // 2**54 * a

            // to 23 bits
            double r = t * t / a;
            double s = C + r * t;
            t *= G + F / (s + E + D / s);

            // chopped to 22 bits, and larger than the cube root
            t = FromBits((ToBits(t) & (0xFFFFFFFFCUL << 28)) + (1UL << 30));

            // one Newton iteration to 53 bits
            s = t * t;
            r = a / s;
            r = (r - t) / (t + t + r);
            t += t * r;

            return x < 0 ? -t : t;

            static ulong ToBits(double v) => unchecked((ulong)BitConverter.DoubleToInt64Bits(v));

            static double FromBits(ulong b) => BitConverter.Int64BitsToDouble(unchecked((long)b));
        }

        /// <summary>
        ///     Raise floating point number to an integral power using exponentiation by squaring.
        /// </summary>
        /// <param name="x">base</param>
        /// <param name="n">integral exponent</param>
        /// <returns>x raised to n</returns>
        public static double Powi(double x, int n)
        {
            if (n < 0)
            {
                x = 1 / x;
                n = -n;
            }

            if (n == 0)
                return 1;
            double y = 1;
            while (n > 1)
            {
                if (n % 2 == 0)
                {
                    x *= x;
                    n /= 2;
                }
                else
                {
                    y *= x;
                    x *= x;
                    n = (n - 1) / 2;
                }
            }

            return x * y;
        }

        /// <summary>
        ///     Returns the equivalent value in radians between 0 and 2*pi.
        /// </summary>
        /// <param name="x">Radians</param>
        /// <returns>Radians</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Clamp2Pi(double x)
        {
            x %= TAU;
            x = x < 0 ? x + TAU : x;
            return x >= TAU ? 0 : x;
        }

        /// <summary>
        ///     Returns the equivalent value in degrees between 0 and 360.
        /// </summary>
        /// <param name="x">Degrees</param>
        /// <returns>Degrees</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Clamp360(double x)
        {
            x %= 360;
            x = x < 0 ? x + 360 : x;
            return x >= 360 ? 0 : x;
        }

        /// <summary>
        ///     Returns the equivalent value in radians between -pi and pi.
        /// </summary>
        /// <param name="x">Radians</param>
        /// <returns>Radians</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double ClampPi(double x)
        {
            x = Clamp2Pi(x);
            return x > PI ? x - TAU : x;
        }

        /// <summary>
        ///     Returns the equivalent value in degrees between -180 and 180.
        /// </summary>
        /// <param name="x">Degrees</param>
        /// <returns>Degrees</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Clamp180(double x)
        {
            x = Clamp360(x);
            return x > 180 ? x - 360 : x;
        }

        /// <summary>
        ///     Helper to check if a value is finite (not NaN or Ininity).
        /// </summary>
        /// <param name="x">Value</param>
        /// <returns>True if the value is finite</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);

        /// <summary>
        ///     Helper to check if a vector is finite in all its compoenents (not NaN or Ininity).
        /// </summary>
        /// <param name="v">Vector</param>
        /// <returns>True if all the components are finite</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(V3 v) => IsFinite(v[0]) && IsFinite(v[1]) && IsFinite(v[2]);

        /// <summary>
        ///     Helper to check if a vector is finite in all its components (not NaN or Infinity).
        /// </summary>
        /// <param name="v">Vector</param>
        /// <returns>True if all the components are finite</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(V2 v) => IsFinite(v[0]) && IsFinite(v[1]);

        /// <summary>
        ///     Helper to check if a vector is finite in all its components (not NaN or Infinity).
        /// </summary>
        /// <param name="v">Vector</param>
        /// <returns>True if all the components are finite</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(V4 v) => IsFinite(v[0]) && IsFinite(v[1]) && IsFinite(v[2]) && IsFinite(v[3]);

        /*
        /// <summary>
        ///     Helper to check if a vector is finite in all its compoenents (not NaN or Ininity).
        /// </summary>
        /// <param name="v">Vector</param>
        /// <returns>True if all the components are finite</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFinite(Vector3d v)
        {
            return IsFinite(v[0]) && IsFinite(v[1]) && IsFinite(v[2]);
        }
        */

        /// <summary>
        ///     Helper to check if a number is within a range.  The first bound does not need to
        ///     be lower than the second bound.
        /// </summary>
        /// <param name="x">Number to check</param>
        /// <param name="a">First Bound</param>
        /// <param name="b">Second Bound</param>
        /// <returns>True if the number is between the bounds</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsWithin(this double x, double a, double b)
        {
            if (a < b)
                return a <= x && x <= b;

            return b <= x && x <= a;
        }

        /// <summary>
        ///     This is like KSPs Mathfx.Approx().
        /// </summary>
        /// <param name="val"></param>
        /// <param name="about"></param>
        /// <param name="range"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Approx(double val, double about, double range) => val > about - range && val < about + range;


        /// <summary>
        ///     Compares two double values with relative and absolute tolerance.
        /// </summary>
        /// <param name="num">first value</param>
        /// <param name="reference">reference value</param>
        /// <param name="rtol">relative tolerance (e.g. 1e-15)</param>
        /// <param name="atol">absolute tolerance (e.g. 1e-15)</param>
        /// <param name="equalNan">if set, treats two NaN values as equal</param>
        /// <returns>true if the values are nearly the same</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool NearlyEqual(double num, double reference, double rtol, double atol, bool equalNan = false)
        {
            if (num.Equals(reference))
                return true;

            if (equalNan && double.IsNaN(num) && double.IsNaN(reference))
                return true;

            if (!IsFinite(num) || !IsFinite(reference))
                return false;

            // see scipy.isclose() - symmetric in arguments
            return Abs(num - reference) <= atol + rtol * Max(Abs(num), Abs(reference));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool NearlyEqual(double num, double reference, double tol = EPS) => NearlyEqual(num, reference, tol, tol);

        /// <summary>
        ///     Compares two V3 values with a relative tolerance.
        /// </summary>
        /// <param name="a">first vector</param>
        /// <param name="b">second vector</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(V3 a, V3 b, double epsilon = EPS)
        {
            if (a.Equals(b))
                return true;

            var diff = V3.Abs(a - b);

            double epsilon2 = Max(a.magnitude, b.magnitude) * epsilon;

            // if we have negative or nan values, then if we weren't Equals above, we're different
            if (!IsFinite(epsilon2))
                return false;

            for (int i = 0; i < 3; i++)
            {
                if ((a[i] == 0 || b[i] == 0) && diff[i] > epsilon)
                    return false;
                if (diff[i] > epsilon2)
                    return false;
            }

            return true;
        }

        /// <summary>
        ///     Compares two V2 values with a relative tolerance.
        /// </summary>
        /// <param name="a">first vector</param>
        /// <param name="b">second vector</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(V2 a, V2 b, double epsilon = EPS)
        {
            if (a.Equals(b))
                return true;

            var diff = V2.Abs(a - b);

            double epsilon2 = Max(a.magnitude, b.magnitude) * epsilon;

            // if we have negative or nan values, then if we weren't Equals above, we're different
            if (!IsFinite(epsilon2))
                return false;

            for (int i = 0; i < 2; i++)
            {
                if ((a[i] == 0 || b[i] == 0) && diff[i] > epsilon)
                    return false;
                if (diff[i] > epsilon2)
                    return false;
            }

            return true;
        }

        /// <summary>
        ///     Compares two V4 values with a relative tolerance.
        /// </summary>
        /// <param name="a">first vector</param>
        /// <param name="b">second vector</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(V4 a, V4 b, double epsilon = EPS)
        {
            if (a.Equals(b))
                return true;

            var diff = V4.Abs(a - b);

            double epsilon2 = Max(a.magnitude, b.magnitude) * epsilon;

            // if we have negative or nan values, then if we weren't Equals above, we're different
            if (!IsFinite(epsilon2))
                return false;

            for (int i = 0; i < 4; i++)
            {
                if ((a[i] == 0 || b[i] == 0) && diff[i] > epsilon)
                    return false;
                if (diff[i] > epsilon2)
                    return false;
            }

            return true;
        }

        /// <summary>
        ///     Compares two M2 matrices with a relative tolerance.
        /// </summary>
        /// <param name="a">first matrix</param>
        /// <param name="b">second matrix</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(M2 a, M2 b, double epsilon = EPS)
        {
            if (a.Equals(b))
                return true;

            double epsilon2 = Max(a.max_magnitude, b.max_magnitude) * epsilon;

            // if we have nan or infinite values, then if we weren't Equals above, we're different
            if (!IsFinite(epsilon2))
                return false;

            for (int i = 0; i < 4; i++)
            {
                if ((a[i] == 0 || b[i] == 0) && Abs(a[i] - b[i]) > epsilon)
                    return false;

                if (Abs(a[i] - b[i]) > epsilon2)
                    return false;
            }

            return true;
        }

        /// <summary>
        ///     Compares two M3 matrices with a relative tolerance.
        /// </summary>
        /// <param name="a">first vector</param>
        /// <param name="b">second vector</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(M3 a, M3 b, double epsilon = EPS)
        {
            if (a.Equals(b))
                return true;

            double epsilon2 = Max(a.max_magnitude, b.max_magnitude) * epsilon;

            // if we have nan or infinite values, then if we weren't Equals above, we're different
            if (!IsFinite(epsilon2))
                return false;

            for (int i = 0; i < 9; i++)
            {
                if ((a[i] == 0 || b[i] == 0) && Abs(a[i] - b[i]) > epsilon)
                    return false;

                if (Abs(a[i] - b[i]) > epsilon2)
                    return false;
            }

            return true;
        }

        /// <summary>
        ///     Compares two M4 matrices with a relative tolerance.
        /// </summary>
        /// <param name="a">first matrix</param>
        /// <param name="b">second matrix</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(M4 a, M4 b, double epsilon = EPS)
        {
            if (a.Equals(b))
                return true;

            double epsilon2 = Max(a.max_magnitude, b.max_magnitude) * epsilon;

            // if we have nan or infinite values, then if we weren't Equals above, we're different
            if (!IsFinite(epsilon2))
                return false;

            for (int i = 0; i < 16; i++)
            {
                if ((a[i] == 0 || b[i] == 0) && Abs(a[i] - b[i]) > epsilon)
                    return false;

                if (Abs(a[i] - b[i]) > epsilon2)
                    return false;
            }

            return true;
        }

        /// <summary>
        ///     Compares two Q3 quaternions with a relative tolerance.
        /// </summary>
        /// <param name="a">first quaternion</param>
        /// <param name="b">second quaternion</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(Q3 a, Q3 b, double epsilon = EPS)
        {
            if (a.Equals(b))
                return true;

            double epsilon2 = Max(Max(Max(Abs(a.x), Abs(a.y)), Max(Abs(a.z), Abs(a.w))),
                Max(Max(Abs(b.x), Abs(b.y)), Max(Abs(b.z), Abs(b.w)))) * epsilon;

            // if we have nan or infinite values, then if we weren't Equals above, we're different
            if (!IsFinite(epsilon2))
                return false;

            if ((a.x == 0 || b.x == 0) && Abs(a.x - b.x) > epsilon)
                return false;
            if ((a.y == 0 || b.y == 0) && Abs(a.y - b.y) > epsilon)
                return false;
            if ((a.z == 0 || b.z == 0) && Abs(a.z - b.z) > epsilon)
                return false;
            if ((a.w == 0 || b.w == 0) && Abs(a.w - b.w) > epsilon)
                return false;

            if (Abs(a.x - b.x) > epsilon2)
                return false;
            if (Abs(a.y - b.y) > epsilon2)
                return false;
            if (Abs(a.z - b.z) > epsilon2)
                return false;
            if (Abs(a.w - b.w) > epsilon2)
                return false;

            return true;
        }

        //  Returns the next float after x in the direction of y.
        public static double NextAfter(double x, double y)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return x + y;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (x == y) return y;

            DoubleLongUnion u;
            u.i = 0;
            u.d = x;

            if (x == 0)
            {
                u.i = 1;
                return y > 0 ? u.d : -u.d;
            }

            if (x > 0 == y > x)
                u.i++;
            else
                u.i--;
            return u.d;
        }

        /// <summary>
        ///     Debugging helper for printing double arrays to logs
        /// </summary>
        /// <param name="array">Array of doubles</param>
        /// <returns>String format</returns>
        public static string DoubleArrayString(IList<double> array)
        {
            var sb = new StringBuilder();

            sb.Append("[");
            int last = array.Count - 1;

            for (int i = 0; i <= last; i++)
            {
                sb.Append(array[i].ToString(CultureInfo.CurrentCulture));
                if (i < last)
                    sb.Append(",");
            }

            sb.Append("]");


            return sb.ToString();
        }

        public static bool DoubleArraySparsity(StringBuilder sb, int row, IList<double> user, IList<double> numerical, bool[] boxConstrained, double tol)
        {
            sb.Append($"{row:0000}: ");
            int last = user.Count - 1;

            bool failed = false;

            for (int i = 0; i <= last; i++)
            {
                if (numerical[i] == 0 && boxConstrained[i])
                    sb.Append("✔️"); // box constrained
                else if (numerical[i] == 0 && user[i] == 0)
                    sb.Append("⚫"); // zero in both
                else if (NearlyEqual(user[i], numerical[i], tol, tol))
                    sb.Append("✅"); // agrees
                else if (user[i] == 0)
                {
                    sb.Append("❗"); // not done yet
                    failed = true;
                }
                else
                {
                    sb.Append("❌"); // mistake
                    failed = true;
                }
            }

            sb.Append("\n");

            return failed;
        }

        public static string DoubleMatrixString(double[,] matrix)
        {
            var sb = new StringBuilder();

            for (int i = 0; i <= matrix.GetUpperBound(0); i++)
                sb.AppendLine(DoubleArrayString(GetRow(matrix, i)));

            return sb.ToString();
        }

        public static string DoubleMatrixSparsityCheck(double[,] user, double[,] numerical, Dictionary<int, string>? ascentProblemConstraintNames, bool[] boxConstrained, double tol)
        {
            var sb = new StringBuilder();

            var failedConstraints = new List<int>();

            for (int i = 0; i <= user.GetUpperBound(0); i++)
            {
                if (DoubleArraySparsity(sb, i, GetRow(user, i), GetRow(numerical, i), boxConstrained, tol))
                    failedConstraints.Add(i);
            }

            if (ascentProblemConstraintNames != null)
            {
                foreach (int idx in failedConstraints)
                    sb.AppendLine(ascentProblemConstraintNames[idx]);
            }

            return sb.ToString();
        }

        public static bool DoubleArraySparsityValidation(IList<double> user, IList<double> numerical, bool[] boxConstrained, double tol)
        {
            int last = user.Count - 1;

            for (int i = 0; i <= last; i++)
            {
                if (boxConstrained[i] && numerical[i] == 0)
                    continue;
                if (!NearlyEqual(user[i], numerical[i], tol, tol))
                    return false;
            }

            return true;
        }

        public static bool DoubleMatrixSparsityValidation(double[,] user, double[,] numerical, bool[] boxConstrained, double tol)
        {
            for (int i = 0; i <= user.GetUpperBound(0); i++)
                if (!DoubleArraySparsityValidation(GetRow(user, i), GetRow(numerical, i), boxConstrained, tol))
                    return false;
            return true;
        }

        public static double[] GetRow(double[,] array, int row)
        {
            int cols = array.GetUpperBound(1) + 1;
            double[] result = new double[cols];

            int size = sizeof(double);

            Buffer.BlockCopy(array, row * cols * size, result, 0, cols * size);

            return result;
        }

        public static double DoubleArrayMagnitude(IList<double> array)
        {
            int last = array.Count - 1;

            double sumsq = 0;

            for (int i = 0; i <= last; i++)
            {
                sumsq += array[i] * array[i];
            }

            return Sqrt(sumsq);
        }

        public static string ToSI(this double d, int sigFigs = 4, int maxPrecision = int.MaxValue)
        {
            if (!IsFinite(d)) return d.ToString();

            SIDigits(d, sigFigs, maxPrecision, out int exponent, out int index, out int siExponent, out int decimalDigits);

            string unit = exponent < 0 ? _negPrefix[index] : _posPrefix[index];

            d /= Pow(10, siExponent); // scale d by the SI prefix exponent

            return $"{d.ToString("F" + decimalDigits)} {unit}";
        }

        /// <summary>
        ///     <paramref name="d" /> rounded to the digits ToSI shows for it: two values with the same result have the same
        ///     ToSI text, so a caller can keep a text until this changes.
        /// </summary>
        public static double RoundToSI(this double d, int sigFigs = 4, int maxPrecision = int.MaxValue)
        {
            if (!IsFinite(d) || d == 0) return d;

            SIDigits(d, sigFigs, maxPrecision, out _, out _, out int siExponent, out int decimalDigits);

            double step = Pow(10, siExponent - decimalDigits);
            // "F" formatting rounds a half away from zero
            return Round(d / step, MidpointRounding.AwayFromZero) * step;
        }

        // the SI prefix of a finite d and the number of decimals ToSI shows after scaling by it
        private static void SIDigits(double d, int sigFigs, int maxPrecision, out int exponent, out int index, out int siExponent,
            out int decimalDigits)
        {
            if (maxPrecision == int.MaxValue)
                maxPrecision = -29 - sigFigs;

            // this is an offset to d to deal with rounding (e.g. 9.9995 gets rounded to 10.00 so gains a wholeDigit)
            // (also 999.95 should be rounded to 1k, so bumps up an SI prefix)
            double offset = 5 * (d != 0 ? Pow(10, Floor(Log10(Abs(d))) - sigFigs) : 0);

            exponent = (int)Floor(Log10(Abs(d) + offset));

            index = d != 0 ? (int)Abs(Floor(exponent / 3.0)) : 0; // index of the SI prefix
            if (index > 10) index = 10; // there's only 10 SI prefixes

            siExponent = Sign(exponent) * index * 3; // the SI prefix exponent

            int wholeDigits = d != 0 ? exponent - siExponent + 1 : 1;
            int maxDecimalDigits = siExponent - maxPrecision;
            decimalDigits = sigFigs - wholeDigits;
            decimalDigits = decimalDigits > maxDecimalDigits ? maxDecimalDigits : decimalDigits;
            decimalDigits = decimalDigits < 0 ? 0 : decimalDigits;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string ToSI(this float f, int sigFigs = 4, int maxPrecision = int.MaxValue) =>
            ((double)f).ToSI(sigFigs, maxPrecision);

        /// <summary>
        ///     Prefixes every line of a (possibly multi-line) string with <paramref name="n" /> spaces.  Used to compose the
        ///     nested ToString() debug dumps of SimVessel/SimPart/SimPartModule so children indent underneath their parent.
        /// </summary>
        public static string Indent(this string s, int n)
        {
            string pad = new string(' ', n);
            return pad + s.Replace("\n", "\n" + pad);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Print(string message) => Logger.Print(message);

        [Conditional("DEBUG")]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void PrintDebug(string message) => Logger.Print(message);

        public static void CopyFrom(this double[] dest, double[] source)
        {
            for (int i = 0; i < source.Length && i < dest.Length; i++)
                dest[i] = source[i];
        }

        public static void CopyTo(this double[] source, double[] dest)
        {
            for (int i = 0; i < source.Length && i < dest.Length; i++)
                dest[i] = source[i];
        }

        public static void CopyTo(this IReadOnlyList<double> source, IList<double> dest)
        {
            for (int i = 0; i < source.Count && i < dest.Count; i++)
                dest[i] = source[i];
        }

        public static void Set(this IList<double> a, int index, V3 v)
        {
            a[index] = v.x;
            a[index + 1] = v.y;
            a[index + 2] = v.z;
        }

        public static V3 Get(this IList<double> a, int index) => new V3(a[index], a[index + 1], a[index + 2]);

        public static void Set(this double[] a, int index, V3 v)
        {
            a[index] = v.x;
            a[index + 1] = v.y;
            a[index + 2] = v.z;
        }

        public static V3 Get(this double[] a, int index) => new V3(a[index], a[index + 1], a[index + 2]);

        public static double[] Expand(this double[] a, int n) => a.Length < n ? new double[n] : a;

        /*
        /// <summary>
        ///     Compares two Vector3d values with a relative tolerance.
        /// </summary>
        /// <param name="a">first vector</param>
        /// <param name="b">second vector</param>
        /// <param name="epsilon">relative tolerance (e.g. 1e-15)</param>
        /// <returns>true if the values are nearly the same</returns>
        public static bool NearlyEqual(Vector3d a, Vector3d b, double epsilon = EPS)
        {
            return NearlyEqual(a[0], b[0], epsilon) && NearlyEqual(a[1], b[1], epsilon) && NearlyEqual(a[2], b[2], epsilon);
        }
        */

        [StructLayout(LayoutKind.Explicit)]
        private struct DoubleLongUnion
        {
            [FieldOffset(0)]
            public long i;

            [FieldOffset(0)]
            public double d;
        }
    }
}
