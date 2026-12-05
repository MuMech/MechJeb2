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

                    if (Core.Landing.UseAtmosphereToBrake())
                        return new FinalDescent(Core);
                    return new KillHorizontalVelocity(Core);
                }

                double decelerationStartTime =
                    Core.Landing.Prediction.Trajectory.Count > 0 ? Core.Landing.Prediction.Trajectory[0].UT : VesselState.Time;
                if (decelerationStartTime - VesselState.Time > 5 && !_decelerationBurnTriggered)
                {
                    Core.Thrust.ThrustOff();

                    Status = Localizer.Format("#MechJeb_LandingGuidance_Status4"); //"Warping to start of braking burn."

                    //warp to deceleration start
                    Vector3d decelerationStartAttitude = -Orbit.WorldOrbitalVelocityAtUT(decelerationStartTime);
                    decelerationStartAttitude += MainBody.getRFrmVel(Orbit.WorldPositionAtUT(decelerationStartTime));
                    decelerationStartAttitude = decelerationStartAttitude.normalized;
                    Core.Attitude.AttitudeTo(decelerationStartAttitude, AttitudeReference.INERTIAL, Core.Landing);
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
                    Status = Localizer.Format("#MechJeb_LandingGuidance_Status6",
                        Math.Abs(desiredSpeed) >= double.MaxValue ? "∞" : Math.Abs(desiredSpeed).ToString("F1")); //"Braking: target speed = " +  + " m/s"
                }

                Core.Attitude.AttitudeTo(desiredThrustVector, AttitudeReference.INERTIAL, Core.Landing);

                return this;
            }
        }
    }
}
