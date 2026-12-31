/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Procedures;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>A landing is broken off when the next one would be better, and not when it would end the same.</summary>
    public class GoAroundRuleTests
    {
        private const double RUNWAY_LENGTH = 2500;

        /// <summary>[m/s]</summary>
        private const double SPEED = 80;

        private static TouchdownPrediction Touchdown(double along, double stopsAt, double speed = SPEED) =>
            new TouchdownPrediction(along, speed, stopsAt, false, true);

        private static GoAroundReason Judge(in TouchdownPrediction present, in TouchdownPrediction planned) =>
            GoAroundRule.Judge(present, planned, RUNWAY_LENGTH);

        [Fact]
        public void LandsWhenAllIsWell()
        {
            Assert.Equal(GoAroundReason.NONE, Judge(Touchdown(400, 1900), Touchdown(300, 1800)));
        }

        [Fact]
        public void NoSecondTryWhenItWouldEndTheSame()
        {
            Assert.Equal(GoAroundReason.NONE, Judge(Touchdown(300, 2700), Touchdown(300, 2700)));
        }

        [Fact]
        public void GoesAroundWhenTheNextTryStops()
        {
            Assert.Equal(GoAroundReason.CANT_STOP, Judge(Touchdown(700, 2700), Touchdown(300, 2300)));
        }

        /// <summary>A stop a little before the end isn't one: planes stop later than predicted.</summary>
        [Fact]
        public void CountsTheMarginOfTheStop()
        {
            double latestStop = RUNWAY_LENGTH - TouchdownPrediction.StopMargin(SPEED);

            Assert.Equal(GoAroundReason.NONE, Judge(Touchdown(700, latestStop - 1), Touchdown(300, 1900)));
            Assert.Equal(GoAroundReason.CANT_STOP, Judge(Touchdown(700, latestStop + 1), Touchdown(300, 1900)));
        }

        [Fact]
        public void LandsWhenTheNextTryIsHardlyBetter()
        {
            Assert.Equal(GoAroundReason.NONE, Judge(Touchdown(300, 2500), Touchdown(300, 2500 - GoAroundRule.BETTER_STOP + 1)));
        }

        /// <summary>A gain of less than a tenth of the way is enough when only the next landing ends on the runway.</summary>
        [Fact]
        public void GoesAroundForASmallGainThatKeepsItOnTheRunway()
        {
            const double LENGTH = 4192;
            const double FAST   = 143;

            TouchdownPrediction runsOff = Touchdown(400, 4210, FAST);
            Assert.Equal(GoAroundReason.CANT_STOP, GoAroundRule.Judge(runsOff, Touchdown(400, 3830, FAST), LENGTH));
            Assert.Equal(GoAroundReason.NONE, GoAroundRule.Judge(runsOff, Touchdown(400, 4120, FAST), LENGTH));
        }

        /// <summary>Both stop on the runway, or neither does: the next touchdown isn't known well enough for a small gain.</summary>
        [Fact]
        public void NoSecondTryForASmallGainOtherwise()
        {
            const double LENGTH = 4192;
            const double FAST   = 143;

            Assert.Equal(GoAroundReason.NONE, GoAroundRule.Judge(Touchdown(400, 4180, FAST), Touchdown(400, 3800, FAST), LENGTH));
            Assert.Equal(GoAroundReason.NONE, GoAroundRule.Judge(Touchdown(400, 4600, FAST), Touchdown(400, 4220, FAST), LENGTH));
        }

        [Fact]
        public void GoesAroundBeforeTheRunway()
        {
            Assert.Equal(GoAroundReason.MISSES_THE_RUNWAY, Judge(Touchdown(-50, 1600), Touchdown(300, 1900)));
        }

        [Fact]
        public void GoesAroundPastTheRunway()
        {
            Assert.Equal(GoAroundReason.MISSES_THE_RUNWAY, Judge(Touchdown(2600, 4200), Touchdown(300, 1900)));
        }

        [Fact]
        public void NoSecondTryWhenTheNextOneMissesTheRunwayToo()
        {
            Assert.Equal(GoAroundReason.NONE, Judge(Touchdown(-200, 1600), Touchdown(-50, 1600)));
        }

        /// <summary>A plane without brakes never stops, whatever it does.</summary>
        [Fact]
        public void LandsWithoutBrakes()
        {
            const double NEVER = double.PositiveInfinity;

            Assert.Equal(GoAroundReason.NONE, Judge(Touchdown(300, NEVER), Touchdown(300, NEVER)));
            Assert.Equal(GoAroundReason.NONE, Judge(Touchdown(700, NEVER), Touchdown(300, NEVER)));
        }

        /// <summary>The drag is part of its stop, so that is as good a reason as the one of a slow touchdown.</summary>
        [Fact]
        public void GoesAroundForTheStopOfAFastTouchdown()
        {
            const double FAST = 140;

            Assert.Equal(GoAroundReason.CANT_STOP, Judge(Touchdown(400, 4000, FAST), Touchdown(300, 2000)));
            Assert.Equal(GoAroundReason.MISSES_THE_RUNWAY, Judge(Touchdown(-50, 4000, FAST), Touchdown(300, 2000)));
        }
    }
}
