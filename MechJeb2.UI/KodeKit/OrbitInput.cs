using System;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KodeKit
{
    /// <summary>
    /// The pointer on an <see cref="OrbitModel"/> (a 3D figure's camera): over the figure, a left drag turns and tilts it, the wheel
    /// zooms, a click is told to the model (<see cref="OrbitModel.Click"/>), a double-click puts back its home view. It takes the drag, so
    /// a drag on the figure doesn't move the window. Keys are not routed: in flight every key the camera would use is a flight or camera
    /// key. The agent bridge lists it as an "orbit" control, read and driven through the model (<see cref="IAgentControl"/>): the
    /// figure is a canvas of its window's description (<see cref="On"/>).
    /// </summary>
    public sealed class OrbitInput : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler,
        IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public OrbitModel Model;

        /// <summary>A left drag is turning the view.</summary>
        public bool Dragging { get; private set; }

        /// <summary>
        /// A 3D figure in <paramref name="parent"/>: a canvas node on its camera's <paramref name="model"/>, drawn by
        /// <paramref name="draw"/>, which builds the figure in the object it is given and returns it (its raycast target), and driven by
        /// the pointer. Null in a headless window, whose figure is its node: <paramref name="draw"/> isn't run there.
        /// </summary>
        /// <param name="figure">The figure's part. What is drawn in a canvas is its content, no node: buttons laid over the figure are drawn
        /// beside it, then their object is moved over it.</param>
        public static OrbitInput On(IPart parent, OrbitModel model, Func<UIObject, GameObject> draw, out IPart figure)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (draw == null) throw new ArgumentNullException(nameof(draw));
            OrbitInput input = null;
            // KodeKit's own always: the view drives the figure its callback makes (SpecKinds.NotRouted)
            figure = KodeWindow.Render(SpecRecorders.Canvas(parent, model), new SpecArgs
            {
                Build = (ui, n) =>
                {
                    GameObject go = draw(ui);
                    if (go != null) input = Add(go, model);
                    return go;
                }
            }, true);
            return input;
        }

        /// <summary>Puts the pointer's handling of <paramref name="model"/> on <paramref name="figure"/> (its raycast target).</summary>
        public static OrbitInput Add(GameObject figure, OrbitModel model)
        {
            OrbitInput input = figure.AddComponent<OrbitInput>();
            input.Model = model;
            return input;
        }

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = true;

        // a drag left over from one that never ended must not steer this one
        public void OnBeginDrag(PointerEventData e) => Dragging = e.button == PointerEventData.InputButton.Left;

        public void OnDrag(PointerEventData e)
        {
            if (Dragging) Model.Drag(e.delta.x, e.delta.y, KodeWindow.Pointer);
        }

        public void OnEndDrag(PointerEventData e) => Dragging = false;

        public void OnScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) >= 1e-4f) Model.Wheel(e.scrollDelta.y, KodeWindow.Pointer);
        }

        // a click (not the release of a drag) is told to the model at its place on the figure; a double-click puts back the home view
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || e.dragging) return;
            if (e.clickCount == 2) Model.Reset(KodeWindow.Pointer);
            else if (e.clickCount <= 1 && Place(e.position, out Vector2 at)) Model.Click(at.x, at.y, KodeWindow.Pointer);
        }

        /// <summary>The pointer is over the figure (or over something on it, an icon), with nothing in front of it.</summary>
        public bool PointerOver { get; private set; }

        public void OnPointerEnter(PointerEventData e) => PointerOver = true;

        public void OnPointerExit(PointerEventData e) => PointerOver = false;

        /// <summary>
        /// A screen point as fractions of the figure's width and height from its bottom-left corner (the place <see cref="OrbitModel.Click"/>
        /// takes); false when it is off the figure.
        /// </summary>
        public bool Place(Vector2 screen, out Vector2 at)
        {
            at = Vector2.zero;
            var rt = (RectTransform)transform;
            Canvas c = GetComponentInParent<Canvas>();
            if (c != null) c = c.rootCanvas;
            Camera cam = c == null || c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, cam, out Vector2 local)) return false;
            Rect r = rt.rect;
            if (r.width <= 0 || r.height <= 0) return false;
            at = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
            return at.x >= 0 && at.x <= 1 && at.y >= 0 && at.y <= 1;
        }

        void OnDisable()
        {
            Dragging = false;
            PointerOver = false;
        }
    }
}
