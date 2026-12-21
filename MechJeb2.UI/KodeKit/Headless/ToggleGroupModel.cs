#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// A group of toggle buttons (ui-sdk's toggle group), without Unity: the behaviour of KodeKit's <c>ToggleGroup</c>, drawn as a
    /// joined bar or as chips. The items are numbered 0 to <see cref="Count"/> - 1 and the group's value is a <see cref="SelectionSet{TKey}"/>
    /// of the numbers that are on.
    /// <list type="bullet">
    /// <item>Single (the default): at most one item is on, and a press on another item turns it on and the first off in one change.
    /// With <see cref="Deselectable"/> a press on the item that is on turns it off; without it the press changes nothing.</item>
    /// <item><see cref="Multiple"/>: any number of items are on, and a press turns that item to the other state.</item>
    /// <item><see cref="Set"/> replaces the whole selection with the keys it is given (single: the first key that is an item); an
    /// item outside 0 to <see cref="Count"/> - 1 is ignored. <see cref="Toggle"/> and <see cref="Set"/> each raise
    /// <see cref="ValueChanged"/> once, with the source and reason that were asked for (ItemPress for a press, Enter for a key), and
    /// nothing when the selection stays as it was. A change made to the <see cref="Selection"/> from outside raises it too.</item>
    /// <item>The value is the host's to mirror: it listens to <see cref="ValueChanged"/> (the group makes no commit of its own), or hands
    /// in a selection it already holds.</item>
    /// <item>Keys (model only: the bridge and the tests; a view routes none, so the arrows stay KSP's camera keys): Left/Right move the
    /// roving highlight (<see cref="ListNav"/>; <see cref="Loop"/> wraps them), Home/End jump; with <see cref="Columns"/> the group is a
    /// grid and Up/Down move by row (<see cref="GridNav"/>, no wrap). Space and Enter toggle the highlighted item. A move never
    /// toggles. The highlight starts on the first item that is on, or the first item.</item>
    /// <item>While <see cref="Enabled"/> is false (<see cref="EnabledWhen"/>), presses and keys do nothing.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the group (Disabled while disabled) and one item per entry (On: it is on;
    /// Highlighted: the one the keys act on, from a key until a press, a <see cref="Set"/> or a change from outside hides the cursor;
    /// Disabled with the group). An item is a button that is On (a toggle button, as a chip
    /// is: a single group may have none on, which a radio group may not); a press on an item toggles it.</item>
    /// <item>A key or a press allocates nothing once the selection's key list has grown to the items' count.</item>
    /// </list>
    /// </summary>
    public sealed class ToggleGroupModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: toggles, its items as the items and the ones on as the value; select an item (it turns over, as a press),
        // set the items that are on (names or "#n", separated by commas) ----

        string IAgentControl.Kind(CommitTarget target) => "toggles";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "toggles";
            into.Label = Label;
            into.Items = ItemLabels;
            into.Value = NamesText;
            into.Actions = AgentControl.SelectAndSetActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            switch (action)
            {
                case "set":
                    refusal = SetNames(string.Join(",", args), source) ? null : "set takes item names or \"#n\" of this group, separated by commas";
                    return true;
                case "select":
                    refusal = AgentControl.Pick(ItemLabels, -1, args, out int k) ?? AgentControl.Refused(Press(ItemSlot, k, source));
                    return true;
                default:
                    return false;
            }
        }

        readonly Func<int> count;
        readonly ListNav nav;
        readonly GridNav grid;
        bool batching, dirty, multiple, deselectable;
        int columns;

        /// <param name="count">The items now.</param>
        /// <param name="selection">The selection the group shows (null: its own, over the items 0 to count - 1).</param>
        public ToggleGroupModel(Func<int> count, SelectionSet<int> selection = null)
        {
            this.count = count ?? throw new ArgumentNullException(nameof(count));
            Selection = selection ?? new SelectionSet<int>(() => Count, i => i);
            nav = new ListNav(() => Count);
            grid = new GridNav(() => Count, () => columns);
            nav.HighlightChanged += _ => Touch();
            Selection.Changed += OnSelectionChanged;
            Touch();
        }

        /// <param name="count">The items (fixed).</param>
        public ToggleGroupModel(int count, SelectionSet<int> selection = null)
            : this(Fixed(count), selection)
        {
        }

        static Func<int> Fixed(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            return () => count;
        }

        /// <summary>The items that are on, as numbers.</summary>
        public SelectionSet<int> Selection { get; }

        /// <summary>The items now (never below 0).</summary>
        public int Count => Math.Max(0, count());

        /// <summary>What the group is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The items' texts, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string[] ItemLabels { get; set; }

        /// <summary>Several items can be on at once. Set it before the group is used: turning it off keeps only the first item that is on.</summary>
        public bool Multiple
        {
            get => multiple;
            set
            {
                if (multiple == value) return;
                multiple = value;
                if (!value) KeepOne(ChangeSource.Program);
                Touch();
            }
        }

        /// <summary>Single groups only: a press on the item that is on turns it off.</summary>
        public bool Deselectable
        {
            get => deselectable;
            set => deselectable = value;
        }

        /// <summary>A move of the highlight wraps at the ends of a row of items (not in a grid).</summary>
        public bool Loop
        {
            get => nav.Wrap;
            set => nav.Wrap = value;
        }

        /// <summary>The items' columns when they are drawn as a grid, 0 for one row (the default); see <see cref="GridNav"/>.</summary>
        public int Columns
        {
            get => columns;
            set => columns = Math.Max(0, value);
        }

        /// <summary>When set, the group can be used only while it returns true (an autopilot owns the setting): every verb refuses.</summary>
        public Func<bool> EnabledWhen;

        /// <summary>Whether the group can be used now (<see cref="EnabledWhen"/>; always without it).</summary>
        public bool Enabled => EnabledWhen == null || EnabledWhen();

        /// <summary>The source of the last change.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The reason of the last change: ItemPress for <see cref="Toggle"/> and <see cref="Set"/>, Enter for Space or Enter.</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>Bumped at every change of the selection (the selection's own version).</summary>
        public int Version => Selection.Version;

        /// <summary>The selection changed (once for a press or a <see cref="Set"/>, whatever number of items it turned).</summary>
        public event Action ValueChanged;

        /// <summary>Whether item <paramref name="item"/> is on.</summary>
        public bool IsOn(int item) => Selection.IsSelected(item);

        /// <summary>The item the keys act on (-1: none).</summary>
        public int Highlight => nav.Highlight;

        /// <summary>
        /// Whether the keys' cursor is drawn (the <see cref="Highlight"/> item is Highlighted): from a key on the group until a press, a
        /// <see cref="Set"/> or a change made to the <see cref="Selection"/> from outside hides it. <see cref="Highlight"/> stays where it is.
        /// </summary>
        public bool CursorShown { get; private set; }

        void ShowCursor(bool shown)
        {
            if (CursorShown == shown) return;
            CursorShown = shown;
            Touch();
        }

        /// <summary>
        /// Turns <paramref name="item"/> on or off as the group's rules say (see the summary). True when the selection changed; false
        /// outside the items, while disabled, or when the press changes nothing.
        /// </summary>
        public bool Toggle(int item, ChangeSource source) => Toggle(item, source, ChangeReason.ItemPress);

        bool Toggle(int item, ChangeSource source, ChangeReason reason)
        {
            if (item < 0 || item >= Count) return false;
            // a press hides the keys' cursor; Space or Enter keeps it
            if (reason == ChangeReason.ItemPress) ShowCursor(false);
            if (!Enabled) return false;
            bool on = IsOn(item);
            if (!multiple && on && !deselectable) return false;
            int before = Begin(source, reason);
            try
            {
                // the change is heard inside the reason's scope: a host that mirrors it into a commit target records the reason
                using (CommitPath.Because(reason))
                {
                    if (multiple) Selection.Set(item, !on, source);
                    else if (on) Selection.Set(item, false, source);
                    else
                    {
                        // the other item goes off and this one on, as one change
                        Selection.Clear(source);
                        Selection.Set(item, true, source);
                    }
                    batching = false;
                    return Finish(before, item);
                }
            }
            finally
            {
                batching = false;
            }
        }

        /// <summary>
        /// Replaces the selection with <paramref name="items"/> (single: the first that is an item). True when the selection changed;
        /// false while disabled or when it stays as it was.
        /// </summary>
        public bool Set(IReadOnlyList<int> items, ChangeSource source)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (!Enabled) return false;
            ShowCursor(false);
            int n = Count;
            var keep = new List<int>(items.Count);
            for (int i = 0; i < items.Count; i++)
                if (items[i] >= 0 && items[i] < n && !keep.Contains(items[i]) && (multiple || keep.Count == 0)) keep.Add(items[i]);
            int before = Begin(source, ChangeReason.ItemPress);
            try
            {
                using (CommitPath.Because(ChangeReason.ItemPress))
                {
                    // what is on and not kept goes off, then the rest comes on: what stays keeps its place in the order
                    for (int k = Selection.KeyCount - 1; k >= 0; k--)
                    {
                        int key = Selection.Keys[k];
                        if (!keep.Contains(key)) Selection.Set(key, false, source);
                    }
                    for (int i = 0; i < keep.Count; i++) Selection.Set(keep[i], true, source);
                    batching = false;
                    return Finish(before, keep.Count > 0 ? keep[0] : -1);
                }
            }
            finally
            {
                batching = false;
            }
        }

        // the changes that follow are one: the selection's events are held until Finish
        int Begin(ChangeSource source, ChangeReason reason)
        {
            LastSource = source;
            LastReason = reason;
            batching = true;
            dirty = false;
            return Selection.Version;
        }

        bool Finish(int before, int focus)
        {
            if (Selection.Version == before) return false;
            // the highlight follows the press, as a click moves a radio group's focus
            if (focus >= 0 && focus < Count) nav.Reset(focus);
            Touch();
            if (dirty) ValueChanged?.Invoke();
            return true;
        }

        void OnSelectionChanged()
        {
            if (batching)
            {
                dirty = true;
                return;
            }
            // a change made from outside: the program's, which hides the keys' cursor
            CursorShown = false;
            Touch();
            ValueChanged?.Invoke();
        }

        // single group: only the first that is on stays
        void KeepOne(ChangeSource source)
        {
            if (Selection.KeyCount <= 1) return;
            int first = Selection.Keys[0];
            for (int k = Selection.KeyCount - 1; k > 0; k--) Selection.Set(Selection.Keys[k], false, source);
            if (!IsOn(first)) Selection.Set(first, true, source);
        }

        /// <summary>
        /// A key on the group (model only): Left/Right (Up/Down with <see cref="Columns"/>) move the highlight, Home/End jump, Space and
        /// Enter toggle the highlighted item. True when the key did something; false for another key, no items or while disabled.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            int n = Count;
            if (n == 0 || !Enabled) return false;
            Place();
            int at = nav.Highlight;
            switch (key)
            {
                case PartKey.Enter:
                case PartKey.Space:
                    if (at < 0) return false;
                    ShowCursor(true);
                    Toggle(at, source, ChangeReason.Enter);
                    return true;
                case PartKey.Left:
                case PartKey.Right:
                case PartKey.Up:
                case PartKey.Down:
                case PartKey.Home:
                case PartKey.End:
                    return MoveHighlight(at, key);
                default: return false;
            }
        }

        // a key of the group's shows the cursor, also at an edge where the highlight stays (false); Up and Down in a row are not its keys
        bool MoveHighlight(int at, PartKey key)
        {
            if (columns == 0 && (key == PartKey.Up || key == PartKey.Down)) return false;
            ShowCursor(true);
            if (columns > 0) return nav.Set(grid.KeyTarget(at, key), ChangeReason.ListNavigation);
            switch (key)
            {
                case PartKey.Left: return nav.Set(nav.Target(at, -1), ChangeReason.ListNavigation);
                case PartKey.Right: return nav.Set(nav.Target(at, 1), ChangeReason.ListNavigation);
                case PartKey.Home: return nav.First();
                case PartKey.End: return nav.Last();
                default: return false;
            }
        }

        // a key starts from the first item that is on, or the first item, until a key or a press has put the highlight somewhere
        void Place()
        {
            if (nav.Highlight >= 0 && nav.Highlight < Count) return;
            int first = Selection.KeyCount > 0 ? Selection.Keys[0] : 0;
            nav.Reset(first >= 0 && first < Count ? first : 0);
            Touch();
        }

        /// <summary>The items that are on by their text (their number, "#n", where they have none), joined by ", " in the order they were turned on: what an agent reads. It allocates.</summary>
        public string NamesText
        {
            get
            {
                var parts = new List<string>();
                for (int k = 0; k < Selection.KeyCount; k++)
                {
                    int item = Selection.Keys[k];
                    if (item < 0 || item >= Count) continue;
                    parts.Add(ItemLabels != null && item < ItemLabels.Length && !string.IsNullOrEmpty(ItemLabels[item]) ? ItemLabels[item] : "#" + item);
                }
                return string.Join(", ", parts);
            }
        }

        /// <summary>
        /// Sets the items that are on from a text of item names or numbers ("#2", or the item's text, case ignored) separated by commas
        /// (an agent's "set"; an empty text turns every item off). False when a name is no item, or while disabled; true when the selection
        /// is the one asked for (changed or not).
        /// </summary>
        public bool SetNames(string text, ChangeSource source)
        {
            if (!Enabled) return false;
            var items = new List<int>();
            foreach (string part in (text ?? "").Split(','))
            {
                string name = part.Trim();
                if (name.Length == 0) continue;
                int item = -1;
                if (name[0] == '#' && int.TryParse(name.Substring(1), out int n)) item = n;
                else if (ItemLabels != null)
                    for (int i = 0; i < ItemLabels.Length && item < 0; i++)
                        if (string.Equals(ItemLabels[i], name, StringComparison.OrdinalIgnoreCase)) item = i;
                if (item < 0 || item >= Count) return false;
                items.Add(item);
            }
            Set(items, source);
            return true;
        }

        static readonly PartKey[] RowKeys ={ PartKey.Left, PartKey.Right, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Space };
        static readonly PartKey[] GridKeys = { PartKey.Left, PartKey.Right, PartKey.Up, PartKey.Down, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Space };

        /// <summary>The group and one item per entry (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the group (slot 0) and its items (slot 1) ----

        /// <summary>The slot of the items.</summary>
        public const int ItemSlot = 1;

        static readonly PartSlot GroupPart = new PartSlot("group", PartRole.Group);
        // a toggle button (a button that is On): a single group may have none on, which a radio group may not
        static readonly PartSlot RowPart = new PartSlot("item", PartRole.Button, true, true, RowKeys, style: StyleParts.Segment);
        static readonly PartSlot GridPart = new PartSlot("item", PartRole.Button, true, true, GridKeys, style: StyleParts.Segment);
        PartSlot styledItem;

        /// <summary>
        /// The style part the items are painted with (their slot's <see cref="PartSlot.Style"/>): <see cref="StyleParts.Segment"/> (a
        /// joined bar, the default) or <see cref="StyleParts.Chip"/>. Set by the view that draws them.
        /// </summary>
        public string ItemStyle { get; set; } = StyleParts.Segment;
        readonly PartsClock clock = new PartsClock();

        void Touch() => clock.Touch(Stamp());

        int Stamp() =>
            PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(Selection.Version, nav.Highlight), CursorShown ? 1 : 0),
                Enabled ? 1 : 0), multiple ? 1 : 0), Count);

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Takes a stamp of what its parts show (an item turned on, the group enabled) once a frame. True when their flags changed.</summary>
        public bool Sync() => clock.Touch(Stamp());

        public int SlotCount => 2;

        public PartSlot Slot(int slot)
        {
            if (slot == 0) return GroupPart;
            return PartSlot.Restyled(ref styledItem, columns > 0 ? GridPart : RowPart, ItemStyle);
        }

        public int ItemCount(int slot) => slot == 0 ? 1 : slot == ItemSlot ? Count : 0;

        /// <summary>
        /// The group: Disabled while disabled; an item: On when it is on, Highlighted when the keys act on it while the cursor shows
        /// (<see cref="CursorShown"/>), Disabled with the group.
        /// </summary>
        public PartFlags Flags(int slot, int item)
        {
            PartFlags disabled = PartProps.If(!Enabled, PartFlags.Disabled);
            if (slot == 0) return disabled;
            return disabled | PartProps.If(IsOn(item), PartFlags.On) | PartProps.If(CursorShown && item == Highlight, PartFlags.Highlighted);
        }

        public string LabelOf(int slot, int item) =>
            slot == 0 ? Label : ItemLabels != null && item >= 0 && item < ItemLabels.Length ? ItemLabels[item] : null;

        /// <summary>A click on an item toggles it (<see cref="Toggle"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == ItemSlot && Toggle(item, source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => Key(key, source);
    }
}
