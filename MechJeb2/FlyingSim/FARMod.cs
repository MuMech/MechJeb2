#nullable enable

using System;
using System.Reflection;
using System.Threading;
using MechJebLib.Primitives;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     The stall of the wings just before a prediction. It decides the answer over some degrees: a wing that has stalled stays so to an
    ///     angle below the one it stalls at.
    /// </summary>
    public enum WingsBefore
    {
        /// <summary>As the vessel had them at the snapshot.</summary>
        AS_IN_FLIGHT,
        CLEAN,
        STALLED
    }

    /// <summary>All that a prediction of FAR depends on, but for the snapshot.</summary>
    public struct FARQuestion
    {
        /// <summary>In the world's axes of the snapshot, in m/s.</summary>
        public Vector3 AirVelocity;

        /// <summary>Of that velocity there.</summary>
        public double DynamicPressurekPa;

        /// <summary>Where, for the air.</summary>
        public Vector3d LatLonAltitude;

        /// <summary>When, for the air.</summary>
        public double Time;

        /// <summary>What the control surfaces follow: roll, pitch and yaw, from -1 to 1. To the right and up are positive.</summary>
        public V3 Command;

        /// <summary>Of the air the vessel heats at that speed, in K.</summary>
        public double ExternalTemperature;

        /// <summary>Has no effect without <see cref="FARMod.Snapshot.KnowsStall" />.</summary>
        public WingsBefore Wings;
    }

    /// <summary>
    ///     FAR's predictions of the aerodynamic force from a snapshot of a vessel (FAR 0.17 and later), by reflection. Main thread only,
    ///     but for the members of <see cref="Snapshot" /> that say otherwise.
    /// </summary>
    public static class FARMod
    {
        private const BindingFlags STATIC   = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const BindingFlags INSTANCE = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private delegate bool PredictDelegate(out Vector3 force, out Vector3 torque, Vector3 airVelocity, Vector3d latLonAltitude, double ut,
            float pitch, float yaw, float roll);

        private static readonly ReflectionUtils.AssemblyContext _assembly = ReflectionUtils.Assembly("FerramAerospaceResearch");

        private static readonly ReflectionUtils.ClassContext  _api     = _assembly.Class("FerramAerospaceResearch.FARAPI");
        private static readonly ReflectionUtils.MethodContext _capture = _api.Method("CaptureVesselSnapshot", STATIC);
        private static readonly ReflectionUtils.MethodContext _predict = _api.Method("CalculateSnapshotAeroForcesWithControlsAt", STATIC);
        private static readonly ReflectionUtils.MethodContext _hasShape = _api.Method("VesselVoxelizationCompletedAndValid", STATIC);
        private static readonly ReflectionUtils.MethodContext _stallFraction = _api.Method("VesselStallFrac", STATIC);

        private static readonly ReflectionUtils.MethodContext _setSpoilers    = _api.OptionalMethod("VesselSetSpoilers", STATIC);
        private static readonly ReflectionUtils.MethodContext _spoilerSetting = _api.OptionalMethod("VesselSpoilerSetting", STATIC);

        private static readonly ReflectionUtils.MethodContext _moreFlaps   = _api.OptionalMethod("VesselIncreaseFlapDeflection", STATIC);
        private static readonly ReflectionUtils.MethodContext _lessFlaps   = _api.OptionalMethod("VesselDecreaseFlapDeflection", STATIC);
        private static readonly ReflectionUtils.MethodContext _flapSetting = _api.OptionalMethod("VesselFlapSetting", STATIC);

        private static readonly ReflectionUtils.ClassContext  _vesselAero     = _assembly.Class("FerramAerospaceResearch.FARAeroComponents.FARVesselAero");
        private static readonly ReflectionUtils.MethodContext _getVehicleAero = _vesselAero.Method("get_VehicleAero", INSTANCE);

        private static readonly ReflectionUtils.ClassContext  _vehicleAero    = _assembly.Class("FerramAerospaceResearch.FARAeroComponents.VehicleAerodynamics");
        private static readonly ReflectionUtils.MethodContext _getVoxelizing  = _vehicleAero.Method("get_Voxelizing", INSTANCE);
        private static readonly ReflectionUtils.MethodContext _getHasNewShape = _vehicleAero.Method("get_CalculationCompleted", INSTANCE);

        private static readonly ReflectionUtils.ClassContext  _snapshot         = _assembly.Class("FerramAerospaceResearch.FARVesselSnapshot");
        private static readonly ReflectionUtils.MethodContext _getIsCurrent     = _snapshot.Method("get_IsCurrent");
        private static readonly ReflectionUtils.MethodContext _getOffMainThread = _snapshot.Method("get_OffMainThread");

        private static readonly ReflectionUtils.ClassContext  _atmosphere       = _assembly.Class("FerramAerospaceResearch.FARAtmosphere");
        private static readonly ReflectionUtils.MethodContext _getGasProperties = GasPropertiesMethod();

        private static readonly ReflectionUtils.ClassContext  _gas           = _assembly.Class("FerramAerospaceResearch.GasProperties");
        private static readonly ReflectionUtils.FieldContext  _gasDensity    = _gas.Field("Density");
        private static readonly ReflectionUtils.MethodContext _getSpeedOfSound = _gas.Method("get_SpeedOfSound");

        private static readonly ReflectionUtils.ClassContext _controlSurface = _assembly.Class("ferram4.FARControllableSurface");
        private static readonly ReflectionUtils.FieldContext _pitchShare     = _controlSurface.OptionalField("pitchaxis", INSTANCE);
        private static readonly ReflectionUtils.ClassContext _wing           = _assembly.Class("ferram4.FARWingAerodynamicModel");
        private static readonly ReflectionUtils.FieldContext _wingArea       = _wing.OptionalField("S", INSTANCE);

        private static readonly object[] _noArguments = Array.Empty<object>();

        /// <summary>FAR is installed and every member above was found.</summary>
        public static readonly bool IsUsable = FindAll();

        /// <summary>FAR is installed, in any version: it replaces stock's wing modules.</summary>
        public static bool IsInstalled => _assembly.IsLoaded;

        /// <summary>A control surface or an airbrake of FAR, which takes the place of stock's.</summary>
        public static bool IsControlSurface(object module) => _controlSurface.IsInstance(module);

        /// <summary>
        ///     A control surface of FAR moves with the pitch command: the share it has of it, from -100 to 100 %, isn't 0.  True for a FAR
        ///     that doesn't tell.
        /// </summary>
        public static bool FollowsPitch(object controlSurface) => !_pitchShare.IsValid || _pitchShare.GetValue<float>(controlSurface) != 0;

        /// <summary>Opens or closes all of a vessel's airbrakes and spoilers.</summary>
        public static void SetSpoilers(Vessel vessel, bool open)
        {
            if (_setSpoilers.IsValid)
                _setSpoilers.Invoke(null, new object[] { vessel, open });
        }

        /// <summary>
        ///     FAR's spoilers are open: it looks at the first control surface of FAR that is set to be a spoiler.  Stock airbrakes
        ///     aren't looked at.  False without a spoiler, and for a FAR that doesn't tell.
        /// </summary>
        public static bool AreSpoilersOpen(Vessel vessel) =>
            _spoilerSetting.IsValid && (bool)_spoilerSetting.Invoke(null, new object[] { vessel });

        /// <summary>The flaps that are fully out.</summary>
        public const int FULL_FLAPS = 3;

        /// <summary>From 0, in, to 3, fully out.  Below 0 for a vessel without flaps, and for a FAR that doesn't tell.</summary>
        public static int FlapLevel(Vessel vessel)
        {
            bool canMoveThem = _flapSetting.IsValid && _moreFlaps.IsValid && _lessFlaps.IsValid;
            return canMoveThem ? (int)_flapSetting.Invoke(null, new object[] { vessel }) : -1;
        }

        /// <summary>FAR moves all of a vessel's flaps by one level at a time.</summary>
        public static void SetFlapLevel(Vessel vessel, int level)
        {
            int present = FlapLevel(vessel);
            if (present < 0)
                return;

            object[] arguments = { vessel };
            for (int i = present; i < level; i++)
                _moreFlaps.Invoke(null, arguments);
            for (int i = present; i > level; i--)
                _lessFlaps.Invoke(null, arguments);
        }

        private static bool FindAll()
        {
            if (!_assembly.IsLoaded)
                return false;

            bool wingsFound = _stallFraction.IsValid && _wingArea.IsValid;
            bool snapshotFound = _capture.IsValid && _predict.IsValid && _getIsCurrent.IsValid && _getOffMainThread.IsValid;
            bool shapeFound = _hasShape.IsValid && _vesselAero.IsValid && _getVehicleAero.IsValid && _getVoxelizing.IsValid && _getHasNewShape.IsValid;
            bool airFound = _getGasProperties.IsValid && _gasDensity.IsValid && _getSpeedOfSound.IsValid;

            bool found = snapshotFound && shapeFound && airFound && wingsFound;
            Debug.Log(found
                ? "[MechJeb] FAR found: its predictions are used"
                : "[MechJeb] this version of FAR is not supported (0.17 or later is needed): its predictions are not used, " +
                "and the landing simulation uses an estimate from stock's drag cubes");
            return found;
        }

        // versions after 0.17.0.0 predict with an air of their own, that GetGasProperties doesn't give
        private static ReflectionUtils.MethodContext GasPropertiesMethod()
        {
            Type[] arguments = { typeof(CelestialBody), typeof(Vector3d), typeof(double) };
            bool hasOwnAir = _atmosphere.HasMethod("GetPredictionGasProperties", STATIC, arguments);
            string name = hasOwnAir ? "GetPredictionGasProperties" : "GetGasProperties";
            return _atmosphere.Method(name, STATIC, arguments);
        }

        // the value in stock's Physics.cfg
        private const double STOCK_DRAG_CUBE_MULTIPLIER = 0.1;

        /// <summary>
        ///     <see cref="PhysicsGlobals.DragCubeMultiplier" />, for an estimate of the drag from stock's drag cubes. FAR sets that one to 0,
        ///     as it replaces stock's drag.
        /// </summary>
        public static double DragCubeMultiplier =>
            _assembly.IsLoaded ? STOCK_DRAG_CUBE_MULTIPLIER : PhysicsGlobals.DragCubeMultiplier;

        /// <summary>The air FAR predicts with at a place.</summary>
        public static void Air(CelestialBody body, Vector3d latLonAltitude, double ut, out double density, out double speedOfSound)
        {
            object gas = _getGasProperties.Invoke(null, new object[] { body, latLonAltitude, ut });
            density      = _gasDensity.GetValue<double>(gas);
            speedOfSound = (double)_getSpeedOfSound.Invoke(gas, _noArguments);
        }

        /// <summary>
        ///     FAR predicts with the shape the vessel has now. It works out a new one over several physics ticks, and until it is done it predicts
        ///     with the one before, dropped parts included.
        /// </summary>
        public static bool HasFinishedTheShapeOf(Vessel vessel)
        {
            bool nothingQueued = (bool)_hasShape.Invoke(null, new object[] { vessel });
            if (!nothingQueued)
                return false;

            VesselModule vesselAero = vessel.vesselModules.Find(_vesselAero.IsInstance);
            object vehicleAero = _getVehicleAero.Invoke(vesselAero, _noArguments);
            bool voxelizing = (bool)_getVoxelizing.Invoke(vehicleAero, _noArguments);
            bool hasNewShape = (bool)_getHasNewShape.Invoke(vehicleAero, _noArguments);
            return !voxelizing && !hasNewShape;
        }

        /// <summary>The share of the vessel's wing area whose flow has separated, from 0 to 1.</summary>
        public static double StalledShare(Vessel vessel) => (double)_stallFraction.Invoke(null, new object[] { vessel });

        /// <summary>More than half of the vessel's wing area is stalled now.</summary>
        public static bool AreWingsStalled(Vessel vessel) => StalledShare(vessel) > 0.5;

        /// <summary>The area (m²) of a wing or a control surface of FAR, 0 for another module.</summary>
        public static double WingArea(PartModule module) => _wing.IsInstance(module) ? _wingArea.GetValue<double>(module) : 0;

        /// <summary>
        ///     The aerodynamics FAR gives the vessel now, or null when it has none yet. FAR builds a new shape apart from the one it predicts with,
        ///     and swaps the two on the main thread: a capture meanwhile has all of the one before.
        /// </summary>
        public static Snapshot? Capture(Vessel vessel)
        {
            object? snapshot = _capture.Invoke(null, new object[] { vessel });
            return snapshot == null ? null : new Snapshot(snapshot);
        }

        public sealed class Snapshot
        {
            private readonly Func<bool>      _isCurrent;
            private readonly PredictDelegate _predictor;

            // null when FAR's answers need no correction
            private readonly FARWingStates? _wingStates;

            // the one that makes the snapshots
            private readonly Thread _mainThread;

            /// <summary>Whether the predictions work off the main thread.</summary>
            public readonly bool OffMainThread;

            // the delegates hold FAR's snapshot as their first argument, whose type is not known here
            internal Snapshot(object snapshot)
            {
                FARWingStates.UseNormalTimeStep(snapshot);
                _mainThread   = Thread.CurrentThread;
                _wingStates   = FARWingStates.Of(snapshot);
                OffMainThread = (bool)_getOffMainThread.Invoke(snapshot, _noArguments);
                _isCurrent    = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), snapshot, _getIsCurrent.MethodInfo()!);
                _predictor    = (PredictDelegate)Delegate.CreateDelegate(typeof(PredictDelegate), snapshot, _predict.MethodInfo()!);
            }

            // two or three for the lift slopes, and one for each wing behind another in a plane
            private const int MOST_PASSES = 10;

            /// <summary>
            ///     Whether <see cref="FARQuestion.Wings" /> has an effect: the vessel has wings, and the installed FAR lets their stall be set. Any
            ///     thread.
            /// </summary>
            public bool KnowsStall => _wingStates != null && _wingStates.HasWings;

            /// <summary>Whether FAR still predicts with the shape it was taken with. Any thread.</summary>
            public bool IsCurrent => _isCurrent();

            /// <summary>
            ///     The force (kN) and the torque (kN m) about the centre of mass the vessel had at the snapshot, in the world's axes of that
            ///     moment. The answer depends on the question alone, not on the ones before. False when the vessel has changed since, or when
            ///     FAR failed. Any thread if <see cref="OffMainThread" />, and several at once: where FAR's answers are corrected they take
            ///     turns, over all the snapshots, and the main thread waits for one question at most.
            /// </summary>
            public bool Predict(in FARQuestion question, out Vector3 force, out Vector3 torque)
            {
                if (_wingStates == null)
                    return Ask(question, out force, out torque);

                TakeTurn();
                try
                {
                    return AskAndCorrect(_wingStates, question, out force, out torque);
                }
                finally
                {
                    EndTurn();
                }
            }

            /// <summary>
            ///     For many questions in a row on the main thread: those of the other threads wait until <see cref="EndTurn" />, in place of
            ///     coming between them. Not on another thread, whose turn ends with each question. Does nothing where FAR's answers need no
            ///     correction.
            /// </summary>
            public void TakeTurn()
            {
                if (_wingStates != null)
                    FARTurns.Take(Thread.CurrentThread == _mainThread);
            }

            /// <summary>On the thread of <see cref="TakeTurn" />, once for each.</summary>
            public void EndTurn()
            {
                if (_wingStates != null)
                    FARTurns.End();
            }

            private bool Ask(in FARQuestion question, out Vector3 force, out Vector3 torque)
            {
                float roll = (float)question.Command.x;
                float pitch = (float)question.Command.y;
                float yaw = (float)question.Command.z;
                return _predictor(out force, out torque, question.AirVelocity, question.LatLonAltitude, question.Time, pitch, yaw, roll);
            }

            private bool AskAndCorrect(FARWingStates wingStates, in FARQuestion question, out Vector3 force, out Vector3 torque)
            {
                wingStates.Prepare(question);

                bool settled = false;
                force = torque = Vector3.zero;
                for (int pass = 0; pass < MOST_PASSES && !settled; pass++)
                {
                    if (!Ask(question, out force, out torque))
                        return false;

                    settled = wingStates.Settle();
                }

                wingStates.Correct(question.DynamicPressurekPa, ref force, ref torque);
                return true;
            }
        }
    }
}
