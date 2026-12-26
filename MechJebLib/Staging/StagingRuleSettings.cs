/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Staging
{
    /// <summary>
    ///     The rules autostaging stages by, as plain values: the staging controller's settings, or an autopilot's own set, read
    ///     once per tick.
    /// </summary>
    public struct StagingRuleSettings
    {
        /// <summary>Autostaging stops at this stage: no stage at or below it is fired.</summary>
        public int AutostageLimit;

        /// <summary>Seconds a stage must be asked for, every tick, before it is fired.</summary>
        public double AutostagePreDelay;

        /// <summary>Seconds after a stage that fired a decoupler before the next stage may be asked for.</summary>
        public double AutostagePostDelay;

        public bool   FairingMaxDynamicPressureEnabled;
        public double FairingMaxDynamicPressure;
        public bool   FairingMinAltitudeEnabled;
        public double FairingMinAltitude;
        public bool   FairingMaxAerothermalFluxEnabled;
        public double FairingMaxAerothermalFlux;

        /// <summary>Fraction of the available thrust before the launch clamps are released (0.99 == 99 %).</summary>
        public double ClampAutoStageThrustPct;

        public bool   HotStaging;
        public double HotStagingLeadTime;
        public bool   DropSolids;

        /// <summary>Fraction of the whole rocket's TWR a booster stack must drop to before the solids go (0.50 == 50 %).</summary>
        public double DropSolidsTwrPct;
    }
}
