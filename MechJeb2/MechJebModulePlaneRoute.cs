#nullable enable

using System.Collections.Generic;
using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using static System.Math;

namespace MuMech
{
    /// <summary>
    ///     The waypoints of a plane.  The plane autopilot flies over them in turn and then holds at the last one, in circles with a
    ///     minute of straight flight between the turns.
    /// </summary>
    public class MechJebModulePlaneRoute : ComputerModule, IPlaneProcedure
    {
        private const string LIST_NODE     = "PlaneWaypoints";
        private const string WAYPOINT_NODE = "Waypoint";

        public readonly List<PlaneWaypoint> Waypoints = new List<PlaneWaypoint>();

        /// <summary>The turns of the holding pattern go to the left.</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public bool HoldsToTheLeft;

        /// <summary>The flight over the waypoints as they were when it began.</summary>
        private RouteFlight?          _flight;
        private List<PlaneWaypoint>   _flown = new List<PlaneWaypoint>();
        private int                   _targetsSetFor;

        private readonly RouteTerrain _groundOnTheWay;

        public MechJebModulePlaneRoute(MechJebCore core) : base(core) => _groundOnTheWay = new RouteTerrain(new GameTerrain(core));

        private MechJebModulePlaneAutopilot Autopilot => Core.Plane;

        /// <summary>The plane flies the route now, or holds at its end.</summary>
        public bool IsFlying => _flight != null && Autopilot.Enabled && Autopilot.Procedure == this;

        public bool IsHolding => IsFlying && _flight!.IsHolding;

        /// <summary>The waypoint the plane flies to, or null.</summary>
        public PlaneWaypoint? Next => IsFlying && !_flight!.IsHolding ? _flown[_flight.Next] : null;

        /// <summary>To the next waypoint, or to the fix of the holding pattern [m].</summary>
        public double DistanceToNext => IsFlying ? _flight!.DistanceToNext(Autopilot.State) : 0;

        /// <summary>How far to the right of its path the plane is [m].</summary>
        internal double CrossTrack => IsFlying ? _flight!.CrossTrack : 0;

        /// <summary>
        ///     Flies the waypoints from one of them on.  A route that changed has to be flown again.  Does nothing, and says nothing, while
        ///     a landing or a takeoff is near the ground.
        /// </summary>
        public void Fly(object user, int from = 0)
        {
            if (from >= Waypoints.Count || !Autopilot.CanLeaveTheProcedure)
                return;

            _flown         = Waypoints.GetRange(from, Waypoints.Count - from);
            _flight        = new RouteFlight(_flown.Select(waypoint => waypoint.Place), !HoldsToTheLeft);
            _targetsSetFor = -1;
            _groundOnTheWay.Start();
            Autopilot.Follow(this, user);
        }

        public void Stop()
        {
            if (IsFlying)
                Autopilot.StopFollowing();
        }

        PlaneConfiguration? IPlaneProcedure.Configuration => null;

        bool IPlaneProcedure.IsNearTheGround => false;

        void IPlaneProcedure.Restart() => _flight!.Restart();

        void IPlaneProcedure.Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            _flight!.Update(state, autopilot, ref targets);
            _groundOnTheWay.Update(state, _flight.Path);
            if (targets.Vertical == VerticalMode.HEIGHT)
                targets.Height = Max(targets.Height, _groundOnTheWay.LeastHeight);

            if (_flight.IsHolding || _flight.Next == _targetsSetFor)
                return;

            _targetsSetFor = _flight.Next;
            PlaneWaypoint next = _flown[_targetsSetFor];
            if (next.HasHeight)
            {
                Autopilot.SetVertical(PlaneVerticalHold.HEIGHT);
                Autopilot.TargetHeight.Val = next.Height;
            }

            if (next.HasSpeed && Autopilot.HoldsAirspeed)
                Autopilot.TargetSpeed.Val = next.Speed;
        }

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnSave(local, type, global);
            if (local == null || Waypoints.Count == 0)
                return;

            ConfigNode list = local.AddNode(LIST_NODE);
            foreach (PlaneWaypoint waypoint in Waypoints)
                waypoint.Save(list.AddNode(WAYPOINT_NODE));
        }

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);
            ConfigNode? list = local?.GetNode(LIST_NODE);
            if (list == null)
                return;

            Waypoints.Clear();
            foreach (ConfigNode node in list.GetNodes(WAYPOINT_NODE))
                Waypoints.Add(PlaneWaypoint.Load(node));
        }
    }
}
