using MechJebLib.Aerodynamics;
using MechJebLib.Utils;
using UnityEngine;

namespace MuMech
{
    namespace Landing
    {
        /// <summary>
        ///     The way through the air of a landing: when to turn to the entry attitude, the angle of attack to ask for, and what the
        ///     predictions say of it. The settings are the landing autopilot's.
        /// </summary>
        internal sealed class EntryControl
        {
            public enum Warning { NONE, NOT_HELD, UNSTABLE }

            // The course corrections end this long before the atmosphere, in seconds, to turn to the entry attitude: a spaceplane on weak
            // reaction wheels turns at little more than a degree per second.
            private const double TURN_LEAD = 120;

            // A vessel at the limit is found stable by one prediction and unstable by the next: the worst warning stays this long, in
            // seconds of real time, after the last prediction that gave it.
            private const float WARNING_HOLD = 10;

            // How fast the angle of attack asked for changes in the air, in degrees per second. The steering can want 15 degrees less from one
            // tick to the next. Control surfaces turn at a limited speed: a jump sends them from one end to the other, always too late, and a
            // plane without RCS then swings about the new angle for a minute.
            private const double ANGLE_RATE = 2;

            private readonly MechJebCore   _core;
            private readonly RangeSteering _steering;

            // the angle of attack asked for now, in degrees; NaN before the landing's first tick
            private double _askedAngle = double.NaN;

            // when the hold ends, and the entry attitude the warning is about
            private float         _warningEnd;
            private EntryAttitude _warningAttitude;

            public EntryControl(MechJebCore core)
            {
                _core       = core;
                _steering   = new RangeSteering(core);
                AngleSearch = new EntryAngleSearch(core);
            }

            private MechJebModuleLandingAutopilot Landing     => _core.Landing;
            private VesselState                   VesselState => _core.VesselState;
            private CelestialBody                 MainBody    => _core.vessel.mainBody;

            /// <summary>The search for the closest angle of attack that holds all the way down.</summary>
            public EntryAngleSearch AngleSearch { get; }

            /// <summary>What the predictions say of the attitude the landing holds; only while it is engaged.</summary>
            public Warning CurrentWarning { get; private set; }

            /// <summary>The altitude <see cref="CurrentWarning" /> starts at, in km.</summary>
            public double WarningAltitude { get; private set; } = double.NaN;

            /// <summary>When a landing starts, and when it stops.</summary>
            public void Reset()
            {
                _steering.Reset();
                _askedAngle = double.NaN;
                ClearWarning();
            }

            /// <summary>On every physics tick of a landing.</summary>
            public void Update()
            {
                // the next steering starts from the angle of the entry attitude: a course correction in between moves the landing
                if (Steers)
                    _steering.Update();
                else
                    _steering.Reset();

                UpdateAskedAngle();

                if (VesselState.ParachuteDeployed)
                    ClearWarning();
                else
                    UpdateWarning();
            }

            /// <summary>The steering needs the lift the vessel has: an estimate with FAR installed gives a small part of it.</summary>
            public bool SteeringAvailable => !Landing.Predictor.FARIsOnlyEstimated;

            /// <summary>The landing steers with the angle of attack now.</summary>
            public bool Steers
            {
                get
                {
                    bool maySteer = Landing.SteerInAir && Landing.LandAtTarget && SteeringAvailable;
                    if (!maySteer)
                        return false;

                    bool coasting = Landing.CurrentStep is CoastToDeceleration && !VesselState.ParachuteDeployed;
                    if (!coasting)
                        return false;

                    bool inTheAir = MainBody.atmosphere && VesselState.AltitudeASL < MainBody.RealMaxAtmosphereAltitude();
                    bool stageLeftToDrop = Landing.EntryDropStage >= 0;
                    bool hasTrack = RangeSteering.HasTrack(VesselState.SurfaceVelocity, VesselState.Up);
                    return inTheAir && !stageLeftToDrop && hasTrack;
                }
            }

            /// <summary>The angle of attack the landing steers with now, in degrees; null when it doesn't steer.</summary>
            public double? SteeredAngle
            {
                get
                {
                    if (Steers)
                        return _steering.Angle;
                    return null;
                }
            }

            /// <summary>The landing only follows the airflow, heat shield first.</summary>
            public bool HoldsRetrograde => Landing.EntryAttitudeIsDefault && !Steers;

            /// <summary>The attitude the attitude control is given. In the air, its angle moves steadily to the one the landing wants.</summary>
            public EntryAttitude AskedAttitude => Landing.EntryAttitude.WithAngle(_askedAngle);

            private void UpdateAskedAngle()
            {
                double wanted = WantedAngle();

                bool inTheAir = VesselState.DragAcceleration >= 0.01;
                if (!inTheAir || double.IsNaN(_askedAngle))
                {
                    _askedAngle = wanted;
                    return;
                }

                double step = ANGLE_RATE * Time.fixedDeltaTime;
                _askedAngle += Statics.Clamp(wanted - _askedAngle, -step, step);
            }

            // The angle of the steering or of the entry attitude, or less when the last prediction found that the vessel can't hold the one of
            // the entry attitude. Asked for more, the control stays at full pitch against the air, far from its target, and lets go of the
            // roll and the yaw: a plane then swings off its track.
            private double WantedAngle()
            {
                double entryAngle = Landing.EntryAttitude.AngleOfAttack;
                double wanted = SteeredAngle ?? entryAngle;

                bool knowsHeldAngle = Landing.PredictionReady && IsAboutTheEntryAttitude(Landing.Prediction);
                return knowsHeldAngle ? SteeringAngle.Flown(wanted, entryAngle, Landing.Prediction.HeldEntryAoA) : wanted;
            }

            /// <summary>There is an entry attitude to hold, and the atmosphere is less than the turn's lead away.</summary>
            public bool TurnDue
            {
                get
                {
                    bool reachesTheAir = MainBody.atmosphere && _core.vessel.orbit.PeA <= MainBody.RealMaxAtmosphereAltitude();
                    if (!reachesTheAir || Landing.EntryAttitudeIsDefault)
                        return false;

                    return AtmosphereEntryTime() - VesselState.Time < TURN_LEAD;
                }
            }

            /// <summary>When the vessel meets the atmosphere, on an orbit that reaches it; now when it is in it.</summary>
            public double AtmosphereEntryTime()
            {
                double atmosphereAltitude = MainBody.RealMaxAtmosphereAltitude();
                if (VesselState.AltitudeASL < atmosphereAltitude)
                    return VesselState.Time;

                return _core.vessel.orbit.NextTimeOfRadius(VesselState.Time, MainBody.Radius + atmosphereAltitude);
            }

            // the player can change the entry attitude, or engage the landing, after a prediction started
            private bool IsAboutTheEntryAttitude(ReentrySimulation.Result result) => result.EntryAttitude == Landing.EntryAttitude;

            private void UpdateWarning()
            {
                if (_warningAttitude != Landing.EntryAttitude)
                    ClearWarning();
                _warningAttitude = Landing.EntryAttitude;

                Warning warning = PredictedWarning(out double altitude);
                bool heldLongEnough = Time.realtimeSinceStartup > _warningEnd;
                if (warning < CurrentWarning && !heldLongEnough)
                    return;

                CurrentWarning  = warning;
                WarningAltitude = altitude / 1000;
                _warningEnd     = Time.realtimeSinceStartup + WARNING_HOLD;
            }

            private void ClearWarning()
            {
                CurrentWarning  = Warning.NONE;
                WarningAltitude = double.NaN;
            }

            // the last prediction's, and the altitude it starts at, in m
            private Warning PredictedWarning(out double altitude)
            {
                altitude = double.NaN;
                ReentrySimulation.Result result = Landing.Prediction;
                if (result == null || !IsAboutTheEntryAttitude(result))
                    return Warning.NONE;

                if (!double.IsNaN(result.UnstableFromASL))
                {
                    altitude = result.UnstableFromASL;
                    return Warning.UNSTABLE;
                }

                if (!double.IsNaN(result.NotHeldFromASL))
                {
                    altitude = result.NotHeldFromASL;
                    return Warning.NOT_HELD;
                }

                return Warning.NONE;
            }
        }
    }
}
