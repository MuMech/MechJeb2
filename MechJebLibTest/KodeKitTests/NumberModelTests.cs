/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>KodeKit's number field with a range (<see cref="NumberModel"/>), without KSP or Unity.</summary>
    public class NumberModelTests
    {
        private sealed class Host
        {
            public          string                    Text    = "20";
            public readonly List<string>              Writes  = new List<string>();
            public readonly List<ValueChange<string>> Changes = new List<ValueChange<string>>();
            public readonly List<string>              Session = new List<string>();
            public          bool                      Enabled = true;
            public          int                       Parses;

            public void Write(string s, ChangeSource source)
            {
                Text = s;
                Writes.Add(s);
            }
        }

        private static (Host h, NumberModel m) Make(string text = "20", double min = 0, double max = double.PositiveInfinity, double step = 0)
        {
            var h = new Host { Text = text };
            var m = new NumberModel(() => h.Text, h.Write, null, null, () => h.Enabled, () => h.Session.Add("begin"), () => h.Session.Add("end"))
                { Min = min, Max = max, Step = step, Label = "Ullage lead" };
            m.ValueChanged += c => h.Changes.Add(c);
            return (h, m);
        }

        [Fact]
        public void ANumberInTheRangeTypedIsWrittenAtOnce()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            Assert.True(m.Type("2", ChangeSource.Keyboard));
            Assert.True(m.Type("25", ChangeSource.Keyboard));
            Assert.Equal(new[] { "2", "25" }, h.Writes);
            Assert.Equal(ChangeReason.Typing, m.LastReason);
            Assert.Equal(2, h.Changes.Count);
            Assert.Equal("25", h.Changes[1].New);
            Assert.True(m.Valid);
        }

        [Fact]
        public void ANumberBelowTheMinimumIsInvalidAndNotWritten()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            Assert.False(m.Type("-5", ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
            Assert.Equal("20", h.Text);
            Assert.Equal("-5", m.Shown);
            Assert.True(m.Invalid);
            Assert.Equal(NumberProblem.BelowMin, m.Problem);
        }

        [Fact]
        public void ANumberAboveTheMaximumIsInvalidAndNotWritten()
        {
            (Host h, NumberModel m) = Make("0", -180, 180);
            m.Begin();
            Assert.False(m.Type("181", ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
            Assert.Equal(NumberProblem.AboveMax, m.Problem);
        }

        [Fact]
        public void TheEndsOfTheRangeAreTaken()
        {
            (_, NumberModel m) = Make("0", -180, 180);
            m.Begin();
            Assert.True(m.Type("-180", ChangeSource.Keyboard));
            Assert.True(m.Type("180", ChangeSource.Keyboard));
            Assert.True(m.Valid);
        }

        [Fact]
        public void ATextThatIsNoNumberIsHeldAndNotWritten()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            Assert.False(m.Type("-", ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
            Assert.Equal(NumberProblem.NotANumber, m.Problem);
        }

        [Fact]
        public void ANumberInTheRangeAfterAnInvalidTextIsWritten()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            m.Type("-5", ChangeSource.Keyboard);
            Assert.True(m.Type("5", ChangeSource.Keyboard));
            Assert.Equal("5", h.Text);
            Assert.True(m.Valid);
        }

        [Fact]
        public void TheValuesOwnTextTypedWritesNothing()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            m.Type("-5", ChangeSource.Agent);
            Assert.False(m.Type("20", ChangeSource.Agent));
            Assert.Empty(h.Writes);
            Assert.True(m.Valid);
            Assert.Equal("20", m.Shown);
        }

        [Fact]
        public void TheDraftIsTheTextTheValueKept()
        {
            var h = new Host();
            // a value that strips junk, as MechJeb's editables do
            var m = new NumberModel(() => h.Text, (s, src) => h.Text = s.Replace("s", ""),
                (string s, out double v) => NumberModel.ParseInvariant(s.Replace("s", ""), out v)) { Min = 0 };
            m.Begin();
            m.Type("12s", ChangeSource.Keyboard);
            Assert.Equal("12", m.Shown);
        }

        [Fact]
        public void EnterOnAnInvalidDraftKeepsTheEditOpen()
        {
            (_, NumberModel m) = Make();
            m.Begin();
            m.Type("-5", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Refused, m.Submit(ChangeSource.Keyboard));
            Assert.True(m.Editing);
            Assert.Equal("-5", m.Shown);
        }

        [Fact]
        public void EnterOnAValidDraftEndsTheEdit()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            m.Type("25", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Committed, m.Submit(ChangeSource.Keyboard));
            Assert.False(m.Editing);
            Assert.Equal(new[] { "begin", "end" }, h.Session);
        }

        [Fact]
        public void AFocusLossDropsAnInvalidDraft()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            m.Type("-5", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Refused, m.Leave(ChangeSource.Keyboard));
            Assert.False(m.Editing);
            Assert.Equal("20", m.Shown);
            Assert.True(m.Valid);
            Assert.Empty(h.Writes);
        }

        [Fact]
        public void EscapeWritesTheOriginalBackWhenTypingChangedTheValue()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            m.Type("25", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Cancelled, m.Cancel(ChangeSource.Keyboard));
            Assert.Equal("20", h.Text);
            Assert.Equal(ChangeReason.Escape, m.LastReason);
        }

        [Fact]
        public void EscapeAfterOnlyAnInvalidDraftWritesNothing()
        {
            (Host h, NumberModel m) = Make();
            m.Begin();
            m.Type("-5", ChangeSource.Keyboard);
            m.Cancel(ChangeSource.Keyboard);
            Assert.Empty(h.Writes);
            Assert.Equal("20", m.Shown);
        }

        [Fact]
        public void AValueOutOfTheRangeIsInvalidWithNoEditOpen()
        {
            (Host h, NumberModel m) = Make("-3");
            m.Sync();
            Assert.True(m.Invalid);
            Assert.Equal(NumberProblem.BelowMin, m.Problem);
            Assert.True((m.Flags(0, 0) & PartFlags.Invalid) != 0);
            h.Text = "3";
            Assert.True(m.Sync());
            Assert.True(m.Valid);
        }

        [Fact]
        public void EnterOnAnUntouchedValueOutOfTheRangeEndsTheEdit()
        {
            (Host h, NumberModel m) = Make("-3");
            m.Begin();
            Assert.Equal(TextEditEnd.Unchanged, m.Submit(ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
        }

        [Fact]
        public void TheValueIsParsedOnlyWhenItsTextChanges()
        {
            var h = new Host();
            var m = new NumberModel(() => h.Text, h.Write, (string s, out double v) =>
            {
                h.Parses++;
                return NumberModel.ParseInvariant(s, out v);
            }) { Min = 0 };
            m.Sync();
            int after = h.Parses;
            m.Sync();
            m.Sync();
            Assert.Equal(after, h.Parses);
            h.Text = "21";
            m.Sync();
            Assert.Equal(after + 1, h.Parses);
        }

        [Fact]
        public void SyncDoesNotAllocate()
        {
            (_, NumberModel m) = Make("-3");
            m.Sync();
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                m.Sync();
                _ = m.Flags(0, 0);
                _ = m.Shown;
            });
        }

        [Fact]
        public void ADisabledOrReadOnlyValueOpensNoEditAndTakesNoText()
        {
            (Host h, NumberModel m) = Make();
            h.Enabled = false;
            Assert.False(m.Begin());
            Assert.False(m.Type("5", ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
        }

        [Fact]
        public void AnEditOnAValueTurnedReadOnlyEnds()
        {
            (Host h, NumberModel m) = Make();
            m.Store.ReadOnlyWhen = () => !h.Enabled;
            m.Begin();
            h.Enabled = false;
            m.Sync();
            Assert.False(m.Editing);
            Assert.Equal(TextEditEnd.Disabled, m.LastEnd);
        }

        [Fact]
        public void ANudgeKeepsToTheGridAndStopsAtTheEnds()
        {
            (Host h, NumberModel m) = Make("8.3", 0, 10, 1);
            Assert.True(m.Nudge(1, ChangeSource.Keyboard));
            Assert.Equal("9", h.Text);
            Assert.Equal(ChangeReason.Step, m.LastReason);
            Assert.True(m.Nudge(1, ChangeSource.Keyboard));
            Assert.Equal("10", h.Text);
            Assert.False(m.Nudge(1, ChangeSource.Keyboard));
            Assert.Equal("10", h.Text);
        }

        [Fact]
        public void ANudgeFromANumberOutOfTheRangeStartsFromTheEndItPassed()
        {
            (Host h, NumberModel m) = Make("-3", 0, 10, 1);
            Assert.True(m.Nudge(1, ChangeSource.Keyboard));
            Assert.Equal("1", h.Text);
        }

        [Fact]
        public void NoStepNoNudge()
        {
            (Host h, NumberModel m) = Make();
            Assert.False(m.Nudge(1, ChangeSource.Keyboard));
            Assert.False(m.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
        }

        [Fact]
        public void UpAndDownNudgeWithAStep()
        {
            (Host h, NumberModel m) = Make("5", 0, 10, 0.5);
            Assert.True(m.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Equal("5.5", h.Text);
            Assert.True(m.Key(PartKey.Down, ChangeSource.Keyboard));
            Assert.Equal("5", h.Text);
        }

        [Fact]
        public void SetTextIsOneEditAndARefusedTextIsCancelled()
        {
            (Host h, NumberModel m) = Make();
            Assert.True(m.SetText("30", ChangeSource.Agent));
            Assert.False(m.Editing);
            Assert.Equal("30", h.Text);
            Assert.False(m.SetText("-1", ChangeSource.Agent));
            Assert.False(m.Editing);
            Assert.Equal("30", h.Text);
            Assert.True(m.Valid);
        }

        [Fact]
        public void TheRangeIsInTheParsersUnit()
        {
            var h = new Host { Text = "50" };
            // a percentage: the text in %, the number a fraction, as an EditableDoubleMult with a 0.01 multiplier
            var m = new NumberModel(() => h.Text, h.Write, (string s, out double v) =>
            {
                bool ok = NumberModel.ParseInvariant(s, out v);
                v *= 0.01;
                return ok;
            }) { Min = 0, Max = 1 };
            m.Begin();
            Assert.True(m.Type("100", ChangeSource.Keyboard));
            Assert.False(m.Type("101", ChangeSource.Keyboard));
            Assert.Equal(NumberProblem.AboveMax, m.Problem);
        }

        [Fact]
        public void TheInvariantParserTakesAPointAndRefusesNaN()
        {
            Assert.True(NumberModel.ParseInvariant("1.5", out double v));
            Assert.Equal(1.5, v);
            Assert.False(NumberModel.ParseInvariant("NaN", out _));
            Assert.Equal("0.1", NumberModel.FormatInvariant(0.1));
        }

        [Fact]
        public void ARangeMakesAModelWithItsSettingsAndTellsWhatItTakes()
        {
            var r = new NumberRange { Min = 0, Max = 10, Step = 2 };
            string text = "4";
            NumberModel m = r.Make(() => text, (s, src) => text = s);
            Assert.Equal(0, m.Min);
            Assert.Equal(10, m.Max);
            Assert.Equal(2, m.Step);
            Assert.True(r.Takes("10"));
            Assert.False(r.Takes("-1"));
            Assert.False(r.Takes("x"));
        }

        // ---- the agent ----

        private static (List<Commit> settled, CommitTarget<string> t, NumberModel m) Target(string text = "20")
        {
            var path    = new CommitPath("Window", () => 0);
            var settled = new List<Commit>();
            path.Settled += settled.Add;
            string v = text;
            CommitTarget<string> t = path.Target("Field", () => v, x => v = x, "Ullage lead");
            NumberModel m = new NumberRange { Min = 0 }.Make(() => v, t.Set);
            m.Label = "Ullage lead";
            t.Model = m;
            return (settled, t, m);
        }

        [Fact]
        public void TheAgentSeesANumberField()
        {
            (_, CommitTarget<string> t, _) = Target();
            ControlInfo info = ControlInfo.Of(t);
            Assert.Equal("number", info.Kind);
            Assert.Equal("Ullage lead", info.Label);
            Assert.Equal("20", info.Value);
            Assert.Equal(new[] { "set" }, info.Actions);
        }

        [Fact]
        public void AnAgentsNumberOutOfTheRangeIsRefusedWithNoCommit()
        {
            (List<Commit> settled, CommitTarget<string> t, NumberModel m) = Target();
            string error = ControlActions.Run(t, "set", new[] { "-5" });
            Assert.Equal("the field does not accept \"-5\": below its minimum 0", error);
            Assert.Empty(settled);
            Assert.Equal("20", m.Value);
            Assert.Null(ControlActions.Run(t, "set", new[] { "30" }));
            Assert.Single(settled);
            Assert.Equal(ChangeSource.Agent, settled[0].Source);
            Assert.Equal("30", m.Value);
        }

        [Fact]
        public void TheRefusalNamesTheMaximum()
        {
            var m = new NumberModel(() => "0", (s, src) => { }) { Min = -180, Max = 180 };
            Assert.Equal("the field does not accept \"200\": above its maximum 180", ControlActions.NumberRefusal(m, "200"));
            Assert.Equal("the field does not accept \"x\"", ControlActions.NumberRefusal(m, "x"));
        }

        [Fact]
        public void BoundsReadInTheUnitTyped()
        {
            // a percent field: typed 0..100, stored 0..1
            var m = new NumberModel(() => "50", (s, src) => { }, (string s, out double v) =>
            {
                bool ok = NumberModel.ParseInvariant(s, out v);
                v *= 0.01;
                return ok;
            }, v => NumberModel.FormatInvariant(System.Math.Round(v / 0.01, 10))) { Min = 0, Max = 1 };
            Assert.Equal("100", m.TextOf(m.Max));
            Assert.Equal("the field does not accept \"150\": above its maximum 100", ControlActions.NumberRefusal(m, "150"));
            Assert.Equal("Infinity", new NumberModel(() => "0", (s, src) => { }).TextOf(double.PositiveInfinity));
        }

        // a UI scale: 0.2..5, written only when the edit ends
        private static (Host h, NumberModel m) AtEnd(string text = "1")
        {
            (Host h, NumberModel m) = Make(text, 0.2, 5, 0.25);
            m.WriteAtEnd = true;
            return (h, m);
        }

        [Fact]
        public void AtEndTypingWritesNothingUntilEnter()
        {
            (Host h, NumberModel m) = AtEnd();
            m.Begin();
            Assert.False(m.Type("1", ChangeSource.Keyboard));
            Assert.False(m.Type("1.5", ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
            Assert.Equal("1.5", m.Shown);
            Assert.Equal("1", m.Value);
            Assert.Equal(TextEditEnd.Committed, m.Submit(ChangeSource.Keyboard));
            Assert.Equal(new[] { "1.5" }, h.Writes);
            Assert.Equal(ChangeReason.Typing, m.LastReason);
            Assert.False(m.Editing);
        }

        [Fact]
        public void AtEndARefusedTextWritesNothingNotEvenItsGoodPrefix()
        {
            (Host h, NumberModel m) = AtEnd();
            m.Begin();
            m.Type("1", ChangeSource.Keyboard);
            m.Type("10", ChangeSource.Keyboard);
            Assert.True(m.Invalid);
            Assert.Equal(NumberProblem.AboveMax, m.Problem);
            Assert.Equal(TextEditEnd.Refused, m.Submit(ChangeSource.Keyboard));
            Assert.True(m.Editing);
            Assert.Equal(TextEditEnd.Refused, m.Leave(ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
            Assert.Equal("1", m.Shown);
        }

        [Fact]
        public void AtEndAFocusLossWritesAValidDraft()
        {
            (Host h, NumberModel m) = AtEnd();
            m.Begin();
            m.Type("2", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Committed, m.Leave(ChangeSource.Keyboard));
            Assert.Equal(new[] { "2" }, h.Writes);
        }

        [Fact]
        public void AtEndEscapeHasNothingToWriteBack()
        {
            (Host h, NumberModel m) = AtEnd();
            m.Begin();
            m.Type("3", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Cancelled, m.Cancel(ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
            Assert.Equal("1", m.Shown);
        }

        [Fact]
        public void AtEndANudgeMovesTheDraftOnly()
        {
            (Host h, NumberModel m) = AtEnd();
            m.Begin();
            Assert.True(m.Nudge(1, ChangeSource.Keyboard));
            Assert.Empty(h.Writes);
            // the grid of 0.25 from the minimum 0.2
            Assert.Equal("1.2", m.Shown);
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(new[] { "1.2" }, h.Writes);
        }

        [Fact]
        public void AtEndAnAgentsSetIsOneWriteOrNone()
        {
            (Host h, NumberModel m) = AtEnd();
            Assert.False(m.SetText("10", ChangeSource.Agent));
            Assert.Empty(h.Writes);
            Assert.True(m.SetText("1.25", ChangeSource.Agent));
            Assert.Equal(new[] { "1.25" }, h.Writes);
            Assert.Equal(ChangeSource.Agent, m.LastSource);
        }

        [Fact]
        public void TheRangeCarriesWriteAtEnd() =>
            Assert.True(new NumberRange { WriteAtEnd = true }.Make(() => "1", (s, src) => { }).WriteAtEnd);
    }
}
