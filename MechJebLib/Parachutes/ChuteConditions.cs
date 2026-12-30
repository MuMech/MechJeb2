/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Parachutes
{
    /// <summary>What the parachutes, stock or from a mod, react to at one moment of the descent.</summary>
    public struct ChuteConditions
    {
        /// <summary>Above the ground, or the sea, in m.</summary>
        public double Altitude;

        /// <summary>Above sea level, in m. Only stock's parachutes read it.</summary>
        public double AltitudeASL;

        /// <summary>The pressure as stock's parachutes read it: they have their own number of kPa in one atm.</summary>
        public double PressurekPa;

        /// <summary>The same pressure as the mods' parachutes read it: one atm is the pressure at sea level on the home planet.</summary>
        public double PressureAtm;

        /// <summary>The vessel's external temperature, in K.</summary>
        public double Temperature;

        /// <summary>In m/s, positive up. Only the mods' parachutes read it.</summary>
        public double VerticalSpeed;

        /// <summary>Only stock's parachutes read it.</summary>
        public double Mach;

        /// <summary>The air's, in kg/m³. Only stock's parachutes read it.</summary>
        public double Density;
    }
}
