/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Control;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.Throttle
{
    /// <summary>What the speed hold keeps.</summary>
    // MechJebModuleThrustController.TMode has the same names: the module maps one to the other by name
    public enum SpeedHoldMode { OFF, KEEP_ORBITAL, KEEP_SURFACE, KEEP_VERTICAL, DIRECT }

    /// <summary>
    ///     The vessel's state for one tick of the speed hold. The vectors are in MechJebLib's inertial frame (WorldToV3Rotated), and
    ///     so are the directions in SpeedHoldResult.
    /// </summary>
    public struct SpeedHoldInputs
    {
        public SpeedHoldMode Mode;

        /// <summary>Kill H/S: with KEEP_VERTICAL, the thrust is aimed to cancel the horizontal surface velocity too.</summary>
        public bool KillH;

        /// <summary>The speed to keep in m/s, or the throttle in percent for DIRECT.</summary>
        public double TargetSpeed;

        /// <summary>Kill H/S brings the horizontal surface velocity to this instead of to zero.</summary>
        public V3 HorizontalTarget;

        /// <summary>The physics tick in seconds: the PID's sample time.</summary>
        public double DeltaTime;

        public double SpeedOrbital, SpeedSurface, SpeedVertical;
        public V3     SurfaceVelocity, OrbitalVelocity, Up, Forward;
        public double AltitudeASL, AltitudeTrue;

        /// <summary>The body's surface gravity in g.</summary>
        public double GeeASL;

        /// <summary>The engines' thrust at full throttle, the vector.</summary>
        public V3 ThrustVectorMaxThrottle;

        /// <summary>The thrust at full throttle along the control forward, and that over the mass.</summary>
        public double ThrustAvailable, Mass, MaxThrustAcceleration;

        public double GimbalTorqueX, GimbalTorqueZ, AvailableTorqueX, AvailableTorqueZ, DiffThrottleTorqueX, DiffThrottleTorqueZ;

        /// <summary>The player's differential throttle setting.</summary>
        public bool DifferentialThrottle;
    }

    public struct SpeedHoldResult
    {
        /// <summary>The speed hold set the throttle this tick. When false TargetThrottle is not to be used.</summary>
        public bool Active;

        /// <summary>A float value: the throttle the module sets.</summary>
        public double TargetThrottle;

        /// <summary>Kill H/S: turn the vessel so that ThrustDirection points along WantedDirection.</summary>
        public bool AimThrust;

        public V3 ThrustDirection;
        public V3 WantedDirection;
    }

    /// <summary>
    ///     The thrust controller's speed hold (the Translatron's modes and Kill H/S), and the throttle of a burn for a delta-V.
    ///     The throttle is a float value, added up in float, as the module's float throttle holds it.
    /// </summary>
    public sealed class SpeedHold
    {
        private const double KP = 0.05, KI = 0.000001, KD = 0.05;

        private readonly PIDLoop2 _pid = new PIDLoop2();

        // the throttle of the last tick it set, a float value
        private double _previousThrottle;

        /// <summary>The PID starts again, and the throttle moves on from lastThrottle.</summary>
        public void Reset(double lastThrottle)
        {
            _pid.Reset();
            _previousThrottle = lastThrottle;
        }

        /// <summary>The PID starts again; the throttle moves on from the last tick's.</summary>
        public void ResetPid() => _pid.Reset();

        // the gains in parallel form, set again every tick for the tick's length
        private void Configure(double ts)
        {
            _pid.Ts = ts;
            // Kp first: the Ki and Kd setters scale by the current K
            _pid.Kp = KP;
            _pid.Ki = KI;
            _pid.Kd = KD;
            // with Tf = Ts/2 the Tustin derivative is the plain difference Kd * (e - e1) / Ts, and it doesn't ring
            _pid.Tf                     = 0.5 * _pid.Ts;
            _pid.MinOutput              = double.MinValue;
            _pid.MaxOutput              = double.MaxValue;
            _pid.MinIntegral            = double.MinValue;
            _pid.MaxIntegral            = double.MaxValue;
            _pid.ConditionalIntegration = true;
        }

        public SpeedHoldResult Step(in SpeedHoldInputs i)
        {
            // ThrustAvailable is the thrust along the control forward: on a control point that faces away from the engines it is 0 or
            // negative, and Kill H/S, which aims the engines themselves, must run there too
            bool killH = i.Mode == SpeedHoldMode.KEEP_VERTICAL && i.KillH;
            if (i.Mode == SpeedHoldMode.OFF || !(killH ? i.ThrustVectorMaxThrottle.sqrMagnitude > 0 : i.ThrustAvailable > 0))
                return default;

            var r = new SpeedHoldResult { Active = true };

            double spd = 0;
            // Kill H/S: the angle between the thrust and where it's wanted, and whether the horizontal speed calls for full throttle
            double aimError = 0;
            bool killHFull = false;

            switch (i.Mode)
            {
                case SpeedHoldMode.KEEP_ORBITAL:
                    spd = i.SpeedOrbital;
                    break;
                case SpeedHoldMode.KEEP_SURFACE:
                    spd = i.SpeedSurface;
                    break;
                case SpeedHoldMode.KEEP_VERTICAL:
                    spd = i.SpeedVertical;
                    if (i.KillH)
                    {
                        // the horizontal velocity still to cancel: all of it, or what is past HorizontalTarget
                        V3 hsdir = V3.ProjectOnPlane(i.SurfaceVelocity - i.HorizontalTarget, i.Up);
                        V3 dir = -hsdir + i.Up * Math.Max(Math.Abs(spd), 20 * i.GeeASL);
                        V3 rot;
                        // High and fast: full throttle straight against the horizontal velocity. Decided every tick, so once the horizontal
                        // speed is down the vertical speed is held again, and the mode stays KEEP_VERTICAL throughout
                        if (Math.Min(i.AltitudeASL, i.AltitudeTrue) > 5000 && hsdir.magnitude > Math.Max(Math.Abs(spd), 100 * i.GeeASL) * 2)
                        {
                            killHFull = true;
                            rot       = -hsdir;
                        }
                        else
                        {
                            rot = dir.normalized;
                        }

                        // The engines' thrust is aimed along rot, not the control forward, which a control point can turn away from the
                        // engines (a lander can's "forward" or "reverse" point). The thrust is not zero: the guard above needs some
                        r.AimThrust       = true;
                        r.ThrustDirection = i.ThrustVectorMaxThrottle;
                        r.WantedDirection = rot;

                        // The throttle waits on the thrust's own error. The attitude controller's error is the control forward's, which
                        // under-reads it on a control point off the engine axis: with the forward on the turn's axis it reads 0 whatever the
                        // thrust error
                        aimError = AngleDegrees(i.ThrustVectorMaxThrottle, rot);
                    }

                    break;
            }

            // Kill H/S aims the thrust itself (above), so its full magnitude counts: MaxThrustAcceleration is the part along the control
            // forward, which is 0 or negative on a control point turned away from the engines
            double maxAccel = killH ? i.ThrustVectorMaxThrottle.magnitude / i.Mass : i.MaxThrustAcceleration;
            double tErr = (i.TargetSpeed - spd) / maxAccel;
            if ((i.Mode == SpeedHoldMode.KEEP_ORBITAL && V3.Dot(i.Forward, i.OrbitalVelocity) < 0) ||
                (i.Mode == SpeedHoldMode.KEEP_SURFACE && V3.Dot(i.Forward, i.SurfaceVelocity) < 0))
            {
                // allow thrust to decelerate
                tErr *= -1;
            }

            // the PID runs every tick the hold is active, whichever branch below sets the throttle
            Configure(i.DeltaTime);
            double tAct = _pid.Update(tErr, 0);

            if (!killH || aimError < 2 || (Math.Min(i.AltitudeASL, i.AltitudeTrue) < 1000 && aimError < 90))
            {
                if (i.Mode == SpeedHoldMode.DIRECT)
                    _previousThrottle = (float)i.TargetSpeed / 100.0F;
                else if (killHFull)
                    _previousThrottle = 1;
                else
                    // a float sum, as the module's float throttle adds up: an increment under half a float step is lost
                    _previousThrottle = Clamp01((float)((float)_previousThrottle + (float)tAct));
            }
            else
            {
                bool useGimbal = i.GimbalTorqueX > i.AvailableTorqueX * 10 || i.GimbalTorqueZ > i.AvailableTorqueZ * 10;
                bool useDiffThrottle = i.DiffThrottleTorqueX > i.AvailableTorqueX * 10 || i.DiffThrottleTorqueZ > i.AvailableTorqueZ * 10;

                _previousThrottle = useGimbal || (useDiffThrottle && i.DifferentialThrottle) ? 0.1F : 0;
            }

            r.TargetThrottle = _previousThrottle;
            return r;
        }

        // the angle in degrees as KSP's Vector3d.Angle takes it: the arccosine of the clamped cosine
        private static double AngleDegrees(V3 from, V3 to) => SafeAcos(V3.Dot(from.normalized, to.normalized)) * (180.0 / Math.PI);

        /// <summary>The lowest throttle of <see cref="ThrottleForDv" />.</summary>
        public const double LEAST_BURN_THROTTLE = 0.01;

        /// <summary>
        ///     The throttle for a burn with dV delta-V left along an axis. timeConstant sets how quickly the throttle comes down toward the
        ///     end of the burn; the engines' response time is added to it, and the delta-V they give while they spool down is taken off.
        /// </summary>
        /// <param name="dV">The delta-V left, m/s.</param>
        /// <param name="timeConstant">s</param>
        /// <param name="maxEngineResponseTime">The slowest engine's response time, s.</param>
        /// <param name="maxAccelAlong">The full-throttle acceleration along the axis.</param>
        /// <param name="currentAccelAlong">The acceleration along the axis now.</param>
        public static double ThrottleForDv(double dV, double timeConstant, double maxEngineResponseTime, double maxAccelAlong,
            double currentAccelAlong)
        {
            timeConstant += maxEngineResponseTime;
            double spooldownDv = currentAccelAlong * maxEngineResponseTime;
            double desiredAcceleration = (dV - spooldownDv) / timeConstant;

            // with no thrust along the axis there is no ratio to take: full throttle while dV is wanted, as a ratio over a tiny
            // positive thrust gives, and never NaN or a throttle stuck at the floor from a tiny negative one
            if (maxAccelAlong <= 0)
                return desiredAcceleration > 0 ? 1.00 : LEAST_BURN_THROTTLE;

            // the module rounds this to its float throttle, which is the float clamp of the rounded ratio: rounding keeps the order
            return Clamp(desiredAcceleration / maxAccelAlong, LEAST_BURN_THROTTLE, 1.00);
        }

        /// <summary>
        ///     The throttle an autopilot asks for, raised to the minimum throttle when that limit is on and enforceMinimum is set; with
        ///     allowZero a request of 0 stays 0. When the minimum applies, a NaN request is the minimum; otherwise it stays NaN.
        /// </summary>
        public static double ActiveThrottle(double target, bool enforceMinimum, bool allowZero, bool limiterMinThrottle, double minThrottle)
        {
            if (!enforceMinimum || !limiterMinThrottle)
                return target;

            if (allowZero && target == 0)
                return 0;

            return target > minThrottle ? target : minThrottle;
        }
    }
}
