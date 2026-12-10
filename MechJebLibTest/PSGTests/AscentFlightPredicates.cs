/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Staging;

namespace MechJebLibTest.PSGTests
{
    /// <summary>
    ///     The staging rules' part questions, answered from an <see cref="AscentFlight" />'s stand-in engines and parts. The
    ///     stand-in has no launch clamps, parachutes, RCS ullage or failed-to-ignite engines: those answers are false. A stage
    ///     that drops a dead engine or an empty tank is staged by the last rule anyway, so that answer is false too.
    /// </summary>
    internal readonly struct AscentFlightPredicates : IStagingPredicates
    {
        private readonly AscentFlight _flight;

        public AscentFlightPredicates(AscentFlight flight) => _flight = flight;

        public void BeginTick() { }

        public bool DecouplesActiveOrIdleEngineOrTank(int stage) => _flight.DropsFueledEngine(stage);

        public bool ReleasesClamps(int stage) => false;

        public bool HasUnstableEngines(int stage) => false;

        public bool HasEnabledRcs() => false;

        public bool HasStayingChutes(int stage) => false;

        public bool HasActiveEngines(int stage) => _flight.HasActiveEngines();

        public bool HasPayloadFairing(int stage) => _flight.HasFairing(stage);

        public bool IsPayloadFairingOnlyStage(int stage) => _flight.IsFairingOnlyStage(stage);

        public bool HasEngines(int stage) => _flight.LightsEngines(stage);

        public bool FiresDecoupler(int stage) => _flight.Decouples(stage);

        public double LastNonZeroDVStageBurnTime() => _flight.LastNonZeroDVStageBurnTime();

        public bool DecouplesDeactivatedEngineOrTank(int stage) => false;

        public bool AnyFailedEngines() => false;
    }
}
