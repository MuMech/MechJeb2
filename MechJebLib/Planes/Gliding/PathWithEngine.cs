/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>
    ///     With an engine the best path is the shortest one on which the plane loses all the energy it has too much.  Thrust makes up for
    ///     what is missing.
    /// </summary>
    public sealed class PathWithEngine : IPathRule
    {
        /// <summary>A path that needs more than this is too short to get down on.  The rest is left for what the plan gets wrong.</summary>
        private const double MOST_USE = GlidePlanner.BEST_USE + GlidePlanner.GOOD_ENOUGH;

        /// <summary>The cost of a path that is too short.  All others cost less: their length [m].</summary>
        private const double TOO_SHORT = 1e9;

        /// <summary>A path that is only shorter is worth a change when it is at most this share of the present one.</summary>
        private const double MUCH_SHORTER = 0.9;

        /// <summary>A final with a shorter level part is worth it only where it saves this much more than what it leaves out.</summary>
        private const double FOR_A_SHORTER_FINAL = 2;

        /// <summary>With its whole level part.</summary>
        public FinalOnASlope Final;

        public void StartTheFinal(GlidePath path, double endX, double finalLength)
        {
            FinalOnASlope final = Final;
            final.Length = finalLength;
            path.StartOnASlope(endX, final);
        }

        public double Cost(in PathCandidate candidate, double use, double length)
        {
            double tooMuch = TooMuch(use);
            if (tooMuch > 0)
                return TOO_SHORT * (1 + tooMuch);

            // a plane that is lined up already has nothing to do on the part that is left out
            double leftOut = candidate.IsLinedUp ? 0 : Final.Length - candidate.FinalLength;
            return length + (1 + FOR_A_SHORTER_FINAL) * leftOut;
        }

        public bool TakesTheFewestRounds => true;

        public bool IsGood(double cost) => cost < TOO_SHORT;

        public bool IsBetter(in PathFit found, in PathFit present)
        {
            double foundTooMuch = TooMuch(found.Use);
            double presentTooMuch = TooMuch(present.Use);
            if (foundTooMuch <= presentTooMuch - GlidePlanner.WORTH_A_CHANGE)
                return true;

            bool isMuchShorter = found.DistanceToGo < MUCH_SHORTER * present.DistanceToGo;
            return isMuchShorter && foundTooMuch <= presentTooMuch;
        }

        private static double TooMuch(double use) => Max(use - MOST_USE, 0);
    }
}
