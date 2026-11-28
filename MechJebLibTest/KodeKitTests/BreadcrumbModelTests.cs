/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    public class BreadcrumbModelTests
    {
        private static BreadcrumbModel Path(params string[] keys)
        {
            var m = new BreadcrumbModel(4) { Label = "Folder" };
            m.SetPath(keys);
            return m;
        }

        [Fact]
        public void ThePathIsTheKeysTheHostGaveRootFirstShownWithTheirLabels()
        {
            var m = new BreadcrumbModel();
            m.SetPath(new[] { "r", "r/a" }, new[] { "Root", "Alpha" });
            Assert.Equal(2, m.Count);
            Assert.Equal("r/a", m.Value);
            Assert.Equal("Alpha", m.LabelAt(1));
            Assert.Equal("r", m.KeyAt(0));
        }

        [Fact]
        public void ACrumbWithNoLabelShowsItsKey()
        {
            BreadcrumbModel m = Path("a", "b");
            Assert.Equal("b", m.LabelAt(1));
        }

        [Fact]
        public void AnEmptyPathHasNoPlaceNow()
        {
            BreadcrumbModel m = Path();
            Assert.Null(m.Value);
            Assert.Equal(0, m.ItemCount(BreadcrumbModel.CrumbSlot));
            Assert.False(m.Go(0, ChangeSource.Pointer));
        }

        [Fact]
        public void ATreeNodesPathIsItsAncestorsThenItself()
        {
            var tree = new TreeCollection<int>();
            tree.AddBranch("a", "Alpha");
            tree.AddBranch("a/b", "Beta", 0, "a");
            tree.Add("a/b/c", "Gamma", 0, "a/b");
            var m = new BreadcrumbModel();
            m.SetPath(tree, "a/b/c");
            Assert.Equal(3, m.Count);
            Assert.Equal("a", m.KeyAt(0));
            Assert.Equal("Beta", m.LabelAt(1));
            Assert.Equal("a/b/c", m.Value);
        }

        [Fact]
        public void APathOfAnUnknownTreeKeyIsEmpty()
        {
            var m = new BreadcrumbModel();
            m.SetPath(new TreeCollection<int>(), "nope");
            Assert.Equal(0, m.Count);
        }

        [Fact]
        public void GoingToAnAncestorCutsThePathAfterItAndReportsTheItemPress()
        {
            BreadcrumbModel m = Path("a", "b", "c");
            var seen = new List<ValueChange<string>>();
            m.ValueChanged += seen.Add;
            Assert.True(m.Go(0, ChangeSource.Agent));
            Assert.Equal(1, m.Count);
            Assert.Equal("a", m.Value);
            Assert.Single(seen);
            Assert.Equal("c", seen[0].Old);
            Assert.Equal("a", seen[0].New);
            Assert.Equal(ChangeSource.Agent, seen[0].Source);
            Assert.Equal(ChangeReason.ItemPress, seen[0].Reason);
            Assert.Equal(ChangeSource.Agent, m.LastSource);
            Assert.Equal(ChangeReason.ItemPress, m.LastReason);
        }

        [Fact]
        public void AHandlerOfAGoReadsTheCutPath()
        {
            BreadcrumbModel m = Path("a", "b", "c");
            int countSeen = -1;
            m.ValueChanged += _ => countSeen = m.Count;
            m.Go(1, ChangeSource.Pointer);
            Assert.Equal(2, countSeen);
        }

        [Fact]
        public void GoingToThePlaceNowOrToACrumbThatIsNotThereDoesNothing()
        {
            BreadcrumbModel m = Path("a", "b");
            int raised = 0;
            m.ValueChanged += _ => raised++;
            Assert.False(m.Go(1, ChangeSource.Pointer));
            Assert.False(m.Go(2, ChangeSource.Pointer));
            Assert.False(m.Go(-1, ChangeSource.Pointer));
            Assert.Equal(0, raised);
            Assert.Equal(2, m.Count);
        }

        [Fact]
        public void ADisabledBreadcrumbRefusesAGo()
        {
            bool on = false;
            var m = new BreadcrumbModel(4, () => on) { Label = "Folder" };
            m.SetPath(new[] { "a", "b" });
            Assert.False(m.Go(0, ChangeSource.Pointer));
            Assert.False(m.Press(BreadcrumbModel.CrumbSlot, 0, ChangeSource.Pointer));
            on = true;
            Assert.True(m.Go(0, ChangeSource.Pointer));
        }

        [Fact]
        public void APathNoLongerThanMaxShownFoldsNothing()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d");
            Assert.False(m.IsFolded);
            Assert.Equal(0, m.FoldedCount);
            Assert.Equal(4, m.ShownCount);
            Assert.Equal(0, m.ItemCount(BreadcrumbModel.MoreSlot));
        }

        [Fact]
        public void ALongPathKeepsItsFirstCrumbAndItsLastTwoAndFoldsTheMiddle()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e", "f");
            Assert.True(m.IsFolded);
            Assert.Equal(3, m.FoldedCount);
            Assert.Equal(3, m.ShownCount);
            Assert.Equal(0, m.PathIndexOf(0));
            Assert.Equal(4, m.PathIndexOf(1));
            Assert.Equal(5, m.PathIndexOf(2));
            Assert.Equal(1, m.ItemCount(BreadcrumbModel.MoreSlot));
        }

        [Fact]
        public void TheFoldedEntriesAreTheMiddleCrumbsAndPickingOneIsAGo()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e", "f");
            var entries = new List<MenuEntry>();
            m.FoldedEntries(entries);
            Assert.Equal(new[] { "b", "c", "d" }, entries.ConvertAll(e => e.Label));
            var menu = new MenuModel();
            Assert.True(menu.Open(this, entries, 0));
            Assert.True(menu.Pick(1, ChangeSource.Pointer));
            Assert.Equal("c", m.Value);
            Assert.Equal(3, m.Count);
            Assert.False(m.IsFolded);
        }

        [Fact]
        public void PressingTheFoldedEntryRaisesMoreRequestedWithTheSource()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e");
            ChangeSource got = ChangeSource.Program;
            m.MoreRequested += s => got = s;
            Assert.True(m.Press(BreadcrumbModel.MoreSlot, 0, ChangeSource.Agent));
            Assert.Equal(ChangeSource.Agent, got);
        }

        [Fact]
        public void PressingTheFoldWhenNothingIsFoldedDoesNothing()
        {
            BreadcrumbModel m = Path("a", "b");
            bool raised = false;
            m.MoreRequested += _ => raised = true;
            Assert.False(m.Press(BreadcrumbModel.MoreSlot, 0, ChangeSource.Pointer));
            Assert.False(raised);
        }

        [Fact]
        public void TheFoldedEntryIsExpandedWhileItsMenuIsOpen()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e");
            Assert.Equal(PartFlags.None, m.Flags(BreadcrumbModel.MoreSlot, 0));
            m.SetMoreOpen(true);
            Assert.Equal(PartFlags.Expanded, m.Flags(BreadcrumbModel.MoreSlot, 0));
            m.SetMoreOpen(false);
            Assert.Equal(PartFlags.None, m.Flags(BreadcrumbModel.MoreSlot, 0));
        }

        [Fact]
        public void ACrumbIsNamedByItsIndexInThePathAndTheLastIsOnAndCurrent()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e", "f");
            var parts = new List<PartDescription>();
            m.Describe(parts);
            string[] names = parts.ConvertAll(p => p.Name).ToArray();
            Assert.Equal(new[] { "breadcrumb", "crumb.0", "crumb.4", "crumb.5", "more" }, names);
            PartDescription last = parts[3];
            Assert.Equal(PartRole.Link, last.Role);
            Assert.True(last.Has(PartFlags.On));
            Assert.True(last.Has(PartFlags.Current));
            Assert.False(parts[1].Has(PartFlags.Current));
            Assert.Equal(PartRole.Navigation, parts[0].Role);
        }

        [Fact]
        public void APressOnACrumbIsAGoToIt()
        {
            BreadcrumbModel m = Path("a", "b", "c");
            Assert.True(m.Press(BreadcrumbModel.CrumbSlot, 0, ChangeSource.Pointer));
            Assert.Equal("a", m.Value);
        }

        [Fact]
        public void LeftGoesUpOnePlaceAndNothingElseIsRead()
        {
            BreadcrumbModel m = Path("a", "b", "c");
            Assert.True(m.Key(PartKey.Left, ChangeSource.Agent));
            Assert.Equal("b", m.Value);
            Assert.False(m.Key(PartKey.Right, ChangeSource.Agent));
            Assert.False(m.Key(PartKey.Enter, ChangeSource.Agent));
            Assert.Equal("b", m.Value);
        }

        [Fact]
        public void AMaxShownBelowThreeIsThree()
        {
            var m = new BreadcrumbModel(1);
            Assert.Equal(3, m.MaxShown);
            m.MaxShown = 0;
            Assert.Equal(3, m.MaxShown);
        }

        [Fact]
        public void ChangingMaxShownMovesThePartsVersion()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e");
            int v = m.PartsVersion;
            m.MaxShown = 6;
            Assert.True(m.PartsVersion > v);
            Assert.False(m.IsFolded);
        }

        [Fact]
        public void AGoMovesThePartsVersionAndClosesTheFoldsMenu()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e");
            m.SetMoreOpen(true);
            int v = m.PartsVersion;
            m.Go(0, ChangeSource.Pointer);
            Assert.True(m.PartsVersion > v);
            Assert.False(m.MoreOpen);
        }

        [Fact]
        public void ReadingThePartsAllocatesNothing()
        {
            BreadcrumbModel m = Path("a", "b", "c", "d", "e", "f");
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int s = 0; s < m.SlotCount; s++)
                {
                    int n = m.ItemCount(s);
                    for (int i = 0; i < n; i++)
                    {
                        m.Flags(s, i);
                        m.LabelOf(s, i);
                    }
                }
                m.PathIndexOf(2);
                m.Sync();
            });
        }
    }
}
