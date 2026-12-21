#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>
    /// The modifier keys held, as the stepper's host reports them (either Alt is <see cref="Alt"/>). <see cref="RightCtrl"/> is the
    /// small-step key of <see cref="StepperModel.SmallStep"/>; Left Ctrl is KSP's throttle down and is never reported.
    /// </summary>
    [Flags]
    public enum StepperModifiers { None = 0, LeftShift = 1, RightShift = 2, Alt = 4, RightCtrl = 8 }

    /// <summary>
    /// A value with − and + and a text field, without Unity: the behaviour of KodeKit's <c>Stepper</c>. The model (a MechJeb
    /// Editable) owns the value, its text and its parsing; this decides what a nudge or a key does.
    /// <list type="bullet">
    /// <item>A nudge adds ±step, read when it happens (the step can be a separate choice, the node editor's step bar); ×10
    /// with the big modifier.</item>
    /// <item>On − and +, the big modifier is Right Shift or Alt. Left Shift is not: it is KSP's throttle up, and a pointer over
    /// a window leaves flight keys live, so a ×10 on Left Shift would raise the throttle too.</item>
    /// <item>Up/Down nudge by one step, ×10 with either Shift or Alt: the field has the keyboard then, and its lock keeps the
    /// keys from KSP. PageUp/PageDown nudge by ten whatever is held.</item>
    /// <item>Typed text goes to the model as it is: the model parses it, and <see cref="Valid"/> tells whether it did.</item>
    /// <item><see cref="Allow"/> can refuse a change; each change that reaches the model records its source, and setters that take
    /// a source get the same one (the commit agrees with <see cref="LastSource"/>).</item>
    /// <item>Four extras, each opt-in and off by default, so a stepper that turns none on behaves as it always did.
    /// <see cref="Scrub"/>: a drag on the stepper's label (<see cref="BeginScrub"/>, <see cref="ScrubBy"/>, <see cref="EndScrub"/>)
    /// adds a step for every <see cref="PixelsPerStep"/> dragged, the leftover kept for the next move; the whole scrub is one commit
    /// (the host's group) with reason Drag, and a move that makes no whole step changes nothing. <see cref="WheelSteps"/>:
    /// <see cref="WheelBy"/> adds a step per wheel tick, only while <see cref="FocusedWhen"/> says the field has the keyboard (the
    /// wheel over a window belongs to its scroll area), reason Step. <see cref="SmallStep"/>: a scrub or a wheel with Right Ctrl held
    /// adds a tenth of a step (it wins over the ×10 modifier). <see cref="Percent"/>: <see cref="Text"/> shows the value × 100 with a
    /// "%", typed text is read the same way (a "%" is optional) and given to the model as the fraction; the model's own value and
    /// step stay fractions. While the field's edit is open (<see cref="BeginEdit"/>), <see cref="Text"/> is what the player typed ("49." is
    /// "49.%"), so the field isn't rewritten under the caret; it formats from the value again when the edit ends or the value changes.</item>
    /// <item><see cref="Range"/> (opt-in, null by default): the numbers the value takes, in the model's own unit (its text's, and
    /// <c>add</c>'s deltas). A typed number out of it is not handed over: the open edit shows it, <see cref="Invalid"/> with its
    /// <see cref="Problem"/>, until a good text, a nudge or the edit's end. A nudge, a scrub or a wheel stops at the range's end (the
    /// end itself written as the range's formatter's text) and does nothing there; with a range, a text that is no number takes no
    /// step. A value out of the range at rest (set by code, or loaded) is Invalid too, checked once per text.</item>
    /// </list>
    /// </summary>
    public sealed class StepperModel : IPartProps, IAgentControl, IAgentField
    {
        string IAgentField.RefusalOf(string text) => ControlActions.StepperRefusal(this, text);

        // ---- the agent bridge: a stepper; set text (typed, one edit, refused with why), nudge [+n|-n] [big] (its − or +, n times,
        // each a commit; it stops at the range's end); with a Range, its bounds as the range ----

        // the range's text and its formatter, both of the Range set now (null: none)
        AgentControl.RangeText agentRange;
        Func<double, string> agentFormat;

        string IAgentControl.Kind(CommitTarget target) => "stepper";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "stepper";
            into.Label = Label;
            into.Value = Text;
            into.Invalid = !Valid;
            if (range != null) into.Range = agentRange.Of(range.Min, range.Max, agentFormat);
            into.Actions = AgentControl.StepperActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action == "set")
            {
                string a = args[0] ?? "";
                refusal = Type(a, source) && Valid ? null : ControlActions.StepperRefusal(this, a);
                return true;
            }
            if (!AgentControl.IsNudge(action)) return false;
            int n = action == "decrement" ? -1 : 1;
            bool big = false;
            foreach (string a in args)
            {
                if (a == "big") big = true;
                else if (!AgentControl.NudgeWord(action, a, ref n))
                {
                    refusal = "nudge takes a count (+3, -1) and \"big\"";
                    return true;
                }
            }
            refusal = AgentControl.NudgeCount(n);
            if (refusal != null) return true;
            for (int i = 0; i < Math.Abs(n); i++)
                if (!Nudge(Math.Sign(n), big, source))
                {
                    if (i == 0) refusal = "refused";
                    return true;
                }
            return true;
        }

        readonly Func<string> text;
        readonly Action<string, ChangeSource> setText;
        readonly Action<double, ChangeSource> add;
        readonly Func<double> step;
        readonly Func<bool> valid;
        readonly Action beginGroup, endGroup;

        public StepperModel(Func<string> text, Action<string> setText, Action<double> add, Func<double> step, Func<bool> valid = null)
            : this(text, Plain(setText, nameof(setText)), Plain(add, nameof(add)), step, valid)
        {
        }

        /// <summary>
        /// A stepper whose setters also take the change's source (KodeKit passes its commit target's). <paramref name="beginGroup"/>
        /// and <paramref name="endGroup"/> make a scrub one commit (null: none).
        /// </summary>
        public StepperModel(Func<string> text, Action<string, ChangeSource> setText, Action<double, ChangeSource> add, Func<double> step,
            Func<bool> valid = null, Action beginGroup = null, Action endGroup = null)
        {
            this.text = text ?? throw new ArgumentNullException(nameof(text));
            this.setText = setText ?? throw new ArgumentNullException(nameof(setText));
            this.add = add ?? throw new ArgumentNullException(nameof(add));
            this.step = step ?? throw new ArgumentNullException(nameof(step));
            this.valid = valid;
            this.beginGroup = beginGroup;
            this.endGroup = endGroup;
            Touch();
        }

        static Action<TV, ChangeSource> Plain<TV>(Action<TV> set, string name)
        {
            if (set == null) throw new ArgumentNullException(name);
            return (v, source) => set(v);
        }

        /// <summary>When set, asked before each change with the delta (NaN for typed text) and the source; false refuses it.</summary>
        public Func<double, ChangeSource, bool> Allow;

        /// <summary>When set, the stepper can be used only while it returns true: every verb refuses otherwise.</summary>
        public Func<bool> EnabledWhen;

        /// <summary>Whether the stepper can be used now (<see cref="EnabledWhen"/>; always without it).</summary>
        public bool Enabled => EnabledWhen == null || EnabledWhen();

        /// <summary>The source of the last change that reached the model.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The reason of the last change that reached the model: Step for a nudge (a button or a key), Typing for typed text.</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>
        /// The text changed by one of this stepper's changes (a nudge, typed text): the text before and after, with the change's
        /// source and reason. A change that leaves the text as it was raises nothing; a change made outside the stepper isn't seen
        /// (the stepper doesn't poll its text).
        /// </summary>
        public event Action<ValueChange<string>> ValueChanged;

        /// <summary>What the value is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label
        {
            get => label;
            set
            {
                label = value;
                bool named = !string.IsNullOrEmpty(value);
                decLabel = named ? "decrease " + value : null;
                incLabel = named ? "increase " + value : null;
                scrubLabel = named ? "scrub " + value : null;
            }
        }

        // the buttons' labels, made when the label is set: a part's label is a string the model holds
        string label, decLabel, incLabel, scrubLabel;

        /// <summary>The text the field shows: the model's, or with <see cref="Percent"/> its value × 100 and a "%".</summary>
        public string Text => refused != null && Editing ? Percent ? EditShown(refused) : refused : Percent ? PercentText() : text();

        /// <summary>
        /// Opt-in, null by default: the numbers the value takes (<see cref="NumberRange.Min"/> to <see cref="NumberRange.Max"/>, read by
        /// its parser), in the model's unit. Its step and write-at-end settings aren't used: the stepper's step is its own.
        /// </summary>
        public NumberRange Range
        {
            get => range;
            set
            {
                range = value;
                agentRange = value == null ? null : new AgentControl.RangeText();
                agentFormat = value == null ? (Func<double, string>)null : value.TextOf;
                refused = checkedText = null;
                Touch();
            }
        }

        NumberRange range;

        // a typed text the range refused, held while the edit is open, and why
        string refused;
        NumberProblem refusedProblem;

        // the model's text last checked against the range, and what it gave
        string checkedText;
        NumberProblem checkedProblem;

        /// <summary>
        /// Why the field is out of its <see cref="Range"/>: the refused text the open edit holds, else the value's own text (None with no
        /// range).
        /// </summary>
        public NumberProblem Problem => refused != null ? refusedProblem : AtRest();

        NumberProblem AtRest()
        {
            if (range == null) return NumberProblem.None;
            string v = text();
            if ((object)v != checkedText && v != checkedText)
            {
                checkedText = v;
                checkedProblem = range.Check(v, out _);
            }
            return checkedProblem;
        }

        /// <summary>What <see cref="Range"/> says of <paramref name="input"/> typed into the field (read as a percentage with <see cref="Percent"/>).</summary>
        public NumberProblem Check(string input) =>
            range == null ? NumberProblem.None : range.Check(Percent ? FromPercent(input ?? "") : input ?? "", out _);

        /// <summary>
        /// Whether the field's edit is open (<see cref="BeginEdit"/> to <see cref="EndEdit"/>). With <see cref="Percent"/>, the text the
        /// player typed is what <see cref="Text"/> shows while it is open (with the "%" kept at its end), as long as the value is the
        /// one that text gave: a value changed from outside, or by a nudge, is shown formatted from the value.
        /// </summary>
        public bool Editing { get; private set; }

        /// <summary>The field's edit opens (the host's focus on the field).</summary>
        public void BeginEdit() => Editing = true;

        /// <summary>The field's edit is over: <see cref="Text"/> formats from the value again.</summary>
        public void EndEdit()
        {
            Editing = false;
            typed = typedRaw = null;
            if (refused == null) return;
            refused = null;
            Touch();
        }

        // the text typed in the open edit as the field shows it, and the model's text it produced (a different text is a change from outside)
        string typed, typedRaw;

        string PercentText()
        {
            string raw = text();
            if (typed != null)
            {
                if (Editing && string.Equals(raw, typedRaw, StringComparison.Ordinal)) return typed;
                typed = typedRaw = null;
            }
            return ToPercent(raw);
        }

        // the typed text as the open edit shows it: one "%", at the end
        static string EditShown(string s)
        {
            string t = s.Replace("%", "");
            return t.Length == 0 ? t : t + "%";
        }

        /// <summary>The value's text now (<see cref="Text"/>).</summary>
        public string Value => Text;

        /// <summary>
        /// Opt-in, off by default: the field shows the model's value × 100 with a "%" (0.25 as "25%"), and typed text is read as a
        /// percentage (a "%" is optional) and handed to the model as the fraction ("0.25"); text that is not a number is handed over
        /// as typed, for the model to refuse. The model's value, its step and the <c>add</c> deltas stay fractions.
        /// </summary>
        public bool Percent { get; set; }

        // the shown text of the model's last text, kept so reading it every frame builds nothing
        string percentRaw, percentShown;

        string ToPercent(string raw)
        {
            if (raw == null) return null;
            if (percentShown != null && string.Equals(raw, percentRaw, StringComparison.Ordinal)) return percentShown;
            percentRaw = raw;
            percentShown = double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && IsFinite(v)
                ? (v * 100).ToString("0.######", CultureInfo.InvariantCulture) + "%"
                : raw;
            return percentShown;
        }

        static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        // typed percentage text as the fraction the model parses; anything else as typed
        static string FromPercent(string s)
        {
            string t = s.Trim();
            if (t.EndsWith("%", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 1).TrimEnd();
            // MechJebLib's NumberText rule, which the host's parser follows: a lone comma with no point is the decimal point,
            // otherwise commas are thousands separators and dropped ("12,5" is 12.5 percent, not a text the host reads as 12.5 whole)
            int firstComma = t.IndexOf(',');
            if (firstComma >= 0)
                t = t.IndexOf('.') < 0 && t.IndexOf(',', firstComma + 1) < 0 ? t.Replace(',', '.') : t.Replace(",", "");
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && IsFinite(v))
                return (v / 100).ToString("R", CultureInfo.InvariantCulture);
            // not a number as the host reads numbers either: handed over as typed, for it to refuse
            return s;
        }

        /// <summary>Whether the model parsed its text (true when the model can't tell), and it is in the <see cref="Range"/>.</summary>
        public bool Valid => (valid == null || valid()) && Problem == NumberProblem.None;

        /// <summary>Whether the model failed to parse its text: the negation of <see cref="Valid"/>.</summary>
        public bool Invalid => !Valid;

        /// <summary>Whether the modifiers held make a press of − or + a ×10 step: Right Shift or Alt, never Left Shift alone.</summary>
        public static bool BigOnButton(StepperModifiers held) => (held & (StepperModifiers.RightShift | StepperModifiers.Alt)) != 0;

        /// <summary>Whether the modifiers held make Up/Down in the focused field a ×10 step: either Shift or Alt.</summary>
        public static bool BigOnKey(StepperModifiers held) =>
            (held & (StepperModifiers.LeftShift | StepperModifiers.RightShift | StepperModifiers.Alt)) != 0;

        /// <summary>A press of − (<paramref name="sign"/> &lt; 0) or + with the modifiers held. True when the model was changed.</summary>
        public bool PressButton(int sign, StepperModifiers held, ChangeSource source) => Nudge(sign, BigOnButton(held), source);

        /// <summary>The delta a nudge applies now: ±step, ×10 when <paramref name="big"/>.</summary>
        public double Delta(int sign, bool big) => Math.Sign(sign) * step() * (big ? 10 : 1);

        /// <summary>Adds ±step (×10 when <paramref name="big"/>). True when the model was changed.</summary>
        public bool Nudge(int sign, bool big, ChangeSource source)
        {
            if (sign == 0 || !Enabled) return false;
            return Apply(Delta(sign, big), source, ChangeReason.Step);
        }

        // one add of d, when it is a usable amount and the owner allows it; with a range, stopped at its end (the end written as text)
        bool Apply(double d, ChangeSource source, ChangeReason reason)
        {
            if (d == 0 || double.IsNaN(d) || double.IsInfinity(d)) return false;
            string end = null;
            if (range != null)
            {
                if (range.Check(text(), out double now) == NumberProblem.NotANumber) return false;
                // a number out of the range steps from the end it passed
                double next = Clamp(Clamp(now) + d);
                // ReSharper disable once CompareOfFloatsByEqualityOperator
                if (next == now) return false;
                // ReSharper disable once CompareOfFloatsByEqualityOperator
                if (next != now + d) end = range.TextOf(next);
                d = next - now;
            }
            if (Allow != null && !Allow(d, source)) return false;
            Changing(source, reason, out string old);
            refused = null;
            using (CommitPath.Because(reason))
                if (end != null) setText(end, source);
                else add(d, source);
            Changed(old);
            Touch();
            return true;
        }

        double Clamp(double v) => v < range.Min ? range.Min : v > range.Max ? range.Max : v;

        /// <summary>
        /// Text typed into the field: given to the model to parse (with <see cref="Percent"/>, as the fraction). True when the model took
        /// it. A number out of the <see cref="Range"/> is not given: false, and the open edit holds it.
        /// </summary>
        public bool Type(string s, ChangeSource source)
        {
            if (!Enabled) return false;
            if (Allow != null && !Allow(double.NaN, source)) return false;
            s = s ?? "";
            string given = Percent ? FromPercent(s) : s;
            if (range != null)
            {
                NumberProblem p = range.Check(given, out _);
                if (p == NumberProblem.BelowMin || p == NumberProblem.AboveMax)
                {
                    if (Editing)
                    {
                        refused = s;
                        refusedProblem = p;
                    }
                    Touch();
                    return false;
                }
                bool wasHeld = refused != null;
                refused = null;
                // the value's own text (a refused edit's text put back) writes nothing
                if (string.Equals(given, text(), StringComparison.Ordinal))
                {
                    if (wasHeld) Touch();
                    return true;
                }
            }
            Changing(source, ChangeReason.Typing, out string old);
            using (CommitPath.Because(ChangeReason.Typing))
                setText(given, source);
            if (Percent && Editing)
            {
                typed = EditShown(s);
                typedRaw = text();
            }
            Changed(old);
            Touch();
            return true;
        }

        // the text before a change, read only when someone listens
        void Changing(ChangeSource source, ChangeReason reason, out string old)
        {
            LastSource = source;
            LastReason = reason;
            old = ValueChanged != null ? Text : null;
        }

        void Changed(string old)
        {
            Action<ValueChange<string>> h = ValueChanged;
            if (h == null) return;
            string now = Text;
            if (!string.Equals(old, now, StringComparison.Ordinal)) h(new ValueChange<string>(old, now, LastSource, LastReason));
        }

        /// <summary>A key on the field with no modifier held: Up/Down nudge by one step, PageUp/PageDown by ten. True when handled.</summary>
        public bool Key(PartKey key, ChangeSource source) => Key(key, StepperModifiers.None, source);

        /// <summary>
        /// A key on the field with the modifiers held: Up/Down nudge by one step, ×10 with either Shift or Alt
        /// (<see cref="BigOnKey"/>); PageUp/PageDown by ten. Reason Step. True when handled (also when the nudge was refused); false
        /// for another key or while disabled.
        /// </summary>
        public bool Key(PartKey key, StepperModifiers held, ChangeSource source)
        {
            if (!Enabled) return false;
            bool big = BigOnKey(held);
            switch (key)
            {
                case PartKey.Up: return Nudge(1, big, source) || true;
                case PartKey.Down: return Nudge(-1, big, source) || true;
                case PartKey.PageUp: return Nudge(1, true, source) || true;
                case PartKey.PageDown: return Nudge(-1, true, source) || true;
                default: return false;
            }
        }

        // ---- scrub, wheel and small step (opt-in) ----

        /// <summary>The pixels of a scrub that make one step (<see cref="PixelsPerStep"/>'s default).</summary>
        public const float DefaultPixelsPerStep = 8;

        bool scrub;
        float pixelsPerStep = DefaultPixelsPerStep;
        double carry, wheelCarry;

        /// <summary>
        /// Opt-in, off by default: the label can be scrubbed (a drag on it adds steps). Turning it off ends a scrub in progress.
        /// </summary>
        public bool Scrub
        {
            get => scrub;
            set
            {
                if (scrub == value) return;
                scrub = value;
                if (!value) EndScrub();
                Touch();
            }
        }

        /// <summary>The pixels a scrub moves for each step (a positive number; anything else is <see cref="DefaultPixelsPerStep"/>).</summary>
        public float PixelsPerStep
        {
            get => pixelsPerStep;
            set => pixelsPerStep = value > 0 && !float.IsInfinity(value) ? value : DefaultPixelsPerStep;
        }

        /// <summary>Whether a scrub is open.</summary>
        public bool Scrubbing { get; private set; }

        /// <summary>
        /// Opt-in, off by default: <see cref="WheelBy"/> steps the value. Off, the wheel over the stepper belongs to the scroll area it
        /// is in.
        /// </summary>
        public bool WheelSteps { get; set; }

        /// <summary>
        /// Opt-in, off by default: a scrub or a wheel with Right Ctrl held adds a tenth of a step (<see cref="StepperModifiers.RightCtrl"/>:
        /// Left Ctrl is KSP's throttle down).
        /// </summary>
        public bool SmallStep { get; set; }

        /// <summary>
        /// Asked by <see cref="WheelBy"/>: whether the field has the keyboard now (the owner's focus). Null: it never has, so the wheel
        /// does nothing.
        /// </summary>
        public Func<bool> FocusedWhen;

        /// <summary>
        /// A scrub begins (the press on the label): the changes until <see cref="EndScrub"/> are one commit. False when
        /// <see cref="Scrub"/> is off, the stepper is disabled, or one is open already.
        /// </summary>
        public bool BeginScrub()
        {
            if (!scrub || !Enabled || Scrubbing) return false;
            Scrubbing = true;
            carry = 0;
            beginGroup?.Invoke();
            Touch();
            return true;
        }

        /// <summary>
        /// The pointer moved by <paramref name="pixels"/> (right is positive) during the scrub, with the modifiers held: adds a step for
        /// each <see cref="PixelsPerStep"/> reached, ×10 with the big modifier (Right Shift or Alt, as on − and +), a tenth with
        /// <see cref="StepperModifiers.RightCtrl"/> when <see cref="SmallStep"/> is on. The part of a step left over carries to the next
        /// move. Reason Drag. True when the model was changed.
        /// </summary>
        public bool ScrubBy(float pixels, StepperModifiers held, ChangeSource source)
        {
            if (!Scrubbing || !Enabled || float.IsNaN(pixels) || float.IsInfinity(pixels)) return false;
            carry += pixels / (double)pixelsPerStep;
            double whole = carry > 0 ? Math.Floor(carry) : Math.Ceiling(carry);
            if (whole == 0) return false;
            carry -= whole;
            return Apply(Scaled(whole, held), source, ChangeReason.Drag);
        }

        /// <summary>The scrub ends (the release, the stepper hidden). False when none was open.</summary>
        public bool EndScrub()
        {
            if (!Scrubbing) return false;
            Scrubbing = false;
            carry = 0;
            endGroup?.Invoke();
            Touch();
            return true;
        }

        /// <summary>
        /// The wheel turned by <paramref name="ticks"/> (up is positive) over the field: one step per whole tick, ×10 or a tenth with the
        /// modifiers as <see cref="ScrubBy"/>. A part of a tick (a touchpad's) is kept for the next turn, as a scrub keeps its leftover,
        /// so 0.3, 0.3 and 0.4 make one step; the leftover is dropped when the turn changes direction, and while the field has no
        /// keyboard or the stepper is disabled. Only while <see cref="WheelSteps"/> is on and <see cref="FocusedWhen"/> says the
        /// field has the keyboard. Reason Step. True when the model was changed.
        /// </summary>
        public bool WheelBy(double ticks, StepperModifiers held, ChangeSource source)
        {
            if (!WheelSteps || !Enabled || FocusedWhen == null || !FocusedWhen())
            {
                wheelCarry = 0;
                return false;
            }
            if (ticks == 0 || double.IsNaN(ticks) || double.IsInfinity(ticks)) return false;
            if (wheelCarry * ticks < 0) wheelCarry = 0;
            wheelCarry += ticks;
            // a hair of allowance for a sum of fractions that falls just short of a whole tick
            double whole = wheelCarry > 0 ? Math.Floor(wheelCarry + 1e-9) : Math.Ceiling(wheelCarry - 1e-9);
            if (whole == 0) return false;
            wheelCarry -= whole;
            return Apply(Scaled(whole, held), source, ChangeReason.Step);
        }

        /// <summary><see cref="WheelBy(double, StepperModifiers, ChangeSource)"/> with no modifier held.</summary>
        public bool WheelBy(double ticks, ChangeSource source) => WheelBy(ticks, StepperModifiers.None, source);

        // count steps, ×10 with the big modifier of a hovered widget, a tenth with Right Ctrl (which wins)
        double Scaled(double count, StepperModifiers held)
        {
            double d = count * step();
            if (SmallStep && (held & StepperModifiers.RightCtrl) != 0) return d / 10;
            return BigOnButton(held) ? d * 10 : d;
        }

        static readonly PartKey[] FieldKeys = { PartKey.Up, PartKey.Down, PartKey.PageUp, PartKey.PageDown };

        /// <summary>The − button, the field and the + button.</summary>
        /// <summary>The − button, the field and the + button (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        /// <summary>Takes a stamp of what its parts show (valid, enabled) once a frame. True when their flags changed.</summary>
        public bool Sync() => Touch();

        // ---- part props: − (slot 0), the field (slot 1), + (slot 2) ----

        /// <summary>The slots of the − button, the field and the + button.</summary>
        public const int DecSlot = 0, FieldSlot = 1, IncSlot = 2;

        /// <summary>The slot of the scrub area (the label), which has a part only while <see cref="Scrub"/> is on.</summary>
        public const int ScrubSlot = 3;

        static readonly PartSlot[] Slots =
        {
            new PartSlot("dec", PartRole.Button, style: StyleParts.StepperButton),
            new PartSlot("field", PartRole.SpinButton, false, true, FieldKeys, style: StyleParts.StepperField),
            new PartSlot("inc", PartRole.Button, style: StyleParts.StepperButton),
            new PartSlot("scrub", PartRole.Slider)
        };

        readonly PartsClock clock = new PartsClock();

        bool Touch() => clock.Touch(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(Valid ? 1 : 0, Enabled ? 1 : 0), scrub ? 1 : 0), Scrubbing ? 1 : 0));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => Slots.Length;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == ScrubSlot ? (scrub ? 1 : 0) : slot >= 0 && slot < Slots.Length ? 1 : 0;

        /// <summary>Each part Disabled while disabled; the field Invalid while its text is refused; the scrub area Grabbed while scrubbed.</summary>
        public PartFlags Flags(int slot, int item) =>
            PartProps.If(!Enabled, PartFlags.Disabled) | PartProps.If(slot == FieldSlot && !Valid, PartFlags.Invalid) |
            PartProps.If(slot == ScrubSlot && Scrubbing, PartFlags.Grabbed);

        public string LabelOf(int slot, int item) => slot == DecSlot ? decLabel : slot == IncSlot ? incLabel : slot == ScrubSlot ? scrubLabel : Label;

        /// <summary>
        /// A click on − or + nudges the value by one step (<see cref="Nudge"/>); the field has no click (false). For a press with the
        /// modifiers held, see <see cref="PressButton"/>.
        /// </summary>
        public bool Press(int slot, int item, ChangeSource source) =>
            slot == DecSlot ? Nudge(-1, false, source) : slot == IncSlot && Nudge(1, false, source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => slot == FieldSlot && Key(key, source);
    }
}
