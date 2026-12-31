#nullable enable

using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>A place that the plane autopilot flies over.</summary>
    public sealed class PlaneWaypoint
    {
        public string Name = "";

        /// <summary>In degrees.</summary>
        public double Latitude, Longitude;

        /// <summary>To fly to it at a height of its own, which counts from where that of the height hold does [m].</summary>
        public bool HasHeight;
        public readonly EditableDouble Height = new EditableDouble(3000);

        /// <summary>To fly to it at a speed of its own, of the kind that the speed hold has [m/s].</summary>
        public bool HasSpeed;
        public readonly EditableDouble Speed = EditableRanges.Min(new EditableDouble(150), 1);

        internal V3 Place => Globe.Place(Deg2Rad(Latitude), Deg2Rad(Longitude));

        internal void Save(ConfigNode node)
        {
            node.AddValue("name", Name);
            node.AddValue("latitude", Latitude);
            node.AddValue("longitude", Longitude);
            node.AddValue("hasHeight", HasHeight);
            node.AddValue("height", Height.Val);
            node.AddValue("hasSpeed", HasSpeed);
            node.AddValue("speed", Speed.Val);
        }

        internal static PlaneWaypoint Load(ConfigNode node)
        {
            var waypoint = new PlaneWaypoint();
            node.TryGetValue("name", ref waypoint.Name);
            node.TryGetValue("latitude", ref waypoint.Latitude);
            node.TryGetValue("longitude", ref waypoint.Longitude);
            node.TryGetValue("hasHeight", ref waypoint.HasHeight);
            waypoint.Height.Val = Read(node, "height", waypoint.Height);
            node.TryGetValue("hasSpeed", ref waypoint.HasSpeed);
            waypoint.Speed.Val = Read(node, "speed", waypoint.Speed);
            return waypoint;
        }

        private static double Read(ConfigNode node, string name, double whenMissing)
        {
            double value = whenMissing;
            node.TryGetValue(name, ref value);
            return value;
        }
    }
}
