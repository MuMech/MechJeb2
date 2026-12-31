/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>A plane that is too slow for the thin air falls straight on, until the wings carry it.</summary>
    public sealed class FallUntilItFlies : ILandingPhase
    {
        private const double SLOWEST_OVER_STALL = 1.1;

        private readonly GlideTable     _table;
        private readonly LandingPlanner _planner;

        public FallUntilItFlies(GlideTable table, LandingPlanner planner)
        {
            _table   = table;
            _planner = planner;
        }

        public void Start(in PlaneState state, LandingContext landing) { }

        /// <summary>The wings can turn the plane.</summary>
        public bool Flies(in PlaneState state)
        {
            double speed = _table.EquivalentSpeed(state.Height, state.Velocity.magnitude);
            return speed > SLOWEST_OVER_STALL * _table.StallSpeed(state.Height);
        }

        public LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            // enough to turn is all it needs: a dive to a supersonic glide speed would cost height on the way from the runway
            const double A_LITTLE_FASTER = 1.1;

            double enough = A_LITTLE_FASTER * SLOWEST_OVER_STALL * _table.StallSpeed(state.Height);
            targets.Vertical  = VerticalMode.SPEED;
            targets.SpeedMode = SpeedMode.EQUIVALENT;
            targets.Speed     = Min(enough, _planner.Energy.GlideSpeed(state.Height));
            targets.Lateral   = LateralMode.BANK;
            targets.Bank      = 0;
            landing.Configuration.Airbrakes = 0;

            if (landing.PlanThePullOutOverTheGround(state, flight))
                return LandingPhase.FLARE;
            return Flies(state) ? LandingPhase.TO_THE_FINAL : LandingPhase.WAITING;
        }
    }
}
