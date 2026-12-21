// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using UnityEngine;

namespace KodeKit
{
    /// <summary>
    /// Builds the uGUI of <paramref name="node"/> in <paramref name="parent"/> (<see cref="KodeWindow.UI(IPart)"/> is the object its
    /// children go in) and returns the GameObject that stands for it. <paramref name="node"/> is already recorded there, with the kind,
    /// model, text, style part and value <see cref="KodeWindow.Draw"/> was given; the renderer reads them. A renderer that builds through
    /// a factory returns the factory's object, and the node the factory recorded takes the drawn node's place.
    /// </summary>
    public delegate GameObject SpecRenderer(KodeWindow window, IPart parent, SpecNode node);

    /// <summary>
    /// The uGUI renderer, one function per node kind: <see cref="KodeWindow.Draw"/> draws a node of a kind through the function
    /// registered for it. KodeKit registers its own kinds here (each calls the factory that builds that widget, so what it makes is the
    /// factory's, object for object); a mod registers its own kind with <see cref="Register"/>, beside its agent hooks
    /// (<see cref="AgentKinds.Register"/>). Main thread.
    /// <list type="bullet">
    /// <item><c>label</c>, <c>header</c>, <c>paragraph</c>: the node's text (a '#key' or a literal).</item>
    /// <item><c>readout</c>: its value (<c>value:</c>, read each sync), sized from its text when given (the widest text it shows).</item>
    /// <item><c>rule</c>, <c>row</c>, <c>panel</c>, <c>box</c>: nothing.</item>
    /// <item><c>button</c>: its text, and its click as its model (an <see cref="Action"/>).</item>
    /// <item><c>Switch</c>, <c>CheckBox</c>: a <see cref="ValueBinding{T}"/> of bool as its model, its text as label.</item>
    /// <item><c>Field</c>: a <see cref="ValueBinding{T}"/> of string as its model, its text as label; 60 wide
    /// (<c>EditFields.Field</c> for anything else).</item>
    /// </list>
    /// </summary>
    public static class SpecRenderers
    {
        static readonly Dictionary<string, SpecRenderer> renderers = new Dictionary<string, SpecRenderer>();
        static readonly HashSet<string> own = new HashSet<string>();

        static SpecRenderers()
        {
            Own(SpecKinds.Label, (w, p, n) => KodeWindow.Label(KodeWindow.UI(p), n.Text).gameObject);
            Own(SpecKinds.Header, (w, p, n) => KodeWindow.Header(KodeWindow.UI(p), n.Text).gameObject);
            Own(SpecKinds.Paragraph, (w, p, n) => KodeWindow.Paragraph(KodeWindow.UI(p), n.Text).gameObject);
            Own(SpecKinds.Readout, (w, p, n) =>
            {
                if (n.Value == null) throw new ArgumentException("a readout is drawn from its value (Draw's value:)");
                return KodeWindow.CellOf(n.Text != null ? w.BoundLabel(KodeWindow.UI(p), n.Text, n.Value) : w.BoundLabel(KodeWindow.UI(p), n.Value));
            });
            Own(SpecKinds.Rule, (w, p, n) => KodeWindow.Rule(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Row, (w, p, n) => KodeWindow.Row(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Panel, (w, p, n) => KodeWindow.Panel(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Box, (w, p, n) => KodeWindow.Box(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Button, (w, p, n) => KodeWindow.Button(KodeWindow.UI(p), n.Text, Input<Action>(n)).gameObject);
            Own("Switch", (w, p, n) =>
            {
                ValueBinding<bool> b = Input<ValueBinding<bool>>(n);
                return w.Switch(KodeWindow.UI(p), b.Get, b.Set, n.Text).gameObject;
            });
            Own("CheckBox", (w, p, n) =>
            {
                ValueBinding<bool> b = Input<ValueBinding<bool>>(n);
                return KodeWindow.RowOf(w.CheckBox(KodeWindow.UI(p), n.Text, b.Get, b.Set));
            });
            Own("Field", (w, p, n) =>
            {
                ValueBinding<string> b = Input<ValueBinding<string>>(n);
                return EditFields.Field(w, KodeWindow.UI(p), b.Get, b.Set, 60, label: n.Text).gameObject;
            });
        }

        static void Own(string kind, SpecRenderer render)
        {
            own.Add(kind);
            renderers[kind] = render;
        }

        // what a built-in kind is drawn from, carried as the node's model
        static T Input<T>(SpecNode n) where T : class =>
            n.Model as T ?? throw new ArgumentException("a " + n.Kind + " is drawn from a " + typeof(T).Name + " as its model, not "
                                                        + (n.Model == null ? "none" : n.Model.GetType().Name));

        /// <summary>
        /// Registers how the uGUI renderer draws a node of <paramref name="kind"/>, and what its nodes must carry
        /// (<see cref="SpecKinds.Register"/>). KodeKit's own kinds can't be taken; registering a kind again replaces its renderer.
        /// </summary>
        public static void Register(string kind, SpecNeeds needs, SpecRenderer render)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("a kind needs a name", nameof(kind));
            if (IsOwn(kind)) throw new ArgumentException("\"" + kind + "\" is one of KodeKit's own kinds", nameof(kind));
            if (render == null) throw new ArgumentNullException(nameof(render));
            SpecKinds.Register(kind, needs);
            renderers[kind] = render;
        }

        /// <summary>Takes a mod's <paramref name="kind"/> off the renderer (what it drew stays; KodeKit's own kinds stay).</summary>
        public static void Unregister(string kind)
        {
            if (kind != null && !own.Contains(kind)) renderers.Remove(kind);
        }

        /// <summary>Whether a node of <paramref name="kind"/> can be drawn (<see cref="KodeWindow.Draw"/>).</summary>
        public static bool Has(string kind) => kind != null && renderers.ContainsKey(kind);

        /// <summary>Whether <paramref name="kind"/> is one of KodeKit's own (a named kind, or one KodeKit draws), which no mod can take.</summary>
        public static bool IsOwn(string kind) => SpecKinds.IsBuiltIn(kind) || kind != null && own.Contains(kind);

        /// <summary>The kinds that can be drawn.</summary>
        public static IEnumerable<string> Kinds => renderers.Keys;

        internal static SpecRenderer Of(string kind) => kind != null && renderers.TryGetValue(kind, out SpecRenderer r) ? r : null;
    }
}
