using KodeKit.Headless;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KodeKit
{
    /// <summary>
    /// The pointer on an <see cref="OrbitModel"/> (a 3D figure's camera): over the figure, a left drag turns and tilts it, the wheel
    /// zooms, a double-click puts back its home view. It takes the drag, so a drag on the figure doesn't move the window. Keys are not
    /// routed: in flight every key the camera would use is a flight or camera key. The agent bridge lists it as an "orbit" control, read
    /// and driven through the model (<see cref="IAgentControl"/>), once the figure is a node of its window's description: the view records
    /// it as a canvas, <c>w.Record(parent, figure, SpecKinds.Canvas, model)</c>.
    /// </summary>
    public sealed class OrbitInput : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler,
        IPointerClickHandler
    {
        public OrbitModel Model;

        /// <summary>A left drag is turning the view.</summary>
        public bool Dragging { get; private set; }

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

        // a double-click (not the release of a drag) puts back the home view
        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && e.clickCount == 2 && !e.dragging) Model.Reset(KodeWindow.Pointer);
        }

        void OnDisable() => Dragging = false;
    }
}
