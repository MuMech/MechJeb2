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
    ///     The turning rate without the small constant error of the game's own.  The game measures a slow turn on a craft that
    ///     keeps its attitude, and the laws would hold the craft against it, a little off its load and its height.  The attitude
    ///     tells how much of the measured rate is real, slowly; the measured rate tells the rest at once.
    /// </summary>
    public sealed class TurningRate
    {
        private const double FILTER        = 2;
        private const double LARGEST_ERROR = 0.5 * PI / 180;

        /// <summary>A gap longer than this many steps starts again.</summary>
        private const double LONGEST_GAP = 1.5;

        private V3     _error = V3.zero;
        private V3     _lastMeasured;
        private Q3     _lastAttitude;
        private double _lastTime;
        private bool   _started;

        /// <param name="time">[s]</param>
        /// <param name="step">[s]</param>
        /// <param name="attitude">From body axes to north, east, down.</param>
        /// <param name="measured">The game's rate, in body axes [rad/s].</param>
        public V3 Correct(double time, double step, Q3 attitude, V3 measured)
        {
            bool follows = _started && time > _lastTime && time - _lastTime < LONGEST_GAP * step;
            if (follows)
            {
                V3 turned = RateBetween(_lastAttitude, attitude, time - _lastTime);
                V3 meanMeasured = 0.5 * (measured + _lastMeasured);
                V3 error = meanMeasured - turned;
                for (int axis = 0; axis < 3; axis++)
                {
                    // An attitude that jumps, as when the player controls from another part, tells nothing about the error.
                    double believable = Clamp(error[axis], -LARGEST_ERROR, LARGEST_ERROR);
                    _error[axis] += (believable - _error[axis]) * Min(step / FILTER, 1);
                }
            }

            _started      = true;
            _lastTime     = time;
            _lastAttitude = attitude;
            _lastMeasured = measured;
            return measured - _error;
        }

        private static V3 RateBetween(Q3 before, Q3 now, double time)
        {
            Q3 turn = before.conjugate * now;
            double sign = turn.w < 0 ? -1 : 1;
            double perSecond = 2 * sign / time;
            return new V3(perSecond * turn.x, perSecond * turn.y, perSecond * turn.z);
        }
    }
}
