using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using MechJebLibBindings;
using MuMech.Landing;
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
    [KodeViewFor(typeof(MechJebModuleLandingGuidance), Headless = true)]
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
        // names of the landing sites of the current body, cached until the body or the list changes (the Set button's module
        // member counts the sites the same way)
        string[] siteNames = new string[0];
        CelestialBody siteBody;
        int siteCount = -1;
        readonly List<string> siteNameList = new List<string>();

        string[] SiteNames()
        {
            CelestialBody body = Body;
            List<MechJebLandingSites.LandingSite> all = MechJebLandingSites.Sites;
            int count = all?.Count ?? 0;
            if (body == siteBody && count == siteCount) return siteNames;

            siteBody = body;
            siteCount = count;
            siteNameList.Clear();
            for (int i = 0; i < count; i++)
                if (all[i].Body == body)
                    siteNameList.Add(all[i].Name);
            siteNames = siteNameList.ToArray();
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
            if (latitude) guidance.MoveByMeter(Core.Target.targetLatitude, meters, alt, false);
            else guidance.MoveByMeter(Core.Target.targetLongitude, meters, alt, true);
        }

        /// <summary>ASL, ground slope and biome of the target, filled every frame without allocating; returns the labels.</summary>
        IPart[] TargetReadouts(KodeWindow w, IPart target)
        {
            IPart asl = KodeWindow.Row(target);
            IPart height = GuidanceUi.LivePart(w, asl, "ASL: -1.234 km", true, ct => ct.Append("ASL: ").AppendSI(TargetAsl()).Append('m'),
                () => HasPositionTarget);
            IPart slope = GuidanceUi.LivePart(w, asl, "88.8°", false, ct => ct.Append(Core.Target.TargetSlope, 1).Append('°'), () => HasPositionTarget);
            // on the label inside its cell (the part is the cell)
            KodeWindow.TextTooltip(slope, "#MechJeb_NewUI_TargetSlope_tooltip"); //Steepest slope of the ground at the target.
            IPart biome = GuidanceUi.LivePart(w, asl, "Shores of the Northern Sea", true, ct => ct.Append(TargetBiome()), () => HasPositionTarget);
            return new[] { height, slope, biome };
        }

        /// <summary>Pick on map, then Enter coordinates (no target yet) or Clear target, on one row.</summary>
        void TargetButtons(KodeWindow w, IPart parent, bool flexible)
        {
            IPart r = KodeWindow.Row(parent);
            KodeWindow.Button(r, "#MechJeb_NewUI_PickOnMap", () => Core.Target.PickPositionTargetOnMap(), flexible); //Pick on map
            IPart enter = KodeWindow.Button(r, "#MechJeb_NewUI_EnterCoordinates", () => //Enter coordinates
                Core.Target.SetPositionTarget(Body, Core.Target.targetLatitude, Core.Target.targetLongitude), flexible);
            w.Visible(enter, () => !HasPositionTarget);
            // Clear target, except while the landing autopilot flies to it
            IPart clear = KodeWindow.Button(r, "#MechJeb_LandingGuidance_buttonClear", () => Core.Target.Unset(), flexible); //Clear target
            w.Visible(clear, () => HasPositionTarget);
            GuidanceUi.Enable(w, clear, () => Core.Landing == null || !Core.Landing.Enabled);
        }

        /// <summary>The landing sites list and its "Set" button (shown when there are sites).</summary>
        void SiteRow(KodeWindow w, IPart r)
        {
            IPart siteRow = KodeWindow.Row(r);
            w.Combo(siteRow, () => guidance._landingSiteIdx, i => guidance._landingSiteIdx = i, SiteNames, out ComboBox sites, "#MechJeb_NewUI_Label_LandingSite"); //Landing site
            if (sites != null) sites.Filter = true; // typeable once long (a pack's sites)
            IPart set = KodeWindow.Button(siteRow, "#MechJeb_NewUI_SetSite", guidance.SetTargetToChosenSite); //Set
            KodeWindow.Tooltip(set, "#MechJeb_NewUI_SetSite_tooltip"); //Make the chosen landing site the target.
            w.Visible(siteRow, () => SiteNames().Length > 0);
        }

        /// <summary>Abort while landing; Land at target / Land somewhere otherwise.</summary>
        void LandButtons(KodeWindow w, IPart p, bool flexible)
        {
            IPart abort = KodeWindow.Button(p, "#MechJeb_LandingGuidance_button3", () => Core.Landing.StopLanding(), ButtonRole.Danger, flexible); //Abort autoland
            w.Visible(abort, () => Core.Landing != null && Core.Landing.Enabled);
            IPart land = KodeWindow.Row(p);
            w.Visible(land, () => Core.Landing != null && !Core.Landing.Enabled);
            IPart atTarget = KodeWindow.Button(land, "#MechJeb_LandingGuidance_button4", () => Core.Landing.LandAtPositionTarget(guidance),
                true); //Land at target
            // the main action's colour only while it can be pressed: a disabled button is grey whatever its role
            w.BindRole(atTarget, () => CanLandAtTarget ? ButtonRole.Primary : ButtonRole.Normal);
            GuidanceUi.Enable(w, atTarget, () => CanLandAtTarget);
            IPart somewhere = KodeWindow.Button(land, "#MechJeb_LandingGuidance_button5", () => Core.Landing.LandUntargeted(guidance), true); //Land somewhere
            GuidanceUi.Enable(w, somewhere, () => !LandedOrSplashed);

            // why a land button is off
            string landed = Localizer.Format("#MechJeb_NewUI_LandedNothingToLand"), noTarget = Localizer.Format("#MechJeb_NewUI_LandNeedsTarget");
            IPart reason = KodeWindow.WrapToWidth(w.BoundLabel(p, () => LandedOrSplashed ? landed : noTarget, true));
            KodeWindow.ToneText(reason, KodeWindow.Tone.Dim);
            // the label inside its cell, not the cell: the cell keeps its place while the label is hidden
            w.VisibleText(reason, () => Core.Landing != null && !Core.Landing.Enabled && (LandedOrSplashed || !HasPositionTarget));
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
        void RunningLabels(KodeWindow w, IPart running)
        {
            IPart strip = KodeWindow.Row(running);
            for (int i = 0; i < phaseKeys.Length; i++)
            {
                var phase = (MechJebModuleLandingAutopilot.LandingPhase)(i + 1);
                IPart t = KodeWindow.Label(strip, phaseKeys[i], true);
                KodeWindow.AlignCenter(t);
                w.ToneText(t, () =>
                {
                    MechJebModuleLandingAutopilot.LandingPhase now = Core.Landing?.Phase ?? MechJebModuleLandingAutopilot.LandingPhase.None;
                    return now == phase ? KodeWindow.Tone.Good : now > phase ? KodeWindow.Tone.Normal : KodeWindow.Tone.Dim;
                });
            }

            w.Wrap(w.BoundLabel(running, () => Core.Landing?.Detail ?? "", true));
            // UseAtmosphereToBrake walks every chute's drag cubes: only while the tooltip shows
            KodeWindow.Tooltip(running, () => Core.Landing == null ? "" : Core.Landing.Status + "\n" + Core.Landing.Diagnostics);
        }

        // D-M-S fields with the hemisphere as a choice, one nudge pad, the options in a property grid
        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;

            KodeWindow.Header(r, "#MechJeb_NewUI_LandingTarget"); //Target
            SiteRow(w, r);
            TargetButtons(w, r, true);

            IPart target = KodeWindow.Panel(r);
            w.Visible(target, () => HasPositionTarget);
            IPart coords = KodeWindow.Row(target);
            IPart fields = KodeWindow.Panel(coords);
            // one table for both rows, so their fields, units and hemispheres line up in columns
            KodeWindow.PropertyGrid angles = w.Properties(fields);
            angles.FlexibleColumn = -1;
            AngleFields(w, angles, "Lat", () => Core.Target.targetLatitude, EditableAngle.Direction.NS);
            AngleFields(w, angles, "Lon", () => Core.Target.targetLongitude, EditableAngle.Direction.EW);

            NudgePad(coords);

            foreach (IPart t in TargetReadouts(w, target)) KodeWindow.ToneText(t, KodeWindow.Tone.Dim);

            KodeWindow.Header(r, "#MechJeb_NewUI_Prediction"); //Prediction
            new LandingPredictionsBlock(w, r, guidance);

            IPart autopilot = KodeWindow.Panel(r);
            w.Visible(autopilot, () => Core.Landing != null);
            Autopilot(w, autopilot);
        }

        // the four 10 m nudges as one pad, the step in its centre; an arrow with no text is named by its direction for an agent
        void NudgePad(IPart coords)
        {
            KodeWindow.CompassParts pad = KodeWindow.CompassOf(coords, 20);
            KodeWindow.NoStretch(pad.Part);
            KodeWindow.Tooltip(KodeWindow.IconButtonPart(pad[Dir.N], Sprites.Arrow(Sprites.Direction.Up), "N", () => Move(true, 10)),
                "#MechJeb_NewUI_NudgeNorth_tooltip"); //Move the target 10 m north.
            KodeWindow.Tooltip(KodeWindow.IconButtonPart(pad[Dir.W], Sprites.Arrow(Sprites.Direction.Left), "W", () => Move(false, -10)),
                "#MechJeb_NewUI_NudgeWest_tooltip");
            KodeWindow.AlignCenter(KodeWindow.Label(pad[Dir.C], "10m"));
            KodeWindow.Tooltip(KodeWindow.IconButtonPart(pad[Dir.E], Sprites.Arrow(Sprites.Direction.Right), "E", () => Move(false, 10)),
                "#MechJeb_NewUI_NudgeEast_tooltip");
            KodeWindow.Tooltip(KodeWindow.IconButtonPart(pad[Dir.S], Sprites.Arrow(Sprites.Direction.Down), "S", () => Move(true, -10)),
                "#MechJeb_NewUI_NudgeSouth_tooltip");
        }

        /// <summary>Lat [d] ° [m] ' [s] " [N|S]: the hemisphere is a two-way choice, not a button that flips.</summary>
        static void AngleFields(KodeWindow w, KodeWindow.PropertyGrid g, string label, Func<EditableAngle> angle, EditableAngle.Direction direction)
        {
            IPart row = g.RowPart();
            KodeWindow.Label(row, label);
            OpUi.AngleRow(w, row, angle, direction, false, label);
        }

        void Autopilot(KodeWindow w, IPart p)
        {
            KodeWindow.Header(p, "#MechJeb_LandingGuidance_label2"); //Autopilot:

            LandButtons(w, p, true);

            // the settings both braking modes use, then the mode and its own settings under it: switching modes moves nothing above
            KodeWindow.PropertyGrid g = w.Properties(p);
            g.Switch("#MechJeb_LandingGuidance_checkbox2", () => Core.Landing != null && Core.Landing.DeployGears, v => //Deploy Landing Gear
            {
                if (Core.Landing != null) Core.Landing.DeployGears = v;
            });
            IPart gears = StageField(g, "#MechJeb_NewUI_GearStageLimit", () => Core.Landing?.LimitGearsStage); //Lowest gear stage: gear of lower stages stays stowed
            g.Dim(gears, null, () => Core.Landing == null || !Core.Landing.DeployGears);
            g.Switch("#MechJeb_LandingGuidance_checkbox3", () => Core.Landing != null && Core.Landing.DeployChutes, v => //Deploy Parachutes
            {
                if (Core.Landing != null) Core.Landing.DeployChutes = v;
            });
            IPart chutes = StageField(g, "#MechJeb_NewUI_ChuteStageLimit", () => Core.Landing?.LimitChutesStage); //Lowest parachute stage: chutes of lower stages stay packed
            g.Dim(chutes, null, () => Core.Landing == null || !Core.Landing.DeployChutes);
            g.Switch("#MechJeb_NewUI_DeployAirbrakes", () => Core.Landing != null && Core.Landing.DeployAirbrakes, v => //Open airbrakes
            {
                if (Core.Landing != null) Core.Landing.DeployAirbrakes = v;
            });
            IPart airbrakes = g.LastRow;
            KodeWindow.Tooltip(airbrakes, "#MechJeb_NewUI_DeployAirbrakes_tooltip");
            w.Visible(airbrakes, () => Core.Landing != null && Core.Landing.HasAirbrakes);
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

            if (Core.Landing != null) EntryWarnings(w, p, Core.Landing.Entry);

            Braking(w, p);

            // while landing: the autopilot's state in a status bar
            IPart running = w.StatusBar(p, () => KodeWindow.Tone.Normal);
            w.Visible(running, () => Core.Landing != null && Core.Landing.Enabled);
            RunningLabels(w, running);
        }

        // [ Classic | Hoverslam ]: the braking mode the landing flies, and that mode's settings under it. It shows the mode in use: Classic
        // where the hoverslam can't fly (an atmosphere, or its autopilot locked), where it fades and the player's choice stays saved.
        void Braking(KodeWindow w, IPart p)
        {
            KodeWindow.Header(p, "#MechJeb_NewUI_LandingBraking"); //Braking
            string[] modes = { KodeWindow.Loc("#MechJeb_NewUI_LandingBrakingClassic"), KodeWindow.Loc("#MechJeb_NewUI_LandingBrakingHoverslam") }; //Classic, Hoverslam
            IPart mode = w.Segmented(p, modes, () => Core.Landing != null && Core.Landing.UseHoverslamBraking ? 1 : 0, i =>
            {
                if (Core.Landing != null) Core.Landing.HoverslamBraking = i == 1;
            }, label: "#MechJeb_NewUI_LandingBraking"); //Braking
            KodeWindow.Tooltip(mode, "#MechJeb_NewUI_LandingBraking_tooltip");

            // Classic: the landing brakes and lands itself
            KodeWindow.PropertyGrid classic = w.Properties(p);
            classic.Dim(mode, null, () => Core.Landing == null || !Core.Landing.HoverslamBrakingAvailable);
            classic.Switch("#MechJeb_LandingGuidance_checkbox1", () => Core.Landing != null && Core.Landing.Autowarp, v => //Auto-warp
            {
                if (Core.Landing != null) Core.Landing.Autowarp = v;
            });
            EditUi.Grid(classic, "#MechJeb_LandingGuidance_label3", () => Core.Landing?.TouchdownSpeed, "m/s", 50); //Touchdown speed:
            classic.Switch("#MechJeb_NewUI_KeepDescending", () => Core.Landing != null && Core.Landing.KeepDescending, v => //Keep descending
            {
                if (Core.Landing != null) Core.Landing.KeepDescending = v;
            });
            IPart keepDescending = classic.LastRow;
            KodeWindow.Tooltip(keepDescending, "#MechJeb_NewUI_KeepDescending_tooltip");
            // faded where the landing brakes in an atmosphere
            classic.Dim(keepDescending, null, () => Core.Landing == null || !Core.Landing.KeepDescendingAvailable);
            w.Visible(classic.Part, () => Core.Landing == null || !Core.Landing.UseHoverslamBraking);

            // Hoverslam: the hoverslam autopilot's settings, the same rows as its own window
            KodeWindow.PropertyGrid hoverslam = w.Properties(p);
            OptionRows.HoverslamSettings(hoverslam, () => Core.Landing?.HoverslamAutopilot, () => Core.Hoverslam);
            w.Visible(hoverslam.Part, () => Core.Landing != null && Core.Landing.UseHoverslamBraking);
        }

        static IPart StageField(KodeWindow.PropertyGrid g, string key, Func<EditableInt> ed)
        {
            EditUi.Grid(g, key, ed, null, 50);
            return g.LastRow;
        }

        // the button that sets the angle of attack to the closest one that holds all the way down, and what it found on a row under it
        static void StableAngleRows(KodeWindow w, KodeWindow.PropertyGrid g, EntryAngleSearch search, Func<bool> atmosphere)
        {
            IPart row = g.RowPart();
            KodeWindow.EmptyCell(row);
            KodeWindow.Label(row, "#MechJeb_NewUI_StableAngle"); //Closest stable angle
            IPart find = KodeWindow.Button(row, "#MechJeb_NewUI_StableAngleFind", search.Start); //Find
            GuidanceUi.Enable(w, find, () => search.CanStart);
            KodeWindow.Tooltip(row, "#MechJeb_NewUI_StableAngle_tooltip");
            w.Visible(row, atmosphere);

            IPart found = g.RowPart();
            KodeWindow.EmptyCell(found);
            KodeWindow.ToneText(w.BoundLabel(found, KodeWindow.Loc("#MechJeb_NewUI_StableAngleNone"),
                Memo.Of(() => (int)search.Current, state => StableAngleText((EntryAngleSearch.State)state))), KodeWindow.Tone.Dim);
            w.Visible(found, () => search.Current != EntryAngleSearch.State.IDLE);
        }

        static string StableAngleText(EntryAngleSearch.State state)
        {
            switch (state)
            {
                case EntryAngleSearch.State.SEARCHING: return KodeWindow.Loc("#MechJeb_NewUI_StableAngleSearching"); //Searching…
                case EntryAngleSearch.State.ALREADY_HOLDS: return KodeWindow.Loc("#MechJeb_NewUI_StableAngleHolds"); //This angle holds all the way down
                case EntryAngleSearch.State.CHANGED: return KodeWindow.Loc("#MechJeb_NewUI_StableAngleChanged"); //Changed to one that holds all the way down
                case EntryAngleSearch.State.NO_ANGLE: return KodeWindow.Loc("#MechJeb_NewUI_StableAngleNone"); //No angle holds all the way down
                case EntryAngleSearch.State.NO_ENTRY: return KodeWindow.Loc("#MechJeb_NewUI_StableAngleNoEntry"); //No entry to check on this orbit
                case EntryAngleSearch.State.NOT_CHECKED: return KodeWindow.Loc("#MechJeb_NewUI_StableAngleNotChecked"); //The angles could not be checked
                default: return "";
            }
        }

        // what the prediction says of the entry attitude while landing: a tip over to come, or an angle the controls can't hold
        static void EntryWarnings(KodeWindow w, IPart p, EntryControl entry)
        {
            IPart bar = w.StatusBar(p, () => entry.CurrentWarning == EntryControl.Warning.NOT_HELD ? KodeWindow.Tone.Normal : KodeWindow.Tone.Warn);
            Func<string> altitude = Memo.Of(() => Math.Round(entry.WarningAltitude), km => km.ToString("F0"));
            w.Wrap(w.BoundLabel(bar, Memo.Of(() => ((int)entry.CurrentWarning, altitude()), warning =>
                EntryWarningText((EntryControl.Warning)warning.Item1, warning.Item2)), true));
            w.Visible(bar, () => entry.CurrentWarning != EntryControl.Warning.NONE);
        }

        static string EntryWarningText(EntryControl.Warning warning, string altitude)
        {
            switch (warning)
            {
                //Below <<1>> km, a small disturbance can tip the vessel over.
                case EntryControl.Warning.UNSTABLE: return Localizer.Format("#MechJeb_NewUI_EntryUnstable", altitude);
                //Below <<1>> km, the air turns the vessel to another angle of attack.
                case EntryControl.Warning.NOT_HELD: return Localizer.Format("#MechJeb_NewUI_EntryNotHeld", altitude);
                default: return "";
            }
        }

        // the entry profile, on a body with an atmosphere: the deorbit's periapsis, the entry angle it gives, and the attitude
        // through the air (nose first or heat shield first, at an angle of attack)
        void EntryRows(KodeWindow w, KodeWindow.PropertyGrid g, MechJebModuleLandingAutopilot l)
        {
            Func<bool> atmosphere = () => l.BodyHasAtmosphere;

            IPart pe = OptionRows.Switch(g, "#MechJeb_NewUI_EntryPeriapsis", () => l.CustomEntryPeriapsis, v => l.CustomEntryPeriapsis = v, //Entry periapsis
                l.EntryPeriapsis, "km", 60);
            KodeWindow.Tooltip(pe, "#MechJeb_NewUI_EntryPeriapsis_tooltip");
            w.Visible(pe, atmosphere);

            g.Value("#MechJeb_NewUI_EntryAngle", Memo.Of(() => Math.Round(l.EntryAngle(), 1), //Entry angle
                a => double.IsNaN(a) ? "-" : a.ToString("F1") + "°"), null, "-00.0°");
            IPart angle = g.LastRow;
            KodeWindow.ToneTexts(angle, KodeWindow.Tone.Dim);
            KodeWindow.Tooltip(angle, "#MechJeb_NewUI_EntryAngle_tooltip");
            w.Visible(angle, atmosphere);

            g.Switch("#MechJeb_NewUI_EntryNoseFirst", () => l.EntryPrograde, v => l.EntryPrograde = v); //Enter nose first
            IPart noseFirst = g.LastRow;
            KodeWindow.Tooltip(noseFirst, "#MechJeb_NewUI_EntryNoseFirst_tooltip");
            w.Visible(noseFirst, atmosphere);

            // each attitude keeps its own angle: the field shows the one of the attitude chosen now
            g.Field(KodeWindow.Loc("#MechJeb_NewUI_EntryAoA"), () => l.EntryAoA.Text, s => l.EntryAoA.Text = s, 50, "°", //Angle of attack
                () => l.EntryAoA.IsParsed);
            IPart aoa = g.LastRow;
            KodeWindow.Tooltip(aoa, "#MechJeb_NewUI_EntryAoA_tooltip");
            w.Visible(aoa, atmosphere);
            StableAngleRows(w, g, l.Entry.AngleSearch, atmosphere);

            g.Switch("#MechJeb_NewUI_SteerInAir", () => l.SteerInAir, v => l.SteerInAir = v); //Steer with the angle of attack
            IPart steer = g.LastRow;
            KodeWindow.Tooltip(steer, "#MechJeb_NewUI_SteerInAir_tooltip");
            g.Dim(steer, null, () => !l.Entry.SteeringAvailable);
            w.Visible(steer, atmosphere);
        }

    }
}
