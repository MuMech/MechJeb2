using MechJebLib.Aerodynamics;
using MechJebLibBindings;

namespace MuMech
{
    /// <summary>
    ///     FAR's aerodynamics for one simulation of the whole vessel, and the surfaces FAR leaves to stock, which its predictions don't have:
    ///     the airbrakes, and parts of mods it doesn't know. FAR takes stock's module off the others.
    /// </summary>
    public sealed class FARAerodynamics : IAerodynamics
    {
        private readonly FARShape          _shape;
        private readonly Vector3d          _centerOfMass;
        private readonly StockAerodynamics _leftToStock;

        public bool KnowsMoments => true;

        public bool HasPitchControls => _leftToStock.HasPitchControls;

        public bool IsOutdated { get; private set; }

        /// <param name="shape">The vessel's</param>
        /// <param name="centerOfMass">The one it has now, in its frame: a burn may have moved it since the shape was taken</param>
        /// <param name="leftToStock">The vessel's lifting surfaces that still have stock's module, without its parts</param>
        public FARAerodynamics(FARShape shape, Vector3d centerOfMass, StockAerodynamics leftToStock)
        {
            _shape        = shape;
            _centerOfMass = centerOfMass;
            _leftToStock  = leftToStock;
        }

        public Vector3d Force(Vector3d localVelocity, in Airflow air, double pitchCommand)
        {
            Vector3d inFAR = air.DynamicPressurekPa * AreasAt(localVelocity, air).Force.ToVector3d();
            return inFAR + _leftToStock.Force(localVelocity, air, pitchCommand);
        }

        public PitchMoments PitchMoments(Vector3d localVelocity, in Airflow air, double pitchTorque)
        {
            AeroAreas areas = AreasAt(localVelocity, air);
            Vector3d arm = _shape.CenterOfMass - _centerOfMass;
            Vector3d momentOfTheMove = Vector3d.Cross(arm, areas.Force.ToVector3d());

            double inFAR = air.DynamicPressurekPa * (areas.PitchMoment + momentOfTheMove.x);
            PitchMoments others = _leftToStock.PitchMoments(localVelocity, air, pitchTorque);
            return new PitchMoments(inFAR + others.Neutral, inFAR + others.AtPitchUp, inFAR + others.AtPitchDown);
        }

        public double? YawMoment(Vector3d localVelocity, in Airflow air) => null;

        // nothing once FAR doesn't answer: the simulation ends there
        private AeroAreas AreasAt(Vector3d localVelocity, in Airflow air)
        {
            AeroAreas? areas = _shape.At(localVelocity, air.Mach, air.Altitude);
            if (areas == null)
                IsOutdated = true;
            return areas ?? default;
        }
    }
}
