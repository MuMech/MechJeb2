/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Aerodynamics;
using MechJebLib.Primitives;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class StallingAeroGridTests
    {
        private const double ANGLE_STEP          = 10;
        private const double CLEAN_LIFT          = 100;
        private const double STALLED_LIFT        = 40;
        private const double HIGHEST_STALL_ANGLE = 40;

        private static readonly V3 _flightDirection = new V3(0, 1, 0);

        private static readonly double[] _machs      = { 0.5, 1, 2 };
        private static readonly double[] _stallMachs = { 0.5, 1 };
        private static readonly double[] _altitudes  = { 0, 50000 };

        // Clean wings stall from 30 degrees on at Mach 0.5 and from 40 on at Mach 1, not at Mach 2. Stalled ones recover 10 degrees below.
        private static double StallAngle(double mach) => mach < 0.75 ? 30 : mach < 1.5 ? 40 : 90;

        private static AeroAreas Areas(bool stalled) => new AeroAreas { Force = new V3(0, 0, stalled ? STALLED_LIFT : CLEAN_LIFT) };

        // without its sign, for an angle of the grid, which goes from 0 to 360
        private static double Size(double angle) => Math.Abs(Math.IEEERemainder(angle, 360));

        private static AeroAreas? CleanPoint(double mach, int altitude, double angle) => Areas(Size(angle) >= StallAngle(mach));

        private static AeroAreas? StalledPoint(double mach, int altitude, double angle) => Areas(Size(angle) > StallAngle(mach) - 20);

        private static ControlledAeroGrid Wings(double[] machs, AeroGrid.Source source) =>
            new ControlledAeroGrid(new AeroGrid(machs, _altitudes, ANGLE_STEP, source), null, null);

        private static StallingAeroGrid Grid() =>
            new StallingAeroGrid(Wings(_machs, CleanPoint), Wings(_stallMachs, StalledPoint), _stallMachs, HIGHEST_STALL_ANGLE);

        // clean wings that keep their lift, and stalled ones that lose it at the angles given
        private static StallingAeroGrid Differing(double angleStep, Func<double, bool> differsAt)
        {
            var clean = new AeroGrid(_machs, _altitudes, angleStep, (mach, altitude, angle) => Areas(false));
            var stalled = new AeroGrid(_stallMachs, _altitudes, angleStep,
                (mach, altitude, angle) => Areas(differsAt(Math.IEEERemainder(angle, 360))));
            return new StallingAeroGrid(new ControlledAeroGrid(clean, null, null), new ControlledAeroGrid(stalled, null, null), _stallMachs,
                HIGHEST_STALL_ANGLE);
        }

        // small wings that stall before the main ones, with nothing different at 20 degrees
        private static bool InOneOfTwoRanges(double angle)
        {
            double size = Math.Abs(angle);
            bool inTheFirst = size >= 10 && size <= 15;
            bool inTheSecond = size >= 25 && size <= 30;
            return inTheFirst || inTheSecond;
        }

        private static double Lift(AeroAreas? areas)
        {
            Assert.NotNull(areas);
            return areas!.Value.Force.z;
        }

        [Theory]
        [InlineData(0.5, 5, false)]
        [InlineData(0.5, 10, false)]
        [InlineData(0.5, 30, true)]
        [InlineData(0.5, 60, true)]
        [InlineData(1, 20, false)]
        [InlineData(1, 40, true)]
        [InlineData(0.5, -10, false)]
        [InlineData(0.5, -30, true)]
        public void OutsideTheRangeTheAngleAloneDecides(double mach, double angle, bool stalled)
        {
            StallingAeroGrid grid = Grid();
            Assert.Equal(stalled, grid.AreWingsStalled(mach, angle, false));
            Assert.Equal(stalled, grid.AreWingsStalled(mach, angle, true));
        }

        [Theory]
        [InlineData(20)]
        [InlineData(-20)]
        public void BetweenTwoRangesTheWingsStayAsTheyWere(double angle)
        {
            StallingAeroGrid grid = Differing(5, InOneOfTwoRanges);
            Assert.False(grid.AreWingsStalled(0.5, angle, false));
            Assert.True(grid.AreWingsStalled(0.5, angle, true));
        }

        [Fact]
        public void TwoRangesAreOneFromTheFirstAngleToTheLast()
        {
            StallingAeroGrid grid = Differing(5, InOneOfTwoRanges);
            Assert.False(grid.AreWingsStalled(0.5, 5, true));
            Assert.True(grid.AreWingsStalled(0.5, 35, false));
        }

        [Fact]
        public void EachSideOfZeroHasItsOwnRange()
        {
            StallingAeroGrid grid = Differing(ANGLE_STEP, angle => angle == 20);
            Assert.True(grid.AreWingsStalled(0.5, 35, false));
            Assert.False(grid.AreWingsStalled(0.5, -35, true));
        }

        // the range is 20 degrees from the tail, on one side of it
        [Theory]
        [InlineData(160)]
        [InlineData(-160)]
        public void EachSideOfTheTailHasItsOwnRange(double angleWithARange)
        {
            StallingAeroGrid grid = Differing(ANGLE_STEP, angle => angle == angleWithARange);
            int side = Math.Sign(angleWithARange);
            Assert.True(grid.AreWingsStalled(0.5, side * 145, false));
            Assert.False(grid.AreWingsStalled(0.5, -side * 145, true));
        }

        [Fact]
        public void AnAngleBeyondTheComparedOnesIsStalledWhenThereIsARange()
        {
            StallingAeroGrid grid = Differing(ANGLE_STEP, angle => Math.Abs(angle) == 20);
            Assert.True(grid.AreWingsStalled(0.5, 90, false));
            Assert.True(grid.AreWingsStalled(0.5, -90, false));
        }

        // with the tail 25 degrees off the airflow, the wings are 25 degrees off it too
        [Theory]
        [InlineData(155)]
        [InlineData(-155)]
        public void TheAngleIsMeasuredFromTheTailWhenItIsCloser(double angle)
        {
            StallingAeroGrid grid = Differing(5, attack => Math.Abs(attack) == 155);
            Assert.False(grid.AreWingsStalled(0.5, angle, false));
            Assert.True(grid.AreWingsStalled(0.5, angle, true));

            // 15 and 35 degrees from the tail
            Assert.False(grid.AreWingsStalled(0.5, Math.Sign(angle) * 165, true));
            Assert.True(grid.AreWingsStalled(0.5, Math.Sign(angle) * 145, false));

            // nose first they don't stall
            Assert.False(grid.AreWingsStalled(0.5, Math.Sign(angle) * 25, true));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(180)]
        [InlineData(-180)]
        [InlineData(540)]
        public void StraightAlongTheAirflowTheWingsAreCleanAndNothingIsAsked(double angle)
        {
            int asked = 0;

            AeroAreas? Count(double mach, int altitude, double attack)
            {
                asked++;
                return Areas(true);
            }

            var grid = new StallingAeroGrid(Wings(_machs, Count), Wings(_stallMachs, Count), _stallMachs, HIGHEST_STALL_ANGLE);
            Assert.False(grid.AreWingsStalled(0.5, angle, false));
            Assert.False(grid.AreWingsStalled(0.5, angle, true));
            Assert.Equal(0, asked);
        }

        [Fact]
        public void AnAngleBeyondTheComparedOnesIsCleanWhenThereIsNoRange()
        {
            StallingAeroGrid grid = Differing(ANGLE_STEP, angle => false);
            Assert.False(grid.AreWingsStalled(0.5, 90, true));
            // 80 degrees from the tail
            Assert.False(grid.AreWingsStalled(0.5, -100, true));
        }

        [Fact]
        public void ARangeThatReachesTheHighestStallAngleEndsAStepPastIt()
        {
            StallingAeroGrid grid = Differing(ANGLE_STEP, angle => Math.Abs(angle) >= 30);
            Assert.False(grid.AreWingsStalled(0.5, 20, true));
            Assert.False(grid.AreWingsStalled(0.5, 40, false));
            Assert.True(grid.AreWingsStalled(0.5, 40, true));
            Assert.True(grid.AreWingsStalled(0.5, 50, false));
        }

        [Fact]
        public void TheGridsAreOnlyAskedForTheAnglesThatDecide()
        {
            int asked = 0;

            AeroAreas? Count(double mach, int altitude, double angle)
            {
                asked++;
                return CleanPoint(mach, altitude, angle);
            }

            // they differ at 20 degrees
            AeroAreas? CountStalled(double mach, int altitude, double angle)
            {
                asked++;
                return StalledPoint(mach, altitude, angle);
            }

            var grid = new StallingAeroGrid(Wings(_machs, Count), Wings(_stallMachs, CountStalled), _stallMachs, HIGHEST_STALL_ANGLE);

            // in the range: 20 degrees from each of the two, once
            grid.AreWingsStalled(0.5, 20, true);
            grid.AreWingsStalled(0.5, 20, false);
            Assert.Equal(2, asked);

            // below the range: 10 and 0 too
            grid.AreWingsStalled(0.5, 5, false);
            Assert.Equal(6, asked);

            // above it: 30 and 40 too
            grid.AreWingsStalled(0.6, 35, false);
            Assert.Equal(10, asked);

            grid.AreWingsStalled(0.5, 5, true);
            grid.AreWingsStalled(0.5, 25, false);
            grid.AreWingsStalled(0.5, 90, false);
            Assert.Equal(10, asked);
        }

        // The points stay in the grids, so counting the questions can't tell whether the comparisons are kept too. The grid reads its Mach
        // numbers when it compares: with another one put in after the first question, a comparison made again has another result.
        [Fact]
        public void TheGridsAreComparedOnce()
        {
            double[] stallMachs = { 0.5 };
            var grid = new StallingAeroGrid(Wings(_machs, CleanPoint), Wings(_stallMachs, StalledPoint), stallMachs, HIGHEST_STALL_ANGLE);
            Assert.True(grid.AreWingsStalled(0.5, 35, false));

            // where clean wings only stall from 40 degrees on
            stallMachs[0] = 1;
            Assert.True(grid.AreWingsStalled(0.5, 35, false));

            var other = new StallingAeroGrid(Wings(_machs, CleanPoint), Wings(_stallMachs, StalledPoint), stallMachs, HIGHEST_STALL_ANGLE);
            Assert.False(other.AreWingsStalled(0.5, 35, false));
        }

        // a fifth of the clean force is the last trace of a stall
        [Theory]
        [InlineData(81, false)]
        [InlineData(119, false)]
        [InlineData(79, true)]
        [InlineData(121, true)]
        public void AStalledLiftWithinAFifthOfTheCleanOneIsAlike(double stalledLift, bool differs)
        {
            AeroAreas? Point(double mach, int altitude, double angle) =>
                Size(angle) == 20 ? new AeroAreas { Force = new V3(0, 0, stalledLift) } : Areas(false);

            var grid = new StallingAeroGrid(Wings(_machs, (mach, altitude, angle) => Areas(false)), Wings(_stallMachs, Point), _stallMachs,
                HIGHEST_STALL_ANGLE);

            Assert.Equal(differs, grid.AreWingsStalled(0.5, 20, true));
            Assert.Equal(differs, grid.AreWingsStalled(0.5, 35, false));
        }

        [Fact]
        public void AComparisonWithAMissingPointIsMadeAgain()
        {
            bool refuses = true;
            var grid = new StallingAeroGrid(
                Wings(_machs, CleanPoint),
                Wings(_stallMachs, (mach, altitude, angle) => refuses && angle == 20 ? null : StalledPoint(mach, altitude, angle)),
                _stallMachs, HIGHEST_STALL_ANGLE);

            Assert.False(grid.AreWingsStalled(0.5, 35, false));

            refuses = false;
            Assert.True(grid.AreWingsStalled(0.5, 35, false));
        }

        [Fact]
        public void RefusesWingsWithAnotherAngleStep()
        {
            var finer = new ControlledAeroGrid(new AeroGrid(_stallMachs, _altitudes, 5, StalledPoint), null, null);
            Assert.Throws<ArgumentException>(() => new StallingAeroGrid(Wings(_machs, CleanPoint), finer, _stallMachs, HIGHEST_STALL_ANGLE));
        }

        // the range goes from the last angle of the grid where the two are alike to the first one where they are alike again
        [Theory]
        [InlineData(0.5, 11)]
        [InlineData(0.5, 20)]
        [InlineData(0.5, 25)]
        [InlineData(0.5, 29)]
        [InlineData(1, 30)]
        [InlineData(0.5, -20)]
        public void InTheRangeTheWingsStayAsTheyWere(double mach, double angle)
        {
            StallingAeroGrid grid = Grid();
            Assert.False(grid.AreWingsStalled(mach, angle, false));
            Assert.True(grid.AreWingsStalled(mach, angle, true));
        }

        [Theory]
        [InlineData(365, false)]
        [InlineData(-355, false)]
        [InlineData(350, false)]
        [InlineData(330, true)]
        [InlineData(395, true)]
        public void TheAngleCanBeAnyNumberOfTurns(double angle, bool stalled)
        {
            StallingAeroGrid grid = Grid();
            Assert.Equal(stalled, grid.AreWingsStalled(0.5, angle, !stalled));
        }

        [Fact]
        public void TheWingsAreCleanAboveTheMachNumbersTheyStallAt()
        {
            StallingAeroGrid grid = Grid();
            Assert.False(grid.AreWingsStalled(1.2, 45, true));
            Assert.False(grid.AreWingsStalled(2, 45, true));
        }

        [Fact]
        public void GivesTheForceOfTheWingsAsTheyAre()
        {
            StallingAeroGrid grid = Grid();
            Assert.Equal(CLEAN_LIFT, Lift(grid.At(0.5, 1000, 20, 0, _flightDirection, false)), 9);
            Assert.Equal(STALLED_LIFT, Lift(grid.At(0.5, 1000, 20, 0, _flightDirection, true)), 9);
            Assert.Equal(CLEAN_LIFT, Lift(grid.At(0.5, 1000, 5, 0, _flightDirection, true)), 9);
            Assert.Equal(STALLED_LIFT, Lift(grid.At(0.5, 1000, 35, 0, _flightDirection, false)), 9);
        }

        // a plane that slows below the speed of sound at a steady angle under its stall angle glides on with clean wings
        [Fact]
        public void SlowingDownAtASteadyAngleKeepsTheWingsClean()
        {
            StallingAeroGrid grid = Grid();
            bool stalled = false;
            foreach (double mach in new[] { 3, 1.5, 1, 0.8, 0.6, 0.3 })
                stalled = grid.AreWingsStalled(mach, 23, stalled);
            Assert.False(stalled);
        }

        [Fact]
        public void WingsRecoverOnlyBelowTheRange()
        {
            StallingAeroGrid grid = Grid();
            bool stalled = grid.AreWingsStalled(0.5, 35, false);
            Assert.True(stalled);
            stalled = grid.AreWingsStalled(0.5, 22, stalled);
            Assert.True(stalled);
            stalled = grid.AreWingsStalled(0.5, 8, stalled);
            Assert.False(stalled);
            stalled = grid.AreWingsStalled(0.5, 22, stalled);
            Assert.False(stalled);
        }

        [Fact]
        public void WithoutAStalledGridTheWingsNeverStall()
        {
            var grid = new StallingAeroGrid(Wings(_machs, (mach, altitude, angle) => Areas(false)), null, _stallMachs, HIGHEST_STALL_ANGLE);
            Assert.False(grid.AreWingsStalled(0.5, 40, true));
            Assert.Equal(CLEAN_LIFT, Lift(grid.At(0.5, 0, 40, 0, _flightDirection, true)), 9);
        }

        [Fact]
        public void OnlyStalledWingsNeedMachNumbersToStallAt()
        {
            double[] none = Array.Empty<double>();
            var grid = new StallingAeroGrid(Wings(_machs, CleanPoint), null, none, HIGHEST_STALL_ANGLE);
            Assert.False(grid.AreWingsStalled(0.5, 35, true));

            Assert.Throws<ArgumentException>(() =>
                new StallingAeroGrid(Wings(_machs, CleanPoint), Wings(_stallMachs, StalledPoint), none, HIGHEST_STALL_ANGLE));
        }

        [Fact]
        public void HasThePitchControlsOfItsCleanWings()
        {
            var effect = new AeroGrid(_machs, _altitudes, ANGLE_STEP, CleanPoint);
            var withControls = new ControlledAeroGrid(new AeroGrid(_machs, _altitudes, ANGLE_STEP, CleanPoint), effect, effect);

            Assert.True(new StallingAeroGrid(withControls, null, _stallMachs, HIGHEST_STALL_ANGLE).HasPitchControls);
            Assert.False(Grid().HasPitchControls);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WithoutAnAnswerTheWingsStayAsTheyWereAndTheNextCallAsksAgain(bool cleanRefuses)
        {
            bool refuses = true;
            var grid = new StallingAeroGrid(
                Wings(_machs, (mach, altitude, angle) => refuses && cleanRefuses ? null : CleanPoint(mach, altitude, angle)),
                Wings(_stallMachs, (mach, altitude, angle) => refuses && !cleanRefuses ? null : StalledPoint(mach, altitude, angle)),
                _stallMachs, HIGHEST_STALL_ANGLE);

            Assert.False(grid.AreWingsStalled(0.5, 35, false));
            Assert.True(grid.AreWingsStalled(0.5, 5, true));
            Assert.Null(grid.At(0.5, 0, 35, 0, _flightDirection, false));
            Assert.Null(grid.At(0.5, 0, 5, 0, _flightDirection, true));

            refuses = false;
            Assert.True(grid.AreWingsStalled(0.5, 35, false));
            Assert.False(grid.AreWingsStalled(0.5, 5, true));
            Assert.Equal(STALLED_LIFT, Lift(grid.At(0.5, 0, 35, 0, _flightDirection, false)), 9);
            Assert.Equal(CLEAN_LIFT, Lift(grid.At(0.5, 0, 5, 0, _flightDirection, true)), 9);
        }
    }
}
