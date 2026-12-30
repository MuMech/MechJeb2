/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Linq;
using MechJebLib.Utils;

namespace MechJebLib.Aerodynamics
{
    /// <summary>Picks the angle of attack that lands level with the target, from the landings simulated for a few angles.</summary>
    public static class SteeringAngle
    {
        /// <summary>
        ///     The angle whose landing is level with the target, on straight lines between the simulated ones. The one nearest to
        ///     <paramref name="entryAngle" /> when several are, and the simulated angle that lands nearest when none is. NaN without any
        ///     landing.
        /// </summary>
        /// <param name="angles">The simulated angles, in increasing order</param>
        /// <param name="pastTarget">How far past the target each one lands, negative when short of it; NaN for no landing</param>
        /// <param name="entryAngle">The angle the vessel holds without steering</param>
        public static double ToTarget(double[] angles, double[] pastTarget, double entryAngle)
        {
            double level = double.NaN;
            for (int i = 1; i < angles.Length; i++)
            {
                double before = pastTarget[i - 1];
                double after = pastTarget[i];
                bool targetBetween = Math.Min(before, after) <= 0 && Math.Max(before, after) >= 0;
                if (!targetBetween)
                    continue;

                double angle = LevelBetween(angles[i - 1], before, angles[i], after, entryAngle);
                if (double.IsNaN(level) || Math.Abs(angle - entryAngle) < Math.Abs(level - entryAngle))
                    level = angle;
            }

            return double.IsNaN(level) ? Nearest(angles, pastTarget) : level;
        }

        /// <summary>
        ///     The angles to steer with: up to <paramref name="maxChange" /> either way from the one the vessel holds now, which in thick air
        ///     can be much less than the angle of the entry attitude. When that one is farther from 0 than <paramref name="maxChange" />,
        ///     they stay on its side of 0.
        /// </summary>
        /// <param name="entryAngle">The angle of the entry attitude, in degrees</param>
        /// <param name="heldAngle">The angle the vessel holds now when it is asked for that one</param>
        /// <param name="maxChange">In degrees</param>
        /// <param name="lowest">In degrees</param>
        /// <param name="highest">In degrees</param>
        public static void Range(double entryAngle, double heldAngle, double maxChange, out double lowest, out double highest)
        {
            lowest  = heldAngle - maxChange;
            highest = heldAngle + maxChange;

            if (entryAngle > maxChange)
            {
                lowest  = Math.Max(lowest, 0);
                highest = Math.Max(highest, 0);
            }
            else if (entryAngle < -maxChange)
            {
                lowest  = Math.Min(lowest, 0);
                highest = Math.Min(highest, 0);
            }
        }

        /// <summary>
        ///     The angles to simulate the landing for, in increasing order: the two ends, and some close to the angle asked for and to the one
        ///     the vessel flies, since the landing doesn't move evenly with the angle. The two are far apart when the vessel can't hold what it
        ///     is asked for: the angle asked for then only matters later, where it can hold more.
        /// </summary>
        /// <param name="angle">The angle asked for, in degrees</param>
        /// <param name="flown">The angle the vessel flies when it is asked for that one (<see cref="Flown" />)</param>
        /// <param name="near">How far the close ones are, in degrees</param>
        /// <param name="lowest">In degrees</param>
        /// <param name="highest">In degrees</param>
        public static double[] ToSimulate(double angle, double flown, double near, double lowest, double highest)
        {
            double[] angles = { lowest, flown - near, flown, flown + near, angle - near, angle, angle + near, highest };
            return angles.Select(a => Statics.Clamp(a, lowest, highest)).Distinct().OrderBy(a => a).ToArray();
        }

        /// <summary>
        ///     The angle the vessel flies when it is asked for <paramref name="angle" />: the one it holds, when it can't hold the angle of
        ///     the entry attitude and is asked for more than it holds.
        /// </summary>
        /// <param name="angle">The angle asked for, in degrees</param>
        /// <param name="entryAngle">The angle of the entry attitude, in degrees</param>
        /// <param name="heldAngle">The angle the vessel holds now when it is asked for that one</param>
        public static double Flown(double angle, double entryAngle, double heldAngle)
        {
            if (entryAngle > 0 && heldAngle < entryAngle)
                return Math.Min(angle, heldAngle);
            if (entryAngle < 0 && heldAngle > entryAngle)
                return Math.Max(angle, heldAngle);
            return angle;
        }

        private static double LevelBetween(double angleBefore, double before, double angleAfter, double after, double entryAngle)
        {
            // both level with the target
            if (before == after)
                return Math.Abs(angleBefore - entryAngle) < Math.Abs(angleAfter - entryAngle) ? angleBefore : angleAfter;

            double share = -before / (after - before);
            return angleBefore + share * (angleAfter - angleBefore);
        }

        private static double Nearest(double[] angles, double[] pastTarget)
        {
            double nearest = double.NaN;
            double smallestMiss = double.PositiveInfinity;
            for (int i = 0; i < angles.Length; i++)
            {
                double miss = Math.Abs(pastTarget[i]);
                if (miss < smallestMiss)
                {
                    smallestMiss = miss;
                    nearest      = angles[i];
                }
            }

            return nearest;
        }
    }
}
