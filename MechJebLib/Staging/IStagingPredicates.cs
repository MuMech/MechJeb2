/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Staging
{
    /// <summary>
    ///     The questions <see cref="StagingDecision" /> asks about the vessel's parts. Each is asked only when the rule that
    ///     needs it is reached, so a provider computes its answers lazily. The stages are KSP's inverse stages: the current
    ///     stage, or the next one (current - 1).
    /// </summary>
    public interface IStagingPredicates
    {
        /// <summary>
        ///     A tick passes the stage limits: the active engines and burned resources are read again, and the answers that
        ///     depend on them (the drop of solids, the parts dropped in the next stage) are invalid.
        /// </summary>
        void BeginTick();

        /// <summary>The stage fires a decoupler that drops an engine or tank still running or idle.</summary>
        bool DecouplesActiveOrIdleEngineOrTank(int stage);

        /// <summary>The stage releases launch clamps.</summary>
        bool ReleasesClamps(int stage);

        /// <summary>
        ///     The stage lights an engine whose propellant is unsettled. Asked only of the next stage (the current stage - 1):
        ///     <see cref="SimVesselPredicates" /> knows the ullage of that stage's engines only, and checks the stage asked in
        ///     a Debug build.
        /// </summary>
        bool HasUnstableEngines(int stage);

        /// <summary>The vessel has an enabled RCS module, whether or not the RCS group is on.</summary>
        bool HasEnabledRcs();

        /// <summary>The stage fires a parachute that it doesn't also decouple.</summary>
        bool HasStayingChutes(int stage);

        /// <summary>An engine of this stage or an earlier one still has fuel.</summary>
        bool HasActiveEngines(int stage);

        /// <summary>The stage fires a chosen payload fairing.</summary>
        bool HasPayloadFairing(int stage);

        /// <summary>The stage fires chosen payload fairings and nothing else.</summary>
        bool IsPayloadFairingOnlyStage(int stage);

        /// <summary>The stage has engines.</summary>
        bool HasEngines(int stage);

        /// <summary>The stage fires a decoupler.</summary>
        bool FiresDecoupler(int stage);

        /// <summary>The burn time in seconds of the last stage with Δv, +∞ when it is unknown.</summary>
        double LastNonZeroDVStageBurnTime();

        /// <summary>The stage fires a decoupler that drops a dead engine or an empty tank.</summary>
        bool DecouplesDeactivatedEngineOrTank(int stage);

        /// <summary>An engine that stays on the vessel through the next stage is enabled but not ignited.</summary>
        bool AnyFailedEngines();
    }
}
