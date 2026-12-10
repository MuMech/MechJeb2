/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Utils;

namespace MechJebLib.Throttle
{
    /// <summary>One resource that air intakes provide (intake air), in kg/s.</summary>
    public struct IntakeResource
    {
        /// <summary>The intakes that take this resource in.</summary>
        public int IntakeCount;

        /// <summary>What the engines that burn it need at full throttle.</summary>
        public double RequiredAtMaxThrottle;

        /// <summary>What they needed last frame: it takes time for engines to spin down.</summary>
        public double Required;

        /// <summary>What every intake could take in, open or closed.</summary>
        public double IntakeAvailable;

        /// <summary>What the open intakes take in.</summary>
        public double IntakeProvided;
    }

    /// <summary>
    ///     "Prevent jet flameout" and "Manage air intakes": the throttle that keeps the jets fed by their intakes, and which intakes
    ///     to open for the air they need.
    /// </summary>
    public static class IntakePlanner
    {
        /// <summary>
        ///     The air to plan for: the need at full throttle with the safety margin, and at least the need last frame. It can be zero,
        ///     with intakes but no jet.
        /// </summary>
        public static double SafeRequirement(in IntakeResource r, double flameoutSafetyPct)
        {
            double margin = 1 + 0.01 * flameoutSafetyPct;
            return Math.Max(margin * r.RequiredAtMaxThrottle, r.Required);
        }

        /// <summary>
        ///     No limit from this resource: no intake can take any of it in, open or closed (vacuum, or air too thin for every intake), so
        ///     the engines that need it give no thrust at any throttle and a limit would only stop the other engines; or an engine that
        ///     needs no intake is lit, which a limit would starve to keep the jets lit. A NaN supply limits.
        /// </summary>
        public static bool NoLimit(in IntakeResource r, bool otherEngineLit) => r.IntakeAvailable <= 0 || otherEngineLit;

        /// <summary>
        ///     The highest throttle this resource allows: 1 with no limit, 0 when the open intakes give no more than the need last frame
        ///     (the jets would flame out now), else what the open intakes give over the safe requirement.
        /// </summary>
        public static double FlameoutThrottle(in IntakeResource r, double safeRequirement, bool otherEngineLit)
        {
            if (NoLimit(r, otherEngineLit))
                return 1;

            double provided = r.IntakeProvided;
            if (r.Required >= provided)
                return 0;

            return provided / safeRequirement;
        }

        /// <summary>
        ///     Which intakes to open for the required flow: the symmetry groups from the smallest up (a stable sort, so ties keep their
        ///     group order and the same intakes always open), each opened whole while the flow of the groups opened so far is under
        ///     the requirement, the others closed.
        /// </summary>
        /// <param name="groupOf">Each intake's symmetry group, 0 to groupCount - 1.</param>
        /// <param name="flow">Each intake's predicted mass flow, added in index order within its group.</param>
        /// <param name="groupCount">The number of groups.</param>
        /// <param name="requiredFlow">The flow to provide.</param>
        /// <param name="order">A buffer: the groups in the order they were considered.</param>
        /// <param name="open">Out: whether each intake should be open.</param>
        public static void Plan(IReadOnlyList<int> groupOf, IReadOnlyList<double> flow, int groupCount, double requiredFlow, List<int> order,
            bool[] open)
        {
            int n = groupOf.Count;
            Check.True(flow.Count == n);
            Check.True(open.Length >= n);

            // stable insertion sort on the group size
            order.Clear();
            for (int g = 0; g < groupCount; g++)
            {
                int size = GroupSize(groupOf, g);
                int pos = order.Count;
                while (pos > 0 && GroupSize(groupOf, order[pos - 1]) > size)
                    pos--;
                order.Insert(pos, g);
            }

            double flowSoFar = 0;
            for (int o = 0; o < order.Count; o++)
            {
                int g = order[o];
                bool openGroup = flowSoFar < requiredFlow;
                for (int i = 0; i < n; i++)
                {
                    if (groupOf[i] != g)
                        continue;

                    open[i] = openGroup;
                    if (openGroup)
                        flowSoFar += flow[i];
                }
            }
        }

        private static int GroupSize(IReadOnlyList<int> groupOf, int g)
        {
            int size = 0;
            for (int i = 0; i < groupOf.Count; i++)
                if (groupOf[i] == g)
                    size++;
            return size;
        }
    }
}
