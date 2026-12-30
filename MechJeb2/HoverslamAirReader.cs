#nullable enable

using System;
using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.HoverslamSimulation;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     Reads from the game what the hoverslam simulation needs to land through air: the atmosphere over the landing site, and for each
    ///     stage the drag of the vessel falling tail first and the thrust its engines have at the landing site. Main thread only; what it
    ///     returns is for the simulation's thread.
    /// </summary>
    internal sealed class HoverslamAirReader
    {
        // 380 m apart on Kerbin: the straight lines between them are within 0.03 % of the exponential
        private const int ATMOSPHERE_SAMPLES = 257;

        // the sun and the landing site move slowly
        private const double ATMOSPHERE_LIFETIME = 60;

        // where FAR's drag is read, over the depth of the atmosphere: it depends a little on the altitude, and most of the braking is low
        private const double FAR_ALTITUDE_FRACTION = 0.1;

        // closer around Mach 1, where stock's drag curves turn
        private static readonly double[] _machs =
        {
            0.1, 0.3, 0.5, 0.7, 0.8, 0.85, 0.9, 0.95, 1.0, 1.05, 1.1, 1.2, 1.35, 1.5, 1.75, 2, 2.5, 3, 4, 5, 6, 8, 10, 15, 20, 25
        };

        /// <summary>
        ///     What one run of the simulation reads: copies made for it alone, which its thread can use while the game goes on.
        /// </summary>
        private sealed class Run
        {
            private const int WHOLE_VESSEL = -1;

            private readonly Vessel                      _vessel;
            private readonly FARShape?                   _farShape;
            private readonly double                      _ut;
            private readonly ReentrySimulation.SimCurves _curves;
            private readonly HoverslamAtmosphere         _atmosphere;
            private readonly double                      _farAltitude;

            // by the last stage dropped, or WHOLE_VESSEL
            private readonly Dictionary<int, SimulatedVessel> _copies = new Dictionary<int, SimulatedVessel>();

            public readonly double GroundPressure;

            public Run(Vessel vessel, FARShape? farShape, HoverslamAtmosphere atmosphere, double groundRadius, double ut)
            {
                _vessel        = vessel;
                _farShape      = farShape;
                _ut            = ut;
                _curves        = ReentrySimulation.SimCurves.Borrow(vessel.mainBody);
                _atmosphere    = atmosphere;
                _farAltitude   = FAR_ALTITUDE_FRACTION * vessel.mainBody.atmosphereDepth;
                GroundPressure = atmosphere.Pressure(groundRadius);
            }

            /// <summary>Main thread only, once the simulation is over.</summary>
            public void Release()
            {
                foreach (SimulatedVessel copy in _copies.Values)
                    copy.Release();
                _curves.Release();
            }

            /// <summary>
            ///     What the vessel has left in a stage. FAR only knows the whole vessel: once a stage has dropped parts, the copy has stock's
            ///     aerodynamics, an estimate with FAR installed. Main thread only.
            /// </summary>
            public SimulatedVessel CopyIn(int stage)
            {
                int dropStage = LastDropBy(stage);
                if (_copies.TryGetValue(dropStage, out SimulatedVessel copy))
                    return copy;

                FARShape? shape = dropStage == WHOLE_VESSEL ? _farShape : null;
                copy = SimulatedVessel.Borrow(_vessel, _curves, _ut, -1, dropStage, shape);
                _copies.Add(dropStage, copy);
                return copy;
            }

            // The last stage, from the next one down to this one, that drops parts; WHOLE_VESSEL when none does. Those after it leave the
            // vessel as it is.
            private int LastDropBy(int stage)
            {
                if (stage >= _vessel.currentStage)
                    return WHOLE_VESSEL;

                int lastDrop = WHOLE_VESSEL;
                foreach (Part part in _vessel.parts)
                {
                    int dropStage = part.NextStageThatDecouples();
                    bool isDropped = dropStage >= 0 && dropStage >= stage;
                    if (!isDropped)
                        continue;

                    if (lastDrop == WHOLE_VESSEL || dropStage < lastDrop)
                        lastDrop = dropStage;
                }

                return lastDrop;
            }

            /// <summary>
            ///     On the simulation's thread: it adds up every part at every Mach number, or asks FAR for what it doesn't know yet. When the
            ///     vessel changes meanwhile, FAR stops answering and drag is missing: the run is cancelled, and the last plan stays until the
            ///     next one.
            /// </summary>
            public HoverslamAerodynamics WorkOutAerodynamics(SimulatedVessel copy, double groundThrustRatio)
            {
                // with FAR the whole drag is in the surfaces' areas: stock's pseudo-Reynolds factor doesn't multiply it
                double[] bodyAreas = new double[_machs.Length];
                double[] surfaceAreas = new double[_machs.Length];
                for (int m = 0; m < _machs.Length; m++)
                {
                    double allAreas = TailFirstDragArea(copy, _machs[m], 1);
                    surfaceAreas[m] = TailFirstDragArea(copy, _machs[m], 0);
                    bodyAreas[m]    = allAreas - surfaceAreas[m];
                }

                if (copy.Aerodynamics.IsOutdated)
                    throw new OperationCanceledException("the vessel changed while FAR was asked for its drag");

                return new HoverslamAerodynamics(_atmosphere, _machs, bodyAreas, surfaceAreas, StockDragFactor, GroundPressure,
                    groundThrustRatio);
            }

            // Cd × area, in m². bodyDragFactor is what stock's DragCurvePseudoReynolds gives, which multiplies the drag of the parts' bodies.
            private double TailFirstDragArea(SimulatedVessel copy, double mach, double bodyDragFactor)
            {
                const double ONE_KILOPASCAL = 1; // where a force in kN is an area in m²
                var air = new Airflow(_farAltitude, ONE_KILOPASCAL, (float)mach, bodyDragFactor);
                Vector3d force = copy.Aerodynamics.Force(Vector3d.down, air, 0);
                double drag = Vector3d.Dot(force, Vector3d.up);
                return drag + copy.CanopyDragArea;
            }

            private double StockDragFactor(double densityTimesSpeed) => _curves.DragCurvePseudoReynolds.Evaluate((float)densityTimesSpeed);
        }

        private Run? _run;

        /// <summary>
        ///     Starts a new run of the simulation, and gives back what the last one used: only once that one is over.
        /// </summary>
        /// <param name="vessel">The vessel, at a body with an atmosphere</param>
        /// <param name="farShape">Its shape in FAR, or null for stock's aerodynamics</param>
        /// <param name="landingSiteUp">The vertical at the landing site</param>
        /// <param name="groundRadius">The landing site's distance from the body's centre</param>
        /// <param name="ut">Now</param>
        public void StartRun(Vessel vessel, FARShape? farShape, Vector3d landingSiteUp, double groundRadius, double ut)
        {
            _run?.Release();
            _run = null;

            HoverslamAtmosphere atmosphere = AtmosphereOver(vessel.mainBody, landingSiteUp, ut);
            _run = new Run(vessel, farShape, atmosphere, groundRadius, ut);
        }

        /// <summary>What the air does to the vessel in a stage of the landing, for the run started last.</summary>
        /// <param name="vessel">The vessel as it is now</param>
        /// <param name="stage">The stage, from the fuel flow simulation</param>
        public Lazy<HoverslamAerodynamics> AerodynamicsOf(Vessel vessel, FuelStats stage)
        {
            Run run = _run ?? throw new InvalidOperationException("StartRun() must be called before AerodynamicsOf()");
            SimulatedVessel copy = run.CopyIn(stage.KSPStage);
            double groundThrustRatio = GroundThrustRatio(vessel, stage, run.GroundPressure);
            return new Lazy<HoverslamAerodynamics>(() => run.WorkOutAerodynamics(copy, groundThrustRatio));
        }

        // the engines keep their mass flow, so their thrust goes as their specific impulse
        private static double GroundThrustRatio(Vessel vessel, FuelStats stage, double groundPressure)
        {
            float atmospheres = (float)(groundPressure * PhysicsGlobals.KpaToAtmospheres);
            double vacuum = 0;
            double ground = 0;
            foreach (EngineSignature signature in stage.EngineSignatures)
            {
                Part? part = vessel.parts.Find(p => p.persistentId == signature.PartPersistentID);
                if (part == null || !(part.Modules[signature.ModuleIndex] is ModuleEngines engine))
                    continue;

                double flow = engine.maxFuelFlow * engine.thrustPercentage;
                vacuum += flow * engine.atmosphereCurve.Evaluate(0);
                ground += flow * engine.atmosphereCurve.Evaluate(atmospheres);
            }

            return vacuum > 0 ? ground / vacuum : 1;
        }

        private HoverslamAtmosphere? _atmosphere;
        private CelestialBody?       _atmosphereBody;
        private double               _atmosphereUT;

        // read again once a minute
        private HoverslamAtmosphere AtmosphereOver(CelestialBody body, Vector3d up, double ut)
        {
            bool fresh = body == _atmosphereBody && ut >= _atmosphereUT && ut < _atmosphereUT + ATMOSPHERE_LIFETIME;
            if (_atmosphere != null && fresh)
                return _atmosphere;

            double temperatureOffset = TemperatureOffset(body, up);

            (double density, double pressure, double speedOfSound) AirAt(double altitude)
            {
                double pressure = body.GetPressure(altitude);
                double density = body.GetDensity(pressure, body.GetFullTemperature(altitude, temperatureOffset));
                return (density, pressure, body.GetSpeedOfSound(pressure, density));
            }

            _atmosphere     = new HoverslamAtmosphere(body.Radius, body.atmosphereDepth, ATMOSPHERE_SAMPLES, AirAt);
            _atmosphereBody = body;
            _atmosphereUT   = ut;
            return _atmosphere;
        }

        // The temperature depends on the latitude and on the sun. As FlightIntegrator asks for it.
        private static double TemperatureOffset(CelestialBody body, Vector3d up)
        {
            CelestialBody sun = Planetarium.fetch.Sun;
            Vector3d site = ScaledSpace.LocalToScaledSpace(body.position + body.Radius * up);
            Vector3d towardsTheSun = ((Vector3d)sun.scaledBody.transform.position - site).normalized;
            body.GetAtmoThermalStats(false, sun, towardsTheSun, Vector3d.Dot(towardsTheSun, up), up, 0, out double offset, out _, out _);
            return offset;
        }
    }
}
