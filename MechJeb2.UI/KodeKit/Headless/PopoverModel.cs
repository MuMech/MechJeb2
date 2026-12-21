#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// A popover, without Unity: a panel of its own content (fields, a short form) that opens under a trigger and closes again. KodeKit's
    /// <c>KodeWindow.Popover</c> draws it (<c>w.Popover(trigger, build)</c>: the panel is built once, at the first open, and shown and
    /// hidden after that), places it with <see cref="PopupPlacer"/> and opens a layer of the shared popup stack for it.
    /// <list type="bullet">
    /// <item><see cref="Open"/>, <see cref="Close"/> and <see cref="Toggle"/> change one <see cref="OpenState"/>: opening an open popover and
    /// closing a closed one do nothing, and each opening closes once, with one <see cref="LastClose"/> reason and the source of the gesture.
    /// The trigger's press (<see cref="Press"/>) is the toggle.</item>
    /// <item>A press outside closes it (<see cref="CloseReason.OutsidePress"/>) while <see cref="CloseOnOutside"/> (on by default) is on and
    /// the popover is not <see cref="Modal"/> (off by default). A modal popover takes the press and stays (its popup layer is modal: the
    /// press reaches nothing under it), so its own content closes it; one with <see cref="CloseOnOutside"/> off and not modal lets the
    /// press through to what is under it and stays, and its trigger's press closes it. Its owner closing and a scene change close it
    /// either way.</item>
    /// <item>It opens no keyboard scope: a popover that is only open would hold KSP's keyboard and keep the flight keys from the
    /// player, and its fields take their own while edited. <see cref="Key"/> (Escape closes) serves the agent bridge and the tests; in
    /// game it closes by the trigger's press, an outside press, its owner or a scene change.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): <c>trigger</c> (a button, Expanded while open) and <c>panel</c> (a dialog, there only
    /// while open).</item>
    /// </list>
    /// </summary>
    public sealed class PopoverModel : IPartProps
    {
        private readonly OpenState state = new OpenState();
        private readonly PartsClock clock = new PartsClock();

        public PopoverModel()
        {
            state.OpenChanged += c => clock.Bump();
        }

        /// <summary>What the popover is called (its trigger's text), as shown.</summary>
        public string Label { get; set; }

        /// <summary>Whether a press outside closes it (default true).</summary>
        public bool CloseOnOutside { get; set; } = true;

        /// <summary>A modal popover takes the press outside and stays open (default false).</summary>
        public bool Modal { get; set; }

        /// <summary>Whether an outside press closes it now: <see cref="CloseOnOutside"/> and not <see cref="Modal"/>.</summary>
        public bool ClosesOnOutside => CloseOnOutside && !Modal;

        public bool IsOpen => state.IsOpen;

        /// <summary>What it was opened on (null when closed).</summary>
        public object Owner => state.Owner;

        /// <summary>Why it last closed (valid once it closed).</summary>
        public CloseReason LastClose => state.LastClose;

        /// <summary>Who last opened or closed it.</summary>
        public ChangeSource LastSource => state.LastSource;

        /// <summary>Called when the popover opens.</summary>
        public event Action Opened;

        /// <summary>Called once when the open popover closes, with the reason; the host tears its panel down here.</summary>
        public event Action<CloseReason> Closed;

        /// <summary>The popover opened or closed, with the reason and source: raised before <see cref="Opened"/> and <see cref="Closed"/>.</summary>
        public event Action<OpenChange> OpenChanged
        {
            add => state.OpenChanged += value;
            remove => state.OpenChanged -= value;
        }

        /// <summary>Opens it on <paramref name="owner"/> (its trigger); false when it is open already.</summary>
        public bool Open(object owner, ChangeSource source)
        {
            if (!state.Open(owner, source)) return false;
            OpenChange opened = state.LastChange;
            state.Announce(opened);
            Opened?.Invoke();
            return true;
        }

        /// <summary>Closes it with <paramref name="reason"/>, reported as <paramref name="source"/>'s; nothing when it is closed.</summary>
        public bool Close(CloseReason reason, ChangeSource source)
        {
            if (!state.Close(reason, source)) return false;
            OpenChange closed = state.LastChange;
            state.Announce(closed);
            Closed?.Invoke(reason);
            return true;
        }

        /// <summary>Opens a closed popover and closes an open one (reason <see cref="CloseReason.Program"/>: the trigger's own press).</summary>
        public bool Toggle(object owner, ChangeSource source)
        {
            if (IsOpen) return Close(CloseReason.Program, source);
            return Open(owner, source);
        }

        /// <summary>A press outside it: closes it when <see cref="ClosesOnOutside"/>. True when it closed.</summary>
        public bool OutsidePress() => ClosesOnOutside && Close(CloseReason.OutsidePress, ChangeSource.Pointer);

        /// <summary>Escape closes an open popover (the bridge's and the tests'; no scope routes it in game). True when it closed.</summary>
        public bool Key(PartKey key, ChangeSource source) => key == PartKey.Escape && Close(CloseReason.Escape, source);

        /// <summary>The trigger and the panel (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props ----

        /// <summary>The slot of the trigger.</summary>
        public const int TriggerSlot = 0;

        /// <summary>The slot of the panel (one part while open).</summary>
        public const int PanelSlot = 1;

        private static readonly PartSlot[] Slots = { new PartSlot("trigger", PartRole.Button, style: StyleParts.Button), new PartSlot("panel", PartRole.Dialog) };

        /// <summary>Moves when the popover opens or closes.</summary>
        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => 2;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => slot == PanelSlot ? (IsOpen ? 1 : 0) : 1;

        /// <summary>The trigger: Expanded while open. The panel: none.</summary>
        public PartFlags Flags(int slot, int item) => slot == TriggerSlot ? PartProps.If(IsOpen, PartFlags.Expanded) : PartFlags.None;

        public string LabelOf(int slot, int item) => Label;

        /// <summary>A press on the trigger toggles it (the trigger is its owner).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == TriggerSlot && item == 0 && Toggle(this, source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>Escape on the panel closes it (<see cref="Key(PartKey, ChangeSource)"/>).</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => slot == PanelSlot && Key(key, source);
    }
}
