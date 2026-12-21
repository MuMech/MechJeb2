using System;
using KSP.Localization;
using UnityEngine;

namespace MuMech
{
    namespace Landing
    {
        public class KillHorizontalVelocity : AutopilotStep
        {
            public KillHorizontalVelocity(MechJebCore core) : base(core)
            {
            }

            // the horizontal speed falls off with this time constant, as far as the lean allows
            private const double HORIZONTAL_TIME_CONSTANT = 1.0;

            // the least lean (horizontal part of the thrust direction over its vertical part), so the vessel always leans across the
            // last of the horizontal speed and the step ends, and the most: 45°
            private const double MIN_LEAN = 0.2;
            private const double MAX_LEAN = 1.0;

            // at the most lean, the thrust must still hold this many times the gravity vertically
            private const double VERTICAL_MARGIN = 1.2;

            public override AutopilotStep Drive(FlightCtrlState s)
            {
                Vector3d horizontalPointingDirection = Vector3d.Exclude(VesselState.Up, VesselState.Forward).normalized;
                if (Vector3d.Dot(horizontalPointingDirection, VesselState.SurfaceVelocity) > 0)
                {
                    Core.Thrust.RequestActiveThrottle(0.0f);
                    Core.Attitude.AttitudeTo(Vector3.up, AttitudeReference.SURFACE_NORTH, Core.Landing);
                    return new FinalDescent(Core);
                }

                //control thrust to control vertical speed:
                const double DESIRED_SPEED = 0; //hover until horizontal velocity is killed
                double controlledSpeed = Vector3d.Dot(VesselState.SurfaceVelocity, VesselState.Up);
                double speedError = DESIRED_SPEED - controlledSpeed;
                const double SPEED_CORRECTION_TIME_CONSTANT = 1.0;
                double desiredAccel = speedError / SPEED_CORRECTION_TIME_CONSTANT;
                double minAccel = -VesselState.LocalGravity;
                double maxAccel = -VesselState.LocalGravity + Vector3d.Dot(VesselState.Forward, VesselState.Up) * VesselState.MaxThrustAcceleration;
                if (maxAccel - minAccel > 0)
                {
                    Core.Thrust.RequestActiveThrottle(Mathf.Clamp((float)((desiredAccel - minAccel) / (maxAccel - minAccel)), 0.0f, 1.0f));
                }
                else
                {
                    Core.Thrust.RequestActiveThrottle(0.0f);
                }

                // lean against the horizontal velocity, enough to kill it in about HORIZONTAL_TIME_CONSTANT while the throttle holds the
                // vertical speed (a vertical thrust of about the gravity), so the vessel doesn't hover for long, losing Δv to gravity
                double horizontalSpeed = VesselState.SpeedSurfaceHorizontal;
                Vector3d leanDirection = horizontalSpeed > 1e-3 ? -VesselState.HorizontalSurface : horizontalPointingDirection;
                double gravity = VesselState.LocalGravity;
                double maxLean = MAX_LEAN;
                if (VesselState.MaxThrustAcceleration > 0)
                {
                    // the lean whose vertical thrust is VERTICAL_MARGIN times the gravity, on a vessel that can't hold it at 45°
                    double cosLean = Math.Min(1, VERTICAL_MARGIN * gravity / VesselState.MaxThrustAcceleration);
                    maxLean = Math.Min(MAX_LEAN, Math.Sqrt(1 - cosLean * cosLean) / cosLean);
                }

                double lean = gravity > 0 ? horizontalSpeed / (HORIZONTAL_TIME_CONSTANT * gravity) : MIN_LEAN;
                lean = Math.Min(Math.Max(lean, MIN_LEAN), maxLean);
                Vector3d desiredThrustVector = (VesselState.Up + lean * leanDirection).normalized;

                Core.Attitude.AttitudeTo(desiredThrustVector, AttitudeReference.INERTIAL, Core.Landing);

                Status = Localizer.Format("#MechJeb_LandingGuidance_Status10"); //"Killing horizontal velocity before final descent"
                Detail = Localizer.Format("#MechJeb_NewUI_LandingStoppingDrift", VesselState.SpeedSurfaceHorizontal.ToString("F1")); //Stopping the sideways drift, <<1>> m/s

                return this;
            }
        }
    }
}
