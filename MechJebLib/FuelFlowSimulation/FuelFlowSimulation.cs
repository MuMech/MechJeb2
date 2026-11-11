/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MechJebLib.FuelFlowSimulation.PartModules;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.FuelFlowSimulation
{
    public class FuelFlowSimulation : AsyncJob
    {
        private const int MAXSTEPS = 10_000;

        // a thrust curve changes an engine's flow as its tanks drain, which a step at a fixed flow can't follow: while one
        // burns, a step moves the fill the curve is read at by at most this much, and the curve is read again for the next
        private const double THRUST_CURVE_FILL_STEP = 0.01;

        // but a step is never shorter than KSP's physics frame, which is how often KSP reads the curve itself
        private const double THRUST_CURVE_MIN_STEP = 0.02;

        public readonly List<FuelStats> Segments = new List<FuelStats>();

        // ReSharper disable once NullableWarningSuppressionIsUsed
        private FuelStats _currentSegment = null!;
        private double _time;
        private double _segmentImpulse;
        private bool   _segmentThrustCurve;
        private double _segmentPeakAccel;
        public bool DVLinearThrust = true; // include cos losses
        private readonly HashSet<SimPart> _partsWithResourceDrains = new HashSet<SimPart>();
        private readonly HashSet<SimPart> _partsWithRCSDrains = new HashSet<SimPart>();
        private readonly HashSet<SimPart> _partsWithRCSDrains2 = new HashSet<SimPart>();
        private bool _allocatedFirstSegment;

        public override void Run(object? o = null)
        {
            if (o == null)
                throw new ArgumentNullException(nameof(o));

            if (!(o is SimVessel vessel))
                throw new ArgumentException("o is not a SimVessel", nameof(o));

            _allocatedFirstSegment = false;
            _time = 0;
            Segments.Clear();
            vessel.MainThrottle = 1.0;
            vessel.InvalidateMass();

            try
            {
                vessel.ActivateEnginesAndRCS();

                while (vessel.CurrentStage >= 0) // FIXME: should stop mutating vessel.CurrentStage
                {
                    CancelToken.ThrowIfCancellationRequested();
                    SimulateStage(vessel);
                    ClearResiduals();
                    ComputeRcsMaxValues(vessel);
                    FinishSegment(vessel);
                    vessel.Stage();
                }

                Segments.Reverse();
            }
            finally
            {
                ClearRunState();
            }
        }

        // the vessel can be rebuilt between runs, which hands its parts back to the pool and on to the other simulation, so
        // however the run ends (including cancelled or faulted) we take our drains off the parts and stop holding them.
        private void ClearRunState()
        {
            ClearResourceDrainsAndResiduals();
            ClearRcsDrains();
            _partsWithRCSDrains2.Clear();
            _sources.Clear();
            _sourcesRCS.Clear();

            // ReSharper disable once NullableWarningSuppressionIsUsed
            _currentSegment = null!;
        }

        private void SimulateRCS(SimVessel vessel, bool max)
        {
            vessel.SaveRcsStatus();
            _partsWithRCSDrains2.Clear();

            double lastmass = vessel.Mass;

            int steps = MAXSTEPS;

            while (true)
            {
                if (steps-- == 0)
                    throw new Exception("FuelFlowSimulation hit max steps of " + MAXSTEPS + " steps in rcs calculations");

                CancelToken.ThrowIfCancellationRequested();

                vessel.UpdateRcsStats();
                vessel.UpdateActiveRcs();
                if (vessel.ActiveRcs.Count == 0)
                    break;

                UpdateRcsDrains(vessel);

                // nothing the thrusters draw would ever run out (air an intake gathers, a ratio of 0): the vessel would never change again
                double maxTime = RCSMaxTime();
                if (maxTime >= double.MaxValue)
                    break;

                double dt = MinimumTimeStep(maxTime);

                ApplyRcsDrains(dt);
                vessel.UpdateMass();
                FinishRcsSegment(max, dt, lastmass, vessel.Mass, vessel.RcsThrust);
                lastmass = vessel.Mass;
            }

            UnapplyRcsDrains();
            vessel.ResetRcsStatus();
            vessel.UpdateMass();
        }

        private void UnapplyRcsDrains()
        {
            foreach (SimPart p in _partsWithRCSDrains2)
                p.UnapplyRCSDrains();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ComputeRcsMinValues(SimVessel vessel) => SimulateRCS(vessel, false);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ComputeRcsMaxValues(SimVessel vessel) => SimulateRCS(vessel, true);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ComputeRcsUllageTime(SimVessel vessel)
        {
            _currentSegment.RcsUllageTime = 0.0;

            if (!vessel.ActiveEngineNeedsUllage()) return;

            // FIXME: read this from RFSettings via reflection
            double translateAxialCoefficientY = 1.5;
            // magic calculation that gives time to ullage up to 0.996 guaranteed ignition
            double a = vessel.RcsThrust / vessel.Mass;
            double rcsUllageTime = 0.35 / (translateAxialCoefficientY * a);

            _currentSegment.RcsUllageTime = rcsUllageTime;
        }

        private void SimulateStage(SimVessel vessel)
        {
            vessel.UpdateMass();
            vessel.UpdateEngineStats();
            vessel.UpdateActiveEngines();

            GetNextSegment(vessel);
            ComputeRcsMinValues(vessel);

            vessel.UpdateActiveRcs();
            ComputeRcsUllageTime(vessel);

            UpdateResourceDrainsAndResiduals(vessel);
            int activeEngines = vessel.ActiveEngines.Count;

            for (int steps = MAXSTEPS; steps > 0; steps--)
            {
                CancelToken.ThrowIfCancellationRequested();

                if (AllowedToStage(vessel))
                    return;

                // the running engines draw nothing that runs out, only massless propellants (an ElectricCharge-only engine) or
                // air an intake gathers: the vessel would never change again, so the stage ends here as if they had burned out
                double maxTime = ResourceMaxTime();
                if (maxTime >= double.MaxValue)
                    return;

                double curveMaxTime = ThrustCurveMaxTime(vessel);
                if (curveMaxTime < double.MaxValue)
                    _segmentThrustCurve = true;
                maxTime = Min(maxTime, curveMaxTime);

                double dt = MinimumTimeStep(maxTime);

                if (dt >= 0.02 && activeEngines != vessel.ActiveEngines.Count)
                {
                    ClearResiduals();
                    ComputeRcsMaxValues(vessel);
                    FinishSegment(vessel);
                    GetNextSegment(vessel);
                    // this segment carries on the stage's burn with the engines that are still running, none ignite
                    _currentSegment.SpoolUpTime = 0;
                    activeEngines = vessel.ActiveEngines.Count;
                }

                _time += dt;
                double stepThrust = SegmentThrust(vessel);
                _segmentImpulse += stepThrust * dt;
                AdvanceThrustCurveTimes(vessel, dt);
                if (vessel.Mass > 0)
                    _segmentPeakAccel = Max(_segmentPeakAccel, stepThrust / vessel.Mass);
                ApplyResourceDrains(dt);

                vessel.UpdateMass();
                vessel.UpdateEngineStats();
                vessel.UpdateActiveEngines();
                UpdateResourceDrainsAndResiduals(vessel);
            }

            throw new Exception("FuelFlowSimulation hit max steps of " + MAXSTEPS + " steps");
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ApplyRcsDrains(double dt)
        {
            foreach (SimPart part in _partsWithRCSDrains)
                part.ApplyRCSDrains(dt);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void ApplyResourceDrains(double dt)
        {
            foreach (SimPart part in _partsWithResourceDrains)
                part.ApplyResourceDrains(dt);
        }

        private void ClearRcsDrains()
        {
            foreach (SimPart part in _partsWithRCSDrains)
                part.ClearRCSDrains();

            _partsWithRCSDrains.Clear();
        }

        private void UpdateRcsDrains(SimVessel vessel)
        {
            ClearRcsDrains();

            for (int i = 0; i < vessel.ActiveRcs.Count; i++)
            {
                SimModuleRCS e = vessel.ActiveRcs[i];
                foreach (int resourceId in e.PropellantFlowModes.Keys)
                {
                    switch (e.PropellantFlowModes[resourceId])
                    {
                        case SimFlowMode.NO_FLOW:
                            UpdateRCSDrainsInPart(e.Part, e.ResourceConsumptions[resourceId], resourceId);
                            break;
                        case SimFlowMode.ALL_VESSEL:
                        case SimFlowMode.ALL_VESSEL_BALANCE:
                            UpdateRCSDrainsInParts(vessel.PartsRemainingInStage[vessel.CurrentStage], e.ResourceConsumptions[resourceId],
                                resourceId, false);
                            break;
                        case SimFlowMode.STAGE_PRIORITY_FLOW:
                        case SimFlowMode.STAGE_PRIORITY_FLOW_BALANCE:
                            UpdateRCSDrainsInParts(vessel.PartsRemainingInStage[vessel.CurrentStage], e.ResourceConsumptions[resourceId],
                                resourceId, true);
                            break;
                        case SimFlowMode.STAGE_STACK_FLOW:
                        case SimFlowMode.STAGE_STACK_FLOW_BALANCE:
                        case SimFlowMode.STACK_PRIORITY_SEARCH:
                            UpdateRCSDrainsInParts(e.Part.CrossFeedPartSet, e.ResourceConsumptions[resourceId], resourceId, true);
                            break;
                        case SimFlowMode.NULL:
                            break;
                        default:
                            throw new ArgumentOutOfRangeException();
                    }
                }
            }
        }

        private readonly List<SimPart> _sourcesRCS = new List<SimPart>();

        private void UpdateRCSDrainsInParts(IList<SimPart> parts, double resourceConsumption, int resourceId, bool usePriority)
        {
            int maxPriority = int.MinValue;

            _sourcesRCS.Clear();

            for (int i = 0; i < parts.Count; i++)
            {
                SimPart p = parts[i];

                if (!p.TryGetResource(resourceId, out SimResource resource))
                    continue;

                if (resource.Free)
                    continue;

                if (resource.Amount <= resource.ResidualThreshold + p.ResourceRequestRemainingThreshold)
                    continue;

                if (usePriority)
                {
                    if (p.ResourcePriority < maxPriority)
                        continue;

                    if (p.ResourcePriority > maxPriority)
                    {
                        _sourcesRCS.Clear();
                        maxPriority = p.ResourcePriority;
                    }
                }

                _sourcesRCS.Add(p);
            }

            // shared in proportion to what each tank holds, as for the engines (see UpdateResourceDrainsAndResidualsInParts)
            double total = TotalAmount(_sourcesRCS, resourceId);

            for (int i = 0; i < _sourcesRCS.Count; i++)
                UpdateRCSDrainsInPart(_sourcesRCS[i], resourceConsumption * Share(_sourcesRCS[i], resourceId, total), resourceId);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void UpdateRCSDrainsInPart(SimPart p, double resourceConsumption, int resourceId)
        {
            _partsWithRCSDrains.Add(p);
            _partsWithRCSDrains2.Add(p);
            p.AddRCSDrain(resourceId, resourceConsumption);
        }

        private void ClearResiduals()
        {
            foreach (SimPart part in _partsWithResourceDrains)
                part.ClearResiduals();
        }

        private void ClearResourceDrainsAndResiduals()
        {
            foreach (SimPart part in _partsWithResourceDrains)
            {
                part.ClearResourceDrains();
                part.ClearResiduals();
            }

            _partsWithResourceDrains.Clear();
        }

        private void UpdateResourceDrainsAndResiduals(SimVessel vessel)
        {
            ClearResourceDrainsAndResiduals();

            for (int i = 0; i < vessel.ActiveEngines.Count; i++)
            {
                SimModuleEngines e = vessel.ActiveEngines[i];
                foreach (int resourceId in e.PropellantFlowModes.Keys)
                    switch (e.PropellantFlowModes[resourceId])
                    {
                        case SimFlowMode.NO_FLOW:
                            UpdateResourceDrainsAndResidualsInPart(e.Part, e.ResourceConsumptions[resourceId], resourceId, e.ModuleResiduals);
                            break;
                        case SimFlowMode.ALL_VESSEL:
                        case SimFlowMode.ALL_VESSEL_BALANCE:
                            UpdateResourceDrainsAndResidualsInParts(vessel.PartsRemainingInStage[vessel.CurrentStage],
                                e.ResourceConsumptions[resourceId],
                                resourceId, false, e.ModuleResiduals);
                            break;
                        case SimFlowMode.STAGE_PRIORITY_FLOW:
                        case SimFlowMode.STAGE_PRIORITY_FLOW_BALANCE:
                            UpdateResourceDrainsAndResidualsInParts(vessel.PartsRemainingInStage[vessel.CurrentStage],
                                e.ResourceConsumptions[resourceId],
                                resourceId, true, e.ModuleResiduals);
                            break;
                        case SimFlowMode.STAGE_STACK_FLOW:
                        case SimFlowMode.STAGE_STACK_FLOW_BALANCE:
                        case SimFlowMode.STACK_PRIORITY_SEARCH:
                            UpdateResourceDrainsAndResidualsInParts(e.Part.CrossFeedPartSet, e.ResourceConsumptions[resourceId], resourceId, true,
                                e.ModuleResiduals);
                            break;
                        case SimFlowMode.NULL:
                            break;
                        default:
                            throw new ArgumentOutOfRangeException();
                    }
            }
        }

        private readonly List<SimPart> _sources = new List<SimPart>();

        private void UpdateResourceDrainsAndResidualsInParts(IList<SimPart> parts, double resourceConsumption, int resourceId, bool usePriority,
            double residual)
        {
            int maxPriority = int.MinValue;

            _sources.Clear();

            for (int i = 0; i < parts.Count; i++)
            {
                SimPart p = parts[i];

                if (!p.TryGetResource(resourceId, out SimResource resource))
                    continue;

                if (resource.Free)
                    continue;

                if (resource.Amount <= residual * resource.MaxAmount + p.ResourceRequestRemainingThreshold)
                    continue;

                if (usePriority)
                {
                    if (p.ResourcePriority < maxPriority)
                        continue;

                    if (p.ResourcePriority > maxPriority)
                    {
                        _sources.Clear();
                        maxPriority = p.ResourcePriority;
                    }
                }

                _sources.Add(p);
            }

            // like KSP's PartSet.ProcessRequest, the demand is shared between the tanks of the highest priority (or all of them,
            // without priority) in proportion to what each one holds, whatever the flow mode, _BALANCE or not: the tanks of a
            // group run dry together.  an equal split would run a smaller tank dry first, and drop it, or stage, early.
            double total = TotalAmount(_sources, resourceId);

            for (int i = 0; i < _sources.Count; i++)
                UpdateResourceDrainsAndResidualsInPart(_sources[i], resourceConsumption * Share(_sources[i], resourceId, total), resourceId,
                    residual);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double TotalAmount(List<SimPart> sources, int resourceId)
        {
            double total = 0;
            for (int i = 0; i < sources.Count; i++)
                if (sources[i].TryGetResource(resourceId, out SimResource resource))
                    total += resource.Amount;
            return total;
        }

        // the share of the demand this source takes.  every source holds more than its threshold, so the total is positive.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double Share(SimPart source, int resourceId, double total) =>
            source.TryGetResource(resourceId, out SimResource resource) ? resource.Amount / total : 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void UpdateResourceDrainsAndResidualsInPart(SimPart p, double resourceConsumption, int resourceId, double residual)
        {
            _partsWithResourceDrains.Add(p);
            p.AddResourceDrain(resourceId, resourceConsumption);
            p.UpdateResourceResidual(residual, resourceId);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double RCSMaxTime()
        {
            double maxTime = double.MaxValue;

            foreach (SimPart part in _partsWithRCSDrains)
                maxTime = Min(part.RCSMaxTime(), maxTime);

            return maxTime;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double MinimumTimeStep(double maxTime) => maxTime > 0.001 ? maxTime : 0.001;

        // the longest step the thrust curves of the running engines allow, in which none drifts further than the fill step
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double ThrustCurveMaxTime(SimVessel vessel)
        {
            double maxTime = double.MaxValue;

            for (int i = 0; i < vessel.ActiveEngines.Count; i++)
            {
                SimModuleEngines e = vessel.ActiveEngines[i];

                if (e.UseThrustCurve)
                    maxTime = Min(maxTime, Max(e.ThrustCurveMaxTime(THRUST_CURVE_FILL_STEP), THRUST_CURVE_MIN_STEP));
            }

            return maxTime;
        }

        // a thrust curve read by the time since ignition moves on with each step the engine burns
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AdvanceThrustCurveTimes(SimVessel vessel, double dt)
        {
            for (int i = 0; i < vessel.ActiveEngines.Count; i++)
            {
                SimModuleEngines e = vessel.ActiveEngines[i];
                if (e.UseThrustCurve && e.ThrustCurveUseTime)
                    e.ThrustCurveTime += dt;
            }
        }

        // the thrust a segment counts, with or without the cosine losses of canted engines
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double SegmentThrust(SimVessel vessel) => DVLinearThrust ? vessel.ThrustMagnitude : vessel.ThrustNoCosLoss;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ResourceMaxTime()
        {
            double maxTime = double.MaxValue;

            foreach (SimPart part in _partsWithResourceDrains)
                maxTime = Min(part.ResourceMaxTime(), maxTime);

            return maxTime;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void FinishRcsSegment(bool max, double deltaTime, double startMass, double endMass, double rcsThrust)
        {
            // no mass drained (rounding, in a very short step) would be 0/0
            double rcsDeltaV = startMass > endMass ? rcsThrust * deltaTime / (startMass - endMass) * Log(startMass / endMass) : 0;
            double rcsISP = startMass > endMass ? rcsDeltaV / (G0 * Log(startMass / endMass)) : 0;

            if (_currentSegment.RcsISP == 0)
                _currentSegment.RcsISP = rcsISP;
            if (_currentSegment.RcsThrust == 0)
                _currentSegment.RcsThrust = rcsThrust;

            if (max)
            {
                _currentSegment.MaxRcsDeltaV += rcsDeltaV;
                if (_currentSegment.RcsStartTMR == 0)
                    _currentSegment.RcsStartTMR = rcsThrust / startMass;
            }
            else
            {
                _currentSegment.MinRcsDeltaV += rcsDeltaV;
                _currentSegment.RcsEndTMR = _currentSegment.RcsThrust / endMass;
                _currentSegment.RcsMass += startMass - endMass;
                _currentSegment.RcsDeltaTime += deltaTime;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void FinishSegment(SimVessel vessel)
        {
            if (!_allocatedFirstSegment)
                return;

            double startMass = _currentSegment.StartMass;
            double endMass = vessel.Mass;
            double deltaTime = _time - _currentSegment.StartTime;
            // the mean thrust over the segment: a thrust curve lowers it as the tanks drain, so the thrust at the segment's
            // start would overstate the Δv and understate the burn time.  Without a curve the thrust is the one it starts with.
            double startThrust = _currentSegment.StartThrust;
            double thrust      = _segmentThrustCurve && deltaTime > 0 ? _segmentImpulse / deltaTime : startThrust;
            if (_segmentThrustCurve && startThrust > 0)
            {
                // the curve scales the flow at any throttle alike
                double meanRatio = thrust / startThrust;
                _currentSegment.Thrust    =  thrust;
                _currentSegment.MaxThrust *= meanRatio;
                _currentSegment.MinThrust *= meanRatio;
                if (endMass > 0)
                    _segmentPeakAccel = Max(_segmentPeakAccel, SegmentThrust(vessel) / endMass);
                _currentSegment.PeakAccel = _segmentPeakAccel;
            }

            double deltaV = startMass > endMass ? thrust * deltaTime / (startMass - endMass) * Log(startMass / endMass) : 0;
            double isp = startMass > endMass ? deltaV / (G0 * Log(startMass / endMass)) : 0;

            _currentSegment.ControllableMass = ComputeControllableMass(vessel);
            _currentSegment.DeltaTime = deltaTime;
            _currentSegment.EndMass = endMass;
            _currentSegment.DeltaV = deltaV;
            _currentSegment.Isp = isp;

            Segments.Add(_currentSegment);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ComputeControllableMass(SimVessel vessel)
        {
            double max = 0;
            foreach (SimModuleAvionics avionics in vessel.AvionicsRemainingInStage[vessel.CurrentStage])
                max = Max(avionics.ControllableMass, max);
            return max;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void GetNextSegment(SimVessel vessel)
        {
            double stagedMass = 0;
            if (_allocatedFirstSegment)
                stagedMass = _currentSegment.EndMass - vessel.Mass;
            else
                _allocatedFirstSegment = true;

            _segmentImpulse     = 0;
            _segmentThrustCurve = false;
            _segmentPeakAccel   = 0;

            double startThrust = SegmentThrust(vessel);
            _currentSegment = new FuelStats
            {
                KSPStage = vessel.CurrentStage,
                Thrust = startThrust,
                StartThrust = startThrust,
                MaxThrust = vessel.ThrustMaxMagnitude,
                MinThrust = vessel.ThrustMinMagnitude,
                StartTime = _time,
                StartMass = vessel.Mass,
                SpoolUpTime = vessel.SpoolupCurrent,
                StagedMass = stagedMass
            };

            foreach (SimModuleEngines e in vessel.ActiveEngines)
                _currentSegment.AddEngineSignature(e.Signature());

            _currentSegment.SortEngineSignatures();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool AllowedToStage(SimVessel vessel)
        {
            // always stage if all the engines are burned out
            if (vessel.ActiveEngines.Count == 0)
                return true;

            for (int i = 0; i < vessel.ActiveEngines.Count; i++)
            {
                SimModuleEngines e = vessel.ActiveEngines[i];

                if (e.Part.IsSepratron)
                    continue;

                // never stage an active engine, unless it has drop tanks, in which case it is held by those tanks below and is
                // dropped once they are empty even though it is still running (crossfeeding from the tanks which stay)
                if (e.Part.DecoupledInStage >= vessel.CurrentStage - 1 && !e.HasDropTanks(vessel.CurrentStage - 1))
                    return false;

                // never drop fuel that could be used
                if (e.WouldDropAccessibleFuelTank(vessel.CurrentStage - 1))
                    return false;
            }

            // do not trigger a stage that doesn't decouple anything -- until the engines burn out
            if (vessel.PartsRemainingInStage[vessel.CurrentStage - 1].Count == vessel.PartsRemainingInStage[vessel.CurrentStage].Count)
                return false;

            return vessel.CurrentStage > 0;
        }
    }
}
