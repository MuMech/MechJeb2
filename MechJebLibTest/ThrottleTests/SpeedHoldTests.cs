/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Primitives;
using MechJebLib.Throttle;
using Xunit;

namespace MechJebLibTest.ThrottleTests
{
    public class SpeedHoldTests
    {
        // up is +z, the vessel points up, thrust 100 kN along it on a 10 t vessel at the 0.02 s physics tick
        private static SpeedHoldInputs Inputs(SpeedHoldMode mode) =>
            new SpeedHoldInputs
            {
                Mode                    = mode,
                DeltaTime               = 0.02f,
                Up                      = new V3(0, 0, 1),
                Forward                 = new V3(0, 0, 1),
                ThrustVectorMaxThrottle = new V3(0, 0, 100),
                ThrustAvailable         = 100,
                Mass                    = 10,
                MaxThrustAcceleration   = 10,
                GeeASL                  = 1,
                AltitudeASL             = 100,
                AltitudeTrue            = 100
            };

        private static SpeedHoldResult StepOnce(in SpeedHoldInputs i)
        {
            var hold = new SpeedHold();
            hold.Reset(0);
            return hold.Step(i);
        }

        [Fact]
        public void SpeedHold_Off_IsInactive() => Assert.False(StepOnce(Inputs(SpeedHoldMode.OFF)).Active);

        [Fact]
        public void SpeedHold_NoThrust_IsInactive()
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_ORBITAL);
            i.ThrustAvailable = 0;
            Assert.False(StepOnce(i).Active);
        }

        // the float division 40f / 100f
        [Fact]
        public void Direct_IsPercent()
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.DIRECT);
            i.TargetSpeed = 40;
            SpeedHoldResult r = StepOnce(i);
            Assert.True(r.Active);
            Assert.Equal(40f / 100f, r.TargetThrottle);
        }

        [Fact]
        public void KeepOrbital_Below_RaisesThrottle()
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_ORBITAL);
            i.SpeedOrbital    = 90;
            i.TargetSpeed     = 100;
            i.OrbitalVelocity = new V3(0, 0, 90);
            SpeedHoldResult r = StepOnce(i);
            Assert.True(r.Active);
            // the first tick from a last throttle of 0: the PID's increment for a 10 m/s error, summed in float
            Assert.Equal(0.050000008195638657, r.TargetThrottle);
        }

        // Each tick's throttle, exactly: the PID and the float sum are stateful, so a change in either shows here. The values are round-trip
        // doubles of the floats the sum leaves.
        private static void AssertTicks(SpeedHold hold, Func<int, SpeedHoldInputs> tick, double[] expected)
        {
            for (int t = 0; t < expected.Length; t++)
            {
                SpeedHoldResult r = hold.Step(tick(t));
                Assert.True(r.Active);
                Assert.Equal(expected[t], r.TargetThrottle);
            }
        }

        // the speed rises 0.5 m/s a tick towards 120 m/s, from a last throttle of 0.3f
        [Fact]
        public void KeepOrbital_Ticks_ExactThrottles()
        {
            var hold = new SpeedHold();
            hold.Reset(0.3f);
            AssertTicks(hold, t =>
            {
                SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_ORBITAL);
                i.SpeedOrbital    = 90 + 0.5 * t;
                i.TargetSpeed     = 120;
                i.OrbitalVelocity = new V3(0, 0, i.SpeedOrbital);
                return i;
            }, new[]
            {
                0.45000004768371582, 0.47250014543533325, 0.49250030517578125, 0.51000052690505981, 0.525000810623169,
                0.53750109672546387, 0.54750144481658936, 0.55500185489654541, 0.560002326965332, 0.56250286102294922
            });
        }

        // the vertical speed rises 0.2 m/s a tick from -8 m/s towards 0, from a last throttle of 0.5f
        [Fact]
        public void KeepVertical_Ticks_ExactThrottles()
        {
            var hold = new SpeedHold();
            hold.Reset(0.5f);
            AssertTicks(hold, t =>
            {
                SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL);
                i.SpeedVertical = -8 + 0.2 * t;
                i.TargetSpeed   = 0;
                return i;
            }, new[]
            {
                0.54000002145767212, 0.52900004386901855, 0.51700007915496826, 0.50400012731552124, 0.49000018835067749,
                0.475000262260437, 0.4590003490447998, 0.44200044870376587, 0.42400056123733521, 0.40500068664550781
            });
        }

        // Kill H/S at 3 km, the sideways speed coming down from 10 m/s; the thrust 1 degree off the wanted direction for two ticks, then
        // 5 degrees, either side of the 2-degree aim tolerance: the throttle follows the vertical speed for two ticks, then waits on the
        // aim error
        [Fact]
        public void KillH_Ticks_ExactThrottles()
        {
            var hold = new SpeedHold();
            hold.Reset(0.5f);
            AssertTicks(hold, KillHTick, new[] { 0.52499997615814209, 0.52450001239776611, 0, 0, 0, 0, 0, 0, 0, 0 });
        }

        private static SpeedHoldInputs KillHTick(int t)
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL);
            i.KillH           = true;
            i.AltitudeASL     = 3000;
            i.AltitudeTrue    = 3000;
            i.SpeedVertical   = -5 + 0.1 * t;
            i.TargetSpeed     = 0;
            i.SurfaceVelocity = new V3(10 - 0.3 * t, 0, 0);
            V3 wanted = new V3(-(10 - 0.3 * t), 0, 20).normalized;
            double a = (t < 2 ? 1 : 5) * Math.PI / 180;
            var thrust = new V3(wanted.x * Math.Cos(a) + wanted.z * Math.Sin(a), 0, -wanted.x * Math.Sin(a) + wanted.z * Math.Cos(a));
            i.ThrustVectorMaxThrottle = thrust * 100;
            return i;
        }

        [Fact]
        public void KeepOrbital_Retrograde_FlipsError()
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_ORBITAL);
            i.SpeedOrbital    = 90;
            i.TargetSpeed     = 100;
            i.OrbitalVelocity = new V3(0, 0, -90);
            SpeedHoldResult r = StepOnce(i);
            Assert.True(r.Active);
            Assert.Equal(0, r.TargetThrottle);
        }

        // 500 m/s along +x at 6 km: full throttle against it, the engines already aimed there
        [Fact]
        public void KillH_HighFast_FullThrottle()
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL);
            i.KillH                   = true;
            i.AltitudeASL             = 6000;
            i.AltitudeTrue            = 6000;
            i.SurfaceVelocity         = new V3(500, 0, 0);
            i.ThrustVectorMaxThrottle = new V3(-100, 0, 0);
            SpeedHoldResult r = StepOnce(i);
            Assert.True(r.Active);
            Assert.Equal(1, r.TargetThrottle);
            Assert.True(r.AimThrust);
            Assert.Equal(new V3(-100, 0, 0), r.ThrustDirection);
            Assert.True(V3.Angle(r.WantedDirection, new V3(-1, 0, 0)) < 1e-9);
        }

        // Kill H/S at 3 km, 10 m/s sideways: the wanted direction is mostly up, and the thrust is 5 degrees off it
        private static SpeedHoldInputs AimErrorLarge()
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL);
            i.KillH           = true;
            i.AltitudeASL     = 3000;
            i.AltitudeTrue    = 3000;
            i.SurfaceVelocity = new V3(10, 0, 0);
            // the wanted direction: (-10, 0, 20) normalized; the thrust is turned 5 more degrees about y
            V3 wanted = new V3(-10, 0, 20).normalized;
            double a = 5 * Math.PI / 180;
            var thrust = new V3(wanted.x * Math.Cos(a) + wanted.z * Math.Sin(a), 0, -wanted.x * Math.Sin(a) + wanted.z * Math.Cos(a));
            i.ThrustVectorMaxThrottle = thrust * 100;
            return i;
        }

        [Fact]
        public void KillH_AimErrorLarge_MidAltitude_Waits()
        {
            SpeedHoldResult r = StepOnce(AimErrorLarge());
            Assert.True(r.Active);
            Assert.True(r.AimThrust);
            Assert.Equal(0, r.TargetThrottle);
        }

        [Fact]
        public void KillH_AimErrorLarge_GimbalDominant_Is01()
        {
            SpeedHoldInputs i = AimErrorLarge();
            i.GimbalTorqueX    = 100;
            i.AvailableTorqueX = 1;
            Assert.Equal(0.1f, StepOnce(i).TargetThrottle);
        }

        [Fact]
        public void ThrottleForDv_NoAxisThrust()
        {
            Assert.Equal(1, SpeedHold.ThrottleForDv(10, 1, 0, 0, 0));
            Assert.Equal(0.01, SpeedHold.ThrottleForDv(-1, 1, 0, 0, 0));
        }

        [Fact]
        public void ThrottleForDv_Clamped() => Assert.Equal(0.1, SpeedHold.ThrottleForDv(1, 1, 0, 10, 0), 12);

        [Fact]
        public void ActiveThrottle_MinEnforced()
        {
            Assert.Equal(0.05, SpeedHold.ActiveThrottle(0.02, true, false, true, 0.05));
            Assert.Equal(0, SpeedHold.ActiveThrottle(0, true, true, true, 0.05));
        }

        // a NaN request fails "target > minThrottle", so a 0/0 request from an autopilot gets the minimum throttle
        [Fact]
        public void ActiveThrottle_NaN_IsMinimum() => Assert.Equal(0.05, SpeedHold.ActiveThrottle(double.NaN, true, false, true, 0.05));

        // the throttle adds up in float: an increment under half a float ulp of the throttle is lost
        [Fact]
        public void KeepSurface_SumIsFloat()
        {
            var hold = new SpeedHold();
            hold.Reset(0.5f);
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_SURFACE);
            i.SurfaceVelocity = new V3(0, 0, 50);
            i.SpeedSurface    = 50;
            // tErr = 1e-9 / 10: the PID's output is about 1e-11, far under the float step at 0.5
            i.TargetSpeed = 50 + 1e-9;
            Assert.Equal(0.5f, hold.Step(i).TargetThrottle);
        }
    }
}
