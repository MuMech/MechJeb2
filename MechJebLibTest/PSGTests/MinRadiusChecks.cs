/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.PSG;
using static System.Math;

namespace MechJebLibTest.PSGTests
{
    // how low a solution flies a phase with a minimum radius (Phase.MinRadius)
    public static class MinRadiusChecks
    {
        // the least radius at phase p's collocation points, the two Gauss-Legendre points of each node, and at its start
        // where that is held too (PhaseCollection.HoldsMinRadius)
        public static double LowestHeld(Solution solution, int p, bool start)
        {
            double t0 = solution.StartTime(p), h = (solution.EndTime(p) - t0) / 7;
            double lowest = start ? solution.State(p, t0).R.magnitude : double.PositiveInfinity;
            for (int i = 0; i < 7; i++)
                foreach (double c in new[] { 0.5 - Sqrt(3) / 6, 0.5 + Sqrt(3) / 6 })
                    lowest = Min(lowest, solution.State(p, t0 + (i + c) * h).R.magnitude);
            return lowest;
        }

        // the least radius anywhere on phase p
        public static double Lowest(Solution solution, int p)
        {
            double t0 = solution.StartTime(p), bt = solution.EndTime(p) - t0;
            double lowest = double.PositiveInfinity;
            for (int i = 0; i <= 1000; i++)
                lowest = Min(lowest, solution.State(p, t0 + i * bt / 1000).R.magnitude);
            return lowest;
        }
    }
}
