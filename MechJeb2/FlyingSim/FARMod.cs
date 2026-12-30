#nullable enable

using System;
using System.Reflection;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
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

        private static readonly object[] _noArguments = Array.Empty<object>();

        /// <summary>FAR is installed and every member above was found.</summary>
        public static readonly bool IsUsable = FindAll();

        /// <summary>FAR is installed, in any version: it replaces stock's wing modules.</summary>
        public static bool IsInstalled => _assembly.IsLoaded;

        private static bool FindAll()
        {
            if (!_assembly.IsLoaded)
                return false;

            bool snapshotFound = _capture.IsValid && _predict.IsValid && _getIsCurrent.IsValid && _getOffMainThread.IsValid;
            bool shapeFound = _hasShape.IsValid && _vesselAero.IsValid && _getVehicleAero.IsValid && _getVoxelizing.IsValid && _getHasNewShape.IsValid;
            bool airFound = _getGasProperties.IsValid && _gasDensity.IsValid && _getSpeedOfSound.IsValid;

            bool found = snapshotFound && shapeFound && airFound;
            Debug.Log(found
                ? "[MechJeb] FAR found: the landing simulation uses its aerodynamics"
                : "[MechJeb] this version of FAR is not supported (0.17 or later is needed): the landing simulation uses an estimate from stock's drag cubes");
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

            /// <summary>Whether <see cref="Predict" /> works off the main thread.</summary>
            public readonly bool OffMainThread;

            // the delegates hold FAR's snapshot as their first argument, whose type is not known here
            internal Snapshot(object snapshot)
            {
                OffMainThread = (bool)_getOffMainThread.Invoke(snapshot, _noArguments);
                _isCurrent    = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), snapshot, _getIsCurrent.MethodInfo()!);
                _predictor    = (PredictDelegate)Delegate.CreateDelegate(typeof(PredictDelegate), snapshot, _predict.MethodInfo()!);
            }

            /// <summary>Whether FAR still predicts with the shape it was taken with. Any thread.</summary>
            public bool IsCurrent => _isCurrent();

            /// <summary>
            ///     The force (kN) and the torque (kN m) about the centre of mass the vessel had at the snapshot, in the world's axes of that
            ///     moment, with the controls at neutral. False when the vessel has changed since, or when FAR failed. Any thread if
            ///     <see cref="OffMainThread" />.
            /// </summary>
            public bool Predict(Vector3 airVelocity, Vector3d latLonAltitude, double ut, out Vector3 force, out Vector3 torque) =>
                _predictor(out force, out torque, airVelocity, latLonAltitude, ut, 0, 0, 0);
        }
    }
}
