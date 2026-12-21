#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>How full one pip of a <see cref="PipsModel"/> is.</summary>
    public enum PipFill { Empty, Half, Full }

    /// <summary>
    /// A small read-only count of N icons, some of them full (a rating, the crew aboard, the stages left), without Unity: ui-sdk's
    /// <c>rating</c> as a read-out. KodeKit's <c>Pips</c> draws it as N icons; the agent bridge reads its sentence.
    /// <list type="bullet">
    /// <item>The count and the value are read through delegates at each <see cref="Sync"/> (the value of a field or a vessel can
    /// move them); a count is never below 0, and a value is brought into 0 to <see cref="Count"/> (not a number: 0).</item>
    /// <item>The value is rounded to the nearest whole pip, to the nearest half when <see cref="Halves"/> is set (a half rounds
    /// up). <see cref="Filled"/> then says each pip: Full below the value, Half where the value ends in a half, Empty above it.</item>
    /// <item>It is read-only: no key, no press, no commit, no <c>Enabled</c>. Its parts are the <c>pips</c> (a <see cref="PartRole.Meter"/>
    /// labelled with its sentence: "3.5 of 5", or "Crew: 3.5 of 5" with a label, both from localized templates) and one <c>pip</c> per
    /// icon (<see cref="PartRole.Figure"/>, repeated, <see cref="Count"/> of them): On while Full or Half, and Mixed while Half. A view
    /// paints its icons from those flags (<c>PartBinder</c>); how much of a half pip is filled stays the view's geometry.</item>
    /// <item><see cref="Sync"/> says whether anything drawn changed (the count or the rounded value); it allocates nothing when
    /// nothing did. The sentence is made when something did (<see cref="PartsVersion"/> moves with it).</item>
    /// </list>
    /// </summary>
    public sealed class PipsModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: pips, the sentence ("3.5 of 5") as the value, 0..count as the range, read-only ----

        string IAgentControl.Kind(CommitTarget target) => "pips";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "pips";
            into.Label = AgentControl.Clean(Label);
            into.Value = AgentControl.Clean(Text);
            into.Range = "0.." + Count;
            into.Actions = AgentControl.NoActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = "pips have no action";
            return true;
        }

        const string DefaultTemplate = "<<1>> of <<2>>";
        const string DefaultLabelledTemplate = "<<3>>: <<1>> of <<2>>";

        /// <summary>The slot of the one part that stands for the whole row.</summary>
        public const int PipsSlot = 0;

        /// <summary>The repeated slot of the icons, one per pip.</summary>
        public const int PipSlot = 1;

        static readonly PartSlot[] Slots = { new PartSlot("pips", PartRole.Meter), new PartSlot("pip", PartRole.Figure, true, style: StyleParts.PipFill) };

        readonly Func<double> value;
        readonly Func<int> count;
        readonly PartsClock clock = new PartsClock();
        string label, sentence, of = DefaultTemplate, labelled = DefaultLabelledTemplate;
        bool halves;

        /// <summary>Pips of <paramref name="count"/> (a function: a count that can change) with <paramref name="value"/> filled.</summary>
        public PipsModel(Func<double> value, Func<int> count, bool halves = false)
        {
            this.value = value ?? throw new ArgumentNullException(nameof(value));
            this.count = count ?? throw new ArgumentNullException(nameof(count));
            this.halves = halves;
            Read();
            sentence = Sentence();
            clock.Touch(0);
        }

        /// <summary>Pips of a fixed <paramref name="count"/>.</summary>
        public PipsModel(Func<double> value, int count, bool halves = false) : this(value, () => count, halves) { }

        /// <summary>How many pips there are (0 or more), as last read.</summary>
        public int Count { get; private set; }

        /// <summary>The value shown, 0 to <see cref="Count"/>, in whole pips or in halves.</summary>
        public double Value { get; private set; }

        /// <summary>Whether a pip can be half full: the value is then rounded to the nearest half, else to the nearest whole.</summary>
        public bool Halves
        {
            get => halves;
            set
            {
                if (value == halves) return;
                halves = value;
                Read();
                Changed();
            }
        }

        /// <summary>What the pips are called, for the part (null: the sentence alone).</summary>
        public string Label
        {
            get => label;
            set
            {
                label = value;
                Changed();
            }
        }

        /// <summary>The sentence's template, KSP's <c>&lt;&lt;1&gt;&gt;</c> for the value and <c>&lt;&lt;2&gt;&gt;</c> for the count ("3.5 of 5").</summary>
        public string OfTemplate
        {
            get => of;
            set
            {
                of = value ?? DefaultTemplate;
                Changed();
            }
        }

        /// <summary>The sentence's template while the pips have a <see cref="Label"/>: <c>&lt;&lt;3&gt;&gt;</c> is the label ("Crew: 3.5 of 5").</summary>
        public string LabelledTemplate
        {
            get => labelled;
            set
            {
                labelled = value ?? DefaultLabelledTemplate;
                Changed();
            }
        }

        /// <summary>How full pip <paramref name="i"/> is (0 to <see cref="Count"/> - 1; Empty outside).</summary>
        public PipFill Filled(int i)
        {
            if (i < 0 || i >= Count) return PipFill.Empty;
            double rest = Value - i;
            return rest >= 1 ? PipFill.Full : rest >= 0.5 ? PipFill.Half : PipFill.Empty;
        }

        /// <summary>Reads the count and the value. True when either changed (the sentence is made then); allocates nothing when nothing did.</summary>
        public bool Sync()
        {
            int c = Count;
            double v = Value;
            Read();
            if (c == Count && v == Value) return false;
            Changed();
            return true;
        }

        void Read()
        {
            int c = count();
            Count = c < 0 ? 0 : c;
            double v = value();
            if (double.IsNaN(v) || v < 0) v = 0;
            if (v > Count) v = Count;
            Value = halves ? Math.Round(v * 2, MidpointRounding.AwayFromZero) / 2 : Math.Round(v, MidpointRounding.AwayFromZero);
        }

        void Changed()
        {
            // the sentence the part's label is: made when something changed, never when it is read
            sentence = Sentence();
            clock.Bump();
        }

        string Sentence()
        {
            string template = string.IsNullOrEmpty(label) ? of : labelled;
            return template.Replace("<<1>>", Value.ToString("0.#", CultureInfo.InvariantCulture)).Replace("<<2>>", Count.ToString(CultureInfo.InvariantCulture))
                .Replace("<<3>>", label ?? "");
        }

        /// <summary>The sentence: "3.5 of 5", or "Crew: 3.5 of 5" with a label.</summary>
        public string Text => sentence;

        /// <summary>The one part (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props ----

        /// <summary>Moves when the count, the value, the label or the template changes.</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Two: the pips, and each pip.</summary>
        public int SlotCount => 2;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == PipSlot ? Count : 1;

        /// <summary>The pips have no flags; a pip is On while Full or Half and Mixed while Half (<see cref="Filled"/>).</summary>
        public PartFlags Flags(int slot, int item)
        {
            if (slot != PipSlot) return PartFlags.None;
            PipFill f = Filled(item);
            return f == PipFill.Empty ? PartFlags.None : f == PipFill.Half ? PartFlags.On | PartFlags.Mixed : PartFlags.On;
        }

        /// <summary>The sentence for the pips; a pip has no text of its own (null).</summary>
        public string LabelOf(int slot, int item) => slot == PipSlot ? null : sentence;

        /// <summary>Read-only: false.</summary>
        public bool Press(int slot, int item, ChangeSource source) => false;

        /// <summary>No hover behaviour: false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>Takes no key: false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
