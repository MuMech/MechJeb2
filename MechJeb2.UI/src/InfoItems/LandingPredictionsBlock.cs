using System;
using KodeKit;
using KodeKit.Headless;
using KodeUI;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleLandingGuidance.DrawGUITogglePredictions (the "Landing predictions" general info item) in KodeKit:
    /// "Show landing predictions" with its options and one block per prediction outcome (DrawGUIPrediction), each a table of
    /// labelled rows. Used by the Landing Guidance window and by custom windows showing the item.
    /// </summary>
    internal sealed class LandingPredictionsBlock
    {
        readonly MechJebModuleLandingGuidance guidance;
        MechJebModuleLandingPredictions predictor;

        MechJebCore Core => guidance.Core;
        MechJebModuleLandingPredictions Predictor => predictor ??= Core.GetComputerModule<MechJebModuleLandingPredictions>();
        CelestialBody Body => Core.vessel != null ? Core.vessel.mainBody : null;
        ReentrySimulation.Result Result => Predictor?.DisplayResult;

        // the aerobrake orbit of the shown result: made once per prediction, not every frame
        ReentrySimulation.Result aeroResult;
        double aeroEndUT;
        Orbit aeroOrbit;

        Orbit AeroBrakeOrbit(ReentrySimulation.Result res)
        {
            // results are pooled, so the same object can come back with a new prediction: its end time tells them apart
            if (aeroOrbit == null || res != aeroResult || res.EndUT != aeroEndUT)
            {
                aeroOrbit = res.AeroBrakeOrbit();
                aeroResult = res;
                aeroEndUT = res.EndUT;
            }

            return aeroOrbit;
        }

        bool PredictionIs(ReentrySimulation.Outcome outcome)
        {
            ReentrySimulation.Result r = Result;
            return Predictor != null && Predictor.Enabled && r != null && r.Outcome == outcome;
        }

        double resultBiomeLat = double.NaN, resultBiomeLon = double.NaN;
        CelestialBody resultBiomeBody;
        string resultBiome = "";

        string ResultBiome(ReentrySimulation.Result res)
        {
            double lat = res.EndPosition.Latitude, lon = res.EndPosition.Longitude;
            if (lat != resultBiomeLat || lon != resultBiomeLon || res.Body != resultBiomeBody)
            {
                resultBiomeLat = lat;
                resultBiomeLon = lon;
                resultBiomeBody = res.Body;
                resultBiome = res.Body != null ? res.Body.GetExperimentBiomeSafe(lat, lon) ?? "" : "";
            }

            return resultBiome;
        }

        public LandingPredictionsBlock(KodeWindow w, IPart parent, MechJebModuleLandingGuidance guidance)
        {
            this.guidance = guidance;
            Build(w, parent);
        }

        /// <summary>
        /// One row of an outcome's table: a label, and a value refilled every frame without allocating. <paramref name="shown"/>
        /// both shows the row and lets its value be filled.
        /// </summary>
        static IPart Row(KodeWindow w, KodeWindow.PropertyGrid g, string labelKey, string template, Action<CharText> fill, Func<bool> shown)
        {
            IPart rowPart = g.RowPart();
            // the grid's switch column, a drawn grid's cell (a headless row has no columns)
            if (!KodeWindow.InHeadless(rowPart))
            {
                Layout row = KodeWindow.ObjectOf(rowPart).GetComponent<Layout>();
                UIEmpty empty = row.Add<UIEmpty>("Empty");
                empty.Finish();
                KodeWindow.RecordIn(row, empty.gameObject, KodeKit.Headless.SpecKinds.Space);
            }
            KodeWindow.Label(rowPart, labelKey);
            IPart value = GuidanceUi.LivePart(w, rowPart, template, true, fill, shown);
            w.Visible(rowPart, shown);
            return value;
        }

        /// <summary>A distance over the ground: one decimal under 10 m, whole metres under 1 km, then km.</summary>
        static void AppendDistance(CharText ct, double meters)
        {
            if (meters < 10) ct.Append(meters, 1).Append(" m");
            else if (meters < 1000) ct.Append(meters, 0).Append(" m");
            else ct.Append(meters / 1000, 1).Append(" km");
        }

        void Build(KodeWindow w, IPart parent)
        {
            IPart p = KodeWindow.Panel(parent);
            w.Toggle(p, "#MechJeb_LandingGuidance_checkbox5", () => Predictor != null && Predictor.Enabled, v => //Show landing predictions
            {
                if (v) Predictor.Users.Add(guidance);
                else Predictor.Users.Remove(guidance);
            });

            IPart on = KodeWindow.Panel(p);
            w.Visible(on, () => Predictor != null && Predictor.Enabled);
            w.Toggle(on, "#MechJeb_LandingGuidance_checkbox6", () => Predictor.makeAerobrakeNodes, v => Predictor.makeAerobrakeNodes = v); //Show aerobrake nodes
            w.Toggle(on, "#MechJeb_LandingGuidance_checkbox7", () => Predictor.showTrajectory, v => Predictor.showTrajectory = v); //Show trajectory
            // In space | Over the ground: the path the vessel flies through space, or over the ground as it is now (worldTrajectory)
            IPart frame = KodeWindow.Row(on);
            KodeWindow.Label(frame, "#MechJeb_NewUI_TrajectoryFrame"); //Trajectory
            string[] frames = { KodeWindow.Loc("#MechJeb_NewUI_TrajectoryInSpace"), KodeWindow.Loc("#MechJeb_NewUI_TrajectoryOverGround") }; //In space, Over the ground
            w.Segmented(frame, frames, () => Predictor.worldTrajectory ? 0 : 1, i => Predictor.worldTrajectory = i == 0);
            KodeWindow.Tooltip(frame, "#MechJeb_NewUI_TrajectoryFrame_tooltip");
            w.Toggle(on, "#MechJeb_LandingGuidance_checkbox9", () => Predictor.camTrajectory, v => Predictor.camTrajectory = v); //Camera trajectory

            // DrawGUIPrediction: one table per outcome
            Func<bool> isLanded = () => PredictionIs(ReentrySimulation.Outcome.LANDED);
            KodeWindow.PropertyGrid landed = w.Properties(on);
            landed.FlexibleColumn = 2; // the values take the room: a flexible live cell has no width of its own
            w.Visible(landed.Part, isLanded);
            Row(w, landed, "#MechJeb_NewUI_PredLandsAt", "00°00'00\" N  000°00'00\" W", ct => //Lands at
            {
                ReentrySimulation.Result res = Result;
                double lat = res.EndPosition.Latitude;
                double lon = MechJebLib.Utils.Statics.Clamp180(res.EndPosition.Longitude);
                ct.AppendDMS(lat).Append(lat > 0 ? " N  " : " S  ").AppendDMS(lon).Append(lon > 0 ? " E" : " W");
            }, isLanded);
            IPart place = Row(w, landed, "", "Shores of the Northern Sea · -1.234 km", ct =>
            {
                ReentrySimulation.Result res = Result;
                string biome = ResultBiome(res);
                if (biome.Length > 0) ct.Append(biome).Append(" · ");
                ct.AppendSI(res.EndASL).Append('m');
            }, isLanded);
            KodeWindow.ToneText(place, KodeWindow.Tone.Dim);
            // only with a target to measure from (DistanceToTarget is NaN without one)
            Row(w, landed, "#MechJeb_NewUI_PredOffTarget", "123.4 km", ct => AppendDistance(ct, guidance.DistanceToTarget(Result)), //Off target
                () => isLanded() && !double.IsNaN(guidance.DistanceToTarget(Result)));
            var dv = new GuidanceUi.Parts("#MechJeb_NewUI_PredDeltaV"); //Δv <<1>> m/s
            Row(w, landed, "#MechJeb_NewUI_PredLandsIn", "123d 12h 12m 12s  " + dv.Pre + "12345" + dv.Post, ct => //Lands in
            {
                ReentrySimulation.Result res = Result;
                if (Core.vessel.Landed) ct.Append("0s");
                else ct.AppendDHMS(res.EndUT - Planetarium.GetUniversalTime(), 0);
                ct.Append("  ").Append(dv.Pre).Append(res.DeltaVExpended, 0).Append(dv.Post);
            }, isLanded);
            // drag only where there is some: in vacuum it is always 0
            Row(w, landed, "#MechJeb_NewUI_PredMaxDrag", "12.3 g", ct => ct.Append(Result.MaxDragGees, 1).Append(" g"), //Max drag
                () => isLanded() && Result.MaxDragGees >= 0.05);

            Func<bool> isAero = () => PredictionIs(ReentrySimulation.Outcome.AEROBRAKED);
            KodeWindow.PropertyGrid aero = w.Properties(on);
            aero.FlexibleColumn = 2;
            // a table with all its rows hidden still keeps its padding
            w.Visible(aero.Part, isAero);
            var hyperbolic = new GuidanceUi.Parts("#MechJeb_NewUI_PredHyperbolic"); //hyperbolic, e <<1>>
            Row(w, aero, "#MechJeb_NewUI_PredAfterAerobraking", "-1.234 Mm × 12.345 Mm", ct => //After aerobraking
            {
                Orbit o = AeroBrakeOrbit(Result);
                if (o.eccentricity > 1) ct.Append(hyperbolic.Pre).Append(o.eccentricity, 2).Append(hyperbolic.Post);
                else ct.AppendSI(o.PeA, 3).Append("m × ").AppendSI(o.ApA, 3).Append('m');
            }, isAero);
            Row(w, aero, "#MechJeb_NewUI_PredMaxDrag", "12.3 g", ct => ct.Append(Result.MaxDragGees, 1).Append(" g"), isAero); //Max drag
            Row(w, aero, "#MechJeb_NewUI_PredLeavesAirIn", "123d 12h 12m 12s", //Leaves the air in
                ct => ct.AppendDHMS(Result.AeroBrakeUT - Planetarium.GetUniversalTime(), 0), isAero);

            // no landing: one sentence with the periapsis and what it stays above
            var aboveGround = new GuidanceUi.Parts("#MechJeb_NewUI_PredNoLandingGround"); //No landing: periapsis <<1>>, above the ground
            var aboveAir = new GuidanceUi.Parts("#MechJeb_NewUI_PredNoLandingAir"); //No landing: periapsis <<1>>, above the atmosphere
            Func<bool> noReentry = () => PredictionIs(ReentrySimulation.Outcome.NO_REENTRY);
            // flexible: the sentence takes the window's width and never widens it
            IPart none = GuidanceUi.LivePart(w, on, aboveAir.Pre + "-1.234 Mm" + aboveAir.Post, true, ct =>
            {
                GuidanceUi.Parts parts = Body.atmosphere ? aboveAir : aboveGround;
                ct.Append(parts.Pre).AppendSI(guidance.Orbit.PeA, 3).Append('m').Append(parts.Post);
            }, noReentry);
            w.Wrap(none);
            w.Visible(none, noReentry);

            IPart timedOut = KodeWindow.Label(on, "#MechJeb_LandingGuidance_Label19"); //Reentry simulation timed out.
            w.Visible(timedOut, () => PredictionIs(ReentrySimulation.Outcome.TIMED_OUT));
        }
    }
}
