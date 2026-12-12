/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using MechJebLib.Interpolants;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using static MechJebLib.Utils.Statics;
using static System.FormattableString;

namespace MechJebLib.FuelFlowSimulation.PartModules
{
    public enum SimFlowMode
    {
        NO_FLOW,
        ALL_VESSEL,
        STAGE_PRIORITY_FLOW,
        STACK_PRIORITY_SEARCH,
        ALL_VESSEL_BALANCE,
        STAGE_PRIORITY_FLOW_BALANCE,
        STAGE_STACK_FLOW,
        STAGE_STACK_FLOW_BALANCE,
        NULL
    }

    public class SimModuleEngines : SimPartModule
    {
        private static readonly ObjectPool<SimModuleEngines> _pool = new ObjectPool<SimModuleEngines>(New, m => m.Clear());

        public readonly List<SimPropellant> Propellants = new List<SimPropellant>();
        public readonly Dictionary<int, SimFlowMode> PropellantFlowModes = new Dictionary<int, SimFlowMode>();
        public readonly Dictionary<int, double> ResourceConsumptions = new Dictionary<int, double>();
        public readonly List<double> ThrustTransformMultipliers = new List<double>();
        public readonly List<V3> ThrustDirectionVectors = new List<V3>();

        public bool IsOperational;
        public double FlowMultiplier;
        public double MultFlow;
        public V3 ThrustCurrent;
        public V3 ThrustMax;
        public V3 ThrustMin;
        public double MassFlowRate;
        public double ISP;
        public float G;
        public float MaxFuelFlow;
        public float MaxThrust;
        public float MinFuelFlow;
        public float MinThrust;
        public float MultIsp;
        public float Clamp;

        // a thrust curve changes an engine's flow as its tanks drain, which a step at a fixed flow can't follow: while one
        // burns, a step moves the fill the curve is read at by at most this much, and the curve is read again for the next
        public const double THRUST_CURVE_FILL_STEP = 0.01;

        // but a step is never shorter than KSP's physics frame, which is how often KSP reads the curve itself
        public const double THRUST_CURVE_MIN_STEP = 0.02;

        // KSP flames an engine out when its flow multiplier drops below this (ModuleEngines.CalculateThrust).  0 on a
        // SolverEngines engine, which uses the field as its own flameout switch
        public double FlameoutBar;

        // RealFuels reads the thrust curve at the fill of its curveResource alone, net of the residuals (-1: KSP's reading, the
        // emptiest propellant), or with thrustCurveUseTime at the seconds since ignition, ThrustCurveTime, which the simulation
        // advances as the engine burns
        public int    ThrustCurveResourceId = -1;
        public bool   ThrustCurveUseTime;
        public double ThrustCurveTime;

        // the highest key of the thrust curve (0: not known, no cutoff).  a curve read by fill counts the engine as burned out
        // once it reads under THRUST_CURVE_CUTOFF of it: a solid motor's curve tails off towards 0 on the empty motor, and its
        // last propellant would burn at next to no thrust for hours, where the game's thrust has long faded out.  and its fill
        // step shrinks with the reading, so that a step is about the same time all through the burn: the tail-off, which
        // burns slowly, is followed as closely as the rest, and the cutoff is found within a short step
        public double ThrustCurvePeak;
        public const double THRUST_CURVE_CUTOFF = 0.01;
        private bool _thrustCurveBurnedOut;
        public float FlowMultCap;
        public float FlowMultCapSharpness;
        public bool ThrottleLocked;
        public float ThrottleLimiter;
        public bool AtmChangeFlow;
        public bool UseAtmCurve;
        public bool UseAtmCurveIsp;
        public bool UseThrottleIspCurve;
        public bool UseThrustCurve;
        public bool UseVelCurve;
        public bool UseVelCurveIsp;
        public double ModuleResiduals;
        public double ModuleSpoolupTime;
        public bool AutoCutoff;
        public bool NoPropellants;

        // in flight, KSP has fired this engine's stage and the engine is not ignited (shut down by the player, an action
        // group or an autopilot): the simulation does not light it again
        public bool IsShutdown;

        public bool IsModuleEnginesRf;
        public bool IsUnrestartableDeadEngine;
        public bool Ullage;

        // ModuleEngines throttle response and ignition state
        public float ThrottleResponseRate;
        public float ThrottleIgniteLevelMult;
        public float ThrottleStartupMult;
        public float ThrottleStartedMult;
        public float ThrottleShutdownMult;
        public bool ThrottleInstant;
        public bool ThrottleUseAlternate;
        public bool IndependentThrottle;
        public float IndependentThrottlePercentage;
        public float CurrentThrottle;
        public bool EngineIgnited;
        public bool Flameout;

        // what the staging rules read, as KSP has it (finalThrust, engineShutdown, allowShutdown); the fuel flow simulation reads
        // none of these. Only a staging manager (SimVesselManager(fillStagingFacts: true)) fills them: elsewhere they stay at
        // their defaults
        public double FinalThrust;
        public bool EngineShutdown;
        public bool AllowShutdown = true;

        // KSP's IsUnrestartableDeadEngine() as is, where IsUnrestartableDeadEngine above, the fuel flow simulation's, is false
        // while the vessel has a launch clamp. Read through MechJebLib.Staging.StagingFacts.IsUnrestartableDeadEngineKsp, which
        // asks the vessel's staging fact reader when there is one; with none, the fact as set
        public bool IsUnrestartableDeadEngineKspFact;
        public int  DeadEngineGeneration = -1;

        // ModuleEnginesRF throttle response and ignition state, left at RealFuels' declared defaults on other engines
        public bool PressureFed;
        public float ThrottlePressureFedStartupMult;
        public float ThrottleDownMult;
        public float ThrottleClamp;
        public bool UseThrottleCurve;
        public bool Ignited;

        public readonly DoubleInterpolant ThrustCurve = DoubleInterpolant.Rent();
        public readonly DoubleInterpolant ThrottleIspCurve = DoubleInterpolant.Rent();
        public readonly DoubleInterpolant ThrottleIspCurveAtmStrength = DoubleInterpolant.Rent();
        public readonly DoubleInterpolant VelCurve = DoubleInterpolant.Rent();
        public readonly DoubleInterpolant VelCurveIsp = DoubleInterpolant.Rent();
        public readonly DoubleInterpolant ATMCurve = DoubleInterpolant.Rent();
        public readonly DoubleInterpolant ATMCurveIsp = DoubleInterpolant.Rent();
        public readonly DoubleInterpolant AtmosphereCurve = DoubleInterpolant.Rent();

        // ModuleEnginesRF's remapping of the requested throttle to the output throttle, only used if UseThrottleCurve
        public readonly DoubleInterpolant ThrottleCurve = DoubleInterpolant.Rent();

        private double _throttle   => Part.Vessel.MainThrottle;
        private double _atmPressure => Part.Vessel.ATMPressure;
        private double _atmDensity  => Part.Vessel.ATMDensity;
        private double _machNumber  => Part.Vessel.MachNumber;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Activate() => IsOperational = true;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void UpdateEngineStatus()
        {
            if (CanDrawResources())
                return;

            IsOperational = false;

            if (!AutoCutoff)
                return;

            foreach (SimPart part in Part.SymmetryCounterParts)
            {
                foreach (SimPartModule module in part.Modules)
                {
                    if (!(module is SimModuleEngines engine))
                        continue;
                    engine.IsOperational = false;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool CanDrawResources()
        {
            if (NoPropellants)
                return false;

            // a flow multiplier under the bar flames the engine out: an air-breather too high up, or a thrust curve near its end
            if (FlowMultiplier < FlameoutBar)
                return false;

            if (UseThrustCurve && _thrustCurveBurnedOut)
                return false;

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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool PartHasResource(SimPart part, int resourceId)
        {
            if (!part.TryGetResource(resourceId, out SimResource resource))
                return false;

            // no air to gather in vacuum, so an air-breathing engine stops there (KSP's flow Clamp would otherwise keep it
            // running on free air with next to no thrust, for millions of seconds); nor in an atmosphere with no oxygen
            if (resource.FromIntake && (_atmDensity <= 0 || (resource.NeedsOxygen && !Part.Vessel.ATMOxygen)))
                return false;

            return resource.Amount > resource.MaxAmount * ModuleResiduals + part.ResourceRequestRemainingThreshold;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool PartsHaveResource(IReadOnlyList<SimPart> parts, int resourceId)
        {
            for (int i = 0; i < parts.Count; i++)
                if (PartHasResource(parts[i], resourceId))
                    return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void Dispose() => _pool.Release(this);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static SimModuleEngines Borrow(SimPart part)
        {
            SimModuleEngines engine = _pool.Borrow();
            engine.Part = part;
            return engine;
        }

        protected override void Clear()
        {
            base.Clear();
            IsOperational = false;
            FlowMultiplier = 0;
            MultFlow = 0;
            ThrustCurrent = V3.zero;
            ThrustMax = V3.zero;
            ThrustMin = V3.zero;
            MassFlowRate = 0;
            ISP = 0;
            G = 0;
            MaxFuelFlow = 0;
            MaxThrust = 0;
            MinFuelFlow = 0;
            MinThrust = 0;
            MultIsp = 0;
            Clamp = 0;
            FlowMultCap = 0;
            FlowMultCapSharpness = 0;
            ThrottleLocked = false;
            ThrottleLimiter = 0;
            AtmChangeFlow = false;
            UseAtmCurve = false;
            UseAtmCurveIsp = false;
            UseThrottleIspCurve = false;
            UseThrustCurve = false;
            UseVelCurve = false;
            UseVelCurveIsp = false;
            ModuleResiduals = 0;
            ModuleSpoolupTime = 0;
            AutoCutoff = false;
            NoPropellants = false;
            IsShutdown = false;
            IsModuleEnginesRf = false;
            IsUnrestartableDeadEngine = false;
            Ullage = false;
            ThrottleResponseRate = 0;
            ThrottleIgniteLevelMult = 0;
            ThrottleStartupMult = 0;
            ThrottleStartedMult = 0;
            ThrottleShutdownMult = 0;
            ThrottleInstant = false;
            ThrottleUseAlternate = false;
            IndependentThrottle = false;
            IndependentThrottlePercentage = 0;
            CurrentThrottle = 0;
            EngineIgnited = false;
            Flameout = false;
            FinalThrust = 0;
            EngineShutdown = false;
            AllowShutdown = true;
            IsUnrestartableDeadEngineKspFact = false;
            DeadEngineGeneration = -1;
            PressureFed = false;
            ThrottlePressureFedStartupMult = 0;
            ThrottleDownMult = 0;
            ThrottleClamp = 0;
            UseThrottleCurve = false;
            Ignited = false;
            FlameoutBar = 0;
            ThrustCurveResourceId = -1;
            ThrustCurveUseTime = false;
            ThrustCurveTime = 0;
            ThrustCurvePeak = 0;
            _thrustCurveBurnedOut = false;
            ThrustDirectionVectors.Clear();
            PropellantFlowModes.Clear();
            ResourceConsumptions.Clear();
            Propellants.Clear();
            ThrustTransformMultipliers.Clear();
            ThrustCurve.Clear();
            ThrottleIspCurve.Clear();
            ThrottleIspCurveAtmStrength.Clear();
            VelCurve.Clear();
            VelCurveIsp.Clear();
            ATMCurve.Clear();
            ATMCurveIsp.Clear();
            AtmosphereCurve.Clear();
            ThrottleCurve.Clear();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SimModuleEngines New() => new SimModuleEngines();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool DrawingFuelFromPartDroppedInStage(SimPart p, int resourceId, int stageNum) =>
            PartHasResource(p, resourceId) && p.DecoupledInStage == stageNum;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool DrawingFuelFromPartsDroppedInStage(IList<SimPart> parts, int resourceId, int stageNum)
        {
            for (int i = 0; i < parts.Count; i++)
                if (PartHasResource(parts[i], resourceId) && parts[i].DecoupledInStage == stageNum)
                    return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool PartHasCapacityFor(SimPart p, int resourceId) =>
            p.TryGetResource(resourceId, out SimResource resource) && resource.MaxAmount > p.ResourceRequestRemainingThreshold;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool PartsDroppedInStageHaveCapacityFor(IList<SimPart> parts, int resourceId, int stageNum)
        {
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].DecoupledInStage == stageNum && PartHasCapacityFor(parts[i], resourceId))
                    return true;
            return false;
        }

        // true if the engine can draw on a tank which is dropped along with it in stageNum, whether or not that tank is empty yet.
        // this uses the capacity, so that the engine still has its drop tanks after it has drained them.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool HasDropTanks(int stageNum)
        {
            SimVessel vessel = Part.Vessel;

            foreach (int resourceId in ResourceConsumptions.Keys)
                switch (PropellantFlowModes[resourceId])
                {
                    case SimFlowMode.NO_FLOW:
                        if (Part.DecoupledInStage == stageNum && PartHasCapacityFor(Part, resourceId))
                            return true;
                        break;
                    case SimFlowMode.ALL_VESSEL:
                    case SimFlowMode.ALL_VESSEL_BALANCE:
                    case SimFlowMode.STAGE_PRIORITY_FLOW:
                    case SimFlowMode.STAGE_PRIORITY_FLOW_BALANCE:
                        if (PartsDroppedInStageHaveCapacityFor(vessel.PartsRemainingInStage[vessel.CurrentStage], resourceId, stageNum))
                            return true;
                        break;
                    case SimFlowMode.STAGE_STACK_FLOW:
                    case SimFlowMode.STAGE_STACK_FLOW_BALANCE:
                    case SimFlowMode.STACK_PRIORITY_SEARCH:
                        if (PartsDroppedInStageHaveCapacityFor(Part.CrossFeedPartSet, resourceId, stageNum))
                            return true;
                        break;
                }

            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool WouldDropAccessibleFuelTank(int stageNum)
        {
            SimVessel vessel = Part.Vessel;

            foreach (int resourceId in ResourceConsumptions.Keys)
                switch (PropellantFlowModes[resourceId])
                {
                    case SimFlowMode.NO_FLOW:
                        if (DrawingFuelFromPartDroppedInStage(Part, resourceId, stageNum))
                            return true;
                        break;
                    case SimFlowMode.ALL_VESSEL:
                    case SimFlowMode.ALL_VESSEL_BALANCE:
                    case SimFlowMode.STAGE_PRIORITY_FLOW:
                    case SimFlowMode.STAGE_PRIORITY_FLOW_BALANCE:
                        if (DrawingFuelFromPartsDroppedInStage(vessel.PartsRemainingInStage[vessel.CurrentStage], resourceId, stageNum))
                            return true;
                        break;
                    case SimFlowMode.STAGE_STACK_FLOW:
                    case SimFlowMode.STAGE_STACK_FLOW_BALANCE:
                    case SimFlowMode.STACK_PRIORITY_SEARCH:
                        if (DrawingFuelFromPartsDroppedInStage(Part.CrossFeedPartSet, resourceId, stageNum))
                            return true;
                        break;
                }

            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update()
        {
            ISP = ISPAtConditions(FlowFraction(_throttle * 0.01 * ThrottleLimiter));
            FlowMultiplier = FlowMultiplierAtConditions();
            MassFlowRate = FlowRateAtConditions();
            RefreshThrust();
            SetConsumptionRates();
        }

        // KSP's ModuleEngines.OnLoad derives the fuel flows from the thrusts at the vacuum isp, but an engine which leaves a fuel
        // flow at zero gets it from its thrust here.  the flow and the thrusts both use these, so they agree.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double EffectiveMinFuelFlow() =>
            MinFuelFlow == 0 && MinThrust > 0 ? MinThrust / (AtmosphereCurve.Evaluate(0f) * G) : MinFuelFlow;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double EffectiveMaxFuelFlow() =>
            MaxFuelFlow == 0 && MaxThrust > 0 ? MaxThrust / (AtmosphereCurve.Evaluate(0f) * G) : MaxFuelFlow;

        // the fuel flow at a throttle (the main throttle times the limiter, 0 to 1), as a fraction of the max flow: where the
        // throttle Isp curve is read, as KSP's ModuleEngines and RealFuels' solver read it
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double FlowFraction(double throttle)
        {
            double maxFlow = EffectiveMaxFuelFlow();
            return maxFlow > 0 ? Lerp(EffectiveMinFuelFlow(), maxFlow, throttle) / maxFlow : 0;
        }

        // the thrust at a throttle (0 to 1), with the Isp at that throttle (the same at any throttle without a throttle Isp curve)
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ThrustAtThrottle(double throttle)
        {
            double isp = UseThrottleIspCurve ? ISPAtConditions(FlowFraction(throttle)) : ISP;
            return Lerp(EffectiveMinFuelFlow(), EffectiveMaxFuelFlow(), throttle) * FlowMultiplier * isp * G * MultIsp * MultFlow;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double FlowRateAtConditions() =>
            // as in KSP's ModuleEngines.RequiredPropellantMass, multFlow (TestFlight's thrust-loss failures) scales the mass flow
            // along with the flowMultiplier, so it lowers the thrust and lengthens the burn without changing the isp
            Lerp(EffectiveMinFuelFlow(), EffectiveMaxFuelFlow(), _throttle * 0.01f * ThrottleLimiter) * FlowMultiplier * MultFlow;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void RefreshThrust()
        {
            ThrustCurrent = V3.zero;
            ThrustMax = V3.zero;
            ThrustMin = V3.zero;

            double thrustLimiter = ThrottleLimiter / 100f;

            // each at its own throttle's Isp: the throttle Isp curve lowers the Isp at low flow
            double eMaxThrust = ThrustAtThrottle(thrustLimiter);
            double eMinThrust = ThrottleLocked ? eMaxThrust : ThrustAtThrottle(0);
            // the MassFlowRate already carries the FlowMultiplier and MultFlow
            double eCurrentThrust = MassFlowRate * ISP * G * MultIsp;

            for (int i = 0; i < ThrustDirectionVectors.Count; i++)
            {
                V3 thrustDirectionVector = ThrustDirectionVectors[i];

                double thrustTransformMultiplier = ThrustTransformMultipliers[i];

                ThrustCurrent += eCurrentThrust * thrustDirectionVector * thrustTransformMultiplier;
                ThrustMax += eMaxThrust * thrustDirectionVector * thrustTransformMultiplier;
                ThrustMin += eMinThrust * thrustDirectionVector * thrustTransformMultiplier;
            }
        }

        // for a single EngineModule, determine its flowMultiplier, subject to atmDensity + machNumber
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double FlowMultiplierAtConditions()
        {
            double flowMultiplier = 1;

            if (AtmChangeFlow)
            {
                if (UseAtmCurve)
                    flowMultiplier = ATMCurve.Evaluate(_atmDensity * 40 / 49);
                else
                    flowMultiplier = _atmDensity * 40 / 49;
            }

            if (UseThrustCurve)
            {
                double reading = ThrustCurve.Evaluate(ThrustCurveMidStep());
                _thrustCurveBurnedOut = !ThrustCurveUseTime && reading < THRUST_CURVE_CUTOFF * ThrustCurvePeak;
                flowMultiplier *= reading;
            }

            if (UseVelCurve)
                flowMultiplier *= VelCurve.Evaluate(_machNumber);

            if (flowMultiplier > FlowMultCap)
            {
                double excess = flowMultiplier - FlowMultCap;
                flowMultiplier = FlowMultCap + excess / (FlowMultCapSharpness + excess / FlowMultCap);
            }

            // some engines have e.Clamp set to float.MaxValue so we have to have the e.Clamp < 1 sanity check here
            if (flowMultiplier < Clamp && Clamp < 1)
                flowMultiplier = Clamp;

            return flowMultiplier;
        }

        // where the thrust curve is read, and the time in which that point would cross the whole curve at the drains of the
        // current step.  as in KSP's ModuleEngines.ModifyFlow, it is the fill of the emptiest of the propellants over the parts
        // the engine draws each from, less the residuals, as a fraction of their capacity: a propellant with
        // ignoreForThrustCurve, or one nothing on the vessel holds, is left out.  RealFuels reads it at its curve resource
        // alone, as a fraction of the capacity above the residuals, or with thrustCurveUseTime at the seconds since ignition
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private (double at, double maxTime) ThrustCurveReading()
        {
            if (ThrustCurveUseTime)
                return (ThrustCurveTime, ThrustCurve.MaxT > 0 && !double.IsInfinity(ThrustCurve.MaxT) ? ThrustCurve.MaxT : double.MaxValue);

            bool   byResource = ThrustCurveResourceId >= 0;
            double ratio      = 1;
            double maxTime    = double.MaxValue;

            for (int i = 0; i < Propellants.Count; i++)
            {
                SimPropellant p = Propellants[i];

                if (byResource ? p.id != ThrustCurveResourceId : p.ignoreForThrustCurve)
                    continue;

                PropellantTotals(p, out double amount, out double capacity, out double drain);

                double usable = byResource ? capacity * (1 - ModuleResiduals) : capacity;
                if (usable <= 0)
                    continue;

                ratio = System.Math.Min(ratio, System.Math.Max(amount - capacity * ModuleResiduals, 0) / usable);
                if (drain > 0)
                    maxTime = System.Math.Min(maxTime, usable / drain);
            }

            return (ratio, maxTime);
        }

        // the step's flow is held for the whole step, so the curve is read at the middle of the step the simulation will take:
        // read at its start, a curve that falls steeply (a solid motor's tail-off) gives each step too much flow and the burn
        // ends early.  the step moves the reading by the fill step, or the minimum step's worth at the drains last applied, and
        // the last one ends where the propellant runs out
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ThrustCurveMidStep()
        {
            (double at, double maxTime) = ThrustCurveReading();

            if (maxTime >= double.MaxValue)
                return at;

            double stepTime = System.Math.Max(ThrustCurveFillStep(at) * maxTime, THRUST_CURVE_MIN_STEP);

            if (ThrustCurveUseTime)
                return at + 0.5 * stepTime;

            return at - 0.5 * System.Math.Min(stepTime / maxTime, at);
        }

        // the time in which the point the thrust curve is read at moves by its fill step, at the drains of the current step
        public double ThrustCurveMaxTime()
        {
            (double at, double maxTime) = ThrustCurveReading();
            return maxTime < double.MaxValue ? ThrustCurveFillStep(at) * maxTime : maxTime;
        }

        // the fill step, shrunk by the curve's reading at the start of the step over its peak (see ThrustCurvePeak), down to
        // the cutoff's share of it.  and halved until the curve at the step's end still reads at least half of its start: a
        // tail-off can fall off a cliff within one step (RO's Castor 30XL: from 0.23 to 0.001 over the last 0.23 % of the fill),
        // and a step that spans it holds the reading at its middle all the way down, or ends the burn over the cliff's edge
        private const double THRUST_CURVE_MIN_FILL_STEP = 1e-6;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ThrustCurveFillStep(double at)
        {
            if (ThrustCurveUseTime || ThrustCurvePeak <= 0)
                return THRUST_CURVE_FILL_STEP;

            double reading = ThrustCurve.Evaluate(at);
            double step    = THRUST_CURVE_FILL_STEP * System.Math.Min(System.Math.Max(reading / ThrustCurvePeak, THRUST_CURVE_CUTOFF), 1);

            while (step > THRUST_CURVE_MIN_FILL_STEP && ThrustCurve.Evaluate(System.Math.Max(at - step, 0)) < 0.5 * reading)
                step *= 0.5;

            return step;
        }

        // the amount, capacity and current drain of a propellant over the parts the engine draws it from: the sets KSP's
        // Part.GetConnectedResourceTotals sums for the propellant's flow mode
        private void PropellantTotals(SimPropellant p, out double amount, out double capacity, out double drain)
        {
            amount   = 0;
            capacity = 0;
            drain    = 0;

            switch (p.FlowMode)
            {
                case SimFlowMode.NO_FLOW:
                    AddResourceTotals(Part, p.id, ref amount, ref capacity, ref drain);
                    break;
                case SimFlowMode.ALL_VESSEL:
                case SimFlowMode.ALL_VESSEL_BALANCE:
                case SimFlowMode.STAGE_PRIORITY_FLOW:
                case SimFlowMode.STAGE_PRIORITY_FLOW_BALANCE:
                    AddResourceTotals(Part.Vessel.PartsRemainingInStage[Part.Vessel.CurrentStage], p.id, ref amount, ref capacity, ref drain);
                    break;
                case SimFlowMode.STAGE_STACK_FLOW:
                case SimFlowMode.STAGE_STACK_FLOW_BALANCE:
                case SimFlowMode.STACK_PRIORITY_SEARCH:
                    AddResourceTotals(Part.CrossFeedPartSet, p.id, ref amount, ref capacity, ref drain);
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AddResourceTotals(IReadOnlyList<SimPart> parts, int resourceId, ref double amount, ref double capacity,
            ref double drain)
        {
            for (int i = 0; i < parts.Count; i++)
                AddResourceTotals(parts[i], resourceId, ref amount, ref capacity, ref drain);
        }

        // a free resource (massless, or air from an intake) is never drained, so it has no fill to read
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AddResourceTotals(SimPart part, int resourceId, ref double amount, ref double capacity, ref double drain)
        {
            if (!part.TryGetResource(resourceId, out SimResource resource) || resource.Free)
                return;

            amount   += resource.Amount;
            capacity += resource.MaxAmount;
            drain    += part.ResourceDrain(resourceId);
        }

        // for a single EngineModule, evaluate its ISP, subject to all the different possible curves
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private double ISPAtConditions(double flowFraction)
        {
            double isp = AtmosphereCurve.Evaluate(_atmPressure);
            if (UseThrottleIspCurve)
                isp *= Lerp(1f, ThrottleIspCurve.Evaluate(flowFraction), ThrottleIspCurveAtmStrength.Evaluate(_atmPressure));
            if (UseAtmCurveIsp)
                isp *= ATMCurveIsp.Evaluate(_atmDensity * 40 / 49);
            if (UseVelCurveIsp)
                isp *= VelCurveIsp.Evaluate(_machNumber);
            return isp;
        }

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

                // skip zero density (eC, air intakes, etc.) assuming those are available and infinite
                if (density <= 0)
                    continue;

                if (!PropellantFlowModes.ContainsKey(p.id))
                    PropellantFlowModes.Add(p.id, p.FlowMode);

                // ignoreForIsp fuels are not part of the total density
                if (p.ignoreForIsp)
                    continue;

                totalDensity += p.ratio * density;
            }

            // this is also the volume flow rate of the non-ignoreForIsp fuels.  although this is a bit janky since the p.ratios in most
            // stock engines sum up to 2, not 1 (1.1 + 0.9), so this is not per-liter but per-summed-ratios (the massflowrate you get out
            // of the atmosphere curves (above) are also similarly adjusted by these ratios -- it is a bit of a horror show).
            // when no propellant counts for the density (an ElectricCharge-only engine, or one whose only propellants with mass are
            // ignoreForIsp) KSP's ModuleEngines divides by 1 instead (its mixtureDensityRecip), and so does this: dividing by 0 made
            // the flow infinite.
            double volumeFlowRate = totalDensity > 0 ? MassFlowRate / totalDensity : MassFlowRate;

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


        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public EngineSignature Signature() => new EngineSignature(Part.PersistentId, Index);

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine(ModuleLine("SimModuleEngines", CommonFieldList()));
            sb.AppendLine(Invariant(
                $"  IsOperational={IsOperational} IsEnabled={IsEnabled} IsUnrestartableDeadEngine={IsUnrestartableDeadEngine} NoPropellants={NoPropellants}"));
            // the floats are G9 and the doubles G17 so the values round-trip into test fixtures
            sb.AppendLine(Invariant($"  MaxFuelFlow={MaxFuelFlow:G9} MinFuelFlow={MinFuelFlow:G9} MaxThrust={MaxThrust:G9} MinThrust={MinThrust:G9} G={G:G9}"));
            sb.AppendLine(Invariant(
                $"  ThrottleLocked={ThrottleLocked} ThrottleLimiter={ThrottleLimiter:G9} MultIsp={MultIsp:G9} MultFlow={MultFlow:G17} FlowMultiplier={FlowMultiplier:G17}"));
            sb.AppendLine(Invariant($"  Clamp={Clamp:G9} FlowMultCap={FlowMultCap:G9} FlowMultCapSharpness={FlowMultCapSharpness:G9}"));
            sb.AppendLine(Invariant(
                $"  AtmChangeFlow={AtmChangeFlow} UseAtmCurve={UseAtmCurve} UseAtmCurveIsp={UseAtmCurveIsp} UseThrottleIspCurve={UseThrottleIspCurve} UseThrustCurve={UseThrustCurve} UseVelCurve={UseVelCurve} UseVelCurveIsp={UseVelCurveIsp}"));
            sb.AppendLine(Invariant(
                $"  ModuleResiduals={ModuleResiduals:G17} ModuleSpoolupTime={ModuleSpoolupTime:G17} AutoCutoff={AutoCutoff} IsModuleEnginesRf={IsModuleEnginesRf} Ullage={Ullage}"));

            // the throttle response fields, only where they differ from the KSP and RealFuels declared defaults
            var throttleFields = new List<string>();
            AddField(throttleFields, "ThrottleResponseRate", ThrottleResponseRate, -1f);
            AddField(throttleFields, "ThrottleIgniteLevelMult", ThrottleIgniteLevelMult, 1f);
            AddField(throttleFields, "ThrottleStartupMult", ThrottleStartupMult, 1f);
            AddField(throttleFields, "ThrottleStartedMult", ThrottleStartedMult, 1f);
            AddField(throttleFields, "ThrottleShutdownMult", ThrottleShutdownMult, 100f);
            AddField(throttleFields, "ThrottleInstant", ThrottleInstant, false);
            AddField(throttleFields, "ThrottleUseAlternate", ThrottleUseAlternate, false);
            AddField(throttleFields, "IndependentThrottle", IndependentThrottle, false);
            AddField(throttleFields, "IndependentThrottlePercentage", IndependentThrottlePercentage, 0f);
            AddField(throttleFields, "CurrentThrottle", CurrentThrottle, 0f);
            AddField(throttleFields, "EngineIgnited", EngineIgnited, false);
            AddField(throttleFields, "Flameout", Flameout, false);
            AddField(throttleFields, "PressureFed", PressureFed, false);
            AddField(throttleFields, "ThrottlePressureFedStartupMult", ThrottlePressureFedStartupMult, 5f);
            AddField(throttleFields, "ThrottleDownMult", ThrottleDownMult, 100f);
            AddField(throttleFields, "ThrottleClamp", ThrottleClamp, 0.005f);
            AddField(throttleFields, "UseThrottleCurve", UseThrottleCurve, false);
            AddField(throttleFields, "Ignited", Ignited, false);
            if (throttleFields.Count > 0)
                sb.AppendLine("  " + string.Join(" ", throttleFields));

            void AppendCurve(string name, DoubleInterpolant curve)
            {
                // empty curves are the default and very common, so omit them to keep the dump readable
                if (!curve.IsEmpty)
                    sb.AppendLine(Invariant($"  {name}: {curve}"));
            }

            AppendCurve("AtmosphereCurve", AtmosphereCurve);
            AppendCurve("ThrustCurve", ThrustCurve);
            AppendCurve("ThrottleIspCurve", ThrottleIspCurve);
            AppendCurve("ThrottleIspCurveAtmStrength", ThrottleIspCurveAtmStrength);
            AppendCurve("VelCurve", VelCurve);
            AppendCurve("VelCurveIsp", VelCurveIsp);
            AppendCurve("ATMCurve", ATMCurve);
            AppendCurve("ATMCurveIsp", ATMCurveIsp);
            // engines without a throttleCurve hold a placeholder, so only dump the ones that use it
            if (UseThrottleCurve)
                AppendCurve("ThrottleCurve", ThrottleCurve);

            sb.Append("  ThrustTransformMultipliers:");
            foreach (double m in ThrustTransformMultipliers)
                sb.Append(Invariant($" {m:G17}"));
            sb.AppendLine();

            sb.Append("  ThrustDirectionVectors:");
            foreach (V3 v in ThrustDirectionVectors)
                sb.Append(Invariant($" {v}"));
            sb.AppendLine();

            sb.Append("  Propellants:");
            foreach (SimPropellant p in Propellants)
                sb.Append(Invariant(
                    $" [id={p.id} ignoreForIsp={p.ignoreForIsp} ratio={p.ratio:G17} flowMode={p.FlowMode} density={p.density:G17}{(p.ignoreForThrustCurve ? " ignoreForThrustCurve=True" : "")}]"));
            return sb.ToString();
        }
    }
}
