/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Procedures;
using Xunit;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>The fastest touchdown that stops on the runway, found with one prediction at a time.</summary>
    public class TouchdownSpeedSearchTests
    {
        /// <summary>From the usual touchdown speed, and from the slowest [m].</summary>
        private const double USUAL_STOP   = 3000;
        private const double SLOWEST_STOP = 2000;

        /// <summary>[m]</summary>
        private const double RUNWAY_LENGTH = 2500;

        /// <summary>[m/s]</summary>
        private const double SPEED = 80;

        private static readonly double _margin = TouchdownPrediction.StopMargin(SPEED);

        private const int MOST_PREDICTIONS = 7;

        private static double StopFrom(double shortage) => USUAL_STOP + (SLOWEST_STOP - USUAL_STOP) * shortage;

        /// <summary>Runs one search to its end.</summary>
        /// <returns>How many predictions it asked for.</returns>
        private static int Run(TouchdownSpeedSearch search, double runwayLength)
        {
            int predictions = 0;
            search.Start();
            while (search.IsRunning)
            {
                predictions++;
                search.Take(new TouchdownPrediction(300, SPEED, StopFrom(search.Asked), false, true), runwayLength);
                Assert.InRange(predictions, 1, MOST_PREDICTIONS);
            }

            return predictions;
        }

        [Fact]
        public void KeepsTheUsualSpeedOnALongRunway()
        {
            var search = new TouchdownSpeedSearch();
            int predictions = Run(search, USUAL_STOP + _margin + 1);

            Assert.Equal(1, predictions);
            Assert.Equal(0, search.Shortage);
            Assert.Equal(USUAL_STOP, search.Planned.StopsAt);
            Assert.False(search.RunwayIsTooShort);
        }

        [Fact]
        public void TakesTheSlowestWhenNoneStops()
        {
            var search = new TouchdownSpeedSearch();
            int predictions = Run(search, SLOWEST_STOP + _margin - 1);

            Assert.Equal(2, predictions);
            Assert.Equal(1, search.Shortage);
            Assert.Equal(SLOWEST_STOP, search.Planned.StopsAt);
            Assert.True(search.RunwayIsTooShort);
        }

        /// <summary>The one it takes stops, and one that is a little faster doesn't.</summary>
        [Theory]
        [InlineData(2010)]
        [InlineData(2300)]
        [InlineData(2500)]
        [InlineData(2990)]
        public void TakesTheFastestThatStops(double lastStop)
        {
            const double CLOSE = 0.04;
            var search = new TouchdownSpeedSearch();
            Run(search, lastStop + _margin);

            double fastestThatStops = (USUAL_STOP - lastStop) / (USUAL_STOP - SLOWEST_STOP);
            Assert.InRange(search.Shortage, fastestThatStops - 1e-9, Min(fastestThatStops + CLOSE, 1));
            Assert.Equal(StopFrom(search.Shortage), search.Planned.StopsAt);
            Assert.False(search.RunwayIsTooShort);
        }

        /// <summary>The result of the search before stays until the next one has its own.</summary>
        [Fact]
        public void KeepsItsResultWhileItSearchesAgain()
        {
            var search = new TouchdownSpeedSearch();
            Assert.False(search.HasResult);
            Run(search, SLOWEST_STOP);
            Assert.True(search.HasResult);

            search.Start();

            Assert.True(search.HasResult);
            Assert.Equal(1, search.Shortage);
            Assert.True(search.RunwayIsTooShort);
        }

        /// <summary>One that can't be relied on doesn't count as a stop, wherever it says that the plane stops.</summary>
        [Fact]
        public void DoesNotTrustAnUnreliableStop()
        {
            const double RELIABLE_FROM = 0.5;
            const double CLOSE         = 0.04;
            const double STOPS_EARLY   = 1000;

            var search = new TouchdownSpeedSearch();
            search.Start();
            while (search.IsRunning)
            {
                bool isReliable = search.Asked >= RELIABLE_FROM;
                search.Take(new TouchdownPrediction(300, SPEED, STOPS_EARLY, false, isReliable), RUNWAY_LENGTH);
            }

            Assert.InRange(search.Shortage, RELIABLE_FROM, RELIABLE_FROM + CLOSE);
            Assert.True(search.Planned.IsReliable);
            Assert.False(search.RunwayIsTooShort);
        }

        [Fact]
        public void TakesTheSlowestWithoutBrakes()
        {
            var search = new TouchdownSpeedSearch();
            search.Start();
            while (search.IsRunning)
                search.Take(new TouchdownPrediction(300, SPEED, double.PositiveInfinity, false, true), RUNWAY_LENGTH);

            Assert.Equal(1, search.Shortage);
            Assert.True(search.RunwayIsTooShort);
        }
    }
}
