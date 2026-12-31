/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     The last seconds before the wheels touch.  The sink allowed goes down with the height of the lowest wheel, until the
    ///     sink of the touchdown is left.
    /// </summary>
    public static class Flare
    {
        /// <summary>The sink at the touchdown [m/s].</summary>
        public const double TOUCHDOWN_SINK = 0.7;

        /// <summary>The height goes down by e in this time [s].</summary>
        private const double TIME = 2.5;

        /// <summary>The same without an engine: a plane with much drag has no speed for a long flare.</summary>
        private const double TIME_WITHOUT_ENGINE = 1.5;

        /// <summary>How long the plane floats on after the time that the law alone gives [s].</summary>
        private const double FLOATING = 1;

        private const double SINK_GAIN = 1.5;

        /// <summary>
        ///     The share of the planned change of the sink that a plane without an engine pulls for in advance.  With all of it, the
        ///     pull is the same for one that no longer sinks, and it stays level above the runway.
        /// </summary>
        private const double SHARE_IN_ADVANCE = 0.7;

        /// <summary>The lift follows late.  Without this the plane levels off too high and drops the rest [s].</summary>
        private const double LIFT_LAG = 0.5;

        /// <summary>The law looks at the height it will have this much later, because the lift follows late [s].</summary>
        private const double LOOK_AHEAD = 0.5;

        /// <summary>How hard a plane without an engine pulls out of its glide, at most [g].</summary>
        private const double HARDEST_PULL_OUT = 0.7;

        /// <summary>The share of the lift it has to spare that it plans to use for that.  It loses speed, and lift, on the way.</summary>
        private const double PULL_OUT_SHARE = 0.5;

        /// <summary>The time in which the lift gets from what it is to that of the pull-out [s].</summary>
        private const double TIME_TO_PULL = 1.5;

        /// <summary>The sink towards the ground that is allowed now [m/s].</summary>
        /// <param name="wheelHeight">[m]</param>
        /// <param name="sink">The present one [m/s].</param>
        public static double AllowedSink(double wheelHeight, double sink) => TOUCHDOWN_SINK + HeightSoon(wheelHeight, sink) / TIME;

        /// <summary>The height of the wheels at which a sink is the allowed one: there the flare begins [m].</summary>
        /// <param name="sink">Towards the runway [m/s].</param>
        public static double HeightToBegin(double sink)
        {
            double heightSoon = Max(TIME * (sink - TOUCHDOWN_SINK), 0);
            return heightSoon + LOOK_AHEAD * sink;
        }

        /// <summary>
        ///     The same for a plane without an engine.  It comes down steeply and slows down fast once level, so it pulls out late
        ///     and hard, and only the last metres are flown gently.
        /// </summary>
        /// <param name="wheelHeight">[m]</param>
        /// <param name="sink">The present one [m/s].</param>
        /// <param name="pullOut">From <see cref="PullOut" />.</param>
        public static double AllowedSinkWithoutEngine(double wheelHeight, double sink, double pullOut)
        {
            double heightSoon = HeightSoon(wheelHeight, sink);
            double lastSink = SinkAfterPullOut(pullOut);
            double pullOutEnds = TIME_WITHOUT_ENGINE * (lastSink - TOUCHDOWN_SINK);
            if (heightSoon <= pullOutEnds)
                return TOUCHDOWN_SINK + heightSoon / TIME_WITHOUT_ENGINE;
            return Sqrt(lastSink * lastSink + 2 * pullOut * (heightSoon - pullOutEnds));
        }

        /// <summary>How hard a plane can plan to pull out of its glide [m/s²].</summary>
        /// <param name="highestLoad">The load factor it can have now.</param>
        /// <param name="gravity"></param>
        public static double PullOut(double highestLoad, double gravity)
        {
            const double LEAST = 0.05;
            return gravity * Clamp(PULL_OUT_SHARE * (highestLoad - 1), LEAST, HARDEST_PULL_OUT);
        }

        /// <summary>It is time to pull out: the sink and the height at which the lift will be there are taken into account.</summary>
        public static bool MustPullOut(in PlaneState state, in FlightAngles flight, double wheelHeight, double sink, double pullOut)
        {
            double fallingFaster = state.Gravity * (Cos(flight.ClimbAngle) - flight.LoadFactor);
            double sinkThen = sink + 0.5 * TIME_TO_PULL * Max(fallingFaster, 0);
            double heightThen = wheelHeight - TIME_TO_PULL * sinkThen;
            return sinkThen > AllowedSinkWithoutEngine(heightThen, 0, pullOut);
        }

        private static double HeightSoon(double wheelHeight, double sink) => Max(wheelHeight - LOOK_AHEAD * sink, 0);

        /// <summary>
        ///     The sink at which the pull-out goes over to the last part of the flare: the one where both need the same pull [m/s].
        /// </summary>
        private static double SinkAfterPullOut(double pullOut) => Max(pullOut * TIME_WITHOUT_ENGINE, TOUCHDOWN_SINK);

        /// <summary>The load factor that brings the sink to the allowed one.</summary>
        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="wheelHeight">Over the ground where the plane will touch down [m].</param>
        /// <param name="groundRise">How fast the ground below comes up while the plane flies over it [m/s].</param>
        public static double LoadFactor(in PlaneState state, in FlightAngles flight, double wheelHeight, double groundRise)
        {
            double sink = groundRise + state.Velocity.z;
            double allowed = AllowedSink(wheelHeight, sink);
            return LoadFactorFor(state, flight, groundRise - allowed, allowed / TIME);
        }

        public static double LoadFactorWithoutEngine(in PlaneState state, in FlightAngles flight, double wheelHeight, double groundRise,
            double pullOut)
        {
            double sink = groundRise + state.Velocity.z;
            double allowed = AllowedSinkWithoutEngine(wheelHeight, sink, pullOut);
            bool pullsOut = allowed > SinkAfterPullOut(pullOut);
            double wantedChange = pullsOut ? pullOut : SHARE_IN_ADVANCE * allowed / TIME_WITHOUT_ENGINE;
            return LoadFactorFor(state, flight, groundRise - allowed, wantedChange);
        }

        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="wantedClimbRate">[m/s]</param>
        /// <param name="wantedChange">How fast that climb rate itself changes [m/s²].</param>
        private static double LoadFactorFor(in PlaneState state, in FlightAngles flight, double wantedClimbRate, double wantedChange)
        {
            double climbRate = -state.Velocity.z;
            double cosClimb = Cos(flight.ClimbAngle);
            double present = state.Gravity * cosClimb * (flight.LoadFactor * Cos(flight.Bank) - cosClimb);
            double toTheRate = SINK_GAIN * (wantedClimbRate - climbRate);
            double damping = SINK_GAIN * LIFT_LAG * (wantedChange - present);
            double acceleration = wantedChange + toTheRate + damping;
            return (cosClimb + acceleration / (state.Gravity * cosClimb)) / Cos(flight.Bank);
        }

        /// <summary>How much farther than a straight path the plane flies in the flare [m].</summary>
        /// <param name="groundSpeed">[m/s]</param>
        /// <param name="glideSlope">How much the path comes nearer to the runway for each metre along it.</param>
        public static double ExtraDistance(double groundSpeed, double glideSlope)
        {
            double sinkBefore = groundSpeed * glideSlope;
            double startHeight = TIME * (sinkBefore - TOUCHDOWN_SINK);
            if (startHeight <= 0)
                return 0;

            double seconds = TIME * Log(sinkBefore / TOUCHDOWN_SINK) + FLOATING;
            return groundSpeed * seconds - startHeight / glideSlope;
        }
    }
}
