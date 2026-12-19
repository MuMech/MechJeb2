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
    public class MechJebModuleWaypointWindow : DisplayModule, IMapDrawingSource
    {
        public enum WaypointMode
        {
            ROVER,
            PLANE
        }

        public WaypointMode Mode = WaypointMode.ROVER;
        internal MechJebModuleRoverController _ap;

        internal int SelIndex = -1;
        internal int _saveIndex = -1;
        internal string _tmpRadius = "";
        internal string _tmpMinSpeed = "";
        internal string _tmpMaxSpeed = "";
        internal string _tmpLat = "";
        internal string _tmpLon = "";

        private const string COORD_REG_EX =
            @"^([nsew])?\s*(-?\d+(?:\.\d+)?)(?:[°:\s]+(-?\d+(?:\.\d+)?))?(?:[':\s]+(-?\d+(?:\.\d+)?))?(?:[^nsew]*([nsew])?)?$";
        private static readonly Regex _coordRegex = new Regex(COORD_REG_EX, RegexOptions.IgnoreCase | RegexOptions.Compiled);
        internal string _titleAdd = "";
        internal string _saveName = "";
        internal bool _waitingForPick;
        internal Pages _showPage = Pages.WAYPOINTS;

        internal enum Pages { WAYPOINTS, SETTINGS, ROUTES }

        private static MechJebRouteRenderer _renderer;
        internal int _lastIndex = -1;

        //		private static LineRenderer redLine;
        //		private static LineRenderer greenLine;

        public MechJebModuleWaypointWindow(MechJebCore core) : base(core) { }

        public override bool ShowInMenu => false;

        public override void OnStart(PartModule.StartState state)
        {
            _ap = Core.GetComputerModule<MechJebModuleRoverController>();
            Core.AddMapDrawing(this);
            if (HighLogic.LoadedSceneIsFlight && Vessel.isActiveVessel)
            {
                _renderer = MechJebRouteRenderer.AttachToMapView(Core);
                _renderer.enabled = Enabled;
            }

            //			GameObject obj = new GameObject("LineRenderer");
            //			redLine = obj.AddComponent<LineRenderer>();
            //			redLine.useWorldSpace = true;
            //			redLine.material = renderer.material;
            //			redLine.SetWidth(10.0f, 10.0f);
            //			redLine.SetColors(Color.red, Color.red);
            //			redLine.SetVertexCount(2);
            //			GameObject obj2 = new GameObject("LineRenderer");
            //			greenLine = obj2.AddComponent<LineRenderer>();
            //			greenLine.useWorldSpace = true;
            //			greenLine.material = renderer.material;
            //			greenLine.SetWidth(10.0f, 10.0f);
            //			greenLine.SetColors(Color.green, Color.green);
            //			greenLine.SetVertexCount(2);
            //			MechJebRouteRenderer.NewLineRenderer(ref greenLine);
            base.OnStart(state);
        }

        protected override void OnModuleEnabled()
        {
            if (_renderer != null) { _renderer.enabled = true; }

            base.OnModuleEnabled();
        }

        protected override void OnModuleDisabled()
        {
            if (_renderer != null) { _renderer.enabled = false; }

            // closing the window cancels "Add Waypoint": its map pick stops and the player's target from before it is given back
            if (_waitingForPick)
            {
                _waitingForPick = false;
                if (_mapPickStarted && Core.Target.pickingPositionTarget)
                    Core.Target.StopPickPositionTargetOnMap();
                EndMapPick();
            }

            base.OnModuleDisabled();
        }

        public override string GetName() => Mode + " Waypoints" + (_titleAdd != "" ? " - " + _titleAdd : "");

        // the terrain under a screen point of the flight view
        private static Coordinates GetMouseFlightCoordinates(Vector2 screen)
        {
            CelestialBody body = FlightGlobals.currentMainBody;
            Ray mouseRay = FlightCamera.fetch.mainCamera.ScreenPointToRay(screen);
            Vector3d relOrigin = mouseRay.origin - body.position;
            if (Physics.Raycast(mouseRay, out RaycastHit raycast, (float)body.Radius * 4f, 1 << 15, QueryTriggerInteraction.Ignore))
            {
                return new Coordinates(body.GetLatitude(raycast.point), Clamp180(body.GetLongitude(raycast.point)));
            }

            double curRadius = body.pqsController.radiusMax;
            double lastRadius = 0;
            int loops = 0;
            while (loops < 50)
            {
                if (PQS.LineSphereIntersection(relOrigin, mouseRay.direction, curRadius, out Vector3d relSurfacePosition))
                {
                    Vector3d surfacePoint = body.position + relSurfacePosition;
                    double alt = body.pqsController.GetSurfaceHeight(QuaternionD.AngleAxis(body.GetLongitude(surfacePoint), Vector3d.down) *
                        QuaternionD.AngleAxis(body.GetLatitude(surfacePoint), Vector3d.forward) *
                        Vector3d.right);
                    double error = Math.Abs(curRadius - alt);
                    if (error < (body.pqsController.radiusMax - body.pqsController.radiusMin) / 100)
                    {
                        return new Coordinates(body.GetLatitude(surfacePoint), Clamp180(body.GetLongitude(surfacePoint)));
                    }

                    lastRadius = curRadius;
                    curRadius = alt;
                    loops++;
                }
                else
                {
                    if (loops == 0)
                    {
                        break;
                    } // Went too low, needs to try higher

                    curRadius = (lastRadius * 9 + curRadius) / 10;
                    loops++;
                }
            }

            return null;

            //			var cam = FlightCamera.fetch.mainCamera;
            //			Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            ////			greenLine.SetPosition(0, ray.origin);
            ////			greenLine.SetPosition(1, (Vector3d)ray.direction * body.Radius / 2);
            ////			if (Physics.Raycast(ray, out raycast, (float)body.Radius * 4f, ~(1 << 1))) {
            //				Vector3d hit;
            //				//body.pqsController.RayIntersection(ray.origin, ray.direction, out hit);
            //				PQS.LineSphereIntersection(ray.origin - body.position, ray.direction, body.Radius, out hit);
            //				if (hit != Vector3d.zero) {
            //					hit = body.position + hit;
            //					Vector3d start = ray.origin;
            //					Vector3d end = hit;
            //					Vector3d point = Vector3d.zero;
            //					for (int i = 0; i < 16; i++) {
            //						point = (start + end) / 2;
            //						//var lat = body.GetLatitude(point);
            //						//var lon = body.GetLongitude(point);
            //						//var surf = body.GetWorldSurfacePosition(lat, lon, body.TerrainAltitude(lat, lon));
            //						var alt = body.GetAltitude(point) - body.TerrainAltitude(point);
            //						//Debug.Log(alt);
            //						if (alt > 0) {
            //							start = point;
            //						}
            //						else if (alt < 0) {
            //							end = point;
            //						}
            //						else {
            //							break;
            //						}
            //					}
            //					hit = point;
            ////					redLine.SetPosition(0, ray.origin);
            ////					redLine.SetPosition(1, hit);
            //					return new Coordinates(body.GetLatitude(hit), Clamp180(body.GetLongitude(hit)));
            //				}
            //				else {
            //					return null;
            //				}
        }

        internal static string LatToString(double lat)
        {
            while (lat > 90) { lat -= 180; }

            while (lat < -90) { lat += 180; }

            string ns = lat >= 0 ? "N" : "S";
            lat = Math.Abs(lat);

            int h = (int)lat;
            lat -= h;
            lat *= 60;

            int m = (int)lat;
            lat -= m;
            lat *= 60;

            float s = (float)lat;

            return string.Format(CultureInfo.InvariantCulture, "{0} {1}° {2}' {3:F3}\"", ns, h, m, s);
        }

        internal static string LonToString(double lon)
        {
            lon = Clamp180(lon);

            string ew = lon >= 0 ? "E" : "W";
            lon = Math.Abs(lon);

            int h = (int)lon;
            lon -= h;
            lon *= 60;

            int m = (int)lon;
            lon -= m;
            lon *= 60;

            float s = (float)lon;

            return string.Format(CultureInfo.InvariantCulture, "{0} {1}° {2}' {3:F3}\"", ew, h, m, s);
        }

        // the edit panel's five fields, from the waypoint it edits
        private void RefreshEditFields(MechJebWaypoint wp)
        {
            _tmpRadius   = wp.Radius.ToString();
            _tmpMinSpeed = wp.MinSpeed.ToString();
            _tmpMaxSpeed = wp.MaxSpeed.ToString();
            _tmpLat      = LatToString(wp.Latitude);
            _tmpLon      = LonToString(wp.Longitude);
        }

        /// <summary>Parse a radius or a speed as the edit fields show it: a finite number, 0 or more.</summary>
        internal static bool TryParseNonNegative(string text, out float value) =>
            float.TryParse(text, out value) && !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0;

        /// <summary>Parse a latitude or longitude as the edit fields show it; false (and 0) when the text is not a coordinate. A longitude
        /// is wrapped into ±180°; a latitude beyond ±90° is no coordinate.</summary>
        internal static bool TryParseCoord(string latLon, bool isLongitute, out double value)
        {
            value = 0;
            Match match = _coordRegex.Match(latLon ?? "");
            if (!match.Success) return false;

            int range = isLongitute ? 180 : 90;

            float nsew = 1;
            if (match.Groups[5] != null)
            {
                if (match.Groups[5].Value.ToUpper() == "N" || match.Groups[5].Value.ToUpper() == "E") { nsew = 1; }
                else if (match.Groups[5].Value.ToUpper() == "S" || match.Groups[5].Value.ToUpper() == "W") { nsew = -1; }
                else if (match.Groups[1] != null)
                {
                    if (match.Groups[1].Value.ToUpper() == "N" || match.Groups[1].Value.ToUpper() == "E") { nsew = 1; }
                    else if (match.Groups[1].Value.ToUpper() == "S" || match.Groups[1].Value.ToUpper() == "W") { nsew = -1; }
                }
            }

            float h = 0;
            if (!float.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out h) || float.IsInfinity(h)) return false;

            if (h < 0)
            {
                nsew *= -1;
                h *= -1;
            }

            float m = 0;
            if (match.Groups[3].Success && !float.TryParse(match.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out m)) return false;

            float s = 0;
            if (match.Groups[4].Success && !float.TryParse(match.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out s)) return false;

            h = (h + m / 60 + s / 3600) * nsew;
            if (float.IsNaN(h) || float.IsInfinity(h)) return false;

            if (!isLongitute && Math.Abs(h) > range) return false;

            // the loops below never end on a huge value
            h %= range * 2;

            while (h > range) { h -= range * 2; }

            while (h < -range) { h += range * 2; }

            value = h;
            return true;
        }

        public MechJebWaypoint SelectedWaypoint() => SelIndex > -1 && SelIndex < _ap.Waypoints.Count ? _ap.Waypoints[SelIndex] : null;

        public int SelectedWaypointIndex
        {
            get => SelIndex;
            set => SelIndex = value;
        }

        // ---- logic shared by the IMGUI window below and the uGUI view (MechJeb2.UI) ----

        /// <summary>Distance and ETA up to waypoint i, as the list shows them, plus its speed limits.</summary>
        internal void AccumulateStats(int i, MechJebWaypoint wp, ref double eta, ref double dist, out double maxSpeed, out float minSpeed)
        {
            maxSpeed = wp.MaxSpeed > 0 ? wp.MaxSpeed : _ap.speed.Val;
            minSpeed = wp.MinSpeed > 0 ? wp.MinSpeed : 0;
            if (i >= _ap.WaypointIndex)
            {
                if (_ap.WaypointIndex > -1)
                {
                    eta += GuiUtils.FromToETA(i == _ap.WaypointIndex ? Vessel.CoM : (Vector3)_ap.Waypoints[i - 1].Position, wp.Position,
                        _ap.etaSpeed > 0.1 && _ap.etaSpeed < maxSpeed ? (float)Math.Round(_ap.etaSpeed, 1) : maxSpeed);
                }

                dist += Vector3.Distance(
                    i == _ap.WaypointIndex || (_ap.WaypointIndex == -1 && i == 0) ? Vessel.CoM : (Vector3)_ap.Waypoints[i - 1].Position,
                    wp.Position);
            }
        }

        // ---- the map drawings: the route (past, current and next legs) and the waypoints, the selected one on the Waypoints page ----

        /// <summary>
        /// How high over the ground (or sea level) the route is drawn on the maps, a share of the body's radius: the planet there is its
        /// scaled-space mesh, a coarse fit of the terrain the waypoints sit on, which would hide a line drawn at terrain height.
        /// </summary>
        internal const double MAP_ROUTE_LIFT = 0.002;

        /// <summary>How far the vessel moves (degrees of latitude or longitude) before the route's legs from it are made again.</summary>
        internal const double MAP_VESSEL_TOLERANCE = 0.1;

        // the window open over a route, in flight
        private bool MapShown => Enabled && !HighLogic.LoadedSceneIsEditor && _ap != null && Vessel != null && MainBody != null && _ap.Waypoints.Count > 0;

        // a hash of what is drawn: the waypoints, the current and selected ones, the page, and the vessel's place to a tolerance
        int IMapDrawingSource.Revision
        {
            get
            {
                if (!MapShown) return 0;
                List<MechJebWaypoint> wps = _ap.Waypoints;
                int r = MapDrawingMath.Combine(MainBody.flightGlobalsIndex, wps.Count);
                r = MapDrawingMath.Combine(r, _ap.WaypointIndex);
                r = MapDrawingMath.Combine(r, _showPage == Pages.WAYPOINTS ? SelIndex : -2);
                r = MapDrawingMath.Combine(r, Math.Round(Vessel.latitude / MAP_VESSEL_TOLERANCE).GetHashCode());
                r = MapDrawingMath.Combine(r, Math.Round(Vessel.longitude / MAP_VESSEL_TOLERANCE).GetHashCode());
                for (int i = 0; i < wps.Count; i++)
                {
                    r = MapDrawingMath.Combine(r, wps[i].Latitude.GetHashCode());
                    r = MapDrawingMath.Combine(r, wps[i].Longitude.GetHashCode());
                }

                return r;
            }
        }

        // the legs as the flight view's route draws them (MechJebRouteRenderer): the past one from the vessel back to the first waypoint, the
        // current one from the vessel to the current waypoint, the next one from it (or from the vessel) on to the last; each waypoint
        // in its leg's colour, the selected one red
        void IMapDrawingSource.Collect(MapDrawings into)
        {
            if (!MapShown) return;
            List<MechJebWaypoint> wps = _ap.Waypoints;
            int index = _ap.WaypointIndex < wps.Count ? _ap.WaypointIndex : -1;
            Vector3d vessel = Vessel.CoMD - MainBody.position;

            if (index > 0)
            {
                MapDrawingLine past = RouteLine(into, MechJebRouteRenderer.PastPathColor, true);
                AddRoutePoint(past.Points, vessel);
                for (int i = index - 1; i >= 0; i--) AddRoutePoint(past.Points, WaypointPoint(wps[i]));
            }

            if (index > -1)
            {
                MapDrawingLine curr = RouteLine(into, MechJebRouteRenderer.CurrPathColor, true);
                AddRoutePoint(curr.Points, vessel);
                AddRoutePoint(curr.Points, WaypointPoint(wps[index]));
            }

            if (index < wps.Count - 1)
            {
                MapDrawingLine next = RouteLine(into, MechJebRouteRenderer.NextPathColor, index == -1);
                AddRoutePoint(next.Points, index == -1 ? vessel : WaypointPoint(wps[index]));
                for (int i = index + 1; i < wps.Count; i++) AddRoutePoint(next.Points, WaypointPoint(wps[i]));
            }

            for (int i = 0; i < wps.Count; i++)
            {
                MapDrawingPoint p = into.NextPoint();
                bool selected = i == SelIndex && _showPage == Pages.WAYPOINTS;
                p.Body      = MainBody;
                p.Latitude  = wps[i].Latitude;
                p.Longitude = wps[i].Longitude;
                p.Kind      = selected ? MapPointKind.SelectedWaypoint : MapPointKind.Waypoint;
                Color c = selected ? Color.red :
                    i < index ? MechJebRouteRenderer.PastPathColor :
                    i == index ? MechJebRouteRenderer.CurrPathColor : MechJebRouteRenderer.NextPathColor;
                p.Color  = new Color(c.r, c.g, c.b, 1f);
                p.Source = this;
            }
        }

        private MapDrawingLine RouteLine(MapDrawings into, Color c, bool fromVessel)
        {
            MapDrawingLine l = into.NextLine();
            l.Body       = MainBody;
            l.AtUT       = Planetarium.GetUniversalTime();
            l.Frame      = MapLineFrame.Surface;
            l.Color      = c;
            l.FromVessel = fromVessel;
            l.Source     = this;
            return l;
        }

        // a waypoint relative to the body's centre, in world axes, now
        private Vector3d WaypointPoint(MechJebWaypoint wp) =>
            MainBody.GetWorldSurfacePosition(wp.Latitude, wp.Longitude, Math.Max(wp.Altitude, 0)) - MainBody.position;

        /// <summary>
        /// Adds <paramref name="point"/> (relative to the body's centre) to the route, after the great circle from the route's last point
        /// in steps of at most 1°, so a long leg follows the surface; each point <see cref="MAP_ROUTE_LIFT"/> over the ground or sea level.
        /// </summary>
        private void AddRoutePoint(List<Vector3d> route, Vector3d point)
        {
            double radius = MainBody.Radius;
            Vector3d to = point.normalized;
            double toRadius = Math.Max(point.magnitude, radius) + MAP_ROUTE_LIFT * radius;

            if (route.Count > 0)
            {
                Vector3d from = route[route.Count - 1];
                double fromRadius = from.magnitude;
                from /= fromRadius;
                int steps = (int)Math.Ceiling(Vector3d.Angle(from, to));
                for (int k = 1; k < steps; k++)
                {
                    double t = (double)k / steps;
                    route.Add((fromRadius + t * (toRadius - fromRadius)) * Vector3d.Lerp(from, to, t).normalized);
                }
            }

            route.Add(toRadius * to);
        }

        /// <summary>A click on waypoint i in the list: Alt sets the current waypoint, otherwise it (un)selects it.</summary>
        internal void WaypointClicked(int i, bool alt)
        {
            if (i < 0 || i >= _ap.Waypoints.Count) return;
            MechJebWaypoint wp = _ap.Waypoints[i];
            if (alt)
            {
                _ap.WaypointIndex = _ap.WaypointIndex == i ? -1 : i;
                // set current waypoint or unset it if it's already the current one
            }
            else
            {
                if (SelIndex == i)
                {
                    SelIndex = -1;
                }
                else
                {
                    SelIndex = i;
                    RefreshEditFields(wp);
                }
            }
        }

        internal void RadiusToRest(int i)
        {
            for (int j = i + 1; j < _ap.Waypoints.Count; j++)
                _ap.Waypoints[j].Radius = _ap.Waypoints[i].Radius;
        }

        internal void MinSpeedToRest(int i)
        {
            for (int j = i + 1; j < _ap.Waypoints.Count; j++)
                _ap.Waypoints[j].MinSpeed = _ap.Waypoints[i].MinSpeed;
        }

        internal void MaxSpeedToRest(int i)
        {
            for (int j = i + 1; j < _ap.Waypoints.Count; j++)
                _ap.Waypoints[j].MaxSpeed = _ap.Waypoints[i].MaxSpeed;
        }

        /// <summary>Toggles waypoint i's quicksave flag; with Alt, each flag from i on.</summary>
        internal void ToggleQuicksave(int i, bool alt)
        {
            int end = alt ? _ap.Waypoints.Count : i + 1;
            for (int j = i; j < end; j++)
                _ap.Waypoints[j].Quicksave = !_ap.Waypoints[j].Quicksave;
        }

        /// <summary>"Add Waypoint" / "Abort Adding"; with Alt, "Reverse".</summary>
        internal void AddOrReverse(bool alt)
        {
            if (alt)
            {
                _ap.ReverseWaypoints();

                if (SelIndex > -1) { SelIndex = _ap.Waypoints.Count - 1 - SelIndex; }
            }
            else
            {
                if (!_waitingForPick)
                {
                    _waitingForPick = true;
                    if (Core.Target.PickMapShown)
                        StartMapPick();
                }
                else
                {
                    _waitingForPick = false;
                    if (Core.Target.pickingPositionTarget)
                        Core.Target.StopPickPositionTargetOnMap();
                    EndMapPick();
                }
            }
        }

        /// <summary>"Remove" the selected waypoint, or "Clear" all of them.</summary>
        internal void RemoveOrClear(bool clear)
        {
            if (_ap.Waypoints.Count <= 0) return;
            if (clear)
                _ap.ClearWaypoints();
            else if (SelIndex >= 0 && SelIndex < _ap.Waypoints.Count)
                _ap.RemoveWaypointAt(SelIndex);

            SelIndex = -1;
        }

        internal void InsertWaypoint(int index, MechJebWaypoint wp) => _ap.InsertWaypoint(index, wp);

        internal void MoveWaypoint(int from, int to) => _ap.MoveWaypoint(from, to);

        /// <summary>"Up"; with Alt, "Top".</summary>
        internal void MoveUp(bool alt)
        {
            if (!(SelIndex > 0 && SelIndex < _ap.Waypoints.Count && _ap.Waypoints.Count >= 2)) return;
            int to = alt ? 0 : SelIndex - 1;
            MoveWaypoint(SelIndex, to);
            SelIndex = to;
        }

        /// <summary>"Down"; with Alt, "Bottom".</summary>
        internal void MoveDown(bool alt)
        {
            if (!(SelIndex >= 0 && SelIndex < _ap.Waypoints.Count - 1 && _ap.Waypoints.Count >= 2)) return;
            int to = alt ? _ap.Waypoints.Count - 1 : SelIndex + 1;
            MoveWaypoint(SelIndex, to);
            SelIndex = to;
        }

        internal void ShowWaypointsPage()
        {
            _showPage = Pages.WAYPOINTS;
            _lastIndex = -1;
        }

        internal void ShowRoutesPage()
        {
            _showPage = Pages.ROUTES;
        }

        internal void ShowSettingsPage()
        {
            _showPage = Pages.SETTINGS;
        }

        internal void ToggleHelpWindow()
        {
            Core.GetComputerModule<MechJebModuleWaypointHelpWindow>().Enabled =
                !Core.GetComputerModule<MechJebModuleWaypointHelpWindow>().Enabled;
        }

        /// <summary>The "?" title button: open the help on the topic of the current page.</summary>
        internal void OpenPageHelp()
        {
            MechJebModuleWaypointHelpWindow help = Core.GetComputerModule<MechJebModuleWaypointHelpWindow>();
            switch (_showPage)
            {
                case Pages.WAYPOINTS:
                    help.SelTopic = ((IList)help.Topics).IndexOf("Waypoints");
                    break;
                case Pages.SETTINGS:
                    help.SelTopic = ((IList)help.Topics).IndexOf("Settings");
                    break;
                case Pages.ROUTES:
                    help.SelTopic = ((IList)help.Topics).IndexOf("Routes");
                    break;
            }

            help.Enabled = help.SelTopic > -1 || help.Enabled;
        }

        /// <summary>What the settings page does every frame before drawing.</summary>
        internal void SettingsPageTick()
        {
            _titleAdd = "Settings";
            if (!_ap.Enabled) { _ap.CalculateTraction(); } // keep calculating traction just for displaying it
        }

        /// <summary>The routes the Routes page lists: this body's, of this window's mode.</summary>
        internal List<MechJebWaypointRoute> BodyRoutes() => MechJebWaypointRoutes.For(Vessel.mainBody, Mode.ToString());

        internal void RouteClicked(int i) => _saveIndex = _saveIndex == i ? -1 : i;

        internal void DeleteRoute(string name)
        {
            MechJebWaypointRoutes.Delete(name, Vessel.mainBody, Mode.ToString());
            _saveIndex = -1;
        }

        internal void SaveCurrentRoute()
        {
            MechJebWaypointRoute saved = MechJebWaypointRoutes.Store(_saveName, Vessel.mainBody, Mode.ToString(), _ap.Waypoints);
            // the sort moves the rows: select the saved route, wherever it is now
            if (saved != null)
                _saveIndex = BodyRoutes().IndexOf(saved);
        }

        /// <summary>"Load" the selected route; with Alt, "Add" it to the current one.</summary>
        internal void LoadSelectedRoute(bool alt)
        {
            // _saveIndex is a row of the route list, which only shows this body's routes (BodyRoutes)
            List<MechJebWaypointRoute> bodyRoutes = BodyRoutes();
            if (_saveIndex > -1 && _saveIndex < bodyRoutes.Count)
            {
                if (!alt)
                    SelIndex = -1;
                _ap.LoadRoute(bodyRoutes[_saveIndex], alt);
            }
        }

        // A map pick carries its result in the vessel's target: the player's target is kept here while it runs and given back after
        private bool _mapPickStarted;
        private ITargetable _targetBeforePick;
        private CelestialBody _targetBodyBeforePick;
        private double _targetLatitudeBeforePick, _targetLongitudeBeforePick;

        private void StartMapPick()
        {
            if (!_mapPickStarted)
            {
                _mapPickStarted              = true;
                _targetBeforePick            = Core.Target.Target;
                _targetBodyBeforePick        = Core.Target.targetBody;
                _targetLatitudeBeforePick    = Core.Target.targetLatitude;
                _targetLongitudeBeforePick   = Core.Target.targetLongitude;
            }

            Core.Target.Unset();
            Core.Target.PickPositionTargetOnMap();
        }

        private void EndMapPick()
        {
            if (!_mapPickStarted) return;
            _mapPickStarted = false;

            ITargetable target = _targetBeforePick;
            _targetBeforePick = null;

            if (target is PositionTarget && _targetBodyBeforePick != null)
                Core.Target.SetPositionTarget(_targetBodyBeforePick, _targetLatitudeBeforePick, _targetLongitudeBeforePick);
            else if (target == null || (target is UnityEngine.Object obj && obj == null))
                Core.Target.Unset();
            else
                Core.Target.Set(target);
        }

        /// <summary>
        /// The click on the terrain or a map while "Add Waypoint" waits for a position (the IMGUI window ran this on Repaint). With a map
        /// shown (the stock map, or the Map window) the target controller's pick runs, and its result is a map waypoint; in the flight view
        /// (the stock map closed, the Map window shown or not) a click on the terrain, off the windows, adds a terrain waypoint.
        /// </summary>
        internal void ProcessWaypointPick(bool alt)
        {
            if (!_waitingForPick || !Vessel.isActiveVessel) return;

            if (Core.Target.PickMapShown)
            {
                if (!Core.Target.pickingPositionTarget)
                {
                    // only a position this window's pick set: a vessel target, or one set before the pick, is no pick result
                    if (_mapPickStarted && Core.Target.Target is PositionTarget)
                    {
                        AddPickedWaypoint(Core.Target.targetLatitude, Core.Target.targetLongitude);
                        EndMapPick();
                        _waitingForPick = alt;
                        return;
                    }

                    StartMapPick();
                }
            }
            else
            {
                // closing the maps cancels their pick
                EndMapPick();
            }

            if (MapView.MapIsEnabled || GuiUtils.MouseIsOverWindow(Core) || !GuiUtils.PointerButtonDown(0)) return;
            Coordinates mouseCoords = GetMouseFlightCoordinates(GuiUtils.PointerPosition);
            if (mouseCoords == null) return;

            // the map pick left unfinished: the target goes back to the player's
            if (Core.Target.pickingPositionTarget) Core.Target.StopPickPositionTargetOnMap();
            EndMapPick();
            AddPickedWaypoint(mouseCoords.Latitude, mouseCoords.Longitude);
            _waitingForPick = alt;
        }

        // a new waypoint, before the selected one when there is one, else last
        private void AddPickedWaypoint(double latitude, double longitude)
        {
            if (SelIndex > -1 && SelIndex < _ap.Waypoints.Count)
            {
                InsertWaypoint(SelIndex, new MechJebWaypoint(latitude, longitude));
                RefreshEditFields(_ap.Waypoints[SelIndex]);
            }
            else
            {
                _ap.Waypoints.Add(new MechJebWaypoint(latitude, longitude));
            }
        }

        public override void OnFixedUpdate()
        {
            if (Vessel.isActiveVessel && (_renderer == null || _renderer.AP != _ap)) { _renderer = MechJebRouteRenderer.AttachToMapView(Core); }

            // the list, the markers and the route lines show the waypoints' positions, which the controller keeps only while it drives
            if (!_ap.Enabled) _ap.UpdateWaypoints();
            base.OnFixedUpdate();
        }
    }

    [UsedImplicitly]
    public class MechJebModuleWaypointHelpWindow : DisplayModule
    {
        public int SelTopic;
        public readonly string[] Topics = { "Rover Controller", "Waypoints", "Routes", "Settings" };
        internal string _selSubTopic = "";

        internal void ToggleSubTopic(string title)
        {
            _selSubTopic = _selSubTopic != title ? title : "";
            WindowPos = new Rect(WindowPos.x, WindowPos.y, WindowPos.width, 0);
        }

        public MechJebModuleWaypointHelpWindow(MechJebCore core) : base(core) { }

        public override bool ShowInMenu => false;

        public override string GetName() => Localizer.Format("#MechJeb_Waypointhelper_title"); // "Waypoint Help"

        public override string IconName() => "Waypoint Help";

        /// <summary>The help texts of one topic, as (title, text) pairs; both UIs draw them.</summary>
        internal void HelpContent(string topic, Action<string, string> add)
        {
            switch (topic)
            {
                case "Rover Controller":
                    add("Holding a set Heading",
                        "To hold a specific heading just tick the box next to 'Heading control' and the autopilot will try to keep going for the entered heading." +
                        "\nThis also needs to be enabled when the autopilot is supposed to drive to a waypoint" +
                        "'Heading Error' simply shows the error between current heading and target heading.");
                    add("Holding a set Speed",
                        "To hold a specific speed just tick the box next to 'Speed control' and the autopilot will try to keep going at the entered speed." +
                        "\nThis also needs to be enabled when the autopilot is supposed to drive to a waypoint" +
                        "'Speed Error' simply shows the error between current speed and target speed.");
                    add("More stability while driving and nice landings",
                        "If you turn on 'Stability Control' then the autopilot will use the reaction wheel's torque to keep the rover aligned with the surface." +
                        "\nThis means that if you make a jump the autopilot will try to align the rover in the best possible way to land as straight and flat as possible given the available time and torque." +
                        "\nBe aware that this doesn't make your rover indestructible, only relatively unlikely to land in a bad way." +
                        "\n\n'Stability Control' will also limit the brake to reduce the chances of flipping over from too much braking power." +
                        "\nSee 'Settings' -> 'Traction and Braking'. This setting is also saved per vessel.");
                    add("Brake on Pilot Eject",
                        "With this option enabled the rover will stop if the pilot (on manned rovers) should get thrown out of his seat.");
                    add("Target Speed", "Current speed the autopilot tries to achieve.");
                    add("Waypoint Index", "Overview of waypoints and which the autopilot is currently driving to.");
                    add("Button 'Waypoints'", "Opens the waypoint list to set up a route.");
                    add("Button 'Follow' / 'Stop'",
                        "This sets the autopilot to drive along the set route starting at the first waypoint. Only visible when atleast one waypoint is set." +
                        "\n\nAlt click will set the autopilot to 'Loop Mode' which will make it go for the first waypoint again after reaching the last." +
                        "If the only waypoint happens to be a target it will keep following that instead of only going to it once." +
                        "\n\nIf the autopilot is already active the 'Follow' button will turn into the 'Stop' button which will obviously stop it when pressed.");
                    add("Button 'To Target'",
                        "Clears the route, adds the target as only waypoint and starts the autopilot. Only visible with a selected target." +
                        "\n\nAlt click will set the autopilot to 'Loop Mode' which will make it continue to follow the target, pausing when near it instead of turning off then.");
                    add("Button 'Add Target'",
                        "Adds the selected target as a waypoint either at the end of the route or before the selected waypoint. Only visible with a selected target.");
                    break;

                case "Waypoints":
                    add("Adding Waypoints", "Adds a new waypoint to the route at the end or before the currently selected waypoint, " +
                        "simply click the terrain or somewhere on the body in Mapview." +
                        "\n\nAlt clicking will reverse the route for easier going back and holding Alt while clicking the terrain or body in Mapview will allow to add more waypoints without having to click the button again.");
                    add("Removing Waypoints", "'Remove' removes the currently selected waypoint." +
                        "\n\n'Clear' removes all waypoints.");
                    add("Reordering Waypoints",
                        "'Up' and 'Down' will move the selected waypoint up or down in the list, Alt clicking will move it to the top or bottom respectively.");
                    add("Waypoint Radius",
                        "Radius defines the distance to the center of the waypoint after which the waypoint will be considered 'reached'." +
                        "\n\nA radius of 5m (default) simply means that when you're 5m from the waypoint away the autopilot will jump to the next or turn off if it was the last." +
                        "\n\nThe 'A' button behind the textfield will set the entered radius for all waypoints.");
                    add("Speedlimits", "The two speed textfields represent the minimum and maximum speed for the waypoint." +
                        "\n\nThe maximum speed is the speed the autopilot tries to reach to get to the waypoint." +
                        "\n\nThe minimum speed was before used to set the speed with which the autopilot will go through the waypoint, but that got reworked now to be based on the next waypoint's max. speed and the turn needed at the waypoint." +
                        "\n\nI have no idea what this will currently do if set so better just leave it at 0..." +
                        "\n\nThe 'A' buttons set their respective speed for all waypoints.");
                    add("Quicksaving at a Waypoint", "Clicking the 'QS' button will turn on QuickSave for that waypoint." +
                        "\n\nThis will make the autopilot stop and try to quicksave at that waypoint and then continue. A QuickSave waypoint has yellow text instead of white." +
                        "\n\nSmall sideeffect: leaving the throttle up will prevent the saving from occurring effectively pausing the autopilot at that point until interefered with. (Discovered by Greys)" +
                        "\n\nAlt clicking will toggle QS for all waypoints including the clicked one.");
                    add("Changing the current target Waypoint",
                        "Alt clicking a waypoint will mark it as the current target waypoint. The active waypoint has a green tinted background.");
                    break;

                case "Routes":
                    add("Routes Help", "The empty textfield is for saving routes, enter a name there before clicking 'Save'." +
                        "\n\nTo load a route simply select one from the list and click 'Load'." +
                        "\n\nTo delete a route simply select it and a 'Delete' button will appear right of it.");
                    break;

                case "Settings":
                    add("Heading / Speed PID",
                        "These parameters control the behaviour of the heading's / speed's PID. Saved globally so NO TOUCHING unless you know what you're doing (or atleast know how to write down numbers to restore it if you mess up)");
                    add("Safe Turn Speed",
                        "'Safe Turn Speed' tells the autopilot which speed the rover can usually go full turn through corners without tipping over." +
                        "\n\nGiven how differently terrain can be and other influences you can just leave it at 3 m/s but if you're impatient or just want to experiment feel free to test around. Saved per vessel type (same named vessels will share the setting).");
                    add("Traction and Braking", "'Traction' shows in % how many wheels have ground contact." +
                        "\n'Traction Brake Limit' defines what traction is atleast needed for the autopilot to still apply the brakes (given 'Stability Control' is active) even if you hold the brake down." +
                        "\nThis means the default setting of 75 will make it brake only if atleast 3 wheels have ground contact." +
                        "\n'Traction Brake Limit' is saved per vessel type." +
                        "\n\nIf you have 'Stability Control' off then it won't take care of your brake and you can flip as much as you want.");
                    break;
            }
        }
    }

    /// <summary>
    /// The route in the flight view: LineRenderers just above the terrain, which hides them behind hills. The maps draw the route
    /// from MechJebModuleWaypointWindow's map drawings.
    /// </summary>
    public class MechJebRouteRenderer : MonoBehaviour
    {
        private static readonly Material _material = new Material(Shader.Find("Legacy Shaders/Particles/Additive"));
        public MechJebModuleRoverController AP;
        private LineRenderer _pastPath;
        private LineRenderer _currPath;
        private LineRenderer _nextPath;
        private LineRenderer _selWp;
        internal static readonly Color PastPathColor = new Color(0f, 0f, 1f, 0.5f);
        internal static readonly Color CurrPathColor = new Color(0f, 1f, 0f, 0.5f);
        internal static readonly Color NextPathColor = new Color(1f, 1f, 0f, 0.5f);
        private static readonly Color _selWpColor = new Color(1f, 0f, 0f, 0.5f);

        public static MechJebRouteRenderer AttachToMapView(MechJebCore core)
        {
            MechJebRouteRenderer renderer = MapView.MapCamera.gameObject.GetComponent<MechJebRouteRenderer>();
            if (!renderer)
            {
                renderer = MapView.MapCamera.gameObject.AddComponent<MechJebRouteRenderer>();
            }

            renderer.AP = core.GetComputerModule<MechJebModuleRoverController>();
            return renderer;
        }

        private static bool NewLineRenderer(ref LineRenderer line)
        {
            if (line != null) { return false; }

            var obj = new GameObject("LineRenderer");
            line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.material = _material;
            line.startWidth = 10.0f;
            line.endWidth = 10.0f;
            line.positionCount = 2;
            return true;
        }

        private static Vector3 RaisePositionOverTerrain(Vector3 position, float heightOffset)
        {
            CelestialBody body = FlightGlobals.ActiveVessel.mainBody;
            return body.GetWorldSurfacePosition(body.GetLatitude(position), body.GetLongitude(position),
                body.GetAltitude(position) + heightOffset);
        }

        public new bool enabled
        {
            get => base.enabled;
            set
            {
                base.enabled = value;
                if (_pastPath != null) { _pastPath.enabled = value; }

                if (_currPath != null) { _currPath.enabled = value; }

                if (_nextPath != null) { _nextPath.enabled = value; }

                if (_selWp != null) { _selWp.enabled = value; }
            }
        }

        public void OnPreRender()
        {
            if (NewLineRenderer(ref _pastPath))
            {
                _pastPath.startColor = PastPathColor;
                _pastPath.endColor = PastPathColor;
            }

            if (NewLineRenderer(ref _currPath))
            {
                _currPath.startColor = CurrPathColor;
                _currPath.endColor = CurrPathColor;
            }

            if (NewLineRenderer(ref _nextPath))
            {
                _nextPath.startColor = NextPathColor;
                _nextPath.endColor = NextPathColor;
            }

            if (NewLineRenderer(ref _selWp))
            {
                _selWp.startColor = _selWpColor;
                _selWp.endColor = _selWpColor;
            }

            if (AP != null && AP.Waypoints.Count > 0 && AP.Vessel.isActiveVessel && HighLogic.LoadedSceneIsFlight && !MapView.MapIsEnabled)
            {
                const float targetHeight = 3f;
                float width = Vector3.Distance(FlightCamera.fetch.mainCamera.transform.position, AP.Vessel.CoM) / 700f + 0.1f;

                _pastPath.startWidth = width;
                _pastPath.endWidth = width;
                _currPath.startWidth = width;
                _currPath.endWidth = width;
                _nextPath.startWidth = width;
                _nextPath.endWidth = width;

                int sel = AP.Core.GetComputerModule<MechJebModuleWaypointWindow>().SelIndex;
                _selWp.enabled = sel > -1 && sel < AP.Waypoints.Count;
                if (_selWp.enabled)
                {
                    float w = Vector3.Distance(FlightCamera.fetch.mainCamera.transform.position, AP.Waypoints[sel].Position) / 600f + 0.1f;
                    _selWp.startWidth = 0;
                    _selWp.endWidth = w * 10f;
                    _selWp.SetPosition(0, RaisePositionOverTerrain(AP.Waypoints[sel].Position, targetHeight + 3f));
                    _selWp.SetPosition(1, RaisePositionOverTerrain(AP.Waypoints[sel].Position, targetHeight + 3f + w * 15f));
                }

                if (AP.WaypointIndex > 0)
                {
                    //					Debug.Log("drawing pastPath");
                    _pastPath.enabled = true;
                    _pastPath.positionCount = AP.WaypointIndex + 1;
                    for (int i = 0; i < AP.WaypointIndex; i++)
                    {
                        //						Debug.Log("vert " + i.ToString());
                        _pastPath.SetPosition(i, RaisePositionOverTerrain(AP.Waypoints[i].Position, targetHeight));
                    }

                    _pastPath.SetPosition(AP.WaypointIndex, RaisePositionOverTerrain(AP.Vessel.CoM, targetHeight));
                    //					Debug.Log("pastPath drawn");
                }
                else
                {
                    //					Debug.Log("no pastPath");
                    _pastPath.enabled = false;
                }

                if (AP.WaypointIndex > -1)
                {
                    //					Debug.Log("drawing currPath");
                    _currPath.enabled = true;
                    _currPath.SetPosition(0, RaisePositionOverTerrain(AP.Vessel.CoM, targetHeight));
                    _currPath.SetPosition(1, RaisePositionOverTerrain(AP.Waypoints[AP.WaypointIndex].Position, targetHeight));
                    //					Debug.Log("currPath drawn");
                }
                else
                {
                    //					Debug.Log("no currPath");
                    _currPath.enabled = false;
                }

                int nextCount = AP.Waypoints.Count - AP.WaypointIndex;
                if (nextCount > 1)
                {
                    //					Debug.Log("drawing nextPath of " + nextCount + " verts");
                    _nextPath.enabled = true;
                    _nextPath.positionCount = nextCount;
                    _nextPath.SetPosition(0,
                        RaisePositionOverTerrain(AP.WaypointIndex == -1 ? AP.Vessel.CoM : (Vector3)AP.Waypoints[AP.WaypointIndex].Position,
                            targetHeight));
                    for (int i = 0; i < nextCount - 1; i++)
                    {
                        //						Debug.Log("vert " + i.ToString() + " (" + (ap.WaypointIndex + 1 + i).ToString() + ")");
                        _nextPath.SetPosition(i + 1, RaisePositionOverTerrain(AP.Waypoints[AP.WaypointIndex + 1 + i].Position, targetHeight));
                    }
                    //					Debug.Log("nextPath drawn");
                }
                else
                {
                    //					Debug.Log("no nextPath");
                    _nextPath.enabled = false;
                }
            }
            else
            {
                //Debug.Log("moo");
                _selWp.enabled = _pastPath.enabled = _currPath.enabled = _nextPath.enabled = false;
            }
        }
    }
}
