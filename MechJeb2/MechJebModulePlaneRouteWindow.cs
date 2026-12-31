#nullable enable

using System.Collections.Generic;
using KSP.Localization;

namespace MuMech
{
    /// <summary>The window of the plane's waypoints: the list, and the one that is selected.  MechJebModulePlaneRoute flies them.</summary>
    public class MechJebModulePlaneRouteWindow : DisplayModule
    {
        public MechJebModulePlaneRouteWindow(MechJebCore core) : base(core) { }

        public MechJebModulePlaneRoute Route => Core.PlaneRoute;

        // gated by the autopilot's part cfg entry (unlockTechs)
        public override string LogicModuleName => nameof(MechJebModulePlaneAutopilot);

        public override bool IsActive() => Route != null && Route.IsFlying;

        public override string GetName() => Localizer.Format("#MechJeb_NewUI_PlaneRouteTitle"); //"Plane Waypoints"

        public override string IconName() => "Surface_Navigation";

        internal List<PlaneWaypoint> Waypoints => Route.Waypoints;

        /// <summary>The place of the selected waypoint in the list, or -1.</summary>
        internal int SelectedIndex = -1;

        internal PlaneWaypoint? Selected => SelectedIndex >= 0 && SelectedIndex < Waypoints.Count ? Waypoints[SelectedIndex] : null;

        // ---- the list ----

        internal bool CanAddHere => Vessel != null;

        internal void AddHere() =>
            Add(Localizer.Format("#MechJeb_NewUI_PlaneRouteNew", Waypoints.Count + 1), //"Waypoint <<1>>"
                Vessel.mainBody.GetLatitude(VesselState.CoM), Vessel.mainBody.GetLongitude(VesselState.CoM));

        /// <summary>The target is a place on the ground below, picked on the map or that of a landed vessel.</summary>
        internal bool CanAddTarget => Vessel != null && Core.Target.SurfaceTargetExists(Vessel.mainBody);

        // the name of a place is its latitude and longitude on two lines
        internal void AddTarget() => Add(Core.Target.Name.Replace("\n", ", "), Core.Target.targetLatitude, Core.Target.targetLongitude);

        private void Add(string name, double latitude, double longitude)
        {
            Waypoints.Add(new PlaneWaypoint { Name = name, Latitude = latitude, Longitude = longitude });
            SelectedIndex = Waypoints.Count - 1;
            Route.Dirty   = true;
        }

        internal void Move(int from, int to)
        {
            PlaneWaypoint moved = Waypoints[from];
            Waypoints.RemoveAt(from);
            Waypoints.Insert(to, moved);
            SelectedIndex = to;
            Route.Dirty   = true;
        }

        internal void RemoveSelected()
        {
            if (Selected == null)
                return;

            Waypoints.RemoveAt(SelectedIndex);
            if (SelectedIndex == Waypoints.Count)
                SelectedIndex--;
            Route.Dirty = true;
        }

        // ---- the flight ----

        /// <summary>Why the waypoints can't be flown now, as a text key, or null when they can.</summary>
        internal string? Obstacle() => Waypoints.Count == 0 ? "#MechJeb_NewUI_PlaneRouteEmpty" : Core.Plane.Obstacle();

        /// <summary>The window says why the waypoints can't be flown.</summary>
        internal bool ShowsObstacle => !Route.IsFlying && Obstacle() != null;

        /// <summary>Not while a landing or a takeoff is near the ground.</summary>
        internal bool CanFly => Obstacle() == null && Core.Plane.CanLeaveTheProcedure;

        internal bool CanFlyFromSelected => Selected != null && CanFly;

        internal void Fly() => Route.Fly(this);

        internal void FlyFromSelected() => Route.Fly(this, SelectedIndex);
    }
}
