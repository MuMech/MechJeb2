// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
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
    /// registered for it, and so do KodeKit's factories that return a part, once a mod has replaced that kind's function
    /// (<see cref="Replace"/>): until then a factory builds its widget itself, as KodeKit's function would. KodeKit registers its own
    /// kinds here (<see cref="SpecKinds.Drawn"/>; each calls the factory that builds that widget, so what it makes is the factory's,
    /// object for object); a mod registers its own kind with <see cref="Register"/>, beside its agent hooks
    /// (<see cref="AgentKinds.Register"/>). Main thread. What each of KodeKit's kinds is drawn from (the node's model: a
    /// <see cref="SpecArgs"/>, or what <see cref="ArgsOf"/> reads as one) and its text:
    /// <list type="bullet">
    /// <item><c>label</c> (Flexible), <c>header</c> (Always), <c>paragraph</c>: the node's text (a '#key' or a literal).</item>
    /// <item><c>readout</c>: its value (<c>value:</c>, read each sync), sized from its text when given (the widest text it shows); Flexible.</item>
    /// <item><c>rule</c>, <c>row</c>, <c>panel</c>, <c>box</c>, <c>column</c> (a list's backdrop): nothing.</item>
    /// <item><c>grid</c>: Columns, Spacing. <c>flow</c>: Spacing. <c>space</c>: Width (null: flexible).</item>
    /// <item><c>section</c>, <c>group</c>: the title as text; Open, Key (a section's; null: the title).</item>
    /// <item><c>button</c>: its text; Click; Flexible, Role, Icon (no text), Repeat; the node's part <c>ListRow</c> or <c>HeaderButton</c>
    /// for those rows.</item>
    /// <item><c>badge</c>: its text, FixedTone. <c>status</c>: Tone. <c>pips</c>: Pips.</item>
    /// <item><c>Switch</c>: Bool, its text as label; Row (with its label in a row), Green or Tone. <c>CheckBox</c>: Bool, its text;
    /// Green or Tone, Name, Select.</item>
    /// <item><c>Field</c>: Text, its text as label; 60 wide (<c>EditFields.Field</c> for anything else; that factory returns the input
    /// field, so a Field is drawn through here by <see cref="KodeWindow.Draw"/> only).</item>
    /// <item><c>Switch3</c>, <c>Segmented</c>, <c>SelectionGrid</c>: Items, Int, the text as label; Style, Attention (Segmented);
    /// Padding, Columns (SelectionGrid). <c>ArrowSelector</c>: Int, Count or CountOf, Shown, Name. <c>Chip</c>: its text, Bool, Dot.
    /// <c>ToggleGroup</c>: Items, Multiple, Deselectable, GroupStyle, Columns, Loop, the text as label.</item>
    /// <item><c>Slider</c>: Float, Min, Max, Scale, the text as label. <c>Stepper</c>: Text, Add, Step, Width, Valid, Repeat, the text
    /// as label.</item>
    /// </list>
    /// </summary>
    public static class SpecRenderers
    {
        static readonly SpecRegistry<SpecRenderer> registry = new SpecRegistry<SpecRenderer>();

        static SpecRenderers()
        {
            Own(SpecKinds.Label, (w, p, n) => KodeWindow.Label(KodeWindow.UI(p), n.Text, ArgsOf(n).Flexible).gameObject);
            Own(SpecKinds.Header, (w, p, n) => KodeWindow.Header(KodeWindow.UI(p), n.Text, ArgsOf(n).Always).gameObject);
            Own(SpecKinds.Paragraph, (w, p, n) => KodeWindow.Paragraph(KodeWindow.UI(p), n.Text).gameObject);
            Own(SpecKinds.Readout, (w, p, n) =>
            {
                if (n.Value == null) throw new ArgumentException("a readout is drawn from its value (Draw's value:)");
                bool flexible = ArgsOf(n).Flexible;
                return KodeWindow.CellOf(n.Text != null
                    ? w.BoundLabel(KodeWindow.UI(p), n.Text, n.Value, flexible)
                    : w.BoundLabel(KodeWindow.UI(p), n.Value, flexible));
            });
            Own(SpecKinds.Rule, (w, p, n) => KodeWindow.Rule(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Row, (w, p, n) => KodeWindow.Row(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Panel, (w, p, n) => KodeWindow.Panel(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Box, (w, p, n) => KodeWindow.Box(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Button, (w, p, n) => Button(p, n));
            Own("Switch", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<bool> b = Need(a.Bool, n, "Bool");
                UIObject ui = KodeWindow.UI(p);
                if (!a.Row) return w.Switch(ui, b.Get, b.Set, n.Text).gameObject;
                return Made(a.Tone != null ? w.Toggle(ui, n.Text, b.Get, b.Set, a.Tone) : w.Toggle(ui, n.Text, b.Get, b.Set, a.Green));
            });
            Own("CheckBox", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<bool> b = Need(a.Bool, n, "Bool");
                UIObject ui = KodeWindow.UI(p);
                if (a.Select) return Made(w.SelectBox(ui, b.Get, b.Set, a.Name, n.Text));
                return Made(a.Tone != null ? w.CheckBox(ui, n.Text, b.Get, b.Set, a.Tone) : w.CheckBox(ui, n.Text, b.Get, b.Set, a.Green, a.Name));
            });
            Own("Field", (w, p, n) =>
            {
                ValueBinding<string> b = Need(ArgsOf(n).Text, n, "Text");
                return EditFields.Field(w, KodeWindow.UI(p), b.Get, b.Set, 60, label: n.Text).gameObject;
            });

            // containers
            Own(SpecKinds.Column, (w, p, n) => KodeWindow.ListBox(KodeWindow.UI(p)).gameObject);
            Own(SpecKinds.Grid, (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                return KodeWindow.UniformGrid(KodeWindow.UI(p), a.Columns, a.Spacing).gameObject;
            });
            Own(SpecKinds.Flow, (w, p, n) => KodeWindow.FlowWrap(KodeWindow.UI(p), ArgsOf(n).Spacing).gameObject);
            Own(SpecKinds.Space, (w, p, n) =>
            {
                float? width = ArgsOf(n).Width;
                if (width.HasValue) KodeWindow.Space(KodeWindow.UI(p), width.Value);
                else KodeWindow.FlexibleSpace(KodeWindow.UI(p));
                return Last(p);
            });
            Own(SpecKinds.Section, (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                return Made(w.Section(KodeWindow.UI(p), n.Text, a.Open, a.Key));
            });
            Own(SpecKinds.Group, (w, p, n) => Made(w.Group(KodeWindow.UI(p), n.Text, ArgsOf(n).Open)));

            // display
            Own(SpecKinds.Badge, (w, p, n) => w.Badge(KodeWindow.UI(p), n.Text, ArgsOf(n).FixedTone).gameObject);
            Own(SpecKinds.Status, (w, p, n) => Made(w.StatusBar(KodeWindow.UI(p), Need(ArgsOf(n).Tone, n, "Tone"))));
            Own(SpecKinds.Pips, (w, p, n) => w.Pips(KodeWindow.UI(p), Need(ArgsOf(n).Pips, n, "Pips")).gameObject);

            // choices and values
            Own("Switch3", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                return Made(w.Switch3(KodeWindow.UI(p), Need(a.Items, n, "Items"), b.Get, b.Set, n.Text));
            });
            Own("Segmented", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                string[] items = Need(a.Items, n, "Items");
                UIObject ui = KodeWindow.UI(p);
                return Made(a.Attention != null
                    ? w.Segmented(ui, items, b.Get, b.Set, a.Style, a.Attention, n.Text)
                    : w.Segmented(ui, items, b.Get, b.Set, a.Style, n.Text));
            });
            Own("SelectionGrid", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                string[] items = Need(a.Items, n, "Items");
                UIObject ui = KodeWindow.UI(p);
                if (a.Columns > 0) return Made(w.SelectionGrid(ui, items, b.Get, b.Set, a.Columns, out _, a.Padding, n.Text));
                w.SelectionGrid(ui, items, b.Get, b.Set, a.Padding, n.Text);
                return Last(p);
            });
            Own("ArrowSelector", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<int> b = Need(a.Int, n, "Int");
                UIObject ui = KodeWindow.UI(p);
                Func<string> shown = Need(a.Shown, n, "Shown");
                if (a.CountOf != null) w.ArrowSelector(ui, b.Get, b.Set, a.CountOf, shown, a.Name);
                else w.ArrowSelector(ui, b.Get, b.Set, a.Count, shown, a.Name);
                return Last(p);
            });
            Own("Chip", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<bool> b = Need(a.Bool, n, "Bool");
                return w.Chip(KodeWindow.UI(p), n.Text, b.Get, b.Set, a.Dot).gameObject;
            });
            Own("ToggleGroup", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                return Made(w.ToggleGroup(KodeWindow.UI(p), Need(a.Items, n, "Items"), out _, a.Multiple, a.Deselectable, a.GroupStyle, a.Columns, a.Loop, n.Text));
            });
            Own("Slider", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<float> b = Need(a.Float, n, "Float");
                return w.Slider(KodeWindow.UI(p), b.Get, b.Set, a.Min, a.Max, n.Text, a.Scale, out _).gameObject;
            });
            Own("Stepper", (w, p, n) =>
            {
                SpecArgs a = ArgsOf(n);
                ValueBinding<string> b = Need(a.Text, n, "Text");
                return Made(w.Stepper(KodeWindow.UI(p), b.Get, b.Set, Need(a.Add, n, "Add"), Need(a.Step, n, "Step"), a.Width ?? 60, a.Valid, a.Repeat,
                    n.Text, out _));
            });
        }

        static GameObject Button(IPart p, SpecNode n)
        {
            SpecArgs a = ArgsOf(n);
            Action click = Need(a.Click, n, "Click");
            UIObject ui = KodeWindow.UI(p);
            if (n.Part == StyleParts.ListRow) return KodeWindow.ListRow(ui, n.Text, click).gameObject;
            if (n.Part == StyleParts.HeaderButton) return KodeWindow.HeaderButton(ui, n.Text, click).gameObject;
            if (a.Icon != null) return KodeWindow.IconButton(ui, a.Icon, click).gameObject;
            if (a.Repeat) return KodeWindow.RepeatButton(ui, n.Text, click).gameObject;
            return (a.Role.HasValue ? KodeWindow.Button(ui, n.Text, click, a.Role.Value, a.Flexible) : KodeWindow.Button(ui, n.Text, click, a.Flexible))
                .gameObject;
        }

        static void Own(string kind, SpecRenderer render) => registry.Own(kind, render);

        // the object a factory's node stands on (a switch row's, a section's header): the factory returned a part inside it
        static GameObject Made(Component c) => KodeWindow.ObjectOf(KodeWindow.PartOf(c));

        // the object of the node a factory that returns nothing recorded last in p (a space, an arrow selector)
        static GameObject Last(IPart p)
        {
            IReadOnlyList<SpecNode> c = p.Node.Body.Children;
            return c.Count > 0 ? c[c.Count - 1].View as GameObject : null;
        }

        static T Need<T>(T value, SpecNode n, string field) where T : class =>
            value ?? throw new ArgumentException("a " + n.Kind + " is drawn from a SpecArgs with its " + field + " as its model, not "
                                                 + (n.Model == null ? "none" : n.Model.GetType().Name));

        /// <summary>
        /// What a node of one of KodeKit's kinds is drawn from: its model as a <see cref="SpecArgs"/>, or read as one (a
        /// <see cref="ValueBinding{T}"/> of bool, int, float or string as its value, an <see cref="Action"/> as a click, a
        /// <see cref="PipsModel"/> as the pips'; no model: the defaults).
        /// </summary>
        public static SpecArgs ArgsOf(SpecNode node)
        {
            switch (node?.Model)
            {
                case SpecArgs a: return a;
                case null: return new SpecArgs();
                case ValueBinding<bool> b: return new SpecArgs { Bool = b };
                case ValueBinding<int> i: return new SpecArgs { Int = i };
                case ValueBinding<float> f: return new SpecArgs { Float = f };
                case ValueBinding<string> s: return new SpecArgs { Text = s };
                case Action click: return new SpecArgs { Click = click };
                case PipsModel pips: return new SpecArgs { Pips = pips };
                default:
                    throw new ArgumentException("a " + node.Kind + " is drawn from a SpecArgs (or a ValueBinding, an Action) as its model, not "
                                                + node.Model.GetType().Name);
            }
        }

        /// <summary>
        /// Registers how the uGUI renderer draws a node of <paramref name="kind"/>, and what its nodes must carry
        /// (<see cref="SpecKinds.Register"/>). KodeKit's own kinds can't be taken (<see cref="Replace"/> replaces one's renderer);
        /// registering a kind again replaces its renderer.
        /// </summary>
        public static void Register(string kind, SpecNeeds needs, SpecRenderer render) => registry.Register(kind, needs, render);

        /// <summary>Takes a mod's <paramref name="kind"/> off the renderer (what it drew stays; KodeKit's own kinds stay).</summary>
        public static void Unregister(string kind) => registry.Unregister(kind);

        /// <summary>
        /// Replaces the renderer of one of KodeKit's kinds (<see cref="SpecKinds.Drawn"/>): from now on <see cref="KodeWindow.Draw"/> and the
        /// kind's factories that return a part draw its nodes with <paramref name="render"/>, from a node that carries what the factory
        /// was given (<see cref="SpecArgs"/>), until <see cref="Restore"/>. Windows built before keep what they drew. The replacement may
        /// draw KodeKit's own over it (<see cref="Default"/>); one that makes the widget's model sets it on the node (<see cref="SpecArgs"/>).
        /// </summary>
        public static void Replace(string kind, SpecRenderer render) => registry.Replace(kind, render);

        /// <summary>Puts KodeKit's own renderer of <paramref name="kind"/> back (nothing happens when it was not replaced).</summary>
        public static void Restore(string kind) => registry.Restore(kind);

        /// <summary>Whether a mod replaced the renderer of KodeKit's <paramref name="kind"/>.</summary>
        public static bool IsReplaced(string kind) => registry.IsReplaced(kind);

        /// <summary>Whether a node of <paramref name="kind"/> can be drawn (<see cref="KodeWindow.Draw"/>).</summary>
        public static bool Has(string kind) => registry.Has(kind);

        /// <summary>Whether <paramref name="kind"/> is one of KodeKit's own (a named kind, or one KodeKit draws), which no mod can register.</summary>
        public static bool IsOwn(string kind) => registry.IsOwn(kind);

        /// <summary>The kinds that can be drawn.</summary>
        public static IEnumerable<string> Kinds => registry.Kinds;

        /// <summary>The kinds KodeKit draws (<see cref="SpecKinds.Drawn"/>).</summary>
        public static IEnumerable<string> OwnKinds => registry.OwnKinds;

        /// <summary>KodeKit's own renderer of <paramref name="kind"/>, replaced or not (null: none).</summary>
        public static SpecRenderer Default(string kind) => registry.Default(kind);

        internal static SpecRenderer Of(string kind) => registry.Of(kind);

        // a factory's check, at build only: whether its kind is drawn by a mod's renderer (no dictionary read until a kind is replaced)
        internal static bool Replaced(string kind) => registry.IsReplaced(kind);
    }
}
