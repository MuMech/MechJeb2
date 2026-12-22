#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>Reads a number from a text: false when the text is no number.</summary>
    public delegate bool NumberParser(string text, out double value);

    /// <summary>Why a <see cref="NumberModel"/>'s text is <see cref="NumberModel.Invalid"/>.</summary>
    public enum NumberProblem
    {
        /// <summary>The text is a number in the range.</summary>
        None,

        /// <summary>The text is no number.</summary>
        NotANumber,

        /// <summary>The number is below <see cref="NumberModel.Min"/>.</summary>
        BelowMin,

        /// <summary>The number is above <see cref="NumberModel.Max"/>.</summary>
        AboveMax
    }

    /// <summary>
    /// What a number field takes, handed to KodeKit's field factories (<c>EditFields.Field</c>, the property grid's rows): they then
    /// draw a <see cref="NumberModel"/> with it.
    /// </summary>
    [NotAWidget("the settings of a NumberModel")]
    public sealed class NumberRange
    {
        /// <summary>The smallest number taken (negative infinity: none).</summary>
        public double Min = double.NegativeInfinity;

        /// <summary>The largest number taken (positive infinity: none).</summary>
        public double Max = double.PositiveInfinity;

        /// <summary>A nudge's step (0: none).</summary>
        public double Step;

        /// <summary>Reads a text's number (null: invariant culture).</summary>
        public NumberParser Parser;

        /// <summary>A nudge's text for a number (null: invariant culture).</summary>
        public Func<double, string> Format;

        /// <summary>Write only when the edit ends (Enter or a focus loss), not as typed: a value whose every write is costly.</summary>
        public bool WriteAtEnd;

        /// <summary>Whether <paramref name="text"/> is a number in the range.</summary>
        public bool Takes(string text) => Check(text, out _) == NumberProblem.None;

        /// <summary>What is wrong with <paramref name="text"/> for this range, and its number (NaN when it is none).</summary>
        public NumberProblem Check(string text, out double value)
        {
            if (!(Parser ?? NumberModel.ParseInvariant)(text ?? "", out value) || double.IsNaN(value))
            {
                value = double.NaN;
                return NumberProblem.NotANumber;
            }
            if (value < Min) return NumberProblem.BelowMin;
            return value > Max ? NumberProblem.AboveMax : NumberProblem.None;
        }

        /// <summary><paramref name="value"/> as the formatter writes it (invariant culture without one): a bound in the unit typed.</summary>
        public string TextOf(double value) => (Format ?? NumberModel.FormatInvariant)(value);

        /// <summary>A model with these settings on the text read by <paramref name="text"/> and written by <paramref name="write"/>.</summary>
        public NumberModel Make(Func<string> text, Action<string, ChangeSource> write, Func<bool> enabled = null, Action beginSession = null,
            Action endSession = null) =>
            new NumberModel(text, write, Parser, Format, enabled, beginSession, endSession) { Min = Min, Max = Max, Step = Step, WriteAtEnd = WriteAtEnd };
    }

    /// <summary>
    /// A number field with a range, without Unity: a value's text, written as typed while it is a number in
    /// [<see cref="Min"/>, <see cref="Max"/>]. The value owns its text (a MechJeb editable keeps and cleans it); the model holds the
    /// edit and the range.
    /// <list type="bullet">
    /// <item><see cref="Begin"/> opens an edit whose <see cref="Draft"/> and <see cref="Original"/> are the value's text. A disabled or
    /// read-only value opens none.</item>
    /// <item><see cref="Type"/>: a text that parses (<see cref="Parser"/>) to a number in the range is written at once (reason Typing),
    /// and the draft becomes the text the value kept. Any other text is held in the draft, <see cref="Invalid"/> with its
    /// <see cref="Problem"/>, and nothing is written: the value keeps its last good number.</item>
    /// <item><see cref="Submit"/> (Enter) on an invalid draft is <see cref="TextEditEnd.Refused"/> and keeps the edit open;
    /// <see cref="Leave"/> (focus loss) ends it, dropping an invalid draft (the field shows the value again).
    /// <see cref="Cancel"/> (Escape) writes the original text back when typing changed the value.</item>
    /// <item>With no edit open, the value's own text is checked: a value out of range (set by code, or loaded) is
    /// <see cref="Invalid"/> too. It is checked when the text changes, so a frame's <see cref="Sync"/> parses nothing.</item>
    /// <item><see cref="Nudge"/> (Up and Down while <see cref="Step"/> is set): the shown number moves by whole steps on the grid
    /// of <see cref="Step"/> from <see cref="Min"/> (from 0 with no minimum), stops at the range's ends, and is written at once
    /// (reason Step) as the formatter's text. A text that is no number takes no step.</item>
    /// <item><see cref="Min"/>, <see cref="Max"/> and <see cref="Step"/> are in the parser's unit, and the formatter writes a text the
    /// parser reads back. By default both are invariant culture.</item>
    /// <item><see cref="WriteAtEnd"/> (opt-in, for a value whose every write is costly): while an edit is open, typing and nudges
    /// change only the draft. <see cref="Submit"/> and <see cref="Leave"/> write a valid draft once (reason Typing), an invalid one
    /// nothing, and <see cref="Cancel"/> has nothing to write back.</item>
    /// </list>
    /// </summary>
    public sealed class NumberModel : IPartProps, IAgentControl, IAgentField
    {
        string IAgentField.RefusalOf(string text) => ControlActions.NumberRefusal(this, text);

        // ---- the agent bridge: a number field; set text (one edit, refused with why), nudge [+n|-n] when it has a step (n times, each
        // a commit; it stops at the range's end); its bounds as the range ----

        readonly AgentControl.RangeText agentRange = new AgentControl.RangeText();

        string IAgentControl.Kind(CommitTarget target) => "number";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "number";
            into.Label = Label;
            into.Value = Shown;
            into.Invalid = Invalid;
            into.Range = agentRange.Of(Min, Max, format);
            into.Actions = Step > 0 ? AgentControl.StepperActions : AgentControl.SetActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action == "set")
            {
                string a = args[0] ?? "";
                refusal = SetText(a, source) ? null : ControlActions.NumberRefusal(this, a);
                return true;
            }
            if (!AgentControl.IsNudge(action)) return false;
            if (Step <= 0)
            {
                refusal = "the field has no step";
                return true;
            }
            int n = action == "decrement" ? -1 : 1;
            foreach (string a in args)
                if (!AgentControl.NudgeWord(action, a, ref n))
                {
                    refusal = "nudge takes a count (+3, -1)";
                    return true;
                }
            refusal = AgentControl.NudgeCount(n);
            if (refusal != null) return true;
            for (int i = 0; i < Math.Abs(n); i++)
                if (!Nudge(Math.Sign(n), source))
                {
                    if (i == 0) refusal = "refused";
                    return true;
                }
            return true;
        }

        readonly Action beginSession, endSession;
        readonly Func<double, string> format;

        // the text last checked with no edit open, and what it gave
        string checkedText;
        NumberProblem checkedProblem;

        /// <summary>
        /// A number field on the text read by <paramref name="text"/> and written by <paramref name="write"/> (KodeKit's commit
        /// target), read by <paramref name="parse"/> and written by a nudge as <paramref name="format"/>'s text (both invariant culture
        /// when null). <paramref name="enabled"/>: editable while it holds (always when null). <paramref name="beginSession"/> and
        /// <paramref name="endSession"/> open and close the host's group around an edit.
        /// </summary>
        public NumberModel(Func<string> text, Action<string, ChangeSource> write, NumberParser parse = null, Func<double, string> format = null,
            Func<bool> enabled = null, Action beginSession = null, Action endSession = null)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (write == null) throw new ArgumentNullException(nameof(write));
            Store = new ValueModel<string>(() => text() ?? "", write, enabled);
            Parser = parse ?? ParseInvariant;
            this.format = format ?? FormatInvariant;
            this.beginSession = beginSession;
            this.endSession = endSession;
            Touch();
        }

        /// <summary>What the value is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The smallest number taken (negative infinity: none).</summary>
        public double Min { get; set; } = double.NegativeInfinity;

        /// <summary>The largest number taken (positive infinity: none).</summary>
        public double Max { get; set; } = double.PositiveInfinity;

        /// <summary>A nudge's step and the grid it keeps to (0: no nudge).</summary>
        public double Step { get; set; }

        /// <summary>Write only when the edit ends, not as typed (see the class).</summary>
        public bool WriteAtEnd { get; set; }

        /// <summary>Reads a text's number.</summary>
        public NumberParser Parser { get; }

        /// <summary>The value's text, its source and its refusals (<see cref="ValueModel{T}.Allow"/> refuses a write).</summary>
        public ValueModel<string> Store { get; }

        /// <summary>The value's text now.</summary>
        public string Value => Store.Value;

        /// <summary>What the field shows: the draft while editing, else the value's text.</summary>
        public string Shown => Editing ? Draft : Value;

        /// <summary>Whether an edit is open.</summary>
        public bool Editing { get; private set; }

        /// <summary>The text being typed (null while no edit is open).</summary>
        public string Draft { get; private set; }

        /// <summary>The value's text the edit started from: what Escape returns to.</summary>
        public string Original { get; private set; }

        /// <summary>What is wrong with the shown text (<see cref="NumberProblem.None"/>: nothing).</summary>
        public NumberProblem Problem { get; private set; }

        /// <summary>Whether the shown text is a number in the range.</summary>
        public bool Valid => Problem == NumberProblem.None;

        /// <summary>Whether the shown text is no number, or one out of the range.</summary>
        public bool Invalid => Problem != NumberProblem.None;

        /// <summary>Whether the value can be edited now.</summary>
        public bool Enabled => Store.Enabled;

        /// <summary>Whether the value is read-only now: shown, not editable.</summary>
        public bool ReadOnly => Store.ReadOnly;

        /// <summary>The source of the last write.</summary>
        public ChangeSource LastSource => Store.LastSource;

        /// <summary>The reason of the last write: Typing, Step, or Escape for the original written back.</summary>
        public ChangeReason LastReason => Store.LastReason;

        /// <summary>How the last edit ended.</summary>
        public TextEditEnd LastEnd { get; private set; }

        /// <summary>The value's text changed (by a write, or seen by a sync).</summary>
        public event Action<ValueChange<string>> ValueChanged
        {
            add => Store.ValueChanged += value;
            remove => Store.ValueChanged -= value;
        }

        bool Locked => !Enabled || ReadOnly;

        /// <summary>Parses with the invariant culture (a number, "-", ".", "e" as C# reads them).</summary>
        public static bool ParseInvariant(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value);

        /// <summary>The invariant culture's round-trip text.</summary>
        public static string FormatInvariant(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>
        /// <paramref name="value"/> (in the parser's unit, as <see cref="Min"/> and <see cref="Max"/>) as the field writes it: a bound
        /// in an agent's range or refusal reads in the unit typed.
        /// </summary>
        public string TextOf(double value) => format(value);

        /// <summary>What is wrong with <paramref name="text"/>, and its number (NaN when it is none).</summary>
        public NumberProblem Check(string text, out double value)
        {
            if (!Parser(text ?? "", out value) || double.IsNaN(value))
            {
                value = double.NaN;
                return NumberProblem.NotANumber;
            }
            if (value < Min) return NumberProblem.BelowMin;
            if (value > Max) return NumberProblem.AboveMax;
            return NumberProblem.None;
        }

        /// <summary>The number in the range: below <see cref="Min"/> is Min, above <see cref="Max"/> is Max (NaN stays NaN).</summary>
        public double Clamp(double v) => v < Min ? Min : v > Max ? Max : v;

        /// <summary>The grid point nearest <paramref name="v"/>: whole <see cref="Step"/>s from Min (from 0 with no minimum).</summary>
        public double Snap(double v)
        {
            if (Step <= 0 || double.IsNaN(v) || double.IsInfinity(v)) return v;
            double origin = double.IsInfinity(Min) ? 0 : Min;
            return origin + Math.Round((v - origin) / Step) * Step;
        }

        /// <summary>Opens an edit on the value's text. False when one is open already (it is kept) or the value is disabled or read-only.</summary>
        public bool Begin()
        {
            if (Editing || Locked) return false;
            Editing = true;
            Original = Draft = Value;
            Problem = Check(Draft, out _);
            beginSession?.Invoke();
            Touch();
            return true;
        }

        /// <summary>
        /// Text typed with <paramref name="source"/>: written at once when it is a number in the range (also with no edit open), else
        /// held in the open edit's draft. With <see cref="WriteAtEnd"/>, an open edit holds every text. False when nothing was written.
        /// </summary>
        public bool Type(string s, ChangeSource source)
        {
            s = s ?? "";
            NumberProblem p = Check(s, out _);
            if (WriteAtEnd && Editing)
            {
                Draft = s;
                Problem = p;
                Touch();
                return false;
            }
            // the value's own text (a refused edit's text put back) writes nothing
            bool written = p == NumberProblem.None && !Locked && s != Value && Store.Set(s, source, ChangeReason.Typing);
            if (Editing)
            {
                if (written)
                {
                    Draft = Value;
                    Problem = Check(Draft, out _);
                }
                else
                {
                    Draft = s;
                    Problem = p;
                }
            }
            Touch();
            return written;
        }

        /// <summary>A whole text set by a host (an agent): one edit, typed and submitted. False, the edit cancelled, when it is refused.</summary>
        public bool SetText(string s, ChangeSource source)
        {
            if (!Editing && !Begin()) return false;
            Type(s, source);
            TextEditEnd end = Submit(source);
            if (!Editing) return end == TextEditEnd.Committed || end == TextEditEnd.Unchanged;
            Cancel(source);
            return false;
        }

        /// <summary>
        /// <paramref name="steps"/> whole steps from the shown number on the grid, stopped at the range's ends, written at once (reason
        /// Step). False with no <see cref="Step"/>, a text that is no number, at the end it moves to, or a write refused.
        /// </summary>
        public bool Nudge(int steps, ChangeSource source)
        {
            if (steps == 0 || Step <= 0 || Locked) return false;
            if (Check(Shown, out double now) == NumberProblem.NotANumber) return false;
            // a number out of the range steps from the end it passed
            double next = Clamp(Snap(Clamp(now) + steps * Step));
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (next == now) return false;
            if (WriteAtEnd && Editing)
            {
                Draft = format(next);
                Problem = Check(Draft, out _);
                Touch();
                return true;
            }
            if (!Store.Set(format(next), source, ChangeReason.Step)) return false;
            if (Editing) Draft = Value;
            Problem = Check(Shown, out _);
            Touch();
            return true;
        }

        /// <summary>Enter: ends the edit. An invalid draft is <see cref="TextEditEnd.Refused"/> and the edit stays open.</summary>
        public TextEditEnd Submit(ChangeSource source)
        {
            if (!Editing) return TextEditEnd.None;
            if (Invalid && Draft != Original || !WriteDraft(source))
            {
                LastEnd = TextEditEnd.Refused;
                return TextEditEnd.Refused;
            }
            return End(Value != Original ? TextEditEnd.Committed : TextEditEnd.Unchanged);
        }

        /// <summary>Focus loss: ends the edit in every case; an invalid draft is dropped (<see cref="TextEditEnd.Refused"/>).</summary>
        public TextEditEnd Leave(ChangeSource source)
        {
            if (!Editing) return TextEditEnd.None;
            if (Invalid && Draft != Value || !WriteDraft(source)) return End(TextEditEnd.Refused);
            return End(Value != Original ? TextEditEnd.Committed : TextEditEnd.Unchanged);
        }

        // WriteAtEnd: the valid draft written as the edit ends (false when the value refuses it); a draft that is the value's text,
        // or an invalid one Submit lets through (the original, untouched), writes nothing
        bool WriteDraft(ChangeSource source)
        {
            if (!WriteAtEnd || Invalid || Draft == Value || Locked) return true;
            if (!Store.Set(Draft, source, ChangeReason.Typing)) return false;
            Draft = Value;
            return true;
        }

        /// <summary>Escape: ends the edit with the value as it began (the original text written back when typing changed it).</summary>
        public TextEditEnd Cancel(ChangeSource source)
        {
            if (!Editing) return TextEditEnd.None;
            if (Value != Original) Store.Set(Original, source, ChangeReason.Escape);
            return End(TextEditEnd.Cancelled);
        }

        /// <summary>Ends the edit without writing anything (the field hidden before it had the keyboard).</summary>
        public TextEditEnd Drop() => Editing ? End(TextEditEnd.Cancelled) : TextEditEnd.None;

        TextEditEnd End(TextEditEnd how)
        {
            Editing = false;
            Draft = null;
            LastEnd = how;
            checkedText = null;
            Problem = AtRest();
            endSession?.Invoke();
            Touch();
            return how;
        }

        // the value's own text checked, once per text
        NumberProblem AtRest()
        {
            string v = Value;
            if ((object)v != checkedText && v != checkedText)
            {
                checkedText = v;
                checkedProblem = Check(v, out _);
            }
            return checkedProblem;
        }

        /// <summary>
        /// Once a frame: reads the value; an edit open on a value that turned read-only ends (<see cref="TextEditEnd.Disabled"/>); with
        /// no edit open the value's text is checked when it changed. True when something the field shows changed.
        /// </summary>
        public bool Sync()
        {
            bool changed = Store.Sync();
            if (Editing && Locked)
            {
                End(TextEditEnd.Disabled);
                return true;
            }
            if (!Editing)
            {
                NumberProblem p = AtRest();
                if (p != Problem)
                {
                    Problem = p;
                    changed = true;
                }
            }
            Touch();
            return changed;
        }

        /// <summary>
        /// A key while the field has the keyboard: Enter ends the edit, Escape cancels it, Up and Down nudge (with a <see cref="Step"/>).
        /// True when handled.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            switch (key)
            {
                case PartKey.Enter:
                    return Editing && Submit(source) != TextEditEnd.None;
                case PartKey.Escape:
                    return Editing && Cancel(source) != TextEditEnd.None;
                case PartKey.Up:
                case PartKey.Down:
                    // handled with a step, also when the nudge is refused at an end
                    if (Step <= 0 || !Enabled) return false;
                    Nudge(key == PartKey.Up ? 1 : -1, source);
                    return true;
                default:
                    return false;
            }
        }

        // ---- part props: one part, the field ----

        static readonly PartKey[] FieldKeys = { PartKey.Enter, PartKey.Escape, PartKey.Up, PartKey.Down };
        static readonly PartSlot[] Slots = { new PartSlot("field", PartRole.TextBox, false, true, FieldKeys, style: StyleParts.Field) };
        readonly PartsClock clock = new PartsClock();

        void Touch() =>
            clock.Touch(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(Editing ? 1 : 0, (int)Problem), Enabled ? 1 : 0), ReadOnly ? 1 : 0));

        /// <summary>The text box: Focus while edited, Invalid while its text is refused, Disabled and ReadOnly as its value.</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => Slots.Length;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == 0 ? 1 : 0;

        public PartFlags Flags(int slot, int item) =>
            PartProps.If(Editing, PartFlags.Focus) | PartProps.If(Invalid, PartFlags.Invalid) | PartProps.If(!Enabled, PartFlags.Disabled) |
            PartProps.If(ReadOnly, PartFlags.ReadOnly);

        public string LabelOf(int slot, int item) => Label;

        /// <summary>A field has no click of its own: the view gives it the keyboard.</summary>
        public bool Press(int slot, int item, ChangeSource source) => false;

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => slot == 0 && Key(key, source);
    }
}
