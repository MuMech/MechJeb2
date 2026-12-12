/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Throttle
{
    /// <summary>Auto-RCS ullaging with RealFuels: fires the RCS forward until the propellants are very stable.</summary>
    public static class UllageHold
    {
        /// <summary>The propellant stability over which an ignition cannot fail.</summary>
        public const double STABLE_ULLAGE = 0.996;

        /// <param name="throttle">The throttle requested this tick.</param>
        /// <param name="throttleLimit">The throttle limit of the limiters before the ullage hold.</param>
        /// <param name="autoRcsUllaging">The player's "Use RCS to ullage" setting.</param>
        /// <param name="u">The vessel's state.</param>
        public static UllageResult Decide(double throttle, double throttleLimit, bool autoRcsUllaging, in UllageInputs u)
        {
            // the stable-ullage returns below don't cover a vessel without RealFuels
            if (!u.RealFuelsLoaded)
                return default;

            if (!autoRcsUllaging || throttle <= 0 || throttleLimit <= 0)
                return default;

            if (!u.HasEnabledRcs)
                return default;

            bool stableUllage = u.LowestUllage >= STABLE_ULLAGE;

            // ullage may dramatically drop below stable (by as much as to 0.76 in a single tick) so
            // we cannot "detect" low ullage and compensate, but must apply RCS until thrust has come
            // up sufficiently.
            if (stableUllage && u.ThrustCurrent > u.RcsThrustUp)
                return default;

            // if desiredThrust is less than the RCS thrust then don't worry about ullage.  avoids RCS
            // being applied when the user is doing dribble throttle (unlikely with RF loaded, but possible).
            double desiredThrust = (u.ThrustAvailable - u.ThrustMinimum) * throttle + u.ThrustMinimum;

            if (stableUllage && desiredThrust < u.RcsThrustUp)
                return default;

            // limit the throttle only if we aren't already burning (don't waste ignitions)
            return new UllageResult { LimitToZero = u.LastThrottle <= 0 && !stableUllage, FireRcs = true };
        }
    }
}
