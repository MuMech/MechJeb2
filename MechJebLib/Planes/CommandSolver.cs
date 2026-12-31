/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     Finds the commands that change the angular acceleration by a wanted amount, from where the effectors are now.
    ///     Pitch comes first: roll and yaw get only what doesn't take from it.
    /// </summary>
    public sealed class CommandSolver
    {
        public const int ROLL  = 0;
        public const int PITCH = 1;
        public const int YAW   = 2;

        private const int    HALVINGS_OF_INTERVAL = 14;
        private const int    HALVINGS_OF_COMMAND  = 6;
        private const double ACCEPTED_LOSS        = 0.02;
        private const double SMALLEST_CHANGE      = 0.05;
        private const double SMALLEST_SHARE       = 1e-6;

        /// <summary>[rad/s²]</summary>
        private const double SMALLEST_EFFECT      = 1e-6;

        private readonly List<Effector> _effectors;

        public CommandSolver(List<Effector> effectors)
        {
            _effectors = effectors;
        }

        /// <param name="wanted">Wanted change of the angular acceleration [rad/s²].</param>
        /// <param name="last">The commands of the last tick.</param>
        public V3 Solve(V3 wanted, V3 last)
        {
            V3 command = last;
            command.y = CommandForChange(command, PITCH, wanted.y);
            command.x = CommandForChange(command, ROLL, wanted.x);
            command   = ProtectPitch(command, ROLL, wanted.y);
            command.z = CommandForChange(command, YAW, wanted.z);
            command   = ProtectPitch(command, YAW, wanted.y);
            return command;
        }

        /// <summary>The change of angular acceleration about an axis once the effectors have followed these commands.</summary>
        public double Change(V3 command, int axis)
        {
            double change = 0;
            for (int i = 0; i < _effectors.Count; i++)
            {
                Effector effector = _effectors[i];
                if (effector.Stuck)
                    continue;
                double reached = effector.Reached(effector.Target(command));
                double moved = effector.EffectiveAction(reached) - effector.EffectiveAction(effector.Action);
                change += effector.Slope[axis] * moved;
            }

            return change;
        }

        /// <summary>
        ///     The roll acceleration that can be had to either side without taking from the pitch the plane has now [rad/s²].
        /// </summary>
        public double RollAuthority(V3 last)
        {
            var straight = new V3(0, last.y, 0);
            double pitch = Change(straight, PITCH);
            double still = Change(straight, ROLL);

            V3 right = ProtectPitch(new V3(1, last.y, 0), ROLL, pitch);
            V3 left = ProtectPitch(new V3(-1, last.y, 0), ROLL, pitch);
            double toTheRight = Change(right, ROLL) - still;
            double toTheLeft = still - Change(left, ROLL);
            return Max(Min(toTheRight, toTheLeft), 0);
        }

        /// <summary>
        ///     The pitch acceleration that is left, from what the plane has now to the end of the command: nose up or nose down
        ///     [rad/s²].
        /// </summary>
        public double PitchAuthority(V3 last, bool noseUp)
        {
            FindExtremes(last, PITCH, out _, out double least, out _, out double most);
            return Max(noseUp ? most : -least, 0);
        }

        /// <summary>How fast the angular acceleration about an axis can change [rad/s³].</summary>
        public double Quickness(int axis)
        {
            double sum = 0;
            for (int i = 0; i < _effectors.Count; i++)
            {
                Effector effector = _effectors[i];
                double direction = Sign(effector.Mix[axis] * effector.Authority);
                sum += effector.Slope[axis] * direction * effector.Quickness;
            }

            return Abs(sum);
        }

        /// <summary>
        ///     The command on one axis that gives the wanted change, with the other two as they are.  Out of reach, the command
        ///     that comes nearest.  0 when nothing answers to this axis.
        /// </summary>
        public double CommandForChange(V3 command, int axis, double wanted)
        {
            FindExtremes(command, axis, out double low, out double least, out double high, out double most);
            if (most - least < SMALLEST_EFFECT)
                return 0;
            if (wanted <= least)
                return low;
            if (wanted >= most)
                return high;

            for (int i = 0; i < HALVINGS_OF_INTERVAL; i++)
            {
                double middle = 0.5 * (low + high);
                command[axis] = middle;
                if (Change(command, axis) < wanted)
                    low = middle;
                else
                    high = middle;
            }

            return 0.5 * (low + high);
        }

        /// <summary>
        ///     The commands with the lowest and the highest change.  The change is made of straight pieces that meet where an
        ///     effector reaches its end or stalls, so only those points and the two ends of the command can be extremes.
        /// </summary>
        private void FindExtremes(V3 command, int axis, out double atLeast, out double least, out double atMost, out double most)
        {
            command[axis] = -1;
            atLeast       = atMost = -1;
            least         = most   = Change(command, axis);
            Compare(command, axis, 1, ref atLeast, ref least, ref atMost, ref most);

            for (int i = 0; i < _effectors.Count; i++)
            {
                double share = _effectors[i].Mix[axis];
                if (Abs(share) < SMALLEST_SHARE)
                    continue;

                command[axis] = 0;
                double others = V3.Dot(_effectors[i].Mix, command);
                Compare(command, axis, (1 - others) / share, ref atLeast, ref least, ref atMost, ref most);
                Compare(command, axis, (-1 - others) / share, ref atLeast, ref least, ref atMost, ref most);

                double authority = _effectors[i].Authority;
                if (Abs(authority) < SMALLEST_SHARE)
                    continue;
                double mixedForLeast = (_effectors[i].LeastUseful - _effectors[i].Deployed) / authority;
                double mixedForMost = (_effectors[i].MostUseful - _effectors[i].Deployed) / authority;
                Compare(command, axis, (mixedForLeast - others) / share, ref atLeast, ref least, ref atMost, ref most);
                Compare(command, axis, (mixedForMost - others) / share, ref atLeast, ref least, ref atMost, ref most);
            }
        }

        private void Compare(V3 command, int axis, double value, ref double atLeast, ref double least, ref double atMost, ref double most)
        {
            if (Abs(value) > 1)
                return;

            command[axis] = value;
            double change = Change(command, axis);
            if (change < least)
            {
                least   = change;
                atLeast = value;
            }

            if (change > most)
            {
                most   = change;
                atMost = value;
            }
        }

        /// <summary>
        ///     Lowers the command of another axis until pitch gets as near to its wanted change as it would without that command.
        ///     Surfaces that serve two axes can't give both once they are near their end.
        /// </summary>
        private V3 ProtectPitch(V3 command, int otherAxis, double wantedPitch)
        {
            V3 without = command;
            without[otherAxis] = 0;
            without.y          = CommandForChange(without, PITCH, wantedPitch);
            double accepted = PitchMiss(without, wantedPitch) + ACCEPTED_LOSS * Max(Abs(wantedPitch), SMALLEST_CHANGE);

            for (int i = 0; i < HALVINGS_OF_COMMAND; i++)
            {
                command.y = CommandForChange(command, PITCH, wantedPitch);
                if (PitchMiss(command, wantedPitch) <= accepted)
                    return command;
                command[otherAxis] *= 0.5;
            }

            return without;
        }

        private double PitchMiss(V3 command, double wantedPitch) => Abs(Change(command, PITCH) - wantedPitch);
    }
}
