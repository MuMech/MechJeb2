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
        /// <summary>
        ///     The simulated vessel flies in this airflow now: wings that remember their stall take it from here. Once for each accepted step of
        ///     the simulation, where it starts, and never for a trial of the integrator.
        /// </summary>
        /// <param name="localVelocity">The velocity</param>
        /// <param name="air">The air</param>
        void StepTo(Vector3d localVelocity, in Airflow air);

        /// <summary>
        ///     <see cref="StepAirbrakes" /> with these values would open an airbrake, or be the first where one brakes. The parameters are
        ///     those of <see cref="AirbrakeOpening.Step" />.
        /// </summary>
        bool WillAirbrakesChange(double externalTemperature, bool slowingDown, double time);

        /// <summary>
        ///     Opens the airbrakes the landing opens, as it does. Once for each accepted step of the simulation, where it ends, and never for
        ///     a trial of the integrator. The parameters are those of <see cref="AirbrakeOpening.Step" />.
        /// </summary>
        void StepAirbrakes(double externalTemperature, bool slowingDown, double time);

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
        ///     It has control surfaces that pitch it, stock's or FAR's. Their moments are in <see cref="PitchMoments" />, and what they do at the
        ///     pitch command is in <see cref="Force" />.
        /// </summary>
        bool HasPitchControls { get; }

        /// <summary>The vessel has changed since the simulation started: what was given since then may mean nothing.</summary>
        bool IsOutdated { get; }
    }
}
