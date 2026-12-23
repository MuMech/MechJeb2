/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Interpolants;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.PSG
{
    // Evaluating a Solution updates its interpolants' lookup caches, so one Solution must never be used from two threads:
    // give each thread its own DeepCopy().
    //
    // FlightPlan is the snapshot of the plan this solution was built from (see AscentBuilder.FlightPlan), not the caller's
    // live plan.  Each phase's FlightPlanIndex indexes its Stages, and since the stage list is frozen in flight the same index
    // finds the stage in the live plan too.  The solver's own copy never changes it; the DeNormalized() copy guidance flies
    // has its own FlightPlan, which guidance reconciles in place with the stage stats (FlightPlan.ReconcileStages) to follow
    // which of its stages are gone.
    //
    // A Solution stays in one system of units for its whole life, and every accessor takes and returns that system's units.
    // SolutionBuilder and AscentGuesser build it Normalized, in the units of its Problem's Scale, which the optimizer and its
    // warm start work in.  DeNormalized() makes the SI copy (meters, m/s, kg and seconds) which guidance flies.
    //
    // The clock is MET, the time since liftoff, which is zero on the ground: normalized MET in a normalized Solution, and MET
    // in seconds in an SI one.  A solution computed on the ground starts at MET zero, so guidance waiting on the pad always
    // gets its first point, and one computed in flight starts at the MET of its initial state.  While it waits on the ground
    // the launch site turns with the planet, which RotateToLaunchSite turns the solution to follow.
    //
    // A solution computed on the ground may start with the vertical rise guidance flies before it pitches over, which was
    // presolved ahead of the optimizer (VerticalRise): its first phase is then the rise (Phase.Rise), from T0 on the ground to
    // the top, a phase like any other to every query here.  The rise is not one of the optimizer's phases, which come after
    // it: the optimizer's phase p is this solution's phase p + FirstSolved, which is what the warm start reads.
    //
    // A phase SolutionBuilder.AnalyzeStages marks Skip (one the optimizer left too short to fly, or a pruned stage) is never
    // flown, but it stays in the Solution: its phases line up with the optimizer's for the warm start of the next solve, which
    // reads the old Solution phase by phase.  The queries about what guidance flies (CoastIndex, CoastKSPStage, NextPhase,
    // IndexForKSPStage) pass over skipped phases.  The trajectory is still the optimizer's, skipped phases and all: the state at
    // a time (IndexFor), the times of the phases, TgoSplit, and what each phase is (CoastPhase).
    public class Solution : IDisposable
    {
        public readonly bool Normalized;

        // the Scale of the Problem the solution was built for, which an SI copy keeps
        public readonly Scale Scale;

        public readonly List<Phase> Phases = new List<Phase>();
        public readonly FlightPlan? FlightPlan;

        // the atmosphere and aerodynamic limits of the Problem, in this solution's units
        public readonly AeroModel Aero;

        private readonly List<double>         _tmin         = new List<double>();
        private readonly List<double>         _tmax         = new List<double>();
        private readonly List<double>         _dvstart      = new List<double>();
        private readonly List<double>         _dvend        = new List<double>();
        private readonly List<VecInterpolant> _interpolants = new List<VecInterpolant>();

        // in SI units, for TerminalLines
        private readonly double _mu;
        private readonly double _rbody;

        // the planet's gravitational parameter, in SI units
        internal double Mu => _mu;

        // the launch site the solution was solved at (the start of the rise, or the initial position), in its units
        private readonly V3 _r0;

        // the turn RotateToLaunchSite applies to every vector the solution returns
        private Q3 _rotation = Q3.identity;

        public int Segments => Phases.Count;

        // the MET of the start and the end of the trajectory
        public double T0 => _tmin[0];
        public double Tf => _tmax[Segments - 1];

        // the trajectory starts with the vertical rise, as its first phase
        public bool HasRise => Segments > 0 && Phases[0].Rise;

        // the first of the optimizer's phases: after the vertical rise, which the optimizer never solves
        public int FirstSolved => HasRise ? 1 : 0;

        // computed on the ground at liftoff, so RotateToLaunchSite turns it to follow the launch site
        public bool FromPad => T0 <= 0;

        /// <summary>
        ///     The heading (radians) the pitchover's thrust leaves straight up in at its start, the top of the vertical rise
        ///     (SetPitchover), which the rise and the pitchover's first instant are flown at (PadPath), as straight up has no
        ///     heading of its own.  The plan's heading moves on from it.  NaN in a solution with no pitchover (one computed in
        ///     flight, or a guess), which no pad path flies (PadPath.From checks).  A heading is local, so RotateToLaunchSite
        ///     leaves it as it is.
        /// </summary>
        public double PitchoverHeading { get; internal set; } = double.NaN;

        // the pitch program (SetPitchover), unturned: straight up where the pitchover starts, and its turn
        private V3 _pitchoverUp     = V3.nan;
        private V3 _pitchoverOffset = V3.nan;

        /// <summary>
        ///     The turn of the pitch program of the pitchover and the zero-lift gravity turns after it
        ///     (AscentProblem.OffsetDirection), turned to the launch site (RotateToLaunchSite): a rotation vector, its angle in
        ///     radians the kick, about the horizontal axis across the kick's heading.  NaN in a solution with no pitchover.
        /// </summary>
        public V3 PitchoverOffset => _rotation * _pitchoverOffset;

        /// <summary>
        ///     The pitch program as the optimizer has it (AscentProblem.PitchoverDirection and OffsetDirection), from up, the unit
        ///     vector straight up where the pitchover starts, along, the unit velocity relative to the surface there, and offset,
        ///     its turn: the thrust direction in the pitchover and the zero-lift gravity turns after it.  PitchoverHeading is the
        ///     heading the thrust leaves straight up in, its derivative there: the tilt of the turn, offset × up, and the drift of
        ///     the velocity off straight up that the direction it turns moves on to.  SolutionBuilder sets it from the
        ///     optimizer's pitchover.
        /// </summary>
        internal void SetPitchover(V3 up, V3 along, V3 offset)
        {
            _pitchoverUp = up;
            _pitchoverOffset = offset;
            V3 tilt = V3.Cross(offset, up) + along - V3.Dot(along, up) * up;
            PitchoverHeading = Astro.ECIToPitchHeading(up, tilt).heading;
        }

        // a normalized solution for the problem, starting with its vertical rise when it has one (Problem.Rise)
        public Solution(Problem problem, FlightPlan? flightPlan)
            : this(problem.Scale, true, problem.Mu, problem.RBody * problem.Scale.LengthScale, LaunchSite(problem), AeroModel.From(problem),
                flightPlan)
        {
            if (problem.Rise != null)
                AddSegment(problem.Rise.DeepCopy(), problem.RisePhase!);
        }

        private Solution(Scale scale, bool normalized, double mu, double rbody, V3 r0, AeroModel aero, FlightPlan? flightPlan)
        {
            Aero = aero;
            Scale = scale;
            Normalized = normalized;
            _mu = mu;
            _rbody = rbody;
            _r0 = r0;
            FlightPlan = flightPlan;
        }

        // the start of the problem's vertical rise, or its initial position
        private static V3 LaunchSite(Problem problem)
        {
            if (problem.Rise == null)
                return problem.R0;

            using Vec xRaw = problem.Rise.Evaluate(problem.Rise.MinT);
            return InterpolantLayout.CreateFrom(xRaw).R;
        }

        public void AddSegment(VecInterpolant interpolant, Phase phase)
        {
            CheckDebug.True(phase.Normalized == Normalized);
            Check.True(!phase.Rise || Segments == 0, "only the first phase is the vertical rise");

            _tmin.Add(interpolant.MinT);
            _tmax.Add(interpolant.MaxT);
            Phases.Add(phase.DeepCopy());
            _interpolants.Add(interpolant);
            int idx = _interpolants.Count - 1;
            double dvstart = _dvend.Count > 0 ? _dvend[_dvend.Count - 1] : 0;
            double dvend = dvstart + phase.DeltaVFromMass(M(idx, interpolant.MinT), M(idx, interpolant.MaxT));
            _dvstart.Add(dvstart);
            _dvend.Add(dvend);
        }

        public Solution DeepCopy()
        {
            var dup = new Solution(Scale, Normalized, _mu, _rbody, _r0, Aero, FlightPlan?.DeepCopy())
            {
                _rotation = _rotation, PitchoverHeading = PitchoverHeading, _pitchoverUp = _pitchoverUp, _pitchoverOffset = _pitchoverOffset
            };
            for (int i = 0; i < _interpolants.Count; i++)
                dup.AddSegment(_interpolants[i].DeepCopy(), Phases[i]);
            return dup;
        }

        /// <summary>
        ///     A copy of this normalized solution in SI units, for guidance to fly.  Like DeepCopy() it shares nothing with this
        ///     one, including its own copy of the FlightPlan, and it keeps the rotation to the launch site.
        /// </summary>
        public Solution DeNormalized()
        {
            Check.True(Normalized, "the Solution is already in SI units");

            using var yScale = Vec.Rent(InterpolantLayout.INTERPOLANT_LAYOUT_LEN);
            new InterpolantLayout
            {
                R = Scale.LengthScale * V3.one,
                V = Scale.VelocityScale * V3.one,
                M = Scale.MassScale,
                U = V3.one,
                T = 1
            }.CopyTo(yScale);

            var dup = new Solution(Scale, false, _mu, _rbody, _r0 * Scale.LengthScale, Aero.DeNormalize(Scale), FlightPlan?.DeepCopy())
            {
                _rotation = _rotation, PitchoverHeading = PitchoverHeading, _pitchoverUp = _pitchoverUp, _pitchoverOffset = _pitchoverOffset
            };

            for (int i = 0; i < _interpolants.Count; i++)
            {
                VecInterpolant interpolant = _interpolants[i].DeepCopy();
                interpolant.Rescale(Scale.TimeScale, yScale);
                dup.AddSegment(interpolant, Phases[i].DeNormalize(Scale));
            }

            return dup;
        }

        /// <summary>
        ///     The launch site turns with the planet while the vessel waits on the ground, so this turns a solution computed on
        ///     the ground about the planet's pole (V3.northpole), from the launch site it was solved at to r0, the launch site
        ///     now.  Every vector the solution returns is turned, which carries its initial position and velocity exactly onto the
        ///     moved launch site and keeps its inclination.  A solution which doesn't start at liftoff (FromPad) is never turned.
        ///     Guidance stops turning it at liftoff, so the plan it flies stays over the launch site the vessel left
        ///     (AscentStateMachine.LaunchSite).  Only the direction of r0 matters, so it can be in meters or normalized units.
        ///     Each call replaces the last rotation, so it can be called every tick.
        /// </summary>
        public void RotateToLaunchSite(V3 r0)
        {
            if (!FromPad)
                return;

            // the angle about the pole between the two launch sites' projections onto the equator
            double angle = Atan2(_r0.x * r0.y - _r0.y * r0.x, _r0.x * r0.x + _r0.y * r0.y);
            _rotation = Q3.AngleAxis(angle, V3.northpole);
        }

        public double StartTime(int p) => _tmin[p];

        /// <summary>
        ///     The state on phase p's own interpolant at t, turned like every other accessor.  At a phase boundary it gives that
        ///     phase's side of it, and it extrapolates outside the phase.
        /// </summary>
        public InterpolantLayout State(int p, double t)
        {
            using Vec xRaw = Interpolate(p, t);
            var x = InterpolantLayout.CreateFrom(xRaw);
            x.U = _rotation * Thrust(p, t, x);
            x.R = _rotation * x.R;
            x.V = _rotation * x.V;
            return x;
        }

        /// <summary>
        ///     The thrust direction in phase p at t, unturned, from x, the interpolant's state there: in the pitchover and the
        ///     zero-lift gravity turns after it their pitch program (SetPitchover), exactly, where the interpolant passes through
        ///     it only at its collocation points, and is extrapolated from them to the ends of its nodes.  The pitchover's turn
        ///     grows linearly through it from straight up (AscentProblem.PitchoverDirection), and the gravity turns' decays from
        ///     the pitchover's end (AscentProblem.OffsetDirection).  A gravity turn with no pitch program flies along the velocity
        ///     relative to the surface.  Otherwise the interpolant's.
        /// </summary>
        private V3 Thrust(int p, double t, InterpolantLayout x)
        {
            Phase phase = Phases[p];

            if (!phase.Pitchover && !phase.ZeroLift)
                return x.U;

            int pitchover = p;
            while (pitchover >= 0 && !Phases[pitchover].Pitchover)
                pitchover--;

            if (pitchover < 0 || !_pitchoverOffset.IsFinite())
                return phase.ZeroLift ? Aero.SurfaceVelocity(x.R, x.V).normalized : x.U;

            if (phase.Pitchover)
            {
                double span = _tmax[p] - _tmin[p];
                return AscentProblem.PitchoverDirection(Aero.W, _pitchoverUp, x.R, x.V, _pitchoverOffset, span > 0 ? (t - _tmin[p]) / span : 1);
            }

            double decayTime = AscentProblem.PITCH_OFFSET_DECAY_TIME / (Normalized ? Scale.TimeScale : 1);
            return AscentProblem.OffsetDirection(Aero.W, x.R, x.V, Exp(-(t - _tmax[pitchover]) / decayTime) * _pitchoverOffset);
        }

        // adds the bounds between phase p's interpolant nodes, its start and end included
        public void NodeBoundaries(int p, List<double> into) => AddNodeBoundaries(_interpolants[p], into);

        private static void AddNodeBoundaries(VecInterpolant interpolant, List<double> into)
        {
            for (int i = 0; i < interpolant.NodeCount; i++)
                into.Add(interpolant.NodeLeftT(i));
            if (interpolant.NodeCount > 0)
                into.Add(interpolant.NodeRightT(interpolant.NodeCount - 1));
        }

        // adds the times phase p's interpolant passes through, which for a SolutionBuilder solution are its collocation points
        public void Knots(int p, List<double> into) => _interpolants[p].Knots(into);

        public double EndTime(int p) => _tmax[p];

        public V3 R(double t)
        {
            using Vec xRaw = Interpolate(t);
            return _rotation * InterpolantLayout.CreateFrom(xRaw).R;
        }

        public V3 V(double t)
        {
            using Vec xRaw = Interpolate(t);
            return _rotation * InterpolantLayout.CreateFrom(xRaw).V;
        }

        public V3 U(double t)
        {
            int p = IndexFor(t);
            using Vec xRaw = Interpolate(p, t);
            return _rotation * Thrust(p, t, InterpolantLayout.CreateFrom(xRaw));
        }

        public double M(double t)
        {
            using Vec xRaw = Interpolate(t);
            return InterpolantLayout.CreateFrom(xRaw).M;
        }

        // the mass on the given segment's own interpolant, which picks the right side of the drop in mass at a phase boundary,
        // particularly for the terminal mass at the end of a phase
        // XXX: maybe should throw if t is outside the segment?
        private double M(int segment, double t)
        {
            using Vec xRaw = Interpolate(segment, t);
            return InterpolantLayout.CreateFrom(xRaw).M;
        }

        // the delta-v used since the start of the trajectory
        public double DV(double t)
        {
            int idx = IndexFor(t);
            double dv = Phases[idx].DeltaVFromMass(M(idx, _tmin[idx]), M(idx, t));
            return _dvstart[idx] + dv;
        }

        // the delta-v left in phase n
        public double DV(double t, int n)
        {
            double mf = M(n, _tmax[n]);
            t = Clamp(t, _tmin[n], _tmax[n]);
            return Phases[n].DeltaVFromMass(M(n, t), mf);
        }

        /// <summary>
        ///     How much delta-v the trajectory burns beyond the propellant the rocket has, in this solution's velocity units, or zero
        ///     when the rocket can reach the target.  The optimizer lets the last stage it may shut down burn past its propellant
        ///     (PhaseCollection.FixLastShutdownStage), so a rocket without enough delta-v still converges, on a trajectory whose
        ///     last burn ends below that stage's empty mass.  A burn-coast-burn of one stage counts once, from its second burn.
        /// </summary>
        public double DeltaVShortfall()
        {
            double shortfall = 0;

            for (int p = 0; p < Segments; p++)
            {
                Phase phase = Phases[p];
                if (phase.Coast)
                    continue;

                double mEnd = M(p, _tmax[p]);
                if (mEnd >= phase.Mf)
                    continue;

                // the mass can't reach zero (MinM is Sqrt(EPS)), but keep the log finite whatever the interpolant gives
                shortfall = Max(shortfall, phase.DeltaVFromMass(phase.Mf, Max(mEnd, phase.Mf * 1e-9)));
            }

            return shortfall;
        }

        // The time left in the burn before the coast, in the coast, and in the burn after it (each may be multi-stage); without
        // a coast every burn counts as the burn after it.  This is the warm start's split (Optimizer.TranscribePreviousSolution),
        // which counts skipped phases on purpose: the next problem has the coast the optimizer shrank to nothing too, and the
        // burns before it are mapped onto the burns before this coast.
        public (double burn1, double coast, double burn2) TgoSplit(double t)
        {
            double burn1 = 0, coast = 0, burn2 = 0;

            int i;

            for (i = IndexFor(t); i < Phases.Count; i++)
            {
                if (Phases[i].Coast)
                    break;
                burn1 += Tgo(t, i);
            }

            // never found a coast
            if (i == Phases.Count)
                return (0, 0, burn1);

            coast = Tgo(t, i);
            i++;

            while (i < Phases.Count)
            {
                burn2 += Tgo(t, i);
                i++;
            }

            return (burn1, coast, burn2);
        }

        // runs negative past Tf
        public double Tgo(double t) => Tf - t;

        // the time left in phase n: all of it before the phase starts, and none of it once it is over
        public double Tgo(double t, int n)
        {
            double start = _tmin[n];
            if (t > start)
                return Max(_tmax[n] - t, 0);
            return _tmax[n] - start;
        }

        public double Vgo(double t) => DV(Tf) - DV(t);

        // the KSP stage of the coast guidance flies, or -1 without one
        public int CoastKSPStage()
        {
            int coast = CoastIndex();
            return coast >= 0 ? Phases[coast].KSPStage : -1;
        }

        public int TerminalKSPStage() => Phases[TerminalIndex()].KSPStage;

        public int TerminalMJPhase() => Phases[TerminalIndex()].MJPhase;

        // The phase that ends the ascent: the phases after it are pruned stages the optimizer gives no burn time, which are
        // skipped.  SolutionBuilder.AnalyzeStages always flags a terminal stage, and never skips it, so a Solution without one
        // is a bug (AscentGuesser solutions skip AnalyzeStages and must not be asked).
        public int TerminalIndex()
        {
            int idx = Phases.FindIndex(p => p.TerminalStage);
            Check.True(idx >= 0, "Solution has no terminal stage");
            CheckDebug.False(Phases[idx].Skip);
            return idx;
        }

        // The phase of the coast guidance flies, or -1 without one (a Solution has at most one).  A coast the optimizer shrank to
        // nothing is skipped, and so is a coast after the terminal stage.
        public int CoastIndex() => Phases.FindIndex(p => p.Coast && !p.Skip);

        // -1 if no stage needs a precise shutdown (e.g. all fixed burn time stages with no coast)
        public int OptimizeKSPStage()
        {
            for (int i = 0; i < Phases.Count; i++)
                if (Phases[i].PreciseShutdown)
                    return Phases[i].KSPStage;

            return -1;
        }

        public bool Unguided(double t) => Phases[IndexFor(t)].Unguided;

        // the phase's kind: a skipped coast is still a coast
        public bool CoastPhase(int phase) => Phases[phase].Coast;

        // the pitchover or the zero-lift gravity turn of a Solution computed on the ground, which guidance follows by speed
        // (PadPath) and never steers
        public bool PathPhase(int phase) => Phases[phase].Pitchover || Phases[phase].ZeroLift;

        // guidance never flies the phase (Phase.Skip)
        public bool Skip(int phase) => Phases[phase].Skip;

        // the phase guidance flies after this one: the next one that isn't skipped, or -1 if none is left
        public int NextPhase(int phase)
        {
            for (int i = phase + 1; i < Phases.Count; i++)
                if (!Phases[i].Skip)
                    return i;

            return -1;
        }

        public int KSPStage(int phase) => Phases[phase].KSPStage;

        /// <summary>The KSP stage of the phase flown at <paramref name="t" />.</summary>
        public int KSPStageAt(double t) => Phases[IndexFor(t)].KSPStage;

        public int MJPhase(int phase) => Phases[phase].MJPhase;

        // -1 without a FlightPlan
        public int FlightPlanIndex(int phase) => Phases[phase].FlightPlanIndex;

        // the stage of this solution's FlightPlan snapshot that the phase was built from, null without a FlightPlan
        public FlightPlanStage? FlightPlanStage(int phase) => FlightPlan?.Stages[Phases[phase].FlightPlanIndex];

        /// <summary>
        ///     The thrust direction and KSP throttle of phase p, on its own interpolant at t clamped to the phase.  Guidance flies
        ///     the phase the vessel is in, which residuals put ahead of or behind the clock: a stage burning past its predicted end
        ///     holds the end of its phase, and one that burned out early starts the next phase from its start.
        /// </summary>
        /// <param name="phase">The phase the vessel is flying</param>
        /// <param name="t">The current MET</param>
        /// <param name="engineMinThrottle">The fraction of available thrust the engines currently produce at zero KSP throttle</param>
        public (V3, double) InertialGuidance(int phase, double t, double engineMinThrottle)
        {
            t = Clamp(t, _tmin[phase], _tmax[phase]);

            using Vec xRaw = Interpolate(phase, t);
            var x = InterpolantLayout.CreateFrom(xRaw);
            V3 u0 = (_rotation * Thrust(phase, t, x)).normalized;

            // don't command less than the optimizer's throttle floor if the interpolant dips between collocation points
            double thrustPct = Clamp(x.T, Phases[phase].MinThrottle, 1.0);
            double kspThrottle = engineMinThrottle < 1.0 ? (thrustPct - engineMinThrottle) / (1.0 - engineMinThrottle) : 1.0;

            return (u0, Clamp(kspThrottle, 0.01, 1.0));
        }

        public (V3 r, V3 v) TerminalStateVectors() => StateVectors(Tf);

        public (V3 r, V3 v) StateVectors(double t)
        {
            using Vec xRaw = Interpolate(t);
            var x = InterpolantLayout.CreateFrom(xRaw);
            return (_rotation * x.R, _rotation * x.V);
        }

        // FIXME: this is really specific display logic
        public string[] TerminalLines()
        {
            Check.False(Normalized, "TerminalLines prints SI units, use DeNormalized()");

            (V3 rf, V3 vf) = TerminalStateVectors();

            (double sma, double ecc, double inc, double lan, double argp, double tanom, _) = Astro.KeplerianFromStateVectors(_mu,
                rf, vf);

            double peR = Astro.PeriapsisFromKeplerian(sma, ecc);
            double apR = Astro.ApoapsisFromKeplerian(sma, ecc);
            double peA = peR - _rbody;
            double apA = apR <= 0 ? apR : apR - _rbody;
            double fpa = Astro.FlightPathAngle(rf, vf);
            double rT = rf.magnitude - _rbody;
            double vT = vf.magnitude;

            return new[]
            {
                $"Orbit: {peA.ToSI()}m x {apA.ToSI()}m",
                $"rT: {rT.ToSI()}m vT: {vT.ToSI()}m/s FPA: {Rad2Deg(fpa):F1}°",
                $"sma: {sma.ToSI()}m ecc: {ecc:F3} inc: {Rad2Deg(inc):F1}°",
                $"lan: {Rad2Deg(lan):F1}° argp: {Rad2Deg(argp):F1}° ta: {Rad2Deg(tanom):F1}°"
            };
        }

        private int IndexFor(double t)
        {
            for (int i = 0; i < _tmax.Count; i++)
                if (t < _tmax[i])
                    return i;
            return _tmax.Count - 1;
        }

        // the phase guidance flies in KSP stage kspStage, or the coast when coasting, or -1: skipped phases are never flown
        public int IndexForKSPStage(int kspStage, bool coasting)
        {
            // phases are in chronological order, which is descending KSPStage order, so walking backwards and
            // keeping the last match lands on the earliest (currently active) phase rather than the final one.
            int idx = -1;

            for (int i = Phases.Count - 1; i >= 0; i--)
            {
                if (Phases[i].Skip)
                    continue;
                // only ever one coast phase so this test is good enough
                if (Phases[i].Coast && coasting)
                    return i;
                // the kspstage may not match (fairing jettison), hence the inequality test
                if (!Phases[i].Coast && !coasting && Phases[i].KSPStage <= kspStage)
                    idx = i;
            }

            return idx;
        }

        private Vec Interpolate(double t) => _interpolants[IndexFor(t)].Evaluate(t);

        private Vec Interpolate(int segment, double t) => _interpolants[segment].Evaluate(t);

        public void Dispose()
        {
            foreach (VecInterpolant i in _interpolants)
                i.Dispose();
            _interpolants.Clear();
        }
    }
}
