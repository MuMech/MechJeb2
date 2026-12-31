/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Paths
{
    /// <summary>
    ///     Looks at the ground along the path a plane is going to fly, around its turns too, and gives the height that passes it
    ///     all with a gentle climb.  <see cref="TerrainWatch" /> only sees what lies straight ahead, and for a mountain that is
    ///     too late.
    /// </summary>
    public sealed class RouteTerrain
    {
        private const double LOOK_AHEAD = 40000;
        private const double SPACING    = 200;

        /// <summary>Of the ground on the path [m].  The look takes a few seconds, and hills are higher between its places.</summary>
        private const double CLEARANCE = 100;

        /// <summary>The plane begins to climb where this slope is enough to pass the ground.  Weak planes manage it too.</summary>
        private const double CLIMB_SLOPE = 0.03;

        /// <summary>
        ///     The plane is at the height this long before it has to be [s]: the height hold follows a target that rises about 10 s
        ///     late, and a look is up to two looks old.
        /// </summary>
        private const double TIME_TO_SPARE = 20;

        private readonly ITerrain _terrain;

        // the look that goes on, one place further at each physics step: the height of the ground is slow to find
        private double _ahead;
        private double _highest;
        private bool   _hasLooked;

        public RouteTerrain(ITerrain terrain)
        {
            _terrain = terrain;
            Start();
        }

        /// <summary>The plane has to be this high now [m].</summary>
        public double LeastHeight { get; private set; }

        /// <summary>Forgets what it saw, before a new flight.</summary>
        public void Start()
        {
            LeastHeight = double.NegativeInfinity;
            _hasLooked  = false;
            StartLook();
        }

        /// <summary>Call it each physics step.  The first look is whole at once.</summary>
        /// <param name="state"></param>
        /// <param name="path">Null when the plane follows none that the ground could be in the way of.</param>
        public void Update(in PlaneState state, IPathAhead? path)
        {
            if (path == null)
            {
                Start();
                return;
            }

            LookFurther(state, path);
            while (!_hasLooked)
                LookFurther(state, path);
        }

        private void StartLook()
        {
            _ahead   = 0;
            _highest = double.NegativeInfinity;
        }

        private void LookFurther(in PlaneState state, IPathAhead path)
        {
            V3? place = path.PlaceAhead(state.Place, state.PlanetRadius + state.Height, _ahead);
            if (place != null)
            {
                double toPassIt = _terrain.HeightAt(place.Value) + CLEARANCE;
                double wayToClimb = Max(_ahead - TIME_TO_SPARE * state.Velocity.magnitude, 0);
                double climbUntilThere = CLIMB_SLOPE * wayToClimb;
                _highest = Max(_highest, toPassIt - climbUntilThere);
            }

            _ahead += SPACING;
            bool isAtTheEnd = place == null || _ahead > LOOK_AHEAD;
            if (!isAtTheEnd)
                return;

            LeastHeight = _highest;
            _hasLooked  = true;
            StartLook();
        }
    }
}
