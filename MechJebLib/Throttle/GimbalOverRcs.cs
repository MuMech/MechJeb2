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
        /// <summary>The gimbals give torque about an axis, and the thrusters less than threshold times it.</summary>
        public static bool OutTorques(double gimbal, double rcs, double threshold) => gimbal > 0 && rcs < gimbal * threshold;

        /// <summary>
        ///     Whether the thrusters leave pitch and yaw to the gimbals. Set once the gimbals out-torque the thrusters about both x and z,
        ///     kept until the engines stop (with the thrusters' pitch and yaw off, their torque reads 0), and off while the setting or the
        ///     attitude control is off or another mod has taken the controls.
        /// </summary>
        /// <param name="previous">The last result.</param>
        /// <param name="rcsGimbalOnly">The "Gimbals before RCS" setting.</param>
        /// <param name="attitudeEnabled">The attitude controller is engaged.</param>
        /// <param name="deactivateControl">Another mod has taken MechJeb's controls.</param>
        /// <param name="thrustCurrent">The engines' thrust now.</param>
        /// <param name="gimbalX">The gimbals' torque about x.</param>
        /// <param name="rcsX">The thrusters' torque about x.</param>
        /// <param name="gimbalZ">The gimbals' torque about z.</param>
        /// <param name="rcsZ">The thrusters' torque about z.</param>
        /// <param name="threshold">The fraction of the gimbals' torque under which the thrusters' torque leaves the axis to them.</param>
        public static bool GimbalOnly(bool previous, bool rcsGimbalOnly, bool attitudeEnabled, bool deactivateControl, double thrustCurrent,
            double gimbalX, double rcsX, double gimbalZ, double rcsZ, double threshold) =>
            rcsGimbalOnly && attitudeEnabled && !deactivateControl && thrustCurrent > 0 &&
            (previous || (OutTorques(gimbalX, rcsX, threshold) && OutTorques(gimbalZ, rcsZ, threshold)));
    }
}
