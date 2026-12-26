/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;

namespace MechJebLib.Staging
{
    /// <summary>
    ///     The staging rules' part facts that the host reads through reflection (RealFuels, Procedural Fairings), where each
    ///     read may allocate. Set on a <see cref="SimVessel" /> as its <see cref="SimVessel.StagingFactReader" />, it is asked
    ///     only when a rule reaches the fact, once per <see cref="SimVesselPredicates" />.
    /// </summary>
    public interface IStagingFactReader
    {
        /// <summary>RealFuels' unstable ullage of the part's engine in use.</summary>
        bool UnstableUllage(SimPart part);

        /// <summary>KSP's ModuleEngines.IsUnrestartableDeadEngine() of the engine module.</summary>
        bool IsUnrestartableDeadEngine(SimModuleEngines engine);

        /// <summary>The Procedural Fairings decoupler is unfired, and the part it releases.</summary>
        bool IsUnfiredProceduralFairing(SimProceduralFairingDecoupler decoupler, out SimPart? decoupledPart);
    }

    /// <summary>
    ///     The facts of <see cref="IStagingFactReader" /> as the staging rules read them: from the vessel's reader, kept until
    ///     the vessel's <see cref="SimVessel.StagingFactGeneration" /> moves on; with no reader, the stored fact as it was set.
    /// </summary>
    public static class StagingFacts
    {
        public static bool UnstableUllage(SimPart p)
        {
            SimVessel v = p.Vessel;
            if (v.StagingFactReader is null || p.UnstableUllageGeneration == v.StagingFactGeneration)
                return p.UnstableUllageFact;

            p.UnstableUllageFact       = v.StagingFactReader.UnstableUllage(p);
            p.UnstableUllageGeneration = v.StagingFactGeneration;
            return p.UnstableUllageFact;
        }

        public static bool IsUnrestartableDeadEngineKsp(SimModuleEngines e)
        {
            SimVessel v = e.Part.Vessel;
            if (v.StagingFactReader is null || e.DeadEngineGeneration == v.StagingFactGeneration)
                return e.IsUnrestartableDeadEngineKspFact;

            e.IsUnrestartableDeadEngineKspFact = v.StagingFactReader.IsUnrestartableDeadEngine(e);
            e.DeadEngineGeneration             = v.StagingFactGeneration;
            return e.IsUnrestartableDeadEngineKspFact;
        }

        public static bool IsUnfired(SimProceduralFairingDecoupler d, out SimPart? decoupledPart)
        {
            SimVessel v = d.Part.Vessel;
            if (v.StagingFactReader != null && d.UnfiredGeneration != v.StagingFactGeneration)
            {
                d.IsUnfiredFact     = v.StagingFactReader.IsUnfiredProceduralFairing(d, out SimPart? part);
                d.DecoupledPartFact = part;
                d.UnfiredGeneration = v.StagingFactGeneration;
            }

            decoupledPart = d.DecoupledPartFact;
            return d.IsUnfiredFact;
        }
    }
}
