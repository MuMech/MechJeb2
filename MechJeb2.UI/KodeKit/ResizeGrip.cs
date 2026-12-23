using System;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// The usual resize grip in a window's bottom-right corner. Dragging it reports the size the window's right and bottom edges
    /// would give, in the window's own units, from the drag's start: Resized(width, height). The window applies what it can.
    /// The drag's maths is <see cref="ResizeModel"/>'s.
    /// </summary>
    public sealed class ResizeGrip : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Root;
        public Action<float, float> Resized;
        public Action Done;
        public bool Dragging => Model.Dragging;

        /// <summary>The drag: from the press point, the grab offset, the minimum size.</summary>
        public ResizeModel Model { get; private set; }

        static Sprite sprite;

        // three diagonal stripes in the bottom-right corner (KodeUI's sprites have none)
        static Sprite Sprite
        {
            get
            {
                if (sprite != null) return sprite;
                const int n = 12;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int d = n - 1 - x + y; // 0 in the bottom-right corner
                    tex.SetPixel(x, y, d < n && d % 4 >= 2 ? Color.white : Color.clear);
                }
                tex.Apply();
                return sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            }
        }

        /// <summary>The same as <see cref="Add"/>.</summary>
        public static ResizeModel On(KodeWindow w, Action<float, float> resized, Action done) => Add(w, resized, done);

        /// <summary>
        /// A grip in the window's bottom-right corner, out of its layout: a node of the window's description on its drag's model, which is
        /// returned, with the drag declared on it (<see cref="ResizeDrag"/>). A headless window has no size for a pointer to drag: its
        /// grip is never <see cref="ResizeModel.Dragging"/>.
        /// </summary>
        public static ResizeModel Add(KodeWindow w, Action<float, float> resized, Action done) => Declare(w, resized, done).Model;

        // the grip's node, drawn, with its drag
        internal static ResizeDrag Declare(KodeWindow w, Action<float, float> resized, Action done)
        {
            var model = new ResizeModel();
            SpecNode n = SpecRecorders.Custom(w.RootPart, model, null);
            KodeWindow.RenderCustom(n, ui => Build(w, ui, n, model));
            var drag = new ResizeDrag(model, resized, done);
            n.Behave(drag);
            return drag;
        }

        // what handles the drag declared on a grip's node, on the object drawn for it
        internal static ResizeGrip Attach(KodeWindow w, GameObject go, ResizeDrag drag)
        {
            var g = go.AddComponent<ResizeGrip>();
            g.Model = drag.Model;
            RectTransform root = w.Root.rectTransform;
            g.Root = root;
            g.Resized = drag.Resized;
            g.Done = drag.Done;
            drag.Measure = () => root.rect.width;
            return g;
        }

        // the handle's picture
        static void Build(KodeWindow w, UIObject parent, SpecNode from, ResizeModel model)
        {
            var go = new GameObject("ResizeGrip", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent.transform, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(12, 12);
            var img = go.GetComponent<Image>();
            img.sprite = Sprite;
            KodeWindow.Styled(go, th => img.color = new Color(th.Text.r, th.Text.g, th.Text.b, 0.45f));
            w.Recorded(from, parent, go, SpecKinds.Custom, model);
            model.Label = w.Behaviour.Frame.Label;
        }

        /// <summary>
        /// A grip that resizes a part of the window (a plot, a map) with the window's right and bottom edges: at the drag's start it reads the
        /// part's size (<paramref name="size"/>), then hands <paramref name="resize"/> that size plus the window's change since the start. The
        /// part clamps and applies it; <paramref name="done"/> runs at the drag's end.
        /// </summary>
        public static ResizeModel AddFor(KodeWindow w, Func<Vector2> size, Action<Vector2> resize, Action done)
        {
            Vector2 start = default, startWindow = default;
            bool dragging = false;
            return Add(w, (width, height) =>
            {
                if (!dragging)
                {
                    dragging = true;
                    start = size();
                    startWindow = new Vector2(width, height);
                }

                resize(start + new Vector2(width, height) - startWindow);
            }, () =>
            {
                dragging = false;
                done();
            });
        }

        // an event's raw screen position from the window's top-left corner, x right and y down
        bool Local(Vector2 raw, Camera cam, out Vector2 p)
        {
            bool ok = RectTransformUtility.ScreenPointToLocalPointInRectangle(Root, Displays.Pointer(raw), cam, out Vector2 local);
            Rect r = Root.rect;
            ResizeModel.FromLocal(local.x, local.y, Root.pivot.x, Root.pivot.y, r.width, r.height, out float x, out float y);
            p = new Vector2(x, y);
            return ok;
        }

        // from where the button went down: a drag begins only once the pointer has passed the event system's drag threshold,
        // and measuring from there would lose those first pixels
        public void OnBeginDrag(PointerEventData e)
        {
            if (!Local(e.pressPosition, e.pressEventCamera, out Vector2 p)) return;
            Model.Begin(p.x, p.y, Root.rect.width, Root.rect.height);
            Resized(Model.Width, Model.Height);
        }

        public void OnDrag(PointerEventData e)
        {
            if (Dragging && Displays.SameDisplay(e) && Local(e.position, e.pressEventCamera, out Vector2 p) && Model.DragTo(p.x, p.y))
                Resized(Model.Width, Model.Height);
        }

        public void OnEndDrag(PointerEventData e)
        {
            // no model yet: disabled while it is being added under an inactive parent
            if (Model != null && Model.End()) Done();
        }

        // hidden mid-drag (the window locked, or closed): the drag gets no end, so end it here
        void OnDisable() => OnEndDrag(null);
    }

    /// <summary>
    /// A window whose width the player sets: its contents' own width, or a fixed one given with a grip in its corner
    /// (<see cref="KodeWindow.ResizableWidth"/>). The width is a look of the window's root node: a headless window keeps it and shows
    /// none.
    /// </summary>
    public sealed class WindowWidth
    {
        readonly SpecNode root;
        readonly ResizeDrag grip;
        int shown = -1;

        internal WindowWidth(KodeWindow w, Action<int> setWidth, Action whenDragged, Func<bool> gripShown)
        {
            root = w.Spec.Root;
            grip = ResizeGrip.Declare(w, (width, _) => setWidth(Mathf.RoundToInt(width)), whenDragged);
            if (gripShown != null) w.Visible(grip.Node, gripShown);
        }

        /// <summary>The grip is being dragged.</summary>
        public bool Dragging => grip.Model.Dragging;

        /// <summary>
        /// Gives the window its width, each frame: its contents' (at least <paramref name="minWidth"/>) unless
        /// <paramref name="fixedWidth"/> or the grip is being dragged, then <paramref name="width"/>, set from the window's present
        /// width when it is 0.
        /// </summary>
        public void Apply(bool fixedWidth, float minWidth, Func<int> width, Action<int> setWidth)
        {
            if (!fixedWidth && !Dragging)
            {
                if (shown == 0) return;
                shown = 0;
                root.MinWidth = minWidth;
                root.SetWidth(0, false);
                return;
            }
            int now = width();
            if (now == 0)
            {
                // no size on screen to start from (a headless window): the width stays unset
                if (!(grip.WindowWidth is float present)) return;
                now = Mathf.RoundToInt(present);
                setWidth(now);
            }
            if (now == shown) return;
            shown = now;
            // the width it asks for, and the least it takes
            root.SetWidth(shown, true);
            root.MinWidth = shown;
        }
    }
}
