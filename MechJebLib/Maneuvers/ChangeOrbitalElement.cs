/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Minimization;
using MechJebLib.Primitives;
using MechJebLib.Utils;

namespace MechJebLib.Maneuvers
{
    /// <summary>
    ///     The cheapest burn in the orbit plane, at the current position, to a periapsis, an apoapsis, an eccentricity or a
    ///     semi-major axis. The orbits through r that reach the target form a curve of final (radial, horizontal) speeds
    ///     (vr, vt), and the burn is the point of that curve closest to the current speeds: a closed form where the curve is a
    ///     point, a segment or a line, otherwise the cheapest of a set of samples, each local minimum refined with Brent's
    ///     method. The periapsis, the apoapsis and the eccentricity depend on the speeds only through vr^2 and vt^2, so the
    ///     cheapest burn keeps the direction of the angular momentum (vt > 0 in the perifocal frame).
    /// </summary>
    public static class ChangeOrbitalElement
    {
        private enum Type { PERIAPSIS, APOAPSIS, ECC }

        // The point of the curve speeds(x) closest to (vr0, vt0), from the samples xs (in order, within [lo, hi]): each local
        // minimum is refined with Brent's method between the samples on either side of it, across the wrap of a periodic curve
        // or out to the ends of an open one. Null if no sample has finite speeds.
        private static (double vr, double vt)? Closest(List<double> xs, double lo, double hi, bool periodic, Func<double, (double vr, double vt)> speeds,
            double vr0, double vt0)
        {
            int n = xs.Count;
            double[] costs = new double[n];
            for (int i = 0; i < n; i++)
                costs[i] = Cost(xs[i], null);

            double bestX = 0;
            double bestCost = double.MaxValue;

            for (int i = 0; i < n; i++)
            {
                double prev = i > 0 ? costs[i - 1] : periodic ? costs[n - 1] : double.MaxValue;
                double next = i < n - 1 ? costs[i + 1] : periodic ? costs[0] : double.MaxValue;
                if (!(costs[i] <= prev && costs[i] < next))
                    continue;

                // the sample itself can be the minimum, at the end of an open curve
                if (costs[i] < bestCost)
                {
                    bestX = xs[i];
                    bestCost = costs[i];
                }

                double a = i > 0 ? xs[i - 1] : periodic ? xs[n - 1] - (hi - lo) : lo;
                double b = i < n - 1 ? xs[i + 1] : periodic ? xs[0] + (hi - lo) : hi;

                (double x, double cost) = BrentMin.Solve(Cost, a, b, null, 1e-9, 200);
                if (!(cost < bestCost))
                    continue;

                bestX = x;
                bestCost = cost;
            }

            if (!(bestCost < double.MaxValue))
                return null;

            return speeds(bestX);

            double Cost(double x, object? o)
            {
                (double vr, double vt) = speeds(x);
                double cost = (vr - vr0) * (vr - vr0) + (vt - vt0) * (vt - vt0);
                return double.IsNaN(cost) || double.IsInfinity(cost) ? double.MaxValue : cost;
            }
        }

        // The cheapest burn to the target, in scaled perifocal coordinates (mu = 1), or null if the curve has no finite point.
        private static V3? CheapestBurn(V3 p, V3 q, double value, Type type)
        {
            const int N = 64;
            // the samples across the dip of a near-parabolic ellipse, out to about 13 of its widths on each side
            const int DIP = 8;
            const double DIP_STEP = 0.4;

            double rm = p.magnitude;
            V3 rhat = p / rm;
            // the perifocal frame has the angular momentum along +z, so vt0 >= 0
            V3 that = V3.Cross(V3.zaxis, rhat);
            double vr0 = V3.Dot(q, rhat);
            double vt0 = V3.Dot(q, that);
            double vCirc = 1 / Math.Sqrt(rm);
            // a target of r, which the scaling and the rotation can leave an ulp or so off rm
            bool atR = Math.Abs(value - rm) <= 1e-12 * rm;

            (double vr, double vt)? speeds;
            var xs = new List<double>(N + 2 * DIP + 1);

            switch (type)
            {
                // the radial orbits through r: the line vt = 0
                case Type.PERIAPSIS when value <= 0:
                    speeds = (vr0, 0);
                    break;
                // r is the periapsis: vr = 0 and at least the circular speed
                case Type.PERIAPSIS when value >= rm || atR:
                    speeds = (0, Math.Max(vt0, vCirc));
                    break;
                // The periapsis speed vp = vmin / (1 - x^2), x in [0, 1), from vmin, whose apoapsis is r, upwards; vt = rp vp / r and
                // the energy gives vr, which grows as x away from the apsis, with the sign of vr0.
                case Type.PERIAPSIS:
                {
                    double vpMin = Math.Sqrt(2 * rm / (value * (rm + value)));
                    for (int i = 0; i < N; i++)
                        xs.Add((double)i / N);

                    speeds = Closest(xs, 0, 1, false, x =>
                    {
                        double vp = vpMin / (1 - x * x);
                        // vr^2 = vp^2 (1 - rp^2/r^2) - 2 (r - rp) / (r rp) = (1 - rp^2/r^2) (vp^2 - vmin^2), without the cancellation
                        double vr = vpMin * x * Math.Sqrt((2 - x * x) * (1 - value * value / (rm * rm))) / (1 - x * x);
                        return (vr0 < 0 ? -vr : vr, value * vp / rm);
                    }, vr0, vt0);
                    break;
                }
                // An apsis Q of the orbit through r: h = Q vQ and the energy give vr^2 + k vt^2 = c, with k = 1 - r^2/Q^2 and
                // c = 2 (1/r - 1/Q). With Q > r that is the apoapsis of an ellipse, and with Q < 0 the a (1 + e) of a hyperbola,
                // as ApoapsisFromStateVectors reports it. It is an ellipse arc from vt = 0 to sqrt(c / k) for Q > r or Q < -r, a
                // hyperbola for -r < Q < 0, the line vr^2 = c for Q = -r, and for Q = r the segment vr = 0 up to the circular
                // speed, where r is the apoapsis. The curve takes vt as its parameter, with the sign of vr0. The radial orbit,
                // vt = 0, reaches the target too, so no burn dearer than it can be the cheapest: vt is at most vt0 + d.
                case Type.APOAPSIS:
                {
                    double k = atR ? 0 : 1 - rm * rm / (value * value);
                    double c = atR ? 0 : 2 * (1 / rm - 1 / value);
                    double vtMax = atR ? vCirc : k > 0 ? Math.Sqrt(c / k) : double.PositiveInfinity;
                    double d = Math.Sqrt((Math.Sqrt(c) - Math.Abs(vr0)) * (Math.Sqrt(c) - Math.Abs(vr0)) + vt0 * vt0);
                    double hi = Math.Min(vt0 + d, vtMax);
                    for (int i = 0; i <= N; i++)
                        xs.Add(hi * i / N);

                    speeds = Closest(xs, 0, hi, false, vt =>
                    {
                        double vr = Math.Sqrt(Math.Max(c - k * vt * vt, 0));
                        return (vr0 < 0 ? -vr : vr, vt);
                    }, vr0, vt0);
                    break;
                }
                // the one circular orbit through r
                case Type.ECC when value == 0:
                    speeds = (0, vCirc);
                    break;
                // The true anomaly nu at r: h = sqrt(r (1 + e cos nu)), vt = h / r and vr = e sin nu / h, over the whole ellipse,
                // with its apoapsis nu = pi inside the range.
                case Type.ECC when value < 1:
                {
                    for (int i = 0; i < N; i++)
                        xs.Add(2 * Math.PI * i / N);
                    // Near e = 1 the orbits around nu = pi are near-radial ellipses, which the cheapest burn can be: h dips to
                    // sqrt(r (1 - e)) there, over a width of about w = sqrt(2 (1 - e) / e), which the grid can miss once w nears
                    // its step.
                    double w = Math.Sqrt(2 * (1 - value) / value);
                    if (w < 4 * Math.PI / N)
                    {
                        for (int j = -DIP; j <= DIP; j++)
                            xs.Add(Math.PI + w * Math.Sinh(j * DIP_STEP));
                        xs.Sort();
                        // the grid has nu = pi too, and a sample twice would leave a bracket of zero width on one side of it
                        for (int i = xs.Count - 1; i > 0; i--)
                            if (xs[i] == xs[i - 1])
                                xs.RemoveAt(i);
                    }

                    speeds = Closest(xs, 0, 2 * Math.PI, true, nu => EccSpeeds(rm, value, nu), vr0, vt0);
                    break;
                }
                // the hyperbola, or the parabola, between its asymptotes, half a step off the ends where h = 0
                default:
                {
                    double nuMax = value > 1 ? Statics.SafeAcos(-1 / value) : Math.PI;
                    for (int i = 0; i < N; i++)
                        xs.Add(-nuMax + (i + 0.5) * 2 * nuMax / N);

                    speeds = Closest(xs, -nuMax, nuMax, false, nu => EccSpeeds(rm, value, nu), vr0, vt0);
                    break;
                }
            }

            if (!speeds.HasValue)
                return null;

            return (speeds.Value.vr - vr0) * rhat + (speeds.Value.vt - vt0) * that;
        }

        // 1 + e cos nu as (1 - e) + 2 e cos^2(nu / 2), which keeps its precision near the apoapsis of a near-parabolic ellipse
        private static (double vr, double vt) EccSpeeds(double rm, double ecc, double nu)
        {
            double c = Math.Cos(nu / 2);
            double h = Math.Sqrt(rm * Math.Max(1 - ecc + 2 * ecc * c * c, 0));
            return (ecc * Math.Sin(nu) / h, h / rm);
        }

        private static V3 DeltaV(double mu, V3 r, V3 v, double value, Type type)
        {
            if (!Statics.IsFinite(mu))
                throw new ArgumentException("bad mu in ChangeOrbitalElement");
            if (!r.IsFinite())
                throw new ArgumentException("bad r in ChangeOrbitalElement");
            if (!v.IsFinite())
                throw new ArgumentException("bad v in ChangeOrbitalElement");

            var scale = Scale.Create(mu, r.magnitude);

            (V3 p, V3 q, Q3 rot) = Astro.PerifocalFromStateVectors(mu, r, v);

            p /= scale.LengthScale;
            q /= scale.VelocityScale;

            V3? burn = CheapestBurn(p, q, type == Type.ECC ? value : value / scale.LengthScale, type);
            if (!burn.HasValue)
                throw new ConvergenceException($"ChangeOrbitalElement.DeltaV({mu}, {r}, {v}, {value}, {type}): no orbit reaches the target");

            return rot * burn.Value * scale.VelocityScale;
        }

        // optguard is unused: no optimizer runs any more

        public static V3 ChangePeriapsis(double mu, V3 r, V3 v, double peR, bool optguard = false)
        {
            if (peR < 0 || (peR > r.magnitude) | !Statics.IsFinite(peR))
                throw new ArgumentException($"Bad periapsis in ChangeOrbitalElement = {peR}");

            return DeltaV(mu, r, v, peR, Type.PERIAPSIS);
        }

        public static V3 ChangeApoapsis(double mu, V3 r, V3 v, double apR, bool optguard = false)
        {
            // 0 is no orbit, and the constraint divides by it
            if (!Statics.IsFinite(apR) || (apR >= 0 && apR < r.magnitude))
                throw new ArgumentException($"Bad apoapsis in ChangeOrbitalElement = {apR}");

            return DeltaV(mu, r, v, apR, Type.APOAPSIS);
        }

        // a value from 0 to r is a periapsis, and any other an apoapsis (a negative one is a hyperbola's)
        public static V3 ChangeApsis(double mu, V3 r, V3 v, double valueR, bool optguard = false)
        {
            if (!Statics.IsFinite(valueR))
                throw new ArgumentException($"Bad apoapsis in ChangeOrbitalElement = {valueR}");

            return valueR >= 0 && valueR <= r.magnitude ? DeltaV(mu, r, v, valueR, Type.PERIAPSIS) : DeltaV(mu, r, v, valueR, Type.APOAPSIS);
        }

        // Vis-viva fixes the speed for a semi-major axis whatever the direction, so the cheapest burn keeps the direction of v and
        // only changes the speed: v^2 = mu (2/r - 1/a).
        public static V3 ChangeSMA(double mu, V3 r, V3 v, double sma, bool optguard = false)
        {
            if (!Statics.IsFinite(sma))
                throw new ArgumentException($"Bad SMA in ChangeOrbitalElement = {sma}");

            // below zero for 0 < sma <= r/2: no orbit through r has that semi-major axis
            double speedSquared = mu * (2 / r.magnitude - 1 / sma);
            if (!(speedSquared > 0))
                throw new ArgumentException($"No orbit through r = {r.magnitude} has an SMA of {sma}");

            return Math.Sqrt(speedSquared) * v.normalized - v;
        }

        public static V3 ChangeECC(double mu, V3 r, V3 v, double ecc, bool optguard = false)
        {
            if (!Statics.IsFinite(ecc) || ecc < 0)
                throw new ArgumentException($"Bad Ecc in ChangeOrbitalElement = {ecc}");

            return DeltaV(mu, r, v, ecc, Type.ECC);
        }
    }
}
