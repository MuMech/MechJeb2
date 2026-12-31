/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes
{
    /// <summary>
    ///     Where the flaps of a plane are: all of them in or out, or partly out, when the player has put out some of them and
    ///     not others.
    /// </summary>
    public enum FlapPosition { IN, PARTLY_OUT, OUT }

    /// <summary>Which of the flaps and the two-position brakes are out: a position to ask the aerodynamics about.</summary>
    public readonly struct Deployment
    {
        /// <summary>Asked about, <see cref="FlapPosition.PARTLY_OUT" /> means as they stand.</summary>
        public readonly FlapPosition Flaps;

        /// <summary>Airbrakes, split rudders and spoilers.</summary>
        public readonly bool BrakesOpen;

        public Deployment(FlapPosition flaps, bool brakesOpen)
        {
            Flaps      = flaps;
            BrakesOpen = brakesOpen;
        }

        /// <summary>Flaps in and brakes shut.</summary>
        public static readonly Deployment Clean = new Deployment(FlapPosition.IN, false);
    }
}
