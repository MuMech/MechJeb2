/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Maneuvers;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using Xunit;

namespace MechJebLibTest.ManeuversTests
{
    public class ChangeOrbitalElementTests
    {
        public static IEnumerable<object[]> Seeds()
        {
            for (int i = 0; i <= 50; i++)
                yield return new object[] { i };
        }

        [Theory]
        [MemberData(nameof(Seeds))]
        private void ChangeOrbitalElementTest(int seed)
        {
            var random = new Random(seed);

            var r = new V3(4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2);
            var v = new V3(4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2);
            double newR = random.NextDouble() * r.magnitude;

            double rscale = random.NextDouble() * 1.5e8 + 1;
            double vscale = random.NextDouble() * 3e4 + 1;
            r *= rscale;
            v *= vscale;
            newR *= rscale;
            double mu = rscale * vscale * vscale;

            V3 dv = ChangeOrbitalElement.ChangePeriapsis(mu, r, v, newR, true);
            Astro.PeriapsisFromStateVectors(mu, r, v + dv).ShouldEqual(newR, 1e-9);

            // validate this API works left handed.
            V3 dv2 = ChangeOrbitalElement.ChangePeriapsis(mu, r.xzy, v.xzy, newR);
            dv2.ShouldEqual(dv.xzy, 1e-3);

            // now test apoapsis changing to elliptical
            newR = random.NextDouble() * rscale * 1e9 + r.magnitude;
            V3 dv3 = ChangeOrbitalElement.ChangeApoapsis(mu, r, v, newR, true);
            Astro.ApoapsisFromStateVectors(mu, r, v + dv3).ShouldEqual(newR, 1e-4);

            // now test apoapsis changing to hyperbolic
            newR = -(random.NextDouble() * 1e9 + 1e3) * rscale;
            V3 dv4 = ChangeOrbitalElement.ChangeApoapsis(mu, r, v, newR, true);
            Astro.ApoapsisFromStateVectors(mu, r, v + dv4).ShouldEqual(newR, 1e-5);

            // now test changing the SMA.
            newR = random.NextDouble() * 1e3 * rscale;
            /*
            mu   = 8657343022269006;
            r    = new V3(-37559037.128101, -13154072.5832729, -86913972.3215555);
            v    = new V3(23370.6359939819, 12558.3695536628, 17864.1347044172);
            newR = 35354091.544774853;
            */
            V3 dv5 = ChangeOrbitalElement.ChangeSMA(mu, r, v, newR, true);
            Astro.SmaFromStateVectors(mu, r, v + dv5).ShouldEqual(newR, 1e-9);
            // along the velocity, the cheapest burn to any speed
            Assert.True(V3.Cross(dv5, v).magnitude <= 1e-12 * dv5.magnitude * v.magnitude);

            // now test changing the Ecc
            double newEcc = random.NextDouble() * 5 + 2.5;
            V3 dv6 = ChangeOrbitalElement.ChangeECC(mu, r, v, newEcc);
            (_, double ecc) = Astro.SmaEccFromStateVectors(mu, r, v + dv6);
            ecc.ShouldEqual(newEcc, 1e-9);
        }

        // an orbit through r = 1 has a semi-major axis above 1/2, or a negative one
        [Theory]
        [InlineData(0.5)]
        [InlineData(0.25)]
        [InlineData(0.0)]
        private void ChangeSMATooSmallThrows(double sma) =>
            Assert.Throws<ArgumentException>(() => ChangeOrbitalElement.ChangeSMA(1.0, new V3(1, 0, 0), new V3(0, 1.0, 0), sma));

        [Fact]
        private void ChangeSMAToHyperbolic()
        {
            V3 dv = ChangeOrbitalElement.ChangeSMA(1.0, new V3(1, 0, 0), new V3(0, 1.0, 0), -2.0);
            Astro.SmaFromStateVectors(1.0, new V3(1, 0, 0), new V3(0, 1.0, 0) + dv).ShouldEqual(-2.0, 1e-12);
        }

        [Fact]
        private void InitialCircularPeriapsisChange() => ChangeOrbitalElement.ChangePeriapsis(1.0, new V3(1, 0, 0), new V3(0, 1.0, 0), 1.0);

        private const double MUN_MU    = 6.5138398e10;
        private const double MUN_R     = 200e3;
        private const double KERBIN_MU = 3.5316e12;
        private const double KERBIN_R  = 600e3;

        // the state at true anomaly nu of an orbit with these apsis radii
        private static (V3 r, V3 v) State(double mu, double peR, double apR, double nu, double inc = 0, double lan = 0, double argp = 0)
        {
            double ecc = (apR - peR) / (apR + peR);
            double l   = peR * (1 + ecc);
            return Astro.StateVectorsFromKeplerian(mu, l, ecc, inc, lan, argp, nu);
        }

        // The cheapest burn in the orbit plane that reaches a target lies on a curve of final velocities (radial, horizontal).
        // Scan the curve with each sign of both components, then refine the best sample with a golden-section search.
        private static double CheapestOnCurve(V3 r, V3 v, Func<double, (double vr, double vt)> curve, double t0, double t1)
        {
            V3     rhat = r.normalized;
            V3     that = V3.Cross(V3.Cross(r, v), r).normalized;
            double vr0  = V3.Dot(v, rhat);
            double vt0  = V3.Dot(v, that);

            double best = double.MaxValue;

            for (int sr = -1; sr <= 1; sr += 2)
            for (int st = -1; st <= 1; st += 2)
            {
                double Cost(double t)
                {
                    (double vr, double vt) = curve(t);
                    double cost = Math.Sqrt((sr * vr - vr0) * (sr * vr - vr0) + (st * vt - vt0) * (st * vt - vt0));
                    return double.IsNaN(cost) ? double.MaxValue : cost;
                }

                const int N = 20000;
                int iBest = 0;
                double cBest = double.MaxValue;
                for (int i = 0; i <= N; i++)
                {
                    double c = Cost(t0 + (t1 - t0) * i / N);
                    if (c >= cBest) continue;
                    cBest = c;
                    iBest = i;
                }

                double a = t0 + (t1 - t0) * Math.Max(iBest - 1, 0) / N;
                double b = t0 + (t1 - t0) * Math.Min(iBest + 1, N) / N;
                double g = (Math.Sqrt(5) - 1) / 2;
                for (int i = 0; i < 100; i++)
                {
                    double c = b - g * (b - a);
                    double d = a + g * (b - a);
                    if (Cost(c) < Cost(d))
                        b = d;
                    else
                        a = c;
                }

                best = Math.Min(best, Math.Min(cBest, Cost((a + b) / 2)));
            }

            return best;
        }

        // Every orbit through r with periapsis peR < r, by its periapsis speed vp from the speed whose apoapsis is r upwards:
        // h = peR vp, and the energy fixes the radial speed.
        private static double CheapestPeriapsisBurn(double mu, V3 r, V3 v, double peR)
        {
            double rm   = r.magnitude;
            double vmin = Math.Sqrt(2 * mu * rm / (peR * (rm + peR)));

            (double, double) Curve(double t)
            {
                double vp = vmin / (1 - t);
                double vt = peR * vp / rm;
                double vr = Math.Sqrt(Math.Max(vp * vp + 2 * mu / rm - 2 * mu / peR - vt * vt, 0));
                return (vr, vt);
            }

            return CheapestOnCurve(r, v, Curve, 0, 0.9999);
        }

        // Every orbit through r with eccentricity ecc, by the true anomaly nu at r: p = r (1 + ecc cos nu).
        private static double CheapestEccBurn(double mu, V3 r, V3 v, double ecc)
        {
            double rm    = r.magnitude;
            double nuMax = ecc < 1 ? Math.PI : Statics.SafeAcos(-1 / ecc) * (1 - 1e-9);

            (double, double) Curve(double nu)
            {
                double h = Math.Sqrt(mu * rm * (1 + ecc * Math.Cos(nu)));
                return (mu * ecc * Math.Sin(nu) / h, h / rm);
            }

            return CheapestOnCurve(r, v, Curve, -nuMax, nuMax);
        }

        private static void CheckPeriapsis(double mu, V3 r, V3 v, double peR)
        {
            V3 dv = ChangeOrbitalElement.ChangePeriapsis(mu, r, v, peR);
            Astro.PeriapsisFromStateVectors(mu, r, v + dv).ShouldEqual(peR, 1e-6);
            double cheapest = CheapestPeriapsisBurn(mu, r, v, peR);
            Assert.True(dv.magnitude <= cheapest * 1.001 + 0.01, $"periapsis {peR}: burn of {dv.magnitude} m/s, cheapest {cheapest} m/s");
        }

        private static void CheckEcc(double mu, V3 r, V3 v, double ecc)
        {
            V3 dv = ChangeOrbitalElement.ChangeECC(mu, r, v, ecc);
            Astro.EccFromStateVectors(mu, r, v + dv).ShouldEqual(ecc, 1e-6);
            double cheapest = CheapestEccBurn(mu, r, v, ecc);
            Assert.True(dv.magnitude <= cheapest * 1.001 + 0.01, $"eccentricity {ecc}: burn of {dv.magnitude} m/s, cheapest {cheapest} m/s");
        }

        // Mun 600 x 1024 km, 30 deg past the periapsis, periapsis to 30 km: the cheapest burn is about 120 m/s
        [Fact]
        private void LowerPeriapsisAwayFromApoapsis()
        {
            (V3 r, V3 v) = State(MUN_MU, MUN_R + 600e3, MUN_R + 1024e3, Statics.Deg2Rad(30));
            CheckPeriapsis(MUN_MU, r, v, MUN_R + 30e3);
        }

        // Kerbin 122 x 1871 km, 15 deg past the periapsis, periapsis to 277 km below the surface: about 993 m/s
        [Fact]
        private void LowerPeriapsisBelowSurfaceNearPeriapsis()
        {
            (V3 r, V3 v) = State(KERBIN_MU, KERBIN_R + 122e3, KERBIN_R + 1871e3, Statics.Deg2Rad(15));
            CheckPeriapsis(KERBIN_MU, r, v, KERBIN_R - 277e3);
        }

        public static IEnumerable<object[]> CheapestSeeds()
        {
            for (int i = 0; i < 40; i++)
                yield return new object[] { i };
        }

        // random orbits around Kerbin, three periapsis targets and five eccentricity targets each, and an incoming hyperbola
        [Theory]
        [MemberData(nameof(CheapestSeeds))]
        private void ChangePeriapsisAndEccAreCheapest(int seed)
        {
            var random = new Random(seed);

            double peR  = KERBIN_R + 70e3 + random.NextDouble() * 3000e3;
            double apR  = peR + random.NextDouble() * 10000e3;
            double inc  = random.NextDouble() * Math.PI;
            double lan  = random.NextDouble() * 2 * Math.PI;
            double argp = random.NextDouble() * 2 * Math.PI;

            (V3 r, V3 v) = State(KERBIN_MU, peR, apR, 2 * Math.PI * random.NextDouble(), inc, lan, argp);
            for (int i = 0; i < 3; i++)
                CheckPeriapsis(KERBIN_MU, r, v, r.magnitude * (0.02 + 0.97 * random.NextDouble()));

            foreach (double nu in new[] { 0, Math.PI, 2 * Math.PI * random.NextDouble(), 2 * Math.PI * random.NextDouble() })
            {
                (r, v) = State(KERBIN_MU, peR, apR, nu, inc, lan, argp);
                CheckEcc(KERBIN_MU, r, v, random.NextDouble() * 0.95);
            }

            (r, v) = State(KERBIN_MU, peR, apR, 2 * Math.PI * random.NextDouble(), inc, lan, argp);
            CheckEcc(KERBIN_MU, r, v, 1 + random.NextDouble());

            // an incoming hyperbola, its periapsis lowered
            double ecc = 1.05 + 2 * random.NextDouble();
            double nuIn = -Statics.SafeAcos(-1 / ecc) * (0.1 + 0.8 * random.NextDouble());
            (r, v) = Astro.StateVectorsFromKeplerian(KERBIN_MU, peR * (1 + ecc), ecc, inc, lan, argp, nuIn);
            CheckPeriapsis(KERBIN_MU, r, v, Math.Min(KERBIN_R * (0.2 + random.NextDouble()), 0.99 * r.magnitude));
        }

        // The eccentricity of a circular orbit has no gradient at dv = 0
        [Theory]
        [InlineData(0.05)]
        [InlineData(0.3)]
        [InlineData(1.5)]
        private void ChangeEccFromCircular(double ecc)
        {
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3;
                CheckEcc(1.0, new V3(Math.Cos(a), Math.Sin(a), 0), new V3(-Math.Sin(a), Math.Cos(a), 0), ecc);
            }
        }

        // Lowering the periapsis exactly at the periapsis: it has no gradient at dv = 0, and the cheapest burn can have a radial part
        [Theory]
        [InlineData(0.9)]
        [InlineData(0.5)]
        [InlineData(0.1)]
        private void LowerPeriapsisAtPeriapsis(double fraction)
        {
            (V3 r, V3 v) = State(KERBIN_MU, KERBIN_R + 100e3, KERBIN_R + 2000e3, 0);
            CheckPeriapsis(KERBIN_MU, r, v, fraction * r.magnitude);
        }
    }
}
