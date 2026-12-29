/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Linq;
using MechJebLib.Functions;
using MechJebLib.Lambert;
using MechJebLib.Primitives;
using MechJebLib.TwoBody;
using MechJebLib.Utils;
using static System.Math;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.Maneuvers
{
    public class FineTuneClosestApproachToCelestial
    {
        private V3 _r0;
        private V3 _v0;
        private V3 _r1;
        private V3 _v1;
        private double _soi;
        private double _peR;
        private double _mu1;
        private double _cosInc;
        private TransferGeometry _direction;

        private Scale _planetScale;

        private void NLPFunctionColumn(Dual[] x, double[] fi, double[,] jac, int i)
        {
            DualV3 rsoi, vsoi, dv1, dv2;

            try
            {
                (rsoi, vsoi, dv1, dv2) = EvaluateTrajectory(x);
            }
            catch (Exception)
            {
                fi[0] = 1e300;
                return;
            }

            Dual fi0 = 0.5 * dv1.sqrMagnitude;
            fi[0] = fi0.M;
            jac[0, i] = fi0.D;
            Dual periapsis = Astro.PeriapsisFromStateVectors(_mu1, rsoi, vsoi);
            // when _peR is zero, drive the periapsis to zero directly rather than normalizing (which would be NaN/Inf)
            Dual fi1 = _peR > 0 ? periapsis / _peR - 1.0 : periapsis;
            fi[1] = fi1.M;
            jac[1, i] = fi1.D;
            Dual fi2 = IsFinite(_cosInc) && _peR > 0 ? DualV3.Cross(rsoi, vsoi).normalized.z - _cosInc : 0;
            fi[2] = fi2.M;
            jac[2, i] = fi2.D;
            fi[3] = dv2.x.M;
            jac[3, i] = dv2.x.D;
            fi[4] = dv2.y.M;
            jac[4, i] = dv2.y.D;
            fi[5] = dv2.z.M;
            jac[5, i] = dv2.z.D;
            Dual fi6 = DualV3.Dot(rsoi.normalized, vsoi.normalized);
            fi[6] = fi6.M;
            jac[6, i] = fi6.D;
        }

        private readonly Dual[] _duals = new Dual[NVARIABLES];
        private readonly FsqpKktStop _kktStop = new FsqpKktStop();

        private void NLPFunction(double[] x, double[] fi, double[,] jac, object? obj = null)
        {
            for (int i = 0; i < x.Length; i++)
            {
                for (int j = 0; j < x.Length; j++)
                    _duals[j] = new Dual(x[j], i == j ? 1.0 : 0.0);

                NLPFunctionColumn(_duals, fi, jac, i);
            }
        }

        private (DualV3 rsoi, DualV3 vsoi, DualV3 dv1, DualV3 dv2) EvaluateTrajectory(Dual[] x)
        {
            if (x.Any(v => !IsFinite(v.M)))
                throw new Exception("invalid value");

            Dual dt1 = x[0]; // coast time on initial orbit to burn
            Dual dt2 = x[1]; // coast time after burn to soi interface

            var rsoiSph = new DualV3(_soi, x[2], x[3]); // spherical position at soi boundary
            var vsoiSph = new DualV3(x[4], x[5], x[6]); // spherical velocity at soi boundary

            DualV3 rsoi = rsoiSph.sph2cart;
            DualV3 vsoi = vsoiSph.sph2cart;

            // propagate initial orbit to burn
            (DualV3 r0Burn, DualV3 v0Burn) = RussellKepler.Solve(1.0, dt1, _r0, _v0);
            // propagate celestial to soi intercept time
            (DualV3 rf1, DualV3 vf1) = RussellKepler.Solve(1.0, dt1 + dt2, _r1, _v1);

            // convert soi intercept to central-body coordinates
            DualV3 rsoi2 = rf1 + rsoi;
            DualV3 vsoi2 = vf1 + vsoi;

            (DualV3 vi, DualV3 vf) = Russell.Solve(1.0, r0Burn, rsoi2, dt2, _direction);
            return (rsoi, vsoi, vi - v0Burn, vsoi2 - vf);
        }

        private (V3 rsoi, V3 vsoi, V3 dv1, V3 dv2) EvaluateTrajectory(double[] x)
        {
            for (int j = 0; j < x.Length; j++)
                _duals[j] = new Dual(x[j]);

            (DualV3 rsoi, DualV3 vsoi, DualV3 dv1, DualV3 dv2) = EvaluateTrajectory(_duals);

            return (rsoi.M, vsoi.M, dv1.M, dv2.M);
        }

        private const int NUM_EQUALITY_CONSTRAINTS = 5;
        private const int NUM_INEQUALITY_CONSTRAINTS = 1;
        private const int MAXITS = 500;

        // in the scaled units of the constraints, as InterplanetaryTransfer's "significantly infeasible"
        private const double MAX_CONSTRAINT_ERROR = 1e-4;
        private const int NVARIABLES = 7;

        public (V3 dv, double dt1, double dt2) Maneuver(double mu0, V3 r0, V3 v0, double mu1, V3 r1, V3 v1, double soi, double tsoi, double peR, double dt = double.NaN, double inc = double.NaN)
        {
            Print($"FineTuneClosestApproachToCelestial.Maneuver({mu0:G17}, {r0}, {v0}, {mu1:G17}, {r1}, {v1}, {soi:G17}, {tsoi:G17}, {peR:G17}, {dt:G17}, {inc:G17})");
            Check.PositiveFinite(mu0);
            Check.Finite(r0);
            Check.Finite(v0);
            Check.PositiveFinite(mu1);
            Check.Finite(r1);
            Check.Finite(v1);
            Check.PositiveFinite(soi);
            Check.PositiveFinite(tsoi); // the coast to the SOI: a burn after the encounter, or an orbit that never leaves, has none
            Check.NonNegativeFinite(peR);

            _planetScale = Scale.Create(mu0, Sqrt(r0.magnitude * r1.magnitude));

            _soi = soi / _planetScale.LengthScale;
            _peR = peR / _planetScale.LengthScale;
            _mu1 = mu1 / mu0; // moon's GM in planet-normalized units (mu0 -> 1)
            _r0 = r0 / _planetScale.LengthScale;
            _v0 = v0 / _planetScale.VelocityScale;
            _r1 = r1 / _planetScale.LengthScale;
            _v1 = v1 / _planetScale.VelocityScale;
            dt /= _planetScale.TimeScale;
            _cosInc = Cos(inc);

            double[] x0 = new double[NVARIABLES];

            x0[0] = 0;
            x0[1] = tsoi / _planetScale.TimeScale;

            (V3 rsoi2, V3 vsoi2) = RussellKepler.Solve(1.0, x0[1], _r0, _v0);
            (V3 rf1, V3 vf1) = RussellKepler.Solve(1.0, x0[1], _r1, _v1);

            V3 rsoi = rsoi2 - rf1;
            V3 vsoi = vsoi2 - vf1;

            V3 rsoiSph = rsoi.cart2sph;
            V3 vsoiSph = vsoi.cart2sph;

            x0[2] = rsoiSph.y;
            x0[3] = rsoiSph.z;
            x0[4] = vsoiSph.x;
            x0[5] = vsoiSph.y;
            x0[6] = vsoiSph.z;

            double[] bndl = new double[NVARIABLES];
            double[] bndu = new double[NVARIABLES];

            for (int i = 0; i < NVARIABLES; i++)
            {
                bndu[i] = double.PositiveInfinity;
                bndl[i] = double.NegativeInfinity;
            }

            bndl[0] = 0;
            bndu[0] = IsFinite(dt) ? dt : tsoi / _planetScale.TimeScale;
            bndl[1] = EPS;
            bndu[1] = tsoi / _planetScale.TimeScale;

            _direction = TransferGeometry.ShortWay;
            alglib.minnlccreate(x0, out alglib.minnlcstate state);
            alglib.minnlcsetbc(state, bndl, bndu);
            alglib.minnlcsetalgosqp(state);
            alglib.minnlcsetcond(state, 0, MAXITS);
            alglib.minnlcsetnlc(state, NUM_EQUALITY_CONSTRAINTS, NUM_INEQUALITY_CONSTRAINTS);
            alglib.minnlcoptimize(state, NLPFunction, _kktStop.Attach(state), null);
            alglib.minnlcresults(state, out double[] x1, out alglib.minnlcreport rep1);

            double[] fi = new double[NUM_EQUALITY_CONSTRAINTS + NUM_INEQUALITY_CONSTRAINTS + 1];
            double[,] jac = new double[NUM_EQUALITY_CONSTRAINTS + NUM_INEQUALITY_CONSTRAINTS + 1, NVARIABLES];

            NLPFunction(x1, fi, jac);
            double shortCost = fi[0];
            double shortError = Max(Max(rep1.bcerr, rep1.lcerr), rep1.nlcerr);

            Print($"termination type: {rep1.terminationtype}");
            Print($"iterations count: {rep1.iterationscount}");
            Print($"num function evals: {rep1.nfev}");
            Print($"cost = {shortCost}");
            Print($"maxerr = {shortError}");
            for (int i = 0; i < fi.Length; i++)
                Print($"fi[{i}]: {fi[i]}");

            _direction = TransferGeometry.LongWay;
            alglib.minnlccreate(x0, out alglib.minnlcstate state2);
            alglib.minnlcsetbc(state2, bndl, bndu);
            alglib.minnlcsetalgosqp(state2);
            alglib.minnlcsetcond(state2, 0, MAXITS);
            alglib.minnlcsetnlc(state2, NUM_EQUALITY_CONSTRAINTS, NUM_INEQUALITY_CONSTRAINTS);
            alglib.minnlcoptimize(state2, NLPFunction, _kktStop.Attach(state2), null);
            alglib.minnlcresults(state2, out double[] x2, out alglib.minnlcreport rep2);

            NLPFunction(x2, fi, jac);
            double longCost = fi[0];
            double longError = Max(Max(rep2.bcerr, rep2.lcerr), rep2.nlcerr);

            Print($"termination type: {rep2.terminationtype}");
            Print($"iterations count: {rep2.iterationscount}");
            Print($"num function evals: {rep2.nfev}");
            Print($"cost = {longCost}");
            Print($"maxerr = {longError}");
            for (int i = 0; i < fi.Length; i++)
                Print($"fi[{i}]: {fi[i]}");

            // if they're both less than 1e-10, decide based on cost
            // if either are larger than 1e-10, decide based on error

            bool decideOnError = longError > 1e-10 || shortError > 1e-10;

            bool pickShort = decideOnError ? shortError < longError : shortCost < longCost;

            // the least-bad point of an infeasible request isn't a plan for it (e.g. an inclination the arrival can't reach): check the
            // picked branch's equality constraints, the periapsis, the inclination when one is asked for, and the SOI patch. The
            // inequality, arriving inbound, is left out: a periapsis at the SOI only grazes it.
            _direction = pickShort ? TransferGeometry.ShortWay : TransferGeometry.LongWay;
            NLPFunction(pickShort ? x1 : x2, fi, jac);
            double error = 0;
            for (int i = 1; i <= NUM_EQUALITY_CONSTRAINTS; i++)
                error = Max(error, Abs(fi[i]));
            if (!(error <= MAX_CONSTRAINT_ERROR))
                throw new ConvergenceException($"FineTuneClosestApproachToCelestial: the periapsis and inclination can't be met, constraint error {error:G3}");

            if (pickShort)
            {
                _direction = TransferGeometry.ShortWay;
                (V3 _, V3 _, V3 dv, V3 _) = EvaluateTrajectory(x1);
                return (dv * _planetScale.VelocityScale, x1[0] * _planetScale.TimeScale, x1[1] * _planetScale.TimeScale);
            }
            else
            {
                _direction = TransferGeometry.LongWay;
                (V3 _, V3 _, V3 dv, V3 _) = EvaluateTrajectory(x2);
                return (dv * _planetScale.VelocityScale, x2[0] * _planetScale.TimeScale, x2[1] * _planetScale.TimeScale);
            }
        }
    }
}
