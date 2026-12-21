#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// A split button, without Unity: a main action next to an arrow that opens a menu of the other actions. KodeKit's <c>SplitButton</c>
    /// draws it as two joined cells.
    /// <list type="bullet">
    /// <item>The main part (<see cref="Button"/>, a <see cref="ButtonModel"/>) runs the default entry's action, and is labelled with the
    /// entry's label. It is disabled while the default entry can't be picked.</item>
    /// <item>The arrow (<see cref="Menu"/>, a <see cref="MenuModel"/> over the entries, opened by <see cref="OpenMenu"/> or
    /// <see cref="ToggleMenu"/>) lists every entry: a pick runs it as any menu entry does, and the menu closes. As a menu bar's, it
    /// doesn't close when the pointer leaves it (no leave delay): a press outside, a key or a pick closes it, so a menu read with the
    /// pointer still on the arrow, or opened by the agent bridge, stays.</item>
    /// <item>With <see cref="RemembersLast"/> (off by default) the entry picked from the menu becomes the default
    /// (<see cref="DefaultChanged"/>); the main part's own press changes nothing. Without it the default stays the entry given at
    /// construction (<see cref="SetDefault"/> moves it).</item>
    /// <item>The default is always an action entry; a captions-only list has none, and the main part is disabled.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): <c>button</c> (the main part: Disabled) and <c>arrow</c> (Expanded while the menu is
    /// open).</item>
    /// </list>
    /// </summary>
    public sealed class SplitButtonModel : IPartProps
    {
        private readonly List<MenuEntry> entries = new List<MenuEntry>();
        private readonly PartsClock clock = new PartsClock();
        private int defaultIndex = -1;

        /// <param name="items">The entries of the menu (actions, captions, separators); the main part runs the default action.</param>
        /// <param name="defaultIndex">The index of the default entry (an invalid one, or not an action: the first action entry).</param>
        public SplitButtonModel(IEnumerable<MenuEntry> items, int defaultIndex = 0)
        {
            if (items != null)
                foreach (MenuEntry e in items)
                    if (e != null) entries.Add(e);
            this.defaultIndex = ValidDefault(defaultIndex);
            Button = new ButtonModel(RunDefault, () => DefaultEntry != null && DefaultEntry.IsEnabled(), () => DefaultEntry?.Label);
            Menu = new MenuModel { LeaveDelay = double.PositiveInfinity };
            Menu.EntryPicked += i =>
            {
                if (RemembersLast) SetDefault(i);
            };
            Menu.OpenChanged += c => clock.Bump();
        }

        /// <summary>What the split button is called when its default has no label.</summary>
        public string Label { get; set; }

        /// <summary>The main part's button model: its click runs the default entry.</summary>
        public ButtonModel Button { get; }

        /// <summary>The arrow's menu over the entries.</summary>
        public MenuModel Menu { get; }

        /// <summary>The arrow's label for a description (a view gives the localized text).</summary>
        public string ArrowLabel { get; set; } = "More actions";

        /// <summary>The time (seconds, any steady clock) the menu is opened at (its grace path's timing); a view sets it once.</summary>
        public Func<double> Clock { get; set; } = () => 0;

        /// <summary>Whether the entry picked from the menu becomes the default.</summary>
        public bool RemembersLast { get; set; }

        /// <summary>The entries, as given.</summary>
        public IReadOnlyList<MenuEntry> Entries => entries;

        /// <summary>The default entry's index (-1: no action entry).</summary>
        public int DefaultIndex => defaultIndex;

        /// <summary>The default entry (null: none).</summary>
        public MenuEntry DefaultEntry => defaultIndex >= 0 ? entries[defaultIndex] : null;

        /// <summary>The default changed (the new index).</summary>
        public event Action<int> DefaultChanged;

        private int ValidDefault(int index)
        {
            if (index >= 0 && index < entries.Count && entries[index].Kind == MenuEntryKind.Action) return index;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Kind == MenuEntryKind.Action) return i;
            return -1;
        }

        /// <summary>Makes entry <paramref name="index"/> the default; false when it is no action entry or already the default.</summary>
        public bool SetDefault(int index)
        {
            if (index < 0 || index >= entries.Count || entries[index].Kind != MenuEntryKind.Action || index == defaultIndex) return false;
            defaultIndex = index;
            clock.Bump();
            DefaultChanged?.Invoke(index);
            return true;
        }

        // the main part's click: the default entry's action, under the click's source
        private void RunDefault()
        {
            MenuEntry e = DefaultEntry;
            if (e != null && e.IsEnabled()) e.Run(Button.LastSource);
        }

        /// <summary>The main part's click (the default entry's action); false while it is disabled.</summary>
        public bool PressMain(ChangeSource source) => Button.Press(0, 0, source);

        /// <summary>Opens the arrow's menu; false when it is open already or holds nothing to pick.</summary>
        public bool OpenMenu(ChangeSource source) => Menu.Open(this, entries, Clock(), source);

        /// <summary>Opens the menu, or closes it when it is open (<see cref="CloseReason.Program"/>: the arrow's own press).</summary>
        public bool ToggleMenu(ChangeSource source)
        {
            if (!Menu.IsOpen) return OpenMenu(source);
            Menu.Close(CloseReason.Program, source);
            return true;
        }

        /// <summary>The main part and the arrow (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props ----

        /// <summary>The slot of the main part.</summary>
        public const int ButtonSlot = 0;

        /// <summary>The slot of the arrow.</summary>
        public const int ArrowSlot = 1;

        private static readonly PartSlot[] Slots = { new PartSlot("button", PartRole.Button, style: StyleParts.Button), new PartSlot("arrow", PartRole.Button, style: StyleParts.Button) };

        /// <summary>Moves when the menu opens or closes or the default changes.</summary>
        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => 2;

        public PartSlot Slot(int slot) => Slots[slot];

        public int ItemCount(int slot) => 1;

        /// <summary>The main part: Disabled while the default can't be picked. The arrow: Expanded while its menu is open.</summary>
        public PartFlags Flags(int slot, int item) =>
            slot == ButtonSlot
                ? PartProps.If(!Button.Enabled, PartFlags.Disabled)
                : PartProps.If(Menu.IsOpen, PartFlags.Expanded);

        public string LabelOf(int slot, int item) => slot == ButtonSlot ? (Button.Label ?? Label) : ArrowLabel;

        /// <summary>A click on the main part runs the default; on the arrow it opens or closes the menu.</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == ButtonSlot ? PressMain(source) : ToggleMenu(source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
