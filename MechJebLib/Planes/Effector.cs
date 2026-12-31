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
    ///     Anything that turns the plane when a command moves it: a control surface, a gimbal, the reaction wheels.
    /// </summary>
    public abstract class Effector
    {
        /// <summary>No game surface goes further than this many times its range.</summary>
        private const double LARGEST_ACTION = 1.5;

        /// <summary>The angle to the air at which a stock surface lifts the most [rad].</summary>
        private static readonly double _bestAngle = Deg2Rad(30);

        /// <summary>How fast the lift goes down past that angle, over how fast it came up: it is gone at 90 degrees.</summary>
        private const double LOSS_PAST_STALL = 0.5;

        /// <summary>The share of the roll, pitch and yaw command in its action.</summary>
        public V3 Mix;

        /// <summary>The player's authority limiter: 1 is normal, below 0 is reversed.</summary>
        public double Authority = 1;

        /// <summary>The angle of a deployed surface, in ranges.</summary>
        public double Deployed;

        /// <summary>It is a flap, which the autopilot may deploy.</summary>
        public bool IsFlap;

        /// <summary>It is a split rudder or a spoiler, which the autopilot may deploy to brake.</summary>
        public bool IsBrake;

        /// <summary>The angle of a flap or a brake when it is out, in ranges.</summary>
        public double DeployedWhenOut;

        /// <summary>Where it is now, in ranges.</summary>
        public double Action;

        /// <summary>The angular acceleration it gives about each axis, per unit of effective action [rad/s²].</summary>
        public V3 Slope;

        /// <summary>
        ///     The actions with the most effect to either side, in the present air.  A surface that turns further into the air stalls,
        ///     and has less.
        /// </summary>
        public double LeastUseful = -LARGEST_ACTION, MostUseful = LARGEST_ACTION;

        /// <summary>The air makes its effect, so the slope follows the dynamic pressure.</summary>
        public bool UsesAir = true;

        /// <summary>It has been away from its target for a while without moving: broken, or held by something.</summary>
        public bool Stuck { get; private set; }

        private const double STUCK_DISTANCE = 0.1;
        private const double STUCK_SPEED    = 0.02;
        private const double STUCK_TIME     = 0.5;

        private double _lastAction;
        private double _timeStill;

        /// <summary>Looks whether it goes where these commands send it.</summary>
        public void Watch(V3 command, double step)
        {
            bool away = Abs(Target(command) - Action) > STUCK_DISTANCE;
            bool still = Abs(Action - _lastAction) < STUCK_SPEED * step;
            _lastAction = Action;

            if (!still)
                _timeStill = 0;
            else if (away)
                _timeStill += step;

            Stuck = _timeStill > STUCK_TIME;
        }

        /// <summary>Where the game sends it for these commands.</summary>
        public double Target(V3 command) => Target(command, Deployed);

        /// <summary>Where the game would send it, with another deployed angle than the present one.</summary>
        /// <param name="command">Roll, pitch, yaw.</param>
        /// <param name="deployed">In ranges.</param>
        public double Target(V3 command, double deployed)
        {
            double mixed = Clamp(V3.Dot(Mix, command), -1, 1);
            return Clamp(mixed * Authority + deployed, -LARGEST_ACTION, LARGEST_ACTION);
        }

        /// <summary>
        ///     The action below the stall with the same effect.
        /// </summary>
        public double EffectiveAction(double action)
        {
            if (action > MostUseful)
                return MostUseful - LOSS_PAST_STALL * (action - MostUseful);
            if (action < LeastUseful)
                return LeastUseful + LOSS_PAST_STALL * (LeastUseful - action);
            return action;
        }

        /// <summary>Finds where a stock surface stalls in the present air.</summary>
        /// <param name="velocity">Of the surface through the air.</param>
        /// <param name="normal">Across the surface when it isn't turned.</param>
        /// <param name="chord">Along it, square to its hinge.</param>
        /// <param name="range">The angle for an action of 1 [rad].</param>
        public void FindUsefulActions(V3 velocity, V3 normal, V3 chord, double range)
        {
            // The angle to the air before it turns.  The chord may point either way.
            double across = V3.Dot(velocity, normal);
            double along = V3.Dot(velocity, chord);
            double angle = along >= 0 ? Atan2(across, along) : Atan2(-across, -along);

            LeastUseful = (angle - _bestAngle) / range;
            MostUseful  = (angle + _bestAngle) / range;
        }

        /// <summary>
        ///     Where to measure the effect of a small move, up to that move to either side: on the same side of the stall as the action
        ///     it has now.
        /// </summary>
        public double ActionToMeasure(double move)
        {
            if (Action > MostUseful)
                return Max(Action, MostUseful + move);
            if (Action < LeastUseful)
                return Min(Action, LeastUseful - move);
            return Clamp(Action, LeastUseful + move, MostUseful - move);
        }

        /// <summary>Takes the slope measured there, per unit of action.</summary>
        public void SetMeasuredSlope(V3 slope)
        {
            bool isStalled = Action > MostUseful || Action < LeastUseful;
            Slope = isStalled ? -slope / LOSS_PAST_STALL : slope;
        }

        /// <summary>Where it gets to, for that target, in the time the control law allows it.</summary>
        public abstract double Reached(double target);

        /// <summary>How fast its action can change [1/s].</summary>
        public abstract double Quickness { get; }
    }

    /// <summary>Turns at a fixed speed: stock control surfaces.</summary>
    public sealed class SteadyEffector : Effector
    {
        private readonly double _speed;

        /// <param name="speed">In ranges per second.</param>
        public SteadyEffector(double speed)
        {
            _speed = speed;
        }

        public override double Reached(double target) => target;

        public override double Quickness => _speed;
    }

    /// <summary>Follows its target with a lag: FAR's control surfaces, some gimbals.</summary>
    public sealed class LaggingEffector : Effector
    {
        /// <summary>The time in which the control law wants its effect [s].</summary>
        private const double WANTED_TIME = 0.15;

        public readonly double Lag;

        private readonly double _shareReached;

        public LaggingEffector(double lag)
        {
            Lag           = lag;
            _shareReached = 1 - Exp(-WANTED_TIME / lag);
        }

        /// <summary>Only part of the way: the command is sent further, to get there in time.</summary>
        public override double Reached(double target) => Action + (target - Action) * _shareReached;

        public override double Quickness => 1 / Lag;

        /// <summary>How fast the loop around this effector closes an error of acceleration [1/s].</summary>
        public double LoopSpeed => 1 / (Lag * _shareReached);
    }

    /// <summary>There at once: reaction wheels, RCS.</summary>
    public sealed class ImmediateEffector : Effector
    {
        public ImmediateEffector()
        {
            UsesAir = false;
        }

        public override double Reached(double target) => target;

        public override double Quickness => 10;
    }
}
