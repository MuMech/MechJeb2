/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>What happens to a velocity over the ground of a round planet that turns.</summary>
    public static class GroundFrame
    {
        /// <summary>
        ///     The acceleration of a craft without forces, over the ground that turns with the planet: north, east, down [m/s²].
        /// </summary>
        /// <param name="latitude">[rad]</param>
        /// <param name="distance">From the planet's centre [m].</param>
        /// <param name="pull">Of the planet there [m/s²].</param>
        /// <param name="rotation">Of the planet, positive when it turns to the east [rad/s].</param>
        /// <param name="velocity">Over the ground: north, east, down.</param>
        public static V3 FreeAcceleration(double latitude, double distance, double pull, double rotation, V3 velocity)
        {
            V3 planetTurns = rotation * new V3(Cos(latitude), 0, -Sin(latitude));
            V3 awayFromTheAxis = new V3(-Sin(latitude), 0, -Cos(latitude));
            V3 centrifugal = rotation * rotation * distance * Cos(latitude) * awayFromTheAxis;
            V3 coriolis = -2 * V3.Cross(planetTurns, velocity);
            return pull * V3.down + centrifugal + coriolis;
        }

        /// <summary>
        ///     Sets what pulls the plane down and to the side.  Its other fields are set already.  A level path bends down with the
        ///     ground, and that takes some of the pull.
        /// </summary>
        public static void SetPull(ref PlaneState state, double latitude, double pull, double rotation)
        {
            double distance = state.PlanetRadius + state.Height;
            V3 free = FreeAcceleration(latitude, distance, pull, rotation, state.Velocity);
            double groundSpeedSquared = state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y;
            V3 right = V3.Cross(V3.down, state.Velocity).safeNormalized;

            state.Gravity  = free.z - groundSpeedSquared / distance;
            state.SidePull = V3.Dot(free, right);

            double seaLevelOverHere = distance / state.PlanetRadius;
            double pullAtSeaLevel = pull * seaLevelOverHere * seaLevelOverHere;
            V3 slowNearTheGround = FreeAcceleration(latitude, state.PlanetRadius, pullAtSeaLevel, rotation, V3.zero);
            state.GravityNearTheGround = slowNearTheGround.z;
        }
    }
}
