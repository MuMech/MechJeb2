extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    public class MechJebModuleRoverController : ComputerModule
    {
        public readonly List<MechJebWaypoint> Waypoints = new List<MechJebWaypoint>();
        public int WaypointIndex = -1;
        private CelestialBody lastBody;
        public bool LoopWaypoints = false;

        [ToggleInfoItem("#MechJeb_ControlHeading", InfoItem.Category.Rover), Persistent(pass = (int)Pass.LOCAL)]
        // Heading control
        public bool ControlHeading;

        [EditableInfoItem("#MechJeb_Heading", InfoItem.Category.Rover, width = 40), Persistent(pass = (int)Pass.LOCAL)]
        // Heading
        public EditableDouble heading = 0;

        [ToggleInfoItem("#MechJeb_ControlSpeed", InfoItem.Category.Rover), Persistent(pass = (int)Pass.LOCAL)]
        // Speed control
        public bool ControlSpeed;

        [EditableInfoItem("#MechJeb_Speed", InfoItem.Category.Rover, width = 40), Persistent(pass = (int)Pass.LOCAL)]
        // Speed
        public readonly EditableDouble speed = EditableRanges.Min(new EditableDouble(10), 0);

        [ToggleInfoItem("#MechJeb_BrakeOnEject", InfoItem.Category.Rover), Persistent(pass = (int)Pass.LOCAL)]
        // Brake on Pilot Eject
        public readonly bool BrakeOnEject;

        [ToggleInfoItem("#MechJeb_BrakeOnEnergyDepletion", InfoItem.Category.Rover), Persistent(pass = (int)Pass.LOCAL)]
        // Brake on Energy Depletion
        public readonly bool BrakeOnEnergyDepletion;

        [ToggleInfoItem("#MechJeb_WarpToDaylight", InfoItem.Category.Rover), Persistent(pass = (int)Pass.LOCAL)]
        // Warp until Day if Depleted
        public readonly bool WarpToDaylight;

        public bool waitingForDaylight;

        [ToggleInfoItem("#MechJeb_StabilityControl", InfoItem.Category.Rover), Persistent(pass = (int)Pass.LOCAL)]
        // Stability Control
        public readonly bool StabilityControl;

        // has no effect: nothing reads it, and no window shows it. Kept so that code setting it still compiles.
        public bool LimitAcceleration;

        // The controller is its own user while one of the switches that use it is on, so they work from the Rover window, a custom
        // window's item, a load or another mod's write to the fields, with the Rover window open or closed. The core calls this every
        // physics tick, with the controller enabled or not.
        internal void UpdateUsers()
        {
            if (ControlHeading || ControlSpeed || StabilityControl || BrakeOnEnergyDepletion || BrakeOnEject)
                Users.Add(this);
            else if (Users.Contains(this))
                Users.Remove(this);
        }

        public PIDController headingPID;
        public PIDController speedPID;

        //		private LineRenderer line;

        [EditableInfoItem("#MechJeb_SafeTurnspeed", InfoItem.Category.Rover), Persistent(pass = (int)Pass.TYPE)]
        // Safe turnspeed
        public readonly EditableDouble turnSpeed = EditableRanges.Min(new EditableDouble(3), 0);

        [EditableInfoItem("#MechJeb_TerrainLookAhead", InfoItem.Category.Rover), Persistent(pass = (int)Pass.GLOBAL)]
        // Terrain Look Ahead
        public readonly EditableDouble terrainLookAhead = 1.0;

        [EditableInfoItem("#MechJeb_BrakeSpeedLimit", InfoItem.Category.Rover), Persistent(pass = (int)Pass.TYPE)]
        // Brake Speed Limit
        public readonly EditableDouble brakeSpeedLimit = 0.7;

        [EditableInfoItem("#MechJeb_HeadingPIDP", InfoItem.Category.Rover), Persistent(pass = (int)Pass.GLOBAL)]
        // Heading PID P
        public readonly EditableDouble hPIDp = EditableRanges.Min(new EditableDouble(0.03), 0); // 0.01

        [EditableInfoItem("#MechJeb_HeadingPIDI", InfoItem.Category.Rover), Persistent(pass = (int)Pass.GLOBAL)]
        // Heading PID I
        public readonly EditableDouble hPIDi = EditableRanges.Min(new EditableDouble(0.002), 0); // 0.001

        [EditableInfoItem("#MechJeb_HeadingPIDD", InfoItem.Category.Rover), Persistent(pass = (int)Pass.GLOBAL)]
        // Heading PID D
        public readonly EditableDouble hPIDd = EditableRanges.Min(new EditableDouble(0.005), 0);

        [EditableInfoItem("#MechJeb_SpeedPIDP", InfoItem.Category.Rover), Persistent(pass = (int)Pass.GLOBAL)]
        // Speed PID P
        public readonly EditableDouble sPIDp = EditableRanges.Min(new EditableDouble(2.0), 0);

        [EditableInfoItem("#MechJeb_SpeedPIDI", InfoItem.Category.Rover), Persistent(pass = (int)Pass.GLOBAL)]
        // Speed PID I
        public readonly EditableDouble sPIDi = EditableRanges.Min(new EditableDouble(0.1), 0);

        [EditableInfoItem("#MechJeb_SpeedPIDD", InfoItem.Category.Rover), Persistent(pass = (int)Pass.GLOBAL)]
        // Speed PID D
        public readonly EditableDouble sPIDd = EditableRanges.Min(new EditableDouble(0.001), 0);

        [ValueInfoItem("#MechJeb_SpeedIntAcc", InfoItem.Category.Rover, format = ValueInfoItem.SI)] // Speed Int Acc
        // the integral's share of the wheel throttle
        public double speedIntAcc;

        [ValueInfoItem("#MechJeb_Traction", InfoItem.Category.Rover, format = "F0", units = "%")] // Traction
        public float traction;

        [EditableInfoItem("#MechJeb_TractionBrakeLimit", InfoItem.Category.Rover), Persistent(pass = (int)Pass.TYPE)]
        // Traction Brake Limit
        public readonly EditableDouble tractionLimit = EditableRanges.Of(new EditableDouble(75), 0, 100);

        public readonly List<(PartModule, BaseField)> wheelbases = new List<(PartModule, BaseField)>();

        public override void OnStart(PartModule.StartState state)
        {
            headingPID = new PIDController(hPIDp, hPIDi, hPIDd);
            speedPID = new PIDController(sPIDp, sPIDi, sPIDd);

            if (HighLogic.LoadedSceneIsFlight && Orbit != null)
            {
                lastBody = Orbit.referenceBody;
            }

            //			MechJebRouteRenderer.NewLineRenderer(ref line);
            //			line.enabled = false;

            GameEvents.onVesselWasModified.Add(OnVesselModified);

            base.OnStart(state);

            // a rover saved while driving stays put when it is loaded: the player starts the drive again. The safety switches keep
            // their saved values
            ControlHeading = ControlSpeed = false;
        }

        public override void OnDestroy()
        {
            GameEvents.onVesselWasModified.Remove(OnVesselModified);

            base.OnDestroy();
        }

        private bool _wheelbasesDirty = true;

        public void OnVesselModified(Vessel v) => _wheelbasesDirty = true;

        // the share of the charge left in the storage that can flow, NaN without any
        private double EnergyLeft()
        {
            Vessel.GetConnectedResourceTotals(PartResourceLibrary.ElectricityHashcode, out double amount, out double maxAmount);
            return amount / maxAmount;
        }

        // breakable panels that are neither broken nor retracted, only when isBreakable is set; the extended panels otherwise
        private bool AnySolarPanel(bool breakableNotStowed)
        {
            List<Part> parts = Vessel.parts;
            for (int i = 0; i < parts.Count; i++)
            {
                PartModuleList modules = parts[i].Modules;
                for (int m = 0; m < modules.Count; m++)
                {
                    if (!(modules[m] is ModuleDeployableSolarPanel panel)) continue;
                    if (breakableNotStowed
                            ? panel.isBreakable && panel.deployState != ModuleDeployablePart.DeployState.BROKEN &&
                            panel.deployState != ModuleDeployablePart.DeployState.RETRACTED
                            : panel.deployState == ModuleDeployablePart.DeployState.EXTENDED)
                        return true;
                }
            }

            return false;
        }

        private void RebuildWheelbases()
        {
            _wheelbasesDirty = false;

            // TODO : need to look into the new ModuleWheelSteering ModuleWheelMotor ModuleWheelBrakes ModuleWheelBase ModuleWheelSuspension and see what they could bring

            try
            {
                wheelbases.Clear();
                wheelbases.AddRange(Vessel.Parts.Where(p => p.HasModule<ModuleWheelBase>()
                    && p.GetModule<ModuleWheelBase>().wheelType != WheelType.LEG
                ).Select(p =>
                {
                    PartModule pm = p.Modules.GetModule("ModuleWheelBase");
                    return (pm, pm.Fields["isGrounded"]);
                }));
                wheelbases.AddRange(Vessel.Parts.Where(p => p.Modules.Contains("KSPWheelBase") &&
                    p.Modules.Contains("KSPWheelRotation")
                ).Select(p =>
                {
                    PartModule pm = p.Modules.GetModule("KSPWheelBase");
                    return (pm, pm.Fields["grounded"]);
                }));
            }
            catch (Exception) { }
        }

        [ValueInfoItem("#MechJeb_Headingerror", InfoItem.Category.Rover, format = "F1", units = "°")] // Heading error
        public double headingErr;

        [ValueInfoItem("#MechJeb_Speederror", InfoItem.Category.Rover, format = ValueInfoItem.SI, units = "m/s")] // Speed error
        public double speedErr;

        public double tgtSpeed;
        public readonly MovingAverage etaSpeed = new MovingAverage(50);
        private double lastETA;
        private float lastThrottle;
        private double curSpeed;

        public double HeadingToPos(Vector3 fromPos, Vector3 toPos)
        {
            Transform origin = MainBody.transform;

            // thanks to Cilph who did most of this since I don't understand anything ~ BR2k
            Vector3 up = fromPos - origin.position; // position relative to origin, "up" vector
            up.Normalize();

            // mark north and target directions on horizontal plane
            var north = Vector3.ProjectOnPlane(origin.up, up);
            var target = Vector3.ProjectOnPlane(toPos - fromPos, up); // no need to normalize

            // apply protractor
            return Vector3.SignedAngle(north, target, up);
        }

        public float TurningSpeed(double speed, double error) =>
            (float)Math.Max(speed / (Math.Abs(error) / 3 > 1 ? Math.Abs(error) / 3 : 1), turnSpeed);

        public void CalculateTraction()
        {
            if (_wheelbasesDirty)
                RebuildWheelbases();

            // no wheels (hovercraft, boat, all wheels lost) means no traction, not 0 / 0
            if (wheelbases.Count == 0)
            {
                traction = 0;
                return;
            }

            traction = 0;

            foreach ((PartModule pm, BaseField grounded) in wheelbases)
            {
                if (grounded.GetValue<bool>(pm))
                {
                    traction += 100;
                }
            }

            traction /= wheelbases.Count;
        }

        protected override void OnModuleDisabled()
        {
            if (Core.Attitude.Users.Contains(this))
                ReleaseAttitude();

            base.OnModuleDisabled();
        }

        // the rover leaves the attitude controller; SmartASS or a script that also steers through it keeps it
        private void ReleaseAttitude()
        {
            Core.Attitude.Users.Remove(this);
            if (Core.Attitude.Users.Count == 0)
                Core.Attitude.AttitudeDeactivate();
        }

        private float  Square(float number)  => number * number;
        private double Square(double number) => number * number;

        public override void
            Drive(FlightCtrlState s) // TODO put the brake in when running out of power to prevent nighttime solar failures on hills, or atleast try to
        {
            // TODO make distance calculation for 'reached' determination consider the rover and waypoint on sealevel to prevent height differences from messing it up -- should be done now?
            if (Orbit.referenceBody != lastBody)
            {
                WaypointIndex = -1;
                Waypoints.Clear();
            }

            MechJebWaypoint wp = WaypointIndex > -1 && WaypointIndex < Waypoints.Count ? Waypoints[WaypointIndex] : null;

            bool brake = Vessel.ActionGroups[KSPActionGroup.Brakes]; // keep brakes locked if they are
            curSpeed = Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Forward);

            CalculateTraction();
            speedIntAcc = speedPID.ITerm;

            if (wp != null && wp.Body == Orbit.referenceBody)
            {
                if (ControlHeading)
                {
                    double newHeading = Math.Round(HeadingToPos(Vessel.CoM, wp.Position), 1);

                    // update GUI text only if the value changed
                    if (newHeading != heading)
                        heading.Val = newHeading;
                }

                if (ControlSpeed)
                {
                    MechJebWaypoint nextWP = WaypointIndex < Waypoints.Count - 1 ? Waypoints[WaypointIndex + 1] : LoopWaypoints ? Waypoints[0] : null;
                    float distance = Vector3.Distance(Vessel.CoM, wp.Position);
                    if (wp.Target != null) { distance += (float)(wp.Target.srfSpeed * curSpeed) / 2; }

                    // var maxSpeed = (wp.MaxSpeed > 0 ? Math.Min((float)speed, wp.MaxSpeed) : speed); // use waypoints maxSpeed if set and smaller than set the speed or just stick with the set speed
                    double
                        maxSpeed = wp.MaxSpeed > 0
                            ? wp.MaxSpeed
                            : speed; // speed used to go towards the waypoint, using the waypoints maxSpeed if set or just stick with the set speed
                    double minSpeed = wp.MinSpeed > 0 ? wp.MinSpeed :
                        nextWP != null ? TurningSpeed(nextWP.MaxSpeed > 0 ? nextWP.MaxSpeed : speed,
                            Clamp180(heading - HeadingToPos(wp.Position, nextWP.Position))) :
                        distance - wp.Radius > 50 ? turnSpeed.Val : 1;
                    minSpeed = wp.Quicksave ? 1 : minSpeed;
                    // ^ speed used to go through the waypoint, using half the set speed or maxSpeed as minSpeed for routing waypoints (all except the last)
                    double newSpeed = Math.Min(maxSpeed, Math.Max((distance - wp.Radius) / curSpeed, minSpeed)); // brake when getting closer
                    newSpeed = newSpeed > turnSpeed ? TurningSpeed(newSpeed, headingErr) : newSpeed; // reduce speed when turning a lot
                    float radius = Math.Max(wp.Radius, 10);
                    if (distance < radius)
                    {
                        if (WaypointIndex + 1 >= Waypoints.Count) // last waypoint
                        {
                            newSpeed = new[] { newSpeed, distance < radius * 0.8 ? 0 : 1 }.Min();
                            // ^ limit speed so it'll only go from 1m/s to full stop when braking to prevent accidents on moons
                            if (LoopWaypoints)
                            {
                                WaypointIndex = 0;
                            }
                            else
                            {
                                newSpeed = 0;
                                brake = true;
                                if (curSpeed < brakeSpeedLimit)
                                {
                                    if (wp.Quicksave)
                                    {
                                        if (FlightGlobals.ClearToSave() == ClearToSaveStatus.CLEAR)
                                        {
                                            WaypointIndex = -1;
                                            ControlHeading = ControlSpeed = false;
                                            QuickSaveLoad.QuickSave();
                                        }
                                    }
                                    else
                                    {
                                        WaypointIndex = -1;
                                        ControlHeading = ControlSpeed = false;
                                    }
                                }
                            }
                        }
                        else
                        {
                            if (wp.Quicksave)
                            {
                                newSpeed = 0;
                                if (curSpeed < brakeSpeedLimit)
                                {
                                    if (FlightGlobals.ClearToSave() == ClearToSaveStatus.CLEAR)
                                    {
                                        WaypointIndex++;
                                        QuickSaveLoad.QuickSave();
                                    }
                                }
                            }
                            else
                            {
                                WaypointIndex++;
                            }
                        }
                    }

                    brake = brake || ((s.wheelThrottle == 0 || !Vessel.isActiveVessel) && curSpeed < brakeSpeedLimit && newSpeed < brakeSpeedLimit);
                    // ^ brake if needed to prevent rolling, hopefully
                    tgtSpeed = newSpeed >= 0 ? newSpeed : 0;
                }
            }

            if (ControlHeading)
            {
                double instantaneousHeading = VesselState.RotationVesselSurface.eulerAngles.y;
                headingErr = Clamp180(instantaneousHeading - heading);
                if (s.wheelSteer == s.wheelSteerTrim || FlightGlobals.ActiveVessel != Vessel)
                {
                    float limit = Math.Abs(curSpeed) > turnSpeed ? Mathf.Clamp((float)((turnSpeed + 6) / Square(curSpeed)), 0.1f, 1f) : 1f;
                    // turnSpeed needs to be higher than curSpeed or it will never steer as much as it could even at 0.2m/s above it
                    double act = headingPID.Compute(headingErr);
                    if (traction >= tractionLimit)
                    {
                        s.wheelSteer = Mathf.Clamp((float)act, -limit, limit);
                        // prevents it from flying above a waypoint and landing with steering at max while still going fast
                    }
                }
            }

            // Brake on Energy Depletion stops the rover to charge, with breakable panels out in an atmosphere or the charge nearly gone:
            // the speed control below drives to 0 then
            double energyLeft = BrakeOnEnergyDepletion ? EnergyLeft() : double.NaN;
            // true if in atmosphere and there are breakable solarpanels that aren't broken nor retracted
            bool openSolars = BrakeOnEnergyDepletion && Vessel.mainBody.atmosphere && AnySolarPanel(true);
            bool stopToCharge = openSolars || energyLeft < 0.03;

            // Brake if there is no controler (Pilot eject from seat)
            if (BrakeOnEject && Vessel.GetReferenceTransformPart() == null)
            {
                s.wheelThrottle = 0;
                brake = true;
            }
            else if (ControlSpeed)
            {
                double target = stopToCharge ? 0 : WaypointIndex == -1 ? speed.Val : tgtSpeed;
                // Heading control slows for a turn as waypoints do: above the turn speed the steering is cut back, and on low gravity the
                // wheels bounce and stop steering, so a rover on the Mun kept its speed and hardly turned (#1824)
                if (WaypointIndex == -1 && ControlHeading && target > turnSpeed)
                    target = TurningSpeed(target, headingErr);
                speedErr = target - Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Forward);
                if (s.wheelThrottle == s.wheelThrottleTrim || FlightGlobals.ActiveVessel != Vessel)
                {
                    float act = (float)speedPID.Compute(speedErr);
                    s.wheelThrottle = Mathf.Clamp(act, -1f, 1f);
                    if (speedErr < -1 && StabilityControl && Mathf.Sign(s.wheelThrottle) + Math.Sign(curSpeed) == 0)
                    {
                        brake = true;
                    }

                    lastThrottle = Mathf.Clamp(s.wheelThrottle, -1, 1);
                }
            }

            if (StabilityControl)
            {
                bool terrainHit = Physics.Raycast(Vessel.CoM + VesselState.SurfaceVelocity * terrainLookAhead + VesselState.Up * 100,
                    -VesselState.Up, out RaycastHit hit, 500, 1 << 15, QueryTriggerInteraction.Ignore);
                // a miss (terrain not loaded ahead, a cliff edge, open water) leaves hit.normal at zero: use the local vertical instead
                Vector3 norm = terrainHit ? hit.normal : (Vector3)VesselState.Up;

                if (!Core.Attitude.Users.Contains(this))
                {
                    Core.Attitude.Users.Add(this);
                }

                float fSpeed = (float)curSpeed;
                Vector3 fwd = traction > 0
                    ? // V when the speed is low go for the vessels forward, else with a bit of velocity
                    VesselState.Forward * 4 - Vessel.transform.right * s.wheelSteer * Mathf.Sign(fSpeed)
                    : // and then add the steering
                    VesselState.SurfaceVelocity; // in the air so follow velocity
                if (fwd.sqrMagnitude < 1e-6f)
                    fwd = VesselState.Forward; // not moving: LookRotation would get a zero vector
                Vector3.OrthoNormalize(ref norm, ref fwd);
                var quat = Quaternion.LookRotation(fwd, norm);

                if (VesselState.TorqueAvailable.sqrMagnitude > 0)
                    Core.Attitude.AttitudeTo(quat, AttitudeReference.INERTIAL, this);
            }

            if (BrakeOnEnergyDepletion)
            {
                if (openSolars && energyLeft > 0.99)
                {
                    foreach (ModuleDeployableSolarPanel panel in Vessel.GetModules<ModuleDeployableSolarPanel>())
                    {
                        if (panel.isBreakable && panel.deployState == ModuleDeployablePart.DeployState.EXTENDED)
                            panel.Retract();
                    }
                }

                if (energyLeft < 0.05 && Math.Sign(s.wheelThrottle) + Math.Sign(curSpeed) != 0)
                {
                    s.wheelThrottle = 0;
                } // save remaining energy by not using it for acceleration

                if (curSpeed < brakeSpeedLimit && (energyLeft < 0.05 || openSolars))
                {
                    brake = true;
                }

                if (curSpeed < 0.1 && energyLeft < 0.05 && !waitingForDaylight && AnySolarPanel(false))
                {
                    waitingForDaylight = true;
                    _daylightWarpRan = _daylightWarpStopped = false;
                }
            }

            if (s.wheelThrottle != 0 && (Math.Sign(s.wheelThrottle) + Math.Sign(curSpeed) != 0 || curSpeed < 1))
            {
                brake = false; // the AP or user want to drive into the direction of momentum so release the brake
            }

            if (Vessel.isActiveVessel)
            {
                if (GameSettings.BRAKES.GetKeyUp())
                {
                    brake = false; // release the brakes if the user lets go of them
                }

                if (GameSettings.BRAKES.GetKey())
                {
                    brake = true; // brake if the user brakes and we aren't about to flip
                }
            }

            // set the value, not a new object: the Traction Brake Limit field edits this one
            double brakeLimit = Math.Max(0, Math.Min(100, tractionLimit.Val));
            if (brakeLimit != tractionLimit.Val) tractionLimit.Val = brakeLimit;
            Vessel.ActionGroups.SetGroup(KSPActionGroup.Brakes,
                brake && (StabilityControl && (ControlHeading || ControlSpeed) ? traction >= tractionLimit : true));
            // only let go of the brake when losing traction if the AP is driving, otherwise assume the player knows when to let go of it
            // also to not constantly turn off the parking brake from going over a small bump
            if (brake && curSpeed < 0.1) { s.wheelThrottle = 0; }
        }

        // the physics tick whose waypoint positions are current
        private double _waypointsUpdatedAt = double.NaN;

        /// <summary>
        ///     Brings the waypoints' world positions up to this physics tick, once per tick whoever asks: the controller while it
        ///     drives, and whatever shows them (the Waypoints window) while the controller is off.
        /// </summary>
        public void UpdateWaypoints()
        {
            if (_waypointsUpdatedAt == Time.fixedTime) return;
            _waypointsUpdatedAt = Time.fixedTime;
            for (int i = 0; i < Waypoints.Count; i++)
                Waypoints[i].Update();
        }

        // ---- edits of the waypoint list: WaypointIndex keeps naming the same waypoint ----

        /// <summary>Inserts a waypoint before index.</summary>
        public void InsertWaypoint(int index, MechJebWaypoint wp)
        {
            Waypoints.Insert(index, wp);
            if (WaypointIndex >= index) { WaypointIndex++; }
        }

        /// <summary>Moves the waypoint at from to the position to.</summary>
        public void MoveWaypoint(int from, int to)
        {
            MechJebWaypoint t = Waypoints[from];
            Waypoints.RemoveAt(from);
            Waypoints.Insert(to, t);
            int cur = WaypointIndex;
            if (cur == from) { WaypointIndex = to; }
            else if (from < cur && cur <= to) { WaypointIndex--; }
            else if (to <= cur && cur < from) { WaypointIndex++; }
        }

        public void RemoveWaypointAt(int index)
        {
            Waypoints.RemoveAt(index);
            if (WaypointIndex > index) { WaypointIndex--; }

            if (WaypointIndex >= Waypoints.Count) { WaypointIndex = Waypoints.Count - 1; }
        }

        public void ClearWaypoints()
        {
            WaypointIndex = -1;
            Waypoints.Clear();
        }

        public void ReverseWaypoints()
        {
            Waypoints.Reverse();
            if (WaypointIndex > -1) { WaypointIndex = Waypoints.Count - 1 - WaypointIndex; }
        }

        /// <summary>Copies a saved route's waypoints into the list, after the ones there when append, in their place otherwise.</summary>
        public void LoadRoute(MechJebWaypointRoute route, bool append)
        {
            if (!append)
                ClearWaypoints();
            route.ForEach(wp => Waypoints.Add(wp.Clone()));
        }

        /// <summary>Gives the waypoints from index on the radius, the speed limits or the quicksave flag of waypoint index.</summary>
        public void ApplyToRest(int index, Action<MechJebWaypoint, MechJebWaypoint> copy)
        {
            MechJebWaypoint wp = Waypoints[index];
            for (int i = index; i < Waypoints.Count; i++)
                copy(Waypoints[i], wp);
        }

        public override void OnFixedUpdate()
        {
            UpdateWaypoints();

            if (Orbit != null && lastBody != Orbit.referenceBody) { lastBody = Orbit.referenceBody; }

            headingPID.Kp = hPIDp;
            headingPID.Ki = hPIDi;
            headingPID.Kd = hPIDd;
            speedPID.Kp = sPIDp;
            speedPID.Ki = sPIDi;
            speedPID.Kd = sPIDd;

            // the integral of the error is held to 1 deg*s for heading and 5 m for speed
            headingPID.MaxIntegral = Math.Abs(hPIDi) * 1;
            headingPID.MinIntegral = -headingPID.MaxIntegral;
            speedPID.MaxIntegral = Math.Abs(sPIDi) * 5;
            speedPID.MinIntegral = -speedPID.MaxIntegral;

            if (lastETA + 0.2 < Time.realtimeSinceStartup)
            {
                etaSpeed.Value = curSpeed;
                lastETA = Time.realtimeSinceStartup;
            }
        }

        // the daylight warp has raised the rate, and the player has stopped it since
        private bool _daylightWarpRan, _daylightWarpStopped;

        // every end of the wait for daylight takes the warp back to 1x if this vessel is the one warping
        private void EndDaylightWait()
        {
            waitingForDaylight = false;
            _daylightWarpRan = _daylightWarpStopped = false;
            if (Vessel.isActiveVessel)
                Core.Warp.MinimumWarp();
        }

        public override void OnUpdate()
        {
            if (WarpToDaylight && waitingForDaylight && Vessel.isActiveVessel)
            {
                double energyLeft = EnergyLeft();

                // the player stopped the warp while it ran: the rover waits on without raising it again
                if (TimeWarp.CurrentRateIndex > 0)
                    _daylightWarpRan = true;
                else if (_daylightWarpRan)
                    _daylightWarpStopped = true;

                if (!AnySolarPanel(false) || energyLeft > 0.99)
                    EndDaylightWait();
                else if (!_daylightWarpStopped)
                    Core.Warp.WarpRegularAtRate(energyLeft < 0.9 ? 1000 : 50);
            }
            else if (!WarpToDaylight && waitingForDaylight)
            {
                EndDaylightWait();
            }

            if (!StabilityControl && Core.Attitude.Users.Contains(this))
                ReleaseAttitude();
        }

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);

            MechJebWaypointRoutes.Load();

            if (local != null)
            {
                ConfigNode wps = local.GetNode("Waypoints");
                if (wps != null && wps.HasNode("Waypoint"))
                {
                    int.TryParse(wps.GetValue("Index"), out WaypointIndex);
                    Waypoints.Clear();
                    foreach (ConfigNode cn in wps.GetNodes("Waypoint"))
                    {
                        Waypoints.Add(new MechJebWaypoint(cn));
                    }
                }
            }
        }

        public override void OnSave(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnSave(local, type, global);

            if (local == null) return;

            if (local.HasNode("Waypoints")) { local.RemoveNode("Waypoints"); }

            if (Waypoints.Count > 0)
            {
                ConfigNode cn = local.AddNode("Waypoints");
                cn.AddValue("Index", WaypointIndex);
                foreach (MechJebWaypoint wp in Waypoints)
                {
                    cn.AddNode(wp.ToConfigNode());
                }
            }
        }

        public MechJebModuleRoverController(MechJebCore core) : base(core) { }
    }
}
