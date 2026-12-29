/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Reflection;
using static MechJebLibBindings.ReflectionUtils;

namespace MechJebLibBindings
{
    /// <summary>
    ///     The staging controller's questions about a part, answered from KSP: MuMech.PartExtensions' extension methods
    ///     forward to these, and the SimVesselManager fills the SimPart fields of the staging rules with them. Plain static
    ///     methods, so that a file using both namespaces sees one extension of each name.
    /// </summary>
    public static class KspPartFacts
    {
        // MechJeb's one copy of the RealFuels reflection: VesselState's public fields point at these
        public static readonly ClassContext  RfModuleEnginesRf = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF");
        public static readonly FieldContext  RfUllageSet       = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("ullageSet");
        public static readonly FieldContext  RfIgnitions       = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("ignitions");
        public static readonly FieldContext  RfIgnited         = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("ignited", BindingFlags.NonPublic | BindingFlags.Instance);
        public static readonly FieldContext  RfUllage          = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("ullage");
        public static readonly MethodContext RfUllageStability = Assembly("RealFuels").Class("RealFuels.Ullage.UllageSet").Method("GetUllageStability", BindingFlags.Public | BindingFlags.Instance);

        // the parachute modules of the mods: MuMech.RealChuteParachute and RealChuteLiteParachute read their members from these
        public static readonly ClassContext RealChuteModule = Assembly("RealChute").Class("RealChute.RealChuteModule");
        public static readonly ClassContext FARChuteModule  = Assembly("FerramAerospaceResearch").Class("FerramAerospaceResearch.RealChuteLite.RealChuteFAR");

        /// <summary>RealFuels is loaded and every member above was found.</summary>
        public static readonly bool IsRealFuelsLoadedCorrectly;

        static KspPartFacts()
        {
            IsRealFuelsLoadedCorrectly = IsLoadedRealFuels && RfModuleEnginesRf.IsValid && RfUllageSet.IsValid && RfUllageStability.IsValid &&
                RfIgnitions.IsValid && RfIgnited.IsValid && RfUllage.IsValid;
        }

        public static bool EngineHasFuel(ModuleEngines me) => !me.getFlameoutState && !me.engineShutdown;

        /// <summary>
        ///     The part's engine in use: a multi-mode engine's current mode, else an ignited engine module, else the first. The first
        ///     module alone is a multi-mode engine's primary mode, which keeps its flameout after the switch to the secondary.
        /// </summary>
        public static ModuleEngines? CurrentEngine(Part p)
        {
            MultiModeEngine multiMode = p.FindModuleImplementing<MultiModeEngine>();
            if (multiMode != null)
            {
                ModuleEngines mode = multiMode.runningPrimary ? multiMode.PrimaryEngine : multiMode.SecondaryEngine;
                if (mode != null)
                    return mode;
            }

            ModuleEngines? first = null;
            for (int i = 0; i < p.Modules.Count; i++)
            {
                if (!(p.Modules[i] is ModuleEngines engine))
                    continue;
                if (engine.EngineIgnited)
                    return engine;
                first ??= engine;
            }

            return first;
        }

        public static bool EngineHasFuel(Part p) => PartEngineHasFuel(CurrentEngine(p));

        /// <summary>EngineHasFuel(Part) for the part's engine in use, from CurrentEngine.</summary>
        public static bool PartEngineHasFuel(ModuleEngines? currentEngine) => currentEngine != null && EngineHasFuel(currentEngine);

        public static bool UnstableUllage(Part p) => IsRealFuelsLoadedCorrectly && PartUnstableUllage(CurrentEngine(p));

        /// <summary>UnstableUllage(Part) for the part's engine in use, from CurrentEngine.</summary>
        public static bool PartUnstableUllage(ModuleEngines? eng)
        {
            if (!IsRealFuelsLoadedCorrectly) // stock doesn't have this concept
                return false;

            if (eng is null) // this case probably doesn't make any sense
                return false;

            if (eng.finalThrust > 0 || eng.requestedThrottle > 0 || eng.getFlameoutState || eng.EngineIgnited)
                return false;

            if (!RfModuleEnginesRf.IsInstance(eng))
                return false;
            if (RfIgnited.GetValue<bool>(eng))
                return false;
            if (RfIgnitions.GetValue<int>(eng) is 0)
                return false;
            if (!RfUllage.GetValue<bool>(eng))
                return false;
            object ullageSet = RfUllageSet.GetValue<object>(eng);
            double propellantStability = (double)RfUllageStability.Invoke(ullageSet, Array.Empty<object>());

            return propellantStability < 0.996;
        }

        public static bool IsUnfiredDecoupler(ModuleDecouplerBase decoupler, out Part? decoupledPart)
        {
            if (!decoupler.isDecoupled && decoupler.stagingEnabled && decoupler.part.stagingOn)
            {
                // KSP leaves the node null (and logs it) when explosiveNodeID names no node of the part: it releases nothing, as
                // does a node with nothing on it (the root's parent is null too, which is no part to release)
                decoupledPart = decoupler.ExplosiveNode?.attachedPart;
                if (decoupledPart != null && decoupledPart == decoupler.part.parent)
                    decoupledPart = decoupler.part;
                // but an omni decoupler releases every child, whatever its node holds: at the root, it releases the whole stack
                else if (decoupledPart == null && decoupler.isOmniDecoupler && decoupler.part.parent == null)
                    decoupledPart = decoupler.part;
                return true;
            }

            decoupledPart = null;
            return false;
        }

        public static bool IsUnfiredDecoupler(ModuleDockingNode mDockingNode, out Part? decoupledPart)
        {
            if (mDockingNode.staged && mDockingNode.stagingEnabled && mDockingNode.part.stagingOn)
            {
                decoupledPart = mDockingNode.referenceNode?.attachedPart;
                if (decoupledPart != null && decoupledPart == mDockingNode.part.parent)
                    decoupledPart = mDockingNode.part;
                return true;
            }

            decoupledPart = null;
            return false;
        }

        public static bool IsUnfiredProceduralFairingDecoupler(PartModule decoupler, out Part? decoupledPart)
        {
            if (IsLoadedProceduralFairing && decoupler.moduleName == "ProceduralFairingDecoupler")
            {
                if (!decoupler.Fields["decoupled"].GetValue<bool>(decoupler) && decoupler.part.stagingOn)
                {
                    // ProceduralFairingDecoupler always decouple from their parents
                    decoupledPart = decoupler.part;
                    return true;
                }
            }

            decoupledPart = null;
            return false;
        }

        public static bool IsUnfiredDecoupler(PartModule m, out Part? decoupledPart)
        {
            if (m is ModuleDecouplerBase @base && IsUnfiredDecoupler(@base, out decoupledPart)) return true;
            if (m is ModuleDockingNode node && IsUnfiredDecoupler(node, out decoupledPart)) return true;
            if (IsLoadedProceduralFairing && m.moduleName == "ProceduralFairingDecoupler" &&
                IsUnfiredProceduralFairingDecoupler(m, out decoupledPart)) return true;
            decoupledPart = null;
            return false;
        }

        public static bool IsUnfiredDecoupler(Part p, out Part? decoupledPart)
        {
            foreach (PartModule m in p.Modules)
                if (IsUnfiredDecoupler(m, out decoupledPart))
                    return true;
            decoupledPart = null;
            return false;
        }

        //Any engine that is decoupled in the same stage in
        //which it activates we call a sepratron.
        public static bool IsSepratron(Part p) =>
            p.ActivatesEvenIfDisconnected
            && IsThrottleLockedEngine(p)
            && IsDecoupledInStage(p, p.inverseStage)
            && p.isControlSource == Vessel.ControlLevel.NONE;

        public static bool IsEngine(Part p) => p.FindModuleImplementing<ModuleEngines>() != null;

        public static bool IsThrottleLockedEngine(Part p) => PartIsThrottleLockedEngine(CurrentEngine(p));

        /// <summary>IsThrottleLockedEngine(Part) for the part's engine in use, from CurrentEngine.</summary>
        public static bool PartIsThrottleLockedEngine(ModuleEngines? me) => me != null && me.throttleLocked;

        /// <summary>
        ///     The part has a parachute: stock's, RealChute's or FAR's, also of a version whose parachutes MechJeb can't open. The staging
        ///     needs no more than that.
        /// </summary>
        public static bool IsParachute(Part p)
        {
            for (int i = 0; i < p.Modules.Count; i++)
                if (IsParachute(p.Modules[i]))
                    return true;

            return false;
        }

        private static bool IsParachute(PartModule module) =>
            module is ModuleParachute || RealChuteModule.IsInstance(module) || FARChuteModule.IsInstance(module);

        public static bool IsLaunchClamp(Part p) => p.FindModuleImplementing<LaunchClamp>() != null;

        /// <summary>
        ///     The stage decouples it, alone or with a part it hangs from. <see cref="NextStageThatDecouples" /> has the same rules.
        /// </summary>
        public static bool IsDecoupledInStage(Part p, int stage)
        {
            if (((IsUnfiredDecoupler(p, out Part? decoupledPart) && p == decoupledPart) || IsLaunchClamp(p)) && p.inverseStage == stage) return true;
            if (p.parent is null) return false;
            if (IsUnfiredDecoupler(p.parent, out decoupledPart) && p == decoupledPart && p.parent.inverseStage == stage) return true;
            return IsDecoupledInStage(p.parent, stage);
        }

        /// <summary>
        ///     The first of the stages to come that decouples it, alone or with a part it hangs from; -1 when none does. The rules are
        ///     those of <see cref="IsDecoupledInStage" />.
        /// </summary>
        public static int NextStageThatDecouples(Part p)
        {
            int next = -1;
            for (Part part = p; part != null; part = part.parent)
            {
                // a decoupler releases either itself or the part on the other side of it, and keeps the rest
                bool releasesItself = IsUnfiredDecoupler(part, out Part? released) && released == part;
                if (releasesItself || IsLaunchClamp(part))
                    next = Math.Max(next, StageToCome(part));

                bool parentReleasesIt = part.parent != null && IsUnfiredDecoupler(part.parent, out released) && released == part;
                if (parentReleasesIt)
                    next = Math.Max(next, StageToCome(part.parent));
            }

            return next;
        }

        // the stage that activates the part, -1 when the vessel is already past it
        private static int StageToCome(Part p) => p.inverseStage < p.vessel.currentStage ? p.inverseStage : -1;
    }
}
