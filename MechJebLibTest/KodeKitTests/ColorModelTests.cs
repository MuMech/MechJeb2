/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The colour picker (<see cref="ColorModel"/>), and the bridge's colour actions.</summary>
    public class ColorModelTests
    {
        private sealed class Host
        {
            public StyleColor Colour;
            public readonly List<ChangeSource> Sets = new List<ChangeSource>();
            public readonly List<string> Group = new List<string>();
            public bool Enabled = true;
            public readonly ColorModel Model;

            public Host(StyleColor c)
            {
                Colour = c;
                Model = new ColorModel(() => Colour, (x, s) =>
                {
                    Colour = x;
                    Sets.Add(s);
                }, () => Enabled, () => Group.Add("begin"), () => Group.Add("end")) { Label = "Background" };
            }
        }

        private static void Near(StyleColor a, StyleColor b)
        {
            Assert.Equal(a.R, b.R, 4);
            Assert.Equal(a.G, b.G, 4);
            Assert.Equal(a.B, b.B, 4);
            Assert.Equal(a.A, b.A, 4);
        }

        [Fact]
        public void HsvOfTheColourIsReadAtOnce()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            Assert.Equal(0f, h.Model.Hue, 4);
            Assert.Equal(1f, h.Model.Saturation, 4);
            Assert.Equal(1f, h.Model.Brightness, 4);
            h = new Host(new StyleColor(0, 0, 1));
            Assert.Equal(4f / 6f, h.Model.Hue, 4);
        }

        [Fact]
        public void TheConversionsRoundTripOverAGrid()
        {
            for (int i = 0; i <= 10; i++)
            for (int j = 1; j <= 10; j++)
            for (int k = 1; k <= 10; k++)
            {
                StyleColor c = ColorModel.FromHsv(i / 10f, j / 10f, k / 10f);
                ColorModel.RgbToHsv(c, out float hue, out float sat, out float val);
                Assert.Equal(j / 10f, sat, 3);
                Assert.Equal(k / 10f, val, 3);
                Assert.True(Math.Abs(hue - i / 10f % 1f) < 1e-3 || Math.Abs(Math.Abs(hue - i / 10f) - 1) < 1e-3);
            }
        }

        [Fact]
        public void TheSquareSetsSaturationAndBrightnessAndKeepsTheAlphaAndTheHue()
        {
            var h = new Host(new StyleColor(1, 0, 0, 0.25f));
            Assert.True(h.Model.Pick(ColorPart.Area, 0.5f, 0.5f, ChangeSource.Pointer));
            Near(ColorModel.FromHsv(0, 0.5f, 0.5f).WithAlpha(0.25f), h.Colour);
            Assert.Equal(new[] { ChangeSource.Pointer }, h.Sets.ToArray());
        }

        [Fact]
        public void TheHueIsKeptWhileTheColourIsBlackOrGrey()
        {
            var h = new Host(new StyleColor(0, 1, 0));
            float hue = h.Model.Hue;
            h.Model.Pick(ColorPart.Area, 0.5f, 0, ChangeSource.Pointer);
            Assert.Equal(0f, h.Colour.G);
            Assert.Equal(hue, h.Model.Hue, 4);
            h.Model.Pick(ColorPart.Area, 0, 0.5f, ChangeSource.Pointer);
            Assert.Equal(hue, h.Model.Hue, 4);
            h.Model.Pick(ColorPart.Area, 1, 1, ChangeSource.Pointer);
            Near(new StyleColor(0, 1, 0), h.Colour);
        }

        [Fact]
        public void AHuePickOnAGreyKeepsThePickedHueEvenThoughTheColourIsTheSame()
        {
            var h = new Host(new StyleColor(0.5f, 0.5f, 0.5f));
            var fired = 0;
            h.Model.ValueChanged += _ => fired++;
            h.Model.Pick(ColorPart.Hue, 0, 0.6f, ChangeSource.Pointer);
            Assert.Equal(0.6f, h.Model.Hue, 4);
            Assert.Equal(0, fired);
            Assert.Single(h.Sets);
        }

        [Fact]
        public void ABarSetsItsChannelOnly()
        {
            var h = new Host(new StyleColor(0.1f, 0.2f, 0.3f, 0.4f));
            h.Model.Pick(ColorPart.Green, 0.9f, 0, ChangeSource.Pointer);
            Near(new StyleColor(0.1f, 0.9f, 0.3f, 0.4f), h.Colour);
            h.Model.Pick(ColorPart.Alpha, 1, 0, ChangeSource.Pointer);
            Near(new StyleColor(0.1f, 0.9f, 0.3f, 1), h.Colour);
        }

        [Fact]
        public void ADragIsOneGroupAndTheReasonIsDrag()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            var reasons = new List<ChangeReason>();
            h.Model.ValueChanged += c => reasons.Add(c.Reason);
            h.Model.Pick(ColorPart.Area, 0.2f, 0.8f, ChangeSource.Pointer);
            Assert.True(h.Model.BeginDrag(ColorPart.Area));
            Assert.False(h.Model.BeginDrag(ColorPart.Hue));
            Assert.Equal(PartFlags.Grabbed, h.Model.Flags(ColorModel.AreaSlot, 0));
            h.Model.Pick(ColorPart.Area, 0.4f, 0.8f, ChangeSource.Pointer);
            Assert.True(h.Model.EndDrag());
            Assert.False(h.Model.EndDrag());
            Assert.Equal(new[] { "begin", "end" }, h.Group);
            Assert.Equal(new[] { ChangeReason.ItemPress, ChangeReason.Drag }, reasons.ToArray());
            Assert.Equal(ChangeReason.Drag, h.Model.LastReason);
            Assert.Equal(ChangeSource.Pointer, h.Model.LastSource);
        }

        [Fact]
        public void AChangeFromOutsideIsReportedAsTheProgram()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            ValueChange<StyleColor> got = default(ValueChange<StyleColor>);
            h.Model.ValueChanged += c => got = c;
            h.Colour = new StyleColor(0, 0, 1);
            Assert.True(h.Model.Sync());
            Assert.Equal(ChangeSource.Program, got.Source);
            Assert.Equal(4f / 6f, h.Model.Hue, 4);
        }

        [Fact]
        public void AChangeBelowUnitysColourToleranceIsNoChange()
        {
            var h = new Host(new StyleColor(0.5f, 0.5f, 0.5f));
            h.Colour = new StyleColor(0.500001f, 0.5f, 0.5f);
            Assert.False(h.Model.Sync());
            h.Colour = new StyleColor(0.51f, 0.5f, 0.5f);
            Assert.True(h.Model.Sync());
        }

        [Fact]
        public void ADisabledPickerRefusesEveryPick()
        {
            var h = new Host(new StyleColor(1, 0, 0)) { Enabled = false };
            Assert.False(h.Model.Pick(ColorPart.Red, 0.5f, 0, ChangeSource.Agent));
            Assert.False(h.Model.Pick(ColorPart.Area, 0.5f, 0.5f, ChangeSource.Agent));
            Assert.False(h.Model.SetText("#00ff00", ChangeSource.Agent));
            Assert.Empty(h.Sets);
            Assert.Equal(1f, h.Model.Saturation, 4);
        }

        [Theory]
        [InlineData("#ff8000", 1f, 0.5019608f, 0f, 0.3f)]
        [InlineData("ff800080", 1f, 0.5019608f, 0f, 0.5019608f)]
        [InlineData("0.2, 0.4 0.6", 0.2f, 0.4f, 0.6f, 0.3f)]
        [InlineData("0.2,0.4,0.6,0.8", 0.2f, 0.4f, 0.6f, 0.8f)]
        [InlineData("RGBA(0.100, 0.200, 0.300, 0.400)", 0.1f, 0.2f, 0.3f, 0.4f)]
        public void TextIsAHexColourOrItsChannels(string text, float r, float g, float b, float a)
        {
            Assert.True(ColorModel.TryParse(text, 0.3f, out StyleColor c));
            Near(new StyleColor(r, g, b, a), c);
        }

        [Theory]
        [InlineData("")]
        [InlineData("#12345")]
        [InlineData("#gg0000")]
        [InlineData("1,2,3")]
        [InlineData("0.1,0.2")]
        [InlineData("nan,0,0")]
        public void ATextThatIsNoColourIsRefused(string text)
        {
            Assert.False(ColorModel.TryParse(text, 1, out _));
        }

        [Fact]
        public void TheHexAndTheTextWriteTheColourBack()
        {
            var c = new StyleColor(1, 0.5f, 0, 0.25f);
            Assert.Equal("#FF800040", ColorModel.ToHex(c));
            Assert.Equal("RGBA(1.000, 0.500, 0.000, 0.250)", ColorModel.ToText(c));
            Assert.True(ColorModel.TryParse(ColorModel.ToText(c), 1, out StyleColor back));
            Near(c, back);
        }

        [Fact]
        public void SetChannelSetsOneChannelAndBringsTheValueIntoRange()
        {
            var h = new Host(new StyleColor(0.1f, 0.2f, 0.3f));
            Assert.True(h.Model.SetChannel(ColorChannel.Red, 2, ChangeSource.Agent));
            Assert.Equal(1f, h.Colour.R);
            Assert.False(h.Model.SetChannel(ColorChannel.Red, float.NaN, ChangeSource.Agent));
            Assert.True(h.Model.SetChannel(ColorChannel.Saturation, 0, ChangeSource.Agent));
            Assert.Equal(h.Colour.R, h.Colour.G, 4);
            Assert.Equal(ChangeSource.Agent, h.Model.LastSource);
            Assert.Equal(ChangeReason.ItemPress, h.Model.LastReason);
        }

        [Fact]
        public void SetTextWithNoAlphaKeepsTheAlpha()
        {
            var h = new Host(new StyleColor(0, 0, 0, 0.5f));
            Assert.True(h.Model.SetText("#ff0000", ChangeSource.Agent));
            Near(new StyleColor(1, 0, 0, 0.5f), h.Colour);
            Assert.False(h.Model.SetText("red", ChangeSource.Agent));
        }

        [Fact]
        public void KeysMoveByAHundredthAndEndsAndTheSquareUsesBothAxes()
        {
            var h = new Host(ColorModel.FromHsv(0.5f, 0.5f, 0.5f));
            h.Model.Key(ColorModel.AreaSlot, 0, PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(0.51f, h.Model.Saturation, 3);
            h.Model.Key(ColorModel.AreaSlot, 0, PartKey.PageUp, ChangeSource.Keyboard);
            Assert.Equal(0.6f, h.Model.Brightness, 3);
            h.Model.Key(ColorModel.HueSlot, 0, PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(0.51f, h.Model.Hue, 3);
            h.Model.Key(ColorModel.HueSlot, 0, PartKey.End, ChangeSource.Keyboard);
            // the end of the bar is red again, as the hue 0 is
            Assert.Equal(0f, h.Model.Hue, 3);
            Assert.Equal(ChangeReason.ListNavigation, h.Model.LastReason);
            h.Model.Key(ColorModel.BarSlot, 3, PartKey.Home, ChangeSource.Keyboard);
            Assert.Equal(0f, h.Colour.A);
            Assert.False(h.Model.Key(ColorModel.SwatchSlot, 0, PartKey.Right, ChangeSource.Keyboard));
            Assert.False(h.Model.Key(ColorModel.AreaSlot, 0, PartKey.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void ThePartsAreDescribedAndTheGrabbedPartIsMarked()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            var parts = new List<PartDescription>();
            h.Model.Describe(parts);
            Assert.Equal(new[] { "picker", "area", "hue", "swatch", "red", "green", "blue", "alpha" }, parts.Select(p => p.Name).ToArray());
            Assert.Equal("hue Background", parts[2].Label);
            h.Model.BeginDrag(ColorPart.Blue);
            parts.Clear();
            h.Model.Describe(parts);
            Assert.Equal(new[] { "blue" }, parts.Where(p => (p.Flags & PartFlags.Grabbed) != 0).Select(p => p.Name).ToArray());
        }

        [Fact]
        public void PartsChangedFiresWhenADragOpensAndWhenTheEnabledStateMoves()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            int fired = 0;
            h.Model.PartsChanged += () => fired++;
            h.Model.BeginDrag(ColorPart.Hue);
            h.Model.EndDrag();
            Assert.Equal(2, fired);
            h.Enabled = false;
            h.Model.Sync();
            Assert.Equal(3, fired);
            Assert.False(PartProps.Enabled(h.Model));
        }

        [Fact]
        public void ReadingThePartsAllocatesNothingAndTheRootIsAlwaysThere()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            for (int s = 0; s < h.Model.SlotCount; s++) Assert.True(h.Model.ItemCount(s) > 0);
            h.Model.BeginDrag(ColorPart.Hue);
            ColorModel m = h.Model;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int s = 0; s < m.SlotCount; s++)
                for (int i = 0; i < m.ItemCount(s); i++)
                {
                    m.Flags(s, i);
                    m.LabelOf(s, i);
                }
            });
        }

        [Fact]
        public void AnAgentSetDuringAPointerDragIsAPressNotADrag()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            h.Model.BeginDrag(ColorPart.Area);
            h.Model.Pick(ColorPart.Area, 0.5f, 0.5f, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.Drag, h.Model.LastReason);
            h.Model.SetChannel(ColorChannel.Red, 0.2f, ChangeSource.Agent);
            Assert.Equal(ChangeReason.ItemPress, h.Model.LastReason);
            h.Model.SetText("#00ff00", ChangeSource.Program);
            Assert.Equal(ChangeReason.Programmatic, h.Model.LastReason);
        }

        [Fact]
        public void TheProgramsAndAnUndosSetHaveTheReasonTheirSourceImplies()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            h.Model.SetChannel(ColorChannel.Red, 0.2f, ChangeSource.Program);
            Assert.Equal(ChangeReason.Programmatic, h.Model.LastReason);
            h.Model.SetChannel(ColorChannel.Hue, 0.5f, ChangeSource.Undo);
            Assert.Equal(ChangeReason.Undo, h.Model.LastReason);
            h.Model.SetText("#0000ff", ChangeSource.Keyboard);
            Assert.Equal(ChangeReason.ItemPress, h.Model.LastReason);
        }

        [Fact]
        public void ARefusedPickLeavesTheHueSaturationAndBrightnessAsTheyWere()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            h.Model.Value.Allow = (c, s) => c.G < 0.5f; // no green
            int hsv = 0;
            h.Model.HsvChanged += () => hsv++;
            float hue = h.Model.Hue, sat = h.Model.Saturation, bright = h.Model.Brightness;
            Assert.False(h.Model.Pick(ColorPart.Hue, 0, 1f / 3, ChangeSource.Pointer)); // a green hue
            Assert.False(h.Model.SetChannel(ColorChannel.Hue, 1f / 3, ChangeSource.Agent));
            Assert.Equal(hue, h.Model.Hue);
            Assert.Equal(sat, h.Model.Saturation);
            Assert.Equal(bright, h.Model.Brightness);
            Assert.Equal(0, hsv);
            Assert.Empty(h.Sets);
            Assert.True(h.Model.Pick(ColorPart.Area, 1, 0.5f, ChangeSource.Pointer)); // a darker red: allowed
            Assert.Equal(0.5f, h.Model.Brightness, 4);
        }

        [Fact]
        public void TheCommitsReasonIsDragForTheDragAndItemPressForThePressAndTheAgent()
        {
            var path = new CommitPath("Window", () => 0);
            StyleColor colour = new StyleColor(1, 0, 0);
            CommitTarget<StyleColor> t = null;
            t = path.Target("ColorPicker", () => colour, x => colour = x);
            var m = new ColorModel(() => colour, (c, s) => t.Set(c, s));
            t.Model = m;
            var reasons = new List<ChangeReason>();
            path.Committed += c => reasons.Add(c.Reason);
            m.Pick(ColorPart.Area, 0.5f, 0.5f, ChangeSource.Pointer);
            m.BeginDrag(ColorPart.Area);
            m.Pick(ColorPart.Area, 0.6f, 0.6f, ChangeSource.Pointer);
            m.EndDrag();
            Assert.Null(ControlActions.Run(t, "channel", new[] { "r", "0.3" }));
            Assert.Equal(new[] { ChangeReason.ItemPress, ChangeReason.Drag, ChangeReason.ItemPress }, reasons.ToArray());
        }

        [Fact]
        public void AHueSetOnAGreyRaisesHsvChangedAndTheColourStaysTheSame()
        {
            var h = new Host(new StyleColor(0.5f, 0.5f, 0.5f));
            int hsv = 0, value = 0;
            h.Model.HsvChanged += () => hsv++;
            h.Model.ValueChanged += _ => value++;
            Assert.Null(ControlActions.Run(TargetOf(h), "channel", new[] { "h", "0.4" }));
            Assert.Equal(0.4f, h.Model.Hue, 4);
            Assert.Equal((1, 0), (hsv, value));
            h.Model.Key(ColorModel.HueSlot, 0, PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(0.41f, h.Model.Hue, 4);
            Assert.Equal((2, 0), (hsv, value));
            h.Model.Pick(ColorPart.Hue, 0, 0.41f, ChangeSource.Pointer);
            Assert.Equal(2, hsv);
        }

        private static CommitTarget TargetOf(Host h)
        {
            var path = new CommitPath("Window", () => 0);
            CommitTarget<StyleColor> t = path.Target("ColorPicker", () => h.Colour, x => h.Colour = x);
            t.Model = h.Model;
            return t;
        }

        [Fact]
        public void KeysDoNothingWhileTheColourIsDisabledOrReadOnly()
        {
            var h = new Host(new StyleColor(0.5f, 0.2f, 0.1f)) { Enabled = false };
            Assert.False(h.Model.Key(ColorModel.AreaSlot, 0, PartKey.Right, ChangeSource.Keyboard));
            Assert.False(h.Model.Key(ColorPart.Red, PartKey.End, ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
            h.Enabled = true;
            h.Model.Value.ReadOnlyWhen = () => true;
            Assert.False(h.Model.Key(ColorModel.HueSlot, 0, PartKey.Left, ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
        }

        [Theory]
        [InlineData("nan")]
        [InlineData("NaN")]
        [InlineData("Infinity")]
        [InlineData("-Infinity")]
        public void AChannelValueThatIsNoFiniteNumberGetsTheNumberMessage(string value)
        {
            var h = new Host(new StyleColor(0.1f, 0.2f, 0.3f));
            Assert.Equal("channel takes a number from 0 to 1", ControlActions.Run(TargetOf(h), "channel", new[] { "r", value }));
            Near(new StyleColor(0.1f, 0.2f, 0.3f), h.Colour);
        }

        [Fact]
        public void ExtraArgumentsToAChannelAreRefusedWithAMessage()
        {
            var h = new Host(new StyleColor(0.1f, 0.2f, 0.3f));
            string message = ControlActions.Run(TargetOf(h), "channel", new[] { "r", "0.5", "0.7" });
            Assert.Contains("nothing else", message);
            Near(new StyleColor(0.1f, 0.2f, 0.3f), h.Colour);
        }

        [Fact]
        public void TheBridgeReadsTheLiveColourNotTheLastSync()
        {
            var h = new Host(new StyleColor(1, 0, 0));
            CommitTarget t = TargetOf(h);
            h.Colour = new StyleColor(0, 1, 0);
            Assert.Equal("RGBA(0.000, 1.000, 0.000, 1.000)", ControlInfo.Of(t).Value);
        }

        [Fact]
        public void TextIsReadAndWrittenInvariantUnderACommaDecimalCulture()
        {
            System.Globalization.CultureInfo before = System.Threading.Thread.CurrentThread.CurrentCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            try
            {
                Assert.True(ColorModel.TryParse("0,1,0", 0.5f, out StyleColor a));
                Near(new StyleColor(0, 1, 0, 0.5f), a);
                Assert.True(ColorModel.TryParse("0.1, 0.2, 0.3", 1, out StyleColor b));
                Near(new StyleColor(0.1f, 0.2f, 0.3f), b);
                Assert.False(ColorModel.TryParse("0,5", 1, out _));
                Assert.Equal("RGBA(0.500, 0.250, 0.000, 1.000)", ColorModel.ToText(new StyleColor(0.5f, 0.25f, 0)));
                Assert.Equal("#FF8000FF", ColorModel.ToHex(new StyleColor(1, 0.5f, 0)));
                var h = new Host(new StyleColor(0, 0, 0));
                Assert.Null(ControlActions.Run(TargetOf(h), "channel", new[] { "b", "0.5" }));
                Assert.Equal(0.5f, h.Colour.B, 4);
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = before;
            }
        }

        // ---- the bridge ----

        private static (CommitTarget t, Host host) Target(StyleColor c)
        {
            var host = new Host(c);
            var path = new CommitPath("Window", () => 0);
            CommitTarget<StyleColor> t = path.Target("ColorPicker", () => host.Colour, x => host.Colour = x);
            t.Model = host.Model;
            // the model's setter above is the host's: the target is what the bridge sees, and writes through the model
            return (t, host);
        }

        [Fact]
        public void TheBridgeSeesAColourKindWithSetAndChannel()
        {
            (CommitTarget t, _) = Target(new StyleColor(1, 0.5f, 0, 1));
            ControlInfo i = ControlInfo.Of(t);
            Assert.Equal("colour", i.Kind);
            Assert.Equal(new[] { "set", "channel" }, i.Actions);
            Assert.Equal("Background", i.Label);
            Assert.Equal("RGBA(1.000, 0.500, 0.000, 1.000)", i.Value);
            Assert.Equal("colour", ControlInfo.KindOf(t));
        }

        [Fact]
        public void AnAgentSetsAColourByHexByChannelsAndByItsOwnText()
        {
            (CommitTarget t, Host h) = Target(new StyleColor(0, 0, 0, 0.5f));
            Assert.Null(ControlActions.Run(t, "set", new[] { "#00ff00" }));
            Near(new StyleColor(0, 1, 0, 0.5f), h.Colour);
            Assert.Null(ControlActions.Run(t, "set", new[] { "0.1", "0.2", "0.3", "0.4" }));
            Near(new StyleColor(0.1f, 0.2f, 0.3f, 0.4f), h.Colour);
            Assert.Null(ControlActions.Run(t, "set", new[] { ControlInfo.Of(t).Value }));
            Near(new StyleColor(0.1f, 0.2f, 0.3f, 0.4f), h.Colour);
            Assert.All(h.Sets, s => Assert.Equal(ChangeSource.Agent, s));
        }

        [Fact]
        public void AnAgentSetsOneChannel()
        {
            (CommitTarget t, Host h) = Target(new StyleColor(0.1f, 0.2f, 0.3f));
            Assert.Null(ControlActions.Run(t, "channel", new[] { "blue", "0.9" }));
            Near(new StyleColor(0.1f, 0.2f, 0.9f), h.Colour);
            Assert.Null(ControlActions.Run(t, "channel", new[] { "a", "0.5" }));
            Assert.Equal(0.5f, h.Colour.A, 4);
            Assert.Null(ControlActions.Run(t, "channel", new[] { "s", "0" }));
            Assert.Equal(h.Colour.R, h.Colour.B, 4);
            Assert.Equal(ChangeReason.ItemPress, h.Model.LastReason);
        }

        [Fact]
        public void TheColourActionsRefuseWhatTheyCannotTake()
        {
            (CommitTarget t, Host h) = Target(new StyleColor(0.1f, 0.2f, 0.3f));
            Assert.Contains("set takes", ControlActions.Run(t, "set", new[] { "purple" }));
            Assert.Contains("set takes", ControlActions.Run(t, "set", new[] { "2,0,0" }));
            Assert.Contains("no channel", ControlActions.Run(t, "channel", new[] { "x", "0.5" }));
            Assert.Contains("0 to 1", ControlActions.Run(t, "channel", new[] { "r", "7" }));
            Assert.Contains("channel takes", ControlActions.Run(t, "channel", new[] { "r" }));
            Assert.Contains("no action", ControlActions.Run(t, "flip", new string[0]));
            Near(new StyleColor(0.1f, 0.2f, 0.3f), h.Colour);
            h.Enabled = false;
            Assert.Equal("the control is disabled", ControlActions.Run(t, "set", new[] { "#ffffff" }));
        }

        [Fact]
        public void ChannelIsRefusedOnAControlThatIsNotAColour()
        {
            var path = new CommitPath("Window", () => 0);
            CommitTarget<bool> t = path.Target("Switch", () => true, x => { });
            Assert.Contains("no action", ControlActions.Run(t, "channel", new[] { "r", "1" }));
        }
    }
}
