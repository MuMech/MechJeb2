/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Text;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.TwoBody;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.PSG
{
    /// <summary>What the PSG ascent autopilot is doing (MechJebModulePSGAutopilot.State, kOS STATE).</summary>
    public enum PSGState
    {
        PRELAUNCH,       // the countdown, the solar panels and the wait for a Solution with the throttle off, then on the pad awaiting liftoff
        VERTICAL_ASCENT, // from liftoff, straight up with the roll free: the vertical rise of a Solution computed on the ground
        PITCHOVER,       // the Solution's pitchover, flown along its path by speed (PadPath), with no optimizer
        GRAVITY_TURN,    // the Solution's zero-lift gravity turn, flown along its path by speed to where guidance takes over
        BURNING,         // flying a burn of the Solution
        JETTISON,        // dropping a cut burn, before a fixed upper stack or after a COAST_AFTER coast: staged until its engines are gone
        COASTING,        // the Solution's coast
        TERMINAL,        // the end of a precise shutdown last stage: cut on the target's angular momentum
        TERMINAL_RCS,    // the RCS trim after the engines are cut
        FINISHED         // done, or disengaged
    }

    // what the transitions of a tick tell the rest of MechJeb
    [Flags]
    public enum AscentEvents
    {
        NONE = 0,

        // the coast started: PSGSimulation.CoastStarted, and the throttle off
        COAST_STARTED = 1,

        // the coast ended: PSGSimulation.CoastEnded and MarkCoastDone
        COAST_ENDED = 2,

        // terminal guidance started: PSGSimulation.TerminalStarted
        TERMINAL_STARTED = 4,

        // the ascent is over: PSGSimulation.GuidanceFinished, the throttle off, and the autopilot disengaged
        FINISHED = 8,

        // the vessel is past a coast the Solution skips, which has no start and no end: PSGSimulation.CoastSkipped
        COAST_SKIPPED = 16
    }

    // the screen messages about the RCS (PSGFeedback)
    [Flags]
    public enum AscentMessages { NONE = 0, RCS_COAST = 1, RCS_TRIM = 2, RCS_OFF = 4 }

    public enum AscentAttitude
    {
        // leave the attitude alone
        NONE,

        // the attitude controller lets go of the axes (on the pad)
        OFF,

        // straight up, rolled to Heading
        VERTICAL,

        // Pitch and Heading, AoA limited
        PITCH_HEADING,

        // the inertial Direction, AoA limited
        INERTIAL
    }

    public enum AscentThrottle
    {
        // leave the throttle alone
        NONE,

        // the guidance throttle, ThrottleValue
        GUIDED,

        // throttle off
        OFF,

        // throttle off and the RCS translating forward
        RCS_FORWARD
    }

    public enum AscentStaging
    {
        NONE,

        // stage with the staging controller's limit and delays (asked every tick while it is wanted)
        STAGE,

        // stage now
        IMMEDIATE
    }

    public enum AscentWarp
    {
        // leave the time warp alone
        NONE,

        // out of time warp
        REALTIME,

        // physics warp
        PHYSICS,

        // warp to WarpUT, on rails where KSP allows it
        TO_UT
    }

    /// <summary>
    ///     What the vessel and the rest of MechJeb look like to the ascent this tick.  Thrust and mass are in any units where
    ///     thrust / mass is an acceleration (kN and t in KSP).  Positions, velocities and the acceleration are in the Solution's
    ///     frame (WorldToV3Rotated).
    /// </summary>
    public struct AscentInputs
    {
        // the Solution's clock (MET), which stays at zero until liftoff
        public double Met;

        // the universal time, for the timers
        public double Time;

        // the length of a physics tick
        public double Dt;

        // the vessel's current KSP stage
        public int CurrentStage;

        // on the ground (the same test as PSGSimulation's, so guidance and the optimizer agree about the pad): PRELAUNCH lasts until
        // the vessel isn't, so the clamps hold it in PRELAUNCH too
        public bool Grounded;

        // off the pad and not landed
        public bool LiftedOff;

        public double Mass;

        // the engines' thrust available (with the engines out and the RCS group on, the RCS thrust along the vessel's axis)
        public double ThrustAvailable;

        // the engines' minimum throttle, for the guidance throttle
        public double MinThrottle;

        // the RCS thrust available forward
        public double RCSThrustUp;

        // at least 10 % of the RCS thrust pushes the vessel forward (the RCS group off counts too)
        public bool ForwardRCS;

        // the RCS action group is on
        public bool RCSGroup;

        public V3 R;
        public V3 V;
        public V3 A;

        // the stage stats, top-down (index 0 is the top of the rocket), and the time of their run
        public List<FuelStats> VacStats;
        public List<FuelStats> AtmoStats;
        public double          VacT;

        // the persistentIds of the vessel's parts
        public HashSet<uint> PartIds;

        // the countdown's prelaunch is done (its result from the last tick that drove it)
        public bool PrelaunchDone;

        // a launch countdown is running (it stages at T-0): on the pad the vessel waits in PRELAUNCH until it ends
        public bool CountdownActive;

        // the RCS settles the propellant before the engines light (the "Use RCS to ullage" switch)
        public bool RCSUllage;

        // the KSP stage the plan's spin-up is done in, -1 without one
        public int SpinupStage;

        // how long before the end of the coast the spin-up starts (see SpinWanted)
        public double SpinupLeadTime;

        // the vessel's dynamic pressure, in Pa
        public double DynamicPressure;

        // the closed loop threshold, in Pa: the dynamic pressure past max Q at which guidance takes over from the gravity turn
        // (the plan's Problem.QGuidance), 0 for none
        public double QGuidance;

        // the ascent warps by itself (the Auto-warp switch)
        public bool Autowarp;

        // the axis the attitude controller points, in the Solution's frame, and how fast it turns (the pitch and yaw rate, rad/s)
        public V3     Axis;
        public double TurnRate;

        // the radius of the top of the atmosphere, 0 without one
        public double AtmosphereRadius;

        // the engines are lit and still short of their minimum thrust
        public bool SpoolingUp;

        // the next KSP stage fires payload fairings and nothing else
        public bool NextStageFairing;

        // the optimizer has solved this coast from above the atmosphere, or has nothing left to solve
        public bool CoastSolved;
    }

    /// <summary>
    ///     What the ascent asks the vessel and the rest of MechJeb to do this tick.  The transitions' part is applied first, then
    ///     the tick's.
    /// </summary>
    public struct AscentCommand
    {
        // set by the transitions
        public AscentEvents   Events;
        public AscentMessages Messages;

        // turn the RCS action group on
        public bool RCSGroupOn;

        // set by the state's tick: drive the countdown's prelaunch, which sets the next tick's PrelaunchDone
        public bool DrivePrelaunch;

        // the solar panels and the antennas for the ascent
        public bool DriveAscentParts;

        // the autostage limit to request, -1 to leave it
        public int AutostageLimit;

        public AscentAttitude Attitude;

        // degrees: Heading for VERTICAL and PITCH_HEADING, Pitch for PITCH_HEADING
        public double Pitch;
        public double Heading;

        // INERTIAL, in the Solution's frame
        public V3 Direction;

        public AscentThrottle Throttle;
        public double         ThrottleValue;

        public AscentStaging Staging;

        // the time warp, and the UT to warp to with TO_UT
        public AscentWarp Warp;
        public double     WarpUT;

        // spin up, or hold the spin: asked each tick it is wanted (see SpinWanted)
        public bool Spinup;

        // with Spinup, past the coast: hold a spin at the rate, never start one under thrust
        public bool SpinupHoldOnly;

        public static AscentCommand None => new AscentCommand { AutostageLimit = -1 };
    }

    /// <summary>How a burn of the Solution ends: see the table in the AscentStateMachine doc.</summary>
    internal enum BurnEnd
    {
        COAST,     // the last burn flown before the coast: cut at the coast's start
        JETTISON,  // cut at its planned end with propellant left, before a fixed upper stack, and staged off
        DEPLETION, // burns out, into its residuals, and autostaging drops it
        TERMINAL,  // the last stage, with a precise shutdown: cut on the target's angular momentum
        BURNOUT    // the last stage, without one: burns until it is out
    }

    /// <summary>
    ///     The state machine of the PSG ascent autopilot (MechJebModulePSGAutopilot).
    ///     Flies the Solution the PSGSimulation manager gives it from the PSG Optimizer.
    ///     Only supports a single midflight coast phase (burn-coast-burn).
    ///     Supports unguided stages and fixed burntime stages.
    ///     Will attempt to precisely shutdown before a coast or before a fixed burntime stack.
    ///     If the last stage can be shutdown will enter TERMINAL guidance to precisely hit an energy objective.
    ///     Will use RCS in TERMINAL_RCS to more precisely hit that energy objective.
    ///     The autopilot gathers the inputs, calls Step once per physics tick, and applies the command.
    /// </summary>
    /// <remarks>
    ///     A Solution computed on the ground starts with its vertical rise (VERTICAL_ASCENT), its pitchover (PITCHOVER) and, in
    ///     an atmosphere, its zero-lift gravity turn (GRAVITY_TURN), through as many stages as it takes.  Those are flown with no
    ///     optimizer: the rise straight up to the plan's speed at its top, then the path (PadPath) at the vessel's speed, which keys
    ///     the plan's pitch, heading and throttle, until the speed the plan hands over to guidance at (BURNING), where the
    ///     optimizer starts again from where the vessel is.  The plan hands over where its dynamic pressure has fallen past max Q
    ///     to the closed loop threshold, by its model atmosphere: where the vessel's own does first, guidance takes over the
    ///     gravity turn there.  The stage the gravity turn hands over in goes on as its guided phase; a vessel short of the
    ///     plan's speed when that stage is gone hands over too.  In a vacuum guidance takes over at the pitchover's end.  A
    ///     Solution computed in flight has no path: guidance takes over at liftoff.
    ///

    ///     How each burn of the Solution ends is decided in one place, BurnEndOf:
    ///
    ///     BurnEnd    the burn                             it ends                               then
    ///     ---------  -----------------------------------  ------------------------------------  ------------------------------------
    ///     COAST      the last one flown before the        at the coast's start, however much    COASTING (CoastDue), which does with
    ///                coast                                it has left, or burned out in its     its KSP stage what the coast's kind
    ///                                                     own KSP stage                         says (below)
    ///     JETTISON   one the optimizer ends with          at its planned end                    JETTISON stages until its engines
    ///                propellant left, before a burn in                                          leave the vessel (JettisonDue,
    ///                a lower KSP stage (a fixed upper                                           UpdateJettison); engines that burn on
    ///                stack)                                                                     in the next burn aren't cut (BurnsOn)
    ///     DEPLETION  any other before the last stage      burns out, into its residuals (a     autostaging drops it, and the stage
    ///                                                     cut it can't make burns on too)       stats show it gone (ReconcileStages)
    ///     TERMINAL   the last stage, with a precise       TERMINAL from TERMINAL_GUIDANCE_TIME  FINISHED, through TERMINAL_RCS when
    ///                shutdown                             before its end, cut a tick ahead of   the RCS group is on
    ///                                                     the target's angular momentum
    ///     BURNOUT    the last stage, without one          burns out                             FINISHED: gone from the stage stats,
    ///                                                                                           or spent (TerminalSpentNow)
    ///
    ///     The coast's kind says what happens to the KSP stage of the burn before it:
    ///
    ///     COAST_BEFORE, COAST_DEDICATED  COASTING stages it off into the coast's KSP stage (TickCoasting)
    ///     COAST_DURING                   the coast is in it, and its engines light again after the coast
    ///     COAST_AFTER                    the coast carries it, and JETTISON drops it as the coast ends (CarriedBurn)
    ///
    ///     Any burn can run dry before its end, which the stage stats show (ReconcileStages): guidance moves on to the next
    ///     one, or into the coast if it was the burn before it.  Burns before a coast only end at it from the last burn flown
    ///     before it, and only in its own KSP stage (OnStageOf).  The last stage can run dry short of the target, burning or
    ///     in terminal guidance (TerminalSpentNow).  The cuts on the clock are made on the tick nearest their time (Reached),
    ///     out of time warp (CutNear).
    ///
    ///     With Auto-warp (UpdateWarp) the gravity turn and the burns are flown in physics warp, but for WARP_MARGIN seconds
    ///     around everything that needs short ticks: the end of a burn, a staging (a fairing's isn't one), an ignition, the
    ///     coast's start and guidance taking over.  A coast is flown in legs (UpdateCoast), through any number of ways in and out
    ///     of the atmosphere: at zero angle of attack in physics warp in it, and above it on rails, already pointed the way the
    ///     leg ends, which is into the wind where it enters the atmosphere, and otherwise as the next burn lights.
    ///
    ///     Guidance never flies a phase the Solution skips (Solution.Skip): one the optimizer shrank to nothing, or a pruned
    ///     stage after the last stage.  A coast it skips is no coast (Solution.CoastIndex), and the burns around it end as
    ///     though it weren't there (Solution.NextPhase): a coast-during shrunk to nothing, with the burn before it, is the one
    ///     burn after it.  A later Solution may still fly the coast, until the burns before it are gone (PassSkippedCoast).
    /// </remarks>
    public class AscentStateMachine
    {
        // terminal guidance starts this many seconds before the end of the last stage
        private const double TERMINAL_GUIDANCE_TIME = 10;

        // the steering holds still this many seconds before the end of a phase, through the staging or the burnout
        // (residuals may make it less)
        private const double STEERING_LOCK_TIME = 2;

        // a stage with less delta-v than this in m/s left has burned out
        private const double BURNED_OUT_DELTAV = 1;

        // the seconds out of time warp on either side of what needs short ticks (UpdateWarp)
        private const double WARP_MARGIN = 5;

        // The warp on rails starts once the vessel points within ALIGNED of where it should and turns slower than SETTLED_RATE,
        // which is as it will stay, and a coast's warp stops to point it again past MISALIGNED: the node executor's tolerances.
        private const double ALIGNED      = Math.PI / 180;
        private const double MISALIGNED   = 10 * Math.PI / 180;
        private const double SETTLED_RATE = 0.001;

        // the coast's ullage goes on for this many seconds over what the stage stats say it takes (UllageLead): the thrusters coming
        // up, and a staging between the end of the coast and the ignition
        private const double ULLAGE_MARGIN = 1;

        // the warp on rails waits this many seconds for the optimizer to solve the coast (AscentInputs.CoastSolved)
        private const double COAST_SOLVE_TIME = 30;

        // a last stage that hasn't lit this many seconds after the vessel staged into it, past its end, failed to ignite
        // (TerminalSpentNow): until then it may be waiting for its propellant to settle
        private const double IGNITION_TIMEOUT = 10;

        // the dynamic pressure is past max Q once it has fallen this fraction below the highest since the vessel left the ground
        // (UpdateMaxQ): a tick's noise as it climbs under the closed loop threshold, at the gravity turn's start, isn't max Q
        private const double MAX_Q_MARGIN = 0.01;

        // what guidance commands, for the UI and kOS
        public double Pitch           { get; private set; }
        public double Heading         { get; private set; }
        public double Tgo             { get; private set; }
        public double Vgo             { get; private set; }
        public double CurrentPhaseTgo { get; private set; }

        // along the path, how much faster the vessel has to go for guidance to take over (m/s), 0 off it
        public double SpeedToHandover { get; private set; }

        // the vessel's dynamic pressure has fallen past its max Q since it left the ground (UpdateMaxQ)
        public bool PastMaxQ { get; private set; }

        // the highest dynamic pressure since the vessel left the ground, in Pa
        private double _qMax;

        // The autopilot owns this and can change the FlightPlan to reconcile stages.
        public Solution? Solution { get; private set; }

        // the path a Solution computed on the ground plans to the handover to guidance, null without one
        private PadPath? _path;

        /// <summary>
        ///     Where the vessel was on its last tick on the ground, in the Solution's frame, or zero if it hasn't been seen
        ///     there: the launch site a Solution computed on the ground is held at from liftoff on (MaybeRotateLaunchSite), which
        ///     the optimizer's warm start is turned to as well.
        /// </summary>
        public V3 LaunchSite { get; private set; }

        private PSGState _state = PSGState.PRELAUNCH;

        public PSGState State => _state;

        /// <summary>
        ///     kOS GUIDANCESTATUS: State in the status names of the guidance controller this autopilot replaced, which launch scripts
        ///     wait on.  ENABLED until there is a Solution and INITIALIZED while the launch holds with one (PRELAUNCH, through the
        ///     countdown), then BURNING from its release on the pad (the ignition) on, through the vertical ascent, the pitchover
        ///     and the gravity turn.  JETTISON was TERMINAL_STAGING.
        /// </summary>
        public string GuidanceStatus
        {
            get
            {
                switch (_state)
                {
                    case PSGState.PRELAUNCH:    return Solution == null ? "ENABLED" : LaunchHeld() ? "INITIALIZED" : "BURNING";
                    case PSGState.BURNING:      return "BURNING";
                    case PSGState.JETTISON:     return "TERMINAL_STAGING";
                    case PSGState.COASTING:     return "COASTING";
                    case PSGState.TERMINAL:     return "TERMINAL";
                    case PSGState.TERMINAL_RCS: return "TERMINAL_RCS";
                    case PSGState.FINISHED:     return "FINISHED";
                    default:                    return "BURNING"; // the vertical ascent and the path have a Solution
                }
            }
        }

        public bool IsCoasting => _state == PSGState.COASTING;

        public bool IsTerminal => _state == PSGState.TERMINAL || _state == PSGState.TERMINAL_RCS;

        public bool IsFinished => _state == PSGState.FINISHED;

        // flying the Solution's guidance, after its path
        public bool IsGuided => _state == PSGState.BURNING || _state == PSGState.JETTISON || IsCoasting || IsTerminal;

        /// <summary>
        ///     Whether SetSolution takes a Solution now: in PRELAUNCH (on the pad until liftoff, or waiting for one), in a burn or in
        ///     the coast.  A Solution that arrives in any other state is late: the vertical ascent, the pitchover and the gravity
        ///     turn fly the pad Solution's path to guidance with no optimizer (a Solution computed in flight has no path), a
        ///     jettison drops the burn its Solution cut (one that ends that burn later would take it back to BURNING and throttle
        ///     the cut engines up again), and terminal guidance flies to the end of the Solution it started with.  PSGSimulation
        ///     starts no solve in them.
        /// </summary>
        public bool TakesSolution => _state == PSGState.PRELAUNCH || _state == PSGState.BURNING || IsCoasting;

        /// <summary>Set when the coast starts, and kept after it: the Solution's burns before the coast are behind the vessel.</summary>
        public bool HasCoasted { get; private set; }

        /// <summary>The UT the coast started.</summary>
        public double CoastStartTime { get; private set; }

        // this tick's inputs, and the command being built
        private AscentInputs  _in;
        private AscentCommand _cmd = AscentCommand.None;

        // the flight plan indices of the stages guidance cut and saw jettisoned (their engines gone from the vessel), which the
        // stage stats may not show gone yet; the indices are those of every Solution, since the stage list is frozen in flight
        private readonly HashSet<int> _handedOff = new HashSet<int>();

        // the persistentIds of the engine parts a jettison has to see leave the vessel (JettisonEnginesAttached)
        private readonly HashSet<uint> _jettisonParts = new HashSet<uint>();

        // the KSP stage JETTISON last saw, to tell a stage it fired
        private int _jettisonStage;

        // the stage stats the Solution's flight plan was last reconciled with (NaN to reconcile again)
        private double _reconciledVacT = double.NaN;

        // the last stage has had no thrust to give since then (NaN while it has), and _terminalSpent once that has lasted a second
        private double _spentSince = double.NaN;
        private bool   _terminalSpent;

        // the vessel's KSP stage, the UT it staged into it, and whether it has had thrust since (UpdateLit)
        private int    _litStage = int.MinValue;
        private double _stagedAt;
        private bool   _lit;

        /// <summary>The ascent has the game in a time warp it asked for.</summary>
        public bool Warping { get; private set; }

        // the UT of the last thing the vessel has to settle after (UpdateSettled), the KSP stage it was in last tick, and whether
        // the one after that was a fairing's
        private double _unsettledAt;
        private int    _settledStage = int.MinValue;
        private bool   _fairingNext;

        // what the coast is flown through now (UpdateCoast)
        private enum CoastLeg
        {
            NONE,
            AIR,    // in the atmosphere
            ENTRY,  // above it, on the way into it
            VACUUM, // above it until the burn
            BURN    // WARP_MARGIN before the ullage or the spin-up, to the burn
        }

        // the coast's leg, the UT it started, the MET to warp to, and whether the vessel has settled the way the leg points it
        private CoastLeg _leg;
        private double   _legStart;
        private double   _legEnd;
        private bool     _aligned;

        // how long before the end of the coast the RCS starts to settle the propellant, 0 for no ullage (UpdateCoast)
        private double _ullageLead;

        /// <summary>In the coast, pointed as the next burn lights, rather than into the wind.</summary>
        public bool CoastPointsAtBurn => IsCoasting && (_leg == CoastLeg.VACUUM || _leg == CoastLeg.BURN);

        /// <summary>
        ///     Engages the ascent: the guidance reset (ResetGuidance) and PRELAUNCH.
        /// </summary>
        public void Start()
        {
            ResetGuidance();
            LaunchSite = V3.zero;
            _qMax = 0;
            PastMaxQ = false;
            Warping = false;
            _settledStage = int.MinValue;
            _cmd = AscentCommand.None;
            TransitionTo(PSGState.PRELAUNCH);
        }

        /// <summary>
        ///     The state of an enabled autopilot with nothing to fly yet, in the state it is in.  UpdateDisplayVariables doesn't run
        ///     without a Solution, so the values it publishes have to be cleared here or the UI and kOS would keep showing the old ones.
        /// </summary>
        public void ResetGuidance()
        {
            Solution = null;
            HasCoasted = false;
            _handedOff.Clear();
            _reconciledVacT = double.NaN;
            _spentSince = double.NaN;
            _terminalSpent = false;
            Tgo = Vgo = CurrentPhaseTgo = SpeedToHandover = 0;
            _path = null;
            Pitch = Heading = 0;
            _inertial = V3.zero;
        }

        /// <summary>The autopilot was disengaged: no Solution, FINISHED (no transition).</summary>
        public void Disengage()
        {
            Solution = null;
            Warping = false;
            _state = PSGState.FINISHED;
        }

        /// <summary>Ends the ascent at once (FINISHED, with its transition), with this tick's command.</summary>
        public AscentCommand Finish()
        {
            _cmd = AscentCommand.None;
            TransitionTo(PSGState.FINISHED);
            return _cmd;
        }

        /// <summary>
        ///     Takes a DeNormalized() Solution to fly (guidance flies in SI units and MET seconds).  False if it was ignored, outside
        ///     PRELAUNCH, BURNING and COASTING (TakesSolution).
        /// </summary>
        public bool SetSolution(Solution solution)
        {
            Check.False(solution.Normalized, "guidance needs a DeNormalized() Solution");

            if (!TakesSolution)
                return false;

            // PSGSimulation cancels the solve in progress when the coast starts and when it ends (CoastStarted, CoastEnded), so a
            // solution that arrives during the coast starts with it, and one that arrives after it has no coast
            CheckDebug.True(!IsCoasting || solution.CoastPhase(0));
            CheckDebug.True(!HasCoasted || IsCoasting || solution.CoastIndex() < 0);

            Solution = solution;
            _path = PadPath.From(solution);

            // A Solution computed on the ground that arrives as the vessel leaves the ground (it was solved from where the launch
            // site was when its solve started) is turned to the launch site the vessel lifted off from: no tick on the ground
            // will turn it.  On the ground the next tick turns it again.
            if (LaunchSite != V3.zero)
                solution.RotateToLaunchSite(LaunchSite);

            // its flight plan is as old as its solve: reconcile it with the stage stats now
            _reconciledVacT = double.NaN;

            return true;
        }

        /// <summary>One physics tick: where the vessel is in the Solution, the state, and what to do.</summary>
        public AscentCommand Step(in AscentInputs inputs)
        {
            _in = inputs;
            _cmd = AscentCommand.None;

            ReconcileStages();

            UpdateSpent();

            UpdateJettison();

            PassSkippedCoast();

            MaybeRotateLaunchSite();

            UpdateMaxQ();

            UpdateState();

            UpdateSteering();

            UpdateDisplayVariables();

            TickState();

            return _cmd;
        }

        /*
         * The state machine
         */

        private PSGState DetermineState(PSGState desired)
        {
            if (desired == PSGState.FINISHED)
                return desired;

            // Nothing flies without a Solution.  The vessel waits in PRELAUNCH until the launch is released (LaunchHeld), then until
            // it leaves the ground: without a countdown the player stages, and the clamps hold it until they let go.  The vertical
            // ascent starts as the optimizer stops solving from the pad (the same Grounded).  A countdown started on the pad drops
            // the Solution (PSGSimulation.FlushSolution), which holds the launch again, and a climb that lost its Solution waits too.
            if (desired == PSGState.PRELAUNCH && !LaunchHeld() && !_in.Grounded)
                desired = PSGState.VERTICAL_ASCENT;
            else if (OffThePadBeforeGuidance(desired) && Solution == null)
                desired = PSGState.PRELAUNCH;

            // The path is flown by speed (PadPath): the vertical rise ends at the plan's speed at its top (VerticalRise), where
            // the pitchover's ramp starts, so a vessel behind the plan stays straight up until it has caught up; then the
            // pitchover to its end, and the gravity turn, if there is one, to the speed guidance takes over at, or to the closed
            // loop threshold past max Q if the vessel's dynamic pressure falls to it first (QHandoverDue).  With no path (a
            // Solution computed in flight, which has no rise either) guidance takes over at liftoff.
            if (desired == PSGState.VERTICAL_ASCENT && _in.LiftedOff && (_path == null || PathSpeed() >= _path.PitchoverSpeed))
                desired = _path != null ? PSGState.PITCHOVER : PSGState.BURNING;
            if (desired == PSGState.PITCHOVER)
            {
                if (_path == null || HandoverDue())
                    desired = PSGState.BURNING;
                else if (PathReached(_path.PitchoverEnd))
                    desired = PSGState.GRAVITY_TURN;
            }

            if (desired == PSGState.GRAVITY_TURN && (_path == null || HandoverDue() || QHandoverDue()))
                desired = PSGState.BURNING;

            // the rest flies the Solution
            if (Solution == null || desired == PSGState.PRELAUNCH)
                return desired;

            // the coast can come before guidance has taken over
            if ((OffThePadBeforeGuidance(desired) || desired == PSGState.BURNING) && CoastDue())
                desired = PSGState.COASTING;

            // a coast lasts a tick at least, so that it is started and ended (a zero-length coast is a cut at its start)
            if (desired == PSGState.COASTING && _state == PSGState.COASTING && CoastOver())
                desired = PSGState.BURNING;

            // JETTISON drops a burn cut before a fixed upper stack from BURNING only (one that ends before guidance takes over is
            // dropped once it has), and the burn a COAST_AFTER coast carried as the coast ends, before the next
            // burn throttles up and relights it
            if (desired == PSGState.BURNING && (_state == PSGState.BURNING || _state == PSGState.COASTING) && JettisonIndex() >= 0)
                desired = PSGState.JETTISON;

            // its engines are gone (UpdateJettison has marked it done)
            if (desired == PSGState.JETTISON && JettisonIndex() < 0)
                desired = PSGState.BURNING;

            if (desired == PSGState.BURNING)
            {
                int p = CurrentPhase(false);
                if (p < 0)
                    desired = PSGState.FINISHED; // nothing left to burn
                else if (TerminalDue(p))
                    desired = PSGState.TERMINAL;
                else if (p == Solution.TerminalIndex() && _terminalSpent)
                    desired = PSGState.FINISHED; // the last stage burned out
            }

            if (desired == PSGState.TERMINAL)
            {
                bool rcs = WillDoRCS();
                // run dry, or the last stage is gone from the stage stats (burned out short of the target)
                if (_terminalSpent || CurrentPhase(false) < 0)
                    desired = PSGState.FINISHED;
                // stopping one tick short is more accurate for rockets without RCS, but sometimes we overshoot with only one tick
                else if (TerminalConditionsMet(rcs ? 2 : 1))
                    desired = rcs ? PSGState.TERMINAL_RCS : PSGState.FINISHED;
            }
            else if (desired == PSGState.TERMINAL_RCS)
            {
                if (!_in.RCSGroup || _terminalSpent || TerminalConditionsMet(1))
                    desired = PSGState.FINISHED;
            }

            return desired;
        }

        private void UpdateState()
        {
            PSGState desired = DetermineState(_state);
            if (desired != _state)
                TransitionTo(desired);
        }

        private void TransitionTo(PSGState next)
        {
            PSGState previous = _state;

            if (previous != next)
                Print($"[AscentStateMachine] {previous} -> {next} at MET {_in.Met:F2}");

            switch (previous)
            {
                case PSGState.COASTING:
                    if (next != PSGState.COASTING) OnExitCoasting();
                    break;
            }

            _state = next;

            // a solve in progress would move the target that terminal guidance flies to: once, as terminal guidance starts (in
            // TERMINAL, or TERMINAL_RCS when a cascade from BURNING skips TERMINAL)
            if (IsTerminal && !(previous == PSGState.TERMINAL || previous == PSGState.TERMINAL_RCS))
                _cmd.Events |= AscentEvents.TERMINAL_STARTED;

            // the vessel settles into each of these before it is warped (UpdateWarp): the end of the pitchover, guidance taking
            // over, a relight, a jettison and the start of the coast
            if (next == PSGState.GRAVITY_TURN || next == PSGState.BURNING || next == PSGState.COASTING)
                _unsettledAt = _in.Time;

            switch (next)
            {
                case PSGState.PRELAUNCH:       OnEnterPrelaunch(); break;
                case PSGState.VERTICAL_ASCENT: OnEnterVerticalAscent(); break;
                case PSGState.PITCHOVER:       break;
                case PSGState.GRAVITY_TURN:    break;
                case PSGState.BURNING:         OnEnterBurning(previous); break;
                case PSGState.JETTISON:        OnEnterJettison(); break;
                case PSGState.COASTING:        OnEnterCoasting(); break;
                case PSGState.TERMINAL:        OnEnterTerminal(); break;
                case PSGState.TERMINAL_RCS:    OnEnterTerminalRCS(); break;
                case PSGState.FINISHED:        OnEnterFinished(); break;
            }
        }

        private void TickState()
        {
            // from the launch's release on the pad on: autostaging lets the clamps go
            if (_state != PSGState.FINISHED && !(_state == PSGState.PRELAUNCH && LaunchHeld()))
            {
                _cmd.DriveAscentParts = true;
                UpdateAutostageLimit();
            }

            switch (_state)
            {
                case PSGState.PRELAUNCH:       TickPrelaunch(); break;
                case PSGState.VERTICAL_ASCENT: TickVerticalAscent(); break;
                case PSGState.PITCHOVER:       FlyPath(); break;
                case PSGState.GRAVITY_TURN:    FlyPath(); break;
                case PSGState.BURNING:         TickBurning(); break;
                case PSGState.JETTISON:        TickJettison(); break;
                case PSGState.COASTING:        TickCoasting(); break;
                case PSGState.TERMINAL:        TickTerminal(); break;
                case PSGState.TERMINAL_RCS:    TickTerminalRCS(); break;
                case PSGState.FINISHED:        TickFinished(); break;
            }

            _cmd.Spinup         = SpinWanted();
            _cmd.SpinupHoldOnly = _cmd.Spinup && !IsCoasting;

            UpdateWarp();
        }

        // The plan's spin-up rides on its coast: in its last SpinupLeadTime seconds in the coast's KSP stage the vessel, which
        // already points at the burn after it (UpdateCoast), as the spin-up needs a still target and a spinning vessel keeps its
        // attitude, spins up.  The spin is held through the unguided burns after the coast (SpinupHoldOnly: one not at the rate by then is
        // dropped, not spun up under thrust); a guided burn, or the end of the ascent, ends it.
        private bool SpinWanted()
        {
            if (_in.SpinupStage < 0 || Solution == null)
                return false;

            if (IsCoasting)
                return SpinupLead(CurrentPhase(true));

            if (!HasCoasted || !(_state == PSGState.BURNING || _state == PSGState.JETTISON))
                return false;

            int p = CurrentPhase(false);
            return p >= 0 && Solution.Phases[p].Unguided;
        }

        // coast phase p is in its last SpinupLeadTime seconds, in the KSP stage of the plan's spin-up
        private bool SpinupLead(int p) =>
            IsCoasting && p >= 0 && _in.SpinupStage >= 0 && _in.CurrentStage == _in.SpinupStage && Solution!.Tgo(_in.Met, p) <= _in.SpinupLeadTime;

        // the autopilot keeps PrelaunchDone, which it clears as it engages and when the Solution is dropped on the pad
        private void OnEnterPrelaunch() { }

        // The countdown's prelaunch runs until it is done, then the vessel waits (LaunchHeld) with the throttle off and the axes
        // let go, as the prelaunch has them, on the pad or off it (engaged in flight, or staged by hand before the first Solution).
        // Released on the pad, it flies the vertical ascent's throttle and attitude until it leaves the ground, so the staging (the
        // player's, or the countdown's at T-0) lights the engines at that throttle, and autostaging lets the clamps go once it is up.
        private void TickPrelaunch()
        {
            _cmd.DrivePrelaunch = !_in.PrelaunchDone;

            if (!LaunchHeld())
            {
                FlyVertical();
                return;
            }

            _cmd.Throttle = AscentThrottle.OFF;
            _cmd.Attitude = AscentAttitude.OFF;
        }

        // The launch holds, with the throttle off, until the countdown's prelaunch is done and there is a Solution to fly, and on
        // the pad until the countdown, which stages at T-0, is over.
        private bool LaunchHeld() => !_in.PrelaunchDone || Solution == null || (_in.Grounded && _in.CountdownActive);

        private void OnEnterVerticalAscent() { }

        private void TickVerticalAscent() => FlyVertical();

        // Straight up, from the launch's release on the pad to the top of the vertical rise, at the heading the pitchover's
        // thrust leaves straight up in (Solution.PitchoverHeading: its first instant is straight up, with no heading of its
        // own), or at guidance's without a path.  The roll is left free (MechJebModulePSGAutopilot), so the heading only names
        // where it is going.
        private void FlyVertical()
        {
            _cmd.Attitude = AscentAttitude.VERTICAL;
            _cmd.Heading = _path != null ? Rad2Deg(_path.PitchoverHeading) : Heading;

            // a solution with the vertical rise in front of it planned the rise at full throttle (VerticalRise)
            if (Solution is { HasRise: true })
            {
                _cmd.Throttle = AscentThrottle.GUIDED;
                _cmd.ThrottleValue = 1.0;
                return;
            }

            // without the rise the pitchover starts from the ground, at its throttle
            if (_path != null)
            {
                _cmd.Throttle = AscentThrottle.GUIDED;
                _cmd.ThrottleValue = PathCommand().throttle;
                return;
            }

            ThrottleGuided();
        }

        // The path's pitch, heading and throttle at the vessel's speed (PadPath), AoA limited like any PITCH_HEADING.
        private void FlyPath()
        {
            if (_path == null)
                return;

            (double pitch, double heading, double throttle) = PathCommand();

            _cmd.Attitude = AscentAttitude.PITCH_HEADING;
            _cmd.Pitch = pitch;
            _cmd.Heading = heading;
            _cmd.Throttle = AscentThrottle.GUIDED;
            _cmd.ThrottleValue = throttle;
        }

        // the vessel's speed along the path (PadPath.Speed)
        private double PathSpeed() => _path!.Speed(_in.R, _in.V);

        // the path's pitch and heading in degrees, and its throttle, at the vessel's speed
        private (double pitch, double heading, double throttle) PathCommand()
        {
            (double pitch, double heading, double throttle) = _path!.At(PathSpeed(), _in.MinThrottle);
            return (Rad2Deg(pitch), Rad2Deg(heading), throttle);
        }

        // the vessel's speed has reached the plan's at MET t of the path
        private bool PathReached(double t) => _path!.TimeAt(PathSpeed()) >= t;

        // Guidance takes over the path at the plan's speed there, or once the stage it takes over in is gone (staged off, or
        // burned out) with the vessel short of that speed: past the path, there is no more of it to fly.
        private bool HandoverDue()
        {
            if (PathReached(_path!.HandoverTime))
                return true;

            int handover = _path.HandoverPhase;
            return PhaseDone(handover) || _in.CurrentStage < StageOf(handover);
        }

        // The plan hands the gravity turn over where its dynamic pressure has fallen past max Q to the closed loop threshold
        // (AscentProblem.HandoverConstraints), by its model atmosphere, an exponential fitted low down (PSGSimulation), which
        // can be far from the real one there.  Where the vessel's own falls to the threshold before the plan's speed, guidance
        // takes over: the gravity turn is never flown open loop past it.  The pitchover is always flown to its end.
        private bool QHandoverDue() => _in.QGuidance > 0 && _in.DynamicPressure <= _in.QGuidance && PastMaxQ;

        // the highest dynamic pressure since the vessel left the ground, and whether it has fallen past it (MAX_Q_MARGIN)
        private void UpdateMaxQ()
        {
            if (_in.Grounded)
                _qMax = 0;

            _qMax = Math.Max(_qMax, _in.DynamicPressure);
            PastMaxQ = _in.DynamicPressure < (1 - MAX_Q_MARGIN) * _qMax;
        }

        // the vertical ascent, the pitchover and the gravity turn: off the pad, before guidance
        private static bool OffThePadBeforeGuidance(PSGState state) =>
            state == PSGState.VERTICAL_ASCENT || state == PSGState.PITCHOVER || state == PSGState.GRAVITY_TURN;

        private void OnEnterBurning(PSGState previous)
        {
            // from the path (in one tick from the pad, if the vessel is already past it)
            if (_path == null || !(OffThePadBeforeGuidance(previous) || previous == PSGState.PRELAUNCH))
                return;

            string why = QHandoverDue() ? "the dynamic pressure past max Q at the closed loop threshold"
                : PathReached(_path.HandoverTime) ? "the plan's speed" : "the stage gone";
            Print($"[AscentStateMachine] guidance takes over the path at {why}: {PathSpeed():F1} m/s " +
                $"(the plan's {_path.HandoverSpeed:F1}), MET {_in.Met:F2} (the plan's {_path.HandoverTime:F2}), " +
                $"Q {_in.DynamicPressure:F0} Pa (max {_qMax:F0}, threshold {_in.QGuidance:F0}), in KSP stage {_in.CurrentStage}");
        }

        private void TickBurning()
        {
            SteerGuided();
            ThrottleGuided();
        }

        /// <summary>The KSP stage of the burn JETTISON drops, for the log and the status.</summary>
        public int JettisonStage()
        {
            int index = JettisonIndex();
            return index >= 0 ? Solution!.FlightPlan!.Stages[index].KSPStage : -1;
        }

        private void OnEnterJettison()
        {
            _jettisonStage = _in.CurrentStage;
            Print($"[AscentStateMachine] jettisoning the burn of KSP stage {JettisonStage()} from KSP stage {_in.CurrentStage}");
        }

        // Stages until the cut burn's engines are gone (UpdateJettison ends it): a fairing or an escape tower staged between the
        // burn and its decoupler is staged off too.  Autostaging won't drop an engine with propellant left.
        private void TickJettison()
        {
            // locked past the end of a burn cut before a fixed upper stack, and the next burn's after a COAST_AFTER coast
            SteerGuided();

            if (Solution == null)
            {
                _cmd.Throttle = AscentThrottle.OFF;
                return;
            }

            // The throttle is off, so the cut engines don't burn on until they are gone.  Engines of the burn that burn on in the
            // next one (a sustainer the boosters burn with) fly at the next burn's throttle instead: a cut would shut them down,
            // and a RealFuels engine might not light again.
            int index = JettisonIndex();
            if (index >= 0 && BurnsOn(index))
                ThrottleGuided(NextBurn());
            else
                _cmd.Throttle = AscentThrottle.OFF;

            // one stage at a time: a stage fired last tick gets this one for its parts to leave the vessel
            if (_in.CurrentStage != _jettisonStage)
            {
                _jettisonStage = _in.CurrentStage;
                return;
            }

            // never at or past the stage autostaging stops at (UpdateJettison gives up there): that would be the payload
            if (_in.CurrentStage <= AutostageFloor())
                return;

            // KSP refuses a stage during its staging cooldown, so this goes on until it is staged
            _cmd.Staging = AscentStaging.IMMEDIATE;
        }

        private void OnEnterCoasting()
        {
            // a solve started before the coast plans the burn before it, so it must never arrive now (and the throttle off)
            _cmd.Events |= AscentEvents.COAST_STARTED;

            CoastStartTime = _in.Time;
            HasCoasted = true;
            _leg = CoastLeg.NONE;
            _ullageLead = 0;

            // force RCS on at the state transition
            if (!_in.RCSGroup)
            {
                _cmd.RCSGroupOn = true;
                _cmd.Messages |= AscentMessages.RCS_COAST;
            }
        }

        private void TickCoasting()
        {
            SteerGuided();

            _cmd.Throttle = AscentThrottle.OFF;

            if (Solution == null)
                return;

            int coast = CurrentPhase(true);
            if (coast < 0)
                return;

            // The coast starts in its KSP stage: the burn before a coast before the next burn (or a dedicated one) is staged off,
            // which autostaging won't do while it still has propellant (residuals, or a booster cut at the coast's start).  A
            // fairing or an escape tower jettisoned in the coast takes the vessel past that stage, which doesn't end the coast.
            // (A burn cut before a fixed upper stack has no such stage to stage to, and a COAST_AFTER coast is in the stage of
            // the burn it carries: JETTISON drops those.)
            if (_in.CurrentStage > StageOf(coast))
                _cmd.Staging = AscentStaging.STAGE;

            if (Solution.Tgo(_in.Met, coast) < _ullageLead)
                _cmd.Throttle = AscentThrottle.RCS_FORWARD;
        }

        private void OnExitCoasting()
        {
            // a solve started during the coast still has it ahead, which would start it again
            _cmd.Events |= AscentEvents.COAST_ENDED;
        }

        private void OnEnterTerminal()
        {
            if (_in.ForwardRCS && !_in.RCSGroup)
                _cmd.Messages |= AscentMessages.RCS_OFF;
        }

        private void TickTerminal()
        {
            SteerGuided();
            ThrottleGuided();
        }

        // only with the RCS group on (WillDoRCS)
        private void OnEnterTerminalRCS()
        {
            Print("[AscentStateMachine] transition to RCS terminal guidance.");
            _cmd.Messages |= AscentMessages.RCS_TRIM;
        }

        private void TickTerminalRCS()
        {
            SteerGuided();
            _cmd.Throttle = AscentThrottle.RCS_FORWARD;
        }

        private void OnEnterFinished()
        {
            if (Solution != null)
            {
                Print($"[AscentStateMachine] finished {Solution.Tgo(_in.Met):F1} s from the end of the Solution.");
                // the stages guidance found left to fly: one done early points at the stage stats
                Print($"[AscentStateMachine] {Solution.FlightPlan}");
            }

            // a cascade from BURNING through TERMINAL skips TERMINAL_STARTED, and a solve in progress is of no use now; the throttle
            // off, and no user is left to keep the autopilot engaged
            _cmd.Events |= AscentEvents.FINISHED;
        }

        private void TickFinished() { }

        /*
         * Where the vessel is in the Solution
         */

        // Reconciles the Solution's flight plan with the stage stats, when they are new.  A stage it can't match on the engines it
        // burns is gone, and with it every stage below it (FlightPlan.ReconcileStages).  A stage with propellant left for under
        // BURNED_OUT_DELTAV has burned out: unlike the simulation, which stops planning a stage with less than MinDeltaV left,
        // guidance flies a stage until it is out.  Stale stats (right after staging) only ever show a stage as still there.
        private void ReconcileStages()
        {
            FlightPlan? plan = Solution?.FlightPlan;
            if (plan == null)
                return;

            List<FuelStats> vacStats = _in.VacStats;

            // a failed stage stats run publishes no rows, which would make every stage look gone
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (vacStats.Count == 0 || _in.VacT == _reconciledVacT)
                return;

            _reconciledVacT = _in.VacT;

            int done = DoneStages(plan);
            plan.ReconcileStages(vacStats, _in.AtmoStats, BURNED_OUT_DELTAV);

            // a stage done is what moves guidance on, so say what it was matched against: a stage gone from the stage stats
            // ahead of its time (one that vanishes from them, or burns out early) shows up here
            if (DoneStages(plan) != done)
                LogReconcile(plan, vacStats);
        }

        private static int DoneStages(FlightPlan plan)
        {
            int n = 0;
            foreach (FlightPlanStage stage in plan.Stages)
                if (stage.Done)
                    n++;
            return n;
        }

        private void LogReconcile(FlightPlan plan, List<FuelStats> vacStats)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[AscentStateMachine] stage done at MET {_in.Met:F2} in KSP stage {_in.CurrentStage}");
            for (int i = 0; i < plan.Stages.Count; i++)
                sb.AppendLine($"  plan {i}: {plan.Stages[i]} engines: {Signatures(plan.Stages[i].PlannedSignatures)}");
            for (int i = 0; i < vacStats.Count; i++)
            {
                FuelStats s = vacStats[i];
                sb.AppendLine($"  stats {i}: kspStage: {s.KSPStage} dV: {s.DeltaV:F1} dt: {s.DeltaTime:F1} thrust: {s.Thrust:F1} " +
                    $"mass: {s.StartMass:F3} -> {s.EndMass:F3} rcs: {s.RcsThrust:F2} engines: {Signatures(s.EngineSignatures)}");
            }

            Print(sb.ToString());
        }

        private static string Signatures(IReadOnlyList<EngineSignature> signatures)
        {
            var sb = new StringBuilder("[");
            for (int i = 0; i < signatures.Count; i++)
                sb.Append(i > 0 ? " " : "").Append(signatures[i].PartPersistentID).Append(':').Append(signatures[i].ModuleIndex);
            return sb.Append(']').ToString();
        }

        // gone from the stage stats, or cut and seen jettisoned by guidance itself (UpdateJettison)
        private bool PhaseDone(int p)
        {
            int index = Solution!.FlightPlanIndex(p);
            FlightPlan? plan = Solution.FlightPlan;
            if (index < 0 || plan == null)
                return false;

            return plan.Stages[index].Done || _handedOff.Contains(index);
        }

        // the KSP stage of phase p now (the reconciled one)
        private int StageOf(int p)
        {
            Solution solution = Solution!;
            return solution.FlightPlan != null && solution.FlightPlanIndex(p) >= 0
                ? solution.FlightPlan.Stages[solution.FlightPlanIndex(p)].KSPStage
                : solution.KSPStage(p);
        }

        // The phase the vessel is flying: the coast while coasting, else the first burn of the Solution's burns before the coast
        // (before it) or after it (after it), up to the last stage, whose stage is still there, or -1 once none is.  Phases the
        // Solution skips are never flown, and a coast it skips is no coast (Solution.CoastIndex).  Nor is its vertical rise
        // (Phase.Rise), which VERTICAL_ASCENT flies, or its path (the pitchover and the gravity turn, Solution.PathPhase),
        // which the path states fly by speed (PadPath): guidance takes over in the next phase, the guided rest of the stage the
        // path hands over in, or the stage after it.  With path the path's phases count too: the burn the vessel is in on it.
        private int CurrentPhase(bool coasting, bool path = false)
        {
            Solution solution = Solution!;
            int coast = solution.CoastIndex();

            if (coasting)
                return coast;

            int first = 0;
            int last = solution.TerminalIndex();

            if (coast >= 0)
            {
                if (HasCoasted)
                    first = coast + 1;
                else
                    last = coast - 1;
            }

            for (int p = first; p <= last; p++)
                if (!solution.Skip(p) && !solution.CoastPhase(p) && !solution.Phases[p].Rise && (path || !solution.PathPhase(p)) && !PhaseDone(p))
                    return p;

            return -1;
        }

        // The coast starts as soon as the burns before it are gone, or in the last burn flown before it: at its planned start,
        // cutting that burn however much it has left (it would overshoot), or when it has burned out.  Not while the vessel is
        // still in an earlier burn (a booster burning on past its planned end), whose stage TickCoasting would stage off with its
        // propellant.
        private bool CoastDue()
        {
            if (HasCoasted || _in.Grounded)
                return false;

            int coast = Solution!.CoastIndex();
            if (coast < 0)
                return false;

            int p = CurrentPhase(false);
            if (p < 0)
                return true;

            if (BurnEndOf(p) != BurnEnd.COAST)
                return false;

            return Reached(Solution.StartTime(coast)) || (OnStageOf(p) && NoThrust(_in.ThrustAvailable) && CurrentStageEmpty());
        }

        // A coast the Solution skips has no end to mark it done at, so it is done once the burns before it are gone.  Otherwise the
        // next solves would start at it, with the burn after it already lit, and one that made it long enough to fly would have
        // that burn cut for it and relit (CoastDue).  It is still no coast: HasCoasted stays false.  A coast-during goes with the
        // stage it is in (FlightPlan.ReconcileStages).
        private void PassSkippedCoast()
        {
            FlightPlan? plan = Solution?.FlightPlan;
            if (plan == null || HasCoasted || _in.Grounded || Solution!.CoastIndex() >= 0)
                return;

            int coast = plan.Stages.FindIndex(s => s.StageType != StageType.BURN && !s.Done);
            if (coast < 0)
                return;

            // the stages are top-down, so the burns before the coast are the ones after it
            for (int i = coast + 1; i < plan.Stages.Count; i++)
                if (!plan.Stages[i].Done && !_handedOff.Contains(i))
                    return;

            plan.Stages[coast].Done = true;
            _cmd.Events |= AscentEvents.COAST_SKIPPED;
            Print($"[AscentStateMachine] past the coast of KSP stage {plan.Stages[coast].KSPStage}, which the Solution skips, at MET {_in.Met:F2}");
        }

        private bool CoastOver()
        {
            int coast = CurrentPhase(true);
            return coast < 0 || Reached(Solution!.EndTime(coast));
        }

        // MET t is reached on the tick nearest it, or any after it: cutting on the first tick at or past it would be up to a tick
        // late
        private bool Reached(double t) => t - _in.Met < 0.5 * _in.Dt;

        /*
         * Time warp
         */

        // The time warp, the last thing decided each tick: a cut on the clock is made out of it, whoever started it, and the rest
        // is Auto-warp's.  A warp the ascent started ends as it stops asking for one (switched off, or the ascent over), and the
        // player's own is left alone.
        private void UpdateWarp()
        {
            UpdateSettled();

            AscentWarp warp = CutNear() ? AscentWarp.REALTIME : _in.Autowarp ? AutoWarp() : AscentWarp.NONE;
            if (warp == AscentWarp.NONE && Warping)
                warp = AscentWarp.REALTIME;

            _cmd.Warp = warp;
            Warping = warp == AscentWarp.PHYSICS || warp == AscentWarp.TO_UT;
        }

        private AscentWarp AutoWarp()
        {
            if (Solution == null)
                return AscentWarp.NONE;

            switch (_state)
            {
                case PSGState.GRAVITY_TURN:
                case PSGState.BURNING:
                case PSGState.TERMINAL:
                    return Settled() && !BurnoutNear() ? AscentWarp.PHYSICS : AscentWarp.REALTIME;
                case PSGState.COASTING:
                    return CoastWarp();
                case PSGState.JETTISON:
                case PSGState.TERMINAL_RCS:
                    return AscentWarp.REALTIME;
                default:
                    return AscentWarp.NONE; // the pad, the vertical ascent and the pitchover are never warped
            }
        }

        private AscentWarp CoastWarp()
        {
            int coast = CurrentPhase(true);

            // the burn before the coast isn't staged off yet (TickCoasting)
            if (coast < 0 || _in.CurrentStage > StageOf(coast) || !Settled())
                return AscentWarp.REALTIME;

            double error = V3.Angle(_in.Axis, _inertial);
            if (error > MISALIGNED)
            {
                _aligned = false;
                return AscentWarp.REALTIME;
            }

            if (_leg == CoastLeg.AIR)
                return AscentWarp.PHYSICS;

            if (_leg != CoastLeg.ENTRY && _leg != CoastLeg.VACUUM)
                return AscentWarp.REALTIME;

            _aligned |= error < ALIGNED && _in.TurnRate < SETTLED_RATE;

            // the coast's length may still change with its first solve above the atmosphere: one that never comes doesn't hold it
            if (!_aligned || !(_in.CoastSolved || _in.Time - _legStart >= COAST_SOLVE_TIME))
                return AscentWarp.REALTIME;

            _cmd.WarpUT = _in.Time + _legEnd - _in.Met;
            return AscentWarp.TO_UT;
        }

        private bool Settled() => _in.Time - _unsettledAt >= WARP_MARGIN;

        // The vessel settles after a staging, but not a fairing's, and until its engines are up after they light, on top of the
        // states it settles into (TransitionTo).
        private void UpdateSettled()
        {
            if (_in.CurrentStage != _settledStage)
            {
                if (!(_fairingNext && _in.CurrentStage == _settledStage - 1))
                    _unsettledAt = _in.Time;
                _settledStage = _in.CurrentStage;
            }

            _fairingNext = _in.NextStageFairing;

            if ((_state == PSGState.GRAVITY_TURN || _state == PSGState.BURNING) && (!_lit || _in.SpoolingUp))
                _unsettledAt = _in.Time;
        }

        // A cut on the clock is WARP_MARGIN away or less: the coast's start in the burn before it, the end of a burn JETTISON
        // drops, or the end of a precise last stage; in the coast, the start of the ullage or the spin-up before the burn, which
        // need physics.
        private bool CutNear()
        {
            if (Solution == null)
                return false;

            switch (_state)
            {
                case PSGState.TERMINAL_RCS:
                    return true;
                case PSGState.COASTING:
                    int coast = CurrentPhase(true);
                    return coast >= 0 && Solution.EndTime(coast) - CoastLead() - _in.Met <= WARP_MARGIN;
                case PSGState.GRAVITY_TURN:
                case PSGState.BURNING:
                case PSGState.TERMINAL:
                    int p = CurrentPhase(false);
                    if (p < 0)
                        return false;
                    BurnEnd end = BurnEndOf(p);
                    double t = end == BurnEnd.COAST ? Solution.StartTime(Solution.CoastIndex()) : Solution.EndTime(p);
                    return end != BurnEnd.DEPLETION && end != BurnEnd.BURNOUT && t - _in.Met <= WARP_MARGIN;
                default:
                    return false;
            }
        }

        // how long before the end of the coast the ullage or the spin-up starts, whichever is first
        private double CoastLead() => _in.SpinupStage >= 0 ? Math.Max(_ullageLead, _in.SpinupLeadTime) : _ullageLead;

        // How long the RCS takes to settle the propellant of the burn after the coast, with ULLAGE_MARGIN, by the stage stats: the
        // push its engines need, at the acceleration the RCS gives the vessel as it coasts.  That is the coast's own row, the first
        // of its KSP stage: in a dedicated coast, or one after a burn, the vessel still has what it drops before the burn, with its
        // mass and its thrusters, and before the burn ahead of the coast is staged off it isn't the vessel's row yet.  0 if no engine
        // needs it, or there is no RCS to do it.
        private double UllageLead(int coast)
        {
            Solution solution = Solution!;

            int next = solution.NextPhase(coast);
            int index = next >= 0 ? solution.FlightPlanIndex(next) : -1;
            if (!_in.RCSUllage || index < 0 || solution.FlightPlan == null)
                return 0;

            List<FuelStats> vac = _in.VacStats;
            int row = vac.Count - 1;
            while (row >= 0 && vac[row].KSPStage > StageOf(coast))
                row--;

            double dv = solution.FlightPlan.Stages[index].FuelStats.UllageDeltaV;
            if (row < 0 || dv <= 0 || vac[row].RcsThrust <= 0)
                return 0;

            return dv * vac[row].StartMass / vac[row].RcsThrust + ULLAGE_MARGIN;
        }

        // The burn the vessel is in is over within WARP_MARGIN, by the plan's clock or by the stage stats, whichever is first (the
        // vessel may be behind the plan, and the stats burn at full throttle), or it is over and still on the vessel, waiting for
        // autostaging, with guidance already on to the next.  The pitchover, the gravity turn and the guided rest of a stage are
        // one burn.
        private bool BurnoutNear()
        {
            Solution solution = Solution!;

            int p = CurrentPhase(false, true);
            if (p < 0)
                return true;

            int index = solution.FlightPlanIndex(p);
            int last = p;
            for (int next = solution.NextPhase(p); next >= 0 && index >= 0 && solution.FlightPlanIndex(next) == index; next = solution.NextPhase(next))
                last = next;

            if (solution.EndTime(last) - _in.Met <= WARP_MARGIN)
                return true;

            FlightPlan? plan = solution.FlightPlan;
            if (plan == null || index < 0)
                return false;

            // no comparison with a NaN (never reconciled) is true
            if (plan.Stages[index].FuelStats.DeltaTime - (_in.Time - _reconciledVacT) <= WARP_MARGIN)
                return true;

            // engines that never leave the vessel (an orbiter's) don't count once it is in the burn's own stage
            int before = index + 1;
            while (before < plan.Stages.Count && plan.Stages[before].StageType != StageType.BURN)
                before++;
            return before < plan.Stages.Count && !OnStageOf(p) && !_handedOff.Contains(before) && JettisonEnginesAttached(before);
        }

        // How burn phase p ends: see the table in the class doc.
        internal BurnEnd BurnEndOf(int p)
        {
            Solution solution = Solution!;

            if (p == solution.TerminalIndex())
                return solution.Phases[p].PreciseShutdown ? BurnEnd.TERMINAL : BurnEnd.BURNOUT;

            // the next phase guidance flies, past the ones the Solution skips
            int next = solution.NextPhase(p);
            int coast = solution.CoastIndex();

            if (!HasCoasted && coast >= 0 && next == coast)
                return BurnEnd.COAST;

            // a cut needs a burn in a lower KSP stage after it, for JETTISON to stage to, and a flight plan stage to mark done
            // (_handedOff); one that can't be made burns on
            if (solution.Phases[p].PropellantLeft && next >= 0 && !solution.CoastPhase(next) && solution.FlightPlanIndex(p) >= 0 &&
                StageOf(next) < StageOf(p))
                return BurnEnd.JETTISON;

            return BurnEnd.DEPLETION;
        }

        // terminal guidance flies the end of a last stage with a precise shutdown
        private bool TerminalDue(int p)
        {
            if (_in.Grounded || BurnEndOf(p) != BurnEnd.TERMINAL)
                return false;

            return Solution!.Tgo(_in.Met, p) <= TERMINAL_GUIDANCE_TIME;
        }

        // The target is the angular momentum at the end of the Solution, which the vessel's passes in the next tick (or two
        // with the RCS trim to come).
        // XXX: this is only applicable for orbit raising / ascents.
        private bool TerminalConditionsMet(int ticks)
        {
            // bit of a hack to predict velocity + position in the next tick or two
            // FIXME: what exactly does KSP do to integrate over timesteps?
            V3 a0 = _in.A;

            double dt = ticks * _in.Dt;
            V3 v1 = _in.V + a0 * dt;
            V3 x1 = _in.R + _in.V * dt + 0.5 * a0 * dt * dt;

            (V3 rT, V3 vT) = Solution!.TerminalStateVectors();

            double hf = V3.Cross(x1, v1).magnitude;
            double hT = V3.Cross(rT, vT).magnitude;

            if (hf <= hT)
                return false;

            Print($"[AscentStateMachine] terminal conditions met -- hf: {hf} hT: {hT}");
            return true;
        }

        // A burn the optimizer ends with propellant left, before another burn in a lower KSP stage (a fixed upper stack), is cut at
        // its planned end and jettisoned (JETTISON): autostaging won't drop an engine with propellant left.  The burn before a
        // coast is cut by the coast instead, and COASTING stages into the coast's KSP stage (TickCoasting).  Here there is no such
        // stage to stage to: the next burn's is its ignition, which is left to autostaging (ullage), so JETTISON watches the
        // burn's engines leave instead.  A COAST_AFTER coast is the exception, which carries the burn before it in the burn's own
        // KSP stage: JETTISON drops that burn as the coast ends (CarriedBurn).
        private bool JettisonDue(int p) => JettisonCut(p) && Reached(Solution!.EndTime(p));

        // phase p is a burn JETTISON drops at its end
        private bool JettisonCut(int p) => p >= 0 && !_in.Grounded && BurnEndOf(p) == BurnEnd.JETTISON;

        // After a COAST_AFTER coast, the flight plan index of the burn the coast carried to the next burn, or -1: throttling up for
        // the next burn would relight it, and autostaging won't drop it with propellant left (a cut, or residuals).  A Solution
        // made in the coast starts at the coast, so the burn is found in the flight plan, whose stage list is frozen.
        private int CarriedBurn()
        {
            FlightPlan? plan = Solution!.FlightPlan;
            if (!HasCoasted || plan == null)
                return -1;

            int index = plan.CoastAfterBurnIndex();
            return _handedOff.Contains(index) ? -1 : index;
        }

        // the flight plan index of the burn JETTISON drops if its engines are still on, or -1: a burn cut before a fixed upper stack
        // (JettisonDue), or the burn a COAST_AFTER coast carried (CarriedBurn)
        private int JettisonCandidate()
        {
            int p = CurrentPhase(false);
            return JettisonDue(p) ? Solution!.FlightPlanIndex(p) : CarriedBurn();
        }

        // the flight plan index of the burn JETTISON drops while its engines are on, or -1
        private int JettisonIndex()
        {
            int index = JettisonCandidate();
            return index >= 0 && JettisonEnginesAttached(index) ? index : -1;
        }

        // The engines of flight plan stage index that leave the vessel with it are still on it (FlightPlan.PartsJettisonedWith).
        // The stage stats would show them gone only after a fresh run, so this looks at the vessel's parts.  With none to look
        // for (all of them burn on) a stage fired is enough.
        private bool JettisonEnginesAttached(int index)
        {
            FlightPlan plan = Solution!.FlightPlan!;

            plan.PartsJettisonedWith(index, _jettisonParts);

            if (_jettisonParts.Count == 0)
                return _in.CurrentStage >= plan.Stages[index].KSPStage;

            foreach (uint id in _jettisonParts)
                if (_in.PartIds.Contains(id))
                    return true;

            return false;
        }

        // Engines of flight plan stage index burn on in a later burn: a sustainer the boosters burn with (or one fed by drop
        // tanks), which JETTISON must not cut.
        private bool BurnsOn(int index)
        {
            FlightPlan plan = Solution!.FlightPlan!;

            plan.PartsJettisonedWith(index, _jettisonParts);

            foreach (EngineSignature s in plan.Stages[index].PlannedSignatures)
                if (!_jettisonParts.Contains(s.PartPersistentID))
                    return true;

            return false;
        }

        // The phase of the burn after the one JETTISON drops: after a burn cut before a fixed upper stack, the next one; after a
        // COAST_AFTER coast the vessel is in it already.
        private int NextBurn()
        {
            int p = CurrentPhase(false);
            return JettisonDue(p) ? Solution!.NextPhase(p) : p;
        }

        // Before UpdateState, in BURNING and JETTISON: a burn JETTISON drops whose engines are gone is done, which moves
        // CurrentPhase on past a burn cut before a fixed upper stack (one already staged off by hand or by autostaging is never
        // cut).  At the stage autostaging stops at nothing more is staged, and the next burn flies with the engines still on.  Not
        // in COASTING, whose autostaging stops at the coast's own stage.
        private void UpdateJettison()
        {
            if (Solution == null || !(_state == PSGState.BURNING || _state == PSGState.JETTISON))
                return;

            int index = JettisonCandidate();
            if (index < 0)
                return;

            int stage = Solution.FlightPlan!.Stages[index].KSPStage;
            if (!JettisonEnginesAttached(index))
                Print($"[AscentStateMachine] jettisoned the burn of KSP stage {stage} at MET {_in.Met:F2} in KSP stage {_in.CurrentStage}");
            else if (_in.CurrentStage <= AutostageFloor())
                Print($"[AscentStateMachine] [WARNING] can't jettison the burn of KSP stage {stage}: its engines are still on in KSP " +
                    $"stage {_in.CurrentStage}, where autostaging stops");
            else
                return;

            _handedOff.Add(index);
        }

        // the last stage has no thrust left to give for a second: see TerminalSpentNow
        private void UpdateSpent()
        {
            UpdateLit();

            if (!TerminalSpentNow())
            {
                _spentSince = double.NaN;
                _terminalSpent = false;
                return;
            }

            if (double.IsNaN(_spentSince))
                _spentSince = _in.Time;

            _terminalSpent = _in.Time - _spentSince >= 1;
        }

        // Whether the vessel has had thrust since it staged into its KSP stage: a stage staged into has not lit until then.
        private void UpdateLit()
        {
            if (_in.CurrentStage != _litStage)
            {
                _litStage = _in.CurrentStage;
                _stagedAt = _in.Time;
                _lit = false;
            }

            if (!NoThrust(_in.ThrustAvailable))
                _lit = true;
        }

        // On the last stage with no thrust left to give: the engines are out (a flamed-out engine adds nothing to ThrustAvailable,
        // which also counts the RCS when the engines are out and the RCS group is on), or in the RCS trim the RCS is.  A RealFuels
        // engine that has not lit yet (MechJeb holding its ignition until the propellant settles) has no ThrustAvailable either,
        // but still has its propellant: in a burn the stage stats must say it is empty too, until the end of the burn.  Past it
        // no thrust is the end with propellant left too, once it has lit (a flameout or an engine failure), while an engine still
        // burning goes on into its residuals.  One that hasn't lit since the vessel staged into it may still be waiting for its
        // propellant to settle (a stage late on its staging delays reaches its end unlit), until IGNITION_TIMEOUT says it failed
        // to ignite.  A short of delta-v rocket runs dry here before the target, burning or in terminal guidance.
        private bool TerminalSpentNow()
        {
            if (Solution == null || _in.Grounded || !(_state == PSGState.BURNING || IsTerminal))
                return false;

            // the engines are cut in the RCS trim, and one with no relights may be gone from the stage stats
            if (_state == PSGState.TERMINAL_RCS)
                return NoThrust(_in.RCSThrustUp);

            int terminal = Solution.TerminalIndex();
            if (CurrentPhase(false) != terminal || !OnStageOf(terminal) || !NoThrust(_in.ThrustAvailable))
                return false;

            return CurrentStageEmpty() ||
                (_in.Met >= Solution.EndTime(terminal) && (_lit || _in.Time - _stagedAt >= IGNITION_TIMEOUT));
        }

        // The vessel is in phase p's KSP stage, or past it (a fairing staged off in the burn).  A booster below it that burned
        // out waits in its own stage, empty and with no thrust, until autostaging drops it (its pre-delay, or the RCS settling the
        // next stage's propellant): that is not the end of phase p.
        private bool OnStageOf(int p) => _in.CurrentStage <= StageOf(p);

        // Thrust in kN too small to matter: under 1 mm/s² on this vessel.  Not an exact zero: with the engines out and the RCS group
        // on, ThrustAvailable is the RCS thrust along the vessel's axis, which on a rocket with no RCS pushing forward is rounding
        // noise of 1e-7 kN rather than 0.
        private bool NoThrust(double thrust) => thrust < 1e-3 * _in.Mass;

        // under 1 m/s left in the current stage by the stage stats; not empty while they have nothing for it
        private bool CurrentStageEmpty()
        {
            List<FuelStats> vac = _in.VacStats;
            bool found = false;
            double dv = 0;
            for (int i = 0; i < vac.Count; i++)
                if (vac[i].KSPStage == _in.CurrentStage)
                {
                    found = true;
                    dv += vac[i].DeltaV;
                }

            return found && dv < 1;
        }

        private bool WillDoRCS() => _in.ForwardRCS && _in.RCSGroup;

        // Turns a Solution computed on the ground with the planet's rotation, to the launch site while the vessel waits on the
        // pad.  From liftoff it is held at the launch site the vessel left (LaunchSite): the vessel flies the plan from there,
        // inertially, while the planet turns the site on away from it.  A Solution computed in flight is never turned.
        private void MaybeRotateLaunchSite()
        {
            if (!_in.Grounded)
                return;

            LaunchSite = _in.R;
            Solution?.RotateToLaunchSite(_in.R);
        }

        // Updates Tgo/Vgo/CurrentPhaseTgo/Pitch/Heading -- "display" only and could be moved.  It runs after UpdateState, so the
        // tick that ends the ascent is already FINISHED here: the values stay those of the last guided tick, not the Solution
        // read past its end (the RCS trim runs past it), which the UI and kOS would go on showing after the autopilot disengages.
        private void UpdateDisplayVariables()
        {
            if (Solution == null || IsFinished)
                return;

            // the Solution's clock is MET, which stays at zero until liftoff, so on the ground this shows the whole solution
            // (with its vertical rise, if it has one) and steers by the first point of the first phase guidance flies
            int p = CurrentPhase(IsCoasting);

            // frozen from the engine cut on: the RCS trim runs past the end of the Solution
            if (_state != PSGState.TERMINAL_RCS)
            {
                Tgo = Solution.Tgo(_in.Met);
                Vgo = Solution.Vgo(_in.Met);
                if (p >= 0)
                    CurrentPhaseTgo = Solution.Tgo(_in.Met, p);
            }

            // the path is flown from the pad until guidance takes over: its pitch and heading at the vessel's speed
            if (_path != null && (_state == PSGState.PRELAUNCH || OffThePadBeforeGuidance(_state)))
            {
                double pitch, heading;
                (pitch, heading, _) = PathCommand();
                Pitch = pitch;
                Heading = heading;
                SpeedToHandover = Math.Max(_path.HandoverSpeed - PathSpeed(), 0);
                return;
            }

            SpeedToHandover = 0;

            // no burn left to fly: Pitch and Heading keep their last values
            if (p < 0)
                return;

            (Pitch, Heading) = GuidancePitchHeading(p);
        }

        // the pitch and heading of phase p's guidance now, or of what the coast points at (UpdateCoast), in degrees
        private (double pitch, double heading) GuidancePitchHeading(int p)
        {
            V3 inertial = _inertial;
            if (!IsCoasting)
                (inertial, _) = Solution!.InertialGuidance(p, _in.Met, _in.MinThrottle);

            (double pitch, double heading) = Astro.ECIToPitchHeading(_in.R, inertial);

            return (Rad2Deg(pitch), Rad2Deg(heading));
        }

        // The autostaging stops at the coast's KSP stage while the coast is ahead or under way, and at the last stage's after it.
        // Stopping at the top of the rocket matters: when terminal guidance cuts the engines for the RCS trim, autostaging would
        // stage off a spent engine with no relights, and with it the RCS the insertion stage still needs.
        private void UpdateAutostageLimit()
        {
            if (Solution == null)
                return;

            _cmd.AutostageLimit = AutostageFloor();
        }

        // the KSP stage autostaging stops at (see UpdateAutostageLimit)
        private int AutostageFloor()
        {
            int coast = Solution!.CoastIndex();
            return coast >= 0 && (IsCoasting || !HasCoasted) ? StageOf(coast) : StageOf(Solution!.TerminalIndex());
        }

        private V3 _inertial = V3.zero; // the guided steering (UpdateSteering), which SteerGuided flies

        // The guided steering, kept from the pad on (not only in the guided states) so the lock always has a direction to hold: it
        // follows the Solution until STEERING_LOCK_TIME before the end of the phase, then holds still through the staging or the
        // burnout.  With none yet (a Solution that arrives, or an engage that starts, inside the lock) it takes the Solution's.
        private void UpdateSteering()
        {
            if (Solution == null)
                return;

            int p = CurrentPhase(IsCoasting);

            if (IsCoasting && p >= 0)
            {
                UpdateCoast(p);
                return;
            }

            if (p >= 0 && (_in.Grounded || _inertial == V3.zero || Solution.Tgo(_in.Met, p) > STEERING_LOCK_TIME))
                (_inertial, _) = Solution.InertialGuidance(p, _in.Met, _in.MinThrottle);
        }

        // The coast's leg now, where it ends, and the way it points the vessel.  A leg on rails keeps the attitude it starts with,
        // so it points the way the vessel has to be pointed at its end: into the wind where it enters the atmosphere, or as the
        // next burn lights.  In the atmosphere the vessel flies at zero angle of attack.
        private void UpdateCoast(int coast)
        {
            Solution solution = Solution!;

            // kept from WARP_MARGIN before the ullage on: stats that change as the RCS burns must not stop it, or start the warp
            // again.  A failed stage stats run publishes no rows.
            if (_leg != CoastLeg.BURN && _in.VacStats.Count > 0)
                _ullageLead = UllageLead(coast);

            double lead = solution.EndTime(coast) - CoastLead() - WARP_MARGIN;
            double entry = TimeToEntry();

            CoastLeg leg = _in.Met >= lead ? CoastLeg.BURN
                : entry <= WARP_MARGIN ? CoastLeg.AIR
                : _in.Met + entry - WARP_MARGIN < lead ? CoastLeg.ENTRY
                : CoastLeg.VACUUM;

            if (leg != _leg)
            {
                Print($"[AscentStateMachine] coast leg {_leg} -> {leg} at MET {_in.Met:F2}");
                _leg = leg;
                _legStart = _in.Time;
                _aligned = false;
            }

            switch (leg)
            {
                case CoastLeg.AIR:
                    _inertial = solution.Aero.SurfaceVelocity(_in.R, _in.V).normalized;
                    break;
                case CoastLeg.ENTRY:
                    _legEnd = _in.Met + entry - WARP_MARGIN;
                    (V3 r, V3 v) = RussellKepler.Solve(solution.Mu, entry, _in.R, _in.V);
                    _inertial = solution.Aero.SurfaceVelocity(r, v).normalized;
                    break;
                default:
                    _legEnd = lead;
                    int next = solution.NextPhase(coast);
                    if (next >= 0)
                        (_inertial, _) = solution.InertialGuidance(next, solution.StartTime(next), _in.MinThrottle);
                    break;
            }
        }

        // how long until the vessel coasts into the atmosphere: 0 in it, and infinity if it never does
        private double TimeToEntry()
        {
            double top = _in.AtmosphereRadius;
            if (top <= 0)
                return double.PositiveInfinity;

            if (_in.R.magnitude <= top)
                return 0;

            double mu = Solution!.Mu;
            if (Astro.PeriapsisFromStateVectors(mu, _in.R, _in.V) >= top)
                return double.PositiveInfinity;

            // above it the next time at its top is the way in, and on the way out of a hyperbola there is none
            double t = Astro.TimeToNextRadius(mu, _in.R, _in.V, top);
            return t > 0 ? t : double.PositiveInfinity;
        }

        private void SteerGuided()
        {
            if (Solution == null)
                return;

            _cmd.Attitude = AscentAttitude.INERTIAL;
            _cmd.Direction = _inertial;
        }

        private void ThrottleGuided()
        {
            if (Solution == null)
                return;

            ThrottleGuided(CurrentPhase(false));
        }

        // the guided throttle of phase p
        private void ThrottleGuided(int p)
        {
            if (Solution == null)
                return;

            _cmd.Throttle = AscentThrottle.GUIDED;

            // full throttle with no burn left to fly (only PRELAUNCH released on the pad and the vertical ascent get here without
            // one: the guided states finish)
            if (p < 0)
            {
                _cmd.ThrottleValue = 1.0;
                return;
            }

            (_, double throttle) = Solution.InertialGuidance(p, _in.Met, _in.MinThrottle);

            _cmd.ThrottleValue = throttle;
        }
    }
}
