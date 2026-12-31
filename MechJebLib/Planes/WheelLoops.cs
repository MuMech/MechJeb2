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
    ///     Controls a plane that rolls on its wheels: the nose at an angle, the wings level, and a course by wheel and rudder.
    ///     The ground carries what turns the plane about roll and yaw, so the measured acceleration there tells nothing about the
    ///     controls.  Those two commands are found from neutral.
    /// </summary>
    public sealed class WheelLoops
    {
        private const double PITCH_GAIN  = 1;
        private const double BANK_GAIN   = 1;
        private const double COURSE_GAIN = 1;
        private const double RATE_GAIN   = 2;

        /// <summary>
        ///     How far the front wheel turns for a turning rate that is missing [s].  A plane has little weight on it, so at speed it
        ///     turns in slowly.
        /// </summary>
        private const double STEERING_GAIN = 0.3;

        /// <summary>
        ///     The most that the wheel turns the plane in answer, over the turning rate that is missing.  The same angle turns it faster
        ///     at a higher speed: with much more than this the wheel goes from side to side.
        /// </summary>
        private const double LARGEST_ANSWER = 3.5;

        /// <summary>How fast the wheel and the rudder learn what a steady pull to a side takes [1/s].</summary>
        private const double TRIM_GAIN = 1.5;

        /// <summary>The most yaw that the rudder learns to hold [rad/s²].</summary>
        private const double LARGEST_RUDDER_TRIM = 0.5;

        /// <summary>A slower plane steers as if it had this speed [m/s].</summary>
        private const double SLOWEST_TO_STEER = 5;

        /// <summary>The time in which the elevator goes back to neutral once the nose wheel carries [s].</summary>
        private const double TO_NEUTRAL = 1;

        private readonly CommandSolver _solver;

        private double _lastPitchRate;

        /// <summary>[rad]</summary>
        private double _steeringTrim;

        /// <summary>[rad/s²]</summary>
        private double _rudderTrim;
        private bool   _started;

        public WheelLoops(IPlaneAerodynamics aerodynamics)
        {
            _solver = new CommandSolver(aerodynamics.Effectors);
        }

        public void Start()
        {
            _started      = false;
            _steeringTrim = 0;
            _rudderTrim   = 0;
        }

        /// <summary>Changes the commands and the steering for this step.</summary>
        public void Update(in PlaneState state, in FlightAngles flight, in GuidanceTargets targets, in Undercarriage wheels,
            ref PlaneCommands commands)
        {
            double pitchAcceleration = _started ? (state.Rate.y - _lastPitchRate) / state.Step : 0;
            _lastPitchRate = state.Rate.y;
            _started       = true;

            V3 nose = state.Attitude * V3.forward;
            V3 rightWing = state.Attitude * V3.right;
            double pitchAngle = SafeAsin(-nose.z);
            double bank = SafeAsin(rightWing.z);

            double rollRate = -BANK_GAIN * bank;

            // a plane that hardly moves has no course, only a heading
            double course = flight.Speed < SLOWEST_TO_STEER ? Atan2(nose.y, nose.x) : flight.Course;
            double courseRate = targets.CourseRate + COURSE_GAIN * ClampPi(targets.Course - course);

            double missingYaw = courseRate - state.Rate.z;
            if (flight.Speed > SLOWEST_TO_STEER)
                _rudderTrim += TRIM_GAIN * RATE_GAIN * missingYaw * state.Step;
            _rudderTrim = Clamp(_rudderTrim, -LARGEST_RUDDER_TRIM, LARGEST_RUDDER_TRIM);

            V3 command = commands.Controls;
            command.x = CommandFromNeutral(command, CommandSolver.ROLL, RATE_GAIN * (rollRate - state.Rate.x));
            command.z = CommandFromNeutral(command, CommandSolver.YAW, RATE_GAIN * missingYaw + _rudderTrim);

            bool noseIsDown = state.NoseWheelTouches || targets.NoseRests;
            bool noseStaysDown = noseIsDown && targets.PitchAngle <= pitchAngle;
            if (noseStaysDown)
            {
                command.y -= command.y * Min(state.Step / TO_NEUTRAL, 1);
            }
            else
            {
                double pitchRate = Clamp(PITCH_GAIN * (targets.PitchAngle - pitchAngle), -targets.PitchRateLimit, targets.PitchRateLimit);
                double wanted = RATE_GAIN * (pitchRate - state.Rate.y);
                command.y = _solver.CommandForChange(command, CommandSolver.PITCH, wanted - pitchAcceleration);
            }

            commands.Controls = command;
            commands.Steering = targets.WheelsStraight ? 0 : Steer(state, flight.Speed, courseRate, wheels);
        }

        private double CommandFromNeutral(V3 command, int axis, double wantedAcceleration)
        {
            V3 neutral = command;
            neutral[axis] = 0;
            double changeToNeutral = _solver.Change(neutral, axis);
            return _solver.CommandForChange(command, axis, changeToNeutral + wantedAcceleration);
        }

        /// <summary>A plane whose front wheel is turned by an angle turns at speed · angle / wheelbase.</summary>
        private double Steer(in PlaneState state, double speed, double courseRate, in Undercarriage wheels)
        {
            if (wheels.SteeringRange <= 0)
                return 0;

            double anglePerRate = wheels.Wheelbase / Max(speed, SLOWEST_TO_STEER);
            double angle = courseRate * anglePerRate;
            double missingRate = courseRate - state.Rate.z;
            double gain = Min(STEERING_GAIN, LARGEST_ANSWER * anglePerRate);
            double more = gain * missingRate;

            if (speed > SLOWEST_TO_STEER)
                _steeringTrim += TRIM_GAIN * more * state.Step;

            double largestAngle = wheels.LargestSteeringAngle;
            _steeringTrim = Clamp(_steeringTrim, -largestAngle, largestAngle);
            double wantedAngle = Clamp(angle + more + _steeringTrim, -largestAngle, largestAngle);
            return wantedAngle / wheels.SteeringRange;
        }
    }
}
