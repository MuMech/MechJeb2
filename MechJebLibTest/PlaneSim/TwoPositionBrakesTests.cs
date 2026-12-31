/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    public class TwoPositionBrakesTests
    {
        private const double STEP = 0.02;

        private static void Ask(TwoPositionBrakes brakes, double share, double time)
        {
            for (double t = 0; t < time; t += STEP)
            {
                brakes.Follow(share, false);
                brakes.Turn(STEP);
            }
        }

        [Fact]
        public void TheBrakesKeyOpensThemAtOnce()
        {
            var brakes = new TwoPositionBrakes();
            brakes.Follow(0, false);

            Assert.False(brakes.AreOpenWith(false));
            Assert.True(brakes.AreOpenWith(true));
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        public void WithoutTheKeyTheyGoBackToWhatTheyWere(double shareBefore, bool wereOpen)
        {
            const double BETWEEN_THE_THRESHOLDS = 0.5;

            var brakes = new TwoPositionBrakes();
            brakes.Follow(shareBefore, false);

            brakes.Follow(BETWEEN_THE_THRESHOLDS, false);
            Assert.True(brakes.AreOpenWith(true));

            brakes.Follow(BETWEEN_THE_THRESHOLDS, false);
            Assert.Equal(wereOpen, brakes.AreOpenWith(false));
        }

        [Fact]
        public void TheyFollowTheShareWhileTheKeyIsOn()
        {
            var brakes = new TwoPositionBrakes();

            brakes.Follow(1, false);
            Assert.True(brakes.AreOpenWith(true));
            Assert.True(brakes.AreOpenWith(false));

            brakes.Follow(0, false);
            Assert.True(brakes.AreOpenWith(true));
            Assert.False(brakes.AreOpenWith(false));
        }

        [Fact]
        public void TheKeyOpensThoseThatStayClosed()
        {
            var brakes = new TwoPositionBrakes();
            brakes.Follow(1, true);

            Assert.True(brakes.AreOpenWith(true));
            Assert.False(brakes.AreOpenWith(false));
        }

        [Fact]
        public void AResetClosesThemAndPutsThemAtTheirClosedPosition()
        {
            var brakes = new TwoPositionBrakes();
            Ask(brakes, 1, 5);

            brakes.Reset();

            Assert.False(brakes.AreOpen);
            Assert.Equal(0, brakes.Position, 9);
        }

        [Fact]
        public void OpenBrakesStandOpenWhileTheShareChanges()
        {
            var brakes = new TwoPositionBrakes();
            Ask(brakes, 1, 5);

            foreach (double share in new[] { 0.9, 0.5, 0.31, 0.6 })
            {
                Ask(brakes, share, 5);
                Assert.Equal(1, brakes.Position, 9);
            }
        }

        [Fact]
        public void ShutBrakesStandShutWhileTheShareChanges()
        {
            var brakes = new TwoPositionBrakes();

            foreach (double share in new[] { 0.1, 0.5, 0.69, 0.4 })
            {
                Ask(brakes, share, 5);
                Assert.Equal(0, brakes.Position, 9);
            }
        }

        [Theory]
        [InlineData(0, false)]
        [InlineData(0.4, false)]
        [InlineData(0.6, true)]
        [InlineData(1, true)]
        public void StartsFromWhereTheyStand(double position, bool areOpen)
        {
            var brakes = new TwoPositionBrakes();

            brakes.StartFrom(position);

            Assert.Equal(position, brakes.Position, 9);
            Assert.Equal(areOpen, brakes.AreOpen);
        }

        /// <summary>Stock's airbrake: 70 degrees at 20 degrees per second.</summary>
        [Fact]
        public void TurnsAtTheSpeedOfAnAirbrake()
        {
            const double HALF_THE_WAY = 1.75;

            var brakes = new TwoPositionBrakes();
            Ask(brakes, 1, HALF_THE_WAY);
            Assert.InRange(brakes.Position, 0.48, 0.52);

            Ask(brakes, 1, 5);
            Ask(brakes, 0, HALF_THE_WAY);
            Assert.False(brakes.AreOpen);
            Assert.InRange(brakes.Position, 0.48, 0.52);

            Ask(brakes, 0, 5);
            Assert.Equal(0, brakes.Position, 9);
        }
    }
}
