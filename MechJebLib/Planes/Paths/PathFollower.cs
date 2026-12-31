/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Paths
{
    /// <summary>Turns a path into courses for the autopilot, tick by tick.</summary>
    public sealed class PathFollower : IPathAhead
    {
        private const int NONE = -1;

        /// <summary>
        ///     A plane beside the path flies towards it as if to reach it in this time.  Twice as fast is too fast for planes that
        ///     roll slowly: they pass the path.
        /// </summary>
        private const double CLOSING_TIME = 10;

        private readonly List<PathLeg> _legs = new List<PathLeg>();

        private int _current;
        private int _repeatFrom = NONE;

        /// <summary>How far to the right of the path the plane is [m].</summary>
        public double CrossTrack { get; private set; }

        /// <summary>The course of the path beside the plane [rad].</summary>
        public double Course { get; private set; }

        /// <summary>Over the ground to the end of the path [m].  Without meaning for one that repeats.</summary>
        public double DistanceToGo { get; private set; }

        /// <summary>The plane has passed the end.  It then flies on along the last leg.</summary>
        public bool IsDone { get; private set; }

        public int CurrentLeg => _current;

        /// <summary>How many times the plane came to the end of the part that repeats.</summary>
        public int Rounds { get; private set; }

        public IReadOnlyList<PathLeg> Legs => _legs;

        /// <param name="legs"></param>
        /// <param name="repeatFrom">After the last leg the plane goes on with this one, for a holding pattern.</param>
        public void Start(IEnumerable<PathLeg> legs, int repeatFrom = NONE)
        {
            _legs.Clear();
            _legs.AddRange(legs);
            _repeatFrom = repeatFrom;
            _current    = 0;
            Rounds      = 0;
            IsDone      = _legs.Count == 0;
        }

        /// <summary>Sets the course, and how fast it changes, in the targets.</summary>
        /// <param name="state"></param>
        /// <param name="turnLead">How long before a turn the plane has to begin to bank [s].</param>
        /// <param name="targets"></param>
        public void Update(in PlaneState state, double turnLead, ref GuidanceTargets targets)
        {
            if (_legs.Count == 0)
                return;

            double distance = state.PlanetRadius + state.Height;
            GoToTheNextLeg(state.Place);

            PathLeg leg = _legs[_current];
            CrossTrack   = leg.CrossTrack(state.Place, distance);
            Course       = Globe.Course(state.Place, leg.DirectionAt(state.Place));
            DistanceToGo = RestOfTheLeg(state.Place, distance);
            for (int i = _current + 1; i < _legs.Count; i++)
                DistanceToGo += _legs[i].Length(distance);

            double groundSpeed = Max(Sqrt(state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y), 1);
            double towardsThePath = Atan(CrossTrack / (groundSpeed * CLOSING_TIME));
            double curvature = CurvatureAhead(state.Place, distance, groundSpeed * turnLead);

            targets.Lateral    = LateralMode.COURSE;
            targets.Course     = Course - towardsThePath;
            targets.CourseRate = groundSpeed * curvature + CourseRateOfStraightFlight(state, distance);
        }

        private void GoToTheNextLeg(V3 place)
        {
            // legs of no length are passed at once
            for (int i = 0; i < _legs.Count; i++)
            {
                if (_legs[_current].Travelled(place) < _legs[_current].Sweep)
                    return;

                bool isLast = _current == _legs.Count - 1;
                if (isLast && _repeatFrom == NONE)
                {
                    IsDone = true;
                    return;
                }

                if (isLast)
                    Rounds++;
                _current = isLast ? _repeatFrom : _current + 1;
            }
        }

        /// <summary>The place on the path this far ahead of the plane, or null past its end.</summary>
        /// <param name="place">Of the plane.</param>
        /// <param name="distance">From the planet's centre to the plane [m].</param>
        /// <param name="ahead">[m]</param>
        public V3? PlaceAhead(V3 place, double distance, double ahead)
        {
            if (_legs.Count == 0 || IsDone)
                return null;

            int number = _current;
            double travelled = _legs[number].Travelled(place);
            double restOfTheLeg = RestOfTheLeg(place, distance);

            // a holding pattern is seen for one round at least
            int mostLegs = 2 * _legs.Count;
            for (int i = 0; i < mostLegs; i++)
            {
                PathLeg leg = _legs[number];
                if (ahead <= restOfTheLeg)
                    return leg.PlaceAfter(travelled + ahead / (distance * Sin(leg.Radius)));

                ahead -= restOfTheLeg;
                bool isLast = number == _legs.Count - 1;
                if (isLast && _repeatFrom == NONE)
                    return null;

                number       = isLast ? _repeatFrom : number + 1;
                travelled    = 0;
                restOfTheLeg = _legs[number].Length(distance);
            }

            return null;
        }

        private double RestOfTheLeg(V3 place, double distance)
        {
            PathLeg leg = _legs[_current];
            return distance * Sin(leg.Radius) * (leg.Sweep - leg.Travelled(place));
        }

        /// <summary>
        ///     Of the leg that lies this far ahead: a turn that is over before the plane could bank for it isn't flown.  The path goes
        ///     straight on after its end.
        /// </summary>
        private double CurvatureAhead(V3 place, double distance, double ahead)
        {
            double endOfLeg = RestOfTheLeg(place, distance);
            if (IsDone || endOfLeg >= ahead)
                return _legs[_current].Curvature(distance);

            for (int i = _current + 1; i < _legs.Count; i++)
            {
                endOfLeg += _legs[i].Length(distance);
                if (endOfLeg >= ahead)
                    return _legs[i].Curvature(distance);
            }

            return _repeatFrom == NONE ? 0 : _legs[_repeatFrom].Curvature(distance);
        }

        /// <summary>North turns while a plane flies straight on to the east or west [rad/s].</summary>
        private static double CourseRateOfStraightFlight(in PlaneState state, double distance)
        {
            double eastward = state.Velocity.y / distance;
            return eastward * Tan(Globe.Latitude(state.Place));
        }
    }
}
