/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     A flat map around the start of a runway, on which places keep their distance and direction from there: x along the runway, y
    ///     to the right of it.
    /// </summary>
    public static class RunwayMap
    {
        /// <summary>Where the plane is on the map, and the course that it flies there.</summary>
        public static MapPoint PlaceOf(in PlaneState state, Runway runway)
        {
            double distance = (state.PlanetRadius + runway.StartHeight) * Globe.Angle(runway.Start, state.Place);
            double courseOut = Globe.Course(runway.Start, Globe.DirectionTo(runway.Start, state.Place)) - runway.Course(runway.Start);
            double courseHere = Globe.Course(state.Place, -Globe.DirectionTo(state.Place, runway.Start));
            return new MapPoint
            {
                X      = distance * Cos(courseOut),
                Y      = distance * Sin(courseOut),
                Course = ClampPi(Atan2(state.Velocity.y, state.Velocity.x) - courseHere + courseOut)
            };
        }

        /// <summary>The place over the ground of a point on the map.</summary>
        /// <param name="point"></param>
        /// <param name="runway"></param>
        /// <param name="planetRadius">[m]</param>
        public static V3 PlaceAt(in MapPoint point, Runway runway, double planetRadius)
        {
            double distance = Sqrt(point.X * point.X + point.Y * point.Y);
            double courseOut = Atan2(point.Y, point.X) + runway.Course(runway.Start);
            return Globe.Move(runway.Start, Globe.Direction(runway.Start, courseOut), distance / (planetRadius + runway.StartHeight));
        }
    }
}
