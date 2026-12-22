using System;
using System.Collections.Generic;
using System.Text;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using MechJebLib.PSG;
using UnityEngine;
using Tone = KodeKit.KodeWindow.Tone;

namespace MuMech.UI
{
    /// <summary>
    /// The PSG Stages window, mockup A: the stage table. The vessel's stages top-down like KSP's staging list (the first burn at
    /// the bottom), one row per stage stats row, in fixed-width columns: ΔV, burn time and TWR, then a checkbox column for each
    /// option (Guided, a plain "yes" on the first burn, which is always guided; Full burn; the coast's Spin; and, while Min
    /// altitude under Plan options is on, Min alt: the stages held above it, always up to the end of the flight), then the
    /// row's button: "End here" on a planned burn, "Plan up to here" on one above the plan's end (dimmed). A stage under Min
    /// ΔV is a dimmed line. The coast is a row of its own where it falls, its Guided in the Guided column and its spin-up in
    /// the Spin column, with up and down arrows to move it through the places a coast can go and a cross to remove it; without
    /// one, "Add coast". Every plan change goes through PlanEditor.
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleAscentPSGStagesMenu), Headless = true)]
    public class PSGStagesTableView : KodeView
    {
        readonly MechJebModuleAscentPSGStagesMenu m;

        public PSGStagesTableView(MechJebModuleAscentPSGStagesMenu m) : base(m) => this.m = m;

        protected override float MinWidth => 470;

        PlanEditor ed;
        string builtShape;
        bool spinColumn, minAltColumn;
        float nextRead;

        // what the table's rows depend on: a change rebuilds the window
        string Shape(PlanEditor e, bool canEdit, bool edited)
        {
            var sb = new StringBuilder();
            sb.Append(canEdit).Append(edited).Append(e.Fits).Append(e.PlannedCount).Append(e.Coast?.ToString() ?? "-").Append(e.HoldsMinRadius).Append('|');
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
            IPart r = w.RootPart;
            ed = m.Read();
            builtShape = Shape(ed, m.CanEdit, m.PlanEdited);

            IPart top = KodeWindow.Row(r);
            IPart state = KodeWindow.Label(top,
                !m.CanEdit ? (m.VacStats.Count == 0 ? "#MechJeb_NewUI_PsgNoStages" : "#MechJeb_NewUI_PsgPlanLocked") //No stages yet / The plan is locked…
                : m.PlanEdited ? "#MechJeb_NewUI_PsgPlanEdited" : "#MechJeb_NewUI_PsgPlanDefault", true); //Plan edited here / The default plan…
            KodeWindow.ToneText(state, m.PlanEdited || !m.CanEdit ? Tone.Normal : Tone.Dim);
            if (m.PlanEdited && m.CanEdit)
                KodeWindow.Button(top, "#MechJeb_NewUI_PsgResetPlan", () => { m.ResetPlan(); nextRead = 0; }); //Reset plan

            // only while the plan can be edited, on the ground: in flight the stages already flown are gone from the stage stats,
            // so the locked plan stops mapping onto them
            if (!ed.Fits && m.CanEdit)
            {
                IPart fit = KodeWindow.Label(r, "#MechJeb_NewUI_PsgPlanDoesntFit", true); //The saved plan doesn't fit this vessel any more…
                KodeWindow.ToneText(fit, Tone.Caution);
            }

            // the table as text or Markdown: its rows top-down as shown, every row, the option
            // columns as yes or no, the buttons left out, the coast as its own line where it is drawn
            IPart copy = KodeWindow.Row(r);
            StageStatsTable.CopyButtons(copy, () => columns);
            PsgTableRows.TopDown(ed, lines);
            columns = Columns(ed);

            IPart table = KodeWindow.Panel(r);
            IPart head = KodeWindow.Row(table);
            // the Spin column is the coast's only: without a coast (the default plan) it would stand empty
            spinColumn = ed.Coast.HasValue;
            // and Min alt only stands while something is held above it
            minAltColumn = ed.HoldsMinRadius;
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
                KodeWindow.Button(KodeWindow.Row(r), "#MechJeb_NewUI_PsgAddCoast", () => Edit(e => e.AddCoast())); //Add coast

            BuildPlanOptions(w, r);
        }

        // the table's columns, in order: their headers, widths and meanings, and the numbers of the stage rows
        enum Col { Stage, DeltaV, Time, Twr, Guided, Full, Spin, MinAlt, Action }

        TableModel columns;

        // the table's lines top-down as drawn (stage rows and the coast): the model's rows, so the copies write what is drawn
        readonly List<PsgTableRow> lines = new List<PsgTableRow>();

        TableModel Columns(PlanEditor e)
        {
            var t = new TableModel(() => lines.Count, FormatCell) { Label = "PSG Stages" }
               .WithColumnState(key => key == (int)Col.Spin ? spinColumn : key != (int)Col.MinAlt || minAltColumn, null);
            Add(t, Col.Stage, L("#MechJeb_NewUI_PsgColStage"), NameWidth, null, L("#MechJeb_NewUI_PsgColStage_tooltip")); //Stage
            Add(t, Col.DeltaV, "ΔV", NumberWidth, " m/s", L("#MechJeb_NewUI_PsgColDv_tooltip"));
            Add(t, Col.Time, L("#MechJeb_NewUI_PsgColTime"), NumberWidth, " s", L("#MechJeb_NewUI_PsgColTime_tooltip")); //Time
            Add(t, Col.Twr, "TWR", NumberWidth, null, L("#MechJeb_NewUI_PsgColTwr_tooltip"));
            Add(t, Col.Guided, L("#MechJeb_NewUI_PsgColGuided"), OptionWidth, null, L("#MechJeb_NewUI_PsgColGuided_tooltip")); //Guided
            Add(t, Col.Full, L("#MechJeb_NewUI_PsgColFull"), OptionWidth, null, L("#MechJeb_NewUI_PsgColFull_tooltip")); //Full
            Add(t, Col.Spin, L("#MechJeb_NewUI_PsgColSpin"), OptionWidth, null, L("#MechJeb_NewUI_PsgColSpin_tooltip")); //Spin
            Add(t, Col.MinAlt, L("#MechJeb_NewUI_PsgColMinAlt"), OptionWidth, null, L("#MechJeb_NewUI_PsgColMinAlt_tooltip")); //Min alt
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
            // the coast's line: its text in the Stage cell, its Guided, Spin and Min alt
            if (drawn.Coast)
            {
                unit = null;
                if (!(ed.Coast is { } c)) return;
                if ((Col)key == Col.Stage) into.Append(L(PsgTableRows.CoastKey(c.Kind), r.KSPStage));
                else if ((Col)key == Col.Guided) into.Append(YesNo(ed.CoastGuided));
                else if ((Col)key == Col.Spin) into.Append(YesNo(ed.CoastSpinup));
                else if ((Col)key == Col.MinAlt) into.Append(YesNo(ed.CoastHasMinRadius));
                return;
            }
            // a stage that doesn't burn is drawn as one dim line (StageRow): for the copies, its name says why, and only a skipped
            // stage's Δv is a number
            if (r.Kind != PlanEditor.RowKind.BURN)
            {
                bool noEngine = r.Kind == PlanEditor.RowKind.NO_ENGINE;
                if ((Col)key == Col.Stage)
                    into.Append(L(noEngine ? "#MechJeb_NewUI_PsgStageNoEngines" : "#MechJeb_NewUI_PsgStageSkipped", r.KSPStage)); //Stage <<1>> (no engines) / (under Min ΔV: skipped)
                else if ((Col)key == Col.DeltaV && !noEngine) into.Append(r.Stats.DeltaV, 0);
                else unit = null;
                return;
            }
            switch ((Col)key)
            {
                case Col.Stage:
                    into.Append(r.Kind == PlanEditor.RowKind.BURN && Twin(r)
                        ? L(FirstPart(r) ? "#MechJeb_NewUI_PsgStageFirstPart" : "#MechJeb_NewUI_PsgStageSecondPart", r.KSPStage) //Stage <<1>> (first part)
                        : L("#MechJeb_NewUI_PsgStage", r.KSPStage)); //Stage <<1>>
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
                    if (r.Kind == PlanEditor.RowKind.BURN && r.Planned) into.Append(YesNo(r.Guided));
                    break;
                case Col.Full:
                    if (r.Kind == PlanEditor.RowKind.BURN && r.Planned) into.Append(YesNo(r.FullBurn));
                    break;
                case Col.MinAlt:
                    if (r.Kind == PlanEditor.RowKind.BURN && r.Planned) into.Append(YesNo(r.HasMinRadius));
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

        static IPart Tip(IPart row, string key)
        {
            KodeWindow.Tooltip(row, key);
            return row;
        }

        static string L(string key) => Localizer.Format(key);
        static string L(string key, int n) => Localizer.Format(key, n.ToString());

        static string YesNo(bool b) => L(b ? "#MechJeb_NewUI_PsgYes" : "#MechJeb_NewUI_PsgNo"); //yes / no

        // a property grid at its own width: its label column doesn't take the row's extra width
        static KodeWindow.PropertyGrid Block(KodeWindow w, IPart parent)
        {
            KodeWindow.PropertyGrid g = w.Properties(parent);
            g.FlexibleColumn = -1;
            if (!KodeWindow.InHeadless(parent)) g.Table.FlexibleLayout(false, false);
            return g;
        }

        // the numbers that belong with the table: which burns it keeps, the coast's bounds and ullage, the spin rate
        void BuildPlanOptions(KodeWindow w, IPart r)
        {
            MechJebCore core = m.Core;
            MechJebModulePSGSimulation psgs = core.PSGSimulation;
            KodeWindow.Header(r, "#MechJeb_NewUI_PlanOptions"); //Plan options
            // two blocks side by side, each field next to its label: the burns and coasts on the left, ullage and spin on the right
            IPart blocks = KodeWindow.Row(r);
            if (!KodeWindow.InHeadless(blocks)) KodeWindow.ObjectOf(blocks).GetComponent<Layout>().ChildAlignment(TextAnchor.UpperLeft).Spacing(24);
            KodeWindow.PropertyGrid left = Block(w, blocks), right = Block(w, blocks);
            KodeWindow.FlexibleSpace(blocks);
            Tip(OptionRows.Field(left, "#MechJeb_NewUI_PsgMinDv", psgs.MinDeltaV, "m/s", 50), "#MechJeb_NewUI_PsgMinDv_tooltip"); //Min ΔV
            IPart minCoast = Tip(OptionRows.Field(left, "#MechJeb_NewUI_PsgMinCoast", psgs.MinCoast, "s", 50), "#MechJeb_NewUI_PsgCoast_tooltip"); //Min coast
            w.Attention(minCoast, () => PsgAttention.CoastTimesInverted(core));
            IPart maxCoast = Tip(OptionRows.Field(left, "#MechJeb_NewUI_PsgMaxCoast", psgs.MaxCoast, "s", 50), "#MechJeb_NewUI_PsgCoast_tooltip"); //Max coast
            w.Attention(maxCoast, () => PsgAttention.CoastTimesInverted(core));
            Tip(OptionRows.Field(right, "#MechJeb_NewUI_PsgUllageLead", core.PSGAutopilot.UllageLeadTime, "s", 50), "#MechJeb_NewUI_PsgUllageLead_tooltip"); //Ullage lead time
            Tip(OptionRows.Field(right, "ω", core.AscentSettings.SpinupAngularVelocity, "rpm", 50), "#MechJeb_NewUI_PsgSpin_tooltip");
            MinAltitudeRow(w, r, psgs);
            // the notes under both blocks, across the window
            KodeWindow.PropertyGrid g = w.Properties(r);
            IPart unreachable = g.NotePart("#MechJeb_NewUI_PsgMinAltOverTarget"); //The target orbit is under the minimum altitude…
            KodeWindow.ToneText(unreachable, Tone.Caution);
            KodeWindow.WrapToWidth(unreachable);
            // the note's row, which holds the note across the grid
            w.Visible(g.LastRow, () => psgs.MinAltitudeOverTarget);
            IPart relight = g.NotePart("#MechJeb_NewUI_PsgRelightNote"); //An engine of the coast stage can't light again…
            KodeWindow.ToneText(relight, Tone.Caution);
            KodeWindow.WrapToWidth(relight);
            w.Visible(g.LastRow, () => PsgAttention.CoastNoRelight(core));
        }

        // [switch] Min altitude [alt] km [above the atmosphere] = alt over the surface: which stages it holds is the Min alt column
        void MinAltitudeRow(KodeWindow w, IPart r, MechJebModulePSGSimulation psgs)
        {
            KodeWindow.PropertyGrid g = Block(w, r);
            IPart row = Tip(OptionRows.Switch(g, "#MechJeb_NewUI_PsgMinAlt", () => ed.HoldsMinRadius, v => Edit(e => e.HoldMinRadius(v)), //Min altitude
                psgs.MinAltitude, "km", 50), "#MechJeb_NewUI_PsgMinAlt_tooltip");
            w.Attention(row, () => psgs.MinAltitudeOverTarget);

            // what it is over: a choice where there is an atmosphere, and the height that makes over the surface
            IPart over = KodeWindow.Row(row);
            string[] names = null;
            // in a row of its own, which is what hides: the drop-down shows and hides its own button and arrows
            IPart choice = KodeWindow.Row(over);
            w.Combo(choice, () => psgs.MinAltitudeOverSurface ? 1 : 0, i => psgs.SetMinAltitudeOverSurface(i == 1),
                () => names ??= new[] { L("#MechJeb_NewUI_PsgAboveAtmosphere"), L("#MechJeb_NewUI_PsgAboveSurface") }, //above the atmosphere, above the surface
                out _, "#MechJeb_NewUI_Label_MinAltOver"); //Min altitude is above
            w.OnRelocalize(() => names = null);
            w.Visible(choice, () => psgs.HasAtmosphere);
            IPart surface = KodeWindow.Label(over, "#MechJeb_NewUI_PsgAboveSurface"); //above the surface
            w.Visible(surface, () => !psgs.HasAtmosphere);
            IPart asl = w.BoundLabel(over, "= 0000.0 km", Memo.Of(() => psgs.MinAltitudeASL, a => $"= {a / 1000:0.#} km"));
            KodeWindow.ToneText(asl, Tone.Dim);
            w.Visible(asl, () => psgs.HasAtmosphere && !psgs.MinAltitudeOverSurface);

            // the locked plan keeps the altitude it was locked with, and a single burn has nothing to hold: the group turns the row's
            // controls off, and they fade themselves (its tooltip still shows); a headless row refuses input
            if (KodeWindow.InHeadless(row))
            {
                w.EnableWhen(row, () => m.CanSetMinAltitude(ed));
                return;
            }
            GameObject rowObject = KodeWindow.ObjectOf(row);
            CanvasGroup group = rowObject.GetComponent<CanvasGroup>() ?? rowObject.AddComponent<CanvasGroup>();
            w.AddSync(() =>
            {
                bool on = m.CanSetMinAltitude(ed);
                if (group.interactable != on) group.interactable = on;
            });
        }

        // a coast flown after this burn (AFTER, or DURING it) is drawn above its row; one flown before it (BEFORE) below
        void CoastAbove(KodeWindow w, IPart parent, PlanEditor.Row row)
        {
            if (ed.Coast is { } c && c.VacIndex == row.VacIndex && (c.Kind == PlanEditor.CoastKind.AFTER || c.Kind == PlanEditor.CoastKind.DURING))
                CoastRow(w, parent, c, row);
        }

        void CoastBelow(KodeWindow w, IPart parent, PlanEditor.Row row)
        {
            if (ed.Coast is { } c && c.VacIndex == row.VacIndex && c.Kind == PlanEditor.CoastKind.BEFORE)
                CoastRow(w, parent, c, row);
        }

        void StageRow(KodeWindow w, IPart parent, PlanEditor.Row row)
        {
            int burn = row.BurnIndex;

            // a dedicated coast takes the place of its engine-less row
            if (ed.Coast is { Kind: PlanEditor.CoastKind.DEDICATED } d && d.VacIndex == row.VacIndex)
            {
                CoastRow(w, parent, d, row);
                return;
            }

            // an engine-less stage is only a place for a dedicated coast: listed only when the coast is there
            if (row.Kind == PlanEditor.RowKind.NO_ENGINE) return;

            IPart line = KodeWindow.Row(parent);

            if (row.Kind != PlanEditor.RowKind.BURN)
            {
                string text = row.Kind == PlanEditor.RowKind.NO_ENGINE
                    ? L("#MechJeb_NewUI_PsgStageNoEngines", row.KSPStage) //Stage <<1>> (no engines)
                    : L("#MechJeb_NewUI_PsgStage", row.KSPStage) + "   " + // the gap in code: the cfg loader collapses spaces
                      Localizer.Format("#MechJeb_NewUI_PsgStageSkippedDv", row.Stats.DeltaV.ToString("F0")); //<<1>> m/s, under Min ΔV: skipped
                KodeWindow.ToneText(KodeWindow.Label(line, text, true), Tone.Dim);
                return;
            }

            int at = LineOf(row);
            IPart name = Cell(line, Shown(at, Col.Stage), NameWidth);
            Cell(line, Shown(at, Col.DeltaV), NumberWidth);
            Cell(line, Shown(at, Col.Time), NumberWidth);
            Cell(line, Shown(at, Col.Twr), NumberWidth);

            if (!row.Planned)
            {
                Blank(line, 2 + (spinColumn ? 1 : 0) + (minAltColumn ? 1 : 0));
                if (!KodeWindow.InHeadless(line))
                    foreach (UIText t in KodeWindow.ObjectOf(line).GetComponentsInChildren<UIText>()) KodeWindow.ToneText(t, Tone.Dim);
                IPart planHere = Action(line);
                if (m.CanEdit) KodeWindow.Button(planHere, "#MechJeb_NewUI_PsgPlanUpToHere", () => Edit(e => e.EndAt(burn))); //Plan up to here
                KodeWindow.FlexibleSpace(line);
                return;
            }

            // a twin stage's two rows have one KSP stage: the part tells their options apart ("Guided (stage 3, first part)"); in
            // English in every language, as an agent's name for the control
            string where = row.Kind == PlanEditor.RowKind.BURN && Twin(row)
                ? $"stage {row.KSPStage}, {(FirstPart(row) ? "first part" : "second part")}"
                : $"stage {row.KSPStage}";
            // the first burn is always guided: its cell says so, with no check box to turn it off
            if (PlanEditor.CanUnguide(burn))
                Option(w, line, Col.Guided, where, () => ed.BurnRows.Count > burn && ed.BurnRows[burn].Guided, v => Edit(e => e.SetGuided(burn, v)));
            else
            {
                IPart always = Cell(line, Shown(at, Col.Guided), OptionWidth);
                KodeWindow.ToneText(always, Tone.Dim);
                KodeWindow.Tooltip(always, "#MechJeb_NewUI_PsgFirstBurnGuided_tooltip"); //The first burn is always guided…
            }
            Option(w, line, Col.Full, where, () => ed.BurnRows.Count > burn && ed.BurnRows[burn].FullBurn, v => Edit(e => e.SetFullBurn(burn, v)));
            if (spinColumn) Blank(line, 1);
            if (minAltColumn && PlanEditor.CanHaveMinRadius(burn))
                Option(w, line, Col.MinAlt, where, () => ed.BurnRows.Count > burn && ed.BurnRows[burn].HasMinRadius, v => Edit(e => e.SetMinRadius(burn, v)));
            else if (minAltColumn)
            {
                // the first burn starts on the pad: no check box. In flight the first one left can be held, and its cell says so
                IPart first = Cell(line, Shown(at, Col.MinAlt), OptionWidth);
                KodeWindow.ToneText(first, Tone.Dim);
                if (m.CanEdit) KodeWindow.Tooltip(first, "#MechJeb_NewUI_PsgFirstBurnMinAlt_tooltip"); //The first burn starts on the ground…
            }

            // the plan's last burn says so in plain text; the others can become the last
            if (burn == ed.PlannedCount - 1)
                KodeWindow.ToneText(KodeWindow.Label(Action(line), "#MechJeb_NewUI_PsgLastBurn"), Tone.Dim); //last burn
            else
                KodeWindow.Button(Action(line), "#MechJeb_NewUI_PsgEndHere", () => Edit(e => e.EndAt(burn))); //End here
            KodeWindow.FlexibleSpace(line);
            KodeWindow.ToneText(name, Tone.Normal);
        }

        // empty option cells, so the next columns stay in place
        static void Blank(IPart line, int n)
        {
            for (int i = 0; i < n; i++) Cell(line, "", OptionWidth);
        }

        // the last column: the row's buttons, left-aligned in a cell of a fixed width
        static IPart Action(IPart line)
        {
            IPart cell = KodeWindow.Row(line);
            FixWidth(cell, line, ActionWidth);
            return cell;
        }

        const float OptionWidth = 52, ActionWidth = 116;

        // a column's header: its name, dimmed, with what the column means as a tooltip
        static void Header(IPart head, string text, float width, string tooltip)
        {
            IPart t = Cell(head, text, width);
            KodeWindow.ToneText(t, Tone.Dim);
            KodeWindow.Tooltip(t, tooltip);
        }

        // a bare checkbox in an option column: the header and the row name it, the column's tooltip describes it (unless the row's own does)
        IPart Option(KodeWindow w, IPart line, Col col, string where, Func<bool> get, Action<bool> set, bool describe = true)
        {
            TableColumn c = columns?.ColumnOf((int)col);
            // named by the column's English name (Guided, Full, Spin): an agent's name is the same in every language
            IPart box = w.CheckBox(line, "", get, set, name: $"{col} ({where})");
            // the check box's commit target, which the column describes: a headless node's, or found from the drawn toggle (the part is its row)
            CommitTarget target = KodeWindow.InHeadless(box) ? box.Node.Target
                : w.Commits.Find(KodeWindow.ObjectOf(box).GetComponentInChildren<UnityEngine.UI.Toggle>(true));
            if (describe && c?.Tooltip != null && target != null) target.Description = c.Tooltip;
            FixWidth(box, line, OptionWidth);
            return box;
        }

        void CoastRow(KodeWindow w, IPart parent, PlanEditor.CoastSlot c, PlanEditor.Row row)
        {
            IPart line = KodeWindow.Row(parent);
            string where = L(PsgTableRows.CoastKey(c.Kind), row.KSPStage);
            // the description runs over the Stage to TWR cells (the same four cells as a stage row, so the next columns line up),
            // and the coast's Guided sits in the Guided column
            IPart label = Cell(line, "   " + where, NameWidth);
            if (!KodeWindow.InHeadless(label)) KodeWindow.TextOf(label).overflowMode = TMPro.TextOverflowModes.Overflow;
            KodeWindow.ToneText(label, Tone.Caution);
            for (int i = 0; i < 3; i++) Cell(line, "", NumberWidth);

            // shown in flight too, as the stage rows' options are: the plan is locked then, and Edit takes no change
            Option(w, line, Col.Guided, "coast", () => ed.CoastGuided, v => Edit(e => e.SetCoastGuided(v)));
            Blank(line, 1);
            // a coast during a stage can't spin up: its cell says so, with no check box
            if (ed.CanSpinup)
            {
                IPart spin = Option(w, line, Col.Spin, "coast", () => ed.CoastSpinup, v => Edit(e => e.SetCoastSpinup(v)), false);
                int stage = row.KSPStage;
                KodeWindow.Tooltip(spin, () => L("#MechJeb_NewUI_PsgCoastSpin_tooltip", stage)); //Spin the vessel up at the end of the coast, in stage <<1>>…
            }
            else
            {
                IPart never = Cell(line, "#MechJeb_NewUI_PsgNo", OptionWidth); //no
                KodeWindow.ToneText(never, Tone.Dim);
                KodeWindow.Tooltip(never, "#MechJeb_NewUI_PsgCoastDuringSpin_tooltip"); //A coast during a stage can't spin up…
            }

            if (minAltColumn)
            {
                // a coast during a stage has the rest of the stage's burn with it, which has no row of its own: its tooltip says so
                bool during = c.Kind == PlanEditor.CoastKind.DURING;
                IPart minAlt = Option(w, line, Col.MinAlt, "coast", () => ed.CoastHasMinRadius, v => Edit(e => e.SetCoastMinRadius(v)), !during);
                int split = row.KSPStage;
                if (during)
                    KodeWindow.Tooltip(minAlt, () => L("#MechJeb_NewUI_PsgCoastDuringMinAlt_tooltip", split)); //Hold the coast, the rest of stage <<1>>'s burn after it…
            }

            if (!m.CanEdit)
            {
                KodeWindow.FlexibleSpace(line);
                return;
            }

            int at = ed.SlotIndex(c);
            IPart buttons = Action(line);
            if (KodeWindow.InHeadless(buttons))
            {
                // the arrow and cross icons are a look: named buttons, off where the coast can't move
                IPart moveUp = KodeWindow.Button(buttons, "#MechJeb_NewUI_WpUp", () => Edit(e => e.MoveCoast(+1))); //Up
                moveUp.Node.EnableWhen(() => at < ed.Slots.Count - 1);
                IPart moveDown = KodeWindow.Button(buttons, "#MechJeb_NewUI_WpDown", () => Edit(e => e.MoveCoast(-1))); //Down
                moveDown.Node.EnableWhen(() => at > 0);
                KodeWindow.Button(buttons, "#MechJeb_NewUI_WpRemove", () => Edit(e => e.RemoveCoast())); //Remove
                return;
            }
            // the table is top-down: up is later in the flight
            IPart up = KodeWindow.IconButton(buttons, Sprites.Arrow(Sprites.Direction.Up), () => Edit(e => e.MoveCoast(+1)));
            KodeWindow.ObjectOf(up).GetComponent<UnityEngine.UI.Button>().interactable = at < ed.Slots.Count - 1;
            IPart down = KodeWindow.IconButton(buttons, Sprites.Arrow(Sprites.Direction.Down), () => Edit(e => e.MoveCoast(-1)));
            KodeWindow.ObjectOf(down).GetComponent<UnityEngine.UI.Button>().interactable = at > 0;
            KodeWindow.IconButton(buttons, Sprites.Cross, () => Edit(e => e.RemoveCoast()));
            KodeWindow.FlexibleSpace(line);
        }

        const float NameWidth = 120, NumberWidth = 64;

        // a label of a fixed width, so the rows' numbers line up in columns
        static IPart Cell(IPart parent, string text, float width)
        {
            IPart t = KodeWindow.Label(parent, text);
            FixWidth(t, parent, width);
            return t;
        }

        // the width goes on the element's ancestor that is the row's own child: the one the row's layout sizes; a look only
        static void FixWidth(IPart element, IPart parent, float width)
        {
            if (KodeWindow.InHeadless(element)) return;
            Transform cell = KodeWindow.ObjectOf(element).transform;
            while (cell.parent != null && cell.parent != KodeWindow.UI(parent).transform) cell = cell.parent;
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

        // the first of a twin stage's two burn rows
        bool FirstPart(PlanEditor.Row row)
        {
            int k = 0;
            foreach (PlanEditor.Row x in ed.BurnRows)
            {
                if (x.KSPStage != row.KSPStage) continue;
                k++;
                if (x == row) break;
            }

            return k == 1;
        }
    }
}
