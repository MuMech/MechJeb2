using MechJebLib.Aerodynamics;
using MechJebLibBindings;

namespace MuMech
{
    /// <summary>
    ///     FAR's aerodynamics for one simulation of the whole vessel, and the surfaces FAR leaves to stock, which its predictions don't have:
    ///     the airbrakes, and parts of mods it doesn't know. FAR takes stock's module off the others. It remembers whether the wings of its
    ///     simulation are stalled: over some angles of attack, FAR's wings stay as they were.
    /// </summary>
    public sealed class FARAerodynamics : IAerodynamics
    {
        private readonly FARShape          _shape;
        private readonly Vector3d          _centerOfMass;
        private readonly StockAerodynamics _leftToStock;

        private bool _wingsAreStalled;

        public bool KnowsMoments => true;

        public bool HasPitchControls => _shape.HasPitchControls || _leftToStock.HasPitchControls;

        public bool IsOutdated { get; private set; }

        /// <param name="shape">The vessel's</param>
        /// <param name="centerOfMass">The one it has now, in its frame: a burn may have moved it since the shape was taken</param>
        /// <param name="leftToStock">The vessel's lifting surfaces that still have stock's module, without its parts</param>
        /// <param name="wingsAreStalled">Where the simulation starts</param>
        public FARAerodynamics(FARShape shape, Vector3d centerOfMass, StockAerodynamics leftToStock, bool wingsAreStalled)
        {
            _shape           = shape;
            _centerOfMass    = centerOfMass;
            _leftToStock     = leftToStock;
            _wingsAreStalled = wingsAreStalled;
        }

        public void StepTo(Vector3d localVelocity, in Airflow air)
        {
            if (air.DynamicPressurekPa > 0)
                _wingsAreStalled = _shape.AreWingsStalled(localVelocity, air.Mach, _wingsAreStalled);
        }

        // FAR leaves the airbrakes to stock
        public bool WillAirbrakesChange(double externalTemperature, bool slowingDown, double time) =>
            _leftToStock.WillAirbrakesChange(externalTemperature, slowingDown, time);

        public void StepAirbrakes(double externalTemperature, bool slowingDown, double time) =>
            _leftToStock.StepAirbrakes(externalTemperature, slowingDown, time);

        public Vector3d Force(Vector3d localVelocity, in Airflow air, double pitchCommand)
        {
            Vector3d inFAR = air.DynamicPressurekPa * AreasAt(localVelocity, air, pitchCommand).Force.ToVector3d();
            return inFAR + _leftToStock.Force(localVelocity, air, pitchCommand);
        }

        public PitchMoments PitchMoments(Vector3d localVelocity, in Airflow air, double pitchTorque)
        {
            double neutral = PitchMomentInFAR(localVelocity, air, 0);
            double atPitchUp = PitchMomentInFAR(localVelocity, air, 1);
            double atPitchDown = PitchMomentInFAR(localVelocity, air, -1);
            PitchMoments others = _leftToStock.PitchMoments(localVelocity, air, pitchTorque);
            return new PitchMoments(neutral + others.Neutral, atPitchUp + others.AtPitchUp, atPitchDown + others.AtPitchDown);
        }

        public double? YawMoment(Vector3d localVelocity, in Airflow air) => null;

        // in kN m, about the centre of mass the vessel has now
        private double PitchMomentInFAR(Vector3d localVelocity, in Airflow air, double pitchCommand)
        {
            AeroAreas areas = AreasAt(localVelocity, air, pitchCommand);
            Vector3d arm = _shape.CenterOfMass - _centerOfMass;
            Vector3d momentOfTheMove = Vector3d.Cross(arm, areas.Force.ToVector3d());
            return air.DynamicPressurekPa * (areas.PitchMoment + momentOfTheMove.x);
        }

        // nothing once FAR doesn't answer: the simulation ends there
        private AeroAreas AreasAt(Vector3d localVelocity, in Airflow air, double pitchCommand)
        {
            AeroAreas? areas = _shape.At(localVelocity, air.Mach, air.Altitude, pitchCommand, _wingsAreStalled);
            if (areas == null)
                IsOutdated = true;
            return areas ?? default;
        }
    }
}
