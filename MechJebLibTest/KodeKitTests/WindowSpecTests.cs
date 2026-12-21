/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // SpecKinds' table is static: the classes that register a kind run one at a time
    [Collection("SpecKinds")]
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
        public void ANodeMovesBeforeItsSiblingOnlyUnderTheSameParent()
        {
            var spec = new WindowSpec("w");
            SpecNode row = spec.Root.Add(SpecKinds.Row);
            SpecNode close = row.Add(SpecKinds.Button);
            SpecNode help = row.Add(SpecKinds.Button);
            int version = spec.Version;
            help.MoveBefore(close);
            Assert.Equal(new[] { help, close }, row.Children);
            Assert.True(spec.Version > version); // a reorder is a change of the description
            SpecNode other = spec.Root.Add(SpecKinds.Button);
            version = spec.Version;
            other.MoveBefore(close); // another parent: nothing moves
            Assert.Equal(new[] { help, close }, row.Children);
            Assert.Equal(version, spec.Version);
            Assert.Equal(other, spec.Root.Children[1]);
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

        [Fact]
        public void ASectionsChildrenGoInItsBodyAndAHiddenSectionHidesItsBody()
        {
            var spec = new WindowSpec("w");
            SpecNode section = spec.Root.Add(SpecKinds.Section);
            SpecNode body = section.Add(SpecKinds.Panel);
            Assert.Same(section, section.Body);
            section.Body = body;
            Assert.Same(body, section.Body);
            Assert.Same(body, body.Body);
            bool open = true, shown = true;
            body.AddVisible(() => open);
            section.AddVisible(() => shown);
            Assert.True(body.Shown);
            shown = false;
            Assert.False(body.Shown);
            shown = true;
            open = false;
            Assert.False(body.Shown);
            Assert.True(section.Shown);
            section.Body = section;
            Assert.Same(section, section.Body);
        }

        // KodeWindow's factories on parts (KodeWindow.Parts.cs): one per factory that takes "UIObject parent", with the same parameters
        private static readonly Regex Factory = new Regex(@"public\s+(static\s+)?[\w.<>\[\],]+\s+([A-Z]\w*)\s*(<[^>(]*>)?\s*\(\s*(UIObject|IPart)\s+parent\b([^)]*)\)");

        [Fact]
        public void EveryFactoryOnAUIObjectHasItsOverloadOnAPart()
        {
            string kit = Path.Combine(UiFolder(), "KodeKit");
            if (!Directory.Exists(kit)) return; // the sources are not next to this build
            var onObjects = new HashSet<string>();
            var onParts = new HashSet<string>();
            // every file of KodeWindow's (KodeWindow*.cs, and the widgets that add their factory to it in their own file)
            foreach (string file in Directory.GetFiles(kit, "*.cs").Where(f => File.ReadAllText(f).Contains("partial class KodeWindow")))
                foreach (Match m in Factory.Matches(File.ReadAllText(file)))
                {
                    string name = m.Groups[2].Value;
                    if (name == "Record" || name == "RecordIn" || name == "UnrecordIn" || name == "PartIn") continue;
                    // the rest of the parameters, without defaults: the overloads differ by them
                    string rest = Regex.Replace(Regex.Replace(m.Groups[5].Value, @"\s*=\s*[^,]+", ""), @"\s+", " ").Trim();
                    (m.Groups[4].Value == "IPart" ? onParts : onObjects).Add(m.Groups[1].Value + name + "(" + rest + ")");
                }
            Assert.NotEmpty(onObjects);
            string[] missing = onObjects.Where(f => !onParts.Contains(f)).OrderBy(f => f).ToArray();
            Assert.True(missing.Length == 0, "factories with no overload on a part (KodeWindow.Parts.cs): " + string.Join(", ", missing));
        }

        private static string UiFolder([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "MechJeb2.UI"));
    }
}
