#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>What a window has to do with the host's input lock now (<see cref="InputLockModel.Step"/>).</summary>
    public enum InputLockAction
    {
        /// <summary>Keep things as they are.</summary>
        None,

        /// <summary>Take the lock: the pointer is over the window, so its clicks must not reach the scene.</summary>
        Lock,

        /// <summary>Give the lock back.</summary>
        Unlock
    }

    /// <summary>Why <see cref="InputLockModel"/> last took or gave back the lock.</summary>
    public enum InputLockReason
    {
        /// <summary>It has done neither yet.</summary>
        None,

        /// <summary>The pointer came over the window and no right-drag was going on.</summary>
        PointerOver,

        /// <summary>The pointer left the window.</summary>
        PointerLeft,

        /// <summary>The host application owns the lock now (windows take none themselves).</summary>
        HostOwnsLock,

        /// <summary>The window was hidden.</summary>
        Disabled
    }

    /// <summary>
    /// A window's click-through lock policy, without Unity or KSP: when the game's input is locked under the pointer, and when it is
    /// released. KodeKit's <c>WindowBehaviour</c> feeds it the pointer's enter and leave, asks it each frame, and does what it answers
    /// (KSP's <c>InputLockManager</c>, the editor's own lock). The model holds only the facts the rule needs.
    /// <list type="bullet">
    /// <item>The window takes the lock while the pointer is over it (<see cref="Hovered"/>), and gives it back when the pointer leaves.</item>
    /// <item>It doesn't take the lock while the right button is held: a right-drag that starts over a window is the camera's, and a lock would
    /// stop it. A lock already taken is kept when the right button goes down.</item>
    /// <item>When the host application owns the lock (<c>manage</c> false), the window takes none and gives back one it has.</item>
    /// <item>A hidden window gives its lock back and is no longer hovered (<see cref="Release"/>).</item>
    /// <item><see cref="Step"/> is the per-frame call. It answers <see cref="InputLockAction.None"/> with no event, no new
    /// <see cref="PartsVersion"/> and no allocation when nothing changes; <see cref="Locked"/> follows what it answers.</item>
    /// <item>Its part (<see cref="IPartProps"/>): one status, On while the window holds the lock. It takes no focus and no key.</item>
    /// </list>
    /// The inputs (<see cref="SetHovered"/>, <see cref="Step"/>, <see cref="Release"/>) are internal: only the window that owns the model feeds it, so it can't drift from KSP's lock.
    /// It has no value, <c>Enabled</c> or <c>LastSource</c> (it is a policy, not a control): <see cref="LastReason"/> says why the lock
    /// last moved.
    /// </summary>
    public sealed class InputLockModel : IPartProps
    {
        static readonly PartSlot[] Slots = { new PartSlot("input-lock", PartRole.Status) };

        readonly PartsClock clock = new PartsClock();

        /// <summary>What the window is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The pointer is over the window.</summary>
        public bool Hovered { get; private set; }

        /// <summary>The window holds the lock.</summary>
        public bool Locked { get; private set; }

        /// <summary>Why the lock last moved (<see cref="InputLockReason.None"/> before it did).</summary>
        public InputLockReason LastReason { get; private set; }

        /// <summary>The pointer is over the window (true) or has left it (false).</summary>
        internal void SetHovered(bool hovered) => Hovered = hovered;

        /// <summary>
        /// Whether <see cref="Step"/> needs to know about the right button: only a window that could take the lock now
        /// (<paramref name="manage"/>, not locked, hovered) reads it, so a caller can skip the input read otherwise.
        /// </summary>
        internal bool NeedsRightButton(bool manage) => manage && !Locked && Hovered;

        /// <summary>
        /// The per-frame rule. <paramref name="manage"/> is false when the host application owns the lock; <paramref name="rightButton"/>
        /// is the right button's state (only read when <see cref="NeedsRightButton"/> says so). The answer is what the caller must do,
        /// and <see cref="Locked"/> already says the result.
        /// </summary>
        internal InputLockAction Step(bool manage, bool rightButton)
        {
            if (!manage)
            {
                if (!Locked) return InputLockAction.None;
                return Move(false, InputLockReason.HostOwnsLock);
            }
            if (!Locked && Hovered && !rightButton) return Move(true, InputLockReason.PointerOver);
            if (Locked && !Hovered) return Move(false, InputLockReason.PointerLeft);
            return InputLockAction.None;
        }

        /// <summary>The window is hidden: the pointer is not over it, and a lock it holds is given back (<see cref="InputLockAction.Unlock"/>).</summary>
        internal InputLockAction Release()
        {
            Hovered = false;
            return Locked ? Move(false, InputLockReason.Disabled) : InputLockAction.None;
        }

        InputLockAction Move(bool locked, InputLockReason why)
        {
            Locked = locked;
            LastReason = why;
            clock.Bump();
            return locked ? InputLockAction.Lock : InputLockAction.Unlock;
        }

        /// <summary>The lock's state (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: one status ----

        /// <summary>Moves when the window takes or gives back the lock.</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>One: the lock.</summary>
        public int SlotCount => Slots.Length;

        /// <summary>Slot 0 is the lock.</summary>
        public PartSlot Slot(int slot) => Slots[slot];

        /// <summary>The lock is always there.</summary>
        public int ItemCount(int slot) => slot == 0 ? 1 : 0;

        /// <summary>On while the window holds the lock.</summary>
        public PartFlags Flags(int slot, int item) => PartProps.If(Locked, PartFlags.On);

        /// <summary>The window's name, or null.</summary>
        public string LabelOf(int slot, int item) => Label;

        /// <summary>The lock has nothing to press: false.</summary>
        public bool Press(int slot, int item, ChangeSource source) => false;

        /// <summary>The lock follows the real pointer through <see cref="SetHovered"/>: a part's hover does nothing (false).</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>The lock takes no key: false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
