/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Procedures
{
    /// <summary>From the touchdown to a stop on the middle line.  A plane that bounces flares again.</summary>
    public sealed class StopOnTheRunway : ILandingPhase
    {
        /// <summary>Of the wheels, in a bounce that needs another flare [m].</summary>
        public const double BOUNCE_HEIGHT = 1;

        private readonly Touchdown _touchdown;

        private Rollout _rollout = new Rollout();

        public StopOnTheRunway(Touchdown touchdown) => _touchdown = touchdown;

        /// <summary>After a bounce the brakes are off again, and nothing is measured yet.</summary>
        public void Start(in PlaneState state, LandingContext landing) => _rollout = new Rollout();

        public LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            // the height over the ground alone can be wrong for a step, while the wheels roll
            bool hasBounced = landing.WheelHeight(state) > BOUNCE_HEIGHT && !state.WheelsTouch;
            if (hasBounced && !_rollout.HasStopped)
                return _touchdown.Fly(state, flight, landing, ref targets);

            // beside the runway it rolls straight on
            targets.Lateral    = LateralMode.COURSE;
            targets.Course     = flight.Course;
            targets.CourseRate = 0;
            if (landing.ReachesTheRunway)
                landing.SteerForTheMiddleLine(state, flight, ref targets);

            Undercarriage wheels = landing.Autopilot.Undercarriage;
            double shortestStop = Rollout.LengthWithBrakes(flight.Speed, state.Height, landing.Runway.Slope, landing.TableNow, wheels);
            _rollout.Update(state, LengthLeft(state, landing), shortestStop, wheels, ref targets, ref landing.Configuration);
            return _rollout.HasStopped ? LandingPhase.LANDED : LandingPhase.ROLLOUT;
        }

        /// <summary>
        ///     To the end of the runway [m], below 0 past it.  Beside the runway the plane brakes as if it had all of it.
        /// </summary>
        private static double LengthLeft(in PlaneState state, LandingContext landing)
        {
            Runway runway = landing.Runway;
            double left = runway.Length - runway.Along(state.Place);
            bool isPastTheEnd = left < 0;
            return landing.ReachesTheRunway || isPastTheEnd ? left : runway.Length;
        }
    }
}
