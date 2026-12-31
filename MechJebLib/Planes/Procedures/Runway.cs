/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Planes.Procedures
{
    /// <summary>A runway in the direction it is used in.  It is flat, so its middle lies a little lower than the round world would.</summary>
    public sealed class Runway
    {
        /// <summary>The runway and the height that the game measures over it differ by less [m].</summary>
        private const double MOST_HEIGHT_ERROR = 3;

        public readonly string Name;

        /// <summary>The middle of both ends: see <see cref="Globe" />.</summary>
        public readonly V3 Start, End;

        /// <summary>Of both ends above sea level [m].</summary>
        public readonly double StartHeight, EndHeight;

        public readonly double Width, Length;

        private readonly double  _distance;
        private readonly PathLeg _line;

        /// <param name="name"></param>
        /// <param name="start"></param>
        /// <param name="end"></param>
        /// <param name="startHeight">[m]</param>
        /// <param name="endHeight">[m]</param>
        /// <param name="width">[m]</param>
        /// <param name="planetRadius">[m]</param>
        public Runway(string name, V3 start, V3 end, double startHeight, double endHeight, double width, double planetRadius)
        {
            Name        = name;
            Start       = start;
            End         = end;
            StartHeight = startHeight;
            EndHeight   = endHeight;
            Width       = width;
            _distance   = planetRadius + startHeight;
            _line       = PathLeg.Line(start, end);
            Length      = _line.Length(_distance);
        }

        /// <summary>The same runway from the other end.</summary>
        public Runway Reversed(double planetRadius) => new Runway(Name, End, Start, EndHeight, StartHeight, Width, planetRadius);

        /// <summary>How much it rises over its length.</summary>
        public double Slope => (EndHeight - StartHeight) / Length;

        /// <summary>How far a place is past the start, along the runway [m].  Below 0 before it.</summary>
        public double Along(V3 place) => _distance * _line.Travelled(place);

        /// <summary>How far to the right of the middle line a place is [m].</summary>
        public double Across(V3 place) => _line.CrossTrack(place, _distance);

        public V3 DirectionAt(V3 place) => _line.DirectionAt(place);

        public double Course(V3 place) => Globe.Course(place, DirectionAt(place));

        /// <summary>A place on the middle line, or on its way on before the start or past the end.</summary>
        public V3 PlaceAt(double along) => Globe.Move(Start, DirectionAt(Start), along / _distance);

        /// <summary>The height of the runway there [m].  Before and past it, that of the near end.</summary>
        public double HeightAt(double along) => SurfaceHeight(Max(0, along));

        /// <summary>The same, as if the runway went on before its start.</summary>
        public double SurfaceHeight(double along)
        {
            double onIt = Min(along, Length);
            double belowTheRoundWorld = onIt * (Length - onIt) / (2 * _distance);
            return StartHeight + Slope * onIt - belowTheRoundWorld;
        }

        /// <summary>
        ///     How high the wheels of a plane that comes in to land are over the runway [m], also while it is still before it.  The
        ///     measured height is the better one over the runway, but in the game it can be that of the terrain far below: then this
        ///     is the height over where the runway has to be.
        /// </summary>
        /// <param name="state"></param>
        /// <param name="standingHeight">Of the centre of mass when the plane stands on its wheels [m].</param>
        public double WheelHeight(in PlaneState state, double standingHeight)
        {
            double along = Along(state.Place);
            double overTheRunway = state.Height - SurfaceHeight(along) - standingHeight;
            if (along < 0)
                return overTheRunway;

            bool isOverIt = along < Length && Abs(Across(state.Place)) < Width / 2;
            bool isMeasuredBelowIt = state.WheelHeight > overTheRunway + MOST_HEIGHT_ERROR;
            return isOverIt && isMeasuredBelowIt ? overTheRunway : state.WheelHeight;
        }

        /// <summary>How much it rises per metre there.</summary>
        public double SlopeAt(double along) => Slope - (Length - 2 * along) / (2 * _distance);
    }
}
