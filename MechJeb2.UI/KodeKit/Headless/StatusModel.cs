#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>The state a status shows, as a colour: Normal is the plain one (same order as KodeKit's <c>KodeWindow.Tone</c>).</summary>
    public enum StatusTone { Normal, Good, Warn, Bad, Dim, Caution }

    /// <summary>
    /// A state shown by a colour, without Unity: the tone a host polls every frame and the rule for when the colour is drawn again.
    /// KodeKit's <c>StatusBar</c> (a strip with a coloured edge and tint) and <c>ToneText</c> (a text, a toggle's label) draw it. Like
    /// <see cref="GaugeModel"/> it only reads: nothing it shows feeds back into what it measures.
    /// <list type="bullet">
    /// <item>The tone is read through a delegate: once when the model is made (what the view draws first) and at each
    /// <see cref="Sync(StatusTone)"/>.</item>
    /// <item><see cref="Sync(StatusTone)"/> compares the tone read with <see cref="Tone"/>; when it differs it keeps the new one and raises
    /// <see cref="Changed"/> (the view draws again), and returns true. When it is the same it does nothing else: no event, no new
    /// <see cref="PartsVersion"/>, no allocation. It is the window's per-frame path.</item>
    /// <item>Its <see cref="Label"/> is the label function's text when it gives one (the text a <c>ToneText</c> colours, the first text
    /// of a status bar's rows), else the label set, else null. The function is called only when the label is read (a description,
    /// never <see cref="Sync(StatusTone)"/>).</item>
    /// <item>Its parts (<see cref="IPartProps"/>): one status, labelled with <see cref="Label"/>, Invalid while the tone is
    /// <see cref="StatusTone.Bad"/>. The other tones are read from <see cref="Tone"/>. It takes no focus and handles no key.</item>
    /// <item><see cref="PartsVersion"/> moves, and <see cref="PartsChanged"/> fires, when <see cref="Sync(StatusTone)"/> sees the tone change.</item>
    /// </list>
    /// </summary>
    public sealed class StatusModel : IPartProps
    {
        static readonly PartSlot[] Slots = { new PartSlot("status", PartRole.Status) };

        readonly Func<StatusTone> read;
        readonly Func<string> text;
        readonly PartsClock clock = new PartsClock();
        string label;

        /// <summary>A status whose tone is what <paramref name="tone"/> returns now.</summary>
        /// <param name="tone">The tone now.</param>
        /// <param name="text">What the status is called as shown now (null, or a null or empty text: the label set on <see cref="Label"/>).</param>
        public StatusModel(Func<StatusTone> tone, Func<string> text = null)
        {
            read = tone ?? throw new ArgumentNullException(nameof(tone));
            this.text = text;
            Tone = read();
            clock.Touch((int)Tone);
        }

        /// <summary>
        /// What the status is called, for <see cref="IDescribeParts"/>: the label function's text when it gives one, else the label set
        /// here, else null. Setting it sets that second label.
        /// </summary>
        public string Label
        {
            get
            {
                string shown = text?.Invoke();
                return string.IsNullOrEmpty(shown) ? label : shown;
            }
            set => label = value;
        }

        /// <summary>The tone drawn now (the last one <see cref="Sync(StatusTone)"/> read).</summary>
        public StatusTone Tone { get; private set; }

        /// <summary>The tone changed (the new tone): the view draws it. Raised by <see cref="Sync(StatusTone)"/> only.</summary>
        public event Action<StatusTone> Changed;

        /// <summary>A status that starts in <paramref name="tone"/> and is told its tone with <see cref="Sync(StatusTone)"/> (no tone delegate).</summary>
        /// <param name="tone">The tone it starts in.</param>
        /// <param name="text">What the status is called as shown now (null, or a null or empty text: the label set on <see cref="Label"/>).</param>
        public StatusModel(StatusTone tone, Func<string> text = null)
        {
            this.text = text;
            Tone = tone;
            clock.Touch((int)tone);
        }

        /// <summary>
        /// Reads the tone through the delegate the model was made with (false, doing nothing, for a model made with a tone) and
        /// applies it as <see cref="Sync(StatusTone)"/> does.
        /// </summary>
        public bool Sync() => read != null && Sync(read());

        /// <summary>
        /// Takes the tone the host reads now. True, after raising <see cref="Changed"/>, when it differs from <see cref="Tone"/>; false,
        /// doing nothing else, when it is the same. Allocates nothing.
        /// </summary>
        public bool Sync(StatusTone t)
        {
            if (t == Tone) return false;
            Tone = t;
            clock.Touch((int)t);
            Changed?.Invoke(t);
            return true;
        }

        /// <summary>The status (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: one status ----

        /// <summary>Moves when <see cref="Sync(StatusTone)"/> sees the tone change.</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>One: the status.</summary>
        public int SlotCount => Slots.Length;

        /// <summary>Slot 0 is the status.</summary>
        public PartSlot Slot(int slot) => Slots[slot];

        /// <summary>The status is always there.</summary>
        public int ItemCount(int slot) => 1;

        /// <summary>Invalid while the tone is <see cref="StatusTone.Bad"/>.</summary>
        public PartFlags Flags(int slot, int item) => PartProps.If(Tone == StatusTone.Bad, PartFlags.Invalid);

        /// <summary>The status's <see cref="Label"/>.</summary>
        public string LabelOf(int slot, int item) => Label;

        /// <summary>A status has nothing to press: false.</summary>
        public bool Press(int slot, int item, ChangeSource source) => false;

        /// <summary>A status has no hover behaviour: false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A status takes no key: false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
