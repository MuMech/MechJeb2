using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// The options of one row of a list (<see cref="KodeWindow.Options"/>): in a drawn window, a small button on the row that opens
    /// them in a popover; in a headless window, which has no popover, the same controls on lines under the row. A view lists them
    /// once: a label, a text read each frame, a button, a switch, a row of those.
    /// </summary>
    public sealed class OptionList
    {
        /// <summary>Where an item shows.</summary>
        public enum Where
        {
            /// <summary>In the popover and on the lines under the row.</summary>
            Everywhere,

            /// <summary>
            /// In the popover only: an item that repeats what the row itself shows (its name, its value), or acts on the row's own
            /// control, which is right there when the options are under the row.
            /// </summary>
            PopoverOnly
        }

        enum Kind { Label, Text, Button, Toggle, Row }

        sealed class Item
        {
            public Kind Kind;
            public string Text, Tooltip, Name;
            public Func<string> Value;
            public bool Flexible;
            public Action Click;
            public Func<bool> Get, Shown, InlineShown;
            public Action<bool> Set;
            public Where Where;
            public OptionList Row;
        }

        readonly List<Item> items = new List<Item>();

        /// <summary>A text (a '#key' is localized).</summary>
        public OptionList Label(string text, bool flexible = false, Where where = Where.Everywhere)
        {
            items.Add(new Item { Kind = Kind.Label, Text = text, Flexible = flexible, Where = where });
            return this;
        }

        /// <summary>
        /// A text read each frame, shown while <paramref name="shown"/> holds; under the row, also only while
        /// <paramref name="inlineShown"/> holds. <paramref name="name"/>: its drawn object's name, for a test.
        /// </summary>
        public OptionList Text(Func<string> value, bool flexible = false, Func<bool> shown = null, Func<bool> inlineShown = null, string name = null,
            Where where = Where.Everywhere)
        {
            items.Add(new Item { Kind = Kind.Text, Value = value, Flexible = flexible, Shown = shown, InlineShown = inlineShown, Name = name, Where = where });
            return this;
        }

        /// <summary>A button, shown while <paramref name="shown"/> holds. <paramref name="name"/>: its drawn object's name, for a test.</summary>
        public OptionList Button(string text, Action click, Func<bool> shown = null, string name = null, Where where = Where.Everywhere)
        {
            items.Add(new Item { Kind = Kind.Button, Text = text, Click = click, Shown = shown, Name = name, Where = where });
            return this;
        }

        /// <summary>A switch with its tooltip, shown while <paramref name="shown"/> holds.</summary>
        public OptionList Toggle(string text, Func<bool> get, Action<bool> set, string tooltip = null, Func<bool> shown = null)
        {
            items.Add(new Item { Kind = Kind.Toggle, Text = text, Get = get, Set = set, Tooltip = tooltip, Shown = shown });
            return this;
        }

        /// <summary>A row of labels, texts and buttons.</summary>
        public OptionList Row(Action<OptionList> build)
        {
            var row = new OptionList();
            build(row);
            items.Add(new Item { Kind = Kind.Row, Row = row });
            return this;
        }

        // the popover's content, on uGUI objects: a popover is no window, and has no parts to record
#pragma warning disable CS0618
        internal void BuildPopover(KodeWindow w, UIObject p)
        {
            foreach (Item i in items)
                switch (i.Kind)
                {
                    case Kind.Row:
                        i.Row.BuildPopover(w, KodeWindow.Row(p));
                        break;
                    case Kind.Label:
                        KodeWindow.Label(p, i.Text, i.Flexible);
                        break;
                    case Kind.Text:
                        UIText text = w.BoundLabel(p, i.Value, i.Flexible);
                        if (i.Name != null) text.gameObject.name = i.Name;
                        if (i.Shown != null) w.Visible(text.gameObject, i.Shown);
                        break;
                    case Kind.Button:
                        UIButton button = KodeWindow.Button(p, i.Text, i.Click);
                        if (i.Name != null) button.gameObject.name = i.Name;
                        if (i.Shown != null) w.Visible(button.gameObject, i.Shown);
                        break;
                    case Kind.Toggle:
                        Toggle toggle = w.Toggle(p, i.Text, i.Get, i.Set);
                        if (i.Tooltip != null) Tooltips.Add(toggle.gameObject, i.Tooltip);
                        if (i.Shown != null) w.Visible(toggle, i.Shown);
                        break;
                }
        }
#pragma warning restore CS0618

        // the same controls on parts, under the row: each shown while the row is (shown) and its own condition holds
        internal void BuildInline(KodeWindow w, IPart parent, Func<bool> shown)
        {
            foreach (Item i in items)
            {
                if (i.Where == Where.PopoverOnly) continue;
                Item item = i;
                Func<bool> visible = () => (shown == null || shown()) && (item.Shown == null || item.Shown()) && (item.InlineShown == null || item.InlineShown());
                switch (i.Kind)
                {
                    case Kind.Row:
                        IPart row = KodeWindow.Row(parent);
                        if (shown != null) w.Visible(row, shown);
                        // the row holds the place: its parts follow their own conditions
                        i.Row.BuildInline(w, row, null);
                        break;
                    case Kind.Label:
                        IPart label = KodeWindow.Label(parent, i.Text, i.Flexible);
                        if (shown != null) w.Visible(label, shown);
                        break;
                    case Kind.Text:
                        w.Visible(w.BoundLabel(parent, i.Value, i.Flexible), visible);
                        break;
                    case Kind.Button:
                        w.Visible(KodeWindow.Button(parent, i.Text, i.Click), visible);
                        break;
                    case Kind.Toggle:
                        IPart toggle = w.Toggle(parent, i.Text, i.Get, i.Set);
                        if (i.Tooltip != null) KodeWindow.SwitchTooltip(toggle, i.Tooltip);
                        w.Visible(toggle, visible);
                        break;
                }
            }
        }
    }

    /// <summary>
    /// One width for the parts of a column a view makes by hand (every row's name, every row's button): the widest of the texts
    /// given, plus a padding, within a least and a most. Sized again at each theme change. A headless part sizes nothing.
    /// </summary>
    public sealed class SharedWidth
    {
        readonly List<IPart> parts = new List<IPart>();
        readonly List<string> texts = new List<string>();
        readonly float least, most, padding;

        public SharedWidth(float least = 0, float most = float.MaxValue, float padding = 0, params string[] texts)
        {
            this.least = least;
            this.most = most;
            this.padding = padding;
            if (texts != null) this.texts.AddRange(texts);
        }

        /// <summary>Adds a part to the column, and a text it must hold.</summary>
        public IPart Add(IPart part, string text = null)
        {
            if (text != null) texts.Add(text);
            parts.Add(part);
            return part;
        }

        /// <summary>Sizes the column now and at each theme change of <paramref name="w"/>: call it once every part is added.</summary>
        public void Bind(KodeWindow w) => w.OnStyle(Apply);

        void Apply(Theme th)
        {
            float width = 0;
            foreach (string s in texts) width = Mathf.Max(width, TextMeasure.Measure(s, th).x);
            width = Mathf.Min(Mathf.Max(least, Mathf.Ceil(width) + padding), most);
            foreach (IPart part in parts)
            {
                GameObject go = KodeWindow.ObjectOf(part);
                if (go == null) continue;
                LayoutElement le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
                le.minWidth = le.preferredWidth = width;
            }
        }
    }
}
