/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     A craft whose aerodynamics come from predictions for the whole of it, too slow to be made when the laws ask: FAR's.
    ///     It keeps them in a table by angle of attack and pitch command, for flight without sideslip at the present Mach number,
    ///     with the effect of each command at the present attitude beside it.  Its owner makes the predictions and fills it.
    ///     The predictions take no turning rate, so the damping in pitch is an estimate from where the wings are.
    /// </summary>
    public sealed class TablePlaneModel : IPlaneAerodynamics
    {
        private static readonly double _firstAngle = Deg2Rad(-20);
        private static readonly double _angleStep  = Deg2Rad(2.5);

        /// <summary>From -20° to 45°.</summary>
        public const int ANGLES = 27;

        /// <summary>From -0.8 to 0.8: that is the share of the pitch command the craft model asks about.</summary>
        public const int PITCH_COMMANDS = 7;

        private const int NO_COMMAND = 3;

        // close together around 0: a canard far ahead turns the plane with a small command, and stalls with a larger one
        private static readonly double[] _pitchCommands = { -0.8, -0.4, -0.1, 0, 0.1, 0.4, 0.8 };

        private readonly V3[,] _force  = new V3[ANGLES, PITCH_COMMANDS];
        private readonly V3[,] _moment = new V3[ANGLES, PITCH_COMMANDS];

        private readonly V3[]              _momentPerCommand = new V3[3];
        private readonly LaggingEffector[] _surfaces;

        public readonly AirlessControls Airless = new AirlessControls();

        public List<Effector> Effectors { get; } = new List<Effector>();

        public V3 InverseInertia { get; set; }

        public double StalledShare { get; set; }

        public bool HasFlaps { get; set; }

        public Deployment Present { get; set; }

        /// <summary>The predictions are for the craft as it is.</summary>
        public bool Knows(Deployment deployment) => deployment.Flaps == Present.Flaps && deployment.BrakesOpen == Present.BrakesOpen;

        /// <summary>
        ///     The square of a wing's distance ahead of or behind the centre of mass, on average by the wings' areas [m²].  While the
        ///     plane pitches, the air meets a wing at another angle the farther away it is.
        /// </summary>
        public double PitchLeverSquared;

        /// <summary>
        ///     The drag of the engines' intakes, where the predictions leave it out: along the way they face, for a dynamic pressure of
        ///     1 kPa [kN].  With the air from another side it is the part along the velocity.
        /// </summary>
        public V3 IntakeDrag;

        /// <summary>The commands the surfaces have reached: roll, pitch, yaw.</summary>
        public V3 ReachedCommand { get; private set; }

        /// <param name="surfaceLag">That of every control surface [s].</param>
        public TablePlaneModel(double surfaceLag)
        {
            _surfaces = new[]
            {
                new LaggingEffector(surfaceLag) { Mix = V3.xaxis }, new LaggingEffector(surfaceLag) { Mix = V3.yaxis },
                new LaggingEffector(surfaceLag) { Mix = V3.zaxis }
            };
            Effectors.AddRange(_surfaces);
            Airless.AddTo(Effectors);
        }

        /// <summary>The direction the craft moves in, in body axes, for an entry of the table.</summary>
        public static V3 Direction(int angle)
        {
            double angleOfAttack = _firstAngle + angle * _angleStep;
            return new V3(Cos(angleOfAttack), 0, Sin(angleOfAttack));
        }

        /// <summary>The pitch command of an entry of the table.</summary>
        public static double PitchCommand(int pitchCommand) => _pitchCommands[pitchCommand];

        /// <summary>Force [kN] and moment [kN m] for a dynamic pressure of 1 kPa.</summary>
        public void SetLoads(int angle, int pitchCommand, V3 force, V3 moment)
        {
            _force[angle, pitchCommand]  = force;
            _moment[angle, pitchCommand] = moment;
        }

        /// <summary>The change of the moment for a full command about an axis, for a dynamic pressure of 1 kPa [kN m].</summary>
        /// <param name="axis">0 roll, 1 pitch, 2 yaw</param>
        /// <param name="moment">By the slope at the present attitude and commands</param>
        public void SetMomentPerCommand(int axis, V3 moment) => _momentPerCommand[axis] = moment;

        /// <summary>The surfaces are settled on this command.</summary>
        public void StartCommand(V3 command)
        {
            ReachedCommand = command;
            WriteActions();
        }

        /// <summary>Moves the surfaces for one step on their way to a command.</summary>
        public void FollowCommand(V3 command, double step)
        {
            double share = 1 - Exp(-step / _surfaces[0].Lag);
            ReachedCommand += share * (command - ReachedCommand);
            WriteActions();
            Airless.SetAction(command);
        }

        private void WriteActions()
        {
            _surfaces[0].Action = ReachedCommand.x;
            _surfaces[1].Action = ReachedCommand.y;
            _surfaces[2].Action = ReachedCommand.z;
        }

        /// <summary>The table is for the present position, whichever is asked about: see <see cref="Knows" />.</summary>
        public void SettledLoads(in AirState air, V3 command, Deployment deployment, out V3 force, out V3 moment)
        {
            AirLoads(air, command.y, out force, out moment);
            moment += Airless.Moment(command);
        }

        /// <summary>The loads of the air as the craft is now, to compare with what the game applied.</summary>
        public void PresentLoads(in AirState air, out V3 force, out V3 moment) => AirLoads(air, ReachedCommand.y, out force, out moment);

        private void AirLoads(in AirState air, double pitchCommand, out V3 force, out V3 moment)
        {
            double angle = Atan2(air.Velocity.z, air.Velocity.x);
            double anglePlace = Clamp((angle - _firstAngle) / _angleStep, 0, ANGLES - 1);
            int lowerAngle = Min((int)anglePlace, ANGLES - 2);
            double angleShare = anglePlace - lowerAngle;

            // past the table's commands, up to full, it goes on in a straight line
            double command = Clamp(pitchCommand, -1, 1);
            int lowerCommand = 0;
            while (lowerCommand < PITCH_COMMANDS - 2 && command >= _pitchCommands[lowerCommand + 1])
                lowerCommand++;
            double commandStep = _pitchCommands[lowerCommand + 1] - _pitchCommands[lowerCommand];
            double commandShare = (command - _pitchCommands[lowerCommand]) / commandStep;

            double pressure = air.DynamicPressure;
            force  = pressure * Interpolate(_force, lowerAngle, angleShare, lowerCommand, commandShare);
            moment = pressure * Interpolate(_moment, lowerAngle, angleShare, lowerCommand, commandShare);

            V3 direction = air.Velocity.normalized;
            double intakeDrag = pressure * Max(V3.Dot(IntakeDrag, direction), 0);
            force -= intakeDrag * direction;

            double speed = Max(air.Velocity.magnitude, 1);
            double damping = pressure * LiftPerAngle() * PitchLeverSquared / speed;
            moment.y -= damping * air.Rate.y;
        }

        /// <summary>The lift of 1 rad of angle of attack while the flow is attached, for a dynamic pressure of 1 kPa [kN].</summary>
        private double LiftPerAngle()
        {
            const int LOWER = 8;  // 0°
            const int HIGHER = 10; // 5°
            double moreLift = _force[LOWER, NO_COMMAND].z - _force[HIGHER, NO_COMMAND].z;
            return moreLift / ((HIGHER - LOWER) * _angleStep);
        }

        private static V3 Interpolate(V3[,] table, int lowerAngle, double angleShare, int lowerCommand, double commandShare)
        {
            V3 atLowerAngle = V3.Lerp(table[lowerAngle, lowerCommand], table[lowerAngle, lowerCommand + 1], commandShare);
            V3 atHigherAngle = V3.Lerp(table[lowerAngle + 1, lowerCommand], table[lowerAngle + 1, lowerCommand + 1], commandShare);
            return V3.Lerp(atLowerAngle, atHigherAngle, angleShare);
        }

        public void RefreshSlopes(in AirState air)
        {
            double pressure = air.DynamicPressure;
            for (int axis = 0; axis < 3; axis++)
                _surfaces[axis].Slope = V3.Scale(pressure * _momentPerCommand[axis], InverseInertia);
            Airless.RefreshSlopes(InverseInertia);
        }
    }
}
