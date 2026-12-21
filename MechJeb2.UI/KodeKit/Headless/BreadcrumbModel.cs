#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here (see ChoiceModel.cs).
namespace KodeKit.Headless
{
    /// <summary>
    /// A path of places, root first, as a breadcrumb (a file picker's folders, a tree node's ancestors): each crumb a link to its place,
    /// the last one the place now. Without Unity; KodeKit's <c>Breadcrumb</c> draws it.
    /// <list type="bullet">
    /// <item>The path is the host's: <see cref="SetPath(IReadOnlyList{string}, IReadOnlyList{string})"/> from a list of keys (and the
    /// labels shown), or <see cref="SetPath{T}"/> from a <see cref="TreeCollection{T}"/> node (its ancestors, then itself). A path
    /// with no crumb has no <see cref="Value"/>.</item>
    /// <item><see cref="Go"/> picks an ancestor: the path is cut after it, <see cref="Value"/> is its key and
    /// <see cref="ValueChanged"/> reports it with the reason <see cref="ChangeReason.ItemPress"/>. The last crumb is the place now: going
    /// to it, to a crumb that isn't there or while the breadcrumb is disabled does nothing and returns false.</item>
    /// <item>A path longer than <see cref="MaxShown"/> keeps its first crumb and its last <c>MaxShown - 2</c> and folds the ones between
    /// into one entry (<see cref="IsFolded"/>, <see cref="FoldedCount"/>). Pressing it raises <see cref="MoreRequested"/>; the view
    /// opens a menu of <see cref="FoldedEntries"/> (each is a <see cref="Go"/>) and tells the model while it is open
    /// (<see cref="SetMoreOpen"/>: the entry is Expanded).</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the navigation, a link per shown crumb named <c>crumb.</c> + its index in the path
    /// (the last one On and Current), and <c>more</c> while folded. A breadcrumb is pointer-only: <see cref="Key"/> is for the bridge and
    /// the tests (Left goes up one place).</item>
    /// </list>
    /// </summary>
    public sealed class BreadcrumbModel : IPartProps
    {
        readonly List<string> keys = new List<string>();
        readonly List<string> labels = new List<string>();
        readonly Func<bool> enabled;
        readonly PartsClock clock = new PartsClock();
        PartSlot[] slots;
        int maxShown;

        public BreadcrumbModel(int maxShown = 4, Func<bool> enabled = null)
        {
            this.maxShown = Math.Max(3, maxShown);
            this.enabled = enabled;
        }

        /// <summary>What the breadcrumb is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        /// <summary>What the folded entry is called (a view gives its localized text).</summary>
        public string MoreLabel { get; set; } = "…";

        /// <summary>How many entries show at most, the folded one included (at least 3: the first crumb, the fold, the last).</summary>
        public int MaxShown
        {
            get => maxShown;
            set
            {
                value = Math.Max(3, value);
                if (value == maxShown) return;
                maxShown = value;
                Version++;
                Touch();
            }
        }

        /// <summary>Whether a crumb can be picked now.</summary>
        public bool Enabled => enabled == null || enabled();

        /// <summary>The source of the last <see cref="Go"/>.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>Why: <see cref="ChangeReason.ItemPress"/> after a <see cref="Go"/>, <see cref="ChangeReason.Unspecified"/> before.</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Unspecified;

        /// <summary>Moves with every change of the path, <see cref="MaxShown"/> or the fold's open state.</summary>
        public int Version { get; private set; }

        /// <summary>A <see cref="Go"/> changed the place: the key of the place before and after, its source and reason (ItemPress).</summary>
        public event Action<ValueChange<string>> ValueChanged;

        /// <summary>The folded entry was pressed: the host opens a menu of <see cref="FoldedEntries"/>.</summary>
        public event Action<ChangeSource> MoreRequested;

        // ---- the path ----

        public int Count => keys.Count;

        /// <summary>The key of the place now (the last crumb), or null when the path is empty.</summary>
        public string Value => keys.Count == 0 ? null : keys[keys.Count - 1];

        public string KeyAt(int index) => index >= 0 && index < keys.Count ? keys[index] : null;

        public string LabelAt(int index) => index >= 0 && index < labels.Count ? labels[index] : null;

        /// <summary>The path from <paramref name="pathKeys"/>, root first; <paramref name="pathLabels"/> (the same length) is what each crumb shows, else its key.</summary>
        public void SetPath(IReadOnlyList<string> pathKeys, IReadOnlyList<string> pathLabels = null)
        {
            keys.Clear();
            labels.Clear();
            int n = pathKeys == null ? 0 : pathKeys.Count;
            for (int i = 0; i < n; i++)
            {
                keys.Add(pathKeys[i] ?? "");
                labels.Add(pathLabels != null && i < pathLabels.Count && pathLabels[i] != null ? pathLabels[i] : pathKeys[i] ?? "");
            }
            Version++;
            Touch();
        }

        /// <summary>The path to the node <paramref name="key"/> of <paramref name="tree"/>: its ancestors from the root, then itself, labelled with the nodes' labels. An unknown key gives an empty path.</summary>
        public void SetPath<T>(TreeCollection<T> tree, string key)
        {
            var path = new List<TreeNode<T>>();
            for (TreeNode<T> n = tree?.Get(key); n != null; n = n.Parent) path.Insert(0, n);
            keys.Clear();
            labels.Clear();
            for (int i = 0; i < path.Count; i++)
            {
                keys.Add(path[i].Key);
                labels.Add(path[i].Label);
            }
            Version++;
            Touch();
        }

        // ---- the fold ----

        /// <summary>Whether the path has more crumbs than <see cref="MaxShown"/> shows.</summary>
        public bool IsFolded => keys.Count > maxShown;

        /// <summary>How many crumbs the fold holds (the ones after the first).</summary>
        public int FoldedCount => IsFolded ? keys.Count - 1 - (maxShown - 2) : 0;

        /// <summary>How many crumbs show (the folded entry not counted).</summary>
        public int ShownCount => keys.Count - FoldedCount;

        /// <summary>The index in the path of the <paramref name="shown"/>th crumb drawn (0 first; the folded entry sits after it).</summary>
        public int PathIndexOf(int shown) => shown <= 0 ? 0 : FoldedCount + shown;

        /// <summary>Whether the folded entry's menu is open (the view tells it).</summary>
        public bool MoreOpen { get; private set; }

        /// <summary>The view opened or closed the folded entry's menu.</summary>
        public void SetMoreOpen(bool open)
        {
            if (open == MoreOpen) return;
            MoreOpen = open;
            Version++;
            Touch();
        }

        /// <summary>Appends a menu entry for each folded crumb, nearest the root first; picking one is <see cref="Go"/>.</summary>
        public void FoldedEntries(List<MenuEntry> into)
        {
            int first = 1, n = FoldedCount;
            for (int k = 0; k < n; k++)
            {
                int index = first + k;
                into.Add(MenuEntry.Item(labels[index], source => Go(index, source), () => Enabled));
            }
        }

        // ---- going up ----

        /// <summary>
        /// Picks crumb <paramref name="index"/>: the path is cut after it. False when it is the place now, isn't there, or the
        /// breadcrumb is disabled.
        /// </summary>
        public bool Go(int index, ChangeSource source)
        {
            if (!Enabled || index < 0 || index >= keys.Count - 1) return false;
            string old = Value;
            keys.RemoveRange(index + 1, keys.Count - index - 1);
            labels.RemoveRange(index + 1, labels.Count - index - 1);
            LastSource = source;
            LastReason = ChangeReason.ItemPress;
            Version++;
            if (MoreOpen) MoreOpen = false;
            Touch();
            using (CommitPath.Because(ChangeReason.ItemPress)) ValueChanged?.Invoke(new ValueChange<string>(old, Value, source, ChangeReason.ItemPress));
            return true;
        }

        /// <summary>A key as the bridge or a test sends it: Left goes up one place. Nothing else is read (no scope: a breadcrumb is pointer-only in game).</summary>
        public bool Key(PartKey key, ChangeSource source) => key == PartKey.Left && Go(keys.Count - 2, source);

        // ---- part props ----

        /// <summary>The slots of the navigation, its crumbs and its folded entry.</summary>
        public const int NavSlot = 0, CrumbSlot = 1, MoreSlot = 2;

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
            Touch();
            return clock.Version != before;
        }

        void Touch() => clock.Touch(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(Version, Enabled ? 1 : 0), MoreOpen ? 1 : 0), keys.Count));

        public int SlotCount => 3;

        public PartSlot Slot(int slot) =>
            (slots ?? (slots = new[]
            {
                new PartSlot("breadcrumb", PartRole.Navigation),
                new PartSlot("crumb", PartRole.Link, true, nameOf: i => "crumb." + PathIndexOf(i), style: StyleParts.Crumb),
                new PartSlot("more", PartRole.Button, style: StyleParts.Crumb)
            }))[slot];

        public int ItemCount(int slot) => slot == NavSlot ? 1 : slot == CrumbSlot ? ShownCount : slot == MoreSlot && IsFolded ? 1 : 0;

        /// <summary>The navigation and the folded entry: Disabled with the breadcrumb (the entry Expanded while its menu is open). A crumb: Disabled with it; the last On and Current.</summary>
        public PartFlags Flags(int slot, int item)
        {
            PartFlags off = PartProps.If(!Enabled, PartFlags.Disabled);
            if (slot == CrumbSlot) return off | PartProps.If(PathIndexOf(item) == keys.Count - 1, PartFlags.On | PartFlags.Current);
            if (slot == MoreSlot) return off | PartProps.If(MoreOpen, PartFlags.Expanded);
            return off;
        }

        public string LabelOf(int slot, int item) => slot == CrumbSlot ? LabelAt(PathIndexOf(item)) : slot == MoreSlot ? MoreLabel : Label;

        /// <summary>A press on a crumb is <see cref="Go"/>; on the folded entry it raises <see cref="MoreRequested"/>.</summary>
        public bool Press(int slot, int item, ChangeSource source)
        {
            if (!Enabled) return false;
            if (slot == CrumbSlot) return item >= 0 && item < ShownCount && Go(PathIndexOf(item), source);
            if (slot != MoreSlot || !IsFolded) return false;
            MoreRequested?.Invoke(source);
            return true;
        }

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
