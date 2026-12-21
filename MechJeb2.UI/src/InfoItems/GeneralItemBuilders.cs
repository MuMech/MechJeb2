using System;
using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace MuMech.UI
{
    /// <summary>
    /// The KodeKit widgets of MechJeb's GeneralInfoItems, by item id: their methods in MechJeb2 are empty and only register
    /// the item. Another mod's item has no builder and shows as its name only. Builders take the refresh list for work done at the
    /// window's refresh rate: the value readouts that walk parts or bodies run there, not every frame.
    /// </summary>
    public static partial class GeneralItemBuilders
    {
        delegate void Builder(KodeWindow w, IPart parent, object target, List<Action> refresh);

        static readonly Dictionary<string, Builder> builders = new Dictionary<string, Builder>
        {
            ["General:SolarPanelController.SolarPanelDeployButton"] = (w, p, t, r) =>
                DeployButton(w, p, (MechJebModuleDeployableController)t, "#MechJeb_SolarPanelDeployButton"), //"Auto-deploy solar panels"
            ["General:DeployableAntennaController.AntennaDeployButton"] = (w, p, t, r) =>
                DeployButton(w, p, (MechJebModuleDeployableController)t, "#MechJeb_Autodeployantennas"), //"Auto-deploy antennas"
            ["General:StagingController.AutostageSettingsInfoItem"] = (w, p, t, r) => AutostageSettings(w, p, (MechJebModuleStagingController)t),
            ["General:StagingController.ClampAutostageThrust"] = (w, p, t, r) => ClampAutostageThrust(w, p, (MechJebModuleStagingController)t),
            ["General:ThrustWindow.AutostageOnceItem"] = (w, p, t, r) => AutostageOnce(w, p, (MechJebModuleThrustWindow)t),
            ["General:InfoItems.HorizontalSeparator"] = (w, p, t, r) => Separator(p),
            ["General:InfoItems.AllStageStats"] = (w, p, t, r) =>
            {
                var table = new StageStatsTable(w, p, ((MechJebModuleInfoItems)t).StageStatsHelper);
                r.Add(table.Refresh);
            },

            // MechJebModuleInfoItems
            ["General:InfoItems.DockingGuidanceVelocity"] = (w, p, t, r) => DockingVelocity(w, p, r, (MechJebModuleInfoItems)t),
            ["General:InfoItems.DockingGuidanceAngularVelocity"] = (w, p, t, r) => DockingAngularVelocity(w, p, r, (MechJebModuleInfoItems)t),
            ["General:InfoItems.DockingGuidancePosition"] = (w, p, t, r) => DockingPosition(w, p, r, (MechJebModuleInfoItems)t),
            ["General:InfoItems.AllPlanetPhaseAngles"] = (w, p, t, r) => PhaseAngles(w, p, r, (MechJebModuleInfoItems)t, true),
            ["General:InfoItems.AllMoonPhaseAngles"] = (w, p, t, r) => PhaseAngles(w, p, r, (MechJebModuleInfoItems)t, false),
            ["General:InfoItems.LatLonClipbardCopy"] = (w, p, t, r) =>
            {
                var items = (MechJebModuleInfoItems)t;
                KodeWindow.Button(p, "#MechJeb_InfoItems_CopytoClipboard", () =>
                {
                    items.CopyLatLonAltToClipboard();
                    Toasts.Show("#MechJeb_NewUI_Toast_LatLonCopied", ToastSeverity.Success);
                }, true); //"Copy Lat/Lon/Alt to Clipboard"
            },
            ["General:InfoItems.DebugString"] = (w, p, t, r) => PoolsStatusRows(w, p),

            // MechJebModuleLandingGuidance, MechJebModuleMenu
            ["General:LandingGuidance.DrawGUITogglePredictions"] = (w, p, t, r) => new LandingPredictionsBlock(w, p, (MechJebModuleLandingGuidance)t),
            ["General:Menu.MenuPosition"] = (w, p, t, r) => MenuView.BuildMenuPosition(w, p, (MechJebModuleMenu)t),

            // MechJebModuleRCSBalancer, MechJebModuleRCSController
            ["General:RCSBalancer.RCSBalancerInfoItem"] = (w, p, t, r) => RcsBalancerInfo(w, p, (MechJebModuleRCSBalancer)t),
            ["General:RCSBalancer.RCSThrusterStateInfoItem"] = (w, p, t, r) => RcsThrusterStates(w, p, r, (MechJebModuleRCSBalancer)t),
            ["General:RCSBalancer.RCSPartThrottlesInfoItem"] = (w, p, t, r) => RcsPartThrottles(w, p, r, (MechJebModuleRCSBalancer)t),
            ["General:RCSBalancer.ControlVectorInfoItem"] = (w, p, t, r) => ControlVector(w, p),
            ["General:RCSController.PIDGUI"] = (w, p, t, r) => RcsPid(w, p, (MechJebModuleRCSController)t),

            // MechJebModuleSmartASS, MechJebModuleSmartRcs
            ["General:SmartASS.AutoDisableSmartASS"] = (w, p, t, r) =>
            {
                var s = (MechJebModuleSmartASS)t;
                w.Toggle(p, s.Core.eduMode ? "#MechJeb_SmartASS_checkbox1" : "#MechJeb_SmartASS_checkbox2", () => s.autoDisableSmartASS,
                    v => s.autoDisableSmartASS = v); //"Disable SmartACS automatically" : "Disable SmartASS automatically"
            },
            ["General:SmartRcs.AutoDisableSmartRCS"] = (w, p, t, r) =>
            {
                var s = (MechJebModuleSmartRcs)t;
                w.Toggle(p, "#MechJeb_SmartRcs_checkbox1", () => s.autoDisableSmartRCS, v => s.autoDisableSmartRCS = v); //"Disable SmartRcs automatically"
            },

            // MechJebModuleThrustController, MechJebModuleThrustWindow, MechJebModuleWarpController
            ["General:ThrustController.LimitToMaxDynamicPressureInfoItem"] = (w, p, t, r) => LimitToMaxDynamicPressure(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.LimitToPreventOverheatsInfoItem"] = (w, p, t, r) => LimitToPreventOverheats(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.LimitToPreventFlameoutInfoItem"] = (w, p, t, r) => LimitToPreventFlameout(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.LimitToPreventUnstableIgnitionInfoItem"] = (w, p, t, r) =>
                LimitToPreventUnstableIgnition(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.AutoRCsUllageInfoItem"] = (w, p, t, r) => AutoRcsUllage(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.LimitAccelerationInfoItem"] = (w, p, t, r) => LimitAcceleration(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.LimitThrottleInfoItem"] = (w, p, t, r) => LimitThrottle(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.LimiterMinThrottleInfoItem"] = (w, p, t, r) => LimiterMinThrottle(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.DifferentialThrottleMenu"] = (w, p, t, r) => DifferentialThrottle(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustController.LimitElectricInfoItem"] = (w, p, t, r) => LimitElectric(w, p, (MechJebModuleThrustController)t),
            ["General:ThrustWindow.Autostage"] = (w, p, t, r) => Autostage(w, p, (MechJebModuleThrustWindow)t),
            ["General:NodeExecutor.ManeuverTimeline"] = (w, p, t, r) => ManeuverTimelinePanel.Build(w, p, (MechJebModuleNodeExecutor)t),
            ["General:WarpController.ControlWarpButton"] = (w, p, t, r) => ControlWarpButton(w, p, (MechJebModuleWarpController)t),

            // VesselState
            ["General:VesselState.DebugString"] = (w, p, t, r) => VesselDebugString(w, p),
            ["General:VesselState.RCSTranslation"] = (w, p, t, r) => RcsVector(w, p, "#MechJeb_RCSTranslation", () => ((VesselState)t).RCSThrustAvailable), //"RCS Translation"
            ["General:VesselState.RCSTorque"] = (w, p, t, r) => RcsVector(w, p, "#MechJeb_RCSTorque", () => ((VesselState)t).RCSTorqueAvailable), //"RCS Torque"
            ["General:VesselState.TorqueCompare"] = (w, p, t, r) => TorqueCompare(w, p, r, (VesselState)t),
        };

        public static bool Has(string id) => builders.ContainsKey(id);

        /// <summary>Build the native version of a general item, by id; false when there is none.</summary>
        public static bool TryBuild(KodeWindow w, IPart parent, GeneralInfoItem item, List<Action> refresh)
        {
            if (!builders.TryGetValue(item.id, out Builder b)) return false;
            b(w, parent, item.Target, refresh);
            return true;
        }

        /// <summary>Build a general item by id from its module (for windows that show the item among their own rows).</summary>
        public static void Build(KodeWindow w, IPart parent, string id, object target, List<Action> refresh = null) =>
            builders[id](w, parent, target, refresh ?? new List<Action>());

        // ---- the items ----

        /// <summary>SolarPanelDeployButton / AntennaDeployButton: auto-deploy toggle + "Toggle ... (currently ...)" button.</summary>
        static void DeployButton(KodeWindow w, IPart parent, MechJebModuleDeployableController c, string autoKey)
        {
            // a part's blacklist can leave the core without the controller
            if (c == null) return;
            w.Toggle(parent, autoKey, () => c.AutoDeploy, v => c.AutoDeploy = v);
            IPart button = KodeWindow.Button(parent, c.CurrentButtonText ?? " ", c.ToggleDeploy, true);
            // a headless button's text is its node's
            UIButton b = KodeWindow.InHeadless(button) ? null : KodeWindow.ObjectOf(button).GetComponent<UIButton>();
            string shown = c.CurrentButtonText;
            w.AddSync(() =>
            {
                string s = c.CurrentButtonText;
                if ((object)s == shown) return; // the controller swaps between cached strings
                shown = s;
                if (b != null) b.Text(s ?? " ");
                else button.Node.Text = s ?? " ";
            });
        }

        /// <summary>MechJebModuleStagingController.AutostageSettingsInfoItem, as a property grid.</summary>
        static void AutostageSettings(KodeWindow w, IPart parent, MechJebModuleStagingController s)
        {
            OptionRows.AutostageSettings(w, parent, s, s);
        }

        static void ClampAutostageThrust(KodeWindow w, IPart parent, MechJebModuleStagingController s)
        {
            IPart row = KodeWindow.Row(parent);
            KodeWindow.Label(row, CachedLocalizer.Instance.MechJebAscentLabel44, true); //"Clamp AutoStage Thrust "
            EditFields.Field(w, row, () => s.ClampAutoStageThrustPct.Text, x => OptionRows.SetClamp(s, x), 50, () => s.ClampAutoStageThrustPct.IsParsed,
                kind: FieldKind.Number, range: EditUi.Range(s.ClampAutoStageThrustPct));
            KodeWindow.Label(row, "%");
        }

        /// <summary>MechJebModuleThrustWindow.AutostageOnceItem: "Autostaging (active once)" or the "Autostage once" button.</summary>
        static void AutostageOnce(KodeWindow w, IPart parent, MechJebModuleThrustWindow window)
        {
            MechJebModuleStagingController s = window.Core.Staging;
            string once = KSP.Localization.Localizer.Format("#MechJeb_Utilities_label1", KSP.Localization.Localizer.Format("#MechJeb_Utilities_label1_1"));
            string always = KSP.Localization.Localizer.Format("#MechJeb_Utilities_label1", " ");
            IPart status = w.BoundLabel(parent, () => s.AutostagingOnce ? once : always, true);
            w.Visible(status, () => s.Enabled);
            IPart b = KodeWindow.Button(parent, "#MechJeb_Utilities_button1", () => s.AutostageOnce(), true); //"Autostage once"
            w.Visible(b, () => !s.Enabled);
        }

        static void Separator(IPart parent)
        {
            KodeWindow.Rule(parent);
        }
    }
}
