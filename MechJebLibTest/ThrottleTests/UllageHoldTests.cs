/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Throttle;
using Xunit;

namespace MechJebLibTest.ThrottleTests
{
    public class UllageHoldTests
    {
        // RealFuels loaded, the RCS on, the engines off and unstable unless a test says otherwise
        private static UllageInputs Inputs(double ullage = 0.9, double lastThrottle = 0, double thrustCurrent = 0, double rcsThrustUp = 10,
            double thrustAvailable = 100, double thrustMinimum = 0, bool realFuels = true) =>
            new UllageInputs
            {
                RealFuelsLoaded = realFuels,
                HasEnabledRcs   = true,
                LowestUllage    = ullage,
                RcsThrustUp     = rcsThrustUp,
                ThrustCurrent   = thrustCurrent,
                ThrustAvailable = thrustAvailable,
                ThrustMinimum   = thrustMinimum,
                LastThrottle    = lastThrottle
            };

        private static void AssertNothing(UllageResult r)
        {
            Assert.False(r.LimitToZero);
            Assert.False(r.FireRcs);
        }

        [Fact]
        public void NoRealFuels_DoesNothing() => AssertNothing(UllageHold.Decide(0.5, 1, true, Inputs(realFuels: false)));

        [Fact]
        public void StableAndThrusting_DoesNothing() =>
            AssertNothing(UllageHold.Decide(0.5, 1, true, Inputs(0.997, thrustCurrent: 100, rcsThrustUp: 10)));

        [Fact]
        public void Unstable_NotBurning_HoldsAndFires()
        {
            UllageResult r = UllageHold.Decide(0.5, 1, true, Inputs(0.9, 0));
            Assert.True(r.LimitToZero);
            Assert.True(r.FireRcs);
        }

        [Fact]
        public void Unstable_Burning_FiresOnly()
        {
            UllageResult r = UllageHold.Decide(0.5, 1, true, Inputs(0.9, 0.5));
            Assert.False(r.LimitToZero);
            Assert.True(r.FireRcs);
        }

        [Fact]
        public void Stable_DribbleBelowRcs_DoesNothing() =>
            AssertNothing(UllageHold.Decide(0.5, 1, true, Inputs(0.997, thrustCurrent: 5, rcsThrustUp: 10, thrustAvailable: 8, thrustMinimum: 0)));

        [Fact]
        public void ThrottleZero_DoesNothing() => AssertNothing(UllageHold.Decide(0, 1, true, Inputs()));

        [Fact]
        public void LimitZero_DoesNothing() => AssertNothing(UllageHold.Decide(0.5, 0, true, Inputs()));

        [Fact]
        public void AutoRcsUllagingOff_DoesNothing() => AssertNothing(UllageHold.Decide(0.5, 1, false, Inputs()));

        [Fact]
        public void NoEnabledRcs_DoesNothing()
        {
            UllageInputs u = Inputs();
            u.HasEnabledRcs = false;
            AssertNothing(UllageHold.Decide(0.5, 1, true, u));
        }

        // stable, the engines not yet thrusting and a throttle over the RCS thrust: the RCS fires until the engines' thrust is up
        [Fact]
        public void Stable_NotYetThrusting_FiresOnly()
        {
            UllageResult r = UllageHold.Decide(0.5, 1, true, Inputs(0.997, thrustCurrent: 0, rcsThrustUp: 10, thrustAvailable: 100));
            Assert.False(r.LimitToZero);
            Assert.True(r.FireRcs);
        }

        // #2859: stable, no engine thrust and a throttle below the RCS thrust: no fire. RcsThrustUp is what the thrusters would give
        // whether the group is on or not, so the hold does not switch the group on one tick and off the next
        [Fact]
        public void Pr2859_StableDribbleWithNoThrust_DoesNotFire() =>
            AssertNothing(UllageHold.Decide(0.5, 1, true, Inputs(0.997, thrustCurrent: 0, rcsThrustUp: 10, thrustAvailable: 8)));
    }
}
