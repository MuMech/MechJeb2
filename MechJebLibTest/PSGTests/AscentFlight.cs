/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using MechJebLib.Staging;
using MechJebLib.TwoBody;
using Xunit;
using static MechJebLibTest.PSGTests.SolutionTests;

namespace MechJebLibTest.PSGTests
{
    /// <summary>
    ///     A stand-in rocket for the AscentStateMachine to fly, one physics tick at a time: it gathers the inputs, steps the
    ///     machine, applies the command as MechJebModulePSGAutopilot does, runs MechJeb's autostaging (MechJebLib's
    ///     StagingController over the stand-in's parts, AscentFlightPredicates), and burns the propellant.
    ///     The rocket is a list of engines, each lit by one KSP stage and dropped by another, with its propellant in seconds of
    ///     burn at full throttle, and of other parts (fairings) dropped by a stage.  Every engine gives a unit of thrust on a
    ///     vessel of unit mass.
    ///     The stage stats are a model of the FuelFlowSimulation run on the vessel as it is, one row per KSP stage from the top
    ///     (KSP stage 0) down to the current stage, refreshed every StatsPeriod, so they are stale right after staging.
    ///     The autostaging won't drop an engine with propellant left (InverseStageDecouplesActiveOrIdleEngineOrTank), which is
    ///     what makes a booster cut with propellant left a relight hazard, and stops at the autopilot's autostage limit but for
    ///     fairings.
    ///     The vessel rides the synthetic trajectory of SolutionTests (r x v grows strictly with time) while it thrusts or
    ///     coasts, so terminal guidance meets the target's angular momentum at the end of the Solution.  The flight starts at
    ///     MET 4096 s, where those Solutions start, high above the pad, so with no path to fly (PadPath) the first tick takes
    ///     PRELAUNCH to guidance.  A Solution shaped like one computed on the ground has its path legs (Pitchover, ZeroLift),
    ///     whose thrust turns from straight out along R to a heading of 60°, so their pitch falls as the vessel speeds up along
    ///     the trajectory.  The vessel moves along it at TrajectoryRate while it thrusts, so below 1 it lags the plan's clock.
    /// </summary>
    internal sealed class AscentFlight
    {
        // a physics tick
        public const double DT = 0.02;

        // the delta-v of a second of burn, in the stage stats
        public const double DV_PER_SECOND = 100;

        // PSGSimulation's minimum delta-v of a stage the plan burns
        public const double MIN_DV = 40;

        // the flight starts where the synthetic Solutions start
        public const double MET0 = T0;

        private const double UT0 = 100000;

        // the thrust acceleration along the synthetic trajectory
        private static readonly V3 _accel = VELOCITY_SCALE / 4 / TIME_SCALE * _yHat;

        public enum StagedBy { AUTOSTAGING, STAGE, IMMEDIATE, HAND }

        public sealed class Engine
        {
            public readonly uint Id;

            // the KSP stage that lights it
            public readonly int Ignite;

            // the KSP stage whose firing drops it, -1 if none does
            public readonly int Drop;

            // its propellant, in seconds of burn at full throttle
            public double Fuel;

            // the MET it fails (no thrust, with its propellant left), and the MET before which it won't light (waiting for the
            // propellant to settle); the stage stats see neither
            public double FailAt  = double.PositiveInfinity;
            public double LightAt = double.NegativeInfinity;

            // how many times it lit: a cut engine that lit again was relit, and the UT it last did
            public int    Burns;
            public double LitAt;

            public bool Thrusting;

            public Engine(uint id, int ignite, int drop, double fuel)
            {
                Id = id;
                Ignite = ignite;
                Drop = drop;
                Fuel = fuel;
            }
        }

        private readonly struct Part
        {
            public readonly uint Id;
            public readonly int  Drop;
            public readonly bool Fairing;

            public Part(uint id, int drop, bool fairing)
            {
                Id = id;
                Drop = drop;
                Fairing = fairing;
            }
        }

        public readonly struct Tick
        {
            public readonly double        Met;
            public readonly PSGState      From;
            public readonly PSGState      State;
            public readonly int           Stage;
            public readonly AscentCommand Command;

            // where the vessel was on the trajectory, which its inputs were made from
            public readonly double TrajectoryT;

            public Tick(double met, PSGState from, PSGState state, int stage, AscentCommand command, double trajectoryT)
            {
                TrajectoryT = trajectoryT;
                Met = met;
                From = from;
                State = state;
                Stage = stage;
                Command = command;
            }
        }

        public readonly struct Staging
        {
            public readonly double   Met;
            public readonly int      From;
            public readonly StagedBy By;

            public Staging(double met, int from, StagedBy by)
            {
                Met = met;
                From = from;
                By = by;
            }

            public override string ToString() => $"{By} {From}->{From - 1} at {Met:F2}";
        }

        public readonly AscentStateMachine Machine = new AscentStateMachine();

        public readonly List<Engine> Engines = new List<Engine>();
        private readonly List<Part>  _parts  = new List<Part>();

        public int Stage;

        // the vessel's controls
        public double Throttle;
        public bool   RCSGroup;

        // the RCS: forward thrust (ForwardRCS when there is some), its propellant in seconds, and how fast it moves the vessel
        // along the trajectory, relative to the engines
        public double RcsThrust;
        public double RcsFuel           = double.PositiveInfinity;
        public double RcsTrajectoryRate = 1;

        // what the stage stats say about the ullage: how far the engines' propellant has to be pushed to settle (m/s), and the mass
        // and the RCS thrust of the vessel in each KSP stage, RcsThrust by default
        public double             UllageDeltaV = 1;
        public Func<int, double>  StageMass    = s => 1;
        public Func<int, double>? StageRcs;

        // the stage stats runs fail, which publishes no rows
        public bool StatsFail;

        // the autostaging: the user's limit, the autopilot's last request, hot staging (a stage that only lights engines waits
        // until the last stage's burn time is down to the lead time: 0 waits for the current engines to burn out), fairings
        // held by their conditions (the atmosphere), the pre-delay (Staging.Stage() asked for that long first), and KSP's
        // staging cooldown (the post delay too)
        public bool   Autostage = true;
        public int    UserAutostageLimit;
        public int    AutostageLimit = -1;
        public bool   HotStaging;
        public double HotStagingLeadTime;
        public bool   HoldFairings;
        public double AutostagePreDelay;
        public double StagingCooldown    = 0.5;
        public double RefuseStagingUntil = double.NegativeInfinity;

        // the guidance requests KSP refused
        public int StagingRefusals;

        public double StatsPeriod = 0.1;

        // the rest of the inputs
        public bool   Grounded;
        public bool   LiftedOff = true;
        public bool   PrelaunchDone    = true;
        public bool   CountdownActive;
        public bool   RCSUllage        = true;
        public int    SpinupStage      = -1;
        public double SpinupLeadTime   = 5;

        // the dynamic pressure in Pa at a point of the trajectory (an MET of it), none without one, and the closed loop threshold
        // guidance takes over from the gravity turn at past max Q, 0 for none (AscentInputs.DynamicPressure, QGuidance)
        public Func<double, double>? DynamicPressureAt;
        public double                QGuidance;

        // Auto-warp, which the flight only logs: it always steps at DT
        public bool Autowarp;

        // the optimizer has solved the coast, and the engines are short of their minimum thrust for this long after they light
        public bool   CoastSolved = true;
        public double SpoolTime;

        // Where the vessel points, and how fast it turns to what it is told to (rad/s): at once by default
        public V3     Axis;
        public double SlewRate = double.PositiveInfinity;
        private bool  _turning;

        // The coast on a real orbit, from this state at its start, in and out of an atmosphere with its top at this radius
        public (V3 r, V3 v)? CoastOrbit;
        public double        AtmosphereRadius;

        public int    Ticks;
        public double Met  => MET0 + Ticks * DT;
        public double Time => UT0 + Ticks * DT;

        // where the vessel is on the synthetic trajectory (an MET of it), and whether it moved along it in the last tick
        public  double TrajectoryT = MET0;
        private bool   _moving;

        // how fast the vessel moves along the trajectory while its engines thrust, relative to the clock
        public double TrajectoryRate = 1;

        public readonly List<Tick>    Log      = new List<Tick>();
        public readonly List<Staging> Stagings = new List<Staging>();

        private List<FuelStats> _stats = new List<FuelStats>();
        private double          _statsTime = double.NaN;
        private double          _lastStageTime = double.NegativeInfinity;
        private bool            _rcsForward;

        // the staging controller: the rules, and its timer (the user's limit, the post delay and the pre-delay)
        private readonly StagingController _staging = new StagingController();

        public AscentFlight(int stage) => Stage = stage;

        public Engine AddEngine(uint id, int ignite, int drop, double fuel)
        {
            var engine = new Engine(id, ignite, drop, fuel);
            Engines.Add(engine);
            return engine;
        }

        public void AddPart(uint id, int drop, bool fairing = false) => _parts.Add(new Part(id, drop, fairing));

        public Engine EngineOf(uint id) => Engines.Single(e => e.Id == id);

        /*
         * The vessel
         */

        private bool Attached(int drop) => Stage > drop;

        private bool Ignited(Engine e) => Stage <= e.Ignite;

        // gives thrust when throttled up
        private bool Available(Engine e) => Attached(e.Drop) && Ignited(e) && e.Fuel > 0 && Met < e.FailAt && Met >= e.LightAt;

        internal bool Decouples(int stage) => Engines.Any(e => e.Drop == stage) || _parts.Any(p => p.Drop == stage);

        internal bool HasFairing(int stage) => _parts.Any(p => p.Drop == stage && p.Fairing && Attached(p.Drop));

        // the stage drops fairings and nothing else, and lights no engine
        internal bool IsFairingOnlyStage(int stage) =>
            HasFairing(stage) && _parts.All(p => p.Drop != stage || p.Fairing) && !Engines.Any(e => e.Drop == stage || e.Ignite == stage);

        // autostaging never drops an engine with propellant (a failed one is dead)
        internal bool DropsFueledEngine(int stage) => Engines.Any(e => e.Drop == stage && Attached(e.Drop) && e.Fuel > 0 && Met < e.FailAt);

        internal bool LightsEngines(int stage) => Engines.Any(e => e.Ignite == stage);

        // InverseStageHasActiveEngines: lit, with propellant
        internal bool HasActiveEngines() => Engines.Any(e => Attached(e.Drop) && Ignited(e) && e.Fuel > 0);

        /// <summary>
        ///     MechJebModuleStagingController.LastNonZeroDVStageBurnTime over the stage stats as they are (stale for a
        ///     StatsPeriod): the burn time of the bottom row with some, summed over that KSP stage's rows; +∞ with no rows.
        /// </summary>
        internal double LastNonZeroDVStageBurnTime()
        {
            if (_stats.Count == 0)
                return double.PositiveInfinity;

            int kspStage = -1;
            int row;
            double dt = 0;

            for (row = _stats.Count - 1; row >= 0; row--)
                if (_stats[row].DeltaTime > 0)
                {
                    kspStage = _stats[row].KSPStage;
                    break;
                }

            for (; row >= 0 && _stats[row].KSPStage == kspStage; row--)
                dt += _stats[row].DeltaTime;

            return dt;
        }

        private HashSet<uint> PartIds()
        {
            var ids = new HashSet<uint>();
            foreach (Engine e in Engines)
                if (Attached(e.Drop))
                    ids.Add(e.Id);
            foreach (Part p in _parts)
                if (Attached(p.Drop))
                    ids.Add(p.Id);
            return ids;
        }

        /// <summary>
        ///     The stage stats of the vessel now, top-down.  Like the FuelFlowSimulation, a stage burns until the engines the next
        ///     stage drops are out, or (when the next stage drops nothing) until all of its engines are out, and is staged at once
        ///     when the next stage only drops other parts.  A row lists the engines with propellant that burn in its stage.
        /// </summary>
        public List<FuelStats> Stats()
        {
            var fuel = Engines.ToDictionary(e => e, e => e.Fuel);
            var rows = new FuelStats[Stage + 1];

            for (int s = Stage; s >= 0; s--)
            {
                List<Engine> burning = Engines.Where(e => e.Ignite >= s && e.Drop < s && fuel[e] > 0).ToList();

                IEnumerable<Engine> waitFor = s == 0 || !Decouples(s - 1) ? burning : burning.Where(e => e.Drop == s - 1);
                double duration = waitFor.Select(e => fuel[e]).DefaultIfEmpty(0).Max();

                var row = new FuelStats
                {
                    KSPStage = s,
                    DeltaV = DV_PER_SECOND * duration,
                    DeltaTime = duration,
                    Isp = 300,
                    StartMass = StageMass(s),
                    EndMass = StageMass(s),
                    Thrust = burning.Count,
                    MaxThrust = burning.Count,
                    MinThrust = burning.Count,
                    RcsThrust = StageRcs?.Invoke(s) ?? RcsThrust,
                    UllageDeltaV = burning.Count > 0 ? UllageDeltaV : 0
                };

                foreach (Engine e in burning)
                {
                    row.AddEngineSignature(new EngineSignature(e.Id, 0));
                    fuel[e] = Math.Max(fuel[e] - duration, 0);
                }

                row.SortEngineSignatures();
                rows[s] = row;
            }

            return rows.ToList();
        }

        private void RefreshStats()
        {
            _stats = StatsFail ? new List<FuelStats>() : Stats();
            _statsTime = Time;
        }

        /*
         * Plans and Solutions
         */

        /// <summary>
        ///     The stage editor's plan over the stage stats now: the bottom planned burn rows (all of them by default), and the
        ///     coast in the slot of its kind at the stats row coastRow, with the spin-up if spinup; the last unguided burn rows
        ///     unguided and full.
        /// </summary>
        public FlightPlan Plan(PlanEditor.CoastKind? coast = null, int coastRow = -1, int planned = 0, int unguided = 0, bool spinup = false)
        {
            List<FuelStats> rows = Stats();
            var editor = new PlanEditor(new LogicalPlan(), rows, MIN_DV);
            if (planned > 0)
                editor.EndAt(planned - 1);
            for (int i = editor.BurnRows.Count - unguided; i < editor.BurnRows.Count; i++)
            {
                editor.SetGuided(i, false);
                editor.SetFullBurn(i, true);
            }

            if (coast.HasValue)
                Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(coast.Value, coastRow)));
            if (spinup)
                editor.SetCoastSpinup(true);

            FlightPlan? plan = FlightPlan.FromLogicalPlan(editor.Plan(), rows, rows, MIN_DV);
            Assert.NotNull(plan);
            return plan!;
        }

        // the path of a Solution computed on the ground (Solution.PathPhase)
        public enum PathKind { NONE, PITCHOVER, ZERO_LIFT }

        public readonly struct Leg
        {
            public readonly double   Seconds;
            public readonly bool     Coast;
            public readonly bool     AllowShutdown;
            public readonly bool     PropellantLeft;
            public readonly PathKind Path;

            // the next leg is the rest of this leg's stage (Ascent.SplitForPitchover, SplitForGuidance)
            public readonly bool Continues;

            public Leg(double seconds, bool coast, bool allowShutdown, bool propellantLeft, PathKind path = PathKind.NONE,
                bool continues = false)
            {
                Seconds = seconds;
                Coast = coast;
                AllowShutdown = allowShutdown;
                PropellantLeft = propellantLeft;
                Path = path;
                Continues = continues;
            }
        }

        // a fixed burn time stage, or the guided rest of one the path hands over in
        public static Leg Fixed(double seconds) => new Leg(seconds, false, false, false);

        // an optimized burn the optimizer ends with propellant left
        public static Leg Cut(double seconds) => new Leg(seconds, false, true, true);

        // an optimized burn that burns all of its propellant
        public static Leg Optimized(double seconds) => new Leg(seconds, false, true, false);

        public static Leg Coast(double seconds) => new Leg(seconds, true, true, false);

        // the pitchover, the start of its stage
        public static Leg Pitchover(double seconds) => new Leg(seconds, false, false, false, PathKind.PITCHOVER, true);

        // the zero-lift gravity turn: the rest of its stage, or the part of it before guidance takes over the rest (continues)
        public static Leg ZeroLift(double seconds, bool continues = false) =>
            new Leg(seconds, false, false, false, PathKind.ZERO_LIFT, continues);

        // the horizontal the path turns towards: heading 60°, as x is on the equator, with y east and z north
        private static readonly V3 _pathHorizontal = new V3(0, Math.Sin(Math.PI / 3), Math.Cos(Math.PI / 3));

        // the path's thrust turns 85° from straight out along x towards _pathHorizontal, a fraction f of the way along it
        private static V3 PathU(double f)
        {
            double theta = 85 * Math.PI / 180 * f;
            return _xHat * Math.Cos(theta) + _pathHorizontal * Math.Sin(theta);
        }

        /// <summary>
        ///     A Solution over the flight plan's stages that aren't done, from startIndex (the bottom by default) up, one leg
        ///     each, starting at MET start.  As SolutionBuilder.AnalyzeStages does, the last leg is the terminal stage, the last
        ///     optimized burn has the precise shutdown, and the legs before it too short to fly (a zero-length coast or burn) are
        ///     skipped.  Guidance flies its own copy of the flight plan.  A leg that Continues shares its stage with the next
        ///     one, as the pitchover and the gravity turn do, which takes it on with mass continuity.
        /// </summary>
        public static Solution Solve(FlightPlan plan, double start, int startIndex, params Leg[] legs) =>
            Solve(plan, start, startIndex, double.NaN, 1, V3.zero, legs);

        /// <summary>
        ///     Like Solve, with the vertical rise of a solution computed on the ground in front of it, from MET riseStart to
        ///     start, and every burn planned at the given throttle (which is also its MinThrottle).
        /// </summary>
        public static Solution SolveWithRise(FlightPlan plan, double riseStart, double start, double throttle, params Leg[] legs) =>
            Solve(plan, start, plan.Stages.Count - 1, riseStart, throttle, V3.zero, legs);

        private static Solution Solve(FlightPlan plan, double start, int startIndex, double riseStart, double throttle, V3 w, Leg[] legs)
        {
            var indices = new List<int>();
            for (int i = startIndex; i >= 0; i--)
                if (!plan.Stages[i].Done)
                    indices.Add(i);

            // the stage of each leg, and the seconds each stage burns or coasts
            var legStage = new int[legs.Length];
            int stages = 0;
            for (int k = 0; k < legs.Length; k++)
            {
                legStage[k] = stages;
                if (!legs[k].Continues)
                    stages++;
            }

            Assert.Equal(indices.Count, stages);

            var stageSeconds = new double[stages];
            for (int k = 0; k < legs.Length; k++)
                stageSeconds[legStage[k]] += legs[k].Seconds;

            int precise = Array.FindLastIndex(legs, l => l.AllowShutdown && !l.Coast);

            // the path, from the start of its first leg to the end of its last
            double pathStart = (start - T0) / TIME_SCALE;
            int lastPath = Array.FindLastIndex(legs, l => l.Path != PathKind.NONE);
            double pathEnd = pathStart;
            for (int k = 0; k <= lastPath; k++)
                pathEnd += legs[k].Seconds / TIME_SCALE;

            var segs = new Seg[legs.Length];
            double tbar = (start - T0) / TIME_SCALE;
            double m = 64 * Math.Pow(4, legs.Length);
            double riseM0 = 2 * m;
            double burned = 0; // the seconds of its stage the legs before this one burned

            for (int k = 0; k < legs.Length; k++)
            {
                int s = legStage[k];
                FlightPlanStage stage = plan.Stages[indices[s]];
                Leg leg = legs[k];
                double tbar1 = tbar + leg.Seconds / TIME_SCALE;

                Phase phase;
                if (leg.Coast)
                {
                    phase = NewCoast(stage.KSPStage, stage.MJStage, m);
                    segs[k] = new Seg(phase, tbar, tbar1, m, m, _yHat, _yHat, 0, 0);
                }
                else
                {
                    // the stage burns from m to m / 2, each of its legs its share; a zero-length burn burns nothing, though its
                    // stage's thrust needs a burn time
                    double total = stageSeconds[s];
                    phase = NewBurn(stage.KSPStage, stage.MJStage, m, m / 2, 300, total > 0 ? total : 1, leg.AllowShutdown,
                        minThrottle: throttle);
                    phase.PropellantLeft = leg.PropellantLeft;

                    double m0 = total > 0 ? m * (1 - 0.5 * burned / total) : m;
                    double mf = total > 0 ? m * (1 - 0.5 * (burned + leg.Seconds) / total) : m;

                    // the pitchover starts straight up, where the vertical rise ends
                    V3 u0 = _yHat, u1 = _yHat;
                    if (leg.Path != PathKind.NONE)
                    {
                        u0 = leg.Path == PathKind.PITCHOVER ? RBarAt(tbar).normalized : PathU((tbar - pathStart) / (pathEnd - pathStart));
                        u1 = PathU((tbar1 - pathStart) / (pathEnd - pathStart));
                    }

                    segs[k] = new Seg(phase, tbar, tbar1, m0, mf, u0, u1, throttle, throttle);
                }

                phase.Pitchover = leg.Path == PathKind.PITCHOVER;
                phase.ZeroLift = leg.Path == PathKind.ZERO_LIFT;
                phase.MassContinuity = k > 0 && legs[k - 1].Continues;
                phase.Unguided        = stage.Unguided && leg.Path == PathKind.NONE;
                phase.FlightPlanIndex = indices[s];
                phase.PreciseShutdown = k == precise;
                phase.TerminalStage = k == legs.Length - 1;
                phase.Skip = !phase.TerminalStage && leg.Seconds / TIME_SCALE < SolutionBuilder.SKIP_TIME;
                tbar = tbar1;

                if (leg.Continues)
                {
                    burned += leg.Seconds;
                    continue;
                }

                burned = 0;
                if (!leg.Coast)
                    m /= 4;
            }

            return double.IsNaN(riseStart) ? Build(plan, w, segs) : BuildWithRise(plan, (riseStart - T0) / TIME_SCALE, riseM0, segs);
        }

        public static Solution Solve(FlightPlan plan, double start, params Leg[] legs) => Solve(plan, start, plan.Stages.Count - 1, legs);

        // on a planet that rotates at w (rad/s)
        public static Solution SolveRotating(FlightPlan plan, double start, V3 w, params Leg[] legs) =>
            Solve(plan, start, plan.Stages.Count - 1, double.NaN, 1, w, legs);

        // the flight plan guidance flies, as it has reconciled it
        public FlightPlan FlownPlan => Machine.Solution!.FlightPlan!;

        /*
         * Flying
         */

        public void Engage(Solution solution)
        {
            RefreshStats();
            Machine.Start();
            Assert.True(Machine.SetSolution(solution));
        }

        public void Step()
        {
            if (double.IsNaN(_statsTime))
                RefreshStats();

            PSGState from = Machine.State;
            AscentCommand cmd = Machine.Step(Inputs());
            Log.Add(new Tick(Met, from, Machine.State, Stage, cmd, TrajectoryT));

            Apply(cmd);
            Turn(cmd);
            Autostaging();
            Physics();
        }

        public void Run(double seconds)
        {
            int n = (int)Math.Round(seconds / DT);
            for (int i = 0; i < n; i++)
                Step();
        }

        // steps until done or until maxSeconds have passed, and says whether it got done
        public bool RunUntil(Func<AscentFlight, bool> done, double maxSeconds = 1000)
        {
            int n = (int)Math.Round(maxSeconds / DT);
            for (int i = 0; i < n; i++)
            {
                Step();
                if (done(this))
                    return true;
            }

            return false;
        }

        public bool RunUntil(PSGState state, double maxSeconds = 1000) => RunUntil(f => f.Machine.State == state, maxSeconds);

        // flies to FINISHED
        public void Fly(double maxSeconds = 1000) => Assert.True(RunUntil(PSGState.FINISHED, maxSeconds), $"not finished: {Sequence()}");

        // on the synthetic trajectory, or in a coast on CoastOrbit
        public (V3 r, V3 v) StateNow()
        {
            if (CoastOrbit == null || !Machine.HasCoasted)
                return (ExpectedR(TrajectoryT), ExpectedV(TrajectoryT));

            return Shepperd.Solve(Machine.Solution!.Mu, Time - Machine.CoastStartTime, CoastOrbit.Value.r, CoastOrbit.Value.v);
        }

        private AscentInputs Inputs()
        {
            (V3 r, V3 v) = StateNow();

            return new AscentInputs
            {
                Met = Met,
                Time = Time,
                Dt = DT,
                CurrentStage = Stage,
                Grounded = Grounded,
                LiftedOff = LiftedOff,
                Mass = 1,
                ThrustAvailable = Engines.Count(Available),
                MinThrottle = 0,
                RCSThrustUp = RCSGroup && RcsFuel > 0 ? RcsThrust : 0,
                ForwardRCS = RcsThrust > 0,
                RCSGroup = RCSGroup,
                R = r,
                V = v,
                A = _moving ? _accel : V3.zero,
                VacStats = _stats,
                AtmoStats = _stats,
                VacT = _statsTime,
                PartIds = PartIds(),
                PrelaunchDone = PrelaunchDone,
                CountdownActive = CountdownActive,
                RCSUllage = RCSUllage,
                SpinupStage = SpinupStage,
                SpinupLeadTime = SpinupLeadTime,
                DynamicPressure = DynamicPressureAt?.Invoke(TrajectoryT) ?? 0,
                QGuidance = QGuidance,
                Autowarp = Autowarp,
                Axis = Axis,
                TurnRate = _turning ? SlewRate : 0,
                AtmosphereRadius = AtmosphereRadius,
                SpoolingUp = Engines.Any(e => e.Thrusting && Time - e.LitAt < SpoolTime),
                NextStageFairing = HasFairing(Stage - 1) && !Engines.Any(e => e.Drop == Stage - 1 || e.Ignite == Stage - 1) &&
                    !_parts.Any(p => p.Drop == Stage - 1 && !p.Fairing),
                CoastSolved = CoastSolved
            };
        }

        // turns towards the direction of an INERTIAL attitude, at the slew rate
        private void Turn(AscentCommand cmd)
        {
            _turning = false;
            if (cmd.Attitude != AscentAttitude.INERTIAL)
                return;

            double angle = V3.Angle(Axis, cmd.Direction);
            if (double.IsPositiveInfinity(SlewRate) || angle <= SlewRate * DT)
            {
                Axis = cmd.Direction;
                return;
            }

            Axis = V3.Slerp(Axis, cmd.Direction, SlewRate * DT / angle);
            _turning = true;
        }

        // as MechJebModulePSGAutopilot.Apply, with no countdown holding for liftoff
        private void Apply(AscentCommand cmd)
        {
            if ((cmd.Events & (AscentEvents.COAST_STARTED | AscentEvents.FINISHED)) != 0)
                Throttle = 0;

            if (cmd.RCSGroupOn)
                RCSGroup = true;

            if (cmd.AutostageLimit >= 0)
                AutostageLimit = cmd.AutostageLimit;

            switch (cmd.Throttle)
            {
                case AscentThrottle.GUIDED:
                    Throttle = cmd.ThrottleValue;
                    break;
                case AscentThrottle.OFF:
                case AscentThrottle.RCS_FORWARD:
                    Throttle = 0;
                    break;
            }

            _rcsForward = cmd.Throttle == AscentThrottle.RCS_FORWARD;

            switch (cmd.Staging)
            {
                case AscentStaging.STAGE:
                    StageWithDelays(StagedBy.STAGE);
                    break;
                case AscentStaging.IMMEDIATE:
                    if (Stage > 0)
                        TryStage(StagedBy.IMMEDIATE);
                    break;
            }
        }

        // MechJebModuleStagingController.OnFixedUpdate: the staging controller's tick while autostage is on (no clamps, chutes
        // or ullage on the stand-in)
        private void Autostaging()
        {
            if (!Autostage)
                return;

            var predicates = new AscentFlightPredicates(this);
            StagingCommand command = _staging.Step(ref predicates, ReadStagingInputs(), Rules(), Time, DT);
            if (command.StageNow)
                TryStage(StagedBy.AUTOSTAGING);
        }

        // the staging rules: the fairing conditions are one, the dynamic pressure, which HoldFairings sets above its limit
        private StagingRules Rules() =>
            new StagingRules
            {
                AutostageLimit                   = UserAutostageLimit,
                AutostagePreDelay                = AutostagePreDelay,
                AutostagePostDelay               = StagingCooldown,
                FairingMaxDynamicPressureEnabled = true,
                FairingMaxDynamicPressure        = 0,
                HotStaging                       = HotStaging,
                HotStagingLeadTime               = HotStagingLeadTime
            };

        // the vessel's state for the rules; full thrust, so the thrust inputs hold nothing (the stand-in has no clamps)
        private StagingInputs ReadStagingInputs() =>
            new StagingInputs
            {
                CurrentStage      = Stage,
                ActiveModuleLimit = AutostageLimit,
                HasAtmosphere     = true,
                DynamicPressure   = HoldFairings ? 1 : 0,
                ThrustLastFrame   = 1,
                ThrustMaxThrottle = 1,
                LastThrottle      = Throttle
            };

        // Staging.Stage(): the user's limit and the post delay, then the pre-delay, which counts down while it is asked every tick
        private void StageWithDelays(StagedBy by)
        {
            if (_staging.Timer.Request(Time, DT, Stage, Rules()))
                TryStage(by);
        }

        // Staging.ImmediateStage(): only KSP's staging cooldown
        private void TryStage(StagedBy by)
        {
            if (Met < RefuseStagingUntil || Time - _lastStageTime < StagingCooldown)
            {
                if (by != StagedBy.AUTOSTAGING)
                    StagingRefusals++;
                return;
            }

            Stagings.Add(new Staging(Met, Stage, by));
            Stage--;
            _lastStageTime = Time;
            // every stage of the stand-in rocket decouples something: the post delay starts
            _staging.Timer.DecouplerStaged(Time);
            _staging.Timer.Fired();
        }

        // staged by the pilot
        public void StageByHand()
        {
            if (Stage > 0)
                TryStage(StagedBy.HAND);
        }

        private void Physics()
        {
            bool thrusting = false;
            foreach (Engine e in Engines)
            {
                bool on = Available(e) && Throttle > 0;
                if (on && !e.Thrusting)
                {
                    e.Burns++;
                    e.LitAt = Time;
                }

                e.Thrusting = on;
                if (!on)
                    continue;

                e.Fuel = Math.Max(e.Fuel - DT * Throttle, 0);
                thrusting = true;
            }

            bool rcs = _rcsForward && RCSGroup && RcsThrust > 0 && RcsFuel > 0;
            if (rcs)
                RcsFuel = Math.Max(RcsFuel - DT, 0);

            // held on the ground (the clamps) it goes nowhere, however much it thrusts
            double rate = Grounded ? 0 : thrusting ? TrajectoryRate : Machine.IsCoasting ? 1 : rcs ? RcsTrajectoryRate : 0;
            TrajectoryT += rate * DT;
            _moving = rate > 0;

            Ticks++;

            if (Time - _statsTime >= StatsPeriod - 1e-9)
                RefreshStats();
        }

        /*
         * What happened
         */

        // the states it went through, e.g. "PRELAUNCH BURNING FINISHED"
        public string Sequence()
        {
            var states = new List<PSGState> { PSGState.PRELAUNCH };
            foreach (Tick t in Log)
                if (t.State != states[states.Count - 1])
                    states.Add(t.State);
            return string.Join(" ", states);
        }

        // the MET of the first tick that entered the state, NaN if none did
        public double EnteredAt(PSGState state)
        {
            foreach (Tick t in Log)
                if (t.State == state && t.From != state)
                    return t.Met;
            return double.NaN;
        }

        public IEnumerable<Tick> In(PSGState state) => Log.Where(t => t.State == state);

        public int Count(AscentEvents e) => Log.Count(t => (t.Command.Events & e) != 0);

        public int Count(AscentMessages m) => Log.Count(t => (t.Command.Messages & m) != 0);

        public double At(AscentEvents e) => Log.Where(t => (t.Command.Events & e) != 0).Select(t => t.Met).DefaultIfEmpty(double.NaN).First();

        public string StagingLog() => string.Join(", ", Stagings);
    }
}
