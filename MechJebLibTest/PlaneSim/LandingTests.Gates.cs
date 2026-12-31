/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Planes that are too slow or too low at the gates.</summary>
    public partial class LandingTests
    {
        /// <summary>
        ///     It loses a fifth of its speed at each of these heights: just before a gate, and between the two.  It goes around once and
        ///     lands well.  Those of <see cref="CannotBeSaved" /> only have to go around.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 62)]
        [InlineData(true, 62)]
        [InlineData(false, 58)]
        [InlineData(true, 58)]
        [InlineData(false, 32)]
        [InlineData(true, 32)]
        public void L23_TooSlowOnTheFinal(bool far, double slowAt)
        {
            var report = new ScenarioReport(_output, $"L23 far {far} at {slowAt} m");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                FlySlowerFrom(slowAt, landing, report);

                report.Line(plane, $"lowest {landing.LowestInGoAround,5:F1} | {landing.Describe()}");
                report.IsTrue(plane, "goes around once", landing.Procedure.GoArounds == 1);
                if (!CannotBeSaved(plane, far, slowAt))
                    landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     With FAR a fifth less speed leaves these planes at their stall, and they sink faster than their engines spool up.  The
        ///     engines of the airliners are the slowest.
        /// </summary>
        private static bool CannotBeSaved(Plane plane, bool far, double slowAt)
        {
            if (!far)
                return false;

            bool isAirliner = plane.Name == Fleet.Airliner().Name || plane.Name == Fleet.SweptAirliner().Name;
            bool isHeavy = isAirliner || plane.Name == Fleet.AirlinerWithFlaps().Name || plane.Name == Fleet.WeakControls().Name;
            if (slowAt <= 32)
                return isHeavy;
            return slowAt <= 58 && isAirliner;
        }

        /// <param name="height">Of the lowest wheel [m].</param>
        /// <param name="landing"></param>
        /// <param name="report"></param>
        private static void FlySlowerFrom(double height, Landing landing, ScenarioReport report)
        {
            const double SLOWER = 0.8;

            bool isSlower = false;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                if (isSlower || simulator.Time < 1 || simulator.Wheels!.LowestHeight > height)
                    return;

                isSlower = true;
                simulator.SpeedUp(SLOWER);
            });
        }

        /// <summary>Asked to go around before it has found its speeds, it goes on to the runway.</summary>
        [PlaneFact]
        public void L27_AGoAroundThatComesTooEarly()
        {
            var report = new ScenarioReport(_output, "L27");
            Plane plane = Fleet.Airliner();
            Landing landing = OnFinal(plane, false, MakeRunway(false));
            landing.Procedure.GoAround();
            Assert.Equal(LandingPhase.TO_THE_FINAL, landing.Procedure.Phase);
            Assert.True(landing.Procedure.SpeedsMayChange);

            landing.Fly(report);
            report.Line(plane, landing.Describe());
            report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
            landing.CheckAll(report);
            report.AssertAllPassed();
        }

        /// <summary>Below this height of the wheels the engine has lost some of its thrust [m].</summary>
        private const double WEAK_BELOW = 200;

        /// <summary>
        ///     Only a quarter of the thrust is left.  Some planes don't stay on their path with it, and none of those could climb away:
        ///     they don't go around, and touch down gently where they get to.  Those that could climb away pass the first gate near
        ///     their path.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L24_WeakThrustOnTheFinal(bool far)
        {
            const double LEFT         = 0.25;
            const double FARTHEST_LOW = 10;

            var report = new ScenarioReport(_output, $"L24 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                double lowestBelowTheGate = 0;
                landing.Fly(report, now =>
                {
                    WeakenTheEngine(now, LEFT);
                    bool isPastTheGate = now.Flight.Simulator.Wheels!.LowestHeight < FIRST_GATE - 5;
                    if (now.Procedure.Phase == LandingPhase.FINAL && isPastTheGate)
                        lowestBelowTheGate = Math.Min(lowestBelowTheGate, now.Procedure.AbovePath);
                    now.EndsHere = now.Touched;
                });

                bool couldClimb = landing.Flight.Simulator.ThrustAt(1) > 1.1 * DragInAGoAround(landing, far);
                report.Line(plane, $"{lowestBelowTheGate,4:F0} m from the path past the gate, could climb {couldClimb} | {landing.Describe()}");
                if (couldClimb)
                    report.AtMost(plane, "below the path past the gate", -lowestBelowTheGate, FARTHEST_LOW);
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);

                // the propeller plane has so much drag that it is nearly one without an engine
                double highestSink = ScenarioReport.IsProp(plane) ? SinkWithoutEngine(plane) : 1.5;
                report.AtMost(plane, "sink", landing.Sink, highestSink);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The same where the runway lies higher than the ground before it: a plane that comes down before the runway flares over
        ///     that ground.  With FAR the planes have less drag, so there even less of the thrust is left.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, 0.25)]
        [InlineData(true, 0.1)]
        public void L24_WeakThrustBeforeAHighRunway(bool far, double left)
        {
            var report = new ScenarioReport(_output, $"L24 high runway far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Runway runway = MakeRunway(far);
                Landing landing = OnFinal(plane, far, runway, ground: new LowGroundBeforeTheRunway(runway));
                landing.Fly(report, now =>
                {
                    WeakenTheEngine(now, left);
                    now.EndsHere = now.Touched;
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
                report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngine(plane));
            }

            report.AssertAllPassed();
        }

        private sealed class LowGroundBeforeTheRunway : ITerrain
        {
            private const double LOWER = 30;

            private readonly Runway _runway;

            public LowGroundBeforeTheRunway(Runway runway) => _runway = runway;

            public double HeightAt(V3 place)
            {
                double along = _runway.Along(place);
                double height = _runway.HeightAt(along);
                return along < 0 ? height - LOWER : height;
            }
        }

        /// <param name="landing"></param>
        /// <param name="left">The share of its power that is left.</param>
        private static void WeakenTheEngine(Landing landing, double left)
        {
            PlaneSimulator simulator = landing.Flight.Simulator;
            bool isWeak = simulator.EngineShare < 1;
            if (!isWeak && simulator.Time > 1 && simulator.Wheels!.LowestHeight < WEAK_BELOW)
                simulator.EngineShare = left;
        }

        /// <summary>
        ///     Pushed aside after the first gate, with the thrust for this much of a climb at the speed of a go-around.  It goes around
        ///     when it can climb well, and else it lands beside the runway, also when it could barely climb.  When the player asks for
        ///     it, it always goes around.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, -0.02, false)]
        [InlineData(true, -0.02, false)]
        [InlineData(false, 0.02, false)]
        [InlineData(true, 0.02, false)]
        [InlineData(false, 0.05, false)]
        [InlineData(true, 0.05, false)]
        [InlineData(false, 0.08, false)]
        [InlineData(true, 0.08, false)]
        [InlineData(false, -0.02, true)]
        [InlineData(true, -0.02, true)]
        public void L28_GoesAroundWhenItCanClimb(bool far, double climb, bool isAsked)
        {
            const double PUSHED_AT = 50;
            const double PUSHED_BY = 40;
            const double IS_AWAY   = 100;

            var report = new ScenarioReport(_output, $"L28 far {far} climb {climb} asked {isAsked}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                bool isWeak = false;
                bool isPushed = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    double height = simulator.Wheels!.LowestHeight;
                    if (simulator.Time < 1 || height > WEAK_BELOW)
                        return;

                    if (!isWeak)
                    {
                        isWeak = true;
                        double thrust = DragInAGoAround(now, far) + climb * plane.Mass * PlaneSimulator.GRAVITY;
                        simulator.EngineShare = thrust / simulator.ThrustAt(1);
                    }

                    if (!isPushed && height < PUSHED_AT)
                    {
                        isPushed = true;
                        simulator.Shift(Globe.RightOf(simulator.Place, now.Runway.DirectionAt(simulator.Place)), PUSHED_BY);
                        if (isAsked)
                            now.Procedure.GoAround();
                    }

                    bool isAway = now.Procedure.GoArounds > 0 && height > IS_AWAY;
                    now.EndsHere = now.Touched || isAway;
                });

                report.Line(plane, $"lowest {landing.LowestInGoAround,5:F1} | {landing.Describe()}");
                bool canClimb = climb >= EngineRule.LEAST_CLIMB;
                bool goesAround = canClimb || isAsked;
                report.IsTrue(plane, $"{landing.Procedure.GoArounds} go-arounds", landing.Procedure.GoArounds == (goesAround ? 1 : 0));
                if (canClimb)
                    report.IsTrue(plane, "comes down", !landing.Touched);
                else
                {
                    // one that was asked for ends without the thrust to hold its height, as in L44
                    double highestSink = isAsked ? SinkWithoutEngine(plane) : 1.5;
                    report.AtMost(plane, "sink", landing.Sink, highestSink);
                    landing.CheckTheSpeed(report);
                }
            }

            report.AssertAllPassed();
        }

        /// <summary>In level flight, with the gear and the flaps out [kN].</summary>
        private static double DragInAGoAround(Landing landing, bool far)
        {
            const double SPEED_OVER_APPROACH = 1.1;

            GlideTable table = SimulatedGlideTable.For(landing.Flight.Simulator.Plane, far, 1);
            PlaneState state = landing.Flight.Adapter.ReadState();
            table.Prepare(state.Mass, state.Gravity);
            double speed = SPEED_OVER_APPROACH * landing.Procedure.ApproachSpeed;
            double dragOverWeight = (1 + TouchdownPredictor.GEAR_DRAG) * table.DragOverWeight(state.Height, speed, 1);
            return dragOverWeight * state.Mass * state.Gravity;
        }
    }
}
