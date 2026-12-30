/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Aerodynamics
{
    /// <summary>
    ///     The moments about a vessel's pitch axis, in kN m, that the air and the controls give together at one angle of attack. A positive
    ///     moment pushes the nose down: it makes the angle smaller.
    /// </summary>
    public readonly struct PitchMoments
    {
        /// <summary>With no pitch command.</summary>
        public readonly double Neutral;

        /// <summary>With a full command to pitch up (1): the least moment.</summary>
        public readonly double AtPitchUp;

        /// <summary>With a full command to pitch down (-1): the most moment.</summary>
        public readonly double AtPitchDown;

        public PitchMoments(double neutral, double atPitchUp, double atPitchDown)
        {
            Neutral     = neutral;
            AtPitchUp   = atPitchUp;
            AtPitchDown = atPitchDown;

            // Stock turns a control surface the same way whichever side the air comes from. With the air from the tail it pushes against the
            // reaction wheels, and once it is the stronger of the two no command holds the vessel.
            bool controlsReversed = atPitchUp > atPitchDown;
            if (controlsReversed)
            {
                AtPitchUp   = neutral;
                AtPitchDown = neutral;
            }
        }
    }
}
