/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KSP.UI;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;
using MechJebLib.Staging;
using UnityEngine;
using static MechJebLibBindings.ReflectionUtils;

namespace MechJebLibBindings.FuelFlowSimulation
{
    public partial class SimVesselManager
    {
        public class SimVesselBuilder
        {
            private Dictionary<Part, SimPart>             _partMapping              => _manager._partMapping;
            private Dictionary<SimPart, Part>             _inversePartMapping       => _manager._inversePartMapping;
            private Dictionary<SimPartModule, PartModule> _inversePartModuleMapping => _manager._inversePartModuleMapping;
            private HashSet<int>                          _intakeResources          => _manager._intakeResources;
            private HashSet<int>                          _intakeResourcesWithoutOxygen => _manager._intakeResourcesWithoutOxygen;

            private static readonly ClassContext _rfModuleEnginesRf = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF");
            private static readonly ClassContext _solverEngine = Assembly("SolverEngines").Class("SolverEngines.ModuleEnginesSolver");
            private static readonly FieldContext _rfSpoolUpTime = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("effectiveSpoolUpTime");
            private static readonly FieldContext _rfAutoCutoff = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("autoCutoff");
            private static readonly FieldContext _rfUllage = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("ullage");
            private static readonly FieldContext _rfPressureFed = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("pressureFed");
            private static readonly FieldContext _rfThrottlePressureFedStartupMult = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("throttlePressureFedStartupMult");
            private static readonly FieldContext _rfThrottleDownMult = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("throttleDownMult");
            private static readonly FieldContext _rfThrottleClamp = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("throttleClamp");
            private static readonly FieldContext _rfThrottleCurve = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("throttleCurve");
            private static readonly FieldContext _rfCurveResource = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("curveResource");
            private static readonly FieldContext _rfThrustCurveUseTime = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("thrustCurveUseTime");
            private static readonly FieldContext _rfCurveTime = Assembly("RealFuels").Class("RealFuels.ModuleEnginesRF").Field("curveTime");
            private static readonly FieldContext _rp0ControllableMass = Assembly("RP-0").Class("RP0.ProceduralAvionics.ModuleProceduralAvionics").Field("controllableMass");
            private static readonly FieldContext _rp0MassLimit = Assembly("RP-0").Class("RP0.ModuleAvionics").Field("massLimit");

            private static readonly bool _isRealFuelsLoadedCorrectly;
            private static readonly bool _isRP0LoadedCorrectly;

            private delegate double CrewMass(ProtoCrewMember crew);

            private static readonly CrewMass _crewMassDelegate;

            private SimVessel _vessel
            {
                get => _manager._vessel;
                set => _manager._vessel = value;
            }

            private IShipconstruct _kspVessel
            {
                get => _manager._kspVessel;
                set => _manager._kspVessel = value;
            }

            private readonly SimVesselManager _manager;

            static SimVesselBuilder()
            {
                _crewMassDelegate = Versioning.version_major == 1 && Versioning.version_minor < 11 ? (CrewMass)CrewMassOld : CrewMassNew;

                _isRealFuelsLoadedCorrectly = IsLoadedRealFuels && _rfModuleEnginesRf.IsValid && _rfSpoolUpTime.IsValid &&
                    _rfAutoCutoff.IsValid && _rfUllage.IsValid && _rfPressureFed.IsValid && _rfThrottlePressureFedStartupMult.IsValid &&
                    _rfThrottleDownMult.IsValid && _rfThrottleClamp.IsValid && _rfThrottleCurve.IsValid;
                _isRP0LoadedCorrectly = IsLoadedRP0 && _rp0ControllableMass.IsValid && _rp0MassLimit.IsValid;
            }

            private static double CrewMassOld(ProtoCrewMember crew) => PhysicsGlobals.KerbalCrewMass;

            private static double CrewMassNew(ProtoCrewMember crew) => PhysicsGlobals.KerbalCrewMass + crew.ResourceMass() + crew.InventoryMass();

            // the thrust curve's highest key
            private static double ThrustCurvePeak(FloatCurve? curve)
            {
                if (curve == null)
                    return 0;

                double peak = 0;
                foreach (Keyframe key in curve.Curve.keys)
                    peak = System.Math.Max(peak, key.value);

                return peak;
            }

            public SimVesselBuilder(SimVesselManager manager)
            {
                _manager = manager;
            }

            internal void UpdateLinks()
            {
                foreach (Part kspPart in _kspVessel.Parts)
                {
                    SimPart p = _partMapping[kspPart];

                    // a part that isn't one of the ship's parts (in the editor, one being dragged) is left out, rather than
                    // throwing a KeyNotFoundException out of Build()
                    if (!(kspPart.parent is null) && _partMapping.TryGetValue(kspPart.parent, out SimPart parent))
                    {
                        p.Links.Add(parent);
                        if (_manager.FillStagingFacts)
                            p.Parent = parent;
                    }

                    foreach (Part child in kspPart.children)
                        if (_partMapping.TryGetValue(child, out SimPart simChild))
                        {
                            p.Links.Add(simChild);
                            if (_manager.FillStagingFacts)
                                p.Children.Add(simChild);
                        }
                }
            }

            internal void UpdateCrossFeedSet()
            {
                foreach (Part kspPart in _kspVessel.Parts)
                {
                    SimPart p = _partMapping[kspPart];

                    foreach (Part pSet in kspPart.crossfeedPartSet.GetParts())
                    {
                        if (_partMapping.TryGetValue(pSet, out SimPart simSet))
                        {
                            p.CrossFeedPartSet.Add(simSet);
                            if (_manager.FillStagingFacts)
                                p.CrossFeedPartLookup.Add(simSet);
                        }
                    }
                }
            }

            internal void UpdateSymmetryParts()
            {
                foreach (Part kspPart in _kspVessel.Parts)
                {
                    SimPart p = _partMapping[kspPart];

                    foreach (Part pSym in kspPart.symmetryCounterparts)
                    {
                        if (_partMapping.TryGetValue(pSym, out SimPart simSym))
                            p.SymmetryCounterParts.Add(simSym);
                    }
                }
            }

            internal void BuildVessel(IShipconstruct kspVessel)
            {
                _vessel.Dispose();
                _vessel = SimVessel.Borrow();
                _kspVessel = kspVessel;
            }

            internal void BuildParts()
            {
                _vessel.SetCurrentStage(_manager.KspCurrentStage);

                foreach (Part kspPart in _kspVessel.Parts)
                {
                    SimPart part = BuildPart(kspPart);

                    _vessel.Parts.Add(part);
                    _partMapping.Add(kspPart, part);
                    _inversePartMapping.Add(part, kspPart);

                    // every part is updated in full once, by the Build(), before SplitInertParts()
                    if (_manager.FillStagingFacts)
                    {
                        _manager._updatedParts.Add(part);
                        _manager._updatedKspParts.Add(kspPart);
                    }
                }
            }

            // a staging manager's parts the staging rules read only the mass and the stage of, as the first Update() left them
            internal void SplitInertParts()
            {
                List<SimPart> updated = _manager._updatedParts;
                List<Part> updatedKsp = _manager._updatedKspParts;
                int kept = 0;

                for (int i = 0; i < updated.Count; i++)
                {
                    if (SimVesselPredicates.IsInert(updated[i]))
                    {
                        _manager._inertParts.Add(updated[i]);
                        _manager._inertKspParts.Add(updatedKsp[i]);
                        continue;
                    }

                    updated[kept]    = updated[i];
                    updatedKsp[kept] = updatedKsp[i];
                    kept++;
                }

                updated.RemoveRange(kept, updated.Count - kept);
                updatedKsp.RemoveRange(kept, updatedKsp.Count - kept);
            }

            private SimPart BuildPart(Part kspPart)
            {
                var part = SimPart.Borrow(_vessel, kspPart.partName);

                part.InverseStage = kspPart.inverseStage;
                part.PersistentId = kspPart.persistentId;
                part.ActivatesEvenIfDisconnected = kspPart.ActivatesEvenIfDisconnected;
                part.StagingOn = kspPart.stagingOn;
                part.ResourcePriority = kspPart.GetResourcePriority();
                part.ResourceRequestRemainingThreshold = kspPart.resourceRequestRemainingThreshold;
                part.Mass = kspPart.mass;
                part.Name = kspPart.name;
                part.DryMass = kspPart.prefabMass;
                part.IsRoot = kspPart.parent is null;
                part.ModulesStagedMass = GetModuleMass(kspPart, kspPart.prefabMass, ModifierStagingSituation.STAGED);
                part.ModulesUnstagedMass = GetModuleMass(kspPart, kspPart.prefabMass, ModifierStagingSituation.UNSTAGED);

                // the staging rules' part facts that change only with the vessel (a rebuild)
                if (_manager.FillStagingFacts)
                {
                    part.HasStagingIcon = kspPart.hasStagingIcon;
                    part.IsParachute = KspPartFacts.IsParachute(kspPart);
                    part.IsSepratronKsp = KspPartFacts.IsSepratron(kspPart);
                }

                HandleCrewMass(part, kspPart);

                BuildModules(part, kspPart);

                return part;
            }

            private void BuildModules(SimPart part, Part kspPart)
            {
                // the engines read their thrust directions from the nozzles, which the gimbals of the part move while steering:
                // read them at rest, as VesselState does, so the thrust does not change with the control input
                ResetGimbals(kspPart);
                try
                {
                    BuildModulesAtRest(part, kspPart);
                }
                finally
                {
                    RestoreGimbals();
                }
            }

            private readonly List<KeyValuePair<Transform, Quaternion>> _gimbalRotations = new List<KeyValuePair<Transform, Quaternion>>();

            private void ResetGimbals(Part kspPart)
            {
                _gimbalRotations.Clear();

                for (int i = 0; i < kspPart.Modules.Count; i++)
                {
                    // a locked gimbal is held at rest by KSP, and one that has not started yet has no rest rotations
                    if (!(kspPart.Modules[i] is ModuleGimbal gimbal) || gimbal.gimbalLock || gimbal.gimbalTransforms == null ||
                        gimbal.initRots == null)
                        continue;

                    int count = Mathf.Min(gimbal.gimbalTransforms.Count, gimbal.initRots.Count);
                    for (int j = 0; j < count; j++)
                    {
                        Transform gimbalTransform = gimbal.gimbalTransforms[j];
                        _gimbalRotations.Add(new KeyValuePair<Transform, Quaternion>(gimbalTransform, gimbalTransform.localRotation));
                        gimbalTransform.localRotation = gimbal.initRots[j];
                    }
                }
            }

            private void RestoreGimbals()
            {
                // in reverse, in case two gimbals share a transform
                for (int i = _gimbalRotations.Count - 1; i >= 0; i--)
                    _gimbalRotations[i].Key.localRotation = _gimbalRotations[i].Value;
                _gimbalRotations.Clear();
            }

            private void BuildModulesAtRest(SimPart part, Part kspPart)
            {
                for (int i = 0; i < kspPart.Modules.Count; i++)
                {
                    PartModule kspModule = kspPart.Modules[i];

                    if (kspModule is ModuleResourceIntake intake)
                    {
                        PartResourceDefinition? gathered = PartResourceLibrary.Instance.GetDefinition(intake.resourceName);
                        if (gathered != null)
                        {
                            _intakeResources.Add(gathered.id);
                            if (!intake.checkForOxygen)
                                _intakeResourcesWithoutOxygen.Add(gathered.id);
                        }
                    }

                    if (!TryBuildModule(part, kspModule, out SimPartModule? m))
                        continue;

                    m.Index = i;
                    part.Modules.Add(m);
                    _inversePartModuleMapping.Add(m, kspModule);
                }
            }

            private bool TryBuildModule(SimPart part, PartModule kspModule, [NotNullWhen(true)] out SimPartModule? m)
            {
                m = kspModule switch
                {
                    ModuleEngines kspEngine               => BuildModuleEngines(part, kspEngine),
                    LaunchClamp _                         => BuildLaunchClamp(part),
                    ModuleDecouplerBase kspModuleDecouple => BuildModuleDecouple(part, kspModuleDecouple),
                    ModuleDockingNode _                   => BuildDockingNode(part),
                    ModuleRCS kspModuleRCS                => BuildModuleRCS(part, kspModuleRCS),
                    _                                     => null
                } ?? kspModule.moduleName switch
                {
                    "ProceduralFairingDecoupler" => BuildProceduralFairingDecoupler(part),
                    "ModuleProceduralAvionics"   => BuildProceduralAvionics(part, kspModule),
                    "ModuleAvionics"             => BuildModuleAvionics(part, kspModule),
                    _                            => null
                };

                return m != null;
            }

            private SimPartModule BuildDockingNode(SimPart part)
            {
                var decoupler = SimModuleDockingNode.Borrow(part);

                return decoupler;
            }

            private SimPartModule BuildModuleDecouple(SimPart part, ModuleDecouplerBase kspModuleDecouple)
            {
                var decoupler = SimModuleDecouple.Borrow(part);

                decoupler.IsOmniDecoupler = kspModuleDecouple.isOmniDecoupler;

                return decoupler;
            }

            private SimLaunchClamp BuildLaunchClamp(SimPart part)
            {
                part.IsLaunchClamp = true;
                _vessel.HasLaunchClamp = true;
                return SimLaunchClamp.Borrow(part);
            }

            private SimModuleEngines BuildModuleEngines(SimPart part, ModuleEngines kspEngine)
            {
                var engine = SimModuleEngines.Borrow(part);

                engine.ThrottleLocked = kspEngine.throttleLocked;
                engine.MaxFuelFlow = kspEngine.maxFuelFlow;
                engine.MinFuelFlow = kspEngine.minFuelFlow;
                engine.G = kspEngine.g;
                engine.MaxThrust = kspEngine.maxThrust;
                engine.MinThrust = kspEngine.minThrust;
                engine.Clamp = kspEngine.CLAMP;
                // SolverEngines (RealFuels' ModuleEnginesRF, AJE) uses flameoutBar as a switch, float.MaxValue while flamed out
                // and 0 while running, and flames its engines out itself: only stock ModuleEngines has a flameout threshold
                engine.FlameoutBar = _solverEngine.IsInstance(kspEngine) ? 0 : kspEngine.flameoutBar;
                engine.FlowMultCap = kspEngine.flowMultCap;
                engine.FlowMultCapSharpness = kspEngine.flowMultCapSharpness;
                engine.AtmChangeFlow = kspEngine.atmChangeFlow;
                engine.UseAtmCurve = kspEngine.useAtmCurve;
                engine.UseAtmCurveIsp = kspEngine.useAtmCurveIsp;
                engine.UseThrottleIspCurve = kspEngine.useThrottleIspCurve;
                engine.UseThrustCurve = kspEngine.useThrustCurve;
                engine.UseVelCurve = kspEngine.useVelCurve;
                engine.UseVelCurveIsp = kspEngine.useVelCurveIsp;
                engine.ThrustCurve.LoadFromFloatCurve(kspEngine.thrustCurve);
                engine.ThrustCurvePeak = ThrustCurvePeak(kspEngine.thrustCurve);
                engine.ThrottleIspCurve.LoadFromFloatCurve(kspEngine.throttleIspCurve);
                engine.ThrottleIspCurveAtmStrength.LoadFromFloatCurve(kspEngine.throttleIspCurveAtmStrength);
                engine.VelCurve.LoadFromFloatCurve(kspEngine.velCurve);
                engine.VelCurveIsp.LoadFromFloatCurve(kspEngine.velCurveIsp);
                engine.ATMCurve.LoadFromFloatCurve(kspEngine.atmCurve);
                engine.ATMCurveIsp.LoadFromFloatCurve(kspEngine.atmCurveIsp);
                engine.AtmosphereCurve.LoadFromFloatCurve(kspEngine.atmosphereCurve);
                engine.ThrottleResponseRate = kspEngine.throttleResponseRate;
                engine.ThrottleIgniteLevelMult = kspEngine.throttleIgniteLevelMult;
                engine.ThrottleStartupMult = kspEngine.throttleStartupMult;
                engine.ThrottleStartedMult = kspEngine.throttleStartedMult;
                engine.ThrottleShutdownMult = kspEngine.throttleShutdownMult;
                engine.ThrottleInstant = kspEngine.throttleInstant;
                engine.ThrottleUseAlternate = kspEngine.throttleUseAlternate;

                engine.ThrustTransformMultipliers.Clear();
                foreach (double multiplier in kspEngine.thrustTransformMultipliers)
                    engine.ThrustTransformMultipliers.Add(multiplier);

                engine.ThrustDirectionVectors.Clear();
                foreach (Transform transform in kspEngine.thrustTransforms)
                    // thrust transforms point at the flamey end and we want to point at the pointy end
                    engine.ThrustDirectionVectors.Add(MathExtensions.WorldToV3Rotated(-transform.forward));

                engine.Propellants.Clear();
                foreach (Propellant p in kspEngine.propellants)
                    engine.Propellants.Add(new SimPropellant(p.id, p.ignoreForIsp, p.ratio, (SimFlowMode)p.GetFlowMode(),
                        PropellantDensity(p.id), p.ignoreForThrustCurve));

                part.IsThrottleLocked = kspEngine.throttleLocked;
                part.IsEngine = true;

                engine.ModuleSpoolupTime = 0;
                engine.IsModuleEnginesRf = false;

                // RealFuels' declared defaults, which also match the stock throttle response (its clamp is hardcoded at 0.005
                // and its throttleShutdownMult defaults to 100).  the placeholder curve keeps Evaluate from throwing.
                engine.PressureFed = false;
                engine.ThrottlePressureFedStartupMult = 5f;
                engine.ThrottleDownMult = 100f;
                engine.ThrottleClamp = 0.005f;
                engine.UseThrottleCurve = false;
                engine.ThrottleCurve.LoadFromFloatCurve(null);

                if (_isRealFuelsLoadedCorrectly)
                {
                    engine.IsModuleEnginesRf = _rfModuleEnginesRf.IsInstance(kspEngine);

                    if (engine.IsModuleEnginesRf)
                    {
                        engine.ModuleSpoolupTime = _rfSpoolUpTime.GetValue<float>(kspEngine);
                        engine.AutoCutoff = _rfAutoCutoff.GetValue<bool>(kspEngine);
                        engine.Ullage = _rfUllage.GetValue<bool>(kspEngine);
                        engine.PressureFed = _rfPressureFed.GetValue<bool>(kspEngine);
                        engine.ThrottlePressureFedStartupMult = _rfThrottlePressureFedStartupMult.GetValue<float>(kspEngine);
                        engine.ThrottleDownMult = _rfThrottleDownMult.GetValue<float>(kspEngine);
                        engine.ThrottleClamp = _rfThrottleClamp.GetValue<float>(kspEngine);

                        // RealFuels creates an empty throttleCurve in OnAwake when the config has none, and only uses it if it
                        // has a key at or after zero.  GetValue throws on a null, so read the field directly.
                        var throttleCurve = _rfThrottleCurve.FieldInfo()?.GetValue(kspEngine) as FloatCurve;
                        engine.UseThrottleCurve = throttleCurve != null && throttleCurve.maxTime >= 0f;
                        engine.ThrottleCurve.LoadFromFloatCurve(throttleCurve);

                        // RealFuels reads the thrust curve its own way: by one resource, or by the time since ignition, which
                        // the updater reads at every run
                        if (engine.UseThrustCurve && _rfCurveResource.IsValid && _rfThrustCurveUseTime.IsValid && _rfCurveTime.IsValid)
                        {
                            string curveResource = _rfCurveResource.GetValue<string>(kspEngine);
                            PartResourceDefinition? definition =
                                string.IsNullOrEmpty(curveResource) ? null : PartResourceLibrary.Instance.GetDefinition(curveResource);
                            engine.ThrustCurveResourceId = definition?.id ?? -1;
                            engine.ThrustCurveUseTime    = _rfThrustCurveUseTime.GetValue<bool>(kspEngine);
                        }
                    }
                }

                return engine;
            }

            private SimPartModule BuildModuleRCS(SimPart part, ModuleRCS kspModuleRCS)
            {
                var rcs = SimModuleRCS.Borrow(part);

                rcs.G = kspModuleRCS.G;
                rcs.ISPMult = kspModuleRCS.ispMult;
                rcs.ThrustPercentage = kspModuleRCS.thrustPercentage;
                rcs.MaxFuelFlow = kspModuleRCS.maxFuelFlow;
                rcs.IsJustForShow = _manager.FillStagingFacts && kspModuleRCS.isJustForShow;

                rcs.AtmosphereCurve.LoadFromFloatCurve(kspModuleRCS.atmosphereCurve);

                rcs.Propellants.Clear();

                foreach (Propellant p in kspModuleRCS.propellants)
                    rcs.Propellants.Add(new SimPropellant(p.id, p.ignoreForIsp, p.ratio, (SimFlowMode)p.GetFlowMode(),
                        PropellantDensity(p.id)));

                return rcs;
            }

            // a propellant that isn't in the resource library (a mod's config error) counts for nothing, as in KSP's
            // ModuleEngines.SetupPropellant, which logs it and leaves it out of the mixture
            private static double PropellantDensity(int id) => PartResourceLibrary.Instance.GetDefinition(id)?.density ?? 0;

            private SimProceduralFairingDecoupler BuildProceduralFairingDecoupler(SimPart part) => SimProceduralFairingDecoupler.Borrow(part);

            private SimModuleAvionics BuildProceduralAvionics(SimPart part, PartModule kspModule)
            {
                var avionics = SimModuleAvionics.Borrow(part);

                if (_isRP0LoadedCorrectly)
                    avionics.ControllableMass = _rp0ControllableMass.GetValue<float>(kspModule);

                return avionics;
            }

            private SimModuleAvionics BuildModuleAvionics(SimPart part, PartModule kspModule)
            {
                var avionics = SimModuleAvionics.Borrow(part);

                if (_isRP0LoadedCorrectly)
                    avionics.ControllableMass = _rp0MassLimit.GetValue<float>(kspModule);

                return avionics;
            }

            private static double GetModuleMass(Part kspPart, float defaultMass, ModifierStagingSituation sit)
            {
                double mass = 0;

                foreach (PartModule pm in kspPart.Modules)
                    if (pm is IPartMassModifier m)
                        mass += m.GetModuleMass(defaultMass, sit);

                return mass;
            }

            private void HandleCrewMass(SimPart part, Part kspPart)
            {
                part.CrewMass = 0;

                if (HighLogic.LoadedSceneIsFlight && kspPart.protoModuleCrew != null)
                {
                    foreach (ProtoCrewMember crewMember in kspPart.protoModuleCrew)
                        part.CrewMass += _crewMassDelegate(crewMember);
                }
                else if (HighLogic.LoadedSceneIsEditor)
                {
                    if (CrewAssignmentDialog.Instance is null || CrewAssignmentDialog.Instance.CurrentManifestUnsafe == null)
                        return;

                    PartCrewManifest partCrewManifest = CrewAssignmentDialog.Instance.CurrentManifestUnsafe.GetPartCrewManifest(kspPart.craftID);

                    if (partCrewManifest == null)
                        return;

                    ProtoCrewMember?[]? partCrew = null;
                    partCrewManifest.GetPartCrew(ref partCrew);

                    foreach (ProtoCrewMember? crewMember in partCrew)
                    {
                        if (crewMember == null) continue;
                        part.CrewMass += _crewMassDelegate(crewMember);
                    }
                }
            }
        }
    }
}
