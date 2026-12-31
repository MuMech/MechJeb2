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
    ///     The table is filled from loads that are straight lines in the angle of attack and the pitch command, so what it gives
    ///     between its entries is known exactly.
    /// </summary>
    public class TablePlaneModelTests
    {
        private const double LAG                = 0.25;
        private const double SPEED              = 100;
        private const double LIFT_PER_RADIAN    = 40;
        private const double MOMENT_PER_RADIAN  = -30;
        private const double MOMENT_PER_COMMAND = 12;

        private const double DRAG_OF_COMMAND    = 5;

        /// <summary>The elevator drags either way.</summary>
        private static V3 ForceAt(double angleOfAttack, double pitchCommand) =>
            new V3(-2 - DRAG_OF_COMMAND * Abs(pitchCommand), 0, -LIFT_PER_RADIAN * angleOfAttack);

        private static V3 MomentAt(double angleOfAttack, double pitchCommand) =>
            new V3(0, MOMENT_PER_RADIAN * angleOfAttack + MOMENT_PER_COMMAND * pitchCommand, 0);

        private static TablePlaneModel FilledModel()
        {
            var model = new TablePlaneModel(LAG) { InverseInertia = new V3(0.5, 0.25, 0.125) };
            for (int angle = 0; angle < TablePlaneModel.ANGLES; angle++)
            for (int pitchCommand = 0; pitchCommand < TablePlaneModel.PITCH_COMMANDS; pitchCommand++)
            {
                V3 direction = TablePlaneModel.Direction(angle);
                double angleOfAttack = Atan2(direction.z, direction.x);
                double command = TablePlaneModel.PitchCommand(pitchCommand);
                model.SetLoads(angle, pitchCommand, ForceAt(angleOfAttack, command), MomentAt(angleOfAttack, command));
            }

            return model;
        }

        private static AirState AirAt(double angleOfAttack, double pitchRate = 0)
        {
            V3 velocity = SPEED * new V3(Cos(angleOfAttack), 0, Sin(angleOfAttack));
            return new AirState(velocity, new V3(0, pitchRate, 0), AirState.REFERENCE_DENSITY, 340);
        }

        private static void AssertSame(V3 expected, V3 found)
        {
            Assert.Equal(expected.x, found.x, 9);
            Assert.Equal(expected.y, found.y, 9);
            Assert.Equal(expected.z, found.z, 9);
        }

        [PlaneTheory]
        [InlineData(5, 0)]
        [InlineData(6.1, 0)]
        [InlineData(-3.7, 0.4)]
        [InlineData(12.3, -0.4)]
        [InlineData(12.3, 0.8)]
        [InlineData(2, 1)]
        [InlineData(2, -1)]
        public void LoadsBetweenTheEntries(double degrees, double pitchCommand)
        {
            TablePlaneModel model = FilledModel();
            AirState air = AirAt(Deg2Rad(degrees));

            model.SettledLoads(air, new V3(0, pitchCommand, 0), Deployment.Clean, out V3 force, out V3 moment);

            AssertSame(air.DynamicPressure * ForceAt(Deg2Rad(degrees), pitchCommand), force);
            AssertSame(air.DynamicPressure * MomentAt(Deg2Rad(degrees), pitchCommand), moment);
        }

        [PlaneFact]
        public void IntakesDragAlongTheAirflow()
        {
            const double DRAG = 3;
            double angle = Deg2Rad(5);
            TablePlaneModel model = FilledModel();
            AirState air = AirAt(angle);
            model.IntakeDrag = new V3(DRAG, 0, 0);

            model.SettledLoads(air, V3.zero, Deployment.Clean, out V3 force, out _);

            V3 fromTheIntakes = force / air.DynamicPressure - ForceAt(angle, 0);
            double drag = DRAG * Cos(angle);
            AssertSame(new V3(-drag * Cos(angle), 0, -drag * Sin(angle)), fromTheIntakes);
        }

        [PlaneFact]
        public void IntakesThatFaceBackwardsDontDrag()
        {
            TablePlaneModel model = FilledModel();
            AirState air = AirAt(0);
            model.IntakeDrag = new V3(-3, 0, 0);

            model.SettledLoads(air, V3.zero, Deployment.Clean, out V3 force, out _);

            AssertSame(air.DynamicPressure * ForceAt(0, 0), force);
        }

        [PlaneTheory]
        [InlineData(-60, -20)]
        [InlineData(80, 45)]
        public void PastTheTableTheLastAngleCounts(double degrees, double lastDegrees)
        {
            TablePlaneModel model = FilledModel();
            AirState air = AirAt(Deg2Rad(degrees));

            model.SettledLoads(air, V3.zero, Deployment.Clean, out V3 force, out V3 moment);

            AssertSame(air.DynamicPressure * ForceAt(Deg2Rad(lastDegrees), 0), force);
            AssertSame(air.DynamicPressure * MomentAt(Deg2Rad(lastDegrees), 0), moment);
        }

        [PlaneFact]
        public void DampingIsAgainstThePitchRate()
        {
            const double PITCH_RATE = 0.2;
            const double LEVER_SQUARED = 9;

            TablePlaneModel model = FilledModel();
            model.PitchLeverSquared = LEVER_SQUARED;

            model.SettledLoads(AirAt(0.05), V3.zero, Deployment.Clean, out _, out V3 steady);
            model.SettledLoads(AirAt(0.05, PITCH_RATE), V3.zero, Deployment.Clean, out _, out V3 pitching);

            // a wing at the distance d meets the air at an angle changed by rate · d / speed, and its lift acts at that distance
            double pressure = AirAt(0.05).DynamicPressure;
            double expected = -pressure * LIFT_PER_RADIAN * LEVER_SQUARED * PITCH_RATE / SPEED;
            Assert.Equal(expected, pitching.y - steady.y, 9);
        }

        [PlaneFact]
        public void SurfacesFollowWithTheirLag()
        {
            TablePlaneModel model = FilledModel();
            model.StartCommand(V3.zero);
            var command = new V3(0.2, 0.5, -0.4);

            model.FollowCommand(command, LAG);

            double share = 1 - Exp(-1);
            AssertSame(share * command, model.ReachedCommand);
            Assert.Equal(share * command.x, model.Effectors[0].Action, 9);
            Assert.Equal(share * command.y, model.Effectors[1].Action, 9);
            Assert.Equal(share * command.z, model.Effectors[2].Action, 9);
        }

        [PlaneFact]
        public void PresentLoadsUseTheCommandReached()
        {
            TablePlaneModel model = FilledModel();
            model.StartCommand(new V3(0, 0.3, 0));
            AirState air = AirAt(0.05);

            model.PresentLoads(air, out _, out V3 moment);

            AssertSame(air.DynamicPressure * MomentAt(0.05, 0.3), moment);
        }

        [PlaneFact]
        public void SlopesAreTurnsPerCommand()
        {
            TablePlaneModel model = FilledModel();
            model.Airless.Torque = new V3(2, 4, 8);
            model.SetMomentPerCommand(0, new V3(10, 0, 1));
            model.SetMomentPerCommand(1, new V3(0, 12, 0));
            model.SetMomentPerCommand(2, new V3(-1, 0, 16));
            AirState air = AirAt(0.05);

            model.RefreshSlopes(air);

            double pressure = air.DynamicPressure;
            AssertSame(pressure * new V3(5, 0, 0.125), model.Effectors[0].Slope);
            AssertSame(pressure * new V3(0, 3, 0), model.Effectors[1].Slope);
            AssertSame(pressure * new V3(-0.5, 0, 2), model.Effectors[2].Slope);
            AssertSame(new V3(1, 0, 0), model.Effectors[3].Slope);
            AssertSame(new V3(0, 1, 0), model.Effectors[4].Slope);
            AssertSame(new V3(0, 0, 1), model.Effectors[5].Slope);
        }
    }
}
