/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Gliding
{
    /// <summary>One of the paths that a <see cref="GlidePlanner" /> tries.</summary>
    public struct PathCandidate
    {
        public double Side, FinalLength, RadiusShare;
        public int    Rounds;
        public bool   IsFinalShort;

        /// <summary>Of the circle before the final, however tightly the plane could turn there [m].</summary>
        public double SmallestRadius;

        /// <summary>The plane is before the runway and on its course: it flies straight in, without any turn.</summary>
        public bool IsLinedUp;

        /// <summary>There is no line between the turns: see <see cref="ThreeTurns" />.</summary>
        public bool HasThreeTurns;

        /// <summary>The first turn: 1 to the right, -1 to the left.</summary>
        public double FirstSide;

        /// <summary>How far the corner of the dogleg is to the right of the line [m].  0 for none.</summary>
        public double Dogleg;

        /// <summary>How far the plane flies straight on before it turns [m].</summary>
        public double StraightOn;
    }

    /// <summary>What a path asks for from where the plane is on it.</summary>
    public readonly struct PathFit
    {
        /// <summary>See <see cref="GlideEnergy.Fit" />.</summary>
        public readonly double Use;

        /// <summary>[m]</summary>
        public readonly double DistanceToGo;

        public PathFit(double use, double distanceToGo)
        {
            Use          = use;
            DistanceToGo = distanceToGo;
        }
    }

    /// <summary>What makes one path to the runway better than another.</summary>
    public interface IPathRule
    {
        void StartTheFinal(GlidePath path, double endX, double finalLength);

        /// <summary>The path with the lowest cost is the best.</summary>
        /// <param name="candidate"></param>
        /// <param name="use">What it needs.</param>
        /// <param name="length">[m]</param>
        double Cost(in PathCandidate candidate, double use, double length);

        /// <summary>
        ///     Of the rounds before the final as few as get the plane down are the best.  Else they are chosen for the use that is the best
        ///     to plan with.
        /// </summary>
        bool TakesTheFewestRounds { get; }

        /// <summary>With such a path the search needs no unusual ones.</summary>
        bool IsGood(double cost);

        /// <summary>The found path is so much better than the present one that it is worth a change.</summary>
        bool IsBetter(in PathFit found, in PathFit present);
    }
}
