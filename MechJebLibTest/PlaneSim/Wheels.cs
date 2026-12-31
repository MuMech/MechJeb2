/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Primitives;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     A nose wheel that steers and two main wheels that brake, on springs, below a plane.  Their places follow from how its
    ///     mass is spread, so that every plane of the fleet stands and can lift its nose.
    /// </summary>
    public sealed class Wheels
    {
        private const double SPRING_TRAVEL    = 0.1;
        private const double DAMPING_RATIO    = 0.5;
        private const double ROLLING_FRICTION = 0.02;
        private const double STEERING_RANGE   = 30;

        // KSP's landing gears: at a speed [m/s] a wheel turns up to this share of its range
        private static readonly double[] _steeringSpeeds = { 3, 7.5, 20, 30, 100 };
        private static readonly double[] _steeringShares = { 1, 0.33, 0.12, 0.1, 0.01 };

        // KSP's tyres: the force over the load, by how fast the tyre slides over the ground, forward and sideways together [m/s]
        private static readonly double[] _slips     = { 0.5, 4, 7 };
        private static readonly double[] _frictions = { HOLDING_FRICTION, 1.45, 1.1 };

        /// <summary>A tyre holds without sliding up to this force, of the brakes and to the side together, over the load.</summary>
        private const double HOLDING_FRICTION = 0.25;

        /// <summary>A tyre that holds ends its sliding in this time [s].</summary>
        private const double TIME_TO_HOLD = 0.07;

        private const double SLOWEST_ROLLING = 0.2;

        public const double FULL_BRAKES = 0.6;

        /// <summary>The share of the weight on the main wheels, from their places.</summary>
        private const double MAIN_LOAD = 1.6 / 1.75;

        private const int NOSE = 0;

        private readonly V3[]   _places;
        private readonly V3     _tail;
        private readonly double _spring, _damping;
        private readonly bool   _noseTells;

        /// <summary>Of a wheel with its brakes fully on, over the load.</summary>
        private readonly double _fullBrakes;

        /// <summary>1 is right and -1 a builder's mistake: the wheel turns the other way.</summary>
        public double SteeringSign = 1;

        /// <summary>-1..1, to the right.</summary>
        public double Steering;

        /// <summary>0..1</summary>
        public double Brakes, NoseBrakes;

        public bool NoseTouches { get; private set; }
        public bool MainTouches { get; private set; }

        /// <summary>Of the lowest wheel over the ground [m].  Infinite before the first step.</summary>
        public double LowestHeight { get; private set; } = double.PositiveInfinity;

        /// <summary>Of the point at the tail that must not touch the ground [m].</summary>
        public double TailHeight { get; private set; }

        public Undercarriage Shape { get; private set; }

        public Wheels(Plane plane)
        {
            double size = Sqrt(plane.Inertia.y / plane.Mass);
            double below = 0.5 * size;
            double main = -0.15 * size;
            double nose = 1.6 * size;
            double noseBelow = below - (nose - main) * Tan(plane.StandsNoseDown);
            _noseTells = !plane.NoseWheelIsBroken;
            _places    = new[] { new V3(nose, 0, noseBelow), new V3(main, 0.6 * size, below), new V3(main, -0.6 * size, below) };

            double rearmost = plane.Surfaces.Min(surface => surface.Position.x);
            _tail = new V3(rearmost, 0, 0);

            double massOnWheel = plane.Mass / _places.Length;
            _spring  = massOnWheel * PlaneSimulator.GRAVITY / SPRING_TRAVEL;
            _damping = DAMPING_RATIO * 2 * Sqrt(_spring * massOnWheel);

            _fullBrakes = plane.HasWheelBrakes ? FULL_BRAKES : 0;
            Shape = new Undercarriage
            {
                Wheelbase = nose - main, SteeringRange = Deg2Rad(STEERING_RANGE), StandingHeight = below - SPRING_TRAVEL,
                StandingAngle = -plane.StandsNoseDown,
                TailAngle = Atan2(below, main - rearmost),
                MainBrakingForce = _fullBrakes * MAIN_LOAD * plane.Mass * PlaneSimulator.GRAVITY,
                NoseBrakingForce = _fullBrakes *(1 - MAIN_LOAD) * plane.Mass * PlaneSimulator.GRAVITY
            };
        }

        /// <summary>The force and the moment of the ground, in world and in body axes.</summary>
        /// <param name="height">Of the centre of mass over the ground [m].</param>
        /// <param name="rise">How fast the ground comes up below the plane [m/s].</param>
        /// <param name="velocity">In world axes.</param>
        /// <param name="attitude"></param>
        /// <param name="rate"></param>
        /// <param name="force"></param>
        /// <param name="moment"></param>
        public void Loads(double height, double rise, V3 velocity, Q3 attitude, V3 rate, out V3 force, out V3 moment)
        {
            force        = V3.zero;
            moment       = V3.zero;
            NoseTouches  = false;
            MainTouches  = false;
            LowestHeight = double.PositiveInfinity;
            TailHeight   = height - (attitude * _tail).z;

            Undercarriage shape = Shape;
            shape.LargestSteeringAngle = Between(_steeringSpeeds, _steeringShares, velocity.magnitude) * Deg2Rad(STEERING_RANGE);
            Shape                      = shape;

            for (int i = 0; i < _places.Length; i++)
            {
                V3 place = attitude * _places[i];
                double wheelHeight = height - place.z;
                LowestHeight = Min(LowestHeight, wheelHeight);
                if (wheelHeight >= 0)
                    continue;

                V3 motion = velocity + attitude * V3.Cross(rate, _places[i]);
                double carried = Max(-_spring * wheelHeight + _damping * (motion.z + rise), 0);
                if (carried <= 0)
                    continue;

                NoseTouches |= i == NOSE && _noseTells;
                MainTouches |= i != NOSE;
                V3 push = carried * -V3.down + Friction(i, carried, motion, attitude);
                force  += push;
                moment += V3.Cross(_places[i], attitude.conjugate * push);
            }
        }

        /// <summary>The force to the side over the load, of a tyre that brakes and slides sideways.</summary>
        /// <param name="brakes">Its braking force over the load.</param>
        /// <param name="sliding">[m/s]</param>
        private static double SideFriction(double brakes, double sliding)
        {
            if (brakes < HOLDING_FRICTION && sliding < _slips[0])
            {
                double most = Sqrt(HOLDING_FRICTION * HOLDING_FRICTION - brakes * brakes);
                double toStopSliding = sliding / (PlaneSimulator.GRAVITY * TIME_TO_HOLD);
                return Min(toStopSliding, most);
            }

            // how fast it slides forward, for the braking force that the brakes give
            double forward = 0;
            double tooFast = _slips[1];
            const int HALVINGS = 20;
            for (int i = 0; i < HALVINGS; i++)
            {
                double middle = 0.5 * (forward + tooFast);
                double slip = Sqrt(middle * middle + sliding * sliding);
                double braking = Between(_slips, _frictions, slip) * middle / slip;
                if (braking < brakes)
                    forward = middle;
                else
                    tooFast = middle;
            }

            double together = Max(Sqrt(forward * forward + sliding * sliding), 1e-6);
            return Between(_slips, _frictions, together) * sliding / together;
        }

        /// <summary>A value on the lines between the points, and outside of them the one at the end.</summary>
        private static double Between(double[] places, double[] values, double place)
        {
            int last = places.Length - 1;
            if (place <= places[0])
                return values[0];
            if (place >= places[last])
                return values[last];

            int above = 1;
            while (places[above] < place)
                above++;
            double share = (place - places[above - 1]) / (places[above] - places[above - 1]);
            return Lerp(values[above - 1], values[above], share);
        }

        private V3 Friction(int wheel, double carried, V3 motion, Q3 attitude)
        {
            V3 nose = attitude * V3.forward;
            V3 forward = new V3(nose.x, nose.y, 0).normalized;
            if (wheel == NOSE)
            {
                double angle = Clamp(Steering * Shape.SteeringRange, -Shape.LargestSteeringAngle, Shape.LargestSteeringAngle);
                forward = Q3.AngleAxis(SteeringSign * angle, V3.down) * forward;
            }

            V3 right = V3.Cross(V3.down, forward);

            double rolling = V3.Dot(motion, forward);
            double sliding = V3.Dot(motion, right);
            double brakes = _fullBrakes * (wheel == NOSE ? NoseBrakes : Brakes);
            double side = -Sign(sliding) * SideFriction(brakes, Abs(sliding)) * carried;
            double along = -(ROLLING_FRICTION + brakes) * carried * Clamp(rolling / SLOWEST_ROLLING, -1, 1);
            return along * forward + side * right;
        }
    }
}
