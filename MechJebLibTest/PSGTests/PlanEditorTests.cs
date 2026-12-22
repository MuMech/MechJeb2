/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using System.Linq;
using MechJebLib.FuelFlowSimulation;
using MechJebLib.PSG;
using Xunit;

namespace MechJebLibTest.PSGTests
{
    // rows are listed top-down like VacStats: index 0 is KSP stage 0, the last row is the current stage
    public class PlanEditorTests
    {
        private const double MIN_DV = 40;

        private static FuelStats Row(int kspStage, double deltaV, params uint[] engines)
        {
            var stats = new FuelStats
            {
                KSPStage = kspStage, DeltaV = deltaV, Isp = 300, StartMass = 10, EndMass = 5, MaxThrust = 100, MinThrust = 100
            };

            foreach (uint engine in engines)
                stats.AddEngineSignature(new EngineSignature(engine, 0));
            stats.SortEngineSignatures();

            return stats;
        }

        private static List<FuelStats> ThreeStages() =>
            new List<FuelStats> { Row(0, 2000, 1), Row(1, 1500, 2), Row(2, 3000, 3) };

        // KSP stage 1 decouples the lower stage and has no engines: a place for a dedicated coast
        private static List<FuelStats> WithDecoupler() =>
            new List<FuelStats> { Row(0, 2000, 1), Row(1, 0), Row(2, 3000, 3) };

        private static PlanEditor Editor(List<FuelStats> rows) => new PlanEditor(new LogicalPlan(), rows, MIN_DV);

        private static string Describe(LogicalPlan plan) =>
            string.Join(" ", plan.Stages.Select(s =>
                $"{s.StageType}{(s.StageType == StageType.COAST_DEDICATED ? "@" + s.KSPStage : "")}{(s.Unguided ? "/u" : "")}{(s.AllowShutdown ? "" : "/f")}{(s.Spinup ? "/s" : "")}:{(s.SkipToNextBurn ? "T" : "F")}"));

        private static string Describe(FlightPlan plan) => string.Join(" ", plan.Stages.Select(s => $"{s.StageType}:{s.MJStage}"));

        // the burn rows: KSP stage, guided or unguided, full or optimized
        private static string Describe(PlanEditor editor) =>
            string.Join(", ", editor.BurnRows.Select(r => $"S{r.KSPStage} {(r.Guided ? "g" : "u")}/{(r.FullBurn ? "f" : "o")}"));

        private static FlightPlan Fly(LogicalPlan plan, List<FuelStats> rows)
        {
            FlightPlan? flight = FlightPlan.FromLogicalPlan(plan, rows, rows, MIN_DV);
            Assert.NotNull(flight);
            return flight!;
        }

        private static LogicalPlanStage Burn(bool unguided = false, bool full = false) =>
            new LogicalPlanStage { StageType = StageType.BURN, Unguided = unguided, AllowShutdown = !full };

        // a coast takes the full burn flag of the burn it is next to
        private static LogicalPlanStage Coast(StageType type, int kspStage = 0, bool unguided = false, bool spinup = false, bool full = false) =>
            new LogicalPlanStage { StageType = type, KSPStage = kspStage, Unguided = unguided, Spinup = spinup, AllowShutdown = !full };

        private static LogicalPlan Sanitized(params LogicalPlanStage[] stages)
        {
            var plan = new LogicalPlan();
            plan.Stages.AddRange(stages);
            plan.Sanitize();
            return plan;
        }

        // the plans of RoundTrip, top-down (the top stage, KSP stage 0, first), with stage 0 unguided and stage 1 a full burn
        // (split by a coast during it, unguided too); stage 2, the first burn, is always guided
        private static LogicalPlan RoundTripPlan(string name) =>
            name switch
            {
                "before 1"           => Sanitized(Burn(true), Burn(full: true), Coast(StageType.COAST_BEFORE, full: true), Burn()),
                "during 1"           => Sanitized(Burn(true), Burn(true, full: true), Coast(StageType.COAST_DURING, full: true), Burn(true, full: true), Burn()),
                "after 1, spin-up"   => Sanitized(Burn(true), Coast(StageType.COAST_AFTER, spinup: true, full: true), Burn(full: true), Burn()),
                "before 1, unguided" => Sanitized(Burn(true), Burn(full: true), Coast(StageType.COAST_BEFORE, unguided: true, full: true), Burn()),
                "during 2"           => Sanitized(Burn(true), Burn(full: true), Burn(), Coast(StageType.COAST_DURING), Burn()),
                _                    => Sanitized(Burn(true), Burn(full: true), Burn())
            };

        // reading a plan into the editor and writing it back gives the same plan, flags included
        [Theory]
        [InlineData("none")]
        [InlineData("before 1")]
        [InlineData("during 1")]
        [InlineData("after 1, spin-up")]
        [InlineData("before 1, unguided")]
        [InlineData("during 2")]
        public void RoundTrip(string name)
        {
            List<FuelStats> rows = ThreeStages();
            LogicalPlan plan = RoundTripPlan(name);

            var editor = new PlanEditor(plan, rows, MIN_DV);

            Assert.True(editor.Fits);
            Assert.Equal(Describe(plan), Describe(editor.Plan()));
        }

        [Fact]
        public void RoundTripDedicatedCoast()
        {
            List<FuelStats> rows = WithDecoupler();
            LogicalPlan plan = Sanitized(Burn(), Coast(StageType.COAST_DEDICATED, 1, spinup: true), Burn());

            var editor = new PlanEditor(plan, rows, MIN_DV);

            Assert.Equal(new PlanEditor.CoastSlot(PlanEditor.CoastKind.DEDICATED, 1), editor.Coast);
            Assert.True(editor.CoastSpinup);
            Assert.Equal(Describe(plan), Describe(editor.Plan()));
            Assert.Equal("BURN:0 COAST_DEDICATED:1 BURN:2", Describe(Fly(editor.Plan(), rows)));
        }

        [Fact]
        public void RoundTripPayloadAboveTheLastBurn()
        {
            // the payload has its own engine with more than MinDeltaV, and the plan stops under it
            var rows = new List<FuelStats> { Row(0, 500, 9), Row(1, 2000, 1), Row(2, 3000, 2) };
            LogicalPlan plan = Sanitized(Burn(), Burn());

            var editor = new PlanEditor(plan, rows, MIN_DV);

            Assert.Equal(2, editor.PlannedCount);
            Assert.Equal(3, editor.BurnRows.Count);
            Assert.False(editor.BurnRows[2].Planned);
            Assert.Equal(Describe(plan), Describe(editor.Plan()));
            Assert.Equal("BURN:1 BURN:2", Describe(Fly(editor.Plan(), rows)));
        }

        [Fact]
        public void DefaultPlanBurnsEveryRowGuided()
        {
            var rows = new List<FuelStats> { Row(0, 2000, 1), Row(1, 0), Row(2, 20, 5), Row(3, 3000, 3) };

            Assert.Equal("BURN:T BURN:T", Describe(PlanEditor.DefaultPlan(rows, MIN_DV)));
            Assert.Empty(PlanEditor.DefaultPlan(new List<FuelStats>(), MIN_DV).Stages);
        }

        [Fact]
        public void RowsAreInFlightOrder()
        {
            var rows = new List<FuelStats> { Row(0, 2000, 1), Row(1, 0), Row(2, 20, 5), Row(3, 3000, 3) };
            PlanEditor editor = Editor(rows);

            Assert.Equal(new[] { 3, 2, 1, 0 }, editor.Rows.Select(r => r.KSPStage));
            // by name: Mono's xunit sees an enum array as Int32 and calls it a different collection
            Assert.Equal(new[] { "BURN", "UNDER_MIN", "NO_ENGINE", "BURN" }, editor.Rows.Select(r => r.Kind.ToString()));
            Assert.Equal(new[] { 3, 0 }, editor.BurnRows.Select(r => r.KSPStage));
            // an empty plan plans every burn row, all optimized and guided
            Assert.Equal(2, editor.PlannedCount);
            Assert.All(editor.BurnRows, r => Assert.True(r.Planned && r.Guided && !r.FullBurn));
        }

        [Fact]
        public void EndAtLeavesOutTheRowsAbove()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);

            // in flight order the burn rows are KSP stages 2, 1, 0: end after the second
            editor.EndAt(1);

            Assert.Equal(2, editor.PlannedCount);
            Assert.Equal("BURN:T BURN:T", Describe(editor.Plan()));
            Assert.Equal("BURN:1 BURN:2", Describe(Fly(editor.Plan(), rows)));

            // at least one burn stays planned
            editor.EndAt(-5);
            Assert.Equal(1, editor.PlannedCount);
        }

        [Fact]
        public void FlagsAreWrittenPerBurnRow()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);

            editor.SetGuided(2, false);
            editor.SetFullBurn(1, true);

            Assert.Equal("BURN/u:T BURN/f:T BURN:T", Describe(editor.Plan()));
        }

        [Fact]
        public void TheFirstBurnIsAlwaysGuided()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);

            Assert.False(PlanEditor.CanUnguide(0));
            Assert.True(PlanEditor.CanUnguide(1));

            // turning the first burn's Guided off is refused, a later burn's isn't
            editor.SetGuided(0, false);
            editor.SetGuided(1, false);
            Assert.True(editor.BurnRows[0].Guided);
            Assert.Equal("BURN:T BURN/u:T BURN:T", Describe(editor.Plan()));

            // a coast during the first burn splits it: both parts stay guided
            Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(PlanEditor.CoastKind.DURING, 2)));
            Assert.Equal("BURN:T BURN/u:T BURN:T COAST_DURING:F BURN:F", Describe(editor.Plan()));

            // a saved or hand-edited plan with the first burn unguided reads back guided
            LogicalPlan saved = Sanitized(Burn(), Burn(), Burn(true));
            Assert.False(saved.Stages[2].Unguided);
            Assert.True(new PlanEditor(saved, rows, MIN_DV).BurnRows[0].Guided);
        }

        [Fact]
        public void CoastSlotsInFlightOrder()
        {
            List<FuelStats> rows = WithDecoupler();
            PlanEditor editor = Editor(rows);

            // burn rows in flight order: KSP stage 2 (vac 2), then KSP stage 0 (vac 0), with the decoupler (vac 1) between them
            Assert.Equal(new[] { "DURING 2", "AFTER 2", "DEDICATED 1", "BEFORE 0", "DURING 0" }, editor.Slots.Select(s => s.ToString()));
        }

        [Fact]
        public void AddCoastGoesBeforeTheLastBurn()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);

            editor.AddCoast();

            Assert.Equal(new PlanEditor.CoastSlot(PlanEditor.CoastKind.BEFORE, 0), editor.Coast);
            Assert.Equal("BURN:T COAST_BEFORE:F BURN:T BURN:T", Describe(editor.Plan()));
        }

        [Fact]
        public void MoveCoastStepsThroughTheSlots()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);
            editor.AddCoast();

            // BEFORE 0 -> AFTER 1 -> DURING 1 -> BEFORE 1 -> AFTER 2 -> DURING 2, then no further
            var seen = new List<string> { editor.Coast!.Value.ToString() };
            while (editor.MoveCoast(-1))
                seen.Add(editor.Coast!.Value.ToString());

            Assert.Equal(new[] { "BEFORE 0", "AFTER 1", "DURING 1", "BEFORE 1", "AFTER 2", "DURING 2" }, seen);

            editor.MoveCoast(+1);
            editor.MoveCoast(+1);
            editor.MoveCoast(+1);
            Assert.Equal("DURING 1", editor.Coast!.Value.ToString());
            Assert.Equal("BURN:T BURN:T COAST_DURING:F BURN:F BURN:T", Describe(editor.Plan()));
            Assert.Equal("BURN:0 BURN:1 COAST_DURING:1 BURN:1 BURN:2", Describe(Fly(editor.Plan(), rows)));
        }

        [Fact]
        public void EndAtDropsACoastWhoseSlotIsGone()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);
            editor.AddCoast(); // before the top burn, KSP stage 0
            editor.SetCoastSpinup(true);

            editor.EndAt(1);

            Assert.Null(editor.Coast);
            Assert.False(editor.CoastSpinup);
        }

        [Fact]
        public void APlanThatNoLongerFitsIsReported()
        {
            // a plan for four burn rows on a vessel with three
            var rows4 = new List<FuelStats> { Row(0, 2000, 1), Row(1, 1500, 2), Row(2, 3000, 3), Row(3, 900, 4) };
            LogicalPlan plan = PlanEditor.DefaultPlan(rows4, MIN_DV);

            var editor = new PlanEditor(plan, ThreeStages(), MIN_DV);

            Assert.False(editor.Fits);
            // re-fitting by ending the plan somewhere makes it valid again
            editor.EndAt(2);
            Assert.True(editor.Fits);
            Assert.NotNull(FlightPlan.FromLogicalPlan(editor.Plan(), ThreeStages(), ThreeStages(), MIN_DV));
        }

        [Fact]
        public void CoastGuidedFlag()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);
            editor.AddCoast();

            editor.SetCoastGuided(false);

            Assert.True(editor.Plan().Stages.Single(s => s.StageType != StageType.BURN).Unguided);
            var reread = new PlanEditor(editor.Plan(), rows, MIN_DV);
            Assert.False(reread.CoastGuided);
        }

        [Fact]
        public void SpinupNeedsAGuidedCoast()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);

            // no coast, no spin-up
            editor.SetCoastSpinup(true);
            Assert.False(editor.CoastSpinup);

            // turning the spin-up on makes the coast guided
            editor.AddCoast();
            editor.SetCoastGuided(false);
            editor.SetCoastSpinup(true);
            Assert.True(editor.CoastSpinup && editor.CoastGuided);

            // and an unguided coast doesn't spin up
            editor.SetCoastGuided(false);
            Assert.False(editor.CoastSpinup);

            editor.SetCoastSpinup(true);
            Assert.True(editor.Plan().Stages.Single(s => s.StageType != StageType.BURN).Spinup);

            // the spin-up goes with the coast
            editor.RemoveCoast();
            editor.AddCoast();
            Assert.False(editor.CoastSpinup);

            // nor does an unguided coast read from a hand-edited save
            LogicalPlan bad = Sanitized(Burn(), Coast(StageType.COAST_BEFORE, unguided: true, spinup: true), Burn(), Burn());
            Assert.False(new PlanEditor(bad, rows, MIN_DV).CoastSpinup);
            Assert.False(bad.Stages[1].Spinup);
        }

        // a coast during a stage can't spin up: the rest of its stage burns guided after it, so the spin would start under thrust
        [Fact]
        public void SpinupNotOnACoastDuringAStage()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);
            editor.AddCoast(); // BEFORE 0
            editor.SetCoastSpinup(true);
            Assert.True(editor.CanSpinup);

            // moving it after stage 1 keeps the spin-up, during stage 1 drops it
            editor.MoveCoast(-1);
            Assert.Equal("AFTER 1", editor.Coast!.Value.ToString());
            Assert.True(editor.CoastSpinup);
            editor.MoveCoast(-1);
            Assert.Equal("DURING 1", editor.Coast!.Value.ToString());
            Assert.False(editor.CanSpinup);
            Assert.False(editor.CoastSpinup);

            // and it can't be turned on there
            editor.SetCoastSpinup(true);
            Assert.False(editor.CoastSpinup);
            Assert.False(editor.Plan().Stages.Single(s => s.StageType != StageType.BURN).Spinup);

            // SetCoast drops it too
            editor.MoveCoast(+1);
            editor.SetCoastSpinup(true);
            Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(PlanEditor.CoastKind.DURING, 1)));
            Assert.False(editor.CoastSpinup);

            // a plan saved before the rule loads without it
            LogicalPlan saved = Sanitized(Burn(), Burn(full: true), Coast(StageType.COAST_DURING, spinup: true, full: true), Burn(full: true), Burn());
            Assert.False(saved.Stages.Single(s => s.StageType == StageType.COAST_DURING).Spinup);
            var raw = new LogicalPlan();
            raw.Stages.AddRange(new[] { Burn(), Burn(full: true), Coast(StageType.COAST_DURING, spinup: true, full: true), Burn(full: true), Burn() });
            Assert.False(new PlanEditor(raw, rows, MIN_DV).CoastSpinup);
        }

        // a guided coast after stage 2's burn with the spin-up, then stages 1 and 0 unguided and full: KSP stage 3 decouples
        // stage 4, the first burn, and 5 holds the clamps
        private static List<FuelStats> SpinStages() =>
            new List<FuelStats> { Row(0, 2366, 1), Row(1, 1920, 2), Row(2, 1597, 3), Row(3, 0), Row(4, 2828, 4), Row(5, 0) };

        private static LogicalPlan SpinPlan() =>
            Sanitized(Burn(true, true), Burn(true, true), Coast(StageType.COAST_AFTER, spinup: true, full: true), Burn(full: true), Burn(full: true));

        // in flight the window reads the locked plan through the flight plan: the stages left keep their flags and the coast
        [Fact]
        public void LockedPlanReadsThroughTheFlightPlanAfterStaging()
        {
            List<FuelStats> pad = SpinStages();
            LogicalPlan plan = SpinPlan();
            FlightPlan flight = Fly(plan, pad);
            List<FuelStats> flying = pad.Take(3).ToList();
            flight.ReconcileStages(flying, flying, MIN_DV);
            Assert.True(flight.Stages[4].Done);
            Assert.False(flight.Stages.Single(s => s.StageType == StageType.COAST_AFTER).Done);

            // without the flight plan, the plan doesn't map onto the stages left
            Assert.False(new PlanEditor(plan, flying, MIN_DV).Fits);

            var editor = new PlanEditor(plan, flying, MIN_DV, flight);

            Assert.True(editor.Fits);
            Assert.Equal(3, editor.PlannedCount);
            Assert.Equal("S2 g/f, S1 u/f, S0 u/f", Describe(editor));
            Assert.Equal(new PlanEditor.CoastSlot(PlanEditor.CoastKind.AFTER, 2), editor.Coast);
            Assert.True(editor.CoastGuided);
            Assert.True(editor.CoastSpinup);

            // stage 2 burned out with no coast (PSG gave it no length): the coast isn't moved onto stage 1
            List<FuelStats> later = pad.Take(2).ToList();
            flight.ReconcileStages(later, later, MIN_DV);
            editor = new PlanEditor(plan, later, MIN_DV, flight);

            Assert.True(editor.Fits);
            Assert.Null(editor.Coast);
            Assert.False(editor.CoastSpinup);
            Assert.Equal("S1 u/f, S0 u/f", Describe(editor));
        }

        // staged into the stage of a coast before a burn, or of a dedicated one: in flight the window still shows the coast, though
        // no editable slot is left above the first burn
        [Theory]
        [InlineData(PlanEditor.CoastKind.BEFORE, 2)]
        [InlineData(PlanEditor.CoastKind.DEDICATED, 3)]
        public void LockedPlanShowsTheCoastOfTheCurrentStage(PlanEditor.CoastKind kind, int coastStage)
        {
            List<FuelStats> pad = SpinStages();
            var made = new PlanEditor(new LogicalPlan(), pad, MIN_DV);
            for (int i = made.BurnRows.Count - 3; i < made.BurnRows.Count; i++)
            {
                made.SetGuided(i, false);
                made.SetFullBurn(i, true);
            }

            Assert.True(made.SetCoast(new PlanEditor.CoastSlot(kind, coastStage)));
            made.SetCoastSpinup(true);
            LogicalPlan plan = made.Plan();
            FlightPlan flight = Fly(plan, pad);
            List<FuelStats> flying = pad.Take(coastStage + 1).ToList();
            flight.ReconcileStages(flying, flying, MIN_DV);

            var editor = new PlanEditor(plan, flying, MIN_DV, flight);

            Assert.True(editor.Fits);
            Assert.Equal("S2 u/f, S1 u/f, S0 u/f", Describe(editor));
            Assert.Equal(new PlanEditor.CoastSlot(kind, coastStage), editor.Coast);
            Assert.True(editor.CoastSpinup);
        }

        // what is held above the minimum radius, in flight order: each planned burn row's KSP stage and C for the coast
        private static string Held(PlanEditor editor)
        {
            // the plan it makes says the same after a round trip, as every edit in the window makes one
            editor.MinRadius = 7;
            var again = new PlanEditor(editor.Plan(), editor.Rows.Select(r => r.Stats).Reverse().ToList(), MIN_DV);
            Assert.Equal(HeldRows(editor), HeldRows(again));
            Assert.Equal(editor.HoldsMinRadius, again.HoldsMinRadius);
            Assert.Equal(editor.HoldsMinRadius, HeldRows(editor) != "");
            return HeldRows(editor);
        }

        private static string HeldRows(PlanEditor editor) =>
            string.Join(" ", editor.BurnRows.Where(r => r.HasMinRadius).Select(r => $"S{r.KSPStage}").Concat(editor.CoastHasMinRadius ? new[] { "C" } : new string[0]));

        private static PlanEditor WithCoast(PlanEditor.CoastKind kind, int row, List<FuelStats>? rows = null)
        {
            PlanEditor editor = Editor(rows ?? ThreeStages());
            Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(kind, row)));
            return editor;
        }

        // turned on, it starts at the coast, but at the burn after a coast that starts at the first burn's end
        [Theory]
        [InlineData(PlanEditor.CoastKind.DURING, 2, "S1 S0 C")]
        [InlineData(PlanEditor.CoastKind.AFTER, 2, "S1 S0")]
        [InlineData(PlanEditor.CoastKind.BEFORE, 1, "S1 S0")]
        [InlineData(PlanEditor.CoastKind.DURING, 1, "S0 C")]
        [InlineData(PlanEditor.CoastKind.AFTER, 1, "S0 C")]
        [InlineData(PlanEditor.CoastKind.BEFORE, 0, "S0 C")]
        [InlineData(PlanEditor.CoastKind.DURING, 0, "C")]
        public void MinRadiusStartsAtTheCoast(PlanEditor.CoastKind kind, int row, string held)
        {
            PlanEditor editor = WithCoast(kind, row);
            Assert.Equal("", Held(editor));
            editor.HoldMinRadius(true);
            Assert.Equal(held, Held(editor));
            editor.HoldMinRadius(false);
            Assert.Equal("", Held(editor));
        }

        [Fact]
        public void MinRadiusStartsAtTheBurnAfterADedicatedCoast()
        {
            PlanEditor editor = WithCoast(PlanEditor.CoastKind.DEDICATED, 1, WithDecoupler());
            editor.HoldMinRadius(true);
            Assert.Equal("S0", Held(editor));
            editor.SetCoastMinRadius(true);
            Assert.Equal("S0 C", Held(editor));
        }

        [Fact]
        public void MinRadiusStartsAtTheLastBurnWithoutACoast()
        {
            PlanEditor editor = Editor(ThreeStages());
            Assert.True(editor.CanHoldMinRadius);
            editor.HoldMinRadius(true);
            Assert.Equal("S0", Held(editor));

            // a single burn has nothing to hold until it has a coast
            editor.EndAt(0);
            Assert.False(editor.CanHoldMinRadius);
            editor.HoldMinRadius(true);
            Assert.Equal("", Held(editor));
            editor.AddCoast();
            Assert.True(editor.CanHoldMinRadius);
            editor.HoldMinRadius(true);
            Assert.Equal("C", Held(editor));
        }

        // checking a row takes in everything flown after it, and unchecking it lets go of everything flown before it
        [Fact]
        public void MinRadiusHoldsFromARowOn()
        {
            PlanEditor editor = WithCoast(PlanEditor.CoastKind.DURING, 1);
            editor.SetMinRadius(1, true);
            Assert.Equal("S1 S0 C", Held(editor));
            editor.SetMinRadius(1, false);
            Assert.Equal("S0 C", Held(editor));
            editor.SetCoastMinRadius(false);
            Assert.Equal("S0", Held(editor));
            editor.SetMinRadius(2, false);
            Assert.Equal("", Held(editor));

            editor.SetCoastMinRadius(true);
            Assert.Equal("S0 C", Held(editor));
            editor.SetMinRadius(2, false);
            Assert.Equal("", Held(editor));

            // the first burn starts on the pad
            editor.SetMinRadius(0, true);
            Assert.Equal("", Held(editor));
        }

        // a hold that starts at the coast moves with it and ends with it; one that starts at a burn stays there
        [Fact]
        public void MinRadiusFollowsTheCoast()
        {
            PlanEditor editor = WithCoast(PlanEditor.CoastKind.DURING, 1);
            editor.HoldMinRadius(true);
            Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(PlanEditor.CoastKind.DURING, 2)));
            Assert.Equal("S1 S0 C", Held(editor));
            Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(PlanEditor.CoastKind.DURING, 0)));
            Assert.Equal("C", Held(editor));
            editor.RemoveCoast();
            Assert.Equal("", Held(editor));

            editor.SetMinRadius(1, true);
            Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(PlanEditor.CoastKind.BEFORE, 1)));
            Assert.Equal("S1 S0", Held(editor));
            Assert.True(editor.MoveCoast(+1));
            Assert.Equal("S1 S0 C", Held(editor));
            editor.RemoveCoast();
            Assert.Equal("S1 S0", Held(editor));
        }

        [Fact]
        public void EndAtKeepsTheMinRadiusToTheEnd()
        {
            PlanEditor editor = Editor(ThreeStages());
            editor.SetMinRadius(1, true);
            editor.EndAt(1);
            Assert.Equal("S1", Held(editor));
            editor.EndAt(2);
            Assert.Equal("S1 S0", Held(editor));

            // the end of the plan before where it starts turns it off, and it stays off
            editor.SetMinRadius(1, false);
            editor.EndAt(1);
            Assert.Equal("", Held(editor));
            editor.EndAt(2);
            Assert.Equal("", Held(editor));
        }

        // in flight, past the coast, the rest of the stage's burn is a row of its own, and shows that it is held
        [Fact]
        public void LockedPlanShowsTheMinRadiusAfterTheCoast()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor made = WithCoast(PlanEditor.CoastKind.DURING, 0);
            made.MinRadius = 7;
            made.HoldMinRadius(true);
            LogicalPlan plan = made.Plan();
            FlightPlan flight = Fly(plan, rows);
            foreach (FlightPlanStage stage in flight.Stages.Skip(1))
                stage.Done = true;
            List<FuelStats> flying = rows.Take(1).ToList();
            flight.ReconcileStages(flying, flying, MIN_DV);

            var editor = new PlanEditor(plan, flying, MIN_DV, flight);
            Assert.Null(editor.Coast);
            Assert.Equal("S0", HeldRows(editor));
            Assert.True(editor.HoldsMinRadius);
        }

        [Fact]
        public void SetCoastOnlyTakesTheEditorsSlots()
        {
            List<FuelStats> rows = ThreeStages();
            PlanEditor editor = Editor(rows);

            // no coast after the last burn
            Assert.False(editor.SetCoast(new PlanEditor.CoastSlot(PlanEditor.CoastKind.AFTER, 0)));
            Assert.Null(editor.Coast);

            Assert.True(editor.SetCoast(new PlanEditor.CoastSlot(PlanEditor.CoastKind.AFTER, 1)));
            Assert.Equal("BURN:T COAST_AFTER:T BURN:F BURN:T", Describe(editor.Plan()));
        }
    }
}
