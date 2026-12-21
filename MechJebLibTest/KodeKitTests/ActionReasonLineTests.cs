/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>
    /// A Shortcuts row's "can't run now" line (ActionReasonLine): read by its label and by its visible condition, so a hidden line,
    /// whose label is never synced, still shows once the action can't run.
    /// </summary>
    public class ActionReasonLineTests
    {
        private float now;
        private bool  can = true;
        private int   fallbacks, formats;

        private ActionReasonLine Line(string reason) =>
            new ActionReasonLine(new UiAction("cmd:x", UiActionKind.Command, () => "X", () => { }).When(() => can, () => reason),
                () => now, () => { fallbacks++; return "Can't run now."; }, r => { formats++; return "Not now: " + r; });

        [Fact]
        public void TheConditionAloneShowsTheLineWhenTheActionCantRun()
        {
            ActionReasonLine line = Line("no target");
            Assert.False(line.Shown);
            can = false;
            now = 1;
            // only the condition is read, never the text (a hidden line's label isn't synced)
            Assert.True(line.Shown);
            Assert.Equal("Not now: no target", line.Text);
            can = true;
            now = 2;
            Assert.False(line.Shown);
            Assert.Equal("", line.Text);
        }

        [Fact]
        public void TheActionIsReadTwiceASecondAndTheLineFormattedOnlyWhenItsReasonChanges()
        {
            ActionReasonLine line = Line("no target");
            can = false;
            Assert.Equal("Not now: no target", line.Text);
            can = true;
            now = ActionReasonLine.Interval / 2;
            Assert.Equal("Not now: no target", line.Text); // not read again yet
            can = false;
            now = ActionReasonLine.Interval;
            Assert.Equal("Not now: no target", line.Text);
            now = 3 * ActionReasonLine.Interval;
            Assert.True(line.Shown);
            Assert.Equal(1, formats);
        }

        [Fact]
        public void AnActionWithNoReasonGetsTheWholeFallbackLineMadeOnce()
        {
            ActionReasonLine line = Line(null);
            can = false;
            Assert.Equal("Can't run now.", line.Text);
            for (int i = 1; i < 5; i++)
            {
                now = i;
                can = i % 2 == 0;
                _ = line.Text;
            }
            Assert.Equal(1, fallbacks);
            Assert.Equal(0, formats);
        }

        [Fact]
        public void AnEmptyReasonIsNoReason()
        {
            ActionReasonLine line = Line("");
            can = false;
            Assert.True(line.Shown);
            Assert.Equal("Can't run now.", line.Text);
            Assert.Equal(0, formats);
        }
    }
}
