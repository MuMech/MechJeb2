/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLib.Planes.Gliding
{
    /// <summary>
    ///     The way of a plane that is so near to the start of the final that no line fits between its first turn and its last one: a turn
    ///     to one side, one to the other, and one to the first side again, all with the same radius.
    /// </summary>
    public sealed class ThreeTurns
    {
        private const double STEP = 0.05;

        private double _radius;
        private double _side;

        // how much each of them turns, without its sign [rad]
        private double _first, _middle, _last;

        private double Turned => _first + _middle + _last;

        /// <param name="plane"></param>
        /// <param name="startOfFinal">On the line of the runway [m].</param>
        /// <param name="radius">[m]</param>
        /// <param name="side">Of the first and the last turn: 1 to the right, -1 to the left.</param>
        /// <returns>There is such a way.</returns>
        public bool Plan(in MapPoint plane, double startOfFinal, double radius, double side)
        {
            _radius = radius;
            _side   = side;
            _first  = double.PositiveInfinity;

            // the centres of the first and the last circle
            double firstX = plane.X - side * radius * Sin(plane.Course);
            double firstY = plane.Y + side * radius * Cos(plane.Course);
            double lastX = startOfFinal;
            double lastY = side * radius;

            // the middle circle touches both, on one side of the line between them or on the other
            double acrossX = lastX - firstX;
            double acrossY = lastY - firstY;
            double distance = Sqrt(acrossX * acrossX + acrossY * acrossY);
            double toTheMiddle = 2 * radius;
            double half = 0.5 * distance;
            if (half >= toTheMiddle || distance < 1)
                return false;

            double height = Sqrt(toTheMiddle * toTheMiddle - half * half);
            double directionX = acrossX / distance;
            double directionY = acrossY / distance;
            foreach (double offset in new[] { height, -height })
            {
                double middleX = firstX + half * directionX - offset * directionY;
                double middleY = firstY + half * directionY + offset * directionX;
                TakeIfShorter(plane.Course, CourseWhereTheyTouch(firstX, firstY, middleX, middleY), CourseWhereTheyTouch(lastX, lastY, middleX, middleY));
            }

            return true;
        }

        /// <summary>On the first or the last circle, where the middle one touches it.</summary>
        private double CourseWhereTheyTouch(double centreX, double centreY, double middleX, double middleY) =>
            Atan2(_side * (middleX - centreX), -_side * (middleY - centreY));

        private void TakeIfShorter(double course, double afterTheFirst, double afterTheMiddle)
        {
            double first = Clamp2Pi(_side * (afterTheFirst - course));
            double middle = Clamp2Pi(-_side * (afterTheMiddle - afterTheFirst));
            double last = Clamp2Pi(-_side * afterTheMiddle);
            if (first + middle + last >= Turned)
                return;

            _first  = first;
            _middle = middle;
            _last   = last;
        }

        /// <summary>Adds them to a path that is built from its end, and is at the start of its final.</summary>
        public void AddTo(GlidePath path)
        {
            AddTurn(path, _last, _side);
            path.EndCircle();
            AddTurn(path, _middle, -_side);
            AddTurn(path, _first, _side);
        }

        private void AddTurn(GlidePath path, double turned, double side)
        {
            int steps = (int)Ceiling(turned / STEP);
            for (int i = 0; i < steps; i++)
                path.AddStep(turned * _radius / steps, side / _radius);
        }
    }
}
