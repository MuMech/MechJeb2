/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Paths over the round world, and the ground below.</summary>
    [ParallelTestMethods]
    public class NavigationTests
    {
        private const double HEIGHT       = 1000;
        private const double PHYSICS_STEP = 0.02;

        private readonly ITestOutputHelper _output;

        public NavigationTests(ITestOutputHelper output) => _output = output;

        private static readonly V3 _start = Globe.Place(Deg2Rad(30), Deg2Rad(10));

        private static TestFlight Flight(Plane plane, bool far, RoundWorld world)
        {
            var flight = new TestFlight(plane, new FlightSetup { Far = far, World = world, Place = _start, Height = HEIGHT });
            flight.Targets.Vertical = VerticalMode.HEIGHT;
            return flight;
        }

        private static double TurnRadius(TestFlight flight) =>
            flight.StartSpeed * flight.StartSpeed / (PlaneSimulator.GRAVITY * Tan(flight.Autopilot.TurnBank));

        private static PathPlanner PlannerFor(TestFlight flight, RoundWorld world) =>
            new PathPlanner(TurnRadius(flight), world.Radius + HEIGHT);

        /// <summary>The plane starts to the north.</summary>
        private static PathPoint StartPoint => new PathPoint(_start, Globe.North(_start));

        private static V3 Offset(double north, double east, RoundWorld world)
        {
            double length = Sqrt(north * north + east * east);
            return Globe.Move(_start, Globe.Direction(_start, Atan2(east, north)), length / (world.Radius + HEIGHT));
        }

        /// <summary>Hills in a line from west to east, across the way of a plane that flies north.</summary>
        private sealed class Ridge : ITerrain
        {
            public const double DISTANCE = 25000;
            public const double TOP      = HEIGHT + 300;

            private const double HALF_WIDTH = 5000;

            private readonly double _planetRadius;

            public Ridge(double planetRadius) => _planetRadius = planetRadius;

            public double HeightAt(V3 place)
            {
                double north = _planetRadius * (Globe.Latitude(place) - Globe.Latitude(_start));
                return TOP * Max(0, 1 - Abs(north - DISTANCE) / HALF_WIDTH);
            }
        }

        /// <summary>Flies a path, and keeps how far to the right of it the plane was at each step [m].</summary>
        private static List<double> FlyPath(TestFlight flight, PathFollower follower, double longest)
        {
            var crossTrack = new List<double>();
            flight.Guidance = (in PlaneState state, ref GuidanceTargets targets) =>
            {
                follower.Update(state, flight.Autopilot.TurnLead, ref targets);
                crossTrack.Add(follower.CrossTrack);
            };
            double end = flight.Simulator.Time + longest;
            while (flight.Simulator.Time < end && !follower.IsDone && !flight.Lost)
                flight.Tick();
            return crossTrack;
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void N1_JoinALine(bool far)
        {
            var report = new ScenarioReport(_output, $"N1 far {far}");
            RoundWorld world = RoundWorld.Kerbin();
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                // the plane flies to the north towards a line to the east, far enough away for its turn
                TestFlight flight = Flight(plane, far, world);
                double away = Max(2000, 1.5 * TurnRadius(flight));
                var follower = new PathFollower();
                follower.Start(new[] { PathLeg.Line(Offset(away, 0, world), Offset(away, 60000, world)) });

                List<double> crossTrack = FlyPath(flight, follower, 150);

                double overshoot = -crossTrack.Min() / TurnRadius(flight);
                double error = crossTrack.Skip(crossTrack.Count - 100).Average();
                report.Line(plane, $"overshoot {100 * overshoot,5:F1} % of {TurnRadius(flight),5:F0} m  error {error,6:F2} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "overshoot", overshoot, 0.05);
                report.AtMost(plane, "error", Abs(error), 5);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void N2_ClosedRoute(bool far)
        {
            var report = new ScenarioReport(_output, $"N2 far {far}");
            RoundWorld world = RoundWorld.Kerbin();
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                TestFlight flight = Flight(plane, far, world);
                double radius = TurnRadius(flight);
                var waypoints = new[]
                {
                    Offset(6 * radius, 0, world), Offset(6 * radius, 7 * radius, world), Offset(0, 5 * radius, world), _start
                };
                var follower = new PathFollower();
                follower.Start(PlannerFor(flight, world).Route(StartPoint, waypoints, new List<int>(), out PathPoint _));

                var nearest = waypoints.Select(_ => double.PositiveInfinity).ToArray();
                double most = 0;
                flight.Guidance = (in PlaneState state, ref GuidanceTargets targets) =>
                {
                    follower.Update(state, flight.Autopilot.TurnLead, ref targets);
                    most = Max(most, Abs(follower.CrossTrack));
                    bool leftTheStart = state.Time > 20;
                    for (int i = 0; i < waypoints.Length && leftTheStart; i++)
                        nearest[i] = Min(nearest[i], (world.Radius + HEIGHT) * Globe.Angle(waypoints[i], state.Place));
                };
                while (!follower.IsDone && !flight.Lost && flight.Simulator.Time < 3000)
                    flight.Tick();

                double farthest = nearest.Max() / radius;
                double heightError = flight.Record.Max(s => Abs(s.Height - HEIGHT));
                report.Line(plane, $"passes at {string.Join(" ", nearest.Select(d => $"{d,5:F1}"))} m, turn radius {radius,5:F0} m, beside the path {most,5:F1} m, height {heightError,4:F1} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.IsTrue(plane, "not at the end", follower.IsDone);
                report.AtMost(plane, "farthest pass in turn radii", farthest, 0.25);
                report.AtMost(plane, "height error", heightError, 15);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void N3_Holding(bool far)
        {
            const double LEG_TIME = 60;
            var report = new ScenarioReport(_output, $"N3 far {far}");
            RoundWorld world = RoundWorld.Kerbin();
            int entry = 0;
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            foreach (int _ in new[] { 1, 2 })
            {
                // each plane has two of the eight directions to come from
                double from = Deg2Rad(45 * (entry++ % 8));
                TestFlight flight = Flight(plane, far, world);
                double radius = TurnRadius(flight);
                double leg = LEG_TIME * flight.StartSpeed;
                V3 place = Offset(8 * radius, 0, world);
                var fix = new PathPoint(place, Globe.Direction(place, from));
                List<PathLeg> legs = PlannerFor(flight, world).Holding(StartPoint, fix, leg, true, out int first);
                var follower = new PathFollower();
                follower.Start(legs, first);

                double round = 2 * LEG_TIME + TAU * radius / flight.StartSpeed;
                double toThePattern = 0;
                for (int i = 0; i < first; i++)
                    toThePattern += legs[i].Length(world.Radius + HEIGHT) / flight.StartSpeed;
                List<double> crossTrack = FlyPath(flight, follower, toThePattern + 3 * round);

                double worst = crossTrack.Skip((int)((toThePattern + round) / flight.Simulator.Step)).Max(d => Abs(d));
                report.Line(plane, $"fix to {Rad2Deg(from),3:F0} deg, lead {flight.Autopilot.TurnLead,4:F1} s, beside the pattern {worst,5:F1} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.AtMost(plane, "beside the pattern", worst, 50);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void N4_FarAway(bool large)
        {
            const double LENGTH = 500000;
            var report = new ScenarioReport(_output, $"N4 large planet {large}");
            RoundWorld world = large ? RoundWorld.LargeKerbin() : RoundWorld.Kerbin();
            foreach (Plane plane in new[] { Fleet.Fighter(), Fleet.Airliner() })
            {
                TestFlight flight = Flight(plane, false, world);
                V3 target = Globe.Move(_start, Globe.Direction(_start, Deg2Rad(60)), LENGTH / (world.Radius + HEIGHT));
                var follower = new PathFollower();
                follower.Start(PlannerFor(flight, world).Route(StartPoint, new[] { target }, new List<int>(), out PathPoint _));
                flight.Targets.Speed = 280;

                double worst = 0;
                double miss = double.PositiveInfinity;
                flight.Guidance = (in PlaneState state, ref GuidanceTargets targets) =>
                {
                    follower.Update(state, flight.Autopilot.TurnLead, ref targets);
                    miss = Min(miss, (world.Radius + HEIGHT) * Globe.Angle(state.Place, target));
                    bool isSettled = state.Time > 120;
                    if (isSettled)
                        worst = Max(worst, Abs(follower.CrossTrack));
                };
                while (!follower.IsDone && !flight.Lost && flight.Simulator.Time < 1.2 * LENGTH / 280)
                    flight.Tick();

                double heightError = Abs(flight.Simulator.Height - HEIGHT);
                report.Line(plane, $"beside the line {worst,5:F2} m, at the target {miss,5:F1} m, height {heightError,4:F2} m");
                report.IsTrue(plane, "not at the end", follower.IsDone);
                report.AtMost(plane, "beside the line", worst, 10);
                report.AtMost(plane, "at the target", miss, 10);
                report.AtMost(plane, "height error", heightError, 2);
            }

            report.AssertAllPassed();
        }

        /// <summary>The ridge is higher than the plane should fly: it climbs in time, and comes down again behind it.</summary>
        [PlaneFact]
        public void ARouteClimbsOverARidge()
        {
            const double WAYPOINT        = 50000;
            const double LEAST_CLEARANCE = 50;

            var report = new ScenarioReport(_output, "route over a ridge");
            RoundWorld world = RoundWorld.Kerbin();
            foreach (Plane plane in new[] { Fleet.Airliner(), Fleet.Fighter(), Fleet.Prop() })
            {
                TestFlight flight = Flight(plane, false, world);
                var ridge = new Ridge(world.Radius);
                var route = new RouteFlight(new[] { Offset(WAYPOINT, 0, world) });
                var onTheWay = new RouteTerrain(ridge);
                onTheWay.Start();
                double lowest = double.PositiveInfinity;
                double highest = 0;
                flight.Guidance = (in PlaneState state, ref GuidanceTargets targets) =>
                {
                    route.Update(state, flight.Autopilot, ref targets);
                    onTheWay.Update(state, route.Path);
                    targets.Height = Max(HEIGHT, onTheWay.LeastHeight);
                    lowest         = Min(lowest, state.Height - ridge.HeightAt(state.Place));
                    highest        = Max(highest, state.Height);
                };
                while (!flight.Lost && !route.IsHolding && flight.Simulator.Time < 3000)
                    flight.Tick();

                double heightError = Abs(flight.Simulator.Height - HEIGHT);
                report.Line(plane, $"at least {lowest:F0} m over the ground, {highest:F0} m at most, at the waypoint off by {heightError:F1} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.IsTrue(plane, "doesn't get there", route.IsHolding);
                report.IsTrue(plane, $"only {lowest:F0} m over the ground", lowest >= LEAST_CLEARANCE);
                report.AtMost(plane, "height at the waypoint", heightError, 5);
            }

            report.AssertAllPassed();
        }

        /// <summary>The whole procedure: three waypoints while the plane speeds up by half, then two rounds at the last one.</summary>
        /// <param name="askedSpeed">Over the speed at the start.  The slow one is too low to be safe, and leaves little bank for the turns.</param>
        [PlaneTheory]
        [InlineData(1.5)]
        [InlineData(0.5)]
        public void ARouteEndsInAHoldingPattern(double askedSpeed)
        {
            var report = new ScenarioReport(_output, $"route at {askedSpeed} of the speed");
            RoundWorld world = RoundWorld.Kerbin();
            foreach (Plane plane in new[] { Fleet.Airliner(), Fleet.Fighter() })
            {
                TestFlight flight = Flight(plane, false, world);
                double radius = TurnRadius(flight);
                var waypoints = new[]
                {
                    Offset(10 * radius, 0, world), Offset(10 * radius, 15 * radius, world), Offset(-5 * radius, 15 * radius, world)
                };
                var route = new RouteFlight(waypoints);
                var nearest = waypoints.Select(_ => double.PositiveInfinity).ToArray();
                double holdingSince = double.PositiveInfinity;
                double beside = 0;
                flight.Targets.Speed = askedSpeed * flight.StartSpeed;
                flight.Guidance = (in PlaneState state, ref GuidanceTargets targets) =>
                {
                    route.Update(state, flight.Autopilot, ref targets);
                    for (int i = 0; i < waypoints.Length; i++)
                        nearest[i] = Min(nearest[i], (world.Radius + HEIGHT) * Globe.Angle(waypoints[i], state.Place));
                    if (route.IsHolding && double.IsPositiveInfinity(holdingSince))
                        holdingSince = state.Time;
                    if (state.Time > holdingSince + 60)
                        beside = Max(beside, Abs(route.CrossTrack));
                };
                while (!flight.Lost && flight.Simulator.Time < Min(holdingSince + 500, 3000))
                    flight.Tick();

                report.Line(plane, $"passes at {string.Join(" ", nearest.Select(d => $"{d,5:F1}"))} m, holds from {holdingSince:F0} s, beside the pattern {beside:F1} m");
                report.IsTrue(plane, "lost", !flight.Lost);
                report.IsTrue(plane, "doesn't hold", route.IsHolding);
                report.AtMost(plane, "farthest pass in turn radii", nearest.Max() / radius, 0.25);
                report.AtMost(plane, "beside the pattern", beside, 50);
            }

            report.AssertAllPassed();
        }
    }
}
