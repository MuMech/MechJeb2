#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>A low and a high value: what a <see cref="RangeSliderModel"/> reads and writes. Compared by its two values; nothing allocates.</summary>
    public readonly struct FloatRange : IEquatable<FloatRange>
    {
        public FloatRange(float low, float high)
        {
            Low = low;
            High = high;
        }

        public float Low { get; }
        public float High { get; }

        /// <summary>The distance from <see cref="Low"/> to <see cref="High"/>.</summary>
        public float Width => High - Low;

        public bool Equals(FloatRange o) => Low.Equals(o.Low) && High.Equals(o.High);

        public override bool Equals(object o) => o is FloatRange r && Equals(r);

        public override int GetHashCode() => Low.GetHashCode() * 397 ^ High.GetHashCode();

        public static bool operator ==(FloatRange a, FloatRange b) => a.Equals(b);

        public static bool operator !=(FloatRange a, FloatRange b) => !a.Equals(b);

        public override string ToString() => Low.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".." +
                                             High.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A slider with two thumbs, a low and a high value on one track, without Unity: the behaviour of KodeKit's <c>RangeSlider</c>,
    /// on a <see cref="ValueModel{T}"/> of a <see cref="FloatRange"/>. Thumb 0 is the low one, thumb 1 the high one.
    /// <list type="bullet">
    /// <item>Every value is clamped to <see cref="Min"/>..<see cref="Max"/> and snapped to the <see cref="Step"/> grid from
    /// <see cref="Min"/> (as <see cref="SliderModel"/>), and the thumbs never cross: each stops <see cref="MinGap"/> short of the
    /// other (a gap wider than the range is the range). A thumb that is moved never pushes the other one; one that the gap stops
    /// lands on the step grid, rounded inward (the low thumb down, the high one up), so the gap is never less than asked. On a log
    /// <see cref="Scale"/>, <see cref="Step"/>, <see cref="MinGap"/> and the key amounts are fractions of the track, so a step or a
    /// gap above 1 is refused: the constructor throws.</item>
    /// <item><see cref="SetThumb"/> moves one thumb, <see cref="Set"/> both; each is one setter call with its source. A value that
    /// is not a number is refused.</item>
    /// <item>A press on the track moves the thumb <see cref="PickThumb"/> names: the nearer one by position on the track. When both are
    /// as near, which is when the thumbs are equal or the press is midway between them: with equal thumbs the low one if the press is
    /// left of them, else the high one, except at the ends, where the thumb that has room to move wins (equal at <see cref="Max"/>:
    /// the low one; at <see cref="Min"/>: the high one); midway, the low one.</item>
    /// <item>A drag is one gesture: <see cref="BeginDrag"/> (the press on a thumb, or on the track with the thumb it picked) opens the
    /// host's group, each move is a <see cref="SetThumb"/> with reason Drag, <see cref="EndDrag"/> closes it, so one drag is one commit.
    /// <see cref="DraggedThumb"/> is the thumb it holds. Extra begins and ends do nothing; a begin while disabled or read-only is
    /// refused, so no group opens.</item>
    /// <item><see cref="ActiveThumb"/> is the thumb last dragged, keyed or moved (-1 before any): the one the keys act on.
    /// <see cref="Key"/> (model only: like <see cref="SliderModel"/>'s, for a host that routes keys through a scope) moves the active
    /// thumb by a step on the arrows (Left/Right, or Up/Down when <see cref="Vertical"/>, reason Step), by <see cref="LargeStep"/> on
    /// PageUp/PageDown, to its lowest or highest place on Home/End (reason ListNavigation), and Tab hands the keys to the other
    /// thumb. Each key is one commit with the Keyboard source.</item>
    /// <item>Read-only or disabled, it refuses every set, drag and key.</item>
    /// </list>
    /// </summary>
    public sealed class RangeSliderModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a range, its value "low..high" (as set takes it back), its bounds as the range; set low..high (or
        // "low,high", or two arguments) ----

        readonly AgentControl.RangeText agentRange = new AgentControl.RangeText();

        string IAgentControl.Kind(CommitTarget target) => "range";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "range";
            into.Label = Label;
            into.Value = Shown.Low.ToString("G4", System.Globalization.CultureInfo.InvariantCulture) + ".." +
                         Shown.High.ToString("G4", System.Globalization.CultureInfo.InvariantCulture);
            into.Range = agentRange.Of(Min, Max, null);
            into.Actions = AgentControl.SetActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action != "set") return false;
            const System.Globalization.NumberStyles Float = System.Globalization.NumberStyles.Float;
            System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
            string both = string.Join(",", args);
            string[] ends = both.Contains("..") ? both.Split(new[] { ".." }, StringSplitOptions.None) : both.Split(',');
            if (ends.Length != 2 || !float.TryParse(ends[0].Trim(), Float, invariant, out float low) || !float.TryParse(ends[1].Trim(), Float, invariant, out float high))
                refusal = "set takes low..high (two numbers)";
            else refusal = AgentControl.Refused(Set(new FloatRange(low, high), source) || Shown == Constrain(new FloatRange(low, high)));
            return true;
        }

        readonly Action beginGroup, endGroup;

        /// <summary>
        /// A range slider from <paramref name="min"/> to <paramref name="max"/> (swapped when given the wrong way round) on
        /// <paramref name="get"/> and <paramref name="set"/>, snapped to <paramref name="step"/> when above 0, its thumbs at least
        /// <paramref name="minGap"/> apart. <paramref name="beginGroup"/> and <paramref name="endGroup"/> make a drag one commit.
        /// </summary>
        public RangeSliderModel(Func<FloatRange> get, Action<FloatRange, ChangeSource> set, float min, float max, float step = 0, float minGap = 0,
            Action beginGroup = null, Action endGroup = null, Func<bool> enabled = null, ScaleKind scale = ScaleKind.Linear)
        {
            if (float.IsNaN(min) || float.IsNaN(max)) throw new ArgumentOutOfRangeException(nameof(min));
            Min = Math.Min(min, max);
            Max = Math.Max(min, max);
            Scale = new ValueScale(scale, Min, Max);
            Step = step > 0 && !float.IsInfinity(step) ? step : 0;
            if (scale == ScaleKind.Log && (step > 1 || minGap > 1)) throw new ArgumentOutOfRangeException(step > 1 ? nameof(step) : nameof(minGap), "on a log scale step and minGap are fractions of the track, at most 1");
            float span = scale == ScaleKind.Log ? 1 : Max - Min;
            MinGap = minGap > 0 && !float.IsNaN(minGap) ? Math.Min(minGap, span) : 0;
            this.beginGroup = beginGroup;
            this.endGroup = endGroup;
            Value = new ValueModel<FloatRange>(get, set, enabled);
            Touch();
        }

        /// <summary>The two values, their source and their refusals.</summary>
        public ValueModel<FloatRange> Value { get; }

        public float Min { get; }
        public float Max { get; }

        /// <summary>The step grid (0: none); on a log scale a fraction of the track.</summary>
        public float Step { get; }

        /// <summary>The least distance between the thumbs (never more than the range); on a log scale a fraction of the track.</summary>
        public float MinGap { get; }

        /// <summary>How the values lie along the track.</summary>
        public ValueScale Scale { get; }

        float largeStep;

        /// <summary>What PageUp/PageDown move by, as <see cref="SliderModel.LargeStep"/> (0: ten keys' worth).</summary>
        public float LargeStep
        {
            get => largeStep;
            set => largeStep = value > 0 && !float.IsInfinity(value) ? value : 0;
        }

        /// <summary>A vertical slider: its keys are Up and Down only, Up raising the active thumb.</summary>
        public bool Vertical { get; set; }

        /// <summary>What the slider is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label
        {
            get => label;
            set
            {
                label = value;
                bool named = !string.IsNullOrEmpty(value);
                lowLabel = named ? "minimum " + value : null;
                highLabel = named ? "maximum " + value : null;
            }
        }

        // the thumbs' labels, made when the label is set: a part's label is a string the model holds
        string label, lowLabel, highLabel;

        /// <summary>The two values drawn, as last read.</summary>
        public FloatRange Shown => Value.Shown;

        /// <summary>Whether a drag is open.</summary>
        public bool Dragging { get; private set; }

        /// <summary>The thumb the open drag holds (0 or 1), -1 while none is open.</summary>
        public int DraggedThumb { get; private set; } = -1;

        /// <summary>The thumb last dragged, keyed or moved, which the keys act on (0 low, 1 high), -1 before any.</summary>
        public int ActiveThumb { get; private set; } = -1;

        /// <summary>Whether the value can be changed now (<see cref="ValueModel{T}.Enabled"/>).</summary>
        public bool Enabled => Value.Enabled;

        /// <summary>Whether the value is read-only now (<see cref="ValueModel{T}.ReadOnly"/>).</summary>
        public bool ReadOnly => Value.ReadOnly;

        /// <summary>The source of the last set that reached the setter.</summary>
        public ChangeSource LastSource => Value.LastSource;

        /// <summary>
        /// The reason of the last set that reached the setter: Drag for a move while dragging, ItemPress for one outside a drag (a
        /// track click, an agent's set), Step for an arrow or a page key, ListNavigation for Home and End.
        /// </summary>
        public ChangeReason LastReason => Value.LastReason;

        /// <summary>The drawn values changed (<see cref="ValueModel{T}.ValueChanged"/>), once per move of a drag.</summary>
        public event Action<ValueChange<FloatRange>> ValueChanged
        {
            add => Value.ValueChanged += value;
            remove => Value.ValueChanged -= value;
        }

        // the nearest places a thumb may have to the other one
        float LowestHigh(float low) => Clamp(Scale.Move(low, MinGap));

        float HighestLow(float high) => Clamp(Scale.Move(high, -MinGap));

        float Clamp(float v) => v < Min ? Min : v > Max ? Max : v;

        // a limit the gap sets, put on the step grid on the side that keeps the gap: up for the high thumb's, down for the low one's
        // (the ends are places of their own, grid or not)
        float Inward(float limit, bool up)
        {
            if (Step <= 0) return limit;
            bool log = Scale.IsLog;
            double at = log ? Scale.ToUnit(limit) : (limit - (double)Min);
            // a hair of allowance, so a limit that is a grid point to within rounding stays on it
            double n = at / Step;
            n = up ? Math.Ceiling(n - 1e-6) : Math.Floor(n + 1e-6);
            float v = log ? Scale.FromUnit((float)(n * Step)) : (float)(Min + n * Step);
            return Clamp(v);
        }

        /// <summary>The value <paramref name="v"/> becomes as one thumb's: clamped to the range and snapped to the step grid.</summary>
        public float Constrain(float v) => Scale.Snap(v, Step);

        /// <summary>
        /// <paramref name="r"/> as the slider would hold it: both values constrained, put in order, and at least <see cref="MinGap"/>
        /// apart (the high value moves up, then the low one down, when there is not room).
        /// </summary>
        public FloatRange Constrain(FloatRange r)
        {
            float lo = Constrain(Math.Min(r.Low, r.High)), hi = Constrain(Math.Max(r.Low, r.High));
            float least = LowestHigh(lo);
            if (hi < least) hi = Inward(least, true);
            float most = HighestLow(hi);
            if (lo > most) lo = Inward(most, false);
            return new FloatRange(lo, hi);
        }

        /// <summary>Moves both thumbs to <paramref name="r"/>, constrained (an ItemPress, or a Drag while dragging). False when it is not a number or refused.</summary>
        public bool Set(FloatRange r, ChangeSource source)
        {
            if (float.IsNaN(r.Low) || float.IsNaN(r.High)) return false;
            return Value.Set(Constrain(r), source, Dragging ? ChangeReason.Drag : ChangeReason.ItemPress);
        }

        /// <summary>
        /// Moves one thumb (0 low, 1 high) to <paramref name="v"/>, constrained, stopping short of the other: a Drag while dragging,
        /// else an ItemPress. The thumb becomes the active one. False when it is not a number or refused.
        /// </summary>
        public bool SetThumb(int thumb, float v, ChangeSource source) => SetThumb(thumb, v, source, Dragging ? ChangeReason.Drag : ChangeReason.ItemPress);

        bool SetThumb(int thumb, float v, ChangeSource source, ChangeReason reason)
        {
            if ((thumb != 0 && thumb != 1) || float.IsNaN(v)) return false;
            FloatRange at = Value.Value;
            v = Constrain(v);
            if (thumb == 0)
            {
                float most = HighestLow(at.High);
                if (v > most) v = Inward(most, false);
            }
            else
            {
                float least = LowestHigh(at.Low);
                if (v < least) v = Inward(least, true);
            }
            v = Clamp(v);
            FloatRange next = thumb == 0 ? new FloatRange(v, at.High) : new FloatRange(at.Low, v);
            if (!Value.CanSet(next, source)) return false;
            SetActive(thumb);
            return Value.Set(next, source, reason);
        }

        /// <summary>
        /// The thumb a press at <paramref name="v"/> on the track moves: the nearer one by position on the track, with the ties
        /// said in the summary.
        /// </summary>
        public int PickThumb(float v)
        {
            FloatRange at = Value.Value;
            float u = Scale.ToUnit(v), low = Scale.ToUnit(at.Low), high = Scale.ToUnit(at.High);
            float toLow = Math.Abs(u - low), toHigh = Math.Abs(u - high);
            if (toLow < toHigh) return 0;
            if (toHigh < toLow) return 1;
            if (!low.Equals(high)) return 0;
            // equal thumbs: the one the press is on the side of; at an end, the one that can still move away from the other
            if (high >= 1) return 0;
            if (low <= 0) return 1;
            return !(u < low) ? 1 : 0;
        }

        /// <summary>A press at <paramref name="v"/> on the track outside a drag: the thumb it picked moves there (an ItemPress). False when refused.</summary>
        public bool PressTrack(float v, ChangeSource source) => SetThumb(PickThumb(v), v, source, ChangeReason.ItemPress);

        /// <summary>A drag begins on <paramref name="thumb"/> (the press): the moves until <see cref="EndDrag"/> are one commit. False when one is open already, there is no such thumb, or the slider is disabled or read-only (nothing is set and no group opens).</summary>
        public bool BeginDrag(int thumb)
        {
            if (Dragging || (thumb != 0 && thumb != 1) || !Enabled || ReadOnly) return false;
            Dragging = true;
            DraggedThumb = thumb;
            ActiveThumb = thumb;
            beginGroup?.Invoke();
            Touch();
            return true;
        }

        /// <summary>The drag ends (the release, the slider hidden). False when none was open.</summary>
        public bool EndDrag()
        {
            if (!Dragging) return false;
            Dragging = false;
            DraggedThumb = -1;
            endGroup?.Invoke();
            Touch();
            return true;
        }

        void SetActive(int thumb)
        {
            if (ActiveThumb == thumb) return;
            ActiveThumb = thumb;
            Touch();
        }

        /// <summary>
        /// A key on the active thumb (thumb 0 while none is active): one step, <see cref="LargeStep"/> on a page key, its lowest or
        /// highest place on Home and End, or Tab to hand the keys to the other thumb. True when handled, also when the thumb was
        /// already as far as it goes; false for another key, and while disabled or read-only.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            if (!Enabled || ReadOnly) return false;
            int thumb = ActiveThumb < 0 ? 0 : ActiveThumb;
            float unit = Scale.KeyAmount(Step), page = Scale.PageAmount(Step, largeStep);
            float at = thumb == 0 ? Value.Value.Low : Value.Value.High;
            const ChangeReason step = ChangeReason.Step, end = ChangeReason.ListNavigation;
            switch (key)
            {
                case PartKey.Tab:
                    SetActive(thumb == 0 ? 1 : 0);
                    return true;
                case PartKey.Left when !Vertical:
                case PartKey.Down: return SetThumb(thumb, Scale.Move(at, -unit), source, step) || true;
                case PartKey.Right when !Vertical:
                case PartKey.Up: return SetThumb(thumb, Scale.Move(at, unit), source, step) || true;
                case PartKey.PageDown: return SetThumb(thumb, Scale.Move(at, -page), source, step) || true;
                case PartKey.PageUp: return SetThumb(thumb, Scale.Move(at, page), source, step) || true;
                case PartKey.Home: return SetThumb(thumb, Min, source, end) || true;
                case PartKey.End: return SetThumb(thumb, Max, source, end) || true;
                default: return false;
            }
        }

        /// <summary>Pulls the values once a frame. True when the drawn values changed.</summary>
        public bool Sync()
        {
            bool changed = Value.Sync();
            Touch();
            return changed;
        }

        /// <summary>The group, its thumbs (Grabbed while dragged, Highlighted while active) and its track.</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the slider (slot 0), its thumbs (slot 1) and its track (slot 2) ----

        /// <summary>The slots of the slider, its thumbs and its track.</summary>
        public const int SliderSlot = 0, ThumbSlot = 1, TrackSlot = 2;

        static readonly PartSlot[] Slots =
        {
            new PartSlot("slider", PartRole.Group, style: StyleParts.RangeSlider), new PartSlot("thumb", PartRole.Slider, true, style: StyleParts.RangeThumb),
            new PartSlot("track", PartRole.Figure)
        };

        readonly PartsClock clock = new PartsClock();

        // what the parts' flags are made of: the dragged and the active thumb (each -1, 0 or 1), enabled, read-only
        void Touch() => clock.Touch((((DraggedThumb + 1) * 3 + ActiveThumb + 1) * 2 + (Value.Enabled ? 1 : 0)) * 2 + (Value.ReadOnly ? 1 : 0));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => Slots.Length;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == ThumbSlot ? 2 : slot == SliderSlot || slot == TrackSlot ? 1 : 0;

        /// <summary>The slider: Disabled and ReadOnly as the value. A thumb: Grabbed while dragged, Highlighted while active.</summary>
        public PartFlags Flags(int slot, int item)
        {
            if (slot == ThumbSlot)
                return PartProps.If(DraggedThumb == item, PartFlags.Grabbed) | PartProps.If(ActiveThumb == item, PartFlags.Highlighted);
            if (slot != SliderSlot) return PartFlags.None;
            return PartProps.If(!Value.Enabled, PartFlags.Disabled) | PartProps.If(Value.ReadOnly, PartFlags.ReadOnly);
        }

        public string LabelOf(int slot, int item) => slot == ThumbSlot ? (item == 0 ? lowLabel : highLabel) : label;

        /// <summary>A range slider has no click of its own: a drag, a track press or a key moves a thumb.</summary>
        public bool Press(int slot, int item, ChangeSource source) => false;

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A key on a thumb makes it the active one first, then is that thumb's key.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source)
        {
            if (slot != ThumbSlot || item < 0 || item > 1 || !Enabled || ReadOnly) return false;
            if (key != PartKey.Tab) SetActive(item);
            return Key(key, source);
        }
    }
}
