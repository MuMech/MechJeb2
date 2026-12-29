/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.ODE;
using MechJebLib.Primitives;
using MechJebLib.TwoBody;
using MechJebLib.Utils;
using MechJebLibTest.FunctionsTests;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;
using Random = System.Random;

namespace MechJebLibTest.TwoBodyTests
{
    public class RussellKeplerTests
    {
        public static IEnumerable<object[]> Seeds()
        {
            for (int i = 0; i <= 500; i++)
                yield return new object[] { i };
        }

        private static (V3 r0, V3 v0, double dt) RandomProblem(int seed, double dtMax)
        {
            var rng = new Random(seed);

            var r0 = new V3(4 * rng.NextDouble() - 2, 4 * rng.NextDouble() - 2, 4 * rng.NextDouble() - 2);
            var v0 = new V3(4 * rng.NextDouble() - 2, 4 * rng.NextDouble() - 2, 4 * rng.NextDouble() - 2);

            return (r0, v0, dtMax * (2 * rng.NextDouble() - 1));
        }

        // for mu = 1 and a periapsis radius of 1
        private static (V3 r, V3 v) StateAt(double ecc, double nu)
        {
            double r = (1 + ecc) / (1 + ecc * Cos(nu));
            return (new V3(r * Cos(nu), r * Sin(nu), 0), new V3(-Sin(nu), ecc + Cos(nu), 0) / Sqrt(1 + ecc));
        }

        // the reference values

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void FromPeriapsis(double ecc, double nu, double _1, double _2, double time)
        {
            (V3 r0, V3 v0) = StateAt(ecc, 0);

            foreach (int sign in new[] { 1, -1 })
            {
                (V3 rExpected, V3 vExpected) = StateAt(ecc, sign * nu);
                (V3 rf, V3 vf) = RussellKepler.Solve(1.0, sign * time, r0, v0, true);
                (V3 rf2, V3 vf2, M3 _, M3 _, M3 _, M3 _) = RussellKepler.Solve2(1.0, sign * time, r0, v0, true);

                rf.ShouldEqual(rExpected, 1e-13);
                vf.ShouldEqual(vExpected, 1e-13);
                rf2.ShouldEqual(rExpected, 1e-13);
                vf2.ShouldEqual(vExpected, 1e-13);
            }
        }

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void ThroughPeriapsis(double ecc, double nu, double _1, double _2, double time)
        {
            (V3 r0, V3 v0) = StateAt(ecc, -nu);
            (V3 rExpected, V3 vExpected) = StateAt(ecc, nu);

            (V3 rf, V3 vf) = RussellKepler.Solve(1.0, 2 * time, r0, v0, true);

            rf.ShouldEqual(rExpected, 1e-9);
            vf.ShouldEqual(vExpected, 1e-9);
        }

        [Theory]
        [InlineData(1e-3)]
        [InlineData(1.0)]
        [InlineData(6.4e6)]
        [InlineData(1.5e11)]
        public void Units(double length)
        {
            // the same orbit, scaled to a different periapsis and mu
            const double MU = 3.986004418e14;
            double time = Sqrt(length * length * length / MU);

            foreach ((double ecc, double nu, double _, double _, double t) in KeplerReference.Rows())
            {
                (V3 r0, V3 v0) = StateAt(ecc, 0);
                (V3 rExpected, V3 vExpected) = StateAt(ecc, nu);

                (V3 rf, V3 vf) = RussellKepler.Solve(MU, t * time, r0 * length, v0 * length / time, true);

                (rf / length).ShouldEqual(rExpected, 1e-12);
                (vf / length * time).ShouldEqual(vExpected, 1e-12);
            }
        }

        // against itself and against integrating the equations of motion

        [Theory]
        [MemberData(nameof(Seeds))]
        public void RandomForwardAndBack(int seed)
        {
            (V3 r0, V3 v0, double dt) = RandomProblem(seed, 20);

            (V3 rf, V3 vf) = RussellKepler.Solve(1.0, dt, r0, v0, true);
            (V3 rp, V3 vp) = RussellKepler.Solve(1.0, -dt, rf, vf, true);

            rp.ShouldEqual(r0, 1e-8);
            vp.ShouldEqual(v0, 1e-8);

            (V3 rf2, V3 vf2, M3 _, M3 _, M3 _, M3 _) = RussellKepler.Solve2(1.0, dt, r0, v0, true);

            rf2.ShouldEqual(rf, 1e-10);
            vf2.ShouldEqual(vf, 1e-10);
        }

        private static void KeplerRhs(Vec yin, double x, Vec dyout)
        {
            var r = new V3(yin[0], yin[1], yin[2]);
            var v = new V3(yin[3], yin[4], yin[5]);

            dyout.Set(0, v);
            dyout.Set(3, -r / (r.sqrMagnitude * r.magnitude));
        }

        private static void CompareToIntegrator(AbstractRungeKutta solver, int seed)
        {
            solver.Rtol = 1e-10;
            solver.Atol = 1e-10;
            solver.Hmin = EPS;
            solver.ThrowOnMaxEvals = true;
            solver.MaxEvals = 12000;

            (V3 r0, V3 v0, double dt) = RandomProblem(seed, 5);

            (double _, double _, double _, double _, double _, double _, double l) = Astro.KeplerianFromStateVectors(1.0, r0, v0);

            // RK methods have issue with small SLRs
            if (l < 0.1)
                return;

            (V3 rf, V3 vf) = RussellKepler.Solve(1.0, dt, r0, v0, true);

            using var y0 = Vec.Rent(6);
            using var yf = Vec.Rent(6);

            y0.Set(0, r0);
            y0.Set(3, v0);

            try
            {
                solver.Solve(KeplerRhs, y0, yf, 0, dt);
            }
            catch (ArgumentException) // sometimes RK method still throws
            {
                return;
            }

            rf.ShouldEqual(yf.Get(0), 1e-7);
            vf.ShouldEqual(yf.Get(3), 1e-7);
        }

        [Theory]
        [MemberData(nameof(Seeds))]
        public void RandomComparedToDP5(int seed) => CompareToIntegrator(new DP5(), seed);

        [Theory]
        [MemberData(nameof(Seeds))]
        public void RandomComparedToTsit5(int seed) => CompareToIntegrator(new Tsit5(), seed);

        // the STM

        private static void CheckStm(double mu, double dt, V3 r0, V3 v0, double tol)
        {
            (V3 rf, V3 vf, M3 a, M3 b, M3 c, M3 d) = RussellKepler.Solve2(mu, dt, r0, v0, true);

            // moving the initial state along the orbit moves the final one along it by the same time
            V3 a0 = -mu / (r0.sqrMagnitude * r0.magnitude) * r0;
            V3 af = -mu / (rf.sqrMagnitude * rf.magnitude) * rf;
            (a * v0 + b * a0).ShouldEqual(vf, tol);
            (c * v0 + d * a0).ShouldEqual(af, tol);

            // Scaling the orbit by k, the velocities by k^-1/2 and the times by k^3/2 gives another orbit.  Unlike the other checks
            // this one changes the energy, so it sees the terms which grow with the number of revolutions.
            (a * r0 - 0.5 * (b * v0)).ShouldEqual(rf - 1.5 * dt * vf, tol);
            (c * r0 - 0.5 * (d * v0)).ShouldEqual(-0.5 * vf - 1.5 * dt * af, tol);

            // it is symplectic
            M3 ac = a.transpose * c;
            M3 bd = b.transpose * d;
            ac.ShouldEqual(ac.transpose, tol);
            bd.ShouldEqual(bd.transpose, tol);
            (a.transpose * d - c.transpose * b).ShouldEqual(M3.identity, tol);
        }

        // central finite differences of Solve()
        private static void CheckStmWithFiniteDifferences(double mu, double dt, V3 r0, V3 v0, double tol = 1e-6, double h = 1e-6)
        {
            (V3 _, V3 _, M3 a, M3 b, M3 c, M3 d) = RussellKepler.Solve2(mu, dt, r0, v0, true);

            for (int j = 0; j < 3; j++)
            {
                V3 dx = V3.zero;
                dx[j] = h;

                (V3 rp, V3 vp) = RussellKepler.Solve(mu, dt, r0 + dx, v0, true);
                (V3 rm, V3 vm) = RussellKepler.Solve(mu, dt, r0 - dx, v0, true);
                a.GetColumn(j).ShouldEqual((rp - rm) / (2 * h), tol);
                c.GetColumn(j).ShouldEqual((vp - vm) / (2 * h), tol);

                (rp, vp) = RussellKepler.Solve(mu, dt, r0, v0 + dx, true);
                (rm, vm) = RussellKepler.Solve(mu, dt, r0, v0 - dx, true);
                b.GetColumn(j).ShouldEqual((rp - rm) / (2 * h), tol);
                d.GetColumn(j).ShouldEqual((vp - vm) / (2 * h), tol);
            }
        }

        public static IEnumerable<object[]> StmProblems()
        {
            var r = new V3(1, 0, 0);

            yield return new object[] { 3 * PI / 4, r, new V3(0, 1, 0) };             // circular
            yield return new object[] { 3 * PI / 4, r, new V3(0, -1, 0) };            // retrograde
            yield return new object[] { 3 * PI / 4, r, new V3(0, 0, 1) };             // polar
            yield return new object[] { 2.0, r, new V3(0, 1.2, 0) };                  // ellipse
            yield return new object[] { 2.0, r, new V3(0, 0.9, 0.3) };                // inclined
            yield return new object[] { -2.0, r, new V3(0.2, 0.9, 0.3) };             // backwards
            yield return new object[] { 2.0, r, new V3(0, SQRT2, 0) };                // parabola
            yield return new object[] { 2.0, r, new V3(0, SQRT2 * (1 - 1e-9), 0) };   // ellipse close to it
            yield return new object[] { 2.0, r, new V3(0, SQRT2 * (1 + 1e-9), 0) };   // hyperbola close to it
            yield return new object[] { 2.0, r, new V3(0, 1.5, 0) };                  // hyperbola
            yield return new object[] { 2.0, r, new V3(0, 1.4, 0.3) };                // inclined
            yield return new object[] { 20.0, r, new V3(0.1, 1.0, 0.2) };             // 3 revs
            yield return new object[] { -70.0, r, new V3(0.1, 1.0, 0.2) };            // 11 revs, backwards
        }

        [Theory]
        [MemberData(nameof(StmProblems))]
        public void Stm(double dt, V3 r0, V3 v0)
        {
            CheckStmWithFiniteDifferences(1.0, dt, r0, v0);
            CheckStm(1.0, dt, r0, v0, 1e-10);
        }

        [Theory]
        [MemberData(nameof(Seeds))]
        public void RandomStm(int seed)
        {
            (V3 r0, V3 v0, double dt) = RandomProblem(seed, 20);

            // the STM is large close to a collision, and its products cancel
            if (V3.Cross(r0, v0).sqrMagnitude < 0.1)
                return;

            CheckStm(1.0, dt, r0, v0, 1e-7);
        }

        [Fact]
        public void StmUnits()
        {
            const double MU = 3.986004418e14;
            const double LENGTH = 7e6;
            double time = Sqrt(LENGTH * LENGTH * LENGTH / MU);

            var r0 = new V3(1, 0.1, -0.2);
            var v0 = new V3(0.1, 1.0, 0.2);

            (V3 _, V3 _, M3 a, M3 b, M3 c, M3 d) = RussellKepler.Solve2(1.0, 2.0, r0, v0);
            (V3 _, V3 _, M3 a2, M3 b2, M3 c2, M3 d2) = RussellKepler.Solve2(MU, 2.0 * time, r0 * LENGTH, v0 * LENGTH / time);

            a2.ShouldEqual(a, 1e-13);
            (b2 / time).ShouldEqual(b, 1e-13);
            (c2 * time).ShouldEqual(c, 1e-13);
            d2.ShouldEqual(d, 1e-13);
        }

        [Fact]
        public void DualTimeOfFlight()
        {
            var r0 = new V3(1, 0.1, -0.2);
            var v0 = new V3(0.1, 1.0, 0.2);
            const double H = 1e-5;

            (V3 rf, V3 vf) = RussellKepler.Solve(1.0, 2.0, r0, v0);
            (DualV3 rd, DualV3 vd) = RussellKepler.Solve(1.0, new Dual(2.0, 3.0), r0, v0);

            Assert.Equal(rf, rd.M);
            Assert.Equal(vf, vd.M);

            (V3 rp, V3 vp) = RussellKepler.Solve(1.0, 2.0 + H, r0, v0);
            (V3 rm, V3 vm) = RussellKepler.Solve(1.0, 2.0 - H, r0, v0);

            rd.D.ShouldEqual(3.0 * (rp - rm) / (2 * H), 1e-9);
            vd.D.ShouldEqual(3.0 * (vp - vm) / (2 * H), 1e-9);
        }

        [Fact]
        public void ZeroTimeOfFlight()
        {
            var r0 = new V3(1, 0.1, -0.2);
            var v0 = new V3(0.1, 1.0, 0.2);

            (V3 rf, V3 vf, M3 a, M3 b, M3 c, M3 d) = RussellKepler.Solve2(1.0, 0.0, r0, v0, true);

            rf.ShouldEqual(r0, 4 * EPS);
            vf.ShouldEqual(v0, 4 * EPS);
            a.ShouldEqual(M3.identity, 4 * EPS);
            b.ShouldEqual(M3.zero, 4 * EPS);
            c.ShouldEqual(M3.zero, 4 * EPS);
            d.ShouldEqual(M3.identity, 4 * EPS);
        }

        // failures

        [Fact]
        public void OutOfIterationsOnlyFailsWithStrict()
        {
            // There is no known orbit which does this from the usual initial guess.
            RussellKeplerRoot.SolveFromGuess(0, 0.5, 1.0, 100, false).ShouldBeFinite();
            Assert.Throws<ConvergenceException>(() => RussellKeplerRoot.SolveFromGuess(0, 0.5, 1.0, 100, true));
        }

        [Fact]
        public void NonFiniteIterateAlwaysFails()
        {
            Assert.Throws<InvalidOperationException>(() => RussellKeplerRoot.SolveFromGuess(0, 0.5, 1.0, 1e6, false));
            Assert.Throws<InvalidOperationException>(() => RussellKeplerRoot.SolveFromGuess(0, 0.5, 1.0, 1e6, true));
        }

        public static IEnumerable<object[]> UnusableInputs()
        {
            var r = new V3(1, 0, 0);
            var v = new V3(0, 1, 0);
            var nan = new V3(double.NaN, 0, 0);
            var inf = new V3(double.PositiveInfinity, 0, 0);

            yield return new object[] { double.NaN, 1.0, r, v };
            yield return new object[] { 0.0, 1.0, r, v };
            yield return new object[] { -1.0, 1.0, r, v };
            yield return new object[] { 1.0, double.NaN, r, v };
            yield return new object[] { 1.0, double.PositiveInfinity, r, v };
            yield return new object[] { 1.0, double.NegativeInfinity, r, v };
            yield return new object[] { 1.0, double.PositiveInfinity, r, 2 * v };
            yield return new object[] { 1.0, 1.0, nan, v };
            yield return new object[] { 1.0, 1.0, inf, v };
            yield return new object[] { 1.0, 1.0, V3.zero, v };
            yield return new object[] { 1.0, 1.0, r, nan };
            yield return new object[] { 1.0, 1.0, r, inf };
        }

        [Theory]
        [MemberData(nameof(UnusableInputs))]
        public void UnusableInputFails(double mu, double tau, V3 ri, V3 vi)
        {
            foreach (bool strict in new[] { false, true })
            {
                Assert.Throws<InvalidOperationException>(() => RussellKepler.Solve(mu, tau, ri, vi, strict));
                Assert.Throws<InvalidOperationException>(() => RussellKepler.Solve(mu, new Dual(tau, 1.0), ri, vi, strict));
                Assert.Throws<InvalidOperationException>(() => RussellKepler.Solve2(mu, tau, ri, vi, strict));
            }
        }
    }
}
