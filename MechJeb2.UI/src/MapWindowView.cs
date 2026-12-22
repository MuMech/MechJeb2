using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using MechJebLib.Utils;
using MuMech.UI.Map;
using TMPro;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleMapWindow ("Map") in KodeKit: KSP's map drawn by the window's own cameras (<see cref="MapRender"/>), at the size the module
    /// keeps, with a grip in the window's corner that resizes it. A drag on the map turns the camera round the module's focus, the wheel zooms,
    /// a double-click puts back the home view; the view is the module's settings. The camera is placed where the module says at each render.
    /// Each render reports to the module the camera's ray through the pointer over the picture, and a click on the picture its ray: the
    /// module picks a position there while one is picked, when the icons leave the clicks to the picture.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleMapWindow))]
    public class MapWindowView : KodeView
    {
        readonly MechJebModuleMapWindow m;

        public MapWindowView(MechJebModuleMapWindow m) : base(m) => this.m = m;

        protected override float MinWidth => MechJebModuleMapWindow.MIN_WIDTH;

        MapRender render;
        OrbitInput input;
        MapLines lines;

        /// <summary>The window's picture (for the in-game test).</summary>
        public MapRender Render => render;

        /// <summary>The window's lines (for the in-game test).</summary>
        public MapLines Lines => lines;

        MapIcons icons;
        TextMeshProUGUI readOut;
        RectTransform readOutPanel;
        float readOutAt;

        /// <summary>The window's icons, and the read-out of the one under the pointer (for the in-game test).</summary>
        public MapIcons Icons => icons;

        public TMP_Text ReadOut => readOut;

        // what the lines were last drawn for: the focus, the camera against it, its turn, field of view and size
        MapFocus drawnFocus;
        Vector3 drawnRel;
        Quaternion drawnRot;
        float drawnFov;
        int drawnWidth, drawnHeight;

        /// <summary>
        /// The camera's behaviour (KodeKit's <see cref="OrbitModel"/>, view state): the pointer drives it through <see cref="OrbitInput"/>, the
        /// agent bridge through its "orbit" control; the zoom is held to the module's range for the focus.
        /// </summary>
        public readonly OrbitModel Orbit = new OrbitModel(new OrbitView(0, 30, 1), MechJebModuleMapWindow.MIN_PITCH, MechJebModuleMapWindow.MAX_PITCH, 1e-6, 1e9);

        protected override void BuildContents(KodeWindow w)
        {
            m.ClampSize();
            render = MapRender.Create(w.Root.transform, m.mapWidth, m.mapHeight);
            render.BeforeRender += PlaceCamera;
            if (render.Scaled != null)
            {
                int layer = MapLines.FreeLayer();
                render.Scaled.cullingMask |= 1 << layer;
                lines = new MapLines(layer);
                drawnFocus = null;
                render.BeforeScaledRender += DrawLines;
                icons = MapIcons.Create((RectTransform)render.transform, StockSprites);
                icons.Clicked += m.MarkerClicked;
                icons.DoubleClicked += m.MarkerDoubleClicked;
                icons.HoverChanged += ShowReadOut;
                MakeReadOut(w);
            }

            Orbit.Label = KodeWindow.Loc("#MechJeb_MapWindow_title");
            Orbit.ZoomLimits = ZoomLimits;
            Orbit.Set(SavedView, ChangeSource.Program);
            // the camera is view state: kept in the module's settings, as the window's size, with no commit
            Orbit.ValueChanged += e =>
            {
                m.viewYaw = e.New.Yaw;
                m.viewPitch = e.New.Pitch;
                m.viewZoom = e.New.Zoom;
                m.Dirty = true;
            };
            input = OrbitInput.Add(render.gameObject, Orbit);
            // a click on the picture (an icon takes its own): told to the module as the camera's ray through it
            Orbit.Clicked += (u, v, source) =>
            {
                if (render != null && render.Scaled != null) m.MapClicked(render.ToScaled(render.Scaled.ViewportPointToRay(new Vector3((float)u, (float)v, 0))));
            };
            ResizeGrip.AddFor(w, () => new Vector2(m.mapWidth, m.mapHeight), size =>
            {
                m.mapWidth = Mathf.RoundToInt(size.x);
                m.mapHeight = Mathf.RoundToInt(size.y);
                m.ClampSize();
                render.Resize(m.mapWidth, m.mapHeight);
            }, () => m.Dirty = true);
            MakeButtons(w);
            // the picture in the window's description: a canvas with the camera's model, recorded after the buttons over it so they stay
            // nodes of their own beside it; its icons are found through it
            w.Record(w.Root, render.gameObject, SpecKinds.Canvas, Orbit);
        }

        // the buttons over the map's top right corner: where the camera looks, how, and what the map shows
        void MakeButtons(KodeWindow w)
        {
            IPart bar = KodeWindow.ObjectName(KodeWindow.Row(w.RootPart), "MapButtons");
            var rt = (RectTransform)KodeWindow.ObjectOf(bar).transform;
            rt.SetParent(render.transform, false);
            rt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout = true;
            var fitter = rt.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            fitter.horizontalFit = fitter.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-6, -6);

            Sprite[] stock = StockSprites();
            Sprite ship = stock != null && stock.Length > MapMarker.VesselIndex(VesselType.Ship) ? stock[MapMarker.VesselIndex(VesselType.Ship)] : Sprites.Circle;
            Icon(bar, ship, "#MechJeb_NewUI_Map_FocusShip", m.FocusActive);
            Icon(bar, MapGlyphs.Body, "#MechJeb_NewUI_Map_FocusBody", m.FocusMainBody);
            w.Visible(Icon(bar, MapGlyphs.Target, "#MechJeb_NewUI_Map_FocusTarget", m.FocusTarget), () => m.HasTargetToFocus);
            Icon(bar, MapGlyphs.LookDown, "#MechJeb_NewUI_Map_LookDown", LookDown);
            w.IconChip(bar, MapGlyphs.KeepLookingDown, "#MechJeb_NewUI_Map_KeepLookingDown", () => m.keepLookingDown, v =>
            {
                m.keepLookingDown = v;
                m.Dirty = true;
            });
            Icon(bar, MapGlyphs.Fit, "#MechJeb_NewUI_Map_Fit", Fit);
            Icon(bar, MapGlyphs.Home, "#MechJeb_NewUI_Map_Home", Home);
            w.IconChip(bar, MapGlyphs.OtherVessels, "#MechJeb_NewUI_Map_OtherVessels", () => m.showOtherVessels, v =>
            {
                m.showOtherVessels = v;
                m.Dirty = true;
            });
        }

        static IPart Icon(IPart parent, Sprite sprite, string key, System.Action action)
        {
            IPart b = KodeWindow.IconButton(parent, sprite, action);
            KodeWindow.NameButton(b, key);
            KodeWindow.Tooltip(b, key);
            return b;
        }

        void LookDown()
        {
            OrbitView v = Orbit.Value;
            if (m.LookDown(v.Yaw, out double yaw, out double pitch)) Orbit.Set(new OrbitView(yaw, pitch, v.Zoom), ChangeSource.Program);
        }

        void Fit()
        {
            RenderTexture t = render.Texture;
            double zoom = m.FitZoom(t != null && t.height > 0 ? (double)t.width / t.height : 4.0 / 3);
            OrbitView v = Orbit.Value;
            if (!double.IsNaN(zoom)) Orbit.Set(new OrbitView(v.Yaw, v.Pitch, zoom), ChangeSource.Program);
        }

        void Home()
        {
            m.StopLookingDown();
            Orbit.Reset(ChangeSource.Program);
        }

        OrbitView SavedView => new OrbitView(m.viewYaw, m.viewPitch, m.viewZoom);

        void ZoomLimits(OrbitView v, out double min, out double max) => m.ZoomRange(m.Focus, out min, out max);

        // the camera's frame centred on the focus (MapRender.Origin), the camera placed round it
        void PlaceCamera()
        {
            MapFocus f = m.Focus;
            OrbitView v = Orbit.Value;
            if (f != null && m.CameraPosition(v.Yaw, v.Pitch, v.Zoom, f, out Vector3 position, out Quaternion rotation))
                render.Place(f.At, position, rotation, MechJebModuleMapWindow.FIELD_OF_VIEW, MapCamera.NearPlane(position.magnitude));
        }

        // the scene built again by the module when it changed; the lines drawn again when it was, or when the camera moved against the
        // focus (Vectrosity's lines face the camera); otherwise they stay, round the focus at the frame's origin, but for MechJeb's drawings,
        // drawn each frame
        void DrawLines(Camera cam)
        {
            MapFocus f = m.Focus;
            if (f == null) return;
            Vector3 rel = cam.transform.position;
            bool built = m.UpdateScene(rel.magnitude);
            bool moved = f != drawnFocus || (rel - drawnRel).sqrMagnitude > 1e-6f * Mathf.Max(1f, drawnRel.sqrMagnitude) ||
                         Quaternion.Angle(cam.transform.rotation, drawnRot) > 1e-3f || cam.fieldOfView != drawnFov || cam.pixelWidth != drawnWidth ||
                         cam.pixelHeight != drawnHeight;
            bool redraw = built || moved;
            lines.Draw(cam, m.Scene, redraw, Vector3.zero);
            ReportPointer(cam);
            icons.Clickable = !m.Picking;
            icons.Show(m.Scene, cam, render.Texture, render.Origin);
            if (icons.Hovered != null && Time.unscaledTime - readOutAt >= ReadOutPeriod) ShowReadOut();
            if (!redraw) return;
            drawnFocus = f;
            drawnRel = rel;
            drawnRot = cam.transform.rotation;
            drawnFov = cam.fieldOfView;
            drawnWidth = cam.pixelWidth;
            drawnHeight = cam.pixelHeight;
        }

        // the render, and where the pointer is over the picture: the camera's ray through it, as placed for this render
        void ReportPointer(Camera cam)
        {
            if (input.PointerOver && render.ScreenToTexture(PointerInput.Position, out Vector2 px))
                m.Rendered(true, render.ToScaled(cam.ScreenPointToRay(new Vector3(px.x, px.y, 0))));
            else m.Rendered(false, default);
        }

        /// <summary>How often (s) the read-out's time is written again while the pointer is on an icon.</summary>
        const float ReadOutPeriod = 0.25f;

        // a small dark panel over the map, next to the icon under the pointer
        void MakeReadOut(KodeWindow w)
        {
            var panel = new GameObject("MapReadOut", typeof(RectTransform));
            readOutPanel = (RectTransform)panel.transform;
            readOutPanel.SetParent(icons.Root, false);
            readOutPanel.anchorMin = readOutPanel.anchorMax = new Vector2(0.5f, 0.5f);
            readOutPanel.pivot = Vector2.zero;
            panel.AddComponent<UnityEngine.UI.Image>().color = new Color(0f, 0f, 0f, 0.75f);
            panel.GetComponent<UnityEngine.UI.Image>().raycastTarget = false;
            var layout = panel.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 3, 3);
            layout.childControlWidth = layout.childControlHeight = true;
            var fit = panel.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            var text = new GameObject("Text", typeof(RectTransform));
            text.transform.SetParent(panel.transform, false);
            readOut = text.AddComponent<TextMeshProUGUI>();
            TMP_Text style = w.Root.GetComponentInChildren<TMP_Text>(true);
            if (style != null) readOut.font = style.font;
            readOut.fontSize = 14;
            readOut.color = Color.white;
            readOut.raycastTarget = false;
            panel.SetActive(false);
        }

        // the read-out's first line for a point of MechJeb's drawings
        static string PointName(MapPointKind k) =>
            k == MapPointKind.Landing ? Localizer.Format("#MechJeb_NewUI_Map_LandingPoint") :
            k == MapPointKind.Hoverslam ? Localizer.Format("#MechJeb_NewUI_Map_HoverslamPoint") : null;

        void ShowReadOut()
        {
            MapMarker mk = icons.Hovered;
            if (readOutPanel == null) return;
            if (mk == null)
            {
                readOutPanel.gameObject.SetActive(false);
                return;
            }

            readOutAt = Time.unscaledTime;
            var sb = new System.Text.StringBuilder();
            string name = mk.Kind == MapMarkerKind.Point ? PointName(mk.PointKind) : mk.Name;
            if (name != null) sb.Append(name);
            if (mk.Kind == MapMarkerKind.Point)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Coordinates.ToStringDMS(mk.Latitude, mk.Longitude, true));
                string biome = m.PointBiome(mk);
                if (!string.IsNullOrEmpty(biome)) sb.Append('\n').Append(Localizer.Format("#MechJeb_NewUI_Map_Biome", biome));
            }

            if (!double.IsNaN(mk.Altitude))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Localizer.Format("#MechJeb_NewUI_Map_Altitude", mk.Altitude.ToSI() + "m"));
            }

            if (!double.IsNaN(mk.UT))
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(Localizer.Format("#MechJeb_NewUI_Map_TimeTo", GuiUtils.TimeToDHMS(mk.UT - Planetarium.GetUniversalTime())));
            }

            readOut.text = sb.ToString();
            readOutPanel.anchoredPosition = icons.HoveredPosition() + new Vector2(14f, 6f);
            readOutPanel.gameObject.SetActive(sb.Length > 0);
        }

        // the stock map's icon sprites, from its node prefab (MapNode.iconSprites)
        static Sprite[] StockSprites()
        {
            if (MapView.fetch == null || MapView.UINodePrefab == null) return null;
            System.Reflection.FieldInfo f = typeof(KSP.UI.Screens.Mapview.MapNode).GetField("iconSprites",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return f?.GetValue(MapView.UINodePrefab) as Sprite[];
        }

        protected override void BeforeSync()
        {
            if (render == null) return;
            // the settings read again each frame (a reload); a saved view out of the limits is held to them, and asking again changes nothing
            render.Resize(m.mapWidth, m.mapHeight);
            // a drag of the view takes it back from the look down
            if (input.Dragging) m.StopLookingDown();
            else if (m.keepLookingDown && m.LookDown(Orbit.Value.Yaw, out double yaw, out double pitch) &&
                     (System.Math.Abs(yaw - Orbit.Value.Yaw) > 1e-3 || System.Math.Abs(pitch - Orbit.Value.Pitch) > 1e-3))
                Orbit.Set(new OrbitView(yaw, pitch, Orbit.Value.Zoom), ChangeSource.Program);
            if (!input.Dragging && Orbit.Value != SavedView) Orbit.Set(SavedView, ChangeSource.Program);
        }

        protected override void Destroyed()
        {
            lines?.Destroy();
            lines = null;
            icons?.Destroy();
            icons = null;
            readOut = null;
            readOutPanel = null;
            render = null;
        }
    }
}
