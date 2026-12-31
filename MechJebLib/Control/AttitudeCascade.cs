/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Control
{
    /// <summary>The settings of one loop of the cascade: PIDLoop2's standard form, the same for the three axes.</summary>
    public struct AttitudeCascadeGains
    {
        public double Kp, Ti, Td, N, B, C;

        /// <summary>The integral's deadband, as a fraction of the loop's largest output.</summary>
        public double Deadband;

        /// <summary>Low-pass factors, 0 to 1; 1 for none.</summary>
        public double SmoothIn, SmoothOut;

        public bool Clegg;
    }

    /// <summary>The settings of the cascade. Angles are in radians.</summary>
    public struct AttitudeCascadeSettings
    {
        public AttitudeCascadeGains Position, Velocity;

        /// <summary>The part of the full-torque stopping rate that is flown, 0 to 1: the craft brakes at its square times the torque.</summary>
        public double Soften;

        /// <summary>Low-pass factor on the available torque, 0 to 1; 1 for none.</summary>
        public double SmoothTorque;

        /// <summary>Turn no faster than a full-torque stop can end within the stopping time or the stopping angle.</summary>
        public bool UseStoppingTime;

        public double MaxStoppingTime, MaxStoppingAngle;

        /// <summary>Always allow the rate that flips the craft in this many seconds. Only with UseStoppingTime.</summary>
        public bool UseFlipTime;

        public double MinFlipTime;

        /// <summary>Roll waits for the pointing error to come within the roll control range.</summary>
        public bool UseControlRange;

        public double RollControlRange;

        /// <summary>
        ///     Error is a swing-twist decomposition: pitch and yaw are the shortest rotation of the forward axis onto its target (the
        ///     swing) and roll is the turn left about it (the twist). Roll is then blended in between RollFadeAngle and
        ///     RollControlRange instead of being gated at the range. When false, Error is three Euler angles.
        /// </summary>
        public bool SwingTwist;

        public double RollFadeAngle;
    }

    /// <summary>
    ///     One tick's input. Every vector is (pitch, roll, yaw) in the vessel's axes and in radians, with KSP's signs.
    /// </summary>
    public struct AttitudeCascadeInputs
    {
        /// <summary>The physics tick in seconds.</summary>
        public double DeltaTime;

        /// <summary>The tracked attitude, the one asked for, and the difference between them.</summary>
        public V3 Current, Desired, Error;

        /// <summary>The angular velocity.</summary>
        public V3 Omega;

        /// <summary>An axis with a finite value here holds this rate, and its position loop is not run.</summary>
        public V3 OmegaTarget;

        public V3 Torque, MoI;

        /// <summary>1 for the axes that are controlled and 0 for the ones left free.</summary>
        public V3 AxisControl, ActuationControl;
    }

    /// <summary>
    ///     The attitude control law of BetterController: on each axis a position loop, from the pointing error to a target rate,
    ///     cascaded into a velocity loop, from the error in that rate to an angular acceleration. See https://archive.is/NqoUm and
    ///     the "Alt Hold Controller"; its third loop, on the acceleration, is not implemented.
    ///     The position loop is a PI near the target and a square-root stopping profile away from it.
    /// </summary>
    public sealed class AttitudeCascade
    {
        private const int PITCH = 0, ROLL = 1, YAW = 2;

        // a roll at w turns the swing's pitch and yaw target rates at w times their size: the part of the acceleration those axes
        // have that following it may take
        private const double ROLL_COUPLING = 0.5;

        public readonly PIDLoop2[] PosPID = { new PIDLoop2(), new PIDLoop2(), new PIDLoop2() };
        public readonly PIDLoop2[] VelPID = { new PIDLoop2(), new PIDLoop2(), new PIDLoop2() };

        // the error a tick ago; NaN when there was none
        private V3 _lastError = V3.nan;

        private V3 _controlTorque, _maxAlpha, _targetOmega, _targetAlpha, _targetTorque, _actuation;

        /// <summary>The available torque after the low-pass filter.</summary>
        public V3 ControlTorque => _controlTorque;

        /// <summary>The largest angular acceleration of each axis.</summary>
        public V3 MaxAlpha => _maxAlpha;

        public V3 TargetOmega  => _targetOmega;
        public V3 TargetAlpha  => _targetAlpha;
        public V3 TargetTorque => _targetTorque;

        /// <summary>What Step returned last.</summary>
        public V3 Actuation => _actuation;

        /// <summary>The part of the roll rate flown: 1 inside the roll control range, 0 beyond the fade angle.</summary>
        public double RollWeight { get; private set; } = 1;

        public void Reset()
        {
            Reset(PITCH);
            Reset(ROLL);
            Reset(YAW);
        }

        public void Reset(int i)
        {
            VelPID[i].Reset();
            PosPID[i].Reset();
            _lastError[i] = double.NaN;
        }

        /// <summary>One tick.</summary>
        /// <returns>The actuation of each axis, -1 to 1, with KSP's sign: a positive one turns the craft the negative way.</returns>
        public V3 Step(in AttitudeCascadeSettings s, in AttitudeCascadeInputs x)
        {
            UpdateMaxAlpha(s, x);

            for (int i = 0; i < 3; i++)
            {
                if (IsFinite(x.OmegaTarget[i]))
                {
                    _targetOmega[i] = x.OmegaTarget[i];
                    _lastError[i]   = double.NaN;
                }
                else
                {
                    _targetOmega[i] = PositionStep(i, s, x);
                }
            }

            RollWeight = Weight(s, x);

            // nothing is left of an integral from before the roll waited
            if (RollWeight == 0)
                PosPID[ROLL].Reset();

            if (!IsFinite(x.OmegaTarget[ROLL]))
                CoordinateRoll(s, x);

            for (int i = 0; i < 3; i++)
                _actuation[i] = VelocityStep(i, s, x);

            return _actuation;
        }

        private void UpdateMaxAlpha(in AttitudeCascadeSettings s, in AttitudeCascadeInputs x)
        {
            _controlTorque = _controlTorque == V3.zero ? x.Torque : _controlTorque + s.SmoothTorque * (x.Torque - _controlTorque);

            for (int i = 0; i < 3; i++)
            {
                // the filter only ever gets near zero
                if (x.Torque[i] == 0)
                    _controlTorque[i] = 0;

                _maxAlpha[i] = _controlTorque[i] / x.MoI[i];

                if (_maxAlpha[i] == 0)
                    _maxAlpha[i] = 1;
            }
        }

        // the target rate that closes the axis's pointing error
        private double PositionStep(int i, in AttitudeCascadeSettings s, in AttitudeCascadeInputs x)
        {
            double error = x.Error[i];

            // needed to stop wiggling at higher phys warp
            double kp = s.Position.Kp / (x.DeltaTime / 0.02);

            // the square-root profile is shifted by effLD so that it meets the linear law at 2 effLD with the same value and slope
            double effLD    = s.Soften * s.Soften * _maxAlpha[i] / (2 * kp * kp);
            double maxOmega = MaxOmega(i, s);

            double targetOmega;

            if (Abs(error) <= 2 * effLD)
            {
                PIDLoop2 pid = PosPID[i];

                Configure(pid, s.Position, x.DeltaTime);
                pid.Kp                         = kp;
                (pid.MinOutput, pid.MaxOutput) = UsableRates(i, s, x, maxOmega);
                pid.ConditionalIntegration     = true;
                pid.IntegralDeadband = s.Position.Deadband * (double.IsInfinity(maxOmega) ? _maxAlpha[i] * s.MaxStoppingTime : maxOmega);

                bool hold = HoldIntegral(i, s, x, kp);
                pid.MinIntegral = hold ? pid.ITerm : double.MinValue;
                pid.MaxIntegral = hold ? pid.ITerm : double.MaxValue;

                targetOmega = pid.Update(x.Desired[i], x.Current[i]);
            }
            else
            {
                PosPID[i].Reset();
                // the rate from which braking at soften^2 of the torque stops at the target
                targetOmega = s.Soften * Sqrt(2 * _maxAlpha[i] * (Abs(error) - effLD)) * Sign(error);
                targetOmega = Clamp(targetOmega, -maxOmega, maxOmega);
            }

            _lastError[i] = error;

            return targetOmega;
        }

        // the higher of two rates: the one a full-torque stop ends from within the stopping time, and the one it ends from within
        // the stopping angle, which is the higher on a craft with little torque
        private double MaxOmega(int i, in AttitudeCascadeSettings s)
        {
            if (!s.UseStoppingTime)
                return double.PositiveInfinity;

            double maxOmega = Max(_maxAlpha[i] * s.MaxStoppingTime, Sqrt(2 * _maxAlpha[i] * Max(s.MaxStoppingAngle, 0)));

            return s.UseFlipTime ? Max(maxOmega, PI / s.MinFlipTime) : maxOmega;
        }

        // The target rates between which the velocity loop is not saturated, within the maximum rate. The position loop needs these as
        // its output limits for its anti-windup: at the maximum rate alone, several times higher, the craft is at full torque long
        // before the position loop sees a limit, and an error the craft can't close (the air holds it off) winds the integral up.
        // The clipping itself changes nothing, as past them the torque is at full either way.
        private (double min, double max) UsableRates(int i, in AttitudeCascadeSettings s, in AttitudeCascadeInputs x, double maxOmega)
        {
            double gain = s.Velocity.Kp * s.Velocity.B;

            if (gain <= 0)
                return (-maxOmega, maxOmega);

            // the velocity loop's output is gain * target rate - offset
            double offset = s.Velocity.Kp * x.Omega[i] - VelPID[i].ITerm - VelPID[i].DTerm;

            return (Clamp((offset - _maxAlpha[i]) / gain, -maxOmega, maxOmega), Clamp((offset + _maxAlpha[i]) / gain, -maxOmega, maxOmega));
        }

        // The position integral is for an error that stays: a steady torque, or a target that moves. A roll turns the swing's pitch
        // and yaw errors into each other, and integrating what only passes through has the craft arrive with a rate.
        private bool HoldIntegral(int i, in AttitudeCascadeSettings s, in AttitudeCascadeInputs x, double kp)
        {
            if (!s.SwingTwist)
                return false;

            // the error moves about as fast as the proportional term asks, or faster
            if (Abs(_lastError[i] - x.Error[i]) > 0.5 * kp * Abs(x.Error[i]) * x.DeltaTime)
                return true;

            // the roll is still to be flown, which can hold the pitch and yaw errors still, far from zero
            return i != ROLL && Abs(x.Error[ROLL]) * x.AxisControl[ROLL] > s.RollControlRange;
        }

        // The part of the roll rate to fly: roll waits for the forward axis to come near its target. Only the controlled axes count:
        // with pitch and yaw left free their error never closes, and roll would never be flown.
        private static double Weight(in AttitudeCascadeSettings s, in AttitudeCascadeInputs x)
        {
            if (!s.UseControlRange)
                return 1;

            double pitch = x.Error[PITCH] * x.AxisControl[PITCH];
            double yaw   = x.Error[YAW] * x.AxisControl[YAW];
            double full  = s.RollControlRange;
            double none  = s.RollFadeAngle;

            if (!s.SwingTwist)
                return SafeAcos(Cos(pitch) * Cos(yaw)) > full ? 0 : 1;

            // the swing's pitch and yaw are the components of one rotation
            double swing = Sqrt(pitch * pitch + yaw * yaw);

            return none > full ? Clamp01((none - swing) / (none - full)) : swing > full ? 0 : 1;
        }

        private void CoordinateRoll(in AttitudeCascadeSettings s, in AttitudeCascadeInputs x)
        {
            _targetOmega[ROLL] *= RollWeight;

            if (!s.SwingTwist)
                return;

            // a craft whose roll is much stronger than its pitch and yaw would turn their target rates faster than they follow
            double pitchRate = _targetOmega[PITCH] * x.AxisControl[PITCH];
            double yawRate   = _targetOmega[YAW] * x.AxisControl[YAW];
            double cap       = ROLL_COUPLING * Min(_maxAlpha[PITCH], _maxAlpha[YAW]) / Max(Sqrt(pitchRate * pitchRate + yawRate * yawRate), 1e-6);
            _targetOmega[ROLL] = Clamp(_targetOmega[ROLL], -cap, cap);
        }

        // the actuation that brings the axis to its target rate
        private double VelocityStep(int i, in AttitudeCascadeSettings s, in AttitudeCascadeInputs x)
        {
            PIDLoop2 pid = VelPID[i];

            Configure(pid, s.Velocity, x.DeltaTime);
            pid.MinOutput        = -_maxAlpha[i];
            pid.MaxOutput        = _maxAlpha[i];
            pid.IntegralDeadband = s.Velocity.Deadband * _maxAlpha[i];

            _targetAlpha[i]  = pid.Update(_targetOmega[i], x.Omega[i]);
            _targetTorque[i] = x.MoI[i] * _targetAlpha[i];

            if (!Flown(i, x))
            {
                Reset(i);
                return 0;
            }

            // KSP's actuation has the opposite sign
            double actuation = -_targetTorque[i] / _controlTorque[i];

            return Abs(actuation) < EPS || double.IsNaN(actuation) ? 0 : actuation;
        }

        /// <summary>The axis is controlled and has torque. The loops of one that isn't start again every tick.</summary>
        public bool Flown(int i, in AttitudeCascadeInputs x) => x.ActuationControl[i] != 0 && x.AxisControl[i] != 0 && _controlTorque[i] != 0;

        private static void Configure(PIDLoop2 pid, in AttitudeCascadeGains gains, double ts)
        {
            pid.Kp        = gains.Kp;
            pid.Ti        = gains.Ti;
            pid.Td        = gains.Td;
            pid.N         = gains.N;
            pid.B         = gains.B;
            pid.C         = gains.C;
            pid.Ts        = ts;
            pid.SmoothIn  = gains.SmoothIn;
            pid.SmoothOut = gains.SmoothOut;
            pid.Clegg     = gains.Clegg;
        }
    }
}
