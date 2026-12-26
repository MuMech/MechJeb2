/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Staging;
using Xunit;

namespace MechJebLibTest.StagingTests
{
    /// <summary>
    ///     A predicate provider with configured answers: a predicate is true when "Name(stage)" (or "AnyFailedEngines") is in
    ///     <see cref="True" />, so a question about the wrong stage gets false. Each call appends the member's name to
    ///     <see cref="Log" />.
    /// </summary>
    public struct FakePredicates : IStagingPredicates
    {
        public List<string>    Log;
        public HashSet<string> True;
        public double          BurnTime;

        public static FakePredicates Create() =>
            new FakePredicates { Log = new List<string>(), True = new HashSet<string> { "HasActiveEngines(3)" }, BurnTime = 0 };

        private bool Ask(string name, int stage)
        {
            Log.Add(name);
            return True.Contains($"{name}({stage})");
        }

        public void BeginTick() => Log.Add(nameof(BeginTick));

        public bool DecouplesActiveOrIdleEngineOrTank(int stage) => Ask(nameof(DecouplesActiveOrIdleEngineOrTank), stage);
        public bool ReleasesClamps(int stage)                    => Ask(nameof(ReleasesClamps), stage);
        public bool HasUnstableEngines(int stage)                => Ask(nameof(HasUnstableEngines), stage);
        public bool HasStayingChutes(int stage)                  => Ask(nameof(HasStayingChutes), stage);
        public bool HasActiveEngines(int stage)                  => Ask(nameof(HasActiveEngines), stage);
        public bool HasPayloadFairing(int stage)                 => Ask(nameof(HasPayloadFairing), stage);
        public bool IsPayloadFairingOnlyStage(int stage)         => Ask(nameof(IsPayloadFairingOnlyStage), stage);
        public bool HasEngines(int stage)                        => Ask(nameof(HasEngines), stage);
        public bool FiresDecoupler(int stage)                    => Ask(nameof(FiresDecoupler), stage);
        public bool DecouplesDeactivatedEngineOrTank(int stage)  => Ask(nameof(DecouplesDeactivatedEngineOrTank), stage);

        public double LastNonZeroDVStageBurnTime()
        {
            Log.Add(nameof(LastNonZeroDVStageBurnTime));
            return BurnTime;
        }

        public bool HasEnabledRcs()
        {
            Log.Add(nameof(HasEnabledRcs));
            return True.Contains(nameof(HasEnabledRcs));
        }

        public bool AnyFailedEngines()
        {
            Log.Add(nameof(AnyFailedEngines));
            return True.Contains(nameof(AnyFailedEngines));
        }
    }

    public class StagingDecisionTests
    {
        private static StagingRuleSettings Rules() =>
            new StagingRuleSettings
            {
                ClampAutoStageThrustPct = 0.99, FairingMaxDynamicPressure = 5000, HotStagingLeadTime = 2, DropSolidsTwrPct = 0.5
            };

        private static StagingInputs Inputs() =>
            new StagingInputs { CurrentStage = 3, ThrustLastFrame = 100, ThrustMaxThrottle = 100, HasAtmosphere = true };

        private static FakePredicates With(params string[] trueAnswers)
        {
            var p = FakePredicates.Create();
            foreach (string a in trueAnswers)
                p.True.Add(a);
            return p;
        }

        private static StagingAction Decide(ref FakePredicates p, StagingInputs i, StagingRuleSettings r) => StagingDecision.Decide(ref p, i, r);

        [Fact]
        public void Decide_StageZero_AsksNothing()
        {
            FakePredicates p = With();
            StagingInputs i = Inputs();
            i.CurrentStage = 0;
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, Rules()));
            Assert.Empty(p.Log);
        }

        [Fact]
        public void Decide_AtUserLimit_AsksNothing()
        {
            FakePredicates p = With();
            StagingRuleSettings r = Rules();
            r.AutostageLimit = 3;
            Assert.Equal(StagingAction.NONE, Decide(ref p, Inputs(), r));
            Assert.Empty(p.Log);
        }

        [Fact]
        public void Decide_WaitingFirstStaging_AsksNothing()
        {
            FakePredicates p = With();
            StagingInputs i = Inputs();
            i.WaitingForFirstStaging = true;
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, Rules()));
            Assert.Empty(p.Log);
        }

        [Fact]
        public void HardLimitHolds_OnlyWhereDecideAsksNothing()
        {
            StagingInputs waiting = Inputs();
            waiting.WaitingForFirstStaging = true;
            StagingInputs stageZero = Inputs();
            stageZero.CurrentStage = 0;
            StagingRuleSettings atLimit = Rules();
            atLimit.AutostageLimit = 3;
            Assert.True(StagingDecision.HardLimitHolds(waiting, Rules()));
            Assert.True(StagingDecision.HardLimitHolds(stageZero, Rules()));
            Assert.True(StagingDecision.HardLimitHolds(Inputs(), atLimit));

            // an autopilot's stage limit asks the fairing questions, so it is no hard limit
            StagingInputs moduleLimit = Inputs();
            moduleLimit.ActiveModuleLimit = 3;
            Assert.False(StagingDecision.HardLimitHolds(moduleLimit, Rules()));
            Assert.False(StagingDecision.HardLimitHolds(Inputs(), Rules()));
        }

        [Fact]
        public void ModuleLimit_FairingOnly_Stages()
        {
            FakePredicates p = With("IsPayloadFairingOnlyStage(2)");
            StagingInputs i = Inputs();
            i.ActiveModuleLimit = 3;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, Rules()));
            Assert.DoesNotContain("BeginTick", p.Log);
        }

        // a coast on rails can meet the fairing conditions: the vessel is packed, so the fairing waits for the warp to end
        [Fact]
        public void ModuleLimit_FairingOnlyOnRails_WaitsForTheWarpToEnd()
        {
            FakePredicates p = With("IsPayloadFairingOnlyStage(2)");
            StagingInputs i = Inputs();
            i.ActiveModuleLimit = 3;
            i.OnRails = true;
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, Rules()));

            i.OnRails = false;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, Rules()));
        }

        [Fact]
        public void ModuleLimit_Other_None()
        {
            FakePredicates p = With();
            StagingInputs i = Inputs();
            i.ActiveModuleLimit = 3;
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, Rules()));
        }

        [Fact]
        public void LiveEngineBelow_Holds()
        {
            FakePredicates p = With("DecouplesActiveOrIdleEngineOrTank(2)");
            Assert.Equal(StagingAction.NONE, Decide(ref p, Inputs(), Rules()));
        }

        [Fact]
        public void LiveEngineBelow_ClampsOverride()
        {
            FakePredicates p = With("DecouplesActiveOrIdleEngineOrTank(2)", "ReleasesClamps(2)");
            StagingInputs i = Inputs();
            i.ThrustLastFrame = 50;
            Assert.Equal(StagingAction.HOLD_CLAMPS, Decide(ref p, i, Rules()));
        }

        [Fact]
        public void UnstableUllage_HoldsForRcs()
        {
            FakePredicates p = With("HasUnstableEngines(2)", "HasEnabledRcs");
            StagingInputs i = Inputs();
            i.AutoRcsUllaging = true;
            i.LastThrottle    = 0.5;
            Assert.Equal(StagingAction.HOLD_FOR_ULLAGE_RCS, Decide(ref p, i, Rules()));
        }

        // the RCS part walk is asked only inside the ullage rule, after HasUnstableEngines and AutoRcsUllaging, before the throttle
        [Fact]
        public void CallOrder_HasEnabledRcs_AskedOnlyInTheUllageRule()
        {
            StagingInputs i = Inputs();
            i.AutoRcsUllaging = true;
            i.LastThrottle    = 0.5;

            // stable ullage: not asked
            FakePredicates p = With("HasEnabledRcs");
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, Rules()));
            Assert.DoesNotContain("HasEnabledRcs", p.Log);

            // unstable, RCS ullage off: not asked
            p = With("HasUnstableEngines(2)", "HasEnabledRcs");
            StagingInputs off = i;
            off.AutoRcsUllaging = false;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, off, Rules()));
            Assert.DoesNotContain("HasEnabledRcs", p.Log);

            // unstable, RCS ullage on: asked right after HasUnstableEngines, even at throttle 0 (the throttle is checked after it)
            p = With("HasUnstableEngines(2)");
            StagingInputs idle = i;
            idle.LastThrottle = 0;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, idle, Rules()));
            Assert.Equal(new[] { "BeginTick", "DecouplesActiveOrIdleEngineOrTank", "HasUnstableEngines", "HasEnabledRcs", "HasStayingChutes" },
                p.Log.GetRange(0, 5));

            // no enabled RCS: no hold
            p = With("HasUnstableEngines(2)");
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, Rules()));

            // never asked at the module limit
            p = With("HasUnstableEngines(2)", "HasEnabledRcs");
            StagingInputs limited = i;
            limited.ActiveModuleLimit = 3;
            Assert.Equal(StagingAction.NONE, Decide(ref p, limited, Rules()));
            Assert.DoesNotContain("HasEnabledRcs", p.Log);
        }

        [Fact]
        public void StayingChute_BeforeDeadEngineDrop()
        {
            FakePredicates p = With("HasStayingChutes(2)", "DecouplesDeactivatedEngineOrTank(2)");
            Assert.Equal(StagingAction.NONE, Decide(ref p, Inputs(), Rules()));
            Assert.DoesNotContain("DecouplesDeactivatedEngineOrTank", p.Log);
        }

        [Fact]
        public void NoActiveEngines_Stages()
        {
            FakePredicates p = With();
            p.True.Remove("HasActiveEngines(3)");
            Assert.Equal(StagingAction.STAGE, Decide(ref p, Inputs(), Rules()));
            Assert.DoesNotContain("HasPayloadFairing", p.Log);
        }

        [Fact]
        public void Fairing_QTooHigh_Waits()
        {
            FakePredicates p = With("HasPayloadFairing(2)");
            StagingInputs i = Inputs();
            i.DynamicPressure = 6000;
            StagingRuleSettings r = Rules();
            r.FairingMaxDynamicPressureEnabled = true;
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, r));
        }

        [Fact]
        public void Fairing_NoAtmosphere_NoWait()
        {
            FakePredicates p = With("HasPayloadFairing(2)");
            StagingInputs i = Inputs();
            i.DynamicPressure = 6000;
            i.HasAtmosphere   = false;
            StagingRuleSettings r = Rules();
            r.FairingMaxDynamicPressureEnabled = true;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, r));
        }

        private static StagingRuleSettings HotStagingRules()
        {
            StagingRuleSettings r = Rules();
            r.HotStaging = true;
            return r;
        }

        [Fact]
        public void HotStaging_LeadTimeNotReached_Waits()
        {
            FakePredicates p = With("HasEngines(2)");
            p.BurnTime = 5;
            Assert.Equal(StagingAction.NONE, Decide(ref p, Inputs(), HotStagingRules()));
        }

        [Fact]
        public void HotStaging_UnknownBurnTime_Waits()
        {
            FakePredicates p = With("HasEngines(2)");
            p.BurnTime = double.PositiveInfinity;
            Assert.Equal(StagingAction.NONE, Decide(ref p, Inputs(), HotStagingRules()));
        }

        [Fact]
        public void HotStaging_Off_BurnTimeNeverAsked()
        {
            FakePredicates p = With("HasEngines(2)");
            p.BurnTime = 5;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, Inputs(), Rules()));
            Assert.DoesNotContain("LastNonZeroDVStageBurnTime", p.Log);
        }

        // hot staging holds only while the last stage burns longer than the lead time: at the lead time it stages
        [Fact]
        public void HotStaging_LeadTimeReached_Stages()
        {
            FakePredicates p = With("HasEngines(2)");
            p.BurnTime = 2;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, Inputs(), HotStagingRules()));
            Assert.Contains("LastNonZeroDVStageBurnTime", p.Log);
        }

        // a next stage that fires a decoupler, or releases the clamps, isn't held for hot staging
        [Theory]
        [InlineData("FiresDecoupler(2)")]
        [InlineData("ReleasesClamps(2)")]
        public void HotStaging_DecouplerOrClampsInNextStage_Stages(string answer)
        {
            FakePredicates p = With("HasEngines(2)", answer);
            p.BurnTime = 5;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, Inputs(), HotStagingRules()));
            Assert.DoesNotContain("LastNonZeroDVStageBurnTime", p.Log);
        }

        // under an autopilot's stage limit a stage of payload fairings alone still waits for the fairing conditions
        [Fact]
        public void ModuleLimit_FairingOnly_ConditionNotMet_Waits()
        {
            FakePredicates p = With("IsPayloadFairingOnlyStage(2)", "HasPayloadFairing(2)");
            StagingInputs i = Inputs();
            i.ActiveModuleLimit = 3;
            i.DynamicPressure   = 6000;
            StagingRuleSettings r = Rules();
            r.FairingMaxDynamicPressureEnabled = true;
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, r));
            Assert.Equal(new[] { "IsPayloadFairingOnlyStage", "HasPayloadFairing" }, p.Log);
        }

        [Fact]
        public void DeadEngine_Dropped()
        {
            FakePredicates p = With("DecouplesDeactivatedEngineOrTank(2)");
            Assert.Equal(StagingAction.STAGE, Decide(ref p, Inputs(), Rules()));
        }

        [Fact]
        public void Clamps_LowThrust_Hold()
        {
            FakePredicates p = With("ReleasesClamps(2)");
            StagingInputs i = Inputs();
            i.ThrustLastFrame = 90;
            Assert.Equal(StagingAction.HOLD_CLAMPS, Decide(ref p, i, Rules()));
        }

        [Fact]
        public void Clamps_NoThrust_Hold()
        {
            FakePredicates p = With("ReleasesClamps(2)");
            StagingInputs i = Inputs();
            i.ThrustMaxThrottle = 0;
            Assert.Equal(StagingAction.HOLD_CLAMPS, Decide(ref p, i, Rules()));
        }

        [Fact]
        public void Clamps_FailedEngine_Hold()
        {
            FakePredicates p = With("ReleasesClamps(2)", "AnyFailedEngines");
            Assert.Equal(StagingAction.HOLD_CLAMPS, Decide(ref p, Inputs(), Rules()));
        }

        [Fact]
        public void Clamps_FullThrust_Stage()
        {
            FakePredicates p = With("ReleasesClamps(2)");
            Assert.Equal(StagingAction.STAGE, Decide(ref p, Inputs(), Rules()));
        }

        [Fact]
        public void CallOrder_FullThrust_AsksFailedNotClamps()
        {
            FakePredicates p = With();
            Assert.Equal(StagingAction.STAGE, Decide(ref p, Inputs(), HotStagingRules()));
            Assert.Equal(new[]
            {
                "BeginTick", "DecouplesActiveOrIdleEngineOrTank", "HasUnstableEngines", "HasStayingChutes", "HasActiveEngines",
                "HasPayloadFairing", "HasEngines", "DecouplesDeactivatedEngineOrTank", "AnyFailedEngines"
            }, p.Log);
        }

        [Fact]
        public void CallOrder_LowThrust_AsksClampsNotFailed()
        {
            FakePredicates p = With();
            StagingInputs i = Inputs();
            i.ThrustLastFrame = 50;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, HotStagingRules()));
            Assert.Equal(new[]
            {
                "BeginTick", "DecouplesActiveOrIdleEngineOrTank", "HasUnstableEngines", "HasStayingChutes", "HasActiveEngines",
                "HasPayloadFairing", "HasEngines", "DecouplesDeactivatedEngineOrTank", "ReleasesClamps"
            }, p.Log);
        }

        // ---- regressions: one test per staging-rule bug fixed earlier, named after its PR ----

        // #2295: under an autopilot's stage limit only a stage of payload fairings alone goes, and nothing else is asked after it
        [Fact]
        public void Pr2295_ModuleLimit_FairingOnlyStageGoesAlone()
        {
            FakePredicates p = With("IsPayloadFairingOnlyStage(2)", "HasPayloadFairing(2)");
            StagingInputs i = Inputs();
            i.ActiveModuleLimit = 3;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, Rules()));
            Assert.Equal(new[] { "IsPayloadFairingOnlyStage", "HasPayloadFairing" }, p.Log);

            // a stage that isn't fairings alone (an engine's in a coast) waits for the limit
            p = With("HasPayloadFairing(2)", "DecouplesDeactivatedEngineOrTank(2)");
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, Rules()));
            Assert.Equal(new[] { "IsPayloadFairingOnlyStage" }, p.Log);
        }

        // #2357: the clamp release percentage is a fraction (0.99): 99.5 % of the thrust releases, 98 % holds
        [Fact]
        public void Pr2357_ClampThrustPct_IsAFraction()
        {
            FakePredicates p = With("ReleasesClamps(2)");
            StagingInputs i = Inputs();
            i.ThrustLastFrame = 99.5;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, Rules()));

            p                 = With("ReleasesClamps(2)");
            i.ThrustLastFrame = 98;
            Assert.Equal(StagingAction.HOLD_CLAMPS, Decide(ref p, i, Rules()));
        }

        // #2403: a staying parachute isn't fired by the no-active-engines rule (a stage that runs dry in orbit)
        [Fact]
        public void Pr2403_StayingChute_NotFiredWithNoActiveEngine()
        {
            FakePredicates p = With("HasStayingChutes(2)");
            p.True.Remove("HasActiveEngines(3)");
            Assert.Equal(StagingAction.NONE, Decide(ref p, Inputs(), Rules()));
            Assert.DoesNotContain("HasActiveEngines", p.Log);
        }

        // #2442: a fairing condition switched off isn't checked
        [Fact]
        public void Pr2442_FairingConditionOff_NotChecked()
        {
            FakePredicates p = With("HasPayloadFairing(2)");
            StagingInputs i = Inputs();
            i.DynamicPressure = 6000;
            i.AltitudeASL     = 1000;
            i.AerothermalFlux = 5000;
            StagingRuleSettings r = Rules();
            r.FairingMinAltitude        = 50000;
            r.FairingMaxAerothermalFlux = 1135;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, r));

            foreach (int k in new[] { 0, 1, 2 })
            {
                StagingRuleSettings on = r;
                on.FairingMaxDynamicPressureEnabled = k == 0;
                on.FairingMinAltitudeEnabled        = k == 1;
                on.FairingMaxAerothermalFluxEnabled = k == 2;
                p                                   = With("HasPayloadFairing(2)");
                Assert.Equal(StagingAction.NONE, Decide(ref p, i, on));
            }
        }

        // #2704: no thrust at all holds the clamps (0 / 0 is NaN, which no comparison holds them with). Its other staging fixes,
        // the fairing conditions without an atmosphere and the unknown burn time of hot staging, are the cases below and
        // HotStaging_UnknownBurnTime_Waits.
        [Fact]
        public void Pr2704_Clamps_NoThrustHolds()
        {
            FakePredicates p = With("ReleasesClamps(2)");
            StagingInputs i = Inputs();
            i.ThrustLastFrame   = 0;
            i.ThrustMaxThrottle = 0;
            Assert.Equal(StagingAction.HOLD_CLAMPS, Decide(ref p, i, Rules()));
        }

        // #2704: the fairing conditions apply only on a body with an atmosphere
        [Fact]
        public void Pr2704_Fairing_NoAtmosphere_Stages()
        {
            FakePredicates p = With("HasPayloadFairing(2)");
            StagingInputs i = Inputs();
            i.HasAtmosphere = false;
            i.AltitudeASL   = 0;
            StagingRuleSettings r = Rules();
            r.FairingMinAltitudeEnabled = true;
            r.FairingMinAltitude        = 50000;
            Assert.Equal(StagingAction.STAGE, Decide(ref p, i, r));
        }

        // #2844: a chosen fairing holds its whole stage, the dead engines and tanks it drops included
        [Fact]
        public void Pr2844_Fairing_HoldsDeadEngineDrop()
        {
            FakePredicates p = With("HasPayloadFairing(2)", "DecouplesDeactivatedEngineOrTank(2)");
            StagingInputs i = Inputs();
            i.DynamicPressure = 6000;
            StagingRuleSettings r = Rules();
            r.FairingMaxDynamicPressureEnabled = true;
            Assert.Equal(StagingAction.NONE, Decide(ref p, i, r));
            Assert.DoesNotContain("DecouplesDeactivatedEngineOrTank", p.Log);
        }
    }
}
