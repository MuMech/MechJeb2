/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.Throttle
{
    /// <summary>The thrust controller's throttle limiters, applied to the throttle requested each tick.</summary>
    public static class ThrottleLimiters
    {
        /// <summary>
        ///     Applies the limiters to the requested throttle: the player's throttle cap, dynamic pressure, temperature, acceleration,
        ///     electric charge, jet flameout, the minimum throttle's authority over them, the ullage hold and the unstable-ignition cut.
        ///     A NaN limit loses every comparison and is skipped; a NaN request is 0.
        ///     The limits are held as floats, the type of the throttle and of the limits a KSP caller stores: each computed limit is
        ///     rounded to float before it is compared, and the throttle cap and the minimum throttle are compared as given and
        ///     stored rounded to float. The label then follows the float values: a limit whose float is 1 is skipped, and of two
        ///     limits with the same float the first keeps the label.
        /// </summary>
        public static LimiterResult Apply(double requested, in LimiterInputs inputs, in UllageInputs ullage, in ThrustLimits limits)
        {
            // before any comparison or Min, which turn a NaN request into the throttle limit (often full throttle)
            double throttle = double.IsNaN(requested) ? 0 : requested;

            var r = new LimiterResult { ThrottleLimit = 1, ThrottleFixedLimit = 1, Limiter = LimitMode.NONE };

            if (limits.LimitThrottle)
            {
                if (limits.MaxThrottle < r.ThrottleLimit)
                    SetFixedLimit(ref r, (float)limits.MaxThrottle, LimitMode.THROTTLE);
            }

            if (limits.LimitDynamicPressure && !inputs.BrakingToLand)
            {
                double limit = (float)DynamicPressureThrottle(inputs.DynamicPressure, limits.MaxDynamicPressure);
                if (limit < r.ThrottleLimit)
                    SetFixedLimit(ref r, limit, LimitMode.DYNAMIC_PRESSURE);
            }

            if (limits.LimitToPreventOverheats)
            {
                double limit = (float)TemperatureThrottle(inputs.MaxTempRatio);
                if (limit < r.ThrottleLimit)
                    SetFixedLimit(ref r, limit, LimitMode.TEMPERATURE);
            }

            if (limits.LimitAcceleration)
            {
                double limit = (float)AccelerationThrottle(limits.MaxAcceleration, inputs.MinThrustAcceleration,
                    inputs.MaxThrustAcceleration);
                if (limit < r.ThrottleLimit)
                    SetFixedLimit(ref r, limit, LimitMode.ACCELERATION);
            }

            if (limits.ElectricThrottle && inputs.ElectricEngineRunning)
            {
                double limit = (float)ElectricThrottle(inputs.ElectricAmount, inputs.ElectricCapacity, limits.ElectricThrottleLo,
                    limits.ElectricThrottleHi);
                if (limit < r.ThrottleLimit)
                    SetFixedLimit(ref r, limit, LimitMode.ELECTRIC);
            }

            if (limits.LimitToPreventFlameout)
            {
                double limit = (float)inputs.FlameoutThrottle;
                if (limit < r.ThrottleLimit)
                    SetFixedLimit(ref r, limit, LimitMode.FLAMEOUT);
            }

            // Any limiters which can limit to non-zero values must come before this, any
            // limiters (like ullage) which enforce zero throttle should come after.  The
            // minThrottle setting has authority over any other limiter that sets non-zero throttle.
            if (limits.LimiterMinThrottle && r.Limiter != LimitMode.NONE)
            {
                if (limits.MinThrottle > r.ThrottleFixedLimit)
                    SetFixedLimit(ref r, (float)limits.MinThrottle, LimitMode.MIN_THROTTLE);

                if (limits.MinThrottle > r.ThrottleLimit)
                    SetTempLimit(ref r, (float)limits.MinThrottle, LimitMode.MIN_THROTTLE);
            }

            UllageResult hold = UllageHold.Decide(throttle, r.ThrottleLimit, limits.AutoRCSUllaging, ullage);
            if (hold.LimitToZero)
                SetTempLimit(ref r, 0, LimitMode.AUTO_RCS_ULLAGE);
            r.UllageRcs = hold.FireRcs;

            // prevent ignition if there is any chance of failure
            r.IgnitionPrevented = limits.LimitToPreventUnstableIgnition && throttle > 0 && r.ThrottleLimit > 0 &&
                                  ullage.LowestUllage < UllageHold.STABLE_ULLAGE;
            if (r.IgnitionPrevented)
                SetTempLimit(ref r, 0, LimitMode.UNSTABLE_IGNITION);

            if (double.IsNaN(r.ThrottleLimit)) r.ThrottleLimit = 1;
            r.ThrottleLimit = Clamp01(r.ThrottleLimit);

            // the fixed limit is not applied: the applied limit is always the lower one, and the fixed one is for consumers like the
            // node executor, which compute the acceleration and the burn time from it
            if (double.IsNaN(r.ThrottleFixedLimit)) r.ThrottleFixedLimit = 1;
            r.ThrottleFixedLimit = Clamp01(r.ThrottleFixedLimit);

            if (throttle < r.ThrottleLimit) r.Limiter = LimitMode.NONE;

            throttle   = throttle < r.ThrottleLimit ? throttle : r.ThrottleLimit;
            r.Throttle = Clamp01(throttle);

            return r;
        }

        // A limit which is "temporary" or "conditional" (ullage status, which will change very soon). It is often zero, which would
        // give consumers like the node executor a zero acceleration and an infinite burn time, so it sets only the applied limit.
        private static void SetTempLimit(ref LimiterResult r, double limit, LimitMode mode)
        {
            r.ThrottleLimit = limit;
            r.Limiter       = mode;
        }

        // A limit which is not temporary (like the throttle cap the player sets): it sets the fixed limit, and the applied one when lower.
        private static void SetFixedLimit(ref LimiterResult r, double limit, LimitMode mode)
        {
            if (r.ThrottleLimit > limit)
                r.ThrottleLimit = limit;

            r.ThrottleFixedLimit = limit;
            r.Limiter            = mode;
        }

        /// <summary>A throttle that comes down fast once the dynamic pressure is over the maximum.</summary>
        /// <param name="q">Dynamic pressure, Pa.</param>
        /// <param name="maxQ">The maximum, Pa; 0 or less is no limit.</param>
        public static double DynamicPressureThrottle(double q, double maxQ)
        {
            if (maxQ <= 0) return 1.0;

            double pressureRatio = q / maxQ;

            if (pressureRatio < 1.0) return 1.0; //full throttle if under maximum dynamic pressure

            //throttle down quickly as we exceed maximum dynamic pressure:
            const double FALLOFF = 15.0;
            return Clamp(1.0 - FALLOFF * (pressureRatio - 1.0), 0.0, 1.0);
        }

        /// <summary>A throttle that comes down as the hottest running engine nears its maximum temperature.</summary>
        /// <param name="maxTempRatio">The hottest running engine's temperature over its maximum.</param>
        public static double TemperatureThrottle(double maxTempRatio)
        {
            //reduce throttle as the max temp. ratio approaches 1 within the safety margin; the margin is the float 0.05f, 0.0500000007
            const double TEMP_SAFETY_MARGIN = 0.05f;
            if (maxTempRatio < 1 - TEMP_SAFETY_MARGIN) return 1.0;
            return (1 - maxTempRatio) / TEMP_SAFETY_MARGIN;
        }

        // The lowest throttle the acceleration limit gives: at 0 a RealFuels engine shuts down and spends an ignition, so a limit under
        // the engines' minimum thrust keeps them at their minimum instead (a stock engine gives its minimum thrust at 0 as well).
        // The float 0.01f, 0.0099999998: the module's requests are floats, and ThrustForDv's lowest is 0.01f, which this equals
        private const double MIN_ACCELERATION_LIMITED_THROTTLE = 0.01f;

        /// <summary>The throttle that gives an acceleration of maxAccel.</summary>
        /// <param name="maxAccel">The acceleration limit, m/s².</param>
        /// <param name="minThrustAccel">The acceleration at the throttle's lowest setting, m/s².</param>
        /// <param name="maxThrustAccel">The acceleration at full throttle, m/s².</param>
        public static double AccelerationThrottle(double maxAccel, double minThrustAccel, double maxThrustAccel)
        {
            double range = maxThrustAccel - minThrustAccel;

            // no throttle range (throttle-locked SRBs, engines that can't throttle): the throttle can only shut them down, so it is not limited
            if (range <= 0)
                return 1;

            double throttleForMaxAccel = (maxAccel - minThrustAccel) / range;
            return Clamp(throttleForMaxAccel, MIN_ACCELERATION_LIMITED_THROTTLE, 1);
        }

        /// <summary>A throttle that comes down from 1 to 0 as the electric charge goes from the high mark to the low one.</summary>
        /// <param name="amount">The electric charge left.</param>
        /// <param name="capacity">The vessel's electric charge capacity.</param>
        /// <param name="lo">The low mark, a fraction of the capacity.</param>
        /// <param name="hi">The high mark, a fraction of the capacity.</param>
        public static double ElectricThrottle(double amount, double capacity, double lo, double hi)
        {
            double lowJuice  = capacity * lo;
            double highJuice = capacity * hi;

            if (amount <= lowJuice)
                return 0;
            if (amount >= highJuice)
                return 1;
            // Avoid divide by zero
            if (Math.Abs(highJuice - lowJuice) < 0.01)
                return 1;
            return Clamp((amount - lowJuice) / (highJuice - lowJuice), 0, 1);
        }
    }
}
