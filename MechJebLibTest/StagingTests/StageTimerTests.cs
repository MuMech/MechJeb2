/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Staging;
using Xunit;

namespace MechJebLibTest.StagingTests
{
    public class StageTimerTests
    {
        // a universal time well past the timer's initial last-stage time (0), as VesselState.Time is in flight
        private const double T0    = 1000;
        private const double DT    = 0.02;
        private const int    STAGE = 3;

        private static StagingRuleSettings Rules(double preDelay = 0.5, double postDelay = 1.0, int limit = 0) =>
            new StagingRuleSettings { AutostagePreDelay = preDelay, AutostagePostDelay = postDelay, AutostageLimit = limit };

        [Fact]
        public void PreDelay_FiresAfterHalfSecond()
        {
            var timer = new StageTimer();
            StagingRuleSettings rules = Rules();

            // t = 0 .. 0.48: counting down
            for (int k = 0; k <= 24; k++)
                Assert.False(timer.Request(T0 + k * DT, DT, STAGE, rules), $"k = {k}");

            Assert.True(timer.Request(T0 + 25 * DT, DT, STAGE, rules));
        }

        [Fact]
        public void PreDelay_GapRestartsCountdown()
        {
            var timer = new StageTimer();
            StagingRuleSettings rules = Rules();

            for (int k = 0; k <= 10; k++)
                Assert.False(timer.Request(T0 + k * DT, DT, STAGE, rules), $"k = {k}");

            // 0.231 - 0.2 = 0.031 > 1.5 * dt: the countdown starts over at 0.231
            double restart = T0 + 0.231;
            for (int k = 0; k <= 24; k++)
                Assert.False(timer.Request(restart + k * DT, DT, STAGE, rules), $"k = {k}");

            Assert.True(timer.Request(restart + 25 * DT, DT, STAGE, rules));
        }

        [Fact]
        public void PreDelay_ZeroFiresAtOnce()
        {
            var timer = new StageTimer();
            Assert.True(timer.Request(T0, DT, STAGE, Rules(0)));
        }

        [Fact]
        public void PostDelay_BlocksAfterDecoupler()
        {
            var timer = new StageTimer();
            StagingRuleSettings rules = Rules(0);

            timer.DecouplerStaged(T0 + 10);
            timer.Fired();

            Assert.False(timer.Request(T0 + 10.5, DT, STAGE, rules));
            Assert.True(timer.Request(T0 + 11.0, DT, STAGE, rules));
        }

        [Fact]
        public void PostDelay_IgnoredWithoutDecoupler()
        {
            var timer = new StageTimer();
            StagingRuleSettings rules = Rules(0);

            timer.Fired();

            Assert.True(timer.Request(T0 + 10.1, DT, STAGE, rules));
        }

        [Fact]
        public void Limit_BlocksAtOrBelow()
        {
            var timer = new StageTimer();

            Assert.False(timer.Request(T0, DT, 3, Rules(0, limit: 3)));
            Assert.False(timer.Request(T0, DT, 0, Rules(0)));
            Assert.True(timer.Request(T0, DT, 4, Rules(0, limit: 3)));
        }

        [Fact]
        public void ModuleLimit_MaxOfRequests()
        {
            var timer = new StageTimer();
            object a = new object(), b = new object();

            Assert.Equal(0, timer.ActiveModuleLimit());

            timer.LimitRequest(a, 2);
            timer.LimitRequest(b, 4);
            Assert.Equal(4, timer.ActiveModuleLimit());

            timer.LimitRemove(b);
            Assert.Equal(2, timer.ActiveModuleLimit());

            // a user that holds no limit is ignored
            timer.LimitRemove(b);
            Assert.Equal(2, timer.ActiveModuleLimit());

            // a request again replaces the user's limit
            timer.LimitRequest(a, 1);
            Assert.Equal(1, timer.ActiveModuleLimit());

            timer.ClearLimits();
            Assert.Equal(0, timer.ActiveModuleLimit());
        }

        [Fact]
        public void Fired_StopsCountdown()
        {
            var timer = new StageTimer();
            StagingRuleSettings rules = Rules();

            for (int k = 0; k <= 15; k++)
                Assert.False(timer.Request(T0 + k * DT, DT, STAGE, rules), $"k = {k}");

            // a stage fired at 0.3 (not a decoupler): the next request, one tick later, starts the countdown over
            timer.Fired();
            for (int k = 16; k <= 40; k++)
                Assert.False(timer.Request(T0 + k * DT, DT, STAGE, rules), $"k = {k}");

            Assert.True(timer.Request(T0 + 41 * DT, DT, STAGE, rules));
        }
    }
}
