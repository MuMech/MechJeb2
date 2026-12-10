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
            Assert.Equal(0.3, r.ThrottleLimit, 9);
            Assert.Equal(0.3, r.ThrottleFixedLimit, 9);
            Assert.Equal(0.3, r.Throttle, 9);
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
            var inputs = new LimiterInputs { LowestUllage = 0.99 };
            var limits = new ThrustLimits { LimitToPreventUnstableIgnition = true };
            LimiterResult r = ThrottleLimiters.Apply(0.5, inputs, default, limits);
            Assert.Equal(0, r.Throttle, 9);
            Assert.Equal(0, r.ThrottleLimit, 9);
            Assert.Equal(1, r.ThrottleFixedLimit, 9);
            Assert.Equal(LimitMode.UNSTABLE_IGNITION, r.Limiter);
            Assert.True(r.IgnitionPrevented);
        }

        [Fact]
        public void Apply_UllageHoldsBeforeIgnition()
        {
            var inputs = new LimiterInputs { LowestUllage = 0.9 };
            var ullage = new UllageInputs { RealFuelsLoaded = true, HasEnabledRcs = true, LowestUllage = 0.9, LastThrottle = 0 };
            var limits = new ThrustLimits { AutoRCSUllaging = true, LimitToPreventUnstableIgnition = true };
            LimiterResult r = ThrottleLimiters.Apply(0.5, inputs, ullage, limits);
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
                FlameoutThrottle      = double.NaN,
                LowestUllage          = double.NaN
            };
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
            LimiterResult r = ThrottleLimiters.Apply(0.7, inputs, default, limits);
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
            Assert.Equal(0.4, r.Throttle, 9);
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
            Assert.Equal(0.8, r.ThrottleLimit, 9);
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
            Assert.Equal(0.8, r.Throttle, 9);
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

        // the module passes the throttle cap as the float it stores: a float request equal to it keeps THROTTLE as the limiter
        [Fact]
        public void Apply_FloatRequestEqualToAFloatCap_KeepsThrottle()
        {
            var limits = new ThrustLimits { LimitThrottle = true, MaxThrottle = 0.7f };
            LimiterResult r = ThrottleLimiters.Apply(0.7f, default, default, limits);
            Assert.Equal(0.7f, r.Throttle, 9);
            Assert.Equal(LimitMode.THROTTLE, r.Limiter);
        }
    }
}
