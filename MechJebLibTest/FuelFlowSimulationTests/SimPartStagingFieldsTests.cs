/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.FuelFlowSimulation.PartModules;
using Xunit;
using static MechJebLibTest.AssertionExtensions;

namespace MechJebLibTest.FuelFlowSimulationTests
{
    /// <summary>
    ///     The fields the staging rules read on a SimPart and its modules go back to their defaults when the pools take them
    ///     back, and borrowing them again allocates nothing. Their KSP values are checked in game (Spike 238's fields mode).
    /// </summary>
    public class SimPartStagingFieldsTests
    {
        private const int COUNT = 100;

        [Fact]
        public void Fields_ClearedOnBorrow()
        {
            SimVessel v = SimVessel.Borrow();
            SimPart other = SimPart.Borrow(v, "other");
            var parts = new List<SimPart>();

            for (int i = 0; i < COUNT; i++)
            {
                SimPart p = SimPart.Borrow(v, "dirty");
                p.State = SimPartState.ACTIVE;
                p.IsParachute = true;
                p.IsSepratronKsp = true;
                p.UnstableUllageFact = true;
                p.UnstableUllageGeneration = 7;
                p.EngineHasFuel = true;
                p.IsThrottleLockedEngine = true;
                p.Parent = other;
                p.Children.Add(other);
                p.HasStagingIcon = true;
                p.CrossFeedPartLookup.Add(other);
                p.KspMass = 1;
                p.KspResourceMass = 1;
                p.DisabledResources[1] = new SimResource { Id = 1, Amount = 1 };

                var engine = SimModuleEngines.Borrow(p);
                engine.FinalThrust = 1;
                engine.EngineShutdown = true;
                engine.AllowShutdown = false;
                engine.IsUnrestartableDeadEngineKspFact = true;
                engine.DeadEngineGeneration = 7;
                p.Modules.Add(engine);

                var decoupler = SimModuleDecouple.Borrow(p);
                decoupler.IsUnfired = true;
                decoupler.DecoupledPart = other;
                p.Modules.Add(decoupler);

                var dockingNode = SimModuleDockingNode.Borrow(p);
                dockingNode.IsUnfired = true;
                dockingNode.DecoupledPart = other;
                p.Modules.Add(dockingNode);

                var fairing = SimProceduralFairingDecoupler.Borrow(p);
                fairing.IsUnfiredFact = true;
                fairing.DecoupledPartFact = other;
                fairing.UnfiredGeneration = 7;
                p.Modules.Add(fairing);

                var rcs = SimModuleRCS.Borrow(p);
                rcs.IsJustForShow = true;
                p.Modules.Add(rcs);

                parts.Add(p);
            }

            foreach (SimPart p in parts)
                p.Dispose();

            for (int i = 0; i < COUNT; i++)
            {
                SimPart p = SimPart.Borrow(v, "clean");
                Assert.Equal(SimPartState.IDLE, p.State);
                Assert.False(p.IsParachute);
                Assert.False(p.IsSepratronKsp);
                Assert.False(p.UnstableUllageFact);
                Assert.Equal(-1, p.UnstableUllageGeneration);
                Assert.False(p.EngineHasFuel);
                Assert.False(p.IsThrottleLockedEngine);
                Assert.Null(p.Parent);
                Assert.Empty(p.Children);
                Assert.False(p.HasStagingIcon);
                Assert.Empty(p.CrossFeedPartLookup);
                Assert.Equal(0.0, p.KspMass);
                Assert.Equal(0.0, p.KspResourceMass);
                Assert.Empty(p.DisabledResources);

                var engine = SimModuleEngines.Borrow(p);
                Assert.Equal(0.0, engine.FinalThrust);
                Assert.False(engine.EngineShutdown);
                Assert.True(engine.AllowShutdown);
                Assert.False(engine.IsUnrestartableDeadEngineKspFact);
                Assert.Equal(-1, engine.DeadEngineGeneration);
                p.Modules.Add(engine);

                var decoupler = SimModuleDecouple.Borrow(p);
                Assert.False(decoupler.IsUnfired);
                Assert.Null(decoupler.DecoupledPart);
                p.Modules.Add(decoupler);

                var dockingNode = SimModuleDockingNode.Borrow(p);
                Assert.False(dockingNode.IsUnfired);
                Assert.Null(dockingNode.DecoupledPart);
                p.Modules.Add(dockingNode);

                var fairing = SimProceduralFairingDecoupler.Borrow(p);
                Assert.False(fairing.IsUnfiredFact);
                Assert.Null(fairing.DecoupledPartFact);
                Assert.Equal(-1, fairing.UnfiredGeneration);
                p.Modules.Add(fairing);

                var rcs = SimModuleRCS.Borrow(p);
                Assert.False(rcs.IsJustForShow);
                p.Modules.Add(rcs);

                p.Dispose();
            }

            other.Dispose();
            v.Dispose();
        }

        [Fact]
        public void Fields_PoolNoAllocation()
        {
            SimVessel v = SimVessel.Borrow();
            SimPart other = SimPart.Borrow(v, "other");
            var parts = new List<SimPart>(COUNT);

            // the first round fills the pools and grows the parts' lists; the next ones reuse them
            BorrowAndRelease(v, other, parts);
            ShouldNotAllocate(() => BorrowAndRelease(v, other, parts));

            other.Dispose();
            v.Dispose();
        }

        private static void BorrowAndRelease(SimVessel v, SimPart other, List<SimPart> parts)
        {
            for (int i = 0; i < COUNT; i++)
            {
                SimPart p = SimPart.Borrow(v, "part");
                p.State = SimPartState.DEACTIVATED;
                p.Parent = other;
                p.Children.Add(other);
                p.CrossFeedPartLookup.Add(other);
                p.DisabledResources[1] = new SimResource { Id = 1, Amount = 1 };

                var engine = SimModuleEngines.Borrow(p);
                engine.FinalThrust = 1;
                p.Modules.Add(engine);

                var decoupler = SimModuleDecouple.Borrow(p);
                decoupler.IsUnfired = true;
                decoupler.DecoupledPart = other;
                p.Modules.Add(decoupler);

                parts.Add(p);
            }

            foreach (SimPart p in parts)
                p.Dispose();
            parts.Clear();
        }
    }
}
