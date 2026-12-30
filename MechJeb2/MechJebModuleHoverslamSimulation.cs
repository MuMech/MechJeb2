#nullable enable

extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Functions;
using MechJebLib.HoverslamSimulation;
using MechJebLib.Primitives;
using MechJebLibBindings;
using UnityEngine;
using static System.Math;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public class MechJebModuleHoverslamSimulation : ComputerModule
    {
        // The seconds until the coast meets the terrain, from the orbit alone (the simulation needn't run): NaN in orbit or landed, 0
        // when the orbit never reaches the terrain's radius.
        // TODO: have the integrator produce this value in the background thread
        // (this isn't as expensive as an ODE integrator but there is multiple kepler solves every tick)
        internal double ImpactCountdown()
        {
            if (Orbit.PeA > 0 || Vessel.Landed) return double.NaN;

            double impactTime = VesselState.Time;
            try
            {
                for (int iter = 0; iter < 10; iter++)
                {
                    // the ground under that point at impactTime: the body turns until then
                    MainBody.GetLatLngAltAtUT(impactTime, Orbit.WorldBCIPositionAtUT(impactTime), out double lat, out double lng, out _);
                    double terrainRadius = MainBody.Radius + MainBody.TerrainAltitude(lat, lng);
                    impactTime = Orbit.NextTimeOfRadius(VesselState.Time, terrainRadius);
                }
            }
            catch (ArgumentException)
            {
                return 0;
            }
            catch (ArithmeticException)
            {
                return 0;
            }

            return impactTime - VesselState.Time;
        }

        // TODO: the ignition countdown shows numbers like e.g. -1.2s in flight if the cycles/second is 1.0s -- not sure how to fix
        // TODO: DeltaV counts down even if you don't ignite and i'm not entirely certain what to do about it
        // TODO: DeltaV doesn't account for planned vertical descent deltaV

        // the biome of the predicted landing site (kOS's BIOME)
        public string Biome() => IsFinite(LandingUT) ? MainBody.GetExperimentBiomeSafe(Lat, Lng) : "N/A";

        // the terrain at the predicted landing site, in degrees and in metres above sea level
        public double Slope;
        public double TerrainAltitude;

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public bool MapLandingPrediction = true;

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public readonly EditableDouble SimRecalcInterval = new EditableDouble(1.0);

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public readonly EditableDoubleMult VerticalAuthority = EditableRanges.Of(new EditableDoubleMult(0.5, 0.01), 0, 1);

        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public readonly EditableDouble VerticalAltitude = new EditableDouble(100);

        // the share of the thrust the burn's plan leaves spare, for the autopilot's throttle to make up a late burn; only when the
        // engines can throttle down that far (PlannedThrottle)
        [Persistent(pass = (int)(Pass.GLOBAL | Pass.TYPE))]
        public readonly EditableDoubleMult ThrustReserve = EditableRanges.Of(new EditableDoubleMult(0.1, 0.01), 0, 0.5);

        // TODO: push throttle limiters into simulation:  minthrottle, maxthrottle, maxaccel
        // TODO: disable maxQ throttle limiter -- you want more throttle to reduce dynamic pressure on landing (sse issue #706)
        //       (might be a fix in the thrustcontroller to not limit due to maxQ if we're burning to slow down, not speed up)
        // TODO: look at the way diff throttle leaks into vacstats through thrustPercentage in SimVesselUpdater?  that seems kind of awful
        //       (diff throttle should really just be handled by the user by increasing margins)
        // TODO: should consider turning off the autostage limit for this autopilot, or having private values
        //       (requires a big rethink of how staging and throttle settings interact with autopilots)
        // TODO: hotstaging lead time integration?  (does hotstaging make any sense for landing?)
        // TODO: VerticalAuthority needs better integration with the prediction.
        // TODO: what does VerticalAuthority mean?  for stock it is just halfway between hover and max.  for a unthrottleable
        //       engine it should just be the same to give 50% duty cycle.  for a throttleable engine, it should probably be
        //       halfway between min and max throttle, even though we can PWM if we have to.
        // TODO: should we be able to disable PWM for throttleable engines to avoid consuming ignitions?
        // TODO: somehow wire up DisengageAutopilot to the ToggleInfoItem
        // TODO: going to need to have spoolup for RO/RF--on a long enough timeline someone will ask about nuclear landers
        // TODO: principia integration and gravitational harmonics
        // TODO: could we check for the presence of the old suicide burn countdown timer in a user's config and then
        //       delete that, and add the new hoverslam info item menu automagically?

        private List<FuelStats> _vacStats => Core.StageStats.VacStats;

        // ReSharper disable MemberCanBePrivate.Global
        public Vector3d LandingPosition;
        public double IgnitionUT;
        public double LandingUT;
        public double FinalThrustAccel;
        public double Lat;
        public double Lng;
        public double IgnitionCountdown => IgnitionUT - VesselState.Time;
        public double LandingCountdown  => LandingUT - VesselState.Time;
        public double DeltaV;
        public double FinalDescentSpeed; // should be positive
        public Vector3d IgnitionAttitude;

        /// <summary>
        ///     The throttle the plan burns at: 1 less the thrust reserve, or 1 when the active engines can't throttle down that far
        ///     (throttle-locked engines, or none active yet).
        /// </summary>
        public double PlannedThrottle = 1;

        /// <summary>
        ///     The last published run's ignition less the time of the state it started from: during the burn, how far the vessel is
        ///     ahead of the plan (positive: it could coast that long) or behind it (negative). NaN with no run.
        /// </summary>
        internal double PlanLead = double.NaN;

        /// <summary>The last published run found no ignition that lands: the burn needs all the thrust there is.</summary>
        internal bool TooLate;

        /// <summary>Counts the runs published, for a user that acts once per run.</summary>
        internal int RunsPublished;

        // the time of the state the running job started from
        private double _runStartUT = double.NaN;

        // the throttle a plan burns at now: 1 less the reserve, when the active engines reach down to it
        private double ReachableThrottle()
        {
            double f = 1 - Clamp(ThrustReserve.Val, 0, 0.5);
            double max = VesselState.MaxThrustAcceleration;
            return max > 0 && VesselState.MinThrustAcceleration <= f * max + 1e-9 ? f : 1;
        }
        // ReSharper restore MemberCanBePrivate.Global

        /// <summary>
        ///     The predicted path over the ground, from the run's start: the coast, the burn down to the vertical phase's altitude
        ///     (<see cref="LandingUT" />), then the vertical phase down to the ground at the touchdown time, which slows evenly from the final descent speed. Empty with no
        ///     prediction.
        /// </summary>
        public readonly List<AbsoluteVector> Path = new List<AbsoluteVector>();

        private readonly ReferenceFrame _pathFrame = new ReferenceFrame();

        private double _lastCycleUT;

        private readonly HoverslamSimulation.HoverslamSimulationManager _manager = new HoverslamSimulation.HoverslamSimulationManager();
        private readonly HoverslamSimulation _hoverslam = new HoverslamSimulation();
        private readonly HoverslamAirReader _air = new HoverslamAirReader();

        // No prediction until a run publishes one. The fields' defaults (LandingUT 0, Lat/Lng 0) read as a finite
        // prediction, and a module that is never enabled never resets them, so the map marker would show at 0°, 0°.
        public MechJebModuleHoverslamSimulation(MechJebCore core) : base(core) => ClearResults();

        // Off until a user turns it on through Users: the Hoverslam window's prediction switch (also a custom window item), the
        // hoverslam autopilot while engaged, the Warp Helper while it warps to the hoverslam burn, and kOS.
        public override void OnStart(PartModule.StartState state)
        {
            Core.AddMapDrawing(DrawOnMap);
        }

        // on the maps: the predicted landing point
        private void DrawOnMap(MapDrawings map)
        {
            if (HighLogic.LoadedSceneIsEditor || !MapLandingPrediction || !IsFinite(LandingUT)) return;
            map.Point(MainBody, Lat, Lng, MapPointKind.Hoverslam, Color.magenta, LandingUT);
        }

        protected override void OnModuleEnabled() => Reset();

        // with no user left (the autopilot is one while engaged), the planned descent speed goes too
        protected override void OnModuleDisabled()
        {
            Reset();
            FinalDescentSpeed = 0;
        }

        // the job running when Reset cancelled it: what it leaves when it stops belongs to the state before the reset
        private bool _discardResult;

        // the last failure logged: a failing run is retried every interval, so it is logged once until it changes
        private string? _lastFailure;

        private void ClearResults()
        {
            LandingPosition = new Vector3d(double.NaN, double.NaN, double.NaN);
            IgnitionUT = double.NaN;
            LandingUT = double.NaN;
            Path.Clear();
            DeltaV = double.NaN;
            IgnitionAttitude = new Vector3d(double.NaN, double.NaN, double.NaN);
            Lat = 0;
            Lng = 0;
            Slope = 0;
            TerrainAltitude = 0;
            FinalThrustAccel = -1;
            PlanLead = double.NaN;
            TooLate = false;
            // FinalDescentSpeed and PlannedThrottle stay: the autopilot's burn steers by it after the simulation resets in the last metres
        }

        private void Reset()
        {
            ClearResults();
            _hoverslam.Cancel();
            // a stopped job's result is dropped now; a running one's when it stops
            if (!_hoverslam.TryMarkReady())
                _discardResult = true;
            _lastCycleUT = 0;
        }

        private double CalculateDeltaV(double burnTime)
        {
            Core.StageStats.RequestUpdate();

            int lastNonZeroIndex = -1;
            double dv = 0;

            for (int mjPhase = _vacStats.Count - 1; mjPhase >= 0 && burnTime > 0; mjPhase--)
            {
                FuelStats stage = _vacStats[mjPhase];

                if (stage.DeltaV <= 0)
                    continue;

                lastNonZeroIndex = mjPhase;
                // the plan burns the stage at PlannedThrottle, so for longer
                double stageTime = stage.DeltaTime / PlannedThrottle;
                double bt = stageTime < burnTime ? stageTime : burnTime;

                dv += Astro.DeltaVFromMassThrustIspBurntime(stage.StartMass, stage.Thrust * PlannedThrottle, stage.Isp, bt);
                burnTime -= bt;
            }

            // the burn outlasts the propellant: count the rest at the last stage's final acceleration, the delta-v still missing, since
            // burning it from the stage's start mass again would take it past its empty mass (a negative mass, NaN in Release)
            if (burnTime > 0 && lastNonZeroIndex > -1)
            {
                FuelStats stage = _vacStats[lastNonZeroIndex];

                dv += stage.Thrust * PlannedThrottle / stage.EndMass * burnTime;
            }

            return dv;
        }

        // TODO: we don't account for the height of the rocket here
        private double GetGroundRadius() =>
            IsFinite(LandingUT) ? MainBody.Radius + TerrainAltitude : MainBody.Radius;

        public override void OnFixedUpdate()
        {
            double r = GetGroundRadius();

            // an ellipse that never rises above the final descent height has nothing to plan; ApR is negative on a hyperbola, which always
            // rises again
            if (!Vessel.VesselOffGround() || Orbit.PeA > 0 || (Orbit.eccentricity < 1 && Orbit.ApR < r + VerticalAltitude))
            {
                Reset();
                return;
            }

            // a finished run is published at once, not at the next interval: the first result after the module is turned on (an
            // autopilot engaged with the prediction off, under warp too) waits only for the solve
            if (_hoverslam.IsCompleted || _hoverslam.IsFaulted || _hoverslam.IsCancelled)
                PublishRun();

            if (VesselState.Time < _lastCycleUT + SimRecalcInterval * TimeWarp.CurrentRate)
                return;

            Core.StageStats.RequestUpdate();

            // no stages, no landing: nothing published from an earlier run stays
            if (_vacStats.Count <= 0)
            {
                ClearResults();
                return;
            }

            if (!_hoverslam.TryMarkReady())
                return;

            StartRun(r);
        }

        private void PublishRun()
        {
            // the job Reset cancelled: what it left is not this flight's
            bool discard = _discardResult;
            _discardResult = false;

            if (!discard && _hoverslam.IsCompleted)
            {
                _lastFailure = null;

                LandingPosition = _hoverslam.Rf.V3ToWorldRotated();
                IgnitionUT = _hoverslam.IgnitionUT;
                IgnitionAttitude = _hoverslam.IgnitionAttitude.V3ToWorldRotated();
                LandingUT = _hoverslam.LandingUT;
                FinalThrustAccel = _hoverslam.FinalThrustAccel;
                MainBody.GetLatLngAltAtUT(LandingUT, LandingPosition, out Lat, out Lng, out _);
                TerrainAltitude = MainBody.TerrainAltitude(Lat, Lng, !MainBody.ocean);
                Slope = MainBody.GetPQSSlopeDegrees(Lat, Lng);
                // in the air the drag does part of the braking and the pressure takes thrust: only the run knows the delta-v
                DeltaV = MainBody.atmosphere
                    ? _hoverslam.Dv
                    : CalculateDeltaV(LandingCountdown - (IgnitionUT < VesselState.Time ? 0 : IgnitionCountdown));
                PlanLead = IgnitionUT - _runStartUT;
                TooLate = _hoverslam.TooLate;
                RunsPublished++;
                PublishPath();
            }

            else if (!discard && _hoverslam.IsFaulted)
            {
                // a failed run leaves nothing: the autopilot, the info items and kOS would act on the last good result
                ClearResults();
                string failure = _hoverslam.Exception?.ToString() ?? "no exception";
                if (failure != _lastFailure)
                {
                    _lastFailure = failure;
                    Print($"[MechJebModuleHoverslamSimulation] run failed (logged once until it changes or works): {failure}");
                }
            }

            _hoverslam.TryMarkReady();
        }

        // The run's path, over the ground: its inertial positions turned into the world's axes now, then into latitude, longitude
        // and radius at each point's time. The vertical phase ends it, straight down onto the ground.
        private void PublishPath()
        {
            Path.Clear();
            _pathFrame.UpdateAtCurrentTime(MainBody);

            for (int i = 0; i < _hoverslam.PathR.Count; i++)
                Path.Add(_pathFrame.ToAbsolute(_hoverslam.PathR[i].V3ToWorldRotated(), _hoverslam.PathUT[i]));

            double touchdownUT = FinalDescentSpeed > 0 ? LandingUT + 2 * VerticalAltitude / FinalDescentSpeed : LandingUT;
            Path.Add(new AbsoluteVector { Latitude = Lat, Longitude = Lng, Radius = MainBody.Radius + TerrainAltitude, UT = touchdownUT });
        }

        // Copies the vessel and the air for the run about to start. The last run is over, so it no longer reads its own copies.
        private void ReadAir(double groundRadius)
        {
            FARShape? farShape = Core.GetComputerModule<MechJebModuleLandingPredictions>()?.WholeVesselFARShape();
            Vector3d landingSiteUp = IsFinite(LandingUT) ? MainBody.GetSurfaceNVector(Lat, Lng) : VesselState.Up;
            _air.StartRun(Vessel, farShape, landingSiteUp, groundRadius, VesselState.Time);
        }

        // only with the last job stopped and marked ready
        private void StartRun(double r)
        {
            _manager.Reset();

            // the plan's stages burn at PlannedThrottle: the same propellant over a longer time
            PlannedThrottle = ReachableThrottle();

            bool canBurn = _vacStats.Exists(stage => stage.DeltaV > 0);
            if (!canBurn)
                return;

            if (MainBody.atmosphere)
                ReadAir(r);

            V3 w = 2 * PI / MainBody.rotationPeriod * V3.northpole;

            // TODO: if VesselState.LowestUllage drops below 1.0, but we're already doing the burn, we should not re-add ullage computations (but this is a pathological edge-case).
            // TODO: this is relying on the ullage status of the currently active engines, should put ullage status into the fuelsim and check the status of the first dv>0 stage.
            // TODO: should always do the RCS ullage burn since it is part of the plan (don't want to get ahead or behind).
            // TODO: in theory we should also sim the RCS continuously burning as the engine is spooling up.
            bool needsRCSUllage = ReflectionUtils.IsLoadedRealFuels && VesselState.LowestUllage < 1.0;
            int lastKSPStage = -1;

            for (int mjPhase = _vacStats.Count - 1; mjPhase >= 0; mjPhase--)
            {
                FuelStats fuelStats = _vacStats[mjPhase];

                if (fuelStats.DeltaV <= 0)
                    continue;

                Lazy<HoverslamAerodynamics>? aerodynamics = MainBody.atmosphere ? _air.AerodynamicsOf(Vessel, fuelStats) : null;

                if (needsRCSUllage && IsFinite(fuelStats.RcsUllageTime) && fuelStats.RcsUllageTime > 0)
                {
                    double m0 = fuelStats.StartMass * 1000;
                    double thrust = fuelStats.RcsThrust * 1000; // kN to N, as the masses are in kg
                    double isp = fuelStats.RcsISP;
                    double bt = fuelStats.RcsUllageTime;
                    double mf = Astro.MassFromMassThrustIspBurntime(m0, thrust, isp, bt);
                    _manager.AddStage(m0, mf, thrust, isp, fuelStats.KSPStage, mjPhase, aerodynamics);
                    needsRCSUllage = false;
                }

                int deltaStage = lastKSPStage - fuelStats.KSPStage;

                // for every stage, we need to include a coast for the correct staging delays.
                if (deltaStage > 0)
                {
                    double stagingDelay = Core.Staging.Rules.AutostagePreDelay;

                    if (deltaStage > 1)
                    {
                        // XXX: tiny bug, if the stage doesn't decouple the next stage doesn't get a post-delay,
                        //      probably not worth the effort to fix.
                        double nextDelay = Core.Staging.Rules.AutostagePreDelay + Core.Staging.Rules.AutostagePostDelay;
                        if (nextDelay < PhysicsGlobals.StagingCooldownTimer)
                            nextDelay = PhysicsGlobals.StagingCooldownTimer;

                        stagingDelay += nextDelay * (deltaStage - 1);
                    }

                    _manager.AddCoast(fuelStats.StartMass * 1000, fuelStats.StartMass * 1000, stagingDelay, fuelStats.KSPStage, mjPhase,
                        aerodynamics);
                }

                _manager.AddStage(fuelStats.StartMass * 1000, fuelStats.EndMass * 1000, fuelStats.Thrust * 1000 * PlannedThrottle, fuelStats.Isp,
                    fuelStats.KSPStage, mjPhase, aerodynamics);

                lastKSPStage = fuelStats.KSPStage;
            }

            double g = MainBody.gravParameter / (r * r);
            double a = g + Clamp01(VerticalAuthority) * (FinalThrustAccel - g);
            FinalDescentSpeed = FinalThrustAccel < 0 ? 0 : Sqrt(Max(2.0 * (a - g) * VerticalAltitude, 0));

            _manager.Initial(Core.StageStats.VacR, Core.StageStats.VacV, Core.StageStats.VacT, MainBody.gravParameter, w);
            _runStartUT = Core.StageStats.VacT;
            _manager.TargetConditions(r + VerticalAltitude, FinalDescentSpeed);

            _manager.Reconfigure(_hoverslam);
            if (!_hoverslam.TryStartJob())
                throw new Exception("[MechJebModuleHoverslamSimulation] could not start job");

            _lastCycleUT = VesselState.Time;
        }
    }
}
