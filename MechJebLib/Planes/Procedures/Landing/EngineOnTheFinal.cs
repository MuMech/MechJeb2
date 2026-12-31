/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>What the engine can still do for a plane that is on its final: climb away, or take it to the runway.</summary>
    public sealed class EngineOnTheFinal
    {
        /// <summary>The thrust tells whether the plane can go around while its speed is this near to that of a go-around, as a share.</summary>
        private const double NEAR_GO_AROUND_SPEED = 0.25;

        /// <summary>
        ///     Some physics steps, so that a single bad one isn't it.  Near the ground every tenth of a second in which the nose stays up
        ///     costs speed that the pull-out needs [s].
        /// </summary>
        private const double TIME_TO_LOSE_IT = 0.1;

        private readonly Runway           _runway;
        private readonly GlideTable       _table;
        private readonly SpeedsWithEngine _speeds;
        private readonly EngineToCountOn  _watch = new EngineToCountOn(TIME_TO_LOSE_IT);

        /// <summary>At the last look with thrust it was strong enough for a go-around.</summary>
        private bool _couldClimb;

        /// <summary>The engine is too weak to keep the plane level, and it will come down before the runway.</summary>
        private bool _fallsShort;

        /// <summary>It can end its sink with its engine, and get to the runway.  That takes less than a go-around.</summary>
        private bool _canStayLevel;

        public EngineOnTheFinal(Runway runway, GlideTable table, SpeedsWithEngine speeds)
        {
            _runway = runway;
            _table  = table;
            _speeds = speeds;
        }

        /// <summary>The engine is strong enough for a go-around.</summary>
        public bool CanClimb => _couldClimb && !IsLost;

        /// <summary>
        ///     The engine is dead, and not for a moment only.  Near the ground it stays lost, also when it runs again: the plane doesn't
        ///     change its mind down there.
        /// </summary>
        public bool IsLost => !_watch.Counts;

        /// <summary>It gives no thrust in this step.</summary>
        public static bool IsDead(in PlaneState state) => state.FullThrust <= 0;

        /// <summary>To call each step of a landing with an engine, before the phase.</summary>
        public void Watch(in PlaneState state)
        {
            // reversers that take a moment to open don't say that the engine is lost
            bool runs = !IsDead(state) || state.ThrustIsReversed;
            _watch.Look(state, runs);
        }

        /// <summary>The next step takes the engine as it is: for a player who wants to go around with it.</summary>
        public void ForgetThatItWasLost() => _watch.Forget();

        public void Start(in PlaneState state)
        {
            TakeTheThrust(state);
            _fallsShort = false;
        }

        /// <summary>To call each step of the final.</summary>
        public void LookAtIt(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            LookAtTheThrust(state, flight);
            _fallsShort = !_canStayLevel && ComesDownBeforeTheRunway(state, landing);
            SayWhereItGets(state, landing);
        }

        /// <summary>
        ///     The full thrust is that at the present speed, and a propeller's falls with the speed.  When the plane is much too fast or
        ///     too slow, it says little about a go-around, so what was seen before still counts.  So it does while there is no thrust: see
        ///     <see cref="IsLost" />.
        /// </summary>
        private void LookAtTheThrust(in PlaneState state, in FlightAngles flight)
        {
            double overGoAround = flight.Speed / _speeds.TrueSpeedBeforeTheFinal(state);
            bool isNearThatSpeed = Abs(overGoAround - 1) < NEAR_GO_AROUND_SPEED;
            if (isNearThatSpeed && !IsDead(state))
                TakeTheThrust(state);
        }

        /// <summary>At the speed of a go-around, with the flaps out as they are when it begins.</summary>
        private void TakeTheThrust(in PlaneState state)
        {
            double steadyClimb = EngineRule.SteadyClimb(state, _table.WithFlaps ?? _table, _speeds.SpeedBeforeTheFinal);
            _couldClimb   = steadyClimb >= EngineRule.LEAST_CLIMB;
            _canStayLevel = steadyClimb >= 0;
        }

        /// <summary>When it goes on as it does now, and flares.</summary>
        private bool ComesDownBeforeTheRunway(in PlaneState state, LandingContext landing)
        {
            double groundSpeed = Max(Sqrt(state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y), 1);
            double slope = state.Velocity.z / groundSpeed + _runway.Slope;
            if (slope <= 0)
                return false;

            double overTheRunway = _runway.WheelHeight(state, landing.Autopilot.Undercarriage.StandingHeight);
            double touchesAt = _runway.Along(state.Place) + overTheRunway / slope + Flare.ExtraDistance(groundSpeed, slope);
            return touchesAt < 0;
        }

        /// <summary>
        ///     An engine takes the plane to the start of the runway.  One without, or with an engine too weak to get there, sinks fast
        ///     and has little lift to spare: it flares like a glider, and until it has passed the start, over the ground below.
        /// </summary>
        public void SayWhereItGets(in PlaneState state, LandingContext landing)
        {
            landing.UsesTheEngine = !IsLost && !state.ThrustIsReversed;
            landing.HasEngine     = landing.UsesTheEngine && !_fallsShort;

            bool willGetThere = landing.HasEngine && landing.Ground.IsBeforeTheStart(state);
            landing.ReachesTheRunway = willGetThere || landing.Ground.IsOver(state);
        }
    }
}
