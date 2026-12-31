/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>Whether a landing can count on the engine.</summary>
    public static class EngineRule
    {
        /// <summary>
        ///     A plane that goes around has to climb by this share of its way, at full thrust with its gear and flaps out.  Real planes
        ///     must show a little less in a landing that is broken off: 3.2 % for airliners (CS-25.119) and 3.3 % for small planes
        ///     (CS-23.77).
        /// </summary>
        public const double LEAST_CLIMB = 0.04;

        /// <summary>The plane climbs well enough with its gear down, see <see cref="SteadyClimb" />.</summary>
        /// <param name="state"></param>
        /// <param name="table">For the plane with its flaps as they are for the landing.</param>
        /// <param name="speed">At which it climbs away, an equivalent airspeed [m/s].</param>
        public static bool CanClimb(in PlaneState state, GlideTable table, double speed) => SteadyClimb(state, table, speed) >= LEAST_CLIMB;

        /// <summary>
        ///     How far the plane climbs for each metre of its way, at full thrust and a steady speed, with its gear down.  Below 0 it
        ///     sinks.  Its present throttle and climb don't matter, so the answer stays the same on the way down.  Engines that are still
        ///     spooling up count with what they will reach.  The full thrust is that at the present speed, so with a propeller the answer
        ///     is only right near the speed of the climb.
        /// </summary>
        /// <param name="state"></param>
        /// <param name="table">For the plane with its flaps as they are.</param>
        /// <param name="speed">Of the climb, an equivalent airspeed [m/s].</param>
        public static double SteadyClimb(in PlaneState state, GlideTable table, double speed)
        {
            double dragOverWeight = (1 + TouchdownPredictor.GEAR_DRAG) * table.DragOverWeight(state.Height, speed, 1);
            double thrustOverWeight = state.FullThrust / (state.Mass * state.Gravity);

            // in a steady climb what is left of the thrust carries that share of the weight up
            return thrustOverWeight - dragOverWeight;
        }
    }
}
