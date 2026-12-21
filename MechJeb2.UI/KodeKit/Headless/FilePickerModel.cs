#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here (see ChoiceModel.cs).
namespace KodeKit.Headless
{
    /// <summary>One thing a folder holds, as the host lists it: a name and whether it is a folder (or a stand-in for a folder's content not listed yet).</summary>
    public struct FileEntry
    {
        public string Name;
        public bool IsFolder;

        /// <summary>The model's own stand-in under a folder not listed yet, so the folder shows as one that opens; never a host's entry.</summary>
        public bool IsPlaceholder;

        public FileEntry(string name, bool isFolder)
        {
            Name = name;
            IsFolder = isFolder;
            IsPlaceholder = false;
        }
    }

    /// <summary>
    /// A file picker without Unity: a <see cref="TreeCollection{T}"/> of the folders and files the host lists, a filter by extension, one
    /// file selected, and the breadcrumb of the folder in use. KodeKit's <c>FilePicker.Open</c> shows it in a <see cref="DialogModel"/>.
    /// <list type="bullet">
    /// <item>The disk is the host's: <c>list(folder)</c> gives the entries of a folder key (the root, or a key made by this model:
    /// the folder's key, <see cref="Separator"/>, the name). The model reads no disk and keeps what a host listed until
    /// <see cref="Reload"/>; a host that throws gives an empty folder (<see cref="LastError"/>).</item>
    /// <item>A folder is listed when it first opens (<see cref="Listings"/> counts the host's calls): until then it holds one stand-in
    /// entry, so it shows as a branch that opens, and the stand-in is replaced before anything is drawn. A folder the tree's state
    /// already has open (a saved <see cref="TreeState"/>, <c>Tree.OpenAll()</c>) is listed when the tree is built. A folder with nothing
    /// to show has no chevron.</item>
    /// <item>Folders come first, then files, each by name without regard to case. <see cref="Filter"/> (<c>".craft"</c>, or several
    /// separated by <c>;</c>; empty: every file) hides the files with another extension; folders always show. The host's listings are
    /// kept whole, so a new filter builds the tree again without asking the host.</item>
    /// <item><see cref="Select"/> on a file selects it (<see cref="Selected"/>, <see cref="ValueChanged"/> with the reason
    /// <see cref="ChangeReason.ItemPress"/>) and makes its folder the one in use; on a folder it opens or closes it; a row that isn't
    /// shown (<see cref="IsShown"/>) is refused. <see cref="SelectFile"/> (the host's) opens the folders above the file and makes its
    /// folder current. Closing a folder that holds the selected file clears the selection: a selection is never hidden.</item>
    /// <item>The folder in use (<see cref="Current"/>) is the one last opened, or the parent of one closed, or the folder of the file
    /// selected; <see cref="Path"/> is the breadcrumb from the root to it. Going up by a crumb makes that folder current and closes the
    /// one below it.</item>
    /// <item><see cref="Confirm"/> works only with a file selected (<see cref="CanConfirm"/>): it raises <see cref="Picked"/> with its key.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the tree, a tree item per visible row (the selected file On), the path and
    /// <c>confirm</c>, Disabled until a file is selected. It reads no key.</item>
    /// </list>
    /// </summary>
    public sealed class FilePickerModel : IPartProps
    {
        /// <summary>What joins a folder's key and a name in a key made by the model.</summary>
        public const char Separator = '/';

        readonly Func<string, IEnumerable<FileEntry>> list;
        readonly Func<bool> enabled;
        readonly Dictionary<string, List<FileEntry>> listed = new Dictionary<string, List<FileEntry>>(StringComparer.Ordinal);
        readonly Dictionary<string, string> parentOf = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<string> pathKeys = new List<string>();
        readonly List<string> pathLabels = new List<string>();
        readonly PartsClock clock = new PartsClock();
        string filter = "";
        string[] extensions = new string[0];
        PartSlot[] slots;
        bool building;

        /// <param name="root">The key of the folder the picker starts in; the host's <paramref name="list"/> is asked for its entries first.</param>
        /// <param name="list">The entries of a folder, given its key.</param>
        /// <param name="filter">The extensions of the files shown (see <see cref="Filter"/>).</param>
        public FilePickerModel(string root, Func<string, IEnumerable<FileEntry>> list, string filter = "", TreeState state = null, Func<bool> enabled = null)
        {
            Root = root ?? throw new ArgumentNullException(nameof(root));
            this.list = list ?? throw new ArgumentNullException(nameof(list));
            this.enabled = enabled;
            this.filter = filter ?? "";
            extensions = Split(this.filter);
            Tree = new TreeCollection<FileEntry>(state);
            Path = new BreadcrumbModel(5, () => Enabled) { Label = "Folder" };
            Tree.OpenChanged += OnOpenChanged;
            Tree.PartsChanged += clock.Bump;
            Path.ValueChanged += OnPathGo;
            Path.PartsChanged += clock.Bump;
            Current = Root;
            Load(Root);
            Rebuild();
            Current = Root;
            UpdatePath();
        }

        /// <summary>What the picker is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>The key of the folder the picker starts in.</summary>
        public string Root { get; }

        /// <summary>The folders and files, as a tree (a view draws it with a <c>TreeList</c>).</summary>
        public TreeCollection<FileEntry> Tree { get; }

        /// <summary>The breadcrumb of <see cref="Current"/>, root first.</summary>
        public BreadcrumbModel Path { get; }

        /// <summary>The folder in use.</summary>
        public string Current { get; private set; }

        /// <summary>The key of the selected file, or null.</summary>
        public string Selected { get; private set; }

        /// <summary>Whether the picker can be used now.</summary>
        public bool Enabled => enabled == null || enabled();

        /// <summary>How many times the host's list was asked.</summary>
        public int Listings { get; private set; }

        /// <summary>The message of the exception the host's list threw last (null: none).</summary>
        public string LastError { get; private set; }

        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        public ChangeReason LastReason { get; private set; } = ChangeReason.Unspecified;

        /// <summary>The selected file changed: its key before and after (null: none), its source and reason.</summary>
        public event Action<ValueChange<string>> ValueChanged;

        /// <summary>A file was confirmed: its key and the source.</summary>
        public event Action<string, ChangeSource> Picked;

        /// <summary>The extensions shown (<c>".craft"</c>, or several separated by <c>;</c>; empty: every file). A change builds the tree again.</summary>
        public string Filter
        {
            get => filter;
            set
            {
                value = value ?? "";
                if (value == filter) return;
                filter = value;
                extensions = Split(value);
                Rebuild();
                if (Selected != null && !Tree.Contains(Selected)) SetSelected(null, ChangeSource.Program, ChangeReason.Programmatic);
            }
        }

        static string[] Split(string text)
        {
            var parts = new List<string>();
            foreach (string p in text.Split(';'))
            {
                string t = p.Trim();
                if (t.Length > 0) parts.Add(t);
            }
            return parts.ToArray();
        }

        // ---- the listing ----

        /// <summary>Whether the host listed the folder <paramref name="key"/>.</summary>
        public bool IsLoaded(string key) => key != null && listed.ContainsKey(key);

        /// <summary>The key of the entry <paramref name="name"/> of the folder <paramref name="folder"/>.</summary>
        public static string KeyOf(string folder, string name)
        {
            if (folder.Length > 0 && (folder[folder.Length - 1] == Separator || folder[folder.Length - 1] == '\\')) return folder + name;
            return folder + Separator + name;
        }

        /// <summary>The name of the entry <paramref name="key"/> (what follows the last separator).</summary>
        public static string NameOf(string key)
        {
            int i = Math.Max(key.LastIndexOf(Separator), key.LastIndexOf('\\'));
            return i >= 0 && i < key.Length - 1 ? key.Substring(i + 1) : key;
        }

        // the host's entries of a folder, kept, sorted (folders, then files) and filtered; false when it was listed already
        bool Load(string folder)
        {
            if (listed.ContainsKey(folder)) return false;
            var entries = new List<FileEntry>();
            Listings++;
            try
            {
                IEnumerable<FileEntry> got = list(folder);
                if (got != null)
                    foreach (FileEntry e in got)
                        if (!string.IsNullOrEmpty(e.Name))
                            entries.Add(new FileEntry(e.Name, e.IsFolder));
            }
            catch (Exception e)
            {
                LastError = e.Message;
                entries.Clear();
            }
            entries.Sort((a, b) => a.IsFolder != b.IsFolder ? (a.IsFolder ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            listed[folder] = entries;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].IsFolder)
                    parentOf[KeyOf(folder, entries[i].Name)] = folder;
            return true;
        }

        bool Matches(string name)
        {
            if (extensions.Length == 0) return true;
            for (int i = 0; i < extensions.Length; i++)
                if (name.EndsWith(extensions[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>Forgets what the host listed and lists the root again; the folders that were open list again as they are shown.</summary>
        public void Reload()
        {
            listed.Clear();
            parentOf.Clear();
            Load(Root);
            // the open folders list again, deepest last
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (string open in new List<string>(Tree.State.Open))
                    if (parentOf.ContainsKey(open) && Load(open)) grew = true;
            }
            Rebuild();
            if (Selected != null && !Tree.Contains(Selected)) SetSelected(null, ChangeSource.Program, ChangeReason.Programmatic);
            if (!listed.ContainsKey(Current)) Current = Root;
            UpdatePath();
        }

        // the tree again from what is listed: the open and checked state is kept by key
        void Rebuild()
        {
            building = true;
            try
            {
                Tree.Clear();
                AddLevel(Root, null);
            }
            finally
            {
                building = false;
            }
        }

        void AddLevel(string folder, string parentKey)
        {
            List<FileEntry> entries = listed[folder];
            for (int i = 0; i < entries.Count; i++)
            {
                FileEntry e = entries[i];
                string key = KeyOf(folder, e.Name);
                if (!e.IsFolder)
                {
                    if (Matches(e.Name)) Tree.Add(key, e.Name, e, parentKey);
                    continue;
                }
                Tree.AddBranch(key, e.Name, e, parentKey);
                // a folder the tree's state has open (a saved state, OpenAll, opens drained during a rebuild) is listed now: its rows
                // show, not the "…" stand-in of a folder never opened
                if (!listed.ContainsKey(key) && Tree.State.Open.Contains(key)) Load(key);
                if (listed.ContainsKey(key)) AddLevel(key, key);
                else Tree.Add(key + "\u0001", "…", new FileEntry { Name = "…", IsPlaceholder = true }, key);
            }
        }

        // ---- folders opening and closing ----

        void OnOpenChanged(string key, OpenChange change)
        {
            if (building) return;
            if (change.Open)
            {
                if (Load(key)) Rebuild();
                SetCurrent(key);
                return;
            }
            // closing a folder that holds the selected file ends the selection
            if (Selected != null && Selected.StartsWith(key + Separator, StringComparison.Ordinal))
                SetSelected(null, change.Source, ChangeReason.ItemPress);
            SetCurrent(parentOf.TryGetValue(key, out string parent) ? parent : Root);
        }

        void SetCurrent(string folder)
        {
            if (folder == Current && pathKeys.Count > 0) return;
            Current = folder;
            UpdatePath();
        }

        // the breadcrumb: the folders from the root to the one in use
        void UpdatePath()
        {
            pathKeys.Clear();
            pathLabels.Clear();
            for (string k = Current; k != null; k = parentOf.TryGetValue(k, out string p) ? p : null)
            {
                pathKeys.Insert(0, k);
                pathLabels.Insert(0, NameOf(k));
                if (k == Root) break;
            }
            Path.SetPath(pathKeys, pathLabels);
        }

        // a crumb picked: that folder is the one in use, and the folder below it on the old path closes
        void OnPathGo(ValueChange<string> change)
        {
            string target = change.New;
            string below = null;
            for (string k = Current; k != null && k != target; k = parentOf.TryGetValue(k, out string p) ? p : null) below = k;
            Current = target;
            if (below != null) Tree.Close(below, change.Source, change.Reason);
            // the folder below closing made its parent current: the same folder
            Current = target;
            UpdatePath();
        }

        /// <summary>Makes <paramref name="folder"/> (a folder of the tree, or the root) the folder in use, opening it; false when it isn't one or the picker is disabled.</summary>
        public bool Go(string folder, ChangeSource source)
        {
            if (!Enabled || folder == null || (folder != Root && !parentOf.ContainsKey(folder))) return false;
            if (folder != Root) Tree.Reveal(folder);
            if (folder != Root && !Tree.IsOpen(folder)) Tree.Open(folder, source, ChangeReason.ItemPress);
            SetCurrent(folder);
            return true;
        }

        // ---- the selection ----

        /// <summary>
        /// A press on the row of <paramref name="key"/>: a file is selected (its folder becomes the one in use), a folder opens or
        /// closes. False when the picker is disabled, the key isn't a shown row, or nothing changed.
        /// </summary>
        public bool Select(string key, ChangeSource source)
        {
            TreeNode<FileEntry> n = Tree.Get(key);
            if (!Enabled || n == null || n.Value.IsPlaceholder || !IsShown(key)) return false;
            if (n.IsBranch) return Tree.Toggle(key, source, ChangeReason.ItemPress);
            if (n.Parent != null && n.Parent.Key != Current) SetCurrent(n.Parent.Key);
            else if (n.Parent == null && Current != Root) SetCurrent(Root);
            return SetSelected(key, source, ChangeReason.ItemPress);
        }

        /// <summary>Whether the row of <paramref name="key"/> shows now: every folder above it is open, and a search matches a file.</summary>
        public bool IsShown(string key)
        {
            TreeNode<FileEntry> n = Tree.Get(key);
            if (n == null) return false;
            if (Tree.Searching && !n.IsBranch && !n.Matched) return false;
            for (TreeNode<FileEntry> p = n.Parent; p != null; p = p.Parent)
                if (!Tree.IsOpen(p.Key)) return false;
            return true;
        }

        /// <summary>
        /// Selects (or, with null, clears) a file without a press: the folders above it open, so its row shows, and its folder becomes
        /// the one in use. False for something that isn't a file of the tree.
        /// </summary>
        public bool SelectFile(string key, ChangeSource source)
        {
            if (!Enabled) return false;
            if (key == null) return SetSelected(null, source, ChangeReasons.Of(source));
            TreeNode<FileEntry> n = Tree.Get(key);
            if (n == null || n.IsBranch || n.Value.IsPlaceholder) return false;
            string folder = n.Parent != null ? n.Parent.Key : Root;
            // the file's own folder and those above it (opening one lists and rebuilds the tree: only keys are kept across it)
            Tree.Reveal(key);
            SetCurrent(folder);
            return SetSelected(key, source, ChangeReasons.Of(source));
        }

        bool SetSelected(string key, ChangeSource source, ChangeReason reason)
        {
            if (key == Selected) return false;
            string old = Selected;
            Selected = key;
            LastSource = source;
            LastReason = reason;
            clock.Bump();
            using (CommitPath.Because(reason)) ValueChanged?.Invoke(new ValueChange<string>(old, key, source, reason));
            return true;
        }

        /// <summary>Whether <see cref="Confirm"/> would pick a file now: one is selected and the picker is enabled.</summary>
        public bool CanConfirm => Selected != null && Enabled;

        /// <summary>Picks the selected file (<see cref="Picked"/>); false without one.</summary>
        public bool Confirm(ChangeSource source)
        {
            if (!CanConfirm) return false;
            LastSource = source;
            Picked?.Invoke(Selected, source);
            return true;
        }

        // ---- part props ----

        /// <summary>The slots of the tree, its rows, the path and the confirm button.</summary>
        public const int TreeSlot = 0, NodeSlot = 1, PathSlot = 2, ConfirmSlot = 3;

        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Re-reads the enabled state (the view calls it once a frame). True when the parts' flags changed.</summary>
        public bool Sync()
        {
            int before = clock.Version;
            clock.Touch(PartsClock.Mix(Enabled ? 1 : 0, CanConfirm ? 1 : 0));
            Path.Sync();
            return clock.Version != before;
        }

        public int SlotCount => 4;

        public PartSlot Slot(int slot) =>
            (slots ?? (slots = new[]
            {
                new PartSlot("tree", PartRole.Tree),
                new PartSlot("node", PartRole.TreeItem, true, nameOf: i => "node." + Tree.VisibleRows[i].Node.Key, style: StyleParts.ListRow),
                new PartSlot("path", PartRole.Navigation),
                new PartSlot("confirm", PartRole.Button, style: StyleParts.Button)
            }))[slot];

        public int ItemCount(int slot) => slot == TreeSlot || slot == PathSlot || slot == ConfirmSlot ? 1 : slot == NodeSlot ? Tree.VisibleRows.Count : 0;

        /// <summary>A row: the tree's (Expanded while open), the selected file On. The tree and the path: Disabled with the picker. Confirm: Disabled until a file is selected.</summary>
        public PartFlags Flags(int slot, int item)
        {
            PartFlags off = PartProps.If(!Enabled, PartFlags.Disabled);
            if (slot == ConfirmSlot) return PartProps.If(!CanConfirm, PartFlags.Disabled);
            if (slot != NodeSlot) return off;
            IReadOnlyList<TreeRow<FileEntry>> rows = Tree.VisibleRows;
            if (item < 0 || item >= rows.Count) return PartFlags.None;
            TreeRow<FileEntry> r = rows[item];
            return off | PartProps.If(r.Open, PartFlags.Expanded) | PartProps.If(r.Node.Key == Selected, PartFlags.On);
        }

        public string LabelOf(int slot, int item)
        {
            if (slot == PathSlot) return Path.Label;
            if (slot == ConfirmSlot) return ConfirmLabel;
            if (slot != NodeSlot) return Label;
            IReadOnlyList<TreeRow<FileEntry>> rows = Tree.VisibleRows;
            return item >= 0 && item < rows.Count ? rows[item].Node.Label : null;
        }

        /// <summary>What the confirm button is called (a view gives its localized text).</summary>
        public string ConfirmLabel { get; set; } = "OK";

        /// <summary>A press on a row is <see cref="Select"/>; on confirm it is <see cref="Confirm"/>.</summary>
        public bool Press(int slot, int item, ChangeSource source)
        {
            if (slot == ConfirmSlot) return Confirm(source);
            IReadOnlyList<TreeRow<FileEntry>> rows = Tree.VisibleRows;
            return slot == NodeSlot && item >= 0 && item < rows.Count && Select(rows[item].Node.Key, source);
        }

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>A picker has no key (the keys that would move through a tree are KSP's flight keys): false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;

        /// <summary>No key: false. (The shape every model that could read one has; a picker's keys are the dialog's.)</summary>
        public bool Key(PartKey key, ChangeSource source) => false;
    }
}
