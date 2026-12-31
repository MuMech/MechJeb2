/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;

namespace MechJebLib.Planes.Paths
{
    /// <summary>A path that a plane follows, for those who look at the ground on it.</summary>
    public interface IPathAhead
    {
        /// <summary>The place on the path this far ahead of the plane, or null past its end.</summary>
        /// <param name="place">Of the plane.</param>
        /// <param name="distance">From the planet's centre to the plane [m].</param>
        /// <param name="ahead">[m]</param>
        V3? PlaceAhead(V3 place, double distance, double ahead);
    }
}
