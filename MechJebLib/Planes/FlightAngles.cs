/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>The angles, speed and load factors of the present tick, from the state [rad, m/s, g].</summary>
    public readonly struct FlightAngles
    {
        private const double SLOWEST = 1;

        public readonly double Speed;
        public readonly V3     BodyVelocity;

        public readonly double AngleOfAttack;

        /// <summary>Positive when the air comes from the right.</summary>
        public readonly double Sideslip;

        public readonly double ClimbAngle;

        /// <summary>Direction of flight over the ground, from north to the east.</summary>
        public readonly double Course;

        /// <summary>Bank about the velocity, positive to the right.</summary>
        public readonly double Bank;

        /// <summary>Force of air and engines over the weight: across the path in the plane of symmetry, to the right, along the path.</summary>
        public readonly double LoadFactor, SideLoad, Excess;

        public FlightAngles(in PlaneState state)
        {
            V3 velocity = state.Velocity;
            Speed        = Max(velocity.magnitude, SLOWEST);
            BodyVelocity = state.Attitude.conjugate * velocity;

            AngleOfAttack = Atan2(BodyVelocity.z, BodyVelocity.x);
            Sideslip      = SafeAsin(BodyVelocity.y / Speed);
            ClimbAngle    = SafeAsin(-velocity.z / Speed);
            Course        = Atan2(velocity.y, velocity.x);

            V3 along = velocity / Speed;
            V3 right = V3.Cross(V3.down, along).safeNormalized;
            V3 below = V3.Cross(along, right);
            V3 belly = state.Attitude * V3.down;
            Bank = Atan2(-V3.Dot(belly, right), V3.Dot(belly, below));

            V3 force = state.SpecificForce / state.Gravity;
            LoadFactor = force.x * Sin(AngleOfAttack) - force.z * Cos(AngleOfAttack);
            SideLoad   = force.y;
            Excess     = V3.Dot(force, BodyVelocity) / Speed;
        }
    }
}
