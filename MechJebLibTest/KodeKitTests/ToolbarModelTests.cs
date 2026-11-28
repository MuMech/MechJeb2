/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The action bar's parts (<see cref="ToolbarModel"/>): what its buttons say, whether they are enabled and shown.</summary>
    public class ToolbarModelTests
    {
        private sealed class Target
        {
            public string Text = "Create";
            public bool Enabled = true, Shown = true;
            public int Clicks;
        }

        private static ToolbarModel Bar(Target remove, Target create, Target primary)
        {
            var m = new ToolbarModel { Label = "Planner" };
            m.Add(ToolbarEmphasis.Danger, () => remove.Text, () => remove.Enabled, () => remove.Shown, () => remove.Clicks++);
            m.Add(ToolbarEmphasis.Normal, () => create.Text, () => create.Enabled, () => create.Shown, () => create.Clicks++);
            m.Add(ToolbarEmphasis.Primary, () => primary.Text, () => primary.Enabled, () => primary.Shown, () => primary.Clicks++);
            return m;
        }

        private static List<PartDescription> Parts(ToolbarModel m)
        {
            var l = new List<PartDescription>();
            m.Describe(l);
            return l;
        }

        [Fact]
        public void TheBarIsAGroupAndEachActionAButtonNamedByItsEmphasisInTheOrderAdded()
        {
            var a = new Target { Text = "Remove" };
            var b = new Target { Text = "Create+Exec" };
            var c = new Target { Text = "Create" };
            ToolbarModel m = Bar(a, b, c);
            m.Add(ToolbarEmphasis.Normal, () => "Other", null, null, () => { });
            Assert.Equal(new[] { "toolbar", "danger.0", "normal.0", "normal.1", "primary.0" }, Parts(m).Select(p => p.Name).ToArray());
            Assert.Equal(PartRole.Group, Parts(m)[0].Role);
            Assert.Equal("Planner", Parts(m)[0].Label);
            Assert.All(Parts(m).Skip(1), p => Assert.Equal(PartRole.Button, p.Role));
            Assert.Equal(new[] { "Remove", "Create+Exec", "Other", "Create" }, Parts(m).Skip(1).Select(p => p.Label).ToArray());
        }

        [Fact]
        public void AButtonWhoseControlIsNotEnabledIsDisabled()
        {
            var a = new Target { Enabled = false };
            ToolbarModel m = Bar(a, new Target(), new Target());
            Assert.Equal(PartFlags.Disabled, Parts(m)[1].Flags);
            a.Enabled = true;
            Assert.Equal(PartFlags.None, Parts(m)[1].Flags);
            Assert.True(PartProps.Enabled(m));
        }

        [Fact]
        public void AHiddenButtonIsNotAPartAndTheNextOfItsEmphasisTakesItsPlace()
        {
            var first = new Target { Text = "A", Shown = false };
            var m = new ToolbarModel();
            m.Add(ToolbarEmphasis.Normal, () => first.Text, null, () => first.Shown, () => first.Clicks++);
            m.Add(ToolbarEmphasis.Normal, () => "B", null, null, () => { });
            Assert.Equal(1, m.ItemCount(2));
            Assert.Equal("B", m.LabelOf(2, 0));
            first.Shown = true;
            Assert.Equal(2, m.ItemCount(2));
            Assert.Equal("A", m.LabelOf(2, 0));
        }

        [Fact]
        public void ALabelThatChangesIsReadAsItIsNow()
        {
            var c = new Target { Text = "Create node" };
            ToolbarModel m = Bar(new Target(), c, new Target());
            c.Text = "Replace last";
            Assert.Equal("Replace last", m.LabelOf(2, 0));
        }

        [Fact]
        public void APressClicksAnEnabledShownButtonOnly()
        {
            var a = new Target { Enabled = false };
            var b = new Target { Shown = false };
            var c = new Target();
            ToolbarModel m = Bar(a, b, c);
            Assert.False(m.Press(1, 0, ChangeSource.Agent));
            Assert.False(m.Press(2, 0, ChangeSource.Agent));
            Assert.False(m.Press(0, 0, ChangeSource.Agent));
            Assert.False(m.Press(3, 1, ChangeSource.Agent));
            Assert.True(m.Press(3, 0, ChangeSource.Agent));
            Assert.Equal(new[] { 0, 0, 1 }, new[] { a.Clicks, b.Clicks, c.Clicks });
        }

        [Fact]
        public void TheBarTakesNoKeyAndHasNoHoverBehaviour()
        {
            ToolbarModel m = Bar(new Target(), new Target(), new Target());
            Assert.False(m.Key(1, 0, PartKey.Right, ChangeSource.Keyboard));
            Assert.False(m.Key(0, 0, PartKey.Enter, ChangeSource.Keyboard));
            Assert.False(m.Hover(3, 0, true, ChangeSource.Pointer));
            Assert.All(Parts(m), p => Assert.False(p.Focusable));
            Assert.All(Parts(m), p => Assert.Empty(p.Keys));
        }

        [Fact]
        public void ThePartsVersionMovesWhenAButtonIsEnabledShownRelabelledOrAdded()
        {
            var a = new Target();
            var b = new Target();
            ToolbarModel m = Bar(a, b, new Target());
            int moved = 0;
            m.PartsChanged += () => moved++;
            Assert.False(m.Sync());
            Assert.False(m.Sync());
            Assert.Equal(0, moved);
            a.Enabled = false;
            Assert.True(m.Sync());
            Assert.Equal(1, moved);
            b.Shown = false;
            Assert.True(m.Sync());
            b.Text = "Other";
            Assert.True(m.Sync());
            m.Add(ToolbarEmphasis.Normal, () => "New", null, null, () => { });
            Assert.True(m.Sync());
            Assert.False(m.Sync());
            Assert.Equal(4, moved);
        }

        [Fact]
        public void ReadingThePartsVersionReadsNoButtonAndRaisesNothing()
        {
            var a = new Target();
            ToolbarModel m = Bar(a, new Target(), new Target());
            m.Sync();
            int moved = 0;
            m.PartsChanged += () => moved++;
            int v = m.PartsVersion;
            a.Enabled = false;
            Assert.Equal(v, m.PartsVersion);
            Assert.Equal(0, moved);
            Assert.True(m.Sync());
            Assert.NotEqual(v, m.PartsVersion);
            Assert.Equal(1, moved);
        }

        [Fact]
        public void APressThatChangesAButtonRaisesPartsChanged()
        {
            var a = new Target();
            int moved = 0;
            var m = new ToolbarModel();
            m.Add(ToolbarEmphasis.Primary, () => a.Text, () => a.Enabled, null, () => a.Enabled = false);
            m.Sync();
            m.PartsChanged += () => moved++;
            Assert.True(m.Press(3, 0, ChangeSource.Pointer));
            Assert.Equal(1, moved);
        }

        [Fact]
        public void APressRunsTheClickUnderItsSource()
        {
            ChangeSource seen = ChangeSource.Program;
            var m = new ToolbarModel();
            m.Add(ToolbarEmphasis.Normal, () => "Go", null, null, () => seen = CommitPath.Resolve(ChangeSource.Pointer));
            Assert.True(m.Press(2, 0, ChangeSource.Agent));
            Assert.Equal(ChangeSource.Agent, seen);
            Assert.Equal(0, CommitPath.OpenScopes);
        }

        [Fact]
        public void ABarWithNoActionsIsJustItsGroup()
        {
            Assert.Equal(new[] { "toolbar" }, Parts(new ToolbarModel()).Select(p => p.Name).ToArray());
        }
    }
}
