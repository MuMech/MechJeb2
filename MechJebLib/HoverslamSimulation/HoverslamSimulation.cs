/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Interpolants;
using MechJebLib.ODE;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using MechJebLib.Rootfinding;
using MechJebLib.TwoBody;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.HoverslamSimulation
{
    public partial class HoverslamSimulation : AsyncJob
    {
        // the problem and the phases are normalized (HoverslamProblem), the outputs below are SI
        private HoverslamProblem _problem;

        // BURN_END_TIME and BURN_END_DV in normalized units
        private double _burnEndTime;
        private double _burnEndDv;

        private readonly List<Phase> _phases = new List<Phase>();

        // what the air does to the vessel in each phase, all null in vacuum
        private readonly List<Lazy<HoverslamAerodynamics>?> _aerodynamics = new List<Lazy<HoverslamAerodynamics>?>();

        private bool InAir => _aerodynamics[0] != null;

        public V3 Rf;
        public V3 Vf;
        public double IgnitionUT;
        public V3 IgnitionAttitude;
        public double FinalThrustAccel;
        public double LandingUT;

        // from the ignition, or from now when the ignition is before now
        public double Dv;

        // no ignition lands, not even one before now: the burn from IgnitionUT doesn't end on the target
        public bool TooLate;

        public HoverslamSimulation()
        {
            _eventFunc = AltitudeResidual;
            _rhs = Rhs;
            _burnEvents = new List<Event> { new Event(BurnResidual), new Event(TooLateResidual) };
            _fallEvents = new List<Event> { new Event(FallResidual) };
        }

        private void Reset()
        {
            Rf = V3.zero;
            Vf = V3.zero;
            IgnitionUT = double.NaN;
            LandingUT = double.NaN;
            IgnitionAttitude = V3.zero;
            FinalThrustAccel = 0;
            Dv = 0;
            TooLate = false;
            PathR.Clear();
            PathUT.Clear();
        }

        private struct TrajectoryResult
        {
            public HoverslamLayout X;
            public double Tf;
            public V3 UBurn;
            public double Af;
        }

        // the tolerances are in normalized units: the Atol floors are 1e-6 of the target radius, of the circular speed there
        // and of the starting mass
        private readonly Tsit5 _solver = new Tsit5
        {
            Rtol = 1e-6,
            Atol = 1e-6,
            MaxEvals = 12000,
            ThrowOnMaxEvals = true,
            ThrowOnMinStep = false
        };

        // ReSharper disable once NullableWarningSuppressionIsUsed
        private Phase _phase = null!;

        // of the phase being propagated, null without drag
        private HoverslamAerodynamics? _phaseAerodynamics;

        private readonly Action<Vec, double, Vec> _rhs;

        private bool PropagatePhase(ref HoverslamLayout x, double t0, ref double tf, Phase phase, Lazy<HoverslamAerodynamics>? aerodynamics,
            bool record = false)
        {
            _phase = phase;
            _phaseAerodynamics = aerodynamics?.Value;

            if (!phase.Coast && AirBrakedEnough(x.R, x.V))
            {
                tf = t0;
                return true;
            }

            if (!phase.Coast && VelocityError(x.R, x.V).magnitude <= BurnEndDv(phase, x.M))
            {
                // stop because we're already past where the event would fire
                tf = t0;
                FinishBurn(ref x, ref tf, phase);
                return true;
            }

            using var y0 = Vec.Rent(N);
            using var yf = Vec.Rent(N);

            VecInterpolant? interpolant = record ? VecInterpolant.Rent() : null;

            x.CopyTo(y0);
            if (phase.Coast)
                _solver.Solve(_rhs, y0, yf, t0, tf, interpolant);
            else
                _solver.Solve(_rhs, y0, yf, t0, tf, interpolant, _burnEvents);
            x.CopyFrom(yf);

            tf = _solver.T;

            if (interpolant != null)
            {
                SamplePath(interpolant, t0, tf);
                interpolant.Dispose();
            }

            if (_solver.Status != AbstractIVP.IVPStatus.EventTerminated)
                return false;

            // stopped by TooLateResidual, with a velocity error that is nowhere near nulled: the state stays as it is, below the target
            bool tooLate = x.R.magnitude < 1.001 * TOO_LATE_RADIUS;
            if (!tooLate)
                FinishBurn(ref x, ref tf, phase);

            return true;
        }

        // the points of the path each phase adds, whatever its length: a long coast and a short burn both show their shape
        private const int PATH_POINTS_PER_PHASE = 30;

        // The path of the reported trajectory, SI: the position relative to the body's centre in the simulation's inertial frame,
        // and its UT.  Filled only for the trajectory that is reported.
        public readonly List<V3> PathR = new List<V3>();
        public readonly List<double> PathUT = new List<double>();

        private void AddPathPoint(V3 r, double t)
        {
            PathR.Add(r * _problem.Scale.LengthScale);
            PathUT.Add(_problem.T0 + t * _problem.Scale.TimeScale);
        }

        private void SamplePath(VecInterpolant interpolant, double t0, double tf)
        {
            if (interpolant.IsEmpty || !(tf > t0))
                return;

            for (int i = 1; i <= PATH_POINTS_PER_PHASE; i++)
            {
                double t = t0 + (tf - t0) * i / PATH_POINTS_PER_PHASE;
                using Vec y = interpolant.Evaluate(Math.Min(Math.Max(t, interpolant.MinT), interpolant.MaxT));
                AddPathPoint(HoverslamLayout.CreateFrom(y).R, t);
            }
        }

        // The burn steers against the velocity error, so the steering flips from one step to the next as the error reaches zero and
        // the integrator can only creep up on that point.  The burn's event ends the integration a little earlier, once the error
        // is down to what the thrust removes in BURN_END_TIME: the steps that near the flip are short enough to end inside that
        // window, which they rarely do inside a fixed millimetre per second.  FinishBurn does the rest analytically.  BURN_END_DV
        // is the window's floor.  Both are SI, Reconfigure normalizes them into _burnEndTime and _burnEndDv.
        private const double BURN_END_TIME = 0.02;
        private const double BURN_END_DV = 1e-3;

        private double BurnEndDv(Phase phase, double m) => Math.Max(_burnEndDv, _burnEndTime * phase.VacThrust / m);

        private readonly List<Event> _burnEvents;

        private double BurnResidual(IList<double> yin, double t, AbstractIVP i)
        {
            var y = HoverslamLayout.CreateFrom(yin);

            return VelocityError(y.R, y.V).magnitude - BurnEndDv(_phase, y.M);
        }

        // A burn that starts far too late falls through the ground.  Gravity is a point mass's, so near the body's centre it would
        // throw the vessel back out, to a residual that is not finite or has the wrong sign.  The burn ends at this radius instead,
        // in units of the target radius: far below any dip that a burn still ending on the target could make.
        private const double TOO_LATE_RADIUS = 0.5;

        private double TooLateResidual(IList<double> yin, double t, AbstractIVP i) =>
            HoverslamLayout.CreateFrom(yin).R.magnitude - TOO_LATE_RADIUS;

        // Terminal phase analytical landing: the time dt that the thrust, burning mass as it goes, takes to null the velocity error
        // while the error drifts along itself at driftAlong, from ve ln(m / (m - mdot dt)) - driftAlong dt = |dv|.  Newton's
        // method from the constant-acceleration time, where the left side is already at least |dv|, steps down to the root.
        private void FinishBurn(ref HoverslamLayout x, ref double t, Phase phase)
        {
            V3 dv = VelocityError(x.R, x.V);
            double dvMag = dv.magnitude;
            double r = x.R.magnitude;
            V3 rhat = x.R / r;

            double thrustRatio = ThrustRatio(x.R);
            double thrust = phase.VacThrust * thrustRatio;
            double exhaustVelocity = phase.VexVacuum * thrustRatio;

            // how the error changes without thrust: gravity and drag, less how the target velocity changes as the vessel moves (the
            // ground's rotation, and the final descent's direction turning with the position)
            V3 drift = -rhat / (r * r) - V3.Cross(_problem.W, x.V) - _problem.Vfm / r * (x.V - V3.Dot(x.V, rhat) * rhat)
                + DragAcceleration(x.R, x.V, x.M);
            double driftAlong = V3.Dot(dv.normalized, drift);
            double rate = thrust / x.M - driftAlong; // -d|dv|/dt

            // TWR < 1 while already inside the threshold, leave the residual alone
            if (rate <= 0)
                return;

            // The most the stage can null, burnt down to a thousandth of its mass.  Far out, where the rotating frame of the target
            // velocity is fast, a burn can run to that point with more error left: leave the residual alone here too.
            double dtMax = 0.999 * x.M / phase.Mdot;
            double dvMax = exhaustVelocity * Math.Log(1000) - driftAlong * dtMax;
            if (dvMag > dvMax)
                return;

            // a start that leaves the stage some mass, where the left side is at least |dv|
            double dt = Math.Min(dvMag / rate, dtMax);

            for (int i = 0; i < 20; i++)
            {
                double m = x.M - phase.Mdot * dt;
                double step = (exhaustVelocity * Math.Log(x.M / m) - driftAlong * dt - dvMag) / (thrust / m - driftAlong);
                dt -= step;
                if (Math.Abs(step) <= 1e-12 * dt)
                    break;
            }

            double mf = x.M - phase.Mdot * dt;

            x.R += (x.V - 0.5 * dv) * dt;
            x.V = V3.Cross(_problem.W, x.R) + x.R.normalized * _problem.Vfm;
            x.DV += exhaustVelocity * Math.Log(x.M / mf);
            x.M = mf;
            t += dt;
        }

        // surface-relative velocity minus the target final velocity, the burn steers retrograde to this
        private V3 VelocityError(V3 r, V3 v) => v - V3.Cross(_problem.W, r) - r.normalized * _problem.Vfm;

        // the air turns with the body
        private V3 AirVelocity(V3 r, V3 v) => v - V3.Cross(_problem.W, r);

        // The air alone slows the vessel to the final descent speed or below it: there is nothing to burn for, and the velocity error
        // would steer the thrust at the ground.
        private bool AirBrakedEnough(V3 r, V3 v) => InAir && AirVelocity(r, v).magnitude <= -_problem.Vfm;

        // where the vessel points for a burn from here: tail first in the airflow when there is nothing to burn for
        private V3 BurnDirection(V3 r, V3 v)
        {
            V3 against = AirBrakedEnough(r, v) ? AirVelocity(r, v) : VelocityError(r, v);
            return -against.normalized;
        }

        // the engines' thrust here over their thrust in vacuum, at the same mass flow
        private double ThrustRatio(V3 r)
        {
            if (_phaseAerodynamics == null)
                return 1;

            return _phaseAerodynamics.ThrustRatio(r.magnitude * _problem.Scale.LengthScale);
        }

        // normalized
        private V3 DragAcceleration(V3 r, V3 v, double m)
        {
            if (_phaseAerodynamics == null)
                return V3.zero;

            Scale scale = _problem.Scale;
            V3 airVelocity = AirVelocity(r, v);
            double drag = _phaseAerodynamics.Drag(r.magnitude * scale.LengthScale, airVelocity.magnitude * scale.VelocityScale);
            double deceleration = drag / scale.ForceScale / m;

            return -deceleration * airVelocity.normalized;
        }

        private HoverslamLayout StartingState() => new HoverslamLayout { R = _problem.R0, V = _problem.V0, M = _phases[0].M0, DV = 0 };

        // the coast's time is normalized already, and it has no thrust or mass to rescale
        private static Phase NewCoast(double duration)
        {
            var coast = Phase.NewCoast(1.0, 1.0, 0, duration, 0, 0);
            coast.Normalized = true;
            return coast;
        }

        private TrajectoryResult PropagateTrajectory(double t, bool record = false)
        {
            HoverslamLayout x = StartingState();

            double t0 = 0;
            double tf = t;

            if (record)
            {
                PathR.Clear();
                PathUT.Clear();
                AddPathPoint(x.R, 0);
            }

            // An ignition before now only measures how late the vessel is. The coast back to it is without drag, which going back in time
            // would speed the vessel up to infinity within seconds.
            Lazy<HoverslamAerodynamics>? coastAerodynamics = t < 0 ? null : _aerodynamics[0];

            using Phase coastPhase = NewCoast(tf);
            PropagatePhase(ref x, t0, ref tf, coastPhase, coastAerodynamics, record);

            V3 uBurn = BurnDirection(x.R, x.V);
            double af = 0;

            for (int p = 0; p < _phases.Count; p++)
            {
                Phase phase = _phases[p];
                x.M = phase.M0;
                t0 = tf;
                tf = p == _phases.Count - 1 ? t0 + phase.Tau : t0 + phase.Bt;

                bool done = PropagatePhase(ref x, t0, ref tf, phase, _aerodynamics[p], record);

                if (record && done)
                    AddPathPoint(x.R, tf);

                af = phase.VacThrust * ThrustRatio(x.R) / x.M;

                if (done)
                    break;
            }

            return new TrajectoryResult { X = x, Tf = tf, UBurn = uBurn, Af = af };
        }

        // how far above the target radius the burn after ignition at t ends: positive when the ignition is early enough
        private double Residual(in TrajectoryResult result) => result.X.R.magnitude - _problem.Height;

        private double AltitudeResidual(double t, object? o) => Residual(PropagateTrajectory(t));

        private readonly Func<double, object?, double> _eventFunc;

        // The ignition times to search between, and whether the vessel is still rising to its apoapsis.  Normalized, so mu is 1.
        private (double minT, double maxT, bool rising) GenerateBracketGuess()
        {
            V3 r0 = _problem.R0;
            V3 v0 = _problem.V0;
            double height = _problem.Height;

            if (Astro.EccFromStateVectors(1.0, r0, v0) < 1.0)
            {
                double tanom = Astro.TrueAnomalyFromStateVectors(1.0, r0, v0);
                if (ClampPi(tanom) > 0)
                {
                    // still rising, advance to the apoapsis
                    double tApoapsis = Astro.TimeToNextApoapsis(1.0, r0, v0);
                    (V3 rApr, V3 vApr) = RussellKepler.Solve(1.0, tApoapsis, r0, v0);
                    return (tApoapsis, tApoapsis + Astro.TimeToNextRadius(1.0, rApr, vApr, height), true);
                }

                // falling, back to the apoapsis just passed.  Below the target height, every ignition from now on starts
                // below it, and the next time of the target radius is the ascending crossing on the far side of the planet.
                double tLastApoapsis = Astro.TimeToNextApoapsis(1.0, r0, v0) - Astro.PeriodFromStateVectors(1.0, r0, v0);
                double tImpact = r0.magnitude <= height ? 0 : Astro.TimeToNextRadius(1.0, r0, v0, height);
                return (tLastApoapsis, tImpact, false);
            }

            // heuristically, try to capture a range that includes the ignition point.  I'd rather not
            // use the mainBody SOI radius here, but that would certainly do it.
            return (Astro.TimeToLastRadius(1.0, r0, v0, r0.magnitude * 2.0), Astro.TimeToNextRadius(1.0, r0, v0, height), false);
        }

        // How much longer than along its orbit a vessel can take to come down through the air, in seconds. A day is far longer than any
        // fall, and it ends the coast of a vessel that stays in orbit. The solver gives up earlier on a very slow fall from high up (at
        // 5 m/s from 80 km): the run fails, and a later one, from lower down, works.
        private const double AIR_FALL_LIMIT = 86400;

        private readonly List<Event> _fallEvents;

        // zero once the vessel is at the target radius or below it, and no longer rises: the distance above it, or while below it the speed
        // upwards
        private double FallResidual(IList<double> yin, double t, AbstractIVP i)
        {
            var y = HoverslamLayout.CreateFrom(yin);

            return FallResidual(y.R, y.V);
        }

        private double FallResidual(V3 r, V3 v) => Math.Max(r.magnitude - _problem.Height, V3.Dot(r.normalized, v));

        // The time the coast through the air comes down to the target radius, and the state there: any later ignition starts below it. Drag
        // makes it later than orbitFallTime, the time along the orbit. 0 when the vessel is already below the target and falling.
        private double FallThroughAir(double orbitFallTime, out HoverslamLayout x)
        {
            x = StartingState();
            if (FallResidual(x.R, x.V) <= 0)
                return 0;

            double limit = Math.Max(orbitFallTime, 0) + AIR_FALL_LIMIT / _problem.Scale.TimeScale;

            using Phase coastPhase = NewCoast(limit);
            _phase = coastPhase;
            _phaseAerodynamics = _aerodynamics[0]?.Value;

            using var y0 = Vec.Rent(N);
            using var yf = Vec.Rent(N);
            x.CopyTo(y0);
            _solver.Solve(_rhs, y0, yf, 0, limit, null, _fallEvents);
            x.CopyFrom(yf);

            if (_solver.Status != AbstractIVP.IVPStatus.EventTerminated)
                throw new InvalidOperationException("the vessel doesn't come down to the target height");

            return _solver.T;
        }

        public override void Run(object? o = null)
        {
            _solver.CancellationToken = CancelToken;

            try
            {
                Solve();
            }
            catch (Exception)
            {
                Reset();
                throw;
            }
        }

        // The ignition is the latest one whose burn still ends on the target radius.  The search starts from the earlier of now
        // and the apoapsis: when rising, the apoapsis first, then now; when falling, the apoapsis just passed, so the ignition
        // can be in the past (a negative countdown).  When the burn from there already ends below the target, no ignition
        // lands, and the answer is to ignite now.  A rising vessel that is too late gets now too, not a time in the past: going
        // back along the conic of a vessel under thrust goes nowhere it was, and the residual crosses zero again back there.
        // A residual that isn't finite throws.
        private void Solve()
        {
            (double minT, double maxT, bool rising) = GenerateBracketGuess();

            if (InAir)
            {
                maxT = FallThroughAir(maxT, out HoverslamLayout arrival);

                // The air alone brakes enough: the vessel needs no burn at all. But one that starts below the target can stop rising
                // before it gets there. The fall ends on the target within a rounding error.
                bool reachesTheTarget = arrival.R.magnitude > (1 - 1e-9) * _problem.Height;
                if (reachesTheTarget && AirBrakedEnough(arrival.R, arrival.V))
                {
                    Report(maxT);
                    return;
                }

                // a rising vessel can be down before it would reach its orbit's apoapsis
                minT = Math.Min(minT, maxT);
            }

            double fMin = Residual(PropagateTrajectory(minT));
            Check.Finite(fMin, "the altitude residual at the start of the search");

            if (fMin >= 0)
            {
                double fMax = Residual(PropagateTrajectory(maxT));

                // the coast reaches the target radius already at the target velocity, any later ignition starts below it
                if (fMax >= 0)
                    Report(maxT);
                else
                    Report(IgnitionBetween(minT, maxT, fMin, fMax));

                return;
            }

            if (rising)
            {
                // the burn from the apoapsis ends below the target: a TWR < 1 stage has to ignite on the way up
                double fNow = Residual(PropagateTrajectory(0));

                if (fNow >= 0)
                {
                    Report(IgnitionBetween(0, minT, fNow, fMin));
                    return;
                }
            }

            Report(0);
            TooLate = true; // even when the burn from now ends within LANDED_TOLERANCE of the target
        }

        // The ignition time whose burn ends on the target radius, between two times whose residuals have opposite signs.
        // Brent stops within 2 rtol max(|t|, 1), whose floor is one unit of time, several hundred seconds: dividing by the
        // time scale keeps the floor at the 2e-6 s it was in seconds, for an ignition near now.
        private double IgnitionBetween(double minT, double maxT, double fMin, double fMax) =>
            BrentRoot.Solve(_eventFunc, minT, maxT, fMin, fMax, null, rtol: 1e-6 / _problem.Scale.TimeScale);

        // How far from the target radius a burn can end and still land, in units of it. With less thrust than weight the residual can jump
        // over zero, from a burn that ends high up to one that never stops: the search finds that jump, far from the target on both sides.
        private const double LANDED_TOLERANCE = 1e-5;

        // the results, back in SI units, with the path of the trajectory at t: the search's propagations record none
        private void Report(double t)
        {
            TrajectoryResult result = PropagateTrajectory(t, true);

            TooLate = Math.Abs(Residual(result)) > LANDED_TOLERANCE;

            // after a late ignition only the burn from now is left
            double dv = t < 0 ? PropagateTrajectory(0).X.DV : result.X.DV;

            Scale scale = _problem.Scale;

            IgnitionUT = _problem.T0 + t * scale.TimeScale;
            IgnitionAttitude = result.UBurn;
            Rf = result.X.R * scale.LengthScale;
            Vf = result.X.V * scale.VelocityScale;
            Dv = dv * scale.VelocityScale;
            LandingUT = _problem.T0 + result.Tf * scale.TimeScale;
            FinalThrustAccel = result.Af * scale.AccelScale;
        }

        public static int N => HoverslamLayout.HOVERSLAM_LAYOUT_LEN;

        public void Rhs(Vec yin, double x, Vec dyout)
        {
            CheckDebug.True(_phase.Normalized);

            var y = HoverslamLayout.CreateFrom(yin);
            var dy = new HoverslamLayout();

            double at = _phase.VacThrust * ThrustRatio(y.R) / y.M;

            double r2 = y.R.sqrMagnitude;
            double r = Math.Sqrt(r2);
            double r3 = r2 * r;

            V3 u = -VelocityError(y.R, y.V).normalized;

            dy.R = y.V;
            dy.V = -y.R / r3 + at * u + DragAcceleration(y.R, y.V, y.M);
            dy.M = -_phase.Mdot;
            dy.DV = at;

            dy.CopyTo(dyout);
        }
    }
}
