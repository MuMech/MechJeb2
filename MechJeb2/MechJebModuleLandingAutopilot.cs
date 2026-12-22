extern alias JetBrainsAnnotations;
using System;
using KSP.Localization;
using MechJebLib.Primitives;
using ModuleWheels;
using MuMech.Landing;
using UnityEngine;

namespace MuMech
{
    // Landing AP TODO / BUG list
    // - Fix the auto wrap stop start dance
    // - Replace the openGL code with a LineRenderer
    // -
    public class MechJebModuleLandingAutopilot : AutopilotModule
    {
        private bool _deployedGears;
        public bool LandAtTarget;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble TouchdownSpeed = EditableRanges.Min(new EditableDouble(0.5), 0);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool DeployGears = true;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableInt LimitGearsStage = EditableRanges.Min(new EditableInt(0), 0);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool DeployChutes = true;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableInt LimitChutesStage = EditableRanges.Min(new EditableInt(0), 0);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool RCSAdjustment = true;

        // Drop the current stage just above the atmosphere, and aim for what will land, not what is flying now. For a capsule and its service stage.
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool JettisonBeforeEntry = false;

        /// <summary>
        ///     The deorbit burns aim for <see cref="EntryPeriapsis" /> when this is on, and for a periapsis 10 % of the body's radius
        ///     below the surface (a steep entry) when it is off.
        /// </summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool CustomEntryPeriapsis;

        /// <summary>The periapsis altitude the deorbit burns aim for, in m (shown in km); below zero is under the surface.</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult EntryPeriapsis = new EditableDoubleMult(35000, 1000);

        /// <summary>Through the atmosphere, nose first (a spaceplane) when on, heat shield first (a capsule) when off.</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool EntryPrograde;

        // the angle of attack of each entry attitude, in degrees, nose up: a capsule and a spaceplane want very different ones
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble EntryAoARetrograde = 0;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble EntryAoAPrograde = 40;

        /// <summary>The angle of attack of the entry attitude chosen now, in degrees, nose up.</summary>
        public EditableDouble EntryAoA => EntryPrograde ? EntryAoAPrograde : EntryAoARetrograde;

        /// <summary>The angle of attack used, in degrees: <see cref="EntryAoA" /> kept within ±90°.</summary>
        public double EntryAoADegrees => MechJebLib.Utils.Statics.Clamp(EntryAoA.Val, -90, 90);

        /// <summary>Heat shield first at no angle of attack: the attitude the landing has always held, and the simulation assumed.</summary>
        public bool EntryAttitudeIsDefault => !EntryPrograde && EntryAoADegrees == 0;

        /// <summary>
        ///     Enough thrust for a course correction, one test for both steps: CoastToDeceleration went to CourseCorrection on any thrust
        ///     above 0 and CourseCorrection came back on 0 or less, so a pod whose thrust read a hair above 0 switched every frame.
        /// </summary>
        public bool CanCorrectCourse => VesselState.LimitedMaxThrustAcceleration > 0.05;

        /// <summary>
        ///     The hoverslam autopilot flies the braking: one burn at full thrust, as late as it can start, then its vertical descent.
        ///     The landing aims with the hoverslam's touchdown point. Only on a body without an atmosphere: the hoverslam simulation
        ///     has no drag.
        /// </summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool HoverslamBraking;

        /// <summary>The hoverslam autopilot, which flies the braking when <see cref="UseHoverslamBraking" />.</summary>
        internal MechJebModuleHoverslamAutopilot HoverslamAutopilot => _hoverslamAutopilot ??= Core.GetComputerModule<MechJebModuleHoverslamAutopilot>();

        private MechJebModuleHoverslamAutopilot _hoverslamAutopilot;

        /// <summary>The hoverslam can fly the braking here: no atmosphere, and its autopilot unlocked.</summary>
        internal bool HoverslamBrakingAvailable => Vessel != null && !MainBody.atmosphere && HoverslamAutopilot != null && !HoverslamAutopilot.TechLocked;

        /// <summary>The braking is the hoverslam's: the option on, where it is available.</summary>
        internal bool UseHoverslamBraking => HoverslamBraking && HoverslamBrakingAvailable;

        /// <summary>The hoverslam simulation has an ignition and a touchdown point now.</summary>
        internal bool HoverslamReady => UseHoverslamBraking && MechJebLib.Utils.Statics.IsFinite(Core.Hoverslam.IgnitionUT) &&
            MechJebLib.Utils.Statics.IsFinite(Core.Hoverslam.LandingUT);

        /// <summary>The hoverslam takes over this long before its ignition, to turn to the ignition attitude.</summary>
        internal const double HOVERSLAM_HANDOVER_LEAD = 60;

        /// <summary>The coast to the braking hands over to the hoverslam: it has an ignition, less than the turn's lead away.</summary>
        internal bool HoverslamHandoverDue => HoverslamReady && Core.Hoverslam.IgnitionCountdown < HOVERSLAM_HANDOVER_LEAD;

        // The hoverslam's last touchdown point, which the landing aims with: kept while the simulation has none for a moment (a
        // failed run, a recalculation), so the aim doesn't jump to the standard descent's point, which is elsewhere by design.
        private bool   _hoverslamAimValid;
        private double _hoverslamAimLat, _hoverslamAimLng, _hoverslamAimAlt, _hoverslamAimUT, _hoverslamAimIgnitionUT;

        /// <summary>
        ///     The landing aims with the hoverslam's touchdown point only this long before its ignition. Earlier, a long coast makes it
        ///     jump by kilometres from one run to the next (the ignition by seconds), more than the course corrections' tolerance, and
        ///     they never settle: the landing's own prediction aims until then.
        /// </summary>
        internal const double HOVERSLAM_AIM_LEAD = 300;

        /// <summary>The landing aims with the hoverslam's touchdown point: it has one, and the ignition is near.</summary>
        internal bool HoverslamAim => UseHoverslamBraking && _hoverslamAimValid && _hoverslamAimIgnitionUT - VesselState.Time < HOVERSLAM_AIM_LEAD;

        // the simulation runs while the landing may hand over to it, so its touchdown point is there to aim with
        private void UpdateHoverslam()
        {
            bool user = UseHoverslamBraking;
            if (user != Core.Hoverslam.Users.Contains(this))
            {
                if (user) Core.Hoverslam.Users.Add(this);
                else Core.Hoverslam.Users.Remove(this);
            }

            if (!HoverslamReady) return;
            _hoverslamAimValid = true;
            _hoverslamAimLat   = Core.Hoverslam.Lat;
            _hoverslamAimLng   = Core.Hoverslam.Lng;
            _hoverslamAimAlt   = Core.Hoverslam.TerrainAltitude;
            _hoverslamAimUT    = Core.Hoverslam.LandingUT;
            _hoverslamAimIgnitionUT = Core.Hoverslam.IgnitionUT;
        }

        // the hoverslam the landing engaged goes off with it
        private void ReleaseHoverslam()
        {
            if (CurrentStep is HoverslamDescent && HoverslamAutopilot != null)
                HoverslamAutopilot.Enabled = false;
            Core.Hoverslam.Users.Remove(this);
            _hoverslamAimValid = false;
        }

        /// <summary>An entry other than the steep, retrograde one the landing has always flown.</summary>
        public bool HasEntryProfile => CustomEntryPeriapsis || !EntryAttitudeIsDefault;

        /// <summary>Whether the vessel's body has an atmosphere, where the entry profile applies.</summary>
        internal bool BodyHasAtmosphere => Core.vessel != null && Core.vessel.mainBody != null && Core.vessel.mainBody.atmosphere;

        /// <summary>The periapsis radius the deorbit burns aim for.</summary>
        public double EntryPeriapsisRadius() => CustomEntryPeriapsis ? MainBody.Radius + EntryPeriapsis.Val : 0.9 * MainBody.Radius;

        private float  _entryAngleTime = float.NegativeInfinity;
        private double _entryAngle     = double.NaN;

        /// <summary>
        ///     The flight path angle at the top of the atmosphere, relative to the surface, in degrees (below zero: going down). Above
        ///     the atmosphere it is the angle after a deorbit burn made now to the entry periapsis, or the current orbit's once that
        ///     reaches the atmosphere. NaN with no atmosphere, inside it, or when the orbit misses it. Worked out at most four times a
        ///     second, so a read-out can call it every frame.
        /// </summary>
        public double EntryAngle()
        {
            if (Time.unscaledTime - _entryAngleTime < 0.25f) return _entryAngle;
            _entryAngleTime = Time.unscaledTime;
            try
            {
                _entryAngle = ComputeEntryAngle();
            }
            catch (Exception)
            {
                _entryAngle = double.NaN; // a degenerate orbit (escaping, straight down)
            }

            return _entryAngle;
        }

        private double ComputeEntryAngle()
        {
            if (Vessel == null || !MainBody.atmosphere) return double.NaN;

            double atmosphereRadius = MainBody.Radius + MainBody.RealMaxAtmosphereAltitude();
            Vector3d r = VesselState.CoM - MainBody.position;
            double radius = r.magnitude;
            if (radius <= atmosphereRadius) return double.NaN;

            Vector3d v = VesselState.OrbitalVelocity;
            if (Orbit.PeR >= atmosphereRadius)
                v += OrbitalManeuverCalculator.DeltaVToChangePeriapsis(Orbit, VesselState.Time, EntryPeriapsisRadius());

            // the speed and its horizontal part at the top of the atmosphere, from the energy and the angular momentum
            double mu = MainBody.gravParameter;
            double speedSqr = v.sqrMagnitude + 2 * mu * (1 / atmosphereRadius - 1 / radius);
            Vector3d h = Vector3d.Cross(r, v);
            double horizontal = h.magnitude / atmosphereRadius;
            if (speedSqr <= horizontal * horizontal) return double.NaN; // the periapsis is above the atmosphere
            double vertical = -Math.Sqrt(speedSqr - horizontal * horizontal);

            // relative to the surface: the body's rotation along the track is the same at every point of the orbit, ω r cos(inclination)
            horizontal -= Vector3d.Dot(MainBody.angularVelocity, h.normalized) * atmosphereRadius;

            return Math.Atan2(vertical, Math.Abs(horizontal)) * UtilMath.Rad2Deg;
        }

        /// <summary>
        ///     Holds the entry attitude for an airflow <paramref name="airVelocity" /> (the vessel's velocity relative to the air) and
        ///     a local vertical <paramref name="up" />: nose first or heat shield first, nose up by the angle of attack, at the roll of
        ///     <see cref="EntryAxes" />. The roll is held either way: a drag cube is a box, so even a round pod's lift depends on it, and the
        ///     reentry simulation assumes this one.
        /// </summary>
        public void EntryAttitudeTo(Vector3d airVelocity, Vector3d up)
        {
            EntryAxes(airVelocity, up, EntryPrograde, EntryAoADegrees, out Vector3d nose, out Vector3d top);
            Core.Attitude.AttitudeTo(QuaternionD.LookRotation(nose, top), AttitudeReference.INERTIAL, this);
        }

        /// <summary>
        ///     The nose and the top of a vessel at the entry attitude, in the frame of the airflow: <paramref name="aoaDegrees" /> above
        ///     the airflow nose first, or above the reverse of it heat shield first, the top up. The reentry simulation uses the same axes.
        /// </summary>
        /// <summary>
        ///     The angle of attack, at most <paramref name="aoaDegrees" />, the vessel can hold with <paramref name="pitchTorque" /> (its
        ///     reaction wheels and RCS, kN m) against the airflow's pitching moment: as the air thickens, a capsule's attitude control
        ///     loses to the moment and it sinks towards its trim, with less lift than the angle asked for gives (a Mk1 pod at 15 degrees
        ///     held about 8 at 30 km on 3.2x Kerbin). Lowered by bisection to where the moment equals the torque.
        /// </summary>
        public static double HoldableAoA(SimulatedVessel vessel, Vector3d airVelocity, Vector3d up, bool prograde, double aoaDegrees,
            double dynamicPressurekPa, float mach, double pitchTorque)
        {
            if (aoaDegrees == 0 || pitchTorque <= 0 || dynamicPressurekPa <= 0 || airVelocity.sqrMagnitude < 1)
                return aoaDegrees;

            double Moment(double aoa)
            {
                EntryAxes(airVelocity, up, prograde, aoa, out Vector3d nose, out Vector3d top);
                QuaternionD toWorld = QuaternionD.LookRotation(-top, nose);
                return Math.Abs(vessel.PitchMoment(QuaternionD.Inverse(toWorld) * airVelocity, dynamicPressurekPa, mach));
            }

            if (Moment(aoaDegrees) <= pitchTorque) return aoaDegrees;
            if (Moment(0) > pitchTorque) return 0; // can't even hold the airflow's axis: what it trims at isn't modelled

            double held = 0, over = aoaDegrees;
            for (int i = 0; i < 6; i++)
            {
                double mid = 0.5 * (held + over);
                if (Moment(mid) <= pitchTorque) held = mid;
                else over = mid;
            }

            return held;
        }

        public static void EntryAxes(Vector3d airVelocity, Vector3d up, bool prograde, double aoaDegrees, out Vector3d nose, out Vector3d top)
        {
            Vector3d f = airVelocity.normalized;
            Vector3d u = Vector3d.Exclude(f, up);
            // falling straight down there is no "up" across the airflow: any direction across it will do
            u = u.sqrMagnitude > 1e-8 ? u.normalized : Vector3d.Exclude(f, Math.Abs(f.x) < 0.9 ? Vector3d.right : Vector3d.forward).normalized;

            double a = aoaDegrees * UtilMath.Deg2Rad;
            double cos = Math.Cos(a), sin = Math.Sin(a);
            if (prograde)
            {
                nose = cos * f + sin * u;
                top  = cos * u - sin * f;
            }
            else
            {
                nose = -cos * f + sin * u;
                top  = cos * u + sin * f;
            }
        }

        /// <summary>The landing's own Auto-warp: its steps and the burns the node executor flies for it use it while it is engaged.</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool Autowarp = true;

        /// <summary>
        ///     In vacuum, the deceleration burn brakes over the landing site to the final descent's speed instead of to a stop, and
        ///     the final descent follows without the hover that kills the horizontal velocity.
        /// </summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool KeepDescending = true;

        /// <summary>Keep descending applies here: a body with no atmosphere.</summary>
        public bool KeepDescendingAvailable => MainBody != null && !MainBody.atmosphere;

        /// <summary>The landing keeps descending through the end of the deceleration burn: on, and on a body with no atmosphere.</summary>
        public bool UseKeepDescending => KeepDescending && KeepDescendingAvailable;

        /// <summary>
        ///     The landing's own "Keep limited throttle over": the thrust controller uses it while the landing is engaged, with the
        ///     general values of the other limits.
        /// </summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool LimiterMinThrottle;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult MinThrottle = EditableRanges.Of(new EditableDoubleMult(0.05, 0.01), 0, 1);

        // false until the landing's own values were first copied from the general ones (InitOwnValuesIfNeeded)
        [JetBrainsAnnotations::JetBrains.Annotations.UsedImplicitly]
        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool OwnValuesInitialized;

        /// <summary>The limits the landing flies with: the general ones, with its own minimum throttle.</summary>
        public IThrustLimits ThrustLimits =>
            _thrustLimits ??= new ThrustLimitsWithOwnMinThrottle(Core.Thrust, () => LimiterMinThrottle, v => LimiterMinThrottle = v, MinThrottle);

        private IThrustLimits _thrustLimits;

        /// <summary>
        ///     The landing's own Auto-warp and minimum throttle start as a copy of the general ones, once. The core calls this after
        ///     its settings reload and saves at once when it returns true.
        /// </summary>
        public bool InitOwnValuesIfNeeded()
        {
            if (OwnValuesInitialized) return false;
            Autowarp             = Core.Node.Autowarp;
            LimiterMinThrottle   = Core.Thrust.LimiterMinThrottle;
            MinThrottle.Val      = Core.Thrust.MinThrottle.Val;
            OwnValuesInitialized = true;
            return true;
        }

        // the stage the jettison fires, the one that was next at engage; -1 for no jettison
        private int _dropStage = -1;

        // the jettison has to happen at normal speed
        public bool NearJettison => _dropStage >= 0 &&VesselState.AltitudeASL < MainBody.RealMaxAtmosphereAltitude() + 30000;

        // This is used to adjust the height at which the parachutes semi deploy as a means of
        // targeting the landing in an atmosphere where it is not possible to control atitude
        // to perform course correction burns.
        private ParachutePlan _parachutePlan;

        //Landing prediction data:
        private MechJebModuleLandingPredictions _predictor;
        public ReentrySimulation.Result Prediction => _predictor.Result;

        /// <summary>The landing's predictor, for a simulation of an orbit the vessel isn't on yet (the deorbit burn's glide).</summary>
        internal MechJebModuleLandingPredictions Predictor => _predictor;

        private ReentrySimulation.Result _errorPrediction => _predictor.GetErrorResult();

        public bool PredictionReady //We shouldn't do any autopilot stuff until this is true
        {
            get
            {
                // Check that there is a prediction and that it is a landing prediction.
                if (Prediction == null)
                {
                    return false;
                }

                return Prediction.Outcome == ReentrySimulation.Outcome.LANDED;
            }
        }

        // We shouldn't try to use an ErrorPrediction until this is true.
        private bool _errorPredictionReady => _errorPrediction is { Outcome: ReentrySimulation.Outcome.LANDED };

        // read about ten times per tick, and each read walks the chutes' drag cubes and the atmosphere
        private double _decelerationEndAltitudeTime = -1;
        private double _decelerationEndAltitudeCached;

        private double _landingAltitudeTime = -1;
        private double _landingAltitudeCached;

        // read about ten times per tick, and each read queries the terrain
        private double _landingAltitude
        {
            get
            {
                if (_landingAltitudeTime != Time.fixedTime)
                {
                    _landingAltitudeCached = ComputeLandingAltitude;
                    _landingAltitudeTime = Time.fixedTime;
                }

                return _landingAltitudeCached;
            }
        }

        private double ComputeLandingAltitude // The altitude above sea level of the terrain at the landing site
        {
            get
            {
                if (!PredictionReady) return 0;

                // Although we know the landingASL as it is in the prediction, we suspect that
                // it might sometimes be incorrect. So to check we will calculate it again here,
                // and if the two differ log an error. It seems that this terrain ASL calls when
                // made from the simulatiuon thread are regularly incorrect, but are OK when made
                // from this thread. At the time of writting (KSP0.23) there seem to be several
                // other things going wrong with he terrain system, such as visual glitches as
                // we as the occasional exceptions being thrown when calls to the CelestialBody
                // object are made. I suspect a bug or some sort - for now this hack improves
                // the landing results.
                {
                    double checkASL = Prediction.Body.TerrainAltitude(Prediction.EndPosition.Latitude, Prediction.EndPosition.Longitude);
                    // ReSharper disable once CompareOfFloatsByEqualityOperator
                    // ReSharper disable once RedundantCheckBeforeAssignment
                    if (checkASL != Prediction.EndASL)
                    {
                        // I know that this check is not required as we might as well always make
                        // the asignment. However this allows for some debug monitoring of how often this is occuring.
                        Prediction.EndASL = checkASL;
                    }
                }

                return Prediction.EndASL;
            }
        }

        // The altitude above sea level of the ground at the predicted landing site, 0 without a landing prediction
        public double LandingAltitude => _landingAltitude;

        // The current position of the landing site: the hoverslam's touchdown when it flies the braking and has one
        public Vector3d LandingSite =>
            HoverslamAim
                ? MainBody.GetWorldSurfacePosition(_hoverslamAimLat, _hoverslamAimLng, _hoverslamAimAlt) - MainBody.position
                : MainBody.GetWorldSurfacePosition(Prediction.EndPosition.Latitude,
                    Prediction.EndPosition.Longitude, _landingAltitude) - MainBody.position;

        // The position where the landing site will be when we land at it: the hoverslam's turned by the body's rotation until then,
        // as the target is in ComputeCourseCorrection
        private Vector3d _rotatedLandingSite =>
            HoverslamAim ? MainBody.position + MainBody.RotationOver(_landingUT - VesselState.Time) * LandingSite : Prediction.WorldEndPosition();

        // when the landing happens, with the landing site above
        private double _landingUT => HoverslamAim ? _hoverslamAimUT : Prediction.EndUT;

        public IDescentSpeedPolicy DescentSpeedPolicy;
        private double _vesselAverageDrag;

        /// <summary>The landing's phases, in the order it flies them.</summary>
        internal enum LandingPhase { None, Deorbit, Coast, Brake, Descend }

        /// <summary>The phase the current step belongs to: the course corrections are part of the coast.</summary>
        internal LandingPhase Phase
        {
            get
            {
                switch (CurrentStep)
                {
                    case DeorbitBurn _:
                    case LowDeorbitBurn _:
                    case PlaneChange _:
                    case UntargetedDeorbit _:
                        return LandingPhase.Deorbit;
                    case CourseCorrection _:
                    case CoastToDeceleration _:
                        return LandingPhase.Coast;
                    case DecelerationBurn _:
                    case HoverslamDescent _:
                        return LandingPhase.Brake;
                    case KillHorizontalVelocity _:
                    case FinalDescent _:
                        return LandingPhase.Descend;
                    default:
                        return LandingPhase.None;
                }
            }
        }

        /// <summary>What the landing does now, in the player's words: the step's detail, or its status where it has none.</summary>
        internal string Detail => CurrentStep?.Detail ?? Status;

        /// <summary>The step and the descent speed policy, for a bug report.</summary>
        internal string Diagnostics =>
            (CurrentStep?.GetType().Name ?? "-") + ", " + (DescentSpeedPolicy?.GetType().Name ?? "-") + (UseAtmosphereToBrake() ? ", air braking" : "");

        public MechJebModuleLandingAutopilot(MechJebCore core)
            : base(core)
        {
        }

        public override void OnStart(PartModule.StartState state) => _predictor = Core.GetComputerModule<MechJebModuleLandingPredictions>();

        //public interface:

        /// <summary>
        ///     Sets the KSC Pad site of this body as the target and lands there (the "Land at KSC" action). The controller is the
        ///     autopilot's user: not the autopilot itself, a user that ReleaseControl keeps.
        /// </summary>
        public void LandAtKsc(object controller)
        {
            MechJebLandingSites.EnsureLoaded();
            if (!MechJebLandingSites.TryFind(MechJebLandingSites.KSC_PAD_SITE, MainBody, out MechJebLandingSites.LandingSite ksc))
            {
                ScreenMessages.PostScreenMessage("MechJeb: no KSC Pad landing site on " + MainBody.bodyName);
                return;
            }

            Core.Target.SetPositionTarget(MainBody, ksc.Latitude, ksc.Longitude);
            LandAtPositionTarget(controller);
        }

        /// <summary>Stops any landing and lands wherever the orbit comes down (the "Land somewhere" action), for that user.</summary>
        public void LandSomewhere(object controller)
        {
            StopLanding();
            LandUntargeted(controller);
        }

        public void LandAtPositionTarget(object controller)
        {
            // every step lands at the target coordinates on this body
            if (!Core.Target.SurfaceTargetExists(MainBody))
            {
                ScreenMessages.PostScreenMessage(Localizer.Format("#MechJeb_LandingGuidance_noSurfaceTarget", MainBody.displayName.LocalizeRemoveGender()), 5,
                    ScreenMessageStyle.UPPER_CENTER); //Land at target: the target is not a point on <<1>>'s surface.
                return;
            }

            // engaged anew, it may warp again even after the player stopped another autopilot's warp
            Core.Warp.ClearStop();
            LandAtTarget = true;
            Users.Add(controller);

            _predictor.Users.Add(this);
            Vessel.RemoveAllManeuverNodes(); // For the benefit of the landing predictions module

            _deployedGears = false;
            _dropStage = JettisonBeforeEntry && MainBody.atmosphere && NextStageDropsParts() ? Vessel.currentStage - 1 : -1;

            // Create a new parachute plan
            _parachutePlan = new ParachutePlan(this);
            _parachutePlan.StartPlanning();

            if (Orbit.PeA < 0)
                SetStep(new CourseCorrection(Core));
            else if (UseLowDeorbitStrategy())
                SetStep(new PlaneChange(Core));
            else
                SetStep(new DeorbitBurn(Core));
        }

        public void LandUntargeted(object controller)
        {
            Core.Warp.ClearStop();
            LandAtTarget = false;
            Users.Add(controller);

            // the predicted landing site gives the ground altitude the chutes are armed above
            _predictor.Users.Add(this);

            _deployedGears = false;
            _dropStage = JettisonBeforeEntry && MainBody.atmosphere && NextStageDropsParts() ? Vessel.currentStage - 1 : -1;

            // Create a new parachute plan
            _parachutePlan = new ParachutePlan(this);
            _parachutePlan.StartPlanning();

            SetStep(new UntargetedDeorbit(Core));
        }

        public void StopLanding()
        {
            Users.Clear();
            Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            Core.RCS.VelocityUsers.Remove(this);
            SetStep(null);
        }

        protected override void StopAfterStepFailures() => StopLanding();

        public override void Drive(FlightCtrlState s)
        {
            if (!Active)
                return;

            DescentSpeedPolicy = PickDescentSpeedPolicy();
            UpdateHoverslam();

            // a stage the player fires by hand since the engage ends the jettison: the next stage is another one now, and may hold the
            // heat shield or the chutes
            if (_dropStage >= 0 && Vessel.currentStage - 1 != _dropStage)
                _dropStage = -1;

            _predictor.dropStage = _dropStage;
            _predictor.descentSpeedPolicy = DescentSpeedPolicy; // immutable, so the simulation can share it
            _predictor.decelEndAltitudeASL = DecelerationEndAltitude();
            _predictor.parachuteSemiDeployMultiplier = _parachutePlan.Multiplier;
            // a shallow or lifting entry can fly longer than half an orbit, or skip out and come back down
            _predictor.maxOrbits = HasEntryProfile ? 2 : 0.5;
            _predictor.noSkipToFreefall = false;
            _predictor.deployChutes = DeployChutes;
            _predictor.limitChutesStage = LimitChutesStage;

            // Consider lowering the langing gear
            {
                double minalt = Math.Min(VesselState.AltitudeBottom, Math.Min(VesselState.AltitudeASL, VesselState.AltitudeTrue));
                if (DeployGears && !_deployedGears && minalt < 1000)
                    DeployLandingGears();
            }

            base.Drive(s);
        }

        public override void OnFixedUpdate()
        {
            _vesselAverageDrag = VesselAverageDrag();
            base.OnFixedUpdate();
            DeployParachutes();
            JettisonIfDue();
        }

        // The player's Kill H/S, which the final descent turns on
        private bool _transKillHBeforeLanding;

        protected override void OnModuleEnabled()
        {
            Core.Thrust.SetLimitsOverride(this, ThrustLimits);
            Core.Node.SetAutowarpOverride(this, _autowarp ??= () => Autowarp);
            _transKillHBeforeLanding = Core.Thrust.TransKillH;
            Core.Attitude.Users.Add(this);
            Core.Thrust.Users.Add(this);
        }

        protected override void OnModuleDisabled()
        {
            ReleaseHoverslam();
            Core.Attitude.AttitudeDeactivate();
            _predictor.Users.Remove(this);
            _predictor.descentSpeedPolicy = null;
            _predictor.dropStage = -1;
            _predictor.runErrorSimulations = false;
            _predictor.maxOrbits = MechJebModuleLandingPredictions.MAX_ORBITS_FREE;
            _predictor.noSkipToFreefall = true;
            Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            Core.Thrust.ClearLimitsOverride(this);
            Core.Node.ClearAutowarpOverride(this);
            Core.Thrust.TransKillH = _transKillHBeforeLanding;
            Core.Thrust.TransHorizontalTarget = Vector3d.zero;
            Core.RCS.VelocityUsers.Remove(this);
            // a warp the landing started does not run on without it
            if (Core.Warp.MechJebWarping)
                Core.Warp.MinimumWarp();
            SetStep(null);
        }

        private Func<bool> _autowarp;

        // Estimate the delta-V of the correction burn that would be required to put us on
        // course for the target
        public Vector3d ComputeCourseCorrection(bool allowPrograde)
        {
            // actualLandingPosition is the predicted actual landing position
            Vector3d actualLandingPosition = _rotatedLandingSite - MainBody.position;

            // orbitLandingPosition is the point where our current orbit intersects the planet
            double endRadius = MainBody.Radius + DecelerationEndAltitude() - 100;

            // Seems we are already landed ? (an ellipse that never rises above the end radius; ApR is negative on a hyperbola, which
            // always rises again)
            if ((Orbit.eccentricity < 1 && endRadius > Orbit.ApR) || Vessel.LandedOrSplashed)
            {
                StopLanding();
                return Vector3d.zero;
            }

            Vector3d orbitLandingPosition = Orbit.WorldBCIPositionAtUT(
                Orbit.PeR < endRadius ? Orbit.NextTimeOfRadius(VesselState.Time, endRadius) : Orbit.NextPeriapsisTime(VesselState.Time)
            );

            // convertOrbitToActual is a rotation that rotates orbitLandingPosition on actualLandingPosition
            var convertOrbitToActual = Quaternion.FromToRotation(orbitLandingPosition, actualLandingPosition);

            // Consider the effect small changes in the velocity in each of these three directions
            Vector3d[] perturbationDirections = { VesselState.SurfaceVelocity.normalized, VesselState.RadialPlusSurface, VesselState.NormalPlusSurface };

            // Compute the effect burns in these directions would
            // have on the landing position, where we approximate the landing position as the place
            // the perturbed orbit would intersect the planet.
            var deltas = new Vector3d[3];
            for (int i = 0; i < 3; i++)
            {
                //warning: hard experience shows that setting this too low leads to bewildering bugs due to finite precision of Orbit functions
                const double PERTURBATION_DELTA_V = 1;

                Orbit perturbedOrbit =
                    Orbit.PerturbedOrbit(VesselState.Time, PERTURBATION_DELTA_V * perturbationDirections[i]); //compute the perturbed orbit

                double perturbedLandingTime = perturbedOrbit.PeR < endRadius
                    ? perturbedOrbit.NextTimeOfRadius(VesselState.Time, endRadius)
                    : perturbedOrbit.NextPeriapsisTime(VesselState.Time);

                Vector3d perturbedLandingPosition = perturbedOrbit.WorldBCIPositionAtUT(perturbedLandingTime); //find where it hits the planet

                //find the difference between that and the original orbit's intersection point
                Vector3d landingDelta = perturbedLandingPosition - orbitLandingPosition;

                //rotate that difference vector so that we can now think of it as starting at the actual landing position
                landingDelta = convertOrbitToActual * landingDelta;

                //project the difference vector onto the plane tangent to the actual landing position
                landingDelta = Vector3d.Exclude(actualLandingPosition, landingDelta);

                //normalize by the delta-V considered, so that deltas now has units of meters per (meter/second) [i.e., seconds]
                deltas[i] = landingDelta / PERTURBATION_DELTA_V;
            }

            // Now deltas stores the predicted offsets in landing position produced by each of the three perturbations.
            // We now figure out the offset we actually want

            // First we compute the target landing position. We have to convert the latitude and longitude of the target
            // into a position. We can't just get the current position of those coordinates, because the planet will
            // rotate during the descent, so we have to account for that.
            Vector3d desiredLandingPosition =
                MainBody.GetWorldSurfacePosition(Core.Target.targetLatitude, Core.Target.targetLongitude, 0) - MainBody.position;
            desiredLandingPosition = MainBody.RotationOver(_landingUT - VesselState.Time) * desiredLandingPosition;

            Vector3d desiredDelta = desiredLandingPosition - actualLandingPosition;
            desiredDelta = Vector3d.Exclude(actualLandingPosition, desiredDelta);

            // Now desiredDelta gives the desired change in our actual landing position (projected onto a plane
            // tangent to the actual landing position).

            Vector3d downrangeDirection;
            Vector3d downrangeDelta;
            if (allowPrograde)
            {
                // Construct the linear combination of the prograde and radial+ perturbations
                // that produces the largest effect on the landing position. The Math.Sign is to
                // detect and handle the case where radial+ burns actually bring the landing sign closer
                // (e.g. when we are traveling close to straight up)
                downrangeDirection = (deltas[0].magnitude * perturbationDirections[0]
                    + Math.Sign(Vector3d.Dot(deltas[0], deltas[1])) * deltas[1].magnitude * perturbationDirections[1]).normalized;

                downrangeDelta = Vector3d.Dot(downrangeDirection, perturbationDirections[0]) * deltas[0]
                    + Vector3d.Dot(downrangeDirection, perturbationDirections[1]) * deltas[1];
            }
            else
            {
                // If we aren't allowed to burn prograde, downrange component of the landing
                // position has to be controlled by radial+/- burns:
                downrangeDirection = perturbationDirections[1];
                downrangeDelta = deltas[1];
            }

            // Now solve a 2x2 system of linear equations to determine the linear combination
            // of perturbationDirection01 and normal+ that will give the desired offset in the
            // predicted landing position.
            var a = new M2(
                downrangeDelta.sqrMagnitude, Vector3d.Dot(downrangeDelta, deltas[2]),
                Vector3d.Dot(downrangeDelta, deltas[2]), deltas[2].sqrMagnitude
            );

            var b = new V2(Vector3d.Dot(desiredDelta, downrangeDelta), Vector3d.Dot(desiredDelta, deltas[2]));

            V2 coeffs = a.inverse * b;

            Vector3d courseCorrection = coeffs.x * downrangeDirection + coeffs.y * perturbationDirections[2];

            return courseCorrection;
        }

        public void ControlParachutes()
        {
            // Firstly - do we have a parachute plan? If not then we had better get one quick!
            _parachutePlan ??= new ParachutePlan(this);

            // Are there any deployable parachute? If not then there is no point in us being here. Let's switch to cruising to the deceleration burn instead.
            if (!ParachutesDeployable())
            {
                _predictor.runErrorSimulations = false;
                _parachutePlan.ClearData();
                return;
            }

            _predictor.runErrorSimulations = true;

            // Is there an error prediction available? If so add that into the mix
            if (_errorPredictionReady && !double.IsNaN(_errorPrediction.ParachuteMultiplier))
            {
                _parachutePlan.AddResult(_errorPrediction);
            }

            // Has the Landing prediction been updated? If so then we can use the result to refine our parachute plan.
            if (PredictionReady && !double.IsNaN(Prediction.ParachuteMultiplier))
            {
                _parachutePlan.AddResult(Prediction);
            }
        }

        // The next stage could be anything: firing one that separates nothing could open the parachutes above the atmosphere, and one
        // that drops the part MechJeb runs on would leave it flying the dropped stage.
        private bool NextStageDropsParts()
        {
            int stage = Vessel.currentStage - 1;
            if (Core.part.IsDecoupledInStage(stage)) return false;

            bool drops = false, stays = false;
            foreach (Part p in Vessel.parts)
            {
                if (p.IsDecoupledInStage(stage)) drops = true;
                else if (p.isControlSource != Vessel.ControlLevel.NONE) stays = true;
            }

            return drops && stays;
        }

        private void JettisonIfDue()
        {
            // deorbited: the periapsis under the ground, or near the entry periapsis when it is above it (the burns stop a little short)
            double deorbitedPeA = CustomEntryPeriapsis ? Math.Max(EntryPeriapsis.Val, 0) + 5000 : 0;
            if (_dropStage < 0 || Orbit.PeA > deorbitedPeA || VesselState.AltitudeASL > MainBody.RealMaxAtmosphereAltitude() + 4000)
                return;

            // still burning towards the target, or not at normal speed yet
            if (Core.Thrust.TargetThrottle > 0 || !MuUtils.PhysicsRunning())
                return;

            _dropStage           = -1;
            _predictor.dropStage = -1;

            // the parts that stage drops may have gone some other way since the engage
            if (!NextStageDropsParts())
                return;

            KSP.UI.Screens.StageManager.ActivateNextStage();
        }

        private void DeployParachutes()
        {
            if (!(MainBody.atmosphere && DeployChutes)) return;

            for (int i = 0; i < VesselState.Parachutes.Count; i++)
            {
                ModuleParachute p = VesselState.Parachutes[i];
                // what is the ASL at which we should deploy this parachute? It is the actual deployment height above the surface + the ASL of the predicted landing point.
                double landingSiteASL = _landingAltitude;
                double parachuteDeployAboveGroundAtLandingSite = p.deployAltitude * _parachutePlan.Multiplier;

                double aslDeployAltitude = parachuteDeployAboveGroundAtLandingSite + landingSiteASL;

                if (p.part.inverseStage >= LimitChutesStage && p.deploymentState == ModuleParachute.deploymentStates.STOWED &&
                    aslDeployAltitude > VesselState.AltitudeASL && p.deploymentSafeState == ModuleParachute.deploymentSafeStates.SAFE)
                {
                    p.Deploy();
                    //Debug.Log("Deploying parachute " + p.name + " at " + ASLDeployAltitude + ". (" + LandingSiteASL + " + " + ParachuteDeployAboveGroundAtLandingSite +")");
                }
            }
        }

        // This methods works out if there are any parachutes that are capable of being deployed
        public bool ParachutesDeployable()
        {
            if (!MainBody.atmosphere) return false;
            if (!DeployChutes) return false;

            for (int i = 0; i < VesselState.Parachutes.Count; i++)
            {
                ModuleParachute p = VesselState.Parachutes[i];
                // the stage test DeployParachutes, the drag estimate and the simulated chutes make: a chute they leave out is not deployable
                if (p.part.inverseStage >= LimitChutesStage && p.deploymentState == ModuleParachute.deploymentStates.STOWED)
                {
                    return true;
                }
            }

            return false;
        }

        // This methods works out if there are any parachutes that have already been deployed (or semi deployed)
        private bool ParachutesDeployed() => VesselState.ParachuteDeployed;

        private void DeployLandingGears()
        {
            for (int i = 0; i < Vessel.parts.Count; i++)
            {
                Part p = Vessel.parts[i];
                if (p.HasModule<ModuleWheelDeployment>())
                {
                    // p.inverseStage is -1 for some configuration ?!?
                    if (Math.Max(p.inverseStage, 0) >= LimitGearsStage)
                    {
                        foreach (ModuleWheelDeployment wd in p.FindModulesImplementing<ModuleWheelDeployment>())
                        {
                            if (wd.fsm.CurrentState == wd.st_retracted || wd.fsm.CurrentState == wd.st_retracting)
                                wd.EventToggle();
                        }
                    }
                }
            }

            _deployedGears = true;
        }

        private IDescentSpeedPolicy PickDescentSpeedPolicy()
        {
            if (UseAtmosphereToBrake())
            {
                return new PoweredCoastDescentSpeedPolicy(MainBody.Radius + DecelerationEndAltitude(), MainBody.GeeASL * 9.81,
                    VesselState.LimitedMaxThrustAcceleration);
            }

            // with keep descending, the speed FinalDescent descends at, at the height the deceleration burn ends above the landing site
            double endSpeed = UseKeepDescending
                ? FinalDescent.ProfileSpeed(DecelerationEndAltitude() - _landingAltitude,
                    VesselState.LimitedMaxThrustAcceleration - VesselState.LocalGravity, TouchdownSpeed)
                : 0;
            return new SafeDescentSpeedPolicy(MainBody.Radius + DecelerationEndAltitude(), MainBody.GeeASL * 9.81,
                VesselState.LimitedMaxThrustAcceleration, endSpeed);
        }

        private const double MIN_ATMOSPHERE_DECELERATION_END = 50;

        // the predicted start of the deceleration burn: the first point of the predicted trajectory, or now without one
        public double DecelerationStartTime() => Prediction.Trajectory.Count > 0 ? Prediction.Trajectory[0].UT : VesselState.Time;

        // surface retrograde, as a unit vector in world space, where the orbit is at the given time
        public Vector3d SurfaceRetrogradeAtUT(double ut) =>
            (-Orbit.WorldOrbitalVelocityAtUT(ut) + MainBody.getRFrmVel(Orbit.WorldPositionAtUT(ut))).normalized;

        public double DecelerationEndAltitude()
        {
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (_decelerationEndAltitudeTime != Time.fixedTime)
            {
                _decelerationEndAltitudeCached = ComputeDecelerationEndAltitude();
                _decelerationEndAltitudeTime   = Time.fixedTime;
            }

            return _decelerationEndAltitudeCached;
        }

        private double ComputeDecelerationEndAltitude()
        {
            //if the atmosphere is thin, the deceleration burn should end
            //500 meters above the landing site to allow for a controlled final descent
            //MechJebCore.print("DecelerationEndAltitude Vacum " + (200 + LandingAltitude).ToString("F2"));
            if (!UseAtmosphereToBrake()) return 200 + _landingAltitude;

            // if the atmosphere is thick, deceleration (meaning freefall through the atmosphere)
            // should end a safe height above the landing site in order to allow braking from terminal velocity
            // FIXME: Drag Length is quite large now without parachutes, check this better
            double landingSiteDragLength = MainBody.DragLength(_landingAltitude, _vesselAverageDrag + ParachuteAddedDragArea(), VesselState.Mass);

            //MechJebCore.print("DecelerationEndAltitude Atmo " + (2 * landingSiteDragLength + LandingAltitude).ToString("F2"));
            // under open chutes the drag length is a few metres: keep a margin for terrain above the prediction and for the engines' spool-up
            return Math.Max(1.1 * landingSiteDragLength, MIN_ATMOSPHERE_DECELERATION_END) + _landingAltitude;
        }

        //On planets with thick enough atmospheres, we shouldn't do a deceleration burn. Rather,
        //we should let the atmosphere decelerate us and only burn during the final descent to
        //ensure a safe touchdown speed. How do we tell if the atmosphere is thick enough? We check
        //to see if there is an altitude within the atmosphere for which the characteristic distance
        //over which drag slows the ship is smaller than the altitude above the terrain. If so, we can
        //expect to get slowed to near terminal velocity before impacting the ground.
        public bool UseAtmosphereToBrake()
        {
            double landingSiteDragLength = MainBody.DragLength(_landingAltitude, _vesselAverageDrag + ParachuteAddedDragArea(), VesselState.Mass);

            //if (mainBody.RealMaxAtmosphereAltitude() > 0 && (ParachutesDeployable() || ParachutesDeployed()))
            return MainBody.RealMaxAtmosphereAltitude() > 0 &&
                landingSiteDragLength < 0.7 * MainBody.RealMaxAtmosphereAltitude(); // the ratio is totally arbitrary until I get something better
        }

        // Get an average drag for the whole vessel. Far from precise but fast.
        private double VesselAverageDrag()
        {
            float dragCoef = 0;
            for (int i = 0; i < Vessel.parts.Count; i++)
            {
                Part p = Vessel.parts[i];
                if (p.DragCubes.None || p.ShieldedFromAirstream)
                {
                    continue;
                }
                //part.DragCubes.SetDrag( -part.partTransform.InverseTransformDirection( vessel.ReferenceTransform.up ) , 1 );

                float partAreaDrag = 0;
                for (int f = 0; f < 6; f++)
                {
                    partAreaDrag += p.DragCubes.WeightedDrag[f] *
                        p.DragCubes.AreaOccluded[f]; // * PhysicsGlobals.DragCurveValue(0.5, machNumber) but I ll assume it is 1 for now
                }

                dragCoef += partAreaDrag / 6;
            }

            return dragCoef * PhysicsGlobals.DragCubeMultiplier;
        }

        // The drag area the chutes add once fully open, averaged over the six faces as VesselAverageDrag averages a part: the DEPLOYED
        // cube's area times its drag coefficient, less what the chute counts for there now. This is not the exact number, but it's good
        // enough for our use
        private double ParachuteAddedDragArea()
        {
            if (!MainBody.atmosphere || !DeployChutes) return 0;

            double addedDragArea = 0;
            for (int i = 0; i < VesselState.Parachutes.Count; i++)
            {
                ModuleParachute p = VesselState.Parachutes[i];
                if (p.part.inverseStage < LimitChutesStage || p.deploymentState == ModuleParachute.deploymentStates.CUT) continue;

                DragCubeList cubes = p.part.DragCubes;

                float deployedArea = 0;
                for (int c = 0; c < cubes.Cubes.Count; c++)
                {
                    DragCube dragCube = cubes.Cubes[c];
                    if (dragCube.Name != "DEPLOYED")
                        continue;

                    for (int f = 0; f < 6; f++)
                        deployedArea += dragCube.Area[f] * dragCube.Drag[f];
                }

                float currentArea = 0;
                if (!cubes.None && !p.part.ShieldedFromAirstream)
                {
                    for (int f = 0; f < 6; f++)
                        currentArea += cubes.WeightedDrag[f] * cubes.AreaOccluded[f];
                }

                addedDragArea += Math.Max(0, deployedArea - currentArea) / 6;
            }

            return addedDragArea * PhysicsGlobals.DragCubeMultiplier;
        }

        // where the two routes cost the same delta-v: a 150 km orbit of the 3.2x Mun at a TWR of about 2.6
        private const double LOW_ROUTE_STOPPING_RATIO = 1.5;

        private bool UseLowDeorbitStrategy()
        {
            // the low deorbit burn brakes into the landing's own deceleration burn, with no coast where the course corrections aim
            // with the hoverslam's touchdown point
            if (MainBody.atmosphere || UseHoverslamBraking) return false;

            double periapsisSpeed = Orbit.WorldOrbitalVelocityAtUT(Orbit.NextPeriapsisTime(VesselState.Time)).magnitude;
            double stoppingDistance = Math.Pow(periapsisSpeed, 2) / (2 * VesselState.LimitedMaxThrustAcceleration);

            // the low route pays a plane change and a long burn near the ground; it is the cheaper one only when braking from the
            // orbit would take a long way compared with its height (a low thrust)
            return Orbit.PeA < LOW_ROUTE_STOPPING_RATIO * stoppingDistance;
        }

        public double MaxAllowedSpeed() => DescentSpeedPolicy.MaxAllowedSpeed(VesselState.CoM - MainBody.position, VesselState.SurfaceVelocity);

        public double MaxAllowedSpeedAfterDt(double dt) =>
            DescentSpeedPolicy.MaxAllowedSpeed(VesselState.CoM + VesselState.OrbitalVelocity * dt - MainBody.position,
                VesselState.SurfaceVelocity + dt * VesselState.GravityForce);

        [ValueInfoItem("#MechJeb_ParachuteControlInfo", InfoItem.Category.Misc, showInEditor = false)] //ParachuteControlInfo
        public string ParachuteControlInfo()
        {
            // the plan is made when a landing is engaged
            if (_parachutePlan == null || !ParachutesDeployable()) return "N/A";

            string retVal = Localizer.Format("#MechJeb_ChuteMultiplier", _parachutePlan.Multiplier.ToString("F7")); //"'Chute Multiplier: " +
            retVal += Localizer.Format("#MechJeb_MultiplierQuality",
                _parachutePlan.MultiplierQuality.ToString("F1")); //"\nMultiplier Quality: " +  + "%"
            retVal += Localizer.Format("#MechJeb_Usingpredictions", _parachutePlan.MultiplierDataAmount); //"\nUsing " +  + " predictions"

            return retVal;
        }

    }

    //A descent speed policy that gives the max safe speed if our entire velocity were straight down
    internal class SafeDescentSpeedPolicy : IThrustDescentSpeedPolicy
    {
        private readonly double _terrainRadius;
        private readonly double _g;
        private readonly double _thrust;
        private readonly double _endSpeed;

        /// <param name="endSpeed">The speed left at terrainRadius, and kept below it; 0 brakes to a stop there.</param>
        public SafeDescentSpeedPolicy(double terrainRadius, double g, double thrust, double endSpeed = 0)
        {
            _terrainRadius = terrainRadius;
            _g = g;
            _thrust = thrust;
            _endSpeed = endSpeed;
        }

        public double MaxAllowedSpeed(Vector3d pos, Vector3d vel) => MaxAllowedSpeed(pos, vel, _thrust);

        public double MaxAllowedSpeed(Vector3d pos, Vector3d vel, double thrustAccel)
        {
            double altitude = pos.magnitude - _terrainRadius;
            if (_endSpeed <= 0)
                return 0.9 * Math.Sqrt(2 * (thrustAccel - _g) * altitude);
            double endTerm = _endSpeed / 0.9;
            return 0.9 * Math.Sqrt(2 * Math.Max(thrustAccel - _g, 0) * Math.Max(altitude, 0) + endTerm * endTerm);
        }
    }

    internal class PoweredCoastDescentSpeedPolicy : IDescentSpeedPolicy
    {
        private readonly float _terrainRadius;
        private readonly float _g;
        private readonly float _thrust;

        public PoweredCoastDescentSpeedPolicy(double terrainRadius, double g, double thrust)
        {
            _terrainRadius = (float)terrainRadius;
            _g = (float)g;
            _thrust = (float)thrust;
        }

        public double MaxAllowedSpeed(Vector3d pos, Vector3d vel)
        {
            if (_terrainRadius < pos.magnitude)
                return double.MaxValue;

            double vSpeed = Vector3d.Dot(vel, pos.normalized);
            double toF = (vSpeed + Math.Sqrt(vSpeed * vSpeed + 2 * _g * (pos.magnitude - _terrainRadius))) / _g;

            //MechJebCore.print("ToF = " + ToF.ToString("F2"));
            return 0.8 * (_thrust - _g) * toF;
        }
    }

    internal class GravityTurnDescentSpeedPolicy : IDescentSpeedPolicy
    {
        private readonly double _terrainRadius;
        private readonly double _g;
        private readonly double _thrust;

        public GravityTurnDescentSpeedPolicy(double terrainRadius, double g, double thrust)
        {
            _terrainRadius = terrainRadius;
            _g = g;
            _thrust = thrust;
        }

        public double MaxAllowedSpeed(Vector3d pos, Vector3d vel)
        {
            //do a binary search for the max speed that avoids death
            double maxFallDistance = pos.magnitude - _terrainRadius;

            double lowerBound = 0;
            double upperBound = 1.1 * vel.magnitude;

            while (upperBound - lowerBound > 0.1)
            {
                double test = (upperBound + lowerBound) / 2;
                if (GravityTurnFallDistance(pos, test * vel.normalized) < maxFallDistance) lowerBound = test;
                else upperBound = test;
            }

            return 0.95 * ((upperBound + lowerBound) / 2);
        }

        private double GravityTurnFallDistance(Vector3d x, Vector3d v)
        {
            double startRadius = x.magnitude;

            const int STEPS = 10;
            for (int i = 0; i < STEPS; i++)
            {
                Vector3d gVec = -_g * x.normalized;
                Vector3d thrustVec = -_thrust * v.normalized;
                double dt = 1.0 / (STEPS - i) * (v.magnitude / _thrust);
                Vector3d newV = v + dt * (thrustVec + gVec);
                x += dt * (v + newV) / 2;
                v = newV;
            }

            double endRadius = x.magnitude;

            endRadius -= v.sqrMagnitude / (2 * (_thrust - _g));

            return startRadius - endRadius;
        }
    }

    // Class to hold all the information about the planned deployment of parachutes.
    internal class ParachutePlan
    {
        // We use a linear regression to calculate the best place to deploy based on previous predictions
        private LinearRegression _regression;

        //  store the last result so that we can check if any new result is actually a new one, or the same one again.
        private ReentrySimulation.Result _lastResult;

        //  store the last error result so that we can check if any new error result is actually a new one, or the same one again.
        private ReentrySimulation.Result _lastErrorResult;

        private readonly CelestialBody _body;
        private readonly MechJebModuleLandingAutopilot _autoPilot;
        private bool _parachutePresent;
        private double _maxSemiDeployHeight;
        private double _minSemiDeployHeight;
        private double _maxMultiplier;

        // This is the correlation coefficient of the dataset, and is used to tell if the data set is providing helpful information or not.
        // It is exposed outside the class as a "quality percentage" where -1 -> 100% and 0 or more -> 0%
        private double _correlation;

        private const int DATA_SET_SIZE = 40;

        // kPa in one atm, the conversion ModuleParachute uses
        private const double KPA_PER_ATM = 101.325;

        public double Multiplier { get; private set; }

        public int MultiplierDataAmount => _regression.DataSetSize;

        public double MultiplierQuality
        {
            get
            {
                double corr = _correlation;
                if (double.IsNaN(corr)) return 0;
                return Math.Max(0, corr * -100);
            }
        }

        // Incorporates a new simulation result into the simulation data set and calculate a new semi deployment multiplier.
        // If the data set has a poor correlation, then it might just leave the mutiplier.
        // If the correlation becomes positive then it will clear the dataset and start again.
        public void AddResult(ReentrySimulation.Result newResult)
        {
            // if this result is the same as the old result, then it is not new!
            if (newResult.MultiplierHasError)
            {
                if (_lastErrorResult != null)
                {
                    if (newResult.ID == _lastErrorResult.ID) { return; }
                }

                _lastErrorResult = newResult;
            }
            else
            {
                if (_lastResult != null)
                {
                    if (newResult.ID == _lastResult.ID) { return; }
                }

                _lastResult = newResult;
            }

            // What was the overshoot for this new result?
            double overshoot = newResult.GetOvershoot(_autoPilot.Core.Target.targetLatitude, _autoPilot.Core.Target.targetLongitude);

            //Debug.Log("overshoot: " + overshoot.ToString("F2") + " multiplier: " + newResult.parachuteMultiplier.ToString("F4") + " hasError:" + newResult.multiplierHasError);

            // Add the new result to the linear regression
            _regression.Add(overshoot, newResult.ParachuteMultiplier);

            // What is the correlation coefficent of the data. If it is weak a correlation then we will dismiss the dataset and use it to change the current multiplier
            _correlation = _regression.CorrelationCoefficient;
            if (_correlation > -0.2) // TODO this is the best value to test for non-correlation?
            {
                // If the correlation is less that 0 then we will give up controlling the parachutes and throw away the dataset. Also check that we have got several bits of data, just in case we get two datapoints that are badly correlated.
                if (_correlation > 0 && _regression.DataSetSize > 5)
                {
                    ClearData();
                    // Debug.Log("Giving up control of the parachutes as the data does not correlate: " + correlation);
                }
                // Debug.Log("Ignoring the simulation dataset because the correlation is not significant enough: " + correlation);
            }
            else
            {
                // How much data is there? If just one datapoint then we need to slightly vary the multiplier to avoid doing exactly the same multiplier again and getting a divide by zero!. If there is just two then we will not update the multiplier as we can't conclude much from two points of data!
                int dataSetSize = _regression.DataSetSize;
                switch (dataSetSize)
                {
                    case 1:
                        Multiplier *= 0.99999;
                        break;
                    case 2:
                        // Doing nothing
                        break;
                    default:
                        // Use the linear regression to give us a new prediction for when to open the parachutes
                        try
                        {
                            Multiplier = _regression.YIntercept;
                        }
                        catch (Exception)
                        {
                            // If there is not enough data then we expect an exception. However we need to vary the multiplier everso slightly so that we get different data in order to start generating data. This should never happen as we have already checked the size of the dataset.
                            Multiplier *= 0.99999;
                        }

                        break;
                }

                // Impose sensible limits on the multiplier
                if (Multiplier < 1 || double.IsNaN(Multiplier)) { Multiplier = 1; }

                if (Multiplier > _maxMultiplier) { Multiplier = _maxMultiplier; }
            }
        }

        public ParachutePlan(MechJebModuleLandingAutopilot autopliot)
        {
            // Create the linear regression for storing previous prediction results
            _regression = new LinearRegression(DATA_SET_SIZE); // Store the previous however many predictions

            // Take a reference to the landing autopilot module that we are working for.
            _autoPilot = autopliot;

            // Take a note of which body this parachute plan is for. If we go to a different body, we will need a new plan!
            _body = autopliot.Vessel.orbit.referenceBody;
        }

        // Throw away any old data, and create a new empty dataset
        public void ClearData() =>
            // Create the linear regression for storing previous prediction results
            _regression = new LinearRegression(DATA_SET_SIZE); // Stored the previous 20 predictions

        public void StartPlanning()
        {
            // what is the highest point at which we could semi deploy? - look at all the parachutes in the craft, and consider the lowest semi deployment pressure.
            float minSemiDeployPressure = 0;
            float maxFullDeployHeight = 0;
            _parachutePresent = false; // First assume that there are no parachutes.

            // TODO should we check if each of these parachutes is withing the staging limit?
            for (int i = 0; i < _autoPilot.VesselState.Parachutes.Count; i++)
            {
                ModuleParachute p = _autoPilot.VesselState.Parachutes[i];
                if (p.minAirPressureToOpen > minSemiDeployPressure)
                    // Although this is called "minSemiDeployPressure" we want to find the largest value for each of our parachutes. This can be used to calculate the corresponding height, and hence a height at which we can be guarenteed that all our parachutes will deploy if asked to.
                {
                    minSemiDeployPressure = p.minAirPressureToOpen;
                }

                if (p.deployAltitude > maxFullDeployHeight)
                {
                    maxFullDeployHeight = p.deployAltitude;
                }

                _parachutePresent = true;
            }

            // If parachutes are present on the craft then work out the max / min semideployment heights and the starting value.
            if (_parachutePresent)
            {
                // TODO is there benefit in running an initial simulation to calculate the height at which the ratio between vertical and horizontal velocity would be the best for being able to deply the chutes to control the landing site?

                // At what ASL height does the reference body have this pressure? minAirPressureToOpen is in atm, as ModuleParachute compares it.
                _maxSemiDeployHeight = _body.AltitudeForPressure(minSemiDeployPressure * KPA_PER_ATM);

                // We have to have semi deployed by the time we fully deploy.
                _minSemiDeployHeight = maxFullDeployHeight;

                // A thin atmosphere reaches the opening pressure below the deploy altitude, where the chutes open on altitude anyway:
                // the multiplier stays at least 1, as AddResult keeps it.
                _maxMultiplier = Math.Max(1, _maxSemiDeployHeight / _minSemiDeployHeight);

                // Set the inital multiplier to be the mid point.
                Multiplier = Math.Max(1, _maxMultiplier / 2);
            }
        }
    }

    // A class to hold a set of x,y data and perform linear regression analysis on it
    internal class LinearRegression
    {
        private readonly double[] _x;
        private readonly double[] _y;
        private readonly int _maxDataPoints;
        private int _currentDataPoint;
        private double _sumX;
        private double _sumY;
        private double _sumXx;
        private double _sumXY;
        private double _sumYy;

        public LinearRegression(int maxDataPoints)
        {
            _maxDataPoints = maxDataPoints;
            DataSetSize = 0;
            _currentDataPoint = -1;

            _x = new double[maxDataPoints];
            _y = new double[maxDataPoints];
        }

        // Add a new data point. It might be that this will replace an old data point, or it might be that this is the first or second datapoints
        public void Add(double x, double y)
        {
            _currentDataPoint++;
            DataSetSize++;

            // wrap back to the beginning if we have got the end of the array
            if (_currentDataPoint >= _maxDataPoints)
            {
                _currentDataPoint = 0;
            }

            // If we have maxed out the number of data points then we need to remove the old values from the running totals
            if (DataSetSize > _maxDataPoints)
            {
                DataSetSize = _maxDataPoints;
            }

            _x[_currentDataPoint] = x;
            _y[_currentDataPoint] = y;

            // Calculate the new totals
            _sumX = 0;
            _sumY = 0;
            _sumXx = 0;
            _sumXY = 0;
            _sumYy = 0;

            for (int i = 0; i < DataSetSize; i++)
            {
                double thisx = _x[i];
                double thisy = _y[i];

                _sumX += thisx;
                _sumXx += thisx * thisx;
                _sumY += thisy;
                _sumYy += thisy * thisy;
                _sumXY += thisx * thisy;
            }
        }

        private double _slope
        {
            get
            {
                // Require at least half the datapoints in the dataset
                if (DataSetSize < 2)
                {
                    throw new Exception("Not enough data to calculate trend line");
                }

                double result = (_sumXY - _sumX * _sumY / DataSetSize) / (_sumXx - _sumX * _sumX / DataSetSize);

                return result;
            }
        }

        public double YIntercept
        {
            get
            {
                double result = _sumY / DataSetSize - _slope * (_sumX / DataSetSize);

                return result;
            }
        }

        public int DataSetSize { get; private set; }

        // Calculation the Pearson product-moment correlation coefficient
        public double CorrelationCoefficient
        {
            get
            {
                double stdX = Math.Sqrt(_sumXx / DataSetSize - _sumX * _sumX / DataSetSize / DataSetSize);
                double stdY = Math.Sqrt(_sumYy / DataSetSize - _sumY * _sumY / DataSetSize / DataSetSize);
                double covariance = _sumXY / DataSetSize - _sumX * _sumY / DataSetSize / DataSetSize;

                return covariance / stdX / stdY;
            }
        }
    }
}
