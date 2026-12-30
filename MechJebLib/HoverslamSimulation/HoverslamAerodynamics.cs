/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;

namespace MechJebLib.HoverslamSimulation
{
    /// <summary>
    ///     What the air does to the vessel in one stage of the landing, falling tail first: its drag, and the thrust its engines lose to
    ///     the pressure. SI units, and the pressure in kPa. A radius is a distance from the body's centre.
    /// </summary>
    public sealed class HoverslamAerodynamics
    {
        private readonly HoverslamAtmosphere _atmosphere;
        private readonly double[] _machs;
        private readonly double[] _bodyAreas;
        private readonly double[] _surfaceAreas;
        private readonly Func<double, double> _bodyDragFactor;
        private readonly double _groundPressure;
        private readonly double _groundThrustRatio;

        /// <param name="atmosphere">The air it falls through</param>
        /// <param name="machs">The Mach numbers of the drag areas, increasing</param>
        /// <param name="bodyAreas">The drag areas (Cd × area, m²) that <paramref name="bodyDragFactor" /> multiplies</param>
        /// <param name="surfaceAreas">The drag areas that it doesn't</param>
        /// <param name="bodyDragFactor">Stock's pseudo-Reynolds factor, from the density times the airspeed</param>
        /// <param name="groundPressure">The pressure at the landing site</param>
        /// <param name="groundThrustRatio">The thrust there over the thrust in vacuum</param>
        public HoverslamAerodynamics(HoverslamAtmosphere atmosphere, double[] machs, double[] bodyAreas, double[] surfaceAreas,
            Func<double, double> bodyDragFactor, double groundPressure, double groundThrustRatio)
        {
            _atmosphere        = atmosphere;
            _machs             = machs;
            _bodyAreas         = bodyAreas;
            _surfaceAreas      = surfaceAreas;
            _bodyDragFactor    = bodyDragFactor;
            _groundPressure    = groundPressure;
            _groundThrustRatio = groundThrustRatio;
        }

        /// <summary>The drag, in N.</summary>
        public double Drag(double radius, double airspeed)
        {
            double density = _atmosphere.Density(radius);
            if (density <= 0)
                return 0;

            double mach = airspeed / _atmosphere.SpeedOfSound(radius);
            double area = AtMach(_bodyAreas, mach) * _bodyDragFactor(density * airspeed) + AtMach(_surfaceAreas, mach);
            return 0.5 * density * airspeed * airspeed * area;
        }

        /// <summary>The thrust over the thrust in vacuum, at the same mass flow: it falls evenly with the pressure.</summary>
        public double ThrustRatio(double radius)
        {
            if (_groundPressure <= 0)
                return 1;

            double lostAtTheGround = 1 - _groundThrustRatio;
            return 1 - lostAtTheGround * _atmosphere.Pressure(radius) / _groundPressure;
        }

        // straight lines between the Mach numbers, and the value at the edge outside them
        private double AtMach(double[] areas, double mach)
        {
            if (mach <= _machs[0])
                return areas[0];

            for (int i = 1; i < _machs.Length; i++)
            {
                if (mach > _machs[i])
                    continue;

                double fraction = (mach - _machs[i - 1]) / (_machs[i] - _machs[i - 1]);
                return areas[i - 1] + fraction * (areas[i] - areas[i - 1]);
            }

            return areas[_machs.Length - 1];
        }
    }
}
