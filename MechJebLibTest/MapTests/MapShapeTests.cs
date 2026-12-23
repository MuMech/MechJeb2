/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MuMech;
using Xunit;

namespace MechJebLibTest.MapTests
{
    /// <summary>The Map window's scene signature: what decides that its lines are built again.</summary>
    public class MapShapeTests
    {
        private static MapShape Of(params double[] values)
        {
            var s = new MapShape(2);
            foreach (double v in values) s.Add(v);
            return s;
        }

        [Fact]
        public void Same_IgnoresRoundingChanges()
        {
            // a patch's elements recomputed by the solver differ in their last digits
            Assert.True(Of(700000, 0.1, 3600.5).Same(Of(700000 * (1 + 1e-9), 0.1 + 1e-12, 3600.5)));
        }

        [Fact]
        public void Same_DetectsANewPatch()
        {
            Assert.False(Of(700000, 0.1).Same(Of(700000, 0.1, 12000000, 0.6)));
        }

        [Fact]
        public void Same_DetectsAChangedOrbit()
        {
            // a burn: the semi-major axis 0.1 % larger
            Assert.False(Of(700000, 0.1).Same(Of(700700, 0.1)));
        }

        [Fact]
        public void Same_SmallValuesUseAnAbsoluteTolerance()
        {
            // an eccentricity of 0 and one of 1e-9 are the same circle
            Assert.True(Of(0.0).Same(Of(1e-9)));
            Assert.False(Of(0.0).Same(Of(1e-3)));
        }

        [Fact]
        public void Add_WithAnAbsoluteTolerance()
        {
            // a time late in a career: 0.4 s is the same, 0.6 s is not, whatever the size of the value
            var a = new MapShape(1);
            a.Add(3e8, 0.5);
            var b = new MapShape(1);
            b.Add(3e8 + 0.4, 0.5);
            var c = new MapShape(1);
            c.Add(3e8 + 0.6, 0.5);
            Assert.True(a.Same(b));
            Assert.False(a.Same(c));
            // a unit vector's component: a 5e-5 swing is the same at 1e-4
            var d = new MapShape(1);
            d.Add(0.3, 1e-4);
            var e = new MapShape(1);
            e.Add(0.30005, 1e-4);
            Assert.True(d.Same(e));
        }

        [Fact]
        public void CopyFrom_KeepsTheTolerances()
        {
            var a = new MapShape(1);
            a.Add(100, 10);
            var b = new MapShape(1);
            b.CopyFrom(a);
            var c = new MapShape(1);
            c.Add(105, 10);
            Assert.True(b.Same(c));
        }

        [Fact]
        public void FirstDifference_NamesTheChangedValue()
        {
            Assert.Equal(-1, Of(1, 2, 3).FirstDifference(Of(1, 2, 3)));
            Assert.Equal(1, Of(1, 2, 3).FirstDifference(Of(1, 5, 3)));
            Assert.Equal(2, Of(1, 2).FirstDifference(Of(1, 2, 3)));
        }

        [Fact]
        public void CopyFrom_MakesTheSame()
        {
            MapShape a = Of(1, 2, 3, 4, 5);
            var b = new MapShape(1);
            b.CopyFrom(a);
            Assert.Equal(5, b.Count);
            Assert.True(b.Same(a));
            a.Clear();
            Assert.False(b.Same(a));
        }

        [Fact]
        public void Add_GrowsPastItsCapacity()
        {
            var s = new MapShape(1);
            for (int i = 0; i < 100; i++) s.Add(i);
            Assert.Equal(100, s.Count);
            Assert.Equal(99, s[99]);
        }
    }
}
