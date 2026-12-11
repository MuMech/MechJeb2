/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MechJebLib.FuelFlowSimulation;
using Xunit;
using Xunit.Abstractions;
using static MechJebLibTest.FuelFlowSimulationTests.SimVesselFixtures;

namespace MechJebLibTest.FuelFlowSimulationTests
{
    // SimVessel.RecomputeEveryPartMass is static, so the tests which flip it run alone, after the parallel ones
    [CollectionDefinition(NAME, DisableParallelization = true)]
    public class MassCacheCollection
    {
        public const string NAME = "SimVessel mass cache";
    }

    /// <summary>
    ///     SimVessel.UpdateMass() computes the mass of the parts without resources once per stage.  Every result of the
    ///     FuelFlowSimulation, on every fixture vessel, must be the same to the last bit as when every part's mass is
    ///     recomputed on every step (SimVessel.RecomputeEveryPartMass).
    /// </summary>
    [Collection(MassCacheCollection.NAME)]
    public class MassCacheTests
    {
        private readonly ITestOutputHelper _output;

        public MassCacheTests(ITestOutputHelper output)
        {
            _output = output;
        }

        // every fixture vessel, by name; the jets and intakes get a second run at sea level
        public static List<(string Name, Func<SimVessel> Build)> Vessels()
        {
            var vessels = new List<(string, Func<SimVessel>)>();

            void Capture(string name, Func<bool, SimVessel> fixture)
            {
                vessels.Add((name + " vacuum", () => fixture(false)));
                vessels.Add((name + " kscPad", () => fixture(true)));
            }

            void Both(string name, Func<SimVessel> fixture)
            {
                vessels.Add((name + " vacuum", fixture));
                vessels.Add((name + " sea level", () =>
                {
                    SimVessel v = fixture();
                    v.SetConditions(1.225, 1, 0.3);
                    return v;
                }));
            }

            Capture("MainsailTinCan", MainsailTinCan);
            Capture("MainsailTinCan2Stage", MainsailTinCan2Stage);
            Capture("MainsailTinCanAsparagus", MainsailTinCanAsparagus);
            Capture("MyFalcon9Block5", MyFalcon9Block5);
            Capture("MyTitanII", MyTitanII);
            Capture("RD108TinCan", RD108TinCan);
            Capture("MainsailTinCanDropTank", k => MainsailTinCanDropTank(k));
            Capture("MainsailTinCanDropTank crossFeed", k => MainsailTinCanDropTank(k, true));

            Both("MainsailTinCanAtStage0", () => MainsailTinCanAtStage(0));
            Both("JetTinCan", () => JetTinCan());
            Both("JetTinCan withMainsail", () => JetTinCan(true));
            Both("RapierTinCan", RapierTinCan);
            Both("CantedMainsailPair 30", () => CantedMainsailPair(30));
            Both("FairingTinCan 0.5", () => FairingTinCan(0.5));
            Both("RS68TinCanAsparagus", RS68TinCanAsparagus);
            Both("IonTinCan", () => IonTinCan());
            Both("IonTinCan xenon", () => IonTinCan(true));
            Both("IonTinCan xenon withMainsail electricRcs", () => IonTinCan(true, false, true, true));
            Both("IonProbeWithBrakingSepratrons", IonProbeWithBrakingSepratrons);
            Both("PuffTinCan", () => PuffTinCan());
            Both("PuffTinCan 0.1", () => PuffTinCan(0.1));
            Both("PuffTinCanDropTank 0.1", () => PuffTinCanDropTank(0.1));
            Both("RcsOverDecoupledTank", RcsOverDecoupledTank);
            Both("SepratronTinCan 50", () => SepratronTinCan(50));
            Both("MerlinPair", () => MerlinPair(false, 0));
            Both("MerlinPair autoCutoff 2", () => MerlinPair(true, 2));
            Both("MainsailTinCanCrossfeedAsparagus", MainsailTinCanCrossfeedAsparagus);
            Both("MainsailTinCanEnginePods", MainsailTinCanEnginePods);
            Both("Falcon9 with 80 structural parts", () => WithStructuralParts(MyFalcon9Block5(), 80));
            Both("TitanII with 80 structural parts", () => WithStructuralParts(MyTitanII(), 80));

            return vessels;
        }

        [Fact]
        public void ResultsMatchRecomputingEveryPartMass()
        {
            string cached = AllResults();

            string recomputed;
            SimVessel.RecomputeEveryPartMass = true;
            try
            {
                recomputed = AllResults();
            }
            finally
            {
                SimVessel.RecomputeEveryPartMass = false;
            }

            AssertSameLines(recomputed, cached);
        }

        // a part's mass changed after an UpdateMass() in the stage the run starts in (a run cancelled in that stage, then the
        // VesselUpdater refreshing the dry masses)
        [Fact]
        public void ARunSeesTheMassesChangedSinceTheLastUpdateMass()
        {
            using SimVessel v = WithStructuralParts(MyFalcon9Block5(), 10);
            SimPart strut = v.Parts.Last();
            Assert.Contains(strut, v.PartsRemainingInStage[v.CurrentStage]);

            v.UpdateMass();
            double before = v.Mass;

            strut.DryMass += 1;
            var sim = new FuelFlowSimulation();
            sim.Run(v);

            Assert.Equal(before + 1, sim.Segments.Last().StartMass, 9);
        }

        [Fact]
        public void APooledVesselComputesEveryMassAgain()
        {
            SimVessel v = MyFalcon9Block5();
            v.UpdateMass();
            v.Dispose();

            SimVessel w = SimVessel.Borrow();
            // the pool gave back the vessel whose cache was set
            Assert.Same(v, w);
            Assert.Equal(int.MinValue, (int)typeof(SimVessel).GetField("_massStage",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(w));
            w.Dispose();
        }

        private static void AssertSameLines(string expected, string actual)
        {
            string[] e = expected.Split('\n');
            string[] a = actual.Split('\n');

            for (int i = 0; i < Math.Min(e.Length, a.Length); i++)
                Assert.True(e[i] == a[i], $"line {i + 1}:\nexpected {e[i]}\nactual   {a[i]}");

            Assert.Equal(e.Length, a.Length);
        }

        // G17 tells every two doubles apart (.NET Framework's "R" does not always)
        private static string R(double d) => d.ToString("G17", CultureInfo.InvariantCulture);

        // each vessel run as built, with cos losses and without, then run once more from the stage it was built at, on what
        // the second run left in its tanks; every field of every segment and every part's mass after each run.  a finished
        // run leaves the cache on another stage, so the rerun recomputes every mass whether Run() invalidates or not:
        // ARunSeesTheMassesChangedSinceTheLastUpdateMass covers the invalidation
        private static string AllResults()
        {
            var sb = new StringBuilder();

            foreach ((string name, Func<SimVessel> build) in Vessels())
            {
                SimVessel? last = null;
                int stage = 0;

                foreach (string run in new[] { "linear", "cos losses", "rerun" })
                {
                    if (run != "rerun")
                    {
                        last?.Dispose();
                        last = build();
                        stage = last.CurrentStage;
                    }

                    SimVessel v = last!;
                    v.ResetCurrentStage(stage);
                    bool linear = run != "cos losses";
                    sb.Append(name).Append(' ').Append(run).Append('\n');

                    var sim = new FuelFlowSimulation { DVLinearThrust = linear };
                    try
                    {
                        sim.Run(v);
                    }
                    catch (Exception e)
                    {
                        // a setup that throws compares nothing: fail it
                        throw new InvalidOperationException($"{name} {run}: the simulation threw", e);
                    }

                    foreach (FuelStats s in sim.Segments)
                    {
                        sb.Append("  stage=").Append(s.KSPStage)
                           .Append(" dt=").Append(R(s.DeltaTime)).Append(" dv=").Append(R(s.DeltaV))
                           .Append(" m0=").Append(R(s.StartMass)).Append(" m1=").Append(R(s.EndMass))
                           .Append(" isp=").Append(R(s.Isp)).Append(" staged=").Append(R(s.StagedMass))
                           .Append(" t0=").Append(R(s.StartTime)).Append(" thrust=").Append(R(s.Thrust))
                           .Append(" min=").Append(R(s.MinThrust)).Append(" max=").Append(R(s.MaxThrust))
                           .Append(" spool=").Append(R(s.SpoolUpTime))
                           .Append(" rcsMaxDv=").Append(R(s.MaxRcsDeltaV)).Append(" rcsMinDv=").Append(R(s.MinRcsDeltaV))
                           .Append(" rcsIsp=").Append(R(s.RcsISP)).Append(" rcsDt=").Append(R(s.RcsDeltaTime))
                           .Append(" rcsThrust=").Append(R(s.RcsThrust)).Append(" rcsMass=").Append(R(s.RcsMass))
                           .Append(" rcsTmr0=").Append(R(s.RcsStartTMR)).Append(" rcsTmr1=").Append(R(s.RcsEndTMR))
                           .Append(" ullage=").Append(R(s.RcsUllageTime)).Append(" ctrl=").Append(R(s.ControllableMass))
                           .Append(" engines=").Append(s.EngineSignatures.Count).Append('\n');
                    }

                    sb.Append("  vessel mass=").Append(R(v.Mass)).Append(" part masses");
                    foreach (SimPart p in v.Parts)
                        sb.Append(' ').Append(R(p.Mass));
                    sb.Append('\n');
                }
            }

            return sb.ToString();
        }

        /// <summary>
        ///     Adds count parts without resources or modules (struts, fins, nose cones) to the vessel, each a child of one of
        ///     its parts in turn, so they are spread over its stages, and analyses the decoupling again.
        /// </summary>
        public static SimVessel WithStructuralParts(SimVessel v, int count)
        {
            int original = v.Parts.Count;

            for (int i = 0; i < count; i++)
            {
                SimPart parent = v.Parts[i * 7 % original];
                SimPart p = SimPart.Borrow(v, "structural");
                p.PersistentId = (uint)(900000 + i);
                p.InverseStage = parent.InverseStage;
                p.DryMass = 0.005 * (1 + i % 9) + 0.0001 * i;
                // a fin or a nose cone with a module that has a staged and an unstaged mass
                if (i % 4 == 0)
                {
                    p.ModulesStagedMass = 0.0013 * (1 + i % 3);
                    p.ModulesUnstagedMass = 0.0029 * (1 + i % 5);
                }

                Link(parent, p);
                v.Parts.Add(p);
            }

            v.PartsRemainingInStage.Clear();
            v.AvionicsRemainingInStage.Clear();
            v.EnginesDroppedInStage.Clear();
            v.EnginesActivatedInStage.Clear();
            v.RCSActivatedInStage.Clear();
            v.RCSDroppedInStage.Clear();

            return Finish(v);
        }

        // ---- benchmark --------------------------------------------------------------------------------------------------

        /// <summary>
        ///     The time of FuelFlowSimulation.Run on each fixture vessel, with the mass of the parts without resources computed
        ///     once per stage and with every mass recomputed on every step.  Runs only with MECHJEB_BENCHMARK=1:
        ///     MECHJEB_BENCHMARK=1 dotnet test MechJebLibTest -c Release --filter FullyQualifiedName~MassCacheTests.Benchmark
        ///     --logger "console;verbosity=detailed"
        /// </summary>
        [BenchmarkFact]
        public void Benchmark()
        {
            string[] names =
            {
                "MainsailTinCan vacuum", "MainsailTinCan2Stage vacuum", "MainsailTinCanAsparagus vacuum", "MyFalcon9Block5 vacuum",
                "MyFalcon9Block5 kscPad", "MyTitanII vacuum", "MyTitanII kscPad", "Falcon9 with 80 structural parts vacuum",
                "TitanII with 80 structural parts vacuum"
            };

            const int ROUNDS = 41;
            int iterations = int.TryParse(Environment.GetEnvironmentVariable("MECHJEB_BENCHMARK_ITERATIONS"), out int n) ? n : 2000;

            _output.WriteLine($"{(IsOptimized() ? "Release" : "Debug")}, {ROUNDS} rounds of {iterations} runs, µs per run");
            _output.WriteLine("vessel | parts | recompute all: median [p10-p90] | cached: median [p10-p90] | change");

            foreach (string name in names)
            {
                Func<SimVessel> build = Vessels().First(x => x.Name == name).Build;
                var sim = new FuelFlowSimulation();
                var before = new List<double>();
                var after = new List<double>();
                int parts;

                using (SimVessel v = build())
                    parts = v.Parts.Count;

                try
                {
                    // warm up both ways
                    SimVessel.RecomputeEveryPartMass = true;
                    Time(build, sim, iterations);
                    SimVessel.RecomputeEveryPartMass = false;
                    Time(build, sim, iterations);

                    // the two ways alternate round by round, so a drift of the machine's speed falls on both
                    for (int r = 0; r < ROUNDS; r++)
                    {
                        SimVessel.RecomputeEveryPartMass = true;
                        before.Add(Time(build, sim, iterations));
                        SimVessel.RecomputeEveryPartMass = false;
                        after.Add(Time(build, sim, iterations));
                    }
                }
                finally
                {
                    SimVessel.RecomputeEveryPartMass = false;
                }

                double b = Percentile(before, 0.5), a = Percentile(after, 0.5);
                _output.WriteLine(Invariant(
                    $"{name} | {parts} | {b:F2} [{Percentile(before, 0.1):F2}-{Percentile(before, 0.9):F2}] | {a:F2} [{Percentile(after, 0.1):F2}-{Percentile(after, 0.9):F2}] | {(a - b) / b * 100:+0.0;-0.0}%"));
            }
        }

        private static string Invariant(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

        private static bool IsOptimized() =>
            !(typeof(FuelFlowSimulation).Assembly.GetCustomAttributes(typeof(DebuggableAttribute), false)
                .OfType<DebuggableAttribute>().FirstOrDefault()?.IsJITOptimizerDisabled ?? false);

        // µs per run, each run on a vessel just built, as the VesselUpdater refreshes it before each run in KSP (a run drains
        // the tanks and changes the engines' state); only the run is timed
        private static double Time(Func<SimVessel> build, FuelFlowSimulation sim, int iterations)
        {
            long ticks = 0;

            for (int i = 0; i < iterations; i++)
            {
                SimVessel v = build();
                long start = Stopwatch.GetTimestamp();
                sim.Run(v);
                ticks += Stopwatch.GetTimestamp() - start;
                v.Dispose();
            }

            return ticks * 1e6 / Stopwatch.Frequency / iterations;
        }

        private static double Percentile(List<double> values, double p)
        {
            var sorted = values.OrderBy(x => x).ToList();
            return sorted[(int)Math.Round(p * (sorted.Count - 1))];
        }
    }

    /// <summary>
    ///     A test that runs only when the MECHJEB_BENCHMARK environment variable is set to 1.
    /// </summary>
    public sealed class BenchmarkFactAttribute : FactAttribute
    {
        public BenchmarkFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("MECHJEB_BENCHMARK") != "1")
                Skip = "a benchmark: set MECHJEB_BENCHMARK=1 to run it";
        }
    }
}
