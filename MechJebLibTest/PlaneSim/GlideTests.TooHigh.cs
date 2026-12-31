/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Glides that begin where every way to the runway is too short, or needs a round that is too long.</summary>
    public partial class GlideTests
    {
        /// <summary>The gliders, and a jet with airbrakes so large that it dives when they are open.</summary>
        private static List<Plane> GlidersAndADivingOne(bool far)
        {
            List<Plane> planes = Gliders(far);
            Plane diving = DeadFighter();
            diving.AirbrakeArea = 6;
            planes.Add(diving);
            return planes;
        }

        /// <summary>
        ///     Low over the middle of the runway and across it there is no way to land on it.  The plane comes down beside it, and has
        ///     pulled out of its dive by then.  The airbrakes open once for the dive and shut once at its end.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U42_PullsOutWithoutAPlan(bool far)
        {
            const double MOST_SINK     = 3;
            const int    MOST_SWITCHES = 2;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U42 far {far}");
            V3 place = PlaceFrom(world, Deg2Rad(90), 0.5 * RUNWAY_LENGTH);
            foreach (Plane plane in GlidersAndADivingOne(far))
            {
                foreach (double overTheRunway in new[] { 500.0, 800, 1200, 1800 })
                {
                    var landing = new Landing(plane, far, world, place, Deg2Rad(20), RUNWAY_HEIGHT + overTheRunway, 1);
                    double mostSink = 0;
                    double pulledOutAt = double.NaN;
                    int switches = 0;
                    bool wereOpen = false;
                    landing.Fly(report, now =>
                    {
                        mostSink = Max(mostSink, now.Flight.Simulator.Velocity.z);
                        if (double.IsNaN(pulledOutAt) && now.Procedure.Phase == LandingPhase.FLARE)
                            pulledOutAt = now.Flight.Simulator.Height - RUNWAY_HEIGHT;

                        bool isWithoutAPlan = now.Procedure.Phase == LandingPhase.TO_THE_FINAL && now.Procedure.Plan == null;
                        bool areOpen = now.Procedure.Configuration!.Value.Airbrakes > 0;
                        if (isWithoutAPlan && areOpen != wereOpen)
                            switches++;
                        wereOpen = areOpen;
                    });
                    report.Line(plane, $"airbrakes {plane.AirbrakeArea,3:F1} m² from {overTheRunway,4:F0} m: sinks at up to {mostSink:F0} m/s, flares from {pulledOutAt:F0} m, {switches} switches, {landing.Describe()}");
                    report.IsTrue(plane, $"lost from {overTheRunway:F0} m", !landing.Flight.Lost && landing.Touched);
                    report.AtMost(plane, $"sink from {overTheRunway:F0} m", landing.Sink, MOST_SINK);
                    report.AtMost(plane, $"switches of the airbrakes from {overTheRunway:F0} m", switches, MOST_SWITCHES);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     A plateau far before the runway, higher than the path of the plan there.  The plane comes down on it from a dive that loses
        ///     what it has too much of, and has pulled out by then.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U54_PullsOutOverHighGroundWithAPlan(bool far)
        {
            const double HEIGHT    = 7000;
            const double USE       = 0.9;
            const double MOST_SINK = 3;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U54 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                foreach (double below in new[] { 1000.0, 1500, 2500 })
                {
                    double distance = DistanceFor(plane, far, HEIGHT, USE);
                    var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
                    landing.Flight.Simulator.Ground = new Plateau(HEIGHT - below);
                    double mostSink = 0;
                    bool hadAPlan = false;
                    double pulledOutAt = double.NaN;
                    landing.Fly(report, now =>
                    {
                        PlaneSimulator simulator = now.Flight.Simulator;
                        mostSink = Max(mostSink, simulator.Velocity.z);
                        if (now.Procedure.Phase == LandingPhase.TO_THE_FINAL)
                            hadAPlan = now.Procedure.Plan != null;
                        if (double.IsNaN(pulledOutAt) && now.Procedure.Phase == LandingPhase.FLARE)
                            pulledOutAt = simulator.Height - HEIGHT + below;
                    });
                    report.Line(plane, $"airbrakes {plane.AirbrakeArea,3:F1} m², {below,4:F0} m over the plateau: a plan {hadAPlan}, sinks at up to {mostSink:F0} m/s, flares from {pulledOutAt:F0} m, {landing.Describe()}");
                    report.IsTrue(plane, $"lost from {below:F0} m", !landing.Flight.Lost && landing.Touched);
                    report.AtMost(plane, $"sink from {below:F0} m", landing.Sink, MOST_SINK);
                }
            }

            report.AssertAllPassed();
        }

        private sealed class Plateau : ITerrain
        {
            private readonly double _height;

            public Plateau(double height) => _height = height;

            public double HeightAt(V3 place) => _height;
        }

        /// <summary>
        ///     Out of its dive the plane sinks slower, and by its sink alone it would have the height for another one.  It doesn't open the
        ///     airbrakes again.
        /// </summary>
        [PlaneFact]
        public void U44_EndsItsDiveOnce()
        {
            RoundWorld world = RoundWorld.Kerbin();
            Runway runway = MakeRunway(world, RUNWAY_LENGTH);
            Plane plane = DeadFighter();
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            var flight = new TestFlight(plane, new FlightSetup { World = world, Place = PlaceFrom(world, Deg2Rad(90), 0), Height = RUNWAY_HEIGHT + 900 });

            var planner = new LandingPlanner(runway, table, new TouchdownPredictor(runway, table));

            // without the two for a plane with an engine
            var phase = new FlyToTheFinal(table, planner, null!, null!, new GlideSpeedHold(table));
            var landing = new LandingContext(runway, table) { Autopilot = flight.Autopilot, IsTooHigh = true };
            phase.Start(flight.Adapter.ReadState(), landing);

            // from 900 m, 60 m/s is 15 seconds
            Assert.Equal(1, AirbrakesAt(50));
            Assert.Equal(0, AirbrakesAt(61));
            Assert.Equal(0, AirbrakesAt(59));
            Assert.Equal(0, AirbrakesAt(20));

            phase.Start(flight.Adapter.ReadState(), landing);
            Assert.Equal(1, AirbrakesAt(50));

            double AirbrakesAt(double sink)
            {
                PlaneState state = flight.Adapter.ReadState();
                state.WheelHeight = 900;
                state.Velocity.z  = sink;
                GuidanceTargets targets = default;
                phase.Fly(state, new FlightAngles(state), landing, ref targets);
                return landing.Configuration.Airbrakes;
            }
        }

        /// <summary>
        ///     Over the start of the runway and away from it, too high for a way straight in and mostly too low for a round.  It has no plan
        ///     yet, and stays near the runway until it has one.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U43_StartsInTheGap(bool far)
        {
            const double START = 1500;

            // It has to turn round first, and from low down that takes all its height.  A quarter of a turn ends 1.4 radii from where it
            // began, and a half one 2.
            const double MOST_RADII = 1.4;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U43 far {far}");
            List<Plane> planes = Gliders(far);
            planes.Add(WithoutAirbrakes(Fleet.Glider()));
            foreach (Plane plane in planes)
            {
                foreach (double overTheRunway in new[] { 1500.0, 2500, 3500, 5000 })
                {
                    V3 place = PlaceFrom(world, Deg2Rad(270), START);
                    var landing = new Landing(plane, far, world, place, Deg2Rad(270), RUNWAY_HEIGHT + overTheRunway, 1);
                    double tooHighFor = 0;
                    double timeBefore = 0;
                    landing.Fly(report, now =>
                    {
                        double time = now.Flight.Simulator.Time;
                        if (now.Procedure.IsTooHigh && now.Procedure.Plan == null)
                            tooHighFor += time - timeBefore;
                        timeBefore = time;
                    });
                    double beyondTheEnds = Max(Max(-landing.Along, landing.Along - RUNWAY_LENGTH), 0);
                    double away = Sqrt(beyondTheEnds * beyondTheEnds + landing.Across * landing.Across);
                    double radius = TurnRadiusOf(landing.Table, RUNWAY_HEIGHT + overTheRunway);
                    report.Line(plane, $"from {overTheRunway,4:F0} m: {tooHighFor,3:F0} s without a plan, {away:F0} m away, turns with {radius:F0} m, {landing.Describe()}");
                    report.IsTrue(plane, $"lost from {overTheRunway:F0} m", !landing.Flight.Lost && landing.Touched);
                    report.AtMost(plane, $"away from {overTheRunway:F0} m", away, START + MOST_RADII * radius);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>Of the tightest turn that the plane glides in there [m].</summary>
        private static double TurnRadiusOf(GlideTable table, double height)
        {
            var energy = new GlideEnergy(table);
            energy.Prepare();
            return energy.TurnRadius(height);
        }
    }
}
