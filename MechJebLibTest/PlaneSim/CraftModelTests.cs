/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     A craft whose elevons are close behind its centre of mass, so that holding the nose up costs most of the lift it brings,
    ///     and whose wings are mounted nose up, so that it lifts at an angle of attack below 0.
    /// </summary>
    public class CraftModelTests
    {
        private const double MASS    = 50;
        private const double GRAVITY = 9.8;
        private const double WEIGHT  = MASS * GRAVITY;
        private const double SPEED   = 200;

        // for 1 kPa: kN and kN m, per radian or per full command
        private const double LIFT_AT_ZERO        = 23;
        private const double LIFT_PER_RADIAN     = 1000;
        private const double LIFT_PER_COMMAND    = -100;
        private const double MOMENT_PER_RADIAN   = -1600;
        private const double MOMENT_PER_COMMAND  = 200;
        private const double COMMAND_PER_RADIAN  = -MOMENT_PER_RADIAN / MOMENT_PER_COMMAND;
        private const double HELD_LIFT_PER_ANGLE = LIFT_PER_RADIAN + LIFT_PER_COMMAND * COMMAND_PER_RADIAN;

        private const double INVERSE_INERTIA = 1e-3;

        private readonly CraftModel _craft;
        private readonly double     _pressure;

        public CraftModelTests()
        {
            PlaneState state = LevelFlight();
            var flight = new FlightAngles(state);
            _pressure = new AirState(flight.BodyVelocity, V3.zero, state.Density, state.SpeedOfSound).DynamicPressure;
            _craft    = ModelOf(LIFT_PER_COMMAND, MOMENT_PER_COMMAND);
        }

        /// <summary>The craft in level flight, with this elevator.</summary>
        private static CraftModel ModelOf(double liftPerCommand, double momentPerCommand) =>
            ModelOf(liftPerCommand, momentPerCommand, momentPerCommand, 0);

        /// <summary>The same with an elevator that turns the plane less one way than the other.</summary>
        /// <param name="liftPerCommand"></param>
        /// <param name="momentPerPull">With a command above the one where the elevator changes.</param>
        /// <param name="momentPerPush">With a command below it.</param>
        /// <param name="changesAt">A command of the table.</param>
        /// <param name="angleOfAttack">Of the flight [rad].</param>
        private static CraftModel ModelOf(double liftPerCommand, double momentPerPull, double momentPerPush, double changesAt,
            double angleOfAttack = 0)
        {
            var aerodynamics = new TablePlaneModel(0.25) { InverseInertia = new V3(INVERSE_INERTIA, INVERSE_INERTIA, INVERSE_INERTIA) };
            for (int angle = 0; angle < TablePlaneModel.ANGLES; angle++)
            for (int pitchCommand = 0; pitchCommand < TablePlaneModel.PITCH_COMMANDS; pitchCommand++)
            {
                V3 direction = TablePlaneModel.Direction(angle);
                double tableAngle = Atan2(direction.z, direction.x);
                double command = TablePlaneModel.PitchCommand(pitchCommand);
                double lift = LIFT_AT_ZERO + LIFT_PER_RADIAN * tableAngle + liftPerCommand * command;
                double momentWhereItChanges = MOMENT_PER_COMMAND * changesAt;
                double momentPerCommand = command > changesAt ? momentPerPull : momentPerPush;
                double momentOfCommand = momentWhereItChanges + momentPerCommand * (command - changesAt);
                double moment = MOMENT_PER_RADIAN * tableAngle + momentOfCommand;
                aerodynamics.SetLoads(angle, pitchCommand, new V3(0, 0, -lift), new V3(0, moment, 0));
            }

            PlaneState state = LevelFlight();
            state.Velocity = new V3(SPEED * Cos(angleOfAttack), 0, SPEED * Sin(angleOfAttack));
            var craft = new CraftModel();
            craft.Refresh(aerodynamics, state, new FlightAngles(state), V3.zero, aerodynamics.Present);
            return craft;
        }

        private static PlaneState LevelFlight() =>
            new PlaneState
            {
                Step         = 0.02,
                Height       = 4000,
                Velocity     = new V3(SPEED, 0, 0),
                Attitude     = Q3.identity,
                Mass         = MASS,
                Gravity      = GRAVITY,
                Density      = 0.8,
                SpeedOfSound = 330
            };

        private static void AssertWithin(double share, double expected, double found) =>
            Assert.InRange(found, expected - share * Abs(expected), expected + share * Abs(expected));

        /// <summary>The highest angle is where 0.8 of the pitch command holds the nose.</summary>
        [PlaneFact]
        public void HighestAngleEndsWithTheElevator() => AssertWithin(0.02, 0.8 / COMMAND_PER_RADIAN, _craft.HighestAngle);

        [PlaneFact]
        public void HighestLoadCountsTheLiftTheElevonsCost()
        {
            double lift = _pressure * (LIFT_AT_ZERO + HELD_LIFT_PER_ANGLE * _craft.HighestAngle);
            AssertWithin(0.02, lift / WEIGHT, _craft.HighestLoad);
        }

        [PlaneFact]
        public void StallSpeedCountsTheLiftTheElevonsCost()
        {
            double load = _pressure * (LIFT_AT_ZERO + HELD_LIFT_PER_ANGLE * _craft.HighestAngle) / WEIGHT;
            AssertWithin(0.02, SPEED / Sqrt(load), _craft.StallSpeed);
        }

        [PlaneFact]
        public void LiftSlopeIsWithTheAngleHeld() =>
            AssertWithin(0.05, _pressure * HELD_LIFT_PER_ANGLE / WEIGHT, _craft.LiftSlope(_pressure));

        /// <summary>The elevons are behind: while they turn the nose up they take lift away.</summary>
        [PlaneFact]
        public void ElevonsBehindTakeLiftAwayWhileTheyTurnTheNoseUp()
        {
            const double HALF_COMMAND = 0.5;
            double acceleration = HALF_COMMAND * _pressure * MOMENT_PER_COMMAND * INVERSE_INERTIA;
            double load = HALF_COMMAND * _pressure * LIFT_PER_COMMAND / WEIGHT;
            AssertWithin(0.02, load, _craft.PassingLoadOfElevator(acceleration));
            AssertWithin(0.02, -load, _craft.PassingLoadOfElevator(-acceleration));
        }

        /// <summary>
        ///     An elevator that turns the plane less one way costs more lift for the same turn that way.  The way is counted from the
        ///     command that holds the angle of attack.
        /// </summary>
        [PlaneTheory]
        [InlineData(0)]
        [InlineData(0.4)]
        public void AnElevatorThatPushesLessThanItPullsPassesMoreLoadInAPush(double holdingCommand)
        {
            const double MOMENT_PER_PUSH = 0.5 * MOMENT_PER_COMMAND;
            const double COMMAND         = 0.3;

            double angleOfAttack = holdingCommand / COMMAND_PER_RADIAN;
            CraftModel craft = ModelOf(LIFT_PER_COMMAND, MOMENT_PER_COMMAND, MOMENT_PER_PUSH, holdingCommand, angleOfAttack);

            double load = COMMAND * _pressure * LIFT_PER_COMMAND / WEIGHT;
            double accelerationOfPull = COMMAND * _pressure * MOMENT_PER_COMMAND * INVERSE_INERTIA;
            double accelerationOfPush = -COMMAND * _pressure * MOMENT_PER_PUSH * INVERSE_INERTIA;
            AssertWithin(0.05, load, craft.PassingLoadOfElevator(accelerationOfPull));
            AssertWithin(0.05, -load, craft.PassingLoadOfElevator(accelerationOfPush));
        }

        /// <summary>However far the command is from 0, nothing passes while the plane keeps its angle of attack.</summary>
        [PlaneFact]
        public void AHeldAngleHasNoPassingLoad() => Assert.Equal(0, _craft.PassingLoadOfElevator(0));

        /// <summary>A knock turns the plane faster than its elevator can.</summary>
        [PlaneFact]
        public void ThePassingLoadIsAtMostThatOfTheWholeTravel()
        {
            double ofTheWholeTravel = 2 * _pressure * LIFT_PER_COMMAND / WEIGHT;
            AssertWithin(0.02, ofTheWholeTravel, _craft.PassingLoadOfElevator(1000));
        }

        [PlaneFact]
        public void ACanardAddsLiftWhileItTurnsTheNoseUp()
        {
            CraftModel canard = ModelOf(-LIFT_PER_COMMAND, MOMENT_PER_COMMAND);
            Assert.True(canard.PassingLoadOfElevator(0.1) > 0);
        }

        [PlaneFact]
        public void ACommandThatTurnsNothingHasNoPassingLoad()
        {
            CraftModel withoutElevator = ModelOf(LIFT_PER_COMMAND, 0);
            Assert.Equal(0, withoutElevator.PassingLoadOfElevator(0.1));
        }

        /// <summary>The craft can push over from level flight although its angle of attack is below 0 there.</summary>
        [PlaneFact]
        public void LowestAngleLeavesLessThanHalfTheWeight()
        {
            double load = _pressure * (LIFT_AT_ZERO + HELD_LIFT_PER_ANGLE * _craft.LowestAngle) / WEIGHT;
            Assert.InRange(load, -1, 0.5);
            Assert.True(_craft.LowestAngle >= Deg2Rad(-20));
        }

        /// <summary>
        ///     The first part of the pitch command turns the craft more, or less, than the rest of it.  The drag of the elevons shows
        ///     which command holds the nose.
        /// </summary>
        [PlaneTheory]
        [InlineData(300, 50)]
        [InlineData(50, 300)]
        public void HoldsTheNoseWithElevonsThatDontTurnEvenly(double momentAtFirst, double momentLater)
        {
            const double FIRST_PART       = 0.4;
            const double NOSE_DOWN        = 60;
            const double DRAG_PER_COMMAND = 10;

            var aerodynamics = new TablePlaneModel(0.25) { InverseInertia = new V3(1e-3, 1e-3, 1e-3) };
            for (int angle = 0; angle < TablePlaneModel.ANGLES; angle++)
            for (int pitchCommand = 0; pitchCommand < TablePlaneModel.PITCH_COMMANDS; pitchCommand++)
            {
                double command = TablePlaneModel.PitchCommand(pitchCommand);
                double first = Clamp(command, -FIRST_PART, FIRST_PART);
                double moment = momentAtFirst * first + momentLater * (command - first) - NOSE_DOWN;
                aerodynamics.SetLoads(angle, pitchCommand, new V3(-DRAG_PER_COMMAND * Abs(command), 0, 0), new V3(0, moment, 0));
            }

            CraftModel.HeldLoads(aerodynamics, Deployment.Clean, LevelFlight(), SPEED, 0, out _, out double drag);

            double heldByFirst = NOSE_DOWN / momentAtFirst;
            double heldLater = FIRST_PART + (NOSE_DOWN - momentAtFirst * FIRST_PART) / momentLater;
            double holding = heldByFirst <= FIRST_PART ? heldByFirst : heldLater;
            AssertWithin(0.03, _pressure * DRAG_PER_COMMAND * holding, drag);
        }
    }
}
