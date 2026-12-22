using System.Collections.Generic;
using UnityEngine;

namespace MuMech
{
    /// <summary>What a map point is.</summary>
    internal enum MapPointKind { Landing, Hoverslam, PositionTarget, Picking, Waypoint, SelectedWaypoint }

    /// <summary>A line on a body.</summary>
    internal sealed class MapDrawingLine
    {
        public CelestialBody Body;

        /// <summary>Relative to the body's centre, in world axes, now.</summary>
        public readonly List<Vector3d> Points = new List<Vector3d>();

        public Color  Color;
        public object Source;
    }

    /// <summary>An orbit, sampled by the map that draws it.</summary>
    internal sealed class MapDrawingOrbit
    {
        public Orbit  Orbit;
        public Color  Color;
        public bool   Dashed;
        public object Source;
    }

    /// <summary>A point on a body's surface.</summary>
    internal sealed class MapDrawingPoint
    {
        public CelestialBody Body;
        public double        Latitude, Longitude;
        public MapPointKind  Kind;
        public Color         Color;

        /// <summary>When the vessel gets there; NaN if unknown.</summary>
        public double UT;

        public object Source;
    }

    /// <summary>
    /// What MechJeb's modules draw on the map this frame. A module registers a method with <see cref="MechJebCore.AddMapDrawing"/>; each map
    /// that is shown calls it once a frame, and it adds what it shows now with <see cref="Line"/>, <see cref="Orbit"/> and
    /// <see cref="Point"/>. The objects are pooled: a frame allocates nothing once the pools have grown.
    /// </summary>
    internal sealed class MapDrawings
    {
        public readonly List<MapDrawingLine>  Lines  = new List<MapDrawingLine>();
        public readonly List<MapDrawingOrbit> Orbits = new List<MapDrawingOrbit>();
        public readonly List<MapDrawingPoint> Points = new List<MapDrawingPoint>();

        private readonly List<MapDrawingLine>  _linePool  = new List<MapDrawingLine>();
        private readonly List<MapDrawingOrbit> _orbitPool = new List<MapDrawingOrbit>();
        private readonly List<MapDrawingPoint> _pointPool = new List<MapDrawingPoint>();

        /// <summary>The module drawing now, set by the core: each drawing keeps it (the in-game test tells them apart by it).</summary>
        internal object Source;

        public void Clear()
        {
            Lines.Clear();
            Orbits.Clear();
            Points.Clear();
        }

        /// <summary>Adds a line round <paramref name="body"/>: its points, to fill, are relative to the body's centre, in world axes, now.</summary>
        public List<Vector3d> Line(CelestialBody body, Color color)
        {
            MapDrawingLine l = Next(Lines, _linePool);
            l.Body   = body;
            l.Color  = color;
            l.Source = Source;
            l.Points.Clear();
            return l.Points;
        }

        /// <summary>Adds an orbit, drawn whole (an open one out to its body's sphere of influence).</summary>
        public void Orbit(Orbit orbit, Color color, bool dashed = false)
        {
            MapDrawingOrbit o = Next(Orbits, _orbitPool);
            o.Orbit  = orbit;
            o.Color  = color;
            o.Dashed = dashed;
            o.Source = Source;
        }

        /// <summary>Adds a point on <paramref name="body"/>'s surface; <paramref name="ut"/> is when the vessel gets there, if known.</summary>
        public void Point(CelestialBody body, double latitude, double longitude, MapPointKind kind, Color color, double ut = double.NaN)
        {
            MapDrawingPoint p = Next(Points, _pointPool);
            p.Body      = body;
            p.Latitude  = latitude;
            p.Longitude = longitude;
            p.Kind      = kind;
            p.Color     = color;
            p.UT        = ut;
            p.Source    = Source;
        }

        private static T Next<T>(List<T> used, List<T> pool) where T : new()
        {
            int i = used.Count;
            if (i == pool.Count) pool.Add(new T());
            T t = pool[i];
            used.Add(t);
            return t;
        }
    }
}
