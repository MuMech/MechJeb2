/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Aerodynamics;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class SteeringAngleTests
    {
        private static readonly double[] _angles = { -15, -2, 0, 2, 15 };

        [Fact]
        public void BetweenTwoSimulatedAngles()
        {
            // 1 km short at 2 degrees, 3 km past at 15
            double angle = SteeringAngle.ToTarget(_angles, new double[] { -9000, -4000, -2000, -1000, 3000 }, 0);

            Assert.Equal(2 + 13 * 0.25, angle, 9);
        }

        [Fact]
        public void ASimulatedAngleThatIsLevelIsKept()
        {
            Assert.Equal(2, SteeringAngle.ToTarget(_angles, new double[] { -9000, -4000, -2000, 0, 3000 }, 0), 9);
        }

        [Fact]
        public void WhereMoreAngleLandsShorter()
        {
            Assert.Equal(1, SteeringAngle.ToTarget(_angles, new double[] { 9000, 4000, 2000, -2000, -3000 }, 0), 9);
        }

        [Fact]
        public void TheSmallestOfSeveral()
        {
            // level at -8.5, at 1 and at 8.5
            Assert.Equal(1, SteeringAngle.ToTarget(_angles, new double[] { -1000, 1000, 1000, -1000, 1000 }, 0), 9);
        }

        [Fact]
        public void TheSmallestOfARangeThatIsLevel()
        {
            Assert.Equal(0, SteeringAngle.ToTarget(_angles, new double[] { -1000, 0, 0, 0, 1000 }, 0), 9);
        }

        [Theory]
        [InlineData(-1, 15)]
        [InlineData(1, -15)]
        public void TheNearestLimitWhenNoAngleReaches(double side, double expected)
        {
            // every landing 10 to 1 km short, or 1 to 10 km past
            double[] past = side < 0
                ? new double[] { -10000, -6000, -5000, -4000, -1000 }
                : new double[] { 1000, 4000, 5000, 6000, 10000 };

            Assert.Equal(expected, SteeringAngle.ToTarget(_angles, past, 0), 9);
        }

        [Fact]
        public void AnAngleWithoutALandingIsLeftOut()
        {
            // the target is between 2 and 15 degrees, but 15 skips out of the atmosphere
            Assert.Equal(2, SteeringAngle.ToTarget(_angles, new[] { -9000, -4000, -2000, -1000, double.NaN }, 0), 9);
        }

        [Fact]
        public void NothingIsAssumedAcrossAnAngleWithoutALanding()
        {
            // short at -2 and past at 2, but nothing is known about 0
            Assert.Equal(-2, SteeringAngle.ToTarget(_angles, new[] { -9000, -1000, double.NaN, 1500, 9000 }, 0), 9);
        }

        [Fact]
        public void TheNearestToTheEntryAngleOfSeveral()
        {
            // a spaceplane that enters at 20 degrees and glides furthest at 18: level at 7 and at 28.5
            double[] angles = { 5, 18, 20, 22, 35 };

            Assert.Equal(28.5, SteeringAngle.ToTarget(angles, new double[] { -1000, 5500, 5000, 4000, -4000 }, 20), 9);
        }

        [Fact]
        public void TheEntryAngleOfARangeThatIsLevel()
        {
            double[] angles = { 25, 38, 40, 42, 55 };

            Assert.Equal(40, SteeringAngle.ToTarget(angles, new double[] { 1000, 0, 0, 0, -1000 }, 40), 9);
        }

        [Fact]
        public void NoLandingAtAll()
        {
            double[] none = { double.NaN, double.NaN, double.NaN, double.NaN, double.NaN };

            Assert.True(double.IsNaN(SteeringAngle.ToTarget(_angles, none, 0)));
        }

        [Theory]
        [InlineData(0, 0, -15, 15)] // a capsule
        [InlineData(40, 40, 25, 55)] // a shuttle, high up
        [InlineData(40, 33, 18, 48)] // it holds a little less
        [InlineData(40, 11, 0, 26)] // it holds much less: not through 0
        [InlineData(40, -5, 0, 10)] // the air turned it past 0
        [InlineData(40, -20, 0, 0)] // and far past it
        [InlineData(10, 10, -5, 25)]
        [InlineData(10, 4, -11, 19)] // a small entry angle may go through 0
        [InlineData(-40, -11, -26, 0)] // nose down
        [InlineData(-40, 5, -10, 0)]
        [InlineData(-10, -4, -19, 11)]
        public void TheRangeIsAroundTheAngleHeld(double entry, double held, double expectedLowest, double expectedHighest)
        {
            SteeringAngle.Range(entry, held, 15, out double lowest, out double highest);
            Assert.Equal(expectedLowest, lowest, 9);
            Assert.Equal(expectedHighest, highest, 9);
        }

        [Fact]
        public void SimulatesTheEndsAndTheAnglesCloseToTheOneHeld()
        {
            // a capsule
            Assert.Equal(new double[] { -15, -2, 0, 2, 15 }, SteeringAngle.ToSimulate(0, 0, 2, -15, 15));
            // close to an end
            Assert.Equal(new double[] { -15, 12, 14, 15 }, SteeringAngle.ToSimulate(14, 14, 2, -15, 15));
        }

        [Fact]
        public void SimulatesTheAnglesCloseToTheOneFlown()
        {
            // a plane asked for 30 degrees that holds 18
            Assert.Equal(new double[] { 3, 16, 18, 20, 28, 30, 32, 33 }, SteeringAngle.ToSimulate(30, 18, 2, 3, 33));
        }

        [Fact]
        public void ASmallMissIsCorrectedWithASmallChange()
        {
            // a plane that holds 18 degrees lands 600 m past the target. It glides less far with less angle, and more so the lower it is.
            const double HELD = 18;

            double PastTarget(double angle)
            {
                double below = HELD - Math.Min(angle, HELD);
                return 600 - 500 * below - 100 * below * below;
            }

            double[] angles = SteeringAngle.ToSimulate(33, HELD, 2, 3, 33);
            double angle = SteeringAngle.ToTarget(angles, Array.ConvertAll(angles, PastTarget), 40);

            Assert.InRange(angle, HELD - 2, HELD);
            Assert.InRange(PastTarget(angle), -200, 200);
        }

        [Theory]
        [InlineData(7, 0, 0, 7)] // a capsule
        [InlineData(50, 40, 40, 50)] // it holds the entry angle, and may hold more
        [InlineData(50, 40, 11, 11)] // more than it can hold flies as what it holds
        [InlineData(9, 40, 11, 9)]
        [InlineData(-50, -40, -11, -11)] // nose down
        [InlineData(-9, -40, -11, -9)]
        public void MoreThanItCanHoldFliesAsWhatItHolds(double angle, double entry, double held, double expected) =>
            Assert.Equal(expected, SteeringAngle.Flown(angle, entry, held), 9);

        [Theory]
        [InlineData(40, 40)]
        [InlineData(-10, -10)]
        [InlineData(25, 40)]
        public void TheAngleAskedForIsFlownWhenTheHeldOneIsNotKnown(double angle, double entry) =>
            Assert.Equal(angle, SteeringAngle.Flown(angle, entry, double.NaN));
    }
}
