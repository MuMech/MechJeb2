/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Glides at a speed.  A plane that is much faster keeps its height until it has slowed down: the speed hold brakes gently, so on
    ///     the way down it would stay fast for a minute, and lose twice the energy it has to.
    /// </summary>
    public sealed class GlideSpeedHold
    {
        // over the wanted speed
        private const double MUCH_TOO_FAST = 1.3;
        private const double SLOW_ENOUGH   = 1.1;

        private readonly GlideTable _table;

        private bool _isMuchTooFast;

        public GlideSpeedHold(GlideTable table) => _table = table;

        /// <summary>Before a glide begins: it doesn't go on with what the last one did.</summary>
        public void Start() => _isMuchTooFast = false;

        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="wantedSpeed">An equivalent airspeed [m/s].</param>
        /// <param name="targets"></param>
        public void GoTo(in PlaneState state, in FlightAngles flight, double wantedSpeed, ref GuidanceTargets targets)
        {
            double speed = _table.EquivalentSpeed(state.Height, flight.Speed);
            if (speed > MUCH_TOO_FAST * wantedSpeed)
                _isMuchTooFast = true;
            if (speed < SLOW_ENOUGH * wantedSpeed)
                _isMuchTooFast = false;

            targets.Vertical   = _isMuchTooFast ? VerticalMode.CLIMB_ANGLE : VerticalMode.SPEED;
            targets.ClimbAngle = 0;
            targets.SpeedMode  = SpeedMode.EQUIVALENT;
            targets.Speed      = wantedSpeed;
        }
    }
}
