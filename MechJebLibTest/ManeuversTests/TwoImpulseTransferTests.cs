/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Lambert;
using MechJebLib.Maneuvers;
using MechJebLib.Primitives;
using MechJebLib.TwoBody;
using Xunit;
using static System.Math;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.ManeuversTests
{
    public class TwoImpulseTransferTests
    {
        public static IEnumerable<object[]> Seeds()
        {
            for (int i = 0; i < 50; i++)
                yield return new object[] { i };
        }

        private static (V3 r, V3 v) Circular(double mu, double radius, double angle) =>
            (new V3(radius * Cos(angle), radius * Sin(angle), 0), Sqrt(mu / radius) * new V3(-Sin(angle), Cos(angle), 0));

        // the search can reach a transfer of nearly a whole revolution, whose ends are too close together for Russell
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(100)]
        [InlineData(1000)]
        [InlineData(10000)]
        private void OrbitsOfNearlyTheSameSize(double radiusDifference)
        {
            const double MU = 3.5316e12;

            for (int i = 0; i < 36; i++)
            {
                (V3 r1, V3 v1) = Circular(MU, 800e3, 0);
                (V3 r2, V3 v2) = Circular(MU, 800e3 + radiusDifference, (i + 0.5) * 10 * Deg2Rad(1));

                (V3 dv1, double dt1, V3 _, double dt2) = TwoImpulseTransfer.NextManeuver(MU, r1, v1, r2, v2, coplanar: false);

                (V3 rburn, V3 vburn) = Shepperd.Solve(MU, dt1, r1, v1);
                (V3 rarrival, V3 _) = Shepperd.Solve(MU, dt2 - dt1, rburn, vburn + dv1);
                (V3 rtarget, V3 _) = Shepperd.Solve(MU, dt2, r2, v2);

                Assert.True(dt1 > 0);
                Assert.InRange((rarrival - rtarget).magnitude, 0, 1);
            }
        }

        // the window search steps by the synodic period of the target turned into the chaser's plane, not of the retrograde target
        [Theory]
        [InlineData(1.01)]
        [InlineData(1.05)]
        private void CoplanarRetrogradeTargetFindsAWindow(double ratio)
        {
            const double R1 = 1.5;
            double r2 = R1 * ratio;
            for (int k = 0; k < 24; k++)
            {
                double phase = 2 * PI * k / 24;
                var r1v = new V3(R1, 0, 0);
                var v1v = new V3(0, Sqrt(1.0 / R1), 0);
                var r2v = new V3(r2 * Cos(phase), r2 * Sin(phase), 0);
                var v2v = new V3(Sqrt(1.0 / r2) * Sin(phase), -Sqrt(1.0 / r2) * Cos(phase), 0);

                (V3 _, double dt1, V3 _, double _) = TwoImpulseTransfer.NextManeuver(1.0, r1v, v1v, r2v, v2v, coplanar: true);

                Assert.True(dt1 > 0);
            }
        }

        [Fact]
        private void HyperbolicTarget()
        {
            const double MU = 3.5316e12;

            (V3 r1, V3 v1) = Circular(MU, 800e3, 0);
            (V3 r2, V3 v2) = Circular(MU, 900e3, 1);
            v2 *= 1.6;

            (V3 dv1, double dt1, V3 _, double dt2) = TwoImpulseTransfer.NextManeuver(MU, r1, v1, r2, v2, coplanar: false);

            (V3 rburn, V3 vburn) = Shepperd.Solve(MU, dt1, r1, v1);
            (V3 rarrival, V3 _) = Shepperd.Solve(MU, dt2 - dt1, rburn, vburn + dv1);
            (V3 rtarget, V3 _) = Shepperd.Solve(MU, dt2, r2, v2);

            Assert.InRange((rarrival - rtarget).magnitude, 0, 1);
        }

        [Theory]
        [MemberData(nameof(Seeds))]
        private void HohmannTest(int seed)
        {
            var random = new Random(seed);

            // construct some random circular coplanar hohmann transfers
            double mu = random.NextDouble() * 10 + 1;

            // construct a random circular orbit
            var r1 = new V3(4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2);
            var v1 = new V3(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5);
            v1 = (v1 - V3.Dot(r1.normalized, v1) * r1.normalized).normalized * Astro.CircularVelocity(mu, r1.magnitude);

            // construct another random circular coplanar orbit
            var h1 = V3.Cross(r1, v1);
            var r2 = new V3(4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2, 4 * random.NextDouble() - 2);
            r2 -= V3.Dot(h1.normalized, r2) * h1.normalized;
            V3 v2 = V3.Cross(h1, r2).normalized * Astro.CircularVelocity(mu, r2.magnitude);

            // this algorithm has issues with very large (normalized) synodic periods
            var scale = Scale.Create(mu, Sqrt(r1.magnitude * r2.magnitude));
            double synodicPeriod = Astro.SynodicPeriod(mu, r1, v1, r2, v2) / scale.TimeScale;
            if (synodicPeriod > 1000)
                return;

            (V3 dv1, double dt1, V3 dv2, double dt2) = TwoImpulseTransfer.NextManeuver(mu, r1, v1, r2, v2);

            (double dv1Hoh, double dv2Hoh, double ttHoh, double _) = Astro.HohmannTransferParameters(mu, r1, r2);

            dv1.magnitude.ShouldEqual(Abs(dv1Hoh), 1e-6);
            dv2.magnitude.ShouldEqual(Abs(dv2Hoh), 1e-6);
            (dt2 - dt1).ShouldEqual(ttHoh, 1e-3);

            (V3 rburn1, V3 vburn1) = Shepperd.Solve(mu, dt1, r1, v1);
            (V3 rburn2, V3 vburn2) = Shepperd.Solve(mu, dt2 - dt1, rburn1, vburn1 + dv1);
            (V3 rf, V3 vf) = Shepperd.Solve(mu, dt2, r2, v2);

            rf.ShouldEqual(rburn2, 1e-6);
            vf.ShouldEqual(vburn2 + dv2, 1e-6);
        }

        [Fact]
        private void GeoTestFixed()
        {
            double mu = 3.986004418e+14;
            var r1 = new V3(5673188.62234991, 1106269.57811856, 3093900.30098098);
            var v1 = new V3(-1154.38931594925, 7685.58250511721, -631.330049272638);

            double nu = 3.24639265358979;
            (V3 r2, V3 v2) = Astro.StateVectorsFromKeplerian(mu, 42164000, 0, 0, 0, 0, nu);

            (V3 dv1, double dt1, V3 dv2, double dt2) = TwoImpulseTransfer.NextManeuver(mu, r1, v1, r2, v2, coplanar: false);
            // dt2 is from now, like dt1: the transfer meets the target there
            (V3 rburn1, V3 vburn1) = Shepperd.Solve(mu, dt1, r1, v1);
            (V3 rburn2, V3 vburn2) = Shepperd.Solve(mu, dt2 - dt1, rburn1, vburn1 + dv1);
            (V3 rf, V3 vf) = Shepperd.Solve(mu, dt2, r2, v2);
            // in metres and m/s: a component near zero can't be compared relatively
            Assert.True((rf - rburn2).magnitude < 1e-2, $"misses the target by {(rf - rburn2).magnitude} m");
            Assert.True((vf - (vburn2 + dv2)).magnitude < 1e-3, $"misses the target's velocity by {(vf - (vburn2 + dv2)).magnitude} m/s");
            double inc = Astro.IncFromStateVectors(rburn1, vburn1 + dv1);

            dv1.magnitude.ShouldEqual(2484.20137552452, 1e-4);
            dv2.magnitude.ShouldEqual(1793.10206031673, 1e-4);
            dt1.ShouldEqual(1177.74844650851, 1e-4);
            inc.ShouldEqual(Deg2Rad(26.440413305834294), 1e-4);
            dt2.ShouldEqual(20098.223757535023, 1e-4);
        }

        [Fact]
        private void GeoTestFree()
        {
            double mu = 3.986004418e+14;
            var r1 = new V3(5673188.62234991, 1106269.57811856, 3093900.30098098);
            var v1 = new V3(-1154.38931594925, 7685.58250511721, -631.330049272638);

            (V3 r2, V3 v2) = Astro.StateVectorsFromKeplerian(mu, 42164000, 0, 0, 0, 0, 0);

            (V3 dv1, double dt1, V3 dv2, double dt2) = TwoImpulseTransfer.NextManeuver(mu, r1, v1, r2, v2, coplanar: false, rendezvous: false);
            // without a rendezvous the transfer reaches the target's orbit, not the target, at dt2 (from now, like dt1)
            (V3 rburn1, V3 vburn1) = Shepperd.Solve(mu, dt1, r1, v1);
            (V3 rburn2, V3 vburn2) = Shepperd.Solve(mu, dt2 - dt1, rburn1, vburn1 + dv1);
            rburn2.magnitude.ShouldEqual(42164000, 1e-6);
            Astro.EccFromStateVectors(mu, rburn2, vburn2 + dv2).ShouldEqual(0, 1e-6);
            double inc = Astro.IncFromStateVectors(rburn1, vburn1 + dv1);

            dv1.magnitude.ShouldEqual(2484.20137552452, 1e-4);
            dv2.magnitude.ShouldEqual(1793.10206031673, 1e-4);
            dt1.ShouldEqual(1177.74844650851, 1e-3);
            inc.ShouldEqual(Deg2Rad(26.440413305834294), 1e-4);
            dt2.ShouldEqual(20097.46881536536, 1e-3);
        }

        private const double KERBIN_MU = 3.5316e12;

        private static double RendezvousCost(double mu, V3 r1, V3 v1, V3 r2, V3 v2, double dt, double tt)
        {
            (V3 rburn, V3 vburn) = Shepperd.Solve(mu, dt, r1, v1);
            (V3 rarrival, V3 varrival) = Shepperd.Solve(mu, dt + tt, r2, v2);
            (V3 vi, V3 vf) = Russell.Solve(mu, rburn, rarrival, tt, TransferGeometry.Prograde, 0, V3.Cross(rburn, vburn));
            return (vi - vburn).magnitude + (varrival - vf).magnitude;
        }

        private static (double x, double y, double f) NelderMead(Func<double, double, double> f, double x0, double y0, double dx, double dy)
        {
            double[] xs = { x0, x0 + dx, x0 };
            double[] ys = { y0, y0, y0 + dy };
            double[] fs = { f(xs[0], ys[0]), f(xs[1], ys[1]), f(xs[2], ys[2]) };
            int[] order = { 0, 1, 2 };

            for (int iter = 0; iter < 2000; iter++)
            {
                Array.Sort(order, (p, q) => fs[p].CompareTo(fs[q]));
                int lo = order[0], mid = order[1], hi = order[2];
                if (Abs(xs[hi] - xs[lo]) + Abs(xs[mid] - xs[lo]) < 1e-12 * (Abs(xs[lo]) + dx) &&
                    Abs(ys[hi] - ys[lo]) + Abs(ys[mid] - ys[lo]) < 1e-12 * (Abs(ys[lo]) + dy))
                    break;

                double cx = (xs[lo] + xs[mid]) / 2, cy = (ys[lo] + ys[mid]) / 2;
                double rx = 2 * cx - xs[hi], ry = 2 * cy - ys[hi];
                double fr = f(rx, ry);
                if (fr < fs[lo])
                {
                    double ex = 3 * cx - 2 * xs[hi], ey = 3 * cy - 2 * ys[hi];
                    double fe = f(ex, ey);
                    (xs[hi], ys[hi], fs[hi]) = fe < fr ? (ex, ey, fe) : (rx, ry, fr);
                }
                else if (fr < fs[mid])
                {
                    (xs[hi], ys[hi], fs[hi]) = (rx, ry, fr);
                }
                else
                {
                    double kx = (cx + xs[hi]) / 2, ky = (cy + ys[hi]) / 2;
                    double fk = f(kx, ky);
                    if (fk < fs[hi])
                    {
                        (xs[hi], ys[hi], fs[hi]) = (kx, ky, fk);
                    }
                    else
                    {
                        foreach (int p in new[] { mid, hi })
                        {
                            xs[p] = (xs[p] + xs[lo]) / 2;
                            ys[p] = (ys[p] + ys[lo]) / 2;
                            fs[p] = f(xs[p], ys[p]);
                        }
                    }
                }
            }

            Array.Sort(order, (p, q) => fs[p].CompareTo(fs[q]));
            return (xs[order[0]], ys[order[0]], fs[order[0]]);
        }

        // The cheapest rendezvous (no lag, with capture) that burns between now and dtEnd and arrives at most ttMax later: the
        // local minima of a fine grid, each refined by Nelder-Mead.  A minimum on dt = 0 is a slope that goes on down into
        // the past, not a window, and is left out.
        private static double CheapestWindow(double mu, V3 r1, V3 v1, V3 r2, V3 v2, double dtEnd, double ttMax)
        {
            const int NTT = 120;

            double period = Min(Astro.PeriodFromStateVectors(mu, r1, v1), Astro.PeriodFromStateVectors(mu, r2, v2));
            int ndt = Max((int)Ceiling(dtEnd / Max(period / 48, dtEnd / 4000)), 1);
            double hdt = dtEnd / ndt;
            double htt = ttMax / NTT;

            double[,] grid = new double[ndt + 1, NTT + 1];
            for (int i = 0; i <= ndt; i++)
            for (int j = 1; j <= NTT; j++)
                grid[i, j] = RendezvousCost(mu, r1, v1, r2, v2, i * hdt, j * htt);

            var minima = new List<(double cost, double dt, double tt)>();
            for (int i = 0; i <= ndt; i++)
            for (int j = 1; j <= NTT; j++)
            {
                bool minimum = true;
                for (int di = -1; di <= 1; di++)
                for (int dj = -1; dj <= 1; dj++)
                    if (i + di >= 0 && i + di <= ndt && j + dj >= 1 && j + dj <= NTT && grid[i + di, j + dj] < grid[i, j])
                        minimum = false;
                if (minimum)
                    minima.Add((grid[i, j], i * hdt, j * htt));
            }

            minima.Sort((a, b) => a.cost.CompareTo(b.cost));

            // clamped into the box, so that a minimum on its edge lands on it exactly
            double F(double dt, double tt) => RendezvousCost(mu, r1, v1, r2, v2, Clamp(dt, 0, dtEnd), Clamp(tt, 1e-9 * ttMax, ttMax));

            double best = double.PositiveInfinity;
            for (int k = 0; k < Min(20, minima.Count); k++)
            {
                (_, double dt, double tt) = minima[k];
                double c = 0;
                for (int restart = 0; restart < 3; restart++)
                {
                    (dt, tt, c) = NelderMead(F, dt, tt, hdt, htt);
                    dt = Clamp(dt, 0, dtEnd);
                    tt = Clamp(tt, 1e-9 * ttMax, ttMax);
                }

                if (dt > 1e-6 * period && c < best)
                    best = c;
            }

            return best;
        }

        private static (V3 r, V3 v) KerbinOrbit(double periapsis, double ecc, double inc, double lan, double argp, double nu) =>
            Astro.StateVectorsFromKeplerian(KERBIN_MU, periapsis * (1 + ecc), ecc, Deg2Rad(inc), Deg2Rad(lan), Deg2Rad(argp), Deg2Rad(nu));

        // near-circular low Kerbin orbit to a station at 0.99 to 1.08 times its radius, up to 0.2 degree apart
        private static (V3 r1, V3 v1, V3 r2, V3 v2) StationCase(int seed)
        {
            var random = new Random(seed);
            double a1 = 670e3 + 200e3 * random.NextDouble();
            double a2 = a1 * (0.99 + 0.09 * random.NextDouble());
            double inc = 5 * random.NextDouble();
            double lan = 360 * random.NextDouble();
            double e1 = 0.005 * random.NextDouble();
            double e2 = 0.005 * random.NextDouble();
            (V3 r1, V3 v1) = KerbinOrbit(a1 * (1 - e1), e1, inc, lan, 360 * random.NextDouble(), 360 * random.NextDouble());
            (V3 r2, V3 v2) = KerbinOrbit(a2 * (1 - e2), e2, inc + 0.2 * random.NextDouble(), lan + 0.2 * random.NextDouble(),
                360 * random.NextDouble(), 360 * random.NextDouble());
            return (r1, v1, r2, v2);
        }

        // elliptic to elliptic around Kerbin: eccentricities up to 0.2, periapses from 670 to 2,170 km, up to half a degree apart
        private static (V3 r1, V3 v1, V3 r2, V3 v2) EllipticCase(int seed)
        {
            var random = new Random(seed);
            double inc = 5 * random.NextDouble();
            double lan = 360 * random.NextDouble();
            double pe1 = 670e3 + 1500e3 * random.NextDouble();
            double pe2 = 670e3 + 1500e3 * random.NextDouble();
            double e1 = 0.2 * random.NextDouble();
            double e2 = 0.2 * random.NextDouble();
            (V3 r1, V3 v1) = KerbinOrbit(pe1, e1, inc, lan, 360 * random.NextDouble(), 360 * random.NextDouble());
            (V3 r2, V3 v2) = KerbinOrbit(pe2, e2, inc + 0.5 * random.NextDouble(), lan + 0.5 * random.NextDouble(),
                360 * random.NextDouble(), 360 * random.NextDouble());
            return (r1, v1, r2, v2);
        }

        // The transfer the Maneuver Planner's default and the rendezvous autopilot ask for, checked to meet the target: its
        // cost, its burn time, the Hohmann time, and the cheapest window that burns no later, with transfers of up to 5
        // Hohmann times.
        private static (double cost, double cheapest, double dt1, double tH) PlannerTransfer(double mu, V3 r1, V3 v1, V3 r2, V3 v2,
            bool coplanar = false)
        {
            (V3 dv1, double dt1, V3 dv2, double dt2) =
                TwoImpulseTransfer.NextManeuver(mu, r1, v1, r2, v2, lagTime: 0, coplanar: coplanar, rendezvous: true, capture: true);

            Assert.True(dt1 > 0);

            (V3 rburn, V3 vburn) = Shepperd.Solve(mu, dt1, r1, v1);
            (V3 rarrival, V3 varrival) = Shepperd.Solve(mu, dt2 - dt1, rburn, vburn + dv1);
            (V3 rtarget, V3 vtarget) = Shepperd.Solve(mu, dt2, r2, v2);
            if (!coplanar)
            {
                Assert.InRange((rarrival - rtarget).magnitude / rtarget.magnitude, 0, 1e-5);
                Assert.InRange((varrival + dv2 - vtarget).magnitude / vtarget.magnitude, 0, 1e-5);
            }

            (_, _, double tH, _) = Astro.HohmannTransferParameters(mu, r1, r2);
            double cheapest = CheapestWindow(mu, r1, v1, r2, v2, dt1, 5 * tH);

            return (dv1.magnitude + dv2.magnitude, cheapest, dt1, tH);
        }

        // a single search from the Hohmann time goes to a long eccentric transfer that costs 0.627 at 2.60 Hohmann times,
        // past a window at 2.55 that costs 0.181
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        private void EllipticTargetTakesTheCheaperEarlierWindow(bool coplanar)
        {
            var r1 = new V3(1.3800016581968089, -0.51827367929412327, 0);
            var v1 = new V3(0.28957597858712691, 0.771050791482341, 0);
            var r2 = new V3(0.690042252501047, -0.90513138524021164, 0);
            var v2 = new V3(0.66077911273072532, 0.56620169959902134, 0);

            (double cost, double cheapest, double dt1, double tH) = PlannerTransfer(1.0, r1, v1, r2, v2, coplanar);

            Print($"{cost} at {dt1 / tH} tH, cheapest window up to then {cheapest}");
            Assert.InRange(cost, 0, 0.19);
            Assert.InRange(dt1 / tH, 2.5, 2.6);
            Assert.InRange(cost, 0, cheapest * 1.02);
        }

        // nearly the same radius: a single search goes to a window 16 Hohmann times away that costs 103 m/s, past one at 6
        // that costs 10 m/s
        [Fact]
        private void StationTakesTheCheaperEarlierWindow()
        {
            (V3 r1, V3 v1, V3 r2, V3 v2) = StationCase(45);

            (double cost, double cheapest, double dt1, double tH) = PlannerTransfer(KERBIN_MU, r1, v1, r2, v2);

            Print($"{cost} m/s at {dt1 / tH} tH, cheapest window up to then {cheapest} m/s");
            Assert.InRange(cost, 0, 11);
            Assert.InRange(dt1 / tH, 0, 6.1);
            Assert.InRange(cost, 0, cheapest * 1.02);
        }

        // Against the cheapest window a fine grid finds at or before the burn: no transfer much dearer, and only rarely one a
        // few percent dearer, where a shallow window lies in a long valley or the burn is hundreds of orbits away, which the
        // scan covers coarsely.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        private void NoMuchCheaperWindowBeforeTheBurn(int kind)
        {
            const int CASES = 40;

            int dearer = 0;
            for (int seed = 0; seed < CASES; seed++)
            {
                (V3 r1, V3 v1, V3 r2, V3 v2) = kind == 0 ? StationCase(seed) : EllipticCase(seed);

                (double cost, double cheapest, double dt1, double tH) = PlannerTransfer(KERBIN_MU, r1, v1, r2, v2);

                Print($"seed {seed}: {cost:F2} m/s at {dt1 / tH:F2} tH, cheapest window up to then {cheapest:F2} m/s, {cost / cheapest:F3}");
                Assert.InRange(cost, 0, cheapest * 1.15);
                if (cost > cheapest * 1.02)
                    dearer++;
            }

            Assert.InRange(dearer, 0, 2);
        }
    }
}
