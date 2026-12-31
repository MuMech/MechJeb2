/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>What the phases of a landing share.  The landing keeps it up to date, before each physics step of a phase.</summary>
    public sealed class LandingContext
    {
        /// <summary>A plane beside the middle line flies or rolls towards it as if to reach it in this time [s].</summary>
        private const double CLOSING_TIME = 10;

        public readonly Runway Runway;

        /// <summary>For the plane as it will land.</summary>
        public readonly GlideTable Table;

        public readonly OverTheRunway Ground;

        /// <summary>Gear, brakes and the like.</summary>
        public PlaneConfiguration Configuration;

        /// <param name="runway"></param>
        /// <param name="table">Filled in, for the plane as it will land.</param>
        public LandingContext(Runway runway, GlideTable table)
        {
            Runway = runway;
            Table  = table;
            Ground = new OverTheRunway(runway);
        }

        /// <summary>The one of this step.</summary>
        public PlaneAutopilot Autopilot { get; set; } = null!;

        /// <summary>How far the plane may bank with an engine: the limit of the holds, which a glide doesn't keep [rad].</summary>
        public double BankOfTheHolds { get; set; }

        /// <summary>The way to the runway that is flown.  While there is none the plane would touch down where it gets to.</summary>
        public LandingPlan? Plan { get; set; }

        /// <summary>There is no plan because the plane has more height than any way can use up: it has one lower down.</summary>
        public bool IsTooHigh { get; set; }

        /// <summary>How the landing will end, by the last look at it: that of the plan, or the one from where the plane was at a gate.</summary>
        public TouchdownPrediction Present { get; set; }

        /// <summary>Of the plane on the <see cref="RunwayMap" />.</summary>
        public MapPoint Place { get; set; }

        /// <summary>[m]</summary>
        public double PlanetRadius { get; set; }

        /// <summary>An equivalent airspeed [m/s].</summary>
        public double TouchdownSpeed { get; set; }

        /// <summary>Where the wheels should touch, from the start of the runway [m].</summary>
        public double Aim { get; set; }

        /// <summary>From 0, the runway is long enough for the usual touchdown speed, to 1, it needs the slowest one.</summary>
        public double Shortage { get; set; }

        /// <summary>The next plan is one with an engine: the landing may use it, and it is strong enough to get to the runway.</summary>
        public bool CountsOnTheEngine { get; set; }

        /// <summary>The landing can count on the engine.  Without one the plane sinks fast and has little lift to spare.</summary>
        public bool HasEngine { get; set; }

        /// <summary>
        ///     The engine works and the landing uses it, even one that is too weak to count on.  A glide leaves the throttle alone, also
        ///     with an engine that works.
        /// </summary>
        public bool UsesTheEngine { get; set; }

        /// <summary>
        ///     The flare is for the runway, and not for the ground below: the plane is over it, or on its way to a touchdown there.  It
        ///     isn't beside the runway or past its end, and a plane that may fall short isn't before its start.
        /// </summary>
        public bool ReachesTheRunway { get; set; }

        /// <summary>How hard the plane plans to pull out of its glide without an engine, from <see cref="Flare.PullOut" /> [m/s²].</summary>
        public double PullOut { get; set; }

        /// <summary>The measured loss of the glide over the one of the table.</summary>
        public double LossFactor { get; set; } = 1;

        /// <summary>
        ///     The table for the plane as it is now.  With only some of the flaps out it is the one without them: measured against the
        ///     other, the plane would seem to lose less than the table says.
        /// </summary>
        public GlideTable TableNow
        {
            get
            {
                bool allFlapsAreOut = Autopilot.Flaps.Position == FlapPosition.OUT;
                return Table.WithFlaps != null && allFlapsAreOut ? Table.WithFlaps : Table;
            }
        }

        /// <summary>Of the wheels over the ground that the flare is for [m].</summary>
        public double WheelHeight(in PlaneState state) => Ground.WheelHeight(state, Autopilot.Undercarriage, ReachesTheRunway);

        /// <summary>How fast that ground comes up below the plane [m/s].</summary>
        public double GroundRise(in PlaneState state) => Ground.GroundRise(state, ReachesTheRunway);

        /// <summary>The touchdown speed as a true airspeed [m/s].</summary>
        public double TrueTouchdownSpeed(in PlaneState state) => TouchdownSpeed * Sqrt(AirState.REFERENCE_DENSITY / state.Density);

        /// <summary>
        ///     For a plane that is in the air again after a rollout.  With the thrust turned round the engine can't hold a speed, and the
        ///     wheels would touch down with their brakes on.
        /// </summary>
        public void TakeBackReverseThrustAndWheelBrakes()
        {
            Configuration.ReverseThrust   = false;
            Configuration.WheelBrakes     = 0;
            Configuration.NoseWheelBrakes = 0;
        }

        /// <summary>
        ///     How hard a plane without the engine pulls out of its glide, to stop its sink above the ground: that goes to
        ///     <see cref="PullOut" />.
        /// </summary>
        /// <param name="wheelHeight">Over the ground that the flare is for [m].</param>
        /// <param name="sink">Towards that ground [m/s].</param>
        /// <returns>True when it has to begin now.</returns>
        public bool PlanThePullOut(in PlaneState state, in FlightAngles flight, double wheelHeight, double sink) =>
            PlanThePullOutWith(Autopilot.Model.HighestLoad, state, flight, wheelHeight, sink);

        /// <summary>A steep dive has to end soon: the airbrakes have to shut, and then the plane has to pull out.</summary>
        public static bool EndsItsDive(in PlaneState state)
        {
            // Until the ground at the present sink.  From 90 m/s the hardest pull-out needs the height of 8 seconds, and one half as hard
            // that of 15 [s].
            const double TIME_TO_END_A_DIVE = 15;
            return state.WheelHeight < TIME_TO_END_A_DIVE * state.Velocity.z;
        }

        /// <summary>
        ///     The same over the ground right below, for a plane that may come down fast.  One that is slower than it glides will have the
        ///     lift of its glide speed when it is low, and it would only stall if it pulled out high up with what it has now.
        /// </summary>
        public bool PlanThePullOutOverTheGround(in PlaneState state, in FlightAngles flight)
        {
            double sink = state.Velocity.z;
            double highestLoad = Autopilot.Model.HighestLoad;
            if (state.WheelHeight < ShortOfTheRunway.STRAIGHT_ON_HEIGHT)
                return PlanThePullOutWith(highestLoad, state, flight, state.WheelHeight, sink);

            // high up the thin air makes it look as if the pull-out took kilometres
            if (!EndsItsDive(state))
                return false;

            double speed = Table.EquivalentSpeed(state.Height, flight.Speed);
            double glideSpeedOverSpeed = Max(Table.GlideSpeed(state.Height) / speed, 1);
            double loadWhenGliding = highestLoad * glideSpeedOverSpeed * glideSpeedOverSpeed;
            return PlanThePullOutWith(loadWhenGliding, state, flight, state.WheelHeight, sink);
        }

        private bool PlanThePullOutWith(double highestLoad, in PlaneState state, in FlightAngles flight, double wheelHeight, double sink)
        {
            PullOut = Flare.PullOut(highestLoad, state.Gravity);
            return Flare.MustPullOut(state, flight, wheelHeight, sink, PullOut);
        }

        /// <summary>
        ///     Whether the flare has to begin now.  One without an engine to count on is the pull-out of a glide, see
        ///     <see cref="HasEngine" />.  That is planned with an engine too: it can die in the flare.
        /// </summary>
        /// <returns>True when it has to.</returns>
        public bool PlanTheFlare(in PlaneState state, in FlightAngles flight)
        {
            double sink = GroundRise(state) + state.Velocity.z;
            double wheelHeight = WheelHeight(state);
            bool mustPullOut = PlanThePullOut(state, flight, wheelHeight, sink);
            return HasEngine ? sink > Flare.AllowedSink(wheelHeight, sink) : mustPullOut;
        }

        /// <summary>Towards the runway, for a plane without a plan.</summary>
        public void FlyTowardsTheRunway(in PlaneState state, ref GuidanceTargets targets)
        {
            targets.Lateral    = LateralMode.COURSE;
            targets.Course     = CourseFromNorth(state, Atan2(-Place.Y, -Place.X));
            targets.CourseRate = 0;
        }

        /// <summary>Along the path of the plan, and towards it for a plane beside it.</summary>
        public void FollowThePlan(in PlaneState state, in FlightAngles flight, ref GuidanceTargets targets)
        {
            GlidePath path = Plan!.Path;
            path.Follow(Place.X, Place.Y);
            double groundSpeed = flight.Speed * Cos(flight.ClimbAngle);
            double towardsThePath = Atan(path.CrossTrack / (groundSpeed * CLOSING_TIME));
            targets.Lateral    = LateralMode.COURSE;
            targets.Course     = CourseFromNorth(state, path.CourseHere - towardsThePath);
            targets.CourseRate = groundSpeed * path.CurvatureAhead(groundSpeed * Autopilot.TurnLead);
        }

        /// <summary>The course from the north for one on the map.</summary>
        public double CourseFromNorth(in PlaneState state, double courseOnTheMap)
        {
            double present = Atan2(state.Velocity.y, state.Velocity.x);
            return present + ClampPi(courseOnTheMap - Place.Course);
        }

        /// <summary>Along the runway, and towards its middle line for a plane beside it.</summary>
        public void SteerForTheMiddleLine(in PlaneState state, in FlightAngles flight, ref GuidanceTargets targets)
        {
            double groundSpeed = Max(flight.Speed, 1);
            double towardsTheLine = Atan(Runway.Across(state.Place) / (groundSpeed * CLOSING_TIME));
            targets.Lateral    = LateralMode.COURSE;
            targets.Course     = Runway.Course(state.Place) - towardsTheLine;
            targets.CourseRate = 0;
        }
    }
}
