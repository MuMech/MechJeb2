extern alias JetBrainsAnnotations;
using MechJebLib.FuelFlowSimulation;
using MechJebLibBindings;
using UnityEngine;
using static System.Math;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public class MechJebModuleNodeExecutor : ComputerModule
    {
        // whether to auto-warp to nodes
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool Autowarp = true;

        // set by an autopilot that wants no warp for now, without changing the player's setting
        public bool AutowarpInhibited;

        private System.Func<bool> _autowarpOverride;

        /// <summary>The module whose own Auto-warp applies now (SetAutowarpOverride), null while the general one does.</summary>
        public object AutowarpOverrideUser { get; private set; }

        /// <summary>The Auto-warp that applies now: an engaged autopilot's own, or the general one (Autowarp).</summary>
        public bool EffectiveAutowarp => _autowarpOverride?.Invoke() ?? Autowarp;

        /// <summary>
        ///     An autopilot's own Auto-warp applies to the nodes this executor flies until it calls ClearAutowarpOverride. The
        ///     general setting is not written. The last call wins.
        /// </summary>
        public void SetAutowarpOverride(object user, System.Func<bool> autowarp)
        {
            AutowarpOverrideUser = user;
            _autowarpOverride    = autowarp;
        }

        public void ClearAutowarpOverride(object user)
        {
            if (!ReferenceEquals(AutowarpOverrideUser, user)) return;
            AutowarpOverrideUser = null;
            _autowarpOverride    = null;
        }

        private bool _autowarp => EffectiveAutowarp && !AutowarpInhibited;

        // how many seconds before a burn to end warp (and start ullaging in RO)
        [Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDouble LeadTime = EditableRanges.Min(new EditableDouble(3), 0);

        // how many seconds before a burn to land the initial coarse warp (and the threshold above which we coarse warp)
        [Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDouble InitialWarpLeadTime = EditableRanges.Min(new EditableDouble(600), 0);

        // tolerance (degrees) within which the vessel is considered aligned for starting the burn
        [Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDouble AlignedToleranceDegrees = new EditableDouble(1);

        // tolerance (degrees) within which the vessel is considered aligned enough to warp toward the burn
        [Persistent(pass = (int)Pass.GLOBAL)]
        public readonly EditableDouble WarpAlignedToleranceDegrees = new EditableDouble(10);

        // do burn on RCS engines only: the player's setting, from the Maneuver Planner or kOS; the autopilots that run the executor set
        // it to false
        public bool RCSOnly = false;

        // whether to kill roll rotation
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool KillRollRotation = true;

        // Node Burn Length
        [ValueInfoItem("#MechJeb_NodeBurnLength", InfoItem.Category.Thrust)]
        public string NextNodeBurnTime()
        {
            if (!Vessel.patchedConicsUnlocked())
                return "-";

            double dV;
            if (ReflectionUtils.IsLoadedPrincipia && _dvLeft > 0)
            {
                dV = _dvLeft;
            }
            else
            {
                if (Vessel.patchedConicSolver.maneuverNodes.Count == 0)
                    return "-";
                ManeuverNode node = Vessel.patchedConicSolver.maneuverNodes[0];
                dV = node.GetBurnVector(Orbit).magnitude;
            }

            return GuiUtils.TimeToDHMS(BurnTime(dV, out double _, out double _));
        }

        [ValueInfoItem("#MechJeb_NodeBurnCountdown", InfoItem.Category.Thrust)] //Node Burn Countdown
        public string NextNodeCountdown()
        {
            if (!Vessel.patchedConicsUnlocked() || Vessel.patchedConicSolver.maneuverNodes.Count == 0)
                return "-";
            ManeuverNode node = Vessel.patchedConicSolver.maneuverNodes[0];
            double dV = ReflectionUtils.IsLoadedPrincipia ? _dvLeft : node.GetBurnVector(Orbit).magnitude;

            double ut = node.UT;
            BurnTime(dV, out double halfBurnTIme, out double spool);
            if (ReflectionUtils.IsLoadedPrincipia)
                ut -= spool;
            else
                ut -= halfBurnTIme; // already takes spoolup into account

            return GuiUtils.TimeToDHMS(ut - VesselState.Time);
        }

        // How long a half turn takes with the throttle closed, so without the engines' gimbals. The attitude controller
        // turns at the higher of two seconds of its acceleration and a half turn in 120 s, which are its default limits.
        public double FlipTime()
        {
            Vector3d torque = Vector3d.Max(VesselState.TorqueReactionWheel.Positive, VesselState.TorqueReactionWheel.Negative);
            if (Vessel.ActionGroups[KSPActionGroup.RCS])
                torque += Vector3d.Max(VesselState.RCSTorqueAvailable.Positive, VesselState.RCSTorqueAvailable.Negative);

            double acceleration = Min(torque.x / VesselState.MoI.x, torque.z / VesselState.MoI.z);
            if (acceleration <= 0)
                return 0;

            double rate = Max(2 * acceleration, PI / 120);
            return PI / rate + rate / acceleration;
        }

        // The maneuver nodes ahead and their burns along time: drawn by the new UI only
        [GeneralInfoItem("#MechJeb_NewUI_ManeuverTimeline", InfoItem.Category.Misc)] //Maneuver timeline
        public void ManeuverTimeline() { }

        /// <summary>How long a burn of this Δv takes, and the part of it before the node (half the burn, spool-up included), from the
        /// vessel's stages as they are now. Like BurnTime, it asks the stage stats for an update.</summary>
        public double BurnDuration(double dV, out double halfBurnTime) => BurnTime(dV, out halfBurnTime, out double _);

        // How long before a node a burn of this size needs the executor to be on it
        public double BurnLeadTime(double dV)
        {
            BurnTime(dV, out double halfBurnTime, out double _);
            return halfBurnTime + LeadTime;
        }

        public void ExecuteOneNode(object controller)
        {
            if (!HasNodeToExecute()) return;
            Users.Add(controller);
            Mode = Modes.ONE_NODE;
            Init();
        }

        public void ExecuteAllNodes(object controller)
        {
            if (!HasNodeToExecute()) return;
            Users.Add(controller);
            Mode = Modes.ALL_NODES;
            Init();
        }

        // the landing predictions' aerobrake node is no burn: it goes first, and the executor starts only on a node of the player's
        private bool HasNodeToExecute()
        {
            Core.GetComputerModule<MechJebModuleLandingPredictions>()?.RemoveAerobrakeNode();
            return Vessel.patchedConicSolver != null && Vessel.patchedConicSolver.maneuverNodes.Count > 0;
        }

        private void Init()
        {
            // a node executed anew may warp again, even after the player stopped the last warp
            Core.Warp.ClearStop();
            _direction = Vector3d.zero;
            _node = Vessel.patchedConicSolver.maneuverNodes[0];
            _nodeUT = _node.UT;
            _dvLeft = _node.GetBurnVector(Orbit).magnitude;
            Core.Thrust.Users.Add(this);
            Core.Attitude.Users.Add(this);
            _inControl = true;
            TransitionTo(States.INITIAL_WARP);
        }

        // whether the executor has taken the warp, throttle and attitude for a node (Init): only then does it give them back, so
        // an Abort while idle, or an enable that never reached a node, leaves the player's throttle and attitude alone
        private bool _inControl;

        public void Abort()
        {
            if (_inControl)
            {
                Core.Warp.MinimumWarp();
                Core.Thrust.ThrustOff();
                Core.Attitude.AttitudeDeactivate();
            }

            // before Users.Clear, which disables the module at once: OnModuleDisabled has nothing left to give back
            _inControl = false;
            Users.Clear();
            _direction = Vector3d.zero;
            _dvLeft = 0;
            State = States.IDLE;
        }

        protected override void OnModuleEnabled()
        {
            State = States.IDLE;
            _direction = Vector3d.zero;
            _dvLeft = 0;
        }

        protected override void OnModuleDisabled()
        {
            if (_inControl)
            {
                Core.Attitude.AttitudeDeactivate();
                Core.Thrust.ThrustOff();
            }

            _inControl = false;
            Core.Thrust.Users.Remove(this);
            Core.RCS?.Users.Remove(this);
            State = States.IDLE;
            _dvLeft = 0;
        }

        public enum Modes { ONE_NODE, ALL_NODES }

        public enum States { INITIAL_WARP, ALIGNING, WARPING, LEAD, BURN, IDLE }

        public Modes Mode = Modes.ONE_NODE;
        public States State = States.IDLE;

        private double _dvLeft; // for Principia
        private ManeuverNode _node; // the node being executed (stock: Principia replaces its nodes)
        private double _nodeUT; // its UT, kept current while it is there
        private Vector3d _direction; // de-rotated world vector
        private Vector3d _worldDirection => Planetarium.fetch.rotation * _direction;
        private double _ignitionUT;
        private double _timeToBurn;
        private bool _hasNodes => Vessel.patchedConicSolver.maneuverNodes.Count > 0;
        private double _ullageUntil;

        public override void Drive(FlightCtrlState s)
        {
            // the RCS-only burn and the ullage keep the RCS group on through the RCS controller for the ticks they fire
            _rcsHeld = false;
            DoRCS(s);
            if (_rcsHeld) Core.RCS.Users.Add(this);
            else Core.RCS.Users.Remove(this);
        }

        // DoRCS wants the RCS group this tick
        private bool _rcsHeld;

        private void DoRCS(FlightCtrlState s)
        {
            if (State == States.IDLE)
                return;

            // seconds to continue to apply RCS after ullage has settled to VeryStable
            const double MIN_RCS_TIME = 0.25;

            if (State == States.BURN && RCSOnly)
            {
                _rcsHeld = true;
                s.Z = -1.0F;
                return;
            }

            if (State != States.LEAD || RCSOnly)
                return;

            if (!Core.Thrust.Limits.AutoRCSUllaging || !ReflectionUtils.IsLoadedRealFuels)
                return;

            // always apply MIN_RCS_TIME of ullage right before the ignition time
            // (in particular this avoids single-tick sequencing problems with MJ seeing 100% ullage
            // but RF running later in the same tick and decrementing the ullage while allowing
            // the engine to fire, and just generally assures that ullage is pretty stable before firing).
            if (VesselState.Time >= _ignitionUT - MIN_RCS_TIME)
                _ullageUntil = _ignitionUT;

            if (VesselState.LowestUllage >= 1.0 && VesselState.Time > _ullageUntil)
                return;

            if (VesselState.LowestUllage < 1.0)
                _ullageUntil = VesselState.Time + MIN_RCS_TIME;

            if (!Vessel.hasEnabledRCSModules())
                return;

            _rcsHeld = true;

            if (!Aligned())
                return;

            s.Z = -1.0F;
        }

        public override void OnFixedUpdate()
        {
            if (!Vessel.patchedConicsUnlocked() || (!ReflectionUtils.IsLoadedPrincipia && !_hasNodes) || State == States.IDLE)
            {
                Abort();
                return;
            }

            // Principia removes the node once its burn time comes, and the burn goes on along the stored direction, even if it
            // starts late; a node gone before its time was deleted, and there is nothing to burn
            if (ReflectionUtils.IsLoadedPrincipia && !_hasNodes && State != States.BURN && VesselState.Time < _nodeUT)
            {
                Abort();
                return;
            }

            // The first node is no longer the one being executed: a node was added before it, or it was deleted. Start over on the
            // new first node, with its own wait and alignment, except when executing one node whose node is gone.
            if (!ReflectionUtils.IsLoadedPrincipia && Vessel.patchedConicSolver.maneuverNodes[0] != _node)
            {
                if (Mode != Modes.ALL_NODES && !Vessel.patchedConicSolver.maneuverNodes.Contains(_node))
                {
                    Abort();
                    return;
                }

                Init();
            }

            // keep the dV used for the ignition time current while warping and aligning, not just in LEAD and BURN. Under Principia
            // the node holds the burn's dV until LEAD, where ullage starts to count against it, so a node deleted or changed
            // before then is followed: a later node is burnt with its own dV.
            if (!ReflectionUtils.IsLoadedPrincipia)
                UpdateDvLeft();
            else if (_hasNodes && (State == States.INITIAL_WARP || State == States.ALIGNING || State == States.WARPING))
            {
                _nodeUT = Vessel.patchedConicSolver.maneuverNodes[0].UT;
                _dvLeft = Vessel.patchedConicSolver.maneuverNodes[0].GetBurnVector(Orbit).magnitude;
            }

            _direction = NextDirection();

            // note that in principia after our node disappears this value will change to -1
            _ignitionUT = CalculateIgnitionUT();
            _timeToBurn = _ignitionUT - VesselState.Time;

            UpdateState();
            TickState();
        }

        private void UpdateState()
        {
            States desired = DetermineState(State);
            if (desired != State) TransitionTo(desired);
        }

        private States DetermineState(States desired)
        {
            // if we're in IDLE, always stay in IDLE
            if (desired == States.IDLE)
                return States.IDLE;

            // if we're in BURN, always stay in BURN, if we're not in BURN always ignite when ready
            if (desired == States.BURN || (VesselState.Time >= _ignitionUT && Aligned()))
                return States.BURN;

            // if we're not in BURN/LEAD, and within the leadtime, always be in LEAD
            if (VesselState.Time >= _ignitionUT - LeadTime)
                return States.LEAD;

            // if we're not warping at all, just constantly align to the burn
            if (!_autowarp)
                return States.ALIGNING;

            // if we keep within the warp alignment tolerance just warp all the way to IDLE
            if (MuUtils.PhysicsRunning() ? AlignedAndSettled() : AngleFromDirection() < Deg2Rad(WarpAlignedToleranceDegrees))
                return States.WARPING;

            // we may chatter a bit between WARPING and INITIAL_WARP if the Vessel is tumbling
            if (_timeToBurn > InitialWarpLeadTime)
                return States.INITIAL_WARP;

            // sette back down to ALIGNING if we deviate beyond the warp alignment tolerance
            return States.ALIGNING;
        }

        private void TransitionTo(States next)
        {
            State = next;
            switch (next)
            {
                case States.INITIAL_WARP: OnEnterInitialWarp(); break;
                case States.ALIGNING:     OnEnterAligning(); break;
                case States.WARPING:      OnEnterWarping(); break;
                case States.LEAD:         OnEnterLead(); break;
                case States.BURN:         OnEnterBurn(); break;
                case States.IDLE:         OnEnterIdle(); break;
            }
        }

        private void TickState()
        {
            // default to no attitude control unless we explicitly set it
            Core.Attitude.SetAxisControl(false, false, false);
            switch (State)
            {
                case States.INITIAL_WARP: TickInitialWarp(); break;
                case States.ALIGNING:     TickAligning(); break;
                case States.WARPING:      TickWarping(); break;
                case States.LEAD:         TickLead(); break;
                case States.BURN:         TickBurn(); break;
            }
        }

        private void OnEnterInitialWarp() => Core.Thrust.ThrustOff();

        private void TickInitialWarp() => Core.Warp.AutopilotWarpToUT(_ignitionUT - InitialWarpLeadTime);

        private void OnEnterAligning()
        {
            Core.Thrust.ThrustOff();
            // Auto-warp unticked while warping: stop the warp MechJeb started, once, which leaves the player free to warp by hand.
            // The warp controller would otherwise keep warping to its stored UT
            if (!_autowarp && Core.Warp.warpToUT > 0)
                Core.Warp.MinimumWarp();
        }

        private void TickAligning()
        {
            if (_autowarp && !MuUtils.PhysicsRunning())
            {
                Core.Warp.MinimumWarp();
                return;
            }

            SetAttitude();
        }

        private void OnEnterWarping() => Core.Thrust.ThrustOff();

        private void TickWarping()
        {
            SetAttitude();
            Core.Warp.AutopilotWarpToUT(_ignitionUT - LeadTime);
        }

        private void OnEnterLead() => Core.Thrust.ThrustOff();

        private void TickLead()
        {
            if (!MuUtils.PhysicsRunning())
            {
                Core.Warp.MinimumWarp();
                return;
            }

            SetAttitude();

            UpdateDvLeft(); // we might be doing some RCS/ullage here so account for it.
        }

        private void OnEnterBurn()
        {
            _lowestDvLeft     = double.MaxValue;
            _lowestDvLeftTime = VesselState.Time;
            _burnProgressSeen = false;
            _engineThrustSeen = false;
        }

        private void OnEnterIdle() { }

        private void TickBurn()
        {
            if (!MuUtils.PhysicsRunning())
            {
                Core.Warp.MinimumWarp();
                return;
            }

            SetAttitude();

            UpdateDvLeft();

            if (ShouldTerminate())
                return;

            if (!RCSOnly)
            {
                Vector3d axis = BurnAxis();
                double timeConstant = _dvLeft > 10 || VesselState.MinThrustAccelerationAlong(axis) > 0.25 * VesselState.MaxThrustAccelerationAlong(axis)
                    ? 0.5
                    : 2;
                Core.Thrust.ThrustForDv(_dvLeft, timeConstant, axis);
            }
        }

        // an "RCS only" burn pushes along the control forward (DoRCS), not along the engines' thrust axis
        private void SetAttitude() => Core.Attitude.AttitudeTo(_worldDirection, RCSOnly ? AttitudeReference.INERTIAL : AttitudeReference.INERTIAL_COT, this,
            KillRollRotation);

        private bool ShouldTerminatePrincipia()
        {
            if (_dvLeft > 0) return false;

            if (Mode == Modes.ALL_NODES && Vessel.patchedConicSolver.maneuverNodes.Count > 0)
                Init();
            else
                Abort();

            return true;
        }

        // the lowest delta-v left in this burn, and when it was reached: an RCS burn that stops making progress ends
        private double _lowestDvLeft = double.MaxValue, _lowestDvLeftTime;

        // whether this burn has made progress (and so has thrust): the stall test waits for it
        private bool _burnProgressSeen;

        // whether an engine has given thrust in this burn: it is then an engine burn to its end, also in a gap between two stages
        // where no engine is operational and VesselState counts the RCS on the main throttle
        private bool _engineThrustSeen;

        // the burn is done: remove its node and go on to the next one, or stop
        private bool CompleteBurn()
        {
            Vessel.patchedConicSolver.maneuverNodes[0].RemoveSelf();

            if (Mode == Modes.ALL_NODES && Vessel.patchedConicSolver.maneuverNodes.Count > 0)
                Init();
            else
                Abort();

            return true;
        }

        private bool ShouldTerminateStock()
        {
            // An RCS burn on the main throttle tapers like an engine's, but thrusters don't fire for a very small input, so the last
            // few cm/s may never be burnt off nor overshot. It ends once under 0.1 m/s is left, or once what's left hasn't dropped by
            // 0.01 m/s for a second.
            if (!VesselState.RCSThrust && VesselState.ThrustVectorMaxThrottle.sqrMagnitude > 0)
                _engineThrustSeen = true;
            bool rcsBurn = RCSOnly || (VesselState.RCSThrust && !_engineThrustSeen);
            // progress is 0.01 m/s within a second, well under 1 % of any RCS acceleration a burn would rely on
            if (_dvLeft < _lowestDvLeft - 0.01)
            {
                // the first value of the burn is not progress. The stall clock starts once the burn has made progress, i.e. once it
                // has thrust: VesselState's thrust acceleration counts engines only, not RCS
                if (_lowestDvLeft < double.MaxValue)
                    _burnProgressSeen = true;
                _lowestDvLeft     = _dvLeft;
                _lowestDvLeftTime = VesselState.Time;
            }

            // A finished RCS burn is a completed burn, whatever is left of it: it removes the node here, before and independently of
            // any test of the dV left, which would take a weak RCS's leftover for "knocked off the burn", keep the node, and have the
            // rendezvous autopilot restart the executor on it every tick.
            if (rcsBurn && (_dvLeft < 0.1 || (_burnProgressSeen && VesselState.Time - _lowestDvLeftTime > 1)))
                return CompleteBurn();

            if (AngleFromNode() < 0.5 * PI) return false;

            ManeuverNode node = Vessel.patchedConicSolver.maneuverNodes[0];

            node.RemoveSelf();

            if (Mode == Modes.ALL_NODES && Vessel.patchedConicSolver.maneuverNodes.Count > 0)
                Init();
            else
                Abort();

            return true;
        }

        private bool ShouldTerminate() => ReflectionUtils.IsLoadedPrincipia ? ShouldTerminatePrincipia() : ShouldTerminateStock();

        private bool Aligned() => AngleFromDirection() < Deg2Rad(AlignedToleranceDegrees);

        private bool AlignedAndSettled() =>
            Aligned()
            && Vector3.Scale(Core.vessel.angularVelocity, new Vector3(1f, KillRollRotation ? 1f : 0f, 1f)).magnitude < 0.001;

        // This returns the angle to the node (in radians), note that you probably don't want to use this outside of
        // stock checks for maneuver termination, and probably never in principia (see SafeCurrentPrincipiaNode()).
        private double AngleFromNode()
        {
            Vector3d dir = Vessel.patchedConicSolver.maneuverNodes[0].GetBurnVector(Orbit).normalized;
            return SafeAcos(Vector3d.Dot(BurnAxis(), dir));
        }

        // This returns the angle to saved inertial direction (in radians).
        private double AngleFromDirection()
        {
            Vector3d dir = _worldDirection.normalized;
            return SafeAcos(Vector3d.Dot(BurnAxis(), dir));
        }

        // The axis SetAttitude points at the burn (INERTIAL_COT): the thrust axis, or forward when differential throttle is
        // on (the attitude controller ignores the thrust axis then) or no engine gives one. Measuring the angle from forward
        // instead never reached the alignment tolerance when the thrust is off the forward axis.
        private Vector3d BurnAxis() =>
            RCSOnly || Core.Thrust.DifferentialThrottle || VesselState.ThrustForward.sqrMagnitude < 0.5 ? VesselState.Forward : VesselState.ThrustForward;

        // This handles safely getting the current burning node in Principia without grabbing any subsequent node after
        // principia cleans it up for us.
        private ManeuverNode SafeCurrentPrincipiaNode()
        {
            if (!_hasNodes)
                return null;

            ManeuverNode node = Vessel.patchedConicSolver.maneuverNodes[0];

            // if we're burning the node may disappear in principia, if there's a subsequent node it will
            // appear at a future time, but we don't want to return that (yet anyway).
            if (State == States.BURN && node.UT > VesselState.Time)
                return null;

            return node;
        }

        // This manages both initalization and updating of the saved inertial direction.  Note that this is a
        // 'derotated' world vector so that it is consistent across ticks.
        private Vector3d NextDirection()
        {
            var invRot = QuaternionD.Inverse(Planetarium.fetch.rotation);

            if (_direction == Vector3d.zero)
                return invRot * Vessel.patchedConicSolver.maneuverNodes[0].GetBurnVector(Orbit).normalized; // handle initialization

            if (ReflectionUtils.IsLoadedPrincipia && SafeCurrentPrincipiaNode() == null)
                return _direction;

            double accel = RCSOnly ? RcsForwardThrust() / VesselState.Mass : VesselState.MaxThrustAccelerationAlong(BurnAxis());
            if (!ReflectionUtils.IsLoadedPrincipia && _dvLeft < accel)
                return _direction;

            return invRot * Vessel.patchedConicSolver.maneuverNodes[0].GetBurnVector(Orbit).normalized;
        }

        private double CalculateIgnitionUT()
        {
            BurnTime(_dvLeft, out double halfBurnTime, out double spool);
            if (ReflectionUtils.IsLoadedPrincipia)
            {
                ManeuverNode node = SafeCurrentPrincipiaNode();
                // in principia node.UT is the start of the burn and we need to subtract off the spool time
                // XXX: maybe we should return VesselState.time here instead of -1 to have it make more sense?
                return node != null ? Vessel.patchedConicSolver.maneuverNodes[0].UT - spool : -1;
            }

            // in stock node.UT is the center of the burn and the halfBurnTime calculation has the spool time
            return Vessel.patchedConicSolver.maneuverNodes[0].UT - halfBurnTime;
        }

        private void UpdateDvLeft()
        {
            if (!ReflectionUtils.IsLoadedPrincipia)
                _dvLeft = Vessel.patchedConicSolver.maneuverNodes[0].GetBurnVector(Orbit).magnitude;
            else
                DecrementDvLeft();
        }

        private void DecrementDvLeft()
        {
            if (!MuUtils.PhysicsRunning()) return;

            // decrement remaining dV based on engine and RCS thrust
            // Since this is Principia, we can't rely on the node's delta V itself updating, we have to do it ourselves.
            // We also can't just use vesselState.currentThrustAccel because only engines are counted.
            // NOTE: This *will* include acceleration from decouplers, which is pretty cool.
            Vector3d dV = (Vessel.acceleration_immediate - Vessel.graviticAcceleration) * TimeWarp.fixedDeltaTime;
            _dvLeft -= Vector3d.Dot(dV, _worldDirection);
        }

        // The forward thrust of the RCS thrusters in kN. VesselState counts it whether or not the RCS group is on, and "RCS only" turns the
        // group on only at ignition. RCSThrustAvailable is indexed by the direction of the force on the vessel, so the forward push is Up.
        private double RcsForwardThrust() => VesselState.RCSThrustAvailable.Up;

        private double BurnTime(double dv, out double halfBurnTime, out double spoolupTime)
        {
            // RCS burns: the "RCS only" toggle, or a vessel whose only thrust is its RCS on the main throttle (VesselState.RCSThrust). The
            // stage stats hold no RCS, so their burn time comes from the forward RCS thrust. Constant mass: monopropellant is about 2 %
            // of the mass for 50 m/s
            if (RCSOnly || VesselState.RCSThrust)
            {
                double rcsThrust = RcsForwardThrust();
                if (rcsThrust > 0)
                {
                    double rcsBurnTime = dv / (rcsThrust / VesselState.Mass);
                    halfBurnTime = rcsBurnTime / 2;
                    spoolupTime  = 0;
                    return rcsBurnTime;
                }
            }

            double dvLeft = dv;
            double halfDvLeft = dv / 2;

            double burnTime = 0;
            halfBurnTime = 0;
            spoolupTime = 0;

            // Old code:
            //      burnTime = dv / vesselState.limitedMaxThrustAccel;

            MechJebModuleStageStats stats = Core.GetComputerModule<MechJebModuleStageStats>();
            stats.RequestUpdate();

            // no stage stats (a failed stats run): the current thrust gives an estimate, where the empty list would give 0 s
            if (stats.VacStats.Count == 0)
            {
                double accel = VesselState.LimitedMaxThrustAcceleration;
                burnTime     = accel > 0 ? dv / accel : 0;
                halfBurnTime = burnTime / 2;
                return burnTime;
            }

            double lastStageBurnTime = 0;
            for (int mjPhase = stats.VacStats.Count - 1; mjPhase >= 0 && dvLeft > 0; mjPhase--)
            {
                FuelStats s = stats.VacStats[mjPhase];
                if (s.DeltaV <= 0 || s.Thrust <= 0)
                {
                    // a segment with nothing burning inside a stage (where the vacuum run lines up with the atmosphere's)
                    // is no staging
                    bool staging = mjPhase == stats.VacStats.Count - 1 || stats.VacStats[mjPhase + 1].KSPStage != s.KSPStage;

                    if (staging && Core.Staging.Enabled)
                    {
                        // We staged again before autostagePreDelay is elapsed.
                        // Add the remaining wait time
                        double delay = Core.Staging.Rules.AutostagePreDelay;
                        if (burnTime - lastStageBurnTime < Core.Staging.Rules.AutostagePreDelay && mjPhase != stats.VacStats.Count - 1)
                            delay += Core.Staging.Rules.AutostagePreDelay - (burnTime - lastStageBurnTime);
                        burnTime += delay;
                        // the node is the middle of the burn: delays before it also move the ignition
                        if (halfDvLeft > 0)
                            halfBurnTime += delay;
                        lastStageBurnTime = burnTime;
                    }

                    continue;
                }

                double stageBurnDv = Min(s.DeltaV, dvLeft);
                dvLeft -= stageBurnDv;

                double stageBurnFraction = stageBurnDv / s.DeltaV;

                // Delta-V is proportional to ln(m0 / m1) (where m0 is initial
                // mass and m1 is final mass). We need to know the final mass
                // after this stage burns (m1b):
                //      ln(m0 / m1) * stageBurnFraction = ln(m0 / m1b)
                //      exp(ln(m0 / m1) * stageBurnFraction) = m0 / m1b
                //      m1b = m0 / (exp(ln(m0 / m1) * stageBurnFraction))
                double stageBurnFinalMass = s.StartMass / Exp(Log(s.StartMass / s.EndMass) * stageBurnFraction);
                double stageAvgAccel = s.Thrust / ((s.StartMass + stageBurnFinalMass) / 2d);

                // Right now, for simplicity, we're ignoring throttle limits for
                // all but the current stage. This is wrong, but hopefully it's
                // close enough for now. The current stage is every segment of the
                // simulation's last KSP stage: a segment ends inside a stage when
                // the number of running engines changes.
                // TODO: Be smarter about throttle limits on future stages.
                if (s.KSPStage == stats.VacStats[stats.VacStats.Count - 1].KSPStage)
                {
                    stageAvgAccel *= Core.Thrust.ThrottleFixedLimit;
                }

                halfBurnTime += Min(halfDvLeft, stageBurnDv) / stageAvgAccel;
                halfDvLeft = Max(0, halfDvLeft - stageBurnDv);

                burnTime += stageBurnDv / stageAvgAccel;

                spoolupTime += s.SpoolUpTime;
                //print("** Execute: For stage " + i + ", found spoolup " + s.SpoolUpTime);
            }

            /* infinity means acceleration is zero for some reason, which is dangerous nonsense, so use zero instead */
            if (double.IsInfinity(halfBurnTime))
            {
                halfBurnTime = 0.0;
            }

            if (double.IsInfinity(burnTime))
            {
                burnTime = 0.0;
            }

            //print("******** Found total spoolup time " + spoolupTime);
            // a burn shorter than half the spool-up time gets twice its burn time as spool-up, so the lead grows smoothly up to the
            // whole spool-up time
            if (spoolupTime > 0 && burnTime > 0)
            {
                if (burnTime < spoolupTime * 0.5d)
                    spoolupTime = 2 * burnTime;

                burnTime += spoolupTime;
                halfBurnTime += spoolupTime;
            }

            return burnTime;
        }

        public MechJebModuleNodeExecutor(MechJebCore core) : base(core) { }
    }
}
