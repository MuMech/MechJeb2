/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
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
    /// <summary>Takeoffs from a standstill, up to the holds or to a stop.</summary>
    public class TakeoffTests
    {
        private const double RUNWAY_LENGTH = 2500;

        /// <summary>With FAR the planes lift off at up to 140 m/s.</summary>
        private const double FAR_RUNWAY_LENGTH = 4000;
        private const double RUNWAY_WIDTH      = 60;
        private const double RUNWAY_HEIGHT     = 70;

        private readonly ITestOutputHelper _output;

        public TakeoffTests(ITestOutputHelper output) => _output = output;

        private static readonly RoundWorld _world = RoundWorld.Kerbin();
        private static readonly V3         _threshold = Globe.Place(Deg2Rad(5), Deg2Rad(-74));

        private sealed class GroundAroundRunway : ITerrain
        {
            private readonly Runway _runway;

            public GroundAroundRunway(Runway runway) => _runway = runway;

            public double HeightAt(V3 place) => _runway.HeightAt(_runway.Along(place));
        }

        private static Runway MakeRunway(bool far)
        {
            double length = far ? FAR_RUNWAY_LENGTH : RUNWAY_LENGTH;
            V3 end = Globe.Move(_threshold, Globe.Direction(_threshold, Deg2Rad(90)), length / (_world.Radius + RUNWAY_HEIGHT));
            return new Runway("test", _threshold, end, RUNWAY_HEIGHT, RUNWAY_HEIGHT, RUNWAY_WIDTH, _world.Radius);
        }

        /// <summary>One takeoff, watched to its end.</summary>
        private sealed class Start
        {
            private const double LONGEST = 600;

            /// <summary>Where the plane stands: just past the start of the runway, a little beside the line and turned off it.</summary>
            private const double PLACE_ALONG  = 30;
            private const double PLACE_ACROSS = 1;
            private static readonly double _courseError = Deg2Rad(1);

            public readonly TestFlight Flight;
            public readonly Takeoff    Procedure;
            public readonly Runway     Runway;

            /// <summary>The test has seen what it wants to.</summary>
            public bool EndsHere;

            public bool   TailStruck;
            public double FarthestAcross, LiftOff = double.NaN, SpeedAtLiftOff, SpeedAt15 = double.NaN, HighestBank, LowestAfterLiftOff = double.PositiveInfinity;
            public int    TouchesAfterLiftOff;

            public Start(Plane plane, bool far)
            {
                Runway = MakeRunway(far);
                V3 onTheLine = Runway.PlaceAt(PLACE_ALONG);
                V3 place = Globe.Move(onTheLine, Globe.RightOf(onTheLine, Runway.DirectionAt(onTheLine)), PLACE_ACROSS / _world.Radius);
                double standing = new Wheels(plane).Shape.StandingHeight;
                Flight = new TestFlight(plane, new FlightSetup
                {
                    Far = far, World = _world, Place = place, Course = Runway.Course(place) + _courseError,
                    Height = Runway.HeightAt(PLACE_ALONG) + standing, Ground = new GroundAroundRunway(Runway), Standing = true
                });
                Procedure        = new Takeoff(Runway);
                Flight.Procedure = Procedure;
            }

            public double Speed => Flight.Simulator.Velocity.magnitude;

            public bool IsOver => Procedure.Phase == TakeoffPhase.DONE || Procedure.Phase == TakeoffPhase.STOPPED;

            public double StopsAt => Runway.Along(Flight.Simulator.Place);

            public void Fly(Action<Start>? each = null)
            {
                while (!IsOver && !EndsHere && !Flight.Lost && Flight.Simulator.Time < LONGEST)
                {
                    each?.Invoke(this);
                    Flight.Tick();
                    Watch();
                }
            }

            private void Watch()
            {
                PlaneSimulator simulator = Flight.Simulator;
                Wheels wheels = simulator.Wheels!;
                bool touches = wheels.MainTouches || wheels.NoseTouches;
                bool isOnTheGround = Procedure.Phase != TakeoffPhase.CLIMB_OUT && Procedure.Phase != TakeoffPhase.DONE;
                TailStruck  |= wheels.TailHeight < 0;
                HighestBank =  Max(HighestBank, Abs(Rad2Deg(SafeAsin((simulator.Attitude * V3.right).z))));
                if (isOnTheGround)
                {
                    FarthestAcross = Max(FarthestAcross, Abs(Runway.Across(simulator.Place)));
                    return;
                }

                if (double.IsNaN(LiftOff))
                {
                    LiftOff        = Runway.Along(simulator.Place);
                    SpeedAtLiftOff = Speed / Flight.StallSpeed;
                }

                TouchesAfterLiftOff += touches ? 1 : 0;
                bool isAt15 = double.IsNaN(SpeedAt15) && wheels.LowestHeight > 15;
                if (isAt15)
                    SpeedAt15 = Speed / Flight.StallSpeed;
            }

            public string Describe() =>
                $"lifts at {LiftOff,5:F0} m, {SpeedAtLiftOff,4:F2} Vs, 15 m {SpeedAt15,4:F2} Vs | beside {FarthestAcross,4:F1} bank {HighestBank,4:F1} touches {TouchesAfterLiftOff}"
                + $" | V_R {Procedure.RotationSpeed,5:F1} Vs {Flight.StallSpeed,5:F1} t {Flight.Simulator.Time,4:F0} at {StopsAt,6:F0} {Speed,5:F1} m/s {Procedure.Phase} {Procedure.Reason}{(Procedure.RunwayIsShort ? " SHORT" : "")}";
        }

        /// <summary>F5: the flaps go out in the roll, and in on the way up.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void F5_TakeoffWithFlaps(bool far)
        {
            var report = new ScenarioReport(_output, $"F5 far {far}");
            foreach (Plane plane in FlapTests.PoweredPlanes(far))
            {
                var without = new Start(FlapTests.PoweredPlanes(far, 0).Single(other => other.Name == plane.Name), far);
                without.Fly();

                var with = new Start(plane, far);
                bool wereOut = false;
                double highest = 0;
                double mostLost = 0;
                with.Fly(start =>
                {
                    wereOut  |= plane.FlapsOut;
                    bool isInTheAir = !double.IsNaN(start.LiftOff);
                    double height = isInTheAir ? start.Flight.Simulator.Height : 0;
                    highest  =  Max(highest, height);
                    mostLost =  Max(mostLost, highest - height);
                });

                report.Line(plane, "without " + without.Describe());
                report.Line(plane, "with    " + with.Describe() + $" | loses {mostLost:F1} m");
                report.IsTrue(plane, "lost", !with.Flight.Lost);
                report.IsTrue(plane, "took off", with.Procedure.Phase == TakeoffPhase.DONE);
                report.IsTrue(plane, "tail strike", !with.TailStruck);
                report.IsTrue(plane, "flaps went out", wereOut);
                report.IsTrue(plane, "flaps went in", !plane.FlapsOut);
                report.AtMost(plane, "touches after lift-off", with.TouchesAfterLiftOff, 0);
                report.AtMost(plane, "height lost", mostLost, 1);
                bool canCompare = !double.IsNaN(without.LiftOff);
                if (canCompare)
                    report.AtMost(plane, "lift-off", with.LiftOff, without.LiftOff);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void T1_Takeoff(bool far)
        {
            var report = new ScenarioReport(_output, $"T1 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var start = new Start(plane, far);
                start.Fly();
                report.Line(plane, start.Describe());
                report.IsTrue(plane, "lost", !start.Flight.Lost);
                report.IsTrue(plane, "not done", start.Procedure.Phase == TakeoffPhase.DONE);
                report.IsTrue(plane, "tail strike", !start.TailStruck);
                report.IsTrue(plane, "touches again", start.TouchesAfterLiftOff == 0);
                report.AtMost(plane, "beside the line", start.FarthestAcross, 5);
                report.AtMost(plane, "bank", start.HighestBank, 10);
                report.AtMost(plane, "speed at 15 m under 1.15 of the stall speed", 1.15 - start.SpeedAt15, 0);
                bool ranOut = start.LiftOff > start.Runway.Length;
                report.IsTrue(plane, "past the end without a warning", !ranOut || start.Procedure.RunwayIsShort);
            }

            report.AssertAllPassed();
        }

        /// <summary>With the hardest braking that is safe at the present speed, which is all it can do at a high speed [m].</summary>
        private static double WayToStop(PlaneSimulator simulator)
        {
            double speed = simulator.Velocity.magnitude;
            double braking = Rollout.HardestBraking(speed, simulator.Plane.Mass, PlaneSimulator.GRAVITY, simulator.Wheels!.Shape);
            return speed * speed / (2 * braking);
        }

        /// <summary>Broken off by the player, or by an engine that dies, at 0.9 of the rotation speed.</summary>
        [PlaneTheory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void T2_Abort(bool far, bool engineDies)
        {
            var report = new ScenarioReport(_output, $"T2 far {far} engine dies {engineDies}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var start = new Start(plane, far);
                double needed = 0;
                start.Fly(now =>
                {
                    if (now.Speed < 0.9 * 1.1 * now.Flight.StallSpeed || now.Procedure.Phase != TakeoffPhase.ROLL)
                        return;
                    needed = now.Runway.Along(now.Flight.Simulator.Place) + WayToStop(now.Flight.Simulator);
                    if (engineDies)
                        now.Flight.Simulator.EngineIsDead = true;
                    else
                        now.Procedure.Abort();
                });
                report.Line(plane, start.Describe());
                AbortReason expected = engineDies ? AbortReason.ENGINE_DIED : AbortReason.ASKED;
                report.IsTrue(plane, "lost", !start.Flight.Lost);
                report.IsTrue(plane, "didn't stop", start.Procedure.Phase == TakeoffPhase.STOPPED && start.Procedure.Reason == expected);
                report.AtMost(plane, "beside the line", start.FarthestAcross, 5);
                report.IsTrue(plane, $"stops at {start.StopsAt:F0} m of {needed:F0} m needed", start.StopsAt < Max(start.Runway.Length, needed) || start.Procedure.RunwayIsShort);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The engine dies in the climb after the takeoff: the plane lands straight ahead.  The limits are those of an engine that dies
        ///     on the final, 150 m up or 50 m up: a plane that takes off is slower there, and the lowest one has less height.  One with
        ///     much drag may touch with its tail first, as gently as the sink says: that is shown, and is no failure.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 20)]
        [InlineData(true, 20)]
        [InlineData(false, 100)]
        [InlineData(true, 100)]
        [InlineData(false, 290)]
        [InlineData(true, 290)]
        public void T5_EngineDiesInTheClimb(bool far, double height)
        {
            // from here on there is as much height for speed as on the final
            const double HIGH = 150;

            // the gear goes in at 15 m, and from just above that there is less time than it takes
            const double HIGH_ENOUGH_FOR_THE_GEAR = 50;
            const double HIGHEST_BANK             = 5;

            var report = new ScenarioReport(_output, $"T5 far {far} dies at {height} m");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var start = new Start(plane, far);
                var gear = new GearClock();
                bool saidIt = false;
                bool touched = false;
                bool wasTouching = false;
                double sinkBefore = 0;
                double sink = 0;
                double bank = 0;
                double timeWithGear = 0;
                double lowestSpeed = double.PositiveInfinity;
                start.Fly(now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    Wheels wheels = simulator.Wheels!;
                    gear.Follow(simulator);
                    simulator.EngineIsDead |= now.Procedure.Phase == TakeoffPhase.CLIMB_OUT && wheels.LowestHeight > height;
                    saidIt                 |= now.Procedure.Phase == TakeoffPhase.COMES_DOWN;
                    if (!simulator.EngineIsDead)
                        return;

                    // the hardest touch of all, after a bounce too
                    bool touches = wheels.MainTouches || wheels.NoseTouches;
                    if (touches && !wasTouching)
                        sink = Max(sink, sinkBefore);
                    wasTouching = touches;
                    sinkBefore  = simulator.Velocity.z;
                    if (touched)
                        return;

                    lowestSpeed  = Min(lowestSpeed, now.Speed / now.Flight.Autopilot.Model.StallSpeed);
                    touched      = touches;
                    bank         = Rad2Deg(SafeAsin((simulator.Attitude * V3.right).z));
                    timeWithGear = gear.TimeDown;
                });

                double highestSink = height > HIGH ? LandingTests.SinkWithoutEngine(plane) : LandingTests.SinkWithoutEngineLow(plane);
                report.Line(plane, $"sink {sink:F2} bank {bank:F1} gear for {timeWithGear:F1} s, slowest {lowestSpeed:F2} Vs, tail touches {start.TailStruck} | {start.Describe()}");
                report.IsTrue(plane, "lost", !start.Flight.Lost);
                report.IsTrue(plane, "never said that it comes down", saidIt);
                report.IsTrue(plane, "didn't stop", start.Procedure.Phase == TakeoffPhase.STOPPED && start.Procedure.Reason == AbortReason.ENGINE_DIED);
                report.AtMost(plane, "sink", sink, highestSink);
                report.AtMost(plane, "bank", Abs(bank), HIGHEST_BANK);
                bool hasTimeForTheGear = height > HIGH_ENOUGH_FOR_THE_GEAR;
                report.IsTrue(plane, "touches down with its gear in", timeWithGear > 0);
                report.IsTrue(plane, $"the gear is down for {timeWithGear:F1} s only", !hasTimeForTheGear || timeWithGear >= LandingTests.GEAR_NEEDS);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     In the climb the engine loses most of its thrust, and can't hold the plane up any more; or it gives none for a moment, and
        ///     then runs again.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, true)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(true, false)]
        public void T6_WeakOrShortOfAnEngine(bool far, bool comesBack)
        {
            // from higher up a fast plane gets to the holds on its speed alone
            const double HEIGHT   = 50;
            const double LEFT     = 0.05;
            const double GONE_FOR = 1;

            var report = new ScenarioReport(_output, $"T6 far {far} comes back {comesBack}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var start = new Start(plane, far);
                double failedAt = double.NaN;
                double sink = 0;
                bool touched = false;
                start.Fly(now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    Wheels wheels = simulator.Wheels!;
                    bool fails = now.Procedure.Phase == TakeoffPhase.CLIMB_OUT && wheels.LowestHeight > HEIGHT;
                    if (fails && double.IsNaN(failedAt))
                        failedAt = simulator.Time;
                    if (double.IsNaN(failedAt) || touched)
                        return;

                    if (comesBack)
                        simulator.EngineIsDead = simulator.Time - failedAt < GONE_FOR;
                    else
                        simulator.EngineShare = LEFT;
                    touched = wheels.MainTouches || wheels.NoseTouches;
                    sink    = simulator.Velocity.z;
                });

                report.Line(plane, $"sink {sink:F2} | {start.Describe()}");
                report.IsTrue(plane, "lost", !start.Flight.Lost);
                if (comesBack)
                {
                    report.IsTrue(plane, "doesn't climb on", start.Procedure.Phase == TakeoffPhase.DONE);
                }
                else
                {
                    report.IsTrue(plane, "didn't stop", start.Procedure.Phase == TakeoffPhase.STOPPED);
                    report.AtMost(plane, "sink", sink, LandingTests.SinkWithoutEngineLow(plane));
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     Thrown up again after it came down without its engine: it flares again, as after a bounce in a landing.  No engine holds its
        ///     speed, so it sinks up to as fast as in any landing without one.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void T7_BounceAfterTheEngineDied(bool far)
        {
            const double DIES_AT = 100;

            var report = new ScenarioReport(_output, $"T7 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var start = new Start(plane, far);
                var bounce = new Bounce(start.Flight.Simulator);
                bool brakesInTheAir = false;
                bool flaresAgain = false;
                start.Fly(now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    simulator.EngineIsDead |= now.Procedure.Phase == TakeoffPhase.CLIMB_OUT && simulator.Wheels!.LowestHeight > DIES_AT;
                    bool isHigh = bounce.IsThrown && simulator.Wheels!.LowestHeight > 1;
                    brakesInTheAir |= isHigh && now.Procedure.Configuration!.Value.WheelBrakes > 0;
                    flaresAgain    |= bounce.IsThrown && now.Procedure.Phase == TakeoffPhase.COMES_DOWN;
                    if (now.Procedure.Phase == TakeoffPhase.ABORT)
                        bounce.Throw();
                    bounce.Watch();
                });

                report.Line(plane, $"sink after the bounce {bounce.Sink:F2} | {start.Describe()}");
                report.IsTrue(plane, "brakes in the air", !brakesInTheAir);
                report.IsTrue(plane, "doesn't flare again", flaresAgain);
                report.AtMost(plane, "sink after the bounce", bounce.Sink, LandingTests.SinkWithoutEngine(plane));
                report.IsTrue(plane, "didn't stop", start.Procedure.Phase == TakeoffPhase.STOPPED && !start.Flight.Lost);
            }

            report.AssertAllPassed();
        }

        /// <summary>The engine gives a little less than level flight takes: the plane doesn't try to climb again and again.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void T8_JustTooWeak(bool far)
        {
            const double WEAK_FROM = 50;
            const double OF_LEVEL  = 0.8;

            var report = new ScenarioReport(_output, $"T8 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                var start = new Start(plane, far);
                GlideTable table = SimulatedGlideTable.For(plane, far, 1);
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
                bool isWeak = false;
                int timesDown = 0;
                TakeoffPhase before = start.Procedure.Phase;
                start.Fly(now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    TakeoffPhase phase = now.Procedure.Phase;
                    isWeak |= phase == TakeoffPhase.CLIMB_OUT && simulator.Wheels!.LowestHeight > WEAK_FROM;
                    if (isWeak)
                        LandingTests.SetThrustOverDrag(simulator, table, OF_LEVEL);
                    if (phase == TakeoffPhase.COMES_DOWN && before != phase)
                        timesDown++;
                    before = phase;
                });

                report.Line(plane, $"comes down {timesDown} times | {start.Describe()}");
                report.AtMost(plane, "times it comes down", timesDown, 1);
                report.IsTrue(plane, "lost", !start.Flight.Lost);
            }

            report.AssertAllPassed();
        }

        /// <summary>A plane that lies in the water or on its belly has no wheel that touches: the takeoff ends all the same.</summary>
        [PlaneFact]
        public void T9_ComesToRestWithoutItsWheels()
        {
            const double DIES_AT = 100;

            Plane plane = Fleet.Airliner();
            var start = new Start(plane, false);
            start.Fly(now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                simulator.EngineIsDead |= now.Procedure.Phase == TakeoffPhase.CLIMB_OUT && simulator.Wheels!.LowestHeight > DIES_AT;
                now.EndsHere           =  now.Procedure.Phase == TakeoffPhase.COMES_DOWN;
            });
            PlaneState atRest = start.Flight.Adapter.ReadState();
            atRest.Velocity         = V3.zero;
            atRest.WheelsTouch      = false;
            atRest.NoseWheelTouches = false;

            const double LONG_ENOUGH = 5;
            for (double time = 0; time < LONG_ENOUGH; time += atRest.Step)
            {
                GuidanceTargets targets = start.Flight.Targets;
                atRest.Time += atRest.Step;
                start.Procedure.Update(atRest, start.Flight.Autopilot, ref targets);
            }

            Assert.Equal(TakeoffPhase.STOPPED, start.Procedure.Phase);
            Assert.Equal(AbortReason.ENGINE_DIED, start.Procedure.Reason);
        }

        /// <summary>A weight in the nose that the elevator can't lift, or only at a much higher speed.</summary>
        [PlaneFact]
        public void T3_NoseHeavy()
        {
            var report = new ScenarioReport(_output, "T3");
            int aborts = 0;
            foreach (Plane plane in ScenarioReport.PoweredPlanes(false))
            {
                var start = new Start(plane, false);
                double size = Sqrt(plane.Inertia.y / plane.Mass);
                start.Flight.Simulator.HiddenTorque = new V3(0, -0.65 * size * plane.Mass * PlaneSimulator.GRAVITY, 0);
                start.Fly();
                report.Line(plane, start.Describe());

                // with most of its weight on the nose wheel and no rudder, the tailless plane spins round when it brakes
                bool maySpin = plane.Name == Fleet.Tailless().Name;
                report.IsTrue(plane, "lost", maySpin || !start.Flight.Lost);
                bool hasStopped = start.Procedure.Phase == TakeoffPhase.STOPPED || maySpin;
                bool saysWhy = hasStopped && start.Procedure.Reason == AbortReason.DOES_NOT_LIFT;
                bool flies = start.Procedure.Phase == TakeoffPhase.DONE;
                report.IsTrue(plane, "didn't say why", saysWhy || flies);
                aborts += saysWhy ? 1 : 0;
            }

            Assert.True(aborts > 0, "no plane was too heavy");

            report.AssertAllPassed();
        }

        /// <summary>The tailless plane has no rudder, so nothing holds it against the pull once its nose wheel is up.</summary>
        private static double FarthestAside(Plane plane) => plane.Name == Fleet.Tailless().Name ? 15 : 10;

        /// <summary>A wheel that steers the wrong way, and an engine that pulls to a side with 5 % of its thrust.</summary>
        [PlaneTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void T4_PulledAside(bool reversedSteering)
        {
            var report = new ScenarioReport(_output, $"T4 reversed steering {reversedSteering}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(false))
            {
                var start = new Start(plane, false);
                double size = Sqrt(plane.Inertia.z / plane.Mass);
                start.Fly(now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (reversedSteering)
                        simulator.Wheels!.SteeringSign = -1;
                    else
                        simulator.HiddenTorque = new V3(0, 0, 0.05 * simulator.ThrustAt(simulator.EngineLevel) * size);
                });
                report.Line(plane, start.Describe());
                report.IsTrue(plane, "lost", !start.Flight.Lost);
                bool aborted = start.Procedure.Reason != AbortReason.NONE;
                report.IsTrue(plane, $"{start.FarthestAcross:F1} m beside the line", aborted || start.FarthestAcross <= FarthestAside(plane));
            }

            report.AssertAllPassed();
        }
    }
}
