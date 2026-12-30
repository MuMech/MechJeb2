using System.Collections.Generic;

namespace MuMech
{
    public partial class ReentrySimulation
    {
        /// <summary>What a run is given, read on the main thread before it starts.</summary>
        public sealed class Inputs
        {
            /// <summary>The orbit the run starts on, at <see cref="StartUT" />.</summary>
            public Orbit Orbit;

            public double StartUT;

            /// <summary>What comes down, or null for an orbit that doesn't. The run releases it at its end.</summary>
            public SimulatedVessel Vessel;

            /// <summary>The curves of the orbit's body. The run releases them at its end.</summary>
            public SimCurves Curves;

            /// <summary>Held until the parachutes open or the deceleration burn starts.</summary>
            public EntryAttitude EntryAttitude;

            /// <summary>
            ///     The angle of attack the landing steers with, in degrees, in place of the entry attitude's while there is a track
            ///     (<see cref="Landing.RangeSteering.HasTrack" />); null when it doesn't steer.
            /// </summary>
            public double? SteeringAngle;

            /// <summary>
            ///     The angles of attack, in degrees, to find in <see cref="Result.HoldingAngles" /> if the vessel would hold them all along the
            ///     path it flies, or null. The list is the run's from then on.
            /// </summary>
            public List<double> AnglesToCheck;

            /// <summary>What the reaction wheels and the RCS give, in kN m.</summary>
            public double PitchTorque;

            /// <inheritdoc cref="PitchTorque" />
            public double YawTorque;

            /// <summary>Null for no deceleration burn.</summary>
            public IDescentSpeedPolicy DescentSpeedPolicy;

            /// <summary>Where the deceleration burn ends, in m above the sea.</summary>
            public double DecelerationEndASL;

            /// <summary>In m/s², when the deceleration burn starts.</summary>
            public double MaxThrustAcceleration;

            /// <summary>
            ///     The exhaust velocity of the stage that brakes and the Δv it has left, in m/s, for a thrust acceleration that grows as it
            ///     burns; 0 for a constant one.
            /// </summary>
            public double ExhaustVelocity;

            /// <inheritdoc cref="ExhaustVelocity" />
            public double StageDeltaV;

            /// <summary>The parachutes open fully at this many times their full deploy altitude.</summary>
            public double ParachuteMultiplier;

            /// <summary><see cref="ParachuteMultiplier" /> is off on purpose, to see what it changes.</summary>
            public bool MultiplierHasError;

            /// <summary>The ground where the vessel is expected to land, in m above the sea.</summary>
            public double LandingSiteASL;

            /// <summary>The path starts where the free fall ends: at the atmosphere, or where the deceleration burn starts.</summary>
            public bool SkipsFreefall = true;

            /// <summary>In s; the run picks the next ones from its error, down to <see cref="ShortestStep" />.</summary>
            public double FirstStep;

            /// <summary>In s.</summary>
            public double ShortestStep;

            /// <summary>The run gives up after the time of this many orbits.</summary>
            public double MaxOrbits;
        }
    }
}
