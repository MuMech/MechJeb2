extern alias JetBrainsAnnotations;
using KSP.Localization;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    // The Utilities window: its open state and position. Its settings are the thrust and staging controllers' fields, and the
    // Autostage switch is the staging controller's (MechJebModuleStagingController.Autostage), on with the window open or closed.
    public class MechJebModuleThrustWindow : DisplayModule
    {
        public MechJebModuleThrustWindow(MechJebCore core) : base(core) { }

        // The Autostage switch was saved here as autostageSavedState: a vessel or craft that still has it gives it to the staging
        // controller, which saves it from then on.
        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);

            if (local != null && bool.TryParse(local.GetValue("autostageSavedState"), out bool on) && on)
                Core.Staging.AutostageSwitch = Core.Staging.Autostage = true;
        }

        [GeneralInfoItem("#MechJeb_AutostageOnce", InfoItem.Category.Misc)] //Autostage Once
        public void AutostageOnceItem() { }

        [GeneralInfoItem("#MechJeb_Autostage", InfoItem.Category.Misc)] //Autostage
        public void Autostage() { }

        /// <summary>
        ///     Active while one of its own settings acts: a limiter of the general throttle limits (not an autopilot's own, which
        ///     apply instead while it flies), the jet flameout limiter, or the Autostage switch.
        /// </summary>
        public override bool IsActive()
        {
            MechJebModuleThrustController.LimitMode limiter = Core.Thrust.Limiter;
            if (limiter == MechJebModuleThrustController.LimitMode.FLAMEOUT) return true;
            if (limiter != MechJebModuleThrustController.LimitMode.NONE && Core.Thrust.LimitsOverrideUser == null) return true;
            return Core.Staging.Enabled && Core.Staging.Autostage;
        }

        public override string GetName() => Localizer.Format("#MechJeb_Utilities_title"); //"Utilities"

        public override string IconName() => "Utilities";
    }
}
