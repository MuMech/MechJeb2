/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;

namespace MechJebLib.Throttle
{
    /// <summary>What the physics tick's request step reads.</summary>
    public struct ThrustRequestInputs
    {
        /// <summary>The speed hold's inputs (the Translatron's modes and Kill H/S).</summary>
        public SpeedHoldInputs SpeedHold;

        /// <summary>An autopilot drives the throttle: the request is the target throttle, otherwise the player's.</summary>
        public bool Driving;

        /// <summary>The target throttle the controller holds, set by an autopilot; the speed hold replaces it while it is active.</summary>
        public double TargetThrottle;

        /// <summary>The player's throttle, as the tick starts.</summary>
        public double PlayerThrottle;

        /// <summary>The throttle stays at 0 whatever is asked (the PANIC abort until its decouplers have fired).</summary>
        public bool PanicCut;
    }

    /// <summary>The physics tick's request: the speed hold's result and the throttle asked of the limiters.</summary>
    public struct ThrustRequest
    {
        /// <summary>The speed hold's result: whether it set the target, and the attitude it asks for.</summary>
        public SpeedHoldResult SpeedHold;

        /// <summary>The target throttle after the speed hold: its throttle while it is active, the input's otherwise.</summary>
        public double TargetThrottle;

        /// <summary>The throttle requested of the limiters: the target or the player's, 0 on the panic cut, a NaN request 0.</summary>
        public double RequestedThrottle;
    }

    /// <summary>Everything the physics tick reads, for DriveStep: the request's inputs and the limiters'.</summary>
    public struct ThrustDriveInputs
    {
        public ThrustRequestInputs Request;
        public LimiterInputs       Limiter;
        public UllageInputs        Ullage;
        public ThrustLimits        Limits;
    }

    /// <summary>The thrust controller's decisions for a physics tick, from DriveStep.</summary>
    public struct ThrustDriveCommand
    {
        public ThrustRequest Request;

        /// <summary>The limiters' result: the throttle to apply, the limits, the limiter, the ullage hold and the ignition cut.</summary>
        public LimiterResult Limits;
    }

    /// <summary>What the frame's UpdateStep reads (see GimbalOverRcs.GimbalOnly for the latch's arguments).</summary>
    public struct ThrustUpdateInputs
    {
        /// <summary>The throttle applied on the last tick: the speed hold's reset starts from it.</summary>
        public double LastThrottle;

        /// <summary>The "Gimbals before RCS" setting.</summary>
        public bool RcsGimbalOnly;

        /// <summary>The attitude controller is engaged.</summary>
        public bool AttitudeEnabled;

        /// <summary>Another mod has taken the controls.</summary>
        public bool DeactivateControl;

        /// <summary>The engines' thrust now.</summary>
        public double CurrentThrust;

        /// <summary>The gimbals' torque about x.</summary>
        public double GimbalX;

        /// <summary>The torque the thrusters could give about x, with the RCS group off or their pitch and yaw off too.</summary>
        public double RcsX;

        /// <summary>The gimbals' torque about z.</summary>
        public double GimbalZ;

        /// <summary>The torque the thrusters could give about z, as RcsX.</summary>
        public double RcsZ;

        /// <summary>The fraction of the gimbals' torque under which the thrusters' torque leaves the axis to them.</summary>
        public double Threshold;
    }

    /// <summary>The thrust controller's decisions for a frame.</summary>
    public struct ThrustUpdateCommand
    {
        /// <summary>The speed hold was reset for a mode change.</summary>
        public bool ResetDone;

        /// <summary>"Gimbals before RCS": the thrusters leave pitch and yaw to the gimbals.</summary>
        public bool GimbalOnly;
    }

    /// <summary>
    ///     The thrust controller's decisions: the speed hold, the limiters, the differential throttle and the "Gimbals before RCS" latch.
    ///     The physics tick is two steps, RequestStep then LimitStep, so that a caller can gather the limiters' inputs knowing the request
    ///     (a caller that gathers an input only for a request over 0, such as whether an RCS thruster is enabled); the fixed update is
    ///     FixedStep and the frame UpdateStep. The caller gathers the vessel's state and applies the results. The flameout throttle is an
    ///     input, computed by the caller with IntakePlanner, because the intake toggles are the caller's side effects.
    /// </summary>
    public sealed class ThrustController
    {
        /// <summary>The Translatron's modes and Kill H/S.</summary>
        public SpeedHold SpeedHold { get; } = new SpeedHold();

        /// <summary>The differential throttle's solver.</summary>
        public DifferentialThrottle Differential { get; } = new DifferentialThrottle();

        /// <summary>A mode change waits for the next UpdateStep to reset the speed hold.</summary>
        public bool ResetPending { get; private set; }

        /// <summary>The "Gimbals before RCS" latch of the last UpdateStep.</summary>
        public bool GimbalOnly { get; private set; }

        /// <summary>The speed hold's mode changed: the next UpdateStep resets it.</summary>
        public void ModeChanged() => ResetPending = true;

        /// <summary>
        ///     The physics tick's first step: the speed hold, then the request (the target throttle when an autopilot drives, the player's
        ///     otherwise, 0 on the panic cut, 0 for NaN). The speed hold runs every tick, driving or not.
        /// </summary>
        public ThrustRequest RequestStep(in ThrustRequestInputs i)
        {
            var r = new ThrustRequest { SpeedHold = SpeedHold.Step(i.SpeedHold), TargetThrottle = i.TargetThrottle };

            if (r.SpeedHold.Active)
                r.TargetThrottle = r.SpeedHold.TargetThrottle;

            double requested = i.Driving ? r.TargetThrottle : i.PlayerThrottle;

            if (i.PanicCut)
                requested = 0;

            r.RequestedThrottle = double.IsNaN(requested) ? 0 : requested;
            return r;
        }

        /// <summary>The physics tick's second step: the limiters on the requested throttle (see ThrottleLimiters.Apply).</summary>
        public LimiterResult LimitStep(double requested, in LimiterInputs inputs, in UllageInputs ullage, in ThrustLimits limits) =>
            ThrottleLimiters.Apply(requested, inputs, ullage, limits);

        /// <summary>
        ///     RequestStep then LimitStep, for a caller that has every input before the tick. The limiters' inputs are all read whatever the
        ///     request, so a caller that gathers an input only for a request over 0 calls the two steps itself.
        /// </summary>
        public ThrustDriveCommand DriveStep(in ThrustDriveInputs i)
        {
            var c = new ThrustDriveCommand { Request = RequestStep(i.Request) };
            c.Limits = LimitStep(c.Request.RequestedThrottle, i.Limiter, i.Ullage, i.Limits);
            return c;
        }

        /// <summary>The fixed update: the differential throttle's solve (see DifferentialThrottle.Solve).</summary>
        public DifferentialThrottleStatus FixedStep(IReadOnlyList<DiffEngine> engines, V3 demandedTorque, double mainThrottle, double[] ratios) =>
            Differential.Solve(engines, demandedTorque, mainThrottle, ratios);

        /// <summary>
        ///     The frame: the speed hold's reset after a mode change, from the last throttle, and the "Gimbals before RCS" latch.
        /// </summary>
        public ThrustUpdateCommand UpdateStep(in ThrustUpdateInputs i)
        {
            var c = new ThrustUpdateCommand();

            if (ResetPending)
            {
                SpeedHold.Reset(i.LastThrottle);
                ResetPending = false;
                c.ResetDone  = true;
            }

            GimbalOnly = GimbalOverRcs.GimbalOnly(GimbalOnly, i.RcsGimbalOnly, i.AttitudeEnabled, i.DeactivateControl, i.CurrentThrust, i.GimbalX,
                i.RcsX, i.GimbalZ, i.RcsZ, i.Threshold);
            c.GimbalOnly = GimbalOnly;

            return c;
        }
    }
}
