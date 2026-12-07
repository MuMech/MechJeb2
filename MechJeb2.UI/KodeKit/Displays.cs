using KodeKit.Headless;
using UnityEngine;
using UnityEngine.EventSystems;

namespace KodeKit
{
    /// <summary>
    /// Screen points on Unity's other displays: a canvas shown on a second monitor (<c>canvas.targetDisplay = 1</c>, or a camera on
    /// that display). There <c>Input.mousePosition</c> and <c>PointerEventData.position</c> and <c>pressPosition</c> stay raw, in
    /// display 0's space shifted by where the monitor is, while <c>RectTransformUtility</c> and <c>WorldToScreenPoint</c> work in the
    /// display's own pixels. uGUI's raycasters and its Slider, Scrollbar and InputField convert (<c>MultipleDisplayUtilities</c>);
    /// KodeKit converts here, once, where it reads a raw position:
    /// <list type="bullet">
    /// <item>An event's or the mouse's position that is placed or hit-tested (a click on a plot, a tooltip at the pointer) goes through
    /// <see cref="Pointer(Vector2)"/>. Every screen point KodeKit passes on is then a point of its display.</item>
    /// <item>A drag whose pointer is on another display than its press is dropped (<see cref="SameDisplay"/>), as uGUI's slider does.</item>
    /// <item>A position polled each frame is tested against its canvas's display (<see cref="On(Vector2, Component, out Vector2)"/>):
    /// the same point on another monitor is not over it.</item>
    /// <item>Differences of raw positions (a drag by its delta) need nothing: the shift cancels.</item>
    /// <item>A raw position handed to the event system (<c>RaycastAll</c>) stays raw: its raycasters pick the display.</item>
    /// </list>
    /// While no display but the first is active, every method returns its input and display 0: the main screen behaves as before.
    /// </summary>
    public static class Displays
    {
        /// <summary>A point far off every canvas: where a pointer on another display is, for a canvas's hit tests.</summary>
        public static readonly Vector2 Away = new Vector2(-1e6f, -1e6f);

        /// <summary>Whether a display other than the first is active (only then is any position converted).</summary>
        public static bool Multiple
        {
            get
            {
                Display[] d = Display.displays;
                for (int i = 1; i < d.Length; i++)
                    if (d[i].active) return true;
                return false;
            }
        }

        /// <summary>The point on its display of a raw screen position, and that display's index.</summary>
        public static Vector2 Pointer(Vector2 raw, out int display) => Pointer(raw, out display, out _);

        // known: Unity placed the position on a display (false with one display, or no answer: a platform without the call)
        static Vector2 Pointer(Vector2 raw, out int display, out bool known)
        {
            if (!Multiple)
            {
                display = 0;
                known = false;
                return raw;
            }
            Vector3 rel = Display.RelativeMouseAt(raw);
            known = rel != Vector3.zero;
            display = DisplayPoint.Resolve(raw.x, raw.y, rel.x, rel.y, rel.z, out float x, out float y);
            return new Vector2(x, y);
        }

        /// <summary>The point on its display of a raw screen position (an event's <c>position</c>, <c>pressPosition</c>, the mouse's).</summary>
        public static Vector2 Pointer(Vector2 raw) => Pointer(raw, out _);

        /// <summary>The mouse on its display, and that display's index.</summary>
        public static Vector2 Mouse(out int display) => Pointer(Input.mousePosition, out display);

        /// <summary>
        /// The point of a raw position on <paramref name="display"/>; false (and <see cref="Away"/>) when the pointer is on another one.
        /// A position Unity places on no display is taken as on it (uGUI's raycaster doesn't filter it either).
        /// </summary>
        public static bool On(Vector2 raw, int display, out Vector2 point)
        {
            point = Pointer(raw, out int d, out bool known);
            if (d == display || !known) return true;
            point = Away;
            return false;
        }

        /// <summary>
        /// The point of a raw position on the display of <paramref name="near"/>'s canvas; false (and <see cref="Away"/>) when the pointer
        /// is on another one.
        /// </summary>
        public static bool On(Vector2 raw, Component near, out Vector2 point)
        {
            if (!Multiple)
            {
                point = raw;
                return true;
            }
            return On(raw, Of(near), out point);
        }

        /// <summary>Whether a drag's pointer is on the display its press was on (a drag event from another display is dropped).</summary>
        public static bool SameDisplay(PointerEventData e)
        {
            if (!Multiple) return true;
            Pointer(e.position, out int now);
            Pointer(e.pressPosition, out int press);
            return now == press;
        }

        /// <summary>The display a canvas is shown on: an overlay canvas's target display, or its camera's.</summary>
        public static int Of(Canvas canvas)
        {
            if (canvas == null) return 0;
            Canvas root = canvas.rootCanvas;
            if (root.renderMode == RenderMode.ScreenSpaceOverlay) return root.targetDisplay;
            Camera cam = root.worldCamera;
            return cam != null ? cam.targetDisplay : root.targetDisplay;
        }

        /// <summary>The display <paramref name="near"/>'s canvas is shown on (0 without one).</summary>
        public static int Of(Component near) => near != null ? Of(near.GetComponentInParent<Canvas>()) : 0;

        /// <summary>The camera that maps screen points on <paramref name="canvas"/>'s root: none for an overlay canvas.</summary>
        public static Camera CameraOf(Canvas canvas)
        {
            if (canvas == null) return null;
            Canvas root = canvas.rootCanvas;
            return root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        }

        /// <summary>The camera that maps screen points on the canvas of <paramref name="near"/>.</summary>
        public static Camera CameraOf(Component near) => near != null ? CameraOf(near.GetComponentInParent<Canvas>()) : null;

        /// <summary>The height in pixels of a display (<c>Screen.height</c> for the first): the flip of a top-left origin.</summary>
        public static float Height(int display)
        {
            Display[] d = Display.displays;
            return display <= 0 || display >= d.Length ? Screen.height : d[display].renderingHeight;
        }

        /// <summary>The height in pixels of the display <paramref name="near"/>'s canvas is on (<c>Screen.height</c> for the first).</summary>
        public static float HeightOf(Component near) => Multiple ? Height(Of(near)) : Screen.height;

        /// <summary>The width in pixels of a display (<c>Screen.width</c> for the first).</summary>
        public static float Width(int display)
        {
            Display[] d = Display.displays;
            return display <= 0 || display >= d.Length ? Screen.width : d[display].renderingWidth;
        }
    }
}
