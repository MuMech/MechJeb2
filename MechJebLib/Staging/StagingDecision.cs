/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Staging
{
    /// <summary>What the staging controller does on a tick.</summary>
    public enum StagingAction
    {
        /// <summary>Nothing is staged.</summary>
        NONE,

        /// <summary>The next stage is asked for (the stage timer, then the stage).</summary>
        STAGE,

        /// <summary>Nothing is staged, and the RCS is held for this tick to settle the next stage's propellant.</summary>
        HOLD_FOR_ULLAGE_RCS,

        /// <summary>Nothing is staged while the launch clamps hold: the attitude controller is reset against integral windup.</summary>
        HOLD_CLAMPS
    }

    /// <summary>The vessel's state on a tick, read once by the staging controller.</summary>
    public struct StagingInputs
    {
        /// <summary>KSP's current stage.</summary>
        public int CurrentStage;

        /// <summary>The vessel is on the pad and no stage has fired yet.</summary>
        public bool WaitingForFirstStaging;

        /// <summary>The highest stage limit an autopilot holds (PSG's coasts), 0 with none.</summary>
        public int ActiveModuleLimit;

        /// <summary>The game warps on rails: the vessel is packed.</summary>
        public bool OnRails;

        public bool   HasAtmosphere;
        public double DynamicPressure;
        public double AltitudeASL;
        public double AerothermalFlux;

        /// <summary>The magnitude of the thrust of the last frame.</summary>
        public double ThrustLastFrame;

        /// <summary>The magnitude of the thrust at full throttle.</summary>
        public double ThrustMaxThrottle;

        /// <summary>The RCS settles the propellant of unstable engines.</summary>
        public bool AutoRcsUllaging;

        public double LastThrottle;
    }

    /// <summary>
    ///     The staging controller's rules, asked in order on each tick; the first that applies decides. The part questions go
    ///     to the provider only when a rule reaches them, in the order of the rules and of each rule's conditions.
    /// </summary>
    public static class StagingDecision
    {
        public static StagingAction Decide<T>(ref T p, in StagingInputs i, in StagingRuleSettings r) where T : struct, IStagingPredicates
        {
            int stage = i.CurrentStage;
            int next  = stage - 1;

            if (HardLimitHolds(in i, in r))
                return StagingAction.NONE;

            // an autopilot's stage limit (PSG's coasts) lets through only a stage of payload fairings alone, once the fairing
            // conditions are met. Not on rails, where a coast can meet them: the vessel is packed, so the fairing waits for the
            // warp to end
            if (stage <= i.ActiveModuleLimit)
                return p.IsPayloadFairingOnlyStage(next) && !WaitingForFairing(ref p, in i, in r) && !i.OnRails
                    ? StagingAction.STAGE
                    : StagingAction.NONE;

            p.BeginTick();

            // don't decouple active or idle engines or tanks
            if (p.DecouplesActiveOrIdleEngineOrTank(next) && !p.ReleasesClamps(next))
                return StagingAction.NONE;

            // unstable ullage with RCS to settle it: hold, with the RCS
            if (p.HasUnstableEngines(next) && i.AutoRcsUllaging && p.HasEnabledRcs() && i.LastThrottle > 0)
                return StagingAction.HOLD_FOR_ULLAGE_RCS;

            // don't fire a stage that will activate a parachute, unless that parachute gets decoupled (checked before the
            // no-active-engines rule below, or a stage that runs dry in orbit fires the recovery chutes)
            if (p.HasStayingChutes(next))
                return StagingAction.NONE;

            // always stage if we have no active engines
            if (!p.HasActiveEngines(stage))
                return StagingAction.STAGE;

            // only fire a stage with payload fairings if the dynamic pressure, altitude, and aerothermal flux conditions are
            // respected: whatever else the stage drops waits with them, the dead engines and tanks below included
            if (WaitingForFairing(ref p, in i, in r))
                return StagingAction.NONE;

            // prevent staging when the current stage has active engines and the next stage has any engines (but not decouplers
            // or clamps)
            if (r.HotStaging && p.HasEngines(next) && !p.FiresDecoupler(next) && !p.ReleasesClamps(next) &&
                p.LastNonZeroDVStageBurnTime() > r.HotStagingLeadTime)
                return StagingAction.NONE;

            // always drop deactivated engines or tanks
            if (p.DecouplesDeactivatedEngineOrTank(next))
                return StagingAction.STAGE;

            // only release launch clamps at nearly full thrust and with no failed engines. The thrust is the whole thrust, not
            // its part along the control forward, and no thrust at all holds the clamps
            bool lowThrust = i.ThrustMaxThrottle <= 0 || i.ThrustLastFrame / i.ThrustMaxThrottle < r.ClampAutoStageThrustPct;
            if ((lowThrust || p.AnyFailedEngines()) && p.ReleasesClamps(next))
                return StagingAction.HOLD_CLAMPS;

            return StagingAction.STAGE;
        }

        /// <summary>
        ///     The hard limits on staging: nothing is staged before the first stage fires, at stage 0 or at the autostage limit.
        ///     <see cref="Decide{T}" /> then returns <see cref="StagingAction.NONE" /> before any part question, so a caller can
        ///     skip refreshing the part facts on those ticks.
        /// </summary>
        public static bool HardLimitHolds(in StagingInputs i, in StagingRuleSettings r) =>
            HardLimitHolds(i.WaitingForFirstStaging, i.CurrentStage, r.AutostageLimit);

        /// <summary>
        ///     <see cref="HardLimitHolds(in StagingInputs, in StagingRuleSettings)" /> from the three values it reads, for a
        ///     caller that reads the other inputs and rules only past the hard limits.
        /// </summary>
        public static bool HardLimitHolds(bool waitingForFirstStaging, int currentStage, int autostageLimit) =>
            waitingForFirstStaging || currentStage <= 0 || currentStage <= autostageLimit;

        /// <summary>
        ///     The next stage fires a chosen payload fairing and a fairing condition isn't met yet. The conditions protect the
        ///     payload from the air, so they apply only on a body with an atmosphere; each can be switched off. In
        ///     <see cref="Decide{T}" /> the no-active-engines rule runs before them and stages a fairing whatever they say (with
        ///     no thrust, the next engines come first), and an autopilot's stage limit (PSG's coasts) returns before that rule.
        /// </summary>
        public static bool WaitingForFairing<T>(ref T p, in StagingInputs i, in StagingRuleSettings r) where T : struct, IStagingPredicates
        {
            if (!p.HasPayloadFairing(i.CurrentStage - 1) || !i.HasAtmosphere)
                return false;

            if (r.FairingMaxDynamicPressureEnabled && i.DynamicPressure > r.FairingMaxDynamicPressure)
                return true;

            if (r.FairingMinAltitudeEnabled && i.AltitudeASL < r.FairingMinAltitude)
                return true;

            if (r.FairingMaxAerothermalFluxEnabled && i.AerothermalFlux > r.FairingMaxAerothermalFlux)
                return true;

            return false;
        }
    }
}
