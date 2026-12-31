/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Over which ground a plane flares: the runway, or what is below it.</summary>
    public class OverTheRunwayTests
    {
        private const double PULL_OUT_ALONG = -200;

        /// <summary>The runway rises, and the ground before it is a valley.</summary>
        private const double SLOPE            = 0.01;
        private const double DEPTH_OF_VALLEY  = 30;
        private const double STANDING_HEIGHT  = 2;
        private const double ABOVE_THE_RUNWAY = 10;
        private const double SPEED            = 80;

        /// <summary>A metre of height, which the curve of the world takes over that distance.</summary>
        private const double CLOSE = 1;

        private static readonly Undercarriage _wheels = new Undercarriage { StandingHeight = STANDING_HEIGHT };

        private readonly Runway        _runway = LandingTests.MakeRunway(false, slope: SLOPE);
        private readonly OverTheRunway _ground;

        public OverTheRunwayTests() => _ground = new OverTheRunway(_runway);

        /// <summary>A plane that flies along the runway, with its wheels at a height over it or over where it would go on.</summary>
        private PlaneState At(double along, double across = 0)
        {
            const double KERBIN_RADIUS = 600_000;

            V3 onTheLine = _runway.PlaceAt(along);
            V3 toTheRight = Globe.RightOf(onTheLine, _runway.DirectionAt(onTheLine));
            double height = _runway.SurfaceHeight(along) + STANDING_HEIGHT + ABOVE_THE_RUNWAY;
            bool isOverTheValley = along < 0;
            return new PlaneState
            {
                Place       = Globe.Move(onTheLine, toTheRight, across / KERBIN_RADIUS),
                Height      = height,
                WheelHeight = isOverTheValley ? ABOVE_THE_RUNWAY + DEPTH_OF_VALLEY : ABOVE_THE_RUNWAY,
                Velocity    = new V3(0, SPEED, 2)
            };
        }

        [Fact]
        public void APlannedPullOutBeforeTheRunwayReachesIt()
        {
            Assert.True(_ground.Reaches(At(-1000), PULL_OUT_ALONG));
            Assert.True(_ground.Reaches(At(100), PULL_OUT_ALONG));
        }

        [Fact]
        public void FarBeforeThePullOutItDoesNotReachIt() =>
            Assert.False(_ground.Reaches(At(PULL_OUT_ALONG - _runway.Length - 100), PULL_OUT_ALONG));

        [Fact]
        public void BesideTheRunwayOrPastItItDoesNotReachIt()
        {
            Assert.False(_ground.Reaches(At(100, _runway.Width + 10), PULL_OUT_ALONG));
            Assert.False(_ground.Reaches(At(100, -_runway.Width - 10), PULL_OUT_ALONG));
            Assert.False(_ground.Reaches(At(_runway.Length + 10), PULL_OUT_ALONG));
        }

        [Fact]
        public void APlaneThatMayFallShortHasToPassTheStart()
        {
            Assert.True(_ground.IsBeforeTheStart(At(-10)));
            Assert.False(_ground.IsOver(At(-10)));
            Assert.False(_ground.IsBeforeTheStart(At(10)));
            Assert.True(_ground.IsOver(At(10)));
        }

        [Fact]
        public void BesideTheRunwayOrPastItItIsNotOverIt()
        {
            Assert.False(_ground.IsOver(At(100, _runway.Width + 10)));
            Assert.False(_ground.IsOver(At(100, -_runway.Width - 10)));
            Assert.False(_ground.IsOver(At(_runway.Length + 10)));
        }

        [Fact]
        public void BeforeTheRunwayTheHeightIsThatOverTheRunwayOrOverTheGround()
        {
            PlaneState state = At(-100);
            Assert.InRange(_ground.WheelHeight(state, _wheels, true), ABOVE_THE_RUNWAY - CLOSE, ABOVE_THE_RUNWAY + CLOSE);
            Assert.Equal(ABOVE_THE_RUNWAY + DEPTH_OF_VALLEY, _ground.WheelHeight(state, _wheels, false));
        }

        /// <summary>In the game the height over the ground can be that of the terrain far below the runway.</summary>
        [Fact]
        public void OverTheRunwayTheTerrainBelowItDoesNotCount()
        {
            PlaneState state = At(500);
            state.WheelHeight += DEPTH_OF_VALLEY;
            Assert.InRange(_ground.WheelHeight(state, _wheels, true), ABOVE_THE_RUNWAY - CLOSE, ABOVE_THE_RUNWAY + CLOSE);
        }

        [Fact]
        public void OnlyTheRunwayRises()
        {
            const double SMALL = 0.2;

            double rise = SPEED * SLOPE;
            Assert.InRange(_ground.GroundRise(At(500), true), rise - SMALL, rise + SMALL);
            Assert.InRange(_ground.GroundRise(At(-100), true), rise - SMALL, rise + SMALL);
            Assert.Equal(0, _ground.GroundRise(At(-100), false));
            Assert.Equal(0, _ground.GroundRise(At(_runway.Length + 10), true));
        }
    }
}
