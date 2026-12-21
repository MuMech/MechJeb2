#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

// No Unity here (see ChoiceModel.cs): KodeKit's StyledPart and a Selectable's adapter implement the two interfaces below.
namespace KodeKit.Headless
{
    /// <summary>A painted part a binder sets the style flags of (KodeKit's <c>StyledPart</c>).</summary>
    public interface IPartPaint
    {
        /// <summary>Sets the widget flags of <paramref name="mask"/> to those of <paramref name="set"/>, leaving the others.</summary>
        void SetWidgetFlags(StyleFlags set, StyleFlags mask);
    }

    /// <summary>
    /// A painted part that keeps which part of which model it shows (KodeKit's <c>StyledPart</c>): the binder tells it at the bind, and
    /// a pooled row each time it paints it, so a test or an agent finds a part by its name (<see cref="PartSlot.PartName"/>) on screen,
    /// with no GameObject name. A part two binders paint keeps the last one's.
    /// </summary>
    public interface IBoundPart
    {
        /// <summary>The part shows <paramref name="item"/> of <paramref name="slot"/> of <paramref name="model"/> now. Allocates nothing.</summary>
        void BoundTo(IPartProps model, int slot, int item);
    }

    /// <summary>A control a binder turns on and off (a uGUI Selectable's <c>interactable</c>).</summary>
    public interface IPartEnable
    {
        bool Interactable { get; set; }
    }

    /// <summary>
    /// Paints a model's part props (<see cref="IPartProps"/>) onto the widget that draws it: each bound part's flags onto its painted
    /// part (<see cref="IPartPaint"/>: the skin's rules have the looks), and Disabled onto its control (<see cref="IPartEnable"/>). One
    /// per bound model, kept by the view that made it.
    /// <list type="bullet">
    /// <item>It repaints on the model's <see cref="IPartProps.PartsChanged"/> and when a part is bound, never every frame; a view whose
    /// pooled rows now show other items calls <see cref="Repaint"/>.</item>
    /// <item>It sets only the style flags of its mask (<see cref="StyleStates.FromModel"/> unless the view gives another): the
    /// pointer's, the selection's and a widget's own flags stay theirs.</item>
    /// <item>It writes a control's <see cref="IPartEnable.Interactable"/> only when the model's Disabled flag changes (and at the bind
    /// when disabled), so a control something else also turns off keeps that; a part whose disabled look comes from a CanvasGroup on
    /// a parent is bound without its control.</item>
    /// <item>A repaint allocates nothing: flags are ints, rows are reached through a delegate made once.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: paints a widget model's part props onto its view")]
    public sealed class PartBinder
    {
        sealed class Bound
        {
            public int Slot, Item;
            public IPartPaint Part;
            public IPartEnable Control;
            public bool Disabled;
        }

        sealed class Rows
        {
            public int Slot;
            public Func<int, IPartPaint> RowAt;
        }

        readonly List<Bound> parts = new List<Bound>();
        readonly List<Rows> rows = new List<Rows>();
        readonly StyleFlags mask, expandedAs;
        readonly Func<PartFlags, StyleFlags> look;

        /// <param name="model">The model whose part props are painted.</param>
        /// <param name="mask">The style flags the binder sets.</param>
        /// <param name="expandedAs">
        /// The style flag a part's <see cref="PartFlags.Expanded"/> is painted as (None: Expanded has no style, as for every other
        /// binder). A menu bar's open trigger, an open submenu's entry, a split button's open arrow and a popover's open trigger pass
        /// <see cref="StyleFlags.Highlighted"/> (the active one): the skin's rules for that flag give the open look. It is part of the
        /// mask.
        /// </param>
        /// <param name="look">How a part's flags become style flags (null: <see cref="StyleStates.From"/>); a check box's, <see cref="StyleStates.FromCheck"/>, gives Mixed a look.</param>
        public PartBinder(IPartProps model, StyleFlags mask = StyleStates.FromModel, StyleFlags expandedAs = StyleFlags.None, Func<PartFlags, StyleFlags> look = null)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            this.expandedAs = expandedAs;
            this.mask = mask | expandedAs;
            this.look = look ?? StyleStates.From;
            model.PartsChanged += Repaint;
#if DEBUG
            Track(model);
#endif
        }

#if DEBUG
        // the models some binder paints, for the debug check only, held by weak references (not a ConditionalWeakTable: on Mono's
        // Boehm collector, KSP's, its keys may never be let go), in buckets by identity hash; dead ones are dropped as buckets are
        // read and, once the count doubles, all at once
        static readonly Dictionary<int, List<WeakReference>> painting = new Dictionary<int, List<WeakReference>>();
        static int tracked, pruneAt = 1024;

        static void Track(IPartProps model)
        {
            int h = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(model);
            if (!painting.TryGetValue(h, out List<WeakReference> bucket)) painting[h] = bucket = new List<WeakReference>(1);
            if (Find(bucket, model)) return;
            bucket.Add(new WeakReference(model));
            if (++tracked < pruneAt) return;
            tracked = 0;
            var empty = new List<int>();
            foreach (KeyValuePair<int, List<WeakReference>> e in painting)
            {
                e.Value.RemoveAll(w => !w.IsAlive);
                tracked += e.Value.Count;
                if (e.Value.Count == 0) empty.Add(e.Key);
            }
            foreach (int k in empty) painting.Remove(k);
            pruneAt = Math.Max(1024, tracked * 2);
        }

        // whether the bucket holds model, its dead references dropped
        static bool Find(List<WeakReference> bucket, IPartProps model)
        {
            bool found = false;
            for (int i = bucket.Count - 1; i >= 0; i--)
            {
                object o = bucket[i].Target;
                if (o == null) bucket.RemoveAt(i);
                else if (ReferenceEquals(o, model)) found = true;
            }
            return found;
        }

        /// <summary>How many of the models the debug check remembers are still alive (a test's leak check).</summary>
        public static int TrackedAlive
        {
            get
            {
                int n = 0;
                foreach (List<WeakReference> b in painting.Values)
                    foreach (WeakReference w in b)
                        if (w.IsAlive) n++;
                return n;
            }
        }
#endif

        /// <summary>
        /// Whether a binder was made for <paramref name="model"/> (a view's check that every model it made is painted). Tracked in a
        /// debug build only: a release build answers true for any model.
        /// </summary>
        public static bool Paints(IPartProps model)
        {
#if DEBUG
            return model != null && painting.TryGetValue(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(model), out List<WeakReference> b)
                && Find(b, model);
#else
            return model != null;
#endif
        }

        // a part's flags as style flags: the model's, and Expanded as the flag the view asked for
        StyleFlags Style(PartFlags f)
        {
            StyleFlags s = look(f);
            if (expandedAs != StyleFlags.None && (f & PartFlags.Expanded) != 0) s |= expandedAs;
            return s;
        }

        public IPartProps Model { get; }

        /// <summary>How many repaints ran (for tests).</summary>
        public int Repaints { get; private set; }

        /// <summary>
        /// Paints <paramref name="part"/> (and <paramref name="control"/>'s interactable) from the flags of the part
        /// (<paramref name="slot"/>, <paramref name="item"/>); an item the slot doesn't have now paints as no flags.
        /// </summary>
        public PartBinder Bind(int slot, int item, IPartPaint part, IPartEnable control = null)
        {
            var b = new Bound { Slot = slot, Item = item, Part = part, Control = control };
            parts.Add(b);
            if (part is IBoundPart t) t.BoundTo(Model, slot, item);
            Paint(b, true);
            return this;
        }

        /// <summary>Paints every part of a repeated slot drawn by pooled rows: <paramref name="rowAt"/> gives the row showing an item (null: none).</summary>
        public PartBinder BindRows(int slot, Func<int, IPartPaint> rowAt)
        {
            rows.Add(new Rows { Slot = slot, RowAt = rowAt ?? throw new ArgumentNullException(nameof(rowAt)) });
            Repaint();
            return this;
        }

        /// <summary>Stops listening to the model and drops every bound part and row (a binder made for one popup of a model that lives on).</summary>
        public void Detach()
        {
            Model.PartsChanged -= Repaint;
            Clear();
        }

        /// <summary>Drops every bound part and row (a popup torn down whose model lives on); the binder keeps its model.</summary>
        public void Clear()
        {
            parts.Clear();
            rows.Clear();
        }

        /// <summary>
        /// Paints one row that now shows <paramref name="item"/> of <paramref name="slot"/> (a pooled row just bound), with the binder's
        /// mask; an item the slot doesn't have paints as no flags.
        /// </summary>
        public void PaintItem(int slot, int item, IPartPaint part)
        {
            if (part == null) return;
            if (part is IBoundPart t) t.BoundTo(Model, slot, item);
            PartFlags f = item >= 0 && item < Model.ItemCount(slot) ? Model.Flags(slot, item) : PartFlags.None;
            part.SetWidgetFlags(Style(f), mask);
        }

        /// <summary>Paints every bound part from the model's flags now.</summary>
        public void Repaint()
        {
            Repaints++;
            for (int i = 0; i < parts.Count; i++) Paint(parts[i], false);
            for (int i = 0; i < rows.Count; i++)
            {
                Rows r = rows[i];
                int n = Model.ItemCount(r.Slot);
                for (int k = 0; k < n; k++)
                {
                    IPartPaint p = r.RowAt(k);
                    if (p == null) continue;
                    if (p is IBoundPart t) t.BoundTo(Model, r.Slot, k);
                    p.SetWidgetFlags(Style(Model.Flags(r.Slot, k)), mask);
                }
            }
        }

        void Paint(Bound b, bool first)
        {
            PartFlags f = b.Item >= 0 && b.Item < Model.ItemCount(b.Slot) ? Model.Flags(b.Slot, b.Item) : PartFlags.None;
            b.Part?.SetWidgetFlags(Style(f), mask);
            if (b.Control == null) return;
            bool disabled = (f & PartFlags.Disabled) != 0;
            bool write = first ? disabled : disabled != b.Disabled;
            b.Disabled = disabled;
            if (write) b.Control.Interactable = !disabled;
        }
    }
}
