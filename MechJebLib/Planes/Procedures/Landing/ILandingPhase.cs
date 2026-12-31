/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLib.Planes.Procedures
{
    /// <summary>The phases of a landing.  What an <see cref="ILandingPhase" /> answers.</summary>
    public enum LandingPhase
    {
        /// <summary>Too slow for the thin air: the plane falls until the wings carry it.</summary>
        WAITING,
        TO_THE_FINAL,

        /// <summary>The runway is out of reach: the plane flies towards it as far as it can.</summary>
        SHORT,
        FINAL,
        FLARE,
        ROLLOUT,
        GO_AROUND,
        LANDED
    }

    /// <summary>One phase of a landing, with or without an engine.</summary>
    public interface ILandingPhase
    {
        /// <summary>The phase begins, perhaps not for the first time: nothing is left of what it knew.</summary>
        void Start(in PlaneState state, LandingContext landing);

        /// <summary>Changes the targets for this physics step, and the configuration in the context.</summary>
        /// <returns>The phase of the next physics step.</returns>
        LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets);
    }
}
