/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Aerodynamics
{
    /// <summary>An airbrake that opens and shuts as it is asked to, but isn't open where the heat would destroy it.</summary>
    public sealed class HeatedAirbrake
    {
        /// <summary>One that the heat has shut opens again this far below its limit, so that it doesn't go back and forth [K].</summary>
        private const double MARGIN = 50;

        private readonly double _temperatureLimit;

        private bool _isShutByHeat;

        /// <param name="temperatureLimit">What its skin stands once open, in K, or 0 or less when opening it doesn't lower that</param>
        public HeatedAirbrake(double temperatureLimit)
        {
            _temperatureLimit = temperatureLimit;
        }

        public bool IsOpen { get; private set; }

        /// <param name="wantedOpen">What is asked of it</param>
        /// <param name="airTemperature">Of the air around the vessel, with its shock, in K</param>
        /// <param name="skinTemperature">Of the airbrake's skin, in K</param>
        public void Follow(bool wantedOpen, double airTemperature, double skinTemperature)
        {
            bool canOpen = AirbrakeOpening.CanOpen(_temperatureLimit, airTemperature, skinTemperature);
            bool hasCooledDown = AirbrakeOpening.CanOpen(_temperatureLimit, airTemperature + MARGIN, skinTemperature + MARGIN);
            if (IsOpen && !canOpen)
                _isShutByHeat = true;
            else if (hasCooledDown)
                _isShutByHeat = false;

            IsOpen = wantedOpen && canOpen && !_isShutByHeat;
        }
    }
}
