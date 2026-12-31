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
    ///     Slows the rate loop when the turning rate keeps swinging around its target.  A craft that bends slowly does that:
    ///     its joints move at a speed near the loop's own, and the loop drives them.
    /// </summary>
    public sealed class BendingGuard
    {
        private const double MEMORY         = 2;
        private const double RECOVERY       = 0.05;
        private const double STRENGTH       = 2;
        private const double SMALLEST_SWING = 0.5 * PI / 180;

        /// <summary>A swing that lasts longer than this is a manoeuvre [s].</summary>
        private const double LONGEST_SWING = 1.5;

        /// <summary>A craft that diverges by itself needs a rate loop at least this much faster than its pole.</summary>
        private const double POLE_MARGIN = 1.2;

        private V3 _turningPoint    = V3.zero;
        private V3 _direction       = V3.zero;
        private V3 _extreme         = V3.zero;
        private V3 _swingTime       = V3.zero;
        private V3 _lastSwing       = V3.zero;
        private V3 _secondLastSwing = V3.zero;
        private V3 _thirdLastSwing  = V3.zero;

        private double _swinging;
        private double _share = 1;

        /// <summary>The rate gain to use, from its normal value down to 1 [1/s].</summary>
        public double RateGain(double normal, double pole)
        {
            double lowest = Clamp(POLE_MARGIN * pole, 1, normal);
            return Max(_share * normal, lowest);
        }

        /// <summary>
        ///     The rate loop takes over again, after a roll on the wheels for example.  Swings from before have nothing to do with those
        ///     that come.  The gain stays as it is, because the craft still bends as it did.
        /// </summary>
        public void Restart()
        {
            _swinging     = 0;
            _turningPoint = V3.zero;
            _direction    = V3.zero;
            _extreme      = V3.zero;
            _swingTime    = V3.zero;
            for (int axis = 0; axis < 3; axis++)
                ForgetSwings(axis);
        }

        /// <param name="error">Wanted minus measured rate [rad/s].</param>
        /// <param name="normal">The rate gain without this guard.</param>
        /// <param name="step">[s]</param>
        public void Update(V3 error, double normal, double step)
        {
            double swung = 0;
            for (int axis = 0; axis < 3; axis++)
                swung = Max(swung, SwingEndedNow(error[axis], axis, step));

            _swinging += swung - _swinging * step / MEMORY;
            double change = RECOVERY * (1 - _share) - STRENGTH * _swinging * _share;
            _share = Clamp(_share + change * step, 1 / normal, 1);
        }

        /// <summary>
        ///     When the error has turned back: the smallest of the last four swings, so that the few swings of a manoeuvre
        ///     don't count.  Otherwise 0.
        /// </summary>
        private double SwingEndedNow(double error, int axis, double step)
        {
            _swingTime[axis] += step;
            if (_swingTime[axis] > LONGEST_SWING)
                ForgetSwings(axis);

            double fromExtreme = error - _extreme[axis];
            bool goesOn = fromExtreme * _direction[axis] >= 0;
            if (goesOn)
            {
                _extreme[axis] = error;
                if (_direction[axis] == 0)
                    _direction[axis] = Sign(fromExtreme);
                return 0;
            }

            if (Abs(fromExtreme) < SMALLEST_SWING)
                return 0;

            double swing = Abs(_extreme[axis] - _turningPoint[axis]);
            double smallestBefore = Min(_lastSwing[axis], Min(_secondLastSwing[axis], _thirdLastSwing[axis]));
            double counted = Min(swing, smallestBefore);

            _thirdLastSwing[axis]  = _secondLastSwing[axis];
            _secondLastSwing[axis] = _lastSwing[axis];
            _lastSwing[axis]       = swing;

            _turningPoint[axis] = _extreme[axis];
            _extreme[axis]      = error;
            _direction[axis]    = Sign(fromExtreme);
            _swingTime[axis]    = 0;
            return counted;
        }

        private void ForgetSwings(int axis)
        {
            _lastSwing[axis]       = 0;
            _secondLastSwing[axis] = 0;
            _thirdLastSwing[axis]  = 0;
        }
    }
}
