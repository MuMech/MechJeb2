/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     The numbers of the craft that the laws need, found from its aerodynamics a few times a second: how far it may pitch,
    ///     how much lift that gives, its stall speed, and how unstable it is.
    /// </summary>
    public sealed class CraftModel
    {
        /// <summary>The share of the pitch command that may be spent on holding an angle of attack.  The rest is for control.</summary>
        public const double PITCH_SHARE = 0.8;

        /// <summary>The same for a touchdown on a short runway.</summary>
        public const double MOST_PITCH_SHARE = 0.9;

        /// <summary>The share of the angle of attack at the lift peak that is used.</summary>
        private const double PEAK_SHARE = 0.9;

        /// <summary>The lift peak is behind when the lift is under this share of it.</summary>
        private const double PAST_THE_PEAK = 0.99;

        /// <summary>The craft counts as stalled when more of its wing area than this is: elevons alone don't make it so.</summary>
        private const double STALLED_SHARE = 0.3;

        /// <summary>The share of the highest angle of attack that is used until the flow is attached again.</summary>
        private const double RECOVERY_SHARE = 0.6;

        /// <summary>The same for a craft that was stalled from the start, so that its highest angle isn't known.</summary>
        private static readonly double _firstRecoveryAngle = Deg2Rad(8);

        /// <summary>The fastest pole that is flown without a warning [1/s].</summary>
        private const double WORST_POLE = 2;

        /// <summary>The angle of attack may grow by e in no less than this many times the lag of the controls.</summary>
        private const double LAGS_TO_REACT = 4;

        private static readonly double _smallestLimit  = Deg2Rad(1);
        private static readonly double _angleStep      = Deg2Rad(1);
        private static readonly double _steepestAngle  = Deg2Rad(45);
        private static readonly double _steepestDown   = Deg2Rad(-20);
        private const           double ATTACHED_ANGLE  = 0.05;
        private const           double SMALL_ANGLE     = 0.01;
        private const           double SMALL_RATE      = 0.01;
        private const           double LEAST_LIFT_LEFT = 0.3;

        /// <summary>
        ///     How far a pull or a push goes when its effect is measured.  A smaller one tells little of the rest where a surface turns
        ///     the plane unevenly.
        /// </summary>
        private const double COMMAND_TO_MEASURE = 0.4;

        /// <summary>A pitch command that turns the plane less than this does nothing [rad/s²].</summary>
        private const double SMALLEST_EFFECT = 1e-3;

        /// <summary>Of the pitch command, from one end to the other.</summary>
        private const double FULL_TRAVEL = 2;

        /// <summary>How far the elevator may change the lift slope: past that, it is too weak to tell.</summary>
        private const double LEAST_HELD_SHARE = 0.1;
        private const double MOST_HELD_SHARE  = 1.5;

        private const double LEAST_LOAD    = 0.01;
        private const double SPEED_STEP    = 0.95;
        private const double SLOWEST_STALL = 1;

        /// <summary>That of a flat plate at 45°.</summary>
        private const double MOST_DRAG_PER_LIFT = 1;

        /// <summary>Load factor per radian, with the controls still, and with the pitch command that holds the angle.</summary>
        private double _liftSlope, _heldLiftSlope;
        private double _slopePressure = 1;

        /// <summary>
        ///     What a pull and a push from the command that holds the angle do at once, before the angle has changed, for a full
        ///     command more: the load it adds [g], below 0 for an elevator behind, and how much it turns the plane [rad/s²].  The load
        ///     is that of the air alone, and wheels, gimbals and thrusters turn the plane too: they carry a part of the turn without a
        ///     load.  All are 0 when the command does nothing.
        /// </summary>
        private double _loadPerPull, _turnPerPull;
        private double _loadPerPush, _turnPerPush;

        /// <summary>The highest angle of attack found when the flow was last attached, 0 when it never was.</summary>
        private double _attachedLimit;

        /// <summary>The limits of the angle of attack [rad].</summary>
        public double HighestAngle { get; private set; }
        public double LowestAngle { get; private set; }

        /// <summary>
        ///     The true airspeed at which the highest angle of attack stops carrying the weight when the plane slows down from its
        ///     present speed, at the present height.
        /// </summary>
        public double StallSpeed { get; private set; }

        /// <summary>The highest angle of attack near the ground, or 0 [rad].  The tail touches it if the nose is higher.</summary>
        public double AngleAtGround;

        /// <summary>
        ///     The true airspeed at which that angle carries the weight.  0 when no such angle is set, and when the plane can't fly
        ///     at it.
        /// </summary>
        public double SpeedAtGroundAngle { get; private set; }

        /// <summary>
        ///     The stall speed with <see cref="MOST_PITCH_SHARE" /> of the pitch command, and with the tail off the ground.  0 when no
        ///     angle at the ground is set.
        /// </summary>
        public double SlowestStallSpeed { get; private set; }

        /// <summary>The load factor that the highest angle of attack gives at the present speed.</summary>
        public double HighestLoad { get; private set; }

        /// <summary>The flow over the wing has separated.  The angle of attack is kept low until it is attached again.</summary>
        public bool Stalled { get; private set; }

        /// <summary>How fast the angle of attack runs away without control [1/s].  Below 0 it settles.</summary>
        public double UnstablePole { get; private set; }

        /// <summary>
        ///     The angle of attack runs away too fast to fly the craft well: too fast for any craft, or for the lag of this one's
        ///     controls.  For a warning; the laws don't change with it.
        /// </summary>
        public bool TooUnstable { get; private set; }

        /// <summary>The drag that comes with more lift: drag over lift for a small change of the angle of attack.</summary>
        public double DragPerLift { get; private set; }

        /// <summary>Load factor per radian of angle of attack, with the pitch command that holds the plane at the new angle.</summary>
        public double LiftSlope(double dynamicPressure) => _heldLiftSlope * dynamicPressure / _slopePressure;

        /// <summary>
        ///     The load that the elevator adds now, away from the position that holds the present angle of attack [g].  It is there only
        ///     while the plane begins or ends a turn: held at an angle, however large, the plane has no angular acceleration.
        /// </summary>
        /// <param name="pitchAcceleration">The measured one [rad/s²]: it shows where the elevator is, whatever its lag.</param>
        public double PassingLoadOfElevator(double pitchAcceleration)
        {
            bool pulls = pitchAcceleration > 0;
            double turnPerCommand = pulls ? _turnPerPull : _turnPerPush;
            double loadPerCommand = pulls ? _loadPerPull : _loadPerPush;
            if (turnPerCommand <= 0)
                return 0;

            double commandBeyondTrim = Clamp(pitchAcceleration / turnPerCommand, -FULL_TRAVEL, FULL_TRAVEL);
            return loadPerCommand * commandBeyondTrim;
        }

        public void Refresh(IPlaneAerodynamics aerodynamics, in PlaneState state, in FlightAngles flight, V3 command,
            Deployment deployment, double pitchShare = PITCH_SHARE)
        {
            double weight = state.Mass * state.Gravity;

            Stalled = aerodynamics.StalledShare > STALLED_SHARE;
            if (Stalled)
            {
                // The lift of separated flow has no peak, so the search would allow far too much.
                HighestAngle = _attachedLimit > 0 ? RECOVERY_SHARE * _attachedLimit : _firstRecoveryAngle;
                LowestAngle  = -0.5 * HighestAngle;
            }
            else
            {
                FindAngleLimits(aerodynamics, deployment, state, flight.Speed, pitchShare);
                _attachedLimit = HighestAngle;
            }

            V3 holding = HoldingCommand(aerodynamics, deployment, state, flight.Speed, HighestAngle, pitchShare);
            HighestLoad = Max(Lift(aerodynamics, deployment, state, flight.Speed, HighestAngle, holding) / weight, LEAST_LOAD);
            StallSpeed  = SpeedThatCarries(aerodynamics, deployment, state, flight.Speed, HighestAngle, HighestLoad, holding);
            FindSpeedAtGroundAngle(aerodynamics, deployment, state, flight.Speed, pitchShare);
            FindSlowestStallSpeed(aerodynamics, deployment, state, flight.Speed);
            FindLiftSlopeAndPole(aerodynamics, deployment, state, flight, command, weight);
        }

        /// <summary>
        ///     Goes up from a small angle until the pitch command can't hold the plane there, or until the lift has passed its
        ///     peak.
        /// </summary>
        private static double FindHighestAngle(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double pitchShare)
        {
            double highestHeld = _smallestLimit;
            double angleOfPeak = 0;
            double peak = 0;
            bool sawThePeak = false;
            for (double angle = _smallestLimit; angle <= _steepestAngle; angle += _angleStep)
            {
                if (!CanHold(aerodynamics, deployment, state, speed, angle, pitchShare))
                {
                    highestHeld = LastHeld(aerodynamics, deployment, state, speed, highestHeld, angle, pitchShare);
                    break;
                }

                double lift = Lift(aerodynamics, deployment, state, speed, angle, V3.zero);
                if (lift > peak)
                {
                    peak        = lift;
                    angleOfPeak = angle;
                }

                // Separated flow can lift more than the peak again, at a far larger angle.  The first peak is the limit.
                if (lift < PAST_THE_PEAK * peak)
                {
                    sawThePeak = true;
                    break;
                }

                highestHeld = angle;
            }

            return sawThePeak ? Min(PEAK_SHARE * angleOfPeak, highestHeld) : highestHeld;
        }

        private void FindAngleLimits(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double pitchShare)
        {
            HighestAngle = FindHighestAngle(aerodynamics, deployment, state, speed, pitchShare);

            double withoutLift = AngleWithoutLift(aerodynamics, deployment, state, speed);
            double lowest = Max(withoutLift - 0.5 * (HighestAngle - withoutLift), _steepestDown);
            double lowestHeld = 0;
            for (double angle = -_angleStep; angle > lowest; angle -= _angleStep)
            {
                if (!CanHold(aerodynamics, deployment, state, speed, angle, pitchShare))
                    break;
                lowestHeld = angle;
            }

            LowestAngle = lowestHeld;
        }

        /// <summary>
        ///     The angle of attack that gives no lift, with the pitch command that holds the plane there.  It is far below 0 for wings
        ///     mounted nose up.
        /// </summary>
        private static double AngleWithoutLift(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed)
        {
            V3 holdingAtZero = HoldingCommand(aerodynamics, deployment, state, speed, 0);
            V3 holdingHigher = HoldingCommand(aerodynamics, deployment, state, speed, ATTACHED_ANGLE);
            double liftAtZero = Lift(aerodynamics, deployment, state, speed, 0, holdingAtZero);
            double liftHigher = Lift(aerodynamics, deployment, state, speed, ATTACHED_ANGLE, holdingHigher);
            double liftPerAngle = (liftHigher - liftAtZero) / ATTACHED_ANGLE;
            return liftPerAngle > 0 ? Clamp(-liftAtZero / liftPerAngle, _steepestDown, 0) : 0;
        }

        /// <summary>
        ///     The pitch command that holds the plane at this angle of attack, as far as the share for holding goes.  Control surfaces
        ///     often turn the plane less and less the farther they go, so a straight line to the full command only gives a first guess,
        ///     and the next ones close in on the command from there.
        /// </summary>
        private static V3 HoldingCommand(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double angle, double pitchShare = PITCH_SHARE)
        {
            AirState air = AirAt(state, speed, angle, V3.zero);
            aerodynamics.SettledLoads(air, V3.zero, deployment, out _, out V3 still);
            var full = new V3(0, still.y < 0 ? pitchShare : -pitchShare, 0);
            aerodynamics.SettledLoads(air, full, deployment, out _, out V3 withCommand);

            double effect = withCommand.y - still.y;
            double needed = -still.y;
            bool turnsTheRightWay = effect * needed > 0;
            if (!turnsTheRightWay)
                return V3.zero;
            double effectOfFull = effect / needed;
            if (effectOfFull <= 1)
                return full;

            const int    MOST_GUESSES = 4;
            const double CLOSE_ENOUGH = 0.02;

            // the command that is wanted is between these two, all as shares of the full one and of the effect that is needed
            double tooSmall = 0;
            double effectOfTooSmall = 0;
            double tooLarge = 1;
            double effectOfTooLarge = effectOfFull;
            double guess = 1 / effectOfFull;
            for (int i = 0; i < MOST_GUESSES; i++)
            {
                aerodynamics.SettledLoads(air, guess * full, deployment, out _, out V3 withGuess);
                double effectOfGuess = (withGuess.y - still.y) / needed;
                if (Abs(effectOfGuess - 1) < CLOSE_ENOUGH)
                    break;

                if (effectOfGuess > 1)
                {
                    tooLarge         = guess;
                    effectOfTooLarge = effectOfGuess;
                }
                else
                {
                    tooSmall         = guess;
                    effectOfTooSmall = effectOfGuess;
                }

                double missing = (1 - effectOfTooSmall) / (effectOfTooLarge - effectOfTooSmall);
                guess = Lerp(tooSmall, tooLarge, missing);
            }

            return guess * full;
        }

        /// <summary>The last angle that can be held, between one that can and one that can't.</summary>
        private static double LastHeld(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed, double held,
            double notHeld, double pitchShare)
        {
            for (int i = 0; i < 5; i++)
            {
                double middle = 0.5 * (held + notHeld);
                if (CanHold(aerodynamics, deployment, state, speed, middle, pitchShare))
                    held = middle;
                else
                    notHeld = middle;
            }

            return held;
        }

        /// <summary>The pitch command can turn the plane both ways at this angle of attack, with some of it left over.</summary>
        private static bool CanHold(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed, double angle,
            double pitchShare)
        {
            AirState air = AirAt(state, speed, angle, V3.zero);
            aerodynamics.SettledLoads(air, new V3(0, pitchShare, 0), deployment, out _, out V3 noseUp);
            aerodynamics.SettledLoads(air, new V3(0, -pitchShare, 0), deployment, out _, out V3 noseDown);
            return noseUp.y > 0 && noseDown.y < 0;
        }

        private void FindSpeedAtGroundAngle(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double pitchShare)
        {
            SpeedAtGroundAngle = 0;
            bool isLimited = AngleAtGround > 0 && AngleAtGround < HighestAngle;
            if (!isLimited)
                return;

            SpeedAtGroundAngle = SpeedAtAngle(aerodynamics, deployment, state, speed, AngleAtGround, pitchShare);
        }

        private void FindSlowestStallSpeed(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed)
        {
            SlowestStallSpeed = 0;
            if (AngleAtGround <= 0)
                return;

            double highest = FindHighestAngle(aerodynamics, deployment, state, speed, MOST_PITCH_SHARE);
            SlowestStallSpeed = SpeedAtAngle(aerodynamics, deployment, state, speed, Min(highest, AngleAtGround), MOST_PITCH_SHARE);
        }

        /// <summary>The true airspeed at which this angle of attack carries the weight.</summary>
        private static double SpeedAtAngle(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double angle, double pitchShare)
        {
            double weight = state.Mass * state.Gravity;
            V3 holding = HoldingCommand(aerodynamics, deployment, state, speed, angle, pitchShare);
            double load = Max(Lift(aerodynamics, deployment, state, speed, angle, holding) / weight, LEAST_LOAD);
            return SpeedThatCarries(aerodynamics, deployment, state, speed, angle, load, holding);
        }

        /// <summary>
        ///     Goes down from the present speed.  The lift changes with the Mach number, so there can be more than one speed at
        ///     which it equals the weight; the first one on the way down is the one that matters.
        /// </summary>
        /// <param name="load">The load factor that the angle gives at the present speed.</param>
        /// <param name="holding">The command that holds the angle at the present speed: it is about the same at any other.</param>
        private static double SpeedThatCarries(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double angle, double load, V3 holding)
        {
            if (load <= 1)
                return speed / Sqrt(load);

            double weight = state.Mass * state.Gravity;
            double carries = speed;
            double tooSlow = SPEED_STEP * speed;
            while (tooSlow > SLOWEST_STALL && Lift(aerodynamics, deployment, state, tooSlow, angle, holding) > weight)
            {
                carries =  tooSlow;
                tooSlow *= SPEED_STEP;
            }

            for (int i = 0; i < 6; i++)
            {
                double middle = 0.5 * (carries + tooSlow);
                if (Lift(aerodynamics, deployment, state, middle, angle, holding) > weight)
                    carries = middle;
                else
                    tooSlow = middle;
            }

            return carries;
        }

        private void FindLiftSlopeAndPole(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, in FlightAngles flight,
            V3 command, double weight)
        {
            double speed = flight.Speed;
            double angle = flight.AngleOfAttack;
            double attached = LiftPerAngle(aerodynamics, deployment, state, speed, ATTACHED_ANGLE, command) / weight;
            double present = LiftPerAngle(aerodynamics, deployment, state, speed, angle, command) / weight;
            _liftSlope     = Max(present, LEAST_LIFT_LEFT * attached);
            _slopePressure = Max(AirAt(state, speed, angle, V3.zero).DynamicPressure, 1e-6);

            double moreDrag = Drag(aerodynamics, deployment, state, speed, angle + SMALL_ANGLE, command);
            double lessDrag = Drag(aerodynamics, deployment, state, speed, angle - SMALL_ANGLE, command);
            double dragPerAngle = (moreDrag - lessDrag) / (2 * SMALL_ANGLE) / weight;
            DragPerLift = Clamp(dragPerAngle / Max(_liftSlope, 1e-6), 0, MOST_DRAG_PER_LIFT);

            double higher = PitchAcceleration(aerodynamics, deployment, state, speed, angle + SMALL_ANGLE, 0, command);
            double lower = PitchAcceleration(aerodynamics, deployment, state, speed, angle - SMALL_ANGLE, 0, command);
            double turningUp = PitchAcceleration(aerodynamics, deployment, state, speed, angle, SMALL_RATE, command);
            double turningDown = PitchAcceleration(aerodynamics, deployment, state, speed, angle, -SMALL_RATE, command);

            double liftDamping = state.Gravity * _liftSlope / speed;
            double pitchDamping = -(turningUp - turningDown) / (2 * SMALL_RATE);
            double perAngle = (higher - lower) / (2 * SMALL_ANGLE);

            FindEffectOfElevator(aerodynamics, deployment, state, speed, angle, weight);
            // the angle goes up as often as down
            double liftPerCommand = 0.5 * (_loadPerPull + _loadPerPush) * weight;
            double turnPerCommand = 0.5 * (_turnPerPull + _turnPerPush);
            _heldLiftSlope = HeldShareOfLift(aerodynamics, deployment, state, speed, angle, liftPerCommand, turnPerCommand) * _liftSlope;

            double middle = -(liftDamping + pitchDamping) / 2;
            double half = (liftDamping - pitchDamping) / 2;
            UnstablePole = middle + Sqrt(Max(half * half + perAngle, 0));
            TooUnstable  = UnstablePole > WORST_POLE || UnstablePole * LAGS_TO_REACT * LongestLag(aerodynamics) > 1;
        }

        private static double LongestLag(IPlaneAerodynamics aerodynamics)
        {
            double longest = 0;
            for (int i = 0; i < aerodynamics.Effectors.Count; i++)
                if (aerodynamics.Effectors[i] is LaggingEffector lagging)
                    longest = Max(longest, lagging.Lag);
            return longest;
        }

        private static double LiftPerAngle(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double angle, V3 command)
        {
            double higher = Lift(aerodynamics, deployment, state, speed, angle + SMALL_ANGLE, command);
            double lower = Lift(aerodynamics, deployment, state, speed, angle - SMALL_ANGLE, command);
            return (higher - lower) / (2 * SMALL_ANGLE);
        }

        /// <summary>
        ///     How much a pull and a push lift and turn the plane before its angle of attack changes.  Measured at the present angle,
        ///     or at the nearest small one: near the stall of the elevator the effect of the command jumps.
        /// </summary>
        private void FindEffectOfElevator(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double presentAngle, double weight)
        {
            double angle = Clamp(presentAngle, -ATTACHED_ANGLE, ATTACHED_ANGLE);
            double holding = HoldingCommand(aerodynamics, deployment, state, speed, angle).y;
            double pull = Min(holding + COMMAND_TO_MEASURE, 1);
            double push = Max(holding - COMMAND_TO_MEASURE, -1);

            FindEffectBetween(aerodynamics, deployment, state, speed, angle, holding, pull, weight, out _loadPerPull, out _turnPerPull);
            FindEffectBetween(aerodynamics, deployment, state, speed, angle, push, holding, weight, out _loadPerPush, out _turnPerPush);
        }

        /// <summary>The load [g] and the turn [rad/s²] that a full command adds, by what it does between two commands.</summary>
        private static void FindEffectBetween(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double angle, double lowerCommand, double higherCommand, double weight, out double loadPerCommand, out double turnPerCommand)
        {
            var lower = new V3(0, lowerCommand, 0);
            var higher = new V3(0, higherCommand, 0);
            double travel = higherCommand - lowerCommand;

            double turnAtLower = PitchAcceleration(aerodynamics, deployment, state, speed, angle, 0, lower);
            double turnAtHigher = PitchAcceleration(aerodynamics, deployment, state, speed, angle, 0, higher);
            double liftAtLower = Lift(aerodynamics, deployment, state, speed, angle, lower);
            double liftAtHigher = Lift(aerodynamics, deployment, state, speed, angle, higher);

            turnPerCommand = (turnAtHigher - turnAtLower) / travel;
            loadPerCommand = (liftAtHigher - liftAtLower) / travel / weight;
            if (turnPerCommand < SMALLEST_EFFECT)
            {
                turnPerCommand = 0;
                loadPerCommand = 0;
            }
        }

        /// <summary>
        ///     The lift of a larger angle of attack with the pitch command that holds the plane there, over the lift with the
        ///     controls still.  A stable craft with its elevator behind loses lift by it.  Measured where the effect of the elevator is.
        /// </summary>
        /// <param name="aerodynamics"></param>
        /// <param name="deployment"></param>
        /// <param name="state"></param>
        /// <param name="speed"></param>
        /// <param name="presentAngle"></param>
        /// <param name="liftPerCommand">[kN]</param>
        /// <param name="turnPerCommand">[rad/s²]</param>
        private static double HeldShareOfLift(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double presentAngle, double liftPerCommand, double turnPerCommand)
        {
            double angle = Clamp(presentAngle, -ATTACHED_ANGLE, ATTACHED_ANGLE);
            double higher = angle + SMALL_ANGLE;
            double lower = angle - SMALL_ANGLE;

            double liftPerAngle = LiftPerAngle(aerodynamics, deployment, state, speed, angle, V3.zero);
            if (turnPerCommand <= 0 || liftPerAngle <= 0)
                return 1;

            double turnPerAngle = (PitchAcceleration(aerodynamics, deployment, state, speed, higher, 0, V3.zero)
                                   - PitchAcceleration(aerodynamics, deployment, state, speed, lower, 0, V3.zero)) / (2 * SMALL_ANGLE);

            double commandPerAngle = -turnPerAngle / turnPerCommand;
            double heldLiftPerAngle = liftPerAngle + liftPerCommand * commandPerAngle;
            return Clamp(heldLiftPerAngle / liftPerAngle, LEAST_HELD_SHARE, MOST_HELD_SHARE);
        }

        /// <summary>Lift and drag [kN] with the pitch command that holds the plane at an angle of attack.</summary>
        public static void HeldLoads(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed, double angle,
            out double lift, out double drag)
        {
            V3 holding = HoldingCommand(aerodynamics, deployment, state, speed, angle);
            lift = Lift(aerodynamics, deployment, state, speed, angle, holding);
            drag = Drag(aerodynamics, deployment, state, speed, angle, holding);
        }

        /// <summary>
        ///     The yawing moment between half of the yaw command to the right and half of it to the left [kN m].  The halves of a split
        ///     rudder that open too far are past their stall: more of the command then turns the craft less, or the wrong way.
        /// </summary>
        public static double YawOfHalfTheCommand(IPlaneAerodynamics aerodynamics, in AirState air, Deployment deployment)
        {
            var half = new V3(0, 0, 0.5);
            aerodynamics.SettledLoads(air, half, deployment, out _, out V3 toTheRight);
            aerodynamics.SettledLoads(air, -half, deployment, out _, out V3 toTheLeft);
            return toTheRight.z - toTheLeft.z;
        }

        private static double Lift(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed, double angle,
            V3 command)
        {
            aerodynamics.SettledLoads(AirAt(state, speed, angle, V3.zero), command, deployment, out V3 force, out _);
            return force.x * Sin(angle) - force.z * Cos(angle);
        }

        private static double Drag(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed, double angle,
            V3 command)
        {
            aerodynamics.SettledLoads(AirAt(state, speed, angle, V3.zero), command, deployment, out V3 force, out _);
            return -force.x * Cos(angle) - force.z * Sin(angle);
        }

        private static double PitchAcceleration(IPlaneAerodynamics aerodynamics, Deployment deployment, in PlaneState state, double speed,
            double angle, double rate, V3 command)
        {
            aerodynamics.SettledLoads(AirAt(state, speed, angle, new V3(0, rate, 0)), command, deployment, out _, out V3 moment);
            return moment.y * aerodynamics.InverseInertia.y;
        }

        private static AirState AirAt(in PlaneState state, double speed, double angle, V3 rate)
        {
            var velocity = new V3(speed * Cos(angle), 0, speed * Sin(angle));
            return new AirState(velocity, rate, state.Density, state.SpeedOfSound);
        }
    }
}
