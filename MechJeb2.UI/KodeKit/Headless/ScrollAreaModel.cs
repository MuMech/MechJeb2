#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// A vertical scroll area without Unity: how far it is scrolled, how big its content and its viewport are, and the rules built on
    /// them. KodeKit's <c>ScrollList</c> draws it on a uGUI <c>ScrollRect</c>, which keeps the drag, the wheel, the scrollbar and the
    /// drawing; the view hands the model the extents and the position the ScrollRect has, and moves the ScrollRect when the model's
    /// position changes from outside (a program, a key, an agent). Offsets are in the content's units, from the content's top, down
    /// (the unit of <see cref="VirtualListModel"/>).
    /// <list type="bullet">
    /// <item>The offset stays in [0, <see cref="MaxOffset"/>]; a content no taller than its viewport does not scroll (<see cref="Overflows"/>
    /// is false) and the scrollbar is hidden (<see cref="ScrollbarVisible"/>).</item>
    /// <item><see cref="SetExtents"/> takes the content and viewport heights as they are laid out; a new size that leaves the offset past
    /// the end moves it back, as a change from the program.</item>
    /// <item><see cref="SetOffset"/>, <see cref="SetFraction"/>, <see cref="ScrollBy"/>, <see cref="Wheel"/> and <see cref="ScrollIntoView"/>
    /// move the offset (clamped) and raise <see cref="ValueChanged"/> with their source and reason when it moved; a scroll that leaves it
    /// where it was does nothing and returns false.</item>
    /// <item>One wheel notch is <see cref="WheelStep"/> units (25 by default); a notch up scrolls toward the top. The view gives the ScrollRect the step as its sensitivity when it is set
    /// (<see cref="WheelStepChanged"/>), so a real wheel notch scrolls what <see cref="Wheel"/> does.</item>
    /// <item><see cref="ScrollIntoView"/> scrolls a span (a row's top and height) into view as <see cref="ScrollAlign"/> says, as
    /// <see cref="VirtualListModel.ScrollTo"/> does for a row.</item>
    /// <item>Its parts (<see cref="IPartProps"/>): the viewport, a region that is always there, and the scrollbar, a slider that is there
    /// only while the content overflows. Neither takes a press, a hover or a key.</item>
    /// <item>Its shape: <see cref="ValueChanged"/>, <see cref="Version"/>, <see cref="LastSource"/> and <see cref="LastReason"/>. It has
    /// no getter and setter and no <c>Enabled</c>: the ScrollRect owns the position, so it is not one of the value models of
    /// <see cref="ValueModel{T}"/>.</item>
    /// <item>Stick to the bottom (opt-in: <see cref="StickToBottom"/>, off by default; every rule above is unchanged without it), for a
    /// log or a chat that grows at its end. The area is <see cref="Following"/> while the last move left it within
    /// <see cref="Threshold"/> units of the end (it starts so), and <see cref="AtBottom"/> while it is at the end. A move that leaves
    /// it further from the end (a player scrolling up, a program) stops the following; one that brings it within the threshold
    /// starts it again. A growth of the content (<see cref="SetExtents"/>) is kept apart: <see cref="ContentGrew"/>, which the view
    /// calls once the layout has the new size, scrolls to the end when it grew and the area is following (source Program, reason
    /// Programmatic), and does nothing otherwise. A content that grew while the area is not following is
    /// <see cref="HasNewContent"/> until it follows again (<see cref="ScrollToBottom"/>, a scroll to the end, or content that shrinks
    /// until its end is in view: a log cleared at the top follows again, with no move). While there is new
    /// content its parts gain <c>jump</c> (a button; its press is <see cref="ScrollToBottom"/>).</item>
    /// <item>Nothing allocates.</item>
    /// </list>
    /// </summary>
    public sealed class ScrollAreaModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a scroll list a view named for it, its offset and the most it scrolls as the value ("25 of 300"),
        // 0..most as the range; scroll (ControlActions.Scroll: pixels, top, bottom, to, fraction, notches; view state, no commit) ----

        string IAgentControl.Kind(CommitTarget target) => "scroll";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "scroll";
            into.Value = ControlActions.ScrollValue(this);
            into.Range = ControlActions.ScrollRange(this);
            into.Actions = AgentControl.ScrollActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = action != "scroll" ? "a scroll list takes scroll" : ControlActions.Scroll(this, args);
            return true;
        }

        /// <summary>A content taller than its viewport by less than this does not overflow (uGUI's own tolerance).</summary>
        public const float Tolerance = 0.01f;

        /// <summary>The slot of the viewport.</summary>
        public const int ViewportSlot = 0;

        /// <summary>The slot of the scrollbar.</summary>
        public const int ScrollbarSlot = 1;

        /// <summary>The slot of the jump button (there only while <see cref="HasNewContent"/>).</summary>
        public const int JumpSlot = 2;

        static readonly PartSlot[] Slots =
        {
            new PartSlot("viewport", PartRole.Region), new PartSlot("scrollbar", PartRole.Slider), new PartSlot("jump", PartRole.Button)
        };

        readonly PartsClock clock = new PartsClock();
        float content, viewport, offset, wheelStep = 25, threshold = 24;
        string label, scrollbarLabel, jumpLabel;
        bool stick, following = true, hasNew, grew;

        /// <summary>The content's height as last laid out.</summary>
        public float ContentExtent => content;

        /// <summary>The viewport's height as last laid out.</summary>
        public float ViewportExtent => viewport;

        /// <summary>How far the viewport's top is below the content's top.</summary>
        public float Offset => offset;

        /// <summary>The furthest the content scrolls: its height less the viewport's, never below 0.</summary>
        public float MaxOffset => Math.Max(0, content - viewport);

        /// <summary>Whether the content is taller than its viewport, so that it scrolls.</summary>
        public bool Overflows => content > viewport + Tolerance;

        /// <summary>Whether the scrollbar is shown: while the content overflows.</summary>
        public bool ScrollbarVisible => Overflows;

        /// <summary>How far down the content the viewport is, 0 at the top and 1 at the end (0 when the content does not overflow).</summary>
        public float Fraction => Overflows ? offset / MaxOffset : 0;

        /// <summary>How much one wheel notch scrolls (25 by default; never below 0).</summary>
        public float WheelStep
        {
            get => wheelStep;
            set
            {
                value = Math.Max(0, value);
                if (value == wheelStep) return;
                wheelStep = value;
                WheelStepChanged?.Invoke();
            }
        }

        /// <summary>The wheel step changed: the view gives the ScrollRect the same sensitivity.</summary>
        public event Action WheelStepChanged;

        /// <summary>
        /// Raised at the start of every scroll command (<see cref="SetOffset"/>, <see cref="SetFraction"/>, <see cref="ScrollBy"/>,
        /// <see cref="Wheel"/>, <see cref="ScrollIntoView"/>): a view that can move the content without the model (a program setting
        /// the content's position directly) brings the model up to date, with <see cref="SetExtents"/> and <see cref="SetOffset"/>.
        /// </summary>
        public event Action Reading;

        /// <summary>The number of changes of <see cref="Offset"/> since the model was made.</summary>
        public int Version { get; private set; }

        /// <summary>The source of the last change of the offset.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The reason of the last change of the offset.</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>The offset changed: the old and new offset, and who and why.</summary>
        public event Action<ValueChange<float>> ValueChanged;

        /// <summary>
        /// Takes the content's and the viewport's heights as laid out. The offset is kept within the new limits. With
        /// <see cref="StickToBottom"/>, an area whose end is in view after that (the content shrank or was cleared, so it fits)
        /// follows again and has no new content, whether the offset moved or not.
        /// </summary>
        public void SetExtents(float contentHeight, float viewportHeight)
        {
            float before = content;
            content = Math.Max(0, contentHeight);
            viewport = Math.Max(0, viewportHeight);
            if (stick && content > before + Tolerance)
            {
                grew = true;
                if (!following) hasNew = true;
            }
            TouchParts();
            Move(Clamp(offset), ChangeSource.Program, ChangeReason.Programmatic);
            if (!stick || following || DistanceToEnd > threshold) return;
            // the end is in view without a move (a clear at offset 0): following again, nothing new to jump to
            following = true;
            hasNew = false;
            TouchParts();
        }

        void TouchParts() => clock.Touch(PartsClock.Mix(Overflows ? 1 : 0, hasNew ? 1 : 0));

        // ---- stick to the bottom ----

        /// <summary>Whether the area keeps its end in view while content is added (off by default: the area stays where it is).</summary>
        public bool StickToBottom
        {
            get => stick;
            set
            {
                if (value == stick) return;
                stick = value;
                grew = false;
                following = DistanceToEnd <= threshold;
                hasNew = false;
                TouchParts();
            }
        }

        /// <summary>How near the end counts as at it for following, in units (24 by default; never below 0).</summary>
        public float Threshold
        {
            get => threshold;
            set => threshold = Math.Max(0, value);
        }

        /// <summary>How far the viewport's bottom is above the content's end (0 when the content does not overflow).</summary>
        public float DistanceToEnd => MaxOffset - offset;

        /// <summary>Whether the viewport is at the content's end.</summary>
        public bool AtBottom => DistanceToEnd <= Tolerance;

        /// <summary>Whether new content scrolls into view by itself: <see cref="StickToBottom"/> is on and the last move left the area near the end.</summary>
        public bool Following => stick && following;

        /// <summary>Whether content was added while the area was not following, and the end has not been reached since.</summary>
        public bool HasNewContent => hasNew;

        /// <summary>
        /// The view calls it after the layout has the content's new size: when the content grew (<see cref="SetExtents"/>) and the area
        /// is <see cref="Following"/> it scrolls to the end (source Program, reason Programmatic). True when it moved; false when
        /// the content did not grow, the area is not following, or it was at the end already. Each growth is answered once.
        /// </summary>
        public bool ContentGrew()
        {
            if (!grew) return false;
            grew = false;
            return stick && following && Move(Clamp(MaxOffset), ChangeSource.Program, ChangeReason.Programmatic);
        }

        /// <summary>
        /// Scrolls to the end and follows from there (the jump button's press). True when the offset changed; the new-content mark is
        /// cleared either way.
        /// </summary>
        public bool ScrollToBottom(ChangeSource source, ChangeReason reason = ChangeReason.Unspecified)
        {
            Reading?.Invoke();
            bool moved = Move(Clamp(MaxOffset), source, reason);
            following = true;
            hasNew = false;
            grew = false;
            TouchParts();
            return moved;
        }

        /// <summary>Scrolls to <paramref name="value"/>, clamped. True when the offset changed.</summary>
        public bool SetOffset(float value, ChangeSource source, ChangeReason reason = ChangeReason.Unspecified)
        {
            Reading?.Invoke();
            return Move(Clamp(value), source, reason);
        }

        /// <summary>Scrolls to <paramref name="fraction"/> of the way down (0 the top, 1 the end), clamped. True when the offset changed.</summary>
        public bool SetFraction(float fraction, ChangeSource source, ChangeReason reason = ChangeReason.Unspecified)
        {
            Reading?.Invoke();
            return Move(Clamp(Math.Max(0, Math.Min(1, fraction)) * MaxOffset), source, reason);
        }

        /// <summary>Scrolls by <paramref name="delta"/> (positive: down), clamped. True when the offset changed.</summary>
        public bool ScrollBy(float delta, ChangeSource source, ChangeReason reason = ChangeReason.Unspecified)
        {
            Reading?.Invoke();
            return Move(Clamp(offset + delta), source, reason);
        }

        /// <summary>Scrolls by <paramref name="notches"/> wheel notches (positive: up, toward the top, as the wheel reports them). True when the offset changed.</summary>
        public bool Wheel(float notches, ChangeSource source)
        {
            Reading?.Invoke();
            return Move(Clamp(offset - notches * wheelStep), source, ChangeReason.Wheel);
        }

        /// <summary>
        /// Scrolls the span from <paramref name="top"/> (from the content's top) and <paramref name="height"/> tall into view as
        /// <paramref name="align"/> says. True when the offset changed.
        /// </summary>
        public bool ScrollIntoView(float top, float height, ScrollAlign align, ChangeSource source, ChangeReason reason = ChangeReason.Unspecified)
        {
            Reading?.Invoke();
            return Move(Clamp(AlignedOffset(offset, viewport, top, height, align)), source, reason);
        }

        /// <summary>
        /// The offset that shows the span from <paramref name="top"/>, <paramref name="height"/> tall, as <paramref name="align"/> says,
        /// from <paramref name="offset"/> with a viewport of <paramref name="viewport"/> (not clamped).
        /// </summary>
        public static float AlignedOffset(float offset, float viewport, float top, float height, ScrollAlign align)
        {
            float target = offset;
            switch (align)
            {
                case ScrollAlign.Start:
                    target = top;
                    break;
                case ScrollAlign.Center:
                    target = top + height / 2 - viewport / 2;
                    break;
                case ScrollAlign.End:
                    target = top + height - viewport;
                    break;
                case ScrollAlign.Nearest:
                    if (top < offset || height > viewport) target = top;
                    else if (top + height > offset + viewport) target = top + height - viewport;
                    break;
            }
            return target;
        }

        float Clamp(float value) => Math.Max(0, Math.Min(MaxOffset, value));

        bool Move(float value, ChangeSource source, ChangeReason reason)
        {
            if (reason == ChangeReason.Unspecified) reason = ChangeReasons.Of(source);
            if (value == offset) return false;
            float old = offset;
            offset = value;
            Version++;
            LastSource = source;
            LastReason = reason;
            if (stick)
            {
                // near the end follows, further from it stops following; the end reached again is no new content
                following = DistanceToEnd <= threshold;
                if (following) hasNew = false;
                TouchParts();
            }
            ValueChanged?.Invoke(new ValueChange<float>(old, value, source, reason));
            return true;
        }

        /// <summary>What the area is called, as shown (null: its factory gave no label).</summary>
        public string Label
        {
            get => label;
            set
            {
                label = value;
                scrollbarLabel = value == null ? null : value + " scrollbar";
            }
        }

        /// <summary>The viewport and, while the content overflows, the scrollbar (<see cref="PartProps.Describe"/>).</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: the viewport (slot 0) and the scrollbar (slot 1) ----

        /// <summary>Moves when the scrollbar or the jump button appears or goes: the offset is no part's flag.</summary>
        public int PartsVersion => clock.Version;

        /// <summary>Raised when <see cref="PartsVersion"/> moves.</summary>
        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        /// <summary>Three: the viewport, the scrollbar and the jump button.</summary>
        public int SlotCount => Slots.Length;

        /// <summary>Slot 0 is the viewport, <see cref="ScrollbarSlot"/> the scrollbar.</summary>
        public PartSlot Slot(int slot) => Slots[slot];

        /// <summary>The viewport is always there; the scrollbar only while the content overflows.</summary>
        public int ItemCount(int slot) => slot == ViewportSlot || slot == ScrollbarSlot && Overflows || slot == JumpSlot && hasNew ? 1 : 0;

        /// <summary>The parts have no flags.</summary>
        public PartFlags Flags(int slot, int item) => PartFlags.None;

        /// <summary>What the jump button says (a host's localized text; null: none).</summary>
        public string JumpLabel
        {
            get => jumpLabel;
            set
            {
                jumpLabel = value;
                clock.Bump();
            }
        }

        /// <summary>The viewport is the area's label; the scrollbar's is that and " scrollbar"; the jump button's is <see cref="JumpLabel"/>.</summary>
        public string LabelOf(int slot, int item) => slot == ScrollbarSlot ? scrollbarLabel : slot == JumpSlot ? jumpLabel : label;

        /// <summary>The viewport and the scrollbar take no press; the jump button's is <see cref="ScrollToBottom"/> (false when there is no new content).</summary>
        public bool Press(int slot, int item, ChangeSource source)
        {
            if (slot != JumpSlot || item != 0 || !hasNew) return false;
            ScrollToBottom(source, ChangeReason.ItemPress);
            return true;
        }

        /// <summary>The parts have no hover behaviour: false.</summary>
        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>The parts take no key (the scrollbar is not focusable): false.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
