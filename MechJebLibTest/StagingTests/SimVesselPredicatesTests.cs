/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;
using MechJebLib.Primitives;
using MechJebLib.Staging;
using MechJebLibTest.FuelFlowSimulationTests;
using Xunit;
using Xunit.Abstractions;
using static MechJebLibTest.StagingTests.StagingTrees;

namespace MechJebLibTest.StagingTests
{
    public class SimVesselPredicatesTests
    {
        private readonly ITestOutputHelper _out;

        public SimVesselPredicatesTests(ITestOutputHelper output) => _out = output;

        public static IEnumerable<object[]> Fixtures()
        {
            yield return new object[] { "MainsailTinCan", (Func<SimVessel>)(() => SimVesselFixtures.MainsailTinCan()) };
            yield return new object[] { "JetTinCan", (Func<SimVessel>)(() => SimVesselFixtures.JetTinCan(true)) };
            yield return new object[] { "RapierTinCan", (Func<SimVessel>)SimVesselFixtures.RapierTinCan };
            yield return new object[] { "CantedMainsailPair", (Func<SimVessel>)(() => SimVesselFixtures.CantedMainsailPair(10)) };
            yield return new object[] { "FairingTinCan", (Func<SimVessel>)(() => SimVesselFixtures.FairingTinCan(1)) };
            yield return new object[] { "RD108TinCan", (Func<SimVessel>)(() => SimVesselFixtures.RD108TinCan()) };
            yield return new object[] { "RS68TinCanAsparagus", (Func<SimVessel>)SimVesselFixtures.RS68TinCanAsparagus };
            yield return new object[] { "IonTinCan", (Func<SimVessel>)(() => SimVesselFixtures.IonTinCan(withMainsail: true)) };
            yield return new object[] { "IonProbeWithBrakingSepratrons", (Func<SimVessel>)SimVesselFixtures.IonProbeWithBrakingSepratrons };
            yield return new object[] { "PuffTinCan", (Func<SimVessel>)(() => SimVesselFixtures.PuffTinCan()) };
            yield return new object[] { "PuffTinCanDropTank", (Func<SimVessel>)(() => SimVesselFixtures.PuffTinCanDropTank(0)) };
            yield return new object[] { "RcsOverDecoupledTank", (Func<SimVessel>)SimVesselFixtures.RcsOverDecoupledTank };
            yield return new object[] { "SepratronTinCan", (Func<SimVessel>)(() => SimVesselFixtures.SepratronTinCan(100)) };
            yield return new object[] { "MerlinPair", (Func<SimVessel>)(() => SimVesselFixtures.MerlinPair(false, 0)) };
            yield return new object[] { "MainsailTinCanDropTank", (Func<SimVessel>)(() => SimVesselFixtures.MainsailTinCanDropTank()) };
            yield return new object[] { "MainsailTinCan2Stage", (Func<SimVessel>)(() => SimVesselFixtures.MainsailTinCan2Stage()) };
            yield return new object[] { "MainsailTinCanAsparagus", (Func<SimVessel>)(() => SimVesselFixtures.MainsailTinCanAsparagus()) };
            yield return new object[] { "MainsailTinCanCrossfeedAsparagus", (Func<SimVessel>)SimVesselFixtures.MainsailTinCanCrossfeedAsparagus };
            yield return new object[] { "MainsailTinCanEnginePods", (Func<SimVessel>)SimVesselFixtures.MainsailTinCanEnginePods };
            yield return new object[] { "MyFalcon9Block5", (Func<SimVessel>)(() => SimVesselFixtures.MyFalcon9Block5()) };
            yield return new object[] { "MyTitanII", (Func<SimVessel>)(() => SimVesselFixtures.MyTitanII()) };
        }

        // the vessels where a stage's walk down Children reaches parts that DecoupledInStage gives to another stage: launch
        // clamps under a decoupler (released in their own, earlier stage), and on the RP-1 rockets the stage 0 decoupler that
        // releases the root's side, whose walk covers the stages below it
        private static readonly HashSet<string> _treeWalkDiffers = new HashSet<string>
        {
            "MainsailTinCan2Stage", "MainsailTinCanAsparagus", "MainsailTinCanCrossfeedAsparagus", "MyFalcon9Block5", "MyTitanII"
        };

        // is the set of parts a stage drops, as the predicates walk it (down Children from each part an unfired decoupler of the
        // stage releases), the set the DecouplingAnalyzer gives that stage (DecoupledInStage)? Not on every vessel, so the
        // predicates walk Children, as KSP's checks do
        [Theory]
        [MemberData(nameof(Fixtures))]
        public void DroppedSet_PredicatesWalkEqualsDecoupledInStage(string name, Func<SimVessel> make)
        {
            SimVessel v = FillStagingTree(make());
            StagingPredicateCache cache = NewCache();
            var failures = new List<string>();

            foreach (int stage in new SortedSet<int>(v.Parts.Select(p => p.InverseStage)))
            {
                // the stage is the next one of predicates made one stage above it
                var predicates = new SimVesselPredicates(v, cache, stage + 1, Rules(), 0, _burnTime);
                if (!predicates.FiresDecoupler(stage))
                    continue;
                predicates.BeginTick();

                var walked = new HashSet<SimPart>(predicates.PartsDroppedInNextStage());
                var analyzed = new HashSet<SimPart>(v.Parts.Where(p => p.DecoupledInStage == stage));

                string onlyWalked = string.Join(", ", walked.Except(analyzed).Select(p => $"{p.Name} (DecoupledInStage {p.DecoupledInStage})"));
                string onlyAnalyzed = string.Join(", ", analyzed.Except(walked).Select(p => p.Name));
                if (onlyWalked.Length > 0 || onlyAnalyzed.Length > 0)
                    failures.Add($"{name} stage {stage}: walked only [{onlyWalked}]; DecoupledInStage only [{onlyAnalyzed}]");
            }

            foreach (string f in failures)
                _out.WriteLine(f);
            Assert.Equal(_treeWalkDiffers.Contains(name), failures.Count > 0);
        }

        // ---- a core with a booster on a radial decoupler, set as the SimVesselManager would fill it ----

        private const int CURRENT = 3;
        private const int NEXT    = CURRENT - 1;

        private static readonly V3 _up = new V3(0, 0, 1);

        private sealed class Rocket
        {
            public SimVessel V = null!;
            public SimPart   Probe = null!, CoreTank = null!, CoreEngine = null!, Decoupler = null!, BoosterTank = null!;
            public SimPart?  BoosterEngine;
        }

        // the probe (root) on the core tank and its engine, lit in stage 3; a radial decoupler in stage 2 on the core tank, with
        // the booster's tank under it, and with boosterEngine an engine under that tank, lit in stage 3 too. crossFeed puts
        // the booster in the core's crossfeed set (a fuel line from the booster to the core)
        private static Rocket CoreWithBooster(bool boosterEngine = false, bool crossFeed = false, double boosterFuel = 2880,
            double boosterOxidizer = 3520)
        {
            var r = new Rocket { V = SimVesselFixtures.NewVessel(CURRENT) };
            SimVessel v = r.V;
            r.Probe       = PartFixtures.ProbeStackLarge(v, 1);
            r.CoreTank    = PartFixtures.Rockomax64BW(v, 2);
            r.CoreEngine  = PartFixtures.LiquidEngineMainsailV2(v, 3, CURRENT, _up);
            r.Decoupler   = PartFixtures.RadialDecoupler2(v, 4, NEXT, r.CoreTank);
            r.BoosterTank = PartFixtures.Rockomax64BW(v, 5, NEXT, boosterFuel, boosterOxidizer);
            if (boosterEngine)
                r.BoosterEngine = PartFixtures.LiquidEngineMainsailV2(v, 6, CURRENT, _up);

            SimVesselFixtures.MakeRoot(r.Probe);
            SimVesselFixtures.Link(r.Probe, r.CoreTank);
            SimVesselFixtures.Link(r.CoreTank, r.CoreEngine);
            SimVesselFixtures.Link(r.CoreTank, r.Decoupler);
            SimVesselFixtures.Link(r.Decoupler, r.BoosterTank);
            if (r.BoosterEngine != null)
                SimVesselFixtures.Link(r.BoosterTank, r.BoosterEngine);

            var booster = new List<SimPart> { r.BoosterTank };
            if (r.BoosterEngine != null)
                booster.Add(r.BoosterEngine);
            // a fuel line from the booster to the core puts the booster in the core's set; the booster's holds only the booster
            var core = new[] { r.Probe, r.CoreTank, r.CoreEngine };
            SimVesselFixtures.CrossFeedSet(crossFeed ? core.Concat(booster).ToArray() : core, core);
            SimVesselFixtures.CrossFeed(booster.ToArray());

            SimVesselFixtures.CrossFeed(r.Decoupler);

            SimVesselFixtures.Finish(v);
            FillStagingTree(v);

            Light(r.CoreEngine);
            if (r.BoosterEngine != null)
                Light(r.BoosterEngine);
            return r;
        }

        // an engine of the current stage, running: what the updater reads from KSP
        private static void Light(SimPart p)
        {
            p.State         = SimPartState.ACTIVE;
            p.EngineHasFuel = true;
            foreach (SimPartModule m in p.Modules)
                if (m is SimModuleEngines e)
                {
                    e.IsEnabled     = true;
                    e.EngineIgnited = true;
                    e.Flameout      = false;
                    e.FinalThrust   = e.MaxThrust;
                }
        }

        private static SimModuleEngines Engine(SimPart p) => p.Modules.OfType<SimModuleEngines>().First();

        private static StagingRuleSettings Rules(bool dropSolids = false) =>
            new StagingRuleSettings { ClampAutoStageThrustPct = 0.99, DropSolids = dropSolids, DropSolidsTwrPct = 0.5, HotStagingLeadTime = 2 };

        private static readonly Func<double> _burnTime = () => 100;

        private static SimVesselPredicates Predicates(SimVessel v, StagingPredicateCache cache, bool dropSolids = false,
            double thrustAcceleration = 10)
        {
            var p = new SimVesselPredicates(v, cache, CURRENT, Rules(dropSolids), thrustAcceleration, _burnTime);
            p.BeginTick();
            return p;
        }

        private static StagingPredicateCache NewCache() => new StagingPredicateCache(ResourceFixtures.ELECTRIC_CHARGE);

        [Fact]
        public void LiveTankBelowDecoupler_Holds()
        {
            Rocket r = CoreWithBooster(crossFeed: true);

            Assert.True(Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        [Fact]
        public void LiveTankBelowDecoupler_NotFeedingAnEngine_DoesNotHold()
        {
            // the core can't draw on the booster's tank: nothing burns it
            Rocket r = CoreWithBooster();

            Assert.False(Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        [Theory]
        [InlineData(0, 0, false)]
        [InlineData(10, 10, true)]
        public void DropTank_EmptyRelease(double fuel, double oxidizer, bool holds)
        {
            // the booster's engine runs on its drop tank, which feeds the core too: the engine doesn't hold the stage
            // itself, its tank does, until it is empty
            Rocket r = CoreWithBooster(true, true, fuel, oxidizer);

            Assert.Equal(holds, Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        [Fact]
        public void DropTank_EngineWithoutDropTank_HoldsWhileRunning()
        {
            // an engine with no tank of its own under the decoupler (the Atlas booster engines) is held until it burns out
            Rocket r = CoreWithBooster(true, true, 0, 0);
            r.BoosterTank.Resources.Clear();

            Assert.True(Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));

            Engine(r.BoosterEngine!).Flameout = true;
            r.BoosterEngine!.EngineHasFuel     = false;
            Assert.False(Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        [Theory]
        [InlineData(100, true)]
        [InlineData(0, false)]
        public void R7Booster_SepratronTankFeedsEngine(double fuel, bool holds)
        {
            // the booster block is a tank with a built-in separation motor, which is a sepratron: its tanks still feed the core
            Rocket r = CoreWithBooster(crossFeed: true, boosterFuel: fuel, boosterOxidizer: fuel);
            SimPart block = r.BoosterTank;
            block.IsEngine       = true;
            block.IsSepratronKsp = true;
            SimModuleEngines motor = PartFixtures.NewModuleEngines(block);
            motor.IsEnabled = true;
            block.State         = SimPartState.IDLE;
            block.EngineHasFuel = true;

            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.Equal(holds, p.DecouplesActiveOrIdleEngineOrTank(NEXT));
            Assert.False(p.HasEngines(NEXT)); // the sepratron's motor is no engine of the stage
        }

        // an SRB on the radial decoupler, lit with the core
        private static Rocket CoreWithSrb(double srbThrust)
        {
            Rocket r = CoreWithBooster(boosterFuel: 0, boosterOxidizer: 0);
            SimPart srb = r.BoosterTank;
            srb.Resources.Clear();
            ResourceFixtures.AddSolidFuel(srb, 100, 400);
            srb.InverseStage           = CURRENT;
            srb.IsEngine               = true;
            srb.IsThrottleLocked       = true;
            srb.IsThrottleLockedEngine = true;
            SimModuleEngines e = PartFixtures.NewModuleEngines(srb);
            e.ThrottleLocked = true;
            e.Propellants.Add(new SimPropellant(ResourceFixtures.SOLID_FUEL, false, 1, SimFlowMode.NO_FLOW, ResourceFixtures.SOLID_FUEL_DENSITY));
            Light(srb);
            e.FinalThrust       = srbThrust;
            srb.KspMass         = 1;
            srb.KspResourceMass = 1;
            r.Decoupler.KspMass = 0.05;
            return r;
        }

        [Theory]
        [InlineData(10.05, false)] // 10.05 / 2.05 = 4.9 ≤ 0.5 × 10
        [InlineData(10.5, true)]   // 10.5 / 2.05 = 5.1 > 0.5 × 10
        public void BurnedOutSrb_DropSolids(double srbThrust, bool holds)
        {
            Rocket r = CoreWithSrb(srbThrust);

            Assert.Equal(holds, Predicates(r.V, NewCache(), true, 10).DecouplesActiveOrIdleEngineOrTank(NEXT));
            // without the rule the lit SRB holds its stage
            Assert.True(Predicates(r.V, NewCache(), false, 10).DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        [Fact]
        public void DeadEngine_Detected()
        {
            Rocket r = CoreWithBooster(true, boosterFuel: 0, boosterOxidizer: 0);
            r.BoosterTank.Resources.Clear();
            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.False(p.DecouplesDeactivatedEngineOrTank(NEXT));

            r.BoosterEngine!.State = SimPartState.DEACTIVATED;
            Assert.True(Predicates(r.V, NewCache()).DecouplesDeactivatedEngineOrTank(NEXT));
        }

        [Fact]
        public void DeadEngine_OutOfFuel_Detected()
        {
            Rocket r = CoreWithBooster(true);
            r.BoosterEngine!.EngineHasFuel = false;

            Assert.True(Predicates(r.V, NewCache()).DecouplesDeactivatedEngineOrTank(NEXT));
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(10, false)]
        public void EmptyTank_Detected(double fuel, bool empty)
        {
            Rocket r = CoreWithBooster(boosterFuel: fuel, boosterOxidizer: fuel);

            Assert.Equal(empty, Predicates(r.V, NewCache()).DecouplesDeactivatedEngineOrTank(NEXT));
        }

        [Fact]
        public void EmptyTank_DisabledResourceCounts()
        {
            // KSP's part resources include those whose flow is off: a tank with fuel locked is not empty
            Rocket r = CoreWithBooster(boosterFuel: 0, boosterOxidizer: 0);
            r.BoosterTank.Resources.Remove(ResourceFixtures.OXIDIZER);
            r.BoosterTank.DisabledResources[ResourceFixtures.OXIDIZER] =
                new SimResource { Id = ResourceFixtures.OXIDIZER, Amount = 100, MaxAmount = 3520 };

            Assert.False(Predicates(r.V, NewCache()).DecouplesDeactivatedEngineOrTank(NEXT));
        }

        [Fact]
        public void EmptyTank_ElectricChargeIgnored()
        {
            // a battery is no tank, empty or not
            Rocket r = CoreWithBooster(boosterFuel: 0, boosterOxidizer: 0);
            r.BoosterTank.Resources.Clear();
            ResourceFixtures.AddElectricCharge(r.BoosterTank, 0, 100);

            Assert.False(Predicates(r.V, NewCache()).DecouplesDeactivatedEngineOrTank(NEXT));
        }

        [Fact]
        public void StayingChute_Detected()
        {
            Rocket r = CoreWithBooster();
            SimPart chute = PartFixtures.NewPart(r.V, "parachuteSingle", 7, NEXT, 0.1);
            chute.IsParachute = true;
            SimVesselFixtures.Link(r.Probe, chute);
            FillStagingTree(r.V);

            Assert.True(Predicates(r.V, NewCache()).HasStayingChutes(NEXT));
        }

        [Fact]
        public void StayingChute_DecoupledChuteIgnored()
        {
            // a chute on the booster goes with it
            Rocket r = CoreWithBooster();
            SimPart chute = PartFixtures.NewPart(r.V, "parachuteSingle", 7, NEXT, 0.1);
            chute.IsParachute = true;
            SimVesselFixtures.Link(r.BoosterTank, chute);
            FillStagingTree(r.V);

            Assert.False(Predicates(r.V, NewCache()).HasStayingChutes(NEXT));
        }

        [Fact]
        public void Clamp_Detected()
        {
            Rocket r = CoreWithBooster();
            SimPart clamp = PartFixtures.LaunchClamp1(r.V, 7, NEXT);
            SimVesselFixtures.Link(r.CoreTank, clamp);
            FillStagingTree(r.V);

            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.True(p.ReleasesClamps(NEXT));
            Assert.False(p.ReleasesClamps(NEXT - 1));
        }

        [Fact]
        public void FailedEngine_Detected()
        {
            Rocket r = CoreWithBooster();
            Assert.False(Predicates(r.V, NewCache()).AnyFailedEngines());

            // enabled, not ignited, allowShutdown, in the current stage
            Engine(r.CoreEngine).EngineIgnited = false;
            Assert.True(Predicates(r.V, NewCache()).AnyFailedEngines());

            // an engine that can't be shut down (an SRB) is no failed engine
            Engine(r.CoreEngine).AllowShutdown = false;
            Assert.False(Predicates(r.V, NewCache()).AnyFailedEngines());
        }

        [Fact]
        public void FailedEngine_DroppedNextStageIgnored()
        {
            // an engine the next stage drops is no failed engine
            Rocket r = CoreWithBooster(true);
            Engine(r.BoosterEngine!).EngineIgnited = false;

            Assert.False(Predicates(r.V, NewCache()).AnyFailedEngines());
        }

        [Fact]
        public void Engines_ActiveAndOfStage()
        {
            Rocket r = CoreWithBooster(true);
            r.BoosterEngine!.InverseStage = NEXT;
            Engine(r.BoosterEngine).EngineIgnited = false;
            SimVesselPredicates p = Predicates(r.V, NewCache());

            Assert.True(p.HasEngines(CURRENT));
            Assert.True(p.HasEngines(NEXT));
            Assert.False(p.HasEngines(NEXT - 1));
            Assert.True(p.HasActiveEngines(CURRENT));

            Engine(r.CoreEngine).Flameout = true;
            Engine(r.BoosterEngine).EngineShutdown = true;
            Assert.False(Predicates(r.V, NewCache()).HasActiveEngines(NEXT));
        }

        [Fact]
        public void UnstableEngines_Detected()
        {
            Rocket r = CoreWithBooster(true);
            r.BoosterEngine!.InverseStage = NEXT;
            Assert.False(Predicates(r.V, NewCache()).HasUnstableEngines(NEXT));

            r.BoosterEngine.UnstableUllageFact = true;
            Assert.True(Predicates(r.V, NewCache()).HasUnstableEngines(NEXT));
        }

        // the host's reflection reads: a fact is read only when a rule asks it, at most once per predicates
        private sealed class CountingReader : IStagingFactReader
        {
            public int  Ullage, Dead, Fairing;
            public bool UllageAnswer, DeadAnswer, FairingAnswer;

            public bool UnstableUllage(SimPart part)
            {
                Ullage++;
                return UllageAnswer;
            }

            public bool IsUnrestartableDeadEngine(SimModuleEngines engine)
            {
                Dead++;
                return DeadAnswer;
            }

            // an unfired Procedural Fairings decoupler releases its own part (KspPartFacts.IsUnfiredProceduralFairingDecoupler)
            public bool IsUnfiredProceduralFairing(SimProceduralFairingDecoupler decoupler, out SimPart? decoupledPart)
            {
                Fairing++;
                decoupledPart = FairingAnswer ? decoupler.Part : null;
                return FairingAnswer;
            }
        }

        // the radial decoupler under the booster made a docking node, staged and with its staging on, the booster's tank docked
        // on its reference node
        private static void MakeDockingNode(Rocket r)
        {
            SimPart d = r.Decoupler;
            foreach (SimPartModule m in d.Modules)
                m.Dispose();
            d.Modules.Clear();
            SimModuleDockingNode node = PartFixtures.AddModule(SimModuleDockingNode.Borrow(d));
            node.Staged       = true;
            node.AttachedPart = r.BoosterTank;
            FillStagingTree(r.V);
        }

        // the radial decoupler under the booster made a Procedural Fairings decoupler, which releases its own part with the
        // booster under it; unfired as FillStagingTree sets the facts (not decoupled, staging on)
        private static SimProceduralFairingDecoupler MakeProceduralFairingDecoupler(Rocket r)
        {
            SimPart d = r.Decoupler;
            foreach (SimPartModule m in d.Modules)
                m.Dispose();
            d.Modules.Clear();
            SimProceduralFairingDecoupler pf = PartFixtures.AddModule(SimProceduralFairingDecoupler.Borrow(d));
            FillStagingTree(r.V);
            return pf;
        }

        // KspPartFacts.IsUnfiredDecoupler(ModuleDockingNode): staged, staging enabled and on, it releases the part on its
        // reference node; the booster's tank, which feeds the core, holds the stage
        [Fact]
        public void DockingNode_IsADecoupler()
        {
            Rocket r = CoreWithBooster(crossFeed: true);
            MakeDockingNode(r);

            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.True(p.FiresDecoupler(NEXT));
            Assert.True(p.DecouplesActiveOrIdleEngineOrTank(NEXT));

            // its staging off in the node's config (the Clamp-O-Tron's default): no decoupler
            ((SimModuleDockingNode)r.Decoupler.Modules[0]).StagingEnabled = false;
            FillStagingTree(r.V);
            p = Predicates(r.V, NewCache());
            Assert.False(p.FiresDecoupler(NEXT));
            Assert.False(p.DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        // KspPartFacts.IsUnfiredProceduralFairingDecoupler: it releases its own part, and the booster's tank under it holds the stage
        [Fact]
        public void ProceduralFairingDecoupler_IsADecoupler()
        {
            Rocket r = CoreWithBooster(crossFeed: true);
            SimProceduralFairingDecoupler pf = MakeProceduralFairingDecoupler(r);

            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.True(p.FiresDecoupler(NEXT));
            Assert.True(p.DecouplesActiveOrIdleEngineOrTank(NEXT));

            // decoupled already: no decoupler
            pf.IsDecoupled = true;
            FillStagingTree(r.V);
            p = Predicates(r.V, NewCache());
            Assert.False(p.FiresDecoupler(NEXT));
            Assert.False(p.DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        [Fact]
        public void StagingFactReader_DeadEngineReadOncePerPredicates()
        {
            // the booster's engine is lit and dropped in the next stage, its drop tank empty: BeginTick asks whether it is dead
            // (the active engines), and the live-engine question asks it again of its part (the tank holds nothing)
            Rocket r = CoreWithBooster(true, true, 0, 0);
            var reader = new CountingReader();
            r.V.StagingFactReader = reader;

            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.Equal(1, reader.Dead);
            Assert.False(p.DecouplesActiveOrIdleEngineOrTank(NEXT));
            Assert.Equal(1, reader.Dead);

            // new predicates read again
            Assert.False(Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));
            Assert.Equal(2, reader.Dead);
        }

        [Fact]
        public void StagingFactReader_ProceduralFairingReadOncePerPredicates()
        {
            Rocket r = CoreWithBooster(crossFeed: true);
            MakeProceduralFairingDecoupler(r);
            var reader = new CountingReader { FairingAnswer = true };
            r.V.StagingFactReader = reader;

            // two questions that reach the same decoupler, the stage's decouplers and the parts they drop
            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.True(p.FiresDecoupler(NEXT));
            Assert.True(p.DecouplesActiveOrIdleEngineOrTank(NEXT));
            Assert.Equal(1, reader.Fairing);

            reader.FairingAnswer = false;
            p = Predicates(r.V, NewCache());
            Assert.False(p.FiresDecoupler(NEXT));
            Assert.False(p.DecouplesActiveOrIdleEngineOrTank(NEXT));
            Assert.Equal(2, reader.Fairing);
        }

        // MechJeb's IsUnrestartableDeadEngine (all the part's engine modules dead) on the booster's lit engine, its fuel still in
        // its own drop tank. Alive, the drop tank it burns holds the stage. Dead, neither holds it: the part is no running engine,
        // and the engine is no active engine that keeps the tank alive (the RealFuels engine out of ignitions)
        [Fact]
        public void DeadEngine_RealFuelsFact_ReleasesItsDropTank()
        {
            Rocket r = CoreWithBooster(true);

            Assert.True(Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));

            Engine(r.BoosterEngine!).IsUnrestartableDeadEngineKspFact = true;
            Assert.False(Predicates(r.V, NewCache()).DecouplesActiveOrIdleEngineOrTank(NEXT));
        }

        [Fact]
        public void StagingFacts_DeadEngine_StoredWithoutReaderElseReadOncePerGeneration()
        {
            Rocket r = CoreWithBooster(true);
            SimModuleEngines e = Engine(r.BoosterEngine!);

            // no reader: the fact as set
            Assert.False(StagingFacts.IsUnrestartableDeadEngineKsp(e));
            e.IsUnrestartableDeadEngineKspFact = true;
            Assert.True(StagingFacts.IsUnrestartableDeadEngineKsp(e));

            var reader = new CountingReader();
            r.V.StagingFactReader = reader;
            r.V.StagingFactGeneration++;
            Assert.False(StagingFacts.IsUnrestartableDeadEngineKsp(e));
            reader.DeadAnswer = true;
            Assert.False(StagingFacts.IsUnrestartableDeadEngineKsp(e)); // kept for this generation
            Assert.Equal(1, reader.Dead);

            r.V.StagingFactGeneration++;
            Assert.True(StagingFacts.IsUnrestartableDeadEngineKsp(e));
            Assert.Equal(2, reader.Dead);
        }

        [Fact]
        public void StagingFacts_ProceduralFairing_StoredWithoutReaderElseReadOncePerGeneration()
        {
            Rocket r = CoreWithBooster();
            SimProceduralFairingDecoupler pf = MakeProceduralFairingDecoupler(r);

            // no reader: the facts as set
            Assert.True(StagingFacts.IsUnfired(pf, out SimPart? released));
            Assert.Same(r.Decoupler, released);

            var reader = new CountingReader();
            r.V.StagingFactReader = reader;
            r.V.StagingFactGeneration++;
            Assert.False(StagingFacts.IsUnfired(pf, out released));
            Assert.Null(released);
            reader.FairingAnswer = true;
            Assert.False(StagingFacts.IsUnfired(pf, out released)); // kept for this generation
            Assert.Equal(1, reader.Fairing);

            r.V.StagingFactGeneration++;
            Assert.True(StagingFacts.IsUnfired(pf, out released));
            Assert.Same(r.Decoupler, released);
            Assert.Equal(2, reader.Fairing);
        }

        [Fact]
        public void StagingFacts_Ullage_StoredWithoutReaderElseReadOncePerGeneration()
        {
            Rocket r = CoreWithBooster(true);
            SimPart engine = r.BoosterEngine!;

            engine.UnstableUllageFact = true;
            Assert.True(StagingFacts.UnstableUllage(engine));

            var reader = new CountingReader();
            r.V.StagingFactReader = reader;
            r.V.StagingFactGeneration++;
            Assert.False(StagingFacts.UnstableUllage(engine));
            reader.UllageAnswer = true;
            Assert.False(StagingFacts.UnstableUllage(engine));
            Assert.Equal(1, reader.Ullage);

            r.V.StagingFactGeneration++;
            Assert.True(StagingFacts.UnstableUllage(engine));
            Assert.Equal(2, reader.Ullage);
        }

        [Fact]
        public void StagingFactReader_ReadsWhenAskedOncePerPredicates()
        {
            Rocket r = CoreWithBooster(true);
            r.BoosterEngine!.InverseStage = NEXT;
            r.BoosterEngine.UnstableUllageFact = true; // the stored fact, which the reader replaces
            var reader = new CountingReader();
            r.V.StagingFactReader = reader;

            SimVesselPredicates p = Predicates(r.V, NewCache());
            Assert.Equal(0, reader.Ullage);
            Assert.False(p.HasUnstableEngines(NEXT));
            Assert.False(p.HasUnstableEngines(NEXT));
            Assert.Equal(1, reader.Ullage);

            // new predicates (the next tick, or a call outside it) read again
            reader.UllageAnswer = true;
            Assert.True(Predicates(r.V, NewCache()).HasUnstableEngines(NEXT));
            Assert.Equal(2, reader.Ullage);
        }

        [Fact]
        public void EnabledRcs_Detected()
        {
            Rocket r = CoreWithBooster();
            Assert.False(Predicates(r.V, NewCache()).HasEnabledRcs());

            SimPart block = PartFixtures.RCSBlockV2(r.V, 7);
            SimVesselFixtures.Link(r.CoreTank, block);
            var rcs = (SimModuleRCS)block.Modules[0];
            Assert.True(Predicates(r.V, NewCache()).HasEnabledRcs());

            rcs.IsJustForShow = true;
            Assert.False(Predicates(r.V, NewCache()).HasEnabledRcs());

            rcs.IsJustForShow = false;
            rcs.RcsEnabled    = false;
            Assert.False(Predicates(r.V, NewCache()).HasEnabledRcs());

            rcs.RcsEnabled = true;
            rcs.IsEnabled  = false;
            Assert.False(Predicates(r.V, NewCache()).HasEnabledRcs());
        }

        [Fact]
        public void FiresDecoupler_OfStage()
        {
            Rocket r = CoreWithBooster();
            var p = new SimVesselPredicates(r.V, NewCache(), CURRENT, Rules(), 0, _burnTime);

            Assert.True(p.FiresDecoupler(NEXT));
            Assert.False(p.FiresDecoupler(NEXT - 1));
        }

        [Fact]
        public void FiresDecoupler_AfterRebuildWithoutUpdate()
        {
            // the staging controller's ImmediateStage asks it outside a tick, of a vessel built again and not updated since
            // (no BeginTick): the answer comes from the facts the build filled
            Rocket r = CoreWithBooster();
            StagingPredicateCache cache = NewCache();
            r.V.Dispose();
            r = CoreWithBooster();
            cache.Clear();
            var p = new SimVesselPredicates(r.V, cache, CURRENT, Rules(), 0, _burnTime);

            Assert.True(p.FiresDecoupler(NEXT));
        }

        [Fact]
        public void PayloadFairing_ByPersistentId()
        {
            Rocket r = CoreWithBooster();
            SimPart fairing = PartFixtures.NewDecoupler(r.V, "fairingPanel", 7, 1, 0.1, r.Probe);
            SimVesselFixtures.Link(r.Probe, fairing);
            // a docked copy's fairing: the same craftID, another persistentId, in the next stage
            SimPart copy = PartFixtures.NewDecoupler(r.V, "fairingPanel", 9, NEXT, 0.1, r.Probe);
            SimVesselFixtures.Link(r.Probe, copy);
            FillStagingTree(r.V);
            fairing.PersistentId   = 70;
            copy.PersistentId      = 71;
            copy.HasStagingIcon    = true;
            fairing.HasStagingIcon = true;
            StagingPredicateCache cache = NewCache();

            Assert.False(Predicates(r.V, cache).HasPayloadFairing(1));

            // the choice is applied as the staging controller does: cleared, then each chosen part added
            cache.ClearPayloadFairings();
            cache.AddPayloadFairing(70, false);
            SimVesselPredicates p = Predicates(r.V, cache);
            Assert.True(p.HasPayloadFairing(1));
            Assert.False(p.HasPayloadFairing(NEXT));
            Assert.True(p.IsPayloadFairingOnlyStage(1));

            // a chosen fairing that drops other parts makes no fairing-only stage
            cache.ClearPayloadFairings();
            cache.AddPayloadFairing(70, true);
            Assert.False(Predicates(r.V, cache).IsPayloadFairingOnlyStage(1));

            // nor does another part with a staging icon in the stage
            cache.ClearPayloadFairings();
            cache.AddPayloadFairing(70, false);
            SimPart other = PartFixtures.NewDecoupler(r.V, "decoupler", 8, 1, 0.1, r.Probe);
            other.HasStagingIcon = true;
            Assert.False(Predicates(r.V, cache).IsPayloadFairingOnlyStage(1));
        }

        [Fact]
        public void LastBurnTime_FromTheDelegate()
        {
            Rocket r = CoreWithBooster();

            Assert.Equal(100, Predicates(r.V, NewCache()).LastNonZeroDVStageBurnTime());
        }

        private static StagingInputs Inputs() =>
            new StagingInputs { CurrentStage = CURRENT, ThrustLastFrame = 100, ThrustMaxThrottle = 100, HasAtmosphere = true, LastThrottle = 1 };

        private static StagingAction Decide(SimVessel v, StagingPredicateCache cache)
        {
            StagingRuleSettings rules = Rules(true);
            var p = new SimVesselPredicates(v, cache, CURRENT, rules, 10, _burnTime);
            return StagingDecision.Decide(ref p, Inputs(), rules);
        }

        [Fact]
        public void Repeated_NoAllocation()
        {
            // the booster's tank is empty and its engine burned out: Decide walks every rule down to the drop of the dead stage
            Rocket r = CoreWithBooster(true, true, 0, 0);
            Engine(r.BoosterEngine!).Flameout = true;
            r.BoosterEngine!.EngineHasFuel    = false;
            StagingPredicateCache cache = NewCache();
            Assert.Equal(StagingAction.STAGE, Decide(r.V, cache));

            AssertionExtensions.ShouldNotAllocate(() => Decide(r.V, cache));
        }

        // the answers per stage follow KSP's stage numbers, which a rebuild can move (the player moved a part in the staging
        // list): the staging controller clears the cache on each build of its vessel, and the cleared cache answers for the
        // new numbering
        [Fact]
        public void Rebuild_StageMoved_ClearedCacheAnswersTheNewStages()
        {
            StagingPredicateCache cache = NewCache();
            Rocket r = CoreWithBooster();
            SimPart chute = PartFixtures.NewPart(r.V, "parachuteSingle", 7, NEXT, 0.1);
            chute.IsParachute = true;
            SimVesselFixtures.Link(r.Probe, chute);
            FillStagingTree(r.V);

            var p = new SimVesselPredicates(r.V, cache, CURRENT, Rules(), 0, _burnTime);
            Assert.True(p.FiresDecoupler(NEXT));
            Assert.False(p.FiresDecoupler(NEXT - 1));
            Assert.True(p.HasStayingChutes(NEXT));
            Assert.False(p.HasStayingChutes(NEXT - 1));

            // built again with the decoupler and the chute a stage later
            r.V.Dispose();
            r = CoreWithBooster();
            chute = PartFixtures.NewPart(r.V, "parachuteSingle", 7, NEXT - 1, 0.1);
            chute.IsParachute = true;
            SimVesselFixtures.Link(r.Probe, chute);
            r.Decoupler.InverseStage = NEXT - 1;
            FillStagingTree(r.V);
            cache.Clear();

            p = new SimVesselPredicates(r.V, cache, CURRENT, Rules(), 0, _burnTime);
            Assert.False(p.FiresDecoupler(NEXT));
            Assert.True(p.FiresDecoupler(NEXT - 1));
            Assert.False(p.HasStayingChutes(NEXT));
            Assert.True(p.HasStayingChutes(NEXT - 1));
        }
    }
}
