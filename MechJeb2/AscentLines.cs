/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using KSP.Localization;
using MechJebLib.PSG;

namespace MuMech
{
    /// <summary>
    ///     The lines both ascent autopilots put under the Ascent window's phase strip (IAscentAutopilot.FillLines), each a whole
    ///     statement of about 40 characters in English, so that it fits on one line.
    /// </summary>
    internal static class AscentLines
    {
        /// <summary>How many lines a phase has: what it does, the number to watch, what comes next.</summary>
        internal const int COUNT = 3;

        internal static void Clear(string[] lines)
        {
            for (int i = 0; i < lines.Length; i++) lines[i] = null;
        }

        /// <summary>"85 m/s, TWR 1.60"</summary>
        internal static string SpeedTwr(VesselState vs) =>
            Localizer.Format("#MechJeb_NewUI_AscentLineSpeedTwr", vs.SpeedSurface.ToString("F0"),
                (vs.LocalGravity > 0 ? vs.MaxThrustAcceleration / vs.LocalGravity : 0).ToString("F2"));

        /// <summary>"Orbit now 80 × 121 km": the periapsis, which is under the surface for most of the ascent, then the apoapsis.</summary>
        internal static string OrbitNow(Orbit o) =>
            Localizer.Format("#MechJeb_NewUI_AscentLineOrbitNow", (o.PeA / 1000).ToString("F0"), (o.ApA / 1000).ToString("F0"));

        /// <summary>"Target 120 × 120 km, 2.9°"</summary>
        internal static string Target(double periapsis, double apoapsis, double inclination) =>
            Localizer.Format("#MechJeb_NewUI_AscentLineTarget", (periapsis / 1000).ToString("F0"), (apoapsis / 1000).ToString("F0"),
                inclination.ToString("0.#"));

        /// <summary>"Liftoff in 45s" while a countdown runs, else null.</summary>
        internal static string LiftoffIn(MechJebModuleLaunchCountdown countdown) =>
            countdown.Active && countdown.TMinus > 0
                ? Localizer.Format("#MechJeb_NewUI_AscentLineLiftoffIn", GuiUtils.TimeToDHMS(Math.Ceiling(countdown.TMinus)))
                : null;

        /// <summary>
        ///     The first PSG solve's step as it runs: "15s of at most 2m 00s, iteration 225". The step's name is on the pips row under
        ///     these lines.
        /// </summary>
        internal static string SolveStep(SolveProgress p) =>
            double.IsInfinity(p.PassLimitSeconds)
                ? Localizer.Format("#MechJeb_NewUI_AscentLineSolveStepNoLimit", GuiUtils.TimeToDHMS((int)p.PassSeconds), p.Iterations)
                : Localizer.Format("#MechJeb_NewUI_AscentLineSolveStep", GuiUtils.TimeToDHMS((int)p.PassSeconds),
                    GuiUtils.TimeToDHMS((int)p.PassLimitSeconds), p.Iterations);
    }
}
