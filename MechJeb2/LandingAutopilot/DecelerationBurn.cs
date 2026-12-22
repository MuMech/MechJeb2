using System;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    namespace Landing
    {
        public class DecelerationBurn : AutopilotStep
        {
            private bool _decelerationBurnTriggered;

            // whether the hoverslam may still take the braking over: not after it handed it back
            private readonly bool _allowHoverslam;

            public DecelerationBurn(MechJebCore core, bool allowHoverslam = true) : base(core)
            {
                _allowHoverslam = allowHoverslam;
            }

            public override AutopilotStep OnFixedUpdate()
            {
                // every way of a targeted landing to the braking comes here: the hoverslam takes it when it flies the braking and has a
                // plan, unless this burn has started
                if (_allowHoverslam && !_decelerationBurnTriggered && Core.Landing.HoverslamReady)
                    return new HoverslamDescent(Core);

                if (VesselState.AltitudeASL < Core.Landing.DecelerationEndAltitude() + 5)
                {
                    Core.Warp.MinimumWarp();

                    // keeping on descending: the final descent kills the horizontal velocity on the way down, with no hover first
                    if (Core.Landing.UseAtmosphereToBrake() || Core.Landing.UseKeepDescending)
                        return new FinalDescent(Core);
                    return new KillHorizontalVelocity(Core);
                }

                double decelerationStartTime = Core.Landing.DecelerationStartTime();
                if (decelerationStartTime - VesselState.Time > 5 && !_decelerationBurnTriggered)
                {
                    Core.Thrust.ThrustOff();

                    Status = Localizer.Format("#MechJeb_LandingGuidance_Status4"); //"Warping to start of braking burn."
                    Detail = Localizer.Format("#MechJeb_NewUI_LandingBrakingIn", GuiUtils.TimeToDHMS(decelerationStartTime - VesselState.Time)); //Braking starts in <<1>>

                    //warp to deceleration start
                    Core.Attitude.AttitudeTo(Core.Landing.SurfaceRetrogradeAtUT(decelerationStartTime), AttitudeReference.INERTIAL, Core.Landing);
                    bool warpReady = Core.Attitude.AttitudeAngleFromTarget() < 5 && Core.vessel.angularVelocity.magnitude < 0.001;

                    if (warpReady && Core.Landing.Autowarp)
                        Core.Warp.AutopilotWarpToUT(decelerationStartTime - 5);

                    else if (!MuUtils.PhysicsRunning())
                        Core.Warp.MinimumWarp();
                    return this;
                }

                if (!_decelerationBurnTriggered)
                    _decelerationBurnTriggered = true;

                Vector3d desiredThrustVector = -VesselState.SurfaceVelocity.normalized;

                Vector3d courseCorrection = Core.Landing.ComputeCourseCorrection(false);

                // it can stop the landing
                if (!Core.Landing.Enabled) return null;

                double correctionAngle = courseCorrection.magnitude / (2.0 * VesselState.LimitedMaxThrustAcceleration);
                correctionAngle = Math.Min(0.1, correctionAngle);
                desiredThrustVector = (desiredThrustVector + correctionAngle * courseCorrection.normalized).normalized;

                if (Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Up) > 0
                    || Vector3d.Dot(VesselState.Forward, desiredThrustVector) < 0.75)
                {
                    Core.Thrust.RequestActiveThrottle(0.0f);
                    Status = Localizer.Format("#MechJeb_LandingGuidance_Status5"); //"Braking"
                    Detail = Localizer.Format("#MechJeb_NewUI_LandingTurningToBrake"); //Turning to brake
                }
                else
                {
                    double controlledSpeed =
                        VesselState.SpeedSurface *
                        Math.Sign(Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Up)); //positive if we are ascending, negative if descending
                    double desiredSpeed = -Core.Landing.MaxAllowedSpeed();
                    double desiredSpeedAfterDt = -Core.Landing.MaxAllowedSpeedAfterDt(VesselState.DeltaT);
                    double minAccel = -VesselState.LocalGravity * Math.Abs(Vector3d.Dot(VesselState.SurfaceVelocity.normalized, VesselState.Up));
                    double maxAccel = VesselState.MaxThrustAcceleration * Vector3d.Dot(VesselState.Forward, -VesselState.SurfaceVelocity.normalized) -
                        VesselState.LocalGravity * Math.Abs(Vector3d.Dot(VesselState.SurfaceVelocity.normalized, VesselState.Up));
                    const double SPEED_CORRECTION_TIME_CONSTANT = 0.3;
                    double speedError = desiredSpeed - controlledSpeed;
                    double desiredAccel = speedError / SPEED_CORRECTION_TIME_CONSTANT + (desiredSpeedAfterDt - desiredSpeed) / VesselState.DeltaT;
                    if (maxAccel - minAccel > 0)
                        Core.Thrust.RequestActiveThrottle(Mathf.Clamp((float)((desiredAccel - minAccel) / (maxAccel - minAccel)), 0.0f, 1.0f));
                    else Core.Thrust.RequestActiveThrottle(0);
                    double speed = Math.Abs(desiredSpeed);
                    bool noLimit = speed >= double.MaxValue;
                    Status = Localizer.Format("#MechJeb_LandingGuidance_Status6",
                        noLimit ? "∞" : speed.ToString("F1")); //"Braking: target speed = " +  + " m/s"
                    Detail = noLimit
                        ? Localizer.Format("#MechJeb_NewUI_LandingBrakingNow") //Braking
                        : Localizer.Format("#MechJeb_NewUI_LandingBrakingTo", speed.ToString("F0"),
                            VesselState.SpeedSurface.ToString("F0")); //Braking to <<1>> m/s (now <<2>> m/s)
                }

                Core.Attitude.AttitudeTo(desiredThrustVector, AttitudeReference.INERTIAL, Core.Landing);

                return this;
            }
        }
    }
}
