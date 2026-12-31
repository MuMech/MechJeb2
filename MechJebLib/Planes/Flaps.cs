/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     Whether the flaps help this plane to fly slowly, and at which speeds they may move.  A flap turns further into the air
    ///     than the wing.  At the angle of attack where the wing lifts most it can be past its own stall, and lift less than before.
    ///     So both positions are looked at in the model of the plane.
    /// </summary>
    public sealed class Flaps
    {
        /// <summary>Time between two looks at them [s].</summary>
        private const double REFRESH_INTERVAL = 1;

        /// <summary>They are used when the touchdown is slower by this share.</summary>
        private const double LEAST_GAIN = 0.02;

        /// <summary>They go out below the first of these speeds, and in above the second, over the stall speed without them.</summary>
        public const  double FASTEST_OUT = 1.8;
        private const double SLOWEST_IN  = 1.3;

        /// <summary>The same for a plane that no procedure flies: out when a speed under the first is held, in above the second.</summary>
        private const double SLOW_HOLD = 1.3;
        private const double FAST_HOLD = 1.45;

        /// <summary>The touchdown over the stall speed, for the comparison.</summary>
        private const double TOUCHDOWN_SPEED = 1.2;

        /// <summary>
        ///     The stall speed without flaps over the one with them, when the model knows the plane only as it is and one of the two
        ///     hasn't been measured yet.
        /// </summary>
        private const double GUESSED_GAIN = 1.2;

        /// <summary>The flaps have stopped moving this long after they were put out or taken in: FAR's take 10 s [s].</summary>
        public const double TIME_TO_MOVE = 12;

        private readonly IPlaneAerodynamics _aerodynamics;
        private readonly CraftModel         _with    = new CraftModel();
        private readonly CraftModel         _without = new CraftModel();

        private double _lastRefresh = double.NegativeInfinity;

        /// <summary>For how long they have been where they are [s].</summary>
        private double       _timeInPlace;
        private FlapPosition _positionBefore;

        /// <summary>They are out because of <see cref="PutOut" />, not because the player had them out.</summary>
        private bool _werePutOut;

        /// <summary>
        ///     The stall speeds measured with the flaps in and out, each as an equivalent airspeed for each root of a kilonewton of weight, so that it
        ///     holds for another height and another mass.  0 when it isn't known.
        /// </summary>
        private double _measuredWithout, _measuredWith;

        /// <summary>The player lets them be moved.</summary>
        public bool Allowed = true;

        /// <summary>
        ///     Where they should be.  Whoever owns the craft moves them when it changes, and not else, so that the player can too.
        ///     Partly out only as long as the player's choice stands: the owner is never asked for that.
        /// </summary>
        public FlapPosition Position { get; private set; }

        /// <summary>Where they are: the player can move them too.</summary>
        public FlapPosition Present => _aerodynamics.Present.Flaps;

        /// <summary>Some or all of them should be out.</summary>
        public bool AreOut => Position != FlapPosition.IN;

        /// <summary>The plane lands slower with them.</summary>
        public bool Help { get; private set; }

        /// <summary>True airspeeds [m/s].</summary>
        public double StallSpeedWith { get; private set; }
        public double StallSpeedWithout { get; private set; }

        /// <summary>Above this true airspeed the plane can do without them [m/s].  0 without flaps.</summary>
        public double SlowestIn => SLOWEST_IN * StallSpeedWithout;

        public Flaps(IPlaneAerodynamics aerodynamics) => _aerodynamics = aerodynamics;

        /// <summary>Begins with the flaps as they are.</summary>
        public void Start()
        {
            _lastRefresh    = double.NegativeInfinity;
            Position        = _aerodynamics.Present.Flaps;
            _positionBefore = Position;
            _werePutOut     = false;
            _timeInPlace    = TIME_TO_MOVE;
        }

        /// <param name="state"></param>
        /// <param name="flight"></param>
        /// <param name="command">The one in use.</param>
        /// <param name="model">Of the plane as it is.</param>
        public void Refresh(in PlaneState state, in FlightAngles flight, V3 command, CraftModel model)
        {
            if (!Allowed || !_aerodynamics.HasFlaps)
            {
                Help = false;
                return;
            }

            if (state.Time - _lastRefresh < REFRESH_INTERVAL)
                return;

            _lastRefresh = state.Time;
            bool brakesOpen = _aerodynamics.Present.BrakesOpen;
            var flapsOut = new Deployment(FlapPosition.OUT, brakesOpen);
            var flapsIn = new Deployment(FlapPosition.IN, brakesOpen);
            bool knowsBoth = _aerodynamics.Knows(flapsOut) && _aerodynamics.Knows(flapsIn);
            if (!knowsBoth)
            {
                Remember(state, flight, model);
                return;
            }

            _with.AngleAtGround    = model.AngleAtGround;
            _without.AngleAtGround = model.AngleAtGround;

            _with.Refresh(_aerodynamics, state, flight, command, flapsOut);
            _aerodynamics.SettledLoads(StillAir(state, flight), V3.zero, flapsOut, out _, out V3 momentWith);

            _without.Refresh(_aerodynamics, state, flight, command, flapsIn);
            _aerodynamics.SettledLoads(StillAir(state, flight), V3.zero, flapsIn, out _, out V3 momentWithout);
            bool isBalanced = Balance.IsKept(_aerodynamics, StillAir(state, flight), flapsIn, momentWith - momentWithout);

            StallSpeedWith    = _with.StallSpeed;
            StallSpeedWithout = _without.StallSpeed;
            Help              = isBalanced && TouchdownSpeed(_with) < (1 - LEAST_GAIN) * TouchdownSpeed(_without);
        }

        /// <summary>Puts them out for slow flight, as soon as the plane is slow enough for them.</summary>
        /// <param name="speed">True airspeed [m/s].</param>
        public void PutOut(double speed)
        {
            bool isSlowEnough = speed < FASTEST_OUT * StallSpeedWithout;
            if (!Help || !isSlowEnough || Position == FlapPosition.OUT)
                return;

            Position    = FlapPosition.OUT;
            _werePutOut = true;
        }

        /// <summary>Takes them in, as soon as the plane can do without.</summary>
        /// <param name="speed">True airspeed [m/s].</param>
        public void TakeIn(double speed)
        {
            bool isFastEnough = speed > SlowestIn;
            if (!isFastEnough)
                return;

            Position    = FlapPosition.IN;
            _werePutOut = false;
        }

        /// <summary>For a plane that no procedure flies.</summary>
        /// <param name="heldSpeed">The one asked for, or the present one when none is held.  True airspeeds [m/s].</param>
        /// <param name="speed"></param>
        public void FollowTheSpeed(double heldSpeed, double speed)
        {
            bool willBeSlow = heldSpeed < SLOW_HOLD * StallSpeedWithout;
            bool willBeFast = heldSpeed > FAST_HOLD * StallSpeedWithout;
            if (willBeSlow)
                PutOut(speed);
            else if (willBeFast)
                TakeIn(speed);
        }

        /// <summary>
        ///     The model knows only the position the flaps have.  That of the other one is the last measured, or a guess.  So flaps
        ///     that make the stall speed higher are found out only once they are out: then they go in again.
        /// </summary>
        private void Remember(in PlaneState state, in FlightAngles flight, CraftModel model)
        {
            FlapPosition position = _aerodynamics.Present.Flaps;
            _timeInPlace    = position == _positionBefore ? _timeInPlace + REFRESH_INTERVAL : 0;
            _positionBefore = position;
            bool areOut = position != FlapPosition.IN;

            double perMeasured = Sqrt(state.Mass * state.Gravity * AirState.REFERENCE_DENSITY / state.Density);
            bool canMeasure = _timeInPlace >= TIME_TO_MOVE && !model.Stalled;
            if (canMeasure && areOut)
                _measuredWith = model.StallSpeed / perMeasured;
            else if (canMeasure)
                _measuredWithout = model.StallSpeed / perMeasured;

            if (areOut)
            {
                StallSpeedWith    = model.StallSpeed;
                StallSpeedWithout = _measuredWithout > 0 ? _measuredWithout * perMeasured : GUESSED_GAIN * model.StallSpeed;
            }
            else
            {
                StallSpeedWith    = _measuredWith > 0 ? _measuredWith * perMeasured : model.StallSpeed / GUESSED_GAIN;
                StallSpeedWithout = model.StallSpeed;
            }

            bool areBothMeasured = _measuredWith > 0 && _measuredWithout > 0;
            Help = !areBothMeasured || _measuredWith < _measuredWithout;
            if (!Help && _werePutOut)
                TakeIn(flight.Speed);
        }

        /// <summary>A plane whose tail would touch the runway lands faster than its stall speed asks for.</summary>
        private static double TouchdownSpeed(CraftModel model) => Max(TOUCHDOWN_SPEED * model.StallSpeed, model.SpeedAtGroundAngle);

        /// <summary>The present air, as if the plane didn't turn.</summary>
        private static AirState StillAir(in PlaneState state, in FlightAngles flight) =>
            new AirState(flight.BodyVelocity, V3.zero, state.Density, state.SpeedOfSound);
    }
}
