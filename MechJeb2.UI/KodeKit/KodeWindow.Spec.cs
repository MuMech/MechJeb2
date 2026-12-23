using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

namespace KodeKit
{
    // The window's description as data (Headless.WindowSpec): each factory records the node of what it made, in order, beside
    // the uGUI it builds. The node's View is the GameObject that stands for it here; a node is found from a GameObject through
    // its nearest recorded parent, so a factory whose content sits deeper (a section's body) still nests its children right.
    public partial class KodeWindow
    {
        WindowSpec spec;
        readonly Dictionary<GameObject, SpecNode> nodeOf = new Dictionary<GameObject, SpecNode>();

        /// <summary>What this window contains, as data: the nodes its factories recorded (<see cref="WindowSpec"/>).</summary>
        public WindowSpec Spec
        {
            get
            {
                if (spec != null) return spec;
                spec = new WindowSpec(Root != null ? Root.name : "", Commits, false);
                spec.LookTouched = (node, look) => SpecLooks.Touched(this, node, look);
                if (Root != null)
                {
                    spec.Root.View = Root.gameObject;
                    nodeOf[Root.gameObject] = spec.Root;
                }
                return spec;
            }
        }

        /// <summary>The node recorded for <paramref name="go"/> itself (null: none).</summary>
        public SpecNode NodeOf(GameObject go) => go != null && nodeOf.TryGetValue(go, out SpecNode n) && !n.Removed ? n : null;

        /// <summary>The node <paramref name="t"/> sits in: its own, or its nearest recorded parent's (the window's root at worst).</summary>
        public SpecNode NodeAt(Transform t)
        {
            for (; t != null; t = t.parent)
                if (nodeOf.TryGetValue(t.gameObject, out SpecNode n) && !n.Removed)
                    return n;
            return Spec.Root;
        }

        /// <summary>The node of a part a view holds (its own, or the one it sits in).</summary>
        public SpecNode NodeAt(UIObject part) => part != null ? NodeAt(part.transform) : Spec.Root;

        /// <summary>
        /// Records the node of what a factory made in <paramref name="parent"/>: its kind, the GameObject that stands for it, and
        /// what it carries. Called once per widget at build time.
        /// </summary>
        public SpecNode Record(UIObject parent, GameObject go, string kind, object model = null, string part = null, string text = null,
            CommitTarget target = null)
        {
            SpecNode at = parent != null ? NodeAt(parent.transform) : Spec.Root;
            SpecNode n = at.Add(kind);
            n.Model = model ?? target?.Model;
            n.Target = target;
            n.Part = part;
            n.Text = text ?? target?.Label;
            n.View = go;
            if (go != null)
            {
                nodeOf[go] = n;
                // what was given its object before the node was recorded: its name for the bridge, its tooltip
                ButtonName name = go.GetComponent<ButtonName>();
                if (name != null) n.Name = name.Name;
                TooltipTrigger tip = go.GetComponent<TooltipTrigger>();
                if (tip != null) n.ReadsTip(tip.Text);
            }
            if (n.Target != null) nodeOfKey[n.Target] = n;
            if (n.Model != null) nodeOfKey[n.Model] = n;
            // a canvas draws its own content (a graph's axis labels), a virtual list its pooled rows, a table its columns: what is built inside one
            // is its part, described by its model, not a node of the window (OwnsContent: a control inside one is found through its owner's node)
            if (OwnsContent(at)) n.Remove();
            return n;
        }

        /// <summary>
        /// The node of what a factory built in <paramref name="parent"/>: the node it is drawn from (<paramref name="from"/>, which its
        /// recorder made: <paramref name="go"/> becomes its object), else a new one (<see cref="Record"/>).
        /// </summary>
        internal SpecNode Recorded(SpecNode from, UIObject parent, GameObject go, string kind, object model = null, string part = null,
            string text = null, CommitTarget target = null)
        {
            if (from == null) return Record(parent, go, kind, model, part, text, target);
            Bind(from, go);
            return from;
        }

        /// <summary><see cref="Recorded"/> for a factory that has no window at hand.</summary>
        internal static SpecNode RecordedIn(SpecNode from, UIObject parent, GameObject go, string kind, object model = null, string part = null,
            string text = null)
        {
            if (from == null) return RecordIn(parent, go, kind, model, part, text);
            WindowOf(parent)?.Bind(from, go);
            return from;
        }

        // go stands for n from now on (its object as built, or a wider one: a toggle's row after its box)
        internal void Bind(SpecNode n, GameObject go)
        {
            if (n.View is GameObject old && old != null && old != go && nodeOf.TryGetValue(old, out SpecNode was) && was == n) nodeOf.Remove(old);
            n.View = go;
            nodeOf[go] = n;
            ButtonName name = go.GetComponent<ButtonName>();
            if (name != null) n.Name = name.Name;
            TooltipTrigger tip = go.GetComponent<TooltipTrigger>();
            if (tip != null && n.Tip == null) n.ReadsTip(tip.Text);
            if (n.Target != null) nodeOfKey[n.Target] = n;
            if (n.Model != null) nodeOfKey[n.Model] = n;
        }

        /// <summary>
        /// A factory's commit target: the one its node's recorder made (<paramref name="from"/>), else a new one on the window's path.
        /// </summary>
        internal CommitTarget<T> TargetOf<T>(SpecNode from, string kind, System.Func<T> get, System.Action<T> set, string label = null, bool persist = true) =>
            from != null ? (CommitTarget<T>)from.Target : Target(kind, get, set, label, persist);

        /// <summary>
        /// Draws a node a recorder made with what its factory was given besides (<paramref name="args"/>, which the kind's renderer
        /// reads: <see cref="SpecRenderers.ArgsOf"/>). With <paramref name="own"/>, KodeKit's own renderer draws it even when a mod
        /// replaced the kind's.
        /// </summary>
        internal static IPart Render(SpecNode n, SpecArgs args, bool own = false)
        {
            if (n.Spec.Headless) return n;
            n.Args = args;
            return Render(n, own);
        }

        /// <summary>
        /// Draws a node a recorder made for a widget of its own (<see cref="SpecKinds.Custom"/>, which has no renderer to replace):
        /// <paramref name="build"/> builds its uGUI in the parent's object and makes that the node's (<see cref="Recorded"/>). A headless
        /// window's stays a node.
        /// </summary>
        internal static IPart RenderCustom(SpecNode n, System.Action<UIObject> build)
        {
            if (n.Spec.Headless) return n;
            UIObject ui = UI(n.Parent);
            try
            {
                build(ui ?? throw new System.ArgumentException("the part has no uGUI object to draw in"));
            }
            catch
            {
                n.Remove();
                throw;
            }
            // the gestures declared on it before it had an object
            if (n.Behaviours.Count > 0) SpecGestures.Attach(WindowOf(ui) ?? n.Spec.Owner as KodeWindow, n);
            return n;
        }

        /// <summary>
        /// Builds a widget whose form in a page is made of other parts than its drawn one, each form with nodes of its own (a row's
        /// options: lines under the row, or a button that opens them in a popover): <paramref name="page"/> records the nodes a page
        /// draws, <paramref name="drawn"/> the ones the game draws. The widget itself doesn't know which it is.
        /// </summary>
        internal static T TwoForms<T>(IPart parent, System.Func<T> page, System.Func<T> drawn) => parent.Node.Spec.Headless ? page() : drawn();

        /// <summary>
        /// Records a node of <paramref name="kind"/> for <paramref name="go"/> in the part <paramref name="at"/>, wherever the object
        /// sits among the window's objects: a widget's panel drawn inside a list (which owns its content, where nothing is
        /// recorded) that is, for a page or an agent, a part beside the list.
        /// </summary>
        internal SpecNode RecordAt(IPart at, GameObject go, string kind)
        {
            SpecNode n = at.Node.Body.Add(kind);
            n.View = go;
            nodeOf[go] = n;
            return n;
        }

        /// <summary>
        /// Draws a node of <paramref name="kind"/> in <paramref name="parent"/> through its renderer (<see cref="SpecRenderers"/>): records
        /// the node with what it is given, has the kind's renderer build its uGUI, and makes that object the node's view. A kind with
        /// agent hooks (<see cref="AgentKinds.Register"/>) is on the bridge from then on. Returns the drawn part; draw its children
        /// into it afterwards. A KodeKit kind is built by its factory, whose node, as the factory recorded it, is the one returned.
        /// </summary>
        /// <param name="model">The node's model: a mod's own, or for a KodeKit kind what its factory takes (<see cref="SpecRenderers"/>).</param>
        /// <param name="text">Its text: a '#key' or a literal.</param>
        /// <param name="part">The style part its look is painted as.</param>
        /// <param name="value">Reads its value now, as shown (a read-out's).</param>
        public IPart Draw(IPart parent, string kind, object model = null, string text = null, string part = null, System.Func<string> value = null)
        {
            if (parent == null) throw new System.ArgumentNullException(nameof(parent), "no part (a popup's content has no window to record in)");
            // a headless window: the kind's recorder sets the node up with no object (none: the window falls back to a hidden uGUI one)
            if (InHeadless(parent)) return SpecRecorders.Draw(parent, kind, model, text, part, value);
            UIObject ui = UI(parent) ?? throw new System.ArgumentException("the part has no uGUI object to draw in", nameof(parent));
            SpecNode n = Record(ui, null, kind, model, part, text);
            if (value != null) n.ReadsValue(value);
            return RenderNode(parent, ui, n);
        }

        /// <summary>
        /// Draws a node a recorder made (<see cref="SpecRecorders"/>): nothing in a headless window, whose nodes are all there is; in a
        /// drawn one the kind's renderer builds its uGUI in the node's parent, and that object becomes the node's view. What a
        /// factory does with the node it recorded. Returns the drawn part. With <paramref name="own"/>, KodeKit's own renderer draws
        /// it even when a mod replaced the kind's (a live label: its caller fills the characters of the node it recorded).
        /// </summary>
        internal static IPart Render(SpecNode n, bool own = false)
        {
            if (n.Spec.Headless) return n;
            // drawn from the node its recorder made: the renderer builds on it (SpecRenderers.From)
            if (n.Args == null) n.Args = SpecArgs.None;
            SpecNode at = n.Parent;
            UIObject ui = UI(at) ?? throw new System.ArgumentException("the part has no uGUI object to draw in");
            KodeWindow w = WindowOf(ui) ?? n.Spec.Owner as KodeWindow ?? throw new System.InvalidOperationException("a part outside a window");
            if (n.Target != null) w.nodeOfKey[n.Target] = n;
            if (n.Model != null) w.nodeOfKey[n.Model] = n;
            IPart drawn;
            n.Rendering = true;
            try
            {
                drawn = w.RenderNode(at, ui, n, own);
            }
            finally
            {
                n.Rendering = false;
            }
            if (drawn == n && n.View is GameObject go)
            {
                // what its builder gave the object: a tooltip (a '#key' text's own)
                TooltipTrigger tip = go.GetComponent<TooltipTrigger>();
                if (tip != null && n.Tip == null) n.ReadsTip(tip.Text);
                SpecLooks.Rendered(go, n);
                // what a renderer wrote on its node while it built the object
                foreach (Look look in n.TakeRenderLooks()) SpecLooks.Touched(w, n, look);
                // the gestures its recorder declared, before it had an object
                SpecGestures.Attach(w, n);
            }
            else n.TakeRenderLooks();
            return drawn;
        }

        struct ShownChars
        {
            public SpecNode Node;
            public CharText Text;
        }

        // the read-outs drawn from a node that holds characters: their text objects follow the node's buffer
        readonly List<ShownChars> shownChars = new List<ShownChars>();

        /// <summary>For a read-out's renderer: <paramref name="text"/> is pushed to its object after each of the window's updates.</summary>
        internal void ShowChars(SpecNode node, CharText text) => shownChars.Add(new ShownChars { Node = node, Text = text });

        // the renderer's own updates, after the view's: the read-outs' characters to their texts
        void RenderSync()
        {
            for (int i = shownChars.Count - 1; i >= 0; i--)
            {
                ShownChars s = shownChars[i];
                if (s.Node.Removed)
                {
                    shownChars[i] = shownChars[shownChars.Count - 1];
                    shownChars.RemoveAt(shownChars.Count - 1);
                    continue;
                }
                // no whole fill (never filled: the text is its view's to set; a fill that threw halfway: the last text stays)
                if (s.Text.Chars.Ready) s.Text.Commit();
            }
        }

        // has the renderer of n's kind build its uGUI in ui, and makes that object n's view (or returns the node its factory recorded)
        IPart RenderNode(IPart parent, UIObject ui, SpecNode n, bool own = false)
        {
            string kind = n.Kind;
            // while a kind's renderer draws, a node of that kind drawn inside it (a replacement that calls the kind's IPart factory, or
            // Draw again) is KodeKit's own: a replacement can't reach itself again
            bool outer = !own && !drawing.Contains(kind);
            SpecRenderer render = (outer ? null : SpecRenderers.Default(kind)) ?? SpecRenderers.Of(kind);
            if (render == null)
            {
                n.Remove();
                throw new System.InvalidOperationException("no renderer for the kind \"" + kind + "\": register it with SpecRenderers.Register");
            }
            GameObject go;
            if (outer) drawing.Add(kind);
            try
            {
                go = render(this, parent, n);
            }
            catch
            {
                n.Remove();
                throw;
            }
            finally
            {
                if (outer) drawing.Remove(kind);
            }
            if (go == null)
            {
                n.Remove();
                throw new System.InvalidOperationException("the renderer of \"" + kind + "\" built nothing");
            }
            if (go == ui.gameObject || !go.transform.IsChildOf(ui.transform))
            {
                n.Remove();
                throw new System.ArgumentException("the renderer of \"" + kind + "\" returned " + go.name + ", which is not inside the part it draws in ("
                                                   + ui.name + "): build the widget in KodeWindow.UI(parent)", nameof(parent));
            }
            SpecNode made = NodeOf(go);
            bool replaced = outer && SpecRenderers.IsReplaced(kind);
            if (SpecRenderers.IsOwn(kind) && (!replaced || made != null && made.Kind == kind))
            {
                // a KodeKit kind, built by its factory (a replacement may draw KodeKit's own over it): the node the factory recorded
                // stands for the object, in the drawn node's place
                if (made != null && made != n)
                {
                    OneTarget(n, made);
                    n.MoveBehaviours(made);
                    n.Remove();
                    return made;
                }
            }
            else
            {
                // a replacement that built its own widget around KodeKit's (a slider in a row of its own): the drawn node takes what
                // KodeKit's node carries, its model and commit target among them, so a factory that hands out the model and the bridge
                // find it
                if (SpecRenderers.IsOwn(kind))
                {
                    SpecNode inner = OwnNodeIn(n, go.transform, kind);
                    if (inner != null) Adopt(n, inner, go);
                    // a replacement that drew KodeKit's own from the node itself, inside an object of its own: a container's object
                    // stays, inside the node, as the body its children are drawn into
                    else if (n.View is GameObject inside && inside != null && inside != go && inside.transform.IsChildOf(go.transform) && n.Body == n
                             && HoldsParts(kind))
                    {
                        SpecNode body = n.Add(kind);
                        body.View = inside;
                        nodeOf[inside] = body;
                        n.Body = body;
                    }
                }
                // a mod's widget built from factories' widgets: they are its parts, not nodes of the window
                ForgetParts(n, go.transform);
                // what was given the returned object before it stood for the node: its name for the bridge, its tooltip
                ButtonName name = go.GetComponent<ButtonName>();
                if (name != null) n.Name = name.Name;
                TooltipTrigger tip = go.GetComponent<TooltipTrigger>();
                if (tip != null) n.ReadsTip(tip.Text);
            }
            Rebind(n, go);
            // a body the renderer gave the node (node.Body = node.Add(...) with its View set): what is built in it is recorded in it
            if (n.Body != n && n.Body.View is GameObject content && content != null && content != go) nodeOf[content] = n.Body;
            return n;
        }

        // the kinds whose renderer is drawing now (main thread): what Draw and Render draw inside one of them is KodeKit's own
        static readonly HashSet<string> drawing = new HashSet<string>();

        // the one node of kind recorded after n whose object is go or inside it (null: none, or more than one)
        static SpecNode OwnNodeIn(SpecNode n, Transform go, string kind)
        {
            if (n.Parent == null) return null;
            IReadOnlyList<SpecNode> siblings = n.Parent.Children;
            int at = -1;
            for (int i = 0; i < siblings.Count; i++)
                if (siblings[i] == n)
                    at = i;
            if (at < 0) return null;
            SpecNode found = null;
            int count = 0;
            for (int i = at + 1; i < siblings.Count; i++)
                FindKind(siblings[i], go, kind, ref found, ref count);
            return count == 1 ? found : null;
        }

        static void FindKind(SpecNode node, Transform go, string kind, ref SpecNode found, ref int count)
        {
            if (node.Kind == kind && node.View is GameObject o && o != null && o.transform.IsChildOf(go))
            {
                found = node;
                count++;
                return;
            }
            foreach (SpecNode c in node.Children) FindKind(c, go, kind, ref found, ref count);
        }

        // n takes what KodeKit's node of its kind, built inside n's object, carries; a container's content (a section's body, a row's
        // cells) goes in n, so what is drawn into n's part goes where KodeKit's widget takes it
        void Adopt(SpecNode n, SpecNode inner, GameObject go)
        {
            OneTarget(n, inner);
            n.Model = inner.Model;
            n.Target = inner.Target;
            if (inner.Part != null) n.Part = inner.Part;
            if (n.Text == null) n.Text = inner.Text;
            if (inner.Template != null) n.Template = inner.Template;
            if (inner.Name != null) n.Name = inner.Name;
            if (inner.TextKey != null) n.TextKey = inner.TextKey;
            if (inner.Tip != null) n.ReadsTip(inner.Tip);
            if (inner.Chars != null || inner.Value != null) n.ReadsAs(inner);
            if (n.Target != null) nodeOfKey[n.Target] = n;
            if (n.Model != null) nodeOfKey[n.Model] = n;
            GameObject view = inner.View as GameObject;
            if (inner.Body != inner)
            {
                // a section or a group: its header row's parts and its body move to n, the body still where its children go
                SpecNode body = inner.Body;
                foreach (SpecNode c in new List<SpecNode>(inner.Children)) c.MoveInto(n);
                n.Body = body;
                if (view != null && view != go) nodeOf[view] = n;
            }
            else if (HoldsParts(inner.Kind) && view != null && view != go)
            {
                // a row, a panel … inside n's object: it stays, inside n, as the body n's children are drawn into
                inner.MoveInto(n);
                n.Body = inner;
            }
            else if (view != null && view != go)
            {
                // a widget: its object is n's (PartOf, a tooltip given it later)
                nodeOf[view] = n;
            }
        }

        // n's recorder made a commit target, and the factory its replacement called made the one of the widget on screen (kept's): the
        // first leaves the window's path, and the widget's takes the id the first was given (the label's, without the kind)
        void OneTarget(SpecNode n, SpecNode kept)
        {
            Headless.CommitTarget mine = n.Target;
            if (mine == null || kept.Target == null || mine == kept.Target) return;
            string id = mine.Id;
            nodeOfKey.Remove(mine);
            if (n.Model != null && n.Model != kept.Model) nodeOfKey.Remove(n.Model);
            Commits.Remove(mine);
            if (id != null) kept.Target.Id = id;
        }

        static bool HoldsParts(string kind) =>
            kind == SpecKinds.Row || kind == SpecKinds.Panel || kind == SpecKinds.Box || kind == SpecKinds.Column || kind == SpecKinds.Grid
            || kind == SpecKinds.Flow || kind == SpecKinds.Columns || kind == SpecKinds.Bar;

        // takes out the nodes recorded after n among its siblings whose object is go or inside it (recorded before go stood for n)
        static void ForgetParts(SpecNode n, Transform go)
        {
            if (n.Parent == null) return;
            IReadOnlyList<SpecNode> siblings = n.Parent.Children;
            int at = -1;
            for (int i = 0; i < siblings.Count; i++)
                if (siblings[i] == n)
                    at = i;
            if (at < 0) return;
            List<SpecNode> parts = null;
            for (int i = at + 1; i < siblings.Count; i++)
                if (siblings[i].View is GameObject o && o != null && o.transform.IsChildOf(go))
                    (parts ?? (parts = new List<SpecNode>())).Add(siblings[i]);
            if (parts != null)
                foreach (SpecNode p in parts)
                    p.Remove();
        }

        /// <summary>Records a node in the window <paramref name="parent"/> belongs to, for a factory that has no window at hand (null: none).</summary>
        public static SpecNode RecordIn(UIObject parent, GameObject go, string kind, object model = null, string part = null, string text = null)
        {
            KodeWindow w = WindowOf(parent);
            return w?.Record(parent, go, kind, model, part, text);
        }

        /// <summary>Sets the style part on the node recorded for <paramref name="go"/> (a factory that repaints what another recorded).</summary>
        internal static void PartIn(UIObject parent, GameObject go, string part)
        {
            SpecNode n = WindowOf(parent)?.NodeOf(go);
            if (n != null) n.Part = part;
        }

        /// <summary>Takes the node recorded for <paramref name="go"/> out of its window (a factory that records its own, wider one).</summary>
        internal static void UnrecordIn(UIObject parent, GameObject go) => WindowOf(parent)?.NodeOf(go)?.Remove();

        /// <summary>Makes <paramref name="go"/> the view of <paramref name="node"/> (a factory whose widget has an object that holds its cells).</summary>
        internal void Rebind(SpecNode node, GameObject go)
        {
            if (node == null) return;
            node.View = go;
            if (go != null) nodeOf[go] = node;
        }

        /// <summary>Takes out of <paramref name="node"/> what was recorded inside it (a widget made of other factories' widgets: they are its parts).</summary>
        internal static void ClearChildren(SpecNode node)
        {
            if (node == null) return;
            foreach (SpecNode c in new List<SpecNode>(node.Children)) c.Remove();
        }

        /// <summary>
        /// The window <paramref name="t"/> is in, found with GetComponent up its parents, which also finds an inactive window's behaviour
        /// and one in a hidden part (null: none).
        /// </summary>
        internal static KodeWindow WindowAbove(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                WindowBehaviour wb = t.GetComponent<WindowBehaviour>();
                if (wb != null) return wb.Window;
            }
            return null;
        }

        /// <summary>The node recorded for <paramref name="go"/> in the window it is in (null: none).</summary>
        internal static SpecNode NodeIn(GameObject go) => go != null ? WindowAbove(go.transform)?.NodeOf(go) : null;

        /// <summary>A tooltip given <paramref name="go"/>: its node's too, when it has one (<see cref="SpecNode.Tip"/>).</summary>
        internal static void TipIn(GameObject go, System.Func<string> text)
        {
            SpecNode n = NodeIn(go);
            n?.ReadsTip(text);
        }

        /// <summary>
        /// A read-out's characters pushed into <paramref name="text"/> (a <see cref="CharText"/>): its node reads its value from them, as
        /// shown, with no TMP text read (the node of the read-out's cell, or of the text itself).
        /// </summary>
        internal static void CharsIn(TMPro.TMP_Text text, CharBuffer chars)
        {
            if (text == null || chars == null) return;
            Transform t = text.transform;
            SpecNode n = NodeIn(t.gameObject) ?? (t.parent != null && t.parent.name == LiveCellName ? NodeIn(t.parent.gameObject) : null);
            // any text a char buffer fills (a read-out's cell, a paragraph's wrapped text): SetCharArray leaves TMP's .text as it was
            if (n != null && (n.Kind == SpecKinds.Readout || n.Kind == SpecKinds.Paragraph || n.Kind == SpecKinds.Label || n.Kind == SpecKinds.Header))
                n.ReadsChars(chars);
        }

        /// <summary>A text set from a '#key' after its button was built: its node's <see cref="SpecNode.TextKey"/>.</summary>
        void KeyIn(TMPro.TMP_Text text, string key)
        {
            SpecNode n = NodeAt(text.transform);
            if (n.Kind == SpecKinds.Button && n.View is GameObject g && g != null && text.transform.IsChildOf(g.transform)) n.TextKey = key;
        }

        /// <summary>The window <paramref name="part"/> is built in (null: none, or a part not in a window yet).</summary>
        public static KodeWindow WindowOf(UIObject part) => part == null ? null : WindowOf(part.transform);

        /// <summary>
        /// The window a transform is in (null: none, as a popup on the overlay canvas), found under an inactive root or in a hidden part
        /// too (<see cref="WindowAbove"/>).
        /// </summary>
        public static KodeWindow WindowOf(Transform part) => WindowAbove(part);

        // a visibility condition on a GameObject: its node's, when it has one (else the condition stays the view's alone)
        /// <summary>A canvas, a virtual list and a table draw their own content from their model: what is built inside one is no node of the window.</summary>
        public static bool OwnsContent(SpecNode n) => n != null && (n.Kind == SpecKinds.Canvas || n.Kind == SpecKinds.List || n.Kind == SpecKinds.Table);

        void RecordVisible(GameObject go, System.Func<bool> visible)
        {
            // a live label's node stands on its cell, which holds the label's place in its row
            SpecNode n = NodeOf(go) ?? (go.transform.parent != null && go.transform.parent.name == LiveCellName ? NodeOf(go.transform.parent.gameObject) : null);
            if (n != null) n.AddVisible(visible);
            else if (OwnsContent(NodeAt(go.transform)))
            {
                // a part of what a canvas or a list draws itself (a graph's series): its owner's model describes it
            }
            else
            {
                UnrecordedVisible++;
                if (unrecordedVisible.Count < 20)
                    unrecordedVisible.Add((go.transform.parent != null ? go.transform.parent.name + "/" : "") + go.name);
            }
        }

        readonly List<string> unrecordedVisible = new List<string>();

        /// <summary>The first objects (parent/name) whose visibility condition is on no node.</summary>
        public IReadOnlyList<string> UnrecordedVisibleObjects => unrecordedVisible;

        /// <summary>Takes out of the description the nodes whose GameObject was destroyed (a row list rebuilt by its view).</summary>
        public void PruneSpec() => ForgetNodes(null);

        /// <summary>How many visibility conditions were set on a GameObject no node stands for (a spike's coverage count).</summary>
        public int UnrecordedVisible { get; private set; }

        // the node last recorded with a commit target or a model, so a factory that names or rebinds a widget after building it finds
        // its node without a walk of the tree; checked against the node, which a later edit may have changed
        readonly Dictionary<object, SpecNode> nodeOfKey = new Dictionary<object, SpecNode>();

        /// <summary>The node that carries <paramref name="target"/>, or null.</summary>
        public SpecNode NodeOfTarget(Headless.CommitTarget target) =>
            target == null ? null
            : nodeOfKey.TryGetValue(target, out SpecNode n) && n.Target == target && !n.Removed ? n : Spec.FindTarget(target);

        /// <summary>The node that draws <paramref name="model"/>, or null.</summary>
        public SpecNode NodeOfModel(object model) =>
            model == null ? null : nodeOfKey.TryGetValue(model, out SpecNode n) && n.Model == model && !n.Removed ? n : Spec.Find(model);

        // the nodes under a transform being rebuilt leave the description with their targets, and so do the nodes whose
        // GameObject was destroyed (null root: only those)
        internal void ForgetNodes(Transform root)
        {
            List<GameObject> gone = null;
            foreach (KeyValuePair<GameObject, SpecNode> e in nodeOf)
            {
                bool destroyed = e.Key == null;
                if (!destroyed && (root == null || !e.Key.transform.IsChildOf(root) || e.Key == root.gameObject)) continue;
                e.Value.Remove();
                (gone ?? (gone = new List<GameObject>())).Add(e.Key);
            }
            if (gone != null)
                foreach (GameObject g in gone)
                    nodeOf.Remove(g);
            // their targets and models (and those of the nodes under them, or of nodes taken out by Remove alone) let go of them too
            List<object> keys = null;
            foreach (KeyValuePair<object, SpecNode> e in nodeOfKey)
                if (e.Value.Removed)
                    (keys ?? (keys = new List<object>())).Add(e.Key);
            if (keys != null)
                foreach (object k in keys)
                    nodeOfKey.Remove(k);
        }
    }
}
