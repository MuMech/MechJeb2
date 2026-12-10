/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;

namespace MechJebLib.Throttle
{
    /// <summary>What the thrust controller's physics tick reads.</summary>
    public struct ThrustDriveInputs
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

        public LimiterInputs Limiter;
        public UllageInputs  Ullage;
        public ThrustLimits  Limits;
    }

    /// <summary>The thrust controller's decisions for a physics tick.</summary>
    public struct ThrustDriveCommand
    {
        /// <summary>The speed hold's result: whether it set the target, and the attitude it asks for.</summary>
        public SpeedHoldResult SpeedHold;

        /// <summary>The target throttle after the speed hold: its throttle while it is active, the input's otherwise.</summary>
        public double TargetThrottle;

        /// <summary>The limiters' result: the throttle to apply, the limits, the limiter, the ullage hold and the ignition cut.</summary>
        public LimiterResult Limits;

        /// <summary>The throttle requested of the limiters: the target or the player's, 0 on the panic cut, a NaN request 0.</summary>
        public double RequestedThrottle;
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
    ///     The thrust controller's decisions: the speed hold, the limiters, the differential throttle and the "Gimbals before RCS" latch,
    ///     one entry point for each of the module's physics tick (DriveStep), its fixed update (FixedStep) and its frame (UpdateStep). The
    ///     caller gathers the vessel's state and applies the results.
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
        ///     The physics tick: the speed hold, then the request (the target throttle when an autopilot drives, the player's otherwise,
        ///     0 on the panic cut, 0 for NaN), then the limiters on it. The speed hold runs every tick, driving or not.
        /// </summary>
        public ThrustDriveCommand DriveStep(in ThrustDriveInputs i)
        {
            var c = new ThrustDriveCommand { SpeedHold = SpeedHold.Step(i.SpeedHold), TargetThrottle = i.TargetThrottle };

            if (c.SpeedHold.Active)
                c.TargetThrottle = c.SpeedHold.TargetThrottle;

            double requested = i.Driving ? c.TargetThrottle : i.PlayerThrottle;

            if (i.PanicCut)
                requested = 0;

            c.RequestedThrottle = double.IsNaN(requested) ? 0 : requested;
            c.Limits            = ThrottleLimiters.Apply(c.RequestedThrottle, i.Limiter, i.Ullage, i.Limits);

            return c;
        }

        /// <summary>The fixed update: the differential throttle's solve (see DifferentialThrottle.Solve).</summary>
        public DifferentialThrottleStatus FixedStep(IReadOnlyList<DiffEngine> engines, V3 demandedTorque, double mainThrottle, double[] ratios) =>
            Differential.Solve(engines, demandedTorque, mainThrottle, ratios);

        /// <summary>
        ///     The frame: the speed hold's reset after a mode change, from the last throttle, and the "Gimbals before RCS" latch (see
        ///     GimbalOverRcs.GimbalOnly for the arguments).
        /// </summary>
        public ThrustUpdateCommand UpdateStep(double lastThrottle, bool rcsGimbalOnly, bool attitudeEnabled, bool deactivateControl,
            double thrustCurrent, double gimbalX, double rcsX, double gimbalZ, double rcsZ, double threshold)
        {
            var c = new ThrustUpdateCommand();

            if (ResetPending)
            {
                SpeedHold.Reset(lastThrottle);
                ResetPending = false;
                c.ResetDone  = true;
            }

            GimbalOnly = GimbalOverRcs.GimbalOnly(GimbalOnly, rcsGimbalOnly, attitudeEnabled, deactivateControl, thrustCurrent, gimbalX, rcsX,
                gimbalZ, rcsZ, threshold);
            c.GimbalOnly = GimbalOnly;

            return c;
        }
    }
}
