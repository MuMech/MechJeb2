/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Throttle
{
    /// <summary>The limiter that sets the throttle limit.</summary>
    // MechJebModuleThrustController.LimitMode lists the same names in the same order: the module casts one to the other
    public enum LimitMode
    {
        NONE, TEMPERATURE, FLAMEOUT, ACCELERATION, THROTTLE, DYNAMIC_PRESSURE, MIN_THROTTLE, ELECTRIC, UNSTABLE_IGNITION,
        AUTO_RCS_ULLAGE
    }
}
