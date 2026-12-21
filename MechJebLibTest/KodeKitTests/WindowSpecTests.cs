/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    public class WindowSpecTests
    {
        static CommitTarget<bool> TargetOf(CommitPath path, string kind)
        {
            bool v = false;
            return path.Target(kind, () => v, x => v = x);
        }

        // a node of the kind carrying everything that kind needs
        static SpecNode Complete(SpecNode parent, string kind)
        {
            SpecNode n = parent.Add(kind);
            SpecNeeds need = SpecKinds.Needs(kind);
            if ((need & SpecNeeds.Model) != 0) n.Model = new object();
            if ((need & SpecNeeds.Target) != 0) n.Target = TargetOf(new CommitPath("w", () => 0), kind);
            if ((need & SpecNeeds.Text) != 0) n.Text = "#key";
            if ((need & SpecNeeds.Part) != 0) n.Part = StyleParts.Button;
            if ((need & SpecNeeds.Value) != 0) n.ReadsValue(() => "1");
            return n;
        }

        public static IEnumerable<object[]> Kinds() => SpecKinds.Named.Concat(new[] { "Switch", "Field", "Stepper" }).Select(k => new object[] { k });

        [Theory]
        [MemberData(nameof(Kinds))]
        public void EachKindsDescriptionIsCompleteWithWhatItNeedsAndNamesEachThingItLacks(string kind)
        {
            var spec = new WindowSpec("w");
            SpecNode full = Complete(spec.Root, kind);
            Assert.Equal(SpecNeeds.None, full.Missing);
            SpecNeeds need = SpecKinds.Needs(kind);
            foreach (SpecNeeds one in new[] { SpecNeeds.Model, SpecNeeds.Target, SpecNeeds.Text, SpecNeeds.Part, SpecNeeds.Value })
            {
                if ((need & one) == 0) continue;
                SpecNode n = Complete(spec.Root, kind);
                if (one == SpecNeeds.Model) n.Model = null;
                if (one == SpecNeeds.Target) n.Target = null;
                if (one == SpecNeeds.Text) n.Text = null;
                if (one == SpecNeeds.Part) n.Part = null;
                if (one == SpecNeeds.Value) n.ReadsValue(null);
                Assert.Equal(one, n.Missing);
            }
        }

        [Fact]
        public void AValueWidgetsKindNeedsItsModelAndTargetAndANamedKindItsOwn()
        {
            Assert.Equal(SpecNeeds.Model | SpecNeeds.Target, SpecKinds.Needs("Switch"));
            Assert.Equal(SpecNeeds.Model | SpecNeeds.Text | SpecNeeds.Part, SpecKinds.Needs(SpecKinds.Section));
            Assert.Equal(SpecNeeds.Value, SpecKinds.Needs(SpecKinds.Readout));
            Assert.Equal(SpecNeeds.None, SpecKinds.Needs(SpecKinds.Row));
            Assert.False(SpecKinds.IsNamed("Switch"));
        }

        [Fact]
        public void AModsKindIsRegisteredOnceAndANamedKindKeepsItsNeeds()
        {
            SpecKinds.Register("spec-test-dial", SpecNeeds.Model | SpecNeeds.Value);
            SpecKinds.Register("spec-test-dial", SpecNeeds.None);
            SpecKinds.Register(SpecKinds.Row, SpecNeeds.Model);
            Assert.Equal(SpecNeeds.Model | SpecNeeds.Value, SpecKinds.Needs("spec-test-dial"));
            Assert.Equal(SpecNeeds.None, SpecKinds.Needs(SpecKinds.Row));
            Assert.Throws<System.ArgumentException>(() => SpecKinds.Register("", SpecNeeds.None));
        }

        [Fact]
        public void TheTreeKeepsItsNodesInOrderWithTheirPathsAndFindsAModelOrATarget()
        {
            var spec = new WindowSpec("#title");
            var path = new CommitPath("w", () => 0);
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            SpecNode label = row.Add(SpecKinds.Label);
            label.Text = "#label";
            CommitTarget<bool> t = TargetOf(path, "Switch");
            var model = new object();
            SpecNode sw = row.Add("Switch");
            sw.Model = model;
            sw.Target = t;
            SpecNode second = spec.Root.Add(SpecKinds.Row);

            Assert.Equal("#title", spec.Root.Text);
            Assert.Equal(new[] { SpecKinds.Window, SpecKinds.Row, SpecKinds.Label, "Switch", SpecKinds.Row }, spec.All.Select(n => n.Kind).ToArray());
            Assert.Equal("", spec.Root.Path);
            Assert.Equal("0/1", sw.Path);
            Assert.Equal("1", second.Path);
            Assert.Same(row, sw.Parent);
            Assert.Same(sw, spec.Find(model));
            Assert.Same(sw, spec.FindTarget(t));
            Assert.Null(spec.Find(new object()));
            Assert.Same(sw, ((IPart)sw).Node);
        }

        [Fact]
        public void ANodeIsShownWhileItsAndEveryParentsConditionsHoldAndARemovedOneNever()
        {
            var spec = new WindowSpec("w");
            bool outer = true, inner = true, other = true;
            SpecNode section = spec.Root.Add(SpecKinds.Section);
            section.AddVisible(() => outer);
            SpecNode row = section.Add(SpecKinds.Row);
            row.AddVisible(() => inner);
            row.AddVisible(() => other);
            SpecNode label = row.Add(SpecKinds.Label);

            Assert.True(label.Shown);
            Assert.False(label.HasVisibility);
            Assert.True(row.HasVisibility);
            other = false;
            Assert.False(row.VisibleNow);
            Assert.False(label.Shown);
            other = true;
            outer = false;
            Assert.True(row.VisibleNow);
            Assert.False(label.Shown);
            outer = true;
            Assert.True(label.Shown);

            int version = spec.Version;
            row.Remove();
            Assert.True(label.Removed);
            Assert.False(label.Shown);
            Assert.Empty(section.Children);
            Assert.NotEqual(version, spec.Version);
            row.Remove();
        }

        [Fact]
        public void ReadingWhetherANodeIsShownAllocatesNothing()
        {
            var spec = new WindowSpec("w");
            bool on = true;
            SpecNode section = spec.Root.Add(SpecKinds.Section);
            section.AddVisible(() => on);
            SpecNode label = section.Add(SpecKinds.Label).Add(SpecKinds.Readout);
            label.ReadsValue(() => "x");
            bool shown = false;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 100; i++) shown ^= label.Shown;
            });
        }
    }
}
