#if !CSHARP_7_3
#nullable disable
#endif
using System;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>A padding in pixels on each side of a box (left, right, top, bottom), as a layout group takes it.</summary>
    public struct Insets : IEquatable<Insets>
    {
        public readonly int Left, Right, Top, Bottom;

        public Insets(int left, int right, int top, int bottom)
        {
            Left = left;
            Right = right;
            Top = top;
            Bottom = bottom;
        }

        public bool Equals(Insets o) => Left == o.Left && Right == o.Right && Top == o.Top && Bottom == o.Bottom;
        public override bool Equals(object obj) => obj is Insets o && Equals(o);
        public override int GetHashCode() => ((Left * 397 ^ Right) * 397 ^ Top) * 397 ^ Bottom;
        public override string ToString() => "(" + Left + ", " + Right + ", " + Top + ", " + Bottom + ")";
    }

    /// <summary>
    /// A theme's metric tokens: the paddings and proportions of the widgets that are a look choice (a compact or large theme
    /// changes them), as data rather than literals in the factories. <c>Theme.Metrics</c> holds them. Paddings are read when a
    /// widget is built; proportions in its restyle (a skin or scale switch). Never per frame. The rule sheet sets no size.
    /// </summary>
    public struct ThemeMetrics
    {
        /// <summary>A plain button's content padding (<c>KodeWindow.Button</c>).</summary>
        public Insets ButtonPadding;

        /// <summary>A pill's content padding: a Pills choice's cells, a Chips toggle group's, an on/off chip's (with a dot, its left is 3 less).</summary>
        public Insets PillPadding;

        /// <summary>A Tabs choice's cell padding (the bottom leaves room for the underline).</summary>
        public Insets TabPadding;

        /// <summary>The gap between a Tabs choice's tabs.</summary>
        public int TabGap;

        /// <summary>A drop-down's button: the entry's inset at the left, and the room kept for the caret at the right.</summary>
        public Insets FieldPadding;

        /// <summary>A list row's content padding (<c>KodeWindow.ListRow</c>).</summary>
        public Insets ListRowPadding;

        /// <summary>A switch's width over its height (the height is the font size + 1, rounded).</summary>
        public float SwitchAspect;

        /// <summary>A three-position switch's width over its height.</summary>
        public float Switch3Aspect;

        /// <summary>A drop-down's caret: its size over the font size.</summary>
        public float CaretScale;

        /// <summary>The values every theme has unless it sets its own: a mod's <c>new Theme()</c> gets these.</summary>
        public static ThemeMetrics Default => new ThemeMetrics
        {
            ButtonPadding = new Insets(6, 6, 1, 1),
            PillPadding = new Insets(9, 9, 1, 1),
            TabPadding = new Insets(1, 1, 2, 4),
            TabGap = 14,
            FieldPadding = new Insets(6, 18, 1, 1),
            ListRowPadding = new Insets(8, 8, 2, 2),
            SwitchAspect = 1.8f,
            Switch3Aspect = 2.7f,
            CaretScale = 0.7f,
        };

        /// <summary>
        /// The tokens of <c>Theme.Compact(from)</c>: Compact tightens the window's margins and rows (<c>Theme.Padding</c>,
        /// <c>Spacing</c>, <c>RowHeight</c>) and keeps the widgets' own paddings and proportions, so these are
        /// <paramref name="from"/>'s.
        /// </summary>
        public static ThemeMetrics Compact(ThemeMetrics from) => from;
    }
}
