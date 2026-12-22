// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    public static class Graphs
    {
        static Texture2D VerticalGradient(Color bottom, Color top, int h = 64)
        {
            var t = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++) t.SetPixel(0, y, Color.Lerp(bottom, top, y / (h - 1f)));
            t.Apply();
            return t;
        }

        /// <summary>A fixed-size layout cell; children are positioned by anchors (no layout group: redraws never relayout).</summary>
        public static RectTransform Surface(UIObject parent, float width, float height, string name = "Surface")
        {
            UIEmpty cell = parent.Add<UIEmpty>(name);
            cell.Finish();
            var le = cell.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.preferredHeight = height;
            return cell.rectTransform;
        }

        public static T Fill<T>(RectTransform parent, string name) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return go.AddComponent<T>();
        }

        /// <summary>Unity's DefaultControls scrollbar, moved to the UI layer (DefaultControls creates on layer 0).</summary>
        public static Scrollbar HorizontalScrollbar(UIObject parent)
        {
            var res = new DefaultControls.Resources();
            Theme th = Theme.Current ?? Theme.KodeDefault();
            res.background = th.Box.Normal;
            res.standard = th.Button.Normal;
            GameObject go = DefaultControls.CreateScrollbar(res);
            go.transform.SetParent(parent.rectTransform, false);
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = parent.gameObject.layer;
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1;
            le.preferredHeight = 14;
            return KodeWindow.NoSelect(go.GetComponent<Scrollbar>());
        }

        public static RawImage Background(RectTransform surface, Color bottom, Color top)
        {
            var img = Fill<RawImage>(surface, "Background");
            img.texture = OwnedTextures.Own(img, VerticalGradient(bottom, top));
            img.raycastTarget = false;
            return img;
        }
    }

    /// <summary>
    /// MechJebModuleFlightRecorderGraph's drawing, retained: background gradient, one mesh per series,
    /// stage markers, Y scale labels at round values, horizontal scrollbar + follow toggle. Call Refresh() when data changed (10 Hz).
    /// The X axis is a <see cref="ViewportModel"/> (<see cref="View"/>): the host gives it the data's range and the span its scale
    /// controls pick; the wheel over the plot zooms about the pointer, a drag pans, a double-click resets, and the scrollbar and
    /// the follow toggle are views of it. Refresh again when <see cref="ViewMoved"/>. <see cref="EnableRanges"/> adds a range and
    /// marked points on the same axis (<see cref="RangeModel"/>), drawn over the plot.
    /// </summary>
    public class LineGraph
    {
        public readonly RectTransform Plot;
        public readonly List<LineSeriesGraphic> Series = new List<LineSeriesGraphic>();
        public readonly LineSeriesGraphic Stages;
        readonly LabelColumn yLabels;
        readonly Layout area;
        readonly float builtHeight;
        const float LabelHeight = 18;

        /// <summary>The Y labels on the right of the plot, for a second graph: null until AddRightLabels.</summary>
        public RectTransform RightLabels => rightLabels?.Column;
        LabelColumn rightLabels;
        public readonly Scrollbar Scroll;

        /// <summary>The X axis's window over the data: what the plot shows, and what the pointer pans and zooms.</summary>
        public readonly ViewportModel View;

        /// <summary>The plot's pointer input (wheel, drag, double-click) on the view.</summary>
        public readonly ViewportInput Input;

        /// <summary>The range and points picked on the plot: null until <see cref="EnableRanges"/>.</summary>
        public RangeModel Ranges { get; private set; }

        /// <summary>The range and points' graphics: null until <see cref="EnableRanges"/>.</summary>
        public RangeOverlay RangeOverlay { get; private set; }

        public bool Follow
        {
            get => View.Follow;
            set => View.Follow = value;
        }

        public double VisibleWidth => View.Span;  // data units across the plot
        public double DataMaxX => View.DataMax;   // rightmost data x
        public double ViewMin => View.Start;      // left edge of the view

        int refreshedMove = -1;

        /// <summary>A pan, zoom or reset moved the view since the last Refresh: refresh now, the series are drawn with the old
        /// window. The data growing is not a move: the host's own refresh rate covers it.</summary>
        public bool ViewMoved => View.MoveVersion != refreshedMove;

        /// <summary>
        /// Writes a Y label: the text to fill, the value and the step between labels (0 when the range has no ticks). Null: the
        /// value in SI with the significant figures that tell neighbours apart, 3 at least.
        /// </summary>
        public Action<CharText, double, double> LabelFormat;

        /// <summary>
        /// A LabelFormat at the precision of the step between labels: whole numbers for a step of 1 or more, as many decimals as
        /// a smaller step needs, and k or M for large values (90, 80 … rather than 90.0, 80.0; 100 k, 90 k rather than 100 k, 90.0 k).
        /// </summary>
        public static void StepLabel(CharText t, double v, double step)
        {
            double unit = Math.Abs(step) >= 1e6 ? 1e6 : Math.Abs(step) >= 1e3 ? 1e3 : 1;
            double scaled = step > 0 ? step / unit : 0.1;
            int decimals = Math.Max(0, (int)Math.Ceiling(-Math.Log10(scaled) - 1e-9));
            t.Append(v / unit, decimals);
            if (unit == 1e6) t.Append(" M");
            else if (unit == 1e3) t.Append(" k");
        }

        readonly RectTransform frame;

        /// <param name="scrollbarParent">Where the scrollbar row goes (null: under the plot, indented past the Y labels).
        /// The Flight Recorder passes its window, so the scrollbar spans it as in IMGUI.</param>
        /// <param name="labelCount">The most Y labels shown: how many the height has room for.</param>
        /// <param name="view">The X axis's viewport, which a host keeps across rebuilds to keep the zoom (null: a new one,
        /// following the data's end).</param>
        public LineGraph(KodeWindow w, UIObject parent, float width, float height, int labelCount = 5, UIObject scrollbarParent = null,
            ViewportModel view = null) : this(w, parent, width, height, labelCount, scrollbarParent, view ?? FollowingView(), null)
        {
        }

        /// <summary>
        /// A graph in a part: a canvas node on its viewport, drawn as the constructor's. A page doesn't show it: what a window says of its
        /// data besides belongs on parts of its own.
        /// </summary>
        /// <param name="drawn">Fills the graph once it is drawn (its series, its read-out, what follows it), so never in a headless
        /// window.</param>
        /// <param name="scrollbarParent">Where the scrollbar row goes (null: under the plot, indented past the Y labels).</param>
        /// <param name="labelCount">The most Y labels shown: how many the height has room for.</param>
        /// <param name="view">The X axis's viewport, which a host keeps across rebuilds to keep the zoom (null: a new one,
        /// following the data's end).</param>
        public static IPart On(KodeWindow w, IPart parent, float width, float height, Action<LineGraph> drawn, int labelCount = 5,
            IPart scrollbarParent = null, ViewportModel view = null)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            view = view ?? FollowingView();
            LineGraph made = null;
            // KodeKit's own always: the caller draws on the graph it is given (SpecKinds.NotRouted)
            IPart part = KodeWindow.Render(SpecRecorders.Canvas(parent, view), new SpecArgs
            {
                Build = (ui, n) =>
                {
                    made = new LineGraph(w, ui, width, height, labelCount, KodeWindow.UI(scrollbarParent), view, n);
                    return made.area.gameObject;
                }
            }, true);
            if (made != null) drawn?.Invoke(made);
            return part;
        }

        static ViewportModel FollowingView() => new ViewportModel(0, 0, 100) { Follow = true };

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        LineGraph(KodeWindow w, UIObject parent, float width, float height, int labelCount, UIObject scrollbarParent, ViewportModel view, SpecNode from)
        {
            View = view;
            // its description's label: the window's title unless the host named the graph
            if (string.IsNullOrEmpty(View.Label)) View.Label = w.Behaviour.Frame.Label;
            area = KodeWindow.BuildRow(parent);
            // the plot's row is the graph's node (its viewport is the model); the scrollbar row and follow switch under it are their own
            w.Recorded(from, parent, area.gameObject, SpecKinds.Canvas, View);
            // Y labels column, fixed width, absolute positions
            RectTransform labels = Graphs.Surface(area, 70, height, "YLabels");
            builtHeight = height;
            Plot = Graphs.Surface(area, width, height, "Plot");
            Plot.gameObject.AddComponent<RectMask2D>();
            backdrop = Graphs.Background(Plot, new Color(0.15f, 0.25f, 0.45f), new Color(0.02f, 0.02f, 0.08f));
            // GUILayout.Box's border around the plot, kept above the series (AddSeries moves it back on top)
            var outline = Graphs.Fill<Image>(Plot, "Frame");
            outline.sprite = Sprites.Outline;
            outline.type = Image.Type.Sliced;
            outline.color = new Color(0.30f, 0.32f, 0.35f, 1f);
            outline.raycastTarget = false;
            frame = outline.rectTransform;

            // under the series: takes the pointer for the view (the background and the series don't raycast)
            Input = ViewportInput.Add(Plot, View);

            Stages = Graphs.Fill<LineSeriesGraphic>(Plot, "Stages");
            Stages.VerticalMarkers = true;
            Stages.Thickness = 1;
            Stages.color = new Color(0.5f, 0.5f, 0.5f);
            Stages.raycastTarget = false;

            yLabels = new LabelColumn(labels, labelCount, height, false);

            Layout bottom = KodeWindow.Row(scrollbarParent ?? parent);
            if (scrollbarParent == null) KodeWindow.Space(bottom, 74);
            Scroll = Graphs.HorizontalScrollbar(bottom);
            Scroll.onValueChanged.AddListener(v => View.ScrollTo(v, KodeWindow.Pointer));
            // the follow toggle has no text: keep it to its box, so the scrollbar gets all the spare width
            Toggle follow = w.Named(w.Toggle(bottom, "", () => View.Follow, SetFollow), KodeKitHost.LocPrefix + "Label_FollowEnd"); //Follow the end
            var followCell = follow.transform.parent.GetComponent<LayoutElement>() ?? follow.transform.parent.gameObject.AddComponent<LayoutElement>();
            followCell.flexibleWidth = 0;
            w.AddSync(Tick);
        }

        // on, the view goes to the data's end; off, it stays where it is
        void SetFollow(bool on)
        {
            // after the move to the end: without AutoFollow (the PSG window) the move itself would leave Follow off
            if (on) View.Key(ViewportKey.End, KodeWindow.Pointer);
            View.Follow = on;
        }

        /// <summary>
        /// A range and marked points on the X axis (a host keeps the model across rebuilds as it keeps the view; it must be on this
        /// graph's <see cref="View"/>; null: a new one). Over the plot, a right drag selects a range (from the body: moves it; from
        /// an end: moves that end), a left drag on an end or a point moves it (elsewhere it pans), a right click marks a point or
        /// removes the one under it. Drawn as a shaded band with its two ends and a line per point, kept in place each frame.
        /// </summary>
        public RangeModel EnableRanges(RangeModel ranges = null)
        {
            if (Ranges != null) return Ranges;
            if (ranges != null && ranges.View != View) throw new ArgumentException("the range model is on another viewport", nameof(ranges));
            Ranges = ranges ?? new RangeModel(View);
            if (string.IsNullOrEmpty(Ranges.Label)) Ranges.Label = View.Label;
            Input.Ranges = Ranges;
            RangeOverlay = new RangeOverlay(Plot, Input.transform, Ranges);
            frame.SetAsLastSibling();
            return Ranges;
        }

        /// <summary>The hover read-out: null until <see cref="EnableReadout"/>.</summary>
        public GraphReadout Readout { get; private set; }

        /// <summary>
        /// A hover read-out (<see cref="GraphReadout"/>): while the pointer rests or moves over the plot with no button held, a
        /// cursor line at it and a card beside it with the X there and the value of each series the host adds
        /// (<see cref="GraphReadout.AddRow"/>), read on this graph's <see cref="View"/>, so zoomed and panned too.
        /// </summary>
        public GraphReadout EnableReadout()
        {
            if (Readout != null) return Readout;
            Readout = new GraphReadout(this, new GraphReadoutModel(View));
            Input.Readout = Readout;
            frame.SetAsLastSibling();
            return Readout;
        }

        readonly RawImage backdrop;
        CanvasGroup yLabelsGroup;

        static LayoutElement SizeOf(RectTransform cell) => cell.GetComponent<LayoutElement>();

        /// <summary>The width the plot asks for (its row may give it more: <see cref="FillsWidth"/>).</summary>
        public float PlotWidth
        {
            get => SizeOf(Plot).preferredWidth;
            set => SizeOf(Plot).preferredWidth = value;
        }

        /// <summary>The height of the plot and of the Y labels beside it.</summary>
        public float PlotHeight
        {
            get => SizeOf(Plot).preferredHeight;
            set
            {
                SizeOf(Plot).preferredHeight = SizeOf(yLabels.Column).preferredHeight = value;
                if (rightLabels != null) SizeOf(rightLabels.Column).preferredHeight = value;
            }
        }

        /// <summary>Whether the plot takes the width its row has left.</summary>
        public bool FillsWidth
        {
            get => SizeOf(Plot).flexibleWidth > 0;
            set => SizeOf(Plot).flexibleWidth = value ? 1 : -1;
        }

        /// <summary>What is drawn behind the series, stretched over the plot (a gradient unless the host gives its own).</summary>
        public Texture Backdrop
        {
            get => backdrop.texture;
            set
            {
                if (backdrop.texture != value) backdrop.texture = value;
            }
        }

        /// <summary>Whether the left Y labels are drawn; they keep their room when not.</summary>
        public bool YLabelsShown
        {
            get => yLabelsGroup == null || yLabelsGroup.alpha > 0;
            set
            {
                if (yLabelsGroup == null)
                {
                    yLabelsGroup = yLabels.Column.gameObject.AddComponent<CanvasGroup>();
                    yLabelsGroup.interactable = yLabelsGroup.blocksRaycasts = false;
                }
                float alpha = value ? 1 : 0;
                if (yLabelsGroup.alpha != alpha) yLabelsGroup.alpha = alpha;
            }
        }

        /// <summary>Whether the right Y labels (<see cref="AddRightLabels"/>) are there; the plot takes their room when not.</summary>
        public bool RightLabelsShown
        {
            get => rightLabels != null && rightLabels.Column.gameObject.activeSelf;
            set
            {
                if (rightLabels != null && rightLabels.Column.gameObject.activeSelf != value) rightLabels.Column.gameObject.SetActive(value);
            }
        }

        /// <summary>A second column of Y labels on the right of the plot, for another graph's range: see RefreshRight.</summary>
        public RectTransform AddRightLabels(int labelCount)
        {
            RectTransform column = Graphs.Surface(area, 70, builtHeight, "YLabelsRight");
            rightLabels = new LabelColumn(column, labelCount, builtHeight, true);
            return column;
        }

        /// <summary>The right labels for this Y range, in this colour (no allocation in steady state).</summary>
        public void RefreshRight(double yMin, double yMax, Color color)
        {
            if (rightLabels == null) return;
            rightLabels.Show(yMin, yMax, LabelFormat);
            rightLabels.Tint(color);
        }

        /// <summary>A series, drawn over the view's window up to the plot's edges (see <see cref="WindowedSource"/>).</summary>
        public LineSeriesGraphic AddSeries(IGraphSource source, Color color)
        {
            var g = Graphs.Fill<LineSeriesGraphic>(Plot, "Series" + Series.Count);
            g.Source = source == null ? null : new WindowedSource(source);
            g.color = color;
            g.raycastTarget = false;
            Series.Add(g);
            frame.SetAsLastSibling();
            return g;
        }

        /// <summary>Update the view window and Y range, redraw the meshes and labels. No allocation in steady state. After a move of
        /// the view (<see cref="ViewMoved"/>: a pan, zoom or reset) every mesh is rebuilt in the next frame, so it shows at once;
        /// otherwise (the data grew) one per frame, as before.</summary>
        public void Refresh(double yMin, double yMax)
        {
            bool moved = ViewMoved;
            refreshedMove = View.MoveVersion;
            Scroll.SetValueWithoutNotify((float)View.ScrollValue);
            float size = (float)View.ScrollSize;
            if (Scroll.size != size) Scroll.size = size;

            foreach (LineSeriesGraphic s in Series) Apply(s, yMin, yMax);
            Apply(Stages, 0, 1);
            if (moved)
            {
                foreach (LineSeriesGraphic s in Series) s.SetVerticesDirty();
                Stages.SetVerticesDirty();
                pending = 0;
            }
            else pending = Series.Count + 1;

            yLabels.Show(yMin, yMax, LabelFormat);
        }

        static readonly int[] stepMultiples = { 1, 2, 5 };

        // a column of Y labels beside the plot: right-aligned against its left edge, or left-aligned against its right edge
        sealed class LabelColumn
        {
            public readonly RectTransform Column;
            readonly CharText[] chars;
            readonly TMP_Text[] texts;
            readonly RectTransform[] cells;
            readonly float builtHeight;
            readonly bool right;
            double labelledMin = double.NaN, labelledMax = double.NaN;
            float labelledHeight = -1;

            public LabelColumn(RectTransform column, int count, float builtHeight, bool right)
            {
                Column = column;
                this.builtHeight = builtHeight;
                this.right = right;
                chars = new CharText[count];
                texts = new TMP_Text[count];
                cells = new RectTransform[count];
                for (int i = 0; i < count; i++)
                {
                    // the column is a KodeUI UIEmpty without layout group: Show() places the cells, from the bottom
                    UIText t = KodeWindow.LiveLabel(column.GetComponent<UIObject>(), "-000.0 k", false);
                    RectTransform cell = (RectTransform)t.transform.parent;
                    cell.anchorMin = cell.anchorMax = new Vector2(right ? 0 : 1, 0);
                    cell.pivot = new Vector2(right ? 0 : 1, 0.5f);
                    cell.sizeDelta = new Vector2(66, LabelHeight);
                    t.tmpText.alignment = right ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
                    chars[i] = new CharText(t.tmpText);
                    texts[i] = t.tmpText;
                    cells[i] = cell;
                }
            }

            // A label at each whole multiple of the step in the range. The cells left over are hidden. A range with no
            // extent, or one that is not a number, has one label: its lower limit.
            public void Show(double yMin, double yMax, Action<CharText, double, double> format)
            {
                float height = Column.rect.height > 0 ? Column.rect.height : builtHeight;
                if (yMin.Equals(labelledMin) && yMax.Equals(labelledMax) && height == labelledHeight) return;
                labelledMin = yMin;
                labelledMax = yMax;
                labelledHeight = height;

                double range = yMax - yMin;
                bool ticked = Ticks(yMin, yMax, chars.Length, out double step, out double first, out int count, out int sigFigs);
                if (!ticked) count = Math.Min(1, chars.Length);

                for (int i = 0; i < chars.Length; i++)
                {
                    GameObject cell = cells[i].gameObject;
                    if (cell.activeSelf != i < count) cell.SetActive(i < count);
                    if (i >= count) continue;

                    double v = ticked ? (first + i) * step : yMin;
                    // centred on its tick, an end label would stick out over the rows around the plot
                    float y = ticked ? (float)((v - yMin) / range) * height : 0;
                    cells[i].anchoredPosition = new Vector2(right ? 4 : -4, Mathf.Clamp(y, LabelHeight / 2, height - LabelHeight / 2));
                    if (format != null) format(chars[i].Clear(), v, ticked ? step : 0);
                    else chars[i].Clear().AppendSI(v, sigFigs);
                    chars[i].Commit();
                }
            }

            public void Tint(Color color)
            {
                foreach (TMP_Text t in texts)
                    if (t.color != color) t.color = color;
            }
        }

        /// <summary>
        /// The round values of a range: count of them, from first × step up, one step apart. The step is the smallest
        /// 1, 2 or 5 × 10^n that gives no more than cells values. sigFigs is how many significant figures tell two
        /// neighbours apart, 3 at least. False, with no value, when the range has no extent or
        /// is not a number.
        /// </summary>
        internal static bool Ticks(double yMin, double yMax, int cells, out double step, out double first, out int count, out int sigFigs)
        {
            step = first = 0;
            count = 0;
            sigFigs = 3;
            double range = yMax - yMin;
            if (cells < 1 || !(range > 0) || double.IsInfinity(range)) return false;

            double ticks = 0;
            int exponent = (int)Math.Floor(Math.Log10(range / cells));
            for (bool found = false;; exponent++)
            {
                double magnitude = Math.Pow(10, exponent);
                foreach (int multiple in stepMultiples)
                {
                    step = magnitude * multiple;
                    // the tolerance keeps a limit that is a multiple of the step, short of it by a rounding error:
                    // that error grows with how far the range is from zero, in steps
                    double tolerance = Math.Max(1e-6, 1e-12 * Math.Max(Math.Abs(yMin), Math.Abs(yMax)) / step);
                    first = Math.Ceiling(yMin / step - tolerance);
                    ticks = Math.Floor(yMax / step + tolerance) - first + 1;
                    found = ticks <= cells;
                    if (found) break;
                }
                if (found) break;
            }

            count = (int)Math.Max(ticks, 0);
            // the figures that reach from the largest value's first one down to the step's
            double largest = Math.Max(Math.Abs(first), Math.Abs(first + count - 1)) * step;
            if (largest > 0) sigFigs = Mathf.Clamp((int)Math.Floor(Math.Log10(largest) + 1e-9) - exponent + 1, 3, 15);
            return true;
        }

        void Apply(LineSeriesGraphic s, double yMin, double yMax)
        {
            s.XMin = View.Start;
            s.XMax = View.End;
            s.YMin = yMin;
            s.YMax = yMax;
            if (s.Source is WindowedSource ws) ws.SetWindow(View.Start, View.End);
        }

        // after a Refresh, one series is rebuilt per frame instead of all at once (spreads the mesh cost)
        int pending;

        /// <summary>Called every frame (registered as a window sync).</summary>
        void Tick()
        {
            RangeOverlay?.Sync();
            if (pending <= 0) return;
            pending--;
            (pending < Series.Count ? Series[pending] : Stages).SetVerticesDirty();
        }
    }

    /// <summary>
    /// A series as a graphic over a window of X reads it: the points inside the window, with a point on each of the window's
    /// edges interpolated from the two points around it, so a zoomed line runs to the plot's edges instead of stopping at the
    /// first and last point inside. The points are taken as the graphics take them: from the first at or after the window's
    /// start, up to the first after its end. The window is read when the graphic asks for <see cref="Count"/>, at its rebuild,
    /// so points added since are included. No allocation.
    /// </summary>
    public sealed class WindowedSource : IGraphSource
    {
        public readonly IGraphSource Inner;
        double xMin = double.NegativeInfinity, xMax = double.PositiveInfinity;
        int first, end;              // the inner points shown: first .. end - 1
        bool leftEdge, rightEdge;    // an interpolated point before first, after end - 1
        double leftY, rightX, rightY;

        public WindowedSource(IGraphSource inner) => Inner = inner;

        public void SetWindow(double min, double max)
        {
            xMin = min;
            xMax = max;
        }

        public int Count
        {
            get
            {
                int n = Inner.Count;
                first = 0;
                while (first < n && Inner.X(first) < xMin) first++;
                end = first;
                while (end < n && Inner.X(end) <= xMax) end++;
                leftEdge = first > 0 && first < n;
                if (leftEdge) leftY = Lerp(first - 1, first, xMin);
                rightEdge = end < n && end > 0;
                // a hair inside the end: on it, float rounding can put the point past the plot's edge, where the graphic stops
                rightX = xMax - (xMax - xMin) * 1e-6;
                if (rightEdge) rightY = Lerp(end - 1, end, rightX);
                return end - first + (leftEdge ? 1 : 0) + (rightEdge ? 1 : 0);
            }
        }

        double Lerp(int a, int b, double x)
        {
            double xa = Inner.X(a), xb = Inner.X(b), ya = Inner.Y(a), yb = Inner.Y(b);
            if (!(xb > xa)) return yb;
            return ya + (yb - ya) * (x - xa) / (xb - xa);
        }

        public double X(int i)
        {
            if (leftEdge)
            {
                if (i == 0) return xMin;
                i--;
            }

            return i < end - first ? Inner.X(first + i) : rightX;
        }

        public double Y(int i)
        {
            if (leftEdge)
            {
                if (i == 0) return leftY;
                i--;
            }

            return i < end - first ? Inner.Y(first + i) : rightY;
        }
    }

    /// <summary>A graphic that draws nothing and takes the pointer: a plot's input area.</summary>
    public sealed class RaycastArea : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
    }

    /// <summary>
    /// The pointer on a <see cref="ViewportModel"/>: over its rect, the wheel zooms about the pointer, a drag pans (the data
    /// value grabbed stays under the pointer), a double-click resets. It takes the drag, so a drag on the plot doesn't move the
    /// window. Keys are not routed: in flight every key a graph would use is a flight or camera key.
    /// With a <see cref="RangeModel"/> (<see cref="Ranges"/>): a right drag selects a range, or moves it or one of its ends when
    /// it starts on them; a left drag that starts on an end or a point moves it, and pans elsewhere; a right click marks a point
    /// or removes the one under it. While the right button is held on the plot, KSP's camera controls are locked: KSP orbits its
    /// camera on a right drag even over a window (its hover lock leaves the cameras alone). The lock and a right-button range drag
    /// end with the button's release, and also in the first frame the button is found up or the game loses focus: a release
    /// outside the game (Alt-Tab mid-drag) sends uGUI no pointer-up, and the lock would keep the camera and its keys from flight.
    /// </summary>
    public sealed class ViewportInput : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler,
        IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public ViewportModel View;

        /// <summary>The hover read-out the pointer drives (null: none).</summary>
        public GraphReadout Readout;

        /// <summary>The range and points the pointer picks (null: none, the right button does nothing).</summary>
        public RangeModel Ranges;

        RectTransform rt;
        double grabbed;
        string lockId;
        bool rightRange; // the range drag in progress is the right button's

        /// <summary>A drag is panning the view.</summary>
        public bool Dragging { get; private set; }

        /// <summary>A drag is moving or drawing the range, or moving a point.</summary>
        public bool DraggingRange { get; private set; }

        /// <summary>KSP's camera controls are locked (the right button is held on the plot).</summary>
        public bool CameraLocked { get; private set; }

        /// <summary>The last wheel delta seen (for tests: what one notch gives on this machine).</summary>
        public float LastWheel { get; private set; }

        public static ViewportInput Add(RectTransform plot, ViewportModel view)
        {
            var area = Graphs.Fill<RaycastArea>(plot, "ViewportInput");
            area.color = Color.clear;
            ViewportInput input = area.gameObject.AddComponent<ViewportInput>();
            input.View = view;
            input.rt = area.rectTransform;
            return input;
        }

        /// <summary>Where a screen point falls across the rect: 0 at its left edge, 1 at its right (not clamped).</summary>
        public double Fraction(Vector2 screen, Camera eventCam)
        {
            if (eventCam == null)
            {
                // events without a camera (e.g. sent by code) on a ScreenSpaceCamera canvas: use the canvas camera
                Canvas root = GetComponentInParent<Canvas>().rootCanvas;
                if (root.renderMode != RenderMode.ScreenSpaceOverlay) eventCam = root.worldCamera;
            }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, eventCam, out Vector2 local);
            Rect r = rt.rect;
            return r.width > 0 ? (local.x - r.xMin) / r.width : 0.5;
        }

        public void OnScroll(PointerEventData e)
        {
            LastWheel = e.scrollDelta.y;
            View.Wheel(e.scrollDelta.y, Math.Max(0, Math.Min(1, Fraction(Displays.Pointer(e.position), e.enterEventCamera))), KodeWindow.Pointer);
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right && Ranges != null) LockCamera(true);
            Readout?.Press(true);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right) LockCamera(false);
            Readout?.Press(false);
        }

        public void OnPointerEnter(PointerEventData e) => Readout?.Enter(Displays.Pointer(e.position));

        public void OnPointerExit(PointerEventData e) => Readout?.Exit();

        public void OnBeginDrag(PointerEventData e)
        {
            // a drag left over from one that never ended must not steer this one
            DraggingRange = Dragging = rightRange = false;
            bool right = e.button == PointerEventData.InputButton.Right;
            if (Ranges != null && (right || e.button == PointerEventData.InputButton.Left) &&
                Ranges.BeginDrag(Fraction(Displays.Pointer(e.pressPosition), e.pressEventCamera), right, KodeWindow.Pointer))
            {
                DraggingRange = true;
                rightRange = right;
                Watch();
                OnDrag(e);
                return;
            }

            if (e.button != PointerEventData.InputButton.Left) return;
            Dragging = true;
            grabbed = View.FromFraction(Fraction(Displays.Pointer(e.pressPosition), e.pressEventCamera));
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Displays.SameDisplay(e)) return;
            Vector2 at = Displays.Pointer(e.position);
            if (DraggingRange)
            {
                Ranges.DragTo(Fraction(at, e.pressEventCamera), KodeWindow.Pointer);
                return;
            }

            if (!Dragging) return;
            View.PanTo(grabbed - Fraction(at, e.pressEventCamera) * View.Span, KodeWindow.Pointer);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (DraggingRange) Ranges.EndDrag();
            DraggingRange = rightRange = false;
            Dragging = false;
            Watch();
        }

        // the right button found up with the lock held (released outside the game): let the camera go, end the right drag. A small
        // component of its own, enabled only while the right button holds the lock or a range drag: a graph runs nothing per frame
        // otherwise (this one's handlers need it enabled)
        sealed class RightRelease : MonoBehaviour
        {
            internal ViewportInput Owner;

            void Update()
            {
                if (Owner == null) enabled = false;
                else if (!PointerInput.Button(1)) Owner.ReleaseRight();
            }
        }

        RightRelease watch;

        void Watch()
        {
            bool on = CameraLocked || rightRange;
            if (watch == null)
            {
                if (!on) return;
                watch = gameObject.AddComponent<RightRelease>();
                watch.Owner = this;
            }
            if (watch.enabled != on) watch.enabled = on;
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus) ReleaseRight();
        }

        void ReleaseRight()
        {
            if (rightRange)
            {
                Ranges?.EndDrag();
                DraggingRange = rightRange = false;
            }

            LockCamera(false);
            Watch();
        }

        public void OnPointerClick(PointerEventData e)
        {
            // uGUI clicks after a drag that ended on the object it started on: that was a drag, not a click
            if (e.dragging) return;
            if (e.button == PointerEventData.InputButton.Left && e.clickCount == 2) View.Reset(KodeWindow.Pointer);
            else if (e.button == PointerEventData.InputButton.Right && Ranges != null)
                Ranges.Click(Fraction(Displays.Pointer(e.position), e.pressEventCamera), KodeWindow.Pointer);
        }

        void LockCamera(bool on)
        {
            if (on == CameraLocked) return;
            lockId = lockId ?? "KodeKit.ViewportInput." + GetInstanceID();
            if (on) InputLockManager.SetControlLock(ControlTypes.CAMERACONTROLS, lockId);
            else InputLockManager.RemoveControlLock(lockId);
            CameraLocked = on;
            Watch();
        }

        void OnDisable()
        {
            Readout?.Exit();
            if (DraggingRange) Ranges?.EndDrag();
            DraggingRange = rightRange = false;
            Dragging = false;
            LockCamera(false);
            Watch();
        }
    }

    /// <summary>
    /// A <see cref="RangeModel"/> drawn on a plot: the range as a shaded band between two edge lines, each point as a line (the
    /// active one brighter and wider). Placed by anchors from the model's viewport, so a pan or zoom moves them with the data;
    /// what lies outside the window is hidden. <see cref="Sync"/> runs every frame and does nothing (no allocation) until the
    /// model, its viewport or the plot's width changed. It also keeps the model's pick distance at <see cref="PickPixels"/>.
    /// </summary>
    public sealed class RangeOverlay
    {
        public readonly RangeModel Model;
        public readonly RectTransform Plot;
        public readonly Image Fill;
        public readonly RectTransform StartLine, EndLine;
        readonly List<Image> pointLines = new List<Image>();

        /// <summary>How near an end or a point the pointer grabs it, in the plot's pixels.</summary>
        public float PickPixels = 6;

        public static Color FillColor = new Color(1f, 1f, 1f, 0.12f);
        public static Color EdgeColor = new Color(1f, 1f, 1f, 0.85f);
        public static Color PointColor = new Color(1f, 0.85f, 0.35f, 0.6f);
        public static Color ActivePointColor = new Color(1f, 0.85f, 0.35f, 1f);

        int shownVersion = -1, shownViewVersion = -1;
        float shownWidth = -1;

        public RangeOverlay(RectTransform plot, Transform below, RangeModel model)
        {
            Plot = plot;
            Model = model;
            // the band under the series, just above the input area; the lines over the series
            Fill = Graphs.Fill<Image>(plot, "RangeFill");
            Fill.color = FillColor;
            Fill.raycastTarget = false;
            Fill.transform.SetSiblingIndex(below.GetSiblingIndex() + 1);
            StartLine = Line("RangeStart", EdgeColor).rectTransform;
            EndLine = Line("RangeEnd", EdgeColor).rectTransform;
            Fill.gameObject.SetActive(false);
            StartLine.gameObject.SetActive(false);
            EndLine.gameObject.SetActive(false);
        }

        Image Line(string name, Color color)
        {
            var img = Graphs.Fill<Image>(Plot, name);
            img.color = color;
            img.raycastTarget = false;
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return img;
        }

        /// <summary>The line drawn for point <paramref name="i"/> (null past the lines made).</summary>
        public Image PointLine(int i) => i < pointLines.Count ? pointLines[i] : null;

        /// <summary>Places the graphics, when the model, the viewport or the plot's width changed.</summary>
        public void Sync()
        {
            float width = Plot.rect.width;
            ViewportModel view = Model.View;
            if (Model.Version == shownVersion && view.Version == shownViewVersion && width == shownWidth) return;
            shownVersion = Model.Version;
            shownViewVersion = view.Version;
            shownWidth = width;
            if (width > 0) Model.PickFraction = PickPixels / width;

            bool range = Model.HasRange;
            double f0 = range ? view.ToFraction(Model.Start) : 0, f1 = range ? view.ToFraction(Model.End) : 0;
            bool band = range && f1 >= 0 && f0 <= 1;
            SetActive(Fill.gameObject, band);
            if (band)
            {
                RectTransform r = Fill.rectTransform;
                r.anchorMin = new Vector2((float)Math.Max(0, f0), 0);
                r.anchorMax = new Vector2((float)Math.Min(1, f1), 1);
                r.offsetMin = r.offsetMax = Vector2.zero;
            }

            Place(StartLine, range, f0, 2);
            Place(EndLine, range, f1, 2);

            for (int i = 0; i < Model.PointCount || i < pointLines.Count; i++)
            {
                // a line is made the first time a point needs it (an allocation per new point, not per frame)
                if (i >= pointLines.Count) pointLines.Add(Line("Point" + i, PointColor));
                Image line = pointLines[i];
                bool shown = i < Model.PointCount, active = i == Model.ActivePoint;
                Color color = active ? ActivePointColor : PointColor;
                if (shown && line.color != color) line.color = color;
                Place(line.rectTransform, shown, shown ? view.ToFraction(Model.Point(i)) : 0, active ? 2 : 1);
            }
        }

        static void Place(RectTransform r, bool shown, double f, float thickness)
        {
            shown = shown && f >= 0 && f <= 1;
            SetActive(r.gameObject, shown);
            if (!shown) return;
            r.anchorMin = new Vector2((float)f, 0);
            r.anchorMax = new Vector2((float)f, 1);
            r.sizeDelta = new Vector2(thickness, 0);
            r.anchoredPosition = Vector2.zero;
        }

        static void SetActive(GameObject go, bool on)
        {
            if (go.activeSelf != on) go.SetActive(on);
        }
    }

    /// <summary>
    /// A polyline drawn dashed, as one uGUI mesh: Dash pixels drawn, Gap pixels left, the pattern running on across the points.
    /// Like LineSeriesGraphic it draws Source between XMin and XMax, the points scaled into its rect and Y clamped to it, and is
    /// rebuilt only on SetVerticesDirty. For short series (no decimation): a few hundred points.
    /// </summary>
    public class DashedLineGraphic : MaskableGraphic
    {
        public IGraphSource Source;
        public double XMin, XMax, YMin, YMax;
        public float Thickness = 1.5f;
        public float Dash = 6, Gap = 4;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (Source == null || XMax <= XMin || YMax <= YMin || Dash <= 0) return;
            Rect r = rectTransform.rect;
            double sx = r.width / (XMax - XMin), sy = r.height / (YMax - YMin);

            bool havePrev = false, on = true;
            float phase = 0; // how far into the current dash or gap
            Vector2 prev = default;
            for (int i = 0; i < Source.Count; i++)
            {
                double xd = Source.X(i);
                if (xd < XMin) continue;
                var p = new Vector2(r.xMin + (float)((xd - XMin) * sx),
                    Mathf.Clamp(r.yMin + (float)((Source.Y(i) - YMin) * sy), r.yMin, r.yMax));
                if (!havePrev)
                {
                    prev = p;
                    havePrev = true;
                    continue;
                }

                Vector2 d = p - prev;
                float len = d.magnitude;
                if (len > 0)
                {
                    Vector2 dir = d / len;
                    for (float t = 0; t < len;)
                    {
                        float step = Mathf.Min((on ? Dash : Gap) - phase, len - t);
                        if (on) Quad(vh, prev + dir * t, prev + dir * (t + step));
                        t += step;
                        phase += step;
                        if (phase >= (on ? Dash : Gap))
                        {
                            on = !on;
                            phase = 0;
                        }
                    }
                }

                prev = p;
                if (p.x > r.xMax) break; // the segment towards the first point outside, for a parent RectMask2D to clip
            }
        }

        void Quad(VertexHelper vh, Vector2 a, Vector2 b)
        {
            if (vh.currentVertCount > 64000) return; // 16-bit index limit of UI meshes
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            Vector2 n = new Vector2(-d.y, d.x) / len * (Thickness * 0.5f);
            int i = vh.currentVertCount;
            vh.AddVert(a - n, color, Vector2.zero);
            vh.AddVert(a + n, color, Vector2.zero);
            vh.AddVert(b + n, color, Vector2.zero);
            vh.AddVert(b - n, color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }

    /// <summary>
    /// PlotArea (porkchop) in uGUI: a texture with hover pixel, click-to-select and drag-a-box-to-zoom.
    /// Pixel coordinates are texture pixels with y up, like PlotArea.HoveredPoint/SelectedPoint.
    /// </summary>
    public class PlotView
    {
        public readonly RawImage Image;
        readonly Image selection;
        readonly PickArea pick;
        readonly RectTransform surface;

        /// <summary>What the pointer picks on it.</summary>
        public Headless.PlotModel Model { get; }

        public int[] HoveredPoint => Model.HoveredPoint;

        public int[] SelectedPoint
        {
            get => Model.SelectedPoint;
            set => Model.SelectedPoint = value;
        }

        public Action<int, int, int, int> ZoomBox;   // x0, x1, y0, y1 in texture pixels (a plot made with no model)
        public Action<int, int> Clicked;             // the same

        /// <summary>
        /// A plot in <paramref name="parent"/>: a canvas node on <paramref name="model"/>, drawn as the texture. A page doesn't show it:
        /// what is picked on it is the host's state, which the host shows and sets through controls of its own.
        /// </summary>
        public static IPart On(IPart parent, Texture2D texture, Headless.PlotModel model)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (model == null) throw new ArgumentNullException(nameof(model));
            model.SetSize(texture.width, texture.height);
            return KodeWindow.Render(SpecRecorders.Canvas(parent, model),
                new SpecArgs { Build = (ui, n) => new PlotView(ui, texture, model).surface.gameObject });
        }

        /// <summary>The point under the pointer; null when the pointer is not on the plot (<see cref="HoveredPoint"/> is stale then).</summary>
        public int[] UnderPointer => Model.UnderPointer;

        public PlotView(UIObject parent, Texture2D texture) : this(parent, texture, null)
        {
        }

        PlotView(UIObject parent, Texture2D texture, Headless.PlotModel model)
        {
            Model = model ?? new Headless.PlotModel((x, y) => Clicked?.Invoke(x, y), (x0, x1, y0, y1) => ZoomBox?.Invoke(x0, x1, y0, y1));
            surface = Graphs.Surface(parent, texture.width, texture.height, "Plot");
            Image = Graphs.Fill<RawImage>(surface, "Texture");
            Image.texture = texture;
            pick = Image.gameObject.AddComponent<PickArea>();
            Model.PointerOn(() => pick != null && pick.Hovered);
            selection = Graphs.Fill<Image>(surface, "Selection");
            selection.color = new Color(0, 0, 1, 0.3f);   // PlotArea's selection style
            selection.raycastTarget = false;
            selection.gameObject.SetActive(false);

            pick.Hover = n =>
            {
                SizeModel();
                Model.Hover(n.x, n.y);
            };
            pick.Picked = n =>
            {
                Model.Press(n.x, n.y);
                ShowSelection(new Vector2(Model.PressX, Model.PressY), n);
            };
            pick.Released = n =>
            {
                if (!Model.Pressed) return;
                SizeModel();
                selection.gameObject.SetActive(false);
                Model.Release(n.x, n.y);
            };
        }

        // the texture shown may be another one, of another size
        void SizeModel() => Model.SetSize(Image.texture.width, Image.texture.height);

        void ShowSelection(Vector2 a, Vector2 b)
        {
            var rt = selection.rectTransform;
            rt.anchorMin = Vector2.Min(a, b);
            rt.anchorMax = Vector2.Max(a, b);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            selection.gameObject.SetActive(true);
        }
    }

    /// <summary>
    /// ColorPickerHSV + ColorPickerRGB in one widget: saturation/value square, hue bar, RGBA bars and a swatch,
    /// bound to get/set of a Color (e.g. a custom window's background or text colour).
    /// </summary>
    public class ColorPicker
    {
        // a colour, not a setting the window's owner saves: commits, but no Edited, as before the commit path
        readonly Headless.CommitTarget<Color> target;
        // the behaviour: the colour, its hue, saturation and brightness, the picks and the drag; this class draws it
        readonly Headless.ColorModel model;
        readonly Texture2D sv;
        readonly Color32[] svPixels;
        readonly RectTransform svMarker, hueMarker;
        readonly RectTransform[] rgbaMarkers = new RectTransform[4];
        readonly Texture2D[] rgbaTex = new Texture2D[4];
        readonly RawImage swatch;
        float svHue = -1;

        const int SV = 96;

        static Headless.StyleColor ToStyle(Color c) => new Headless.StyleColor(c.r, c.g, c.b, c.a);
        static Color ToColor(Headless.StyleColor c) => new Color(c.R, c.G, c.B, c.A);

        /// <summary>The picker's model (<see cref="Headless.ColorModel"/>).</summary>
        public Headless.ColorModel Model => model;

        // the object its node stands on: the row of its square
        internal GameObject Object { get; }

        /// <param name="label">What the picker is called, for its description and the bridge (null: none).</param>
        /// <param name="enabled">Whether the picker takes input (null: always).</param>
        public ColorPicker(KodeWindow w, UIObject parent, Func<Color> get, Action<Color> set, string label = null, Func<bool> enabled = null)
        {
            window = w;
            host = parent;
            target = w.Target("ColorPicker", get, set, null, false);
            model = new Headless.ColorModel(() => ToStyle(get()), (c, source) => target.Set(ToColor(c), source), enabled,
                () => target.BeginGroup(true), target.EndGroup) { Label = label };
            target.Model = model;
            Layout top = KodeWindow.Row(parent);
            Object = top.gameObject;
            // the picker is one node, on its square row (its channel bars and swatch rows below it are its parts, not nodes)
            KodeWindow.UnrecordIn(parent, top.gameObject);
            w.Record(parent, top.gameObject, target.Kind, model, text: label, target: target);

            RectTransform svArea = Graphs.Surface(top, SV, SV, "SV");
            sv = new Texture2D(SV, SV, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            svPixels = new Color32[SV * SV];
            var svImg = Graphs.Fill<RawImage>(svArea, "SVTexture");
            svImg.texture = OwnedTextures.Own(svImg, sv);
            Grouped(svImg.gameObject.AddComponent<PickArea>(), Headless.ColorPart.Area).Picked = n => model.Pick(Headless.ColorPart.Area, n.x, n.y, KodeWindow.Pointer);
            svMarker = Marker(svArea);

            RectTransform hueArea = Graphs.Surface(top, 16, SV, "Hue");
            var hueTex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) hueTex.SetPixel(0, y, Color.HSVToRGB(y / 63f, 1, 1));
            hueTex.Apply();
            var hueImg = Graphs.Fill<RawImage>(hueArea, "HueTexture");
            hueImg.texture = OwnedTextures.Own(hueImg, hueTex);
            Grouped(hueImg.gameObject.AddComponent<PickArea>(), Headless.ColorPart.Hue).Picked = n => model.Pick(Headless.ColorPart.Hue, n.x, n.y, KodeWindow.Pointer);
            hueMarker = Marker(hueArea);

            RectTransform swatchArea = Graphs.Surface(top, 32, SV, "Swatch");
            swatch = Graphs.Fill<RawImage>(swatchArea, "Color");
            swatch.texture = Texture2D.whiteTexture;

            string[] names = { "R", "G", "B", "A" };
            for (int c = 0; c < 4; c++)
            {
                int ch = c;
                Layout row = KodeWindow.Row(parent);
                KodeWindow.Label(row, names[c]);
                RectTransform bar = Graphs.Surface(row, SV + 48, 12, "Bar" + names[c]);
                rgbaTex[c] = new Texture2D(32, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var img = Graphs.Fill<RawImage>(bar, "Gradient");
                img.texture = OwnedTextures.Own(img, rgbaTex[c]);
                var part = (Headless.ColorPart)(3 + ch);
                Grouped(img.gameObject.AddComponent<PickArea>(), part).Picked = n => model.Pick(part, n.x, n.y, KodeWindow.Pointer);
                rgbaMarkers[c] = Marker(bar);
                KodeWindow.UnrecordIn(parent, row.gameObject);
            }

            model.ValueChanged += _ => Repaint();
            // a hue, saturation or brightness set that leaves the colour as it was (a hue on a grey) moves the markers and the square
            model.HsvChanged += Repaint;
            w.AddSync(() => model.Sync());
            Repaint();
        }

        // ---- presets and recent colours (opt-in rows of swatches under the bars) ----

        readonly KodeWindow window;
        readonly UIObject host;
        Layout swatchBox, presetRow, recentRow;
        Headless.PartBinder swatchBinder;

        // a swatch is made once and recoloured: what it registers with the window (its restyle, its tooltip) lives as long as it does
        sealed class SwatchCell
        {
            public GameObject Go;
            public Image Fill;
            public string Tip;
        }

        readonly List<SwatchCell> presetCells = new List<SwatchCell>(), recentCells = new List<SwatchCell>();

        /// <summary>
        /// Adds a row of preset swatches under the bars (<see cref="Headless.ColorModel.SetPresets"/>): a press sets the colour to
        /// one, as one commit. <paramref name="names"/> are the tooltips (a '#key' or a text; null: the colour's hex text).
        /// </summary>
        public ColorPicker Presets(IReadOnlyList<Color> colours, IReadOnlyList<string> names = null)
        {
            var list = new List<Headless.StyleColor>(colours.Count);
            for (int i = 0; i < colours.Count; i++) list.Add(ToStyle(colours[i]));
            void Hand()
            {
                List<string> shown = null;
                if (names != null)
                {
                    shown = new List<string>(names.Count);
                    for (int i = 0; i < names.Count; i++) shown.Add(names[i] == null ? null : KodeWindow.ShownLabel(names[i]) ?? names[i]);
                }
                model.SetPresets(list, shown);
            }

            Hand();
            EnsureSwatches();
            // the names again in the new language
            window.Behaviour.AddRelocalize(Hand);
            return this;
        }

        /// <summary>
        /// Adds a row of the colours the player picked last (<see cref="Headless.ColorModel.SetRecent"/>), newest first, kept in
        /// <paramref name="history"/> under <paramref name="key"/> (the host keeps and saves the history; pickers may share a key).
        /// </summary>
        public ColorPicker Recent(Headless.InputHistory history, string key, int max = 8)
        {
            model.SetRecent(history, key, max);
            EnsureSwatches();
            return this;
        }

        void EnsureSwatches()
        {
            if (swatchBox == null)
            {
                swatchBox = KodeWindow.Panel(host);
                swatchBinder = new Headless.PartBinder(model);
                presetRow = KodeWindow.Row(swatchBox);
                KodeWindow.Label(presetRow, KodeKitHost.LocPrefix + "ColorPresets");
                recentRow = KodeWindow.Row(swatchBox);
                KodeWindow.Label(recentRow, KodeKitHost.LocPrefix + "ColorRecent");
                // the swatch rows are the picker's parts, not nodes of their own
                KodeWindow.UnrecordIn(host, swatchBox.gameObject);
                model.PartsChanged += ShowSwatches;
                // the host's history outlives the picker: its Changed would keep the model (and the view) alive for the session
                swatchBox.gameObject.AddComponent<SwatchBoxLifetime>().Destroyed = () =>
                {
                    model.PartsChanged -= ShowSwatches;
                    model.SetRecent(null, null);
                };
            }
            ShowSwatches();
        }

        // the swatches as the model has them: a row is there while it has a swatch, a swatch is made when a row first needs it and
        // recoloured and named after that. A drag's start and end touch the parts too, and change nothing here.
        void ShowSwatches()
        {
            if (swatchBox == null) return;
            int presets = model.PresetCount, recent = model.RecentCount;
            presetRow.gameObject.SetActive(presets > 0);
            recentRow.gameObject.SetActive(recent > 0);
            for (int i = 0; i < presets; i++) Show(presetRow, presetCells, Headless.ColorModel.PresetSlot, i, model.PresetAt(i), "preset.");
            for (int i = 0; i < recent; i++)
            {
                model.TryRecent(i, out Headless.StyleColor c);
                Show(recentRow, recentCells, Headless.ColorModel.RecentSlot, i, c, "recent.");
            }
            SetActive(presetCells, presets);
            SetActive(recentCells, recent);
        }

        void Show(Layout row, List<SwatchCell> cells, int slot, int item, Headless.StyleColor colour, string name)
        {
            if (item >= cells.Count)
            {
                var cell = new SwatchCell();
                int at = item;
                StyledPart part = KodeWindow.Swatch(row, name + item, () => cell.Tip, () => model.Press(slot, at, KodeWindow.Pointer), out Selectable s, out cell.Fill);
                cell.Go = part.gameObject;
                cells.Add(cell);
                swatchBinder.Bind(slot, item, part, s);
            }
            SwatchCell shown = cells[item];
            shown.Fill.color = ToColor(colour);
            shown.Tip = model.LabelOf(slot, item);
        }

        static void SetActive(List<SwatchCell> cells, int count)
        {
            for (int i = 0; i < cells.Count; i++)
                if (cells[i].Go.activeSelf != i < count) cells[i].Go.SetActive(i < count);
        }

        static RectTransform Marker(RectTransform area)
        {
            var img = Graphs.Fill<Image>(area, "Marker");
            img.color = Color.white;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.sizeDelta = Vector2.zero;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.sizeDelta = new Vector2(4, 4);
            return rt;
        }

        // a press and its drag are one commit, closed on the release, or when the picker is hidden in the middle of a drag (the
        // handle closes its group when disabled)
        PickArea Grouped(PickArea area, Headless.ColorPart part)
        {
            if (target.Control == null) target.Control = area;
            area.gameObject.AddComponent<ColorDragHandle>().Set(model, part);
            return area;
        }

        // draws the colour the model shows: the textures that depend on it, the markers and the swatch
        void Repaint()
        {
            Color c = ToColor(model.Shown);
            float h = model.Hue, s = model.Saturation, v = model.Brightness;
            if (!Mathf.Approximately(svHue, h))
            {
                svHue = h;
                for (int y = 0; y < SV; y++)
                for (int x = 0; x < SV; x++)
                    svPixels[y * SV + x] = Color.HSVToRGB(h, x / (SV - 1f), y / (SV - 1f));
                sv.SetPixels32(svPixels);
                sv.Apply();
            }
            for (int ch = 0; ch < 4; ch++)
            {
                for (int x = 0; x < 32; x++)
                {
                    Color g = c;
                    g[ch] = x / 31f;
                    if (ch < 3) g.a = 1;
                    rgbaTex[ch].SetPixel(x, 0, g);
                }
                rgbaTex[ch].Apply();
                Place(rgbaMarkers[ch], new Vector2(c[ch], 0.5f));
            }
            Place(svMarker, new Vector2(s, v));
            Place(hueMarker, new Vector2(0.5f, h));
            swatch.color = c;
        }

        static void Place(RectTransform marker, Vector2 n)
        {
            marker.anchorMin = marker.anchorMax = n;
            marker.anchoredPosition = Vector2.zero;
        }

        /// <summary>For tests: the picker's areas.</summary>
        public PickArea[] Areas(UIObject root) => root.GetComponentsInChildren<PickArea>();
    }

    /// <summary>Tells a colour picker when its swatch box is destroyed (the box's <c>OnDestroy</c>), so the picker lets go of the host's history.</summary>
    public sealed class SwatchBoxLifetime : MonoBehaviour
    {
        public Action Destroyed;

        void OnDestroy() => Destroyed?.Invoke();
    }

    /// <summary>
    /// Opens a colour picker's drag on the press of a part and closes it on the release or when the picker is hidden in the middle of
    /// a drag, so a press and its drag are one commit (added after the part's <see cref="PickArea"/>, so the press's own pick is
    /// taken in).
    /// </summary>
    public class ColorDragHandle : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        Headless.ColorModel model;
        Headless.ColorPart part;

        /// <summary>The model and the part this handle holds.</summary>
        public void Set(Headless.ColorModel m, Headless.ColorPart p)
        {
            model = m;
            part = p;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || model == null) return;
            model.EndDrag();
            model.BeginDrag(part);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) Release();
        }

        void OnDisable() => Release();

        void Release()
        {
            if (model != null && model.DragPart == part) model.EndDrag();
        }
    }
}
