/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The tabs and the page they show (<see cref="TabPanelModel"/>), and the window's own selected tab (<see cref="TabIndex"/>).</summary>
    public class TabPanelModelTests
    {
        private static TabPanelModel Make(TabIndex at)
        {
            string[] titles = { "Orbit", "Surface", "Target" };
            var choice = new ChoiceModel(titles.Length, at.Get, at.Set) { Label = "Mode", ItemLabels = titles };
            return new TabPanelModel(choice);
        }

        private static List<PartDescription> Parts(TabPanelModel m)
        {
            var parts = new List<PartDescription>();
            m.Describe(parts);
            return parts;
        }

        [Fact]
        public void TheShownPageIsTheSelectedTab()
        {
            var at = new TabIndex { Value = 1 };
            TabPanelModel m = Make(at);
            Assert.Equal(1, m.Page);
            Assert.True(m.IsShown(1));
            Assert.False(m.IsShown(0));
            Assert.Equal(3, m.PageCount);
        }

        [Fact]
        public void APickShowsItsPageAtOnceAndSaysSo()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            var seen = new List<string>();
            m.PageChanged += c => seen.Add(c.Old + ">" + c.New + "/" + c.Source);
            Assert.True(m.Tabs.Press(ChoiceModel.ItemSlot, 2, ChangeSource.Pointer));
            Assert.Equal(2, m.Page);
            Assert.Equal(2, at.Value);
            Assert.Equal(new[] { "0>2/Pointer" }, seen);
        }

        [Fact]
        public void APageShownByTheProgramIsSeenBySync()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            var seen = new List<string>();
            m.PageChanged += c => seen.Add(c.Old + ">" + c.New + "/" + c.Source);
            at.Value = 1;
            Assert.Equal(0, m.Page);
            Assert.True(m.Sync());
            Assert.Equal(1, m.Page);
            Assert.Equal(new[] { "0>1/Program" }, seen);
        }

        [Fact]
        public void AValueOutsideThePagesShowsNone()
        {
            var at = new TabIndex { Value = 7 };
            TabPanelModel m = Make(at);
            Assert.Equal(-1, m.Page);
            Assert.False(m.IsShown(0));
            Assert.DoesNotContain(Parts(m), p => p.Role == PartRole.Region);
        }

        [Fact]
        public void ShowIsAPickOfTheTabWithTheSourceItGot()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            Assert.True(m.Show(1, ChangeSource.Agent));
            Assert.Equal(1, m.Page);
            Assert.Equal(ChangeSource.Agent, m.Tabs.LastSource);
            Assert.False(m.Show(5, ChangeSource.Agent));
        }

        [Fact]
        public void TheArrowKeysMoveAndShowAPageAndWrap()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            Assert.True(m.Key(ChoiceModel.ItemSlot, 0, PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(2, m.Page);
            Assert.True(m.Key(ChoiceModel.ItemSlot, 2, PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(0, m.Page);
            Assert.True(m.Key(ChoiceModel.ItemSlot, 0, PartKey.End, ChangeSource.Keyboard));
            Assert.Equal(2, m.Page);
        }

        [Fact]
        public void AnUnownedTabListKeepsItsSelectionInTheIndex()
        {
            var at = new TabIndex();
            Assert.Equal(0, at.Get());
            at.Set(2);
            Assert.Equal(2, at.Get());
            TabPanelModel m = Make(at);
            Assert.Equal(2, m.Page);
        }

        [Fact]
        public void TheDescriptionHasTheGroupTheTabsAndOnlyTheShownPagesPanel()
        {
            var at = new TabIndex { Value = 1 };
            TabPanelModel m = Make(at);
            List<PartDescription> parts = Parts(m);
            Assert.Equal(5, parts.Count);
            Assert.Equal(PartRole.Group, parts[0].Role);
            Assert.Equal(PartRole.Tab, parts[1].Role);
            Assert.Equal(PartFlags.On, parts[2].Flags & PartFlags.On);
            PartDescription panel = parts[4];
            Assert.Equal("panel", panel.Name);
            Assert.Equal(PartRole.Region, panel.Role);
            Assert.Equal("Surface", panel.Label);
        }

        [Fact]
        public void ThePanelFollowsTheShownPage()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            Assert.Equal("Orbit", Parts(m)[4].Label);
            m.Show(2, ChangeSource.Pointer);
            Assert.Equal("Target", Parts(m)[4].Label);
        }

        [Fact]
        public void ThePartsVersionMovesWhenAPageIsShown()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            int changed = 0;
            m.PartsChanged += () => changed++;
            int v = m.PartsVersion;
            m.Show(1, ChangeSource.Pointer);
            Assert.NotEqual(v, m.PartsVersion);
            Assert.True(changed > 0);
        }

        [Fact]
        public void ThePanelTakesNoPressAndNoKey()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            Assert.False(m.Press(TabPanelModel.PanelSlot, 0, ChangeSource.Pointer));
            Assert.False(m.Key(TabPanelModel.PanelSlot, 0, PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(0, m.Page);
        }

        [Fact]
        public void ADisabledTabListShowsNoOtherPage()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            m.Tabs.EnabledWhen = () => false;
            Assert.False(m.Show(1, ChangeSource.Pointer));
            Assert.False(m.Key(ChoiceModel.ItemSlot, 0, PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(0, m.Page);
        }

        [Fact]
        public void TheTabsAreDescribedAsTabs()
        {
            var at = new TabIndex();
            var choice = new ChoiceModel(2, at.Get, at.Set) { ItemLabels = new[] { "a", "b" } };
            var m = new TabPanelModel(choice);
            Assert.Equal(PartRole.Tab, choice.ItemRole);
            Assert.Equal(PartRole.Tab, m.Slot(ChoiceModel.ItemSlot).Role);
        }

        [Fact]
        public void AnAgentsSelectGoesThroughTheTabListsPressSoAllowAndEnabledWhenAreHonoured()
        {
            var at = new TabIndex();
            TabPanelModel m = Make(at);
            var path = new CommitPath("Window", () => 0);
            CommitTarget<int> t = path.Target("Segmented", at.Get, at.Set);
            t.Model = m;
            bool allow = false, enabled = true;
            m.Tabs.Allow = (i, s) => allow;
            m.Tabs.EnabledWhen = () => enabled;
            Assert.Equal("refused", ControlActions.Run(t, "select", new[] { "Target" }));
            Assert.Equal(0, m.Page);
            allow = true;
            Assert.Null(ControlActions.Run(t, "select", new[] { "Target" }));
            Assert.Equal(2, m.Page);
            Assert.Equal(ChangeSource.Agent, m.Tabs.LastSource);
            Assert.True(ControlInfo.Of(t).Enabled);
            enabled = false;
            Assert.False(ControlInfo.Of(t).Enabled);
            Assert.NotNull(ControlActions.Run(t, "select", new[] { "Orbit" }));
            Assert.Equal(2, m.Page);
        }

        [Fact]
        public void AnAgentSeesTheTabsKindItemsAndShownTabThroughThePanelModel()
        {
            var at = new TabIndex { Value = 1 };
            TabPanelModel m = Make(at);
            var path = new CommitPath("Window", () => 0);
            CommitTarget<int> t = path.Target("Segmented", at.Get, at.Set);
            t.Model = m;
            ControlInfo info = ControlInfo.Of(t);
            Assert.Equal("tabs", info.Kind);
            Assert.Equal("Surface", info.Value);
            Assert.Equal(new[] { "Orbit", "Surface", "Target" }, info.Items);
            Assert.Equal("tabs", ControlInfo.KindOf(t));
        }
    }
}
