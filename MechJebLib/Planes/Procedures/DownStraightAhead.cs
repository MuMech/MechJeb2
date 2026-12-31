/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Paths;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>
    ///     For a plane whose engine fails soon after its takeoff: it puts the nose down for speed, pulls out over the ground below and
    ///     touches down there with its gear out.  It looks for no better place.
    /// </summary>
    public sealed class DownStraightAhead
    {
        /// <summary>The wheels have to touch for this long [s].</summary>
        private const double TOUCH_TIME = 0.2;

        private static readonly double _highestBank = Deg2Rad(5);

        private readonly OverTheRunway _ground;

        private bool   _flares;
        private double _touchTime;

        public DownStraightAhead(Runway runway) => _ground = new OverTheRunway(runway);

        /// <summary>The wheels carry the plane.</summary>
        public bool IsDown => _touchTime >= TOUCH_TIME;

        /// <summary>It is too low to do anything else.</summary>
        public bool Flares => _flares;

        public void Start()
        {
            _flares    = false;
            _touchTime = 0;
        }

        /// <summary>Sets everything but the course.</summary>
        /// <param name="state"></param>
        /// <param name="autopilot"></param>
        /// <param name="touchdownSpeed">The usual one, an equivalent airspeed [m/s].</param>
        /// <param name="targets"></param>
        /// <param name="configuration"></param>
        public void Fly(in PlaneState state, PlaneAutopilot autopilot, double touchdownSpeed, ref GuidanceTargets targets,
            ref PlaneConfiguration configuration)
        {
            configuration.GearDown = true;
            autopilot.Limits.Bank  = Min(autopilot.Limits.Bank, _highestBank);

            var flight = new FlightAngles(state);
            double groundRise = _ground.GroundRise(state, _ground.IsOver(state));
            double sink = groundRise + state.Velocity.z;
            double pullOut = Flare.PullOut(autopilot.Model.HighestLoad, state.Gravity);
            _flares |= Flare.MustPullOut(state, flight, state.WheelHeight, sink, pullOut);

            if (_flares)
            {
                // an engine that still pushes would only carry the plane farther from the runway
                targets.SpeedMode           = SpeedMode.OFF;
                targets.Throttle            = 0;
                targets.Vertical            = VerticalMode.LOAD_FACTOR;
                targets.LoadFactor          = Flare.LoadFactorWithoutEngine(state, flight, state.WheelHeight, groundRise, pullOut);
                autopilot.Limits.PitchShare = CraftModel.MOST_PITCH_SHARE;
            }
            else
            {
                targets.SpeedMode = SpeedMode.EQUIVALENT;
                targets.Throttle  = 1;
                ShortOfTheRunway.DiveForSpeed(state, flight, state.WheelHeight, FinalWithEngine.SpeedAtFlareFor(touchdownSpeed), ref targets);
            }

            _touchTime = state.WheelsTouch ? _touchTime + state.Step : 0;
        }
    }
}
