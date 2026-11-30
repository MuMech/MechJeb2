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

                //Warp toward deorbit burn if it hasn't been triggerd yet:
                if (!_deorbitBurnTriggered && Core.Landing.Autowarp && rangeToTarget > 2 * triggerDistance && TurningWithOrbit())
                    Core.Warp.WarpRegularAtRate((float)(Orbit.period / 6));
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
                        }
                    }
                }

                Core.Attitude.AttitudeTo(thrustDirection, AttitudeReference.INERTIAL, Core.Landing);

                return this;
            }

            // The vessel holds surface retrograde, which turns with the orbit: on a low orbit of a small body that is faster
            // than the settle threshold, so the vessel counts as settled when it turns at the orbit's rate. On rails the
            // vessel does not turn at all, and the warp it is in carries on.
            private bool TurningWithOrbit()
            {
                if (Vessel.packed)
                    return true;

                Vector3d radius = VesselState.CoM - MainBody.position;
                Vector3d orbitRate = Vector3d.Cross(radius, VesselState.OrbitalVelocity) / radius.sqrMagnitude;
                Vector3d vesselRate = Vessel.ReferenceTransform.rotation * Vessel.angularVelocity;
                return (vesselRate - orbitRate).magnitude < 0.001;
            }
        }
    }
}
