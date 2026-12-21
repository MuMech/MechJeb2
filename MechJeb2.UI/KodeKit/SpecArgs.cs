using System;
using KodeKit.Headless;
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
        public bool Repeat;

        /// <summary>A label's tone read each frame (a toggle's, a check box's, a status strip's), or a fixed one (a badge's).</summary>
        public Func<KodeWindow.Tone> Tone;

        public KodeWindow.Tone FixedTone;

        /// <summary>A switch's or a check box's label green while this holds.</summary>
        public Func<bool> Green;

        /// <summary>A control's name when it has no text (a check box in a table's cell, an arrow selector).</summary>
        public string Name;

        /// <summary>A switch with its label in a row (Toggle, SwitchRow); a check box that is a selection box (SelectBox).</summary>
        public bool Row;

        public bool Select;

        /// <summary>
        /// A grid's columns (a toggle group's: 0, one per item), the spacing of a grid or a flow, a fixed space's width (null: a flexible
        /// space) or a stepper's value width (null: 60).
        /// </summary>
        public int Columns;

        public float Spacing;
        public float? Width;

        /// <summary>A section's or a group's open state when first built, and the key its state is kept under (null: its title).</summary>
        public bool Open = true;

        public string Key;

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
    }
}
