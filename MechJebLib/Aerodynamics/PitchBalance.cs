/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;

namespace MechJebLib.Aerodynamics
{
    /// <summary>What the air and the controls do to a vessel at an angle of attack, in one airflow. Angles are in degrees.</summary>
    public sealed class PitchBalance
    {
        /// <summary>
        ///     The disturbance a vessel must come back from. The push of the air grows with the angle: a craft that holds its attitude
        ///     exactly can still be lost to a few degrees.
        /// </summary>
        public const double DISTURBANCE = 5;

        /// <summary>
        ///     How far from an angle the vessel can settle and still hold it. The angles to try are whole degrees: one of them is this close
        ///     to any balance.
        /// </summary>
        private const double HELD_WITHIN = 1;

        // between two angles tried in the search for the one held, and how far it goes either way
        private const double SEARCH_STEP  = 5;
        private const double SEARCH_RANGE = 90;

        // each one halves the step the angle is in
        private const int BISECTIONS = 5;

        private readonly Func<double, PitchMoments> _momentsAt;

        // working out the moments is costly, and the command is mostly asked for at the angle just found to be held
        private double       _lastAngle = double.NaN;
        private PitchMoments _lastMoments;

        /// <param name="momentsAt">The moments at an angle of attack</param>
        public PitchBalance(Func<double, PitchMoments> momentsAt) => _momentsAt = momentsAt;

        /// <summary>
        ///     The angle the vessel ends up at when it is asked for one that its controls may not hold: the first that holds, from
        ///     <paramref name="asked" /> the way the moment pushes the vessel, or the one where the moment changes side. When there is none
        ///     within 90°, the vessel turns on through it, and this is <paramref name="asked" />.
        /// </summary>
        public double HeldAngle(double asked)
        {
            int push = PushAt(asked);
            if (push == 0)
                return asked;

            double pushed = asked;
            double held   = asked + push * SEARCH_STEP;
            while (IsInRange(held) && PushAt(held) == push)
            {
                pushed = held;
                held  += push * SEARCH_STEP;
            }

            if (!IsInRange(held))
                return asked;

            for (int i = 0; i < BISECTIONS; i++)
            {
                double middle = 0.5 * (pushed + held);
                if (PushAt(middle) == push)
                    pushed = middle;
                else
                    held = middle;
            }

            return held;

            bool IsInRange(double angle) => Math.Abs(angle - asked) <= SEARCH_RANGE;
        }

        /// <summary>
        ///     The pitch command that holds the vessel at this angle, from -1 to 1: where its whole moment is zero, with the moment taken as
        ///     straight between the three commands it is known at. When no command balances it, the full command that leaves the least
        ///     moment. 0 when no control works.
        /// </summary>
        public double Command(double angle)
        {
            PitchMoments moments = MomentsAt(angle);
            double neutral = moments.Neutral;

            bool controlled = moments.AtPitchUp < moments.AtPitchDown;
            if (neutral == 0 || !controlled)
                return 0;

            bool pitchUpBalances = neutral * moments.AtPitchUp <= 0;
            if (pitchUpBalances)
                return neutral / (neutral - moments.AtPitchUp);

            bool pitchDownBalances = neutral * moments.AtPitchDown <= 0;
            if (pitchDownBalances)
                return -neutral / (neutral - moments.AtPitchDown);

            return Math.Abs(moments.AtPitchUp) < Math.Abs(moments.AtPitchDown) ? 1 : -1;
        }

        /// <summary>
        ///     The air and the controls bring the vessel back towards this angle from a disturbance either way. It can settle off it, by less
        ///     than the disturbance: a stable capsule without controls stays where its own balance is.
        /// </summary>
        public bool ComesBack(double angle)
        {
            bool comesBackFromBelow = MomentsAt(angle - DISTURBANCE).AtPitchUp < 0;
            bool comesBackFromAbove = MomentsAt(angle + DISTURBANCE).AtPitchDown > 0;
            return comesBackFromBelow && comesBackFromAbove;
        }

        /// <summary>The vessel comes back to this angle (<see cref="ComesBack" />), and settles at it.</summary>
        public bool Holds(double angle)
        {
            bool settlesTooLow  = MomentsAt(angle - HELD_WITHIN).AtPitchUp > 0;
            bool settlesTooHigh = MomentsAt(angle + HELD_WITHIN).AtPitchDown < 0;
            return !settlesTooLow && !settlesTooHigh && ComesBack(angle);
        }

        // Which way the moment turns the vessel: 1 towards a larger angle, -1 towards a smaller one, 0 when the controls hold it
        private int PushAt(double angle)
        {
            PitchMoments moments = MomentsAt(angle);
            if (moments.AtPitchUp > 0)
                return -1;
            if (moments.AtPitchDown < 0)
                return 1;
            return 0;
        }

        private PitchMoments MomentsAt(double angle)
        {
            if (angle != _lastAngle)
            {
                _lastMoments = _momentsAt(angle);
                _lastAngle   = angle;
            }

            return _lastMoments;
        }
    }
}
