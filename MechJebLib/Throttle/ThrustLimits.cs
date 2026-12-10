/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Throttle
{
    /// <summary>The throttle limits the player set: which limiters are on, and their values.</summary>
    public struct ThrustLimits
    {
        public bool   LimitThrottle;
        public double MaxThrottle;
        public bool   LimitDynamicPressure;
        public double MaxDynamicPressure;
        public bool   LimitToPreventOverheats;
        public bool   LimitAcceleration;
        public double MaxAcceleration;
        public bool   ElectricThrottle;
        public double ElectricThrottleLo, ElectricThrottleHi;
        public bool   LimitToPreventFlameout;
        public bool   LimiterMinThrottle;
        public double MinThrottle;
        public bool   LimitToPreventUnstableIgnition;
        public bool   AutoRCSUllaging;
    }

    /// <summary>
    ///     The vessel's state the limiters read. A disabled limiter's inputs may be left at their defaults.
    /// </summary>
    public struct LimiterInputs
    {
        /// <summary>Dynamic pressure, Pa.</summary>
        public double DynamicPressure;

        /// <summary>The landing autopilot or the hoverslam brakes towards the ground: the dynamic pressure limit does not apply.</summary>
        public bool BrakingToLand;

        /// <summary>The hottest running engine's temperature over its maximum.</summary>
        public double MaxTempRatio;

        /// <summary>The acceleration at the throttle's lowest and highest settings, m/s².</summary>
        public double MinThrustAcceleration, MaxThrustAcceleration;

        public bool   ElectricEngineRunning;
        public double ElectricAmount, ElectricCapacity;

        /// <summary>The highest throttle the intakes' air allows.</summary>
        public double FlameoutThrottle;

        /// <summary>The lowest propellant stability of the running engines, 1 when stable.</summary>
        public double LowestUllage;
    }

    /// <summary>What the auto-RCS ullage hold reads.</summary>
    public struct UllageInputs
    {
        public bool RealFuelsLoaded;
        public bool HasEnabledRcs;

        /// <summary>The lowest propellant stability of the running engines, 1 when stable.</summary>
        public double LowestUllage;

        /// <summary>The forward thrust the RCS would give, whether the RCS group is on or not.</summary>
        public double RcsThrustUp;

        public double ThrustCurrent;
        public double ThrustAvailable;
        public double ThrustMinimum;

        /// <summary>The throttle applied on the last tick.</summary>
        public double LastThrottle;
    }

    public struct UllageResult
    {
        /// <summary>Hold the throttle at 0 while the RCS settles the propellants.</summary>
        public bool LimitToZero;

        /// <summary>Fire the RCS forward this tick.</summary>
        public bool FireRcs;
    }

    public struct LimiterResult
    {
        /// <summary>The throttle to apply, 0 to 1.</summary>
        public double Throttle;

        /// <summary>The throttle limit applied, transient limits (ullage, unstable ignition) included.</summary>
        public double ThrottleLimit;

        /// <summary>The limit without the transient ones, for burn time estimates.</summary>
        public double ThrottleFixedLimit;

        /// <summary>The limiter that cut the request, or NONE when the request is under the limit.</summary>
        public LimitMode Limiter;

        /// <summary>The unstable-ignition limiter holds the throttle at 0 this tick.</summary>
        public bool IgnitionPrevented;

        /// <summary>The ullage hold fires the RCS forward this tick.</summary>
        public bool UllageRcs;
    }
}
