/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Throttle;
using Xunit;

namespace MechJebLibTest.ThrottleTests
{
    public class IntakePlannerTests
    {
        private static IntakeResource Resource(double requiredAtMax = 0, double required = 0, double available = 1, double provided = 0) =>
            new IntakeResource
            {
                IntakeCount           = 2,
                RequiredAtMaxThrottle = requiredAtMax,
                Required              = required,
                IntakeAvailable       = available,
                IntakeProvided        = provided
            };

        [Fact]
        public void SafeRequirement_MarginAndFloor()
        {
            // the need last frame is the floor
            Assert.Equal(12, IntakePlanner.SafeRequirement(Resource(10, 12), 5));
            Assert.Equal(1.05 * 10, IntakePlanner.SafeRequirement(Resource(10, 1), 5));
        }

        [Fact]
        public void Flameout_NoIntakeAvailable_NoLimit() =>
            Assert.Equal(1, IntakePlanner.FlameoutThrottle(Resource(10, 5, 0, 4), 10, false));

        [Fact]
        public void Flameout_OtherEngineLit_NoLimit() => Assert.Equal(1, IntakePlanner.FlameoutThrottle(Resource(10, 5, 1, 4), 10, true));

        [Fact]
        public void Flameout_Starving_Zero()
        {
            Assert.Equal(0, IntakePlanner.FlameoutThrottle(Resource(10, 5, 1, 4), 10, false));
            // equal is starving too
            Assert.Equal(0, IntakePlanner.FlameoutThrottle(Resource(10, 4, 1, 4), 10, false));
        }

        [Fact]
        public void Flameout_Ratio() => Assert.Equal(0.8, IntakePlanner.FlameoutThrottle(Resource(10, 1, 1, 8), 10, false));

        [Fact]
        public void Flameout_NaNAvailable_Limits()
        {
            // a NaN supply is not "no supply": the limit applies, as the module's "<= 0" test reads it
            Assert.False(IntakePlanner.NoLimit(Resource(10, 1, double.NaN, 8), false));
            Assert.True(IntakePlanner.NoLimit(Resource(10, 1, 0, 8), false));
        }

        private readonly List<int> _order = new List<int>();

        [Fact]
        public void Plan_OpensSmallestGroupsFirst()
        {
            // intakes 0 and 1 are a pair (group 0), intake 2 is alone (group 1)
            int[] groupOf = { 0, 0, 1 };
            double[] flow = { 1, 1, 3 };
            bool[] open = new bool[3];

            IntakePlanner.Plan(groupOf, flow, 2, 3, _order, open);

            Assert.Equal(new[] { 1, 0 }, _order);
            Assert.Equal(new[] { false, false, true }, open);
        }

        [Fact]
        public void Plan_StableOrderOnTies()
        {
            int[] groupOf = { 0, 0, 1, 1 };
            double[] flow = { 1, 1, 1, 1 };
            bool[] open = { false, false, true, true };

            IntakePlanner.Plan(groupOf, flow, 2, 1e-6, _order, open);

            Assert.Equal(new[] { 0, 1 }, _order);
            Assert.Equal(new[] { true, true, false, false }, open);
        }

        [Fact]
        public void Plan_NeedsAll()
        {
            int[] groupOf = { 0, 1, 1, 2 };
            double[] flow = { 1, 2, 2, 3 };
            bool[] open = new bool[4];

            IntakePlanner.Plan(groupOf, flow, 3, 100, _order, open);

            Assert.Equal(new[] { 0, 2, 1 }, _order);
            Assert.Equal(new[] { true, true, true, true }, open);
        }

        [Fact]
        public void Plan_OpensUntilEnough()
        {
            // the check is before each group: a group opens while the flow so far is short, even if it brings far more than needed
            int[] groupOf = { 0, 1, 2 };
            double[] flow = { 1, 5, 5 };
            bool[] open = new bool[3];

            IntakePlanner.Plan(groupOf, flow, 3, 1.5, _order, open);
            Assert.Equal(new[] { true, true, false }, open);

            // exactly enough: the next group stays closed
            IntakePlanner.Plan(groupOf, flow, 3, 1, _order, open);
            Assert.Equal(new[] { true, false, false }, open);

            // nothing needed: all closed
            IntakePlanner.Plan(groupOf, flow, 3, 0, _order, open);
            Assert.Equal(new[] { false, false, false }, open);
        }

        [Fact]
        public void Plan_GroupsLeftOrderedBySizeThenId()
        {
            // sizes 3, 1, 2, 1: the singles in id order, then the pair, then the triple
            int[] groupOf = { 0, 0, 0, 1, 2, 2, 3 };
            double[] flow = { 1, 1, 1, 1, 1, 1, 1 };
            bool[] open = new bool[7];

            IntakePlanner.Plan(groupOf, flow, 4, 2.5, _order, open);

            Assert.Equal(new[] { 1, 3, 2, 0 }, _order);
            Assert.Equal(new[] { false, false, false, true, true, true, true }, open);
        }

        [Fact]
        public void Plan_DoesNotAllocate()
        {
            // lists, as the module passes them
            var groupOf = new List<int> { 0, 0, 1, 2 };
            var flow = new List<double> { 1, 1, 3, 2 };
            bool[] open = new bool[4];
            IntakePlanner.Plan(groupOf, flow, 3, 3, _order, open);

            AssertionExtensions.ShouldNotAllocate(() => IntakePlanner.Plan(groupOf, flow, 3, 3, _order, open));
        }
    }
}
