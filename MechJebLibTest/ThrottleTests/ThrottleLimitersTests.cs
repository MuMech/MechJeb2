/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Throttle;
using Xunit;

namespace MechJebLibTest.ThrottleTests
{
    public class ThrottleLimitersTests
    {
        [Fact]
        public void DynamicPressure_UnderMax_IsFull() => Assert.Equal(1, ThrottleLimiters.DynamicPressureThrottle(19000, 20000), 9);

        [Fact]
        public void DynamicPressure_5PctOver_Is025() => Assert.Equal(0.25, ThrottleLimiters.DynamicPressureThrottle(21000, 20000), 9);

        [Fact]
        public void DynamicPressure_MaxZero_IsFull() => Assert.Equal(1, ThrottleLimiters.DynamicPressureThrottle(50000, 0), 9);

        [Fact]
        public void Temperature_UnderMargin_IsFull() => Assert.Equal(1, ThrottleLimiters.TemperatureThrottle(0.94), 9);

        // the margin is the float 0.05f, 0.0500000007, so the result is 0.599999991: equal to 0.6 to 7 places, not 9
        [Fact]
        public void Temperature_097_Is06() => Assert.Equal(0.6, ThrottleLimiters.TemperatureThrottle(0.97), 7);

        [Fact]
        public void Acceleration_HalfOfMax() => Assert.Equal(0.5, ThrottleLimiters.AccelerationThrottle(40, 0, 80), 9);

        // no throttle range (throttle-locked SRBs, engines that can't throttle): not limited
        [Fact]
        public void Acceleration_NoRange_IsFull()
        {
            Assert.Equal(1, ThrottleLimiters.AccelerationThrottle(40, 0, 0), 9);
            Assert.Equal(1, ThrottleLimiters.AccelerationThrottle(40, 10, 10), 9);
        }

        [Fact]
        public void Acceleration_Floor() => Assert.Equal(0.01, ThrottleLimiters.AccelerationThrottle(0.1, 0, 80), 9);

        [Fact]
        public void Electric_Mid_Is05() => Assert.Equal(0.5, ThrottleLimiters.ElectricThrottle(10, 100, 0.05, 0.15), 9);

        [Fact]
        public void Electric_BelowLo_Is0() => Assert.Equal(0, ThrottleLimiters.ElectricThrottle(4, 100, 0.05, 0.15), 9);

        // an amount of 0 is at or under the low mark of 0, which returns 0 before the divide guard
        [Fact]
        public void Electric_NoCapacity_IsZero() => Assert.Equal(0, ThrottleLimiters.ElectricThrottle(0, 0, 0.05, 0.15), 9);

        [Fact]
        public void Apply_NoLimits_PassesRequest()
        {
            LimiterResult r = ThrottleLimiters.Apply(0.7, default, default, default);
            Assert.Equal(0.7, r.Throttle, 9);
            Assert.Equal(1, r.ThrottleLimit, 9);
            Assert.Equal(1, r.ThrottleFixedLimit, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
            Assert.False(r.IgnitionPrevented);
            Assert.False(r.UllageRcs);
        }

        private static LimiterInputs QInputs(bool brakingToLand = false) =>
            new LimiterInputs { DynamicPressure = 21000, BrakingToLand = brakingToLand };

        private static ThrustLimits QLimits() => new ThrustLimits { LimitDynamicPressure = true, MaxDynamicPressure = 20000 };

        [Fact]
        public void Apply_QLimitBinding()
        {
            LimiterResult r = ThrottleLimiters.Apply(1, QInputs(), default, QLimits());
            Assert.Equal(0.25, r.Throttle, 9);
            Assert.Equal(LimitMode.DYNAMIC_PRESSURE, r.Limiter);
            Assert.Equal(0.25, r.ThrottleFixedLimit, 9);
            Assert.Equal(0.25, r.ThrottleLimit, 9);
        }

        [Fact]
        public void Apply_QLimitNotBinding_LimiterNone()
        {
            LimiterResult r = ThrottleLimiters.Apply(0.1, QInputs(), default, QLimits());
            Assert.Equal(0.1, r.Throttle, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
            Assert.Equal(0.25, r.ThrottleLimit, 9);
        }

        [Fact]
        public void Apply_BrakingToLand_SkipsQ()
        {
            LimiterResult r = ThrottleLimiters.Apply(1, QInputs(true), default, QLimits());
            Assert.Equal(1, r.Throttle, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
        }

        [Fact]
        public void Apply_ThrottleCapThenQ_LowerWins()
        {
            ThrustLimits limits = QLimits();
            limits.LimitThrottle = true;
            limits.MaxThrottle   = 0.8;
            LimiterResult r = ThrottleLimiters.Apply(1, QInputs(), default, limits);
            Assert.Equal(0.25, r.Throttle, 9);
            Assert.Equal(LimitMode.DYNAMIC_PRESSURE, r.Limiter);
        }

        [Fact]
        public void Apply_MinThrottleAuthority()
        {
            ThrustLimits limits = QLimits();
            limits.LimiterMinThrottle = true;
            limits.MinThrottle        = 0.3;
            LimiterResult r = ThrottleLimiters.Apply(1, QInputs(), default, limits);
            Assert.Equal(0.3f, r.ThrottleLimit, 9);
            Assert.Equal(0.3f, r.ThrottleFixedLimit, 9);
            Assert.Equal(0.3f, r.Throttle, 9);
            Assert.Equal(LimitMode.MIN_THROTTLE, r.Limiter);
        }

        [Fact]
        public void Apply_MinThrottle_NoOtherLimiter_Inactive()
        {
            var limits = new ThrustLimits { LimiterMinThrottle = true, MinThrottle = 0.3 };
            LimiterResult r = ThrottleLimiters.Apply(0.1, default, default, limits);
            Assert.Equal(0.1, r.Throttle, 9);
            Assert.Equal(1, r.ThrottleLimit, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
        }

        [Fact]
        public void Apply_UnstableIgnition()
        {
            var ullage = new UllageInputs { LowestUllage = 0.99 };
            var limits = new ThrustLimits { LimitToPreventUnstableIgnition = true };
            LimiterResult r = ThrottleLimiters.Apply(0.5, default, ullage, limits);
            Assert.Equal(0, r.Throttle, 9);
            Assert.Equal(0, r.ThrottleLimit, 9);
            Assert.Equal(1, r.ThrottleFixedLimit, 9);
            Assert.Equal(LimitMode.UNSTABLE_IGNITION, r.Limiter);
            Assert.True(r.IgnitionPrevented);
        }

        [Fact]
        public void Apply_UllageHoldsBeforeIgnition()
        {
            var ullage = new UllageInputs { RealFuelsLoaded = true, HasEnabledRcs = true, LowestUllage = 0.9, LastThrottle = 0 };
            var limits = new ThrustLimits { AutoRCSUllaging = true, LimitToPreventUnstableIgnition = true };
            LimiterResult r = ThrottleLimiters.Apply(0.5, default, ullage, limits);
            Assert.Equal(0, r.Throttle, 9);
            Assert.Equal(LimitMode.AUTO_RCS_ULLAGE, r.Limiter);
            Assert.True(r.UllageRcs);
            Assert.False(r.IgnitionPrevented);
        }

        [Fact]
        public void Apply_NaNRequest_IsZero()
        {
            LimiterResult r = ThrottleLimiters.Apply(double.NaN, default, default, default);
            Assert.Equal(0, r.Throttle, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
        }

        // a NaN limit loses every "limit < ThrottleLimit" test, so its limiter is skipped
        [Fact]
        public void Apply_NaNInputs_SkipLimiters()
        {
            var inputs = new LimiterInputs
            {
                DynamicPressure       = double.NaN,
                MaxTempRatio          = double.NaN,
                MinThrustAcceleration = double.NaN,
                MaxThrustAcceleration = double.NaN,
                ElectricEngineRunning = true,
                ElectricAmount        = double.NaN,
                ElectricCapacity      = double.NaN,
                FlameoutThrottle      = double.NaN
            };
            var ullage = new UllageInputs { LowestUllage = double.NaN };
            var limits = new ThrustLimits
            {
                LimitThrottle                  = true,
                MaxThrottle                    = 1,
                LimitDynamicPressure           = true,
                MaxDynamicPressure             = 20000,
                LimitToPreventOverheats        = true,
                LimitAcceleration              = true,
                MaxAcceleration                = 40,
                ElectricThrottle               = true,
                ElectricThrottleLo             = 0.05,
                ElectricThrottleHi             = 0.15,
                LimitToPreventFlameout         = true,
                LimiterMinThrottle             = true,
                MinThrottle                    = 0.3,
                LimitToPreventUnstableIgnition = true
            };
            LimiterResult r = ThrottleLimiters.Apply(0.7, inputs, ullage, limits);
            Assert.Equal(0.7, r.Throttle, 9);
            Assert.Equal(1, r.ThrottleLimit, 9);
            Assert.Equal(1, r.ThrottleFixedLimit, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
            Assert.False(r.IgnitionPrevented);
        }

        [Fact]
        public void Apply_FlameoutLimit()
        {
            var inputs = new LimiterInputs { FlameoutThrottle = 0.4 };
            var limits = new ThrustLimits { LimitToPreventFlameout = true };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(0.4f, r.Throttle, 9);
            Assert.Equal(LimitMode.FLAMEOUT, r.Limiter);
        }

        [Fact]
        public void Apply_ElectricOnlyWhenAnElectricEngineRuns()
        {
            var inputs = new LimiterInputs { ElectricAmount = 10, ElectricCapacity = 100 };
            var limits = new ThrustLimits { ElectricThrottle = true, ElectricThrottleLo = 0.05, ElectricThrottleHi = 0.15 };
            Assert.Equal(1, ThrottleLimiters.Apply(1, inputs, default, limits).Throttle, 9);
            inputs.ElectricEngineRunning = true;
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(0.5, r.Throttle, 9);
            Assert.Equal(LimitMode.ELECTRIC, r.Limiter);
        }

        // the temperature limit is a temp-or-fixed limit like the others: it sets both
        [Fact]
        public void Apply_TemperatureLimit()
        {
            var inputs = new LimiterInputs { MaxTempRatio = 0.97 };
            var limits = new ThrustLimits { LimitToPreventOverheats = true };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(0.6, r.Throttle, 7);
            Assert.Equal(0.6, r.ThrottleFixedLimit, 7);
            Assert.Equal(LimitMode.TEMPERATURE, r.Limiter);
        }

        // #2403: a NaN request is 0, not the throttle limit that a comparison or a min would turn it into
        [Fact]
        public void Pr2403_NaNRequestUnderALimit_IsZeroNotTheLimit()
        {
            var limits = new ThrustLimits { LimitThrottle = true, MaxThrottle = 0.8 };
            LimiterResult r = ThrottleLimiters.Apply(double.NaN, default, default, limits);
            Assert.Equal(0, r.Throttle, 9);
            Assert.Equal(0.8f, r.ThrottleLimit, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
        }

        // #2654: the landing autopilot and the hoverslam brake towards the ground with no Max Q cut, and the other limits still apply
        [Fact]
        public void Pr2654_BrakingToLand_SkipsOnlyTheMaxQLimit()
        {
            ThrustLimits limits = QLimits();
            limits.LimitThrottle = true;
            limits.MaxThrottle   = 0.8;
            LimiterResult r = ThrottleLimiters.Apply(1, QInputs(true), default, limits);
            Assert.Equal(0.8f, r.Throttle, 9);
            Assert.Equal(LimitMode.THROTTLE, r.Limiter);
        }

        // #2882: a limit under the engines' minimum thrust keeps them at the floor, not at 0 (a RealFuels engine would shut down)
        [Fact]
        public void Pr2882_AccelerationLimitUnderMinimumThrust_KeepsTheFloor()
        {
            var inputs = new LimiterInputs { MinThrustAcceleration = 20, MaxThrustAcceleration = 80 };
            var limits = new ThrustLimits { LimitAcceleration = true, MaxAcceleration = 10 };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(0.01, r.Throttle, 9);
            Assert.Equal(LimitMode.ACCELERATION, r.Limiter);
        }

        // #2882: throttle-locked SRBs (no throttle range) are left alone by the acceleration limit
        [Fact]
        public void Pr2882_AccelerationLimitWithLockedSrbs_LeavesTheThrottle()
        {
            var inputs = new LimiterInputs { MinThrustAcceleration = 60, MaxThrustAcceleration = 60 };
            var limits = new ThrustLimits { LimitAcceleration = true, MaxAcceleration = 25 };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(1, r.Throttle, 9);
            Assert.Equal(LimitMode.NONE, r.Limiter);
        }

        // ThrustForDv requests exactly 0.01f at the end of a burn: against the acceleration floor, which is the same float, the
        // request is not under the limit, so the acceleration limiter stays the one reported
        [Fact]
        public void Apply_FloorRequestAgainstTheAccelerationFloor_KeepsAcceleration()
        {
            var inputs = new LimiterInputs { MinThrustAcceleration = 20, MaxThrustAcceleration = 80 };
            var limits = new ThrustLimits { LimitAcceleration = true, MaxAcceleration = 10 };
            LimiterResult r = ThrottleLimiters.Apply(0.01f, inputs, default, limits);
            Assert.Equal(0.01f, r.Throttle, 9);
            Assert.Equal(LimitMode.ACCELERATION, r.Limiter);
        }

        // the throttle cap is stored as its float: a float request equal to it keeps THROTTLE as the limiter
        [Fact]
        public void Apply_FloatRequestEqualToAFloatCap_KeepsThrottle()
        {
            var limits = new ThrustLimits { LimitThrottle = true, MaxThrottle = 0.7 };
            LimiterResult r = ThrottleLimiters.Apply(0.7f, default, default, limits);
            Assert.Equal(0.7f, r.Throttle, 9);
            Assert.Equal(LimitMode.THROTTLE, r.Limiter);
        }

        // Q binds at 0.25 under a minimum throttle of 0.3, which raises the limit to 0.3f; the ullage hold comes after it and takes the
        // applied limit to 0. The fixed limit keeps the minimum.
        [Fact]
        public void Apply_MinThrottleThenUllageHold_HoldsAtZero()
        {
            ThrustLimits limits = QLimits();
            limits.LimiterMinThrottle = true;
            limits.MinThrottle        = 0.3;
            limits.AutoRCSUllaging    = true;
            var ullage = new UllageInputs { RealFuelsLoaded = true, HasEnabledRcs = true, LowestUllage = 0.9, LastThrottle = 0 };
            LimiterResult r = ThrottleLimiters.Apply(1, QInputs(), ullage, limits);
            Assert.Equal(LimitMode.AUTO_RCS_ULLAGE, r.Limiter);
            Assert.Equal(0, r.ThrottleLimit);
            Assert.Equal((double)0.3f, r.ThrottleFixedLimit);
            Assert.Equal(0, r.Throttle);
            Assert.True(r.UllageRcs);
        }

        // the same with the unstable-ignition cut after the minimum throttle
        [Fact]
        public void Apply_MinThrottleThenIgnitionCut_HoldsAtZero()
        {
            ThrustLimits limits = QLimits();
            limits.LimiterMinThrottle             = true;
            limits.MinThrottle                    = 0.3;
            limits.LimitToPreventUnstableIgnition = true;
            var ullage = new UllageInputs { LowestUllage = 0.5 };
            LimiterResult r = ThrottleLimiters.Apply(1, QInputs(), ullage, limits);
            Assert.Equal(LimitMode.UNSTABLE_IGNITION, r.Limiter);
            Assert.True(r.IgnitionPrevented);
            Assert.Equal(0, r.ThrottleLimit);
            Assert.Equal((double)0.3f, r.ThrottleFixedLimit);
            Assert.Equal(0, r.Throttle);
        }

        // over the maximum temperature the limit is negative, (1 - 1.02) / 0.05f = -0.4; both limits are clamped to 0
        [Fact]
        public void Apply_TemperatureOverMax_ClampedToZero()
        {
            var inputs = new LimiterInputs { MaxTempRatio = 1.02 };
            var limits = new ThrustLimits { LimitToPreventOverheats = true };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(LimitMode.TEMPERATURE, r.Limiter);
            Assert.Equal(0, r.ThrottleLimit);
            Assert.Equal(0, r.ThrottleFixedLimit);
            Assert.Equal(0, r.Throttle);
        }

        // at and over the high mark (25 and 50 of 100) the electric limit is 1; with the marks set the wrong way round (50 and 25), over
        // both is 1 too, where the ratio would be (60 - 50) / (25 - 50), clamped to 0
        [Fact]
        public void Electric_AtAndOverHi_IsFull()
        {
            Assert.Equal(1, ThrottleLimiters.ElectricThrottle(50, 100, 0.25, 0.5));
            Assert.Equal(1, ThrottleLimiters.ElectricThrottle(60, 100, 0.25, 0.5));
            Assert.Equal(1, ThrottleLimiters.ElectricThrottle(60, 100, 0.5, 0.25));
        }

        // marks 10 and 10.005 apart by less than 0.01: no division, the limit is 1, where the ratio would give 0.4
        [Fact]
        public void Electric_MarksCloserThanTheGuard_IsFull() => Assert.Equal(1, ThrottleLimiters.ElectricThrottle(10.002, 100, 0.1, 0.10005));

        // Each limit is compared as the float the module stores. Acceleration 25 of 60: the limit is 0.41666666666666669, its float
        // 0.4166666567. The module's float arithmetic: a request of that float is not under the float limit, so ACCELERATION stays.
        [Fact]
        public void Apply_RequestEqualToTheFloatOfALimit_KeepsThatLimiter()
        {
            var inputs = new LimiterInputs { MinThrustAcceleration = 0, MaxThrustAcceleration = 60 };
            var limits = new ThrustLimits { LimitAcceleration = true, MaxAcceleration = 25 };
            float request = (float)(25.0 / 60.0);
            LimiterResult r = ThrottleLimiters.Apply(request, inputs, default, limits);
            Assert.Equal(LimitMode.ACCELERATION, r.Limiter);
            Assert.Equal((double)request, r.ThrottleLimit);
            Assert.Equal((double)request, r.Throttle);
        }

        // Q gives 0.25, the acceleration limit 0.2499999999, which rounds to the float 0.25. The module's float arithmetic: the second
        // limit is not under the first, so the first label stays.
        [Fact]
        public void Apply_TwoLimitsWithTheSameFloat_KeepTheFirstLabel()
        {
            var inputs = new LimiterInputs { DynamicPressure = 21000, MinThrustAcceleration = 0, MaxThrustAcceleration = 80 };
            var limits = new ThrustLimits
            {
                LimitDynamicPressure = true, MaxDynamicPressure = 20000, LimitAcceleration = true, MaxAcceleration = 19.999999992
            };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(LimitMode.DYNAMIC_PRESSURE, r.Limiter);
            Assert.Equal(0.25, r.ThrottleLimit);
            Assert.Equal(0.25, r.ThrottleFixedLimit);
        }

        // An acceleration limit of 0.99999999 is the float 1. The module's float arithmetic: 1 is not under the starting limit of 1, so
        // the limiter is skipped, the label stays NONE and the minimum throttle, which acts only under another limiter, stays off.
        [Fact]
        public void Apply_LimitWhoseFloatIsOne_IsSkipped()
        {
            var inputs = new LimiterInputs { MinThrustAcceleration = 0, MaxThrustAcceleration = 100 };
            var limits = new ThrustLimits { LimitAcceleration = true, MaxAcceleration = 99.999999, LimiterMinThrottle = true, MinThrottle = 1 };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(LimitMode.NONE, r.Limiter);
            Assert.Equal(1.0, r.ThrottleLimit);
            Assert.Equal(1.0, r.ThrottleFixedLimit);
            Assert.Equal(1.0, r.Throttle);
        }

        // A throttle cap of 0.99999999 is compared as the double, so it is under 1 and sets THROTTLE, and stored as its float, 1. The
        // module's float arithmetic: a request of 1 is not under the limit of 1, so THROTTLE stays the label.
        [Fact]
        public void Apply_CapWhoseFloatIsOne_ReadsThrottle()
        {
            var limits = new ThrustLimits { LimitThrottle = true, MaxThrottle = 0.99999999 };
            LimiterResult r = ThrottleLimiters.Apply(1, default, default, limits);
            Assert.Equal(LimitMode.THROTTLE, r.Limiter);
            Assert.Equal(1.0, r.ThrottleLimit);
            Assert.Equal(1.0, r.ThrottleFixedLimit);
            Assert.Equal(1.0, r.Throttle);
        }

        // An electric limit of 0.01 is the float 0.0099999998. The minimum throttle of 0.01 is compared as the double, so it is over
        // that float, and stored as the float 0.0099999998. The module's float arithmetic gives MIN_THROTTLE.
        [Fact]
        public void Apply_MinThrottleEqualToTheDoubleOfALimit_ReadsMinThrottle()
        {
            var inputs = new LimiterInputs { ElectricEngineRunning = true, ElectricAmount = 1, ElectricCapacity = 100 };
            var limits = new ThrustLimits
            {
                ElectricThrottle = true, ElectricThrottleLo = 0, ElectricThrottleHi = 1, LimiterMinThrottle = true, MinThrottle = 0.01
            };
            LimiterResult r = ThrottleLimiters.Apply(1, inputs, default, limits);
            Assert.Equal(LimitMode.MIN_THROTTLE, r.Limiter);
            Assert.Equal((double)0.01f, r.ThrottleLimit);
            Assert.Equal((double)0.01f, r.ThrottleFixedLimit);
            Assert.Equal((double)0.01f, r.Throttle);
        }

        // RequestActiveThrottle raises a request to the minimum's float, 0.01f. With Q binding at 0.004, the minimum throttle sets its
        // float as the limit. The module's float arithmetic: the request equals the limit, so MIN_THROTTLE stays the label.
        [Fact]
        public void Apply_RequestAtTheMinimumUnderABindingLimit_ReadsMinThrottle()
        {
            var inputs = new LimiterInputs { DynamicPressure = 21328 };
            var limits = new ThrustLimits
            {
                LimitDynamicPressure = true, MaxDynamicPressure = 20000, LimiterMinThrottle = true, MinThrottle = 0.01
            };
            LimiterResult r = ThrottleLimiters.Apply(0.01f, inputs, default, limits);
            Assert.Equal(LimitMode.MIN_THROTTLE, r.Limiter);
            Assert.Equal((double)0.01f, r.ThrottleLimit);
            Assert.Equal((double)0.01f, r.Throttle);
        }
    }
}
