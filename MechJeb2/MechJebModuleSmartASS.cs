extern alias JetBrainsAnnotations;
using System;
using System.Linq;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    // The attitude logic: it runs all flight, with its window (MechJebModuleSmartASSWindow) open or closed
    public class MechJebModuleSmartASS : ComputerModule
    {
        public enum Mode
        {
            ORBITAL,
            SURFACE,
            TARGET,
            ADVANCED,
            AUTO
        }

        public enum Target
        {
            OFF,
            KILLROT,
            NODE,
            SURFACE,
            PROGRADE,
            RETROGRADE,
            NORMAL_PLUS,
            NORMAL_MINUS,
            RADIAL_PLUS,
            RADIAL_MINUS,
            RELATIVE_PLUS,
            RELATIVE_MINUS,
            TARGET_PLUS,
            TARGET_MINUS,
            PARALLEL_PLUS,
            PARALLEL_MINUS,
            ADVANCED,
            AUTO,
            SURFACE_PROGRADE,
            SURFACE_RETROGRADE,
            HORIZONTAL_PLUS,
            HORIZONTAL_MINUS,
            VERTICAL_PLUS
        }

        public static Mode[] Target2Mode = { Mode.ORBITAL, Mode.ORBITAL, Mode.ORBITAL, Mode.SURFACE, Mode.ORBITAL, Mode.ORBITAL, Mode.ORBITAL, Mode.ORBITAL, Mode.ORBITAL, Mode.ORBITAL, Mode.TARGET, Mode.TARGET, Mode.TARGET, Mode.TARGET, Mode.TARGET, Mode.TARGET, Mode.ADVANCED, Mode.AUTO, Mode.SURFACE, Mode.SURFACE, Mode.SURFACE, Mode.SURFACE, Mode.SURFACE };

        public static bool[] TargetIsMode = { true, true, true, false, false, false, false, false, false, false, false, false, false, false, false, false, false, true, false, false, false, false, false };

        public static readonly string[] ModeTexts = { Localizer.Format("#MechJeb_SmartASS_button1"), Localizer.Format("#MechJeb_SmartASS_button2"), Localizer.Format("#MechJeb_SmartASS_button3"), Localizer.Format("#MechJeb_SmartASS_button4"), Localizer.Format("#MechJeb_SmartASS_button5") }; //"OBT""SURF""TGT""ADV""AUTO"

        public static string[] ScriptModeTexts = { Localizer.Format("#MechJeb_SmartASS_button6"), Localizer.Format("#MechJeb_SmartASS_button7"), Localizer.Format("#MechJeb_SmartASS_button8"), Localizer.Format("#MechJeb_SmartASS_button9"), Localizer.Format("#MechJeb_SmartASS_button10") }; //"Orbit""Surface""Target""Advanced""Auto"

        public static readonly string[] TargetTexts = { Localizer.Format("#MechJeb_SmartASS_button11"), Localizer.Format("#MechJeb_SmartASS_button12"), Localizer.Format("#MechJeb_SmartASS_button13"), Localizer.Format("#MechJeb_SmartASS_button14"), Localizer.Format("#MechJeb_SmartASS_button15"), Localizer.Format("#MechJeb_SmartASS_button16"), Localizer.Format("#MechJeb_SmartASS_button17"), Localizer.Format("#MechJeb_SmartASS_button18"), Localizer.Format("#MechJeb_SmartASS_button19"), Localizer.Format("#MechJeb_SmartASS_button20"), Localizer.Format("#MechJeb_SmartASS_button21"), Localizer.Format("#MechJeb_SmartASS_button22"), Localizer.Format("#MechJeb_SmartASS_button23"), Localizer.Format("#MechJeb_SmartASS_button24"), Localizer.Format("#MechJeb_SmartASS_button25"), Localizer.Format("#MechJeb_SmartASS_button26"), Localizer.Format("#MechJeb_SmartASS_button27"), Localizer.Format("#MechJeb_SmartASS_button28"), Localizer.Format("#MechJeb_SmartASS_button29"), Localizer.Format("#MechJeb_SmartASS_button30"), Localizer.Format("#MechJeb_SmartASS_button31"), Localizer.Format("#MechJeb_SmartASS_button32"), Localizer.Format("#MechJeb_SmartASS_button33") }; //"OFF""KILL\nROT""NODE""SURF""PRO\nGRAD" "RETR\nGRAD""NML\n+""NML\n-""RAD\n+""RAD\n-""RVEL\n+""RVEL\n-""TGT\n+""TGT\n-""PAR\n+""PAR\n-""ADV""AUTO""SVEL\n+""SVEL\n-""HVEL\n+""HVEL\n-""UP"

        public static string[] ScriptTargetTexts = { Localizer.Format("#MechJeb_SmartASS_button34"), Localizer.Format("#MechJeb_SmartASS_button35"), Localizer.Format("#MechJeb_SmartASS_button36"), Localizer.Format("#MechJeb_SmartASS_button37"), Localizer.Format("#MechJeb_SmartASS_button38"), Localizer.Format("#MechJeb_SmartASS_button39"), Localizer.Format("#MechJeb_SmartASS_button40"), Localizer.Format("#MechJeb_SmartASS_button41"), Localizer.Format("#MechJeb_SmartASS_button42"), Localizer.Format("#MechJeb_SmartASS_button43"), Localizer.Format("#MechJeb_SmartASS_button44"), Localizer.Format("#MechJeb_SmartASS_button45"), Localizer.Format("#MechJeb_SmartASS_button46"), Localizer.Format("#MechJeb_SmartASS_button47"), Localizer.Format("#MechJeb_SmartASS_button48"), Localizer.Format("#MechJeb_SmartASS_button49"), Localizer.Format("#MechJeb_SmartASS_button50"), Localizer.Format("#MechJeb_SmartASS_button51"), Localizer.Format("#MechJeb_SmartASS_button52"), Localizer.Format("#MechJeb_SmartASS_button53"), Localizer.Format("#MechJeb_SmartASS_button54"), Localizer.Format("#MechJeb_SmartASS_button55"), Localizer.Format("#MechJeb_SmartASS_button56") }; //"Off""Kill Rotation""Node""Surface""Prograde""Retrograde""Normal+""Normal-""Radial+""Radial-""Relative Velocity+""Relative Velocity-""Target+""Target-""Parallel+""Parallel-""Advanced""Auto""Surface Velocity+""Surface Velocity-""Horizontal Velocity+""Horizontal Velocity-""Up"

        public static readonly string[] ReferenceTexts = Enum.GetNames(typeof(AttitudeReference));
        public static readonly string[] directionTexts = Enum.GetNames(typeof(Vector6.Direction));

        [Persistent(pass = (int)Pass.LOCAL)]
        public Mode mode = Mode.ORBITAL;

        [Persistent(pass = (int)Pass.LOCAL)]
        public Target target = Target.OFF;

        [Persistent(pass = (int)Pass.LOCAL)]
        public EditableDouble srfHdg = new EditableDouble(90);

        [Persistent(pass = (int)Pass.LOCAL)]
        public EditableDouble srfPit = new EditableDouble(90);

        [Persistent(pass = (int)Pass.LOCAL)]
        public EditableDouble srfRol = new EditableDouble(0);

        [Persistent(pass = (int)Pass.LOCAL)]
        public EditableDouble srfVelYaw = new EditableDouble(0);

        [Persistent(pass = (int)Pass.LOCAL)]
        public EditableDouble srfVelPit = new EditableDouble(0);

        [Persistent(pass = (int)Pass.LOCAL)]
        public EditableDouble srfVelRol = new EditableDouble(0);

        [Persistent(pass = (int)Pass.LOCAL)]
        public readonly EditableDouble rol = new EditableDouble(0);

        [Persistent(pass = (int)Pass.LOCAL)]
        public AttitudeReference advReference = AttitudeReference.SUN;

        [Persistent(pass = (int)Pass.LOCAL)]
        public Vector6.Direction advDirection = Vector6.Direction.DOWN;

        [Persistent(pass = (int)Pass.LOCAL)]
        public bool forceRol;

        [Persistent(pass = (int)Pass.LOCAL)]
        public bool forcePitch = true;

        [Persistent(pass = (int)Pass.LOCAL)]
        public bool forceYaw = true;

        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool autoDisableSmartASS = true;

        [Persistent(pass = (int)Pass.LOCAL)]
        public bool smoothControl;

        [Persistent(pass = (int)Pass.LOCAL)]
        public EditableDouble degreesPerSecond = EditableRanges.Min(new EditableDouble(10), 0); // set its Val, or the range is lost

        // Target attitude/direction (what we want to achieve)
        private Vector3d targetDirection = Vector3d.zero;
        private Quaternion targetAttitude = Quaternion.identity;
        private AttitudeReference targetReference = AttitudeReference.ORBIT;

        internal static readonly double LARGE_INCREMENT = 10.0;

        // Current attitude/direction (for smooth interpolation)
        private Vector3d curDirection = Vector3d.zero;
        private Quaternion curAttitude = Quaternion.identity;

        // the smooth turn has reached the target: nothing left to command
        private bool atTarget = true;

        [GeneralInfoItem("#MechJeb_DisableSmartACSAutomatically", InfoItem.Category.Misc)] //Disable SmartACS automatically
        public void AutoDisableSmartASS() { } //"Disable SmartACS automatically":"Disable SmartASS automatically"

        public MechJebModuleSmartASS(MechJebCore core) : base(core) => Enabled = true;

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);
            if (target != Target.OFF)
                Engage(false);
        }

        /// <summary>
        /// True while another module drives the attitude controller: SmartASS then shows only "AUTO". Set every tick, with the
        /// window open or closed.
        /// </summary>
        internal bool OtherUsersControlAttitude { get; private set; }

        /// <summary>A user of the attitude controller other than SmartASS (the first one), or null when there is none.</summary>
        internal object OtherAttitudeUser() => Core.Attitude.Users.OtherThan(this);

        // SmartASS engaged a target since it was last OFF, so losing the attitude controller means its target is gone
        private bool engaged;

        /// <summary>
        /// True while another module (not SmartASS) uses the attitude controller, as of now rather than the last tick, and without
        /// CheckOtherUsers' auto-disable.
        /// </summary>
        internal bool AttitudeHeldByOthers()
        {
            if (!Core.Attitude.Enabled)
                return false;

            foreach (object u in Core.Attitude.Users)
                if (!Equals(u))
                    return true;

            return false;
        }

        // with autoDisableSmartASS, SmartASS steps aside as soon as another module takes the attitude controller, so it doesn't
        // suddenly turn on when that autopilot finishes
        private bool CheckOtherUsers()
        {
            if (!AttitudeHeldByOthers())
                return false;

            if (autoDisableSmartASS)
            {
                target = Target.OFF;
                if (Core.Attitude.Users.Contains(this))
                    Core.Attitude.Users.Remove(this); // so we don't suddenly turn on when the other autopilot finishes
            }

            return true;
        }

        // the NODE target had a node to steer to on the last tick
        private bool hadNode;

        // True on the tick when the last node is gone while SmartASS alone steers to it. No node is not enough: KSP adds the saved
        // nodes some frames after it creates the solver, and NODE can be picked without a node. There is no solver before the
        // tracking station upgrade or once the vessel is no longer the active one, which deletes no node.
        private bool NodeDeleted()
        {
            PatchedConicSolver solver = Vessel.patchedConicSolver;
            bool onNode = engaged && target == Target.NODE && solver != null;
            bool hadNodeBefore = hadNode;
            hadNode = onNode && solver.maneuverNodes.Count > 0;

            return onNode && hadNodeBefore && !hadNode && !OtherUsersControlAttitude && !AttitudeHeldByOthers();
        }

        /// <summary>The surface heading/pitch/roll or surface velocity rows (with the smooth control row) are shown.</summary>
        internal bool ShowsSurfaceAngles =>
            mode == Mode.SURFACE && (target == Target.SURFACE || target == Target.SURFACE_PROGRADE || target == Target.SURFACE_RETROGRADE);

        // Smooth control exists only for the surface angle targets: the setting is kept for them while another target is selected
        private bool SmoothControlActive => smoothControl && ShowsSurfaceAngles;

        // The Force pitch/yaw/roll toggles apply to the surface angle targets: AttitudeTo sets all three axes, so they are applied
        // again after it, window open or closed.
        private void ApplySurfaceState()
        {
            if (ShowsSurfaceAngles && Core.Attitude.Users.Contains(this))
                Core.Attitude.SetAxisControl(forcePitch, forceYaw, forceRol);
        }

        public void Engage(bool resetPID = true)
        {
            var attitude = new Quaternion();
            Vector3d direction = Vector3d.zero;
            AttitudeReference reference = AttitudeReference.ORBIT;
            switch (target)
            {
                case Target.OFF:
                    Core.Attitude.AttitudeDeactivate();
                    return;
                case Target.KILLROT:
                    Core.Attitude.AttitudeKillRot = true;
                    attitude = Quaternion.LookRotation(Part.vessel.GetTransform().up, -Part.vessel.GetTransform().forward);
                    reference = AttitudeReference.INERTIAL;
                    break;
                case Target.NODE:
                    direction = Vector3d.forward;
                    reference = AttitudeReference.MANEUVER_NODE;
                    break;
                case Target.SURFACE:
                    attitude = Quaternion.AngleAxis((float)srfHdg, Vector3.up)
                        * Quaternion.AngleAxis(-(float)srfPit, Vector3.right)
                        * Quaternion.AngleAxis(-(float)srfRol, Vector3.forward);
                    reference = AttitudeReference.SURFACE_NORTH;
                    break;
                case Target.PROGRADE:
                    direction = Vector3d.forward;
                    reference = AttitudeReference.ORBIT;
                    break;
                case Target.RETROGRADE:
                    direction = Vector3d.back;
                    reference = AttitudeReference.ORBIT;
                    break;
                case Target.NORMAL_PLUS:
                    direction = Vector3d.left;
                    reference = AttitudeReference.ORBIT;
                    break;
                case Target.NORMAL_MINUS:
                    direction = Vector3d.right;
                    reference = AttitudeReference.ORBIT;
                    break;
                case Target.RADIAL_PLUS:
                    direction = Vector3d.up;
                    reference = AttitudeReference.ORBIT;
                    break;
                case Target.RADIAL_MINUS:
                    direction = Vector3d.down;
                    reference = AttitudeReference.ORBIT;
                    break;
                case Target.RELATIVE_PLUS:
                    direction = Vector3d.forward;
                    reference = AttitudeReference.RELATIVE_VELOCITY;
                    break;
                case Target.RELATIVE_MINUS:
                    direction = Vector3d.back;
                    reference = AttitudeReference.RELATIVE_VELOCITY;
                    break;
                case Target.TARGET_PLUS:
                    direction = Vector3d.forward;
                    reference = AttitudeReference.TARGET;
                    break;
                case Target.TARGET_MINUS:
                    direction = Vector3d.back;
                    reference = AttitudeReference.TARGET;
                    break;
                case Target.PARALLEL_PLUS:
                    direction = Vector3d.forward;
                    reference = AttitudeReference.TARGET_ORIENTATION;
                    break;
                case Target.PARALLEL_MINUS:
                    direction = Vector3d.back;
                    reference = AttitudeReference.TARGET_ORIENTATION;
                    break;
                case Target.ADVANCED:
                    direction = Vector6.Directions[(int)advDirection];
                    reference = advReference;
                    break;
                case Target.SURFACE_PROGRADE:
                    attitude = Quaternion.AngleAxis(-(float)srfVelRol, Vector3.forward) *
                        Quaternion.AngleAxis(-(float)srfVelPit, Vector3.right) *
                        Quaternion.AngleAxis((float)srfVelYaw, Vector3.up);
                    reference = AttitudeReference.SURFACE_VELOCITY;
                    break;
                case Target.SURFACE_RETROGRADE:
                    attitude = Quaternion.AngleAxis((float)srfVelRol + 180, Vector3.forward) *
                        Quaternion.AngleAxis(-(float)srfVelPit + 180, Vector3.right) *
                        Quaternion.AngleAxis((float)srfVelYaw, Vector3.up);
                    reference = AttitudeReference.SURFACE_VELOCITY;
                    break;
                case Target.HORIZONTAL_PLUS:
                    direction = Vector3d.forward;
                    reference = AttitudeReference.SURFACE_HORIZONTAL;
                    break;
                case Target.HORIZONTAL_MINUS:
                    direction = Vector3d.back;
                    reference = AttitudeReference.SURFACE_HORIZONTAL;
                    break;
                case Target.VERTICAL_PLUS:
                    direction = Vector3d.up;
                    reference = AttitudeReference.SURFACE_NORTH;
                    break;
                default:
                    return;
            }

            if (forceRol && direction != Vector3d.zero)
            {
                attitude = Quaternion.LookRotation(direction, Vector3d.up) * Quaternion.AngleAxis(-(float)rol, Vector3d.forward);
                direction = Vector3d.zero;
            }

            // Store target values
            targetDirection = direction;
            targetAttitude = attitude;
            targetReference = reference;

            // If smooth control is enabled, initialize current values with actual vessel orientation
            if (SmoothControlActive)
            {
                // Get the reference rotation for the current mode
                QuaternionD refRotation = Core.Attitude.AttitudeGetReferenceRotation(reference);
                var vesselRotation = QuaternionD.LookRotation(Part.vessel.GetTransform().up, -Part.vessel.GetTransform().forward);

                // Get the vessel's current attitude in the reference frame
                QuaternionD vesselAttitudeInRef = QuaternionD.Inverse(refRotation) * vesselRotation;

                if (direction != Vector3d.zero)
                {
                    // For direction-based targets, start from the vessel's pointing in this reference frame
                    curDirection = vesselAttitudeInRef * Vector3d.forward;
                    curAttitude = Quaternion.identity;
                }
                else
                {
                    // For attitude-based targets, use the actual vessel attitude in this reference frame
                    curDirection = Vector3d.zero;
                    curAttitude = vesselAttitudeInRef;
                }

                atTarget = false;

                // Call attitudeTo with current values, smooth transition will take over in OnFixedUpdate
                if (curDirection != Vector3d.zero)
                    Core.Attitude.AttitudeTo(curDirection, targetReference, this);
                else
                    Core.Attitude.AttitudeTo(curAttitude, targetReference, this);
            }
            else
            {
                // Without smooth control, apply attitude immediately
                if (direction != Vector3d.zero)
                    Core.Attitude.AttitudeTo(direction, reference, this);
                else
                    Core.Attitude.AttitudeTo(attitude, reference, this);
            }

            engaged = true;
            ApplySurfaceState();

            if (resetPID) { Core.Attitude.Controller.Reset(); }
        }

        public override void OnFixedUpdate()
        {
            base.OnFixedUpdate();

            // The last node deleted, maybe in the middle of its burn (Principia removes it by itself): hold the attitude instead of
            // letting go of the vessel (#1910). Not in Drive, which doesn't run on rails. The controller is not reset, for the burn.
            if (NodeDeleted())
            {
                target = Target.KILLROT;
                Engage(false);
            }

            // A lost target or node, or the end of another autopilot, clears every attitude user: SmartASS no longer steers, so it
            // shows OFF instead of a target nothing holds. A target picked without engaging (SURF, which waits for EXECUTE) holds
            // nothing yet and stays.
            if (target != Target.OFF && engaged && !Core.Attitude.Users.Contains(this))
                target = Target.OFF;

            bool otherUsersBefore = OtherUsersControlAttitude;
            OtherUsersControlAttitude = CheckOtherUsers();

            // the other autopilot left the attitude controller to SmartASS (auto-disable off): steer to SmartASS's own target again,
            // not to the one that autopilot left
            if (otherUsersBefore && !OtherUsersControlAttitude && target != Target.OFF && Core.Attitude.Users.Contains(this))
                Engage(false);

            if (target == Target.OFF)
                engaged = false;

            if (!OtherUsersControlAttitude)
                ApplySurfaceState();

            // While another autopilot steers, commanding here would pull its target back to SmartASS's every tick
            if (!SmoothControlActive || target == Target.OFF || OtherUsersControlAttitude || !Core.Attitude.Users.Contains(this))
            {
                // Just make sure that if we randomly turn on smooth control, it won't cause weird behavior
                // by jumping to some random attitude because the current values are out of date
                curDirection = targetDirection;
                curAttitude = targetAttitude;
                atTarget = true;
            }
            // Handle smooth transitions if enabled and SmartASS is still controlling
            else if (!atTarget)
            {
                float degreesThisFrame = (float)degreesPerSecond * Time.fixedDeltaTime;

                if (targetDirection != Vector3d.zero && curDirection != Vector3d.zero)
                {
                    // Smooth interpolation of direction vectors
                    float angularDistance = (float)Vector3d.Angle(curDirection, targetDirection);
                    if (degreesThisFrame < angularDistance && angularDistance > 0.01f)
                    {
                        float stepSize = Mathf.Clamp01(degreesThisFrame / angularDistance);
                        curDirection = Vector3d.Slerp(curDirection, targetDirection, stepSize);
                    }
                    else
                    {
                        curDirection = targetDirection;
                        atTarget = true;
                    }

                    Core.Attitude.AttitudeTo(curDirection, targetReference, this);
                }
                else
                {
                    // Smooth interpolation of quaternions
                    float angularDistance = Quaternion.Angle(curAttitude, targetAttitude);
                    if (degreesThisFrame < angularDistance && angularDistance > 0.01f)
                    {
                        float stepSize = Mathf.Clamp01(degreesThisFrame / angularDistance);
                        curAttitude = Quaternion.Slerp(curAttitude, targetAttitude, stepSize);
                    }
                    else
                    {
                        curAttitude = targetAttitude;
                        atTarget = true;
                    }

                    Core.Attitude.AttitudeTo(curAttitude, targetReference, this);
                }

                // AttitudeTo resets the axis control to all axes, so apply the Force toggles again
                Core.Attitude.SetAxisControl(forcePitch, forceYaw, forceRol);
            }
        }    }
}
