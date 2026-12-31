/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>A final that goes down on a slope which thrust can hold: level at first, then down to the end.</summary>
    public struct FinalOnASlope
    {
        /// <summary>Of the level part and the slope together [m].</summary>
        public double Length;

        /// <summary>[rad]</summary>
        public double Slope;

        /// <summary>Of the level part over the end [m].</summary>
        public double Rise;

        /// <summary>How much more steeply than planned the plane may go down when it is too high [rad].</summary>
        public double SteepestCorrection;
    }

    /// <summary>
    ///     A path over the ground, built backwards from its end.  It is a row of points on a flat map: x along the runway, y to the
    ///     right of it [m], courses from x to the right [rad].
    /// </summary>
    public sealed class GlidePath
    {
        private const int    MOST_POINTS = 4000;
        private const double LINE_STEP   = 500;

        private readonly double[] _x;
        private readonly double[] _y;
        private readonly double[] _course;
        private readonly double[] _curvature;
        private readonly double[] _distance;

        private int _current;

        /// <summary>Only for a path that <see cref="HasSlope" />.</summary>
        private FinalOnASlope _slope;

        public GlidePath() : this(MOST_POINTS) { }

        private GlidePath(int points)
        {
            _x         = new double[points];
            _y         = new double[points];
            _course    = new double[points];
            _curvature = new double[points];
            _distance  = new double[points];
        }

        public int Count { get; private set; }

        /// <summary>The path has more points than it can have.</summary>
        public bool IsFull => Count >= _x.Length;

        /// <summary>The length of the straight end [m].</summary>
        public double FinalLength { get; private set; }

        /// <summary>
        ///     The final goes down on a slope that thrust can hold.  Without that, its slope follows from what the plane loses on it.
        /// </summary>
        public bool HasSlope { get; private set; }

        /// <summary>From the end to where the circle before the final begins [m].</summary>
        public double LengthWithCircle { get; private set; }

        /// <summary>How many times the whole path goes round the circle.</summary>
        public double Rounds { get; private set; }

        /// <summary>Of the point farthest from the end.</summary>
        public double X => _x[Count - 1];
        public double Y => _y[Count - 1];
        public double Course => _course[Count - 1];
        public double Length => _distance[Count - 1];

        // ---- where the plane is, after Follow ----

        public double DistanceToGo { get; private set; }
        public double CrossTrack { get; private set; }
        public double CourseHere { get; private set; }

        public bool IsOnTheCircle => DistanceToGo > FinalLength && DistanceToGo < LengthWithCircle;

        /// <summary>How many times it still goes round the circle.  On the circle the course counts on from the one of the final.</summary>
        public double RoundsLeft => IsOnTheCircle ? Abs(CourseHere) / TAU : 0;

        public bool IsStraightHere => _curvature[_current] == 0;

        /// <summary>Starts a new path with its straight end along the runway, on which the plane glides.</summary>
        public void Start(double endX, double finalLength)
        {
            HasSlope = false;
            StartTheFinal(endX, finalLength);
        }

        /// <summary>The same with a slope that thrust can hold.</summary>
        public void StartOnASlope(double endX, in FinalOnASlope final)
        {
            HasSlope = true;
            _slope   = final;
            StartTheFinal(endX, final.Length);
        }

        private void StartTheFinal(double endX, double finalLength)
        {
            _x[0]         = endX;
            _y[0]         = 0;
            _course[0]    = 0;
            _curvature[0] = 0;
            _distance[0]  = 0;
            Count         = 1;
            Rounds        = 0;
            FinalLength   = finalLength;
            AddLine(finalLength, 0);
            LengthWithCircle = finalLength;
        }

        /// <summary>The steps added since the final are the circle before it.</summary>
        public void EndCircle()
        {
            LengthWithCircle = Length;
            Rounds           = Abs(Course) / TAU;
        }

        /// <summary>The same path in as little memory as it needs, for a plane to follow from its start.</summary>
        public GlidePath Copy()
        {
            var copy = new GlidePath(Count)
            {
                Count            = Count,
                FinalLength      = FinalLength,
                HasSlope         = HasSlope,
                LengthWithCircle = LengthWithCircle,
                Rounds           = Rounds,
                _slope           = _slope
            };
            Array.Copy(_x, copy._x, Count);
            Array.Copy(_y, copy._y, Count);
            Array.Copy(_course, copy._course, Count);
            Array.Copy(_curvature, copy._curvature, Count);
            Array.Copy(_distance, copy._distance, Count);
            copy.StartToFollow();
            return copy;
        }

        /// <summary>One round that begins and ends at the start of the final of this path, on the side it comes from, and that final.</summary>
        /// <param name="radius">[m]</param>
        public GlidePath RoundBeforeTheFinal(double radius)
        {
            const int STEPS = 120;

            int pointsOfFinal = (int)Ceiling(FinalLength / LINE_STEP) + 1;
            var path = new GlidePath(pointsOfFinal + STEPS);
            if (HasSlope)
                path.StartOnASlope(_x[0], _slope);
            else
                path.Start(_x[0], FinalLength);

            double side = IsLastTurnToTheLeft() ? -1 : 1;
            for (int i = 0; i < STEPS; i++)
                path.AddStep(TAU * radius / STEPS, side / radius);
            path.EndCircle();
            path.StartToFollow();
            return path;
        }

        /// <summary>How much the course changes on the whole path, to both sides together [rad].</summary>
        public double Turned()
        {
            double turned = 0;
            for (int i = 1; i < Count; i++)
                turned += Abs(_curvature[i]) * (_distance[i] - _distance[i - 1]);
            return turned;
        }

        private bool IsLastTurnToTheLeft()
        {
            for (int i = 1; i < Count; i++)
            {
                if (_curvature[i] != 0)
                    return _curvature[i] < 0;
            }

            return false;
        }

        public void AddLine(double length, double course)
        {
            int steps = (int)Ceiling(length / LINE_STEP);
            _course[Count - 1] = course;
            for (int i = 0; i < steps; i++)
                AddStep(length / steps, 0);
        }

        /// <summary>One step back.</summary>
        /// <param name="length">[m]</param>
        /// <param name="curvature">Of the step, positive to the right [1/m].</param>
        public void AddStep(double length, double curvature)
        {
            if (IsFull)
                return;

            int last = Count - 1;
            double halfway = _course[last] - 0.5 * curvature * length;
            _x[Count]         = _x[last] - length * Cos(halfway);
            _y[Count]         = _y[last] - length * Sin(halfway);
            _course[Count]    = _course[last] - curvature * length;
            _curvature[Count] = curvature;
            _distance[Count]  = _distance[last] + length;
            Count++;
        }

        public void RemoveStep() => Count--;

        /// <summary>
        ///     The energy a plane needs at a distance from the end [m].  A final without a slope is flown at its own speed whatever the
        ///     use is: there only the airbrakes lose more.
        /// </summary>
        public double EnergyNeeded(GlideEnergy glide, double use, double distanceToGo)
        {
            if (HasSlope)
                return EnergyNeededOverTheSlope(glide, use, distanceToGo);

            double energy = glide.AtTheEnd;
            double height = glide.EndHeight;
            double useOnFinal = Min(use, glide.UseOfBrakes);
            for (int i = 1; i < Count && _distance[i - 1] < distanceToGo; i++)
            {
                bool isOnFinal = _distance[i - 1] < FinalLength;
                double useHere = isOnFinal ? useOnFinal : use;
                double step = Min(_distance[i], distanceToGo) - _distance[i - 1];
                height =  glide.HeightOf(energy, useHere, height);
                energy += glide.Loss(height, _curvature[i], useHere) * step;
            }

            return energy;
        }

        /// <summary>
        ///     The same for a final with a slope.  Thrust holds the plane on it, so it needs the height of the slope at least.  At most it
        ///     may be as high as the steepest way down to the end begins.
        /// </summary>
        private double EnergyNeededOverTheSlope(GlideEnergy glide, double use, double distanceToGo)
        {
            double alongTheFinal = Min(distanceToGo, FinalLength);
            double height = glide.EndHeight + Min(alongTheFinal * Tan(_slope.Slope), _slope.Rise);
            double onTheSlope = glide.Of(height, glide.TrueGlideSpeed(height));
            double canBeLost = MostToLoseOnTheFinal(glide, onTheSlope, alongTheFinal);
            double energy = onTheSlope + use * canBeLost;
            for (int i = 1; i < Count && _distance[i - 1] < distanceToGo; i++)
            {
                bool isOnFinal = _distance[i - 1] < FinalLength;
                if (isOnFinal)
                    continue;
                double step = Min(_distance[i], distanceToGo) - _distance[i - 1];
                height =  glide.HeightOf(energy, use, height);
                energy += glide.Loss(height, _curvature[i], use) * step;
            }

            return energy;
        }

        /// <summary>
        ///     How much more energy than on the slope the plane can have and still get down to the end: as much as the steepest correction
        ///     takes away, if the plane loses that without thrust [m].
        /// </summary>
        /// <param name="glide"></param>
        /// <param name="onTheSlope">The energy on the slope at this place [m].</param>
        /// <param name="toTheEnd">[m]</param>
        private double MostToLoseOnTheFinal(GlideEnergy glide, double onTheSlope, double toTheEnd)
        {
            const int STEPS = 4;

            double height = glide.EndHeight;
            double lost = glide.Of(height, glide.TrueGlideSpeed(height));
            for (int i = 0; i < STEPS; i++)
            {
                height =  glide.HeightOf(lost, glide.UseOfBrakes, height);
                lost   += glide.Loss(height, 0, glide.UseOfBrakes) * toTheEnd / STEPS;
            }

            double bySteepestCorrection = toTheEnd * Tan(_slope.SteepestCorrection);
            return Clamp(lost - onTheSlope, 0, bySteepestCorrection);
        }

        /// <summary>How far from the end the plane can be at most to get there with this energy, when it loses as little as it can [m].</summary>
        public double LongestGlide(GlideEnergy glide, double energy)
        {
            double needed = glide.AtTheEnd;
            double height = glide.EndHeight;
            for (int i = 1; i < Count; i++)
            {
                height = glide.HeightOf(needed, 0, height);
                double loss = glide.Loss(height, _curvature[i], 0);
                double neededBefore = needed + loss * (_distance[i] - _distance[i - 1]);
                if (neededBefore > energy)
                    return Max(_distance[i - 1] + (energy - needed) / loss, 0);
                needed = neededBefore;
            }

            return Length;
        }

        /// <summary>The plane flies this path from now on.</summary>
        public void StartToFollow() => _current = Count - 1;

        /// <summary>Finds the plane on the path.  Past the end it goes straight on.</summary>
        public void Follow(double x, double y)
        {
            while (_current > 1 && Behind(_current - 1, x, y) <= 0)
                _current--;

            int near = Max(_current - 1, 0);
            double behind = Behind(near, x, y);
            double curvature = _curvature[_current];
            double across = Cos(_course[near]) * (y - _y[near]) - Sin(_course[near]) * (x - _x[near]);
            DistanceToGo = _distance[near] + behind;
            CrossTrack   = across - 0.5 * curvature * behind * behind;
            CourseHere   = _course[near] - curvature * behind;
        }

        private double Behind(int point, double x, double y) =>
            Cos(_course[point]) * (_x[point] - x) + Sin(_course[point]) * (_y[point] - y);

        /// <summary>The curvature of the path this far ahead of the plane.</summary>
        public double CurvatureAhead(double ahead) => _curvature[StepAhead(ahead)];

        /// <summary>The place on the path this far ahead of the plane, and the course there.</summary>
        /// <param name="ahead">[m]</param>
        /// <param name="place"></param>
        /// <returns>The path goes that far.</returns>
        public bool PlaceAhead(double ahead, out MapPoint place)
        {
            place = default;
            double toGo = DistanceToGo - ahead;
            if (toGo < 0)
                return false;

            int start = StepAhead(ahead);
            int end = Max(start - 1, 0);
            double behind = toGo - _distance[end];
            double halfway = _course[end] - 0.5 * _curvature[start] * behind;
            place.X      = _x[end] - behind * Cos(halfway);
            place.Y      = _y[end] - behind * Sin(halfway);
            place.Course = _course[end] - _curvature[start] * behind;
            return true;
        }

        /// <summary>The point where the step begins that the plane is on this far ahead.</summary>
        private int StepAhead(double ahead)
        {
            int point = _current;
            while (point > 0 && _distance[point - 1] > DistanceToGo - ahead)
                point--;
            return point;
        }
    }
}
