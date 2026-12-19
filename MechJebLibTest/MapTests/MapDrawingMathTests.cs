/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MuMech;
using Xunit;

namespace MechJebLibTest.MapTests
{
    /// <summary>The map drawings' revision and the turn of a surface line since it was built.</summary>
    public class MapDrawingMathTests
    {
        [Fact]
        public void Combine_ChangesWhenTheFirstInputChanges()
        {
            Assert.NotEqual(MapDrawingMath.Combine(3, 7), MapDrawingMath.Combine(4, 7));
        }

        [Fact]
        public void Combine_ChangesWhenTheSecondInputChanges()
        {
            Assert.NotEqual(MapDrawingMath.Combine(3, 7), MapDrawingMath.Combine(3, 8));
        }

        [Fact]
        public void Combine_IsOrderSensitive()
        {
            Assert.NotEqual(MapDrawingMath.Combine(1, 2), MapDrawingMath.Combine(2, 1));
        }

        [Fact]
        public void Combine_ChangesWhenASourceIsAddedThatHasRevisionZero()
        {
            // a source added with revision 0 still changes the total
            Assert.NotEqual(MapDrawingMath.Combine(5, 0), MapDrawingMath.Combine(MapDrawingMath.Combine(5, 0), 0));
        }

        [Fact]
        public void SurfaceTurn_QuarterOfKerbinsDayIs90Degrees()
        {
            Assert.Equal(90, MapDrawingMath.SurfaceTurn(21549.425, 0, 21549.425 / 4), 9);
        }

        [Fact]
        public void SurfaceTurn_IsZeroForABodyThatDoesNotRotate()
        {
            Assert.Equal(0, MapDrawingMath.SurfaceTurn(0, 0, 1000));
        }
    }
}
