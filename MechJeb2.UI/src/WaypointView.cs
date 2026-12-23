using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Pages = MuMech.MechJebModuleWaypointWindow.Pages;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleWaypointWindow ("Waypoints") in KodeKit: three pages (waypoints, settings, routes) built once, shown by the
    /// module's page. The module keeps the state and the actions (both UIs call them); the waypoints are a virtual list (only
    /// the rows in view are built and updated), the routes pooled rows in a ScrollView.
    /// The module draws the red map marker of the selected waypoint itself, through MechJebCore's post-draw queue.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleWaypointWindow), Headless = true)]
    public class WaypointView : KodeView
    {
        const float ListHeight = 300;

        readonly MechJebModuleWaypointWindow m;

        public WaypointView(MechJebModuleWaypointWindow m) : base(m) => this.m = m;

        protected override float MinWidth => 500;

        MechJebModuleRoverController Ap => m._ap;
        // the modifier key held; where no key can be held, a switch of the window stands for it
        bool Alt => alt != null ? alt() : GameSettings.MODIFIER_KEY.GetKey();
        Func<bool> alt;
        // kept across the rebuilds that Add, Remove and Load can ask for (a new view each), as the Shortcuts window keeps its filter
        static bool altSwitch;

        // title (the module's GetName: "<mode> Waypoints - <page info>"), updated a few times a second
        CharText title;
        float nextTitle;
        Pages titledPage = (Pages)(-1);
        double statDist, statEta;
        // the title's words, localized when the window is built and on a language switch
        string titleRover, titlePlane, titleDistance, titleEta, titleSettings, titleRoutes;
        CelestialBody titleRoutesBody;

        // waypoints page
        DetailList wpList;

        // routes page: a row per route of the body, made at build (the window is built again when the routes change)
        IPart routesColumn;
        readonly List<IPart> routeButtons = new List<IPart>();
        List<MechJebWaypointRoute> shownRoutes = new List<MechJebWaypointRoute>();
        int routesVersion = -1;
        CelestialBody routesBody;
        MechJebModuleWaypointWindow.WaypointMode? routesMode;
        float nextRouteRefresh;

        IPart settingsColumn;
        Pages lastPage = (Pages)(-1);

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            title = w.LiveTitle();
            LocalizeTitle();
            w.OnRelocalize(LocalizeTitle);
            w.TitleButtonPart("?", m.OpenPageHelp);
            alt = w.HeldKeySwitch(r, "#MechJeb_NewUI_WpAltSwitch", "#MechJeb_NewUI_WpAltSwitch_tooltip", () => GameSettings.MODIFIER_KEY.GetKey(), //Alt
                () => altSwitch, v => altSwitch = v);

            IPart waypoints = KodeWindow.Panel(r);
            w.Visible(waypoints, () => m._showPage == Pages.WAYPOINTS);
            BuildWaypointsPage(w, waypoints);

            IPart settings = KodeWindow.Panel(r);
            w.Visible(settings, () => m._showPage == Pages.SETTINGS);
            BuildSettingsPage(w, settings);

            IPart routes = KodeWindow.Panel(r);
            w.Visible(routes, () => m._showPage == Pages.ROUTES);
            BuildRoutesPage(w, routes);
        }

        // ---------------- waypoints page ----------------

        void BuildWaypointsPage(KodeWindow w, IPart page)
        {
            IPart empty = KodeWindow.Paragraph(page, "#MechJeb_NewUI_NoWaypoints"); //No waypoints: Add Waypoint, then click the map.
            KodeWindow.ToneText(empty, KodeWindow.Tone.Dim);
            w.Visible(empty, () => Ap == null || Ap.Waypoints.Count == 0);

            // each waypoint on two lines, "[1] - <name and place> - R: 5.0 m" then its speeds, distance and ETA; the selected one
            // green with its edit rows, a quicksave yellow, the one the rover drives to filled
            wpList = DetailList.On(w, page, ListHeight, Ap?.Waypoints.Count ?? 0, new DetailListRows
            {
                Count = () => Math.Min(Ap?.Waypoints.Count ?? 0, rowDist.Count),
                Name = i => NameWithCoords(i, Ap.Waypoints[i]),
                First = (t, i) => t.Append("R: ").Append(Ap.Waypoints[i].Radius, 1).Append(" m"),
                Second = (t, i) => t.Append("S: ").Append(rowMinSpeed[i], 0).Append(" ~ ").Append(rowMaxSpeed[i], 0).Append(" - D: ").AppendSI(rowDist[i], -1)
                    .Append("m - ETA: ").AppendDHMS(rowEta[i], 0),
                Click = i => m.WaypointClicked(i, Alt),
                Selected = () => m.SelIndex,
                Current = () => Ap != null ? Ap.WaypointIndex : -1,
                Marked = i => Ap.Waypoints[i].Quicksave,
                SelectedMark = "#MechJeb_NewUI_WpSelectedMark", //selected
                CurrentMark = "#MechJeb_NewUI_WpCurrentMark" //current
            }, panel => BuildEditPanel(w, panel));

            BuildWaypointButtons(w, page);
        }

        // the selected waypoint's edit rows
        void BuildEditPanel(KodeWindow w, IPart panel)
        {
            IPart limits = KodeWindow.Row(panel);
            KodeWindow.Label(limits, "#MechJeb_NewUI_WpRadius"); //Radius:
            EditFields.Field(w, limits, () => m._tmpRadius, SetRadius, 50);
            KodeWindow.Button(limits, "#MechJeb_NewUI_WpRadiusToRest", () => m.RadiusToRest(m.SelIndex)); //A
            KodeWindow.Label(limits, "#MechJeb_NewUI_WpSpeed"); //- Speed:
            EditFields.Field(w, limits, () => m._tmpMinSpeed, SetMinSpeed, 40, label: "#MechJeb_NewUI_Label_MinSpeed"); //Min speed
            KodeWindow.Button(limits, "#MechJeb_NewUI_WpMinSpeedToRest", () => m.MinSpeedToRest(m.SelIndex)); //A
            KodeWindow.Label(limits, " - ");
            EditFields.Field(w, limits, () => m._tmpMaxSpeed, SetMaxSpeed, 40, label: "#MechJeb_NewUI_Label_MaxSpeed"); //Max speed
            KodeWindow.Button(limits, "#MechJeb_NewUI_WpMaxSpeedToRest", () => m.MaxSpeedToRest(m.SelIndex)); //A
            KodeWindow.FlexibleSpace(limits);
            IPart qs = KodeWindow.Button(limits, "#MechJeb_NewUI_WpQuicksave", () => m.ToggleQuicksave(m.SelIndex, Alt)); //QS
            w.ToneText(qs, () => SelectedWaypoint()?.Quicksave == true ? KodeWindow.Tone.Warn : KodeWindow.Tone.Normal, true);

            IPart coords = KodeWindow.Row(panel);
            KodeWindow.Label(coords, "#MechJeb_NewUI_WpLat"); //Lat
            EditFields.Field(w, coords, () => m._tmpLat, SetLat, 125, label: "#MechJeb_Latitude"); //Latitude
            KodeWindow.Label(coords, "-");
            KodeWindow.Label(coords, "#MechJeb_NewUI_WpLon"); //Lon
            EditFields.Field(w, coords, () => m._tmpLon, SetLon, 125, label: "#MechJeb_Longitude"); //Longitude
        }

        // the edit panel's fields: the typed text kept, the selected waypoint's value written when it parses
        void SetRadius(string s)
        {
            m._tmpRadius = s;
            Selected(wp => { if (MechJebModuleWaypointWindow.TryParseNonNegative(s, out float v)) wp.Radius = v; });
        }

        void SetMinSpeed(string s)
        {
            m._tmpMinSpeed = s;
            Selected(wp => { if (MechJebModuleWaypointWindow.TryParseNonNegative(s, out float v)) wp.MinSpeed = v; });
        }

        void SetMaxSpeed(string s)
        {
            m._tmpMaxSpeed = s;
            Selected(wp => { if (MechJebModuleWaypointWindow.TryParseNonNegative(s, out float v)) wp.MaxSpeed = v; });
        }

        void SetLat(string s)
        {
            m._tmpLat = s;
            Selected(wp => { if (MechJebModuleWaypointWindow.TryParseCoord(s, false, out double v)) wp.Latitude = v; });
        }

        void SetLon(string s)
        {
            m._tmpLon = s;
            Selected(wp => { if (MechJebModuleWaypointWindow.TryParseCoord(s, true, out double v)) wp.Longitude = v; });
        }

        void BuildWaypointButtons(KodeWindow w, IPart page)
        {
            IPart buttons = KodeWindow.Row(page);
            RoverUi.DynButton(w, buttons, () => Alt ? "#MechJeb_NewUI_WpReverse" : !m._waitingForPick ? "#MechJeb_NewUI_WpAdd" : "#MechJeb_NewUI_WpAbortAdd", //Reverse, Add Waypoint, Abort Adding
                () => m.AddOrReverse(Alt), 110);
            KodeWindow.PreferredWidth(KodeWindow.Button(buttons, "#MechJeb_NewUI_WpRemove", () => m.RemoveOrClear(false)), 65); //Remove
            KodeWindow.PreferredWidth(KodeWindow.Button(buttons, "#MechJeb_NewUI_WpClear", () => m.RemoveOrClear(true)), 50); //Clear
            RoverUi.DynButton(w, buttons, () => Alt ? "#MechJeb_NewUI_WpTop" : "#MechJeb_NewUI_WpUp", () => m.MoveUp(Alt), 57); //Top, Up
            RoverUi.DynButton(w, buttons, () => Alt ? "#MechJeb_NewUI_WpBottom" : "#MechJeb_NewUI_WpDown", () => m.MoveDown(Alt), 57); //Bottom, Down
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpRoutes", m.ShowRoutesPage, true); //Routes
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpSettings", m.ShowSettingsPage, true); //Settings
        }

        /// <summary>Runs an action on the selected waypoint, if there is one.</summary>
        MechJebWaypoint SelectedWaypoint()
        {
            List<MechJebWaypoint> wps = Ap?.Waypoints;
            int i = m.SelIndex;
            return wps != null && i >= 0 && i < wps.Count ? wps[i] : null;
        }

        void Selected(Action<MechJebWaypoint> action)
        {
            MechJebWaypoint wp = SelectedWaypoint();
            if (wp != null) action(wp);
        }

        /// <summary>The waypoints' list (for tests: <see cref="DetailList.Rows"/> is its virtual list).</summary>
        public DetailList WaypointList => wpList;

        // each waypoint's speeds and running distance and ETA from the last per-frame pass, so a row bound between two passes
        // (a scroll, in LateUpdate) shows its waypoint at once
        readonly List<double> rowDist = new List<double>(), rowEta = new List<double>(), rowMaxSpeed = new List<double>();
        readonly List<float> rowMinSpeed = new List<float>();

        // a waypoint's name with its coordinates, made again only when something it shows changed
        sealed class NameCache
        {
            public string Name, Vessel, NameWithCoords;
            public double Lat = double.NaN, Lon = double.NaN;
        }

        readonly List<NameCache> names = new List<NameCache>();

        string NameWithCoords(int i, MechJebWaypoint wp)
        {
            NameCache c = names[i];
            string vessel = wp.Target is null ? null : wp.Target.vesselName;
            if (c.NameWithCoords == null || c.Lat != wp.Latitude || c.Lon != wp.Longitude || c.Name != wp.Name || c.Vessel != vessel)
            {
                c.Lat = wp.Latitude;
                c.Lon = wp.Longitude;
                c.Name = wp.Name;
                c.Vessel = vessel;
                c.NameWithCoords = wp.GetNameWithCoords();
            }
            return c.NameWithCoords;
        }

        void UpdateWaypointsPage()
        {
            List<MechJebWaypoint> wps = Ap.Waypoints;
            int n = wps.Count;
            if (m.SelIndex >= n) m.SelIndex = -1;

            // the totals need every waypoint; the list writes only the rows it shows
            while (rowDist.Count < n)
            {
                rowDist.Add(0);
                rowEta.Add(0);
                rowMaxSpeed.Add(0);
                rowMinSpeed.Add(0);
                names.Add(new NameCache());
            }
            double eta = 0, dist = 0;
            for (int i = 0; i < n; i++)
            {
                m.AccumulateStats(i, wps[i], ref eta, ref dist, out double maxSpeed, out float minSpeed);
                rowDist[i] = dist;
                rowEta[i] = eta;
                rowMaxSpeed[i] = maxSpeed;
                rowMinSpeed[i] = minSpeed;
            }
            statDist = dist;
            statEta = eta;

            // a list whose rows were made for another count asks for the window again
            if (!wpList.Sync(n))
            {
                RebuildRequested = true;
                return;
            }

            // scroll to the current waypoint when it changes and nothing is selected: its top 160 px down the list
            if (m.SelIndex == -1 && Ap.WaypointIndex > -1 && m._lastIndex != Ap.WaypointIndex && Ap.WaypointIndex < n)
                wpList.ScrollTo(Ap.WaypointIndex, 160);
            m._lastIndex = Ap.WaypointIndex;
        }

        // ---------------- settings page ----------------

        void BuildSettingsPage(KodeWindow w, IPart page)
        {
            MechJebModuleCustomWindowEditor ed = Core.GetComputerModule<MechJebModuleCustomWindowEditor>();
            // "Settings": the page's name, as its button and the title say it. Rover: PID and traction
            settingsColumn = KodeWindow.ScrollColumn(page, ListHeight, 2, label: "Settings");
            IPart rover = KodeWindow.Row(settingsColumn);
            IPart left = KodeWindow.Panel(rover);
            RoverUi.EditableRow(w, left, ed, "Editable:RoverController.hPIDp");
            RoverUi.EditableRow(w, left, ed, "Editable:RoverController.hPIDi");
            RoverUi.EditableRow(w, left, ed, "Editable:RoverController.hPIDd");
            RoverUi.EditableRow(w, left, ed, "Editable:RoverController.terrainLookAhead");
            RoverUi.EditableRow(w, left, ed, "Editable:RoverController.tractionLimit");
            IPart right = KodeWindow.Panel(rover);
            RoverUi.EditableRow(w, right, ed, "Editable:RoverController.sPIDp");
            RoverUi.EditableRow(w, right, ed, "Editable:RoverController.sPIDi");
            RoverUi.EditableRow(w, right, ed, "Editable:RoverController.sPIDd");
            RoverUi.EditableRow(w, right, ed, "Editable:RoverController.turnSpeed");
            RoverUi.ValueRow(w, right, ed, "Value:RoverController.traction", () => Ap?.traction ?? 0, "100 %");

            IPart buttons = KodeWindow.Row(page);
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpWaypoints", m.ShowWaypointsPage, true); //Waypoints
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpRoutes", m.ShowRoutesPage, true); //Routes
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpHelp", m.ToggleHelpWindow, true); //Help
        }

        // ---------------- routes page ----------------

        void BuildRoutesPage(KodeWindow w, IPart page)
        {
            routesVersion = MechJebWaypointRoutes.Version;
            routesBody = m.Vessel != null ? m.Vessel.mainBody : null;
            routesMode = m.Mode;
            shownRoutes = routesBody != null ? m.BodyRoutes() : new List<MechJebWaypointRoute>();
            nextRouteRefresh = Time.unscaledTime + 1f;

            routesColumn = KodeWindow.ScrollColumn(page, ListHeight, 2, label: "Routes"); // the page's name, as its button and the title say it
            routeButtons.Clear();
            for (int i = 0; i < shownRoutes.Count; i++)
            {
                int index = i;
                IPart line = KodeWindow.Row(routesColumn);
                // green: the route Load acts on
                IPart route = KodeWindow.AlignLeft(KodeWindow.Button(line, "", () => m.RouteClicked(index), true));
                KodeWindow.SetRawText(route, shownRoutes[i].Name + " - " + shownRoutes[i].Stats);
                w.ToneText(route, () => m._saveIndex == index ? KodeWindow.Tone.Good : KodeWindow.Tone.Normal, true);
                w.StateMark(line, "#MechJeb_NewUI_WpSelectedMark", () => m._saveIndex == index); //selected
                routeButtons.Add(route);
                // the Delete button belongs to the selected route only
                IPart delete = KodeWindow.PreferredWidth(KodeWindow.Button(line, "#MechJeb_NewUI_WpDelete", () => //Delete
                {
                    if (index < shownRoutes.Count) m.DeleteRoute(shownRoutes[index].Name);
                }), 70);
                w.Visible(delete, () => m._saveIndex == index);
            }

            IPart buttons = KodeWindow.Row(page);
            EditFields.Field(w, buttons, () => m._saveName, s => m._saveName = s, 150, label: "#MechJeb_NewUI_Label_RouteName", kind: FieldKind.Text); //Route name
            KodeWindow.PreferredWidth(KodeWindow.Button(buttons, "#MechJeb_NewUI_WpSave", m.SaveCurrentRoute), 50); //Save
            RoverUi.DynButton(w, buttons, () => Alt ? "#MechJeb_NewUI_WpRouteAdd" : "#MechJeb_NewUI_WpRouteLoad", () => m.LoadSelectedRoute(Alt), 50); //Add, Load
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpWaypoints", m.ShowWaypointsPage, true); //Waypoints
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpSettings", m.ShowSettingsPage, true); //Settings
        }

        // the routes' rows are made for the routes there were: the window is built again when they, the body or the mode change
        void UpdateRoutesPage()
        {
            CelestialBody body = m.Vessel != null ? m.Vessel.mainBody : null;
            if (routesVersion != MechJebWaypointRoutes.Version || routesBody != body || routesMode != m.Mode)
            {
                RebuildRequested = true;
                return;
            }
            // the routes' stats follow their waypoints (a target's position moves): their texts now and then
            if (Time.unscaledTime < nextRouteRefresh) return;
            nextRouteRefresh = Time.unscaledTime + 1f;
            for (int i = 0; i < routeButtons.Count && i < shownRoutes.Count; i++)
                KodeWindow.SetRawText(routeButtons[i], shownRoutes[i].Name + " - " + shownRoutes[i].Stats);
        }

        // ---------------- per frame ----------------

        protected override void BeforeSync()
        {
            if (Ap == null) return;

            // the click on the terrain or the map that "Add Waypoint" waits for
            m.ProcessWaypointPick(Alt);

            Pages page = m._showPage;
            if (wpList == null) return;
            if (page != lastPage)
            {
                // IMGUI resets the shared scroll position when the page changes
                lastPage = page;
                if (page == Pages.WAYPOINTS) wpList.ScrollToTop();
                else KodeWindow.ScrollToTop(page == Pages.SETTINGS ? settingsColumn : routesColumn);
            }

            switch (page)
            {
                case Pages.WAYPOINTS:
                    UpdateWaypointsPage();
                    break;
                case Pages.SETTINGS:
                    m.SettingsPageTick();
                    break;
                case Pages.ROUTES:
                    UpdateRoutesPage();
                    break;
            }

            if (!RebuildRequested) UpdateTitle(page);
        }

        // the title's words in the current language; the title is made again at its next update
        void LocalizeTitle()
        {
            titleRover = Localizer.Format("#MechJeb_NewUI_WpTitleRover"); //Rover waypoints
            titlePlane = Localizer.Format("#MechJeb_NewUI_WpTitlePlane"); //Plane waypoints
            titleDistance = Localizer.Format("#MechJeb_NewUI_WpTitleDistance"); //Distance
            titleEta = Localizer.Format("#MechJeb_NewUI_WpTitleEta"); //ETA
            titleSettings = Localizer.Format("#MechJeb_NewUI_WpSettings"); //Settings
            titleRoutesBody = null;
            titledPage = (Pages)(-1);
        }

        void UpdateTitle(Pages page)
        {
            if (page == titledPage && Time.unscaledTime < nextTitle) return;
            titledPage = page;
            nextTitle = Time.unscaledTime + 0.25f;

            title.Clear().Append(m.Mode == MechJebModuleWaypointWindow.WaypointMode.ROVER ? titleRover : titlePlane);
            switch (page)
            {
                case Pages.WAYPOINTS:
                    if (Ap.Waypoints.Count > 0)
                        title.Append(" - ").Append(titleDistance).Append(": ").AppendSI(statDist, -1).Append("m - ").Append(titleEta).Append(": ")
                            .AppendDHMS(statEta, 0);
                    break;
                case Pages.SETTINGS:
                    title.Append(" - ").Append(titleSettings);
                    break;
                case Pages.ROUTES:
                    // made again only when the body changes
                    CelestialBody body = m.Vessel.mainBody;
                    if (body != titleRoutesBody)
                    {
                        titleRoutesBody = body;
                        titleRoutes = Localizer.Format("#MechJeb_NewUI_WpTitleRoutes", body.displayName.LocalizeRemoveGender()); //Routes for <<1>>
                    }
                    title.Append(" - ").Append(titleRoutes);
                    break;
            }
            title.Commit();
        }

        MechJebCore Core => m.Core;
    }
}
