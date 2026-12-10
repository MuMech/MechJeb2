/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Utils;

namespace MechJebLib.FuelFlowSimulation.PartModules
{
    public class SimProceduralFairingDecoupler : SimPartModule
    {
        private static readonly ObjectPool<SimProceduralFairingDecoupler> _pool = new ObjectPool<SimProceduralFairingDecoupler>(New, m => m.Clear());

        public bool IsDecoupled = false;

        // the staging rules' unfired decoupler, as KSP has it: Procedural Fairings loaded, not decoupled, staging on for the
        // part; it releases its own part. Read through MechJebLib.Staging.StagingFacts.IsUnfired, which asks the vessel's
        // staging fact reader when there is one; with none, the facts as set
        public bool IsUnfiredFact;
        public SimPart? DecoupledPartFact;
        public int UnfiredGeneration = -1;

        public override void Dispose() => _pool.Release(this);

        public static SimProceduralFairingDecoupler Borrow(SimPart part)
        {
            SimProceduralFairingDecoupler decoupler = _pool.Borrow();
            decoupler.Part = part;
            return decoupler;
        }

        private static SimProceduralFairingDecoupler New() => new SimProceduralFairingDecoupler();

        // the updater sets IsDecoupled only when Procedural Fairings loaded correctly, and never for a staging manager, so a
        // pooled decoupler would otherwise keep the last vessel's value
        protected override void Clear()
        {
            base.Clear();
            IsDecoupled = false;
            IsUnfiredFact = false;
            DecoupledPartFact = null;
            UnfiredGeneration = -1;
        }

        public override string ToString()
        {
            List<string> fields = CommonFieldList();
            AddField(fields, "IsDecoupled", IsDecoupled, false);
            return ModuleLine("SimProceduralFairingDecoupler", fields);
        }
    }
}
