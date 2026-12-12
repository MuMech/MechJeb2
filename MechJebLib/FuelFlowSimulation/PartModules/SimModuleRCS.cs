/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using MechJebLib.Interpolants;
using MechJebLib.Utils;
using static System.FormattableString;

namespace MechJebLib.FuelFlowSimulation.PartModules
{
    public class SimModuleRCS : SimPartModule
    {
        private static readonly ObjectPool<SimModuleRCS> _pool = new ObjectPool<SimModuleRCS>(New, m => m.Clear());
        public readonly List<SimPropellant> Propellants = new List<SimPropellant>();
        public readonly Dictionary<int, SimFlowMode> PropellantFlowModes = new Dictionary<int, SimFlowMode>();
        public readonly Dictionary<int, double> ResourceConsumptions = new Dictionary<int, double>();

        public readonly DoubleInterpolant AtmosphereCurve = DoubleInterpolant.Rent();

        public double G;

        // Isp and Thrust are read from KSP on each update for the fuel flow simulation; a staging manager
        // (SimVesselManager(fillStagingFacts: true)) leaves them at their defaults
        public double Isp;
        public double Thrust;
        public bool RcsEnabled;

        // KSP's isJustForShow, which the staging rules' enabled RCS test reads; the fuel flow simulation does not
        public bool IsJustForShow;
        private bool _savedRcsEnabled;
        public double ISPMult;
        public double ThrustPercentage;
        public double MaxFuelFlow;
        public double MassFlowRate;

        private double _atmPressure => Part.Vessel.ATMPressure;

        public override void Dispose() => _pool.Release(this);

        public static SimModuleRCS Borrow(SimPart part)
        {
            SimModuleRCS clamp = _pool.Borrow();
            clamp.Part = part;
            return clamp;
        }

        private static SimModuleRCS New() => new SimModuleRCS();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void UpdateRCSStatus()
        {
            if (CanDrawResources())
                return;

            RcsEnabled = false;
        }

        public void SaveStatus() => _savedRcsEnabled = RcsEnabled;

        public void ResetStatus() => RcsEnabled = _savedRcsEnabled;

        // FIXME: aggressively duplicates ModuleEngines code and should be moved to SimPart
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool CanDrawResources()
        {
            SimVessel vessel = Part.Vessel;

            foreach (int resourceId in ResourceConsumptions.Keys)
                switch (PropellantFlowModes[resourceId])
                {
                    case SimFlowMode.NO_FLOW:
                        if (!PartHasResource(Part, resourceId))
                            return false;
                        break;
                    case SimFlowMode.ALL_VESSEL:
                    case SimFlowMode.ALL_VESSEL_BALANCE:
                    case SimFlowMode.STAGE_PRIORITY_FLOW:
                    case SimFlowMode.STAGE_PRIORITY_FLOW_BALANCE:
                        if (!PartsHaveResource(vessel.PartsRemainingInStage[vessel.CurrentStage], resourceId))
                            return false;
                        break;
                    case SimFlowMode.STAGE_STACK_FLOW:
                    case SimFlowMode.STAGE_STACK_FLOW_BALANCE:
                    case SimFlowMode.STACK_PRIORITY_SEARCH:
                        if (!PartsHaveResource(Part.CrossFeedPartSet, resourceId))
                            return false;
                        break;
                    case SimFlowMode.NULL:
                        return false;
                    default:
                        return false;
                }

            return true;
        }

        // FIXME: aggressively duplicates ModuleEngines code and should be moved to SimPart
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool PartHasResource(SimPart part, int resourceId)
        {
            if (part.TryGetResource(resourceId, out SimResource resource))
                return resource.Amount > part.ResourceRequestRemainingThreshold;
            return false;
        }

        // FIXME: aggressively duplicates ModuleEngines code and should be moved to SimPart
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool PartsHaveResource(IReadOnlyList<SimPart> parts, int resourceId)
        {
            for (int i = 0; i < parts.Count; i++)
                if (PartHasResource(parts[i], resourceId))
                    return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update()
        {
            Isp = AtmosphereCurve.Evaluate(_atmPressure);
            double exhaustVel = Isp * G * ISPMult;
            MassFlowRate = MaxFuelFlow * (ThrustPercentage * 0.01);
            Thrust = exhaustVel * MassFlowRate;
            SetConsumptionRates();
        }

        public void Activate() => RcsEnabled = true;

        protected override void Clear()
        {
            base.Clear();
            G = 0;
            Isp = 0;
            Thrust = 0;
            RcsEnabled = false;
            _savedRcsEnabled = false;
            IsJustForShow = false;
            ISPMult = 0;
            ThrustPercentage = 0;
            MaxFuelFlow = 0;
            MassFlowRate = 0;
            Propellants.Clear();
            PropellantFlowModes.Clear();
            ResourceConsumptions.Clear();
            AtmosphereCurve.Clear();
        }

        // FIXME: direct copypasta from SimModuleEngines
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void SetConsumptionRates()
        {
            ResourceConsumptions.Clear();
            PropellantFlowModes.Clear();

            double totalDensity = 0;

            for (int j = 0; j < Propellants.Count; j++)
            {
                SimPropellant p = Propellants[j];
                double density = p.density;

                // skip zero density (eC, air intakes, etc) assuming those are available and infinite
                if (density <= 0)
                    continue;

                if (!PropellantFlowModes.ContainsKey(p.id))
                    PropellantFlowModes.Add(p.id, p.FlowMode);

                // ignoreForIsp fuels are not part of the total density
                if (p.ignoreForIsp)
                    continue;

                totalDensity += p.ratio * density;
            }

            // like KSP's ModuleRCS (getMaxFuelFlow is 0 for a mixture with no density): without a propellant that has mass and
            // counts for the Isp there is no fuel flow, so no thrust.  KSP's maxFuelFlow already is 0 for such a thruster.
            if (totalDensity <= 0)
            {
                PropellantFlowModes.Clear();
                MassFlowRate = 0;
                Thrust = 0;
                return;
            }

            // this is also the volume flow rate of the non-ignoreForIsp fuels.  although this is a bit janky since the p.ratios in most
            // stock engines sum up to 2, not 1 (1.1 + 0.9), so this is not per-liter but per-summed-ratios (the massflowrate you get out
            // of the atmosphere curves (above) are also similarly adjusted by these ratios -- it is a bit of a horror show).
            double volumeFlowRate = MassFlowRate / totalDensity;

            for (int j = 0; j < Propellants.Count; j++)
            {
                SimPropellant p = Propellants[j];
                double density = p.density;

                // this is the individual propellant volume rate.  we are including the ignoreForIsp fuels in this loop and this will
                // correctly calculate the volume rates of all the propellants, in L/sec.  if you sum these it'll be larger than the
                // volumeFlowRate by including both the ignoreForIsp fuels and if the ratios sum up to more than one.
                double propVolumeRate = p.ratio * volumeFlowRate;

                // skip zero density here as well
                if (density <= 0)
                    continue;

                if (ResourceConsumptions.ContainsKey(p.id))
                    ResourceConsumptions[p.id] += propVolumeRate;
                else
                    ResourceConsumptions.Add(p.id, propVolumeRate);
            }
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine(ModuleLine("SimModuleRCS", CommonFieldList()));
            sb.AppendLine(Invariant(
                $"  G={G:G17} Isp={Isp:G17} Thrust={Thrust:G17} RcsEnabled={RcsEnabled} ISPMult={ISPMult:G17} ThrustPercentage={ThrustPercentage:G17} MaxFuelFlow={MaxFuelFlow:G17} MassFlowRate={MassFlowRate:G17}"));
            sb.AppendLine(Invariant($"  AtmosphereCurve: {AtmosphereCurve}"));
            sb.Append("  Propellants:");
            foreach (SimPropellant p in Propellants)
                sb.Append(Invariant(
                    $" [id={p.id} ignoreForIsp={p.ignoreForIsp} ratio={p.ratio:G17} flowMode={p.FlowMode} density={p.density:G17}]"));
            return sb.ToString();
        }
    }
}
