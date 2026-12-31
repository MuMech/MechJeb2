/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.Control;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.ControlTests
{
    public class AttitudeCascadeTests
    {
        private const double DT = 0.02;

        // a Mk1-3 pod on its reaction wheels (rad/s^2), and the air that lets it hold no more than 8 degrees
        private const double POD_ALPHA = 6.275;

        private static readonly double _podLoad = POD_ALPHA / Deg2Rad(8);

        // BetterController's defaults
        private static AttitudeCascadeSettings Settings() =>
            new AttitudeCascadeSettings
            {
                Position         = new AttitudeCascadeGains { Kp = 2.03, Ti = 1.97, N = 1, B = 1, C = 1, SmoothIn = 1, SmoothOut = 1 },
                Velocity         = new AttitudeCascadeGains { Kp = 7.98, N  = 1, B    = 1, C = 1, SmoothIn = 1, SmoothOut = 1 },
                Soften           = 0.6,
                SmoothTorque     = 0.1,
                UseStoppingTime  = true,
                MaxStoppingTime  = 2,
                MaxStoppingAngle = Deg2Rad(13.5),
                UseFlipTime      = true,
                MinFlipTime      = 120,
                UseControlRange  = true,
                RollControlRange = Deg2Rad(5),
                SwingTwist       = true,
                RollFadeAngle    = Deg2Rad(45)
            };

        // at rest, with every axis controlled and an MoI of 1, so that the torque is the acceleration
        private static AttitudeCascadeInputs Inputs(V3 error, V3 alpha) =>
            new AttitudeCascadeInputs
            {
                DeltaTime        = DT,
                Desired          = error,
                Error            = error,
                OmegaTarget      = V3.nan,
                Torque           = alpha,
                MoI              = V3.one,
                AxisControl      = V3.one,
                ActuationControl = V3.one
            };

        private struct Tick
        {
            /// <summary>Seconds and degrees.</summary>
            public double Time, Angle;

            /// <summary>The position loop's integral in rad/s.</summary>
            public double Integral;

            /// <summary>The torque applied, -1 to 1, positive the way the angle grows.</summary>
            public double Command;
        }

        /// <summary>
        ///     The pitch of a rigid craft from rest at 0 degrees, with one tick of delay on the actuation. Everything is a function
        ///     of the time in seconds.
        /// </summary>
        /// <param name="seconds">length of the flight</param>
        /// <param name="request">the angle asked for in degrees</param>
        /// <param name="alpha">the acceleration at full torque in rad/s^2</param>
        /// <param name="load">the air's restoring acceleration per radian</param>
        /// <param name="push">a steady outside acceleration in rad/s^2</param>
        private static List<Tick> Fly(double seconds, Func<double, double> request, Func<double, double> alpha, Func<double, double>? load = null,
            Func<double, double>? push = null)
        {
            const int SUBSTEPS = 4;

            var law = new AttitudeCascade();
            AttitudeCascadeSettings settings = Settings();
            var ticks = new List<Tick>();
            double angle = 0, omega = 0, pending = 0;

            for (int n = 0; n < seconds / DT; n++)
            {
                double t = n * DT;
                double desired = Deg2Rad(request(t));

                AttitudeCascadeInputs x = Inputs(new V3(desired - angle, 0, 0), alpha(t) * V3.one);
                x.Current = new V3(angle, 0, 0);
                x.Desired = new V3(desired, 0, 0);
                x.Omega   = new V3(omega, 0, 0);

                double applied = pending;
                pending = -law.Step(settings, x).x;

                for (int j = 0; j < SUBSTEPS; j++)
                {
                    omega += DT / SUBSTEPS * (alpha(t) * applied - (load?.Invoke(t) ?? 0) * angle + (push?.Invoke(t) ?? 0));
                    angle += DT / SUBSTEPS * omega;
                }

                ticks.Add(new Tick { Time = t + DT, Angle = Rad2Deg(angle), Integral = law.PosPID[0].ITerm, Command = pending });
            }

            return ticks;
        }

        private static Tick At(List<Tick> ticks, double time) => ticks[(int)Round(time / DT) - 1];

        /// <summary>
        ///     A pod entering the atmosphere is asked for 30 degrees, and the air builds up until its wheels only hold 8. Then it is
        ///     asked for 5. With the position loop limited at the maximum turn rate alone, far past where the velocity loop
        ///     saturates, its integral wound up to 12.5 rad/s and kept the wheels at full, the wrong way, for 45 s (#2943).
        /// </summary>
        [Fact]
        public void PositionIntegralDoesNotWindUpWhileTheVelocityLoopSaturates()
        {
            const double CHANGE = 65;

            List<Tick> ticks = Fly(110, t => t < CHANGE ? 30 : 5, t => POD_ALPHA, t => _podLoad * Min(t / 60, 1));

            // it holds what it can
            Assert.InRange(At(ticks, CHANGE).Angle, 7.5, 8.5);

            // at rest the velocity loop saturates at this rate
            double saturation = POD_ALPHA / Settings().Velocity.Kp;
            double integral = ticks.Max(k => Abs(k.Integral));
            Assert.True(integral <= saturation, $"the integral wound up to {integral} rad/s");

            int wrongWay = ticks.Count(k => k.Time > CHANGE + 0.1 && k.Angle > 5 && k.Command > 0.999);
            Assert.True(wrongWay == 0, $"{wrongWay * DT} s at full torque away from the target");

            Assert.True(At(ticks, CHANGE + 6).Angle < 6, $"{At(ticks, CHANGE + 6).Angle} degrees after 6 s");
            double lowest = ticks.Where(k => k.Time > CHANGE).Min(k => k.Angle);
            Assert.True(lowest > 4.9, $"fell to {lowest} degrees");
        }

        /// <summary>
        ///     The air that kept the pod at 8 of the 30 degrees is gone at once. Tracking anti-windup or a Clegg integrator pass the
        ///     target here, by 7 and by 46 degrees.
        /// </summary>
        [Fact]
        public void SuddenLossOfLoadDoesNotOvershoot()
        {
            List<Tick> ticks = Fly(40, t => 30, t => POD_ALPHA, t => t < 15 ? _podLoad : POD_ALPHA / Deg2Rad(60));

            double peak = ticks.Max(k => k.Angle);
            Assert.True(peak < 30.5, $"peak of {peak} degrees");
            Assert.Equal(30, ticks.Last().Angle, 2);
        }

        /// <summary>
        ///     The integral holds the craft against the air, and a small change of the target keeps it. A Clegg integrator drops it
        ///     when the error changes sign, and the craft falls to half a degree.
        /// </summary>
        [Fact]
        public void SmallChangeKeepsTheTrim()
        {
            List<Tick> ticks = Fly(70, t => t < 40 ? 5 : 4, t => POD_ALPHA, t => _podLoad);

            Assert.Equal(5, At(ticks, 40).Angle, 1);

            double lowest = ticks.Where(k => k.Time > 40).Min(k => k.Angle);
            Assert.True(lowest > 3.9, $"fell to {lowest} degrees");
            Assert.Equal(4, ticks.Last().Angle, 1);
        }

        [Theory]
        [InlineData(0.5)]
        [InlineData(0.9)]
        public void SteadyPushIsTrimmedOut(double fraction)
        {
            List<Tick> ticks = Fly(20, t => 0, t => POD_ALPHA, push: t => -fraction * POD_ALPHA);

            Assert.True(Abs(ticks.Last().Angle) < 0.01, $"{ticks.Last().Angle} degrees left");
        }

        [Theory]
        [InlineData(0.1, 1, 0.1, 1)]
        [InlineData(0.1, 90, 0.1, 11)]
        [InlineData(0.5, 30, 0.1, 3)]
        [InlineData(2, 10, 0.3, 1.5)]
        [InlineData(2, 90, 0.1, 3)]
        [InlineData(POD_ALPHA, 10, 0.5, 1.5)]
        [InlineData(POD_ALPHA, 30, 0.6, 3)]
        [InlineData(20, 90, 2.5, 5)]
        public void TurnFromRest(double alpha, double turn, double overshoot, double settle)
        {
            List<Tick> ticks = Fly(30, t => turn, t => alpha);

            double peak = ticks.Max(k => k.Angle) - turn;
            Assert.True(peak < overshoot, $"{peak} degrees of overshoot");

            double settled = ticks.Last(k => Abs(k.Angle - turn) > 0.5).Time;
            Assert.True(settled < settle, $"within half a degree after {settled} s");
        }

        /// <summary>
        ///     An engine that pushed the craft with 60 % of its torque is cut, and takes 90 % of the torque with it: the integral
        ///     is then past the new saturation, and has to come down.
        /// </summary>
        [Fact]
        public void RecoversFromALossOfAuthority()
        {
            List<Tick> ticks = Fly(40, t => 0, t => t < 30 ? POD_ALPHA : 0.1 * POD_ALPHA, push: t => t < 30 ? -0.6 * POD_ALPHA : 0);

            Assert.True(Abs(At(ticks, 30).Angle) < 0.01);
            Assert.True(ticks.Where(k => k.Time > 30).Max(k => Abs(k.Angle)) < 10);
            Assert.True(Abs(At(ticks, 36).Angle) < 0.1, $"{At(ticks, 36).Angle} degrees after 6 s");
        }

        /// <summary>The PI near the target and the stopping profile away from it ask for the same rate where they meet.</summary>
        [Fact]
        public void PositionLoopMeetsTheStoppingProfile()
        {
            AttitudeCascadeSettings settings = Settings();
            settings.Position.Ti = 0;

            double edge = settings.Soften * settings.Soften * POD_ALPHA / (settings.Position.Kp * settings.Position.Kp);
            double rate = settings.Position.Kp * edge;

            foreach (double error in new[] { 0.999999 * edge, 1.000001 * edge })
            {
                AttitudeCascadeInputs x = Inputs(new V3(error, 0, 0), POD_ALPHA * V3.one);
                // turning at that rate already, else the PI side is cut to what the velocity loop can use
                x.Omega = new V3(rate, 0, 0);

                var law = new AttitudeCascade();
                law.Step(settings, x);
                Assert.Equal(rate, law.TargetOmega.x, 5);
            }
        }

        [Theory]
        [InlineData(3, 0, 1)]
        [InlineData(5, 0, 1)]
        [InlineData(15, 20, 0.5)] // 25 degrees of swing, halfway
        [InlineData(0, 45, 0)]
        [InlineData(60, 0, 0)]
        public void RollIsBlendedInAsTheSwingCloses(double pitch, double yaw, double weight)
        {
            var law = new AttitudeCascade();
            law.Step(Settings(), Inputs(new V3(Deg2Rad(pitch), Deg2Rad(1), Deg2Rad(yaw)), V3.one));

            Assert.Equal(weight, law.RollWeight, 9);
            Assert.Equal(weight > 0, law.TargetOmega.y > 0);
        }

        [Theory]
        [InlineData(4, true)]
        [InlineData(6, false)]
        public void RollIsGatedAtTheControlRangeWithoutSwingTwist(double pitch, bool flown)
        {
            AttitudeCascadeSettings settings = Settings();
            settings.SwingTwist = false;

            var law = new AttitudeCascade();
            law.Step(settings, Inputs(new V3(Deg2Rad(pitch), Deg2Rad(1), 0), V3.one));

            Assert.Equal(flown, law.TargetOmega.y > 0);
        }

        /// <summary>The error of an axis left free never closes, so roll doesn't wait for it.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RollDoesNotWaitForAFreeAxis(bool swingTwist)
        {
            AttitudeCascadeSettings settings = Settings();
            settings.SwingTwist = swingTwist;

            AttitudeCascadeInputs x = Inputs(new V3(1, Deg2Rad(1), 0), V3.one);
            x.AxisControl = new V3(0, 1, 1);

            var law = new AttitudeCascade();
            V3 actuation = law.Step(settings, x);

            Assert.Equal(1, law.RollWeight);
            Assert.Equal(0, actuation.x);
            Assert.True(actuation.y < 0);
        }

        /// <summary>
        ///     Rolling turns the pitch and yaw target rates: a strong roll is held to what the weaker two follow, with this tick's
        ///     target rates of both.
        /// </summary>
        [Theory]
        [InlineData(20, 0)]
        [InlineData(0, 20)]
        [InlineData(-15, 10)]
        public void StrongRollIsHeldToWhatPitchAndYawFollow(double pitch, double yaw)
        {
            var law = new AttitudeCascade();
            law.Step(Settings(), Inputs(new V3(Deg2Rad(pitch), 2, Deg2Rad(yaw)), new V3(0.4, 50, 0.3)));

            double swingRate = Sqrt(law.TargetOmega.x * law.TargetOmega.x + law.TargetOmega.z * law.TargetOmega.z);

            Assert.True(law.TargetOmega.y > 0);
            Assert.Equal(0.5 * 0.3, law.TargetOmega.y * swingRate, 9);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CommandedRollRateIsNeitherBlendedNorCapped(bool swingTwist)
        {
            AttitudeCascadeSettings settings = Settings();
            settings.SwingTwist = swingTwist;

            AttitudeCascadeInputs x = Inputs(new V3(1, 2, 0), new V3(0.4, 50, 0.3));
            x.OmegaTarget = new V3(double.NaN, 3, double.NaN);

            var law = new AttitudeCascade();
            law.Step(settings, x);

            Assert.Equal(3, law.TargetOmega.y);
        }
    }
}
