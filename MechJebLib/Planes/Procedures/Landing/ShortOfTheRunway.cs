/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     For a plane that doesn't get to the runway.  High up it flies towards it as far as it can, and near the ground straight on,
    ///     down to the ground below.  One whose engine died low on its final has too little speed for that pull-out, and dives for it.
    /// </summary>
    public sealed class ShortOfTheRunway : ILandingPhase
    {
        /// <summary>Lower than this it flies straight on, and no other path is planned [m].</summary>
        public const double STRAIGHT_ON_HEIGHT = 300;

        /// <summary>The speed of a plane whose engine died on the final, over the approach speed: the pull-out takes some of it.</summary>
        private const double SPEED_WITHOUT_ENGINE = 1.4;

        /// <summary>
        ///     When the engine dies the nose goes down at once, to a dive that gains this much speed [g].  Every second in which it
        ///     stays up costs speed that the pull-out needs.
        /// </summary>
        private const double SPEEDING_UP_WITHOUT_ENGINE = 0.25;

        /// <summary>The lowest load factor on the way to that dive.  Near the ground it is gentler: the nose must come up again in time.</summary>
        private const double PUSH_LOAD             = 0.3;
        private const double PUSH_LOAD_NEAR_GROUND = 0.8;

        /// <summary>Between these heights of the wheels it goes from one to the other [m].</summary>
        private const double GENTLEST_PUSH_HEIGHT = 20;
        private const double FULL_PUSH_HEIGHT     = 80;

        /// <summary>From here on the speed loop flies the dive [rad].</summary>
        private static readonly double _nearTheDive = Deg2Rad(1);

        private readonly GlideTable       _table;
        private readonly EndOfTheGlide    _end;
        private readonly SpeedsWithEngine _speeds;
        private readonly GlideSpeedHold   _speedHold;

        public ShortOfTheRunway(GlideTable table, EndOfTheGlide end, SpeedsWithEngine speeds, GlideSpeedHold speedHold)
        {
            _table     = table;
            _end       = end;
            _speeds    = speeds;
            _speedHold = speedHold;
        }

        public void Start(in PlaneState state, LandingContext landing) { }

        public LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            landing.Configuration.Airbrakes = 0;
            if (landing.UsesTheEngine)
                FlyOnAllTheThrust(state, ref targets);
            else
                _speedHold.GoTo(state, flight, _table.BestSpeed(state.Height), ref targets);

            if (state.WheelHeight > STRAIGHT_ON_HEIGHT)
            {
                landing.FlyTowardsTheRunway(state, ref targets);
            }
            else
            {
                targets.Lateral = LateralMode.BANK;
                targets.Bank    = 0;
                _end.PutTheFlapsOut(state, landing.Autopilot);
            }

            return landing.PlanThePullOutOverTheGround(state, flight) ? LandingPhase.FLARE : LandingPhase.SHORT;
        }

        /// <summary>
        ///     With an engine that is too weak to stay level the plane still gets further than in a glide.  A propeller pulls harder when
        ///     the plane is slow, and lower down it may be strong enough to count on.
        /// </summary>
        private void FlyOnAllTheThrust(in PlaneState state, ref GuidanceTargets targets)
        {
            targets.Vertical  = VerticalMode.SPEED;
            targets.SpeedMode = SpeedMode.TRUE;
            targets.Speed     = _speeds.TrueSpeedBeforeTheFinal(state);
            targets.Throttle  = 1;
        }

        /// <summary>For an engine that died on the final or in the climb after the takeoff: the speed for the pull-out comes from the height that is left.</summary>
        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="wheelHeight">Over the ground where the plane will touch down [m].</param>
        /// <param name="approachSpeed">An equivalent airspeed [m/s].</param>
        /// <param name="targets">With an equivalent airspeed as the speed that is held.</param>
        public static void DiveForSpeed(in PlaneState state, in FlightAngles flight, double wheelHeight, double approachSpeed,
            ref GuidanceTargets targets)
        {
            targets.Vertical = VerticalMode.SPEED;
            targets.Speed    = SPEED_WITHOUT_ENGINE * approachSpeed;

            double dive = SafeAsin(flight.Excess - SPEEDING_UP_WITHOUT_ENGINE);
            double aboveTheDive = flight.ClimbAngle - dive;
            if (aboveTheDive < _nearTheDive)
                return;

            double shareOfFullPush = Clamp01((wheelHeight - GENTLEST_PUSH_HEIGHT) / (FULL_PUSH_HEIGHT - GENTLEST_PUSH_HEIGHT));
            double lowestLoad = Lerp(PUSH_LOAD_NEAR_GROUND, PUSH_LOAD, shareOfFullPush);

            // the load that turns the path down to the dive in one second
            double loadToTheDive = 1 - flight.Speed * aboveTheDive / state.Gravity;
            targets.Vertical   = VerticalMode.LOAD_FACTOR;
            targets.LoadFactor = Max(loadToTheDive, lowestLoad);
        }
    }
}
