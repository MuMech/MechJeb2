/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>Flies over waypoints one after the other, and then holds at the last one.  Heights and speeds stay the player's.</summary>
    public sealed class RouteFlight : IPlaneProcedure
    {
        /// <summary>The length of the straight lines of the holding pattern [s].</summary>
        private const double HOLDING_LINE_TIME = 60;

        /// <summary>A plane that needs this much more room to turn than the path gives gets a new path.</summary>
        private const double ROOM_NEEDED = 1.25;

        private const double SMALLEST_TURN = 50;

        private readonly List<V3>     _waypoints;
        private readonly bool         _holdsToTheRight;
        private readonly PathFollower _follower = new PathFollower();
        private readonly List<int>    _lastLegs = new List<int>();

        private int    _firstPlanned;
        private double _turnRadius;

        /// <param name="waypoints">At least one: see <see cref="Globe" />.</param>
        /// <param name="holdsToTheRight"></param>
        public RouteFlight(IEnumerable<V3> waypoints, bool holdsToTheRight = true)
        {
            _waypoints       = new List<V3>(waypoints);
            _holdsToTheRight = holdsToTheRight;
        }

        /// <summary>The waypoint it flies to.  As many as there are once it holds at the last one.</summary>
        public int Next { get; private set; }

        public bool IsHolding => Next == _waypoints.Count;

        /// <summary>How far to the right of its path the plane is [m].</summary>
        public double CrossTrack => _follower.CrossTrack;

        public PathFollower Path => _follower;

        public IReadOnlyList<PathLeg> Legs => _follower.Legs;

        /// <summary>Over the ground to the next waypoint, by the shortest way [m].</summary>
        public double DistanceToNext(in PlaneState state)
        {
            V3 waypoint = _waypoints[Min(Next, _waypoints.Count - 1)];
            return (state.PlanetRadius + state.Height) * Globe.Angle(state.Place, waypoint);
        }

        public PlaneConfiguration? Configuration => null;

        public bool IsNearTheGround => false;

        public void Restart() => _turnRadius = 0;

        public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            double needed = Max(autopilot.TurnRadius(state), SMALLEST_TURN);
            if (needed > ROOM_NEEDED * _turnRadius)
                Plan(state, needed);

            _follower.Update(state, autopilot.TurnLead, ref targets);
            while (!IsHolding && _follower.CurrentLeg > _lastLegs[Next - _firstPlanned])
                Next++;
        }

        private void Plan(in PlaneState state, double turnRadius)
        {
            _turnRadius = turnRadius;

            double distance = state.PlanetRadius + state.Height;
            var planner = new PathPlanner(turnRadius, distance);
            double groundSpeed = Sqrt(state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y);
            double lineLength = HOLDING_LINE_TIME * groundSpeed;
            var here = new PathPoint(state.Place, Globe.Direction(state.Place, Atan2(state.Velocity.y, state.Velocity.x)));

            if (IsHolding)
            {
                V3 last = _waypoints[_waypoints.Count - 1];
                var fixNow = new PathPoint(last, planner.DirectionFrom(here, last));
                List<PathLeg> toThePattern = planner.Holding(here, fixNow, lineLength, _holdsToTheRight, out int first);
                _follower.Start(toThePattern, first);
                return;
            }

            _firstPlanned = Next;
            _lastLegs.Clear();
            List<V3> toFly = _waypoints.GetRange(Next, _waypoints.Count - Next);
            List<PathLeg> legs = planner.Route(here, toFly, _lastLegs, out PathPoint fix);
            int patternStart = legs.Count;
            legs.AddRange(planner.Pattern(fix, lineLength, _holdsToTheRight));
            _follower.Start(legs, patternStart);
        }
    }
}
