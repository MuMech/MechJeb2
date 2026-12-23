/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    // The per-kind registry both renderers use (the uGUI one's SpecRenderers, the headless one's SpecRecorders), and the kind lists: what
    // KodeKit's uGUI renderer draws (SpecKinds.Drawn) and what it leaves to its factory (SpecKinds.NotDrawn). The uGUI registry itself
    // is checked against SpecKinds.Drawn in game (Spike 275).
    [Collection("SpecKinds")]
    public class SpecRegistryTests
    {
        static SpecRegistry<Func<string>> Registry()
        {
            var r = new SpecRegistry<Func<string>>();
            foreach (string kind in SpecKinds.Drawn) r.Own(kind, () => "kodekit " + kind);
            return r;
        }

        [Fact]
        public void ItListsEveryKindItDrawsWithWhatItsNodesMustCarry()
        {
            SpecRegistry<Func<string>> r = Registry();
            Assert.Equal(SpecKinds.Drawn.OrderBy(k => k, StringComparer.Ordinal), r.Kinds.OrderBy(k => k, StringComparer.Ordinal));
            Assert.Equal(SpecKinds.Drawn.Count, SpecKinds.Drawn.Distinct().Count());
            foreach (string kind in SpecKinds.Drawn)
            {
                Assert.True(r.Has(kind) && r.IsOwn(kind) && !r.IsReplaced(kind), kind);
                Assert.Equal("kodekit " + kind, r.Of(kind)());
            }
            // a named kind's needs are its own; a value widget's are its model and its target
            Assert.Equal(SpecNeeds.Model | SpecNeeds.Text | SpecNeeds.Part, SpecKinds.Needs(SpecKinds.Section));
            Assert.Equal(SpecNeeds.Model, SpecKinds.Needs(SpecKinds.Pips));
            Assert.Equal(SpecNeeds.Text, SpecKinds.Needs(SpecKinds.Badge));
            foreach (string kind in new[] { "Switch3", "Segmented", "SelectionGrid", "ArrowSelector", "Chip", "ToggleGroup", "Slider", "Stepper" })
            {
                Assert.False(SpecKinds.IsNamed(kind), kind);
                Assert.Equal(SpecNeeds.Model | SpecNeeds.Target, SpecKinds.Needs(kind));
            }
        }

        [Fact]
        public void EveryNamedKindIsDrawnOrSaysWhyNot()
        {
            Assert.Empty(SpecKinds.Drawn.Where(SpecKinds.NotDrawn.ContainsKey));
            // the containers with a handle or a view of their own are drawn from their node as the plain ones are
            foreach (string kind in new[] { SpecKinds.Meter, SpecKinds.Bar, SpecKinds.Columns, SpecKinds.Scroll, SpecKinds.Split, "Form" })
                Assert.Contains(kind, SpecKinds.Drawn);
            // a widget whose class or view the factory hands out is drawn from its node too
            foreach (string kind in new[] { "ComboBox", "InlineEdit", "TimeField", "RangeSlider", "ColorPicker" }) Assert.Contains(kind, SpecKinds.Drawn);
            // a table is drawn from its model's node, a virtual list and a tree from their list's
            Assert.Contains(SpecKinds.Table, SpecKinds.Drawn);
            Assert.Contains(SpecKinds.List, SpecKinds.Drawn);
            // a graph, a timeline, a node canvas and a 3D figure are drawn from their canvas's node
            Assert.Contains(SpecKinds.Canvas, SpecKinds.Drawn);
            // a master-detail's list is drawn from its choice's node; what is left is the root and the widgets of their own
            Assert.Contains("MasterDetail", SpecKinds.Drawn);
            Assert.Equal(new[] { SpecKinds.Custom, SpecKinds.Window }, SpecKinds.NotDrawn.Keys.OrderBy(k => k));
            Assert.Equal(new[] { "LineGraph", "LiveLabel", "OrbitInput" }, SpecKinds.NotRouted.Keys.OrderBy(k => k));
            foreach (string kind in SpecKinds.Named.Where(SpecKinds.IsBuiltIn))
                Assert.True(SpecKinds.Drawn.Contains(kind) || SpecKinds.NotDrawn.ContainsKey(kind), kind + " is neither drawn nor said why not");
            foreach (KeyValuePair<string, string> e in SpecKinds.NotDrawn) Assert.False(string.IsNullOrWhiteSpace(e.Value), e.Key);
        }

        [Fact]
        public void AReplacedKindsFunctionIsTheOneAskedUntilItIsRestored()
        {
            SpecRegistry<Func<string>> r = Registry();
            Func<string> mine = () => "mod badge";
            Assert.False(r.AnyReplaced);
            r.Replace(SpecKinds.Badge, mine);
            Assert.True(r.AnyReplaced);
            Assert.True(r.IsReplaced(SpecKinds.Badge));
            Assert.False(r.IsReplaced(SpecKinds.Label));
            Assert.Same(mine, r.Of(SpecKinds.Badge));
            Assert.Equal("kodekit badge", r.Default(SpecKinds.Badge)());
            Assert.True(r.IsOwn(SpecKinds.Badge));
            // replaced again: the last one is asked, and one Restore puts KodeKit's back
            Func<string> other = () => "other badge";
            r.Replace(SpecKinds.Badge, other);
            Assert.Same(other, r.Of(SpecKinds.Badge));
            r.Restore(SpecKinds.Badge);
            Assert.False(r.IsReplaced(SpecKinds.Badge));
            Assert.False(r.AnyReplaced);
            Assert.Equal("kodekit badge", r.Of(SpecKinds.Badge)());
            r.Restore(SpecKinds.Badge); // nothing to restore
            Assert.False(r.AnyReplaced);
            // a mod's kind is unregistered, KodeKit's stays
            r.Unregister(SpecKinds.Badge);
            Assert.True(r.Has(SpecKinds.Badge));
        }

        [Fact]
        public void ReplacingAKindWithKodeKitsOwnFunctionRestoresIt()
        {
            SpecRegistry<Func<string>> r = Registry();
            // not replaced: KodeKit's own given back changes nothing, and no factory is sent to a lookup for good
            r.Replace(SpecKinds.Badge, r.Default(SpecKinds.Badge));
            Assert.False(r.IsReplaced(SpecKinds.Badge));
            Assert.False(r.AnyReplaced);
            // replaced, then KodeKit's own given back: restored, the count back to none
            r.Replace(SpecKinds.Badge, () => "mod badge");
            r.Replace(SpecKinds.Label, () => "mod label");
            r.Replace(SpecKinds.Badge, r.Default(SpecKinds.Badge));
            Assert.False(r.IsReplaced(SpecKinds.Badge));
            Assert.True(r.AnyReplaced);
            Assert.Equal("kodekit badge", r.Of(SpecKinds.Badge)());
            r.Replace(SpecKinds.Label, r.Default(SpecKinds.Label));
            Assert.False(r.AnyReplaced);
            // replaced again after: counted once
            r.Replace(SpecKinds.Badge, () => "again");
            Assert.True(r.IsReplaced(SpecKinds.Badge));
            r.Restore(SpecKinds.Badge);
            Assert.False(r.AnyReplaced);
        }

        [Fact]
        public void ANodeMovesIntoAnotherOfItsWindowWithWhatItHolds()
        {
            // what Draw does with KodeKit's container inside a replacement's own object: it becomes the drawn node's body
            var spec = new WindowSpec("spike");
            SpecNode drawn = spec.Root.Add(SpecKinds.Row);
            SpecNode wrap = spec.Root.Add(SpecKinds.Row);
            SpecNode inner = wrap.Add(SpecKinds.Row);
            SpecNode cell = inner.Add(SpecKinds.Label);
            inner.MoveInto(drawn);
            Assert.Same(drawn, inner.Parent);
            Assert.Equal(new[] { inner }, drawn.Children);
            Assert.Empty(wrap.Children);
            Assert.Same(inner, cell.Parent);
            wrap.Remove();
            Assert.False(inner.Removed);
            // not into itself or a node inside it, nor into another window
            drawn.MoveInto(cell);
            Assert.Same(spec.Root, drawn.Parent);
            drawn.MoveInto(new WindowSpec("other").Root);
            Assert.Same(spec.Root, drawn.Parent);
        }

        [Fact]
        public void OnlyKodeKitsKindsWithAFunctionAreReplacedAndOnlyAModsKindsRegistered()
        {
            SpecRegistry<Func<string>> r = Registry();
            Assert.Throws<ArgumentException>(() => r.Replace("spike.nothing", () => ""));
            Assert.Throws<ArgumentException>(() => r.Replace(SpecKinds.Window, () => "")); // named, but drawn by no function
            Assert.Throws<ArgumentNullException>(() => r.Replace(SpecKinds.Label, null));
            Assert.Throws<ArgumentException>(() => r.Register(SpecKinds.Label, SpecNeeds.Text, () => ""));
            Assert.Throws<ArgumentException>(() => r.Register(SpecKinds.Window, SpecNeeds.Text, () => ""));
            Assert.Throws<ArgumentException>(() => r.Register("Slider", SpecNeeds.Model, () => ""));
            const string kind = "test.registry.dial";
            r.Register(kind, SpecNeeds.Model | SpecNeeds.Text, () => "dial");
            Assert.True(r.Has(kind));
            Assert.False(r.IsOwn(kind));
            Assert.Equal(SpecNeeds.Model | SpecNeeds.Text, SpecKinds.Needs(kind));
            Assert.Throws<ArgumentException>(() => r.Replace(kind, () => "")); // a mod's kind is registered again, not replaced
            r.Register(kind, SpecNeeds.Model | SpecNeeds.Text, () => "dial 2");
            Assert.Equal("dial 2", r.Of(kind)());
            r.Unregister(kind);
            Assert.False(r.Has(kind));
            Assert.Null(r.Of(kind));
            Assert.Null(r.Default(kind));
        }

        [Fact]
        public void TheKindsTheHeadlessRecordersMakeAreTheUGuiRenderersToo()
        {
            // the recorders Draw uses in a headless window are a part of the kinds the uGUI renderer draws
            string[] recorded = SpecRecorders.Kinds.Where(k => SpecKinds.IsBuiltIn(k) || k == "Switch" || k == "CheckBox" || k == "Field").ToArray();
            Assert.Equal(12, recorded.Length);
            foreach (string kind in recorded)
                Assert.True(SpecKinds.Drawn.Contains(kind), kind + " has a headless recorder but no uGUI renderer");
            // and every kind a factory's headless form records is drawn by the uGUI renderer, or says why not
            var path = new CommitPath("Test window");
            var spec = new WindowSpec("Test window", path);
            SpecNode root = spec.Root;
            bool on = false;
            int i = 0;
            float f = 0;
            string s = "1";
            foreach (string c in new[] { SpecKinds.Row, SpecKinds.Column, SpecKinds.Panel, SpecKinds.Box, SpecKinds.Grid, SpecKinds.Flow, SpecKinds.Columns, SpecKinds.Space, SpecKinds.Rule })
                SpecRecorders.Container(root, c);
            SpecRecorders.Label(root, "#L");
            SpecRecorders.Label(root, "#P", SpecKinds.Paragraph);
            SpecRecorders.Header(root, "#H", true);
            SpecRecorders.Readout(root, "00", () => s);
            SpecRecorders.Chars(root, "00", new CharBuffer());
            SpecRecorders.Badge(root, "#B");
            SpecRecorders.Button(root, "#Go", () => { }, StyleParts.Button, out _);
            foreach (string k in new[] { "Switch", "CheckBox", "Chip" }) SpecRecorders.Toggle(root, k, "#T", () => on, x => on = x, null);
            foreach (string k in new[] { "Segmented", "Switch3", "SelectionGrid" })
                SpecRecorders.Choice(root, k, new[] { "#A", "#B" }, () => i, x => i = x, "#C", PartRole.Radio, StyleParts.Segment, out _);
            SpecRecorders.Stepper(root, () => s, x => s = x, d => { }, () => 1, null, "#S", out _);
            SpecRecorders.Field(root, () => s, x => s = x, null, "#F", null);
            SpecRecorders.Slider(root, () => f, x => f = x, 0, 1, "#R", ScaleKind.Linear, out _);
            SpecRecorders.Combo(root, () => i, x => i = x, () => new[] { "one" }, "#K", out _);
            SpecRecorders.Fold(root, SpecKinds.Section, "#Sec", new Disclosure<string>(), "w/#Sec", true, out _);
            SpecRecorders.Fold(root, SpecKinds.Group, "#Grp", new Disclosure<string>(), "w/#Grp", true, out _);
            SpecRecorders.Meter(root, "#M", new GaugeModel(() => 0.5));
            SpecRecorders.Status(root, () => StatusTone.Normal, out _);
            string[] kinds = spec.All.Where(n => n != root).Select(n => n.Kind).Distinct().ToArray();
            Assert.Contains("ComboBox", kinds);
            foreach (string kind in kinds)
                Assert.True(SpecKinds.Drawn.Contains(kind) || SpecKinds.NotDrawn.ContainsKey(kind), kind + " is recorded headless but neither drawn nor said why not");
        }
    }
}
