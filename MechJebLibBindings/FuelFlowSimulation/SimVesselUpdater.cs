/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;
using MechJebLib.Staging;
using static MechJebLib.Utils.Statics;
using static System.Math;
using static MechJebLibBindings.ReflectionUtils;

namespace MechJebLibBindings.FuelFlowSimulation
{
    public partial class SimVesselManager
    {
        public class SimVesselUpdater : IStagingFactReader
        {
            private readonly SimVesselManager _manager;

            private Dictionary<Part, SimPart>             _partMapping              => _manager._partMapping;
            private Dictionary<SimPart, Part>             _inversePartMapping       => _manager._inversePartMapping;
            private Dictionary<SimPartModule, PartModule> _inversePartModuleMapping => _manager._inversePartModuleMapping;
            private SimVessel                             _vessel                   => _manager._vessel;
            private HashSet<int>                          _intakeResources          => _manager._intakeResources;
            private HashSet<int>                          _intakeResourcesWithoutOxygen => _manager._intakeResourcesWithoutOxygen;

            private static readonly FieldContext _pfDecoupled = Assembly("ProceduralFairings").Class("Keramzit.ProceduralFairingDecoupler").Field("decoupled");
            private static readonly FieldContext _rfPredictedMaximumResiduals = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("predictedMaximumResiduals");
            private static readonly FieldContext _rfIgnited = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("ignited", BindingFlags.NonPublic | BindingFlags.Instance);
            private static readonly FieldContext _rfCurveTime = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("curveTime");

            private static readonly bool _isProcFairingsLoadedCorrectly;
            private static readonly bool _isRealFuelsLoadedCorrectly;


            static SimVesselUpdater()
            {
                _isProcFairingsLoadedCorrectly = IsLoadedProceduralFairing && _pfDecoupled.IsValid;
                _isRealFuelsLoadedCorrectly = IsLoadedRealFuels && _rfPredictedMaximumResiduals.IsValid && _rfIgnited.IsValid;
            }

            public SimVesselUpdater(SimVesselManager manager)
            {
                _manager = manager;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal void Update() => UpdateParts();

            // the staging rules' reflection facts, read as each rule asks: each read may box
            bool IStagingFactReader.UnstableUllage(SimPart part) => KspPartFacts.UnstableUllage(_inversePartMapping[part]);

            bool IStagingFactReader.IsUnrestartableDeadEngine(SimModuleEngines engine) =>
                _inversePartModuleMapping[engine] is ModuleEngines e && e.IsUnrestartableDeadEngine();

            bool IStagingFactReader.IsUnfiredProceduralFairing(SimProceduralFairingDecoupler decoupler, out SimPart? decoupledPart)
            {
                PartModule kspPartModule = _inversePartModuleMapping[decoupler];

                // KSP's own field lookup, as PartExtensions reads it
                if (!_isProcFairingsLoadedCorrectly)
                {
                    bool kspUnfired = KspPartFacts.IsUnfiredProceduralFairingDecoupler(kspPartModule, out Part? decoupled);
                    decoupledPart = SimPartOf(decoupled);
                    return kspUnfired;
                }

                // PartExtensions' IsUnfiredProceduralFairingDecoupler: not decoupled, staging on, and it releases its own part.
                // The field read boxes its bool, so it is read only with staging on
                bool unfired = kspPartModule.part.stagingOn && !_pfDecoupled.GetValue<bool>(kspPartModule);
                decoupledPart = unfired ? SimPartOf(kspPartModule.part) : null;
                return unfired;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateParts()
            {
                _vessel.ResetCurrentStage(_manager.KspCurrentStage);
                _manager._stagingChanged = false;

                // the fuel flow simulation reads every part
                if (!_manager.FillStagingFacts)
                {
                    foreach (SimPart part in _vessel.Parts)
                        UpdatePart(part, _inversePartMapping[part]);
                    return;
                }

                List<SimPart> updated = _manager._updatedParts;
                List<Part> updatedKsp = _manager._updatedKspParts;
                for (int i = 0; i < updated.Count; i++)
                    UpdatePart(updated[i], updatedKsp[i]);

                // the parts the staging rules read only the mass and the stage of: one that changed has the vessel built again
                List<SimPart> inert = _manager._inertParts;
                List<Part> inertKsp = _manager._inertKspParts;
                for (int i = 0; i < inert.Count; i++)
                {
                    SimPart part = inert[i];
                    Part kspPart = inertKsp[i];
                    part.KspMass = kspPart.mass;
                    if (SimVesselPredicates.InertPartChanged(part, kspPart.Resources.Count, kspPart.inverseStage, kspPart.stagingOn))
                        _manager._stagingChanged = true;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdatePart(SimPart part, Part kspPart)
            {
                part.EngineResiduals = 0;

                UpdateResources(part, kspPart);

                UpdateModules(part);

                if (_manager.FillStagingFacts)
                    UpdateStagingFacts(part, kspPart);
            }

            // the staging rules' part facts that change from tick to tick
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateStagingFacts(SimPart part, Part kspPart)
            {
                // KSP also switches a part's staging with its stageability, with no event; the build reads the switch
                if (kspPart.inverseStage != part.InverseStage || kspPart.stagingOn != part.StagingOn)
                    _manager._stagingChanged = true;

                part.State = ToSimPartState(kspPart.State);
                part.KspMass = kspPart.mass;
                part.KspResourceMass = kspPart.GetResourceMass();

                if (!part.IsEngine)
                {
                    part.EngineHasFuel = part.IsThrottleLockedEngine = false;
                    return;
                }

                ModuleEngines? current = KspPartFacts.CurrentEngine(kspPart);
                part.EngineHasFuel = KspPartFacts.PartEngineHasFuel(current);
                part.IsThrottleLockedEngine = KspPartFacts.PartIsThrottleLockedEngine(current);

                // KSP's sepratron test reads the engine in use and the staging of the decouplers above the part, which change
                // with no event that rebuilds the vessel; only a part that activates even if disconnected can pass it
                if (kspPart.ActivatesEvenIfDisconnected)
                    part.IsSepratronKsp = KspPartFacts.IsSepratron(kspPart);
            }

            private static SimPartState ToSimPartState(PartStates state) =>
                state switch
                {
                    PartStates.IDLE        => SimPartState.IDLE,
                    PartStates.ACTIVE      => SimPartState.ACTIVE,
                    PartStates.DEACTIVATED => SimPartState.DEACTIVATED,
                    PartStates.DEAD        => SimPartState.DEAD,
                    PartStates.FAILED      => SimPartState.FAILED,
                    PartStates.PLACEMENT   => SimPartState.PLACEMENT,
                    PartStates.CARGO       => SimPartState.CARGO,
                    _                      => SimPartState.IDLE
                };

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateResources(SimPart part, Part kspPart)
            {
                part.Resources.Clear();
                part.DisabledResources.Clear();
                part.DisabledResourcesMass = 0;

                for (int i = 0; i < kspPart.Resources.Count; i++)
                {
                    PartResource kspResource = kspPart.Resources[i];

                    if (!kspResource.flowState)
                    {
                        // disabled resources are dead weight and cannot be enabled by staging
                        part.DisabledResourcesMass += kspResource.amount * kspResource.info.density;

                        // the staging rules still read them
                        if (_manager.FillStagingFacts)
                            part.DisabledResources[kspResource.info.id] = new SimResource
                        {
                            Amount = kspResource.amount,
                            MaxAmount = kspResource.maxAmount,
                            Id = kspResource.info.id,
                            Density = kspResource.info.density
                        };
                        continue;
                    }

                    // intake air has a density (0.005) but is not fuel: the intakes gather it while the engines run
                    bool fromIntake = _intakeResources.Contains(kspResource.info.id);

                    var resource = new SimResource
                    {
                        Amount = kspResource.amount,
                        MaxAmount = kspResource.maxAmount,
                        Id = kspResource.info.id,
                        Free = kspResource.info.density == 0 || fromIntake,
                        FromIntake = fromIntake,
                        NeedsOxygen = fromIntake && !_intakeResourcesWithoutOxygen.Contains(kspResource.info.id),
                        Density = kspResource.info.density,
                        Residual = 0
                    };

                    part.Resources[resource.Id] = resource;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateModules(SimPart part)
            {
                foreach (SimPartModule module in part.Modules)
                {
                    UpdateModule(part, module);
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateModule(SimPart part, SimPartModule m)
            {
                PartModule kspModule = _inversePartModuleMapping[m];

                m.ModuleIsEnabled = kspModule.moduleIsEnabled;
                m.StagingEnabled = kspModule.stagingEnabled;

                switch (m)
                {
                    case SimModuleEngines engine:
                        UpdateModuleEngines(part, engine, kspModule as ModuleEngines);
                        break;
                    case SimLaunchClamp _:
                        // intentionally left blank
                        break;
                    case SimModuleDecouple decoupler:
                        UpdateModuleDecouplerBase(decoupler, kspModule as ModuleDecouplerBase);
                        break;
                    case SimModuleDockingNode decoupler:
                        UpdateDockingNode(decoupler, kspModule as ModuleDockingNode);
                        break;
                    case SimModuleRCS rcs:
                        UpdateModuleRCS(rcs, kspModule as ModuleRCS, _manager.FillStagingFacts);
                        break;
                    case SimProceduralFairingDecoupler decoupler:
                        UpdateProceduralFairingDecoupler(decoupler, kspModule);
                        break;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateModuleEngines(SimPart part, SimModuleEngines engine, ModuleEngines? kspEngine)
            {
                if (kspEngine is null)
                {
                    Print("Internal FuelFlowSimluation Error: SimModuleEngines mapped to wrong type");
                    return;
                }

                // we need to check for launch clamps since non-airlightable engines have zero restarts but magically start
                // when the vessel has a launch clamp. Only the fuel flow simulation reads it, which a staging manager's vessel
                // never runs: with RealFuels each read boxes, and the staging rules read KSP's answer as they ask
                // (IStagingFactReader.IsUnrestartableDeadEngine)
                if (!_manager.FillStagingFacts)
                    engine.IsUnrestartableDeadEngine = kspEngine.IsUnrestartableDeadEngine() && !_vessel.HasLaunchClamp;
                engine.IsEnabled = kspEngine.isEnabled;
                engine.IsOperational = kspEngine.isOperational;
                engine.ThrottleLimiter = kspEngine.thrustPercentage;
                engine.MultIsp = kspEngine.multIsp;
                engine.FlowMultiplier = kspEngine.flowMultiplier;
                engine.MultFlow = kspEngine.multFlow;
                engine.IndependentThrottle = kspEngine.independentThrottle;
                engine.IndependentThrottlePercentage = kspEngine.independentThrottlePercentage;
                engine.CurrentThrottle = kspEngine.currentThrottle;
                engine.EngineIgnited = kspEngine.EngineIgnited;
                engine.Flameout = kspEngine.flameout;
                if (_manager.FillStagingFacts)
                {
                    engine.FinalThrust = kspEngine.finalThrust;
                    engine.EngineShutdown = kspEngine.engineShutdown;
                    engine.AllowShutdown = kspEngine.allowShutdown;
                }

                // in flight KSP has already fired the current stage: an engine of it that is not ignited was shut down
                // (or never lit, with its staging turned off), and stays off
                engine.IsShutdown = !HighLogic.LoadedSceneIsEditor && part.InverseStage >= _vessel.CurrentStage &&
                                    !engine.EngineIgnited;
                engine.NoPropellants = engine.Flameout && kspEngine.statusL2 == "No propellants";
                engine.ModuleResiduals = 0;
                engine.Ignited = false;

                // fuel-flow facts only: a staging manager never runs a simulation, and each read boxes (reflection)
                if (engine.IsModuleEnginesRf && _isRealFuelsLoadedCorrectly && !_manager.FillStagingFacts)
                {
                    engine.ModuleResiduals = _rfPredictedMaximumResiduals.GetValue<double>(kspEngine);
                    engine.Ignited = _rfIgnited.GetValue<bool>(kspEngine);

                    // the run advances it as the engine burns: each run starts from the engine's own
                    if (engine.ThrustCurveUseTime)
                        engine.ThrustCurveTime = _rfCurveTime.GetValue<float>(kspEngine);
                }

                part.EngineResiduals = Max(part.EngineResiduals, engine.ModuleResiduals);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateDockingNode(SimModuleDockingNode decoupler, ModuleDockingNode? kspModuleDockingNode)
            {
                if (kspModuleDockingNode is null)
                {
                    Print("Internal FuelFlowSimluation Error: SimModuleDockingNode mapped to wrong type");
                    return;
                }

                decoupler.Staged = kspModuleDockingNode.staged;

                // null when nothing is attached, or the part isn't one of the ship's
                Part? attached = kspModuleDockingNode.referenceNode?.attachedPart;
                decoupler.AttachedPart = !(attached is null) && _partMapping.TryGetValue(attached, out SimPart simAttached) ? simAttached : null;

                if (!_manager.FillStagingFacts)
                    return;

                decoupler.IsUnfired = KspPartFacts.IsUnfiredDecoupler(kspModuleDockingNode, out Part? decoupled);
                decoupler.DecoupledPart = SimPartOf(decoupled);
            }

            // null for no part, or one that isn't one of the ship's
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private SimPart? SimPartOf(Part? kspPart) => !(kspPart is null) && _partMapping.TryGetValue(kspPart, out SimPart simPart) ? simPart : null;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateModuleDecouplerBase(SimModuleDecouple decoupler, ModuleDecouplerBase? kspModuleDecouple)
            {
                if (kspModuleDecouple is null)
                {
                    Print("Internal FuelFlowSimluation Error: SimModuleDecouple mapped to wrong type");
                    return;
                }

                decoupler.IsDecoupled = kspModuleDecouple.isDecoupled;
                decoupler.Staged = kspModuleDecouple.staged;

                Part kspPart = kspModuleDecouple.part;

                AttachNode? attach;
                if (HighLogic.LoadedSceneIsEditor)
                {
                    attach = kspModuleDecouple.explosiveNodeID != "srf"
                        ? kspPart.FindAttachNode(kspModuleDecouple.explosiveNodeID)
                        : kspPart.srfAttachNode;
                }
                else
                {
                    attach = kspModuleDecouple.ExplosiveNode;
                }

                // null when nothing is attached, or the part isn't one of the ship's (in the editor, one being dragged)
                decoupler.AttachedPart = attach is { attachedPart: { } } && _partMapping.TryGetValue(attach.attachedPart, out SimPart simAttached)
                    ? simAttached
                    : null;

                if (!_manager.FillStagingFacts)
                    return;

                decoupler.IsUnfired = KspPartFacts.IsUnfiredDecoupler(kspModuleDecouple, out Part? decoupled);
                decoupler.DecoupledPart = SimPartOf(decoupled);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static void UpdateModuleRCS(SimModuleRCS rcs, ModuleRCS? kspModuleRCS, bool fillStagingFacts)
            {
                if (kspModuleRCS is null)
                {
                    Print("Internal FuelFlowSimluation Error: SimModuleRCS mapped to wrong type");
                    return;
                }

                rcs.IsEnabled = kspModuleRCS.isEnabled;
                rcs.RcsEnabled = kspModuleRCS.rcsEnabled;

                // the Isp and the thrust are the fuel flow simulation's, which a staging manager doesn't run
                if (fillStagingFacts)
                    return;

                rcs.Isp = kspModuleRCS.atmosphereCurve.Evaluate(0) * kspModuleRCS.ispMult;
                rcs.Thrust = kspModuleRCS.flowMult * kspModuleRCS.maxFuelFlow * rcs.Isp * rcs.G;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void UpdateProceduralFairingDecoupler(SimProceduralFairingDecoupler decoupler, PartModule kspPartModule)
            {
                // the field read boxes its bool. A staging manager's rules read the decoupler as they ask
                // (IStagingFactReader.IsUnfiredProceduralFairing), and the fuel flow simulation reads IsDecoupled
                if (!_isProcFairingsLoadedCorrectly || _manager.FillStagingFacts)
                    return;

                decoupler.IsDecoupled = _pfDecoupled.GetValue<bool>(kspPartModule);
            }
        }
    }
}
