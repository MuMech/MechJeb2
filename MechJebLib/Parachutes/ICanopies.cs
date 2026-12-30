/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;

namespace MechJebLib.Parachutes
{
    /// <summary>
    ///     The canopies of a parachute part of a mod: the landing autopilot asks them whether to open the part, and the landing simulation
    ///     steps them along the descent.
    /// </summary>
    public interface ICanopies
    {
        /// <summary>
        ///     The altitude, in m, below which the autopilot wants the part to open: it activates it earlier by the fall during the part's
        ///     timer, once that is safe and a canopy could open at once. 0: it never does.
        /// </summary>
        double AutopilotAltitude { get; set; }

        /// <summary>The highest altitude a canopy opens fully at, in m; 0 when none is left to slow the descent.</summary>
        double FullDeployAltitude { get; }

        /// <summary>The highest altitude a canopy can open at, in m; 0 when none is left to slow the descent.</summary>
        /// <param name="altitudeForPressure">The altitude, in m, where the air has a pressure in atm</param>
        double HighestOpeningAltitude(Func<double, double> altitudeForPressure);

        /// <summary>The drag area at touchdown, once every canopy left to slow the descent is fully open, in m².</summary>
        double LandingDragArea { get; }

        /// <summary>Whether a canopy would open at once if the part were activated now, and none that would is too hot for it.</summary>
        bool WouldOpenSafely(in ChuteConditions air);

        /// <summary>Whether a canopy opens, opens fully or is cut in these conditions, its timers aside. Changes nothing.</summary>
        bool WouldChange(in ChuteConditions air);

        /// <summary>Opens and cuts the canopies as these conditions make them. True while one is opening.</summary>
        bool Step(in ChuteConditions air, double time);

        /// <summary>The open canopies' areas times their drag coefficients, in m².</summary>
        double DragArea(double time);
    }
}
