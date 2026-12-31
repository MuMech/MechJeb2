/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>What was wrong when a landing was broken off.</summary>
    public enum GoAroundReason
    {
        NONE,
        ASKED,
        BESIDE_THE_RUNWAY,
        WRONG_COURSE,
        BANKED,
        MISSES_THE_RUNWAY,
        CANT_STOP,

        /// <summary>
        ///     Too low and too slow.  Too high and too fast are reasons only for a landing whose end can't be predicted well.
        /// </summary>
        WRONG_HEIGHT,
        WRONG_SPEED
    }

    /// <summary>
    ///     When a plane should go around: when this landing will end badly, and the next one better.  One that would end the same way
    ///     again is no reason, so a plane doesn't go around for ever.
    /// </summary>
    public static class GoAroundRule
    {
        /// <summary>The next landing has to touch down and to stop this much better [m].</summary>
        public const double BETTER_TOUCHDOWN = 100;
        public const double BETTER_STOP      = 100;

        /// <summary>
        ///     It also has to stop earlier by this share of the way, unless it stops on the runway and this one doesn't.  The speed of
        ///     the next touchdown is known to about a twentieth, and a twentieth of the speed makes a tenth of the way to the stop.
        /// </summary>
        private const double BETTER_SHARE_OF_STOP = 0.1;

        /// <param name="present">How this landing will end.</param>
        /// <param name="planned">How one that is flown as planned ends.</param>
        /// <param name="runwayLength">[m]</param>
        public static GoAroundReason Judge(in TouchdownPrediction present, in TouchdownPrediction planned, double runwayLength)
        {
            bool nextOneIsNearer = Abs(present.Along - planned.Along) > BETTER_TOUCHDOWN;
            if (!TouchesOn(runwayLength, present) && TouchesOn(runwayLength, planned) && nextOneIsNearer)
                return GoAroundReason.MISSES_THE_RUNWAY;

            if (present.StopsOn(runwayLength))
                return GoAroundReason.NONE;

            // without brakes one landing is as good as another
            bool nextOneNeverStops = double.IsPositiveInfinity(planned.StopsAt);
            if (nextOneNeverStops)
                return GoAroundReason.NONE;

            double stopsEarlier = present.StopsAt - planned.StopsAt;
            double enough = Max(BETTER_STOP, BETTER_SHARE_OF_STOP * present.StopsAt);

            // the runway's end is worth a second try, also for a smaller gain
            bool runsOffTheEnd = present.StopsAt > runwayLength;
            bool nextOneStops = planned.StopsAt <= runwayLength;
            if (runsOffTheEnd && nextOneStops)
                enough = BETTER_STOP;
            return stopsEarlier > enough ? GoAroundReason.CANT_STOP : GoAroundReason.NONE;
        }

        private static bool TouchesOn(double runwayLength, in TouchdownPrediction touchdown) =>
            touchdown.Along >= 0 && touchdown.Along <= runwayLength;
    }
}
