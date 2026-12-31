/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;

namespace MechJebLib.Aerodynamics
{
    /// <summary>
    ///     The aerodynamics of a vessel with its control surfaces: an <see cref="AeroGrid" /> with them at neutral, and two with the
    ///     difference a full pitch command makes to it, which can have coarser grids. Any number of threads can read it.
    /// </summary>
    public sealed class ControlledAeroGrid
    {
        private readonly AeroGrid  _neutral;
        private readonly AeroGrid? _pitchUpEffect;
        private readonly AeroGrid? _pitchDownEffect;

        /// <param name="neutral">With no pitch command</param>
        /// <param name="pitchUpEffect">What a full command to pitch up (1) adds; null without control surfaces</param>
        /// <param name="pitchDownEffect">What a full command to pitch down (-1) adds; null without control surfaces</param>
        public ControlledAeroGrid(AeroGrid neutral, AeroGrid? pitchUpEffect, AeroGrid? pitchDownEffect)
        {
            _neutral         = neutral;
            _pitchUpEffect   = pitchUpEffect;
            _pitchDownEffect = pitchDownEffect;
        }

        public bool HasPitchControls => _pitchUpEffect != null && _pitchDownEffect != null;

        /// <summary>Between two angles of the grid at neutral, in degrees.</summary>
        internal double AngleStep => _neutral.AngleStep;

        /// <summary>With no pitch command. Null when the grid has no answer.</summary>
        /// <param name="mach">The Mach number</param>
        /// <param name="altitude">Above the sea, in m</param>
        /// <param name="angle">The angle of attack, in degrees</param>
        public AeroAreas? AtNeutral(double mach, double altitude, double angle) => _neutral.At(mach, altitude, angle);

        /// <summary>
        ///     With a pitch command. The lift and the moment change in proportion to it. The drag of a deflected surface grows closer to the
        ///     square of its deflection: it follows the parabola through the drag at the commands -1, 0 and 1. Null when a grid it needs has no
        ///     answer: any command but 0 needs all three.
        /// </summary>
        /// <param name="mach">The Mach number</param>
        /// <param name="altitude">Above the sea, in m</param>
        /// <param name="angle">The angle of attack, in degrees</param>
        /// <param name="pitchCommand">From -1, down, to 1, up</param>
        /// <param name="flightDirection">Of the velocity through the air, in the vessel's frame, with a length of 1</param>
        public AeroAreas? At(double mach, double altitude, double angle, double pitchCommand, V3 flightDirection)
        {
            AeroAreas? neutral = AtNeutral(mach, altitude, angle);
            if (_pitchUpEffect == null || _pitchDownEffect == null || pitchCommand == 0)
                return neutral;

            AeroAreas? fullUp = _pitchUpEffect.At(mach, altitude, angle);
            AeroAreas? fullDown = _pitchDownEffect.At(mach, altitude, angle);
            if (neutral == null || fullUp == null || fullDown == null)
                return null;

            AeroAreas effect = pitchCommand > 0 ? pitchCommand * fullUp.Value : -pitchCommand * fullDown.Value;

            double dragFullUp = -V3.Dot(fullUp.Value.Force, flightDirection);
            double dragFullDown = -V3.Dot(fullDown.Value.Force, flightDirection);
            double dragInProportion = -V3.Dot(effect.Force, flightDirection);
            double dragOnParabola = pitchCommand * (dragFullUp - dragFullDown) / 2 + pitchCommand * pitchCommand * (dragFullUp + dragFullDown) / 2;

            effect.Force -= (dragOnParabola - dragInProportion) * flightDirection;
            return neutral.Value + effect;
        }
    }
}
