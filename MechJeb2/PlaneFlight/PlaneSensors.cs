#nullable enable

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>What the plane autopilot reads from the game each physics step.</summary>
    internal sealed class PlaneSensors
    {
        /// <summary>The height over which the change of the air is measured [m], half up and half down.</summary>
        private const double HEIGHT_STEP = 200;

        private const double SMALLEST_SCALE_HEIGHT = 1000;
        private const double LARGEST_SCALE_HEIGHT  = 100000;

        /// <summary>How fast an engine without a response time counts [1/s].</summary>
        private const double AT_ONCE = 10;

        private static readonly Func<Vessel, int> _stepsWithoutForce = VesselState.FieldGetter<Vessel, int>("ignoreGeeforceFrames");

        private readonly MechJebCore _core;
        private readonly TurningRate _turningRate = new TurningRate();

        public PlaneSensors(MechJebCore core)
        {
            _core = core;
        }

        /// <summary>
        ///     The game measured the forces of the last step.  It doesn't for some steps after the vessel was moved or changed, and
        ///     the state then holds an old force.
        /// </summary>
        public bool ForceIsMeasured => _stepsWithoutForce(_core.vessel) == 0;

        public PlaneState Read()
        {
            Vessel vessel = _core.vessel;
            VesselState now = _core.VesselState;
            CelestialBody body = vessel.mainBody;
            double latitude = Deg2Rad(body.GetLatitude(now.CoM));
            double longitude = Deg2Rad(body.GetLongitude(now.CoM));
            Transform reference = vessel.ReferenceTransform;
            Quaternion toLocal = Quaternion.Inverse(reference.rotation);

            V3 nose = PlaneAxes.ToNorthEastDown(now, reference.up);
            V3 back = PlaneAxes.ToNorthEastDown(now, -reference.forward);
            var state = new PlaneState
            {
                Time          = now.Time,
                Step          = TimeWarp.fixedDeltaTime,
                Height        = now.AltitudeASL,
                Place         = Globe.Place(latitude, longitude),
                PlanetRadius  = body.Radius,
                Velocity      = PlaneAxes.ToNorthEastDown(now, now.SurfaceVelocity),
                Attitude      = Q3.LookRotation(nose, back),
                SpecificForce = PlaneAxes.ToBody(toLocal * (Vector3)vessel.perturbation_immediate),
                Mass          = now.Mass,
                Density       = vessel.atmDensity,
                SpeedOfSound  = vessel.speedOfSound,
                Thrust        = Math.Max(Vector3d.Dot(now.ThrustVectorLastFrame, reference.up), 0)
            };

            // the game's axes are left-handed: a planet that turns to the east turns about its south pole
            GroundFrame.SetPull(ref state, latitude, now.LocalGravity, -body.angularVelocity.y);

            V3 measuredRate = PlaneAxes.TurnToBody(vessel.angularVelocity);
            state.Rate = _turningRate.Correct(state.Time, state.Step, state.Attitude, measuredRate);

            // without an engine ThrustVectorMaxThrottle holds the thrusters
            if (now.EngineWrappers.Count > 0)
            {
                double alongTheNose = Vector3d.Dot(now.ThrustVectorMaxThrottle, reference.up);
                state.FullThrust       = Math.Max(alongTheNose, 0);
                state.ThrustIsReversed = alongTheNose < 0;
            }

            ReadAirAround(ref state);
            ReadSpool(ref state);
            return state;
        }

        private void ReadAirAround(ref PlaneState state)
        {
            CelestialBody body = _core.vessel.mainBody;
            AirAt(body, state.Height + 0.5 * HEIGHT_STEP, out double densityAbove, out double soundAbove);
            AirAt(body, state.Height - 0.5 * HEIGHT_STEP, out double densityBelow, out double soundBelow);

            state.SpeedOfSoundGradient = (soundAbove - soundBelow) / HEIGHT_STEP;

            bool thinner = densityAbove > 0 && densityBelow > densityAbove;
            double scaleHeight = thinner ? HEIGHT_STEP / Math.Log(densityBelow / densityAbove) : LARGEST_SCALE_HEIGHT;
            state.DensityScaleHeight = Clamp(scaleHeight, SMALLEST_SCALE_HEIGHT, LARGEST_SCALE_HEIGHT);
        }

        internal static void AirAt(CelestialBody body, double height, out double density, out double speedOfSound)
        {
            double pressure = FlightGlobals.getStaticPressure(height, body);
            double temperature = FlightGlobals.getExternalTemperature(height, body);
            density      = body.GetDensity(pressure, temperature);
            speedOfSound = body.GetSpeedOfSound(pressure, density);
        }

        /// <summary>How fast the engines follow the throttle: the mean over their thrust.</summary>
        private void ReadSpool(ref PlaneState state)
        {
            double thrust = 0;
            double up = 0;
            double down = 0;
            for (int i = 0; i < _core.VesselState.EngineWrappers.Count; i++)
            {
                ModuleEngines engine = _core.VesselState.EngineWrappers[i].Engine;
                bool spools = engine.useEngineResponseTime;
                thrust += engine.maxThrust;
                up     += engine.maxThrust * (spools ? engine.engineAccelerationSpeed : AT_ONCE);
                down   += engine.maxThrust * (spools ? engine.engineDecelerationSpeed : AT_ONCE);
            }

            state.SpoolUp   = thrust > 0 ? up / thrust : AT_ONCE;
            state.SpoolDown = thrust > 0 ? down / thrust : AT_ONCE;
        }
    }
}
