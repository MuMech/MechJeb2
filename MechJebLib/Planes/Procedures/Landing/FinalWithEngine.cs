/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     Where the final of a plane with an engine begins and ends, and how fast it is flown.  The plane comes in level, meets the glide
    ///     path and flies down it to the flare.
    /// </summary>
    public sealed class FinalWithEngine
    {
        /// <summary>The plane joins the glide path this high above the runway, after a level flight of some seconds.</summary>
        public const  double JOINING_HEIGHT = 300;
        private const double LEVEL_TIME     = 30;

        /// <summary>The same for a plane that is so near that it would have to fly a detour for the usual final [s].</summary>
        private const double SHORTEST_LEVEL_TIME = 10;

        /// <summary>The speed on the way to the final, over the approach speed.</summary>
        public const double SPEED_BEFORE_FINAL = 1.1;

        /// <summary>The usual touchdown speed, and the speed at the start of the flare for it, over the stall speed.</summary>
        public const double TOUCHDOWN_SPEED = 1.2;
        public const double APPROACH_SPEED  = 1.3;

        /// <summary>Of the search for the speed at which the wings give a wanted lift.</summary>
        private const int STEPS_TO_THE_LIFT = 5;

        private readonly Runway     _runway;
        private readonly GlideTable _table;

        /// <param name="runway"></param>
        /// <param name="table">Filled in and prepared, for the plane as it will land.</param>
        public FinalWithEngine(Runway runway, GlideTable table)
        {
            _runway = runway;
            _table  = table;
        }

        /// <summary>The equivalent airspeed at which the flare begins [m/s].</summary>
        public static double SpeedAtFlareFor(double touchdownSpeed) => APPROACH_SPEED / TOUCHDOWN_SPEED * touchdownSpeed;

        /// <summary>From its start to the end of the glide path [m].</summary>
        /// <param name="glideAngle">[rad]</param>
        /// <param name="speed">True airspeed at its start [m/s].</param>
        public static double Length(double glideAngle, double speed) => JOINING_HEIGHT / Tan(glideAngle) + LEVEL_TIME * speed;

        /// <summary>The same with as little of the level part as there can be [m].</summary>
        public static double ShortestLength(double glideAngle, double speed) => JOINING_HEIGHT / Tan(glideAngle) + SHORTEST_LEVEL_TIME * speed;

        /// <summary>For the paths that lead to it.</summary>
        /// <param name="glideAngle">[rad]</param>
        /// <param name="speed">True airspeed at its start [m/s].</param>
        public static FinalOnASlope OnASlope(double glideAngle, double speed) =>
            new FinalOnASlope
            {
                Length             = Length(glideAngle, speed),
                Slope              = glideAngle,
                Rise               = JOINING_HEIGHT,
                SteepestCorrection = SpeedsWithEngine.SteepestCorrection
            };

        /// <summary>How much the glide path comes nearer to the runway for each metre along it.</summary>
        public double SlopeToTheRunway(double glideAngle) => Tan(glideAngle) + _runway.Slope;

        /// <summary>Where the straight glide path meets the runway: the flare carries the plane from there to the aim [m].</summary>
        /// <param name="glideAngle">[rad]</param>
        /// <param name="aim">From the start of the runway [m].</param>
        /// <param name="speedAtFlare">True airspeed [m/s].</param>
        public double EndOfPath(double glideAngle, double aim, double speedAtFlare) =>
            aim - Flare.ExtraDistance(speedAtFlare, SlopeToTheRunway(glideAngle));

        /// <summary>
        ///     The glide path down to where the flare begins, held at the same speed all the way: a plane that slows down on it has a
        ///     higher <see cref="FinalShape.ApproachSpeed" />.
        /// </summary>
        /// <param name="glideAngle">[rad]</param>
        /// <param name="aim">Where the wheels should touch, from the start of the runway [m].</param>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        /// <param name="stallSpeed">The lowest one at which this touchdown can carry the plane, an equivalent airspeed [m/s].</param>
        /// <param name="flaps">As the table knows them.</param>
        /// <param name="wheels"></param>
        public FinalShape ShapeFor(double glideAngle, double aim, double touchdownSpeed, double stallSpeed, FlapPosition flaps,
            in Undercarriage wheels)
        {
            double ground = _runway.HeightAt(aim);
            double endSpeed = SpeedHeldFor(touchdownSpeed, stallSpeed, ground, flaps);
            double endOfPath = EndOfPath(glideAngle, aim, _table.TrueSpeed(ground, SpeedAtFlareFor(touchdownSpeed)));
            double sink = _table.TrueSpeed(ground, endSpeed) * SlopeToTheRunway(glideAngle);
            double heightOfFlare = Flare.HeightToBegin(sink);
            double along = endOfPath - heightOfFlare / SlopeToTheRunway(glideAngle);
            return new FinalShape
            {
                EndAlong       = along,
                EndHeight      = _runway.SurfaceHeight(along) + wheels.StandingHeight + heightOfFlare,
                Slope          = glideAngle,
                EndSpeed       = endSpeed,
                ApproachSpeed  = endSpeed,
                Deployment     = new Deployment(flaps, false),
                HasEngine      = true,
                TouchdownSpeed = touchdownSpeed,
                StallSpeed     = stallSpeed
            };
        }

        /// <summary>
        ///     A plane that is on this glide path, at its speed, where it begins to slow down for the runway: a landing is predicted from
        ///     there.
        /// </summary>
        public FinalState WhereItBeginsToSlow(in FinalShape final)
        {
            double height = final.EndHeight + SpeedsWithEngine.BEGIN_TO_SLOW;
            double speed = _table.TrueSpeed(height, final.ApproachSpeed);
            return new FinalState
            {
                Along  = final.EndAlong - SpeedsWithEngine.BEGIN_TO_SLOW / Tan(final.Slope),
                Height = height,
                Speed  = speed,
                Sink   = speed * Sin(final.Slope)
            };
        }

        /// <summary>
        ///     The equivalent airspeed at which the plane comes in for a landing [m/s].  The autopilot keeps a reserve over the lowest
        ///     speed, which is that of the touchdown here, and a reserve of lift.  With Mach the wings lift less, so the plane may need
        ///     much more speed for that lift than the stall speed tells.
        /// </summary>
        /// <param name="touchdownSpeed">An equivalent airspeed [m/s].</param>
        /// <param name="stallSpeed">An equivalent airspeed [m/s].</param>
        /// <param name="height">[m]</param>
        /// <param name="flaps">As the table knows them.</param>
        public double SpeedHeldFor(double touchdownSpeed, double stallSpeed, double height, FlapPosition flaps)
        {
            double overStall = touchdownSpeed / stallSpeed;
            double liftNeeded = PathLoops.LiftAtSafeSpeed(overStall);
            GlideTable table = flaps == FlapPosition.OUT ? _table.WithFlaps! : _table;

            // the lift goes nearly with the square of the speed, so a few steps come very near
            double withEnoughLift = touchdownSpeed;
            for (int step = 0; step < STEPS_TO_THE_LIFT; step++)
                withEnoughLift *= Sqrt(liftNeeded / table.HighestLoad(height, withEnoughLift));

            double safe = Max(PathLoops.SPEED_RESERVE * touchdownSpeed, withEnoughLift);
            return Max(SpeedAtFlareFor(touchdownSpeed), safe);
        }
    }
}
