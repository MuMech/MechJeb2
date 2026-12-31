/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>A place on the map of a <see cref="GlidePath" />, and the course there.</summary>
    public struct MapPoint
    {
        public double X, Y, Course;
    }

    /// <summary>
    ///     The turn a plane begins with, to the right or to the left.  It comes down in the turn, and the lower and slower it is, the
    ///     tighter it can turn.
    /// </summary>
    public sealed class FirstTurn
    {
        private const int STEPS = 52;

        /// <summary>The largest change of the course.</summary>
        private const double LARGEST = 1.5 * PI;

        private const double STEP = LARGEST / STEPS;

        // for a turn to the right, from a plane at the origin that flies along x: to the left, y is the other way
        private readonly double[] _x      = new double[STEPS + 1];
        private readonly double[] _y      = new double[STEPS + 1];
        private readonly double[] _radius = new double[STEPS + 1];

        private MapPoint _start;

        /// <summary>The energy that is left after the turn, by its steps [m].</summary>
        private readonly double[] _energy = new double[STEPS + 1];

        /// <summary>[m]</summary>
        public double RadiusAtTheStart => _radius[0];

        /// <summary>1 when it turns to the right, -1 to the left.</summary>
        public double Side { get; set; } = 1;

        /// <param name="glide"></param>
        /// <param name="start"></param>
        /// <param name="energy">[m]</param>
        /// <param name="trueSpeed">At the start: it goes to the glide speed on the way [m/s].</param>
        /// <param name="use"></param>
        public void Plan(GlideEnergy glide, in MapPoint start, double energy, double trueSpeed, double use)
        {
            const double DISTANCE_TO_GLIDE_SPEED = 5000;

            _start = start;
            double height = Max(glide.HeightOf(energy, use, 10000), 0);
            double travelled = 0;
            for (int i = 0; i <= STEPS; i++)
            {
                double glideSpeed = glide.TrueGlideSpeed(height);
                double speed = glideSpeed + (trueSpeed - glideSpeed) * Exp(-travelled / DISTANCE_TO_GLIDE_SPEED);
                double radius = glide.TurnRadius(height, speed);
                _radius[i] = radius;
                _energy[i] = energy;
                if (i == STEPS)
                    return;

                double halfway = (i + 0.5) * STEP;
                double length = radius * STEP;
                _x[i + 1] =  _x[i] + length * Cos(halfway);
                _y[i + 1] =  _y[i] + length * Sin(halfway);
                travelled += length;
                energy    =  Max(energy - glide.Loss(height, 1 / radius, use) * length, glide.AtTheEnd);
                height    =  glide.HeightOf(energy, use, height);
            }
        }

        /// <summary>
        ///     The change to a course on its side: up to three quarters of a turn.  Up to a quarter to the other side is allowed too, so
        ///     that a small change is never a jump.
        /// </summary>
        public double ChangeTo(double course)
        {
            double middle = Side * PI / 2;
            return middle + ClampPi(course - _start.Course - middle);
        }

        /// <summary>The side of the shorter way to a course.</summary>
        public static double ShorterSide(double from, double to) => ClampPi(to - from) >= 0 ? 1 : -1;

        /// <summary>The place where the plane has turned by this much, to the right or to the left.</summary>
        public MapPoint After(double change)
        {
            double steps = Clamp(Abs(change) / STEP, 0, STEPS - 0.001);
            int before = (int)steps;
            double ahead = Lerp(_x[before], _x[before + 1], steps - before);
            double aside = Sign(change) * Lerp(_y[before], _y[before + 1], steps - before);
            return new MapPoint
            {
                X      = _start.X + ahead * Cos(_start.Course) - aside * Sin(_start.Course),
                Y      = _start.Y + ahead * Sin(_start.Course) + aside * Cos(_start.Course),
                Course = _start.Course + change
            };
        }

        public double EnergyAfter(double change)
        {
            double steps = Clamp(Abs(change) / STEP, 0, STEPS - 0.001);
            int before = (int)steps;
            return Lerp(_energy[before], _energy[before + 1], steps - before);
        }

        /// <summary>Adds the turn to a path that is built from its end.</summary>
        public void AddTo(GlidePath path, double change)
        {
            double left = Abs(change);
            while (left > 1e-6)
            {
                int step = Min((int)Ceiling(left / STEP - 1e-9) - 1, STEPS - 1);
                double from = Max(step, 0) * STEP;
                double radius = _radius[Max(step, 0)];
                path.AddStep((left - from) * radius, Sign(change) / radius);
                left = from;
            }
        }
    }
}
