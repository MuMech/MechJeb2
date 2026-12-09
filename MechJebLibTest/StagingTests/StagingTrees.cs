/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;

namespace MechJebLibTest.StagingTests
{
    /// <summary>
    ///     The staging facts that SimVesselManager(fillStagingFacts: true) fills from KSP and the test vessels don't have: the
    ///     part tree (Parent, Children) from the Links, and each decoupler's IsUnfired and DecoupledPart by KspPartFacts' rules.
    /// </summary>
    public static class StagingTrees
    {
        public static SimVessel FillStagingTree(SimVessel v)
        {
            foreach (SimPart p in v.Parts)
            {
                p.Parent = null;
                p.Children.Clear();
            }

            SimPart root = v.Parts[0];
            foreach (SimPart p in v.Parts)
                if (p.IsRoot)
                {
                    root = p;
                    break;
                }

            // the Links are the tree's edges: walked from the root, a part's links but its parent are its children
            var queue = new Queue<SimPart>();
            var seen = new HashSet<SimPart> { root };
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                SimPart p = queue.Dequeue();
                foreach (SimPart l in p.Links)
                {
                    if (!seen.Add(l))
                        continue;
                    l.Parent = p;
                    p.Children.Add(l);
                    queue.Enqueue(l);
                }
            }

            foreach (SimPart p in v.Parts)
                FillDecouplers(p);

            return v;
        }

        // KspPartFacts.IsUnfiredDecoupler on the Sim modules
        public static void FillDecouplers(SimPart p)
        {
            foreach (SimPartModule m in p.Modules)
                switch (m)
                {
                    case SimModuleDecouple d:
                        d.IsUnfired     = !d.IsDecoupled && d.StagingEnabled && p.StagingOn;
                        d.DecoupledPart = null;
                        if (!d.IsUnfired)
                            break;
                        d.DecoupledPart = d.AttachedPart;
                        if (d.DecoupledPart != null && d.DecoupledPart == p.Parent)
                            d.DecoupledPart = p;
                        else if (d.DecoupledPart == null && d.IsOmniDecoupler && p.Parent == null)
                            d.DecoupledPart = p;
                        break;
                    case SimModuleDockingNode n:
                        n.IsUnfired     = n.Staged && n.StagingEnabled && p.StagingOn;
                        n.DecoupledPart = null;
                        if (!n.IsUnfired)
                            break;
                        n.DecoupledPart = n.AttachedPart;
                        if (n.DecoupledPart != null && n.DecoupledPart == p.Parent)
                            n.DecoupledPart = p;
                        break;
                    case SimProceduralFairingDecoupler f:
                        f.IsUnfired     = !f.IsDecoupled && p.StagingOn;
                        f.DecoupledPart = f.IsUnfired ? p : null;
                        break;
                }
        }

        /// <summary>The part and every part under it.</summary>
        public static void AddSubtree(SimPart? p, HashSet<SimPart> parts)
        {
            if (p is null)
                return;
            parts.Add(p);
            foreach (SimPart c in p.Children)
                AddSubtree(c, parts);
        }

        /// <summary>The first unfired decoupler module of the part (KSP's Part.IsUnfiredDecoupler), and the part it releases.</summary>
        public static bool UnfiredDecoupler(SimPart p, out SimPart? decoupled)
        {
            foreach (SimPartModule m in p.Modules)
                switch (m)
                {
                    case SimModuleDecouple { IsUnfired: true } d:
                        decoupled = d.DecoupledPart;
                        return true;
                    case SimModuleDockingNode { IsUnfired: true } n:
                        decoupled = n.DecoupledPart;
                        return true;
                    case SimProceduralFairingDecoupler { IsUnfired: true } f:
                        decoupled = f.DecoupledPart;
                        return true;
                }

            decoupled = null;
            return false;
        }
    }
}
