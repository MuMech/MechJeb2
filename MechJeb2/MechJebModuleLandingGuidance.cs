extern alias JetBrainsAnnotations;
using System.Collections.Generic;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;

namespace MuMech
{
    public class MechJebModuleLandingGuidance : DisplayModule
    {
        private MechJebModuleLandingPredictions _predictor;

        /// <summary>The landing sites (MechJebLandingSites.Sites), kept here for mods that read them from the window.</summary>
        public static List<MechJebLandingSites.LandingSite> LandingSites => MechJebLandingSites.Sites;

        [UsedImplicitly, Persistent(pass = (int)(Pass.GLOBAL | Pass.LOCAL))]
        public int _landingSiteIdx;

        public override void OnStart(PartModule.StartState state)
        {
            _predictor = Core.GetComputerModule<MechJebModuleLandingPredictions>();

            if (MechJebLandingSites.EnsureLoaded() && _landingSiteIdx > LandingSites.Count)
                _landingSiteIdx = 0;
        }

        /// <summary>Forwards to MechJebLandingSites.UseRealKscSites.</summary>
        public static void UseRealKscSites() => MechJebLandingSites.UseRealKscSites();

        // a step in longitude is divided by cos(latitude): the parallels shrink towards the poles
        internal void MoveByMeter(ref EditableAngle angle, double distance, double alt, bool longitude)
        {
            double radius = alt + MainBody.Radius;
            if (longitude) radius *= MechJebLandingSites.ParallelScale(Core.Target.targetLatitude);
            angle += distance * UtilMath.Rad2Deg / radius;
        }

        /// <summary>Forwards to MechJebLandingSites.ParallelScale.</summary>
        internal static double ParallelScale(double latitude) => MechJebLandingSites.ParallelScale(latitude);

        /// <summary>Forwards to the landing autopilot's LandAtKsc.</summary>
        public void SetAndLandTargetKSC() => Core.Landing?.LandAtKsc(this);

        /// <summary>Forwards to the landing autopilot's LandSomewhere.</summary>
        public void LandSomewhere() => Core.Landing?.LandSomewhere(this);

        [GeneralInfoItem("#MechJeb_LandingPredictions", InfoItem.Category.Misc)] //Landing predictions
        private void DrawGUITogglePredictions() { }

        protected override bool AutopilotEngaged => Core.Landing != null && Core.Landing.Enabled;

        public override string GetName() => Localizer.Format("#MechJeb_LandingGuidance_title"); //Landing Guidance

        public override string IconName() => "Landing Guidance";

        protected override bool IsSpaceCenterUpgradeUnlocked() => Vessel.patchedConicsUnlocked();

        public MechJebModuleLandingGuidance(MechJebCore core) : base(core) { }
    }
}
