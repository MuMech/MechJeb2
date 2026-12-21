using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using UnityEngine;
using UnityEngine.UI;
using Row = MuMech.MechJebModuleGimbalAlignment.EngineRow;
using State = MuMech.MechJebModuleGimbalAlignment.EngineState;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleGimbalAlignment ("Gimbal Alignment"), in the editor: one stage at a time, the pitch and yaw torque it keeps, a
    /// top-down map of its engines (each nozzle, its gimbal's square, pitch and yaw dashed) beside their list with an include check
    /// box each, and Align. Align and the check boxes are commits the title bar's undo takes back: Align's undo puts the engines'
    /// rotations back (the module's snapshot).
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleGimbalAlignment))]
    public class GimbalAlignmentView : KodeView
    {
        const float MapSize = 220;

        readonly MechJebModuleGimbalAlignment window;

        public GimbalAlignmentView(MechJebModuleGimbalAlignment window) : base(window) => this.window = window;

        protected override float MinWidth => 520;

        // view state: the stages the tabs were built for, the one shown, and its engines
        int[] builtStages = new int[0];
        int shownTab;
        readonly List<Row> shown = new List<Row>();
        int shownVersion = -1, shownForTab = -1;

        // the craft the window's undo history is of (the module's CraftVersion); kept through rebuilds
        int craftSeen = int.MinValue;

        string alignedWord, excludedWord, canted, surface, attached, notModelled;
        readonly Dictionary<int, string> stageNames = new Dictionary<int, string>();
        readonly Dictionary<int, string> alignLabels = new Dictionary<int, string>();

        sealed class RowUi
        {
            public GameObject Root;
            public TMPro.TMP_Text Name;
            public CharText Value;
            public Row Shown;
        }

        readonly List<RowUi> rows = new List<RowUi>();

        string StageName(int stage)
        {
            if (!stageNames.TryGetValue(stage, out string name))
                stageNames[stage] = name = Localizer.Format("#MechJeb_NewUI_GimbalAlign_Stage", stage);
            return name;
        }

        string AlignLabel(int n)
        {
            if (!alignLabels.TryGetValue(n, out string s))
                alignLabels[n] = s = Localizer.Format("#MechJeb_NewUI_GimbalAlign_AlignN", n);
            return s;
        }

        int ShownStage => shownTab < builtStages.Length ? builtStages[shownTab] : -1;

        bool StagesChanged()
        {
            if (window.Stages.Count != builtStages.Length) return true;
            for (int i = 0; i < builtStages.Length; i++)
                if (window.Stages[i].Stage != builtStages[i]) return true;
            return false;
        }

        static KodeWindow.Tone ToneOf(State s) =>
            s == State.Aligned ? KodeWindow.Tone.Good : s == State.Turned ? KodeWindow.Tone.Warn : KodeWindow.Tone.Dim;

        // Align's undo: the engines' rotations, through the module
        sealed class RotationsState : IUndoState
        {
            readonly MechJebModuleGimbalAlignment module;
            public RotationsState(MechJebModuleGimbalAlignment module) => this.module = module;
            public object Take() => module.TakeRotations();
            public bool Restore(object state) => module.RestoreRotations(state);
        }

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = KodeWindow.PartOf(w.Root);
            stageNames.Clear();
            alignLabels.Clear();
            rows.Clear();
            shownVersion = shownForTab = -1;
            alignedWord = Localizer.Format("#MechJeb_NewUI_GimbalAlign_Aligned");
            excludedWord = Localizer.Format("#MechJeb_NewUI_GimbalAlign_Excluded");
            canted = Localizer.Format("#MechJeb_NewUI_GimbalAlign_Canted");
            surface = Localizer.Format("#MechJeb_NewUI_GimbalAlign_Surface");
            attached = Localizer.Format("#MechJeb_NewUI_GimbalAlign_PartsAttached");
            notModelled = Localizer.Format("#MechJeb_NewUI_GimbalAlign_NotModelled");

            window.Refresh(true);
            builtStages = new int[window.Stages.Count];
            var tabNames = new string[window.Stages.Count];
            for (int i = 0; i < builtStages.Length; i++)
            {
                builtStages[i] = window.Stages[i].Stage;
                tabNames[i] = StageName(builtStages[i]);
            }

            if (shownTab >= builtStages.Length) shownTab = 0;

            KodeWindow.Tooltip(KodeWindow.Paragraph(r, "#MechJeb_NewUI_GimbalAlign_Short"), "#MechJeb_NewUI_GimbalAlign_Help");

            IPart none = KodeWindow.Label(r, "#MechJeb_NewUI_GimbalAlign_None", true);
            w.Visible(none, () => window.Stages.Count == 0);

            if (builtStages.Length > 1)
            {
                // which stage is shown is view state: no undo step. A stage with an engine left to align is in the warn tone
                IPart tabs = w.Segmented(r, tabNames, () => shownTab, i => shownTab = i, ChoiceStyle.Tabs,
                    i => i < builtStages.Length && window.TurnedCount(builtStages[i]) > 0, "#MechJeb_NewUI_GimbalAlign_Stages");
                CommitTarget tabTarget = w.Commits.Find(KodeWindow.UI(tabs));
                if (tabTarget != null) tabTarget.Undoable = false;
            }
            else if (builtStages.Length == 1)
            {
                KodeWindow.Label(r, tabNames[0], true);
            }

            if (builtStages.Length > 0)
            {
                var torque = new GaugeModel(() => window.FractionOf(ShownStage), () => 0, () => 1, null, null, () => 1,
                    (b, v) => b.Append(v * 100, 0).Append(" %"));
                w.Meter(r, "#MechJeb_NewUI_GimbalAlign_Torque", torque, "100 %");
            }

            IPart body = KodeWindow.Row(r);
            KodeWindow.ObjectOf(body).GetComponent<Layout>().ChildAlignment(TextAnchor.UpperLeft);
            w.Visible(body, () => builtStages.Length > 0);

            // the map: the shown stage seen from the nose, pitch across and yaw up
            RectTransform surfaceRect = Graphs.Surface(KodeWindow.UI(body), MapSize, MapSize, "GimbalMap");
            ShapeGraphic map = ShapeGraphic.In(surfaceRect);

            // the list
            IPart list = KodeWindow.Panel(body);
            GameObject listObject = KodeWindow.ObjectOf(list);
            KodeWindow.Label(list, "#MechJeb_NewUI_GimbalAlign_Engines", true);

            CommitTarget<int> alignTarget = w.Target("GimbalAlign", () => window.TurnedCount(ShownStage), _ => { }, "#MechJeb_NewUI_GimbalAlign_Align");
            alignTarget.State = new RotationsState(window);
            // the window's undo on labelled buttons beside Align, rather than the title bar's small icons
            w.Undo.Recording = true;
            KodeWindow.ActionBarRow bar = KodeWindow.ActionBar(list, w);
            UIButton undo = bar.Normal("#MechJeb_NewUI_GimbalAlign_Undo", () => w.UndoOrRedo(false));
            KodeWindow.Tooltip(KodeWindow.PartOf(undo), "#MechJeb_NewUI_Undo_tooltip");
            GuidanceUi.Enable(w, undo, () => w.Undo.CanUndo());
            UIButton redo = bar.Normal("#MechJeb_NewUI_GimbalAlign_Redo", () => w.UndoOrRedo(true));
            KodeWindow.Tooltip(KodeWindow.PartOf(redo), "#MechJeb_NewUI_Redo_tooltip");
            GuidanceUi.Enable(w, redo, () => w.Undo.CanRedo());
            UIButton align = bar.Primary(AlignLabel(0), () => alignTarget.Apply(0, _ =>
            {
                int n = window.AlignAll(ShownStage);
                Toasts.Show(Localizer.Format("#MechJeb_NewUI_GimbalAlign_Done", n), ToastSeverity.Success);
            }, KodeWindow.Pointer));
            KodeWindow.Tooltip(KodeWindow.PartOf(align), "#MechJeb_NewUI_GimbalAlign_Align_tooltip");
            GuidanceUi.Enable(w, align, () => window.TurnedCount(ShownStage) > 0);
            Transform barRow = align.transform.parent.parent;
            int alignShown = -1;

            IPart legend = KodeWindow.Paragraph(r, "#MechJeb_NewUI_GimbalAlign_Legend");
            w.Visible(legend, () => builtStages.Length > 0);

            w.AddSync(() =>
            {
                window.Refresh();
                // another craft: its undo history is of parts that are gone
                if (window.CraftVersion != craftSeen)
                {
                    craftSeen = window.CraftVersion;
                    w.Undo.Clear();
                }

                if (StagesChanged())
                {
                    RebuildRequested = true;
                    return;
                }

                int turned = window.TurnedCount(ShownStage);
                if (turned != alignShown)
                {
                    alignShown = turned;
                    align.Text(AlignLabel(turned));
                }

                if (window.Version == shownVersion && shownTab == shownForTab) return;
                if (!listObject.activeInHierarchy) return;
                shownVersion = window.Version;
                shownForTab = shownTab;

                shown.Clear();
                int stage = ShownStage;
                foreach (Row e in window.Engines)
                    if (e.Stage == stage)
                        shown.Add(e);

                DrawMap(map);
                for (int i = 0; i < shown.Count; i++)
                {
                    if (i == rows.Count) rows.Add(CreateRow(w, list, barRow.GetSiblingIndex() - 1)); // above the bar and its rule
                    BindRow(rows[i], shown[i]);
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    bool on = i < shown.Count;
                    if (rows[i].Root.activeSelf != on) rows[i].Root.SetActive(on);
                    if (!on) rows[i].Shown = null;
                }
            });
        }

        RowUi CreateRow(KodeWindow w, IPart list, int before)
        {
            IPart row = KodeWindow.Row(list);
            var ui = new RowUi { Root = KodeWindow.ObjectOf(row) };
            ui.Root.transform.SetSiblingIndex(before);
            w.CheckBox(row, "", () => ui.Shown != null && ui.Shown.Included, v =>
            {
                if (ui.Shown != null) window.SetIncluded(ui.Shown.Part, v);
            }, name: "#MechJeb_NewUI_Label_GimbalAlign_Include");
            ui.Name = KodeWindow.TextOf(KodeWindow.Label(row, " ", true));
            IPart value = KodeWindow.LiveLabel(row, "excluded, -45.0°", false);
            TMPro.TMP_Text valueText = KodeWindow.TextOf(value);
            valueText.alignment = TMPro.TextAlignmentOptions.Right;
            ui.Value = new CharText(valueText);
            return ui;
        }

        void BindRow(RowUi ui, Row e)
        {
            ui.Shown = e;
            if (!ReferenceEquals(ui.Name.text, e.Label)) ui.Name.text = e.Label;
            CharText v = ui.Value.Clear();
            switch (e.State)
            {
                case State.Aligned: v.Append(alignedWord); break;
                case State.Turned: Angle(v, e); break;
                case State.Excluded: Angle(v.Append(excludedWord).Append(", "), e); break;
                case State.Canted: v.Append(canted); break;
                case State.SurfaceAttached: v.Append(surface); break;
                case State.PartsAttached: v.Append(attached); break;
                default: v.Append(notModelled); break;
            }

            v.Commit();
        }

        // how far the engine is turned from aligned, signed
        static void Angle(CharText v, Row e) => v.Append(-e.AlignDeg > 0 ? "+" : "").Append(-e.AlignDeg, 1).Append('°');

        void DrawMap(ShapeGraphic map)
        {
            map.Shapes.Clear();
            float extent = 1;
            foreach (Row e in shown)
                extent = Mathf.Max(extent, Mathf.Sqrt(e.MapX * e.MapX + e.MapY * e.MapY) + e.Radius);
            extent *= 1.15f;
            map.Extent = extent;

            // pitch across, yaw up
            map.Shapes.Add(new Shape { Kind = ShapeKind.Line, Center = new Vector2(-extent, 0), End = new Vector2(extent, 0), Tone = KodeWindow.Tone.Dim, Dashed = true });
            map.Shapes.Add(new Shape { Kind = ShapeKind.Line, Center = new Vector2(0, -extent), End = new Vector2(0, extent), Tone = KodeWindow.Tone.Dim, Dashed = true });

            foreach (Row e in shown)
            {
                KodeWindow.Tone tone = ToneOf(e.State);
                var at = new Vector2(e.MapX, e.MapY);
                map.Shapes.Add(new Shape { Kind = ShapeKind.Circle, Center = at, Size = e.Radius, Tone = tone, Dashed = !e.Included });
                map.Shapes.Add(new Shape
                {
                    Kind = ShapeKind.Square, Center = at, Size = e.Radius * 0.6f, RotationDeg = e.SquareDeg, Tone = tone, Filled = true
                });
            }

            map.SetVerticesDirty();
        }
    }
}
