using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModulePlaneRouteWindow ("Plane Waypoints") in KodeKit: the list (a click selects, a drag moves), what the selected
    /// waypoint asks for, and the buttons that fly the route.
    /// </summary>
    [KodeViewFor(typeof(MechJebModulePlaneRouteWindow), Headless = true)]
    public class PlaneRouteView : KodeView
    {
        const float LIST_HEIGHT = 150;

        readonly MechJebModulePlaneRouteWindow window;

        VirtualList<UIButton> list;
        CommitTarget<int> listTarget;
        ReorderModel reorder;
        ReorderDrag drag;

        // what the rows and the details were made for
        bool builtWithSelection;
        int shownSelected;
        PlaneWaypoint shownNext;
        string shownName;

        public PlaneRouteView(MechJebModulePlaneRouteWindow window) : base(window) => this.window = window;

        protected override float MinWidth => 300;

        MechJebModulePlaneRoute Route => window.Route;

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            List(w, r);
            Edit(w, r);
            builtWithSelection = window.Selected != null;
            if (builtWithSelection) Details(w, r);
            Flight(w, r);
        }

        protected override void BeforeSync()
        {
            base.BeforeSync();
            // the fields of the selected waypoint are there only with one
            if (window.Selected != null != builtWithSelection) RebuildRequested = true;
        }

        // ---- the list ----

        void List(KodeWindow w, IPart r)
        {
            shownSelected = window.SelectedIndex;
            shownNext = Route.Next;
            shownName = window.Selected?.Name;
            list = VirtualList.ListRows(w, r, LIST_HEIGHT, window.Waypoints.Count, RowText, i => window.SelectedIndex = i, out SpecNode node,
                (row, i) => KodeWindow.SetSelected(row, i == window.SelectedIndex));
            listTarget = w.Target("Waypoints", () => window.Waypoints.Count, _ => { }, "#MechJeb_NewUI_PlaneRouteTitle");
            list.EditedBy(listTarget);
            reorder = new ReorderModel(() => window.Waypoints.Count, Move);
            listTarget.Model = new ListEdits
            {
                Reorder = reorder, Count = () => window.Waypoints.Count, Label = NameAt, Selected = () => window.SelectedIndex,
                Select = i => window.SelectedIndex = i
            };
            drag = KodeWindow.ReorderRows(node, reorder, NameAt);
            w.AddSync(SyncList);
        }

        string NameAt(int i) => window.Waypoints[i].Name;

        // the one the plane flies to is marked
        string RowText(int i) => (window.Waypoints[i] == Route.Next ? "> " : "") + (i + 1) + ". " + NameAt(i);

        void Move(int from, int to)
        {
            listTarget.Apply(to, _ => window.Move(from, to), reorder.LastSource);
            list.Rebind();
        }

        void SyncList()
        {
            if (list.Count != window.Waypoints.Count)
            {
                drag?.Cancel();
                list.SetCount(window.Waypoints.Count);
            }

            string name = window.Selected?.Name;
            if (shownSelected == window.SelectedIndex && shownNext == Route.Next && ReferenceEquals(shownName, name)) return;
            shownSelected = window.SelectedIndex;
            shownNext = Route.Next;
            shownName = name;
            list.Rebind();
        }

        void Edit(KodeWindow w, IPart r)
        {
            IPart add = KodeWindow.Row(r);
            IPart here = KodeWindow.Button(add, "#MechJeb_NewUI_PlaneRouteAddHere", window.AddHere, true); //Add this place
            w.Interactable(here, () => window.CanAddHere);
            IPart target = KodeWindow.Button(add, "#MechJeb_NewUI_PlaneRouteAddTarget", window.AddTarget, true); //Add the target
            KodeWindow.Tooltip(target, "#MechJeb_NewUI_PlaneRouteAddTarget_tooltip"); //The target has to be a place on the ground: pick one on the map first.
            w.Interactable(target, () => window.CanAddTarget);
            KodeWindow.Button(add, "#MechJeb_NewUI_PickOnMap", () => window.Core.Target.PickPositionTargetOnMap(), true); //Pick on map

            IPart edit = KodeWindow.Row(r);
            w.Visible(edit, () => window.Selected != null);
            KodeWindow.Button(edit, "#MechJeb_WindowEd_button3", window.RemoveSelected, true); //Remove
            KodeWindow.Button(edit, "#MechJeb_WindowEd_button4", () => reorder.MoveBy(window.SelectedIndex, -1, KodeWindow.Pointer), true); //Move up
            KodeWindow.Button(edit, "#MechJeb_WindowEd_button5", () => reorder.MoveBy(window.SelectedIndex, 1, KodeWindow.Pointer), true); //Move down
        }

        // ---- the selected waypoint ----

        void Details(KodeWindow w, IPart r)
        {
            IPart name = KodeWindow.Row(r);
            KodeWindow.Label(name, "#MechJeb_NewUI_PlaneRouteName"); //Name
            EditFields.Field(w, name, () => window.Selected?.Name ?? "", Named, 180, label: "#MechJeb_NewUI_PlaneRouteName", kind: FieldKind.Text);

            w.SwitchRow(r, "#MechJeb_NewUI_PlaneRouteHasHeight", () => window.Selected?.HasHeight ?? false, //Fly to it at a height
                v => Change(waypoint => waypoint.HasHeight = v));
            IPart height = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneHeight", () => window.Selected?.Height, "m", 80); //Height
            w.Visible(height, () => window.Selected?.HasHeight ?? false);
            w.SwitchRow(r, "#MechJeb_NewUI_PlaneRouteHasSpeed", () => window.Selected?.HasSpeed ?? false, //Fly to it at a speed
                v => Change(waypoint => waypoint.HasSpeed = v));
            IPart speed = EditUi.Row(w, r, "#MechJeb_NewUI_PlaneTargetSpeed", () => window.Selected?.Speed, "m/s", 60); //Airspeed
            w.Visible(speed, () => window.Selected?.HasSpeed ?? false);
        }

        void Named(string name) => Change(waypoint => waypoint.Name = name);

        void Change(Action<PlaneWaypoint> change)
        {
            if (window.Selected != null) change(window.Selected);
        }

        // ---- the flight ----

        void Flight(KodeWindow w, IPart r)
        {
            w.SwitchRow(r, "#MechJeb_NewUI_PlaneRouteLeft", () => Route.HoldsToTheLeft, v => Route.HoldsToTheLeft = v); //Hold at the end with left turns

            IPart start = KodeWindow.Row(r);
            w.Visible(start, () => !Route.IsFlying);
            IPart fly = KodeWindow.Button(start, "#MechJeb_NewUI_PlaneRouteFly", window.Fly, ButtonRole.Primary, true); //Fly all
            w.BindRole(fly, () => window.CanFly ? ButtonRole.Primary : ButtonRole.Normal);
            w.Interactable(fly, () => window.CanFly);
            IPart from = KodeWindow.Button(start, "#MechJeb_NewUI_PlaneRouteFlyFrom", window.FlyFromSelected, true); //Fly from the selected one
            w.Interactable(from, () => window.CanFlyFromSelected);

            IPart why = KodeWindow.WrapToWidth(w.BoundLabel(r, Memo.Of(window.Obstacle, key => key == null ? "" : Localizer.Format(key)), true));
            KodeWindow.ToneText(why, KodeWindow.Tone.Dim);
            w.Visible(why, () => window.ShowsObstacle);

            IPart flying = KodeWindow.Panel(r);
            w.Visible(flying, () => Route.IsFlying);
            w.Visible(GuidanceUi.Wrapped(flying, "#MechJeb_NewUI_PlaneRouteHolding"), () => Route.IsHolding); //Circles at the last waypoint
            GuidanceUi.PairWhile(w, flying, () => Route.IsFlying, "#MechJeb_NewUI_PlaneRouteDistance", "12345.6 km", //Distance to the waypoint
                ct => ct.Append(Route.DistanceToNext / 1000, 1).Append(" km"));
            IPart stop = KodeWindow.Button(flying, "#MechJeb_NewUI_PlaneRouteStop", Route.Stop, true); //Stop the route
            KodeWindow.Tooltip(stop, "#MechJeb_NewUI_PlaneStop_tooltip"); //The autopilot flies on with the wings level.
        }
    }
}
