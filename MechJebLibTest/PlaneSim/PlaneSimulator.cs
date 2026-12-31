/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     Flies a plane over flat ground, or over a round world, one physics step at a time, in the order KSP uses: controls,
    ///     forces from the state before the step, turning rate and speed, then attitude and position with the new values.
    ///     World axes: north, east, down.  Body axes: forward, right, down.  Units: m, s, t, kN.
    /// </summary>
    public sealed class PlaneSimulator
    {
        public const double GRAVITY = 9.81;

        private const double REACTION_WHEEL_RESPONSE = 30;
        private const double AIRBRAKE_SPEED          = 0.29;
        private const double FLEX_DAMPING            = 0.01;

        public readonly Plane        Plane;
        public readonly Aerodynamics Aerodynamics;
        public readonly double       Step;

        private readonly int       _delay;
        private readonly Queue<V3> _commandsOnTheWay = new Queue<V3>();

        /// <summary>The planet to fly over, or null for flat ground.</summary>
        public RoundWorld? World;

        /// <summary>Where the plane is over the round world.  World axes are north, east, down there.</summary>
        public V3 Place = V3.xaxis;

        /// <summary>The ground over the round world, and the wheels to stand on it.  Without them the plane falls through it.</summary>
        public ITerrain? Ground;
        public Wheels?   Wheels;

        /// <summary>The engine is broken: it gives no thrust.</summary>
        public bool EngineIsDead;

        public double Time     { get; private set; }
        public V3     Position { get; private set; }

        /// <summary>Velocity in world axes.</summary>
        public V3 Velocity { get; private set; }

        /// <summary>Turns body axes into world axes.</summary>
        public Q3 Attitude { get; private set; }

        /// <summary>Turning rate in body axes: roll right, pitch up, yaw right [rad/s].</summary>
        public V3 Rate { get; private set; }

        public V3 AngularAcceleration { get; private set; }

        /// <summary>All forces but gravity over the mass, in body axes [m/s²].</summary>
        public V3 SpecificForce { get; private set; }

        /// <summary>Where each surface is, in ranges.</summary>
        public readonly double[] Actions;

        /// <summary>What the reaction wheels give now, -1..1 on each axis.</summary>
        public V3 WheelAction { get; private set; }

        /// <summary>Thrust over full thrust, behind the throttle by the engine's spool.</summary>
        public double EngineLevel { get; private set; }

        public double Airbrake { get; private set; }

        /// <summary>Roll, pitch, yaw commands, -1..1.</summary>
        public V3 Command;

        /// <summary>The command that moved the controls in the last step.</summary>
        public V3 AppliedCommand { get; private set; }

        public double Throttle;
        public double AirbrakeCommand;

        public bool GearDown;

        /// <summary>A bending mode seen in the measured rate: its frequency [Hz], 0 for a rigid plane, and how strongly it is driven.</summary>
        public double FlexFrequency;
        public double FlexStrength;

        /// <summary>A torque that the autopilot isn't told about, such as an engine off the centre line [kN m].</summary>
        public V3 HiddenTorque = V3.zero;

        /// <summary>A surface that stays at StuckAction, or -1.</summary>
        public int    StuckSurface = -1;
        public double StuckAction;

        private V3 _flexAngle = V3.zero;
        private V3 _flexRate  = V3.zero;

        /// <summary>No number before the first step.</summary>
        private double _lastGroundHeight = double.NaN;

        /// <param name="delay">Steps between a command and the start of its effect.  In the game a surface moves in the step of the command.</param>
        public PlaneSimulator(Plane plane, Aerodynamics aerodynamics, double step = 0.02, int delay = 0)
        {
            Plane        = plane;
            Aerodynamics = aerodynamics;
            Step         = step;
            Actions      = new double[plane.Surfaces.Count];
            Attitude     = Q3.identity;
            _delay       = delay;
        }

        public double Height => -Position.z;

        public V3 BodyVelocity => Attitude.conjugate * Velocity;

        /// <summary>The turning rate as the autopilot sees it, with the bending of the plane in it.</summary>
        public V3 MeasuredRate => Rate + _flexRate;

        /// <summary>What is left of the engine's power.</summary>
        public double EngineShare = 1;

        /// <summary>The thrust [kN] at a level of the engine, at the present speed.</summary>
        public double ThrustAt(double level)
        {
            if (EngineIsDead)
                return 0;

            double thrust = level * Plane.FullThrust;
            if (Plane.PropellerPower > 0)
                thrust = Min(thrust, level * Plane.PropellerPower / Max(Velocity.magnitude, 1));
            return EngineShare * thrust;
        }

        /// <summary>Puts the plane in the air with its controls settled on the present commands.</summary>
        /// <param name="angleOfAttack">[rad]</param>
        /// <param name="climbAngle">[rad]</param>
        public void Start(double height, double speed, double angleOfAttack, double climbAngle = 0)
        {
            Time          = 0;
            Position      = new V3(0, 0, -height);
            Velocity      = new V3(speed * Cos(climbAngle), 0, -speed * Sin(climbAngle));
            Attitude      = Q3.AngleAxis(climbAngle + angleOfAttack, V3.yaxis);
            Rate          = V3.zero;
            SpecificForce = Attitude.conjugate * new V3(0, 0, -GRAVITY);
            EngineLevel   = Throttle;
            Airbrake      = AirbrakeCommand;
            WheelAction   = Command;
            for (int i = 0; i < Actions.Length; i++)
                Actions[i] = Plane.Surfaces[i].Moves ? Aerodynamics.Target(Plane.Surfaces[i], Command) : 0;
            Aerodynamics.RememberStall(BodyVelocity, Rate, Actions);

            _commandsOnTheWay.Clear();
            for (int i = 0; i < _delay; i++)
                _commandsOnTheWay.Enqueue(Command);
        }

        /// <summary>Turns the whole flight to a course, after a start to the north [rad].</summary>
        public void TurnTo(double course)
        {
            Q3 turn = Q3.AngleAxis(course, V3.down);
            Velocity = turn * Velocity;
            Attitude = (turn * Attitude).normalized;
        }

        /// <summary>Adds a turning rate and turns the plane, to start from an upset.</summary>
        public void Disturb(Q3 turn, V3 rate)
        {
            Attitude = (turn * Attitude).normalized;
            Rate    += rate;
        }

        /// <summary>The autopilot isn't told about it.  In the game the gear adds 5 to 12 % to the drag of the rest.</summary>
        private static V3 GearDrag(V3 airForce, V3 velocity)
        {
            const double SHARE = 0.1;

            V3 direction = velocity.normalized;
            return SHARE * V3.Dot(airForce, direction) * direction;
        }

        public void Advance()
        {
            _commandsOnTheWay.Enqueue(Command);
            AppliedCommand = _commandsOnTheWay.Dequeue();
            MoveControls(AppliedCommand);

            V3 velocity = BodyVelocity;
            Aerodynamics.Loads(velocity, Rate, Atmosphere.At(Height), Actions, Airbrake, out V3 force, out V3 moment);
            Aerodynamics.RememberStall(velocity, Rate, Actions);
            if (GearDown)
                force += GearDrag(force, velocity);
            force  += ThrustAt(EngineLevel) * V3.forward;
            moment += V3.Scale(WheelAction, Plane.ReactionWheels) + HiddenTorque;
            if (Ground != null && Wheels != null)
                AddWheels(Ground, Wheels, ref force, ref moment);

            // The angular momentum is carried in world axes, where only the moment changes it.
            V3 momentum = Attitude * V3.Scale(Plane.Inertia, Rate) + Attitude * moment * Step;
            V3 rate = V3.Divide(Attitude.conjugate * momentum, Plane.Inertia);

            SpecificForce       = force / Plane.Mass;
            AngularAcceleration = (rate - Rate) / Step;
            Rate                = rate;
            Bend();

            V3 free = World == null ? GRAVITY * V3.down : World.FreeAcceleration(Place, Height, Velocity);
            Velocity += (Attitude * SpecificForce + free) * Step;
            Position += Velocity * Step;
            double angle = Rate.magnitude * Step;
            if (angle > 0)
                Attitude = (Attitude * Q3.AngleAxis(angle, Rate)).normalized;
            Rate  = V3.Divide(Attitude.conjugate * momentum, Plane.Inertia);
            if (World != null)
                GoAroundTheWorld(World);
            Time += Step;
        }

        private void AddWheels(ITerrain ground, Wheels wheels, ref V3 force, ref V3 moment)
        {
            double groundHeight = ground.HeightAt(Place);
            double rise = double.IsNaN(_lastGroundHeight) ? 0 : (groundHeight - _lastGroundHeight) / Step;
            _lastGroundHeight = groundHeight;
            wheels.Loads(Height - groundHeight, rise, Velocity, Attitude, Rate, out V3 push, out V3 turn);
            force  += Attitude.conjugate * push;
            moment += turn;
        }

        /// <summary>Turns faster at once, as after a bump.</summary>
        public void Knock(V3 change) => Rate += change;

        /// <summary>Moves the plane aside, as a gust would.</summary>
        public void Shift(V3 direction, double metres)
        {
            if (World != null)
                Place = Globe.Move(Place, direction, metres / (World.Radius + Height));
        }

        /// <summary>Moves the plane up, as a column of warm air would.</summary>
        public void Lift(double metres) => Position -= metres * V3.down;

        /// <summary>Makes it rise faster at once, as a bounce does [m/s].</summary>
        public void ThrowUp(double speed) => Velocity -= speed * V3.down;

        /// <summary>Makes it faster at once, in the direction it flies in.</summary>
        public void SpeedUp(double factor) => Velocity *= factor;

        /// <summary>Moves the place by the last step, and turns the axes to the new north, east and down.</summary>
        private void GoAroundTheWorld(RoundWorld world)
        {
            Q3 oldHorizon = RoundWorld.Horizon(Place);
            double oldDistance = world.Radius + Height + Velocity.z * Step;
            V3 position = oldDistance * Place + oldHorizon * (Velocity * Step);
            Place = position.normalized;

            Q3 toNewHorizon = RoundWorld.Horizon(Place).conjugate * oldHorizon;
            Velocity = toNewHorizon * Velocity;
            Attitude = (toNewHorizon * Attitude).normalized;
            Position = new V3(Position.x, Position.y, world.Radius - position.magnitude);
        }

        private void MoveControls(V3 command)
        {
            for (int i = 0; i < Actions.Length; i++)
            {
                Surface surface = Plane.Surfaces[i];
                if (surface.Moves)
                    Actions[i] = Aerodynamics.Move(surface, Actions[i], Aerodynamics.Target(surface, command), Step);
            }

            if (StuckSurface >= 0)
                Actions[StuckSurface] = StuckAction;

            WheelAction += (command - WheelAction) * Min(REACTION_WHEEL_RESPONSE * Step, 1);

            double spool = Throttle > EngineLevel ? Plane.SpoolUp : Plane.SpoolDown;
            EngineLevel += (Throttle - EngineLevel) * Min(spool * Step, 1);

            double largest = AIRBRAKE_SPEED * Step;
            Airbrake += Clamp(AirbrakeCommand - Airbrake, -largest, largest);
        }

        private void Bend()
        {
            if (FlexFrequency <= 0)
                return;

            double frequency = TAU * FlexFrequency;
            V3 push = FlexStrength * AngularAcceleration;
            V3 spring = frequency * frequency * _flexAngle;
            V3 damping = 2 * FLEX_DAMPING * frequency * _flexRate;
            _flexRate  += (push - spring - damping) * Step;
            _flexAngle += _flexRate * Step;
        }
    }
}
