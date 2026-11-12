extern alias JetBrainsAnnotations;
using System;
using System.Collections.Generic;
using JetBrainsAnnotations::JetBrains.Annotations;
using KSP.Localization;
using UnityEngine;
using static MechJebLib.Utils.Statics;
using Object = UnityEngine.Object;

#nullable enable

namespace MuMech
{
    [UsedImplicitly]
    public class OperationAdvancedTransfer : Operation
    {
        internal enum Mode
        {
            LIMITED_TIME,
            PORKCHOP
        }

        private static readonly string _name = Localizer.Format("#MechJeb_AdvancedTransfer_title");
        public override string GetName() => _name;

        private static readonly string[]
            _modeNames = { Localizer.Format("#MechJeb_adv_modeName1"), Localizer.Format("#MechJeb_adv_modeName2") }; //"Limited time","Porkchop selection"

        private double _minDepartureTime;
        private double _minTransferTime;
        private double _maxDepartureTime;
        private double _maxTransferTime;

        public readonly EditableTime MaxArrivalTime = new EditableTime();

        private bool _includeCaptureBurn;

        private EditableDouble _periapsisHeight = new EditableDouble(0);

        private readonly EditableDouble _targetInclination = EditableRanges.Of(new EditableDouble(90), -180, 180);

        private bool _targetInclinationFlag;

        private const double MIN_SAMPLING_STEP = 12 * 3600;

        private Mode _selectionMode = Mode.PORKCHOP;
        private int _windowWidth = PLOT_WIDTH; // not 0 when MakeNodes starts the computation before the window is shown

        private CelestialBody? _lastTargetCelestial;
        private TransferCalculator? _worker;

        private bool _draggable = true;
        public override bool Draggable => _draggable;

        private const int PORKCHOP_HEIGHT = 200;

        // ---- state of the UI (MechJeb2.UI), which drives this operation through ViewUpdate ----

        internal const int PLOT_WIDTH = 276;
        internal const int PLOT_HEIGHT = PORKCHOP_HEIGHT;
        private bool _nativeChanged; // an edit since the last ViewUpdate
        private bool _nativePlotReady;
        private int[]? _nativeSelected;
        private Texture2D? _nativeTexture;

        // the chosen point, else the lowest ΔV one once the grid is done (which ViewUpdate also selects when it draws the plot)
        private int[]? SelectedPoint =>
            _nativeSelected ?? (_worker is { Finished: true } w && w.ArrivalDate >= 0 ? new[] { w.BestDate, w.BestDuration } : null);

        private string? CheckPreconditions(Orbit o, MechJebModuleTargetController target)
        {
            if (o.eccentricity >= 1)
                return Localizer.Format("#MechJeb_adv_Preconditions1"); //initial orbit must not be hyperbolic

            if (o.ApR >= o.referenceBody.sphereOfInfluence)
                return Localizer.Format("#MechJeb_adv_Preconditions2",
                    o.referenceBody.displayName.LocalizeRemoveGender()); //"initial orbit must not escape " " sphere of influence."

            if (!target.NormalTargetExists)
                return Localizer.Format("#MechJeb_adv_Preconditions3"); //"must select a target for the interplanetary transfer."

            // the Sun's referenceBody is the Sun itself: a body without an orbit orbits nothing
            if (o.referenceBody.orbit == null)
                return Localizer.Format("#MechJeb_adv_Preconditions4",
                    o.referenceBody.displayName
                       .LocalizeRemoveGender()); //"doesn't make sense to plot an interplanetary transfer from an orbit around <<1>> ."

            if (o.referenceBody.referenceBody != target.TargetOrbit.referenceBody)
            {
                if (o.referenceBody == target.TargetOrbit.referenceBody)
                    return Localizer.Format("#MechJeb_adv_Preconditions5",
                        o.referenceBody.displayName
                           .LocalizeRemoveGender()); //"use regular Hohmann transfer function to intercept another body orbiting <<1>>."
                return Localizer.Format("#MechJeb_adv_Preconditions6", o.referenceBody.displayName.LocalizeRemoveGender(),
                    o.referenceBody.displayName.LocalizeRemoveGender(),
                    o.referenceBody.referenceBody.displayName
                       .LocalizeRemoveGender()); //"an interplanetary transfer from within <<1>>'s sphere of influence must target a body that orbits <<2>>'s parent,<<3>> "
            }

            if (o.referenceBody == Planetarium.fetch.Sun)
            {
                return
                    Localizer.Format(
                        "#MechJeb_adv_Preconditions7"); //"use regular Hohmann transfer function to intercept another body orbiting the Sun."
            }

            if (target.Target is CelestialBody && o.referenceBody == target.targetBody)
            {
                return Localizer.Format("#MechJeb_adv_Preconditions8",
                    o.referenceBody.displayName.LocalizeRemoveGender()); //you are already orbiting <<1>>.
            }

            return null;
        }

        private void ComputeStuff(Orbit o, double universalTime, MechJebModuleTargetController target)
        {
            ErrorMessage = CheckPreconditions(o, target);
            if (ErrorMessage == null)
                ErrorMessage = "";
            else
                return;

            if (_worker != null)
                _worker.Stop = true;
            _nativePlotReady = false;
            _nativeSelected = null;

            switch (_selectionMode)
            {
                case Mode.LIMITED_TIME:
                    _worker = new TransferCalculator(o, target.TargetOrbit, universalTime, MaxArrivalTime, MIN_SAMPLING_STEP, _includeCaptureBurn);
                    break;
                case Mode.PORKCHOP:
                    _worker = new AllGraphTransferCalculator(o, target.TargetOrbit, _minDepartureTime, _maxDepartureTime, _minTransferTime,
                        _maxTransferTime, _windowWidth, PORKCHOP_HEIGHT, _includeCaptureBurn);
                    break;
            }
        }

        private void ComputeTimes(Orbit? o, Orbit? destination, double universalTime)
        {
            if (destination == null || o?.referenceBody.orbit == null)
                return;

            double synodicPeriod = o.referenceBody.orbit.SynodicPeriod(destination);
            double hohmannTransferTime = OrbitUtil.GetTransferTime(o.referenceBody.orbit, destination);

            // Both orbit have the same period
            if (double.IsInfinity(synodicPeriod))
                synodicPeriod = o.referenceBody.orbit.period;

            _minDepartureTime = universalTime;
            _minTransferTime = 3600;

            _maxDepartureTime = _minDepartureTime + synodicPeriod * 1.5;
            _maxTransferTime = hohmannTransferTime * 2.0;
            MaxArrivalTime.Val = synodicPeriod * 1.5 + hohmannTransferTime * 2.0;
        }

        private static int AsapDuration(TransferCalculator worker)
        {
            int bestDuration = 0;
            for (int i = 1; i < worker.Computed.GetLength(1); i++)
            {
                if (worker.Computed[0, bestDuration] > worker.Computed[0, i])
                    bestDuration = i;
            }

            return bestDuration;
        }

        // ---- the new UI ----

        /// <summary>The operation's per-frame work, run every frame while it is selected.</summary>
        internal override void ViewUpdate(Orbit o, double universalTime, MechJebModuleTargetController target)
        {
            _draggable = true;
            _windowWidth = PLOT_WIDTH;
            if (_worker != null && !target.NormalTargetExists)
            {
                _worker.Stop = true;
                _worker = null;
                _nativePlotReady = false;
                _nativeSelected = null;
            }

            if (_selectionMode == Mode.PORKCHOP && _worker != null)
            {
                if (_worker.Finished && !_nativePlotReady && _worker.Computed.GetLength(1) == PORKCHOP_HEIGHT && _worker.Computed.GetLength(0) == PLOT_WIDTH)
                {
                    Porkchop.RefreshTexture(_worker.Computed, NativeTexture);
                    _nativePlotReady = true;
                    _nativeSelected = new[] { _worker.BestDate, _worker.BestDuration };
                }
            }

            // in both modes: limited time solves for the same arrival periapsis
            if (_worker != null)
            {
                var targetCelestial = target.Target as CelestialBody;

                // fixup the default value of the periapsis if the target changes
                if (targetCelestial != null && _lastTargetCelestial != targetCelestial)
                    _periapsisHeight.Val = DefaultPeriapsisKm(targetCelestial);

                _lastTargetCelestial = targetCelestial;
            }

            if (_worker == null || _worker.DestinationOrbit != target.TargetOrbit || _worker.OriginOrbit != o)
                ComputeTimes(o, target.TargetOrbit, universalTime);

            if (_nativeChanged || _worker == null || _worker.DestinationOrbit != target.TargetOrbit || _worker.OriginOrbit != o)
                ComputeStuff(o, universalTime, target);
            _nativeChanged = false;
        }

        internal static string[] ModeNames => _modeNames;

        internal int ModeIndex
        {
            get => (int)_selectionMode;
            set
            {
                if ((int)_selectionMode == value) return;
                _selectionMode = (Mode)value;
                _nativeChanged = true;
            }
        }

        internal bool IsPorkchopMode => _selectionMode == Mode.PORKCHOP;
        internal bool HasWorker => _worker != null;
        internal bool IsComputing => _worker is { Finished: false };
        internal bool PlotReady => _nativePlotReady;
        internal Texture2D NativeTexture => _nativeTexture ??= new Texture2D(PLOT_WIDTH, PLOT_HEIGHT, TextureFormat.RGB24, false);

        internal int[]? NativeSelected
        {
            get => _nativeSelected;
            set => _nativeSelected = value;
        }

        internal bool IncludeCaptureBurn
        {
            get => _includeCaptureBurn;
            set
            {
                if (_includeCaptureBurn == value) return;
                _includeCaptureBurn = value;
                _nativeChanged = true;
            }
        }

        internal EditableDouble PeriapsisHeight => _periapsisHeight;
        internal EditableDouble TargetInclination => _targetInclination;

        internal bool TargetInclinationFlag
        {
            get => _targetInclinationFlag;
            set => _targetInclinationFlag = value;
        }

        /// <summary>An edit that changes what has to be computed.</summary>
        internal void MarkChanged() => _nativeChanged = true;

        /// <summary>The "reset" button: back to the default departure and transfer time windows.</summary>
        internal void ResetTimes(Orbit o, MechJebModuleTargetController target, double universalTime)
        {
            ComputeTimes(o, target.TargetOrbit, universalTime);
            _nativeChanged = true;
        }

        // a finished grid, not a drawn plot: kOS selects without one (the window draws the plot the frame the grid finishes)
        internal void SelectLowestDv()
        {
            if (_worker is { Finished: true })
                _nativeSelected = new[] { _worker.BestDate, _worker.BestDuration };
        }

        internal void SelectAsap()
        {
            if (_worker is { Finished: true })
                _nativeSelected = new[] { 0, AsapDuration(_worker) };
        }

        /// <summary>Zoom to a box dragged on the plot, in texture pixels.</summary>
        internal void ViewZoom(int x0, int x1, int y0, int y1, double universalTime)
        {
            TransferCalculator? w = _worker;
            if (w == null) return;
            int width = w.Computed.GetLength(0);
            int height = w.Computed.GetLength(1);
            double X(int index) => w.MinDepartureTime + index * (w.MaxDepartureTime - w.MinDepartureTime) / width;
            double Y(int index) => w.MinTransferTime + index * (w.MaxTransferTime - w.MinTransferTime) / height;
            _minDepartureTime = Math.Max(X(x0), universalTime);
            _maxDepartureTime = X(x1);
            _minTransferTime = Math.Max(Y(y0), 3600);
            _maxTransferTime = Y(y1);
            _nativeChanged = true;
        }

        private int _computingShown = -1;
        private string _computingText = "";

        /// <summary>"Computing: 42%", rebuilt only when the percentage changes.</summary>
        internal string ComputingText()
        {
            int progress = _worker?.Progress ?? 0;
            if (progress != _computingShown)
            {
                _computingShown = progress;
                _computingText = Localizer.Format("#MechJeb_adv_computing") + progress + "%";
            }

            return _computingText;
        }

        /// <summary>The ΔV, departure and duration texts of a plot point (allocates; call when the point or the time changed).</summary>
        internal void Readout(int[]? point, out string dv, out string departure, out string duration)
        {
            dv = departure = duration = " - ";
            TransferCalculator? w = _worker;
            if (w == null || !_nativePlotReady || point == null) return;
            if (point[0] < 0 || point[1] < 0 || point[0] >= w.Computed.GetLength(0) || point[1] >= w.Computed.GetLength(1)) return;

            double p = w.Computed[point[0], point[1]];
            if (p > 0)
            {
                dv = p.ToSI() + "m/s";
                departure = w.DateFromIndex(point[0]) < Planetarium.GetUniversalTime()
                    ? Localizer.Format("#MechJeb_adv_label1") //any time now
                    : GuiUtils.TimeToDHMS(w.DateFromIndex(point[0]) - Planetarium.GetUniversalTime());
                duration = GuiUtils.TimeToDHMS(w.DurationFromIndex(point[1]));
            }
        }

        private (double epoch, double arrivalDt, double arrivalDtLower, double arrivalDtUpper) ResolveTimes(TransferCalculator w)
        {
            int dateIndex = SelectedPoint?[0] ?? w.BestDate;
            int durationIndex = SelectedPoint?[1] ?? w.BestDuration;
            double epoch = w.DateFromIndex(dateIndex);
            double arrivalDt = w.DurationFromIndex(durationIndex);

            // If the user picks a point, bound the arrival DT to the point: half a duration step either side of it
            double arrivalBracket = w.DurationStep;
            double arrivalDtLower = arrivalDt - 0.5 * arrivalBracket;
            double arrivalDtUpper = arrivalDt + 0.5 * arrivalBracket;

            // XXX: this is a bit of a hack to just let the optimizer decide
            if (dateIndex == w.BestDate && durationIndex == w.BestDuration)
            {
                arrivalDtLower = 0;
                arrivalDtUpper = double.PositiveInfinity;
            }

            // the maximum arrival time counts from the start of the plot, and the duration from the departure
            if (_selectionMode == Mode.LIMITED_TIME && MaxArrivalTime > 0)
                arrivalDtUpper = Math.Max(MaxArrivalTime - (epoch - w.MinDepartureTime), arrivalDt);

            return (epoch, arrivalDt, arrivalDtLower, arrivalDtUpper);
        }

        // ---- without the window (kOS) ----

        /// <summary>The window's default arrival periapsis for <paramref name="body"/>, in km: 10 km above its atmosphere, or 100 km.</summary>
        internal static double DefaultPeriapsisKm(CelestialBody body) => body.atmosphere ? body.atmosphereDepth / 1000 + 10 : 100;

        internal Mode SelectionMode
        {
            get => _selectionMode;
            set => ModeIndex = (int)value;
        }

        /// <summary>
        /// Start the grid search from orbit <paramref name="o"/> at <paramref name="ut"/> without the window, which does this in
        /// ViewUpdate. Each window bound left null takes the window's default (ComputeTimes); the earliest departure is no earlier
        /// than <paramref name="ut"/> and the shortest transfer no shorter than an hour, as the plot's zoom has them. Null when the
        /// computation started, else why it didn't.
        /// </summary>
        internal string? Compute(Orbit o, double ut, MechJebModuleTargetController target, double? minDepartureTime = null,
            double? maxDepartureTime = null, double? minTransferTime = null, double? maxTransferTime = null, double? maxArrivalTime = null)
        {
            string? error = CheckPreconditions(o, target);
            if (error != null)
                return error;

            ComputeTimes(o, target.TargetOrbit, ut);
            _minDepartureTime = Math.Max(minDepartureTime ?? _minDepartureTime, ut);
            _maxDepartureTime = maxDepartureTime ?? _maxDepartureTime;
            _minTransferTime  = Math.Max(minTransferTime ?? _minTransferTime, 3600);
            _maxTransferTime  = maxTransferTime ?? _maxTransferTime;
            if (maxArrivalTime != null)
                MaxArrivalTime.Val = maxArrivalTime.Value;

            if (_selectionMode == Mode.PORKCHOP && !(_maxDepartureTime > _minDepartureTime))
                return "the latest departure must be after the earliest one, and after now";
            if (_selectionMode == Mode.PORKCHOP && !(_maxTransferTime > _minTransferTime))
                return "the longest transfer must be longer than the shortest one, and than an hour";
            if (_selectionMode == Mode.LIMITED_TIME && !(MaxArrivalTime.Val > 3600))
                return "the maximum arrival time must be more than an hour";

            ComputeStuff(o, ut, target);
            _nativeChanged = false;
            return null;
        }

        /// <summary>The grid was computed from another orbit or for another target than these (the window would compute it again).</summary>
        internal bool IsStale(Orbit o, Orbit? targetOrbit) => _worker != null && (_worker.OriginOrbit != o || _worker.DestinationOrbit != targetOrbit);

        internal bool IsFinished => _worker is { Finished: true };

        /// <summary>The grid is done and no point of it has a transfer.</summary>
        internal bool HasFailed => _worker is { Finished: true } w && w.ArrivalDate < 0;

        internal int Progress => _worker?.Progress ?? 0;

        /// <summary>
        /// Select the point of a finished porkchop grid nearest a departure time and a transfer duration (both in seconds); false, leaving
        /// the selection alone, when that point is off the grid or has no transfer.
        /// </summary>
        internal bool SelectTimes(double departureTime, double duration)
        {
            if (_selectionMode != Mode.PORKCHOP || !(_worker is { Finished: true } w))
                return false;

            int width = w.Computed.GetLength(0);
            int height = w.Computed.GetLength(1);
            double dateStep = (w.MaxDepartureTime - w.MinDepartureTime) / w.DateSamples;
            double x = Math.Round((departureTime - w.MinDepartureTime) / dateStep);
            double y = Math.Round((duration - w.MinTransferTime) / w.DurationStep);
            if (!(x >= 0 && x < width && y >= 0 && y < height))
                return false;

            double dv = w.Computed[(int)x, (int)y];
            if (!(dv > 0) || !dv.IsFinite())
                return false;

            _nativeSelected = new[] { (int)x, (int)y };
            return true;
        }

        /// <summary>The selected point of a finished grid: its departure time, transfer duration and the grid's ΔV estimate there.</summary>
        internal bool TryGetSelection(out double departureTime, out double duration, out double deltaV)
        {
            departureTime = duration = deltaV = double.NaN;
            int[]? point = SelectedPoint;
            if (!(_worker is { Finished: true } w) || point == null)
                return false;

            departureTime = w.DateFromIndex(point[0]);
            duration      = w.DurationFromIndex(point[1]);
            deltaV        = w.Computed[point[0], point[1]];
            return true;
        }

        protected override List<ManeuverParameters> MakeNodesImpl(Orbit o, double ut, MechJebModuleTargetController target)
        {
            // Check preconditions
            string? message = CheckPreconditions(o, target);
            if (message != null)
                throw new OperationException(message);

            switch (_worker)
            {
                case { Finished: false }:
                    throw new OperationException(Localizer.Format("#MechJeb_adv_Exception1")); //Computation not finished
                case null:
                    // with the default window: the one the fields hold was never set (ViewUpdate sets it with the worker)
                    throw new OperationException(Compute(o, ut, target) ?? Localizer.Format("#MechJeb_adv_Exception2")); //Started computation
            }

            // the window has already started again (ViewUpdate) when the orbit or the target changed, but nothing else does
            if (IsStale(o, target.TargetOrbit))
            {
                ComputeStuff(o, ut, target);
                throw new OperationException(Localizer.Format("#MechJeb_adv_Exception2")); //Started computation
            }

            if (_worker.ArrivalDate < 0)
                throw new OperationException(Localizer.Format("#MechJeb_adv_Exception3")); //Computation failed

            // the radius of the target as it is now, not of the one ViewUpdate last saw (it never ran in limited time mode, nor without the window)
            double targetPeR = ((target.Target as CelestialBody)?.Radius ?? 0) + _periapsisHeight * 1000;

            if (_selectionMode == Mode.PORKCHOP && SelectedPoint == null)
                throw new OperationException(Localizer.Format("#MechJeb_adv_Exception4")); //Invalid point selected.

            // FIXME: we can now better expose user-tweakable brackets around arrivalDt
            (double epoch, double arrivalDt, double arrivalDtLower, double arrivalDtUpper) = ResolveTimes(_worker);

            double inc = _targetInclinationFlag ? _targetInclination.Val : double.NaN;

            // the burn mustn't come before the start of the orbit it is planned on: ASAP's epoch is that start, and an old plot's is before it
            return OrbitalManeuverCalculator.OptimizeEjectionToTarget(o, target, targetPeR, epoch, arrivalDt, arrivalDtLower, arrivalDtUpper, inc, ut);
        }
    }
}
