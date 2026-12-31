/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>Flies a plane to its targets.  Update is called once per physics step.</summary>
    public sealed class PlaneAutopilot
    {
        /// <summary>Time between two looks at the aerodynamics [s].  In between, the effects follow the dynamic pressure.</summary>
        private const double REFRESH_INTERVAL = 0.25;

        private const double TURN_BANK_SHARE = 0.75;

        private readonly IPlaneAerodynamics _aerodynamics;
        private readonly PathLoops          _path = new PathLoops();
        private readonly InnerLoops         _inner;
        private readonly WheelLoops         _wheels;

        private double _lastRefresh = double.NegativeInfinity;
        private double _pressure    = 1;
        private bool   _wasOnWheels;

        public readonly CraftModel Model = new CraftModel();

        public readonly Flaps Flaps;

        public PlaneLimits Limits = PlaneLimits.Default;

        public Undercarriage Undercarriage;

        /// <summary>The oscillation guard's gain, 1 when nothing oscillates.</summary>
        public double Gain => _inner.Gain;

        public double RateGain => _inner.CurrentRateGain;

        public double LowestSpeed => _path.LowestSpeed;

        /// <summary>The true airspeed that is kept when a lower one is asked for [m/s].</summary>
        public double SafeSpeed => _path.SafeSpeed;

        /// <summary>
        ///     How long before a turn it has to begin to bank [s].  Half of the bank is then there when the turn begins, so what it
        ///     misses of the turn in the first half it makes up for in the second.
        /// </summary>
        public double TurnLead => 0.5 * _inner.TimeToBank(TurnBank, Limits);

        /// <summary>The bank for planned turns at the present speed [rad].  What is left up to the limit is for corrections.</summary>
        public double TurnBank => TURN_BANK_SHARE * Min(Limits.Bank, _path.HighestBank);

        /// <summary>The radius of a turn at that bank and the present speed [m].</summary>
        public double TurnRadius(in PlaneState state)
        {
            double groundSpeedSquared = state.Velocity.x * state.Velocity.x + state.Velocity.y * state.Velocity.y;
            return groundSpeedSquared / (state.Gravity * Tan(TurnBank));
        }

        /// <summary>The bank it flies to, after the limits [rad].</summary>
        public double WantedBank => _path.Bank;

        /// <summary>The load factor it asks for, before the limits.</summary>
        public double WantedLoad => _path.LoadFactor;

        public PlaneAutopilot(IPlaneAerodynamics aerodynamics)
        {
            _aerodynamics = aerodynamics;
            _inner        = new InnerLoops(aerodynamics);
            _wheels       = new WheelLoops(aerodynamics);
            Flaps         = new Flaps(aerodynamics);
        }

        /// <summary>Takes over from the commands in use.</summary>
        public void Start(V3 command)
        {
            _path.Start();
            _inner.Start(command);
            Flaps.Start();
            _lastRefresh = double.NegativeInfinity;
        }

        /// <summary>Takes over at the end of an entry: the angle of attack changes slowly from the one it has.</summary>
        public void StartAfterAnEntry(V3 command, in PlaneState state)
        {
            Start(command);
            _inner.StartAfterAnEntry(command, new FlightAngles(state).AngleOfAttack);
        }

        public void Update(in PlaneState state, in GuidanceTargets targets, ref PlaneCommands commands)
        {
            var flight = new FlightAngles(state);
            var air = new AirState(flight.BodyVelocity, state.Rate, state.Density, state.SpeedOfSound);

            if (state.Time - _lastRefresh >= REFRESH_INTERVAL)
            {
                _lastRefresh = state.Time;
                _aerodynamics.RefreshSlopes(air);
                Model.Refresh(_aerodynamics, state, flight, _inner.Command, _aerodynamics.Present, Limits.PitchShare);
                Flaps.Refresh(state, flight, _inner.Command, Model);
                _pressure = Max(air.DynamicPressure, 1e-6);
            }
            else
            {
                ScaleSlopes(Max(air.DynamicPressure, 1e-6));
            }

            if (!targets.ProcedureMovesFlaps && _aerodynamics.HasFlaps)
                MoveFlapsWithTheSpeed(state, flight, targets);

            if (targets.OnWheels)
            {
                RollOnWheels(state, flight, targets, ref commands);
                return;
            }

            if (_wasOnWheels)
            {
                _wasOnWheels      = false;
                commands.Steering = 0;
                _path.Start();
                _inner.Start(commands.Controls);
            }

            _path.Update(state, flight, Model, targets, Limits, _inner.CurrentRateGain);
            commands.Throttle = _path.Throttle;
            commands.Controls = _inner.Update(state, flight, Model, Limits, _path.LoadFactor, _path.Bank);
        }

        private void MoveFlapsWithTheSpeed(in PlaneState state, in FlightAngles flight, in GuidanceTargets targets)
        {
            bool isHeld = targets.SpeedMode != SpeedMode.OFF;
            double heldSpeed = isHeld ? PathLoops.TrueSpeed(state, targets) : flight.Speed;
            Flaps.FollowTheSpeed(heldSpeed, flight.Speed);
        }

        private void RollOnWheels(in PlaneState state, in FlightAngles flight, in GuidanceTargets targets, ref PlaneCommands commands)
        {
            if (!_wasOnWheels)
                _wheels.Start();
            _wasOnWheels      = true;
            commands.Throttle = targets.Throttle;
            _wheels.Update(state, flight, targets, Undercarriage, ref commands);
        }

        private void ScaleSlopes(double pressure)
        {
            double ratio = pressure / _pressure;
            _pressure = pressure;
            for (int i = 0; i < _aerodynamics.Effectors.Count; i++)
            {
                Effector effector = _aerodynamics.Effectors[i];
                if (effector.UsesAir)
                    effector.Slope *= ratio;
            }
        }
    }
}
