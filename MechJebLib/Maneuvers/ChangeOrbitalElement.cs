/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Functions;
using MechJebLib.Minimization;
using MechJebLib.Primitives;
using MechJebLib.Utils;

namespace MechJebLib.Maneuvers
{
    /// <summary>
    ///     The cheapest burn in the orbit plane, at the current position, to a periapsis, an apoapsis, an eccentricity or a
    ///     semi-major axis. The orbits through r that reach the target form a curve of final (radial, horizontal) speeds
    ///     (vr, vt), and the burn is the point of that curve closest to the current speeds. The periapsis, the apoapsis and the
    ///     eccentricity depend on the speeds only through vr^2 and vt^2, so the curve is symmetric about both axes and the
    ///     closest point is in the quadrant of the current speeds: the burn keeps the direction of the angular momentum and the
    ///     sign of the radial speed. Every orbit with a given apsis lies on a conic, on which the distance has a single minimum
    ///     in that quadrant, found with one Brent search and no samples; the eccentricity's curve can have two minima there, and
    ///     is sampled in the log of vt, where its narrow near-parabolic parts are wide. The degenerate targets are closed forms.
    /// </summary>
    public static class ChangeOrbitalElement
    {
        private enum Type { PERIAPSIS, APOAPSIS, ECC }

        // the squared distance from (x0, y0) to speeds(x), or double.MaxValue where that is not finite
        private static double Cost(Func<double, (double vr, double vt)> speeds, double x, double x0, double y0)
        {
            (double vr, double vt) = speeds(x);
            double cost = (vr - x0) * (vr - x0) + (vt - y0) * (vt - y0);
            return double.IsNaN(cost) || double.IsInfinity(cost) ? double.MaxValue : cost;
        }

        // Brent's method over [a, b], in the offset from a (or from b) so that its tolerance, which is relative to the offset,
        // resolves a minimum next to that end, where a fold of the curve makes the speeds go as the square root of the offset.
        private static (double x, double cost) Refine(Func<double, (double vr, double vt)> speeds, double a, double b, bool fromB, double x0,
            double y0)
        {
            (double t, double cost) = BrentMin.Solve((t, o) => Cost(speeds, fromB ? b - t : a + t, x0, y0), 0, b - a, null, 1e-12 * (b - a), 500);
            return (fromB ? b - t : a + t, cost);
        }

        // The closest point of speeds(x) over [lo, hi] to (x0, y0), when the distance along it has a single minimum: Brent's
        // method, and the two ends, which it only approaches.
        private static (double vr, double vt) ClosestUnimodal(Func<double, (double vr, double vt)> speeds, double lo, double hi, double x0, double y0)
        {
            double costLo = Cost(speeds, lo, x0, y0);
            double costHi = Cost(speeds, hi, x0, y0);
            double best = costHi < costLo ? hi : lo;
            double bestCost = Math.Min(costLo, costHi);

            (double x, double cost) = Refine(speeds, lo, hi, false, x0, y0);
            return speeds(cost < bestCost ? x : best);
        }

        // The closest point of speeds(x) over [lo, hi] to (x0, y0), from n samples evenly spaced in x: each local minimum is
        // refined with Brent's method between the samples on either side of it, in the offset from the nearer end of the range.
        private static (double vr, double vt) ClosestSampled(Func<double, (double vr, double vt)> speeds, double lo, double hi, int n, double x0,
            double y0)
        {
            double best = lo;
            double bestCost = double.MaxValue;
            double prev = double.MaxValue;
            double cur = Cost(speeds, lo, x0, y0);

            for (int i = 0; i < n; i++)
            {
                double next = i < n - 1 ? Cost(speeds, X(i + 1), x0, y0) : double.MaxValue;

                if (cur <= prev && cur < next)
                {
                    if (cur < bestCost)
                    {
                        best = X(i);
                        bestCost = cur;
                    }

                    (double x, double cost) = Refine(speeds, X(Math.Max(i - 1, 0)), X(Math.Min(i + 1, n - 1)), i >= n - 2, x0, y0);
                    if (cost < bestCost)
                    {
                        best = x;
                        bestCost = cost;
                    }
                }

                prev = cur;
                cur = next;
            }

            return speeds(best);

            double X(int i) => i == n - 1 ? hi : lo + (hi - lo) * i / (n - 1);
        }

        // The point of the conic vr^2 + k vt^2 = c in the quadrant vr, vt >= 0 closest to (x0, y0), both >= 0. At a stationary
        // point of the distance, vr (1 + l) = x0 and vt (1 + l k) = y0 for a multiplier l. In the open quadrant 1 + l > 0 and
        // 1 + l k > 0, where x0^2 / (1 + l)^2 + k y0^2 / (1 + l k)^2 - c is strictly decreasing in l, so it has one root: the arc
        // has one stationary point inside the quadrant, and its ends on the axes are stationary only by the symmetry. With x0 = 0
        // (or y0 = 0) the stationary points off the axis are those with l = -1 (or l = -1/k), of which the quadrant holds at
        // most one. Either way the distance along the arc has a single minimum, which Brent's method on any monotone parameter
        // of the arc finds. The distance to a vertex of the conic bounds the search.
        private static (double vr, double vt) ClosestOnConic(double k, double c, double x0, double y0)
        {
            // an ellipse (an apoapsis above r, or a hyperbola's below -r), by the angle from its radial vertex (sqrt(c), 0),
            // which also bounds vt
            if (k > 0)
            {
                double ax = Math.Sqrt(c);
                double ay = Math.Sqrt(c / k);
                double d = Math.Sqrt((ax - x0) * (ax - x0) + y0 * y0);
                double hi = y0 + d >= ay ? Math.PI / 2 : Math.Asin((y0 + d) / ay);
                return ClosestUnimodal(t => (ax * Math.Cos(t), ay * Math.Sin(t)), 0, hi, x0, y0);
            }

            // a hyperbola about the vt axis (a periapsis below r), by vr from its vertex (0, sqrt(c / k))
            if (c < 0)
            {
                double vtMin = Math.Sqrt(c / k);
                double d = Math.Sqrt(x0 * x0 + (vtMin - y0) * (vtMin - y0));
                return ClosestUnimodal(vr => (vr, Math.Sqrt((vr * vr - c) / -k)), 0, x0 + d, x0, y0);
            }

            // a hyperbola about the vr axis (a hyperbola's apoapsis between -r and 0), or the line vr^2 = c (an apoapsis of -r),
            // by vt from its vertex (sqrt(c), 0)
            double vrMin = Math.Sqrt(c);
            double dr = Math.Sqrt((vrMin - x0) * (vrMin - x0) + y0 * y0);
            return ClosestUnimodal(vt => (Math.Sqrt(c - k * vt * vt), vt), 0, y0 + dr, x0, y0);
        }

        // The orbits through r with eccentricity e, by their horizontal speed vt (mu = 1): with u = vt^2 the energy gives
        // vr^2 = (u - uLo) (uHi - u) / u, where uLo = (1 - e) / r and uHi = (1 + e) / r are the u of the orbits with r at their
        // apoapsis and at their periapsis. On the half with vr >= 0, vt runs from the periapsis down to the apoapsis of an
        // ellipse, or towards 0 along the asymptote of a hyperbola. Near e = 1 much of that curve is squeezed against its lower
        // end: the near-radial ellipses, whose vr rises from 0 to about sqrt(2 / r) as u goes from uLo to a few times uLo, and
        // the near-radial hyperbolas, whose vr grows as sqrt(2 (e - 1)) / (r vt) once past the escape speed. In s = ln vt both
        // are a few units wide whatever e, where in the true anomaly they narrow as sqrt(|1 - e|), so the curve is sampled
        // evenly in s. The orbit with r at its periapsis, (0, sqrt(uHi)), is on the curve, so the closest point is no further:
        // that bounds vt both ways, and vr, which bounds vt from below on a hyperbola.
        private static (double vr, double vt) ClosestOnEccCurve(double rm, double ecc, double x0, double y0, int n)
        {
            double uLo = (1 - ecc) / rm;
            double uHi = (1 + ecc) / rm;
            double sLo = ecc < 1 ? 0.5 * Math.Log(uLo) : double.NegativeInfinity;
            double sHi = 0.5 * Math.Log(uHi);
            double vtHi = Math.Sqrt(uHi);
            double d = Math.Sqrt(x0 * x0 + (vtHi - y0) * (vtHi - y0));

            double lo;
            if (ecc < 1)
                lo = y0 - d > Math.Sqrt(uLo) ? Math.Log(y0 - d) : sLo;
            else
            {
                // the u where vr reaches x0 + d: u^2 + b u - p = 0, with b = (x0 + d)^2 - 2 / r and p = -uLo uHi, its positive root
                double vrMax = x0 + d;
                double b = vrMax * vrMax - 2 / rm;
                double p = (ecc - 1) * (ecc + 1) / (rm * rm);
                double disc = Math.Sqrt(b * b + 4 * p);
                double u = b > 0 ? 2 * p / (b + disc) : (disc - b) / 2;
                lo = Math.Log(Math.Max(Math.Sqrt(u), y0 - d));
            }

            double hi = y0 + d < vtHi ? Math.Log(y0 + d) : sHi;

            if (!(hi > lo))
                return Speeds(hi);

            return ClosestSampled(Speeds, lo, hi, n, x0, y0);

            (double vr, double vt) Speeds(double s)
            {
                double u = Math.Exp(2 * s);
                // u - uLo and uHi - u, without the cancellation next to either end
                double aboveLo = ecc < 1 ? uLo * Expm1(2 * (s - sLo)) : u - uLo;
                double belowHi = -uHi * Expm1(2 * (s - sHi));
                return (Math.Sqrt(Math.Max(aboveLo * belowHi / u, 0)), Math.Sqrt(u));
            }
        }

        // e^x - 1, without the cancellation for small x (Kahan's method)
        private static double Expm1(double x)
        {
            double u = Math.Exp(x);
            if (u == 1)
                return x;
            if (u - 1 == -1)
                return -1;
            return (u - 1) * x / Math.Log(u);
        }

        // The final radial and horizontal speeds of the cheapest burn to the target from (vr0, vt0) at the radius rm, with vt0 >= 0
        // and mu = 1, or null if the curve has no finite point.
        private static (double vr, double vt)? CheapestBurn(double rm, double vr0, double vt0, double value, Type type)
        {
            // samples on the eccentricity's curve, evenly in ln vt: in a fuzz of 22,000 starts, near-parabolic targets among them,
            // 8 already found every cheapest burn of a brute force
            const int N = 32;

            // the curves are searched in the quadrant vr, vt >= 0, and the burn takes the sign of vr0
            double x0 = Math.Abs(vr0);
            double y0 = Math.Max(vt0, 0);
            double vCirc = 1 / Math.Sqrt(rm);
            // a target of r, which the scaling can leave an ulp or so off rm
            bool atR = Math.Abs(value - rm) <= 1e-12 * rm;

            (double vr, double vt) speeds;

            switch (type)
            {
                // the radial orbits through r: the line vt = 0
                case Type.PERIAPSIS when value <= 0:
                    speeds = (x0, 0);
                    break;
                // r is the periapsis: vr = 0 and at least the circular speed
                case Type.PERIAPSIS when value >= rm || atR:
                    speeds = (0, Math.Max(y0, vCirc));
                    break;
                // r is the apoapsis: vr = 0 and at most the circular speed
                case Type.APOAPSIS when atR:
                    speeds = (0, Math.Min(y0, vCirc));
                    break;
                // An apsis Q of the orbit through r: h = Q vQ and the energy give vr^2 + k vt^2 = c, with k = 1 - r^2/Q^2 and
                // c = 2 (1/r - 1/Q), both written with the factor Q - r to keep their precision and sign near Q = r, and divided
                // before they are multiplied, so a huge |Q| does not overflow. An apsis below r is the periapsis, and above r the
                // apoapsis of an ellipse; below 0 it is the a (1 + e) of a hyperbola, as ApoapsisFromStateVectors reports it. The
                // conic is an ellipse for |Q| > r, a hyperbola for |Q| < r and the line vr^2 = c for Q = -r.
                case Type.PERIAPSIS:
                case Type.APOAPSIS:
                {
                    double q = (value - rm) / value;
                    speeds = ClosestOnConic(q * ((value + rm) / value), 2 * q / rm, x0, y0);
                    break;
                }
                // the one circular orbit through r
                case Type.ECC when value == 0:
                    speeds = (0, vCirc);
                    break;
                // The parabola: the escape speed in any direction, the closest along the current velocity. The radial orbits,
                // vt = 0, have an eccentricity of 1 too, but are not parabolas.
                case Type.ECC when value == 1:
                {
                    double v0 = Math.Sqrt(x0 * x0 + y0 * y0);
                    double vEsc = Math.Sqrt(2 / rm);
                    speeds = v0 > 0 ? (vEsc * x0 / v0, vEsc * y0 / v0) : (0, vEsc);
                    break;
                }
                default:
                    speeds = ClosestOnEccCurve(rm, value, x0, y0, N);
                    break;
            }

            if (!(Statics.IsFinite(speeds.vr) && Statics.IsFinite(speeds.vt)))
                return null;

            // At an apsis the burn and its mirror image are equally cheap, and the sign of vr0 at a computed apsis is rounding
            // noise of about 1e-12, so take the one that reaches the new apsis next: falling to a lower periapsis, and climbing to
            // a higher apoapsis or out on a hyperbola. The other mirror costs less than about 2 APSIS_VR more.
            bool falling = Math.Abs(vr0) <= APSIS_VR ? type == Type.PERIAPSIS : vr0 < 0;

            return (falling ? -speeds.vr : speeds.vr, speeds.vt);
        }

        // in circular speeds: a start this close to an apsis is taken as at it
        private const double APSIS_VR = 1e-9;

        // Throws unless the final state (in scaled units, mu = 1) has the element asked for, as dev's check did after its solve.
        // Both apsides go through 1 + e, never the a (1 - e) of PeriapsisFromStateVectors, whose 1 - e cancels near e = 1, and the
        // apoapsis is compared as 1/Q, which is finite and precise for a huge or hyperbolic one. The floor is the rounding of
        // forming v + dv on a fast start.
        private static void CheckReached(double mu, V3 r, V3 v, double value, Type type, V3 rs, V3 v0, V3 vf, double target)
        {
            const double MAX_ERROR = 1e-6;

            double e = Astro.EccFromStateVectors(1.0, rs, vf);
            double floor = 1e-12 * (1 + v0.sqrMagnitude);

            double reached, wanted, tolerance;
            switch (type)
            {
                case Type.PERIAPSIS:
                    reached = V3.Cross(rs, vf).sqrMagnitude / (1 + e);
                    wanted = Math.Max(target, 0);
                    tolerance = MAX_ERROR * wanted + floor;
                    break;
                case Type.APOAPSIS:
                    reached = (2 / rs.magnitude - vf.sqrMagnitude) / (1 + e);
                    wanted = 1 / target;
                    tolerance = MAX_ERROR * Math.Abs(wanted) + floor;
                    break;
                default:
                    reached = e;
                    wanted = target;
                    tolerance = MAX_ERROR;
                    break;
            }

            if (Math.Abs(reached - wanted) <= tolerance)
                return;

            double achieved = type == Type.APOAPSIS ? 1 / reached : reached;
            throw new ConvergenceException(
                $"ChangeOrbitalElement.DeltaV({mu}, {r}, {v}, {value}, {type}): reached {achieved} for {target} in scaled units");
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

            // The radial and horizontal directions in the orbit plane, straight from r and v: the perifocal frame, rebuilt from
            // the elements, loses precision on a near-radial orbit, whose semi-latus rectum is tiny (|r| was off by 7e-5 at
            // vt = 1e-6 circular speeds). A radial orbit has no plane, and any plane through r will do.
            V3 rhat = r.normalized;
            V3 that = V3.Cross(V3.Cross(r, v), r).normalized;
            if (that.sqrMagnitude == 0)
                that = V3.Cross(V3.Cross(rhat, Math.Abs(rhat.x) < 0.9 ? V3.xaxis : V3.yaxis), rhat).normalized;

            V3 rs = r / scale.LengthScale;
            V3 v0 = v / scale.VelocityScale;
            double vr0 = V3.Dot(v0, rhat);
            double vt0 = V3.Dot(v0, that);
            double target = type == Type.ECC ? value : value / scale.LengthScale;

            (double vr, double vt)? burn = CheapestBurn(r.magnitude / scale.LengthScale, vr0, vt0, target, type);
            if (!burn.HasValue)
                throw new ConvergenceException($"ChangeOrbitalElement.DeltaV({mu}, {r}, {v}, {value}, {type}): no orbit reaches the target");

            V3 dv = (burn.Value.vr - vr0) * rhat + (burn.Value.vt - vt0) * that;
            CheckReached(mu, r, v, value, type, rs, v0, v0 + dv, target);

            return dv * scale.VelocityScale;
        }

        // The optguard parameters of these are unused, since no optimizer runs any more, and stay for the callers.
        public static V3 ChangePeriapsis(double mu, V3 r, V3 v, double peR, bool optguard = false)
        {
            if (peR < 0 || (peR > r.magnitude) | !Statics.IsFinite(peR))
                throw new ArgumentException($"Bad periapsis in ChangeOrbitalElement = {peR}");

            return DeltaV(mu, r, v, peR, Type.PERIAPSIS);
        }

        public static V3 ChangeApoapsis(double mu, V3 r, V3 v, double apR, bool optguard = false)
        {
            // 0 is no orbit, and the conic divides by it
            if (!Statics.IsFinite(apR) || (apR >= 0 && apR < r.magnitude))
                throw new ArgumentException($"Bad apoapsis in ChangeOrbitalElement = {apR}");

            return DeltaV(mu, r, v, apR, Type.APOAPSIS);
        }

        // a value from 0 to r is a periapsis, and any other an apoapsis (a negative one is a hyperbola's)
        public static V3 ChangeApsis(double mu, V3 r, V3 v, double valueR, bool optguard = false)
        {
            if (!Statics.IsFinite(valueR))
                throw new ArgumentException($"Bad apsis in ChangeOrbitalElement = {valueR}");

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
