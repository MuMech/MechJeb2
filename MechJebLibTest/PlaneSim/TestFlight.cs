/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>One line of a flight's record, in degrees, m/s and g.</summary>
    public readonly struct FlightSample
    {
        public readonly double Time, Speed, Height, AngleOfAttack, Sideslip, ClimbAngle, Course, Bank, LoadFactor, Throttle, Gain, RateGain,
            LowestSpeed, HighestLoad, HighestAngle, StallSpeed;
        public readonly V3     Rate, Controls;
        public readonly bool   Stalled;

        public FlightSample(double time, double height, in FlightAngles flight, V3 rate, in PlaneCommands commands, PlaneAutopilot autopilot)
        {
            Time          = time;
            Height        = height;
            Speed         = flight.Speed;
            AngleOfAttack = Rad2Deg(flight.AngleOfAttack);
            Sideslip      = Rad2Deg(flight.Sideslip);
            ClimbAngle    = Rad2Deg(flight.ClimbAngle);
            Course        = Rad2Deg(flight.Course);
            Bank          = Rad2Deg(flight.Bank);
            LoadFactor    = flight.LoadFactor;
            Rate          = Rad2Deg(1) * rate;
            Controls      = commands.Controls;
            Throttle      = commands.Throttle;
            Gain          = autopilot.Gain;
            RateGain      = autopilot.RateGain;
            LowestSpeed   = autopilot.LowestSpeed;
            HighestLoad   = autopilot.Model.HighestLoad;
            HighestAngle  = Rad2Deg(autopilot.Model.HighestAngle);
            StallSpeed    = autopilot.Model.StallSpeed;
            Stalled       = autopilot.Model.Stalled;
        }
    }

    /// <summary>The conditions of a flight.</summary>
    public sealed class FlightSetup
    {
        public bool   Far;
        public double SpeedOverStall = 1.5;
        public double Speed;
        public double Height      = 1000;
        public double Step        = 0.02;
        public int    Delay;
        public double EffectError = 1;
        public double FlexFrequency, FlexStrength;

        /// <summary>A planet to fly over, from a place there, or null for flat ground.</summary>
        public RoundWorld? World;
        public V3 Place = V3.xaxis;

        /// <summary>To the east of the north [rad].</summary>
        public double Course;

        /// <summary>The ground there, for a plane with wheels.  Null for none.</summary>
        public ITerrain? Ground;

        /// <summary>A plane without an engine starts level too, and not on its way down.</summary>
        public bool StartsLevel;

        /// <summary>The plane stands on its wheels with the engine off.  The height is then where it stands.</summary>
        public bool Standing;
    }

    /// <summary>Sets the targets from the state, each step.</summary>
    public delegate void Guidance(in PlaneState state, ref GuidanceTargets targets);

    /// <summary>A plane in the simulator with the autopilot in its seat, started in level flight, or in its glide without an engine.</summary>
    public sealed class TestFlight
    {
        private const double LOST = 60;

        /// <summary>A plane that stands or hardly rolls has no angle of attack to speak of [m/s].</summary>
        private const double SLOWEST_WITH_AN_ANGLE = 5;

        public readonly PlaneSimulator   Simulator;
        public readonly PlaneAutopilot   Autopilot;
        public readonly SimulatedAdapter Adapter;
        public readonly double           StallSpeed;
        public readonly double           StartSpeed;

        public readonly List<FlightSample> Record = new List<FlightSample>();

        public GuidanceTargets Targets;
        public PlaneCommands   Commands;

        public Guidance? Guidance;

        /// <summary>Flown when set, with limits that start from these at each step.</summary>
        public IPlaneProcedure? Procedure;
        public PlaneLimits      Limits = PlaneLimits.Default;

        /// <summary>The angle of attack has passed 60 degrees, or a number is no number.</summary>
        public bool Lost { get; private set; }

        /// <summary>A wheel touched while the procedure wasn't near the ground: the game's module gives the plane back then.</summary>
        public bool WouldDisengage { get; private set; }

        public TestFlight(Plane plane, FlightSetup setup)
        {
            Aerodynamics aerodynamics = setup.Far ? (Aerodynamics)new FarLikeAerodynamics(plane) : new StockAerodynamics(plane);
            var analysis = new PlaneAnalysis(plane, aerodynamics, setup.Height) { PitchShare = 0.8, HighestAngle = setup.Far ? 13.5 : 27 };

            StallSpeed = analysis.StallSpeed();
            StartSpeed = setup.Speed > 0 ? setup.Speed : setup.SpeedOverStall * StallSpeed;
            PlaneAnalysis.Trim trim = analysis.Level(StartSpeed);

            Simulator = new PlaneSimulator(plane, aerodynamics, setup.Step, setup.Delay)
            {
                Command = new V3(0, trim.PitchCommand, 0), FlexFrequency = setup.FlexFrequency, FlexStrength = setup.FlexStrength,
                World = setup.World, Place = setup.Place
            };
            if (setup.Standing)
            {
                Simulator.Command = V3.zero;
                Simulator.Start(setup.Height, 0, 0);
            }
            else
            {
                StartInTheAir(plane, setup, trim);
            }

            Simulator.TurnTo(setup.Course);
            if (setup.Ground != null)
            {
                Simulator.Ground = setup.Ground;
                Simulator.Wheels = new Wheels(plane);
            }

            Adapter = new SimulatedAdapter(Simulator, setup.EffectError);
            Adapter.StartLag(Simulator.Command);
            Autopilot = new PlaneAutopilot(Adapter);
            if (Simulator.Wheels != null)
                Autopilot.Undercarriage = Simulator.Wheels.Shape;
            Autopilot.Start(Simulator.Command);
            Commands.Controls = Simulator.Command;
            Commands.Throttle = Simulator.Throttle;

            Targets.Speed          = StartSpeed;
            Targets.SpeedMode      = SpeedMode.TRUE;
            Targets.Height         = setup.Height;
            Targets.ClimbRateLimit = 10;
            bool glider = Simulator.ThrustAt(1) <= 0;
            Targets.Vertical = glider ? VerticalMode.SPEED : VerticalMode.CLIMB_ANGLE;
        }

        private void StartInTheAir(Plane plane, FlightSetup setup, PlaneAnalysis.Trim trim)
        {
            bool isLevel = plane.FullThrust > 0 || setup.StartsLevel;
            double glideAngle = isLevel ? 0 : -Atan(1 / trim.GlideRatio);
            Simulator.Start(setup.Height, StartSpeed, trim.AngleOfAttack, glideAngle);
            double full = Simulator.ThrustAt(1);
            if (full > 0)
            {
                Simulator.Throttle = Clamp01(trim.Drag / full);
                Simulator.Start(setup.Height, StartSpeed, trim.AngleOfAttack);
            }
        }

        /// <summary>Flies until a time, with the targets set before each step.</summary>
        public void FlyUntil(double time, Action<double>? setTargets = null)
        {
            while (Simulator.Time < time - 1e-9 && !Lost)
            {
                setTargets?.Invoke(Simulator.Time);
                Tick();
            }
        }

        /// <summary>How fast KSP's brakes follow the command [1/s].</summary>
        private const double BRAKE_RESPONSE = 1;

        private readonly TwoPositionBrakes _brakes = new TwoPositionBrakes();

        private void FlyTheProcedure(IPlaneProcedure procedure, in PlaneState state)
        {
            WouldDisengage |= state.WheelsTouch && !procedure.IsNearTheGround;
            GuidanceTargets targets = Targets;
            Autopilot.Limits = Limits;
            procedure.Update(state, Autopilot, ref targets);
            Autopilot.Update(state, targets, ref Commands);

            PlaneConfiguration configuration = procedure.Configuration ?? default;
            bool stayClosed = Simulator.Plane.BrakesAreSplitRudders && configuration.SplitRuddersStayClosed;
            _brakes.Follow(configuration.Airbrakes, stayClosed);
            Simulator.AirbrakeCommand = _brakes.AreOpen ? 1 : 0;
            Simulator.GearDown        = configuration.GearDown;
            if (Simulator.Wheels == null)
                return;
            double brakeStep = BRAKE_RESPONSE * Simulator.Step;
            Wheels wheels = Simulator.Wheels;
            wheels.Brakes     += Clamp(configuration.WheelBrakes - wheels.Brakes, -brakeStep, brakeStep);
            wheels.NoseBrakes += Clamp(configuration.NoseWheelBrakes - wheels.NoseBrakes, -brakeStep, brakeStep);
            Simulator.Wheels.Steering = Commands.Steering;
        }

        /// <summary>One look of the autopilot and one step of the simulator.</summary>
        public void Tick()
        {
            PlaneState state = Adapter.ReadState();
            if (Simulator.Wheels != null)
                Autopilot.Undercarriage = Simulator.Wheels.Shape;
            Guidance?.Invoke(state, ref Targets);
            FlapPosition flapsBefore = Autopilot.Flaps.Position;
            if (Procedure == null)
                Autopilot.Update(state, Targets, ref Commands);
            else
                FlyTheProcedure(Procedure, state);
            if (Autopilot.Flaps.Position != flapsBefore)
                Simulator.Plane.FlapsOut = Autopilot.Flaps.AreOut;

            var flight = new FlightAngles(state);
            Record.Add(new FlightSample(state.Time, state.Height, flight, Simulator.Rate, Commands, Autopilot));
            bool hasAnAngle = flight.Speed > SLOWEST_WITH_AN_ANGLE;
            Lost = (hasAnAngle && !(Abs(Rad2Deg(flight.AngleOfAttack)) < LOST)) || !IsFinite(Commands.Controls);

            Simulator.Command  = Commands.Controls;
            Simulator.Throttle = Commands.Throttle;
            Simulator.Advance();
            Adapter.FollowLag(Simulator.AppliedCommand);
        }
    }
}
