/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.FunctionsTests
{
    public class AnglesTests
    {
        private static readonly double[] _ellipticEccs =
        {
            0, 1e-10, 0.05, 0.13, 0.5, 0.9, 0.97, 0.99, 0.999, 1 - 1e-5, 1 - 1e-8, 1 - 1e-12, 1 - 1e-15
        };

        private static readonly double[] _hyperbolicEccs =
        {
            1 + 1e-15, 1 + 1e-12, 1 + 1e-8, 1 + 1e-5, 1.001, 1.01, 1.1, 1.5, 2, 5, 100, 1e4
        };

        // to and from the true anomaly

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void TrueAnomalyToAnomaly(double ecc, double nu, double anom, double manom, double _)
        {
            FromNu(nu, ecc).ShouldBeRelativelyEqual(anom, 2e-15);
            FromNu(-nu, ecc).ShouldBeRelativelyEqual(-anom, 2e-15);

            Angles.MFromNu(nu, ecc).ShouldBeRelativelyEqual(manom, 1e-14);
            Angles.MFromNu(-nu, ecc).ShouldBeRelativelyEqual(-manom, 1e-14);
        }

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void AnomalyToTrueAnomaly(double ecc, double nu, double anom, double _1, double _2)
        {
            ToNu(anom, ecc).ShouldBeRelativelyEqual(nu, 2e-15);
            ToNu(-anom, ecc).ShouldBeRelativelyEqual(-nu, 2e-15);
        }

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void MeanAnomalyToAnomaly(double ecc, double _1, double anom, double manom, double _2)
        {
            FromM(manom, ecc).ShouldBeRelativelyEqual(anom, 1e-14);
            FromM(-manom, ecc).ShouldBeRelativelyEqual(-anom, 1e-14);
        }

        [Fact]
        public void EllipticAnomaliesStayBetweenMinusPiAndPi()
        {
            foreach (double ecc in new[] { 0, 0.5, 0.99 })
            {
                Angles.EFromNu(PI, ecc).ShouldEqual(PI, 1e-14);
                Angles.EFromNu(-PI, ecc).ShouldEqual(-PI, 1e-14);
                Angles.NuFromE(PI, ecc).ShouldEqual(PI, 1e-14);
                Angles.NuFromE(-PI, ecc).ShouldEqual(-PI, 1e-14);

                // the same point, a revolution on
                Angles.EFromNu(4, ecc).ShouldEqual(Angles.EFromNu(4 - TAU, ecc), 1e-14);
                Angles.NuFromE(4, ecc).ShouldEqual(Angles.NuFromE(4 - TAU, ecc), 1e-14);
            }
        }

        [Fact]
        public void HyperbolaHasNoAnomalyPastItsAsymptote()
        {
            double asymptote = Acos(-1 / 1.5);

            Angles.FFromNu(asymptote - 1e-6, 1.5).ShouldBeFinite();
            Angles.FFromNu(asymptote + 1e-6, 1.5).ShouldBeNaN();
            Angles.FFromNu(-asymptote - 1e-6, 1.5).ShouldBeNaN();
            Angles.FFromNu(PI, 1.5).ShouldBeNaN();
        }

        // Kepler's equation

        [Theory]
        [MemberData(nameof(KeplerReference.Elliptic), MemberType = typeof(KeplerReference))]
        public void EllipticMeanAnomaly(double ecc, double E, double manom)
        {
            Angles.MFromE(E, ecc).ShouldBeRelativelyEqual(manom, 2e-15);
            Angles.MFromE(-E, ecc).ShouldBeRelativelyEqual(-manom, 2e-15);
        }

        [Theory]
        [MemberData(nameof(KeplerReference.Hyperbolic), MemberType = typeof(KeplerReference))]
        public void HyperbolicMeanAnomaly(double ecc, double F, double manom)
        {
            Angles.MFromF(F, ecc).ShouldBeRelativelyEqual(manom, 2e-15);
            Angles.MFromF(-F, ecc).ShouldBeRelativelyEqual(-manom, 2e-15);
        }

        [Fact]
        public void KeplerEquationDerivatives()
        {
            const double h = 1e-5;

            foreach (double x in new[] { -3, -1.2, -0.4, 0, 0.3, 0.9, 1.1, 2.5 })
            {
                foreach (double ecc in new[] { 0, 0.4, 0.95 })
                {
                    double fd = (Angles.KeplerEquation(x + h, 0.7, ecc) - Angles.KeplerEquation(x - h, 0.7, ecc)) / (2 * h);
                    Angles.KeplerEquationPrime(x, 0.7, ecc).ShouldEqual(fd, 1e-9);
                }

                foreach (double ecc in new[] { 1.05, 2.0, 20.0 })
                {
                    double fd = (Angles.KeplerEquationHyper(x + h, 0.7, ecc) - Angles.KeplerEquationHyper(x - h, 0.7, ecc)) / (2 * h);
                    Angles.KeplerEquationPrimeHyper(x, 0.7, ecc).ShouldEqual(fd, 1e-8);
                }
            }

            // 1 - ecc cos E = (1 - ecc) + ecc E^2 / 2, where the plain form is 0 or a few ulps of 1
            const double nearly = 1 - 1e-12;
            const double barely = 1 + 1e-12;
            Angles.KeplerEquationPrime(1e-7, 0, nearly).ShouldBeRelativelyEqual(1 - nearly + 0.5e-14, 1e-11);
            Angles.KeplerEquationPrimeHyper(1e-7, 0, barely).ShouldBeRelativelyEqual(barely - 1 + 0.5e-14, 1e-11);
        }

        // the solvers

        [Fact]
        public void EFromMSolvesKeplersEquation()
        {
            foreach (double ecc in _ellipticEccs)
            {
                foreach (double M in Magnitudes(-18, 0))
                    Check(M);

                for (int i = 1; i <= 1000; i++)
                    Check(i * PI / 1000);

                void Check(double M)
                {
                    double E = Angles.EFromM(M, ecc);

                    E.ShouldBeGreaterThanOrEqual(0);
                    E.ShouldBeLessThanOrEqual(PI);
                    Angles.MFromE(E, ecc).ShouldBeRelativelyEqual(M, 1e-14);
                    Assert.Equal(-E, Angles.EFromM(-M, ecc));
                }
            }
        }

        [Fact]
        public void FFromMSolvesKeplersEquation()
        {
            foreach (double ecc in _hyperbolicEccs)
            {
                foreach (double M in Magnitudes(-18, 100))
                {
                    double F = Angles.FFromM(M, ecc);

                    // F is worth ln M here, so its last digit is worth more of M as M grows
                    Angles.MFromF(F, ecc).ShouldBeRelativelyEqual(M, 1e-14 * (1 + Abs(F)));
                    Assert.Equal(-F, Angles.FFromM(-M, ecc));
                }
            }
        }

        [Fact]
        public void DFromMSolvesBarkersEquation()
        {
            foreach (double M in Magnitudes(-18, 100))
            {
                double D = Angles.DFromM(M);

                Angles.MFromD(D).ShouldBeRelativelyEqual(M, 1e-13);
                Assert.Equal(-D, Angles.DFromM(-M));
            }
        }

        [Fact]
        public void SolversAtTheApsides()
        {
            foreach (double ecc in _ellipticEccs)
            {
                Assert.Equal(0, Angles.EFromM(0, ecc));

                // rounding can leave an odd multiple of pi a little more than half a revolution from a whole one
                for (int i = -101; i <= 101; i += 2)
                    Angles.EFromM(i * PI, ecc).ShouldEqual(i * PI, 1e-6);

                Angles.EFromM(PI, ecc).ShouldEqual(PI);
                Angles.EFromM(-PI, ecc).ShouldEqual(-PI);
            }

            foreach (double ecc in _hyperbolicEccs)
                Assert.Equal(0, Angles.FFromM(0, ecc));

            Assert.Equal(0, Angles.DFromM(0));
        }

        [Fact]
        public void EFromMStaysInTheRevolutionOfM()
        {
            foreach (double ecc in new[] { 0, 0.3, 0.9 })
            {
                for (double M = -3.1; M < 3.2; M += 0.1)
                {
                    double E = Angles.EFromM(M, ecc);

                    foreach (int revs in new[] { -1000, -2, -1, 1, 2, 1000 })
                        Angles.EFromM(M + revs * TAU, ecc).ShouldEqual(E + revs * TAU, 1e-11);
                }
            }
        }

        [Fact]
        public void SolversThrowOnNaN()
        {
            Assert.ThrowsAny<Exception>(() => Angles.EFromM(double.NaN, 0.5));
            Assert.ThrowsAny<Exception>(() => Angles.FFromM(double.NaN, 1.5));
        }

        private static IEnumerable<double> Magnitudes(int from, int to)
        {
            for (int i = 4 * from; i <= 4 * to; i++)
                yield return Pow(10, 0.25 * i);
        }

        private static double FromNu(double nu, double ecc) =>
            ecc < 1 ? Angles.EFromNu(nu, ecc) : ecc > 1 ? Angles.FFromNu(nu, ecc) : Angles.DFromNu(nu);

        private static double ToNu(double anom, double ecc) =>
            ecc < 1 ? Angles.NuFromE(anom, ecc) : ecc > 1 ? Angles.NuFromF(anom, ecc) : Angles.NuFromD(anom);

        private static double FromM(double manom, double ecc) =>
            ecc < 1 ? Angles.EFromM(manom, ecc) : ecc > 1 ? Angles.FFromM(manom, ecc) : Angles.DFromM(manom);
    }
}
