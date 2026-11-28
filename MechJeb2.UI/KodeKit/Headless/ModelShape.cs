#if !CSHARP_7_3
#nullable disable
#endif
using System;

// The vocabulary every model shares (ui-sdk's option shape): why a value changed, why something closed, and the details an event
// carries. No Unity here (see ChoiceModel.cs).
namespace KodeKit.Headless
{
    /// <summary>
    /// Why a value changed (ui-sdk's change reason), beside who asked (<see cref="ChangeSource"/>): the same click can pick an item
    /// (<see cref="ItemPress"/>) or open a list (<see cref="TriggerPress"/>), the same key move a highlight
    /// (<see cref="ListNavigation"/>) or confirm (<see cref="Enter"/>).
    /// <list type="bullet">
    /// <item><see cref="Unspecified"/> is the default: a change whose maker gave no reason (a view's own setter call, an owner that
    /// writes a commit target directly).</item>
    /// <item>A change from outside the widget (the module changed the value, seen by a sync) is <see cref="Programmatic"/>; an undo
    /// stack writing a value back is <see cref="Undo"/>.</item>
    /// </list>
    /// </summary>
    public enum ChangeReason
    {
        Unspecified,
        ItemPress,
        TriggerPress,
        ListNavigation,
        Typeahead,
        Filter,
        Enter,
        Escape,
        OutsidePress,
        PointerLeft,
        KeyPress,
        FocusOut,
        Step,
        Drag,
        Wheel,
        Typing,
        OwnerClosed,
        SceneChange,
        Replaced,
        Programmatic,
        Undo
    }

    /// <summary>
    /// Why something that opens (a popup, a menu, the palette, a dialog) closed: the subset of <see cref="ChangeReason"/> that closes,
    /// plus a parent popup closing. The older per-widget enums (<see cref="PopupDismiss"/>, <see cref="MenuClose"/>,
    /// <see cref="PaletteClose"/>) map to and from it through <see cref="CloseReasons"/>.
    /// </summary>
    public enum CloseReason { Picked, Escape, OutsidePress, PointerLeft, KeyPress, FocusOut, OwnerClosed, ParentClosed, SceneChange, Replaced, Program }

    /// <summary>
    /// One change of a model's value, passed by value to <c>ValueChanged</c> (a struct: raising the event allocates nothing, and an
    /// <c>Action&lt;ValueChange&lt;T&gt;&gt;</c> subscriber doesn't box it).
    /// </summary>
    public struct ValueChange<T>
    {
        /// <summary>The value shown before the change.</summary>
        public readonly T Old;

        /// <summary>The value shown after the change.</summary>
        public readonly T New;

        /// <summary>Who asked: the device or origin (<see cref="ChangeSource.Program"/> for a change seen by a sync).</summary>
        public readonly ChangeSource Source;

        /// <summary>Why: the gesture or key that made it (<see cref="ChangeReason.Programmatic"/> for a change seen by a sync).</summary>
        public readonly ChangeReason Reason;

        public ValueChange(T old, T @new, ChangeSource source, ChangeReason reason)
        {
            Old = old;
            New = @new;
            Source = source;
            Reason = reason;
        }

        public override string ToString() => $"{Old} -> {New} ({Source}, {Reason})";
    }

    /// <summary>One opening or closing, passed by value to <c>OpenChanged</c>.</summary>
    public struct OpenChange
    {
        /// <summary>True when it opened, false when it closed.</summary>
        public readonly bool Open;

        /// <summary>Why it closed (meaningless when <see cref="Open"/>).</summary>
        public readonly CloseReason Reason;

        /// <summary>Who opened or closed it.</summary>
        public readonly ChangeSource Source;

        public OpenChange(bool open, CloseReason reason, ChangeSource source)
        {
            Open = open;
            Reason = reason;
            Source = source;
        }

        public override string ToString() => Open ? $"open ({Source})" : $"closed: {Reason} ({Source})";
    }

    /// <summary>The reasons a model gives when its caller gives none.</summary>
    public static class ChangeReasons
    {
        /// <summary>
        /// The reason of a change that came with a source only: <see cref="ChangeReason.Undo"/> for an undo stack's write,
        /// <see cref="ChangeReason.Programmatic"/> for the program's, <see cref="ChangeReason.Unspecified"/> for a person's or an
        /// agent's whose gesture is unknown.
        /// </summary>
        public static ChangeReason Of(ChangeSource source)
        {
            switch (source)
            {
                case ChangeSource.Undo: return ChangeReason.Undo;
                case ChangeSource.Program: return ChangeReason.Programmatic;
                default: return ChangeReason.Unspecified;
            }
        }

        /// <summary>The reason of a key that moves through a list or a range (arrows, Home, End, pages), or confirms (Enter, Space).</summary>
        public static ChangeReason OfKey(PartKey key)
        {
            switch (key)
            {
                case PartKey.Enter:
                case PartKey.Space:
                    return ChangeReason.Enter;
                case PartKey.Escape:
                    return ChangeReason.Escape;
                default:
                    return ChangeReason.ListNavigation;
            }
        }

        /// <summary>The name the agent bridge reports: the member's name with a lower-case first letter (<c>itemPress</c>).</summary>
        public static string Name(ChangeReason reason)
        {
            int i = (int)reason;
            if (i < 0 || i >= Names.Length) return reason.ToString();
            return Names[i] ?? (Names[i] = LowerFirst(reason.ToString()));
        }

        // built once per reason: the change feed names every commit's
        static readonly string[] Names = new string[(int)ChangeReason.Undo + 1];

        static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);
    }

    /// <summary>Part keys and a keyboard scope's routing keys.</summary>
    public static class PartKeys
    {
        /// <summary>The scope key of a part key: the same key, or <see cref="ScopeKeys.None"/> for Space (a scope has no Space).</summary>
        public static ScopeKeys ToScopeKeys(PartKey key)
        {
            switch (key)
            {
                case PartKey.Left: return ScopeKeys.Left;
                case PartKey.Right: return ScopeKeys.Right;
                case PartKey.Up: return ScopeKeys.Up;
                case PartKey.Down: return ScopeKeys.Down;
                case PartKey.Home: return ScopeKeys.Home;
                case PartKey.End: return ScopeKeys.End;
                case PartKey.PageUp: return ScopeKeys.PageUp;
                case PartKey.PageDown: return ScopeKeys.PageDown;
                case PartKey.Enter: return ScopeKeys.Enter;
                case PartKey.Escape: return ScopeKeys.Escape;
                case PartKey.Tab: return ScopeKeys.Tab;
                case PartKey.Backspace: return ScopeKeys.Backspace;
                default: return ScopeKeys.None;
            }
        }
    }

    /// <summary>The common <see cref="CloseReason"/> to and from each widget's older close enum.</summary>
    public static class CloseReasons
    {
        public static CloseReason From(PopupDismiss d)
        {
            switch (d)
            {
                case PopupDismiss.OutsidePress: return CloseReason.OutsidePress;
                case PopupDismiss.Escape: return CloseReason.Escape;
                case PopupDismiss.OwnerClosed: return CloseReason.OwnerClosed;
                case PopupDismiss.SceneChange: return CloseReason.SceneChange;
                case PopupDismiss.ParentClosed: return CloseReason.ParentClosed;
                default: return CloseReason.Program;
            }
        }

        public static CloseReason From(MenuClose c)
        {
            switch (c)
            {
                case MenuClose.Picked: return CloseReason.Picked;
                case MenuClose.OutsidePress: return CloseReason.OutsidePress;
                case MenuClose.PointerLeft: return CloseReason.PointerLeft;
                case MenuClose.KeyPress: return CloseReason.KeyPress;
                case MenuClose.OwnerClosed: return CloseReason.OwnerClosed;
                case MenuClose.SceneChange: return CloseReason.SceneChange;
                case MenuClose.Replaced: return CloseReason.Replaced;
                default: return CloseReason.Program;
            }
        }

        public static CloseReason From(PaletteClose c)
        {
            switch (c)
            {
                case PaletteClose.Ran: return CloseReason.Picked;
                case PaletteClose.Escape: return CloseReason.Escape;
                case PaletteClose.OutsidePress: return CloseReason.OutsidePress;
                case PaletteClose.OwnerClosed: return CloseReason.OwnerClosed;
                case PaletteClose.SceneChange: return CloseReason.SceneChange;
                default: return CloseReason.Program;
            }
        }

        /// <summary>The popup layer's reason; one it has no name for (picked, pointer left, a key, focus out, replaced) is Program.</summary>
        public static PopupDismiss ToPopupDismiss(CloseReason r)
        {
            switch (r)
            {
                case CloseReason.OutsidePress: return PopupDismiss.OutsidePress;
                case CloseReason.Escape: return PopupDismiss.Escape;
                case CloseReason.OwnerClosed: return PopupDismiss.OwnerClosed;
                case CloseReason.SceneChange: return PopupDismiss.SceneChange;
                case CloseReason.ParentClosed: return PopupDismiss.ParentClosed;
                default: return PopupDismiss.Program;
            }
        }

        /// <summary>The menu's reason; Escape is a <see cref="MenuClose.KeyPress"/>, a parent or focus out <see cref="MenuClose.Program"/>.</summary>
        public static MenuClose ToMenuClose(CloseReason r)
        {
            switch (r)
            {
                case CloseReason.Picked: return MenuClose.Picked;
                case CloseReason.OutsidePress: return MenuClose.OutsidePress;
                case CloseReason.PointerLeft: return MenuClose.PointerLeft;
                case CloseReason.Escape:
                case CloseReason.KeyPress:
                    return MenuClose.KeyPress;
                case CloseReason.OwnerClosed: return MenuClose.OwnerClosed;
                case CloseReason.SceneChange: return MenuClose.SceneChange;
                case CloseReason.Replaced: return MenuClose.Replaced;
                default: return MenuClose.Program;
            }
        }

        /// <summary>The palette's reason; Picked is <see cref="PaletteClose.Ran"/>, the ones it has no name for <see cref="PaletteClose.Program"/>.</summary>
        public static PaletteClose ToPaletteClose(CloseReason r)
        {
            switch (r)
            {
                case CloseReason.Picked: return PaletteClose.Ran;
                case CloseReason.Escape: return PaletteClose.Escape;
                case CloseReason.OutsidePress: return PaletteClose.OutsidePress;
                case CloseReason.OwnerClosed: return PaletteClose.OwnerClosed;
                case CloseReason.SceneChange: return PaletteClose.SceneChange;
                default: return PaletteClose.Program;
            }
        }
    }
}
