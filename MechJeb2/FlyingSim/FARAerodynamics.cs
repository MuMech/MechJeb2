using MechJebLib.Aerodynamics;
using MechJebLibBindings;

namespace MuMech
{
    /// <summary>FAR's aerodynamics for one simulation of the whole vessel.</summary>
    public sealed class FARAerodynamics : IAerodynamics
    {
        private readonly FARShape _shape;
        private readonly Vector3d _centerOfMass;

        public bool KnowsMoments => true;

        public bool HasPitchControls => false;

        public bool IsOutdated { get; private set; }

        /// <param name="shape">The vessel's</param>
        /// <param name="centerOfMass">The one it has now, in its frame: a burn may have moved it since the shape was taken</param>
        public FARAerodynamics(FARShape shape, Vector3d centerOfMass)
        {
            _shape        = shape;
            _centerOfMass = centerOfMass;
        }

        public Vector3d Force(Vector3d localVelocity, in Airflow air, double pitchCommand) =>
            air.DynamicPressurekPa * AreasAt(localVelocity, air).Force.ToVector3d();

        public PitchMoments PitchMoments(Vector3d localVelocity, in Airflow air, double pitchTorque)
        {
            AeroAreas areas = AreasAt(localVelocity, air);
            Vector3d arm = _shape.CenterOfMass - _centerOfMass;
            Vector3d momentOfTheMove = Vector3d.Cross(arm, areas.Force.ToVector3d());

            double neutral = air.DynamicPressurekPa * (areas.PitchMoment + momentOfTheMove.x);
            return new PitchMoments(neutral, neutral - pitchTorque, neutral + pitchTorque);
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
