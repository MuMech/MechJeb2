#nullable disable
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// A pointer's gesture on a part, declared on its node as data (<see cref="SpecNode.Behave"/>): the model it drives and what it
    /// calls. A drawn window's renderer attaches the handling to the node's object, at once when the node is drawn already, else when it
    /// is; what it attached lives on that object and goes with it. In a headless window nothing attaches: a page and the agent bridge
    /// drive the model.
    /// </summary>
    public abstract class NodeBehaviour
    {
        /// <summary>The node it is declared on (null: none yet).</summary>
        public SpecNode Node { get; internal set; }

        /// <summary>What the renderer attached for it, opaque here (the uGUI renderer's component or drag); null: nothing drawn has it.</summary>
        internal object Attached;

        // the object (or the list) it is attached to
        object host;

        /// <summary>
        /// For the renderer: what handles it on <paramref name="on"/> is what <paramref name="attach"/> returns, made once for that
        /// object, and again when the node is drawn as another one (what was attached to the first went with it).
        /// </summary>
        internal void AttachTo(object on, Func<object> attach)
        {
            if (Attached != null)
            {
                if (ReferenceEquals(host, on)) return;
                Attached = null;
                Detached();
            }
            Attached = attach();
            host = on;
        }

        /// <summary>What handled it is gone with its object.</summary>
        internal virtual void Detached()
        {
        }
    }

    /// <summary>A drag of a list's rows. Its model is the gesture's; <see cref="Cancel"/> ends one in progress, drawn or not.</summary>
    public abstract class RowDrag : NodeBehaviour
    {
        protected RowDrag(Func<int, string> label) => Label = label;

        /// <summary>A row's text, for the label that follows the pointer (null: no label).</summary>
        public Func<int, string> Label { get; }

        public abstract bool Dragging { get; }

        /// <summary>Raised after <see cref="Cancel"/> ended the model's drag: what draws it clears its marks.</summary>
        internal event Action Cancelled;

        /// <summary>Ends a drag in progress without a change (the list changed under it, the view is rebuilt).</summary>
        public void Cancel()
        {
            CancelModel();
            Cancelled?.Invoke();
        }

        // a drag in progress went with the rows, and what drew it has no marks left to clear
        internal override void Detached()
        {
            CancelModel();
            Cancelled = null;
        }

        protected abstract void CancelModel();
    }

    /// <summary>On a list: a drag on a row moves it in the list.</summary>
    [NotAWidget("data: a gesture on a list's rows; the list describes them")]
    public sealed class ReorderDrag : RowDrag
    {
        public ReorderDrag(ReorderModel model, Func<int, string> label) : base(label) => Model = model ?? throw new ArgumentNullException(nameof(model));

        public ReorderModel Model { get; }

        public override bool Dragging => Model.Dragging;

        protected override void CancelModel() => Model.Cancel();
    }

    /// <summary>On a list: a drag on a row drops it in the list <see cref="Into"/>, which is drawn before this is declared.</summary>
    [NotAWidget("data: a gesture on a list's rows; the list describes them")]
    public sealed class TransferDrag : RowDrag
    {
        public TransferDrag(TransferModel model, SpecNode into, Func<int, string> label) : base(label)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            Into = into ?? throw new ArgumentNullException(nameof(into));
        }

        public TransferModel Model { get; }

        /// <summary>The node of the list the rows are dropped in.</summary>
        public SpecNode Into { get; }

        public override bool Dragging => Model.Dragging;

        protected override void CancelModel() => Model.Cancel();
    }

    /// <summary>On a list: a hover card on each row, beside the window; it closes when its row is given another index.</summary>
    [NotAWidget("data: the hover cards of a list's rows; what they show is on controls or the rows' own texts for a page")]
    public sealed class RowCards : NodeBehaviour
    {
        public RowCards(object fill) => Fill = fill ?? throw new ArgumentNullException(nameof(fill));

        /// <summary>What fills the card of a row when it opens, opaque here (the uGUI renderer's action of the row's index and its card).</summary>
        public object Fill { get; }
    }

    /// <summary>On any part: a right-click opens a menu of the entries built then.</summary>
    [NotAWidget("data: a right-click's menu; the open menu's model describes it")]
    public sealed class ContextMenuOf : NodeBehaviour
    {
        public ContextMenuOf(Func<string> label, Func<List<MenuEntry>> entries)
        {
            Label = label;
            Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        }

        /// <summary>What the menu is about, its first caption (null: none).</summary>
        public Func<string> Label { get; }

        /// <summary>Builds the menu's entries, at each open.</summary>
        public Func<List<MenuEntry>> Entries { get; }
    }

    /// <summary>On any part: a press of the right button, before its release (what it starts goes on while the button is held).</summary>
    [NotAWidget("data: a press of the right button; what it does is on a control for a page")]
    public sealed class RightPress : NodeBehaviour
    {
        public RightPress(Action pressed) => Pressed = pressed ?? throw new ArgumentNullException(nameof(pressed));

        public Action Pressed { get; }
    }

    /// <summary>On a resize handle: a drag reports the size the window's right and bottom edges would give it.</summary>
    [NotAWidget("data: the drag of a resize handle; its ResizeModel describes the handle")]
    public sealed class ResizeDrag : NodeBehaviour
    {
        public ResizeDrag(ResizeModel model, Action<float, float> resized, Action done)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            Resized = resized ?? throw new ArgumentNullException(nameof(resized));
            Done = done ?? throw new ArgumentNullException(nameof(done));
        }

        public ResizeModel Model { get; }

        /// <summary>Called with the width and the height dragged to, at the drag's start and at each move.</summary>
        public Action<float, float> Resized { get; }

        /// <summary>Called at the drag's end.</summary>
        public Action Done { get; }

        /// <summary>Measures the window's width; set by the renderer that drew the window (null: it has no size).</summary>
        internal Func<float> Measure;

        /// <summary>The window's width on screen now, in its own units; null: a window that isn't drawn has none.</summary>
        public float? WindowWidth => Measure?.Invoke();
    }
}
