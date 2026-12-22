/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using System.Text;
using System.Threading;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.PSG.Terminal;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.PSG
{
    public partial class Ascent
    {
        public class AscentBuilder
        {
            private readonly PhaseCollection _phases = new PhaseCollection();

            private V3        _r0               { get; set; }
            private V3        _v0               { get; set; }
            private V3        _u0               { get; set; }
            private double    _t0               { get; set; }
            private double    _mu               { get; set; }
            private double    _rbody            { get; set; } = 1.0;
            private double    _h0               { get; set; }
            private double    _rho0CdAref       { get; set; }
            private double    _rho0             { get; set; }
            private V3        _w                { get; set; } = V3.zero;
            private double    _apR              { get; set; }
            private double    _peR              { get; set; }
            private double    _attR             { get; set; }
            private double    _incT             { get; set; }
            private double    _lanT             { get; set; }
            private double    _argpT            { get; set; }
            private double    _fpaT             { get; set; }
            private bool      _attachAltFlag    { get; set; }
            private bool      _lanflag          { get; set; }
            private bool      _argpflag         { get; set; }
            private bool      _fixedBurnTime    { get; set; }
            private int       _optimizerTimeout { get; set; } = Optimizer.DEFAULT_TIMEOUT;
            private bool      _padStart         { get; set; }
            private double    _riseHeight       { get; set; }
            private bool?     _zeroLift         { get; set; }
            private double    _qGuidance        { get; set; } = -1;
            private Solution? _solution         { get; set; }

            private FlightPlan? _flightPlan;

            /// <summary>
            ///     Adds a burn phase.  flightPlanIndex is the index into the FlightPlan's Stages of the stage it is built
            ///     from, and must be given for every phase when there is a FlightPlan, and for none when there isn't.
            ///     minRadius is the least distance from the planet's center the phase is flown at, in meters, or 0 for no
            ///     limit.  Any phase takes one: a limit the phase can't meet only makes the problem infeasible.
            /// </summary>
            public AscentBuilder AddStage(double m0, double mf, double thrust, double isp, int kspStage,
                int mjPhase, bool unguided = false, bool allowShutdown = true, bool massContinuity = false, double ispCurrent = -1,
                double minThrottle = 1.0, int flightPlanIndex = -1, double minRadius = 0)
            {
                var sb = new StringBuilder();
                sb.Append($"[MechJebLib.AscentBuilder] AddStage({m0}, {mf}, {thrust}, {isp}, {kspStage}, {mjPhase}");
                if (unguided)
                    sb.Append(", unguided: true");
                if (!allowShutdown)
                    sb.Append(", allowShutdown: false");
                if (massContinuity)
                    sb.Append(", massContinuity: true");
                if (ispCurrent >= 0)
                    sb.Append($", ispCurrent: {ispCurrent}");
                // ReSharper disable once CompareOfFloatsByEqualityOperator
                if (minThrottle != 1.0)
                    sb.Append($", minThrottle: {minThrottle}");
                AppendMinRadius(sb, minRadius);
                sb.Append(")");
                PrintDebug(sb.ToString());

                Check.NonNegativeFinite(minRadius, nameof(minRadius));

                // the flightPlanIndex is left out of the debug line above so that a replayed builder call (which has no
                // FlightPlan) passes CheckFlightPlanIndices
                Phase phase = Phase.NewStage(m0, mf, thrust, isp, kspStage, mjPhase, unguided, allowShutdown, massContinuity, ispCurrent, minThrottle);
                phase.FlightPlanIndex = flightPlanIndex;
                phase.MinRadius = minRadius;
                _phases.Add(phase);

                return this;
            }

            public AscentBuilder AerodynamicConstants(double cd, double aRef, double rho0, double h0, V3 w)
            {
                PrintDebug($"[MechJebLib.AscentBuilder] AerodynamicConstants({cd}, {aRef}, {rho0}, {h0}, new V3({w}))");
                _h0 = h0;
                _rho0CdAref = cd * aRef * rho0;
                _rho0 = rho0;
                _w = w;
                return this;
            }

            /// <summary>
            ///     Adds a coast phase.  flightPlanIndex and minRadius are as for AddStage.
            /// </summary>
            public AscentBuilder AddCoast(double m0, double mf, double mint, double maxt, int kspStage, int mjPhase, bool unguided = false, bool massContinuity = false,
                int flightPlanIndex = -1, double minRadius = 0)
            {
                var sb = new StringBuilder();
                sb.Append($"[MechJebLib.AscentBuilder] AddCoast({m0}, {mf}, {mint}, {maxt}, {kspStage}, {mjPhase}");
                if (unguided)
                    sb.Append(", unguided: true");
                if (massContinuity)
                    sb.Append(", massContinuity: true");
                AppendMinRadius(sb, minRadius);
                sb.Append(")");
                PrintDebug(sb.ToString());

                // user-settable (MinCoast/MaxCoast); validated here and not in Phase.NewCoast because the hoverslam
                // simulation uses negative coast times to propagate backwards.
                Check.NonNegativeFinite(mint, nameof(mint));
                Check.NonNegativeFinite(maxt, nameof(maxt));
                Check.True(maxt >= mint, "coast maxt must be >= mint");
                Check.NonNegativeFinite(minRadius, nameof(minRadius));

                Phase phase = Phase.NewCoast(m0, mf, mint, maxt, kspStage, mjPhase, unguided, massContinuity);
                phase.FlightPlanIndex = flightPlanIndex;
                phase.MinRadius = minRadius;
                _phases.Add(phase);

                return this;
            }

            // the optional argument of AddStage and AddCoast in their debug lines, so that a replayed call has it
            private static void AppendMinRadius(StringBuilder sb, double minRadius)
            {
                // ReSharper disable once CompareOfFloatsByEqualityOperator
                if (minRadius != 0)
                    sb.Append($", minRadius: {minRadius}");
            }

            /// <summary>
            ///     The initial state.  t0 is the MET of r0/v0 in seconds: the time since liftoff, and zero on the ground.  The
            ///     Solution's clock is MET as well.
            /// </summary>
            public AscentBuilder Initial(V3 r0, V3 v0, V3 u0, double t0, double mu, double rbody)
            {
                CheckDebug.NonZeroFinite(r0);
                CheckDebug.NonZeroFinite(v0);
                CheckDebug.NonNegativeFinite(t0);
                CheckDebug.PositiveFinite(mu);
                CheckDebug.PositiveFinite(rbody);

                PrintDebug($"[MechJebLib.AscentBuilder] Initial(new V3({r0}), new V3({v0}), new V3({u0}), {t0}, {mu}, {rbody})");
                _r0 = r0;
                _v0 = v0;
                _u0 = u0.normalized;
                _t0 = t0;
                _mu = mu;
                _rbody = rbody;
                return this;
            }

            public Ascent Build()
            {
                Check.True(_phases.Count > 0, "no stages to optimize");
                CheckFlightPlanIndices();

                double m0 = _phases[0].M0;
                ITerminal terminal;

                _fixedBurnTime = true;
                foreach (Phase? p in _phases)
                    if (p.AllowShutdown && !p.Coast)
                        _fixedBurnTime = false;

                if (_fixedBurnTime)
                {
                    if (_lanflag)
                        terminal = new FlightPathAngle4Energy(_fpaT, _attR, _incT, _lanT);
                    else
                        terminal = new FlightPathAngle3Energy(_fpaT, _attR, _incT);
                }
                else
                {
                    // the apsides are user-settable and only used (and so only validated) for non-fixed burntime rockets.
                    // a negative apR denotes a hyperbolic orbit, which requires sma = (peR + apR) / 2 < 0.
                    Check.PositiveFinite(_peR, "peR");
                    Check.Finite(_apR, "apR");
                    Check.True(_apR > 0 || _apR < -_peR, "hyperbolic target apR must be less than -peR");

                    if (_attachAltFlag)
                    {
                        (double vT, double gammaT) = Astro.FPATargetFromApsides(_peR, _apR, _attR, _mu);

                        if (_lanflag)
                            terminal = new FlightPathAngle5(gammaT, _attR, vT, _incT, _lanT);
                        else
                            terminal = new FlightPathAngle4(gammaT, _attR, vT, _incT);
                    }
                    else
                    {
                        // nearly circular targets insert at the periapsis, the Kepler terminals decide that (CircularTargets)
                        (double smaT, double eccT) = Astro.SmaEccFromApsides(_peR, _apR);

                        // Kepler5 is the only terminal with an argument of periapsis, and it fixes the LAN as well: there
                        // is none for a fixed argument of periapsis with a free LAN (such as a Molniya orbit)
                        Check.True(!_argpflag || _lanflag, "an argument of periapsis target needs a LAN target too");

                        if (_argpflag)
                            terminal = new Kepler5(smaT, eccT, _incT, _lanT, _argpT);
                        else if (_lanflag)
                            terminal = new Kepler4(smaT, eccT, _incT, _lanT);
                        else
                            terminal = new Kepler3(smaT, eccT, _incT);
                    }
                }

                bool zeroLift = _padStart && ZeroLift(_zeroLift, _rho0CdAref, _h0);

                // the gravity turn hands over to guidance at qGuidance, which has no default
                Check.True(!zeroLift || _qGuidance >= 0,
                    "qGuidance, the dynamic pressure guidance takes over from the zero-lift gravity turn at, must be given for a pad start with one");
                if (_padStart && !zeroLift && _qGuidance >= 0)
                    PrintDebug($"[MechJebLib.AscentBuilder] [WARNING] qGuidance {_qGuidance} is unused: the pad start has no zero-lift gravity turn");

                var problem = new Problem(_r0, _v0, _u0, m0, _t0, _mu, _rbody, _h0, _rho0CdAref, _w, terminal, _padStart, zeroLift, _rho0,
                    zeroLift ? _qGuidance : -1);

                var normalizedPhases = new PhaseCollection();

                normalizedPhases.AddRange(_phases.Select(phase => phase.Rescale(problem.Scale)));

                // on the ground the problem starts at the top of the vertical rise, from the first phase's rest
                if (_padStart)
                    problem = VerticalRise.Presolve(problem, normalizedPhases, _riseHeight / problem.Scale.LengthScale);

                normalizedPhases.FixLastShutdownStage();

                var ascent = new Ascent(problem, normalizedPhases, _flightPlan, _solution, _fixedBurnTime, _optimizerTimeout);

                return ascent;
            }

            // Each phase must come from its own FlightPlan stage, and in flight order.  The stages are listed from the top of
            // the rocket down and flown in reverse, so the indices strictly decrease, and a burn must come from a BURN stage
            // and a coast from one of the coast stages.
            private void CheckFlightPlanIndices()
            {
                if (_flightPlan == null)
                {
                    foreach (Phase phase in _phases)
                        Check.True(phase.FlightPlanIndex == -1, "flightPlanIndex given without a FlightPlan");
                    return;
                }

                int count = _flightPlan.Stages.Count;
                int last = count;

                foreach (Phase phase in _phases)
                {
                    int idx = phase.FlightPlanIndex;
                    Check.True(idx >= 0 && idx < count, "flightPlanIndex must be an index into the FlightPlan stages");
                    Check.True(idx < last, "flightPlanIndex must strictly decrease from phase to phase");
                    Check.True((_flightPlan.Stages[idx].StageType == StageType.BURN) == !phase.Coast,
                        "flightPlanIndex must point a burn at a BURN stage and a coast at a coast stage");
                    last = idx;
                }
            }


            public AscentBuilder SetTarget(double peR, double apR, double attR, double inclination, double lan, double argp,
                double fpa, bool attachAltFlag, bool lanflag, bool argpflag)
            {
                PrintDebug(
                    $"[MechJebLib.AscentBuilder] SetTarget({peR}, {apR}, {attR}, {inclination}, {lan}, {argp}, {fpa}, {(attachAltFlag ? "true" : "false")}, {(lanflag ? "true" : "false")}, {(argpflag ? "true" : "false")})");
                _peR = peR;
                _apR = apR;
                _attR = attR;
                _incT = inclination;
                _lanT = lan;
                _argpT = argp;
                _fpaT = fpa;
                _attachAltFlag = attachAltFlag;
                _lanflag = lanflag;
                _argpflag = argpflag;

                return this;
            }

            /// <summary>
            ///     Wall-clock limit on each optimizer run in milliseconds, or Timeout.Infinite.  A bootstrapping stage that times out
            ///     falls back to the previous stage's solution, so results depend on machine speed unless this is disabled.
            /// </summary>
            public AscentBuilder OptimizerTimeout(int milliseconds)
            {
                PrintDebug($"[MechJebLib.AscentBuilder] OptimizerTimeout({milliseconds})");

                Check.True(milliseconds > 0 || milliseconds == Timeout.Infinite, "optimizer timeout must be positive or Timeout.Infinite");

                _optimizerTimeout = milliseconds;
                return this;
            }

            /// <summary>
            ///     The rocket starts on the ground.  Guidance flies straight up at full throttle for rise meters, so the problem
            ///     is solved from the top of that rise (PSG.VerticalRise), with the rise kept in front of the Solution; a rise of
            ///     zero starts from the ground.  The first stage then flies the pitchover, a fixed ramp from straight up to one
            ///     kick (Ascent.SplitForPitchover), and with zeroLift the rest of that stage flies the zero-lift gravity turn.
            ///     A null zeroLift picks the gravity turn when the aerodynamic constants describe an atmosphere (ZeroLift); true
            ///     or false forces it.  The gravity turn flies until the dynamic pressure has fallen past max Q to qGuidance Pa,
            ///     through as many whole stages as that takes (Ascent.CarryGravityTurn), and guidance steers the rest of the
            ///     stage it falls in (Ascent.SplitForGuidance), or of the last stage that can steer to the target: qGuidance
            ///     must be given, zero or more, for the gravity turn, and is unused without it.  Without PadStart the problem is
            ///     solved from its initial state with every stage steered: no rise, no pitchover and no gravity turn.
            /// </summary>
            public AscentBuilder PadStart(double rise, bool? zeroLift = null, double qGuidance = -1)
            {
                PrintDebug($"[MechJebLib.AscentBuilder] PadStart({rise}, {(zeroLift == null ? "null" : zeroLift.Value ? "true" : "false")}, {qGuidance})");

                Check.NonNegativeFinite(rise, nameof(rise));
                Check.Finite(qGuidance, nameof(qGuidance));

                _padStart = true;
                _riseHeight = rise;
                _zeroLift = zeroLift;
                _qGuidance = qGuidance;
                return this;
            }

            /// <summary>
            ///     Whether a pad start flies the zero-lift gravity turn: zeroLift if it is given, otherwise when there is an
            ///     atmosphere (non-zero cd, aRef, rho0 and h0, as AscentProblem.HasAtmosphere).  Guidance takes over from it in
            ///     the last stage that can steer to the target at the latest, so a single stage flies it too.
            /// </summary>
            internal static bool ZeroLift(bool? zeroLift, double rho0CdAref, double h0) => zeroLift ?? (rho0CdAref > 0 && h0 > 0);

            public AscentBuilder OldSolution(Solution solution)
            {
                PrintDebug("[MechJebLib.AscentBuilder] OldSolution(<solution>)");

                _solution = solution;

                return this;
            }

            /// <summary>
            ///     The FlightPlan the phases are built from, see flightPlanIndex on AddStage/AddCoast.  The builder keeps a
            ///     deep copy made now, so the optimizer's worker thread and the Solution see the plan as it was when the
            ///     problem was built, and later changes to the caller's plan (ReconcileStages) don't reach them.
            /// </summary>
            public AscentBuilder FlightPlan(FlightPlan flightPlan)
            {
                PrintDebug("[MechJebLib.AscentBuilder] FlightPlan(<flightplan>)");

                _flightPlan = flightPlan.DeepCopy();

                return this;
            }
        }
    }
}
