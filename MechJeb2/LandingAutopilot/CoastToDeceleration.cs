using System;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    namespace Landing
    {
        public class CoastToDeceleration : AutopilotStep
        {
            public CoastToDeceleration(MechJebCore core) : base(core)
            {
            }

            // the course correction Drive computed last, which the status shows: each computation solves three perturbed orbits
            private Vector3d _courseCorrection;

            public override AutopilotStep Drive(FlightCtrlState s)
            {
                if (!Core.Landing.PredictionReady)
                    return this;

                Vector3d deltaV = Core.Landing.ComputeCourseCorrection(true);
                _courseCorrection = deltaV;

                // it can stop the landing
                if (!Core.Landing.Enabled) return null;

                // the landing is one of the RCS controller's users while it corrects with RCS, and leaves it on for the others
                if (!Core.Landing.RCSAdjustment)
                {
                    Core.RCS.VelocityUsers.Remove(Core.Landing);
                    return this;
                }

                if (deltaV.magnitude > 3)
                    Core.RCS.VelocityUsers.Add(Core.Landing);
                else if (deltaV.magnitude < 0.01)
                    Core.RCS.VelocityUsers.Remove(Core.Landing);

                if (Core.RCS.VelocityUsers.Contains(Core.Landing))
                    Core.RCS.SetWorldVelocityError(deltaV);

                return this;
            }

            // the next step starts out of warp and without the coast's RCS corrections
            private AutopilotStep LeaveFor(AutopilotStep next)
            {
                Core.Warp.MinimumWarp();
                Core.RCS.VelocityUsers.Remove(Core.Landing);
                return next;
            }

            private bool _warpReady;

            public override AutopilotStep OnFixedUpdate()
            {
                Core.Thrust.ThrustOff();

                // If the atmospheric drag is has started to act on the vessel then we are in a position to start considering when to deploy the parachutes.
                if (Core.Landing.ParachutesDeployable())
                    Core.Landing.ControlParachutes();

                // the hoverslam starts braking much later than the landing's own burn: the course corrections go on until it takes over
                bool brakingDue = Core.Landing.HoverslamReady
                    ? Core.Landing.HoverslamHandoverDue
                    : VesselState.SpeedSurface > 0.9 * Core.Landing.MaxAllowedSpeed();
                if (brakingDue)
                    return LeaveFor(new DecelerationBurn(Core));

                Status = Localizer.Format("#MechJeb_LandingGuidance_Status1"); //"Coasting toward deceleration burn"
                // in vacuum the prediction's first point is the braking burn's start; in the air it is now
                if (!MainBody.atmosphere && Core.Landing.PredictionReady && Core.Landing.Prediction.Trajectory.Count > 0)
                    Detail = Localizer.Format("#MechJeb_NewUI_LandingBrakingIn", //Braking starts in <<1>>
                        GuiUtils.TimeToDHMS(Math.Max(Core.Landing.Prediction.Trajectory[0].UT - VesselState.Time, 0)));
                else
                    Detail = Localizer.Format(VesselState.DragAcceleration >= 0.01
                        ? "#MechJeb_NewUI_LandingInTheAir" //Slowing down in the air
                        : "#MechJeb_NewUI_LandingCoasting"); //Coasting toward the landing

                // without a landing prediction there is nothing to correct towards
                if (Core.Landing.LandAtTarget && Core.Landing.PredictionReady)
                {
                    double currentError = Vector3d.Distance(Core.Target.GetPositionTargetPosition(), Core.Landing.LandingSite);
                    if (currentError > 1000)
                    {
                        if (!VesselState.ParachuteDeployed && Core.Landing.CanCorrectCourse && !Core.Landing.Entry.TurnDue &&
                            VesselState.DragAcceleration <=
                            0.1) // However if there is already a parachute deployed or drag is high, then do not bother trying to correct the course as we will not have any attitude control anyway.
                        {
                            // worked out here and not taken from Drive, which KSP doesn't call in time warp on rails
                            Vector3d correctionNow = Core.Landing.ComputeCourseCorrection(true);

                            // it can stop the landing
                            if (!Core.Landing.Enabled) return null;

                            if (Core.Landing.IsWorthABurn(correctionNow))
                                return LeaveFor(new CourseCorrection(Core));
                        }
                    }
                    else
                    {
                        Status += "\n" + Localizer.Format("#MechJeb_LandingGuidance_Status2",
                            _courseCorrection.magnitude.ToString("F3")); //"Course correction DV: " +  + " m/s"
                    }
                }

                // If we're already low, skip directly to the Deceleration burn
                if (VesselState.AltitudeASL < Core.Landing.DecelerationEndAltitude() + 5)
                    return LeaveFor(new DecelerationBurn(Core));

                if (Core.Attitude.AttitudeAngleFromTarget() < 1) { _warpReady = true; } // less warp start warp stop jumping

                if (Core.Attitude.AttitudeAngleFromTarget() > 5) { _warpReady = false; } // hopefully

                // in the air and just before it the attitude needs no prediction: a long entry may have none for a while
                if (VesselState.DragAcceleration >= 0.01 || Core.Landing.PredictionReady || Core.Landing.Entry.TurnDue)
                {
                    if (VesselState.DragAcceleration < 0.01)
                    {
                        double decelerationStartTime = Core.Landing.PredictionReady
                            ? Core.Landing.DecelerationStartTime()
                            : Core.Landing.Entry.AtmosphereEntryTime();
                        Vector3d entryPosition = Orbit.WorldPositionAtUT(decelerationStartTime);
                        Vector3d decelerationStartAttitude = Core.Landing.SurfaceRetrogradeAtUT(decelerationStartTime);
                        // turned in vacuum to the attitude it will meet the air with
                        if (Core.Landing.Entry.HoldsRetrograde)
                            Core.Attitude.AttitudeTo(decelerationStartAttitude, AttitudeReference.INERTIAL, Core.Landing);
                        else
                            Core.Landing.EntryAttitudeTo(-decelerationStartAttitude, entryPosition - MainBody.position);
                    }
                    else if (Core.Landing.Entry.HoldsRetrograde || VesselState.ParachuteDeployed)
                    {
                        Core.Attitude.AttitudeTo(Vector3.back, AttitudeReference.SURFACE_VELOCITY, Core.Landing);
                    }
                    else
                    {
                        // the entry attitude until the parachutes open or the deceleration burn starts, as the simulation assumes
                        Core.Landing.EntryAttitudeTo(VesselState.SurfaceVelocity, VesselState.Up);
                    }
                }

                //Warp at a rate no higher than the rate that would have us impacting the ground 10 seconds from now:
                if (_warpReady && Core.Landing.Autowarp && !Core.Landing.NearJettison)
                {
                    // Make sure if we're hovering that we don't go straight into too fast of a warp
                    // (g * 5 is average velocity falling for 10 seconds from a hover)
                    double velocityGuess = Math.Max(Math.Abs(VesselState.SpeedVertical), VesselState.LocalGravity * 5);
                    double heightAboveSite = VesselState.AltitudeASL - Core.Landing.LandingAltitude;
                    Core.Warp.WarpRegularAtRate((float)(heightAboveSite / (10 * velocityGuess)));
                }
                else if (Core.Warp.MechJebWarping)
                {
                    // MechJeb's own warp ends; with Auto-warp off the player may warp by hand
                    Core.Warp.MinimumWarp();
                }

                return this;
            }
        }
    }
}
