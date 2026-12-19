using System.Collections.Generic;
using UnityEngine;

namespace MuMech.UI.Map
{
    /// <summary>
    /// MechJeb's map drawings (<see cref="MechJebCore.CollectMapDrawings"/>) on the stock map, made by the UI host in flight. While the stock
    /// map is shown: their orbits and lines as Vectrosity lines (<see cref="MapLines"/>) for <see cref="PlanetariumCamera"/>'s camera, on
    /// stock's orbit-line layer with its materials, drawn as stock draws its orbits (<c>Draw3D</c> or flat as
    /// <see cref="MapView.Draw3DLines"/> says, each frame before that camera culls); their points as MechJeb's GL markers
    /// (<see cref="GLUtils.DrawMapViewGroundMarker"/>) after it renders, of the waypoints the selected one only. The drawings are collected and built again only when the core's
    /// <see cref="MechJebCore.MapDrawingsRevision"/> (or a surface line's turn) changes. Hidden with the UI (F2), as the post-draw queue's
    /// drawings are. Its lines (drawing lines, which <see cref="MapLines.Hide"/> destroys) are destroyed when the map closes, the active
    /// vessel or its MechJeb changes, a scene change is requested and with the host; a source turned off loses its line at the next build.
    /// </summary>
    public sealed class StockMapDrawings : MonoBehaviour
    {
        /// <summary>Stock's layer for its map lines (OrbitRendererBase's layerMask).</summary>
        internal const int LAYER = 31;

        /// <summary>The landing and picking markers' triangles turned by this (degrees), as their modules drew them.</summary>
        internal const double LANDING_MARKER_ROTATION = 60;

        readonly MapScene    scene    = new MapScene();
        readonly MapShape    built    = new MapShape(16);
        readonly MapShape    now      = new MapShape(16);
        readonly MapDrawings drawings = new MapDrawings();
        MapLines             lines;
        MechJebCore          core;
        bool                 drawing, leaving, hasBuild;

        /// <summary>The lines (for the in-game test).</summary>
        internal MapLines Lines => lines;

        /// <summary>The drawings as last built (for the in-game test).</summary>
        internal MapScene Scene => scene;

        /// <summary>The drawings as last collected: their points are the markers drawn (for the in-game test).</summary>
        internal MapDrawings Drawings => drawings;

        /// <summary>How many times the drawings were collected and built (for the in-game test).</summary>
        internal int Builds { get; private set; }

        /// <summary>Whether the lines and points are drawn this frame.</summary>
        internal bool Drawing => drawing;

        void Awake()
        {
            lines = new MapLines(LAYER);
            Camera.onPreCull += OnPreCull;
            Camera.onPostRender += OnPostRender;
            GameEvents.onGameSceneLoadRequested.Add(OnSceneLoadRequested);
            GameEvents.onVesselChange.Add(OnVesselChange);
        }

        void OnDestroy()
        {
            Camera.onPreCull -= OnPreCull;
            Camera.onPostRender -= OnPostRender;
            GameEvents.onGameSceneLoadRequested.Remove(OnSceneLoadRequested);
            GameEvents.onVesselChange.Remove(OnVesselChange);
            lines?.Destroy();
            lines = null;
        }

        // nothing more is drawn once the scene is left: its lines are destroyed now
        void OnSceneLoadRequested(GameScenes s)
        {
            leaving = true;
            Stop();
        }

        void OnVesselChange(Vessel v) => Stop();

        void Stop()
        {
            drawing = false;
            hasBuild = false;
            lines?.Hide();
        }

        // the active vessel's master MechJeb, when the stock map shows its drawings
        MechJebCore Shown()
        {
            if (leaving || !MapView.MapIsEnabled || !FlightGlobals.ready) return null;
            Vessel v = FlightGlobals.ActiveVessel;
            MechJebCore c = v != null ? v.GetMasterMechJeb() : null;
            return c != null && c.ShowGui ? c : null;
        }

        // the map closed (or the UI hidden): the stock map's camera may not cull again to see it
        void LateUpdate()
        {
            if (drawing && Shown() == null) Stop();
        }

        void OnPreCull(Camera cam)
        {
            if (lines == null || cam != PlanetariumCamera.Camera) return;
            MechJebCore c = Shown();
            if (!ReferenceEquals(c, core))
            {
                Stop();
                core = c;
            }

            if (c == null)
            {
                if (drawing) Stop();
                return;
            }

            Vessel v = c.vessel;
            Vector3d focus = ScaledSpace.LocalToScaledSpace(v.mainBody.position);
            // read each frame: the sources do their upkeep in it
            scene.DrawingsSignature(now, c.MapDrawingsRevision);
            if (!hasBuild || !now.Same(built))
            {
                built.CopyFrom(now);
                hasBuild = true;
                c.CollectMapDrawings(drawings);
                scene.BuildDrawings(v, focus, drawings);
                Builds++;
            }

            drawing = true;
            // the lines move with the vessel's body (their points are round it), are drawn again each frame as stock's orbits are, the line
            // from the vessel starting where it is now
            scene.FollowVessel(focus);
            lines.Draw(cam, scene, true, (Vector3)focus, false, MapView.Draw3DLines);
        }

        /// <summary>The markers drawn at the last render of the stock map, by kind (for the in-game test).</summary>
        internal readonly Dictionary<MapPointKind, int> PointsDrawn = new Dictionary<MapPointKind, int>();

        void OnPostRender(Camera cam)
        {
            if (!drawing || cam != PlanetariumCamera.Camera) return;
            PointsDrawn.Clear();
            for (int i = 0; i < drawings.Points.Count; i++)
            {
                MapDrawingPoint p = drawings.Points[i];
                // the waypoints but the selected one are the Map window's only: a route's triangles would crowd the stock map
                if (p.Kind == MapPointKind.Waypoint) continue;
                if (p.Body == null || double.IsNaN(p.Latitude) || double.IsNaN(p.Longitude)) continue;
                GLUtils.DrawMapViewGroundMarker(p.Body, p.Latitude, p.Longitude, p.Color, MarkerRotation(p.Kind), MarkerRadius(p));
                PointsDrawn.TryGetValue(p.Kind, out int n);
                PointsDrawn[p.Kind] = n + 1;
            }
        }

        /// <summary>A waypoint's marker radius, a share of its body's radius (the others take GLUtils' default, a fifteenth).</summary>
        internal const double WAYPOINT_MARKER_RADIUS = 0.01;

        /// <summary>The selected waypoint's marker turns this fast (degrees a second).</summary>
        internal const double SELECTED_WAYPOINT_SPIN = 6;

        // each kind as its module drew it: the landing and picking markers turned 60°, the selected waypoint's turning
        static double MarkerRotation(MapPointKind k)
        {
            switch (k)
            {
                case MapPointKind.Landing:
                case MapPointKind.Picking:
                    return LANDING_MARKER_ROTATION;
                case MapPointKind.SelectedWaypoint:
                    return Time.unscaledTime * SELECTED_WAYPOINT_SPIN % 360;
                default:
                    return 0;
            }
        }

        static double MarkerRadius(MapDrawingPoint p) =>
            p.Kind == MapPointKind.SelectedWaypoint ? p.Body.Radius * WAYPOINT_MARKER_RADIUS : 0;
    }
}
