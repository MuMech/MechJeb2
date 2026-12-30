#nullable enable

using System;
using MechJebLib.Aerodynamics;
using MechJebLib.Utils;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     What the air does to a vessel in FAR, for the shape it had when this was made. FAR is only asked for what is needed, and the
    ///     answers are kept: the simulations share one of these.
    /// </summary>
    public sealed class FARShape
    {
        // the drag area is steep below Mach 0.9
        private static readonly double[] _machs =
        {
            0.05, 0.1, 0.2, 0.3, 0.35, 0.4, 0.45, 0.5, 0.55, 0.6, 0.7, 0.8, 0.9, 1, 1.1, 1.3, 1.5, 1.75, 2, 2.5, 3, 4, 6, 10, 15, 25
        };

        // over the depth of the atmosphere: the drag area depends on the altitude only where the air is thin
        private static readonly double[] _altitudeFractions = { 0, 0.4, 0.5, 0.55, 0.6, 0.65, 0.7, 0.75, 0.8, 0.85, 0.9, 0.98 };

        private const double ANGLE_STEP = 5;

        // the air FAR predicts with at the altitudes of the grid
        private struct Air
        {
            public Vector3d LatLonAltitude;
            public double   Density;
            public double   SpeedOfSound;
        }

        private readonly FARMod.Snapshot _snapshot;
        private readonly AeroGrid        _grid;

        private readonly Vessel        _vessel;
        private readonly CelestialBody _body;
        private readonly int           _partCount;

        // the part it is controlled from gives the vessel's frame
        private readonly Transform   _frame;
        private readonly QuaternionD _vesselToWorld;
        private readonly QuaternionD _worldToVessel;

        private readonly double _ut;
        private readonly Air[]  _air;

        private volatile bool _predictionFailed;

        /// <summary>What <see cref="AeroAreas.PitchMoment" /> is about, in the vessel's frame.</summary>
        public readonly Vector3d CenterOfMass;

        /// <summary>
        ///     The shape FAR predicts with now, at the body the vessel is at, or null when it has none. It is the one before the last change until
        ///     <see cref="FARMod.HasFinishedTheShapeOf" />. Main thread only. Throws when FAR can't be read, or can't predict this vessel off the
        ///     main thread.
        /// </summary>
        public static FARShape? Of(Vessel vessel)
        {
            FARMod.Snapshot? snapshot = FARMod.Capture(vessel);
            if (snapshot == null)
                return null;
            if (!snapshot.OffMainThread)
                throw new InvalidOperationException("it can't predict this vessel's aerodynamics in the background (a mod's atmosphere or part)");

            return new FARShape(vessel, snapshot);
        }

        private FARShape(Vessel vessel, FARMod.Snapshot snapshot)
        {
            _snapshot      = snapshot;
            _vessel        = vessel;
            _body          = vessel.mainBody;
            _partCount     = vessel.parts.Count;
            _frame         = vessel.GetTransform();
            _vesselToWorld = _frame.rotation;
            _worldToVessel = QuaternionD.Inverse(_vesselToWorld);
            CenterOfMass   = _frame.InverseTransformPoint(vessel.CoM);

            _ut = Planetarium.GetUniversalTime();
            double[] altitudes = Array.ConvertAll(_altitudeFractions, fraction => fraction * _body.atmosphereDepth);
            _air  = Array.ConvertAll(altitudes, AirAt);
            _grid = new AeroGrid(_machs, altitudes, ANGLE_STEP, Predict);
        }

        private Air AirAt(double altitude)
        {
            var air = new Air { LatLonAltitude = new Vector3d(_vessel.latitude, _vessel.longitude, altitude) };
            FARMod.Air(_body, air.LatLonAltitude, _ut, out air.Density, out air.SpeedOfSound);
            return air;
        }

        /// <summary>It is of this vessel, which has lost or gained no part since. Main thread only.</summary>
        public bool HasThePartsOf(Vessel vessel) => vessel == _vessel && vessel.parts.Count == _partCount;

        /// <summary>It is of this vessel, with the parts it has and where it is controlled from now. Main thread only.</summary>
        public bool IsOf(Vessel vessel, CelestialBody body)
        {
            bool sameFrame = vessel.GetTransform() == _frame;
            return HasThePartsOf(vessel) && sameFrame && body == _body;
        }

        /// <summary>FAR still predicts with this shape. Any thread.</summary>
        public bool IsCurrent => _snapshot.IsCurrent;

        /// <summary>FAR gave no answer once, though the vessel still had this shape. Any thread.</summary>
        public bool PredictionFailed => _predictionFailed;

        /// <summary>
        ///     Null when FAR is needed for the answer and can't give one: the vessel has changed, or the prediction failed. Any thread, which it
        ///     holds for up to eight predictions, a few milliseconds in all.
        /// </summary>
        /// <param name="localVelocity">Through the air, in the vessel's frame, in its pitch plane</param>
        /// <param name="mach">The Mach number</param>
        /// <param name="altitude">Above the sea, in m</param>
        public AeroAreas? At(Vector3d localVelocity, double mach, double altitude)
        {
            double angle = Statics.Rad2Deg(Math.Atan2(localVelocity.z, localVelocity.y));

            // an angle of the grid must stay one: next to it, FAR is asked for twice the points
            return _grid.At(mach, altitude, Math.Round(angle, 6));
        }

        // One point of the grid, on any thread. The angle of attack of a vessel that flies nose first covers every attitude in its pitch
        // plane: past 90 it is heat shield first.
        private AeroAreas? Predict(double mach, int altitude, double angle)
        {
            Air air = _air[altitude];
            double speed = mach * air.SpeedOfSound;
            double dynamicPressurekPa = 0.0005 * air.Density * speed * speed;
            if (dynamicPressurekPa <= 0)
                return new AeroAreas();

            Vector3d localVelocity = speed * new EntryAttitude(true, angle).FlowDirection;
            if (!_snapshot.Predict(_vesselToWorld * localVelocity, air.LatLonAltitude, _ut, out Vector3 force, out Vector3 torque))
            {
                if (_snapshot.IsCurrent)
                    _predictionFailed = true;
                return null;
            }

            Vector3d localForce = _worldToVessel * force;
            Vector3d localTorque = _worldToVessel * torque;
            return new AeroAreas
            {
                Force       = (localForce / dynamicPressurekPa).ToV3(),
                PitchMoment = localTorque.x / dynamicPressurekPa
            };
        }
    }
}
