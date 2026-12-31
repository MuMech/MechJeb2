extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using KSP.Localization;
using MechJebLib.Aerodynamics;
using MechJebLib.Maneuvers;
using MechJebLib.Primitives;
using MechJebLibBindings;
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

        /// <summary>The landing opens the parachutes of the stages down to this one; -1 when it opens none.</summary>
        internal int ChutesStage => DeployChutes ? LimitChutesStage.Val : -1;

        /// <summary>
        ///     Opens the airbrakes once the air is cool enough for them, and counts them in the prediction. Not a default for new craft: one
        ///     with airbrakes at the wrong end would tip over.
        /// </summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public bool DeployAirbrakes;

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

        /// <summary>The one the player chose.</summary>
        internal EntryAttitude EntryAttitude => new EntryAttitude(EntryPrograde, EntryAoADegrees);

        /// <summary>Heat shield first at no angle of attack: the attitude the landing has always held, and the simulation assumed.</summary>
        public bool EntryAttitudeIsDefault => EntryAttitude == default;

        /// <summary>
        ///     Through the air, the landing corrects its range with the angle of attack, around the one of the entry attitude.
        /// </summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public bool SteerInAir;

        /// <summary>The way through the air, on the settings above.</summary>
        internal readonly EntryControl Entry;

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

        internal void SetEntryAoA(double degrees)
        {
            EntryAoA.Val = degrees;
            Dirty = true;
        }

        /// <summary>The orbit of the entry: the current one once it is deorbited, or the one a deorbit burn made now would give.</summary>
        internal Orbit EntryOrbit()
        {
            Vector3d burn = EntryBurn();
            return burn == Vector3d.zero ? Orbit : Orbit.PerturbedOrbit(VesselState.Time, burn);
        }

        // the deorbit burn made now, or zero when none is left to make: a periapsis in the atmosphere isn't enough, it may only brake there
        private Vector3d EntryBurn()
        {
            bool deorbitDone = IsDeorbited || Phase > LandingPhase.Deorbit || VesselState.AltitudeASL < MainBody.RealMaxAtmosphereAltitude();
            return deorbitDone
                ? Vector3d.zero
                : OrbitalManeuverCalculator.DeltaVToChangePeriapsis(Orbit, VesselState.Time, EntryPeriapsisRadius());
        }

        // the periapsis is under the ground, or near the entry periapsis when that is above it: the burns stop a little short
        private bool IsDeorbited => Orbit.PeA <= (CustomEntryPeriapsis ? Math.Max(EntryPeriapsis.Val, 0) + 5000 : 0);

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

            Vector3d v = VesselState.OrbitalVelocity + EntryBurn();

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
        ///     <see cref="MuMech.EntryAttitude.Axes" />. The roll is held either way: a drag cube is a box, so even a round pod's lift depends
        ///     on it, and the reentry simulation assumes this one.
        /// </summary>
        public void EntryAttitudeTo(Vector3d airVelocity, Vector3d up)
        {
            Entry.AskedAttitude.Axes(airVelocity, up, out Vector3d nose, out Vector3d top);
            Core.Attitude.AttitudeTo(QuaternionD.LookRotation(nose, top), AttitudeReference.INERTIAL, this);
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

        /// <summary>The stage dropped before the entry, or the one an engaged landing would drop; -1 for none.</summary>
        internal int EntryDropStage => Enabled ? _dropStage : StageToDrop();

        private int StageToDrop() => JettisonBeforeEntry && MainBody.atmosphere && NextStageDropsParts() ? Vessel.currentStage - 1 : -1;

        // the jettison has to happen at normal speed
        public bool NearJettison => _dropStage >= 0 &&VesselState.AltitudeASL < MainBody.RealMaxAtmosphereAltitude() + 30000;

        // This is used to adjust the height at which the parachutes semi deploy as a means of
        // targeting the landing in an atmosphere where it is not possible to control atitude
        // to perform course correction burns.
        private ParachutePlan _parachutePlan;

        //Landing prediction data:
        private MechJebModuleLandingPredictions _predictor;
        public ReentrySimulation.Result Prediction => _predictor.Result;

        /// <summary>The landing's predictor, for a simulation of its own: the deorbit burn's glide, the steering's angles.</summary>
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
            Entry = new EntryControl(core);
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

            StartLanding(controller, true);
            Vessel.RemoveAllManeuverNodes(); // For the benefit of the landing predictions module

            if (Orbit.PeA < 0)
                SetStep(new CourseCorrection(Core));
            else if (UseLowDeorbitStrategy())
                SetStep(new PlaneChange(Core));
            else
                SetStep(new DeorbitBurn(Core));
        }

        public void LandUntargeted(object controller)
        {
            StartLanding(controller, false);
            SetStep(new UntargetedDeorbit(Core));
        }

        // What every landing starts with; the caller sets the first step
        private void StartLanding(object controller, bool landAtTarget)
        {
            // engaged anew, it may warp again even after the player stopped another autopilot's warp
            Core.Warp.ClearStop();
            LandAtTarget = landAtTarget;
            Users.Add(controller);

            // the predicted landing site gives the ground altitude the chutes are armed above
            _predictor.Users.Add(this);

            _deployedGears = false;
            _openedAirbrakes.Clear();
            _airbrakesVessel = null;
            _lastAirspeed    = 0;
            _dropStage = StageToDrop();

            // Create a new parachute plan
            _parachutePlan = new ParachutePlan(this);

            Entry.Reset();
        }

        public void StopLanding()
        {
            Users.Clear();
            Core.Thrust.ThrustOff();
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
            bool mayFlyLong = HasEntryProfile || Entry.Steers;
            _predictor.maxOrbits = mayFlyLong ? 2 : 0.5;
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
            Entry.Update();
            base.OnFixedUpdate();
            DeployParachutes();
            OpenAirbrakes();
            JettisonIfDue();
        }

        // The player's Kill H/S, which the final descent turns on
        private bool _transKillHBeforeLanding;

        protected override void OnModuleEnabled()
        {
            // the first Drive comes before the first OnFixedUpdate, and already chooses between the air and the engine to brake
            _vesselAverageDrag = VesselAverageDrag();
            Core.Thrust.SetLimitsOverride(this, ThrustLimits);
            Core.Node.SetAutowarpOverride(this, _autowarp ??= () => Autowarp);
            _transKillHBeforeLanding = Core.Thrust.TransKillH;
            Core.Attitude.Users.Add(this);
            Core.Thrust.Users.Add(this);
        }

        protected override void OnModuleDisabled()
        {
            Entry.Reset();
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

        /// <summary>The target's current position at sea level, from the body's centre.</summary>
        internal Vector3d TargetAtSeaLevel =>
            MainBody.GetWorldSurfacePosition(Core.Target.targetLatitude, Core.Target.targetLongitude, 0) - MainBody.position;

        /// <summary>
        ///     The throttle that gives <paramref name="accel" />, between the accelerations at no and at full throttle; 0 when the thrust
        ///     adds nothing.
        /// </summary>
        internal static float ThrottleForAcceleration(double accel, double minAccel, double maxAccel) =>
            maxAccel - minAccel > 0 ? Mathf.Clamp((float)((accel - minAccel) / (maxAccel - minAccel)), 0.0f, 1.0f) : 0;

        // The radius where the orbit, without air, moves with a burn as the landing does. On a steep entry that is the end radius. A
        // shallow one brakes high in the air, and its orbit may never come down to the end radius: a burn forward hardly moves the
        // periapsis, while the landing goes tens of km further.
        private double VacuumLandingRadius(double endRadius)
        {
            double atmosphereRadius = MainBody.Radius + MainBody.RealMaxAtmosphereAltitude();
            double brakingRadius = 0.5 * (Orbit.PeR + atmosphereRadius);
            bool stillAbove = brakingRadius < VesselState.Radius;
            return stillAbove ? Math.Max(endRadius, brakingRadius) : endRadius;
        }

        // whether the correction ComputeCourseCorrection gave last is for a landing after a long glide
        private bool _correctsLongGlide;

        /// <summary>
        ///     Whether a burn can make use of a correction from <see cref="ComputeCourseCorrection" />. After a long glide a small one is worth
        ///     no burn: even the shortest would move the landing past the target, and the next one back. A burn ends once a prediction shows
        ///     what it did.
        /// </summary>
        internal bool IsWorthABurn(Vector3d correction) =>
            !_correctsLongGlide || LongGlide.IsWorthABurn(correction.magnitude, Core.Thrust.LeastBurnAcceleration, _predictor.TimeToShowAChange);

        // Estimate the delta-V of the correction burn that would be required to put us on
        // course for the target
        public Vector3d ComputeCourseCorrection(bool allowPrograde)
        {
            // actualLandingPosition is the predicted actual landing position
            Vector3d actualLandingPosition = _rotatedLandingSite - MainBody.position;

            double endRadius = MainBody.Radius + DecelerationEndAltitude() - 100;

            _correctsLongGlide = false;

            if (Vessel.LandedOrSplashed)
            {
                StopLanding();
                return Vector3d.zero;
            }

            // An ellipse that never rises above the end radius has no landing point to correct: the vessel is below the end of the
            // braking, where the coast hands over to the descent. The end can also rise above the vessel all at once, when the
            // predicted landing point jumps onto high ground. ApR is negative on a hyperbola, which always rises again.
            if (Orbit.eccentricity < 1 && endRadius > Orbit.ApR)
                return Vector3d.zero;

            // orbitLandingPosition is the point where our current orbit intersects the planet, or passes through its air on a shallow entry
            double landingRadius = VacuumLandingRadius(endRadius);
            double orbitLandingTime = Orbit.NextTimeOfRadiusOrPeriapsis(VesselState.Time, landingRadius);
            Vector3d orbitLandingPosition = Orbit.WorldBCIPositionAtUT(orbitLandingTime);

            // convertOrbitToActual is a rotation that rotates orbitLandingPosition on actualLandingPosition
            var convertOrbitToActual = Quaternion.FromToRotation(orbitLandingPosition, actualLandingPosition);

            // A long glide can end more than half an orbit ahead, where a push to the side moves the landing the other way than it moves
            // orbitLandingPosition. The air turns with the body during the glide, and the landing with it: LongGlide needs the place
            // without that rotation.
            double glideTime = _landingUT - orbitLandingTime;
            Vector3d landingBeforeGlideTurn = MainBody.RotationOver(-glideTime) * actualLandingPosition;
            double vacuumFlight = LongGlide.AngleAhead(VesselState.OrbitalPosition.ToV3(), VesselState.OrbitalVelocity.ToV3(),
                orbitLandingPosition.ToV3());
            double landingAhead = LongGlide.AngleAhead(VesselState.OrbitalPosition.ToV3(), VesselState.OrbitalVelocity.ToV3(),
                landingBeforeGlideTurn.ToV3());
            double flightLength = LongGlide.FlightLength(vacuumFlight, landingAhead);
            _correctsLongGlide = LongGlide.IsLong(vacuumFlight, flightLength);
            bool landsPastHalfOrbit = LongGlide.LandsPastHalfOrbit(vacuumFlight, flightLength);
            bool leavesSidewaysMiss = LongGlide.HasNoSidewaysEffect(vacuumFlight, flightLength);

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

                double perturbedLandingTime = perturbedOrbit.NextTimeOfRadiusOrPeriapsis(VesselState.Time, landingRadius);

                Vector3d perturbedLandingPosition = perturbedOrbit.WorldBCIPositionAtUT(perturbedLandingTime); //find where it hits the planet

                //find the difference between that and the original orbit's intersection point
                Vector3d landingDelta = perturbedLandingPosition - orbitLandingPosition;

                //rotate that difference vector so that we can now think of it as starting at the actual landing position
                if (landsPastHalfOrbit)
                {
                    Vector3d push = PERTURBATION_DELTA_V * perturbationDirections[i];
                    V3 shiftBeforeGlideTurn = LongGlide.LandingShift(VesselState.OrbitalPosition.ToV3(), VesselState.OrbitalVelocity.ToV3(),
                        push.ToV3(), orbitLandingPosition.ToV3(), landingDelta.ToV3(), landingBeforeGlideTurn.ToV3());
                    landingDelta = MainBody.RotationOver(glideTime) * shiftBeforeGlideTurn.ToVector3d();
                }
                else
                {
                    landingDelta = convertOrbitToActual * landingDelta;
                }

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
            Vector3d desiredLandingPosition = MainBody.RotationOver(_landingUT - VesselState.Time) * TargetAtSeaLevel;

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

            // The part of the miss along the track, alone: the effect of a push to the side is about zero, and the system below has no
            // solution. The sideways miss is corrected once the vessel has flown on.
            if (leavesSidewaysMiss)
            {
                double downrangeSpeed = Vector3d.Dot(desiredDelta, downrangeDelta) / downrangeDelta.sqrMagnitude;
                return downrangeSpeed * downrangeDirection;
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
            if (_dropStage < 0 || !IsDeorbited || VesselState.AltitudeASL > MainBody.RealMaxAtmosphereAltitude() + 4000)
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

        // Opens each stowed chute below its planned altitude, once it is safe: the rule the simulated chutes follow
        // (SimulatedParachute.NextState, CanopyPack.Step). Over ground higher than the landing site a chute can open earlier than they do.
        private void DeployParachutes()
        {
            if (!(MainBody.atmosphere && DeployChutes)) return;

            for (int i = 0; i < VesselState.Parachutes.Count; i++)
            {
                IParachute p = VesselState.Parachutes[i];
                if (p.Part.inverseStage < LimitChutesStage || !p.IsStowed)
                    continue;

                double fullDeployAltitude = p.FullDeployAltitude;
                if (fullDeployAltitude <= 0)
                    continue;

                // what is the ASL at which we should deploy this parachute? It is the actual deployment height above the surface + the ASL of the predicted landing point.
                double landingSiteASL = _landingAltitude;
                double parachuteDeployAboveGroundAtLandingSite = fullDeployAltitude * _parachutePlan.Multiplier;

                double aslDeployAltitude = parachuteDeployAboveGroundAtLandingSite + landingSiteASL;

                // the ground here can be higher than at the landing site
                double lowestDeployAltitude = fullDeployAltitude * ParachutePlan.MIN_MULTIPLIER;

                double fallDuringDelay = p.OpeningDelay * Math.Max(0, -VesselState.SpeedVertical);

                bool isDue = VesselState.AltitudeASL < aslDeployAltitude + fallDuringDelay ||
                    VesselState.AltitudeTrue < lowestDeployAltitude + fallDuringDelay;
                if (isDue && p.IsSafeToOpen)
                    p.Open();
            }
        }

        // the vessel's airbrakes, listed again when its parts change
        private readonly List<ModuleAeroSurface> _airbrakes = new List<ModuleAeroSurface>();
        private          Vessel                  _airbrakesVessel;
        private          int                     _airbrakesPartCount;

        private List<ModuleAeroSurface> Airbrakes()
        {
            int partCount = Vessel == null ? 0 : Vessel.parts.Count;
            if (_airbrakesVessel == Vessel && _airbrakesPartCount == partCount)
                return _airbrakes;

            _airbrakesVessel    = Vessel;
            _airbrakesPartCount = partCount;
            _airbrakes.Clear();
            for (int i = 0; i < partCount; i++)
            {
                PartModuleList modules = Vessel.parts[i].Modules;
                for (int j = 0; j < modules.Count; j++)
                {
                    if (modules[j] is ModuleAeroSurface airbrake)
                        _airbrakes.Add(airbrake);
                }
            }

            return _airbrakes;
        }

        internal bool HasAirbrakes => Airbrakes().Count > 0;

        // The landing opens each once, or finds it open when it would: one the player shuts afterwards stays shut.
        private readonly HashSet<ModuleAeroSurface> _openedAirbrakes = new HashSet<ModuleAeroSurface>();

        private readonly List<ModuleAeroSurface> _airbrakesToOpen = new List<ModuleAeroSurface>();

        /// <summary>The airbrakes this landing opens later, or the next one when none is engaged. The list is used again by the next call.</summary>
        internal List<ModuleAeroSurface> AirbrakesToOpen()
        {
            _airbrakesToOpen.Clear();
            if (!DeployAirbrakes)
                return _airbrakesToOpen;

            foreach (ModuleAeroSurface airbrake in Airbrakes())
            {
                bool openedBefore = Enabled && _openedAirbrakes.Contains(airbrake);
                if (!airbrake.deploy && !openedBefore && !airbrake.part.ShieldedFromAirstream)
                    _airbrakesToOpen.Add(airbrake);
            }

            return _airbrakesToOpen;
        }

        private double _lastAirspeed;

        // The simulated airbrakes follow this rule (ReentrySimulation.BS34Step), but for the temperature of the skin, which isn't simulated:
        // with a skin that is still hot the prediction opens them earlier than the landing does. Not with the Brakes action group, which
        // would lock the wheels.
        private void OpenAirbrakes()
        {
            double airspeed = VesselState.SpeedSurface;
            bool slower = airspeed < _lastAirspeed;
            _lastAirspeed = airspeed;

            bool inTheAir = MainBody.atmosphere && VesselState.AltitudeASL < MainBody.atmosphereDepth;
            bool slowingDown = inTheAir && VesselState.SpeedVertical < 0 && slower;
            bool stageLeftToDrop = _dropStage >= 0;
            if (!DeployAirbrakes || !slowingDown || stageLeftToDrop)
                return;

            foreach (ModuleAeroSurface airbrake in Airbrakes())
            {
                if (_openedAirbrakes.Contains(airbrake) || airbrake.part.ShieldedFromAirstream)
                    continue;

                // its skin can still be hotter than the air
                if (!AirbrakeOpening.CanOpen(airbrake.uncasedTemp, Vessel.externalTemperature, airbrake.part.skinTemperature))
                    continue;

                airbrake.deploy = true;
                _openedAirbrakes.Add(airbrake);
            }
        }

        // This methods works out if there are any parachutes that are capable of being deployed
        public bool ParachutesDeployable()
        {
            if (!MainBody.atmosphere) return false;
            if (!DeployChutes) return false;

            for (int i = 0; i < VesselState.Parachutes.Count; i++)
            {
                IParachute p = VesselState.Parachutes[i];
                // the stage test DeployParachutes, the drag estimate and the simulated chutes make: a chute they leave out is not deployable
                if (p.Part.inverseStage >= LimitChutesStage && p.IsStowed && p.FullDeployAltitude > 0)
                {
                    return true;
                }
            }

            return false;
        }

        private void DeployLandingGears()
        {
            for (int i = 0; i < Vessel.parts.Count; i++)
            {
                Part p = Vessel.parts[i];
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

            _deployedGears = true;
        }

        private IDescentSpeedPolicy PickDescentSpeedPolicy()
        {
            if (UseAtmosphereToBrake())
            {
                return new PoweredCoastDescentSpeedPolicy(MainBody.Radius + DecelerationEndAltitude());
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
            if (!UseAtmosphereToBrake()) return 200 + _landingAltitude;

            // if the atmosphere is thick, deceleration (meaning freefall through the atmosphere)
            // should end a safe height above the landing site in order to allow braking from terminal velocity
            // FIXME: Drag Length is quite large now without parachutes, check this better
            // under open chutes the drag length is a few metres: keep a margin for terrain above the prediction and for the engines' spool-up
            return Math.Max(1.1 * LandingSiteDragLength(), MIN_ATMOSPHERE_DECELERATION_END) + _landingAltitude;
        }

        private double LandingSiteDragLength() =>
            MainBody.DragLength(_landingAltitude, _vesselAverageDrag + ParachuteAddedDragArea(), VesselState.Mass);

        //On planets with thick enough atmospheres, we shouldn't do a deceleration burn. Rather,
        //we should let the atmosphere decelerate us and only burn during the final descent to
        //ensure a safe touchdown speed. How do we tell if the atmosphere is thick enough? We check
        //to see if there is an altitude within the atmosphere for which the characteristic distance
        //over which drag slows the ship is smaller than the altitude above the terrain. If so, we can
        //expect to get slowed to near terminal velocity before impacting the ground.
        public bool UseAtmosphereToBrake()
        {
            double landingSiteDragLength = LandingSiteDragLength();

            return MainBody.RealMaxAtmosphereAltitude() > 0 &&
                landingSiteDragLength < 0.7 * MainBody.RealMaxAtmosphereAltitude(); // the ratio is totally arbitrary until I get something better
        }

        // Get an average drag for the whole vessel, over its six sides. Far from precise but fast. It is from stock's drag cubes with FAR too:
        // FAR's own drag is for one attitude, and a plane that flies straight has so little that the air would seem unable to brake it.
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

                float partAreaDrag = 0;
                for (int f = 0; f < 6; f++)
                {
                    partAreaDrag += p.DragCubes.WeightedDrag[f] *
                        p.DragCubes.AreaOccluded[f]; // * PhysicsGlobals.DragCurveValue(0.5, machNumber) but I ll assume it is 1 for now
                }

                dragCoef += partAreaDrag / 6;
            }

            return dragCoef * FARMod.DragCubeMultiplier;
        }

        // reading a mod's parachutes makes garbage, and a landing asks several times per physics tick
        private double _parachuteAddedDragAreaCached;
        private float  _parachuteAddedDragAreaTime = -1;

        private double ParachuteAddedDragArea()
        {
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (_parachuteAddedDragAreaTime != Time.fixedTime)
            {
                _parachuteAddedDragAreaCached = ComputeParachuteAddedDragArea();
                _parachuteAddedDragAreaTime   = Time.fixedTime;
            }

            return _parachuteAddedDragAreaCached;
        }

        // The drag area the chutes add to VesselAverageDrag once fully open: those the autopilot opens, and those the player already did
        private double ComputeParachuteAddedDragArea()
        {
            if (!MainBody.atmosphere) return 0;

            double addedDragArea = 0;
            for (int i = 0; i < VesselState.Parachutes.Count; i++)
            {
                IParachute p = VesselState.Parachutes[i];
                bool autopilotOpensIt = DeployChutes && p.Part.inverseStage >= LimitChutesStage;
                if (autopilotOpensIt || !p.IsStowed)
                    addedDragArea += p.AddedDragArea();
            }

            return addedDragArea;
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

    /// <summary>The air does the braking: the vessel coasts down to the deceleration end, where the final descent takes over at any speed.</summary>
    internal class PoweredCoastDescentSpeedPolicy : IDescentSpeedPolicy
    {
        private readonly double _decelerationEndRadius;

        public PoweredCoastDescentSpeedPolicy(double decelerationEndRadius) => _decelerationEndRadius = decelerationEndRadius;

        public double MaxAllowedSpeed(Vector3d pos, Vector3d vel) => pos.magnitude > _decelerationEndRadius ? double.MaxValue : 0;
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
        private readonly LinearRegression _regression = new LinearRegression(DATA_SET_SIZE);

        //  store the last result so that we can check if any new result is actually a new one, or the same one again.
        private ReentrySimulation.Result _lastResult;

        //  store the last error result so that we can check if any new error result is actually a new one, or the same one again.
        private ReentrySimulation.Result _lastErrorResult;

        private readonly MechJebModuleLandingAutopilot _autoPilot;
        private readonly double _maxMultiplier;

        // The lowest opening, so that no correction leaves a chute too little height: a large RealChute takes about 8 s to open, and one
        // opened right at its full deploy altitude would be open only just above the ground.
        public const double MIN_MULTIPLIER = 1.5;

        private const int DATA_SET_SIZE = 40;

        public double Multiplier { get; private set; }

        public int MultiplierDataAmount => _regression.DataSetSize;

        // The correlation coefficient of the data set tells whether it provides helpful information.
        // It is exposed outside the class as a "quality percentage" where -1 -> 100% and 0 or more -> 0%
        public double MultiplierQuality
        {
            get
            {
                _regression.Fit(out _, out double correlation);
                if (double.IsNaN(correlation)) return 0;
                return Math.Max(0, correlation * -100);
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

            // Add the new result to the linear regression
            _regression.Add(overshoot, newResult.ParachuteMultiplier);

            // What is the correlation coefficent of the data. If it is weak a correlation then we will dismiss the dataset and use it to change the current multiplier
            _regression.Fit(out double yIntercept, out double correlation);
            if (correlation > -0.2) // TODO this is the best value to test for non-correlation?
            {
                // If the correlation is less that 0 then we will give up controlling the parachutes and throw away the dataset. Also check that we have got several bits of data, just in case we get two datapoints that are badly correlated.
                if (correlation > 0 && _regression.DataSetSize > 5)
                {
                    ClearData();
                }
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
                        Multiplier = yIntercept;
                        break;
                }

                // Impose sensible limits on the multiplier
                if (Multiplier < MIN_MULTIPLIER || double.IsNaN(Multiplier)) { Multiplier = MIN_MULTIPLIER; }

                if (Multiplier > _maxMultiplier) { Multiplier = _maxMultiplier; }
            }
        }

        // Throw away any old data
        public void ClearData() => _regression.Clear();

        public ParachutePlan(MechJebModuleLandingAutopilot autopilot)
        {
            // Take a reference to the landing autopilot module that we are working for.
            _autoPilot = autopilot;

            // The highest point at which every parachute opens if asked to, and the highest at which one opens fully.
            double maxSemiDeployHeight = double.MaxValue;
            double maxFullDeployHeight = 0;

            // TODO should we check if each of these parachutes is withing the staging limit?
            for (int i = 0; i < _autoPilot.VesselState.Parachutes.Count; i++)
            {
                IParachute p = _autoPilot.VesselState.Parachutes[i];
                if (p.FullDeployAltitude <= 0)
                    continue;

                maxSemiDeployHeight = Math.Min(maxSemiDeployHeight, p.HighestOpeningAltitude(_autoPilot.Orbit.referenceBody));
                maxFullDeployHeight = Math.Max(maxFullDeployHeight, p.FullDeployAltitude);
            }

            // If parachutes are present on the craft then work out the max / min semideployment heights and the starting value.
            if (maxFullDeployHeight > 0)
            {
                // TODO is there benefit in running an initial simulation to calculate the height at which the ratio between vertical and horizontal velocity would be the best for being able to deply the chutes to control the landing site?

                // We have to have semi deployed by the time we fully deploy.
                double minSemiDeployHeight = maxFullDeployHeight;

                // A thin atmosphere reaches the opening pressure below the lowest opening: the chutes are then asked to open there, and do
                // as soon as they can.
                _maxMultiplier = Math.Max(MIN_MULTIPLIER, maxSemiDeployHeight / minSemiDeployHeight);

                // Set the inital multiplier to be the mid point.
                Multiplier = (MIN_MULTIPLIER + _maxMultiplier) / 2;
            }
        }
    }

    // A class to hold a set of x,y data and perform linear regression analysis on it
    internal class LinearRegression
    {
        private readonly double[] _x;
        private readonly double[] _y;
        private int _currentDataPoint = -1;

        public int DataSetSize { get; private set; }

        public LinearRegression(int maxDataPoints)
        {
            _x = new double[maxDataPoints];
            _y = new double[maxDataPoints];
        }

        public void Clear()
        {
            DataSetSize = 0;
            _currentDataPoint = -1;
        }

        // Add a new data point. It might be that this will replace an old data point, or it might be that this is the first or second datapoints
        public void Add(double x, double y)
        {
            _currentDataPoint++;
            DataSetSize++;

            // wrap back to the beginning if we have got the end of the array
            if (_currentDataPoint >= _x.Length)
            {
                _currentDataPoint = 0;
            }

            // If we have maxed out the number of data points then the new one replaces the oldest
            if (DataSetSize > _x.Length)
            {
                DataSetSize = _x.Length;
            }

            _x[_currentDataPoint] = x;
            _y[_currentDataPoint] = y;
        }

        // The y intercept of the trend line, and the Pearson product-moment correlation coefficient. Both are NaN without enough data.
        public void Fit(out double yIntercept, out double correlation)
        {
            double sumX = 0, sumY = 0, sumXx = 0, sumXY = 0, sumYy = 0;

            for (int i = 0; i < DataSetSize; i++)
            {
                double thisx = _x[i];
                double thisy = _y[i];

                sumX += thisx;
                sumXx += thisx * thisx;
                sumY += thisy;
                sumYy += thisy * thisy;
                sumXY += thisx * thisy;
            }

            double slope = (sumXY - sumX * sumY / DataSetSize) / (sumXx - sumX * sumX / DataSetSize);
            yIntercept = sumY / DataSetSize - slope * (sumX / DataSetSize);

            double stdX = Math.Sqrt(sumXx / DataSetSize - sumX * sumX / DataSetSize / DataSetSize);
            double stdY = Math.Sqrt(sumYy / DataSetSize - sumY * sumY / DataSetSize / DataSetSize);
            double covariance = sumXY / DataSetSize - sumX * sumY / DataSetSize / DataSetSize;
            correlation = covariance / stdX / stdY;
        }
    }
}
