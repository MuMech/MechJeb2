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

        // Every orbit through r with eccentricity ecc, by the true anomaly nu at r: p = r (1 + ecc cos nu). Near e = 1 much of the
        // curve is squeezed against nu = pi (the near-radial ellipses) or against the asymptote (the near-radial hyperbolas), so
        // that end is scanned again by its distance delta from it, log-spaced, with 1 + ecc cos nu computed without the cancellation.
        private static double CheapestEccBurn(double mu, V3 r, V3 v, double ecc)
        {
            double rm    = r.magnitude;
            double nuMax = ecc < 1 ? Math.PI : Statics.SafeAcos(-1 / ecc) * (1 - 1e-9);

            (double, double) Curve(double nu)
            {
                double h = Math.Sqrt(mu * rm * (1 + ecc * Math.Cos(nu)));
                return (mu * ecc * Math.Sin(nu) / h, h / rm);
            }

            double nuEnd = ecc < 1 ? Math.PI : Statics.SafeAcos(-1 / ecc);
            double sq    = Math.Sqrt(Math.Abs(ecc * ecc - 1));

            // nu = nuEnd - delta: 1 + ecc cos nu, and ecc sin nu
            (double, double) NearEnd(double t)
            {
                double delta = Math.Pow(10, t);
                double s     = Math.Sin(delta / 2);
                double p     = ecc < 1 ? 1 - ecc + 2 * ecc * s * s : 2 * s * s + sq * Math.Sin(delta);
                double es    = ecc < 1 ? ecc * Math.Sin(delta) : sq * Math.Cos(delta) + Math.Sin(delta);
                double h     = Math.Sqrt(mu * rm * p);
                return (mu * es / h, h / rm);
            }

            return Math.Min(CheapestOnCurve(r, v, Curve, -nuMax, nuMax), CheapestOnCurve(r, v, NearEnd, -16, Math.Log10(nuEnd)));
        }

        // Every orbit through r with an apsis apR (the a (1 + e) of a hyperbola when negative), by the direction phi of the final
        // velocity from the radial: vr^2 + (1 - r^2/apR^2) vt^2 = 2 mu (1/r - 1/apR) gives the speed, where it has one.
        private static double CheapestApoapsisBurn(double mu, V3 r, V3 v, double apR)
        {
            double rm = r.magnitude;
            double k  = 1 - rm * rm / (apR * apR);
            double c  = 2 * mu * (1 / rm - 1 / apR);

            (double, double) Curve(double phi)
            {
                double speed = Math.Sqrt(c / (Math.Cos(phi) * Math.Cos(phi) + k * Math.Sin(phi) * Math.Sin(phi)));
                return (speed * Math.Cos(phi), speed * Math.Sin(phi));
            }

            return CheapestOnCurve(r, v, Curve, 0, Math.PI / 2);
        }

        private static void CheckApoapsis(double mu, V3 r, V3 v, double apR, double slack = 0.01)
        {
            V3 dv = ChangeOrbitalElement.ChangeApoapsis(mu, r, v, apR);
            Astro.ApoapsisFromStateVectors(mu, r, v + dv).ShouldEqual(apR, 1e-6);
            double cheapest = CheapestApoapsisBurn(mu, r, v, apR);
            Assert.True(dv.magnitude <= cheapest * 1.001 + slack, $"apoapsis {apR}: burn of {dv.magnitude} m/s, cheapest {cheapest} m/s");
        }

        private static void CheckPeriapsis(double mu, V3 r, V3 v, double peR, double slack = 0.01)
        {
            V3 dv = ChangeOrbitalElement.ChangePeriapsis(mu, r, v, peR);
            Astro.PeriapsisFromStateVectors(mu, r, v + dv).ShouldEqual(peR, 1e-6);
            double cheapest = CheapestPeriapsisBurn(mu, r, v, peR);
            Assert.True(dv.magnitude <= cheapest * 1.001 + slack, $"periapsis {peR}: burn of {dv.magnitude} m/s, cheapest {cheapest} m/s");
        }

        private static void CheckEcc(double mu, V3 r, V3 v, double ecc, double slack = 0.01)
        {
            V3 dv = ChangeOrbitalElement.ChangeECC(mu, r, v, ecc);
            Astro.EccFromStateVectors(mu, r, v + dv).ShouldEqual(ecc, 1e-6);
            double cheapest = CheapestEccBurn(mu, r, v, ecc);
            Assert.True(dv.magnitude <= cheapest * 1.001 + slack, $"eccentricity {ecc}: burn of {dv.magnitude} m/s, cheapest {cheapest} m/s");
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

            // a near-parabolic ellipse, whose cheapest burn can be in the narrow dip around its apoapsis
            CheckEcc(KERBIN_MU, r, v, 1 - Math.Pow(10, -3 - 3 * random.NextDouble()));

            // circular
            CheckEcc(KERBIN_MU, r, v, 0);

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
                CheckEcc(1.0, new V3(Math.Cos(a), Math.Sin(a), 0), new V3(-Math.Sin(a), Math.Cos(a), 0), ecc, 1e-9);
            }
        }

        // Eccentricity just below 1 from steep or near-radial starts (mu = 1, r = 1): the cheapest orbit is a near-radial ellipse
        // in a dip around nu = pi narrower than the sampling grid
        [Theory]
        [InlineData(0.5, 0.3, 0.99999)]
        [InlineData(0.5, 0.3, 0.999999)]
        [InlineData(0.5, 0.3, 0.9999999)]
        [InlineData(1.0927699492279299, 0.092979397654058132, 0.99999616984579764)]
        [InlineData(-0.12497306187868727, 0.077416801148753975, 0.999996410701325)]
        [InlineData(0.45373437532863325, 0.1947667981333876, 0.99999923455156281)]
        [InlineData(0.18071158476207011, 0.47533221842969409, 0.99132345977051517)]
        [InlineData(0.11042290833332712, 0.051944614398267405, 0.99989376612884173)]
        [InlineData(0.21205263217541048, 0.26254645559589679, 0.99999988549950836)]
        private void ChangeEccNearParabolicEllipse(double vr, double vt, double ecc) =>
            CheckEcc(1.0, new V3(1, 0, 0), new V3(vr, vt, 0), ecc, 1e-9);

        // Eccentricity just above 1 from fast, steep starts (mu = 1, r = 1): the cheapest orbit is a near-radial hyperbola on the
        // tail of the curve, within about 1e-3 rad of the asymptote, which a grid in nu steps over (2.7, 0.36 to 1 + 1e-5:
        // 0.358, where the last sample before the asymptote costs 1.31)
        [Theory]
        [InlineData(2.7, 0.36, 1.00001)]
        [InlineData(2.7, 0.36, 1.0000015)]
        [InlineData(2.8932, 1.2, 1.0000011)]
        [InlineData(-2.8926, 0.542, 1.00000108)]
        [InlineData(2.0, 0.05, 1.000001)]
        // near-radial starts, where the perifocal frame rebuilt from the elements was off by 1e-4 and the burn up to 0.2% dearer
        [InlineData(1.391125112022797, 1.1524124351737526e-06, 1.00000008011)]
        [InlineData(-1.3673405062255175, 1.5050013386520404e-06, 1.00000000004127)]
        private void ChangeEccNearParabolicHyperbola(double vr, double vt, double ecc) =>
            CheckEcc(1.0, new V3(1, 0, 0), new V3(vr, vt, 0), ecc, 1e-9);

        // Eccentricity 0 is the one circular orbit through r: no radial speed and the circular speed, with the angular momentum kept.
        // The optimizer from dv = 0 could find the retrograde circular orbit instead (2.51 for 1.38 here), or throw.
        [Theory]
        [InlineData(1.6168861356136452, 0.58712354024742153, -0.44622286954627532, 1.2649216946334385, -0.38296042602286795, -0.045396873967636808)]
        [InlineData(0.63997423809668219, 0.040076575881175032, 0.0027900231232863694, 0.10550849629239707, -1.6737365615483355, -0.15952886187562992)]
        [InlineData(1, 0, 0, 0, 1, 0)]
        [InlineData(1, 0, 0, 0.3, 1.2, 0)]
        [InlineData(1, 0, 0, -0.9, 0.05, 0)]
        private void Circularize(double rx, double ry, double rz, double vx, double vy, double vz)
        {
            var r = new V3(rx, ry, rz);
            var v = new V3(vx, vy, vz);
            V3 dv = ChangeOrbitalElement.ChangeECC(1.0, r, v, 0);
            Astro.EccFromStateVectors(1.0, r, v + dv).ShouldEqual(0, 1e-9);
            // the circular velocity in the plane of the orbit, in the direction of its motion
            V3 that = V3.Cross(V3.Cross(r, v), r).normalized;
            (v + dv).ShouldEqual(that / Math.Sqrt(r.magnitude), 1e-12);
            CheckEcc(1.0, r, v, 0, 1e-9);
        }

        // random orbits around Kerbin, and an incoming hyperbola: apoapsis targets on each kind of curve (an ellipse arc above r
        // or below -r, a hyperbola between -r and 0), and the degenerate r and -r
        [Theory]
        [MemberData(nameof(CheapestSeeds))]
        private void ChangeApoapsisIsCheapest(int seed)
        {
            var random = new Random(seed);

            double peR  = KERBIN_R + 70e3 + random.NextDouble() * 3000e3;
            double apR  = peR + random.NextDouble() * 10000e3;
            double inc  = random.NextDouble() * Math.PI;
            double lan  = random.NextDouble() * 2 * Math.PI;
            double argp = random.NextDouble() * 2 * Math.PI;

            (V3 r, V3 v) = State(KERBIN_MU, peR, apR, 2 * Math.PI * random.NextDouble(), inc, lan, argp);
            double rm = r.magnitude;
            CheckApoapsis(KERBIN_MU, r, v, rm * (1.01 + 9 * random.NextDouble()));
            CheckApoapsis(KERBIN_MU, r, v, rm * Math.Pow(10, 1 + 2 * random.NextDouble()));
            CheckApoapsis(KERBIN_MU, r, v, rm + 1);
            CheckApoapsis(KERBIN_MU, r, v, -rm * (1.5 + 3 * random.NextDouble()));
            CheckApoapsis(KERBIN_MU, r, v, -rm * (0.1 + 0.8 * random.NextDouble()));
            CheckApoapsis(KERBIN_MU, r, v, -rm);

            // at r itself: r becomes the apoapsis, with no radial speed and at most the circular speed
            V3 dv = ChangeOrbitalElement.ChangeApoapsis(KERBIN_MU, r, v, rm);
            Astro.ApoapsisFromStateVectors(KERBIN_MU, r, v + dv).ShouldEqual(rm, 1e-6);
            Assert.True(dv.magnitude <= CheapestApoapsisBurn(KERBIN_MU, r, v, rm * (1 + 1e-9)) * 1.001 + 0.01);

            double ecc = 1.05 + 2 * random.NextDouble();
            double nuIn = -Statics.SafeAcos(-1 / ecc) * (0.1 + 0.8 * random.NextDouble());
            (r, v) = Astro.StateVectorsFromKeplerian(KERBIN_MU, peR * (1 + ecc), ecc, inc, lan, argp, nuIn);
            rm = r.magnitude;
            CheckApoapsis(KERBIN_MU, r, v, rm * (1.01 + 9 * random.NextDouble()));
            CheckApoapsis(KERBIN_MU, r, v, -rm * (0.1 + 0.8 * random.NextDouble()));
            CheckApoapsis(KERBIN_MU, r, v, -rm * (1.5 + 3 * random.NextDouble()));
        }

        // A periapsis of exactly r makes r the periapsis: no radial speed, and at least the circular speed. A periapsis of 0 is
        // a radial orbit: no horizontal speed.
        [Theory]
        [MemberData(nameof(CheapestSeeds))]
        private void ChangePeriapsisToRAndZero(int seed)
        {
            var random = new Random(seed);
            (V3 r, V3 v) = State(KERBIN_MU, KERBIN_R + 100e3 + random.NextDouble() * 1000e3, KERBIN_R + 2000e3 + random.NextDouble() * 10000e3,
                2 * Math.PI * random.NextDouble(), random.NextDouble() * Math.PI, 2 * Math.PI * random.NextDouble(), 2 * Math.PI * random.NextDouble());
            double rm   = r.magnitude;
            V3     rhat = r.normalized;
            V3     that = V3.Cross(V3.Cross(r, v), r).normalized;
            double vr0  = V3.Dot(v, rhat);
            double vt0  = V3.Dot(v, that);

            V3 dv = ChangeOrbitalElement.ChangePeriapsis(KERBIN_MU, r, v, rm);
            Astro.PeriapsisFromStateVectors(KERBIN_MU, r, v + dv).ShouldEqual(rm, 1e-7);
            (v + dv).ShouldEqual(Math.Max(vt0, Math.Sqrt(KERBIN_MU / rm)) * that, 1e-7);

            dv = ChangeOrbitalElement.ChangePeriapsis(KERBIN_MU, r, v, 0);
            Assert.True(Astro.PeriapsisFromStateVectors(KERBIN_MU, r, v + dv) <= 1e-6 * rm);
            (v + dv).ShouldEqual(vr0 * rhat, 1e-7);
        }

        // ChangeApsis takes a value from 0 to r as a periapsis and any other as an apoapsis
        [Fact]
        private void ChangeApsisRoutesNegativeToApoapsis()
        {
            (V3 r, V3 v) = State(KERBIN_MU, KERBIN_R + 100e3, KERBIN_R + 2000e3, 1);
            ChangeOrbitalElement.ChangeApsis(KERBIN_MU, r, v, -3 * r.magnitude).ShouldEqual(ChangeOrbitalElement.ChangeApoapsis(KERBIN_MU, r, v, -3 * r.magnitude), 1e-12);
            ChangeOrbitalElement.ChangeApsis(KERBIN_MU, r, v, 0.5 * r.magnitude).ShouldEqual(ChangeOrbitalElement.ChangePeriapsis(KERBIN_MU, r, v, 0.5 * r.magnitude), 1e-12);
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

        // Raising the apoapsis exactly at the apoapsis of Kerbin 100 x 20000 km, to 1.1 r: the start is on the axis of the ellipse
        // of the burns that reach it, inside its evolute, so the burn along the axis (prograde, to 317.6 m/s, making r the
        // periapsis) is a saddle, and the cheapest burn (169.7 m/s) is mostly radial, to vr = 168.2 m/s, climbing to the new
        // apoapsis
        [Fact]
        private void RaiseApoapsisAtApoapsis()
        {
            (V3 r, V3 v) = State(KERBIN_MU, KERBIN_R + 100e3, KERBIN_R + 20000e3, Math.PI);
            CheckApoapsis(KERBIN_MU, r, v, 1.1 * r.magnitude);
            V3 dv = ChangeOrbitalElement.ChangeApoapsis(KERBIN_MU, r, v, 1.1 * r.magnitude);
            dv.magnitude.ShouldEqual(169.718, 1e-5);
            V3.Dot(v + dv, r.normalized).ShouldEqual(168.247, 1e-5);
        }

        // At an apsis (mu = 1, r = 1, starts inside the evolutes of the curves) the burn and its mirror image are equally cheap,
        // and the burn heads for the new apsis whatever the sign of the noise in vr0: falling to a lower periapsis, climbing to a
        // higher apoapsis. Further from the apsis it keeps the side of vr0.
        [Theory]
        [InlineData(1e-13, -1)]
        [InlineData(-1e-13, -1)]
        [InlineData(0, -1)]
        [InlineData(1e-6, 1)]
        private void LowerPeriapsisAtApsisHeadsForIt(double vr0, int sign)
        {
            var r = new V3(1, 0, 0);
            var v = new V3(vr0, 1.3, 0);
            CheckPeriapsis(1.0, r, v, 0.9, 1e-9);
            double vr = (v + ChangeOrbitalElement.ChangePeriapsis(1.0, r, v, 0.9)).x;
            Assert.True(sign * vr > 0.1, $"final radial speed {vr}");
        }

        [Theory]
        [InlineData(1e-13, 1)]
        [InlineData(-1e-13, 1)]
        [InlineData(0, 1)]
        [InlineData(-1e-6, -1)]
        private void RaiseApoapsisAtApsisHeadsForIt(double vr0, int sign)
        {
            var r = new V3(1, 0, 0);
            var v = new V3(vr0, 0.6, 0);
            CheckApoapsis(1.0, r, v, 1.1, 1e-9);
            double vr = (v + ChangeOrbitalElement.ChangeApoapsis(1.0, r, v, 1.1)).x;
            Assert.True(sign * vr > 0.1, $"final radial speed {vr}");
        }

        // An apoapsis so far off that k = 1 - r^2/Q^2 overflows when multiplied out: the orbits reaching it are on the escape
        // circle, and the closest one keeps the direction of v
        [Theory]
        [InlineData(1e300)]
        [InlineData(-1e300)]
        private void ChangeApoapsisFarAway(double apR)
        {
            var v = new V3(0.1, 1, 0);
            V3 dv = ChangeOrbitalElement.ChangeApoapsis(1.0, new V3(1, 0, 0), v, apR);
            dv.magnitude.ShouldEqual(Math.Sqrt(2) - Math.Sqrt(1.01), 1e-10);
            (v + dv).ShouldEqual(Math.Sqrt(2) * v.normalized, 1e-7);
        }

        // Near-radial starts (mu = 1, r = 1, vt = 1e-3) to each kind of apsis curve: the hyperbola of a periapsis, the ellipse of an
        // apoapsis above r or below -r, the hyperbola of one between -r and 0 and the line of -r
        [Theory]
        [InlineData(0.5, 0.3)]
        [InlineData(-0.5, 0.3)]
        [InlineData(1.5, 0.01)]
        [InlineData(0.5, 3)]
        [InlineData(-1.2, 3)]
        [InlineData(0.5, -3)]
        [InlineData(2.0, -0.5)]
        [InlineData(0.1, -0.5)]
        [InlineData(0.5, -1)]
        private void ChangeApsisFromNearRadial(double vr, double apsis)
        {
            var r = new V3(1, 0, 0);
            var v = new V3(vr, 1e-3, 0);
            if (apsis > 0 && apsis < 1)
                CheckPeriapsis(1.0, r, v, apsis, 1e-9);
            else
                CheckApoapsis(1.0, r, v, apsis, 1e-9);
        }

        // A radial orbit has no plane, so the burn takes any plane through r
        [Fact]
        private void ChangeApsisFromRadial()
        {
            var r = new V3(0, 2, 0);
            var v = new V3(0, 0.3, 0);
            V3 dv = ChangeOrbitalElement.ChangePeriapsis(1.0, r, v, 2);
            Astro.PeriapsisFromStateVectors(1.0, r, v + dv).ShouldEqual(2, 1e-12);
            // r becomes the periapsis of the circular orbit: the radial speed cancelled and the circular speed added across it
            dv.magnitude.ShouldEqual(Math.Sqrt(0.09 + 0.5), 1e-12);
            dv = ChangeOrbitalElement.ChangeApoapsis(1.0, r, v, 6);
            Astro.ApoapsisFromStateVectors(1.0, r, v + dv).ShouldEqual(6, 1e-9);
        }
    }
}
