using System.Collections.Generic;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    /// A module that draws on the map: it hands over its lines, orbits and points as data (<see cref="MapDrawings"/>), and each map draws
    /// them. Registered with its core (<see cref="MechJebCore.AddMapDrawing"/>) while it may have something to show.
    /// </summary>
    internal interface IMapDrawingSource
    {
        /// <summary>
        /// Changes whenever what <see cref="Collect"/> gives changes: a map collects again only then (or when its scene is rebuilt for another
        /// reason). A shown map reads it once a frame, also with the stock map closed, so a source may do its upkeep here (the preview
        /// computes in it); it should allocate nothing between such computations.
        /// </summary>
        int Revision { get; }

        /// <summary>Adds what to draw now to <paramref name="into"/>: a map calls it right before it builds, so lines are given as of now.</summary>
        void Collect(MapDrawings into);
    }

    /// <summary>The frame a map line's points turn with: fixed axes, as an orbit; or its body's surface, turning with it.</summary>
    internal enum MapLineFrame { Inertial, Surface }

    /// <summary>What a map point is.</summary>
    internal enum MapPointKind { Landing, Hoverslam, PositionTarget, Picking, Waypoint, SelectedWaypoint }

    /// <summary>A line on a body.</summary>
    internal sealed class MapDrawingLine
    {
        public CelestialBody Body;

        /// <summary>
        /// Relative to the body's centre, in world axes, as of <see cref="AtUT"/> (the time of <see cref="IMapDrawingSource.Collect"/>). A
        /// <see cref="MapLineFrame.Surface"/> line is collected again whenever its body has turned past the map's tolerance.
        /// </summary>
        public readonly List<Vector3d> Points = new List<Vector3d>();

        public double AtUT;
        public MapLineFrame Frame;
        public Color Color;
        public bool Dashed;

        /// <summary>Point 0 is the vessel, updated each frame.</summary>
        public bool FromVessel;

        public object Source;
    }

    /// <summary>An orbit, sampled by the map that draws it.</summary>
    internal sealed class MapDrawingOrbit
    {
        public Orbit Orbit;
        public Color Color;
        public bool Dashed;
        public object Source;
    }

    /// <summary>A point on a body's surface.</summary>
    internal sealed class MapDrawingPoint
    {
        public CelestialBody Body;
        public double Latitude, Longitude;
        public MapPointKind Kind;
        public Color Color;

        /// <summary>When the vessel gets there; NaN if unknown.</summary>
        public double UT;

        public object Source;
    }

    /// <summary>
    /// What MechJeb's modules draw on the map now, collected from their <see cref="IMapDrawingSource"/>s. Its three lists are pooled:
    /// <see cref="Clear"/> keeps the objects, and <see cref="NextLine"/>, <see cref="NextOrbit"/> and <see cref="NextPoint"/> reuse them, so a
    /// collection allocates nothing once the pools have grown.
    /// </summary>
    internal sealed class MapDrawings
    {
        public readonly List<MapDrawingLine>  Lines  = new List<MapDrawingLine>();
        public readonly List<MapDrawingOrbit> Orbits = new List<MapDrawingOrbit>();
        public readonly List<MapDrawingPoint> Points = new List<MapDrawingPoint>();

        private readonly List<MapDrawingLine>  _linePool  = new List<MapDrawingLine>();
        private readonly List<MapDrawingOrbit> _orbitPool = new List<MapDrawingOrbit>();
        private readonly List<MapDrawingPoint> _pointPool = new List<MapDrawingPoint>();

        public void Clear()
        {
            Lines.Clear();
            Orbits.Clear();
            Points.Clear();
        }

        /// <summary>A line to fill (its points cleared), added to <see cref="Lines"/>.</summary>
        public MapDrawingLine NextLine()
        {
            MapDrawingLine l = Next(Lines, _linePool);
            l.Points.Clear();
            l.Body       = null;
            l.AtUT       = 0;
            l.Frame      = MapLineFrame.Inertial;
            l.Color      = Color.white;
            l.Dashed     = l.FromVessel = false;
            l.Source     = null;
            return l;
        }

        /// <summary>An orbit to fill, added to <see cref="Orbits"/>.</summary>
        public MapDrawingOrbit NextOrbit()
        {
            MapDrawingOrbit o = Next(Orbits, _orbitPool);
            o.Orbit  = null;
            o.Color  = Color.white;
            o.Dashed = false;
            o.Source = null;
            return o;
        }

        /// <summary>A point to fill, added to <see cref="Points"/>.</summary>
        public MapDrawingPoint NextPoint()
        {
            MapDrawingPoint p = Next(Points, _pointPool);
            p.Body     = null;
            p.Latitude = p.Longitude = 0;
            p.Kind     = MapPointKind.Landing;
            p.Color    = Color.white;
            p.UT       = double.NaN;
            p.Source   = null;
            return p;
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
