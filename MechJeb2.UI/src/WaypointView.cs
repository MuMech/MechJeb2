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
        // the modifier key held, or a headless window's Alt switch (a page holds no key)
        bool Alt => (builtHeadless && headlessAlt) || GameSettings.MODIFIER_KEY.GetKey();
        bool builtHeadless;
        // kept across the rebuilds that Add, Remove and Load ask for (a new view each), as the Shortcuts window keeps its filter
        static bool headlessAlt;

        // title (the module's GetName: "<mode> Waypoints - <page info>"), updated a few times a second
        TMP_Text titleLabel;
        CharText title;
        float nextTitle;
        Pages titledPage = (Pages)(-1);
        double statDist, statEta;
        // the title's words, localized when the window is built and on a language switch
        string titleRover, titlePlane, titleDistance, titleEta, titleSettings, titleRoutes;
        CelestialBody titleRoutesBody;

        // waypoints page
        VirtualList<WpRow> wpList;
        Layout editPanel;
        float editPanelHeight = -1; // measured when first shown and after a restyle
        int panelFor = -2;
        int panelVersion = -1;

        // routes page
        ScrollView routeScroll;
        Layout routeContent;
        readonly List<RouteRow> routeRows = new List<RouteRow>();
        List<MechJebWaypointRoute> shownRoutes = new List<MechJebWaypointRoute>();
        int routesVersion = -1;
        CelestialBody routesBody;
        MechJebModuleWaypointWindow.WaypointMode? routesMode;
        float nextRouteRefresh;

        ScrollView settingsScroll;
        Pages lastPage = (Pages)(-1);

        public class WpRow
        {
            public Layout Item;
            public TMP_Text Label;
            // the label's colour: the button's text, green while selected, yellow for a quicksave (the skin's button-tone-text)
            public StyledPart LabelTone;
            public StyledPart Background;
            public CharText Text;
            public int Tone = -1; // 0 normal, 1 selected, 2 quicksave
            public bool Current;
            // GetNameWithCoords is only rebuilt when something it shows changed
            public string Name, Vessel, NameWithCoords;
            public double Lat = double.NaN, Lon = double.NaN;
        }

        class RouteRow
        {
            // the row and its Delete button, shown and hidden per frame
            public GameObject Item;
            public UIButton Button;
            public GameObject Delete;
            public bool Shown = true;
            public bool DeleteShown = true;
        }

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            if (w.IsHeadlessWindow)
            {
                BuildHeadless(w, r);
                return;
            }

            // the title text is the first child of the title bar; the "?" button goes in front of it afterwards
            titleLabel = w.TitleRow.transform.GetChild(0).GetComponent<TMP_Text>();
            title = new CharText(titleLabel);
            LocalizeTitle();
            w.Behaviour.AddRelocalize(LocalizeTitle);
            w.TitleButton("?", m.OpenPageHelp);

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
            wpList = new VirtualList<WpRow>(w, KodeWindow.UI(page), ListHeight, 0, CreateRow, row => row.Item.rectTransform, BindRow, 2);

            // the selected waypoint's edit panel: under the selected row, which the list makes taller by the panel's height (on uGUI
            // objects: the list's content is the list's own, with no parts)
#pragma warning disable CS0618 // the edit panel is in the virtual list's content, which the list owns: no parts there
            editPanel = KodeWindow.Panel(wpList.Content);
            editPanel.Spacing(1);
            RectTransform pr = editPanel.rectTransform;
            pr.anchorMin = new Vector2(0, 1);
            pr.anchorMax = new Vector2(1, 1);
            pr.pivot = new Vector2(0.5f, 1);
            KodeWindow.Styled(editPanel.gameObject, th => editPanelHeight = -1);
            w.Behaviour.AddRelocalize(() => editPanelHeight = -1);

            Layout limits = KodeWindow.Row(editPanel);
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
            UIButton qs = KodeWindow.Button(limits, "#MechJeb_NewUI_WpQuicksave", () => m.ToggleQuicksave(m.SelIndex, Alt)); //QS
            w.ToneText(qs.GetComponentInChildren<TMP_Text>(), () => SelectedWaypoint()?.Quicksave == true ? KodeWindow.Tone.Warn : KodeWindow.Tone.Normal, true);

            Layout coords = KodeWindow.Row(editPanel);
            KodeWindow.Label(coords, "#MechJeb_NewUI_WpLat"); //Lat
            EditFields.Field(w, coords, () => m._tmpLat, SetLat, 125, label: "#MechJeb_Latitude"); //Latitude
            KodeWindow.Label(coords, "-");
            KodeWindow.Label(coords, "#MechJeb_NewUI_WpLon"); //Lon
            EditFields.Field(w, coords, () => m._tmpLon, SetLon, 125, label: "#MechJeb_Longitude"); //Longitude
#pragma warning restore CS0618
            editPanel.gameObject.SetActive(false);

            BuildWaypointButtons(w, page);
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

        /// <summary>The waypoints' virtual list (for tests and the agent bridge).</summary>
        public VirtualList<WpRow> WaypointList => wpList;

        WpRow CreateRow(UIObject content)
        {
            KodeWindow w = Window;
            var row = new WpRow();
            row.Item = content.Add<Layout>("Waypoint");
            row.Item.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(1);
            row.Item.FlexibleLayout(true, false);
            row.Item.Finish();

#pragma warning disable CS0618 // a row of the virtual list, which owns its content: no parts there
            UIButton b = KodeWindow.Button(row.Item, "", () =>
            {
                int index = wpList.IndexOf(row);
                if (index >= 0) m.WaypointClicked(index, Alt);
            }, true);
#pragma warning restore CS0618
            row.Label = b.GetComponentInChildren<TMP_Text>();
            // the current waypoint's button is filled green (GUI.backgroundColor) by the skin: its part's On
            row.Background = b.GetComponent<StyledPart>().PaintFill(b.GetComponent<Image>());
            row.Background.Part = StyleParts.ButtonChosen;
            // a fixed-size cell with no layout group, so the distance and ETA changing every frame don't relayout the list
            UnityEngine.Object.DestroyImmediate(b.Content.layoutGroup);
            UnityEngine.Object.DestroyImmediate(b.GetComponent<AnchorLayoutGroup>());
            RectTransform lr = row.Label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(6, 1);
            lr.offsetMax = new Vector2(-6, -1);
            row.Label.alignment = TextAlignmentOptions.TopLeft;
            row.Label.enableWordWrapping = false;
            row.Label.overflowMode = TextOverflowModes.Overflow;
            KodeWindow.Styled(b.gameObject, th => b.PreferredHeight(TextMeasure.Measure("X\nX", th).y + 4));
            row.Text = new CharText(row.Label);
            row.LabelTone = KodeWindow.TonePart(row.Label, KodeWindow.Tone.Normal, true);
            return row;
        }

        // each waypoint's speeds and running distance and ETA from the last per-frame pass, so a row bound between two passes
        // (a scroll, in LateUpdate) shows its waypoint at once
        readonly List<double> rowDist = new List<double>(), rowEta = new List<double>(), rowMaxSpeed = new List<double>();
        readonly List<float> rowMinSpeed = new List<float>();

        // a row shows another waypoint: forget what it showed and write it now
        void BindRow(WpRow row, int index)
        {
            row.NameWithCoords = null;
            row.Tone = -1;
            List<MechJebWaypoint> wps = Ap?.Waypoints;
            if (wps == null || index >= wps.Count || index >= rowDist.Count) return;
            WriteRow(row, index, wps[index]);
        }

        void WriteRow(WpRow row, int i, MechJebWaypoint wp)
        {
            row.Text.Clear().Append('[').AppendInt(i + 1).Append("] - ").Append(NameWithCoords(row, wp)).Append(" - R: ").Append(wp.Radius, 1)
                .Append(" m\n       S: ").Append(rowMinSpeed[i], 0).Append(" ~ ").Append(rowMaxSpeed[i], 0).Append(" - D: ").AppendSI(rowDist[i], -1)
                .Append("m - ETA: ").AppendDHMS(rowEta[i], 0);
            row.Text.Commit();

            int tone = i == m.SelIndex ? 1 : wp.Quicksave ? 2 : 0;
            bool current = i == Ap.WaypointIndex;
            if (tone != row.Tone || current != row.Current)
            {
                row.Tone = tone;
                row.Current = current;
                PaintRow(row);
            }
        }

        void PaintRow(WpRow row)
        {
            row.LabelTone.Part = StyleParts.Toned(StyleParts.ButtonToneText,
                row.Tone == 1 ? StatusTone.Good : row.Tone == 2 ? StatusTone.Warn : StatusTone.Normal);
            // the skin fills the current waypoint's button green (GUI.backgroundColor)
            row.Background.Set(StyleFlags.On, row.Current);
        }

        static string NameWithCoords(WpRow row, MechJebWaypoint wp)
        {
            string vessel = wp.Target is null ? null : wp.Target.vesselName;
            if (row.NameWithCoords == null || row.Lat != wp.Latitude || row.Lon != wp.Longitude || row.Name != wp.Name || row.Vessel != vessel)
            {
                row.Lat = wp.Latitude;
                row.Lon = wp.Longitude;
                row.Name = wp.Name;
                row.Vessel = vessel;
                row.NameWithCoords = wp.GetNameWithCoords();
            }
            return row.NameWithCoords;
        }

        void UpdateWaypointsPage()
        {
            List<MechJebWaypoint> wps = Ap.Waypoints;
            int n = wps.Count;
            if (m.SelIndex >= n) m.SelIndex = -1;
            wpList.SetCount(n);
            UpdateEditPanel();

            // the totals need every waypoint; only the rows in view are written
            while (rowDist.Count < n)
            {
                rowDist.Add(0);
                rowEta.Add(0);
                rowMaxSpeed.Add(0);
                rowMinSpeed.Add(0);
            }
            int first = wpList.Model.RenderFirst, last = wpList.Model.RenderLast;
            double eta = 0, dist = 0;
            for (int i = 0; i < n; i++)
            {
                MechJebWaypoint wp = wps[i];
                m.AccumulateStats(i, wp, ref eta, ref dist, out double maxSpeed, out float minSpeed);
                rowDist[i] = dist;
                rowEta[i] = eta;
                rowMaxSpeed[i] = maxSpeed;
                rowMinSpeed[i] = minSpeed;
                if (i < first || i > last) continue;
                WpRow row = wpList.RowAt(i);
                if (row != null) WriteRow(row, i, wp);
            }
            statDist = dist;
            statEta = eta;

            // scroll to the current waypoint when it changes and nothing is selected: its top 160 px down the list
            if (m.SelIndex == -1 && Ap.WaypointIndex > -1 && m._lastIndex != Ap.WaypointIndex && Ap.WaypointIndex < n)
                wpList.SetOffset(wpList.Model.RowTop(Ap.WaypointIndex) - 160);
            m._lastIndex = Ap.WaypointIndex;
        }

        /// <summary>The edit panel sits under the selected row, 1 px below its button; the list makes that row taller by the panel.</summary>
        void UpdateEditPanel()
        {
            int sel = m.SelIndex;
            if (sel != panelFor)
            {
                panelFor = sel;
                panelVersion = -1;
                editPanel.gameObject.SetActive(sel >= 0);
            }
            if (sel < 0)
            {
                wpList.SetExpanded(-1, 0);
                return;
            }
            if (editPanelHeight < 0)
            {
                // a panel under an inactive page has no layout to measure: try again once the page shows
                if (!editPanel.gameObject.activeInHierarchy) return;
                RectTransform pr = editPanel.rectTransform;
                LayoutRebuilder.ForceRebuildLayoutImmediate(pr);
                editPanelHeight = LayoutUtility.GetPreferredHeight(pr);
                pr.sizeDelta = new Vector2(0, editPanelHeight);
                panelVersion = -1;
            }
            wpList.SetExpanded(sel, editPanelHeight + 1);
            if (panelVersion == wpList.Model.GeometryVersion) return;
            panelVersion = wpList.Model.GeometryVersion;
            editPanel.rectTransform.anchoredPosition = new Vector2(0, -(wpList.Model.RowTop(sel) + wpList.Model.RowHeight + 1));
            editPanel.transform.SetAsLastSibling();
        }

        // ---------------- settings page ----------------

        void BuildSettingsPage(KodeWindow w, IPart page)
        {
            MechJebModuleCustomWindowEditor ed = Core.GetComputerModule<MechJebModuleCustomWindowEditor>();
            IPart rover;
            // a headless page's rows are in a column (the scroll view is the drawn page's look)
            if (w.IsHeadlessWindow) rover = KodeWindow.Row(SpecRecorders.Container(page, SpecKinds.Column));
            else
            {
                // the scroll view's content is a uGUI object (the part is the scroll view)
                settingsScroll = KodeWindow.ScrollList(page, ListHeight, out Layout content, 2);
                ScrollAreaView.ModelOf(settingsScroll).Label = "Settings"; // the page's name, as its button and the title say it

                // rover: PID and traction
#pragma warning disable CS0618 // the scroll list's content is not its part's body
                rover = KodeWindow.PartOf(KodeWindow.Row(content));
#pragma warning restore CS0618
            }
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
            if (w.IsHeadlessWindow) BuildRoutesHeadless(w, page);
            else
            {
                // the scroll view's content is a uGUI object (the part is the scroll view)
                routeScroll = KodeWindow.ScrollList(page, ListHeight, out routeContent, 2);
                ScrollAreaView.ModelOf(routeScroll).Label = "Routes"; // the page's name, as its button and the title say it
            }

            IPart buttons = KodeWindow.Row(page);
            EditFields.Field(w, buttons, () => m._saveName, s => m._saveName = s, 150, label: "#MechJeb_NewUI_Label_RouteName", kind: FieldKind.Text); //Route name
            KodeWindow.PreferredWidth(KodeWindow.Button(buttons, "#MechJeb_NewUI_WpSave", m.SaveCurrentRoute), 50); //Save
            RoverUi.DynButton(w, buttons, () => Alt ? "#MechJeb_NewUI_WpRouteAdd" : "#MechJeb_NewUI_WpRouteLoad", () => m.LoadSelectedRoute(Alt), 50); //Add, Load
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpWaypoints", m.ShowWaypointsPage, true); //Waypoints
            KodeWindow.Button(buttons, "#MechJeb_NewUI_WpSettings", m.ShowSettingsPage, true); //Settings
        }

        RouteRow CreateRouteRow(int index)
        {
            KodeWindow w = Window;
            var row = new RouteRow();
#pragma warning disable CS0618 // the scroll list's content is not its part's body
            IPart item = KodeWindow.PartOf(KodeWindow.Row(routeContent));
#pragma warning restore CS0618
            row.Item = KodeWindow.ObjectOf(item);
            row.Button = RoverUi.StateButton(w, item, "", () => m.RouteClicked(index), () => m._saveIndex == index);
            IPart delete = KodeWindow.Button(item, "#MechJeb_NewUI_WpDelete", () => //Delete
            {
                if (index < shownRoutes.Count) m.DeleteRoute(shownRoutes[index].Name);
            });
            KodeWindow.UI(delete).PreferredWidth(70);
            row.Delete = KodeWindow.ObjectOf(delete);
            return row;
        }

        void UpdateRoutesPage()
        {
            CelestialBody body = m.Vessel.mainBody;
            MechJebModuleWaypointWindow.WaypointMode mode = m.Mode;
            bool rebuilt = routesVersion != MechJebWaypointRoutes.Version || routesBody != body || routesMode != mode;
            // the routes' stats follow their waypoints (a target's position moves): refresh the texts now and then
            if (rebuilt || Time.unscaledTime >= nextRouteRefresh)
            {
                if (rebuilt)
                {
                    routesVersion = MechJebWaypointRoutes.Version;
                    routesBody = body;
                    routesMode = mode;
                    shownRoutes = m.BodyRoutes();
                }
                nextRouteRefresh = Time.unscaledTime + 1f;

                while (routeRows.Count < shownRoutes.Count) routeRows.Add(CreateRouteRow(routeRows.Count));
                for (int i = 0; i < routeRows.Count; i++)
                {
                    RouteRow row = routeRows[i];
                    bool show = i < shownRoutes.Count;
                    if (show != row.Shown)
                    {
                        row.Shown = show;
                        row.Item.SetActive(show);
                    }
                    if (show) row.Button.Text(shownRoutes[i].Name + " - " + shownRoutes[i].Stats);
                }
            }

            // the Delete button belongs to the selected route only
            for (int i = 0; i < routeRows.Count; i++)
            {
                RouteRow row = routeRows[i];
                bool del = row.Shown && i == m._saveIndex;
                if (del == row.DeleteShown) continue;
                row.DeleteShown = del;
                row.Delete.SetActive(del);
            }
        }

        // ---------------- headless ----------------

        // a headless window's waypoint row: the button that selects it, named by its number and place, and its stats
        sealed class HeadlessWp
        {
            public SpecNode Button;
            public CharText Stats;
            public string Name;
            public readonly WpRow Cache = new WpRow();
        }

        readonly List<HeadlessWp> headlessWps = new List<HeadlessWp>();
        readonly List<SpecNode> headlessRoutes = new List<SpecNode>();
        int headlessWpCount = -1;

        // A window with no uGUI: the title a read-out heading it, the waypoints a column of rows (each a button that selects it, as a
        // click on the drawn row does, and its stats), the selected waypoint's edit rows under the list, and the routes a column of
        // rows, each with its Delete. The rows are built for the waypoints and routes there are, and built again when they change;
        // the list's scroll, the rows' tones and the edit panel's place under its row are the drawn window's look.
        void BuildHeadless(KodeWindow w, IPart r)
        {
            builtHeadless = true;
            title = KodeWindow.LiveText(r, "", true);
            LocalizeTitle();
            w.OnRelocalize(LocalizeTitle);
            w.TitleButtonPart("?", m.OpenPageHelp);
            IPart alt = w.Toggle(r, "#MechJeb_NewUI_WpAltSwitch", () => headlessAlt, v => headlessAlt = v); //Alt
            KodeWindow.SwitchTooltip(alt, "#MechJeb_NewUI_WpAltSwitch_tooltip");

            IPart waypoints = KodeWindow.Panel(r);
            w.Visible(waypoints, () => m._showPage == Pages.WAYPOINTS);
            BuildWaypointsHeadless(w, waypoints);

            IPart settings = KodeWindow.Panel(r);
            w.Visible(settings, () => m._showPage == Pages.SETTINGS);
            BuildSettingsPage(w, settings);

            IPart routes = KodeWindow.Panel(r);
            w.Visible(routes, () => m._showPage == Pages.ROUTES);
            BuildRoutesPage(w, routes);
        }

        void BuildWaypointsHeadless(KodeWindow w, IPart page)
        {
            IPart empty = KodeWindow.Paragraph(page, "#MechJeb_NewUI_NoWaypoints"); //No waypoints: Add Waypoint, then click the map.
            w.Visible(empty, () => Ap == null || Ap.Waypoints.Count == 0);

            IPart list = SpecRecorders.Container(page, SpecKinds.Column);
            headlessWps.Clear();
            int n = Ap?.Waypoints.Count ?? 0;
            headlessWpCount = n;
            for (int i = 0; i < n; i++)
            {
                int index = i;
                IPart line = KodeWindow.Row(list);
                var row = new HeadlessWp
                {
                    Button = KodeWindow.Button(line, "[" + (i + 1) + "]", () => m.WaypointClicked(index, Alt), true).Node,
                    Stats = KodeWindow.LiveText(line, "", true)
                };
                // the drawn row's tones: the waypoint the edit rows change, and the one the rover drives to
                w.Visible(KodeWindow.Label(line, "#MechJeb_NewUI_WpSelectedMark"), () => m.SelIndex == index); //selected
                w.Visible(KodeWindow.Label(line, "#MechJeb_NewUI_WpCurrentMark"), () => Ap != null && Ap.WaypointIndex == index); //current
                headlessWps.Add(row);
            }

            // the selected waypoint's edit rows, as the drawn panel under its row
            IPart edit = KodeWindow.Panel(page);
            w.Visible(edit, () => SelectedWaypoint() != null);
            IPart limits = KodeWindow.Row(edit);
            KodeWindow.Label(limits, "#MechJeb_NewUI_WpRadius"); //Radius:
            EditFields.Field(w, limits, () => m._tmpRadius, SetRadius, 50);
            KodeWindow.Button(limits, "#MechJeb_NewUI_WpRadiusToRest", () => m.RadiusToRest(m.SelIndex)); //A
            KodeWindow.Label(limits, "#MechJeb_NewUI_WpSpeed"); //- Speed:
            EditFields.Field(w, limits, () => m._tmpMinSpeed, SetMinSpeed, 40, label: "#MechJeb_NewUI_Label_MinSpeed"); //Min speed
            KodeWindow.Button(limits, "#MechJeb_NewUI_WpMinSpeedToRest", () => m.MinSpeedToRest(m.SelIndex)); //A
            KodeWindow.Label(limits, " - ");
            EditFields.Field(w, limits, () => m._tmpMaxSpeed, SetMaxSpeed, 40, label: "#MechJeb_NewUI_Label_MaxSpeed"); //Max speed
            KodeWindow.Button(limits, "#MechJeb_NewUI_WpMaxSpeedToRest", () => m.MaxSpeedToRest(m.SelIndex)); //A
            KodeWindow.Button(limits, "#MechJeb_NewUI_WpQuicksave", () => m.ToggleQuicksave(m.SelIndex, Alt)); //QS
            IPart coords = KodeWindow.Row(edit);
            KodeWindow.Label(coords, "#MechJeb_NewUI_WpLat"); //Lat
            EditFields.Field(w, coords, () => m._tmpLat, SetLat, 125, label: "#MechJeb_Latitude"); //Latitude
            KodeWindow.Label(coords, "-");
            KodeWindow.Label(coords, "#MechJeb_NewUI_WpLon"); //Lon
            EditFields.Field(w, coords, () => m._tmpLon, SetLon, 125, label: "#MechJeb_Longitude"); //Longitude

            BuildWaypointButtons(w, page);
        }

        void BuildRoutesHeadless(KodeWindow w, IPart page)
        {
            routesVersion = MechJebWaypointRoutes.Version;
            routesBody = m.Vessel != null ? m.Vessel.mainBody : null;
            routesMode = m.Mode;
            shownRoutes = routesBody != null ? m.BodyRoutes() : new List<MechJebWaypointRoute>();
            nextRouteRefresh = Time.unscaledTime + 1f;

            IPart list = SpecRecorders.Container(page, SpecKinds.Column);
            headlessRoutes.Clear();
            for (int i = 0; i < shownRoutes.Count; i++)
            {
                int index = i;
                IPart line = KodeWindow.Row(list);
                headlessRoutes.Add(KodeWindow.Button(line, shownRoutes[i].Name + " - " + shownRoutes[i].Stats, () => m.RouteClicked(index), true).Node);
                // the drawn button's tone: the route Load acts on
                w.Visible(KodeWindow.Label(line, "#MechJeb_NewUI_WpSelectedMark"), () => m._saveIndex == index); //selected
                // the Delete button belongs to the selected route only
                IPart delete = KodeWindow.Button(line, "#MechJeb_NewUI_WpDelete", () => //Delete
                {
                    if (index < shownRoutes.Count) m.DeleteRoute(shownRoutes[index].Name);
                });
                w.Visible(delete, () => m._saveIndex == index);
            }
        }

        // a headless window's rows: their texts written, or the window built again when the waypoints or routes changed
        void SyncHeadless(Pages page)
        {
            switch (page)
            {
                case Pages.WAYPOINTS:
                    List<MechJebWaypoint> wps = Ap.Waypoints;
                    int n = wps.Count;
                    if (n != headlessWpCount)
                    {
                        RebuildRequested = true;
                        return;
                    }
                    if (m.SelIndex >= n) m.SelIndex = -1;
                    double eta = 0, dist = 0;
                    for (int i = 0; i < n; i++)
                    {
                        MechJebWaypoint wp = wps[i];
                        m.AccumulateStats(i, wp, ref eta, ref dist, out double maxSpeed, out float minSpeed);
                        HeadlessWp row = headlessWps[i];
                        string name = NameWithCoords(row.Cache, wp);
                        if (!ReferenceEquals(name, row.Name))
                        {
                            row.Name = name;
                            row.Button.Text = "[" + (i + 1) + "] - " + name;
                        }
                        row.Stats.Clear().Append("R: ").Append(wp.Radius, 1).Append(" m - S: ").Append(minSpeed, 0).Append(" ~ ").Append(maxSpeed, 0)
                            .Append(" - D: ").AppendSI(dist, -1).Append("m - ETA: ").AppendDHMS(eta, 0);
                        row.Stats.Commit();
                    }
                    statDist = dist;
                    statEta = eta;
                    m._lastIndex = Ap.WaypointIndex;
                    break;
                case Pages.SETTINGS:
                    m.SettingsPageTick();
                    break;
                case Pages.ROUTES:
                    CelestialBody body = m.Vessel != null ? m.Vessel.mainBody : null;
                    if (routesVersion != MechJebWaypointRoutes.Version || routesBody != body || routesMode != m.Mode)
                    {
                        RebuildRequested = true;
                        return;
                    }
                    // the routes' stats follow their waypoints (a target's position moves): their texts now and then
                    if (Time.unscaledTime < nextRouteRefresh) return;
                    nextRouteRefresh = Time.unscaledTime + 1f;
                    for (int i = 0; i < headlessRoutes.Count && i < shownRoutes.Count; i++)
                        headlessRoutes[i].Text = shownRoutes[i].Name + " - " + shownRoutes[i].Stats;
                    break;
            }
        }

        // ---------------- per frame ----------------

        protected override void BeforeSync()
        {
            if (Ap == null) return;

            // the click on the terrain or the map that "Add Waypoint" waits for
            m.ProcessWaypointPick(Alt);

            Pages page = m._showPage;
            if (Window != null && Window.IsHeadlessWindow)
            {
                SyncHeadless(page);
                if (!RebuildRequested) UpdateTitle(page);
                return;
            }
            if (page != lastPage)
            {
                // IMGUI resets the shared scroll position when the page changes
                lastPage = page;
                if (page == Pages.WAYPOINTS) wpList.SetOffset(0);
                else (page == Pages.SETTINGS ? settingsScroll : routeScroll).Content.rectTransform.anchoredPosition = Vector2.zero;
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

            UpdateTitle(page);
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
