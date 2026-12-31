/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Threading;

namespace MechJebLib.Aerodynamics
{
    /// <summary>
    ///     The aerodynamics of a vessel by Mach number, altitude (m) and the angle its velocity makes with its nose (degrees), interpolated
    ///     between the points of a grid. A point is worked out the first time it is asked for, and kept. The angles go all the way round
    ///     the vessel; outside the Mach numbers and the altitudes it keeps the value at the edge. Any number of threads can read it.
    ///     <para>
    ///         Between two points it follows a straight line along each axis, except between two Mach numbers from 1 on, where the line is
    ///         along 1/Mach: the lift of a wing falls nearly as 1/Mach there, and a line along Mach itself would be above it, between points
    ///         at Mach 6 and 10 by up to 7 %.
    ///     </para>
    /// </summary>
    public sealed class AeroGrid
    {
        /// <summary>
        ///     Works out one point, on any thread and on several at once. Null when it can't: the point isn't kept, and is asked again the next
        ///     time.
        /// </summary>
        /// <param name="mach">The Mach number</param>
        /// <param name="altitude">The index of the altitude</param>
        /// <param name="angle">In degrees, from 0 to 360</param>
        public delegate AeroAreas? Source(double mach, int altitude, double angle);

        // immutable, so that a thread that sees one sees all of it
        private sealed class Point
        {
            public readonly AeroAreas Areas;

            public Point(AeroAreas areas) => Areas = areas;
        }

        // The two points around a value. Both are the same one at a point and outside the grid.
        private readonly struct Neighbours
        {
            public readonly int    Low;
            public readonly int    High;
            public readonly double WeightOfHigh;

            public Neighbours(int low, int high, double weightOfHigh)
            {
                Low          = low;
                High         = high;
                WeightOfHigh = weightOfHigh;
            }
        }

        private readonly double[]  _machs;
        private readonly double[]  _altitudes;
        private readonly double    _angleStep;
        private readonly int       _anglesInATurn;
        private readonly Source    _source;
        private readonly Point?[,,] _points;

        /// <param name="machs">The grid's Mach numbers, increasing</param>
        /// <param name="altitudes">The grid's altitudes, increasing</param>
        /// <param name="angleStep">Between two angles of the grid, in degrees: 360 is a multiple of it</param>
        /// <param name="source">Works out a point</param>
        public AeroGrid(double[] machs, double[] altitudes, double angleStep, Source source)
        {
            CheckIncreasing(machs, nameof(machs));
            CheckIncreasing(altitudes, nameof(altitudes));
            if (!(angleStep > 0) || 360 % angleStep != 0)
                throw new ArgumentException("360 is not a multiple of the step", nameof(angleStep));

            _machs         = machs;
            _altitudes     = altitudes;
            _angleStep     = angleStep;
            _anglesInATurn = (int)(360 / angleStep);
            _source        = source;
            _points        = new Point?[machs.Length, altitudes.Length, _anglesInATurn];
        }

        /// <summary>Between two angles of the grid, in degrees.</summary>
        internal double AngleStep => _angleStep;

        /// <summary>The aerodynamics between the up to eight points around, or null when the source couldn't work out one of them.</summary>
        /// <param name="mach">The Mach number</param>
        /// <param name="altitude">In m</param>
        /// <param name="angle">In degrees, any number of turns either way</param>
        public AeroAreas? At(double mach, double altitude, double angle)
        {
            Neighbours machs = NeighbouringMachs(mach);
            Neighbours altitudes = NeighboursOf(altitude, _altitudes);
            Neighbours angles = NeighbouringAngles(angle);

            AeroAreas? low = AtMach(machs.Low, altitudes, angles);
            AeroAreas? high = AtMach(machs.High, altitudes, angles);
            return Mix(low, high, machs.WeightOfHigh);
        }

        private AeroAreas? AtMach(int mach, in Neighbours altitudes, in Neighbours angles)
        {
            AeroAreas? low = AtMachAndAltitude(mach, altitudes.Low, angles);
            AeroAreas? high = AtMachAndAltitude(mach, altitudes.High, angles);
            return Mix(low, high, altitudes.WeightOfHigh);
        }

        private AeroAreas? AtMachAndAltitude(int mach, int altitude, in Neighbours angles)
        {
            AeroAreas? low = AtPoint(mach, altitude, angles.Low);
            AeroAreas? high = AtPoint(mach, altitude, angles.High);
            return Mix(low, high, angles.WeightOfHigh);
        }

        private AeroAreas? AtPoint(int mach, int altitude, int angle)
        {
            Point? known = Volatile.Read(ref _points[mach, altitude, angle]);
            if (known != null)
                return known.Areas;

            // two threads can work out the same point, and either answer is good
            AeroAreas? areas = _source(_machs[mach], altitude, angle * _angleStep);
            if (areas.HasValue)
                Volatile.Write(ref _points[mach, altitude, angle], new Point(areas.Value));
            return areas;
        }

        private static AeroAreas? Mix(AeroAreas? low, AeroAreas? high, double weightOfHigh)
        {
            if (low == null || high == null)
                return null;

            return AeroAreas.Mix(low.Value, high.Value, weightOfHigh);
        }

        private static Neighbours NeighboursOf(double value, double[] points)
        {
            int last = points.Length - 1;
            if (value >= points[last])
                return new Neighbours(last, last, 0);

            int high = 0;
            while (points[high] < value)
                high++;

            bool atAPointOrBelowAll = high == 0 || points[high] == value;
            if (atAPointOrBelowAll)
                return new Neighbours(high, high, 0);

            int low = high - 1;
            double weightOfHigh = (value - points[low]) / (points[high] - points[low]);
            return new Neighbours(low, high, weightOfHigh);
        }

        private Neighbours NeighbouringMachs(double mach)
        {
            Neighbours alongMach = NeighboursOf(mach, _machs);
            double low = _machs[alongMach.Low];
            double high = _machs[alongMach.High];

            bool atAPointOrOutside = alongMach.Low == alongMach.High;
            if (atAPointOrOutside || low < 1)
                return alongMach;

            double weightOfHigh = (1 / mach - 1 / low) / (1 / high - 1 / low);
            return new Neighbours(alongMach.Low, alongMach.High, weightOfHigh);
        }

        private Neighbours NeighbouringAngles(double angle)
        {
            double steps = angle / _angleStep;
            int low = (int)Math.Floor(steps);
            double weightOfHigh = steps - low;
            int high = weightOfHigh > 0 ? low + 1 : low;
            return new Neighbours(WithinATurn(low), WithinATurn(high), weightOfHigh);
        }

        private int WithinATurn(int angle)
        {
            int remainder = angle % _anglesInATurn;
            return remainder < 0 ? remainder + _anglesInATurn : remainder;
        }

        internal static void CheckIncreasing(double[] points, string name)
        {
            if (points.Length == 0)
                throw new ArgumentException("no points", name);

            for (int i = 1; i < points.Length; i++)
                if (!(points[i] > points[i - 1]))
                    throw new ArgumentException("the points don't increase", name);
        }
    }
}
