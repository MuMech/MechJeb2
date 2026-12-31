#nullable enable

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using LandingProcedure = MechJebLib.Planes.Procedures.Landing;

namespace MuMech
{
    /// <summary>What a landing does, in as much detail as the player wants to see.</summary>
    public enum PlaneLandingStatus
    {
        /// <summary>It works out how the plane glides, and the autopilot's own holds fly meanwhile.</summary>
        LEARNS_THE_GLIDE,

        /// <summary>Too slow to turn, as in thin air: the plane goes down straight on until the wings carry it.</summary>
        TOO_SLOW,

        /// <summary>It has no path yet, and flies straight on.</summary>
        PLANS,

        /// <summary>No path is long enough for its height: it goes down as fast as it can, and has a plan lower down or lands late.</summary>
        TOO_HIGH,

        /// <summary>Straight on along its path, with the engine.</summary>
        FLIES_TO_THE_FINAL,

        /// <summary>The same without the engine.</summary>
        GLIDES_TO_THE_FINAL,
        TURNS,
        SPIRALS,
        LAST_TURN,

        /// <summary>After too many go-arounds it only flies rounds before the final, and leaves the landing to the player.</summary>
        CIRCLES,

        /// <summary>It has no path to the final, and gets to the runway on the straight way.</summary>
        GOES_STRAIGHT_IN,

        /// <summary>The runway is out of reach.</summary>
        SHORT,
        FINAL,
        FLARE,
        ROLLOUT,

        /// <summary>It brakes where it came down: before the runway, beside it or past its end.</summary>
        BRAKES_OFF_THE_RUNWAY,
        GOES_AROUND
    }

    /// <summary>
    ///     Lands a plane on a runway from any height with air, with its engines or without: to the final, down to the runway, flare,
    ///     and a stop on it.  The plane autopilot flies it.  Near the ground a touch of the stick gives the plane back to the player
    ///     for good.
    /// </summary>
    public class MechJebModulePlaneLanding : ComputerModule, IPlaneProcedure
    {
        /// <summary>How steep the glide path is with engines [°].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble GlideAngle = EditableRanges.Of(new EditableDouble(3), 1.5, 10);

        private readonly RouteTerrain   _groundOnTheWay;
        private readonly FinalObstacles _obstacles;

        private LandingProcedure? _landing;
        private GlideTableKeeper? _tables;

        /// <summary>
        ///     The landing gives up after this time without a table [s].  The holds that fly until then don't look for the runway, and a
        ///     plane that glides only gets lower.
        /// </summary>
        private const double LONGEST_WAIT_FOR_A_TABLE = 30;

        private double         _askedAt;

        /// <summary>It has its table, and flies the plane.  Until then the autopilot's own holds do.</summary>
        private bool _hasBegun;

        /// <summary>The gear went down before the landing had its table, and stays down until the landing wants it down too.</summary>
        private bool _gearIsDownEarly;

        /// <summary>Since the loads in use were found.</summary>
        private bool _mayHaveLostParts;

        private PlaneSpeedHold _playersSpeedHold;

        /// <summary>In the last physics step.</summary>
        private LandingPhase _phaseBefore;

        public MechJebModulePlaneLanding(MechJebCore core) : base(core)
        {
            _groundOnTheWay = new RouteTerrain(new GameTerrain(core));
            _obstacles      = new FinalObstacles(core);
        }

        private MechJebModulePlaneAutopilot Autopilot => Core.Plane;

        /// <summary>The runway in use, in the direction the plane lands in, or null.</summary>
        internal Runway? Runway { get; private set; }

        /// <summary>The landing that flies now, or the last one.</summary>
        internal LandingProcedure? Landing => _landing;

        /// <summary>How the plane glides, as the landing knows it.  Empty until it is filled for the first time.</summary>
        internal GlideTable? Table => _tables?.Table;

        /// <summary>What stands in the way of the final.</summary>
        internal FinalObstacles Obstacles => _obstacles;

        /// <summary>The player allows the engines.  Whether they are strong enough is for the landing to say.</summary>
        public bool MayUseEngine { get; private set; }

        public bool IsLanding => _landing != null && Autopilot.Enabled && Autopilot.Procedure == this;

        public LandingPhase Phase => _landing?.Phase ?? LandingPhase.TO_THE_FINAL;

        /// <summary>The way that is flown doesn't count on the engine: the player didn't allow it, or it is too weak.</summary>
        internal bool IsGliding => _landing?.Plan != null && !_landing.Plan.HasEngine;

        // ---- what it does now ----

        internal PlaneLandingStatus Status
        {
            get
            {
                if (_landing == null || !_tables!.IsReady)
                    return PlaneLandingStatus.LEARNS_THE_GLIDE;

                switch (_landing.Phase)
                {
                    case LandingPhase.WAITING:
                        return PlaneLandingStatus.TOO_SLOW;
                    case LandingPhase.TO_THE_FINAL:
                        return StatusOnTheWay(_landing);
                    case LandingPhase.SHORT:
                        return ReachesTheRunwayStraightIn(_landing) ? PlaneLandingStatus.GOES_STRAIGHT_IN : PlaneLandingStatus.SHORT;
                    case LandingPhase.FINAL:
                        return PlaneLandingStatus.FINAL;
                    case LandingPhase.FLARE:
                        return PlaneLandingStatus.FLARE;
                    case LandingPhase.ROLLOUT:
                    case LandingPhase.LANDED:
                        return IsOverTheRunway ? PlaneLandingStatus.ROLLOUT : PlaneLandingStatus.BRAKES_OFF_THE_RUNWAY;
                    case LandingPhase.GO_AROUND:
                        return PlaneLandingStatus.GOES_AROUND;
                    default:
                        throw new InvalidOperationException("no status for the phase " + _landing.Phase);
                }
            }
        }

        private bool IsOverTheRunway
        {
            get
            {
                V3 place = Autopilot.State.Place;
                double along = Runway!.Along(place);
                bool isBetweenTheEnds = along >= 0 && along <= Runway.Length;
                return isBetweenTheEnds && Math.Abs(Runway.Across(place)) <= Runway.Width / 2;
            }
        }

        private PlaneLandingStatus StatusOnTheWay(LandingProcedure landing)
        {
            if (landing.HasGivenUp)
                return PlaneLandingStatus.CIRCLES;
            if (landing.FallsShort)
                return PlaneLandingStatus.SHORT;
            if (landing.IsTooHigh)
                return PlaneLandingStatus.TOO_HIGH;

            switch (landing.Step)
            {
                case LandingStep.PLANNING:
                    return PlaneLandingStatus.PLANS;
                case LandingStep.STRAIGHT:
                    return IsGliding ? PlaneLandingStatus.GLIDES_TO_THE_FINAL : PlaneLandingStatus.FLIES_TO_THE_FINAL;
                case LandingStep.TURN:
                    return PlaneLandingStatus.TURNS;
                case LandingStep.SPIRAL:
                    return StatusOnTheCircle(landing);
                case LandingStep.LAST_TURN:
                    return PlaneLandingStatus.LAST_TURN;
                default:
                    throw new InvalidOperationException("no status for the step " + landing.Step);
            }
        }

        /// <summary>
        ///     A landing that begins near the ground gives up the runway without a search.  After a search the runway is out of reach, as the
        ///     landing says.
        /// </summary>
        private bool ReachesTheRunwayStraightIn(LandingProcedure landing)
        {
            bool hasSearched = landing.Plans > 0;
            return !hasSearched && StraightGlide.EndsOnTheRunway(Autopilot.State, Runway!, _tables!.Table, landing.Factor, landing.TouchdownSpeed);
        }

        /// <summary>To the player a spiral has more than one round and goes down.  The rest of the circle is a turn.</summary>
        private PlaneLandingStatus StatusOnTheCircle(LandingProcedure landing)
        {
            // slower than this the plane holds its height [m/s]
            const double LEAST_SINK = 1;

            if (landing.RoundsLeft <= 1)
                return PlaneLandingStatus.LAST_TURN;

            bool goesDown = Autopilot.State.Velocity.z > LEAST_SINK;
            return goesDown ? PlaneLandingStatus.SPIRALS : PlaneLandingStatus.TURNS;
        }

        /// <summary>As the present plan or the last prediction has it: a true airspeed [m/s].  0 without one.</summary>
        internal double TouchdownSpeed
        {
            get
            {
                LandingPlan? plan = _landing?.Plan;
                if (plan == null)
                    return 0;

                // only a final with an engine is predicted anew on the way down
                bool isPredictedAnew = plan.HasEngine && _landing!.Phase != LandingPhase.TO_THE_FINAL;
                TouchdownPrediction touchdown = isPredictedAnew ? _landing!.Present : plan.Touchdown;
                return touchdown.HasAnEnd ? touchdown.Speed : 0;
            }
        }

        // ---- what the player does ----

        /// <summary>
        ///     Does nothing, and says nothing, while a landing or a takeoff is near the ground: a new landing would take its flare or its
        ///     brakes away.
        /// </summary>
        /// <param name="site"></param>
        /// <param name="reversed">Towards the runway's first end.</param>
        /// <param name="mayUseEngine">Without it the plane glides, whatever its engines can do.</param>
        /// <param name="user"></param>
        public void Land(RunwaySite site, bool reversed, bool mayUseEngine, object user)
        {
            if (!Autopilot.CanLeaveTheProcedure)
                return;

            Prepare(site, reversed, mayUseEngine);
            Autopilot.Follow(this, user);
            if (IsLanding && mayUseEngine)
                Autopilot.TakeThrottleForProcedure();
        }

        /// <summary>
        ///     Takes over from an entry, at any height where the air is dense enough to steer, and lands without the engines.  The craft
        ///     may be too slow to fly there, and its angle of attack higher than the wings can use: it goes down slowly.  Does nothing,
        ///     and says nothing, while a landing or a takeoff is near the ground.  For the autopilot of the entry, which
        ///     calls it at its hand-over: no window does.
        /// </summary>
        public void LandAfterAnEntry(RunwaySite site, bool reversed, object user)
        {
            if (!Autopilot.CanLeaveTheProcedure)
                return;

            Prepare(site, reversed, false);
            Autopilot.FollowAfterAnEntry(this, user);

            // an entry has more speed than the plane needs: no hold may start the engines
            if (IsLanding)
                ShutTheEngine();
        }

        private void Prepare(RunwaySite site, bool reversed, bool mayUseEngine)
        {
            // a landing that takes over from another one finds the speed hold as that one left it
            if (!IsLanding)
                _playersSpeedHold = Autopilot.Speed;

            Autopilot.ForgetGlideLoads();
            _askedAt         = VesselState.Time;
            _hasBegun        = false;
            _gearIsDownEarly = false;
            MayUseEngine     = mayUseEngine;
            Runway           = site.InDirection(reversed);
            _tables          = new GlideTableKeeper(Autopilot.UseFlaps, FARMod.IsInstalled);
            _landing         = new LandingProcedure(Runway, _tables.Table, mayUseEngine, Deg2Rad(GlideAngle));
            _phaseBefore     = _landing.Phase;
            _groundOnTheWay.Start();
            _obstacles.Start();
        }

        private void ShutTheEngine()
        {
            Autopilot.SetSpeed(PlaneSpeedHold.OFF);
            FlightInputHandler.state.mainThrottle = 0;
        }

        /// <summary>Breaks off and comes back for another try.  Never for a landing that may not use the engines.</summary>
        public void GoAround()
        {
            if (IsLanding)
                _landing!.GoAround();
        }

        /// <summary>
        ///     The autopilot flies on with the wings level.  After a glide the player's speed hold comes back, at the present speed.
        /// </summary>
        public void Stop()
        {
            if (!IsLanding)
                return;

            Autopilot.StopFollowing();
            if (!MayUseEngine)
                Autopilot.SetSpeed(_playersSpeedHold);
        }

        // ---- each physics step ----

        PlaneConfiguration? IPlaneProcedure.Configuration
        {
            get
            {
                PlaneConfiguration? configuration = _hasBegun ? _landing!.Configuration : null;
                if (!_gearIsDownEarly)
                    return configuration;

                PlaneConfiguration withTheGear = configuration ?? default;
                withTheGear.GearDown = true;
                return withTheGear;
            }
        }

        bool IPlaneProcedure.IsNearTheGround => _landing!.IsNearTheGround;

        /// <summary>The plane may have lost parts: its loads are looked at again, and until then the old ones do.</summary>
        void IPlaneProcedure.Restart()
        {
            _mayHaveLostParts = true;
            _tables!.ForgetLoads();
            _landing!.Restart();
        }

        void IPlaneProcedure.Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
        {
            KeepTheTable(state, autopilot);

            if (!_tables!.IsReady)
            {
                WaitForTheTable(state);
                return;
            }

            if (!_hasBegun)
                Begin();

            TakeTheThrottleBack();
            _landing!.Update(state, autopilot, ref targets);
            if (_landing.Configuration?.GearDown == true)
                _gearIsDownEarly = false;
            _obstacles.Update(Runway!, _landing);
            StayAboveTheGround(state, ref targets);
            if (_landing.Phase != LandingPhase.LANDED)
                return;

            Vessel.ActionGroups.SetGroup(KSPActionGroup.Brakes, true);
            Autopilot.EndAfterThisStep("#MechJeb_PlaneAp_Stopped");
        }

        /// <summary>The autopilot's own holds fly, and the engine stays as they have it.</summary>
        private void WaitForTheTable(in PlaneState state)
        {
            _gearIsDownEarly |= state.WheelHeight < ShortOfTheRunway.STRAIGHT_ON_HEIGHT;
            if (state.Time - _askedAt > LONGEST_WAIT_FOR_A_TABLE)
                Autopilot.EndAfterThisStep("#MechJeb_PlaneAp_NoGlideTable");
        }

        private void Begin()
        {
            _hasBegun = true;
            if (!MayUseEngine)
                ShutTheEngine();
        }

        /// <summary>
        ///     On the final the player may have taken the throttle.  A go-around needs all of it, and a rollout none, so the landing takes
        ///     it back where one of them begins.
        /// </summary>
        private void TakeTheThrottleBack()
        {
            LandingPhase phase = _landing!.Phase;
            bool begins = phase != _phaseBefore;
            _phaseBefore = phase;

            bool needsTheThrottle = phase == LandingPhase.GO_AROUND || phase == LandingPhase.ROLLOUT;
            if (begins && needsTheThrottle && MayUseEngine)
                Autopilot.TakeThrottleForProcedure();
        }

        private void KeepTheTable(in PlaneState state, PlaneAutopilot autopilot)
        {
            _tables!.Follow(state.Time, state.Height, autopilot.Flaps.Present);
            if (!_tables.NeedsLoads(state.Time) || !MayTakeAnotherTable())
                return;

            if (Autopilot.FillGlideLoads(_tables.Next))
            {
                _tables.TakeNext(state.Time, state.Height);
                _mayHaveLostParts = false;
            }
        }

        private bool MayTakeAnotherTable()
        {
            // a path that is being looked for is not mixed from two tables
            if (_landing!.IsPlanning)
                return false;
            if (_landing.SpeedsMayChange)
                return true;

            // Another table moves the pull-out: on the final of a glide that is only for a plane that has lost parts.  A landing that may
            // use the engine prepares no table so late.
            bool isOnTheFinalOfAGlide = !MayUseEngine && _landing.Phase == LandingPhase.FINAL;
            return isOnTheFinalOfAGlide && _mayHaveLostParts;
        }

        /// <summary>Only a plane that holds a height can climb over what is in its way: one that glides can't.</summary>
        private void StayAboveTheGround(in PlaneState state, ref GuidanceTargets targets)
        {
            IPathAhead? pathToClimbOn = IsGliding ? null : _landing!.PathToTheFinal;
            _groundOnTheWay.Update(state, pathToClimbOn);
            if (targets.Vertical == VerticalMode.HEIGHT)
                targets.Height = Math.Max(Autopilot.HeightOverObstacles(targets.Height), _groundOnTheWay.LeastHeight);
        }
    }
}
