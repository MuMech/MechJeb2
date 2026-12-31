#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Primitives;
using UnityEngine;
using static MechJebLib.Utils.Statics;

namespace MuMech
{
    /// <summary>
    ///     Fills the library's table model from FAR's predictions for the whole vessel.  They are made in rounds on another
    ///     thread, a few each time: what each command does at the present attitude, and the next entries of the table.
    /// </summary>
    internal sealed class FARPlaneAerodynamics : PlaneAerodynamics
    {
        /// <summary>That of FAR's control surfaces [s].</summary>
        private const double SURFACE_LAG = 0.25;

        /// <summary>From the start of a round to the start of the next [s].</summary>
        private const double TIME_BETWEEN_ROUNDS = 0.25;

        private const int ENTRIES          = TablePlaneModel.ANGLES * TablePlaneModel.PITCH_COMMANDS;
        private const int ENTRIES_IN_ROUND = 13;

        /// <summary>
        ///     The table is not trusted after this time without an answer [s].  FAR gives none while it works out a new shape: after
        ///     a part was lost, and all the time that a gear or a bay door moves.  The gear moves on the final, where a plane
        ///     without its autopilot is worse off than one with a table that is some seconds old.
        /// </summary>
        private const double LONGEST_SILENCE = 30;

        private const float SMALL_COMMAND = 0.05f;

        /// <summary>FAR's flap level, of 3.</summary>
        private const int FLAPS_FOR_TAKEOFF = 2;

        /// <summary>The entries of a glide: the angles of attack from -5° to 35°.</summary>
        private const int FIRST_GLIDE_ENTRY = 6 * TablePlaneModel.PITCH_COMMANDS;
        private const int GLIDE_ENTRIES     = 17 * TablePlaneModel.PITCH_COMMANDS;

        /// <summary>A plane that stands or rolls slowly is predicted at this speed, straight ahead [m/s]: at rest there is no air to feel.</summary>
        private const float SLOWEST_PREDICTED = 15;

        /// <summary>A craft that isn't at its glide yet is looked at with this speed, straight ahead [m/s].</summary>
        private const float SPEED_AHEAD = 150;

        private readonly TablePlaneModel _model = new TablePlaneModel(SURFACE_LAG);

        private Round?     _round;
        private Transform? _filledFor;
        private double     _timeOfRound, _timeOfAnswer;
        private int        _nextEntry;
        private double     _shareLiftingUp;

        /// <summary>The craft at each Mach number of a glide table, for the rows that are done.  Null when nobody asked for them.</summary>
        private List<TablePlaneModel>? _glideRows;

        private bool _roundIsForGlide;

        /// <summary>Null while the autopilot hasn't moved them.</summary>
        private int? _playersFlapLevel;

        public FARPlaneAerodynamics(MechJebCore core, double? altitudeAhead = null) : base(core, altitudeAhead) { }

        public override IPlaneAerodynamics Model => _model;

        /// <summary>Flaps that are fully out cost more drag than lift is won, which a takeoff can't afford.</summary>
        public override void MoveFlaps(bool areOut)
        {
            _playersFlapLevel ??= FARMod.FlapLevel(Vessel);
            int levelWhenOut = Vessel.LandedOrSplashed ? FLAPS_FOR_TAKEOFF : FARMod.FULL_FLAPS;
            FARMod.SetFlapLevel(Vessel, areOut ? levelWhenOut : 0);
        }

        public override void GiveFlapsBack()
        {
            bool isOnTheGround = Vessel != null && Vessel.LandedOrSplashed;
            if (_playersFlapLevel != null && isOnTheGround)
                FARMod.SetFlapLevel(Vessel!, _playersFlapLevel.Value);
            _playersFlapLevel = null;
        }

        private void ReadDeployment()
        {
            int level = FARMod.FlapLevel(Vessel);
            _model.HasFlaps = level >= 0;

            // FAR has its spoilers, and leaves the airbrakes to stock
            bool brakesOpen = FARMod.AreSpoilersOpen(Vessel) || AreAirbrakesOpen();
            FlapPosition flapsBefore = _model.Present.Flaps;
            _model.Present = new Deployment(FlapsAtLevel(level), brakesOpen);

            // the rows of a glide table are all for the same flaps
            if (_model.Present.Flaps != flapsBefore)
                ForgetGlideLoads();
        }

        /// <summary>The answer to a row that is still asked for would be taken for the first row of the next table.</summary>
        public override void ForgetGlideLoads()
        {
            _glideRows = null;
            if (_roundIsForGlide)
                _round = null;
        }

        /// <summary>FAR moves all flaps to one level: those below the full one are partly out.</summary>
        private static FlapPosition FlapsAtLevel(int level)
        {
            if (level <= 0)
                return FlapPosition.IN;
            return level == FARMod.FULL_FLAPS ? FlapPosition.OUT : FlapPosition.PARTLY_OUT;
        }

        private bool AreAirbrakesOpen()
        {
            foreach (Part part in Vessel.parts)
            foreach (PartModule module in part.Modules)
                if (module is ModuleAeroSurface airbrake && airbrake.deploy)
                    return true;
            return false;
        }

        public override void MoveTwoPositionBrakes(bool areOpen) => FARMod.SetSpoilers(Vessel, areOpen);

        public override void GiveTwoPositionBrakesBack(bool brakesKey) => FARMod.SetSpoilers(Vessel, brakesKey);

        public override bool IsReady => _filledFor != null && VesselState.Time - _timeOfAnswer < LONGEST_SILENCE;

        /// <summary>
        ///     Fills the whole table at once when there is none for these axes, which takes some tens of milliseconds.  When only the
        ///     parts have changed the old one stays, and the rounds replace it.
        /// </summary>
        public override void Rebuild(V3 command)
        {
            FindWheels();
            FindPitchLever();
            ReadAirless();
            ReadDeployment();
            _model.StartCommand(command);

            // one that is running is for the vessel as it was
            _round     = null;
            _nextEntry = 0;
            _glideRows = null;
            if (_filledFor != Vessel.ReferenceTransform)
                FillTheTable(command);
        }

        public override void Release()
        {
            _round     = null;
            _filledFor = null;
            _glideRows = null;
        }

        public override void ReadStep(V3 lastCommand)
        {
            _model.FollowCommand(lastCommand, TimeWarp.fixedDeltaTime);
            ReadAirless();

            TakeFinishedRound();
            if (_round != null)
                return;
            if (VesselState.Time - _timeOfRound >= TIME_BETWEEN_ROUNDS)
            {
                ReadDeployment();
                StartRound();
            }
            else
                StartNextGlideRow();
        }

        private void TakeFinishedRound()
        {
            if (_round == null || !_round.IsDone)
                return;

            if (_roundIsForGlide)
                TakeGlideRow(_round);
            else
                Take(_round);
            _round = null;
        }

        private void StartNextGlideRow()
        {
            if (_glideRows != null && _glideRows.Count < GlideTable.MachCount)
                StartGlideRow(_glideRows.Count);
        }

        public override bool FillGlideLoads(GlideTable table)
        {
            _glideRows ??= new List<TablePlaneModel>();
            if (IsAhead)
            {
                // nobody flies by it, so there are no steps to read
                TakeFinishedRound();
                if (_round == null)
                    StartNextGlideRow();
            }

            if (_glideRows.Count < GlideTable.MachCount)
                return false;

            // FAR predicts for the flaps as they are
            table.WithFlaps = null;
            table.Flaps     = _glideRows[0].Present.Flaps;
            FillAirAndBrakes(table);
            var filler = new GlideTableFiller();
            for (int row = 0; row < GlideTable.MachCount; row++)
                filler.FillRow(table, row, _glideRows[row], _glideRows[row].Present, VesselState.Mass, GlideGravity());
            table.ForgetSpeeds();
            _glideRows = null;
            return true;
        }

        private void StartGlideRow(int row)
        {
            FARMod.Air(Vessel.mainBody, Place(), VesselState.Time, out _, out double speedOfSound);
            Round? round = NewRound(V3.zero, FIRST_GLIDE_ENTRY, GLIDE_ENTRIES, GlideTable.Mach(row) * speedOfSound);
            if (round != null)
                Start(round, true);
        }

        /// <summary>A row that FAR gave no answer for is asked again.</summary>
        private void TakeGlideRow(Round round)
        {
            if (round.Failure != null)
                Debug.LogException(round.Failure);
            if (!round.Answered || _glideRows == null)
                return;

            var model = new TablePlaneModel(SURFACE_LAG) { InverseInertia = _model.InverseInertia, Present = round.Deployment };
            model.Airless.Torque = _model.Airless.Torque;
            round.WriteTo(model);
            _glideRows.Add(model);
        }

        public override double ShareLiftingUp() => _shareLiftingUp;

        private void ReadAirless()
        {
            _model.InverseInertia = InverseInertia();
            _model.Airless.Torque = AirlessTorque();
        }

        private void FindPitchLever()
        {
            Transform reference = Vessel.ReferenceTransform;
            Vector3 com = Vessel.CurrentCoM;
            double all = 0;
            double sum = 0;
            foreach (Part part in Vessel.parts)
            foreach (PartModule module in part.Modules)
            {
                double area = FARMod.WingArea(module);
                if (area <= 0)
                    continue;

                // the normal of a wing part is its forward axis, as is the belly's of the reference transform
                double upright = Vector3.Dot(part.partTransform.forward, reference.forward);
                double ahead = Vector3.Dot(part.partTransform.position - com, reference.up);
                double lifting = area * upright * upright;
                all += lifting;
                sum += lifting * ahead * ahead;
            }

            _model.PitchLeverSquared = all > 0 ? sum / all : 0;
        }

        private void FillTheTable(V3 command)
        {
            _filledFor = null;
            Round? round = NewRound(command, 0, ENTRIES, null);
            if (round == null)
                return;

            // hundreds of questions: the main thread can't wait for the landing prediction before each of them
            round.TakeTurn();
            try
            {
                round.Run();
                Take(round);
                if (round.Answered && round.FindShareLiftingUp(out _shareLiftingUp))
                    _filledFor = Vessel.ReferenceTransform;
            }
            finally
            {
                round.EndTurn();
            }
        }

        private void StartRound()
        {
            _timeOfRound = VesselState.Time;
            Round? round = NewRound(_model.ReachedCommand, _nextEntry, ENTRIES_IN_ROUND, null);
            if (round == null)
                return;

            _nextEntry = (_nextEntry + ENTRIES_IN_ROUND) % ENTRIES;
            Start(round, false);
        }

        private void Start(Round round, bool isForGlide)
        {
            _round           = round;
            _roundIsForGlide = isForGlide;
            if (round.OffMainThread)
                ThreadPool.QueueUserWorkItem(_ => round.Run());
            else
                round.Run();
        }

        /// <summary>For the air: latitude, longitude and altitude.</summary>
        private Vector3d Place() => new Vector3d(Vessel.latitude, Vessel.longitude, Altitude);

        /// <param name="command"></param>
        /// <param name="firstEntry"></param>
        /// <param name="entries"></param>
        /// <param name="speed">Straight ahead [m/s], or null for the velocity it has.</param>
        private Round? NewRound(V3 command, int firstEntry, int entries, double? speed)
        {
            // while FAR works out a new shape it predicts with the old one, dropped parts included
            FARMod.Snapshot? snapshot = FARMod.HasFinishedTheShapeOf(Vessel) ? FARMod.Capture(Vessel) : null;
            if (snapshot == null)
                return null;

            Vector3 velocity = VesselState.SurfaceVelocity;
            double airTemperature = Vessel.atmosphericTemperature;
            if (IsAhead)
            {
                velocity       = SPEED_AHEAD * Vessel.ReferenceTransform.up;
                airTemperature = FlightGlobals.getExternalTemperature(Altitude, Vessel.mainBody);
            }
            else
            {
                _model.StalledShare = FARMod.StalledShare(Vessel);
            }

            if (speed != null)
                velocity = (float)speed.Value * Vessel.ReferenceTransform.up;
            else if (velocity.magnitude < SLOWEST_PREDICTED)
                velocity = SLOWEST_PREDICTED * Vessel.ReferenceTransform.up;
            return new Round(snapshot, Vessel, _model.Present, Place(), airTemperature, VesselState.Time, velocity, command, firstEntry, entries);
        }

        private void Take(Round round)
        {
            if (round.Failure != null)
                Debug.LogException(round.Failure);
            if (!round.Answered)
                return;

            _timeOfAnswer = VesselState.Time;
            round.WriteTo(_model);
        }

        /// <summary>Some predictions from one snapshot.  Made on the main thread, run on any, and read once it is done.</summary>
        private sealed class Round
        {
            private readonly FARMod.Snapshot _snapshot;
            private readonly Quaternion      _toWorld;
            private readonly Quaternion      _toLocal;
            private readonly Vector3         _velocity;
            private readonly Vector3d        _place;
            private readonly double          _time;
            private readonly double          _temperature;
            private readonly double          _pressure;
            private readonly V3              _command;
            private readonly int             _firstEntry;
            private readonly V3              _intakeDrag;

            private readonly V3[] _momentPerCommand = new V3[3];
            private readonly V3[] _force;
            private readonly V3[] _moment;

            private volatile bool _isDone;

            public bool IsDone => _isDone;

            /// <summary>Where the flaps and brakes were when the snapshot was taken.</summary>
            public Deployment Deployment { get; }

            /// <summary>Every prediction was made.  FAR makes none for a vessel that has changed since the snapshot.</summary>
            public bool Answered { get; private set; }

            public Exception? Failure { get; private set; }

            public bool OffMainThread => _snapshot.OffMainThread;

            public Round(FARMod.Snapshot snapshot, Vessel vessel, Deployment deployment, Vector3d place, double airTemperature, double time,
                Vector3 velocity, V3 command, int firstEntry, int entries)
            {
                Deployment   = deployment;
                _snapshot    = snapshot;
                _toWorld     = vessel.ReferenceTransform.rotation;
                _toLocal     = Quaternion.Inverse(_toWorld);
                _velocity    = velocity;
                _place       = place;
                _time        = time;
                _command     = command;
                _firstEntry  = firstEntry;
                _force       = new V3[entries];
                _moment      = new V3[entries];

                // FAR predicts with an air of its own, denser than the flight's
                FARMod.Air(vessel.mainBody, _place, _time, out double density, out double speedOfSound);
                _pressure = 0.5 * density * _velocity.sqrMagnitude / 1000;

                double speed = _velocity.magnitude;
                double mach = speed / speedOfSound;
                double heatScale = HighLogic.CurrentGame.Parameters.Difficulty.ReentryHeatScale;
                _temperature = Math.Max(airTemperature, vessel.mainBody.ShockTemperature(speed, mach, heatScale));

                _intakeDrag = PlaneAxes.ToBody(_toLocal * FARIntakes.DragLeftOut(vessel, _velocity, mach));
            }

            /// <summary>Until <see cref="EndTurn" />, no other thread asks FAR between the predictions.  Main thread.</summary>
            public void TakeTurn() => _snapshot.TakeTurn();

            public void EndTurn() => _snapshot.EndTurn();

            public void Run()
            {
                try
                {
                    Answered = PredictCommands() && PredictEntries();
                }
                catch (Exception e)
                {
                    Failure = e;
                }

                _isDone = true;
            }

            private bool PredictCommands()
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    // a command past full does nothing
                    V3 around = _command;
                    around[axis] = Clamp(around[axis], -1 + SMALL_COMMAND, 1 - SMALL_COMMAND);
                    V3 small = V3.zero;
                    small[axis] = SMALL_COMMAND;

                    // From the stall the wings have now. It matters in the present airflow; a glide row and a craft that is ahead of its glide
                    // are looked at straight ahead, where wings don't stay stalled.
                    if (!Predict(_velocity, around + small, WingsBefore.AS_IN_FLIGHT, out _, out V3 more))
                        return false;
                    if (!Predict(_velocity, around - small, WingsBefore.AS_IN_FLIGHT, out _, out V3 less))
                        return false;
                    _momentPerCommand[axis] = (more - less) / (2 * SMALL_COMMAND);
                }

                return true;
            }

            private bool PredictEntries()
            {
                for (int i = 0; i < _force.Length; i++)
                {
                    EntryAt(i, out int angle, out int pitchCommand);
                    var command = new V3(0, TablePlaneModel.PitchCommand(pitchCommand), 0);

                    // FAR's wings stay stalled to a few degrees below the angle they stall at: the table is for wings that weren't
                    Vector3 velocity = AlongBody(TablePlaneModel.Direction(angle));
                    if (!Predict(velocity, command, WingsBefore.CLEAN, out _force[i], out _moment[i]))
                        return false;
                }

                return true;
            }

            private void EntryAt(int index, out int angle, out int pitchCommand)
            {
                int entry = (_firstEntry + index) % ENTRIES;
                angle        = entry / TablePlaneModel.PITCH_COMMANDS;
                pitchCommand = entry % TablePlaneModel.PITCH_COMMANDS;
            }

            /// <summary>At the present speed, in a direction given in body axes.</summary>
            private Vector3 AlongBody(V3 direction)
            {
                var local = new Vector3((float)direction.y, (float)direction.x, (float)direction.z);
                return _velocity.magnitude * (_toWorld * local);
            }

            /// <summary>Force [kN] and moment [kN m] in body axes, for a dynamic pressure of 1 kPa.</summary>
            private bool Predict(Vector3 airVelocity, V3 command, WingsBefore wings, out V3 force, out V3 moment)
            {
                var question = new FARQuestion
                {
                    AirVelocity         = airVelocity,
                    DynamicPressurekPa  = _pressure,
                    LatLonAltitude      = _place,
                    Time                = _time,
                    Command             = command,
                    ExternalTemperature = _temperature,
                    Wings               = wings
                };
                bool answered = _snapshot.Predict(question, out Vector3 worldForce, out Vector3 worldTorque);
                force  = PlaneAxes.ToBody(_toLocal * worldForce) / _pressure;
                moment = PlaneAxes.TurnToBody(_toLocal * worldTorque) / _pressure;
                return answered;
            }

            /// <summary>Compares the lift of an angle of attack with the side force of as much sideslip.  Main thread.</summary>
            public bool FindShareLiftingUp(out double share)
            {
                double ahead = Math.Cos(Deg2Rad(10));
                double across = Math.Sin(Deg2Rad(10));
                share = 0;

                if (!Predict(AlongBody(new V3(ahead, 0, across)), V3.zero, WingsBefore.CLEAN, out V3 fromBelow, out _))
                    return false;
                if (!Predict(AlongBody(new V3(ahead, 0, -across)), V3.zero, WingsBefore.CLEAN, out V3 fromAbove, out _))
                    return false;
                if (!Predict(AlongBody(new V3(ahead, across, 0)), V3.zero, WingsBefore.CLEAN, out V3 fromTheRight, out _))
                    return false;
                if (!Predict(AlongBody(new V3(ahead, -across, 0)), V3.zero, WingsBefore.CLEAN, out V3 fromTheLeft, out _))
                    return false;

                double upward = Math.Abs(fromBelow.z - fromAbove.z);
                double sideways = Math.Abs(fromTheRight.y - fromTheLeft.y);
                share = upward / Math.Max(upward + sideways, 1e-6);
                return true;
            }

            public void WriteTo(TablePlaneModel model)
            {
                model.IntakeDrag = _intakeDrag;
                for (int axis = 0; axis < 3; axis++)
                    model.SetMomentPerCommand(axis, _momentPerCommand[axis]);

                for (int i = 0; i < _force.Length; i++)
                {
                    EntryAt(i, out int angle, out int pitchCommand);
                    model.SetLoads(angle, pitchCommand, _force[i], _moment[i]);
                }
            }
        }
    }
}
