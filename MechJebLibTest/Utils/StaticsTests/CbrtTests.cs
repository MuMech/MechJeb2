/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.Utils.StaticsTests
{
    public class CbrtTests
    {
        [Fact]
        private void SpecialValues()
        {
            Cbrt(0).ShouldEqual(0, 0);
            Cbrt(double.NaN).ShouldBeNaN();
            Cbrt(double.PositiveInfinity).ShouldBePositiveInfinity();
            Cbrt(double.NegativeInfinity).ShouldBeNegativeInfinity();
        }

        [Fact]
        private void PerfectCubes()
        {
            for (int i = 1; i <= 1000; i++)
            {
                Cbrt((double)i * i * i).ShouldEqual(i);
                Cbrt(-(double)i * i * i).ShouldEqual(-i);
            }
        }

        [Fact]
        private void AllMagnitudes()
        {
            var rng = new Random(0);

            for (int exponent = -307; exponent <= 307; exponent++)
            {
                double x = (1 + 8 * rng.NextDouble()) * Math.Pow(10, exponent);
                double y = Cbrt(x);
                (y * y / x * y).ShouldEqual(1, 4 * EPS);
            }
        }

        [Fact]
        private void Subnormals()
        {
            // 2^-1074 = (2^-358)^3, the smallest double
            Cbrt(double.Epsilon).ShouldEqual(Math.Pow(2, -358), 0);
            Cbrt(-double.Epsilon).ShouldEqual(-Math.Pow(2, -358), 0);
        }
    }
}
