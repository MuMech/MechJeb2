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
    public static class ChangeOrbitalElement
    {
        private static readonly ObjectPool<FsqpKktStop> _kktStopPool = new ObjectPool<FsqpKktStop>(() => new FsqpKktStop(), stop => stop.Detach());

        private enum Type { PERIAPSIS, APOAPSIS, ECC }

        private struct Args
        {
            public V3 P;
            public V3 Q;
            public double Value;
            public Type Type;
        }

        private static void NLPFunction2(double[] x, double[] fi, double[,] jac, object obj)
        {
            var dv0 = new DualV3(x[0], x[1], 0, 1, 0, 0);
            var dv1 = new DualV3(x[0], x[1], 0, 0, 1, 0);

            var args = (Args)obj;
            V3 p = args.P;
            V3 q = args.Q;
            double value = args.Value;
            Type type = args.Type;

            Dual sqM0 = dv0.sqrMagnitude;
            Dual sqM1 = dv1.sqrMagnitude;

            fi[0] = sqM0.M;
            jac[0, 0] = sqM0.D;
            jac[0, 1] = sqM1.D;

            switch (type)
            {
                case Type.PERIAPSIS:
                    Dual peR0 = Astro.PeriapsisFromStateVectors(1.0, p, q + dv0) - value;
                    Dual peR1 = Astro.PeriapsisFromStateVectors(1.0, p, q + dv1) - value;
                    fi[1] = peR0.M;
                    jac[1, 0] = peR0.D;
                    jac[1, 1] = peR1.D;
                    break;
                case Type.APOAPSIS:
                    Dual apR0 = 1.0 / Astro.ApoapsisFromStateVectors(1.0, p, q + dv0) - 1.0 / value;
                    Dual apR1 = 1.0 / Astro.ApoapsisFromStateVectors(1.0, p, q + dv1) - 1.0 / value;
                    fi[1] = apR0.M;
                    jac[1, 0] = apR0.D;
                    jac[1, 1] = apR1.D;
                    break;
                case Type.ECC:
                    Dual ecc0 = Astro.EccFromStateVectors(1.0, p, q + dv0) - value;
                    Dual ecc1 = Astro.EccFromStateVectors(1.0, p, q + dv1) - value;
                    fi[1] = ecc0.M;
                    jac[1, 0] = ecc0.D;
                    jac[1, 1] = ecc1.D;
                    break;
            }
        }

        private static void NLPFunction(double[] x, double[] fi, object obj)
        {
            var dv = new V3(x[0], x[1], 0);

            var args = (Args)obj;
            V3 p = args.P;
            V3 q = args.Q;
            double value = args.Value;
            Type type = args.Type;

            fi[0] = dv.sqrMagnitude;

            switch (type)
            {
                case Type.PERIAPSIS:
                    fi[1] = Astro.PeriapsisFromStateVectors(1.0, p, q + dv) - value;
                    break;
                case Type.APOAPSIS:
                    fi[1] = 1.0 / Astro.ApoapsisFromStateVectors(1.0, p, q + dv) - 1.0 / value;
                    break;
                case Type.ECC:
                    double ecc = Astro.EccFromStateVectors(1.0, p, q + dv);
                    fi[1] = ecc - value;
                    break;
            }
        }

        // The burn to the circular orbit through p, in scaled perifocal coordinates (mu = 1): eccentricity 0 is the one point
        // (vr, vt) = (0, 1 / sqrt(r)), with the angular momentum kept (vt0 >= 0 in the perifocal frame).
        private static V3 CircularizeBurn(V3 p, V3 q)
        {
            double rm = p.magnitude;
            V3 rhat = p / rm;
            V3 that = V3.Cross(V3.zaxis, rhat);
            return -V3.Dot(q, rhat) * rhat + (1 / Math.Sqrt(rm) - V3.Dot(q, that)) * that;
        }

        // The cheapest burn in the orbit plane to a periapsis 0 < rp < r or to an eccentricity e > 0, in scaled perifocal
        // coordinates (mu = 1), or null for any other target. The orbits through p that reach the target form a curve of final
        // (radial, horizontal) speeds (vr, vt), with one parameter x:
        // - periapsis: the periapsis speed vp = vmin / (1 - x^2), x in [0, 1), from vmin, whose apoapsis is r, upwards;
        //   vt = rp vp / r and the energy gives vr, which grows as x away from the apsis.
        // - eccentricity: the true anomaly nu at p; h = sqrt(r (1 + e cos nu)), vt = h / r and vr = e sin nu / h.
        // Both elements depend on the speeds only through vr^2 and vt^2, so the cheapest burn keeps the sign of both: the curve
        // keeps the direction of the angular momentum (vt > 0), and the periapsis one the sign of vr too. Every point of the
        // curve reaches the target exactly; the burn is the cheapest of N samples, each local minimum refined with Brent's method
        // between the samples on either side of it.
        private static V3? CheapestBurnOnCurve(V3 p, V3 q, double value, Type type)
        {
            const int N = 64;
            // the samples across the dip of a near-parabolic ellipse, out to about 13 of its widths on each side
            const int DIP = 8;
            const double DIP_STEP = 0.4;

            double rm = p.magnitude;
            V3 rhat = p / rm;
            // the perifocal frame has the angular momentum along +z, so vt0 > 0
            V3 that = V3.Cross(V3.zaxis, rhat);
            double vr0 = V3.Dot(q, rhat);
            double vt0 = V3.Dot(q, that);

            var xs = new List<double>(N + 2 * DIP + 1);
            bool periodic = false;
            double lo, hi;
            switch (type)
            {
                case Type.PERIAPSIS when value > 0 && value < rm:
                    lo = 0;
                    hi = 1;
                    for (int i = 0; i < N; i++)
                        xs.Add(i * (hi - lo) / N);
                    break;
                case Type.ECC when value > 0 && value < 1:
                    // the whole ellipse, with apoapsis nu = pi inside the range
                    lo = 0;
                    hi = 2 * Math.PI;
                    periodic = true;
                    for (int i = 0; i < N; i++)
                        xs.Add(i * (hi - lo) / N);
                    // Near e = 1 the orbits around nu = pi are near-radial ellipses, which the cheapest burn can be: h dips to
                    // sqrt(r (1 - e)) there, over a width of about w = sqrt(2 (1 - e) / e), which the grid can miss once w
                    // nears its step.
                    double w = Math.Sqrt(2 * (1 - value) / value);
                    if (w < 2 * (hi - lo) / N)
                    {
                        for (int j = -DIP; j <= DIP; j++)
                            xs.Add(Math.PI + w * Math.Sinh(j * DIP_STEP));
                        xs.Sort();
                        // the grid has nu = pi too, and a sample twice would leave a bracket of zero width on one side of it
                        for (int i = xs.Count - 1; i > 0; i--)
                            if (xs[i] == xs[i - 1])
                                xs.RemoveAt(i);
                    }

                    break;
                case Type.ECC when value >= 1:
                    hi = value > 1 ? Statics.SafeAcos(-1 / value) : Math.PI;
                    lo = -hi;
                    // half a step off the ends, where h = 0
                    for (int i = 0; i < N; i++)
                        xs.Add(lo + (i + 0.5) * (hi - lo) / N);
                    break;
                default:
                    return null;
            }

            double vpMin = Math.Sqrt(2 * rm / (value * (rm + value)));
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

                // the sample itself can be the minimum, at the end x = 0 of the periapsis curve
                if (costs[i] < bestCost)
                {
                    bestX = xs[i];
                    bestCost = costs[i];
                }

                // between the samples on either side, across the wrap of the ellipse, or out to the ends of an open curve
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

            (double vr, double vt) = Speeds(bestX);
            return (vr - vr0) * rhat + (vt - vt0) * that;

            (double vr, double vt) Speeds(double x)
            {
                if (type == Type.PERIAPSIS)
                {
                    double vp = vpMin / (1 - x * x);
                    // vr^2 = vp^2 (1 - rp^2/r^2) - 2 (r - rp) / (r rp) = (1 - rp^2/r^2) (vp^2 - vmin^2), without the cancellation
                    double vr = vpMin * x * Math.Sqrt((2 - x * x) * (1 - value * value / (rm * rm))) / (1 - x * x);
                    return (vr0 < 0 ? -vr : vr, value * vp / rm);
                }

                // 1 + e cos nu as (1 - e) + 2 e cos^2(nu / 2), which keeps its precision near the apoapsis of a near-parabolic ellipse
                double c = Math.Cos(x / 2);
                double h = Math.Sqrt(rm * Math.Max(1 - value + 2 * value * c * c, 0));
                return (value * Math.Sin(x) / h, h / rm);
            }

            double Cost(double x, object? o)
            {
                (double vr, double vt) = Speeds(x);
                double cost = (vr - vr0) * (vr - vr0) + (vt - vt0) * (vt - vt0);
                return double.IsNaN(cost) || double.IsInfinity(cost) ? double.MaxValue : cost;
            }
        }

        private static V3 DeltaV(double mu, V3 r, V3 v, double value, Type type, bool optguard = false)
        {
            if (!Statics.IsFinite(mu))
                throw new ArgumentException("bad mu in ChangeOrbitalElement");
            if (!r.IsFinite())
                throw new ArgumentException("bad r in ChangeOrbitalElement");
            if (!v.IsFinite())
                throw new ArgumentException("bad v in ChangeOrbitalElement");

            const int MAXITS = 1000;
            // relative, or absolute for the eccentricity: the solves that converge are within 1e-9
            const double MAX_ERROR = 1e-6;

            const int NVARIABLES = 2;
            const int NEQUALITYCONSTRAINTS = 1;
            const int NINEQUALITYCONSTRAINTS = 0;

            double[] x0 = new double[NVARIABLES];

            var scale = Scale.Create(mu, r.magnitude);

            (V3 p, V3 q, Q3 rot) = Astro.PerifocalFromStateVectors(mu, r, v);

            p /= scale.LengthScale;
            q /= scale.VelocityScale;

            x0[0] = 0; // maneuver vy
            x0[1] = 0; // maneuver vy

            var args = new Args { P = p, Q = q, Value = type == Type.ECC ? value : value / scale.LengthScale, Type = type };

            if (type == Type.ECC && args.Value == 0)
                return rot * CircularizeBurn(p, q) * scale.VelocityScale;

            V3? burn = CheapestBurnOnCurve(p, q, args.Value, type);
            if (burn.HasValue)
                return rot * burn.Value * scale.VelocityScale;

            // For adjusting ecc, SQP gets hung up on derivatives crossing parabolic orbits,
            // so use a first pass with AUL, then refine the output of that with SQP.
            alglib.minnlccreate(NVARIABLES, x0, out alglib.minnlcstate state);
            alglib.minnlcsetalgoaul2(state, MAXITS);
            alglib.minnlcsetcond(state, 0, MAXITS);
            alglib.minnlcsetnlc(state, NEQUALITYCONSTRAINTS, NINEQUALITYCONSTRAINTS);
#if DEBUG && !NO_OPTGUARD
            const double DIFFSTEP = 1e-7;
            alglib.minnlcoptguardsmoothness(state);
            alglib.minnlcoptguardgradient(state, DIFFSTEP);
#endif
            alglib.minnlcoptimize(state, NLPFunction2, null, args);
            alglib.minnlcresults(state, out double[] x1, out alglib.minnlcreport rep1);

            alglib.minnlccreate(NVARIABLES, x1, out alglib.minnlcstate state2);
            alglib.minnlcsetalgosqp(state2);
            alglib.minnlcsetcond(state2, 0, MAXITS);
            alglib.minnlcsetnlc(state2, NEQUALITYCONSTRAINTS, NINEQUALITYCONSTRAINTS);
#if DEBUG && !NO_OPTGUARD
            alglib.minnlcoptguardsmoothness(state2);
            alglib.minnlcoptguardgradient(state2, DIFFSTEP);
#endif
            FsqpKktStop kktStop = _kktStopPool.Borrow();
            alglib.minnlcoptimize(state2, NLPFunction2, kktStop.Attach(state2), args);
            _kktStopPool.Release(kktStop);
            alglib.minnlcresults(state2, out double[] x2, out alglib.minnlcreport rep2);

            if (rep2.terminationtype < 0)
                throw new ConvergenceException(
                    $"ChangeOrbitalElement.DeltaV({mu}, {r}, {v}, {value}, {type}): SQP solver terminated abnormally: {rep2.terminationtype}"
                );

            if (optguard)
            {
                alglib.minnlcoptguardresults(state, out alglib.optguardreport ogrep);
                if (ogrep.badgradsuspected || ogrep.nonc0suspected || ogrep.nonc1suspected)
                    throw new Exception("alglib optguard caught an error, i should report better on errors now");
            }

            // a positive termination type includes stopping at the iteration limit: check that the orbit has the element asked for
            V3 qf = q + new V3(x2[0], x2[1], 0);
            double achieved = type switch
            {
                Type.PERIAPSIS => Astro.PeriapsisFromStateVectors(1.0, p, qf),
                Type.APOAPSIS  => Astro.ApoapsisFromStateVectors(1.0, p, qf),
                _              => Astro.EccFromStateVectors(1.0, p, qf)
            };
            double tolerance = type == Type.ECC ? MAX_ERROR : MAX_ERROR * Math.Abs(args.Value);
            if (!(Math.Abs(achieved - args.Value) <= tolerance))
                throw new ConvergenceException(
                    $"ChangeOrbitalElement.DeltaV({mu}, {r}, {v}, {value}, {type}): reached {achieved} for {args.Value} in scaled units (termination type {rep2.terminationtype})");

            return rot * new V3(x2[0], x2[1], 0) * scale.VelocityScale;
        }

        public static V3 ChangePeriapsis(double mu, V3 r, V3 v, double peR, bool optguard = false)
        {
            if (peR < 0 || (peR > r.magnitude) | !Statics.IsFinite(peR))
                throw new ArgumentException($"Bad periapsis in ChangeOrbitalElement = {peR}");

            return DeltaV(mu, r, v, peR, Type.PERIAPSIS, optguard);
        }

        public static V3 ChangeApoapsis(double mu, V3 r, V3 v, double apR, bool optguard = false)
        {
            // 0 is no orbit, and the constraint divides by it
            if (!Statics.IsFinite(apR) || (apR >= 0 && apR < r.magnitude))
                throw new ArgumentException($"Bad apoapsis in ChangeOrbitalElement = {apR}");

            return DeltaV(mu, r, v, apR, Type.APOAPSIS, optguard);
        }

        public static V3 ChangeApsis(double mu, V3 r, V3 v, double valueR, bool optguard = false)
        {
            if (!Statics.IsFinite(valueR))
                throw new ArgumentException($"Bad apoapsis in ChangeOrbitalElement = {valueR}");

            return valueR <= r.magnitude ? DeltaV(mu, r, v, valueR, Type.PERIAPSIS, optguard) : DeltaV(mu, r, v, valueR, Type.APOAPSIS, optguard);
        }

        // Vis-viva fixes the speed for a semi-major axis whatever the direction, so the cheapest burn keeps the direction of v and
        // only changes the speed: v^2 = mu (2/r - 1/a). No optimizer is needed, and optguard is unused.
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

            return DeltaV(mu, r, v, ecc, Type.ECC, optguard);
        }
    }
}
