/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;

namespace MechJebLib.Staging
{
    /// <summary>The burn time hot staging reads from the stage stats.</summary>
    public static class StagingBurnTime
    {
        /// <summary>
        ///     The burn time in seconds of the last KSP stage with some, from stage stats listed top-down (the current stage
        ///     last): the bottom row with a burn time gives the KSP stage, and the burn times of that stage's rows are summed. 0
        ///     when no row has a burn time. An empty list (a failed stats run) is unknown, not zero: +∞, which keeps hot staging
        ///     waiting.
        /// </summary>
        public static double LastNonZeroDV(IReadOnlyList<FuelStats> stats)
        {
            if (stats.Count == 0)
                return double.PositiveInfinity;

            int kspStage = -1;
            int row;
            double dt = 0;

            // the last row and its KSP stage with a burn time
            for (row = stats.Count - 1; row >= 0; row--)
                if (stats[row].DeltaTime > 0)
                {
                    kspStage = stats[row].KSPStage;
                    break;
                }

            // the burn times of all the rows of that KSP stage
            for (; row >= 0 && stats[row].KSPStage == kspStage; row--)
                dt += stats[row].DeltaTime;

            return dt;
        }
    }
}
