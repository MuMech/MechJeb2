// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// A tree drawn from a <see cref="TreeCollection{T}"/> on a <see cref="VirtualList{TRow}"/>: one ListRow per visible row,
    /// indented by its depth, a branch with a fold chevron (down: open, right: closed) and its label in the header colour. Only the
    /// rows in view are built.
    /// <list type="bullet">
    /// <item>A click on a branch's row folds it (<see cref="Fold"/>): the rows under it are inserted or removed below it, the rows
    /// in view stay where they are. A click on a leaf calls the host's <c>leafClick</c>.</item>
    /// <item>No key folds or moves: the tree's keys (Left, Right, Up, Down, <c>*</c>) are KSP's flight and camera keys, and a list
    /// row holds no keyboard lock. Keyboard and agent folds call the model (<see cref="TreeCollection{T}.Toggle"/>); the list follows
    /// the model's <see cref="TreeCollection{T}.Version"/> once a frame.</item>
    /// <item>After a search (<see cref="Find"/>) the list shows the results from the top; while a search matches nothing it has
    /// no row, so its <see cref="VirtualList{TRow}.EmptyLabel"/> shows.</item>
    /// <item>Each row is as high as its text wrapped at the list's width less its indent (measured once per text and depth,
    /// cached until a restyle or a width change).</item>
    /// <item>A row's index changes with every fold: a handler asks <see cref="VirtualList{TRow}.IndexOf"/> at the click.</item>
    /// <item>Two opt-in additions, off by default (a tree without them is drawn and behaves as before): <see cref="Checks"/> puts a check
    /// box before each row, painted from the tree's part flags (On: all the leaves under it are checked, Mixed: some) through a
    /// <see cref="PartBinder"/>; a press on it is <see cref="TreeCollection{T}.ToggleCheck(string, ChangeSource)"/>, which checks or unchecks
    /// the node and everything under it. <see cref="Reorder"/> lets a drag on a row move it among its siblings
    /// (<see cref="TreeReorder{T}"/> through <see cref="ListDrag.ForReorder"/>: the rows of other parents are walls).</item>
    /// </list>
    /// KodeUI has no tree widget: it compiles alone, without KodeKit's models.
    /// </summary>
    public sealed class TreeList<T>
    {
        sealed class Parts
        {
            public Image Chevron;
            public LayoutElement ChevronLayout;
            public TMP_Text Label;
            public RectOffset Padding;
            public bool Branch;

            // the row's own look: its part is a list row, or a branch's list row (the header colour), so a binder's flags and the
            // skin's rules decide the label's colour and nothing paints it by hand
            public StyledPart Row;

            // the check box of a tree with checks: made when the row first shows it
            public StyledPart Check;

            // the key of the node the box is named after
            public string CheckKey;
        }

        const int BasePadding = 8;

        public readonly TreeCollection<T> Tree;
        public readonly VirtualList<UIButton> List;

        readonly KodeWindow window;
        readonly Func<TreeRow<T>, string> text;
        readonly Action<TreeNode<T>, int> leafClick;
        readonly Dictionary<UIButton, Parts> parts = new Dictionary<UIButton, Parts>();
        readonly List<Dictionary<string, float>> heights = new List<Dictionary<string, float>>();
        int shownVersion;
        Theme theme;
        float chevronSize = 10, spacing, checkSize = 13;
        float atWidth = -1, rowPadding;
        int atStyle = -1;
        bool checks;
        PartBinder checkBinder;
        TreeReorder<T> reorder;
        ListDrag drag;

        /// <summary>Called after a click folded a branch (the rows below it moved): a drag on the list's rows ends here.</summary>
        public event Action Folded;

        /// <summary>
        /// A tree's list in a part; null where the window draws no tree (a headless one, which has no rows to fold): the caller
        /// then lists the tree's items flat.
        /// </summary>
        public static TreeList<T> On(KodeWindow w, KodeKit.Headless.IPart parent, float height, TreeCollection<T> tree, Func<TreeRow<T>, string> text,
            Action<TreeNode<T>, int> leafClick)
        {
            // no node either: the flat list the caller makes in its place has the node a page reads
            if (KodeWindow.InHeadless(parent)) return null;
            TreeList<T> made = null;
            KodeWindow.Render(SpecRecorders.Container(parent, SpecKinds.List), new SpecArgs
            {
                Build = (ui, n) =>
                {
                    made = new TreeList<T>(w, ui, height, tree, text, leafClick, n);
                    return made.List.View.gameObject;
                }
            });
            return made;
        }

        /// <param name="height">The list's height, as <see cref="KodeWindow.ScrollList"/>'s.</param>
        /// <param name="text">A visible row's text.</param>
        /// <param name="leafClick">A click on a leaf: its node and its visible row.</param>
        public TreeList(KodeWindow w, UIObject parent, float height, TreeCollection<T> tree, Func<TreeRow<T>, string> text, Action<TreeNode<T>, int> leafClick)
            : this(w, parent, height, tree, text, leafClick, null)
        {
        }

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        TreeList(KodeWindow w, UIObject parent, float height, TreeCollection<T> tree, Func<TreeRow<T>, string> text, Action<TreeNode<T>, int> leafClick,
            SpecNode from)
        {
            Tree = tree ?? throw new ArgumentNullException(nameof(tree));
            window = w;
            // its description's label: the window's title unless the host named the tree
            if (string.IsNullOrEmpty(tree.Label)) tree.Label = w.Behaviour.Frame.Label;
            this.text = text ?? throw new ArgumentNullException(nameof(text));
            this.leafClick = leafClick;
            shownVersion = tree.Version;
            List = new VirtualList<UIButton>(height, RowCount, Create, b => b.rectTransform, Bind);
            List.DrawIn(w, parent, from);
            // the list's node is the tree's: its model is the collection
            KodeKit.Headless.SpecNode node = w.NodeOf(List.View.gameObject);
            if (node != null) node.Model = tree;
            KodeWindow.Styled(List.View.gameObject, th =>
            {
                theme = th;
                float size = Mathf.Round(th.FontSize * 0.75f), box = Mathf.Round(th.FontSize * 0.9f);
                bool sameBox = box == checkSize || !checks;
                checkSize = box;
                if (size == chevronSize && sameBox) return;
                chevronSize = size;
                // a new indent: every row's padding again
                List.Rebind();
            });

            // a row's height is its text's wrapped height (at the width its indent leaves) plus the row's padding, found from row 0
            List.SetRowHeights((i, width) =>
            {
                IReadOnlyList<TreeRow<T>> rows = Tree.VisibleRows;
                if (i >= rows.Count) return List.Model.RowHeight;
                if (width != atWidth || List.StyleVersion != atStyle)
                {
                    atWidth = width;
                    atStyle = List.StyleVersion;
                    foreach (Dictionary<string, float> d in heights) d.Clear();
                    theme = KodeWindow.ThemeOf(List.View.gameObject);
                    rowPadding = List.Model.RowHeight - TextMeasure.Measure(text(rows[0]) ?? "", theme, WrapWidth(rows[0], width)).y;
                }
                TreeRow<T> r = rows[i];
                int slot = r.Depth * 2 + (r.Node.IsBranch ? 1 : 0);
                while (heights.Count <= slot) heights.Add(new Dictionary<string, float>());
                string t = text(r) ?? "";
                if (heights[slot].TryGetValue(t, out float h)) return h;
                h = TextMeasure.Measure(t, theme, WrapWidth(r, width)).y + rowPadding;
                heights[slot][t] = h;
                return h;
            });
            w.AddSync(Sync);
        }

        /// <summary>The rows the list shows: the visible rows, or none while a search matches nothing.</summary>
        public int RowCount => Tree.Searching && Tree.MatchCount == 0 ? 0 : Tree.VisibleRows.Count;

        float Indent => chevronSize + spacing;

        int LeftPadding(int depth) => BasePadding + Mathf.RoundToInt(depth * Indent);

        // the text's width in a row: the row less its padding and, on a branch, the chevron
        float WrapWidth(TreeRow<T> r, float width) =>
            Math.Max(1, width - LeftPadding(r.Depth) - BasePadding - (r.Node.IsBranch ? chevronSize + spacing : 0) - (checks ? checkSize + spacing : 0));

        UIButton Create(UIObject content)
        {
            UIButton b = null;
            b = KodeWindow.ListRow(content, "", () =>
            {
                int i = List.IndexOf(b);
                if (i >= 0) Click(i);
            });
            var go = new GameObject("Chevron", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = b.gameObject.layer };
            go.transform.SetParent(b.Content.transform, false);
            go.transform.SetSiblingIndex(0);
            var p = new Parts
            {
                Chevron = go.GetComponent<Image>(),
                ChevronLayout = go.GetComponent<LayoutElement>(),
                Label = b.GetComponentInChildren<TMP_Text>(true),
                Row = b.GetComponent<StyledPart>(),
                Padding = b.Content.layoutGroup.padding
            };
            p.Chevron.sprite = Sprites.ChevronDown;
            p.Chevron.raycastTarget = false;
            p.Chevron.preserveAspect = true;
            if (b.Content.layoutGroup is HorizontalOrVerticalLayoutGroup g) spacing = g.spacing;
            parts[b] = p;
            // the chevron's size and colour (the label's colour is the row part's)
            KodeWindow.Styled(b.gameObject, th =>
            {
                float size = Mathf.Round(th.FontSize * 0.75f);
                p.ChevronLayout.minWidth = p.ChevronLayout.preferredWidth = p.ChevronLayout.minHeight = p.ChevronLayout.preferredHeight = size;
                p.Chevron.color = th.Header;
            });
            return b;
        }

        void Bind(UIButton b, int i)
        {
            IReadOnlyList<TreeRow<T>> rows = Tree.VisibleRows;
            if (i >= rows.Count || !parts.TryGetValue(b, out Parts p)) return;
            TreeRow<T> r = rows[i];
            p.Branch = r.Node.IsBranch;
            int left = LeftPadding(r.Depth);
            if (p.Padding.left != left)
            {
                p.Padding.left = left;
                LayoutRebuilder.MarkLayoutForRebuild(b.Content.rectTransform);
            }
            // a leaf has no chevron slot: its text lines up with its parent's
            if (p.ChevronLayout.ignoreLayout == p.Branch) p.ChevronLayout.ignoreLayout = !p.Branch;
            p.Chevron.enabled = r.Expandable;
            p.Chevron.rectTransform.localRotation = Quaternion.Euler(0, 0, r.Open ? 0 : 90);
            b.Text(text(r));
            // a branch's list row has the header colour in the skin's rules; a part whose name is kept repaints nothing
            if (p.Row != null) p.Row.Part = p.Branch ? StyleParts.TreeBranch : StyleParts.ListRow;
            if (!checks) return;
            if (p.Check == null) MakeCheck(b, p);
            // the bridge's id of the box follows the row's key: "check.<key>", whichever pooled row shows it
            if (p.CheckKey != r.Node.Key)
            {
                p.CheckKey = r.Node.Key;
                KodeWindow.NameButton(p.Check.gameObject, "check." + r.Node.Key);
            }
            // the row's check as the node it shows now (None, Some or All)
            checkBinder.PaintItem(TreeCollection<T>.NodeSlot, i, p.Check);
        }

        // ---- checks ----

        /// <summary>
        /// A check box before each row: On when every leaf under the node is checked, Mixed (the Highlighted look) when some are. A press
        /// on it checks or unchecks the node and all under it (<see cref="TreeCollection{T}.ToggleCheck(string, ChangeSource)"/>); the
        /// checks are the tree's state, kept by key across a rebuilt view. Returns the list.
        /// </summary>
        public TreeList<T> Checks()
        {
            if (checks) return this;
            checks = true;
            // the boxes follow the tree's part flags: one repaint per change of the tree, no per-frame work
            checkBinder = new PartBinder(Tree, StyleStates.FromModel, look: StyleStates.FromCheck).BindRows(TreeCollection<T>.NodeSlot, CheckAt);
            // the view went with its window: the binder stops listening to a tree that outlives it
            if (List.View != null) DestroyHook.On(List.View.gameObject, DetachChecks);
            // the text of every row wraps narrower now: measured again
            atWidth = -1;
            List.Rebind();
            return this;
        }

        void DetachChecks()
        {
            if (checkBinder == null) return;
            checkBinder.Detach();
            checkBinder = null;
            checks = false;
        }

        /// <summary>Whether the rows have check boxes.</summary>
        public bool HasChecks => checks;

        StyledPart CheckAt(int row)
        {
            UIButton b = List.RowAt(row);
            return b != null && parts.TryGetValue(b, out Parts p) ? p.Check : null;
        }

        /// <summary>The check box of visible row <paramref name="row"/> while it is shown (a test or the agent presses it), or null.</summary>
        public GameObject CheckOf(int row) => CheckAt(row)?.gameObject;

        void MakeCheck(UIButton b, Parts p)
        {
            int layer = b.gameObject.layer;
            var go = new GameObject("Check", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(Button)) { layer = layer };
            go.transform.SetParent(b.Content.transform, false);
            go.transform.SetSiblingIndex(1);
            var le = go.GetComponent<LayoutElement>();
            var img = go.GetComponent<Image>();
            Button press = KodeWindow.NoSelect(go.GetComponent<Button>());
            press.onClick.AddListener(() =>
            {
                int i = List.IndexOf(b);
                if (i >= 0) ToggleCheck(i);
            });
            KodeWindow.Styled(go, th => le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = Mathf.Round(th.FontSize * 0.9f));
            p.Check = StyledPart.Add(go, StyleParts.TreeCheck, img, press);

            // a tick for All, a dash for Some: the skin's rules show one of them
            var tick = new GameObject("Tick", typeof(RectTransform), typeof(Image)) { layer = layer };
            tick.transform.SetParent(go.transform, false);
            Stretch((RectTransform)tick.transform, 0.12f);
            var tickImage = tick.GetComponent<Image>();
            tickImage.sprite = Sprites.Tick;
            tickImage.raycastTarget = false;
            tickImage.preserveAspect = true;
            p.Check.Follower(tick, StyleParts.TreeCheckTick, tickImage);
            var dash = new GameObject("Dash", typeof(RectTransform), typeof(Image)) { layer = layer };
            dash.transform.SetParent(go.transform, false);
            var drt = (RectTransform)dash.transform;
            drt.anchorMin = new Vector2(0.25f, 0.42f);
            drt.anchorMax = new Vector2(0.75f, 0.58f);
            drt.offsetMin = drt.offsetMax = Vector2.zero;
            var dashImage = dash.GetComponent<Image>();
            dashImage.raycastTarget = false;
            p.Check.Follower(dash, StyleParts.TreeCheckDash, dashImage);
        }

        static void Stretch(RectTransform rt, float inset)
        {
            rt.anchorMin = new Vector2(inset, inset);
            rt.anchorMax = new Vector2(1 - inset, 1 - inset);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>A press on the check box of visible row <paramref name="row"/>: the node and all under it are checked, or unchecked when all were. False when nothing changed.</summary>
        public bool ToggleCheck(int row)
        {
            IReadOnlyList<TreeRow<T>> rows = Tree.VisibleRows;
            if (!checks || row < 0 || row >= rows.Count) return false;
            bool changed = Tree.ToggleCheck(rows[row].Node.Key, KodeWindow.Pointer);
            // a check moves no row: the boxes repaint from the tree's part flags, the list isn't rebuilt
            shownVersion = Tree.Version;
            return changed;
        }

        // ---- reorder ----

        /// <summary>
        /// A drag on a row moves it among its siblings (a branch with all under it): <see cref="ListDrag.ForReorder"/> over a
        /// <see cref="TreeReorder{T}"/>. A fold cancels a drag in progress. Returns the list.
        /// </summary>
        public TreeList<T> Reorder()
        {
            if (reorder != null) return this;
            reorder = new TreeReorder<T>(Tree);
            drag = ListDrag.ForReorder(window, List, reorder.Model, row =>
            {
                IReadOnlyList<TreeRow<T>> rows = Tree.VisibleRows;
                return row >= 0 && row < rows.Count ? text(rows[row]) : "";
            });
            Folded += drag.Cancel;
            return this;
        }

        /// <summary>The model of the drag (null until <see cref="Reorder"/>): its <see cref="TreeReorder{T}.Moved"/> and <see cref="TreeReorder{T}.ValueChanged"/> report a drop.</summary>
        public TreeReorder<T> Reorderer => reorder;

        /// <summary>The drag's view (the indicator and the label by the pointer), null until <see cref="Reorder"/>.</summary>
        public ListDrag Drag => drag;

        void Click(int i)
        {
            IReadOnlyList<TreeRow<T>> rows = Tree.VisibleRows;
            if (i >= rows.Count) return;
            TreeRow<T> r = rows[i];
            if (r.Node.IsBranch) Fold(i);
            else leafClick?.Invoke(r.Node, i);
        }

        /// <summary>Opens or closes the branch at visible row <paramref name="row"/> (a click on it); false when nothing changed.</summary>
        public bool Fold(int row)
        {
            IReadOnlyList<TreeRow<T>> rows = Tree.VisibleRows;
            if (row < 0 || row >= rows.Count) return false;
            int before = RowCount;
            if (!Tree.Toggle(rows[row].Node.Key, KodeWindow.Pointer)) return false;
            int after = RowCount;
            shownVersion = Tree.Version;
            Folded?.Invoke();
            // the rows under the branch, inserted or removed below it: the rows in view keep their place
            if (after > before) List.Inserted(row + 1, after - before);
            else if (after < before) List.Removed(row + 1, before - after);
            else List.Rebind();
            return true;
        }

        /// <summary>A search (or its end, for an empty query): the tree filtered and folded by the model, the list shown from the top.</summary>
        public int Find(string query)
        {
            int found = Tree.Find(query);
            Refresh(true);
            return found;
        }

        /// <summary>The tree changed (a search, an agent's fold): the list takes its rows again, from the top when <paramref name="toTop"/>.</summary>
        public void Refresh(bool toTop)
        {
            shownVersion = Tree.Version;
            List.SetCount(RowCount);
            if (toTop) List.ScrollTo(0, ScrollAlign.Start);
            List.Rebind();
        }

        // once a frame: a change made through the model elsewhere (an agent) shows
        void Sync()
        {
            if (List.View == null) return;
            if (shownVersion != Tree.Version) Refresh(false);
        }
    }
}
