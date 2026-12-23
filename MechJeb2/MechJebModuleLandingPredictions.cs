extern alias JetBrainsAnnotations;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using MechJebLib.FuelFlowSimulation;
using Smooth.Dispose;
using UnityEngine;
using UnityToolbag;
using Debug = UnityEngine.Debug;
using Random = System.Random;

namespace MuMech
{
    public class MechJebModuleLandingPredictions : ComputerModule
    {
        // TODO Move the endASL code to the CheckResult method
        // For Compatibility with RPM
        public ReentrySimulation.Result GetResult() => Result;

        /// <summary>
        ///     The prediction the Landing Guidance window and the drawn line show: <see cref="Result" />, except while the hoverslam
        ///     autopilot flies, whose burn this simulation does not know. Then it is the hoverslam's own: its simulated path, landing
        ///     point, time and delta-v; in its last metres, where its simulation stops, a straight descent from the vessel slowing
        ///     evenly to the ground. Autopilots read <see cref="Result" />.
        /// </summary>
        public ReentrySimulation.Result DisplayResult
        {
            get
            {
                if (_hoverslamResultFrame != Time.frameCount)
                {
                    _hoverslamResultFrame = Time.frameCount;
                    _hoverslamShown = FillHoverslamResult();
                }

                return _hoverslamShown ? _hoverslamResult : Result;
            }
        }

        private readonly ReentrySimulation.Result _hoverslamResult = new ReentrySimulation.Result
        {
            Outcome = ReentrySimulation.Outcome.LANDED, ReferenceFrame = new ReferenceFrame(), Trajectory = new List<AbsoluteVector>()
        };

        private int _hoverslamResultFrame = -1;
        private bool _hoverslamShown;

        private bool FillHoverslamResult()
        {
            MechJebModuleHoverslamAutopilot hoverslamAutopilot = Core.Landing?.HoverslamAutopilot;
            if (hoverslamAutopilot == null || !hoverslamAutopilot.Enabled || Vessel == null || Vessel.LandedOrSplashed) return false;

            MechJebModuleHoverslamSimulation sim = Core.Hoverslam;
            ReentrySimulation.Result res = _hoverslamResult;
            res.Body = MainBody;
            res.ReferenceFrame.UpdateAtCurrentTime(MainBody);
            res.MaxDragGees = 0;
            res.Trajectory.Clear();

            // the simulation plans down to the vertical phase: below its height its last plan is no longer this descent
            if (sim.Path.Count > 0 && sim.Path[sim.Path.Count - 1].UT > VesselState.Time && VesselState.AltitudeBottom > sim.VerticalAltitude)
            {
                res.Trajectory.AddRange(sim.Path);
                res.EndASL = sim.TerrainAltitude;
                res.DeltaVExpended = sim.DeltaV;
            }
            else if (hoverslamAutopilot.Braking)
            {
                // the last metres: down from the vessel, slowing evenly from its speed to the touchdown speed over its height, with the
                // horizontal speed it has
                double height = Math.Max(VesselState.AltitudeBottom, 0);
                double down = Math.Max(-VesselState.SpeedVertical, 0.1);
                double time = 2 * height / (down + hoverslamAutopilot.TouchdownSpeed);
                double now = VesselState.Time;
                Vector3d start = VesselState.CoM - MainBody.position;
                Vector3d end = start + Vector3d.Exclude(VesselState.Up, VesselState.SurfaceVelocity) * (time / 2) - VesselState.Up * height;
                res.Trajectory.Add(res.ReferenceFrame.ToAbsolute(start, now));
                res.Trajectory.Add(res.ReferenceFrame.ToAbsolute(end, now + time));
                res.EndASL = VesselState.AltitudeASL - VesselState.AltitudeBottom;
                res.DeltaVExpended = VesselState.SpeedSurface + VesselState.LocalGravity * time;
            }
            else
                return false;

            res.StartPosition = res.Trajectory[0];
            res.EndPosition = res.Trajectory[res.Trajectory.Count - 1];
            res.EndUT = res.EndPosition.UT;
            return true;
        }

        public ReentrySimulation.Result Result => _normal.Result;

        // CheckForResult sets its EndASL when it takes it
        public ReentrySimulation.Result GetErrorResult() => _error.Result;

        [ValueInfoItem("#MechJeb_SimDragScalar", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s²")] //Sim Drag Scalar
        public double simDragScalar;

        [ValueInfoItem("#MechJeb_SimLiftScalar", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s²")] //Sim Lift Scalar
        public double simLiftScalar;

        [ValueInfoItem("#MechJeb_SimDynaPressPa", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "Pa")] //Sim DynaPressPa
        public double simDynamicPressurePa;

        [ValueInfoItem("#MechJeb_SimsimMach", InfoItem.Category.Vessel, format = "F2")] //Sim simMach
        public double simMach;

        [ValueInfoItem("#MechJeb_SimSpdOfSnd", InfoItem.Category.Vessel, format = ValueInfoItem.SI, units = "m/s")] //Sim SpdOfSnd
        public double simSpeedOfSound;

        //inputs:
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool makeAerobrakeNodes = false;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool showTrajectory = false;

        // true: the path drawn in space; false (the default): over the ground as it is now, ending on the landing marker
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool worldTrajectory = false;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool camTrajectory = false;

        public bool deployChutes = false;
        public int limitChutesStage = 0;

        //simulation inputs:
        public double
            decelEndAltitudeASL =
                0; // The altitude at which we need to have killed velocity - NOTE that this is not the same as the height of the predicted landing site.

        public IDescentSpeedPolicy descentSpeedPolicy = null; //simulate this descent speed policy
        public double parachuteSemiDeployMultiplier = 3; // this will get updated by the autopilot.
        public int dropStage = -1; // this will get updated by the autopilot: predict what's left after this stage
        public bool runErrorSimulations = false; // This will be set by the autopilot to turn error simulations on or off.

        //internal data:

        // The predictor runs two kinds of simulation, each on its own timer: of the current situation (_normal), and of the current
        // situation with a deliberate error on the parachute multiplier (_error), for the statistical analysis of these results.
        private class RunKind
        {
            public readonly Stopwatch Watch = new Stopwatch(); // times the run while there is one, the wait for the next one otherwise
            public bool Running;
            public long Delay; // from the end of a run to the start of the next one, in milliseconds
            public double LastTime;
            public double LastSteps;
            public ReentrySimulation.Result Result;

            public bool Due => !Running && (Watch.ElapsedMilliseconds >= Delay || !Watch.IsRunning);
        }

        private readonly RunKind _normal = new RunKind();
        private readonly RunKind _error = new RunKind();

        private RunKind KindOf(bool hasError) => hasError ? _error : _normal;

        public bool SimulationRunning => _normal.Running;
        public double SimulationRunningTime => SimulationRunning ? _normal.Watch.ElapsedMilliseconds / 1000d : 0;

        public ManeuverNode aerobrakeNode;

        private const double FIRST_DT = 0.2; // the first timestep of a simulation, in seconds; it picks the next ones from its error

        // a prediction follows the vessel from where it is through up to MAX_ORBITS_FREE orbits; the landing autopilot sets its own
        // values while it flies and puts these back when it stops
        public const double MAX_ORBITS_FREE = 4;

        public bool noSkipToFreefall = true;

        private readonly Queue readyResults = new Queue();

        private Random random;
        public double maxOrbits = MAX_ORBITS_FREE;

        [ValueInfoItem("#MechJeb_LandingSim", InfoItem.Category.Misc, showInEditor = false)] //LandingSim
        public string LandingSimTime() =>
            (_normal.Watch.ElapsedMilliseconds / 1000d).ToString("F1") + "/" + _normal.LastTime.ToString("F2") + " (" + _normal.LastSteps + ")\n"
            + (_error.Watch.ElapsedMilliseconds / 1000d).ToString("F1") + "/" + _error.LastTime.ToString("F2") + " (" + _error.LastSteps + ")\n"
            + ReentrySimulation.ActiveDt.ToString("F2") + " " + ReentrySimulation.ActiveStep + "\n"
            + FIRST_DT.ToString("F2") + " " + Time.fixedDeltaTime.ToString("F2") + " " + parachuteSemiDeployMultiplier.ToString("F3");

        public override void OnStart(PartModule.StartState state)
        {
            random = new Random();
            if (state != PartModule.StartState.None && state != PartModule.StartState.Editor)
            {
                Core.AddToPostDrawQueue(DrawFlightView);
                Core.AddMapDrawing(DrawOnMap);
            }
        }

        protected override void OnModuleEnabled() => TryStartSimulation(false);

        protected override void OnModuleDisabled()
        {
            _normal.Watch.Reset();
            _error.Watch.Reset();

            ClearResults();
            RemoveAerobrakeNode();
        }

        // The aerobrake node shows what the atmosphere will do, not a burn, but it is a real maneuver node, and the node executor burns
        // the first node there is: it goes when the predictions stop and when the node executor starts, and none is made while the
        // executor runs.
        public void RemoveAerobrakeNode()
        {
            if (aerobrakeNode != null && Vessel != null && Vessel.patchedConicSolver != null &&
                Vessel.patchedConicSolver.maneuverNodes.Contains(aerobrakeNode))
                aerobrakeNode.RemoveSelf();
            aerobrakeNode = null;
        }

        // bumped by each clear: a run started before it delivers its result to no one
        private int _generation;

        // a result from before the predictor was disabled says nothing about the vessel when it is enabled again
        private void ClearResults()
        {
            lock (readyResults)
            {
                _generation++;
                while (readyResults.Count > 0)
                    ((ReentrySimulation.Result)readyResults.Dequeue()).Release();

                _normal.Result?.Release();
                _normal.Result = null;
                _error.Result?.Release();
                _error.Result = null;
            }
        }

        public override void OnFixedUpdate()
        {
            CheckForResult();

            TryStartSimulation(true);
        }

        private void TryStartSimulation(bool doErrorSim)
        {
            try
            {
                if (!Vessel.LandedOrSplashed)
                {
                    // We should be running simulations periodically. If one is not running right now,
                    // check if enough time has passed since the last one to start a new one:
                    if (_normal.Due) StartSimulation(false);

                    // We also periodically run simulations containing deliberate errors if we have been asked to do so by the landing autopilot.
                    if (doErrorSim && runErrorSimulations && _error.Due) StartSimulation(true);
                }
            }
            catch (Exception ex)
            {
                if (NewFailure(ex))
                    Debug.LogException(ex);
            }
        }

        private string _lastFailure;

        // true the first time a given failure is seen (the main thread and the simulation threads both report here): a failing
        // simulation is retried every few milliseconds
        private bool NewFailure(Exception ex)
        {
            string text = ex.ToString();
            if (text == _lastFailure)
                return false;
            _lastFailure = text;
            return true;
        }

        public override void OnUpdate() => MaintainAerobrakeNode();

        protected void StartSimulation(bool addParachuteError)
        {
            double altitudeOfPreviousPrediction = 0;
            double parachuteMultiplierForThisSimulation = parachuteSemiDeployMultiplier;
            RunKind kind = KindOf(addParachuteError);
            kind.Watch.Restart(); //starts a timer that times how long the simulation takes

            Orbit patch = GetReenteringPatch() ?? Orbit;
            // Work out what the landing altitude was of the last prediction, and use that to pass into the next simulation
            if (Result != null)
            {
                if (Result.Outcome == ReentrySimulation.Outcome.LANDED && Result.Body != null)
                {
                    altitudeOfPreviousPrediction =
                        Result.EndASL; // Note that we are caling GetResult here to force the it to calculate the endASL, if it has not already done this. It is not allowed to do this previously as we are only allowed to do it from this thread, not the reentry simulation thread.
                }
            }

            // Is this a simulation run with errors added? If so then add some error to the parachute multiple
            if (addParachuteError)
            {
                parachuteMultiplierForThisSimulation *= 1d + (random.Next(1000000) - 500000d) / 10000000d;
            }

            // The curves used for the sim are not thread safe so we need a copy used only by the thread
            var simCurves = ReentrySimulation.SimCurves.Borrow(patch.referenceBody);

            // the drag cube copy of every part is the costly part of a start, and an orbit that does not reenter needs none
            SimulatedVessel simVessel = ReentrySimulation.OrbitReenters(patch, patch.StartUT, decelEndAltitudeASL)
                ? SimulatedVessel.Borrow(Vessel, simCurves, patch.StartUT, Core.Landing.Enabled && deployChutes ? limitChutesStage : -1, dropStage)
                : null;
            // the entry attitude the landing will hold (CoastToDeceleration): only while it is engaged, and not under open parachutes
            bool entryAttitude = Core.Landing.Enabled && !Core.Landing.EntryAttitudeIsDefault && !VesselState.ParachuteDeployed;
            BrakingStage(patch.referenceBody, out double exhaustVelocity, out double stageDeltaV);
            var sim = ReentrySimulation.Borrow(patch, patch.StartUT, simVessel, simCurves, descentSpeedPolicy, decelEndAltitudeASL,
                dropStage >= 0 ? 0 : VesselState.LimitedMaxThrustAcceleration, parachuteMultiplierForThisSimulation, altitudeOfPreviousPrediction, addParachuteError,
                FIRST_DT, Time.fixedDeltaTime, maxOrbits, noSkipToFreefall,
                entryAttitude && Core.Landing.EntryPrograde, entryAttitude ? Core.Landing.EntryAoADegrees : 0,
                VesselState.TorqueAvailable.x, exhaustVelocity, stageDeltaV);

            // running only once it is queued: an exception above (a part mid-decouple, a degenerate orbit) with the flag set would
            // leave it set, and no simulation of that kind would ever start again
            kind.Running = true;

            // _generation changes only on the main thread
            sim.Generation = _generation;

            //Run the simulation in a separate thread
            ThreadPool.QueueUserWorkItem(RunSimulation, sim);
        }

        // The vacuum exhaust velocity and the Δv left of the stage that will brake (the current one, the last stage with Δv), so the
        // simulation can grow the thrust acceleration as the burn spends mass. Both 0, no growth, on a body with an atmosphere (its
        // braking policy doesn't use it), with a stage to drop first, or before the stage stats exist.
        private void BrakingStage(CelestialBody body, out double exhaustVelocity, out double stageDeltaV)
        {
            exhaustVelocity = 0;
            stageDeltaV     = 0;
            if (descentSpeedPolicy == null || body.atmosphere || dropStage >= 0)
                return;

            Core.StageStats.RequestUpdate();
            List<FuelStats> stats = Core.StageStats.VacStats;
            for (int i = stats.Count - 1; i >= 0; i--)
            {
                if (stats[i].DeltaV <= 0)
                    continue;
                if (stats[i].Isp > 0)
                {
                    exhaustVelocity = stats[i].Isp * MechJebLib.Utils.Statics.G0;
                    stageDeltaV     = stats[i].DeltaV;
                }

                return;
            }
        }

        private readonly object _plannedOrbitLock = new object();
        private ReentrySimulation.Result _plannedOrbitResult;
        private bool _plannedOrbitRunning;

        /// <summary>
        ///     Starts one simulation of <paramref name="orbit" /> from <paramref name="ut" />, an orbit the vessel isn't on yet (the one a
        ///     deorbit burn made now would give), with the landing's settings, on the thread pool. Does nothing and returns false while one
        ///     is running. <see cref="TakePlannedOrbitResult" /> gives its result once.
        /// </summary>
        public bool SimulatePlannedOrbit(Orbit orbit, double ut)
        {
            lock (_plannedOrbitLock)
            {
                if (_plannedOrbitRunning) return false;
                _plannedOrbitRunning = true;
            }

            double landingASL = Result != null && Result.Outcome == ReentrySimulation.Outcome.LANDED && Result.Body != null ? Result.EndASL : 0;
            var simCurves = ReentrySimulation.SimCurves.Borrow(orbit.referenceBody);
            var simVessel = SimulatedVessel.Borrow(Vessel, simCurves, ut, Core.Landing.Enabled && deployChutes ? limitChutesStage : -1, dropStage);
            bool entryAttitude = Core.Landing.Enabled && !Core.Landing.EntryAttitudeIsDefault && !VesselState.ParachuteDeployed;
            BrakingStage(orbit.referenceBody, out double exhaustVelocity, out double stageDeltaV);
            var sim = ReentrySimulation.Borrow(orbit, ut, simVessel, simCurves, descentSpeedPolicy, decelEndAltitudeASL,
                dropStage >= 0 ? 0 : VesselState.LimitedMaxThrustAcceleration, parachuteSemiDeployMultiplier, landingASL, false, FIRST_DT,
                Time.fixedDeltaTime, maxOrbits, false, entryAttitude && Core.Landing.EntryPrograde, entryAttitude ? Core.Landing.EntryAoADegrees : 0,
                VesselState.TorqueAvailable.x, exhaustVelocity, stageDeltaV);

            ThreadPool.QueueUserWorkItem(o =>
            {
                var s = (ReentrySimulation)o;
                ReentrySimulation.Result r = null;
                try
                {
                    r = s.RunSimulation();
                }
                catch (Exception ex)
                {
                    if (NewFailure(ex))
                        Dispatcher.InvokeAsync(() => Debug.LogException(ex));
                }
                finally
                {
                    Dispatcher.InvokeAsync(s.Release); // on the main thread, see ReentrySimulation.RunSimulation
                }

                ReentrySimulation.Result old;
                lock (_plannedOrbitLock)
                {
                    old = _plannedOrbitResult;
                    _plannedOrbitResult = r;
                    _plannedOrbitRunning = false;
                }

                if (old != null)
                    Dispatcher.InvokeAsync(old.Release);
            }, sim);
            return true;
        }

        /// <summary>The result of the last <see cref="SimulatePlannedOrbit" />, once (null until it is ready); the caller releases it.</summary>
        public ReentrySimulation.Result TakePlannedOrbitResult()
        {
            lock (_plannedOrbitLock)
            {
                ReentrySimulation.Result r = _plannedOrbitResult;
                _plannedOrbitResult = null;
                return r;
            }
        }

        private void RunSimulation(object o)
        {
            var sim = (ReentrySimulation)o;
            // which kind of run this is is decided by the simulation's input, for a run that throws too
            RunKind kind = KindOf(sim.InputMultiplierHasError);
            try
            {
                ReentrySimulation.Result newResult = sim.RunSimulation();

                // CheckForResult drops a result from before the last clear, on the main thread where the pools are used
                newResult.Generation = sim.Generation;
                lock (readyResults)
                {
                    readyResults.Enqueue(newResult);
                }

                //see how long the simulation took
                kind.Watch.Stop();
                long millisecondsToCompletion = kind.Watch.ElapsedMilliseconds;
                kind.Watch.Reset();
                kind.LastTime = millisecondsToCompletion * 0.001;
                kind.LastSteps = newResult.Steps;

                // Do not wait for too long before running another simulation, but also give the processor a rest. The simulations with
                // error run half as often as the real ones.
                kind.Delay = Math.Max(Math.Min(2 * millisecondsToCompletion, 1000), 200) * (kind == _error ? 2 : 1);

                //start the stopwatch that will count off this delay
                kind.Watch.Start();
                kind.Running = false;
            }
            catch (Exception ex)
            {
                // the run is over: let the next one start
                kind.Running = false;

                if (NewFailure(ex))
                    Dispatcher.InvokeAsync(() => Debug.LogException(ex));
            }
            finally
            {
                // on the main thread, where the pool is borrowed from (ReentrySimulation.RunSimulation)
                Dispatcher.InvokeAsync(sim.Release);
            }
        }

        private void CheckForResult()
        {
            lock (readyResults)
            {
                while (readyResults.Count > 0)
                {
                    var newResult = (ReentrySimulation.Result)readyResults.Dequeue();

                    // a run still going when the results were cleared is from before: the predictor was disabled meanwhile
                    if (newResult.Generation != _generation)
                    {
                        newResult.Release();
                        continue;
                    }

                    // If running the simulation resulted in an error then just ignore it.
                    if (newResult.Outcome != ReentrySimulation.Outcome.ERROR)
                    {
                        if (newResult.Body != null)
                            newResult.EndASL = newResult.Body.TerrainAltitude(newResult.EndPosition.Latitude, newResult.EndPosition.Longitude);

                        RunKind kind = KindOf(newResult.MultiplierHasError);
                        kind.Result?.Release();
                        kind.Result = newResult;

                        if (kind == _normal)
                        {
                            // the "Sim ..." info items: the air at the start of the simulated reentry
                            simDragScalar = newResult.Prediction.FirstDrag;
                            simLiftScalar = newResult.Prediction.FirstLift;
                            simDynamicPressurePa = newResult.Prediction.DynamicPressurekPa * 1000;
                            simMach = newResult.Prediction.Mach;
                            simSpeedOfSound = newResult.Prediction.SpeedOfSound;
                        }
                    }
                    else
                    {
                        if (newResult.Exception != null)
                            Print("Exception in the last simulation\n" + newResult.Exception.Message + "\n" + newResult.Exception.StackTrace);
                        newResult.Release();
                    }
                }
            }
        }

        protected Orbit GetReenteringPatch()
        {
            Orbit patch = Orbit;

            int i = 0;

            do
            {
                i++;
                double reentryRadius = patch.referenceBody.Radius + patch.referenceBody.RealMaxAtmosphereAltitude();
                Orbit nextPatch = Vessel.GetNextPatch(patch, aerobrakeNode);
                if (patch.PeR < reentryRadius)
                {
                    if (patch.Radius(patch.StartUT) < reentryRadius) return patch;

                    double reentryTime = patch.NextTimeOfRadius(patch.StartUT, reentryRadius);
                    if (patch.StartUT < reentryTime && (nextPatch == null || reentryTime < nextPatch.StartUT))
                    {
                        return patch;
                    }
                }

                patch = nextPatch;
            } while (patch != null);

            return null;
        }

        // the ID of the result the aerobrake node was last placed for
        private ulong _aerobrakeNodeResultId = ulong.MaxValue;

        protected void MaintainAerobrakeNode()
        {
            if (makeAerobrakeNodes && !Core.Node.Enabled)
            {
                //Remove node after finishing aerobraking:
                if (aerobrakeNode != null && Vessel.patchedConicSolver.maneuverNodes.Contains(aerobrakeNode))
                {
                    if (aerobrakeNode.UT < VesselState.Time && VesselState.AltitudeASL > MainBody.RealMaxAtmosphereAltitude())
                    {
                        aerobrakeNode.RemoveSelf();
                        aerobrakeNode = null;
                    }
                }

                //Update or create node if necessary:
                ReentrySimulation.Result r = Result;

                // a new result comes at most five times a second: the node is solved and the flight plan updated only for one
                if (r != null && r.ID == _aerobrakeNodeResultId && aerobrakeNode != null && Vessel.patchedConicSolver.maneuverNodes.Contains(aerobrakeNode))
                    return;
                _aerobrakeNodeResultId = r?.ID ?? ulong.MaxValue;

                // no reentering patch: the simulation ran on the current orbit, and the result is not for a pass still to come
                Orbit preAerobrakeOrbit = r != null && r.Outcome == ReentrySimulation.Outcome.AEROBRAKED ? GetReenteringPatch() : null;
                if (preAerobrakeOrbit != null)
                {
                    //Put the node at periapsis, unless we're past periapsis. In that case put the node at the current time.
                    double UT;
                    if (preAerobrakeOrbit == Orbit &&
                        VesselState.AltitudeASL < MainBody.RealMaxAtmosphereAltitude() && VesselState.SpeedVertical > 0)
                    {
                        UT = VesselState.Time;
                    }
                    else
                    {
                        UT = preAerobrakeOrbit.NextPeriapsisTime(preAerobrakeOrbit.StartUT);
                    }

                    Orbit postAerobrakeOrbit =
                        MuUtils.OrbitFromStateVectors(r.WorldAeroBrakePosition(), r.WorldAeroBrakeVelocity(), r.Body, r.AeroBrakeUT);

                    Vector3d dV = OrbitalManeuverCalculator.DeltaVToChangeApoapsis(preAerobrakeOrbit, UT, postAerobrakeOrbit.ApR);

                    if (aerobrakeNode != null && Vessel.patchedConicSolver.maneuverNodes.Contains(aerobrakeNode))
                    {
                        //update the existing node
                        Vector3d nodeDV = preAerobrakeOrbit.DeltaVToManeuverNodeCoordinates(UT, dV);
                        aerobrakeNode.UpdateNode(nodeDV, UT);
                    }
                    else
                    {
                        //place a new node
                        aerobrakeNode = Vessel.PlaceManeuverNode(preAerobrakeOrbit, dV, UT);
                    }
                }
                else
                {
                    //no aerobraking, remove the node:
                    if (aerobrakeNode != null && Vessel.patchedConicSolver.maneuverNodes.Contains(aerobrakeNode))
                    {
                        aerobrakeNode.RemoveSelf();
                    }
                }
            }
            else
            {
                //Remove aerobrake node when it is turned off or the node executor runs:
                if (aerobrakeNode != null && Vessel.patchedConicSolver.maneuverNodes.Contains(aerobrakeNode))
                {
                    aerobrakeNode.RemoveSelf();
                }
            }
        }

        // the flight view's drawing (the post-draw queue's, map closed), with camTrajectory: the landing point and the path from the vessel;
        // the maps have DrawOnMap
        private void DrawFlightView()
        {
            if (camTrajectory && !Vessel.LandedOrSplashed && Enabled)
            {
                ReentrySimulation.Result drawnResult = DisplayResult;
                if (drawnResult != null)
                {
                    if (drawnResult.Outcome == ReentrySimulation.Outcome.LANDED)
                        GLUtils.DrawGroundMarker(drawnResult.Body, drawnResult.EndPosition.Latitude, drawnResult.EndPosition.Longitude, Color.blue,
                            false, 60);

                    if (showTrajectory && drawnResult.Outcome != ReentrySimulation.Outcome.ERROR &&
                        drawnResult.Outcome != ReentrySimulation.Outcome.NO_REENTRY)
                    {
                        // from the vessel now: the coast before the braking included, and a run made before the last burn moved to it.
                        // The vessel's position as drawn: on rails in warp, VesselState.CoM (from FixedUpdate) is off by the step it moved
                        double now = Planetarium.GetUniversalTime();
                        double interval = Math.Max(Math.Min((drawnResult.EndUT - now) / 1000, 10), 0.1);
                        using (Disposable<List<Vector3d>> list = drawnResult.TrajectoryFromNow(Orbit, Vessel.CoMD, now, interval, worldTrajectory))
                        {
                            GLUtils.DrawPath(drawnResult.Body, list.value, Color.red, false);
                        }
                    }
                }
            }
        }

        // on the maps: the landing point (blue) and the path from the vessel (red), over the ground, or in space with worldTrajectory
        private void DrawOnMap(MapDrawings map)
        {
            if (!Enabled || Vessel == null || Vessel.LandedOrSplashed) return;
            ReentrySimulation.Result r = DisplayResult;
            if (r == null || r.Body == null) return;
            if (r.Outcome == ReentrySimulation.Outcome.LANDED)
                map.Point(r.Body, r.EndPosition.Latitude, r.EndPosition.Longitude, MapPointKind.Landing, Color.blue, r.EndUT);

            if (!showTrajectory || r.Outcome == ReentrySimulation.Outcome.ERROR || r.Outcome == ReentrySimulation.Outcome.NO_REENTRY) return;
            double now = Planetarium.GetUniversalTime();
            double interval = Math.Max(Math.Min((r.EndUT - now) / 1000, 10), 0.1);
            List<Vector3d> path = map.Line(r.Body, Color.red);
            using (Disposable<List<Vector3d>> list = r.TrajectoryFromNow(Orbit, Vessel.CoMD, now, interval, worldTrajectory))
            {
                for (int i = 0; i < list.value.Count; i++) path.Add(list.value[i] - r.Body.position);
            }
        }

        public MechJebModuleLandingPredictions(MechJebCore core) : base(core) { }
    }
}
