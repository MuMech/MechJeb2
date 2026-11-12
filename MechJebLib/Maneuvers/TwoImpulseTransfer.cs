/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Lambert;
using MechJebLib.Primitives;
using MechJebLib.TwoBody;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Maneuvers
{
    public static class TwoImpulseTransfer
    {
        private struct Args
        {
            public V3 R1;
            public V3 V1;
            public V3 R2;
            public V3 V2;
            public bool Capture;
        }

        // the period of the orbit, or of a circular one at this radius for a hyperbola
        private static double Period(double mu, V3 r, V3 v) =>
            Astro.SmaFromStateVectors(mu, r, v) > 0 ? Astro.PeriodFromStateVectors(mu, r, v) : TAU * Sqrt(Powi(r.magnitude, 3) / mu);

        // How far the search for a window steps: the synodic period, which can be infinite for orbits of the same size, so limited
        // to the far end of what anyone would wait for.  With a hyperbola there is no synodic period, this is only a scale for the search.
        private static double SearchPeriod(double mu, V3 r1, V3 v1, V3 r2, V3 v2)
        {
            const double MAX_ORBITS = 1e4;

            double t1 = Period(mu, r1, v1);
            double t2 = Period(mu, r2, v2);
            int sign = Sign(V3.Dot(V3.Cross(r1, v1), V3.Cross(r2, v2)));
            return Min(Abs(1.0 / (1.0 / t1 - sign / t2)), MAX_ORBITS * Min(t1, t2));
        }

        private static (V3 dv1, V3 dv2) LambertFunction(double dt, double tt, double offset, Args args)
        {
            V3 r1 = args.R1;
            V3 v1 = args.V1;
            V3 r2 = args.R2;
            V3 v2 = args.V2;

            (V3 rburn, V3 vburn) = Shepperd.Solve(1.0, dt, r1, v1);
            (V3 rf2, V3 vf2) = Shepperd.Solve(1.0, dt + tt + offset, r2, v2);
            (V3 vi, V3 vf) = Russell.Solve(1.0, rburn, rf2, tt, TransferGeometry.Prograde, 0, V3.Cross(rburn, vburn));

            return (vi - vburn, vf2 - vf);
        }

        private static double Cost(double dt, double tt, double offset, Args args)
        {
            // transfer time must be positive; the Lambert solver has no solution for tt <= 0
            if (tt <= 0)
                return 1e+300;

            (V3 dv1, V3 dv2) = LambertFunction(dt, tt, offset, args);

            return args.Capture ? dv1.magnitude + dv2.magnitude : dv1.magnitude;
        }

        // the cost of a cell of the scan: a cell the Lambert solver can't solve (a transfer angle of nearly 0 or 180°) is no
        // candidate, rather than the end of the search
        private static double ScanCost(double dt, double tt, double offset, Args args)
        {
            try
            {
                double c = Cost(dt, tt, offset, args);
                return IsFinite(c) ? c : double.MaxValue;
            }
            catch (Exception)
            {
                return double.MaxValue;
            }
        }

        private static void NLPFunction(double[] x, ref double func, object obj) => func = Cost(x[0], x[1], x[2], (Args)obj);

        // the problem in units of mu = 1 and the geometric mean of the radii, with the target turned into the chaser's plane if coplanar
        private static (Scale scale, Args args) Normalize(double mu, V3 r1, V3 v1, V3 r2, V3 v2, bool coplanar, bool capture)
        {
            var scale = Scale.Create(mu, Sqrt(r1.magnitude * r2.magnitude));

            if (coplanar)
            {
                // this rotation changes the target orbit to be coplanar
                V3 hhat1 = V3.Cross(r1, v1).normalized;
                V3 hhat2 = V3.Cross(r2, v2).normalized;
                var toCoplanar = Q3.FromToRotation(hhat2, hhat1);

                r2 = toCoplanar * r2;
                v2 = toCoplanar * v2;
            }

            var args = new Args
            {
                R1 = r1 / scale.LengthScale,
                V1 = v1 / scale.VelocityScale,
                R2 = r2 / scale.LengthScale,
                V2 = v2 / scale.VelocityScale,
                Capture = capture
            };

            return (scale, args);
        }

        private static (V3 dv1, double dt1, V3 dv2, double dt2) Maneuver(double mu, V3 r1, V3 v1, V3 r2, V3 v2, double dtguess, double offsetGuess,
            bool coplanar = true, bool capture = true, double dtmin = double.NegativeInfinity,
            double dtmax = double.PositiveInfinity,
            double ttmin = double.NegativeInfinity, double ttmax = double.PositiveInfinity, double offsetMin = double.NegativeInfinity,
            double offsetMax = double.PositiveInfinity, bool optguard = false, double ttguess = double.NaN, double stpmax = double.NaN)
        {
            if (!IsFinite(mu))
                throw new ArgumentException("bad mu in ChangeOrbitalElement");
            if (!r1.IsFinite())
                throw new ArgumentException("bad r1 in ChangeOrbitalElement");
            if (!v1.IsFinite())
                throw new ArgumentException("bad v1 in ChangeOrbitalElement");
            if (!r2.IsFinite())
                throw new ArgumentException("bad r2 in ChangeOrbitalElement");
            if (!v2.IsFinite())
                throw new ArgumentException("bad v2 in ChangeOrbitalElement");

            const double DIFFSTEP = 1e-6;
            const double EPSX = 1e-9;
            const int MAXITS = 1000;

            const int NVARIABLES = 3;

            double[] x = new double[NVARIABLES];

            (Scale scale, Args args) = Normalize(mu, r1, v1, r2, v2, coplanar, capture);

            dtguess /= scale.TimeScale;
            ttguess /= scale.TimeScale;
            stpmax /= scale.TimeScale;
            offsetGuess /= scale.TimeScale;
            dtmin /= scale.TimeScale;
            dtmax /= scale.TimeScale;
            ttmin /= scale.TimeScale;
            ttmax /= scale.TimeScale;
            offsetMin /= scale.TimeScale;
            offsetMax /= scale.TimeScale;

            if (!IsFinite(ttguess))
                (_, _, ttguess, _) = Astro.HohmannTransferParameters(1.0, args.R1, args.R2);

            x[0] = dtguess;
            x[1] = ttguess;
            x[2] = offsetGuess;

            double[] bndl = { dtmin, ttmin, offsetMin };
            double[] bndu = { dtmax, ttmax, offsetMax };

            alglib.minbleiccreatef(x, DIFFSTEP, out alglib.minbleicstate state);
            alglib.minbleicsetbc(state, bndl, bndu);
            alglib.minbleicsetcond(state, 0.0, 0.0, EPSX, MAXITS);
            alglib.minbleicsetstpmax(state, IsFinite(stpmax) ? stpmax : SearchPeriod(1.0, args.R1, args.V1, args.R2, args.V2) / 2);

            if (optguard)
            {
                alglib.minbleicoptguardsmoothness(state);
            }

            alglib.minbleicoptimize(state, NLPFunction, null, args);
            alglib.minbleicresults(state, out x, out alglib.minbleicreport rep);

            if (rep.terminationtype < 0)
                throw new Exception(
                    $"TwoImpulseTransfer.Maneuver({mu}, {r1}, {v1}, {r2}, {v2}): CG solver terminated abnormally: {rep.terminationtype}"
                );

            if (optguard)
            {
                alglib.minbleicoptguardresults(state, out alglib.optguardreport ogrep);
                if (ogrep.badgradsuspected)
                    throw new MechJebLibException("badgradsuspected error");
                if (ogrep.nonc0suspected)
                    throw new MechJebLibException("nonc0suspected error");
                if (ogrep.nonc1suspected)
                    throw new MechJebLibException("nonc1suspected error");
            }

            (V3 dv1, V3 dv2) = LambertFunction(x[0], x[1], x[2], args);

            return (dv1 * scale.VelocityScale, x[0] * scale.TimeScale, dv2 * scale.VelocityScale, (x[0] + x[1]) * scale.TimeScale);
        }

        private static (V3 dv1, double dt1, V3 dv2, double dt2) ManeuverInternal(double mu, V3 r1, V3 v1, V3 r2, V3 v2, double dtguess,
            double lagTime = double.NaN, bool coplanar = true, bool rendezvous = true, bool capture = true,
            bool fixedtime = false, bool optguard = false)
        {
            V3 dv1, dv2;
            double dt1, dt2;

            double dtmin = double.NegativeInfinity;
            double dtmax = double.PositiveInfinity;

            if (fixedtime)
            {
                dtmin = dtguess;
                dtmax = dtguess;
            }

            if (rendezvous)
            {
                double offsetGuess = 0;
                double offsetMin = 0;
                double offsetMax = 0;
                if (IsFinite(lagTime))
                {
                    offsetMin = -lagTime;
                    offsetMax = -lagTime;
                    offsetGuess = -lagTime;
                }

                (dv1, dt1, dv2, dt2) =
                    Maneuver(mu, r1, v1, r2, v2, dtguess, offsetGuess, dtmin: dtmin, dtmax: dtmax, offsetMin: offsetMin, offsetMax: offsetMax,
                        coplanar: coplanar, capture: capture, optguard: optguard);
            }
            else
            {
                (dv1, dt1, dv2, dt2) =
                    Maneuver(mu, r1, v1, r2, v2, dtguess, 0, dtmin: dtmin, dtmax: dtmax, coplanar: coplanar, capture: capture, optguard: optguard);

                // we have to try the other side of the target orbit since we might get eg. the DN instead of the AN when the AN is closer
                // (this may be insufficient and may need more of a search box but then we're O(N^2) and i think basinhopping or porkchop
                // plots will be the better solution)
                double targetPeriod = Period(mu, r2, v2);

                (V3 a, double b, V3 c, double d) =
                    Maneuver(mu, r1, v1, r2, v2, dtguess, targetPeriod * 0.5, coplanar, capture, optguard: optguard);

                if (b > 0 && (b < dt1 || dt1 < 0))
                {
                    dv1 = a;
                    dt1 = b;
                    dv2 = c;
                    dt2 = d;
                }
            }

            return (dv1, dt1, dv2, dt2);
        }

        // A single search can leave the basin of the nearest window and settle on a long, eccentric transfer while a cheaper
        // one burns earlier.  This scans the burn time from now to the burn of the transfer found, and the transfer time up
        // to a few Hohmann times, refines the cheapest local minima of the scan, and keeps the cheapest transfer that burns
        // in the future, no later than the one found.
        private static (V3 dv1, double dt1, V3 dv2, double dt2) CheapestRendezvousUpTo(double mu, V3 r1, V3 v1, V3 r2, V3 v2,
            (V3 dv1, double dt1, V3 dv2, double dt2) found, double offset, bool coplanar, bool capture, bool optguard)
        {
            const int BURN_TIMES_PER_PERIOD = 32;
            const int MAX_BURN_TIMES = 256; // a burn hundreds of orbits away is scanned more coarsely
            const int TRANSFER_TIMES = 32;
            const double MAX_HOHMANN_TIMES = 4;
            const int REFINED_MINIMA = 4;
            const double ON_BOUND = 1e-6; // of a cell

            // an earlier transfer replaces the one found only when it is cheaper by more than this share, well above the noise
            // of the Lambert solver close to a half revolution
            const double MIN_SAVING = 0.01;

            (Scale scale, Args args) = Normalize(mu, r1, v1, r2, v2, coplanar, capture);

            double dtEnd = found.dt1 / scale.TimeScale;
            double offsetScaled = offset / scale.TimeScale;
            double period = Min(Period(1.0, args.R1, args.V1), Period(1.0, args.R2, args.V2));
            (_, _, double hohmannTime, _) = Astro.HohmannTransferParameters(1.0, args.R1, args.R2);
            double ttMax = MAX_HOHMANN_TIMES * hohmannTime;

            int nDt = (int)Min(Max(Ceiling(dtEnd / period * BURN_TIMES_PER_PERIOD), 1), MAX_BURN_TIMES);
            double hDt = dtEnd / nDt;
            double hTt = ttMax / TRANSFER_TIMES;

            double[,] cost = new double[nDt + 1, TRANSFER_TIMES];
            for (int i = 0; i <= nDt; i++)
            for (int j = 0; j < TRANSFER_TIMES; j++)
                cost[i, j] = ScanCost(i * hDt, (j + 1) * hTt, offsetScaled, args);

            var minima = new List<(double cost, int i, int j)>();
            for (int i = 0; i <= nDt; i++)
            for (int j = 0; j < TRANSFER_TIMES; j++)
            {
                bool isMinimum = true;
                for (int di = -1; di <= 1 && isMinimum; di++)
                for (int dj = -1; dj <= 1; dj++)
                {
                    int ni = i + di;
                    int nj = j + dj;
                    if (ni < 0 || ni > nDt || nj < 0 || nj >= TRANSFER_TIMES || cost[ni, nj] >= cost[i, j])
                        continue;
                    isMinimum = false;
                    break;
                }

                if (isMinimum)
                    minima.Add((cost[i, j], i, j));
            }

            minima.Sort((a, b) => a.cost.CompareTo(b.cost));

            (V3 dv1, double dt1, V3 dv2, double dt2) best = found;
            double bestCost = capture ? found.dv1.magnitude + found.dv2.magnitude : found.dv1.magnitude;

            for (int k = 0; k < Min(REFINED_MINIMA, minima.Count); k++)
            {
                (_, int i, int j) = minima[k];

                // steps of at most a cell, so that each minimum is followed down its own valley instead of jumping into another one.
                // A refine that fails leaves the transfers found so far
                V3 dv1, dv2;
                double dt1, dt2;
                try
                {
                    (dv1, dt1, dv2, dt2) =
                        Maneuver(mu, r1, v1, r2, v2, i * hDt * scale.TimeScale, offset, coplanar, capture, 0, found.dt1, ttmax: ttMax * scale.TimeScale,
                            offsetMin: offset, offsetMax: offset, optguard: optguard, ttguess: (j + 1) * hTt * scale.TimeScale,
                            stpmax: period / BURN_TIMES_PER_PERIOD * scale.TimeScale);
                }
                catch (Exception)
                {
                    continue;
                }

                double c = capture ? dv1.magnitude + dv2.magnitude : dv1.magnitude;

                // a burn on the bound at now is the end of a slope that goes on down into the past, not a window
                if (dt1 / scale.TimeScale > ON_BOUND * hDt && c < bestCost * (1 - MIN_SAVING))
                {
                    best = (dv1, dt1, dv2, dt2);
                    bestCost = c;
                }
            }

            return best;
        }

        public static (V3 dv1, double dt1, V3 dv2, double dt2) NextManeuver(double mu, V3 r1, V3 v1, V3 r2, V3 v2, int maxiter = 50,
            double lagTime = double.NaN, bool coplanar = true, bool rendezvous = true, bool capture = true,
            bool fixedTime = false, bool optguard = false)
        {
            Print($"[MechJebLib] Maneuvers.NextManeuver.TwoImpulseTransfer({mu}, {r1}, {r2}, {v1}, {v2}, maxiter: {maxiter}, lagTime: {lagTime}, coplanar: {coplanar}, rendezvous: {rendezvous}, capture: {capture}, fixedTime: {fixedTime}, optguard: {optguard})");

            double synodicPeriod = SearchPeriod(mu, r1, v1, r2, v2);

            if (fixedTime)
                return ManeuverInternal(mu, r1, v1, r2, v2, 0, coplanar: coplanar, rendezvous: rendezvous, capture: capture, optguard: optguard,
                    lagTime: lagTime, fixedtime: true);

            double dtguess = 0;
            for (int iter = 0; iter < maxiter; iter++)
            {
                (V3 dv1, double dt1, V3 dv2, double dt2) = ManeuverInternal(mu, r1, v1, r2, v2, dtguess, coplanar: coplanar, rendezvous: rendezvous,
                    capture: capture, optguard: optguard, lagTime: lagTime);

                if (dt1 > 0)
                {
                    if (!rendezvous)
                        return (dv1, dt1, dv2, dt2);

                    // the search for an earlier, cheaper window only improves on the transfer found: if it fails, that transfer stands
                    try
                    {
                        return CheapestRendezvousUpTo(mu, r1, v1, r2, v2, (dv1, dt1, dv2, dt2), IsFinite(lagTime) ? -lagTime : 0, coplanar,
                            capture, optguard);
                    }
                    catch (Exception)
                    {
                        return (dv1, dt1, dv2, dt2);
                    }
                }
                dtguess += synodicPeriod * 0.10;
            }

            throw new MechJebLibException("[MechJebLib] Maneuvers.NextManeuver.TwoImpulseTransfer(): too many iterations");
        }
    }
}
