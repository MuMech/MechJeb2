/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Throttle;
using Xunit;

namespace MechJebLibTest.ThrottleTests
{
    public class GimbalOverRcsTests
    {
        [Fact]
        public void OutTorques_Cases()
        {
            Assert.True(GimbalOverRcs.OutTorques(10, 0.5, 0.1));
            Assert.False(GimbalOverRcs.OutTorques(10, 2, 0.1));
            Assert.False(GimbalOverRcs.OutTorques(0, 0, 0.1));
        }

        // the setting on, the attitude controller engaged, MechJeb in control
        private static bool Latch(bool previous, double thrust, double gimbalX, double rcsX, double gimbalZ, double rcsZ) =>
            GimbalOverRcs.GimbalOnly(previous, true, true, false, thrust, gimbalX, rcsX, gimbalZ, rcsZ, 0.1);

        [Fact]
        public void GimbalOnly_OffWhenThrustStops() => Assert.False(Latch(true, 0, 10, 0.5, 10, 0.5));

        // between once and twice the threshold it stays as it was
        [Fact]
        public void GimbalOnly_HoldsBetweenThresholdAndRelease()
        {
            Assert.True(Latch(true, 1, 10, 1.5, 10, 1.5));
            Assert.False(Latch(false, 1, 10, 1.5, 10, 1.5));
        }

        [Fact]
        public void GimbalOnly_ReleasesWhenRcsIsStrongOnEitherAxis()
        {
            Assert.False(Latch(true, 1, 10, 2.5, 10, 0.5));
            Assert.False(Latch(true, 1, 10, 0.5, 10, 2.5));
        }

        // the next stage lights before the last one stops, and its engine has no gimbal
        [Fact]
        public void GimbalOnly_ReleasesWithoutGimbalTorque()
        {
            Assert.False(Latch(true, 1, 0, 0.5, 0, 0.5));
            Assert.False(Latch(true, 1, 0, 0.5, 10, 0.5));
        }

        [Fact]
        public void GimbalOnly_SetsWhenBothAxesOutTorque()
        {
            Assert.True(Latch(false, 1, 10, 0.5, 10, 0.5));
            Assert.False(Latch(false, 1, 10, 0.5, 10, 2));
            Assert.False(Latch(false, 1, 10, 2, 10, 0.5));
        }

        [Fact]
        public void GimbalOnly_OffWithoutTheSettingAttitudeOrControl()
        {
            Assert.False(GimbalOverRcs.GimbalOnly(true, false, true, false, 1, 10, 0.5, 10, 0.5, 0.1));
            Assert.False(GimbalOverRcs.GimbalOnly(true, true, false, false, 1, 10, 0.5, 10, 0.5, 0.1));
            Assert.False(GimbalOverRcs.GimbalOnly(true, true, true, true, 1, 10, 0.5, 10, 0.5, 0.1));
        }
    }
}
