using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using KodeKit.Headless;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit.Agent
{
    /// <summary>
    /// One control on screen as the bridge lists it: a value control (a commit target and the model that draws it), a button, a
    /// folding header, a read-out, a meter, a table or the open dialog. Made fresh for each request: nothing is registered while windows are built.
    /// </summary>
    public sealed class Control
    {
        /// <summary>
        /// "w3.Switch#2" (a commit target: its window and key), "w3.b4" (a button), "w3.d1", "w3.r7", "w3.m2" (a meter), "w3.p0" (a pips
        /// row), "w3.t0", "w3.s1" (a scroll list), or "dialog". A ref stays with its control for the window's life and is never given to another (<see cref="StableRefs"/>).
        /// </summary>
        public string Ref;

        /// <summary>The ControlInfo kinds, and button, disclosure, readout, meter, table, scroll, dialog, palette.</summary>
        public string Kind;

        /// <summary>
        /// The control's name in every language, given as a step's "id": a commit target's <see cref="CommitTarget.Id"/> (its label's
        /// '#key'), a button's (<see cref="KodeWindow.NameButton"/>: its text's or its tooltip's '#key', numbered "/2" when the
        /// window has another), or a scroll list's '#key' label. Null: none (a button with a plain text or only an icon).
        /// </summary>
        public string Id;

        /// <summary>Its window's <see cref="KodeWindow.ModuleName"/> (null for the dialog, the palette, or a window without one).</summary>
        public string Module;

        public string Label, Description, Value;
        public string[] Items, Sources;
        public string[] Actions;
        public bool Enabled = true, Invalid;

        /// <summary>A button whose action is under way (<see cref="KodeWindow.Pending"/>): listed as busy, with no action, and an act on it is refused.</summary>
        public bool Busy;

        public string Range;

        /// <summary>The error a form shows under the control (<see cref="ControlInfo.Error"/>); null: none.</summary>
        public string Error;

        public KodeWindow Window;
        public CommitTarget Target;
        public Button Button;
        public KodeWindow.Disclosure Disclosure;
        public TableGrid Table;
        public SplitView Split;
        public ScrollAreaView Scroll;
        public DialogModel Dialog;

        /// <summary>The node canvas a "canvas" control is.</summary>
        public NodeCanvasView Canvas;

        /// <summary>The open menu a "menu" control is (one level of it: the root, or the submenu it has open).</summary>
        public MenuModel Menu;

        /// <summary>The node of a mod's own kind this control is (<see cref="AgentKinds"/>; ref "w3.k&lt;n&gt;"), described and acted on through its hooks.</summary>
        public SpecNode Node;

        /// <summary>
        /// In a headless window (<see cref="KodeWindow.HeadlessSpec"/>), the node this control is: it has no <see cref="Anchor"/>, and a
        /// button or a folding header acts through its model (<see cref="ButtonModel"/>, <see cref="Fold"/>).
        /// </summary>
        public SpecNode Part;

        /// <summary>A headless window's button: pressed through its model.</summary>
        public ButtonModel ButtonModel;

        /// <summary>A headless window's folding header: folded through its model.</summary>
        public FoldModel Fold;

        public GameObject Anchor;
    }

    /// <summary>
    /// The agent bridge (ui-sdk's createAgent), for tests and full control of MechJeb: <see cref="Snapshot"/> lists the open windows
    /// and their controls, <see cref="Query"/> finds controls by text, <see cref="Act"/> runs steps on them, <see cref="Changes"/>
    /// reports the commits made since an earlier call, <see cref="Undo"/> undoes by source.
    /// <list type="bullet">
    /// <item>Value controls are the windows' commit targets: their kind, label, description and actions come from the target and the
    /// model that draws it (<see cref="ControlInfo"/>), and an action calls that model (<see cref="ControlActions"/>) inside
    /// <c>CommitPath.As(ChangeSource.Agent)</c>: each is a commit with the source Agent, on the path a click takes. A text is typed into
    /// its field as one edit (select, type, Enter), so the view's own end-of-edit listeners run as for a person.</item>
    /// <item>Buttons are pressed through uGUI's event system (down, up, click) inside the same scope; folding headers flip as a click;
    /// tables select rows and hide columns through their model (view state: no commit); the open dialog is answered through its model
    /// (its answer is no commit; the action it runs is).</item>
    /// <item>Where it acts as a person can: a hidden control is absent; a disabled one has no actions and refuses; while a dialog is
    /// open, only the dialog and the controls of its own window (what its content drew: a list to pick from) take a step (its blocker
    /// takes every click meant for the other windows), and undo is refused. Where it differs, on purpose: it acts on
    /// a control covered by another window or scrolled out of its list, runs up to <see cref="MaxSteps"/> steps in one frame, and undoes
    /// over every window's history, closed ones included.</item>
    /// <item>The change feed subscribes to <see cref="KodeWindow.AnyCommit"/> and <see cref="KodeWindow.AnySettled"/> while the bridge
    /// runs: one record per commit or continued gesture, and one when it settles, with its source (pointer, keyboard, agent, program,
    /// undo). Nothing is polled per frame.</item>
    /// <item>No confirmation step: the bridge is for tests and full control (<see cref="Allow"/> stays an optional hook).</item>
    /// <item>Main thread only; <see cref="AgentServer"/> brings HTTP requests here.</item>
    /// </list>
    /// </summary>
    public static partial class UiAgent
    {
        /// <summary>Asked before each step with the control, the action and its arguments; false refuses it. Default: everything.</summary>
        public static Func<Control, string, string[], bool> Allow = (c, action, args) => true;

        const ChangeSource Agent = ChangeSource.Agent;

        /// <summary>
        /// The protocol's version, in every answer: 2 (this bridge: ids, stable refs, the feed's types and session, 503 when no host
        /// pumps); #324's experiment had none. A client that needs a rule of a later version checks it.
        /// </summary>
        public const int Version = 2;

        /// <summary>
        /// Whether the bridge finds a window's controls through its description (<see cref="KodeWindow.Spec"/>, the default): each
        /// node's own object, in the tree's order, and for a node with no node inside it (a button, a read-out, a meter, and what a
        /// canvas, a list or a table draws itself) what its object holds. The rest is read from the nodes too: the buttons' ids
        /// (<see cref="SpecNode.Name"/>, <see cref="SpecNode.TextKey"/>, numbered in the walk's order), a button node's label and
        /// description (its model's text, <see cref="SpecNode.Tip"/>), a read-out's value (<see cref="SpecNode.Value"/>, or its
        /// <see cref="SpecNode.Chars"/>) and label (<see cref="SpecOutline.LabelNear"/>), a folding header's title and state, the
        /// layout and the styles (<see cref="WriteLayout"/>). False: the walk of the window's GameObjects it replaced, and their TMP
        /// texts, kept for one release so a test can compare the two snapshots. A mod's kinds (<see cref="AgentKinds"/>) come from the
        /// tree either way. Setting it drops the kept lists, so the next snapshot is found the new way.
        /// </summary>
        public static bool ReadsSpec
        {
            get => readsSpec;
            set
            {
                if (readsSpec == value) return;
                readsSpec = value;
                DropCaches();
            }
        }

        static bool readsSpec = true;

        // ---- windows and controls ----

        /// <summary>The windows on screen, oldest first.</summary>
        public static List<KodeWindow> OpenWindows()
        {
            var list = new List<KodeWindow>();
            IReadOnlyList<WindowBehaviour> shown = WindowBehaviour.Shown;
            for (int i = 0; i < shown.Count; i++)
            {
                WindowBehaviour b = shown[i];
                if (b != null && b.Window != null && b.isActiveAndEnabled && !list.Contains(b.Window)) list.Add(b.Window);
            }
            // the headless windows (shown in a web page only): open while they exist
            IReadOnlyList<KodeWindow> headless = KodeWindow.HeadlessWindows;
            for (int i = 0; i < headless.Count; i++) list.Add(headless[i]);
            list.Sort((a, b) => a.Serial.CompareTo(b.Serial));
            // the refs of windows gone are forgotten (a window's serial is never reused)
            if (refs.Windows > list.Count)
            {
                var open = new HashSet<int>();
                foreach (KodeWindow w in list) open.Add(w.Serial);
                refs.KeepOnly(open);
            }
            return list;
        }

        public static string RefOf(KodeWindow w) => "w" + w.Serial;

        public static string TitleOf(KodeWindow w) =>
            w.TitleText != null ? Clean(w.TitleText.tmpText.text) : w.IsHeadlessWindow ? Clean(KodeWindow.Loc(w.Commits.Name)) : RefOf(w);

        static readonly List<Transform> owned = new List<Transform>();

        // the numbers of the windows' buttons, headers, tables, scroll lists, read-outs and meters: an old ref names its control or none, never another
        static readonly StableRefs refs = new StableRefs();

        /// <summary>The controls of <paramref name="w"/> on screen, in build order: its targets, then its buttons, headers, tables, named scroll lists, read-outs and meters.</summary>
        public static List<Control> Collect(KodeWindow w)
        {
            if (w.IsHeadlessWindow) return CollectHeadless(w);
            var list = new List<Control>();
            string wref = RefOf(w);
            owned.Clear();
            foreach (CommitTarget t in w.Commits.Targets)
            {
                if (!(t.Control is Component c) || c == null) continue;
                owned.Add(c.transform);
                if (!c.gameObject.activeInHierarchy) continue;
                list.Add(FromTarget(w, wref, t, c));
            }
            // the window's own tree, then the panel of each of its popovers (on the overlay canvas, not under the window's root; only an
            // open one has active widgets): its widgets are this window's controls
            List<Transform> roots = Roots(w);
            if (!ReadsSpec) NameButtons(w, roots);
            // what the window holds, hidden included (Walk: through its description, or its GameObjects), then root by root what shows
            WindowCache found = collectScratch;
            found.Clear();
            Walk(w, found, roots, true);
            // with ReadsSpec the buttons' ids come from the walk's own list: no second walk of the window
            if (ReadsSpec) NameFrom(w, found);
            foreach (Transform root in roots)
            {
                foreach (Button b in found.Buttons)
                {
                    if (!Under(b, root)) continue;
                    Control c = FromButton(w, refs.Of(w.Serial, 'b', b.GetInstanceID()), b);
                    c.Id = IdOf(b);
                    list.Add(c);
                }
                foreach (KodeWindow.Disclosure d in found.Disclosures)
                    if (Under(d, root))
                        list.Add(new Control
                        {
                            Ref = refs.Of(w.Serial, 'd', d.GetInstanceID()), Kind = "disclosure", Window = w, Disclosure = d, Anchor = d.gameObject,
                            Label = Clean(KodeWindow.ShownLabel(FoldTitle(w, d))), Value = FoldOpen(w, d) ? "open" : "closed",
                            Actions = new[] { "expand", "collapse", "toggle" }
                        });
                foreach (TableGridHandle h in found.Tables)
                    if (Under(h, root) && h.Grid != null) list.Add(FromTable(w, refs.Of(w.Serial, 't', h.GetInstanceID()), h.Grid));
                foreach (SplitView v in found.Splits)
                    if (Under(v, root) && v.Model != null) list.Add(FromSplit(w, refs.Of(w.Serial, 'p', v.GetInstanceID()), v));
                // a scroll list only once its view named it for the agent (ScrollAreaView.Expose): every list would flood the snapshot
                foreach (ScrollAreaView v in found.Scrolls)
                    if (Under(v, root) && v.AgentLabel != null && v.Model != null) list.Add(FromScroll(w, refs.Of(w.Serial, 's', v.GetInstanceID()), v));
                // a node canvas (KodeWindow.NodeCanvas): its selection as the value, the verbs of ControlActions.Canvas
                foreach (NodeCanvasView.CanvasAreaHandler h in found.Canvases)
                    if (Under(h, root) && h.View != null) list.Add(FromCanvas(w, refs.Of(w.Serial, 'c', h.GetInstanceID()), h.View));
                for (int i = 0; i < found.Cells.Count; i++)
                {
                    Transform cell = found.Cells[i];
                    if (!Under(cell, root)) continue;
                    TMP_Text tx = cell.GetComponentInChildren<TMP_Text>();
                    if (tx == null) continue;
                    SpecNode n = found.CellNodes[i];
                    list.Add(new Control
                    {
                        Ref = refs.Of(w.Serial, 'r', cell.GetInstanceID()), Kind = "readout", Window = w, Anchor = cell.gameObject,
                        // a read-out's node: its label from its place in the description, its value as its factory records it; else what
                        // TMP shows (a CharText value, SetCharArray, never reaches .text)
                        Label = n != null ? SpecOutline.LabelNear(n, nodeText) : LabelNear(cell),
                        Value = n != null ? Clean(n.Value()) : Clean(tx.GetParsedText()), Actions = new string[0]
                    });
                }
                // a meter (KodeWindow.Meter): its sentence as the value (the label, the value, the scale, the bounds, the zone), read-only
                foreach (KodeWindow.MeterHandle m in found.Meters)
                    if (Under(m, root) && m.Model != null) list.Add(FromMeter(w, refs.Of(w.Serial, 'm', m.GetInstanceID()), m));
                // pips (KodeWindow.Pips): its sentence ("3.5 of 5") as the value, read-only
                foreach (PipsHandle p in found.Pips)
                    if (Under(p, root) && p.Model != null)
                        list.Add(new Control
                        {
                            Ref = refs.Of(w.Serial, 'i', p.GetInstanceID()), Kind = "pips", Label = Clean(p.Model.Label), Window = w, Anchor = p.gameObject,
                            Value = Clean(p.Model.Text), Range = "0.." + p.Model.Count, Actions = new string[0]
                        });
                // a mod's own widgets (AgentKinds), described by their hooks
                foreach (SpecNode n in found.Nodes)
                    if (NodeIn(w, n, root) && NodeOn(n)) list.Add(FromNode(w, n, new Control(), new ControlInfo()));
            }
            found.Clear();
            foreach (Control c in list) c.Module = w.ModuleName;
            return list;
        }

        static readonly WindowCache collectScratch = new WindowCache();

        // shown, and in the tree of root (Collect lists root by root, as GetComponentsInChildren(false) did)
        static bool Under(Component x, Transform root) => x != null && x.gameObject.activeInHierarchy && x.transform.IsChildOf(root);

        // ---- the window's description: where the controls are found (ReadsSpec) ----

        // every popover panel of the window being walked: a closed one is no root (nothing in it shows), an open one a root of its own
        static readonly List<GameObject> popoverPanels = new List<GameObject>();

        /// <summary>
        /// The window's controls, hidden included, into <paramref name="c"/>'s lists by kind (each list in its root's order, the
        /// window's own first, then each open popover's panel): through its description (<see cref="ReadsSpec"/>), else its GameObjects.
        /// Needs <see cref="owned"/> filled. Allocates nothing but what a list grows by; with <paramref name="cells"/>, the read-out
        /// cells too (each object's name read allocates: a build only).
        /// </summary>
        static void Walk(KodeWindow w, WindowCache c, List<Transform> roots, bool cells)
        {
            if (!ReadsSpec) WalkObjects(w, c, roots, cells);
            popoverPanels.Clear();
            for (int i = 0; i < w.popovers.Count; i++)
                if (w.popovers[i] != null && w.popovers[i].Panel != null)
                    popoverPanels.Add(w.popovers[i].Panel.gameObject);
            bool controls = ReadsSpec;
            WalkNode(w, c, w.Spec.Root, cells, controls, true);
            for (int r = 1; r < roots.Count; r++)
            {
                SpecNode panel = w.NodeOf(roots[r].gameObject);
                if (panel != null) WalkNode(w, c, panel, cells, controls, true);
                // a panel no node stands for: what it holds
                else if (controls) Region(w, c, null, roots[r], cells);
            }
            popoverPanels.Clear();
        }

        // a node and the nodes inside it, depth first: a mod's kinds always, and with controls what each node's object is (a node with
        // nodes inside it), or what its object holds (one with none: a button, a read-out, a meter, a widget made of parts, and what a
        // canvas, a list or a table draws itself)
        static void WalkNode(KodeWindow w, WindowCache c, SpecNode n, bool cells, bool controls, bool top)
        {
            if (n.Removed) return;
            var go = n.View as GameObject;
            if (!top && go != null && popoverPanels.Contains(go)) return;
            if (AgentKinds.Lists(n)) c.Nodes.Add(n);
            if (controls && go != null)
            {
                // an object with nothing under it is its own region
                if (n.Children.Count == 0 && go.transform.childCount > 0) Region(w, c, n, go.transform, cells);
                else Own(w, c, go, cells);
            }
            IReadOnlyList<SpecNode> inside = n.Children;
            for (int i = 0; i < inside.Count; i++) WalkNode(w, c, inside[i], cells, controls, false);
        }

        // the controls a node's own object is
        static void Own(KodeWindow w, WindowCache c, GameObject go, bool cells)
        {
            Button b = go.GetComponent<Button>();
            if (b != null && !Owned(b.transform))
            {
                c.Buttons.Add(b);
                c.ButtonNames.Add(NameOf(w, b));
            }
            AddOwn(go, c.Disclosures);
            AddOwn(go, c.Tables);
            AddOwn(go, c.Splits);
            AddOwn(go, c.Scrolls);
            AddOwn(go, c.Canvases);
            if (cells && go.name == "LiveCell" && !Owned(go.transform))
            {
                TMP_Text tx = go.GetComponentInChildren<TMP_Text>(true);
                if (tx != null)
                {
                    c.Cells.Add(go.transform);
                    c.CellTexts.Add(tx);
                    c.CellNodes.Add(ReadoutNode(w, go));
                }
            }
            AddOwn(go, c.Meters);
            AddOwn(go, c.Pips);
        }

        // a cell's read-out node (with ReadsSpec): its value and label are read from the description
        static SpecNode ReadoutNode(KodeWindow w, GameObject cell)
        {
            if (!ReadsSpec) return null;
            SpecNode n = w.NodeOf(cell);
            return n != null && n.Kind == SpecKinds.Readout && n.Value != null ? n : null;
        }

        static void AddOwn<T>(GameObject go, List<T> into) where T : Component
        {
            T x = go.GetComponent<T>();
            if (x != null) into.Add(x);
        }

        // the controls under t that are no other node's object (node: the one whose object t is; null: none, take them all)
        static void Region(KodeWindow w, WindowCache c, SpecNode node, Transform t, bool cells)
        {
            int from = c.Buttons.Count;
            AppendChildren(t, c.Buttons);
            for (int i = c.Buttons.Count - 1; i >= from; i--)
                if (Owned(c.Buttons[i].transform) || Elsewhere(w, node, c.Buttons[i].gameObject))
                    c.Buttons.RemoveAt(i);
            for (int i = from; i < c.Buttons.Count; i++) c.ButtonNames.Add(NameOf(w, c.Buttons[i]));
            AppendRegion(w, node, t, c.Disclosures);
            AppendRegion(w, node, t, c.Tables);
            AppendRegion(w, node, t, c.Splits);
            AppendRegion(w, node, t, c.Scrolls);
            AppendRegion(w, node, t, c.Canvases);
            if (cells)
            {
                t.GetComponentsInChildren(true, cellScan);
                foreach (Transform cell in cellScan)
                    if (cell.name == "LiveCell" && !Owned(cell) && !Elsewhere(w, node, cell.gameObject))
                    {
                        TMP_Text tx = cell.GetComponentInChildren<TMP_Text>(true);
                        if (tx == null) continue;
                        c.Cells.Add(cell);
                        c.CellTexts.Add(tx);
                        c.CellNodes.Add(ReadoutNode(w, cell.gameObject));
                    }
                cellScan.Clear();
            }
            AppendRegion(w, node, t, c.Meters);
            AppendRegion(w, node, t, c.Pips);
        }

        static void AppendRegion<T>(KodeWindow w, SpecNode node, Transform t, List<T> into) where T : Component
        {
            int from = into.Count;
            AppendChildren(t, into);
            for (int i = into.Count - 1; i >= from; i--)
                if (Elsewhere(w, node, into[i].gameObject))
                    into.RemoveAt(i);
        }

        // go is another node's object: listed at that node
        static bool Elsewhere(KodeWindow w, SpecNode node, GameObject go)
        {
            if (node == null) return false;
            SpecNode own = w.NodeOf(go);
            return own != null && own != node;
        }

        // a mod's node in the tree of root (null: every root); one with no GameObject belongs to the window's own
        static bool NodeIn(KodeWindow w, SpecNode n, Transform root)
        {
            if (root == null) return true;
            var go = n.View as GameObject;
            if (go != null) return go.transform.IsChildOf(root);
            return root == w.Root.transform;
        }

        // a mod's node on screen: its description says shown, and its object (when it has one) is active
        static bool NodeOn(SpecNode n)
        {
            if (!n.Shown) return false;
            if (n.View is GameObject go) return go != null && go.activeInHierarchy;
            return true;
        }

        // a mod's node as its kind's hook describes it, into a kept Control and ControlInfo
        static Control FromNode(KodeWindow w, SpecNode n, Control c, ControlInfo info)
        {
            AgentKinds.Describe(n, info);
            c.Ref = refs.Of(w.Serial, 'k', n.Serial);
            c.Kind = info.Kind;
            c.Id = info.Id;
            c.Label = Clean(KodeWindow.ShownLabel(info.Label));
            c.Description = info.Description;
            c.Value = info.Value;
            c.Items = info.Items;
            c.Sources = info.Sources;
            c.Actions = info.Actions;
            c.Enabled = info.Enabled;
            c.Error = info.Error;
            c.Window = w;
            c.Node = n;
            c.Anchor = n.View as GameObject;
            return c;
        }

        // ---- the snapshot's kept controls ----

        /// <summary>
        /// What <see cref="Collect"/> finds in a window (<see cref="Walk"/>), kept for a snapshot: the window's buttons, headers, tables, splits,
        /// scroll lists, canvases, read-out cells, meters, pips and a mod's nodes (hidden ones included, in the description's order, a commit target's own
        /// left out), with one <see cref="Control"/> per control, made the first time it is listed, whose changing fields are read
        /// again on each snapshot (a text only made again when the characters TMP shows changed). Built again when the window's
        /// widgets may have changed: a lazy part built or a button named again (<see cref="KodeWindow.AnyContentsChanged"/>), a
        /// popover opened or closed, the language switched, the window's canvas holding more or fewer objects; and once a second
        /// a walk that allocates nothing compares the lists, for a change none of those catch. A rebuilt view is a new window.
        /// </summary>
        sealed class WindowCache
        {
            public readonly List<Transform> Roots = new List<Transform>();
            public string Language;
            public int HierarchyCount;
            public float CheckedAt;
            public bool Stale;

            public readonly List<Button> Buttons = new List<Button>();
            public readonly List<string> ButtonNames = new List<string>();
            public readonly List<string> ButtonIds = new List<string>();
            public readonly List<KodeWindow.Disclosure> Disclosures = new List<KodeWindow.Disclosure>();
            public readonly List<TableGridHandle> Tables = new List<TableGridHandle>();
            public readonly List<SplitView> Splits = new List<SplitView>();
            public readonly List<ScrollAreaView> Scrolls = new List<ScrollAreaView>();
            public readonly List<NodeCanvasView.CanvasAreaHandler> Canvases = new List<NodeCanvasView.CanvasAreaHandler>();
            public readonly List<Transform> Cells = new List<Transform>();
            public readonly List<TMP_Text> CellTexts = new List<TMP_Text>();

            // each cell's read-out node (null: a cell no node stands for, or found without ReadsSpec): its value and label come from it
            public readonly List<SpecNode> CellNodes = new List<SpecNode>();
            public readonly List<KodeWindow.MeterHandle> Meters = new List<KodeWindow.MeterHandle>();
            public readonly List<PipsHandle> Pips = new List<PipsHandle>();

            // the nodes of a mod's kinds (AgentKinds), in the tree's order
            public readonly List<SpecNode> Nodes = new List<SpecNode>();

            // per control, made the first time it is listed
            public readonly List<Control> Out = new List<Control>();
            public readonly Dictionary<CommitTarget, TargetSlot> Targets = new Dictionary<CommitTarget, TargetSlot>();
            public KeptButton[] ButtonSlots;
            public Control[] DisclosureControls;
            public string[] DisclosureTitles;
            public KeptCell[] CellSlots;
            public Control[] NodeControls;
            public ControlInfo[] NodeInfos;

            public void Clear()
            {
                Buttons.Clear();
                ButtonNames.Clear();
                ButtonIds.Clear();
                Disclosures.Clear();
                Tables.Clear();
                Splits.Clear();
                Scrolls.Clear();
                Canvases.Clear();
                Cells.Clear();
                CellTexts.Clear();
                CellNodes.Clear();
                Meters.Clear();
                Pips.Clear();
                Nodes.Clear();
            }
        }

        /// <summary>What a commit target's control keeps between snapshots: what only its window's widgets change, and its Control.</summary>
        sealed class TargetSlot
        {
            public readonly Control C = new Control();
            public readonly ControlInfo Info = new ControlInfo();
            public string Ref, Key, RawLabel, Label, Range;
            public Selectable Selectable;
            public double Min = double.NaN, Max = double.NaN;

            // the tooltips its description is looked up from, when the window's path looks it up (null: the target's own)
            public List<TooltipTrigger> Near;
        }

        sealed class KeptButton
        {
            public Control C;
            public TMP_Text Text;
            public string Raw;
            public TooltipTrigger Tip;
            public string TipRaw;
            public PendingHandle Pending;

            // with ReadsSpec, its button node: its text and tooltip are read there
            public SpecNode Node;
        }

        sealed class KeptCell
        {
            public Control C;
            public string Raw;
            public KeptLabel Label;

            // with ReadsSpec, its read-out node: its value and label are read there
            public SpecNode Node;
        }

        // a read-out's label (LabelNear): the texts it is taken from, in its order, the first not empty
        sealed class KeptLabel
        {
            public readonly List<TMP_Text> Texts = new List<TMP_Text>();
            public string[] Raw;
            public string[] Clean;
        }

        static readonly Dictionary<KodeWindow, WindowCache> caches = new Dictionary<KodeWindow, WindowCache>();
        static readonly List<KodeWindow> cachesGone = new List<KodeWindow>();
        static readonly WindowCache scratch = new WindowCache();
        static readonly List<Transform> rootsNow = new List<Transform>();
        static readonly List<Transform> cellScan = new List<Transform>();
        static readonly string[] DisclosureActions = { "expand", "collapse", "toggle" };
        static readonly string[] PressActions = { "press" };
        static readonly string[] NoActions = new string[0];

        /// <summary>How often a window's kept lists are compared with its widgets, when nothing said they changed.</summary>
        const float CheckEvery = 1f;

        static void MarkStale(KodeWindow w)
        {
            if (w != null && caches.TryGetValue(w, out WindowCache c)) c.Stale = true;
        }

        static void DropCaches() => caches.Clear();

        /// <summary>
        /// <see cref="Collect"/> from the window's kept lists: the same controls in the same order, the same objects from one snapshot
        /// to the next, valid until the next. Only while the bridge listens (it hears what makes the lists stale); else a walk.
        /// </summary>
        static List<Control> CollectKept(KodeWindow w)
        {
            if (!listening || w.IsHeadlessWindow) return Collect(w);
            RootsInto(w, rootsNow);
            WindowCache k = CacheOf(w, rootsNow);
            List<Control> list = k.Out;
            list.Clear();
            foreach (CommitTarget t in w.Commits.Targets)
            {
                if (!(t.Control is Component c) || c == null || !c.gameObject.activeInHierarchy) continue;
                list.Add(KeptTarget(w, k, t, c));
            }
            // the fresh walk goes root by root, kind by kind; one root (no popover open) is the common case
            if (rootsNow.Count == 1) AddKept(w, k, list, null);
            else
                foreach (Transform root in rootsNow)
                    AddKept(w, k, list, root);
            string module = w.ModuleName;
            for (int i = 0; i < list.Count; i++) list[i].Module = module;
            return list;
        }

        static WindowCache CacheOf(KodeWindow w, List<Transform> roots)
        {
            string language = KSP.Localization.Localizer.CurrentLanguage;
            int count = w.Root.transform.hierarchyCount;
            if (caches.TryGetValue(w, out WindowCache c) && !c.Stale && c.Language == language && c.HierarchyCount == count && SameRoots(c.Roots, roots))
            {
                if (Time.realtimeSinceStartup - c.CheckedAt < CheckEvery) return c;
                FillOwned(w);
                Walk(w, scratch, roots, false);
                bool same = SameLists(c, scratch);
                scratch.Clear();
                if (same)
                {
                    c.CheckedAt = Time.realtimeSinceStartup;
                    return c;
                }
            }
            // a window gone takes its lists with it, at the next build
            cachesGone.Clear();
            foreach (KodeWindow k in caches.Keys)
                if (k.IsGone) cachesGone.Add(k);
            foreach (KodeWindow k in cachesGone) caches.Remove(k);
            c = new WindowCache { Language = language, HierarchyCount = count, CheckedAt = Time.realtimeSinceStartup };
            c.Roots.AddRange(roots);
            FillOwned(w);
            if (!ReadsSpec) NameButtons(w, roots);
            Walk(w, c, roots, true);
            if (ReadsSpec) NameFrom(w, c);
            for (int i = 0; i < c.Buttons.Count; i++) c.ButtonIds.Add(IdOf(c.Buttons[i]));
            c.ButtonSlots = new KeptButton[c.Buttons.Count];
            c.DisclosureControls = new Control[c.Disclosures.Count];
            c.DisclosureTitles = new string[c.Disclosures.Count];
            c.CellSlots = new KeptCell[c.Cells.Count];
            c.NodeControls = new Control[c.Nodes.Count];
            c.NodeInfos = new ControlInfo[c.Nodes.Count];
            caches[w] = c;
            return c;
        }

        // the window's widgets in hierarchy order, root by root (owned filled); with cells, which only a build looks for (each name read
        // allocates). Walk without ReadsSpec
        static void WalkObjects(KodeWindow w, WindowCache c, List<Transform> roots, bool cells)
        {
            foreach (Transform root in roots)
            {
                int from = c.Buttons.Count;
                AppendChildren(root, c.Buttons);
                for (int i = c.Buttons.Count - 1; i >= from; i--)
                    if (Owned(c.Buttons[i].transform))
                        c.Buttons.RemoveAt(i);
                for (int i = from; i < c.Buttons.Count; i++) c.ButtonNames.Add(NameOf(w, c.Buttons[i]));
                AppendChildren(root, c.Disclosures);
                AppendChildren(root, c.Tables);
                AppendChildren(root, c.Splits);
                AppendChildren(root, c.Scrolls);
                AppendChildren(root, c.Canvases);
                if (cells)
                {
                    root.GetComponentsInChildren(true, cellScan);
                    foreach (Transform cell in cellScan)
                        if (cell.name == "LiveCell" && !Owned(cell))
                        {
                            TMP_Text tx = cell.GetComponentInChildren<TMP_Text>(true);
                            if (tx == null) continue;
                            c.Cells.Add(cell);
                            c.CellTexts.Add(tx);
                            c.CellNodes.Add(null);
                        }
                    cellScan.Clear();
                }
                AppendChildren(root, c.Meters);
                AppendChildren(root, c.Pips);
            }
        }

        static readonly Dictionary<Type, System.Collections.IList> appendScratch = new Dictionary<Type, System.Collections.IList>();

        // GetComponentsInChildren(true, list) replaces the list: a second root's are appended through a scratch list
        static void AppendChildren<T>(Transform root, List<T> into) where T : Component
        {
            if (into.Count == 0)
            {
                root.GetComponentsInChildren(true, into);
                return;
            }
            if (!appendScratch.TryGetValue(typeof(T), out System.Collections.IList s)) appendScratch[typeof(T)] = s = new List<T>();
            var list = (List<T>)s;
            root.GetComponentsInChildren(true, list);
            into.AddRange(list);
            list.Clear();
        }

        static bool SameRoots(List<Transform> a, List<Transform> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        static bool SameLists(WindowCache a, WindowCache b) =>
            Same(a.Buttons, b.Buttons) && SameNames(a.ButtonNames, b.ButtonNames) && Same(a.Disclosures, b.Disclosures) && Same(a.Tables, b.Tables) &&
            Same(a.Splits, b.Splits) && Same(a.Scrolls, b.Scrolls) && Same(a.Canvases, b.Canvases) && Same(a.Meters, b.Meters) && Same(a.Pips, b.Pips) &&
            Same(a.Nodes, b.Nodes);

        static bool Same<T>(List<T> a, List<T> b) where T : class
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }

        static bool SameNames(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }

        static bool On(Component c) => c != null && c.gameObject.activeInHierarchy;

        // the parsed text TMP shows (what GetParsedText returns), compared with raw character by character, with no string made
        static bool ParsedSame(TMP_Text tx, string raw)
        {
            if (raw == null) return false;
            TMP_TextInfo ti = tx.textInfo;
            if (ti == null) return raw.Length == 0;
            int n = ti.characterCount;
            if (raw.Length != n) return false;
            TMP_CharacterInfo[] ci = ti.characterInfo;
            for (int i = 0; i < n; i++)
                if (ci[i].character != raw[i]) return false;
            return true;
        }

        // a buffer's characters against a string, with no string made
        static bool SameChars(CharBuffer b, string s)
        {
            if (s == null || s.Length != b.Length) return false;
            char[] c = b.Chars;
            for (int i = 0; i < s.Length; i++)
                if (c[i] != s[i]) return false;
            return true;
        }

        // FromTarget, into the target's kept Control
        static Control KeptTarget(KodeWindow w, WindowCache k, CommitTarget t, Component c)
        {
            if (!k.Targets.TryGetValue(t, out TargetSlot s))
            {
                s = new TargetSlot { Key = t.Key, Selectable = c as Selectable ?? c.GetComponent<Selectable>() };
                s.Ref = RefOf(w) + "." + s.Key;
                if (KodeWindow.DescribedByTooltips(t))
                {
                    s.Near = new List<TooltipTrigger>();
                    KodeWindow.TooltipsNear(t, s.Near);
                }
                k.Targets[t] = s;
            }
            string description = s.Near != null ? KodeWindow.DescribeTarget(t, s.Near) : t.Description;
            ControlInfo info = ControlInfo.Of(t, description, s.Key, s.Info);
            Control ctl = s.C;
            if (s.Label == null || !ReferenceEquals(info.Label, s.RawLabel))
            {
                s.RawLabel = info.Label;
                s.Label = Clean(KodeWindow.ShownLabel(info.Label));
            }
            ctl.Ref = s.Ref;
            ctl.Kind = info.Kind;
            ctl.Label = s.Label;
            ctl.Description = info.Description;
            ctl.Value = info.Value;
            ctl.Items = info.Items;
            ctl.Sources = info.Sources;
            ctl.Id = t.Id;
            ctl.Window = w;
            ctl.Target = t;
            ctl.Anchor = c.gameObject;
            ctl.Actions = info.Actions;
            ctl.Error = info.Error;
            ctl.Enabled = info.Enabled && (s.Selectable != null ? s.Selectable.IsInteractable() : GroupsAllow(c.transform));
            ctl.Invalid = false;
            ctl.Range = null;
            switch (t.Model)
            {
                case StepperModel m:
                    ctl.Invalid = !m.Valid;
                    break;
                case NumberModel m:
                    ctl.Invalid = m.Invalid;
                    if (s.Range == null || m.Min != s.Min || m.Max != s.Max)
                    {
                        s.Min = m.Min;
                        s.Max = m.Max;
                        s.Range = m.TextOf(m.Min) + ".." + m.TextOf(m.Max);
                    }
                    ctl.Range = s.Range;
                    break;
                case TextFieldModel m:
                    ctl.Invalid = !m.ParsesNow();
                    break;
                case TimeFieldModel m:
                    ctl.Invalid = m.Invalid;
                    break;
                case SliderModel m:
                    ctl.Range = KeptRange(s, m.Min, m.Max);
                    break;
                case RangeSliderModel m:
                    ctl.Range = KeptRange(s, m.Min, m.Max);
                    break;
            }
            return ctl;
        }

        static string KeptRange(TargetSlot s, double min, double max)
        {
            if (s.Range == null || min != s.Min || max != s.Max)
            {
                s.Min = min;
                s.Max = max;
                s.Range = min.ToString("G4", CultureInfo.InvariantCulture) + ".." + max.ToString("G4", CultureInfo.InvariantCulture);
            }
            return s.Range;
        }

        // the kept controls under root (null: all), in the fresh walk's order of kinds
        static void AddKept(KodeWindow w, WindowCache k, List<Control> list, Transform root)
        {
            for (int i = 0; i < k.Buttons.Count; i++)
            {
                Button b = k.Buttons[i];
                if (!On(b) || root != null && !b.transform.IsChildOf(root)) continue;
                KeptButton s = k.ButtonSlots[i] ?? (k.ButtonSlots[i] = new KeptButton
                {
                    Text = b.GetComponentInChildren<TMP_Text>(), Tip = b.GetComponent<TooltipTrigger>(), Pending = b.GetComponent<PendingHandle>(),
                    Node = ButtonNode(w, b)
                });
                bool changed;
                string tip;
                if (s.Node?.Model is ButtonModel bm)
                {
                    // its node: the text its model shows and the tooltip it records (a string kept until it is set again)
                    string text = bm.Text;
                    tip = s.Node.Tip?.Invoke();
                    changed = s.C == null || !ReferenceEquals(text, s.Raw) || !string.Equals(tip, s.TipRaw, StringComparison.Ordinal);
                    if (changed) s.Raw = text;
                }
                else
                {
                    // an icon button whose text shows later (Collect takes the first active text)
                    if (s.Text == null) s.Text = b.GetComponentInChildren<TMP_Text>();
                    tip = s.Tip != null ? s.Tip.Text?.Invoke() : null;
                    changed = s.C == null || s.Text != null && !ParsedSame(s.Text, s.Raw) || !string.Equals(tip, s.TipRaw, StringComparison.Ordinal);
                    if (changed) s.Raw = s.Text != null ? s.Text.GetParsedText() : null;
                }
                if (changed)
                {
                    // its text or its tooltip changed: read again as Collect reads it (the label falls back on them)
                    Control again = FromButton(w, refs.Of(w.Serial, 'b', b.GetInstanceID()), b);
                    if (s.C == null)
                    {
                        s.C = again;
                        s.C.Id = k.ButtonIds[i];
                        s.C.Actions = PressActions;
                    }
                    else
                    {
                        s.C.Label = again.Label;
                        s.C.Description = again.Description;
                    }
                    s.TipRaw = tip;
                }
                s.C.Enabled = b.IsInteractable();
                s.C.Busy = s.Pending != null && s.Pending.Model != null && s.Pending.Model.IsPending;
                list.Add(s.C);
            }
            for (int i = 0; i < k.Disclosures.Count; i++)
            {
                KodeWindow.Disclosure d = k.Disclosures[i];
                if (!On(d) || root != null && !d.transform.IsChildOf(root)) continue;
                Control c = k.DisclosureControls[i] ?? (k.DisclosureControls[i] = new Control
                {
                    Ref = refs.Of(w.Serial, 'd', d.GetInstanceID()), Kind = "disclosure", Window = w, Disclosure = d, Anchor = d.gameObject, Actions = DisclosureActions
                });
                string title = FoldTitle(w, d);
                if (c.Label == null || !ReferenceEquals(title, k.DisclosureTitles[i]))
                {
                    k.DisclosureTitles[i] = title;
                    c.Label = Clean(KodeWindow.ShownLabel(title));
                }
                c.Value = FoldOpen(w, d) ? "open" : "closed";
                list.Add(c);
            }
            foreach (TableGridHandle h in k.Tables)
                if (On(h) && (root == null || h.transform.IsChildOf(root)) && h.Grid != null) list.Add(FromTable(w, refs.Of(w.Serial, 't', h.GetInstanceID()), h.Grid));
            foreach (SplitView v in k.Splits)
                if (On(v) && (root == null || v.transform.IsChildOf(root)) && v.Model != null) list.Add(FromSplit(w, refs.Of(w.Serial, 'p', v.GetInstanceID()), v));
            foreach (ScrollAreaView v in k.Scrolls)
                if (On(v) && (root == null || v.transform.IsChildOf(root)) && v.AgentLabel != null && v.Model != null)
                    list.Add(FromScroll(w, refs.Of(w.Serial, 's', v.GetInstanceID()), v));
            foreach (NodeCanvasView.CanvasAreaHandler h in k.Canvases)
                if (On(h) && (root == null || h.transform.IsChildOf(root)) && h.View != null) list.Add(FromCanvas(w, refs.Of(w.Serial, 'c', h.GetInstanceID()), h.View));
            for (int i = 0; i < k.Cells.Count; i++)
            {
                Transform cell = k.Cells[i];
                TMP_Text tx = k.CellTexts[i];
                if (!On(cell) || root != null && !cell.IsChildOf(root) || !On(tx)) continue;
                KeptCell s = k.CellSlots[i];
                if (s == null)
                {
                    SpecNode node = k.CellNodes[i];
                    s = k.CellSlots[i] = new KeptCell
                    {
                        C = new Control { Ref = refs.Of(w.Serial, 'r', cell.GetInstanceID()), Kind = "readout", Window = w, Anchor = cell.gameObject, Actions = NoActions },
                        Label = node == null ? KeptLabelOf(cell) : null, Node = node
                    };
                }
                if (s.Node != null)
                {
                    // its node: the label from its place in the description, the value as its factory records it (a char buffer compared
                    // with no string made, a string by reference)
                    s.C.Label = SpecOutline.LabelNear(s.Node, nodeText);
                    CharBuffer chars = s.Node.Chars;
                    if (chars != null)
                    {
                        if (s.C.Value == null || !SameChars(chars, s.Raw))
                        {
                            s.Raw = chars.ToString();
                            s.C.Value = Clean(s.Raw);
                        }
                    }
                    else
                    {
                        string raw = s.Node.Value();
                        if (s.C.Value == null || !ReferenceEquals(raw, s.Raw))
                        {
                            s.Raw = raw;
                            s.C.Value = Clean(raw);
                        }
                    }
                }
                else
                {
                    s.C.Label = LabelFrom(s.Label);
                    // what TMP shows: a CharText value (SetCharArray) never reaches .text
                    if (s.C.Value == null || !ParsedSame(tx, s.Raw))
                    {
                        s.Raw = tx.GetParsedText();
                        s.C.Value = Clean(s.Raw);
                    }
                }
                list.Add(s.C);
            }
            foreach (KodeWindow.MeterHandle m in k.Meters)
                if (On(m) && (root == null || m.transform.IsChildOf(root)) && m.Model != null) list.Add(FromMeter(w, refs.Of(w.Serial, 'm', m.GetInstanceID()), m));
            foreach (PipsHandle p in k.Pips)
                if (On(p) && (root == null || p.transform.IsChildOf(root)) && p.Model != null)
                    list.Add(new Control
                    {
                        Ref = refs.Of(w.Serial, 'i', p.GetInstanceID()), Kind = "pips", Label = Clean(p.Model.Label), Window = w, Anchor = p.gameObject,
                        Value = Clean(p.Model.Text), Range = "0.." + p.Model.Count, Actions = NoActions
                    });
            // a mod's own widgets (AgentKinds): described again by their hooks on each snapshot
            for (int i = 0; i < k.Nodes.Count; i++)
            {
                SpecNode n = k.Nodes[i];
                if (n.Removed || !NodeIn(w, n, root) || !NodeOn(n)) continue;
                list.Add(FromNode(w, n, k.NodeControls[i] ?? (k.NodeControls[i] = new Control()), k.NodeInfos[i] ?? (k.NodeInfos[i] = new ControlInfo())));
            }
        }

        // LabelNear's texts for a read-out, in its order (each one a text TextOf would read)
        static KeptLabel KeptLabelOf(Transform anchor)
        {
            var l = new KeptLabel();
            Transform row = anchor.parent;
            if (row != null)
            {
                int at = anchor.GetSiblingIndex();
                if (row.GetComponent<HorizontalLayoutGroup>() != null || row.GetComponent<KodeUI.TableRow>() != null)
                {
                    for (int i = at - 1; i >= 0; i--) AddLabelText(l, row.GetChild(i));
                    for (int i = at + 1; i < row.childCount; i++) AddLabelText(l, row.GetChild(i));
                }
                else if (at > 0)
                {
                    AddLabelText(l, row.GetChild(at - 1));
                    // a column takes the text right above or none: a second text never stands in
                    if (l.Texts.Count == 0) l.Texts.Add(null);
                }
            }
            l.Raw = new string[l.Texts.Count];
            l.Clean = new string[l.Texts.Count];
            return l;
        }

        static void AddLabelText(KeptLabel l, Transform t)
        {
            if (t.name == "LiveCell" || t.GetComponent<Selectable>() != null) return;
            TMP_Text tx = t.GetComponentInChildren<TMP_Text>(true);
            if (tx == null || tx.GetComponentInParent<Selectable>() != null) return;
            l.Texts.Add(tx);
        }

        // LabelNear from the kept texts: the first that isn't empty, each cleaned again only when its text changed
        static string LabelFrom(KeptLabel l)
        {
            for (int i = 0; i < l.Texts.Count; i++)
            {
                TMP_Text tx = l.Texts[i];
                if (tx == null) return "";
                string raw = tx.text;
                if (l.Clean[i] == null || !ReferenceEquals(raw, l.Raw[i]))
                {
                    l.Raw[i] = raw;
                    l.Clean[i] = Clean(raw);
                }
                if (l.Clean[i].Length > 0) return l.Clean[i];
            }
            return "";
        }

        // the trees of a window's controls: its root, then the panel of each popover that is open (a closed panel is kept, hidden by its
        // parent popup, so GetComponentsInChildren would still list its widgets; they come after the window's own, so no id of those shifts)
        static List<Transform> Roots(KodeWindow w) => RootsInto(w, new List<Transform>());

        static List<Transform> RootsInto(KodeWindow w, List<Transform> roots)
        {
            roots.Clear();
            roots.Add(w.Root.transform);
            for (int i = 0; i < w.popovers.Count; i++)
                if (w.popovers[i] != null && w.popovers[i].Panel != null && w.popovers[i].IsOpen) roots.Add(w.popovers[i].Panel);
            return roots;
        }

        // the ids of the last window named (NameButtons): every button of the window that isn't a commit target's, hidden ones too
        static readonly List<Button> namedButtons = new List<Button>();
        static readonly List<string> buttonNames = new List<string>();
        static string[] buttonIds = new string[0];

        /// <summary>
        /// The ids of <paramref name="w"/>'s buttons (<see cref="ControlMatch.ButtonIds"/>), from the names they were built with
        /// (<see cref="ButtonName"/>), else their text's '#key' (a text set after the build): in hierarchy order, hidden buttons
        /// included, so a fold or a hidden row changes no id. Needs <see cref="owned"/> filled for <paramref name="w"/>.
        /// </summary>
        static void NameButtons(KodeWindow w, List<Transform> roots = null)
        {
            if (ReadsSpec)
            {
                // the buttons the walk of the description finds, hidden ones included, in its order
                WindowCache c = nameScratch;
                c.Clear();
                Walk(w, c, roots ?? Roots(w), false);
                NameFrom(w, c);
                c.Clear();
                return;
            }
            namedButtons.Clear();
            buttonNames.Clear();
            foreach (Transform root in roots ?? Roots(w))
                foreach (Button b in root.GetComponentsInChildren<Button>(true))
                {
                    if (Owned(b.transform)) continue;
                    namedButtons.Add(b);
                    buttonNames.Add(NameOf(w, b));
                }
            NumberButtons(w);
        }

        static readonly WindowCache nameScratch = new WindowCache();

        // the ids of the buttons a walk found (Walk, with ReadsSpec): every button of the window that isn't a commit target's, hidden ones too
        static void NameFrom(KodeWindow w, WindowCache c)
        {
            namedButtons.Clear();
            buttonNames.Clear();
            namedButtons.AddRange(c.Buttons);
            buttonNames.AddRange(c.ButtonNames);
            NumberButtons(w);
        }

        static void NumberButtons(KodeWindow w)
        {
            if (buttonIds.Length < buttonNames.Count) buttonIds = new string[buttonNames.Count * 2];
            CommitPath path = w.Commits;
            ControlMatch.ButtonIds(buttonNames, id => path.FindId(id) != null, buttonIds);
        }

        // the button node that stands for b (with ReadsSpec; null: none, a button another widget is made of)
        static SpecNode ButtonNode(KodeWindow w, Button b)
        {
            if (!ReadsSpec) return null;
            SpecNode n = w.NodeOf(b.gameObject);
            return n != null && n.Kind == SpecKinds.Button ? n : null;
        }

        // a folding header's title and state: its node's (with ReadsSpec), else its Disclosure's
        static string FoldTitle(KodeWindow w, KodeWindow.Disclosure d)
        {
            SpecNode n = ReadsSpec ? w.NodeOf(d.gameObject) : null;
            return n != null && n.Model is FoldModel ? n.Text : d.Title;
        }

        static bool FoldOpen(KodeWindow w, KodeWindow.Disclosure d)
        {
            SpecNode n = ReadsSpec ? w.NodeOf(d.gameObject) : null;
            return n != null && n.Model is FoldModel f ? f.IsOpen : d.Open;
        }

        static string IdOf(Button b)
        {
            int i = namedButtons.IndexOf(b);
            return i >= 0 ? buttonIds[i] : null;
        }

        // a button's name (before numbering): with ReadsSpec, its node's (the name given it, else the '#key' its text was set from after
        // the build); else, and for a button no button node stands for, its ButtonName, else its text's '#key'
        static string NameOf(KodeWindow w, Button b)
        {
            SpecNode node = ButtonNode(w, b);
            if (node != null) return node.Name ?? node.TextKey;
            ButtonName n = b.GetComponent<ButtonName>();
            if (n != null) return n.Name;
            TMP_Text tx = b.GetComponentInChildren<TMP_Text>(true);
            // a popover's panel has a behaviour of its own, which holds its texts' keys
            WindowBehaviour wb = tx != null ? tx.GetComponentInParent<WindowBehaviour>() ?? w.Behaviour : null;
            return tx != null && wb.TextKeys.TryGetValue(tx, out string key) ? key : null;
        }

        /// <summary>The id of <paramref name="b"/> in <paramref name="w"/> (<see cref="Control.Id"/>; null: none).</summary>
        public static string ButtonId(KodeWindow w, Button b)
        {
            FillOwned(w);
            NameButtons(w);
            return IdOf(b);
        }

        static void FillOwned(KodeWindow w)
        {
            owned.Clear();
            foreach (CommitTarget t in w.Commits.Targets)
                if (t.Control is Component c && c != null)
                    owned.Add(c.transform);
        }

        /// <summary>Whether <paramref name="within"/> names <paramref name="w"/> (<see cref="ControlMatch.InWindow"/>: its ref, its module, a part of its title).</summary>
        public static bool InWindow(KodeWindow w, string within) => within == null || ControlMatch.InWindow(within, TitleOf(w), RefOf(w), w.ModuleName);

        static Control FromMeter(KodeWindow w, string r, KodeWindow.MeterHandle m)
        {
            // as drawn: the meter reads its model each frame (a Sync here would hide a change from its next draw)
            GaugeModel g = m.Model;
            string range = null;
            if (g.HasScale)
            {
                var b = new CharBuffer();
                g.Format(b, g.Min);
                b.Append("..");
                g.Format(b, g.Max);
                range = b.ToString();
            }
            // its label: its node's text with ReadsSpec (the same the factory gave the handle), else the handle's
            SpecNode n = ReadsSpec ? w.NodeOf(m.gameObject) : null;
            string label = n != null && n.Kind == SpecKinds.Meter ? n.Text : m.Label;
            return new Control
            {
                Ref = r, Kind = "meter", Label = Clean(KodeWindow.ShownLabel(label)) ?? g.Label, Window = w, Anchor = m.gameObject,
                Value = Clean(m.Describe()), Range = range, Invalid = !g.Available && !g.Busy, Actions = new string[0]
            };
        }

        static bool Owned(Transform t)
        {
            for (int i = 0; i < owned.Count; i++)
                if (owned[i] != null && t.IsChildOf(owned[i])) return true;
            return false;
        }

        static Control FromTarget(KodeWindow w, string wref, CommitTarget t, Component c)
        {
            ControlInfo info = ControlInfo.Of(t);
            var ctl = new Control
            {
                Ref = wref + "." + t.Key, Kind = info.Kind, Label = Clean(KodeWindow.ShownLabel(info.Label)), Description = info.Description,
                Value = info.Value, Items = info.Items, Sources = info.Sources, Id = t.Id, Window = w, Target = t, Anchor = c.gameObject, Actions = info.Actions,
                Error = info.Error
            };
            Selectable s = c as Selectable ?? c.GetComponent<Selectable>();
            ctl.Enabled = info.Enabled && (s != null ? s.IsInteractable() : GroupsAllow(c.transform));
            switch (t.Model)
            {
                case StepperModel m:
                    ctl.Invalid = !m.Valid;
                    break;
                case NumberModel m:
                    ctl.Invalid = m.Invalid;
                    ctl.Range = m.TextOf(m.Min) + ".." + m.TextOf(m.Max);
                    break;
                case TextFieldModel m:
                    ctl.Invalid = !m.ParsesNow();
                    break;
                case TimeFieldModel m:
                    ctl.Invalid = m.Invalid;
                    break;
                case SliderModel m:
                    ctl.Range = m.Min.ToString("G4", CultureInfo.InvariantCulture) + ".." + m.Max.ToString("G4", CultureInfo.InvariantCulture);
                    break;
                case RangeSliderModel m:
                    ctl.Range = m.Min.ToString("G4", CultureInfo.InvariantCulture) + ".." + m.Max.ToString("G4", CultureInfo.InvariantCulture);
                    break;
            }
            return ctl;
        }

        static Control FromButton(KodeWindow w, string r, Button b)
        {
            string label = null;
            // with ReadsSpec, a button node's text, tooltip and place in the description; else its objects'
            SpecNode node = ButtonNode(w, b);
            if (w.CloseButton != null && b.gameObject == w.CloseButton.gameObject) label = "Close";
            else if (w.UndoIcon != null && b.gameObject == w.UndoIcon.gameObject) label = "Undo";
            else if (w.RedoIcon != null && b.gameObject == w.RedoIcon.gameObject) label = "Redo";
            else if (node?.Model is ButtonModel m) label = Clean(m.Text);
            else
            {
                TMP_Text tx = b.GetComponentInChildren<TMP_Text>();
                if (tx != null) label = Clean(tx.GetParsedText());
            }
            string tip = node != null ? TipOf(node) : TooltipOf(b.gameObject);
            if (string.IsNullOrEmpty(label)) label = tip ?? (node != null ? SpecOutline.LabelNear(node, nodeText) : LabelNear(b.transform));
            return new Control
            {
                Ref = r, Kind = "button", Label = label, Description = tip, Window = w, Button = b, Anchor = b.gameObject,
                Enabled = b.IsInteractable(), Busy = b.GetComponent<PendingHandle>() is PendingHandle ph && ph.Model != null && ph.Model.IsPending,
                Actions = new[] { "press" }
            };
        }

        // a split: its panels' shares as the value ("0.3,0.7"), its panels' sizes in canvas units as the items; size and collapse act on it
        static Control FromSplit(KodeWindow w, string r, SplitView v)
        {
            SplitModel m = v.Model;
            var fractions = new StringBuilder();
            var sizes = new string[m.PanelCount];
            for (int i = 0; i < sizes.Length; i++)
            {
                if (i > 0) fractions.Append(',');
                fractions.Append(m.Fraction(i).ToString("0.###", CultureInfo.InvariantCulture));
                sizes[i] = m.Size(i).ToString("0.#", CultureInfo.InvariantCulture) + (m.IsCollapsed(i) ? " (collapsed)" : "");
            }
            return new Control
            {
                Ref = r, Kind = "split", Label = m.Label, Window = w, Split = v, Anchor = v.gameObject, Enabled = m.Enabled && GroupsAllow(v.transform), Items = sizes,
                Value = fractions.ToString(), Actions = new[] { "size", "collapse" }
            };
        }

        static Control FromTable(KodeWindow w, string r, TableGrid g)
        {
            TableModel m = g.Model;
            var cols = new List<string>();
            for (int i = 0; i < m.Columns.Count; i++)
                if (m.Columns[i].Visible) cols.Add(m.Columns[i].Header ?? m.Columns[i].Name ?? "");
            var rows = new StringBuilder();
            for (int row = 0; row < m.RowCount && rows.Length < 4000; row++)
            {
                if (row > 0) rows.Append('\n');
                bool first = true;
                for (int col = 0; col < m.Columns.Count; col++)
                {
                    if (!m.Columns[col].Visible) continue;
                    if (!first) rows.Append('\t');
                    first = false;
                    string cell = m.Cell(row, col).ToString();
                    if (!string.IsNullOrEmpty(m.UnitMarkup)) cell = cell.Replace(m.UnitMarkup, " ");
                    rows.Append(Clean(cell));
                }
                if (m.Selection.IsRowSelected(row)) rows.Append("\t(selected)");
            }
            return new Control
            {
                Ref = r, Kind = "table", Label = m.Label, Window = w, Table = g, Anchor = g.Root.gameObject, Items = cols.ToArray(),
                Value = rows.ToString(), Actions = TableActions(m)
            };
        }

        // select and hide, and sort and resize when a column opted in
        static string[] TableActions(TableModel m)
        {
            bool sort = false;
            for (int i = 0; i < m.Columns.Count; i++) sort |= m.Columns[i].Sortable;
            if (sort && m.ColumnsResizable) return new[] { "select", "hide", "sort", "resize" };
            if (sort) return new[] { "select", "hide", "sort" };
            return m.ColumnsResizable ? new[] { "select", "hide", "resize" } : new[] { "select", "hide" };
        }

        // a scroll list: its offset and the most it scrolls as the value, in pixels; scroll is view state (no commit)
        static Control FromScroll(KodeWindow w, string r, ScrollAreaView v)
        {
            ScrollAreaModel m = v.Model;
            string key = v.AgentLabel.Length > 1 && v.AgentLabel[0] == '#' ? v.AgentLabel : null;
            return new Control
            {
                Ref = r, Kind = "scroll", Label = Clean(KodeWindow.ShownLabel(v.AgentLabel)), Id = key, Window = w, Scroll = v, Anchor = v.gameObject,
                Value = ControlActions.ScrollValue(m), Range = ControlActions.ScrollRange(m), Actions = new[] { "scroll" }
            };
        }

        // a node canvas: the selection ("node id", "link id", or empty) as the value, its nodes and links counted in the description,
        // and listed with their ports as the items, so the ids its verbs take are in the snapshot
        static Control FromCanvas(KodeWindow w, string r, NodeCanvasView v)
        {
            CanvasModel m = v.Model;
            return new Control
            {
                Ref = r, Kind = "canvas", Label = Clean(m.Label ?? ""), Window = w, Canvas = v, Anchor = v.Area.gameObject, Enabled = m.Enabled && GroupsAllow(v.Area.transform),
                Description = m.Nodes.Count + " nodes, " + m.Links.Count + " links", Value = ControlActions.CanvasValue(m),
                Items = ControlActions.CanvasItems(m), Actions = ControlActions.CanvasActions
            };
        }

        /// <summary>Whether <paramref name="w"/> is the window of the dialog shown (<see cref="Dialogs.View"/>): its controls are in front of the dialog's blocker.</summary>
        public static bool InDialog(KodeWindow w) => w != null && Dialogs.View?.Window == w;

        // a dialog's text as it shows: its '#key' localized, rich text out
        static string Shown(string s) => s == null ? null : Clean(KodeWindow.Loc(s));

        static Control DialogControl()
        {
            DialogModel d = Dialogs.Queue.Current;
            if (d == null) return null;
            var actions = new List<string> { "confirm", "cancel" };
            if (d.OtherText != null) actions.Add("other");
            if (d.HasInput) actions.Add("type");
            // a file picker's dialog: its folder, selection and rows are the description, its verbs the actions
            FilePickerModel picker = d.Subject as FilePickerModel;
            if (picker != null) actions.AddRange(ControlActions.PickerActions);
            string description = Shown(d.Message);
            if (picker != null) description = (string.IsNullOrEmpty(description) ? "" : description + " ") + ControlActions.PickerSummary(picker);
            return new Control
            {
                Ref = "dialog", Kind = "dialog", Label = Shown(d.Title), Description = description, Value = d.HasInput ? d.Input : picker?.Selected, Dialog = d,
                Items = ButtonTexts(d),
                Actions = actions.ToArray(), Enabled = true
            };
        }

        // the dialog's buttons as shown, in order (a message has no Cancel; its "cancel" action still closes it, as Escape does)
        static string[] ButtonTexts(DialogModel d)
        {
            var texts = new List<string> { Shown(d.ConfirmText) + (d.CanConfirm ? "" : " (can't confirm now)") };
            if (d.OtherText != null) texts.Add(Shown(d.OtherText));
            if (d.Has(DialogStop.Cancel)) texts.Add(Shown(d.CancelText));
            return texts.ToArray();
        }

        // the open command palette: its query as the value, its results as the items ("(highlighted)", "(can't run: why)"), its status line
        static Control PaletteControl()
        {
            PaletteModel m = CommandPalette.Model;
            if (!m.IsOpen) return null;
            var items = new string[m.ResultCount];
            for (int r = 0; r < items.Length; r++)
            {
                PaletteCommand c = m.ResultAt(r);
                string s = Clean(c.Label) + " [" + c.Id + "]";
                if (r == m.Highlight) s += " (highlighted)";
                if (!m.ResultAvailable(r)) s += " (can't run: " + Clean(c.Reason ?? "") + ")";
                else if (c == m.Armed) s += " (armed: enter again runs it)";
                items[r] = s;
            }
            return new Control
            {
                Ref = "palette", Kind = "palette", Label = Clean(m.Label), Value = m.Query, Items = items,
                Description = CommandPalette.StatusText != null ? Clean(CommandPalette.StatusText.text) : m.Status.ToString(),
                Actions = new[] { "type", "enter", "pick", "up", "down", "close" }, Enabled = true
            };
        }

        // the palette's steps: the same calls its field, its keys and its rows make, with the source Agent; a command that changes the
        // flight runs on the second enter (or pick) only, as for a person
        static string Palette(string action, string[] args)
        {
            PaletteModel m = CommandPalette.Model;
            switch (action)
            {
                case "type":
                    CommandPalette.Type(args.Length > 0 ? args[0] : "");
                    return null;
                case "enter":
                    return Entered(m.Enter(Agent), m);
                case "pick":
                    if (m.ResultCount == 0) return "no results: type another query";
                    if (args.Length < 1 || !int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int r) || r < 0 || r >= m.ResultCount)
                        return "pick takes a result number (0 to " + (m.ResultCount - 1) + ")";
                    return Entered(m.Pick(r, Agent), m);
                case "up":
                case "down":
                    m.Move(action == "up" ? -1 : 1);
                    return null;
                case "close":
                    m.Close(CloseReason.Escape, KodeWindow.Source(ChangeSource.Keyboard)); // Agent, inside Run's scope
                    return null;
                default:
                    return "the palette takes type, enter, pick, up, down or close";
            }
        }

        static string Entered(PaletteEnter e, PaletteModel m)
        {
            switch (e)
            {
                case PaletteEnter.Nothing: return "no command is highlighted";
                case PaletteEnter.Unavailable: return "\"" + Clean(m.StatusCommand?.Label) + "\" can't run now: " + Clean(m.StatusCommand?.Reason ?? "");
                default: return null; // ran, or armed (it waits for a second enter)
            }
        }

        // ---- open menus ----

        /// <summary>
        /// The open menus as controls, a level each: the context menu's, a menu bar's and a split button's, then the submenu each has
        /// open ("menu", "menu.1" for its submenu, "menu.2" for that one's, and "menu#2", "menu#2.1" for a second menu open at the
        /// same time). Items are the entries by index, each with its label and its state: "(checked)", "(disabled)", "(submenu)",
        /// "(submenu, open)", the hint in brackets; a separator is "-" and a caption "(caption) text". They take pick and close.
        /// </summary>
        public static List<Control> MenuControls()
        {
            var roots = new List<MenuModel>();
            if (ContextMenus.Model.IsOpen) roots.Add(ContextMenus.Model);
            MenuHost.OpenMenus(roots);
            var list = new List<Control>();
            for (int r = 0; r < roots.Count; r++)
            {
                int level = 0;
                for (MenuModel m = roots[r]; m != null && m.IsOpen; m = m.Submenu, level++)
                {
                    IReadOnlyList<MenuEntry> entries = m.Entries;
                    var items = new string[entries.Count];
                    for (int i = 0; i < items.Length; i++) items[i] = MenuItem(entries[i], m, i);
                    list.Add(new Control
                    {
                        Ref = "menu" + (r > 0 ? "#" + (r + 1) : "") + (level > 0 ? "." + level : ""), Kind = "menu", Menu = m,
                        Label = Clean(KodeWindow.ShownLabel(m.Label)) is string s && s.Length > 0 ? s : "menu",
                        Items = items, Actions = new[] { "pick", "close" }, Enabled = true
                    });
                }
            }
            return list;
        }

        static string MenuItem(MenuEntry e, MenuModel m, int i)
        {
            switch (e.Kind)
            {
                case MenuEntryKind.Separator: return "-";
                case MenuEntryKind.Caption: return "(caption) " + Shown(e.Label);
                default:
                    string s = Shown(e.Label);
                    if (e.Kind == MenuEntryKind.Submenu) s += m.OpenSubIndex == i ? " (submenu, open)" : " (submenu)";
                    else if (e.Checkable) s += e.IsChecked() ? " (checked)" : " (unchecked)";
                    if (!e.IsEnabled()) s += " (disabled)";
                    if (!string.IsNullOrEmpty(e.Hint)) s += " [" + e.Hint + "]";
                    return s;
            }
        }

        // the menu's steps: the same calls a click on an entry and the popup layer's close make, with the source Agent
        static string Menu(Control c, string action, string[] args)
        {
            MenuModel m = c.Menu;
            if (m == null || !m.IsOpen) return "the menu has closed";
            switch (action)
            {
                case "pick":
                    if (args.Length < 1) return "pick takes an entry: its label, or #n for its number (0 to " + (m.Entries.Count - 1) + ")";
                    int index = MenuEntryIndex(m, args[0], out string error);
                    if (index < 0) return error;
                    MenuEntry e = m.Entries[index];
                    if (e.Kind != MenuEntryKind.Action && e.Kind != MenuEntryKind.Submenu) return "\"" + Shown(e.Label) + "\" is not an entry that can be picked";
                    if (!e.IsEnabled()) return "\"" + Shown(e.Label) + "\" is disabled";
                    // a submenu entry opens its menu (the menu stays); an action closes the chain, then runs
                    return m.Pick(index, Agent) ? null : "\"" + Shown(e.Label) + "\" could not be picked";
                case "close":
                    m.Root.Close(CloseReason.Escape, KodeWindow.Source(ChangeSource.Keyboard)); // Agent, inside Run's scope
                    return null;
                default:
                    return "a menu takes pick or close";
            }
        }

        // an entry of an open menu by "#n" (its index) or its label (as shown, or its '#key'; case-insensitive; the first action or submenu of that name)
        static int MenuEntryIndex(MenuModel m, string text, out string error)
        {
            error = null;
            IReadOnlyList<MenuEntry> entries = m.Entries;
            if (text.Length > 1 && text[0] == '#' && int.TryParse(text.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
            {
                if (n >= 0 && n < entries.Count) return n;
                error = "no entry #" + n + ": the menu has " + entries.Count + " entries";
                return -1;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                MenuEntry e = entries[i];
                if (e.Kind != MenuEntryKind.Action && e.Kind != MenuEntryKind.Submenu) continue;
                if (string.Equals(Shown(e.Label), text, StringComparison.OrdinalIgnoreCase) || e.Label == text) return i;
            }
            error = "no entry \"" + text + "\" in the menu";
            return -1;
        }

        // a composite with no Selectable of its own (a segmented bar): the CanvasGroups above it (a view turns a locked choice's group off)
        static bool GroupsAllow(Transform t) => StyledPart.GroupsAllow(t);

        // a node's tooltip as shown (null: none)
        static string TipOf(SpecNode n)
        {
            string s = n.Tip?.Invoke();
            return string.IsNullOrEmpty(s) ? null : Clean(KodeWindow.Loc(s));
        }

        static string TooltipOf(GameObject go)
        {
            TooltipTrigger tr = go.GetComponent<TooltipTrigger>();
            string s = tr?.Text?.Invoke();
            return string.IsNullOrEmpty(s) ? null : Clean(KodeWindow.Loc(s));
        }

        /// <summary>A read-out's or an icon button's label: the text before it in its row, else after it; in a column, the text right above.</summary>
        static string LabelNear(Transform anchor)
        {
            Transform row = anchor.parent;
            if (row == null) return "";
            int at = anchor.GetSiblingIndex();
            if (row.GetComponent<HorizontalLayoutGroup>() != null || row.GetComponent<KodeUI.TableRow>() != null)
            {
                for (int i = at - 1; i >= 0; i--)
                {
                    string s = TextOf(row.GetChild(i));
                    if (s != null) return s;
                }
                for (int i = at + 1; i < row.childCount; i++)
                {
                    string s = TextOf(row.GetChild(i));
                    if (s != null) return s;
                }
            }
            else if (at > 0) return TextOf(row.GetChild(at - 1)) ?? "";
            return "";
        }

        // a plain label's text: not another control's (a live value, a field)
        static string TextOf(Transform t)
        {
            if (t.name == "LiveCell" || t.GetComponent<Selectable>() != null) return null;
            TMP_Text tx = t.GetComponentInChildren<TMP_Text>(true);
            if (tx == null || tx.GetComponentInParent<Selectable>() != null) return null;
            string s = Clean(tx.text);
            return s.Length > 0 ? s : null;
        }

        /// <summary>Rich-text tags and padding out: an agent matches labels as a person reads them.</summary>
        public static string Clean(string s)
        {
            if (s == null) return "";
            s = s.Replace("​", "");
            if (s.IndexOf('<') < 0) return s.Trim();
            var sb = new StringBuilder(s.Length);
            bool tag = false;
            foreach (char c in s)
            {
                if (c == '<') tag = true;
                else if (c == '>') tag = false;
                else if (!tag) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        /// <summary>The controls on screen, with their windows (the open dialog first, without a window).</summary>
        public static List<KeyValuePair<KodeWindow, Control>> Present(string within = null, string kind = null)
        {
            var all = new List<KeyValuePair<KodeWindow, Control>>();
            Control dialog = DialogControl();
            if (dialog != null && (kind == null || kind == "dialog")) all.Add(new KeyValuePair<KodeWindow, Control>(null, dialog));
            Control palette = PaletteControl();
            if (palette != null && (kind == null || kind == "palette")) all.Add(new KeyValuePair<KodeWindow, Control>(null, palette));
            if (kind == null || kind == "menu")
                foreach (Control menu in MenuControls())
                    all.Add(new KeyValuePair<KodeWindow, Control>(null, menu));
            foreach (KodeWindow w in OpenWindows())
            {
                if (!InWindow(w, within)) continue;
                foreach (Control c in Collect(w))
                    if (kind == null || c.Kind == kind)
                        all.Add(new KeyValuePair<KodeWindow, Control>(w, c));
            }
            return all;
        }

        // ---- snapshot and query ----

        public static string Snapshot(string within = null, bool readouts = true) => Snapshot(within, readouts, -1);

        /// <summary>
        /// The snapshot, or with <paramref name="since"/> 0 or more what changed since the answer whose <c>seq</c> it is
        /// (<see cref="WriteDiff"/>); -1: the whole snapshot.
        /// </summary>
        public static string Snapshot(string within, bool readouts, long since) => Snapshot(within, readouts, since, false);

        /// <summary><see cref="Snapshot(string, bool, long)"/>, each window written whole with its <c>layout</c> when <paramref name="layout"/> (<see cref="WriteLayout"/>).</summary>
        public static string Snapshot(string within, bool readouts, long since, bool layout)
        {
            var j = new JsonWriter();
            WriteSnapshot(j, within, readouts, since, layout);
            return j.ToString();
        }

        // one writer for every snapshot sent as bytes, its text copied into a kept char[] and encoded into a pooled byte[] the server's
        // worker sends and gives back: no string and no encoder's array made per request
        static readonly JsonWriter snapWriter = new JsonWriter(32 * 1024);
        static char[] snapChars = new char[32 * 1024];
        static readonly System.Collections.Concurrent.ConcurrentBag<byte[]> bytePool = new System.Collections.Concurrent.ConcurrentBag<byte[]>();

        /// <summary>
        /// <see cref="Snapshot(string, bool, long)"/> as UTF-8, its first <paramref name="length"/> bytes in a pooled buffer: give it back
        /// with <see cref="ReturnBytes"/> once sent (from any thread). Main thread.
        /// </summary>
        public static byte[] SnapshotUtf8(string within, bool readouts, long since, out int length) =>
            SnapshotUtf8(within, readouts, since, false, out length);

        /// <summary><see cref="SnapshotUtf8(string, bool, long, out int)"/>, each window written whole with its <c>layout</c> when <paramref name="layout"/>.</summary>
        public static byte[] SnapshotUtf8(string within, bool readouts, long since, bool layout, out int length)
        {
            JsonWriter j = snapWriter.Reset();
            WriteSnapshot(j, within, readouts, since, layout);
            return Utf8(j, out length);
        }

        /// <summary><see cref="SnapshotUtf8(string, bool, long, out int)"/> of the whole snapshot.</summary>
        public static byte[] SnapshotUtf8(string within, bool readouts, out int length) => SnapshotUtf8(within, readouts, -1, out length);

        static byte[] Utf8(JsonWriter j, out int length)
        {
            int chars = j.Length;
            if (snapChars.Length < chars) snapChars = new char[chars * 2];
            j.CopyTo(snapChars);
            byte[] buf = RentBytes(Encoding.UTF8.GetMaxByteCount(chars));
            length = Encoding.UTF8.GetBytes(snapChars, 0, chars, buf, 0);
            return buf;
        }

        /// <summary>Gives back a buffer from <see cref="SnapshotUtf8"/>.</summary>
        public static void ReturnBytes(byte[] b)
        {
            if (b != null && bytePool.Count < 8) bytePool.Add(b);
        }

        static byte[] RentBytes(int size)
        {
            // one too small is dropped: the pool keeps the larger ones
            while (bytePool.TryTake(out byte[] b))
                if (b.Length >= size) return b;
            return new byte[Math.Max(size, 64 * 1024)];
        }

        // ---- the diff snapshot ----

        // what a control showed when a diff last compared it, and the seq that first saw it so
        sealed class Shadow
        {
            public string Kind, Label, Id, Description, Value, Range, Error;
            public string[] Items, Sources, Actions;
            public bool Enabled, Invalid, Busy;
            public long ChangedAt;
        }

        sealed class DiffState
        {
            public readonly Dictionary<string, Shadow> Shadows = new Dictionary<string, Shadow>();
            public readonly List<string> Refs = new List<string>();

            // the seq its list of refs last changed, and the last seq that listed it
            public long StructureAt, ListedAt;

            // the language its last list was written in
            public string Language;

            // the last seq whose answer did not list it (closed, hidden, or outside "within"): a client that got that answer dropped the
            // window, so one asking since it, or since before it, gets the window whole
            public long GoneAt;
        }

        static readonly Dictionary<KodeWindow, DiffState> diffs = new Dictionary<KodeWindow, DiffState>();
        static readonly List<KodeWindow> diffsGone = new List<KodeWindow>();
        static long diffSeq;

        // true when a field the snapshot writes differs from the shadow, which then takes the new values
        static bool Changed(Shadow s, Control c)
        {
            if (s.Kind == c.Kind && s.Label == c.Label && s.Id == c.Id && s.Description == c.Description && s.Value == c.Value && s.Range == c.Range &&
                s.Error == c.Error && s.Enabled == c.Enabled && s.Invalid == c.Invalid && s.Busy == c.Busy && SameStrings(s.Items, c.Items) &&
                SameStrings(s.Sources, c.Sources) && SameStrings(s.Actions, c.Actions))
                return false;
            s.Kind = c.Kind;
            s.Label = c.Label;
            s.Id = c.Id;
            s.Description = c.Description;
            s.Value = c.Value;
            s.Range = c.Range;
            s.Error = c.Error;
            s.Enabled = c.Enabled;
            s.Invalid = c.Invalid;
            s.Busy = c.Busy;
            s.Items = c.Items;
            s.Sources = c.Sources;
            s.Actions = c.Actions;
            return true;
        }

        static bool SameStrings(string[] a, string[] b)
        {
            if (a == b) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// A diff snapshot: the snapshot's dialog, palette and menus whole, then each window listed with "full": true and all its
        /// controls when its list of controls changed after <paramref name="since"/> (or it wasn't listed at <paramref name="since"/>,
        /// or <paramref name="since"/> is 0, or one this server never gave), else with only the controls whose written fields changed
        /// after it. A window not listed is closed (or outside <paramref name="within"/>). The answer's <c>seq</c> is the next call's
        /// since. Changes are seen when a diff is asked for, for every client at once: a value that changed and came back between two
        /// diffs is no change.
        /// </summary>
        static void WriteDiff(JsonWriter j, string within, bool readouts, long since, bool layout)
        {
            long seq = ++diffSeq;
            if (since >= seq) since = 0;
            j.Open().Prop("version", Version).Prop("session", Session).Prop("seq", seq).Prop("theme", Theme.Version);
            Control dialog = WriteOverlays(j);
            j.OpenArray("windows");
            foreach (KodeWindow w in OpenWindows())
            {
                if (!InWindow(w, within)) continue;
                if (!diffs.TryGetValue(w, out DiffState d))
                {
                    diffsGone.Clear();
                    foreach (KodeWindow k in diffs.Keys)
                        if (k.IsGone) diffsGone.Add(k);
                    foreach (KodeWindow k in diffsGone) diffs.Remove(k);
                    diffs[w] = d = new DiffState { StructureAt = seq };
                }
                List<Control> list = CollectKept(w);
                // a language switch makes the window whole again: its layout's texts are in the language it was written in
                string language = KSP.Localization.Localizer.CurrentLanguage;
                if (d.Language != language)
                {
                    d.Language = language;
                    d.StructureAt = seq;
                }
                // its list of refs (the read-outs left out when not asked for) against the last one
                int n = 0;
                bool same = true;
                for (int i = 0; i < list.Count; i++)
                {
                    Control c = list[i];
                    if (!readouts && c.Kind == "readout") continue;
                    if (n >= d.Refs.Count || d.Refs[n] != c.Ref) same = false;
                    n++;
                }
                if (n != d.Refs.Count) same = false;
                if (!same)
                {
                    d.Refs.Clear();
                    for (int i = 0; i < list.Count; i++)
                        if (readouts || list[i].Kind != "readout")
                            d.Refs.Add(list[i].Ref);
                    d.StructureAt = seq;
                }
                for (int i = 0; i < list.Count; i++)
                {
                    Control c = list[i];
                    if (!readouts && c.Kind == "readout") continue;
                    if (!d.Shadows.TryGetValue(c.Ref, out Shadow s)) d.Shadows[c.Ref] = s = new Shadow();
                    if (Changed(s, c) || s.ChangedAt == 0) s.ChangedAt = seq;
                }
                bool full = since <= 0 || d.StructureAt > since || d.ListedAt == 0 || d.GoneAt >= since;
                d.ListedAt = seq;
                WindowHead(j, w, dialog);
                if (full) j.Prop("full", true);
                j.OpenArray("controls");
                for (int i = 0; i < list.Count; i++)
                {
                    Control c = list[i];
                    if (!readouts && c.Kind == "readout") continue;
                    if (!full && d.Shadows[c.Ref].ChangedAt <= since) continue;
                    j.Open();
                    Fields(j, c, null);
                    j.Close();
                }
                j.CloseArray();
                if (full && layout) WriteLayout(j, w, list, readouts);
                j.Close();
            }
            // the windows this answer left out are gone for its client
            foreach (DiffState d in diffs.Values)
                if (d.ListedAt != seq)
                    d.GoneAt = seq;
            j.CloseArray().Close();
        }

        /// <summary>A snapshot's since from its query: none is -1 (the whole snapshot); one that isn't a number is the client's mistake.</summary>
        public static long SinceOf(string q)
        {
            if (string.IsNullOrEmpty(q)) return -1;
            if (!long.TryParse(q, NumberStyles.Integer, CultureInfo.InvariantCulture, out long since)) throw new FormatException("since takes the seq of an earlier diff snapshot, or 0");
            return since < 0 ? -1 : since;
        }

        static void WriteSnapshot(JsonWriter j, string within, bool readouts, long since, bool layout)
        {
            if (since >= 0)
            {
                WriteDiff(j, within, readouts, since, layout);
                return;
            }
            j.Open().Prop("version", Version).Prop("session", Session).Prop("theme", Theme.Version);
            Control dialog = WriteOverlays(j);
            j.OpenArray("windows");
            foreach (KodeWindow w in OpenWindows())
            {
                if (!InWindow(w, within)) continue;
                WindowHead(j, w, dialog);
                j.OpenArray("controls");
                List<Control> controls = CollectKept(w);
                for (int i = 0; i < controls.Count; i++)
                {
                    Control c = controls[i];
                    if (!readouts && c.Kind == "readout") continue;
                    j.Open();
                    Fields(j, c, null);
                    j.Close();
                }
                j.CloseArray();
                if (layout) WriteLayout(j, w, controls, readouts);
                j.Close();
            }
            j.CloseArray().Close();
        }

        static void WindowHead(JsonWriter j, KodeWindow w, Control dialog)
        {
            j.Open().Prop("ref", RefOf(w)).Prop("title", TitleOf(w));
            // its name in every language, which "within" takes: the module, also as the window's id
            if (w.ModuleName != null) j.Prop("module", w.ModuleName).Prop("id", w.ModuleName);
            // no uGUI view (KodeWindow.HeadlessSpec): its layout has no widths, a page lays it out itself
            if (w.IsHeadlessWindow) j.Prop("headless", true);
            // the open dialog's own window: its controls (what its content drew) take steps; the other windows are behind it, and
            // their controls refuse until it is answered
            if (InDialog(w)) j.Prop("dialog", true);
            else if (dialog != null) j.Prop("blocked", true);
        }

        // the dialog, the palette and the open menus, written whole; returns the dialog
        static Control WriteOverlays(JsonWriter j)
        {
            Control dialog = DialogControl();
            if (dialog != null)
            {
                j.Open("dialog");
                Fields(j, dialog, null);
                // the window that holds its content's controls, in "windows" below
                KodeWindow dw = Dialogs.View?.Window;
                if (dw != null) j.Prop("window", RefOf(dw));
                j.Close();
            }
            Control palette = PaletteControl();
            if (palette != null)
            {
                j.Open("palette");
                Fields(j, palette, null);
                j.Close();
            }
            // the open menus, a level each (the root first, then the submenu it has open): there only while one is open
            List<Control> menus = MenuControls();
            if (menus.Count > 0)
            {
                j.OpenArray("menus");
                foreach (Control m in menus)
                {
                    j.Open();
                    Fields(j, m, null);
                    j.Close();
                }
                j.CloseArray();
            }
            return dialog;
        }

        public static string Query(string text, string kind = null, string within = null)
        {
            var j = new JsonWriter();
            j.Open().Prop("version", Version).OpenArray("matches");
            int n = 0;
            foreach (KeyValuePair<KodeWindow, Control> p in Present(within, kind))
            {
                Control c = p.Value;
                if (text != null && !Contains(c.Label, text) && !Contains(c.Value, text) && !Contains(c.Description, text)) continue;
                j.Open();
                Fields(j, c, p.Key != null ? TitleOf(p.Key) : null);
                j.Close();
                if (++n == 100) break;
            }
            return j.CloseArray().Close().ToString();
        }

        static bool Contains(string s, string text) => s != null && s.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

        static void Fields(JsonWriter j, Control c, string window)
        {
            j.Prop("ref", c.Ref).Prop("kind", c.Kind).Prop("label", c.Label ?? "");
            if (window != null) j.Prop("window", window);
            if (window != null && c.Module != null) j.Prop("module", c.Module);
            if (!string.IsNullOrEmpty(c.Id)) j.Prop("id", c.Id);
            if (!string.IsNullOrEmpty(c.Description)) j.Prop("description", c.Description);
            if (c.Value != null) j.Prop("value", c.Value);
            if (c.Items != null) j.Strings("items", c.Items);
            if (c.Sources != null) j.Strings("sources", c.Sources);
            if (c.Range != null) j.Prop("range", c.Range);
            if (c.Invalid) j.Prop("invalid", true);
            if (!string.IsNullOrEmpty(c.Error)) j.Prop("error", c.Error);
            if (c.Busy) j.Prop("busy", true);
            if (!c.Enabled) j.Prop("disabled", true);
            // a disabled control, or a button whose action is under way, has no action a person could take
            else if (!c.Busy && c.Actions != null && c.Actions.Length > 0) j.Strings("actions", c.Actions);
        }

        // ---- act ----

        public struct Step
        {
            /// <summary>The control: a ref, or a label (<see cref="Resolve"/>); <see cref="Id"/> names it by its id instead.</summary>
            public string Ref, Action, Within;

            /// <summary>The control's id (<see cref="CommitTarget.Id"/>), given as an id: only an id matches it.</summary>
            public string Id;

            public string[] Args;
        }

        /// <summary>
        /// A step's control (<see cref="ControlMatch"/>): an id given as an id; else a ref; else, among the controls with the action, a
        /// label or an id equal to the target (case-insensitive for the label); else the one label it begins; else the one label holding
        /// it as whole words. Never a plain substring: "Engage" must not find "Disengage". More than one candidate at the first rule that
        /// finds any is an error listing them, also when one of them matched by its id and another by its label.
        /// </summary>
        public static Control Resolve(string target, string within, string action, out string error) => Resolve(target, null, within, action, out error);

        public static Control Resolve(string target, string id, string within, string action, out string error)
        {
            error = null;
            List<KeyValuePair<KodeWindow, Control>> present = Present(within);
            var names = new ControlName[present.Count];
            for (int i = 0; i < present.Count; i++)
            {
                Control c = present[i].Value;
                names[i] = new ControlName
                {
                    Ref = c.Ref, Id = c.Id, Label = c.Label,
                    TakesAction = action == null || c.Actions != null && Array.IndexOf(c.Actions, action) >= 0 || Alias(c, action)
                };
            }
            var candidates = new List<int>();
            int k = ControlMatch.Resolve(names, target, id, candidates);
            if (k >= 0) return present[k].Value;
            string what = id != null ? "id \"" + id + "\"" : "\"" + target + "\"";
            if (k == -1)
            {
                error = "no control " + (id != null ? "with " : "") + what + (action != null ? " with action " + action : "") + (within != null ? " in \"" + within + "\"" : "");
                return null;
            }
            var listed = new List<string>();
            foreach (int i in candidates)
            {
                Control c = present[i].Value;
                listed.Add(c.Ref + " (" + c.Kind + " \"" + c.Label + "\"" + (c.Id != null ? ", id \"" + c.Id + "\"" : "") + ", " + (c.Window != null ? TitleOf(c.Window) : "dialog") + ")");
            }
            error = what + " is ambiguous: " + string.Join("; ", listed);
            return null;
        }

        // the action names of #324's bridge, still taken
        static bool Alias(Control c, string action)
        {
            switch (c.Kind)
            {
                case "switch":
                case "checkbox":
                case "chip":
                    return action == "toggle";
                case "stepper":
                    return action == "increment" || action == "decrement";
                default:
                    return false;
            }
        }

        /// <summary>Runs the steps in order and stops at the first failure (no rollback, as in ui-sdk's act).</summary>
        public static string Act(IList<Step> steps)
        {
            var j = new JsonWriter();
            j.Open().Prop("version", Version);
            var acted = new List<string>();
            string error = null;
            int failed = -1;
            for (int i = 0; i < steps.Count && error == null; i++)
            {
                Step s = steps[i];
                string[] args = s.Args ?? new string[0];
                Control c = Resolve(s.Ref, s.Id, s.Within, s.Action, out error);
                if (c == null)
                {
                    failed = i;
                    break;
                }
                if (!c.Enabled) error = c.Ref + " (" + c.Label + ") is disabled";
                else if (c.Busy) error = c.Ref + " (" + c.Label + ") is busy: the action is under way";
                // the dialog's own window (what its content drew: a list of sites, a field) is in front of the blocker, as for a person
                else if (c.Kind != "dialog" && Dialogs.Queue.Current is DialogModel open && !InDialog(c.Window))
                    error = "the dialog \"" + Shown(open.Title) + "\" is open: answer it first (ref \"dialog\": confirm, cancel" + (open.OtherText != null ? ", other" : "") + ")";
                // the palette's blocker covers the windows, as a dialog's does
                else if (c.Kind != "palette" && c.Kind != "dialog" && CommandPalette.IsOpen)
                    error = "the command palette is open: close it first (ref \"palette\": close)";
                else if (!Allow(c, s.Action, args)) error = c.Ref + ": " + s.Action + " was not allowed";
                else
                {
                    KodeWindow acting = c.Window != null && c.Window.IsHeadlessWindow ? c.Window : null;
                    ActingOnHeadless = acting;
                    try
                    {
                        error = Run(c, s.Action ?? "", args);
                    }
                    catch (Exception e)
                    {
                        error = e.GetType().Name + ": " + e.Message;
                    }
                    finally
                    {
                        ActingOnHeadless = null;
                    }
                    if (!acted.Contains(c.Ref)) acted.Add(c.Ref);
                    // the window shows the change at once, as after a click
                    c.Window?.Sync();
                }
                if (error != null) failed = i;
            }
            j.Prop("ok", error == null);
            if (error != null) j.Open("error").Prop("step", failed).Prop("message", error).Close();
            // each acted control as it is now: what the steps resolved to
            j.OpenArray("values");
            List<KeyValuePair<KodeWindow, Control>> now = Present();
            foreach (string r in acted)
                foreach (KeyValuePair<KodeWindow, Control> p in now)
                    if (p.Value.Ref == r)
                    {
                        j.Open();
                        Fields(j, p.Value, p.Key != null ? TitleOf(p.Key) : null);
                        j.Close();
                    }
            j.CloseArray();
            return j.Close().ToString();
        }

        /// <summary>One action on one control, as the agent. Null on success, else what went wrong.</summary>
        /// <summary>
        /// The window with no uGUI (<see cref="KodeWindow.IsHeadlessWindow"/>) an act is running on now, else null: a dialog it raises
        /// with no owner is answered through the bridge only (<see cref="Dialogs.InPageOnly"/>).
        /// </summary>
        public static KodeWindow ActingOnHeadless { get; private set; }

        public static string Run(Control c, string action, string[] args)
        {
            using (CommitPath.As(Agent))
            {
                // a mod's own widget: its kind's hook acts (it may click, type or call its model)
                if (c.Node != null) return AgentKinds.Act(c.Node, action, args);
                switch (c.Kind)
                {
                    case "button":
                        if (action != "press") return "a button takes press";
                        // a headless window's button: its model, as a click would run it
                        if (c.ButtonModel != null) c.ButtonModel.Activate(Agent);
                        else Click(c.Button.gameObject);
                        return null;
                    case "disclosure" when c.Fold != null:
                        if (action == "toggle" || action == "expand" && !c.Fold.IsOpen || action == "collapse" && c.Fold.IsOpen) c.Fold.Toggle(Agent);
                        else if (action != "expand" && action != "collapse") return "a header takes expand, collapse or toggle";
                        return null;
                    case "disclosure":
                        if (action == "toggle" || action == "expand" && !c.Disclosure.Open || action == "collapse" && c.Disclosure.Open) c.Disclosure.Flip();
                        else if (action != "expand" && action != "collapse") return "a header takes expand, collapse or toggle";
                        return null;
                    case "readout":
                        return "a read-out has no action";
                    case "meter":
                        return "a meter has no action";
                    case "pips":
                        return "pips have no action";
                    case "table":
                        return Table(c.Table, action, args);
                    case "split":
                        return Split(c.Split.Model, action, args);
                    case "scroll":
                        if (action != "scroll") return "a scroll list takes scroll";
                        if (c.Scroll == null) return "the list is gone";
                        return ControlActions.Scroll(c.Scroll.Model, args);
                    case "dialog":
                        return Dialog(c.Dialog, action, args);
                    case "canvas":
                        return ControlActions.Canvas(c.Canvas.Model, action, args);
                    case "palette":
                        return Palette(action, args);
                    case "menu":
                        return Menu(c, action, args);
                    case "cycle" when action == "next" || action == "previous":
                        return Cycle(c, action == "next");
                    case "stepper" when action == "set":
                    case "text" when action == "set":
                    case "number" when action == "set":
                        return TypeInto(c, args);
                    default:
                        return ControlActions.Run(c.Target, action, args);
                }
            }
        }

        /// <summary>A click through uGUI's event system, as the pointer: down, up, click (a repeat button acts on down).</summary>
        public static void Click(GameObject go)
        {
            var e = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, clickCount = 1 };
            ExecuteEvents.Execute(go, e, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(go, e, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(go, e, ExecuteEvents.pointerClickHandler);
        }

        // an arrow selector's [<] or [>]: the first or the last button of its row
        static string Cycle(Control c, bool next)
        {
            Button[] buttons = c.Anchor.GetComponentsInChildren<Button>(false);
            if (buttons.Length < 2) return "the arrow selector has no buttons";
            Click((next ? buttons[buttons.Length - 1] : buttons[0]).gameObject);
            return null;
        }

        // TMP's "the edit ended with Escape": set by Escape, cleared only when the field is activated (a click), which the agent's edit
        // never does. Left set, the field's end-of-edit listener would cancel every agent edit after a person's Escape
        static readonly FieldInfo wasCanceled = typeof(TMP_InputField).GetField("m_WasCanceled", BindingFlags.NonPublic | BindingFlags.Instance);

        // a text typed into its field as one edit, as a person: select, the text, Enter, focus off; the view's own end-of-edit runs.
        // An edit the field didn't take (cancelled, or the value left as it was) is an error
        static string TypeInto(Control c, string[] args)
        {
            if (args.Length < 1) return "set takes a text";
            // a headless window's field: no input field, its model takes the text
            TMP_InputField input = c.Anchor != null ? c.Anchor.GetComponentInChildren<TMP_InputField>(false) : null;
            if (input == null) return ControlActions.Run(c.Target, "set", args);
            if (!input.IsInteractable()) return "the field is disabled";
            string s = args[0] ?? "";
            string before = input.text;
            string valueBefore = Text(c.Target.Read());
            // a new edit, as a click's activation begins one: not cancelled
            wasCanceled?.SetValue(input, false);
            input.onSelect.Invoke(input.text);
            input.text = s;
            bool valid = c.Target.Model is StepperModel sm ? sm.Valid : c.Target.Model is NumberModel nm ? nm.Valid
                : !(c.Target.Model is TextFieldModel tm) || tm.ParsesNow();
            if (!valid)
            {
                string refusal = c.Target.Model is NumberModel n ? ControlActions.NumberRefusal(n, s) : "the field does not accept \"" + s + "\"";
                // refused: the edit ends as Escape would (the text it began with written back), like ControlActions' set
                input.text = before;
                input.onEndEdit.Invoke(input.text);
                input.onDeselect.Invoke(input.text);
                return refusal;
            }
            input.onSubmit.Invoke(input.text);
            input.onEndEdit.Invoke(input.text);
            input.onDeselect.Invoke(input.text);
            // read back: a text other than the value had must have changed it (the setter may normalise the text, so not compared to s)
            string valueAfter = Text(c.Target.Read());
            if (valueAfter == valueBefore && s != before && s != valueBefore)
                return "the field kept \"" + valueAfter + "\": the edit of \"" + s + "\" did not take";
            return null;
        }

        static string Table(TableGrid grid, string action, string[] args)
        {
            TableModel m = grid.Model;
            if (args.Length < 1)
            {
                if (action == "sort") return "sort takes a column's header, then asc, desc or none (omitted: the next in the press's cycle)";
                if (action == "resize") return "resize takes a column's header, then a width in layout units or fit";
                return action + " takes a " + (action == "hide" ? "column's header" : "row number");
            }
            if (action == "select")
            {
                if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int row) || row < 0 || row >= m.RowCount)
                    return "no row " + args[0] + " (" + m.RowCount + " rows)";
                // selects (adds the row to the selection); a row already selected stays selected
                m.Selection.SelectRows(row, row, Agent);
                return null;
            }
            if (action == "hide")
            {
                for (int i = 0; i < m.Columns.Count; i++)
                    if (m.Columns[i].Visible && string.Equals(m.Columns[i].Header ?? m.Columns[i].Name, args[0], StringComparison.OrdinalIgnoreCase))
                        return m.Hide(i, Agent) ? null : "the column can't be hidden";
                return "no visible column \"" + args[0] + "\"";
            }
            if (action == "sort")
            {
                // a header's text, then asc, desc or none (omitted: the next in the press's cycle)
                int col = VisibleColumn(m, args[0]);
                if (col < 0) return "no visible column \"" + args[0] + "\"";
                string how = args.Length > 1 ? args[1].ToLowerInvariant() : null;
                if (how == null) return m.SortBy(col, Agent) ? null : "the column is not sortable";
                if (how == "none") return m.ClearSort(Agent) || !m.IsSorted ? null : "the sort stays";
                if (how != "asc" && how != "desc") return "sort takes a header and asc, desc or none";
                return m.SetSort(col, how == "desc", Agent) ? null : "the column is not sortable";
            }
            if (action == "resize")
            {
                // a header's text, then a width in layout units, or "fit"
                int col = VisibleColumn(m, args[0]);
                if (col < 0) return "no visible column \"" + args[0] + "\"";
                // fit by the grid, which measures the header and cells as drawn (a fixed column takes that width)
                if (args.Length > 1 && args[1] == "fit") return grid.FitColumn(col, Agent) ? null : "the column can't be fitted (it already fits, or is not resizable)";
                if (args.Length < 2 || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float width)) return "resize takes a header and a width or fit";
                return m.ResizeColumn(col, width, Agent) ? null : "the column can't be resized to " + args[1];
            }
            return "a table takes select, hide, sort or resize";
        }

        static int VisibleColumn(TableModel m, string header)
        {
            for (int i = 0; i < m.Columns.Count; i++)
                if (m.Columns[i].Visible && string.Equals(m.Columns[i].Header ?? m.Columns[i].Name, header, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        // a split: size <panel> <units> (the panel and its neighbour share what they held, clamped), collapse <handle> (a double-click's toggle)
        static string Split(SplitModel m, string action, string[] args)
        {
            if (action == "size")
            {
                if (args.Length < 2 || !int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int panel) ||
                    !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float units))
                    return "size takes a panel number and a size in canvas units";
                if (panel < 0 || panel >= m.PanelCount) return "no panel " + args[0] + " (" + m.PanelCount + " panels)";
                return m.SetSize(panel, units, Agent) ? null : "refused (disabled, no change, or its extent is not known yet)";
            }
            if (action == "collapse")
            {
                if (args.Length < 1 || !int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int handle) || handle < 0 || handle >= m.HandleCount)
                    return "collapse takes a handle number (0 to " + (m.HandleCount - 1) + ")";
                return m.ToggleCollapse(handle, Agent) ? null : "nothing collapses or restores next to that handle";
            }
            return "a split takes size or collapse";
        }

        static string Dialog(DialogModel d, string action, string[] args)
        {
            switch (action)
            {
                case "confirm":
                    return d.Press(DialogStop.Confirm, Agent) ? null : "the dialog can't be confirmed now" + (d.HasInput ? " (its input is not valid)" : "");
                case "cancel":
                    // as Escape: a message, which has no Cancel button, is dismissed (no action)
                    return d.Cancel(Agent) ? null : "the dialog can't be cancelled";
                case "other":
                    return d.Press(DialogStop.Other, Agent) ? null : "the dialog has no third answer";
                case "type":
                    if (!d.HasInput) return "the dialog has no input";
                    d.Input = args.Length > 0 ? args[0] ?? "" : "";
                    return null;
                case "select":
                case "open":
                case "go":
                    return d.Subject is FilePickerModel picker ? ControlActions.Picker(picker, action, args) : "this dialog has no file picker";
                default:
                    return "a dialog takes confirm, cancel, other or type" + (d.Subject is FilePickerModel ? ", or select, open or go in its file picker" : "");
            }
        }

        // ---- undo by source ----

        static bool ParseSource(string s, out ChangeSource? source)
        {
            source = null;
            if (string.IsNullOrEmpty(s) || s == "any") return true;
            if (Enum.TryParse(s, true, out ChangeSource v))
            {
                source = v;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Undoes (or redoes) the most recent change of <paramref name="source"/> (agent, pointer, keyboard, program; null or "any": any)
        /// over every window (<see cref="KodeWindow.History"/>), as the agent. Only windows whose view opted into undo record changes.
        /// </summary>
        public static string Undo(string source, bool redo)
        {
            if (!ParseSource(source, out ChangeSource? s)) return Error("source is agent, pointer, keyboard, program or any");
            // a person can't reach a window's undo behind a dialog either
            if (Dialogs.Queue.Current is DialogModel open) return Error("the dialog \"" + Shown(open.Title) + "\" is open: answer it first");
            int before = KodeWindow.History.Count(s);
            UndoResult r;
            using (CommitPath.As(Agent))
                r = redo ? KodeWindow.History.Redo(s) : KodeWindow.History.Undo(s);
            return new JsonWriter().Open().Prop("version", Version).Prop("ok", r == UndoResult.Done).Prop("result", r.ToString())
                .Prop("undoable", KodeWindow.History.Count(s)).Prop("undoableBefore", before).Close().ToString();
        }

        // ---- the change feed ----

        struct Change
        {
            public long Seq, Commit;
            public string Type, Window, Module, Ref, Id, Label, Kind, Previous, Value, Source, Reason, Actor;
            public int Count;
            public bool Settled, Changed;
        }

        const int FeedSize = 500;
        static readonly Change[] feed = new Change[FeedSize];
        static long seq;
        static bool listening;

        /// <summary>This launch of the game: a client that kept a "since" from another launch sees the session change.</summary>
        public static readonly string Session = NewSession();

        static string NewSession()
        {
            var b = new byte[6];
            new System.Random().NextBytes(b);
            return DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "-" + BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>True while the change feed records (the server runs).</summary>
        public static bool Listening => listening;

        /// <summary>
        /// Starts the change feed (the server does when it starts): a record per commit, button press, fold, column hidden, dialog
        /// shown or answered, and window shown or hidden, while the bridge runs.
        /// </summary>
        public static void Listen()
        {
            if (listening) return;
            listening = true;
            KodeWindow.AnyCommit += OnCommit;
            KodeWindow.AnySettled += OnSettled;
            KodeWindow.AnyAction += OnAction;
            KodeWindow.AnyContentsChanged += MarkStale;
            WindowBehaviour.AnyShown += OnShown;
            TableModel.AnyHidden += OnHidden;
            Dialogs.Queue.Opened += OnDialog;
        }

        public static void StopListening()
        {
            if (!listening) return;
            listening = false;
            KodeWindow.AnyCommit -= OnCommit;
            KodeWindow.AnySettled -= OnSettled;
            KodeWindow.AnyAction -= OnAction;
            KodeWindow.AnyContentsChanged -= MarkStale;
            DropCaches();
            WindowBehaviour.AnyShown -= OnShown;
            TableModel.AnyHidden -= OnHidden;
            Dialogs.Queue.Opened -= OnDialog;
        }

        static void OnCommit(KodeWindow w, Commit c) => Record(w, c, false);

        static void OnSettled(KodeWindow w, Commit c) => Record(w, c, true);

        static string Lower(ChangeSource s) => s.ToString().ToLowerInvariant();

        // the fields copied: a kept commit would keep its window's controls alive
        static void Record(KodeWindow w, Commit c, bool settled)
        {
            CommitTarget t = c.Target;
            seq++;
            feed[seq % FeedSize] = new Change
            {
                Seq = seq, Commit = c.Seq, Type = "commit", Window = TitleOf(w), Module = w.ModuleName, Ref = RefOf(w) + "." + t?.Key, Id = t?.Id,
                Label = t?.Model is IDescribeParts m && !string.IsNullOrEmpty(m.Label) ? m.Label : KodeWindow.ShownLabel(t?.Label),
                Kind = ControlInfo.KindOf(t), Previous = Text(c.Old), Value = Text(c.New),
                Source = Lower(c.Source), Reason = ChangeReasons.Name(c.Reason), Actor = c.Actor.ToString().ToLowerInvariant(), Count = c.Count,
                Settled = settled, Changed = c.Changed
            };
        }

        // an action that is no commit: one record, settled at once
        static void Record(string type, string window, string r, string kind, string label, string value, ChangeSource source, KodeWindow w = null, string id = null)
        {
            seq++;
            feed[seq % FeedSize] = new Change
            {
                Seq = seq, Type = type, Window = window ?? "", Module = w?.ModuleName, Ref = r ?? "", Id = id, Kind = kind, Label = label ?? "", Previous = "",
                Value = value ?? "",
                Source = Lower(source), Actor = ChangeSources.Actor(source).ToString().ToLowerInvariant(), Count = 1, Settled = true, Changed = true
            };
        }

        static void OnAction(KodeWindow w, ViewAction a)
        {
            if (a.Type == "press")
            {
                var b = a.Control as Button ?? (a.Control != null ? a.Control.GetComponent<Button>() : null);
                if (b == null) return;
                Control c = FromButton(w, refs.Of(w.Serial, 'b', b.GetInstanceID()), b);
                Record("press", TitleOf(w), c.Ref, "button", c.Label, null, a.Source, w, ButtonId(w, b));
            }
            else if (a.Type == "fold")
            {
                KodeWindow.Disclosure d = a.Control != null ? a.Control.GetComponent<KodeWindow.Disclosure>() : null;
                Record("fold", TitleOf(w), d != null ? refs.Of(w.Serial, 'd', d.GetInstanceID()) : null, "disclosure", a.Label, a.Value, a.Source, w);
            }
        }

        static void OnShown(WindowBehaviour b, bool shown)
        {
            KodeWindow w = b.Window;
            string title;
            try
            {
                title = TitleOf(w);
            }
            catch (Exception)
            {
                title = RefOf(w); // torn down with its scene
            }
            Record("window", title, RefOf(w), "window", title, shown ? "open" : "closed", CommitPath.Resolve(ChangeSource.Program), w, w.ModuleName);
        }

        static void OnHidden(TableModel m, TableColumn column, ChangeSource source)
        {
            // the table's window: looked up only when a column is hidden
            string window = null, r = null;
            foreach (KodeWindow w in OpenWindows())
                // a headless window has no table
                if (w.Root != null)
                foreach (TableGridHandle h in w.Root.GetComponentsInChildren<TableGridHandle>(false))
                    if (h.Grid != null && h.Grid.Model == m)
                    {
                        window = TitleOf(w);
                        r = refs.Of(w.Serial, 't', h.GetInstanceID());
                    }
            Record("hide", window, r, "table", m.Label, column.Header ?? column.Name, source);
        }

        static void OnDialog(DialogModel d)
        {
            Record("dialog", null, "dialog", "dialog", Shown(d.Title), "open", ChangeSource.Program);
            d.Closed += OnDialogClosed;
        }

        static void OnDialogClosed(DialogModel d)
        {
            d.Closed -= OnDialogClosed;
            if (listening) Record("dialog", null, "dialog", "dialog", Shown(d.Title), d.Result.ToString().ToLowerInvariant(), d.LastSource);
        }

        static string Text(object v)
        {
            if (v == null) return "";
            if (v is bool b) return b ? "true" : "false";
            if (v is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return v.ToString();
        }

        /// <summary>
        /// The records after <paramref name="since"/> (the "seq" of an earlier answer; 0 the first time), each with its "type": a commit
        /// (one per commit, again for each change a gesture adds to it, the same "commit" number, its count up, and one when it
        /// settles), a press (a button), a fold (a header), a hide (a table's column), a dialog (shown, then its answer) or a window (shown
        /// or hidden). A commit also has its "reason" (<see cref="ChangeReasons.Name"/>: itemPress, listNavigation, step, drag, typing,
        /// programmatic, undo, unspecified…); the other records have none. The answer's "session" names the launch; "oldest" is the first record kept, and "dropped" says records after
        /// <paramref name="since"/> were overwritten before this call (more than 500 since); "reset" says <paramref name="since"/> is past
        /// this launch's last record (a "since" kept from another launch).
        /// </summary>
        public static string Changes(long since)
        {
            var j = new JsonWriter();
            long oldest = Math.Max(1, seq - FeedSize + 1);
            j.Open().Prop("version", Version).Prop("session", Session).Prop("seq", seq).Prop("oldest", oldest).Prop("listening", listening);
            if (since > 0 && since + 1 < oldest) j.Prop("dropped", true);
            if (since > seq) j.Prop("reset", true);
            j.OpenArray("changes");
            for (long s = Math.Max(oldest, since + 1); s <= seq; s++)
            {
                Change c = feed[s % FeedSize];
                if (c.Seq != s) continue;
                j.Open().Prop("seq", c.Seq).Prop("type", c.Type).Prop("commit", c.Commit).Prop("window", c.Window).Prop("ref", c.Ref);
                if (c.Module != null) j.Prop("module", c.Module);
                if (c.Id != null) j.Prop("id", c.Id);
                j.Prop("label", c.Label ?? "").Prop("kind", c.Kind).Prop("previous", c.Previous).Prop("value", c.Value)
                    .Prop("source", c.Source);
                if (c.Reason != null) j.Prop("reason", c.Reason);
                j.Prop("actor", c.Actor).Prop("count", c.Count).Prop("settled", c.Settled).Prop("changed", c.Changed).Close();
            }
            j.CloseArray();
            return j.Close().ToString();
        }

        // ---- the wire protocol (HTTP or a test) ----

        /// <summary>
        /// GET / (the version, the session, the paths), GET /snapshot[?within=&amp;readouts=false], GET /query?text=&amp;kind=&amp;within=, GET /changes?since=n, GET /theme,
        /// POST /act {"steps":[{"ref" or "id","action","args","within"}]}, POST /undo {"source": "agent", "redo": false}. Returns JSON; an
        /// error is {"error": "..."}.
        /// </summary>
        public static string Handle(string path, IDictionary<string, string> query, string body)
        {
            try
            {
                string Q(string k) => query != null && query.TryGetValue(k, out string v) && v.Length > 0 ? v : null;
                switch (path.TrimEnd('/'))
                {
                    case "":
                    case "/version":
                        return About();
                    case "/snapshot":
                        return Snapshot(Q("within"), Q("readouts") != "false", SinceOf(Q("since")), Q("layout") == "true");
                    case "/theme":
                        return ThemeAnswer();
                    case "/icons":
                        return IconsAnswer(int.TryParse(Q("from"), out int from) ? from : 0);
                    case "/query":
                        return Query(Q("text"), Q("kind"), Q("within"));
                    case "/changes":
                        return Changes(long.TryParse(Q("since"), out long since) ? since : 0);
                    case "/act":
                        return Act(ParseSteps(body));
                    case "/undo":
                        Dictionary<string, object> u = JsonReader.Parse(string.IsNullOrEmpty(body) ? "{}" : body) as Dictionary<string, object>
                                                       ?? throw new FormatException("undo takes {\"source\": \"agent\", \"redo\": false}");
                        return Undo(u.TryGetValue("source", out object so) && so != null ? so.ToString() : "agent", u.TryGetValue("redo", out object ro) && ro is bool rb && rb);
                    default:
                        return Error("unknown path " + path + " (/, snapshot, query, changes, act, undo)");
                }
            }
            catch (FormatException e)
            {
                // the client's mistake: answered, not logged (an exception in the log opens KSP's console on the development player)
                return Error(e.Message);
            }
            catch (Exception e)
            {
                KodeLog.Error("the agent request " + path + " threw (answered as an error):", e);
                return Error(e.GetType().Name + ": " + e.Message);
            }
        }

        static string Error(string m) => new JsonWriter().Open().Prop("version", Version).Prop("error", m).Close().ToString();

        /// <summary>GET / : the protocol's version, the launch's session and the paths.</summary>
        public static string About() =>
            new JsonWriter().Open().Prop("version", Version).Prop("session", Session).Prop("listening", listening)
                .Strings("paths", new[] { "/snapshot", "/query", "/changes", "/act", "/undo", "/theme", "/icons" }).Close().ToString();

        /// <summary>The most steps one act takes: each resolves its control over every open window, on the main thread.</summary>
        public const int MaxSteps = 100;

        public static List<Step> ParseSteps(string body)
        {
            var steps = new List<Step>();
            if (!(JsonReader.Parse(body ?? "") is Dictionary<string, object> root) || !(root.TryGetValue("steps", out object o) && o is List<object> list))
                throw new FormatException("act takes {\"steps\": [...]}");
            if (list.Count > MaxSteps) throw new FormatException("an act takes at most " + MaxSteps + " steps (" + list.Count + " given)");
            foreach (object e in list)
            {
                if (!(e is Dictionary<string, object> d)) throw new FormatException("a step is an object");
                var s = new Step { Ref = Str(d, "ref"), Id = Str(d, "id"), Action = Str(d, "action"), Within = Str(d, "within") };
                if (d.TryGetValue("args", out object a) && a is List<object> al)
                {
                    s.Args = new string[al.Count];
                    for (int i = 0; i < al.Count; i++)
                        s.Args[i] = al[i] is double dv ? dv.ToString("R", CultureInfo.InvariantCulture) : al[i] is bool b ? (b ? "true" : "false") : al[i]?.ToString();
                }
                if (s.Ref == null && s.Id == null || s.Action == null) throw new FormatException("a step needs ref (or id) and action");
                steps.Add(s);
            }
            return steps;
        }

        static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out object v) ? v?.ToString() : null;
    }
}
