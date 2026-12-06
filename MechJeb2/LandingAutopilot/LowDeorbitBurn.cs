using System;
using KSP.Localization;
using UnityEngine;

// FIXME: use a maneuver node

namespace MuMech
{
    namespace Landing
    {
        public class LowDeorbitBurn : AutopilotStep
        {
            private bool _deorbitBurnTriggered;
            private double _lowDeorbitBurnMaxThrottle;

            private bool _lowDeorbitEndConditionSet;
            private bool _lowDeorbitEndOnLandingSiteNearer;

            private const double LOW_DEORBIT_BURN_TRIGGER_FACTOR = 2;

            /// <summary>The warp to the deorbit burn point ends this many seconds short of it, for the vessel to come out of the warp.</summary>
            private const double WARP_MARGIN = 10;

            /// <summary>
            ///     The vessel counts as settled for the warp when it turns within this of the orbit's rate, in rad/s (about 0.6 deg/s),
            ///     and points within <see cref="SETTLED_ANGLE" /> degrees of its attitude target.
            /// </summary>
            private const double SETTLED_RATE = 0.01;

            private const double SETTLED_ANGLE = 5;

            public LowDeorbitBurn(MechJebCore core) : base(core)
            {
            }

            public override AutopilotStep Drive(FlightCtrlState s)
            {
                if (_deorbitBurnTriggered && Core.Attitude.AttitudeAngleFromTarget() < 5)
                {
                    Core.Thrust.RequestActiveThrottle(Mathf.Clamp01((float)_lowDeorbitBurnMaxThrottle), allowZero: true);
                }
                else if (_deorbitBurnTriggered && Core.Attitude.AttitudeAngleFromTarget() < 10 && Core.Thrust.Limits.LimiterMinThrottle)
                {
                    Core.Thrust.RequestActiveThrottle(0.0f);
                }
                else
                {
                    Core.Thrust.ThrustOff();
                }

                return this;
            }

            public override AutopilotStep OnFixedUpdate()
            {
                //Decide when we will start the deorbit burn:
                double stoppingDistance = Math.Pow(VesselState.SpeedSurfaceHorizontal, 2) / (2 * VesselState.LimitedMaxThrustAcceleration);
                double triggerDistance = LOW_DEORBIT_BURN_TRIGGER_FACTOR * stoppingDistance;
                double heightAboveTarget = VesselState.AltitudeASL - Core.Landing.DecelerationEndAltitude();
                if (triggerDistance < heightAboveTarget)
                {
                    triggerDistance = heightAboveTarget;
                }

                // the target and the landing site are relative to the body's centre, as this is
                Vector3d vesselPosition = VesselState.CoM - MainBody.position;

                //See if it's time to start the deorbit burn:
                double rangeToTarget = Vector3d.Exclude(VesselState.Up, Core.Target.GetPositionTargetPosition() - vesselPosition).magnitude;

                if (!_deorbitBurnTriggered && rangeToTarget < triggerDistance)
                {
                    if (!MuUtils.PhysicsRunning()) Core.Warp.MinimumWarp(true);
                    _deorbitBurnTriggered = true;
                }

                Status = Localizer.Format(_deorbitBurnTriggered
                    ? "#MechJeb_LandingGuidance_Status11"
                    : //"Executing low deorbit burn"
                    "#MechJeb_LandingGuidance_Status12"); //"Moving to low deorbit burn point"

                // Warp to the deorbit burn point, a few seconds short of it: the angle around the body to the target, less the angle at
                // which the range falls to the trigger distance, over the vessel's angular speed over the ground
                if (!_deorbitBurnTriggered && Core.Landing.Autowarp && TurningWithOrbit())
                {
                    Vector3d targetPosition = Core.Target.GetPositionTargetPosition();
                    double angleToTarget = Vector3d.Angle(vesselPosition, targetPosition) * UtilMath.Deg2Rad;
                    double angleAtTrigger = Math.Asin(Math.Min(triggerDistance / targetPosition.magnitude, 1));
                    double angularSpeed = VesselState.SpeedSurfaceHorizontal / vesselPosition.magnitude;
                    double timeToTrigger = (angleToTarget - angleAtTrigger) / angularSpeed;
                    if (timeToTrigger > WARP_MARGIN)
                        Core.Warp.AutopilotWarpToUT(VesselState.Time + timeToTrigger - WARP_MARGIN);
                }
                if (rangeToTarget < triggerDistance && !MuUtils.PhysicsRunning()) Core.Warp.MinimumWarp();

                //By default, thrust straight back at max throttle
                Vector3d thrustDirection = -VesselState.SurfaceVelocity.normalized;
                _lowDeorbitBurnMaxThrottle = 1;

                //If we are burning, we watch the predicted landing site and switch to the braking
                //burn when the predicted landing site crosses the target. We also use the predictions
                //to steer the predicted landing site toward the target
                if (_deorbitBurnTriggered && Core.Landing.PredictionReady)
                {
                    //angle slightly left or right to fix any cross-range error in the predicted landing site:
                    Vector3d horizontalToLandingSite = Vector3d.Exclude(VesselState.Up, Core.Landing.LandingSite - vesselPosition).normalized;
                    Vector3d horizontalToTarget =
                        Vector3d.Exclude(VesselState.Up, Core.Target.GetPositionTargetPosition() - vesselPosition).normalized;
                    const double ANGLE_GAIN = 4;
                    Vector3d angleCorrection = ANGLE_GAIN * (horizontalToTarget - horizontalToLandingSite);
                    if (angleCorrection.magnitude > 0.1) angleCorrection *= 0.1 / angleCorrection.magnitude;
                    thrustDirection = (thrustDirection + angleCorrection).normalized;

                    double rangeToLandingSite = Vector3d.Exclude(VesselState.Up, Core.Landing.LandingSite - vesselPosition).magnitude;
                    double maxAllowedSpeed = Core.Landing.MaxAllowedSpeed();

                    if (!_lowDeorbitEndConditionSet &&
                        Vector3d.Distance(Core.Landing.LandingSite, vesselPosition) < MainBody.Radius + VesselState.AltitudeASL)
                    {
                        _lowDeorbitEndOnLandingSiteNearer = rangeToLandingSite > rangeToTarget;
                        _lowDeorbitEndConditionSet = true;
                    }

                    _lowDeorbitBurnMaxThrottle = 1;

                    if (Orbit.PeA < 0)
                    {
                        if (rangeToLandingSite > rangeToTarget)
                        {
                            if (_lowDeorbitEndConditionSet && !_lowDeorbitEndOnLandingSiteNearer)
                            {
                                Core.Thrust.ThrustOff();
                                return new DecelerationBurn(Core);
                            }

                            double maxAllowedSpeedAfterDt = Core.Landing.MaxAllowedSpeedAfterDt(VesselState.DeltaT);
                            double speedAfterDt = VesselState.SpeedSurface +
                                VesselState.DeltaT * Vector3d.Dot(VesselState.GravityForce, VesselState.SurfaceVelocity.normalized);
                            double throttleToMaintainLandingSite;
                            if (VesselState.SpeedSurface < maxAllowedSpeed) throttleToMaintainLandingSite = 0;
                            else
                                throttleToMaintainLandingSite =
                                    (speedAfterDt - maxAllowedSpeedAfterDt) / (VesselState.DeltaT * VesselState.MaxThrustAcceleration);

                            _lowDeorbitBurnMaxThrottle = throttleToMaintainLandingSite + 1 * (rangeToLandingSite / rangeToTarget - 1) + 0.2;
                        }
                        else
                        {
                            if (_lowDeorbitEndConditionSet && _lowDeorbitEndOnLandingSiteNearer)
                            {
                                Core.Thrust.ThrustOff();
                                return new DecelerationBurn(Core);
                            }

                            _lowDeorbitBurnMaxThrottle = 0.0f;
                            Status = Localizer.Format(
                                "#MechJeb_LandingGuidance_Status13"); //"Deorbit burn complete: waiting for the right moment to start braking"

                            // The braking starts at the predicted deceleration start at the latest: a coast does not move the predicted
                            // site, so it may never pass the target. Until then the vessel points where retrograde will be at that time,
                            // which holds through a warp, and warps there once settled.
                            double decelerationStartTime = Core.Landing.Prediction.Trajectory.Count > 0
                                ? Core.Landing.Prediction.Trajectory[0].UT
                                : VesselState.Time;
                            if (decelerationStartTime - VesselState.Time < WARP_MARGIN)
                            {
                                Core.Thrust.ThrustOff();
                                return new DecelerationBurn(Core);
                            }

                            Vector3d decelerationStartAttitude = -Orbit.WorldOrbitalVelocityAtUT(decelerationStartTime) +
                                MainBody.getRFrmVel(Orbit.WorldPositionAtUT(decelerationStartTime));
                            Core.Attitude.AttitudeTo(decelerationStartAttitude.normalized, AttitudeReference.INERTIAL, Core.Landing);
                            if (Core.Landing.Autowarp && TurningWithOrbit())
                                Core.Warp.AutopilotWarpToUT(decelerationStartTime - WARP_MARGIN);
                            return this;
                        }
                    }
                }

                Core.Attitude.AttitudeTo(thrustDirection, AttitudeReference.INERTIAL, Core.Landing);

                return this;
            }

            // The vessel holds surface retrograde, which turns with the orbit, so it counts as settled when it turns at the orbit's
            // rate and points where the attitude controller aims. On rails the vessel does not turn at all, and the warp it is in
            // carries on.
            private bool TurningWithOrbit()
            {
                if (Vessel.packed)
                    return true;

                Vector3d radius = VesselState.CoM - MainBody.position;
                Vector3d orbitRate = Vector3d.Cross(radius, VesselState.OrbitalVelocity) / radius.sqrMagnitude;
                Vector3d vesselRate = Vessel.ReferenceTransform.rotation * Vessel.angularVelocity;
                return (vesselRate - orbitRate).magnitude < SETTLED_RATE && Core.Attitude.AttitudeAngleFromTarget() < SETTLED_ANGLE;
            }
        }
    }
}
