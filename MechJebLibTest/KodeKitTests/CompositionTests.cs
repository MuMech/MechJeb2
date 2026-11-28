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
    /// <summary>What the models built on ListNav and OpenState add: the shared close reason, OpenChanged and its order.</summary>
    public class CompositionTests
    {
        private static readonly string[] Bodies = { "Kerbin", "Mun", "Minmus", "Duna", "Ike" };

        private static ComboModel Combo(List<string> log, int value = 0)
        {
            var m = new ComboModel(() => value, (i, s) =>
            {
                log.Add("set " + i);
                value = i;
            });
            m.SetItems(Bodies);
            m.OpenChanged += c => log.Add(c.ToString());
            m.Closed += () => log.Add("Closed");
            return m;
        }

        // ---- the drop-down ----

        [Fact]
        public void ADropDownClosedByAnOutsidePressKeepsThatReason()
        {
            var log = new List<string>();
            ComboModel m = Combo(log);
            m.Open(ChangeSource.Pointer);
            m.Close(OpenState.FromDismiss(PopupDismiss.OutsidePress), ChangeSource.Pointer);
            Assert.Equal(CloseReason.OutsidePress, m.LastClose);
            Assert.Equal(new[] { "open (Pointer)", "closed: OutsidePress (Pointer)", "Closed" }, log);
        }

        [Fact]
        public void EscapeClosesTheDropDownWithEscapeAndTheKeysSource()
        {
            var log = new List<string>();
            ComboModel m = Combo(log);
            m.Open();
            m.Key(PartKey.Escape, ChangeSource.Agent);
            Assert.Equal(CloseReason.Escape, m.LastClose);
            Assert.Equal("closed: Escape (Agent)", log[1]);
        }

        [Fact]
        public void APickClosesTheDropDownWithPickedBeforeTheSetterRuns()
        {
            var log = new List<string>();
            ComboModel m = Combo(log);
            m.Open();
            m.PickRow(2, ChangeSource.Pointer);
            Assert.Equal(CloseReason.Picked, m.LastClose);
            Assert.Equal(new[] { "open (Program)", "closed: Picked (Pointer)", "Closed", "set 2" }, log);
        }

        [Fact]
        public void ClosingAClosedDropDownRaisesNothing()
        {
            var log = new List<string>();
            ComboModel m = Combo(log);
            m.Close(CloseReason.Escape, ChangeSource.Keyboard);
            m.Close();
            Assert.Empty(log);
        }

        [Fact]
        public void TheDropDownsCloseWithNoReasonIsTheProgramsClose()
        {
            var log = new List<string>();
            ComboModel m = Combo(log);
            m.Open();
            m.Close();
            Assert.Equal(CloseReason.Program, m.LastClose);
        }

        [Fact]
        public void TheDropDownsRowsAreEmptyWhenOpenChangedReportsTheClose()
        {
            var m = new ComboModel(() => 0, (i, s) => { });
            m.SetItems(Bodies);
            int rows = -1, highlight = 0;
            m.OpenChanged += c =>
            {
                if (c.Open) return;
                rows = m.RowCount;
                highlight = m.Highlight;
            };
            m.Open();
            m.Close();
            Assert.Equal(0, rows);
            Assert.Equal(-1, highlight);
        }

        // ---- the palette ----

        private static PaletteModel Palette(List<string> log)
        {
            var p = new PaletteModel();
            p.OpenChanged += c => log.Add(c.ToString());
            p.Opened += () => log.Add("Opened");
            p.Closed += r => log.Add("Closed " + r);
            return p;
        }

        private static PaletteCommand[] Commands(List<string> log) => new[]
        {
            new PaletteCommand("a", () => "Ascent", "Ascent", s => log.Add("ran a " + s)),
            new PaletteCommand("b", () => "Docking", "Docking", s => log.Add("ran b " + s))
        };

        [Fact]
        public void ThePalettesOpenChangedComesBeforeOpenedAndBeforeClosed()
        {
            var log = new List<string>();
            PaletteModel p = Palette(log);
            p.Open(Commands(log), ChangeSource.Keyboard);
            p.Key(PartKey.Escape, ChangeSource.Keyboard);
            Assert.Equal(new[] { "open (Keyboard)", "Opened", "closed: Escape (Keyboard)", "Closed Escape" }, log);
            Assert.Equal(PaletteClose.Escape, p.LastClose);
        }

        [Fact]
        public void APaletteRunClosesWithPickedAndTheRunsSourceThenRuns()
        {
            var log = new List<string>();
            PaletteModel p = Palette(log);
            p.Open(Commands(log));
            log.Clear();
            p.Enter(ChangeSource.Agent);
            Assert.Equal(new[] { "closed: Picked (Agent)", "Closed Ran", "ran a Agent" }, log);
        }

        [Fact]
        public void OpeningAnOpenPaletteStartsItAgainWithoutAnOpenChange()
        {
            var log = new List<string>();
            PaletteModel p = Palette(log);
            p.Open(Commands(log));
            p.Open(Commands(log));
            Assert.Equal(new[] { "open (Program)", "Opened", "Opened" }, log);
        }

        [Fact]
        public void APaletteOpenedAgainInsideItsCloseReportsTheCloseThenTheOpen()
        {
            var log = new List<string>();
            PaletteModel p = Palette(log);
            p.Open(Commands(log));
            bool again = true;
            p.Closed += r =>
            {
                if (!again) return;
                again = false;
                p.Open(Commands(log), ChangeSource.Program);
            };
            log.Clear();
            p.Close(PaletteClose.OutsidePress);
            Assert.Equal(new[] { "closed: OutsidePress (Pointer)", "Closed OutsidePress", "open (Program)", "Opened" }, log);
            Assert.True(p.IsOpen);
            Assert.Equal(2, p.ResultCount);
        }

        [Fact]
        public void ThePalettesCloseHandlersStillSeeItsResultsWhichAreClearedAfter()
        {
            var p = new PaletteModel();
            p.Open(Commands(new List<string>()));
            int inClosed = -1, inOpenChanged = -1;
            p.OpenChanged += c =>
            {
                if (!c.Open) inOpenChanged = p.ResultCount;
            };
            p.Closed += r => inClosed = p.ResultCount;
            p.Close(PaletteClose.Escape);
            Assert.Equal(2, inOpenChanged);
            Assert.Equal(2, inClosed);
            Assert.Equal(0, p.ResultCount);
            Assert.Equal(-1, p.Highlight);
        }

        [Theory]
        [InlineData(PaletteClose.Ran)]
        [InlineData(PaletteClose.Escape)]
        [InlineData(PaletteClose.OutsidePress)]
        [InlineData(PaletteClose.OwnerClosed)]
        [InlineData(PaletteClose.SceneChange)]
        [InlineData(PaletteClose.Program)]
        public void EveryPaletteReasonComesBackFromTheSharedOne(PaletteClose r)
        {
            var p = new PaletteModel();
            p.Open(Commands(new List<string>()));
            p.Close(r);
            Assert.Equal(r, p.LastClose);
        }

        // ---- the menu ----

        private static MenuEntry[] Entries(List<string> log) => new[] { MenuEntry.Item("Copy", s => log.Add("ran " + s)) };

        [Fact]
        public void TheMenusOpenChangedComesBeforeOpenedAndBeforeClosed()
        {
            var log = new List<string>();
            var m = new MenuModel();
            m.OpenChanged += c => log.Add(c.ToString());
            m.Opened += () => log.Add("Opened");
            m.Closed += r => log.Add("Closed " + r);
            m.Open("owner", Entries(log), 0, ChangeSource.Pointer);
            m.Pick(0, ChangeSource.Agent);
            Assert.Equal(new[] { "open (Pointer)", "Opened", "closed: Picked (Agent)", "Closed Picked", "ran Agent" }, log);
        }

        [Fact]
        public void AMenuOpenedInThePlaceOfAnotherClosesItWithReplaced()
        {
            var log = new List<string>();
            var m = new MenuModel();
            m.Open("a", Entries(log), 0);
            m.OpenChanged += c => log.Add(c.ToString());
            m.Open("b", Entries(log), 0);
            Assert.Equal(new[] { "closed: Replaced (Program)", "open (Program)" }, log);
            Assert.Equal("b", m.Owner);
        }

        [Fact]
        public void AMenuOpenedInsideTheReplacedOnesCloseIsReplacedToo()
        {
            var log = new List<string>();
            var m = new MenuModel();
            m.Open("a", Entries(log), 0);
            bool again = true;
            m.Closed += r =>
            {
                if (r != MenuClose.Replaced || !again) return;
                again = false;
                m.Open("c", Entries(log), 0);
            };
            m.OpenChanged += c => log.Add(c.ToString());
            Assert.True(m.Open("b", Entries(log), 0));
            Assert.Equal("b", m.Owner);
            Assert.Single(m.Entries);
            Assert.Equal(new[] { "closed: Replaced (Program)", "open (Program)", "closed: Replaced (Program)", "open (Program)" }, log);
        }

        [Fact]
        public void ADropDownClosedFromItsOwnOpeningReportsOnlyTheClose()
        {
            var log = new List<string>();
            ComboModel m = Combo(log);
            bool once = true;
            m.HighlightChanged += () =>
            {
                if (!once) return;
                once = false;
                m.Close();
            };
            m.Open(ChangeSource.Pointer);
            Assert.False(m.IsOpen);
            Assert.Equal(new[] { "closed: Program (Program)", "Closed" }, log);
        }

        [Fact]
        public void AKeyClosesTheMenuWithKeyPressFromTheKeyboard()
        {
            var seen = new List<OpenChange>();
            var m = new MenuModel();
            m.Open("a", Entries(new List<string>()), 0);
            m.OpenChanged += c => seen.Add(c);
            m.KeyDown();
            Assert.Equal(CloseReason.KeyPress, seen[0].Reason);
            Assert.Equal(ChangeSource.Keyboard, seen[0].Source);
            Assert.Equal(MenuClose.KeyPress, m.LastClose);
        }

        [Fact]
        public void TheMenusEntriesAreClearedWhenOpenChangedReportsTheClose()
        {
            var m = new MenuModel();
            int entries = -1;
            m.OpenChanged += c =>
            {
                if (!c.Open) entries = m.Entries.Count;
            };
            m.Open("a", Entries(new List<string>()), 0);
            m.Close(MenuClose.OwnerClosed);
            Assert.Equal(0, entries);
            Assert.Null(m.Owner);
        }

        // ---- the opening gesture's source ----

        [Theory]
        [InlineData(ChangeSource.Pointer)]
        [InlineData(ChangeSource.Keyboard)]
        public void ADropDownOpenedByAGestureReportsThatGesturesSource(ChangeSource source)
        {
            var log = new List<string>();
            ComboModel m = Combo(log);
            var seen = new List<OpenChange>();
            m.OpenChanged += c => seen.Add(c);
            m.Open(source);
            Assert.True(seen[0].Open);
            Assert.Equal(source, seen[0].Source);
        }

        [Theory]
        [InlineData(ChangeSource.Pointer)]
        [InlineData(ChangeSource.Keyboard)]
        public void APaletteOpenedByAGestureReportsThatGesturesSource(ChangeSource source)
        {
            var log = new List<string>();
            PaletteModel p = Palette(log);
            var seen = new List<OpenChange>();
            p.OpenChanged += c => seen.Add(c);
            p.Open(Commands(log), source);
            Assert.True(seen[0].Open);
            Assert.Equal(source, seen[0].Source);
        }

        [Theory]
        [InlineData(ChangeSource.Pointer)]
        [InlineData(ChangeSource.Keyboard)]
        public void AMenuOpenedByAGestureReportsThatGesturesSource(ChangeSource source)
        {
            var m = new MenuModel();
            var seen = new List<OpenChange>();
            m.OpenChanged += c => seen.Add(c);
            Assert.True(m.Open("a", Entries(new List<string>()), 0, source));
            Assert.True(seen[0].Open);
            Assert.Equal(source, seen[0].Source);
        }

        [Fact]
        public void APaletteClosedWithAReasonAndASourceReportsBoth()
        {
            var log = new List<string>();
            PaletteModel p = Palette(log);
            p.Open(Commands(log), ChangeSource.Keyboard);
            log.Clear();
            p.Close(CloseReason.Escape, ChangeSource.Agent);
            Assert.Equal(new[] { "closed: Escape (Agent)", "Closed Escape" }, log);
            Assert.Equal(PaletteClose.Escape, p.LastClose);
        }

        [Fact]
        public void AMenuClosedWithAReasonAndASourceReportsBoth()
        {
            var log = new List<string>();
            var m = new MenuModel();
            m.Open("a", Entries(log), 0, ChangeSource.Pointer);
            m.OpenChanged += c => log.Add(c.ToString());
            m.Closed += r => log.Add("Closed " + r);
            m.Close(CloseReason.OutsidePress, ChangeSource.Agent);
            Assert.Equal(new[] { "closed: OutsidePress (Agent)", "Closed OutsidePress" }, log);
            Assert.Null(m.Owner);
        }

        // ---- the choice, the dialog, the timeline ----

        [Fact]
        public void AChoicesKeyMovesTheHighlightEvenWhenThePickIsRefused()
        {
            int value = 0;
            var c = new ChoiceModel(4, () => value, (i, s) => value = i) { Allow = (i, s) => false };
            c.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(1, c.Highlight);
            Assert.Equal(0, value);
        }

        [Fact]
        public void AChoiceWithNothingShownMovesFromTheFirstEntry()
        {
            int value = -1;
            var c = new ChoiceModel(4, () => value, (i, s) => value = i);
            c.Key(PartKey.Left, ChangeSource.Keyboard);
            Assert.Equal(3, value);
        }

        [Fact]
        public void ATimelineStepAtTheLastItemSelectsNothingNew()
        {
            var t = new TimelineModel(new ViewportModel(0, 1000));
            TimelineItem a = t.Set(1, 0, 10, 0, 0, "a");
            TimelineItem b = t.Set(2, 20, 30, 0, 0, "b");
            Assert.True(t.SelectPrevious(ChangeSource.Keyboard));
            Assert.Equal(b.Id, t.SelectedId);
            Assert.False(t.SelectNext(ChangeSource.Keyboard));
            Assert.True(t.SelectPrevious(ChangeSource.Keyboard));
            Assert.Equal(a.Id, t.SelectedId);
            Assert.False(t.SelectPrevious(ChangeSource.Keyboard));
        }

        // ---- folds ----

        [Fact]
        public void ATreesFoldsAreItsStatesOpenKeys()
        {
            var state = new TreeState();
            var t = new TreeCollection<int>(state);
            t.AddBranch("b", "Branch");
            t.Add("l", "Leaf", 1, "b");
            Assert.True(t.Open("b"));
            Assert.Contains("b", state.Open);
            t.CloseAll();
            Assert.Empty(state.Open);
        }
    }
}
