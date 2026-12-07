/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>Which display a raw pointer position is on, from Unity's RelativeMouseAt answer (uGUI's MultipleDisplayUtilities rule).</summary>
    public class DisplayPointTests
    {
        [Fact]
        public void AnAnswerOnAnotherDisplayGivesThatDisplaysOwnPoint()
        {
            // Spike 227's PC: display 1's (500, 300) is the raw (-1660, -568)
            int d = DisplayPoint.Resolve(-1660, -568, 500, 300, 1, out float x, out float y);
            Assert.Equal(1, d);
            Assert.Equal(500f, x);
            Assert.Equal(300f, y);
        }

        [Fact]
        public void AnAnswerOnTheFirstDisplayKeepsTheRawPoint()
        {
            int d = DisplayPoint.Resolve(800, 400, 790, 395, 0, out float x, out float y);
            Assert.Equal(0, d);
            Assert.Equal(800f, x);
            Assert.Equal(400f, y);
        }

        [Fact]
        public void NoAnswerKeepsTheRawPointOnTheFirstDisplay()
        {
            int d = DisplayPoint.Resolve(-1660, -568, 0, 0, 0, out float x, out float y);
            Assert.Equal(0, d);
            Assert.Equal(-1660f, x);
            Assert.Equal(-568f, y);
        }

        [Fact]
        public void TheCornerOfAnotherDisplayIsOnIt()
        {
            // (0, 0) on display 2 is an answer, not "no answer"
            int d = DisplayPoint.Resolve(-2160, -868, 0, 0, 2, out float x, out float y);
            Assert.Equal(2, d);
            Assert.Equal(0f, x);
            Assert.Equal(0f, y);
        }
    }
}
