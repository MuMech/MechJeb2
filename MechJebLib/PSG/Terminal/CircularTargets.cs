/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.PSG.Terminal
{
    /// <summary>
    ///     The Kepler terminals leave the point of insertion on the target orbit free, and their rows degenerate as the
    ///     target becomes circular.  At fixed energy |h| peaks on the circular orbit, so Kepler3's |h|^2/hT^2 - 1 row is
    ///     quadratic in the eccentricity there, the same as the h_z/|h| - cos(incT) row is in the tilt of an equatorial
    ///     target (see InclinationConstraints): a feasibility of tol only bounds the eccentricity by sqrt(tol).  Kepler4's
    ///     |e| - eccT row has no gradient at e = 0, and the argument of periapsis of Kepler5 and Kepler4Argp means nothing on
    ///     a circular orbit.  Nearly circular targets instead insert at the periapsis, with the FlightPathAngle4/5 rows at the
    ///     periapsis radius and velocity and zero flight path angle.  What that gives up over free insertion shrinks with the
    ///     eccentricity.
    /// </summary>
    internal static class CircularTargets
    {
        // Targets with an eccentricity below this insert at the periapsis.  The degenerate region scales like
        // sqrt(feasibility) which is ~1e-4 for the feasibilities the optimizer reaches, this leaves the same margin over that
        // as InclinationConstraints.
        private const double CIRCULAR_ECC = 1e-3;

        public static bool IsCircular(double eccT) => eccT < CIRCULAR_ECC;
    }
}
