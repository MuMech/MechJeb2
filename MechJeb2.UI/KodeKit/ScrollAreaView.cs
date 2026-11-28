using KodeKit.Headless;
using KodeUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// Draws a <see cref="ScrollAreaModel"/> on a <see cref="ScrollView"/>'s uGUI <c>ScrollRect</c>, which keeps its own drag, wheel,
    /// scrollbar and drawing (no inertia, clamped): <see cref="KodeWindow.ScrollList"/> puts one on every list it makes.
    /// <list type="bullet">
    /// <item>ScrollRect to model, on change only: <c>onValueChanged</c> (which uGUI raises when the position changes, or the sizes
    /// once something has scrolled, never every frame) hands the model the sizes and the position, and a change of the content's or
    /// viewport's rectangle hands it the sizes. A change made while the wheel turned this
    /// frame is the wheel's, one made while the content is dragged or the scrollbar is held (pressed or dragged) is the pointer's
    /// drag, any other is the layout's (the program), even with a mouse button down elsewhere.</item>
    /// <item>Model to ScrollRect: a change of the model's offset that did not come from the ScrollRect moves the content to it, and
    /// the model's wheel step is the ScrollRect's sensitivity. Before each scroll command the model takes the content's real position
    /// (<see cref="ScrollAreaModel.Reading"/>), since a program may set it directly and uGUI does not always say so.</item>
    /// <item>A scroll made before the first layout has no extent to scroll in: the model keeps the offset at 0.</item>
    /// <item>The agent bridge lists a scroll list only once it is named for it (<see cref="Expose"/>): a <c>scroll</c> control with
    /// its offset as the value and the action <c>scroll</c> (<see cref="Headless.ControlActions.Scroll"/>). The others stay out of
    /// its snapshot: every list of every window would flood it.</item>
    /// </list>
    /// </summary>
    public sealed class ScrollAreaView : MonoBehaviour, IScrollHandler, IBeginDragHandler, IEndDragHandler
    {
        ScrollRect scroll;
        RectTransform content, viewport;
        bool pulling;
        int wheelFrame = -1;
        bool contentDragged; // a drag of the ScrollRect (its content) is going on
        bool barHeld;        // the scrollbar is pressed or dragged
        int releaseFrame = -1; // the frame a drag or a hold ended: the ScrollRect reports that frame's last move in its LateUpdate

        /// <summary>The scroll area's rules and state.</summary>
        public ScrollAreaModel Model { get; private set; }

        /// <summary>The scroll view's ScrollRect.</summary>
        public ScrollRect ScrollRect => scroll;

        /// <summary>The model of <paramref name="view"/> (null when it is not a list made by <see cref="KodeWindow.ScrollList"/>).</summary>
        public static ScrollAreaModel ModelOf(ScrollView view) => view != null ? view.GetComponent<ScrollAreaView>()?.Model : null;

        /// <summary>What the agent bridge calls the list (a '#key' or a text); null: the bridge doesn't list it.</summary>
        public string AgentLabel { get; set; }

        /// <summary>
        /// Names the list made by <see cref="KodeWindow.ScrollList"/> for the agent bridge, which then lists it as a <c>scroll</c>
        /// control labelled <paramref name="label"/> (a '#key' or a text) and scrolls it. The model's <see cref="ScrollAreaModel.Label"/>
        /// takes it too when no factory gave one (shown localized, and again after a language switch). A second call renames the list.
        /// Returns the view (null when <paramref name="view"/> has no model); a null label throws <see cref="System.ArgumentNullException"/>.
        /// </summary>
        public static ScrollAreaView Expose(ScrollView view, string label)
        {
            ScrollAreaView v = view != null ? view.GetComponent<ScrollAreaView>() : null;
            if (v == null) return null;
            v.AgentLabel = label ?? throw new System.ArgumentNullException(nameof(label));
            if (string.IsNullOrEmpty(v.Model.Label) || v.labelsModel)
            {
                bool first = !v.labelsModel;
                v.labelsModel = true;
                v.Model.Label = KodeWindow.ShownLabel(label) ?? label;
                // the model's label follows a language switch, as a header's does
                WindowBehaviour w = first ? v.GetComponentInParent<WindowBehaviour>() : null;
                if (w != null)
                    w.AddRelocalize(() =>
                    {
                        if (v != null && v.AgentLabel != null) v.Model.Label = KodeWindow.ShownLabel(v.AgentLabel) ?? v.AgentLabel;
                    });
            }
            return v;
        }

        bool labelsModel; // the model's label is the agent label (Expose set it)

        /// <summary>Puts a model on <paramref name="view"/> (its wheel sensitivity becomes the model's wheel step) and follows it.</summary>
        public static ScrollAreaView Attach(ScrollView view)
        {
            var v = view.gameObject.AddComponent<ScrollAreaView>();
            v.scroll = view.ScrollRect;
            v.content = view.Content.rectTransform;
            v.viewport = view.Viewport.rectTransform;
            v.Model = new ScrollAreaModel();
            v.scroll.scrollSensitivity = v.Model.WheelStep;
            v.Model.ValueChanged += v.Push;
            v.Model.Reading += v.Refresh;
            v.Model.WheelStepChanged += v.PushStep;
            v.scroll.onValueChanged.AddListener(v.Pull);
            // uGUI raises onValueChanged for a moved content, and for a new size only once something has scrolled: a size is read
            // when its rectangle changes (layout), which is no more often than the sizes themselves change
            view.Content.gameObject.AddComponent<SizeWatch>().Owner = v;
            view.Viewport.gameObject.AddComponent<SizeWatch>().Owner = v;
            // the scrollbar takes its own press and drag: a watch on it tells the view while it is held
            if (v.scroll.verticalScrollbar != null) v.scroll.verticalScrollbar.gameObject.AddComponent<BarWatch>().Owner = v;
            v.Read(true, false);
            return v;
        }

        /// <summary>Tells the view when the content's or the viewport's rectangle changes size.</summary>
        sealed class SizeWatch : MonoBehaviour
        {
            public ScrollAreaView Owner;

            void OnRectTransformDimensionsChange()
            {
                if (Owner != null && Owner.Model != null) Owner.Read(true, false);
            }
        }

        /// <summary>
        /// Tells the view while its scrollbar is held, from the press (a click on the track repeats while held) or the drag's start
        /// to the release or the drag's end. The scrollbar takes these events already, so the watch changes no event's target.
        /// </summary>
        sealed class BarWatch : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IEndDragHandler
        {
            public ScrollAreaView Owner;
            bool pressed, dragged;

            public void OnPointerDown(PointerEventData e) { if (Left(e)) { pressed = true; Tell(); } }
            public void OnPointerUp(PointerEventData e) { if (Left(e)) { pressed = false; Tell(); } }
            public void OnBeginDrag(PointerEventData e) { if (Left(e)) { dragged = true; Tell(); } }
            public void OnEndDrag(PointerEventData e) { if (Left(e)) { dragged = false; Tell(); } }

            void OnDisable()
            {
                pressed = dragged = false;
                Tell();
            }

            void Tell()
            {
                if (Owner == null) return;
                if (Owner.barHeld && !(pressed || dragged)) Owner.releaseFrame = Time.frameCount;
                Owner.barHeld = pressed || dragged;
            }
        }

        static bool Left(PointerEventData e) => e.button == PointerEventData.InputButton.Left;

        /// <summary>
        /// Scrolls <paramref name="child"/>'s rectangle (a row of the content) into view as <paramref name="align"/> says. True when the
        /// offset changed.
        /// </summary>
        public bool ScrollTo(RectTransform child, ScrollAlign align, ChangeSource source = ChangeSource.Program)
        {
            if (this == null || content == null) return false;
            Read(true, false);
            // the child's top edge below the content's top edge
            Vector3 topLeft = content.InverseTransformPoint(child.TransformPoint(new Vector3(child.rect.xMin, child.rect.yMax, 0)));
            return Model.ScrollIntoView(content.rect.yMax - topLeft.y, child.rect.height, align, source);
        }

        /// <summary>The wheel turned over the area: the ScrollRect scrolls on it too; this notes that its next change is the wheel's.</summary>
        public void OnScroll(PointerEventData eventData) => wheelFrame = Time.frameCount;

        /// <summary>A drag of the content starts (the ScrollRect on this object takes it too): its changes are the pointer's drag.</summary>
        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Left(eventData)) contentDragged = true;
        }

        /// <summary>The drag of the content ends.</summary>
        public void OnEndDrag(PointerEventData eventData)
        {
            if (!Left(eventData) || !contentDragged) return;
            contentDragged = false;
            releaseFrame = Time.frameCount;
        }

        void OnDisable() => contentDragged = false;

        void Pull(Vector2 _) => Read(true, true);

        // a scroll command of the model: what the content really is first (a program may have set its position directly)
        void Refresh()
        {
            if (!pulling) Read(true, false);
        }

        // the model's wheel step is the ScrollRect's sensitivity
        void PushStep()
        {
            if (scroll != null) scroll.scrollSensitivity = Model.WheelStep;
        }

        // the ScrollRect's sizes and position into the model; classify tells a wheel or a drag from the program's change
        void Read(bool readOffset, bool classify)
        {
            if (this == null || content == null || viewport == null) return; // destroyed
            pulling = true;
            try
            {
                Model.SetExtents(content.rect.height, viewport.rect.height);
                if (!readOffset) return;
                ChangeSource source = ChangeSource.Program;
                ChangeReason reason = ChangeReason.Programmatic;
                if (!classify) { }
                else if (wheelFrame == Time.frameCount)
                {
                    source = KodeWindow.Pointer;
                    reason = ChangeReason.Wheel;
                }
                else if (contentDragged || barHeld || releaseFrame == Time.frameCount)
                {
                    source = KodeWindow.Pointer;
                    reason = ChangeReason.Drag;
                }
                // a position the model already has (it was pushed there, or clamped alike) is no change
                float y = content.anchoredPosition.y;
                if (Mathf.Abs(y - Model.Offset) >= ScrollAreaModel.Tolerance) Model.SetOffset(y, source, reason);
            }
            finally
            {
                pulling = false;
            }
            // a list that sticks to its end follows content that grew: after the pull, so the move reaches the ScrollRect
            if (readOffset && Model.StickToBottom) Model.ContentGrew();
        }

        // the model's offset into the ScrollRect, for a change that did not come from it
        void Push(ValueChange<float> change)
        {
            if (pulling || this == null || content == null || scroll == null) return; // destroyed: nothing to move
            Vector2 p = content.anchoredPosition;
            if (Mathf.Abs(p.y - change.New) < ScrollAreaModel.Tolerance) return;
            content.anchoredPosition = new Vector2(p.x, change.New);
            scroll.StopMovement();
        }
    }
}
