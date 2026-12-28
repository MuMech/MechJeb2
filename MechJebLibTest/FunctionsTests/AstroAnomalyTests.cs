/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Linq;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.FunctionsTests
{
    public class AstroAnomalyTests
    {
        // The ecc comes back from the state vectors a few ulps off, and out at nu = 3 that is worth 100 times as much of the radius
        // and the time.
        private const double RTOL = 1e-12;

        // the Earth, and a 7000 km periapsis: the times of the table are in units of UNIT
        private const           double MU   = 3.986004418e+14;
        private const           double PER  = 7e+6;
        private static readonly double _unit = Sqrt(PER * PER * PER / MU);

        private static (V3 r, V3 v) State(double ecc, double nu) =>
            Astro.StateVectorsFromKeplerian(MU, PER * (1 + ecc), ecc, 0.5, 1.1, 2.3, nu);

        private static double Radius(double ecc, double nu) => PER * (1 + ecc) / (1 + ecc * Cos(nu));

        private static double Period(double ecc) => TAU / Pow(1 - ecc, 1.5) * _unit;

        // not the circle, where the periapsis of a state vector is wherever the roundoff puts it
        public static IEnumerable<object[]> Eccs() =>
            KeplerReference.Rows().Select(x => x.ecc).Where(x => x > 0).Distinct().Select(x => new object[] { x });

        // Roundoff leaves the states of a parabola with an ecc an ulp or so either side of 1, so whether they come round again, some
        // 1e24 seconds later, is up to chance.  TimesOnAParabolaWithAnInfiniteSma has states that are exact.
        private static bool MayComeRound(double ecc) => ecc == 1;

        // the points of the table on one orbit, going out and coming in, in the order they are passed
        private static List<(double nu, double t)> Points(double ecc)
        {
            var points = new List<(double nu, double t)> { (0, 0) };
            foreach ((double e, double nu, double _, double _, double time) in KeplerReference.Rows())
            {
                if (e != ecc) continue;
                points.Add((nu, time * _unit));
                points.Add((-nu, -time * _unit));
            }

            return points.OrderBy(x => x.t).ToList();
        }

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void AnomaliesFromMean(double ecc, double nu, double anom, double manom, double _)
        {
            (double eanom, double tanom) = Astro.AnomaliesFromMean(manom, ecc);
            eanom.ShouldBeRelativelyEqual(anom, 1e-14);
            tanom.ShouldBeRelativelyEqual(nu, 1e-14);

            (eanom, tanom) = Astro.AnomaliesFromMean(-manom, ecc);
            eanom.ShouldBeRelativelyEqual(-anom, 1e-14);
            tanom.ShouldBeRelativelyEqual(-nu, 1e-14);
        }

        [Fact]
        public void AnomaliesFromMeanAnomaliesOfMoreThanARevolution()
        {
            // an ellipse comes round again
            (double eanom0, double nu0) = Astro.AnomaliesFromMean(1, 0.5);
            foreach (int revs in new[] { -3, -1, 1, 3 })
            {
                (double eanom, double nu) = Astro.AnomaliesFromMean(1 + revs * TAU, 0.5);
                eanom.ShouldEqual(eanom0, 1e-13);
                nu.ShouldEqual(nu0, 1e-13);
            }

            // the mean anomaly of an open orbit is not periodic: ecc sinh F - F at F = 2 and F = 5
            foreach (double F in new[] { 2.0, 5.0, -2.0, -5.0 })
            {
                (double hanom, double nu) = Astro.AnomaliesFromMean(1.5 * Sinh(F) - F, 1.5);
                hanom.ShouldEqual(F, 1e-14);
                Cos(nu).ShouldEqual((Cosh(F) - 1.5) / (1 - 1.5 * Cosh(F)), 1e-14);
                Assert.Equal(Sign(F), Sign(nu));
            }

            // D + D^3 / 3 = 12 at D = 3
            (double danom, double nuD) = Astro.AnomaliesFromMean(12, 1);
            danom.ShouldEqual(3, 1e-14);
            nuD.ShouldEqual(2 * Atan(3), 1e-14);
        }

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void FromTheEccentricAnomaly(double ecc, double nu, double anom, double _, double time)
        {
            Astro.TrueAnomalyFromEccentricAnomaly(ecc, anom).ShouldEqual(nu, 1e-14);
            Astro.TrueAnomalyFromEccentricAnomaly(ecc, -anom).ShouldEqual(TAU - nu, 1e-14);

            // no sma makes sense close to a parabola, and on one it is the periapsis radius instead
            if (ecc != 1 && Abs(ecc - 1) < 1e-3)
                return;
            double sma = ecc == 1 ? PER : PER / (1 - ecc);
            Astro.TimeSincePeriapsisFromEccentricAnomaly(MU, sma, ecc, anom).ShouldBeRelativelyEqual(time * _unit, RTOL);
            Astro.TimeSincePeriapsisFromEccentricAnomaly(MU, sma, ecc, -anom).ShouldBeRelativelyEqual(-time * _unit, RTOL);
        }

        [Theory]
        [MemberData(nameof(Eccs))]
        public void TimeToTrueAnomaly(double ecc)
        {
            foreach ((double nu1, double t1) in Points(ecc))
            {
                (V3 r, V3 v) = State(ecc, nu1);

                foreach ((double nu2, double t2) in Points(ecc))
                {
                    if (nu1 == nu2) continue;

                    if (MayComeRound(ecc))
                    {
                        if (t2 > t1)
                            Astro.TimeToNextTrueAnomaly(MU, r, v, nu2).ShouldBeWithin(t2 - t1, Tolerance(ecc, t1, t2, false));
                        else
                            Astro.TimeToPrevTrueAnomaly(MU, r, v, nu2).ShouldBeWithin(t2 - t1, Tolerance(ecc, t1, t2, false));
                        continue;
                    }

                    // an ellipse comes round again, any other orbit has passed there for good, or not got there yet
                    double next = t2 - t1 + (ecc < 1 && t2 < t1 ? Period(ecc) : 0);
                    double prev = t2 - t1 - (ecc < 1 && t2 > t1 ? Period(ecc) : 0);

                    Astro.TimeToNextTrueAnomaly(MU, r, v, nu2).ShouldBeWithin(next, Tolerance(ecc, t1, t2, t2 < t1));
                    Astro.TimeToPrevTrueAnomaly(MU, r, v, nu2).ShouldBeWithin(prev, Tolerance(ecc, t1, t2, t2 > t1));
                }
            }
        }

        [Theory]
        [MemberData(nameof(Eccs))]
        public void TimeToPeriapsis(double ecc)
        {
            foreach ((double nu, double t) in Points(ecc))
            {
                (V3 r, V3 v) = State(ecc, nu);
                double time = Astro.TimeToNextPeriapsis(MU, r, v);

                if (t < 0)
                    time.ShouldBeWithin(-t, Tolerance(ecc, t, 0, false));
                else if (t > 0 && ecc < 1)
                    time.ShouldBeWithin(Period(ecc) - t, Tolerance(ecc, t, 0, true));
                else if (t > 0 && !MayComeRound(ecc))
                    time.ShouldBeNaN();
            }
        }

        [Theory]
        [MemberData(nameof(Eccs))]
        public void TimeToApoapsis(double ecc)
        {
            foreach ((double nu, double t) in Points(ecc))
            {
                if (MayComeRound(ecc)) continue;

                (V3 r, V3 v) = State(ecc, nu);
                double time = Astro.TimeToNextApoapsis(MU, r, v);

                if (ecc < 1)
                    time.ShouldBeWithin(0.5 * Period(ecc) - t, Tolerance(ecc, t, 0, true));
                else
                    time.ShouldBeNaN();
            }
        }

        [Theory]
        [MemberData(nameof(Eccs))]
        public void TimeToRadius(double ecc)
        {
            foreach ((double nu1, double t1) in Points(ecc))
            {
                (V3 r, V3 v) = State(ecc, nu1);

                // not close to an apsis, where the radius doesn't tell the true anomaly
                foreach ((double nu2, double t2) in Points(ecc).Where(x => x.nu > 0.1))
                {
                    if (Abs(nu1) == nu2) continue;

                    double period = ecc < 1 ? Period(ecc) : double.PositiveInfinity;
                    double next = t1 < -t2 ? -t2 - t1 : t1 < t2 ? t2 - t1 : ecc < 1 ? period - t2 - t1 : t2 - t1;
                    if (t1 < t2 || !MayComeRound(ecc))
                        Astro.TimeToNextRadius(MU, r, v, Radius(ecc, nu2)).ShouldBeWithin(next, 10 * Tolerance(ecc, t1, t2, t1 > t2));

                    double last = t1 > t2 ? t2 - t1 : t1 > -t2 ? -t2 - t1 : ecc < 1 ? t2 - t1 - period : -t2 - t1;
                    if (t1 > -t2 || !MayComeRound(ecc))
                        Astro.TimeToLastRadius(MU, r, v, Radius(ecc, nu2)).ShouldBeWithin(last, 10 * Tolerance(ecc, t1, t2, t1 < -t2));
                }
            }
        }

        [Fact]
        public void TimesOnAParabolaWithAnInfiniteSma()
        {
            // 2 mu / r = v^2 exactly, which the states of the table miss by an ulp: periapsis at r = 2
            var r = new V3(2, 0, 0);
            var v = new V3(0, 1, 0);
            Assert.True(double.IsPositiveInfinity(Astro.SmaFromStateVectors(1, r, v)));

            // Barker's equation at nu = 90 degrees, D = 1: sqrt(2 q^3 / mu) (D + D^3 / 3)
            Astro.TimeToNextTrueAnomaly(1, r, v, PI / 2).ShouldEqual(16.0 / 3, 1e-14);
            Astro.TimeToPrevTrueAnomaly(1, r, v, -PI / 2).ShouldEqual(-16.0 / 3, 1e-14);
            Astro.TimeToNextRadius(1, r, v, 4).ShouldEqual(16.0 / 3, 1e-14);
            Astro.TimeToLastRadius(1, r, v, 4).ShouldEqual(-16.0 / 3, 1e-14);
            Astro.RadiusFromTrueAnomaly(1, r, v, PI / 2).ShouldEqual(4, 1e-14);

            // the state at nu = 90 degrees, and its mirror image at -90 degrees, are exact too
            var rOut = new V3(0, 4, 0);
            var vOut = new V3(-0.5, 0.5, 0);
            var rIn = new V3(0, -4, 0);
            var vIn = new V3(0.5, 0.5, 0);
            Astro.TimeToNextTrueAnomaly(1, rIn, vIn, PI / 2).ShouldEqual(32.0 / 3, 1e-14);
            Astro.TimeToNextPeriapsis(1, rIn, vIn).ShouldEqual(16.0 / 3, 1e-14);
            Astro.TimeToNextPeriapsis(1, rOut, vOut).ShouldBeNaN();
            Astro.TimeToNextApoapsis(1, rIn, vIn).ShouldBeNaN();

            // it only passes a radius twice, so these are the wrong way round once both are past or both still to come
            Astro.TimeToNextRadius(1, rOut, vOut, 3).ShouldBeLessThan(0);
            Astro.TimeToLastRadius(1, rIn, vIn, 3).ShouldBeGreaterThan(0);
        }

        [Fact]
        public void NoTimeBeyondAnAsymptote()
        {
            (V3 r, V3 v) = State(1.5, 0.7);

            Astro.TimeToNextTrueAnomaly(MU, r, v, 3).ShouldBeNaN();
            Astro.TimeToPrevTrueAnomaly(MU, r, v, -3).ShouldBeNaN();
        }

        [Fact]
        public void AlreadyThere()
        {
            foreach (double ecc in new[] { 0.05, 0.5, 0.9, 1 - 1e-8, 1, 1.5 })
            {
                foreach (double nu in new[] { 0, 0.7, 2, 4.3, 5.9 })
                {
                    (V3 r, V3 v) = State(ecc, nu);
                    double nuNow = Astro.TrueAnomalyFromStateVectors(MU, r, v);

                    Assert.Equal(0, Astro.TimeToNextTrueAnomaly(MU, r, v, nuNow));
                    Assert.Equal(0, Astro.TimeToPrevTrueAnomaly(MU, r, v, nuNow));

                    // the same angle a revolution back, so with other roundoff: now, not in a whole period
                    Abs(Astro.TimeToNextTrueAnomaly(MU, r, v, nuNow - TAU)).ShouldBeLessThan(1e-9 * _unit);
                    Abs(Astro.TimeToPrevTrueAnomaly(MU, r, v, nuNow - TAU)).ShouldBeLessThan(1e-9 * _unit);
                }
            }
        }

        [Fact]
        public void TimeToTrueAnomalyOnACircle()
        {
            Astro.TimeToNextTrueAnomaly(1, 1, 0, 0.7, 2).ShouldEqual(1.3, 1e-15);
            Astro.TimeToNextTrueAnomaly(1, 1, 0, 2, 0.7).ShouldEqual(TAU - 1.3, 1e-15);
            Astro.TimeToPrevTrueAnomaly(1, 1, 0, 2, 0.7).ShouldEqual(-1.3, 1e-15);
            Astro.TimeToPrevTrueAnomaly(1, 1, 0, 0.7, 2).ShouldEqual(1.3 - TAU, 1e-15);
        }

        [Fact]
        public void TheElementsAndTheStateVectorsAgree()
        {
            foreach (double ecc in new[] { 0.05, 0.5, 0.9, 1.1, 1.5 })
            {
                (V3 r, V3 v) = State(ecc, 0.7);
                double sma = PER / (1 - ecc);

                foreach (double nu in new[] { -2, -0.5, 1.0, 2.0 })
                {
                    Astro.TimeToNextTrueAnomaly(MU, sma, ecc, 0.7, nu).ShouldEqual(Astro.TimeToNextTrueAnomaly(MU, r, v, nu), RTOL);
                    Astro.TimeToPrevTrueAnomaly(MU, sma, ecc, 0.7, nu).ShouldEqual(Astro.TimeToPrevTrueAnomaly(MU, r, v, nu), RTOL);
                    Astro.RadiusFromTrueAnomaly(sma, ecc, nu).ShouldEqual(Astro.RadiusFromTrueAnomaly(MU, r, v, nu), RTOL);
                }
            }
        }

        [Theory]
        [MemberData(nameof(KeplerReference.Anomalies), MemberType = typeof(KeplerReference))]
        public void RadiusAndTrueAnomaly(double ecc, double nu, double _1, double _2, double _3)
        {
            // from the other side of the orbit
            (V3 r, V3 v) = State(ecc, -0.5);
            double radius = Radius(ecc, nu);

            Astro.RadiusFromTrueAnomaly(MU, r, v, nu).ShouldEqual(radius, RTOL);
            Astro.RadiusFromTrueAnomaly(MU, r, v, -nu).ShouldEqual(radius, RTOL);
            State(ecc, nu).r.magnitude.ShouldEqual(radius, RTOL);

            // the cosine of a small angle loses it, and a circle has one radius
            if (nu > 0.1 && ecc > 0)
                Astro.TrueAnomalyFromRadius(MU, r, v, radius).ShouldEqual(nu, RTOL);
        }

        [Fact]
        public void HmagFromApsides()
        {
            foreach (double ecc in new[] { 0, 0.05, 0.5, 0.99, 1.1, 1.5, 3 })
            {
                double hmag = Sqrt(MU * PER * (1 + ecc));
                Astro.HmagFromApsides(MU, PER, PER * (1 + ecc) / (1 - ecc)).ShouldEqual(hmag, 1e-14);
            }

            // the apoapsis of a parabola
            Astro.HmagFromApsides(MU, PER, double.PositiveInfinity).ShouldEqual(Sqrt(2 * MU * PER), 1e-15);
            // an apoapsis below the periapsis is taken for a circle
            Astro.HmagFromApsides(MU, PER, 0.5 * PER).ShouldEqual(Sqrt(MU * PER), 1e-15);
        }

        [Fact]
        public void FlightPathAngleTargets()
        {
            foreach (double ecc in new[] { 0.05, 0.5, 0.9, 1.1, 1.5 })
            {
                foreach (double nu in new[] { 0.3, 1.0, 2.0 })
                {
                    (V3 r, V3 v) = State(ecc, nu);
                    double sma = PER / (1 - ecc);

                    (double vT, double gammaT) = Astro.FPATargetFromKeplerian(sma, ecc, r.magnitude, MU);
                    vT.ShouldEqual(v.magnitude, 1e-13);
                    gammaT.ShouldEqual(Astro.FlightPathAngle(r, v), 1e-12);

                    (vT, gammaT) = Astro.FPATargetFromApsides(PER, sma * (1 + ecc), r.magnitude, MU);
                    vT.ShouldEqual(v.magnitude, 1e-13);
                    gammaT.ShouldEqual(Astro.FlightPathAngle(r, v), 1e-12);
                }
            }
        }

        [Fact]
        public void SynodicPeriod()
        {
            var r1 = new V3(1, 0, 0);
            var v1 = new V3(0, 1, 0);
            var r2 = new V3(0, 4, 0);
            var v2 = new V3(-0.5, 0, 0);

            // periods of 2 pi and 8 times that
            Astro.SynodicPeriod(1, r1, v1, r2, v2).ShouldEqual(TAU * 8 / 7, 1e-14);
            Astro.SynodicPeriod(1, r2, v2, r1, v1).ShouldEqual(TAU * 8 / 7, 1e-14);
            Astro.SynodicPeriod(1, r1, v1, r2, -v2).ShouldEqual(TAU * 8 / 9, 1e-14);
        }

        // The digits of both times count, not only those of their difference.  The period of an ellipse goes with 1 - ecc, which
        // has only the digits of ecc that are left over: that is for the times that wait for another revolution, as it is more
        // than all the others close to a parabola.
        private static double Tolerance(double ecc, double t1, double t2, bool wraps) =>
            RTOL * (_unit + Abs(t1) + Abs(t2)) + (wraps && ecc < 1 ? 50 * EPS / (1 - ecc) * Period(ecc) : 0);
    }

    internal static class AstroAnomalyAssertions
    {
        public static void ShouldBeWithin(this double actual, double expected, double tolerance)
        {
            if (!(Abs(actual - expected) <= tolerance))
                throw new ApproximateEqualException(expected.ToString("G17"), actual.ToString("G17"), tolerance);
        }
    }
}
