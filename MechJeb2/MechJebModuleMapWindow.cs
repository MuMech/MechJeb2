extern alias JetBrainsAnnotations;
using System;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    /// The Map window (new UI only, MechJeb2.UI's MapWindowView): KSP's map in a window, drawn by a camera of its own into a texture, beside
    /// the flight view and the stock map. This module holds its size and its camera's view, and works out where the camera is.
    /// </summary>
    public class MechJebModuleMapWindow : DisplayModule
    {
        public MechJebModuleMapWindow(MechJebCore core) : base(core) { }

        // the camera's view: yaw and pitch in degrees, zoom as a factor of the default distance
        [Persistent(pass = (int)Pass.GLOBAL)]
        public double viewYaw;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public double viewPitch = 30;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public double viewZoom = 1;

        // the map's size in px, set by the window's resize grip
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int mapWidth = DEFAULT_WIDTH;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public int mapHeight = DEFAULT_HEIGHT;

        internal const int DEFAULT_WIDTH = 640, DEFAULT_HEIGHT = 480;
        internal const int MIN_WIDTH = 320, MAX_WIDTH = 2400, MIN_HEIGHT = 240, MAX_HEIGHT = 1600;

        /// <summary>The camera's vertical field of view (degrees), the stock map's.</summary>
        internal const float FIELD_OF_VIEW = 60;

        /// <summary>The default distance from the focus body's centre, in its radii.</summary>
        internal const double HOME_RADII = 4;

        internal void ClampSize()
        {
            mapWidth  = Math.Min(Math.Max(mapWidth, MIN_WIDTH), MAX_WIDTH);
            mapHeight = Math.Min(Math.Max(mapHeight, MIN_HEIGHT), MAX_HEIGHT);
        }

        /// <summary>The camera's pitch limits (degrees): short of the poles, where its up would be undefined.</summary>
        internal const double MIN_PITCH = -89, MAX_PITCH = 89;

        /// <summary>The closest a camera on a vessel comes to it, as a share of its body's radius.</summary>
        internal const double VESSEL_MIN_RADII = 0.08;

        /// <summary>The closest a camera on a body comes to its centre, in its radii.</summary>
        internal const double BODY_MIN_RADII = 1.2;

        private MapFocus _focus;

        /// <summary>What the camera turns round: the active vessel until a body or another vessel is chosen, and again after a vessel switch.</summary>
        internal MapFocus Focus
        {
            get
            {
                if (_focus == null || !_focus.Valid) _focus = MapFocus.Of(Vessel);
                return _focus;
            }
        }

        internal void FocusOn(CelestialBody body) => _focus = MapFocus.Of(body);
        internal void FocusOn(Vessel vessel) => _focus = MapFocus.Of(vessel);
        internal void FocusActive() => _focus = MapFocus.Of(Vessel);

        /// <summary>Focuses the body the active vessel is in the sphere of influence of.</summary>
        internal void FocusMainBody()
        {
            if (Vessel != null && Vessel.mainBody != null) FocusOn(Vessel.mainBody);
        }

        /// <summary>The target as something to focus on: a body, or the vessel of a target vessel or docking port; null with no target.</summary>
        internal MapFocus TargetFocus
        {
            get
            {
                ITargetable t = Core.Target.Target;
                if (t is CelestialBody b) return MapFocus.Of(b);
                Vessel v = t?.GetVessel();
                return v != null && v != Vessel ? MapFocus.Of(v) : null;
            }
        }

        internal bool HasTargetToFocus => TargetFocus != null;

        /// <summary>Focuses the target (<see cref="TargetFocus"/>), when there is one.</summary>
        internal void FocusTarget()
        {
            MapFocus f = TargetFocus;
            if (f != null) _focus = f;
        }

        /// <summary>The view follows <see cref="LookDown"/> each frame (a drag of the view turns it off).</summary>
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool keepLookingDown;

        /// <summary>Turns <see cref="keepLookingDown"/> off: the player turned the view, or asked for the home view.</summary>
        internal void StopLookingDown()
        {
            if (!keepLookingDown) return;
            keepLookingDown = false;
            Dirty = true;
        }

        /// <summary>Other vessels' orbits and icons in the window, whatever stock's map filter shows.</summary>
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool showOtherVessels = true;

        /// <summary>
        /// The orbit the look-down view is for: the focused vessel's; for a body, the active vessel's when it orbits that body, else the
        /// body's own (none for the Sun).
        /// </summary>
        internal Orbit LookDownOrbit
        {
            get
            {
                MapFocus f = Focus;
                if (f == null) return null;
                if (f.Vessel != null) return f.Vessel.orbit;
                if (Vessel != null && Vessel.mainBody == f.Body) return Vessel.orbit;
                return f.Body.orbit;
            }
        }

        /// <summary>
        /// The yaw and pitch (degrees) that look down on <see cref="LookDownOrbit"/>: the camera on its normal, from the plane's north side
        /// (<see cref="MapCamera.LookDown"/>). False with no orbit.
        /// </summary>
        internal bool LookDown(double currentYaw, out double yaw, out double pitch)
        {
            yaw = currentYaw;
            pitch = 0;
            Orbit o = LookDownOrbit;
            if (o == null || !Axes(Focus, out Vector3 north, out Vector3 e1, out Vector3 e2)) return false;
            Vector3d n = o.OrbitNormal();
            if (!MapCamera.LookDown(Vector3d.Dot(n, e1), Vector3d.Dot(n, e2), Vector3d.Dot(n, north), currentYaw, out yaw, out pitch)) return false;
            // an orbit in the equator's plane: as near straight down as the view goes
            pitch = Math.Max(MIN_PITCH, Math.Min(MAX_PITCH, pitch));
            return true;
        }

        /// <summary>
        /// The zoom that frames the vessel's trajectory and flight plan as the window draws them, round the focus, for a picture of
        /// <paramref name="aspect"/> (width over height); within the zoom's range. NaN when nothing is drawn.
        /// </summary>
        internal double FitZoom(double aspect)
        {
            MapFocus f = Focus;
            if (f == null) return double.NaN;
            double radius = 0;
            foreach (MapPath p in _scene.Paths)
            {
                if (p.Kind != MapPathKind.Patch && p.Kind != MapPathKind.Plan) continue;
                for (int i = 0; i < p.Count; i++) radius = Math.Max(radius, p.Points[i].magnitude);
            }

            if (radius <= 0) return double.NaN;
            ZoomRange(f, out double min, out double max);
            double zoom = MapCamera.FitDistance(radius, FIELD_OF_VIEW, aspect) / HomeDistance(f);
            return Math.Max(min, Math.Min(max, zoom));
        }

        public override void OnStart(PartModule.StartState state)
        {
            base.OnStart(state);
            GameEvents.onVesselChange.Add(OnVesselChange);
        }

        public override void OnDestroy()
        {
            GameEvents.onVesselChange.Remove(OnVesselChange);
            base.OnDestroy();
        }

        private void OnVesselChange(Vessel v) => _focus = MapFocus.Of(v);

        /// <summary>The camera's distance from the focus at zoom 1, in scaled units: <see cref="HOME_RADII"/> radii of its reference body.</summary>
        internal double HomeDistance(MapFocus f)
        {
            CelestialBody b = f?.ReferenceBody;
            return b == null ? 1 : b.Radius * HOME_RADII * ScaledSpace.InverseScaleFactor;
        }

        /// <summary>
        /// The zoom's range for a focus, as factors of <see cref="HomeDistance"/>: from <see cref="BODY_MIN_RADII"/> radii of a body's centre
        /// (<see cref="VESSEL_MIN_RADII"/> of its body's radius from a vessel) out to twice the farthest orbit round the Sun.
        /// </summary>
        internal void ZoomRange(MapFocus f, out double min, out double max)
        {
            double home = HomeDistance(f);
            CelestialBody b = f?.ReferenceBody;
            double radius = b == null ? 1 : b.Radius * ScaledSpace.InverseScaleFactor;
            min = (f?.Body != null ? BODY_MIN_RADII * radius : VESSEL_MIN_RADII * radius) / home;
            double edge = 0;
            foreach (CelestialBody c in FlightGlobals.Bodies)
                if (c != null && c.orbit != null && c.referenceBody != null && c.referenceBody == Planetarium.fetch?.Sun)
                    edge = Math.Max(edge, c.orbit.ApR);
            max = Math.Max(min * 2, 2 * edge * ScaledSpace.InverseScaleFactor / home);
        }

        /// <summary>
        /// The camera's place for a view of a focus, from the focus (scaled units; the window's frame is centred on the focus), and its
        /// rotation (north up): yaw in degrees round the reference body's north from the direction of the Sun (so the home view shows the lit
        /// face), pitch above its equator, at <see cref="HomeDistance"/> times the zoom. False without a focus.
        /// </summary>
        internal bool CameraPosition(double yaw, double pitch, double zoom, MapFocus f, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!Axes(f, out Vector3 north, out Vector3 e1, out Vector3 e2)) return false;
            double y = yaw * UtilMath.Deg2Rad, p = pitch * UtilMath.Deg2Rad;
            Vector3 dir = (float)Math.Cos(p) * ((float)Math.Cos(y) * e1 + (float)Math.Sin(y) * e2) + (float)Math.Sin(p) * north;
            position = dir * (float)(HomeDistance(f) * zoom);
            rotation = Quaternion.LookRotation(-position, north);
            return true;
        }

        /// <summary>
        /// The axes the view's yaw and pitch are measured in, for a focus: its reference body's north, the direction of the Sun in its
        /// equator's plane (yaw 0), and yaw 90.
        /// </summary>
        private static bool Axes(MapFocus f, out Vector3 north, out Vector3 e1, out Vector3 e2)
        {
            north = e1 = e2 = Vector3.zero;
            CelestialBody b = f?.ReferenceBody;
            if (b == null) return false;
            north = b.transform.up;
            CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            Vector3 toSun = sun != null && sun != b ? sun.scaledBody.transform.position - b.scaledBody.transform.position : (Vector3)Planetarium.right;
            e1 = Vector3.ProjectOnPlane(toSun, north);
            if (e1.sqrMagnitude < 1e-12f) e1 = Vector3.ProjectOnPlane((Vector3)Planetarium.right, north);
            e1.Normalize();
            e2 = Vector3.Cross(north, e1);
            return true;
        }

        /// <summary>How long (seconds) a scene is kept at most: the bodies move, and a still signature doesn't show it.</summary>
        internal const float SCENE_MAX_AGE = 1f;

        private readonly MapScene _scene     = new MapScene();
        private readonly MapShape _built     = new MapShape(64);
        private readonly MapShape _now       = new MapShape(64);
        private readonly MapDrawings _drawings = new MapDrawings();
        private          float    _builtAt   = float.NegativeInfinity;

        /// <summary>What the window draws, as last built (<see cref="UpdateScene"/>).</summary>
        internal MapScene Scene => _scene;

        /// <summary>How many times the scene was built (for the in-game test).</summary>
        internal int SceneBuilds { get; private set; }

        /// <summary>Why the scene was last built: the signature's first changed value, or -1 for its age or a forced build (for the in-game test).</summary>
        internal int LastChange { get; private set; } = -1;

        /// <summary>
        /// Builds the scene again when its signature changed (a patch, the flight plan, the focus, the target, the bodies shown at
        /// <paramref name="cameraDistance"/>, scaled units from the focus, or MechJeb's map drawings), when it is <see cref="SCENE_MAX_AGE"/> old, or when
        /// <paramref name="force"/>. True when it was built.
        /// </summary>
        internal bool UpdateScene(double cameraDistance, bool force = false)
        {
            Vessel v = Vessel;
            MapFocus f = Focus;
            if (v == null || f == null) return false;
            ITargetable target = Core.Target.Target;
            _scene.Signature(_now, v, target, f, cameraDistance, showOtherVessels, Core.MapDrawingsRevision);
            float t = Time.unscaledTime;
            bool same = _now.Same(_built);
            if (!force && same && t - _builtAt < SCENE_MAX_AGE) return false;
            LastChange = same ? -1 : _now.FirstDifference(_built);
            _built.CopyFrom(_now);
            _builtAt = t;
            Core.CollectMapDrawings(_drawings);
            _scene.Build(v, target, f, _drawings);
            SceneBuilds++;
            return true;
        }

        /// <summary>
        /// Moves the drawings' lines from the vessel onto it, each frame between builds, the focus at <paramref name="focusNow"/> (scaled
        /// space). True when there is such a line.
        /// </summary>
        internal bool FollowVessel(Vector3d focusNow) => _scene.FollowVessel(focusNow);

        /// <summary>The biome under a point's icon (its read-out), or "" with no biome map.</summary>
        internal string PointBiome(MapMarker m) =>
            m.Surface != null && !double.IsNaN(m.Latitude) ? m.Surface.GetExperimentBiomeSafe(m.Latitude, m.Longitude) : "";

        // the frame the window last rendered, and the pointer over its picture then (a ray in scaled space), as the view reports them
        private int  _renderedFrame = int.MinValue;
        private bool _pointerOver;
        private Ray  _pointerRay;

        /// <summary>
        /// The view's report at each render: the pointer is over the picture (<paramref name="over"/>, with nothing in front of it) along
        /// <paramref name="scaledRay"/>, the window's camera's ray through it in scaled space.
        /// </summary>
        internal void Rendered(bool over, Ray scaledRay)
        {
            _renderedFrame = Time.frameCount;
            _pointerOver   = over;
            _pointerRay    = scaledRay;
        }

        /// <summary>The window is shown: open, and its picture rendered in the last two frames (not hidden with the UI, F2).</summary>
        internal bool Shown => Enabled && Time.frameCount - _renderedFrame <= 2;

        /// <summary>The ray (scaled space) through the point under the pointer, while the pointer is over the shown window's picture.</summary>
        internal bool PickRay(out Ray scaledRay)
        {
            scaledRay = _pointerRay;
            return Shown && _pointerOver;
        }

        /// <summary>A position is being picked on the map (the target controller's pick): the icons leave the clicks to the picture.</summary>
        internal bool Picking => Core.Target.pickingPositionTarget;

        /// <summary>A click on the picture (not on an icon) along <paramref name="scaledRay"/>: it ends a pick there.</summary>
        internal void MapClicked(Ray scaledRay) => Core.Target.PickInMapWindow(scaledRay);

        /// <summary>
        /// How long (seconds) after a click on an icon a second click makes it a double-click: uGUI's (PointerInputModule counts a click
        /// within 0.3 s of the last as the next of a series).
        /// </summary>
        internal const float DOUBLE_CLICK_TIME = 0.3f;

        // the target a click on an icon asked for, set once the double-click time has passed with no second click; the last click on an
        // icon, which a second one within the time makes a double-click
        private ITargetable _pendingTarget;
        private float       _pendingAt;
        private object      _lastClicked;
        private float       _lastClickAt = float.NegativeInfinity;

        /// <summary>
        /// A click on an icon: a node's opens the Node Editor on it; a body's or another vessel's makes it the target once
        /// <see cref="DOUBLE_CLICK_TIME"/> has passed with no second click (a double-click only focuses: <see cref="MarkerDoubleClicked"/>).
        /// The vessel's own icon, the main body and its parents are never targeted (stock's OrbitTargeter drops such a target).
        /// </summary>
        internal void MarkerClicked(MapMarker mk)
        {
            if (mk == null) return;
            if (mk.Kind == MapMarkerKind.Node)
            {
                EditNode(mk.Source as ManeuverNode);
                return;
            }

            if (mk.Kind != MapMarkerKind.Body && mk.Kind != MapMarkerKind.Vessel) return;
            float now = Time.unscaledTime;
            bool second = ReferenceEquals(mk.Source, _lastClicked) && now - _lastClickAt < DOUBLE_CLICK_TIME;
            _lastClicked = mk.Source;
            _lastClickAt = now;
            // the second click of a double-click: the first click's target is dropped
            if (second)
            {
                _pendingTarget = null;
                return;
            }

            if (!(mk.Source is ITargetable t) || !CanTarget(t)) return;
            _pendingTarget = t;
            _pendingAt     = now;
        }

        /// <summary>A double-click on a body's or vessel's icon: it focuses it, and the click before it targets nothing.</summary>
        internal void MarkerDoubleClicked(MapMarker mk)
        {
            if (mk == null) return;
            _pendingTarget = null;
            // a click of the same series that comes after this one is its second click too
            _lastClicked = mk.Source;
            _lastClickAt = Time.unscaledTime;
            if (mk.Source is CelestialBody b) FocusOn(b);
            else if (mk.Source is Vessel v) FocusOn(v);
        }

        // not the vessel itself, nor its main body or one of that body's parents
        private bool CanTarget(ITargetable t)
        {
            if (t is Vessel v) return v != Vessel;
            if (t is CelestialBody b)
            {
                CelestialBody main = Vessel != null ? Vessel.mainBody : null;
                return main == null || (b != main && !main.HasParent(b));
            }

            return true;
        }

        public override void OnUpdate()
        {
            if (_pendingTarget == null || Time.unscaledTime - _pendingAt < DOUBLE_CLICK_TIME) return;
            ITargetable t = _pendingTarget;
            _pendingTarget = null;
            // a vessel destroyed in the meantime isn't null to the interface
            if (t is UnityEngine.Object o && o == null) return;
            if (CanTarget(t)) Core.Target.Set(t);
        }

        /// <summary>Opens the Node Editor on <paramref name="n"/> (a node icon's click).</summary>
        internal void EditNode(ManeuverNode n)
        {
            if (n == null) return;
            MechJebModuleNodeEditor editor = Core.GetComputerModule<MechJebModuleNodeEditor>();
            if (editor == null) return;
            editor.Enabled = true;
            editor.SelectNode(n);
        }

        [UsedImplicitly]
        public override string GetName() => Localizer.Format("#MechJeb_MapWindow_title"); //Map

        public override string IconName() => "Map Window";
    }
}
