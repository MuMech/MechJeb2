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
    /// <summary>A split button (SplitButtonModel): a main action and an arrow that opens a menu of the others.</summary>
    public class SplitButtonModelTests
    {
        private static SplitButtonModel Split(List<string> runs, bool remember = false, int defaultIndex = 0, bool secondEnabled = true)
        {
            var m = new SplitButtonModel(new[]
            {
                MenuEntry.Item("Save", s => runs.Add("save:" + s)),
                MenuEntry.Item("Save as", s => runs.Add("saveas:" + s), () => secondEnabled),
                MenuEntry.Separator(),
                MenuEntry.Item("Save copy", s => runs.Add("copy:" + s))
            }, defaultIndex) { Label = "Save", RemembersLast = remember };
            return m;
        }

        [Fact]
        public void TheMainPartRunsTheDefaultEntryWithTheClicksSource()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            Assert.True(m.PressMain(ChangeSource.Agent));
            Assert.Equal(new[] { "save:Agent" }, runs.ToArray());
        }

        [Fact]
        public void TheMainPartIsLabelledWithTheDefaultEntry()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs, defaultIndex: 3);
            Assert.Equal("Save copy", m.LabelOf(SplitButtonModel.ButtonSlot, 0));
            Assert.Equal("Save copy", m.Button.Label);
        }

        [Fact]
        public void TheArrowOpensTheMenuOfEveryEntryAndTheMainPartDoesNot()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            m.PressMain(ChangeSource.Pointer);
            Assert.False(m.Menu.IsOpen);
            Assert.True(m.Press(SplitButtonModel.ArrowSlot, 0, ChangeSource.Pointer));
            Assert.True(m.Menu.IsOpen);
            Assert.Equal(4, m.Menu.Entries.Count);
            Assert.True(m.Flags(SplitButtonModel.ArrowSlot, 0).HasFlag(PartFlags.Expanded));
        }

        [Fact]
        public void ThePressOnTheArrowWhileTheMenuIsOpenClosesIt()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            m.ToggleMenu(ChangeSource.Pointer);
            Assert.True(m.ToggleMenu(ChangeSource.Pointer));
            Assert.False(m.Menu.IsOpen);
            Assert.False(m.Flags(SplitButtonModel.ArrowSlot, 0).HasFlag(PartFlags.Expanded));
        }

        [Fact]
        public void PickingAnEntryRunsItAndTheDefaultStaysWithoutRemembering()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            m.OpenMenu(ChangeSource.Pointer);
            Assert.True(m.Menu.Pick(3, ChangeSource.Pointer));
            Assert.Equal(new[] { "copy:Pointer" }, runs.ToArray());
            Assert.Equal(0, m.DefaultIndex);
            m.PressMain(ChangeSource.Pointer);
            Assert.Equal("save:Pointer", runs.Last());
        }

        [Fact]
        public void WithRememberLastThePickedEntryBecomesTheDefault()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs, remember: true);
            var changed = new List<int>();
            m.DefaultChanged += i => changed.Add(i);
            m.OpenMenu(ChangeSource.Pointer);
            m.Menu.Pick(3, ChangeSource.Pointer);
            Assert.Equal(3, m.DefaultIndex);
            Assert.Equal(new[] { 3 }, changed.ToArray());
            Assert.Equal("Save copy", m.Button.Label);
            m.PressMain(ChangeSource.Pointer);
            Assert.Equal("copy:Pointer", runs.Last());
        }

        [Fact]
        public void TheMainPartsOwnPressDoesNotChangeTheDefaultEvenWithRememberLast()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs, remember: true, defaultIndex: 1);
            m.PressMain(ChangeSource.Pointer);
            Assert.Equal(1, m.DefaultIndex);
        }

        [Fact]
        public void PickingTheDefaultAgainChangesNothingAndRaisesNoChange()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs, remember: true);
            int changes = 0;
            m.DefaultChanged += i => changes++;
            m.OpenMenu(ChangeSource.Pointer);
            m.Menu.Pick(0, ChangeSource.Pointer);
            Assert.Equal(0, changes);
        }

        [Fact]
        public void ADisabledEntryIsNotPickedAndDoesNotBecomeTheDefault()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs, remember: true, secondEnabled: false);
            m.OpenMenu(ChangeSource.Pointer);
            Assert.False(m.Menu.Pick(1, ChangeSource.Pointer));
            Assert.Equal(0, m.DefaultIndex);
            Assert.Empty(runs);
        }

        [Fact]
        public void TheMainPartIsDisabledWhileTheDefaultEntryCantBePicked()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs, defaultIndex: 1, secondEnabled: false);
            Assert.True(m.Flags(SplitButtonModel.ButtonSlot, 0).HasFlag(PartFlags.Disabled));
            Assert.False(m.PressMain(ChangeSource.Pointer));
            Assert.Empty(runs);
        }

        [Fact]
        public void TheDefaultIsAlwaysAnActionEntry()
        {
            var runs = new List<string>();
            Assert.Equal(0, Split(runs, defaultIndex: 2).DefaultIndex);
            Assert.Equal(0, Split(runs, defaultIndex: 9).DefaultIndex);
            var none = new SplitButtonModel(new[] { MenuEntry.Caption("x") });
            Assert.Equal(-1, none.DefaultIndex);
            Assert.Null(none.DefaultEntry);
            Assert.False(none.PressMain(ChangeSource.Pointer));
            Assert.False(none.OpenMenu(ChangeSource.Pointer));
        }

        [Fact]
        public void SetDefaultRefusesASeparatorAndTheCurrentDefault()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            Assert.False(m.SetDefault(2));
            Assert.False(m.SetDefault(0));
            Assert.False(m.SetDefault(7));
            Assert.True(m.SetDefault(1));
            Assert.Equal(1, m.DefaultIndex);
        }

        [Fact]
        public void TheMenuStaysOpenWhileThePointerIsOutsideItAndAnOutsidePressClosesIt()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            double now = 50;
            m.Clock = () => now;
            m.OpenMenu(ChangeSource.Pointer);
            m.Menu.Place(new FrameBox(0, 100, 100, 0));
            // the pointer rests on the arrow, outside the menu's box, as the player reads the menu
            Assert.False(m.Menu.PointerAt(500, 500, 50));
            now = 60;
            Assert.False(m.Menu.Tick(now));
            Assert.True(m.Menu.IsOpen);
            Assert.True(m.Menu.Press(500, 500));
            Assert.Equal(MenuClose.OutsidePress, m.Menu.LastClose);
        }

        [Fact]
        public void ThePartsMoveWhenTheMenuOpensOrTheDefaultChanges()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            int v = m.PartsVersion;
            m.OpenMenu(ChangeSource.Pointer);
            Assert.True(m.PartsVersion > v);
            m.Menu.Close(CloseReason.Program, ChangeSource.Program);
            v = m.PartsVersion;
            m.SetDefault(1);
            Assert.True(m.PartsVersion > v);
        }

        [Fact]
        public void ThePartsTakeNoKeyAndHoverDoesNothing()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            foreach (PartKey k in System.Enum.GetValues(typeof(PartKey)))
            {
                Assert.False(m.Key(0, 0, k, ChangeSource.Keyboard));
                Assert.False(m.Key(1, 0, k, ChangeSource.Keyboard));
            }
            Assert.False(m.Hover(0, 0, true, ChangeSource.Pointer));
            Assert.Empty(runs);
        }

        [Fact]
        public void ReadingTheFlagsAllocatesNothing()
        {
            var runs = new List<string>();
            SplitButtonModel m = Split(runs);
            m.Flags(0, 0);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    m.Flags(SplitButtonModel.ButtonSlot, 0);
                    m.Flags(SplitButtonModel.ArrowSlot, 0);
                    m.LabelOf(0, 0);
                }
            });
        }
    }
}
