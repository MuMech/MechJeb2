/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using Xunit.Abstractions;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Landings without an engine, from a glide on the final up to 20 km.</summary>
    [ParallelTestMethods]
    public partial class GlideTests
    {
        private const double RUNWAY_LENGTH = 2500;
        private const double RUNWAY_WIDTH  = 60;
        private const double RUNWAY_HEIGHT = 70;

        private readonly ITestOutputHelper _output;

        public GlideTests(ITestOutputHelper output) => _output = output;

        private static readonly V3 _threshold = Globe.Place(Deg2Rad(5), Deg2Rad(-74));

        private sealed class FlatGround : ITerrain
        {
            private readonly Runway _runway;

            public FlatGround(Runway runway) => _runway = runway;

            public double HeightAt(V3 place) => _runway.HeightAt(_runway.Along(place));
        }

        private static Runway MakeRunway(RoundWorld world, double length)
        {
            V3 end = Globe.Move(_threshold, Globe.Direction(_threshold, Deg2Rad(90)), length / (world.Radius + RUNWAY_HEIGHT));
            return new Runway("test", _threshold, end, RUNWAY_HEIGHT, RUNWAY_HEIGHT, RUNWAY_WIDTH, world.Radius);
        }

        private static Plane WithoutAirbrakes(Plane plane)
        {
            plane.AirbrakeArea = 0;
            return plane;
        }

        /// <summary>
        ///     The planes that can land without an engine.  With FAR's drag the orbiter has a glide ratio of 2: see
        ///     <see cref="U9_SaysThatTheGlideIsTooSteep" />.
        /// </summary>
        internal static List<Plane> Gliders(bool far)
        {
            var planes = new List<Plane> { Fleet.Glider(), DeadFighter() };
            if (!far)
                planes.Add(Fleet.Orbiter());
            return planes;
        }

        /// <summary>A jet that ran out of fuel, with airbrakes.</summary>
        private static Plane DeadFighter()
        {
            Plane plane = Fleet.Fighter();
            plane.FullThrust   = 0;
            plane.AirbrakeArea = 1.5;
            return plane;
        }

        /// <summary>One landing, watched to its end.</summary>
        internal sealed class Landing
        {
            private const double LONGEST = 4000;

            public readonly TestFlight Flight;
            public readonly Runway     Runway;
            public readonly GlideTable Table;

            public readonly MechJebLib.Planes.Procedures.Landing Procedure;

            private readonly bool _far;

            public readonly GearClock Gear = new GearClock();

            /// <summary>At the first touchdown: how long the gear was down [s].</summary>
            public double TimeWithGear;

            public bool   Touched, TailStruck;
            public double Sink, Along, Across, Bank, OverStall, TouchdownSpeed, FirstUse = double.NaN, ShortSince = double.NaN;

            public Landing(Plane plane, bool far, RoundWorld world, V3 place, double course, double height, double tableError, double overGlideSpeed = 1,
                double runwayLength = RUNWAY_LENGTH)
            {
                Runway = MakeRunway(world, runwayLength);
                _far   = far;
                GlideTable table = SimulatedGlideTable.For(plane, far, tableError);
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
                double speed = overGlideSpeed * table.TrueSpeed(height, table.GlideSpeed(height));
                Flight = new TestFlight(plane, new FlightSetup
                {
                    Far = far, World = world, Place = place, Course = course, Height = height, Speed = speed, Ground = new FlatGround(Runway),
                    StartsLevel = overGlideSpeed > 1
                });
                bool usesFlaps = plane.HasFlaps && !far;
                Table            = usesFlaps ? SimulatedGlideTable.ForFlaps(plane) : SimulatedGlideTable.For(plane, far, tableError);
                Procedure        = new MechJebLib.Planes.Procedures.Landing(Runway, Table, false);
                Flight.Procedure = Procedure;
            }

            public void Fly(ScenarioReport report, Action<Landing>? each = null)
            {
                while (Procedure.Phase != LandingPhase.LANDED && !Flight.Lost && Flight.Simulator.Time < LONGEST)
                {
                    each?.Invoke(this);
                    double sink = Flight.Simulator.Velocity.z;
                    Flight.Tick();
                    Gear.Follow(Flight.Simulator);
                    Wheels wheels = Flight.Simulator.Wheels!;
                    if ((wheels.MainTouches || wheels.NoseTouches) && !Touched)
                        RememberTouchdown(sink);
                    TailStruck |= wheels.TailHeight < 0;
                    if (double.IsNaN(FirstUse) && Procedure.Plans > 0 && !Procedure.IsPlanning)
                        FirstUse = Procedure.Use;
                    if (double.IsNaN(ShortSince) && Procedure.Phase == LandingPhase.SHORT)
                        ShortSince = Flight.Simulator.Time;
                }

                report.Landed(Result());
            }

            private LandingResult Result() => new LandingResult
            {
                Plane          = Flight.Simulator.Plane,
                Far            = _far,
                Touched        = Touched,
                TouchdownAlong = Along,
                Sink           = Sink,
                TouchdownSpeed = TouchdownSpeed,
                StopsAt        = Runway.Along(Flight.Simulator.Place),
                Plans          = Procedure.Plans
            };

            private void RememberTouchdown(double sink)
            {
                PlaneSimulator simulator = Flight.Simulator;
                V3 wing = simulator.Attitude * V3.right;
                TimeWithGear = Gear.TimeDown;
                Touched   = true;
                Sink      = sink;
                Along     = Runway.Along(simulator.Place);
                Across    = Runway.Across(simulator.Place);
                Bank      = Rad2Deg(SafeAsin(wing.z));
                OverStall = simulator.Velocity.magnitude / Flight.Autopilot.Model.StallSpeed;
                TouchdownSpeed = simulator.Velocity.magnitude;
            }

            public bool IsGood =>
                Touched && !Flight.Lost && !TailStruck && Sink <= 1.5 && Along >= 0 && Along <= 800 && Abs(Across) <= 5 && Abs(Bank) <= 3;

            public string Describe() =>
                $"{(IsGood ? "ok " : "BAD")} use {FirstUse,5:F2} | sink {Sink,4:F2} along {Along,6:F0} across {Across,5:F1} bank {Bank,4:F1} {OverStall,4:F2} Vs"
                + $" | stops {Runway.Along(Flight.Simulator.Place),5:F0} plans {Procedure.Plans} factor {Procedure.Factor:F2} t {Flight.Simulator.Time:F0} {Procedure.Phase} short {ShortSince:F0} runway too short {Procedure.RunwayIsTooShort} lost {Flight.Lost} tail {TailStruck}";
        }

        internal static V3 PlaceFrom(RoundWorld world, double bearing, double distance) =>
            Globe.Move(_threshold, Globe.Direction(_threshold, bearing), distance / (world.Radius + RUNWAY_HEIGHT));

        /// <summary>A place from which the glide with this use ends at the runway.</summary>
        internal static double DistanceFor(Plane plane, bool far, double height, double use)
        {
            GlideTable table = SimulatedGlideTable.For(plane, far, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            var energy = new GlideEnergy(table) { EndHeight = RUNWAY_HEIGHT + 100 };
            energy.SetFinalSpeed(energy.EndHeight, 1.8 * table.StallSpeed(RUNWAY_HEIGHT));
            energy.Prepare();
            double speed = table.TrueSpeed(height, energy.GlideSpeed(height));
            double left = energy.Of(height, speed);
            double distance = 0;
            const double STEP = 200;
            double now = height;
            while (left > energy.AtTheEnd)
            {
                left     -= energy.Loss(now, 0, use) * STEP;
                now      =  energy.HeightOf(left, use, now);
                distance += STEP;
            }

            return distance;
        }

        /// <summary>
        ///     How far the plane has to fly from a start at least: the shortest way of a turn, a line and a turn to a short final.  A
        ///     turn costs more than the same way straight.  It knows nothing of the planner that is tested.
        /// </summary>
        private static double WayNeeded(Plane plane, bool far, double height, double distance, double bearing, double course)
        {
            const double COST_OF_TURNS = 1.4;
            const double SHORT_FINAL   = 3000;

            GlideTable table = SimulatedGlideTable.For(plane, far, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            var energy = new GlideEnergy(table);
            energy.Prepare();
            double firstRadius = energy.TurnRadius(height);
            double lastRadius = energy.TurnRadius(1000);

            // x along the runway, which points to the east, and y to the right of it; the final begins at (-SHORT_FINAL, 0)
            double x = distance * Sin(bearing);
            double y = -distance * Cos(bearing);
            double heading = course - 0.5 * PI;
            double shortest = double.PositiveInfinity;
            foreach (double firstSide in new[] { 1.0, -1.0 })
            {
                foreach (double lastSide in new[] { 1.0, -1.0 })
                {
                    double centreX = x - firstSide * firstRadius * Sin(heading);
                    double centreY = y + firstSide * firstRadius * Cos(heading);
                    double acrossX = -SHORT_FINAL - centreX;
                    double acrossY = lastSide * lastRadius - centreY;
                    double between = Sqrt(acrossX * acrossX + acrossY * acrossY);

                    // the line touches both circles: it leans by this from the line between their centres
                    double offset = firstSide * firstRadius - lastSide * lastRadius;
                    if (between <= Abs(offset))
                        continue;
                    double lineCourse = Atan2(acrossY, acrossX) + SafeAsin(offset / between);
                    double line = Sqrt(between * between - offset * offset);
                    double firstTurn = Clamp2Pi(firstSide * (lineCourse - heading)) * firstRadius;
                    double lastTurn = Clamp2Pi(-lastSide * lineCourse) * lastRadius;
                    shortest = Min(shortest, COST_OF_TURNS * (firstTurn + lastTurn) + line + SHORT_FINAL);
                }
            }

            return shortest;
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U1_OnTheFinal(bool far)
        {
            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U1 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                foreach (double use in new[] { 0.2, 0.5, 0.8 })
                {
                    const double HEIGHT = 2500;
                    double distance = DistanceFor(plane, far, HEIGHT, use);
                    var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
                    landing.Fly(report);
                    report.Line(plane, landing.Describe());

                    // a use over 1 is a start that is too high for the final: nothing the plane has is enough
                    const double TOO_HIGH = 1.2;
                    report.IsTrue(plane, $"use {use}", landing.IsGood || landing.FirstUse > TOO_HIGH);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>Anywhere around the runway at 5 to 20 km, no farther than a glide gets.</summary>
        private void FromAnywhere(string name, bool far, int seed, int starts, double needed, double tableError, bool airbrakes, RoundWorld world,
            double overGlideSpeed = 1, bool splitRudders = false)
        {
            var report = new ScenarioReport(_output, $"{name} far {far} seed {seed}", seed: seed);
            var random = new Random(seed);
            int good = 0;
            Plane plane = Fleet.Orbiter();
            for (int i = 0; i < starts; i++)
            {
                List<Plane> planes = Gliders(far);
                plane = planes[random.Next(planes.Count)];
                if (!airbrakes)
                    plane = WithoutAirbrakes(plane);
                plane.BrakesAreSplitRudders = splitRudders;
                double height = 5000 + 15000 * random.NextDouble();
                double farthest = DistanceFor(plane, far, height, 0.25);
                double distance = farthest * (0.15 + 0.6 * random.NextDouble());
                double bearing = TAU * random.NextDouble();
                double course = TAU * random.NextDouble();
                if (WayNeeded(plane, far, height, distance, bearing, course) > 0.8 * farthest)
                {
                    i--;
                    continue;
                }

                var landing = new Landing(plane, far, world, PlaceFrom(world, bearing, distance), course, height, tableError, overGlideSpeed);
                landing.Fly(report);
                good += landing.IsGood ? 1 : 0;
                report.Line(plane, $"h {height,5:F0} d {distance / 1000,5:F1} km at {Rad2Deg(bearing),3:F0} course {Rad2Deg(course),3:F0} {landing.Describe()}");
            }

            _output.WriteLine($"{good} of {starts} good");
            report.IsTrue(plane, $"only {good} of {starts}", good >= needed * starts);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Two starts of the last set are very high and near the runway: the straight way is too short to lose the height there, and
        ///     one with a round is too long.  The planner has no path between the two.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 1, 0.95)]
        [InlineData(false, 2, 0.95)]
        [InlineData(true, 3, 0.95)]
        [InlineData(true, 4, 0.9)]
        public void U3_FromAnywhere(bool far, int seed, double needed) =>
            FromAnywhere("U3", far, seed, 20, needed, 1, true, RoundWorld.Kerbin());

        /// <summary>The brakes are split rudders, which stay closed in the flare: the same starts and limits as with airbrakes.</summary>
        [PlaneTheory]
        [InlineData(1)]
        [InlineData(2)]
        public void F7_SplitRuddersFromAnywhere(int seed) =>
            FromAnywhere("F7", false, seed, 20, 0.95, 1, true, RoundWorld.Kerbin(), splitRudders: true);

        /// <summary>Twice as many starts as the others: a few hard touchdowns more or less decide this one.</summary>
        [PlaneTheory]
        [InlineData(false, 0.8)]
        [InlineData(false, 1.2)]
        public void U4_WrongDrag(bool far, double error) =>
            FromAnywhere($"U4 error {error}", far, 5, 40, 0.9, error, true, RoundWorld.Kerbin());

        /// <summary>A wrong table is filled in again on the way down: the measured loss stays the same, and so does the glide.</summary>
        [PlaneFact]
        public void U12_NewTableOnTheWay()
        {
            const double TABLE_ERROR = 1.3;
            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, "U12");
            foreach (Plane plane in Gliders(false))
            {
                double distance = 0.8 * DistanceFor(plane, false, 10000, 0.25);
                var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), 10000, TABLE_ERROR);
                double before = double.NaN;
                double after = double.NaN;
                landing.Fly(report, now =>
                {
                    if (!double.IsNaN(before) && double.IsNaN(after))
                        after = now.Procedure.Factor;
                    if (now.Flight.Simulator.Height > 6000 || !double.IsNaN(before))
                        return;
                    before = now.Procedure.Factor;
                    SimulatedGlideTable.Fill(now.Table, plane, false, 1);
                });
                report.Line(plane, $"factor {before:F2} before, {after:F2} after, {landing.Describe()}");
                report.AtMost(plane, "change of the loss", Abs(after / (TABLE_ERROR * before) - 1), 0.05);
                report.IsTrue(plane, "lands well", landing.IsGood);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        public void U5_WithoutAirbrakes(bool far) => FromAnywhere("U5", far, 6, 20, 0.7, 1, false, RoundWorld.Kerbin());

        /// <summary>From much more than the glide speed: that energy is mostly lost on slowing down.</summary>
        [PlaneTheory]
        [InlineData(1.5)]
        [InlineData(2)]
        public void U10_FastStart(double overGlideSpeed) =>
            FromAnywhere($"U10 speed {overGlideSpeed}", false, 8, 20, 0.9, 1, true, RoundWorld.Kerbin(), overGlideSpeed);

        [PlaneTheory]
        [InlineData(false)]
        public void U7_LargePlanet(bool far) => FromAnywhere("U7", far, 7, 20, 0.95, 1, true, RoundWorld.LargeKerbin());

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U6_OutOfReach(bool far)
        {
            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U6 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                const double HEIGHT = 5000;
                double distance = 1.5 * DistanceFor(plane, far, HEIGHT, 0);
                var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(200), distance), Deg2Rad(20), HEIGHT, 1);
                landing.Fly(report);
                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "doesn't say so", landing.ShortSince < 5);
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
                report.AtMost(plane, "sink", landing.Sink, 3);
                report.AtMost(plane, "bank", Abs(landing.Bank), 3);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     Looking for a path is spread over the physics steps, so that none of them takes long.  The plane flies on meanwhile, so
        ///     it can't take long either.
        /// </summary>
        [PlaneFact]
        public void U11_PlansInManySteps()
        {
            const double LONGEST_SEARCH = 5;
            RoundWorld world = RoundWorld.LargeKerbin();
            var report = new ScenarioReport(_output, "U11");
            foreach (double height in new[] { 5000.0, 9000, 15000 })
            {
                foreach (Plane plane in Gliders(false))
                {
                    double distance = 0.4 * DistanceFor(plane, false, height, 0.25);
                    var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(200), distance), Deg2Rad(300), height, 1);
                    double begin = 0;
                    double longest = 0;
                    landing.Fly(report, now =>
                    {
                        double time = now.Flight.Simulator.Time;
                        if (now.Procedure.IsPlanning)
                            longest = Max(longest, time - begin);
                        else
                            begin = time;
                    });
                    report.Line(plane, $"h {height,5:F0} longest search {longest:F2} s, {landing.Describe()}");
                    report.IsTrue(plane, "plans in one step", longest > 0);
                    report.AtMost(plane, "longest search", longest, LONGEST_SEARCH);
                }
            }

            report.AssertAllPassed();
        }

        [PlaneFact]
        public void U9_SaysThatTheGlideIsTooSteep()
        {
            RoundWorld world = RoundWorld.Kerbin();
            const double HEIGHT = 5000;
            var landing = new Landing(Fleet.Orbiter(), true, world, PlaceFrom(world, Deg2Rad(200), 8000), Deg2Rad(20), HEIGHT, 1);
            bool saidSo = false;
            landing.Fly(new ScenarioReport(_output, "U9"), now => saidSo |= now.Procedure.IsTooSteep);
            _output.WriteLine(landing.Describe());
            Assert.True(saidSo);
        }
    }
}
