/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The theme stamp's tint count (UiAgent.ThemeStamp): a value counts once it has settled, a drag once at its end.</summary>
    public class SteadyChangesTests
    {
        private readonly object _theme = new object();

        [Fact]
        public void AValueThatNeverChangesCountsNothing()
        {
            var s = new SteadyChanges<float>(0.5);
            for (int i = 0; i < 10; i++) Assert.Equal(0, s.Observe(_theme, 0.85f, i * 0.5));
        }

        [Fact]
        public void AChangeCountsOnceItHasSettled()
        {
            var s = new SteadyChanges<float>(0.5);
            s.Observe(_theme, 0.85f, 0);
            Assert.Equal(0, s.Observe(_theme, 0.5f, 1.0));
            Assert.Equal(0, s.Observe(_theme, 0.5f, 1.3));
            Assert.Equal(1, s.Observe(_theme, 0.5f, 1.5));
            Assert.Equal(1, s.Observe(_theme, 0.5f, 5));
        }

        [Fact]
        public void ADragSeenAtEachPollCountsOnceAtItsEnd()
        {
            var s = new SteadyChanges<float>(0.5);
            s.Observe(_theme, 0.85f, 0);
            // a poll every 0.5 s, each seeing another value
            float v = 0.85f;
            for (int i = 1; i <= 8; i++)
            {
                v -= 0.05f;
                Assert.Equal(0, s.Observe(_theme, v, i * 0.5));
            }
            // the drag ended at 4 s: the next poll, half a second on, counts it once
            Assert.Equal(1, s.Observe(_theme, v, 4.5));
            Assert.Equal(1, s.Observe(_theme, v, 5.0));
        }

        [Fact]
        public void AValueBackToTheOneCountedCountsNothing()
        {
            var s = new SteadyChanges<float>(0.5);
            s.Observe(_theme, 0.85f, 0);
            s.Observe(_theme, 0.6f, 0.5);
            s.Observe(_theme, 0.85f, 1.0);
            Assert.Equal(0, s.Observe(_theme, 0.85f, 3));
        }

        [Fact]
        public void ANewOwnerStartsFromItsValueUncounted()
        {
            var s = new SteadyChanges<float>(0.5);
            s.Observe(_theme, 0.85f, 0);
            s.Observe(_theme, 0.5f, 1);
            Assert.Equal(1, s.Observe(_theme, 0.5f, 2));
            // another theme, with a tint of its own: nothing counted for it, then its own changes count
            var other = new object();
            Assert.Equal(1, s.Observe(other, 0.3f, 3));
            Assert.Equal(1, s.Observe(other, 0.3f, 10));
            Assert.Equal(1, s.Observe(other, 0.4f, 10.5));
            Assert.Equal(2, s.Observe(other, 0.4f, 11));
        }
    }
}
