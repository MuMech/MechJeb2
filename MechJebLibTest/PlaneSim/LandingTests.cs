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
using LandingProcedure = MechJebLib.Planes.Procedures.Landing;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Landings with the engine, down to a stop.</summary>
    [ParallelTestMethods]
    public partial class LandingTests
    {
        /// <summary>With FAR the planes land at up to 140 m/s, and need more to stop than the brakes can do in 2500 m.</summary>
        private const double RUNWAY_LENGTH     = 2500;
        private const double FAR_RUNWAY_LENGTH = 4000;
        private const double RUNWAY_WIDTH  = 60;
        private const double RUNWAY_HEIGHT = 70;

        private readonly ITestOutputHelper _output;

        public LandingTests(ITestOutputHelper output) => _output = output;

        private static readonly RoundWorld _world = RoundWorld.Kerbin();
        private static readonly V3         _threshold = Globe.Place(Deg2Rad(5), Deg2Rad(-74));

        /// <summary>The runway's height goes on past its ends.</summary>
        private sealed class GroundAroundRunway : ITerrain
        {
            private readonly Runway _runway;

            public GroundAroundRunway(Runway runway) => _runway = runway;

            public double HeightAt(V3 place) => _runway.HeightAt(_runway.Along(place));
        }

        internal static Runway MakeRunway(bool far, double course = 90, double height = RUNWAY_HEIGHT, double slope = 0, double? itsLength = null)
        {
            double length = itsLength ?? (far ? FAR_RUNWAY_LENGTH : RUNWAY_LENGTH);
            V3 end = Globe.Move(_threshold, Globe.Direction(_threshold, Deg2Rad(course)), length / (_world.Radius + height));
            return new Runway("test", _threshold, end, height, height + slope * length, RUNWAY_WIDTH, _world.Radius);
        }

        /// <summary>One landing, watched to its end.</summary>
        internal sealed class Landing
        {
            private const double LONGEST = 3000;

            /// <summary>[deg]</summary>
            private const double USUAL_GLIDE_ANGLE = 3;

            /// <summary>The touchdown may be this far from the aim, or this many seconds of flight.</summary>
            private const double FARTHEST_ALONG = 150;
            private const double SECONDS_ALONG  = 2;

            public readonly TestFlight       Flight;
            public readonly LandingProcedure Procedure;
            public readonly Runway           Runway;

            private readonly bool _far;

            /// <summary>Null for a table that stays as it is.</summary>
            private GlideTableKeeper? _tables;

            // at the touchdown: along the runway from its threshold [m]
            private double _touchdownAlong;

            /// <summary>[m/s]</summary>
            public double TouchdownSpeed;

            public bool   Touched, TailStruck;

            public readonly GearClock Gear = new GearClock();

            /// <summary>At the first touchdown: how long the gear was down.  0 when it was up [s].</summary>
            public double TimeWithGear;

            /// <summary>Set by a test that has seen enough.</summary>
            public bool EndsHere;

            /// <summary>Set by a test in which FAR gives no loads any more.</summary>
            public bool TableIsFrozen;

            public double Sink,    Along, Across, Bank, SpeedError, PitchAngle, NoseSink, FarthestAcross, LowestInGoAround = double.PositiveInfinity;

            /// <summary>In speeds of the approach.</summary>
            public double FastestInGoAround;

            public int    Bounces;

            public Landing(Plane plane, bool far, Runway runway, V3 place, double course, double height, double speedOverStall = 1.5,
                ITerrain? ground = null, double glideAngle = USUAL_GLIDE_ANGLE, GlideTable? table = null)
            {
                Runway = runway;
                _far   = far;

                // the landing before may have left them out
                plane.FlapsOut = false;
                Flight = new TestFlight(plane, new FlightSetup
                {
                    Far = far, World = _world, Place = place, Course = course, Height = height,
                    Ground = ground ?? new GroundAroundRunway(runway),
                    SpeedOverStall = speedOverStall
                });
                Procedure        = new LandingProcedure(runway, table ?? RightTable(plane), true, Deg2Rad(glideAngle));
                Flight.Procedure = Procedure;
            }

            /// <summary>FAR knows the loads for the flaps as they are only, so that table is filled again when they have moved.</summary>
            private GlideTable RightTable(Plane plane)
            {
                if (!plane.HasFlaps)
                    return SimulatedGlideTable.For(plane, _far, 1);
                if (!_far)
                    return SimulatedGlideTable.ForFlaps(plane);

                _tables = new GlideTableKeeper(false, true);
                SimulatedGlideTable.Fill(_tables.Next, plane, true, 1);
                _tables.TakeNext(0, Flight.Simulator.Height);
                return _tables.Table;
            }

            /// <summary>As the module does it in the game.</summary>
            private void KeepTheTable()
            {
                if (_tables == null || TableIsFrozen)
                    return;

                PlaneSimulator simulator = Flight.Simulator;
                _tables.Follow(simulator.Time, simulator.Height, Flight.Autopilot.Flaps.Present);
                bool mayTakeAnother = Procedure.SpeedsMayChange && !Procedure.IsPlanning;
                if (!_tables.NeedsLoads(simulator.Time) || !mayTakeAnother)
                    return;

                SimulatedGlideTable.Fill(_tables.Next, simulator.Plane, true, 1);
                _tables.TakeNext(simulator.Time, simulator.Height);
            }

            public bool HasStopped => Procedure.Phase == LandingPhase.LANDED;

            public void Fly(ScenarioReport report, Action<Landing>? each = null)
            {
                bool wasTouching = false;
                bool noseTouched = false;
                while (!HasStopped && !EndsHere && !Flight.Lost && Flight.Simulator.Time < LONGEST)
                {
                    each?.Invoke(this);
                    KeepTheTable();
                    double sink = Flight.Simulator.Velocity.z;
                    double noseRate = Flight.Simulator.Rate.y;
                    Flight.Tick();

                    Wheels wheels = Flight.Simulator.Wheels!;
                    bool touches = wheels.MainTouches || wheels.NoseTouches;
                    Gear.Follow(Flight.Simulator);
                    if (touches && !Touched)
                        RememberTouchdown(sink);
                    if (touches && !wasTouching && Touched)
                        Bounces++;
                    if (wheels.NoseTouches && !noseTouched)
                    {
                        noseTouched = true;
                        NoseSink    = -noseRate * wheels.Shape.Wheelbase;
                    }

                    wasTouching =  touches;
                    TailStruck  |= wheels.TailHeight < 0;
                    if (Touched)
                        FarthestAcross = Max(FarthestAcross, Abs(Runway.Across(Flight.Simulator.Place)));
                    if (Procedure.Phase == LandingPhase.GO_AROUND)
                    {
                        PlaneState state = Flight.Adapter.ReadState();
                        double equivalentSpeed = state.Velocity.magnitude * Sqrt(state.Density / AirState.REFERENCE_DENSITY);
                        LowestInGoAround  = Min(LowestInGoAround, wheels.LowestHeight);
                        FastestInGoAround = Max(FastestInGoAround, equivalentSpeed / Procedure.ApproachSpeed);
                    }
                }

                if (Procedure.GoArounds > 0)
                    report.IsTrue(Flight.Simulator.Plane, "the game would disengage on the ground", !Flight.WouldDisengage);
                report.Landed(Result());
            }

            private LandingResult Result() => new LandingResult
            {
                Plane          = Flight.Simulator.Plane,
                Far            = _far,
                Touched        = Touched,
                TouchdownAlong = _touchdownAlong,
                Sink           = Sink,
                TouchdownSpeed = TouchdownSpeed,
                StopsAt        = Runway.Along(Flight.Simulator.Place),
                GoArounds      = Procedure.GoArounds
            };

            private void RememberTouchdown(double sink)
            {
                PlaneSimulator simulator = Flight.Simulator;
                V3 nose = simulator.Attitude * V3.forward;
                V3 wing = simulator.Attitude * V3.right;
                double equivalent = simulator.Velocity.magnitude * Sqrt(Atmosphere.At(simulator.Height).Density / Atmosphere.At(0).Density);
                double groundSpeed = Sqrt(simulator.Velocity.x * simulator.Velocity.x + simulator.Velocity.y * simulator.Velocity.y);

                TimeWithGear    = Gear.TimeDown;
                _touchdownAlong = Runway.Along(simulator.Place);
                TouchdownSpeed  = simulator.Velocity.magnitude;

                Touched    = true;
                Sink       = sink + Runway.Slope * groundSpeed;
                Along      = Runway.Along(simulator.Place) - Procedure.Aim;
                Across     = Runway.Across(simulator.Place);
                Bank       = Rad2Deg(SafeAsin(wing.z));
                PitchAngle = Rad2Deg(SafeAsin(-nose.z));
                SpeedError = equivalent / Procedure.TouchdownSpeed - 1;
            }

            /// <summary>Over the touchdown speed.  A plane with little drag floats, and comes in at the safe speed if that is higher.</summary>
            private const double FASTEST_TOUCHDOWN = 0.12;

            public double AlongLimit => Max(FARTHEST_ALONG, SECONDS_ALONG * Procedure.TouchdownSpeed);

            public bool IsWithinLimits =>
                Touched && Sink <= 1.5 && Abs(Along) <= AlongLimit && Abs(Across) <= 5 && Abs(Bank) <= 3 && Abs(SpeedError) <= FASTEST_TOUCHDOWN;

            public string Describe() =>
                $"sink {Sink,4:F2} along {Along,6:F0} across {Across,5:F1} bank {Bank,4:F1} pitch {PitchAngle,4:F1} V {100 * SpeedError,5:F1} % of {Procedure.TouchdownSpeed,3:F0}"
                + $" | nose {NoseSink,4:F2} beside {FarthestAcross,4:F1} stops {Runway.Along(Flight.Simulator.Place),5:F0} touches {Bounces} rounds {Procedure.GoArounds} {Procedure.LastReason} {Procedure.Phase}";

            /// <summary>For a plane that may touch down anywhere, but not faster than in any other landing.</summary>
            public void CheckTheSpeed(ScenarioReport report) =>
                report.AtMost(Flight.Simulator.Plane, "touchdown speed error", SpeedError, FASTEST_TOUCHDOWN);

            public void CheckAll(ScenarioReport report)
            {
                Plane plane = Flight.Simulator.Plane;
                report.IsTrue(plane, "lost", !Flight.Lost);
                report.IsTrue(plane, "tail strike", !TailStruck);
                report.IsTrue(plane, "never stopped", HasStopped);
                report.AtMost(plane, "sink", Sink, 1.5);
                report.AtMost(plane, "along", Abs(Along), AlongLimit);
                report.AtMost(plane, "across", Abs(Across), 5);
                report.AtMost(plane, "bank", Abs(Bank), 3);
                report.AtMost(plane, "speed error", Abs(SpeedError), FASTEST_TOUCHDOWN);
                report.AtMost(plane, "nose wheel sink", NoseSink, 1);
                report.AtMost(plane, "beside the line on the ground", FarthestAcross, 5);
                report.AtMost(plane, "stopping place", Runway.Along(Flight.Simulator.Place), Runway.Length);
            }
        }

        internal static Landing OnFinal(Plane plane, bool far, Runway runway, double distance = 9000, double glideAngle = 3,
            GlideTable? table = null, ITerrain? ground = null)
        {
            V3 place = runway.PlaceAt(-distance);
            double height = runway.StartHeight + 300;
            return new Landing(plane, far, runway, place, runway.Course(place), height, 1.4, ground, glideAngle, table);
        }

        /// <summary>From before the final, with the level part of it, down to a stop.  L6 is in the same flight.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L1_Final(bool far)
        {
            var report = new ScenarioReport(_output, $"L1 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far), 15000);
                landing.Fly(report);
                report.Line(plane, landing.Describe());
                landing.CheckAll(report);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false, 1)]
        [InlineData(false, 2)]
        [InlineData(true, 3)]
        [InlineData(true, 4)]
        public void L2_FromAnywhere(bool far, int seed)
        {
            const int STARTS = 13;
            var report = new ScenarioReport(_output, $"L2 far {far} seed {seed}", seed: seed);
            var random = new Random(seed);
            List<Plane> planes = ScenarioReport.PoweredPlanes(far).ToList();
            int good = 0;
            for (int i = 0; i < STARTS; i++)
            {
                Plane plane = planes[random.Next(planes.Count)];
                Runway runway = MakeRunway(far, 360 * random.NextDouble());
                double away = (5000 + 25000 * random.NextDouble()) / (_world.Radius + RUNWAY_HEIGHT);
                V3 place = Globe.Move(_threshold, Globe.Direction(_threshold, TAU * random.NextDouble()), away);
                double height = RUNWAY_HEIGHT + 400 + 2600 * random.NextDouble();
                var landing = new Landing(plane, far, runway, place, TAU * random.NextDouble(), height);
                landing.Fly(report);

                bool isGood = landing.HasStopped && landing.IsWithinLimits;
                good += isGood ? 1 : 0;
                report.Line(plane, (isGood ? "" : "NOT GOOD ") + landing.Describe());
                report.IsTrue(plane, "crashed", !landing.Flight.Lost && landing.Sink < 5 && !landing.TailStruck);
            }

            report.IsTrue(planes[0], $"only {good} of {STARTS} good", good >= STARTS - 1);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Pushed 40 m aside at a height of 50 m, it goes around.  The propeller plane barely climbs, so it steers back and lands.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L3_PushedAside(bool far)
        {
            var report = new ScenarioReport(_output, $"L3 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                bool pushed = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (pushed || simulator.Wheels!.LowestHeight > 50 || simulator.Time < 1)
                        return;
                    pushed = true;
                    simulator.Shift(Globe.RightOf(simulator.Place, now.Runway.DirectionAt(simulator.Place)), 40);
                });
                report.Line(plane, $"lowest {landing.LowestInGoAround,5:F1} fastest {landing.FastestInGoAround,4:F2} | {landing.Describe()}");
                landing.CheckAll(report);
                if (ScenarioReport.IsProp(plane))
                {
                    report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                    continue;
                }

                report.IsTrue(plane, "didn't go around", landing.Procedure.GoArounds > 0);
                report.IsTrue(plane, $"only {landing.LowestInGoAround:F1} m high", landing.LowestInGoAround >= 10);
                report.AtMost(plane, "fastest in the go-around", landing.FastestInGoAround, 1.4);
            }

            report.AssertAllPassed();
        }

        /// <summary>The wheel heavy plane has so much drag that it can't quite stop its sink from 150 m without an engine.</summary>
        internal static double SinkWithoutEngine(Plane plane) => plane.Name == Fleet.WheelHeavy().Name ? 4 : 3.5;

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L4_EngineDies(bool far) => LandWithoutEngineFrom(150, far, SinkWithoutEngine, 3);

        /// <summary>Lower down there is less height to make speed from, and less time to bring the nose up again.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L4_EngineDiesLow(bool far) => LandWithoutEngineFrom(50, far, SinkWithoutEngineLow, 5);

        internal static double SinkWithoutEngineLow(Plane plane) => plane.Name == Fleet.WheelHeavy().Name ? 6.5 : 5;

        /// <param name="height">Of the lowest wheel when the engine dies [m].</param>
        /// <param name="far"></param>
        /// <param name="highestSink">[m/s]</param>
        /// <param name="highestBank">[°]</param>
        private void LandWithoutEngineFrom(double height, bool far, Func<Plane, double> highestSink, double highestBank)
        {
            var report = new ScenarioReport(_output, $"L4 from {height} m far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                landing.Fly(report, now =>
                {
                    if (now.Flight.Simulator.Time > 1 && now.Flight.Simulator.Wheels!.LowestHeight < height)
                        now.Flight.Simulator.EngineIsDead = true;
                });
                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
                report.AtMost(plane, "sink", landing.Sink, highestSink(plane));
                report.AtMost(plane, "bank", Abs(landing.Bank), highestBank);
            }

            report.AssertAllPassed();
        }

        /// <summary>The shortest runway for the usual touchdown at the aim, with FAR: the hardest braking and the margin fit on it [m].</summary>
        private static double LengthNeeded(Landing usual)
        {
            double speed = usual.Procedure.TouchdownSpeed;
            return usual.Procedure.Aim + LengthToStopFrom(usual, speed) + TouchdownPrediction.StopMargin(speed);
        }

        /// <summary>From the slowest that the plane can fly to the stop, with FAR [m].</summary>
        private static double LengthToStopFromTheStall(Landing usual) =>
            LengthToStopFrom(usual, usual.Flight.Autopilot.Model.SlowestStallSpeed);

        private static double LengthToStopFrom(Landing usual, double speed)
        {
            PlaneSimulator simulator = usual.Flight.Simulator;
            Plane plane = simulator.Plane;
            GlideTable table = SimulatedGlideTable.For(plane, true, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            return Rollout.LengthToStop(speed, RUNWAY_HEIGHT, 0, table, simulator.Wheels!.Shape);
        }

        private const double SHARE_OF_LENGTH_NEEDED = 0.9;

        /// <summary>On it every plane touches down at its usual speed [m].</summary>
        private const double LONG_RUNWAY = 8000;

        /// <summary>
        ///     Shorter and shorter runways, down to one on which it can't stop from the usual touchdown speed: it touches down slower
        ///     there, and still softly.  The drag helps a light plane so much that it can still use its usual speed on the longer ones.
        /// </summary>
        [PlaneFact]
        public void L7_ShortRunway()
        {
            const double SHORTER      = 0.1;
            const double LEAST_SHARE  = 0.6;
            const double SMALL_CHANGE = 0.001;

            var report = new ScenarioReport(_output, "L7");
            foreach (Plane plane in ScenarioReport.LandingPlanes(true))
            {
                Landing usual = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY));
                usual.Fly(report);

                double slower = 1;
                double share = SHARE_OF_LENGTH_NEEDED;
                while (slower >= 0.99 && share > LEAST_SHARE - SMALL_CHANGE)
                {
                    double length = share * LengthNeeded(usual);
                    Landing landing = OnFinal(plane, true, MakeRunway(true, itsLength: length));
                    landing.Fly(report);
                    slower = landing.Procedure.TouchdownSpeed / usual.Procedure.TouchdownSpeed;
                    report.Line(plane, $"{length,5:F0} m long, slower {slower:F2} | {landing.Describe()}");
                    landing.CheckAll(report);
                    report.IsTrue(plane, "stops on it", landing.Runway.Along(landing.Flight.Simulator.Place) < length);
                    share -= SHORTER;
                }

                report.IsTrue(plane, $"touches down slower: {slower:F2}", slower < 0.99);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     A short runway asks for a slower touchdown, and a plane with little drag can't slow down for it on the final.  It lands
        ///     from its approach speed, and doesn't go around for ever.
        /// </summary>
        [PlaneFact]
        public void L16_LittleDragOnAShortRunway()
        {
            var report = new ScenarioReport(_output, "L16");
            const double STEEP = 5;
            Plane plane = Fleet.CleanAirliner();
            Landing usual = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY), glideAngle: STEEP);
            usual.Fly(report);
            double length = SHARE_OF_LENGTH_NEEDED * LengthNeeded(usual);
            Landing landing = OnFinal(plane, true, MakeRunway(true, itsLength: length), glideAngle: STEEP);
            landing.Fly(report);

            report.Line(plane, usual.Describe());
            report.Line(plane, landing.Describe());
            report.IsTrue(plane, "asks for a slower touchdown", landing.Procedure.TouchdownSpeed < 0.99 * usual.Procedure.TouchdownSpeed);
            report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            report.AtMost(plane, "sink", landing.Sink, 1.5);
            report.IsTrue(plane, "stops", landing.HasStopped);
            report.AssertAllPassed();
        }

        /// <summary>It warns of a runway on which no touchdown speed is slow enough, and not of one where a slower touchdown will do.</summary>
        [PlaneFact]
        public void WarnsOfARunwayTooShortForTheBrakes()
        {
            // 9 km out the plane still counts on its usual share of the elevator, and so on a slowest touchdown that isn't much slower
            const double SHARE_FOR_A_SLOWER_TOUCHDOWN = 0.95;

            var report = new ScenarioReport(_output, "runway too short");
            foreach (Plane plane in ScenarioReport.LandingPlanes(true))
            {
                Landing usual = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY));
                FlyTheFirstSeconds(usual);
                report.IsTrue(plane, "no warning on a long runway", !usual.Procedure.RunwayIsTooShort);
                report.IsTrue(plane, "no runway is missing on a long one", usual.Procedure.MissingRunway == 0);

                double needed = LengthNeeded(usual);
                Landing onAShortOne = OnFinal(plane, true, MakeRunway(true, itsLength: SHARE_FOR_A_SLOWER_TOUCHDOWN * needed));
                FlyTheFirstSeconds(onAShortOne);
                report.IsTrue(plane, "no warning when a slower touchdown will do", !onAShortOne.Procedure.RunwayIsTooShort);

                // no plane touches down slower than it stalls, nor before the start of the runway
                Landing onAFarTooShortOne = OnFinal(plane, true, MakeRunway(true, itsLength: LengthToStopFromTheStall(usual)));
                FlyTheFirstSeconds(onAFarTooShortOne);
                report.IsTrue(plane, "a warning when none will do", onAFarTooShortOne.Procedure.RunwayIsTooShort);
                report.IsTrue(plane, "says that runway is missing", onAFarTooShortOne.Procedure.MissingRunway > 0);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     These planes touch down at up to 140 m/s, and the drag does much of the braking.  On a runway just long enough for that
        ///     there is no warning at any time, and they stop on it.
        /// </summary>
        [PlaneFact]
        public void L34_FastOnARunwayJustLongEnough()
        {
            const double SHARE_TO_SPARE = 1.02;

            var report = new ScenarioReport(_output, "L34");
            foreach (Plane plane in ScenarioReport.LandingPlanes(true))
            {
                Landing usual = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY));
                usual.Fly(report);

                double length = SHARE_TO_SPARE * LengthNeeded(usual);
                Landing landing = OnFinal(plane, true, MakeRunway(true, itsLength: length));
                double warnedFor = 0;
                landing.Fly(report, now =>
                {
                    if (now.Procedure.RunwayIsTooShort)
                        warnedFor += now.Flight.Simulator.Step;
                });

                report.Line(plane, $"{length,5:F0} m long, warned for {warnedFor,3:F0} s, {landing.TouchdownSpeed,5:F1} m/s | {landing.Describe()}");
                report.AtMost(plane, "warned [s]", warnedFor, 0);
                landing.CheckAll(report);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            }

            report.AssertAllPassed();
        }

        /// <summary>High up the plane is faster over the ground than it will be at the runway: that isn't a reason to warn.</summary>
        [PlaneFact]
        public void JudgesTheRunwayInTheAirOfTheRunway()
        {
            const double HIGH = 6000;
            const double FAR_AWAY = 60_000;
            var report = new ScenarioReport(_output, "runway judged from high up");
            foreach (Plane plane in ScenarioReport.LandingPlanes(true))
            {
                Landing usual = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY));
                FlyTheFirstSeconds(usual);

                Runway runway = MakeRunway(true, itsLength: 1.1 * LengthNeeded(usual));
                V3 place = runway.PlaceAt(-FAR_AWAY);
                var high = new Landing(plane, true, runway, place, runway.Course(place), HIGH);
                FlyTheFirstSeconds(high);
                report.IsTrue(plane, "no warning from high up", !high.Procedure.RunwayIsTooShort);
            }

            report.AssertAllPassed();
        }

        private static void FlyTheFirstSeconds(Landing landing)
        {
            while (landing.Flight.Simulator.Time < 2)
                landing.Flight.Tick();
        }

        /// <summary>A runway 100 m above the sea that rises, and one that falls, by 1 %.</summary>
        [PlaneTheory]
        [InlineData(false, 0.01)]
        [InlineData(true, 0.01)]
        [InlineData(false, -0.01)]
        public void L5_SlopedRunway(bool far, double slope)
        {
            var report = new ScenarioReport(_output, $"L5 far {far} slope {slope}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far, height: 100, slope: slope), 12000);
                landing.Fly(report);
                report.Line(plane, landing.Describe());
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }
    }
}
