/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;
using MechJebLib.Utils;

namespace MechJebLib.Staging
{
    /// <summary>
    ///     The staging rules' questions about the parts, answered from the staging controller's SimVessel: the one its
    ///     SimVesselManager(fillStagingFacts: true) builds, with the part tree, the decouplers' IsUnfired and DecoupledPart, and
    ///     the engines' and parts' KSP facts; the facts the host reads through reflection come from its
    ///     <see cref="IStagingFactReader" /> as a question needs them (<see cref="StagingFacts" />).
    ///     A stage drops the parts under the part each of its unfired decouplers releases,
    ///     walked down Children. Made for one tick; what it keeps between questions is in the <see cref="StagingPredicateCache" />.
    /// </summary>
    public readonly struct SimVesselPredicates : IStagingPredicates
    {
        private readonly SimVessel             _vessel;
        private readonly StagingPredicateCache _cache;
        private readonly int                   _currentStage;
        private readonly StagingRuleSettings   _rules;
        private readonly double                _currentThrustAcceleration;
        private readonly Func<double>          _lastBurnTime;

        /// <param name="vessel">
        ///     The staging controller's SimVessel, updated this tick whenever a question is asked: under a hard limit the
        ///     controller skips the update, and <see cref="StagingDecision.Decide" /> asks nothing.
        /// </param>
        /// <param name="cache">The answers and buffers kept between ticks.</param>
        /// <param name="currentStage">KSP's current stage of the vessel.</param>
        /// <param name="rules">The staging rules that apply now (the drop of solids).</param>
        /// <param name="currentThrustAcceleration">The whole rocket's thrust over its mass, this tick.</param>
        /// <param name="lastBurnTime">The burn time of the last stage with Δv (the stage stats), +∞ when unknown.</param>
        public SimVesselPredicates(SimVessel vessel, StagingPredicateCache cache, int currentStage, in StagingRuleSettings rules,
            double currentThrustAcceleration, Func<double> lastBurnTime)
        {
            _vessel                    = vessel;
            _cache                     = cache;
            _currentStage              = currentStage;
            _rules                     = rules;
            _currentThrustAcceleration = currentThrustAcceleration;
            _lastBurnTime              = lastBurnTime;

            // the reflection facts (StagingFacts) are read again, each at most once, for these predicates
            vessel.StagingFactGeneration++;
        }

        private List<SimPart> Parts => _vessel.Parts;

        // a tick past the stage limits: the engines and resources are read again, and the answers that depend on them recomputed
        public void BeginTick()
        {
            // the engines that can hold a stage: every engine module of an engine part that isn't a sepratron
            _cache.AllEngines.Clear();
            foreach (SimPart p in Parts)
                if (p.IsEngine && !p.IsSepratronKsp)
                    foreach (SimPartModule m in p.Modules)
                        if (m is SimModuleEngines engine)
                            _cache.AllEngines.Add(engine);

            UpdateActiveModuleEngines();
            UpdateBurnedResources();
            _cache.DropSolids              = null; // recomputed lazily if needed this tick
            _cache.DroppedInNextStageStale = true;
        }

        // ---- the part facts as KSP's PartExtensions answer them ----

        // KspPartFacts.EngineHasFuel(ModuleEngines), on KSP's side: the module's own state, where SimPart.EngineHasFuel is the part's engine in use
        private static bool EngineHasFuel(SimModuleEngines e) => !e.Flameout && !e.EngineShutdown;

        // MechJeb's Part.IsUnrestartableDeadEngine() on KSP's side: the part has engine modules and every one is an unrestartable dead engine
        private static bool IsUnrestartableDeadEngine(SimPart p)
        {
            bool any = false;
            foreach (SimPartModule m in p.Modules)
            {
                if (!(m is SimModuleEngines e))
                    continue;
                if (!StagingFacts.IsUnrestartableDeadEngineKsp(e))
                    return false;
                any = true;
            }

            return any;
        }

        // KspPartFacts.IsUnfiredDecoupler(Part), on KSP's side: the part's first unfired decoupler module, and the part it releases
        private static bool IsUnfiredDecoupler(SimPart p, out SimPart? decoupledPart)
        {
            foreach (SimPartModule m in p.Modules)
                if (IsUnfiredDecoupler(m, out decoupledPart))
                    return true;

            decoupledPart = null;
            return false;
        }

        // KspPartFacts.IsUnfiredDecoupler(PartModule), on KSP's side: a decoupler, docking node or Procedural Fairings decoupler not fired yet
        private static bool IsUnfiredDecoupler(SimPartModule m, out SimPart? decoupledPart)
        {
            switch (m)
            {
                case SimModuleDecouple { IsUnfired: true } decoupler:
                    decoupledPart = decoupler.DecoupledPart;
                    return true;
                case SimModuleDockingNode { IsUnfired: true } dockingNode:
                    decoupledPart = dockingNode.DecoupledPart;
                    return true;
                case SimProceduralFairingDecoupler fairing:
                    return StagingFacts.IsUnfired(fairing, out decoupledPart);
                default:
                    decoupledPart = null;
                    return false;
            }
        }

        // KspPartFacts.IsDecoupledInStage(Part), on KSP's side: the part, or a part above it, is released or is a launch clamp in the stage
        private static bool IsDecoupledInStage(SimPart p, int stage)
        {
            while (true)
            {
                if (((IsUnfiredDecoupler(p, out SimPart? decoupledPart) && p == decoupledPart) || p.IsLaunchClamp) && p.InverseStage == stage)
                    return true;
                if (p.Parent is null)
                    return false;
                if (IsUnfiredDecoupler(p.Parent, out decoupledPart) && p == decoupledPart && p.Parent.InverseStage == stage)
                    return true;
                p = p.Parent;
            }
        }

        // KSP's Part.Resources holds the resources whose flow is off too, which the SimPart keeps apart
        private static bool TryGetResource(SimPart p, int id, out SimResource resource) =>
            p.Resources.TryGetValue(id, out resource) || p.DisabledResources.TryGetValue(id, out resource);

        // ---- the parts the predicates read little of ----

        /// <summary>
        ///     Whether the predicates read nothing of the part that changes from tick to tick but its KspMass (the stack sums of
        ///     the drop of solids), its InverseStage and StagingOn (fixed at the build: a change rebuilds the vessel), and its
        ///     State, which they read only with EngineHasFuel or IsEngine, both false for it. That is a part with no resource
        ///     (enabled or not) and no module of SimPart.Modules, that is no engine, launch clamp, parachute or sepratron, and has
        ///     no staging icon (a stock fairing base, which a payload fairing stage reads). Asked of a part built and updated in
        ///     full: the staging manager's Update() then reads only <see cref="InertPartChanged" /> and the mass of such a part.
        /// </summary>
        public static bool IsInert(SimPart p) =>
            p.Modules.Count == 0 && p.Resources.Count == 0 && p.DisabledResources.Count == 0 && !p.IsEngine && !p.IsLaunchClamp &&
            !p.IsParachute && !p.IsSepratronKsp && !p.HasStagingIcon;

        /// <summary>
        ///     Whether a part <see cref="IsInert" /> took at the build is no longer as it was built, from KSP's part: it has a
        ///     resource (a part switch added one), or KSP moved it to another stage or switched its staging. The vessel is then
        ///     built again.
        /// </summary>
        public static bool InertPartChanged(SimPart p, int kspResourceCount, int kspInverseStage, bool kspStagingOn) =>
            kspResourceCount != 0 || kspInverseStage != p.InverseStage || kspStagingOn != p.StagingOn;

        // ---- the predicates ----

        //determine whether it's safe to activate inverseStage
        public bool DecouplesActiveOrIdleEngineOrTank(int stage)
        {
            foreach (SimPart p in Parts)
            {
                if (p.InverseStage != stage)
                    continue;
                foreach (SimPartModule m in p.Modules)
                    if (IsUnfiredDecoupler(m, out SimPart? decoupledPart) && HasActiveOrIdleEngineOrTankDescendant(decoupledPart))
                        return true;
            }

            return false;
        }

        //determine whether activating inverseStage will release launch clamps
        public bool ReleasesClamps(int stage)
        {
            if (_cache.ReleasesClamps.TryGetValue(stage, out bool result))
                return result;

            result = false;
            foreach (SimPart p in Parts)
                if (p.InverseStage == stage && p.IsLaunchClamp)
                {
                    result = true;
                    break;
                }

            _cache.ReleasesClamps.Add(stage, result);
            return result;
        }

        // reads the ullage of the asked stage's engines only: each RealFuels read allocates
        public bool HasUnstableEngines(int stage)
        {
            // don't just blindly add caching here because this value is volatile and changes with ullage status
            foreach (SimModuleEngines engine in _cache.AllEngines)
                if (engine.Part.InverseStage == stage && StagingFacts.UnstableUllage(engine.Part))
                    return true;

            return false;
        }

        public bool HasEnabledRcs()
        {
            foreach (SimPart p in Parts)
            foreach (SimPartModule m in p.Modules)
                if (m is SimModuleRCS rcs && rcs.RcsEnabled && rcs.IsEnabled && !rcs.IsJustForShow)
                    return true;

            return false;
        }

        //determine if there are chutes being fired that wouldn't also get decoupled
        public bool HasStayingChutes(int stage)
        {
            if (_cache.HasStayingChutes.TryGetValue(stage, out bool result))
                return result;

            result = false;
            foreach (SimPart p in Parts)
                if (p.InverseStage == stage && p.IsParachute && !IsDecoupledInStage(p, stage))
                {
                    result = true;
                    break;
                }

            _cache.HasStayingChutes.Add(stage, result);
            return result;
        }

        // the engines are every engine module of the engine parts that are no sepratrons
        public bool HasActiveEngines(int stage)
        {
            foreach (SimModuleEngines engine in _cache.AllEngines)
                if (engine.Part.InverseStage >= stage && EngineHasFuel(engine))
                    return true;

            return false;
        }

        /// <summary>
        ///     Whether the stage fires a chosen payload fairing, which waits for the fairing conditions: the whole stage waits,
        ///     whatever else it fires or drops. In StagingDecision, the checks that hold a stage (engines or tanks still running,
        ///     unstable ullage, staying parachutes) and the no-active-engines rule run before it; hot staging, the drop of dead
        ///     engines and tanks, and clamp release wait with it. The player who wants a stage to go unhindered unchecks its
        ///     fairing.
        /// </summary>
        public bool HasPayloadFairing(int stage)
        {
            if (_cache.HasPayloadFairing.TryGetValue(stage, out bool result))
                return result;

            result = false;
            if (_cache.PayloadFairings.Count > 0)
                foreach (SimPart p in Parts)
                    if (p.InverseStage == stage && _cache.PayloadFairings.Contains(p.PersistentId))
                    {
                        result = true;
                        break;
                    }

            _cache.HasPayloadFairing.Add(stage, result);
            return result;
        }

        /// <summary>
        ///     Whether the stage fires chosen payload fairings and nothing else, which an autopilot's stage limit lets through
        ///     once the fairing conditions are met: such a stage can't light an engine or drop a stage in a coast. A chosen
        ///     decoupler that carries other parts makes no such stage. A part whose staging is off fires with no stage.
        /// </summary>
        public bool IsPayloadFairingOnlyStage(int stage)
        {
            if (_cache.PayloadFairingOnly.TryGetValue(stage, out bool result))
                return result;

            result = HasPayloadFairing(stage);
            if (result)
                foreach (SimPart p in Parts)
                    if (p.HasStagingIcon && p.StagingOn && p.InverseStage == stage &&
                        (!_cache.PayloadFairings.Contains(p.PersistentId) || _cache.PayloadFairingDrops.Contains(p.PersistentId)))
                    {
                        result = false;
                        break;
                    }

            _cache.PayloadFairingOnly.Add(stage, result);
            return result;
        }

        public bool HasEngines(int stage)
        {
            if (_cache.HasEngines.TryGetValue(stage, out bool result))
                return result;

            result = false;
            foreach (SimModuleEngines engine in _cache.AllEngines)
                if (engine.Part.InverseStage == stage)
                {
                    result = true;
                    break;
                }

            _cache.HasEngines.Add(stage, result);
            return result;
        }

        //determine whether activating inverseStage will fire any sort of decoupler. This
        //is used to tell whether we should delay activating the next stage after activating inverseStage
        public bool FiresDecoupler(int stage)
        {
            if (_cache.FiresDecoupler.TryGetValue(stage, out bool result))
                return result;

            result = false;
            foreach (SimPart p in Parts)
                if (p.InverseStage == stage && IsUnfiredDecoupler(p, out _))
                {
                    result = true;
                    break;
                }

            _cache.FiresDecoupler.Add(stage, result);
            return result;
        }

        public double LastNonZeroDVStageBurnTime() => _lastBurnTime();

        //determine whether inverseStage sheds a dead engine
        public bool DecouplesDeactivatedEngineOrTank(int stage)
        {
            foreach (SimPart p in Parts)
            {
                if (p.InverseStage != stage)
                    continue;
                foreach (SimPartModule m in p.Modules)
                    if (IsUnfiredDecoupler(m, out SimPart? decoupledPart) && HasDeactivatedEngineOrTankDescendant(decoupledPart))
                        return true;
            }

            return false;
        }

        public bool AnyFailedEngines()
        {
            foreach (SimModuleEngines engine in _cache.AllEngines)
            {
                SimPart p = engine.Part;
                if (p.InverseStage >= _currentStage && !IsDecoupledInStage(p, _currentStage - 1) && engine.IsEnabled && !engine.EngineIgnited &&
                    engine.AllowShutdown)
                    return true;
            }

            return false;
        }

        // ---- what the predicates share ----

        private void UpdateActiveModuleEngines()
        {
            _cache.ActiveEngines.Clear();
            foreach (SimModuleEngines engine in _cache.AllEngines)
            {
                SimPart p = engine.Part;
                // a flamed out engine cannot burn anything, so it must not keep tanks alive: an LFO booster that has run its
                // oxidizer dry still has leftover LF, and a burned out SRB is still isEnabled
                if (p.InverseStage < _currentStage || !engine.IsEnabled || engine.Flameout)
                    continue;

                // an engine which is being dropped only keeps tanks alive while it is running, since a running engine with
                // drop tanks is held by those tanks rather than by itself (see EnginesHaveDropTanks)
                if (IsDecoupledInStage(p, _currentStage - 1) && (!EngineHasFuel(engine) || StagingFacts.IsUnrestartableDeadEngineKsp(engine)))
                    continue;

                _cache.ActiveEngines.Add(engine);
            }
        }

        // Find resources burned by the active engines, which includes running engines with drop tanks that are being dropped
        // themselves (so we wait until tanks are empty before releasing drop tanks)
        private void UpdateBurnedResources()
        {
            _cache.BurnedResources.Clear();
            foreach (SimModuleEngines engine in _cache.ActiveEngines)
            foreach (SimPropellant propellant in engine.Propellants)
                _cache.BurnedResources.Add(propellant.id);
        }

        // the parts the decouplers of the next stage drop, lazily collected once per tick (internal for MechJebLibTest)
        internal List<SimPart> PartsDroppedInNextStage()
        {
            List<SimPart> dropped = _cache.DroppedInNextStage;
            if (!_cache.DroppedInNextStageStale)
                return dropped;

            dropped.Clear();
            foreach (SimPart p in Parts)
            {
                if (p.InverseStage != _currentStage - 1)
                    continue;
                foreach (SimPartModule m in p.Modules)
                    if (IsUnfiredDecoupler(m, out SimPart? decoupledPart))
                        AddPartAndDescendants(decoupledPart, dropped);
            }

            _cache.DroppedInNextStageStale = false;
            return dropped;
        }

        private static void AddPartAndDescendants(SimPart? p, List<SimPart> parts)
        {
            if (p is null)
                return;

            parts.Add(p);

            for (int i = 0; i < p.Children.Count; i++)
                AddPartAndDescendants(p.Children[i], parts);
        }

        // a running engine with drop tanks does not hold the stage itself, its drop tanks do (it keeps them alive in
        // the active engines) until they are empty.  so a booster which crossfeeds from the core after its own tanks run dry
        // is still dropped, while engines with no tanks of their own (like the Atlas booster engines) are held until they
        // burn out.
        private bool EnginesHaveDropTanks(SimPart p)
        {
            bool found = false;

            foreach (SimModuleEngines engine in _cache.ActiveEngines)
            {
                if (engine.Part != p)
                    continue;
                if (!EngineHasDropTanks(engine))
                    return false;
                found = true;
            }

            return found;
        }

        // true if the engine can draw on a tank which is dropped along with it in the next stage, whether or not that tank is
        // empty yet.  this uses the capacity, so that the engine still has its drop tanks after it has drained them.
        private bool EngineHasDropTanks(SimModuleEngines engine)
        {
            List<SimPart> dropped = PartsDroppedInNextStage();

            foreach (SimPropellant propellant in engine.Propellants)
            {
                if (propellant.id == _cache.ElectricChargeId)
                    continue;

                bool noFlow = propellant.FlowMode == SimFlowMode.NO_FLOW;

                for (int i = 0; i < dropped.Count; i++)
                {
                    SimPart t = dropped[i];

                    if (!TryGetResource(t, propellant.id, out SimResource r))
                        continue;
                    if (r.MaxAmount <= t.ResourceRequestRemainingThreshold)
                        continue;

                    if (noFlow ? engine.Part == t : engine.Part.CrossFeedPartLookup.Contains(t))
                        return true;
                }
            }

            return false;
        }

        // detect if this part is an SRB, will be dropped in the next stage, and the boosters being dropped are no
        // longer pulling their weight (their TWR has fallen to or below the whole rocket's TWR)
        private bool IsBurnedOutSrbDecoupledInNextStage(SimPart p) =>
            _rules.DropSolids && p.IsThrottleLockedEngine && IsDecoupledInStage(p, _currentStage - 1) && DroppingSolids();

        // lazily computed (and kept) once per tick, only when first needed
        private bool DroppingSolids() => _cache.DropSolids ??= ShouldDropSolids();

        // Drop boosters once the highest-TWR stack that will be decoupled in the next stage has dropped to or below
        // DropSolidsTwrPct of the whole rocket's current TWR (gravity cancels, so we compare thrust/mass
        // accelerations directly).  Comparing each booster stack against the whole-rocket TWR is equivalent to
        // comparing it against the remaining core TWR, since the whole-rocket TWR is the mass-weighted average of
        // the stacks and the core.
        private bool ShouldDropSolids()
        {
            if (!_rules.DropSolids)
                return false;

            double referenceAccel = _currentThrustAcceleration * _rules.DropSolidsTwrPct;
            double maxStackAccel = 0;

            foreach (SimPart p in Parts)
            {
                if (p.InverseStage != _currentStage - 1)
                    continue;

                foreach (SimPartModule m in p.Modules)
                {
                    if (!IsUnfiredDecoupler(m, out SimPart? decoupledPart))
                        continue;

                    double thrust = 0;
                    double mass = 0;
                    SumStackThrustAndMass(decoupledPart, ref thrust, ref mass);

                    if (mass <= 0)
                        continue;

                    double accel = thrust / mass;
                    if (accel > maxStackAccel)
                        maxStackAccel = accel;
                }
            }

            return maxStackAccel <= referenceAccel;
        }

        // recursively sum the current thrust and mass of a decoupled subtree (one detached stack)
        private static void SumStackThrustAndMass(SimPart? p, ref double thrust, ref double mass)
        {
            if (p is null)
                return;

            mass += p.KspMass + p.KspResourceMass;

            for (int i = 0; i < p.Modules.Count; i++)
                if (p.Modules[i] is SimModuleEngines engine)
                    thrust += engine.FinalThrust;

            for (int i = 0; i < p.Children.Count; i++)
                SumStackThrustAndMass(p.Children[i], ref thrust, ref mass);
        }

        //detect if a part is above an active or idle engine in the part tree
        private bool HasActiveOrIdleEngineOrTankDescendant(SimPart? p)
        {
            if (p is null)
                return false;

            if (!IsBurnedOutSrbDecoupledInNextStage(p))
            {
                // a sepratron is not an engine that holds the stage, but its part can still be a drop tank feeding engines
                // that are (a booster tank with a built-in separation motor, e.g. the R-7 blocks B/V/G/D).  Running engines
                // with drop tanks defer to those tanks (EnginesHaveDropTanks), so skipping the tanks here as well would leave
                // nothing holding the stage.  A real sepratron's own fuel is never matched below: its engine is not in
                // the active engines.
                if (!p.IsSepratronKsp && (p.State == SimPartState.ACTIVE || p.State == SimPartState.IDLE) && p.EngineHasFuel &&
                    !IsUnrestartableDeadEngine(p) && !EnginesHaveDropTanks(p))
                {
                    return true; // TODO: properly check if ModuleEngines is active
                }

                foreach (SimModuleEngines engine in _cache.ActiveEngines)
                {
                    foreach (SimPropellant propellant in engine.Propellants)
                    {
                        if (!TryGetResource(p, propellant.id, out SimResource r))
                            continue;

                        if (r.Amount <= p.ResourceRequestRemainingThreshold)
                            continue;
                        if (r.Id == _cache.ElectricChargeId)
                            continue;
                        if (!_cache.BurnedResources.Contains(r.Id))
                            continue;

                        if (propellant.FlowMode == SimFlowMode.NO_FLOW)
                        {
                            if (engine.Part == p)
                                return true;
                        }
                        else
                        {
                            if (engine.Part.CrossFeedPartLookup.Contains(p))
                                return true;
                        }
                    }
                }
            }

            for (int i = 0; i < p.Children.Count; i++)
            {
                if (HasActiveOrIdleEngineOrTankDescendant(p.Children[i]))
                {
                    return true;
                }
            }

            return false;
        }

        //detect if a part is above a deactivated engine or fuel tank
        private bool HasDeactivatedEngineOrTankDescendant(SimPart? p)
        {
            if (p is null)
                return false;

            if (p.State == SimPartState.DEACTIVATED && p.IsEngine && !p.IsSepratronKsp)
            {
                return true; // TODO: yet more ModuleEngine lazy checks
            }

            //check if this is a new-style fuel tank that's run out of resources:
            bool hadResources = false;
            bool hasResources = false;
            HadAndHasResources(p, p.Resources, ref hadResources, ref hasResources);
            HadAndHasResources(p, p.DisabledResources, ref hadResources, ref hasResources);

            if (hadResources && !hasResources) return true;

            if (p.IsEngine && !p.EngineHasFuel) return true;

            for (int i = 0; i < p.Children.Count; i++)
            {
                if (HasDeactivatedEngineOrTankDescendant(p.Children[i]))
                    return true;
            }

            return false;
        }

        private void HadAndHasResources(SimPart p, Dictionary<int, SimResource> resources, ref bool hadResources, ref bool hasResources)
        {
            foreach (SimResource r in resources.Values)
            {
                if (r.Id == _cache.ElectricChargeId) continue;
                if (r.MaxAmount > p.ResourceRequestRemainingThreshold) hadResources = true;
                if (r.Amount > p.ResourceRequestRemainingThreshold) hasResources = true;
            }
        }
    }
}
