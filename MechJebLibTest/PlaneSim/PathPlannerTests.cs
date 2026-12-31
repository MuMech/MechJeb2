/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    public class PathPlannerTests
    {
        private const double DISTANCE    = 601000;
        private const double TURN_RADIUS = 1000;

        private static readonly PathPlanner _planner = new PathPlanner(TURN_RADIUS, DISTANCE);

        /// <summary>A point some metres north and east of a place on the equator, and a course in degrees.</summary>
        private static PathPoint Point(double north, double east, double course)
        {
            V3 origin = Globe.Place(0, Deg2Rad(-70));
            double length = Sqrt(north * north + east * east);
            V3 place = Globe.Move(origin, Globe.Direction(origin, Atan2(east, north)), length / DISTANCE);
            return new PathPoint(place, Globe.Direction(place, Deg2Rad(course)));
        }

        /// <summary>Each leg begins where the one before ends, in its direction, and the first and last fit the points.</summary>
        private static void AssertConnected(List<PathLeg> legs, PathPoint from, PathPoint to)
        {
            V3 place = from.Place;
            V3 direction = from.Direction;
            foreach (PathLeg leg in legs)
            {
                Assert.True(DISTANCE * Globe.Angle(leg.Start, place) < 0.01, "a gap between two legs");
                Assert.True(V3.Dot(leg.DirectionAt(leg.Start), direction) > 1 - 1e-6, "a corner between two legs");
                Assert.True(Abs(leg.CrossTrack(leg.End, DISTANCE)) < 0.01, "the end isn't on the leg");
                place     = leg.End;
                direction = leg.DirectionAt(leg.End);
            }

            Assert.True(DISTANCE * Globe.Angle(place, to.Place) < 0.01, "it doesn't end at the point");
            Assert.True(V3.Dot(direction, to.Direction) > 1 - 1e-6, "it doesn't end in the direction");
        }

        [PlaneFact]
        public void DirectionsOnTheGlobe()
        {
            V3 place = Globe.Place(Deg2Rad(40), Deg2Rad(-70));

            Assert.Equal(40, Rad2Deg(Globe.Latitude(place)), 9);
            Assert.Equal(-70, Rad2Deg(Globe.Longitude(place)), 9);
            Assert.Equal(123, Rad2Deg(Globe.Course(place, Globe.Direction(place, Deg2Rad(123)))), 9);
            Assert.True(V3.Dot(Globe.RightOf(place, Globe.North(place)), Globe.East(place)) > 1 - 1e-12);

            V3 farther = Globe.Move(place, Globe.North(place), Deg2Rad(10));
            Assert.Equal(50, Rad2Deg(Globe.Latitude(farther)), 9);
        }

        [PlaneFact]
        public void ALegTellsWhereAPlaneIs()
        {
            PathPoint start = Point(0, 0, 0);
            PathLeg line = PathLeg.Line(start.Place, Point(5000, 0, 0).Place);
            V3 center = PathLeg.CenterOfTurn(start.Place, start.Direction, TURN_RADIUS / DISTANCE, true);
            PathLeg turn = PathLeg.Turn(start.Place, Point(1000, 1000, 0).Place, center, true);

            Assert.Equal(200, line.CrossTrack(Point(1000, 200, 0).Place, DISTANCE), 1);
            Assert.Equal(-200, line.CrossTrack(Point(1000, -200, 0).Place, DISTANCE), 1);
            Assert.Equal(5000, line.Length(DISTANCE), 1);
            Assert.Equal(0, line.Curvature(DISTANCE), 9);
            Assert.True(line.Travelled(Point(-10, 0, 0).Place) < 0);

            Assert.Equal(300, turn.CrossTrack(Point(0, 300, 0).Place, DISTANCE), 1);
            Assert.Equal(PI / 2 * TURN_RADIUS, turn.Length(DISTANCE), 0);
            Assert.Equal(1 / TURN_RADIUS, turn.Curvature(DISTANCE), 6);
        }

        /// <summary>Lengths known from plane geometry, in turn radii.</summary>
        [PlaneTheory]
        [InlineData(10, 0, 0, 10)]
        [InlineData(0, 2, 180, PI)]
        [InlineData(0, -2, 180, PI)]
        [InlineData(1, 1, 90, PI / 2)]
        [InlineData(6, 2, 180, 6 + PI)]
        [InlineData(0, 0, 180, 7 * PI / 3)]
        public void KnownShortestPaths(double north, double east, double course, double length)
        {
            PathPoint from = Point(0, 0, 0);
            PathPoint to = Point(north * TURN_RADIUS, east * TURN_RADIUS, course);

            List<PathLeg> legs = _planner.Shortest(from, to);

            AssertConnected(legs, from, to);
            Assert.Equal(length, _planner.Length(legs) / TURN_RADIUS, 2);
        }

        [PlaneFact]
        public void EveryPairOfPointsHasAPath()
        {
            var random = new Random(1);
            for (int i = 0; i < 2000; i++)
            {
                double reach = i % 2 == 0 ? 3000 : 200000;
                PathPoint from = Point(0, 0, 360 * random.NextDouble());
                PathPoint to = Point(reach * (2 * random.NextDouble() - 1), reach * (2 * random.NextDouble() - 1), 360 * random.NextDouble());

                List<PathLeg> legs = _planner.Shortest(from, to);

                Assert.NotEmpty(legs);
                AssertConnected(legs, from, to);
                double straight = DISTANCE * Globe.Angle(from.Place, to.Place);
                Assert.InRange(_planner.Length(legs), straight - 0.01, straight + 4 * PI * TURN_RADIUS);
            }
        }

        [PlaneFact]
        public void AHoldingPatternIsClosed()
        {
            PathPoint from = Point(-8000, 3000, 20);
            PathPoint fix = Point(0, 0, 90);

            List<PathLeg> legs = _planner.Holding(from, fix, 6000, true, out int first);

            List<PathLeg> pattern = legs.GetRange(first, legs.Count - first);
            var entry = new PathPoint(pattern[0].Start, pattern[0].DirectionAt(pattern[0].Start));
            Assert.Equal(4, pattern.Count);
            AssertConnected(legs.GetRange(0, first), from, entry);
            AssertConnected(pattern, entry, entry);
            Assert.Equal(2 * 6000 + TAU * TURN_RADIUS, _planner.Length(pattern), 0);
        }

        /// <summary>At the equator to the east the ground speed adds to the planet's: v²/r of both together.</summary>
        [PlaneFact]
        public void TheTurningPlanetTakesSomeOfThePull()
        {
            const double RADIUS = 600000;
            const double ROTATION = 3e-4;
            const double SPEED = 1000;
            const double PULL = 9.81;
            var state = new PlaneState { PlanetRadius = RADIUS, Velocity = new V3(0, SPEED, 0) };

            GroundFrame.SetPull(ref state, 0, PULL, ROTATION);
            double wholeSpeed = SPEED + ROTATION * RADIUS;
            Assert.Equal(PULL - wholeSpeed * wholeSpeed / RADIUS, state.Gravity, 9);
            Assert.Equal(0, state.SidePull, 9);

            // at rest only the planet's own turning takes some
            double speedOfTheGround = ROTATION * RADIUS;
            Assert.Equal(PULL - speedOfTheGround * speedOfTheGround / RADIUS, state.GravityNearTheGround, 9);

            // north of the equator a moving thing is pulled to its right
            state.Velocity = new V3(SPEED, 0, 0);
            GroundFrame.SetPull(ref state, Deg2Rad(45), PULL, ROTATION);
            Assert.Equal(2 * ROTATION * Sin(Deg2Rad(45)) * SPEED, state.SidePull, 9);
        }
    }
}
