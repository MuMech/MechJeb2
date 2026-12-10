/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Staging;
using Xunit;

namespace MechJebLibTest.StagingTests
{
    public class StagingControllerTests
    {
        // a universal time well past the timer's initial last-stage time (0), as VesselState.Time is in flight
        private const double T0 = 1000;
        private const double DT = 0.02;

        private static StagingRuleSettings Rules(double preDelay = 0.5) =>
            new StagingRuleSettings
            {
                AutostagePreDelay       = preDelay,
                AutostagePostDelay      = 1.0,
                ClampAutoStageThrustPct = 0.99,
                FairingMaxDynamicPressure = 5000,
                HotStagingLeadTime      = 2,
                DropSolidsTwrPct        = 0.5
            };

        private static StagingInputs Inputs() =>
            new StagingInputs { CurrentStage = 3, ThrustLastFrame = 100, ThrustMaxThrottle = 100, HasAtmosphere = true };

        // no active engines: the rules answer STAGE
        private static FakePredicates NoActiveEngines()
        {
            var p = FakePredicates.Create();
            p.True.Clear();
            return p;
        }

        [Fact]
        public void Step_StageRequested_FiresAfterPreDelay()
        {
            var controller = new StagingController();
            FakePredicates p = NoActiveEngines();
            StagingInputs inputs = Inputs();
            StagingRuleSettings rules = Rules();

            // t = 0 .. 0.48: the pre-delay counts down
            for (int k = 0; k <= 24; k++)
            {
                StagingCommand c = controller.Step(ref p, inputs, rules, T0 + k * DT, DT);
                Assert.False(c.StageNow, $"k = {k}");
                Assert.False(c.UllageRcs);
                Assert.False(c.ResetAttitude);
            }

            Assert.True(controller.Step(ref p, inputs, rules, T0 + 25 * DT, DT).StageNow);
        }

        [Fact]
        public void Step_HoldClamps_ResetsAttitude()
        {
            var controller = new StagingController();
            FakePredicates p = FakePredicates.Create();
            p.True.Add("ReleasesClamps(2)");
            StagingInputs inputs = Inputs();
            inputs.ThrustLastFrame = 50;

            StagingCommand c = controller.Step(ref p, inputs, Rules(0), T0, DT);

            Assert.True(c.ResetAttitude);
            Assert.False(c.StageNow);
            Assert.False(c.UllageRcs);
        }

        [Fact]
        public void Step_UllageHold()
        {
            var controller = new StagingController();
            FakePredicates p = FakePredicates.Create();
            p.True.Add("HasUnstableEngines(2)");
            p.True.Add(nameof(FakePredicates.HasEnabledRcs));
            StagingInputs inputs = Inputs();
            inputs.AutoRcsUllaging = true;
            inputs.LastThrottle    = 1;

            StagingCommand c = controller.Step(ref p, inputs, Rules(0), T0, DT);

            Assert.True(c.UllageRcs);
            Assert.False(c.StageNow);
            Assert.False(c.ResetAttitude);
        }

        [Fact]
        public void Step_None_DoesNotTouchTimer()
        {
            var controller = new StagingController();
            FakePredicates p = NoActiveEngines();
            StagingInputs inputs = Inputs();
            StagingRuleSettings rules = Rules();

            // asked from 0 to 0.2 s
            for (int k = 0; k <= 10; k++)
                Assert.False(controller.Step(ref p, inputs, rules, T0 + k * DT, DT).StageNow, $"k = {k}");

            // 0.3 s of NONE (an engine below still burns): no request reaches the timer
            p.True.Add("DecouplesActiveOrIdleEngineOrTank(2)");
            p.True.Add("HasActiveEngines(3)");
            for (int k = 11; k <= 25; k++)
                Assert.False(controller.Step(ref p, inputs, rules, T0 + k * DT, DT).StageNow, $"k = {k}");

            // asked again: the gap restarts the countdown, so it fires 0.5 s after the restart, not at once
            p.True.Clear();
            double restart = T0 + 26 * DT;
            for (int k = 0; k <= 24; k++)
                Assert.False(controller.Step(ref p, inputs, rules, restart + k * DT, DT).StageNow, $"k = {k}");

            Assert.True(controller.Step(ref p, inputs, rules, restart + 25 * DT, DT).StageNow);
        }
    }
}
