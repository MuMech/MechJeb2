#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// A drop-down you can type into (ui-sdk's combobox), without Unity: the behaviour of KodeKit's <c>ComboBox</c>. The host owns the
    /// selected value (read with <c>get</c>, written with <c>set</c>); the model holds the open list: its rows (the entries that pass the
    /// filter, with group headers), the highlighted row, the filter text and the typeahead.
    /// <list type="bullet">
    /// <item>Items are a label each and optionally a key (a language-independent name, such as the English one); keys of another length
    /// than the labels are ignored. A new items array while the list is open closes it without a pick: a row would pick another entry.</item>
    /// <item><see cref="Open"/> starts with an empty filter and the selected entry highlighted (the value clamped into the entries, as the
    /// drop-down always did); with no entry nothing is highlighted.</item>
    /// <item>With <see cref="Filterable"/>, the filter (<see cref="FuzzyFilter"/>: label and key) ranks the entries best first; an empty
    /// filter lists them in their own order. A new filter highlights the best match, or the selected entry when the filter is cleared.
    /// Nothing matching is <see cref="NoMatch"/>: no row is highlighted and Enter picks nothing. The filter only applies while open.</item>
    /// <item>Group headers (<see cref="Group"/>) are rows of their own, shown only while the filter is empty (ranked results have no
    /// groups); the highlight never rests on a header.</item>
    /// <item>Keys (<see cref="Handle"/>): Down/Up move one row, PageDown/PageUp eight, Home/End jump to the first/last entry (not while
    /// filterable: there they move the filter field's caret), Enter picks the highlighted entry, Escape closes without a pick. Moves clamp,
    /// with no wrap; from no highlight, Down goes to the first entry and Up to the last.</item>
    /// <item>Typed letters (<see cref="Type"/>) are typeahead when not filterable (<see cref="TypeaheadModel"/>: a prefix typed within its
    /// timeout, the first letter searching from the row after the highlight, from the first row when nothing is highlighted); a
    /// letter that finds nothing is dropped with the buffer, so the next one starts afresh (a digit typed by mistake, then a letter);
    /// when filterable, letters are the filter's.</item>
    /// <item>A pick (<see cref="Pick"/>, <see cref="PickRow"/>) closes the list, then calls the setter with its source, unless the entry
    /// is the selected one already. A header row can't be picked.</item>
    /// <item><see cref="Step"/> (the arrow selector) moves the single value by entries, wrapping at both ends, open or closed, with reason
    /// <see cref="ChangeReason.Step"/>; it does nothing with no entries, while disabled, with chips or with a free text.</item>
    /// <item>A keystroke allocates nothing once the row lists have grown to the items' count.</item>
    /// <item><see cref="MultiSelect"/> (opt-in): the value is a <see cref="SelectionSet{TKey}"/> of item numbers (<see cref="Selection"/>),
    /// drawn as chips in the button. A pick (<see cref="Pick"/>, <see cref="PickRow"/>, Enter) turns the entry to the other state and
    /// keeps the list open; Backspace (<see cref="ScopeKeys.Backspace"/>) in an empty filter removes the last chip; a chip's press
    /// (<see cref="RemoveChip"/>) removes that chip, open or not. The getter and setter given to the constructor are not used.</item>
    /// <item><see cref="FreeText"/> (opt-in; not with MultiSelect): the typed text is the value, whether it matches an entry or not
    /// (<see cref="UseText"/> gives the host's text). Enter commits what was typed, or the label of the entry the arrow keys moved to;
    /// a click on an entry commits its label; leaving the field (a press outside, focus lost) commits what was typed; Escape drops the
    /// draft. Suggestions are the entries that pass the filter (<see cref="Match"/>: Fuzzy as before, Contains or StartsWith), none
    /// highlighted until a key moves to one, and typing a text that matches none is valid (no <see cref="NoMatch"/>).</item>
    /// <item><see cref="State"/> (Loaded by default): while Loading, Failed or Empty the open list has no rows, only one status row
    /// with <see cref="ShownStatusText"/>; a pick does nothing and the filter changes nothing visible. Back to Loaded the rows are
    /// there again.</item>
    /// </list>
    /// </summary>
    public sealed class ComboModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a drop-down, its entries as the items; select an entry (chips: it turns over; a free text: its text is
        // the text; else the value picks it), set text when it takes a free text, and next and previous (Step) while drawn as an arrow
        // selector ----

        string IAgentControl.Kind(CommitTarget target) => "combo";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "combo";
            into.Label = Label;
            into.Items = Entries;
            if (MultiSelect)
            {
                // the entries chosen, in the order they were chosen
                var parts = new List<string>();
                for (int i = 0; i < ChipCount; i++) parts.Add(ChipText(i));
                into.Value = string.Join(", ", parts);
            }
            else if (FreeText) into.Value = Text;
            else
            {
                object v = target?.Read();
                into.Value = v is int i ? AgentControl.ItemText(into.Items, i) : AgentControl.Text(v);
            }
            into.Actions = FreeText ? AgentControl.SelectAndSetActions : StepsAsArrows ? AgentControl.CycleActions : AgentControl.SelectActions;
        }

        // drawn as an arrow selector with a single value: next and previous are its [>] and [<]
        bool StepsAsArrows => Arrows && !multi && !freeText;

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action == "set")
            {
                if (!FreeText) return false;
                refusal = AgentControl.Refused(SetText(string.Join(" ", args), source));
                return true;
            }
            if ((action == "next" || action == "previous") && StepsAsArrows)
            {
                refusal = AgentControl.Refused(Step(action == "next" ? 1 : -1, source));
                return true;
            }
            if (action != "select") return false;
            string[] items = Entries;
            refusal = AgentControl.Pick(items, -1, args, out int k);
            if (refusal != null) return true;
            if (MultiSelect) refusal = AgentControl.Refused(ToggleItem(k, source));
            else if (FreeText) refusal = AgentControl.Refused(SetText(items[k], source));
            else if (target != null) refusal = AgentControl.Written(target.Write(k, source));
            else refusal = "refused";
            return true;
        }

        public const int PageStep = 8;

        static readonly string[] None = new string[0];

        readonly Func<int> get;
        readonly Action<int, ChangeSource> set;
        readonly ListNav nav;
        readonly OpenState state = new OpenState();
        readonly ListTypeahead typing;
        readonly Func<int, string> labelOfRow, keyOfRow;
        bool filterable;

        string[] labels = None;
        string[] keys;

        // the rows shown: an item's index, or -1 for a group header (its text in headers at the same row)
        readonly List<int> rows = new List<int>();
        readonly List<string> headers = new List<string>();
        int[] rowOfItem = new int[0];

        readonly Func<string[]> entries;

        /// <param name="entries">The entries as the drop-down shows them now (its button's list), for <see cref="Entries"/>; null: the items last set.</param>
        public ComboModel(Func<int> get, Action<int, ChangeSource> set, double typeaheadTimeout = 1.0, Func<string[]> entries = null)
        {
            this.entries = entries;
            this.get = get ?? throw new ArgumentNullException(nameof(get));
            this.set = set ?? throw new ArgumentNullException(nameof(set));
            nav = new ListNav(() => rows.Count, r => rows[r] < 0) { PageStep = PageStep };
            nav.HighlightChanged += _ => HighlightChanged?.Invoke();
            typing = new ListTypeahead(nav, BuildRows, SelectedRow, typeaheadTimeout);
            labelOfRow = r => rows[r] < 0 ? null : labels[rows[r]];
            keyOfRow = r => rows[r] < 0 || keys == null ? null : keys[rows[r]];
            nav.HighlightChanged += _ => Touch();
            state.OpenChanged += _ => Touch();
            rowSlot = new PartSlot("row", PartRole.Option, true, false, null, r => rows[r] < 0 ? "header." + r : "option." + rows[r],
                r => rows[r] < 0 ? PartRole.Group : multi ? PartRole.CheckBox : PartRole.Option, style: StyleParts.ComboRow);
            status.Changed += StatusChanged;
            Touch();
        }

        // ---- the list's state: its rows, or one status row ----

        readonly ListStatus status = new ListStatus();

        /// <summary>
        /// What the list shows (<see cref="ListState.Loaded"/> by default): its rows, or, for Loading, Failed or Empty, one status row in
        /// their place (the open list has no rows then). A change rebuilds the rows (<see cref="RowsChanged"/>).
        /// </summary>
        public ListState State
        {
            get => status.State;
            set => status.Set(value, status.Text);
        }

        /// <summary>The status row's text (null: <see cref="DefaultStatusText"/>'s for the state, else English).</summary>
        public string StatusText
        {
            get => status.Text;
            set => status.Set(status.State, value);
        }

        /// <summary>The text a view localizes for a state when <see cref="StatusText"/> is null.</summary>
        public Func<ListState, string> DefaultStatusText
        {
            get => status.DefaultText;
            set => status.DefaultText = value;
        }

        /// <summary>What the status row says now (null while loaded).</summary>
        public string ShownStatusText => status.ShownText;

        /// <summary>A status row replaces the rows now.</summary>
        public bool ShowsStatus => status.ShowsStatus;

        // the open list has shown its status row since it opened (Loading, Failed, Empty): its rows are still to come, and new items
        // fill it in place (SetItems)
        bool awaitingRows;
        // items came while the status row showed: the rows are there once it goes
        bool rowsCame;

        /// <summary>
        /// The open list fills in place when its items are given again (<see cref="SetItems"/> keeps it open): it shows its status
        /// row, or showed it since it opened and no items came since.
        /// </summary>
        public bool FillsInPlace => IsOpen && (status.ShowsStatus || awaitingRows);

        void StatusChanged()
        {
            if (IsOpen && status.ShowsStatus) awaitingRows = true;
            else if (rowsCame) awaitingRows = rowsCame = false;
            nav.Reset();
            BuildRows();
            if (IsOpen && !status.ShowsStatus && !freeText) nav.Reset(SelectedRow());
        }

        // ---- several entries at once: chips ----

        bool multi;
        SelectionSet<string> selection;

        // an entry's key in the selection: its language-independent key, else its label (as the filter's row keys do)
        string SelectionKey(int item) => keys?[item] ?? labels[item] ?? "";

        // the item the key names now (-1: no entry has it)
        int ItemOfKey(string key)
        {
            for (int i = 0; i < labels.Length; i++)
                if (string.Equals(SelectionKey(i), key, StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>
        /// Several entries are chosen at once, shown as chips; the list stays open while they are picked (see the summary). Set while
        /// closed, and not together with <see cref="FreeText"/>.
        /// </summary>
        public bool MultiSelect
        {
            get => multi;
            set
            {
                if (value && freeText) throw new InvalidOperationException("MultiSelect and FreeText exclude each other");
                multi = value;
                if (value && selection == null)
                {
                    selection = new SelectionSet<string>(() => labels.Length, SelectionKey, StringComparer.Ordinal);
                    selection.Changed += OnSelection;
                }
                Touch();
            }
        }

        /// <summary>
        /// The entries chosen, as the entries' keys (<see cref="SetItems"/>' keys, else the labels) in the order they were chosen, so a
        /// list given again in another order keeps the same entries chosen. A new array given while the list is
        /// <see cref="ListState.Loaded"/> drops the keys no entry has; one given while it is Loading, Failed or Empty keeps them (an
        /// empty array while the rows are fetched removes no choice), and so does the change of state itself: a key no entry has
        /// stays (its chip shows the key, <see cref="ChipItem"/> is -1) until an array is given while loaded. Null until
        /// <see cref="MultiSelect"/> is set. Two entries with one key are one choice. Labels that change with the language need
        /// keys, or a language switch drops every choice.
        /// </summary>
        public SelectionSet<string> Selection => selection;

        /// <summary>The chosen entries changed (a pick, a chip's removal, or a change made to <see cref="Selection"/> from outside).</summary>
        public event Action SelectionChanged;

        void OnSelection()
        {
            Touch();
            SelectionChanged?.Invoke();
        }

        /// <summary>The chips: the entries chosen (0 without <see cref="MultiSelect"/>).</summary>
        public int ChipCount => multi ? selection.KeyCount : 0;

        /// <summary>The item number of chip <paramref name="chip"/> (in the order they were chosen); -1 while no entry has its key.</summary>
        public int ChipItem(int chip) => ItemOfKey(selection.Keys[chip]);

        /// <summary>What chip <paramref name="chip"/> shows: its entry's label, else (no entry has it now) its key.</summary>
        public string ChipText(int chip)
        {
            int item = ChipItem(chip);
            return item >= 0 ? labels[item] : selection.Keys[chip];
        }

        /// <summary>
        /// Turns an entry to the other state (<see cref="MultiSelect"/> only), the list staying as it is. True when it changed; false
        /// outside the entries, while disabled, or without MultiSelect.
        /// </summary>
        public bool ToggleItem(int item, ChangeSource source) => ToggleItem(item, source, ChangeReason.ItemPress);

        bool ToggleItem(int item, ChangeSource source, ChangeReason reason)
        {
            if (!multi || !Enabled || item < 0 || item >= labels.Length) return false;
            LastSource = source;
            LastReason = reason;
            using (CommitPath.Because(reason))
                return selection.Set(item, !selection.IsSelected(item), source);
        }

        /// <summary>Removes chip <paramref name="chip"/> (the press on its ×). True when it was removed.</summary>
        public bool RemoveChip(int chip, ChangeSource source)
        {
            if (!multi || !Enabled || chip < 0 || chip >= selection.KeyCount) return false;
            LastSource = source;
            LastReason = ChangeReason.ItemPress;
            // by its key: a chip whose entry isn't listed now (the rows are still loading) is removed too
            using (CommitPath.Because(ChangeReason.ItemPress))
                return selection.RemoveKey(selection.Keys[chip], source);
        }

        // ---- the typed text as the value ----

        bool freeText;
        Func<string> getText;
        Action<string, ChangeSource> setText;
        string draft = "";

        /// <summary>
        /// The typed text is the value (see the summary); the button is a field. Setting it makes the list filterable. Set while closed,
        /// and not together with <see cref="MultiSelect"/>.
        /// </summary>
        public bool FreeText
        {
            get => freeText;
            set
            {
                if (value && multi) throw new InvalidOperationException("MultiSelect and FreeText exclude each other");
                freeText = value;
                if (value) Filterable = true;
                Touch();
            }
        }

        /// <summary>The host's text: <paramref name="get"/> reads it, <paramref name="set"/> writes what was committed.</summary>
        public void UseText(Func<string> get, Action<string, ChangeSource> set)
        {
            getText = get ?? throw new ArgumentNullException(nameof(get));
            setText = set ?? throw new ArgumentNullException(nameof(set));
        }

        /// <summary>The host's text now (empty without <see cref="UseText"/>).</summary>
        public string Text => getText?.Invoke() ?? "";

        /// <summary>What the field shows: the text typed since the list opened while it is open, else <see cref="Text"/>.</summary>
        public string Draft => freeText && IsOpen ? draft : Text;

        /// <summary>How the filter matches what is typed (Fuzzy by default: the characters in order; Contains; StartsWith). Set while closed.</summary>
        public FilterMatch Match
        {
            get => typing.Filter.Mode;
            set => typing.Filter.Mode = value;
        }

        /// <summary>A text was committed and the host's text changed: the old and new text, with the gesture's source and reason (Enter, ItemPress, FocusOut or OutsidePress's Unspecified).</summary>
        public event Action<ValueChange<string>> TextChanged;

        /// <summary>
        /// Commits the text typed (<see cref="Draft"/>): the list closes and the host's text is set unless it is that text already. False
        /// when the list is closed, the model is disabled or has no <see cref="UseText"/>.
        /// </summary>
        public bool CommitText(ChangeSource source) => CommitFree(draft, source, ChangeReason.Enter);

        bool CommitFree(string text, ChangeSource source, ChangeReason reason)
        {
            if (!freeText || !IsOpen || !Enabled || setText == null) return false;
            Close(CloseReason.Picked, source);
            WriteText(text, source, reason);
            return true;
        }

        /// <summary>
        /// Sets the host's text to <paramref name="text"/> with no list shown (an agent's "set", a program): the same commit as Enter in
        /// the field. False without <see cref="FreeText"/> or <see cref="UseText"/>, or while disabled.
        /// </summary>
        public bool SetText(string text, ChangeSource source)
        {
            if (!freeText || !Enabled || setText == null) return false;
            WriteText(text ?? "", source, ChangeReason.Enter);
            return true;
        }

        void WriteText(string text, ChangeSource source, ChangeReason reason)
        {
            string old = Text;
            if (string.Equals(text, old, StringComparison.Ordinal)) return;
            LastSource = source;
            LastReason = reason;
            using (CommitPath.Because(reason))
                setText(text, source);
            Touch();
            Action<ValueChange<string>> h = TextChanged;
            if (h == null) return;
            string now = Text;
            if (!string.Equals(now, old, StringComparison.Ordinal)) h(new ValueChange<string>(old, now, source, reason));
        }

        /// <summary>The list shows a filter field: letters go to the filter, Home and End to its caret. Set while closed.</summary>
        public bool Filterable
        {
            get => filterable;
            set
            {
                filterable = value;
                // Home and End belong to the filter field's caret
                nav.HomeEnd = !value;
            }
        }

        /// <summary>Each item's group (null: none), shown as a header above a run of entries of that group. Set while closed.</summary>
        public Func<int, string> Group { get; set; }

        public bool IsOpen => state.IsOpen;

        /// <summary>Why the list last closed (valid once it closed): Picked, Escape, a popup layer's reason, or Program.</summary>
        public CloseReason LastClose => state.LastClose;

        /// <summary>The list opened or closed, with the reason and source; a close is raised before <see cref="Closed"/>.</summary>
        public event Action<OpenChange> OpenChanged
        {
            add => state.OpenChanged += value;
            remove => state.OpenChanged -= value;
        }

        /// <summary>The items of the list (set when it opens: a closed drop-down keeps the last ones).</summary>
        public string[] Items => labels;

        /// <summary>The entries now, also while the list is closed (an agent reads them): the drop-down's own, else <see cref="Items"/>.</summary>
        public string[] Entries => entries?.Invoke() ?? labels;

        public int ItemCount => labels.Length;

        /// <summary>The filter applied (empty when closed or not filterable).</summary>
        public string Filter => typing.Filter.Query;

        /// <summary>Rows shown, headers included.</summary>
        public int RowCount => rows.Count;

        /// <summary>Entry rows shown (headers left out).</summary>
        public int EntryCount { get; private set; }

        /// <summary>A filter that leaves no entry, over a list that has some: the "no match" state.</summary>
        public bool NoMatch => !freeText && !status.ShowsStatus && EntryCount == 0 && labels.Length > 0 && !ListTypeahead.IsBlank(typing.Filter.Query);

        /// <summary>The highlighted row (-1: none).</summary>
        public int Highlight => nav.Highlight;

        /// <summary>The highlighted row's item (-1: none).</summary>
        public int HighlightedItem => Highlight < 0 ? -1 : rows[Highlight];

        /// <summary>Bumped when the rows change (open, a new filter, new items): the host binds its rows again.</summary>
        public int RowsVersion { get; private set; }

        /// <summary>The source of the last pick that reached the setter.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The reason of the last pick that reached the setter: ItemPress for a row's click or <see cref="Pick"/>, Enter for the key.</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>The selected entry now (a getter call; it may be outside the entries).</summary>
        public int Value => get();

        /// <summary>
        /// When set, the drop-down can be used only while it returns true: it doesn't open and picks nothing otherwise (an open list
        /// still closes).
        /// </summary>
        public Func<bool> EnabledWhen;

        /// <summary>Whether the drop-down can be used now (<see cref="EnabledWhen"/>; always without it).</summary>
        public bool Enabled => EnabledWhen == null || EnabledWhen();

        /// <summary>
        /// A pick changed the selected entry: the entry before and after (read from the getter), with the pick's source and reason. A
        /// pick of the selected entry calls nothing and raises nothing; a change made outside the drop-down isn't seen (it doesn't
        /// poll its value).
        /// </summary>
        public event Action<ValueChange<int>> ValueChanged;

        /// <summary>The rows changed (see <see cref="RowsVersion"/>).</summary>
        public event Action RowsChanged;

        /// <summary>The highlight moved (<see cref="Highlight"/>).</summary>
        public event Action HighlightChanged;

        /// <summary>The list closed, by a pick, Escape, <see cref="Close"/> or new items.</summary>
        public event Action Closed;

        /// <summary>The row's item, or -1 for a header.</summary>
        public int ItemAt(int row) => rows[row];

        public bool IsHeader(int row) => rows[row] < 0;

        /// <summary>The header text of a header row (null for an entry row).</summary>
        public string HeaderAt(int row) => headers[row];

        /// <summary>The row an item is shown on (-1: filtered out, or closed).</summary>
        public int RowOf(int item) => item >= 0 && item < labels.Length && item < rowOfItem.Length ? rowOfItem[item] : -1;

        /// <summary>The label of an item.</summary>
        public string ItemLabel(int item) => labels[item];

        /// <summary>What the drop-down is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label
        {
            get => label;
            set
            {
                label = value;
                filterLabel = string.IsNullOrEmpty(value) ? null : "filter " + value;
            }
        }

        // the filter field's label, made when the label is set: a part's label is a string the model holds
        string label, filterLabel;

        static readonly PartKey[] ListKeys = { PartKey.Up, PartKey.Down, PartKey.PageUp, PartKey.PageDown, PartKey.Home, PartKey.End, PartKey.Enter, PartKey.Escape };
        static readonly PartKey[] FilterKeys = { PartKey.Up, PartKey.Down, PartKey.PageUp, PartKey.PageDown, PartKey.Enter, PartKey.Escape };

        /// <summary>
        /// The button (a combo box, expanded while open); while open, the filter field when filterable, the list (it has the
        /// keyboard), each group header and each entry row (an option: on when it is the selected entry, focused when highlighted).
        /// </summary>
        /// <summary>
        /// The button, and while open the filter field (a typeable list), the list and its rows: group headers and options
        /// (<see cref="PartProps.Describe"/>).
        /// </summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        /// <summary>Takes a stamp of what its parts show (the value chosen, enabled) once a frame. True when their flags changed.</summary>
        public bool Sync() => Touch();

        // ---- part props: the button (slot 0), the filter (1), the list (2), its rows (3) ----

        /// <summary>The slots of the button, the filter field, the list and its rows.</summary>
        public const int ButtonSlot = 0, FilterSlot = 1, ListSlot = 2, RowSlot = 3;

        /// <summary>The slots of the chips (a button each: its press removes it; none without <see cref="MultiSelect"/>) and of the status row (none while loaded).</summary>
        public const int ChipSlot = 4, StatusSlot = 5;

        static readonly PartSlot ChipPart = new PartSlot("chip", PartRole.Button, true, style: StyleParts.ComboChip);
        static readonly PartSlot StatusPart = new PartSlot("status", PartRole.Status, style: StyleParts.ListStatus);
        // the button's own flags (Invalid, Busy) are painted on its caret
        static readonly PartSlot ButtonPart = new PartSlot("button", PartRole.ComboBox, style: StyleParts.ComboCaret);
        static readonly PartSlot FilterPart = new PartSlot("filter", PartRole.TextBox, false, true, FilterKeys);
        // a multi-select's filter also takes Backspace (in its empty field it removes the last chip)
        static readonly PartKey[] MultiFilterKeys = { PartKey.Up, PartKey.Down, PartKey.PageUp, PartKey.PageDown, PartKey.Enter, PartKey.Escape, PartKey.Backspace };
        static readonly PartSlot MultiFilterPart = new PartSlot("filter", PartRole.TextBox, false, true, MultiFilterKeys);
        static readonly PartSlot TypedList = new PartSlot("list", PartRole.ListBox, false, false, FilterKeys);
        static readonly PartSlot PlainList = new PartSlot("list", PartRole.ListBox, false, true, ListKeys);
        readonly PartSlot rowSlot;
        readonly PartsClock clock = new PartsClock();

        bool Touch() =>
            clock.Touch(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(RowsVersion, Highlight), IsOpen ? 1 : 0),
                Enabled ? 1 : 0), multi ? selection.Version : get()), status.Version), draft.Length));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => 6;

        public PartSlot Slot(int slot)
        {
            switch (slot)
            {
                case ButtonSlot: return ButtonPart;
                case FilterSlot: return multi ? MultiFilterPart : FilterPart;
                case ListSlot: return Filterable ? TypedList : PlainList;
                case ChipSlot: return ChipPart;
                case StatusSlot: return StatusPart;
                default: return rowSlot;
            }
        }

        int IPartProps.ItemCount(int slot)
        {
            switch (slot)
            {
                case ButtonSlot: return 1;
                case FilterSlot: return IsOpen && Filterable ? 1 : 0;
                case ListSlot: return IsOpen ? 1 : 0;
                case RowSlot: return IsOpen ? rows.Count : 0;
                case ChipSlot: return ChipCount;
                case StatusSlot: return IsOpen && status.ShowsStatus ? 1 : 0;
                default: return 0;
            }
        }

        /// <summary>
        /// The button: Expanded while open, Disabled while disabled; the filter: Invalid when nothing matches; a row's option: On
        /// when it is the value, Highlighted when the keys act on it (a header has no flags).
        /// </summary>
        public PartFlags Flags(int slot, int item)
        {
            switch (slot)
            {
                // Busy while the list is loading, Invalid once it failed: the closed button shows it too
                case ButtonSlot:
                    return PartProps.If(IsOpen, PartFlags.Expanded) | PartProps.If(!Enabled, PartFlags.Disabled)
                        | PartProps.If(status.State == ListState.Loading, PartFlags.Busy) | PartProps.If(status.State == ListState.Failed, PartFlags.Invalid);
                case FilterSlot: return PartProps.If(NoMatch, PartFlags.Invalid);
                case RowSlot:
                    if (item < 0 || item >= rows.Count || rows[item] < 0) return PartFlags.None;
                    return PartProps.If(multi ? selection.IsSelected(rows[item]) : rows[item] == get(), PartFlags.On)
                        | PartProps.If(item == Highlight, PartFlags.Highlighted);
                case ChipSlot: return PartProps.If(!Enabled, PartFlags.Disabled);
                case StatusSlot: return PartProps.If(status.State == ListState.Failed, PartFlags.Invalid);
                default: return PartFlags.None;
            }
        }

        public string LabelOf(int slot, int item)
        {
            switch (slot)
            {
                case FilterSlot: return filterLabel;
                case RowSlot:
                    if (item < 0 || item >= rows.Count) return null;
                    return rows[item] < 0 ? headers[item] : labels[rows[item]];
                case ChipSlot:
                    if (!multi || item < 0 || item >= selection.KeyCount) return null;
                    return ChipText(item);
                case StatusSlot: return status.ShownText;
                default: return Label;
            }
        }

        /// <summary>A click on an option picks it (<see cref="PickRow"/>), on a chip removes it (<see cref="RemoveChip"/>); the button's click is the view's (it opens the list it draws).</summary>
        public bool Press(int slot, int item, ChangeSource source) =>
            slot == RowSlot ? PickRow(item, source) : slot == ChipSlot && RemoveChip(item, source);

        /// <summary>The pointer doesn't move the highlight: a hovered row is the view's (<c>EntryHovered</c>).</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => Key(key, source);

        /// <summary>
        /// New items: the same array (and keys) does nothing; another closes an open list without a pick, unless the list waits for
        /// its rows (<see cref="FillsInPlace"/>: it showed its status row since it opened). That list stays open, filtered again by
        /// what was typed (a free text's draft is kept), with the selected entry highlighted as at <see cref="Open()"/> once the
        /// rows show.
        /// </summary>
        public void SetItems(string[] labels, string[] keys = null)
        {
            if (labels == null) labels = None;
            if (keys != null && keys.Length != labels.Length) keys = null;
            if (ReferenceEquals(labels, this.labels) && ReferenceEquals(keys, this.keys)) return;
            bool inPlace = FillsInPlace;
            string query = typing.Filter.Query;
            if (!inPlace) Close();
            this.labels = labels;
            this.keys = keys;
            typing.Filter.SetItems(labels, keys);
            if (inPlace) typing.Filter.Apply(query);
            if (rowOfItem.Length < labels.Length) rowOfItem = new int[labels.Length];
            // chips of entries that are gone; not while Loading, Failed or Empty (an empty array while the rows are fetched is no
            // removal): the prune waits for the list to be loaded
            if (status.State == ListState.Loaded) selection?.Prune();
            BuildRows();
            if (!inPlace) return;
            if (status.ShowsStatus)
            {
                rowsCame = true;
                return;
            }
            // the rows came: highlighted as at Open (a free text has no row to start on)
            awaitingRows = rowsCame = false;
            nav.Set(freeText ? -1 : SelectedRow(), ChangeReason.Programmatic);
        }

        /// <summary>Opens the list: an empty filter, the typeahead forgotten, the selected entry highlighted.</summary>
        public void Open() => Open(ChangeSource.Program);

        /// <summary>Opens the list (see <see cref="Open()"/>), with the source of the gesture that opened it.</summary>
        public void Open(ChangeSource source)
        {
            if (IsOpen || !Enabled) return;
            state.Open(null, source);
            OpenChange opened = state.LastChange;
            typing.Reset();
            typing.Filter.Apply("");
            draft = Text;
            awaitingRows = status.ShowsStatus;
            rowsCame = false;
            BuildRows();
            // a free text has no row to start on: the arrow keys move to a suggestion
            nav.Set(freeText ? -1 : SelectedRow(), ChangeReason.TriggerPress);
            state.Announce(opened);
        }

        /// <summary>Closes the list without a pick (the filter is cleared), for the program.</summary>
        public void Close() => Close(CloseReason.Program, ChangeSource.Program);

        /// <summary>
        /// Closes the list with <paramref name="reason"/> (the filter is cleared): <see cref="OpenChanged"/>, then <see cref="Closed"/>.
        /// Nothing happens when it is closed.
        /// </summary>
        public void Close(CloseReason reason, ChangeSource source)
        {
            // leaving a free-text field commits what was typed (Escape and the program's closes drop it)
            if (freeText && IsOpen && (reason == CloseReason.OutsidePress || reason == CloseReason.FocusOut || reason == CloseReason.KeyPress))
            {
                if (CommitFree(draft, source, reason == CloseReason.FocusOut ? ChangeReason.FocusOut : ChangeReason.Unspecified)) return;
            }
            if (!state.Close(reason, source)) return;
            OpenChange closed = state.LastChange;
            awaitingRows = rowsCame = false;
            typing.Filter.Apply("");
            nav.Reset();
            BuildRows();
            state.Announce(closed);
            Closed?.Invoke();
        }

        /// <summary>The filter text (a keystroke in the filter field). False when closed, not filterable, or nothing changed.</summary>
        public bool SetFilter(string text)
        {
            if (!IsOpen || !Filterable) return false;
            bool typed = freeText && !string.Equals(draft, text ?? "", StringComparison.Ordinal);
            if (freeText) draft = text ?? "";
            bool changed = typing.Query(text);
            // a free text highlights no suggestion until a key moves to one: Enter then commits what was typed
            if (freeText && nav.Highlight != -1) nav.Set(-1, ChangeReason.Filter);
            if (typed) Touch();
            return changed || typed;
        }

        /// <summary>A key on the open list. True when the key did something to the list (a move, a pick, the close).</summary>
        public bool Handle(ScopeKeys key, ChangeSource source = ChangeSource.Keyboard)
        {
            if (!IsOpen) return false;
            switch (key)
            {
                case ScopeKeys.Down: return Move(1);
                case ScopeKeys.Up: return Move(-1);
                case ScopeKeys.PageDown: return Move(nav.PageStep);
                case ScopeKeys.PageUp: return Move(-nav.PageStep);
                case ScopeKeys.Home: return nav.First();
                case ScopeKeys.End: return nav.Last();
                case ScopeKeys.Enter: return Pick(source, ChangeReason.Enter);
                case ScopeKeys.Escape:
                    Close(CloseReason.Escape, source);
                    return true;
                case ScopeKeys.Backspace: return multi && ListTypeahead.IsBlank(Filter) && RemoveChip(selection.KeyCount - 1, source);
                default: return false;
            }
        }

        /// <summary>
        /// A key on the open list (<see cref="Handle"/>'s keys as part keys: Up, Down, PageUp, PageDown, Home, End, Enter, Escape).
        /// True when the key did something to the list.
        /// </summary>
        public bool Key(PartKey key, ChangeSource source) => Handle(PartKeys.ToScopeKeys(key), source);

        /// <summary>Moves the highlight by <paramref name="by"/> rows, clamped, past headers.</summary>
        public bool Move(int by)
        {
            if (!IsOpen || EntryCount == 0 || by == 0) return false;
            return nav.Move(by);
        }

        /// <summary>Highlights a row (a pointer over it, an agent): a header or a row out of range does nothing.</summary>
        public bool HighlightRow(int row)
        {
            if (!IsOpen || row < 0 || row >= rows.Count || rows[row] < 0) return false;
            return nav.Set(row, ChangeReason.ListNavigation);
        }

        /// <summary>A typed character at time <paramref name="now"/> (seconds): typeahead when not filterable. The row moved to, or -1.</summary>
        public int Type(char c, double now)
        {
            if (!IsOpen || Filterable) return -1;
            // a letter that finds nothing (or a header) isn't kept: the next one starts afresh
            return typing.Type(c, now, rows.Count, labelOfRow, keys != null ? keyOfRow : null);
        }

        /// <summary>Picks the highlighted entry: closes, then sets it unless it is selected already. False when nothing is highlighted.</summary>
        public bool Pick(ChangeSource source) => Pick(source, ChangeReason.ItemPress);

        bool Pick(ChangeSource source, ChangeReason reason)
        {
            if (!IsOpen || !Enabled) return false;
            // a free text: Enter commits the suggestion the keys moved to, else what was typed
            if (freeText) return CommitFree(Highlight < 0 ? draft : labels[rows[Highlight]], source, reason);
            if (Highlight < 0) return false;
            int item = rows[Highlight];
            // chips: the entry turns over and the list stays open
            if (multi)
            {
                ToggleItem(item, source, reason);
                return true;
            }
            Close(CloseReason.Picked, source);
            int old = get();
            if (item == old) return true;
            LastSource = source;
            LastReason = reason;
            using (CommitPath.Because(reason))
                set(item, source);
            Touch();
            Action<ValueChange<int>> h = ValueChanged;
            if (h == null) return true;
            // a setter that keeps the value (refused by its module) raises nothing
            int now = get();
            if (now != old) h(new ValueChange<int>(old, now, source, reason));
            return true;
        }

        /// <summary>
        /// Moves the selected value by <paramref name="delta"/> entries (the arrow selector's [&lt;] and [&gt;], reason
        /// <see cref="ChangeReason.Step"/>): the value is clamped into <see cref="Entries"/> first, then the target wraps past either end.
        /// The setter runs even when the target is the selected entry already (a one-entry list), as a click on an entry does;
        /// <see cref="ValueChanged"/> is raised only when the value changed. False, with nothing called, with no entries, while
        /// disabled, or with <see cref="MultiSelect"/> or <see cref="FreeText"/> (no single value to step). Allocates nothing.
        /// </summary>
        public bool Step(int delta, ChangeSource source)
        {
            if (!Enabled || multi || freeText) return false;
            int n = Entries.Length;
            if (n <= 0) return false;
            int old = get();
            int at = Math.Max(0, Math.Min(n - 1, old));
            int to = (int)((((long)at + delta) % n + n) % n);
            LastSource = source;
            LastReason = ChangeReason.Step;
            using (CommitPath.Because(ChangeReason.Step))
                set(to, source);
            Touch();
            Action<ValueChange<int>> h = ValueChanged;
            if (h == null) return true;
            // a setter that keeps the value (refused by its module) raises nothing
            int now = get();
            if (now != old) h(new ValueChange<int>(old, now, source, ChangeReason.Step));
            return true;
        }

        /// <summary>
        /// The drop-down is drawn as an arrow selector ([&lt;] entry [&gt;]; the view sets it). With a single value the agent bridge then
        /// lists next and previous, which <see cref="Step"/> by one entry, as the arrows do.
        /// </summary>
        public bool Arrows
        {
            get => arrows;
            set
            {
                if (arrows == value) return;
                arrows = value;
                Touch();
            }
        }

        bool arrows;

        /// <summary>Picks the entry on a row (a click). False for a header or a row out of range.</summary>
        public bool PickRow(int row, ChangeSource source)
        {
            if (!IsOpen || row < 0 || row >= rows.Count || rows[row] < 0 || !Enabled) return false;
            nav.Reset(row);
            return Pick(source, ChangeReason.ItemPress);
        }

        // ---- rows ----

        void BuildRows()
        {
            rows.Clear();
            headers.Clear();
            for (int i = 0; i < labels.Length; i++) rowOfItem[i] = -1;
            EntryCount = 0;
            // a status row takes the rows' place
            if (IsOpen && !status.ShowsStatus)
            {
                bool grouped = Group != null && ListTypeahead.IsBlank(typing.Filter.Query);
                string last = null;
                List<FuzzyResult> results = typing.Filter.Results;
                for (int k = 0; k < results.Count; k++)
                {
                    int item = results[k].Index;
                    if (grouped)
                    {
                        string g = Group(item);
                        if (g != null && g != last)
                        {
                            rows.Add(-1);
                            headers.Add(g);
                        }
                        last = g;
                    }
                    rowOfItem[item] = rows.Count;
                    rows.Add(item);
                    headers.Add(null);
                    EntryCount++;
                }
            }
            RowsVersion++;
            RowsChanged?.Invoke();
            Touch();
        }

        int SelectedRow()
        {
            if (labels.Length == 0) return -1;
            // chips: the first entry chosen, else the first row
            if (multi)
            {
                int first = selection.KeyCount > 0 ? RowOf(ChipItem(0)) : -1;
                return first >= 0 ? first : nav.FirstRow();
            }
            int item = Math.Max(0, Math.Min(labels.Length - 1, get()));
            int r = RowOf(item);
            return r >= 0 ? r : nav.FirstRow();
        }
    }
}
