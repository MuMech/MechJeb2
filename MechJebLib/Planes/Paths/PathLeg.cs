/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Paths
{
    /// <summary>
    ///     A piece of a path over the ground: part of a circle around a place.  A straight line is one too on a globe, the circle
    ///     a quarter of the planet away from its centre, so nothing here has to tell a line from a turn.
    ///     Angles are seen from the planet's centre [rad].
    /// </summary>
    public readonly struct PathLeg
    {
        /// <summary>A leg this near to a full circle is one of no length, that rounding turned around.</summary>
        private const double NO_SWEEP = 1e-5;

        public readonly V3 Start, End;

        /// <summary>The place the leg goes around.</summary>
        public readonly V3 Center;

        /// <summary>From the centre to the leg.</summary>
        public readonly double Radius;

        /// <summary>The centre is on the right of the leg.</summary>
        public readonly bool ToTheRight;

        /// <summary>How far around the centre the leg goes, 0..2π.</summary>
        public readonly double Sweep;

        private PathLeg(V3 start, V3 end, V3 center, double radius, bool toTheRight)
        {
            Start      = start;
            End        = end;
            Center     = center;
            Radius     = radius;
            ToTheRight = toTheRight;

            double sweep = SweepAbout(center, toTheRight, start, end);
            Sweep = sweep > TAU - NO_SWEEP ? 0 : sweep;
        }

        public static PathLeg Line(V3 start, V3 end)
        {
            V3 right = Globe.RightOf(start, Globe.DirectionTo(start, end));
            return new PathLeg(start, end, right, PI / 2, true);
        }

        public static PathLeg Turn(V3 start, V3 end, V3 center, bool toTheRight) =>
            new PathLeg(start, end, center, Globe.Angle(center, start), toTheRight);

        /// <summary>The centre of the turn that begins at a place in a direction.</summary>
        public static V3 CenterOfTurn(V3 place, V3 direction, double radius, bool toTheRight)
        {
            V3 right = Globe.RightOf(place, direction);
            return Globe.Move(place, toTheRight ? right : -right, radius);
        }

        /// <summary>The length over the ground [m].</summary>
        /// <param name="distance">From the planet's centre to the plane [m].</param>
        public double Length(double distance) => distance * Sin(Radius) * Sweep;

        /// <summary>How far to the right of the leg a place is [m].</summary>
        /// <param name="place"></param>
        /// <param name="distance">From the planet's centre to the plane [m].</param>
        public double CrossTrack(V3 place, double distance)
        {
            double outside = distance * (Globe.Angle(Center, place) - Radius);
            return ToTheRight ? -outside : outside;
        }

        /// <summary>The direction of the leg, beside a place.</summary>
        public V3 DirectionAt(V3 place)
        {
            V3 around = V3.Cross(place, Center).normalized;
            return ToTheRight ? around : -around;
        }

        /// <summary>One over the radius of the turn, positive to the right [1/m].</summary>
        /// <param name="distance">From the planet's centre to the plane [m].</param>
        public double Curvature(double distance)
        {
            double curvature = 1 / (distance * Tan(Radius));
            return ToTheRight ? curvature : -curvature;
        }

        /// <summary>How far around the centre a place is from the start.  Below 0 when it is before the start.</summary>
        public double Travelled(V3 place)
        {
            double around = SweepAbout(Center, ToTheRight, Start, place);
            double middleOfTheRest = Sweep + (TAU - Sweep) / 2;
            return around > middleOfTheRest ? around - TAU : around;
        }

        /// <summary>The place on the leg that is this far around the centre from the start.</summary>
        public V3 PlaceAfter(double travelled)
        {
            V3 middle = Cos(Radius) * Center;
            V3 outward = (Start - middle).normalized;
            V3 onward = ToTheRight ? V3.Cross(outward, Center) : V3.Cross(Center, outward);
            V3 around = Cos(travelled) * outward + Sin(travelled) * onward;
            return (middle + Sin(Radius) * around).normalized;
        }

        private static double SweepAbout(V3 center, bool toTheRight, V3 from, V3 to)
        {
            double sine = V3.Dot(center, V3.Cross(from, to));
            double cosine = V3.Dot(from, to) - V3.Dot(center, from) * V3.Dot(center, to);
            double toTheLeft = Atan2(sine, cosine);
            return Clamp2Pi(toTheRight ? -toTheLeft : toTheLeft);
        }
    }
}
