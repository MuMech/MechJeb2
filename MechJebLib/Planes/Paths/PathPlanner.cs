/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Paths
{
    /// <summary>A place to be at, and the direction to fly in there.</summary>
    public readonly struct PathPoint
    {
        public readonly V3 Place, Direction;

        public PathPoint(V3 place, V3 direction)
        {
            Place     = place;
            Direction = direction;
        }
    }

    /// <summary>
    ///     Paths of turns and straight lines over a planet.  All turns have the same radius.  The formulas are those of a globe, so
    ///     they hold for a turn at a runway and for a flight around the planet.
    /// </summary>
    public sealed class PathPlanner
    {
        /// <summary>The radius of the turns, seen from the planet's centre [rad].</summary>
        private readonly double _radius;

        private readonly double _distance;

        /// <param name="turnRadius">[m]</param>
        /// <param name="distance">From the planet's centre to the plane [m].</param>
        public PathPlanner(double turnRadius, double distance)
        {
            _radius   = Atan(turnRadius / distance);
            _distance = distance;
        }

        public double Length(List<PathLeg> legs)
        {
            double length = 0;
            foreach (PathLeg leg in legs)
                length += leg.Length(_distance);
            return length;
        }

        /// <summary>
        ///     The shortest way from one point to another: turn, line, turn, or three turns when they are near.  These six shapes are
        ///     all there are (L. E. Dubins, 1957).
        /// </summary>
        public List<PathLeg> Shortest(PathPoint from, PathPoint to)
        {
            var best = new List<PathLeg>();
            foreach (bool firstToTheRight in new[] { true, false })
            {
                foreach (bool lastToTheRight in new[] { true, false })
                    KeepShorter(ref best, WithALine(from, to, firstToTheRight, lastToTheRight));

                KeepShorter(ref best, WithThreeTurns(from, to, firstToTheRight, true));
                KeepShorter(ref best, WithThreeTurns(from, to, firstToTheRight, false));
            }

            return best;
        }

        private void KeepShorter(ref List<PathLeg> best, List<PathLeg> other)
        {
            if (other.Count > 0 && (best.Count == 0 || Length(other) < Length(best)))
                best = other;
        }

        private List<PathLeg> WithALine(PathPoint from, PathPoint to, bool firstToTheRight, bool lastToTheRight)
        {
            var legs = new List<PathLeg>();
            V3 firstCenter = PathLeg.CenterOfTurn(from.Place, from.Direction, _radius, firstToTheRight);
            V3 lastCenter = PathLeg.CenterOfTurn(to.Place, to.Direction, _radius, lastToTheRight);
            if (!LineBetween(firstCenter, firstToTheRight, lastCenter, lastToTheRight, out V3 lineStart, out V3 lineEnd))
                return legs;

            legs.Add(PathLeg.Turn(from.Place, lineStart, firstCenter, firstToTheRight));
            if (Globe.Angle(lineStart, lineEnd) > 0)
                legs.Add(PathLeg.Line(lineStart, lineEnd));
            legs.Add(PathLeg.Turn(lineEnd, to.Place, lastCenter, lastToTheRight));
            return legs;
        }

        /// <summary>The line that leaves one turn and enters another.  There is none between turns that lie over each other.</summary>
        private bool LineBetween(V3 firstCenter, bool firstToTheRight, V3 lastCenter, bool lastToTheRight, out V3 start, out V3 end)
        {
            start = end = V3.zero;
            if (firstToTheRight == lastToTheRight && Globe.Angle(firstCenter, lastCenter) < 1e-12)
            {
                // one circle: the line has no length, anywhere on it
                start = end = Globe.Move(firstCenter, Globe.North(firstCenter), _radius);
                return true;
            }

            // The line is given by the place a quarter of the planet to its right.  From there a turn to the right, whose centre is
            // on the same side, is nearer than a quarter by the turn's radius, and one to the left farther.
            double firstDot = firstToTheRight ? Sin(_radius) : -Sin(_radius);
            double lastDot = lastToTheRight ? Sin(_radius) : -Sin(_radius);
            if (!PlaceByDots(firstCenter, firstDot, lastCenter, lastDot, false, out V3 right))
                return false;

            start = V3.ProjectOnPlane(firstCenter, right).normalized;
            end   = V3.ProjectOnPlane(lastCenter, right).normalized;
            return true;
        }

        private List<PathLeg> WithThreeTurns(PathPoint from, PathPoint to, bool firstToTheRight, bool leftOfTheCenters)
        {
            var legs = new List<PathLeg>();
            V3 firstCenter = PathLeg.CenterOfTurn(from.Place, from.Direction, _radius, firstToTheRight);
            V3 lastCenter = PathLeg.CenterOfTurn(to.Place, to.Direction, _radius, firstToTheRight);

            // turns that touch have their centres two radii apart
            double dot = Cos(2 * _radius);
            if (!PlaceByDots(firstCenter, dot, lastCenter, dot, leftOfTheCenters, out V3 middleCenter))
                return legs;

            V3 firstTouch = (firstCenter + middleCenter).normalized;
            V3 lastTouch = (middleCenter + lastCenter).normalized;
            legs.Add(PathLeg.Turn(from.Place, firstTouch, firstCenter, firstToTheRight));
            legs.Add(PathLeg.Turn(firstTouch, lastTouch, middleCenter, !firstToTheRight));
            legs.Add(PathLeg.Turn(lastTouch, to.Place, lastCenter, firstToTheRight));
            return legs;
        }

        /// <summary>
        ///     The place whose dot products with two others are given, that is, at given angles from both.  There are two such places,
        ///     on the left and on the right of the way from the first to the second, or none.
        /// </summary>
        private static bool PlaceByDots(V3 first, double firstDot, V3 second, double secondDot, bool onTheLeft, out V3 place)
        {
            place = V3.zero;
            V3 left = V3.Cross(first, second);
            if (left.sqrMagnitude < 1e-24)
                return false;

            // The sum and the difference of the two are square to each other, also when they are near.
            V3 sum = first + second;
            V3 difference = second - first;
            V3 between = (firstDot + secondDot) / sum.sqrMagnitude * sum + (secondDot - firstDot) / difference.sqrMagnitude * difference;
            double restSquared = 1 - between.sqrMagnitude;
            if (restSquared < 0)
                return false;

            double toTheLeft = Sqrt(restSquared);
            place = between + (onTheLeft ? toTheLeft : -toTheLeft) * left.normalized;
            return true;
        }

        /// <summary>
        ///     Over every waypoint in turn.  At each the plane flies halfway between the direction it comes from and the one it goes
        ///     to, and in the first of them at the last waypoint.
        /// </summary>
        /// <param name="from"></param>
        /// <param name="waypoints"></param>
        /// <param name="lastLegs">Gets, for each waypoint, the number of the leg that ends there.</param>
        /// <param name="end">The last waypoint and the direction the plane has there.</param>
        public List<PathLeg> Route(PathPoint from, IReadOnlyList<V3> waypoints, List<int> lastLegs, out PathPoint end)
        {
            var legs = new List<PathLeg>();
            end = from;
            for (int i = 0; i < waypoints.Count; i++)
            {
                V3 place = waypoints[i];
                V3 direction = DirectionFrom(end, place);
                if (i + 1 < waypoints.Count)
                    direction = Halfway(direction, DirectionFrom(new PathPoint(place, direction), waypoints[i + 1]));

                var next = new PathPoint(place, direction);
                legs.AddRange(Shortest(end, next));
                lastLegs.Add(legs.Count - 1);
                end = next;
            }

            return legs;
        }

        /// <summary>The direction to arrive in at a place, straight from another point.  At that point itself it is the point's own.</summary>
        public V3 DirectionFrom(PathPoint from, V3 place)
        {
            const double SAME_PLACE = 1;
            bool isThere = _distance * Globe.Angle(from.Place, place) < SAME_PLACE;
            return isThere ? from.Direction : -Globe.DirectionTo(place, from.Place);
        }

        private static V3 Halfway(V3 coming, V3 going)
        {
            V3 sum = coming + going;
            bool goesBack = sum.magnitude < 1e-3;
            return goesBack ? coming : sum.normalized;
        }

        /// <summary>A holding pattern: a half turn at the fix, a line back, a half turn and a line to the fix.</summary>
        /// <param name="fix">The place to hold at, and the direction of the line to it.</param>
        /// <param name="lineLength">[m]</param>
        /// <param name="toTheRight">The way its turns go.</param>
        public PathLeg[] Pattern(PathPoint fix, double lineLength, bool toTheRight)
        {
            V3 lineStart = Globe.Move(fix.Place, -fix.Direction, lineLength / _distance);
            V3 nearCenter = PathLeg.CenterOfTurn(fix.Place, fix.Direction, _radius, toTheRight);
            V3 farCenter = PathLeg.CenterOfTurn(lineStart, Globe.DirectionTo(lineStart, fix.Place), _radius, toTheRight);
            LineBetween(nearCenter, toTheRight, farCenter, toTheRight, out V3 awayStart, out V3 awayEnd);
            LineBetween(farCenter, toTheRight, nearCenter, toTheRight, out V3 backStart, out V3 backEnd);

            return new[]
            {
                PathLeg.Turn(backEnd, awayStart, nearCenter, toTheRight),
                PathLeg.Line(awayStart, awayEnd),
                PathLeg.Turn(awayEnd, backStart, farCenter, toTheRight),
                PathLeg.Line(backStart, backEnd)
            };
        }

        /// <summary>The way into a holding pattern, and the pattern.</summary>
        /// <param name="from"></param>
        /// <param name="fix">The place to hold at, and the direction of the line to it.</param>
        /// <param name="lineLength">[m]</param>
        /// <param name="toTheRight">The way its turns go.</param>
        /// <param name="firstOfThePattern">Where the pattern begins in the legs.  The plane flies from there to the end again and again.</param>
        public List<PathLeg> Holding(PathPoint from, PathPoint fix, double lineLength, bool toTheRight, out int firstOfThePattern)
        {
            PathLeg[] pattern = Pattern(fix, lineLength, toTheRight);
            PathLeg nearTurn = pattern[0];
            PathLeg away = pattern[1];
            PathLeg farTurn = pattern[2];
            PathLeg back = pattern[3];

            List<PathLeg> toTheFix = Shortest(from, new PathPoint(back.End, back.DirectionAt(back.End)));
            List<PathLeg> toTheLineAway = Shortest(from, new PathPoint(away.Start, away.DirectionAt(away.Start)));
            if (Length(toTheFix) <= Length(toTheLineAway))
            {
                firstOfThePattern = toTheFix.Count;
                toTheFix.AddRange(new[] { nearTurn, away, farTurn, back });
                return toTheFix;
            }

            firstOfThePattern = toTheLineAway.Count;
            toTheLineAway.AddRange(new[] { away, farTurn, back, nearTurn });
            return toTheLineAway;
        }
    }
}
