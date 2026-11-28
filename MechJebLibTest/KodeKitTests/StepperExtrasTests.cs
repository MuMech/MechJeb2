/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Globalization;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>The stepper's opt-in extras: scrub, wheel, small step and percent (<see cref="StepperModel"/>).</summary>
    public class StepperExtrasTests
    {
        private sealed class Model
        {
            public double Value = 100;
            public string Text = "100";
            public double Step = 10;
            public bool Parsed = true;
            public readonly List<double> Adds = new List<double>();

            public void Add(double d)
            {
                Value += d;
                Text = Value.ToString(CultureInfo.InvariantCulture);
                Adds.Add(d);
            }

            public void SetText(string s)
            {
                Text = s;
                Parsed = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v);
                if (Parsed) Value = v;
            }
        }

        private static (Model m, StepperModel s) Make(bool scrub = false)
        {
            var m = new Model();
            return (m, new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Scrub = scrub, Label = "Altitude" });
        }

        private static (Model m, StepperModel s, List<string> group) MakeScrub()
        {
            var m = new Model();
            var group = new List<string>();
            var s = new StepperModel(() => m.Text, (t, src) => m.SetText(t), (d, src) => m.Add(d), () => m.Step, () => m.Parsed,
                () => group.Add("begin"), () => group.Add("end")) { Scrub = true, Label = "Altitude" };
            return (m, s, group);
        }

        [Fact]
        public void RightCtrlIsNotABigModifierOnAButtonOrAKey()
        {
            (Model m, StepperModel s) = Make();
            Assert.False(StepperModel.BigOnButton(StepperModifiers.RightCtrl));
            Assert.False(StepperModel.BigOnKey(StepperModifiers.RightCtrl));
            s.PressButton(1, StepperModifiers.RightCtrl, ChangeSource.Pointer);
            s.Key(PartKey.Up, StepperModifiers.RightCtrl, ChangeSource.Keyboard);
            Assert.Equal(new[] { 10.0, 10.0 }, m.Adds);
        }

        [Fact]
        public void AStepperScrubsWheelsAndStepsSmallOnlyWhenAskedTo()
        {
            (Model m, StepperModel s) = Make();
            Assert.False(s.Scrub);
            Assert.False(s.WheelSteps);
            Assert.False(s.SmallStep);
            Assert.False(s.Percent);
            Assert.False(s.BeginScrub());
            Assert.False(s.Scrubbing);
            Assert.False(s.WheelBy(1, ChangeSource.Pointer));
            Assert.Equal("100", s.Text);
            Assert.Empty(m.Adds);
        }

        [Fact]
        public void AScrubAddsAStepForEveryPixelsPerStepDragged()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.PixelsPerStep = 10;
            Assert.True(s.BeginScrub());
            Assert.True(s.ScrubBy(25, StepperModifiers.None, ChangeSource.Pointer));
            Assert.Equal(new[] { 20.0 }, m.Adds);
            Assert.True(s.ScrubBy(-45, StepperModifiers.None, ChangeSource.Pointer));
            Assert.Equal(new[] { 20.0, -40.0 }, m.Adds);
        }

        [Fact]
        public void TheLeftoverOfAScrubMoveCarriesToTheNext()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.PixelsPerStep = 10;
            s.BeginScrub();
            Assert.False(s.ScrubBy(4, StepperModifiers.None, ChangeSource.Pointer));
            Assert.False(s.ScrubBy(4, StepperModifiers.None, ChangeSource.Pointer));
            Assert.True(s.ScrubBy(4, StepperModifiers.None, ChangeSource.Pointer));
            Assert.Equal(new[] { 10.0 }, m.Adds);
        }

        [Fact]
        public void ThePartOfAStepLeftAfterAMoveCountsTowardTheNextStep()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.PixelsPerStep = 10;
            s.BeginScrub();
            s.ScrubBy(15, StepperModifiers.None, ChangeSource.Pointer);
            s.ScrubBy(5, StepperModifiers.None, ChangeSource.Pointer);
            Assert.Equal(new[] { 10.0, 10.0 }, m.Adds);
        }

        [Fact]
        public void AScrubIsOneGroupWithTheDragReasonAndThePointerSource()
        {
            (Model m, StepperModel s, List<string> group) = MakeScrub();
            s.BeginScrub();
            Assert.False(s.BeginScrub());
            s.ScrubBy(16, StepperModifiers.None, ChangeSource.Pointer);
            Assert.Equal(ChangeReason.Drag, s.LastReason);
            Assert.Equal(ChangeSource.Pointer, s.LastSource);
            s.ScrubBy(16, StepperModifiers.None, ChangeSource.Pointer);
            Assert.True(s.EndScrub());
            Assert.False(s.EndScrub());
            Assert.Equal(new[] { "begin", "end" }, group);
            Assert.Equal(2, m.Adds.Count);
        }

        [Fact]
        public void AScrubOnACommitPathIsOneCommit()
        {
            var path = new CommitPath("w", () => 1);
            var m = new Model();
            CommitTarget<string> t = path.Target("Stepper", () => m.Text, m.SetText);
            var s = new StepperModel(() => m.Text, t.Set, (d, src) => t.Apply(d, m.Add, src), () => m.Step, null, () => t.BeginGroup(true), t.EndGroup) { Scrub = true };
            var settled = new List<Commit>();
            path.Settled += settled.Add;
            s.BeginScrub();
            s.ScrubBy(8, StepperModifiers.None, ChangeSource.Pointer);
            s.ScrubBy(8, StepperModifiers.None, ChangeSource.Pointer);
            s.ScrubBy(8, StepperModifiers.None, ChangeSource.Pointer);
            s.EndScrub();
            Assert.Single(settled);
            Assert.Equal("100", settled[0].Old);
            Assert.Equal("130", settled[0].New);
            Assert.Equal("130", m.Text);
        }

        [Fact]
        public void AScrubWithTheBigModifierAddsTenSteps()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.BeginScrub();
            s.ScrubBy(8, StepperModifiers.RightShift, ChangeSource.Pointer);
            s.ScrubBy(8, StepperModifiers.Alt, ChangeSource.Pointer);
            s.ScrubBy(8, StepperModifiers.LeftShift, ChangeSource.Pointer);
            Assert.Equal(new[] { 100.0, 100.0, 10.0 }, m.Adds);
        }

        [Fact]
        public void ARightCtrlScrubAddsATenthOfAStepOnlyWhenSmallStepIsOn()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.BeginScrub();
            s.ScrubBy(8, StepperModifiers.RightCtrl, ChangeSource.Pointer);
            s.SmallStep = true;
            s.ScrubBy(8, StepperModifiers.RightCtrl, ChangeSource.Pointer);
            s.ScrubBy(8, StepperModifiers.RightCtrl | StepperModifiers.Alt, ChangeSource.Pointer);
            Assert.Equal(new[] { 10.0, 1.0, 1.0 }, m.Adds);
        }

        [Fact]
        public void AScrubMakesNoChangeWhileDisabledOrWhenTheOwnerRefuses()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.BeginScrub();
            s.Allow = (d, src) => false;
            Assert.False(s.ScrubBy(16, StepperModifiers.None, ChangeSource.Pointer));
            s.Allow = null;
            s.EnabledWhen = () => false;
            Assert.False(s.ScrubBy(16, StepperModifiers.None, ChangeSource.Pointer));
            s.EndScrub();
            Assert.False(s.BeginScrub());
            Assert.Empty(m.Adds);
        }

        [Fact]
        public void AScrubNeedsBeginScrubAndTurningScrubOffEndsIt()
        {
            (Model m, StepperModel s, List<string> group) = MakeScrub();
            Assert.False(s.ScrubBy(16, StepperModifiers.None, ChangeSource.Pointer));
            s.BeginScrub();
            s.Scrub = false;
            Assert.False(s.Scrubbing);
            Assert.False(s.ScrubBy(16, StepperModifiers.None, ChangeSource.Pointer));
            Assert.Equal(new[] { "begin", "end" }, group);
            Assert.Empty(m.Adds);
        }

        [Fact]
        public void ANonPositivePixelsPerStepIsTheDefault()
        {
            (_, StepperModel s, _) = MakeScrub();
            s.PixelsPerStep = 0;
            Assert.Equal(StepperModel.DefaultPixelsPerStep, s.PixelsPerStep);
            s.PixelsPerStep = float.NaN;
            Assert.Equal(StepperModel.DefaultPixelsPerStep, s.PixelsPerStep);
        }

        [Fact]
        public void TheWheelIsOffByDefaultAndOnlyStepsWhileTheFieldIsFocused()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            bool focused = false;
            s.FocusedWhen = () => focused;
            Assert.False(s.WheelBy(1, ChangeSource.Pointer));
            s.WheelSteps = true;
            Assert.False(s.WheelBy(1, ChangeSource.Pointer));
            focused = true;
            Assert.True(s.WheelBy(1, ChangeSource.Pointer));
            Assert.True(s.WheelBy(-3, ChangeSource.Pointer));
            Assert.Equal(new[] { 10.0, -30.0 }, m.Adds);
            Assert.Equal(ChangeReason.Step, s.LastReason);
        }

        [Fact]
        public void TheWheelDoesNothingWithoutAnOwnerFocus()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.WheelSteps = true;
            Assert.False(s.WheelBy(1, ChangeSource.Pointer));
            Assert.Empty(m.Adds);
        }

        [Fact]
        public void AWheelTickIsAStepAndTheModifiersScaleIt()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.WheelSteps = true;
            s.SmallStep = true;
            s.FocusedWhen = () => true;
            s.WheelBy(1, ChangeSource.Pointer);
            s.WheelBy(1, StepperModifiers.RightShift, ChangeSource.Pointer);
            s.WheelBy(-1, StepperModifiers.RightCtrl, ChangeSource.Pointer);
            Assert.False(s.WheelBy(0, ChangeSource.Pointer));
            Assert.False(s.WheelBy(double.NaN, ChangeSource.Pointer));
            Assert.Equal(new[] { 10.0, 100.0, -1.0 }, m.Adds);
        }

        [Fact]
        public void AWheelsFractionsOfATickAddUpToAStepAndAreNotAStepEach()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.WheelSteps = true;
            s.FocusedWhen = () => true;
            Assert.False(s.WheelBy(0.3, ChangeSource.Pointer));
            Assert.False(s.WheelBy(0.3, ChangeSource.Pointer));
            Assert.True(s.WheelBy(0.4, ChangeSource.Pointer));
            Assert.Equal(new[] { 10.0 }, m.Adds);
            // 2.6 ticks are two steps and the 0.6 stays for the next turn
            Assert.True(s.WheelBy(2.6, ChangeSource.Pointer));
            Assert.Equal(new[] { 10.0, 20.0 }, m.Adds);
            Assert.True(s.WheelBy(0.4, ChangeSource.Pointer));
            Assert.Equal(new[] { 10.0, 20.0, 10.0 }, m.Adds);
        }

        [Fact]
        public void AWheelsLeftoverIsDroppedWhenTheTurnChangesDirection()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.WheelSteps = true;
            s.FocusedWhen = () => true;
            s.WheelBy(0.6, ChangeSource.Pointer);
            Assert.False(s.WheelBy(-0.6, ChangeSource.Pointer));
            Assert.True(s.WheelBy(-0.4, ChangeSource.Pointer));
            Assert.Equal(new[] { -10.0 }, m.Adds);
        }

        [Fact]
        public void AWheelsLeftoverIsDroppedWhenTheFieldLosesTheKeyboard()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            bool focused = true;
            s.WheelSteps = true;
            s.FocusedWhen = () => focused;
            s.WheelBy(0.6, ChangeSource.Pointer);
            focused = false;
            Assert.False(s.WheelBy(0.1, ChangeSource.Pointer));
            focused = true;
            Assert.False(s.WheelBy(0.6, ChangeSource.Pointer));
            Assert.Empty(m.Adds);
        }

        [Fact]
        public void AWheelIsRefusedWhileDisabled()
        {
            (Model m, StepperModel s, _) = MakeScrub();
            s.WheelSteps = true;
            s.FocusedWhen = () => true;
            s.EnabledWhen = () => false;
            Assert.False(s.WheelBy(1, ChangeSource.Pointer));
            Assert.Empty(m.Adds);
        }

        [Fact]
        public void PercentShowsTheValueTimesOneHundredWithASign()
        {
            var m = new Model { Text = "0.25", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            Assert.Equal("25%", s.Text);
            m.Text = "0.07";
            Assert.Equal("7%", s.Text);
            m.Text = "0.125";
            Assert.Equal("12.5%", s.Text);
        }

        [Fact]
        public void PercentTextTheModelCannotReadIsShownAsItIs()
        {
            var m = new Model { Text = "abc", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step) { Percent = true };
            Assert.Equal("abc", s.Text);
        }

        [Fact]
        public void PercentTypedTextIsGivenToTheModelAsTheFraction()
        {
            var m = new Model { Text = "0.25", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            s.Type("40%", ChangeSource.Keyboard);
            Assert.Equal(0.4, m.Value, 9);
            s.Type(" 12.5 ", ChangeSource.Keyboard);
            Assert.Equal(0.125, m.Value, 9);
            Assert.Equal("12.5%", s.Text);
        }

        [Fact]
        public void PercentTypedTextStaysAsTypedWhileTheEditIsOpen()
        {
            var m = new Model { Text = "0.491", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            s.BeginEdit();
            Assert.Equal("49.1%", s.Text);
            s.Type("49.%", ChangeSource.Keyboard);
            Assert.Equal("49.%", s.Text);
            Assert.Equal(0.49, m.Value, 9);
            s.Type("49.5", ChangeSource.Keyboard);
            Assert.Equal("49.5%", s.Text);
            s.Type("", ChangeSource.Keyboard);
            Assert.Equal("", s.Text);
            s.Type("4%9", ChangeSource.Keyboard);
            Assert.Equal("49%", s.Text);
        }

        [Fact]
        public void PercentTextFormatsFromTheValueOnceTheEditEnds()
        {
            var m = new Model { Text = "0.491", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            s.BeginEdit();
            s.Type("49.%", ChangeSource.Keyboard);
            s.EndEdit();
            Assert.Equal("49%", s.Text);
            Assert.False(s.Editing);
        }

        [Fact]
        public void PercentTextShowsAChangeFromOutsideDuringTheEdit()
        {
            var m = new Model { Text = "0.491", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            s.BeginEdit();
            s.Type("49.%", ChangeSource.Keyboard);
            m.Text = "0.3";
            m.Value = 0.3;
            Assert.Equal("30%", s.Text);
            s.Nudge(1, false, ChangeSource.Keyboard);
            Assert.Equal("31%", s.Text);
        }

        [Fact]
        public void PercentTypedTextWithNoEditOpenFormatsFromTheValue()
        {
            var m = new Model { Text = "0.491", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            s.Type("49.", ChangeSource.Keyboard);
            Assert.Equal("49%", s.Text);
        }

        [Fact]
        public void PlainTextIsTheModelsWhileTheEditIsOpen()
        {
            var m = new Model { Text = "5", Step = 1 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed);
            s.BeginEdit();
            s.Type("5.", ChangeSource.Keyboard);
            Assert.Equal(m.Text, s.Text);
        }

        [Fact]
        public void PercentTypedTextFollowsNumberTextsCommaRule()
        {
            var m = new Model { Text = "0.25", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            s.Type("12,5", ChangeSource.Keyboard);
            Assert.Equal(0.125, m.Value, 9);
            s.Type("40,5%", ChangeSource.Keyboard);
            Assert.Equal(0.405, m.Value, 9);
            s.Type("1,234.5%", ChangeSource.Keyboard);
            Assert.Equal(12.345, m.Value, 9);
            s.Type("1,2,3", ChangeSource.Keyboard);
            Assert.Equal(1.23, m.Value, 9);
        }

        [Fact]
        public void PercentTextThatIsNotANumberGoesToTheModelAsTyped()
        {
            var m = new Model { Text = "0.25", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Percent = true };
            s.Type("abc%", ChangeSource.Keyboard);
            Assert.Equal("abc%", m.Text);
            Assert.True(s.Invalid);
        }

        [Fact]
        public void PercentKeepsTheStepAFractionAndTheModelsValueAFraction()
        {
            var m = new Model { Value = 0.25, Text = "0.25", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step) { Percent = true };
            s.Nudge(1, false, ChangeSource.Pointer);
            Assert.Equal(new[] { 0.01 }, m.Adds);
            Assert.Equal("26%", s.Text);
        }

        [Fact]
        public void TheChangeEventOfAPercentStepperCarriesTheShownText()
        {
            var m = new Model { Value = 0.25, Text = "0.25", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step) { Percent = true };
            var seen = new List<ValueChange<string>>();
            s.ValueChanged += seen.Add;
            s.Nudge(1, false, ChangeSource.Pointer);
            Assert.Equal("25%", seen[0].Old);
            Assert.Equal("26%", seen[0].New);
        }

        [Fact]
        public void ReadingAPercentTextEveryFrameAllocatesNothingOnceItIsMade()
        {
            var m = new Model { Text = "0.25", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step) { Percent = true };
            string first = s.Text;
            bool same = true;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 100; i++) same &= ReferenceEquals(first, s.Text);
            });
            Assert.True(same);
        }

        [Fact]
        public void AScrubAWheelAndAKeyAllocateNothing()
        {
            var m = new Model();
            double sum = 0;
            var s = new StepperModel(() => m.Text, (t, src) => { }, (d, src) => sum += d, () => m.Step) { Scrub = true, WheelSteps = true, SmallStep = true };
            s.FocusedWhen = () => true;
            s.BeginScrub();
            s.ScrubBy(8, StepperModifiers.None, ChangeSource.Pointer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                for (int i = 0; i < 50; i++)
                {
                    s.ScrubBy(i % 2 == 0 ? 8 : -8, StepperModifiers.RightCtrl, ChangeSource.Pointer);
                    s.WheelBy(1, StepperModifiers.None, ChangeSource.Pointer);
                    s.Key(PartKey.Up, ChangeSource.Keyboard);
                    s.Sync();
                }
            });
            Assert.NotEqual(0.0, sum);
        }

        [Fact]
        public void TheScrubAreaIsAPartOnlyWhileScrubIsOnAndGrabbedWhileScrubbed()
        {
            (_, StepperModel s) = Make();
            Assert.Equal(0, s.ItemCount(StepperModel.ScrubSlot));
            s.Scrub = true;
            Assert.Equal(1, s.ItemCount(StepperModel.ScrubSlot));
            Assert.Equal("scrub Altitude", s.LabelOf(StepperModel.ScrubSlot, 0));
            Assert.Equal(PartFlags.None, s.Flags(StepperModel.ScrubSlot, 0));
            s.BeginScrub();
            Assert.Equal(PartFlags.Grabbed, s.Flags(StepperModel.ScrubSlot, 0));
            Assert.False(s.Press(StepperModel.ScrubSlot, 0, ChangeSource.Agent));
        }

        [Fact]
        public void ThePartsVersionMovesWhenScrubIsTurnedOnOrAScrubBegins()
        {
            (_, StepperModel s) = Make();
            int v = s.PartsVersion;
            s.Scrub = true;
            Assert.NotEqual(v, s.PartsVersion);
            v = s.PartsVersion;
            s.BeginScrub();
            Assert.NotEqual(v, s.PartsVersion);
        }
    }
}
