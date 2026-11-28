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
    /// <summary>A colour model's presets and recent colours (ColorModel.SetPresets, SetRecent): opt-in, one commit per pick, the host's history.</summary>
    public class ColorSwatchesTests
    {
        private static readonly StyleColor Red = new StyleColor(1, 0, 0);
        private static readonly StyleColor Blue = new StyleColor(0, 0, 1);
        private static readonly StyleColor Green = new StyleColor(0, 1, 0);

        private sealed class Host
        {
            public StyleColor Colour = new StyleColor(1, 0.5f, 0);
            public readonly List<(StyleColor colour, ChangeSource source, ChangeReason reason)> Sets = new List<(StyleColor, ChangeSource, ChangeReason)>();
            public ColorModel Model;

            public Host()
            {
                Model = new ColorModel(() => Colour, (c, s) =>
                {
                    Colour = c;
                    Sets.Add((c, s, CommitPath.ReasonFor(s)));
                }) { Label = "Background" };
            }
        }

        [Fact]
        public void ThereAreNoSwatchesByDefaultAndTheDescriptionIsUnchanged()
        {
            var h = new Host();
            Assert.Equal(0, h.Model.PresetCount);
            Assert.Equal(0, h.Model.RecentCount);
            Assert.Equal(0, h.Model.ItemCount(ColorModel.PresetSlot));
            Assert.Equal(0, h.Model.ItemCount(ColorModel.RecentSlot));
            var parts = new List<PartDescription>();
            h.Model.Describe(parts);
            Assert.Equal(new[] { "picker", "area", "hue", "swatch", "red", "green", "blue", "alpha" }, parts.Select(p => p.Name).ToArray());
        }

        [Fact]
        public void PickingAPresetSetsTheWholeColourAsOneCommitWithTheItemPressReason()
        {
            var h = new Host();
            h.Model.SetPresets(new[] { Red, Blue });
            Assert.True(h.Model.PickPreset(1, ChangeSource.Pointer));
            Assert.Equal(Blue, h.Colour);
            Assert.Single(h.Sets);
            Assert.Equal(ChangeSource.Pointer, h.Sets[0].source);
            Assert.Equal(ChangeReason.ItemPress, h.Sets[0].reason);
            Assert.Equal(ChangeReason.ItemPress, h.Model.LastReason);
        }

        [Fact]
        public void APresetThatIsNotThereOrAColourThatRefusesChangesNothing()
        {
            var h = new Host();
            h.Model.SetPresets(new[] { Red });
            Assert.False(h.Model.PickPreset(1, ChangeSource.Pointer));
            Assert.False(h.Model.PickPreset(-1, ChangeSource.Pointer));
            h.Model.Value.ReadOnlyWhen = () => true;
            Assert.False(h.Model.PickPreset(0, ChangeSource.Pointer));
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void APresetsPartIsAButtonLabelledByItsNameOrItsHexAndPressPicksIt()
        {
            var h = new Host();
            h.Model.SetPresets(new[] { Red, Blue }, new[] { "Red", null });
            Assert.Equal(2, h.Model.ItemCount(ColorModel.PresetSlot));
            Assert.Equal("Red", h.Model.LabelOf(ColorModel.PresetSlot, 0));
            Assert.Equal("#0000FFFF", h.Model.LabelOf(ColorModel.PresetSlot, 1));
            Assert.True(h.Model.Press(ColorModel.PresetSlot, 0, ChangeSource.Agent));
            Assert.Equal(Red, h.Colour);
            Assert.Equal(PartRole.Button, h.Model.Slot(ColorModel.PresetSlot).Role);
        }

        [Fact]
        public void HandingInAPresetListMovesThePartsVersion()
        {
            var h = new Host();
            int v = h.Model.PartsVersion;
            h.Model.SetPresets(new[] { Red });
            Assert.True(h.Model.PartsVersion > v);
        }

        [Fact]
        public void ADisabledOrReadOnlyColourDisablesItsSwatchesToo()
        {
            var h = new Host();
            h.Model.SetPresets(new[] { Red });
            h.Model.Value.ReadOnlyWhen = () => true;
            Assert.True(h.Model.Flags(ColorModel.PresetSlot, 0).HasFlag(PartFlags.ReadOnly));
        }

        [Fact]
        public void APickedPresetIsRememberedFirstInTheHostsHistoryAsHex()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetPresets(new[] { Red, Blue });
            h.Model.SetRecent(history, "bg");
            h.Model.PickPreset(0, ChangeSource.Pointer);
            h.Model.PickPreset(1, ChangeSource.Pointer);
            Assert.Equal(new[] { "#0000FFFF", "#FF0000FF" }, history.Values("bg").ToArray());
            Assert.Equal(2, h.Model.RecentCount);
        }

        [Fact]
        public void ADragThatChangedTheColourIsRememberedWhenItEndsAndOneThatDidNotIsNot()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetRecent(history, "bg");
            h.Model.BeginDrag(ColorPart.Red);
            h.Model.Pick(ColorPart.Red, 0.25f, 0, ChangeSource.Pointer);
            h.Model.Pick(ColorPart.Red, 0.75f, 0, ChangeSource.Pointer);
            Assert.Empty(history.Values("bg"));
            h.Model.EndDrag();
            Assert.Equal(new[] { "#BF8000FF" }, history.Values("bg").ToArray());
            h.Model.BeginDrag(ColorPart.Red);
            h.Model.EndDrag();
            Assert.Single(history.Values("bg"));
        }

        [Fact]
        public void TypedTextIsRememberedForAPlayerNotForTheProgramOrAnUndo()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetRecent(history, "bg");
            Assert.True(h.Model.SetText("#00FF00", ChangeSource.Program));
            Assert.True(h.Model.SetText("#0000FF", ChangeSource.Undo));
            Assert.Empty(history.Values("bg"));
            Assert.True(h.Model.SetText("#FF0000", ChangeSource.Keyboard));
            Assert.Equal(new[] { "#FF0000FF" }, history.Values("bg").ToArray());
        }

        [Fact]
        public void AnAgentsPickIsNotRememberedAsTheirRecentColour()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetPresets(new[] { Red });
            h.Model.SetRecent(history, "bg");
            h.Model.PickPreset(0, ChangeSource.Agent);
            h.Model.SetText("#00FF00", ChangeSource.Agent);
            Assert.Empty(history.Values("bg"));
            Assert.Equal(Green, h.Colour);
        }

        [Fact]
        public void AKeyStepIsNotAPickSoItIsNotRemembered()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetRecent(history, "bg");
            h.Model.Key(ColorPart.Red, PartKey.Right, ChangeSource.Keyboard);
            Assert.Empty(history.Values("bg"));
        }

        [Fact]
        public void PickingARecentColourSetsItAsOneCommitAndMovesItFirst()
        {
            var h = new Host();
            var history = new InputHistory();
            history.Record("bg", "#00FF00FF");
            history.Record("bg", "#0000FFFF");
            h.Model.SetRecent(history, "bg");
            Assert.Equal(2, h.Model.RecentCount);
            Assert.True(h.Model.Press(ColorModel.RecentSlot, 1, ChangeSource.Pointer));
            Assert.Equal(Green, h.Colour);
            Assert.Single(h.Sets);
            Assert.Equal(ChangeReason.ItemPress, h.Sets[0].reason);
            Assert.Equal(new[] { "#00FF00FF", "#0000FFFF" }, history.Values("bg").ToArray());
            Assert.Equal("#00FF00FF", h.Model.LabelOf(ColorModel.RecentSlot, 0));
        }

        [Fact]
        public void TheRecentListFollowsTheHistoryAndShowsAtMostTheLimit()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetRecent(history, "bg", 2);
            int v = h.Model.PartsVersion;
            history.Record("bg", "#111111FF");
            history.Record("bg", "#222222FF");
            history.Record("bg", "#333333FF");
            Assert.Equal(2, h.Model.RecentCount);
            Assert.Equal("#333333FF", h.Model.LabelOf(ColorModel.RecentSlot, 0));
            Assert.True(h.Model.PartsVersion > v);
        }

        [Fact]
        public void TwoPickersOnOneKeyShareTheirRecentColours()
        {
            var a = new Host();
            var b = new Host();
            var history = new InputHistory();
            a.Model.SetRecent(history, "bg");
            b.Model.SetRecent(history, "bg");
            a.Model.PickPreset(0, ChangeSource.Pointer);
            a.Model.SetPresets(new[] { Red });
            a.Model.PickPreset(0, ChangeSource.Pointer);
            Assert.Equal(1, b.Model.RecentCount);
            Assert.True(b.Model.TryRecent(0, out StyleColor c));
            Assert.Equal(Red, c);
        }

        [Fact]
        public void ARecentTextThatIsNoColourIsNotPickable()
        {
            var h = new Host();
            var history = new InputHistory();
            history.Record("bg", "not a colour");
            h.Model.SetRecent(history, "bg");
            Assert.Equal(1, h.Model.RecentCount);
            Assert.False(h.Model.PickRecent(0, ChangeSource.Pointer));
            Assert.False(h.Model.PickRecent(5, ChangeSource.Pointer));
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void LeavingTheHistoryStopsTheModelListeningToIt()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetRecent(history, "bg");
            h.Model.SetRecent(null, null);
            history.Record("bg", "#111111FF");
            Assert.Equal(0, h.Model.RecentCount);
        }

        [Fact]
        public void LeavingTheHistoryUnsubscribesSoItsLaterChangesMoveNothingHere()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetRecent(history, "bg");
            h.Model.SetRecent(null, null);
            int version = h.Model.PartsVersion;
            int changes = 0;
            h.Model.PartsChanged += () => changes++;
            history.Record("bg", "#111111FF");
            Assert.Equal(version, h.Model.PartsVersion);
            Assert.Equal(0, changes);
        }

        [Fact]
        public void APlainClickIsRememberedWhenItsPressIsPickBeginDragEndDragInThatOrder()
        {
            // uGUI hears the area's press (the pick) before the drag handle's (BeginDrag): the click is one press, one drag
            foreach (ColorPart part in new[] { ColorPart.Area, ColorPart.Hue, ColorPart.Red })
            {
                var h = new Host();
                var history = new InputHistory();
                h.Model.SetRecent(history, "bg");
                Assert.True(h.Model.Pick(part, 0.3f, 0.6f, ChangeSource.Pointer));
                Assert.True(h.Model.BeginDrag(part));
                Assert.Empty(history.Values("bg"));
                h.Model.EndDrag();
                Assert.Equal(new[] { h.Model.Hex }, history.Values("bg").ToArray());
            }
        }

        [Fact]
        public void AClickThatChangedNothingIsNotRememberedAndAPickOfAnEarlierFrameIsNotTakenIn()
        {
            var h = new Host();
            var history = new InputHistory();
            h.Model.SetRecent(history, "bg");
            // a pointer's pick, then a frame (the view's Sync), then a press that picks nothing new
            h.Model.Pick(ColorPart.Red, 0.25f, 0, ChangeSource.Pointer);
            h.Model.Sync();
            h.Model.BeginDrag(ColorPart.Red);
            h.Model.EndDrag();
            Assert.Empty(history.Values("bg"));
            // a key step before the press is no pick of the press
            h.Model.Pick(ColorPart.Red, 0.5f, 0, ChangeSource.Keyboard);
            h.Model.BeginDrag(ColorPart.Red);
            h.Model.EndDrag();
            Assert.Empty(history.Values("bg"));
        }

        [Fact]
        public void HandingInNoPresetsDoesNotTurnTheSwatchSlotsOn()
        {
            var h = new Host();
            h.Model.SetPresets(null);
            Assert.Equal(ColorModel.PresetSlot, h.Model.SlotCount);
            h.Model.SetPresets(new[] { Red });
            Assert.True(h.Model.SlotCount > ColorModel.PresetSlot);
        }

        [Fact]
        public void ThePartsOfAPickerWithNoSwatchesKeepTheirKeysAndBehaviour()
        {
            var h = new Host();
            Assert.False(h.Model.Press(ColorModel.AreaSlot, 0, ChangeSource.Pointer));
            Assert.True(h.Model.Key(ColorModel.AreaSlot, 0, PartKey.Right, ChangeSource.Keyboard));
        }

        [Fact]
        public void ReadingTheSwatchPartsAllocatesNothing()
        {
            var h = new Host();
            h.Model.SetPresets(new[] { Red, Blue });
            var history = new InputHistory();
            history.Record("bg", "#111111FF");
            h.Model.SetRecent(history, "bg");
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++)
                {
                    h.Model.ItemCount(ColorModel.PresetSlot);
                    h.Model.Flags(ColorModel.PresetSlot, 1);
                    h.Model.LabelOf(ColorModel.PresetSlot, 1);
                    h.Model.Flags(ColorModel.RecentSlot, 0);
                    h.Model.LabelOf(ColorModel.RecentSlot, 0);
                }
            });
        }
    }
}
