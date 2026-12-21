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
    /// <summary>
    /// The opt-in extras of the choice models (item 39, group choices): a selection grid, the drop-down's chips, free text and list
    /// states, a virtual list's states, the filter's match modes. Every default stays as it was (ChoiceModelTests, ComboModelTests,
    /// VirtualListModelTests, FuzzyTests).
    /// </summary>
    public class ChoiceExtrasTests
    {
        private static readonly string[] Bodies = { "Sun", "Moho", "Eve", "Gilly", "Kerbin", "Mun", "Minmus", "Duna", "Ike", "Dres", "Jool", "Laythe" };

        // ---- ListStatus ----

        [Fact]
        public void AListStatusIsLoadedByDefaultAndShowsNoText()
        {
            var s = new ListStatus();
            Assert.Equal(ListState.Loaded, s.State);
            Assert.False(s.ShowsStatus);
            Assert.Null(s.ShownText);
        }

        [Fact]
        public void AStateWithNoTextShowsTheViewsTextForIt()
        {
            var s = new ListStatus { DefaultText = st => "view " + st };
            s.Set(ListState.Failed);
            Assert.Equal("view Failed", s.ShownText);
        }

        [Fact]
        public void AStateWithNoTextAndNoViewShowsEnglish()
        {
            var s = new ListStatus();
            s.Set(ListState.Loading);
            Assert.Equal(ListStatus.English(ListState.Loading), s.ShownText);
        }

        [Fact]
        public void ATextOfTheHostWinsOverTheViewsText()
        {
            var s = new ListStatus { DefaultText = st => "view" };
            s.Set(ListState.Empty, "No bodies");
            Assert.Equal("No bodies", s.ShownText);
        }

        [Fact]
        public void SettingTheSameStateAndTextChangesNothing()
        {
            var s = new ListStatus();
            int changes = 0;
            s.Changed += () => changes++;
            s.Set(ListState.Loading, "x");
            Assert.False(s.Set(ListState.Loading, "x"));
            Assert.Equal(1, changes);
            Assert.Equal(1, s.Version);
        }

        // ---- a choice as a grid ----

        private sealed class Grid
        {
            public int Value;
            public int Sets;
            public readonly ChoiceModel Model;

            public Grid(int count, int columns, int value = 0)
            {
                Value = value;
                Model = new ChoiceModel(count, () => Value, i =>
                {
                    Value = i;
                    Sets++;
                }) { Columns = columns };
            }
        }

        [Fact]
        public void ADownKeyOnAGridPicksTheCellBelow()
        {
            var g = new Grid(9, 3, 1);
            Assert.True(g.Model.Key(PartKey.Down, ChangeSource.Keyboard));
            Assert.Equal(4, g.Value);
            Assert.Equal(4, g.Model.Highlight);
        }

        [Fact]
        public void AnUpKeyOnAGridPicksTheCellAbove()
        {
            var g = new Grid(9, 3, 7);
            Assert.True(g.Model.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Equal(4, g.Value);
        }

        [Fact]
        public void ARightKeyOnAGridDoesNotWrapToTheNextRow()
        {
            var g = new Grid(9, 3, 2);
            Assert.False(g.Model.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(2, g.Value);
            Assert.Equal(0, g.Sets);
        }

        [Fact]
        public void AGridsHomeAndEndGoToTheEndsOfTheRow()
        {
            var g = new Grid(9, 3, 4);
            Assert.True(g.Model.Key(PartKey.Home, ChangeSource.Keyboard));
            Assert.Equal(3, g.Value);
            Assert.True(g.Model.Key(PartKey.End, ChangeSource.Keyboard));
            Assert.Equal(5, g.Value);
        }

        [Fact]
        public void AMoveOnAGridThatReachesAnotherCellPicksItOnce()
        {
            var g = new Grid(9, 3, 0);
            g.Model.Key(PartKey.Down, ChangeSource.Keyboard);
            Assert.Equal(1, g.Sets);
            Assert.Equal(ChangeReason.ListNavigation, g.Model.LastReason);
        }

        [Fact]
        public void EnterOnAGridPicksTheHighlightedCell()
        {
            var g = new Grid(9, 3, 0);
            g.Model.Key(PartKey.Down, ChangeSource.Keyboard);
            g.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            g.Model.Key(PartKey.Enter, ChangeSource.Keyboard);
            Assert.Equal(4, g.Value);
            Assert.Equal(ChangeReason.Enter, g.Model.LastReason);
        }

        [Fact]
        public void AChoiceWithNoColumnsKeepsItsRadioKeys()
        {
            var g = new Grid(9, 0, 8);
            Assert.True(g.Model.Key(PartKey.Right, ChangeSource.Keyboard));
            Assert.Equal(0, g.Value);
            Assert.DoesNotContain(PartKey.Down, g.Model.Slot(ChoiceModel.ItemSlot).Keys);
        }

        [Fact]
        public void AGridsItemsTakeTheFourArrows()
        {
            var g = new Grid(9, 3);
            Assert.Contains(PartKey.Down, g.Model.Slot(ChoiceModel.ItemSlot).Keys);
            Assert.Contains(PartKey.Up, g.Model.Slot(ChoiceModel.ItemSlot).Keys);
        }

        [Fact]
        public void AGridKeyAllocatesNothing()
        {
            var g = new Grid(9, 3, 4);
            g.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                g.Model.Key(PartKey.Down, ChangeSource.Keyboard);
                g.Model.Key(PartKey.Left, ChangeSource.Keyboard);
                g.Model.Key(PartKey.Up, ChangeSource.Keyboard);
                g.Model.Key(PartKey.Right, ChangeSource.Keyboard);
            });
        }

        // ---- the filter's match modes ----

        private static int[] Found(FuzzyFilter f) => f.Results.Select(r => r.Index).ToArray();

        [Fact]
        public void ContainsKeepsTheItemsThatHoldTheQueryAsWrittenAnywhere()
        {
            var f = new FuzzyFilter(Bodies) { Mode = FilterMatch.Contains };
            f.Apply("un");
            // Sun, Mun, Duna: the same place in each, so the shorter text first, then the items' own order
            Assert.Equal(new[] { 0, 5, 7 }, Found(f));
        }

        [Fact]
        public void ContainsDoesNotMatchLettersThatAreNotNextToEachOther()
        {
            var f = new FuzzyFilter(Bodies) { Mode = FilterMatch.Contains };
            f.Apply("mn");
            Assert.Empty(f.Results);
            var fuzzy = new FuzzyFilter(Bodies);
            fuzzy.Apply("mn");
            Assert.NotEmpty(fuzzy.Results);
        }

        [Fact]
        public void ContainsRanksAnEarlierMatchFirst()
        {
            var f = new FuzzyFilter(new[] { "Kerbin", "Binary", "Albin" }) { Mode = FilterMatch.Contains };
            f.Apply("bin");
            // Binary at 0, Albin at 2, Kerbin at 3
            Assert.Equal(new[] { 1, 2, 0 }, Found(f));
        }

        [Fact]
        public void StartsWithKeepsOnlyTheItemsThatBeginWithTheQuery()
        {
            var f = new FuzzyFilter(Bodies) { Mode = FilterMatch.StartsWith };
            f.Apply("m");
            // the shorter text first, then the items' own order
            Assert.Equal(new[] { 5, 1, 6 }, Found(f));
        }

        [Fact]
        public void TheMatchIgnoresCase()
        {
            var f = new FuzzyFilter(Bodies) { Mode = FilterMatch.StartsWith };
            f.Apply("KER");
            Assert.Equal(new[] { 4 }, Found(f));
        }

        [Fact]
        public void TheKeyIsMatchedToo()
        {
            var f = new FuzzyFilter(new[] { "Terre", "Mars" }, new[] { "Kerbin", null }) { Mode = FilterMatch.StartsWith };
            f.Apply("ker");
            Assert.Equal(new[] { 0 }, Found(f));
            Assert.True(f.Results[0].ByKey);
        }

        [Fact]
        public void ChangingTheModeFiltersAgainForTheSameQuery()
        {
            var f = new FuzzyFilter(Bodies);
            f.Apply("mn");
            int fuzzy = f.Results.Count;
            f.Mode = FilterMatch.Contains;
            Assert.True(f.Apply("mn"));
            Assert.True(f.Results.Count < fuzzy);
        }

        [Fact]
        public void APlainMatchHighlightsTheTextItFound()
        {
            var f = new FuzzyFilter(Bodies) { Mode = FilterMatch.Contains };
            f.Apply("un");
            var ranges = new List<TextRange>();
            f.Highlight(f.Results[0], ranges);
            Assert.Single(ranges);
            Assert.Equal(1, ranges[0].Start);
            Assert.Equal(2, ranges[0].Length);
        }

        // ---- the drop-down's chips ----

        private sealed class Multi
        {
            public int Value;
            public int Sets;
            public readonly ComboModel Model;
            public int Changes;
            public readonly List<ValueChange<int>> Values = new List<ValueChange<int>>();

            public Multi(bool filterable = false)
            {
                Model = new ComboModel(() => Value, (i, s) =>
                {
                    Value = i;
                    Sets++;
                }) { Filterable = filterable, MultiSelect = true };
                Model.SetItems(Bodies);
                Model.SelectionChanged += () => Changes++;
                Model.ValueChanged += c => Values.Add(c);
            }

            public int[] Chosen => Enumerable.Range(0, Model.ChipCount).Select(Model.ChipItem).ToArray();
        }

        [Fact]
        public void AMultiSelectKeepsItsChoicesByKeyWhenTheEntriesComeInAnotherOrder()
        {
            var m = new Multi();
            m.Model.ToggleItem(4, ChangeSource.Program);
            m.Model.ToggleItem(1, ChangeSource.Program);
            string[] reversed = Bodies.Reverse().ToArray();
            m.Model.SetItems(reversed);
            Assert.Equal(new[] { Array.IndexOf(reversed, "Kerbin"), Array.IndexOf(reversed, "Moho") }, m.Chosen);
            Assert.Equal("Kerbin", m.Model.LabelOf(ComboModel.ChipSlot, 0));
        }

        [Fact]
        public void AMultiSelectKeepsItsChoicesByKeyBeforeLabelsWhenItHasKeys()
        {
            var m = new Multi();
            string[] keys = Bodies.Select(b => b.ToLowerInvariant()).ToArray();
            m.Model.SetItems(Bodies, keys);
            m.Model.ToggleItem(4, ChangeSource.Program);
            // another language: the labels change, the keys stay
            m.Model.SetItems(Bodies.Select(b => b + "!").ToArray(), keys);
            Assert.Equal(new[] { 4 }, m.Chosen);
        }

        [Fact]
        public void AMultiSelectDropsAChoiceNoEntryHasAnymore()
        {
            var m = new Multi();
            m.Model.ToggleItem(4, ChangeSource.Program);
            m.Model.ToggleItem(1, ChangeSource.Program);
            m.Model.SetItems(Bodies.Where(b => b != "Kerbin").ToArray());
            Assert.Equal(1, m.Model.ChipCount);
            Assert.Equal("Moho", m.Model.LabelOf(ComboModel.ChipSlot, 0));
        }

        [Fact]
        public void APickInAMultiSelectDropDownTurnsTheEntryOnAndKeepsTheListOpen()
        {
            var m = new Multi();
            m.Model.Open();
            Assert.True(m.Model.PickRow(2, ChangeSource.Pointer));
            Assert.True(m.Model.IsOpen);
            Assert.Equal(new[] { 2 }, m.Chosen);
        }

        [Fact]
        public void APickOfAnEntryThatIsOnTurnsItOff()
        {
            var m = new Multi();
            m.Model.Open();
            m.Model.PickRow(2, ChangeSource.Pointer);
            m.Model.PickRow(2, ChangeSource.Pointer);
            Assert.Empty(m.Chosen);
            Assert.True(m.Model.IsOpen);
        }

        [Fact]
        public void TheChipsComeInTheOrderTheEntriesWereChosen()
        {
            var m = new Multi();
            m.Model.Open();
            m.Model.PickRow(5, ChangeSource.Pointer);
            m.Model.PickRow(1, ChangeSource.Pointer);
            m.Model.PickRow(9, ChangeSource.Pointer);
            Assert.Equal(new[] { 5, 1, 9 }, m.Chosen);
            Assert.Equal(3, m.Model.ChipCount);
            Assert.Equal(1, m.Model.ChipItem(1));
        }

        [Fact]
        public void EnterTurnsTheHighlightedEntryOnAndKeepsTheListOpen()
        {
            var m = new Multi();
            m.Model.Open();
            m.Model.Handle(ScopeKeys.Down, ChangeSource.Keyboard);
            Assert.True(m.Model.Handle(ScopeKeys.Enter, ChangeSource.Keyboard));
            Assert.True(m.Model.IsOpen);
            Assert.Equal(new[] { 1 }, m.Chosen);
            Assert.Equal(ChangeReason.Enter, m.Model.LastReason);
            Assert.Equal(ChangeSource.Keyboard, m.Model.LastSource);
        }

        [Fact]
        public void APickNeverCallsTheSetterOfTheSingleValue()
        {
            var m = new Multi();
            m.Model.Open();
            m.Model.PickRow(2, ChangeSource.Pointer);
            Assert.Equal(0, m.Sets);
            Assert.Empty(m.Values);
        }

        [Fact]
        public void APickReportsTheSelectionChangeOnce()
        {
            var m = new Multi();
            m.Model.Open();
            m.Model.PickRow(2, ChangeSource.Pointer);
            Assert.Equal(1, m.Changes);
        }

        [Fact]
        public void BackspaceInAnEmptyFilterRemovesTheLastChip()
        {
            var m = new Multi(true);
            m.Model.Open();
            m.Model.PickRow(2, ChangeSource.Pointer);
            m.Model.PickRow(5, ChangeSource.Pointer);
            Assert.True(m.Model.Handle(ScopeKeys.Backspace, ChangeSource.Keyboard));
            Assert.Equal(new[] { 2 }, m.Chosen);
            Assert.True(m.Model.IsOpen);
        }

        [Fact]
        public void BackspaceWithTextInTheFilterRemovesNoChip()
        {
            var m = new Multi(true);
            m.Model.Open();
            m.Model.PickRow(2, ChangeSource.Pointer);
            m.Model.SetFilter("mu");
            Assert.False(m.Model.Handle(ScopeKeys.Backspace, ChangeSource.Keyboard));
            Assert.Equal(new[] { 2 }, m.Chosen);
        }

        [Fact]
        public void BackspaceWithNoChipDoesNothing()
        {
            var m = new Multi(true);
            m.Model.Open();
            Assert.False(m.Model.Handle(ScopeKeys.Backspace, ChangeSource.Keyboard));
        }

        [Fact]
        public void BackspaceAsAPartKeyRemovesTheLastChipToo()
        {
            var m = new Multi(true);
            m.Model.Open();
            m.Model.PickRow(2, ChangeSource.Pointer);
            Assert.True(m.Model.Key(PartKey.Backspace, ChangeSource.Agent));
            Assert.Empty(m.Chosen);
        }

        [Fact]
        public void AClosedDropDownTakesNoBackspace()
        {
            var m = new Multi(true);
            m.Model.ToggleItem(2, ChangeSource.Agent);
            Assert.False(m.Model.Handle(ScopeKeys.Backspace, ChangeSource.Keyboard));
            Assert.Equal(new[] { 2 }, m.Chosen);
        }

        [Fact]
        public void APressOnAChipRemovesIt()
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            m.Model.ToggleItem(5, ChangeSource.Agent);
            Assert.True(m.Model.Press(ComboModel.ChipSlot, 0, ChangeSource.Pointer));
            Assert.Equal(new[] { 5 }, m.Chosen);
            Assert.False(m.Model.Press(ComboModel.ChipSlot, 4, ChangeSource.Pointer));
        }

        [Fact]
        public void AChipPressRecordsItsSourceAndTheReasonItemPress()
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            m.Model.RemoveChip(0, ChangeSource.Pointer);
            Assert.Equal(ChangeSource.Pointer, m.Model.LastSource);
            Assert.Equal(ChangeReason.ItemPress, m.Model.LastReason);
        }

        [Fact]
        public void OpeningHighlightsTheFirstEntryChosen()
        {
            var m = new Multi();
            m.Model.ToggleItem(7, ChangeSource.Agent);
            m.Model.ToggleItem(3, ChangeSource.Agent);
            m.Model.Open();
            Assert.Equal(7, m.Model.HighlightedItem);
        }

        [Fact]
        public void NewItemsDropTheChipsOfEntriesThatAreGone()
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            m.Model.ToggleItem(9, ChangeSource.Agent);
            // the entry that is still there keeps its chip (by its label), the one that is not drops it
            m.Model.SetItems(new[] { "a", "b", "Eve" });
            Assert.Equal(new[] { 2 }, m.Chosen);
            m.Model.SetItems(new[] { "a", "b", "c" });
            Assert.Empty(m.Chosen);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AMultiSelectKeepsItsChoicesWhileItsRowsAreLoadingInEitherHandoverOrder(bool itemsFirst)
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            m.Model.ToggleItem(9, ChangeSource.Agent);
            int changes = m.Changes;
            // an empty array while the rows are fetched removes no choice
            m.Model.State = ListState.Loading;
            m.Model.SetItems(new string[0]);
            Assert.Equal(2, m.Model.Selection.KeyCount);
            Assert.Equal(changes, m.Changes);
            // the chips show their keys meanwhile
            Assert.Equal("Eve", m.Model.ChipText(0));
            Assert.Equal(-1, m.Model.ChipItem(0));
            // the host's handover: its entries and Loaded, in either order (the view gives the array at its next sync, after the state)
            if (itemsFirst)
            {
                m.Model.SetItems(Bodies);
                m.Model.State = ListState.Loaded;
            }
            else
            {
                m.Model.State = ListState.Loaded;
                Assert.Equal(2, m.Model.Selection.KeyCount);
                m.Model.SetItems(Bodies);
            }
            Assert.Equal(new[] { 2, 9 }, m.Chosen);
            Assert.Equal(changes, m.Changes);
            // an array given while loaded drops the choice of an entry that is gone, as before
            m.Model.SetItems(new[] { "a", "b", "Eve" });
            Assert.Equal(new[] { 2 }, m.Chosen);
        }

        [Fact]
        public void AChipWhoseEntryIsNotListedYetIsRemovedByItsPress()
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            m.Model.State = ListState.Loading;
            m.Model.SetItems(new string[0]);
            Assert.True(m.Model.RemoveChip(0, ChangeSource.Pointer));
            Assert.Equal(0, m.Model.Selection.KeyCount);
        }

        [Fact]
        public void ADisabledMultiSelectRefusesPicksAndChipPresses()
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            m.Model.EnabledWhen = () => false;
            Assert.False(m.Model.ToggleItem(3, ChangeSource.Agent));
            Assert.False(m.Model.RemoveChip(0, ChangeSource.Agent));
            Assert.Equal(new[] { 2 }, m.Chosen);
        }

        [Fact]
        public void AMultiSelectsPartsHaveAChipPerEntryChosenAndACheckOnItsRows()
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            m.Model.ToggleItem(5, ChangeSource.Agent);
            m.Model.Open();
            var parts = new List<PartDescription>();
            m.Model.Describe(parts);
            string[] chips = parts.Where(p => p.Name.StartsWith("chip.")).Select(p => p.Label).ToArray();
            Assert.Equal(new[] { "Eve", "Mun" }, chips);
            Assert.Equal(PartFlags.On, parts.Single(p => p.Name == "option.2").Flags & PartFlags.On);
            Assert.Equal(PartFlags.None, parts.Single(p => p.Name == "option.3").Flags & PartFlags.On);
        }

        [Fact]
        public void AClosedDropDownIsBusyWhileLoadingAndInvalidWhenFailed()
        {
            var c = new ComboModel(() => 0, (i, s) => { });
            c.SetItems(Bodies);
            c.Sync();
            PartFlags Button() => ((IPartProps)c).Flags(ComboModel.ButtonSlot, 0);
            Assert.Equal(PartFlags.None, Button() & (PartFlags.Busy | PartFlags.Invalid));

            // a state change moves the parts' version itself (its rows are rebuilt), so a binder repaints before the next Sync
            int v = c.PartsVersion;
            c.State = ListState.Loading;
            Assert.NotEqual(v, c.PartsVersion);
            Assert.False(c.Sync());
            Assert.Equal(PartFlags.Busy, Button() & (PartFlags.Busy | PartFlags.Invalid));

            v = c.PartsVersion;
            c.State = ListState.Failed;
            Assert.NotEqual(v, c.PartsVersion);
            Assert.False(c.Sync());
            Assert.Equal(PartFlags.Invalid, Button() & (PartFlags.Busy | PartFlags.Invalid));

            v = c.PartsVersion;
            c.State = ListState.Loaded;
            Assert.NotEqual(v, c.PartsVersion);
            Assert.False(c.Sync());
            Assert.Equal(PartFlags.None, Button() & (PartFlags.Busy | PartFlags.Invalid));
        }

        [Fact]
        public void ADropDownWithoutMultiSelectHasNoChips()
        {
            var c = new ComboModel(() => 0, (i, s) => { });
            c.SetItems(Bodies);
            Assert.Equal(0, ((IPartProps)c).ItemCount(ComboModel.ChipSlot));
            Assert.Equal(0, c.ChipCount);
            Assert.Null(c.Selection);
        }

        [Fact]
        public void ThePartsVersionMovesWhenAChipIsAdded()
        {
            var m = new Multi();
            int before = m.Model.PartsVersion;
            m.Model.ToggleItem(2, ChangeSource.Agent);
            Assert.NotEqual(before, m.Model.PartsVersion);
        }

        [Fact]
        public void AChipPartIsAButton()
        {
            var m = new Multi();
            m.Model.ToggleItem(2, ChangeSource.Agent);
            var parts = new List<PartDescription>();
            m.Model.Describe(parts);
            PartDescription chip = parts.Single(p => p.Name == "chip.0");
            Assert.Equal(PartRole.Button, chip.Role);
        }

        [Fact]
        public void APickAndABackspaceAllocateNothing()
        {
            var m = new Multi(true);
            m.Model.Open();
            m.Model.PickRow(2, ChangeSource.Pointer);
            m.Model.PickRow(2, ChangeSource.Pointer);
            m.Model.PickRow(3, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                m.Model.PickRow(2, ChangeSource.Pointer);
                m.Model.Handle(ScopeKeys.Backspace, ChangeSource.Keyboard);
                m.Model.Handle(ScopeKeys.Down, ChangeSource.Keyboard);
                m.Model.Handle(ScopeKeys.Enter, ChangeSource.Keyboard);
            });
        }

        // ---- free text ----

        private sealed class Free
        {
            public string Text = "";
            public int Sets;
            public readonly ComboModel Model;
            public readonly List<ValueChange<string>> Changes = new List<ValueChange<string>>();

            public Free(FilterMatch match = FilterMatch.Contains)
            {
                Model = new ComboModel(() => 0, (i, s) => { }) { FreeText = true, Match = match };
                Model.UseText(() => Text, (t, s) =>
                {
                    Text = t;
                    Sets++;
                });
                Model.SetItems(Bodies);
                Model.TextChanged += c => Changes.Add(c);
            }
        }

        [Fact]
        public void TheTypedTextIsTheValueOnEnterWhetherItMatchesOrNot()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("Kerbolus");
            Assert.True(f.Model.Handle(ScopeKeys.Enter, ChangeSource.Keyboard));
            Assert.Equal("Kerbolus", f.Text);
            Assert.False(f.Model.IsOpen);
        }

        [Fact]
        public void ATypedTextThatMatchesAnEntryIsStillTheTypedText()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("kerb");
            f.Model.Handle(ScopeKeys.Enter, ChangeSource.Keyboard);
            Assert.Equal("kerb", f.Text);
        }

        [Fact]
        public void TheSuggestionsAreTheEntriesThatPassTheFilter()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("un");
            Assert.Equal(3, f.Model.EntryCount);
            Assert.Equal(new[] { 0, 5, 7 }, Enumerable.Range(0, f.Model.RowCount).Select(r => f.Model.ItemAt(r)).ToArray());
        }

        [Fact]
        public void NoSuggestionIsHighlightedWhileTyping()
        {
            var f = new Free();
            f.Model.Open();
            Assert.Equal(-1, f.Model.Highlight);
            f.Model.SetFilter("un");
            Assert.Equal(-1, f.Model.Highlight);
        }

        [Fact]
        public void AnArrowMovesToASuggestionAndEnterCommitsItsLabel()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("un");
            f.Model.Handle(ScopeKeys.Down, ChangeSource.Keyboard);
            f.Model.Handle(ScopeKeys.Down, ChangeSource.Keyboard);
            f.Model.Handle(ScopeKeys.Enter, ChangeSource.Keyboard);
            Assert.Equal("Mun", f.Text);
        }

        [Fact]
        public void AClickOnASuggestionCommitsItsLabelAndCloses()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("un");
            Assert.True(f.Model.PickRow(2, ChangeSource.Pointer));
            Assert.Equal("Duna", f.Text);
            Assert.False(f.Model.IsOpen);
            Assert.Equal(ChangeReason.ItemPress, f.Model.LastReason);
        }

        [Fact]
        public void LeavingTheFieldByAPressOutsideCommitsTheTypedText()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("Zoo");
            f.Model.Close(CloseReason.OutsidePress, ChangeSource.Pointer);
            Assert.Equal("Zoo", f.Text);
            Assert.False(f.Model.IsOpen);
        }

        [Fact]
        public void LeavingTheFieldByLosingFocusCommitsTheTypedTextWithTheReasonFocusOut()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("Zoo");
            f.Model.Close(CloseReason.FocusOut, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.FocusOut, f.Changes.Single().Reason);
        }

        [Fact]
        public void EscapeDropsTheDraft()
        {
            var f = new Free();
            f.Text = "Kerbin";
            f.Model.Open();
            f.Model.SetFilter("Zoo");
            f.Model.Handle(ScopeKeys.Escape, ChangeSource.Keyboard);
            Assert.Equal("Kerbin", f.Text);
            Assert.Equal(0, f.Sets);
            Assert.False(f.Model.IsOpen);
        }

        [Fact]
        public void ACloseByTheProgramDropsTheDraft()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("Zoo");
            f.Model.Close();
            Assert.Equal(0, f.Sets);
        }

        [Fact]
        public void CommittingTheTextThatIsThereAlreadyCallsNothing()
        {
            var f = new Free();
            f.Text = "Mun";
            f.Model.Open();
            f.Model.SetFilter("Mun");
            f.Model.Handle(ScopeKeys.Enter, ChangeSource.Keyboard);
            Assert.Equal(0, f.Sets);
            Assert.Empty(f.Changes);
            Assert.False(f.Model.IsOpen);
        }

        [Fact]
        public void ACommitReportsTheOldAndNewTextWithItsSourceAndReason()
        {
            var f = new Free();
            f.Text = "Mun";
            f.Model.Open();
            f.Model.SetFilter("Ike");
            f.Model.Handle(ScopeKeys.Enter, ChangeSource.Keyboard);
            ValueChange<string> c = f.Changes.Single();
            Assert.Equal("Mun", c.Old);
            Assert.Equal("Ike", c.New);
            Assert.Equal(ChangeSource.Keyboard, c.Source);
            Assert.Equal(ChangeReason.Enter, c.Reason);
        }

        [Fact]
        public void TheDraftStartsAsTheTextAndFollowsTheTyping()
        {
            var f = new Free();
            f.Text = "Mun";
            f.Model.Open();
            Assert.Equal("Mun", f.Model.Draft);
            f.Model.SetFilter("Mu");
            Assert.Equal("Mu", f.Model.Draft);
            f.Model.Close();
            Assert.Equal("Mun", f.Model.Draft);
        }

        [Fact]
        public void OpeningShowsEverySuggestionWhateverTheTextIs()
        {
            var f = new Free();
            f.Text = "Mun";
            f.Model.Open();
            Assert.Equal(Bodies.Length, f.Model.EntryCount);
        }

        [Fact]
        public void ATextThatMatchesNothingIsNotInvalid()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("zzzz");
            Assert.False(f.Model.NoMatch);
            Assert.Equal(PartFlags.None, f.Model.Flags(ComboModel.FilterSlot, 0) & PartFlags.Invalid);
        }

        [Fact]
        public void StartsWithSuggestsOnlyEntriesThatBeginWithTheText()
        {
            var f = new Free(FilterMatch.StartsWith);
            f.Model.Open();
            f.Model.SetFilter("m");
            Assert.Equal(3, f.Model.EntryCount);
        }

        [Fact]
        public void FuzzyIsTheDefaultMatch()
        {
            var c = new ComboModel(() => 0, (i, s) => { });
            Assert.Equal(FilterMatch.Fuzzy, c.Match);
        }

        [Fact]
        public void FreeTextMakesTheListFilterable()
        {
            var c = new ComboModel(() => 0, (i, s) => { }) { FreeText = true };
            Assert.True(c.Filterable);
        }

        [Fact]
        public void FreeTextAndMultiSelectExcludeEachOther()
        {
            var multi = new ComboModel(() => 0, (i, s) => { }) { MultiSelect = true };
            Assert.Throws<InvalidOperationException>(() => multi.FreeText = true);
            var free = new ComboModel(() => 0, (i, s) => { }) { FreeText = true };
            Assert.Throws<InvalidOperationException>(() => free.MultiSelect = true);
        }

        [Fact]
        public void AFreeTextWithNoHostTextCommitsNothing()
        {
            var c = new ComboModel(() => 0, (i, s) => { }) { FreeText = true };
            c.SetItems(Bodies);
            c.Open();
            c.SetFilter("x");
            Assert.False(c.Handle(ScopeKeys.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void AFreeTextKeystrokeAllocatesNothing()
        {
            var f = new Free();
            f.Model.Open();
            f.Model.SetFilter("un");
            f.Model.Handle(ScopeKeys.Down, ChangeSource.Keyboard);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                f.Model.Handle(ScopeKeys.Down, ChangeSource.Keyboard);
                f.Model.Handle(ScopeKeys.Up, ChangeSource.Keyboard);
            });
        }

        // ---- list state of the drop-down ----

        private static ComboModel Plain()
        {
            int v = 1;
            var c = new ComboModel(() => v, (i, s) => v = i) { Label = "Body" };
            c.SetItems(Bodies);
            return c;
        }

        [Fact]
        public void ADropDownIsLoadedByDefaultAndHasNoStatusPart()
        {
            ComboModel c = Plain();
            c.Open();
            Assert.Equal(ListState.Loaded, c.State);
            Assert.Equal(0, ((IPartProps)c).ItemCount(ComboModel.StatusSlot));
        }

        [Theory]
        [InlineData(ListState.Loading)]
        [InlineData(ListState.Failed)]
        [InlineData(ListState.Empty)]
        public void AnOpenListThatIsNotLoadedHasNoRowsAndOneStatusRow(ListState state)
        {
            ComboModel c = Plain();
            c.Open();
            c.State = state;
            Assert.Equal(0, c.RowCount);
            Assert.Equal(1, ((IPartProps)c).ItemCount(ComboModel.StatusSlot));
            Assert.Equal(-1, c.Highlight);
        }

        [Fact]
        public void APickWhileLoadingDoesNothing()
        {
            ComboModel c = Plain();
            c.Open();
            c.State = ListState.Loading;
            Assert.False(c.Handle(ScopeKeys.Enter, ChangeSource.Keyboard));
            Assert.False(c.PickRow(0, ChangeSource.Pointer));
            Assert.True(c.IsOpen);
        }

        [Fact]
        public void TheRowsComeBackWhenTheListIsLoaded()
        {
            ComboModel c = Plain();
            c.Open();
            c.State = ListState.Loading;
            c.State = ListState.Loaded;
            Assert.Equal(Bodies.Length, c.RowCount);
            Assert.Equal(1, c.HighlightedItem);
            Assert.Equal(0, ((IPartProps)c).ItemCount(ComboModel.StatusSlot));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ALoadingListStaysOpenWhenItsRowsArriveInEitherOrder(bool itemsFirst)
        {
            int v = 1;
            var c = new ComboModel(() => v, (i, s) => v = i) { Label = "Body", Filterable = true };
            c.SetItems(new string[0]);
            c.Open();
            c.State = ListState.Loading;
            Assert.True(c.FillsInPlace);
            if (itemsFirst)
            {
                c.SetItems(Bodies);
                Assert.True(c.IsOpen);
                c.State = ListState.Loaded;
            }
            else
            {
                c.State = ListState.Loaded;
                c.SetItems(Bodies);
            }
            Assert.True(c.IsOpen);
            Assert.Equal(Bodies.Length, c.RowCount);
            Assert.Equal(1, c.HighlightedItem);
            Assert.False(c.FillsInPlace);
            // the rows came: a later array closes the list as before
            c.SetItems(new[] { "Sun", "Moho" });
            Assert.False(c.IsOpen);
        }

        [Fact]
        public void ALoadingListKeepsWhatWasTypedWhenItsRowsArrive()
        {
            int v = 0;
            var c = new ComboModel(() => v, (i, s) => v = i) { Label = "Body", Filterable = true };
            c.SetItems(new string[0]);
            c.Open();
            c.State = ListState.Loading;
            c.SetFilter("du");
            c.SetItems(Bodies);
            c.State = ListState.Loaded;
            Assert.True(c.IsOpen);
            Assert.Equal("du", c.Filter);
            Assert.Equal(1, c.RowCount);
        }

        [Fact]
        public void ALoadedOpenListStillClosesOnNewItems()
        {
            ComboModel c = Plain();
            c.Open();
            Assert.False(c.FillsInPlace);
            c.SetItems(new[] { "Sun", "Moho" });
            Assert.False(c.IsOpen);
        }

        [Fact]
        public void TheStateChangeRaisesTheRowsChange()
        {
            ComboModel c = Plain();
            c.Open();
            int version = c.RowsVersion;
            int raised = 0;
            c.RowsChanged += () => raised++;
            c.State = ListState.Failed;
            Assert.NotEqual(version, c.RowsVersion);
            Assert.True(raised >= 1);
        }

        [Fact]
        public void ALoadingListOpensWithTheStatusRowAndNoRows()
        {
            ComboModel c = Plain();
            c.State = ListState.Loading;
            c.Open();
            Assert.True(c.IsOpen);
            Assert.Equal(0, c.RowCount);
            Assert.Equal("Loading...", c.ShownStatusText);
        }

        [Fact]
        public void TheStatusRowSaysWhatTheHostSaid()
        {
            ComboModel c = Plain();
            c.Open();
            c.State = ListState.Failed;
            c.StatusText = "Server down";
            var parts = new List<PartDescription>();
            c.Describe(parts);
            PartDescription status = parts.Single(p => p.Name == "status");
            Assert.Equal("Server down", status.Label);
            Assert.Equal(PartRole.Status, status.Role);
        }

        [Fact]
        public void AFailedStatusRowIsInvalidAndALoadingOneIsNot()
        {
            ComboModel c = Plain();
            c.Open();
            c.State = ListState.Loading;
            Assert.Equal(PartFlags.None, c.Flags(ComboModel.StatusSlot, 0) & PartFlags.Invalid);
            c.State = ListState.Failed;
            Assert.Equal(PartFlags.Invalid, c.Flags(ComboModel.StatusSlot, 0) & PartFlags.Invalid);
        }

        [Fact]
        public void TheViewsTextShowsWhenTheHostGaveNone()
        {
            ComboModel c = Plain();
            c.DefaultStatusText = s => "view " + s;
            c.State = ListState.Empty;
            Assert.Equal("view Empty", c.ShownStatusText);
        }

        [Fact]
        public void TheFilterNeverMakesAStatusRowANoMatch()
        {
            ComboModel c = Plain();
            c.Filterable = true;
            c.Open();
            c.State = ListState.Loading;
            c.SetFilter("zzz");
            Assert.False(c.NoMatch);
        }

        // ---- the agent ----

        private static CommitTarget<string> GroupTarget(ToggleGroupModel m)
        {
            var path = new CommitPath("W");
            CommitTarget<string> t = path.Target("ToggleGroup", () => m.NamesText, s => m.SetNames(s, ChangeSource.Agent));
            t.Model = m;
            return t;
        }

        [Fact]
        public void AnAgentSeesAToggleGroupAsTogglesWithItsItemsAndWhatIsOn()
        {
            var m = new ToggleGroupModel(3) { Multiple = true, Label = "Filters", ItemLabels = new[] { "Orbit", "Surface", "Target" } };
            m.Toggle(2, ChangeSource.Program);
            ControlInfo c = ControlInfo.Of(GroupTarget(m));
            Assert.Equal("toggles", c.Kind);
            Assert.Equal("Target", c.Value);
            Assert.Equal(new[] { "Orbit", "Surface", "Target" }, c.Items);
            Assert.Equal(new[] { "select", "set" }, c.Actions);
        }

        [Fact]
        public void AnAgentsSelectTurnsAToggleGroupItemOverAsAnAgent()
        {
            var m = new ToggleGroupModel(3) { Multiple = true, Label = "Filters", ItemLabels = new[] { "Orbit", "Surface", "Target" } };
            Assert.Null(ControlActions.Run(GroupTarget(m), "select", new[] { "surface" }));
            Assert.True(m.IsOn(1));
            Assert.Equal(ChangeSource.Agent, m.LastSource);
        }

        [Fact]
        public void AnAgentsSetGivesTheItemsThatAreOn()
        {
            var m = new ToggleGroupModel(3) { Multiple = true, Label = "Filters", ItemLabels = new[] { "Orbit", "Surface", "Target" } };
            Assert.Null(ControlActions.Run(GroupTarget(m), "set", new[] { "Orbit, #2" }));
            Assert.Equal(new[] { 0, 2 }, m.Selection.Keys.OrderBy(k => k).ToArray());
            Assert.NotNull(ControlActions.Run(GroupTarget(m), "set", new[] { "Nowhere" }));
        }

        [Fact]
        public void AnAgentSelectsAnEntryOfAMultiSelectDropDownAndReadsItsChips()
        {
            var path = new CommitPath("W");
            var combo = new ComboModel(() => 0, (i, s) => { }) { Label = "Bodies", MultiSelect = true };
            combo.SetItems(Bodies);
            CommitTarget<int> t = path.Target("ComboBox", () => 0, v => { });
            t.Model = combo;
            Assert.Null(ControlActions.Run(t, "select", new[] { "Mun" }));
            Assert.Null(ControlActions.Run(t, "select", new[] { "Eve" }));
            Assert.Equal("Mun, Eve", ControlInfo.Of(t).Value);
        }

        [Fact]
        public void AnAgentSetsTheTextOfAFreeTextDropDown()
        {
            var f = new Free();
            var path = new CommitPath("W");
            CommitTarget<int> t = path.Target("ComboBox", () => 0, v => { });
            t.Model = f.Model;
            f.Model.Label = "Name";
            Assert.Equal(new[] { "select", "set" }, ControlInfo.Of(t).Actions);
            Assert.Null(ControlActions.Run(t, "set", new[] { "Kerbal Prime" }));
            Assert.Equal("Kerbal Prime", f.Text);
            Assert.Equal(ChangeSource.Agent, f.Changes.Single().Source);
            Assert.Equal("Kerbal Prime", ControlInfo.Of(t).Value);
        }

        // ---- list state of the virtual list ----

        [Fact]
        public void AVirtualListThatIsNotLoadedRendersNoRow()
        {
            var v = new VirtualListModel(100, 20, 100);
            Assert.True(v.RenderedCount > 0);
            v.State = ListState.Loading;
            Assert.Equal(0, v.RenderedCount);
            Assert.True(v.ShowsStatus);
            Assert.Equal(0, v.PoolSize);
        }

        [Fact]
        public void AVirtualListThatLoadsAgainComesBackWhereItWas()
        {
            var v = new VirtualListModel(100, 20, 100);
            v.SetOffset(400);
            v.State = ListState.Loading;
            v.State = ListState.Loaded;
            Assert.Equal(400, v.Offset);
            Assert.Equal(20, v.FirstVisible);
            Assert.True(v.RenderedCount > 0);
        }

        [Fact]
        public void TheVirtualListsStateChangeMovesItsGeometryVersion()
        {
            var v = new VirtualListModel(10, 20, 100);
            int version = v.GeometryVersion;
            v.State = ListState.Failed;
            Assert.NotEqual(version, v.GeometryVersion);
        }

        [Fact]
        public void AVirtualListsStatusTextFollowsTheSameRulesAsTheDropDowns()
        {
            var v = new VirtualListModel(10, 20, 100) { DefaultStatusText = s => "view " + s };
            v.State = ListState.Empty;
            Assert.Equal("view Empty", v.ShownStatusText);
            v.StatusText = "No crafts";
            Assert.Equal("No crafts", v.ShownStatusText);
        }
    }
}
