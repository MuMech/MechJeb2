/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     From a wanted load factor and bank to the three commands.  Each step takes what is measured now and adds what is
    ///     missing, so no trim has to be known and nothing is integrated.
    /// </summary>
    public sealed class InnerLoops
    {
        private const double FASTEST_RATE_GAIN = 4;
        private const double RATE_GAIN_STEPS   = 0.16;
        private const double JERK_SHARE        = 0.5;
        private const double LOWEST_GAIN       = 0.2;
        private const double ROLL_SHARE        = 0.25;
        private const double PITCH_SHARE       = 0.25;
        private const double AUTHORITY_FILTER  = 0.2;

        /// <summary>Below this nothing turns the craft about an axis [rad/s³].</summary>
        private const double SMALLEST_QUICKNESS = 1e-3;

        /// <summary>Above this pole, slow surfaces need a model that errs on the weak side.</summary>
        private const double FAST_POLE   = 2;
        private const double WEAKER_MODEL = 1.3;

        /// <summary>How fast the wanted angle of attack changes after an entry [rad/s].</summary>
        private static readonly double _angleRateAfterEntry = Deg2Rad(2);

        private readonly CommandSolver    _solver;
        private readonly IPlaneAerodynamics _aerodynamics;
        private readonly OscillationGuard _guard   = new OscillationGuard();
        private readonly BendingGuard     _bending = new BendingGuard();

        private V3     _lastRate;
        private double _rollAuthority, _noseUpAuthority, _noseDownAuthority;
        private bool   _started;

        /// <summary>The plane still goes from the angle of attack of an entry to its own, and this is the angle to hold now [rad].</summary>
        private bool   _endsAnEntry;
        private double _entryAngle;

        /// <summary>For how long the plane has been at the angle it wants, with wings that carry it [s].</summary>
        private double _timeInFlight;

        /// <summary>The commands of the last tick.</summary>
        public V3 Command { get; private set; }

        public double Gain => _guard.Gain;

        /// <summary>The rate gain in use [1/s]: the loops outside this one are tied to it.</summary>
        public double CurrentRateGain { get; private set; } = FASTEST_RATE_GAIN;

        public InnerLoops(IPlaneAerodynamics aerodynamics)
        {
            _aerodynamics = aerodynamics;
            _solver       = new CommandSolver(aerodynamics.Effectors);
        }

        /// <summary>Starts from the commands in use, so that taking over doesn't jump.</summary>
        public void Start(V3 command)
        {
            Command      = command;
            _started     = false;
            _endsAnEntry = false;
            _bending.Restart();
        }

        /// <summary>
        ///     The same at the end of an entry, in air too thin to fly on the wings, and with an angle of attack that may be more than
        ///     they can use.  The angle changes slowly from there.  A plane that stalled needs its speed back at once: that is a
        ///     normal start.
        /// </summary>
        public void StartAfterAnEntry(V3 command, double angleOfAttack)
        {
            Start(command);
            _endsAnEntry  = true;
            _entryAngle   = angleOfAttack;
            _timeInFlight = 0;
        }

        public static double RateGain(double step) => Min(FASTEST_RATE_GAIN, RATE_GAIN_STEPS / step);

        public V3 Update(in PlaneState state, in FlightAngles flight, CraftModel model, in PlaneLimits limits, double loadFactor, double bank)
        {
            V3 acceleration = (state.Rate - _lastRate) / state.Step;
            _lastRate = state.Rate;
            if (!_started)
            {
                _started           = true;
                _rollAuthority     = _solver.RollAuthority(Command);
                _noseUpAuthority   = _solver.PitchAuthority(Command, true);
                _noseDownAuthority = _solver.PitchAuthority(Command, false);
                return Command;
            }

            for (int i = 0; i < _aerodynamics.Effectors.Count; i++)
                _aerodynamics.Effectors[i].Watch(Command, state.Step);

            double share = Min(state.Step / AUTHORITY_FILTER, 1);
            _rollAuthority     += (_solver.RollAuthority(Command) - _rollAuthority) * share;
            _noseUpAuthority   += (_solver.PitchAuthority(Command, true) - _noseUpAuthority) * share;
            _noseDownAuthority += (_solver.PitchAuthority(Command, false) - _noseDownAuthority) * share;

            double normalGain = RateGain(state.Step);
            double rateGain = _bending.RateGain(normalGain, model.UnstablePole);
            V3 wantedRate = WantedRate(state, flight, model, limits, rateGain, acceleration.y, loadFactor, bank);
            _bending.Update(DrivenPart(wantedRate - state.Rate), normalGain, state.Step);
            CurrentRateGain = rateGain;
            V3 wantedAcceleration = WantedAcceleration(wantedRate - state.Rate, rateGain);

            V3 change = _guard.Gain * (wantedAcceleration - acceleration);
            if (model.UnstablePole > FAST_POLE && SlowestLoopSpeed(state.Step) < 0.5 / state.Step)
                change *= WEAKER_MODEL;

            V3 command = _solver.Solve(change, Command);
            _guard.Update(command, Command, LowestGain(model.UnstablePole, rateGain, state.Step), state.Step);
            Command = command;
            return command;
        }

        /// <summary>
        ///     The error about the axes that some control turns.  A craft without a rudder swings on its fins by itself, and a
        ///     slower loop doesn't help that.
        /// </summary>
        private V3 DrivenPart(V3 error)
        {
            for (int axis = 0; axis < 3; axis++)
                if (_solver.Quickness(axis) < SMALLEST_QUICKNESS)
                    error[axis] = 0;
            return error;
        }

        /// <param name="pitchAcceleration">The measured one [rad/s²].</param>
        private V3 WantedRate(in PlaneState state, in FlightAngles flight, CraftModel model, in PlaneLimits limits, double rateGain,
            double pitchAcceleration, double loadFactor, double bank)
        {
            double turn = state.Gravity / flight.Speed;
            double sinBank = Sin(flight.Bank);
            double cosBank = Cos(flight.Bank);
            double sinClimb = Sin(flight.ClimbAngle);
            double cosClimb = Cos(flight.ClimbAngle);
            double sinAngle = Sin(flight.AngleOfAttack);
            double cosAngle = Cos(flight.AngleOfAttack);

            // Pitch: the rate that keeps the angle of attack on the present curve, plus the way to the wanted angle.
            double angleGain = rateGain / 3;
            double pressure = 0.5 * state.Density * flight.Speed * flight.Speed / 1000;
            double wantedLoad = Clamp(loadFactor, limits.NegativeLoadFactor, limits.LoadFactor);
            // An elevator behind takes lift away while it begins a pull.  That isn't a load that a larger angle has to make up for.
            double loadOfAngle = flight.LoadFactor - model.PassingLoadOfElevator(pitchAcceleration);
            double wantedAngle = flight.AngleOfAttack + (wantedLoad - loadOfAngle) / Max(model.LiftSlope(pressure), 0.1);
            wantedAngle = Clamp(wantedAngle, model.LowestAngle, model.HighestAngle);
            if (_endsAnEntry)
                wantedAngle = AngleAfterAnEntry(wantedAngle, model, state.Step);
            double horizonTurns = flight.Speed * cosClimb / (state.PlanetRadius + state.Height);
            double pitch = turn * (flight.LoadFactor - cosClimb * cosBank) - horizonTurns * cosBank;
            // A roll with a slip turns the slip into angle of attack.
            double rollAboutVelocity = state.Rate.x * cosAngle + state.Rate.z * sinAngle;
            pitch += rollAboutVelocity * Tan(flight.Sideslip);
            // A pull is stopped by pushing, and the other way round.
            double angleError = wantedAngle - flight.AngleOfAttack;
            double toStop = angleError > 0 ? _noseDownAuthority : _noseUpAuthority;
            pitch += Approach(angleError, angleGain, PITCH_SHARE * toStop);

            // Roll about the velocity.  A climbing or descending turn changes the bank by itself.
            double bankGain = rateGain / 3;
            double bankError = Clamp(bank, -limits.Bank, limits.Bank) - flight.Bank;
            double turningRate = turn * (flight.LoadFactor * sinBank + flight.SideLoad * cosBank) / Max(cosClimb, 0.1);
            double roll = Approach(ClampPi(bankError), bankGain, ROLL_SHARE * _rollAuthority);
            roll =  Clamp(roll, -limits.RollRate, limits.RollRate);
            roll -= turningRate * sinClimb;

            // Yaw: the rate of a turn without slip, plus the way back from a slip.
            double slipGain = rateGain / 4;
            double yaw = turn * (flight.SideLoad + sinBank * cosClimb) + horizonTurns * sinBank + slipGain * flight.Sideslip;

            return new V3(
                roll * cosAngle - yaw * sinAngle,
                pitch,
                roll * sinAngle + yaw * cosAngle);
        }

        /// <summary>
        ///     Follows the wanted angle slowly, until the plane is fast enough, in air dense enough, for its wings to carry it.  The two
        ///     angles may cross in the first moments, while the wanted one still moves a lot: they must stay together for a while.
        /// </summary>
        private double AngleAfterAnEntry(double wantedAngle, CraftModel model, double step)
        {
            const double LONG_ENOUGH = 3;

            double furthest = _angleRateAfterEntry * step;
            double change = wantedAngle - _entryAngle;
            _entryAngle += Clamp(change, -furthest, furthest);

            bool wingsCarryIt = model.HighestLoad >= 1;
            bool isThere = Abs(change) <= furthest;
            _timeInFlight = wingsCarryIt && isThere ? _timeInFlight + step : 0;
            _endsAnEntry  = _timeInFlight < LONG_ENOUGH;
            return _entryAngle;
        }

        /// <summary>The time the roll loop takes to change the bank by an angle [s].</summary>
        public double TimeToBank(double angle, in PlaneLimits limits)
        {
            double whileSlowingDown = Sqrt(2 * angle / Max(ROLL_SHARE * _rollAuthority, 1e-3));
            double atTheLimit = angle / limits.RollRate;
            return Max(whileSlowingDown, atTheLimit) + 3 / CurrentRateGain;
        }

        private V3 WantedAcceleration(V3 error, double rateGain)
        {
            V3 wanted = V3.zero;
            for (int axis = 0; axis < 3; axis++)
                wanted[axis] = Approach(error[axis], rateGain, JERK_SHARE * _solver.Quickness(axis));
            return wanted;
        }

        /// <summary>
        ///     The rate at which to close an error: in proportion when it is small, and never so fast that it can't be stopped in
        ///     time with this deceleration.
        /// </summary>
        public static double Approach(double error, double gain, double deceleration)
        {
            double proportional = gain * Abs(error);
            double stoppable = Sqrt(2 * deceleration * Abs(error));
            return Sign(error) * Min(proportional, stoppable);
        }

        /// <summary>How fast the angular acceleration follows what is asked: one of the effectors with a lag, or the step itself.</summary>
        private double SlowestLoopSpeed(double step)
        {
            double slowest = 0.5 / step;
            for (int i = 0; i < _aerodynamics.Effectors.Count; i++)
                if (_aerodynamics.Effectors[i] is LaggingEffector lagging)
                    slowest = Min(slowest, lagging.LoopSpeed);
            return slowest;
        }

        /// <summary>A lower gain makes the acceleration follow more slowly, and an unstable craft needs a least speed there.</summary>
        private double LowestGain(double pole, double rateGain, double step)
        {
            if (pole <= 0)
                return LOWEST_GAIN;

            double root = 0.5 * Sqrt(rateGain) + Sqrt(0.25 * rateGain + pole);
            double needed = root * root;
            return Clamp(needed / SlowestLoopSpeed(step), LOWEST_GAIN, 1);
        }
    }
}
