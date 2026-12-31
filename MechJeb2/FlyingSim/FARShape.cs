#nullable enable

using System;
using MechJebLib.Aerodynamics;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using MechJebLibBindings;
using UnityEngine;

namespace MuMech
{
    /// <summary>
    ///     What the air does to a vessel in FAR, for the shape it had when this was made, with its control surfaces and with its wings clean
    ///     or stalled. FAR is only asked for what is needed, and the answers are kept: the simulations share one of these. It doesn't know
    ///     whether the wings of a simulation are stalled: the caller remembers it.
    /// </summary>
    public sealed class FARShape
    {
        // the drag area is steep below Mach 0.9, and the pitching moment bends often between Mach 1.5 and 3
        private static readonly double[] _machs =
        {
            0.05, 0.1, 0.2, 0.3, 0.35, 0.4, 0.45, 0.5, 0.55, 0.6, 0.7, 0.8, 0.9, 1, 1.1, 1.3, 1.5, 1.625, 1.75, 2, 2.25, 2.5, 2.775, 3, 4, 6,
            10, 15, 25
        };

        // For what the control surfaces do. Below Mach 0.7 there are fewer than above: on a line between these it is within 3 % of the force
        // up to Mach 0.3, and within 1 % from there on. All of them are in the ones above.
        private static readonly double[] _effectMachs =
        {
            0.05, 0.3, 0.5, 0.7, 0.8, 0.9, 1, 1.1, 1.3, 1.5, 1.625, 1.75, 2, 2.25, 2.5, 2.775, 3, 4, 6, 10, 15, 25
        };

        // over the depth of the atmosphere: the drag area depends on the altitude only where the air is thin
        private static readonly double[] _altitudeFractions = { 0, 0.4, 0.5, 0.55, 0.6, 0.65, 0.7, 0.75, 0.8, 0.85, 0.9, 0.98 };

        // for what the control surfaces do and for the stalled wings, which hardly depend on the altitude
        private static readonly double[] _coarseAltitudeFractions = { 0, 0.5, 0.98 };

        // wings stall within a few degrees
        private const double ANGLE_STEP = 2.5;

        // above it FAR's wings don't stall at the angles an entry flies
        private const double HIGHEST_STALL_MACH = 1.5;

        private static readonly double[] _stallMachs       = Array.FindAll(_machs, mach => mach <= HIGHEST_STALL_MACH);
        private static readonly double[] _stallEffectMachs = Array.FindAll(_effectMachs, mach => mach <= HIGHEST_STALL_MACH);

        // the largest angle from the nose or the tail at which clean and stalled wings are compared, in degrees
        private const double HIGHEST_STALL_ANGLE = 60;

        private const double NO_COMMAND      = 0;
        private const double FULL_PITCH_UP   = 1;
        private const double FULL_PITCH_DOWN = -1;

        // the air FAR predicts with at the altitudes of a grid
        private struct Air
        {
            public Vector3d LatLonAltitude;
            public double   Density;
            public double   SpeedOfSound;
            public double   Temperature;
        }

        private readonly FARMod.Snapshot  _snapshot;
        private readonly StallingAeroGrid _grid;

        private readonly Vessel        _vessel;
        private readonly CelestialBody _body;
        private readonly int           _partCount;

        // the part it is controlled from gives the vessel's frame
        private readonly Transform   _frame;
        private readonly QuaternionD _vesselToWorld;
        private readonly QuaternionD _worldToVessel;

        private readonly double _ut;
        private readonly double _reentryHeatScale;

        private readonly double[] _altitudes;
        private readonly double[] _coarseAltitudes;
        private readonly Air[]    _air;
        private readonly Air[]    _coarseAir;

        private volatile bool _predictionFailed;

        /// <summary>What <see cref="AeroAreas.PitchMoment" /> is about, in the vessel's frame.</summary>
        public readonly Vector3d CenterOfMass;

        /// <summary>
        ///     The shape FAR predicts with now, at the body the vessel is at, or null when it has none. It is the one before the last change until
        ///     <see cref="FARMod.HasFinishedTheShapeOf" />. Main thread only, which it holds for two questions. Throws when FAR can't be read, can't
        ///     predict this vessel off the main thread, or fails to predict it.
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

            _ut               = Planetarium.GetUniversalTime();
            _reentryHeatScale = HighLogic.CurrentGame.Parameters.Difficulty.ReentryHeatScale;
            _altitudes        = Array.ConvertAll(_altitudeFractions, fraction => fraction * _body.atmosphereDepth);
            _coarseAltitudes  = Array.ConvertAll(_coarseAltitudeFractions, fraction => fraction * _body.atmosphereDepth);
            _air              = Array.ConvertAll(_altitudes, AirAt);
            _coarseAir        = Array.ConvertAll(_coarseAltitudes, AirAt);
            _grid             = MakeGrid();
        }

        private StallingAeroGrid MakeGrid()
        {
            bool hasPitchControls = FindPitchControls();

            var cleanAtNeutral = new AeroGrid(_machs, _altitudes, ANGLE_STEP,
                (mach, altitude, angle) => Predict(mach, _air[altitude], angle, NO_COMMAND, WingsBefore.CLEAN));
            ControlledAeroGrid clean = WithControls(cleanAtNeutral, _effectMachs, WingsBefore.CLEAN, hasPitchControls);
            if (!_snapshot.KnowsStall)
                return new StallingAeroGrid(clean, null, _stallMachs, HIGHEST_STALL_ANGLE);

            var stalledAtNeutral = new AeroGrid(_stallMachs, _coarseAltitudes, ANGLE_STEP,
                (mach, altitude, angle) => Predict(mach, _coarseAir[altitude], angle, NO_COMMAND, WingsBefore.STALLED));
            ControlledAeroGrid stalled = WithControls(stalledAtNeutral, _stallEffectMachs, WingsBefore.STALLED, hasPitchControls);
            return new StallingAeroGrid(clean, stalled, _stallMachs, HIGHEST_STALL_ANGLE);
        }

        // a full command changes the pitching moment
        private bool FindPitchControls()
        {
            const double MACH = 1;
            const double ANGLE = 0;
            Air seaLevel = _coarseAir[0];
            AeroAreas? atNeutral;
            AeroAreas? atPitchUp;

            _snapshot.TakeTurn();
            try
            {
                atNeutral = Predict(MACH, seaLevel, ANGLE, NO_COMMAND, WingsBefore.CLEAN);
                atPitchUp = Predict(MACH, seaLevel, ANGLE, FULL_PITCH_UP, WingsBefore.CLEAN);
            }
            finally
            {
                _snapshot.EndTurn();
            }

            if (atNeutral == null || atPitchUp == null)
                throw new InvalidOperationException("it could not predict the vessel's aerodynamics");

            return atPitchUp.Value.PitchMoment != atNeutral.Value.PitchMoment;
        }

        private ControlledAeroGrid WithControls(AeroGrid neutral, double[] machs, WingsBefore wings, bool hasPitchControls)
        {
            if (!hasPitchControls)
                return new ControlledAeroGrid(neutral, null, null);

            AeroGrid pitchUpEffect = EffectOf(FULL_PITCH_UP, neutral, machs, wings);
            AeroGrid pitchDownEffect = EffectOf(FULL_PITCH_DOWN, neutral, machs, wings);
            return new ControlledAeroGrid(neutral, pitchUpEffect, pitchDownEffect);
        }

        // what a pitch command adds to neutral, whose grid has all the points of this one
        private AeroGrid EffectOf(double pitchCommand, AeroGrid neutral, double[] machs, WingsBefore wings) =>
            new AeroGrid(machs, _coarseAltitudes, ANGLE_STEP, (mach, altitude, angle) =>
            {
                AeroAreas? atNeutral = neutral.At(mach, _coarseAltitudes[altitude], angle);
                AeroAreas? withCommand = Predict(mach, _coarseAir[altitude], angle, pitchCommand, wings);
                return withCommand - atNeutral;
            });

        private Air AirAt(double altitude)
        {
            var air = new Air { LatLonAltitude = new Vector3d(_vessel.latitude, _vessel.longitude, altitude) };
            FARMod.Air(_body, air.LatLonAltitude, _ut, out air.Density, out air.SpeedOfSound);
            air.Temperature = _body.GetTemperature(altitude);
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

        /// <summary>The vessel has control surfaces of FAR that pitch it. Any thread.</summary>
        public bool HasPitchControls => _grid.HasPitchControls;

        /// <summary>
        ///     Null when FAR is needed for the answer and can't give one: the vessel has changed, or the prediction failed. Any thread, which it
        ///     holds for up to eight questions without a pitch command and 32 with one, for up to 50 that find whether the wings are stalled
        ///     the first time at a Mach number, and for those of other threads before each of them (<see cref="FARMod.Snapshot.Predict" />).
        /// </summary>
        /// <param name="localVelocity">Through the air, in the vessel's frame, in its pitch plane</param>
        /// <param name="mach">The Mach number</param>
        /// <param name="altitude">Above the sea, in m</param>
        /// <param name="pitchCommand">What the control surfaces follow, from -1, down, to 1, up</param>
        /// <param name="wereStalled">The wings were stalled just before</param>
        public AeroAreas? At(Vector3d localVelocity, double mach, double altitude, double pitchCommand, bool wereStalled)
        {
            V3 flightDirection = localVelocity.normalized.ToV3();
            return _grid.At(mach, altitude, AngleOf(localVelocity), pitchCommand, flightDirection, wereStalled);
        }

        /// <summary>
        ///     The wings are stalled in this airflow, given whether they were just before. They stay as they were when FAR is needed for the
        ///     answer and can't give one. Any thread, as <see cref="At" />.
        /// </summary>
        /// <param name="localVelocity">Through the air, in the vessel's frame, in its pitch plane</param>
        /// <param name="mach">The Mach number</param>
        /// <param name="wereStalled">The wings were stalled just before</param>
        public bool AreWingsStalled(Vector3d localVelocity, double mach, bool wereStalled) =>
            _grid.AreWingsStalled(mach, AngleOf(localVelocity), wereStalled);

        // The angle of attack of a vessel that flies nose first covers every attitude in its pitch plane: past 90 it is heat shield first.
        private static double AngleOf(Vector3d localVelocity)
        {
            double angle = Statics.Rad2Deg(Math.Atan2(localVelocity.z, localVelocity.y));

            // an angle of the grid must stay one: next to it, FAR is asked for twice the points
            return Math.Round(angle, 6);
        }

        // one point of a grid, on any thread
        private AeroAreas? Predict(double mach, in Air air, double angle, double pitchCommand, WingsBefore wings)
        {
            double speed = mach * air.SpeedOfSound;
            double dynamicPressurekPa = 0.0005 * air.Density * speed * speed;
            if (dynamicPressurekPa <= 0)
                return new AeroAreas();

            Vector3d localVelocity = speed * new EntryAttitude(true, angle).FlowDirection;
            var question = new FARQuestion
            {
                AirVelocity         = _vesselToWorld * localVelocity,
                DynamicPressurekPa  = dynamicPressurekPa,
                LatLonAltitude      = air.LatLonAltitude,
                Time                = _ut,
                Command             = new V3(0, pitchCommand, 0),
                ExternalTemperature = Math.Max(air.Temperature, _body.ShockTemperature(speed, mach, _reentryHeatScale)),
                Wings               = wings
            };
            if (!_snapshot.Predict(question, out Vector3 force, out Vector3 torque))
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
