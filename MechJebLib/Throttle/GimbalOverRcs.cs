/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Throttle
{
    /// <summary>
    ///     "Gimbals before RCS": while the engines burn and their gimbals give far more pitch and yaw torque than the thrusters, the
    ///     attitude control leaves pitch and yaw to the gimbals.
    /// </summary>
    public static class GimbalOverRcs
    {
        /// <summary>The thrusters get pitch and yaw back above this many times the threshold.</summary>
        private const double RELEASE_FACTOR = 2;

        /// <summary>The gimbals give torque about an axis, and the thrusters less than threshold times it.</summary>
        public static bool OutTorques(double gimbal, double rcs, double threshold) => gimbal > 0 && rcs < gimbal * threshold;

        /// <summary>
        ///     Whether the thrusters leave pitch and yaw to the gimbals: while the engines burn and the gimbals out-torque the thrusters
        ///     about both x and z. Once set, it holds up to RELEASE_FACTOR times the threshold, so that it doesn't flicker as the thrust
        ///     changes. Off while the setting or the attitude control is off or another mod has taken the controls.
        /// </summary>
        /// <param name="previous">The last result.</param>
        /// <param name="rcsGimbalOnly">The "Gimbals before RCS" setting.</param>
        /// <param name="attitudeEnabled">The attitude controller is engaged.</param>
        /// <param name="deactivateControl">Another mod has taken MechJeb's controls.</param>
        /// <param name="thrustCurrent">The engines' thrust now.</param>
        /// <param name="gimbalX">The gimbals' torque about x.</param>
        /// <param name="rcsX">The torque the thrusters could give about x, with the RCS group off or their pitch and yaw off too.</param>
        /// <param name="gimbalZ">The gimbals' torque about z.</param>
        /// <param name="rcsZ">The torque the thrusters could give about z, as rcsX.</param>
        /// <param name="threshold">The fraction of the gimbals' torque under which the thrusters' torque leaves the axis to them.</param>
        public static bool GimbalOnly(bool previous, bool rcsGimbalOnly, bool attitudeEnabled, bool deactivateControl, double thrustCurrent,
            double gimbalX, double rcsX, double gimbalZ, double rcsZ, double threshold)
        {
            if (!rcsGimbalOnly || !attitudeEnabled || deactivateControl || thrustCurrent <= 0)
                return false;

            double limit = previous ? RELEASE_FACTOR * threshold : threshold;
            return OutTorques(gimbalX, rcsX, limit) && OutTorques(gimbalZ, rcsZ, limit);
        }
    }
}
