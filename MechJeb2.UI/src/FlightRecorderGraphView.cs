using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static MechJebLib.Utils.Statics;
using RecordType = MuMech.MechJebModuleFlightRecorder.RecordType;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleFlightRecorderGraph ("Flight Recorder") in KodeKit. The plot is a KodeKit LineGraph:
    /// one decimated mesh per graph (rebuilt a few times a second, one per frame), a mesh for the stage markers, Y labels for the selected graph.
    /// The model work (scales, background texture, sizes) runs in BeforeSync through the module's shared methods.
    /// Differences: the Y labels are as many as the plot's height has room for, a grip in the window's corner resizes the plot, and the
    /// graph is clipped to the plot instead of skipping the points outside it. The plot fills the
    /// window's width, a drop-down above it picks the graph of the Y labels, not the column beside it, and another one can
    /// give a second graph Y labels on the plot's right, in its colour. The X axis zooms and pans: the wheel over the plot zooms
    /// about the pointer, a drag pans, a double-click (or Reset Scale, the scale's - and +, Auto Scale, Downrange/Time, a Mark)
    /// goes back to the scale the settings give; the scrollbar and the follow toggle show and move the same view. Under the plot,
    /// a strip of the recording's events on the same view (see FlightRecorderGraphView.Timeline.cs).
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleFlightRecorderGraph), Headless = true)]
    public partial class FlightRecorderGraphView : KodeView
    {
        readonly MechJebModuleFlightRecorderGraph g;

        public FlightRecorderGraphView(MechJebModuleFlightRecorderGraph g) : base(g) => this.g = g;

        protected override float MinWidth => 400;

        MechJebModuleFlightRecorder Rec => g.recorder;

        // ---- data sources over the recorder's history (no allocation) ----

        int PointCount
        {
            get
            {
                MechJebModuleFlightRecorder rec = Rec;
                if (rec == null || rec.HistoryIdx < 0) return 0;
                return Math.Min(rec.HistoryIdx + 1, rec.History.Length);
            }
        }

        double XOf(int i) => g.downrange ? Rec.History[i].DownRange : Rec.History[i].TimeSinceMark;

        // a graph's samples, for the plot (IGraphSource) and for the range's and the points' values (ISamples)
        sealed class Series : IGraphSource, ISamples
        {
            readonly FlightRecorderGraphView v;
            readonly RecordType type;

            public Series(FlightRecorderGraphView v, RecordType type)
            {
                this.v = v;
                this.type = type;
            }

            public int Count => v.PointCount;
            public double X(int i) => v.XOf(i);
            public double Y(int i) => v.Rec.History[i][type];
        }

        // the history indices where the stage changed
        sealed class StageMarkers : IGraphSource
        {
            readonly FlightRecorderGraphView v;
            public readonly List<int> Indices = new List<int>();

            public StageMarkers(FlightRecorderGraphView v) => this.v = v;

            public int Count => Indices.Count;
            public double X(int i) => v.XOf(Indices[i]);
            public double Y(int i) => 0;
        }

        StageMarkers stageMarkers;
        int scannedStages, lastStage;
        double seenMarkUT;

        // a Mark restarts the history, whoever made it (this window, a custom window's MARK, a script): the scales and the stage
        // markers start again. The scales belong to the module, which outlives this view, so their mark is kept there.
        void CheckMark()
        {
            double markUT = Rec.MarkUT;
            if (!markUT.Equals(g.scaleMarkUT))
            {
                g.scaleMarkUT = markUT;
                g.ResetScale();
            }

            if (markUT.Equals(seenMarkUT)) return;
            seenMarkUT = markUT;
            graph?.View.Reset(ChangeSource.Program);
            graph?.Ranges?.Reset(ChangeSource.Program);
            stageMarkers.Indices.Clear();
            scannedStages = 0;
        }

        void ScanStages()
        {
            int n = PointCount;
            if (n < scannedStages)
            {
                // a new mark restarted the history
                stageMarkers.Indices.Clear();
                scannedStages = 0;
            }

            if (scannedStages == 0 && n > 0)
            {
                lastStage = Rec.History[0].CurrentStage;
                scannedStages = 1;
            }

            for (; scannedStages < n; scannedStages++)
            {
                int stage = Rec.History[scannedStages].CurrentStage;
                if (stage == lastStage) continue;
                lastStage = stage;
                stageMarkers.Indices.Add(scannedStages);
            }
        }

        // ---- cached label texts: the getters run every frame ----

        long shownSeconds = long.MinValue;
        string timeText;

        string TimeText()
        {
            if (Rec == null) return timeText ?? "";
            long s = (long)Rec.TimeSinceMark;
            if (timeText == null || s != shownSeconds)
            {
                shownSeconds = s;
                timeText = Localizer.Format("#MechJeb_Flightrecord_Label1", GuiUtils.TimeToDHMS(Rec.TimeSinceMark)); //Time <<1>>
            }

            return timeText;
        }

        double shownRange = double.NaN;
        string rangeText;

        string RangeText()
        {
            if (Rec == null || Rec.HistoryIdx < 0 || Rec.HistoryIdx >= Rec.History.Length) return rangeText ?? "";
            double d = Rec.History[Rec.HistoryIdx].DownRange;
            if (rangeText == null || !d.Equals(shownRange))
            {
                shownRange = d;
                rangeText = Localizer.Format("#MechJeb_Flightrecord_Label2", d.ToSI()) + "m"; //Downrange <<1>>
            }

            return rangeText;
        }

        int shownIdx = -2;
        string storageText;

        string StorageText()
        {
            if (Rec == null) return storageText ?? "";
            int idx = Rec.HistoryIdx;
            if (storageText == null || idx != shownIdx)
            {
                shownIdx = idx;
                storageText = Localizer.Format("#MechJeb_Flightrecord_Label3", (100 * idx / (float)Math.Max(Rec.History.Length, Rec.MaxHistorySize)).ToString("F1")); //Storage: <<1>> %
            }

            return storageText;
        }

        double curScaleX = 1;
        double shownScale = double.NaN;
        bool shownScaleDownrange;
        string scaleText;

        // the scale drawn: the settings' one, or the zoom's
        double ShownScaleX => graph != null && graph.View.Zoomed && g.width > 0 ? graph.View.Span / g.width : curScaleX;

        // a zoom goes below 0.1 s/px: two significant figures there, one decimal above
        internal static int ScaleDecimals(double secondsPerPx) =>
            secondsPerPx >= 0.1 || !(secondsPerPx > 0) ? 1 : Math.Min(4, (int)Math.Ceiling(-Math.Log10(secondsPerPx)) + 1);

        string ScaleText()
        {
            double scaleX = ShownScaleX;
            if (scaleText == null || !scaleX.Equals(shownScale) || g.downrange != shownScaleDownrange)
            {
                shownScale = scaleX;
                shownScaleDownrange = g.downrange;
                scaleText = g.downrange ? scaleX.ToSI(2) + "m/px" : GuiUtils.TimeToDHMS(scaleX, ScaleDecimals(scaleX)) + "/px";
            }

            return scaleText;
        }

        // the max samples field: the text as typed, until it is a size the recorder takes
        string historySizeText;

        string HistorySizeText() => historySizeText ?? (Rec == null ? "" : Number(Rec.HistorySize));

        bool ParseHistorySize(string s, out int size) =>
            int.TryParse(s, out size) && size >= MechJebModuleFlightRecorder.MIN_HISTORY_SIZE && size <= MechJebModuleFlightRecorder.MAX_HISTORY_SIZE;

        void SetHistorySize(string s)
        {
            if (Rec != null && ParseHistorySize(s, out int size))
            {
                Rec.HistorySize = size;
                historySizeText = null;
            }
            else historySizeText = s;
        }

        // "Max [3000]": how many samples the recorder keeps before it stops (144 bytes each). Short, so the
        // chips beside it keep to two lines; the field is as wide as 5 digits
        void HistorySizeField(KodeWindow w, IPart parent)
        {
            IPart row = KodeWindow.Row(parent);
            if (!KodeWindow.InHeadless(row)) KodeWindow.UI(row).FlexibleLayout(0f, 0f);
            KodeWindow.Label(row, "#MechJeb_Flightrecord_Label4"); //Max
            EditFields.Field(w, row, HistorySizeText, SetHistorySize, 50, () => historySizeText == null);
        }

        static string Number(int n) => InfoText.Int(n);

        // ---- the plot ----

        LineGraph graph;
        static readonly ConditionalWeakTable<MechJebModuleFlightRecorderGraph, ViewportModel> keptViews =
            new ConditionalWeakTable<MechJebModuleFlightRecorderGraph, ViewportModel>();
        static readonly ConditionalWeakTable<MechJebModuleFlightRecorderGraph, RangeModel> keptRanges =
            new ConditionalWeakTable<MechJebModuleFlightRecorderGraph, RangeModel>();

        static Texture2D plotBackdrop;

        static Texture2D PlotBackdrop
        {
            get
            {
                if (plotBackdrop != null) return plotBackdrop;
                plotBackdrop = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                plotBackdrop.SetPixel(0, 0, new Color(0.07f, 0.08f, 0.09f, 1f));
                plotBackdrop.Apply();
                return plotBackdrop;
            }
        }
        RawImage background;
        CanvasGroup yLabels;
        int builtLabels, shownWidth = -1, shownHeight = -1;
        // the sizes the resize grip and the - and + buttons set
        LayoutElement plotSize, labelsSize, rightLabelsSize;
        ResizeGrip grip;
        float dragStartWidth, dragStartHeight;
        int dragStartPlotWidth = -1, dragStartPlotHeight;

        static int LabelsFor(int height) => Mathf.Clamp(height / 24 + 1, 3, 11);
        int lastRefreshFrame = int.MinValue / 2;
        float lastRefreshTime;
        double lastScaleX = double.NaN;
        bool lastDownrange;
        int lastScaleIdx = -1, lastMask = -1, lastRightIdx = -2;

        protected override void BeforeSync()
        {
            if (Rec == null || g.Vessel == null) return; // the recorder only exists in flight

            // a saved index can be out of range
            if (g.scaleIdx < 0 || g.scaleIdx >= MechJebModuleFlightRecorderGraph.typeCount)
                g.scaleIdx = 0;

            g.UpdateBackground();

            // the graph used for the scale labels must be a displayed one
            if (!g.displayed[g.scaleIdx])
            {
                int newIdx = 0;
                while (newIdx < MechJebModuleFlightRecorderGraph.typeCount && !g.displayed[newIdx])
                    newIdx++;

                if (newIdx == MechJebModuleFlightRecorderGraph.typeCount)
                    newIdx = 0;
                g.scaleIdx = newIdx;
            }

            if (g.rightScaleIdx < -1 || g.rightScaleIdx >= MechJebModuleFlightRecorderGraph.typeCount)
                g.rightScaleIdx = -1;
            if (graph == null)
            {
                // a headless window: the model's work, the plot's left out
                CheckMark();
                g.UpdateScale();
                g.ClampSizes();
                g.ApplySizes();
                curScaleX = g.CurrentScaleX(out _);
                return;
            }
            // the right labels show while their graph is displayed: the plot takes their room back otherwise
            int rightIdx = RightShown();
            if (graph.RightLabels != null && graph.RightLabels.gameObject.activeSelf != rightIdx >= 0)
                graph.RightLabels.gameObject.SetActive(rightIdx >= 0);

            CheckMark();
            // what IMGUI's Repaint pass did
            g.UpdateScale();
            g.ClampSizes();
            g.ApplySizes();
            ApplySize();
            // a new height needs another number of Y labels: rebuild once the drag is over
            if (!grip.Dragging && LabelsFor(g.height) != builtLabels)
            {
                RebuildRequested = true;
                return;
            }

            // the plot fills its row: the X scale and the size shown go by the width it has
            g.width = Math.Max(g.width, Mathf.RoundToInt(graph.Plot.rect.width));

            curScaleX = g.CurrentScaleX(out float maxX);
            if (float.IsNaN(maxX) || maxX < 0) maxX = 0;
            // the X units changed: the zoom no longer means anything
            if (g.downrange != lastDownrange)
            {
                graph.View.Reset(ChangeSource.Program);
                graph.Ranges?.Reset(ChangeSource.Program);
            }

            // a few records across at the most, or 10 m
            graph.View.MinSpan = g.downrange ? 10 : 4 * Rec.Precision;
            graph.View.SetDefaultSpan(g.width * curScaleX);
            graph.View.SetData(0, maxX);
            graph.Ranges?.ClampToData();
            ScanStages();
            SyncTimeline(rightIdx);

            int mask = DisplayedMask();
            if (g.stages) mask |= 1 << 30;
            if (g.sharedScales) mask |= 1 << 29;

            bool force = !curScaleX.Equals(lastScaleX) || g.downrange != lastDownrange || g.scaleIdx != lastScaleIdx || mask != lastMask ||
                rightIdx != lastRightIdx || graph.ViewMoved;
            // LineGraph rebuilds one mesh per frame after a Refresh: don't refresh again before it has gone through them all
            bool due = Time.frameCount - lastRefreshFrame >= graph.Series.Count + 2 && Time.unscaledTime - lastRefreshTime >= 0.2f;
            if (force || due)
            {
                lastScaleX = curScaleX;
                lastDownrange = g.downrange;
                lastScaleIdx = g.scaleIdx;
                lastRightIdx = rightIdx;
                lastMask = mask;
                lastRefreshFrame = Time.frameCount;
                lastRefreshTime = Time.unscaledTime;

                MechJebModuleFlightRecorderGraph.graphState selected = g.drawnStates[g.scaleIdx];
                graph.Refresh(selected.minimum, selected.maximum);
                // every graph has its own Y range, shared with the other graphs of its unit
                for (int i = 0; i < graph.Series.Count; i++)
                {
                    MechJebModuleFlightRecorderGraph.graphState s = g.drawnStates[(int)MechJebModuleFlightRecorderGraph.graphInfos[i].Type];
                    graph.Series[i].YMin = s.minimum;
                    graph.Series[i].YMax = s.maximum;
                }

                if (rightIdx >= 0)
                {
                    MechJebModuleFlightRecorderGraph.graphState right = g.drawnStates[rightIdx];
                    graph.RefreshRight(right.minimum, right.maximum, ColorOf(rightIdx));
                }
            }

            // the atmosphere behind the altitude graphs, an opaque dark backdrop otherwise
            bool atmosphere = g.displayed[(int)RecordType.ALTITUDE_ASL] || g.displayed[(int)RecordType.ALTITUDE_TRUE];
            Texture texture = atmosphere && MechJebModuleFlightRecorderGraph.backgroundTexture != null
                ? MechJebModuleFlightRecorderGraph.backgroundTexture
                : PlotBackdrop; // not Texture2D.blackTexture: that one is transparent
            if (background.texture != texture) background.texture = texture;

            float alpha = g.scaleIdx != 0 ? 1 : 0;
            if (yLabels.alpha != alpha) yLabels.alpha = alpha;
        }

        // the right labels' graph when they are shown, -1 otherwise
        int RightShown() => graph.RightLabels != null && g.rightScaleIdx >= 0 && g.displayed[g.rightScaleIdx] ? g.rightScaleIdx : -1;

        static Color ColorOf(int type)
        {
            foreach (MechJebModuleFlightRecorderGraph.GraphInfo info in MechJebModuleFlightRecorderGraph.graphInfos)
                if ((int)info.Type == type) return info.Color;
            return Color.white;
        }

        // one bit per entry of graphInfos
        int DisplayedMask()
        {
            int mask = 0;
            for (int i = 0; i < MechJebModuleFlightRecorderGraph.graphInfos.Length; i++)
                if (g.displayed[(int)MechJebModuleFlightRecorderGraph.graphInfos[i].Type]) mask |= 1 << i;
            return mask;
        }

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            g.ClampSizes();
            g.ApplySizes();
            shownWidth = shownHeight = -1;
            dragStartPlotWidth = -1;
            stageMarkers = new StageMarkers(this);
            scannedStages = 0;
            seenMarkUT = Rec.MarkUT;
            // the kept view is in these units already: no reset for them
            lastDownrange = g.downrange;

            if (w.IsHeadlessWindow)
            {
                // the controls only: the plot, its events strip, its hover read-out and the range table read from what is picked on
                // the plot are its picture and gestures, the drawn window's alone, and so is the resize grip
                graph = null;
                BuildControlsHeadless(w, r);
                return;
            }

            BuildControls(w, r);
            BuildPlot(w, r);
            BuildReadout(w, r);
            AddGrip(w);
        }

        void AddGrip(KodeWindow w)
        {
            grip = ResizeGrip.Add(w, Resized, ResizeDone);
            ApplySize();
        }

        // the plot's size as the settings give it, set on the plot and the Y labels without a rebuild
        void ApplySize()
        {
            if (g.width != shownWidth)
            {
                shownWidth = g.width;
                plotSize.preferredWidth = g.width;
            }

            if (g.height != shownHeight)
            {
                shownHeight = g.height;
                plotSize.preferredHeight = labelsSize.preferredHeight = g.height;
                if (rightLabelsSize != null) rightLabelsSize.preferredHeight = g.height;
            }
        }

        // the grip moves the plot's right and bottom edges with the window's
        void Resized(float width, float height)
        {
            if (dragStartPlotWidth < 0)
            {
                dragStartWidth = width;
                dragStartHeight = height;
                // the width the plot has, which filling its row can have made larger than the setting's
                dragStartPlotWidth = Math.Max(g.plotWidth, Mathf.RoundToInt(graph.Plot.rect.width));
                dragStartPlotHeight = g.plotHeight;
            }

            g.plotWidth = Mathf.RoundToInt(dragStartPlotWidth + width - dragStartWidth);
            g.plotHeight = Mathf.RoundToInt(dragStartPlotHeight + height - dragStartHeight);
            g.ClampSizes();
            g.ApplySizes();
        }

        void ResizeDone()
        {
            dragStartPlotWidth = -1;
            g.Dirty = true;
        }

        // ---- the controls' actions ----

        void Mark() => Rec.Mark();

        // the scale's buttons pick a scale: the view takes it
        void ScaleBy(int d)
        {
            if (g.downrange) g.downrangeScale += d;
            else g.timeScale += d;
            g.ClampSizes();
            graph?.View.Reset(KodeWindow.Pointer);
        }

        void SetAutoScale(bool v)
        {
            g.autoScale = v;
            graph?.View.Reset(KodeWindow.Pointer);
        }

        void ResetScale()
        {
            g.ResetScale();
            graph?.View.Reset(KodeWindow.Pointer);
        }

        void Resize(int dh, int dv)
        {
            // step from the width the plot has, which filling its row can have made larger than the setting's
            if (dh != 0) g.plotWidth = Step(g.width, dh);
            if (dv != 0) g.plotHeight = Step(g.plotHeight, dv);
            g.ClampSizes();
            g.Dirty = true;
        }

        // the next multiple of SIZE_STEP up or down
        static int Step(int size, int d)
        {
            const int step = MechJebModuleFlightRecorderGraph.SIZE_STEP;
            return d > 0 ? (size / step + 1) * step : ((size + step - 1) / step - 1) * step;
        }

        void SetRealAtmo(bool v)
        {
            g.realAtmo = v;
            if (MechJebModuleFlightRecorderGraph.backgroundTexture != null && g.Vessel != null) g.RefreshAtmoTexture();
        }

        // Downrange / Time as one choice, switches, and the 16 series as a legend of chips in their colours
        void BuildControls(KodeWindow w, IPart r)
        {
            string resume = KodeWindow.Loc("#MechJeb_Flightrecord_Button1_1"), pause = KodeWindow.Loc("#MechJeb_Flightrecord_Button1_2"); //"Resume""Pause"
            string[] axis = { KodeWindow.Loc("#MechJeb_Flightrecord_Button2_1"), KodeWindow.Loc("#MechJeb_Flightrecord_Button2_2") }; //"Downrange""Time"

            // the view and where the recording is on the left, the actions on the right
            IPart top = KodeWindow.Row(r);
            KodeWindow.UI(w.Segmented(top, axis, () => g.downrange ? 0 : 1, i => g.downrange = i == 0, label: "#MechJeb_NewUI_Label_XAxis")).FlexibleLayout(0f, 0f); //X axis
            w.BoundLabel(top, Localizer.Format("#MechJeb_Flightrecord_Label1", "999d 99h 99m 99s"), TimeText);
            w.BoundLabel(top, Localizer.Format("#MechJeb_Flightrecord_Label2", "-999.9M") + "m", RangeText);
            KodeWindow.FlexibleSpace(top);
            KodeWindow.NameButton(MiscViewKit.BoundButton(w, top, () => g.paused ? resume : pause, () => g.paused = !g.paused), "#MechJeb_Flightrecord_Button1_2");
            KodeWindow.Button(top, "#MechJeb_Flightrecord_Button3", Mark); //"Mark"
            KodeWindow.Button(top, "#MechJeb_Flightrecord_Button5", () => Rec.DumpCsv()); //CSV

            // the scale on its own row: automatic or set, and back to the automatic one
            IPart scaleRow = KodeWindow.Row(r);
            // the switch's row (its part)
            KodeWindow.ObjectOf(w.SwitchRow(scaleRow, "#MechJeb_Flightrecord_checkbox1", () => g.autoScale, SetAutoScale)) //Auto Scale
                .GetComponent<LayoutElement>().flexibleWidth = 0;
            IPart scale = Nudge(w, scaleRow, "999.99Mm/px", ScaleText, () => ScaleBy(-1), () => ScaleBy(1));
            // auto scale picks the scale itself: show it, hide its - and + (the row's first and last buttons)
            Transform scaleObject = KodeWindow.ObjectOf(scale).transform;
            w.Visible(KodeWindow.PartOf(scaleObject.GetChild(0)), () => !g.autoScale);
            w.Visible(KodeWindow.PartOf(scaleObject.GetChild(scaleObject.childCount - 1)), () => !g.autoScale);
            KodeWindow.Button(scaleRow, "#MechJeb_Flightrecord_Button4", ResetScale); //"Reset Scale"
            KodeWindow.FlexibleSpace(scaleRow);

            // the plot's size, the options, how full the recording is
            IPart options = KodeWindow.Row(r);
            KodeWindow.ObjectOf(w.SwitchRow(options, "#MechJeb_Flightrecord_checkbox2", () => g.realAtmo, SetRealAtmo)) //Real Atmo
                .GetComponent<LayoutElement>().flexibleWidth = 0;
            KodeWindow.FlexibleSpace(options);
            Nudge(w, options, "9999", () => Number(g.width), () => Resize(-1, 0), () => Resize(1, 0));
            KodeWindow.Label(options, "×");
            Nudge(w, options, "9999", () => Number(g.height), () => Resize(0, -1), () => Resize(0, 1));
            KodeWindow.Label(options, "px");
            IPart storage = w.BoundLabel(options, Localizer.Format("#MechJeb_Flightrecord_Label3", "100.0"), StorageText);
            KodeWindow.ToneText(storage, KodeWindow.Tone.Dim);

            // the chips wrap; the max samples field sits at the right end of their last line
            IPart chipsRow = KodeWindow.Row(r);
            KodeWindow.ObjectOf(chipsRow).GetComponent<Layout>().ChildAlignment(TextAnchor.LowerLeft);
            IPart chips = KodeWindow.FlowWrap(chipsRow, 4);
            w.Chip(chips, "#MechJeb_Flightrecord_checkbox3", () => g.stages, v => g.stages = v); //"Stages"
            foreach (MechJebModuleFlightRecorderGraph.GraphInfo info in MechJebModuleFlightRecorderGraph.graphInfos)
            {
                RecordType type = info.Type;
                w.Chip(chips, info.Label, () => g.displayed[(int)type], v => g.displayed[(int)type] = v, info.Color);
            }

            HistorySizeField(w, chipsRow);

            // the left Y labels' drop-down on the left, the right labels' one on the right, the Shared scales switch in the
            // middle: the two sides take equal shares of the row (no preferred width of their own), so the switch is centred
            IPart axisRow = KodeWindow.Row(r);
            KodeWindow.ObjectOf(axisRow).name = "AxisRow";
            IPart leftSide = KodeWindow.Row(axisRow);
            KodeWindow.ObjectOf(leftSide).name = "LeftAxis";
            KodeWindow.UI(leftSide).PreferredWidth(0);
            IPart axisPick = KodeWindow.Row(leftSide);
            KodeWindow.UI(axisPick).FlexibleLayout(0f, 0f);
            new ComboBox(w, KodeWindow.UI(axisPick), ScalePosition, i => g.scaleIdx = (int)scaleGraphs[i].Type, ScaleNames, false, i => scaleGraphs[i].Color,
                "#MechJeb_NewUI_Label_LeftScale"); //Left scale
            w.Visible(axisPick, () => ScaleNames().Length > 0);

            KodeWindow.ObjectOf(w.SwitchRow(axisRow, "#MechJeb_Flightrecord_checkbox32", () => g.sharedScales, v => g.sharedScales = v)) //Shared scales
                .GetComponent<LayoutElement>().flexibleWidth = 0;

            // the right labels: none, or one of the displayed graphs
            IPart rightSide = KodeWindow.Row(axisRow);
            KodeWindow.ObjectOf(rightSide).name = "RightAxis";
            KodeWindow.UI(rightSide).PreferredWidth(0);
            KodeWindow.ObjectOf(rightSide).GetComponent<Layout>().ChildAlignment(TextAnchor.MiddleRight);
            IPart rightPick = KodeWindow.Row(rightSide);
            KodeWindow.UI(rightPick).FlexibleLayout(0f, 0f);
            new ComboBox(w, KodeWindow.UI(rightPick), RightPosition, i => g.rightScaleIdx = i == 0 ? -1 : (int)scaleGraphs[i - 1].Type, RightNames, false,
                i => i == 0 ? Color.clear : scaleGraphs[i - 1].Color, "#MechJeb_NewUI_Label_RightScale"); //Right scale
            w.Visible(rightPick, () => ScaleNames().Length > 0);
            w.Behaviour.AddRelocalize(() => scaleNamesMask = -1);
        }

        // BuildControls' controls with none of their look: the same rows, the scale's - and + hidden while Auto Scale picks it
        void BuildControlsHeadless(KodeWindow w, IPart r)
        {
            string resume = KodeWindow.Loc("#MechJeb_Flightrecord_Button1_1"), pause = KodeWindow.Loc("#MechJeb_Flightrecord_Button1_2"); //"Resume""Pause"
            string[] axis = { KodeWindow.Loc("#MechJeb_Flightrecord_Button2_1"), KodeWindow.Loc("#MechJeb_Flightrecord_Button2_2") }; //"Downrange""Time"

            IPart top = KodeWindow.Row(r);
            w.Segmented(top, axis, () => g.downrange ? 0 : 1, i => g.downrange = i == 0, label: "#MechJeb_NewUI_Label_XAxis"); //X axis
            w.BoundLabel(top, TimeText);
            w.BoundLabel(top, RangeText);
            KodeWindow.NameButton(MiscViewKit.BoundButton(w, top, () => g.paused ? resume : pause, () => g.paused = !g.paused), "#MechJeb_Flightrecord_Button1_2");
            KodeWindow.Button(top, "#MechJeb_Flightrecord_Button3", Mark); //"Mark"
            KodeWindow.Button(top, "#MechJeb_Flightrecord_Button5", () => Rec.DumpCsv()); //CSV

            IPart scaleRow = KodeWindow.Row(r);
            w.SwitchRow(scaleRow, "#MechJeb_Flightrecord_checkbox1", () => g.autoScale, SetAutoScale); //Auto Scale
            IPart minus = KodeWindow.Button(scaleRow, "-", () => ScaleBy(-1));
            w.Visible(minus, () => !g.autoScale);
            w.BoundLabel(scaleRow, ScaleText);
            IPart plus = KodeWindow.Button(scaleRow, "+", () => ScaleBy(1));
            w.Visible(plus, () => !g.autoScale);
            KodeWindow.Button(scaleRow, "#MechJeb_Flightrecord_Button4", ResetScale); //"Reset Scale"

            IPart options = KodeWindow.Row(r);
            w.SwitchRow(options, "#MechJeb_Flightrecord_checkbox2", () => g.realAtmo, SetRealAtmo); //Real Atmo
            Nudge(w, options, "9999", () => Number(g.width), () => Resize(-1, 0), () => Resize(1, 0));
            KodeWindow.Label(options, "×");
            Nudge(w, options, "9999", () => Number(g.height), () => Resize(0, -1), () => Resize(0, 1));
            KodeWindow.Label(options, "px");
            w.BoundLabel(options, StorageText);

            IPart chipsRow = KodeWindow.Row(r);
            IPart chips = KodeWindow.FlowWrap(chipsRow, 4);
            w.Chip(chips, "#MechJeb_Flightrecord_checkbox3", () => g.stages, v => g.stages = v); //"Stages"
            foreach (MechJebModuleFlightRecorderGraph.GraphInfo info in MechJebModuleFlightRecorderGraph.graphInfos)
            {
                RecordType type = info.Type;
                w.Chip(chips, info.Label, () => g.displayed[(int)type], v => g.displayed[(int)type] = v, info.Color);
            }
            HistorySizeField(w, chipsRow);

            IPart axisRow = KodeWindow.Row(r);
            IPart axisPick = w.Combo(axisRow, ScalePosition, i => g.scaleIdx = (int)scaleGraphs[i].Type, ScaleNames, out _, "#MechJeb_NewUI_Label_LeftScale"); //Left scale
            w.Visible(axisPick, () => ScaleNames().Length > 0);
            w.SwitchRow(axisRow, "#MechJeb_Flightrecord_checkbox32", () => g.sharedScales, v => g.sharedScales = v); //Shared scales
            IPart rightPick = w.Combo(axisRow, RightPosition, i => g.rightScaleIdx = i == 0 ? -1 : (int)scaleGraphs[i - 1].Type, RightNames, out _,
                "#MechJeb_NewUI_Label_RightScale"); //Right scale
            w.Visible(rightPick, () => ScaleNames().Length > 0);
        }

        /// <summary>[−] value [+] on a value the window computes (a scale, a plot size): a stepper without a field.</summary>
        static IPart Nudge(KodeWindow w, IPart parent, string template, Func<string> value, Action minus, Action plus)
        {
            IPart row = KodeWindow.Row(parent);
            bool drawn = !KodeWindow.InHeadless(row);
            if (drawn)
            {
                KodeWindow.UI(row).FlexibleLayout(0f, 0f);
                KodeWindow.ObjectOf(row).GetComponent<Layout>().Spacing(1);
            }
            KodeWindow.Button(row, "-", minus);
            IPart t = w.BoundLabel(row, template, value);
            if (drawn) KodeWindow.TextOf(t).alignment = TextAlignmentOptions.Center;
            KodeWindow.Button(row, "+", plus);
            return row;
        }

        // the plot, its Y labels and the right labels
        void BuildPlot(KodeWindow w, IPart r)
        {
            IPart plotRow = KodeWindow.Row(r);
            KodeWindow.ObjectOf(plotRow).GetComponent<Layout>().Padding(0, 0, 5, 5);
            // the plot's column, not a factory's: the graph and the timeline build in it
            Layout left = KodeWindow.UI(plotRow).Add<Layout>("Plot");
            left.Vertical().ControlChildSize(true, true).ChildForceExpand(false, false);
            left.Finish();
            KodeWindow.RecordIn(KodeWindow.UI(plotRow), left.gameObject, KodeKit.Headless.SpecKinds.Column); // the column in the description too
            builtLabels = LabelsFor(g.height);
            // the scrollbar row spans the window, as IMGUI's HorizontalScrollbar does
            // Y labels at the precision of their step, as the PSG Solution window's
            // the view outlives this window, so a rebuild (a new plot height, a language) keeps the zoom
            ViewportModel view = keptViews.GetValue(g, _ => new ViewportModel(0, 0, 100) { Follow = true });
            graph = new LineGraph(w, left, g.width, g.height, builtLabels, KodeWindow.UI(r), view) { LabelFormat = LineGraph.StepLabel };
            // the range and points too: on the kept view, so they keep their place in the data
            graph.EnableRanges(keptRanges.GetValue(g, _ => new RangeModel(view)));
            plotSize = graph.Plot.GetComponent<LayoutElement>();
            labelsSize = graph.Plot.parent.Find("YLabels").GetComponent<LayoutElement>();

            background = graph.Plot.Find("Background").GetComponent<RawImage>();
            yLabels = graph.Plot.parent.Find("YLabels").gameObject.AddComponent<CanvasGroup>();
            yLabels.interactable = yLabels.blocksRaycasts = false;
            w.Visible(graph.Stages.gameObject, () => g.stages);
            graph.Stages.Source = stageMarkers;

            foreach (MechJebModuleFlightRecorderGraph.GraphInfo info in MechJebModuleFlightRecorderGraph.graphInfos)
            {
                RecordType type = info.Type;
                LineSeriesGraphic series = graph.AddSeries(new Series(this, type), info.Color);
                w.Visible(series.gameObject, () => g.displayed[(int)type]);
            }

            BuildHoverReadout();

            plotSize.flexibleWidth = 1;
            RectTransform right = graph.AddRightLabels(builtLabels);
            rightLabelsSize = right.GetComponent<LayoutElement>();
            right.gameObject.SetActive(RightShown() >= 0);

            // the events under the plot, on its view
            BuildTimeline(w, left);
        }

        /// <summary>The plot's hover read-out (null before the plot is built).</summary>
        public GraphReadout HoverReadout => graph?.Readout;

        // the pointer over the plot: the time or distance there and each displayed graph's value, in its unit and colour
        void BuildHoverReadout()
        {
            GraphReadout readout = graph.EnableReadout();
            string timeName = KodeWindow.Loc("#MechJeb_Flightrecord_Button2_2"), rangeName = KodeWindow.Loc("#MechJeb_Flightrecord_Button2_1"); //Time, Downrange
            readout.Model.SetX(() => g.downrange ? rangeName : timeName, (b, x) => AppendX(b, x));
            foreach (MechJebModuleFlightRecorderGraph.GraphInfo info in MechJebModuleFlightRecorderGraph.graphInfos)
            {
                RecordType type = info.Type;
                readout.AddRow(new Series(this, type), KodeWindow.Loc(info.ScaleLabel), (b, v) => AppendValue(b, type, v, false),
                    () => g.displayed[(int)type], info.Color);
            }
        }

        // ---- the drop-down above the plot: the displayed graphs ----

        readonly List<MechJebModuleFlightRecorderGraph.GraphInfo> scaleGraphs = new List<MechJebModuleFlightRecorderGraph.GraphInfo>();
        string[] scaleNames, rightNames;
        int scaleNamesMask = -1;

        // the combo box reads this every frame: a new array only when the displayed graphs change
        string[] ScaleNames()
        {
            int mask = DisplayedMask();
            if (mask == scaleNamesMask) return scaleNames;
            scaleNamesMask = mask;

            scaleGraphs.Clear();
            foreach (MechJebModuleFlightRecorderGraph.GraphInfo info in MechJebModuleFlightRecorderGraph.graphInfos)
                if (g.displayed[(int)info.Type]) scaleGraphs.Add(info);

            scaleNames = new string[scaleGraphs.Count];
            rightNames = new string[scaleGraphs.Count + 1];
            rightNames[0] = KodeWindow.Loc("#MechJeb_Flightrecord_Label5"); //None
            for (int i = 0; i < scaleNames.Length; i++)
                rightNames[i + 1] = scaleNames[i] = KodeWindow.Loc(scaleGraphs[i].ScaleLabel);
            return scaleNames;
        }

        string[] RightNames()
        {
            ScaleNames();
            return rightNames;
        }

        // 0 is None
        int RightPosition()
        {
            for (int i = 0; i < scaleGraphs.Count; i++)
                if ((int)scaleGraphs[i].Type == g.rightScaleIdx) return i + 1;
            return 0;
        }

        int ScalePosition()
        {
            for (int i = 0; i < scaleGraphs.Count; i++)
                if ((int)scaleGraphs[i].Type == g.scaleIdx) return i;
            return 0;
        }
    }
}
