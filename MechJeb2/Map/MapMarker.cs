using UnityEngine;

namespace MuMech
{
    /// <summary>What a Map window icon marks.</summary>
    internal enum MapMarkerKind
    {
        Periapsis, Apoapsis, AscendingNode, DescendingNode, Encounter, Escape, Impact, Node, ClosestApproach, Vessel, Body,

        /// <summary>A point of MechJeb's map drawings on a body's surface (<see cref="MapDrawingPoint"/>), of <see cref="MapMarker.PointKind"/>.</summary>
        Point
    }

    /// <summary>
    /// One icon of the Map window, as the scene was built: where it is in scaled space, what it marks (a <see cref="ManeuverNode"/>,
    /// <see cref="Vessel"/>, <see cref="CelestialBody"/> or <see cref="Orbit"/>), and what its read-out says. Kept in a pool and filled again.
    /// </summary>
    internal sealed class MapMarker
    {
        public MapMarkerKind Kind;
        public object        Source;

        /// <summary>
        /// Where it is in scaled space: as the scene was built, from its <see cref="MapScene.Origin"/> (<see cref="Built"/>), then this frame
        /// from the focus, in the window camera's frame, once the icons have placed it (<see cref="Scaled"/>).
        /// </summary>
        public Vector3 Scaled, Built;
        public Color         Color;

        /// <summary>The altitude over the body (m), NaN when none; the time it marks (UT), NaN when none.</summary>
        public double Altitude, UT;

        /// <summary>A body's or vessel's name, else null.</summary>
        public string Name;

        /// <summary>The body whose sphere the icon sits at the centre of (it doesn't hide its own icon), else null.</summary>
        public CelestialBody Body;

        /// <summary>For a vessel's icon.</summary>
        public VesselType VesselType;

        /// <summary>The icon's name for agents: the same in every language, unique in the scene.</summary>
        public string AgentName;

        /// <summary>
        /// A <see cref="MapMarkerKind.Point"/>'s kind, and where it is: on <see cref="Surface"/> at this latitude and longitude (degrees), this
        /// high over sea level (m), turning with it. <see cref="Body"/> stays null, so its body hides it from behind.
        /// </summary>
        public MapPointKind PointKind;

        /// <summary>Its number among the points of its kind.</summary>
        public int PointIndex;

        public CelestialBody Surface;
        public double Latitude, Longitude, SurfaceAltitude;

        /// <summary>The stock map's sprite index for this marker (KSP.UI.Screens.Mapview.MapNode.GetIconIndex); -1 for a point (none of stock's).</summary>
        public int SpriteIndex
        {
            get
            {
                switch (Kind)
                {
                    case MapMarkerKind.Point:           return -1;
                    case MapMarkerKind.Periapsis:       return 17;
                    case MapMarkerKind.Apoapsis:        return 2;
                    case MapMarkerKind.AscendingNode:   return 1;
                    case MapMarkerKind.DescendingNode:  return 8;
                    case MapMarkerKind.Encounter:       return 9;
                    case MapMarkerKind.Escape:          return 10;
                    case MapMarkerKind.Impact:          return 12;
                    case MapMarkerKind.Node:            return 15;
                    case MapMarkerKind.ClosestApproach: return 3;
                    case MapMarkerKind.Body:            return 6;
                    default:                            return VesselIndex(VesselType);
                }
            }
        }

        // MapNode.GetIconIndex for a vessel's type
        internal static int VesselIndex(VesselType t)
        {
            switch (t)
            {
                case VesselType.Debris:                    return 7;
                case VesselType.SpaceObject:               return 21;
                case VesselType.Probe:                     return 18;
                case VesselType.Relay:                     return 24;
                case VesselType.Rover:                     return 19;
                case VesselType.Lander:                    return 14;
                case VesselType.Ship:                      return 20;
                case VesselType.Plane:                     return 23;
                case VesselType.Station:                   return 0;
                case VesselType.Base:                      return 5;
                case VesselType.EVA:                       return 13;
                case VesselType.Flag:                      return 11;
                case VesselType.DeployedScienceController: return 28;
                case VesselType.DeployedGroundPart:        return 29;
                default:                                   return 22;
            }
        }
    }
}
