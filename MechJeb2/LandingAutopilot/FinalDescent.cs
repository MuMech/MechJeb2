using System;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    namespace Landing
    {
        public class FinalDescent : AutopilotStep
        {
            /// <summary>The height of the last part of the descent, where the speed follows <see cref="ProfileSpeed" />.</summary>
            internal const double PROFILE_HEIGHT = 300;

            /// <summary>The share of the thrust acceleration left over gravity that the last part of the descent brakes with.</summary>
            private const double PROFILE_DECELERATION = 0.5;

            /// <summary>The height above the ground where the descent reaches the touchdown speed, and keeps it below.</summary>
            private const double PROFILE_FLOOR_HEIGHT = 1;

            /// <summary>
            ///     The time the thrust controller takes to brake fully from a coast: the throttle ramps up over about half a second.
            ///     A vessel at the profile's speed can wait that long before braking and still stop by the floor height.
            /// </summary>
            private const double PROFILE_REACTION_TIME = 1;

            /// <summary>
            ///     The speed the last part of the descent comes down at, at a height above the ground: the speed from which a vessel
            ///     that waits <see cref="PROFILE_REACTION_TIME" />, then brakes at <see cref="PROFILE_DECELERATION" /> of the thrust
            ///     acceleration left over gravity, stops at <see cref="PROFILE_FLOOR_HEIGHT" />; plus the touchdown speed. Near the
            ///     ground it is about the height over the reaction time, higher up a constant deceleration.
            /// </summary>
            internal static double ProfileSpeed(double height, double spareAccel, double touchdownSpeed)
            {
                double decel = PROFILE_DECELERATION * Math.Max(spareAccel, 0);
                double h = Math.Max(height - PROFILE_FLOOR_HEIGHT, 0);
                if (decel <= 0) return touchdownSpeed;
                // v * t + v² / (2 d) = h, for v
                return touchdownSpeed + decel * (Math.Sqrt(PROFILE_REACTION_TIME * PROFILE_REACTION_TIME + 2 * h / decel) - PROFILE_REACTION_TIME);
            }

            /// <summary>Below this height the descent no longer steers: the touchdown is vertical.</summary>
            private const double STEER_FADE_HEIGHT = 20;

            /// <summary>The steering's horizontal speed at most, as a share of the descent speed: the vessel tilts only a little.</summary>
            private const double STEER_SHARE = 0.3;

            /// <summary>Whether the descent steers to the target: with Keep descending, landing at a target. Otherwise it kills all horizontal speed.</summary>
            private bool Steers => Core.Landing.UseKeepDescending && Core.Landing.LandAtTarget && Core.Target.PositionTargetExists;

            /// <summary>
            ///     The horizontal velocity that reaches the target at the touchdown: the horizontal distance to it over the time left (the
            ///     height over the descent speed), at most <see cref="STEER_SHARE" /> of the descent speed, fading to none from twice
            ///     <see cref="STEER_FADE_HEIGHT" /> down to it.
            /// </summary>
            private Vector3d SteerToTarget(double height)
            {
                double fade = UtilMath.Clamp((height - STEER_FADE_HEIGHT) / STEER_FADE_HEIGHT, 0, 1);
                double down = Math.Max(-VesselState.SpeedVertical, 1);
                Vector3d offset = Vector3d.Exclude(VesselState.Up, Core.Target.GetPositionTargetPosition() - VesselState.CoM);
                double share = Math.Min(offset.magnitude / Math.Max(height, 1), STEER_SHARE);
                return offset.normalized * (share * down * fade);
            }

            private IDescentSpeedPolicy _aggressivePolicy;
            private bool _finalThrottleUpTriggered;

            public FinalDescent(MechJebCore core) : base(core)
            {
            }

            public override AutopilotStep OnFixedUpdate()
            {
                return this;
                /*double minalt = Math.Min(VesselState.altitudeBottom, Math.Min(VesselState.altitudeASL, VesselState.altitudeTrue));

                if (!Core.Landing.Autowarp || _aggressivePolicy == null) return this;

                double maxVel = 1.02 * _aggressivePolicy.MaxAllowedSpeed(VesselState.CoM - MainBody.position, VesselState.surfaceVelocity);

                double diffPercent = (maxVel / VesselState.speedSurface - 1) * 100;

                if (minalt > 200 && diffPercent > 0 && Vector3d.Angle(VesselState.forward, -VesselState.surfaceVelocity) < 45)
                    Core.Warp.WarpRegularAtRate((float)(diffPercent * diffPercent * diffPercent));
                else
                    Core.Warp.MinimumWarp(true);

                return this;*/
            }

            public override AutopilotStep Drive(FlightCtrlState s)
            {
                if (Vessel.LandedOrSplashed)
                {
                    Core.Landing.StopLanding();
                    return null;
                }

                // TODO perhaps we should pop the parachutes at this point, or at least consider it depending on the altitude.

                double minalt = Math.Min(VesselState.AltitudeBottom, Math.Min(VesselState.AltitudeASL, VesselState.AltitudeTrue));
                // only the last 300 m steer (below)
                Core.Thrust.TransHorizontalTarget = Vector3d.zero;

                if (VesselState.LimitedMaxThrustAcceleration < VesselState.GravityForce.magnitude)
                {
                    // if we have TWR < 1, just try as hard as we can to decelerate:
                    // (we need this special case because otherwise the calculations spit out NaN's)
                    Core.Thrust.Tmode = MechJebModuleThrustController.TMode.KEEP_VERTICAL;
                    Core.Thrust.TransKillH = true;
                    Core.Thrust.TransSpdAct = 0;
                }
                else if (minalt > PROFILE_HEIGHT)
                {
                    if (VesselState.SurfaceVelocity.magnitude > 5 && Vector3d.Angle(VesselState.SurfaceVelocity, VesselState.Up) < 80)
                    {
                        // if we have positive vertical velocity, point up and follow min thrust limiter:
                        Core.Attitude.AttitudeTo(Vector3d.up, AttitudeReference.SURFACE_NORTH, Core.Landing);
                        Core.Thrust.Tmode = MechJebModuleThrustController.TMode.DIRECT;
                        Core.Thrust.TransSpdAct = Core.Thrust.Limits.LimiterMinThrottle ? 100 * (float)Core.Thrust.Limits.MinThrottle : 0;
                    }
                    else if (VesselState.SurfaceVelocity.magnitude > 5 && Vector3d.Angle(VesselState.Forward, -VesselState.SurfaceVelocity) > 45)
                    {
                        // if we're not facing approximately retrograde, turn to point retrograde and follow min thrust limiter:
                        Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, Core.Landing);
                        Core.Thrust.Tmode = MechJebModuleThrustController.TMode.DIRECT;
                        Core.Thrust.TransSpdAct = Core.Thrust.Limits.LimiterMinThrottle ? 100 * (float)Core.Thrust.Limits.MinThrottle : 0;
                    }
                    else
                    {
                        //if we're above 300m, point retrograde and control surface velocity:
                        Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, Core.Landing);

                        Core.Thrust.Tmode = MechJebModuleThrustController.TMode.KEEP_SURFACE;

                        //core.thrust.trans_spd_act = (float)Math.Sqrt((vesselState.maxThrustAccel - vesselState.gravityForce.magnitude) * 2 * minalt) * 0.90F;
                        Vector3d estimatedLandingPosition = VesselState.CoM + VesselState.SurfaceVelocity.sqrMagnitude /
                            (2 * VesselState.LimitedMaxThrustAcceleration) * VesselState.SurfaceVelocity.normalized;
                        double terrainRadius = MainBody.Radius + MainBody.TerrainAltitude(estimatedLandingPosition);
                        _aggressivePolicy =
                            new GravityTurnDescentSpeedPolicy(terrainRadius, MainBody.GeeASL * 9.81,
                                VesselState.LimitedMaxThrustAcceleration); // this constant policy creation is wastefull...
                        Core.Thrust.TransSpdAct =
                            (float)_aggressivePolicy.MaxAllowedSpeed(VesselState.CoM - MainBody.position, VesselState.SurfaceVelocity);
                    }
                }
                else
                {
                    // last 300 meters:
                    float desiredSpeed = -(float)ProfileSpeed(minalt, VesselState.LimitedMaxThrustAcceleration - VesselState.LocalGravity,
                        Core.Landing.TouchdownSpeed);
                    // Steering to the target (Keep descending): Kill H/S toward the steering velocity, which tilts off the
                    // horizontal speed while the vertical speed keeps to the profile, with no coast: a coast has no thrust to steer
                    // with. Kill H/S tilts only a little, so a horizontal speed over 5 m/s off the steering velocity is first
                    // braked by a burn against the whole velocity, as without steering.
                    bool steering = Steers;
                    Vector3d steer = steering ? SteerToTarget(minalt) : Vector3d.zero;
                    Core.Thrust.TransHorizontalTarget = steer;
                    double horizontalOff = Vector3d.Exclude(VesselState.Up, VesselState.SurfaceVelocity - steer).magnitude;
                    if (horizontalOff < 5)
                    {
                        if (!steering && desiredSpeed < VesselState.SpeedVertical && !_finalThrottleUpTriggered)
                        {
                            // if we're not facing approximately retrograde, turn to point retrograde and follow min thrust limiter.
                            // Kill H/S goes off first: a switch to OFF with it on makes the thrust controller drop every attitude user,
                            // this landing's included
                            Core.Thrust.TransKillH = false;
                            Core.Thrust.Tmode = MechJebModuleThrustController.TMode.OFF;
                            Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, Core.Landing);
                            Core.Thrust.RequestActiveThrottle(0.0f);
                        }
                        else
                        {
                            _finalThrottleUpTriggered = true;
                            // if we're falling more or less straight down, control vertical speed and
                            // kill horizontal velocity
                            Core.Thrust.Tmode = MechJebModuleThrustController.TMode.KEEP_VERTICAL;
                            // take into account desired landing speed:
                            Core.Thrust.TransSpdAct = (float)Math.Min(-Core.Landing.TouchdownSpeed, desiredSpeed);
                            Core.Thrust.TransKillH = true;
                        }
                    }
                    else
                    {
                        // if we're falling at a significant angle from vertical, our vertical speed might be
                        // quite small but we might still need to decelerate. Reduce the horizontal speed
                        // by thrusting directly retrograde
                        Core.Thrust.TransKillH = false;
                        Core.Thrust.Tmode = MechJebModuleThrustController.TMode.OFF;
                        Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.SURFACE_VELOCITY, Core.Landing);
                        Core.Thrust.RequestActiveThrottle(1.0f);
                    }
                }

                Status = Localizer.Format("#MechJeb_LandingGuidance_Status9",
                    VesselState.AltitudeBottom.ToString("F0")); //"Final descent: " +  + "m above terrain"
                Detail = Localizer.Format("#MechJeb_NewUI_LandingAboveGround", VesselState.AltitudeBottom.ToString("F0"),
                    Math.Max(-VesselState.SpeedVertical, 0).ToString("F1")); //<<1>> m above the ground, <<2>> m/s down

                // ComputeCourseCorrection doesn't work close to the ground
                /* if (core.landing.landAtTarget)
                {
                    core.rcs.enabled = true;
                    Vector3d deltaV = core.landing.ComputeCourseCorrection(false);
                    core.rcs.SetWorldVelocityError(deltaV);

                    status += "\nDV: " + deltaV.magnitude.ToString("F3") + " m/s";
                } */

                return this;
            }
        }
    }
}
