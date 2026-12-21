extern alias JetBrainsAnnotations;
using System;
using KSP.Localization;
using UnityEngine;
using static MechJebLib.Utils.Statics;


namespace MuMech
{
    public class MechJebModuleAscentClassicAutopilot : ComputerModule, IAscentAutopilot
    {
        public MechJebModuleAscentClassicAutopilot(MechJebCore core) : base(core) { }

        public AscentStatus Status { get; } = new AscentStatus();

        UserPool IAscentAutopilot.Users => Users;

        private MechJebModuleAscentSettings AscentSettings => Core.AscentSettings;

        private MechJebModuleLaunchCountdown Countdown => Core.LaunchCountdown;

        /*
         * gravity turn path
         */

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool AutoPath = true;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public float AutoTurnPerc = 0.05f;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public float AutoTurnSpdFactor = 18.5f;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult TurnStartAltitude = new EditableDoubleMult(500, 1000);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult TurnStartVelocity = new EditableDoubleMult(50);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult TurnEndAltitude = new EditableDoubleMult(60000, 1000);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble TurnEndAngle = EditableRanges.Of(new EditableDouble(0), 0, 90);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult TurnShapeExponent = EditableRanges.Min(new EditableDoubleMult(0.4, 0.01), MIN_TURN_SHAPE_EXPONENT);

        public double AutoTurnStartAltitude =>
            MainBody.atmosphere ? MainBody.RealMaxAtmosphereAltitude() * AutoTurnPerc : Vessel.terrainAltitude + 25;

        public double AutoTurnStartVelocity => MainBody.atmosphere
            ? AutoTurnSpdFactor * AutoTurnSpdFactor * AutoTurnSpdFactor * 0.015625f
            : double.PositiveInfinity;

        public double AutoTurnEndAltitude =>
            MainBody.atmosphere
                ? Math.Min(MainBody.RealMaxAtmosphereAltitude() * 0.85, AscentSettings.DesiredOrbitAltitude)
                : Math.Min(30000, AscentSettings.DesiredOrbitAltitude * 0.85);

        /*
         * steering
         */

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool CorrectiveSteering = false;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble CorrectiveSteeringGain = new EditableDouble(3.0);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool LimitAoA = true;

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDouble MaxAoA = EditableRanges.Of(new EditableDouble(5), 0, 180);

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public readonly EditableDoubleMult AOALimitFadeoutPressure = new EditableDoubleMult(2500);

        /*
         * circularization
         */

        [Persistent(pass = (int)(Pass.TYPE | Pass.GLOBAL))]
        public bool SkipCircularization = false;

        private double _actualTurnStart;

        // the altitude above sea level the vessel was engaged at on the ground (0 when engaged in flight): from a site above the
        // turn start altitude the turn starts there, not from sea level
        private double _launchAltitude;

        protected override void OnModuleEnabled()
        {
            _placedCircularizeNode = false;
            _coastWarping = false;
            _mode = AscentMode.PRELAUNCH;
            _launchAltitude = Vessel.LandedOrSplashed ? Math.Max(VesselState.AltitudeASL, 0) : 0;
            _actualTurnStart = _launchAltitude;

            AscentSettings.ApplyOwnValues(this, false);
            Core.Attitude.Users.Add(this);
            Core.Thrust.Users.Add(this);
            if (AscentSettings.Autostage) Core.Staging.Users.Add(this);
            Countdown.Users.Add(this);

            Status.Set(Localizer.Format("#MechJeb_Ascent_status1")); //"Pre Launch"
        }

        protected override void OnModuleDisabled()
        {
            Core.Attitude.AttitudeDeactivate();
            if (!Core.RssMode)
                Core.Thrust.ThrustOff();
            Core.Thrust.Users.Remove(this);
            Core.Staging.Users.Remove(this);
            Countdown.Users.Remove(this);
            Countdown.Abort();
            AscentSettings.ReleaseOwnValues(this);

            Status.Set(Localizer.Format("#MechJeb_Ascent_status2")); //"Off"

            if (_placedCircularizeNode) Core.Node.Abort();
            if (_mode == AscentMode.COAST_TO_APOAPSIS) Core.Warp.MinimumWarp();
        }

        public double VerticalAscentEnd() => AutoPath ? AutoTurnStartAltitude : TurnStartAltitude;

        // a turn shape of 0 drops the pitch to the end angle the moment the turn starts
        private const double MIN_TURN_SHAPE_EXPONENT = 0.1;

        private double SpeedAscentEnd() => AutoPath ? AutoTurnStartVelocity : TurnStartVelocity;

        private bool IsVerticalAscent(double altitude, double velocity)
        {
            _actualTurnStart = Math.Min(_actualTurnStart, Math.Max(VerticalAscentEnd(), _launchAltitude));
            if (altitude < VerticalAscentEnd() && velocity < SpeedAscentEnd())
            {
                _actualTurnStart = Math.Max(_actualTurnStart, altitude);
                return true;
            }

            return false;
        }

        public double FlightPathAngle(double altitude, double velocity)
        {
            if (IsVerticalAscent(altitude, velocity)) return 90.0;

            return TurnAngle(altitude, _actualTurnStart);
        }

        /// <summary>
        ///     The planned path for the Ascent Path Editor's picture: vertical up to the turn start altitude, then the turn from
        ///     there. Unlike FlightPathAngle it neither reads nor moves the turn start of a flight in progress.
        /// </summary>
        public double PlannedFlightPathAngle(double altitude)
        {
            double turnStart = VerticalAscentEnd();
            return altitude < turnStart ? 90.0 : TurnAngle(altitude, turnStart);
        }

        private double TurnAngle(double altitude, double turnStart)
        {
            double turnEnd = AutoPath ? AutoTurnEndAltitude : TurnEndAltitude;

            if (altitude > turnEnd) return TurnEndAngle;

            // below the altitude the turn started at (falling back, or a different altitude reference) Pow of a negative base is NaN
            double turnFraction = altitude > turnStart ? (altitude - turnStart) / (turnEnd - turnStart) : 0;

            double turnShape = Math.Max(TurnShapeExponent, MIN_TURN_SHAPE_EXPONENT);

            return Mathf.Clamp((float)(90.0 - Math.Pow(turnFraction, turnShape) * (90.0 - TurnEndAngle)),
                0.01F, 89.99F);
        }

        private enum AscentMode { PRELAUNCH, VERTICAL_ASCENT, GRAVITY_TURN, COAST_TO_APOAPSIS, CIRCULARIZE }

        private AscentMode _mode;

        /// <summary>The phase flown now: the launch lasts until the vessel leaves the ground, as its "Awaiting liftoff" status says.</summary>
        public AscentPhase Phase
        {
            get
            {
                if (!Enabled) return AscentPhase.NONE;

                switch (_mode)
                {
                    case AscentMode.PRELAUNCH:
                        return AscentPhase.LAUNCH;
                    case AscentMode.VERTICAL_ASCENT:
                        return Countdown.Active || !Vessel.LiftedOff() || Vessel.Landed ? AscentPhase.LAUNCH : AscentPhase.RISE;
                    case AscentMode.GRAVITY_TURN:
                        return AscentPhase.TURN;
                    case AscentMode.COAST_TO_APOAPSIS:
                        return AscentPhase.COAST;
                    default:
                        return AscentPhase.ORBIT;
                }
            }
        }

        /// <summary>
        ///     While engaged, the circularization is skipped by its setting, and without an upgraded Tracking Station
        ///     (DriveCircularizationBurn).
        /// </summary>
        public bool Skips(AscentPhase phase) =>
            Enabled && phase == AscentPhase.ORBIT && (SkipCircularization || !Vessel.patchedConicsUnlocked());

        public string Diagnostics => _mode.ToString();

        /// <summary>
        ///     What the ascent does now, with its numbers, or null where the status says it all (on the pad). Made at each call: read it
        ///     at the window's refresh rate, not per frame.
        /// </summary>
        public string Detail
        {
            get
            {
                switch (Phase)
                {
                    case AscentPhase.RISE:
                        return Localizer.Format("#MechJeb_NewUI_AscentDetailRise", //Vertical ascent: <<1>> m to the turn
                            Math.Max(VerticalAscentEnd() - VesselState.AltitudeASL, 0).ToString("F0"));
                    case AscentPhase.TURN:
                        return Localizer.Format("#MechJeb_NewUI_AscentDetailTurn", Status.Text, //<<1>>: apoapsis <<2>> of <<3>> km
                            (Orbit.ApA / 1000).ToString("F1"), (AscentSettings.DesiredOrbitAltitude / 1000).ToString("F0"));
                    case AscentPhase.COAST:
                        return Localizer.Format("#MechJeb_NewUI_AscentDetailCoast", //Coasting to space: <<1>> of <<2>> km
                            (VesselState.AltitudeASL / 1000).ToString("F1"), (MainBody.RealMaxAtmosphereAltitude() / 1000).ToString("F0"));
                    case AscentPhase.ORBIT:
                        return CircularizationDetail();
                    default:
                        return null;
                }
            }
        }

        public void FillLines(string[] lines)
        {
            AscentLines.Clear(lines);
            if (!Enabled) return;

            switch (Phase)
            {
                case AscentPhase.LAUNCH:
                    lines[0] = Status.Text;
                    lines[1] = AscentLines.Target(AscentSettings.DesiredOrbitAltitude, AscentSettings.DesiredOrbitAltitude,
                        AscentSettings.DesiredInclination);
                    lines[2] = AscentLines.LiftoffIn(Countdown);
                    break;
                case AscentPhase.RISE:
                    lines[0] = Detail;
                    lines[1] = AscentLines.SpeedTwr(VesselState);
                    lines[2] = Localizer.Format("#MechJeb_NewUI_AscentLineNextGravityTurn"); //Next: the gravity turn
                    break;
                case AscentPhase.TURN:
                    lines[0] = Detail;
                    lines[1] = Localizer.Format("#MechJeb_NewUI_AscentLinePitchQ", //Pitch <<1>>°, Q <<2>> kPa
                        (_desiredPitch * UtilMath.Rad2Deg).ToString("F0"), (VesselState.DynamicPressure / 1000).ToString("F1"));
                    lines[2] = StageBurnLeft();
                    break;
                case AscentPhase.COAST:
                    lines[0] = Detail;
                    lines[1] = Localizer.Format("#MechJeb_NewUI_AscentLineApoapsis", //Apoapsis <<1>> of <<2>> km
                        (Orbit.ApA / 1000).ToString("F1"), (AscentSettings.DesiredOrbitAltitude / 1000).ToString("F0"));
                    if (!Skips(AscentPhase.ORBIT))
                        lines[2] = Localizer.Format("#MechJeb_NewUI_AscentLineNextCircularize", //Next: circularize, <<1>> m/s
                            OrbitalManeuverCalculator.DeltaVToCircularize(Orbit, Orbit.NextApoapsisTime(VesselState.Time)).magnitude.ToString("F0"));
                    break;
                case AscentPhase.ORBIT:
                    lines[0] = Detail ?? Status.Text;
                    lines[1] = AscentLines.OrbitNow(Orbit);
                    if (_placedCircularizeNode && Vessel.patchedConicSolver != null && Vessel.patchedConicSolver.maneuverNodes.Count > 0)
                        lines[2] = Localizer.Format("#MechJeb_NewUI_AscentLineBurnTime", Core.Node.NextNodeBurnTime()); //Burn time <<1>>
                    break;
            }
        }

        // "Stage burn: 1m 05s left" at full throttle, from the stage stats in the vessel's conditions; null with no stats
        private string StageBurnLeft()
        {
            MechJebModuleStageStats stats = Core.StageStats;
            stats.RequestUpdate();
            if (stats.AtmoStats.Count == 0) return null;

            return Localizer.Format("#MechJeb_NewUI_AscentLineStageLeft", //Stage burn: <<1>> left
                GuiUtils.TimeToDHMS(Math.Max(stats.AtmoStats[stats.AtmoStats.Count - 1].DeltaTime, 0)));
        }

        // "Circularization in 22s: 412 m/s" (the node is at the apoapsis; the burn starts before it), then "Circularizing:
        // 85 m/s to go"; null before the node is placed
        private string CircularizationDetail()
        {
            if (!_placedCircularizeNode || Vessel.patchedConicSolver == null || Vessel.patchedConicSolver.maneuverNodes.Count == 0)
                return null;

            ManeuverNode node = Vessel.patchedConicSolver.maneuverNodes[0];
            string dv = node.GetBurnVector(Orbit).magnitude.ToString("F0");
            return Core.Node.State == MechJebModuleNodeExecutor.States.BURN
                ? Localizer.Format("#MechJeb_NewUI_AscentDetailCircularizing", dv) //Circularizing: <<1>> m/s to go
                : Localizer.Format("#MechJeb_NewUI_AscentDetailCircularizeIn", //Circularization in <<1>>: <<2>> m/s
                    GuiUtils.TimeToDHMS(Math.Max(node.UT - VesselState.Time, 0)), dv);
        }

        public override void Drive(FlightCtrlState s)
        {
            AscentSettings.LimitingAoA = false;

            if (_mode == AscentMode.PRELAUNCH)
            {
                if (Countdown.DrivePrelaunch(Status)) _mode = AscentMode.VERTICAL_ASCENT;
                return;
            }

            // the countdown stages at T-0: until then the vessel waits on the pad
            if (Countdown.Active)
            {
                Status.Set(Localizer.Format("#MechJeb_Ascent_status6")); //"Awaiting liftoff"
                Core.Attitude.SetAxisControl(false, false, false);
                return;
            }

            Core.Solarpanel.DriveForAscent();
            Core.AntennaControl.DriveForAscent();

            switch (_mode)
            {
                case AscentMode.VERTICAL_ASCENT:
                    DriveVerticalAscent();
                    break;

                case AscentMode.GRAVITY_TURN:
                    DriveGravityTurn();
                    break;

                case AscentMode.COAST_TO_APOAPSIS:
                    DriveCoastToApoapsis();
                    break;

                case AscentMode.CIRCULARIZE:
                    if (!DriveCircularizationBurn()) Users.Clear();
                    break;
            }
        }

        private void DriveVerticalAscent()
        {
            if (!IsVerticalAscent(VesselState.AltitudeASL, VesselState.SpeedSurface)) _mode = AscentMode.GRAVITY_TURN;
            if (Orbit.ApA > AscentSettings.DesiredOrbitAltitude) _mode = AscentMode.COAST_TO_APOAPSIS;

            Core.Attitude.AttitudeToVerticalLaunch(
                OrbitalManeuverCalculator.HeadingForLaunchInclination(Vessel.orbit, AscentSettings.DesiredInclination, AscentSettings.DesiredOrbitAltitude.Val),
                AscentSettings.ForceRoll && VesselState.AltitudeBottom > AscentSettings.RollAltitude, AscentSettings.VerticalRoll, this);

            Core.Thrust.TargetThrottle = 1.0F;

            if (!Vessel.LiftedOff() || Vessel.Landed) Status.Set(Localizer.Format("#MechJeb_Ascent_status6")); //"Awaiting liftoff"
            else Status.Set(Localizer.Format("#MechJeb_Ascent_status18")); //"Vertical ascent"
        }

        private double _desiredHeading;
        private double _desiredPitch;

        private void DriveGravityTurn()
        {
            //stop the gravity turn when our apoapsis reaches the desired altitude
            if (Orbit.ApA > AscentSettings.DesiredOrbitAltitude)
            {
                _mode = AscentMode.COAST_TO_APOAPSIS;
                return;
            }

            //if we've fallen below the turn start altitude, go back to vertical ascent
            if (IsVerticalAscent(VesselState.AltitudeASL, VesselState.SpeedSurface))
            {
                _mode = AscentMode.VERTICAL_ASCENT;
                return;
            }

            Core.Thrust.TargetThrottle = ThrottleToRaiseApoapsis(Orbit.ApR, AscentSettings.DesiredOrbitAltitude + MainBody.Radius);
            if (Core.Thrust.TargetThrottle < 1.0F)
            {
                Core.Attitude.LimitedAttitudeTo(_desiredHeading, _desiredPitch * UtilMath.Rad2Deg, AscentSettings.ForceRoll, AscentSettings.TurnRoll,
                    ApplyAoALimiter, this);
                Status.Set(Localizer.Format("#MechJeb_Ascent_status21")); //"Fine tuning apoapsis"
                return;
            }

            _desiredPitch = FlightPathAngle(VesselState.AltitudeASL, VesselState.SpeedSurface) * UtilMath.Deg2Rad;

            if (CorrectiveSteering)
            {
                double actualFlightPathAngle = Math.Atan2(VesselState.SpeedVertical, VesselState.SpeedSurfaceHorizontal);

                double fpaError = _desiredPitch - actualFlightPathAngle;

                double difficulty = VesselState.SurfaceVelocity.magnitude * 0.02 / VesselState.ThrustAccel(Core.Thrust.TargetThrottle);
                difficulty = Clamp(difficulty, 0.1, 1.0);

                double steerOffset = CorrectiveSteeringGain * difficulty * fpaError;

                double steerAngle = Clamp(SafeAsin(steerOffset), -Math.PI / 6, Math.PI / 6);

                _desiredPitch = Clamp(_desiredPitch + steerAngle, -Math.PI / 2, Math.PI / 2);
            }

            _desiredHeading = OrbitalManeuverCalculator.HeadingForLaunchInclination(Vessel.orbit, AscentSettings.DesiredInclination, AscentSettings.DesiredOrbitAltitude.Val);
            Core.Attitude.LimitedAttitudeTo(_desiredHeading, _desiredPitch * UtilMath.Rad2Deg, AscentSettings.ForceRoll, AscentSettings.TurnRoll,
                ApplyAoALimiter, this);

            Status.Set(Localizer.Format("#MechJeb_Ascent_status22")); //"Gravity turn"
        }

        // whether the coast asked for its 2x physics warp
        private bool _coastWarping;

        private void DriveCoastToApoapsis()
        {
            if (VesselState.AltitudeASL > MainBody.RealMaxAtmosphereAltitude())
            {
                Core.Thrust.ThrustOff();
                _mode = AscentMode.CIRCULARIZE;
                Core.Warp.MinimumWarp();
                return;
            }

            // follow surface velocity to reduce flipping
            Core.Attitude.LimitedAttitudeTo(VesselState.OrbitalVelocity, AscentSettings.ForceRoll, AscentSettings.TurnRoll, ApplyAoALimiter, this);

            if (Orbit.ApA < AscentSettings.DesiredOrbitAltitude)
                Core.Thrust.TargetThrottle = ThrottleToRaiseApoapsis(Orbit.ApR, AscentSettings.DesiredOrbitAltitude + MainBody.Radius);
            else
                Core.Thrust.ThrustOff();

            if (AscentSettings.Autowarp)
            {
                Core.Warp.WarpPhysicsAtRate(2); // 2x physics warp
                _coastWarping = true;
            }
            else if (_coastWarping)
            {
                // Auto-warp unticked during the coast ends the warp it started
                Core.Warp.MinimumWarp();
                _coastWarping = false;
            }

            Status.Set(Localizer.Format("#MechJeb_Ascent_status23")); //"Coasting to edge of atmosphere"
        }

        private bool _placedCircularizeNode;

        private bool DriveCircularizationBurn()
        {
            if (!Vessel.patchedConicsUnlocked() || SkipCircularization)
                return false;

            if (_placedCircularizeNode)
            {
                //finished circularize
                if (Vessel.patchedConicSolver.maneuverNodes.Count == 0)
                    return false;

                // the node executor stopped with the node left (knocked off the burn, or aborted by the player): the
                // ascent ends there and leaves the node to the player, rather than hold the throttle at 0
                if (!Core.Node.Enabled)
                    return false;
            }
            else
            {
                //place circularization node
                Vessel.RemoveAllManeuverNodes();
                double ut = Orbit.NextApoapsisTime(VesselState.Time);
                //During the circularization burn, try to correct any inclination errors because it's better to combine the two burns.
                //  For example, if you're about to do a 1500 m/s circularization burn, if you combine a 200 m/s inclination correction
                //  into it, you actually only spend 1513 m/s to execute combined manuver.  Mechjeb should also do correction burns before
                //  this if possible, and this can't correct all errors... but it's better then nothing.
                //   (A better version of this should try to match inclination & LAN if target is specified)
                // FIXME? this inclination correction is unlikely to be at tha AN/DN and will throw the LAN off with anything other than high
                // TWR launches from equatorial launch sites -- should probably be made optional (or clip it if the correction is too large).
                // The sign of the inclination picks a northbound or southbound heading at the burn point, but the apoapsis may be
                // on the other half of the orbit from the launch: a polar ascent whose apoapsis is past the pole is going south
                // there, and +90 would turn the orbit around.  Both signs give the same inclination, so take the cheaper one, as
                // the launch heading does (Simple.DeltaVForLaunchInclination).
                Vector3d inclinationCorrection =
                    OrbitalManeuverCalculator.DeltaVToChangeInclination(Orbit, ut, AscentSettings.DesiredInclination);
                Vector3d otherWayCorrection =
                    OrbitalManeuverCalculator.DeltaVToChangeInclination(Orbit, ut, -AscentSettings.DesiredInclination);
                if (otherWayCorrection.magnitude < inclinationCorrection.magnitude)
                    inclinationCorrection = otherWayCorrection;
                // Circularize on the perturbed orbit rather than fixing the SMA to the desired altitude.  This
                // avoids errors that creep in when the orbit at this point is inaccurate while still circularizing.
                Vector3d circularizeCorrection =
                    OrbitalManeuverCalculator.DeltaVToCircularize(Orbit.PerturbedOrbit(ut, inclinationCorrection), ut);
                Vector3d dV = inclinationCorrection + circularizeCorrection;
                Vessel.PlaceManeuverNode(Orbit, dV, ut);
                _placedCircularizeNode = true;

                Core.Node.RCSOnly = false;
                Core.Node.ExecuteOneNode(this);
            }

            Status.Set(Localizer.Format(
                Core.Node.State == MechJebModuleNodeExecutor.States.BURN ? "#MechJeb_Ascent_status7" : "#MechJeb_Ascent_status8"));

            return true;
        }

        //data used by ThrottleToRaiseApoapsis
        private float _raiseApoapsisLastThrottle;
        private double _raiseApoapsisLastApR;
        private double _raiseApoapsisLastUT;
        private readonly MovingAverage _raiseApoapsisRatePerThrottle = new MovingAverage(3);

        //gives a throttle setting that reduces as we approach the desired apoapsis
        //so that we can precisely match the desired apoapsis instead of overshooting it
        private float ThrottleToRaiseApoapsis(double currentApR, double finalApR)
        {
            float desiredThrottle;

            if (currentApR > finalApR + 5.0)
            {
                desiredThrottle = 0.0F; //done, throttle down
            }
            else if (_raiseApoapsisLastUT > VesselState.Time - 1)
            {
                //reduce throttle as apoapsis nears target
                double instantRatePerThrottle =
                    (Orbit.ApR - _raiseApoapsisLastApR) / ((VesselState.Time - _raiseApoapsisLastUT) * _raiseApoapsisLastThrottle);
                instantRatePerThrottle = Math.Max(1.0, instantRatePerThrottle); //avoid problems from negative rates
                _raiseApoapsisRatePerThrottle.Value = instantRatePerThrottle;
                double desiredApRate = (finalApR - currentApR) / 1.0;
                desiredThrottle = Mathf.Clamp((float)(desiredApRate / _raiseApoapsisRatePerThrottle), 0.05F, 1.0F);
            }
            else
            {
                desiredThrottle = 1.0F; //no recent data point; just use max thrust.
            }

            //record data for next frame
            _raiseApoapsisLastThrottle = desiredThrottle;
            _raiseApoapsisLastApR = Orbit.ApR;
            _raiseApoapsisLastUT = VesselState.Time;

            return desiredThrottle;
        }

        private Vector3d ApplyAoALimiter(Vector3d desiredThrustVector)
        {
            if (!LimitAoA)
                return desiredThrustVector;

            double fade = VesselState.DynamicPressure < AOALimitFadeoutPressure ? AOALimitFadeoutPressure / VesselState.DynamicPressure : 1;
            AscentSettings.CurrentMaxAoA = IsFinite(fade) ? Math.Min(fade * MaxAoA, 180d) : 180d;
            AscentSettings.LimitingAoA = Vessel.altitude < MainBody.atmosphereDepth && Vector3d.Angle(VesselState.SurfaceVelocity, desiredThrustVector) > AscentSettings.CurrentMaxAoA;

            if (AscentSettings.LimitingAoA)
                desiredThrustVector = MathExtensions.RotateTowards(VesselState.SurfaceVelocity, desiredThrustVector, (float)(AscentSettings.CurrentMaxAoA * Mathf.Deg2Rad), 1).normalized;

            return desiredThrustVector;
        }
    }
}
