/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     Whether surfaces that the autopilot deploys leave the plane straight.  One of a pair may be missing, or set the other way.
    /// </summary>
    public static class Balance
    {
        /// <summary>The roll and yaw that they give may be this share of what the full command gives.</summary>
        private const double MOST_UNBALANCE = 0.1;

        /// <param name="aerodynamics">Of the craft.</param>
        /// <param name="air">In which it is looked at.</param>
        /// <param name="retracted">The position with the surfaces retracted.</param>
        /// <param name="addedMoment">What the surfaces add when they are deployed [kN m].</param>
        public static bool IsKept(IPlaneAerodynamics aerodynamics, in AirState air, Deployment retracted, V3 addedMoment)
        {
            aerodynamics.SettledLoads(air, V3.zero, retracted, out _, out V3 still);
            aerodynamics.SettledLoads(air, new V3(1, 0, 0), retracted, out _, out V3 rolling);
            aerodynamics.SettledLoads(air, new V3(0, 0, 1), retracted, out _, out V3 yawing);

            double fullRoll = Abs(rolling.x - still.x);
            double fullYaw = Abs(yawing.z - still.z);
            bool rolls = Abs(addedMoment.x) > MOST_UNBALANCE * fullRoll;
            bool yaws = Abs(addedMoment.z) > MOST_UNBALANCE * fullYaw;
            return !rolls && !yaws;
        }
    }
}
