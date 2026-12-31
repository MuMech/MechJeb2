/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;

namespace MechJebLib.Planes
{
    /// <summary>What turns a craft without the air: reaction wheels, gimbals and thrusters together, one effector for each axis.</summary>
    public sealed class AirlessControls
    {
        private readonly ImmediateEffector _roll  = new ImmediateEffector { Mix = V3.xaxis };
        private readonly ImmediateEffector _pitch = new ImmediateEffector { Mix = V3.yaxis };
        private readonly ImmediateEffector _yaw   = new ImmediateEffector { Mix = V3.zaxis };

        /// <summary>For a full command about each axis [kN m].</summary>
        public V3 Torque;

        public void AddTo(List<Effector> effectors)
        {
            effectors.Add(_roll);
            effectors.Add(_pitch);
            effectors.Add(_yaw);
        }

        /// <summary>They follow at once, so they are where the last command put them.</summary>
        public void SetAction(V3 command)
        {
            _roll.Action  = command.x;
            _pitch.Action = command.y;
            _yaw.Action   = command.z;
        }

        public V3 Moment(V3 command) => V3.Scale(command, Torque);

        public void RefreshSlopes(V3 inverseInertia)
        {
            _roll.Slope  = new V3(Torque.x * inverseInertia.x, 0, 0);
            _pitch.Slope = new V3(0, Torque.y * inverseInertia.y, 0);
            _yaw.Slope   = new V3(0, 0, Torque.z * inverseInertia.z);
        }
    }
}
