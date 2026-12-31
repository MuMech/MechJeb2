/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Paths
{
    public interface ITerrain
    {
        /// <summary>Of the ground or the water, above sea level [m].</summary>
        double HeightAt(V3 place);
    }

    /// <summary>Looks at the ground ahead of a plane that flies straight on.</summary>
    public sealed class TerrainWatch
    {
        /// <summary>
        ///     The height hold follows a target that rises steadily as many seconds late, so it follows the ground this far ahead
        ///     without falling behind.
        /// </summary>
        private const int LOOK_AHEAD = 10;

        private const int WARNING_TIME = 30;

        /// <summary>The plane is warned of ground it would pass less than this high above [m].</summary>
        private const double WARNING_HEIGHT = 50;

        /// <summary>A height hold passes the ground at least this high above [m].</summary>
        private const double LEAST_HEIGHT = 20;

        private readonly ITerrain _terrain;

        // The look that goes on, one second of the flight further at each physics step: the height of the ground is slow to find.
        private PlaneState _seenFrom;
        private int        _second;
        private double     _highest, _highestSoon, _timeToGround;
        private bool       _lands;
        private bool       _hasLooked;

        public TerrainWatch(ITerrain terrain)
        {
            _terrain = terrain;
            Start();
        }

        /// <summary>The highest ground that the height hold has to think of now [m].</summary>
        public double HighestSoon { get; private set; }

        /// <summary>The highest ground until the end of the look ahead [m].</summary>
        public double HighestAhead { get; private set; }

        /// <summary>
        ///     The time until the plane is too near to the ground, when it goes on as now [s].  Infinite when that isn't soon.
        /// </summary>
        public double TimeToGround { get; private set; }

        /// <summary>Forgets what it saw, before a new flight.</summary>
        public void Start()
        {
            _hasLooked   = false;
            _second      = 0;
            TimeToGround = double.PositiveInfinity;
        }

        /// <summary>Call it each physics step.  The first look is whole at once.</summary>
        /// <param name="state"></param>
        /// <param name="runway">Where the plane is going to land: the ground near it isn't in the way.</param>
        /// <param name="nearTheRunway">[m]</param>
        public void Update(in PlaneState state, V3? runway = null, double nearTheRunway = 0)
        {
            LookFurther(state, runway, nearTheRunway);
            while (!_hasLooked)
                LookFurther(state, runway, nearTheRunway);
        }

        /// <summary>The height to hold when the player gives one above the ground [m].</summary>
        public double HeightAboveGround(double wanted) => HighestSoon + Max(wanted, LEAST_HEIGHT);

        /// <summary>The height to hold when the player gives one above the sea: higher where the ground is in the way [m].</summary>
        public double HeightOverObstacles(double wanted) => Max(wanted, HighestAhead + LEAST_HEIGHT);

        private void LookFurther(in PlaneState state, V3? runway, double nearTheRunway)
        {
            if (_second == 0)
            {
                _seenFrom     = state;
                _highest      = double.NegativeInfinity;
                _timeToGround = double.PositiveInfinity;
                _lands        = false;
            }

            V3 place = PlaceIn(_seenFrom, _second);
            double ground = _terrain.HeightAt(place);
            _highest = Max(_highest, ground);
            if (_second == LOOK_AHEAD)
                _highestSoon = _highest;

            double distance = _seenFrom.PlanetRadius + _seenFrom.Height;
            if (runway != null && distance * Globe.Angle(place, runway.Value) < nearTheRunway)
                _lands = true;

            double height = _seenFrom.Height - _seenFrom.Velocity.z * _second;
            bool isTooLow = height < ground + WARNING_HEIGHT;
            if (isTooLow && !_lands && double.IsPositiveInfinity(_timeToGround))
                _timeToGround = _second;

            _second++;
            if (_second > WARNING_TIME)
                EndLook();
        }

        private void EndLook()
        {
            HighestSoon  = _highestSoon;
            HighestAhead = _highest;
            TimeToGround = _timeToGround;
            _second      = 0;
            _hasLooked   = true;
        }

        private static V3 PlaceIn(in PlaneState state, double time)
        {
            double distance = state.PlanetRadius + state.Height;
            double northward = state.Velocity.x;
            double eastward = state.Velocity.y;
            double groundSpeed = Sqrt(northward * northward + eastward * eastward);
            V3 direction = Globe.Direction(state.Place, Atan2(eastward, northward));
            return Globe.Move(state.Place, direction, groundSpeed * time / distance);
        }
    }
}
