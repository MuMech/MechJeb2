/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.FuelFlowSimulation;

namespace MechJebLib.PSG
{
    /// <summary>
    ///     A LogicalPlan as the stage editor shows and edits it, the plan being the only description of which stages burn, how,
    ///     and where the coast goes: the vessel's stage stats as rows in flight order, the burn rows
    ///     the plan covers with their Guided and Full burn flags, and the plan's one coast as a slot among the places a coast
    ///     can go.  Every edit rebuilds the LogicalPlan from that description (Plan), so the plan stays valid by construction.
    ///     The plan's burns cover the bottom-most burn rows (VacStats rows with at least MinDeltaV), as FlightPlan maps them:
    ///     "the stages above this one are left out" is the number of burn rows planned.
    /// </summary>
    public sealed class PlanEditor
    {
        public enum RowKind
        {
            // at least MinDeltaV: a burn the plan can use
            BURN,

            // engines, but under MinDeltaV: the plan skips it
            UNDER_MIN,

            // no engines (a decoupler or fairing stage): a place for a dedicated coast
            NO_ENGINE
        }

        public enum CoastKind { BEFORE, DURING, AFTER, DEDICATED }

        public sealed class Row
        {
            public FuelStats Stats = null!;

            // the row's index in VacStats (0 is the top of the rocket)
            public int VacIndex;

            public RowKind Kind;

            // for a BURN row: its position among the burn rows in flight order (0 is the first burn), -1 otherwise
            public int BurnIndex = -1;

            // a burn row the plan covers
            public bool Planned;

            public bool Guided = true;

            // fixed burn time: the whole stage burns (no optimized shutdown)
            public bool FullBurn;

            // held above the minimum radius from its start: a coast during it can start the hold part way instead
            // (CoastHasMinRadius)
            public bool HasMinRadius;

            public int KSPStage => Stats.KSPStage;
        }

        /// <summary>A place for the coast: before, during or after a planned burn row, or at an engine-less row.</summary>
        public readonly struct CoastSlot
        {
            public readonly CoastKind Kind;

            // the VacStats index of the burn row (BEFORE, DURING, AFTER) or of the engine-less row (DEDICATED)
            public readonly int VacIndex;

            public CoastSlot(CoastKind kind, int vacIndex)
            {
                Kind = kind;
                VacIndex = vacIndex;
            }

            public bool Equals(CoastSlot o) => Kind == o.Kind && VacIndex == o.VacIndex;

            public override string ToString() => $"{Kind} {VacIndex}";
        }

        // every VacStats row, in flight order (the first stage to fly first)
        public readonly List<Row> Rows = new List<Row>();

        // the BURN rows, in flight order
        public readonly List<Row> BurnRows = new List<Row>();

        // how many burn rows the plan covers, counted from the first burn
        public int PlannedCount { get; private set; }

        public CoastSlot? Coast { get; private set; }

        public bool CoastGuided { get; private set; } = true;

        // spin the vessel up during the coast, before the stage after it: only on a guided coast
        public bool CoastSpinup { get; private set; }

        // The coast can take the spin-up: not one during a stage, whose stage burns on guided after it, so the spin would start
        // only in the unguided burns, under thrust (PSG keeps the spin-up to a guided coast right before them).
        public bool CanSpinup => Coast.HasValue && Coast.Value.Kind != CoastKind.DURING;

        // The coast is held above the minimum radius, and with it the rest of the stage's burn after a coast during one, which
        // has no row of its own.  The hold runs to the end of the flight: every row flown after one that has it has it too.
        public bool CoastHasMinRadius { get; private set; }

        /// <summary>
        ///     The radius the plan's held stages get, in meters: the one the plan was read with, until the caller sets the one its
        ///     setting makes now.
        /// </summary>
        public double MinRadius { get; set; }

        /// <summary>Whether anything planned is held above the minimum radius.</summary>
        public bool HoldsMinRadius => CoastHasMinRadius || PlannedCount > 0 && BurnRows[PlannedCount - 1].HasMinRadius;

        // false when the LogicalPlan it was read from can't be mapped onto these stage stats (the vessel changed)
        public bool Fits { get; private set; } = true;

        private readonly List<CoastSlot> _slots = new List<CoastSlot>();

        /// <summary>
        ///     The editor of plan on the vessel's stage stats.  In flight the plan is locked and the stages flown are gone from the
        ///     stats, so plan no longer maps onto them from the bottom: flown, the flight plan reconciled with these stats, says
        ///     where each of the plan's stages is now, and the stages it has done are left out.
        /// </summary>
        public PlanEditor(LogicalPlan plan, List<FuelStats> vacStats, double minDeltaV, FlightPlan? flown = null)
        {
            for (int i = vacStats.Count - 1; i >= 0; i--)
            {
                FuelStats s = vacStats[i];
                var row = new Row { Stats = s, VacIndex = i };
                if (s.DeltaV >= minDeltaV)
                {
                    row.Kind = RowKind.BURN;
                    row.BurnIndex = BurnRows.Count;
                    BurnRows.Add(row);
                }
                else
                    row.Kind = s.EngineSignatures.Count > 0 ? RowKind.UNDER_MIN : RowKind.NO_ENGINE;

                Rows.Add(row);
            }

            _flown = flown != null;
            Read(plan, vacStats, minDeltaV, flown);
            BuildSlots();
        }

        // read in flight: the coast is the one flown, even where no editable slot is left (before the first burn left)
        private readonly bool _flown;

        // the description of plan: which burn rows, their flags and the coast, from FlightPlan's mapping of it (or flown's)
        private void Read(LogicalPlan plan, List<FuelStats> vacStats, double minDeltaV, FlightPlan? flown)
        {
            if (plan.Stages.Count == 0)
            {
                // nothing planned yet: every burn row, all optimized
                PlannedCount = BurnRows.Count;
                MarkPlanned();
                return;
            }

            // the flight plan is made from plan, stage for stage
            FlightPlan? mapped = flown ?? FlightPlan.FromLogicalPlan(plan, vacStats, vacStats, minDeltaV);
            if (mapped == null || mapped.Stages.Count != plan.Stages.Count)
            {
                Fits = false;
                PlannedCount = BurnRows.Count;
                MarkPlanned();
                return;
            }

            int planned = 0;
            for (int i = 0; i < plan.Stages.Count; i++)
            {
                LogicalPlanStage stage = plan.Stages[i];
                FlightPlanStage at = mapped.Stages[i];
                // flown already: its rows are gone
                if (at.Done)
                    continue;

                bool held = stage.MinRadius > 0;
                if (held) MinRadius = stage.MinRadius;

                if (stage.StageType == StageType.BURN)
                {
                    Row? row = BurnRowAt(at.MJStage);
                    if (row == null)
                    {
                        Fits = false;
                        continue;
                    }

                    if (!row.Planned) planned++;
                    row.Planned = true;
                    row.Guided = !stage.Unguided;
                    row.FullBurn = !stage.AllowShutdown;

                    // the burn after a coast during the stage is held with the coast: the row is the burn before it, next in the list
                    bool afterCoastDuring = i + 1 < plan.Stages.Count && plan.Stages[i + 1].StageType == StageType.COAST_DURING && !mapped.Stages[i + 1].Done;
                    if (afterCoastDuring) CoastHasMinRadius = held;
                    else row.HasMinRadius                   = held;
                    continue;
                }

                // a coast after a burn that is over was never flown (PSG gave it no length): it isn't after the stages left
                if (stage.StageType == StageType.COAST_AFTER && i + 1 < mapped.Stages.Count && mapped.Stages[i + 1].Done)
                    continue;

                Coast       = new CoastSlot(KindOf(stage.StageType), at.MJStage);
                CoastGuided = !stage.Unguided;
                CoastSpinup = stage.Spinup && CoastGuided && CanSpinup;
                if (held) CoastHasMinRadius = true;
            }

            PlannedCount = planned;
        }

        private void MarkPlanned()
        {
            for (int i = 0; i < BurnRows.Count; i++)
                BurnRows[i].Planned = i < PlannedCount;
        }

        private Row? BurnRowAt(int vacIndex)
        {
            foreach (Row r in BurnRows)
                if (r.VacIndex == vacIndex)
                    return r;
            return null;
        }

        private static CoastKind KindOf(StageType type) =>
            type switch
            {
                StageType.COAST_BEFORE => CoastKind.BEFORE,
                StageType.COAST_DURING => CoastKind.DURING,
                StageType.COAST_AFTER  => CoastKind.AFTER,
                _                      => CoastKind.DEDICATED
            };

        // the places a coast can go, in flight order: before, during and after each planned burn row (but not before the first
        // burn or after the last), and at each engine-less row between two planned burns
        private void BuildSlots()
        {
            _slots.Clear();
            for (int i = 0; i < PlannedCount; i++)
            {
                Row r = BurnRows[i];
                if (i > 0) _slots.Add(new CoastSlot(CoastKind.BEFORE, r.VacIndex));
                _slots.Add(new CoastSlot(CoastKind.DURING, r.VacIndex));
                if (i == PlannedCount - 1) break;
                _slots.Add(new CoastSlot(CoastKind.AFTER, r.VacIndex));

                // engine-less rows between this burn and the next, in flight order (VacStats indices run the other way)
                Row next = BurnRows[i + 1];
                foreach (Row x in Rows)
                    if (x.Kind == RowKind.NO_ENGINE && x.VacIndex < r.VacIndex && x.VacIndex > next.VacIndex)
                        _slots.Add(new CoastSlot(CoastKind.DEDICATED, x.VacIndex));
            }

            if (Coast.HasValue && SlotIndex(Coast.Value) < 0 && !_flown)
                RemoveCoast();
        }

        public IReadOnlyList<CoastSlot> Slots => _slots;

        public int SlotIndex(CoastSlot slot)
        {
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].Equals(slot))
                    return i;
            return -1;
        }

        // ---- edits ----

        /// <summary>Plans the burn rows up to and including burn row index n (in flight order): the rows above it are left out.</summary>
        public void EndAt(int burnIndex)
        {
            PlannedCount = System.Math.Max(1, System.Math.Min(burnIndex + 1, BurnRows.Count));
            MarkPlanned();
            BuildSlots();
            CarryMinRadius();
            Fits = true;
        }

        /// <summary>Whether burn row burnIndex (in flight order) can be made unguided: not the first burn, which PSG always steers.</summary>
        public static bool CanUnguide(int burnIndex) => burnIndex > 0;

        /// <summary>Sets burn row burnIndex's Guided flag; making the first burn unguided is refused (CanUnguide).</summary>
        public void SetGuided(int burnIndex, bool guided)
        {
            if (!guided && !CanUnguide(burnIndex)) return;
            BurnRows[burnIndex].Guided = guided;
        }

        public void SetFullBurn(int burnIndex, bool fullBurn) => BurnRows[burnIndex].FullBurn = fullBurn;

        /// <summary>
        ///     Adds the coast where it is most often wanted: before the last planned burn (coast to apoapsis, then circularize),
        ///     or during the only burn.
        /// </summary>
        public void AddCoast()
        {
            if (_slots.Count == 0) return;
            Row last = BurnRows[PlannedCount - 1];
            var before = new CoastSlot(CoastKind.BEFORE, last.VacIndex);
            PutCoast(SlotIndex(before) >= 0 ? before : _slots[_slots.Count - 1]);
            CoastGuided = true;
            CoastSpinup = false;
        }

        // every change of the coast's place: a minimum radius held from the coast on moves with it, and the coast takes one held
        // from a burn before it
        private void PutCoast(CoastSlot? slot)
        {
            bool fromCoast = HeldFromCoast;
            Coast = slot;

            if (!fromCoast)
                CoastHasMinRadius = BurnHeld(BurnBeforeCoast());
            else if (slot.HasValue)
                SetCoastMinRadius(true);
            else
                HoldMinRadius(false);
        }

        /// <summary>Puts the coast in slot, one of Slots; false (and no change) for a slot the plan doesn't have.</summary>
        public bool SetCoast(CoastSlot slot)
        {
            if (SlotIndex(slot) < 0) return false;
            if (!Coast.HasValue)
            {
                CoastGuided = true;
                CoastSpinup = false;
            }

            PutCoast(slot);
            if (!CanSpinup) CoastSpinup = false;
            return true;
        }

        public void RemoveCoast()
        {
            PutCoast(null);
            CoastSpinup = false;
        }

        /// <summary>Moves the coast to the previous (-1, earlier in the flight) or next (+1) slot. False at the ends.</summary>
        public bool MoveCoast(int direction)
        {
            if (!Coast.HasValue) return false;
            int i = SlotIndex(Coast.Value) + direction;
            if (i < 0 || i >= _slots.Count) return false;
            PutCoast(_slots[i]);
            if (!CanSpinup) CoastSpinup = false;
            return true;
        }

        /// <summary>An unguided coast holds one attitude, so it can't spin up: turning Guided off turns the spin-up off too.</summary>
        public void SetCoastGuided(bool guided)
        {
            CoastGuided = guided;
            if (!guided) CoastSpinup = false;
        }

        /// <summary>The spin-up needs a guided coast: turning it on makes the coast guided. Refused on a coast during a stage (CanSpinup).</summary>
        public void SetCoastSpinup(bool spinup)
        {
            if (!Coast.HasValue || spinup && !CanSpinup) return;
            CoastSpinup = spinup;
            if (spinup) CoastGuided = true;
        }

        // The burn the coast comes after, or splits in two, or -1 for one before every burn left (in flight).  The burns up to it
        // start before the coast, and the ones after it start after the coast.
        private int BurnBeforeCoast()
        {
            if (!Coast.HasValue) return -1;
            CoastSlot c = Coast.Value;

            int before = -1;
            foreach (Row r in BurnRows)
                if (r.VacIndex > c.VacIndex || r.VacIndex == c.VacIndex && c.Kind != CoastKind.BEFORE)
                    before = r.BurnIndex;
            return before;
        }

        private bool BurnHeld(int burnIndex) => burnIndex >= 0 && BurnRows[burnIndex].HasMinRadius;

        // the coast is the first thing flown that is held
        private bool HeldFromCoast => CoastHasMinRadius && !BurnHeld(BurnBeforeCoast());

        /// <summary>Whether burn row burnIndex (in flight order) can be held above a minimum radius: not the first burn, off the pad.</summary>
        public static bool CanHaveMinRadius(int burnIndex) => burnIndex > 0;

        /// <summary>There is something to hold above a minimum radius: a coast, or a burn after the first.</summary>
        public bool CanHoldMinRadius => Coast.HasValue || PlannedCount > 1;

        /// <summary>
        ///     Holds burn row burnIndex and everything flown after it above the minimum radius, or lets go of it and everything
        ///     flown before it, so that what is held always runs to the end of the flight.  Refused on the first burn
        ///     (CanHaveMinRadius).
        /// </summary>
        public void SetMinRadius(int burnIndex, bool hold)
        {
            if (!CanHaveMinRadius(burnIndex)) return;
            for (int i = hold ? burnIndex : 0; hold ? i < PlannedCount : i <= burnIndex; i++)
                BurnRows[i].HasMinRadius = hold;
            if (Coast.HasValue && hold == BurnBeforeCoast() >= burnIndex)
                CoastHasMinRadius = hold;
        }

        /// <summary>SetMinRadius for the coast, and with it the rest of the stage's burn after a coast during one.</summary>
        public void SetCoastMinRadius(bool hold)
        {
            if (!Coast.HasValue) return;
            CoastHasMinRadius = hold;
            int before = BurnBeforeCoast();
            for (int i = 0; i < PlannedCount; i++)
                if (hold)
                    BurnRows[i].HasMinRadius = i > before;
                else if (i <= before)
                    BurnRows[i].HasMinRadius = false;
        }

        /// <summary>
        ///     Turns the minimum radius off, or on where it is most often wanted: from the coast on.  A coast right after the first
        ///     burn starts where the booster burns out, too low to hold, so it then holds from the burn after that coast, and
        ///     without a coast from the last burn.
        /// </summary>
        public void HoldMinRadius(bool hold)
        {
            CoastHasMinRadius = false;
            foreach (Row r in BurnRows)
                r.HasMinRadius = false;
            if (!hold) return;

            int before = BurnBeforeCoast();
            if (Coast.HasValue && (Coast.Value.Kind == CoastKind.DURING || before > 0))
                SetCoastMinRadius(true);
            else
                SetMinRadius(Coast.HasValue ? before + 1 : PlannedCount - 1, true);
        }

        // the planned rows changed: the hold runs to the end of the plan, and the rows left out have none
        private void CarryMinRadius()
        {
            int before = BurnBeforeCoast();
            bool held = false;
            for (int i = 0; i < BurnRows.Count; i++)
            {
                held |= BurnRows[i].HasMinRadius || CoastHasMinRadius && i > before;
                BurnRows[i].HasMinRadius = held && BurnRows[i].Planned;
            }
        }

        /// <summary>The LogicalPlan this description makes, top-down like VacStats, sanitized.</summary>
        public LogicalPlan Plan()
        {
            var plan = new LogicalPlan();
            CoastSlot? coast = Coast;

            // top-down: the last planned burn first
            for (int i = PlannedCount - 1; i >= 0; i--)
            {
                Row r = BurnRows[i];

                if (coast is { Kind: CoastKind.AFTER } a && a.VacIndex == r.VacIndex) plan.Stages.Add(CoastStage(StageType.COAST_AFTER, r));

                if (coast is { Kind: CoastKind.DURING } du && du.VacIndex == r.VacIndex)
                {
                    plan.Stages.Add(BurnStage(r, CoastHasMinRadius));
                    plan.Stages.Add(CoastStage(StageType.COAST_DURING, r));
                }

                plan.Stages.Add(BurnStage(r, r.HasMinRadius));

                if (coast is { Kind: CoastKind.BEFORE } b && b.VacIndex == r.VacIndex) plan.Stages.Add(CoastStage(StageType.COAST_BEFORE, r));

                // a dedicated coast between this burn and the one flown before it goes under this burn (top-down)
                if (coast is { Kind: CoastKind.DEDICATED } dc && i > 0 && dc.VacIndex < BurnRows[i - 1].VacIndex && dc.VacIndex > r.VacIndex)
                {
                    LogicalPlanStage ded = CoastStage(StageType.COAST_DEDICATED, r);
                    ded.KSPStage = RowAtVac(dc.VacIndex)?.KSPStage ?? r.KSPStage;
                    plan.Stages.Add(ded);
                }
            }

            plan.Sanitize();
            return plan;
        }

        private Row? RowAtVac(int vacIndex)
        {
            foreach (Row r in Rows)
                if (r.VacIndex == vacIndex)
                    return r;
            return null;
        }

        private LogicalPlanStage BurnStage(Row r, bool held) =>
            new LogicalPlanStage { StageType = StageType.BURN, Unguided = !r.Guided, AllowShutdown = !r.FullBurn, MinRadius = held ? MinRadius : 0 };

        private LogicalPlanStage CoastStage(StageType type, Row r) =>
            new LogicalPlanStage
            {
                StageType = type, Unguided = !CoastGuided, Spinup = CoastSpinup, AllowShutdown = !r.FullBurn, MinRadius = CoastHasMinRadius ? MinRadius : 0
            };

        /// <summary>The plan of a vessel nobody planned yet: every burn row, guided and optimized, with no coast.</summary>
        public static LogicalPlan DefaultPlan(List<FuelStats> vacStats, double minDeltaV) =>
            new PlanEditor(new LogicalPlan(), vacStats, minDeltaV).Plan();
    }
}
