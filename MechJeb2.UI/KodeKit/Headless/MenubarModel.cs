#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// A menu bar, without Unity: triggers in a row (File, Edit, View), each owning a <see cref="MenuModel"/> that its press opens under
    /// it. KodeKit's <c>Menubar</c> draws the row and the open menu.
    /// <list type="bullet">
    /// <item><see cref="AddMenu"/> adds a trigger with the entries its menu lists, built each time it opens (so a check mark or an enabled
    /// state is the menu's as it opens). A press on a trigger (<see cref="Open"/>) opens its menu and closes the one open
    /// (<see cref="MenuClose.Replaced"/>); a press on the trigger whose menu is open closes it.</item>
    /// <item>While a menu is open, the pointer resting on another trigger moves the menu there (<see cref="HoverTrigger"/>); with none open
    /// a hover does nothing.</item>
    /// <item>A trigger with no menu entry to pick, or one that is disabled (<see cref="AddMenu"/>'s enabled function), opens nothing.</item>
    /// <item>Each menu closes as any menu does (<see cref="MenuModel"/>): a pick, a press outside, a key, its owner, a scene change.
    /// The pointer resting on the bar or away from its menu never closes it (the menu's leave delay is off): a menu bar stays open
    /// until something is pressed. Escape reaches it through the popup layer (<see cref="Close"/>); no arrow key moves between triggers
    /// or into a menu (the bar is pointer only, as the context menu: its arrows would be KSP's camera keys while the window is only
    /// hovered).</item>
    /// <item>Its parts (<see cref="IPartProps"/>): <c>menubar</c> (a group) and <c>trigger.i</c> (a button each: Expanded while its menu
    /// is open, Disabled while it can't open).</item>
    /// </list>
    /// </summary>
    public sealed class MenubarModel : IPartProps
    {
        private sealed class Trigger
        {
            public string Label;
            public Func<IEnumerable<MenuEntry>> Entries;
            public Func<bool> Enabled;
            public MenuModel Menu;
        }

        private readonly List<Trigger> triggers = new List<Trigger>();
        private readonly PartsClock clock = new PartsClock();
        private int open = -1;

        /// <summary>What the bar is called, as shown.</summary>
        public string Label { get; set; }

        /// <summary>The time (seconds, any steady clock) a menu opens at; a view sets it once.</summary>
        public Func<double> Clock { get; set; } = () => 0;

        public int Count => triggers.Count;

        /// <summary>The index of the trigger whose menu is open (-1: none).</summary>
        public int OpenIndex => open >= 0 && triggers[open].Menu.IsOpen ? open : -1;

        /// <summary>The open menu (null: none).</summary>
        public MenuModel OpenMenu => OpenIndex >= 0 ? triggers[open].Menu : null;

        /// <summary>The trigger's menu model (it holds the entries only while open).</summary>
        public MenuModel MenuAt(int index) => triggers[index].Menu;

        /// <summary>The trigger's label.</summary>
        public string TriggerLabel(int index) => triggers[index].Label;

        /// <summary>A trigger opened a menu, or one closed (the trigger's index, whether it opened).</summary>
        public event Action<int, bool> MenuChanged;

        /// <summary>
        /// Adds a trigger labelled <paramref name="label"/> (a text or a '#key', localized by the host) whose menu lists the entries
        /// <paramref name="entries"/> gives each time it opens; <paramref name="enabled"/> (null: always) says whether it can open now.
        /// Returns its index.
        /// </summary>
        public int AddMenu(string label, Func<IEnumerable<MenuEntry>> entries, Func<bool> enabled = null)
        {
            int index = triggers.Count;
            var t = new Trigger
            {
                Label = label, Entries = entries ?? throw new ArgumentNullException(nameof(entries)), Enabled = enabled,
                Menu = new MenuModel { Label = label, LeaveDelay = double.PositiveInfinity }
            };
            t.Menu.OpenChanged += c =>
            {
                clock.Bump();
                MenuChanged?.Invoke(index, c.Open);
            };
            triggers.Add(t);
            clock.Bump();
            return index;
        }

        private bool CanOpen(int index) => index >= 0 && index < triggers.Count && (triggers[index].Enabled == null || triggers[index].Enabled());

        /// <summary>Opens the menu of trigger <paramref name="index"/>, closing the one open. False when it can't open or is open already.</summary>
        public bool Open(int index, ChangeSource source)
        {
            if (!CanOpen(index) || OpenIndex == index) return false;
            Trigger t = triggers[index];
            MenuModel old = OpenMenu;
            int was = open;
            // the open index is the new one's while its events run
            open = index;
            if (!t.Menu.Open(t, t.Entries(), Clock(), source))
            {
                open = was;
                return false;
            }
            // the menu that was open gives way (it is told it was replaced)
            old?.Close(CloseReason.Replaced, source);
            return true;
        }

        /// <summary>The pointer rests on trigger <paramref name="index"/>: while another trigger's menu is open, the menu moves there. True when it moved.</summary>
        public bool HoverTrigger(int index, ChangeSource source) => OpenIndex >= 0 && OpenIndex != index && Open(index, source);

        /// <summary>Opens the trigger's menu, or closes it when it is open (the trigger's own press).</summary>
        public bool Toggle(int index, ChangeSource source)
        {
            if (OpenIndex == index && index >= 0)
            {
                Close(CloseReason.Program, source);
                return true;
            }
            return Open(index, source);
        }

        /// <summary>Closes the open menu with <paramref name="reason"/> (an Escape from the popup layer, an outside press); false when none is open.</summary>
        public bool Close(CloseReason reason, ChangeSource source)
        {
            MenuModel m = OpenMenu;
            if (m == null) return false;
            m.Close(reason, source);
            return true;
        }

        /// <summary>The bar and its triggers (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props ----

        /// <summary>The slot of the triggers.</summary>
        public const int TriggerSlot = 1;

        private static readonly PartSlot BarPart = new PartSlot("menubar", PartRole.Group);
        private PartSlot triggerSlot;

        private PartSlot TriggerPart =>
            triggerSlot ?? (triggerSlot = new PartSlot("trigger", PartRole.Button, true, style: StyleParts.MenuEntry));

        /// <summary>Moves when a trigger is added or a menu opens or closes.</summary>
        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => 2;

        public PartSlot Slot(int slot) => slot == 0 ? BarPart : TriggerPart;

        public int ItemCount(int slot) => slot == 0 ? 1 : triggers.Count;

        /// <summary>A trigger: Expanded while its menu is open, Disabled while it can't open (asked live).</summary>
        public PartFlags Flags(int slot, int item)
        {
            if (slot == 0 || item < 0 || item >= triggers.Count) return PartFlags.None;
            return PartProps.If(triggers[item].Menu.IsOpen, PartFlags.Expanded) | PartProps.If(!CanOpen(item), PartFlags.Disabled);
        }

        public string LabelOf(int slot, int item) => slot == 0 ? Label : item >= 0 && item < triggers.Count ? triggers[item].Label : null;

        /// <summary>A click on a trigger opens its menu or closes it (<see cref="Toggle"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == TriggerSlot && Toggle(item, source);

        /// <summary>The pointer entering a trigger moves an open menu there (<see cref="HoverTrigger"/>).</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => slot == TriggerSlot && inside && HoverTrigger(item, source);

        /// <summary>The bar takes no key: it is pointer only.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
