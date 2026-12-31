/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;

namespace MechJebLib.Aerodynamics
{
    /// <summary>What the air does to a vessel, over the dynamic pressure.</summary>
    public struct AeroAreas
    {
        /// <summary>The force over the dynamic pressure, in m², in the vessel's frame.</summary>
        public V3 Force;

        /// <summary>The moment about the vessel's pitch axis over the dynamic pressure, in m³.</summary>
        public double PitchMoment;

        public static AeroAreas operator +(AeroAreas a, AeroAreas b) => new AeroAreas
        {
            Force       = a.Force + b.Force,
            PitchMoment = a.PitchMoment + b.PitchMoment
        };

        public static AeroAreas operator -(AeroAreas a, AeroAreas b) => new AeroAreas
        {
            Force       = a.Force - b.Force,
            PitchMoment = a.PitchMoment - b.PitchMoment
        };

        public static AeroAreas operator *(double factor, AeroAreas areas) => new AeroAreas
        {
            Force       = factor * areas.Force,
            PitchMoment = factor * areas.PitchMoment
        };

        internal static AeroAreas Mix(AeroAreas a, AeroAreas b, double weightOfB) => new AeroAreas
        {
            Force       = (1 - weightOfB) * a.Force + weightOfB * b.Force,
            PitchMoment = (1 - weightOfB) * a.PitchMoment + weightOfB * b.PitchMoment
        };
    }
}
