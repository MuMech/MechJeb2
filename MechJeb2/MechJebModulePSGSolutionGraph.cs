extern alias JetBrainsAnnotations;
using System;
using System.IO;
using JetBrainsAnnotations::JetBrains.Annotations;
using MechJebLib.PSG;
using UnityEngine;
using Column = MechJebLib.PSG.SolutionTrace.Column;
using FlownColumn = MuMech.PSGFlownTrack.Column;

#nullable enable

namespace MuMech
{
    /// <summary>
    ///     The PSG Solution window: plots the Solution the guidance controller flies, sampled across each interpolant node
    ///     (SolutionTrace), with what the vessel flew (PSGFlownTrack) over it, and exports both as CSV.  The window resamples
    ///     each new Solution unless Hold is on.
    /// </summary>
    public class MechJebModulePSGSolutionGraph : DisplayModule
    {
        public MechJebModulePSGSolutionGraph(MechJebCore core) : base(core) { }

        // one plottable quantity: the plan's column, the flown one (none for some), how to show it, and its Y range
        internal readonly struct SeriesInfo
        {
            public readonly string Label;
            public readonly Column Column;
            public readonly FlownColumn? Flown;
            public readonly Color Color;

            // the plotted value is the column's times Factor (fractions shown as percents, Pa as kPa)
            public readonly double Factor;

            // plotted as a percentage of the Qα limit as it is set now (MechJebModulePSGSolutionGraph.Factor), not Factor
            public readonly bool PerQAlphaLimit;

            // a range the Y labels keep, widened by the data when it goes outside; NaN for one from the data alone
            public readonly double Min, Max;

            // with SharedScales, series of one group share their Y range, so that the same value is at the same height
            // (0: a range of its own)
            public readonly int Group;

            public SeriesInfo(string label, Column column, FlownColumn? flown, Color color, double factor = 1, double min = double.NaN,
                double max = double.NaN, int group = 0, bool perQAlphaLimit = false)
            {
                Group = group;
                PerQAlphaLimit = perQAlphaLimit;
                Label = label;
                Column = column;
                Flown = flown;
                Color = color;
                Factor = factor;
                Min = min;
                Max = max;
            }
        }

        // the unit groups: the percentages (throttle, Qα of its limit) and the speeds
        private const int PERCENT = 1, SPEED = 2;

        internal static readonly SeriesInfo[] Series =
        {
            new SeriesInfo("Pitch °", Column.PITCH, FlownColumn.PITCH, XKCDColors.Mint, 1, 0, 90),
            new SeriesInfo("Heading °", Column.HEADING, FlownColumn.HEADING, XKCDColors.Lime),
            new SeriesInfo("Throttle %", Column.THROTTLE, FlownColumn.THROTTLE, XKCDColors.LightRed, 100, 0, 100, PERCENT),
            new SeriesInfo("AoA °", Column.AOA, FlownColumn.AOA, XKCDColors.Lavender, 1, 0),
            new SeriesInfo("Qα % of limit", Column.Q_ALPHA, FlownColumn.Q_ALPHA, XKCDColors.Yellow, 1, 0, 100, PERCENT, true),
            new SeriesInfo("Q kPa", Column.Q, FlownColumn.Q, XKCDColors.Orange, 1e-3, 0),
            new SeriesInfo("Altitude m", Column.ALTITUDE, FlownColumn.ALTITUDE, XKCDColors.White, 1, 0),
            new SeriesInfo("Speed m/s", Column.SPEED, FlownColumn.SPEED, XKCDColors.Apricot, 1, 0, double.NaN, SPEED),
            new SeriesInfo("Surface speed m/s", Column.SURFACE_SPEED, FlownColumn.SURFACE_SPEED, XKCDColors.Khaki, 1, 0, double.NaN, SPEED),
            new SeriesInfo("Mass kg", Column.MASS, null, XKCDColors.Pink, 1, 0),
            new SeriesInfo("Δv left m/s", Column.DELTA_V_LEFT, null, XKCDColors.Beige, 1, 0)
        };

        public static int SeriesCount => Series.Length;

        // which series are shown, a bit per entry of Series: pitch, throttle and AoA
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int DisplayedMask = (1 << 0) | (1 << 2) | (1 << AOA_SERIES);

        // The layout of Series the saved DisplayedMask, ScaleIdx and RightScaleIdx index.  Settings saved before it was written
        // (layout 1) had the Qα and Q series after AoA, as layout 3 has them again; layout 2 had none, which OnLoad remaps.
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int SeriesLayout = SERIES_LAYOUT;

        private const int SERIES_LAYOUT = 3;

        // the indices in Series of AoA, and of the Qα and Q series right after it (which layout 2 didn't have)
        internal const int AOA_SERIES = 3, QALPHA_SERIES = 4, Q_SERIES = 5;
        private const int INSERTED_SERIES = 2;

        // the series the Y labels belong to
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int ScaleIdx;

        // the series of the Y labels on the right of the plot, -1 for none
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int RightScaleIdx = -1;

        // series of one group share a Y range (see SeriesInfo.Group); off, each series keeps its own
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool SharedScales = true;

        // the window's width, set by its resize grip, and 0 for its narrowest
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int Width = 620;

        // the plot's height, set by the resize grip
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int PlotHeight = 256;

        // the visible MET span is the whole trajectory over 2^Zoom
        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public int Zoom;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool ShowCurrent = true;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool ShowPad = true;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool ShowFlown = true;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool ShowPhases = true;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool ShowNodes;

        [UsedImplicitly]
        [Persistent(pass = (int)Pass.GLOBAL)]
        public bool ShowKnots;

        // keep the sampled Solution instead of following each new one
        public bool Hold;

        internal const int MAX_ZOOM = 8;
        internal const int MIN_PLOT_HEIGHT = 96;
        internal const int MAX_PLOT_HEIGHT = 1200;

        public readonly SolutionTrace Plan = new SolutionTrace();

        // the Solution the vessel lifted off with (MechJebModulePSGAutopilot.PadSolution), drawn under the current one
        public readonly SolutionTrace PadPlan = new SolutionTrace();

        // how many Solutions were sampled since the window opened, the last one included
        public int Sampled { get; private set; }

        private Solution? _sampled, _padSampled;

        // how many pad Solutions were sampled since the window opened
        public int PadSampled { get; private set; }

        public PSGFlownTrack Flown => Core.PSGAutopilot.FlownTrack;

        public override void OnLoad(ConfigNode local, ConfigNode type, ConfigNode global)
        {
            base.OnLoad(local, type, global);

            if (global == null || !global.HasValue(nameof(DisplayedMask)))
                return;

            // layout 1, saved with no SeriesLayout, is layout 3's order
            if (global.HasValue(nameof(SeriesLayout)) && SeriesLayout == 2)
            {
                DisplayedMask = RemapLayout2Mask(DisplayedMask);
                ScaleIdx = RemapLayout2Index(ScaleIdx);
                RightScaleIdx = RemapLayout2Index(RightScaleIdx);
            }

            SeriesLayout = SERIES_LAYOUT;
        }

        // A series index saved in layout 2: the series after AoA move up past the Qα and Q series put back after it.  -1 (none)
        // stays.
        internal static int RemapLayout2Index(int i) => i <= AOA_SERIES ? i : i + INSERTED_SERIES;

        // A DisplayedMask saved in layout 2, each of its bits remapped as RemapLayout2Index does
        internal static int RemapLayout2Mask(int mask)
        {
            int remapped = 0;
            for (int i = 0; i + INSERTED_SERIES < 31; i++)
                if ((mask & (1 << i)) != 0)
                    remapped |= 1 << RemapLayout2Index(i);
            return remapped;
        }

        // the Qα limit the Qα series is a percentage of: the "Qα limit" setting as it is now, 0 for none
        internal double QAlphaLimit => Core.PSGSimulation.QAlphaLimit;

        // a series can be plotted: Qα only against a limit
        internal bool Available(int i) => !Series[i].PerQAlphaLimit || QAlphaLimit > 0;

        // what a series' column is multiplied by to plot it: its Factor, and for Qα 100 over the limit as it is set now
        internal double Factor(int i) => Series[i].PerQAlphaLimit ? 100 / QAlphaLimit : Series[i].Factor;

        // shown: switched on, and available
        internal bool Displayed(int i) => (DisplayedMask & (1 << i)) != 0 && Available(i);

        // a bit per series shown (Displayed)
        internal int ShownMask
        {
            get
            {
                int mask = 0;
                for (int i = 0; i < Series.Length; i++)
                    if (Displayed(i))
                        mask |= 1 << i;
                return mask;
            }
        }

        /// <summary>The largest plotted value of series i on a trace, and its MET: (NaN, NaN) for an empty trace.</summary>
        internal (double value, double met) Peak(SolutionTrace trace, int i)
        {
            Column column = Series[i].Column;
            int best = -1;
            for (int row = 0; row < trace.Count; row++)
                if (best < 0 || trace[column, row] > trace[column, best])
                    best = row;
            return best < 0 ? (double.NaN, double.NaN) : (trace[column, best] * Factor(i), trace[Column.MET, best]);
        }

        internal void SetDisplayed(int i, bool shown) => DisplayedMask = shown ? DisplayedMask | (1 << i) : DisplayedMask & ~(1 << i);

        internal void ClampSettings()
        {
            Zoom = Mathf.Clamp(Zoom, 0, MAX_ZOOM);
            PlotHeight = Mathf.Clamp(PlotHeight, MIN_PLOT_HEIGHT, MAX_PLOT_HEIGHT);
            Width = Mathf.Clamp(Width, 0, 4000);
            if (ScaleIdx < 0 || ScaleIdx >= Series.Length) ScaleIdx = 0;
            if (RightScaleIdx < -1 || RightScaleIdx >= Series.Length) RightScaleIdx = -1;
        }

        /// <summary>
        ///     Samples the guidance's Solution when it is a new one and Hold is off, and its pad Solution when that is a new one.
        ///     True when either changed.
        /// </summary>
        public bool Refresh()
        {
            bool pad = RefreshPad();
            return RefreshCurrent() || pad;
        }

        private bool RefreshPad()
        {
            Solution? pad = Core.PSGAutopilot.PadSolution;
            if (ReferenceEquals(pad, _padSampled))
                return false;

            _padSampled = pad;
            if (pad == null)
                PadPlan.Clear();
            else
            {
                PadPlan.Sample(pad);
                PadSampled++;
            }

            return true;
        }

        private bool RefreshCurrent()
        {
            Solution? solution = Core.PSGAutopilot.Solution;
            if (solution == null || ReferenceEquals(solution, _sampled) || (Hold && Plan.Count > 0))
                return false;

            Plan.Sample(solution);
            _sampled = solution;
            Sampled++;
            return true;
        }

        // the plan is the Solution guidance flies now (it may be held)
        public bool PlanIsCurrent => ReferenceEquals(Core.PSGAutopilot.Solution, _sampled);

        // the plan is the pad Solution itself (on the pad, until a Solution computed in flight replaces it)
        public bool PlanIsPad => _sampled != null && ReferenceEquals(_sampled, _padSampled);

        protected override void OnModuleEnabled() => Sampled = PadSampled = 0;

        protected override void OnModuleDisabled()
        {
            // a closed window drops its reference to the Solution
            _sampled = _padSampled = null;
            Plan.Clear();
            PadPlan.Clear();
            Hold = false;
        }

        /// <summary>
        ///     Writes the plan, the pad plan and the flown track, those that have samples, to GameData/MechJeb2/Export/ as
        ///     &lt;vessel&gt;_PSG_&lt;time&gt;_plan.csv, _pad.csv and _flown.csv.  Returns the plan's path, or null with no plan.
        /// </summary>
        public string? ExportCsv()
        {
            if (Plan.Count == 0)
                return null;

            string exportPath = KSPUtil.ApplicationRootPath + "/GameData/MechJeb2/Export/";
            Directory.CreateDirectory(exportPath);

            string vesselName = Vessel != null ? MuUtils.SanitizeFileName(Vessel.vesselName) : "";
            string stem = exportPath + vesselName + "_PSG_" + DateTime.Now.ToString("yyyyMMddHHmmss");

            string planPath = stem + "_plan.csv";
            using (var writer = new StreamWriter(planPath))
                Plan.WriteCsv(writer);

            string message = "Exported as\n" + planPath;
            if (PadPlan.Count > 0)
            {
                string padPath = stem + "_pad.csv";
                using (var writer = new StreamWriter(padPath))
                    PadPlan.WriteCsv(writer);
                message += "\n" + padPath;
            }

            if (Flown.Count > 0)
            {
                string flownPath = stem + "_flown.csv";
                using (var writer = new StreamWriter(flownPath))
                    Flown.WriteCsv(writer);
                message += "\n" + flownPath;
            }

            ScreenMessages.PostScreenMessage(message, 5);
            return planPath;
        }

        public override string GetName() => "PSG Solution";

        public override string IconName() => "PSGSolution";
    }
}
