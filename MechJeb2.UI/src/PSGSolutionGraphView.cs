using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using MechJebLib.PSG;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Column = MechJebLib.PSG.SolutionTrace.Column;
using FlownColumn = MuMech.PSGFlownTrack.Column;
using SeriesInfo = MuMech.MechJebModulePSGSolutionGraph.SeriesInfo;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModulePSGSolutionGraph ("PSG Solution"): PSG's Solutions against MET, on a KodeKit LineGraph. Each quantity has its
    /// own Y range, shared with the others of its unit while Shared scales is on. The row above the plot is laid out as the Flight
    /// Recorder's: a drop-down on its left picks the quantity of the Y labels, one on its right can give a second quantity Y labels
    /// on the plot's right, in its colour, and the Shared scales switch sits between them. Three lines per quantity, which the
    /// legend under the plot draws: the Solution guidance flies now (bright, solid), the one the vessel lifted off with (dashed,
    /// hidden while it is the current one) and what the vessel flew (dark). Vertical marks: the current Solution's phase
    /// boundaries, its interpolant nodes' edges, its collocation points and the vessel's MET. Zoom narrows the visible span,
    /// which the scrollbar moves; the wheel over the plot zooms about the pointer, a drag pans, a double-click goes back to the
    /// Zoom setting's span; the corner grip resizes the window and the plot. The plans' dynamic pressure is their model
    /// atmosphere's and the flown one the game's; Qα is a percentage of the Qα limit as it is set now, not shown without one.
    /// </summary>
    [KodeViewFor(typeof(MechJebModulePSGSolutionGraph), Headless = true)]
    public class PSGSolutionGraphView : KodeView
    {
        readonly MechJebModulePSGSolutionGraph g;

        public PSGSolutionGraphView(MechJebModulePSGSolutionGraph g) : base(g) => this.g = g;

        protected override float MinWidth => 460;

        static SeriesInfo[] Infos => MechJebModulePSGSolutionGraph.Series;

        SolutionTrace Plan => g.Plan;

        SolutionTrace Pad => g.PadPlan;

        PSGFlownTrack Flown => g.Flown;

        // ---- how each line and mark looks, shared by the plot and its legend ----

        const float PlanThickness = 2, PadThickness = 1.5f, FlownThickness = 1.5f;

        // opaque shades of the series' colour, since overlapping translucent quads bead a thin line
        // the pad Solution is dashed, in a lighter shade; the flown line solid, in a darker one
        static Color PadShade(Color c) => Color.Lerp(c, Color.white, 0.3f);
        static Color FlownShade(Color c) => Color.Lerp(c, Color.black, 0.45f);

        static readonly Color PhaseColor = new Color(0.8f, 0.8f, 0.8f, 0.85f);
        static readonly Color NodeColor = new Color(0.5f, 0.5f, 0.55f, 0.5f);
        static readonly Color KnotColor = new Color(0.95f, 0.85f, 0.3f, 0.6f);
        static readonly Color NowColor = new Color(1, 1, 1, 0.9f);

        // ---- data sources (no allocation) ----

        // series k of a trace, scaled as the module says now (Qα follows its limit's setting)
        sealed class TraceSeries : IGraphSource, ISamples
        {
            readonly Func<SolutionTrace> trace;
            readonly MechJebModulePSGSolutionGraph g;
            readonly int k;
            readonly Column column;

            public TraceSeries(Func<SolutionTrace> trace, MechJebModulePSGSolutionGraph g, int k)
            {
                this.trace = trace;
                this.g = g;
                this.k = k;
                column = Infos[k].Column;
            }

            public int Count => trace().Count;
            public double X(int i) => trace()[Column.MET, i];
            public double Y(int i) => trace()[column, i] * g.Factor(k);
        }

        sealed class FlownSeries : IGraphSource, ISamples
        {
            readonly PSGSolutionGraphView v;
            readonly int k;
            readonly FlownColumn column;

            public FlownSeries(PSGSolutionGraphView v, int k)
            {
                this.v = v;
                this.k = k;
                column = Infos[k].Flown.Value;
            }

            public int Count => v.Flown.Count;
            public double X(int i) => v.Flown[FlownColumn.MET, i];
            public double Y(int i) => v.Flown[column, i] * v.g.Factor(k);
        }

        sealed class Markers : IGraphSource
        {
            readonly List<double> times;

            public Markers(List<double> times) => this.times = times;

            public int Count => times.Count;
            public double X(int i) => times[i];
            public double Y(int i) => 0;
        }

        sealed class NowMarker : IGraphSource
        {
            public double Met = double.NaN;

            public int Count => double.IsNaN(Met) ? 0 : 1;
            public double X(int i) => Met;
            public double Y(int i) => 0;
        }

        // ---- the plot ----

        // the graph drawn on the view (none in a headless window), and the view: the span the plot shows
        LineGraph graph;
        ViewportModel view;
        static readonly ConditionalWeakTable<MechJebModulePSGSolutionGraph, ViewportModel> keptViews =
            new ConditionalWeakTable<MechJebModulePSGSolutionGraph, ViewportModel>();
        readonly LineSeriesGraphic[] planLines = new LineSeriesGraphic[Infos.Length];
        readonly DashedLineGraphic[] padLines = new DashedLineGraphic[Infos.Length];
        readonly LineSeriesGraphic[] flownLines = new LineSeriesGraphic[Infos.Length];
        LineSeriesGraphic nodeLines, knotLines, nowLine;
        LineSeriesGraphic[] extraMarkers;
        readonly NowMarker now = new NowMarker();
        readonly double[] yMin = new double[Infos.Length], yMax = new double[Infos.Length];

        SpecNode root;
        ResizeModel grip;
        int builtLabels, shownWidth = -1, shownPlotHeight = -1;
        float dragStartHeight;
        int dragStartPlotHeight;

        int lastRefreshFrame = int.MinValue / 2;
        float lastRefreshTime;
        int lastMask = -1, lastZoom = -1, lastScaleIdx = -1, lastRightIdx = -2, lastSampled = -1, lastPadSampled = -1, lastFlownCount = -1;
        bool lastFlown, lastCurrent, lastPad, lastNodes, lastKnots, lastShared;
        double lastQAlphaLimit = double.NaN;
        double span = 1;

        static int LabelsFor(int height) => Mathf.Clamp(height / 24 + 1, 3, 11);

        protected override void BeforeSync()
        {
            g.ClampSettings();
            if (graph == null)
            {
                // no plot drawn (a headless window): the peaks follow the plan and the Qα limit, the view the data and the zoom
                bool changed = !g.QAlphaLimit.Equals(lastQAlphaLimit);
                lastQAlphaLimit = g.QAlphaLimit;
                if (g.Refresh() || g.Sampled != lastSampled || g.PadSampled != lastPadSampled) changed = true;
                lastSampled = g.Sampled;
                lastPadSampled = g.PadSampled;
                if (changed) Summarize();
                now.Met = g.Vessel != null ? g.VesselState.MET : double.NaN;
                SyncView();
                return;
            }
            ApplySize();
            // a new height needs another number of Y labels: rebuild once the drag is over
            if (!grip.Dragging && LabelsFor(g.PlotHeight) != builtLabels)
            {
                RebuildRequested = true;
                return;
            }

            // the Qα series and its peaks are percentages of the limit as it is set now
            bool limitChanged = !g.QAlphaLimit.Equals(lastQAlphaLimit);
            lastQAlphaLimit = g.QAlphaLimit;
            bool planChanged = g.Refresh() || g.Sampled != lastSampled || g.PadSampled != lastPadSampled;
            if (planChanged || limitChanged) Summarize();

            now.Met = g.Vessel != null ? g.VesselState.MET : double.NaN;

            // the right labels show while their series is displayed: the plot takes their room back otherwise
            int rightIdx = RightShown();
            graph.RightLabelsShown = rightIdx >= 0;

            int mask = g.ShownMask;
            bool shownChanged = g.ShowFlown != lastFlown || g.ShowCurrent != lastCurrent || g.ShowPad != lastPad ||
                                g.SharedScales != lastShared;
            bool force = planChanged || limitChanged || mask != lastMask || g.Zoom != lastZoom || g.ScaleIdx != lastScaleIdx ||
                         rightIdx != lastRightIdx || shownChanged || g.ShowNodes != lastNodes || g.ShowKnots != lastKnots || graph.ViewMoved;
            // LineGraph rebuilds one mesh per frame after a Refresh: don't refresh again before it has gone through them all
            bool due = Time.frameCount - lastRefreshFrame >= graph.Series.Count + 2 && Time.unscaledTime - lastRefreshTime >= 0.5f;
            if (!force && !due) return;

            bool rangesStale = planChanged || limitChanged || Flown.Count != lastFlownCount || shownChanged || mask != lastMask;
            lastSampled = g.Sampled;
            lastPadSampled = g.PadSampled;
            lastMask = mask;
            lastScaleIdx = g.ScaleIdx;
            lastRightIdx = rightIdx;
            lastShared = g.SharedScales;
            lastFlown = g.ShowFlown;
            lastCurrent = g.ShowCurrent;
            lastPad = g.ShowPad;
            lastNodes = g.ShowNodes;
            lastKnots = g.ShowKnots;
            lastFlownCount = Flown.Count;
            lastRefreshFrame = Time.frameCount;
            lastRefreshTime = Time.unscaledTime;

            if (rangesStale) ComputeRanges();

            SyncView();

            graph.Refresh(yMin[g.ScaleIdx], yMax[g.ScaleIdx]);
            if (rightIdx >= 0) graph.RefreshRight(yMin[rightIdx], yMax[rightIdx], Infos[rightIdx].Color);
            for (int i = 0; i < Infos.Length; i++)
            {
                planLines[i].YMin = padLines[i].YMin = flownLines[i].YMin = yMin[i];
                planLines[i].YMax = padLines[i].YMax = flownLines[i].YMax = yMax[i];
                // the dashed pad lines aren't LineGraph's series: give them its view and redraw them now
                padLines[i].XMin = view.Start;
                padLines[i].XMax = view.End;
                // read through a WindowedSource, so the dashed line reaches the plot's edges when zoomed
                ((WindowedSource)padLines[i].Source).SetWindow(view.Start, view.End);
                padLines[i].SetVerticesDirty();
            }

            // the extra markers aren't LineGraph's: give them its view and redraw them now
            foreach (LineSeriesGraphic m in extraMarkers)
            {
                m.XMin = view.Start;
                m.XMax = view.End;
                m.YMin = 0;
                m.YMax = 1;
                m.SetVerticesDirty();
            }
        }

        // the span the plot shows: the data's, narrowed by the Zoom setting
        void SyncView()
        {
            span = Math.Max(Math.Max(Math.Max(Plan.Tf, Pad.Tf), Flown.LastMET), 1);
            double visible = span / (1 << g.Zoom);
            view.MinSpan = span / (4 << MechJebModulePSGSolutionGraph.MAX_ZOOM);
            view.SetData(0, span);
            view.SetDefaultSpan(visible);
            if (g.Zoom == lastZoom) return;
            // zoom about the vessel's MET when the data reaches it, about the middle of the view otherwise
            double middle = now.Met > 0 && now.Met < span ? now.Met : view.FromFraction(0.5);
            view.Show(middle - visible / 2, middle + visible / 2, ChangeSource.Program);
            lastZoom = g.Zoom;
        }

        // the window's width and the plot's height, when the grip or a saved setting changed them
        void ApplySize()
        {
            int width = Math.Max(g.Width, Mathf.CeilToInt(MinWidth));
            if (width != shownWidth)
            {
                shownWidth = width;
                // the width it asks for, and the least it takes
                root.SetWidth(width, true);
                root.MinWidth = width;
            }

            if (graph != null && g.PlotHeight != shownPlotHeight)
            {
                shownPlotHeight = g.PlotHeight;
                graph.PlotHeight = g.PlotHeight;
            }
        }

        // the right labels' series while it is displayed, -1 otherwise
        int RightShown() => g.RightScaleIdx >= 0 && g.Displayed(g.RightScaleIdx) ? g.RightScaleIdx : -1;

        void Resized(float width, float height)
        {
            if (dragStartPlotHeight < 0)
            {
                dragStartHeight = height;
                dragStartPlotHeight = g.PlotHeight;
            }

            g.Width = Mathf.RoundToInt(width);
            g.PlotHeight = Mathf.RoundToInt(dragStartPlotHeight + height - dragStartHeight);
            g.ClampSettings();
        }

        void ResizeDone()
        {
            dragStartPlotHeight = -1;
            g.Dirty = true;
        }

        SolutionTrace[] traces;

        // each series' Y range: the data of the lines shown (current, pad, flown), widened to its fixed range
        void ComputeRanges()
        {
            for (int i = 0; i < Infos.Length; i++)
            {
                SeriesInfo info = Infos[i];
                // a series that can't be plotted (Qα without a limit) has no range, and none to share
                if (!g.Available(i))
                {
                    yMin[i] = groupMin[i] = 0;
                    yMax[i] = groupMax[i] = 1;
                    continue;
                }

                double factor = g.Factor(i);
                double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                foreach (SolutionTrace trace in traces)
                {
                    if (trace.Count == 0 || (trace == Plan ? !g.ShowCurrent : !g.ShowPad)) continue;
                    (double tMin, double tMax) = trace.Range(info.Column);
                    lo = Math.Min(lo, tMin * factor);
                    hi = Math.Max(hi, tMax * factor);
                }

                if (g.ShowFlown && info.Flown.HasValue)
                {
                    FlownColumn c = info.Flown.Value;
                    for (int k = 0; k < Flown.Count; k++)
                    {
                        double y = Flown[c, k] * factor;
                        if (double.IsNaN(y) || double.IsInfinity(y)) continue;
                        if (y < lo) lo = y;
                        if (y > hi) hi = y;
                    }
                }

                if (lo > hi) lo = hi = 0;
                // widened to the fixed range, then a margin on both sides: a line at the range's edge (a throttle at 100 %, a
                // coast at 0 %) would otherwise lie on the plot's frame, half clipped
                if (!double.IsNaN(info.Min)) lo = Math.Min(info.Min, lo);
                if (!double.IsNaN(info.Max)) hi = Math.Max(info.Max, hi);
                double pad = Math.Max(hi - lo, Math.Abs(hi) * 1e-3) * 0.04;
                lo -= pad;
                hi += pad;
                if (!(hi > lo)) hi = lo + 1;
                yMin[i] = groupMin[i] = lo;
                yMax[i] = groupMax[i] = hi;
            }

            if (!g.SharedScales) return;

            // a group's series share the widest of their ranges, taken over those displayed (all of them when none is)
            for (int i = 0; i < Infos.Length; i++)
            {
                int group = Infos[i].Group;
                if (group == 0 || !g.Available(i)) continue;
                bool anyShown = false;
                for (int k = 0; k < Infos.Length; k++)
                    anyShown |= Infos[k].Group == group && g.Displayed(k);
                double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                for (int k = 0; k < Infos.Length; k++)
                {
                    if (Infos[k].Group != group || !g.Available(k) || (anyShown && !g.Displayed(k))) continue;
                    lo = Math.Min(lo, groupMin[k]);
                    hi = Math.Max(hi, groupMax[k]);
                }

                yMin[i] = lo;
                yMax[i] = hi;
            }
        }

        // the ranges each series would have alone, before the groups share theirs
        readonly double[] groupMin = new double[Infos.Length], groupMax = new double[Infos.Length];

        // ---- texts, computed when what they show changes ----

        string statusText = "", summaryText = "", viewText = "";
        double shownViewMin = double.NaN, shownViewWidth = double.NaN;
        bool shownCurrent, shownHold;
        int shownSampled = -1;

        string StatusText()
        {
            bool current = g.PlanIsCurrent;
            if (g.Sampled == shownSampled && current == shownCurrent && g.Hold == shownHold) return statusText;
            shownSampled = g.Sampled;
            shownCurrent = current;
            shownHold = g.Hold;

            if (Plan.Count == 0)
                statusText = Localizer.Format("#MechJeb_NewUI_PsgGraphNoSolution"); //No PSG solution yet: engage the PSG ascent
            else
                statusText = SolutionText(g.Sampled.ToString(), Plan.T0.ToString("F0"), Plan.Tf.ToString("F0"), Plan.PhaseCount.ToString(),
                    current ? null : g.Hold ? "#MechJeb_NewUI_PsgGraphHeld" : "#MechJeb_NewUI_PsgGraphGone");
            return statusText;
        }

        // "Solution 3: MET 0 to 420 s, 5 phases", then " (held, guidance has a newer one)" or " (guidance has none now)" when the
        // solution shown isn't guidance's current one
        static string SolutionText(string sampled, string t0, string tf, string phases, string suffixKey) =>
            Localizer.Format("#MechJeb_NewUI_PsgGraphSolution", sampled, t0, tf, phases) + //Solution <<1>>: MET <<2>> to <<3>> s, <<4>> phases
            (suffixKey == null ? "" : " " + Localizer.Format(suffixKey));

        string ViewText()
        {
            if (view == null) return viewText;
            if (view.Start.Equals(shownViewMin) && view.Span.Equals(shownViewWidth)) return viewText;
            shownViewMin = view.Start;
            shownViewWidth = view.Span;
            viewText = Localizer.Format("#MechJeb_NewUI_PsgGraphView", view.Start.ToString("F0"), (view.Start + view.Span).ToString("F0")); //MET <<1>> to <<2>> s
            return viewText;
        }

        double shownMagnification = double.NaN;
        string zoomText = "";

        // the view's magnification: the Zoom setting's power of 2, or what the wheel made it
        string ZoomText()
        {
            double m = graph == null ? 1 << g.Zoom : graph.View.Magnification;
            if (m.Equals(shownMagnification)) return zoomText;
            shownMagnification = m;
            zoomText = Math.Abs(m - Math.Round(m)) < 0.005 ? "×" + Math.Round(m).ToString("F0") : "×" + m.ToString("F1");
            return zoomText;
        }

        // - and +: the next power of 2 below or above the magnification shown, about the vessel's MET or the view's middle
        void ZoomStep(int d)
        {
            double log = graph == null ? g.Zoom : Math.Log(graph.View.Magnification, 2);
            int z = d > 0 ? (int)Math.Floor(log + 1e-6) + 1 : (int)Math.Ceiling(log - 1e-6) - 1;
            g.Zoom = Mathf.Clamp(z, 0, MechJebModulePSGSolutionGraph.MAX_ZOOM);
            lastZoom = -1;
        }

        // the peaks of the current and pad Solutions: what the limits and the steering reach
        void Summarize()
        {
            var lines = new List<string>();
            if (Plan.Count > 0) lines.Add(Localizer.Format("#MechJeb_NewUI_PsgGraphPeaksCurrent", Peaks(Plan))); //Current: <<1>>
            if (Pad.Count > 0 && !g.PlanIsPad) lines.Add(Localizer.Format("#MechJeb_NewUI_PsgGraphPeaksPad", Peaks(Pad))); //Pad: <<1>>
            summaryText = string.Join("\n", lines);
        }

        string Peaks(SolutionTrace t)
        {
            if (!t.Aero.Atmosphere) return Localizer.Format("#MechJeb_NewUI_PsgGraphNoAtmosphere"); //no atmosphere in the plan
            var parts = new List<string>();
            (double q, double qMet) = g.Peak(t, MechJebModulePSGSolutionGraph.Q_SERIES);
            parts.Add(Localizer.Format("#MechJeb_NewUI_PsgGraphMaxQ", q.ToString("F1"), qMet.ToString("F0"))); //max Q <<1>> kPa at MET <<2>> s
            if (g.Available(MechJebModulePSGSolutionGraph.QALPHA_SERIES))
            {
                (double qa, double qaMet) = g.Peak(t, MechJebModulePSGSolutionGraph.QALPHA_SERIES);
                //max Qα <<1>> % of limit at MET <<2>> s
                parts.Add(Localizer.Format("#MechJeb_NewUI_PsgGraphMaxQAlpha", qa.ToString("F1"), qaMet.ToString("F0")));
            }

            (double aoa, double aoaMet) = g.Peak(t, MechJebModulePSGSolutionGraph.AOA_SERIES);
            parts.Add(Localizer.Format("#MechJeb_NewUI_PsgGraphMaxAoA", aoa.ToString("F1"), aoaMet.ToString("F0"))); //max AoA <<1>>° at MET <<2>> s
            return string.Join(", ", parts);
        }

        // ---- building ----

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            g.ClampSettings();
            graph = null;
            view = null;
            lastSampled = lastPadSampled = lastMask = lastZoom = lastScaleIdx = lastFlownCount = -1;
            lastRightIdx = -2;
            shownWidth = shownPlotHeight = -1;
            dragStartPlotHeight = -1;
            traces = new[] { Plan, Pad };
            // the status, range and peaks texts are made again in the new language
            w.OnRelocalize(() =>
            {
                shownSampled = -1;
                shownViewMin = double.NaN;
                Summarize();
            });

            IPart top = KodeWindow.Row(r);
            w.BoundLabel(top, SolutionText("999", "9999", "9999", "99", "#MechJeb_NewUI_PsgGraphHeld"), StatusText, true);
            KodeWindow.Button(top, "#MechJeb_NewUI_PsgGraphCsv", () => g.ExportCsv()); //CSV

            IPart options = KodeWindow.Row(r);
            KodeWindow.Label(options, "#MechJeb_NewUI_PsgGraphZoom"); //Zoom
            Nudge(w, options, "×256.0", ZoomText, () => ZoomStep(-1), () => ZoomStep(1));
            // the plot's span: shown with the plot only
            w.Visible(w.BoundLabel(options, Localizer.Format("#MechJeb_NewUI_PsgGraphView", "9999", "9999"), ViewText), () => graph != null);
            KodeWindow.FlexibleSpace(options);
            w.Toggle(options, "#MechJeb_NewUI_PsgGraphHold", () => g.Hold, v => g.Hold = v); //Hold

            IPart chips = KodeWindow.FlowWrap(KodeWindow.Row(r), 4);
            for (int i = 0; i < Infos.Length; i++)
            {
                int k = i;
                IPart chip = w.Chip(chips, Infos[i].Label, () => g.Displayed(k), v => g.SetDisplayed(k, v), Infos[i].Color);
                // Qα only with a limit to be a percentage of
                w.Visible(chip, () => g.Available(k));
            }

            BuildScaleCombo(w, r);
            BuildPlot(w, r);
            BuildLegend(w, r);

            IPart summary = w.Wrap(w.BoundLabel(r, () => summaryText, true));
            KodeWindow.ToneText(summary, KodeWindow.Tone.Dim);
            Summarize();

            // the corner grip sizes the window and the plot
            root = r.Node;
            grip = ResizeGrip.Add(w, Resized, ResizeDone);
            ApplySize();
        }

        void BuildPlot(KodeWindow w, IPart r)
        {
            int height = g.PlotHeight;
            builtLabels = LabelsFor(height);
            IPart plotRow = KodeWindow.Insets(KodeWindow.Row(r), 0, 0, 5, 5);
            IPart column = KodeWindow.ObjectName(KodeWindow.TightColumn(plotRow, false), "Plot");
            // the view outlives this window, so a rebuild (a new plot height, a language) keeps the zoom
            if (keptViews.TryGetValue(g, out view)) lastZoom = g.Zoom;
            else
            {
                // a plan has no live end to follow; a reset shows the Zoom setting's span from the start
                view = new ViewportModel(0, 1, 1) { AutoFollow = false, ResetFollows = false };
                keptViews.Add(g, view);
            }

            LineGraph.On(w, column, 512, height, made => FillPlot(w, made), builtLabels, r, view);
        }

        // the drawn plot: its lines and marks and its hover read-out
        void FillPlot(KodeWindow w, LineGraph made)
        {
            graph = made;
            graph.LabelFormat = LineGraph.StepLabel;
            graph.FillsWidth = true;
            graph.AddRightLabels(builtLabels);
            graph.RightLabelsShown = RightShown() >= 0;

            graph.Stages.Source = new Markers(Plan.PhaseBoundaries);
            graph.Stages.color = PhaseColor;
            w.Visible(graph.Stages.gameObject, () => g.ShowPhases);

            nodeLines = Marker("Nodes", new Markers(Plan.NodeBoundaries), NodeColor);
            w.Visible(nodeLines.gameObject, () => g.ShowNodes);
            knotLines = Marker("Knots", new Markers(Plan.Knots), KnotColor);
            w.Visible(knotLines.gameObject, () => g.ShowKnots);

            // the pad Solution first, under the others
            for (int i = 0; i < Infos.Length; i++)
            {
                int k = i;
                SeriesInfo info = Infos[i];
                padLines[i] = Graphs.Fill<DashedLineGraphic>(graph.Plot, "Pad" + i);
                padLines[i].Source = new WindowedSource(new TraceSeries(() => g.PadPlan, g, k));
                padLines[i].color = PadShade(info.Color);
                padLines[i].raycastTarget = false;
                padLines[i].Thickness = PadThickness;
                w.Visible(padLines[i].gameObject, () => g.ShowPad && g.Displayed(k) && !g.PlanIsPad);
            }

            for (int i = 0; i < Infos.Length; i++)
            {
                int k = i;
                SeriesInfo info = Infos[i];
                flownLines[i] = graph.AddSeries(info.Flown.HasValue ? new FlownSeries(this, k) : null, FlownShade(info.Color));
                flownLines[i].Thickness = FlownThickness;
                w.Visible(flownLines[i].gameObject, () => g.ShowFlown && g.Displayed(k));

                planLines[i] = graph.AddSeries(new TraceSeries(() => g.Plan, g, k), info.Color);
                planLines[i].Thickness = PlanThickness;
                w.Visible(planLines[i].gameObject, () => g.ShowCurrent && g.Displayed(k));
            }

            nowLine = Marker("Now", now, NowColor);
            extraMarkers = new[] { nodeLines, knotLines, nowLine };
            BuildHoverReadout();
        }

        /// <summary>The plot's hover read-out (null before the plot is built).</summary>
        public GraphReadout HoverReadout => graph?.Readout;

        // the pointer over the plot: the MET there and, for each displayed quantity, the value of each of its lines shown (the
        // current Solution, the pad one, what was flown once there is a flown track), in its unit, with the line's colour
        void BuildHoverReadout()
        {
            GraphReadout readout = graph.EnableReadout();
            readout.Model.SetX(() => "MET", (b, x) => b.Append(x, 1).Append(" s"));
            for (int i = 0; i < Infos.Length; i++)
            {
                int k = i;
                SeriesInfo info = Infos[i];
                SplitLabel(info.Label, out string name, out string unit);
                Action<CharBuffer, double> format = ValueFormat(unit);
                readout.AddRow(new TraceSeries(() => g.Plan, g, k), name, format, () => g.ShowCurrent && g.Displayed(k), info.Color);
                readout.AddRow(new TraceSeries(() => g.PadPlan, g, k), name + " (pad)", format,
                    () => g.ShowPad && g.Displayed(k) && !g.PlanIsPad, PadShade(info.Color));
                if (info.Flown.HasValue)
                    readout.AddRow(new FlownSeries(this, k), name + " (flown)", format,
                        () => g.ShowFlown && g.Displayed(k) && Flown.Count > 0, FlownShade(info.Color));
            }
        }

        // "Altitude m" → "Altitude", "m"; "Throttle %" → "Throttle", "%"
        internal static void SplitLabel(string label, out string name, out string unit)
        {
            int at = label.IndexOf(" %", StringComparison.Ordinal);
            if (at < 0) at = label.LastIndexOf(' ');
            if (at < 0)
            {
                name = label;
                unit = "";
                return;
            }

            name = label.Substring(0, at);
            unit = label.Substring(at + 1);
        }

        // a value as the read-out writes it, in its unit: distances and speeds in SI, a mass in tonnes, angles and percents to a tenth
        static Action<CharBuffer, double> ValueFormat(string unit)
        {
            switch (unit)
            {
                case "m":
                case "m/s":
                    return (b, v) => b.AppendSI(v, 4).Append(unit);
                case "kg":
                    return (b, v) => b.Append(v / 1000, 3).Append(" t");
                case "°":
                    return (b, v) => b.Append(v, 1).Append('°');
                case "kPa":
                    return (b, v) => b.Append(v, 2).Append(" kPa");
                case "":
                    return (b, v) => b.AppendSI(v, 4);
                default:
                    if (unit.StartsWith("%", StringComparison.Ordinal)) return (b, v) => b.Append(v, 1).Append(' ').Append(unit);
                    return (b, v) => b.AppendSI(v, 4).Append(unit);
            }
        }

        // what each line and mark is, drawn as on the plot; the marks that can be hidden carry their switch
        void BuildLegend(KodeWindow w, IPart r)
        {
            var white = new Color(0.95f, 0.95f, 0.95f);

            IPart lines = KodeWindow.FlowWrap(KodeWindow.Row(r), 10);
            w.Toggle(LegendCell(lines, white, PlanThickness, false), "#MechJeb_NewUI_PsgGraphCurrent", () => g.ShowCurrent, v => g.ShowCurrent = v); //Current solution
            w.Toggle(LegendCell(lines, PadShade(white), PadThickness, false, true), "#MechJeb_NewUI_PsgGraphPad", //Pad solution (the one it lifted off with)
                () => g.ShowPad, v => g.ShowPad = v);
            w.Toggle(LegendCell(lines, FlownShade(white), FlownThickness, false), "#MechJeb_NewUI_PsgGraphFlown", () => g.ShowFlown, v => g.ShowFlown = v); //Flown

            IPart marks = KodeWindow.FlowWrap(KodeWindow.Row(r), 10);
            w.Toggle(LegendCell(marks, PhaseColor, 1, true), "#MechJeb_NewUI_PsgGraphPhases", () => g.ShowPhases, v => g.ShowPhases = v); //Phase start/end
            w.Toggle(LegendCell(marks, NodeColor, 1, true), "#MechJeb_NewUI_PsgGraphNodes", () => g.ShowNodes, v => g.ShowNodes = v); //Node edge
            w.Toggle(LegendCell(marks, KnotColor, 1, true), "#MechJeb_NewUI_PsgGraphKnots", () => g.ShowKnots, v => g.ShowKnots = v); //Collocation point
            LegendItem(marks, NowColor, 1, true, "#MechJeb_NewUI_PsgGraphNow"); //Vessel's MET
        }

        // a swatch then a label, kept together when the row wraps
        static void LegendItem(IPart parent, Color color, float thickness, bool vertical, string text) =>
            KodeWindow.Label(LegendCell(parent, color, thickness, vertical), text);

        static IPart LegendCell(IPart parent, Color color, float thickness, bool vertical, bool dashed = false)
        {
            IPart cell = KodeWindow.Spacing(KodeWindow.NoStretch(KodeWindow.Row(parent)), 4);
            KodeWindow.Picture(cell, 18, 14, "Swatch", swatch =>
            {
                if (dashed)
                {
                    // three dashes, as the plot draws them
                    for (int i = 0; i < 3; i++)
                    {
                        var dash = Graphs.Fill<Image>(swatch, "Dash" + i);
                        dash.color = color;
                        dash.raycastTarget = false;
                        RectTransform d = dash.rectTransform;
                        d.anchorMin = new Vector2(i / 3f, 0.5f);
                        d.anchorMax = new Vector2(i / 3f + 0.2f, 0.5f);
                        d.sizeDelta = new Vector2(0, thickness);
                    }

                    return;
                }

                var bar = Graphs.Fill<Image>(swatch, "Bar");
                bar.color = color;
                bar.raycastTarget = false;
                RectTransform rt = bar.rectTransform;
                if (vertical)
                {
                    rt.anchorMin = new Vector2(0.5f, 0);
                    rt.anchorMax = new Vector2(0.5f, 1);
                    rt.sizeDelta = new Vector2(Math.Max(thickness, 1.5f), 0);
                }
                else
                {
                    rt.anchorMin = new Vector2(0, 0.5f);
                    rt.anchorMax = new Vector2(1, 0.5f);
                    rt.sizeDelta = new Vector2(0, thickness);
                }
            });
            return cell;
        }

        LineSeriesGraphic Marker(string name, IGraphSource source, Color color)
        {
            var m = Graphs.Fill<LineSeriesGraphic>(graph.Plot, name);
            m.VerticalMarkers = true;
            m.Thickness = 1;
            m.color = color;
            m.raycastTarget = false;
            m.Source = source;
            return m;
        }

        /// <summary>[−] value [+] on a value the window computes: a stepper without a field.</summary>
        static void Nudge(KodeWindow w, IPart parent, string template, Func<string> value, Action minus, Action plus)
        {
            IPart row = KodeWindow.Row(parent);
            KodeWindow.Spacing(KodeWindow.NoStretch(row), 1);
            KodeWindow.Button(row, "-", minus);
            IPart t = w.BoundLabel(row, template, value);
            KodeWindow.AlignCenter(t);
            KodeWindow.Button(row, "+", plus);
        }

        // ---- the drop-downs above the plot: the displayed series, whose Y labels are shown on the left and on the right ----

        readonly List<int> scaleSeries = new List<int>();
        string[] scaleNames, rightNames;
        int scaleNamesMask = -1;

        string[] ScaleNames()
        {
            int mask = g.ShownMask;
            if (mask == scaleNamesMask) return scaleNames;
            scaleNamesMask = mask;

            scaleSeries.Clear();
            for (int i = 0; i < Infos.Length; i++)
                if (g.Displayed(i)) scaleSeries.Add(i);

            scaleNames = new string[scaleSeries.Count];
            rightNames = new string[scaleSeries.Count + 1];
            rightNames[0] = KodeWindow.Loc("#MechJeb_Flightrecord_Label5"); //None
            for (int i = 0; i < scaleNames.Length; i++)
                rightNames[i + 1] = scaleNames[i] = Infos[scaleSeries[i]].Label;
            // the Y labels must belong to a displayed series
            if (scaleSeries.Count > 0 && !scaleSeries.Contains(g.ScaleIdx)) g.ScaleIdx = scaleSeries[0];
            return scaleNames;
        }

        int ScalePosition()
        {
            ScaleNames();
            int p = scaleSeries.IndexOf(g.ScaleIdx);
            return p < 0 ? 0 : p;
        }

        string[] RightNames()
        {
            ScaleNames();
            return rightNames;
        }

        // 0 is None
        int RightPosition()
        {
            ScaleNames();
            return scaleSeries.IndexOf(g.RightScaleIdx) + 1;
        }

        // a row of its own above the plot, as the Flight Recorder's: the left Y labels' drop-down on the left, the right labels'
        // one on the right, the Shared scales switch in the middle. The two sides take equal shares of the row (no preferred
        // width of their own), so the switch is centred
        void BuildScaleCombo(KodeWindow w, IPart r)
        {
            // the left Y labels' drop-down on the left, the right labels' one on the right, the Shared scales switch in the
            // middle: the two sides take equal shares of the row, so the switch is centred
            IPart axisRow = KodeWindow.ObjectName(KodeWindow.Row(r), "AxisRow");
            IPart leftSide = KodeWindow.EqualShare(KodeWindow.ObjectName(KodeWindow.Row(axisRow), "LeftAxis"));
            IPart leftPick = KodeWindow.NoStretch(KodeWindow.Row(leftSide));
            w.Combo(leftPick, ScalePosition, i => g.ScaleIdx = scaleSeries[i], ScaleNames, out _, "#MechJeb_NewUI_Label_LeftScale", //Left scale
                flexible: false, dots: i => Infos[scaleSeries[i]].Color);
            w.Visible(leftPick, () => ScaleNames().Length > 0);

            KodeWindow.NoGrow(w.SwitchRow(axisRow, "#MechJeb_Flightrecord_checkbox32", () => g.SharedScales, v => g.SharedScales = v)); //Shared scales

            // the right labels: none, or one of the displayed series
            IPart rightSide = KodeWindow.PackRight(KodeWindow.EqualShare(KodeWindow.ObjectName(KodeWindow.Row(axisRow), "RightAxis")));
            IPart rightPick = KodeWindow.NoStretch(KodeWindow.Row(rightSide));
            w.Combo(rightPick, RightPosition, i => g.RightScaleIdx = i == 0 ? -1 : scaleSeries[i - 1], RightNames, out _,
                "#MechJeb_NewUI_Label_RightScale", flexible: false, dots: i => i == 0 ? Color.clear : Infos[scaleSeries[i - 1]].Color); //Right scale
            w.Visible(rightPick, () => ScaleNames().Length > 0);
            w.OnRelocalize(() => scaleNamesMask = -1);
        }
    }
}
