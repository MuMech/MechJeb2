using MechJebLib.Aerodynamics;

namespace MuMech
{
    /// <summary>The air at a point of the descent, for the speed the vessel has there.</summary>
    public readonly struct Airflow
    {
        /// <summary>Above sea level, in m.</summary>
        public readonly double Altitude;

        public readonly double DynamicPressurekPa;

        public readonly float Mach;

        /// <summary>
        ///     Stock's DragCurvePseudoReynolds, which it applies to the drag of the parts' cubes, and not to lifting surfaces or to the canopies
        ///     of a mod.
        /// </summary>
        public readonly double PseudoReynoldsDragFactor;

        public Airflow(double altitude, double dynamicPressurekPa, float mach, double pseudoReynoldsDragFactor)
        {
            Altitude                 = altitude;
            DynamicPressurekPa       = dynamicPressurekPa;
            Mach                     = mach;
            PseudoReynoldsDragFactor = pseudoReynoldsDragFactor;
        }
    }

    /// <summary>
    ///     What the air does to a simulated vessel, about its centre of mass, without the canopies of
    ///     <see cref="SimulatedVessel.CanopyDragArea" />. Vectors are in the vessel's frame: x to the right, y up the nose, z out of the belly.
    ///     A local velocity is the vessel's through the air. For the thread of one simulation.
    /// </summary>
    public interface IAerodynamics
    {
        /// <summary>Lift and drag together, in kN.</summary>
        /// <param name="localVelocity">The velocity</param>
        /// <param name="air">The air</param>
        /// <param name="pitchCommand">What the control surfaces follow, from -1 to 1</param>
        Vector3d Force(Vector3d localVelocity, in Airflow air, double pitchCommand);

        /// <summary>The moments about the pitch axis.</summary>
        /// <param name="localVelocity">The velocity</param>
        /// <param name="air">The air</param>
        /// <param name="pitchTorque">What the reaction wheels and the RCS can give either way, in kN m</param>
        PitchMoments PitchMoments(Vector3d localVelocity, in Airflow air, double pitchTorque);

        /// <summary>The moment about the axis through the belly, in kN m, with no command. Null when it isn't known.</summary>
        double? YawMoment(Vector3d localVelocity, in Airflow air);

        /// <summary>False for an estimate with FAR installed: stock's drag cubes say nothing there of what turns the vessel.</summary>
        bool KnowsMoments { get; }

        /// <summary>
        ///     It has control surfaces that pitch it, whose moments are in <see cref="PitchMoments" />. In FAR they stay at neutral and don't count.
        /// </summary>
        bool HasPitchControls { get; }

        /// <summary>The vessel has changed since the simulation started: what was given since then may mean nothing.</summary>
        bool IsOutdated { get; }
    }
}
