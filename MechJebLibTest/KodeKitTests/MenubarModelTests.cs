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
    /// <summary>A menu bar (MenubarModel): triggers that open a menu each, and move it while one is open.</summary>
    public class MenubarModelTests
    {
        private static MenubarModel Bar(List<string> runs, out List<string> events)
        {
            var ev = events = new List<string>();
            var m = new MenubarModel { Label = "Main menu" };
            m.AddMenu("File", () => new[] { MenuEntry.Item("Open", s => runs.Add("open")), MenuEntry.Item("Save", s => runs.Add("save")) });
            m.AddMenu("Edit", () => new[] { MenuEntry.Item("Undo", s => runs.Add("undo")) });
            m.AddMenu("View", () => new[] { MenuEntry.Sub("Units", new[] { MenuEntry.Radio("Metric", "u", s => runs.Add("metric"), () => true) }) });
            m.AddMenu("Help", () => new MenuEntry[0]);
            m.MenuChanged += (i, open) => ev.Add(i + (open ? " opened" : " closed"));
            return m;
        }

        [Fact]
        public void APressOnATriggerOpensItsMenuWithItsEntries()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out List<string> ev);
            Assert.True(m.Press(MenubarModel.TriggerSlot, 0, ChangeSource.Pointer));
            Assert.Equal(0, m.OpenIndex);
            Assert.Equal(new[] { "Open", "Save" }, m.OpenMenu.Entries.Select(e => e.Label).ToArray());
            Assert.Equal("File", m.OpenMenu.Label);
            Assert.Equal(new[] { "0 opened" }, ev.ToArray());
        }

        [Fact]
        public void APressOnTheTriggerWhoseMenuIsOpenClosesIt()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out List<string> ev);
            m.Press(MenubarModel.TriggerSlot, 0, ChangeSource.Pointer);
            Assert.True(m.Press(MenubarModel.TriggerSlot, 0, ChangeSource.Pointer));
            Assert.Equal(-1, m.OpenIndex);
            Assert.Equal(new[] { "0 opened", "0 closed" }, ev.ToArray());
        }

        [Fact]
        public void AnotherTriggersPressMovesTheMenuAndTheFirstIsToldItWasReplaced()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            var reasons = new List<MenuClose>();
            m.MenuAt(0).Closed += r => reasons.Add(r);
            Assert.True(m.Press(MenubarModel.TriggerSlot, 1, ChangeSource.Pointer));
            Assert.Equal(1, m.OpenIndex);
            Assert.False(m.MenuAt(0).IsOpen);
            Assert.Equal(new[] { MenuClose.Replaced }, reasons.ToArray());
        }

        [Fact]
        public void HoveringAnotherTriggerWhileAMenuIsOpenMovesTheMenuThere()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            Assert.True(m.HoverTrigger(1, ChangeSource.Pointer));
            Assert.Equal(1, m.OpenIndex);
            Assert.True(m.Hover(MenubarModel.TriggerSlot, 2, true, ChangeSource.Pointer));
            Assert.Equal(2, m.OpenIndex);
        }

        [Fact]
        public void HoveringATriggerWithNoMenuOpenOpensNothing()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out List<string> ev);
            Assert.False(m.HoverTrigger(1, ChangeSource.Pointer));
            Assert.False(m.Hover(MenubarModel.TriggerSlot, 1, true, ChangeSource.Pointer));
            Assert.Equal(-1, m.OpenIndex);
            Assert.Empty(ev);
        }

        [Fact]
        public void TheOpenIndexIsTheNewMenusWhileTheMenuChangedEventRuns()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            var seen = new List<string>();
            m.MenuChanged += (i, open) => seen.Add(i + (open ? " opened" : " closed") + " at " + m.OpenIndex);
            m.Open(0, ChangeSource.Pointer);
            m.Open(1, ChangeSource.Pointer);
            Assert.Equal(new[] { "0 opened at 0", "1 opened at 1", "0 closed at 1" }, seen.ToArray());
        }

        [Fact]
        public void HoveringTheTriggerWhoseMenuIsOpenChangesNothing()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out List<string> ev);
            m.Open(0, ChangeSource.Pointer);
            Assert.False(m.HoverTrigger(0, ChangeSource.Pointer));
            Assert.Equal(new[] { "0 opened" }, ev.ToArray());
        }

        [Fact]
        public void ATriggerWithNothingToPickOpensNothingAndKeepsTheOpenMenu()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            Assert.False(m.HoverTrigger(3, ChangeSource.Pointer));
            Assert.Equal(0, m.OpenIndex);
            Assert.False(m.Open(3, ChangeSource.Pointer));
        }

        [Fact]
        public void ADisabledTriggerOpensNothingAndIsDescribedDisabled()
        {
            bool on = false;
            var m = new MenubarModel { Label = "bar" };
            m.AddMenu("File", () => new[] { MenuEntry.Item("Open", s => { }) }, () => on);
            Assert.False(m.Open(0, ChangeSource.Pointer));
            Assert.True(m.Flags(MenubarModel.TriggerSlot, 0).HasFlag(PartFlags.Disabled));
            on = true;
            Assert.True(m.Open(0, ChangeSource.Pointer));
            Assert.False(m.Flags(MenubarModel.TriggerSlot, 0).HasFlag(PartFlags.Disabled));
            Assert.True(m.Flags(MenubarModel.TriggerSlot, 0).HasFlag(PartFlags.Expanded));
        }

        [Fact]
        public void PickingAnEntryRunsItAndClosesTheMenu()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out List<string> ev);
            m.Open(0, ChangeSource.Pointer);
            Assert.True(m.OpenMenu.Pick(1, ChangeSource.Pointer));
            Assert.Equal(new[] { "save" }, runs.ToArray());
            Assert.Equal(-1, m.OpenIndex);
            Assert.Equal(new[] { "0 opened", "0 closed" }, ev.ToArray());
        }

        [Fact]
        public void TheBarsMenuHasASubmenuOfItsEntries()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(2, ChangeSource.Pointer);
            Assert.True(m.OpenMenu.OpenSub(0, ChangeSource.Pointer));
            Assert.True(m.OpenMenu.Submenu.Pick(0, ChangeSource.Pointer));
            Assert.Equal(new[] { "metric" }, runs.ToArray());
            Assert.Equal(-1, m.OpenIndex);
        }

        [Fact]
        public void TheMenuStaysOpenWhileThePointerRestsOnTheBarOrAwayFromIt()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            m.OpenMenu.Place(new FrameBox(0, 100, 100, 0));
            m.OpenMenu.PointerAt(500, 500, 1);
            Assert.False(m.OpenMenu.Tick(1000));
            Assert.Equal(0, m.OpenIndex);
        }

        [Fact]
        public void AnOutsidePressAndAKeyCloseTheOpenMenuAsAMenuDoes()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            m.OpenMenu.Place(new FrameBox(0, 100, 100, 0));
            Assert.True(m.OpenMenu.Press(300, 300));
            Assert.Equal(-1, m.OpenIndex);
            m.Open(1, ChangeSource.Pointer);
            Assert.True(m.OpenMenu.KeyDown());
            Assert.Equal(-1, m.OpenIndex);
        }

        [Fact]
        public void EscapeFromThePopupLayerClosesItThroughClose()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            MenuModel menu = m.OpenMenu;
            Assert.True(m.Close(CloseReason.Escape, ChangeSource.Keyboard));
            Assert.Equal(MenuClose.KeyPress, menu.LastClose);
            Assert.False(m.Close(CloseReason.Escape, ChangeSource.Keyboard));
        }

        [Fact]
        public void TheBarTakesNoKeyAndNoPartHandlesOne()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            foreach (PartKey k in System.Enum.GetValues(typeof(PartKey)))
            {
                Assert.False(m.Key(MenubarModel.TriggerSlot, 0, k, ChangeSource.Keyboard));
                Assert.False(m.Key(MenubarModel.TriggerSlot, 1, k, ChangeSource.Keyboard));
            }
            Assert.Equal(0, m.OpenIndex);
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.All(parts, p => Assert.Empty(p.Keys));
            Assert.All(parts, p => Assert.False(p.Focusable));
        }

        [Fact]
        public void ThePartsMoveWhenAMenuOpensOrCloses()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            int v = m.PartsVersion;
            m.Open(0, ChangeSource.Pointer);
            Assert.True(m.PartsVersion > v);
            v = m.PartsVersion;
            m.Close(CloseReason.Program, ChangeSource.Program);
            Assert.True(m.PartsVersion > v);
        }

        [Fact]
        public void HoveringAndReadingTheFlagsAllocateNothing()
        {
            var runs = new List<string>();
            MenubarModel m = Bar(runs, out _);
            m.Open(0, ChangeSource.Pointer);
            m.HoverTrigger(1, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    m.HoverTrigger(1, ChangeSource.Pointer);
                    for (int t = 0; t < m.Count; t++) m.Flags(MenubarModel.TriggerSlot, t);
                }
            });
        }
    }
}
