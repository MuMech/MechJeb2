using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using MechJebLib.Control;
using MechJebLib.Primitives;
using MechJebLibBindings;
using Smooth.Pools;
using UnityEngine;
using static MechJebLib.Utils.Statics;

#nullable enable

namespace MuMech
{
    public class VesselState : ComputerModule
    {
        // Callbacks for external module
        public delegate void VesselStatePartExtension(Part p);

        public delegate void VesselStatePartModuleExtension(PartModule pm);

        private const double D_VELOCITY_SQR_THRESHOLD = 100;
        private const double D_VELOCITY_SQR_MIN_THRESHOLD = 1;
        private const double D_ALTITUDE_THRESHOLD = 300;

        private const float F_AO_A_THRESHOLD = 2;

        // RealFuels reflection
        public static readonly ReflectionUtils.ClassContext RFModuleEnginesRFType;
        public static readonly ReflectionUtils.FieldContext RFullageSetField;
        public static readonly ReflectionUtils.FieldContext RFignitionsField;
        public static readonly ReflectionUtils.FieldContext RFignitedField;
        public static readonly ReflectionUtils.FieldContext RFullageField;
        public static readonly ReflectionUtils.MethodContext RFGetUllageStabilityMethod;

        public static bool IsRealFuelsCorrectlyInitialized;

        public delegate double DoubleDelegate();

        public delegate double DoubleVesselDelegate(Vessel v);

        public delegate void CalculateVesselAeroForcesDelegate(Vessel vessel, out Vector3 aeroForce, out Vector3 aeroTorque, Vector3 velocityWorldVector, double altitude);

        public static ReflectionUtils.DelegateContext<DoubleVesselDelegate> FARVesselDragCoeff;
        public static ReflectionUtils.DelegateContext<DoubleVesselDelegate> FARVesselRefArea;
        public static ReflectionUtils.DelegateContext<DoubleVesselDelegate> FARVesselTermVelEst;
        public static ReflectionUtils.DelegateContext<DoubleVesselDelegate> FARVesselDynPres;
        public static ReflectionUtils.DelegateContext<CalculateVesselAeroForcesDelegate> FARCalculateVesselAeroForces;

        // FAR is loaded and every FARAPI method MechJeb calls was found: the FAR values are read only then, so a FAR whose API
        // changed leaves MechJeb on the stock values instead of throwing every tick
        public static bool IsFARCorrectlyInitialized;

        // A convenient debug message to display in the UI
        public static string? Message;

        private readonly EngineInfo _einfo = new EngineInfo();

        private readonly List<ModuleEngines> _engines = new List<ModuleEngines>();
        private readonly List<ModuleGimbal> _gimbals = new List<ModuleGimbal>();
        private readonly Vector6 _torqueWeightedExponentialResponseDelay6 = new Vector6();
        private readonly Vector6 _torqueWeightedLinearResponseDelay6 = new Vector6();
        private readonly Vector6 _torqueReactionSpeed6 = new Vector6();
        private readonly IntakeInfo _iinfo = new IntakeInfo();
        public readonly List<EngineWrapper> EngineWrappers = new List<EngineWrapper>();

        // List of parachutes, stock and from mods
        public readonly List<IParachute> Parachutes = new List<IParachute>();

        public readonly Vector6 RCSThrustAvailable = new Vector6(); // thrust available from RCS thrusters

        public readonly Vector6 RCSTorqueAvailable = new Vector6(); // torque available from RCS thrusters

        // torque the RCS thrusters could give: with the RCS group off, and on the axes MechJeb turned off on them, too
        public readonly Vector6 RCSTorquePotential = new Vector6();

        // Resource information keyed by resource Id.
        public readonly Dictionary<int, ResourceInfo> Resources = new Dictionary<int, ResourceInfo>();

        //public Vector6 torqueRcs = new Vector6();            // torque available from RCS from stock code (not working properly ATM)
        public readonly Vector6 TorqueControlSurface = new Vector6(); // torque available from Aerodynamic control surfaces, FAR's too
        public readonly Vector6 TorqueGimbal = new Vector6(); // torque available from Gimbaled engines
        public readonly Vector6 TorqueOthers = new Vector6(); // torque available from other mods' parts

        // Torque from different components
        public readonly Vector6 TorqueReactionWheel = new Vector6(); // torque available from Reaction wheels

        // AnalyzeParts runs every physics tick over every module of every part, and most modules
        // (resources, science, animations, FX...) match none of its type checks. Which modules can
        // match depends only on their types, so each part's list of those modules is kept here and
        // rebuilt when the part's module list or the vessel's part count changes. The values
        // (isEnabled, torque, thrust) are still read every tick from the modules themselves.
        private sealed class AnalyzedModules
        {
            public          int              ModuleCount;
            public          PartModule?      FirstModule;
            public          bool             AllModules;
            public readonly List<PartModule> Modules    = new List<PartModule>();
            public readonly List<IParachute> Parachutes = new List<IParachute>();
        }

        private readonly Dictionary<Part, AnalyzedModules> _modulesToAnalyze = new Dictionary<Part, AnalyzedModules>();
        private          Vessel?                           _modulesToAnalyzeVessel;
        private          int                               _modulesToAnalyzePartCount = -1;

        // The modules of p that AnalyzeParts acts on: every module when a mod has registered a
        // per-module extension (it must see them all), otherwise only those of a type it handles.
        // And p's parachutes, wrapped once and not on every tick.
        private AnalyzedModules ModulesToAnalyze(Part p)
        {
            bool all   = VesselStatePartModuleExtensions.Count > 0;
            int  count = p.Modules.Count;
            if (_modulesToAnalyze.TryGetValue(p, out AnalyzedModules? cached) && cached.ModuleCount == count && cached.AllModules == all &&
                (count == 0 || cached.FirstModule == p.Modules[0]))
                return cached;

            if (cached == null)
            {
                cached               = new AnalyzedModules();
                _modulesToAnalyze[p] = cached;
            }

            cached.ModuleCount = count;
            cached.FirstModule = count > 0 ? p.Modules[0] : null;
            cached.AllModules  = all;
            cached.Modules.Clear();
            cached.Parachutes.Clear();
            for (int m = 0; m < count; m++)
            {
                PartModule pm = p.Modules[m];
                if (all || IsAnalyzedModule(pm))
                    cached.Modules.Add(pm);
                if (ParachuteModules.IsParachute(pm))
                    cached.Parachutes.Add(ParachuteModules.Wrap(pm));
            }

            return cached;
        }

        // Mirrors the type checks in AnalyzeParts' module loop. ModuleRCS is left out: the loop
        // skips it on purpose (RCS is handled earlier), before the generic ITorqueProvider case.
        private static bool IsAnalyzedModule(PartModule pm) =>
            pm is ModuleLiftingSurface || pm is ModuleReactionWheel || pm is ModuleEngines || pm is ModuleResourceIntake ||
            pm is ModuleControlSurface || pm is ModuleGimbal || (!(pm is ModuleRCS) && pm is ITorqueProvider);

        public readonly List<VesselStatePartExtension> VesselStatePartExtensions = new List<VesselStatePartExtension>();
        public readonly List<VesselStatePartModuleExtension> VesselStatePartModuleExtensions = new List<VesselStatePartModuleExtension>();
        private double _altitudeBottom;

        // Altitude of bottom of craft, only calculated when requested because it is a bit expensive
        private bool _altitudeBottomIsCurrent;
        private double _lastAltitudeAsl;
        private float _lastAoA;

        //FARCalculateVesselAeroForces(vessel,out farForce,out farTorque,surfaceVelocity,altitudeASL);
        private Vector3 _lastFarForce;

        // With FAR, the force of the surfaces it leaves to stock, the airbrakes: its prediction doesn't count them.
        private Vector3d _stockSurfaceForce;

        private Vector3d _lastSurfaceVelocity;
        private bool _farForceCacheInvalid = true; // set when the vessel changed, the cached force is of another configuration

        [ValueInfoItem("#MechJeb_Altitude_ASL", InfoItem.Category.Surface, format = ValueInfoItem.SI, siSigFigs = 6, units = "m")] //Altitude (ASL)
        public double AltitudeASL;

        [ValueInfoItem("#MechJeb_Altitude_true", InfoItem.Category.Surface, format = ValueInfoItem.SI, siSigFigs = 6, units = "m")] //Altitude (true)
        public double AltitudeTrue;

        [ValueInfoItem("#MechJeb_AngleToPrograde", InfoItem.Category.Orbit, format = "F2", units = "°")] //Angle to prograde
        public double AngleToPrograde;

        public Vector3d AngularMomentum;

        public Vector3d AngularVelocity;

        [ValueInfoItem("#MechJeb_AngleOfAttack", InfoItem.Category.Misc, format = "F2", units = "°")] //Angle of Attack
        public double AoA;

        [ValueInfoItem("#MechJeb_DisplacementAngle", InfoItem.Category.Misc, format = "F2", units = "°")] //Displacement Angle
        public double AoD;

        [ValueInfoItem("#MechJeb_AngleOfSideslip", InfoItem.Category.Misc, format = "F2", units = "°")] //Angle of Sideslip
        public double AoS;

        // Product of the drag surface area, drag coefficient and the physics multipliers
        [ValueInfoItem("Area Drag", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m²")] //Area Drag
        public double AreaDrag;

        public double AtmosphericDensity;

        [ValueInfoItem("#MechJeb_AtmosphereDensity", InfoItem.Category.Misc, format = ValueInfoItem.SI, units = "g/m³")] //Atmosphere density
        public double AtmosphericDensityInGrams;

        [ValueInfoItem("Celestial Longitude", InfoItem.Category.Orbit, format = "F3")]
        public double CelestialLongitude;

        public Vector3d CoL;

        // Sum of the per-part scalar lift weights used to form the CoL centroid (not a vector magnitude).
        public double CoLWeightSum;

        public Vector3d CoM;

        public Vector3d CoT;

        // Sum of the per-thrust-transform scalar thrust weights used to form the CoT centroid
        // (equals total scalar thrust, i.e. before directional cancellation -- not the net thrust magnitude).
        public double CoTWeightSum;

        public double DeltaT; //TimeWarp.fixedDeltaTime
        public Vector3d DoT;

        [ValueInfoItem("Drag Acceleration", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s²")] //Drag Acceleration
        public double DragAcceleration; // wind relative drag acceleration

        [ValueInfoItem("Drag Force", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "N", scale = 1000)] //Drag Force
        public double DragForce; // wind relative drag force, in kN

        [ValueInfoItem("#MechJeb_DragCoefficient", InfoItem.Category.Vessel, format = "F2")] //Drag Coefficient
        public double DragCoefficient;

        [ValueInfoItem("#MechJeb_DynamicPressure", InfoItem.Category.Misc, format = ValueInfoItem.SI, units = "Pa")] //Dynamic pressure
        public double DynamicPressure;

        public Vector3d East;
        public Vector3d Forward; //the direction the vessel is pointing

        [ValueInfoItem("#MechJeb_AerothermalFlux", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "W/m²")] //Aerothermal flux
        public double FreeMolecularAerothermalFlux;

        public Vector3d GravityForce;

        [ValueInfoItem("#MechJeb_Heading", InfoItem.Category.Surface, format = "F1", units = "°")] //Heading
        public double Heading;

        public Vector3d HorizontalOrbit; //unit vector in the direction of horizontal component of orbit velocity
        public Vector3d HorizontalSurface; //unit vector in the direction of horizontal component of surface velocity

        [ValueInfoItem("#MechJeb_IntakeAir", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "kg/s")] //Intake air
        public double IntakeAir;

        [ValueInfoItem("#MechJeb_IntakeAirAllIntakes", InfoItem.Category.Vessel, format = ValueInfoItem.SI,
            units = "kg/s")]
        //Intake air (all intakes open)
        public double IntakeAirAllIntakes;

        // A lit engine that follows the throttle and takes nothing from an intake: a rocket, or a multi-mode engine in its closed cycle.
        // Solid boosters don't count, as the throttle doesn't drive them.
        public bool ThrottledEngineWithoutIntakeLit;

        [ValueInfoItem("#MechJeb_intakeAirAtMax", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "kg/s")] //Intake air needed (max)
        public double IntakeAirAtMax;

        [ValueInfoItem("#MechJeb_IntakeAirNeeded", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "kg/s")] //Intake air needed
        public double IntakeAirNeeded;

        [ValueInfoItem("#MechJeb_Latitude", InfoItem.Category.Surface, format = ValueInfoItem.ANGLE_NS)] //Latitude
        public double Latitude;

        [ValueInfoItem("Lift Acceleration", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s²")] //Lift Acceleration
        public double LiftAcceleration; // wind relative Lift acceleration

        [ValueInfoItem("Lift Force", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "N", scale = 1000)] //Lift Force
        public double LiftForce; // wind relative Lift force, in kN

        [ValueInfoItem("#MechJeb_LocalGravity", InfoItem.Category.Misc, format = ValueInfoItem.SI, units = "m/s²")] //Local gravity
        public double LocalGravity; //magnitude of gravityForce

        [ValueInfoItem("#MechJeb_Longitude", InfoItem.Category.Surface, format = ValueInfoItem.ANGLE_EW)] //Longitude
        public double Longitude;

        [ValueInfoItem("#MechJeb_Mach", InfoItem.Category.Vessel, format = "F2")] //Mach
        public double Mach;

        public double Mass;

        [ValueInfoItem("#MechJeb_MaxDynamicPressure", InfoItem.Category.Misc, format = ValueInfoItem.SI, units = "Pa")] //Max dynamic pressure
        public double MaxDynamicPressure;

        public double MaxEngineResponseTime;
        public Vector3d MoI; //Diagonal components of the inertia tensor (almost always the dominant components)
        public Vector3d NormalPlus; //unit vector perpendicular to up and velocityVesselOrbit
        public Vector3d NormalPlusSurface; //unit vector perpendicular to up and velocityVesselSurface
        public Vector3d North;
        public Vector3d OrbitalPosition;

        public Vector3d OrbitalVelocity;

        [ValueInfoItem("#MechJeb_Apoapsis", InfoItem.Category.Orbit, units = "m", format = ValueInfoItem.SI, siSigFigs = 6, category = InfoItem.Category.Orbit)] //Apoapsis
        public double OrbitApA;

        [ValueInfoItem("#MechJeb_ArgumentOfPeriapsis", InfoItem.Category.Orbit, format = "F1", units = "°")] //Argument of periapsis
        public double OrbitArgumentOfPeriapsis;

        [ValueInfoItem("#MechJeb_Eccentricity", InfoItem.Category.Orbit, format = "F3")] //Eccentricity
        public double OrbitEccentricity;

        [ValueInfoItem("#MechJeb_Inclination", InfoItem.Category.Orbit, format = "F3", units = "°")] //Inclination
        public double OrbitInclination;

        [ValueInfoItem("#MechJeb_LAN", InfoItem.Category.Orbit, format = ValueInfoItem.ANGLE)] //LAN
        public double OrbitLAN;

        [ValueInfoItem("#MechJeb_Periapsis", InfoItem.Category.Orbit, units = "m", format = ValueInfoItem.SI, siSigFigs = 6, category = InfoItem.Category.Orbit)] //Periapsis
        public double OrbitPeA;

        [ValueInfoItem("#MechJeb_OrbitalPeriod", InfoItem.Category.Orbit, format = ValueInfoItem.TIME, timeDecimalPlaces = 2, category = InfoItem.Category.Orbit)] //Orbital period
        public double OrbitPeriod;

        [ValueInfoItem("#MechJeb_SemiMajorAxis", InfoItem.Category.Orbit, format = ValueInfoItem.SI, siSigFigs = 6, units = "m")] //Semi-major axis
        public double OrbitSemiMajorAxis;

        [ValueInfoItem("#MechJeb_TimeToApoapsis", InfoItem.Category.Orbit, format = ValueInfoItem.TIME, timeDecimalPlaces = 1)] //Time to apoapsis
        public double OrbitTimeToAp;

        [ValueInfoItem("#MechJeb_TimeToPeriapsis", InfoItem.Category.Orbit, format = ValueInfoItem.TIME, timeDecimalPlaces = 1)] //Time to periapsis
        public double OrbitTimeToPe;

        public bool ParachuteDeployed;

        [ValueInfoItem("#MechJeb_Pitch", InfoItem.Category.Surface, format = "F1", units = "°")] //Pitch
        public double Pitch;

        [ValueInfoItem("#MechJeb_PureDrag", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s²")] //Pure Drag
        public double PureDrag;

        public Vector3d PureDragVector;

        [ValueInfoItem("#MechJeb_PureLift", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s²")] //Pure Lift
        public double PureLift;

        public Vector3d PureLiftVector;

        public Vector3d RadialPlus; //unit vector in the plane of up and velocityVesselOrbit and perpendicular to velocityVesselOrbit
        public Vector3d RadialPlusSurface; //unit vector in the plane of up and velocityVesselSurface and perpendicular to velocityVesselSurface

        public double Radius; //distance from planet center

        public bool RCSThrust;

        [ValueInfoItem("#MechJeb_Roll", InfoItem.Category.Surface, format = "F1", units = "°")] //Roll
        public double Roll;

        public Vector3d RootPartPosition;

        public Quaternion RotationSurface;
        public Quaternion RotationVesselSurface;

        [ValueInfoItem("#MechJeb_SpeedOfSound", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s")] //Speed of sound
        public double SpeedOfSound;

        //How about changing these so we store the instantaneous values and *also*
        //the smoothed MovingAverages? Sometimes we need the instantaneous value.
        [ValueInfoItem("#MechJeb_OrbitalSpeed", InfoItem.Category.Orbit, format = ValueInfoItem.SI, units = "m/s")] //Orbital speed
        public double SpeedOrbital;

        [ValueInfoItem("#MechJeb_OrbitHorizontalSpeed", InfoItem.Category.Orbit, format = ValueInfoItem.SI, units = "m/s")] //Orbit horizontal speed
        public double SpeedOrbitalHorizontal;

        [ValueInfoItem("#MechJeb_SurfaceSpeed", InfoItem.Category.Surface, format = ValueInfoItem.SI, units = "m/s")] //Surface speed
        public double SpeedSurface;

        [ValueInfoItem("#MechJeb_SurfaceHorizontalSpeed", InfoItem.Category.Surface, format = ValueInfoItem.SI, units = "m/s")] //Surface horizontal speed
        public double SpeedSurfaceHorizontal;

        [ValueInfoItem("#MechJeb_VerticalSpeed", InfoItem.Category.Surface, format = ValueInfoItem.SI, units = "m/s")] //Vertical speed
        public double SpeedVertical;

        [ValueInfoItem("#MechJeb_SurfaceAltitudeASL", InfoItem.Category.Surface, format = ValueInfoItem.SI, siSigFigs = 4, units = "m")] //Surface altitude ASL
        public double SurfaceAltitudeASL;

        public Vector3d SurfaceVelocity;

        // The neutral trim axis of the engines at max thrust, gimbals at rest (see AnalyzeParts); Vector3d.zero when no engine
        // has thrust available.
        public Vector3d ThrustForward;

        // The length (m) of CoM - CoT under which ThrustForward moves from CoM - CoT to the direction of the thrust.
        private const double ThrustAxisLength = 1.0;

        // The fraction of the engines' total thrust their vector sum must keep for its direction to count (see AnalyzeParts).
        private const double ThrustCancelRatio = 0.01;

        // Thrust is a vector.  These are in the same frame of reference as forward and other vectors.
        public Vector3d ThrustVectorLastFrame;
        public Vector3d ThrustVectorMaxThrottle;
        public Vector3d ThrustVectorMinThrottle;

        [ValueInfoItem("#MechJeb_UniversalTime", InfoItem.Category.Recorder, format = ValueInfoItem.TIME)] //Universal Time
        public double Time; //planetarium time

        // Total torque
        public Vector3d TorqueAvailable;

        // Variable part of torque related to differential throttle
        public Vector3d TorqueDifferentialThrottle;

        public Vector3d TorqueReactionSpeed; // FIXME: probably buggy + needs to be removed (but used in MJAttitudeController)

        // model as a first order IIR low pass filter with alpha = torqueResponseSpeed * timestep
        // 50 is no filter at 0.02 sec
        // typical values are 16-50 with 8 or 4 possible.
        public Vector3d TorqueResponseSpeed;

        public Vector3d TorqueWeightedExponentialResponseDelay; // Exposed for debugging.
        public Vector3d TorqueWeightedLinearResponseDelay; // Exposed for debugging.

        public Vector3d Up;

        public Vector3d VelocityMainBodySurface;

        // useful to track time since launch event (works around bugs with physics starting early and vessel.launchTime being wildly off)
        [Persistent(pass = (int)Pass.LOCAL)]
        public double LaunchTime = -1;

        public VesselState(MechJebCore core)
            : base(core)
        {
            Priority = -10000;
            Enabled  = true;
        }

        static VesselState()
        {
            /*
             * RealFuels Reflection
             */

            // the same objects as KspPartFacts', MechJeb's one copy of this reflection; the fields stay for code that reads them here
            RFModuleEnginesRFType = KspPartFacts.RfModuleEnginesRf;
            RFullageSetField = KspPartFacts.RfUllageSet;
            RFignitionsField = KspPartFacts.RfIgnitions;
            RFignitedField = KspPartFacts.RfIgnited;
            RFullageField = KspPartFacts.RfUllage;
            RFGetUllageStabilityMethod = KspPartFacts.RfUllageStability;

            ValidateRealFuels();

            /*
             * FAR Reflection
             */

            FARVesselDragCoeff = ReflectionUtils.Assembly("FerramAerospaceResearch").Class("FerramAerospaceResearch.FARAPI")
               .Method("VesselDragCoeff", BindingFlags.Public | BindingFlags.Static, new[] { typeof(Vessel) })
               .StaticDelegate<DoubleVesselDelegate>();
            FARVesselRefArea = ReflectionUtils.Assembly("FerramAerospaceResearch").Class("FerramAerospaceResearch.FARAPI")
               .Method("VesselRefArea", BindingFlags.Public | BindingFlags.Static, new[] { typeof(Vessel) })
               .StaticDelegate<DoubleVesselDelegate>();
            FARVesselTermVelEst = ReflectionUtils.Assembly("FerramAerospaceResearch").Class("FerramAerospaceResearch.FARAPI")
               .Method("VesselTermVelEst", BindingFlags.Public | BindingFlags.Static, new[] { typeof(Vessel) })
               .StaticDelegate<DoubleVesselDelegate>();
            FARVesselDynPres = ReflectionUtils.Assembly("FerramAerospaceResearch").Class("FerramAerospaceResearch.FARAPI")
               .Method("VesselDynPres", BindingFlags.Public | BindingFlags.Static, new[] { typeof(Vessel) })
               .StaticDelegate<DoubleVesselDelegate>();
            FARCalculateVesselAeroForces = ReflectionUtils.Assembly("FerramAerospaceResearch").Class("FerramAerospaceResearch.FARAPI")
               .Method("CalculateVesselAeroForces", BindingFlags.Public | BindingFlags.Static, new[] { typeof(Vessel), typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType(), typeof(Vector3), typeof(double) })
               .StaticDelegate<CalculateVesselAeroForcesDelegate>();

            ValidateFAR();
        }

        private static void ValidateRealFuels()
        {
            IsRealFuelsCorrectlyInitialized = KspPartFacts.IsRealFuelsLoadedCorrectly;

            if (!ReflectionUtils.IsLoadedRealFuels)
            {
                Debug.Log("MechJeb: RealFuels Assembly is not available, prior messages are ignorable.");
                return;
            }

            if (IsRealFuelsCorrectlyInitialized)
                Debug.Log("MechJeb: RealFuels Assembly is wired up properly.");
            else
                Debug.Log("MechJeb ERROR: RealFuels integration in VesselState failed to initialize correctly, THIS IS A BUG.");
        }

        private static void ValidateFAR()
        {
            IsFARCorrectlyInitialized = ReflectionUtils.IsLoadedFAR && FARVesselDragCoeff.IsValid && FARVesselRefArea.IsValid && FARVesselTermVelEst.IsValid
                && FARVesselDynPres.IsValid && FARCalculateVesselAeroForces.IsValid;

            if (!ReflectionUtils.IsLoadedFAR)
            {
                Debug.Log("MechJeb: FAR Assembly is not available, prior messages are ignorable.");
                return;
            }

            if (IsFARCorrectlyInitialized)
                Debug.Log("MechJeb: FAR Assembly is wired up properly.");
            else
                Debug.Log("MechJeb ERROR: FAR integration in VesselState failed to initialize correctly, THIS IS A BUG.");
        }

        // lowestUllage is always VeryStable without RealFuels installed
        public double LowestUllage => _einfo.LowestUllage;

        // temperature / maxTemp of the hottest running engine's part, 0 with none running
        public double MaxEngineTempRatio => _einfo.MaxTempRatio;

        // for the new UI's torque comparison item
        internal Vector6 DifferentialThrottleTorque => _einfo.TorqueDifferentialThrottle;

        // The axis the autopilots point at their target through the CoT references (INERTIAL_COT, SURFACE_NORTH_COT): the
        // thrust axis, or the control forward when no engine thrusts (RCS from the main throttle pushes along it).
        public Vector3d ThrustAxis => ThrustForward.sqrMagnitude > 0.5 ? ThrustForward : Forward;

        // Thrust along ThrustAxis.
        public double ThrustAvailable => Vector3d.Dot(ThrustVectorMaxThrottle, ThrustAxis);
        public double ThrustMinimum   => Vector3d.Dot(ThrustVectorMinThrottle, ThrustAxis);
        public double ThrustCurrent   => Vector3d.Dot(ThrustVectorLastFrame, ThrustAxis);

        // Fraction of ThrustAvailable the engines produce at zero throttle, so thrust at throttle t is
        // ThrustMinimum + (ThrustAvailable - ThrustMinimum) * t.  Zero when no thrust is available.
        public double MinThrottle => ThrustAvailable > 0 ? Clamp(ThrustMinimum / ThrustAvailable, 0, 1) : 0;

        // Acceleration along ThrustAxis, for when dividing by mass is too complicated.
        public double MaxThrustAcceleration     => ThrustAvailable / Mass;
        public double MinThrustAcceleration     => ThrustMinimum / Mass;
        public double CurrentThrustAcceleration => ThrustCurrent / Mass;

        // The same, along axis (a unit vector): for a burn that aims the engines' thrust rather than the control forward
        public double MaxThrustAccelerationAlong(Vector3d axis)     => Vector3d.Dot(ThrustVectorMaxThrottle, axis) / Mass;
        public double MinThrustAccelerationAlong(Vector3d axis)     => Vector3d.Dot(ThrustVectorMinThrottle, axis) / Mass;
        public double CurrentThrustAccelerationAlong(Vector3d axis) => Vector3d.Dot(ThrustVectorLastFrame, axis) / Mass;

        public double LimitedMaxThrustAcceleration
        {
            get
            {
                float limit = Core.Thrust.ThrottleFixedLimit;
                return MaxThrustAcceleration * limit + MinThrustAcceleration * (1 - limit);
            }
        }

        [ValueInfoItem("#MechJeb_Altitude_bottom", InfoItem.Category.Surface, format = ValueInfoItem.SI, siSigFigs = 6,
            units = "m")] //Altitude (bottom)
        public double AltitudeBottom
        {
            get
            {
                if (_altitudeBottomIsCurrent) return _altitudeBottom;

                _altitudeBottom = ComputeVesselBottomAltitude();
                _altitudeBottomIsCurrent = true;

                return _altitudeBottom;
            }
        }

        // various events can cause LaunchTime to be before or after vessel.launchTime, but the most recent one is so far always the most accurate
        // (physics wobbles can start vessel.launchTime (KSP's zero MET) early, while staging can cause LaunchTime to happen early)
        // this will only be valid AFTER launching
        [ValueInfoItem("Mission Elapsed Time", InfoItem.Category.Recorder, format = ValueInfoItem.TIME, timeDecimalPlaces = 1)]
        public double MET => Time - Math.Max(LaunchTime, Vessel.launchTime);

        [GeneralInfoItem("#MechJeb_DebugString", InfoItem.Category.Misc, showInEditor = true)] //Debug String
        public void DebugString() { }

        public override void OnVesselWasModified(Vessel v) => _farForceCacheInvalid = true;

        public override void OnVesselStandardModification(Vessel v) => _farForceCacheInvalid = true;

        public override void OnStart(PartModule.StartState state) => GameEvents.onLaunch.Add(OnLaunch);

        public override void OnDestroy() => GameEvents.onLaunch.Remove(OnLaunch);

        private void OnLaunch(EventReport report)
        {
            // onLaunch carries no vessel and is only fired for the active vessel
            if (Vessel != FlightGlobals.ActiveVessel) return;

            LaunchTime = Time;
            Debug.Log("[VesselState] LaunchTime = " + LaunchTime);
        }

        //public static bool SupportsGimbalExtension<T>() where T : PartModule
        //{
        //    return gimbalExtDict.ContainsKey(typeof(T));
        //}
        //
        //public static void AddGimbalExtension<T>(GimbalExt gimbalExtension) where T : PartModule
        //{
        //    gimbalExtDict[typeof(T)] = gimbalExtension;
        //}
        // other mods' part modules and VesselState extensions: one that throws mustn't stop the whole vessel state
        private readonly HashSet<string> _loggedPartCallFailures = new HashSet<string>();

        // extensions that threw in this update, skipped for the rest of it: a broken one costs one exception per tick as before,
        // not one per part or part module
        private readonly List<Delegate> _failedExtensions = new List<Delegate>();

        private void PartCallFailed(string call, Exception e)
        {
            if (!_loggedPartCallFailures.Add(call))
                return;
            Debug.LogError($"[MechJeb] VesselState: {call} threw (logged once; what it adds is left out):");
            Debug.LogException(e);
        }

        public bool Update()
        {
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if (Time == Planetarium.GetUniversalTime())
                return true;

            if (Vessel.rootPart == null || Vessel.rootPart.rb == null)
                return false; //if we try to update before rigidbodies exist we spam the console with NullPointerExceptions.

            UpdateVelocityAndCoM();

            UpdateBasicInfo();

            FixupLaunchTime();

            UpdateRCSThrustAndTorque();

            EngineWrappers.Clear();

            _einfo.Update(CoM, Vessel);
            _iinfo.Update();
            AnalyzeParts(_einfo, _iinfo);
            _einfo.TrimWrappers(EngineWrappers.Count);

            UpdateResourceRequirements(_einfo, _iinfo);

            ToggleRCSThrust();

            UpdateMoIAndAngularMom();

            UpdateLibVectors();

            return true;
        }

        // MechJebLib's copies of the vectors, in its rotated frame (WorldToV3Rotated), turned once a tick for every reader
        public V3 UpV3, ForwardV3, OrbitalVelocityV3, SurfaceVelocityV3, ThrustVectorMaxThrottleV3;

        private void UpdateLibVectors()
        {
            UpV3                      = Up.WorldToV3Rotated();
            ForwardV3                 = Forward.WorldToV3Rotated();
            OrbitalVelocityV3         = OrbitalVelocity.WorldToV3Rotated();
            SurfaceVelocityV3         = SurfaceVelocity.WorldToV3Rotated();
            ThrustVectorMaxThrottleV3 = ThrustVectorMaxThrottle.WorldToV3Rotated();
        }

        // TODO memo for later. egg found out that vessel.pos is actually 1 frame in the future while vessel.obt_vel is not.
        // This should have changed in 1.1
        // This most likely has some impact on the code.

        private void UpdateVelocityAndCoM()
        {
            Mass = Vessel.totalMass;
            CoM = Vessel.CoMD;
            OrbitalVelocity = Vessel.obt_velocity;
            OrbitalPosition = CoM - Vessel.mainBody.position;
        }

        // Calculate a bunch of simple quantities each frame.
        private void UpdateBasicInfo()
        {
            Time = Planetarium.GetUniversalTime();
            DeltaT = TimeWarp.fixedDeltaTime;

            //CoM = °;
            Up = OrbitalPosition.normalized;

            Rigidbody rigidBody = Vessel.rootPart.rb;
            if (rigidBody != null) RootPartPosition = rigidBody.position;

            North = Vessel.north;
            East = Vessel.east;
            Forward = Vessel.GetTransform().up;
            RotationSurface = Quaternion.LookRotation(North, Up);
            RotationVesselSurface =
                Quaternion.Inverse(Quaternion.Euler(90, 0, 0) * Quaternion.Inverse(Vessel.GetTransform().rotation) * RotationSurface);

            SurfaceVelocity = OrbitalVelocity - Vessel.mainBody.getRFrmVel(CoM);

            VelocityMainBodySurface = RotationSurface * SurfaceVelocity;

            HorizontalOrbit = Vector3d.Exclude(Up, OrbitalVelocity).normalized;
            HorizontalSurface = Vector3d.Exclude(Up, SurfaceVelocity).normalized;

            AngularVelocity = Vessel.angularVelocity;

            RadialPlusSurface = Vector3d.Exclude(SurfaceVelocity, Up).normalized;
            RadialPlus = Vector3d.Exclude(OrbitalVelocity, Up).normalized;
            NormalPlusSurface = -Vector3d.Cross(RadialPlusSurface, SurfaceVelocity.normalized);
            NormalPlus = -Vector3d.Cross(RadialPlus, OrbitalVelocity.normalized);

            Mach = Vessel.mach;

            GravityForce = FlightGlobals.getGeeForceAtPosition(CoM); // TODO vessel.gravityForPos or vessel.gravityTrue
            LocalGravity = GravityForce.magnitude;

            SpeedOrbital = OrbitalVelocity.magnitude;
            SpeedSurface = SurfaceVelocity.magnitude;
            SpeedVertical = Vector3d.Dot(SurfaceVelocity, Up);
            SpeedSurfaceHorizontal =
                Vector3d.Exclude(Up, SurfaceVelocity).magnitude; //(velocityVesselSurface - (speedVertical * up)).magnitude;
            SpeedOrbitalHorizontal = (OrbitalVelocity - SpeedVertical * Up).magnitude;

            // Angle of Attack, angle between surface velocity and the ship-nose vector (KSP "up" vector) in the plane that has no ship-right/left in it
            var srfProj = Vector3.ProjectOnPlane(SurfaceVelocity.normalized, Vessel.ReferenceTransform.right);
            double tmpAoA = UtilMath.Rad2Deg * Math.Atan2(Vector3.Dot(srfProj.normalized, Vessel.ReferenceTransform.forward),
                Vector3.Dot(srfProj.normalized, Vessel.ReferenceTransform.up));
            AoA = double.IsNaN(tmpAoA) || SpeedSurface < 0.01 ? 0 : tmpAoA;

            // Angle of Sideslip, angle between surface velocity and the ship-nose vector (KSP "up" vector) in the plane that has no ship-top/bottom in it (KSP "forward"/"back")
            srfProj = Vector3.ProjectOnPlane(SurfaceVelocity.normalized, Vessel.ReferenceTransform.forward);
            double tmpAoS = UtilMath.Rad2Deg * Math.Atan2(Vector3.Dot(srfProj.normalized, Vessel.ReferenceTransform.right),
                Vector3.Dot(srfProj.normalized, Vessel.ReferenceTransform.up));
            AoS = double.IsNaN(tmpAoS) || SpeedSurface < 0.01 ? 0 : tmpAoS;

            // Displacement Angle, angle between surface velocity and the ship-nose vector (KSP "up" vector) -- ignores roll of the craft (0 to 180 degrees)
            double tempAoD = UtilMath.Rad2Deg *
                SafeAcos(Vector3.Dot(Vessel.ReferenceTransform.up, SurfaceVelocity.normalized));
            AoD = double.IsNaN(tempAoD) || SpeedSurface < 0.01 ? 0 : tempAoD;

            // Fix Unity Left-Handed NEU eulerAngles to Right-Handed NED
            Heading = RotationVesselSurface.eulerAngles.y;
            Pitch = Clamp180(-RotationVesselSurface.eulerAngles.x);
            Roll = Clamp180(-RotationVesselSurface.eulerAngles.z);

            AltitudeASL = Vessel.mainBody.GetAltitude(CoM);

            SurfaceAltitudeASL = Vessel.mainBody.pqsController != null ? Vessel.pqsAltitude : 0d;
            if (Vessel.mainBody.ocean && SurfaceAltitudeASL < 0) SurfaceAltitudeASL = 0;
            AltitudeTrue = AltitudeASL - SurfaceAltitudeASL;

            // altitudeBottom will be recomputed if someone requests it.
            _altitudeBottomIsCurrent = false;

            double atmosphericPressure = FlightGlobals.getStaticPressure(AltitudeASL, Vessel.mainBody);
            //if (atmosphericPressure < vessel.mainBody.atmosphereMultiplier * 1e-6) atmosphericPressure = 0;
            double temperature = FlightGlobals.getExternalTemperature(AltitudeASL, Vessel.mainBody);
            AtmosphericDensity = FlightGlobals.getAtmDensity(atmosphericPressure, temperature, Vessel.mainBody);
            AtmosphericDensityInGrams = AtmosphericDensity * 1000;

            DynamicPressure = GetDynamicPressure();

            if (DynamicPressure > MaxDynamicPressure)
                MaxDynamicPressure = DynamicPressure;
            FreeMolecularAerothermalFlux = 0.5 * AtmosphericDensity * SpeedSurface * SpeedSurface * SpeedSurface;


            SpeedOfSound = Vessel.speedOfSound;

            OrbitApA = Vessel.orbit.ApA;
            OrbitPeA = Vessel.orbit.PeA;
            OrbitPeriod = Vessel.orbit.period;
            OrbitTimeToAp = Vessel.orbit.timeToAp;
            OrbitTimeToPe = Vessel.orbit.timeToPe;

            OrbitLAN = Vessel.orbit.LAN;

            OrbitArgumentOfPeriapsis = Vessel.orbit.argumentOfPeriapsis;
            OrbitInclination = Vessel.orbit.inclination;
            OrbitEccentricity = Vessel.orbit.eccentricity;
            OrbitSemiMajorAxis = Vessel.orbit.semiMajorAxis;
            CelestialLongitude = Planetarium.right.AngleInPlane(-Planetarium.up, OrbitalPosition);
            Latitude = Vessel.mainBody.GetLatitude(CoM);
            Longitude = Clamp180(Vessel.mainBody.GetLongitude(CoM));

            if (Vessel.mainBody != Planetarium.fetch.Sun)
            {
                Vector3d prograde = Vessel.mainBody.orbit.getOrbitalVelocityAtUT(Time).xzy;
                Vector3d normal = Vessel.mainBody.orbit.GetOrbitNormal().xzy;
                AngleToPrograde = Clamp360((Vessel.orbit.inclination > 90 || Vessel.orbit.inclination < -90 ? 1 : -1) *
                    OrbitalPosition.AngleInPlane(normal, prograde));
            }
            else
            {
                AngleToPrograde = 0;
            }

            Radius = OrbitalPosition.magnitude;
        }

        private void FixupLaunchTime()
        {
            // continuously update the LaunchTime if we're sitting on the ground on the water anywhere (once we are not, then we've launched)
            if (Vessel.situation == Vessel.Situations.LANDED || Vessel.situation == Vessel.Situations.PRELAUNCH ||
                Vessel.situation == Vessel.Situations.SPLASHED)
                LaunchTime = Time;
        }

        private double GetDynamicPressure()
        {
            if (IsFARCorrectlyInitialized)
            {
                return FARVesselDynPres.Call(Vessel) * 1000;
            }

            return Vessel.dynamicPressurekPa * 1000;
        }

        private void UpdateRCSThrustAndTorque()
        {
            RCSThrustAvailable.Reset();
            RCSTorqueAvailable.Reset();
            RCSTorquePotential.Reset();

            //torqueRcs.Reset();

            // The thrust counts whether or not the RCS group is on, so a burn can be timed before RCS turns on: the node executor's
            // "RCS only" turns it on at ignition. The torque counts only while the group is on, as before: it goes into TorqueAvailable,
            // which the attitude controller tunes on, and RCS gives no attitude control with the group off.
            bool rcsGroup = Vessel.ActionGroups[KSPActionGroup.RCS];

            MechJebModuleRCSBalancer rcsbal = Vessel.GetMasterMechJeb().Rcsbal;
            if (rcsbal.Enabled)
            {
                foreach (Vector6.Direction dir6 in Vector6.Values)
                {
                    Vector3d dir = Vector6.Directions[(int)dir6];
                    rcsbal.GetThrottles(dir, out double[] throttles, out IReadOnlyList<RCSSolver.Thruster> thrusters);

                    // While a direction is being solved the balancer leaves the
                    // thrusters as they are, so that isn't a loss of thrust.
                    bool solved = throttles.Length == thrusters.Count;

                    for (int j = 0; j < thrusters.Count; j++)
                    {
                        double throttle = solved ? throttles[j] : 1;
                        if (throttle <= 0) continue;

                        // The solver works in the vessel's frame, like dir.
                        Vector3d force = thrusters[j].GetThrust(dir.ToV3(), V3.zero).ToVector3d();
                        RCSThrustAvailable.Add(dir * Vector3d.Dot(force * throttle, dir));
                        // Are we missing an rcsTorqueAvailable calculation here?
                    }
                }
            }

            Vector3d movingCoM = Vessel.CurrentCoM;

            foreach (Part p in Vessel.parts)
            {
                PartModuleList rcsModules = p.Modules;
                for (int mi = 0; mi < rcsModules.Count; mi++)
                {
                    PartModule m = rcsModules[mi];
                    var rcs = m as ModuleRCS;

                    if (rcs == null)
                        continue;

                    //Vector3 pos;
                    //Vector3 neg;
                    //rcs.GetPotentialTorque(out pos, out neg);

                    //torqueRcs.Add(pos);
                    //torqueRcs.Add(neg);

                    //if (rcsbal.enabled)
                    //    continue;

                    if ((p.ShieldedFromAirstream && !rcs.shieldedCanThrust) || !rcs.rcsEnabled || !rcs.isEnabled || rcs.isJustForShow || rcs.flameout)
                        continue;

                    // ModuleRCS keeps the vacuum fuel flow and lets the thrust follow the Isp: thrusterPower is the vacuum thrust
                    float vacuumIsp = rcs.atmosphereCurve.Evaluate(0);
                    float ispFactor = vacuumIsp > 0
                        ? rcs.atmosphereCurve.Evaluate((float)p.staticPressureAtm) / vacuumIsp * (float)rcs.ispMult
                        : 0;

                    // ModuleRCS copies the RCS group into rcs_active in its own FixedUpdate: the torque needs both, the thrust neither
                    bool countTorque = rcsGroup && rcs.rcs_active;

                    var attitudeControl = new Vector3(rcs.enablePitch ? 1 : 0, rcs.enableRoll ? 1 : 0, rcs.enableYaw ? 1 : 0);

                    // the thruster's own settings, without what MechJeb turned off
                    (bool ownPitch, bool ownYaw, bool ownRoll) = MechJebModuleThrustController.OwnRcsRotation(rcs);
                    var ownAttitudeControl = new Vector3(ownPitch ? 1 : 0, ownRoll ? 1 : 0, ownYaw ? 1 : 0);

                    var translationControl = new Vector3(rcs.enableX ? 1 : 0f, rcs.enableZ ? 1 : 0, rcs.enableY ? 1 : 0);
                    foreach (Transform t in rcs.thrusterTransforms)
                    {
                        // Borrowed from kOS:  As of KSP 1.11.x, RCS parts now use part variants.  To prevent
                        // counting torque as if the superset of all variant nozzles were present, the ones not
                        // currently active have to be culled out here, since KSP isn't culling them out itself when
                        // it populates ModuleRCS.thrusterTransforms:
                        if (!t.gameObject.activeInHierarchy)
                            continue;

                        Vector3d thrusterPosition = t.position - movingCoM;

                        Vector3d thrustDirection = rcs.useZaxis ? -t.forward : -t.up;

                        float power = rcs.thrusterPower * rcs.thrustPercentage * 0.01f * (float)rcs.flowMult * ispFactor;

                        if (FlightInputHandler.fetch.precisionMode)
                        {
                            if (rcs.useLever)
                            {
                                float lever = rcs.GetLeverDistance(t, thrustDirection, movingCoM);
                                if (lever > 1)
                                {
                                    power /= lever;
                                }
                            }
                            else
                            {
                                power *= rcs.precisionFactor;
                            }
                        }

                        Vector3d thrusterThrust = thrustDirection * power;

                        // This is a cheap hack to get rcsTorque with the RCS balancer active.
                        if (!rcsbal.Enabled)
                        {
                            RCSThrustAvailable.Add(Vector3.Scale(Vessel.GetTransform().InverseTransformDirection(thrusterThrust),
                                translationControl));
                        }

                        // Each axis gets the nozzle's torque at the throttle stock gives it for that axis commanded alone, in vessel
                        // local coordinates: x pitch, y roll, z yaw
                        Transform vesselTransform = Vessel.GetTransform();
                        Vector3d localPosition = vesselTransform.InverseTransformDirection(thrusterPosition);
                        Vector3d localDirection = vesselTransform.InverseTransformDirection(thrustDirection);
                        Vector3d thrusterTorque = vesselTransform.InverseTransformDirection(Vector3.Cross(thrusterPosition, thrusterThrust));

                        for (int axis = 0; axis < 3; axis++)
                        {
                            Vector3d torque = Vector3d.zero;
                            torque[axis] = thrusterTorque[axis] * RCSRotationThrottle(rcs, localPosition, localDirection, axis);

                            if (ownAttitudeControl[axis] != 0)
                                RCSTorquePotential.Add(torque);

                            if (countTorque && attitudeControl[axis] != 0)
                                RCSTorqueAvailable.Add(torque);
                        }
                    }
                }
            }
        }

        [GeneralInfoItem("#MechJeb_RCSTranslation", InfoItem.Category.Vessel, showInEditor = true)] //RCS Translation
        public void RCSTranslation() { }

        [GeneralInfoItem("#MechJeb_RCSTorque", InfoItem.Category.Vessel, showInEditor = true)] //RCS Torque
        public void RCSTorque() { }

        private void CalculateVesselAeroForcesWithCache(Vessel v, out Vector3 farForce, Vector3d surfaceVelocity,
            double altitudeASL)
        {
            float aoa = Vector3.Angle(v.rootPart.transform.TransformDirection(Vector3.up), surfaceVelocity);
            if (_farForceCacheInvalid
                || (_lastSurfaceVelocity - surfaceVelocity).sqrMagnitude > D_VELOCITY_SQR_THRESHOLD
                || Math.Abs(altitudeASL - _lastAltitudeAsl) > D_ALTITUDE_THRESHOLD
                || (surfaceVelocity.sqrMagnitude > D_VELOCITY_SQR_MIN_THRESHOLD && Math.Abs(aoa - _lastAoA) > F_AO_A_THRESHOLD))
            {
                FARCalculateVesselAeroForces.Call(v, out farForce, out _, surfaceVelocity, altitudeASL);
                _lastSurfaceVelocity = surfaceVelocity;
                _lastAltitudeAsl = altitudeASL;
                _lastAoA = aoa;
                _lastFarForce = farForce;
                _farForceCacheInvalid = false;
            }
            else
            {
                farForce = _lastFarForce;
            }
        }

        // Loop over all the parts in the vessel and calculate some things.
        private void AnalyzeParts(EngineInfo einfo, IntakeInfo iinfo)
        {
            _failedExtensions.Clear();
            Parachutes.Clear();
            ParachuteDeployed = false;

            TorqueAvailable = Vector3d.zero;

            Vector6 torqueWeightedExponentialResponseDelay6 = _torqueWeightedExponentialResponseDelay6;
            Vector6 torqueWeightedLinearResponseDelay6 = _torqueWeightedLinearResponseDelay6;
            Vector6 torqueReactionSpeed6 = _torqueReactionSpeed6; // FIXME: probably buggy + remove.
            torqueWeightedExponentialResponseDelay6.Reset();
            torqueWeightedLinearResponseDelay6.Reset();
            torqueReactionSpeed6.Reset();

            TorqueReactionWheel.Reset();
            TorqueControlSurface.Reset();
            TorqueGimbal.Reset();
            TorqueOthers.Reset();

            PureDragVector = Vector3d.zero;
            PureLiftVector = Vector3d.zero;
            _stockSurfaceForce = Vector3d.zero;

            if (IsFARCorrectlyInitialized)
            {
                DragCoefficient = FARVesselDragCoeff.Call(Vessel);
                AreaDrag = FARVesselRefArea.Call(Vessel) * DragCoefficient * PhysicsGlobals.DragMultiplier;
            }
            else
            {
                DragCoefficient = 0;
                AreaDrag = 0;
            }

            CoL = Vector3d.zero;
            CoLWeightSum = 0;

            CoT = Vector3d.zero;
            DoT = Vector3d.zero;
            CoTWeightSum = 0;
            ThrustForward = Vector3d.zero;

            if (Vessel != _modulesToAnalyzeVessel || Vessel.parts.Count != _modulesToAnalyzePartCount)
            {
                _modulesToAnalyze.Clear();
                _modulesToAnalyzeVessel    = Vessel;
                _modulesToAnalyzePartCount = Vessel.parts.Count;
            }

            foreach (Part p in Vessel.parts)
            {
                Vector3d partPureLift = Vector3.zero;
                Vector3d partPureDrag = -p.dragVectorDir * p.dragScalar;

                if (!p.hasLiftModule)
                {
                    Vector3 bodyLift = p.transform.rotation * (p.bodyLiftScalar * p.DragCubes.LiftForce);
                    partPureLift = Vector3.ProjectOnPlane(bodyLift, -p.dragVectorDir);

                    //double liftScale = bodyLift.magnitude;
                }

                //#warning while this works for real time it does not help for simulations. Need to get a coef even while in vacum
                //if (p.dynamicPressurekPa > 0 && PhysicsGlobals.DragMultiplier > 0)
                //    dragCoef += p.simDragScalar / (p.dynamicPressurekPa * PhysicsGlobals.DragMultiplier);

                if (!IsFARCorrectlyInitialized)
                {
                    DragCoefficient += p.DragCubes.DragCoeff;
                    AreaDrag += p.DragCubes.AreaDrag * PhysicsGlobals.DragCubeMultiplier * PhysicsGlobals.DragMultiplier;
                }

                foreach (VesselStatePartExtension vspe in VesselStatePartExtensions)
                {
                    if (_failedExtensions.Count > 0 && _failedExtensions.Contains(vspe))
                        continue;
                    try
                    {
                        vspe(p);
                    }
                    catch (Exception e)
                    {
                        _failedExtensions.Add(vspe);
                        PartCallFailed(vspe.Method.DeclaringType?.FullName + "." + vspe.Method.Name, e);
                    }
                }

                _engines.Clear();
                _gimbals.Clear();

                AnalyzedModules analyzed = ModulesToAnalyze(p);
                foreach (IParachute parachute in analyzed.Parachutes)
                {
                    if (!parachute.IsEnabled)
                        continue;

                    Parachutes.Add(parachute);
                    if (parachute.IsOpen)
                        ParachuteDeployed = true;
                }

                List<PartModule> modules = analyzed.Modules;
                for (int mi = 0; mi < modules.Count; mi++)
                {
                    PartModule pm = modules[mi];
                    if (!pm.isEnabled)
                        continue;

                    var ls = pm as ModuleLiftingSurface;
                    if (ls != null)
                    {
                        partPureLift += ls.liftForce;
                        partPureDrag += ls.dragForce;

                        // out of the airstream, a surface keeps the forces it had last
                        if (!p.ShieldedFromAirstream)
                            _stockSurfaceForce += ls.liftForce + ls.dragForce;
                    }

                    var rw = pm as ModuleReactionWheel;
                    if (rw != null)
                    {
                        rw.GetPotentialTorque(out Vector3 pos, out Vector3 neg);

                        // GetPotentialTorque reports the same value for pos & neg on ModuleReactionWheel
                        TorqueReactionWheel.Add(pos);
                        TorqueReactionWheel.Add(-neg);
                    }
                    else
                        switch (pm)
                        {
                            case ModuleEngines engine:
                                {
                                    if (!_engines.Contains(engine))
                                        _engines.Add(engine);
                                    break;
                                }
                            case ModuleResourceIntake intake:
                                iinfo.AddIntake(intake);
                                break;
                            // also does ModuleAeroSurface
                            case ModuleControlSurface surface:
                                {
                                    //if (p.ShieldedFromAirstream || cs.deploy)
                                    //    continue;

                                    ControlSurfaceTorque(surface, out Vector3 ctrlTorquePos, out Vector3 ctrlTorqueNeg);

                                    TorqueControlSurface.Add(ctrlTorquePos);
                                    TorqueControlSurface.Add(-ctrlTorqueNeg);

                                    if (surface.useExponentialSpeed)
                                    {
                                        float effectiveActuatorDelay = (float)Clamp(50 - surface.actuatorSpeed / surface.ctrlSurfaceRange, 0, 50);

                                        torqueWeightedExponentialResponseDelay6.Positive += effectiveActuatorDelay * ctrlTorquePos.Abs();
                                        torqueWeightedExponentialResponseDelay6.Negative += effectiveActuatorDelay * ctrlTorqueNeg.Abs();
                                    }
                                    else
                                    {
                                        // 10 is a fudge factor for the difference in response time between a linear ramp and an exponential curve.
                                        // XXX: this should probably be tweakable
                                        float effectiveActuatorDelay = (float)Clamp(50 - 10 * surface.actuatorSpeed / surface.ctrlSurfaceRange, 0, 50);

                                        torqueWeightedLinearResponseDelay6.Positive += effectiveActuatorDelay * ctrlTorquePos.Abs();
                                        torqueWeightedLinearResponseDelay6.Negative += effectiveActuatorDelay * ctrlTorqueNeg.Abs();
                                    }

                                    torqueReactionSpeed6.Add(Mathf.Abs(surface.ctrlSurfaceRange) / surface.actuatorSpeed *
                                        Vector3d.Max(ctrlTorquePos.Abs(), ctrlTorqueNeg.Abs()));
                                    break;
                                }
                            case ModuleGimbal gimbal:
                                {
                                    // A part can have several gimbals moving the thrust transforms of one engine, e.g. a
                                    // main gimbal and roll verniers, so all of them are reset for the CoT calculation.
                                    _gimbals.Add(gimbal);

                                    GimbalTorque(gimbal, out Vector3 pos, out Vector3 neg);

                                    TorqueGimbal.Add(pos);
                                    TorqueGimbal.Add(-neg);

                                    float effectiveGimbalDelay = (float)Clamp(50 - gimbal.gimbalResponseSpeed, 0, 50);

                                    if (gimbal.useGimbalResponseSpeed)
                                    {
                                        torqueWeightedExponentialResponseDelay6.Positive += effectiveGimbalDelay * pos.Abs();
                                        torqueWeightedExponentialResponseDelay6.Negative += effectiveGimbalDelay * neg.Abs();

                                        torqueReactionSpeed6.Add(Mathf.Abs(gimbal.gimbalRange) / gimbal.gimbalResponseSpeed * Vector3d.Max(pos.Abs(), neg.Abs()));
                                    }

                                    break;
                                }
                            case ModuleRCS _:
                                // Already handled earlier. Prevent the generic ITorqueProvider to catch it
                                break;
                            // All mod that supports it. Including FAR
                            case ITorqueProvider provider:
                                {
                                    try
                                    {
                                        provider.GetPotentialTorque(out Vector3 pos, out Vector3 neg);

                                        // Stock has two conventions: reaction wheels and gimbals give two magnitudes, control
                                        // surfaces two signed torques. As magnitudes per side, both count once.
                                        Vector6 total = FARMod.IsControlSurface(provider) ? TorqueControlSurface : TorqueOthers;
                                        total.Add(pos.Abs());
                                        total.Add(-neg.Abs());
                                    }
                                    catch (Exception e)
                                    {
                                        PartCallFailed(provider.GetType().FullName + ".GetPotentialTorque", e);
                                    }

                                    break;
                                }
                        }

                    foreach (VesselStatePartModuleExtension vspme in VesselStatePartModuleExtensions)
                    {
                        if (_failedExtensions.Count > 0 && _failedExtensions.Contains(vspme))
                            continue;
                        try
                        {
                            vspme(pm);
                        }
                        catch (Exception e)
                        {
                            _failedExtensions.Add(vspme);
                            PartCallFailed(vspme.Method.DeclaringType?.FullName + "." + vspme.Method.Name, e);
                        }
                    }
                }

                foreach (ModuleEngines engine in _engines)
                {
                    einfo.AddNewEngine(engine, _gimbals, EngineWrappers, ref CoT, ref DoT, ref CoTWeightSum);
                    einfo.CheckUllageStatus(engine);
                }

                PureDragVector += partPureDrag;
                PureLiftVector += partPureLift;

                Vector3d partAeroForce = partPureDrag + partPureLift;

                var partDrag = Vector3d.Project(partAeroForce, -SurfaceVelocity);
                Vector3d partLift = partAeroForce - partDrag;

                double partCoLWeight = partLift.magnitude;

                if (p.rb != null && partCoLWeight > 0.01)
                {
                    CoLWeightSum += partCoLWeight;
                    CoL += ((Vector3d)p.rb.worldCenterOfMass + (Vector3d)(p.partTransform.rotation * p.CoLOffset)) * partCoLWeight;
                }
            }

            TorqueAvailable += Vector3d.Max(TorqueReactionWheel.Positive, TorqueReactionWheel.Negative);

            //torqueAvailable += Vector3d.Max(torqueRcs.positive, torqueRcs.negative);

            TorqueAvailable += Vector3d.Max(RCSTorqueAvailable.Positive, RCSTorqueAvailable.Negative);

            TorqueAvailable += Vector3d.Max(TorqueControlSurface.Positive, TorqueControlSurface.Negative);

            TorqueAvailable += Vector3d.Max(TorqueGimbal.Positive, TorqueGimbal.Negative);

            TorqueAvailable += Vector3d.Max(TorqueOthers.Positive, TorqueOthers.Negative);

            TorqueDifferentialThrottle = Vector3d.Max(einfo.TorqueDifferentialThrottle.Positive, einfo.TorqueDifferentialThrottle.Negative);
            TorqueDifferentialThrottle.y = 0;

            if (TorqueAvailable.sqrMagnitude > 0)
            {
                TorqueReactionSpeed = Vector3d.Max(torqueReactionSpeed6.Positive, torqueReactionSpeed6.Negative);
                TorqueReactionSpeed.Scale(TorqueAvailable.InvertNoNaN());

                TorqueWeightedExponentialResponseDelay = Vector3d.Max(torqueWeightedExponentialResponseDelay6.Positive, torqueWeightedExponentialResponseDelay6.Negative);
                TorqueWeightedLinearResponseDelay = Vector3d.Max(torqueWeightedLinearResponseDelay6.Positive, torqueWeightedLinearResponseDelay6.Negative);
                // XXX: this is a little bogus, but we should be underestimating the response time of the linear filter, but
                // we should be preserving the right gain margin and noise sensitivity.
                Vector3d torqueResponseDelay = TorqueWeightedExponentialResponseDelay + TorqueWeightedLinearResponseDelay;
                torqueResponseDelay.Scale(TorqueAvailable.InvertNoNaN());
                TorqueResponseSpeed = new Vector3(50, 50, 50) - torqueResponseDelay;
            }
            else
            {
                TorqueReactionSpeed = Vector3d.zero;
                TorqueResponseSpeed = new Vector3(50, 50, 50);
            }

            ThrustVectorMaxThrottle = einfo.ThrustMax;
            ThrustVectorMinThrottle = einfo.ThrustMin;
            ThrustVectorLastFrame = einfo.ThrustCurrent;

            if (CoTWeightSum > 0)
            {
                CoT /= CoTWeightSum;

                // Gimbals that turn the thrust through the CoM push the vessel along CoM - CoT, but that vector only has a
                // meaningful direction while the CoT is well behind the CoM: as the CoT nears the CoM (radial engines at CoM
                // height, or a CoM that moves down as the tanks drain) a small sideways offset turns it far off.  Adding the
                // direction of the summed thrust, scaled by ThrustAxisLength, keeps CoM - CoT when it is long and moves smoothly
                // to the thrust direction when it is short.
                // CoTWeightSum is the sum of the nozzles' max thrusts: when their vector sum keeps less than ThrustCancelRatio
                // of it, the thrusts nearly cancel out and the direction of the sum is noise.
                double thrustLength = einfo.ThrustMax.magnitude;
                if (thrustLength > ThrustCancelRatio * CoTWeightSum)
                {
                    Vector3d thrustDirection = einfo.ThrustMax / thrustLength;
                    ThrustForward = (CoM - CoT + ThrustAxisLength * thrustDirection).normalized;
                    // With the CoT ahead of the CoM (engines pulling from the front, or hot staging while the previous stage
                    // is still attached) CoM - CoT points backwards: the thrust direction is then the axis.
                    if (Vector3d.Dot(ThrustForward, thrustDirection) <= 0)
                        ThrustForward = thrustDirection;
                }
                else
                {
                    // engines whose thrusts (nearly) cancel out: no thrust direction, so keep the geometric axis
                    ThrustForward = (CoM - CoT).normalized;
                    if (Vector3d.Dot(ThrustForward, Forward) < 0)
                        ThrustForward = Forward;
                }
            }

            DoT = DoT.normalized;

            if (CoLWeightSum > 0)
                CoL /= CoLWeightSum;

            // The lift axis: perpendicular to the velocity and to the right axis of the control point, the frame of the angle of
            // attack and sideslip above. The cross product is cos(sideslip) long, so it is normalized; zero at 90 degrees of sideslip.
            Vector3d liftDir = -Vector3d.Cross(Vessel.ReferenceTransform.right, -SurfaceVelocity.normalized);
            double liftDirLength = liftDir.magnitude;
            liftDir = liftDirLength > 1e-9 ? liftDir / liftDirLength : Vector3d.zero;

            if (IsFARCorrectlyInitialized && !Vessel.packed && SurfaceVelocity != Vector3d.zero)
            {
                CalculateVesselAeroForcesWithCache(Vessel, out Vector3 farPrediction, SurfaceVelocity, AltitudeASL);
                Vector3d farForce = farPrediction + _stockSurfaceForce;

                Vector3d farDragVector = Vector3d.Dot(farForce, -SurfaceVelocity.normalized) * -SurfaceVelocity.normalized;
                DragForce = farDragVector.magnitude;
                DragAcceleration = farDragVector.magnitude / Mass;
                PureDragVector = farDragVector / Mass;
                PureDrag = DragAcceleration;

                Vector3d farLiftVector = Vector3d.Dot(farForce, liftDir) * liftDir;
                LiftForce = farLiftVector.magnitude;
                LiftAcceleration = farLiftVector.magnitude / Mass;
                PureLiftVector = farLiftVector / Mass;
                PureLift = LiftAcceleration;
            }
            else
            {
                Vector3d force = PureDragVector + PureLiftVector;

                PureDragVector /= Mass;
                PureLiftVector /= Mass;
                PureDrag = PureDragVector.magnitude;
                PureLift = PureLiftVector.magnitude;

                // Drag is the part (pureDrag + PureLift) applied opposite of the surface vel
                DragForce = Vector3d.Dot(force, -SurfaceVelocity.normalized);
                DragAcceleration = DragForce / Mass;
                // Lift is the part (pureDrag + PureLift) applied in the "Lift" direction
                LiftForce = Vector3d.Dot(force, liftDir);
                LiftAcceleration = LiftForce / Mass;
            }

            MaxEngineResponseTime = einfo.MaxResponseTime;
        }

        // The throttle stock gives an RCS nozzle for a full command on one axis alone (ModuleRCS.FixedUpdate): the cosine between
        // the nozzle's thrust and the way that rotation moves the nozzle, from the axis through the CoM, clamped to 0..1. A nozzle
        // that fires for one sign of the command fires for the other with the same cosine reversed, so the absolute value serves
        // both signs: the torque it gives goes to the side its sign says. With "full thrust" a nozzle at or above fullThrustMin
        // fires at 1. The position and direction are in the vessel's frame (pitch x, roll y, yaw z), relative to the CoM.
        private static double RCSRotationThrottle(ModuleRCS rcs, Vector3d position, Vector3d direction, int axis)
        {
            Vector3d lever = position;
            lever[axis] = 0;
            double distance = lever.magnitude;
            if (distance < 1e-5)
                return 0;

            Vector3d rotationAxis = Vector3d.zero;
            rotationAxis[axis] = 1;
            double throttle = Math.Min(Math.Abs(Vector3d.Dot(direction, Vector3d.Cross(rotationAxis, lever / distance))), 1);
            if (rcs.fullThrust && throttle >= rcs.fullThrustMin)
                throttle = 1;
            return throttle;
        }

        // The torque a full command on each axis gives through a gimbal (pitch x, roll y, yaw z, magnitudes, kN m), from the
        // deflection the gimbal takes for that command. Stock's ModuleGimbal.GetPotentialTorque adds the sines of the deflections on
        // the gimbal's own two axes and takes the whole distance to the CoM as the lever: on an engine whose gimbal axes are turned
        // from pitch and yaw (radial engines at 60 degrees) that is up to 41 % too much, more on roll. Here the force of each thrust
        // transform the gimbal moves is turned by the deflection, from the gimbal at rest, and the change of its moment about the CoM
        // is taken.
        //
        // Each figure is for that axis commanded alone. A gimbal's deflection is clamped on each of its own two axes, a square in the
        // gimbal's frame (ModuleGimbal.GimbalRotation), and roll is added into those same two axes on an engine off the roll axis.
        // Where the square is lined up with pitch and yaw, pitch and yaw together reach its corner and keep their torque; where it is
        // turned (an engine mounted at 60 degrees around a core), or roll is asked as well, the command is clipped and each axis
        // gets less: on a core with six radial engines, about 0.9 of it for pitch with yaw, 0.67 to 0.8 with all three axes.
        private static readonly Vector3[] _gimbalCommands = { Vector3.right, Vector3.up, Vector3.forward };

        private void GimbalTorque(ModuleGimbal gimbal, out Vector3 pos, out Vector3 neg)
        {
            pos = neg = Vector3.zero;
            if (gimbal.gimbalLock || !gimbal.moduleIsEnabled || gimbal.gimbalTransforms == null || gimbal.initRots == null)
                return;

            Transform reference = Vessel.ReferenceTransform;
            Vector3 com = Vessel.CurrentCoM;
            Vector3 localCoM = reference.InverseTransformPoint(com);
            Vector3 yAxis = gimbal.flipYZ ? Vector3.forward : Vector3.up;

            for (int i = 0; i < gimbal.gimbalTransforms.Count && i < gimbal.initRots.Count; i++)
            {
                Transform t = gimbal.gimbalTransforms[i];
                if (t == null)
                    continue;

                // the gimbal at rest, and the rotation that takes it from where it is now to rest
                Quaternion rest = (t.parent != null ? t.parent.rotation : Quaternion.identity) * gimbal.initRots[i];
                Quaternion toRest = rest * Quaternion.Inverse(t.rotation);

                for (int m = 0; m < gimbal.part.Modules.Count; m++)
                {
                    if (!(gimbal.part.Modules[m] is ModuleEngines engine) || engine.finalThrust <= 0)
                        continue;

                    for (int j = 0; j < engine.thrustTransforms.Count && j < engine.thrustTransformMultipliers.Count; j++)
                    {
                        Transform thrustTransform = engine.thrustTransforms[j];
                        if (thrustTransform == null || !thrustTransform.IsChildOf(t))
                            continue;

                        // KSP pushes along -forward of each thrust transform, at its position. The gimbal turns both about its
                        // pivot, so the line of the force always passes through the pivot: the lever is the pivot's, not the
                        // thrust transform's
                        float thrust = engine.finalThrust * engine.thrustTransformMultipliers[j];
                        Vector3 restForce = toRest * -thrustTransform.forward * thrust;
                        Vector3 arm = toRest * (thrustTransform.position - t.position);
                        Vector3 restMoment = Vector3.Cross(t.position + arm - com, restForce);

                        for (int axis = 0; axis < 3; axis++)
                        {
                            bool enabled = axis == 0 ? gimbal.enablePitch : axis == 1 ? gimbal.enableRoll : gimbal.enableYaw;
                            if (!enabled)
                                continue;

                            for (int sign = -1; sign <= 1; sign += 2)
                            {
                                Vector3 deflection = gimbal.GimbalRotation(t, sign * _gimbalCommands[axis], localCoM);
                                Quaternion turned = rest * Quaternion.AngleAxis(deflection.x, gimbal.xMult * Vector3.right) *
                                                    Quaternion.AngleAxis(deflection.y, gimbal.yMult * yAxis) * Quaternion.Inverse(rest);
                                Vector3 moment = Vector3.Cross(t.position + turned * arm - com, turned * restForce);
                                Vector3 torque = reference.InverseTransformDirection(moment - restMoment);
                                if (sign > 0)
                                    pos[axis] += Mathf.Abs(torque[axis]);
                                else
                                    neg[axis] += Mathf.Abs(torque[axis]);
                            }
                        }
                    }
                }
            }
        }

        // stock keeps these two fields of its control surfaces protected
        private static readonly Func<ModuleLiftingSurface, Transform> _baseTransform =
            FieldGetter<ModuleLiftingSurface, Transform>("baseTransform");

        private static readonly Func<ModuleControlSurface, float> _deflectionDirection =
            FieldGetter<ModuleControlSurface, float>("deflectionDirection");

        // compiled, so that reading a number doesn't box it as FieldInfo.GetValue does
        internal static Func<TOwner, TValue> FieldGetter<TOwner, TValue>(string name)
        {
            FieldInfo field  = typeof(TOwner).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            var       getter = new DynamicMethod("get_" + name, typeof(TValue), new[] { typeof(TOwner) }, typeof(TOwner), true);

            ILGenerator il = getter.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldfld, field);
            il.Emit(OpCodes.Ret);
            return (Func<TOwner, TValue>)getter.CreateDelegate(typeof(Func<TOwner, TValue>));
        }

        // The torque a full command on each axis gives through a control surface (pitch x, roll y, yaw z, magnitudes, kN m), each
        // axis commanded alone: the moment about the CoM at the angle the surface takes for that command, less the moment at the
        // angle it has with no command. Stock's ModuleControlSurface.GetPotentialTorque multiplies each axis of the torque by the
        // lever on that same axis, which gives kN m² and zero for an elevator on the centreline or a rudder on the axis.
        //
        // A surface that pushes against the command (a negative authority limiter) counts as zero.
        private void ControlSurfaceTorque(ModuleControlSurface surface, out Vector3 pos, out Vector3 neg)
        {
            // a rotor blade turns with its rotor and has a rule of its own: stock's two signed torques, the second one reversed as
            // the caller reverses it back
            if (surface.displaceVelocity)
            {
                surface.GetPotentialTorque(out pos, out neg);
                neg = -neg;
                return;
            }

            pos = neg = Vector3.zero;
            if (surface.part.ShieldedFromAirstream || surface.part.Rigidbody == null)
                return;

            // GetLiftVector and GetDragVector write these two, which the part's window shows
            float liftScalar = surface.liftScalar;
            float dragScalar = surface.dragScalar;

            Transform reference  = Vessel.ReferenceTransform;
            float     restAngle  = ControlSurfaceAngle(surface, Vector3.zero);
            Vector3   restMoment = MovingSurfaceMoment(surface, restAngle);

            for (int axis = 0; axis < 3; axis++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 command = Vector3.zero;
                    command[axis] = sign;

                    float angle = ControlSurfaceAngle(surface, command);
                    // ReSharper disable once CompareOfFloatsByEqualityOperator
                    if (angle == restAngle)
                        continue;

                    Vector3 torque = reference.InverseTransformDirection(MovingSurfaceMoment(surface, angle) - restMoment);

                    // a positive command asks for a torque about the minus axis
                    float helpful = Mathf.Max(-sign * torque[axis], 0);
                    if (sign > 0)
                        pos[axis] = helpful;
                    else
                        neg[axis] = helpful;
                }
            }

            surface.liftScalar = liftScalar;
            surface.dragScalar = dragScalar;
        }

        // The angle (deg) stock turns a control surface to for a command (pitch x, roll y, yaw z), once its actuator has arrived:
        // ModuleControlSurface.FixedCtrlSurfaceUpdate
        private float ControlSurfaceAngle(ModuleControlSurface surface, Vector3 command)
        {
            if (surface is ModuleAeroSurface airbrake)
                return AirbrakeAngle(airbrake, command);

            Transform reference = Vessel.ReferenceTransform;
            Transform hinge     = _baseTransform(surface);
            Vector3   com       = hinge.InverseTransformPoint(Vessel.CurrentCoM);

            var   pitchYaw = new Vector3(surface.ignorePitch ? 0 : command.x, 0, surface.ignoreYaw ? 0 : command.z);
            float share    = Vector3.Dot(reference.rotation * pitchYaw, hinge.right);
            if (com.y < 0)
                share = -share;

            if (!surface.ignoreRoll)
            {
                var     comAcross = new Vector3(com.x, 0, com.z);
                Vector3 nose      = Quaternion.Inverse(hinge.rotation) * reference.up;
                float   sideways  = 0.5f - 0.5f * Mathf.Abs(Vector3.Dot(comAcross.normalized, nose));
                float   facing    = Mathf.Sign(Vector3.Dot(hinge.up, reference.up));
                share -= com.x * sideways * facing * command.y * Mathf.Sign(surface.ctrlSurfaceRange);
            }

            float direction = _deflectionDirection(surface);
            float angle     = direction * Mathf.Clamp(share, -1, 1) * surface.ctrlSurfaceRange * surface.authorityLimiter * 0.01f;

            // currentDeployAngle keeps its last value once the surface is retracted
            if (surface.deploy)
                angle += surface.currentDeployAngle;

            float limit = 1.5f * surface.ctrlSurfaceRange;
            return direction * Mathf.Clamp(angle, -limit, limit);
        }

        // The same for an airbrake, which opens one way only and takes no roll: ModuleAeroSurface.CtrlSurfaceUpdate
        private float AirbrakeAngle(ModuleAeroSurface airbrake, Vector3 command)
        {
            Transform reference = Vessel.ReferenceTransform;
            Transform hinge     = _baseTransform(airbrake);
            Vector3   nose      = reference.up;

            var     pitchYaw  = new Vector3(airbrake.ignorePitch ? 0 : command.x, 0, airbrake.ignoreYaw ? 0 : command.z);
            Vector3 comAcross = Vector3.ProjectOnPlane(Vessel.CurrentCoM - hinge.position, nose);
            Vector3 helps     = Vector3.Cross(Vector3.Project(hinge.up, -nose), comAcross);
            float   share     = Mathf.Clamp01(Vector3.Dot(reference.rotation * pitchYaw, helps));

            float angle = share * airbrake.ctrlSurfaceRange * airbrake.aeroAuthorityLimiter * 0.01f;
            if (airbrake.deploy)
                angle += airbrake.deployInvert ? -airbrake.aeroDeployAngle : airbrake.aeroDeployAngle;

            float limit = 1.5f * airbrake.ctrlSurfaceRange;
            return Mathf.Clamp(angle, -limit, limit);
        }

        // The moment about the CoM (kN m, world axes) of the lift and drag on the moving share of a control surface turned to this
        // angle: ModuleControlSurface.FixedUpdate. The fixed share doesn't change with the command.
        private Vector3 MovingSurfaceMoment(ModuleControlSurface surface, float angle)
        {
            Part      p     = surface.part;
            Transform hinge = _baseTransform(surface);
            Vector3   com   = Vessel.CurrentCoM;
            float     mach  = (float)p.machNumber;

            double inAir   = p.dynamicPressurekPa * (1 - p.submergedPortion);
            double inWater = p.submergedDynamicPressurekPa * p.submergedPortion;

            Vector3 velocity = p.Rigidbody.GetPointVelocity(hinge.position) + Krakensbane.GetFrameVelocityV3f();
            surface.SetupCoefficients(velocity, out Vector3 airflow, out Vector3 normal, out float _, out float _);
            normal = Quaternion.AngleAxis(angle, hinge.right) * normal;

            // once the surface is turned stock takes the sine's size, on one-sided surfaces too
            float sine = Vector3.Dot(airflow, normal);
            float size = Mathf.Abs(sine);

            double  liftPressure = 1000 * (inAir + inWater * p.submergedLiftScalar);
            Vector3 lift         = surface.GetLiftVector(normal, sine, size, liftPressure, mach) * surface.ctrlSurfaceArea;
            Vector3 moment       = Vector3.Cross(p.partTransform.TransformPoint(p.CoLOffset) - com, lift);

            if (surface.useInternalDragModel)
            {
                double  dragPressure = 1000 * (inAir + inWater * p.submergedDragScalar);
                Vector3 drag         = surface.GetDragVector(airflow, size, dragPressure, mach) * surface.ctrlSurfaceArea;
                moment += Vector3.Cross(p.partTransform.TransformPoint(p.CoPOffset) - com, drag);
            }

            return moment;
        }

        [GeneralInfoItem("#MechJeb_Torque", InfoItem.Category.Vessel, showInEditor = true)] //Torque
        public void TorqueCompare() { }

        private void UpdateResourceRequirements(EngineInfo einfo, IntakeInfo iinfo)
        {
            // Convert the resource information from the einfo and iinfo format
            // to the more useful ResourceInfo format.
            ResourceInfo.Release(Resources.Values);
            Resources.Clear();
            foreach (KeyValuePair<int, EngineInfo.FuelRequirement> info in einfo.ResourceRequired)
            {
                int id = info.Key;
                EngineInfo.FuelRequirement req = info.Value;
                Resources[id] = ResourceInfo.Borrow(
                    PartResourceLibrary.Instance.GetDefinition(id),
                    req.RequiredLastFrame,
                    req.RequiredAtMaxThrottle,
                    iinfo.GetIntakes(id),
                    Vessel);
            }

            int intakeAirId = PartResourceLibrary.Instance.GetDefinition("IntakeAir").id;
            IntakeAir = 0;
            IntakeAirNeeded = 0;
            IntakeAirAtMax = 0;
            IntakeAirAllIntakes = 0;
            if (Resources.ContainsKey(intakeAirId))
            {
                IntakeAir = Resources[intakeAirId].IntakeProvided;
                IntakeAirAllIntakes = Resources[intakeAirId].IntakeAvailable;
                IntakeAirNeeded = Resources[intakeAirId].Required;
                IntakeAirAtMax = Resources[intakeAirId].RequiredAtMaxThrottle;
            }

            // after AnalyzeParts, as an engine's part can come before its intakes' parts
            ThrottledEngineWithoutIntakeLit = false;
            foreach (EngineWrapper wrapper in EngineWrappers)
            {
                ModuleEngines engine = wrapper.Engine;
                if (engine.throttleLocked || engine.flameout || UsesIntake(engine, iinfo))
                    continue;

                ThrottledEngineWithoutIntakeLit = true;
                break;
            }
        }

        private static bool UsesIntake(ModuleEngines engine, IntakeInfo iinfo)
        {
            foreach (Propellant propellant in engine.propellants)
            {
                if (iinfo.GetIntakes(propellant.id).Count > 0)
                    return true;
            }

            return false;
        }

        // Decide whether to control the RCS thrusters from the main throttle
        private void ToggleRCSThrust()
        {
            if (ThrustVectorMaxThrottle.magnitude == 0 && Vessel.ActionGroups[KSPActionGroup.RCS])
            {
                RCSThrust = true;
                // RCSThrustAvailable is indexed by the direction of the force on the vessel: the main throttle pushes it forward (Up),
                // with the nozzles that point back
                ThrustVectorMaxThrottle += Forward * RCSThrustAvailable.Up;
            }
            else
            {
                RCSThrust = false;
            }
        }

        private void UpdateMoIAndAngularMom()
        {
            MoI = MomentOfInertia();
            AngularMomentum = Vector3d.Scale(MoI, Vessel.angularVelocityD);
        }

        // The moment of inertia about each axis of the vessel through its CoM (pitch x, roll y, yaw z, t m²): each part's own, plus
        // its mass times the square of its distance to the axis. Stock's Vessel.MOI takes that distance from the part's origin and
        // not from its centre of mass, so it is up to a quarter off on craft with offset parts, and in time warp it is zero on a
        // vessel that doesn't rotate.
        private Vector3d MomentOfInertia()
        {
            Quaternion vesselRotation = Vessel.ReferenceTransform.rotation;
            Quaternion toVessel       = Quaternion.Inverse(vesselRotation);
            Vector3d   total          = Vector3d.zero;

            foreach (Part p in Vessel.parts)
            {
                Rigidbody rb = p.rb;
                if (rb == null)
                    continue;

                Vector3    place       = toVessel * (Vector3)(rb.worldCenterOfMass - CoM);
                Quaternion toPrincipal = Quaternion.Inverse(p.transform.rotation * rb.inertiaTensorRotation) * vesselRotation;

                for (int axis = 0; axis < 3; axis++)
                {
                    Vector3 vesselAxis = Vector3.zero;
                    vesselAxis[axis] = 1;

                    Vector3 axisInPart      = toPrincipal * vesselAxis;
                    float   own             = Vector3.Dot(Vector3.Scale(rb.inertiaTensor, axisInPart), axisInPart);
                    float   distanceSquared = place.sqrMagnitude - place[axis] * place[axis];
                    total[axis] += own + rb.mass * distanceSquared;
                }
            }

            return total;
        }

        [ValueInfoItem("#MechJeb_TerminalVelocity", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s")] //Terminal velocity
        public double TerminalVelocity()
        {
            if (IsFARCorrectlyInitialized)
                return FARVesselTermVelEst.Call(Vessel);

            if (AltitudeASL > MainBody.RealMaxAtmosphereAltitude())
                return double.PositiveInfinity;

            return Math.Sqrt(2000 * Mass * LocalGravity / (AreaDrag * Vessel.atmDensity));
        }

        public double ThrustAccel(double throttle) => (1.0 - throttle) * MinThrustAcceleration + throttle * MaxThrustAcceleration;

        public double HeadingFromDirection(Vector3d dir) =>
            Clamp360(UtilMath.Rad2Deg * Math.Atan2(Vector3d.Dot(dir, East), Vector3d.Dot(dir, North)));

        private double ComputeVesselBottomAltitude()
        {
            if (Vessel == null || Vessel.rootPart.rb == null) return 0;
            double ret = AltitudeTrue;
            foreach (Part p in Vessel.parts)
            {
                if (p.collider == null) continue;

                /*Vector3d bottomPoint = p.collider.ClosestPointOnBounds(vesselmainBody.position);
                    double partBottomAlt = vesselmainBody.GetAltitude(bottomPoint) - surfaceAltitudeASL;
                    _altitudeBottom = Math.Max(0, Math.Min(_altitudeBottom, partBottomAlt));*/
                Bounds bounds = p.collider.bounds;
                Vector3 extents = bounds.extents;
                float partRadius = Mathf.Max(extents[0], Mathf.Max(extents[1], extents[2]));
                double partAltitudeBottom = Vessel.mainBody.GetAltitude(bounds.center) - partRadius - SurfaceAltitudeASL;
                partAltitudeBottom = Math.Max(0, partAltitudeBottom);
                if (partAltitudeBottom < ret)
                    ret = partAltitudeBottom;
            }

            return ret;
        }

        // Used during the vesselState constructor; distilled to other
        // variables later.
        public class EngineInfo
        {
            private readonly List<KeyValuePair<Transform, Quaternion>> _rotSave = new List<KeyValuePair<Transform, Quaternion>>();

            // the engine wrappers, reused every tick instead of one new wrapper per ignited engine
            private readonly List<EngineWrapper> _wrapperPool = new List<EngineWrapper>();

            public readonly Dictionary<int, FuelRequirement> ResourceRequired = new Dictionary<int, FuelRequirement>();

            public readonly Vector6 TorqueDifferentialThrottle = new Vector6();
            private float _atmP0; // pressure now
            private float _atmP1; // pressure after one timestep
            private float _atmDensityIsp; // the density as the engines' atmCurveIsp reads it
            private float _mach;

            private Vector3d _com;

            // lowestUllage is always VeryStable without RealFuels installed
            // Don't wait for Update, set it now so we don't invite a race condition.
            public double LowestUllage = 1.0;
            public double MaxResponseTime;
            public double MaxTempRatio;
            public Vector3d ThrustCurrent; // thrust at throttle achieved last frame
            public Vector3d ThrustMax; // thrust at full throttle
            public Vector3d ThrustMin; // thrust at zero throttle

            public void Update(Vector3d c, Vessel vessel)
            {
                ThrustCurrent = Vector3d.zero;
                ThrustMax = Vector3d.zero;
                ThrustMin = Vector3d.zero;
                MaxResponseTime = 0;
                MaxTempRatio = 0;

                TorqueDifferentialThrottle.Reset();

                ResourceRequired.Clear();

                LowestUllage = 1.0;

                _com = c;

                _atmP0 = (float)(vessel.staticPressurekPa * PhysicsGlobals.KpaToAtmospheres);
                float alt1 = (float)(vessel.altitude + TimeWarp.fixedDeltaTime * vessel.verticalSpeed);
                _atmP1 = (float)(FlightGlobals.getStaticPressure(alt1, vessel.mainBody) * PhysicsGlobals.KpaToAtmospheres);
                // as ModuleEngines.RequiredPropellantMass: the density over 1.225 kg/m³
                _atmDensityIsp = (float)(vessel.atmDensity * 40.0 / 49.0);
                _mach = (float)vessel.mach;
            }

            // the wrappers this tick did not use go: they must not keep a staged engine's module alive
            public void TrimWrappers(int used)
            {
                if (_wrapperPool.Count > used)
                    _wrapperPool.RemoveRange(used, _wrapperPool.Count - used);
            }

            public void CheckUllageStatus(ModuleEngines e)
            {
                if (!IsRealFuelsCorrectlyInitialized)
                    return;

                // we report stable ullage for an unstable engine which is throttled up, so we let RF kill it
                // instead of having MJ throttle it down.
                if (e.getFlameoutState || !e.EngineIgnited || !e.isEnabled || e.requestedThrottle > 0.0F)
                    return;

                if (!RFModuleEnginesRFType.IsInstance(e))
                    return;

                bool ullage = RFullageField.GetValue<bool>(e);
                if (!ullage)
                    return;

                /* ullage is 'stable' if the engine has no ignitions left */
                int ignitions = RFignitionsField.GetValue<int>(e);

                /* -1 => infinite ignitions;  0 => no ignitions left;  1+ => ignitions remaining */
                if (ignitions == 0)
                    return;

                // finally we have an ignitable engine (that isn't already ignited), so check its propellant status

                // need to call RFullageSet to get the UllageSet then call GetUllageStability on that.
                object ullageSet = RFullageSetField.GetValue<object>(e);

                double propellantStability = (double)RFGetUllageStabilityMethod.Invoke(ullageSet, Array.Empty<object>());

                if (propellantStability < LowestUllage)
                    LowestUllage = propellantStability;
            }

            public void AddNewEngine(ModuleEngines e, List<ModuleGimbal> gimbals, List<EngineWrapper> enginesWrappers, ref Vector3d cot, ref Vector3d dot,
                ref double coTWeightSum)
            {
                // FIXME: shouldn't we gather statistics on unignited engines???
                if (!e.EngineIgnited || !e.isEnabled)
                    return;

                // Compute the resource requirement at full thrust.
                //   mdot = maxthrust / (Isp * g0) in tonnes per second
                //   udot = mdot / mixdensity in units per second of propellant per ratio unit
                //   udot * ratio_i : units per second of propellant i
                // Choose the worse Isp between now and after one timestep.
                float isp0 = e.atmosphereCurve.Evaluate(_atmP0);
                float isp1 = e.atmosphereCurve.Evaluate(_atmP1);
                float isp = Mathf.Min(isp0, isp1);

                foreach (Propellant propellant in e.propellants)
                {
                    // maxFuelFlow is in tonnes per second: units per second need the mixture density (as the comment above says)
                    double maxreq = e.maxFuelFlow * e.multFlow * e.mixtureDensityRecip * propellant.ratio;
                    AddResource(propellant.id, propellant.currentRequirement, maxreq);
                }

                if (!e.isOperational) return;

                MaxTempRatio = Math.Max(MaxTempRatio, e.part.temperature / e.part.maxTemp);

                float thrustLimiter = e.thrustPercentage / 100f;

                // multFlow and multIsp are 1 in stock; mods (TestFlight's failures) lower them, and stock applies them
                double ispMult = e.multIsp;
                if (e.useAtmCurveIsp)
                    ispMult *= e.atmCurveIsp.Evaluate(_atmDensityIsp);
                if (e.useVelCurveIsp)
                    ispMult *= e.velCurveIsp.Evaluate(_mach);

                // The thrust at a fuel flow, with the Isp multipliers of ModuleEngines.RequiredPropellantMass (and RealFuels'
                // solver): the density and Mach curves above, and the throttle curve, read at the flow's fraction of the max
                // flow.  The throttle curve is 1 at full flow in the configs that use it, and lowers the Isp at low flow.
                double ThrustAtFlow(double flow)
                {
                    double thrust = flow * e.flowMultiplier * e.multFlow * isp * ispMult * e.g;
                    if (e.useThrottleIspCurve && e.maxFuelFlow > 0)
                    {
                        float fraction = (float)(flow / e.maxFuelFlow);
                        // the worse of now and after one timestep, as for the Isp
                        thrust *= Math.Min(e.GetThrottlingMult(_atmP0, fraction), e.GetThrottlingMult(_atmP1, fraction));
                    }

                    return thrust;
                }

                double maxThrust = ThrustAtFlow(e.maxFuelFlow);
                double minThrust = ThrustAtFlow(e.minFuelFlow);

                // RealFuels engines reports as operational even when they are shutdown
                // REMOVED: this definitively screws up the 1kN thruster in RO/RF and sets minThrust/maxThrust
                // to zero when the engine is just throttled down -- which screws up suicide burn calcs, etc.
                // if (e.finalThrust == 0f && minThrust > 0f)
                //    minThrust = maxThrust = 0;

                //MechJebCore.print(maxThrust.ToString("F2") + " " + minThrust.ToString("F2") + " " + e.minFuelFlow.ToString("F2") + " " + e.maxFuelFlow.ToString("F2") + " " + e.flowMultiplier.ToString("F2") + " " + Isp.ToString("F2") + " " + thrustLimiter.ToString("F3"));

                double eMaxThrust = ThrustAtFlow(e.minFuelFlow + (e.maxFuelFlow - e.minFuelFlow) * thrustLimiter);
                double eMinThrust = e.throttleLocked ? eMaxThrust : minThrust;
                double eCurrentThrust = e.finalThrust;

                _rotSave.Clear();

                // Used for Diff Throttle
                Vector3d constantForce = Vector3d.zero;
                Vector3d maxVariableForce = Vector3d.zero;
                Vector3d constantTorque = Vector3d.zero;
                Vector3d maxVariableTorque = Vector3d.zero;
                double currentMaxThrust = maxThrust;
                double currentMinThrust = minThrust;

                if (e.throttleLocked)
                {
                    currentMaxThrust *= thrustLimiter;
                    currentMinThrust = currentMaxThrust;
                }

                try
                {
                    // Reset gimbals to default rotation
                    foreach (ModuleGimbal gimbal in gimbals)
                    {
                        if (gimbal.gimbalLock)
                            continue;

                        for (int i = 0; i < gimbal.gimbalTransforms.Count; i++)
                        {
                            Transform gimbalTransform = gimbal.gimbalTransforms[i];
                            // a part's mesh switcher can destroy the transforms of the engines it turns off
                            if (gimbalTransform == null)
                                continue;

                            _rotSave.Add(new KeyValuePair<Transform, Quaternion>(gimbalTransform, gimbalTransform.localRotation));
                            gimbalTransform.localRotation = gimbal.initRots[i];
                        }
                    }

                    for (int i = 0; i < e.thrustTransforms.Count; i++)
                    {
                        Transform transform = e.thrustTransforms[i];
                        // The rotation makes a +z vector point in the direction that molecules are ejected
                        // from the engine.  The resulting thrust force is in the opposite direction.
                        Vector3d thrustDirectionVector = -transform.forward;

                        float thrustTransformMultiplier = e.thrustTransformMultipliers[i];
                        double tCurrentThrust = eCurrentThrust * thrustTransformMultiplier;
                        double tMaxThrust = eMaxThrust * thrustTransformMultiplier;

                        ThrustCurrent += tCurrentThrust * thrustDirectionVector;
                        ThrustMax += tMaxThrust * thrustDirectionVector;
                        ThrustMin += eMinThrust * thrustDirectionVector * thrustTransformMultiplier;

                        // CoT (and hence ThrustForward, the neutral trim axis) is weighted by max thrust, not
                        // current thrust, so the axis is a fixed property of the airframe, otherwise e.g. diff throttle
                        // would wind up pushing its own setpoint around.  Do not design rockets which have a neutral
                        // trim axis that is significantly different at minthrottle than maxthrottle.
                        cot += tMaxThrust * (Vector3d)transform.position;
                        // DoT is the direction of the exhaust of the current thrust (opposite the force) with the gimbals at
                        // rest, not as they are deflected now.
                        dot -= tCurrentThrust * thrustDirectionVector;
                        coTWeightSum += tMaxThrust;

                        Quaternion inverseVesselRot = e.part.vessel.ReferenceTransform.rotation.Inverse();
                        Vector3d thrustDir = inverseVesselRot * thrustDirectionVector;
                        Vector3d pos = inverseVesselRot * (transform.position - _com);

                        maxVariableForce += (currentMaxThrust - currentMinThrust) * thrustDir * thrustTransformMultiplier;
                        constantForce += currentMinThrust * thrustDir * thrustTransformMultiplier;
                        maxVariableTorque += (currentMaxThrust - currentMinThrust) * thrustTransformMultiplier * Vector3d.Cross(pos, thrustDir);
                        constantTorque += currentMinThrust * thrustTransformMultiplier * Vector3d.Cross(pos, thrustDir);

                        if (!e.throttleLocked)
                        {
                            TorqueDifferentialThrottle.Add(Vector3d.Cross(pos, thrustDir) * (float)(maxThrust - minThrust) * thrustTransformMultiplier);
                        }
                    }

                    // enginesWrappers is emptied each tick and filled only here: its count indexes the pool
                    int index = enginesWrappers.Count;
                    if (index == _wrapperPool.Count)
                        _wrapperPool.Add(new EngineWrapper(e, maxVariableForce, constantTorque, maxVariableTorque));
                    else
                        _wrapperPool[index].Set(e, maxVariableForce, constantTorque, maxVariableTorque);
                    enginesWrappers.Add(_wrapperPool[index]);
                }
                finally
                {
                    // Restore gimbals rotation, in reverse in case two gimbals share a transform
                    for (int i = _rotSave.Count - 1; i >= 0; i--)
                        _rotSave[i].Key.localRotation = _rotSave[i].Value;
                    _rotSave.Clear();
                }

                if (e.useEngineResponseTime)
                {
                    double responseTime = 1.0 / Math.Min(e.engineAccelerationSpeed, e.engineDecelerationSpeed);
                    if (responseTime > MaxResponseTime) MaxResponseTime = responseTime;
                }
            }

            private void AddResource(int id, double current /* u/sec */, double max /* u/sec */)
            {
                FuelRequirement req;
                if (ResourceRequired.TryGetValue(id, out FuelRequirement value))
                {
                    req = value;
                }
                else
                {
                    req = new FuelRequirement();
                    ResourceRequired[id] = req;
                }

                req.RequiredLastFrame += current;
                req.RequiredAtMaxThrottle += max;
                ResourceRequired[id] = req; // a struct: req is a copy
            }

            public struct FuelRequirement
            {
                public double RequiredLastFrame;
                public double RequiredAtMaxThrottle;
            }
        }

        // Used during the vesselState constructor; distilled to other variables later.
        private class IntakeInfo
        {
            private static readonly List<ModuleResourceIntake> _empty = new List<ModuleResourceIntake>();
            private readonly Dictionary<int, List<ModuleResourceIntake>> _allIntakes = new Dictionary<int, List<ModuleResourceIntake>>();

            public void Update()
            {
                foreach (List<ModuleResourceIntake> intakes in _allIntakes.Values)
                {
                    ListPool<ModuleResourceIntake>.Instance.Release(intakes);
                }

                _allIntakes.Clear();
            }

            public void AddIntake(ModuleResourceIntake intake)
            {
                // TODO: figure out how much airflow we have, how much we could have,
                // drag, etc etc.
                List<ModuleResourceIntake> thelist;
                int id = PartResourceLibrary.Instance.GetDefinition(intake.resourceName).id;
                if (_allIntakes.TryGetValue(id, out List<ModuleResourceIntake> allIntake))
                {
                    thelist = allIntake;
                }
                else
                {
                    thelist = ListPool<ModuleResourceIntake>.Instance.Borrow();
                    _allIntakes[id] = thelist;
                }

                thelist.Add(intake);
            }

            public List<ModuleResourceIntake> GetIntakes(int id) => _allIntakes.TryGetValue(id, out List<ModuleResourceIntake> intakes) ? intakes : _empty;
        }

        // Stored.
        public sealed class ResourceInfo
        {
            private static readonly Pool<ResourceInfo> _pool = new Pool<ResourceInfo>(Create, Reset);

            public readonly List<IntakeData> Intakes = new List<IntakeData>();
            public double IntakeAvailable; // kg/s

            // We use kg/s rather than the more common T/s because these numbers tend to be small.
            // One debate I've had is whether to use mass/s or unit/s.  Dunno...

            public double Required; // kg/s
            public double RequiredAtMaxThrottle; // kg/s

            private ResourceInfo()
            {
            }

            public double IntakeProvided
            {
                // kg/s for currently-open intakes
                get
                {
                    double sum = 0;
                    foreach (IntakeData intakeData in Intakes)
                    {
                        if (intakeData.Intake.intakeEnabled)
                            sum += intakeData.PredictedMassFlow;
                    }

                    return sum;
                }
            }

            public static int PoolSize => _pool.Size;

            private static ResourceInfo Create() => new ResourceInfo();

            public void Release() => _pool.Release(this);

            public static void Release(Dictionary<int, ResourceInfo>.ValueCollection objList)
            {
                foreach (ResourceInfo resourceInfo in objList)
                {
                    resourceInfo.Release();
                }
            }

            private static void Reset(ResourceInfo obj)
            {
                obj.Required = 0;
                obj.RequiredAtMaxThrottle = 0;
                obj.IntakeAvailable = 0;
                obj.Intakes.Clear();
            }

            public static ResourceInfo Borrow(PartResourceDefinition r, double req /* u per deltaT */, double atMax /* u per s */,
                List<ModuleResourceIntake> modules, Vessel vessel)
            {
                ResourceInfo resourceInfo = _pool.Borrow();
                resourceInfo.Init(r, req /* u per deltaT */, atMax /* u per s */, modules, vessel);
                return resourceInfo;
            }

            private void Init(PartResourceDefinition r, double req /* u per deltaT */, double atMax /* u per s */, List<ModuleResourceIntake> modules,
                Vessel vessel)
            {
                double density = r.density * 1000; // kg per unit (density is in T per unit)
                float dT = TimeWarp.fixedDeltaTime;
                Required = req * density / dT;
                RequiredAtMaxThrottle = atMax * density;

                // For each intake, we want to know the min of what will (or can) be provided either now or at the end of the timestep.
                // 0 means now, 1 means next timestep
                Vector3d v0 = vessel.srf_velocity;
                Vector3d v1 = v0 + dT * vessel.acceleration;
                Vector3d v0Unit = v0.normalized;
                Vector3d v1Unit = v1.normalized;
                double v0Mag = v0.magnitude;
                double v1Mag = v1.magnitude;

                float alt1 = (float)(vessel.altitude + dT * vessel.verticalSpeed);

                double staticPressure1 = vessel.staticPressurekPa;
                double staticPressure2 = FlightGlobals.getStaticPressure(alt1, vessel.mainBody);

                // As with thrust, here too we should get the static pressure at the intake, not at the center of mass.
                double atmDensity0 = FlightGlobals.getAtmDensity(staticPressure1, vessel.atmosphericTemperature, vessel.mainBody);

                // match vessel.atmosphericTemperature, which the FlightIntegrator computes as GetFullTemperature(altitude, offset).  the
                // latitude/sun offset barely changes over one timestep, so reuse the integrator's.  (don't use GetFullTemperature(Vector3d),
                // in stock it returns only the offset, not the temperature.)
                FlightIntegrator fi = vessel.FindVesselModuleImplementing<FlightIntegrator>();
                double tempOffset = fi != null ? fi.atmosphereTemperatureOffset : 0;
                double temperature1 = vessel.mainBody.atmosphere ? vessel.mainBody.GetFullTemperature(alt1, tempOffset) : 0;
                double atmDensity1 = FlightGlobals.getAtmDensity(staticPressure2, temperature1, vessel.mainBody);

                double v0SpeedOfSound = vessel.mainBody.GetSpeedOfSound(staticPressure1, atmDensity0);
                double v1SpeedOfSound = vessel.mainBody.GetSpeedOfSound(staticPressure2, atmDensity1);

                float v0Mach = v0SpeedOfSound > 0 ? (float)(v0.magnitude / v0SpeedOfSound) : 0;
                float v1Mach = v1SpeedOfSound > 0 ? (float)(v1.magnitude / v1SpeedOfSound) : 0;

                Intakes.Clear();
                foreach (ModuleResourceIntake intake in modules)
                {
                    Transform intakeTransform = intake.intakeTransform;
                    if (intakeTransform == null)
                        continue;
                    Vector3d intakeFwd0 = intakeTransform.forward; // TODO : replace with the new public field
                    Vector3d intakeFwd1;
                    {
                        // Rotate the intake by the angular velocity for one timestep, in case the ship is spinning.
                        // Going through the Unity vector classes is about as many lines as hammering it out by hand.
                        Vector3 rot = dT * vessel.angularVelocity;
                        intakeFwd1 = Quaternion.AngleAxis(Mathf.Rad2Deg * rot.magnitude, rot) * intakeFwd0;
                        /*Vector3d cos;
                        Vector3d sin;
                        for(int i = 0; i < 3; ++i) {
                            cos[i] = Math.Cos (rot[i]);
                            sin[i] = Math.Sin (rot[i]);
                        }
                        intakeFwd1[0]
                            = intakeFwd0[0] * cos[1] * cos[2]
                            + intakeFwd0[1] * (sin[0]*sin[1]*cos[2] - cos[0]*sin[2])
                            + intakeFwd0[2] * (sin[0]*sin[2] + cos[0]*sin[1]);

                        intakeFwd1[1]
                            = intakeFwd0[0] * cos[1] * sin[2]
                            + intakeFwd0[1] * (cos[0]*cos[1] + sin[0]*sin[1]*sin[2])
                            + intakeFwd0[2] * (cos[0]*sin[1]*sin[2] - sin[0]*cos[2]);

                        intakeFwd1[2]
                            = intakeFwd0[0] * (-sin[1])
                            + intakeFwd0[1] * sin[0] * cos[1]
                            + intakeFwd0[2] * cos[0] * cos[1];*/
                    }

                    double mass0 = MassProvided(v0Mag, v0Unit, atmDensity0, staticPressure1, v0Mach, intake, intakeFwd0);
                    double mass1 = MassProvided(v1Mag, v1Unit, atmDensity1, staticPressure2, v1Mach, intake, intakeFwd1);
                    double mass = Math.Min(mass0, mass1);

                    // Also, we can't have more airflow than what fits in the resource tank of the intake part.
                    // indexed: foreach over a PartResourceList boxes its enumerator
                    double capacity = 0;
                    PartResourceList tanks = intake.part.Resources;
                    for (int t = 0; t < tanks.Count; t++)
                    {
                        PartResource tank = tanks[t];
                        if (tank.info.id == r.id)
                            capacity += tank.maxAmount; // units per timestep
                    }

                    capacity = capacity * density / dT; // convert to kg/s
                    mass = Math.Min(mass, capacity);

                    IntakeAvailable += mass;
                    Intakes.Add(new IntakeData(intake, mass));
                }
            }

            // Return the number of kg of resource provided per second under certain conditions.
            // We use kg since the numbers are typically small.
            private double MassProvided(double vesselSpeed, Vector3d normVesselSpeed, double atmDensity, double staticPressure, float mach,
                ModuleResourceIntake intake, Vector3d intakeFwd)
            {
                if ((intake.checkForOxygen && !intake.part.vessel.mainBody.atmosphereContainsOxygen) ||
                    staticPressure < intake.kPaThreshold) // TODO : add the new test (the bool and maybe the attach node ?)
                {
                    return 0;
                }

                // This is adapted from code shared by Amram at:
                // http://forum.kerbalspaceprogram.com/showthread.php?34288-Maching-Bird-Challeng?p=440505
                // Seems to be accurate for 0.18.2 anyway.
                double intakeSpeed = intake.intakeSpeed; // airspeed when the intake isn't moving

                double aoa = Vector3d.Dot(normVesselSpeed, intakeFwd);
                if (aoa < 0) { aoa = 0; }
                else if (aoa > 1) { aoa = 1; }

                double finalSpeed = intakeSpeed + aoa * vesselSpeed;

                double airVolume = finalSpeed * intake.area * intake.unitScalar * intake.machCurve.Evaluate(mach);
                double airmass = atmDensity * airVolume; // tonnes per second

                // TODO: limit by the amount the intake can store
                return airmass * 1000;
            }

            public struct IntakeData
            {
                public IntakeData(ModuleResourceIntake intake, double predictedMassFlow)
                {
                    Intake = intake;
                    PredictedMassFlow = predictedMassFlow;
                }

                public readonly ModuleResourceIntake Intake;
                public readonly double PredictedMassFlow; // min kg/s this timestep or next
            }
        }

        // VesselState reuses its wrappers from tick to tick: one in EngineWrappers holds this tick's values only
        public class EngineWrapper
        {
            public ModuleEngines Engine { get; private set; }

            public EngineWrapper(ModuleEngines module, Vector3d maxVariableForce, Vector3d constantTorque,
                Vector3d maxVariableTorque)
            {
                Engine = module;
                MaxVariableForce = maxVariableForce;
                ConstantTorque = constantTorque;
                MaxVariableTorque = maxVariableTorque;
            }

            internal void Set(ModuleEngines module, Vector3d maxVariableForce, Vector3d constantTorque, Vector3d maxVariableTorque)
            {
                Engine = module;
                MaxVariableForce = maxVariableForce;
                ConstantTorque = constantTorque;
                MaxVariableTorque = maxVariableTorque;
            }

            public float ThrustRatio
            {
                get => Engine.thrustPercentage / 100;
                set => Engine.thrustPercentage = value * 100;
            }

            public Vector3d MaxVariableForce { get; private set; }

            public Vector3d ConstantTorque { get; private set; }

            public Vector3d MaxVariableTorque { get; private set; }
        }
    }
}
