/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>The path of the plan that a landing flies, over the ground.</summary>
    public sealed class PathOfThePlan : IPathAhead
    {
        private readonly LandingContext _landing;

        public PathOfThePlan(LandingContext landing) => _landing = landing;

        public V3? PlaceAhead(V3 place, double distance, double ahead)
        {
            LandingPlan? plan = _landing.Plan;
            if (plan == null || !plan.Path.PlaceAhead(ahead, out MapPoint there))
                return null;
            return RunwayMap.PlaceAt(there, _landing.Runway, _landing.PlanetRadius);
        }
    }
}
