/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Procedures
{
    /// <summary>The straight way down to a runway, for those who look at what stands in it.</summary>
    public interface IFinal
    {
        /// <summary>What is left of the final before the start of the runway [m].  0 when nothing is, or when it isn't known yet.</summary>
        double FinalLeft { get; }

        /// <summary>The height of the plane's centre of mass on the final [m].</summary>
        /// <param name="along">From the start of the runway, below 0 before it [m].</param>
        double HeightOnFinal(double along);
    }
}
