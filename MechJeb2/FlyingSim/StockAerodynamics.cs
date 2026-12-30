using System.Collections.Generic;
using MechJebLib.Aerodynamics;

namespace MuMech
{
    /// <summary>
    ///     Stock's aerodynamics: each part's drag cubes and body lift, and the lifting surfaces, where stock applies them. With FAR installed
    ///     it is an estimate, from the drag cubes alone.
    /// </summary>
    public sealed class StockAerodynamics : IAerodynamics
    {
        private readonly List<SimulatedPart>         _parts;
        private readonly ReentrySimulation.SimCurves _curves;
        private readonly Vector3d                    _centerOfMass;

        // read on the main thread
        private readonly double _cubesDragMultiplier;

        // The wings, control surfaces and lifting fuselages the air reaches: those that turn with the pitch command, and the others
        private readonly List<SimulatedLiftingSurface> _pitchControls = new List<SimulatedLiftingSurface>();
        private readonly List<SimulatedLiftingSurface> _otherSurfaces = new List<SimulatedLiftingSurface>();

        // What doesn't depend on the pitch command
        private struct FixedLoads
        {
            // before stock's pseudo-Reynolds factor
            public Vector3d PartsDrag;

            // the parts' lift and the other surfaces
            public Vector3d OtherForces;

            // of both, without the pseudo-Reynolds factor
            public Vector3d Moment;
        }

        // The drag cubes are the costly part of a simulation, and a step asks for the force right after the moments in the same air. The
        // parts only change between two steps, and the air with them.
        private FixedLoads _lastLoads;
        private Vector3d   _lastVelocity;
        private Airflow    _lastAir;
        private bool       _hasLastLoads;

        public bool KnowsMoments { get; } = !FARMod.IsInstalled;

        public bool HasPitchControls => _pitchControls.Count > 0;

        public bool IsOutdated => false;

        /// <summary>Main thread only, as opposed to the other members.</summary>
        /// <param name="vessel">The vessel</param>
        /// <param name="parts">The simulated ones, whose parachutes open as the simulation goes</param>
        /// <param name="curves">The simulation's copies of stock's curves</param>
        /// <param name="centerOfMass">Of the simulated parts, in the vessel's frame</param>
        /// <param name="dropStage">The last stage that goes before the simulation starts, or -1</param>
        public StockAerodynamics(Vessel vessel, List<SimulatedPart> parts, ReentrySimulation.SimCurves curves, Vector3d centerOfMass, int dropStage)
        {
            _parts               = parts;
            _curves              = curves;
            _centerOfMass        = centerOfMass;
            _cubesDragMultiplier = FARMod.DragCubeMultiplier * PhysicsGlobals.DragMultiplier;

            if (!curves.Body.atmosphere)
                return;

            foreach (Part part in vessel.Parts)
            {
                bool goes = dropStage >= 0 && part.IsDecoupledByStage(dropStage);
                if (!goes && !part.ShieldedFromAirstream)
                    AddSurfaces(part, dropStage);
            }
        }

        private void AddSurfaces(Part part, int dropStage)
        {
            for (int i = 0; i < part.Modules.Count; i++)
            {
                if (!(part.Modules[i] is ModuleLiftingSurface module) ||
                    !SimulatedLiftingSurface.TryMake(module, _curves, _centerOfMass, dropStage, out SimulatedLiftingSurface surface))
                    continue;

                if (surface.IsPitchControl)
                    _pitchControls.Add(surface);
                else
                    _otherSurfaces.Add(surface);
            }
        }

        public Vector3d Force(Vector3d localVelocity, in Airflow air, double pitchCommand)
        {
            FixedLoads fixedLoads = FixedLoadsIn(localVelocity, air);
            AeroLoads controls = LoadsOf(_pitchControls, localVelocity.normalized, air, pitchCommand);
            return air.PseudoReynoldsDragFactor * fixedLoads.PartsDrag + fixedLoads.OtherForces + controls.Force;
        }

        public PitchMoments PitchMoments(Vector3d localVelocity, in Airflow air, double pitchTorque)
        {
            Vector3d flight = localVelocity.normalized;
            double fixedMoment = FixedLoadsIn(localVelocity, air).Moment.x;
            double neutral = fixedMoment + LoadsOf(_pitchControls, flight, air, 0).Moment.x;
            double atPitchUp = fixedMoment + LoadsOf(_pitchControls, flight, air, 1).Moment.x - pitchTorque;
            double atPitchDown = fixedMoment + LoadsOf(_pitchControls, flight, air, -1).Moment.x + pitchTorque;
            return new PitchMoments(neutral, atPitchUp, atPitchDown);
        }

        public double? YawMoment(Vector3d localVelocity, in Airflow air)
        {
            AeroLoads controls = LoadsOf(_pitchControls, localVelocity.normalized, air, 0);
            return FixedLoadsIn(localVelocity, air).Moment.z + controls.Moment.z;
        }

        private FixedLoads FixedLoadsIn(Vector3d localVelocity, in Airflow air)
        {
            bool sameVelocity = localVelocity == _lastVelocity;
            bool sameAir = air.Altitude == _lastAir.Altitude && air.DynamicPressurekPa == _lastAir.DynamicPressurekPa && air.Mach == _lastAir.Mach;
            if (_hasLastLoads && sameVelocity && sameAir)
                return _lastLoads;

            _lastLoads    = ComputeFixedLoads(localVelocity.normalized, air);
            _lastVelocity = localVelocity;
            _lastAir      = air;
            _hasLastLoads = true;
            return _lastLoads;
        }

        private FixedLoads ComputeFixedLoads(Vector3d flight, in Airflow air)
        {
            double dragFactor = air.DynamicPressurekPa * _cubesDragMultiplier;
            double liftFactor = air.DynamicPressurekPa * _curves.LiftMachCurve.Evaluate(air.Mach);

            var loads = new FixedLoads();
            for (int i = 0; i < _parts.Count; i++)
            {
                SimulatedPart part = _parts[i];
                part.Forces(flight, dragFactor, liftFactor, air.Mach, out Vector3d drag, out Vector3d lift);
                loads.PartsDrag   += drag;
                loads.OtherForces += lift;
                loads.Moment      += Vector3d.Cross(part.DragPoint - _centerOfMass, drag);
                loads.Moment      += Vector3d.Cross(part.LiftPoint - _centerOfMass, lift);
            }

            AeroLoads surfaces = LoadsOf(_otherSurfaces, flight, air, 0);
            loads.OtherForces += surfaces.Force;
            loads.Moment      += surfaces.Moment;
            return loads;
        }

        private static AeroLoads LoadsOf(List<SimulatedLiftingSurface> surfaces, Vector3d flight, in Airflow air, double pitchCommand)
        {
            var sum = new AeroLoads();
            for (int i = 0; i < surfaces.Count; i++)
                sum += surfaces[i].Loads(flight, air, pitchCommand);
            return sum;
        }
    }
}
