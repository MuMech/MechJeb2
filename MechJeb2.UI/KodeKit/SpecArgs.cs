using System;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

namespace KodeKit
{
    /// <summary>
    /// What a KodeKit factory was called with, besides its parent and its text: the model a node of one of KodeKit's kinds is drawn from
    /// (<see cref="KodeWindow.Draw"/>'s model, and the node a replaced renderer gets, <see cref="SpecRenderers.Replace"/>). Each kind
    /// reads its own fields (<see cref="SpecRenderers"/> lists them); the others stay at their defaults. A node drawn with a
    /// <see cref="ValueBinding{T}"/> or an <see cref="Action"/> as its model reads as one of these (<see cref="SpecRenderers.ArgsOf"/>).
    /// A renderer that makes the widget's headless model sets it as the node's <see cref="SpecNode.Model"/> (and its commit target as
    /// <see cref="SpecNode.Target"/>), as KodeKit's factories record theirs: a view that asks the factory for the model gets that one.
    /// </summary>
    public sealed class SpecArgs
    {
        /// <summary>What a node drawn from its recorder carries when its factory was given nothing more.</summary>
        public static readonly SpecArgs None = new SpecArgs();

        /// <summary>The text a switch row or a check box shows beside it (its node's text is what it is called, which may be a name).</summary>
        public string Caption;

        /// <summary>A column with no backdrop (a group drawn without its header).</summary>
        public bool Plain;

        /// <summary>The height of a scroll list or a split.</summary>
        public float Height;

        /// <summary>A scroll list that asks for its rows' width, so a long row widens the window.</summary>
        public bool FitWidth;

        /// <summary>A row, a column, a panel, a space or a meter made in another shape than its kind's (<see cref="GroupShape"/>); None: the kind's own.</summary>
        public GroupShape Shape;

        /// <summary>For a label: the switch a click on it flips (null: none).</summary>
        public IPart Flips;

        /// <summary>A label in the theme's dim colour (a property grid's note).</summary>
        public bool DimText;

        // ---- values ----

        /// <summary>An on/off value: a switch's, a check box's, a chip's.</summary>
        public ValueBinding<bool> Bool;

        /// <summary>An index: a choice's (segmented, Switch3, selection grid, arrow selector).</summary>
        public ValueBinding<int> Int;

        /// <summary>A number: a slider's.</summary>
        public ValueBinding<float> Float;

        /// <summary>A text: a field's, a stepper's.</summary>
        public ValueBinding<string> Text;

        /// <summary>A button's click (a repeat button's action, called while held).</summary>
        public Action Click;

        // ---- the factories' other arguments ----

        /// <summary>A label, a read-out or a button that takes the row's spare width.</summary>
        public bool Flexible;

        /// <summary>A header shown with the "Section headers" setting off too.</summary>
        public bool Always;

        /// <summary>A button's role (null: none), its sprite with no text (an icon button), and whether it repeats while held.</summary>
        public ButtonRole? Role;

        public Sprite Icon;

        /// <summary>A button of the window's title bar, before its close button; with an icon, the node's text is its tooltip.</summary>
        public bool Title;
        public bool Repeat;

        /// <summary>A label's tone read each frame (a toggle's, a check box's, a status strip's), or a fixed one (a badge's).</summary>
        public Func<KodeWindow.Tone> Tone;

        public KodeWindow.Tone FixedTone;

        /// <summary>A badge drawn as a shortcut's keys, a framed chip for each key of its text (<c>RCtrl+F8</c>).</summary>
        public bool KeyChips;

        /// <summary>A switch's or a check box's label green while this holds.</summary>
        public Func<bool> Green;

        /// <summary>A control's name when it has no text (a check box in a table's cell, an arrow selector).</summary>
        public string Name;

        /// <summary>A switch with its label in a row (Toggle, SwitchRow); a check box that is a selection box (SelectBox).</summary>
        public bool Row;

        public bool Select;

        /// <summary>
        /// A grid's columns (a toggle group's: 0, one per item), and the spacing of a grid or a flow.
        /// </summary>
        public int Columns;

        public float Spacing;

        /// <summary>
        /// A fixed space's width (null: a flexible space), a stepper's value width or a field's (null: 60), or the width a button's cell
        /// asks for (null: its text's).
        /// </summary>
        public float? Width;

        /// <summary>A section's or a group's open state when first built, and the key its state is kept under (null: its title).</summary>
        public bool Open = true;

        public string Key;

        /// <summary>A section whose contents are made when it first opens: its body starts inactive while folded.</summary>
        public bool Lazy;

        /// <summary>A choice's items ('#key's or texts), its style, a tab's attention, a selection grid's cell padding.</summary>
        public string[] Items;

        public ChoiceStyle Style;
        public Func<int, bool> Attention;
        public int Padding;

        /// <summary>An arrow selector's entry count (fixed, or read each frame) and the entry it shows.</summary>
        public int Count;

        public Func<int> CountOf;
        public Func<string> Shown;

        /// <summary>A slider's range and scale.</summary>
        public float Min;

        public float Max = 1;
        public ScaleKind Scale;

        /// <summary>A stepper's nudge, its step and its validity (its value's width is <see cref="Width"/>).</summary>
        public Action<double> Add;

        public Func<double> Step;
        public Func<bool> Valid;

        /// <summary>A chip's dot (null: none).</summary>
        public Color? Dot;

        /// <summary>A toggle group: several on at once, a press on the one on turns it off, its look, and arrow moves that wrap.</summary>
        public bool Multiple;

        public bool Deselectable;
        public ToggleGroupStyle GroupStyle;
        public bool Loop;

        /// <summary>The pips' model (a pips node drawn from it).</summary>
        public PipsModel Pips;

        /// <summary>
        /// What a field holds and a number field's range (null: any text); its width is <see cref="Width"/> (null: 60), its check
        /// <see cref="Valid"/>.
        /// </summary>
        public FieldKind FieldKind;

        public NumberRange Range;

        /// <summary>
        /// An inline edit's check of a typed text, its read-out's colour and its clean-up of a typed text (null: none); it takes an edit
        /// while <see cref="Enabled"/> holds.
        /// </summary>
        public Func<string, bool> Parses;

        public Func<Color?> ReadOutColor;
        public Func<string, string> Normalise;

        /// <summary>A time field's value in seconds, its calendar (unset: the host's for <see cref="KodeWindow.Draw"/>), a duration or a date, and whether "-" is a value.</summary>
        public ValueBinding<double> Seconds;

        public KspCalendar Calendar;
        public TimeFieldMode TimeMode;
        public bool AllowNone;

        /// <summary>A range slider's two values, its step (0: none) and the least distance between its thumbs (its range is <see cref="Min"/> and <see cref="Max"/>).</summary>
        public ValueBinding<FloatRange> Span;

        public float StepSize, MinGap;

        /// <summary>A colour: a colour picker's, or the one a field holds as a text, which is then drawn as a picker named <see cref="Name"/>.</summary>
        public ValueBinding<Color> Picked;

        /// <summary>When the control takes input, beside its node's own conditions (a drop-down's, an inline edit's, a range slider's, a colour picker's; null: always).</summary>
        public Func<bool> Enabled;

        /// <summary>
        /// A drop-down's entries, their colours, their groups, its filter field and the more words that filter matches
        /// (<see cref="KodeKit.ComboBox"/>'s own; null: none).
        /// </summary>
        public Func<string[]> Entries;

        public Func<int, Color> Dots;
        public Func<int, string> GroupOf;
        public bool Filter;
        public Func<string[]> Keys;

        /// <summary>The drop-down the renderer drew, set by it: what the factory hands out (null: a renderer that makes none).</summary>
        public ComboBox ComboBox;

        /// <summary>
        /// What builds the object of a widget that is a class of its own, in the parent's object and from the node it is given (a
        /// <see cref="ValueCell"/>'s read-out, a <see cref="VirtualList{TRow}"/>'s view); null: the kind's own.
        /// </summary>
        public Func<UIObject, SpecNode, GameObject> Build;

        /// <summary>The virtual list drawn for a list's node, set as it is drawn: what a gesture on its rows attaches to (null: none drawn).</summary>
        internal IVirtualList List;

        /// <summary>What fills the hover card of a table's row (<see cref="KodeKit.TableGrid.RowCards"/>; null: none).</summary>
        public Action<int, HoverCard> RowCard;

        /// <summary>The grid the renderer drew a table as, set by it: what the factory hands out (null: a renderer that makes none).</summary>
        public TableGrid TableGrid;
    }

    /// <summary>The shapes a container is drawn in, in place of its kind's own (<see cref="SpecArgs.Shape"/>): the rows and columns of a table laid out by hand, a property grid's rows, a column that scrolls.</summary>
    public enum GroupShape
    {
        None,

        /// <summary>A column that doesn't stretch what it holds, with no gap between its rows.</summary>
        TightColumn,

        /// <summary>A column that takes the width left in its row and gives each of its rows its whole width.</summary>
        StretchColumn,

        /// <summary>A row that doesn't take the width left in its parent's row.</summary>
        TightRow,

        /// <summary>A row of columns that takes the window's width: each column its share, from the top.</summary>
        ColumnsRow,

        /// <summary>A cell of a fixed width in a row, whose widget takes its width.</summary>
        FixedCell,

        /// <summary>A row of a property grid (a row or a meter): its cells sit in the grid's columns.</summary>
        GridRow,

        /// <summary>An empty cell of a property grid's row (a space), which keeps its column.</summary>
        EmptyCell,

        /// <summary>A column that scrolls past a height (<see cref="SpecArgs.Height"/>): its parts go in the scroll view's content.</summary>
        Scroll,

        /// <summary>One of a compass's nine places (a panel), at least <see cref="SpecArgs.Width"/> wide and high.</summary>
        CompassSlot
    }
}
