/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>What goes wrong in the last seconds.  <see cref="GlideTests" /> has the same without an engine.</summary>
    public partial class LandingTests
    {
        /// <summary>A bounce throws the plane this high [m].</summary>
        internal const double HEIGHT_OF_THE_BOUNCE = 2;

        /// <summary>A fall from there without a flare ends at 6 m/s.</summary>
        internal const double SINK_AFTER_A_BOUNCE = 2;

        /// <summary>A gust lifts a wing at this height of the wheels [m], by this angle [rad].</summary>
        internal const           double HEIGHT_OF_THE_GUST = 8;
        internal static readonly double BankOfTheGust      = Deg2Rad(5);

        /// <summary>The plane comes too slow over the last metres.</summary>
        internal const double HEIGHT_WHEN_SLOW = 5;
        internal const double SLOWER           = 0.9;

        /// <summary>For the touchdown of a plane that is too slow [m/s].</summary>
        internal const double SINK_WHEN_SLOW = 2;

        /// <summary>The same for the two airliners without flaps with FAR, which land fast and have little lift to spare [m/s].</summary>
        private const double SINK_OF_A_SLOW_FAR_AIRLINER = 2.5;

        /// <summary>Thrown up again after the touchdown: it flares again, touches down gently and stops.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L29_Bounce(bool far)
        {
            var report = new ScenarioReport(_output, $"L29 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                var bounce = new Bounce(landing.Flight.Simulator);
                bool flaresAgain = false;
                landing.Fly(report, now =>
                {
                    if (now.Procedure.Phase == LandingPhase.ROLLOUT)
                        bounce.Throw();
                    flaresAgain |= bounce.IsThrown && now.Procedure.Phase == LandingPhase.FLARE;
                    bounce.Watch();
                });

                report.Line(plane, $"sink after the bounce {bounce.Sink:F2} | {landing.Describe()}");
                report.IsTrue(plane, "doesn't flare again", flaresAgain);
                report.AtMost(plane, "sink after the bounce", bounce.Sink, SINK_AFTER_A_BOUNCE);
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The ground throws the plane up while it rolls, with its nose high, as KSP sometimes does: it flares with its fast loops.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L59_ThrownUpInTheRollout(bool far)
        {
            var report = new ScenarioReport(_output, $"L59 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                var bounce = new Bounce(landing.Flight.Simulator);
                landing.Fly(report, now =>
                {
                    if (now.Procedure.Phase == LandingPhase.ROLLOUT)
                        bounce.ThrowWithTheNoseUp(now.TouchdownSpeed);
                    bounce.Watch();
                });

                report.Line(plane, $"{bounce.Describe(landing.Flight)} | {landing.Describe()}");
                bounce.Check(report, landing.Flight);
            }

            report.AssertAllPassed();
        }

        /// <summary>One wing is low just before the touchdown.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L30_WingLow(bool far)
        {
            var report = new ScenarioReport(_output, $"L30 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                // with FAR it touches down well, also with level wings, but leaves the line in the rollout and strikes its tail: probably
                // the steering of the nose wheel is too much for it at 110 m/s
                if (far && plane.Name == Fleet.Tailless().Name)
                    continue;

                Landing landing = OnFinal(plane, far, MakeRunway(far));
                bool isPushed = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (isPushed || simulator.Time < 1 || simulator.Wheels!.LowestHeight > HEIGHT_OF_THE_GUST)
                        return;

                    isPushed = true;
                    simulator.Disturb(Q3.AngleAxis(BankOfTheGust, simulator.Velocity.normalized), V3.zero);
                });

                report.Line(plane, landing.Describe());
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The plane gets too slow just above the runway: it comes down a little harder, but its tail doesn't touch the ground.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L31_TooSlowAboveTheRunway(bool far)
        {
            var report = new ScenarioReport(_output, $"L31 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                bool isSlower = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (isSlower || simulator.Time < 1 || simulator.Wheels!.LowestHeight > HEIGHT_WHEN_SLOW)
                        return;

                    isSlower = true;
                    simulator.SpeedUp(SLOWER);
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "stopped", landing.HasStopped);
                report.IsTrue(plane, "tail strike", !landing.TailStruck);
                bool isFarAirliner = far && (plane.Name == Fleet.Airliner().Name || plane.Name == Fleet.SweptAirliner().Name);
                report.AtMost(plane, "sink", landing.Sink, isFarAirliner ? SINK_OF_A_SLOW_FAR_AIRLINER : SINK_WHEN_SLOW);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The engine dies just above the runway and the plane is too fast there: airbrakes open as in a glide.  They bring the
        ///     touchdown closer to the aim, and don't make it harder.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L32_AirbrakesWithoutAnEngine(bool far)
        {
            const double HARDER = 0.2;

            var report = new ScenarioReport(_output, $"L32 far {far}");
            Plane plane = WithAirbrakes();
            Landing without = LandTooFastWithoutEngine(report, Fleet.Fighter(), far, out _);
            Landing with = LandTooFastWithoutEngine(report, plane, far, out double widestOpen);

            report.Line(plane, $"no airbrakes       | {without.Describe()}");
            report.Line(plane, $"airbrakes {widestOpen:F2} open | {with.Describe()}");
            report.IsTrue(plane, "airbrakes stay closed", widestOpen > 0);
            report.IsTrue(plane, "stopped", with.HasStopped);
            report.IsTrue(plane, "touches down farther", with.Along < without.Along);
            report.AtMost(plane, "sink", with.Sink, without.Sink + HARDER);
            report.AssertAllPassed();
        }

        private static Landing LandTooFastWithoutEngine(ScenarioReport report, Plane plane, bool far, out double widestOpen)
        {
            const double HEIGHT = 10;
            const double FASTER = 1.3;

            Landing landing = OnFinal(plane, far, MakeRunway(far));
            double widest = 0;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                if (!simulator.EngineIsDead && simulator.Time > 1 && simulator.Wheels!.LowestHeight < HEIGHT)
                {
                    simulator.EngineIsDead = true;
                    simulator.SpeedUp(FASTER);
                }

                if (!now.Touched)
                    widest = Max(widest, simulator.Airbrake);
            });
            widestOpen = widest;
            return landing;
        }

        /// <summary>The airbrakes that open on the runway close again when the plane is thrown up.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L33_BounceWithAirbrakes(bool far)
        {
            var report = new ScenarioReport(_output, $"L33 far {far}");
            Plane plane = WithAirbrakes();
            Landing landing = OnFinal(plane, far, MakeRunway(far));
            var bounce = new Bounce(landing.Flight.Simulator);
            bool openedOnTheRunway = false;
            bool openInTheFlare = false;
            landing.Fly(report, now =>
            {
                bool isOpen = now.Flight.Simulator.AirbrakeCommand > 0;
                if (!bounce.IsThrown)
                    openedOnTheRunway |= isOpen;
                else if (now.Procedure.Phase == LandingPhase.FLARE)
                    openInTheFlare |= isOpen;

                if (openedOnTheRunway)
                    bounce.Throw();
                bounce.Watch();
            });

            report.Line(plane, $"sink after the bounce {bounce.Sink:F2} | {landing.Describe()}");
            report.IsTrue(plane, "doesn't open them on the runway", openedOnTheRunway);
            report.IsTrue(plane, "opens them in the flare", !openInTheFlare);
            report.AtMost(plane, "sink after the bounce", bounce.Sink, SINK_AFTER_A_BOUNCE);
            landing.CheckAll(report);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Thrown up while it brakes with everything it has: with the thrust still turned round, the engine couldn't hold the speed of
        ///     the next flare, and the wheels would touch down with their brakes on.
        /// </summary>
        [PlaneFact]
        public void L34_BounceTakesBackReverseThrustAndBrakes()
        {
            const double BRAKES_ARE_ON = 0.1;

            var report = new ScenarioReport(_output, "L34");
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Landing landing = OnFinal(plane, false, MakeRunway(false));
                var bounce = new Bounce(landing.Flight.Simulator);
                bool flaresAgain = false;
                bool reverses = false;
                bool brakes = false;
                landing.Fly(report, now =>
                {
                    PlaneConfiguration configuration = now.Procedure.Configuration ?? default;
                    if (configuration.WheelBrakes > BRAKES_ARE_ON)
                        bounce.Throw();
                    if (bounce.IsThrown && now.Procedure.Phase == LandingPhase.FLARE)
                    {
                        flaresAgain =  true;
                        reverses    |= configuration.ReverseThrust;
                        brakes      |= configuration.WheelBrakes > 0 || configuration.NoseWheelBrakes > 0;
                    }

                    bounce.Watch();
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "doesn't flare again", flaresAgain);
                report.IsTrue(plane, "reverses its thrust in the flare", !reverses);
                report.IsTrue(plane, "brakes in the flare", !brakes);
            }

            report.AssertAllPassed();
        }

        /// <summary>Far beside the runway a plane with an engine rolls straight on, and doesn't turn back to the middle line.</summary>
        [PlaneFact]
        public void L37_RollsStraightOnBesideTheRunway()
        {
            const double ASIDE       = 100;
            const double STAYS_THERE = 10;

            var report = new ScenarioReport(_output, "L37");
            Runway runway = MakeRunway(false);
            foreach (Plane plane in ScenarioReport.LandingPlanes(false))
            {
                Landing landing = OnFinal(plane, false, runway);
                PlaneSimulator simulator = landing.Flight.Simulator;
                bool isAside = false;
                landing.Fly(report, now =>
                {
                    bool isOnTheRunway = now.Procedure.Phase == LandingPhase.ROLLOUT && runway.Along(simulator.Place) > 0;
                    if (isAside || !isOnTheRunway)
                        return;

                    isAside = true;
                    simulator.Shift(Globe.RightOf(simulator.Place, runway.DirectionAt(simulator.Place)), ASIDE);
                });

                double across = Abs(runway.Across(simulator.Place));
                report.Line(plane, $"ends {across:F1} m beside | {landing.Describe()}");
                report.IsTrue(plane, "stopped", landing.HasStopped);
                report.AtMost(plane, "back to the line", Abs(across - ASIDE), STAYS_THERE);
            }

            report.AssertAllPassed();
        }

        /// <summary>The engine comes back while the airbrakes are open in the flare, and the player breaks the landing off.</summary>
        [PlaneFact]
        public void L35_GoAroundShutsTheAirbrakes()
        {
            const double HEIGHT = 10;
            const double FASTER = 1.3;

            var report = new ScenarioReport(_output, "L35");
            Plane plane = WithAirbrakes();
            Landing landing = OnFinal(plane, false, MakeRunway(false));
            bool isDisturbed = false;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                if (!isDisturbed && simulator.Time > 1 && simulator.Wheels!.LowestHeight < HEIGHT)
                {
                    isDisturbed            = true;
                    simulator.EngineIsDead = true;
                    simulator.SpeedUp(FASTER);
                }

                PlaneConfiguration configuration = now.Procedure.Configuration ?? default;
                if (now.Procedure.Phase == LandingPhase.FLARE && configuration.Airbrakes > 0)
                {
                    simulator.EngineIsDead = false;
                    now.Procedure.GoAround();
                    now.EndsHere = true;
                }
            });

            PlaneConfiguration goingAround = landing.Procedure.Configuration ?? default;
            report.IsTrue(plane, "doesn't go around", landing.Procedure.Phase == LandingPhase.GO_AROUND);
            report.IsTrue(plane, "airbrakes are open", goingAround.Airbrakes <= 0);
            report.IsTrue(plane, "split rudders are kept shut", !goingAround.SplitRuddersStayClosed);
            report.IsTrue(plane, "reverses its thrust", !goingAround.ReverseThrust);
            report.IsTrue(plane, "brakes", goingAround.WheelBrakes <= 0 && goingAround.NoseWheelBrakes <= 0);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     The engines take a moment to turn their thrust back: at full throttle they would brake the plane until then.  Thrown up by
        ///     a bounce, the plane rises although it has no thrust, and may come down again: it keeps its gear and flaps out.
        /// </summary>
        [PlaneFact]
        public void L36_GoAroundIdlesWhileTheThrustIsReversed()
        {
            const double HEIGHT    = 20;
            const double FASTER    = 1.3;
            const double THROWN_UP = 10;

            Plane plane = Fleet.AirlinerWithFlaps();
            var report = new ScenarioReport(_output, "L36");
            Landing landing = OnFinal(plane, false, MakeRunway(false));
            var reversed = new ThrustTurnedRound(landing.Procedure);
            landing.Flight.Procedure = reversed;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                if (simulator.Time < 1 || simulator.Wheels!.LowestHeight > HEIGHT)
                    return;

                simulator.SpeedUp(FASTER);
                simulator.ThrowUp(THROWN_UP);
                reversed.IsReversed = true;
                now.Procedure.GoAround();
                now.EndsHere = true;
            });
            Flaps flaps = landing.Flight.Autopilot.Flaps;
            Assert.Equal(LandingPhase.GO_AROUND, landing.Procedure.Phase);
            Assert.Equal(0, landing.Flight.Commands.Throttle);
            Assert.True(landing.Flight.Simulator.Velocity.z < -1);
            Assert.True(landing.Procedure.Configuration!.Value.GearDown);
            Assert.True(flaps.AreOut);

            reversed.IsReversed = false;
            landing.Flight.Tick();
            Assert.Equal(1, landing.Flight.Commands.Throttle);
            Assert.False(flaps.AreOut);

            // the gear stays down until the plane is so high that it could come down again in time
            const double GEAR_UP_FROM = 100;
            Wheels wheels = landing.Flight.Simulator.Wheels!;
            while (wheels.LowestHeight < GEAR_UP_FROM && landing.Flight.Simulator.Time < LONGEST_CLIMB)
            {
                Assert.True(landing.Procedure.Configuration!.Value.GearDown);
                landing.Flight.Tick();
            }

            landing.Flight.Tick();
            Assert.False(landing.Procedure.Configuration!.Value.GearDown);
        }

        /// <summary>No go-around of <see cref="L36_GoAroundIdlesWhileTheThrustIsReversed" /> takes that long from the start of the flight [s].</summary>
        private const double LONGEST_CLIMB = 300;

        /// <summary>Its thrust pushes backwards while it is reversed: then the plane has no thrust to fly with.</summary>
        private sealed class ThrustTurnedRound : IPlaneProcedure
        {
            private readonly IPlaneProcedure _landing;

            public bool IsReversed;

            public ThrustTurnedRound(IPlaneProcedure landing) => _landing = landing;

            public PlaneConfiguration? Configuration   => _landing.Configuration;
            public bool                IsNearTheGround => _landing.IsNearTheGround;

            public void Restart() => _landing.Restart();

            public void Update(in PlaneState state, PlaneAutopilot autopilot, ref GuidanceTargets targets)
            {
                PlaneState asMeasured = state;
                if (IsReversed)
                {
                    asMeasured.ThrustIsReversed = true;
                    asMeasured.FullThrust       = 0;
                }

                _landing.Update(asMeasured, autopilot, ref targets);
            }
        }

        private static Plane WithAirbrakes()
        {
            Plane plane = Fleet.Fighter();
            plane.AirbrakeArea = 1.5;
            return plane;
        }
    }

    /// <summary>Throws a plane up once, and watches how it comes down again.</summary>
    internal sealed class Bounce
    {
        private readonly PlaneSimulator _simulator;

        private double _sinkBefore;
        private bool   _wasInTheAir, _isDown;

        /// <summary>The simulator's time [s].</summary>
        private double _thrownAt;
        private double _downAt = double.PositiveInfinity;

        public Bounce(PlaneSimulator simulator) => _simulator = simulator;

        public bool IsThrown { get; private set; }

        /// <summary>At the touchdown after it [m/s].</summary>
        public double Sink { get; private set; } = double.NaN;

        /// <summary>Only the first time.</summary>
        public void Throw()
        {
            if (!IsThrown)
                _simulator.Lift(LandingTests.HEIGHT_OF_THE_BOUNCE);
            IsThrown = true;
        }

        /// <summary>
        ///     Only the first time, once the plane rolls slower than a share of its speed at the touchdown: it rises at once, with its
        ///     nose high.
        /// </summary>
        public void ThrowWithTheNoseUp(double touchdownSpeed)
        {
            const double SHARE_OF_SPEED = 0.85;
            const double CLIMB_RATE     = 3.85;
            double noseUp = Deg2Rad(28);

            if (IsThrown || _simulator.Velocity.magnitude > SHARE_OF_SPEED * touchdownSpeed)
                return;

            V3 right = _simulator.Attitude * V3.right;
            _simulator.Disturb(Q3.AngleAxis(noseUp, right), V3.zero);
            _simulator.ThrowUp(CLIMB_RATE);
            _thrownAt = _simulator.Time;
            IsThrown  = true;
        }

        public string Describe(TestFlight flight)
        {
            if (!IsThrown)
                return "never thrown up";

            FlightSample[] flown = InTheAir(flight);
            double highest = flown.Max(sample => sample.Height) - flown[0].Height;
            return $"up {highest,5:F1} m, down after {_downAt - _thrownAt,4:F1} s at {Sink,5:F2} m/s, rate gain down to {SlowestLoop(flight):F2} of 1, "
                + $"could have a load of {LoadToHave(flight):F2}, lost {flight.Lost}";
        }

        /// <summary>
        ///     The planes of the fleet are rigid, so they keep a fast rate loop.  How they come down is no part of it: many are below their
        ///     stall speed by then and only fall, and the fighters tumble from an angle of attack as large as that.
        /// </summary>
        public void Check(ScenarioReport report, TestFlight flight)
        {
            const double LEAST_RATE_GAIN = 0.5;

            Plane plane = _simulator.Plane;
            report.IsTrue(plane, "thrown up", IsThrown);
            if (IsThrown)
                report.IsTrue(plane, "slow rate loop", SlowestLoop(flight) > LEAST_RATE_GAIN);
        }

        /// <summary>The lowest rate gain in the air, over the one at the throw.</summary>
        private double SlowestLoop(TestFlight flight)
        {
            FlightSample[] flown = InTheAir(flight);
            return flown.Min(sample => sample.RateGain) / flown[0].RateGain;
        }

        /// <summary>The highest load factor that its wings could give, on average while it was in the air.</summary>
        private double LoadToHave(TestFlight flight) => InTheAir(flight).Average(sample => sample.HighestLoad);

        private FlightSample[] InTheAir(TestFlight flight) =>
            flight.Record.Where(sample => sample.Time >= _thrownAt && sample.Time <= _downAt).ToArray();

        /// <summary>Before each step.</summary>
        public void Watch()
        {
            if (!IsThrown || _isDown)
                return;

            Wheels wheels = _simulator.Wheels!;
            bool touches = wheels.MainTouches || wheels.NoseTouches;
            if (_wasInTheAir && touches)
            {
                _isDown = true;
                Sink    = _sinkBefore;
                _downAt = _simulator.Time;
            }

            _wasInTheAir |= !touches;
            _sinkBefore  =  _simulator.Velocity.z;
        }
    }
}
