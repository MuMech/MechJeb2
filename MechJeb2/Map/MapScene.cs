using System;
using System.Collections.Generic;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    /// <summary>What a path of the Map window is.</summary>
    internal enum MapPathKind { Patch, Plan, Body, Target, Vessel, Soi, Drawing }

    /// <summary>
    /// One line of the Map window, in scaled space as it is when the scene is built, from the scene's <see cref="MapScene.Origin"/>: a patch of the vessel's trajectory or flight plan, a
    /// body's orbit, a target's or another vessel's orbit, a sphere of influence (a ring of <see cref="Radius"/> round <see cref="Center"/>),
    /// or one of MechJeb's map drawings (<see cref="MapDrawings"/>). Its arrays are kept and grown, never shrunk: <see cref="Count"/> points
    /// are used.
    /// </summary>
    internal sealed class MapPath
    {
        public MapPathKind Kind;

        /// <summary>
        /// The <see cref="Orbit"/> of a patch, the <see cref="CelestialBody"/> of a body's orbit or ring, the <see cref="Vessel"/>, the
        /// module that gave a drawing (its <see cref="MapDrawingOrbit.Source"/>).
        /// </summary>
        public object Source;

        public Vector3[] Points = new Vector3[0];
        public int Count;

        /// <summary>One colour per point (a patch's fade), or <see cref="ColorCount"/> 1 for one colour.</summary>
        public Color[] Colors = new Color[1];

        public int ColorCount;

        /// <summary>Drawn dotted (the flight plan), and a closed loop (an orbit drawn whole).</summary>
        public bool Dotted, Loop;

        /// <summary>A drawing's line whose first point is the vessel, moved each frame (<see cref="MapScene.FollowVessel"/>).</summary>
        public bool FromVessel;

        /// <summary>A patch, drawn as stock's spline through its samples, each in its colour; else an orbit's points in one colour, or a ring.</summary>
        public bool Spline;

        /// <summary>Where the orbit line's texture starts (stock's eccentric-anomaly offset).</summary>
        public float TextureOffset;

        /// <summary>A ring's centre and radius (scaled units).</summary>
        public Vector3 Center;

        public float Radius;

        /// <summary>A patch's start, end, periapsis, apoapsis and its body's place, as stock's frame puts them.</summary>
        public Vector3 Start, End, Pe, Ap, BodyPos;

        public void Ensure(int points, int colors)
        {
            if (Points.Length < points) Points = new Vector3[points];
            if (Colors.Length < colors) Colors = new Color[colors];
            Count      = points;
            ColorCount = colors;
        }
    }

    /// <summary>
    /// What the Map window draws over scaled space, worked out from the game as the stock map does: the vessel's patches and flight plan in
    /// stock's frames (<see cref="MapPatches"/>), the orbits of the bodies stock would show for the camera's distance, and the spheres of
    /// influence of the patches' bodies and the focus's moons. <see cref="Signature"/> is the cheap part, run each frame; <see cref="Build"/>
    /// runs when the signature changes. No allocation once its paths have grown to the scene's size.
    /// </summary>
    internal sealed class MapScene
    {
        /// <summary>The paths, bodies' orbits first, then the patches, then the rings.</summary>
        public readonly List<MapPath> Paths = new List<MapPath>();

        private readonly List<MapPath>      _pool    = new List<MapPath>();
        private readonly List<CelestialBody> _bodies = new List<CelestialBody>();
        private readonly List<CelestialBody> _rings  = new List<CelestialBody>();
        private readonly List<Vessel>       _vessels = new List<Vessel>();
        private readonly MapPatches         _patches = new MapPatches();
        private readonly Vector3d[]         _orbit   = new Vector3d[BODY_POINTS];

        /// <summary>Points on a body's orbit (stock's OrbitRendererBase: every 2° of eccentric anomaly), and one more to close it.</summary>
        internal const int BODY_POINTS = 180;

        /// <summary>Points on a sphere of influence's ring.</summary>
        internal const int RING_SEGMENTS = 96;

        /// <summary>A path to fill, from the pool.</summary>
        internal MapPath Next(MapPathKind kind, object source)
        {
            int i = Paths.Count;
            if (i == _pool.Count) _pool.Add(new MapPath());
            MapPath p = _pool[i];
            p.Kind   = kind;
            p.Source = source;
            p.Dotted = p.Loop = p.Spline = p.FromVessel = false;
            p.TextureOffset = 0;
            Paths.Add(p);
            return p;
        }

        /// <summary>
        /// The numbers the scene is made from, into <paramref name="into"/>: the focus, the target, each active patch's elements, span, body and
        /// end (the current patch's start left out: the solver moves it every few frames without changing the line), and the bodies shown at
        /// this camera distance (scaled units from the focus), the other vessels shown, and last MechJeb's map drawings' revision
        /// (<see cref="MechJebCore.MapDrawingsRevision"/>) with the turn of each body the drawings' surface lines lie on.
        /// </summary>
        public void Signature(MapShape into, Vessel v, ITargetable target, MapFocus focus, double cameraDistance, bool otherVessels = true,
            int drawingsRevision = 0)
        {
            into.Clear();
            into.Add(focus.Body != null ? focus.Body.flightGlobalsIndex : -1 - (double)focus.Vessel.persistentId);
            into.Add(target is CelestialBody tb ? tb.flightGlobalsIndex : target is Vessel tv ? -1 - (double)tv.persistentId : -1e12);
            // below a body's inverse-rotation altitude the world turns with it, and every orbit's points with the world: under warp, by
            // pixels between two age rebuilds
            if (Planetarium.fetch != null) into.Add(Planetarium.InverseRotAngle, FRAME_TOLERANCE);
            PatchedConicSolver solver = v.patchedConicSolver;
            if (solver != null)
            {
                AddPatches(into, solver.patches);
                AddPatches(into, solver.flightPlan);
            }

            if (target is Vessel tgt && tgt.patchedConicSolver != null)
            {
                AddPatches(into, tgt.patchedConicSolver.patches);
                AddPatches(into, tgt.patchedConicSolver.flightPlan);
            }

            PickBodies(focus.ReferenceBody, target as CelestialBody, cameraDistance);
            into.Add(_bodies.Count);
            foreach (CelestialBody b in _bodies) into.Add(b.flightGlobalsIndex);
            // the other vessels' orbits and icons, unless the window hides them
            if (otherVessels) PickVessels(v, target as Vessel, focus.ReferenceBody, cameraDistance);
            else _vessels.Clear();
            into.Add(_vessels.Count);
            foreach (Vessel o in _vessels) into.Add(o.persistentId);
            AddDrawingsSignature(into, drawingsRevision);
        }

        /// <summary>
        /// The numbers the drawings alone are made from (the stock map's, <see cref="BuildDrawings"/>), into <paramref name="into"/>: the
        /// world's turn below the inverse-rotation altitude, the drawings' revision and the turn of each body their surface lines lie on.
        /// </summary>
        public void DrawingsSignature(MapShape into, int drawingsRevision)
        {
            into.Clear();
            if (Planetarium.fetch != null) into.Add(Planetarium.InverseRotAngle, FRAME_TOLERANCE);
            AddDrawingsSignature(into, drawingsRevision);
        }

        private void AddDrawingsSignature(MapShape into, int drawingsRevision)
        {
            // a revision is a hash: any change of it counts, however small against its size
            into.Add(drawingsRevision, 0.5);
            // the drawings' lines over a body's surface turn with it: each such body's turn since UT 0 (a fixed epoch, so a build doesn't
            // move the value it is compared with), with the world's tolerance
            double now = Planetarium.GetUniversalTime();
            into.Add(_surfaceBodies.Count);
            foreach (CelestialBody b in _surfaceBodies) into.Add(MapDrawingMath.SurfaceTurn(b.rotationPeriod, 0, now), FRAME_TOLERANCE);
        }

        // the bodies of the last build's surface lines
        private readonly List<CelestialBody> _surfaceBodies = new List<CelestialBody>();

        // the vessel the last build was for: a line from the vessel starts at it
        private Vessel _builtFor;

        /// <summary>
        /// How far a patch may move before it is built again: its semi-major axis by this share, its normal's and eccentricity vector's
        /// components by this much (1e-4 rad: well under a pixel), its start and end by this many seconds.
        /// </summary>
        internal const double SIZE_TOLERANCE = 1e-5, DIRECTION_TOLERANCE = 1e-4, TIME_TOLERANCE = 0.5;

        /// <summary>The world's turn (degrees) that rebuilds the scene: 0.02° moves a point 300 px from the focus by 0.1 px.</summary>
        internal const double FRAME_TOLERANCE = 0.02;

        private static void AddPatches(MapShape into, List<Orbit> list)
        {
            into.Add(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                Orbit o = list[i];
                if (!o.activePatch) continue;
                // the plane and the shape as vectors: the angles (LAN, argument of periapsis) swing wildly on a near-equatorial or
                // near-circular orbit while the line doesn't move
                // tolerances well under a pixel at any zoom that shows the patch, but above the jitter a flyby amplifies from the physics
                Vector3d n = o.GetOrbitNormal().normalized, e = o.eccVec;
                into.Add(o.semiMajorAxis, Math.Abs(o.semiMajorAxis) * SIZE_TOLERANCE);
                into.Add(n.x, DIRECTION_TOLERANCE);
                into.Add(n.y, DIRECTION_TOLERANCE);
                into.Add(n.z, DIRECTION_TOLERANCE);
                into.Add(e.x, DIRECTION_TOLERANCE);
                into.Add(e.y, DIRECTION_TOLERANCE);
                into.Add(e.z, DIRECTION_TOLERANCE);
                // the first patch of both lists is the vessel's current one: its start is now, moved by the solver every few frames
                into.Add(i == 0 ? 0 : o.StartUT, TIME_TOLERANCE);
                // a final patch's end is its start plus a period: it moves with the start and says nothing more
                into.Add(o.patchEndTransition == Orbit.PatchTransitionType.FINAL ? 0 : o.EndUT, TIME_TOLERANCE);
                into.Add(o.referenceBody.flightGlobalsIndex);
                into.Add((int)o.patchEndTransition);
            }
        }

        // stock's fade rule (OrbitRendererBase.SplineOpacityUpdate), without the fade: shown while the camera's distance is between the
        // renderer's two ratios of the orbit's size (its semi-major axis, or its body's radius for a landed vessel)
        private static bool InFadeRange(OrbitRendererBase r, double size, double cameraDistance)
        {
            double ratio = cameraDistance / (Math.Abs(size) * ScaledSpace.InverseScaleFactor);
            return ratio > r.lowerCamVsSmaRatio && ratio < r.upperCamVsSmaRatio;
        }

        // the bodies whose orbits stock's map shows: its IsRenderableOrbit rule for the focus and its fade rule; the focus and the target
        // always (stock draws a target's orbit whole: OrbitRenderer.isFocused)
        private void PickBodies(CelestialBody focus, CelestialBody target, double cameraDistance)
        {
            _bodies.Clear();
            CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                if (b == null || b == sun || b.orbit == null || b.orbitDriver == null || b.orbitDriver.Renderer == null) continue;
                if (b == target || b == focus) _bodies.Add(b);
                else if (b.orbitDriver.Renderer.IsRenderableOrbit(b.orbit, focus) && InFadeRange(b.orbitDriver.Renderer, b.orbit.semiMajorAxis, cameraDistance))
                    _bodies.Add(b);
            }
        }

        // the other vessels whose orbits stock's map shows (OrbitRenderer.GetActive): the map filter, no debris, a known orbit, its
        // IsRenderableOrbit rule for the focus and its fade rule; not the active vessel or the target, drawn as patches; closed orbits only
        private void PickVessels(Vessel active, Vessel target, CelestialBody focus, double cameraDistance)
        {
            _vessels.Clear();
            List<Vessel> all = FlightGlobals.Vessels;
            for (int i = 0; i < all.Count; i++)
            {
                Vessel o = all[i];
                if (o == null || o == active || o == target || o.orbit == null || o.orbitDriver == null) continue;
                OrbitRendererBase r = o.orbitDriver.Renderer;
                if (r == null || o.vesselType == VesselType.Debris || o.orbit.eccentricity >= 1) continue;
                if (!MapViewFiltering.CheckAgainstFilter(o) || r.discoveryInfo == null || !r.discoveryInfo.HaveKnowledgeAbout(DiscoveryLevels.StateVectors)) continue;
                if (!r.IsRenderableOrbit(o.orbit, focus)) continue;
                if (InFadeRange(r, o.LandedOrSplashed ? o.orbit.referenceBody.Radius : o.orbit.semiMajorAxis, cameraDistance)) _vessels.Add(o);
            }
        }

        /// <summary>
        /// The paths from the game now, for the bodies the last <see cref="Signature"/> picked, and <paramref name="drawings"/>' orbits and
        /// lines last, over the rest; its points as markers.
        /// </summary>
        public void Build(Vessel v, ITargetable target, MapFocus focus, MapDrawings drawings = null)
        {
            Paths.Clear();
            Origin = focus.At;
            CelestialBody focusBody = focus.ReferenceBody;
            CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;

            // the bodies' orbits first, then the other vessels', under the vessel's lines; a target in stock's target colour
            foreach (CelestialBody b in _bodies)
            {
                if (b == focusBody && b.referenceBody == sun && b != (target as CelestialBody)) continue;
                Loop(Next(MapPathKind.Body, b), b.orbit, b == (target as CelestialBody) ? XKCDColors.ElectricLime : b.orbitDriver.Renderer.orbitColor);
            }

            foreach (Vessel o in _vessels) Loop(Next(MapPathKind.Vessel, o), o.orbit, o.orbitDriver.Renderer.orbitColor);

            // a target vessel: its patches when stock gave it a solver (OrbitTargeter.SetTarget), else its orbit
            if (target is Vessel tv && tv != v && tv.orbit != null)
            {
                if (tv.patchedConicSolver != null) _patches.Build(this, tv, focusBody, true);
                else if (tv.orbit.eccentricity < 1) Loop(Next(MapPathKind.Target, tv), tv.orbit, XKCDColors.ElectricLime);
            }

            int firstPatch = Paths.Count;
            _patches.Build(this, v, focusBody);

            // rings: each patch's body where its patch puts it, then the focus's moons where they are now
            _rings.Clear();
            int lastPatch = Paths.Count;
            for (int i = firstPatch; i < lastPatch; i++)
            {
                MapPath p = Paths[i];
                CelestialBody b = ((Orbit)p.Source).referenceBody;
                if (b == sun || b == focusBody || _rings.Contains(b)) continue;
                _rings.Add(b);
                Ring(b, p.BodyPos, PATCH_RING_ALPHA);
            }

            if (focusBody != null)
                foreach (CelestialBody b in focusBody.orbitingBodies)
                {
                    if (_rings.Contains(b)) continue;
                    _rings.Add(b);
                    Ring(b, Rel(b.position), MOON_RING_ALPHA);
                }

            AddDrawings(v, drawings);
            BuildMarkers(v, target, firstPatch, lastPatch, drawings);
        }

        /// <summary>
        /// <paramref name="drawings"/>' orbits and lines alone, as <see cref="Build"/> adds them (the stock map's: its points stay
        /// <see cref="GLUtils"/> markers), for vessel <paramref name="v"/>, from <paramref name="focus"/> (scaled space, the scene's
        /// <see cref="Origin"/>); they move with it until the next build.
        /// </summary>
        public void BuildDrawings(Vessel v, Vector3d focus, MapDrawings drawings)
        {
            Paths.Clear();
            Markers.Clear();
            Origin = focus;
            AddDrawings(v, drawings);
        }

        private void AddDrawings(Vessel v, MapDrawings drawings)
        {
            _surfaceBodies.Clear();
            _builtFor = v;
            if (drawings == null) return;
            foreach (MapDrawingOrbit d in drawings.Orbits) DrawingOrbit(d);
            foreach (MapDrawingLine d in drawings.Lines) DrawingLine(d);
        }

        // a drawing's line: its points round its body where the body is now (they are as of now: collected right before the build), the
        // first one on the vessel for a line from it
        private void DrawingLine(MapDrawingLine d)
        {
            if (d.Body == null || d.Points.Count < 2) return;
            MapPath p = Next(MapPathKind.Drawing, d.Source);
            p.Dotted     = d.Dashed;
            p.FromVessel = d.FromVessel;
            p.Colors[0]  = d.Color;
            p.Ensure(d.Points.Count, 1);
            Vector3d center = d.Body.position;
            for (int i = 0; i < d.Points.Count; i++) p.Points[i] = Rel(center + d.Points[i]);
            if (d.FromVessel && _builtFor != null) p.Points[0] = Rel(_builtFor.CoMD);
            if (d.Frame == MapLineFrame.Surface && !_surfaceBodies.Contains(d.Body)) _surfaceBodies.Add(d.Body);
        }

        /// <summary>
        /// Moves the first point of each line from the vessel onto the vessel now, in the paths' frame (the lines move with the focus, at
        /// <paramref name="focusNow"/> in scaled space, so the point is the vessel's place from it). True when there is such a line, to draw again.
        /// </summary>
        public bool FollowVessel(Vector3d focusNow)
        {
            if (_builtFor == null) return false;
            bool any = false;
            var at = (Vector3)(ScaledSpace.LocalToScaledSpace(_builtFor.CoMD) - focusNow);
            foreach (MapPath p in Paths)
            {
                if (!p.FromVessel || p.Count == 0) continue;
                p.Points[0] = at;
                any = true;
            }

            return any;
        }

        /// <summary>The farthest a drawn hyperbolic orbit reaches round a body with no sphere of influence (the Sun), in its periapsis radii.</summary>
        internal const double OPEN_REACH_PE = 100;

        // a drawing's orbit: a closed one as a body's orbit (every 2° of eccentric anomaly, closed), an open one out to its body's sphere of
        // influence with as many points; in the drawing's colour and style
        private void DrawingOrbit(MapDrawingOrbit d)
        {
            Orbit o = d.Orbit;
            if (o == null || o.referenceBody == null || !(o.eccentricity >= 0) || o.eccentricity == 1 || double.IsNaN(o.semiMajorAxis)) return;
            MapPath p = Next(MapPathKind.Drawing, d.Source);
            p.Dotted = d.Dashed;
            p.Colors[0] = d.Color;
            double semiMinor = o.semiMinorAxis;
            if (o.eccentricity < 1)
            {
                p.Ensure(BODY_POINTS + 1, 1);
                p.Loop = true;
                double step = 2.0 * Math.PI / BODY_POINTS;
                for (int i = 0; i < BODY_POINTS; i++) p.Points[i] = Rel(o.getPositionFromEccAnomalyWithSemiMinorAxis(i * step, semiMinor));
                p.Points[BODY_POINTS] = p.Points[0];
                p.TextureOffset = EccTextureOffset(o);
                return;
            }

            // r = |a| (e cosh E - 1): the hyperbolic eccentric anomaly where it leaves the sphere of influence
            double soi = o.referenceBody.sphereOfInfluence;
            double reach = double.IsInfinity(soi) || double.IsNaN(soi) ? OPEN_REACH_PE * o.PeR : soi;
            double maxE = Acosh((reach / Math.Abs(o.semiMajorAxis) + 1) / o.eccentricity);
            p.Ensure(BODY_POINTS + 1, 1);
            for (int i = 0; i <= BODY_POINTS; i++)
            {
                double e = -maxE + 2 * maxE * i / BODY_POINTS;
                p.Points[i] = Rel(o.getPositionFromEccAnomalyWithSemiMinorAxis(e, semiMinor));
            }
        }

        private static double Acosh(double x) => x <= 1 ? 0 : Math.Log(x + Math.Sqrt(x * x - 1));

        /// <summary>
        /// Where the focus was (scaled space) when the scene was built: the paths' points and the markers' <see cref="MapMarker.Built"/> are
        /// from it, in doubles' precision however far it is from scaled space's origin, and they move with the focus until the next build.
        /// </summary>
        public Vector3d Origin;

        /// <summary>A point of local (world) space as a point of the scene: scaled, from <see cref="Origin"/>.</summary>
        internal Vector3 Rel(Vector3d world) => (Vector3)(ScaledSpace.LocalToScaledSpace(world) - Origin);

        /// <summary>
        /// Where <paramref name="m"/> is now, from the focus at <paramref name="focusNow"/> (scaled space): a body or vessel where it is this
        /// frame, a point of an orbit moved with the focus since the build.
        /// </summary>
        public Vector3 Now(MapMarker m, Vector3d focusNow)
        {
            switch (m.Kind)
            {
                case MapMarkerKind.Body:
                    return m.Body != null ? (Vector3)(ScaledSpace.LocalToScaledSpace(m.Body.position) - focusNow) : m.Built;
                case MapMarkerKind.Vessel:
                    return m.Source is Vessel v && v != null ? (Vector3)(ScaledSpace.LocalToScaledSpace(v.GetWorldPos3D()) - focusNow) : m.Built;
                case MapMarkerKind.Point:
                    return m.Surface != null
                        ? (Vector3)(ScaledSpace.LocalToScaledSpace(m.Surface.GetWorldSurfacePosition(m.Latitude, m.Longitude, m.SurfaceAltitude)) - focusNow)
                        : m.Built;
                default:
                    return m.Built;
            }
        }

        /// <summary>The icons, as the scene was last built: the vessel's patches' points and nodes, the target's, the bodies and vessels.</summary>
        public readonly List<MapMarker> Markers = new List<MapMarker>();

        private readonly List<MapMarker> _markerPool = new List<MapMarker>();

        private MapMarker Mark(MapMarkerKind kind, object source, Vector3 scaled, string agentName)
        {
            int i = Markers.Count;
            if (i == _markerPool.Count) _markerPool.Add(new MapMarker());
            MapMarker m = _markerPool[i];
            m.Kind      = kind;
            m.Source    = source;
            m.Scaled    = m.Built = scaled;
            m.Color     = Color.white;
            m.Altitude  = m.UT = double.NaN;
            m.Name      = null;
            m.Body      = null;
            m.Surface   = null;
            m.Latitude  = m.Longitude = m.SurfaceAltitude = double.NaN;
            m.AgentName = agentName;
            Markers.Add(m);
            return m;
        }

        // the stock map's icons: each patch's Pe and Ap within its span, its encounter or escape, each node; the target's AN, DN and closest
        // approach on the current orbit (MechJeb's times, as its info items give them); the bodies and vessels where they are now
        private void BuildMarkers(Vessel v, ITargetable target, int firstPatch, int lastPatch, MapDrawings drawings)
        {
            Markers.Clear();
            double now = Planetarium.GetUniversalTime();
            PatchedConicSolver solver = v.patchedConicSolver;
            int node = 0;
            for (int i = firstPatch; i < lastPatch; i++)
            {
                MapPath p = Paths[i];
                var o = (Orbit)p.Source;
                CelestialBody b = o.referenceBody;
                double from = Math.Max(now, o.StartUT);
                bool whole = o.eccentricity < 1 && o.patchEndTransition == Orbit.PatchTransitionType.FINAL;
                int n = i - firstPatch;
                if (o.PeR > b.Radius)
                {
                    double ut = o.NextPeriapsisTime(from);
                    if (whole || ut <= o.EndUT)
                    {
                        MapMarker m = Mark(MapMarkerKind.Periapsis, o, p.Pe, "icon.pe." + n);
                        m.Altitude = o.PeA;
                        m.UT       = ut;
                        m.Color    = p.Colors[p.ColorCount / 2];
                    }
                }

                if (o.eccentricity < 1 && o.ApR < b.sphereOfInfluence)
                {
                    double ut = o.NextApoapsisTime(from);
                    if (whole || ut <= o.EndUT)
                    {
                        MapMarker m = Mark(MapMarkerKind.Apoapsis, o, p.Ap, "icon.ap." + n);
                        m.Altitude = o.ApA;
                        m.UT       = ut;
                        m.Color    = p.Colors[p.ColorCount / 2];
                    }
                }

                if (o.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER || o.patchEndTransition == Orbit.PatchTransitionType.ESCAPE)
                {
                    bool encounter = o.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER;
                    MapMarker m = Mark(encounter ? MapMarkerKind.Encounter : MapMarkerKind.Escape, o, p.End,
                        (encounter ? "icon.encounter." : "icon.escape.") + n);
                    m.UT = o.EndUT;
                    m.Name = encounter && o.nextPatch != null && o.nextPatch.referenceBody != null ? o.nextPatch.referenceBody.displayName.LocalizeRemoveGender() : null;
                }

                // a node starts the plan's patch after it
                if (p.Kind == MapPathKind.Plan && o.patchStartTransition == Orbit.PatchTransitionType.MANEUVER && solver != null)
                    foreach (ManeuverNode mn in solver.maneuverNodes)
                        if (Math.Abs(mn.UT - o.StartUT) < 1e-3)
                        {
                            MapMarker m = Mark(MapMarkerKind.Node, mn, p.Start, "icon.node." + node++);
                            m.UT = mn.UT;
                            break;
                        }
            }

            Orbit current = v.orbit;
            Orbit tOrbit = target?.GetOrbit();
            if (current != null && tOrbit != null && tOrbit != current && tOrbit.referenceBody == current.referenceBody && !double.IsNaN(tOrbit.semiMajorAxis))
            {
                TargetMark(MapMarkerKind.AscendingNode, current, current.TimeOfAscendingNode(tOrbit, now), "icon.an");
                TargetMark(MapMarkerKind.DescendingNode, current, current.TimeOfDescendingNode(tOrbit, now), "icon.dn");
                TargetMark(MapMarkerKind.ClosestApproach, current, current.MinimumSeparationTime(tOrbit, now), "icon.approach");
            }

            foreach (CelestialBody b in FlightGlobals.Bodies)
            {
                if (b == null || b.scaledBody == null) continue;
                MapMarker m = Mark(MapMarkerKind.Body, b, Rel(b.position), "icon." + b.bodyName);
                m.Body  = b;
                m.Name  = b.displayName.LocalizeRemoveGender();
                m.Color = b.orbitDriver != null && b.orbitDriver.Renderer != null ? b.orbitDriver.Renderer.orbitColor : Color.white;
            }

            VesselMark(v);
            if (target is Vessel tv && tv != v) VesselMark(tv);
            foreach (Vessel o in _vessels) VesselMark(o);

            if (drawings != null)
                for (int i = 0; i < drawings.Points.Count; i++)
                {
                    // numbered within its kind, so a point's agent name doesn't depend on the others
                    int index = 0;
                    for (int j = 0; j < i; j++)
                        if (drawings.Points[j].Kind == drawings.Points[i].Kind)
                            index++;
                    PointMark(drawings.Points[i], index);
                }
        }

        // a drawing's point: on its body's ground (sea level over water), placed where the body has turned it each frame (Now)
        private void PointMark(MapDrawingPoint d, int index)
        {
            if (d.Body == null || double.IsNaN(d.Latitude) || double.IsNaN(d.Longitude)) return;
            double alt = d.Body.TerrainAltitude(d.Latitude, d.Longitude);
            MapMarker m = Mark(MapMarkerKind.Point, d.Source, Rel(d.Body.GetWorldSurfacePosition(d.Latitude, d.Longitude, alt)),
                PointAgentName(d.Kind) + "." + index);
            m.PointKind       = d.Kind;
            m.Surface         = d.Body;
            m.Latitude        = d.Latitude;
            m.Longitude       = d.Longitude;
            m.SurfaceAltitude = alt;
            m.Color           = d.Color;
            m.UT              = d.UT;
            m.Name            = PointName(d.Kind);
        }

        private static string PointAgentName(MapPointKind k)
        {
            switch (k)
            {
                case MapPointKind.Landing:          return "icon.landing";
                case MapPointKind.Hoverslam:        return "icon.hoverslam";
                case MapPointKind.PositionTarget:   return "icon.positiontarget";
                case MapPointKind.Picking:          return "icon.picking";
                case MapPointKind.Waypoint:         return "icon.waypoint";
                default:                            return "icon.selectedwaypoint";
            }
        }

        // the read-out's first line
        private static string PointName(MapPointKind k)
        {
            switch (k)
            {
                case MapPointKind.Landing:   return Localizer.Format("#MechJeb_NewUI_Map_LandingPoint");
                case MapPointKind.Hoverslam: return Localizer.Format("#MechJeb_NewUI_Map_HoverslamPoint");
                default:                     return null;
            }
        }

        // a point of the current orbit at a time: drawn in its body's frame now (PatchRendering's LOCAL_TO_BODIES for the current body)
        private void TargetMark(MapMarkerKind kind, Orbit o, double ut, string agentName)
        {
            if (double.IsNaN(ut) || double.IsInfinity(ut)) return;
            if (!(o.eccentricity < 1 && o.patchEndTransition == Orbit.PatchTransitionType.FINAL) && ut > o.EndUT) return;
            Vector3d world = o.referenceBody.position + o.getRelativePositionAtUT(ut).xzy;
            MapMarker m = Mark(kind, o, Rel(world), agentName);
            m.UT       = ut;
            m.Altitude = o.getRelativePositionAtUT(ut).magnitude - o.referenceBody.Radius;
            m.Color    = XKCDColors.ElectricLime;
        }

        private void VesselMark(Vessel o)
        {
            MapMarker m = Mark(MapMarkerKind.Vessel, o, Rel(o.GetWorldPos3D()), "icon.vessel." + o.vesselName);
            m.Name       = o.GetDisplayName().LocalizeRemoveGender();
            m.VesselType = o.vesselType;
            m.Altitude   = o.altitude;
        }

        /// <summary>A ring's opacity: a body the vessel's patches meet, and the focus's other moons, fainter.</summary>
        internal const float PATCH_RING_ALPHA = 0.35f, MOON_RING_ALPHA = 0.2f;

        private void Ring(CelestialBody b, Vector3 center, float alpha)
        {
            MapPath r = Next(MapPathKind.Soi, b);
            r.Ensure(0, 1);
            r.Center    = center;
            r.Radius    = (float)(b.sphereOfInfluence * ScaledSpace.InverseScaleFactor);
            r.Colors[0] = new Color(1f, 1f, 1f, alpha);
        }

        // OrbitRendererBase.UpdateSpline and DrawSpline, for a closed orbit: every 2° of eccentric anomaly, closed, in one colour
        private void Loop(MapPath p, Orbit o, Color c)
        {
            p.Ensure(BODY_POINTS + 1, 1);
            p.Loop = true;
            double semiMinor = o.semiMinorAxis, step = 2.0 * Math.PI / BODY_POINTS;
            for (int i = 0; i < BODY_POINTS; i++) _orbit[i] = o.getPositionFromEccAnomalyWithSemiMinorAxis(i * step, semiMinor);
            for (int i = 0; i < BODY_POINTS; i++) p.Points[i] = Rel(_orbit[i]);
            p.Points[BODY_POINTS] = p.Points[0];
            p.TextureOffset = EccTextureOffset(o);
            p.Colors[0] = new Color(c.r, c.g, c.b, 1f);
        }

        /// <summary>Where an orbit line's texture starts: stock's (OrbitRendererBase) eccentric-anomaly offset.</summary>
        internal static float EccTextureOffset(Orbit o)
        {
            double num = 0.01745329238474369 - UtilMath.TwoPI;
            double ecc = (o.eccentricAnomaly - num) % UtilMath.TwoPI / UtilMath.TwoPI;
            return 1f - (float)ecc * MapView.GetEccOffset((float)ecc, (float)o.eccentricity, 4f);
        }
    }
}
