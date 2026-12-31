#nullable enable

using System;
using UnityEngine;

namespace MuMech
{
    /// <summary>A force, in kN, and its moment about the centre of mass, in kN m, in the vessel's frame.</summary>
    public readonly struct AeroLoads
    {
        public readonly Vector3d Force;
        public readonly Vector3d Moment;

        public AeroLoads(Vector3d force, Vector3d moment)
        {
            Force  = force;
            Moment = moment;
        }

        public static AeroLoads operator +(AeroLoads a, AeroLoads b) => new AeroLoads(a.Force + b.Force, a.Moment + b.Moment);
    }

    /// <summary>
    ///     A wing, a control surface, a lifting fuselage or the bottom of a capsule, with the forces stock's ModuleLiftingSurface and
    ///     ModuleControlSurface give it. Vectors are in the vessel's frame.
    /// </summary>
    public readonly struct SimulatedLiftingSurface
    {
        private const double PASCALS_PER_KILOPASCAL = 1000;

        // across the surface: the lift is along it, against the airflow
        private readonly Vector3d _normal;

        // from the centre of mass to where stock applies the forces
        private readonly Vector3d _liftArm;
        private readonly Vector3d _dragArm;

        // kN per kPa, before the curves
        private readonly double _liftScale;
        private readonly double _dragScale;

        // it lifts with the air on either side
        private readonly bool _bothSides;

        // only what is across the airflow counts
        private readonly bool _perpendicularOnly;

        private readonly ReentrySimulation.SurfaceCurves _curves;

        // the share of the area that turns, and about which axis
        private readonly double   _movingShare;
        private readonly Vector3d _hinge;

        // in degrees: while deployed with no command, what a full pitch command adds, and the most it turns either way
        private readonly double _deployed;
        private readonly double _fullDeflection;
        private readonly double _largest;

        private SimulatedLiftingSurface(ModuleLiftingSurface module, ReentrySimulation.SurfaceCurves curves, Vector3d centerOfMass,
            bool airbrakeOpen)
        {
            Part part = module.part;
            Transform vessel = part.vessel.GetTransform();

            // the velocity only matters for the other results
            module.SetupCoefficients(Vector3.up, out _, out Vector3 normal, out _, out _);

            _normal            = vessel.InverseTransformDirection(normal);
            _liftArm           = vessel.InverseTransformPoint(part.partTransform.TransformPoint(part.CoLOffset)) - centerOfMass;
            _dragArm           = vessel.InverseTransformPoint(part.partTransform.TransformPoint(part.CoPOffset)) - centerOfMass;
            _liftScale         = PASCALS_PER_KILOPASCAL * PhysicsGlobals.LiftMultiplier * module.deflectionLiftCoeff;
            _dragScale         = module.useInternalDragModel ? PASCALS_PER_KILOPASCAL * PhysicsGlobals.LiftDragMultiplier * module.deflectionLiftCoeff : 0;
            _bothSides         = module.omnidirectional;
            _perpendicularOnly = module.perpendicularOnly;
            _curves            = curves;
            _movingShare       = 0;
            _hinge             = Vector3d.right;
            _deployed          = 0;
            _fullDeflection    = 0;
            _largest           = 0;

            // a propeller's blade turns with its rotor, which isn't simulated
            if (!(module is ModuleControlSurface surface) || surface.displaceVelocity)
                return;

            _movingShare = surface.ctrlSurfaceArea;
            _hinge       = vessel.InverseTransformDirection(part.transform.right);
            _largest     = 1.5 * surface.ctrlSurfaceRange;

            if (surface is ModuleAeroSurface airbrake)
            {
                _deployed = airbrake.deploy || airbrakeOpen ? OpenAngle(airbrake) : 0;
                return;
            }

            _deployed = surface.deploy ? surface.currentDeployAngle : 0;
            if (!surface.ignorePitch)
                _fullDeflection = FullDeflection(surface, vessel.TransformPoint(centerOfMass));
        }

        // ModuleAeroSurface.CtrlSurfaceUpdate
        private static double OpenAngle(ModuleAeroSurface airbrake) =>
            airbrake.deployInvert ? -airbrake.aeroDeployAngle : airbrake.aeroDeployAngle;

        // ModuleControlSurface.FixedCtrlSurfaceUpdate, for the pitch alone
        private static double FullDeflection(ModuleControlSurface surface, Vector3 centerOfMass)
        {
            Transform part = surface.part.transform;
            double alongThePitchAxis = Vector3.Dot(surface.vessel.ReferenceTransform.right, part.right);
            bool aheadOfTheCenterOfMass = part.InverseTransformPoint(centerOfMass).y < 0;
            double share = aheadOfTheCenterOfMass ? -alongThePitchAxis : alongThePitchAxis;
            return share * surface.ctrlSurfaceRange * surface.authorityLimiter * 0.01;
        }

        /// <summary>False when the surface gives no force, as a capsule's bottom with a part on its node.</summary>
        /// <param name="module">The surface. Main thread only</param>
        /// <param name="curves">The simulation's own curves</param>
        /// <param name="centerOfMass">Of what is simulated, in the vessel's frame</param>
        /// <param name="dropStage">The last stage that goes before the simulation starts, or -1</param>
        /// <param name="surface">The surface to simulate</param>
        /// <param name="airbrakeOpen">For an airbrake, as it is once open, whatever it is now</param>
        public static bool TryMake(ModuleLiftingSurface module, ReentrySimulation.SimCurves curves, Vector3d centerOfMass, int dropStage,
            out SimulatedLiftingSurface surface, bool airbrakeOpen = false)
        {
            surface = default;
            if (!module.isEnabled || !module.enabled || IsCovered(module, dropStage))
                return false;

            surface = new SimulatedLiftingSurface(module, curves.CurvesOf(module), centerOfMass, airbrakeOpen);
            return true;
        }

        private static bool IsCovered(ModuleLiftingSurface module, int dropStage)
        {
            if (!module.nodeEnabled)
                return false;

            Part? cover = module.part.FindAttachNode(module.attachNodeName)?.attachedPart;
            if (cover == null)
                return false;

            bool goes = dropStage >= 0 && cover.IsDecoupledByStage(dropStage);
            return !goes;
        }

        /// <summary>The air comes from a side it lifts on: a capsule's bottom doesn't lift nose first.</summary>
        /// <param name="velocity">The velocity through the air</param>
        public bool LiftsIn(Vector3d velocity) => _bothSides || Vector3d.Dot(velocity, _normal) > 0;

        /// <summary>Part of it turns with the pitch command.</summary>
        public bool IsPitchControl => _fullDeflection != 0;

        /// <param name="flight">The direction of the velocity through the air</param>
        /// <param name="air">The air</param>
        /// <param name="pitchCommand">From -1 to 1, 0 for neutral</param>
        public AeroLoads Loads(Vector3d flight, in Airflow air, double pitchCommand)
        {
            Forces(_normal, flight, air, out Vector3d lift, out Vector3d drag);

            double deflection = MechJebLib.Utils.Statics.Clamp(_deployed + pitchCommand * _fullDeflection, -_largest, _largest);
            if (deflection != 0)
            {
                // the share of the area that turns meets the air at another angle
                Vector3d turned = QuaternionD.AngleAxis(deflection, _hinge) * _normal;
                Forces(turned, flight, air, out Vector3d turnedLift, out Vector3d turnedDrag);
                lift = (1 - _movingShare) * lift + _movingShare * turnedLift;
                drag = (1 - _movingShare) * drag + _movingShare * turnedDrag;
            }

            Vector3d force = lift + drag;
            Vector3d moment = Vector3d.Cross(_liftArm, lift) + Vector3d.Cross(_dragArm, drag);
            return new AeroLoads(force, moment);
        }

        // ModuleLiftingSurface.GetLiftVector and GetDragVector, for the whole surface facing this way
        private void Forces(Vector3d normal, Vector3d flight, in Airflow air, out Vector3d lift, out Vector3d drag)
        {
            double towardsTheNormal = Vector3d.Dot(flight, normal);
            float facing = Facing(towardsTheNormal);

            double liftCoefficient = _curves.Lift(facing) * _curves.LiftAtMach(air.Mach);
            double liftSize = air.DynamicPressurekPa * _liftScale * liftCoefficient;
            lift = -Math.Sign(towardsTheNormal) * liftSize * normal;
            if (_perpendicularOnly)
                lift = Vector3d.Exclude(flight, lift);

            drag = Vector3d.zero;
            if (_dragScale == 0)
                return;

            double dragCoefficient = _curves.Drag(facing) * _curves.DragAtMach(air.Mach);
            double dragSize = air.DynamicPressurekPa * _dragScale * dragCoefficient;
            drag = -dragSize * flight;
        }

        // how squarely the air meets the surface, 0 to 1
        private float Facing(double towardsTheNormal) =>
            (float)(_bothSides ? Math.Min(Math.Abs(towardsTheNormal), 1) : MechJebLib.Utils.Statics.Clamp01(towardsTheNormal));
    }
}
