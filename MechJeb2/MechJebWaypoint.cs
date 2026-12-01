extern alias JetBrainsAnnotations;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public class MechJebWaypoint
    {
        private const float DEFAULT_RADIUS = 5;
        public double Latitude;
        public double Longitude;
        public double Altitude;
        public Vector3d Position;
        public float Radius;

        [UsedImplicitly]
        public string Name;

        public readonly Vessel Target;
        public float MinSpeed;
        public float MaxSpeed;
        public bool Quicksave;

        // The PQS height query is the costly part of Update: it is cached, and asked again when the spot changes or when the
        // vessel's distance to the waypoint has halved or doubled since the last query. The distance check is there because the
        // height is not the same seen from far and near: PQSMod_FlattenArea and PQSMod_MapDecal (KSC, launch sites, anomalies)
        // only apply when their quad is active.
        private const double TERRAIN_REFRESH_MIN_DIST = 500;
        private CelestialBody _terrainBody;
        private double _terrainLat = double.NaN;
        private double _terrainLon = double.NaN;
        private double _terrainDist = double.NaN;
        private double _terrainAlt;

        public CelestialBody Body => Target != null ? Target.mainBody : FlightGlobals.ActiveVessel.mainBody;

        public MechJebWaypoint(double latitude, double longitude, float radius = DEFAULT_RADIUS, string name = "", float minSpeed = 0,
            float maxSpeed = 0)
        {
            Latitude = latitude;
            Longitude = longitude;
            Radius = radius;
            Name = name ?? "";
            MinSpeed = minSpeed;
            MaxSpeed = maxSpeed;
            Update();
        }

        public MechJebWaypoint(Vector3d position, float radius = DEFAULT_RADIUS, string name = "", float minSpeed = 0, float maxSpeed = 0)
        {
            Latitude = Body.GetLatitude(position);
            Longitude = Body.GetLongitude(position);
            Radius = radius;
            Name = name ?? "";
            MinSpeed = minSpeed;
            MaxSpeed = maxSpeed;
            Update();
        }

        public MechJebWaypoint(Vessel target, float radius = DEFAULT_RADIUS, string name = "", float minSpeed = 0, float maxSpeed = 0)
        {
            Target = target;
            Radius = radius;
            Name = name ?? "";
            MinSpeed = minSpeed;
            MaxSpeed = maxSpeed;
            Update();
        }

        /// <summary>A copy that shares nothing with the original, for the saved routes.</summary>
        public MechJebWaypoint Clone() => new MechJebWaypoint(this);

        private MechJebWaypoint(MechJebWaypoint other)
        {
            Latitude = other.Latitude;
            Longitude = other.Longitude;
            Altitude = other.Altitude;
            Position = other.Position;
            Radius = other.Radius;
            Name = other.Name;
            Target = other.Target;
            MinSpeed = other.MinSpeed;
            MaxSpeed = other.MaxSpeed;
            Quicksave = other.Quicksave;
        }

        public MechJebWaypoint(ConfigNode node)
        {
            // ConfigNode.AddValue writes numbers with the invariant culture, so they are read back with it
            if (node.HasValue("Latitude"))
            {
                double.TryParse(node.GetValue("Latitude"), NumberStyles.Float, CultureInfo.InvariantCulture, out Latitude);
            }

            if (node.HasValue("Longitude"))
            {
                double.TryParse(node.GetValue("Longitude"), NumberStyles.Float, CultureInfo.InvariantCulture, out Longitude);
            }

            Target = node.HasValue("Target") ? FlightGlobals.Vessels.Find(v => v.id.ToString() == node.GetValue("Target")) : null;
            if (node.HasValue("Radius")) { float.TryParse(node.GetValue("Radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out Radius); }
            else { Radius = DEFAULT_RADIUS; }

            Name = node.HasValue("Name") ? node.GetValue("Name") : "";
            if (node.HasValue("MinSpeed")) { float.TryParse(node.GetValue("MinSpeed"), NumberStyles.Float, CultureInfo.InvariantCulture, out MinSpeed); }

            if (node.HasValue("MaxSpeed")) { float.TryParse(node.GetValue("MaxSpeed"), NumberStyles.Float, CultureInfo.InvariantCulture, out MaxSpeed); }

            if (node.HasValue("Quicksave")) { bool.TryParse(node.GetValue("Quicksave"), out Quicksave); }

            Update();
        }

        public ConfigNode ToConfigNode()
        {
            var cn = new ConfigNode("Waypoint");
            if (!(Target is null))
            {
                cn.AddValue("Target", Target.id);
            }

            if (Name != "") { cn.AddValue("Name", MuUtils.SanitizeConfigText(Name)); }

            cn.AddValue("Latitude", Latitude);
            cn.AddValue("Longitude", Longitude);
            cn.AddValue("Radius", Radius);
            cn.AddValue("MinSpeed", MinSpeed);
            cn.AddValue("MaxSpeed", MaxSpeed);
            cn.AddValue("Quicksave", Quicksave);
            return cn;
        }

        public string GetNameWithCoords() => (Name != "" ? Name : Target is null ? "Waypoint" : Target.vesselName) + " - " +
            Coordinates.ToStringDMS(Latitude, Longitude);

        //				((Latitude >= 0 ? "N " : "S ") + Math.Abs(Math.Round(Latitude, 3)) + ", " + (Longitude >= 0 ? "E " : "W ") + Math.Abs(Math.Round(Longitude, 3)));
        public void Update()
        {
            if (Target is null)
            {
                CelestialBody body = Body;
                bool spotChanged = body != _terrainBody || Latitude != _terrainLat || Longitude != _terrainLon;

                // the world position still changes every tick (body rotation, floating origin), only the height is cached
                Position = body.GetWorldSurfacePosition(Latitude, Longitude, _terrainAlt);
                double dist = Math.Max(Vector3d.Distance(Position, FlightGlobals.ActiveVessel.CoM), TERRAIN_REFRESH_MIN_DIST);
                if (spotChanged || dist < 0.5 * _terrainDist || dist > 2 * _terrainDist)
                {
                    _terrainAlt = body.TerrainAltitude(Latitude, Longitude);
                    _terrainBody = body;
                    _terrainLat = Latitude;
                    _terrainLon = Longitude;
                    Position = body.GetWorldSurfacePosition(Latitude, Longitude, _terrainAlt);
                    _terrainDist = Math.Max(Vector3d.Distance(Position, FlightGlobals.ActiveVessel.CoM), TERRAIN_REFRESH_MIN_DIST);
                }

                if (Vector3d.Distance(Position, FlightGlobals.ActiveVessel.CoM) < 200)
                {
                    Vector3d dir = (Position - Body.position).normalized;
                    Vector3d rayPos = Body.position + dir * (Body.Radius + 50000);
                    dir = (Body.position - rayPos).normalized;
                    bool raycast = Physics.Raycast(rayPos, dir, out RaycastHit hit, (float)Body.Radius, 1 << 15, QueryTriggerInteraction.Ignore);
                    if (raycast)
                    {
                        dir = hit.point - Body.position;
                        Position = Body.position + dir.normalized * (dir.magnitude + 0.5);
                        //						Latitude = Body.GetLatitude(Position);
                        //						Longitude = Body.GetLongitude(Position);
                    }
                }
            }
            else
            {
                Position = Target.CoM;
                Latitude = Body.GetLatitude(Position);
                Longitude = Body.GetLongitude(Position);
            }

            if (MinSpeed > 0 && MaxSpeed > 0 && MinSpeed > MaxSpeed)
                MinSpeed = MaxSpeed;
        }
    }

    public class MechJebWaypointRoute : List<MechJebWaypoint>
    {
        public readonly string Name;

        public CelestialBody Body { get; }

        public string Mode { get; }

        private string _stats;

        public string Stats
        {
            get
            {
                UpdateStats(); // recalculation of the stats all the time are fine according to Majiir and Fractal_UK :3
                return _stats;
            }
        }

        public ConfigNode ToConfigNode()
        {
            var cn = new ConfigNode("Waypoints");
            cn.AddValue("Name", MuUtils.SanitizeConfigText(Name));
            cn.AddValue("Body", Body.bodyName);
            cn.AddValue("Mode", Mode);
            ForEach(wp => cn.AddNode(wp.ToConfigNode()));
            return cn;
        }

        // the length along the surface of the route's own body: the waypoints' positions are placed on the active vessel's body,
        // which is another one for a saved route of another body
        private void UpdateStats()
        {
            double distance = 0;
            double radius = Body != null ? Body.Radius : 0;
            for (int i = 1; i < Count; i++)
                distance += radius * CentralAngle(this[i - 1].Latitude, this[i - 1].Longitude, this[i].Latitude, this[i].Longitude);

            _stats = $"{Count} waypoints over {distance.ToSI()}m";
        }

        // the angle in radians between two points given in degrees, by the haversine formula
        private static double CentralAngle(double lat1, double lon1, double lat2, double lon2)
        {
            double phi1 = Deg2Rad(lat1), phi2 = Deg2Rad(lat2);
            double sinDPhi = Math.Sin((phi2 - phi1) / 2);
            double sinDLambda = Math.Sin(Deg2Rad(lon2 - lon1) / 2);
            double h = sinDPhi * sinDPhi + Math.Cos(phi1) * Math.Cos(phi2) * sinDLambda * sinDLambda;
            return 2 * SafeAsin(Math.Sqrt(Clamp(h, 0, 1)));
        }

        public MechJebWaypointRoute(string name = "", CelestialBody body = null, string mode = "Rover")
        {
            Name = MuUtils.SanitizeConfigText(name);
            Body = body != null ? body : FlightGlobals.currentMainBody;
            Mode = mode;
        }

        public MechJebWaypointRoute(ConfigNode node)
        {
            // feed this "Waypoints" nodes, just not the local ones of a ship
            if (node == null) { return; }

            Name = node.HasValue("Name") ? node.GetValue("Name") : "";
            Body = node.HasValue("Body") ? FlightGlobals.Bodies.Find(b => b.bodyName == node.GetValue("Body")) : null;
            Mode = node.HasValue("Mode") ? node.GetValue("Mode") : "Rover";
            if (node.HasNode("Waypoint"))
            {
                foreach (ConfigNode cn in node.GetNodes("Waypoint"))
                {
                    Add(new MechJebWaypoint(cn));
                }
            }
        }
    }

    /// <summary>
    ///     The saved waypoint routes, mechjeb_routes.cfg: one list for the game, read again on each rover controller's load and
    ///     written on each change.
    /// </summary>
    public static class MechJebWaypointRoutes
    {
        private const string FILE_NAME = "mechjeb_routes.cfg";

        private static readonly List<MechJebWaypointRoute> _routes = new List<MechJebWaypointRoute>();

        // routes of a body that is not installed any more, kept as read so that saving does not drop them
        private static readonly List<ConfigNode> _unresolved = new List<ConfigNode>();

        /// <summary>Bumped whenever the routes change, so a view knows when to rebuild its list.</summary>
        public static int Version { get; private set; }

        /// <summary>
        ///     The routes of a body and mode, sorted by body and name. Routes store the mode as "Rover" (the file and constructor
        ///     default) while the enum name became "ROVER" in d04257e8, so the mode compares without case.
        /// </summary>
        public static List<MechJebWaypointRoute> For(CelestialBody body, string mode) => _routes.FindAll(r => Matches(r, body, mode));

        private static bool Matches(MechJebWaypointRoute r, CelestialBody body, string mode) =>
            r.Body == body && string.Equals(r.Mode, mode, StringComparison.OrdinalIgnoreCase);

        /// <summary>Reads the file again, once the bodies are loaded.</summary>
        public static void Load()
        {
            if (!FlightGlobals.ready) return; // bodies not loaded yet

            var wps = new ConfigNode("Routes");
            if (MuUtils.FileExistsCreateDirectory(MuUtils.GetCfgPath(FILE_NAME)))
            {
                try
                {
                    wps = ConfigNode.Load(MuUtils.GetCfgPath(FILE_NAME));
                }
                catch (Exception e)
                {
                    Debug.LogError("MechJebWaypointRoutes.Load caught an exception trying to load " + FILE_NAME + ": " + e);
                }
            }

            if (!wps.HasNode("Waypoints")) return;

            _routes.Clear();
            _unresolved.Clear();
            Version++;
            foreach (ConfigNode cn in wps.GetNodes("Waypoints"))
            {
                var route = new MechJebWaypointRoute(cn);
                if (route.Body == null)
                {
                    _unresolved.Add(cn);
                    continue;
                }

                _routes.Add(route);
            }

            _routes.Sort(SortRoutes);
        }

        /// <summary>
        ///     Saves a copy of waypoints as the route name of body, replacing the route of that name, body and mode, and returns it;
        ///     null for an empty name or no waypoints. A new route takes the constructor's mode, "Rover".
        /// </summary>
        public static MechJebWaypointRoute Store(string name, CelestialBody body, string mode, List<MechJebWaypoint> waypoints)
        {
            name = MuUtils.SanitizeConfigText(name);
            if (name == "" || waypoints.Count == 0) return null;

            MechJebWaypointRoute old = _routes.Find(r => r.Name == name && Matches(r, body, mode));
            var route = new MechJebWaypointRoute(name, body);
            waypoints.ForEach(wp => route.Add(wp.Clone()));
            if (old == null)
                _routes.Add(route);
            else
                _routes[_routes.IndexOf(old)] = route;

            Save();
            return route;
        }

        public static void Delete(string name, CelestialBody body, string mode)
        {
            _routes.RemoveAll(r => r.Name == name && Matches(r, body, mode));
            Save();
        }

        private static void Save()
        {
            var cn = new ConfigNode("Routes");

            _routes.Sort(SortRoutes);
            foreach (MechJebWaypointRoute r in _routes)
                cn.AddNode(r.ToConfigNode());

            foreach (ConfigNode unresolved in _unresolved)
                cn.AddNode(unresolved);

            cn.Save(MuUtils.GetCfgPath(FILE_NAME));
            Version++;
        }

        private static int SortRoutes(MechJebWaypointRoute a, MechJebWaypointRoute b)
        {
            int bn = string.Compare(a.Body.bodyName, b.Body.bodyName, true);
            return bn != 0 ? bn : string.Compare(a.Name, b.Name, true);
        }
    }
}
