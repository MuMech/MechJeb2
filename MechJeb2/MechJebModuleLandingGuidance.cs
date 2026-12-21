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

        /// <summary>
        ///     How far a prediction lands from the target, in metres over the ground; NaN when there is no target to measure from: the
        ///     distance is for a position target, or a landed vessel, on the body the prediction lands on. Otherwise the target
        ///     coordinates are 0/0, those of an earlier target or of another body, and the distance means nothing.
        /// </summary>
        internal double DistanceToTarget(ReentrySimulation.Result res)
        {
            // the prediction lands on its own body, which is not the vessel's for a return from a moon
            CelestialBody body = res.Body != null ? res.Body : MainBody;
            double targetLat, targetLon;
            if (Core.Target.Target is PositionTarget && Core.Target.targetBody == body)
            {
                targetLat = Core.Target.targetLatitude;
                targetLon = Core.Target.targetLongitude;
            }
            else if (Core.Target.Target is Vessel target && target.LandedOrSplashed && target.mainBody == body)
            {
                targetLat = target.latitude;
                targetLon = target.longitude;
            }
            else
                return double.NaN;

            return Vector3d.Distance(
                body.GetWorldSurfacePosition(res.EndPosition.Latitude, res.EndPosition.Longitude, 0) - body.position,
                body.GetWorldSurfacePosition(targetLat, targetLon, 0) - body.position);
        }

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
