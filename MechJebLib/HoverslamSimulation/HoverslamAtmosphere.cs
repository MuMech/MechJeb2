/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using static MechJebLib.Utils.Statics;

namespace MechJebLib.HoverslamSimulation
{
    /// <summary>
    ///     The air over a landing site, sampled at even steps from sea level to the top of the atmosphere. Nothing changes it once it is
    ///     made, so any thread can read it. SI units, and the pressure in kPa. A radius is a distance from the body's centre.
    /// </summary>
    public sealed class HoverslamAtmosphere
    {
        private readonly double _bodyRadius;
        private readonly double _depth;

        private readonly double[] _density;
        private readonly double[] _pressure;
        private readonly double[] _speedOfSound;

        /// <param name="bodyRadius">The altitudes count from here</param>
        /// <param name="depth">The altitude of the top of the atmosphere</param>
        /// <param name="samples">How many altitudes to sample, at least 2</param>
        /// <param name="airAt">The density, pressure and speed of sound at an altitude</param>
        public HoverslamAtmosphere(double bodyRadius, double depth, int samples,
            Func<double, (double density, double pressure, double speedOfSound)> airAt)
        {
            _bodyRadius   = bodyRadius;
            _depth        = depth;
            _density      = new double[samples];
            _pressure     = new double[samples];
            _speedOfSound = new double[samples];

            for (int i = 0; i < samples; i++)
            {
                double altitude = depth * i / (samples - 1);
                (_density[i], _pressure[i], _speedOfSound[i]) = airAt(altitude);
            }
        }

        /// <summary>0 above the atmosphere.</summary>
        public double Density(double radius) => IsAbove(radius) ? 0 : AtRadius(_density, radius);

        /// <summary>0 above the atmosphere.</summary>
        public double Pressure(double radius) => IsAbove(radius) ? 0 : AtRadius(_pressure, radius);

        /// <summary>Above the atmosphere, the one at its top.</summary>
        public double SpeedOfSound(double radius) => AtRadius(_speedOfSound, radius);

        private bool IsAbove(double radius) => radius - _bodyRadius >= _depth;

        private double AtRadius(double[] samples, double radius)
        {
            double fraction = Clamp01((radius - _bodyRadius) / _depth);
            double position = fraction * (samples.Length - 1);
            int below = Math.Min((int)position, samples.Length - 2);
            return samples[below] + (position - below) * (samples[below + 1] - samples[below]);
        }
    }
}
