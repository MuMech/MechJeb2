/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Aerodynamics
{
    /// <summary>When an airbrake may be open, when a landing opens one, and from when a simulated one brakes.</summary>
    public class AirbrakeOpening
    {
        private readonly double _temperatureLimit;
        private readonly double _travelTime;

        private bool   _opened;
        private double _brakesFrom;

        /// <param name="temperatureLimit">What its skin stands once open, in K, or 0 or less when opening it doesn't lower that</param>
        /// <param name="travelTime">From shut to open, in s</param>
        public AirbrakeOpening(double temperatureLimit, double travelTime)
        {
            _temperatureLimit = temperatureLimit;
            _travelTime       = travelTime;
        }

        /// <summary>
        ///     The airbrake stands this temperature once open. In the air around a vessel that gets slower it then stays safe: that air only
        ///     gets cooler.
        /// </summary>
        /// <param name="temperatureLimit">As in the constructor</param>
        /// <param name="temperature">Of the air around the vessel, with its shock, or of the airbrake's skin, in K</param>
        public static bool IsCoolEnough(double temperatureLimit, double temperature)
        {
            bool losesNothing = temperatureLimit <= 0;
            return losesNothing || temperature < temperatureLimit;
        }

        /// <summary>Both the air around it and its own skin are below what it stands open.</summary>
        /// <param name="temperatureLimit">As in the constructor</param>
        /// <param name="airTemperature">Of the air around the vessel, with its shock, in K</param>
        /// <param name="skinTemperature">Of the airbrake's skin, in K</param>
        public static bool CanOpen(double temperatureLimit, double airTemperature, double skinTemperature)
        {
            bool airIsCool = IsCoolEnough(temperatureLimit, airTemperature);
            bool skinIsCool = IsCoolEnough(temperatureLimit, skinTemperature);
            return airIsCool && skinIsCool;
        }

        /// <summary>A <see cref="Step" /> with these values would open it, or be the first where it brakes.</summary>
        public bool WillChange(double externalTemperature, bool slowingDown, double time)
        {
            if (_opened)
                return !Brakes && time >= _brakesFrom;

            return slowingDown && IsCoolEnough(_temperatureLimit, externalTemperature);
        }

        /// <summary>
        ///     Opens it once the air is cool enough. It stays open. The temperature of its skin isn't simulated: with a skin that is still
        ///     hot it opens earlier here than where <see cref="CanOpen" /> decides.
        /// </summary>
        /// <param name="externalTemperature">Of the air around the vessel, with its shock, in K</param>
        /// <param name="slowingDown">The vessel comes down through the air, slower and slower</param>
        /// <param name="time">In s</param>
        public void Step(double externalTemperature, bool slowingDown, double time)
        {
            if (!_opened && slowingDown && IsCoolEnough(_temperatureLimit, externalTemperature))
            {
                _opened     = true;
                _brakesFrom = time + 0.5 * _travelTime;
            }

            Brakes = _opened && time >= _brakesFrom;
        }

        /// <summary>It counts as fully open: from halfway through its travel, in place of an angle that grows.</summary>
        public bool Brakes { get; private set; }
    }
}
