/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Threading;
using MechJebLib.Aerodynamics;
using MechJebLib.Primitives;
using Xunit;

namespace MechJebLibTest.AerodynamicsTests
{
    public class AeroGridTests
    {
        private const double ANGLE_STEP = 10;

        private static readonly double[] _machs     = { 0.5, 1, 2, 5 };
        private static readonly double[] _altitudes = { 0, 40000, 50000, 80000 };

        // linear along each axis, and along 1/Mach above Mach 1, so the grid must give it back exactly between its points
        private static AeroAreas Linear(double mach, double altitude, double angle)
        {
            double alongMach = mach <= 1 ? mach : 2 - 1 / mach;
            return new AeroAreas { Force = new V3(angle, -10 - alongMach, altitude / 1000), PitchMoment = 3 * angle - alongMach };
        }

        private static AeroAreas? LinearPoint(double mach, int altitude, double angle) => Linear(mach, _altitudes[altitude], angle);

        private static AeroGrid LinearGrid() => new AeroGrid(_machs, _altitudes, ANGLE_STEP, LinearPoint);

        private static void AssertAreas(AeroAreas expected, AeroAreas? actual)
        {
            Assert.NotNull(actual);
            Assert.Equal(expected.Force.x, actual!.Value.Force.x, 9);
            Assert.Equal(expected.Force.y, actual.Value.Force.y, 9);
            Assert.Equal(expected.Force.z, actual.Value.Force.z, 9);
            Assert.Equal(expected.PitchMoment, actual.Value.PitchMoment, 9);
        }

        [Fact]
        public void GivesItsPointsBack()
        {
            AeroGrid grid = LinearGrid();
            foreach (double mach in _machs)
            foreach (double altitude in _altitudes)
            foreach (double angle in new double[] { 0, 10, 180, 350 })
                AssertAreas(Linear(mach, altitude, angle), grid.At(mach, altitude, angle));
        }

        [Theory]
        [InlineData(1.5, 20000, 5)]
        [InlineData(3.2, 41000, 19)]
        [InlineData(0.7, 65000, 180)]
        [InlineData(4.99, 79999, 272.5)]
        public void IsLinearBetweenItsPoints(double mach, double altitude, double angle) =>
            AssertAreas(Linear(mach, altitude, angle), LinearGrid().At(mach, altitude, angle));

        // a grid over Mach numbers alone, of one number
        private static double At(double[] machs, Func<double, double> liftAt, double mach)
        {
            var grid = new AeroGrid(machs, _altitudes, ANGLE_STEP,
                (machOfPoint, altitude, angle) => new AeroAreas { Force = new V3(0, 0, liftAt(machOfPoint)) });
            AeroAreas? areas = grid.At(mach, 0, 0);
            Assert.NotNull(areas);
            return areas!.Value.Force.z;
        }

        [Theory]
        [InlineData(7)]
        [InlineData(8)]
        [InlineData(9.9)]
        [InlineData(12)]
        [InlineData(14)]
        public void ALiftThatFallsAsOneOverMachIsReadExactly(double mach) =>
            Assert.Equal(60 / mach, At(new[] { 1.0, 6, 10, 15 }, machOfPoint => 60 / machOfPoint, mach), 9);

        [Theory]
        [InlineData(0.6)]
        [InlineData(0.85)]
        [InlineData(0.95)]
        public void UpToMachOneItIsLinearInTheMachNumber(double mach) =>
            Assert.Equal(5 + 2 * mach, At(new[] { 0.5, 0.9, 1, 1.1 }, machOfPoint => 5 + 2 * machOfPoint, mach), 9);

        [Fact]
        public void BetweenAPointBelowMachOneAndOneAboveItIsLinearToo() =>
            Assert.Equal(2, At(new[] { 0.5, 1.5 }, machOfPoint => 2 * machOfPoint, 1), 9);

        [Fact]
        public void ItHasNoJumpAtMachOne()
        {
            double[] machs = { 0.9, 1, 1.1 };
            double LiftAt(double mach) => 10 * mach * mach;

            Assert.Equal(10, At(machs, LiftAt, 1), 12);
            Assert.Equal(10, At(machs, LiftAt, 1 - 1e-9), 6);
            Assert.Equal(10, At(machs, LiftAt, 1 + 1e-9), 6);
        }

        [Fact]
        public void KeepsItsEdgeValuesOutside()
        {
            AeroGrid grid = LinearGrid();
            AssertAreas(Linear(0.5, 0, 20), grid.At(0.1, -200, 20));
            AssertAreas(Linear(5, 80000, 20), grid.At(25, 95000, 20));
        }

        [Fact]
        public void TheAnglesGoAllTheWayRound()
        {
            AeroGrid grid = LinearGrid();
            AssertAreas(Linear(1, 0, 340), grid.At(1, 0, -20));
            AssertAreas(Linear(1, 0, 180), grid.At(1, 0, -180));
            AssertAreas(Linear(1, 0, 15), grid.At(1, 0, 375));
            // halfway between 350 and 0
            AssertAreas(Linear(1, 0, 175), grid.At(1, 0, -5));
        }

        [Fact]
        public void AsksOnlyForThePointsAroundAndOnce()
        {
            var asked = new List<string>();
            var grid = new AeroGrid(_machs, _altitudes, ANGLE_STEP, (mach, altitude, angle) =>
            {
                asked.Add($"{mach:F1} {altitude} {angle:F0}");
                return LinearPoint(mach, altitude, angle);
            });

            grid.At(1.5, 20000, 5);
            string[] around = { "1.0 0 0", "1.0 0 10", "1.0 1 0", "1.0 1 10", "2.0 0 0", "2.0 0 10", "2.0 1 0", "2.0 1 10" };
            Assert.Equal(around, asked.ToArray());

            grid.At(1.7, 30000, 9);
            Assert.Equal(8, asked.Count);
        }

        [Fact]
        public void AtAPointItAsksForNoOther()
        {
            int asked = 0;
            var grid = new AeroGrid(_machs, _altitudes, ANGLE_STEP, (mach, altitude, angle) =>
            {
                asked++;
                return LinearPoint(mach, altitude, angle);
            });

            grid.At(2, 40000, 180);
            Assert.Equal(1, asked);
        }

        [Fact]
        public void ARefusedPointIsNotKept()
        {
            bool refuses = true;
            int asked = 0;
            var grid = new AeroGrid(_machs, _altitudes, ANGLE_STEP, (mach, altitude, angle) =>
            {
                asked++;
                return refuses ? null : LinearPoint(mach, altitude, angle);
            });

            Assert.Null(grid.At(1, 0, 20));

            refuses = false;
            asked   = 0;
            AssertAreas(Linear(1, 0, 20), grid.At(1, 0, 20));
            Assert.Equal(1, asked);
        }

        [Fact]
        public void OneRefusedPointAroundIsEnoughForNoAnswerAndTheOthersAreKept()
        {
            var grid = new AeroGrid(_machs, _altitudes, ANGLE_STEP, (mach, altitude, angle) => angle == 20 ? null : LinearPoint(mach, altitude, angle));

            Assert.Null(grid.At(1, 0, 15));
            AssertAreas(Linear(1, 0, 10), grid.At(1, 0, 10));
        }

        [Fact]
        public void TwoThreadsWorkOutTheSamePointWithoutWaitingForEachOther()
        {
            int asked = 0;
            int metInTheSource = 0;
            using var bothWorking = new Barrier(2);
            var grid = new AeroGrid(_machs, _altitudes, ANGLE_STEP, (mach, altitude, angle) =>
            {
                Interlocked.Increment(ref asked);
                if (bothWorking.SignalAndWait(5000))
                    Interlocked.Increment(ref metInTheSource);
                return LinearPoint(mach, altitude, angle);
            });

            AeroAreas? first = null;
            AeroAreas? second = null;
            var one = new Thread(() => first = grid.At(1, 0, 20));
            var other = new Thread(() => second = grid.At(1, 0, 20));
            one.Start();
            other.Start();
            one.Join();
            other.Join();

            Assert.Equal(2, metInTheSource);
            AssertAreas(Linear(1, 0, 20), first);
            AssertAreas(Linear(1, 0, 20), second);

            // the point is kept
            AssertAreas(Linear(1, 0, 20), grid.At(1, 0, 20));
            Assert.Equal(2, asked);
        }

        [Fact]
        public void ManyThreadsReadTheWholeGrid()
        {
            const int THREADS = 8;
            AeroGrid grid = LinearGrid();
            int wrong = 0;

            void ReadAll()
            {
                for (double mach = 0.5; mach <= 5; mach += 0.45)
                for (double altitude = 0; altitude <= 80000; altitude += 7000)
                for (double angle = 0; angle <= 350; angle += 3.5)
                {
                    AeroAreas? areas = grid.At(mach, altitude, angle);
                    double expected = Linear(mach, altitude, angle).PitchMoment;
                    if (areas == null || Math.Abs(areas.Value.PitchMoment - expected) > 1e-9)
                        Interlocked.Increment(ref wrong);
                }
            }

            var threads = new Thread[THREADS];
            for (int i = 0; i < THREADS; i++)
                threads[i] = new Thread(ReadAll);
            foreach (Thread thread in threads)
                thread.Start();
            foreach (Thread thread in threads)
                thread.Join();

            Assert.Equal(0, wrong);
        }

        [Fact]
        public void AKnownPointIsReadWhileAnotherIsWorkedOut()
        {
            using var working = new ManualResetEventSlim();
            using var finish = new ManualResetEventSlim();
            var grid = new AeroGrid(_machs, _altitudes, ANGLE_STEP, (mach, altitude, angle) =>
            {
                if (angle == 20)
                {
                    working.Set();
                    finish.Wait();
                }

                return LinearPoint(mach, altitude, angle);
            });
            grid.At(1, 0, 10);

            var slow = new Thread(() => grid.At(1, 0, 20));
            slow.Start();
            working.Wait();

            AeroAreas? known = null;
            var reader = new Thread(() => known = grid.At(1, 0, 10)) { IsBackground = true };
            reader.Start();
            bool readMeanwhile = reader.Join(5000);
            finish.Set();
            slow.Join();

            Assert.True(readMeanwhile);
            AssertAreas(Linear(1, 0, 10), known);
        }

        [Fact]
        public void RefusesAGridItCannotUse()
        {
            Assert.Throws<ArgumentException>(() => new AeroGrid(new[] { 1.0, 1.0 }, _altitudes, ANGLE_STEP, LinearPoint));
            Assert.Throws<ArgumentException>(() => new AeroGrid(_machs, new[] { 10.0, 5.0 }, ANGLE_STEP, LinearPoint));
            Assert.Throws<ArgumentException>(() => new AeroGrid(_machs, new double[0], ANGLE_STEP, LinearPoint));
            Assert.Throws<ArgumentException>(() => new AeroGrid(_machs, _altitudes, 7, LinearPoint));
            Assert.Throws<ArgumentException>(() => new AeroGrid(_machs, _altitudes, 0, LinearPoint));
        }
    }
}
