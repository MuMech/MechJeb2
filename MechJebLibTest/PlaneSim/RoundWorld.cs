/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>A round planet that turns, for flights long enough to notice.</summary>
    public sealed class RoundWorld
    {
        private const double KERBIN_RADIUS = 600000;
        private const double KERBIN_MU     = 3.5316e12;
        private const double KERBIN_DAY    = 21549.425;

        public readonly double Radius;
        public readonly double Mu;

        /// <summary>[rad/s]</summary>
        public readonly double Rotation;

        private RoundWorld(double radius, double mu, double day)
        {
            Radius   = radius;
            Mu       = mu;
            Rotation = TAU / day;
        }

        public static RoundWorld Kerbin() => new RoundWorld(KERBIN_RADIUS, KERBIN_MU, KERBIN_DAY);

        /// <summary>The 3.2x system: a larger planet with the same pull at its surface, and a longer day.</summary>
        public static RoundWorld LargeKerbin()
        {
            const double SIZE = 3.2;
            return new RoundWorld(SIZE * KERBIN_RADIUS, SIZE * SIZE * KERBIN_MU, 1.5 * KERBIN_DAY);
        }

        public double Pull(double height)
        {
            double distance = Radius + height;
            return Mu / (distance * distance);
        }

        public V3 FreeAcceleration(V3 place, double height, V3 velocity) =>
            GroundFrame.FreeAcceleration(Globe.Latitude(place), Radius + height, Pull(height), Rotation, velocity);

        /// <summary>Turns north, east, down at a place into the axes of the planet.</summary>
        public static Q3 Horizon(V3 place) => Q3.LookRotation(Globe.North(place), place);
    }
}
