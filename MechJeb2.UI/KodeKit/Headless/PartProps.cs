#nullable disable
using System;
using System.Collections.Generic;

// ui-sdk's part props: one declaration per part that the pixels, the pattern checks and the agent bridge all read. No Unity here
// (see ChoiceModel.cs).
namespace KodeKit.Headless
{
    /// <summary>
    /// One slot of a model's anatomy (ui-sdk's <c>root</c>, <c>trigger</c>, <c>item</c>): its name, role, whether it takes the
    /// keyboard, the keys it handles, and whether it is repeated (items, rows, entries). Made once per model, never per frame.
    /// <list type="bullet">
    /// <item>A part's name is <see cref="Name"/>, or <see cref="Name"/> + "." + its index for a repeated slot; a slot whose parts are
    /// named otherwise (a palette's command ids, a menu's <c>entry0</c>) gives <see cref="NameOf"/>.</item>
    /// <item><see cref="RoleOf"/> and <see cref="KeysOf"/> give a part of a mixed slot its own (a drop-down's headers among its
    /// options, a dialog's input among its buttons); they are read only by a description.</item>
    /// <item><see cref="Style"/> is the style part (<see cref="StyleParts"/>) KodeKit's own widget paints the slot's parts with: the one
    /// name the skin's rules, the agent bridge and the tests share (ui-sdk's <c>data-slot</c>). Null for a slot no styled part paints
    /// (a group, a region, a viewport). A new part is named <c>&lt;model kind&gt;-&lt;slot&gt;</c>.</item>
    /// </list>
    /// </summary>
    [NotAWidget("data: one slot of a model's part props")]
    public sealed class PartSlot
    {
        static readonly PartKey[] NoKeys = new PartKey[0];

        public PartSlot(string name, PartRole role, bool repeated = false, bool focusable = false, PartKey[] keys = null,
            Func<int, string> nameOf = null, Func<int, PartRole> roleOf = null, Func<int, IReadOnlyList<PartKey>> keysOf = null,
            string style = null)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Role = role;
            Repeated = repeated;
            Focusable = focusable;
            Keys = keys ?? NoKeys;
            NameOf = nameOf;
            RoleOf = roleOf;
            KeysOf = keysOf;
            Style = style;
        }

        public string Name { get; }

        /// <summary>The style part the slot's parts are painted with (a <see cref="StyleParts"/> name); null: none.</summary>
        public string Style { get; }
        public PartRole Role { get; }
        public bool Repeated { get; }
        public bool Focusable { get; }
        public IReadOnlyList<PartKey> Keys { get; private set; }

        /// <summary>When given, the name of the part at an index (it allocates: for a description only).</summary>
        public Func<int, string> NameOf { get; }

        /// <summary>When given, the role of the part at an index.</summary>
        public Func<int, PartRole> RoleOf { get; }

        /// <summary>When given, the keys of the part at an index.</summary>
        public Func<int, IReadOnlyList<PartKey>> KeysOf { get; }

        /// <summary>
        /// <paramref name="shared"/> painted with <paramref name="style"/> instead (a model whose view picks the look of a slot: a
        /// choice's tabs or pills): <paramref name="shared"/> itself when the style is its own, else a copy kept in
        /// <paramref name="cache"/>, made again only when the shared slot or the style changes (never per frame).
        /// </summary>
        public static PartSlot Restyled(ref PartSlot cache, PartSlot shared, string style)
        {
            if (style == shared.Style) return shared;
            if (cache == null || cache.Style != style || cache.source != shared)
                cache = new PartSlot(shared.Name, shared.Role, shared.Repeated, shared.Focusable, null, shared.NameOf, shared.RoleOf, shared.KeysOf, style)
                {
                    Keys = shared.Keys, source = shared
                };
            return cache;
        }

        // the shared slot a restyled copy was made from
        PartSlot source;

        /// <summary>The name of the part at <paramref name="item"/> (allocates for a repeated slot).</summary>
        public string PartName(int item) => NameOf != null ? NameOf(item) : Repeated ? Name + "." + item : Name;
    }

    /// <summary>
    /// A model whose parts are declared once, slot by slot (ui-sdk's <c>getXProps</c>): the flags of each part, its label, and its
    /// intents (a press, a hover, a key). KodeKit's <c>PartBinder</c> paints the flags onto the parts' styled parts and Selectables
    /// and wires the intents; <see cref="IDescribeParts.Describe"/> is derived from the same flags (<see cref="PartProps.Describe"/>),
    /// and so is the agent bridge's <c>enabled</c> (<see cref="PartProps.RootFlags"/>).
    /// <list type="bullet">
    /// <item>Slot 0 is the root (the control itself, one part).</item>
    /// <item><see cref="Flags"/>, <see cref="ItemCount"/> and <see cref="LabelOf"/> allocate nothing: a binder reads them on every
    /// change. A label is a string the model holds.</item>
    /// <item><see cref="PartsVersion"/> moves, and <see cref="PartsChanged"/> fires, whenever a part's flags or a slot's count may have
    /// changed: by an intent, by the model's sync (a value or an enabled state seen changing), never every frame. Two models read a
    /// flag live and say so in their summary: <c>ButtonModel</c>'s Disabled (it has no sync) and <c>MenuModel</c>'s entries'
    /// Disabled and On (bumped at open and close only). A binder that paints those flags reads them itself.</item>
    /// <item>An intent on a part that can't take it (out of range, disabled) does nothing and returns false.</item>
    /// </list>
    /// </summary>
    public interface IPartProps : IDescribeParts
    {
        /// <summary>Moves whenever a part's flags or a slot's count may have changed.</summary>
        int PartsVersion { get; }

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        event Action PartsChanged;

        int SlotCount { get; }

        PartSlot Slot(int slot);

        /// <summary>The parts of <paramref name="slot"/> now: 1 for a single part, 0 for a part not shown now.</summary>
        int ItemCount(int slot);

        PartFlags Flags(int slot, int item);

        string LabelOf(int slot, int item);

        /// <summary>The part's click. True when it acted.</summary>
        bool Press(int slot, int item, ChangeSource source);

        /// <summary>The pointer entered (<paramref name="inside"/>) or left the part. True when the model reacted (most don't).</summary>
        bool Hover(int slot, int item, bool inside, ChangeSource source);

        /// <summary>A key on the part. True when it handled it.</summary>
        bool Key(int slot, int item, PartKey key, ChangeSource source);
    }

    /// <summary>What every <see cref="IPartProps"/> model shares (net48 and Unity's Mono have no runtime support for default interface members).</summary>
    public static class PartProps
    {
        /// <summary>Appends <paramref name="m"/>'s parts, slot by slot (it allocates: for tests, an agent or an accessibility tree).</summary>
        public static void Describe(IPartProps m, List<PartDescription> into)
        {
            for (int s = 0; s < m.SlotCount; s++)
            {
                PartSlot slot = m.Slot(s);
                int n = m.ItemCount(s);
                for (int i = 0; i < n; i++)
                    into.Add(new PartDescription
                    {
                        Name = slot.PartName(i),
                        Role = slot.RoleOf != null ? slot.RoleOf(i) : slot.Role,
                        Label = m.LabelOf(s, i),
                        Flags = m.Flags(s, i),
                        Focusable = slot.Focusable,
                        Keys = slot.KeysOf != null ? slot.KeysOf(i) : slot.Keys,
                        Style = slot.Style
                    });
            }
        }

        /// <summary>The root part's flags (slot 0, item 0): the control's own state (Disabled, Expanded).</summary>
        public static PartFlags RootFlags(IPartProps m) => m.ItemCount(0) > 0 ? m.Flags(0, 0) : PartFlags.None;

        /// <summary>Whether the control can be used now: its root is not Disabled.</summary>
        public static bool Enabled(IPartProps m) => (RootFlags(m) & PartFlags.Disabled) == 0;

        /// <summary>The flags of an on/off state, for a model's <see cref="IPartProps.Flags"/>.</summary>
        public static PartFlags If(bool on, PartFlags f) => on ? f : PartFlags.None;
    }

    /// <summary>
    /// A model's <see cref="IPartProps.PartsVersion"/>: <see cref="Touch"/> takes a stamp of the state its flags are made of and moves
    /// the version (raising <see cref="Changed"/>) when the stamp differs from the last one.
    /// </summary>
    [NotAWidget("helper: the parts version an IPartProps model keeps")]
    public sealed class PartsClock
    {
        int stamp;
        bool stamped;

        public int Version { get; private set; }

        public event Action Changed;

        /// <summary>Moves the version when <paramref name="state"/> differs from the last stamp. True when it moved.</summary>
        public bool Touch(int state)
        {
            if (stamped && state == stamp) return false;
            bool first = !stamped;
            stamp = state;
            stamped = true;
            if (first) return false;
            Bump();
            return true;
        }

        /// <summary>Moves the version whatever the state (a change no stamp shows: a new list of rows).</summary>
        public void Bump()
        {
            Version++;
            Changed?.Invoke();
        }

        /// <summary>A stamp of several state values, for <see cref="Touch"/>.</summary>
        public static int Mix(int h, int v)
        {
            unchecked
            {
                return h * 397 ^ v;
            }
        }
    }
}
