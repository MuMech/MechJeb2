/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;

namespace MechJebLib.Staging
{
    /// <summary>
    ///     What <see cref="SimVesselPredicates" /> keeps between its questions, reused so that a tick allocates nothing: the
    ///     answers per stage, kept until <see cref="Clear" />; the chosen payload fairings; and the buffers each tick fills again
    ///     (the engines, the active engines, the resources they burn, the parts the next stage drops, the drop of solids).
    /// </summary>
    public sealed class StagingPredicateCache
    {
        /// <summary>KSP's id of ElectricCharge, which no rule counts as a propellant or a tank's contents.</summary>
        public readonly int ElectricChargeId;

        public StagingPredicateCache(int electricChargeId) => ElectricChargeId = electricChargeId;

        // the answers per stage, which stay until Clear(): the staging controller clears them whenever it builds its vessel
        // again (the vessel or its staging sequence modified, or a part moved to another stage by KSP)
        internal readonly Dictionary<int, bool> HasEngines         = new Dictionary<int, bool>(16);
        internal readonly Dictionary<int, bool> FiresDecoupler     = new Dictionary<int, bool>(16);
        internal readonly Dictionary<int, bool> ReleasesClamps     = new Dictionary<int, bool>(16);
        internal readonly Dictionary<int, bool> HasStayingChutes   = new Dictionary<int, bool>(16);
        internal readonly Dictionary<int, bool> HasPayloadFairing  = new Dictionary<int, bool>(16);
        internal readonly Dictionary<int, bool> PayloadFairingOnly = new Dictionary<int, bool>(16);

        // the chosen payload fairings, by the parts' persistentIds (two docked copies of a craft share craftIDs): and those of
        // them that drop other parts with them
        internal readonly HashSet<uint> PayloadFairings     = new HashSet<uint>();
        internal readonly HashSet<uint> PayloadFairingDrops = new HashSet<uint>();

        // filled again on each tick past the stage limits (BeginTick)
        internal readonly List<SimModuleEngines> AllEngines         = new List<SimModuleEngines>(16);
        internal readonly List<SimModuleEngines> ActiveEngines      = new List<SimModuleEngines>(16);
        internal readonly List<int>              BurnedResources    = new List<int>(16);
        internal readonly List<SimPart>          DroppedInNextStage = new List<SimPart>(64);
        internal          bool                   DroppedInNextStageStale = true;
        internal          bool?                  DropSolids;

        /// <summary>
        ///     Forgets the answers per stage and the buffers of the last tick (which hold the parts of the vessel they were
        ///     filled from). The chosen payload fairings stay.
        /// </summary>
        public void Clear()
        {
            HasEngines.Clear();
            FiresDecoupler.Clear();
            ReleasesClamps.Clear();
            HasStayingChutes.Clear();
            HasPayloadFairing.Clear();
            PayloadFairingOnly.Clear();

            AllEngines.Clear();
            ActiveEngines.Clear();
            BurnedResources.Clear();
            DroppedInNextStage.Clear();
            DroppedInNextStageStale = true;
            DropSolids              = null;
        }

        /// <summary>No part is a chosen payload fairing any more.</summary>
        public void ClearPayloadFairings()
        {
            PayloadFairings.Clear();
            PayloadFairingDrops.Clear();
            HasPayloadFairing.Clear();
            PayloadFairingOnly.Clear();
        }

        /// <summary>
        ///     The part of this persistentId is a chosen payload fairing; one that drops other parts with it makes no fairing-only
        ///     stage. Called after <see cref="ClearPayloadFairings" />, which forgets the answers per stage that read the choice.
        /// </summary>
        public void AddPayloadFairing(uint persistentId, bool dropsOtherParts)
        {
            PayloadFairings.Add(persistentId);
            if (dropsOtherParts)
                PayloadFairingDrops.Add(persistentId);
        }
    }
}
