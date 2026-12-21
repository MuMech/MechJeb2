#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>How an on/off value is drawn: a switch, a check box, or a chip (a pill button that is filled while on).</summary>
    public enum ToggleKind { Switch, CheckBox, Chip }

    /// <summary>
    /// An on/off value, without Unity: the behaviour of KodeKit's <c>Switch</c> (also in <c>SwitchRow</c>, <c>Toggle</c> and a property
    /// grid's switch rows), <c>CheckBox</c> and <c>Chip</c>, on a <see cref="ValueModel{T}"/>.
    /// <list type="bullet">
    /// <item><see cref="Set"/> (the drawn toggle's change) and <see cref="Flip"/> (an agent, a key) call the setter through the value
    /// model with their source: one setter call, one commit, per change. A click and an agent's flip run the same code.</item>
    /// <item><see cref="Flip"/> turns the value as it is now (the getter), not as last drawn: a value changed since the last sync
    /// still flips to the other state.</item>
    /// <item>Refused (read-only, or <see cref="ValueModel{T}.Allow"/>) changes nothing and calls nothing. The host draws
    /// <see cref="On"/> again after every set, which puts back a toggle uGUI already moved when the set was refused or the setter
    /// kept the old value (no <see cref="ValueModel{T}.ValueChanged"/> then).</item>
    /// <item>What is drawn is <see cref="On"/>, the value as last read: a setter that keeps the old state shows it at once.</item>
    /// <item>Space and Enter flip it (<see cref="Key"/>), for a host that routes keys through a keyboard scope; KodeKit routes none
    /// (a selected toggle doesn't take KSP's keyboard).</item>
    /// <item>Its one part (<see cref="IPartProps"/>) is On when on, Disabled and ReadOnly as its value; a press flips it. A chip's is
    /// a <see cref="PartRole.Button"/>; a switch's and a check box's have their own roles.</item>
    /// </list>
    /// </summary>
    public sealed class ToggleModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a switch, a check box or a chip; flip (its press, as a click) and set true|false ----

        string IAgentControl.Kind(CommitTarget target) => Kind == ToggleKind.CheckBox ? "checkbox" : Kind == ToggleKind.Chip ? "chip" : "switch";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = ((IAgentControl)this).Kind(target);
            into.Label = Label;
            into.Value = On ? "true" : "false";
            into.Actions = AgentControl.SwitchActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            switch (action)
            {
                case "flip":
                case "toggle":
                    refusal = AgentControl.Refused(Press(0, 0, source));
                    return true;
                case "set":
                    if (!bool.TryParse(args[0] ?? "", out bool on))
                    {
                        refusal = "set takes true or false";
                        return true;
                    }
                    // a chip's state is read live (a program may have changed it since the last sync)
                    bool now = Kind == ToggleKind.Chip && target?.Read() is bool live ? live : On;
                    refusal = AgentControl.Refused(now == on || Set(on, source));
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>A toggle on <paramref name="get"/> and <paramref name="set"/>, drawn as <paramref name="kind"/>.</summary>
        public ToggleModel(ToggleKind kind, Func<bool> get, Action<bool, ChangeSource> set, Func<bool> enabled = null)
        {
            Kind = kind;
            Value = new ValueModel<bool>(get, set, enabled);
            Value.ValueChanged += c => Touch();
            Touch();
        }

        /// <summary>The value, its source and its refusals.</summary>
        public ValueModel<bool> Value { get; }

        /// <summary>How the value is drawn (its role in <see cref="Describe"/>).</summary>
        public ToggleKind Kind { get; }

        /// <summary>What the toggle is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The state drawn.</summary>
        public bool On => Value.Shown;

        /// <summary>Whether the value can be changed now (<see cref="ValueModel{T}.Enabled"/>).</summary>
        public bool Enabled => Value.Enabled;

        /// <summary>Whether the value is read-only now (<see cref="ValueModel{T}.ReadOnly"/>).</summary>
        public bool ReadOnly => Value.ReadOnly;

        /// <summary>The source of the last set that reached the setter.</summary>
        public ChangeSource LastSource => Value.LastSource;

        /// <summary>The reason of the last set that reached the setter: ItemPress for a click or a flip, Enter for a key.</summary>
        public ChangeReason LastReason => Value.LastReason;

        /// <summary>The drawn state changed (<see cref="ValueModel{T}.ValueChanged"/>).</summary>
        public event Action<ValueChange<bool>> ValueChanged
        {
            add => Value.ValueChanged += value;
            remove => Value.ValueChanged -= value;
        }

        /// <summary>Sets the state (the drawn toggle changed: an item press). False when refused.</summary>
        public bool Set(bool on, ChangeSource source) => Value.Set(on, source, ChangeReason.ItemPress);

        /// <summary>Turns the value to the other state (an item press). False when refused.</summary>
        public bool Flip(ChangeSource source) => Flip(source, ChangeReason.ItemPress);

        bool Flip(ChangeSource source, ChangeReason reason) => Value.Set(!Value.Value, source, reason);

        /// <summary>A key on the toggle: Space and Enter flip it (reason Enter). True when handled.</summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            if (key != PartKey.Space && key != PartKey.Enter) return false;
            Flip(source, ChangeReasons.OfKey(key));
            return true;
        }

        /// <summary>Pulls the value once a frame. True when the drawn state changed.</summary>
        public bool Sync()
        {
            bool changed = Value.Sync();
            Touch();
            return changed;
        }

        /// <summary>The switch or check box (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: one part, the switch or the check box ----

        static readonly PartSlot[] SwitchSlots = { new PartSlot("switch", PartRole.Switch, style: StyleParts.Switch) };
        static readonly PartSlot[] CheckBoxSlots = { new PartSlot("checkbox", PartRole.CheckBox, style: StyleParts.CheckBox) };
        static readonly PartSlot[] ChipSlots = { new PartSlot("chip", PartRole.Button, style: StyleParts.Chip) };
        readonly PartsClock clock = new PartsClock();

        void Touch() => clock.Touch(PartsClock.Mix(PartsClock.Mix(On ? 1 : 0, Value.Enabled ? 1 : 0), Value.ReadOnly ? 1 : 0));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => 1;

        public PartSlot Slot(int slot) => (Kind == ToggleKind.Switch ? SwitchSlots : Kind == ToggleKind.Chip ? ChipSlots : CheckBoxSlots)[slot];

        public int ItemCount(int slot) => slot == 0 ? 1 : 0;

        /// <summary>On when on; Disabled and ReadOnly as the value.</summary>
        public PartFlags Flags(int slot, int item) =>
            PartProps.If(On, PartFlags.On) | PartProps.If(!Value.Enabled, PartFlags.Disabled) | PartProps.If(Value.ReadOnly, PartFlags.ReadOnly);

        public string LabelOf(int slot, int item) => Label;

        /// <summary>A click on the toggle flips it (<see cref="Flip"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == 0 && item == 0 && Flip(source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => slot == 0 && Key(key, source);
    }

    /// <summary>
    /// A switch with a few positions (three in KodeKit's <c>Switch3</c>: left, middle, right), without Unity, on a
    /// <see cref="ValueModel{T}"/> of the position's index.
    /// <list type="bullet">
    /// <item><see cref="Pick"/> (a click on a third of the track, an agent) sets the position through the value model: one setter call
    /// and one commit. Picking the position already shown calls nothing (a click on the knob's own third does nothing).</item>
    /// <item>A position outside the range is refused.</item>
    /// <item><see cref="Shown"/> is what the knob shows, the value as last read; a value outside the positions has no position on
    /// (<see cref="ShownName"/> is empty).</item>
    /// <item>Left and Right move by one (no wrap), Home and End jump (<see cref="Key"/>), for a host that routes keys through a
    /// keyboard scope; KodeKit routes none.</item>
    /// <item><see cref="Step"/> (a keyboard Submit) moves to the next position and wraps from the last to the first.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the group (Disabled and ReadOnly as the value) and one radio per position (On: the
    /// position shown; Disabled with the group); a press on a position picks it.</item>
    /// </list>
    /// </summary>
    public sealed class Switch3Model : IPartProps, IAgentControl
    {
        // ---- the agent bridge: switch3, its positions as the items; select one (its press, unless it is the one shown) ----

        string IAgentControl.Kind(CommitTarget target) => "switch3";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "switch3";
            into.Label = Label;
            into.Items = Names;
            into.Value = ShownName;
            into.Actions = AgentControl.SelectActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action != "select") return false;
            refusal = AgentControl.Pick(Names, -1, args, out int k) ?? AgentControl.Refused(Shown == k || Press(PositionSlot, k, source));
            return true;
        }

        /// <summary>A switch of <paramref name="names"/>.Length positions on <paramref name="get"/> and <paramref name="set"/>.</summary>
        public Switch3Model(string[] names, Func<int> get, Action<int, ChangeSource> set, Func<bool> enabled = null)
        {
            Names = names ?? throw new ArgumentNullException(nameof(names));
            if (names.Length < 2) throw new ArgumentOutOfRangeException(nameof(names));
            Value = new ValueModel<int>(get, set, enabled);
            Value.ValueChanged += c => Touch();
            Touch();
        }

        /// <summary>The value, its source and its refusals.</summary>
        public ValueModel<int> Value { get; }

        /// <summary>The positions' names (shown beside the switch).</summary>
        public string[] Names { get; }

        /// <summary>The number of positions.</summary>
        public int Count => Names.Length;

        /// <summary>What the switch is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The position drawn, the value as last read (it may be outside the positions).</summary>
        public int Shown => Value.Shown;

        /// <summary>The name of the position drawn ("" outside the positions).</summary>
        public string ShownName => Shown >= 0 && Shown < Count ? Names[Shown] : "";

        /// <summary>Whether the value can be changed now (<see cref="ValueModel{T}.Enabled"/>).</summary>
        public bool Enabled => Value.Enabled;

        /// <summary>Whether the value is read-only now (<see cref="ValueModel{T}.ReadOnly"/>).</summary>
        public bool ReadOnly => Value.ReadOnly;

        /// <summary>The source of the last set that reached the setter.</summary>
        public ChangeSource LastSource => Value.LastSource;

        /// <summary>The reason of the last set that reached the setter: ItemPress for a pick, ListNavigation for a key, Enter for a step.</summary>
        public ChangeReason LastReason => Value.LastReason;

        /// <summary>The drawn position changed (<see cref="ValueModel{T}.ValueChanged"/>).</summary>
        public event Action<ValueChange<int>> ValueChanged
        {
            add => Value.ValueChanged += value;
            remove => Value.ValueChanged -= value;
        }

        /// <summary>
        /// Moves to position <paramref name="i"/> (an item press). False when it is already shown, outside the positions, or refused.
        /// </summary>
        public bool Pick(int i, ChangeSource source) => Pick(i, source, ChangeReason.ItemPress);

        /// <summary>
        /// A Submit: moves to the next position, the last one to the first (reason Enter). False when refused.
        /// </summary>
        public bool Step(ChangeSource source) => Pick(Shown >= 0 && Shown < Count - 1 ? Shown + 1 : 0, source, ChangeReason.Enter);

        bool Pick(int i, ChangeSource source, ChangeReason reason)
        {
            if (i < 0 || i >= Count || i == Value.Shown) return false;
            return Value.Set(i, source, reason);
        }

        /// <summary>A key: Left/Right move by one, Home/End jump (reason ListNavigation). True when handled.</summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            int at = Math.Max(0, Math.Min(Count - 1, Shown));
            const ChangeReason nav = ChangeReason.ListNavigation;
            switch (key)
            {
                case PartKey.Left: return Pick(at - 1, source, nav) || true;
                case PartKey.Right: return Pick(at + 1, source, nav) || true;
                case PartKey.Home: return Pick(0, source, nav) || true;
                case PartKey.End: return Pick(Count - 1, source, nav) || true;
                default: return false;
            }
        }

        /// <summary>Pulls the value once a frame. True when the drawn position changed.</summary>
        public bool Sync()
        {
            bool changed = Value.Sync();
            Touch();
            return changed;
        }

        /// <summary>The group and one radio item per position (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the group (slot 0) and its positions (slot 1) ----

        /// <summary>The slot of the positions.</summary>
        public const int PositionSlot = 1;

        static readonly PartSlot[] Slots = { new PartSlot("group", PartRole.Group), new PartSlot("position", PartRole.Radio, true, style: StyleParts.Switch) };
        readonly PartsClock clock = new PartsClock();

        void Touch() => clock.Touch(PartsClock.Mix(PartsClock.Mix(Shown, Value.Enabled ? 1 : 0), Value.ReadOnly ? 1 : 0));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => Slots.Length;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == 0 ? 1 : slot == PositionSlot ? Count : 0;

        /// <summary>The group: Disabled and ReadOnly as the value; a position: On when shown, Disabled with the group.</summary>
        public PartFlags Flags(int slot, int item)
        {
            PartFlags disabled = PartProps.If(!Value.Enabled, PartFlags.Disabled);
            if (slot == 0) return disabled | PartProps.If(Value.ReadOnly, PartFlags.ReadOnly);
            return disabled | PartProps.If(item == Shown, PartFlags.On);
        }

        public string LabelOf(int slot, int item) => slot == 0 ? Label : item >= 0 && item < Count ? Names[item] : null;

        /// <summary>A click on a position picks it (<see cref="Pick"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == PositionSlot && Pick(item, source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => Key(key, source);
    }
}
