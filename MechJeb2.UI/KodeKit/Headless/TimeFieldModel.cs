#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>
    /// The length of a day and of a year, handed to a <see cref="TimeFieldModel"/> by its host (MechJeb's from KSP's date formatter,
    /// <c>KSPUtil.dateTimeFormatter</c>, which a calendar mod can replace; this folder can't read it). Kerbin's calendar is 6 hour
    /// days and 426 day years, Earth's 24 hour days and 365 day years. A year need not be a whole number of days
    /// (<see cref="FromLengths"/>): its last day is then shorter, as in KSP's own dates.
    /// </summary>
    public struct KspCalendar : IEquatable<KspCalendar>
    {
        /// <summary>Seconds in a day.</summary>
        public readonly int SecondsPerDay;

        /// <summary>Days a year starts (its last one shorter when the year is not a whole number of days).</summary>
        public readonly int DaysPerYear;

        private readonly long secondsPerYear;

        public KspCalendar(int secondsPerDay, int daysPerYear)
        {
            if (secondsPerDay <= 0) throw new ArgumentOutOfRangeException(nameof(secondsPerDay));
            if (daysPerYear <= 0) throw new ArgumentOutOfRangeException(nameof(daysPerYear));
            SecondsPerDay = secondsPerDay;
            DaysPerYear = daysPerYear;
            secondsPerYear = (long)secondsPerDay * daysPerYear;
        }

        private KspCalendar(int secondsPerDay, long secondsPerYear, int daysPerYear)
        {
            SecondsPerDay = secondsPerDay;
            this.secondsPerYear = secondsPerYear;
            DaysPerYear = daysPerYear;
        }

        /// <summary>
        /// A calendar of a day and a year given in seconds, as KSP's date formatter gives them (its <c>Day</c> and <c>Year</c>): the
        /// year may hold a part of a day.
        /// </summary>
        public static KspCalendar FromLengths(int secondsPerDay, long secondsPerYear)
        {
            if (secondsPerDay <= 0) throw new ArgumentOutOfRangeException(nameof(secondsPerDay));
            if (secondsPerYear <= 0) throw new ArgumentOutOfRangeException(nameof(secondsPerYear));
            return new KspCalendar(secondsPerDay, secondsPerYear, (int)Math.Min(int.MaxValue, (secondsPerYear + secondsPerDay - 1) / secondsPerDay));
        }

        /// <summary>Kerbin's calendar: 6 hour days, 426 day years (KSP's default).</summary>
        public static KspCalendar Kerbin => new KspCalendar(6 * 3600, 426);

        /// <summary>Earth's calendar: 24 hour days, 365 day years.</summary>
        public static KspCalendar Earth => new KspCalendar(24 * 3600, 365);

        /// <summary>Seconds in a year.</summary>
        public long SecondsPerYear => secondsPerYear;

        /// <summary>Whether this is a made calendar (the default value, with no day, is not).</summary>
        public bool IsSet => SecondsPerDay > 0 && secondsPerYear > 0;

        public bool Equals(KspCalendar other) => SecondsPerDay == other.SecondsPerDay && secondsPerYear == other.secondsPerYear;

        public override bool Equals(object obj) => obj is KspCalendar c && Equals(c);

        public override int GetHashCode() => SecondsPerDay * 397 ^ secondsPerYear.GetHashCode();
    }

    /// <summary>What a <see cref="TimeFieldModel"/>'s seconds mean.</summary>
    public enum TimeFieldMode
    {
        /// <summary>A length of time: years and days counted from 0 (0y 0d 00:00:00 is no time at all).</summary>
        Duration,

        /// <summary>A date (universal time): years and days counted from 1 (1y 1d 00:00:00 is UT 0).</summary>
        Date
    }

    /// <summary>The segments of a <see cref="TimeFieldModel"/>'s text, in order.</summary>
    public enum TimeSegment { Year, Day, Hour, Minute, Second }

    /// <summary>
    /// A time in seconds edited as segments in one text field, without Unity: the behaviour of KodeKit's <c>TimeField</c> (a KSP date
    /// or a duration, "1y 23d 04:05:06"), on a <see cref="ValueModel{T}"/> of seconds. The calendar (<see cref="KspCalendar"/>) is
    /// the host's; the model never reads KSP.
    /// <list type="bullet">
    /// <item>The text is always the five segments, <c>{y}y {d}d {hh}:{mm}:{ss}</c> (<see cref="Format"/>, into a
    /// <see cref="CharBuffer"/>: nothing allocates), so the segments' places are stable (<see cref="SegmentStart"/>,
    /// <see cref="SegmentLength"/>: the view selects the focused one). A <see cref="TimeFieldMode.Date"/> counts years and days from
    /// 1, a <see cref="TimeFieldMode.Duration"/> from 0. The field shows and writes whole seconds: <see cref="Parse"/>, a step and a typed
    /// draft round down, and a value with a fraction of a second keeps it until the player changes the time (an edit that leaves the
    /// shown seconds as they were writes nothing). No value below 0 is shown, typed or stepped to; with <see cref="AllowNone"/> the
    /// value NaN is "none", shown as "-".</item>
    /// <item>The focused segment (<see cref="Segment"/>) is a <see cref="ListNav"/> over the five: Left and Right move it, with no
    /// wrap; an edit starts on the year.</item>
    /// <item>Up and Down step the focused segment by one unit and write the value at once (reason <see cref="ChangeReason.Step"/>),
    /// with a carry: 59 s + 1 is 1 m 0 s, a day past the year's last is the next year's first. A step that would go below 0 stops at 0;
    /// from 0 (or a value below it) it is refused. No time is longer than a billion years (<see cref="Parse"/> refuses one, a step stops
    /// there, a value set from outside shows as that). The draft typed so far goes in with the step.</item>
    /// <item>A digit typed fills the focused segment (the first digit replaces what it showed) and moves to the next segment once the
    /// segment is full: 3 digits for the day, 2 for the hours, minutes and seconds; the year takes any (up to 9) and never moves on.
    /// A value past its segment (75 in the seconds) shows as typed until the segment is left, then carries. A separator or a unit
    /// letter (space, ':', '.', ',', y d h m s) ends the segment being typed in and moves to the next; one that follows an end that moved on
    /// already (the colon after "04") is taken in. Backspace empties the focused segment, or a digit typed in it; an empty segment
    /// is 0 at the commit (1 in a date's year and day).</item>
    /// <item>A text typed over several characters, pasted or set by a host (<see cref="Type"/>, <see cref="SetText"/>) parses as a whole
    /// through <see cref="Parse"/>: "1y 23d 4:05:06", "4:05:06", "5:06", "1h 30m", "3600" seconds, and "-" for none with
    /// <see cref="AllowNone"/>. A text that doesn't parse stays in the field as typed and is <see cref="Invalid"/>: Enter keeps the
    /// edit open, a focus loss ends it with nothing written.</item>
    /// <item>The typed draft is written at Enter (reason <see cref="ChangeReason.Enter"/>) or when the field is left
    /// (<see cref="ChangeReason.FocusOut"/>), once, and only when it changed; Escape returns to the value the edit started from
    /// (<see cref="ChangeReason.Escape"/>), writing it back only when a step of this edit changed it (a value the host changed
    /// itself is left as it is).</item>
    /// <item>Typing goes through <see cref="Type"/> (the field's whole text, as TMP reports it). While the host has the focused
    /// segment selected (<see cref="SegmentSelected"/>, how the view shows it), the text is that segment replaced: by one character (a
    /// typed digit, even the one it showed), by nothing (Backspace), or by a pasted time. Otherwise a one-character insertion or a
    /// deletion inside a segment is a typed digit or a Backspace, and anything else parses as a whole.</item>
    /// <item>Disabled or read-only values open no edit and take no step; an edit open when the value turns read-only ends with
    /// nothing written (<see cref="TextEditEnd.Disabled"/>).</item>
    /// </list>
    /// </summary>
    public sealed class TimeFieldModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a time field; set text ("1y 23d 4:05:06", "4:05:06", "3600" seconds, "-" for none), one edit;
        // nudge [+n|-n] [year|day|hour|minute|second]: a segment's step (the seconds when none is named), n times, each a commit ----

        string IAgentControl.Kind(CommitTarget target) => "time";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "time";
            into.Label = Label;
            into.Value = ShownText;
            into.Invalid = Invalid;
            into.Actions = AgentControl.StepperActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action == "set")
            {
                string text = string.Join(" ", args);
                refusal = SetText(text, source) ? null : $"the field does not accept \"{text}\"";
                return true;
            }
            if (!AgentControl.IsNudge(action)) return false;
            int n = action == "decrement" ? -1 : 1;
            TimeSegment segment = TimeSegment.Second;
            foreach (string a in args)
            {
                string word = (a ?? "").ToLowerInvariant();
                if (word == "year" || word == "y") segment = TimeSegment.Year;
                else if (word == "day" || word == "d") segment = TimeSegment.Day;
                else if (word == "hour" || word == "h") segment = TimeSegment.Hour;
                else if (word == "minute" || word == "m") segment = TimeSegment.Minute;
                else if (word == "second" || word == "s") segment = TimeSegment.Second;
                else if (!AgentControl.NudgeWord(action, a == null ? null : word, ref n))
                {
                    refusal = "nudge takes a count (+3, -1) and a segment (year, day, hour, minute, second)";
                    return true;
                }
            }
            refusal = AgentControl.NudgeCount(n);
            if (refusal != null) return true;
            for (int i = 0; i < Math.Abs(n); i++)
                if (!Step(segment, Math.Sign(n), source))
                {
                    refusal = "refused";
                    return true;
                }
            return true;
        }

        const int Segments = 5;
        const int YearDigits = 9;

        static readonly int[] FullDigits = { int.MaxValue, 3, 2, 2, 2 };
        static readonly char[] Whitespace = { ' ', '\t', '\n', '\r' };
        static readonly bool[] NoneEmpty = new bool[Segments];

        // the static Format's segments: one per thread, made on its first call
        [ThreadStatic]
        static long[] formatParts;

        /// <summary>What the value is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        readonly Action beginSession, endSession;
        readonly ListNav nav;

        // the draft: the segments as shown (a date's year and day from 1), what each shows while it is typed in
        readonly long[] parts = new long[Segments];
        readonly bool[] empty = new bool[Segments];
        readonly long[] shownParts = new long[Segments];
        readonly int[] starts = new int[Segments];
        readonly int[] lengths = new int[Segments];
        bool draftNone;
        string badText;
        bool typed;
        int entryDigits;
        long entryValue;
        double loaded;
        // a step wrote during this edit: Escape writes the original back only then
        bool stepped;

        // the text, rebuilt when the draft or the value moved
        readonly CharBuffer text = new CharBuffer(24);
        string textString = "";
        bool built;
        bool builtEditing;
        double builtValue;
        int version, builtVersion;

        /// <summary>
        /// A time field on the seconds read by <paramref name="get"/> and written by <paramref name="set"/> (KodeKit's commit target),
        /// editable while <paramref name="enabled"/> holds (always when null). <paramref name="beginSession"/> and
        /// <paramref name="endSession"/> open and close the host's group around an edit (one commit per edit).
        /// </summary>
        public TimeFieldModel(Func<double> get, Action<double, ChangeSource> set, KspCalendar calendar, TimeFieldMode mode, Func<bool> enabled = null,
            Action beginSession = null, Action endSession = null)
        {
            Store = new ValueModel<double>(get, set, enabled);
            Calendar = calendar.IsSet ? calendar : KspCalendar.Kerbin;
            Mode = mode;
            this.beginSession = beginSession;
            this.endSession = endSession;
            nav = new ListNav(CountSegments) { HomeEnd = false };
            nav.Reset(0);
            nav.HighlightChanged += _ =>
            {
                // the segment left takes its typed value in: a carry shows
                Normalize();
                entryDigits = 0;
                Changed();
            };
            loaded = Store.Value;
            Touch();
        }

        static int CountSegments() => Segments;

        // the longest time the field shows, types or parses: a billion years (what the year's 9 digits reach), so that a segment never
        // overflows a long
        static double MaxSeconds(KspCalendar c) => Math.Min((double)c.SecondsPerYear * 1e9, 9e18);

        /// <summary>The seconds, their source and their refusals (<see cref="ValueModel{T}.Allow"/> refuses a write).</summary>
        public ValueModel<double> Store { get; }

        /// <summary>The host's day and year.</summary>
        public KspCalendar Calendar { get; }

        /// <summary>Whether the seconds are a duration or a date.</summary>
        public TimeFieldMode Mode { get; }

        /// <summary>Whether "-" (the value NaN) is a value: none.</summary>
        public bool AllowNone { get; set; }

        /// <summary>Whether an edit is open.</summary>
        public bool Editing { get; private set; }

        /// <summary>The value the edit started from: what Escape returns to.</summary>
        public double Original { get; private set; }

        /// <summary>Whether the text parses: false while a whole text typed or pasted doesn't.</summary>
        public bool Valid => badText == null;

        /// <summary>Whether a text that doesn't parse is in the field: the negation of <see cref="Valid"/>.</summary>
        public bool Invalid => badText != null;

        /// <summary>Whether the player typed during this edit.</summary>
        public bool Typed => typed;

        /// <summary>Whether the value changed underneath a typed draft.</summary>
        public bool Stale => Editing && typed && !SameValue(Value, loaded);

        /// <summary>The seconds now.</summary>
        public double Value => Store.Value;

        /// <summary>The seconds as last read.</summary>
        public double Shown => Store.Shown;

        /// <summary>Whether the value can be edited now.</summary>
        public bool Enabled => Store.Enabled;

        /// <summary>Whether the value is read-only now.</summary>
        public bool ReadOnly => Store.ReadOnly;

        /// <summary>The source of the last write.</summary>
        public ChangeSource LastSource => Store.LastSource;

        /// <summary>The reason of the last write: Step, Enter, FocusOut or Escape.</summary>
        public ChangeReason LastReason => Store.LastReason;

        /// <summary>How the last edit ended.</summary>
        public TextEditEnd LastEnd { get; private set; }

        /// <summary>The seconds changed (by a write, or seen by a sync).</summary>
        public event Action<ValueChange<double>> ValueChanged
        {
            add => Store.ValueChanged += value;
            remove => Store.ValueChanged -= value;
        }

        /// <summary>The focused segment.</summary>
        public TimeSegment Segment => (TimeSegment)Math.Max(0, nav.Highlight);

        bool Locked => !Enabled || ReadOnly;

        long SecondsPerDay => Calendar.SecondsPerDay;

        long SecondsPerYear => Calendar.SecondsPerYear;

        // ---- the text ----

        /// <summary>
        /// What the field shows: the draft while an edit is open, else the value. A buffer the model reuses (valid until the next call
        /// that changes the draft or the value).
        /// </summary>
        public CharBuffer Text
        {
            get
            {
                EnsureText();
                return text;
            }
        }

        /// <summary>The text as a string, made again only when it changed.</summary>
        public string ShownText
        {
            get
            {
                EnsureText();
                return textString;
            }
        }

        /// <summary>Where the segment's characters start in <see cref="Text"/>.</summary>
        public int SegmentStart(TimeSegment s)
        {
            EnsureText();
            return starts[(int)s];
        }

        /// <summary>How many characters the segment has in <see cref="Text"/> (0: empty, or the text is not segmented).</summary>
        public int SegmentLength(TimeSegment s)
        {
            EnsureText();
            return lengths[(int)s];
        }

        /// <summary>The segment the character at <paramref name="position"/> is in, or just after (-1: none, a separator).</summary>
        public int SegmentAt(int position)
        {
            EnsureText();
            if (badText != null) return -1;
            for (int i = 0; i < Segments; i++)
                if (position >= starts[i] && position <= starts[i] + lengths[i]) return i;
            return -1;
        }

        /// <summary>Writes <paramref name="seconds"/> into <paramref name="into"/> as the field shows it (appended; nothing allocates).</summary>
        public void Format(double seconds, CharBuffer into) => Format(seconds, Calendar, Mode, into);

        /// <summary>Writes <paramref name="seconds"/> in <paramref name="calendar"/> into <paramref name="into"/>: "1y 23d 04:05:06", "-" for NaN.</summary>
        public static void Format(double seconds, KspCalendar calendar, TimeFieldMode mode, CharBuffer into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (double.IsNaN(seconds))
            {
                into.Append('-');
                return;
            }
            long[] p = formatParts ?? (formatParts = new long[Segments]);
            Decompose(seconds, calendar.IsSet ? calendar : KspCalendar.Kerbin, mode, p);
            Layout(into, p, NoneEmpty, -1, 0, null, null);
        }

        static void Decompose(double seconds, KspCalendar cal, TimeFieldMode mode, long[] into)
        {
            long total = seconds > 0 ? (long)Math.Floor(Math.Min(seconds, MaxSeconds(cal))) : 0;
            long perYear = cal.SecondsPerYear, perDay = cal.SecondsPerDay;
            into[0] = total / perYear;
            long rest = total % perYear;
            into[1] = rest / perDay;
            rest %= perDay;
            into[2] = rest / 3600;
            into[3] = rest % 3600 / 60;
            into[4] = rest % 60;
            if (mode == TimeFieldMode.Date)
            {
                into[0]++;
                into[1]++;
            }
        }

        // the five segments as text; the one being typed in shows its digits as typed, the others are padded
        static void Layout(CharBuffer b, long[] p, bool[] isEmpty, int typing, int typingDigits, int[] startsOut, int[] lengthsOut)
        {
            for (int i = 0; i < Segments; i++)
            {
                int start = b.Length;
                if (!isEmpty[i])
                {
                    // the segment typed in keeps the zeros typed ("05" until it is left), the others the two digits of a clock
                    int width = i == typing ? typingDigits : i >= 2 ? 2 : 1;
                    int shown = 1;
                    for (long t = p[i]; t >= 10; t /= 10) shown++;
                    for (; shown < width; shown++) b.Append('0');
                    b.AppendInt(p[i]);
                }
                if (startsOut != null)
                {
                    startsOut[i] = start;
                    lengthsOut[i] = b.Length - start;
                }
                switch (i)
                {
                    case 0:
                        b.Append("y ");
                        break;
                    case 1:
                        b.Append("d ");
                        break;
                    case 2:
                    case 3:
                        b.Append(':');
                        break;
                }
            }
        }

        void EnsureText()
        {
            double v = Editing ? 0 : Store.Value;
            if (built && builtEditing == Editing && (Editing ? builtVersion == version : SameValue(builtValue, v))) return;
            text.Clear();
            if (Editing && badText != null)
            {
                text.Append(badText);
                for (int i = 0; i < Segments; i++) starts[i] = lengths[i] = 0;
            }
            else if (Editing && draftNone)
            {
                text.Append('-');
                for (int i = 0; i < Segments; i++) starts[i] = lengths[i] = 0;
            }
            else if (Editing) Layout(text, parts, empty, entryDigits > 0 ? (int)Segment : -1, entryDigits, starts, lengths);
            else if (double.IsNaN(v))
            {
                text.Append('-');
                for (int i = 0; i < Segments; i++) starts[i] = lengths[i] = 0;
            }
            else
            {
                Decompose(v, Calendar, Mode, shownParts);
                Layout(text, shownParts, NoneEmpty, -1, 0, starts, lengths);
            }
            built = true;
            builtEditing = Editing;
            builtValue = v;
            builtVersion = version;
            if (!SameText(textString, 0, textString.Length)) textString = text.ToString();
        }

        // ---- parsing ----

        /// <summary>
        /// The seconds a typed or pasted text means, or false. Tokens are separated by spaces: a number with a unit letter
        /// (<c>1y</c>, <c>23d</c>, <c>4h</c>, <c>5m</c>, <c>6s</c>), a clock (<c>4:05:06</c> hours, minutes, seconds; <c>5:06</c> minutes,
        /// seconds), and, alone, a plain number of seconds (<c>3600</c>). A <see cref="TimeFieldMode.Date"/> counts a year and a day from
        /// 1 (a 0 is the first, as an emptied segment is when typed), a duration from 0; a total over a billion years is refused; a date without a year or a day starts at its first. "-" is none (NaN) when <paramref name="allowNone"/>.
        /// A negative value, a sign, an unknown letter or a number that is none is refused. Allocates: it runs on a commit, never per frame.
        /// </summary>
        public static bool Parse(string text, KspCalendar calendar, TimeFieldMode mode, bool allowNone, out double seconds)
        {
            seconds = 0;
            if (text == null) return false;
            if (!calendar.IsSet) calendar = KspCalendar.Kerbin;
            string trimmed = text.Trim();
            if (trimmed.Length == 0) return false;
            if (trimmed == "-")
            {
                seconds = double.NaN;
                return allowNone;
            }
            string[] tokens = trimmed.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries);
            double year = 0, day = 0, clock = 0;
            bool sawYear = false, sawDay = false;
            foreach (string token in tokens)
            {
                char last = char.ToLowerInvariant(token[token.Length - 1]);
                double n;
                if (last == 'y' || last == 'd' || last == 'h' || last == 'm' || last == 's')
                {
                    // a unit with no number is 0: an emptied segment
                    string digits = token.Substring(0, token.Length - 1);
                    if (!Number(digits, true, out n)) return false;
                    switch (last)
                    {
                        case 'y':
                            year += n;
                            sawYear = true;
                            break;
                        case 'd':
                            day += n;
                            sawDay = true;
                            break;
                        case 'h':
                            clock += n * 3600;
                            break;
                        case 'm':
                            clock += n * 60;
                            break;
                        default:
                            clock += n;
                            break;
                    }
                }
                else if (token.IndexOf(':') >= 0)
                {
                    string[] clockParts = token.Split(':');
                    if (clockParts.Length < 2 || clockParts.Length > 3) return false;
                    double c = 0;
                    foreach (string part in clockParts)
                    {
                        if (!Number(part, true, out n)) return false;
                        c = c * 60 + n;
                    }
                    clock += c;
                }
                else
                {
                    // a bare number is the whole text: seconds
                    if (tokens.Length != 1 || !Number(token, false, out n) || n > MaxSeconds(calendar)) return false;
                    seconds = Math.Floor(n);
                    return true;
                }
            }
            double total;
            if (mode == TimeFieldMode.Date)
            {
                // a year or a day of 0 is the first, as an emptied one is when typed
                if (sawYear && year < 1) year = 1;
                if (sawDay && day < 1) day = 1;
                total = (sawYear ? year - 1 : 0) * calendar.SecondsPerYear + (sawDay ? day - 1 : 0) * calendar.SecondsPerDay + clock;
            }
            else total = year * calendar.SecondsPerYear + day * calendar.SecondsPerDay + clock;
            if (double.IsNaN(total) || double.IsInfinity(total) || total < 0 || total > MaxSeconds(calendar)) return false;
            seconds = Math.Floor(total);
            return true;
        }

        // digits with at most one point; an empty text is 0 when allowed
        static bool Number(string s, bool emptyIsZero, out double v)
        {
            v = 0;
            if (s.Length == 0) return emptyIsZero;
            bool point = false;
            foreach (char c in s)
            {
                if (c == '.' && !point) point = true;
                else if (c < '0' || c > '9') return false;
            }
            return double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v);
        }

        /// <summary>Whether <paramref name="s"/> parses as this field's time (<see cref="Parse"/>): a text field's <c>parses</c> check.</summary>
        public bool Parses(string s) => Parse(s, Calendar, Mode, AllowNone, out _);

        // ---- the edit ----

        /// <summary>Opens an edit on the year. False when one is open already (it is kept) or the value is disabled or read-only.</summary>
        public bool Begin()
        {
            if (Editing || Locked) return false;
            Editing = true;
            Original = Store.Value;
            LoadDraft(Original);
            typed = false;
            stepped = false;
            badText = null;
            nav.Reset(0);
            beginSession?.Invoke();
            Changed();
            return true;
        }

        void LoadDraft(double value)
        {
            loaded = value;
            draftNone = double.IsNaN(value);
            Decompose(draftNone ? 0 : value, Calendar, Mode, parts);
            Array.Clear(empty, 0, Segments);
            entryDigits = 0;
            entryValue = 0;
        }

        // the draft's seconds with every segment as it shows now (an empty one is 0, a date's year and day at least 1)
        double DraftSeconds()
        {
            if (draftNone) return double.NaN;
            long y = parts[0], d = parts[1];
            if (Mode == TimeFieldMode.Date)
            {
                y = Math.Max(1, y) - 1;
                d = Math.Max(1, d) - 1;
            }
            return y * SecondsPerYear + d * SecondsPerDay + parts[2] * 3600 + parts[3] * 60 + parts[4];
        }

        // a segment typed past its range carries into the next; an empty one becomes 0
        void Normalize()
        {
            if (!Editing || badText != null || draftNone) return;
            double total = DraftSeconds();
            Decompose(total, Calendar, Mode, parts);
            Array.Clear(empty, 0, Segments);
        }

        static bool SameValue(double a, double b) => double.IsNaN(a) ? double.IsNaN(b) : a == b;

        // the value as the field shows and writes it: whole seconds (none stays none)
        static double Whole(double v) => double.IsNaN(v) || double.IsInfinity(v) ? v : Math.Floor(v);

        /// <summary>Focuses a segment (a click on it, a key). False when no edit is open or it is the focused one already.</summary>
        public bool Focus(TimeSegment segment, ChangeReason reason = ChangeReason.ItemPress) => Editing && nav.Set((int)segment, reason);

        /// <summary>Moves the focused segment by <paramref name="by"/> (Left and Right), with no wrap. False at an end.</summary>
        public bool Move(int by) => Editing && nav.Move(by);

        /// <summary>
        /// A digit typed in the focused segment (see the model's rules). False when no edit can open, the text is invalid, or
        /// <paramref name="digit"/> is no digit.
        /// </summary>
        public bool TypeDigit(char digit)
        {
            if (digit < '0' || digit > '9') return false;
            if (!Editing && !Begin()) return false;
            if (badText != null) return false;
            if (draftNone)
            {
                draftNone = false;
                Decompose(0, Calendar, Mode, parts);
            }
            int seg = (int)Segment;
            // a full segment starts a new entry (the last one, which has no next to move to)
            if (entryDigits >= FullDigits[seg]) entryDigits = 0;
            if (entryDigits == 0 || empty[seg]) entryValue = 0;
            if (entryDigits < YearDigits)
            {
                entryValue = entryValue * 10 + (digit - '0');
                entryDigits++;
            }
            parts[seg] = entryValue;
            empty[seg] = false;
            typed = true;
            if (entryDigits >= FullDigits[seg])
            {
                // full: on to the next segment, which normalises this one (the last one has none: it carries when it is left)
                nav.Move(1);
            }
            Changed();
            return true;
        }

        /// <summary>Backspace: empties the focused segment, or the last digit typed in it. False when no edit can open or the text is invalid.</summary>
        public bool Backspace()
        {
            if (!Editing && !Begin()) return false;
            if (badText != null) return false;
            if (draftNone) return false;
            int seg = (int)Segment;
            if (entryDigits > 0 && !empty[seg])
            {
                entryValue /= 10;
                entryDigits--;
                parts[seg] = entryValue;
                empty[seg] = entryDigits == 0;
            }
            else
            {
                parts[seg] = 0;
                empty[seg] = true;
                entryDigits = 0;
                entryValue = 0;
            }
            typed = true;
            Changed();
            return true;
        }

        /// <summary>A separator or a unit letter: ends the segment being typed in and moves on; one with nothing typed is taken in. False for another character.</summary>
        public bool TypeSeparator(char c)
        {
            switch (char.ToLowerInvariant(c))
            {
                case ' ':
                case ':':
                case '.':
                case ',':
                case 'y':
                case 'd':
                case 'h':
                case 'm':
                case 's':
                    if (!Editing && !Begin()) return false;
                    if (badText != null) return false;
                    if (entryDigits > 0 && !nav.Move(1))
                    {
                        Normalize();
                        entryDigits = 0;
                        Changed();
                    }
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>"-" with <see cref="AllowNone"/>: the draft is none.</summary>
        public bool TypeNone()
        {
            if (!AllowNone) return false;
            if (!Editing && !Begin()) return false;
            draftNone = true;
            badText = null;
            typed = true;
            entryDigits = 0;
            Changed();
            return true;
        }

        /// <summary>
        /// The field's whole text as the text box reports it, <paramref name="newText"/>: a one-character insertion in a segment is a typed
        /// digit or separator, a deletion in a segment a Backspace, anything else (a paste, a replaced selection, a host's text) parses as a
        /// whole. Opens the edit when none is. False when nothing took the text (the host shows <see cref="ShownText"/> again).
        /// </summary>
        public bool Type(string newText, ChangeSource source)
        {
            newText = newText ?? "";
            if (!Editing && !Begin()) return false;
            EnsureText();
            int n = text.Length;
            if (badText == null)
            {
                // the focused segment is selected: what TMP reports is that selection replaced by what was typed (or pasted), and it
                // can't be told from an insertion or a deletion by the texts alone (the digit typed may be the one the segment showed)
                if (SegmentSelected)
                {
                    int s = nav.Highlight, start = starts[s], tail = n - start - lengths[s], middle = newText.Length - start - tail;
                    if (middle >= 0 && SameText(newText, 0, start, 0) && SameText(newText, newText.Length - tail, tail, n - tail))
                    {
                        if (middle == 0)
                        {
                            // the selection deleted: the segment is emptied
                            entryDigits = 0;
                            return Backspace();
                        }
                        if (middle == 1) return TypeChar(newText[start]);
                        // several keys that reached the text box in one frame are the keys typed one by one; a time pasted over the
                        // segment is the time; anything else is a text that doesn't parse as it is
                        string pasted = newText.Substring(start, middle);
                        if (AllDigits(newText, start, middle)) return TypeDigits(pasted);
                        return TypeWhole(Parses(pasted) ? pasted : newText);
                    }
                }
                if (SameText(newText, 0, newText.Length)) return true;
                if (newText.Length == 0)
                {
                    Array.Clear(parts, 0, Segments);
                    for (int i = 0; i < Segments; i++) empty[i] = true;
                    draftNone = false;
                    typed = true;
                    entryDigits = 0;
                    Changed();
                    return true;
                }
                int p = 0;
                while (p < n && p < newText.Length && newText[p] == text[p]) p++;
                int suffix = 0;
                while (suffix < n - p && suffix < newText.Length - p && newText[newText.Length - 1 - suffix] == text[n - 1 - suffix]) suffix++;
                int removed = n - p - suffix, inserted = newText.Length - p - suffix;
                int seg = SegmentAt(p);
                if (removed == 0 && inserted == 1)
                {
                    // a character equal to the ones before it could have gone in at any of their places: the focused segment's is the
                    // one the player typed in, else the first place that is in a segment
                    int focused = nav.Highlight;
                    for (int q = p; q >= 0 && (q == p || newText[q] == newText[p]); q--)
                    {
                        int at = SegmentAt(q);
                        if (at == focused)
                        {
                            p = q;
                            seg = at;
                            break;
                        }
                        if (seg < 0 && at >= 0)
                        {
                            seg = at;
                            p = q;
                        }
                    }
                }
                if (removed == 0 && inserted >= 2 && seg >= 0 && AllDigits(newText, p, inserted))
                {
                    // digits inserted at the caret in one frame: typed one by one in the segment they went into
                    if (nav.Highlight != seg) nav.Set(seg, ChangeReason.ItemPress);
                    return TypeDigits(newText.Substring(p, inserted));
                }
                if (seg >= 0 && removed <= lengths[seg] && p + removed <= starts[seg] + lengths[seg] && (inserted == 1 || inserted == 0 && removed >= 1))
                {
                    if (nav.Highlight != seg) nav.Set(seg, ChangeReason.ItemPress);
                    if (inserted == 0) return Backspace();
                    return TypeChar(newText[p]);
                }
            }
            return TypeWhole(newText);
        }

        /// <summary>
        /// Whether the host's field has the focused segment selected (its characters, or the caret at an empty segment's place): a text it
        /// reports then is that selection replaced. The host sets it as it selects the segment and clears it when the selection moves.
        /// </summary>
        public bool SegmentSelected { get; set; }

        static bool AllDigits(string s, int from, int length)
        {
            if (length <= 0) return false;
            for (int i = from; i < from + length; i++)
                if (s[i] < '0' || s[i] > '9') return false;
            return true;
        }

        // digits typed in one frame: each fills the focused segment in turn, which moves on when it is full
        bool TypeDigits(string digits)
        {
            foreach (char c in digits)
                if (!TypeDigit(c)) return false;
            return true;
        }

        // a character typed: a digit fills, a dash is none, anything else ends the segment or is refused
        bool TypeChar(char c)
        {
            if (c >= '0' && c <= '9') return TypeDigit(c);
            return c == '-' ? TypeNone() : TypeSeparator(c);
        }

        // whether the characters of s from sFrom, as many as length, are those of the text from textFrom
        bool SameText(string s, int sFrom, int length, int textFrom)
        {
            if (textFrom + length > text.Length) return false;
            if (sFrom + length > s.Length) return false;
            for (int i = 0; i < length; i++)
                if (s[sFrom + i] != text[textFrom + i]) return false;
            return true;
        }

        // whether s is the text
        bool SameText(string s, int sFrom, int length) => length == text.Length && SameText(s, sFrom, length, 0);

        // a text parsed as a whole becomes the draft; one that doesn't stays as typed, invalid
        bool TypeWhole(string s)
        {
            typed = true;
            if (Parse(s, Calendar, Mode, AllowNone, out double v))
            {
                badText = null;
                LoadDraft(v);
                loaded = Store.Value;
            }
            else badText = s;
            Changed();
            return true;
        }

        /// <summary>A whole text set by a host: opens an edit, parses it and writes it at once (Enter). False, with nothing written, when it doesn't parse.</summary>
        public bool SetText(string s, ChangeSource source)
        {
            if (!Editing && !Begin()) return false;
            TypeWhole(s ?? "");
            TextEditEnd end = Submit(source);
            if (!Editing) return end == TextEditEnd.Committed || end == TextEditEnd.Unchanged;
            Cancel(source);
            return false;
        }

        // ---- stepping ----

        /// <summary>Up (+1) or Down (-1) on the focused segment: one unit with a carry, written at once. See the model's rules.</summary>
        public bool Step(int sign, ChangeSource source) => Step(Segment, sign, source);

        /// <summary>A step of <paramref name="segment"/>, written at once (reason Step). False when refused, or at 0 going down.</summary>
        public bool Step(TimeSegment segment, int sign, ChangeSource source)
        {
            if (sign == 0 || Locked || badText != null) return false;
            double current = Editing ? DraftSeconds() : Whole(Store.Value);
            if (double.IsNaN(current))
            {
                // none: a step up starts from 0
                if (sign < 0) return false;
                current = 0;
            }
            double max = MaxSeconds(Calendar);
            // down from a value of 0 or less would raise it to 0; up at the longest time shown stays
            if (sign < 0 && current <= 0 || sign > 0 && current >= max) return false;
            double next = current + Math.Sign(sign) * Unit(segment);
            if (next < 0) next = 0;
            if (next > max) next = max;
            if (next == current) return false;
            if (!Store.Set(next, source, ChangeReason.Step)) return false;
            if (Editing)
            {
                stepped = true;
                LoadDraft(Store.Value);
                typed = false;
            }
            Changed();
            return true;
        }

        long Unit(TimeSegment s)
        {
            switch (s)
            {
                case TimeSegment.Year: return SecondsPerYear;
                case TimeSegment.Day: return SecondsPerDay;
                case TimeSegment.Hour: return 3600;
                case TimeSegment.Minute: return 60;
                default: return 1;
            }
        }

        // ---- ending the edit ----

        /// <summary>Enter: ends the edit, writing a changed draft once. A text that doesn't parse is <see cref="TextEditEnd.Refused"/>: the edit stays open.</summary>
        public TextEditEnd Submit(ChangeSource source)
        {
            if (!Editing) return TextEditEnd.None;
            if (badText != null)
            {
                LastEnd = TextEditEnd.Refused;
                return TextEditEnd.Refused;
            }
            return Finish(source, ChangeReason.Enter);
        }

        /// <summary>Focus loss: ends the edit in every case, writing a changed draft once.</summary>
        public TextEditEnd Leave(ChangeSource source)
        {
            if (!Editing) return TextEditEnd.None;
            if (badText != null) return End(TextEditEnd.Refused);
            return Finish(source, ChangeReason.FocusOut);
        }

        /// <summary>Escape: ends the edit with the value as it began, writing it back when a step changed it.</summary>
        public TextEditEnd Cancel(ChangeSource source)
        {
            if (!Editing) return TextEditEnd.None;
            if (stepped && !SameValue(Store.Value, Original)) Store.Set(Original, source, ChangeReason.Escape);
            return End(TextEditEnd.Cancelled);
        }

        /// <summary>Ends the edit without writing anything (the field hidden before it had the keyboard).</summary>
        public TextEditEnd Drop() => Editing ? End(TextEditEnd.Cancelled) : TextEditEnd.None;

        TextEditEnd Finish(ChangeSource source, ChangeReason reason)
        {
            double draft = DraftSeconds();
            if (!typed || SameValue(draft, Whole(Store.Value)))
            {
                // what the segments show is the value: nothing typed changed it (a fraction of a second it has stays)
                return End(TextEditEnd.Unchanged);
            }
            // the edit is over before the write, as a text field's is: the session closes after the write
            EndState(TextEditEnd.Committed);
            if (!Store.Set(draft, source, reason)) LastEnd = TextEditEnd.Refused;
            endSession?.Invoke();
            return LastEnd;
        }

        TextEditEnd End(TextEditEnd how)
        {
            EndState(how);
            endSession?.Invoke();
            return how;
        }

        void EndState(TextEditEnd how)
        {
            Editing = false;
            typed = false;
            stepped = false;
            badText = null;
            entryDigits = 0;
            LastEnd = how;
            Changed();
        }

        /// <summary>
        /// Once a frame: reads the value (a change from outside is <see cref="ValueChanged"/> with Program); an edit open on a value that
        /// turned read-only ends (<see cref="TextEditEnd.Disabled"/>); a draft not typed in follows the value. True when something
        /// the field shows changed.
        /// </summary>
        public bool Sync()
        {
            bool changed = Store.Sync();
            if (Editing)
            {
                if (Locked)
                {
                    End(TextEditEnd.Disabled);
                    return true;
                }
                if (!typed && badText == null && !SameValue(Store.Value, loaded))
                {
                    LoadDraft(Store.Value);
                    Changed();
                    changed = true;
                }
            }
            Touch();
            return changed;
        }

        /// <summary>
        /// A key on the field while it has the keyboard: Up and Down step the focused segment, Left and Right move it, Enter ends the
        /// edit, Escape cancels it. True when handled (also when a step was refused); false for another key or while disabled.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            switch (key)
            {
                case PartKey.Up:
                    return Enabled && (Step(1, source) || true);
                case PartKey.Down:
                    return Enabled && (Step(-1, source) || true);
                case PartKey.Left:
                    return Editing && (nav.Move(-1) || true);
                case PartKey.Right:
                    return Editing && (nav.Move(1) || true);
                case PartKey.Enter:
                    return Editing && (Submit(source) != TextEditEnd.None);
                case PartKey.Escape:
                    return Editing && (Cancel(source) != TextEditEnd.None);
                default:
                    return false;
            }
        }

        // ---- part props: the field (slot 0), a segment each while it is edited (slots 1 to 5) ----

        /// <summary>The slot of the field, and of the first segment.</summary>
        public const int FieldSlot = 0, FirstSegmentSlot = 1;

        static readonly PartKey[] FieldKeys = { PartKey.Up, PartKey.Down, PartKey.Left, PartKey.Right, PartKey.Enter, PartKey.Escape };

        static readonly PartSlot[] Slots =
        {
            new PartSlot("field", PartRole.TextBox, false, true, FieldKeys, style: StyleParts.Field), new PartSlot("segment.y", PartRole.SpinButton),
            new PartSlot("segment.d", PartRole.SpinButton), new PartSlot("segment.h", PartRole.SpinButton),
            new PartSlot("segment.m", PartRole.SpinButton), new PartSlot("segment.s", PartRole.SpinButton)
        };

        readonly string[] segmentLabels = { "year", "day", "hour", "minute", "second" };

        /// <summary>The names of the segments, as the host shows them (year, day, hour, minute, second): the segments' parts' labels.</summary>
        public void SetSegmentLabels(string year, string day, string hour, string minute, string second)
        {
            segmentLabels[0] = year;
            segmentLabels[1] = day;
            segmentLabels[2] = hour;
            segmentLabels[3] = minute;
            segmentLabels[4] = second;
        }

        readonly PartsClock clock = new PartsClock();

        void Touch() =>
            clock.Touch(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(Editing ? 1 : 0, Valid ? 1 : 0), Enabled ? 1 : 0), ReadOnly ? 1 : 0),
                Editing ? nav.Highlight + 1 : 0));

        // a change of the draft: the text is made again, the parts' flags are looked at
        void Changed()
        {
            version++;
            Touch();
        }

        /// <summary>The field and, while it is edited, its five segments (<see cref="IDescribeParts"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => Slots.Length;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == FieldSlot ? 1 : slot > 0 && slot < Slots.Length && Editing ? 1 : 0;

        /// <summary>The field: Focus while edited, Invalid while its text is refused, Disabled and ReadOnly as its value; a segment: Highlighted while it is the focused one.</summary>
        public PartFlags Flags(int slot, int item)
        {
            if (slot == FieldSlot)
                return PartProps.If(Editing, PartFlags.Focus) | PartProps.If(!Valid, PartFlags.Invalid) | PartProps.If(!Enabled, PartFlags.Disabled) |
                       PartProps.If(ReadOnly, PartFlags.ReadOnly);
            return PartProps.If(Editing && nav.Highlight == slot - 1, PartFlags.Highlighted) | PartProps.If(!Enabled, PartFlags.Disabled);
        }

        public string LabelOf(int slot, int item) => slot == FieldSlot ? Label : segmentLabels[slot - 1];

        /// <summary>A click on a segment focuses it (while the field is edited); the field has no click of its own.</summary>
        public bool Press(int slot, int item, ChangeSource source) =>
            slot > 0 && slot < Slots.Length && Editing && (nav.Set(slot - 1, ChangeReason.ItemPress) || nav.Highlight == slot - 1);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => slot == FieldSlot && Key(key, source);
    }
}
