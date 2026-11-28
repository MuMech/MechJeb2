/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>KodeKit's tree collection (folding, search, checks) and its reorder among siblings, without KSP or Unity.</summary>
    public class TreeCollectionTests
    {
        // Orbit: Apoapsis, Periapsis, Time to apoapsis; Surface: Altitude, Speed; Target: Target apoapsis, Distance; Empty (a branch, no child)
        private static TreeCollection<int> Registry(TreeState state = null)
        {
            var t = new TreeCollection<int>(state);
            t.AddBranch("orbit", "Orbit");
            t.Add("apo", "Apoapsis", 1, "orbit", "Apoapsis");
            t.Add("pe", "Periapsis", 2, "orbit");
            t.Add("tta", "Time to apoapsis", 3, "orbit");
            t.AddBranch("surface", "Surface");
            t.Add("alt", "Altitude", 4, "surface");
            t.Add("spd", "Speed", 5, "surface");
            t.AddBranch("target", "Target");
            t.Add("tapo", "Target apoapsis", 6, "target");
            t.Add("dist", "Distance", 7, "target");
            t.AddBranch("empty", "Empty");
            return t;
        }

        private static string Rows<T>(TreeCollection<T> t)
        {
            var sb = new StringBuilder();
            foreach (TreeRow<T> r in t.VisibleRows)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(new string('-', r.Depth)).Append(r.Node.Key);
            }
            return sb.ToString();
        }

        [Fact]
        public void ClosedBranchesShowOnlyTheRoots()
        {
            TreeCollection<int> t = Registry();
            Assert.Equal("orbit surface target empty", Rows(t));
        }

        [Fact]
        public void OpeningABranchShowsItsChildrenUnderItInTheirOrder()
        {
            TreeCollection<int> t = Registry();
            Assert.True(t.Open("surface"));
            Assert.Equal("orbit surface -alt -spd target empty", Rows(t));
        }

        [Fact]
        public void ARowCarriesItsDepthAndWhetherItCanFoldAndIsOpen()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            IReadOnlyList<TreeRow<int>> rows = t.VisibleRows;
            Assert.True(rows[0].Expandable);
            Assert.True(rows[0].Open);
            Assert.Equal(0, rows[0].Depth);
            Assert.False(rows[1].Expandable);
            Assert.Equal(1, rows[1].Depth);
            Assert.False(rows[4].Open);
        }

        [Fact]
        public void ClosingABranchHidesItsChildren()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            Assert.True(t.Close("orbit"));
            Assert.Equal("orbit surface target empty", Rows(t));
        }

        [Fact]
        public void AClosedAncestorHidesItsDescendantsWhateverTheirOwnState()
        {
            var t = new TreeCollection<int>();
            t.AddBranch("a", "A");
            t.AddBranch("b", "B", 0, "a");
            t.Add("c", "C", 1, "b");
            t.Open("a");
            t.Open("b");
            Assert.Equal("a -b --c", Rows(t));
            t.Close("a");
            Assert.Equal("a", Rows(t));
            Assert.True(t.IsOpen("b"));
            t.Open("a");
            Assert.Equal("a -b --c", Rows(t));
        }

        [Fact]
        public void ToggleOpensAClosedBranchAndClosesAnOpenOne()
        {
            TreeCollection<int> t = Registry();
            Assert.True(t.Toggle("target"));
            Assert.True(t.IsOpen("target"));
            Assert.True(t.Toggle("target"));
            Assert.False(t.IsOpen("target"));
        }

        [Fact]
        public void ALeafOrABranchWithoutChildrenDoesNotOpen()
        {
            TreeCollection<int> t = Registry();
            Assert.False(t.Open("apo"));
            Assert.False(t.Toggle("empty"));
            Assert.False(t.IsOpen("empty"));
            Assert.False(t.VisibleRows[3].Expandable);
        }

        [Fact]
        public void AnEmptyBranchAddedAsOneStaysABranch()
        {
            TreeCollection<int> t = Registry();
            Assert.True(t.Get("empty").IsBranch);
            Assert.False(t.Get("apo").IsBranch);
        }

        [Fact]
        public void OpenAllOpensEveryBranchWithAChildAndCloseAllClosesThem()
        {
            TreeCollection<int> t = Registry();
            t.OpenAll();
            Assert.Equal("orbit -apo -pe -tta surface -alt -spd target -tapo -dist empty", Rows(t));
            Assert.False(t.IsOpen("empty"));
            t.CloseAll();
            Assert.Equal("orbit surface target empty", Rows(t));
        }

        [Fact]
        public void RevealOpensTheAncestorsOfANode()
        {
            var t = new TreeCollection<int>();
            t.AddBranch("a", "A");
            t.AddBranch("b", "B", 0, "a");
            t.Add("c", "C", 1, "b");
            t.Reveal("c");
            Assert.Equal(2, t.RowOf("c"));
        }

        [Fact]
        public void RowOfIsTheVisibleIndexOrMinusOneWhenHidden()
        {
            TreeCollection<int> t = Registry();
            t.Open("surface");
            Assert.Equal(3, t.RowOf("spd"));
            Assert.Equal(-1, t.RowOf("apo"));
            Assert.Equal(-1, t.RowOf("nope"));
        }

        [Fact]
        public void EveryChangeBumpsTheVersion()
        {
            TreeCollection<int> t = Registry();
            int v = t.Version;
            t.Open("orbit");
            Assert.True(t.Version > v);
            v = t.Version;
            t.Check("apo", true);
            Assert.True(t.Version > v);
            v = t.Version;
            t.Find("apo");
            Assert.True(t.Version > v);
        }

        [Fact]
        public void ANoOpDoesNotBumpTheVersion()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            int v = t.Version;
            Assert.False(t.Open("orbit"));
            Assert.False(t.Close("surface"));
            Assert.Equal(v, t.Version);
        }

        [Fact]
        public void ReadingTheRowsTwiceWithoutAChangeGivesTheSameList()
        {
            TreeCollection<int> t = Registry();
            IReadOnlyList<TreeRow<int>> a = t.VisibleRows, b = t.VisibleRows;
            Assert.Same(a, b);
        }

        [Fact]
        public void AKeyIsUniqueInItsTree()
        {
            TreeCollection<int> t = Registry();
            Assert.Throws<ArgumentException>(() => t.Add("apo", "Again", 9, "orbit"));
        }

        [Fact]
        public void AParentIsAddedBeforeItsChildren()
        {
            var t = new TreeCollection<int>();
            Assert.Throws<ArgumentException>(() => t.Add("c", "C", 1, "missing"));
        }

        [Fact]
        public void TheStateIsKeptByKeySoARebuiltTreeKeepsItsOpenBranches()
        {
            var state = new TreeState();
            TreeCollection<int> t = Registry(state);
            t.Open("target");
            TreeCollection<int> again = Registry(state);
            Assert.Equal("orbit surface target -tapo -dist empty", Rows(again));
        }

        [Fact]
        public void ClearKeepsTheStateForNodesAddedAgain()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            t.Clear();
            Assert.Empty(t.VisibleRows);
            t.AddBranch("orbit", "Orbit");
            t.Add("apo", "Apoapsis", 1, "orbit");
            Assert.Equal("orbit -apo", Rows(t));
        }

        // ---- search ----

        [Fact]
        public void ASearchOpensOnlyTheBranchesWithAMatch()
        {
            TreeCollection<int> t = Registry();
            t.Find("apo");
            Assert.True(t.IsOpen("orbit"));
            Assert.True(t.IsOpen("target"));
            Assert.False(t.IsOpen("surface"));
        }

        [Fact]
        public void ASearchClosesTheBranchesWithoutAMatchThatWereOpen()
        {
            TreeCollection<int> t = Registry();
            t.Open("surface");
            t.Find("apo");
            Assert.False(t.IsOpen("surface"));
        }

        [Fact]
        public void ASearchShowsOnlyTheMatchingLeavesAndEveryBranch()
        {
            TreeCollection<int> t = Registry();
            Assert.Equal(3, t.Find("apo"));
            Assert.Equal("orbit -apo -tta surface target -tapo empty", Rows(t));
        }

        [Fact]
        public void ABranchWithoutAMatchCannotOpenDuringASearch()
        {
            TreeCollection<int> t = Registry();
            t.Find("apo");
            Assert.False(t.Open("surface"));
            Assert.False(t.VisibleRows[3].Expandable);
        }

        [Fact]
        public void ASearchMatchesTheSearchKeyToo()
        {
            var t = new TreeCollection<int>();
            t.AddBranch("b", "Orbite");
            t.Add("x", "Apoastre", 1, "b", "Apoapsis");
            Assert.Equal(1, t.Find("apoapsis"));
            Assert.Equal("b -x", Rows(t));
        }

        [Fact]
        public void ASearchOpensTheAncestorsOfADeepMatch()
        {
            var t = new TreeCollection<int>();
            t.AddBranch("a", "A");
            t.AddBranch("b", "B", 0, "a");
            t.Add("c", "Apoapsis", 1, "b");
            t.AddBranch("d", "D");
            t.Add("e", "Speed", 2, "d");
            t.Find("apo");
            Assert.Equal("a -b --c d", Rows(t));
        }

        [Fact]
        public void TheMatchCountsAreKeptPerBranch()
        {
            TreeCollection<int> t = Registry();
            t.Find("apo");
            t.UpdateCounts();
            Assert.Equal(2, t.Get("orbit").MatchCount);
            Assert.Equal(3, t.Get("orbit").LeafCount);
            Assert.Equal(0, t.Get("surface").MatchCount);
            Assert.Equal(3, t.MatchCount);
        }

        [Fact]
        public void ASearchWithNoMatchClosesEveryBranchAndCountsNone()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            Assert.Equal(0, t.Find("zzzz"));
            Assert.Equal("orbit surface target empty", Rows(t));
        }

        [Fact]
        public void ClearingTheSearchShowsEveryLeafAndTheBranchesOpenBeforeIt()
        {
            TreeCollection<int> t = Registry();
            t.Open("surface");
            t.Find("apo");
            t.Find("apoa");
            Assert.Equal(7, t.Find(""));
            Assert.False(t.Searching);
            Assert.Equal("orbit surface -alt -spd target empty", Rows(t));
        }

        [Fact]
        public void FoldsDuringASearchAreDroppedWhenItEnds()
        {
            TreeCollection<int> t = Registry();
            t.Find("apo");
            t.Close("orbit");
            t.Find("");
            Assert.Equal("orbit surface target empty", Rows(t));
        }

        [Fact]
        public void ATreeRebuiltDuringASearchStillRestoresTheBranchesFromBeforeIt()
        {
            var state = new TreeState();
            TreeCollection<int> t = Registry(state);
            t.Open("surface");
            t.Find("apo");
            TreeCollection<int> again = Registry(state);
            again.Find("apo");
            again.Find("");
            Assert.Equal("orbit surface -alt -spd target empty", Rows(again));
        }

        [Fact]
        public void ANodeAddedDuringASearchIsMatchedToo()
        {
            TreeCollection<int> t = Registry();
            t.Find("apo");
            t.Add("ap2", "Apoapsis speed", 8, "surface");
            Assert.True(t.Get("ap2").Matched);
            Assert.False(t.Get("alt").Matched);
        }

        // ---- checks ----

        [Fact]
        public void CheckingAParentChecksEveryDescendant()
        {
            TreeCollection<int> t = Registry();
            t.Check("orbit", true);
            Assert.Equal(CheckState.All, t.StateOf("apo"));
            Assert.Equal(CheckState.All, t.StateOf("tta"));
            Assert.Equal(CheckState.All, t.StateOf("orbit"));
            Assert.Equal(CheckState.None, t.StateOf("surface"));
        }

        [Fact]
        public void APartlyCheckedBranchIsSome()
        {
            TreeCollection<int> t = Registry();
            t.Check("pe", true);
            Assert.Equal(CheckState.Some, t.StateOf("orbit"));
        }

        [Fact]
        public void ABranchIsAllWhenEveryLeafIsChecked()
        {
            TreeCollection<int> t = Registry();
            t.Check("alt", true);
            t.Check("spd", true);
            Assert.Equal(CheckState.All, t.StateOf("surface"));
        }

        [Fact]
        public void UncheckingAParentUnchecksEveryDescendant()
        {
            TreeCollection<int> t = Registry();
            t.Check("orbit", true);
            t.Check("orbit", false);
            Assert.Equal(CheckState.None, t.StateOf("apo"));
            Assert.Equal(CheckState.None, t.StateOf("orbit"));
        }

        [Fact]
        public void ToggleCheckOnASomeBranchChecksAll()
        {
            TreeCollection<int> t = Registry();
            t.Check("apo", true);
            t.ToggleCheck("orbit");
            Assert.Equal(CheckState.All, t.StateOf("orbit"));
            t.ToggleCheck("orbit");
            Assert.Equal(CheckState.None, t.StateOf("orbit"));
        }

        [Fact]
        public void ABranchWithoutLeavesHasItsOwnCheck()
        {
            TreeCollection<int> t = Registry();
            Assert.Equal(CheckState.None, t.StateOf("empty"));
            t.Check("empty", true);
            Assert.Equal(CheckState.All, t.StateOf("empty"));
        }

        [Fact]
        public void ANestedBranchCountsTheLeavesBelowIt()
        {
            var t = new TreeCollection<int>();
            t.AddBranch("a", "A");
            t.AddBranch("b", "B", 0, "a");
            t.Add("c", "C", 1, "b");
            t.Add("d", "D", 2, "b");
            t.Add("e", "E", 3, "a");
            t.Check("c", true);
            Assert.Equal(CheckState.Some, t.StateOf("b"));
            Assert.Equal(CheckState.Some, t.StateOf("a"));
            t.Check("b", true);
            t.Check("e", true);
            Assert.Equal(CheckState.All, t.StateOf("a"));
        }

        // ---- order and reorder ----

        [Fact]
        public void MoveChildMovesANodeWithItsSubtree()
        {
            var t = new TreeCollection<int>();
            t.AddBranch("a", "A");
            t.Add("a1", "A1", 1, "a");
            t.AddBranch("b", "B");
            t.Open("a");
            Assert.True(t.MoveChild(null, 0, 1));
            Assert.Equal("b a -a1", Rows(t));
        }

        [Fact]
        public void ATreeRowMovesAmongItsSiblings()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            var r = new TreeReorder<int>(t);
            // orbit -apo -pe -tta surface ...: apo (row 1) dragged to the gap above tta (row 3) lands at row 2
            Assert.True(r.Model.Begin(1));
            r.Model.Over(3);
            Assert.True(r.Model.Drop().Moved);
            Assert.Equal("orbit -pe -apo -tta surface target empty", Rows(t));
        }

        [Fact]
        public void ATreeRowCannotLeaveItsParent()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            var r = new TreeReorder<int>(t);
            Assert.True(r.Model.Begin(2));
            // past surface (row 4): clamped to the gap above it, the last of orbit's children
            r.Model.Over(6);
            Assert.Equal(4, r.Model.Gap);
            r.Model.Over(0);
            Assert.Equal(1, r.Model.Gap);
        }

        [Fact]
        public void AnOpenSiblingBranchsChildrenAreAWall()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            var r = new TreeReorder<int>(t);
            // target (row 5) can't move above orbit's open children
            Assert.True(r.Model.Begin(5));
            r.Model.Over(0);
            Assert.Equal(4, r.Model.Gap);
        }

        [Fact]
        public void AClosedBranchMovesAmongTheRootsWithItsChildren()
        {
            TreeCollection<int> t = Registry();
            var r = new TreeReorder<int>(t);
            int calls = 0;
            r.Moved += (n, from, to) =>
            {
                calls++;
                Assert.Equal("target", n.Key);
                Assert.Equal(2, from);
                Assert.Equal(0, to);
            };
            Assert.True(r.Move(2, 0, ChangeSource.Agent));
            Assert.Equal(1, calls);
            t.Open("target");
            Assert.Equal("target -tapo -dist orbit surface empty", Rows(t));
        }

        [Fact]
        public void NoTreeReorderDuringASearch()
        {
            TreeCollection<int> t = Registry();
            t.Find("apo");
            var r = new TreeReorder<int>(t);
            Assert.False(r.Model.Begin(1));
            Assert.False(r.Move(1, 2, ChangeSource.Agent));
        }

        [Fact]
        public void TheRowCountFeedsTheVirtualList()
        {
            TreeCollection<int> t = Registry();
            var list = new VirtualListModel(t.VisibleRows.Count, 20, 100);
            Assert.Equal(4, list.Count);
            int before = t.VisibleRows.Count;
            t.Open("orbit");
            list.Inserted(1, t.VisibleRows.Count - before);
            Assert.Equal(7, list.Count);
        }

        // ---- the common shape: sources, reasons, events (item 37, widget 12) ----

        [Fact]
        public void ACheckWithASourceReportsTheNodesStateBeforeAndAfter()
        {
            TreeCollection<int> t = Registry();
            var got = new List<(string key, ValueChange<CheckState> change)>();
            t.CheckChanged += (k, c) => got.Add((k, c));
            Assert.True(t.Check("apo", true, ChangeSource.Agent, ChangeReason.Programmatic));
            Assert.Single(got);
            Assert.Equal("apo", got[0].key);
            Assert.Equal(CheckState.None, got[0].change.Old);
            Assert.Equal(CheckState.All, got[0].change.New);
            Assert.Equal(ChangeSource.Agent, got[0].change.Source);
            Assert.Equal(ChangeReason.Programmatic, got[0].change.Reason);
            Assert.Equal(ChangeSource.Agent, t.LastSource);
            Assert.Equal(ChangeReason.Programmatic, t.LastReason);
        }

        [Fact]
        public void ACheckOfABranchReportsTheBranchsOwnComputedState()
        {
            TreeCollection<int> t = Registry();
            var got = new List<ValueChange<CheckState>>();
            t.CheckChanged += (k, c) => got.Add(c);
            t.Check("apo", true, ChangeSource.Pointer);
            Assert.True(t.Check("orbit", true, ChangeSource.Keyboard));
            Assert.Equal(2, got.Count);
            // orbit was Some (one leaf), is All
            Assert.Equal(CheckState.Some, got[1].Old);
            Assert.Equal(CheckState.All, got[1].New);
            Assert.Equal(CheckState.All, t.StateOf("pe"));
        }

        [Fact]
        public void ACheckThatChangesNothingRaisesNothingButStillMovesTheVersion()
        {
            TreeCollection<int> t = Registry();
            t.Check("apo", true, ChangeSource.Pointer);
            int raised = 0;
            t.CheckChanged += (k, c) => raised++;
            int version = t.Version;
            ChangeSource last = t.LastSource;
            Assert.False(t.Check("apo", true, ChangeSource.Agent));
            Assert.Equal(0, raised);
            Assert.Equal(last, t.LastSource);
            Assert.NotEqual(version, t.Version);
            Assert.False(t.Check("nope", true, ChangeSource.Agent));
        }

        [Fact]
        public void TheCheckOverloadsWithoutASourceAreTheProgramsAndKeepTheirOldVoidShape()
        {
            TreeCollection<int> t = Registry();
            ValueChange<CheckState>? seen = null;
            t.CheckChanged += (k, c) => seen = c;
            t.Check("apo", true);
            Assert.Equal(ChangeSource.Program, seen.Value.Source);
            Assert.Equal(ChangeReason.Programmatic, seen.Value.Reason);
            t.ToggleCheck("apo");
            Assert.Equal(CheckState.None, seen.Value.New);
            Assert.Equal(ChangeSource.Program, seen.Value.Source);
        }

        [Fact]
        public void AClickOnACheckBoxHasTheItemPressReasonAndAnExplicitReasonWins()
        {
            TreeCollection<int> t = Registry();
            var reasons = new List<ChangeReason>();
            t.CheckChanged += (k, c) => reasons.Add(c.Reason);
            Assert.True(t.ToggleCheck("pe", ChangeSource.Pointer));
            Assert.True(t.ToggleCheck("pe", ChangeSource.Keyboard, ChangeReason.KeyPress));
            Assert.Equal(new[] { ChangeReason.ItemPress, ChangeReason.KeyPress }, reasons.ToArray());
            // a branch with some leaves checked checks all of them
            t.Check("apo", true, ChangeSource.Pointer);
            Assert.True(t.ToggleCheck("orbit", ChangeSource.Pointer));
            Assert.Equal(CheckState.All, t.StateOf("tta"));
            Assert.Equal(ChangeSource.Pointer, t.LastSource);
        }

        [Fact]
        public void AFoldReportsItsSourceAndReasonAndAFoldThatChangesNothingDoesNot()
        {
            TreeCollection<int> t = Registry();
            var got = new List<(string key, OpenChange change)>();
            t.OpenChanged += (k, c) => got.Add((k, c));
            Assert.True(t.Open("orbit", ChangeSource.Agent));
            Assert.Single(got);
            Assert.Equal("orbit", got[0].key);
            Assert.True(got[0].change.Open);
            Assert.Equal(ChangeSource.Agent, got[0].change.Source);
            Assert.Equal(ChangeSource.Agent, t.LastSource);
            Assert.Equal(ChangeReason.Unspecified, t.LastReason);
            Assert.False(t.Open("orbit", ChangeSource.Keyboard));
            Assert.False(t.Open("apo", ChangeSource.Keyboard));
            Assert.False(t.Close("nope", ChangeSource.Keyboard));
            Assert.Single(got);
            Assert.True(t.Toggle("orbit", ChangeSource.Pointer, ChangeReason.ItemPress));
            Assert.False(got[1].change.Open);
            Assert.Equal(ChangeSource.Pointer, t.LastSource);
            Assert.Equal(ChangeReason.ItemPress, t.LastReason);
        }

        [Fact]
        public void TheFoldOverloadsWithoutASourceAreTheProgramsAndBulkFoldsToo()
        {
            TreeCollection<int> t = Registry();
            var sources = new List<ChangeSource>();
            t.OpenChanged += (k, c) => sources.Add(c.Source);
            t.Open("orbit");
            t.OpenAll();
            t.Close("orbit");
            t.Reveal("apo");
            Assert.All(sources, s => Assert.Equal(ChangeSource.Program, s));
            Assert.Equal(ChangeReason.Programmatic, t.LastReason);
            t.Open("target", ChangeSource.Agent);
            int n = sources.Count;
            t.CloseAll();
            // CloseAll reports each branch it closed as the program's, and is the program's last change
            Assert.True(sources.Count > n);
            Assert.All(sources.GetRange(n, sources.Count - n), s => Assert.Equal(ChangeSource.Program, s));
            Assert.Equal(ChangeSource.Program, t.LastSource);
        }

        [Fact]
        public void AMirrorOfOpenChangedFollowsCloseAllAndASearch()
        {
            TreeCollection<int> t = Registry();
            var mirror = new HashSet<string>();
            var closes = new List<string>();
            t.OpenChanged += (k, c) =>
            {
                if (c.Open) Assert.True(mirror.Add(k), "opened twice: " + k);
                else
                {
                    Assert.True(mirror.Remove(k), "closed while closed: " + k);
                    closes.Add(k);
                }
            };
            void Same() => Assert.Equal(new SortedSet<string>(t.State.Open), new SortedSet<string>(mirror));
            t.OpenAll();
            Same();
            t.CloseAll();
            Same();
            Assert.Equal(3, closes.Count); // orbit, surface, target (the empty branch can't open)
            t.Open("surface");
            t.Find("apo"); // opens orbit and target (their leaves match), closes surface
            Same();
            Assert.Equal(new[] { "orbit", "target" }, new SortedSet<string>(mirror));
            t.Find("dist"); // only target stays open
            Same();
            t.Find(""); // the branches open before the search: surface alone
            Same();
            Assert.Equal(new[] { "surface" }, mirror);
        }

        [Fact]
        public void ASearchKeepsTheLastFoldsSourceAndReason()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit", ChangeSource.Agent, ChangeReason.ItemPress);
            t.Find("apo");
            t.Find("");
            Assert.Equal(ChangeSource.Agent, t.LastSource);
            Assert.Equal(ChangeReason.ItemPress, t.LastReason);
        }

        [Fact]
        public void EveryChangeOfTheTreeRaisesPartsChangedAndMovesPartsVersion()
        {
            TreeCollection<int> t = Registry();
            int raised = 0;
            t.PartsChanged += () => raised++;
            int v = t.PartsVersion;
            Assert.Equal(t.Version, v);
            t.Open("orbit", ChangeSource.Agent);
            t.Check("apo", true, ChangeSource.Agent);
            t.Find("pe");
            t.MoveChild(null, 0, 1);
            t.Add("late", "Late", 9);
            Assert.Equal(5, raised);
            Assert.Equal(t.Version, t.PartsVersion);
            Assert.True(t.PartsVersion > v);
        }

        [Fact]
        public void ARowsPartIsItsNodeWithFlagsFromItsFoldAndItsLeaves()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            t.Check("apo", true);
            Assert.Equal(2, t.SlotCount);
            Assert.Equal(1, t.ItemCount(0));
            Assert.Equal(t.VisibleRows.Count, t.ItemCount(TreeCollection<int>.NodeSlot));
            Assert.Equal("node.orbit", t.Slot(1).PartName(0));
            Assert.Equal("node.apo", t.Slot(1).PartName(1));
            Assert.Equal(PartFlags.Expanded | PartFlags.Mixed, t.Flags(1, 0));
            Assert.Equal(PartFlags.On, t.Flags(1, 1));
            Assert.Equal(PartFlags.None, t.Flags(1, 2));
            Assert.Equal(PartFlags.None, t.Flags(1, 99));
            Assert.Equal("Periapsis", t.LabelOf(1, 2));
            Assert.Equal(PartRole.TreeItem, t.Slot(1).Role);
            Assert.Equal(PartRole.Tree, t.Slot(0).Role);
            var parts = new List<PartDescription>();
            t.Describe(parts);
            Assert.Equal(1 + t.VisibleRows.Count, parts.Count);
        }

        [Fact]
        public void APressOnABranchRowFoldsItWithItsSourceAndALeafOrAnOutOfRangeRowDoesNothing()
        {
            TreeCollection<int> t = Registry();
            Assert.True(t.Press(1, 0, ChangeSource.Agent));
            Assert.True(t.IsOpen("orbit"));
            Assert.Equal(ChangeSource.Agent, t.LastSource);
            Assert.Equal(ChangeReason.ItemPress, t.LastReason);
            Assert.False(t.Press(1, 1, ChangeSource.Agent));
            Assert.False(t.Press(1, 99, ChangeSource.Agent));
            Assert.False(t.Press(0, 0, ChangeSource.Agent));
            // an empty branch has nothing to fold
            Assert.False(t.Press(1, t.RowOf("empty"), ChangeSource.Agent));
            Assert.True(t.Press(1, 0, ChangeSource.Keyboard));
            Assert.False(t.IsOpen("orbit"));
            Assert.False(t.Hover(1, 0, true, ChangeSource.Pointer));
            Assert.False(t.Key(1, 0, PartKey.Right, ChangeSource.Keyboard));
        }

        [Fact]
        public void AMoveReportsItsSourceReasonAndSiblingIndices()
        {
            TreeCollection<int> t = Registry();
            var r = new TreeReorder<int>(t);
            var got = new List<(TreeNode<int> node, ValueChange<int> change)>();
            r.ValueChanged += (n, c) => got.Add((n, c));
            Assert.Equal(ChangeSource.Program, r.LastSource);
            Assert.True(r.Move(2, 0, ChangeSource.Agent));
            Assert.Single(got);
            Assert.Equal("target", got[0].node.Key);
            Assert.Equal(2, got[0].change.Old);
            Assert.Equal(0, got[0].change.New);
            Assert.Equal(ChangeSource.Agent, got[0].change.Source);
            Assert.Equal(ChangeReason.Unspecified, got[0].change.Reason);
            Assert.Equal(ChangeSource.Agent, r.LastSource);
            Assert.True(r.Move(1, 3, ChangeSource.Keyboard, ChangeReason.KeyPress));
            Assert.Equal(ChangeReason.KeyPress, r.LastReason);
            Assert.Equal(ChangeSource.Keyboard, got[1].change.Source);
            Assert.False(r.Move(0, 0, ChangeSource.Agent));
            Assert.Equal(2, got.Count);
        }

        [Fact]
        public void ADropReportsTheDragsSourceAndTheDragReasonAndTheMoveReasonDoesNotLeak()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            var r = new TreeReorder<int>(t);
            var got = new List<ValueChange<int>>();
            int moved = 0;
            r.ValueChanged += (n, c) => got.Add(c);
            r.Moved += (n, a, b) => moved++;
            Assert.True(r.Model.Begin(1, ChangeSource.Pointer));
            r.Model.Over(3);
            Assert.True(r.Model.Drop().Moved);
            Assert.Equal(1, moved);
            Assert.Single(got);
            Assert.Equal(ChangeSource.Pointer, got[0].Source);
            Assert.Equal(ChangeReason.Drag, got[0].Reason);
            Assert.Equal(ChangeReason.Drag, r.LastReason);
            // a Move with a reason of its own, then a drop again: the drop is a drag again
            Assert.True(r.Move(1, 2, ChangeSource.Agent, ChangeReason.Step));
            Assert.Equal(ChangeReason.Step, r.LastReason);
            Assert.True(r.Model.Begin(1, ChangeSource.Keyboard));
            r.Model.Over(3);
            Assert.True(r.Model.Drop().Moved);
            Assert.Equal(ChangeReason.Drag, got[2].Reason);
            Assert.Equal(ChangeSource.Keyboard, got[2].Source);
        }

        // ---- the order of a change: state, then the specific event, then PartsChanged ----

        private static string PartsOf(TreeCollection<int> t)
        {
            var sb = new StringBuilder();
            int n = t.ItemCount(TreeCollection<int>.NodeSlot);
            for (int i = 0; i < n; i++) sb.Append(t.Slot(1).PartName(i)).Append(':').Append(t.Flags(1, i)).Append(' ');
            return sb.ToString();
        }

        [Fact]
        public void AListenerOfPartsChangedReadingTheRowsDuringASearchSeesTheFinalRowsAndChangesNothing()
        {
            TreeCollection<int> plain = Registry();
            plain.Find("tapo");
            TreeCollection<int> t = Registry();
            var seen = new List<string>();
            t.PartsChanged += () => seen.Add(PartsOf(t));
            t.Find("tapo");
            Assert.Equal(PartsOf(plain), PartsOf(t));
            Assert.Equal(new[] { PartsOf(plain) }, seen);
            Assert.True(t.IsOpen("target"));
            Assert.Equal(plain.VisibleRows.Count, t.VisibleRows.Count);
            // and ending the search
            seen.Clear();
            t.Find("");
            Assert.Equal(new[] { PartsOf(t) }, seen);
        }

        [Fact]
        public void EveryHandlerOfAFoldReadsTheFinalTreeAndTheNewLastSource()
        {
            TreeCollection<int> t = Registry();
            var seen = new List<string>();
            string Now(string who) => who + " rows=" + t.VisibleRows.Count + " open=" + t.IsOpen("orbit") + " src=" + t.LastSource + " reason=" + t.LastReason + " v=" + t.Version;
            t.OpenChanged += (k, c) => seen.Add(Now("open"));
            t.PartsChanged += () => seen.Add(Now("parts"));
            int v = t.Version;
            Assert.True(t.Open("orbit", ChangeSource.Agent, ChangeReason.ItemPress));
            string rows = " rows=7 open=True src=Agent reason=ItemPress v=" + (v + 1);
            Assert.Equal(new[] { "open" + rows, "parts" + rows }, seen);
            seen.Clear();
            t.OpenAll();
            // one OpenChanged per branch that opened, every one after the state is final, then one PartsChanged
            Assert.Equal(3, seen.Count);
            Assert.StartsWith("open", seen[0]);
            Assert.StartsWith("open", seen[1]);
            Assert.StartsWith("parts", seen[2]);
            Assert.Equal(seen[0].Substring(4), seen[2].Substring(5));
            Assert.Equal(seen[1].Substring(4), seen[2].Substring(5));
        }

        [Fact]
        public void EveryHandlerOfACheckReadsTheNewLastSourceAndTheFinalTree()
        {
            TreeCollection<int> t = Registry();
            t.Open("orbit");
            var seen = new List<string>();
            string Now(string who) => who + " " + t.StateOf("orbit") + " src=" + t.LastSource + " reason=" + t.LastReason + " v=" + t.Version + " rows=" + t.VisibleRows.Count;
            t.CheckChanged += (k, c) => seen.Add(Now("check"));
            t.PartsChanged += () => seen.Add(Now("parts"));
            int v = t.Version;
            Assert.True(t.Check("apo", true, ChangeSource.Agent, ChangeReason.KeyPress));
            string state = " Some src=Agent reason=KeyPress v=" + (v + 1) + " rows=7";
            Assert.Equal(new[] { "check" + state, "parts" + state }, seen);
            // a check that changes nothing raises only PartsChanged
            seen.Clear();
            Assert.False(t.Check("apo", true, ChangeSource.Keyboard));
            Assert.Single(seen);
            Assert.StartsWith("parts", seen[0]);
            Assert.Contains("src=Agent", seen[0]);
        }

        [Fact]
        public void ADirectMoveOnTheModelHasTheReasonOfItsSourceNotDrag()
        {
            TreeCollection<int> t = Registry();
            var r = new TreeReorder<int>(t);
            var got = new List<ValueChange<int>>();
            r.ValueChanged += (n, c) => got.Add(c);
            Assert.True(r.Model.Move(2, 0, ChangeSource.Agent));
            Assert.Equal(ChangeReason.Unspecified, got[0].Reason);
            Assert.Equal(ChangeSource.Agent, got[0].Source);
            Assert.True(r.Model.MoveBy(0, 1, ChangeSource.Program));
            Assert.Equal(ChangeReason.Programmatic, got[1].Reason);
            Assert.Equal(ChangeReason.Programmatic, r.LastReason);
        }
    }
}
