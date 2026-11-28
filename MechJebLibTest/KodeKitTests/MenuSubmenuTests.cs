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
    /// <summary>A menu's submenus, radio entries and hints (MenuModel): opt-in, a menu with none behaves as before.</summary>
    public class MenuSubmenuTests
    {
        private sealed class Log
        {
            public readonly List<string> Runs = new List<string>();
            public readonly List<string> Closes = new List<string>();
        }

        // Reload, Units > (Metric, Imperial, More > (Deep)), Quit; the root at x 100..200, the child at 205..305 beside entry 1
        private static MenuModel Menu(Log log, out MenuEntry units, bool place = true)
        {
            var more = MenuEntry.Sub("More", new[] { MenuEntry.Item("Deep", s => log.Runs.Add("deep")) });
            units = MenuEntry.Sub("Units", new[]
            {
                MenuEntry.Radio("Metric", "units", s => log.Runs.Add("metric"), () => true),
                MenuEntry.Radio("Imperial", "units", s => log.Runs.Add("imperial"), () => false),
                more
            });
            var m = new MenuModel { Label = "View", LeaveDelay = 1, GraceDelay = 0.4 };
            m.Closed += r => log.Closes.Add("root:" + r);
            Assert.True(m.Open("bar", new[] { MenuEntry.Item("Reload", s => log.Runs.Add("reload")), units, MenuEntry.Item("Quit", s => log.Runs.Add("quit")) }, 0));
            if (place) m.Place(new FrameBox(100, 300, 200, 200));
            return m;
        }

        private static void PlaceSub(MenuModel sub, float left = 205, float top = 280, float right = 305, float bottom = 200) =>
            sub.Place(new FrameBox(left, top, right, bottom));

        // ---- opening ----

        [Fact]
        public void PickingASubmenuEntryOpensItsMenuAndTheParentStaysOpen()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            Assert.True(m.Pick(1, ChangeSource.Pointer));
            Assert.True(m.IsOpen);
            Assert.NotNull(m.Submenu);
            Assert.True(m.Submenu.IsOpen);
            Assert.Equal(1, m.OpenSubIndex);
            Assert.Equal(3, m.Submenu.Entries.Count);
            Assert.Empty(log.Runs);
        }

        [Fact]
        public void TheSubmenuIsAMenuModelOfItsOwnWithItsOwnOpenStateAndLabel()
        {
            var log = new Log();
            MenuModel m = Menu(log, out MenuEntry units);
            var changes = new List<OpenChange>();
            m.OpenChanged += c => changes.Add(c);
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.NotSame(m, m.Submenu);
            Assert.Same(m, m.Submenu.Parent);
            Assert.Same(m, m.Submenu.Root);
            Assert.Equal("Units", m.Submenu.Label);
            Assert.Same(units, m.Submenu.Owner);
            Assert.Empty(changes);
        }

        [Fact]
        public void ASubmenuEntryWithNothingToPickIsDisabledAndOpensNothing()
        {
            var log = new Log();
            var m = new MenuModel();
            m.Open("bar", new[] { MenuEntry.Item("Copy", s => { }), MenuEntry.Sub("Empty", new[] { MenuEntry.Caption("none") }) }, 0);
            Assert.False(m.OpenSub(1, ChangeSource.Pointer));
            Assert.False(m.Pick(1, ChangeSource.Pointer));
            Assert.Null(m.Submenu);
            Assert.True(m.Flags(MenuModel.EntrySlot, 1).HasFlag(PartFlags.Disabled));
            Assert.Empty(log.Runs);
        }

        [Fact]
        public void ADisabledSubmenuEntryOpensNothing()
        {
            var m = new MenuModel();
            m.Open("bar", new[] { MenuEntry.Sub("Units", new[] { MenuEntry.Item("a", s => { }) }, () => false), MenuEntry.Item("b", s => { }) }, 0);
            Assert.False(m.OpenSub(0, ChangeSource.Pointer));
            Assert.Null(m.Submenu);
        }

        [Fact]
        public void OnlyOneSubmenuIsOpenAndTheNextReplacesTheFirst()
        {
            var log = new Log();
            var m = new MenuModel();
            m.Open("bar", new[]
            {
                MenuEntry.Sub("A", new[] { MenuEntry.Item("a1", s => { }) }), MenuEntry.Sub("B", new[] { MenuEntry.Item("b1", s => { }) })
            }, 0);
            var closes = new List<MenuClose>();
            m.OpenSub(0, ChangeSource.Pointer);
            m.Submenu.Closed += r => closes.Add(r);
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.Equal(1, m.OpenSubIndex);
            Assert.Equal("B", m.Submenu.Label);
            Assert.Equal(new[] { MenuClose.Replaced }, closes.ToArray());
        }

        [Fact]
        public void AnOpenSubmenuIsNotOpenedAgain()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            Assert.True(m.OpenSub(1, ChangeSource.Pointer));
            Assert.False(m.OpenSub(1, ChangeSource.Pointer));
            Assert.True(m.Pick(1, ChangeSource.Pointer));
            Assert.Equal(1, m.OpenSubIndex);
        }

        // ---- closing ----

        [Fact]
        public void ClosingTheParentClosesItsSubmenuFirstWithTheOwnerAsTheReason()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            MenuModel sub = m.Submenu;
            var order = new List<string>();
            sub.Closed += r => order.Add("sub:" + r);
            m.Closed += r => order.Add("root:" + r);
            m.Close(MenuClose.KeyPress);
            Assert.Equal(new[] { "sub:OwnerClosed", "root:KeyPress" }, order.ToArray());
            Assert.False(sub.IsOpen);
            Assert.Null(m.Submenu);
            Assert.Equal(MenuClose.OwnerClosed, sub.LastClose);
        }

        [Fact]
        public void ClosingTheParentClosesASubmenuOfASubmenuToo()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            MenuModel sub = m.Submenu;
            Assert.True(sub.Pick(2, ChangeSource.Pointer));
            MenuModel deeper = sub.Submenu;
            Assert.True(deeper.IsOpen);
            m.Close(MenuClose.Program);
            Assert.False(deeper.IsOpen);
            Assert.False(sub.IsOpen);
            Assert.Equal(MenuClose.OwnerClosed, deeper.LastClose);
        }

        [Fact]
        public void PickingInASubmenuClosesTheWholeChainAsPickedThenRunsTheAction()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            MenuModel sub = m.Submenu;
            var order = new List<string>();
            sub.Closed += r => order.Add("sub:" + r);
            m.Closed += r => order.Add("root:" + r);
            m.Closed += r => order.Add("runs:" + log.Runs.Count);
            Assert.True(sub.Pick(1, ChangeSource.Pointer));
            Assert.Equal(new[] { "sub:Picked", "root:Picked", "runs:0" }, order.ToArray());
            Assert.Equal(new[] { "imperial" }, log.Runs.ToArray());
            Assert.False(m.IsOpen);
            Assert.Equal(1, sub.LastPicked);
        }

        [Fact]
        public void APickInASubmenuIsAPickOfEachMenuAboveItWithTheIndexOfItsOwnEntryThatHoldsTheChain()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            var picked = new List<string>();
            m.EntryPicked += i => picked.Add("root:" + i + ":runs" + log.Runs.Count);
            m.OpenSub(1, ChangeSource.Pointer);
            MenuModel sub = m.Submenu;
            sub.EntryPicked += i => picked.Add("sub:" + i);
            sub.OpenSub(2, ChangeSource.Pointer);
            MenuModel deeper = sub.Submenu;
            Assert.True(deeper.Pick(0, ChangeSource.Pointer));
            Assert.Equal(0, deeper.LastPicked);
            Assert.Equal(2, sub.LastPicked);
            Assert.Equal(1, m.LastPicked);
            // innermost first, each before the action runs
            Assert.Equal(new[] { "sub:2", "root:1:runs0" }, picked.ToArray());
            Assert.Equal(new[] { "deep" }, log.Runs.ToArray());
        }

        [Fact]
        public void EscapeClosesTheRootWithTheReasonEscapeAndTheSubmenuAsItsOwnersCloseWhileLastCloseKeepsTheKeyPressName()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            MenuModel sub = m.Submenu;
            var changes = new List<OpenChange>();
            m.OpenChanged += changes.Add;
            var subChanges = new List<OpenChange>();
            sub.OpenChanged += subChanges.Add;
            // the popup layer's Escape on the root's layer: its submenu's layer goes first as ParentClosed
            m.Close(CloseReason.Escape, ChangeSource.Keyboard);
            Assert.Equal(CloseReason.OwnerClosed, subChanges.Single().Reason);
            Assert.Equal(CloseReason.Escape, changes.Single().Reason);
            Assert.Equal(ChangeSource.Keyboard, changes.Single().Source);
            Assert.Equal(MenuClose.KeyPress, m.LastClose);
            Assert.Equal(MenuClose.OwnerClosed, sub.LastClose);
            Assert.False(sub.IsOpen);
        }

        [Fact]
        public void APickInTheRootRaisesOnlyTheRootsEntryPicked()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            var picked = new List<int>();
            m.EntryPicked += picked.Add;
            Assert.True(m.Pick(2, ChangeSource.Pointer));
            Assert.Equal(new[] { 2 }, picked.ToArray());
            Assert.Equal(2, m.LastPicked);
        }

        [Fact]
        public void AnOutsidePressWithASubmenuOpenClosesTheSubmenuAsItsOwnersCloseAndTheRootAsTheOutsidePress()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            MenuModel sub = m.Submenu;
            PlaceSub(sub);
            var order = new List<string>();
            sub.Closed += r => order.Add("sub:" + r);
            m.Closed += r => order.Add("root:" + r);
            Assert.True(m.Press(900, 900));
            Assert.Equal(new[] { "sub:OwnerClosed", "root:OutsidePress" }, order.ToArray());
        }

        [Fact]
        public void PickingInASubmenuOfASubmenuClosesThreeLevels()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            m.Submenu.OpenSub(2, ChangeSource.Pointer);
            MenuModel deeper = m.Submenu.Submenu;
            Assert.True(deeper.Pick(0, ChangeSource.Pointer));
            Assert.False(m.IsOpen);
            Assert.Null(m.Submenu);
            Assert.Equal(new[] { "deep" }, log.Runs.ToArray());
        }

        [Fact]
        public void ASubmenuEntryPickedWhileItsMenuIsOpenKeepsItOpenAndRunsNothing()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.True(m.Pick(1, ChangeSource.Pointer));
            Assert.True(m.Submenu.IsOpen);
            Assert.Empty(log.Closes);
        }

        [Fact]
        public void AKeyClosesTheRootWhicheverMenuTheKeyIsReportedTo()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.True(m.Submenu.KeyDown());
            Assert.False(m.IsOpen);
            Assert.Null(m.Submenu);
            Assert.Equal(new[] { "root:KeyPress" }, log.Closes.ToArray());
        }

        [Fact]
        public void APressInsideTheSubmenuIsNotOutsideTheMenuButOneBesideBothIs()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            PlaceSub(m.Submenu);
            Assert.False(m.Press(250, 250));
            Assert.True(m.IsOpen);
            Assert.True(m.Press(400, 250));
            Assert.False(m.IsOpen);
            Assert.Equal(new[] { "root:OutsidePress" }, log.Closes.ToArray());
        }

        [Fact]
        public void ThePointerOnTheSubmenuDoesNotCountAsLeavingTheMenu()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Pointer);
            PlaceSub(m.Submenu);
            Assert.False(m.PointerAt(250, 250, 10));
            Assert.False(m.PointerAt(250, 250, 12));
            Assert.True(m.IsOpen);
            Assert.False(m.PointerAt(600, 250, 13));
            Assert.True(m.PointerAt(600, 250, 14.5));
            Assert.False(m.IsOpen);
            Assert.Equal(new[] { "root:PointerLeft" }, log.Closes.ToArray());
        }

        // ---- hovering and the grace path ----

        [Fact]
        public void RestingTheOnASubmenuEntryOpensItAndOnAnActionEntryOpensNothing()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            Assert.False(m.HoverEntry(0, 150, 290, 1, ChangeSource.Pointer));
            Assert.Null(m.Submenu);
            Assert.True(m.HoverEntry(1, 150, 260, 1.1, ChangeSource.Pointer));
            Assert.Equal(1, m.OpenSubIndex);
        }

        [Fact]
        public void ADiagonalMoveTowardTheSubmenuKeepsItWhileThePointerIsInTheTriangle()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.HoverEntry(1, 195, 255, 1, ChangeSource.Pointer);
            PlaceSub(m.Submenu);
            m.HoverEntry(1, 195, 255, 1.1, ChangeSource.Pointer);
            // down to Quit (entry 2) on the way to the submenu's lower part: inside the triangle (195,255)-(205,280)-(205,200)
            Assert.False(m.HoverEntry(2, 203, 235, 1.2, ChangeSource.Pointer));
            Assert.True(m.GraceActive);
            Assert.Equal(1, m.OpenSubIndex);
        }

        [Fact]
        public void LeavingTheTriangleSwitchesToTheEntryUnderThePointer()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.HoverEntry(1, 195, 255, 1, ChangeSource.Pointer);
            PlaceSub(m.Submenu);
            m.HoverEntry(1, 195, 255, 1.1, ChangeSource.Pointer);
            // straight down and away from the submenu: outside the triangle
            Assert.True(m.HoverEntry(2, 110, 210, 1.2, ChangeSource.Pointer));
            Assert.Null(m.Submenu);
            Assert.False(m.GraceActive);
        }

        [Fact]
        public void ASubmenuLyingOverItsParentKeepsThePointerThatIsOnIt()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.HoverEntry(1, 195, 255, 1, ChangeSource.Pointer);
            // flipped left and over the root's right half: Quit (entry 2) lies under its lower part
            PlaceSub(m.Submenu, 150, 280, 250, 200);
            m.HoverEntry(1, 195, 255, 1.1, ChangeSource.Pointer);
            // the pointer is in the submenu, over the root's Quit, long past the grace delay
            Assert.False(m.HoverEntry(2, 160, 210, 3, ChangeSource.Pointer));
            Assert.False(m.Tick(3.5));
            Assert.Equal(1, m.OpenSubIndex);
            Assert.False(m.GraceActive);
            // out of the submenu, on Quit: Quit takes over (at once, or once the grace delay is over)
            m.HoverEntry(2, 110, 210, 4, ChangeSource.Pointer);
            m.Tick(4.5);
            Assert.Null(m.Submenu);
        }

        [Fact]
        public void RestingInTheTrianglePastTheGraceDelayAlsoSwitches()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.HoverEntry(1, 195, 255, 1, ChangeSource.Pointer);
            PlaceSub(m.Submenu);
            m.HoverEntry(1, 195, 255, 1.1, ChangeSource.Pointer);
            m.HoverEntry(2, 203, 235, 1.2, ChangeSource.Pointer);
            Assert.False(m.Tick(1.5));
            Assert.NotNull(m.Submenu);
            Assert.False(m.Tick(1.7));
            Assert.Null(m.Submenu);
            Assert.True(m.IsOpen);
        }

        [Fact]
        public void ReachingTheSubmenuDropsThePendingSwitch()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.HoverEntry(1, 195, 255, 1, ChangeSource.Pointer);
            PlaceSub(m.Submenu);
            m.HoverEntry(1, 195, 255, 1.1, ChangeSource.Pointer);
            m.HoverEntry(2, 203, 235, 1.2, ChangeSource.Pointer);
            Assert.True(m.GraceActive);
            m.HoverEntry(-1, 230, 230, 1.3, ChangeSource.Pointer);
            Assert.False(m.GraceActive);
            m.Tick(5);
            Assert.NotNull(m.Submenu);
        }

        [Fact]
        public void MovingOnToAnotherSubmenuEntryOutsideTheTriangleOpensThatOne()
        {
            var log = new Log();
            var m = new MenuModel { GraceDelay = 0.4 };
            m.Open("bar", new[]
            {
                MenuEntry.Sub("A", new[] { MenuEntry.Item("a1", s => { }) }), MenuEntry.Sub("B", new[] { MenuEntry.Item("b1", s => { }) })
            }, 0);
            m.Place(new FrameBox(100, 300, 200, 200));
            m.HoverEntry(0, 195, 285, 1, ChangeSource.Pointer);
            PlaceSub(m.Submenu, 205, 300, 305, 270);
            m.HoverEntry(0, 195, 285, 1.1, ChangeSource.Pointer);
            Assert.True(m.HoverEntry(1, 110, 240, 1.2, ChangeSource.Pointer));
            Assert.Equal(1, m.OpenSubIndex);
            Assert.Equal("B", m.Submenu.Label);
        }

        [Fact]
        public void AnotherEntryWithNoSubmenuClosesTheOpenOneOnceThePointerIsOutOfTheTriangle()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.HoverEntry(1, 195, 255, 1, ChangeSource.Pointer);
            MenuModel sub = m.Submenu;
            var reasons = new List<MenuClose>();
            sub.Closed += r => reasons.Add(r);
            PlaceSub(sub);
            m.HoverEntry(1, 195, 255, 1.1, ChangeSource.Pointer);
            m.HoverEntry(0, 110, 290, 1.2, ChangeSource.Pointer);
            Assert.Equal(new[] { MenuClose.PointerLeft }, reasons.ToArray());
        }

        [Fact]
        public void TheGraceDelayAndTheLeaveDelayAreTheMenusOwnAndPassedToTheChild()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.GraceDelay = 0.9;
            m.LeaveDelay = 3;
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.Equal(0.9, m.Submenu.GraceDelay);
            Assert.Equal(3, m.Submenu.LeaveDelay);
        }

        [Fact]
        public void HoveringAndTickingAllocateNothing()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.HoverEntry(1, 195, 255, 1, ChangeSource.Pointer);
            PlaceSub(m.Submenu);
            m.HoverEntry(1, 195, 255, 1.05, ChangeSource.Pointer);
            m.HoverEntry(2, 203, 235, 1.1, ChangeSource.Pointer);
            double t = 1.2;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++)
                {
                    t += 0.001;
                    m.HoverEntry(2, 203, 235, t, ChangeSource.Pointer);
                    m.PointerAt(250, 250, t);
                    m.Tick(t);
                    m.ContainsChain(250, 250);
                }
            });
        }

        // ---- radio entries and hints ----

        [Fact]
        public void ARadioEntryIsCheckedByTheHostsAnswerAndKeepsItsGroup()
        {
            var log = new Log();
            MenuModel m = Menu(log, out MenuEntry units);
            Assert.True(units.Children[0].IsRadio);
            Assert.Equal("units", units.Children[0].RadioGroup);
            Assert.True(units.Children[0].IsChecked());
            Assert.False(units.Children[1].IsChecked());
            Assert.False(units.IsRadio);
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.True(m.Submenu.Flags(MenuModel.EntrySlot, 0).HasFlag(PartFlags.On));
            Assert.False(m.Submenu.Flags(MenuModel.EntrySlot, 1).HasFlag(PartFlags.On));
        }

        [Fact]
        public void PickingARadioEntryRunsItsActionAndClosesTheMenu()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            m.OpenSub(1, ChangeSource.Keyboard);
            Assert.True(m.Submenu.Pick(1, ChangeSource.Pointer));
            Assert.Equal(new[] { "imperial" }, log.Runs.ToArray());
            Assert.False(m.IsOpen);
        }

        [Fact]
        public void AnEntrysHintReadsTheKeysBoundToItsAction()
        {
            var actions = new ActionRegistry();
            actions.Add(new UiAction("window:Ascent", UiActionKind.ToggleWindow, () => "Ascent", () => { }));
            var map = new ShortcutMap(actions, null, null);
            MenuEntry e = MenuEntry.Item("Ascent", s => { }).Hinted(map, "window:Ascent");
            Assert.Equal("", e.Hint);
            map.Bind("window:Ascent", new Chord(ShortcutKeys.Z + 0, ShortcutMods.RightShift));
            Assert.Equal("RShift+Z", e.Hint);
            map.Clear("window:Ascent");
            Assert.Equal("", e.Hint);
            Assert.Equal("", MenuEntry.Item("Plain", s => { }).Hint);
        }

        [Fact]
        public void ASubmenusPartsAreTheEntryExpandedAndTheSubmenuPart()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            Assert.Equal(0, m.ItemCount(MenuModel.SubmenuSlot));
            long v0 = m.PartsVersion;
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.True(m.PartsVersion > v0);
            Assert.Equal(1, m.ItemCount(MenuModel.SubmenuSlot));
            Assert.True(m.Flags(MenuModel.EntrySlot, 1).HasFlag(PartFlags.Expanded));
            Assert.False(m.Flags(MenuModel.EntrySlot, 0).HasFlag(PartFlags.Expanded));
            Assert.Equal("Units", m.LabelOf(MenuModel.SubmenuSlot, 0));
            m.CloseSub(CloseReason.Program, ChangeSource.Program);
            Assert.Equal(0, m.ItemCount(MenuModel.SubmenuSlot));
            Assert.False(m.Flags(MenuModel.EntrySlot, 1).HasFlag(PartFlags.Expanded));
        }

        [Fact]
        public void ADetachedBinderNoLongerRepaintsOnTheModelsPartsChanging()
        {
            var log = new Log();
            MenuModel m = Menu(log, out _);
            var binder = new PartBinder(m);
            m.OpenSub(1, ChangeSource.Pointer);
            int before = binder.Repaints;
            Assert.True(before > 0);
            binder.Detach();
            m.CloseSub(CloseReason.Program, ChangeSource.Program);
            m.OpenSub(1, ChangeSource.Pointer);
            Assert.Equal(before, binder.Repaints);
        }

        [Fact]
        public void AMenuWithNoSubmenuEntryHasNoSubmenuPartAndTheSameEntriesAsBefore()
        {
            var m = new MenuModel { Label = "Apoapsis" };
            m.Open("row", new[] { MenuEntry.Caption("Apoapsis"), MenuEntry.Item("Copy value", s => { }) }, 0);
            Assert.Equal(0, m.ItemCount(MenuModel.SubmenuSlot));
            var parts = new List<PartDescription>();
            m.Describe(parts);
            Assert.Equal(new[] { "menu", "entry0", "entry1" }, parts.Select(p => p.Name).ToArray());
        }
    }
}
