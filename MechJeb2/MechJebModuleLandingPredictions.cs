extern alias JetBrainsAnnotations;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using MechJebLib.Aerodynamics;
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

        /// <summary>
        ///     The longest it takes until a prediction shows a change of the orbit, in seconds: the run under way ends, the next one starts
        ///     after its delay and ends too, and the game sees each of these a frame late.
        /// </summary>
        internal double TimeToShowAChange => 2 * _normal.LastTime + _normal.Delay / 1000d + 2 * Time.unscaledDeltaTime;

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
            if (AerobrakeNodeInPlan)
                aerobrakeNode.RemoveSelf();
            aerobrakeNode = null;
        }

        private bool AerobrakeNodeInPlan => aerobrakeNode != null && Vessel != null && Vessel.patchedConicSolver != null &&
            Vessel.patchedConicSolver.maneuverNodes.Contains(aerobrakeNode);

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
                LogFailure(ex);
            }
        }

        private string _lastFailure;

        // Only the first time: a failing simulation is retried every few milliseconds. From any thread.
        private void LogFailure(Exception ex)
        {
            string text = ex.ToString();
            if (text == _lastFailure)
                return;
            _lastFailure = text;
            Dispatcher.InvokeAsync(() => Debug.LogException(ex));
        }

        public override void OnUpdate() => MaintainAerobrakeNode();

        protected void StartSimulation(bool addParachuteError)
        {
            RunKind kind = KindOf(addParachuteError);
            kind.Watch.Restart(); //starts a timer that times how long the simulation takes

            Orbit patch = GetReenteringPatch() ?? Orbit;
            bool landingEngaged = Core.Landing.Enabled;
            int chutesStage = landingEngaged && deployChutes ? limitChutesStage : -1;
            List<ModuleAeroSurface> airbrakesToOpen = landingEngaged ? Core.Landing.AirbrakesToOpen() : null;
            if (!TryMakeInputs(patch, patch.StartUT, dropStage, chutesStage, airbrakesToOpen, out ReentrySimulation.Inputs inputs))
            {
                kind.Watch.Reset(); // due again on the next tick
                return;
            }

            // the landing turns retrograde under its parachutes
            bool holdsEntryAttitude = landingEngaged && !VesselState.ParachuteDeployed;
            if (holdsEntryAttitude)
                inputs.EntryAttitude = Core.Landing.EntryAttitude;
            inputs.SteeringAngle = Core.Landing.Entry.SteeredAngle;
            inputs.SkipsFreefall = !noSkipToFreefall;

            // Is this a simulation run with errors added? If so then add some error to the parachute multiple
            if (addParachuteError)
            {
                inputs.ParachuteMultiplier *= 1d + (random.Next(1000000) - 500000d) / 10000000d;
                inputs.MultiplierHasError = true;
            }

            ReentrySimulation sim = ReentrySimulation.Borrow(inputs);

            // running only once it is queued: an exception above (a part mid-decouple, a degenerate orbit) with the flag set would
            // leave it set, and no simulation of that kind would ever start again
            kind.Running = true;

            // _generation changes only on the main thread
            sim.Generation = _generation;

            //Run the simulation in a separate thread
            ThreadPool.QueueUserWorkItem(RunSimulation, sim);
        }

        /// <summary>
        ///     Runs one simulation from now on the thread pool, whether or not the landing is engaged: with the stage it would drop, and the
        ///     parachutes and airbrakes it would open. Main thread.
        /// </summary>
        /// <param name="orbit">The vessel's, or one it isn't on yet: the one a deorbit burn made now would give</param>
        /// <param name="attitude">The entry attitude held</param>
        /// <param name="done">
        ///     Called once on the main thread, after this returned true, with the result, which is released after it. Null when the simulation
        ///     gave no answer: it failed, or the vessel changed during it. The caller asks again then too. Not called when the vessel is gone.
        /// </param>
        /// <param name="steeringAngle">An angle of attack to steer with, in degrees, instead of the one of the entry attitude</param>
        /// <param name="anglesToCheck">
        ///     The angles <see cref="ReentrySimulation.Result.HoldingAngles" /> is chosen from. The list is the simulation's from then on.
        /// </param>
        /// <returns>
        ///     False when it can't start yet: FAR is working out the vessel's shape, or the start failed. <paramref name="done" /> isn't called,
        ///     and the caller asks again later, with the orbit and the attitude there are then.
        /// </returns>
        internal bool Simulate(Orbit orbit, EntryAttitude attitude, Action<ReentrySimulation.Result> done, double? steeringAngle = null,
            List<double> anglesToCheck = null)
        {
            MechJebModuleLandingAutopilot landing = Core.Landing;
            try
            {
                if (!TryMakeInputs(orbit, VesselState.Time, landing.EntryDropStage, landing.ChutesStage, landing.AirbrakesToOpen(),
                        out ReentrySimulation.Inputs inputs))
                    return false;

                inputs.EntryAttitude = attitude;
                inputs.SteeringAngle = steeringAngle;
                inputs.AnglesToCheck = anglesToCheck;

                ReentrySimulation sim = ReentrySimulation.Borrow(inputs);
                ThreadPool.QueueUserWorkItem(_ => RunFor(done, sim));
                return true;
            }
            catch (Exception ex)
            {
                // a part mid-decouple, a degenerate orbit
                LogFailure(ex);
                return false;
            }
        }

        // on a thread of the pool
        private void RunFor(Action<ReentrySimulation.Result> done, ReentrySimulation sim)
        {
            ReentrySimulation.Result result = null;
            try
            {
                result = sim.RunSimulation();
            }
            catch (Exception ex)
            {
                LogFailure(ex);
            }

            Dispatcher.InvokeAsync(() =>
            {
                sim.Release();
                HandOver(result, done);
            });
        }

        private void HandOver(ReentrySimulation.Result result, Action<ReentrySimulation.Result> done)
        {
            try
            {
                if (result?.Exception != null)
                    LogFailure(result.Exception);

                if (Vessel == null)
                    return;

                bool hasAnswer = result != null && result.Outcome != ReentrySimulation.Outcome.ERROR;
                done(hasAnswer ? result : null);
            }
            finally
            {
                result?.Release();
            }
        }

        // What every simulation starts from: the vessel as it is now, without what goes with the stage to drop (-1 for none), its parachutes
        // opened by the landing down to chutesStage (-1 when it opens none), its airbrakes to open (null for none), and the landing's
        // braking. False while FAR has no aerodynamics for the vessel yet.
        private bool TryMakeInputs(Orbit orbit, double ut, int stageToDrop, int chutesStage, List<ModuleAeroSurface> airbrakesToOpen,
            out ReentrySimulation.Inputs inputs)
        {
            inputs = null;
            CelestialBody body = orbit.referenceBody;

            // the drag cube copy of every part is the costly part of a start, and an orbit that does not reenter needs none
            bool reenters = ReentrySimulation.OrbitReenters(orbit, ut, decelEndAltitudeASL);
            FARShape farShape = null;
            if (reenters && !TryGetFARShape(body, stageToDrop, out farShape))
                return false;

            // The curves used for the sim are not thread safe so we need a copy used only by the thread
            ReentrySimulation.SimCurves curves = ReentrySimulation.SimCurves.Borrow(body);
            SimulatedVessel vessel = reenters
                ? SimulatedVessel.Borrow(Vessel, curves, ut, chutesStage, stageToDrop, farShape, airbrakesToOpen)
                : null;

            bool dropsAStage = stageToDrop >= 0;
            Vector3d torque = EntryTorque(stageToDrop);
            BrakingStage(body, dropsAStage, out double exhaustVelocity, out double stageDeltaV);
            bool hasLanding = Result != null && Result.Outcome == ReentrySimulation.Outcome.LANDED && Result.Body != null;

            inputs = new ReentrySimulation.Inputs
            {
                Orbit                 = orbit,
                StartUT               = ut,
                Vessel                = vessel,
                Curves                = curves,
                PitchTorque           = torque.x,
                YawTorque             = torque.z,
                DescentSpeedPolicy    = descentSpeedPolicy,
                DecelerationEndASL    = decelEndAltitudeASL,
                MaxThrustAcceleration = dropsAStage ? 0 : VesselState.LimitedMaxThrustAcceleration,
                ExhaustVelocity       = exhaustVelocity,
                StageDeltaV           = stageDeltaV,
                ParachuteMultiplier   = parachuteSemiDeployMultiplier,
                LandingSiteASL        = hasLanding ? Result.EndASL : 0,
                FirstStep             = FIRST_DT,
                ShortestStep          = Time.fixedDeltaTime,
                MaxOrbits             = maxOrbits
            };
            return true;
        }

        // The torque the controls have in the entry, in kN m: x in pitch, z in yaw. Without the control surfaces: what they give depends on
        // the air, and the simulation works it out as it goes. Without the gimbals of an engine that burns now: it is off in the entry.
        // Without what goes with the stage to drop, or -1 for none.
        private Vector3d EntryTorque(int stageToDrop)
        {
            Vector6 surfaces = VesselState.TorqueControlSurface;
            Vector6 gimbals = VesselState.TorqueGimbal;
            Vector3d torque = VesselState.TorqueAvailable;
            torque -= Vector3d.Max(surfaces.Positive, surfaces.Negative);
            torque -= Vector3d.Max(gimbals.Positive, gimbals.Negative);
            if (stageToDrop < 0)
                return torque;

            Vector3d kept = Vector3d.zero;
            foreach (Part part in Vessel.parts)
            {
                if (part.IsDecoupledInStage(stageToDrop))
                    continue;

                foreach (PartModule module in part.Modules)
                    if (module.isEnabled && (module is ModuleReactionWheel || module is ModuleRCS))
                    {
                        ((ITorqueProvider)module).GetPotentialTorque(out Vector3 positive, out Vector3 negative);
                        kept += Vector3d.Max(positive.Abs(), negative.Abs());
                    }
            }

            return Vector3d.Min(torque, kept);
        }

        private readonly CurrentFARShape _farShape = new CurrentFARShape();

        // The vessel's shape in FAR for a run; null for stock's aerodynamics, which are an estimate with FAR installed: FAR only knows the
        // whole vessel, not what a stage drop will leave of it. False while FAR is working it out.
        private bool TryGetFARShape(CelestialBody body, int stageToDrop, out FARShape shape)
        {
            shape = null;
            return stageToDrop >= 0 || _farShape.TryGet(Vessel, body, out shape);
        }

        /// <summary>
        ///     The whole vessel's shape in FAR at the current body, which shares its answers with the landing's simulations. Null when there is
        ///     none: without FAR, while FAR is working it out, and when FAR can't be used. The hoverslam then goes on with the estimate from
        ///     stock's drag cubes, where the landing waits for FAR: an approximate plan is better than a late one.
        /// </summary>
        internal FARShape WholeVesselFARShape()
        {
            _farShape.TryGet(Vessel, MainBody, out FARShape shape);
            return shape;
        }

        /// <summary>
        ///     FAR is installed, but can't be used for this vessel: the simulations estimate its aerodynamics from stock's drag cubes, with a
        ///     small part of the lift it has in FAR and nothing of what turns it.
        /// </summary>
        internal bool FARIsOnlyEstimated => FARMod.IsInstalled && (!FARMod.IsUsable || _farShape.HasFailed);

        // The vacuum exhaust velocity and the Δv left of the stage that will brake (the current one, the last stage with Δv), so the
        // simulation can grow the thrust acceleration as the burn spends mass. Both 0, no growth, on a body with an atmosphere (its
        // braking policy doesn't use it), with a stage to drop first, or before the stage stats exist.
        private void BrakingStage(CelestialBody body, bool dropsAStage, out double exhaustVelocity, out double stageDeltaV)
        {
            exhaustVelocity = 0;
            stageDeltaV     = 0;
            if (descentSpeedPolicy == null || body.atmosphere || dropsAStage)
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
                LogFailure(ex);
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

                    // otherwise the last prediction stays until the next one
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
                            LogFailure(newResult.Exception);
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
                if (AerobrakeNodeInPlan && aerobrakeNode.UT < VesselState.Time && VesselState.AltitudeASL > MainBody.RealMaxAtmosphereAltitude())
                    RemoveAerobrakeNode();

                //Update or create node if necessary:
                ReentrySimulation.Result r = Result;

                // a new result comes at most five times a second: the node is solved and the flight plan updated only for one
                if (r != null && r.ID == _aerobrakeNodeResultId && AerobrakeNodeInPlan)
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

                    if (AerobrakeNodeInPlan)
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
                    RemoveAerobrakeNode();
                }
            }
            else
            {
                //Remove aerobrake node when it is turned off or the node executor runs:
                RemoveAerobrakeNode();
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
