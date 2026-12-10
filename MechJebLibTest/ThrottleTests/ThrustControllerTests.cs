/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using MechJebLib.Throttle;
using Xunit;

namespace MechJebLibTest.ThrottleTests
{
    public class ThrustControllerTests
    {
        // up is +z, the vessel points up, thrust 100 kN along it on a 10 t vessel at the 0.02 s physics tick; no limiter on
        private static ThrustDriveInputs Inputs(SpeedHoldMode mode) =>
            new ThrustDriveInputs
            {
                SpeedHold = new SpeedHoldInputs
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
                },
                Limiter = new LimiterInputs { FlameoutThrottle = 1, LowestUllage = 1 },
                Ullage  = new UllageInputs { LowestUllage = 1 }
            };

        private static ThrustController NewController()
        {
            var c = new ThrustController();
            c.SpeedHold.Reset(0);
            return c;
        }

        [Fact]
        public void Drive_NotDriving_PassesPlayerThrottle()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.OFF);
            i.PlayerThrottle = 0.6f;
            i.TargetThrottle = 0.9f;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.Equal(0.6f, c.Limits.Throttle);
            Assert.Equal(0.6f, c.RequestedThrottle);
            Assert.Equal(LimitMode.NONE, c.Limits.Limiter);
        }

        // the float division the speed hold makes: 30f / 100f
        [Fact]
        public void Drive_Driving_UsesSpeedHold()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.DIRECT);
            i.SpeedHold.TargetSpeed = 30;
            i.Driving               = true;
            i.PlayerThrottle        = 0.6f;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.True(c.SpeedHold.Active);
            Assert.Equal(30f / 100f, c.TargetThrottle);
            Assert.Equal(30f / 100f, c.Limits.Throttle);
        }

        // with the speed hold off the target is the one the module holds, set by another autopilot
        [Fact]
        public void Drive_Driving_HoldOff_UsesTarget()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.OFF);
            i.Driving        = true;
            i.TargetThrottle = 0.7f;
            i.PlayerThrottle = 0.2f;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.False(c.SpeedHold.Active);
            Assert.Equal(0.7f, c.TargetThrottle);
            Assert.Equal(0.7f, c.Limits.Throttle);
        }

        [Fact]
        public void Drive_PanicCut_Zero()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.DIRECT);
            i.SpeedHold.TargetSpeed = 80;
            i.Driving               = true;
            i.PanicCut              = true;
            ThrustDriveCommand c = NewController().DriveStep(i);
            // the speed hold still runs: its target is kept for after the cut
            Assert.Equal(80f / 100f, c.TargetThrottle);
            Assert.Equal(0, c.RequestedThrottle);
            Assert.Equal(0, c.Limits.Throttle);
        }

        [Fact]
        public void Drive_NaNRequest_IsZero()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.OFF);
            i.PlayerThrottle = double.NaN;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.Equal(0, c.RequestedThrottle);
            Assert.Equal(0, c.Limits.Throttle);
        }

        // three input sets: a KEEP_ORBITAL climb under a Max Q limit, the player's throttle under a cap and the minimum throttle, and
        // a RealFuels ignition held for the RCS ullage
        private static ThrustDriveInputs[] Recorded()
        {
            ThrustDriveInputs a = Inputs(SpeedHoldMode.KEEP_ORBITAL);
            a.SpeedHold.SpeedOrbital    = 90;
            a.SpeedHold.TargetSpeed     = 100;
            a.SpeedHold.OrbitalVelocity = new V3(0, 0, 90);
            a.Driving                   = true;
            a.TargetThrottle            = 0.25f;
            a.Limits                    = new ThrustLimits { LimitDynamicPressure = true, MaxDynamicPressure = 20000 };
            a.Limiter.DynamicPressure   = 22000;

            ThrustDriveInputs b = Inputs(SpeedHoldMode.OFF);
            b.PlayerThrottle = 0.9f;
            b.Limits = new ThrustLimits
            {
                LimitThrottle = true, MaxThrottle = 0.5f, LimitToPreventFlameout = true, LimiterMinThrottle = true, MinThrottle = 0.3
            };
            b.Limiter.FlameoutThrottle = 0.1f;

            ThrustDriveInputs c = Inputs(SpeedHoldMode.OFF);
            c.Driving        = true;
            c.TargetThrottle = 1;
            c.Limits         = new ThrustLimits { LimitToPreventUnstableIgnition = true, AutoRCSUllaging = true };
            c.Limiter.LowestUllage = 0.5;
            c.Ullage = new UllageInputs
            {
                RealFuelsLoaded = true, HasEnabledRcs = true, LowestUllage = 0.5, RcsThrustUp = 2, ThrustAvailable = 100, LastThrottle = 0
            };

            return new[] { a, b, c };
        }

        [Fact]
        public void Drive_SameAsPieces()
        {
            foreach (ThrustDriveInputs i in Recorded())
            {
                ThrustController controller = NewController();
                var hold = new SpeedHold();
                hold.Reset(0);

                for (int tick = 0; tick < 3; tick++)
                {
                    ThrustDriveCommand c = controller.DriveStep(i);

                    SpeedHoldResult h = hold.Step(i.SpeedHold);
                    double target = h.Active ? h.TargetThrottle : i.TargetThrottle;
                    double requested = i.PanicCut ? 0 : i.Driving ? target : i.PlayerThrottle;
                    LimiterResult l = ThrottleLimiters.Apply(requested, i.Limiter, i.Ullage, i.Limits);

                    Assert.Equal(h.Active, c.SpeedHold.Active);
                    Assert.Equal(h.TargetThrottle, c.SpeedHold.TargetThrottle);
                    Assert.Equal(target, c.TargetThrottle);
                    Assert.Equal(requested, c.RequestedThrottle);
                    Assert.Equal(l.Throttle, c.Limits.Throttle);
                    Assert.Equal(l.ThrottleLimit, c.Limits.ThrottleLimit);
                    Assert.Equal(l.ThrottleFixedLimit, c.Limits.ThrottleFixedLimit);
                    Assert.Equal(l.Limiter, c.Limits.Limiter);
                    Assert.Equal(l.UllageRcs, c.Limits.UllageRcs);
                    Assert.Equal(l.IgnitionPrevented, c.Limits.IgnitionPrevented);
                }
            }
        }

        // the three sets bind three different limiters
        [Fact]
        public void Drive_Recorded_BindTheirLimiters()
        {
            ThrustDriveInputs[] sets = Recorded();
            Assert.Equal(LimitMode.DYNAMIC_PRESSURE, NewController().DriveStep(sets[0]).Limits.Limiter);
            Assert.Equal(LimitMode.MIN_THROTTLE, NewController().DriveStep(sets[1]).Limits.Limiter);
            ThrustDriveCommand c = NewController().DriveStep(sets[2]);
            // the ullage hold takes the limit to 0 first, so the ignition cut doesn't take over
            Assert.Equal(LimitMode.AUTO_RCS_ULLAGE, c.Limits.Limiter);
            Assert.True(c.Limits.UllageRcs);
            Assert.Equal(0, c.Limits.Throttle);
        }

        private static ThrustUpdateCommand Update(ThrustController c, double lastThrottle = 0) =>
            c.UpdateStep(lastThrottle, false, false, false, 0, 0, 0, 0, 0, 0.1);

        [Fact]
        public void Update_ModeChanged_ResetsOnce()
        {
            ThrustController c = NewController();
            c.ModeChanged();
            Assert.True(c.ResetPending);
            Assert.True(Update(c).ResetDone);
            Assert.False(c.ResetPending);
            Assert.False(Update(c).ResetDone);
        }

        [Fact]
        public void Update_NoModeChange_NoReset() => Assert.False(Update(NewController()).ResetDone);

        // the reset carries the last throttle: DIRECT moves on from it as the speed hold's Reset does
        [Fact]
        public void Update_Reset_SameAsSpeedHoldReset()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.KEEP_ORBITAL);
            i.SpeedHold.SpeedOrbital    = 90;
            i.SpeedHold.TargetSpeed     = 100;
            i.SpeedHold.OrbitalVelocity = new V3(0, 0, 90);

            ThrustController c = NewController();
            c.ModeChanged();
            Update(c, 0.4f);
            var hold = new SpeedHold();
            hold.Reset(0.4f);
            Assert.Equal(hold.Step(i.SpeedHold).TargetThrottle, c.DriveStep(i).TargetThrottle);
        }

        // the latch is held between calls and cleared when the engines stop
        [Fact]
        public void Update_GimbalOnly_Latches()
        {
            var c = new ThrustController();
            // gimbals 100 against thrusters 1 on both axes, engines burning
            Assert.True(c.UpdateStep(0, true, true, false, 50, 100, 1, 100, 1, 0.1).GimbalOnly);
            Assert.True(c.GimbalOnly);
            // the thrusters' torque now reads high: the latch holds
            Assert.True(c.UpdateStep(0, true, true, false, 50, 100, 500, 100, 500, 0.1).GimbalOnly);
            // the engines stop
            Assert.False(c.UpdateStep(0, true, true, false, 0, 100, 500, 100, 500, 0.1).GimbalOnly);
            Assert.False(c.GimbalOnly);
        }

        [Fact]
        public void Fixed_SameAsSolve()
        {
            var engines = new[]
            {
                new DiffEngine { MaxVariableForce = new V3(0, 10, 0), MaxVariableTorque = new V3(5, 0, 0) },
                new DiffEngine { MaxVariableForce = new V3(0, 10, 0), MaxVariableTorque = new V3(-5, 0, 0) }
            };
            var torque = new V3(1, 0, 0);
            double[] r1 = new double[2], r2 = new double[2];
            DifferentialThrottleStatus s1 = new ThrustController().FixedStep(engines, torque, 0.5, r1);
            DifferentialThrottleStatus s2 = new DifferentialThrottle().Solve(engines, torque, 0.5, r2);
            Assert.Equal(s2, s1);
            Assert.Equal(r2, r1);
        }
    }
}
