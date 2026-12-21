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
                spec = new WindowSpec(Root != null ? Root.name : "");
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
            if (go != null) nodeOf[go] = n;
            // a canvas draws its own content (a graph's axis labels), and a virtual list its pooled rows: what is built inside one
            // is its part, described by its model, not a node of the window; a control inside one still stands on its node
            if (at.Kind == SpecKinds.Canvas || at.Kind == SpecKinds.List) n.Remove();
            return n;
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

        /// <summary>The window <paramref name="part"/> is built in (null: none, or a part not in a window yet).</summary>
        public static KodeWindow WindowOf(UIObject part)
        {
            if (part == null) return null;
            WindowBehaviour b = part.GetComponentInParent<WindowBehaviour>();
            return b != null ? b.Window : null;
        }

        // a visibility condition on a GameObject: its node's, when it has one (else the condition stays the view's alone)
        void RecordVisible(GameObject go, System.Func<bool> visible)
        {
            SpecNode n = NodeOf(go);
            if (n != null) n.AddVisible(visible);
            else if (NodeAt(go.transform) is SpecNode owner && (owner.Kind == SpecKinds.Canvas || owner.Kind == SpecKinds.List))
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

        // the nodes under a transform being rebuilt leave the description with their targets, and so do the nodes whose
        // GameObject was destroyed (null root: only those)
        void ForgetNodes(Transform root)
        {
            if (nodeOf.Count == 0) return;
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
        }
    }
}
