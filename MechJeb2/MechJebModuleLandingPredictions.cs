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
    public class MechJebModuleLandingPredictions : ComputerModule, IMapDrawingSource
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

        public ReentrySimulation.Result Result =>
            //if (result != null)
            //{
            //    if (result.body != null)
            //    {
            //        simDragScalar = result.prediction.firstDrag;
            //        simLiftScalar = result.prediction.firstLift;
            //        simDynamicPressurePa = result.prediction.dynamicPressurekPa * 1000;
            //        simMach = result.prediction.mach;
            //        simSpeedOfSound = result.prediction.speedOfSound;
            //
            //        if (result.debugLog != "")
            //        {
            //
            //            MechJebCore.print("Now".PadLeft(8)
            //                       + " Alt:" + vesselState.altitudeASL.ToString("F0").PadLeft(6)
            //                       + " Vel:" + vesselState.speedOrbital.ToString("F2").PadLeft(8)
            //                       + " AirVel:" + vesselState.speedSurface.ToString("F2").PadLeft(8)
            //                       + " SoS:" +  vesselState.speedOfSound.ToString("F2").PadLeft(6)
            //                       + " mach:" + vesselState.mach.ToString("F2").PadLeft(6)
            //                       + " dynP:" + (vesselState.dynamicPressure / 1000).ToString("F5").PadLeft(9)
            //                       + " Temp:" + vessel.atmosphericTemperature.ToString("F2").PadLeft(8)
            //                       + " Lat:" + vesselState.latitude.ToString("F2").PadLeft(6));
            //
            //
            //            MechJebCore.print(result.debugLog);
            //            result.debugLog = "";
            //
            //            Vector3 scaledPos = ScaledSpace.LocalToScaledSpace(vessel.transform.position);
            //            Vector3 sunVector = (FlightGlobals.Bodies[0].scaledBody.transform.position - scaledPos).normalized;
            //
            //            float sunDot = Vector3.Dot(sunVector, vessel.upAxis);
            //            float sunAxialDot = Vector3.Dot(sunVector, vessel.mainBody.bodyTransform.up);
            //            MechJebCore.print("sunDot " + sunDot.ToString("F3") + " sunAxialDot " + sunAxialDot.ToString("F3") + " " + PhysicsGlobals.DragUsesAcceleration);
            //
            //        }
            //    }
            //}
            result;

        // CheckForResult sets its EndASL when it takes it
        public ReentrySimulation.Result GetErrorResult() => errorResult;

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

        protected bool
            errorSimulationRunning; // the predictor can run two types of simulation - 1) simulations of the current situation. 2) simulations of the current situation with deliberate error introduced into the parachute multiplier to aid the statistical analysis of these results.

        protected readonly Stopwatch errorStopwatch = new Stopwatch();
        protected long millisecondsBetweenErrorSimulations;

        public bool SimulationRunning { get; private set; }

        protected readonly Stopwatch stopwatch = new Stopwatch();
        public double SimulationRunningTime => SimulationRunning ? stopwatch.ElapsedMilliseconds / 1000d : 0;
        protected long millisecondsBetweenSimulations;

        protected ReentrySimulation.Result result;
        protected ReentrySimulation.Result errorResult;

        public ManeuverNode aerobrakeNode;

        protected const int interationsPerSecond = 5; // the number of times that we want to try to run the simulation each second.

        protected double
            dt = 0.2; // the suggested dt for each timestep in the simulations. This will be adjusted depending on how long the simulations take to run if variabledt is active

        // TODO - decide if variable for fixed dt results in a more stable result
        protected readonly bool
            variabledt = false; // Set this to true to allow the predictor to choose a dt based on how long each run is taking, and false to use a fixed dt.

        // a prediction follows the vessel from where it is through up to MAX_ORBITS_FREE orbits; the landing autopilot sets its own
        // values while it flies and puts these back when it stops
        public const double MAX_ORBITS_FREE = 4;

        public bool noSkipToFreefall = true;

        private readonly Queue readyResults = new Queue();

        private Random random;
        public double maxOrbits = MAX_ORBITS_FREE;

        private double lastSimTime;
        private double lastSimSteps;
        private double lastErrorSimTime;
        private double lastErrorSimSteps;

        [ValueInfoItem("#MechJeb_LandingSim", InfoItem.Category.Misc, showInEditor = false)] //LandingSim
        public string LandingSimTime() =>
            (stopwatch.ElapsedMilliseconds / 1000d).ToString("F1") + "/" + lastSimTime.ToString("F2") + " (" + lastSimSteps + ")\n"
            + (errorStopwatch.ElapsedMilliseconds / 1000d).ToString("F1") + "/" + lastErrorSimTime.ToString("F2") + " (" + lastErrorSimSteps +
            ")\n"
            + ReentrySimulation.ActiveDt.ToString("F2") + " " + ReentrySimulation.ActiveStep + "\n"
            + dt.ToString("F2") + " " + Time.fixedDeltaTime.ToString("F2") + " " + parachuteSemiDeployMultiplier.ToString("F3");

        public override void OnStart(PartModule.StartState state)
        {
            random = new Random();
            if (state != PartModule.StartState.None && state != PartModule.StartState.Editor)
            {
                Core.AddToPostDrawQueue(DrawFlightView);
                Core.AddMapDrawing(this);
            }
        }

        protected override void OnModuleEnabled() => TryStartSimulation(false);

        protected override void OnModuleDisabled()
        {
            stopwatch.Stop();
            stopwatch.Reset();

            errorStopwatch.Stop();
            errorStopwatch.Reset();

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

                result?.Release();
                result = null;
                errorResult?.Release();
                errorResult = null;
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
                    if (!SimulationRunning && (stopwatch.ElapsedMilliseconds > millisecondsBetweenSimulations || !stopwatch.IsRunning))
                    {
                        // variabledt generate too much instability of the landing site with atmo.
                        // variabledt = !(mainBody.atmosphere && core.landing.enabled);
                        // the altitude may induce some instability but allow for greater precision of the display in manual flight

                        //variabledt = !mainBody.atmosphere || vessel.terrainAltitude < 1000 ;
                        //if (!variabledt)
                        //    dt = 0.5;

                        stopwatch.Stop();
                        stopwatch.Reset();

                        StartSimulation(false);
                    }

                    // We also periodically run simulations containing deliberate errors if we have been asked to do so by the landing autopilot.
                    if (doErrorSim && runErrorSimulations && !errorSimulationRunning &&
                        (errorStopwatch.ElapsedMilliseconds >= millisecondsBetweenErrorSimulations || !errorStopwatch.IsRunning))
                    {
                        errorStopwatch.Stop();
                        errorStopwatch.Reset();

                        StartSimulation(true);
                    }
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
            if (addParachuteError)
                errorStopwatch.Start(); //starts a timer that times how long the simulation takes
            else
                stopwatch.Start(); //starts a timer that times how long the simulation takes

            Orbit patch = GetReenteringPatch() ?? Orbit;
            // Work out what the landing altitude was of the last prediction, and use that to pass into the next simulation
            if (result != null)
            {
                if (result.Outcome == ReentrySimulation.Outcome.LANDED && result.Body != null)
                {
                    altitudeOfPreviousPrediction =
                        result.EndASL; // Note that we are caling GetResult here to force the it to calculate the endASL, if it has not already done this. It is not allowed to do this previously as we are only allowed to do it from this thread, not the reentry simulation thread.
                }
            }

            // Is this a simulation run with errors added? If so then add some error to the parachute multiple
            if (addParachuteError)
            {
                parachuteMultiplierForThisSimulation *= 1d + (random.Next(1000000) - 500000d) / 10000000d;
            }

            // The curves used for the sim are not thread safe so we need a copy used only by the thread
            var simCurves = ReentrySimulation.SimCurves.Borrow(patch.referenceBody);


            //if (descentSpeedPolicy != null)
            //    print(vesselState.limitedMaxThrustAccel.ToString("F2") + " " + descentSpeedPolicy.MaxAllowedSpeed(vesselState.CoM - mainBody.position, vesselState.surfaceVelocity).ToString("F2"));

            // the drag cube copy of every part is the costly part of a start, and an orbit that does not reenter needs none
            SimulatedVessel simVessel = ReentrySimulation.OrbitReenters(patch, patch.StartUT, decelEndAltitudeASL)
                ? SimulatedVessel.Borrow(Vessel, simCurves, patch.StartUT, Core.Landing.Enabled && deployChutes ? limitChutesStage : -1, dropStage)
                : null;
            // the entry attitude the landing will hold (CoastToDeceleration): only while it is engaged, and not under open parachutes
            bool entryAttitude = Core.Landing.Enabled && !Core.Landing.EntryAttitudeIsDefault && !VesselState.ParachuteDeployed;
            BrakingStage(patch.referenceBody, out double exhaustVelocity, out double stageDeltaV);
            var sim = ReentrySimulation.Borrow(patch, patch.StartUT, simVessel, simCurves, descentSpeedPolicy, decelEndAltitudeASL,
                dropStage >= 0 ? 0 : VesselState.LimitedMaxThrustAcceleration, parachuteMultiplierForThisSimulation, altitudeOfPreviousPrediction, addParachuteError, dt,
                Time.fixedDeltaTime, maxOrbits, noSkipToFreefall,
                entryAttitude && Core.Landing.EntryPrograde, entryAttitude ? Core.Landing.EntryAoADegrees : 0,
                VesselState.TorqueAvailable.x, exhaustVelocity, stageDeltaV);
            //MechJebCore.print("Sim ran with dt=" + dt.ToString("F3"));

            // running only once it is queued: an exception above (a part mid-decouple, a degenerate orbit) used to leave the
            // flag set, and no simulation of that kind ever started again
            if (addParachuteError)
                errorSimulationRunning = true;
            else
                SimulationRunning = true;

            // _generation changes only on the main thread
            sim.Generation = _generation;

            //Run the simulation in a separate thread
            ThreadPool.QueueUserWorkItem(RunSimulation, sim);
            //RunSimulation(sim);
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

            double landingASL = result != null && result.Outcome == ReentrySimulation.Outcome.LANDED && result.Body != null ? result.EndASL : 0;
            var simCurves = ReentrySimulation.SimCurves.Borrow(orbit.referenceBody);
            var simVessel = SimulatedVessel.Borrow(Vessel, simCurves, ut, Core.Landing.Enabled && deployChutes ? limitChutesStage : -1, dropStage);
            bool entryAttitude = Core.Landing.Enabled && !Core.Landing.EntryAttitudeIsDefault && !VesselState.ParachuteDeployed;
            BrakingStage(orbit.referenceBody, out double exhaustVelocity, out double stageDeltaV);
            var sim = ReentrySimulation.Borrow(orbit, ut, simVessel, simCurves, descentSpeedPolicy, decelEndAltitudeASL,
                dropStage >= 0 ? 0 : VesselState.LimitedMaxThrustAcceleration, parachuteSemiDeployMultiplier, landingASL, false, dt,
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
            try
            {
                ReentrySimulation.Result newResult = sim.RunSimulation();

                // CheckForResult drops a result from before the last clear, on the main thread where the pools are used
                newResult.Generation = sim.Generation;
                lock (readyResults)
                {
                    readyResults.Enqueue(newResult);
                }

                // which kind of run this was is decided by the simulation's input, as in the catch below
                if (sim.InputMultiplierHasError)
                {
                    //see how long the simulation took
                    errorStopwatch.Stop();
                    long millisecondsToCompletion = errorStopwatch.ElapsedMilliseconds;
                    lastErrorSimTime = millisecondsToCompletion * 0.001;
                    lastErrorSimSteps = newResult.Steps;

                    errorStopwatch.Reset();

                    //set the delay before the next simulation
                    millisecondsBetweenErrorSimulations = Math.Max(Math.Min(4 * millisecondsToCompletion, 2000), 400);
                    // Note that we are going to run the simulations with error in less often that the real simulations

                    //start the stopwatch that will count off this delay
                    errorStopwatch.Start();
                    errorSimulationRunning = false;
                }
                else
                {
                    //see how long the simulation took
                    stopwatch.Stop();
                    long millisecondsToCompletion = stopwatch.ElapsedMilliseconds;
                    stopwatch.Reset();

                    //set the delay before the next simulation
                    millisecondsBetweenSimulations = Math.Max(Math.Min(2 * millisecondsToCompletion, 1000), 200);
                    lastSimTime = millisecondsToCompletion * 0.001;
                    lastSimSteps = newResult.Steps;
                    // Do not wait for too long before running another simulation, but also give the processor a rest.

                    // How long should we set the max_dt to be in the future? Calculate for interationsPerSecond runs per second. If we do not enter the atmosphere, however do not do so as we will complete so quickly, it is not a good guide to how long the reentry simulation takes.
                    if (newResult.Outcome == ReentrySimulation.Outcome.AEROBRAKED ||
                        newResult.Outcome == ReentrySimulation.Outcome.LANDED)
                    {
                        if (variabledt)
                        {
                            dt = newResult.Maxdt * (millisecondsToCompletion / 1000d) / (1d / (3d * interationsPerSecond));
                            // There is no point in having a dt that is smaller than the physics frame rate as we would be trying to be more precise than the game.
                            dt = Math.Max(dt, sim.MinDT);
                            // Set a sensible upper limit to dt as well. - in this case 10 seconds
                            dt = Math.Min(dt, 10);
                        }
                    }

                    //Debug.Log("Result:" + this.result.outcome + " Time to run: " + millisecondsToCompletion + " millisecondsBetweenSimulations: " + millisecondsBetweenSimulations + " new dt: " + dt + " Time.fixedDeltaTime " + Time.fixedDeltaTime + "\n" + this.result.ToString()); // Note the endASL will be zero as it has not yet been calculated, and we are not allowed to calculate it from this thread :(

                    //start the stopwatch that will count off this delay
                    stopwatch.Start();
                    SimulationRunning = false;
                }
            }
            catch (Exception ex)
            {
                //Debug.Log(string.Format("Exception in MechJebModuleLandingPredictions.RunSimulation\n{0}", ex.StackTrace));
                //Debug.LogException(ex);

                // the run is over: let the next one start (the flags were only cleared at the end of a successful run)
                if (sim.InputMultiplierHasError)
                    errorSimulationRunning = false;
                else
                    SimulationRunning = false;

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

                        if (newResult.MultiplierHasError)
                        {
                            if (errorResult != null)
                                errorResult.Release();
                            errorResult = newResult;
                        }
                        else
                        {
                            if (result != null)
                                result.Release();
                            result = newResult;

                            // the "Sim ..." info items: the air at the start of the simulated reentry
                            simDragScalar = result.Prediction.FirstDrag;
                            simLiftScalar = result.Prediction.FirstLift;
                            simDynamicPressurePa = result.Prediction.DynamicPressurekPa * 1000;
                            simMach = result.Prediction.Mach;
                            simSpeedOfSound = result.Prediction.SpeedOfSound;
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
        // the maps draw them from the map drawings data (Collect)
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

        // ---- the map drawings: the trajectory from the vessel (red, over the ground) and the landing point (blue) ----

        /// <summary>
        /// How far the predicted landing point moves (degrees of latitude or longitude), and its time (s), before the map's drawings are
        /// made again: a new result comes about five times a second, and most move the point by much less than a pixel.
        /// </summary>
        internal const double MAP_LAT_LON_TOLERANCE = 0.01, MAP_TIME_TOLERANCE = 1;

        // what the drawings were last made from
        private ReentrySimulation.Result _mapResult;
        private ReentrySimulation.Outcome _mapOutcome;
        private CelestialBody _mapBody;
        private double _mapLat, _mapLon, _mapEndUT;
        private bool _mapTrajectory, _mapWorld;
        private int _mapRevision;

        // the prediction the maps show: none landed or off
        private ReentrySimulation.Result MapResult => Enabled && Vessel != null && !Vessel.LandedOrSplashed ? DisplayResult : null;

        private bool MapTrajectory(ReentrySimulation.Result r) =>
            showTrajectory && r.Outcome != ReentrySimulation.Outcome.ERROR && r.Outcome != ReentrySimulation.Outcome.NO_REENTRY;

        int IMapDrawingSource.Revision
        {
            get
            {
                ReentrySimulation.Result r = MapResult;
                bool changed = (r == null) != (_mapResult == null) || (r != null && (
                    r.Outcome != _mapOutcome || r.Body != _mapBody || MapTrajectory(r) != _mapTrajectory || worldTrajectory != _mapWorld ||
                    // the hoverslam's prediction in place of the simulation's, or back
                    (r == _hoverslamResult) != (_mapResult == _hoverslamResult) ||
                    // the end only when something is drawn to it: in orbit (NO_REENTRY) the end's time moves with each result
                    ((r.Outcome == ReentrySimulation.Outcome.LANDED || MapTrajectory(r)) && (
                        Math.Abs(r.EndPosition.Latitude - _mapLat) > MAP_LAT_LON_TOLERANCE ||
                        Math.Abs(MechJebLib.Utils.Statics.Clamp180(r.EndPosition.Longitude - _mapLon)) > MAP_LAT_LON_TOLERANCE ||
                        Math.Abs(r.EndUT - _mapEndUT) > MAP_TIME_TOLERANCE))));
                _mapResult = r;
                if (!changed) return _mapRevision;
                if (r != null)
                {
                    _mapOutcome    = r.Outcome;
                    _mapBody       = r.Body;
                    _mapTrajectory = MapTrajectory(r);
                    _mapWorld      = worldTrajectory;
                    _mapLat        = r.EndPosition.Latitude;
                    _mapLon        = r.EndPosition.Longitude;
                    _mapEndUT      = r.EndUT;
                }

                return ++_mapRevision;
            }
        }

        // as the flight view's drawing (DrawFlightView): the landing point, and the path from the vessel now; over the ground it turns with the
        // body, in space (worldTrajectory) it is drawn in fixed axes as of now
        void IMapDrawingSource.Collect(MapDrawings into)
        {
            ReentrySimulation.Result r = MapResult;
            if (r == null || r.Body == null) return;
            if (r.Outcome == ReentrySimulation.Outcome.LANDED)
            {
                MapDrawingPoint p = into.NextPoint();
                p.Body      = r.Body;
                p.Latitude  = r.EndPosition.Latitude;
                p.Longitude = r.EndPosition.Longitude;
                p.Kind      = MapPointKind.Landing;
                p.Color     = Color.blue;
                p.UT        = r.EndUT;
                p.Source    = this;
            }

            if (!MapTrajectory(r)) return;
            double now = Planetarium.GetUniversalTime();
            double interval = Math.Max(Math.Min((r.EndUT - now) / 1000, 10), 0.1);
            MapDrawingLine line = into.NextLine();
            line.Body       = r.Body;
            line.AtUT       = now;
            line.Frame      = worldTrajectory ? MapLineFrame.Inertial : MapLineFrame.Surface;
            line.Color      = Color.red;
            line.FromVessel = true;
            line.Source     = this;
            Vector3d center = r.Body.position;
            using (Disposable<List<Vector3d>> list = r.TrajectoryFromNow(Orbit, Vessel.CoMD, now, interval, worldTrajectory))
            {
                List<Vector3d> points = list.value;
                for (int i = 0; i < points.Count; i++) line.Points.Add(points[i] - center);
            }
        }

        public MechJebModuleLandingPredictions(MechJebCore core) : base(core) { }
    }
}
