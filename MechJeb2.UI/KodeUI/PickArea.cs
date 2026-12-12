using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KodeUI
{
    /// <summary>Normalised pointer position over a rect while pressed/dragged (colour picker areas, plots).</summary>
    public class PickArea : MonoBehaviour, IPointerDownHandler, IDragHandler, IBeginDragHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<Vector2> Picked;      // normalised 0..1, while pressed
        public Action<Vector2> Released;    // normalised, on pointer up
        public Action<Vector2> Hover;       // normalised, while hovered (polled in Update)
        public bool Hovered { get; private set; }
        RectTransform rt;
        Camera cam;

        void Awake() => rt = (RectTransform)transform;

        public Vector2 Normalised(Vector2 screen, Camera eventCam)
        {
            if (eventCam == null)
            {
                // events without a camera (e.g. sent by code) on a ScreenSpaceCamera canvas: use the canvas camera
                Canvas root = GetComponentInParent<Canvas>().rootCanvas;
                if (root.renderMode != RenderMode.ScreenSpaceOverlay) eventCam = root.worldCamera;
            }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, eventCam, out Vector2 local);
            Rect r = rt.rect;
            return new Vector2(Mathf.Clamp01((local.x - r.xMin) / r.width), Mathf.Clamp01((local.y - r.yMin) / r.height));
        }

        public void OnPointerDown(PointerEventData e)
        {
            cam = e.pressEventCamera;
            Picked?.Invoke(Normalised(OnDisplay(e.position, out _), cam));
        }

        // implementing drag here keeps the window from being dragged while picking
        public void OnBeginDrag(PointerEventData e) { }

        public void OnDrag(PointerEventData e)
        {
            // the pointer on another monitor than the press: no pick (uGUI's slider drops it too)
            Vector2 at = OnDisplay(e.position, out int display);
            OnDisplay(e.pressPosition, out int pressDisplay);
            if (display == pressDisplay) Picked?.Invoke(Normalised(at, e.pressEventCamera));
        }

        public void OnPointerUp(PointerEventData e) => Released?.Invoke(Normalised(OnDisplay(e.position, out _), e.pressEventCamera));
        public void OnPointerEnter(PointerEventData e) { Hovered = true; cam = e.enterEventCamera; }
        public void OnPointerExit(PointerEventData e) => Hovered = false;

        void Update()
        {
            if (Hovered && Hover != null) Hover(Normalised(OnDisplay(PointerPosition(), out _), cam));
        }

        // Unity 2019 sends no pointer-move event: hover reads the input module's source, so the module's inputOverride
        // (fake input in tests, another mod's override) is seen here too; Input only when there is no module.
        static Vector2 PointerPosition()
        {
            EventSystem es = EventSystem.current;
            BaseInputModule module = es != null ? es.currentInputModule : null;
            return module != null && module.input != null ? module.input.mousePosition : (Vector2)Input.mousePosition;
        }

        /// <summary>
        /// A raw pointer position (an event's, the mouse's) as a point of the display it is on, and that display: on a display other
        /// than the first (a canvas shown on a second monitor) raw positions are in the first one's space. The rule of uGUI's
        /// MultipleDisplayUtilities: Display.RelativeMouseAt, and the raw position on the first display or without an answer.
        /// </summary>
        public static Vector2 OnDisplay(Vector2 raw, out int display)
        {
            display = 0;
            Display[] d = Display.displays;
            bool other = false;
            for (int i = 1; i < d.Length; i++)
                if (d[i].active) other = true;
            if (!other) return raw;
            Vector3 rel = Display.RelativeMouseAt(raw);
            if (rel.z <= 0) return raw;
            display = (int)rel.z;
            return rel;
        }
    }
}
