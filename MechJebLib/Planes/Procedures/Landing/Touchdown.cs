/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>The flare, until the wheels carry the plane.</summary>
    public sealed class Touchdown : ILandingPhase
    {
        /// <summary>The wheels have to touch for this long [s].</summary>
        private const double TOUCH_TIME = 0.2;

        private static readonly double _highestBank = Deg2Rad(5);

        private double _touchTime;

        public void Start(in PlaneState state, LandingContext landing) => _touchTime = 0;

        public LandingPhase Fly(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            PlaneAutopilot autopilot = landing.Autopilot;
            autopilot.Limits.Bank = Min(autopilot.Limits.Bank, _highestBank);
            AllowTheTouchdownSpeed(state, landing);

            Steer(state, flight, landing, ref targets);

            targets.Vertical   = VerticalMode.LOAD_FACTOR;
            targets.LoadFactor = LoadOfTheFlare(state, flight, landing);

            HoldTheTouchdownSpeed(state, flight, landing, ref targets);

            landing.TakeBackReverseThrustAndWheelBrakes();
            landing.Configuration.GearDown               = true;
            landing.Configuration.Airbrakes              = Airbrakes(state, flight, landing);
            landing.Configuration.SplitRuddersStayClosed = true;

            _touchTime = state.WheelsTouch ? _touchTime + state.Step : 0;
            return _touchTime >= TOUCH_TIME ? LandingPhase.ROLLOUT : LandingPhase.FLARE;
        }

        /// <summary>
        ///     The touchdown on a short runway is slower than the holds may fly.  A plane that can't count on an engine keeps their limit
        ///     of the speed, as it needs that to stop the sink, and may use as much of the elevator as on the shortest runway.
        /// </summary>
        public static void AllowTheTouchdownSpeed(in PlaneState state, LandingContext landing)
        {
            PlaneAutopilot autopilot = landing.Autopilot;
            if (!landing.HasEngine)
            {
                autopilot.Limits.PitchShare = CraftModel.MOST_PITCH_SHARE;
                return;
            }

            double overStall = landing.TrueTouchdownSpeed(state) / autopilot.Model.StallSpeed;
            autopilot.Limits.LowestOverStall = Min(autopilot.Limits.LowestOverStall, overStall);
            autopilot.Limits.PitchShare      = Lerp(CraftModel.PITCH_SHARE, CraftModel.MOST_PITCH_SHARE, landing.Shortage);
        }

        /// <summary>Along the runway, or with the wings level over other ground.</summary>
        private static void Steer(in PlaneState state, in FlightAngles flight, LandingContext landing, ref GuidanceTargets targets)
        {
            if (landing.ReachesTheRunway)
            {
                landing.SteerForTheMiddleLine(state, flight, ref targets);
                return;
            }

            targets.Lateral = LateralMode.BANK;
            targets.Bank    = 0;
        }

        private static double LoadOfTheFlare(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            double wheelHeight = landing.WheelHeight(state);
            double groundRise = landing.GroundRise(state);
            if (landing.HasEngine)
                return Flare.LoadFactor(state, flight, wheelHeight, groundRise);
            return Flare.LoadFactorWithoutEngine(state, flight, wheelHeight, groundRise, landing.PullOut);
        }

        /// <summary>
        ///     The engine idles, and only pushes a plane that gets slower than the touchdown speed.  One that is too weak to count on
        ///     still makes the touchdown much softer.
        /// </summary>
        private static void HoldTheTouchdownSpeed(in PlaneState state, in FlightAngles flight, LandingContext landing,
            ref GuidanceTargets targets)
        {
            bool isSlow = flight.Speed < landing.TrueTouchdownSpeed(state);
            targets.Speed     = landing.TouchdownSpeed;
            targets.Throttle  = 0;
            targets.SpeedMode = landing.UsesTheEngine && isSlow ? SpeedMode.EQUIVALENT : SpeedMode.OFF;
        }

        /// <summary>
        ///     Only a plane without an engine opens them, to touch down at the aim.  With one, or without a place to touch down at, the
        ///     plane keeps the speed that it has for the flare.
        /// </summary>
        private static double Airbrakes(in PlaneState state, in FlightAngles flight, LandingContext landing)
        {
            bool hasAnAim = landing.Plan != null && landing.ReachesTheRunway;
            if (landing.HasEngine || !hasAnAim)
                return 0;

            var now = new FinalState
            {
                Along  = landing.Runway.Along(state.Place),
                Height = state.Height,
                Speed  = flight.Speed,
                Sink   = state.Velocity.z
            };
            double speed = landing.Table.EquivalentSpeed(state.Height, flight.Speed);
            double loss = landing.LossFactor * landing.TableNow.DragOverWeight(state.Height, speed, flight.LoadFactor);
            return TouchdownPredictor.BrakesForTheAim(landing.Table, now, landing.Aim - now.Along, landing.TouchdownSpeed, loss);
        }
    }
}
