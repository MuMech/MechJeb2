/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>The last part of a plan, straight along the runway.</summary>
    public struct PlannedFinal
    {
        public FinalShape          Shape;
        public TouchdownPrediction Touchdown;

        /// <summary>Where the wheels should touch, from the start of the runway [m].</summary>
        public double Aim;

        /// <summary>Of the centre of mass there [m].</summary>
        public double HeightAtTheAim;
    }

    /// <summary>A way to the runway, with as many rounds before the final as it takes to lose the height, and how it will end.</summary>
    public sealed class LandingPlan
    {
        /// <summary>To the end of the final, on the <see cref="RunwayMap" />.</summary>
        public readonly GlidePath Path;

        /// <summary>
        ///     What the plane has to lose on this path, and the speeds to fly at.  No other plan has it, and no search changes it.  After
        ///     a change of the table see <see cref="LandingPlanner.RenewTheEnd" />.
        /// </summary>
        public readonly GlideEnergy Energy;

        private PlannedFinal _final;

        /// <summary>
        ///     Without an engine its slope is the one from the start of the final to its end, at the use that the path was planned with.
        /// </summary>
        public FinalShape Final => _final.Shape;

        /// <summary>The landing as it is planned, not from where the plane is.</summary>
        public TouchdownPrediction Touchdown => _final.Touchdown;

        /// <summary>
        ///     How much of what it can lose on purpose the plane has to, from where it was last seen.  Below 0 energy is missing: with an
        ///     engine that is what the thrust is for, and without one the plane comes down before the end of the path.
        /// </summary>
        public double Use;

        public LandingPlan(GlidePath path, GlideEnergy energy, in PlannedFinal final, double use)
        {
            Path   = path;
            Energy = energy;
            _final = final;
            Use    = use;
        }

        /// <summary>In place of this plan: they share the energy.</summary>
        internal LandingPlan OnAnotherPath(GlidePath path) => new LandingPlan(path, Energy, _final, Use);

        internal void Renew(in PlannedFinal final) => _final = final;

        /// <summary>
        ///     The plane can't lose all of its energy on this path, and touches down late and fast.  There was no better way: it
        ///     should lose as much as it can.
        /// </summary>
        public bool EndsTooHigh => !HasEngine && Use > PathWithoutEngine.MOST_USE;

        /// <summary>
        ///     So much energy is missing that the plane comes down before the runway.  It flies on along the path as long as there is no
        ///     better way.
        /// </summary>
        public bool FallsShort => !HasEngine && Use < LandingPlanner.LEAST_USE_ON_THE_PATH;

        /// <summary>For such a plan: how much of the path is left where the plane comes down [m].  0 for the others.</summary>
        public double MissingDistance { get; internal set; }

        /// <summary>The plan counts on the engine.</summary>
        public bool HasEngine => Final.HasEngine;

        /// <summary>Of the centre of mass on the final, and from its end straight down to where the wheels should touch [m].</summary>
        /// <param name="along">From the start of the runway, below 0 before it [m].</param>
        public double HeightAt(double along)
        {
            FinalShape shape = _final.Shape;
            if (along > shape.EndAlong)
            {
                double share = Clamp01((along - shape.EndAlong) / (_final.Aim - shape.EndAlong));
                return Lerp(shape.EndHeight, _final.HeightAtTheAim, share);
            }

            double onTheSlope = shape.EndHeight + (shape.EndAlong - along) * Tan(shape.Slope);
            double beforeTheSlope = shape.EndHeight + FinalWithEngine.JOINING_HEIGHT;
            return HasEngine ? Min(onTheSlope, beforeTheSlope) : onTheSlope;
        }
    }
}
