/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>When the loads of a landing are looked for again, and what it flies by until they are there.</summary>
    public class GlideTableKeeperTests
    {
        private const double MASS   = 10;
        private const double HEIGHT = 5000;
        private const double SPEED  = 100;

        private static void Fill(GlideTable table, double lift, FlapPosition flaps = FlapPosition.IN)
        {
            for (int row = 0; row < GlideTable.MachCount; row++)
                FillRow(table, row, lift);
            for (int row = 0; row < GlideTable.HEIGHTS; row++)
                table.SetAir(row, AirState.REFERENCE_DENSITY, 340);
            table.Flaps = flaps;
            table.ForgetSpeeds();
        }

        private static void FillRow(GlideTable table, int row, double lift)
        {
            for (int angle = 0; angle < GlideTable.ANGLES; angle++)
                table.SetLoads(row, angle, lift, 1);
        }

        private static GlideTableKeeper Ready(FlapPosition flaps = FlapPosition.IN)
        {
            var keeper = new GlideTableKeeper(false, true);
            Fill(keeper.Next, 10, flaps);
            keeper.TakeNext(0, HEIGHT);
            return keeper;
        }

        /// <summary>
        ///     It has its first loads at once.  With FAR the flaps may have been on the move then, so it looks for them once more.
        /// </summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NeedsLoadsUntilItHasSome(bool isForFar)
        {
            const double BEGINS = 50;
            const double FILLED = 51;

            var keeper = new GlideTableKeeper(false, isForFar);
            keeper.Follow(BEGINS, HEIGHT, FlapPosition.IN);
            Assert.False(keeper.IsReady);
            Assert.True(keeper.NeedsLoads(BEGINS));

            Fill(keeper.Next, 10);
            keeper.TakeNext(FILLED, HEIGHT);
            keeper.Follow(FILLED, HEIGHT, FlapPosition.IN);
            Assert.True(keeper.IsReady);
            Assert.False(keeper.NeedsLoads(FILLED));

            const double STOPPED = BEGINS + Flaps.TIME_TO_MOVE;
            Assert.Equal(isForFar, keeper.NeedsLoads(STOPPED));
            Fill(keeper.Next, 10);
            keeper.TakeNext(STOPPED + 1, HEIGHT);
            keeper.Follow(STOPPED + 1, HEIGHT, FlapPosition.IN);
            Assert.False(keeper.NeedsLoads(STOPPED + 1));
        }

        /// <summary>Those after a lost part come at once, and again when the flaps have stopped.</summary>
        [Fact]
        public void DoesNotWaitForTheFlapsAfterALostPart()
        {
            const double MOVED_AT = 100;
            const double LOST_AT  = 103;

            GlideTableKeeper keeper = Ready();
            keeper.Follow(MOVED_AT - 1, HEIGHT, FlapPosition.IN);
            keeper.Follow(MOVED_AT, HEIGHT, FlapPosition.OUT);
            Assert.False(keeper.NeedsLoads(LOST_AT));
            keeper.ForgetLoads();
            Assert.True(keeper.NeedsLoads(LOST_AT));

            Fill(keeper.Next, 10, FlapPosition.OUT);
            keeper.TakeNext(LOST_AT, HEIGHT);
            Assert.False(keeper.NeedsLoads(LOST_AT));
            Assert.True(keeper.NeedsLoads(MOVED_AT + Flaps.TIME_TO_MOVE));
        }

        /// <summary>Some rows of the next table never get into the one in use.</summary>
        [Fact]
        public void KeepsTheOldLoadsUntilTheNextOnesAreAllThere()
        {
            GlideTableKeeper keeper = Ready();
            keeper.Table.Prepare(MASS, 9.81);
            double before = keeper.Table.HighestLoad(0, SPEED);

            keeper.ForgetLoads();
            FillRow(keeper.Next, 0, 20);
            FillRow(keeper.Next, 1, 20);
            Assert.True(keeper.NeedsLoads(1));
            Assert.Equal(before, keeper.Table.HighestLoad(0, SPEED));

            Fill(keeper.Next, 20);
            keeper.TakeNext(0, HEIGHT);
            keeper.Table.Prepare(MASS, 9.81);
            Assert.Equal(2 * before, keeper.Table.HighestLoad(0, SPEED), 9);
        }

        [Fact]
        public void NeedsLoadsOnceTheFlapsHaveStopped()
        {
            const double MOVED_AT = 100;

            GlideTableKeeper keeper = Ready();
            keeper.Follow(MOVED_AT - 1, HEIGHT, FlapPosition.IN);
            keeper.Follow(MOVED_AT, HEIGHT, FlapPosition.OUT);
            Assert.False(keeper.NeedsLoads(MOVED_AT));
            Assert.False(keeper.NeedsLoads(MOVED_AT + Flaps.TIME_TO_MOVE - 0.1));
            Assert.True(keeper.NeedsLoads(MOVED_AT + Flaps.TIME_TO_MOVE));
        }

        [Fact]
        public void KnowsWhichFlapsItsLoadsAreFor()
        {
            GlideTableKeeper keeper = Ready(FlapPosition.OUT);
            Assert.True(keeper.Table.IsFor(FlapPosition.OUT));
            Assert.False(keeper.Table.IsFor(FlapPosition.IN));
        }

        /// <summary>The loads with the flaps in and out are both there.</summary>
        [Fact]
        public void NeedsNoLoadsForFlapsItKnows()
        {
            var keeper = new GlideTableKeeper(true, true);
            Fill(keeper.Next, 10);
            Fill(keeper.Next.WithFlaps!, 15, FlapPosition.OUT);
            keeper.TakeNext(0, HEIGHT);

            keeper.Follow(0, HEIGHT, FlapPosition.IN);
            keeper.Follow(1, HEIGHT, FlapPosition.OUT);
            Assert.False(keeper.NeedsLoads(1 + Flaps.TIME_TO_MOVE));
            Assert.NotNull(keeper.Table.WithFlaps);
        }

        /// <summary>Filling them showed that the flaps can't be used.</summary>
        [Fact]
        public void ForgetsTheTableWithFlapsWhenThereIsNone()
        {
            var keeper = new GlideTableKeeper(true, true);
            Fill(keeper.Next, 10);
            keeper.Next.WithFlaps = null;
            keeper.TakeNext(0, HEIGHT);
            Assert.Null(keeper.Table.WithFlaps);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NeedsLoadsForMuchLowerWhereTheyChange(bool loadsChangeWithHeight)
        {
            const double STOPPED = Flaps.TIME_TO_MOVE;

            var keeper = new GlideTableKeeper(false, loadsChangeWithHeight);
            keeper.Follow(0, HEIGHT, FlapPosition.IN);
            Fill(keeper.Next, 10);
            keeper.TakeNext(STOPPED, HEIGHT);

            keeper.Follow(STOPPED, HEIGHT - 1400, FlapPosition.IN);
            Assert.False(keeper.NeedsLoads(STOPPED));
            keeper.Follow(STOPPED + 1, HEIGHT - 1600, FlapPosition.IN);
            Assert.Equal(loadsChangeWithHeight, keeper.NeedsLoads(STOPPED + 1));
        }
    }
}
