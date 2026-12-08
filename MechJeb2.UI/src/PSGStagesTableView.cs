using System;
using System.Collections.Generic;
using System.Text;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using MechJebLib.PSG;
using UnityEngine;
using Tone = KodeKit.KodeWindow.Tone;

namespace MuMech.UI
{
    /// <summary>
    /// The PSG Stages window, mockup A: the stage table. The vessel's stages top-down like KSP's staging list (the first burn at
    /// the bottom), one row per stage stats row, in fixed-width columns: ΔV, burn time and TWR, then a checkbox column for each
    /// option (Guided, a plain "yes" on the first burn, which is always guided; Full burn; and the coast's Spin), then the
    /// row's button: "End here" on a planned burn, "Plan up to here" on one above the plan's end (dimmed). A stage under Min
    /// ΔV is a dimmed line. The coast is a row of its own where it falls, its Guided in the Guided column and its spin-up in
    /// the Spin column, with up and down arrows to move it through the places a coast can go and a cross to remove it; without
    /// one, "Add coast". Every plan change goes through PlanEditor.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleAscentPSGStagesMenu))]
    public class PSGStagesTableView : KodeView
    {
        readonly MechJebModuleAscentPSGStagesMenu m;

        public PSGStagesTableView(MechJebModuleAscentPSGStagesMenu m) : base(m) => this.m = m;

        protected override float MinWidth => 470;

        PlanEditor ed;
        string builtShape;
        bool spinColumn;
        float nextRead;

        // what the table's rows depend on: a change rebuilds the window
        string Shape(PlanEditor e, bool canEdit, bool edited)
        {
            var sb = new StringBuilder();
            sb.Append(canEdit).Append(edited).Append(e.Fits).Append(e.PlannedCount).Append(e.Coast?.ToString() ?? "-").Append('|');
            foreach (PlanEditor.Row r in e.Rows) sb.Append(r.VacIndex).Append((int)r.Kind).Append(',');
            return sb.ToString();
        }

        protected override void BeforeSync()
        {
            if (Time.unscaledTime < nextRead) return;
            nextRead = Time.unscaledTime + 0.5f;
            ed = m.Read();
            if (Shape(ed, m.CanEdit, m.PlanEdited) != builtShape) RebuildRequested = true;
        }

        // an edit: write it, read the plan back, and rebuild if the table's shape changed
        void Edit(Action<PlanEditor> change)
        {
            if (!m.CanEdit) return;
            change(ed);
            m.Apply(ed);
            nextRead = 0;
        }

        protected override void BuildContents(KodeWindow w)
        {
            UIObject r = w.Root;
            ed = m.Read();
            builtShape = Shape(ed, m.CanEdit, m.PlanEdited);

            Layout top = KodeWindow.Row(r);
            UIText state = KodeWindow.Label(top,
                !m.CanEdit ? (m.VacStats.Count == 0 ? "No stages yet" : "The plan is locked for the flight (the ascent is engaged, or the vessel has left the ground)")
                : m.PlanEdited ? "Plan edited here" : "The default plan: every burn guided, no coast", true);
            KodeWindow.ToneText(state, m.PlanEdited || !m.CanEdit ? Tone.Normal : Tone.Dim);
            if (m.PlanEdited && m.CanEdit)
            {
                UIButton reset = KodeWindow.Button(top, "Reset plan", () => { m.ResetPlan(); nextRead = 0; });
                Tooltips.Add(reset.gameObject, ResetTooltip);
            }

            // only while the plan can be edited, on the ground: in flight the stages already flown are gone from the stage stats,
            // so the locked plan stops mapping onto them
            if (!ed.Fits && m.CanEdit)
            {
                UIText fit = KodeWindow.Label(r, "The saved plan doesn't fit this vessel any more: pick where it ends to re-fit it.", true);
                KodeWindow.ToneText(fit, Tone.Caution);
            }

            // the table as text or Markdown: its rows top-down as shown, every row, the option
            // columns as yes or no, the buttons left out, the coast as its own line where it is drawn
            Layout copy = KodeWindow.Row(r);
            StageStatsTable.CopyButtons(copy, () => columns);
            PsgTableRows.TopDown(ed, lines);
            columns = Columns(ed);

            Layout table = KodeWindow.Panel(r);
            Layout head = KodeWindow.Row(table);
            // the Spin column is the coast's only: without a coast (the default plan) it would stand empty
            spinColumn = ed.Coast.HasValue;
            columns.Sync();
            for (int i = 0; i < columns.Columns.Count; i++)
            {
                TableColumn c = columns.Columns[i];
                if (!c.Visible) continue;
                if (c.Key == (int)Col.Action) Cell(head, "", ActionWidth);
                else Header(head, c.Header, c.Width, c.Tooltip);
            }
            KodeWindow.FlexibleSpace(head);

            // top-down: the last row in flight order first
            for (int i = ed.Rows.Count - 1; i >= 0; i--)
            {
                PlanEditor.Row row = ed.Rows[i];
                CoastAbove(w, table, row);
                StageRow(w, table, row);
                CoastBelow(w, table, row);
            }

            if (!ed.Coast.HasValue && m.CanEdit && ed.Slots.Count > 0)
                KodeWindow.Button(KodeWindow.Row(r), "Add coast", () => Edit(e => e.AddCoast()));

            BuildPlanOptions(w, r);
        }

        // the table's columns, in order: their headers, widths and meanings, and the numbers of the stage rows
        enum Col { Stage, DeltaV, Time, Twr, Guided, Full, Spin, Action }

        TableModel columns;

        // the table's lines top-down as drawn (stage rows and the coast): the model's rows, so the copies write what is drawn
        readonly List<PsgTableRow> lines = new List<PsgTableRow>();

        TableModel Columns(PlanEditor e)
        {
            var t = new TableModel(() => lines.Count, FormatCell) { Label = "PSG Stages" }
               .WithColumnState(key => key != (int)Col.Spin || spinColumn, null);
            Add(t, Col.Stage, "Stage", NameWidth, null, "The KSP stage, top-down like the staging list: the first burn is at the bottom. A stage " +
                "that burns in two parts (boosters with the core, then the core alone) has a row for each part.");
            Add(t, Col.DeltaV, "ΔV", NumberWidth, " m/s", "The burn's vacuum Δv, as the stage stats count it.");
            Add(t, Col.Time, "Time", NumberWidth, " s", "How long the burn lasts at full thrust.");
            Add(t, Col.Twr, "TWR", NumberWidth, null, "Thrust-to-weight ratio at the start of the burn, at 1 g (9.81 m/s²).");
            Add(t, Col.Guided, "Guided", OptionWidth, null, "PSG steers the burn. Off (unguided): the burn holds one fixed inertial attitude, " +
                "which PSG picks, e.g. for a spin-stabilised stage. The first burn is always guided. The coast row has its own: off, " +
                "the coast holds its attitude too.");
            Add(t, Col.Full, "Full", OptionWidth, null, "Full burn: the stage burns until it's empty, a fixed burn time, for solids or engines " +
                "that can't be shut down. Off: PSG may cut it off early to reach the orbit.");
            Add(t, Col.Spin, "Spin", OptionWidth, null, "On the coast: spin the vessel up at the end of the coast, at the spin-up rate (ω under " +
                "Plan options), for spin-stabilised upper stages. Only on a guided coast, not one during a stage.");
            TableColumn actions = Add(t, Col.Action, "", ActionWidth, null, null);
            actions.Name = "Actions"; // no header text: its description's label
            actions.Copied = false;
            return t;
        }

        static TableColumn Add(TableModel t, Col key, string header, float width, string unit, string tooltip)
        {
            TableColumn c = t.AddColumn((int)key, header, TableWidthRule.Fixed, width, unit);
            c.Tooltip = tooltip;
            c.Hideable = false;
            return c;
        }

        /// <summary>The table's model (its columns and the stage rows' cells), for a test or the agent bridge.</summary>
        public TableModel Model => columns;

        // a stage row's cells: the name (a part of a twin stage says which), its vacuum Δv, burn time and TWR at 1 g
        void FormatCell(int line, int key, CharBuffer into, ref string unit)
        {
            PsgTableRow drawn = lines[line];
            PlanEditor.Row r = ed.Rows[drawn.Row];
            // the coast's line: its text in the Stage cell, its Guided and Spin
            if (drawn.Coast)
            {
                unit = null;
                if (!(ed.Coast is { } c)) return;
                if ((Col)key == Col.Stage) into.Append(PsgTableRows.CoastText(c.Kind, r.KSPStage));
                else if ((Col)key == Col.Guided) into.Append(ed.CoastGuided ? "yes" : "no");
                else if ((Col)key == Col.Spin) into.Append(ed.CoastSpinup ? "yes" : "no");
                return;
            }
            // a stage that doesn't burn is drawn as one dim line (StageRow): for the copies, its name says why, and only a skipped
            // stage's Δv is a number
            if (r.Kind != PlanEditor.RowKind.BURN)
            {
                bool noEngine = r.Kind == PlanEditor.RowKind.NO_ENGINE;
                if ((Col)key == Col.Stage) into.Append("Stage ").AppendInt(r.KSPStage).Append(noEngine ? " (no engines)" : " (under Min ΔV: skipped)");
                else if ((Col)key == Col.DeltaV && !noEngine) into.Append(r.Stats.DeltaV, 0);
                else unit = null;
                return;
            }
            switch ((Col)key)
            {
                case Col.Stage:
                    into.Append("Stage ").AppendInt(r.KSPStage);
                    if (r.Kind == PlanEditor.RowKind.BURN && Twin(r)) into.Append(" (").Append(Part(r)).Append(')');
                    break;
                case Col.DeltaV:
                    into.Append(r.Stats.DeltaV, 0);
                    break;
                case Col.Time:
                    into.Append(r.Stats.DeltaTime, 0);
                    break;
                case Col.Twr:
                    into.Append(r.Stats.StartTWR(1), 2);
                    break;
                // the options as the copies write them (the table draws switches)
                case Col.Guided:
                    if (r.Kind == PlanEditor.RowKind.BURN && r.Planned) into.Append(r.Guided ? "yes" : "no");
                    break;
                case Col.Full:
                    if (r.Kind == PlanEditor.RowKind.BURN && r.Planned) into.Append(r.FullBurn ? "yes" : "no");
                    break;
            }
        }

        string Shown(int line, Col column) => columns.Cell(line, (int)column).ToString();

        // a stage row's line in the table
        int LineOf(PlanEditor.Row row)
        {
            int at = ed.Rows.IndexOf(row);
            for (int i = 0; i < lines.Count; i++)
                if (!lines[i].Coast && lines[i].Row == at) return i;
            return -1;
        }

        static Layout Tip(Layout row, string key)
        {
            Tooltips.Add(row.gameObject, key);
            return row;
        }

        public const string ResetTooltip = "Forget the edits: the default plan, every burn guided, with no coast.";

        const string CoastDuringSpinTooltip = "A coast during a stage can't spin up: the rest of its stage burns guided after it. " +
            "Move the coast after the stage, or before the first unguided one.";
        const string FirstBurnGuidedTooltip ="The first burn is always guided: PSG steers the ascent from the pad.";

        const string RelightNote = "An engine of the coast stage can't light again after the coast (no restart, or no ignitions left).";

        // a property grid at its own width: its label column doesn't take the row's extra width
        static KodeWindow.PropertyGrid Block(KodeWindow w, UIObject parent)
        {
            KodeWindow.PropertyGrid g = w.Properties(parent);
            g.FlexibleColumn = -1;
            g.Table.FlexibleLayout(false, false);
            return g;
        }

        // the numbers that belong with the table: which burns it keeps, the coast's bounds and ullage, the spin rate
        void BuildPlanOptions(KodeWindow w, UIObject r)
        {
            MechJebCore core = m.Core;
            MechJebModulePSGSimulation psgs = core.PSGSimulation;
            KodeWindow.Header(r, "#MechJeb_NewUI_PlanOptions"); //Plan options
            // two blocks side by side, each field next to its label: the burns and coasts on the left, ullage and spin on the right
            Layout blocks = KodeWindow.Row(r);
            blocks.ChildAlignment(TextAnchor.UpperLeft).Spacing(24);
            KodeWindow.PropertyGrid left = Block(w, blocks), right = Block(w, blocks);
            KodeWindow.FlexibleSpace(blocks);
            Tip(OptionRows.Field(left, "#MechJeb_NewUI_PsgMinDv", psgs.MinDeltaV, "m/s", 50), "#MechJeb_NewUI_PsgMinDv_tooltip"); //Min ΔV
            w.Attention(Tip(OptionRows.Field(left, "#MechJeb_NewUI_PsgMinCoast", psgs.MinCoast, "s", 50), "#MechJeb_NewUI_PsgCoast_tooltip"), //Min coast
                () => PsgAttention.CoastTimesInverted(core));
            w.Attention(Tip(OptionRows.Field(left, "#MechJeb_NewUI_PsgMaxCoast", psgs.MaxCoast, "s", 50), "#MechJeb_NewUI_PsgCoast_tooltip"), //Max coast
                () => PsgAttention.CoastTimesInverted(core));
            Tip(OptionRows.Field(right, "#MechJeb_NewUI_PsgUllageLead", core.PSGAutopilot.UllageLeadTime, "s", 50), "#MechJeb_NewUI_PsgUllageLead_tooltip"); //Ullage lead time
            Tip(OptionRows.Field(right, "ω", core.AscentSettings.SpinupAngularVelocity, "rpm", 50), "#MechJeb_NewUI_PsgSpin_tooltip");
            // the note under both blocks, across the window
            KodeWindow.PropertyGrid g = w.Properties(r);
            UIText relight = g.Note(RelightNote);
            KodeWindow.ToneText(relight, Tone.Caution);
            KodeWindow.WrapToWidth(relight);
            w.Visible(relight.transform.parent.gameObject, () => PsgAttention.CoastNoRelight(core));
        }

        // a coast flown after this burn (AFTER, or DURING it) is drawn above its row; one flown before it (BEFORE) below
        void CoastAbove(KodeWindow w, UIObject parent, PlanEditor.Row row)
        {
            if (ed.Coast is { } c && c.VacIndex == row.VacIndex && (c.Kind == PlanEditor.CoastKind.AFTER || c.Kind == PlanEditor.CoastKind.DURING))
                CoastRow(w, parent, c, row);
        }

        void CoastBelow(KodeWindow w, UIObject parent, PlanEditor.Row row)
        {
            if (ed.Coast is { } c && c.VacIndex == row.VacIndex && c.Kind == PlanEditor.CoastKind.BEFORE)
                CoastRow(w, parent, c, row);
        }

        void StageRow(KodeWindow w, UIObject parent, PlanEditor.Row row)
        {
            Layout line = KodeWindow.Row(parent);
            int burn = row.BurnIndex;

            // a dedicated coast takes the place of its engine-less row
            if (ed.Coast is { Kind: PlanEditor.CoastKind.DEDICATED } d && d.VacIndex == row.VacIndex)
            {
                UnityEngine.Object.Destroy(line.gameObject);
                CoastRow(w, parent, d, row);
                return;
            }

            // an engine-less stage is only a place for a dedicated coast: listed only when the coast is there
            if (row.Kind == PlanEditor.RowKind.NO_ENGINE)
            {
                UnityEngine.Object.Destroy(line.gameObject);
                return;
            }

            if (row.Kind != PlanEditor.RowKind.BURN)
            {
                string why = row.Kind == PlanEditor.RowKind.NO_ENGINE ? "no engines" : $"{row.Stats.DeltaV:F0} m/s, under Min ΔV: skipped";
                KodeWindow.ToneText(KodeWindow.Label(line, $"Stage {row.KSPStage}   {why}", true), Tone.Dim);
                return;
            }

            int at = LineOf(row);
            UIText name = Cell(line, Shown(at, Col.Stage), NameWidth);
            Cell(line, Shown(at, Col.DeltaV), NumberWidth);
            Cell(line, Shown(at, Col.Time), NumberWidth);
            Cell(line, Shown(at, Col.Twr), NumberWidth);

            if (!row.Planned)
            {
                Blank(line, spinColumn ? 3 : 2);
                foreach (UIText t in line.GetComponentsInChildren<UIText>()) KodeWindow.ToneText(t, Tone.Dim);
                Layout planHere = Action(line);
                if (m.CanEdit) KodeWindow.Button(planHere, "Plan up to here", () => Edit(e => e.EndAt(burn)));
                KodeWindow.FlexibleSpace(line);
                return;
            }

            // a twin stage's two rows have one KSP stage: the part tells their options apart ("Guided (stage 3, boosters)")
            string where = row.Kind == PlanEditor.RowKind.BURN && Twin(row) ? $"stage {row.KSPStage}, {Part(row)}" : $"stage {row.KSPStage}";
            // the first burn is always guided: its cell says so, with no check box to turn it off
            if (PlanEditor.CanUnguide(burn))
                Option(w, line, Col.Guided, where, () => ed.BurnRows.Count > burn && ed.BurnRows[burn].Guided, v => Edit(e => e.SetGuided(burn, v)));
            else
            {
                UIText always = Cell(line, Shown(at, Col.Guided), OptionWidth);
                KodeWindow.ToneText(always, Tone.Dim);
                Tooltips.Add(always.gameObject, FirstBurnGuidedTooltip);
            }
            Option(w, line, Col.Full, where, () => ed.BurnRows.Count > burn && ed.BurnRows[burn].FullBurn, v => Edit(e => e.SetFullBurn(burn, v)));
            if (spinColumn) Blank(line, 1);

            // the plan's last burn says so in plain text; the others can become the last
            if (burn == ed.PlannedCount - 1)
                KodeWindow.ToneText(KodeWindow.Label(Action(line), "last burn"), Tone.Dim);
            else
                KodeWindow.Button(Action(line), "End here", () => Edit(e => e.EndAt(burn)));
            KodeWindow.FlexibleSpace(line);
            KodeWindow.ToneText(name, Tone.Normal);
        }

        // empty option cells, so the next columns stay in place
        static void Blank(UIObject line, int n)
        {
            for (int i = 0; i < n; i++) Cell(line, "", OptionWidth);
        }

        // the last column: the row's buttons, left-aligned in a cell of a fixed width
        static Layout Action(UIObject line)
        {
            Layout cell = KodeWindow.Row(line);
            FixWidth(cell.transform, line, ActionWidth);
            return cell;
        }

        const float OptionWidth = 52, ActionWidth = 116;

        // a column's header: its name, dimmed, with what the column means as a tooltip
        static void Header(UIObject head, string text, float width, string tooltip)
        {
            UIText t = Cell(head, text, width);
            KodeWindow.ToneText(t, Tone.Dim);
            Tooltips.Add(t.gameObject, tooltip);
        }

        // a bare checkbox in an option column: the header and the row name it, the column's tooltip describes it (unless the row's own does)
        UnityEngine.UI.Toggle Option(KodeWindow w, UIObject line, Col col, string where, Func<bool> get, Action<bool> set, bool describe = true)
        {
            TableColumn c = columns?.ColumnOf((int)col);
            UnityEngine.UI.Toggle t = w.CheckBox(line, "", get, set, name: $"{c?.Header ?? col.ToString()} ({where})");
            if (describe && c?.Tooltip != null && w.Commits.Find(t) is CommitTarget target) target.Description = c.Tooltip;
            FixWidth(KodeWindow.RowOf(t).transform, line, OptionWidth);
            return t;
        }

        void CoastRow(KodeWindow w, UIObject parent, PlanEditor.CoastSlot c, PlanEditor.Row row)
        {
            Layout line = KodeWindow.Row(parent);
            string where = PsgTableRows.CoastText(c.Kind, row.KSPStage);
            // the description runs over the Stage to TWR cells (the same four cells as a stage row, so the next columns line up),
            // and the coast's Guided sits in the Guided column
            UIText label = Cell(line, "   " + where, NameWidth);
            label.tmpText.overflowMode = TMPro.TextOverflowModes.Overflow;
            KodeWindow.ToneText(label, Tone.Caution);
            for (int i = 0; i < 3; i++) Cell(line, "", NumberWidth);

            // shown in flight too, as the stage rows' options are: the plan is locked then, and Edit takes no change
            Option(w, line, Col.Guided, "coast", () => ed.CoastGuided, v => Edit(e => e.SetCoastGuided(v)));
            Blank(line, 1);
            // a coast during a stage can't spin up: its cell says so, with no check box
            if (ed.CanSpinup)
            {
                UnityEngine.UI.Toggle spin = Option(w, line, Col.Spin, "coast", () => ed.CoastSpinup, v => Edit(e => e.SetCoastSpinup(v)), false);
                Tooltips.Add(KodeWindow.RowOf(spin), $"Spin the vessel up at the end of the coast, in stage {row.KSPStage}, and hold the " +
                    "spin through the unguided stages after it (ω under Plan options). A spin not reached by the end of the coast is " +
                    "dropped. Turning it on makes the coast guided.");
            }
            else
            {
                UIText never = Cell(line, "no", OptionWidth);
                KodeWindow.ToneText(never, Tone.Dim);
                Tooltips.Add(never.gameObject, CoastDuringSpinTooltip);
            }

            if (!m.CanEdit)
            {
                KodeWindow.FlexibleSpace(line);
                return;
            }

            int at = ed.SlotIndex(c);
            Layout buttons = Action(line);
            // the table is top-down: up is later in the flight
            UIButton up = KodeWindow.IconButton(buttons, Sprites.Arrow(Sprites.Direction.Up), () => Edit(e => e.MoveCoast(+1)));
            up.GetComponent<UnityEngine.UI.Button>().interactable = at < ed.Slots.Count - 1;
            UIButton down = KodeWindow.IconButton(buttons, Sprites.Arrow(Sprites.Direction.Down), () => Edit(e => e.MoveCoast(-1)));
            down.GetComponent<UnityEngine.UI.Button>().interactable = at > 0;
            KodeWindow.IconButton(buttons, Sprites.Cross, () => Edit(e => e.RemoveCoast()));
            KodeWindow.FlexibleSpace(line);
        }

        const float NameWidth = 120, NumberWidth = 64;

        // a label of a fixed width, so the rows' numbers line up in columns
        static UIText Cell(UIObject parent, string text, float width)
        {
            UIText t = KodeWindow.Label(parent, text);
            FixWidth(t.transform, parent, width);
            return t;
        }

        // the width goes on the element's ancestor that is the row's own child: the one the row's layout sizes
        static void FixWidth(Transform t, UIObject parent, float width)
        {
            Transform cell = t;
            while (cell.parent != null && cell.parent != parent.transform) cell = cell.parent;
            var le = cell.GetComponent<UnityEngine.UI.LayoutElement>() ?? cell.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            le.minWidth = le.preferredWidth = width;
            le.flexibleWidth = 0;
        }

        // a KSP stage with two burn rows (boosters, then the core alone): the rows say which part they are
        bool Twin(PlanEditor.Row row)
        {
            int n = 0;
            foreach (PlanEditor.Row x in ed.BurnRows)
                if (x.KSPStage == row.KSPStage) n++;
            return n > 1;
        }

        string Part(PlanEditor.Row row)
        {
            int k = 0;
            foreach (PlanEditor.Row x in ed.BurnRows)
            {
                if (x.KSPStage != row.KSPStage) continue;
                k++;
                if (x == row) break;
            }

            return k == 1 ? "first part" : "second part";
        }
    }
}
