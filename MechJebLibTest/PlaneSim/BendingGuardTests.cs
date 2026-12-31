/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Which swings slow the rate loop.  All of them are about the pitch axis.</summary>
    public class BendingGuardTests
    {
        private const double STEP        = 0.02;
        private const double NORMAL_GAIN = 4;

        /// <summary>[Hz]</summary>
        private const double FREQUENCY = 1;

        /// <summary>To either side [rad/s].</summary>
        private static readonly double _swing = Deg2Rad(10);

        private readonly BendingGuard _guard = new BendingGuard();

        private double Gain => _guard.RateGain(NORMAL_GAIN, 0);

        private void Swing(double seconds)
        {
            int steps = (int)Round(seconds / STEP);
            for (int i = 0; i < steps; i++)
            {
                double error = _swing * Sin(TAU * FREQUENCY * i * STEP);
                _guard.Update(new V3(0, error, 0), NORMAL_GAIN, STEP);
            }
        }

        [Fact]
        public void ACraftThatBendsGetsASlowLoop()
        {
            const double SLOW = 1.5;

            Swing(10);

            Assert.True(Gain < SLOW, $"gain {Gain}");
        }

        /// <summary>The loop rests while the plane rolls on its wheels.  A knock at the end of that is no part of the swings before.</summary>
        [Fact]
        public void SwingsBeforeARestDontCount()
        {
            const double FAST              = 3.5;
            const double TIME_FOR_A_KNOCK = 1.6;

            Swing(TIME_FOR_A_KNOCK);
            double gainBefore = Gain;
            _guard.Restart();
            Swing(TIME_FOR_A_KNOCK);

            Assert.True(gainBefore > FAST, $"gain before {gainBefore}");
            Assert.True(Gain > FAST, $"gain {Gain}");
        }
    }
}
