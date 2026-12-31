/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>How long the gear of a plane has been down.</summary>
    internal sealed class GearClock
    {
        private double _isDownSince = double.PositiveInfinity;

        /// <summary>How many times the gear went down or in.</summary>
        public int Moves { get; private set; }

        /// <summary>Without a break until now.  0 when it is up [s].</summary>
        public double TimeDown { get; private set; }

        /// <summary>To call after each step.</summary>
        public void Follow(PlaneSimulator simulator)
        {
            bool wasDown = !double.IsPositiveInfinity(_isDownSince);
            if (simulator.GearDown != wasDown)
                Moves++;

            _isDownSince = simulator.GearDown ? Min(_isDownSince, simulator.Time) : double.PositiveInfinity;
            TimeDown     = Max(simulator.Time - _isDownSince, 0);
        }
    }
}
