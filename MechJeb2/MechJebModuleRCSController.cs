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
        }

        // the RCS group as it was when the controller was engaged, given back when it disengages
        private bool rcsGroupWasOn;

        protected override void OnModuleEnabled()
        {
            rcsGroupWasOn = Vessel != null && Vessel.ActionGroups[KSPActionGroup.RCS];
            setPIDParameters();
            pid.Reset();
            lastAct = Vector3d.zero;
            worldVelocityDelta = Vector3d.zero;
            controlType = ControlType.VELOCITY_ERROR;
            base.OnModuleEnabled();
        }

        public bool rcsDeactivate()
        {
            Users.Clear();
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

            // Inside the threshold the group stays on and gets no command: turning it off would take RCS attitude control with it.
            if (!Vessel.ActionGroups[KSPActionGroup.RCS])
            {
                Vessel.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
            }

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
