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
    ///     Lowers the gain when the commands turn back from tick to tick.  A craft whose controls are stronger than the model
    ///     says does that, and so does one that bends; a manoeuvre doesn't.
    /// </summary>
    public sealed class OscillationGuard
    {
        private const double MEMORY        = 0.5;
        private const double RECOVERY      = 0.2;
        private const double STRENGTH      = 40;
        private const double SMALLEST_MOVE = 1e-3;

        private V3     _lastMove = V3.zero;
        private double _turningBack;

        /// <summary>The share of the wanted change of acceleration to ask for.</summary>
        public double Gain { get; private set; } = 1;

        public void Update(V3 command, V3 last, double lowestGain, double step)
        {
            V3 move = command - last;
            double back = 0;
            for (int axis = 0; axis < 3; axis++)
            {
                if (move[axis] * _lastMove[axis] < 0)
                    back = Max(back, Min(Abs(move[axis]), Abs(_lastMove[axis])));
                if (Abs(move[axis]) > SMALLEST_MOVE)
                    _lastMove[axis] = move[axis];
            }

            _turningBack += (back - _turningBack) * Min(step / MEMORY, 1);
            double change = RECOVERY * (1 - Gain) - STRENGTH * _turningBack * Gain;
            Gain = Clamp(Gain + change * step, lowestGain, 1);
        }
    }
}
