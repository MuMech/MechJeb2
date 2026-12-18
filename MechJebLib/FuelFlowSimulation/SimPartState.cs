/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.FuelFlowSimulation
{
    /// <summary>A part's state, as KSP's PartStates: the same members in the same order.</summary>
    public enum SimPartState
    {
        IDLE,
        ACTIVE,
        DEACTIVATED,
        DEAD,
        FAILED,
        PLACEMENT,
        CARGO
    }
}
