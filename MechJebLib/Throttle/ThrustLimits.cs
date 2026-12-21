/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Throttle
{
    /// <summary>The throttle limits the player set: which limiters are on, and their values.</summary>
    public struct ThrustLimits
    {
        /// <summary>The throttle cap is on.</summary>
        public bool LimitThrottle;

        /// <summary>The throttle cap, 0 to 1.</summary>
        public double MaxThrottle;

        /// <summary>The dynamic pressure limit is on.</summary>
        public bool LimitDynamicPressure;

        /// <summary>The dynamic pressure the throttle comes down over, Pa; 0 or less is no limit.</summary>
        public double MaxDynamicPressure;

        /// <summary>The temperature limit is on: the throttle comes down as the hottest engine nears its maximum.</summary>
        public bool LimitToPreventOverheats;

        /// <summary>The acceleration limit is on.</summary>
        public bool LimitAcceleration;

        /// <summary>The acceleration the throttle is held to, m/s².</summary>
        public double MaxAcceleration;

        /// <summary>The electric charge limit is on: it applies while an electric engine runs.</summary>
        public bool ElectricThrottle;

        /// <summary>The electric charge limit's low mark: the throttle is 0 at or under it. A fraction of the vessel's capacity.</summary>
        public double ElectricThrottleLo;

        /// <summary>The electric charge limit's high mark: the throttle is 1 at or over it. A fraction of the vessel's capacity.</summary>
        public double ElectricThrottleHi;

        /// <summary>The flameout limit is on: the throttle is held to LimiterInputs.FlameoutThrottle.</summary>
        public bool LimitToPreventFlameout;

        /// <summary>The minimum throttle has authority over the other limiters that set a non-zero limit.</summary>
        public bool LimiterMinThrottle;

        /// <summary>The minimum throttle, 0 to 1.</summary>
        public double MinThrottle;

        /// <summary>The throttle is held at 0 while the engines' propellant is unstable.</summary>
        public bool LimitToPreventUnstableIgnition;

        /// <summary>The ullage hold is on: the RCS settles the propellants before the engines light.</summary>
        public bool AutoRCSUllaging;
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

        /// <summary>An electric engine is running: the electric charge limit applies only then.</summary>
        public bool ElectricEngineRunning;

        /// <summary>The electric charge left.</summary>
        public double ElectricAmount;

        /// <summary>The vessel's electric charge capacity.</summary>
        public double ElectricCapacity;

        /// <summary>The highest throttle the intakes' air allows.</summary>
        public double FlameoutThrottle;
    }

    /// <summary>What the auto-RCS ullage hold reads.</summary>
    public struct UllageInputs
    {
        /// <summary>RealFuels is loaded: the ullage hold applies only then.</summary>
        public bool RealFuelsLoaded;

        /// <summary>An RCS thruster is enabled. The ullage hold reads it only for a request and a limit over 0.</summary>
        public bool HasEnabledRcs;

        /// <summary>
        ///     The lowest propellant stability of the running engines, 1 when stable. The unstable-ignition limit reads it too:
        ///     its default of 0 is unstable, so set it whenever that limit or the ullage hold is on.
        /// </summary>
        public double LowestUllage;

        /// <summary>The forward thrust the RCS would give, whether the RCS group is on or not.</summary>
        public double RcsThrustUp;

        /// <summary>The engines' thrust now.</summary>
        public double ThrustCurrent;

        /// <summary>The thrust the engines can give at full throttle.</summary>
        public double ThrustAvailable;

        /// <summary>The thrust the engines give at their lowest throttle.</summary>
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
