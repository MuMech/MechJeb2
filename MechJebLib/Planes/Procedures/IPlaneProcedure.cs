/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Procedures
{
    /// <summary>Something a plane flies in several steps, such as a route or a landing.  It gives the autopilot its targets.</summary>
    public interface IPlaneProcedure
    {
        /// <summary>
        ///     Changes the targets for this physics step, just before the autopilot flies to them.  They hold what the player chose,
        ///     and a procedure leaves alone what isn't its own.
        /// </summary>
        void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets);

        /// <summary>Gear, brakes and the like after the last update, or null when the procedure leaves them alone.</summary>
        PlaneConfiguration? Configuration { get; }

        /// <summary>
        ///     The plane is about to touch the ground, or on it.  There the player's hands end the flight of the autopilot, and
        ///     don't pause it.
        /// </summary>
        bool IsNearTheGround { get; }

        /// <summary>The player flew for a moment, so the plane may be off its path: go on from where it is at the next update.</summary>
        void Restart();
    }
}
