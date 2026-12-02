extern alias JetBrainsAnnotations;
using System;
using UnityEngine;

namespace MuMech
{
    public class MechJebModuleRCSController : ComputerModule
    {
        public Vector3d targetVelocity = Vector3d.zero;

        public readonly PIDControllerV2 pid;
        private Vector3d lastAct = Vector3d.zero;
        private Vector3d worldVelocityDelta = Vector3d.zero;

        private enum ControlType
        {
            TARGET_VELOCITY,
            VELOCITY_ERROR,
            VELOCITY_TARGET_REL,
            POSITION_TARGET_REL
        }

        private ControlType controlType;

        [Persistent(pass = (int)Pass.GLOBAL), ToggleInfoItem("#MechJeb_conserveFuel", InfoItem.Category.Thrust)]
        //Conserve RCS fuel
        public readonly bool conserveFuel;

        [Persistent(pass = (int)Pass.GLOBAL), EditableInfoItem("#MechJeb_conserveThreshold", InfoItem.Category.Thrust, rightLabel = "m/s")] //Conserve RCS fuel threshold
        public readonly EditableDouble conserveThreshold = 0.05;

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL)), EditableInfoItem("#MechJeb_RCSTf", InfoItem.Category.Thrust)]
        //RCS Tf
        public readonly EditableDouble Tf = EditableRanges.Min(new EditableDouble(1), 0.02);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble Kp = EditableRanges.Min(new EditableDouble(0.125), 0);

        [Persistent(pass = (int)(Pass.LOCAL | Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble Ki = EditableRanges.Min(new EditableDouble(0.07), 0);

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool rcsManualPID;

        // RCS throttle when 0kn thrust. Per craft and off by default: KSP's "Fore by Throttle" on the RCS parts is the usual way to
        // thrust forward on RCS, and this is a fallback for a craft built without it. Its own name in the files: KSP reads a value
        // whatever its pass, so the global "rcsThrottle" of older versions would turn it on for every craft
        [Persistent(name = "rcsThrottlePerCraft", pass = (int)(Pass.LOCAL | Pass.TYPE)), ToggleInfoItem("#MechJeb_RCSThrottle", InfoItem.Category.Thrust)]
        public bool rcsThrottle;

        [Persistent(pass = (int)Pass.GLOBAL), ToggleInfoItem("#MechJeb_rcsForRotation", InfoItem.Category.Thrust)]
        //Use RCS for rotation
        public bool rcsForRotation = true;

        [Persistent(pass = (int)Pass.GLOBAL), ToggleInfoItem("#MechJeb_rcsGimbalOnly", InfoItem.Category.Thrust)]
        //Gimbals before RCS
        public bool rcsGimbalOnly = true;

        // the thrusters stop pitching and yawing when their torque is below this fraction of the gimbals'
        [Persistent(pass = (int)Pass.GLOBAL), EditableInfoItem("#MechJeb_rcsGimbalThreshold", InfoItem.Category.Thrust)]
        public readonly EditableDouble rcsGimbalThreshold = 0.1;

        public MechJebModuleRCSController(MechJebCore core)
            : base(core)
        {
            Priority = 600;
            pid = new PIDControllerV2(Kp, Ki, 1, -1);
            VelocityUsers = new UserPool(this);
        }

        // Two pools keep the controller enabled, each user joining the one or ones it needs:
        // - Users keep the RCS group on (HoldGroup): ullage, RCS burns, the spin-up, PSG's coast and trim, the attitude RCS auto.
        // - VelocityUsers also translate with the velocity PID (SetTargetRelative and the like): docking, SmartRcs, the landing's
        //   RCS course correction. The group is on for them too.
        // When the last user of both leaves, the group goes back to how it was when the first one came (rcsGroupWasOn).
        public readonly UserPool VelocityUsers;

        public override bool HasUsers => Users.Count > 0 || VelocityUsers.Count > 0;

        // the RCS group as it was when the controller was engaged, given back when it disengages
        private bool rcsGroupWasOn;

        // the group has been kept on since the controller was engaged: finding it off after that is someone switching it off
        private bool groupKept;

        // the UT of the tick the group was found switched off while held, and switched back on
        private double groupSwitchedOffUT = double.NaN;

        /// <summary>
        ///     The RCS group was switched off this tick while held (by the player or another mod), and switched back on. A module
        ///     that ends on a switch-off reads it with the group: whether it runs before or after Drive in a tick is the script
        ///     order, so it may find the group already back on.
        /// </summary>
        public bool GroupSwitchedOffThisTick => groupSwitchedOffUT == Planetarium.GetUniversalTime();

        protected override void OnModuleEnabled()
        {
            rcsGroupWasOn = Vessel != null && Vessel.ActionGroups[KSPActionGroup.RCS];
            groupKept = false;
            ResetVelocity();
            KeepGroupOn();
            base.OnModuleEnabled();
        }

        // the velocity loop starts from nothing: the last user's error and integrator are not the next one's
        private void ResetVelocity()
        {
            setPIDParameters();
            pid.Reset();
            lastAct = Vector3d.zero;
            worldVelocityDelta = Vector3d.zero;
            controlType = ControlType.VELOCITY_ERROR;
        }

        /// <summary>
        ///     Keep the RCS group on for this holder (hold), or stop keeping it (!hold). A module that wants RCS for some ticks
        ///     calls it every tick with what it wants then; a holder that isn't held is ignored.
        /// </summary>
        public void HoldGroup(object holder, bool hold)
        {
            if (hold)
            {
                Users.Add(holder);
                // now rather than in the next Drive: a holder may come after it in this tick
                if (Enabled)
                    KeepGroupOn();
                // a tech-locked controller can't be enabled, so nothing would give the group back: it is switched on as it
                // always was, and left on
                else if (Vessel != null && !Vessel.ActionGroups[KSPActionGroup.RCS])
                    Vessel.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
            }
            else if (Users.Contains(holder))
                Users.Remove(holder);
        }

        // switched off while held, it is switched back on
        private void KeepGroupOn()
        {
            if (Vessel == null)
                return;

            if (!Vessel.ActionGroups[KSPActionGroup.RCS])
            {
                if (groupKept)
                    groupSwitchedOffUT = Planetarium.GetUniversalTime();
                Vessel.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
            }

            groupKept = true;
        }

        // the translation users only: the holders of the group keep it
        public bool rcsDeactivate()
        {
            VelocityUsers.Clear();
            return true;
        }

        public void setPIDParameters()
        {
            if (rcsManualPID)
            {
                pid.Kp = Kp;
                pid.Ki = Ki;
            }
            else
            {
                if (Tf.Val < 0.02)
                    Tf.Val = 0.02;

                pid.Kp = 0.53 / (3 * Math.Sqrt(2) * Tf * Tf);
                pid.Ki = pid.Kp / (12 * Math.Sqrt(2) * Tf);

                // only write when changed: each write rebuilds the text and allocates
                if (Kp.Val != pid.Kp)
                    Kp.Val = pid.Kp;
                if (Ki.Val != pid.Ki)
                    Ki.Val = pid.Ki;
            }
        }

        [GeneralInfoItem("#MechJeb_RCSPid", InfoItem.Category.Thrust)] //RCS Pid
        public void PIDGUI() { }

        // When evaluating how fast RCS can accelerate and calculate a speed that available thrust should
        // be multiplied by that since the PID controller actual lower the used acceleration
        // Kp goes up as Tf comes down, and at 1 the law plans on all the thrust there is.
        public double rcsAccelFactor() => Math.Min(pid.Kp, 0.5);

        // Whether the last command was at its limit on any axis.
        public bool Saturated => Math.Max(Math.Max(Math.Abs(lastAct.x), Math.Abs(lastAct.y)), Math.Abs(lastAct.z)) >= 1;

        // Speed per metre when closing on a position. It has to stay well under the vessel's first bending frequency: at most a tenth of it
        // in rad/s, so this suits modes down to 0.5 Hz, and a higher Tf is the setting for a floppier vessel.
        public double rcsPositionGain() => 0.3 / Math.Max(Tf, 0.02);

        protected override void OnModuleDisabled()
        {
            if (!rcsGroupWasOn)
                Vessel.ActionGroups.SetGroup(KSPActionGroup.RCS, false);
            base.OnModuleDisabled();
        }

        public void SetTargetWorldVelocity(Vector3d vel)
        {
            targetVelocity = vel;
            controlType = ControlType.TARGET_VELOCITY;
        }

        public void SetWorldVelocityError(Vector3d dv)
        {
            worldVelocityDelta = -dv;
            controlType = ControlType.VELOCITY_ERROR;
        }

        public void SetTargetRelative(Vector3d vel)
        {
            targetVelocity = vel;
            controlType = ControlType.VELOCITY_TARGET_REL;
        }

        public override void Drive(FlightCtrlState s)
        {
            // Inside the conserve threshold too: turning the group off would take RCS attitude control with it.
            KeepGroupOn();

            // Only holding the group: no translation command, so the ullage's or a burn's s.Z stays as written, and the next
            // velocity user starts from nothing.
            if (VelocityUsers.Count == 0)
            {
                ResetVelocity();
                return;
            }

            setPIDParameters();

            switch (controlType)
            {
                case ControlType.TARGET_VELOCITY:
                    // Removed the gravity since it also affect the target and we don't know the target pos here.
                    // Since the difference is negligable for docking it's removed
                    // TODO : add it back once we use the RCS Controler for other use than docking. Account for current acceleration beside gravity ?
                    worldVelocityDelta = VesselState.OrbitalVelocity - targetVelocity;
                    //worldVelocityDelta += TimeWarp.fixedDeltaTime * vesselState.gravityForce; //account for one frame's worth of gravity
                    //worldVelocityDelta -= TimeWarp.fixedDeltaTime * gravityForce = FlightGlobals.getGeeForceAtPosition(  Here be the target position  ); ; //account for one frame's worth of gravity
                    break;

                case ControlType.VELOCITY_ERROR:
                    // worldVelocityDelta already contains the velocity error
                    break;

                case ControlType.VELOCITY_TARGET_REL:
                    if (!Core.Target.NormalTargetExists)
                    {
                        rcsDeactivate();
                        return;
                    }

                    worldVelocityDelta = Core.Target.RelativeVelocity - targetVelocity;
                    break;
            }

            // We work in local vessel coordinate
            Vector3d velocityDelta = Quaternion.Inverse(Vessel.GetTransform().rotation) * worldVelocityDelta;

            if (!conserveFuel || velocityDelta.magnitude > conserveThreshold)
            {
                var rcs = new Vector3d();

                for (int i = 0; i < Vector6.Values.Length; i++)
                {
                    Vector6.Direction dir = Vector6.Values[i];
                    double dirDv = Vector3d.Dot(velocityDelta, Vector6.Directions[(int)dir]);
                    // removing an excess along dir takes a force along the opposite direction
                    double dirAvail = VesselState.RCSThrustAvailable[Vector6.Opposite(dir)];
                    if (dirAvail > 0 && Math.Abs(dirDv) > 0.001)
                    {
                        double dirAction = dirDv / (dirAvail * TimeWarp.fixedDeltaTime / VesselState.Mass);
                        if (dirAction > 0)
                        {
                            rcs += Vector6.Directions[(int)dir] * dirAction;
                        }
                    }
                }

                rcs = pid.Compute(rcs);

                // Disabled the low pass filter for now. Was doing more harm than good
                //rcs = lastAct + (rcs - lastAct) * (1 / ((Tf / TimeWarp.fixedDeltaTime) + 1));
                lastAct = rcs;

                s.X = Mathf.Clamp((float)rcs.x, -1, 1);
                s.Y = Mathf.Clamp((float)rcs.z, -1, 1); //note that z and
                s.Z = Mathf.Clamp((float)rcs.y, -1, 1); //y must be swapped
            }
            else
            {
                lastAct = Vector3d.zero;
            }

            base.Drive(s);
        }
    }
}
