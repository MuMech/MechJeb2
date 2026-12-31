/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Paths
{
    /// <summary>
    ///     Places over a planet, and directions there.  A place is the unit vector from the planet's centre: x at latitude and
    ///     longitude 0, z at the north pole.  A direction is a level unit vector at a place.  Angles in rad.
    /// </summary>
    public static class Globe
    {
        public static V3 Place(double latitude, double longitude)
        {
            double fromAxis = Cos(latitude);
            return new V3(fromAxis * Cos(longitude), fromAxis * Sin(longitude), Sin(latitude));
        }

        public static double Latitude(V3 place) => Atan2(place.z, Sqrt(place.x * place.x + place.y * place.y));

        public static double Longitude(V3 place) => Atan2(place.y, place.x);

        public static V3 East(V3 place) => V3.Cross(V3.northpole, place).normalized;

        public static V3 North(V3 place) => V3.Cross(place, East(place));

        /// <param name="place"></param>
        /// <param name="course">From north to the east.</param>
        public static V3 Direction(V3 place, double course) => Cos(course) * North(place) + Sin(course) * East(place);

        public static double Course(V3 place, V3 direction) => Atan2(V3.Dot(direction, East(place)), V3.Dot(direction, North(place)));

        /// <summary>The direction to the right of another.</summary>
        public static V3 RightOf(V3 place, V3 direction) => V3.Cross(direction, place);

        /// <summary>The direction straight to another place, by the shortest way.</summary>
        public static V3 DirectionTo(V3 place, V3 target) => V3.ProjectOnPlane(target, place).normalized;

        /// <summary>Between two places, seen from the planet's centre.  Exact for near ones too.</summary>
        public static double Angle(V3 a, V3 b) => Atan2(V3.Cross(a, b).magnitude, V3.Dot(a, b));

        /// <summary>The place at the end of a straight way.</summary>
        /// <param name="place"></param>
        /// <param name="direction"></param>
        /// <param name="angle">The length of the way, seen from the planet's centre.</param>
        public static V3 Move(V3 place, V3 direction, double angle) => (Cos(angle) * place + Sin(angle) * direction).normalized;
    }
}
