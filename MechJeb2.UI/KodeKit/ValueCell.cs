using System;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// The value of a "name ... value" row, flush right, whose text changes while the window is open. A drawn cell sizes itself: it
    /// grows at once with a longer value and shrinks back only after a while, so changing numbers don't lay the window out every
    /// frame; in a window of a fixed width it takes the room the name leaves and ends in "..."; with a row width it wraps a long
    /// text instead of widening the window. A headless cell is a node that reads the same text, and sizes nothing.
    /// Fill it through <see cref="Chars"/> (then <see cref="Grow"/>) when made with <c>chars</c>, else through <see cref="SetText"/>.
    /// </summary>
    public sealed class ValueCell
    {
        // a cell shrinks back to the widest value of the last ShrinkDelay seconds
        const float ShrinkDelay = 5;

        readonly KodeWindow window;
        readonly bool fixedCell;
        readonly float width, rowWidth;
        readonly string name;
        // the cell's object, set by its renderer: a page's cell has none, and nothing to size
        UIText value;
        LayoutElement size, labelSize;
        int widest, recent;
        float template, shrinkAt;
        string shown;

        /// <summary>The cell's part.</summary>
        public IPart Part { get; }

        /// <summary>The cell's character buffer; null when the cell was made for strings.</summary>
        public CharText Chars { get; private set; }

        /// <summary>The whole text the cell holds, cut off on screen or not.</summary>
        public string Text => Chars != null ? Chars.ToString() : shown;

        /// <param name="row">The row, after its name's label.</param>
        /// <param name="label">The name's label part, and <paramref name="name"/> its text: a drawn cell measures the room it leaves.</param>
        /// <param name="first">The first text: a drawn cell's height is measured from it (null: one line).</param>
        /// <param name="chars">The cell is filled through <see cref="Chars"/>; else through <see cref="SetText"/>.</param>
        /// <param name="width">A width given to the cell (0: its own).</param>
        /// <param name="fixedWidth">The window has a fixed width: the cell takes the room the name leaves, on one line.</param>
        /// <param name="rowWidth">The row's width, past which a string wraps instead of widening the window (0: none).</param>
        public ValueCell(KodeWindow w, IPart row, IPart label, string name, string first, bool chars, float width = 0, bool fixedWidth = false,
            float rowWidth = 0)
        {
            if (w == null) throw new ArgumentNullException(nameof(w));
            if (row == null) throw new ArgumentNullException(nameof(row));
            if (label == null) throw new ArgumentNullException(nameof(label));
            window = w;
            this.name = name;
            this.width = width;
            this.rowWidth = rowWidth;
            fixedCell = fixedWidth && width <= 0;
            SpecNode n = SpecRecorders.Chars(row, first ?? "0", new CharBuffer());
            n.Align = TableAlignment.Right;
            if (chars) Chars = new CharText(null, n.Chars);
            else
            {
                shown = first;
                n.ReadsValue(() => shown);
            }
            Part = KodeWindow.Render(n, new SpecArgs { Build = (ui, node) => Build(ui, node, KodeWindow.ObjectOf(label).GetComponent<LayoutElement>()) }, true);
        }

        // the cell's object, for its node's renderer: a live label whose size and text are the cell's to set
        GameObject Build(UIObject row, SpecNode n, LayoutElement nameSize)
        {
            value = KodeWindow.BuildLiveLabel(row, n.Template, false);
            // the object says how its text sits: its side, and whether it wraps for now
            n.Align = null;
            value.tmpText.alignment = TextAlignmentOptions.Right;
            size = value.transform.parent.GetComponent<LayoutElement>();
            labelSize = nameSize;
            if (width > 0) size.preferredWidth = width;

            WindowBehaviour behaviour = window.Behaviour;
            if (fixedCell)
            {
                FixCell();
                behaviour.AddRestyle(FixCell);
            }

            template = size.preferredWidth;
            // a theme change re-sizes the cell from its template: re-apply the grown width at once, measured in the new theme
            behaviour.AddRestyle(() =>
            {
                if (fixedCell || width > 0) return;
                template = size.preferredWidth;
                if (widest > 0) Apply();
            });

            if (Chars != null) Chars = new CharText(value.tmpText, n.Chars);
            else
            {
                // its value is the text as shown
                TMP_Text text = value.tmpText;
                n.ReadsChars(new CharBuffer(), () => text != null ? text.text : null);
                Fit(shown);
                // a theme change re-sizes the cell from its template: fit the shown text again
                behaviour.AddRestyle(() => Fit(shown));
            }
            return KodeWindow.CellOf(value);
        }

        // a fixed-width window: the value takes the room the label leaves, on one line, and ends in "..." when it doesn't fit
        void FixCell()
        {
            size.minWidth = 0;
            size.preferredWidth = 0;
            size.flexibleWidth = 1;
            labelSize.flexibleWidth = 0; // or the label takes half the room
            value.tmpText.enableWordWrapping = false;
            value.tmpText.overflowMode = TextOverflowModes.Ellipsis;
        }

        void Apply() => size.preferredWidth = Mathf.Max(template, TextMeasure.Measure(new string('0', widest), Theme.Current).x + 8);

        /// <summary>
        /// Tells the cell how many characters its value has now (after filling <see cref="Chars"/>): it grows at once and shrinks back
        /// only to the widest value of the last few seconds, so a value that was briefly very long doesn't keep the window wide for
        /// good. Nothing in a headless cell, in a fixed-width window or with a given width.
        /// </summary>
        public void Grow(int length)
        {
            if (size == null || fixedCell || width > 0) return;
            float now = Time.unscaledTime;
            if (length > widest)
            {
                widest = recent = length;
                shrinkAt = now + ShrinkDelay;
                Apply();
                return;
            }
            recent = Math.Max(recent, length);
            if (now < shrinkAt) return;
            shrinkAt = now + ShrinkDelay;
            if (recent < widest)
            {
                widest = recent;
                Apply();
            }
            recent = length;
        }

        // when the row would be wider than the row width, the cell keeps the room left by the label and grows in height instead of
        // widening the window
        void Fit(string s)
        {
            if (fixedCell) return;
            if (rowWidth <= 0 || width > 0)
            {
                Grow(s?.Length ?? 0);
                return;
            }
            Theme th = window.Behaviour.Theme; // the window's: a window can have its own Compact
            float room = Mathf.Max(60, rowWidth - TextMeasure.Measure(name, th).x - 12);
            Vector2 natural = TextMeasure.Measure(s ?? "", th);
            // the text fills its cell (no inner margin): it wraps only when it doesn't fit the room itself
            bool wrap = natural.x > room;
            value.tmpText.enableWordWrapping = wrap;
            value.tmpText.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            size.preferredWidth = wrap ? room : Mathf.Min(room, Mathf.Max(natural.x + 8, Mathf.Min(size.preferredWidth, room)));
            size.preferredHeight = Mathf.Max(th.LineHeight, wrap ? TextMeasure.Measure(s, th, room).y : natural.y);
        }

        /// <summary>Shows <paramref name="s"/> (a cell made for strings), fitted again when it changed.</summary>
        public void SetText(string s)
        {
            if (s == shown) return;
            shown = s;
            if (value == null) return;
            Fit(s);
            value.tmpText.text = s;
        }

        /// <summary>In a fixed-width window, a value cut off with "..." shows its whole text on hover.</summary>
        public void TruncationTooltip()
        {
            if (value == null || !fixedCell) return;
            Tooltips.Add(value.gameObject, () => value.tmpText.isTextTruncated ? Text : null);
        }
    }
}
