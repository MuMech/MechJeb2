/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MuMech.UI;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // the order the title bar's place button moves a window in
    public class WindowPlaceTests
    {
        [Theory]
        // SideView and a page: 1, 2, web, 1
        [InlineData(1, true, true, 2)]
        [InlineData(2, true, true, WindowPlace.Web)]
        [InlineData(WindowPlace.Web, true, true, 1)]
        // a page only
        [InlineData(1, false, true, WindowPlace.Web)]
        [InlineData(WindowPlace.Web, false, true, 1)]
        // SideView only
        [InlineData(1, true, false, 2)]
        [InlineData(2, true, false, 1)]
        // the window's own place went away, or nothing but KSP's screen is there
        [InlineData(2, false, true, WindowPlace.Web)]
        [InlineData(2, false, false, 1)]
        [InlineData(WindowPlace.Web, true, false, 1)]
        [InlineData(1, false, false, 1)]
        public void NextIsThePlaceAfterThatIsThere(int place, bool second, bool web, int next) =>
            Assert.Equal(next, WindowPlace.Next(place, second, web));

        [Fact]
        public void TheButtonShowsAScreensNumberOrW()
        {
            Assert.Equal("1", WindowPlace.Text(1));
            Assert.Equal("2", WindowPlace.Text(2));
            Assert.Equal("W", WindowPlace.Text(WindowPlace.Web));
        }
    }
}
