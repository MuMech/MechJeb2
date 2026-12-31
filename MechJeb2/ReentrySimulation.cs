using System;
using System.Collections.Generic;
using MechJebLib.Aerodynamics;
using MechJebLib.Parachutes;
using MuMech.Landing;
using Smooth.Dispose;
using Smooth.Pools;
using UnityEngine;
using UnityToolbag;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public partial class ReentrySimulation
    {
        // which kind of run this is, for the predictor when the run throws (the result carries it otherwise)
        public bool InputMultiplierHasError => _multiplierHasError;

        // set by the predictor when it starts the run: which of its clears the run belongs to
        public int Generation;

        //parameters of the problem:
        private readonly Orbit _initialOrbit = new Orbit();

        private bool _bodyHasAtmosphere;
        private double _bodyRadius;
        private double _gravParameter;
        private SimulatedVessel _vessel;
        private Vector3d _bodyAngularVelocity;
        private IDescentSpeedPolicy _descentSpeedPolicy;

        // the landing coasts down to the deceleration end, and FinalDescentInAir takes over below it
        private bool _brakesWithTheAir;
        private double _decelRadius;
        private double _aerobrakedRadius;
        private double _startUT;

        // we're not actually allowed to call any functions on this from our separate thread, we just keep it as reference
        // FIXME: that's a lie, its used all over the place.
        private CelestialBody _mainBody;

        // read on the main thread in Init: the simulation thread can't touch Transforms, and these move under it
        private Vector3  _bodyUp;
        private Vector3d _sunFromBody;
        private double   _reentryHeatScale;

        // the seasonal terms of stock's air temperature (CelestialBody.GetAtmoThermalStats), which follow the body's own orbit around
        // the sun and so barely change during a run
        private double _axialTemperatureSunBias;
        private double _eccentricityTemperatureBias;

        private double _maxThrustAccel;

        // The braking stage's exhaust velocity (vacuum Isp * g0) and its Δv left: the thrust acceleration grows as the burn spends
        // mass, a0 * exp(dv / ve), up to the stage's burnout. 0: the acceleration stays at its start value.
        private double _exhaustVelocity;
        private double _stageDeltaV;

        // the angle of attack the landing steers with, in place of the entry attitude's while there is a track (RangeSteering.HasTrack)
        private double? _steeringAoA;

        // This is the height of the ground at the point we think we will land. It is infact calculated by getting the height of the previous prediction. It is used to decide when the parachutes will be deployed.
        private double _probableLandingSiteASL;

        // This is the height of the ground from the centre of the body at the point we think we will land. It is infact calculated by getting the height of the previous prediction. It is used to decide when the parachutes will be deployed, and when we have landed.
        private double _probableLandingSiteRadius;

        // held until the parachutes open or the deceleration burn starts (_entryPhase); without one to hold the vessel follows the airflow
        // heat shield first all the way
        private EntryAttitude _entryAttitude;
        private bool _holdsEntryAttitude;
        private bool _entryPhase;

        // the vessel's pitch torque (kN m, reaction wheels and RCS) and the angle of attack it can hold at the current step: below
        // some altitude the airflow's moment beats the torque and the craft sinks towards its trim, with less lift
        private double _entryPitchTorque;
        private double _heldAoA;

        // what the control surfaces follow at the current step to hold it, from -1 to 1
        private double _pitchCommand;

        // Whether the vessel stays at its attitude is checked at every STABILITY_INTERVAL of the way down, in m, once the air can push
        // it: each check costs about half a step.
        private const double STABILITY_INTERVAL = 1000;
        private const double STABILITY_LEAST_PRESSURE = 0.01; // kPa
        private double _entryYawTorque;
        private double _nextStabilityCheckASL;

        // where the checks started to fail, in m; NaN when the last one passed
        private double _failedCheckASL;

        // Of these angles of attack, those the vessel holds at every check so far, or null when nobody asked.
        private List<double> _anglesToCheck;

        // the angle of attack asked for at the current step, and how far from it the one held is, in degrees, when that gives a warning
        private double _askedAoA;
        private const double WARN_WHEN_OFF_BY = 5;

        private bool _orbitReenters;
        // a new one each run: the result keeps it, and the pooled simulation is borrowed again while the result is still drawn
        private ReferenceFrame _referenceFrame;

        private double _dt;

        private double _minDT; //in seconds

        private double _maxSimulatedTime; //in seconds

        // Maximum numbers of orbits we want to predict
        private double _maxOrbits;

        private bool _skipsFreefall;

        private double _parachuteSemiDeployMultiplier;
        private bool _multiplierHasError;

        // read on the main thread in Init: stock's getter reads the home planet
        private double _kpaToAtmospheres;

        //Dynamical variables
        private Vector3d _x; //coordinate system used is centered on main body
        private Vector3d _startX; //start position
        private Vector3d _v;
        private double _t;

        private Vector3 _lastRecordedDrag;

        //Accumulated results
        private double _maxDragGees;
        private double _deltaVExpended;
        private List<AbsoluteVector> _trajectory;

        private int _steps;

        public static int ActiveStep;
        public static double ActiveDt;

        // FloatCurve (Unity Animation curve) are not thread safe so we need a local copy of the curves for the thread
        private SimCurves _simCurves;

        private static readonly Pool<ReentrySimulation> _pool = new Pool<ReentrySimulation>(Create, Reset);

        public static int PoolSize => _pool.Size;

        private static ReentrySimulation Create() => new ReentrySimulation();

        public void Release() => _pool.Release(this);

        private static void Reset(ReentrySimulation obj)
        {
        }

        /// <summary>Makes a run ready to start; on the main thread.</summary>
        public static ReentrySimulation Borrow(Inputs inputs)
        {
            ReentrySimulation sim = _pool.Borrow();
            sim.Init(inputs);
            return sim;
        }

        private void Init(Inputs inputs)
        {
            _startUT = inputs.StartUT;
            _vessel = inputs.Vessel;
            _simCurves = inputs.Curves;

            _entryAttitude = inputs.EntryAttitude;
            _steeringAoA = inputs.SteeringAngle;
            _holdsEntryAttitude = _entryAttitude != default || _steeringAoA.HasValue;
            _entryPhase = true;
            _brakedByBurn = false;
            _askedAoA = _steeringAoA ?? _entryAttitude.AngleOfAttack;
            _heldAoA = _askedAoA;
            _entryPitchTorque = inputs.PitchTorque;
            _entryYawTorque = inputs.YawTorque;
            _anglesToCheck = inputs.AnglesToCheck;
            _nextStabilityCheckASL = double.PositiveInfinity;
            _failedCheckASL = double.NaN;

            _minDT = inputs.ShortestStep;
            _dt = inputs.FirstStep;
            _steps = 0;
            _maxOrbits = inputs.MaxOrbits;
            _skipsFreefall = inputs.SkipsFreefall;

            // Get a copy of the original orbit, to be more thread safe
            CelestialBody body = inputs.Orbit.referenceBody;
            _initialOrbit.UpdateFromOrbitAtUT(inputs.Orbit, _startUT, body);

            _bodyHasAtmosphere = body.atmosphere;
            _bodyRadius = body.Radius;
            _gravParameter = body.gravParameter;

            _parachuteSemiDeployMultiplier = inputs.ParachuteMultiplier;
            _multiplierHasError = inputs.MultiplierHasError;
            _kpaToAtmospheres = PhysicsGlobals.KpaToAtmospheres;

            _bodyAngularVelocity = body.angularVelocity;
            _descentSpeedPolicy = inputs.DescentSpeedPolicy;
            _brakesWithTheAir = _descentSpeedPolicy is PoweredCoastDescentSpeedPolicy;
            _decelRadius = _bodyRadius + inputs.DecelerationEndASL;
            _aerobrakedRadius = _bodyRadius + body.RealMaxAtmosphereAltitude();
            _mainBody = body;
            _bodyUp = body.bodyTransform.up;
            _sunFromBody = FlightGlobals.Bodies[0].position - body.position;
            _reentryHeatScale = HighLogic.CurrentGame.Parameters.Difficulty.ReentryHeatScale;
            SetSeasonalTemperatureBias(body);
            _maxThrustAccel = inputs.MaxThrustAcceleration;
            _exhaustVelocity = inputs.ExhaustVelocity;
            _stageDeltaV = inputs.StageDeltaV;
            _probableLandingSiteASL = inputs.LandingSiteASL;
            _probableLandingSiteRadius = _probableLandingSiteASL + _bodyRadius;
            _referenceFrame = new ReferenceFrame();
            _referenceFrame.UpdateAtCurrentTime(body);
            _orbitReenters = OrbitReenters(_initialOrbit, _startUT, inputs.DecelerationEndASL);

            // This calls some Unity function so it should be done outside the thread
            if (_orbitReenters)
            {
                _t = _startUT;
                AdvanceToFreefallEnd(_initialOrbit);
                _startX = _x;
            }

            _maxDragGees = 0;
            _deltaVExpended = 0;
            _trajectory = ListPool<AbsoluteVector>.Instance.Borrow();
            _result = Result.Borrow();
        }

        private Result _result;
        private static ulong _resultId;

        /// <summary>Once for each <see cref="Borrow" />, on any thread.</summary>
        public Result RunSimulation()
        {
            try
            {
                // What identifies the run goes in before the early return: a pooled result keeps the values of its last use.
                _result.ID = _resultId++;
                _result.Body = _mainBody;
                _result.ReferenceFrame = _referenceFrame;
                _result.InputUT = _startUT;
                _result.EndUT = _t;
                _result.ParachuteMultiplier = _parachuteSemiDeployMultiplier;
                _result.MultiplierHasError = _multiplierHasError;

                if (!_orbitReenters)
                {
                    _result.Outcome = Outcome.NO_REENTRY;
                    return _result;
                }

                _result.StartPosition = _referenceFrame.ToAbsolute(_x, _t);
                _result.EntryAttitude = _entryAttitude;
                _result.HeldEntryAoA = HeldEntryAoAAtStart();
                _result.HoldingAngles = _vessel.Aerodynamics.KnowsMoments ? _anglesToCheck : null;

                // Simulate a maximum of maxOrbits periods of a circular orbit at the entry altitude
                _maxSimulatedTime = _maxOrbits * 2.0 * Math.PI * Math.Sqrt(Math.Pow(Math.Abs(_x.magnitude), 3.0) / _gravParameter);

                RecordTrajectory();

                double maxT = _t + _maxSimulatedTime;
                while (true)
                {
                    // the path since then means nothing
                    if (_vessel.Aerodynamics.IsOutdated)
                    {
                        _result.Outcome = Outcome.ERROR;
                        break;
                    }

                    if (Landed())
                    {
                        _result.Outcome = Outcome.LANDED;
                        break;
                    }

                    if (!_result.AeroBrake && Aerobraked())
                    {
                        _result.AeroBrake = true;
                        _result.AeroBrakeUT = _t;
                        _result.AeroBrakePosition = _referenceFrame.ToAbsolute(_x, _t);
                        _result.AeroBrakeVelocity = _referenceFrame.ToAbsolute(_v, _t);
                    }

                    if (_t > maxT || Escaping() || _steps > 50000)
                    {
                        _result.Outcome = _result.AeroBrake ? Outcome.AEROBRAKED : Outcome.TIMED_OUT;
                        break;
                    }

                    BS34Step();
                    LimitSpeed();
                    RecordTrajectory();
                }

                _result.EndUT = _t;
                _result.TimeToComplete = _t - _startUT;
                _result.MaxDragGees = _maxDragGees;
                _result.DeltaVExpended = _deltaVExpended;
                _result.EndPosition = _referenceFrame.ToAbsolute(_x, _t);
                _result.EndVelocity = _referenceFrame.ToAbsolute(_v, _t);
                _result.Trajectory = _trajectory;
                _result.Steps = _steps;
            }
            catch (Exception ex)
            {
                _result.Exception = ex;
                _result.Outcome = Outcome.ERROR;
            }
            finally
            {
                // The pools are borrowed from on the main thread and aren't thread-safe: a release from this thread at the same time
                // could hand one simulated part to two simulations, which then give garbage. Give these back there.
                List<AbsoluteVector> spareTrajectory = _trajectory != _result.Trajectory ? _trajectory : null;
                SimulatedVessel vessel = _vessel;
                SimCurves simCurves = _simCurves;
                Dispatcher.InvokeAsync(() =>
                {
                    if (spareTrajectory != null)
                        ListPool<AbsoluteVector>.Instance.Release(spareTrajectory);
                    vessel?.Release();
                    simCurves.Release();
                });
            }

            return _result;
        }

        // Whether a simulation of this orbit from ut has anything to fly; called on the main thread
        public static bool OrbitReenters(Orbit initialOrbit, double ut, double decelEndAltitudeASL)
        {
            CelestialBody body = initialOrbit.referenceBody;
            double decelRadius = body.Radius + decelEndAltitudeASL;
            double aerobrakedRadius = body.Radius + body.RealMaxAtmosphereAltitude();
            if (initialOrbit.PeR >= decelRadius && initialOrbit.PeR >= aerobrakedRadius)
                return false;

            // A hyperbola's next periapsis is in the past once it is passed: on its way out and above the atmosphere and the braking
            // altitude, it never comes back down.
            if (initialOrbit.eccentricity >= 1)
            {
                Vector3d pos = initialOrbit.WorldBCIPositionAtUT(ut);
                if (Vector3d.Dot(pos, initialOrbit.WorldOrbitalVelocityAtUT(ut)) > 0 && pos.magnitude > Math.Max(decelRadius, aerobrakedRadius))
                    return false;
            }

            return true;
        }

        private bool Landed() => _x.magnitude < _probableLandingSiteRadius;

        private bool Aerobraked() => _bodyHasAtmosphere && _x.magnitude > _aerobrakedRadius && Vector3d.Dot(_x, _v) > 0;

        private bool Escaping()
        {
            double escapeVel = Math.Sqrt(2 * _gravParameter / _x.magnitude);
            return _bodyHasAtmosphere && _v.magnitude > escapeVel && Vector3d.Dot(_x, _v) > 0;
        }

        private void AdvanceToFreefallEnd(Orbit initialOrbit)
        {
            _t = FindFreefallEndTime(initialOrbit);

            _x = initialOrbit.WorldBCIPositionAtUT(_t);
            _v = initialOrbit.WorldOrbitalVelocityAtUT(_t);

            if (double.IsNaN(_v.magnitude))
            {
                //For eccentricities close to 1, the Orbit class functions are unreliable and
                //v may come out as NaN. If that happens we estimate v from conservation
                //of energy and the assumption that v is vertical (since ecc. is approximately 1).

                //0.5 * v^2 - GM / r = E   =>    v = sqrt(2 * (E + GM / r))
                double mu = initialOrbit.referenceBody.gravParameter;
                double e = -mu / (2 * initialOrbit.semiMajorAxis);
                _v = Math.Sqrt(Math.Abs(2 * (e + mu / _x.magnitude))) * _x.normalized;
                if (initialOrbit.MeanAnomalyAtUT(_t) > Math.PI) _v *= -1;
            }
        }

        //A binary search for the first UT, from the start to the next periapsis, at which FreefallEnded is true
        private double FindFreefallEndTime(Orbit initialOrbit)
        {
            if (!_skipsFreefall || FreefallEnded(initialOrbit, _t))
            {
                return _t;
            }

            double lowerUT = _t;
            double upperUT = initialOrbit.NextPeriapsisTime(_t);

            const double PRECISION = 1.0;
            while (upperUT - lowerUT > PRECISION)
            {
                double testUT = (upperUT + lowerUT) / 2;
                if (FreefallEnded(initialOrbit, testUT)) upperUT = testUT;
                else lowerUT = testUT;
            }

            return (upperUT + lowerUT) / 2;
        }

        //Freefall orbit ends when either
        // - we enter the atmosphere, or
        // - our vertical velocity is negative and either
        //    - we've landed or
        //    - the descent speed policy says to start braking
        private bool FreefallEnded(Orbit initialOrbit, double ut)
        {
            Vector3d pos = initialOrbit.WorldBCIPositionAtUT(ut);
            Vector3d surfaceVelocity = SurfaceVelocity(pos, initialOrbit.WorldOrbitalVelocityAtUT(ut));

            if (pos.magnitude < _aerobrakedRadius) return true;
            if (Vector3d.Dot(surfaceVelocity, initialOrbit.Up(ut)) > 0) return false;
            if (pos.magnitude < _decelRadius) return true;
            if (_descentSpeedPolicy != null && surfaceVelocity.magnitude > _descentSpeedPolicy.MaxAllowedSpeed(pos, surfaceVelocity)) return true;
            return false;
        }

        // Bogacki–Shampine method
        private void BS34Step()
        {
            bool repeatWithSmallerStep;

            Vector3d startAirVelocity = SurfaceVelocity(_x, _v);
            Airflow startAir = AirAt(_x, startAirVelocity, out double startSpeedOfSound);

            _pitchCommand = 0;
            if (_bodyHasAtmosphere)
            {
                if (_entryPhase && _holdsEntryAttitude)
                    HoldEntryAttitude(startAirVelocity, startAir);

                // at the angle just chosen, and before the trials below, which start from the wings as they are here
                _vessel.Aerodynamics.StepTo(LocalVelocity(startAirVelocity), startAir);

                if (_entryPhase)
                    CheckStability(startAirVelocity, startAir);
            }

            Vector3d startAccel = StartAccel(startAirVelocity, startAir, startSpeedOfSound);

            const double TOL = 0.01;
            const double D9 = 1d / 9d;
            const double D24 = 1d / 24d;

            do
            {
                _steps++;
                ActiveStep = _steps;
                ActiveDt = _dt;
                repeatWithSmallerStep = false;
                Vector3d errorv;
                // Perform the calculation
                Vector3d dx;
                Vector3d dv;
                {
                    Vector3d dv1 = _dt * startAccel;
                    Vector3d dx1 = _dt * _v;

                    Vector3d dv2 = _dt * TotalAccel(_x + 0.5 * dx1, _v + 0.5 * dv1);
                    Vector3d dx2 = _dt * (_v + 0.5 * dv1);

                    Vector3d dv3 = _dt * TotalAccel(_x + 0.75 * dx2, _v + 0.75 * dv2);
                    Vector3d dx3 = _dt * (_v + 0.75 * dv2);

                    Vector3d dv4 = _dt * TotalAccel(_x + 2 * D9 * dx1 + 3 * D9 * dx2 + 4 * D9 * dx3, _v + 2 * D9 * dv1 + 3 * D9 * dv2 + 4 * D9 * dv3);

                    dx = (2 * dx1 + 3 * dx2 + 4 * dx3) * D9;
                    dv = (2 * dv1 + 3 * dv2 + 4 * dv3) * D9;

                    Vector3d zv = (7 * dv1 + 6 * dv2 + 8 * dv3 + 3 * dv4) * D24;
                    errorv = zv - dv;
                }


                // Consider opening the parachutes. If we do open them, and the dt is not as small as it could be, make it smaller and repeat,
                Vector3 xForChuteSim = _x + dx;
                double altASL = xForChuteSim.magnitude - _bodyRadius;
                double altAGL = altASL - _probableLandingSiteASL;
                double pressure = Pressure(xForChuteSim);

                Vector3d airVel = SurfaceVelocity(xForChuteSim, _v + dv);
                double airDensity = AirDensity(xForChuteSim, altASL);
                double speedOfSound = _mainBody.GetSpeedOfSound(pressure, airDensity);
                double velocity = airVel.magnitude;
                double mach = Math.Min(velocity / speedOfSound, 50f);
                // the chutes test the vessel's external temperature: the air's, or the shock's when it is hotter, as stock's
                double shockTemp = Math.Max(GetTemperature(xForChuteSim, altASL), _mainBody.ShockTemperature(velocity, mach, _reentryHeatScale));
                double verticalSpeed = Vector3d.Dot(airVel, (_x + dx).normalized);

                // check if the parachute will open in the next frame or if that frame will be underground
                var chuteConditions = new ChuteConditions
                {
                    Altitude      = altAGL,
                    AltitudeASL   = altASL,
                    PressurekPa   = pressure,
                    PressureAtm   = pressure * _kpaToAtmospheres,
                    Temperature   = shockTemp,
                    VerticalSpeed = verticalSpeed,
                    Mach          = mach,
                    Density       = airDensity
                };
                bool willChutesOpen = altASL < _probableLandingSiteASL ||
                    _vessel.WillChutesDeploy(chuteConditions, _t, _parachuteSemiDeployMultiplier);

                // The airbrakes open by the rule of the landing autopilot (OpenAirbrakes), but for the temperature of their skin, which isn't
                // simulated: with a skin that is still hot they open earlier here than in the landing.
                bool inTheAir = altASL < _mainBody.atmosphereDepth;
                bool slower = _brakedByBurn || velocity < SurfaceVelocity(_x, _v).magnitude;
                bool slowingDown = inTheAir && verticalSpeed < 0 && slower;
                bool willAirbrakesChange = _vessel.Aerodynamics.WillAirbrakesChange(shockTemp, slowingDown, _t + _dt);
                bool needsSmallStep = willChutesOpen || willAirbrakesChange;

                double nextDT;
                double errorMagnitude = Math.Max(errorv.magnitude, 10e-6);
                if (!needsSmallStep)
                {
                    nextDT = _dt * 0.9 * Math.Pow(TOL / errorMagnitude, 1 / 3d);
                }
                else
                {
                    // The chute or the airbrake will open at the next dt so we want to make it shorter so they don't
                    // until we have dt = min_dt and we can safely open them
                    // The same system avoids skiping the ground with a large dt
                    nextDT = _dt * 0.5;
                }

                // I don't see how it could append but it has shown up...
                if (double.IsNaN(nextDT))
                    nextDT = _minDT;

                nextDT = Math.Max(nextDT, _minDT);
                nextDT = Math.Min(nextDT, 10);

                double sqrStartDist = (_x - _startX).sqrMagnitude;
                // The first 1km is always high precision
                if (sqrStartDist < 1000 * 1000)
                    nextDT = Math.Min(nextDT, 0.02);
                else if (sqrStartDist < 5000 * 5000)
                    nextDT = Math.Min(nextDT, 0.5);
                else if (sqrStartDist < 10000 * 10000)
                    nextDT = Math.Min(nextDT, 1);

                // Braking to the descent speed policy in vacuum: LimitSpeed acts once per step, outside the error estimate, so the
                // step grows to its cap and one step can cross the deceleration end from hundreds of meters above it, where the
                // policy has no limit left: the rest of the descent then falls unbraked, and where that happens moves from run to
                // run. Each step goes at most a tenth of the height left above the deceleration end.
                if (_descentSpeedPolicy != null && !_bodyHasAtmosphere)
                {
                    double heightLeft = (_x + dx).magnitude - _decelRadius;
                    double speed = (_v + dv).magnitude;
                    // below it the final descent brakes once per step too (FinalDescent below); without speed there is no cap
                    double cap = heightLeft > 0 ? 0.1 * heightLeft / speed : 0.2;
                    nextDT = Math.Min(nextDT, Math.Max(_minDT, cap));
                }

                // FinalDescentInAir brakes once per step too. Each step goes at most a tenth of the height left above the ground, also above
                // the deceleration end: a longer one could cross it, and start the braking too low.
                if (_brakesWithTheAir)
                {
                    double heightLeft = (_x + dx).magnitude - _probableLandingSiteRadius;
                    double speed = SurfaceVelocity(_x + dx, _v + dv).magnitude;
                    nextDT = Math.Min(nextDT, Math.Max(_minDT, 0.1 * heightLeft / speed));
                }

                if ((errorMagnitude > TOL || needsSmallStep) && _dt > _minDT)
                {
                    _dt = nextDT;
                    repeatWithSmallerStep = true;
                }
                else
                {
                    _maxDragGees = Math.Max(_maxDragGees, _lastRecordedDrag.magnitude / 9.81f);
                    bool parachutesDeploying = _vessel.Simulate(chuteConditions, _t, _parachuteSemiDeployMultiplier);
                    _vessel.Aerodynamics.StepAirbrakes(shockTemp, slowingDown, _t + _dt);
                    if (parachutesDeploying) _entryPhase = false; // the landing turns retrograde under its parachutes
                    _x += dx;
                    _v += dv;
                    _t += _dt;
                    // If a parachute is opening we need to lower dt to make sure we capture the opening sequence properly
                    _dt = parachutesDeploying ? _minDT : nextDT;
                }
            } while (repeatWithSmallerStep);
        }

        // The last LimitSpeed braked. A step of BS34Step doesn't have that burn: the vessel can speed up in it and still get slower.
        private bool _brakedByBurn;

        //enforce the descent speed policy
        private void LimitSpeed()
        {
            _brakedByBurn = false;
            if (_descentSpeedPolicy == null) return;

            Vector3d surfaceVel = SurfaceVelocity(_x, _v);
            // the landing builds its policy each tick from the thrust acceleration of that tick, which grows as the burn spends mass
            double thrustAccel = ThrustAccelNow();

            bool belowDecelerationEnd = _x.magnitude < _decelRadius;
            if (belowDecelerationEnd && !_bodyHasAtmosphere)
            {
                FinalDescent(surfaceVel, thrustAccel);
                return;
            }

            if (belowDecelerationEnd && _brakesWithTheAir)
            {
                FinalDescentInAir(surfaceVel, thrustAccel);
                return;
            }

            double maxAllowedSpeed = _descentSpeedPolicy is IThrustDescentSpeedPolicy thrustPolicy
                ? thrustPolicy.MaxAllowedSpeed(_x, surfaceVel, thrustAccel)
                : _descentSpeedPolicy.MaxAllowedSpeed(_x, surfaceVel);
            if (surfaceVel.magnitude > maxAllowedSpeed)
            {
                double dV = Math.Min(surfaceVel.magnitude - maxAllowedSpeed, _dt * thrustAccel);
                Brake(surfaceVel - dV * surfaceVel.normalized, dV);
            }
        }

        // Applies a burn of dV that left the surface velocity at surfaceVel: the landing turns retrograde.
        private void Brake(Vector3d surfaceVel, double dV)
        {
            _entryPhase   = false;
            _brakedByBurn = true;
            _deltaVExpended += dV;
            _v = surfaceVel + Vector3d.Cross(_bodyAngularVelocity, _x);
        }

        // Below the deceleration end in vacuum the landing kills the horizontal speed (KillHorizontalVelocity, or FinalDescent with
        // more than 5 m/s of it: full thrust retrograde), then comes down on FinalDescent's profile (FinalDescent.ProfileSpeed).
        // Without this the simulation fell from the deceleration end with the speed it had, and
        // its point lay downrange of where the landing comes down.
        private void FinalDescent(Vector3d surfaceVel, double thrustAccel)
        {
            Vector3d up = _x.normalized;
            double vertical = Vector3d.Dot(surfaceVel, up);
            Vector3d horizontal = surfaceVel - vertical * up;
            double burn = _dt * thrustAccel;
            double dV;

            if (horizontal.magnitude > 5)
            {
                dV = Math.Min(surfaceVel.magnitude, burn);
                surfaceVel -= dV * surfaceVel.normalized;
            }
            else
            {
                double g = _gravParameter / _x.sqrMagnitude;
                double height = Math.Max(_x.magnitude - _probableLandingSiteRadius, 0);
                double profileSpeed = Landing.FinalDescent.ProfileSpeed(height, thrustAccel - g, 0);
                // the horizontal speed left goes first, then the vertical speed down to the profile's (none when slower)
                double dH = Math.Min(horizontal.magnitude, burn);
                double dVert = Math.Min(Math.Max(-vertical - profileSpeed, 0), burn - dH);
                surfaceVel -= dH * horizontal.normalized;
                surfaceVel += dVert * up;
                dV = dH + dVert;
            }

            if (dV <= 0) return;
            Brake(surfaceVel, dV);
        }

        // Below the deceleration end, a landing that brakes with the air falls on until the speed is the most the engine can still stop
        // above the ground, and brakes from there (FinalDescent's step above its last 300 m). An engine weaker than gravity burns all the way.
        private void FinalDescentInAir(Vector3d surfaceVel, double thrustAccel)
        {
            double g = _gravParameter / _x.sqrMagnitude;
            double maxAllowedSpeed = thrustAccel > g
                ? new GravityTurnDescentSpeedPolicy(_probableLandingSiteRadius, g, thrustAccel).MaxAllowedSpeed(_x, surfaceVel)
                : 0;

            double dV = Math.Min(surfaceVel.magnitude - maxAllowedSpeed, _dt * thrustAccel);
            // a vessel that doesn't burn keeps its attitude
            if (dV > 0)
                Brake(surfaceVel - dV * surfaceVel.normalized, dV);
        }

        private double ThrustAccelNow() =>
            _exhaustVelocity > 0
                ? _maxThrustAccel * Math.Exp(Math.Min(_deltaVExpended, _stageDeltaV) / _exhaustVelocity)
                : _maxThrustAccel;

        private void RecordTrajectory() => _trajectory.Add(_referenceFrame.ToAbsolute(_x, _t));

        private Vector3d TotalAccel(Vector3d pos, Vector3d vel)
        {
            Vector3d airVel = SurfaceVelocity(pos, vel);
            Airflow air = AirAt(pos, airVel, out _);
            AirForces(pos, airVel, air, out Vector3d drag, out Vector3d lift);
            return GravAccel(pos) + (drag + CanopyDrag(airVel, air) + lift) / _vessel.totalMass;
        }

        // the same where the step starts, which is recorded
        private Vector3d StartAccel(Vector3d airVel, in Airflow air, double speedOfSound)
        {
            AirForces(_x, airVel, air, out Vector3d drag, out Vector3d lift);

            if (_steps == 0)
            {
                _result.Prediction.FirstDrag = drag.magnitude / 9.81;
                _result.Prediction.FirstLift = lift.magnitude / 9.81;
                _result.Prediction.Mach = air.Mach;
                _result.Prediction.SpeedOfSound = speedOfSound;
                _result.Prediction.DynamicPressurekPa = air.DynamicPressurekPa;
            }

            Vector3d dragAccel = (drag + CanopyDrag(airVel, air)) / _vessel.totalMass;
            _lastRecordedDrag = dragAccel;

            return GravAccel(_x) + dragAccel + lift / _vessel.totalMass;
        }

        private Vector3d GravAccel(Vector3d pos) => -(_gravParameter / pos.sqrMagnitude) * pos.normalized;

        // the canopies outside the drag cubes: a mod applies their drag, without stock's drag curves
        private Vector3d CanopyDrag(Vector3d airVel, in Airflow air) => -airVel.normalized * (air.DynamicPressurekPa * _vessel.CanopyDragArea);

        private Airflow AirAt(Vector3d pos, Vector3d airVel, out double speedOfSound)
        {
            double altitude = pos.magnitude - _bodyRadius;
            double pressure = StaticPressure(altitude);
            double density = FlightGlobals.getAtmDensity(pressure, GetTemperature(pos, altitude), _mainBody);
            speedOfSound = _mainBody.GetSpeedOfSound(pressure, density);

            double speed = airVel.magnitude;
            float mach = Mathf.Min((float)(speed / speedOfSound), 50f);
            double dynamicPressurekPa = 0.0005 * density * speed * speed;
            double pseudoReynolds = density * speed;
            double dragFactor = _simCurves.DragCurvePseudoReynolds.Evaluate((float)pseudoReynolds);
            return new Airflow(altitude, dynamicPressurekPa, mach, dragFactor);
        }

        // without CanopyDrag, in kN
        private void AirForces(Vector3d pos, Vector3d airVel, in Airflow air, out Vector3d drag, out Vector3d lift)
        {
            drag = Vector3d.zero;
            lift = Vector3d.zero;
            if (!_bodyHasAtmosphere)
                return;

            Vector3d localVelocity = LocalVelocity(airVel);

            // nothing holds the roll of a vessel that only follows the airflow
            QuaternionD vesselToWorld = HoldsEntryAttitudeIn(airVel)
                ? RotationOf(AttitudeIn(airVel), airVel, pos)
                : (QuaternionD)Quaternion.FromToRotation(localVelocity, airVel);

            Vector3d force = vesselToWorld * _vessel.Aerodynamics.Force(localVelocity, air, _pitchCommand);
            drag = Vector3d.Project(force, airVel);
            lift = force - drag;
        }

        // without speed there is no airflow to hold an angle to
        private bool HoldsEntryAttitudeIn(Vector3d airVel) => _holdsEntryAttitude && _entryPhase && airVel.sqrMagnitude >= 1e-6;

        private EntryAttitude AttitudeIn(Vector3d airVel) => HoldsEntryAttitudeIn(airVel) ? _entryAttitude.WithAngle(_heldAoA) : default;

        // through the air, in the vessel's own frame, at the attitude it has at this step
        private Vector3d LocalVelocity(Vector3d airVel) => airVel.magnitude * AttitudeIn(airVel).FlowDirection;

        // from the vessel's frame (up is the nose, forward is the belly) to the world's
        private static QuaternionD RotationOf(EntryAttitude attitude, Vector3d airVel, Vector3d up)
        {
            attitude.Axes(airVel, up, out Vector3d nose, out Vector3d top);
            return QuaternionD.LookRotation(-top, nose);
        }

        // the vessel's velocity in its own frame, at an angle of attack of the entry
        private Vector3d EntryVelocity(double speed, double angle) => speed * _entryAttitude.WithAngle(angle).FlowDirection;

        // for the angles of attack of the entry
        private PitchBalance BalanceIn(double speed, Airflow air) =>
            new PitchBalance(angle => _vessel.Aerodynamics.PitchMoments(EntryVelocity(speed, angle), air, _entryPitchTorque));

        // The angle of attack the vessel holds here, and the pitch command it takes
        private void HoldEntryAttitude(Vector3d airVel, in Airflow air)
        {
            bool steers = _steeringAoA.HasValue && RangeSteering.HasTrack(airVel, _x);
            _askedAoA = steers ? _steeringAoA.Value : _entryAttitude.AngleOfAttack;

            double speed = airVel.magnitude;
            PitchBalance balance = BalanceIn(speed, air);
            _heldAoA = HeldAngle(balance, _askedAoA, speed, air);
            _pitchCommand = _vessel.Aerodynamics.HasPitchControls ? balance.Command(_heldAoA) : 0;
        }

        // The angle of attack the vessel holds when asked for one, with its control surfaces and its torque against the moment of the air. As
        // the air thickens the moment wins, and the vessel turns until it can hold: a capsule sinks towards its trim, with less lift than the
        // angle asked for gives (a Mk1 pod at 15 degrees held about 8 at 30 km on 3.2x Kerbin). A vessel that no angle holds tips over, which
        // isn't simulated: it is taken at the angle asked for, and so is one whose moments aren't known.
        private double HeldAngle(PitchBalance balance, double asked, double speed, in Airflow air)
        {
            IAerodynamics aerodynamics = _vessel.Aerodynamics;
            bool hasMoments = aerodynamics.KnowsMoments && air.DynamicPressurekPa > 0 && speed >= 1;
            if (!hasMoments)
                return asked;

            // along the airflow, or with nothing to hold it, a vessel without control surfaces is taken at the angle asked for
            bool mayBeHeld = aerodynamics.HasPitchControls || (asked != 0 && _entryPitchTorque > 0);
            return mayBeHeld ? balance.HeldAngle(asked) : asked;
        }

        // what the vessel can hold of the entry attitude's angle of attack where the run starts; NaN without an entry attitude
        private double HeldEntryAoAAtStart()
        {
            if (!_bodyHasAtmosphere || !_holdsEntryAttitude) return double.NaN;

            Vector3d airVel = SurfaceVelocity(_x, _v);
            double speed = airVel.magnitude;
            Airflow air = AirAt(_x, airVel, out _);
            return HeldAngle(BalanceIn(speed, air), _entryAttitude.AngleOfAttack, speed, air);
        }

        private void CheckStability(Vector3d airVel, in Airflow air)
        {
            if (!_vessel.Aerodynamics.KnowsMoments || air.Altitude > _nextStabilityCheckASL || air.DynamicPressurekPa < STABILITY_LEAST_PRESSURE)
                return;
            _nextStabilityCheckASL = air.Altitude - STABILITY_INTERVAL;

            double speed = airVel.magnitude;
            PitchBalance balance = BalanceIn(speed, air);
            WarnWhenUnstable(balance, speed, air);
            WarnWhenNotHeld(air.Altitude);
            if (_anglesToCheck != null)
                RemoveAnglesNotHeld(_anglesToCheck, balance, speed, air);
        }

        // One failed check alone isn't a warning: the vessel is through that kilometre before it turns far.
        private void WarnWhenUnstable(PitchBalance balance, double speed, in Airflow air)
        {
            if (balance.ComesBack(_heldAoA) && ComesBackInYaw(_heldAoA, speed, air))
                _failedCheckASL = double.NaN;
            else if (double.IsNaN(_failedCheckASL))
                _failedCheckASL = air.Altitude;
            else if (double.IsNaN(_result.UnstableFromASL))
                _result.UnstableFromASL = _failedCheckASL;
        }

        private void WarnWhenNotHeld(double altitude)
        {
            bool isFarOff = Math.Abs(_heldAoA - _askedAoA) > WARN_WHEN_OFF_BY;
            if (isFarOff && double.IsNaN(_result.NotHeldFromASL))
                _result.NotHeldFromASL = altitude;
        }

        private void RemoveAnglesNotHeld(List<double> angles, PitchBalance balance, double speed, Airflow air)
        {
            // a vessel without controls only has to come back: it flies at its own balance, which moves with the speed
            bool hasControls = _entryPitchTorque > 0 || _vessel.Aerodynamics.HasPitchControls;
            angles.RemoveAll(angle =>
            {
                bool heldInPitch = hasControls ? balance.Holds(angle) : balance.ComesBack(angle);
                return !heldInPitch || !ComesBackInYaw(angle, speed, air);
            });
        }

        // PitchBalance.ComesBack about the axis through the belly, with the reaction wheels and the RCS alone. True when it isn't known.
        private bool ComesBackInYaw(double angle, double speed, in Airflow air)
        {
            Vector3d localVelocity = EntryVelocity(speed, angle);
            Vector3d fromOneSide = QuaternionD.AngleAxis(-PitchBalance.DISTURBANCE, Vector3d.forward) * localVelocity;
            Vector3d fromTheOther = QuaternionD.AngleAxis(PitchBalance.DISTURBANCE, Vector3d.forward) * localVelocity;
            double? oneMoment = _vessel.Aerodynamics.YawMoment(fromOneSide, air);
            double? otherMoment = _vessel.Aerodynamics.YawMoment(fromTheOther, air);
            if (oneMoment == null || otherMoment == null)
                return true;

            return oneMoment.Value - _entryYawTorque < 0 && otherMoment.Value + _entryYawTorque > 0;
        }

        private double Pressure(Vector3d pos)
        {
            double altitude = pos.magnitude - _bodyRadius;
            return StaticPressure(altitude);
        }

        private Vector3d SurfaceVelocity(Vector3d pos, Vector3d vel) =>
            //if we're low enough, calculate the airspeed properly:
            vel - Vector3d.Cross(_bodyAngularVelocity, pos);

        private double AirDensity(Vector3d pos, double altitude)
        {
            double pressure = StaticPressure(altitude);
            double temp = GetTemperature(pos, altitude);

            return FlightGlobals.getAtmDensity(pressure, temp, _mainBody);
        }

        private double StaticPressure(double altitude)
        {
            if (!_mainBody.atmosphere)
                return 0;

            if (altitude >= _mainBody.atmosphereDepth)
                return 0;

            if (_mainBody.atmosphereUsePressureCurve)
            {
                if (_mainBody.atmospherePressureCurveIsNormalized)
                    return Mathf.Lerp(0f, (float)_mainBody.atmospherePressureSeaLevel,
                        _simCurves.AtmospherePressureCurve.Evaluate((float)(altitude / _mainBody.atmosphereDepth)));

                return _simCurves.AtmospherePressureCurve.Evaluate((float)altitude);
            }

            return _mainBody.atmospherePressureSeaLevel *
                Math.Pow(1 - _mainBody.atmosphereTemperatureLapseRate * altitude / _mainBody.atmosphereTemperatureSeaLevel,
                    _mainBody.atmosphereGasMassLapseRate);
        }

        // CelestialBody.GetAtmoThermalStats's seasonal terms, read on the main thread
        private void SetSeasonalTemperatureBias(CelestialBody body)
        {
            _axialTemperatureSunBias = 0;
            _eccentricityTemperatureBias = 0;

            CelestialBody sun = FlightGlobals.Bodies[0];
            if (!body.atmosphere || body == sun)
                return;

            CelestialBody bodyAroundSun = CelestialBody.GetBodyReferencing(body, sun);
            Orbit orbit = bodyAroundSun?.orbit;
            if (orbit == null)
                return;

            float trueAnomalyDegrees = ((float)orbit.trueAnomaly * Mathf.Rad2Deg + 360f) % 360f;
            _axialTemperatureSunBias = body.axialTemperatureSunBiasCurve.Evaluate(trueAnomalyDegrees);
            if (orbit.eccentricity != 0)
                _eccentricityTemperatureBias = body.eccentricityTemperatureBiasCurve.Evaluate((float)((orbit.radius - orbit.PeR) / (orbit.ApR - orbit.PeR)));
        }

        // Lifted from the Trajectories mod, with the terms of stock's CelestialBody.GetAtmoThermalStats.
        private double GetTemperature(Vector3d position, double altitude)
        {
            if (!_mainBody.atmosphere)
                return PhysicsGlobals.SpaceTemperature;

            if (altitude > _mainBody.atmosphereDepth)
                return PhysicsGlobals.SpaceTemperature;

            Vector3 up = position.normalized;
            float polarAngle = (float)SafeAcos(Vector3.Dot(_bodyUp, up));
            if (polarAngle > Mathf.PI * 0.5f)
            {
                polarAngle = Mathf.PI - polarAngle;
            }

            float time = (Mathf.PI * 0.5f - polarAngle) * Mathf.Rad2Deg;

            Vector3 sunVector = (_sunFromBody - position).normalized;
            Vector3 bodyUp = _bodyUp;
            float sunAxialDot = Vector3.Dot(sunVector, bodyUp);
            float bodyPolarAngle = (float)SafeAcos(Vector3.Dot(bodyUp, up));
            float sunPolarAngle = (float)SafeAcos(sunAxialDot);
            float sunBodyMaxDot = (1.0f + Mathf.Cos(sunPolarAngle - bodyPolarAngle)) * 0.5f;
            float sunBodyMinDot = (1.0f + Mathf.Cos(sunPolarAngle + bodyPolarAngle)) * 0.5f;
            float sunDotCorrected = (1.0f + Vector3.Dot(sunVector,
                Quaternion.AngleAxis(45f * Mathf.Sign((float)_mainBody.rotationPeriod), bodyUp) * up)) * 0.5f;
            // stock's day-night fraction, with its fallback where the range is too small (at the poles)
            float sunBodyDotRange = sunBodyMaxDot - sunBodyMinDot;
            float sunDotNormalized;
            if (sunBodyDotRange > 0.001f)
            {
                sunDotNormalized = (sunDotCorrected - sunBodyMinDot) / sunBodyDotRange;
                if (float.IsNaN(sunDotNormalized))
                    sunDotNormalized = sunDotCorrected > 0.5f ? 1f : 0f;
            }
            else
            {
                sunDotNormalized = sunBodyMinDot + sunBodyDotRange * 0.5f;
            }

            // the axial term is the season's bias, scaled by the latitude
            double atmosphereTemperatureOffset = _simCurves.LatitudeTemperatureBiasCurve.Evaluate(time) +
                (double)_simCurves.LatitudeTemperatureSunMultCurve.Evaluate(time) * sunDotNormalized +
                _axialTemperatureSunBias * _simCurves.AxialTemperatureSunMultCurve.Evaluate(time) +
                _eccentricityTemperatureBias;

            double temperature;
            if (!_mainBody.atmosphereUseTemperatureCurve)
            {
                temperature = _mainBody.atmosphereTemperatureSeaLevel - _mainBody.atmosphereTemperatureLapseRate * altitude;
            }
            else
            {
                temperature = !_mainBody.atmosphereTemperatureCurveIsNormalized
                    ? _simCurves.AtmosphereTemperatureCurve.Evaluate((float)altitude)
                    : UtilMath.Lerp(_simCurves.SpaceTemperature, _mainBody.atmosphereTemperatureSeaLevel,
                        _simCurves.AtmosphereTemperatureCurve.Evaluate((float)(altitude / _mainBody.atmosphereDepth)));
            }

            temperature += _simCurves.AtmosphereTemperatureSunMultCurve.Evaluate((float)altitude) * atmosphereTemperatureOffset;

            return temperature;
        }

        /// <summary>
        ///     How a run ended. After ERROR the rest of the result means nothing. It has an exception, or none when the aerodynamics of the run
        ///     stopped being the vessel's on the way.
        /// </summary>
        public enum Outcome { LANDED, AEROBRAKED, TIMED_OUT, NO_REENTRY, ERROR }

        public struct Prediction
        {
            // debuging
            public double FirstDrag;
            public double FirstLift;
            public double SpeedOfSound;
            public double Mach;
            public double DynamicPressurekPa;
        }

        public class Result
        {
            public int Steps;

            public ulong ID; // give each set of results a new id so we can check to see if the result has changed.
            public int Generation; // the predictor's generation of the run (ReentrySimulation.Generation)
            public Outcome Outcome;
            public Exception Exception;

            public CelestialBody Body;
            public ReferenceFrame ReferenceFrame;
            public double InputUT; // the time the run started from; another mod reads it
            public double EndUT;
            public double TimeToComplete; // from InputUT to EndUT; for other mods, like EndVelocity and EndOrbit()

            public AbsoluteVector StartPosition;
            public AbsoluteVector EndPosition;
            public AbsoluteVector EndVelocity;

            public bool AeroBrake;
            public double AeroBrakeUT;
            public AbsoluteVector AeroBrakePosition;
            public AbsoluteVector AeroBrakeVelocity;

            public double EndASL;
            public List<AbsoluteVector> Trajectory;

            /// <summary>
            ///     The altitude, in m, below which a small disturbance can turn the vessel away from its entry attitude for good: where
            ///     <see cref="PitchBalance.ComesBack" />, or the same in yaw, started to fail, twice in a row. NaN when it stays all the way down.
            /// </summary>
            public double UnstableFromASL = double.NaN;

            /// <summary>
            ///     The altitude, in m, below which the air turns the vessel to another angle of attack than the one asked for; NaN when it holds
            ///     that one all the way down.
            /// </summary>
            public double NotHeldFromASL = double.NaN;

            /// <summary>
            ///     Of <see cref="Inputs.AnglesToCheck" />, those the vessel holds all the way down (<see cref="PitchBalance.Holds" />),
            ///     in the same order. One failed check leaves an angle out: an angle picked for the player needs more margin than one the
            ///     player picked. Null when there were none to check, or when the run couldn't check them: it didn't know what turns the vessel
            ///     (<see cref="IAerodynamics.KnowsMoments" />).
            /// </summary>
            public List<double> HoldingAngles;

            /// <summary>The one the run was given.</summary>
            public EntryAttitude EntryAttitude;

            /// <summary>
            ///     What the vessel can hold of its angle of attack where the run started, in degrees; NaN when it only follows the airflow.
            /// </summary>
            public double HeldEntryAoA = double.NaN;

            public double MaxDragGees;
            public double DeltaVExpended;

            public bool MultiplierHasError;
            public double ParachuteMultiplier;

            private static readonly Pool<Result> _pool = new Pool<Result>(Create, Reset);

            private static Result Create() => new Result();

            public void Release()
            {
                if (Trajectory != null)
                    ListPool<AbsoluteVector>.Instance.Release(Trajectory);
                Trajectory = null;
                Exception = null;
                _pool.Release(this);
            }

            // The pool hands an object back as it was released: clear everything, so no field of an earlier run leaks into a run
            // that returns before writing it.
            private static void Reset(Result obj)
            {
                obj.Steps = 0;
                obj.ID = 0;
                obj.Outcome = default;
                obj.Exception = null;
                obj.Body = null;
                obj.ReferenceFrame = null;
                obj.InputUT = 0;
                obj.EndUT = 0;
                obj.TimeToComplete = 0;
                obj.StartPosition = default;
                obj.EndPosition = default;
                obj.EndVelocity = default;
                obj.AeroBrake = false;
                obj.AeroBrakeUT = 0;
                obj.AeroBrakePosition = default;
                obj.AeroBrakeVelocity = default;
                obj.EndASL = 0;
                obj.EntryAttitude = default;
                obj.HeldEntryAoA = double.NaN;
                obj.Trajectory = null;
                obj.UnstableFromASL = double.NaN;
                obj.NotHeldFromASL = double.NaN;
                obj.HoldingAngles = null;
                obj.MaxDragGees = 0;
                obj.DeltaVExpended = 0;
                obj.MultiplierHasError = false;
                obj.ParachuteMultiplier = 0;
                obj.Prediction = default;
            }

            public static Result Borrow()
            {
                Result result = _pool.Borrow();
                return result;
            }

            // debuging
            public Prediction Prediction;

            public Vector3d RelativeEndPosition() => WorldEndPosition() - Body.position;

            public Vector3d WorldEndPosition() => ReferenceFrame.WorldPositionAtCurrentTime(EndPosition);

            private Vector3d WorldEndVelocity() => ReferenceFrame.WorldVelocityAtCurrentTime(EndVelocity);

            public Orbit EndOrbit() => MuUtils.OrbitFromStateVectors(WorldEndPosition(), WorldEndVelocity(), Body, EndUT);

            public Vector3d WorldAeroBrakePosition() => ReferenceFrame.WorldPositionAtCurrentTime(AeroBrakePosition);

            public Vector3d WorldAeroBrakeVelocity() => ReferenceFrame.WorldVelocityAtCurrentTime(AeroBrakeVelocity);

            public Orbit AeroBrakeOrbit() => MuUtils.OrbitFromStateVectors(WorldAeroBrakePosition(), WorldAeroBrakeVelocity(), Body, EndUT);

            // the frame the coast's points are made in, now: an absolute vector names a point on the body and a time, whatever frame made it
            private readonly ReferenceFrame _nowFrame = new ReferenceFrame();

            // in space, ending on the landing point (see ReferenceFrame.WorldPositionToDraw); otherwise over the ground as it is now
            private Vector3d Position(AbsoluteVector absolute, bool world, double now) =>
                world ? ReferenceFrame.WorldPositionToDraw(absolute, now, Share(absolute.UT, now)) : ReferenceFrame.BodyPositionAtCurrentTime(absolute);

            // the share of the time from now to the end that is left at ut: 1 at now, 0 at the end
            private double Share(double ut, double now) => EndUT > now ? UtilMath.Clamp((EndUT - ut) / (EndUT - now), 0, 1) : 0;

            /// <summary>
            ///     The path to draw, in world coordinates, from the vessel at <paramref name="now" /> to the end, a point every
            ///     <paramref name="timeStep" /> seconds: the vessel's position, the coast on its current <paramref name="orbit" /> until
            ///     the simulated path starts (a run in vacuum skips the coast and records from the braking on), then the simulated path
            ///     from now on (what the vessel has flown since the run started is left out). The run started from the state of its
            ///     start, so the vessel can be elsewhere now (it burned since): the gap between the vessel and the path at now is spread
            ///     over the path, all of it at the vessel and none at the end, so the line leaves from the vessel and still ends on the
            ///     landing point. <paramref name="world" />: the path in space, which also ends on the landing point (see
            ///     <see cref="ReferenceFrame.WorldPositionToDraw" />); otherwise the path over the ground as it is now.
            /// </summary>
            public Disposable<List<Vector3d>> TrajectoryFromNow(Orbit orbit, Vector3d vesselPosition, double now, double timeStep, bool world)
            {
                Disposable<List<Vector3d>> ret = ListPool<Vector3d>.Instance.BorrowDisposable();
                List<Vector3d> points = ret.value;

                if (Trajectory.Count == 0 || timeStep <= 0) return ret;

                points.Add(vesselPosition);

                // the coast before the simulated path, on the vessel's orbit now
                double pathStart = Trajectory[0].UT;
                if (pathStart > now && orbit != null && orbit.referenceBody == Body)
                {
                    _nowFrame.UpdateAtCurrentTime(Body);
                    for (double t = now + timeStep; t < pathStart; t += timeStep)
                        points.Add(Position(_nowFrame.ToAbsolute(orbit.WorldBCIPositionAtUT(t), t), world, now));
                }

                // the first point of the path at or after now, and where the path puts the vessel now
                int first = 0;
                while (first < Trajectory.Count && Trajectory[first].UT < now) first++;
                if (first == Trajectory.Count) return ret;

                Vector3d gap = Vector3d.zero;
                if (first > 0)
                {
                    AbsoluteVector a = Trajectory[first - 1], b = Trajectory[first];
                    double f = (now - a.UT) / (b.UT - a.UT);
                    gap = vesselPosition - Vector3d.Lerp(Position(a, world, now), Position(b, world, now), f);
                }

                double lastTime = double.NegativeInfinity;
                for (int i = first; i < Trajectory.Count; i++)
                {
                    AbsoluteVector absolute = Trajectory[i];
                    if (absolute.UT < lastTime + timeStep && i != Trajectory.Count - 1) continue;
                    points.Add(Position(absolute, world, now) + Share(absolute.UT, now) * gap);
                    lastTime = absolute.UT;
                }

                return ret;
            }

            // A method to calculate the overshoot (length of the component of the vector from the target to the actual landing position that is parallel to the vector from the start position to the target site.)
            public double GetOvershoot(EditableAngle targetLatitude, EditableAngle targetLongitude)
            {
                // Get the start, end and target positions as a set of 3d vectors that we can work with
                Vector3d end = Body.GetWorldSurfacePosition(EndPosition.Latitude, EndPosition.Longitude, 0) - Body.position;
                Vector3d target = Body.GetWorldSurfacePosition(targetLatitude, targetLongitude, 0) - Body.position;
                Vector3d start = Body.GetWorldSurfacePosition(StartPosition.Latitude, StartPosition.Longitude, 0) - Body.position;

                // First we need to get two vectors that are non orthogonal to each other and to the vector from the start to the target. TODO can we simplify this code by using Vector3d.Exclude?
                Vector3d start2Target = target - start;
                var orthog1 = Vector3d.Cross(start2Target, Vector3d.up);
                // check for the spaecial case where start2target is parrallel to up. If it is then the result will be zero,and we need to try again
                if (orthog1 == Vector3d.up)
                {
                    orthog1 = Vector3d.Cross(start2Target, Vector3d.forward);
                }

                var orthog2 = Vector3d.Cross(start2Target, orthog1);

                // Now that we have those two orthogonal vectors, we can project any vector onto the two planes defined by them to give us the vector component that is parallel to start2Target.
                Vector3d target2End = end - target;

                Vector3d overshoot = target2End.ProjectOnPlane(orthog1).ProjectOnPlane(orthog2);

                // finally how long is it? We know it is parrallel to start2target, so if we add it to start2target, and then get the difference of the lengths, that should give us a positive or negative
                double overshootLength = (start2Target + overshoot).magnitude - start2Target.magnitude;

                return overshootLength;
            }
        }
    }

    //An IDescentSpeedPolicy describes a strategy for doing the braking burn.
    //while landing. The function MaxAllowedSpeed is supposed to compute the maximum allowed speed
    //as a function of body-relative position and rotating frame, surface-relative velocity.
    //This lets the ReentrySimulator simulate the descent of a vessel following this policy.
    //
    //Note: the IDescentSpeedPolicy object passed into the simulation will be used in the separate simulation
    //thread. It must not point to mutable objects that may change over the course of the simulation. Similarly,
    //you must be sure not to modify the IDescentSpeedPolicy object itself after passing it to the simulation.
    public interface IDescentSpeedPolicy
    {
        double MaxAllowedSpeed(Vector3d pos, Vector3d surfaceVel);
    }

    // A policy that depends on the thrust acceleration: the simulation asks it with the acceleration the vessel will have then.
    public interface IThrustDescentSpeedPolicy : IDescentSpeedPolicy
    {
        double MaxAllowedSpeed(Vector3d pos, Vector3d surfaceVel, double thrustAccel);
    }

    //Why do AbsoluteVector and ReferenceFrame exist? What problem are they trying to solve? Here is the problem.
    //
    //The reentry simulation runs in a separate thread from the rest of the game. In principle, the reentry simulation
    //could take quite a while to complete. Meanwhile, some time has elapsed in the game. One annoying that that happens
    //as time progresses is that the origin of the world coordinate system shifts (due to the floating origin feature).
    //Furthermore, the axes of the world coordinate system rotate when you are near the surface of a rotating celestial body.
    //
    //So, one thing we do in the reentry simulation is be careful not to refer to external objects that may change
    //with time. Before it starts, the ReentrySimulation copies the numbers that it needs to crunch from the Vessel and its Orbit. It keeps
    //its CelestialBody, but nothing of it that moves is to be read during the run. Then it crunches the numbers, and comes out with a
    //deterministic answer that will never be affected by what happened in the game while it was crunching.
    //
    //However, this is not enough. What does the answer that the simulation produces mean? Suppose the reentry
    //simulation chugs through its calculations and determines that the vessel is going to land at the position
    //(400, 500, 600). That's fine, but where is that, exactly? The origin of the world coordinate system may have shifted,
    //and its axes may have rotated, since the simulation began. So (400, 500, 600) now refers to a different place
    //than it did when the simulation started.
    //
    //To deal with this, any vectors (that is, positions and velocities) that the reentry simulation produces as output need to
    //be provided in some unambiguous format, so that we can interpret these positions and velocities correctly at a later
    //time, regardless of what sort of origin shifts and axis rotations have occurred.
    //
    //Now, it doesn't particularly matter what unambiguous format we use, as long as it is in fact unambiguous. We choose to
    //represent positions unambiguously via a latitude, a longitude, a radius, and a time. If we record these four data points
    //for an event, we can unambiguously reconstruct the position of the event at a later time. We just have to account for the
    //fact that the rotation of the planet means that the same position will have a different longitude.

    //An AbsoluteVector stores the information needed to unambiguously reconstruct a position or velocity at a later time.
    public struct AbsoluteVector
    {
        public double Latitude;
        public double Longitude;
        public double Radius;
        public double UT;
    }

    //A ReferenceFrame is a scheme for converting Vector3d positions and velocities into AbsoluteVectors, and vice versa
    public class ReferenceFrame
    {
        private double _epoch;
        private Vector3d _lat0Lon0AtStart;
        private Vector3d _lat0Lon90AtStart;
        private Vector3d _lat90AtStart;
        private CelestialBody _referenceBody;

        public void UpdateAtCurrentTime(CelestialBody body)
        {
            _lat0Lon0AtStart = body.GetSurfaceNVector(0, 0);
            _lat0Lon90AtStart = body.GetSurfaceNVector(0, 90);
            _lat90AtStart = body.GetSurfaceNVector(90, 0);
            _epoch = Planetarium.GetUniversalTime();
            _referenceBody = body;
        }

        //Vector3d must be either a position RELATIVE to referenceBody, or a velocity
        public AbsoluteVector ToAbsolute(Vector3d vector3d, double ut)
        {
            var absolute = new AbsoluteVector { Latitude = Latitude(vector3d) };

            double longitude = UtilMath.Rad2Deg * Math.Atan2(Vector3d.Dot(vector3d.normalized, _lat0Lon90AtStart),
                Vector3d.Dot(vector3d.normalized, _lat0Lon0AtStart));
            longitude -= 360 * (ut - _epoch) / _referenceBody.rotationPeriod;
            absolute.Longitude = Clamp180(longitude);

            absolute.Radius = vector3d.magnitude;

            absolute.UT = ut;

            return absolute;
        }

        //Interprets a given AbsoluteVector as a position, and returns the corresponding Vector3d position
        //in world coordinates.
        public Vector3d WorldPositionAtCurrentTime(AbsoluteVector absolute) => _referenceBody.position + WorldVelocityAtCurrentTime(absolute);

        /// <summary>
        ///     Where to draw a point of a path that ends on the ground at <paramref name="endUT" />, in space: the point is where it will be
        ///     in space at its time, as <see cref="WorldPositionAtCurrentTime" /> puts it, turned back with the body by a share of the
        ///     body's rotation from <paramref name="now" /> to its time, <paramref name="share" />: 1 at now, falling to 0 at the end. Far out the
        ///     path keeps its shape in space; the end sits on the landing point under the ground as it is now, as the path over the
        ///     ground ends, instead of the ground's rotation over the time left away from it (16 m/s on a slow moon near the ground).
        /// </summary>
        public Vector3d WorldPositionToDraw(AbsoluteVector absolute, double now, double share) =>
            _referenceBody.position + TurnedWithBody(absolute, now, share);

        private Vector3d TurnedWithBody(AbsoluteVector absolute, double now, double share)
        {
            double longitude = Clamp360(absolute.Longitude - share * 360 * (now - absolute.UT) / _referenceBody.rotationPeriod);
            return absolute.Radius * _referenceBody.GetSurfaceNVector(absolute.Latitude, longitude);
        }

        public Vector3d BodyPositionAtCurrentTime(AbsoluteVector absolute) => _referenceBody.position +
            absolute.Radius * _referenceBody.GetSurfaceNVector(absolute.Latitude,
                absolute.Longitude);

        //Interprets a given AbsoluteVector as a velocity, and returns the corresponding Vector3d velocity
        //in world coordinates.
        public Vector3d WorldVelocityAtCurrentTime(AbsoluteVector absolute) => TurnedWithBody(absolute, Planetarium.GetUniversalTime(), 1);

        public double Latitude(Vector3d vector3d) => UtilMath.Rad2Deg * SafeAsin(Vector3d.Dot(vector3d.normalized, _lat90AtStart));
    }
}
