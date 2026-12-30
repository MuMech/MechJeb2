using System;
using KSP.Localization;
using UnityEngine;

// FIXME: use a maneuver node

namespace MuMech
{
    namespace Landing
    {
        public class DeorbitBurn : AutopilotStep
        {
            private bool _deorbitBurnTriggered;

            // the burn starts once off (how many degrees the target is past where the new orbit lands) falls below this
            private const double OFF_TRIGGER = 0.5;
            private const double WARP_MARGIN = 10;

            // How far along the ground track the vessel flies in the air past where its vacuum orbit reaches the ground, or its periapsis
            // above it, in degrees: from a simulation of the orbit a burn made now would give, every GLIDE_INTERVAL seconds. A steep
            // entry falls a few degrees past; a shallow one glides tens of degrees.
            private const double GLIDE_INTERVAL = 20;

            // in seconds, after a simulation that couldn't start or gave no answer
            private const double GLIDE_RETRY = 1;
            private double _glide;
            private bool _glideKnown;
            private bool _glideRunning; // its simulation is on its way
            private double _nextGlideUT = double.NegativeInfinity;

            public DeorbitBurn(MechJebCore core) : base(core)
            {
            }

            public override AutopilotStep Drive(FlightCtrlState s)
            {
                if (_deorbitBurnTriggered && Core.Attitude.AttitudeAngleFromTarget() < 5)
                    Core.Thrust.TargetThrottle = 1.0F;
                else
                    Core.Thrust.ThrustOff();

                return this;
            }

            public override AutopilotStep OnFixedUpdate()
            {
                //if we don't want to deorbit but we're already on a reentry trajectory, we can't wait until the ideal point
                //in the orbit to deorbt; we already have deorbited. ApA is negative on a hyperbola: it has deorbited once its
                //periapsis is in the atmosphere, or under the ground on an airless body.
                if (Orbit.eccentricity < 1 ? Orbit.ApA < MainBody.RealMaxAtmosphereAltitude() : Orbit.PeA < MainBody.RealMaxAtmosphereAltitude())
                {
                    Core.Thrust.ThrustOff();
                    return new CourseCorrection(Core);
                }

                //We aim for a trajectory that
                // a) has the same vertical speed as our current trajectory
                // b) has a horizontal speed that will give it the entry periapsis (by default -10% of the body's radius)
                // c) has a heading that points toward where the target will be at the end of free-fall, accounting for planetary rotation
                Vector3d horizontalDV =
                    OrbitalManeuverCalculator.DeltaVToChangePeriapsis(Orbit, VesselState.Time,
                        Core.Landing.EntryPeriapsisRadius()); //Imagine we are going to deorbit now. Find the burn that would lower our periapsis to the entry periapsis
                Orbit forwardDeorbitTrajectory = Orbit.PerturbedOrbit(VesselState.Time, horizontalDV); //Compute the orbit that would put us on
                //Find how long that orbit would take to impact the ground; a periapsis above the ground (a shallow entry) never reaches it,
                //and the drag brings the vessel down near the periapsis
                double freefallTime = forwardDeorbitTrajectory.NextTimeOfRadiusOrPeriapsis(VesselState.Time, MainBody.Radius) - VesselState.Time;
                Quaternion freefallPlanetRotation =
                    MainBody.RotationOver(freefallTime); //Construct a quaternion representing the rotation of the planet during that time
                Vector3d
                    freefallEndTargetRadialVector =
                        freefallPlanetRotation *
                        Core.Landing.TargetAtSeaLevel; //Use this quaternion to find what the vector from the planet center to the target will be when we hit the ground
                Vector3d freefallEndTargetPosition =
                    MainBody.position + freefallEndTargetRadialVector; //Then find the actual position of the target at that time
                Vector3d freefallEndHorizontalToTarget =
                    Vector3d.Exclude(VesselState.Up, freefallEndTargetPosition - VesselState.CoM)
                       .normalized; //Find a horizontal unit vector that points toward where the target will be when we hit the ground
                var currentHorizontalVelocity = Vector3d.Exclude(VesselState.Up, VesselState.OrbitalVelocity); //Find our current horizontal velocity
                double finalHorizontalSpeed =
                    (currentHorizontalVelocity + horizontalDV).magnitude; //Find the desired horizontal speed after the deorbit burn

                //Compute the angle between the location of the target at the end of freefall and the normal to our orbit:
                Vector3d currentRadialVector = VesselState.CoM - MainBody.position;
                double targetAngleToOrbitNormal = Vector3d.Angle(Orbit.OrbitNormal(), freefallEndTargetRadialVector);
                targetAngleToOrbitNormal = Math.Min(targetAngleToOrbitNormal, 180 - targetAngleToOrbitNormal);

                //How far the new orbit carries the vessel (to the ground, or to the periapsis when that is above it: a shallow entry) and
                //how far ahead the target is, along the orbit
                Vector3d freefallEndRadialVector = forwardDeorbitTrajectory.WorldPositionAtUT(VesselState.Time + freefallTime) - MainBody.position;
                double travel = AngleAlongOrbit(currentRadialVector, freefallEndRadialVector, currentHorizontalVelocity);
                double ahead = AngleAlongOrbit(currentRadialVector, freefallEndTargetRadialVector, currentHorizontalVelocity);
                if (!_glideRunning && VesselState.Time >= _nextGlideUT)
                    StartGlide(forwardDeorbitTrajectory, freefallTime);
                double off = ((ahead - travel - _glide) % 360 + 540) % 360 - 180;

                //Within 30 degrees of the antipode the horizontal direction to the target has almost no length and can point sideways:
                //steering along it changes the plane by tens of degrees. Keep the orbit's plane there; course correction takes the rest.
                bool nearAntipode = ahead > 150 && ahead < 210;
                Vector3d heading = nearAntipode ? currentHorizontalVelocity.normalized : freefallEndHorizontalToTarget;
                Vector3d finalHorizontalVelocity = finalHorizontalSpeed * heading; //The desired velocity after the deorbit burn

                double planeChangeAngle =
                    Vector3d.Angle(currentHorizontalVelocity, heading); //The plane change required to get onto the deorbit trajectory, in degrees

                //If the target is basically almost normal to our orbit, it doesn't matter when we deorbit; might as well do it now
                //Otherwise, wait until the target is as far ahead as the new orbit carries the vessel. The steep default entry hits the
                //ground about a quarter of an orbit after the burn. off only falls as the vessel flies on, so the burn starts when it
                //reaches 0; up to 15 degrees past it (an engage just after) the burn starts at once.

                // the window waits for the first estimate of the glide
                if (targetAngleToOrbitNormal < 10 || (_glideKnown && off < OFF_TRIGGER && off > -15 && planeChangeAngle < 90))
                {
                    _deorbitBurnTriggered = true;
                }

                if (_deorbitBurnTriggered)
                {
                    if (!MuUtils.PhysicsRunning()) { Core.Warp.MinimumWarp(); } //get out of warp

                    Vector3d deltaV = finalHorizontalVelocity - currentHorizontalVelocity;
                    Core.Attitude.AttitudeTo(deltaV.normalized, AttitudeReference.INERTIAL, Core.Landing);

                    if (deltaV.magnitude < 2.0)
                    {
                        return new CourseCorrection(Core);
                    }

                    Status = Localizer.Format("#MechJeb_LandingGuidance_Status7"); //"Doing high deorbit burn"
                }
                else
                {
                    Core.Attitude.AttitudeTo(Vector3d.back, AttitudeReference.ORBIT, Core.Landing);
                    if (Core.Landing.Autowarp) WarpToBurn(off);

                    Status = Localizer.Format("#MechJeb_LandingGuidance_Status8"); //"Moving to high deorbit burn point"
                }

                return this;
            }

            // Warps to the time off falls to OFF_TRIGGER and is out of warp WARP_MARGIN seconds before it: a rate warp ran past the
            // trigger by degrees while it slowed down. off falls at the orbit's angular speed less the body's rotation.
            private void WarpToBurn(double off)
            {
                // a second at the rate below is a tenth of an orbit: the burn's window can go by before the glide is known
                if (!_glideKnown)
                {
                    if (!MuUtils.PhysicsRunning())
                        Core.Warp.MinimumWarp();
                    return;
                }

                double offRate = 360 / Orbit.period - (MainBody.rotates ? 360 / MainBody.rotationPeriod : 0);
                if (offRate <= 0)
                {
                    Core.Warp.WarpRegularAtRate((float)(Orbit.period / 10));
                    return;
                }

                double timeToBurn = ((off - OFF_TRIGGER) % 360 + 360) % 360 / offRate;
                if (timeToBurn > WARP_MARGIN)
                    Core.Warp.AutopilotWarpToUT(VesselState.Time + timeToBurn - WARP_MARGIN);
                else if (!MuUtils.PhysicsRunning())
                    Core.Warp.MinimumWarp();
            }

            private void StartGlide(Orbit forwardDeorbitTrajectory, double freefallTime)
            {
                // where the orbit leaves vacuum flight (the ground or the periapsis), fixed to the surface at that time
                Vector3d vacuumEnd = forwardDeorbitTrajectory.WorldPositionAtUT(VesselState.Time + freefallTime);
                double bodyRotation = MainBody.rotates ? 360 * freefallTime / MainBody.rotationPeriod : 0;
                double fromLatitude = MainBody.GetLatitude(vacuumEnd);
                double fromLongitude = MainBody.GetLongitude(vacuumEnd) - bodyRotation;

                _glideRunning = Core.Landing.Predictor.Simulate(forwardDeorbitTrajectory, Core.Landing.EntryAttitude,
                    result => RecordGlide(result, fromLatitude, fromLongitude));
                _nextGlideUT = VesselState.Time + (_glideRunning ? GLIDE_INTERVAL : GLIDE_RETRY);
            }

            // The glide is the angle along the track from the end of the vacuum flight to where the simulation landed. On the main thread;
            // null when the simulation gave no answer.
            private void RecordGlide(ReentrySimulation.Result result, double fromLatitude, double fromLongitude)
            {
                _glideRunning = false;
                if (result == null)
                {
                    _nextGlideUT = VesselState.Time + GLIDE_RETRY;
                    return;
                }

                // a run that doesn't land (no reentry, timed out) leaves the last glide, 0 at first
                _glideKnown = true;
                if (result.Outcome != ReentrySimulation.Outcome.LANDED)
                    return;

                Vector3d from = MainBody.GetWorldSurfacePosition(fromLatitude, fromLongitude, 0) - MainBody.position;
                Vector3d to = MainBody.GetWorldSurfacePosition(result.EndPosition.Latitude, result.EndPosition.Longitude, 0) - MainBody.position;
                Vector3d trackNormal = Vector3d.Cross(VesselState.OrbitalPosition, VesselState.OrbitalVelocity);
                _glide = SignedAngle(from, to, trackNormal);
            }

            // the angle from one radial vector to another in the direction of travel, 0 to 360 degrees
            private static double AngleAlongOrbit(Vector3d from, Vector3d to, Vector3d velocity)
            {
                double angle = SignedAngle(from, to, Vector3d.Cross(from, velocity));
                return angle < 0 ? angle + 360 : angle;
            }

            // the angle from one vector to another about a normal, -180 to 180 degrees
            private static double SignedAngle(Vector3d from, Vector3d to, Vector3d normal) =>
                Math.Atan2(Vector3d.Dot(Vector3d.Cross(from.normalized, to.normalized), normal.normalized),
                    Vector3d.Dot(from.normalized, to.normalized)) * UtilMath.Rad2Deg;
        }
    }
}
