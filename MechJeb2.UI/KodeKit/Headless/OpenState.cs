#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// Whether something that opens and closes is open (ui-sdk's open state and dismissable layer, without the layer), with what it was
    /// opened on and why it last closed, in the shared <see cref="CloseReason"/>. A model holds one as a field (<see cref="ComboModel"/>,
    /// <see cref="PaletteModel"/>, <see cref="MenuModel"/>); the view attaches the popup layer.
    /// <list type="bullet">
    /// <item><see cref="Open"/> and <see cref="Close"/> change the state at once and return whether they did: opening an open one
    /// and closing a closed one do nothing, so each opening closes once, with one reason.</item>
    /// <item>A close records its reason and source (<see cref="LastClose"/>, <see cref="LastSource"/>) and forgets the owner. An
    /// opening's <see cref="OpenChange.Reason"/> is <see cref="CloseReason.Program"/> (it has none).</item>
    /// <item>They raise nothing: the owning model reads the change (<see cref="LastChange"/>) at once, tidies its own state, then
    /// passes it to <see cref="Announce"/>, which raises <see cref="OpenChanged"/>. A change that a handler undid in between (a
    /// close from inside the opening) is not announced: only the state as it is gets reported, in the order it was reached.</item>
    /// <item>A popup layer's reason maps through <see cref="FromDismiss"/>; <see cref="SourceOf"/> names the source a close reason
    /// implies when its caller has none (a press is the pointer's, a key the keyboard's, the rest the program's).</item>
    /// <item>Nothing allocates: <see cref="OpenChange"/> is a struct.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the open state of a popup, menu or palette (the model that holds it describes the parts)")]
    public sealed class OpenState
    {
        OpenChange last;

        public bool IsOpen { get; private set; }

        /// <summary>What it was opened on (null when closed, or opened on nothing).</summary>
        public object Owner { get; private set; }

        /// <summary>Why it last closed (valid once it closed).</summary>
        public CloseReason LastClose { get; private set; }

        /// <summary>Who last opened or closed it.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The last opening or closing made (read it right after <see cref="Open"/> or <see cref="Close"/>).</summary>
        public OpenChange LastChange => last;

        /// <summary>Raised by <see cref="Announce"/> with the change the model made.</summary>
        public event Action<OpenChange> OpenChanged;

        /// <summary>Opens on <paramref name="owner"/>; false (nothing changes) when open already.</summary>
        public bool Open(object owner, ChangeSource source)
        {
            if (IsOpen) return false;
            IsOpen = true;
            Owner = owner;
            LastSource = source;
            last = new OpenChange(true, CloseReason.Program, source);
            return true;
        }

        /// <summary>Closes with <paramref name="reason"/>; false (nothing changes) when closed already.</summary>
        public bool Close(CloseReason reason, ChangeSource source)
        {
            if (!IsOpen) return false;
            IsOpen = false;
            Owner = null;
            LastClose = reason;
            LastSource = source;
            last = new OpenChange(false, reason, source);
            return true;
        }

        /// <summary>
        /// Raises <see cref="OpenChanged"/> with <paramref name="change"/> (the one its owner made, read from <see cref="LastChange"/>)
        /// once the owner's state is consistent; nothing when the state has moved on since (a handler closed what was opening).
        /// </summary>
        public void Announce(OpenChange change)
        {
            if (change.Open != IsOpen) return;
            OpenChanged?.Invoke(change);
        }

        /// <summary>The shared reason for a popup layer's dismissal.</summary>
        public static CloseReason FromDismiss(PopupDismiss d) => CloseReasons.From(d);

        /// <summary>The source a close reason implies: Pointer for a press or the pointer leaving, Keyboard for a key, else Program.</summary>
        public static ChangeSource SourceOf(CloseReason reason)
        {
            switch (reason)
            {
                case CloseReason.OutsidePress:
                case CloseReason.PointerLeft:
                    return ChangeSource.Pointer;
                case CloseReason.Escape:
                case CloseReason.KeyPress:
                case CloseReason.FocusOut:
                    return ChangeSource.Keyboard;
                default:
                    return ChangeSource.Program;
            }
        }
    }

    /// <summary>
    /// Which of many things are open (a tree's branches, a window's folding sections), by key: the open state of a fold, without an
    /// owner or a dismissal. It wraps the storage its owner keeps (a <see cref="TreeState"/>'s open keys outlive a rebuilt tree).
    /// <list type="bullet">
    /// <item>A key is open while it is in the open set. With a decided set, a key never opened or closed takes the caller's default
    /// (<see cref="IsOpen(TKey, bool)"/>): a section that starts open stays folded once folded.</item>
    /// <item><see cref="Open"/>, <see cref="Close"/>, <see cref="Set"/> and <see cref="Toggle"/> return whether the key changed and
    /// raise <see cref="Changed"/> when it did, with the source; <see cref="CloseAll"/> closes every open key.</item>
    /// <item>The owner may refill the open set itself (a search that opens the matching branches); <see cref="Changed"/> then isn't raised.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the open keys of a tree or of folding sections (the model or view that holds it describes them)")]
    public sealed class Disclosure<TKey>
    {
        readonly HashSet<TKey> open;
        readonly HashSet<TKey> decided;

        /// <param name="open">The open keys, kept by the owner (null: a set of its own).</param>
        /// <param name="remembersClosed">Keep the keys closed on purpose apart from those never touched, for <see cref="IsOpen(TKey, bool)"/>.</param>
        /// <param name="comparer">The keys' comparer for the sets made here (null: the default).</param>
        public Disclosure(HashSet<TKey> open = null, bool remembersClosed = false, IEqualityComparer<TKey> comparer = null)
        {
            this.open = open ?? new HashSet<TKey>(comparer ?? EqualityComparer<TKey>.Default);
            if (remembersClosed) decided = new HashSet<TKey>(comparer ?? this.open.Comparer);
        }

        /// <summary>The open keys (the owner's storage).</summary>
        public HashSet<TKey> OpenKeys => open;

        /// <summary>The source of the last change made through this.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>A key opened or closed: the key, and the change (its reason is <see cref="CloseReason.Program"/> for a fold).</summary>
        public event Action<TKey, OpenChange> Changed;

        public bool IsOpen(TKey key) => open.Contains(key);

        /// <summary>Whether a key is open, or <paramref name="fallback"/> when it was never opened or closed (with remembersClosed).</summary>
        public bool IsOpen(TKey key, bool fallback) => decided != null && !decided.Contains(key) ? fallback : open.Contains(key);

        public bool Open(TKey key, ChangeSource source) => Set(key, true, source);

        public bool Close(TKey key, ChangeSource source) => Set(key, false, source);

        /// <summary>Opens a closed key or closes an open one (by <see cref="IsOpen(TKey)"/>).</summary>
        public bool Toggle(TKey key, ChangeSource source) => Set(key, !open.Contains(key), source);

        /// <summary>Opens or closes a key; true when it changed.</summary>
        public bool Set(TKey key, bool isOpen, ChangeSource source)
        {
            decided?.Add(key);
            if (!(isOpen ? open.Add(key) : open.Remove(key))) return false;
            LastSource = source;
            Changed?.Invoke(key, new OpenChange(isOpen, CloseReason.Program, source));
            return true;
        }

        /// <summary>Closes every open key; true when one was open. <see cref="Changed"/> isn't raised per key.</summary>
        public bool CloseAll(ChangeSource source)
        {
            if (open.Count == 0) return false;
            if (decided != null) decided.UnionWith(open);
            open.Clear();
            LastSource = source;
            return true;
        }
    }
}
