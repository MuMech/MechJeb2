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

        /// <summary>
        ///     Makes the landing site chosen in the list the position target. <see cref="_landingSiteIdx" /> counts only the sites of the
        ///     vessel's body, and is clamped to them; nothing happens when that body has none. The site's position is read after
        ///     <see cref="UseRealKscSites" />, since the KSC sites move once the game knows where its buildings are.
        /// </summary>
        internal void SetTargetToChosenSite()
        {
            List<MechJebLandingSites.LandingSite> all = MechJebLandingSites.Sites;
            CelestialBody body = Core.vessel != null ? Core.vessel.mainBody : null;
            int count = all?.Count ?? 0;
            int wanted = _landingSiteIdx < 0 ? 0 : _landingSiteIdx;
            int index = -1, found = 0;
            for (int i = 0; i < count; i++)
            {
                if (all[i].Body != body) continue;
                index = i;
                if (found++ == wanted) break;
            }

            if (index < 0) return;
            MechJebLandingSites.UseRealKscSites();
            MechJebLandingSites.LandingSite site = MechJebLandingSites.Sites[index];
            Core.Target.SetPositionTarget(body, site.Latitude, site.Longitude);
        }

        // a step in longitude is divided by cos(latitude): the parallels shrink towards the poles
        internal void MoveByMeter(EditableAngle angle, double distance, double alt, bool longitude)
        {
            double radius = alt + MainBody.Radius;
            if (longitude) radius *= MechJebLandingSites.ParallelScale(Core.Target.targetLatitude);
            angle.Set(angle + distance * UtilMath.Rad2Deg / radius);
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
