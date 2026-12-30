/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using MechJebLib.Aerodynamics;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class PitchBalanceTests
    {
        private const double TOLERANCE = 0.2;

        // the air's moment grows evenly with the angle from the one where it is balanced: a positive slope brings the vessel back
        private static PitchBalance Balance(double slope, double balanced, double controls) =>
            new PitchBalance(angle =>
            {
                double air = slope * (angle - balanced);
                return new PitchMoments(air, air - controls, air + controls);
            });

        // the controls hold the angles in a range; outside it the moment pushes the vessel back towards the range
        private static PitchBalance HeldBetween(double lowest, double highest) =>
            new PitchBalance(angle =>
            {
                if (angle < lowest) return Pushing(1);
                if (angle > highest) return Pushing(-1);
                return new PitchMoments(0, -1, 1);
            });

        // way: 1 towards a larger angle, -1 towards a smaller one
        private static PitchMoments Pushing(int way) => new PitchMoments(-2 * way, -2 * way - 1, -2 * way + 1);

        private static double Command(double neutral, double atPitchUp, double atPitchDown) =>
            new PitchBalance(_ => new PitchMoments(neutral, atPitchUp, atPitchDown)).Command(10);

        [Theory]
        [InlineData(15)]
        [InlineData(0)]
        [InlineData(-20)]
        public void AnAngleThatHoldsIsKept(double asked) => Assert.Equal(asked, HeldBetween(-30, 30).HeldAngle(asked));

        [Theory]
        [InlineData(40, -5, 12, 12)]
        [InlineData(-40, -12, 5, -12)]
        [InlineData(10, 21, 30, 21)]
        public void ThePushEndsAtTheFirstAngleThatHolds(double asked, double lowest, double highest, double expected) =>
            Assert.Equal(expected, HeldBetween(lowest, highest).HeldAngle(asked), TOLERANCE);

        [Fact]
        public void ItCanTrimOnTheOtherSideOfTheAirflow() => Assert.Equal(-8, HeldBetween(-12, -8).HeldAngle(15), TOLERANCE);

        [Fact]
        public void WithoutTorqueItEndsWhereTheMomentChangesSide() => Assert.Equal(7, Balance(2, 7, 0).HeldAngle(30), TOLERANCE);

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void WhenNothingHoldsItIsTheAngleAskedFor(int push) => Assert.Equal(15, new PitchBalance(_ => Pushing(push)).HeldAngle(15));

        [Fact]
        public void AnAngleHeldMoreThan90DegreesAwayIsNotReached()
        {
            var balance = new PitchBalance(angle =>
            {
                Assert.InRange(angle, -75, 105);
                return Pushing(-1);
            });
            Assert.Equal(15, balance.HeldAngle(15));
        }

        [Fact]
        public void NoMomentTakesNoCommand() => Assert.Equal(0, Command(0, -50, 50));

        [Theory]
        [InlineData(10, -30, 40, 0.25)]
        [InlineData(-10, -40, 30, -0.25)]
        public void TheCommandBalancesTheMoment(double neutral, double atPitchUp, double atPitchDown, double expected) =>
            Assert.Equal(expected, Command(neutral, atPitchUp, atPitchDown), 12);

        [Theory]
        [InlineData(20, 0, 40, 1)] // just enough
        [InlineData(20, 5, 40, 1)] // not enough
        [InlineData(-20, -40, -5, -1)]
        public void TheCommandIsFullWhenItCannotBalance(double neutral, double atPitchUp, double atPitchDown, double expected) =>
            Assert.Equal(expected, Command(neutral, atPitchUp, atPitchDown), 12);

        [Fact]
        public void WithoutControlsThereIsNoCommand() => Assert.Equal(0, Command(20, 20, 20));

        [Fact]
        public void ControlsThatPushTheWrongWayCountForNothing() // the air comes from the tail
        {
            var moments = new PitchMoments(10, 40, -30);
            Assert.Equal(10, moments.AtPitchUp);
            Assert.Equal(10, moments.AtPitchDown);
            Assert.Equal(0, Command(10, 40, -30));
        }

        [Fact]
        public void TheMomentsOfTheHeldAngleAreNotWorkedOutAgainForItsCommand()
        {
            int asked = 0;
            var balance = new PitchBalance(_ =>
            {
                asked++;
                return new PitchMoments(10, -30, 40);
            });
            balance.Command(balance.HeldAngle(40));
            Assert.Equal(1, asked);
        }

        [Fact]
        public void AStableCapsuleHoldsWithoutControls() => Assert.True(Balance(2, 0, 0).Holds(0));

        [Fact]
        public void AStableCapsuleBalancedAFewDegreesOffTheAngleComesBackButDoesNotHoldIt()
        {
            Assert.True(Balance(2, 3, 0).ComesBack(0));
            Assert.True(Balance(2, -3, 0).ComesBack(0));
            Assert.False(Balance(2, 3, 0).Holds(0));
            Assert.False(Balance(2, -3, 0).Holds(0));
        }

        [Fact]
        public void AStableCapsuleBalancedFarFromTheAngleDoesNotComeBack()
        {
            Assert.False(Balance(2, 6, 0).ComesBack(0));
            Assert.False(Balance(2, -6, 0).ComesBack(0));
        }

        [Fact]
        public void AStableCapsuleWithoutControlsHoldsTheWholeDegreesNextToItsBalance()
        {
            PitchBalance balance = Balance(2, 3.4, 0);
            Assert.Equal(new double[] { 3, 4 }, StableAngleSearch.AnglesByCloseness(0).Where(balance.Holds).ToArray());
        }

        [Fact]
        public void AnUnstableCraftWithoutControlsDoesNotHold() => Assert.False(Balance(-2, 0, 0).Holds(0));

        [Fact]
        public void ControlsStrongerThanTheDisturbanceHoldAnUnstableCraft() => Assert.True(Balance(-2, 0, 11).Holds(0)); // 10 at 5 degrees

        [Fact]
        public void ACraftThatHoldsExactlyIsLostToADisturbance() => Assert.False(Balance(-2, 0, 9).Holds(0));

        [Fact]
        public void ADisturbanceOnEitherSideCounts()
        {
            // balanced at 2 degrees: 7 degrees away on one side, 3 on the other
            Assert.False(Balance(-2, 2, 11).Holds(0));
            Assert.False(Balance(-2, -2, 11).Holds(0));
        }

        [Fact]
        public void AnAngleTheControlsCannotReachDoesNotHold()
        {
            Assert.False(Balance(2, 0, 50).Holds(40));
            Assert.True(Balance(2, 0, 50).Holds(25));
        }

        [Fact]
        public void TheClosestAngleOfAShuttle() // its controls reach 25 degrees, and it settles there at 26
        {
            PitchBalance balance = Balance(2, 0, 50);
            Assert.Equal(26, StableAngleSearch.AnglesByCloseness(40).First(balance.Holds));
        }
    }
}
