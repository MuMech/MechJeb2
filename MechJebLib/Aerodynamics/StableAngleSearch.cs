/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;

namespace MechJebLib.Aerodynamics
{
    /// <summary>
    ///     Searches the angle of attack closest to the player's that a vessel holds all the way down. The path down changes with the angle:
    ///     an angle is found only once it holds on the path flown at that very angle.
    /// </summary>
    public sealed class StableAngleSearch
    {
        // each path is a whole simulation
        private const int MOST_PATHS = 10;

        private readonly List<double> _failed = new List<double>();

        /// <summary>The angle to fly the next path at, in degrees; the one found once <see cref="Found" />.</summary>
        public double Angle { get; private set; }

        /// <summary>The search is over, with an angle or without one.</summary>
        public bool Done { get; private set; }

        /// <summary><see cref="Angle" /> holds all the way down.</summary>
        public bool Found { get; private set; }

        /// <param name="wanted">The player's angle, in degrees</param>
        public StableAngleSearch(double wanted) => Angle = wanted;

        /// <summary>
        ///     <paramref name="wanted" />, then the angles in whole degrees from it, the closest first, up to 90° from the airflow and without
        ///     going through 0: the side that meets the air stays the same. The smaller of two as close, which the air pushes less, is first.
        /// </summary>
        /// <param name="wanted">In degrees</param>
        public static List<double> AnglesByCloseness(double wanted)
        {
            const double LARGEST = 90;

            var angles = new List<double> { wanted };
            double side = wanted < 0 ? -1 : 1;
            double size = Math.Abs(wanted);
            for (int change = 1; change <= LARGEST; change++)
            {
                double smaller = size - change;
                if (smaller >= 0)
                    angles.Add(side * smaller);

                double larger = size + change;
                if (larger <= LARGEST)
                    angles.Add(side * larger);
            }

            return angles;
        }

        /// <summary>Takes what the path flown at <see cref="Angle" /> gave.</summary>
        /// <param name="holding">
        ///     The angles that hold all along that path, of <see cref="AnglesByCloseness" /> to the player's and in that order
        /// </param>
        public void Record(IReadOnlyList<double> holding)
        {
            foreach (double angle in holding)
            {
                if (angle != Angle)
                    continue;

                Found = true;
                Done  = true;
                return;
            }

            _failed.Add(Angle);
            if (_failed.Count < MOST_PATHS && TryNext(holding, out double next))
                Angle = next;
            else
                Done = true;
        }

        private bool TryNext(IReadOnlyList<double> holding, out double next)
        {
            foreach (double angle in holding)
            {
                if (_failed.Contains(angle))
                    continue;

                next = angle;
                return true;
            }

            next = double.NaN;
            return false;
        }
    }
}
