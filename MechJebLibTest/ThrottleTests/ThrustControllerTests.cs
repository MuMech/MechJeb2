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
                Request = new ThrustRequestInputs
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
                    }
                },
                Limiter = new LimiterInputs { FlameoutThrottle = 1 },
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
            i.Request.PlayerThrottle = 0.6f;
            i.Request.TargetThrottle = 0.9f;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.Equal(0.6f, c.Limits.Throttle);
            Assert.Equal(0.6f, c.Request.RequestedThrottle);
            Assert.Equal(LimitMode.NONE, c.Limits.Limiter);
        }

        // the float division the speed hold makes: 30f / 100f
        [Fact]
        public void Drive_Driving_UsesSpeedHold()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.DIRECT);
            i.Request.SpeedHold.TargetSpeed = 30;
            i.Request.Driving               = true;
            i.Request.PlayerThrottle        = 0.6f;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.True(c.Request.SpeedHold.Active);
            Assert.Equal(30f / 100f, c.Request.TargetThrottle);
            Assert.Equal(30f / 100f, c.Limits.Throttle);
        }

        // with the speed hold off the target is the one the module holds, set by another autopilot
        [Fact]
        public void Drive_Driving_HoldOff_UsesTarget()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.OFF);
            i.Request.Driving        = true;
            i.Request.TargetThrottle = 0.7f;
            i.Request.PlayerThrottle = 0.2f;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.False(c.Request.SpeedHold.Active);
            Assert.Equal(0.7f, c.Request.TargetThrottle);
            Assert.Equal(0.7f, c.Limits.Throttle);
        }

        [Fact]
        public void Drive_PanicCut_Zero()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.DIRECT);
            i.Request.SpeedHold.TargetSpeed = 80;
            i.Request.Driving               = true;
            i.Request.PanicCut              = true;
            ThrustDriveCommand c = NewController().DriveStep(i);
            // the speed hold still runs: its target is kept for after the cut
            Assert.Equal(80f / 100f, c.Request.TargetThrottle);
            Assert.Equal(0, c.Request.RequestedThrottle);
            Assert.Equal(0, c.Limits.Throttle);
        }

        [Fact]
        public void Drive_NaNRequest_IsZero()
        {
            ThrustDriveInputs i = Inputs(SpeedHoldMode.OFF);
            i.Request.PlayerThrottle = double.NaN;
            ThrustDriveCommand c = NewController().DriveStep(i);
            Assert.Equal(0, c.Request.RequestedThrottle);
            Assert.Equal(0, c.Limits.Throttle);
        }

        // the speed hold sets the target while the player has the throttle: the request stays the player's
        [Fact]
        public void Request_HoldActiveNotDriving_PassesPlayerThrottle()
        {
            ThrustRequestInputs i = Inputs(SpeedHoldMode.DIRECT).Request;
            i.SpeedHold.TargetSpeed = 30;
            i.PlayerThrottle        = 0.6f;
            ThrustRequest r = NewController().RequestStep(i);
            Assert.True(r.SpeedHold.Active);
            Assert.Equal(30f / 100f, r.TargetThrottle);
            Assert.Equal(0.6f, r.RequestedThrottle);
        }

        // the panic cut holds the player's throttle at 0 too
        [Fact]
        public void Request_PanicCutNotDriving_Zero()
        {
            ThrustRequestInputs i = Inputs(SpeedHoldMode.OFF).Request;
            i.PlayerThrottle = 0.6f;
            i.PanicCut       = true;
            Assert.Equal(0, NewController().RequestStep(i).RequestedThrottle);
        }

        // a mode change resets the speed hold at the next UpdateStep, not before: a physics tick in between steps the hold as it was
        [Fact]
        public void Request_BetweenModeChangeAndUpdate_NoReset()
        {
            ThrustRequestInputs i = Inputs(SpeedHoldMode.KEEP_VERTICAL).Request;
            ThrustController c = NewController();
            var hold = new SpeedHold();
            hold.Reset(0);
            for (int t = 0; t < 3; t++)
            {
                i.SpeedHold.SpeedVertical = -0.5 * (t + 1);
                c.RequestStep(i);
                hold.Step(i.SpeedHold);
            }

            c.ModeChanged();
            i.SpeedHold.SpeedVertical = -2;
            Assert.Equal(hold.Step(i.SpeedHold).TargetThrottle, c.RequestStep(i).TargetThrottle);
            Assert.True(c.ResetPending);
        }

        // three hand-built input sets: a KEEP_ORBITAL climb under a Max Q limit, the player's throttle under a cap and the minimum
        // throttle, and a RealFuels ignition held for the RCS ullage
        private static ThrustDriveInputs[] HandBuiltSets()
        {
            ThrustDriveInputs a = Inputs(SpeedHoldMode.KEEP_ORBITAL);
            a.Request.SpeedHold.SpeedOrbital    = 90;
            a.Request.SpeedHold.TargetSpeed     = 100;
            a.Request.SpeedHold.OrbitalVelocity = new V3(0, 0, 90);
            a.Request.Driving                   = true;
            a.Request.TargetThrottle            = 0.25f;
            a.Limits                            = new ThrustLimits { LimitDynamicPressure = true, MaxDynamicPressure = 20000 };
            a.Limiter.DynamicPressure           = 22000;

            ThrustDriveInputs b = Inputs(SpeedHoldMode.OFF);
            b.Request.PlayerThrottle = 0.9f;
            b.Limits = new ThrustLimits
            {
                LimitThrottle = true, MaxThrottle = 0.5f, LimitToPreventFlameout = true, LimiterMinThrottle = true, MinThrottle = 0.3
            };
            b.Limiter.FlameoutThrottle = 0.1f;

            ThrustDriveInputs c = Inputs(SpeedHoldMode.OFF);
            c.Request.Driving        = true;
            c.Request.TargetThrottle = 1;
            c.Limits                 = new ThrustLimits { LimitToPreventUnstableIgnition = true, AutoRCSUllaging = true };
            c.Ullage = new UllageInputs
            {
                RealFuelsLoaded = true, HasEnabledRcs = true, LowestUllage = 0.5, RcsThrustUp = 2, ThrustAvailable = 100, LastThrottle = 0
            };

            return new[] { a, b, c };
        }

        private static void AssertSame(in LimiterResult expected, in LimiterResult actual)
        {
            Assert.Equal(expected.Throttle, actual.Throttle);
            Assert.Equal(expected.ThrottleLimit, actual.ThrottleLimit);
            Assert.Equal(expected.ThrottleFixedLimit, actual.ThrottleFixedLimit);
            Assert.Equal(expected.Limiter, actual.Limiter);
            Assert.Equal(expected.UllageRcs, actual.UllageRcs);
            Assert.Equal(expected.IgnitionPrevented, actual.IgnitionPrevented);
        }

        [Fact]
        public void Drive_SameAsPieces()
        {
            foreach (ThrustDriveInputs i in HandBuiltSets())
            {
                ThrustController controller = NewController();
                var hold = new SpeedHold();
                hold.Reset(0);

                for (int tick = 0; tick < 3; tick++)
                {
                    ThrustDriveCommand c = controller.DriveStep(i);

                    SpeedHoldResult h = hold.Step(i.Request.SpeedHold);
                    double target = h.Active ? h.TargetThrottle : i.Request.TargetThrottle;
                    double requested = i.Request.PanicCut ? 0 : i.Request.Driving ? target : i.Request.PlayerThrottle;
                    LimiterResult l = ThrottleLimiters.Apply(requested, i.Limiter, i.Ullage, i.Limits);

                    Assert.Equal(h.Active, c.Request.SpeedHold.Active);
                    Assert.Equal(h.TargetThrottle, c.Request.SpeedHold.TargetThrottle);
                    Assert.Equal(target, c.Request.TargetThrottle);
                    Assert.Equal(requested, c.Request.RequestedThrottle);
                    AssertSame(l, c.Limits);
                }
            }
        }

        // the request step, then the limit step on its request, tick after tick, the same as one step that runs the speed hold, builds the
        // request and applies ThrottleLimiters.Apply, rebuilt here from the pieces
        [Fact]
        public void RequestThenLimit_SameAsSingleStep()
        {
            foreach (ThrustDriveInputs i in HandBuiltSets())
            {
                ThrustController split = NewController();
                var hold = new SpeedHold();
                hold.Reset(0);

                for (int tick = 0; tick < 3; tick++)
                {
                    ThrustRequest r = split.RequestStep(i.Request);
                    LimiterResult l = split.LimitStep(r.RequestedThrottle, i.Limiter, i.Ullage, i.Limits);

                    SpeedHoldResult h = hold.Step(i.Request.SpeedHold);
                    double target = h.Active ? h.TargetThrottle : i.Request.TargetThrottle;
                    double requested = i.Request.PanicCut ? 0 : i.Request.Driving ? target : i.Request.PlayerThrottle;
                    if (double.IsNaN(requested)) requested = 0;
                    LimiterResult expected = ThrottleLimiters.Apply(requested, i.Limiter, i.Ullage, i.Limits);

                    Assert.Equal(h.Active, r.SpeedHold.Active);
                    Assert.Equal(h.TargetThrottle, r.SpeedHold.TargetThrottle);
                    Assert.Equal(target, r.TargetThrottle);
                    Assert.Equal(requested, r.RequestedThrottle);
                    AssertSame(expected, l);
                }
            }
        }

        // the three sets bind three different limiters
        [Fact]
        public void Drive_HandBuiltSets_BindTheirLimiters()
        {
            ThrustDriveInputs[] sets = HandBuiltSets();
            Assert.Equal(LimitMode.DYNAMIC_PRESSURE, NewController().DriveStep(sets[0]).Limits.Limiter);
            Assert.Equal(LimitMode.MIN_THROTTLE, NewController().DriveStep(sets[1]).Limits.Limiter);
            ThrustDriveCommand c = NewController().DriveStep(sets[2]);
            // the ullage hold takes the limit to 0 first, so the ignition cut doesn't take over
            Assert.Equal(LimitMode.AUTO_RCS_ULLAGE, c.Limits.Limiter);
            Assert.True(c.Limits.UllageRcs);
            Assert.Equal(0, c.Limits.Throttle);
        }

        private static ThrustUpdateCommand Update(ThrustController c, double lastThrottle = 0) =>
            c.UpdateStep(new ThrustUpdateInputs { LastThrottle = lastThrottle, Threshold = 0.1 });

        private static ThrustUpdateInputs Latching(double thrust, double rcs) =>
            new ThrustUpdateInputs
            {
                RcsGimbalOnly = true, AttitudeEnabled = true, CurrentThrust = thrust, GimbalX = 100, RcsX = rcs, GimbalZ = 100, RcsZ = rcs,
                Threshold     = 0.1
            };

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

        // the reset carries the last throttle: the speed hold moves on from it as its own Reset does
        [Fact]
        public void Update_Reset_SameAsSpeedHoldReset()
        {
            ThrustRequestInputs i = Inputs(SpeedHoldMode.KEEP_ORBITAL).Request;
            i.SpeedHold.SpeedOrbital    = 90;
            i.SpeedHold.TargetSpeed     = 100;
            i.SpeedHold.OrbitalVelocity = new V3(0, 0, 90);

            ThrustController c = NewController();
            c.ModeChanged();
            Update(c, 0.4f);
            var hold = new SpeedHold();
            hold.Reset(0.4f);
            Assert.Equal(hold.Step(i.SpeedHold).TargetThrottle, c.RequestStep(i).TargetThrottle);
        }

        // the last result is kept between calls: it holds between once and twice the threshold
        [Fact]
        public void Update_GimbalOnly_KeepsLastResult()
        {
            var c = new ThrustController();
            // gimbals 100 against thrusters 15 on both axes, engines burning: over the threshold, not set
            Assert.False(c.UpdateStep(Latching(50, 15)).GimbalOnly);
            Assert.True(c.UpdateStep(Latching(50, 1)).GimbalOnly);
            Assert.True(c.GimbalOnly);
            // the same 15 once it is set: it holds
            Assert.True(c.UpdateStep(Latching(50, 15)).GimbalOnly);
            // the thrusters are strong
            Assert.False(c.UpdateStep(Latching(50, 500)).GimbalOnly);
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
