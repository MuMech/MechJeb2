#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// A window's own memory of the tab selected, for tabs given no getter and setter (a plain <see cref="TabPanelModel"/> with
    /// nobody else to ask). Its <see cref="Get"/> and <see cref="Set"/> are the delegates a <see cref="ChoiceModel"/> reads and writes.
    /// </summary>
    [NotAWidget("helper: the selected tab a window keeps itself when its owner gives none")]
    public sealed class TabIndex
    {
        /// <summary>The tab selected (0 until another is picked).</summary>
        public int Value;

        /// <summary>The selected tab.</summary>
        public int Get() => Value;

        /// <summary>Selects a tab.</summary>
        public void Set(int index) => Value = index;
    }

    /// <summary>
    /// One window, several pages, without Unity: the tab list (a <see cref="ChoiceModel"/> of <see cref="PartRole.Tab"/> items) and
    /// the page it shows. KodeKit's <c>Tabs</c> draws it: a panel per page, only the shown one visible.
    /// <list type="bullet">
    /// <item>The shown page is the tab list's shown entry (<see cref="Page"/>): a pick, a key, an agent's press and a change of the
    /// model's value from outside all move it, and <see cref="PageChanged"/> says so (the old and new page, the source and reason),
    /// so the view shows the new page in the same frame. A value outside the pages shows none (<see cref="Page"/> is -1).</item>
    /// <item>Picking, keys, <c>Allow</c> and <c>EnabledWhen</c> are the tab list's: see <see cref="ChoiceModel"/>.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the tab list's group and tabs, then the panel of the shown page, a region labelled by
    /// the tab that shows it (there is none while no page is shown). The panels of the other pages are not in the description: they
    /// are hidden.</item>
    /// </list>
    /// </summary>
    public sealed class TabPanelModel : IPartProps
    {
        /// <summary>The slot of the shown page's panel.</summary>
        public const int PanelSlot = 2;

        static readonly PartSlot Panel = new PartSlot("panel", PartRole.Region);

        /// <param name="tabs">The tab list; its <see cref="ChoiceModel.ItemRole"/> becomes <see cref="PartRole.Tab"/>.</param>
        public TabPanelModel(ChoiceModel tabs)
        {
            Tabs = tabs ?? throw new ArgumentNullException(nameof(tabs));
            tabs.ItemRole = PartRole.Tab;
        }

        /// <summary>The tab list (the pick, the keys, the highlight).</summary>
        public ChoiceModel Tabs { get; }

        /// <summary>How many pages there are.</summary>
        public int PageCount => Tabs.Count;

        /// <summary>The page shown (the tab list's shown entry); -1 when the model's value is not a page.</summary>
        public int Page => Tabs.Shown;

        /// <summary>Whether page <paramref name="i"/> is the one shown.</summary>
        public bool IsShown(int i) => Tabs.IsOn(i);

        /// <summary>Pulls the model's value; true when the shown page changed (<see cref="PageChanged"/> fired).</summary>
        public bool Sync() => Tabs.Sync();

        /// <summary>The shown page changed: the old and new page (-1: none), and the pick's source and reason.</summary>
        public event Action<ValueChange<int>> PageChanged
        {
            add => Tabs.ValueChanged += value;
            remove => Tabs.ValueChanged -= value;
        }

        /// <summary>Shows page <paramref name="page"/>, as a pick of its tab (see <see cref="ChoiceModel.Select(int, ChangeSource)"/>).</summary>
        public bool Show(int page, ChangeSource source) => Tabs.Select(page, source);

        /// <summary>What the tabs are called (the tab list's label).</summary>
        public string Label
        {
            get => Tabs.Label;
            set => Tabs.Label = value;
        }

        /// <summary>The tab list's group, its tabs and the shown page's panel (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the tab list's two slots, then the panel (slot 2) ----

        /// <summary>The tab list's version: a page changes only when its shown entry does.</summary>
        public int PartsVersion => Tabs.PartsVersion;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => Tabs.PartsChanged += value;
            remove => Tabs.PartsChanged -= value;
        }

        /// <summary>Three: the group, the tabs and the panel.</summary>
        public int SlotCount => 3;

        /// <summary>Slots 0 and 1 are the tab list's, <see cref="PanelSlot"/> the panel.</summary>
        public PartSlot Slot(int slot) => slot == PanelSlot ? Panel : Tabs.Slot(slot);

        /// <summary>The panel is there while a page is shown.</summary>
        public int ItemCount(int slot) => slot == PanelSlot ? (Page >= 0 ? 1 : 0) : Tabs.ItemCount(slot);

        /// <summary>The tab list's flags; the panel has none.</summary>
        public PartFlags Flags(int slot, int item) => slot == PanelSlot ? PartFlags.None : Tabs.Flags(slot, item);

        /// <summary>The panel is labelled by the tab that shows it.</summary>
        public string LabelOf(int slot, int item) => slot == PanelSlot ? Tabs.LabelOf(ChoiceModel.ItemSlot, Page) : Tabs.LabelOf(slot, item);

        /// <summary>A press on a tab shows its page; the panel takes none.</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot != PanelSlot && Tabs.Press(slot, item, source);

        /// <summary>Tabs have no hover behaviour: false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A key on a tab is the tab list's (arrows move and show a page); the panel takes none.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => slot != PanelSlot && Tabs.Key(slot, item, key, source);
    }
}
