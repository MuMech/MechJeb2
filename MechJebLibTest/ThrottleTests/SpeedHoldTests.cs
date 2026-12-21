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

        // KEEP_VERTICAL with the vertical speed down 0.2 m/s a tick: the error rises 0.02 a tick, so the derivative has history
        private static SpeedHoldInputs Falling(int t)
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL);
            i.SpeedVertical = -0.2 * (t + 1);
            i.TargetSpeed   = 0;
            return i;
        }

        // Reset starts the PID again: a hold with history, reset, steps as a new hold reset to the same throttle
        [Fact]
        public void Reset_WithHistory_SameAsNewHold()
        {
            var used = new SpeedHold();
            used.Reset(0.3f);
            for (int t = 0; t < 5; t++)
                used.Step(Falling(t));
            used.Reset(0.3f);

            var fresh = new SpeedHold();
            fresh.Reset(0.3f);

            for (int t = 0; t < 3; t++)
                Assert.Equal(fresh.Step(Falling(t)).TargetThrottle, used.Step(Falling(t)).TargetThrottle);
        }

        // The PID's sample time is the tick's: with Tf = Ts / 2 its derivative is Kd (e - e1) / Ts. Two holds see the same errors, 0.02 then
        // 0.04; the second tick is 0.04 s long for one and 0.02 s for the other. The derivatives differ by Kd 0.02 (1 / 0.04 - 1 / 0.02) =
        // -0.025; the integral's share of the difference is under 1e-9.
        [Fact]
        public void DeltaTimeChange_ScalesTheDerivative()
        {
            var slow = new SpeedHold();
            var fast = new SpeedHold();
            slow.Reset(0.3f);
            fast.Reset(0.3f);
            Assert.Equal(fast.Step(Falling(0)).TargetThrottle, slow.Step(Falling(0)).TargetThrottle);

            SpeedHoldInputs i = Falling(1);
            double fastThrottle = fast.Step(i).TargetThrottle;
            i.DeltaTime = 0.04;
            double slowThrottle = slow.Step(i).TargetThrottle;
            Assert.Equal(-0.025, slowThrottle - fastThrottle, 6);
        }

        // A NaN error gives a NaN throttle, as Mathf.Clamp01 passes NaN; the throttle stays NaN, as it adds up from the last one, until a reset
        [Fact]
        public void NaNError_NaNUntilReset()
        {
            var hold = new SpeedHold();
            hold.Reset(0.3f);
            SpeedHoldInputs i = Falling(0);
            i.TargetSpeed = double.NaN;
            Assert.True(double.IsNaN(hold.Step(i).TargetThrottle));
            Assert.True(double.IsNaN(hold.Step(Falling(1)).TargetThrottle));
            hold.Reset(0.3f);
            Assert.False(double.IsNaN(hold.Step(Falling(2)).TargetThrottle));
        }

        // KEEP_SURFACE going backwards along the control forward: the error is negated, so a speed under the target lowers the throttle.
        // From 0.5f with an error of -1 (10 m/s over the 10 m/s² of thrust): the first tick's PID output is Kp e = -0.05, plus an integral
        // of 0.5 Ki Ts e = -1e-8, so about 0.45.
        [Fact]
        public void KeepSurface_Retrograde_FlipsError()
        {
            var hold = new SpeedHold();
            hold.Reset(0.5f);
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_SURFACE);
            i.SpeedSurface    = 50;
            i.TargetSpeed     = 60;
            i.SurfaceVelocity = new V3(0, 0, -50);
            Assert.Equal(0.45, hold.Step(i).TargetThrottle, 6);
        }

        // Kill H/S cancels the horizontal velocity past HorizontalTarget: 10 m/s along x against a target of 4 leaves 6, so the wanted
        // direction is -6 along x plus 20 m/s up (20 g, over the vertical speed of 0)
        [Fact]
        public void KillH_HorizontalTarget_AimsAtTheDifference()
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL);
            i.KillH            = true;
            i.AltitudeASL      = 3000;
            i.AltitudeTrue     = 3000;
            i.SurfaceVelocity  = new V3(10, 0, 0);
            i.HorizontalTarget = new V3(4, 0, 0);
            SpeedHoldResult r = StepOnce(i);
            Assert.True(r.AimThrust);
            Assert.True(V3.Angle(r.WantedDirection, new V3(-6, 0, 20)) < 1e-9, $"wanted {r.WantedDirection}");
        }

        // Kill H/S at the given altitude, the thrust a degrees off the wanted direction (-10, 0, 20), the vertical speed -5 m/s
        private static SpeedHoldInputs KillHAt(double altitude, double degrees)
        {
            SpeedHoldInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL);
            i.KillH           = true;
            i.AltitudeASL     = altitude;
            i.AltitudeTrue    = altitude;
            i.SpeedVertical   = -5;
            i.TargetSpeed     = 0;
            i.SurfaceVelocity = new V3(10, 0, 0);
            V3 wanted = new V3(-10, 0, 20).normalized;
            double a = degrees * Math.PI / 180;
            var thrust = new V3(wanted.x * Math.Cos(a) + wanted.z * Math.Sin(a), 0, -wanted.x * Math.Sin(a) + wanted.z * Math.Cos(a));
            i.ThrustVectorMaxThrottle = thrust * 100;
            return i;
        }

        // Under 1000 m the throttle follows the vertical speed while the aim error is under 90 degrees: at 5 degrees it is the throttle the
        // same tick gives at 1 degree (the thrust's magnitude, and so the error, is the same), not the wait branch's 0
        [Fact]
        public void KillH_Low_AimErrorUnder90_Throttles()
        {
            double aimed = StepOnce(KillHAt(500, 1)).TargetThrottle;
            double turning = StepOnce(KillHAt(500, 5)).TargetThrottle;
            Assert.True(aimed > 0);
            Assert.Equal(aimed, turning);
        }

        // Kill H/S aims the engines' own thrust, so it runs with no thrust along the control forward (a control point turned away from the
        // engines): the throttle is the one with the thrust along it, as the acceleration is the thrust vector's
        [Fact]
        public void KillH_NoThrustAlongForward_StillRuns()
        {
            SpeedHoldInputs i = KillHAt(500, 1);
            double along = StepOnce(i).TargetThrottle;
            i.ThrustAvailable       = -50;
            i.MaxThrustAcceleration = -5;
            SpeedHoldResult r = StepOnce(i);
            Assert.True(r.Active);
            Assert.True(r.AimThrust);
            Assert.Equal(along, r.TargetThrottle);
        }

        // waiting on the aim, the throttle is 0.1 when the differential throttle's torque dominates and the player turned it on, else 0
        [Fact]
        public void KillH_AimErrorLarge_DifferentialThrottleDominant()
        {
            SpeedHoldInputs i = AimErrorLarge();
            i.DiffThrottleTorqueX  = 100;
            i.AvailableTorqueX     = 1;
            i.DifferentialThrottle = true;
            Assert.Equal(0.1f, StepOnce(i).TargetThrottle);
            i.DifferentialThrottle = false;
            Assert.Equal(0, StepOnce(i).TargetThrottle);
        }
    }
}
