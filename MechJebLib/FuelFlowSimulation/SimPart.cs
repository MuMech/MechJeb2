/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Text;
using MechJebLib.Utils;
using static System.Math;
using static System.FormattableString;

namespace MechJebLib.FuelFlowSimulation
{
    public class SimPart
    {
        private static readonly ObjectPool<SimPart> _pool = new ObjectPool<SimPart>(New, Clear);

        public readonly List<SimPartModule> Modules = new List<SimPartModule>();
        public readonly List<SimPart> CrossFeedPartSet = new List<SimPart>();

        // the parts of CrossFeedPartSet, for the staging rules' lookups: filled with it by a staging manager
        // (SimVesselManager(fillStagingFacts: true)) only, empty elsewhere
        public readonly HashSet<SimPart> CrossFeedPartLookup = new HashSet<SimPart>();
        public readonly List<SimPart> SymmetryCounterParts = new List<SimPart>();
        public readonly List<SimPart> Links = new List<SimPart>();
        public readonly Dictionary<int, SimResource> Resources = new Dictionary<int, SimResource>();
        private readonly Dictionary<int, double> _resourceDrains = new Dictionary<int, double>();
        private readonly Dictionary<int, double> _rcsDrains = new Dictionary<int, double>();

        public int DecoupledInStage = -1;
        public bool StagingOn = true;
        public int InverseStage = -1;
        public SimVessel Vessel;
        public string Name;
        public uint PersistentId;

        public string Ident => Invariant($"{Name}-{PersistentId}");

        public bool ActivatesEvenIfDisconnected = true;
        public bool IsThrottleLocked;
        public int ResourcePriority = 0;
        public double ResourceRequestRemainingThreshold = 1E-12;
        public bool IsEnabled = false;

        public double Mass;
        public double DryMass;
        public double CrewMass = 0;
        public double ModulesStagedMass = 0;
        public double ModulesUnstagedMass = 0;
        public double DisabledResourcesMass = 0;
        public double EngineResiduals = 0;

        public bool IsRoot = false;
        public bool IsLaunchClamp;
        public bool IsEngine;
        public bool IsSepratron => IsEngine && IsThrottleLocked && ActivatesEvenIfDisconnected && InverseStage == DecoupledInStage;

        // what the staging rules read, as KSP has it; the fuel flow simulation reads none of these. Only a staging manager
        // (SimVesselManager(fillStagingFacts: true)) fills them: elsewhere they stay at their defaults

        // the part tree: KSP's Part.parent and Part.children
        public SimPart? Parent;
        public readonly List<SimPart> Children = new List<SimPart>();

        // the resources whose flow is off, which Resources leaves out
        public readonly Dictionary<int, SimResource> DisabledResources = new Dictionary<int, SimResource>();

        public SimPartState State = SimPartState.IDLE;
        public bool IsParachute;

        // MechJeb's PartExtensions.IsSepratron(), for the staging rules: activates even if disconnected, its engine in use is
        // throttle locked, decoupled in its own stage, and no control source. Not IsSepratron above, the fuel flow
        // simulation's own definition (from its own IsThrottleLocked and DecoupledInStage)
        public bool IsSepratronKsp;
        public bool HasStagingIcon;

        // of the part's engine in use (a multi-mode engine's current mode, else an ignited engine, else the first), as
        // PartExtensions has them, for the staging rules. EngineHasFuel is PartExtensions.EngineHasFuel(Part): not flamed out
        // and not shut down (SimVesselPredicates' private EngineHasFuel asks the same of one SimModuleEngines).
        // IsThrottleLockedEngine is that engine's throttleLocked, each tick (not IsThrottleLocked above, the fuel flow
        // simulation's own, set at the build from the part's engine modules)
        public bool EngineHasFuel;
        public bool IsThrottleLockedEngine;

        // RealFuels' unstable ullage of the engine in use. Read through MechJebLib.Staging.StagingFacts.UnstableUllage, which
        // asks the vessel's staging fact reader when there is one; with none, the fact as set
        public bool UnstableUllageFact;
        public int  UnstableUllageGeneration = -1;

        // KSP's Part.mass and Part.GetResourceMass(), this tick
        public double KspMass;
        public double KspResourceMass;

        private SimPart()
        {
            // Always set in Borrow()
            Vessel = null!;
            Name = null!;
        }

        public void UpdateMass()
        {
            if (IsLaunchClamp)
            {
                Mass = 0;
                return;
            }

            Mass = DryMass + CrewMass + DisabledResourcesMass;
            Mass += Vessel.CurrentStage <= InverseStage ? ModulesStagedMass : ModulesUnstagedMass;
            //ModulesCurrentMass =  Mass;
            foreach (SimResource resource in Resources.Values)
                Mass += resource.Amount * resource.Density;
        }

        public void Dispose()
        {
            foreach (SimPartModule m in Modules)
                m.Dispose();
            _pool.Release(this);
        }

        public static SimPart Borrow(SimVessel vessel, string name)
        {
            SimPart part = _pool.Borrow();
            part.Vessel = vessel;
            part.Name = name;
            return part;
        }

        private static SimPart New() => new SimPart();

        private static void Clear(SimPart p)
        {
            p.Modules.Clear();
            p.Links.Clear();
            p.CrossFeedPartSet.Clear();
            p.CrossFeedPartLookup.Clear();
            p.SymmetryCounterParts.Clear();
            p.Resources.Clear();
            p._resourceDrains.Clear();
            p._rcsDrains.Clear();
            p._resourceKeys.Clear();
            p.Children.Clear();
            p.DisabledResources.Clear();

            // every field back to its declared default: a pooled part goes to whichever vessel borrows it next, and a field
            // that the builder or the updater sets only in some cases would otherwise keep the last vessel's value
            p.Vessel = null!;
            p.Name = null!;
            p.PersistentId = 0;
            p.DecoupledInStage = -1;
            p.StagingOn = true;
            p.InverseStage = -1;
            p.ActivatesEvenIfDisconnected = true;
            p.IsThrottleLocked = false;
            p.ResourcePriority = 0;
            p.ResourceRequestRemainingThreshold = 1E-12;
            p.IsEnabled = false;
            p.Mass = 0;
            p.DryMass = 0;
            p.CrewMass = 0;
            p.ModulesStagedMass = 0;
            p.ModulesUnstagedMass = 0;
            p.DisabledResourcesMass = 0;
            p.EngineResiduals = 0;
            p.IsRoot = false;
            p.IsLaunchClamp = false;
            p.IsEngine = false;
            p.Parent = null;
            p.State = SimPartState.IDLE;
            p.IsParachute = false;
            p.IsSepratronKsp = false;
            p.HasStagingIcon = false;
            p.EngineHasFuel = false;
            p.UnstableUllageFact = false;
            p.UnstableUllageGeneration = -1;
            p.IsThrottleLockedEngine = false;
            p.KspMass = 0;
            p.KspResourceMass = 0;
        }

        public bool TryGetResource(int resourceId, out SimResource resource) => Resources.TryGetValue(resourceId, out resource);

        public void ApplyResourceDrains(double dt)
        {
            foreach (int id in _resourceDrains.Keys)
                Resources[id] = Resources[id].Drain(dt * _resourceDrains[id]);
        }

        public void ApplyRCSDrains(double dt)
        {
            foreach (int id in _rcsDrains.Keys)
                Resources[id] = Resources[id].RCSDrain(dt * _rcsDrains[id]);
        }

        private readonly List<int> _resourceKeys = new List<int>();

        public void UnapplyRCSDrains()
        {
            _resourceKeys.Clear();
            foreach (int id in Resources.Keys)
                _resourceKeys.Add(id);

            foreach (int id in _resourceKeys)
                Resources[id] = Resources[id].ResetRCS();
        }

        public void UpdateResourceResidual(double residual, int resourceId)
        {
            if (!Resources.TryGetValue(resourceId, out SimResource resource))
                return;

            resource.Residual = Max(resource.Residual, residual);
            Resources[resourceId] = resource;
        }

        public void ClearResiduals()
        {
            _resourceKeys.Clear();
            foreach (int id in Resources.Keys)
                _resourceKeys.Add(id);

            foreach (int id in _resourceKeys)
            {
                SimResource resource = Resources[id];
                resource.Residual = 0;
                Resources[id] = resource;
            }
        }

        public double ResidualThreshold(int resourceId) => Resources[resourceId].ResidualThreshold + ResourceRequestRemainingThreshold;

        public void ClearResourceDrains() => _resourceDrains.Clear();

        // the drain on a resource over the current step, in units per second
        public double ResourceDrain(int resourceId) => _resourceDrains.TryGetValue(resourceId, out double resourceDrain) ? resourceDrain : 0;

        public void ClearRCSDrains() => _rcsDrains.Clear();

        public void AddResourceDrain(int resourceId, double resourceConsumption)
        {
            if (_resourceDrains.TryGetValue(resourceId, out double resourceDrain))
                _resourceDrains[resourceId] = resourceDrain + resourceConsumption;
            else
                _resourceDrains.Add(resourceId, resourceConsumption);
        }

        public void AddRCSDrain(int resourceId, double resourceConsumption)
        {
            if (_rcsDrains.TryGetValue(resourceId, out double resourceDrain))
                _rcsDrains[resourceId] = resourceDrain + resourceConsumption;
            else
                _rcsDrains.Add(resourceId, resourceConsumption);
        }

        public double ResourceMaxTime()
        {
            double maxTime = double.MaxValue;

            foreach (SimResource resource in Resources.Values)
            {
                if (resource.Free)
                    continue;

                if (resource.Amount <= ResourceRequestRemainingThreshold)
                    continue;

                if (!_resourceDrains.TryGetValue(resource.Id, out double resourceDrain))
                    continue;

                double dt = (resource.Amount - resource.ResidualThreshold) / resourceDrain;

                maxTime = Min(maxTime, dt);
            }

            return maxTime;
        }

        public double RCSMaxTime()
        {
            double maxTime = double.MaxValue;

            foreach (SimResource resource in Resources.Values)
            {
                if (resource.Free)
                    continue;

                if (resource.Amount <= ResourceRequestRemainingThreshold)
                    continue;

                if (!_rcsDrains.TryGetValue(resource.Id, out double resourceDrain))
                    continue;

                double dt = (resource.Amount - resource.ResidualThreshold) / resourceDrain;

                maxTime = Min(maxTime, dt);
            }

            return maxTime;
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Invariant($"SimPart '{Ident}':"));

            // only emit fields that differ from their declared default, so the dump focuses on what a fixture needs to set
            var fields = new List<string>();

            void B(string name, bool val, bool def)
            {
                if (val != def) fields.Add(Invariant($"{name}={val}"));
            }

            void I(string name, int val, int def)
            {
                if (val != def) fields.Add(Invariant($"{name}={val}"));
            }

            void D(string name, double val, double def)
            {
                // ReSharper disable once CompareOfFloatsByEqualityOperator
                if (val != def) fields.Add(Invariant($"{name}={val:G17}"));
            }

            I("InverseStage", InverseStage, -1);
            I("DecoupledInStage", DecoupledInStage, -1);
            B("StagingOn", StagingOn, true);
            B("IsRoot", IsRoot, false);
            B("IsEngine", IsEngine, false);
            B("IsLaunchClamp", IsLaunchClamp, false);
            B("IsThrottleLocked", IsThrottleLocked, false);
            B("ActivatesEvenIfDisconnected", ActivatesEvenIfDisconnected, true);
            B("IsEnabled", IsEnabled, false);
            I("ResourcePriority", ResourcePriority, 0);
            D("ResourceRequestRemainingThreshold", ResourceRequestRemainingThreshold, 1E-12);
            D("Mass", Mass, 0);
            D("DryMass", DryMass, 0);
            D("CrewMass", CrewMass, 0);
            D("ModulesStagedMass", ModulesStagedMass, 0);
            D("ModulesUnstagedMass", ModulesUnstagedMass, 0);
            D("DisabledResourcesMass", DisabledResourcesMass, 0);
            D("EngineResiduals", EngineResiduals, 0);

            if (fields.Count > 0)
                sb.AppendLine("  " + string.Join(" ", fields));

            AppendParts(sb, "Links", Links);
            AppendParts(sb, "SymmetryCounterParts", SymmetryCounterParts);
            AppendParts(sb, "CrossFeedPartSet", CrossFeedPartSet);

            if (Resources.Count > 0)
            {
                sb.Append("  Resources:");
                foreach (SimResource r in Resources.Values)
                    sb.Append(Invariant(
                        $" [id={r.Id} amount={r.Amount:G17} maxAmount={r.MaxAmount:G17} density={r.Density:G17} free={r.Free} residual={r.Residual:G17}]"));
                sb.AppendLine();
            }

            if (Modules.Count > 0)
            {
                sb.AppendLine(Invariant($"  Modules ({Modules.Count}):"));
                foreach (SimPartModule m in Modules)
                    sb.AppendLine(m.ToString().Indent(4));
            }

            return sb.ToString().TrimEnd();
        }

        private static void AppendParts(StringBuilder sb, string name, List<SimPart> parts)
        {
            if (parts.Count == 0)
                return;

            sb.Append(Invariant($"  {name}:"));
            foreach (SimPart p in parts)
                sb.Append(Invariant($" {p.Ident}"));
            sb.AppendLine();
        }
    }
}
