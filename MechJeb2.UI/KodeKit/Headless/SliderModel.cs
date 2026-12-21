#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// A value along a range, moved by a drag, without Unity: the behaviour of KodeKit's <c>Slider</c>, on a <see cref="ValueModel{T}"/>.
    /// <list type="bullet">
    /// <item><see cref="Set"/> clamps the value to <see cref="Min"/>..<see cref="Max"/> and, with a <see cref="Step"/>, snaps it to the
    /// step grid from <see cref="Min"/>, then calls the setter through the value model: one setter call per move, with its source.
    /// A value that is not a number is refused.</item>
    /// <item>A drag is one gesture: <see cref="BeginDrag"/> (the press) opens the host's group (KodeKit's commit target, which takes in
    /// the move the press itself made), each move is a <see cref="Set"/>, <see cref="EndDrag"/> (the release, or the slider hidden)
    /// closes it, so the whole drag is one commit. Extra begins and ends do nothing. An agent drags the same way.</item>
    /// <item>Keys (<see cref="Key"/>) move by one step (a hundredth of the range without a step), ten with PageUp/PageDown, and jump
    /// with Home/End, each key one commit with the Keyboard source; only for a host that routes them through a keyboard scope:
    /// KodeKit routes none, and its slider takes no arrow keys from uGUI's navigation (arrows are KSP's camera keys).</item>
    /// <item><see cref="Shown"/> is what the handle shows, the value as last read.</item>
    /// <item>All opt-in, the defaults being what is said above: a <see cref="ValueScale"/> (a log scale spaces the values by ratio;
    /// <see cref="Step"/> and the key amounts are then fractions of the track, so a key moves by an equal ratio), a
    /// <see cref="LargeStep"/> for PageUp/PageDown, and <see cref="Vertical"/> (Up/Down move it, Left/Right don't).</item>
    /// </list>
    /// </summary>
    public sealed class SliderModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a slider, its value as G4, its bounds as the range; set number (constrained to its range) ----

        readonly AgentControl.RangeText agentRange = new AgentControl.RangeText();

        string IAgentControl.Kind(CommitTarget target) => "slider";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "slider";
            into.Label = Label;
            into.Value = Shown.ToString("G4", System.Globalization.CultureInfo.InvariantCulture);
            into.Range = agentRange.Of(Min, Max, null);
            into.Actions = AgentControl.SetActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action != "set") return false;
            if (!double.TryParse(args[0] ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d))
                refusal = "set takes a number";
            else refusal = AgentControl.Refused(Set((float)d, source) || Math.Abs(Shown - Constrain((float)d)) < 1e-6f);
            return true;
        }

        readonly Action beginGroup, endGroup;

        /// <summary>
        /// A slider from <paramref name="min"/> to <paramref name="max"/> (swapped when given the wrong way round) on <paramref name="get"/>
        /// and <paramref name="set"/>, snapped to <paramref name="step"/> when it is above 0. <paramref name="beginGroup"/> and
        /// <paramref name="endGroup"/> make a drag one commit (null: none). A <paramref name="scale"/> of <see cref="ScaleKind.Log"/>
        /// needs <paramref name="min"/> above 0, and then <paramref name="step"/> is a fraction of the track, at most 1 (the constructor
        /// throws otherwise).
        /// </summary>
        public SliderModel(Func<float> get, Action<float, ChangeSource> set, float min, float max, float step = 0, Action beginGroup = null,
            Action endGroup = null, Func<bool> enabled = null, ScaleKind scale = ScaleKind.Linear)
        {
            if (float.IsNaN(min) || float.IsNaN(max)) throw new ArgumentOutOfRangeException(nameof(min));
            Min = Math.Min(min, max);
            Max = Math.Max(min, max);
            if (scale == ScaleKind.Log && step > 1) throw new ArgumentOutOfRangeException(nameof(step), "on a log scale the step is a fraction of the track, at most 1");
            Scale = new ValueScale(scale, Min, Max);
            Step = step > 0 && !float.IsInfinity(step) ? step : 0;
            this.beginGroup = beginGroup;
            this.endGroup = endGroup;
            Value = new ValueModel<float>(get, set, enabled);
            Touch();
        }

        /// <summary>The value, its source and its refusals.</summary>
        public ValueModel<float> Value { get; }

        public float Min { get; }
        public float Max { get; }

        /// <summary>The step grid (0: none); on a log scale a fraction of the track.</summary>
        public float Step { get; }

        /// <summary>How the values lie along the track (linear unless the slider was made with a log scale).</summary>
        public ValueScale Scale { get; }

        float largeStep;

        /// <summary>
        /// What PageUp/PageDown move by, in the units of <see cref="Step"/> (0, the default: ten keys' worth, so ten steps or a tenth
        /// of the range). A negative or non-finite value is 0.
        /// </summary>
        public float LargeStep
        {
            get => largeStep;
            set => largeStep = value > 0 && !float.IsInfinity(value) ? value : 0;
        }

        /// <summary>
        /// A vertical slider: its keys are Up and Down only (Left and Right are not handled), Up raising the value. False, the
        /// default: all four arrows move it.
        /// </summary>
        public bool Vertical { get; set; }

        /// <summary>What the slider is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The value drawn, as last read.</summary>
        public float Shown => Value.Shown;

        /// <summary>Whether a drag is open.</summary>
        public bool Dragging { get; private set; }

        /// <summary>The value <paramref name="v"/> becomes: clamped to the range and snapped to the step grid.</summary>
        public float Constrain(float v) => Scale.Snap(v, Step);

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

        /// <summary>The drawn value changed (<see cref="ValueModel{T}.ValueChanged"/>), once per move of a drag.</summary>
        public event Action<ValueChange<float>> ValueChanged
        {
            add => Value.ValueChanged += value;
            remove => Value.ValueChanged -= value;
        }

        /// <summary>
        /// Moves to <paramref name="v"/>, constrained: a Drag while dragging, else an ItemPress. False when it is not a number or
        /// refused.
        /// </summary>
        public bool Set(float v, ChangeSource source) => Set(v, source, Dragging ? ChangeReason.Drag : ChangeReason.ItemPress);

        bool Set(float v, ChangeSource source, ChangeReason reason)
        {
            if (float.IsNaN(v)) return false;
            return Value.Set(Constrain(v), source, reason);
        }

        /// <summary>A drag begins (the press): the moves until <see cref="EndDrag"/> are one commit. False when one is open already.</summary>
        public bool BeginDrag()
        {
            if (Dragging) return false;
            Dragging = true;
            beginGroup?.Invoke();
            Touch();
            return true;
        }

        /// <summary>The drag ends (the release, the slider hidden). False when none was open.</summary>
        public bool EndDrag()
        {
            if (!Dragging) return false;
            Dragging = false;
            endGroup?.Invoke();
            Touch();
            return true;
        }

        /// <summary>
        /// A key on the slider: one step, ten with PageUp/PageDown (reason Step), or an end (ListNavigation). True when handled.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            float unit = Scale.KeyAmount(Step), page = Scale.PageAmount(Step, largeStep);
            float at = Value.Value;
            const ChangeReason step = ChangeReason.Step, end = ChangeReason.ListNavigation;
            switch (key)
            {
                case PartKey.Left when !Vertical:
                case PartKey.Down: return Set(Scale.Move(at, -unit), source, step) || true;
                case PartKey.Right when !Vertical:
                case PartKey.Up: return Set(Scale.Move(at, unit), source, step) || true;
                case PartKey.PageDown: return Set(Scale.Move(at, -page), source, step) || true;
                case PartKey.PageUp: return Set(Scale.Move(at, page), source, step) || true;
                case PartKey.Home: return Set(Min, source, end) || true;
                case PartKey.End: return Set(Max, source, end) || true;
                default: return false;
            }
        }

        /// <summary>Pulls the value once a frame. True when the drawn value changed.</summary>
        public bool Sync()
        {
            bool changed = Value.Sync();
            Touch();
            return changed;
        }

        /// <summary>The slider: Grabbed while dragged, Disabled while read-only.</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: one part, the slider ----

        static readonly PartSlot[] Slots = { new PartSlot("slider", PartRole.Slider, style: StyleParts.Slider) };
        readonly PartsClock clock = new PartsClock();

        void Touch() => clock.Touch(PartsClock.Mix(PartsClock.Mix(Dragging ? 1 : 0, Value.Enabled ? 1 : 0), Value.ReadOnly ? 1 : 0));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => 1;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == 0 ? 1 : 0;

        /// <summary>Grabbed while dragged; Disabled and ReadOnly as the value.</summary>
        public PartFlags Flags(int slot, int item) =>
            PartProps.If(Dragging, PartFlags.Grabbed) | PartProps.If(!Value.Enabled, PartFlags.Disabled) | PartProps.If(Value.ReadOnly, PartFlags.ReadOnly);

        public string LabelOf(int slot, int item) => Label;

        /// <summary>A slider has no click of its own: a drag or a key moves it.</summary>
        public bool Press(int slot, int item, ChangeSource source) => false;

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => slot == 0 && Key(key, source);
    }
}
