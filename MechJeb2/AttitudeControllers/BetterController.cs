extern alias JetBrainsAnnotations;
using JetBrainsAnnotations::JetBrains.Annotations;
using MechJebLib.Control;
using MechJebLibBindings;
using UnityEngine;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MuMech.AttitudeControllers
{
    // The KSP side of AttitudeCascade, which is the control law: the settings, the attitude error, and the read-outs of the window and kOS.
    internal class BetterController : BaseAttitudeController
    {
        private const int SETTINGS_VERSION = 17;

        private const double POS_KP_DEFAULT = 2.03;
        private const double POS_TI_DEFAULT = 1.97;
        private const double POS_TD_DEFAULT = 0.0;
        private const double POS_N_DEFAULT = 1.0;
        private const double POS_B_DEFAULT = 1.0;
        private const double POS_C_DEFAULT = 1.0;
        private const double POS_DEADBAND_DEFAULT = 0.0;
        private const bool POS_CLEGG_DEFAULT = false;
        private const double POS_SMOOTH_IN_DEFAULT = 1.0;
        private const double POS_SMOOTH_OUT_DEFAULT = 1.0;

        private const double VEL_KP_DEFAULT = 7.98;
        private const double VEL_TI_DEFAULT = 0;
        private const double VEL_TD_DEFAULT = 0;
        private const double VEL_N_DEFAULT = 1.0;
        private const double VEL_B_DEFAULT = 1.0;
        private const double VEL_C_DEFAULT = 1.0;
        private const double VEL_DEADBAND_DEFAULT = 0.0;
        private const bool VEL_CLEGG_DEFAULT = false;
        private const double VEL_SMOOTH_IN_DEFAULT = 1.0;
        private const double VEL_SMOOTH_OUT_DEFAULT = 1.0;

        private const double MAX_STOPPING_TIME_DEFAULT = 2;
        private const double MIN_FLIP_TIME_DEFAULT = 120;
        private const double ROLL_CONTROL_RANGE_DEFAULT = 5;
        private const double SMOOTH_TORQUE_DEFAULT = 0.10;
        private const double MAX_STOPPING_ANGLE_DEFAULT = 13.5;
        private const double SOFTEN_DEFAULT = 0.6;
        private const double ROLL_FADE_ANGLE_DEFAULT = 45;

        // beyond this swing (rad) its axis is kept
        private const double KEEP_SWING_AXIS = 175 * PI / 180;

        private readonly AttitudeCascade _cascade = new AttitudeCascade();
        private readonly DirectionTracker _directionTracker = new DirectionTracker();

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble MaxStoppingTime = new EditableDouble(MAX_STOPPING_TIME_DEFAULT);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble MinFlipTime = EditableRanges.Min(new EditableDouble(MIN_FLIP_TIME_DEFAULT), 0.1); // divides PI

        // degrees a stop at full torque may take from the fastest turn rate; 0 leaves the rate to the stopping time and the flip time
        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble MaxStoppingAngle = EditableRanges.Of(new EditableDouble(MAX_STOPPING_ANGLE_DEFAULT), 0, 90);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosDeadband = EditableRanges.Min(new EditableDouble(POS_DEADBAND_DEFAULT), 0);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosKp = EditableRanges.Min(new EditableDouble(POS_KP_DEFAULT), 0);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosTi = EditableRanges.Min(new EditableDouble(POS_TI_DEFAULT), 0); // 0: no integral

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosTd = EditableRanges.Min(new EditableDouble(POS_TD_DEFAULT), 0);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosN = EditableRanges.Min(new EditableDouble(POS_N_DEFAULT), 0.01); // the derivative filter needs N > 0

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosB = new EditableDouble(POS_B_DEFAULT);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosC = new EditableDouble(POS_C_DEFAULT);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool PosClegg = POS_CLEGG_DEFAULT;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosSmoothIn = EditableRanges.Of(new EditableDouble(POS_SMOOTH_IN_DEFAULT), 0, 1);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble PosSmoothOut = EditableRanges.Of(new EditableDouble(POS_SMOOTH_OUT_DEFAULT), 0, 1);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble RollControlRange = new EditableDouble(ROLL_CONTROL_RANGE_DEFAULT);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelB = new EditableDouble(VEL_B_DEFAULT);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelC = new EditableDouble(VEL_C_DEFAULT);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelDeadband = EditableRanges.Min(new EditableDouble(VEL_DEADBAND_DEFAULT), 0);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelKp = EditableRanges.Min(new EditableDouble(VEL_KP_DEFAULT), 0);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelN = EditableRanges.Min(new EditableDouble(VEL_N_DEFAULT), 0.01);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelSmoothIn = EditableRanges.Of(new EditableDouble(VEL_SMOOTH_IN_DEFAULT), 0, 1);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelSmoothOut = EditableRanges.Of(new EditableDouble(VEL_SMOOTH_OUT_DEFAULT), 0, 1);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelTd = EditableRanges.Min(new EditableDouble(VEL_TD_DEFAULT), 0);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble VelTi = EditableRanges.Min(new EditableDouble(VEL_TI_DEFAULT), 0); // 0: no integral

        // Soften should run between (0,1] to reduce overshoot on large angle maneuvers
        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble Soften = EditableRanges.Of(new EditableDouble(SOFTEN_DEFAULT), 0, 1);

        internal PIDLoop2[] _velPID => _cascade.VelPID;
        internal PIDLoop2[] _posPID => _cascade.PosPID;

        internal Vector3d _actuation => _cascade.Actuation.ToVector3d();

        /* error in pitch, roll, yaw */
        internal Vector3d _error = Vector3d.zero;
        internal Vector3d _current = Vector3d.zero;
        internal Vector3d _desired = Vector3d.zero;

        /* max angular acceleration */
        internal Vector3d _maxAlpha => _cascade.MaxAlpha.ToVector3d();

        internal Vector3d _targetOmega => _cascade.TargetOmega.ToVector3d();
        internal Vector3d _targetAlpha => _cascade.TargetAlpha.ToVector3d();
        internal Vector3d _targetTorque => _cascade.TargetTorque.ToVector3d();
        internal Vector3d _controlTorque => _cascade.ControlTorque.ToVector3d();

        /* the part of the roll rate flown: 1 inside the roll control range, 0 beyond the fade angle */
        internal double _rollWeight => _cascade.RollWeight;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble SmoothTorque = EditableRanges.Of(new EditableDouble(SMOOTH_TORQUE_DEFAULT), 0, 1);

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool UseControlRange = true;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool UseFlipTime = true;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool UseStoppingTime = true;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool VelClegg = VEL_CLEGG_DEFAULT;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public int Version = -1;

        // The attitude error is a swing-twist decomposition instead of the three Euler angles of the whole rotation: pitch and yaw are the
        // shortest rotation of the forward axis onto its target (the swing), and roll is the turn left about it (the twist). Roll then
        // comes in gradually as the swing closes, from none at the roll fade angle to all of it at the roll control range, instead of
        // being held until the swing is within the range. Saved under the name it had first
        [UsedImplicitly, Persistent(name = "UseNosePointing", pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool UseSwingTwist = true;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble RollFadeAngle = EditableRanges.Of(new EditableDouble(ROLL_FADE_ANGLE_DEFAULT), 0, 180);

        // the axis of the last swing, kept while the target is nearly behind, where the shortest rotation has no single direction
        private Vector3d _swingAxis;
        private bool    _swingAxisKept;

        public BetterController(MechJebModuleAttitudeController controller) : base(controller)
        {
        }

        internal Vessel _vessel => Ac.Vessel;

        internal void Defaults()
        {
            // Position PID defaults
            PosKp.Val = POS_KP_DEFAULT;
            PosTi.Val = POS_TI_DEFAULT;
            PosTd.Val = POS_TD_DEFAULT;
            PosN.Val = POS_N_DEFAULT;
            PosB.Val = POS_B_DEFAULT;
            PosC.Val = POS_C_DEFAULT;
            PosDeadband.Val = POS_DEADBAND_DEFAULT;
            PosSmoothOut.Val = POS_SMOOTH_OUT_DEFAULT;
            PosSmoothIn.Val = POS_SMOOTH_IN_DEFAULT;
            PosClegg = POS_CLEGG_DEFAULT;

            // Velocity PID defaults
            VelKp.Val = VEL_KP_DEFAULT;
            VelTi.Val = VEL_TI_DEFAULT;
            VelTd.Val = VEL_TD_DEFAULT;
            VelN.Val = VEL_N_DEFAULT;
            VelB.Val = VEL_B_DEFAULT;
            VelC.Val = VEL_C_DEFAULT;
            VelDeadband.Val = VEL_DEADBAND_DEFAULT;
            VelSmoothIn.Val = VEL_SMOOTH_IN_DEFAULT;
            VelSmoothOut.Val = VEL_SMOOTH_OUT_DEFAULT;
            VelClegg = VEL_CLEGG_DEFAULT;

            // Miscellaneous defaults
            MaxStoppingTime.Val = MAX_STOPPING_TIME_DEFAULT;
            MinFlipTime.Val = MIN_FLIP_TIME_DEFAULT;
            MaxStoppingAngle.Val = MAX_STOPPING_ANGLE_DEFAULT;
            RollControlRange.Val = ROLL_CONTROL_RANGE_DEFAULT;
            UseControlRange = true;
            UseFlipTime = true;
            UseStoppingTime = true;
            SmoothTorque.Val = SMOOTH_TORQUE_DEFAULT;
            Soften.Val = SOFTEN_DEFAULT;

            UseSwingTwist = true;
            RollFadeAngle.Val = ROLL_FADE_ANGLE_DEFAULT;

            Version = SETTINGS_VERSION;
        }

        // settings saved by an older version (or never saved) are replaced by the defaults; kOS calls this before changing one, so a
        // value set before the first engage is not then reset
        internal void UpgradeSettings()
        {
            if (Version < SETTINGS_VERSION)
                Defaults();
        }

        public override void OnModuleEnabled()
        {
            UpgradeSettings();
            Reset();
        }

        public override void DrivePre(FlightCtrlState s, out Vector3d act, out Vector3d deltaEuler)
        {
            UpdateError();

            AttitudeCascadeInputs inputs = Inputs();

            act = _cascade.Step(Settings(), inputs).ToVector3d();

            // an axis that isn't flown starts again from here, as its loops do
            for (int i = 0; i < 3; i++)
                if (!_cascade.Flown(i, inputs))
                    _directionTracker.Reset(i);

            deltaEuler = Vector3d.Scale(_error, Ac.AxisControl) * Mathf.Rad2Deg;
        }

        private void UpdateError()
        {
            Transform vesselTransform = _vessel.ReferenceTransform;
            QuaternionD currentAttitude = (QuaternionD)vesselTransform.transform.rotation * MathExtensions.Euler(-90, 0, 0);

            _current = _directionTracker.Update(currentAttitude);
            (_desired, _error) = _directionTracker.Desired(Ac.RequestedAttitude);

            if (UseSwingTwist)
            {
                _error = SwingTwistError(QuaternionD.Inverse(currentAttitude) * Ac.RequestedAttitude);
                _desired = _current + _error;
            }
        }

        private AttitudeCascadeInputs Inputs() =>
            new AttitudeCascadeInputs
            {
                DeltaTime = Ac.VesselState.DeltaT,
                Current = _current.ToV3(),
                Desired = _desired.ToV3(),
                Error = _error.ToV3(),
                Omega = _vessel.angularVelocityD.ToV3(),
                OmegaTarget = Ac.OmegaTarget.ToV3(),
                Torque = Ac.Torque.ToV3(),
                MoI = Ac.VesselState.MoI.ToV3(),
                AxisControl = Ac.AxisControl.ToV3(),
                ActuationControl = Ac.ActuationControl.ToV3()
            };

        private AttitudeCascadeSettings Settings() =>
            new AttitudeCascadeSettings
            {
                Position = new AttitudeCascadeGains
                {
                    Kp = PosKp, Ti = PosTi, Td = PosTd, N = PosN, B = PosB, C = PosC, Deadband = PosDeadband,
                    SmoothIn = Clamp01(PosSmoothIn), SmoothOut = Clamp01(PosSmoothOut), Clegg = PosClegg
                },
                Velocity = new AttitudeCascadeGains
                {
                    Kp = VelKp, Ti = VelTi, Td = VelTd, N = VelN, B = VelB, C = VelC, Deadband = VelDeadband,
                    SmoothIn = Clamp01(VelSmoothIn), SmoothOut = Clamp01(VelSmoothOut), Clegg = VelClegg
                },
                Soften = Clamp01(Soften),
                SmoothTorque = SmoothTorque,
                UseStoppingTime = UseStoppingTime,
                MaxStoppingTime = MaxStoppingTime,
                MaxStoppingAngle = Deg2Rad(MaxStoppingAngle),
                UseFlipTime = UseFlipTime,
                MinFlipTime = MinFlipTime,
                UseControlRange = UseControlRange,
                RollControlRange = Deg2Rad(RollControlRange),
                SwingTwist = UseSwingTwist,
                RollFadeAngle = Deg2Rad(RollFadeAngle)
            };

        // The error as pitch, roll, yaw (rad) from the rotation that takes the vessel's attitude onto the requested one, given in the
        // vessel's attitude frame (x pitch, y yaw, z forward): the swing, the shortest rotation that brings the forward axis onto its
        // target, whose axis is across it, and the twist that is then left about it. For a small rotation these are the Euler angles
        // the direction tracker gives, with the same signs.
        private Vector3d SwingTwistError(QuaternionD rotation)
        {
            Vector3d target = rotation * Vector3d.forward;
            double   phi    = SafeAcos(target.z);
            var      axis   = new Vector3d(-target.y, target.x, 0);
            double   length = axis.magnitude;

            if (phi > KEEP_SWING_AXIS && _swingAxisKept)
                axis = _swingAxis;
            else
                axis = length > 1e-9 ? axis / length : Vector3d.right;

            _swingAxis     = axis;
            _swingAxisKept = phi > KEEP_SWING_AXIS;

            // the twist is the part of the rotation about z; it means nothing with the target straight behind
            double roll = Abs(rotation.z) + Abs(rotation.w) > 1e-9 ? ClampPi(2 * Atan2(rotation.z, rotation.w)) : 0;

            return new Vector3d(axis.x * phi, roll, -axis.y * phi);
        }

        public override void Reset()
        {
            _cascade.Reset();
            _directionTracker.Reset();
        }

        public override void Reset(int i)
        {
            _cascade.Reset(i);
            _directionTracker.Reset(i);
        }

        // Minimum Flip Time needs Maximum Stopping Time
        internal void FixFlipTime()
        {
            if (!UseStoppingTime)
                UseFlipTime = false;
        }
    }
}
