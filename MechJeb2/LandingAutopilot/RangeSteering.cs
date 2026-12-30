using MechJebLib.Aerodynamics;
using MechJebLib.Utils;
using UnityEngine;

namespace MuMech
{
    namespace Landing
    {
        /// <summary>
        ///     Chooses the angle of attack that brings the landing level with the target along the ground track, around the one of the entry
        ///     attitude (0 for a capsule, about 40 for a shuttle, belly first). It has the landing simulated for a few angles, one at a
        ///     time, takes the angle between them that reaches the target, and starts again around that one. An angle is held until the
        ///     parachutes open or the vessel falls almost straight down. The simulation knows the vessel's lift, and how much of an angle
        ///     its torque can hold.
        /// </summary>
        internal sealed class RangeSteering
        {
            // How far it goes at most, in degrees, from what the vessel can hold of the entry attitude's angle (SteeringAngle.Range): the side
            // that meets the air stays the one the player chose.
            private const double MAX_CHANGE = 15;

            // the lift doesn't grow evenly with the angle, so two of the angles are close to the one held now
            private const double NEAR_ANGLE = 2;

            // seconds of real time from the start of a simulation to the next one: a round takes about one
            private const float SIMULATION_INTERVAL = 0.2f;

            /// <summary>There is a track left to steer along: the vessel doesn't fall almost straight down. The simulation uses it as well.</summary>
            public static bool HasTrack(Vector3d airVelocity, Vector3d up)
            {
                double horizontalSpeed = Vector3d.Exclude(up, airVelocity).magnitude;
                return horizontalSpeed > 0.1 * airVelocity.magnitude;
            }

            // the landings simulated for one choice of the angle
            private sealed class Round
            {
                public readonly EntryAttitude Attitude;

                // in increasing order
                public readonly double[] Angles;

                // how far past the target the landing of each one is, in m, for those before Next
                public readonly double[] PastTarget;
                public int Next;

                public Round(EntryAttitude attitude, double[] angles)
                {
                    Attitude   = attitude;
                    Angles     = angles;
                    PastTarget = new double[angles.Length];
                }
            }

            private readonly MechJebCore _core;

            // null while the landing doesn't steer
            private Round _round;

            // what the vessel can hold of the entry attitude's angle now, from the last simulation; NaN before the first
            private double _heldEntryAngle = double.NaN;

            // a simulation is on its way
            private bool  _running;
            private float _nextStart;

            public RangeSteering(MechJebCore core) => _core = core;

            /// <summary>The angle of attack to hold, in degrees, nose up: the one of the entry attitude until the first round is done.</summary>
            public double Angle { get; private set; }

            /// <summary>Whenever the landing doesn't steer.</summary>
            public void Reset()
            {
                _round          = null;
                _heldEntryAngle = double.NaN;
                Angle           = _core.Landing.EntryAttitude.AngleOfAttack;
            }

            /// <summary>On every physics tick while the landing steers.</summary>
            public void Update()
            {
                bool entryAttitudeChanged = _round != null && _round.Attitude != _core.Landing.EntryAttitude;
                if (entryAttitudeChanged)
                    Reset();
                _round ??= NewRound();

                if (_running || Time.realtimeSinceStartup < _nextStart)
                    return;

                _nextStart = Time.realtimeSinceStartup + SIMULATION_INTERVAL;
                _running   = StartNext(_round);
            }

            private Round NewRound()
            {
                EntryAttitude attitude = _core.Landing.EntryAttitude;
                double held = double.IsNaN(_heldEntryAngle) ? attitude.AngleOfAttack : _heldEntryAngle;
                SteeringAngle.Range(attitude.AngleOfAttack, held, MAX_CHANGE, out double lowest, out double highest);

                double[] angles =
                {
                    lowest,
                    Statics.Clamp(Angle - NEAR_ANGLE, lowest, highest),
                    Statics.Clamp(Angle, lowest, highest),
                    Statics.Clamp(Angle + NEAR_ANGLE, lowest, highest),
                    highest
                };
                return new Round(attitude, angles);
            }

            // false when it can't start yet
            private bool StartNext(Round round)
            {
                double angle = round.Angles[round.Next];
                return _core.Landing.Predictor.Simulate(_core.vessel.orbit, round.Attitude, result => Record(round, result), angle);
            }

            // on the main thread; null when the simulation gave no answer: the same angle is simulated again
            private void Record(Round round, ReentrySimulation.Result result)
            {
                _running = false;

                // the landing stopped steering or the entry attitude changed meanwhile
                bool outdated = round != _round;
                if (outdated || result == null)
                    return;

                round.PastTarget[round.Next] = PastTarget(result);
                _heldEntryAngle              = result.HeldEntryAoA;
                round.Next++;
                if (round.Next < round.Angles.Length)
                    return;

                double angle = SteeringAngle.ToTarget(round.Angles, round.PastTarget, round.Attitude.AngleOfAttack);
                if (!double.IsNaN(angle))
                    Angle = angle;
                _round = NewRound();
            }

            // how far past the target it lands, along the ground track, in m; NaN when it doesn't land on that side of the body
            private double PastTarget(ReentrySimulation.Result result)
            {
                if (result.Outcome != ReentrySimulation.Outcome.LANDED)
                    return double.NaN;

                // where both points of the ground are now, from the body's centre
                Vector3d target = _core.Target.GetPositionTargetPosition();
                CelestialBody body = result.Body;
                Vector3d landing = body.GetWorldSurfacePosition(result.EndPosition.Latitude, result.EndPosition.Longitude, 0) - body.position;

                bool onTheFarSide = Vector3d.Dot(landing, target) < 0;
                if (onTheFarSide)
                    return double.NaN;

                // at the target, the direction of the great circle the vessel flies along
                Vector3d trackNormal = Vector3d.Cross(_core.VesselState.OrbitalPosition, _core.VesselState.SurfaceVelocity);
                Vector3d alongTrack = Vector3d.Cross(trackNormal, target).normalized;
                return Vector3d.Dot(landing - target, alongTrack);
            }
        }
    }
}
