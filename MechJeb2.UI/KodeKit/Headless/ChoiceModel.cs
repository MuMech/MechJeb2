#nullable disable
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest, whose build would fail on
// a Unity type. Widgets' behaviour lives here and is tested without KSP; KodeKit's factories only draw it.
namespace KodeKit.Headless
{
    /// <summary>
    /// Who asked for a change (ui-sdk's change reason): a click, a key, an agent or test, the program, or an undo stack writing
    /// back a value it recorded (an undo or a redo: <see cref="UndoStack"/> records no entry for it).
    /// </summary>
    public enum ChangeSource { Pointer, Keyboard, Agent, Program, Undo }

    /// <summary>
    /// One choice out of several, without Unity: the behaviour of KodeKit's <c>Segmented</c> (joined bar, tabs, pills). The
    /// model owns the value; this pulls it with <see cref="Sync"/> (once a frame) and pushes the user's picks with
    /// <see cref="Select"/>.
    /// <list type="bullet">
    /// <item>A pick of the entry already selected still calls the setter, as a click always did: some setters act on it
    /// (the Translatron's OFF releases the throttle when picked again).</item>
    /// <item><see cref="Allow"/> can refuse a pick (an autopilot that owns the setting); a refused pick changes nothing.</item>
    /// <item>A model value outside the entries selects nothing (<see cref="Shown"/> is -1).</item>
    /// <item>The setter can take the pick's source: the commit it records then has the source <see cref="LastSource"/> shows.</item>
    /// <item><see cref="ValueChanged"/> fires whenever the shown entry changes, by a pick or by <see cref="Sync"/>, with the pick's
    /// source and reason (<see cref="ChangeReason.Programmatic"/> for a sync): the host repaints on it, so a pick shows at once. A
    /// handler that picks again raises the second change inside the first, as <see cref="ValueModel{T}"/> does: the subscribers
    /// after it hear the second change first, so a handler reads <see cref="Shown"/>.</item>
    /// <item>Keys follow a radio group: Left/Right (Up/Down for a list's options) move and wrap, Home/End jump, each move
    /// selects; Enter/Space pick the highlighted entry. The highlight starts on the shown entry.</item>
    /// <item>While <see cref="Enabled"/> is false (<see cref="EnabledWhen"/>), picks and keys do nothing.</item>
    /// <item>It is drawn as a radio group (<c>Segmented</c>), a tab list (<c>Tabs</c>: <see cref="PartRole.Tab"/>) or a list
    /// box (<c>MasterDetail</c>'s list: <see cref="PartRole.Option"/>, where nothing chosen is allowed): <see cref="ItemRole"/>
    /// says which, for <see cref="IDescribeParts"/>.</item>
    /// <item>It is also the behaviour of <c>SelectionGrid</c> (a button per entry) and <c>ArrowSelector</c> ([&lt;] entry [&gt;] over a
    /// list whose length may change: <see cref="Step"/>; its entries are not drawn one by one, so <see cref="ItemLabel"/> names them).</item>
    /// <item>With <see cref="Columns"/> the entries are a grid (<see cref="GridNav"/>): the four arrows move to the neighbouring cell
    /// with no wrap and Home/End to the row's ends, each move picking the cell it reaches. Model only: the view routes no key to it.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the group (Disabled while disabled) and one item per entry (On: shown;
    /// Highlighted: the one the keys act on, from a key until a press or a change of the model's own hides the cursor; Disabled with
    /// the group); a press on an item picks it (<see cref="Select"/>).</item>
    /// </list>
    /// </summary>
    public sealed class ChoiceModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a choice, tabs or a list (by its items' role), its entries as the items; select one (its press, as a
        // click). An arrow selector and a selection grid (<see cref="Listing"/>) are listed as cycle and grid: their entries unlisted,
        // their raw value, select by "#n" ----

        string IAgentControl.Kind(CommitTarget target) =>
            Listing == ChoiceListing.Cycle ? "cycle" : Listing == ChoiceListing.Grid ? "grid"
            : ItemRole == PartRole.Tab ? "tabs" : ItemRole == PartRole.Option ? "list" : "choice";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = ((IAgentControl)this).Kind(target);
            into.Label = Label;
            if (Listing != ChoiceListing.Entries)
            {
                into.Value = AgentControl.Text(target != null ? target.Read() : Shown);
                into.Actions = Listing == ChoiceListing.Cycle ? AgentControl.CycleActions : AgentControl.SelectActions;
                return;
            }
            into.Items = ItemLabels;
            into.Value = AgentControl.ItemText(ItemLabels, Shown);
            into.Actions = AgentControl.SelectActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            // an arrow selector's arrows, for one with no drawn button to click
            if (Listing == ChoiceListing.Cycle && (action == "next" || action == "previous"))
            {
                refusal = AgentControl.Refused(Step(action == "next" ? 1 : -1, true, source));
                return true;
            }
            if (action != "select") return false;
            string[] items = Listing != ChoiceListing.Entries ? null : ItemLabels;
            refusal = AgentControl.Pick(items, Count, args, out int k) ?? AgentControl.Refused(Press(ItemSlot, k, source));
            return true;
        }

        readonly Func<int> get;
        readonly Action<int, ChangeSource> set;

        public ChoiceModel(int count, Func<int> get, Action<int> set)
            : this(count, get, Plain(set))
        {
        }

        /// <summary>A choice whose setter also takes the pick's source (KodeKit passes a <see cref="CommitTarget{T}.Set"/>).</summary>
        public ChoiceModel(int count, Func<int> get, Action<int, ChangeSource> set)
            : this(count, null, get, set)
        {
        }

        /// <summary>
        /// A choice over a list whose length changes (an arrow selector over the maneuver nodes): <paramref name="count"/> is read
        /// whenever the entries are, so <see cref="Count"/> follows it (never below 0).
        /// </summary>
        public ChoiceModel(Func<int> count, Func<int> get, Action<int, ChangeSource> set)
            : this(0, count ?? throw new ArgumentNullException(nameof(count)), get, set)
        {
        }

        ChoiceModel(int count, Func<int> countOf, Func<int> get, Action<int, ChangeSource> set)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            this.count = count;
            this.countOf = countOf;
            this.get = get ?? throw new ArgumentNullException(nameof(get));
            this.set = set ?? throw new ArgumentNullException(nameof(set));
            // a radio group: moves wrap; the selection follows each move (Key)
            nav = new ListNav(() => Count) { Wrap = true };
            nav.HighlightChanged += r => Touch();
            grid = new GridNav(() => Count, () => columns);
            Sync();
        }

        readonly ListNav nav;
        readonly GridNav grid;
        int columns;

        /// <summary>
        /// The entries' columns when they are drawn as a grid (<c>SelectionGrid</c> with columns), 0 for a row or a column (the default).
        /// With columns, Left/Right/Up/Down move to the neighbouring cell with no wrap (<see cref="GridNav"/>: at an edge nothing moves),
        /// Home/End to the first and last cell of the highlighted row, and each move that arrives on another cell picks it. The keys
        /// are the model's, for the agent bridge and the tests; the view routes none, so the arrows stay KSP's camera keys.
        /// </summary>
        public int Columns
        {
            get => columns;
            set => columns = Math.Max(0, value);
        }

        static Action<int, ChangeSource> Plain(Action<int> set)
        {
            if (set == null) throw new ArgumentNullException(nameof(set));
            return (i, source) => set(i);
        }

        readonly int count;
        readonly Func<int> countOf;

        /// <summary>The number of entries now (fixed, or read from the count the choice was made with).</summary>
        public int Count => countOf == null ? count : Math.Max(0, countOf());

        /// <summary>What the choice is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The entries' texts, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string[] ItemLabels { get; set; }

        /// <summary>
        /// The text of an entry that <see cref="ItemLabels"/> doesn't give (null: it has none): for entries that are not drawn one by
        /// one, so their number is the only name they have (an arrow selector's "#2", the one a host's select takes). Asked once per
        /// entry, the text kept while the count stays: a <see cref="Sync"/> that sees the count change, or setting it again, asks
        /// every entry again (a list whose entries change without its count changing keeps the old names).
        /// </summary>
        public Func<int, string> ItemLabel
        {
            get => itemLabel;
            set
            {
                itemLabel = value;
                Rename(Count);
            }
        }

        Func<int, string> itemLabel;
        string[] named = new string[0];
        int namedFor = -1; // the count the names were asked for

        // forgets the names and asks the first n again
        void Rename(int n)
        {
            named = n > 0 ? new string[n] : Array.Empty<string>();
            namedFor = n;
            Fill(n);
        }

        /// <summary>
        /// How the entries are drawn, for <see cref="Describe"/>: <see cref="PartRole.Radio"/> (a segmented bar, the default),
        /// <see cref="PartRole.Tab"/> (a tab list) or <see cref="PartRole.Option"/> (a list box: its group is a
        /// <see cref="PartRole.ListBox"/>).
        /// </summary>
        public PartRole ItemRole { get; set; } = PartRole.Radio;

        /// <summary>
        /// How the agent bridge lists it: by its entries (the default: a choice, tabs or a list, by <see cref="ItemRole"/>), or by its
        /// count only, as a cycle (an arrow selector) or a grid (a selection grid): its entries unlisted, its raw value, select by "#n".
        /// </summary>
        public ChoiceListing Listing { get; set; }

        /// <summary>
        /// The style part the entries are painted with (their slot's <see cref="PartSlot.Style"/>): <see cref="StyleParts.Segment"/>
        /// (a joined bar, the default), <see cref="StyleParts.Tab"/>, <see cref="StyleParts.Pill"/>, or the view's own (a row of plain
        /// buttons: <see cref="StyleParts.Button"/>). Set by the view that draws them.
        /// </summary>
        public string ItemStyle { get; set; } = StyleParts.Segment;

        /// <summary>The entry drawn as selected, from the model's last value: -1 when that value is not an entry.</summary>
        public int Shown { get; private set; } = -1;

        /// <summary>The entry the keys act on: the shown one until a key moves it (-1: none).</summary>
        public int Highlight => nav.Highlight;

        /// <summary>
        /// Whether the keys' cursor is drawn (the <see cref="Highlight"/> entry is Highlighted): from a key on the choice until a press
        /// on an entry, or a value the model changes by itself, hides it. <see cref="Highlight"/> stays where it is either way.
        /// </summary>
        public bool CursorShown { get; private set; }

        void ShowCursor(bool shown)
        {
            if (CursorShown == shown) return;
            CursorShown = shown;
            Touch();
        }

        /// <summary>The model's value now (a getter call): the entry it holds, which may be outside the entries.</summary>
        public int Value => get();

        /// <summary>When set, asked before each pick; false refuses it.</summary>
        public Func<int, ChangeSource, bool> Allow;

        /// <summary>When set, the choice can be used only while it returns true (an autopilot owns the setting): every verb refuses.</summary>
        public Func<bool> EnabledWhen;

        /// <summary>Whether the choice can be used now (<see cref="EnabledWhen"/>; always without it).</summary>
        public bool Enabled => EnabledWhen == null || EnabledWhen();

        /// <summary>The source of the last pick that reached the setter (for an observer, ui-sdk's change source).</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>
        /// The reason of the last pick that reached the setter: ItemPress for <see cref="Select"/>, ListNavigation for a key that
        /// moves, Enter for Enter or Space.
        /// </summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>
        /// The shown entry changed, by a pick or by <see cref="Sync"/> (not raised by the constructor's first sync): the old and new
        /// shown entries (-1: none), and the pick's source and reason (Program and Programmatic for a change seen by <see cref="Sync"/>).
        /// </summary>
        public event Action<ValueChange<int>> ValueChanged;

        public bool IsOn(int i) => i == Shown;

        // a pick being made: the sync it ends with reports its source and reason
        bool picking;

        /// <summary>Pulls the model's value. True when the shown entry changed (<see cref="ValueChanged"/> fired).</summary>
        public bool Sync()
        {
            int n = Count; // one read of a count function a frame
            bool changed = Pull(n);
            if (itemLabel != null && n != namedFor) Rename(n); // allocates only when the count changes
            Touch(n);
            return changed;
        }

        bool Pull(int n)
        {
            int v = get();
            int s = v >= 0 && v < n ? v : -1;
            if (s == Shown)
            {
                // a list that got shorter leaves the highlight past its end
                if (countOf != null && Highlight >= n) nav.Reset(s);
                return false;
            }
            int old = Shown;
            Shown = s;
            if (Highlight < 0 || Highlight >= n) nav.Reset(s);
            // a value the model changed by itself hides the cursor; this takes the setter to apply a pick at once, so a key's pick
            // is seen here while picking
            if (!picking) CursorShown = false;
            ValueChanged?.Invoke(picking
                ? new ValueChange<int>(old, s, LastSource, LastReason)
                : new ValueChange<int>(old, s, ChangeSource.Program, ChangeReason.Programmatic));
            return true;
        }

        /// <summary>
        /// Picks entry <paramref name="i"/> (an item press). True when the setter ran (also for the entry already selected); false,
        /// with nothing called, outside the entries, while disabled or when <see cref="Allow"/> refuses.
        /// </summary>
        public bool Select(int i, ChangeSource source) => Select(i, source, ChangeReason.ItemPress);

        bool Select(int i, ChangeSource source, ChangeReason reason)
        {
            if (i < 0 || i >= Count) return false;
            // a press on an entry or on an arrow selector's arrow hides the keys' cursor; a key's pick keeps it
            if (reason == ChangeReason.ItemPress || reason == ChangeReason.Step) ShowCursor(false);
            if (!Enabled) return false;
            if (Allow != null && !Allow(i, source)) return false;
            nav.Reset(i);
            LastSource = source;
            LastReason = reason;
            picking = true;
            try
            {
                using (CommitPath.Because(reason))
                    set(i, source);
                Sync();
            }
            finally
            {
                picking = false;
            }
            return true;
        }

        /// <summary>
        /// Moves the pick by <paramref name="delta"/> entries from the value the model holds now (an arrow selector's [&lt;] or [&gt;],
        /// recorded with reason <see cref="ChangeReason.Step"/>, as a combo's arrows are): the held value is clamped into the entries first, then the target wraps past either end, or stops at it
        /// when <paramref name="wrap"/> is false. The setter runs even when the target is the entry already picked (a one-entry list,
        /// or the end of a clamped step), as a click on an entry does. False, with nothing called, with no entries, while disabled or
        /// when <see cref="Allow"/> refuses.
        /// </summary>
        public bool Step(int delta, bool wrap, ChangeSource source)
        {
            int n = Count;
            if (n <= 0) return false;
            int at = Math.Max(0, Math.Min(n - 1, get()));
            int to = at + delta;
            to = wrap ? ((to % n) + n) % n : Math.Max(0, Math.Min(n - 1, to));
            return Select(to, source, ChangeReason.Step);
        }

        /// <summary>
        /// A key on the choice: arrows move and wrap, Home/End jump, each move picks (ListNavigation); Enter/Space pick the
        /// highlighted entry (Enter). True when the choice handled it; false for another key, no entries, or while disabled.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source)
        {
            if (Count == 0 || !Enabled) return false;
            int at = Highlight >= 0 ? Highlight : Math.Max(Shown, 0);
            if (columns > 0 && GridNav.IsGridKey(key))
            {
                // a grid: a move to another cell picks it; at an edge the pick stays (false), and the key shows the cursor all the same
                ShowCursor(true);
                int to = grid.KeyTarget(at, key);
                return to != at && Move(to, source);
            }
            switch (key)
            {
                case PartKey.Left:
                case PartKey.Up:
                    return Move(nav.Target(at, -1), source);
                case PartKey.Right:
                case PartKey.Down:
                    return Move(nav.Target(at, 1), source);
                case PartKey.Home: return Move(nav.FirstRow(), source);
                case PartKey.End: return Move(nav.LastRow(), source);
                case PartKey.Enter:
                case PartKey.Space:
                    ShowCursor(true);
                    Select(at, source, ChangeReason.Enter);
                    return true;
                default: return false;
            }
        }

        // the highlight moves, and the cursor shows, even when the pick is refused (Allow, a setter that keeps the value)
        bool Move(int i, ChangeSource source)
        {
            ShowCursor(true);
            nav.Set(i, ChangeReason.ListNavigation);
            Select(i, source, ChangeReason.ListNavigation);
            return true;
        }

        static readonly PartKey[] ItemKeys = { PartKey.Left, PartKey.Right, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Space };
        static readonly PartKey[] OptionKeys = { PartKey.Up, PartKey.Down, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Space };

        /// <summary>The group (a list box for options) and one item per entry, in <see cref="ItemRole"/> (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the group (slot 0) and its items (slot 1) ----

        /// <summary>The slot of the entries.</summary>
        public const int ItemSlot = 1;

        static PartSlot[] SlotsOf(PartRole group, PartRole item, PartKey[] keys) =>
            new[] { new PartSlot("group", group), new PartSlot("item", item, true, true, keys, style: StyleParts.Segment) };

        // the entries' slot with another ItemStyle than the shared slots' (made again only when the role, the keys or the style change)
        PartSlot styledItem;

        static readonly PartSlot[] RadioSlots = SlotsOf(PartRole.Group, PartRole.Radio, ItemKeys);
        static readonly PartSlot[] TabSlots = SlotsOf(PartRole.Group, PartRole.Tab, ItemKeys);
        static readonly PartSlot[] OptionSlots = SlotsOf(PartRole.ListBox, PartRole.Option, OptionKeys);
        static readonly PartKey[] GridKeys = { PartKey.Left, PartKey.Right, PartKey.Up, PartKey.Down, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Space };
        static readonly PartSlot[] GridSlots = SlotsOf(PartRole.Group, PartRole.Radio, GridKeys);
        readonly PartsClock clock = new PartsClock();

        void Touch() => Touch(countOf == null ? 0 : Count);

        void Touch(int n) =>
            clock.Touch(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(Shown, Highlight), CursorShown ? 1 : 0), Enabled ? 1 : 0),
                countOf == null ? 0 : n));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => 2;

        public PartSlot Slot(int slot)
        {
            PartSlot s = (ItemRole == PartRole.Option ? OptionSlots : ItemRole == PartRole.Tab ? TabSlots : columns > 0 ? GridSlots : RadioSlots)[slot];
            return slot == ItemSlot ? PartSlot.Restyled(ref styledItem, s, ItemStyle) : s;
        }

        public int ItemCount(int slot) => slot == 0 ? 1 : slot == ItemSlot ? Count : 0;

        /// <summary>
        /// The group: Disabled while disabled; an entry: On when shown, Highlighted when the keys act on it while the cursor shows
        /// (<see cref="CursorShown"/>), Disabled with the group.
        /// </summary>
        public PartFlags Flags(int slot, int item)
        {
            PartFlags disabled = PartProps.If(!Enabled, PartFlags.Disabled);
            if (slot == 0) return disabled;
            return disabled | PartProps.If(IsOn(item), PartFlags.On) | PartProps.If(CursorShown && item == Highlight, PartFlags.Highlighted);
        }

        public string LabelOf(int slot, int item) =>
            slot == 0 ? Label
            : ItemLabels != null && item >= 0 && item < ItemLabels.Length ? ItemLabels[item]
            : itemLabel != null && item >= 0 && item < Count ? Named(item) : null;

        // the owner's name for an entry, asked once and kept (a label is a string the model holds)
        string Named(int item)
        {
            if (item < named.Length && named[item] != null) return named[item];
            Fill(item + 1);
            return named[item];
        }

        // the names of the first n entries, made when the function is set and when a sync sees the list grow, so a label asked for
        // is a held string
        void Fill(int n)
        {
            if (itemLabel == null) return;
            if (named.Length < n) Array.Resize(ref named, n);
            for (int i = 0; i < n; i++)
                if (named[i] == null) named[i] = itemLabel(i);
        }

        /// <summary>A click on an entry picks it (<see cref="Select"/>).</summary>
        public bool Press(int slot, int item, ChangeSource source) => slot == ItemSlot && Select(item, source);

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => Key(key, source);
    }

    /// <summary>How the agent bridge lists a <see cref="ChoiceModel"/> (<see cref="ChoiceModel.Listing"/>).</summary>
    public enum ChoiceListing
    {
        /// <summary>By its entries: a choice, tabs or a list.</summary>
        Entries,

        /// <summary>By its count only, as a cycle (an arrow selector).</summary>
        Cycle,

        /// <summary>By its count only, as a grid (a selection grid).</summary>
        Grid
    }
}
