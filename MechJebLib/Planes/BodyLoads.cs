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
    ///     Drag and lift of everything but the wings, for flight without sideslip, in a table by angle of attack.  The game's
    ///     sum over all parts is too slow to be asked for each question of the craft model.
    /// </summary>
    public sealed class BodyLoads
    {
        private static readonly double _firstAngle = Deg2Rad(-25);
        private static readonly double _angleStep  = Deg2Rad(5);

        /// <summary>From -25° to 50°.</summary>
        public const int COUNT = 16;

        private readonly V3[] _force  = new V3[COUNT];
        private readonly V3[] _moment = new V3[COUNT];

        /// <summary>The direction the craft moves in, in body axes, for an entry of the table.</summary>
        public static V3 Direction(int index)
        {
            double angle = _firstAngle + index * _angleStep;
            return new V3(Cos(angle), 0, Sin(angle));
        }

        /// <summary>Force [kN] and moment [kN m] for a dynamic pressure of 1 kPa.</summary>
        public void Set(int index, V3 force, V3 moment)
        {
            _force[index]  = force;
            _moment[index] = moment;
        }

        public void AddLoads(in AirState air, ref V3 force, ref V3 moment)
        {
            double angle = Atan2(air.Velocity.z, air.Velocity.x);
            double place = Clamp((angle - _firstAngle) / _angleStep, 0, COUNT - 1);
            int below = Min((int)place, COUNT - 2);
            double share = place - below;

            double pressure = air.DynamicPressure;
            force  += pressure * V3.Lerp(_force[below], _force[below + 1], share);
            moment += pressure * V3.Lerp(_moment[below], _moment[below + 1], share);
        }
    }
}
