/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Rootfinding;
using Xunit;
using static System.Math;

namespace MechJebLibTest.RootfindingTests
{
    public class NewtonTests
    {
        private static double F1(double x, object? o)  => x * x * x;
        private static double DF1(double x, object? o) => 3 * x * x;

        private static double F2(double x, object? o)  => x * x - 2 * x - 1;
        private static double DF2(double x, object? o) => 2 * x - 2;

        private static double F3(double x, object? o)  => Exp(x) - Cos(x);
        private static double DF3(double x, object? o) => Exp(x) + Sin(x);

        // x = y^3
        private static double F4(double x, object? o)  => Sign(x) * Pow(Abs(x), 1 / 3.0);
        private static double DF4(double x, object? o) => 1.0 / (3.0 * Pow(Abs(x), 2.0 / 3.0));

        // y = x^3 - 2x + 2
        private static double F5(double x, object? o)  => x * x * x - 2 * x + 2;
        private static double DF5(double x, object? o) => 3 * x * x - 2;

        [Fact]
        private void TestEndpoints()
        {
            double x = Newton.Solve(F1, DF1, -2.0, 1.0, null);

            x.ShouldBeZero(1e-15);
            F1(x, null).ShouldBeZero();

            x = Newton.Solve(F1, DF1, 1.0, -2.0, null);

            x.ShouldBeZero(1e-15);
            F1(x, null).ShouldBeZero();

            x = Newton.Solve(F1, DF1, 0, 1.0, null);

            x.ShouldBeZero(1e-15);
            F1(x, null).ShouldBeZero();

            x = Newton.Solve(F1, DF1, -1.0, 0, null);

            x.ShouldBeZero(1e-15);
            F1(x, null).ShouldBeZero();

            x = Newton.Solve(F1, DF1, 1.0, 0, null);

            x.ShouldBeZero(1e-15);
            F1(x, null).ShouldBeZero();

            x = Newton.Solve(F1, DF1, 0, -1.0, null);

            x.ShouldBeZero(1e-15);
            F1(x, null).ShouldBeZero();
        }

        [Fact]
        private void TestQuadratic()
        {
            double x = Newton.Solve(F2, DF2, -1.0, 1, null);

            x.ShouldEqual(1 - Sqrt(2), 1e-15);
            F2(x, null).ShouldBeZero();

            x = Newton.Solve(F2, DF2, 1, -1.0, null);

            x.ShouldEqual(1 - Sqrt(2), 1e-15);
            F2(x, null).ShouldBeZero();

            x = Newton.Solve(F2, DF2, 1, 3, null);

            x.ShouldEqual(1 + Sqrt(2), 1e-15);
            F2(x, null).ShouldBeZero();

            x = Newton.Solve(F2, DF2, 3, 1, null);

            x.ShouldEqual(1 + Sqrt(2), 1e-15);
            F2(x, null).ShouldBeZero();
        }

        [Fact]
        private void TestTranscendental()
        {
            double x = Newton.Solve(F3, DF3, -6, -4, null);
            x.ShouldEqual(-4.7212927588476861);
            F3(x, null).ShouldBeZero();

            x = Newton.Solve(F3, DF3, -4, -6, null);
            x.ShouldEqual(-4.7212927588476861);
            F3(x, null).ShouldBeZero();

            x = Newton.Solve(F3, DF3, -8, -6, null);
            x.ShouldEqual(-7.853593279971248);
            F3(x, null).ShouldBeZero();

            x = Newton.Solve(F3, DF3, -6, -8, null);
            x.ShouldEqual(-7.853593279971248);
            F3(x, null).ShouldBeZero();

            x = Newton.Solve(F3, DF3, -1, 2, null);
            x.ShouldBeZero();
            F3(x, null).ShouldBeZero();

            x = Newton.Solve(F3, DF3, 2, -1, null);
            x.ShouldBeZero();
            F3(x, null).ShouldBeZero();
        }

        [Fact]
        private void JumpingOutOfRange()
        {
            // this must get a near zero derivative and jumps and finds an out of bounds zero
            double x = Newton.Solve(F3, DF3, -1.78852734594335, -4.99845444737331, null);
            x.ShouldEqual(-4.7212927588476861);
            F3(x, null).ShouldBeZero();
        }

        [Fact]
        private void NeedsBisect()
        {
            // this has an infinite slope at the solution
            double x = Newton.Solve(F4, DF4, -6.08755791377628, 7.46999802415725, null);
            x.ShouldBeZero(1e-15);
            F4(x, null).ShouldBeZero(1e-5);
        }

        [Fact]
        private void Cycles()
        {
            // this cycles with an intial guess of zero (bounds chosen so the initial guess cycles)
            double x = Newton.Solve(F5, DF5, -3, 3, null);
            x.ShouldEqual(-1.7692923542386314);
            F5(x, null).ShouldBeZero(1e-15);
        }

        [Fact]
        private void MultipleRootAtTheMidpoint()
        {
            // the function and its derivative are both exactly zero at the first point tried
            Assert.Equal(0, Newton.Solve(F1, DF1, -1.0, 1.0, null));
        }

        // Kepler's equation has a long flat stretch at E = 0 as ecc goes to 1
        private static double Kepler(double E, double ecc, double M)  => E - ecc * Sin(E) - M;
        private static double DKepler(double E, double ecc, double M) => 1 - ecc * Cos(E);

        [Fact]
        private void StopsWhenTheBracketCanNotShrink()
        {
            // roundoff keeps these from an exact zero, and the last bisection rounds to the same end of the bracket each time
            foreach ((double ecc, double M) in new[] { (0.05, 2.3), (0.12, 2.9), (0.13, 2.2), (0.13, 2.8), (0.99, 2.2) })
            {
                double E = Newton.Solve((x, _) => Kepler(x, ecc, M), (x, _) => DKepler(x, ecc, M), 0, PI, null);
                Kepler(E, ecc, M).ShouldBeZero(1e-15);
            }
        }

        [Fact]
        private void KeplerSweep()
        {
            for (int i = 0; i <= 60; i++)
            {
                double ecc = 1 - Pow(10, -0.2 * i);

                for (double M = 0.01; M < PI; M += 0.01)
                {
                    double E = Newton.Solve((x, _) => Kepler(x, ecc, M), (x, _) => DKepler(x, ecc, M), 0, PI, null);
                    Kepler(E, ecc, M).ShouldBeZero(2e-15);
                }
            }
        }

        [Fact]
        private void AnyGuessConverges()
        {
            // plain newton goes back and forth between 0 and 1 from here
            Newton.Solve(F5, DF5, -3, 3, null, guess: 0).ShouldEqual(-1.7692923542386314);
            Newton.Solve(F5, DF5, -3, 3, null, guess: 1).ShouldEqual(-1.7692923542386314);

            // the derivative at 0 is 1e-12, which sends plain newton out to 2e12, and the last two are outside of the bounds
            const double ecc = 1 - 1e-12;
            foreach (double guess in new[] { 0, 1e-9, 1, PI, -1e9, 1e9 })
            {
                double E = Newton.Solve((x, _) => Kepler(x, ecc, 2), (x, _) => DKepler(x, ecc, 2), 0, PI, null, guess: guess);
                Kepler(E, ecc, 2).ShouldBeZero(1e-15);
            }
        }

        [Fact]
        private void StartsFromTheGuess()
        {
            double? first = null;

            // the bounds are tried before it
            double x = Newton.Solve((y, _) =>
            {
                if (y != 0 && y != 3) first ??= y;
                return F2(y, null);
            }, DF2, 0, 3, null, guess: 2.5);

            Assert.Equal(2.5, first);
            x.ShouldEqual(1 + Sqrt(2), 1e-15);
        }
    }
}
