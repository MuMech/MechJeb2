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
    public class FilePickerModelTests
    {
        // a small disk the host lists: the folders asked for are counted
        private sealed class Disk
        {
            public readonly List<string> Asked = new List<string>();
            public bool Throw;

            private static FileEntry F(string n) => new FileEntry(n, false);
            private static FileEntry D(string n) => new FileEntry(n, true);

            public IEnumerable<FileEntry> List(string folder)
            {
                Asked.Add(folder);
                if (Throw) throw new InvalidOperationException("no access");
                switch (folder)
                {
                    case "ships": return new[] { F("readme.txt"), F("Zed.craft"), D("VAB"), F("alpha.craft"), D("SPH") };
                    case "ships/VAB": return new[] { F("Rocket.craft"), D("Old"), F("notes.txt") };
                    case "ships/VAB/Old": return new[] { F("Ancient.craft") };
                    case "ships/SPH": return new FileEntry[0];
                    default: return null;
                }
            }
        }

        private static FilePickerModel Picker(Disk disk, string filter = ".craft") => new FilePickerModel("ships", disk.List, filter) { Label = "Choose a file" };

        private static string[] Rows(FilePickerModel p) => p.Tree.VisibleRows.Select(r => r.Node.Key).ToArray();

        // ---- the agent's verbs on a picker in a dialog (ControlActions.Picker) ----

        [Fact]
        public void AnAgentSelectsAFileByKeyNameOrRowNumber()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.Null(ControlActions.Picker(p, "select", new[] { "ships/Zed.craft" }));
            Assert.Equal("ships/Zed.craft", p.Selected);
            Assert.Equal(ChangeSource.Agent, p.LastSource);
            Assert.Null(ControlActions.Picker(p, "select", new[] { "alpha.craft" }));
            Assert.Equal("ships/alpha.craft", p.Selected);
            // rows: SPH, VAB, alpha.craft, Zed.craft
            Assert.Null(ControlActions.Picker(p, "select", new[] { "#3" }));
            Assert.Equal("ships/Zed.craft", p.Selected);
        }

        [Fact]
        public void SelectingAFolderOrAnUnknownRowIsAnErrorThatSaysWhatToDo()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.Contains("open it", ControlActions.Picker(p, "select", new[] { "VAB" }));
            Assert.Contains("no item", ControlActions.Picker(p, "select", new[] { "nothing.craft" }));
            Assert.Contains("no item", ControlActions.Picker(p, "select", new[] { "#9" }));
            Assert.Null(p.Selected);
        }

        [Fact]
        public void AnAgentOpensAFolderAndItBecomesTheFolderInUse()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.Null(ControlActions.Picker(p, "open", new[] { "VAB" }));
            Assert.True(p.Tree.IsOpen("ships/VAB"));
            Assert.Equal("ships/VAB", p.Current);
            Assert.Contains("ships/VAB/Rocket.craft", Rows(p));
            Assert.Contains("is a file", ControlActions.Picker(p, "open", new[] { "ships/VAB/Rocket.craft" }));
        }

        [Fact]
        public void AnAgentGoesBackToACrumbByLabelKeyOrNumber()
        {
            FilePickerModel p = Picker(new Disk());
            ControlActions.Picker(p, "open", new[] { "VAB" });
            ControlActions.Picker(p, "open", new[] { "Old" });
            Assert.Equal("ships/VAB/Old", p.Current);
            Assert.Null(ControlActions.Picker(p, "go", new[] { "ships/VAB" }));
            Assert.Equal("ships/VAB", p.Current);
            Assert.Null(ControlActions.Picker(p, "go", new[] { "#0" }));
            Assert.Equal("ships", p.Current);
            Assert.Contains("no item", ControlActions.Picker(p, "go", new[] { "#7" }));
        }

        [Fact]
        public void AGoToThePlaceNowIsNotAnError()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.Null(ControlActions.Picker(p, "go", new[] { "ships" }));
            Assert.Equal("ships", p.Current);
        }

        [Fact]
        public void ADisabledPickerRefusesTheAgentsVerbs()
        {
            bool on = true;
            var p = new FilePickerModel("ships", new Disk().List, ".craft", null, () => on);
            on = false;
            Assert.Equal("the file picker is disabled", ControlActions.Picker(p, "select", new[] { "alpha.craft" }));
            Assert.Null(p.Selected);
        }

        [Fact]
        public void APickerVerbNeedsItsArgumentAndAnUnknownVerbIsAnError()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.Contains("takes a file", ControlActions.Picker(p, "select", null));
            Assert.Contains("takes", ControlActions.Picker(p, "dance", new[] { "x" }));
        }

        [Fact]
        public void TheSummaryNamesTheFolderTheSelectionThePathAndTheRows()
        {
            FilePickerModel p = Picker(new Disk());
            ControlActions.Picker(p, "open", new[] { "VAB" });
            ControlActions.Picker(p, "select", new[] { "Rocket.craft" });
            string s = ControlActions.PickerSummary(p);
            Assert.Contains("folder: ships/VAB", s);
            Assert.Contains("selected: ships/VAB/Rocket.craft", s);
            Assert.Contains("ships/VAB (folder, open)", s);
            Assert.Contains("ships/SPH (folder)", s);
        }

        [Fact]
        public void OnlyTheRootIsListedUntilAFolderOpens()
        {
            var disk = new Disk();
            FilePickerModel p = Picker(disk);
            Assert.Equal(new[] { "ships" }, disk.Asked.ToArray());
            Assert.Equal(1, p.Listings);
            Assert.False(p.IsLoaded("ships/VAB"));
        }

        [Fact]
        public void AFolderIsListedWhenItFirstOpensAndOnlyOnce()
        {
            var disk = new Disk();
            FilePickerModel p = Picker(disk);
            Assert.True(p.Tree.Open("ships/VAB", ChangeSource.Pointer));
            Assert.Equal(2, p.Listings);
            Assert.True(p.IsLoaded("ships/VAB"));
            p.Tree.Close("ships/VAB", ChangeSource.Pointer);
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            Assert.Equal(2, p.Listings);
        }

        [Fact]
        public void AFolderNotListedYetShowsAsOneThatOpensAndItsStandInIsGoneOnceItOpens()
        {
            var disk = new Disk();
            FilePickerModel p = Picker(disk);
            TreeRow<FileEntry> vab = p.Tree.VisibleRows.First(r => r.Node.Key == "ships/VAB");
            Assert.True(vab.Expandable);
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            Assert.DoesNotContain(p.Tree.VisibleRows, r => r.Node.Value.IsPlaceholder);
            Assert.Contains("ships/VAB/Rocket.craft", Rows(p));
        }

        [Fact]
        public void AFolderASavedStateHasOpenIsListedWhenThePickerIsMade()
        {
            var state = new TreeState();
            state.Open.Add("ships/VAB");
            state.Open.Add("ships/VAB/Old");
            var p = new FilePickerModel("ships", new Disk().List, ".craft", state);
            Assert.DoesNotContain(p.Tree.VisibleRows, r => r.Node.Value.IsPlaceholder);
            Assert.Contains("ships/VAB/Rocket.craft", Rows(p));
            Assert.Contains("ships/VAB/Old/Ancient.craft", Rows(p));
        }

        [Fact]
        public void OpenAllListsEveryFolderItOpens()
        {
            FilePickerModel p = Picker(new Disk());
            p.Tree.OpenAll();
            // VAB, VAB/Old and SPH listed; no folder left with its stand-in
            Assert.DoesNotContain(p.Tree.VisibleRows, r => r.Node.Value.IsPlaceholder);
            Assert.True(p.IsLoaded("ships/VAB"));
            Assert.True(p.IsLoaded("ships/SPH"));
            Assert.Contains("ships/VAB/Rocket.craft", Rows(p));
        }

        [Fact]
        public void FoldersComeFirstThenFilesEachByNameWithoutRegardToCase()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.Equal(new[] { "ships/SPH", "ships/VAB", "ships/alpha.craft", "ships/Zed.craft" }, Rows(p));
        }

        [Fact]
        public void TheFilterHidesTheFilesWithAnotherExtensionButNeverAFolder()
        {
            FilePickerModel p = Picker(new Disk(), ".CRAFT");
            Assert.DoesNotContain("ships/readme.txt", Rows(p));
            Assert.Contains("ships/Zed.craft", Rows(p));
            Assert.Contains("ships/VAB", Rows(p));
            Assert.Contains("ships/SPH", Rows(p));
        }

        [Fact]
        public void SeveralExtensionsSeparatedBySemicolonsAllShow()
        {
            FilePickerModel p = Picker(new Disk(), ".craft; .txt");
            Assert.Contains("ships/readme.txt", Rows(p));
            Assert.Contains("ships/alpha.craft", Rows(p));
        }

        [Fact]
        public void AnEmptyFilterShowsEveryFile()
        {
            FilePickerModel p = Picker(new Disk(), "");
            Assert.Contains("ships/readme.txt", Rows(p));
        }

        [Fact]
        public void ChangingTheFilterBuildsTheTreeAgainAndDropsASelectionThatWentWithIt()
        {
            FilePickerModel p = Picker(new Disk(), "");
            p.Select("ships/readme.txt", ChangeSource.Pointer);
            Assert.Equal("ships/readme.txt", p.Selected);
            p.Filter = ".craft";
            Assert.DoesNotContain("ships/readme.txt", Rows(p));
            Assert.Null(p.Selected);
        }

        [Fact]
        public void SelectingAFileSelectsItReportsTheItemPressAndMakesItsFolderTheOneInUse()
        {
            FilePickerModel p = Picker(new Disk());
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            var seen = new List<ValueChange<string>>();
            p.ValueChanged += seen.Add;
            Assert.True(p.Select("ships/VAB/Rocket.craft", ChangeSource.Agent));
            Assert.Equal("ships/VAB/Rocket.craft", p.Selected);
            Assert.Equal("ships/VAB", p.Current);
            Assert.Single(seen);
            Assert.Null(seen[0].Old);
            Assert.Equal(ChangeReason.ItemPress, seen[0].Reason);
            Assert.Equal(ChangeSource.Agent, seen[0].Source);
        }

        [Fact]
        public void SelectingTheSameFileAgainChangesNothing()
        {
            FilePickerModel p = Picker(new Disk());
            p.Select("ships/Zed.craft", ChangeSource.Pointer);
            int raised = 0;
            p.ValueChanged += _ => raised++;
            Assert.False(p.Select("ships/Zed.craft", ChangeSource.Pointer));
            Assert.Equal(0, raised);
        }

        [Fact]
        public void SelectingAFolderOpensItAndSelectsNothing()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.True(p.Select("ships/VAB", ChangeSource.Pointer));
            Assert.True(p.Tree.IsOpen("ships/VAB"));
            Assert.Null(p.Selected);
            Assert.Equal("ships/VAB", p.Current);
        }

        [Fact]
        public void ClosingAFolderThatHoldsTheSelectedFileClearsTheSelection()
        {
            FilePickerModel p = Picker(new Disk());
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            p.Select("ships/VAB/Rocket.craft", ChangeSource.Pointer);
            p.Tree.Close("ships/VAB", ChangeSource.Pointer);
            Assert.Null(p.Selected);
            Assert.Equal("ships", p.Current);
        }

        [Fact]
        public void AFileUnderAClosedFolderIsNotSelectedByAPressAndSelectFileShowsIt()
        {
            FilePickerModel p = Picker(new Disk());
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            p.Tree.Close("ships/VAB", ChangeSource.Pointer);
            // still a loaded node, but its row is hidden: a press (or the agent's select) can't pick it
            Assert.False(p.IsShown("ships/VAB/Rocket.craft"));
            Assert.False(p.Select("ships/VAB/Rocket.craft", ChangeSource.Pointer));
            Assert.Contains("closed folder", ControlActions.Picker(p, "select", new[] { "ships/VAB/Rocket.craft" }));
            Assert.Null(p.Selected);
            // the host's SelectFile opens its folder, which is the one in use, and the row shows
            Assert.True(p.SelectFile("ships/VAB/Rocket.craft", ChangeSource.Program));
            Assert.True(p.Tree.IsOpen("ships/VAB"));
            Assert.Equal("ships/VAB", p.Current);
            Assert.Contains("ships/VAB/Rocket.craft", Rows(p));
        }

        [Fact]
        public void ConfirmWorksOnlyWithAFileSelectedAndRaisesPickedWithItsKey()
        {
            FilePickerModel p = Picker(new Disk());
            var picked = new List<string>();
            p.Picked += (k, s) => picked.Add(k + ":" + s);
            Assert.False(p.CanConfirm);
            Assert.False(p.Confirm(ChangeSource.Pointer));
            p.Select("ships/VAB", ChangeSource.Pointer);
            Assert.False(p.Confirm(ChangeSource.Pointer));
            p.Select("ships/alpha.craft", ChangeSource.Pointer);
            Assert.True(p.CanConfirm);
            Assert.True(p.Confirm(ChangeSource.Agent));
            Assert.Equal(new[] { "ships/alpha.craft:Agent" }, picked.ToArray());
        }

        [Fact]
        public void TheConfirmPartIsDisabledUntilAFileIsSelected()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.True((p.Flags(FilePickerModel.ConfirmSlot, 0) & PartFlags.Disabled) != 0);
            p.Select("ships/alpha.craft", ChangeSource.Pointer);
            Assert.False((p.Flags(FilePickerModel.ConfirmSlot, 0) & PartFlags.Disabled) != 0);
            Assert.True(p.Press(FilePickerModel.ConfirmSlot, 0, ChangeSource.Pointer));
        }

        [Fact]
        public void TheSelectedFilesRowIsOn()
        {
            FilePickerModel p = Picker(new Disk());
            p.Select("ships/alpha.craft", ChangeSource.Pointer);
            int row = p.Tree.RowOf("ships/alpha.craft");
            Assert.True((p.Flags(FilePickerModel.NodeSlot, row) & PartFlags.On) != 0);
            Assert.False((p.Flags(FilePickerModel.NodeSlot, p.Tree.RowOf("ships/Zed.craft")) & PartFlags.On) != 0);
        }

        [Fact]
        public void APressOnARowSelectsAFileAndFoldsAFolder()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.True(p.Press(FilePickerModel.NodeSlot, p.Tree.RowOf("ships/VAB"), ChangeSource.Pointer));
            Assert.True(p.Tree.IsOpen("ships/VAB"));
            Assert.True(p.Press(FilePickerModel.NodeSlot, p.Tree.RowOf("ships/VAB/Rocket.craft"), ChangeSource.Pointer));
            Assert.Equal("ships/VAB/Rocket.craft", p.Selected);
        }

        [Fact]
        public void ThePathIsTheFoldersFromTheRootToTheFolderInUse()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.Equal(new[] { "ships" }, Enumerable.Range(0, p.Path.Count).Select(p.Path.KeyAt).ToArray());
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            p.Tree.Open("ships/VAB/Old", ChangeSource.Pointer);
            Assert.Equal(new[] { "ships", "ships/VAB", "ships/VAB/Old" }, Enumerable.Range(0, p.Path.Count).Select(p.Path.KeyAt).ToArray());
            Assert.Equal("Old", p.Path.LabelAt(2));
            Assert.Equal("ships/VAB/Old", p.Current);
        }

        [Fact]
        public void GoingUpByACrumbMakesThatFolderTheOneInUseAndClosesTheOneBelowIt()
        {
            FilePickerModel p = Picker(new Disk());
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            p.Tree.Open("ships/VAB/Old", ChangeSource.Pointer);
            Assert.True(p.Path.Go(1, ChangeSource.Pointer));
            Assert.Equal("ships/VAB", p.Current);
            Assert.False(p.Tree.IsOpen("ships/VAB/Old"));
            Assert.True(p.Tree.IsOpen("ships/VAB"));
            Assert.Equal("ships/VAB", p.Path.Value);
        }

        [Fact]
        public void GoingUpToTheRootClosesTheFirstFolderOnThePath()
        {
            FilePickerModel p = Picker(new Disk());
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            Assert.True(p.Path.Go(0, ChangeSource.Pointer));
            Assert.Equal("ships", p.Current);
            Assert.False(p.Tree.IsOpen("ships/VAB"));
        }

        [Fact]
        public void AFolderWithNothingToShowHasNoChevron()
        {
            FilePickerModel p = Picker(new Disk());
            p.Tree.Open("ships/SPH", ChangeSource.Pointer);
            TreeRow<FileEntry> sph = p.Tree.VisibleRows.First(r => r.Node.Key == "ships/SPH");
            Assert.False(sph.Expandable);
        }

        [Fact]
        public void AHostThatThrowsGivesAnEmptyFolderAndSaysWhy()
        {
            var disk = new Disk { Throw = true };
            FilePickerModel p = Picker(disk);
            Assert.Empty(Rows(p));
            Assert.Equal("no access", p.LastError);
        }

        [Fact]
        public void ReloadListsTheRootAgainAndKeepsTheOpenFolders()
        {
            var disk = new Disk();
            FilePickerModel p = Picker(disk);
            p.Tree.Open("ships/VAB", ChangeSource.Pointer);
            disk.Asked.Clear();
            p.Reload();
            Assert.Contains("ships", disk.Asked);
            Assert.Contains("ships/VAB", disk.Asked);
            Assert.True(p.Tree.IsOpen("ships/VAB"));
            Assert.Contains("ships/VAB/Rocket.craft", Rows(p));
        }

        [Fact]
        public void ADisabledPickerRefusesASelectionAConfirmAndAGo()
        {
            bool on = true;
            var disk = new Disk();
            var p = new FilePickerModel("ships", disk.List, ".craft", null, () => on);
            p.Select("ships/alpha.craft", ChangeSource.Pointer);
            on = false;
            Assert.False(p.Select("ships/Zed.craft", ChangeSource.Pointer));
            Assert.False(p.Confirm(ChangeSource.Pointer));
            Assert.False(p.Go("ships/VAB", ChangeSource.Pointer));
            Assert.False(p.SelectFile(null, ChangeSource.Pointer));
        }

        [Fact]
        public void GoOpensAFolderAndMakesItTheOneInUse()
        {
            FilePickerModel p = Picker(new Disk());
            Assert.True(p.Go("ships/VAB", ChangeSource.Agent));
            Assert.True(p.Tree.IsOpen("ships/VAB"));
            Assert.Equal("ships/VAB", p.Current);
            Assert.False(p.Go("ships/none", ChangeSource.Agent));
        }

        [Fact]
        public void TheModelReadsNoKey()
        {
            FilePickerModel p = Picker(new Disk());
            foreach (PartKey k in Enum.GetValues(typeof(PartKey))) Assert.False(p.Key(k, ChangeSource.Keyboard));
        }

        [Fact]
        public void ReadingThePartsAllocatesNothing()
        {
            FilePickerModel p = Picker(new Disk());
            p.Select("ships/alpha.craft", ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int s = 0; s < p.SlotCount; s++)
                {
                    int n = p.ItemCount(s);
                    for (int i = 0; i < n; i++)
                    {
                        p.Flags(s, i);
                        p.LabelOf(s, i);
                    }
                }
                p.Sync();
            });
        }
    }
}
