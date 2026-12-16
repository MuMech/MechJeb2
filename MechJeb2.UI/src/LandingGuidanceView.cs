using System;
using System.Collections.Generic;
using KodeKit;
using KodeUI;
using KSP.Localization;
using MechJebLibBindings;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MuMech.MechJebModuleThrustController;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleLandingGuidance ("Landing Guidance") in KodeKit, including the
    /// landing prediction block of DrawGUITogglePredictions (LandingPredictionsBlock, shared with the custom windows).
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleLandingGuidance))]
    public class LandingGuidanceView : KodeView
    {
        readonly MechJebModuleLandingGuidance guidance;

        public LandingGuidanceView(MechJebModuleLandingGuidance guidance) : base(guidance) => this.guidance = guidance;

        protected override float MinWidth => 200;

        MechJebCore Core => guidance.Core;
        CelestialBody Body => Core.vessel != null ? Core.vessel.mainBody : null;
        bool LandedOrSplashed => Core.vessel != null && Core.vessel.LandedOrSplashed;
        // a point on this body to land at: a vessel in flight or a target on another body has none
        bool HasPositionTarget => Core.Target != null && Core.Target.SurfaceTargetExists(Body);
        // names of the landing sites of the current body, cached until the body or the list changes, and where they are in
        // the list: the KSC sites move once the game knows its buildings, so the position is read when a site is set
        string[] siteNames = new string[0];
        CelestialBody siteBody;
        int siteCount = -1;
        readonly List<int> siteIndexes = new List<int>();

        string[] SiteNames()
        {
            CelestialBody body = Body;
            List<MechJebLandingSites.LandingSite> all = MechJebLandingSites.Sites;
            int count = all?.Count ?? 0;
            if (body == siteBody && count == siteCount) return siteNames;

            siteBody = body;
            siteCount = count;
            siteIndexes.Clear();
            for (int i = 0; i < count; i++)
                if (all[i].Body == body)
                    siteIndexes.Add(i);
            siteNames = new string[siteIndexes.Count];
            for (int i = 0; i < siteIndexes.Count; i++) siteNames[i] = all[siteIndexes[i]].Name;
            return siteNames;
        }

        // biome of the target, only looked up when the coordinates change
        double biomeLat = double.NaN, biomeLon = double.NaN;
        CelestialBody biomeBody;
        string biome = "";

        string TargetBiome()
        {
            CelestialBody body = Core.Target.targetBody;
            double lat = Core.Target.targetLatitude, lon = Core.Target.targetLongitude;
            if (lat != biomeLat || lon != biomeLon || body != biomeBody)
            {
                biomeLat = lat;
                biomeLon = lon;
                biomeBody = body;
                biome = body != null ? body.GetExperimentBiomeSafe(lat, lon) ?? "" : "";
            }

            return biome;
        }

        // the terrain height runs the body's PQS: asked again only when the target or the body changes
        CelestialBody aslBody;
        double aslLat = double.NaN, aslLon = double.NaN, asl;

        double TargetAsl()
        {
            CelestialBody body = Body;
            double lat = Core.Target.targetLatitude, lon = Core.Target.targetLongitude;
            if (body == aslBody && lat.Equals(aslLat) && lon.Equals(aslLon)) return asl;
            aslBody = body;
            aslLat = lat;
            aslLon = lon;
            asl = body.TerrainAltitude(lat, lon);
            return asl;
        }

        void Move(bool latitude, double meters)
        {
            double alt = TargetAsl();
            if (latitude) guidance.MoveByMeter(ref Core.Target.targetLatitude, meters, alt, false);
            else guidance.MoveByMeter(ref Core.Target.targetLongitude, meters, alt, true);
        }

        /// <summary>ASL, ground slope and biome of the target, filled every frame without allocating; returns the labels.</summary>
        UIText[] TargetReadouts(KodeWindow w, UIObject target)
        {
            Layout asl = KodeWindow.Row(target);
            UIText height = GuidanceUi.Live(w, asl, "ASL: -1.234 km", true, ct => ct.Append("ASL: ").AppendSI(TargetAsl()).Append('m'),
                () => HasPositionTarget);
            UIText slope = GuidanceUi.Live(w, asl, "88.8°", false, ct => ct.Append(Core.Target.TargetSlope, 1).Append('°'), () => HasPositionTarget);
            Tooltips.Add(slope.gameObject, "#MechJeb_NewUI_TargetSlope_tooltip"); //Steepest slope of the ground at the target.
            UIText biome = GuidanceUi.Live(w, asl, "Shores of the Northern Sea", true, ct => ct.Append(TargetBiome()), () => HasPositionTarget);
            return new[] { height, slope, biome };
        }

        /// <summary>Pick on map, then Enter coordinates (no target yet) or Clear target, on one row.</summary>
        void TargetButtons(KodeWindow w, UIObject parent, bool flexible)
        {
            Layout r = KodeWindow.Row(parent);
            KodeWindow.Button(r, "#MechJeb_NewUI_PickOnMap", () => Core.Target.PickPositionTargetOnMap(), flexible); //Pick on map
            UIButton enter = KodeWindow.Button(r, "#MechJeb_NewUI_EnterCoordinates", () => //Enter coordinates
                Core.Target.SetPositionTarget(Body, Core.Target.targetLatitude, Core.Target.targetLongitude), flexible);
            w.Visible(enter.gameObject, () => !HasPositionTarget);
            // Clear target, except while the landing autopilot flies to it
            UIButton clear = KodeWindow.Button(r, "#MechJeb_LandingGuidance_buttonClear", () => Core.Target.Unset(), flexible); //Clear target
            w.Visible(clear.gameObject, () => HasPositionTarget);
            GuidanceUi.Enable(w, clear, () => Core.Landing == null || !Core.Landing.Enabled);
        }

        /// <summary>The landing sites list and its "Set" button (shown when there are sites).</summary>
        void SiteRow(KodeWindow w, UIObject r)
        {
            Layout siteRow = KodeWindow.Row(r);
            new ComboBox(w, siteRow, () => guidance._landingSiteIdx, i => guidance._landingSiteIdx = i, SiteNames, name: "#MechJeb_NewUI_Label_LandingSite") { Filter = true }; //Landing site // typeable once long (a pack's sites)
            UIButton set = KodeWindow.Button(siteRow, "#MechJeb_NewUI_SetSite", () => //Set
            {
                SiteNames();
                if (siteIndexes.Count == 0) return;
                MechJebLandingSites.UseRealKscSites();
                MechJebLandingSites.LandingSite site =
                    MechJebLandingSites.Sites[siteIndexes[Mathf.Clamp(guidance._landingSiteIdx, 0, siteIndexes.Count - 1)]];
                Core.Target.SetPositionTarget(Body, site.Latitude, site.Longitude);
            });
            Tooltips.Add(set.gameObject, "#MechJeb_NewUI_SetSite_tooltip"); //Make the chosen landing site the target.
            w.Visible(siteRow.gameObject, () => SiteNames().Length > 0);
        }

        /// <summary>Abort while landing; Land at target / Land somewhere otherwise.</summary>
        void LandButtons(KodeWindow w, UIObject p, bool flexible)
        {
            UIButton abort = KodeWindow.Button(p, "#MechJeb_LandingGuidance_button3", () => Core.Landing.StopLanding(), ButtonRole.Danger, flexible); //Abort autoland
            w.Visible(abort.gameObject, () => Core.Landing != null && Core.Landing.Enabled);
            Layout land = KodeWindow.Row(p);
            w.Visible(land.gameObject, () => Core.Landing != null && !Core.Landing.Enabled);
            UIButton atTarget = KodeWindow.Button(land, "#MechJeb_LandingGuidance_button4", () => Core.Landing.LandAtPositionTarget(guidance),
                true); //Land at target
            // the main action's colour only while it can be pressed: a disabled button is grey whatever its role
            w.BindRole(atTarget, () => CanLandAtTarget ? ButtonRole.Primary : ButtonRole.Normal);
            GuidanceUi.Enable(w, atTarget, () => CanLandAtTarget);
            UIButton somewhere = KodeWindow.Button(land, "#MechJeb_LandingGuidance_button5", () => Core.Landing.LandUntargeted(guidance), true); //Land somewhere
            GuidanceUi.Enable(w, somewhere, () => !LandedOrSplashed);

            // why a land button is off
            string landed = Localizer.Format("#MechJeb_NewUI_LandedNothingToLand"), noTarget = Localizer.Format("#MechJeb_NewUI_LandNeedsTarget");
            UIText reason = KodeWindow.WrapToWidth(w.BoundLabel(p, () => LandedOrSplashed ? landed : noTarget, true));
            KodeWindow.ToneText(reason, KodeWindow.Tone.Dim);
            w.Visible(reason.gameObject, () => Core.Landing != null && !Core.Landing.Enabled && (LandedOrSplashed || !HasPositionTarget));
        }

        bool CanLandAtTarget => HasPositionTarget && !LandedOrSplashed;

        static readonly string[] phaseKeys =
        {
            "#MechJeb_NewUI_LandingPhaseDeorbit", "#MechJeb_NewUI_LandingPhaseCoast", "#MechJeb_NewUI_LandingPhaseBrake",
            "#MechJeb_NewUI_LandingPhaseDescend"
        }; //Deorbit, Coast, Brake, Descend

        /// <summary>
        /// While landing: the phases as a strip (the one flown now stands out, those done plain, those to come dim) and what the
        /// landing does now in one line. The status, step and descent speed policy, for a bug report, are in the bar's tooltip.
        /// </summary>
        void RunningLabels(KodeWindow w, UIObject running)
        {
            Layout strip = KodeWindow.Row(running);
            for (int i = 0; i < phaseKeys.Length; i++)
            {
                var phase = (MechJebModuleLandingAutopilot.LandingPhase)(i + 1);
                UIText t = KodeWindow.Label(strip, phaseKeys[i], true);
                t.tmpText.alignment = TextAlignmentOptions.Center;
                w.ToneText(t, () =>
                {
                    MechJebModuleLandingAutopilot.LandingPhase now = Core.Landing?.Phase ?? MechJebModuleLandingAutopilot.LandingPhase.None;
                    return now == phase ? KodeWindow.Tone.Good : now > phase ? KodeWindow.Tone.Normal : KodeWindow.Tone.Dim;
                });
            }

            w.Wrap(w.BoundLabel(running, () => Core.Landing?.Detail ?? "", true));
            // UseAtmosphereToBrake walks every chute's drag cubes: only while the tooltip shows
            Tooltips.Add(running.gameObject, () => Core.Landing == null ? "" : Core.Landing.Status + "\n" + Core.Landing.Diagnostics);
        }

        // D-M-S fields with the hemisphere as a choice, one nudge pad, the options in a property grid
        protected override void BuildContents(KodeWindow w)
        {
            UIObject r = w.Root;

            KodeWindow.Header(r, "#MechJeb_NewUI_LandingTarget"); //Target
            SiteRow(w, r);
            TargetButtons(w, r, true);

            Layout target = KodeWindow.Panel(r);
            w.Visible(target.gameObject, () => HasPositionTarget);
            Layout coords = KodeWindow.Row(target);
            Layout fields = KodeWindow.Panel(coords);
            // one table for both rows, so their fields, units and hemispheres line up in columns
            KodeWindow.PropertyGrid angles = w.Properties(fields);
            angles.FlexibleColumn = -1;
            AngleFields(w, angles, "Lat", () => Core.Target.targetLatitude, EditableAngle.Direction.NS);
            AngleFields(w, angles, "Lon", () => Core.Target.targetLongitude, EditableAngle.Direction.EW);

            // the four 10 m nudges as one pad, the step in its centre
            KodeWindow.CompassGrid pad = KodeWindow.Compass(coords, 20);
            pad.Grid.FlexibleLayout(0f, 0f); // 0, not -1: the grid itself asks for flexible width
            Tooltips.Add(KodeWindow.IconButton(pad[Dir.N], Sprites.Arrow(Sprites.Direction.Up), () => Move(true, 10)).gameObject,
                "#MechJeb_NewUI_NudgeNorth_tooltip"); //Move the target 10 m north.
            Tooltips.Add(KodeWindow.IconButton(pad[Dir.W], Sprites.Arrow(Sprites.Direction.Left), () => Move(false, -10)).gameObject,
                "#MechJeb_NewUI_NudgeWest_tooltip");
            UIText step = KodeWindow.Label(pad[Dir.C], "10m");
            step.tmpText.alignment = TextAlignmentOptions.Center;
            Tooltips.Add(KodeWindow.IconButton(pad[Dir.E], Sprites.Arrow(Sprites.Direction.Right), () => Move(false, 10)).gameObject,
                "#MechJeb_NewUI_NudgeEast_tooltip");
            Tooltips.Add(KodeWindow.IconButton(pad[Dir.S], Sprites.Arrow(Sprites.Direction.Down), () => Move(true, -10)).gameObject,
                "#MechJeb_NewUI_NudgeSouth_tooltip");

            foreach (UIText t in TargetReadouts(w, target)) KodeWindow.ToneText(t, KodeWindow.Tone.Dim);

            KodeWindow.Header(r, "#MechJeb_NewUI_Prediction"); //Prediction
            new LandingPredictionsBlock(w, r, guidance);

            Layout autopilot = KodeWindow.Panel(r);
            w.Visible(autopilot.gameObject, () => Core.Landing != null);
            Autopilot(w, autopilot);
        }

        /// <summary>Lat [d] ° [m] ' [s] " [N|S]: the hemisphere is a two-way choice, not a button that flips.</summary>
        static void AngleFields(KodeWindow w, KodeWindow.PropertyGrid g, string label, Func<EditableAngle> angle, EditableAngle.Direction direction)
        {
            Layout row = g.Row();
            KodeWindow.Label(row, label);
            OpUi.AngleRow(w, row, angle, direction, false, label);
        }

        void Autopilot(KodeWindow w, UIObject p)
        {
            KodeWindow.Header(p, "#MechJeb_LandingGuidance_label2"); //Autopilot:

            LandButtons(w, p, true);

            // the settings both braking modes use, then the mode and its own settings under it: switching modes moves nothing above
            KodeWindow.PropertyGrid g = w.Properties(p);
            g.Switch("#MechJeb_LandingGuidance_checkbox2", () => Core.Landing != null && Core.Landing.DeployGears, v => //Deploy Landing Gear
            {
                if (Core.Landing != null) Core.Landing.DeployGears = v;
            });
            Layout gears = StageField(g, "#MechJeb_NewUI_GearStageLimit", () => Core.Landing?.LimitGearsStage); //Lowest gear stage: gear of lower stages stays stowed
            g.Dim(gears.gameObject, null, () => Core.Landing == null || !Core.Landing.DeployGears);
            g.Switch("#MechJeb_LandingGuidance_checkbox3", () => Core.Landing != null && Core.Landing.DeployChutes, v => //Deploy Parachutes
            {
                if (Core.Landing != null) Core.Landing.DeployChutes = v;
            });
            Layout chutes = StageField(g, "#MechJeb_NewUI_ChuteStageLimit", () => Core.Landing?.LimitChutesStage); //Lowest parachute stage: chutes of lower stages stay packed
            g.Dim(chutes.gameObject, null, () => Core.Landing == null || !Core.Landing.DeployChutes);
            g.Switch("#MechJeb_LandingGuidance_jettison", () => Core.Landing != null && Core.Landing.JettisonBeforeEntry, v => //Jettison stage before entry
            {
                if (Core.Landing != null) Core.Landing.JettisonBeforeEntry = v;
            });
            if (Core.Landing != null) EntryRows(w, g, Core.Landing);
            g.Switch("#MechJeb_LandingGuidance_checkbox4", () => Core.Landing != null && Core.Landing.RCSAdjustment, v => //Use RCS for small adjustment
            {
                if (Core.Landing != null) Core.Landing.RCSAdjustment = v;
            });
            MechJebModuleThrustController t = Core.Thrust;
            // the landing's own minimum throttle, live while the landing is engaged
            if (Core.Landing != null)
                OptionRows.MinThrottle(g, t, Core.Landing.ThrustLimits, () => ReferenceEquals(t.LimitsOverrideUser, Core.Landing), 50); //"Keep limited throttle over"

            Braking(w, p);

            // while landing: the autopilot's state in a status bar
            Layout running = w.StatusBar(p, () => KodeWindow.Tone.Normal);
            w.Visible(running.gameObject, () => Core.Landing != null && Core.Landing.Enabled);
            RunningLabels(w, running);
        }

        // [ Classic | Hoverslam ]: the braking mode the landing flies, and that mode's settings under it. It shows the mode in use: Classic
        // where the hoverslam can't fly (an atmosphere, or its autopilot locked), where it fades and the player's choice stays saved.
        void Braking(KodeWindow w, UIObject p)
        {
            KodeWindow.Header(p, "#MechJeb_NewUI_LandingBraking"); //Braking
            string[] modes = { KodeWindow.Loc("#MechJeb_NewUI_LandingBrakingClassic"), KodeWindow.Loc("#MechJeb_NewUI_LandingBrakingHoverslam") }; //Classic, Hoverslam
            Layout mode = w.Segmented(p, modes, () => Core.Landing != null && Core.Landing.UseHoverslamBraking ? 1 : 0, i =>
            {
                if (Core.Landing != null) Core.Landing.HoverslamBraking = i == 1;
            }, label: "#MechJeb_NewUI_LandingBraking"); //Braking
            Tooltips.Add(mode.gameObject, "#MechJeb_NewUI_LandingBraking_tooltip");

            // Classic: the landing brakes and lands itself
            KodeWindow.PropertyGrid classic = w.Properties(p);
            classic.Dim(mode.gameObject, null, () => Core.Landing == null || !Core.Landing.HoverslamBrakingAvailable);
            classic.Switch("#MechJeb_LandingGuidance_checkbox1", () => Core.Landing != null && Core.Landing.Autowarp, v => //Auto-warp
            {
                if (Core.Landing != null) Core.Landing.Autowarp = v;
            });
            EditUi.Grid(classic, "#MechJeb_LandingGuidance_label3", () => Core.Landing?.TouchdownSpeed, "m/s", 50); //Touchdown speed:
            Layout keepDescending = classic.Switch("#MechJeb_NewUI_KeepDescending", () => Core.Landing != null && Core.Landing.KeepDescending, v => //Keep descending
            {
                if (Core.Landing != null) Core.Landing.KeepDescending = v;
            });
            Tooltips.Add(keepDescending.gameObject, "#MechJeb_NewUI_KeepDescending_tooltip");
            // faded where the landing brakes in an atmosphere
            classic.Dim(keepDescending.gameObject, null, () => Core.Landing == null || !Core.Landing.KeepDescendingAvailable);
            w.Visible(classic.Table.gameObject, () => Core.Landing == null || !Core.Landing.UseHoverslamBraking);

            // Hoverslam: the hoverslam autopilot's settings, the same rows as its own window
            KodeWindow.PropertyGrid hoverslam = w.Properties(p);
            OptionRows.HoverslamSettings(hoverslam, () => Core.Landing?.HoverslamAutopilot, () => Core.Hoverslam);
            w.Visible(hoverslam.Table.gameObject, () => Core.Landing != null && Core.Landing.UseHoverslamBraking);
        }

        static Layout StageField(KodeWindow.PropertyGrid g, string key, Func<EditableInt> ed) => EditUi.Grid(g, key, ed, null, 50);

        // the entry profile, on a body with an atmosphere: the deorbit's periapsis, the entry angle it gives, and the attitude
        // through the air (nose first or heat shield first, at an angle of attack)
        void EntryRows(KodeWindow w, KodeWindow.PropertyGrid g, MechJebModuleLandingAutopilot l)
        {
            Func<bool> atmosphere = () => Core.vessel != null && Core.vessel.mainBody != null && Core.vessel.mainBody.atmosphere;

            Layout pe = OptionRows.Switch(g, "#MechJeb_NewUI_EntryPeriapsis", () => l.CustomEntryPeriapsis, v => l.CustomEntryPeriapsis = v, //Entry periapsis
                l.EntryPeriapsis, "km", 60);
            Tooltips.Add(pe.gameObject, "#MechJeb_NewUI_EntryPeriapsis_tooltip");
            w.Visible(pe.gameObject, atmosphere);

            Layout angle = g.Value("#MechJeb_NewUI_EntryAngle", Memo.Of(() => Math.Round(l.EntryAngle(), 1), //Entry angle
                a => double.IsNaN(a) ? "-" : a.ToString("F1") + "°"), null, "-00.0°");
            foreach (UIText t in angle.GetComponentsInChildren<UIText>(true)) KodeWindow.ToneText(t, KodeWindow.Tone.Dim);
            Tooltips.Add(angle.gameObject, "#MechJeb_NewUI_EntryAngle_tooltip");
            w.Visible(angle.gameObject, atmosphere);

            Layout noseFirst = g.Switch("#MechJeb_NewUI_EntryNoseFirst", () => l.EntryPrograde, v => l.EntryPrograde = v); //Enter nose first
            Tooltips.Add(noseFirst.gameObject, "#MechJeb_NewUI_EntryNoseFirst_tooltip");
            w.Visible(noseFirst.gameObject, atmosphere);

            // each attitude keeps its own angle: the field shows the one of the attitude chosen now
            Layout aoa = g.Field(KodeWindow.Loc("#MechJeb_NewUI_EntryAoA"), () => l.EntryAoA.Text, s => l.EntryAoA.Text = s, 50, "°", //Angle of attack
                () => l.EntryAoA.IsParsed);
            Tooltips.Add(aoa.gameObject, "#MechJeb_NewUI_EntryAoA_tooltip");
            w.Visible(aoa.gameObject, atmosphere);
        }

    }
}
