/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Gliding
{
    /// <summary>Without an engine a path has to match the energy of the plane: it may need neither too much nor too little.</summary>
    public sealed class PathWithoutEngine : IPathRule
    {
        /// <summary>A path that needs less than this isn't safe to reach.</summary>
        private const double LEAST_USE = 0.1;

        /// <summary>A path that needs more than this ends too high over the runway.</summary>
        public const double MOST_USE = 1.1;

        /// <summary>With a cost over this, other ways to begin are tried too.</summary>
        private const double NOT_GOOD = 0.3;

        public void StartTheFinal(GlidePath path, double endX, double finalLength) => path.Start(endX, finalLength);

        public double Cost(in PathCandidate candidate, double use, double length)
        {
            const double FOR_A_ROUND     = 0.01;
            const double FOR_THE_DOGLEG  = 0.03;
            const double FOR_SHORT_FINAL = 0.3;

            double cost = Unfitness(use) + FOR_A_ROUND * candidate.Rounds;
            if (candidate.Dogleg != 0)
                cost += FOR_THE_DOGLEG;
            if (candidate.IsFinalShort)
                cost += FOR_SHORT_FINAL;
            return cost;
        }

        public bool TakesTheFewestRounds => false;

        public bool IsGood(double cost) => cost <= NOT_GOOD;

        public bool IsBetter(in PathFit found, in PathFit present) =>
            Unfitness(found.Use) <= Unfitness(present.Use) - GlidePlanner.WORTH_A_CHANGE;

        /// <summary>
        ///     A path that the plane can't fly is much worse than any that it can: one it doesn't reach the end of, or ends too high on.
        ///     Among the others, one with little left is worse than one with much: the airbrakes and the speed can burn too much energy,
        ///     but nothing gives back what is missing.
        /// </summary>
        private static double Unfitness(double use)
        {
            const double CANNOT_BE_FLOWN = 20;
            const double FOR_TOO_LITTLE  = 2.5;

            double tooMuch = use - GlidePlanner.BEST_USE;
            double unfitness = tooMuch >= 0 ? tooMuch : FOR_TOO_LITTLE * -tooMuch;
            bool canBeFlown = use >= LEAST_USE && use <= MOST_USE;
            return canBeFlown ? unfitness : unfitness + CANNOT_BE_FLOWN;
        }
    }
}
