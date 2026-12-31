/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;

namespace MechJebLib.Planes
{
    /// <summary>Brakes that are open or closed, with nothing between: airbrakes, split rudders, spoilers, FAR's spoilers.</summary>
    public sealed class TwoPositionBrakes
    {
        /// <summary>They open for more than the first share of the brakes, and close for less than the second.</summary>
        private const double OPEN = 0.7;
        private const double CLOSED = 0.3;

        /// <summary>
        ///     How fast they turn: a share of their way per second.  It is that of stock's airbrake opening to 70°, and an estimate for
        ///     other angles, split rudders and spoilers.
        /// </summary>
        private const double SPEED = 0.29;

        /// <summary>Where they are sent.  They take a moment to get there: see <see cref="Position" />.</summary>
        public bool AreOpen { get; private set; }

        /// <summary>Where they stand after each <see cref="Turn" />: 0 when closed, 1 when open.</summary>
        public double Position { get; private set; }

        /// <summary>They are closed and stand so, whatever was asked before.</summary>
        public void Reset()
        {
            AreOpen  = false;
            Position = 0;
        }

        /// <summary>They stand there now, whatever was asked before, and are taken to be on their way to the nearer end.</summary>
        /// <param name="position">0 when closed, 1 when open.</param>
        public void StartFrom(double position)
        {
            AreOpen  = position > 0.5;
            Position = position;
        }

        /// <summary>
        ///     The Brakes key opens them as long as it is on.  It doesn't change <see cref="AreOpen" />, which holds again once it is off.
        /// </summary>
        public bool AreOpenWith(bool brakesKey) => brakesKey || AreOpen;

        /// <param name="share">The brakes asked for, 0..1.</param>
        /// <param name="stayClosed">The plane is about to touch down, and these brakes take lift away: they would drop it.</param>
        public void Follow(double share, bool stayClosed)
        {
            if (stayClosed)
                AreOpen = false;
            else if (AreOpen)
                AreOpen = share > CLOSED;
            else
                AreOpen = share > OPEN;
        }

        /// <summary>They turn towards where they are sent.</summary>
        /// <param name="step">[s]</param>
        public void Turn(double step)
        {
            double wanted = AreOpen ? 1 : 0;
            double largestTurn = SPEED * step;
            Position += Clamp(wanted - Position, -largestTurn, largestTurn);
        }
    }
}
