using System.Collections.Generic;
using MechJebLib.Control;
using MechJebLibBindings;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public static class GLUtils
    {
        private static Material _materialInternal;

        private static Material _material =>
            _materialInternal ?? (_materialInternal = new Material(Shader.Find("Legacy Shaders/Particles/Additive")));

        public static void DrawMapViewGroundMarker(CelestialBody body, double latitude, double longitude, Color c, double rotation = 0,
            double radius = 0) =>
            DrawGroundMarker(body, latitude, longitude, c, true, rotation, radius);

        public static void DrawGroundMarker(CelestialBody body, double latitude, double longitude, Color c, bool map, double rotation = 0,
            double radius = 0)
        {
            Vector3d up = body.GetSurfaceNVector(latitude, longitude);
            // a body without terrain (Jool, the Sun) has none: the marker sits on its radius
            double height = body.pqsController == null
                ? body.Radius
                : body.pqsController.GetSurfaceHeight(QuaternionD.AngleAxis(longitude, Vector3d.down) *
                    QuaternionD.AngleAxis(latitude, Vector3d.forward) * Vector3d.right);
            if (height < body.Radius) { height = body.Radius; }

            Vector3d center = body.position + height * up;

            Vector3d camPos = map
                ? ScaledSpace.ScaledToLocalSpace(PlanetariumCamera.Camera.transform.position)
                : (Vector3d)FlightCamera.fetch.mainCamera.transform.position;

            if (IsOccluded(center, body, camPos)) return;

            Vector3d north = Vector3d.Exclude(up, body.transform.up).normalized;

            if (radius <= 0) { radius = map ? body.Radius / 15 : 5; }

            if (!map)
            {
                Vector3 centerPoint = FlightCamera.fetch.mainCamera.WorldToViewportPoint(center);
                if (centerPoint.z < 0)
                    return;
            }

            GLTriangle(
                center,
                center + radius * (QuaternionD.AngleAxis(rotation - 10, up) * north),
                center + radius * (QuaternionD.AngleAxis(rotation + 10, up) * north)
              , c, map);

            GLTriangle(
                center,
                center + radius * (QuaternionD.AngleAxis(rotation + 110, up) * north),
                center + radius * (QuaternionD.AngleAxis(rotation + 130, up) * north)
              , c, map);

            GLTriangle(
                center,
                center + radius * (QuaternionD.AngleAxis(rotation - 110, up) * north),
                center + radius * (QuaternionD.AngleAxis(rotation - 130, up) * north)
              , c, map);
        }

        private static void GLTriangle(Vector3d worldVertices1, Vector3d worldVertices2, Vector3d worldVertices3, Color c, bool map)
        {
            GL.PushMatrix();
            _material.SetPass(0);
            GL.LoadOrtho();
            GL.Begin(GL.TRIANGLES);
            GL.Color(c);
            GLVertex(worldVertices1, map);
            GLVertex(worldVertices2, map);
            GLVertex(worldVertices3, map);
            GL.End();
            GL.PopMatrix();
        }

        private static void GLVertex(Vector3d worldPosition, bool map = false)
        {
            Vector3 screenPoint =
                map
                    ? PlanetariumCamera.Camera.WorldToViewportPoint(ScaledSpace.LocalToScaledSpace(worldPosition))
                    : FlightCamera.fetch.mainCamera.WorldToViewportPoint(worldPosition);
            GL.Vertex3(screenPoint.x, screenPoint.y, 0);
        }

        // An edge in the flight camera's viewport, for GL.LINES in LoadOrtho. Drawn only when both ends are in front of the camera: a
        // point behind it comes out mirrored, and its edge would cross the screen.
        private static void GLViewportLine(Vector3d worldPosition1, Vector3d worldPosition2)
        {
            Camera camera = FlightCamera.fetch.mainCamera;
            Vector3 viewportPoint1 = camera.WorldToViewportPoint(worldPosition1);
            Vector3 viewportPoint2 = camera.WorldToViewportPoint(worldPosition2);
            if (viewportPoint1.z <= 0 || viewportPoint2.z <= 0)
                return;

            GL.Vertex3(viewportPoint1.x, viewportPoint1.y, 0);
            GL.Vertex3(viewportPoint2.x, viewportPoint2.y, 0);
        }

        private static Vector3 ScreenPoint(Vector3d worldPosition, bool map) =>
            map
                ? PlanetariumCamera.Camera.WorldToScreenPoint(ScaledSpace.LocalToScaledSpace(worldPosition))
                : FlightCamera.fetch.mainCamera.WorldToScreenPoint(worldPosition);

        // The screen points of a segment, the part behind the camera cut off just in front of its near plane; false when all of it is
        // behind. A segment with one end behind the camera was dropped whole: a path of long segments (a landing trajectory, a few
        // km apart while coasting) vanished as soon as the camera looked away from where it goes.
        private static bool ScreenSegment(Vector3d worldPosition1, Vector3d worldPosition2, bool map, out Vector3 screenPoint1,
            out Vector3 screenPoint2)
        {
            screenPoint1 = ScreenPoint(worldPosition1, map);
            screenPoint2 = ScreenPoint(worldPosition2, map);
            // WorldToScreenPoint's z is the depth along the camera's forward, linear in the position
            float near = 2 * (map ? PlanetariumCamera.Camera.nearClipPlane : FlightCamera.fetch.mainCamera.nearClipPlane);
            if (screenPoint1.z < near && screenPoint2.z < near)
                return false;
            if (screenPoint1.z < near)
                screenPoint1 = Clip(worldPosition1, worldPosition2, screenPoint1.z, screenPoint2.z);
            else if (screenPoint2.z < near)
                screenPoint2 = Clip(worldPosition2, worldPosition1, screenPoint2.z, screenPoint1.z);
            return true;

            // the screen point where the segment from the end behind the camera to the one in front crosses the near plane
            Vector3 Clip(Vector3d behind, Vector3d front, float zBehind, float zFront) =>
                ScreenPoint(behind + (front - behind) * ((near - zBehind) / (zFront - zBehind)), map);
        }

        private static void GLPixelLine(Vector3d worldPosition1, Vector3d worldPosition2, bool map)
        {
            if (ScreenSegment(worldPosition1, worldPosition2, map, out Vector3 screenPoint1, out Vector3 screenPoint2))
            {
                GL.Vertex3(screenPoint1.x, screenPoint1.y, 0);
                GL.Vertex3(screenPoint2.x, screenPoint2.y, 0);
            }
        }

        // An edge as a quad width pixels wide, for GL.QUADS in LoadPixelMatrix: GL.LINES are always 1 px
        private static void GLPixelQuad(Vector3d worldPosition1, Vector3d worldPosition2, float width, bool map)
        {
            if (!ScreenSegment(worldPosition1, worldPosition2, map, out Vector3 screenPoint1, out Vector3 screenPoint2))
                return;

            var along = new Vector2(screenPoint2.x - screenPoint1.x, screenPoint2.y - screenPoint1.y);
            if (along.sqrMagnitude < 1e-6f)
                return;

            Vector2 side = 0.5f * width * new Vector2(-along.y, along.x).normalized;
            GL.Vertex3(screenPoint1.x + side.x, screenPoint1.y + side.y, 0);
            GL.Vertex3(screenPoint2.x + side.x, screenPoint2.y + side.y, 0);
            GL.Vertex3(screenPoint2.x - side.x, screenPoint2.y - side.y, 0);
            GL.Vertex3(screenPoint1.x - side.x, screenPoint1.y - side.y, 0);
        }

        //Tests if byBody occludes worldPosition, from the perspective of the planetarium camera
        // https://cesiumjs.org/2013/04/25/Horizon-culling/
        private static bool IsOccluded(Vector3d worldPosition, CelestialBody byBody, Vector3d camPos)
        {
            Vector3d vc = (byBody.position - camPos) / (byBody.Radius - 100);
            Vector3d vt = (worldPosition - camPos) / (byBody.Radius - 100);

            double vtVc = Vector3d.Dot(vt, vc);

            // In front of the horizon plane
            if (vtVc < vc.sqrMagnitude - 1) return false;

            return vtVc * vtVc / vt.sqrMagnitude > vc.sqrMagnitude - 1;
        }

        //If dashed = false, draws 0-1-2-3-4-5...
        //If dashed = true, draws 0-1 2-3 4-5...
        //A width (in pixels) draws each edge as a quad that wide; 0 draws 1 px lines.
        public static void DrawPath(CelestialBody mainBody, List<Vector3d> points, Color c, bool map, bool dashed = false, float width = 0)
        {
            GL.PushMatrix();
            _material.SetPass(0);
            GL.LoadPixelMatrix();
            GL.Begin(width > 0 ? GL.QUADS : GL.LINES);
            GL.Color(c);

            Vector3d camPos = map
                ? ScaledSpace.ScaledToLocalSpace(PlanetariumCamera.Camera.transform.position)
                : (Vector3d)FlightCamera.fetch.mainCamera.transform.position;

            int step = dashed ? 2 : 1;
            for (int i = 0; i < points.Count - 1; i += step)
            {
                if (!IsOccluded(points[i], mainBody, camPos) && !IsOccluded(points[i + 1], mainBody, camPos))
                {
                    if (width > 0)
                        GLPixelQuad(points[i], points[i + 1], width, map);
                    else
                        GLPixelLine(points[i], points[i + 1], map);
                }
            }

            GL.End();
            GL.PopMatrix();
        }

        // Each box of a shape, whose origin and axes are given in the world.
        public static void DrawShape(VesselShape shape, Vector3d origin, Quaternion rotation, Color c)
        {
            GL.PushMatrix();
            _material.SetPass(0);
            GL.LoadOrtho();
            GL.Begin(GL.LINES);
            GL.Color(c);

            for (int i = 0; i < shape.Count; i++)
            {
                Vector3d min = shape.Min(i).ToVector3d();
                Vector3d max = shape.Max(i).ToVector3d();
                for (int corner = 0; corner < 8; corner++)
                    for (int axis = 1; axis <= 4; axis *= 2)
                    {
                        // once each: an edge joins a corner to the one with this axis's bit set
                        if ((corner & axis) != 0)
                            continue;

                        GLViewportLine(origin + rotation * Corner(min, max, corner), origin + rotation * Corner(min, max, corner | axis));
                    }
            }

            GL.End();
            GL.PopMatrix();
        }

        private static Vector3d Corner(Vector3d min, Vector3d max, int corner) =>
            new Vector3d((corner & 1) == 0 ? min.x : max.x, (corner & 2) == 0 ? min.y : max.y, (corner & 4) == 0 ? min.z : max.z);

        public static void DrawBoundingBox(CelestialBody mainBody, Vessel vessel, MechJebModuleDockingAutopilot.Box3d box, Color c)
        {
            //Vector3d origin = vessel.GetWorldPos3D() - vessel.GetTransform().rotation * box.center ;
            //Vector3d origin = vessel.GetTransform().TransformPoint(box.center);
            Transform transform;
            Vector3d origin = (transform = vessel.transform).TransformPoint(box.center);

            Quaternion rotation = transform.rotation;

            Vector3d a1 = origin + rotation * new Vector3d(+box.size.x, +box.size.y, +box.size.z);
            Vector3d a2 = origin + rotation * new Vector3d(+box.size.x, -box.size.y, +box.size.z);
            Vector3d a3 = origin + rotation * new Vector3d(-box.size.x, -box.size.y, +box.size.z);
            Vector3d a4 = origin + rotation * new Vector3d(-box.size.x, +box.size.y, +box.size.z);

            Vector3d b1 = origin + rotation * new Vector3d(+box.size.x, +box.size.y, -box.size.z);
            Vector3d b2 = origin + rotation * new Vector3d(+box.size.x, -box.size.y, -box.size.z);
            Vector3d b3 = origin + rotation * new Vector3d(-box.size.x, -box.size.y, -box.size.z);
            Vector3d b4 = origin + rotation * new Vector3d(-box.size.x, +box.size.y, -box.size.z);

            GL.PushMatrix();
            _material.SetPass(0);
            GL.LoadOrtho();
            GL.Begin(GL.LINES);
            GL.Color(c);

            GLViewportLine(a1, a2);
            GLViewportLine(a2, a3);
            GLViewportLine(a3, a4);
            GLViewportLine(a4, a1);
            GLViewportLine(b1, b2);
            GLViewportLine(b2, b3);
            GLViewportLine(b3, b4);
            GLViewportLine(b4, b1);
            GLViewportLine(a1, b1);
            GLViewportLine(a2, b2);
            GLViewportLine(a3, b3);
            GLViewportLine(a4, b4);

            GL.End();
            GL.PopMatrix();
        }

        private static readonly List<Vector3d> _points = new List<Vector3d>();

        // dashed: every other degree of the orbit (DrawPath's dashes), for an orbit that is a preview rather than the flight plan
        public static void DrawOrbit(Orbit o, Color c, bool dashed = false)
        {
            _points.Clear();

            if (o.eccentricity < 1)
            {
                //elliptical orbits:
                for (int trueAnomaly = 0; trueAnomaly < 360; trueAnomaly += 1)
                {
                    _points.Add(o.WorldPositionAtUT(o.TimeOfTrueAnomaly(Deg2Rad(trueAnomaly), 0)));
                }

                _points.Add(_points[0]); //close the loop
            }
            else
            {
                //hyperbolic orbits:
                for (int meanAnomaly = -1000; meanAnomaly <= 1000; meanAnomaly += 5)
                {
                    _points.Add(o.WorldPositionAtUT(o.UTAtMeanAnomaly(meanAnomaly * UtilMath.Deg2Rad, 0)));
                }
            }

            DrawPath(o.referenceBody, _points, c, true, dashed);
        }
    }
}
