using KodeKit;
using KodeUI;
using static MechJebLib.Utils.Statics;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleHoverslamWindow ("Hoverslam") in KodeKit: the prediction switch and what the simulation predicts, the autopilot
    /// with its state, and the settings of both, folded.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleHoverslamWindow))]
    public class HoverslamView : KodeView
    {
        readonly MechJebModuleHoverslamWindow window;

        public HoverslamView(MechJebModuleHoverslamWindow window) : base(window) => this.window = window;

        protected override float MinWidth => 240;

        MechJebModuleHoverslamSimulation Sim => window.Simulation;
        MechJebModuleHoverslamAutopilot Ap => window.Autopilot;
        bool Predicting => Sim != null && Sim.Enabled;
        bool Engaged => Ap != null && Ap.Enabled;

        // the biome of the predicted landing site, looked up only when the site moves
        double biomeLat = double.NaN, biomeLng = double.NaN;
        CelestialBody biomeBody;
        string biome = "";

        string Biome()
        {
            CelestialBody body = Sim.MainBody;
            if (Sim.Lat != biomeLat || Sim.Lng != biomeLng || body != biomeBody)
            {
                biomeLat = Sim.Lat;
                biomeLng = Sim.Lng;
                biomeBody = body;
                biome = body != null ? body.GetExperimentBiomeSafe(Sim.Lat, Sim.Lng) ?? "" : "";
            }

            return biome;
        }

        protected override void BuildContents(KodeWindow w)
        {
            UIObject r = w.Root;

            KodeWindow.PropertyGrid top = w.Properties(r);
            top.Switch("#MechJeb_NewUI_HoverslamShowPrediction", () => window.ShowPrediction, v => window.ShowPrediction = v); //Show hoverslam prediction
            Layout map = top.Switch("#MechJeb_HoverslamMapLandingPrediction", () => Sim != null && Sim.MapLandingPrediction, v => //Map landing prediction
            {
                if (Sim != null) Sim.MapLandingPrediction = v;
            });
            w.Visible(map.gameObject, () => Predicting);

            // made the first time it shows: its fixed-width cells are measured from their templates, which a hidden panel can't do
            w.LazyPanel(r, () => Predicting, p => Prediction(w, p));
            Autopilot(w, r);
            w.Section(r, "#MechJeb_WindowEd_HoverslamSettings", false, s => Settings(w, s)); //Settings
        }

        // what the simulation predicts, while it runs; Impact is from the orbit alone, but its terrain lookups are kept to here too
        void Prediction(KodeWindow w, UIObject p)
        {
            KodeWindow.Header(p, "#MechJeb_WindowEd_HoverslamPrediction"); //Prediction

            const string time = "123d 12h 12m 12.3s";
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamImpact", time, ct => Time(ct, Sim.ImpactCountdown()), () => Predicting); //Impact
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamIgnition", time, ct => Time(ct, Sim.IgnitionCountdown), () => Predicting); //Ignition
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamTouchdown", time, ct => Time(ct, Sim.LandingCountdown), () => Predicting); //Touchdown
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamDeltaV", "1234.5 m/s", ct => //Hoverslam Δv
            {
                if (IsFinite(Sim.DeltaV)) ct.AppendSI(Sim.DeltaV).Append("m/s");
                else ct.Append("N/A");
            }, () => Predicting);
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamCoordinates", "00° 00' 00\" N, 000° 00' 00\" W", ct => //Coordinates
            {
                if (!IsFinite(Sim.LandingUT))
                {
                    ct.Append("N/A");
                    return;
                }

                double lat = Sim.Lat, lng = Clamp180(Sim.Lng);
                ct.AppendDMS(lat).Append(lat > 0 ? " N" : " S").Append(", ").AppendDMS(lng).Append(lng > 0 ? " E" : " W");
            }, () => Predicting);
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamBiome", "Shores of the Northern Sea", //Biome
                ct => ct.Append(IsFinite(Sim.LandingUT) ? Biome() : "N/A"), () => Predicting);
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamSlope", "89.99°", ct => //Slope
            {
                if (IsFinite(Sim.LandingUT)) ct.Append(Sim.Slope, 2).Append('°');
                else ct.Append("N/A");
            }, () => Predicting);
            GuidanceUi.Pair(w, p, "#MechJeb_HoverslamTerrainAltitude", "-12345.6 m", ct => //Terrain altitude
            {
                if (IsFinite(Sim.LandingUT)) ct.Append(Sim.TerrainAltitude, 1).Append(" m");
                else ct.Append("N/A");
            }, () => Predicting);
        }

        static void Time(CharText ct, double seconds)
        {
            if (IsFinite(seconds)) ct.AppendDHMS(seconds, 1);
            else ct.Append("N/A");
        }

        // Engage hoverslam (the main action), Disengage hoverslam while it runs, and its state
        void Autopilot(KodeWindow w, UIObject r)
        {
            KodeWindow.Header(r, "#MechJeb_WindowEd_HoverslamAutopilot"); //Autopilot

            KodeWindow.PropertyGrid g = w.Properties(r);
            g.Value("#MechJeb_HoverslamState", Memo.Of(() => Ap?.StateKey ?? -1, _ => Ap?.HoverslamState ?? "")); //Hoverslam state

            Layout buttons = KodeWindow.Row(r);
            UIButton engage = KodeWindow.Button(buttons, "#MechJeb_HoverslamEngage", () => //Engage hoverslam
            {
                if (Ap != null) Ap.Enabled = true;
            }, ButtonRole.Primary, true);
            w.Visible(engage.gameObject, () => Ap != null && !Engaged);
            UIButton disengage = KodeWindow.Button(buttons, "#MechJeb_HoverslamDisengage", () => //Disengage hoverslam
            {
                if (Ap != null) Ap.Enabled = false;
            }, ButtonRole.Danger, true);
            w.Visible(disengage.gameObject, () => Engaged);
        }

        void Settings(KodeWindow w, UIObject s)
        {
            KodeWindow.PropertyGrid g = w.Properties(s);
            EditUi.Grid(g, "#MechJeb_HoverslamTouchdownSpeed", () => Ap?.TouchdownSpeed, "m/s", 50); //Touchdown speed
            EditUi.Grid(g, "#MechJeb_HoverslamIgnitionLead", () => Ap?.IgnitionLead, "s", 50); //Ignition lead
            EditUi.Grid(g, "#MechJeb_HoverslamVerticalAltitude", () => Sim?.VerticalAltitude, "m", 50); //Vertical phase altitude
            EditUi.Grid(g, "#MechJeb_HoverslamVerticalAuthority", () => Sim?.VerticalAuthority, "%", 50); //Vertical phase authority
            EditUi.Grid(g, "#MechJeb_HoverslamThrustReserve", () => Sim?.ThrustReserve, "%", 50); //Thrust reserve
            EditUi.Grid(g, "#MechJeb_HoverslamPWMPulseWidth", () => Ap?.PWMPulseWidth, "s", 50); //PWM pulse width
            EditUi.Grid(g, "#MechJeb_HoverslamSimRecalcInterval", () => Sim?.SimRecalcInterval, "s", 50); //Simulation recalc interval
            g.Switch("#MechJeb_HoverslamAutoWarp", () => Ap != null && Ap.AutoWarp, v => //Hoverslam auto-warp
            {
                if (Ap != null) Ap.AutoWarp = v;
            });
            g.Switch("#MechJeb_HoverslamAutostage", () => Ap != null && Ap.Autostage, v => //Autostage
            {
                if (Ap != null) Ap.Autostage = v;
            });
            g.Switch("#MechJeb_HoverslamHoldUpright", () => Ap != null && Ap.HoldUpright, v => //Hold upright after touchdown
            {
                if (Ap != null) Ap.HoldUpright = v;
            });
        }
    }
}
