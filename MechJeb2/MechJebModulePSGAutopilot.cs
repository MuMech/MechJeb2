/*
 * Copyright Lamont Granquist (lamont@scriptkiddie.org)
 * Dual licensed under the MIT (MIT-LICENSE) license
 * and GPLv2 (GPLv2-LICENSE) license or any later version.
 */

extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using KSP.Localization;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using MechJebLibBindings;
using UnityEngine;

#nullable enable

namespace MuMech
{
    /// <summary>
    ///     Autopilot for PSG Launches: the KSP side of AscentStateMachine (MechJebLib), which flies the Solution the PSGSimulation
    ///     manager gives it from the PSG Optimizer.  Each physics tick this gathers the vessel's state into AscentInputs, steps
    ///     the state machine, and applies the AscentCommand it returns: the attitude, throttle, staging and the rest, and what
    ///     the PSGSimulation is told.  The status line, the countdown and the trajectory drawing are here too.
    /// </summary>
    public class MechJebModulePSGAutopilot : ComputerModule, IAscentAutopilot
    {
        public MechJebModulePSGAutopilot(MechJebCore core) : base(core) { }

        // the setting below was saved under the guidance controller this module replaced
        public override string FormerName => "MechJebModuleGuidanceController";

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool ShouldDrawTrajectory = true;

        public AscentStatus Status { get; } = new AscentStatus();

        UserPool IAscentAutopilot.Users => Users;

        private MechJebModuleAscentSettings _ascentSettings => Core.AscentSettings;

        private MechJebModuleLaunchCountdown _countdown => Core.LaunchCountdown;

        // the physics warp the ascent flies its burns and the atmosphere in, with Auto-warp
        private const float PHYSICS_WARP_RATE = 4;

        // the decisions: where the vessel is in the Solution, the state, and what to do each tick
        private readonly AscentStateMachine _machine = new AscentStateMachine();

        // what guidance commands, for the UI and kOS
        public double Pitch           => _machine.Pitch;
        public double Heading         => _machine.Heading;
        public double Tgo             => _machine.Tgo;
        public double Vgo             => _machine.Vgo;
        public double CurrentPhaseTgo => _machine.CurrentPhaseTgo;

        // the launch site a Solution computed on the ground is held at from liftoff, zero if the vessel wasn't seen on the ground
        public V3 LaunchSite => _machine.LaunchSite;

        // The state machine owns this and can change the FlightPlan to reconcile stages.
        public Solution? Solution => _machine.Solution;

        // The last ground solution on the pad, for the PSG Solution window
        public Solution? PadSolution;

        // what the vessel flew since the autopilot was engaged, for the PSG Solution window
        public readonly PSGFlownTrack FlownTrack = new PSGFlownTrack();

        public PSGState State => _machine.State;

        /// <summary>
        ///     The phase flown now. The burns before the coast are the turn and those after it the orbit; in a plan with no coast the
        ///     orbit is the last stage's burn.
        /// </summary>
        public AscentPhase Phase
        {
            get
            {
                if (!Enabled) return AscentPhase.NONE;

                switch (State)
                {
                    case PSGState.PRELAUNCH:
                        return AscentPhase.LAUNCH;
                    case PSGState.VERTICAL_ASCENT:
                        return AscentPhase.RISE;
                    case PSGState.PITCHOVER:
                    case PSGState.GRAVITY_TURN:
                        return AscentPhase.TURN;
                    case PSGState.BURNING:
                    case PSGState.JETTISON:
                        return HasCoasted || (Solution != null && Solution.CoastIndex() < 0 &&
                            Vessel.currentStage <= Solution.TerminalKSPStage())
                            ? AscentPhase.ORBIT
                            : AscentPhase.TURN;
                    case PSGState.COASTING:
                        return AscentPhase.COAST;
                    default:
                        return AscentPhase.ORBIT;
                }
            }
        }

        /// <summary>While engaged, the coast, once the Solution flown has none.</summary>
        public bool Skips(AscentPhase phase) =>
            Enabled && phase == AscentPhase.COAST && !HasCoasted && Solution != null && Solution.CoastIndex() < 0;

        public string Diagnostics => State.ToString();

        /// <summary>
        ///     What guidance does now, with its numbers, or null where the status says it all (the pad, the vertical ascent, the
        ///     pitch program, a jettison, the terminal cut). Made at each call: read it at the window's refresh rate, not per frame.
        /// </summary>
        public string? Detail
        {
            get
            {
                Solution? solution = Solution;
                if (!Enabled || solution == null) return null;

                switch (State)
                {
                    case PSGState.BURNING:
                        return BurnDetail(solution);
                    case PSGState.COASTING:
                        int coast = solution.CoastIndex();
                        return coast < 0
                            ? null
                            : Localizer.Format("#MechJeb_NewUI_AscentDetailPsgCoast", //Coasting, the next burn in <<1>>
                                GuiUtils.TimeToDHMS(Math.Max(solution.EndTime(coast) - VesselState.MET, 0)));
                    default:
                        return null;
                }
            }
        }

        public void FillLines(string?[] lines)
        {
            AscentLines.Clear(lines);
            if (!Enabled) return;

            Solution? solution = Solution;
            MechJebModulePSGSimulation sim = Core.PSGSimulation;
            switch (State)
            {
                case PSGState.PRELAUNCH:
                    if (solution == null && sim.Enabled && sim.Progress.Pass > 0)
                    {
                        lines[0] = Localizer.Format(_countdown.Active && _countdown.TMinus <= 0
                            ? "#MechJeb_NewUI_AscentLineHoldingForPlan" //Liftoff waits for the plan
                            : "#MechJeb_NewUI_AscentLineComputing"); //Computing the ascent
                        lines[1] = AscentLines.SolveStep(sim.Progress);
                    }
                    else
                    {
                        lines[0] = solution != null && _prelaunchDone
                            ? Localizer.Format("#MechJeb_NewUI_AscentLinePlanReady", //Plan ready, orbit at T+<<1>>
                                GuiUtils.TimeToDHMS(Math.Max(solution.Tgo(VesselState.MET), 0)))
                            : Status.Text;
                        lines[1] = AscentLines.Target(sim.PeriapsisAltitude, Math.Max(sim.ApoapsisAltitude, sim.PeriapsisAltitude),
                            _ascentSettings.DesiredInclination);
                    }

                    lines[2] = AscentLines.LiftoffIn(_countdown);
                    break;
                case PSGState.VERTICAL_ASCENT:
                    lines[0] = Localizer.Format("#MechJeb_NewUI_AscentDetailRise", //Vertical ascent: <<1>> m to the turn
                        Math.Max(_ascentSettings.PitchStartHeight - VesselState.AltitudeBottom, 0).ToString("F0"));
                    lines[1] = AscentLines.SpeedTwr(VesselState);
                    lines[2] = Localizer.Format("#MechJeb_NewUI_AscentLineNextPitchProgram"); //Next: the pitch program
                    break;
                case PSGState.PITCHOVER:
                case PSGState.GRAVITY_TURN:
                    lines[0] = Status.Text;
                    lines[1] = AscentLines.SpeedTwr(VesselState);
                    lines[2] = Localizer.Format("#MechJeb_NewUI_AscentLineNextGuidance"); //Next: the guided burns
                    break;
                case PSGState.BURNING:
                case PSGState.JETTISON:
                    lines[0] = Detail ?? Status.Text;
                    lines[1] = Phase == AscentPhase.ORBIT
                        ? AscentLines.OrbitNow(Orbit)
                        : Localizer.Format("#MechJeb_NewUI_AscentLineToGo", //Orbit in <<1>>, <<2>> m/s to go
                            GuiUtils.TimeToDHMS(Math.Max(Tgo, 0)), Math.Max(Vgo, 0).ToString("F0"));
                    lines[2] = PlanAge(sim);
                    break;
                case PSGState.COASTING:
                    lines[0] = Detail ?? Status.Text;
                    // in the atmosphere, or on the way into it, the coast points into the wind instead
                    lines[1] = _machine.CoastPointsAtBurn
                        ? Localizer.Format("#MechJeb_NewUI_AscentLineOffBurn", //Attitude <<1>>° off the burn
                            Core.Attitude.AttitudeAngleFromTarget().ToString("F1"))
                        : null;
                    lines[2] = solution != null ? NextBurn(solution) : null;
                    break;
                default:
                    lines[0] = Status.Text;
                    lines[1] = AscentLines.OrbitNow(Orbit);
                    break;
            }
        }

        // "Plan updated 2s ago": how old the plan flown is, which grows while re-solves fail
        private static string PlanAge(MechJebModulePSGSimulation sim) =>
            Localizer.Format("#MechJeb_NewUI_AscentLinePlanAge", GuiUtils.TimeToDHMS(Math.Max((int)sim.Staleness, 0))); //Plan updated <<1>> ago

        // "Next: stage 4, a 1m 30s burn": the burn after the coast, all the Solution's phases in its KSP stage
        private static string? NextBurn(Solution solution)
        {
            int coast = solution.CoastIndex();
            if (coast < 0) return null;

            int first = -1;
            double end = 0;
            for (int p = coast + 1; p < solution.Segments; p++)
            {
                if (solution.Skip(p)) continue;
                if (solution.CoastPhase(p) || (first >= 0 && solution.KSPStage(p) != solution.KSPStage(first))) break;
                if (first < 0) first = p;
                end = solution.EndTime(p);
            }

            return first < 0
                ? null
                : Localizer.Format("#MechJeb_NewUI_AscentLineNextBurn", solution.KSPStage(first), //Next: stage <<1>>, a <<2>> burn
                    GuiUtils.TimeToDHMS(Math.Max(end - solution.StartTime(first), 0)));
        }

        // "Stage 2 of 3, burn ends in 2m 05s", or "Final burn, cutoff in 34s" on the Solution's last burn. The stages counted are
        // the KSP stages the Solution burns in (one stage may be several of its phases), the skipped ones left out; the burn ends
        // with the stage's last phase
        private string? BurnDetail(Solution solution)
        {
            int idx = solution.IndexForKSPStage(Vessel.currentStage, false);
            if (idx < 0) return null;

            if (solution.KSPStage(idx) == solution.TerminalKSPStage())
                return Localizer.Format("#MechJeb_NewUI_AscentDetailFinalBurn", GuiUtils.TimeToDHMS(Math.Max(Tgo, 0))); //Final burn, cutoff in <<1>>

            int stage = solution.KSPStage(idx);
            int stages = 0, current = 0, last = int.MinValue;
            double end = double.NaN;
            for (int p = 0; p < solution.Segments; p++)
            {
                if (solution.Skip(p) || solution.CoastPhase(p)) continue;
                if (solution.KSPStage(p) != last)
                {
                    stages++;
                    last = solution.KSPStage(p);
                }

                if (last == stage)
                {
                    current = stages;
                    end     = solution.EndTime(p);
                }
            }

            return Localizer.Format("#MechJeb_NewUI_AscentDetailStageBurn", current, stages, //Stage <<1>> of <<2>>, burn ends in <<3>>
                GuiUtils.TimeToDHMS(Math.Max(end - VesselState.MET, 0)));
        }

        /// <summary>kOS GUIDANCESTATUS: see AscentStateMachine.GuidanceStatus.</summary>
        public string GuidanceStatus => _machine.GuidanceStatus;

        public bool HasSolution => Solution != null;

        public bool IsCoasting => _machine.IsCoasting;

        public bool IsFinished => _machine.IsFinished;

        /// <summary>Set when the coast starts, and kept after it: the Solution's burns before the coast are behind the vessel.</summary>
        public bool HasCoasted => _machine.HasCoasted;

        /// <summary>The UT the coast started.</summary>
        public double CoastStartTime => _machine.CoastStartTime;

        // what guidance does with RCS (PSGFeedback), said once at each change
        private ScreenMessage _rcsCoastMessage = null!, _rcsTrimMessage = null!, _rcsOffMessage = null!;

        // Countdown.DrivePrelaunch is done
        private bool _prelaunchDone;

        // the persistentIds of the vessel's parts (AscentInputs.PartIds), refreshed when its part count changes
        private readonly HashSet<uint> _partIds = new HashSet<uint>();
        private Vessel? _partIdsVessel;
        private int _partIdsCount = -1;

        // the status while the first solve runs on the pad (AwaitingComputing), and what it was built from
        private string? _awaitingStatus, _awaitingFrom;
        private bool    _awaitingHolding;
        private string? _lockStatus, _lockStatusId;

        public override void OnStart(PartModule.StartState state)
        {
            _rcsCoastMessage = PSGFeedback.RcsCoastMessage();
            _rcsTrimMessage  = PSGFeedback.RcsTrimMessage();
            _rcsOffMessage   = PSGFeedback.RcsOffMessage();

            if (state != PartModule.StartState.None && state != PartModule.StartState.Editor)
            {
                Core.AddMapDrawing(DrawOnMap);
            }
        }

        protected override void OnModuleEnabled()
        {
            Debug.Log("[MechJebModulePSGAutopilot] enabled");

            _ascentSettings.ApplyOwnValues(this, true);

            // Each engage plans from the current settings and stages: the flight plan is made again, so the plan of an earlier
            // engage, with the stages it marked done, is not flown again. The simulation, which freezes the plan, is disabled here.
            Core.PSGSimulation.FlightPlan = null;

            ResetGuidance();
            FlownTrack.Clear();

            Core.Attitude.Users.Add(this);
            Core.Thrust.Users.Add(this);
            Core.Spinup.Users.Add(this);
            if (_ascentSettings.Autostage) Core.Staging.Users.Add(this);
            // T-0 holds from now: the countdown may tick before this autopilot does (UpdateCountdownGate)
            _countdown.SetLaunchHold(this, true);
            _countdown.Users.Add(this);

            Status.Set(Localizer.Format("#MechJeb_Ascent_status1")); //"Pre Launch"

            _machine.Start();
        }

        protected override void OnModuleDisabled()
        {
            Debug.Log("[MechJebModulePSGAutopilot] disabled");

            Core.Attitude.AttitudeDeactivate();
            if (!Core.RssMode)
                Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            Core.Staging.Users.Remove(this);
            Core.Staging.AutoStageLimitRemove(this);
            Core.Spinup.Users.Remove(this);
            Core.RCS?.Users.Remove(this);
            _countdown.Users.Remove(this);
            _countdown.SetLaunchHold(this, false);
            _ascentSettings.ReleaseOwnValues(this);

            _countdown.Abort();

            Core.PSGSimulation.Users.Remove(this);

            // only a warp of its own: the player's goes on
            if (_machine.Warping)
                Core.Warp.MinimumWarp();

            _machine.Disengage();
            _rcsForward = false;

            Status.Set(Localizer.Format("#MechJeb_Ascent_status2")); //"Off"
        }

        // The state of an enabled autopilot with nothing to fly yet (AscentStateMachine.ResetGuidance), and the countdown's.
        private void ResetGuidance()
        {
            _machine.ResetGuidance();
            PadSolution = null;
            _prelaunchDone = false;
        }

        public override void OnFixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight)
            {
                Debug.Log("[MechJebModulePSGAutopilot] [BUG]: PSG enabled in non-flight mode.  How does this happen?");
                ApplyTransition(_machine.Finish());
                return;
            }

            UpdateFlightPlan();

            UpdateCountdownGate();

            AscentCommand cmd = _machine.Step(GatherInputs());

            Apply(cmd);

            if (Solution != null && !IsGrounded())
                FlownTrack.Record(Core);

            // the steering doesn't reach the vessel while another mod has taken MechJeb's controls (DeactivateControl: RP-1 sets
            // it when the avionics on board can't support the vessel, RemoteTech without a connection)
            if (_machine.IsGuided && Core.DeactivateControl)
                SetLockStatus();
        }

        // the guidance needs a flight plan, which nothing else makes unless MechJebModuleAscentLaunch has a user (the Ascent or PSG Stages window open)
        private void UpdateFlightPlan()
        {
            if (Core.PSGSimulation.FlightPlan != null)
                return;

            Core.StageStats.RequestUpdate();
            Core.PSGSimulation.UpdateLogicalPlan();
        }

        // The optimizer starts late in a countdown (or at once without one), and T-0 waits until the autopilot is ready to fly.
        // The vessel itself waits on the pad in PRELAUNCH (AscentInputs.CountdownActive).
        private void UpdateCountdownGate()
        {
            if (!_countdown.Active || _countdown.TMinus <= Math.Max(_ascentSettings.WarpCountDown, 0))
                Core.PSGSimulation.Users.Add(this);
            else
                Core.PSGSimulation.Users.Remove(this);

            _countdown.SetLaunchHold(this, !_prelaunchDone || Solution == null);
        }

        /*
         * The state machine's inputs and commands
         */

        private AscentInputs GatherInputs()
        {
            UpdatePartIds();

            return new AscentInputs
            {
                Met              = VesselState.MET,
                Time             = VesselState.Time,
                Dt               = TimeWarp.fixedDeltaTime,
                CurrentStage     = Vessel.currentStage,
                Grounded         = IsGrounded(),
                LiftedOff        = LiftedOff(),
                Mass             = VesselState.Mass,
                ThrustAvailable  = VesselState.ThrustAvailable,
                MinThrottle      = VesselState.MinThrottle,
                RCSThrustUp      = VesselState.RCSThrustAvailable.Up,
                ForwardRCS       = HasForwardRCS(),
                // a switch-off the RCS controller undid earlier in this tick still counts: it ends the TERMINAL_RCS trim
                RCSGroup         = Vessel.ActionGroups[KSPActionGroup.RCS] && !Core.RCS.GroupSwitchedOffThisTick,
                R                = VesselState.OrbitalPosition.WorldToV3Rotated(),
                V                = VesselState.OrbitalVelocity.WorldToV3Rotated(),
                A                = Vessel.acceleration_immediate.WorldToV3Rotated(),
                VacStats         = Core.StageStats.VacStats,
                AtmoStats        = Core.StageStats.AtmoStats,
                VacT             = Core.StageStats.VacT,
                PartIds          = _partIds,
                PrelaunchDone    = _prelaunchDone,
                CountdownActive  = _countdown.Active,
                RCSUllage        = Core.Thrust.Limits.AutoRCSUllaging,
                SpinupStage      = Core.PSGSimulation.PlannedSpinupStage(),
                SpinupLeadTime   = _ascentSettings.SpinupLeadTime,
                // FAR's when it is installed
                DynamicPressure  = VesselState.DynamicPressure,
                // the setting as it is now, which the pad solve planned the handover at too
                QGuidance        = MainBody.atmosphere ? Core.PSGSimulation.QGuidance : 0,
                Autowarp         = _ascentSettings.Autowarp,
                // what the attitude controller points in LimitedAttitudeTo (INERTIAL_COT)
                Axis             = (Core.Thrust.DifferentialThrottle ? VesselState.Forward : VesselState.ThrustAxis).WorldToV3Rotated(),
                TurnRate         = Vector3.Scale(Vessel.angularVelocity, new Vector3(1, 0, 1)).magnitude,
                AtmosphereRadius = MainBody.atmosphere ? MainBody.Radius + MainBody.RealMaxAtmosphereAltitude() : 0,
                SpoolingUp       = SpoolingUp(),
                NextStageFairing = Core.Staging.NextStageIsPayloadFairingOnly,
                // only unguided burns left: no solve is coming
                CoastSolved      = Core.PSGSimulation.VacuumCoastSolved || Core.PSGSimulation.State == OptimizerState.UNGUIDED_ONLY
            };
        }

        private bool SpoolingUp() => VesselState.ThrustCurrent < VesselState.ThrustMinimum * 0.98;

        // parts only leave the vessel in an ascent, so a part count that hasn't changed is the same parts
        private void UpdatePartIds()
        {
            if (Vessel == _partIdsVessel && Vessel.parts.Count == _partIdsCount)
                return;

            _partIdsVessel = Vessel;
            _partIdsCount  = Vessel.parts.Count;

            _partIds.Clear();
            foreach (Part part in Vessel.parts)
                _partIds.Add(part.persistentId);
        }

        // the transitions' part of the command, then the tick's
        private void Apply(in AscentCommand cmd)
        {
            // the forward RCS is asked for again each tick it is wanted (ApplyThrottle)
            _rcsForward = false;

            ApplyTransition(cmd);

            _ascentSettings.LimitingAoA = false;

            if (cmd.DriveAscentParts)
            {
                Core.Solarpanel.DriveForAscent();
                Core.AntennaControl.DriveForAscent();
            }

            if (cmd.AutostageLimit >= 0)
                Core.Staging.AutoStageLimitRequest(cmd.AutostageLimit, this);

            if (cmd.DrivePrelaunch)
                _prelaunchDone = _countdown.DrivePrelaunch(Status);

            ApplyWarp(cmd);

            ApplyAttitude(cmd);

            ApplyThrottle(cmd);

            UpdateStatus();

            switch (cmd.Staging)
            {
                case AscentStaging.STAGE:
                    Core.Staging.Stage();
                    break;
                case AscentStaging.IMMEDIATE:
                    Core.Staging.ImmediateStage();
                    break;
            }

            if (cmd.Spinup)
            {
                if (cmd.SpinupHoldOnly) Core.Spinup.AssertHold();
                else Core.Spinup.AssertStart();
                Core.Spinup.RollAngularVelocity = _ascentSettings.SpinupAngularVelocity;
            }
        }

        private void ApplyWarp(in AscentCommand cmd)
        {
            switch (cmd.Warp)
            {
                case AscentWarp.REALTIME:
                    Core.Warp.MinimumWarp();
                    break;
                case AscentWarp.PHYSICS:
                    // a warp to a UT goes on by itself until it is dropped
                    if (Core.Warp.warpToUT > 0)
                        Core.Warp.MinimumWarp();
                    else
                        Core.Warp.WarpPhysicsAtRate(PHYSICS_WARP_RATE);
                    break;
                case AscentWarp.TO_UT:
                    Core.Warp.AutopilotWarpToUT(cmd.WarpUT);
                    break;
            }
        }

        private void ApplyTransition(in AscentCommand cmd)
        {
            // a solve started during the coast still has it ahead, which would start it again
            if ((cmd.Events & AscentEvents.COAST_ENDED) != 0)
            {
                Core.PSGSimulation.CoastEnded();
                Core.PSGSimulation.MarkCoastDone();
            }

            // a solve started before the vessel was past a skipped coast still has it ahead
            if ((cmd.Events & AscentEvents.COAST_SKIPPED) != 0)
                Core.PSGSimulation.CoastSkipped();

            // a solve started before the coast plans the burn before it, so it must never arrive now
            if ((cmd.Events & AscentEvents.COAST_STARTED) != 0)
            {
                Core.PSGSimulation.CoastStarted();
                ThrustOff();
            }

            // a solve in progress would move the target that terminal guidance flies to
            if ((cmd.Events & AscentEvents.TERMINAL_STARTED) != 0)
                Core.PSGSimulation.TerminalStarted();

            if ((cmd.Messages & AscentMessages.RCS_COAST) != 0)
                ScreenMessages.PostScreenMessage(_rcsCoastMessage);
            if ((cmd.Messages & AscentMessages.RCS_TRIM) != 0)
                ScreenMessages.PostScreenMessage(_rcsTrimMessage);
            if ((cmd.Messages & AscentMessages.RCS_OFF) != 0)
                ScreenMessages.PostScreenMessage(_rcsOffMessage);

            // kept on through the RCS controller from the coast to the end of guidance (OnModuleDisabled), for the coast's ullage
            // and the TERMINAL_RCS trim, and given back then. Held at the coast's start even when the group is already on
            // (RCSGroupOn is only set when it is off): another holder's release would turn it off mid-coast.
            if (cmd.RCSGroupOn || (cmd.Events & AscentEvents.COAST_STARTED) != 0)
                Core.RCS.Users.Add(this);

            // a solve in progress is of no use now
            if ((cmd.Events & AscentEvents.FINISHED) != 0)
            {
                Core.PSGSimulation.GuidanceFinished();
                ThrustOff();
                Users.Clear(); // no user is left to keep it engaged
            }
        }

        private void ApplyAttitude(in AscentCommand cmd)
        {
            switch (cmd.Attitude)
            {
                case AscentAttitude.OFF:
                    Core.Attitude.SetAxisControl(false, false, false);
                    break;
                case AscentAttitude.VERTICAL:
                    // straight up, with the roll left free all the way up the vertical rise: force roll (TurnRoll) starts
                    // with the pitchover. Classic's climb roll and its altitude (VerticalRoll, RollAltitude) aren't PSG's.
                    Core.Attitude.AttitudeToVerticalLaunch(cmd.Heading, false, 0, this);
                    break;
                case AscentAttitude.PITCH_HEADING:
                    Core.Attitude.LimitedAttitudeTo(cmd.Heading, cmd.Pitch, _ascentSettings.ForceRoll, _ascentSettings.TurnRoll, ApplyAoALimiter,
                        this);
                    break;
                case AscentAttitude.INERTIAL:
                    Vector3d inertial = cmd.Direction.V3ToWorldRotated();
                    double ang = Vector3d.Angle(inertial, VesselState.Forward);
                    AscentStatusLevel severity = ang > 5 ? AscentStatusLevel.ERROR : ang > 1 ? AscentStatusLevel.WARNING : AscentStatusLevel.NORMAL;
                    Status.Set($"Stable Guidance: {ang:F}° deviation", severity);
                    Core.Attitude.LimitedAttitudeTo(inertial, _ascentSettings.ForceRoll, _ascentSettings.TurnRoll, ApplyAoALimiter, this);
                    break;
            }
        }

        private void ApplyThrottle(in AscentCommand cmd)
        {
            switch (cmd.Throttle)
            {
                case AscentThrottle.GUIDED:
                    // RO/RF: if we are spooling up engines, then flush the PID integrators to prevent windup
                    if (SpoolingUp())
                        Core.Attitude.Controller.Reset();

                    Core.Thrust.TargetThrottle = (float)cmd.ThrottleValue;
                    break;
                case AscentThrottle.OFF:
                    ThrustOff();
                    break;
                case AscentThrottle.RCS_FORWARD:
                    RCSOn();
                    break;
            }
        }

        // the status line of the states that say more than the guidance deviation (ApplyAttitude)
        private void UpdateStatus()
        {
            switch (State)
            {
                case PSGState.PRELAUNCH:
                    // off the pad it waits with the throttle off until there is a Solution (engaged in flight, or staged by hand
                    // before the first one): say what is missing
                    if (!IsGrounded())
                    {
                        if (Solution == null)
                            Status.Set("No guidance yet, throttle off. " +
                                PSGFeedback.OptimizerStateText(Core.PSGSimulation.State, Core.PSGSimulation.StateSeconds, true, false,
                                    Core.PSGSimulation.LastFailureMessage != null ? Core.PSGSimulation.Staleness : 0),
                                AscentStatusLevel.WARNING);
                        break;
                    }

                    // the countdown's prelaunch says what it is doing until it is done
                    if (!_prelaunchDone)
                        break;

                    // the first solve can take minutes on a slow machine: say so, or the pad looks stuck (the optimizer only
                    // starts late in a countdown)
                    if (Solution == null && Core.PSGSimulation.Enabled)
                        Status.Set(AwaitingComputing(_countdown.Active && _countdown.TMinus <= 0)); //"Awaiting liftoff: computing the ascent…"
                    else
                        Status.Set(Localizer.Format("#MechJeb_Ascent_status12")); //"Awaiting liftoff"
                    break;
                case PSGState.VERTICAL_ASCENT:
                    // the rise ends at the plan's speed at its top, which a vessel behind the plan reaches above the pitch
                    // start height
                    double dh = Math.Max(_ascentSettings.PitchStartHeight - VesselState.AltitudeBottom, 0);
                    Status.Set($"Vertical ascent {dh:F2}m to go");
                    break;
                // the path's pitch and heading at the vessel's speed (AscentStateMachine.Pitch, Heading)
                case PSGState.PITCHOVER:
                    Status.Set($"Pitchover {Pitch:F1}° at heading {Heading:F1}°");
                    break;
                // guidance takes over at the closed loop threshold past max Q, or at the plan's speed, whichever is first
                case PSGState.GRAVITY_TURN:
                    double q = VesselState.DynamicPressure, qGuidance = Core.PSGSimulation.QGuidance;
                    Status.Set(_machine.PastMaxQ
                        ? $"Gravity turn, Q {q:F0} Pa: guidance at {qGuidance:F0} Pa, or in {_machine.SpeedToHandover:F0} m/s"
                        : $"Gravity turn, Q {q:F0} Pa rising: guidance at {qGuidance:F0} Pa past max Q, or in " +
                        $"{_machine.SpeedToHandover:F0} m/s");
                    break;
                case PSGState.JETTISON:
                    if (Solution != null)
                        Status.Set($"Jettisoning stage {_machine.JettisonStage()}");
                    break;
            }
        }

        // We might have wonky transforms and have a tiny bit of fore RCS, so require at least 10% of the max RCS thrust to be in the
        // pointy direction (which should be "up" / y-axis per KSP/Unity semantics). VesselState counts the RCS thrust with the group
        // off too: an ascent flown with RCS off ends without the RCS trim, as it always has.
        private bool HasForwardRCS() =>
            Vessel.hasEnabledRCSModules() && VesselState.RCSThrustAvailable.Up > 0.1 * VesselState.RCSThrustAvailable.MaxMagnitude();

        // the same test as PSGSimulation's, so guidance and the optimizer agree about the pad
        private bool IsGrounded() => !Vessel.VesselOffGround();

        private bool LiftedOff() => Vessel.LiftedOff() && !Vessel.Landed;

        // Set by RCSOn for this tick: Drive writes the forward RCS command into the fly-by-wire state.  Writing Vessel.ctrlState
        // from OnFixedUpdate isn't enough: FlightInputHandler copies the player's input over it in its own FixedUpdate, so
        // depending on the script order the coast's ullage and the TERMINAL_RCS trim would not fire.
        private bool _rcsForward;

        private void RCSOn()
        {
            Core.Thrust.ThrustOff();
            _rcsForward = true;
        }

        public override void Drive(FlightCtrlState s)
        {
            if (_rcsForward)
                s.Z = -1.0F;
        }

        private void ThrustOff() => Core.Thrust.ThrustOff();

        private Vector3d ApplyAoALimiter(Vector3d desiredThrustVector)
        {
            double lim = Core.PSGSimulation.QAlphaLimit;
            if (lim <= 0)
                return desiredThrustVector;

            _ascentSettings.LimitingAoA = VesselState.DynamicPressure * Vector3.Angle(VesselState.SurfaceVelocity, desiredThrustVector) * UtilMath.Deg2Rad > lim;
            if (_ascentSettings.LimitingAoA)
            {
                _ascentSettings.CurrentMaxAoA = lim / VesselState.DynamicPressure * UtilMath.Rad2Deg;
                desiredThrustVector = MathExtensions.RotateTowards(VesselState.SurfaceVelocity, desiredThrustVector, (float)(_ascentSettings.CurrentMaxAoA * UtilMath.Deg2Rad), 1).normalized;
            }

            return desiredThrustVector;
        }

        /*
         * Solutions
         */

        /// <summary>Whether SetSolution takes a Solution now: in PRELAUNCH, BURNING and COASTING (AscentStateMachine.TakesSolution).</summary>
        public bool TakesSolution => _machine.TakesSolution;

        // guidance flies in SI units and MET seconds, so this takes a DeNormalized() Solution.  False if it was ignored
        // (TakesSolution).
        public bool SetSolution(Solution solution)
        {
            if (!_machine.SetSolution(solution))
                return false;

            if (solution.FromPad)
                PadSolution = solution;
            return true;
        }

        /// <summary>
        ///     Drops a Solution that no longer applies and goes back to waiting for one, in PRELAUNCH with the throttle off, which
        ///     runs the countdown's prelaunch again and holds T-0 until there is one. Only for use on the ground, the timed launch
        ///     buttons and kOS suffixes require a landed vessel. Does nothing while disabled.
        /// </summary>
        public void FlushSolution()
        {
            if (!Enabled)
                return;

            ResetGuidance();

            // T-0 holds from now: a countdown started this tick may tick before this autopilot does (UpdateCountdownGate)
            _countdown.SetLaunchHold(this, true);
        }

        /*
         * Status and drawing
         */

        // "Awaiting liftoff: computing the ascent, step 2 of 5 (1m 12s of at most 2m 00s, iteration 143)", or "Holding launch for guidance: …" once T-0 waits for
        // it, rebuilt only when the progress text or the hold changes
        private string AwaitingComputing(bool holding)
        {
            string? progress = Core.PSGSimulation.ProgressShort;
            if (_awaitingStatus == null || !ReferenceEquals(progress, _awaitingFrom) || holding != _awaitingHolding)
            {
                _awaitingFrom    = progress;
                _awaitingHolding = holding;
                _awaitingStatus  = (holding ? "Holding launch for guidance" : Localizer.Format("#MechJeb_Ascent_status12")) + //"Awaiting liftoff"
                    ": " + (progress ?? "computing the ascent…");
            }

            return _awaitingStatus;
        }

        // says why MechJeb can't fly the vessel while another mod has taken its controls; the string is rebuilt only when the lock
        // named changes
        private void SetLockStatus()
        {
            string? lockId = PSGFeedback.SteeringLockId();
            if (lockId != _lockStatusId || _lockStatus == null)
            {
                _lockStatusId = lockId;
                _lockStatus   = PSGFeedback.LockStatus(lockId);
            }

            Status.Set(_lockStatus, AscentStatusLevel.ERROR);
        }

        private readonly Orbit _finalOrbit = new Orbit();

        // the planned path, from the ground with the vertical rise to the end of guidance, in red, and the orbit it ends in, in yellow
        private void DrawOnMap(MapDrawings map)
        {
            if (!Enabled || !ShouldDrawTrajectory || Solution == null) return;

            const int SEGMENTS = 50;
            List<Vector3d> path = map.Line(MainBody, Color.red);
            double dt = (Solution.Tf - Solution.T0) / SEGMENTS;
            for (int i = 0; i <= SEGMENTS; i++)
                path.Add(Solution.R(Solution.T0 + dt * i).V3ToWorldRotated());

            Vector3d rf = Planetarium.fetch.rotation * Solution.R(Solution.Tf).ToVector3d().xzy;
            Vector3d vf = Planetarium.fetch.rotation * Solution.V(Solution.Tf).ToVector3d().xzy;

            // Tf is an MET, the orbit wants the UT of the end of the trajectory
            _finalOrbit.UpdateFromStateVectors(rf.xzy, vf.xzy, MainBody, VesselState.Time + Solution.Tgo(VesselState.MET));
            map.Orbit(_finalOrbit, Color.yellow);
        }
    }
}
