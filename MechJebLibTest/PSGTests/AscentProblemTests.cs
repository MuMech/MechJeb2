/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Linq;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using Xunit;

namespace MechJebLibTest.PSGTests
{
    public class AscentProblemTests
    {
        // normalized Earth with the RSS scale height
        private const double R_BODY = 1.0;
        private const double H0 = 7566.61914736748 / 6371000;

        // the minimum radius is held at the collocation points of the phases that have one, and at the start of the first of
        // them, but not where the problem itself starts
        [Theory]
        [InlineData("----------  111-11-11-  -11-11-11-", 0, 7, 7)]
        [InlineData("-11-11-11-  -11-11-11-  -11-11-11-", 7, 7, 7)]
        [InlineData("----------  111-11-11-  111-11-11-", 0, 7, 8)]
        [InlineData("-11-11-11-  ----------  ----------", 7, 0, 0)]
        public void MinRadiusGridPoints(string expected, double r0, double r1, double r2)
        {
            var phases = new PhaseCollection();
            foreach (double r in new[] { r0, r1, r2 })
            {
                Phase phase = Phase.NewStage(2000, 1000, 10000, 300, 0, 0);
                phase.MinRadius = r;
                phases.Add(phase);
            }

            string held = string.Join("  ", Enumerable.Range(0, 3).Select(p =>
                string.Concat(Enumerable.Range(0, 10).Select(k => phases.HoldsMinRadius(p, k) ? "1" : "-"))));
            Assert.Equal(expected, held);
        }

        [Fact]
        public void MinRadiusScalesAsALength()
        {
            Phase phase = Phase.NewStage(2000, 1000, 10000, 300, 0, 0);
            phase.MinRadius = 6523145;
            var scale = new Scale(6378145, 7900, 2000);

            Phase normalized = phase.Rescale(scale);
            normalized.MinRadius.ShouldEqual(6523145.0 / 6378145.0, 1e-15);
            normalized.DeNormalize(scale).MinRadius.ShouldEqual(6523145, 1e-15);
        }

        [Fact]
        public void NormalizedDensityIsExponentialAboveGround()
        {
            foreach (double x in new[] { 0, 1e-6, 0.5, 1, 10, 100 })
            {
                double r = R_BODY + x * H0;
                Dual rho = AscentProblem.NormalizedDensity(new Dual(r, 1), R_BODY, H0);

                // identical to the plain exponential atmosphere
                rho.M.ShouldEqual(Math.Exp(-(r - R_BODY) / H0), 0);
                rho.D.ShouldEqual(-Math.Exp(-(r - R_BODY) / H0) / H0, 1e-15);
            }
        }

        [Fact]
        public void NormalizedDensityIsC1AtTheSurface()
        {
            double dr = 1e-9 * H0;

            Dual above = AscentProblem.NormalizedDensity(new Dual(R_BODY + dr, 1), R_BODY, H0);
            Dual below = AscentProblem.NormalizedDensity(new Dual(R_BODY - dr, 1), R_BODY, H0);

            above.M.ShouldEqual(1.0, 1e-8);
            below.M.ShouldEqual(1.0, 1e-8);
            above.D.ShouldEqual(-1.0 / H0, 1e-8);
            below.D.ShouldEqual(-1.0 / H0, 1e-8);
        }

        [Fact]
        public void NormalizedDensityIsBoundedUnderground()
        {
            double previous = 1.0;

            // monotonically increasing with depth, and the scale height has relaxed to RBody by the center
            foreach (double r in new[] { 0.99, 0.9, 0.5, 0.1, 0.0 })
            {
                Dual rho = AscentProblem.NormalizedDensity(new Dual(r, 1), R_BODY, H0);

                Assert.True(rho.M > previous);
                Assert.True(rho.D < 0);
                Assert.True(rho.M < Math.Exp(2));
                previous = rho.M;
            }

            AscentProblem.NormalizedDensity(0, R_BODY, H0).M.ShouldEqual(Math.Exp(2 - H0 / R_BODY), 1e-12);
        }

        // the slope of the log of the density, for the rate of change of the dynamic pressure where guidance takes over, is the
        // density's own slope over the density, above and below the surface, with its derivative for the Jacobian
        [Theory]
        [InlineData(100)]
        [InlineData(10)]
        [InlineData(1)]
        [InlineData(1e-6)]
        [InlineData(-1e-6)]
        [InlineData(-1)]
        [InlineData(-100)]
        public void LogDensitySlopeIsTheDensitysOverTheDensity(double x)
        {
            double r = R_BODY + x * H0;
            Dual rho = AscentProblem.NormalizedDensity(new Dual(r, 1), R_BODY, H0);
            Dual slope = AscentProblem.LogDensitySlope(new Dual(r, 1), R_BODY, H0);

            slope.M.ShouldEqual(rho.D / rho.M, 1e-12);

            // against a central difference, to a part in a million of the slope's scale of 1 / h0²
            double dr = 1e-6 * H0;
            double slopeD = (AscentProblem.LogDensitySlope(r + dr, R_BODY, H0).M - AscentProblem.LogDensitySlope(r - dr, R_BODY, H0).M) /
                            (2 * dr);
            (slope.D - slopeD).ShouldBeZero(1e-6 / (H0 * H0));
        }
    }
}
