extern alias JetBrainsAnnotations;
using JetBrainsAnnotations::JetBrains.Annotations;
using MechJebLib.Control;
using UnityEngine;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MuMech.AttitudeControllers
{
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

        // beyond this pointing error (rad) the nose keeps the rotation axis it had
        private const double KEEP_SWING_AXIS = 175 * PI / 180;

        // from here up the actuation counts as all the craft has: the velocity loop's clamp gives 1 to within rounding
        private const double FULL_ACTUATION = 0.9999;

        internal readonly PIDLoop2[] _velPID = { new PIDLoop2(), new PIDLoop2(), new PIDLoop2() };
        internal readonly PIDLoop2[] _posPID = { new PIDLoop2(), new PIDLoop2(), new PIDLoop2() };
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

        internal Vector3d _actuation = Vector3d.zero;

        /* error in pitch, roll, yaw */
        internal Vector3d _error = Vector3d.zero;
        internal Vector3d _current = Vector3d.zero;
        internal Vector3d _desired = Vector3d.zero;

        /* max angular acceleration */
        internal Vector3d _maxAlpha = Vector3d.zero;

        /* max angular rotation */
        internal Vector3d _targetOmega = Vector3d.zero;
        internal Vector3d _targetAlpha = Vector3d.zero;
        internal Vector3d _targetTorque = Vector3d.zero;
        internal Vector3d _controlTorque = Vector3d.zero;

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

        // ---- nose first, behind a switch, on by default ----

        // the pitch and yaw errors are the shortest rotation of the nose onto its target and the roll error is the turn left about
        // the nose, instead of the three Euler angles of the whole rotation; roll then comes in gradually as the nose closes, from
        // nothing at the roll fade angle to all of it at the roll control range, instead of being held until the nose is within the range.
        // While it rolls, the roll rate is held to what pitch and yaw can follow, and their position integrals are held while their
        // errors move or the roll is still outside its control range
        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool UseNosePointing = true;

        [UsedImplicitly, Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble RollFadeAngle = EditableRanges.Of(new EditableDouble(ROLL_FADE_ANGLE_DEFAULT), 0, 180);

        // the part of the roll rate flown: 1 inside the roll control range, 0 beyond the fade angle
        internal double _rollWeight = 1;

        // with the nose first, a roll at w turns the pitch and yaw target rates at w times their size: the roll rate is held to what
        // turns them at no more than this part of the acceleration those axes have
        private const double NOSE_ROLL_TURN = 0.5;

        // the nose's rotation axis, kept while its target is nearly behind it, where the shortest rotation has no single direction
        private Vector3d _swingAxis;
        private bool    _swingAxisKept;

        // the error the profile was read at a frame ago; NaN when there was none
        private Vector3d _lastError = new Vector3d(double.NaN, double.NaN, double.NaN);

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

            UseNosePointing = true;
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
            UpdatePredictionPI();

            deltaEuler = Vector3d.Scale(_error, Ac.AxisControl) * Mathf.Rad2Deg;

            for (int i = 0; i < 3; i++)
                if (Abs(_actuation[i]) < EPS || double.IsNaN(_actuation[i]))
                    _actuation[i] = 0;

            act = _actuation;
        }

        private void UpdatePredictionPI()
        {
            Transform vesselTransform = _vessel.ReferenceTransform;
            QuaternionD currentAttitude = (QuaternionD)vesselTransform.transform.rotation * MathExtensions.Euler(-90, 0, 0);

            _current = _directionTracker.Update(currentAttitude);
            (_desired, _error) = _directionTracker.Desired(Ac.RequestedAttitude);

            if (UseNosePointing)
            {
                _error   = NoseError(QuaternionD.Inverse(currentAttitude) * Ac.RequestedAttitude);
                _desired = _current + _error;
            }

            // low-pass filter the control torque
            _controlTorque = _controlTorque == Vector3d.zero ? Ac.Torque : _controlTorque + SmoothTorque * (Ac.Torque - _controlTorque);

            // if torque is really zero, set it zero
            for (int i = 0; i < 3; i++)
                if (Ac.Torque[i] == 0)
                    _controlTorque[i] = 0;

            // needed to stop wiggling at higher phys warp
            double warpFactor = Ac.VesselState.DeltaT / 0.02;

            // the roll control range gates roll on the pointing error of the axes that are controlled: with pitch and yaw left free their
            // error never closes, and roll would never be flown. With both controlled this is the angle between the two directions
            double phiControlled = SafeAcos(Cos(_error[0] * Ac.AxisControl.x) * Cos(_error[2] * Ac.AxisControl.z));

            _rollWeight = 1;
            if (UseNosePointing && UseControlRange)
            {
                // with the nose's own error the two angles are the components of one rotation
                phiControlled = Sqrt(Pow(_error[0] * Ac.AxisControl.x, 2) + Pow(_error[2] * Ac.AxisControl.z, 2));
                double full = Deg2Rad(RollControlRange);
                double none = Deg2Rad(RollFadeAngle);
                _rollWeight = none > full ? Clamp01((none - phiControlled) / (none - full)) : phiControlled > full ? 0 : 1;
            }

            // see https://archive.is/NqoUm and the "Alt Hold Controller", the acceleration PID is not implemented, so we only
            // have the first two PIDs in the cascade.
            for (int i = 0; i < 3; i++)
            {
                _maxAlpha[i] = _controlTorque[i] / Ac.VesselState.MoI[i];

                if (_maxAlpha[i] == 0)
                    _maxAlpha[i] = 1;

                double omega = _vessel.angularVelocityD[i];

                if (Ac.OmegaTarget[i].IsFinite())
                {
                    _targetOmega[i] = Ac.OmegaTarget[i];
                    _lastError[i]   = double.NaN;
                }
                else
                {
                    double soften = Clamp01(Soften);
                    double posKp = PosKp / warpFactor;
                    double effLD = soften * soften * _maxAlpha[i] / (2 * posKp * posKp);
                    double error = _error[i];

                    double maxOmega = double.PositiveInfinity;

                    if (UseStoppingTime)
                    {
                        // the higher of two rates: the one a full-torque stop ends from within the stopping time, and the one it
                        // ends from within the stopping angle, which is the higher on a craft with little torque
                        maxOmega = Max(_maxAlpha[i] * MaxStoppingTime, Sqrt(2 * _maxAlpha[i] * Deg2Rad(Max(MaxStoppingAngle, 0))));
                        if (UseFlipTime) maxOmega = Max(maxOmega, PI / MinFlipTime.Val);
                    }

                    if (Abs(error) <= 2 * effLD)
                    {
                        _posPID[i].Kp = posKp;
                        _posPID[i].Ti = PosTi;
                        _posPID[i].Td = PosTd;
                        _posPID[i].N = PosN.Val;
                        _posPID[i].B = PosB.Val;
                        _posPID[i].C = PosC.Val;
                        _posPID[i].Ts = Ac.VesselState.DeltaT;
                        _posPID[i].SmoothIn = Clamp01(PosSmoothIn);
                        _posPID[i].SmoothOut = Clamp01(PosSmoothOut);
                        _posPID[i].MinOutput = -maxOmega;
                        _posPID[i].MaxOutput = maxOmega;
                        _posPID[i].IntegralDeadband = PosDeadband * (double.IsInfinity(maxOmega) ? _maxAlpha[i] * MaxStoppingTime : maxOmega);
                        _posPID[i].Clegg = PosClegg;

                        // the integral is for an error that stays (a steady torque, a target that moves). With the nose first the
                        // roll moves the pitch and yaw errors, either way; summing them while they move about as fast as the
                        // proportional term asks, or faster, has the craft arrive with a rate: the integral is held then
                        bool hold = UseNosePointing && Abs(_lastError[i] - error) > 0.5 * posKp * Abs(error) * Ac.VesselState.DeltaT;
                        // and while the roll is still to be flown: it can hold their errors still, far from zero
                        if (UseNosePointing && i != 1 && Abs(_error[1]) * Ac.AxisControl.y > Deg2Rad(RollControlRange))
                            hold = true;
                        // and while the craft already turns toward the target with all its torque (the last tick's actuation, whose
                        // sign is opposite to the error's): a larger sum adds no torque, and would keep it at full long after the
                        // target comes back within reach
                        if (_actuation[i] * error < 0 && Abs(_actuation[i]) > FULL_ACTUATION)
                            hold = true;
                        _posPID[i].MinIntegral = hold ? _posPID[i].ITerm : double.MinValue;
                        _posPID[i].MaxIntegral = hold ? _posPID[i].ITerm : double.MaxValue;

                        _targetOmega[i] = _posPID[i].Update(_desired[i], _current[i]);
                    }
                    else
                    {
                        _posPID[i].Reset();
                        // v = - sqrt(2 * F * x / m) is target stopping velocity based on distance
                        _targetOmega[i] = soften * Sqrt(2 * _maxAlpha[i] * (Abs(error) - effLD)) * Sign(error);
                        _targetOmega[i] = Clamp(_targetOmega[i], -maxOmega, maxOmega);
                    }

                    _lastError[i] = error;

                    if (UseNosePointing)
                    {
                        if (i == 1)
                        {
                            _targetOmega[1] *= _rollWeight;

                            // a craft whose roll is much stronger than its pitch and yaw would turn their targets faster than they
                            // follow (pitch's target is this frame's, yaw's the last frame's; an axis left free counts for nothing)
                            double nose = Sqrt(Pow(_targetOmega[0] * Ac.AxisControl.x, 2) + Pow(_targetOmega[2] * Ac.AxisControl.z, 2));
                            double cap = NOSE_ROLL_TURN * Min(_maxAlpha[0], _maxAlpha[2]) / Max(nose, 1e-6);
                            if (Abs(_targetOmega[1]) > cap)
                                _targetOmega[1] = cap * Sign(_targetOmega[1]);

                            if (_rollWeight == 0)
                                _posPID[1].Reset();
                        }
                    }
                    else if (UseControlRange && phiControlled * Mathf.Rad2Deg > RollControlRange)
                    {
                        _targetOmega[1] = 0;
                        _posPID[1].Reset();
                    }
                }

                _velPID[i].Kp = VelKp;
                _velPID[i].Ti = VelTi;
                _velPID[i].Td = VelTd;
                _velPID[i].N = VelN;
                _velPID[i].B = VelB;
                _velPID[i].C = VelC;
                _velPID[i].Ts = Ac.VesselState.DeltaT;
                _velPID[i].SmoothIn = Clamp01(VelSmoothIn);
                _velPID[i].SmoothOut = Clamp01(VelSmoothOut);
                _velPID[i].MinOutput = -_maxAlpha[i];
                _velPID[i].MaxOutput = _maxAlpha[i];
                _velPID[i].IntegralDeadband = VelDeadband * _maxAlpha[i];
                _velPID[i].Clegg = VelClegg;

                _targetAlpha[i] = _velPID[i].Update(_targetOmega[i], omega);

                _targetTorque[i] = Ac.VesselState.MoI[i] * _targetAlpha[i];

                // need the negative from the pid due to KSP's orientation of actuation
                _actuation[i] = -_targetTorque[i] / _controlTorque[i];

                if (Ac.ActuationControl[i] == 0 || _controlTorque[i] == 0 || Ac.AxisControl[i] == 0)
                {
                    _actuation[i] = 0;
                    Reset(i);
                }

                if (Abs(_actuation[i]) < EPS || double.IsNaN(_actuation[i]))
                    _actuation[i] = 0;
            }
        }

        // The error as pitch, roll, yaw (rad) from the rotation that takes the vessel's attitude onto the requested one, given in the
        // vessel's attitude frame (x pitch, y yaw, z the nose). It is split in two: the shortest rotation that brings the nose onto
        // its target, whose axis is across the nose, and what is then left, a turn about the nose. For a small rotation these are
        // the Euler angles the direction tracker gives, with the same signs.
        private Vector3d NoseError(QuaternionD rotation)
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

            // the turn about the nose is the part of the rotation about z; it means nothing with the target straight behind
            double roll = Abs(rotation.z) + Abs(rotation.w) > 1e-9 ? ClampPi(2 * Atan2(rotation.z, rotation.w)) : 0;

            return new Vector3d(axis.x * phi, roll, -axis.y * phi);
        }

        public override void Reset()
        {
            Reset(0);
            Reset(1);
            Reset(2);
            _directionTracker.Reset();
        }

        public override void Reset(int i)
        {
            _velPID[i].Reset();
            _posPID[i].Reset();
            _directionTracker.Reset(i);
            _lastError[i] = double.NaN;
        }

        // Minimum Flip Time needs Maximum Stopping Time
        internal void FixFlipTime()
        {
            if (!UseStoppingTime)
                UseFlipTime = false;
        }
    }
}
