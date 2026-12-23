/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.PSG.Terminal;
using Xunit;
using static System.Math;

namespace MechJebLibTest.PSGTests
{
    // Kepler4, Kepler4Argp and Kepler5 in normalized units (mu = 1), see PSG-10, and the periapsis insertion of nearly
    // circular Kepler targets (CircularTargets).
    public class KeplerTerminalTests
    {
        private static double[] Evaluate(ITerminal terminal, V3 r, V3 v, out double[,] jac)
        {
            double[] x = { r.x, r.y, r.z, v.x, v.y, v.z };
            double[] f = new double[terminal.NumConstraints];
            alglib.sparsecreatecrsempty(x.Length, out alglib.sparsematrix j);

            int ci = 0;
            terminal.Constraints(x, (0, 1, 2), (3, 4, 5), f, j, ref ci);

            ci.ShouldEqual(terminal.NumConstraints);

            jac = new double[f.Length, x.Length];
            for (int i = 0; i < f.Length; i++)
            for (int k = 0; k < x.Length; k++)
                jac[i, k] = alglib.sparseget(j, i, k);

            return f;
        }

        private static (V3 r, V3 v) State(double sma, double ecc, double inc, double lan, double argp, double nu) =>
            Astro.StateVectorsFromKeplerian(1.0, sma * (1 - ecc * ecc), ecc, inc, lan, argp, nu);

        // the least eccentric targets that keep the Kepler rows, below CircularTargets.CIRCULAR_ECC they insert at the periapsis
        private const double JUST_ELLIPTICAL = 2e-3;

        // nearly circular through hyperbolic, prograde, polar and retrograde (h along +z, in the equator, and along -z)
        public static IEnumerable<object[]> Kepler5Targets()
        {
            var targets = new[]
            {
                new[] { 1, 0.1, 0.5, 1.0, 2.0 },
                new[] { 1, 0.1, 0, 1.0, 2.0 },
                new[] { 1, 0.1, PI, 1.0, 2.0 },
                new[] { 1, 0.1, PI / 2, 1.0, 2.0 },
                new[] { 1, JUST_ELLIPTICAL, 0.5, 1.0, 2.0 },
                new[] { 1, 0.9, 0.5, 1.0, 2.0 },
                new[] { -2, 1.5, 0.5, 1.0, 2.0 },
                new[] { 1.3, 0.2391, 0.4993, 4.712, 1.6625 }
            };

            foreach (double[] t in targets)
            foreach (double nu in new[] { 0, 1.0, -2.0, 3.0 })
            {
                // keep hyperbolic states well inside the asymptotes
                if (1 + t[1] * Cos(nu) < 0.1)
                    continue;

                yield return new object[] { t[0], t[1], t[2], t[3], t[4], nu };
            }
        }

        [Theory]
        [MemberData(nameof(Kepler5Targets))]
        public void Kepler5ConstraintsVanishOnTheTargetOrbit(double sma, double ecc, double inc, double lan, double argp, double nu)
        {
            var terminal = new Kepler5(sma, ecc, inc, lan, argp);
            (V3 r, V3 v) = State(sma, ecc, inc, lan, argp, nu);

            double[] f = Evaluate(terminal, r, v, out _);

            f.Length.ShouldEqual(5);
            foreach (double fi in f)
                fi.ShouldBeZero(1e-14);
        }

        // the PSG-10 regression: with all three components of e - eT the six rows were always rank 5
        [Theory]
        [MemberData(nameof(Kepler5Targets))]
        public void Kepler5JacobianHasFullRowRank(double sma, double ecc, double inc, double lan, double argp, double nu)
        {
            var terminal = new Kepler5(sma, ecc, inc, lan, argp);
            (V3 r, V3 v) = State(sma, ecc, inc, lan, argp, nu);

            Evaluate(terminal, r, v, out double[,] jac);

            alglib.rmatrixsvd(jac, 5, 6, 0, 0, 2, out double[] w, out _, out _);

            w[4].ShouldBeGreaterThan(1e-2);
        }

        [Theory]
        [MemberData(nameof(Kepler5Targets))]
        public void Kepler5JacobianMatchesFiniteDifferences(double sma, double ecc, double inc, double lan, double argp, double nu)
        {
            (V3 r, V3 v) = State(sma, ecc, inc, lan, argp, nu);

            JacobianMatchesFiniteDifferences(new Kepler5(sma, ecc, inc, lan, argp), r, v, 1e-8);
        }

        private static void JacobianMatchesFiniteDifferences(ITerminal terminal, V3 r, V3 v, double tol)
        {
            const double H = 1e-6;

            Evaluate(terminal, r, v, out double[,] jac);

            for (int k = 0; k < 6; k++)
            {
                V3 dr = k < 3 ? H * Unit(k) : V3.zero;
                V3 dv = k < 3 ? V3.zero : H * Unit(k - 3);

                double[] fp = Evaluate(terminal, r + dr, v + dv, out _);
                double[] fm = Evaluate(terminal, r - dr, v - dv, out _);

                for (int i = 0; i < terminal.NumConstraints; i++)
                    jac[i, k].ShouldEqual((fp[i] - fm[i]) / (2 * H), tol);
            }

            static V3 Unit(int i)
            {
                V3 u = V3.zero;
                u[i] = 1;
                return u;
            }
        }

        // the eccentricity rows are the components of e in a fixed basis, so moving the argument of periapsis rotates e
        // in the target plane by exactly that angle
        [Fact]
        public void Kepler5EccentricityRowsRotateWithArgumentOfPeriapsis()
        {
            const double ECC = 0.1;
            const double DARGP = 1e-3;

            var terminal = new Kepler5(1, ECC, 0.5, 1.0, 2.0);
            (V3 r, V3 v) = State(1, ECC, 0.5, 1.0, 2.0 + DARGP, 0.7);

            double[] f = Evaluate(terminal, r, v, out _);

            for (int i = 0; i < 3; i++)
                f[i].ShouldBeZero(1e-14);

            // |e - eT| = 2 ecc sin(dargp / 2)
            Sqrt(f[3] * f[3] + f[4] * f[4]).ShouldEqual(2 * ECC * Sin(DARGP / 2), 1e-12);
        }

        // the PSG-10 regression: |e|^2 - eccT^2 moved by only 2 eccT d|e| so the residual tolerance allowed large errors
        // in the eccentricity of nearly circular targets, |e| - eccT moves by d|e|
        [Fact]
        public void Kepler4EccentricityResidualIsFirstOrder()
        {
            const double ECC = JUST_ELLIPTICAL;
            const double DECC = 1e-5;

            var terminal = new Kepler4(1, ECC, 0.5, 1.0);

            (V3 r0, V3 v0) = State(1, ECC, 0.5, 1.0, 2.0, 1.0);

            double[] f0 = Evaluate(terminal, r0, v0, out double[,] jac);

            f0.Length.ShouldEqual(4);
            foreach (double fi in f0)
                fi.ShouldBeZero(1e-15);

            double norm = 0;
            for (int k = 0; k < 6; k++)
                norm += jac[0, k] * jac[0, k];

            Sqrt(norm).ShouldBeGreaterThan(0.5);

            // same semi-latus rectum, so the same angular momentum, but a larger eccentricity
            double l = 1 - ECC * ECC;
            (V3 r, V3 v) = Astro.StateVectorsFromKeplerian(1.0, l, ECC + DECC, 0.5, 1.0, 2.0, 1.0);

            double[] f = Evaluate(terminal, r, v, out _);

            (f[0] - DECC).ShouldBeZero(1e-14);
            for (int i = 1; i < 4; i++)
                f[i].ShouldBeZero(1e-15);
        }

        // prograde, southward (a negative inclination is the launch heading, not the orbit's), polar and retrograde, down to just
        // above the equatorial cutoff, and nearly circular through hyperbolic, at any LAN
        public static IEnumerable<object[]> Kepler4ArgpTargets()
        {
            var targets = new[]
            {
                new[] { 1, 0.1, 0.5, 2.0 },
                new[] { 1, 0.1, -0.5, 2.0 },
                new[] { 1, 0.1, PI / 2, 2.0 },
                new[] { 1, 0.1, 2.5, 2.0 },
                new[] { 1, 0.1, 1.1e-3, 2.0 },
                new[] { 1, 0.1, 0.0175, 2.0 },
                new[] { 3.7, 0.73, 0.0908, 3.1067 }, // GTO from Kourou
                new[] { 1, 0.1, PI - 1.1e-3, 2.0 },
                new[] { 1, 0.1, 0.5, 0 },
                new[] { 1, 0.1, 0.5, PI },
                new[] { 1, JUST_ELLIPTICAL, 0.5, 2.0 },
                new[] { 4.17, 0.74, 1.1066, 3 * PI / 2 }, // Molniya
                new[] { -2, 1.5, 0.5, 2.0 },
                new[] { 1.3, 0.2391, 0.4993, 1.6625 }
            };

            foreach (double[] t in targets)
            foreach (double lan in new[] { 0, 1.0, 4.712 })
            foreach (double nu in new[] { 0, 1.0, -2.0, 3.0 })
            {
                // keep hyperbolic states well inside the asymptotes
                if (1 + t[1] * Cos(nu) < 0.1)
                    continue;

                yield return new object[] { t[0], t[1], t[2], lan, t[3], nu };
            }
        }

        [Theory]
        [MemberData(nameof(Kepler4ArgpTargets))]
        public void Kepler4ArgpConstraintsVanishOnTheTargetOrbitAtAnyLan(double sma, double ecc, double inc, double lan, double argp, double nu)
        {
            var terminal = new Kepler4Argp(sma, ecc, inc, argp);
            (V3 r, V3 v) = State(sma, ecc, Abs(inc), lan, argp, nu);

            double[] f = Evaluate(terminal, r, v, out _);

            // the rows are divided by sin(inc), and so is their round-off
            f.Length.ShouldEqual(4);
            foreach (double fi in f)
                fi.ShouldBeZero(1e-14 / Sin(Abs(inc)));
        }

        // no gradient vanishes as the target nears the equator or a circular orbit, or with the periapsis at any angle from the
        // node: the optimizer never scales a small row up
        [Theory]
        [MemberData(nameof(Kepler4ArgpTargets))]
        public void Kepler4ArgpGradientsDoNotVanish(double sma, double ecc, double inc, double lan, double argp, double nu)
        {
            var terminal = new Kepler4Argp(sma, ecc, inc, argp);
            (V3 r, V3 v) = State(sma, ecc, Abs(inc), lan, argp, nu);

            Evaluate(terminal, r, v, out double[,] jac);

            for (int i = 0; i < 4; i++)
            {
                double norm = 0;
                for (int k = 0; k < 6; k++)
                    norm += jac[i, k] * jac[i, k];

                Sqrt(norm).ShouldBeGreaterThan(0.1);
            }
        }

        // the argument of periapsis turns by 1/sin(inc) for a tilt across the node, so the rank is only full in proportion
        [Theory]
        [MemberData(nameof(Kepler4ArgpTargets))]
        public void Kepler4ArgpJacobianHasFullRowRank(double sma, double ecc, double inc, double lan, double argp, double nu)
        {
            var terminal = new Kepler4Argp(sma, ecc, inc, argp);
            (V3 r, V3 v) = State(sma, ecc, Abs(inc), lan, argp, nu);

            Evaluate(terminal, r, v, out double[,] jac);

            alglib.rmatrixsvd(jac, 4, 6, 0, 0, 2, out double[] w, out _, out _);

            w[3].ShouldBeGreaterThan(1e-2 * Sin(Abs(inc)));
        }

        [Theory]
        [MemberData(nameof(Kepler4ArgpTargets))]
        public void Kepler4ArgpJacobianMatchesFiniteDifferences(double sma, double ecc, double inc, double lan, double argp, double nu)
        {
            (V3 r, V3 v) = State(sma, ecc, Abs(inc), lan, argp, nu);

            JacobianMatchesFiniteDifferences(new Kepler4Argp(sma, ecc, inc, argp), r, v, 1e-8 / Sin(Abs(inc)));
        }

        // the last two rows are e sin(argp) and e cos(argp), so moving the argument of periapsis turns them by exactly that
        // angle, and the opposite one, with the periapsis and apoapsis swapped, is as far off as it gets
        [Theory]
        [InlineData(1e-3)]
        [InlineData(PI / 2)]
        [InlineData(PI)]
        public void Kepler4ArgpEccentricityRowsRotateWithArgumentOfPeriapsis(double dargp)
        {
            const double ECC = 0.1;
            const double INC = 0.5;

            var terminal = new Kepler4Argp(1, ECC, INC, 2.0);
            (V3 r, V3 v) = State(1, ECC, INC, 1.0, 2.0 + dargp, 0.7);

            double[] f = Evaluate(terminal, r, v, out _);

            for (int i = 0; i < 2; i++)
                f[i].ShouldBeZero(1e-14);

            Sqrt(f[2] * f[2] + f[3] * f[3]).ShouldEqual(2 * ECC * Sin(dargp / 2), 1e-12);
        }

        // without a node there is no argument of periapsis, and with the LAN free the longitude of periapsis is free: Kepler3
        [Theory]
        [InlineData(0)]
        [InlineData(5e-4)]
        [InlineData(PI)]
        public void Kepler4ArgpEquatorialTargetsLeaveTheArgumentOfPeriapsisFree(double inc)
        {
            var terminal = new Kepler4Argp(SMA, 0.1, inc, ARGP);
            var kepler3 = new Kepler3(SMA, 0.1, inc);

            terminal.NumConstraints.ShouldEqual(kepler3.NumConstraints);

            // off the target, so the rows are not trivially zero
            (V3 r, V3 v) = State(SMA, 0.15, 0.3, LAN, ARGP + 1.0, 1.0);

            double[] f = Evaluate(terminal, r, v, out double[,] jac);
            double[] f3 = Evaluate(kepler3, r, v, out double[,] jac3);

            for (int i = 0; i < f.Length; i++)
            {
                f[i].ShouldEqual(f3[i], 0);
                for (int k = 0; k < 6; k++)
                    jac[i, k].ShouldEqual(jac3[i, k], 0);
            }
        }

        public enum Kind { KEPLER3, KEPLER4, KEPLER4_ARGP, KEPLER5 }

        private const double SMA = 1.3;
        private const double LAN = 1.0;
        private const double ARGP = 2.0;

        private static ITerminal Create(Kind kind, double ecc, double inc) =>
            kind switch
            {
                Kind.KEPLER3      => new Kepler3(SMA, ecc, inc),
                Kind.KEPLER4      => new Kepler4(SMA, ecc, inc, LAN),
                Kind.KEPLER4_ARGP => new Kepler4Argp(SMA, ecc, inc, ARGP),
                Kind.KEPLER5      => new Kepler5(SMA, ecc, inc, LAN, ARGP),
                _                 => throw new ArgumentOutOfRangeException(nameof(kind))
            };

        private static bool FreeLan(Kind kind) => kind == Kind.KEPLER3 || kind == Kind.KEPLER4_ARGP;

        public static IEnumerable<object[]> NearlyCircularTargets()
        {
            foreach (Kind kind in Enum.GetValues(typeof(Kind)))
            foreach (double ecc in new[] { 0, 5e-4 })
            foreach (double inc in new[] { 0.5, 0 })
                yield return new object[] { kind, ecc, inc };
        }

        // below CircularTargets.CIRCULAR_ECC the Kepler terminals insert at the periapsis: their rows are the
        // FlightPathAngle4/5 rows at the periapsis radius and velocity with zero flight path angle
        [Theory]
        [MemberData(nameof(NearlyCircularTargets))]
        public void NearlyCircularTargetsInsertAtThePeriapsis(Kind kind, double ecc, double inc)
        {
            double rp = SMA * (1 - ecc);
            double vp = Sqrt(2 / rp - 1 / SMA);

            ITerminal terminal = Create(kind, ecc, inc);
            ITerminal fpa = FreeLan(kind) ? (ITerminal)new FlightPathAngle4(0, rp, vp, inc) : new FlightPathAngle5(0, rp, vp, inc, LAN);

            terminal.NumConstraints.ShouldEqual(fpa.NumConstraints);

            // off the periapsis, so the rows and their Jacobian are not trivially zero
            (V3 r, V3 v) = State(SMA, ecc, inc, LAN, ARGP, 1.0);

            double[] f = Evaluate(terminal, r, v, out double[,] jac);
            double[] fFpa = Evaluate(fpa, r, v, out double[,] jacFpa);

            for (int i = 0; i < f.Length; i++)
            {
                f[i].ShouldEqual(fFpa[i], 0);
                for (int k = 0; k < 6; k++)
                    jac[i, k].ShouldEqual(jacFpa[i, k], 0);
            }

            // every point of a circular target is its periapsis, otherwise the insertion is pinned there
            double offPeriapsis = 0;
            foreach (double fi in f)
                offPeriapsis = Max(offPeriapsis, Abs(fi));

            if (ecc == 0)
                offPeriapsis.ShouldBeZero(1e-14);
            else
                offPeriapsis.ShouldBeGreaterThan(1e-4);

            (V3 rp0, V3 vp0) = State(SMA, ecc, inc, LAN, ARGP, 0);

            foreach (double fi in Evaluate(terminal, rp0, vp0, out _))
                fi.ShouldBeZero(1e-14);
        }

        // just above the cutoff the Kepler3, Kepler4 and Kepler4Argp rows stay, and the insertion point is free
        [Theory]
        [InlineData(Kind.KEPLER3, 3)]
        [InlineData(Kind.KEPLER4, 4)]
        [InlineData(Kind.KEPLER4_ARGP, 4)]
        public void JustAboveTheCutoffKeepsTheKeplerRows(Kind kind, int rows)
        {
            ITerminal terminal = Create(kind, JUST_ELLIPTICAL, 0.5);

            terminal.NumConstraints.ShouldEqual(rows);

            (V3 r, V3 v) = State(SMA, JUST_ELLIPTICAL, 0.5, LAN, ARGP, 1.0);

            foreach (double fi in Evaluate(terminal, r, v, out _))
                fi.ShouldBeZero(1e-14);
        }
    }
}
