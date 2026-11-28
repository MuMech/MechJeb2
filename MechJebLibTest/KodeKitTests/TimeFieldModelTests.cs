/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    /// <summary>KodeKit's time field (<see cref="TimeFieldModel"/>), without KSP or Unity.</summary>
    public class TimeFieldModelTests
    {
        private static readonly KspCalendar Kerbin = KspCalendar.Kerbin;
        private static readonly KspCalendar Earth  = KspCalendar.Earth;

        private sealed class Host
        {
            public          double                                     Value;
            public readonly List<double>                               Sets    = new List<double>();
            public readonly List<ValueChange<double>>                  Changes = new List<ValueChange<double>>();
            public readonly List<string>                               Session = new List<string>();
            public          bool                                       Enabled = true;

            public void Set(double v, ChangeSource source) { Value = v; Sets.Add(v); }
        }

        private static (Host h, TimeFieldModel m) Make(double value = 0, TimeFieldMode mode = TimeFieldMode.Duration, KspCalendar? calendar = null,
            bool allowNone = false)
        {
            var h = new Host { Value = value };
            var m = new TimeFieldModel(() => h.Value, h.Set, calendar ?? Kerbin, mode, () => h.Enabled, () => h.Session.Add("begin"), () => h.Session.Add("end"))
                { AllowNone = allowNone };
            m.ValueChanged += c => h.Changes.Add(c);
            return (h, m);
        }

        private static double Secs(KspCalendar c, long y, long d, long h, long m, long s) =>
            y * c.SecondsPerYear + d * c.SecondsPerDay + h * 3600 + m * 60 + s;

        private static string Shown(TimeFieldModel m) => m.Text.ToString();

        // the text box's own typing: a char put in at the end of the focused segment, as TMP reports the whole text
        private static void Insert(TimeFieldModel m, char c)
        {
            string t = m.ShownText;
            int at = m.SegmentStart(m.Segment) + m.SegmentLength(m.Segment);
            m.Type(t.Substring(0, at) + c + t.Substring(at), ChangeSource.Keyboard);
        }

        private static void TypeAll(TimeFieldModel m, string chars)
        {
            foreach (char c in chars) Insert(m, c);
        }

        // ---- the text ----

        [Fact]
        public void ADurationShowsAllFiveSegmentsInTheKerbinCalendar()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            Assert.Equal("1y 23d 04:05:06", Shown(m));
        }

        [Fact]
        public void ADurationShowsAllFiveSegmentsInTheEarthCalendar()
        {
            (_, TimeFieldModel m) = Make(Secs(Earth, 1, 23, 4, 5, 6), TimeFieldMode.Duration, Earth);
            Assert.Equal("1y 23d 04:05:06", Shown(m));
            // the same seconds are another time in Kerbin's days
            (_, TimeFieldModel k) = Make(Secs(Earth, 1, 23, 4, 5, 6));
            Assert.NotEqual("1y 23d 04:05:06", Shown(k));
        }

        [Fact]
        public void ADateCountsYearsAndDaysFromOne()
        {
            (_, TimeFieldModel m) = Make(0, TimeFieldMode.Date);
            Assert.Equal("1y 1d 00:00:00", Shown(m));
            (_, TimeFieldModel n) = Make(Secs(Kerbin, 2, 9, 1, 2, 3), TimeFieldMode.Date);
            Assert.Equal("3y 10d 01:02:03", Shown(n));
        }

        [Fact]
        public void ADurationCountsFromZero()
        {
            (_, TimeFieldModel m) = Make(0);
            Assert.Equal("0y 0d 00:00:00", Shown(m));
        }

        [Fact]
        public void NoneIsADashWhenTheValueIsNaN()
        {
            (_, TimeFieldModel m) = Make(double.NaN, TimeFieldMode.Duration, null, true);
            Assert.Equal("-", Shown(m));
        }

        [Fact]
        public void FractionsOfASecondAreNotShown()
        {
            (_, TimeFieldModel m) = Make(61.9);
            Assert.Equal("0y 0d 00:01:01", Shown(m));
        }

        [Fact]
        public void TheSegmentsKnowTheirPlaceInTheText()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            // "1y 23d 04:05:06"
            Assert.Equal(0, m.SegmentStart(TimeSegment.Year));
            Assert.Equal(1, m.SegmentLength(TimeSegment.Year));
            Assert.Equal(3, m.SegmentStart(TimeSegment.Day));
            Assert.Equal(2, m.SegmentLength(TimeSegment.Day));
            Assert.Equal(7, m.SegmentStart(TimeSegment.Hour));
            Assert.Equal(13, m.SegmentStart(TimeSegment.Second));
            Assert.Equal(2, m.SegmentLength(TimeSegment.Second));
        }

        [Fact]
        public void FormattingIntoABufferAllocatesNothing()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            var buffer = new CharBuffer(32);
            m.Format(5, buffer);
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                buffer.Clear();
                m.Format(Secs(Kerbin, 12, 345, 6, 7, 8), buffer);
                buffer.Clear();
                TimeFieldModel.Format(1234567, Earth, TimeFieldMode.Date, buffer);
            });
            Assert.Equal("1y 15d 06:56:07", buffer.ToString());
        }

        [Fact]
        public void AYearThatIsNotAWholeNumberOfDaysKeepsItsLengthInSeconds()
        {
            // Kerbin's sidereal year (a calendar mod's): 426 days and 650 seconds, from KSP's date formatter's Day and Year
            KspCalendar c = KspCalendar.FromLengths(21600, 9_201_600 + 650);
            Assert.Equal(9_201_600 + 650, c.SecondsPerYear);
            Assert.Equal(427, c.DaysPerYear);
            var buffer = new CharBuffer(32);
            TimeFieldModel.Format(9_201_600 + 650 + 1, c, TimeFieldMode.Duration, buffer);
            Assert.Equal("1y 0d 00:00:01", buffer.ToString());
            Assert.True(TimeFieldModel.Parse("2y 0d 0:00:00", c, TimeFieldMode.Duration, false, out double seconds));
            Assert.Equal(2.0 * (9_201_600 + 650), seconds);
            Assert.NotEqual(KspCalendar.Kerbin, c);
        }

        // ---- parsing ----

        [Theory]
        [InlineData("1y 23d 4:05:06", 1, 23, 4, 5, 6)]
        [InlineData("1y 23d 04:05:06", 1, 23, 4, 5, 6)]
        [InlineData("4:05:06", 0, 0, 4, 5, 6)]
        [InlineData("5:06", 0, 0, 0, 5, 6)]
        [InlineData("1h 30m", 0, 0, 1, 30, 0)]
        [InlineData("2d", 0, 2, 0, 0, 0)]
        [InlineData("  3y   4d  ", 3, 4, 0, 0, 0)]
        [InlineData("1Y 2D 3H 4M 5S", 1, 2, 3, 4, 5)]
        [InlineData("75s", 0, 0, 0, 0, 75)]
        public void ADurationParsesEveryForm(string text, long y, long d, long h, long m, long s)
        {
            Assert.True(TimeFieldModel.Parse(text, Kerbin, TimeFieldMode.Duration, false, out double seconds));
            Assert.Equal(Secs(Kerbin, y, d, h, m, s), seconds);
        }

        [Fact]
        public void APlainNumberIsSecondsInBothModes()
        {
            Assert.True(TimeFieldModel.Parse("3600", Kerbin, TimeFieldMode.Duration, false, out double a));
            Assert.True(TimeFieldModel.Parse("3600", Kerbin, TimeFieldMode.Date, false, out double b));
            Assert.Equal(3600, a);
            Assert.Equal(3600, b);
        }

        [Fact]
        public void TheFieldTakesWholeSecondsAndParseRoundsDown()
        {
            Assert.True(TimeFieldModel.Parse("0.5", Kerbin, TimeFieldMode.Duration, false, out double a));
            Assert.Equal(0, a);
            Assert.True(TimeFieldModel.Parse("1.9", Kerbin, TimeFieldMode.Duration, false, out double b));
            Assert.Equal(1, b);
            Assert.True(TimeFieldModel.Parse("1:02.9", Kerbin, TimeFieldMode.Duration, false, out double c));
            Assert.Equal(62, c);
        }

        [Fact]
        public void AValueWithAFractionKeepsItWhenTheEditChangesNothing()
        {
            (Host h, TimeFieldModel m) = Make(5.5);
            m.Begin();
            // typed, but the same shown seconds: nothing is written, the fraction stays
            TypeAll(m, "0y");
            Assert.True(m.Typed);
            Assert.Equal(TextEditEnd.Unchanged, m.Submit(ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
            Assert.Equal(5.5, h.Value);
        }

        [Fact]
        public void ATimeTypedOverAFractionIsCommittedAsWholeSeconds()
        {
            (Host h, TimeFieldModel m) = Make(5.5);
            m.Begin();
            m.Type("0.5", ChangeSource.Keyboard);
            Assert.Equal("0y 0d 00:00:00", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(0, h.Value);
        }

        [Fact]
        public void AStepOfAFractionalValueIsInWholeSeconds()
        {
            (Host h, TimeFieldModel m) = Make(5.5);
            m.Step(TimeSegment.Second, 1, ChangeSource.Keyboard);
            Assert.Equal(6, h.Value);
            // inside an edit too
            (Host g, TimeFieldModel n) = Make(5.5);
            n.Begin();
            n.Move(4);
            n.Key(PartKey.Up, ChangeSource.Keyboard);
            Assert.Equal(6, g.Value);
        }

        [Fact]
        public void ADateParsesItsYearAndDayFromOne()
        {
            Assert.True(TimeFieldModel.Parse("1y 1d 0:00:01", Kerbin, TimeFieldMode.Date, false, out double a));
            Assert.Equal(1, a);
            Assert.True(TimeFieldModel.Parse("2y 3d", Kerbin, TimeFieldMode.Date, false, out double b));
            Assert.Equal(Secs(Kerbin, 1, 2, 0, 0, 0), b);
            // no year or day: the first
            Assert.True(TimeFieldModel.Parse("4:05:06", Kerbin, TimeFieldMode.Date, false, out double c));
            Assert.Equal(Secs(Kerbin, 0, 0, 4, 5, 6), c);
            Assert.True(TimeFieldModel.Parse("3d", Kerbin, TimeFieldMode.Date, false, out double d));
            Assert.Equal(Secs(Kerbin, 0, 2, 0, 0, 0), d);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("abc")]
        [InlineData("-5")]
        [InlineData("-")]
        [InlineData("1y 5")]
        [InlineData("1:2:3:4")]
        [InlineData("1e3")]
        [InlineData("1x")]
        [InlineData("1y2d")]
        [InlineData("+5")]
        public void TextThatIsNoTimeIsRefused(string text)
        {
            Assert.False(TimeFieldModel.Parse(text, Kerbin, TimeFieldMode.Duration, false, out _));
        }

        [Fact]
        public void ADateWithYearOrDayZeroIsTheFirstAsATypedZeroIs()
        {
            Assert.True(TimeFieldModel.Parse("0y 1d", Kerbin, TimeFieldMode.Date, false, out double a));
            Assert.True(TimeFieldModel.Parse("1y 0d", Kerbin, TimeFieldMode.Date, false, out double b));
            Assert.Equal(0, a);
            Assert.Equal(0, b);
            // typed, a 0 in the day shows and writes the first day
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 1, 5, 0, 0, 0), TimeFieldMode.Date);
            m.Begin();
            m.Move(1);
            m.TypeDigit('0');
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 1, 0, 0, 0, 0), h.Value);
        }

        [Fact]
        public void ATimeOverABillionYearsIsRefused()
        {
            Assert.False(TimeFieldModel.Parse("99999999999999y", Kerbin, TimeFieldMode.Duration, false, out _));
            Assert.False(TimeFieldModel.Parse("999999999999999999999", Kerbin, TimeFieldMode.Duration, false, out _));
            Assert.True(TimeFieldModel.Parse("999999999y", Kerbin, TimeFieldMode.Duration, false, out double v));
            Assert.Equal(999999999.0 * Kerbin.SecondsPerYear, v);
        }

        [Fact]
        public void AValueSetFromOutsideBeyondTheBoundShowsWithNoNegativeSegment()
        {
            foreach (double huge in new[] { 9.2e20, double.MaxValue, double.PositiveInfinity })
            {
                (_, TimeFieldModel m) = Make(huge);
                Assert.DoesNotContain("-", m.ShownText);
                Assert.StartsWith("1000000000y", m.ShownText);
                m.Begin();
                Assert.DoesNotContain("-", m.ShownText);
            }
        }

        [Fact]
        public void AStepUpAtTheBoundIsRefused()
        {
            (Host h, TimeFieldModel m) = Make(1e9 * Kerbin.SecondsPerYear);
            Assert.False(m.Step(TimeSegment.Year, 1, ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void ADashIsNoneOnlyWhenTheFieldAllowsIt()
        {
            Assert.True(TimeFieldModel.Parse("-", Kerbin, TimeFieldMode.Duration, true, out double v));
            Assert.True(double.IsNaN(v));
            Assert.False(TimeFieldModel.Parse("-", Kerbin, TimeFieldMode.Duration, false, out _));
        }

        [Fact]
        public void TheCalendarsDayAndYearSetWhatAUnitIs()
        {
            Assert.True(TimeFieldModel.Parse("1d", Earth, TimeFieldMode.Duration, false, out double e));
            Assert.True(TimeFieldModel.Parse("1d", Kerbin, TimeFieldMode.Duration, false, out double k));
            Assert.Equal(86400, e);
            Assert.Equal(21600, k);
        }

        [Fact]
        public void ParsesIsTheFieldsOwnCheckOfAText()
        {
            (_, TimeFieldModel m) = Make(0, TimeFieldMode.Duration, null, true);
            Assert.True(m.Parses("1y 2d"));
            Assert.True(m.Parses("-"));
            Assert.False(m.Parses("nonsense"));
        }

        // ---- steps ----

        [Fact]
        public void AStepUpCarriesSecondsIntoTheMinute()
        {
            (Host h, TimeFieldModel m) = Make(59);
            Assert.True(m.Step(TimeSegment.Second, 1, ChangeSource.Keyboard));
            Assert.Equal(60, h.Value);
            Assert.Equal("0y 0d 00:01:00", Shown(m));
        }

        [Fact]
        public void AStepDownBorrowsFromTheMinute()
        {
            (Host h, TimeFieldModel m) = Make(60);
            Assert.True(m.Step(TimeSegment.Second, -1, ChangeSource.Keyboard));
            Assert.Equal(59, h.Value);
            Assert.Equal("0y 0d 00:00:59", Shown(m));
        }

        [Fact]
        public void AStepOfTheLastDayCarriesToTheYear()
        {
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 0, 425, 0, 0, 0));
            m.Step(TimeSegment.Day, 1, ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 1, 0, 0, 0, 0), h.Value);
            Assert.Equal("1y 0d 00:00:00", Shown(m));
        }

        [Fact]
        public void TheDayIsAsLongAsTheCalendarSaysWhenTheHoursCarry()
        {
            (Host kerbin, TimeFieldModel k) = Make(Secs(Kerbin, 0, 0, 5, 59, 59));
            k.Step(TimeSegment.Second, 1, ChangeSource.Keyboard);
            Assert.Equal("0y 1d 00:00:00", Shown(k));
            (Host earth, TimeFieldModel e) = Make(Secs(Earth, 0, 0, 5, 59, 59), TimeFieldMode.Duration, Earth);
            e.Step(TimeSegment.Second, 1, ChangeSource.Keyboard);
            Assert.Equal("0y 0d 06:00:00", Shown(e));
            Assert.Equal(Secs(Kerbin, 0, 1, 0, 0, 0), kerbin.Value);
            Assert.Equal(Secs(Earth, 0, 0, 6, 0, 0), earth.Value);
        }

        [Fact]
        public void ADateStepCarriesToo()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 0, 425, 0, 0, 0), TimeFieldMode.Date);
            Assert.Equal("1y 426d 00:00:00", Shown(m));
            m.Step(TimeSegment.Day, 1, ChangeSource.Keyboard);
            Assert.Equal("2y 1d 00:00:00", Shown(m));
        }

        [Fact]
        public void AStepDownStopsAtZeroAndIsRefusedFromZero()
        {
            (Host h, TimeFieldModel m) = Make(30);
            Assert.True(m.Step(TimeSegment.Minute, -1, ChangeSource.Keyboard));
            Assert.Equal(0, h.Value);
            h.Sets.Clear();
            Assert.False(m.Step(TimeSegment.Second, -1, ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void AStepWritesAtOnceWithTheReasonStepAndItsSource()
        {
            (Host h, TimeFieldModel m) = Make(10);
            m.Step(TimeSegment.Second, 1, ChangeSource.Agent);
            Assert.Equal(new[] { 11.0 }, h.Sets);
            Assert.Equal(ChangeReason.Step, m.LastReason);
            Assert.Equal(ChangeSource.Agent, m.LastSource);
            Assert.Single(h.Changes);
            Assert.Equal(ChangeReason.Step, h.Changes[0].Reason);
        }

        [Fact]
        public void AStepOfNoneStartsFromZero()
        {
            (Host h, TimeFieldModel m) = Make(double.NaN, TimeFieldMode.Duration, null, true);
            Assert.False(m.Step(TimeSegment.Second, -1, ChangeSource.Keyboard));
            Assert.True(m.Step(TimeSegment.Second, 1, ChangeSource.Keyboard));
            Assert.Equal(1, h.Value);
        }

        [Fact]
        public void UpAndDownStepTheFocusedSegment()
        {
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 1, 1, 1, 1, 1));
            m.Begin();
            m.Move(1); // the day
            Assert.True(m.Key(PartKey.Up, ChangeSource.Keyboard));
            Assert.Equal(Secs(Kerbin, 1, 2, 1, 1, 1), h.Value);
            m.Move(2); // the minute
            m.Key(PartKey.Down, ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 1, 2, 1, 0, 1), h.Value);
        }

        [Fact]
        public void AStepAlsoWritesTheDraftTypedSoFar()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            Insert(m, '5'); // the year, 5
            m.Move(4); // to the seconds: the year is left
            m.Key(PartKey.Up, ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 5, 0, 0, 0, 1), h.Value);
            Assert.True(m.Editing);
        }

        [Fact]
        public void AStepInAnOpenEditKeepsItOpenAndEscapeWritesTheOriginalBack()
        {
            (Host h, TimeFieldModel m) = Make(100);
            m.Begin();
            m.Move(4);
            m.Key(PartKey.Up, ChangeSource.Keyboard);
            m.Key(PartKey.Up, ChangeSource.Keyboard);
            Assert.Equal(102, h.Value);
            Assert.True(m.Editing);
            Assert.Equal(TextEditEnd.Cancelled, m.Cancel(ChangeSource.Keyboard));
            Assert.Equal(100, h.Value);
            Assert.Equal(ChangeReason.Escape, m.LastReason);
        }

        [Fact]
        public void ADisabledOrReadOnlyValueTakesNoStep()
        {
            (Host h, TimeFieldModel m) = Make(10);
            h.Enabled = false;
            Assert.False(m.Step(TimeSegment.Second, 1, ChangeSource.Keyboard));
            Assert.False(m.Key(PartKey.Up, ChangeSource.Keyboard));
            h.Enabled = true;
            m.Store.ReadOnlyWhen = () => true;
            Assert.False(m.Step(TimeSegment.Second, 1, ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
        }

        // ---- the focused segment ----

        [Fact]
        public void AnEditStartsOnTheYear()
        {
            (_, TimeFieldModel m) = Make(5);
            m.Begin();
            Assert.Equal(TimeSegment.Year, m.Segment);
        }

        [Fact]
        public void LeftAndRightMoveTheSegmentWithNoWrap()
        {
            (_, TimeFieldModel m) = Make(5);
            m.Begin();
            Assert.True(m.Key(PartKey.Left, ChangeSource.Keyboard));
            Assert.Equal(TimeSegment.Year, m.Segment);
            for (int i = 0; i < 6; i++) m.Key(PartKey.Right, ChangeSource.Keyboard);
            Assert.Equal(TimeSegment.Second, m.Segment);
            m.Key(PartKey.Left, ChangeSource.Keyboard);
            Assert.Equal(TimeSegment.Minute, m.Segment);
        }

        [Fact]
        public void AClickOnASegmentFocusesIt()
        {
            (_, TimeFieldModel m) = Make(5);
            m.Begin();
            Assert.True(m.Press(TimeFieldModel.FirstSegmentSlot + (int)TimeSegment.Hour, 0, ChangeSource.Pointer));
            Assert.Equal(TimeSegment.Hour, m.Segment);
            Assert.Equal((int)TimeSegment.Day, m.SegmentAt(m.SegmentStart(TimeSegment.Day) + 1));
        }

        // ---- typing ----

        [Fact]
        public void TypingDigitsFillsTheSegmentAndMovesOnOnceItIsFull()
        {
            (_, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Move(2); // the hours
            Assert.True(m.TypeDigit('3'));
            Assert.Equal(TimeSegment.Hour, m.Segment);
            Assert.Equal("0y 0d 3:00:00", Shown(m));
            m.TypeDigit('4');
            Assert.Equal(TimeSegment.Minute, m.Segment);
            // 34 hours are 5 days and 4 hours of Kerbin's 6 hour day: the hours carry once they are left
            Assert.Equal("0y 5d 04:00:00", Shown(m));
        }

        [Fact]
        public void TheDayTakesThreeDigits()
        {
            (_, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Move(1);
            m.TypeDigit('1');
            m.TypeDigit('2');
            Assert.Equal(TimeSegment.Day, m.Segment);
            m.TypeDigit('3');
            Assert.Equal(TimeSegment.Hour, m.Segment);
        }

        [Fact]
        public void TheYearTakesAnyNumberOfDigitsAndNeverMovesOn()
        {
            (_, TimeFieldModel m) = Make(0);
            m.Begin();
            foreach (char c in "12345") m.TypeDigit(c);
            Assert.Equal(TimeSegment.Year, m.Segment);
            Assert.StartsWith("12345y", Shown(m));
        }

        [Fact]
        public void TheFirstDigitReplacesWhatTheSegmentShowed()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 0, 0, 0, 0, 42));
            m.Begin();
            m.Move(4);
            m.TypeDigit('7');
            Assert.StartsWith("0y 0d 00:00:7", Shown(m));
        }

        [Fact]
        public void TypingTheWholeTimeSegmentBySegmentCommitsIt()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            TypeAll(m, "1y 2d 3:04:05");
            Assert.Equal("1y 2d 03:04:05", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 1, 2, 3, 4, 5), h.Value);
        }

        [Fact]
        public void AColonAfterASegmentThatMovedOnItselfIsTakenIn()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Move(2);
            TypeAll(m, "04:05:06");
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 0, 0, 4, 5, 6), h.Value);
        }

        [Fact]
        public void ASegmentTypedPastItsRangeCarriesOnceItIsLeft()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Move(4);
            m.TypeDigit('9');
            m.TypeDigit('0');
            Assert.Equal(TimeSegment.Second, m.Segment);
            Assert.EndsWith(":90", Shown(m));
            m.Move(-1);
            Assert.Equal("0y 0d 00:01:30", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(90, h.Value);
        }

        [Fact]
        public void BackspaceEmptiesTheFocusedSegmentAndAnEmptySegmentIsZero()
        {
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.Move(1);
            Assert.True(m.Backspace());
            Assert.Equal(0, m.SegmentLength(TimeSegment.Day));
            Assert.Equal("1y d 04:05:06", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 1, 0, 4, 5, 6), h.Value);
        }

        [Fact]
        public void BackspaceTakesTheLastDigitTypedBeforeItEmptiesTheSegment()
        {
            (_, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Move(1);
            m.TypeDigit('1');
            m.TypeDigit('2');
            m.Backspace();
            Assert.StartsWith("0y 1d", Shown(m));
            m.Backspace();
            Assert.Equal(0, m.SegmentLength(TimeSegment.Day));
        }

        [Fact]
        public void ADateSegmentThatIsEmptyIsTheFirst()
        {
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 2, 9, 0, 0, 0), TimeFieldMode.Date);
            m.Begin();
            m.Backspace();
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 0, 9, 0, 0, 0), h.Value);
        }

        [Fact]
        public void ADeletionInsideASegmentIsABackspace()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            string t = m.ShownText; // "1y 23d 04:05:06": the 3 of the day deleted
            Assert.True(m.Type(t.Substring(0, 4) + t.Substring(5), ChangeSource.Keyboard));
            Assert.Equal("1y d 04:05:06", Shown(m));
        }

        [Fact]
        public void ACharThatMeansNothingIsRefusedAndTheTextStays()
        {
            (_, TimeFieldModel m) = Make(5);
            m.Begin();
            string before = m.ShownText;
            Assert.False(m.Type(before.Insert(1, "x"), ChangeSource.Keyboard));
            Assert.Equal(before, m.ShownText);
        }

        [Fact]
        public void AWholeStringPastedParsesAsOne()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Type("1y 23d 4:05:06", ChangeSource.Keyboard);
            Assert.Equal("1y 23d 04:05:06", Shown(m));
            Assert.True(m.Valid);
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 1, 23, 4, 5, 6), h.Value);
        }

        [Fact]
        public void APastedNumberOfSecondsIsTheTimeThatManyLong()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Type("3600", ChangeSource.Keyboard);
            Assert.Equal("0y 0d 01:00:00", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(3600, h.Value);
        }

        [Fact]
        public void AnUnparsableTextStaysAsTypedAndIsInvalid()
        {
            (_, TimeFieldModel m) = Make(5);
            m.Begin();
            m.Type("1y banana", ChangeSource.Keyboard);
            Assert.Equal("1y banana", Shown(m));
            Assert.True(m.Invalid);
            Assert.True((m.Flags(TimeFieldModel.FieldSlot, 0) & PartFlags.Invalid) != 0);
        }

        [Fact]
        public void EnterOnAnInvalidTextKeepsTheEditOpenAndWritesNothing()
        {
            (Host h, TimeFieldModel m) = Make(5);
            m.Begin();
            m.Type("junk", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Refused, m.Submit(ChangeSource.Keyboard));
            Assert.True(m.Editing);
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void LeavingAnInvalidTextEndsTheEditWithNothingWritten()
        {
            (Host h, TimeFieldModel m) = Make(5);
            m.Begin();
            m.Type("junk", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Refused, m.Leave(ChangeSource.Keyboard));
            Assert.False(m.Editing);
            Assert.Empty(h.Sets);
            Assert.Equal("0y 0d 00:00:05", Shown(m));
        }

        [Fact]
        public void NoneIsTypedWithADashWhenAllowed()
        {
            (Host h, TimeFieldModel m) = Make(30, TimeFieldMode.Duration, null, true);
            m.Begin();
            m.Type("-", ChangeSource.Keyboard);
            Assert.Equal("-", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.True(double.IsNaN(h.Value));
            // a dash where none is not allowed is a text that doesn't parse
            (_, TimeFieldModel n) = Make(30);
            n.Begin();
            n.Type("-", ChangeSource.Keyboard);
            Assert.True(n.Invalid);
        }

        [Fact]
        public void TypingADigitAfterNoneStartsFromZero()
        {
            (Host h, TimeFieldModel m) = Make(double.NaN, TimeFieldMode.Duration, null, true);
            m.Begin();
            m.Move(4);
            m.TypeDigit('7');
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(7, h.Value);
        }

        // ---- typing over the selected segment (what the view's selection makes TMP report) ----

        // the focused segment selected, replaced by what was typed: the whole text as TMP reports it
        private static bool OverSegment(TimeFieldModel m, string replacement)
        {
            string t = m.ShownText;
            int start = m.SegmentStart(m.Segment), length = m.SegmentLength(m.Segment);
            m.SegmentSelected = true;
            return m.Type(t.Substring(0, start) + replacement + t.Substring(start + length), ChangeSource.Keyboard);
        }

        [Fact]
        public void ADigitTypedOverTheSelectedSegmentFillsItAndTheNextOneAppends()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.Move(1);
            Assert.True(OverSegment(m, "2"));
            Assert.Equal("1y 2d 04:05:06", Shown(m));
            OverSegment(m, "5");
            Assert.Equal("1y 25d 04:05:06", Shown(m));
            Assert.Equal(TimeSegment.Day, m.Segment);
        }

        [Fact]
        public void TheDigitTheSegmentShowedTypedOverItStillStartsTheEntry()
        {
            // the text TMP reports is the text as it was
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 1, 0, 0, 0));
            m.Begin();
            string before = m.ShownText;
            Assert.True(OverSegment(m, "1"));
            Assert.Equal(before, m.ShownText);
            OverSegment(m, "2");
            Assert.StartsWith("12y", Shown(m));
        }

        [Fact]
        public void TheLastDigitTheSegmentShowedTypedOverItStillStartsTheEntry()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 0, 23, 0, 0, 0));
            m.Begin();
            m.Move(1);
            OverSegment(m, "3");
            Assert.Equal("0y 3d 00:00:00", Shown(m));
            OverSegment(m, "4");
            Assert.Equal("0y 34d 00:00:00", Shown(m));
        }

        [Fact]
        public void AZeroTypedOverTwoZerosIsNotLostAndTheThirdDigitStartsAnotherEntry()
        {
            (_, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Move(4);
            OverSegment(m, "0");
            Assert.EndsWith(":0", Shown(m));
            OverSegment(m, "0");
            Assert.EndsWith(":00", Shown(m));
            // two digits fill the seconds: a third starts again
            OverSegment(m, "7");
            Assert.EndsWith(":7", Shown(m));
        }

        [Fact]
        public void TheSelectedSegmentDeletedIsEmptied()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.Move(1);
            Assert.True(OverSegment(m, ""));
            Assert.Equal("1y d 04:05:06", Shown(m));
        }

        [Fact]
        public void ATimePastedOverTheSelectedSegmentIsTheTime()
        {
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.Move(1);
            OverSegment(m, "9d 3:00:00");
            Assert.Equal("0y 9d 03:00:00", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 0, 9, 3, 0, 0), h.Value);
        }

        [Fact]
        public void TextPastedOverTheSelectedSegmentThatIsNoTimeIsInvalid()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.Move(1);
            OverSegment(m, "zz");
            Assert.True(m.Invalid);
            Assert.Equal("1y zzd 04:05:06", Shown(m));
        }

        [Fact]
        public void AWholeTextTypedOverEverythingParsesAsATimeWhateverIsSelected()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.SegmentSelected = true;
            m.Type("3600", ChangeSource.Keyboard);
            Assert.Equal("0y 0d 01:00:00", Shown(m));
        }

        [Fact]
        public void ADigitTypedAtTheCaretOfASegmentNotSelectedIsInsertedAsBefore()
        {
            (_, TimeFieldModel m) = Make(0);
            m.Begin();
            m.Move(2);
            m.SegmentSelected = false;
            Insert(m, '4');
            Assert.StartsWith("0y 0d 4:", Shown(m));
        }

        // ---- ending the edit ----

        [Fact]
        public void EnterWritesTheDraftOnceWithTheReasonEnter()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            TypeAll(m, "5y");
            Assert.Empty(h.Sets);
            Assert.Equal(TextEditEnd.Committed, m.Submit(ChangeSource.Keyboard));
            Assert.Equal(new[] { Secs(Kerbin, 5, 0, 0, 0, 0) }, h.Sets);
            Assert.Equal(ChangeReason.Enter, m.LastReason);
            Assert.False(m.Editing);
        }

        [Fact]
        public void LeavingTheFieldWritesTheDraftWithTheReasonFocusOut()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            TypeAll(m, "5y");
            Assert.Equal(TextEditEnd.Committed, m.Leave(ChangeSource.Pointer));
            Assert.Equal(Secs(Kerbin, 5, 0, 0, 0, 0), h.Value);
            Assert.Equal(ChangeReason.FocusOut, m.LastReason);
            Assert.Equal(ChangeSource.Pointer, m.LastSource);
        }

        [Fact]
        public void AnEditThatChangedNothingWritesNothing()
        {
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 0, 0, 0, 0, 5) + 0.5);
            m.Begin();
            Assert.Equal(TextEditEnd.Unchanged, m.Submit(ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
            h.Value = 5;
            m.Begin();
            // typed, but the same time
            TypeAll(m, "0y");
            Assert.True(m.Typed);
            Assert.Equal(TextEditEnd.Unchanged, m.Submit(ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void EscapeRevertsTheDraftWithNothingWritten()
        {
            (Host h, TimeFieldModel m) = Make(10);
            m.Begin();
            TypeAll(m, "9y");
            Assert.Equal(TextEditEnd.Cancelled, m.Cancel(ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
            Assert.Equal("0y 0d 00:00:10", Shown(m));
        }

        [Fact]
        public void TheEditIsOneSessionOfTheHost()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            TypeAll(m, "1y");
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(new[] { "begin", "end" }, h.Session);
            m.Begin();
            m.Cancel(ChangeSource.Keyboard);
            Assert.Equal(new[] { "begin", "end", "begin", "end" }, h.Session);
        }

        [Fact]
        public void ADisabledValueOpensNoEdit()
        {
            (Host h, TimeFieldModel m) = Make(0);
            h.Enabled = false;
            Assert.False(m.Begin());
            Assert.False(m.Type("5", ChangeSource.Keyboard));
            Assert.False(m.Editing);
        }

        [Fact]
        public void AnEditEndsWhenTheValueTurnsReadOnly()
        {
            (Host h, TimeFieldModel m) = Make(0);
            bool locked = false;
            m.Store.ReadOnlyWhen = () => locked;
            m.Begin();
            TypeAll(m, "5y");
            locked = true;
            Assert.True(m.Sync());
            Assert.False(m.Editing);
            Assert.Equal(TextEditEnd.Disabled, m.LastEnd);
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void ADraftNotTypedInFollowsAChangeFromOutside()
        {
            (Host h, TimeFieldModel m) = Make(10);
            m.Begin();
            h.Value = 20;
            Assert.True(m.Sync());
            Assert.Equal("0y 0d 00:00:20", Shown(m));
            TypeAll(m, "1y");
            h.Value = 30;
            m.Sync();
            Assert.True(m.Stale);
            Assert.StartsWith("1y", Shown(m));
        }

        [Fact]
        public void ValueChangedCarriesTheSourceAndTheReason()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            TypeAll(m, "1y");
            m.Submit(ChangeSource.Agent);
            Assert.Single(h.Changes);
            Assert.Equal(ChangeSource.Agent, h.Changes[0].Source);
            Assert.Equal(ChangeReason.Enter, h.Changes[0].Reason);
            h.Value = 5;
            m.Sync();
            Assert.Equal(ChangeReason.Programmatic, h.Changes[1].Reason);
        }

        [Fact]
        public void AHostSetsAWholeTextInOneCall()
        {
            (Host h, TimeFieldModel m) = Make(0);
            Assert.True(m.SetText("1y 2d 3:04:05", ChangeSource.Agent));
            Assert.Equal(Secs(Kerbin, 1, 2, 3, 4, 5), h.Value);
            Assert.False(m.Editing);
            Assert.False(m.SetText("banana", ChangeSource.Agent));
            Assert.False(m.Editing);
            Assert.Equal(Secs(Kerbin, 1, 2, 3, 4, 5), h.Value);
        }

        [Fact]
        public void EscapeLeavesAValueTheHostChangedDuringTheEditAlone()
        {
            (Host h, TimeFieldModel m) = Make(100);
            m.Begin();
            h.Value = 500;
            m.Sync();
            h.Sets.Clear();
            Assert.Equal(TextEditEnd.Cancelled, m.Cancel(ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
            Assert.Equal(500, h.Value);
        }

        [Fact]
        public void SetTextOnAReadOnlyValueLeavesNoInvalidTextBehind()
        {
            (Host h, TimeFieldModel m) = Make(5);
            h.Enabled = false;
            Assert.False(m.SetText("banana", ChangeSource.Agent));
            Assert.True(m.Valid);
            Assert.False(m.Editing);
            Assert.Equal(5, h.Value);
        }

        [Fact]
        public void AStepDownFromANegativeValueIsRefusedNotRaisedToZero()
        {
            (Host h, TimeFieldModel m) = Make(-5);
            Assert.False(m.Step(TimeSegment.Second, -1, ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
            Assert.Equal(-5, h.Value);
        }

        [Fact]
        public void KeysTypedInOneFrameFillTheSelectedSegmentOneByOne()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.Move(1);
            Assert.True(OverSegment(m, "12"));
            Assert.Equal("1y 12d 04:05:06", Shown(m));
            Assert.Equal(TimeSegment.Day, m.Segment);
            // three digits fill the day and the fourth starts on the hours
            (_, TimeFieldModel n) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            n.Begin();
            n.Move(1);
            OverSegment(n, "1234");
            Assert.Equal("1y 123d 4:05:06", Shown(n));
            Assert.Equal(TimeSegment.Hour, n.Segment);
        }

        [Fact]
        public void DigitsInsertedAtTheCaretInOneFrameAreTypedOneByOne()
        {
            (Host h, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.SegmentSelected = false;
            m.Focus(TimeSegment.Second);
            string t = m.ShownText;
            Assert.True(m.Type(t + "12", ChangeSource.Keyboard));
            Assert.Equal("1y 23d 04:05:12", Shown(m));
            m.Submit(ChangeSource.Keyboard);
            Assert.Equal(Secs(Kerbin, 1, 23, 4, 5, 12), h.Value);
        }

        [Fact]
        public void ATimeWithASeparatorPastedOverASegmentIsStillParsedAsAWhole()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            m.Move(1);
            OverSegment(m, "1h 30m");
            Assert.Equal("0y 0d 01:30:00", Shown(m));
        }

        [Fact]
        public void TheTextFieldOverTheTimeKeepsAnInvalidEditOpenAtEnter()
        {
            (Host h, TimeFieldModel time) = Make(5);
            // the view's wrapper
            var field = new TextFieldModel(() => time.ShownText, (s, source) => time.Type(s, source), TextCommit.AsTyped, null, () => time.Valid, null, null,
                () => time.Begin(), null) { KeepInvalidOpen = true };
            Assert.True(field.Begin());
            field.Type("junk", ChangeSource.Keyboard);
            Assert.Equal(TextEditEnd.Refused, field.Submit(ChangeSource.Keyboard));
            Assert.True(field.Editing);
            Assert.True(time.Editing);
            Assert.True(time.Invalid);
            // a focus loss still ends it, with nothing written
            Assert.Equal(TextEditEnd.Refused, time.Leave(ChangeSource.Keyboard));
            Assert.Empty(h.Sets);
        }

        [Fact]
        public void ATextFieldKeepsAnInvalidAsTypedEditOpenOnlyWhenAsked()
        {
            bool ok = false;
            var plain = new TextFieldModel(() => "a", (s, source) => { }, TextCommit.AsTyped, null, () => ok);
            plain.Begin();
            Assert.NotEqual(TextEditEnd.Refused, plain.Submit(ChangeSource.Keyboard));
            Assert.False(plain.Editing);
        }

        // ---- keys and parts ----

        [Fact]
        public void EnterAndEscapeKeysEndTheEdit()
        {
            (Host h, TimeFieldModel m) = Make(0);
            m.Begin();
            TypeAll(m, "2y");
            Assert.True(m.Key(PartKey.Enter, ChangeSource.Keyboard));
            Assert.Equal(Secs(Kerbin, 2, 0, 0, 0, 0), h.Value);
            m.Begin();
            Assert.True(m.Key(PartKey.Escape, ChangeSource.Keyboard));
            Assert.False(m.Editing);
            Assert.False(m.Key(PartKey.Enter, ChangeSource.Keyboard));
        }

        [Fact]
        public void TheSegmentPartsAreThereOnlyWhileEditedAndTheFocusedOneIsHighlighted()
        {
            (_, TimeFieldModel m) = Make(5);
            for (int s = TimeFieldModel.FirstSegmentSlot; s < m.SlotCount; s++) Assert.Equal(0, m.ItemCount(s));
            Assert.Equal(1, m.ItemCount(TimeFieldModel.FieldSlot));
            m.Begin();
            m.Move(2);
            for (int s = TimeFieldModel.FirstSegmentSlot; s < m.SlotCount; s++)
            {
                Assert.Equal(1, m.ItemCount(s));
                bool on = s - TimeFieldModel.FirstSegmentSlot == (int)TimeSegment.Hour;
                Assert.Equal(on, (m.Flags(s, 0) & PartFlags.Highlighted) != 0);
            }
            Assert.True((m.Flags(TimeFieldModel.FieldSlot, 0) & PartFlags.Focus) != 0);
        }

        [Fact]
        public void AMovedSegmentBumpsThePartsVersion()
        {
            (_, TimeFieldModel m) = Make(5);
            m.Begin();
            int v = m.PartsVersion;
            m.Move(1);
            Assert.NotEqual(v, m.PartsVersion);
        }

        [Fact]
        public void TheSegmentLabelsAreTheHostsText()
        {
            (_, TimeFieldModel m) = Make(5);
            m.SetSegmentLabels("an", "jour", "heure", "minute", "seconde");
            Assert.Equal("jour", m.LabelOf(TimeFieldModel.FirstSegmentSlot + 1, 0));
        }

        [Fact]
        public void AKeyTheFieldDoesNotReadIsNotHandled()
        {
            (_, TimeFieldModel m) = Make(5);
            m.Begin();
            Assert.False(m.Key(PartKey.Home, ChangeSource.Keyboard));
            Assert.False(m.Key(PartKey.Tab, ChangeSource.Keyboard));
        }

        // ---- the agent bridge ----

        private static (CommitPath path, List<Commit> settled, CommitTarget<double> t, Host h, TimeFieldModel m) Target(double value = 0)
        {
            var path    = new CommitPath("Window", () => 0);
            var settled = new List<Commit>();
            path.Settled += settled.Add;
            var h = new Host { Value = value };
            CommitTarget<double> t = path.Target("TimeField", () => h.Value, v => h.Value = v, "Time to node");
            var m = new TimeFieldModel(() => h.Value, t.Set, Kerbin, TimeFieldMode.Duration) { Label = "Time to node" };
            t.Model = m;
            return (path, settled, t, h, m);
        }

        [Fact]
        public void TheBridgeListsATimeFieldWithItsTextAndItsActions()
        {
            (_, _, CommitTarget<double> t, _, _) = Target(Secs(Kerbin, 1, 23, 4, 5, 6));
            ControlInfo info = ControlInfo.Of(t);
            Assert.Equal("time", info.Kind);
            Assert.Equal("Time to node", info.Label);
            Assert.Equal("1y 23d 04:05:06", info.Value);
            Assert.Equal(new[] { "nudge", "set" }, info.Actions);
            Assert.Equal("time", ControlInfo.KindOf(t));
        }

        [Fact]
        public void AnAgentSetsAWholeTextAsOneCommitAsTheAgent()
        {
            (_, List<Commit> settled, CommitTarget<double> t, Host h, _) = Target();
            Assert.Null(ControlActions.Run(t, "set", new[] { "1y", "2d", "3:04:05" }));
            Assert.Equal(Secs(Kerbin, 1, 2, 3, 4, 5), h.Value);
            Assert.Single(settled);
            Assert.Equal(ChangeSource.Agent, settled[0].Source);
            Assert.NotNull(ControlActions.Run(t, "set", new[] { "banana" }));
            Assert.Equal(Secs(Kerbin, 1, 2, 3, 4, 5), h.Value);
        }

        [Fact]
        public void AnAgentNudgesASegmentByName()
        {
            (_, _, CommitTarget<double> t, Host h, _) = Target(0);
            Assert.Null(ControlActions.Run(t, "nudge", new[] { "+2", "hour" }));
            Assert.Equal(7200, h.Value);
            Assert.Null(ControlActions.Run(t, "nudge", new[] { "-1", "minute" }));
            Assert.Equal(7140, h.Value);
            Assert.Null(ControlActions.Run(t, "nudge", new string[0]));
            Assert.Equal(7141, h.Value);
            Assert.NotNull(ControlActions.Run(t, "nudge", new[] { "fortnight" }));
        }

        // ---- no garbage ----

        [Fact]
        public void KeysTypingAndStepsAllocateNothing()
        {
            (_, TimeFieldModel m) = Make(Secs(Kerbin, 1, 23, 4, 5, 6));
            m.Begin();
            // warm up: the first calls make the text
            m.Key(PartKey.Right, ChangeSource.Keyboard);
            m.Key(PartKey.Up, ChangeSource.Keyboard);
            m.Key(PartKey.Down, ChangeSource.Keyboard);
            CharBuffer text = m.Text;
            AssertionExtensions.ShouldNotAllocate(() =>
            {
                m.Key(PartKey.Right, ChangeSource.Keyboard);
                m.Key(PartKey.Up, ChangeSource.Keyboard);
                m.Key(PartKey.Down, ChangeSource.Keyboard);
                m.Key(PartKey.Left, ChangeSource.Keyboard);
                m.TypeDigit('1');
                m.Backspace();
                m.TypeSeparator(':');
                m.Sync();
                _ = m.Text.Length;
                _ = m.Flags(TimeFieldModel.FieldSlot, 0);
                _ = m.SegmentStart(TimeSegment.Day);
            });
            Assert.Same(text, m.Text);
        }
    }
}
