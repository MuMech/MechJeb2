#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>How much an action of a <see cref="ToolbarModel"/> stands out (KodeKit's <c>ActionBar</c> buttons).</summary>
    public enum ToolbarEmphasis
    {
        /// <summary>A destructive action (drawn on the bar's left).</summary>
        Danger,

        /// <summary>An ordinary action.</summary>
        Normal,

        /// <summary>The main action (drawn last on the bar's right).</summary>
        Primary
    }

    /// <summary>
    /// A bar of actions at the bottom of a window, without Unity: which actions it has, how much each stands out, and for each the label,
    /// enabled state and visibility the action's own button has now. KodeKit's <c>ActionBar</c> draws it and keeps its buttons; the
    /// model adds no behaviour of its own.
    /// <list type="bullet">
    /// <item>An action is added with its <see cref="ToolbarEmphasis"/> and delegates that read what its button is now: its text, whether
    /// it is enabled, whether it is shown, and what a click does. The model holds no copy of them, so the button stays the source.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the bar (a group) and, in three slots, its <c>danger</c>, <c>normal</c> and
    /// <c>primary</c> buttons in the order they were added. A button that is hidden is not a part; one that is not enabled is
    /// Disabled.</item>
    /// <item><see cref="Press"/> clicks an enabled button through its own click path and returns false for one that is disabled or
    /// hidden. The bar takes no key and has no hover behaviour: it is not focusable.</item>
    /// <item>The buttons' state changes outside the model, so <see cref="Sync"/> (once a frame from the window's sync, for a bar made
    /// with its window) and a <see cref="Press"/> compare it with the last read; <see cref="PartsVersion"/> moves and
    /// <see cref="PartsChanged"/> is raised when it differs. Reading <see cref="PartsVersion"/> reads nothing: it is the version of
    /// the last sync. The check is a hash of the buttons' shown, enabled and label states (two states with the same hash move no
    /// version). A press runs the click under the press's source (<see cref="CommitPath.As"/>), so what the click changes reports it.</item>
    /// <item><see cref="LabelOf"/> is the button's live text.</item>
    /// </list>
    /// </summary>
    public sealed class ToolbarModel : IPartProps
    {
        sealed class Entry
        {
            public ToolbarEmphasis Emphasis;
            public Func<string> Label;
            public Func<bool> Enabled, Shown;
            public Action Click;
        }

        static readonly PartSlot[] Slots =
        {
            new PartSlot("toolbar", PartRole.Group),
            new PartSlot("danger", PartRole.Button, repeated: true, style: StyleParts.ButtonDanger),
            new PartSlot("normal", PartRole.Button, repeated: true, style: StyleParts.ButtonNormal),
            new PartSlot("primary", PartRole.Button, repeated: true, style: StyleParts.ButtonPrimary)
        };

        readonly List<Entry> actions = new List<Entry>();
        readonly PartsClock clock = new PartsClock();

        /// <summary>What the bar is called, for <see cref="IDescribeParts"/>.</summary>
        public string Label { get; set; } = "Actions";

        /// <summary>How many actions the bar has (hidden ones too).</summary>
        public int Count => actions.Count;

        /// <summary>
        /// Adds an action. <paramref name="label"/> reads its button's text, <paramref name="enabled"/> whether it can be used and
        /// <paramref name="shown"/> whether it is drawn (null: always); <paramref name="click"/> is what its button does when clicked.
        /// </summary>
        public void Add(ToolbarEmphasis emphasis, Func<string> label, Func<bool> enabled, Func<bool> shown, Action click)
        {
            actions.Add(new Entry
            {
                Emphasis = emphasis,
                Label = label ?? throw new ArgumentNullException(nameof(label)),
                Enabled = enabled ?? (() => true),
                Shown = shown ?? (() => true),
                Click = click ?? throw new ArgumentNullException(nameof(click))
            });
        }

        /// <summary>The bar and its buttons (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // the shown action of an emphasis at a position among the shown ones of that emphasis; null when there is none
        Entry At(int slot, int item)
        {
            if (slot < 1 || slot > 3 || item < 0) return null;
            var emphasis = (ToolbarEmphasis)(slot - 1);
            int n = 0;
            for (int i = 0; i < actions.Count; i++)
            {
                Entry a = actions[i];
                if (a.Emphasis != emphasis || !a.Shown()) continue;
                if (n++ == item) return a;
            }
            return null;
        }

        // ---- part props: the bar (slot 0), then the danger, normal and primary buttons ----

        /// <summary>
        /// Moves when <see cref="Sync"/> or a <see cref="Press"/> finds an action added, shown or hidden, enabled or disabled, or
        /// relabelled; reading it changes nothing.
        /// </summary>
        public int PartsVersion => clock.Version;

        /// <summary>
        /// Reads the buttons now and moves <see cref="PartsVersion"/> (raising <see cref="PartsChanged"/>) when one was added, shown,
        /// hidden, enabled, disabled or relabelled since the last read. The window calls it from its sync; it allocates nothing.
        /// True when the version moved.
        /// </summary>
        public bool Sync()
        {
            int h = PartsClock.Mix(17, actions.Count);
            for (int i = 0; i < actions.Count; i++)
            {
                Entry a = actions[i];
                h = PartsClock.Mix(h, a.Shown() ? 1 : 0);
                h = PartsClock.Mix(h, a.Enabled() ? 1 : 0);
                h = PartsClock.Mix(h, (a.Label() ?? "").GetHashCode());
            }
            return clock.Touch(h);
        }

        /// <summary>Raised when <see cref="PartsVersion"/> moves (from <see cref="Sync"/> or a press).</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Four: the bar and the three kinds of button.</summary>
        public int SlotCount => Slots.Length;

        /// <summary>Slot 0 is the bar, 1 the danger buttons, 2 the normal ones, 3 the primary ones.</summary>
        public PartSlot Slot(int slot) => Slots[slot];

        /// <summary>One bar; the shown buttons of each emphasis.</summary>
        public int ItemCount(int slot)
        {
            if (slot == 0) return 1;
            var emphasis = (ToolbarEmphasis)(slot - 1);
            int n = 0;
            for (int i = 0; i < actions.Count; i++)
                if (actions[i].Emphasis == emphasis && actions[i].Shown())
                    n++;
            return n;
        }

        /// <summary>A button is Disabled while its own control is not enabled; the bar has no flags.</summary>
        public PartFlags Flags(int slot, int item)
        {
            Entry a = At(slot, item);
            return a != null && !a.Enabled() ? PartFlags.Disabled : PartFlags.None;
        }

        /// <summary>The bar's name, or a button's text as it is shown now.</summary>
        public string LabelOf(int slot, int item) => slot == 0 ? Label : At(slot, item)?.Label();

        /// <summary>Clicks an enabled, shown button through its own click path; false for the bar, a disabled or a missing button.</summary>
        public bool Press(int slot, int item, ChangeSource source)
        {
            Entry a = At(slot, item);
            if (a == null || !a.Enabled()) return false;
            using (CommitPath.As(source)) a.Click();
            Sync();
            return true;
        }

        /// <summary>A bar has no hover behaviour: false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A bar takes no key: false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
