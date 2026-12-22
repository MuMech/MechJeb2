using System;
using System.Collections.Generic;
using KodeKit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MuMech.UI.Map
{
    /// <summary>
    /// The Map window's icons: one uGUI button per marker of the module's scene (<see cref="MapScene.Markers"/>), with the stock map's
    /// sprite for it (a drawing's point: <see cref="MapGlyphs.Point"/> in its colour), placed over the window's picture where the window's camera sees the marker, and hidden when it is behind the camera,
    /// off the picture or behind a body. Each is named for agents (<see cref="MapMarker.AgentName"/>), so the bridge lists and presses it.
    /// A click, a double-click and the pointer over an icon are told through <see cref="Clicked"/>, <see cref="DoubleClicked"/> and
    /// <see cref="HoverChanged"/>. <see cref="Show"/> allocates nothing once its pool is warm and the names are set.
    /// </summary>
    public sealed class MapIcons
    {
        /// <summary>An icon's size (px), as the stock map's object icons.</summary>
        const float Size = 24f;

        readonly RectTransform root;
        readonly Func<Sprite[]> spritesOf;
        Sprite[] sprites;
        readonly List<Icon> icons = new List<Icon>();
        int shown;

        /// <summary>What the sprites came from (for the in-game test's log).</summary>
        public string SpriteSource { get; private set; } = "not read yet";

        internal event Action<MapMarker> Clicked, DoubleClicked;

        /// <summary>The pointer came onto an icon or left it: <see cref="Hovered"/> is its marker, or null.</summary>
        public event Action HoverChanged;

        /// <summary>The marker of the icon under the pointer, or null.</summary>
        internal MapMarker Hovered { get; private set; }

        /// <summary>The icons' layer, stretched over the window's picture.</summary>
        public RectTransform Root => root;

        /// <summary>
        /// Whether the icons take the pointer (clicks, hover). Off, a click on an icon goes to the picture under it (a position being picked
        /// there); set before <see cref="Show"/>.
        /// </summary>
        public bool Clickable = true;

        MapIcons(RectTransform root, Func<Sprite[]> spritesOf)
        {
            this.root = root;
            this.spritesOf = spritesOf;
        }

        /// <summary>A layer of icons over <paramref name="over"/> (the picture), with the sprites <paramref name="sprites"/> gives on first use.</summary>
        public static MapIcons Create(RectTransform over, Func<Sprite[]> sprites)
        {
            var go = new GameObject("MapIcons", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(over, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            // the layout of the window leaves it alone
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            return new MapIcons(rt, sprites);
        }

        sealed class Icon : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
        {
            public MapIcons Owner;
            public MapMarker Marker;
            public RectTransform Rect;
            public Image Image;
            public string Name;
            public bool Visible;

            public void OnPointerClick(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Left && e.clickCount == 2 && Marker != null) Owner.DoubleClicked?.Invoke(Marker);
            }

            public void OnPointerEnter(PointerEventData e) => Owner.SetHovered(Marker);

            public void OnPointerExit(PointerEventData e)
            {
                if (Owner.Hovered == Marker) Owner.SetHovered(null);
            }

            public void Press()
            {
                if (Marker != null) Owner.Clicked?.Invoke(Marker);
            }

            void OnDisable()
            {
                if (Owner != null && Owner.Hovered == Marker && Marker != null) Owner.SetHovered(null);
            }
        }

        void SetHovered(MapMarker m)
        {
            if (Hovered == m) return;
            Hovered = m;
            HoverChanged?.Invoke();
        }

        Icon Make()
        {
            var go = new GameObject("MapIcon", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(Size, Size);
            var icon = go.AddComponent<Icon>();
            icon.Owner = this;
            icon.Rect = rt;
            icon.Image = go.AddComponent<Image>();
            icon.Image.preserveAspect = true;
            var b = go.AddComponent<UnityEngine.UI.Button>();
            b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(icon.Press);
            go.SetActive(false);
            return icon;
        }

        /// <summary>The <paramref name="i"/>th marker's icon (for the in-game test); null past the ones shown.</summary>
        internal RectTransform IconFor(MapMarker m)
        {
            for (int i = 0; i < shown; i++)
                if (icons[i].Marker == m)
                    return icons[i].Rect;
            return null;
        }

        /// <summary>Whether <paramref name="m"/>'s icon is on the picture now (for the in-game test).</summary>
        internal bool IsVisible(MapMarker m)
        {
            for (int i = 0; i < shown; i++)
                if (icons[i].Marker == m)
                    return icons[i].Visible;
            return false;
        }

        /// <summary>
        /// Places an icon for each of <paramref name="scene"/>'s markers as <paramref name="cam"/> sees it in <paramref name="texture"/>, shown
        /// over the layer's rectangle (the picture), and hides the rest of the pool. The camera's frame is centred on the focus, at
        /// <paramref name="focusNow"/> in scaled space.
        /// </summary>
        internal void Show(MapScene scene, Camera cam, Texture texture, Vector3d focusNow)
        {
            if (sprites == null)
            {
                sprites = spritesOf() ?? new Sprite[0];
                SpriteSource = sprites.Length == 0 ? "none: icons without sprites" : $"{sprites.Length} sprites, the first {Describe(sprites[0])}";
            }

            Rect area = root.rect;
            float tw = texture != null ? texture.width : 1, th = texture != null ? texture.height : 1;
            List<MapMarker> markers = scene.Markers;
            int n = markers.Count;
            while (icons.Count < n) icons.Add(Make());
            for (int i = 0; i < n; i++)
            {
                Icon ic = icons[i];
                MapMarker m = markers[i];
                // where it is this frame (the test reads it back from the marker)
                m.Scaled = scene.Now(m, focusNow);
                Vector3 s = cam.WorldToScreenPoint(m.Scaled);
                bool visible = s.z > 0 && s.x >= 0 && s.y >= 0 && s.x <= tw && s.y <= th && !Occluded(cam, m, focusNow);
                if (ic.Marker != m || !string.Equals(ic.Name, m.AgentName))
                {
                    ic.Marker = m;
                    if (!string.Equals(ic.Name, m.AgentName))
                    {
                        ic.Name = m.AgentName;
                        KodeWindow.NameButton(ic.gameObject, ic.Name);
                    }
                }

                int k = m.SpriteIndex;
                Sprite sp = m.Kind == MapMarkerKind.Point ? MapGlyphs.Point : k >= 0 && k < sprites.Length ? sprites[k] : null;
                if (ic.Image.sprite != sp) ic.Image.sprite = sp;
                if (ic.Image.color != m.Color) ic.Image.color = m.Color;
                // the point under the pointer while picking never takes it
                bool raycast = Clickable && !(m.Kind == MapMarkerKind.Point && m.PointKind == MapPointKind.Picking);
                if (ic.Image.raycastTarget != raycast) ic.Image.raycastTarget = raycast;
                ic.Visible = visible;
                if (visible) ic.Rect.anchoredPosition = new Vector2((s.x / tw - 0.5f) * area.width, (s.y / th - 0.5f) * area.height);
                if (ic.gameObject.activeSelf != visible) ic.gameObject.SetActive(visible);
            }

            for (int i = n; i < shown; i++)
            {
                Icon ic = icons[i];
                ic.Marker = null;
                ic.Visible = false;
                if (ic.gameObject.activeSelf) ic.gameObject.SetActive(false);
            }

            shown = n;
            if (Hovered != null && !IsVisible(Hovered)) SetHovered(null);
        }

        /// <summary>Where the icon of the marker under the pointer is, in the layer's space.</summary>
        internal Vector2 HoveredPosition()
        {
            for (int i = 0; i < shown; i++)
                if (icons[i].Marker == Hovered)
                    return icons[i].Rect.anchoredPosition;
            return Vector2.zero;
        }

        // behind a body: a body's sphere between the camera and the marker, the marker's own body aside
        static bool Occluded(Camera cam, MapMarker m, Vector3d focusNow)
        {
            Vector3 from = cam.transform.position, d = m.Scaled - from;
            float len = d.magnitude;
            if (len <= 0) return false;
            d /= len;
            List<CelestialBody> bodies = FlightGlobals.Bodies;
            for (int i = 0; i < bodies.Count; i++)
            {
                CelestialBody b = bodies[i];
                if (b == m.Body || b == null || b.scaledBody == null) continue;
                var c = (Vector3)(ScaledSpace.LocalToScaledSpace(b.position) - focusNow);
                float r = (float)(b.Radius * ScaledSpace.InverseScaleFactor);
                float t = Vector3.Dot(c - from, d);
                if (t <= 0 || t >= len - r * 0.01f) continue;
                if ((from + d * t - c).sqrMagnitude < r * r) return true;
            }

            return false;
        }

        static string Describe(Sprite s) => s == null ? "null" : $"{s.name} {s.rect.width}x{s.rect.height}";

        public void Destroy()
        {
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
            icons.Clear();
        }
    }
}
