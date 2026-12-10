/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.Staging;
using Xunit;

namespace MechJebLibTest.StagingTests
{
    public class StagingBurnTimeTests
    {
        private static FuelStats Row(int kspStage, double deltaTime) => new FuelStats { KSPStage = kspStage, DeltaTime = deltaTime };

        [Fact]
        public void Empty_IsUnknown()
        {
            Assert.Equal(double.PositiveInfinity, StagingBurnTime.LastNonZeroDV(new List<FuelStats>()));
        }

        [Fact]
        public void ZeroBurnTimeLastRow_Skipped()
        {
            // top-down: KSP stage 0, 1, 2; the current stage (2) is burned out
            var stats = new List<FuelStats> { Row(0, 30), Row(1, 40), Row(2, 0) };

            Assert.Equal(40, StagingBurnTime.LastNonZeroDV(stats));
        }

        [Fact]
        public void RowsOfOneKspStage_Summed()
        {
            // two MechJeb stages in KSP stage 1 (a drop of tanks inside it), under KSP stage 0
            var stats = new List<FuelStats> { Row(0, 30), Row(1, 15), Row(1, 25) };

            Assert.Equal(40, StagingBurnTime.LastNonZeroDV(stats));
        }

        [Fact]
        public void NoBurnTime_IsZero()
        {
            var stats = new List<FuelStats> { Row(0, 0), Row(1, 0) };

            Assert.Equal(0, StagingBurnTime.LastNonZeroDV(stats));
        }
    }
}
