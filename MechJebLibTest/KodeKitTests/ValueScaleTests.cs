/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The mapping between a value and a position on a slider's track (<see cref="ValueScale"/>).</summary>
    public class ValueScaleTests
    {
        [Fact]
        public void ALinearScaleRoundTripsAValueThroughItsPosition()
        {
            ValueScale s = ValueScale.Linear(-50, 150);
            foreach (float v in new[] { -50f, -12.5f, 0f, 37f, 149.5f, 150f })
                Assert.Equal(v, s.FromUnit(s.ToUnit(v)), 3);
            Assert.Equal(0.25f, s.ToUnit(0), 6);
        }

        [Fact]
        public void ALogScaleRoundTripsAValueThroughItsPosition()
        {
            ValueScale s = ValueScale.Log(1, 1000000);
            foreach (float v in new[] { 1f, 3f, 250f, 4096f, 999999f, 1000000f })
                Assert.InRange(s.FromUnit(s.ToUnit(v)), v * 0.99999f, v * 1.00001f);
        }

        [Fact]
        public void ALogScaleGivesEveryDecadeTheSameWidth()
        {
            ValueScale s = ValueScale.Log(1, 1000000);
            Assert.Equal(1f / 6, s.ToUnit(10), 5);
            Assert.Equal(0.5f, s.ToUnit(1000), 5);
            Assert.Equal(5f / 6, s.ToUnit(100000), 5);
        }

        [Fact]
        public void TheEndsMapExactlyOnBothScales()
        {
            foreach (ValueScale s in new[] { ValueScale.Linear(0.1f, 7), ValueScale.Log(0.1f, 7) })
            {
                Assert.Equal(0f, s.ToUnit(s.Min));
                Assert.Equal(1f, s.ToUnit(s.Max));
                Assert.Equal(s.Min, s.FromUnit(0));
                Assert.Equal(s.Max, s.FromUnit(1));
            }
        }

        [Fact]
        public void APositionAHairShortOfAnEndMapsExactlyToIt()
        {
            foreach (ValueScale s in new[] { ValueScale.Linear(0.1f, 1e6f), ValueScale.Log(1, 1e6f) })
            {
                Assert.Equal(s.Max, s.FromUnit(0.9999998f));
                Assert.Equal(s.Min, s.FromUnit(2e-7f));
                Assert.NotEqual(s.Max, s.FromUnit(0.99999f));
            }
        }

        [Fact]
        public void ValuesAndPositionsOutsideTheEndsAreClamped()
        {
            ValueScale s = ValueScale.Log(10, 1000);
            Assert.Equal(0f, s.ToUnit(1));
            Assert.Equal(0f, s.ToUnit(-5));
            Assert.Equal(1f, s.ToUnit(1e9f));
            Assert.Equal(10f, s.FromUnit(-0.3f));
            Assert.Equal(1000f, s.FromUnit(4));
        }

        [Fact]
        public void AScaleWithEqualEndsMapsAValueAtOrBelowThemTo0AndOneAboveThemTo1()
        {
            foreach (ValueScale s in new[] { ValueScale.Linear(5, 5), ValueScale.Log(5, 5) })
            {
                Assert.Equal(0f, s.ToUnit(5));
                Assert.Equal(0f, s.ToUnit(4));
                Assert.Equal(1f, s.ToUnit(6));
                Assert.Equal(5f, s.FromUnit(0.5f));
            }
        }

        [Fact]
        public void AScaleWhoseEndsAreGivenTheWrongWayRoundIsPutInOrder()
        {
            ValueScale s = ValueScale.Linear(10, -10);
            Assert.Equal(-10f, s.Min);
            Assert.Equal(10f, s.Max);
        }

        [Fact]
        public void ALogScaleWithALowerEndAtOrBelowZeroThrowsAtConstruction()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ValueScale.Log(0, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => ValueScale.Log(-1, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => ValueScale.Log(10, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ValueScale(ScaleKind.Linear, float.NaN, 1));
        }

        [Fact]
        public void ANaNIsNotMappedToAnEnd()
        {
            Assert.True(float.IsNaN(ValueScale.Linear(0, 1).ToUnit(float.NaN)));
            Assert.True(float.IsNaN(ValueScale.Log(1, 10).FromUnit(float.NaN)));
        }

        [Fact]
        public void ALogGridIsAnEqualRatioApart()
        {
            ValueScale s = ValueScale.Log(1, 1000);
            // a step of a third of the track: 1, 10, 100, 1000
            Assert.Equal(10f, s.Snap(8, 1f / 3), 3);
            Assert.Equal(100f, s.Snap(120, 1f / 3), 2);
            Assert.Equal(1000f, s.Snap(5000, 1f / 3));
        }

        [Fact]
        public void AMovePutsALogValueAnEqualRatioFurther()
        {
            ValueScale s = ValueScale.Log(1, 1000000);
            float a = s.Move(10, 0.1f), b = s.Move(1000, 0.1f);
            Assert.Equal(a / 10, b / 1000, 3);
        }

        [Fact]
        public void MappingAValueAllocatesNothing()
        {
            ValueScale lin = ValueScale.Linear(0, 100), log = ValueScale.Log(1, 1e6f);
            float sink = 0;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 100; i++)
                {
                    sink += lin.FromUnit(lin.ToUnit(i));
                    sink += log.FromUnit(log.ToUnit(i + 1));
                    sink += log.Snap(i + 1, 0.05f) + lin.Move(i, 1);
                }
            });
            Assert.True(sink > 0);
        }
    }
}
