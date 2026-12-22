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
    /// <summary>A stepper with a range (<see cref="StepperModel.Range"/>), without KSP or Unity.</summary>
    public class StepperRangeTests
    {
        private sealed class Model
        {
            public          double       Value = 100;
            public          string       Text  = "100";
            public          double       Step  = 10;
            public          bool         Parsed = true;
            public readonly List<double> Adds  = new List<double>();
            public readonly List<string> Sets  = new List<string>();

            public void Add(double d)
            {
                Value += d;
                Text  =  Value.ToString(CultureInfo.InvariantCulture);
                Adds.Add(d);
            }

            public void SetText(string s)
            {
                Sets.Add(s);
                Text   = s;
                Parsed = double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v);
                if (Parsed) Value = v;
            }
        }

        private static (Model m, StepperModel s) Make(double min = 0, double max = 150)
        {
            var m = new Model();
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed) { Range = new NumberRange { Min = min, Max = max } };
            return (m, s);
        }

        [Fact]
        public void ANudgeInTheRangeAdds()
        {
            (Model m, StepperModel s) = Make();
            Assert.True(s.Nudge(1, false, ChangeSource.Pointer));
            Assert.Equal(new[] { 10.0 }, m.Adds);
            Assert.Empty(m.Sets);
        }

        [Fact]
        public void ANudgePastTheEndStopsAtItWrittenAsText()
        {
            (Model m, StepperModel s) = Make();
            Assert.True(s.Nudge(1, true, ChangeSource.Pointer));
            Assert.Equal(150, m.Value);
            Assert.Equal(new[] { "150" }, m.Sets);
            Assert.Empty(m.Adds);
            Assert.Equal(ChangeReason.Step, s.LastReason);
        }

        [Fact]
        public void ANudgeAtTheEndDoesNothing()
        {
            (Model m, StepperModel s) = Make();
            m.SetText("0");
            m.Sets.Clear();
            Assert.False(s.Nudge(-1, false, ChangeSource.Pointer));
            // the key is handled, and changes nothing
            Assert.True(s.Key(PartKey.PageDown, ChangeSource.Keyboard));
            Assert.Empty(m.Sets);
            Assert.Empty(m.Adds);
            Assert.Equal(0, m.Value);
        }

        [Fact]
        public void AValueOutOfTheRangeIsInvalidAndStepsFromTheEndItPassed()
        {
            (Model m, StepperModel s) = Make();
            m.SetText("200");
            Assert.True(s.Invalid);
            Assert.Equal(NumberProblem.AboveMax, s.Problem);
            Assert.True(s.Nudge(-1, false, ChangeSource.Pointer));
            Assert.Equal(140, m.Value);
            Assert.True(s.Valid);
        }

        [Fact]
        public void WithARangeATextThatIsNoNumberTakesNoStep()
        {
            (Model m, StepperModel s) = Make();
            m.SetText("abc");
            Assert.False(s.Nudge(1, false, ChangeSource.Pointer));
            Assert.Empty(m.Adds);
        }

        [Fact]
        public void ATypedNumberOutOfTheRangeIsHeldByTheEditAndNotWritten()
        {
            (Model m, StepperModel s) = Make();
            s.BeginEdit();
            Assert.False(s.Type("200", ChangeSource.Keyboard));
            Assert.Equal("100", m.Text);
            Assert.Empty(m.Sets);
            Assert.Equal("200", s.Text);
            Assert.True(s.Invalid);
            Assert.Equal(NumberProblem.AboveMax, s.Problem);

            // a good text clears it, and is written
            Assert.True(s.Type("120", ChangeSource.Keyboard));
            Assert.Equal(120, m.Value);
            Assert.True(s.Valid);
        }

        [Fact]
        public void TheEditsEndDropsTheHeldText()
        {
            (_, StepperModel s) = Make();
            s.BeginEdit();
            s.Type("-5", ChangeSource.Keyboard);
            Assert.Equal(NumberProblem.BelowMin, s.Problem);
            s.EndEdit();
            Assert.Equal("100", s.Text);
            Assert.True(s.Valid);
        }

        [Fact]
        public void ANudgeDropsTheHeldText()
        {
            (_, StepperModel s) = Make();
            s.BeginEdit();
            s.Type("200", ChangeSource.Keyboard);
            Assert.True(s.Nudge(1, false, ChangeSource.Keyboard));
            Assert.Equal("110", s.Text);
            Assert.True(s.Valid);
        }

        [Fact]
        public void TheValuesOwnTextPutBackWritesNothing()
        {
            // an agent's refused set types the text it began with back: no write, so no commit
            (Model m, StepperModel s) = Make();
            s.BeginEdit();
            s.Type("200", ChangeSource.Agent);
            Assert.True(s.Type("100", ChangeSource.Agent));
            Assert.Empty(m.Sets);
            Assert.True(s.Valid);
        }

        [Fact]
        public void WithNoEditOpenARefusedTextLeavesTheFieldValid()
        {
            (Model m, StepperModel s) = Make();
            Assert.False(s.Type("200", ChangeSource.Agent));
            Assert.Empty(m.Sets);
            Assert.True(s.Valid);
            Assert.Equal("100", s.Text);
        }

        [Fact]
        public void ARefusalNamesTheBound()
        {
            (_, StepperModel s) = Make();
            Assert.Equal("the field does not accept \"200\": above its maximum 150", ControlActions.StepperRefusal(s, "200"));
            Assert.Equal("the field does not accept \"-1\": below its minimum 0", ControlActions.StepperRefusal(s, "-1"));
            Assert.Equal("the field does not accept \"x\"", ControlActions.StepperRefusal(s, "x"));
        }

        [Fact]
        public void AWheelStopsAtTheEnd()
        {
            (Model m, StepperModel s) = Make();
            s.WheelSteps  = true;
            s.FocusedWhen = () => true;
            Assert.True(s.WheelBy(9, ChangeSource.Pointer));
            Assert.Equal(150, m.Value);
            Assert.False(s.WheelBy(1, ChangeSource.Pointer));
        }

        [Fact]
        public void APercentIsCheckedAsTheFraction()
        {
            var m = new Model { Value = 0.5, Text = "0.5", Step = 0.01 };
            var s = new StepperModel(() => m.Text, m.SetText, m.Add, () => m.Step, () => m.Parsed)
            {
                Percent = true, Range = new NumberRange { Min = 0, Max = 1 }
            };
            Assert.False(s.Type("150", ChangeSource.Keyboard));
            Assert.Equal("0.5", m.Text);
            Assert.True(s.Type("25", ChangeSource.Keyboard));
            Assert.Equal(0.25, m.Value);
        }

        [Fact]
        public void TheAllowHookSeesTheClampedDelta()
        {
            (_, StepperModel s) = Make();
            var asked = new List<double>();
            s.Allow = (d, source) =>
            {
                asked.Add(d);
                return true;
            };
            s.Nudge(1, true, ChangeSource.Pointer);
            Assert.Equal(new[] { 50.0 }, asked);
        }

        [Fact]
        public void TheBridgeListsTheRangeOfARangedStepperOnly()
        {
            (_, StepperModel s) = Make();
            string first = Read(s).Range;
            Assert.Equal("0..150", first);
            // read again with the same range: the same string, made once
            Assert.Same(first, Read(s).Range);
            // another range with the same bounds is written by its own formatter
            s.Range = new NumberRange { Min = 0, Max = 150, Format = v => v.ToString(CultureInfo.InvariantCulture) + " m" };
            Assert.Equal("0 m..150 m", Read(s).Range);
            s.Range = null;
            Assert.Null(Read(s).Range);
        }

        [Fact]
        public void TheBridgesSetOutOfTheRangeIsRefusedNamingTheBoundAndWritesNothing()
        {
            (Model m, StepperModel s) = Make();
            Assert.Equal("the field does not accept \"200\": above its maximum 150", Run(s, "set", "200"));
            Assert.Empty(m.Sets);
            Assert.False(Read(s).Invalid);
            Assert.Null(Run(s, "set", "120"));
            Assert.Equal(120, m.Value);
            // the real-input set asks the field itself
            Assert.Equal("the field does not accept \"-1\": below its minimum 0", ((IAgentField)s).RefusalOf("-1"));
        }

        [Fact]
        public void TheBridgesNudgeStopsAtTheEndAndIsRefusedThere()
        {
            (Model m, StepperModel s) = Make();
            Assert.Null(Run(s, "nudge", "+9"));
            Assert.Equal(150, m.Value);
            Assert.Equal("refused", Run(s, "nudge", "+1"));
        }

        private static ControlInfo Read(IAgentControl m)
        {
            var info = new ControlInfo();
            m.Read(null, info);
            return info;
        }

        private static string Run(IAgentControl m, string action, params string[] args)
        {
            Assert.True(m.Run(null, action, args, ChangeSource.Agent, out string refusal));
            return refusal;
        }
    }
}
