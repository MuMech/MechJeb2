#nullable enable

using System;
using KSP.Localization;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using MechJebLibBindings;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public enum PlaneVerticalHold
    {
        /// <summary>Keeps the climb angle it had when the hold was switched off.</summary>
        OFF,
        HEIGHT,
        VERTICAL_SPEED,

        /// <summary>The pitch holds the speed, the throttle stays at a setting.</summary>
        CLIMB_AT_SPEED
    }

    public enum PlaneLateralHold
    {
        /// <summary>Wings level.</summary>
        OFF,
        COURSE,
        BANK
    }

    public enum PlaneSpeedHold
    {
        /// <summary>The throttle is the player's.</summary>
        OFF,
        EQUIVALENT,
        TRUE,
        MACH
    }

    public enum PlaneAutopilotStatus
    {
        OFF,
        FLYING,

        /// <summary>The player moves the stick or the pedals: the autopilot waits.</summary>
        PLAYER_FLIES,
        STALLED,
        TOO_SLOW,
        TOO_UNSTABLE
    }

    /// <summary>
    ///     Flies a plane: holds a height, a climb, a course, a bank, a speed.  The laws are in MechJebLib.Planes; this reads the
    ///     game, decides who has the controls, and writes the commands.
    /// </summary>
    public class MechJebModulePlaneAutopilot : ComputerModule
    {
        /// <summary>How far from its trim the stick must be to take the controls, and for how long [s].</summary>
        private const float  STICK_MOVED      = 0.1f;
        private const double TIME_TO_TAKE     = 0.1;
        private const double TIME_TO_GIVE_BACK = 0.5;

        /// <summary>A change of the throttle lever that the autopilot didn't make.</summary>
        private const float LEVER_MOVED = 0.005f;

        /// <summary>Below this share the wings don't lift along the axis taken as up.</summary>
        private const double LEAST_SHARE_LIFTING_UP = 0.4;

        /// <summary>The ground this near to the runway isn't in the way of a landing [m].</summary>
        private const double AROUND_THE_RUNWAY = 6000;

        private const double SLOWEST_TO_ENGAGE = 10;
        private const float  MESSAGE_TIME      = 5;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public PlaneVerticalHold Vertical = PlaneVerticalHold.HEIGHT;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public PlaneLateralHold Lateral = PlaneLateralHold.COURSE;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public PlaneSpeedHold Speed = PlaneSpeedHold.OFF;

        /// <summary>Above sea level, or above the ground [m].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble TargetHeight = new EditableDouble(3000);

        /// <summary>The height is one above the ground.  See <see cref="SetAboveGround" />.</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public bool AboveGround;

        /// <summary>Highest vertical speed on the way to a height [m/s].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble ClimbRateLimit = EditableRanges.Min(new EditableDouble(30), 1);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble TargetVerticalSpeed = new EditableDouble(0);

        /// <summary>The throttle of a climb at constant speed [%].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble ClimbThrottle = EditableRanges.Of(new EditableDouble(100), 0, 100);

        /// <summary>Direction of flight over the ground [°].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble TargetCourse = EditableRanges.Of(new EditableDouble(90), -360, 360);

        /// <summary>Positive to the right [°].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble TargetBank = EditableRanges.Of(new EditableDouble(0), -80, 80);

        /// <summary>True or equivalent airspeed [m/s].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble TargetSpeed = EditableRanges.Min(new EditableDouble(150), 1);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble TargetMach = EditableRanges.Min(new EditableDouble(0.6), 0.05);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble BankLimit = EditableRanges.Of(new EditableDouble(30), 5, 80);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble LoadLimit = EditableRanges.Of(new EditableDouble(3), 1.1, 12);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public bool LimitSpeed;

        /// <summary>Highest equivalent airspeed [m/s].</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public readonly EditableDouble HighestSpeed = EditableRanges.Min(new EditableDouble(300), 20);

        /// <summary>The autopilot may put the flaps out and in.</summary>
        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE))]
        public bool UseFlaps = true;

        /// <summary>The first touch of the stick ends the autopilot, instead of a pause while it is moved.</summary>
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool TouchDisengages;

        /// <summary>The craft has flaps the autopilot can use.  Known only while it flies.</summary>
        internal bool HasFlaps => Enabled && _aerodynamics.Model.HasFlaps;

        /// <summary>Whoever moved them.</summary>
        internal bool FlapsAreOut => _aerodynamics.Model.Present.Flaps != FlapPosition.IN;

        private readonly PlaneAerodynamics _aerodynamics;
        private readonly PlaneSensors      _sensors;
        private readonly TerrainWatch      _terrain;
        private readonly PlaneWheels       _wheels;
        private readonly PlaneEquipment    _equipment;

        private PlaneAutopilot  _autopilot;
        private PlaneCommands   _commands;
        private Transform?      _controlledFrom;
        private bool            _vesselChanged;
        private bool            _starts;
        private bool            _startsAfterAnEntry;
        private bool            _sasWasOn;
        private double          _heldClimbAngle;
        private double          _timeMoved, _timeReleased;
        private bool            _playerFlies;
        private float           _lastLever = float.NaN;
        private string?         _reasonToEnd;

        /// <summary>The numbers the laws found for the craft.  They are old while the autopilot is off.</summary>
        internal CraftModel Model => _autopilot.Model;

        /// <summary>The laws in use: a new set after the vessel changed.</summary>
        internal PlaneAutopilot Laws => _autopilot;

        internal IPlaneAerodynamics Aerodynamics => _aerodynamics.Model;

        /// <summary>See <see cref="PlaneAerodynamics.FillGlideLoads" />.  Only while the autopilot flies.</summary>
        internal bool FillGlideLoads(GlideTable table) => _aerodynamics.FillGlideLoads(table);

        /// <summary>See <see cref="PlaneAerodynamics.ForgetGlideLoads" />.</summary>
        internal void ForgetGlideLoads() => _aerodynamics.ForgetGlideLoads();

        /// <summary>The state the laws had at the last step.</summary>
        internal PlaneState State { get; private set; }

        /// <summary>The commands of the last step, before anything else changed them.</summary>
        internal PlaneCommands Commands => _commands;

        internal double LowestSpeed => _autopilot.LowestSpeed;

        /// <summary>The route or the landing that sets the targets, or null when the player does.</summary>
        internal IPlaneProcedure? Procedure { get; private set; }

        /// <summary>Until the plane is too near to the ground if it flies straight on [s].  Infinite when that isn't soon.</summary>
        public double TimeToGround => Enabled ? _terrain.TimeToGround : double.PositiveInfinity;

        public PlaneAutopilotStatus Status { get; private set; } = PlaneAutopilotStatus.OFF;

        public MechJebModulePlaneAutopilot(MechJebCore core) : base(core)
        {
            // before the thrust controller, which takes the throttle of this step
            Priority      = 150;
            _aerodynamics = FARMod.IsUsable ? new FARPlaneAerodynamics(core) : (PlaneAerodynamics)new StockPlaneAerodynamics(core);
            _sensors      = new PlaneSensors(core);
            _terrain      = new TerrainWatch(new GameTerrain(core));
            _wheels       = new PlaneWheels(core);
            _equipment    = new PlaneEquipment(core, _aerodynamics);
            _autopilot    = new PlaneAutopilot(_aerodynamics.Model);
        }

        // ---- on and off ----

        /// <summary>Why it can't be engaged now, as a text key, or null when it can.</summary>
        internal string? Obstacle()
        {
            if (Vessel == null || VesselState == null || Vessel.LandedOrSplashed || VesselState.SpeedSurface < SLOWEST_TO_ENGAGE)
                return "#MechJeb_PlaneAp_NotFlying";
            return ObstacleOnTheGround();
        }

        /// <summary>The same for a procedure that starts on the ground.</summary>
        internal string? ObstacleOnTheGround()
        {
            if (Vessel == null || VesselState == null || Vessel.packed)
                return "#MechJeb_PlaneAp_NotFlying";
            if (FARMod.IsInstalled && !FARMod.IsUsable)
                return "#MechJeb_PlaneAp_Far";
            if (Vessel.atmDensity <= 0)
                return "#MechJeb_PlaneAp_NoAir";

            // it is a switch the player saved, and takes the attitude again in each step
            if (Core.Rover != null && Core.Rover.StabilityControl)
                return "#MechJeb_PlaneAp_RoverStability";
            return null;
        }

        /// <summary>Takes the plane from every other autopilot and from the SAS.  With an obstacle it says so and stays off.</summary>
        public void Engage(object user) => EngageUnless(Obstacle(), user);

        private void EngageUnless(string? obstacle, object user)
        {
            if (Enabled)
            {
                Users.Add(user);
                return;
            }

            if (obstacle == null)
            {
                _aerodynamics.Rebuild(PlaneAxes.CommandOf(Vessel.ctrlState));
                if (!_aerodynamics.IsReady)
                    obstacle = "#MechJeb_PlaneAp_FarNotReady";
                else if (_aerodynamics.IsUnknownToFar())
                    obstacle = "#MechJeb_PlaneAp_NoFarData";
                else if (_aerodynamics.ShareLiftingUp() < LEAST_SHARE_LIFTING_UP)
                    obstacle = "#MechJeb_PlaneAp_WrongControlPoint";
                else if (_aerodynamics.AllSurfacesIgnorePitch())
                    obstacle = "#MechJeb_PlaneAp_NoPitchControl";
            }

            if (obstacle != null)
            {
                _aerodynamics.Release();
                Say(obstacle);
                return;
            }

            Core.GetComputerModule<MechJebModuleTranslatron>().StopOtherAutopilots();
            StopTheRover();
            Users.Add(user);
        }

        /// <summary>The rover controller comes back by itself as long as one of its switches is on.</summary>
        private void StopTheRover()
        {
            Core.Rover.ControlHeading = false;
            Core.Rover.ControlSpeed   = false;
        }

        /// <summary>
        ///     Lets a procedure set the targets, and engages.  Does nothing, and says nothing, while a procedure is near the ground: ask
        ///     <see cref="CanLeaveTheProcedure" /> before.
        /// </summary>
        internal void Follow(IPlaneProcedure procedure, object user)
        {
            if (!CanLeaveTheProcedure)
                return;

            EngageUnless(procedure.IsNearTheGround ? ObstacleOnTheGround() : Obstacle(), user);
            if (!Enabled)
                return;

            if (Procedure != procedure)
                EndProcedure();
            Procedure = procedure;
            Procedure.Restart();
        }

        /// <summary>
        ///     The same at the end of an entry: the angle of attack goes slowly from the one the craft has to the one the plane flies
        ///     at.  An autopilot that flies already goes on as it does.  Refused without a word near the ground, as
        ///     there.  <see cref="MechJebModulePlaneLanding.LandAfterAnEntry" /> calls it.
        /// </summary>
        internal void FollowAfterAnEntry(IPlaneProcedure procedure, object user)
        {
            bool takesOver = !Enabled;
            Follow(procedure, user);
            _startsAfterAnEntry = takesOver && Enabled;
        }

        /// <summary>For a procedure that is done: the autopilot goes off after this step, and says why.</summary>
        /// <param name="key">A text key.</param>
        internal void EndAfterThisStep(string key) => _reasonToEnd = key;

        private void EndProcedure()
        {
            Procedure = null;
            _equipment.Release();
        }

        /// <summary>For a procedure that is done in the air: the holds take over as the player set them.</summary>
        internal void GoOnWithTheHolds() => EndProcedure();

        /// <summary>Flies on with the wings level and the other targets as they are.</summary>
        internal void StopFollowing()
        {
            EndProcedure();
            Lateral   = PlaneLateralHold.OFF;
        }

        public void Disengage() => Users.Clear();

        private void DisengageBecause(string key)
        {
            Say(key);
            Users.Clear();
        }

        internal static void Say(string key) =>
            ScreenMessages.PostScreenMessage(Localizer.Format(key), MESSAGE_TIME, ScreenMessageStyle.UPPER_CENTER);

        protected override void OnModuleEnabled()
        {
            _vesselChanged = true;
            _playerFlies   = false;
            _timeMoved     = 0;
            _timeReleased  = 0;
            _reasonToEnd   = null;
            _sasWasOn      = Vessel.ActionGroups[KSPActionGroup.SAS];
            Status         = PlaneAutopilotStatus.FLYING;
            _terrain.Start();
            if (Speed != PlaneSpeedHold.OFF)
                TakeThrottle();
        }

        protected override void OnModuleDisabled()
        {
            Status = PlaneAutopilotStatus.OFF;
            EndProcedure();
            GiveThrottleBack();
            _aerodynamics.GiveFlapsBack();
            _aerodynamics.Release();
            if (_sasWasOn && Vessel != null)
                Vessel.ActionGroups.SetGroup(KSPActionGroup.SAS, true);
        }

        public override void OnVesselWasModified(Vessel v) => _vesselChanged = true;

        // the drive doesn't come any more for a vessel on rails, nor once another one has the focus
        public override void OnFixedUpdate()
        {
            if (Vessel.packed || !Vessel.isActiveVessel)
                Disengage();
        }

        // ---- the holds ----

        /// <summary>A height above the sea, or a higher one where the ground is in the way [m].</summary>
        internal double HeightOverObstacles(double wanted) => _terrain.HeightOverObstacles(wanted);

        /// <summary>The plane flies into the ground soon, if it goes on as now.</summary>
        internal bool GroundIsAhead => InFlight && !double.IsInfinity(TimeToGround);

        internal bool InFlight => Vessel != null && !Vessel.LandedOrSplashed;

        /// <summary>Above the sea or above the ground, as the target is [m].</summary>
        internal double PresentHeight => AboveGround ? VesselState.AltitudeTrue : VesselState.AltitudeASL;

        internal bool HoldsAirspeed => Speed == PlaneSpeedHold.EQUIVALENT || Speed == PlaneSpeedHold.TRUE;

        /// <summary>Changes where heights count from.  In flight the target becomes the present height.</summary>
        public void SetAboveGround(bool aboveGround)
        {
            if (aboveGround == AboveGround)
                return;

            AboveGround = aboveGround;
            if (InFlight)
                TargetHeight.Val = Math.Round(PresentHeight);
        }

        /// <summary>Changes the vertical hold.  In flight the new one starts from the present height or vertical speed.</summary>
        public void SetVertical(PlaneVerticalHold hold)
        {
            if (hold == Vertical)
                return;

            Vertical        = hold;
            _heldClimbAngle = PresentClimbAngle();
            if (hold == PlaneVerticalHold.CLIMB_AT_SPEED && Speed == PlaneSpeedHold.OFF)
                SetSpeed(PlaneSpeedHold.EQUIVALENT);
            if (!InFlight)
                return;

            if (hold == PlaneVerticalHold.HEIGHT)
                TargetHeight.Val = Math.Round(PresentHeight);
            if (hold == PlaneVerticalHold.VERTICAL_SPEED)
                TargetVerticalSpeed.Val = Math.Round(VesselState.SpeedVertical, 1);
        }

        /// <summary>A procedure near the ground can't be left for the holds, which know nothing of a runway.</summary>
        internal bool CanLeaveTheProcedure => Procedure == null || !Procedure.IsNearTheGround;

        /// <summary>
        ///     Changes the lateral hold, and ends a procedure that turned the plane.  In flight the new one starts from the present
        ///     course or bank.  Does nothing while a procedure is near the ground.
        /// </summary>
        public void SetLateral(PlaneLateralHold hold)
        {
            bool changesNothing = hold == Lateral && Procedure == null;
            if (changesNothing || !CanLeaveTheProcedure)
                return;

            EndProcedure();
            Lateral = hold;
            if (!InFlight)
                return;

            if (hold == PlaneLateralHold.COURSE)
                TargetCourse.Val = Math.Round(PresentCourse());
            if (hold == PlaneLateralHold.BANK)
                TargetBank.Val = Math.Round(Clamp(VesselState.Roll, -BankLimit, BankLimit));
        }

        /// <summary>Changes the speed hold.  In flight the new one starts from the present speed.</summary>
        public void SetSpeed(PlaneSpeedHold hold)
        {
            if (hold == Speed)
                return;

            Speed = hold;
            if (hold == PlaneSpeedHold.OFF)
            {
                GiveThrottleBack();
                if (Vertical == PlaneVerticalHold.CLIMB_AT_SPEED)
                    SetVertical(PlaneVerticalHold.OFF);
                return;
            }

            if (InFlight)
            {
                if (hold == PlaneSpeedHold.EQUIVALENT)
                    TargetSpeed.Val = Math.Round(EquivalentAirspeed());
                if (hold == PlaneSpeedHold.TRUE)
                    TargetSpeed.Val = Math.Round(VesselState.SpeedSurface);
                if (hold == PlaneSpeedHold.MACH)
                    TargetMach.Val = Math.Round(Vessel.mach, 2);
            }

            if (Enabled)
                TakeThrottle();
        }

        /// <summary>
        ///     For a procedure that needs the throttle now, whether the player moved the lever before or chose to hold no speed.  The
        ///     player can take it again.
        /// </summary>
        internal void TakeThrottleForProcedure()
        {
            if (Speed == PlaneSpeedHold.OFF)
                SetSpeed(PlaneSpeedHold.EQUIVALENT);
        }

        internal double EquivalentAirspeed() => VesselState.SpeedSurface * Math.Sqrt(Vessel.atmDensity / AirState.REFERENCE_DENSITY);

        internal double PresentCourse()
        {
            double north = Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.North);
            double east = Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.East);
            return Clamp360(Rad2Deg(Math.Atan2(east, north)));
        }

        private double PresentClimbAngle() => SafeAsin(VesselState.SpeedVertical / Math.Max(VesselState.SpeedSurface, 1));

        private GuidanceTargets Targets()
        {
            var targets = new GuidanceTargets
            {
                Vertical       = VerticalModeOf(Vertical),
                ClimbAngle     = _heldClimbAngle,
                Height         = AboveGround ? _terrain.HeightAboveGround(TargetHeight) : _terrain.HeightOverObstacles(TargetHeight),
                ClimbRateLimit = ClimbRateLimit,
                VerticalSpeed  = TargetVerticalSpeed,
                Lateral        = Lateral == PlaneLateralHold.COURSE ? LateralMode.COURSE : LateralMode.BANK,
                Course         = Deg2Rad(TargetCourse),
                Bank           = Lateral == PlaneLateralHold.BANK ? Deg2Rad(TargetBank) : 0,
                SpeedMode      = SpeedModeOf(Speed),
                Speed          = Speed == PlaneSpeedHold.MACH ? TargetMach : TargetSpeed,
                Throttle       = 0.01 * ClimbThrottle
            };
            return targets;
        }

        private static VerticalMode VerticalModeOf(PlaneVerticalHold hold)
        {
            switch (hold)
            {
                case PlaneVerticalHold.HEIGHT:
                    return VerticalMode.HEIGHT;
                case PlaneVerticalHold.VERTICAL_SPEED:
                    return VerticalMode.VERTICAL_SPEED;
                case PlaneVerticalHold.CLIMB_AT_SPEED:
                    return VerticalMode.SPEED;
                default:
                    return VerticalMode.CLIMB_ANGLE;
            }
        }

        private static SpeedMode SpeedModeOf(PlaneSpeedHold hold)
        {
            switch (hold)
            {
                case PlaneSpeedHold.EQUIVALENT:
                    return SpeedMode.EQUIVALENT;
                case PlaneSpeedHold.TRUE:
                    return SpeedMode.TRUE;
                case PlaneSpeedHold.MACH:
                    return SpeedMode.MACH;
                default:
                    return SpeedMode.OFF;
            }
        }

        private PlaneLimits Limits()
        {
            PlaneLimits limits = PlaneLimits.Default;
            limits.Bank       = Deg2Rad(BankLimit);
            limits.LoadFactor = LoadLimit;
            if (LimitSpeed)
                limits.HighestSpeed = HighestSpeed;
            return limits;
        }

        // ---- each physics step ----

        public override void Drive(FlightCtrlState s)
        {
            try
            {
                Fly(s);
            }
            catch (Exception e)
            {
                Debug.LogError("[MechJeb] The plane autopilot failed and disengages:");
                Debug.LogException(e);
                Neutralize(s);
                DisengageBecause("#MechJeb_PlaneAp_Failed");
            }
        }

        private void Fly(FlightCtrlState s)
        {
            if (Core.Attitude.Enabled)
            {
                DisengageBecause("#MechJeb_PlaneAp_OtherAutopilot");
                return;
            }

            bool isNearTheGround = Procedure != null && Procedure.IsNearTheGround;
            if (Vessel.LandedOrSplashed && !isNearTheGround)
            {
                DisengageBecause("#MechJeb_PlaneAp_Landed");
                return;
            }

            if (Vessel.atmDensity <= 0)
            {
                DisengageBecause("#MechJeb_PlaneAp_NoAir");
                return;
            }

            Vessel.ActionGroups.SetGroup(KSPActionGroup.SAS, false);

            WatchTheStick();
            if (_playerFlies && (TouchDisengages || isNearTheGround))
            {
                DisengageBecause("#MechJeb_PlaneAp_Touched");
                return;
            }

            WatchTheLever();

            if (_vesselChanged || _controlledFrom != Vessel.ReferenceTransform)
                LookAtTheVessel();

            V3 commandInUse = _starts || _playerFlies ? PlaneAxes.CommandOf(Vessel.ctrlState) : _commands.Controls;
            _aerodynamics.ReadStep(commandInUse);
            if (!_aerodynamics.IsReady)
            {
                DisengageBecause("#MechJeb_PlaneAp_FarNotReady");
                return;
            }

            // no force to go by: the last commands stay for these few steps
            if (_sensors.ForceIsMeasured)
                RunTheLaws(commandInUse);

            WriteControls(s);
            WriteThrottle();
            if (Procedure?.Configuration is PlaneConfiguration configuration)
                _equipment.Apply(configuration);

            Status = StatusNow();
            if (_reasonToEnd != null)
                DisengageBecause(_reasonToEnd);
        }

        private void LookAtTheVessel()
        {
            _vesselChanged  = false;
            _controlledFrom = Vessel.ReferenceTransform;
            _aerodynamics.Rebuild(PlaneAxes.CommandOf(Vessel.ctrlState));
            _wheels.Rebuild();
            _equipment.Rebuild();
            _autopilot = new PlaneAutopilot(_aerodynamics.Model);
            _starts    = true;
        }

        private void RunTheLaws(V3 commandInUse)
        {
            PlaneState state = _sensors.Read();
            if (Procedure != null)
            {
                _wheels.Read(ref state);
                _autopilot.Undercarriage = _wheels.Shape;
            }

            State = state;
            if (_starts)
            {
                _starts            = false;
                _commands.Controls = commandInUse;
                _heldClimbAngle    = PresentClimbAngle();
                if (_startsAfterAnEntry)
                    _autopilot.StartAfterAnEntry(commandInUse, state);
                else
                    _autopilot.Start(commandInUse);
                _startsAfterAnEntry = false;
                Procedure?.Restart();
            }

            Runway? runway = RunwayInUse();
            if (runway != null)
                _terrain.Update(State, runway.Start, AROUND_THE_RUNWAY);
            else
                _terrain.Update(State);
            _autopilot.Limits        = Limits();
            _autopilot.Flaps.Allowed = UseFlaps;
            GuidanceTargets targets = Targets();
            FlapPosition flapsBefore = _autopilot.Flaps.Position;
            Procedure?.Update(State, _autopilot, ref targets);
            _autopilot.Update(State, targets, ref _commands);
            if (_autopilot.Flaps.Position != flapsBefore)
                _aerodynamics.MoveFlaps(_autopilot.Flaps.AreOut);

            if (!IsFinite(_commands.Controls) || !IsFinite(_commands.Throttle))
                throw new InvalidOperationException("the laws gave " + _commands.Controls + ", throttle " + _commands.Throttle);
        }

        private Runway? RunwayInUse()
        {
            if (Core.PlaneLanding.IsLanding)
                return Core.PlaneLanding.Runway;
            if (Core.PlaneTakeoff.IsTakingOff)
                return Core.PlaneTakeoff.Runway;
            return null;
        }

        private void WriteControls(FlightCtrlState s)
        {
            // a stick that is moved: nothing is written, and the laws start afresh once it is released
            if (_playerFlies)
            {
                _starts = true;
                return;
            }

            s.roll  = (float)_commands.Controls.x;
            s.pitch = (float)_commands.Controls.y;
            s.yaw   = (float)_commands.Controls.z;

            // the game steers to the left with a positive number
            if (Procedure != null && Procedure.IsNearTheGround)
                s.wheelSteer = -(float)_commands.Steering;
        }

        private static void Neutralize(FlightCtrlState s)
        {
            s.roll  = s.rollTrim;
            s.pitch = s.pitchTrim;
            s.yaw   = s.yawTrim;
        }

        private PlaneAutopilotStatus StatusNow()
        {
            if (_playerFlies)
                return PlaneAutopilotStatus.PLAYER_FLIES;
            if (Model.Stalled)
                return PlaneAutopilotStatus.STALLED;
            if (VesselState.SpeedSurface < LowestSpeed)
                return PlaneAutopilotStatus.TOO_SLOW;
            if (Model.TooUnstable)
                return PlaneAutopilotStatus.TOO_UNSTABLE;
            return PlaneAutopilotStatus.FLYING;
        }

        // ---- the player's hands ----

        // From the input itself: the state given to Drive already has the SAS and other mods in it
        private void WatchTheStick()
        {
            FlightCtrlState hands = FlightInputHandler.state;
            bool moved = Mathf.Abs(hands.pitch - hands.pitchTrim) > STICK_MOVED
                || Mathf.Abs(hands.roll - hands.rollTrim) > STICK_MOVED
                || Mathf.Abs(hands.yaw - hands.yawTrim) > STICK_MOVED;

            if (moved)
            {
                _timeReleased =  0;
                _timeMoved    += TimeWarp.fixedDeltaTime;
            }
            else
            {
                _timeMoved    =  0;
                _timeReleased += TimeWarp.fixedDeltaTime;
            }

            if (_timeMoved >= TIME_TO_TAKE)
                _playerFlies = true;
            if (_timeReleased >= TIME_TO_GIVE_BACK)
                _playerFlies = false;
        }

        // ---- the throttle ----

        private void TakeThrottle()
        {
            // the Translatron's own speed hold would write the throttle too
            Core.GetComputerModule<MechJebModuleTranslatron>().SetMode(MechJebModuleThrustController.TMode.OFF);
            _lastLever                 = float.NaN;
            _commands.Throttle         = FlightInputHandler.state.mainThrottle;
            Core.Thrust.TargetThrottle = FlightInputHandler.state.mainThrottle;
            Core.Thrust.Users.Add(this);
        }

        private void GiveThrottleBack()
        {
            _lastLever = float.NaN;
            Core.Thrust.Users.Remove(this);
        }

        /// <summary>A lever that isn't where the autopilot put it was moved by the player, who then has the throttle.</summary>
        private void WatchTheLever()
        {
            if (Speed == PlaneSpeedHold.OFF || float.IsNaN(_lastLever))
                return;

            if (Mathf.Abs(FlightInputHandler.state.mainThrottle - _lastLever) <= LEVER_MOVED)
                return;

            SetSpeed(PlaneSpeedHold.OFF);
            Say("#MechJeb_PlaneAp_LeverMoved");
        }

        private void WriteThrottle()
        {
            if (Speed == PlaneSpeedHold.OFF)
                return;

            float throttle = Mathf.Clamp01((float)_commands.Throttle);
            Core.Thrust.TargetThrottle = throttle;

            // the lever follows, so that the throttle doesn't jump when the autopilot lets go
            FlightInputHandler.state.mainThrottle = throttle;
            _lastLever                            = throttle;
        }
    }
}
