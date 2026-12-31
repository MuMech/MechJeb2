/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Planes.Procedures;
using Xunit;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Go-arounds without the thrust for one: the plane comes down again, on its wheels.</summary>
    public partial class LandingTests
    {
        /// <summary>A gear in the game takes this long to come down, at most [s].</summary>
        internal const double GEAR_NEEDS = 5;

        /// <summary>The engine dies this long after the go-around has begun, near the lowest place of it.</summary>
        [PlaneTheory]
        [InlineData(false, 50)]
        [InlineData(true, 50)]
        [InlineData(false, 30)]
        [InlineData(true, 30)]
        public void L50_EngineDiesEarlyInAGoAround(bool far, double brokenOffAt)
        {
            const double DIES_AFTER = 5;

            var report = new ScenarioReport(_output, $"L50 far {far} from {brokenOffAt} m");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                double begunAt = double.PositiveInfinity;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (BreaksOffBelow(brokenOffAt, now))
                        begunAt = simulator.Time;
                    if (simulator.Time > begunAt + DIES_AFTER)
                        simulator.EngineIsDead = true;
                });

                CheckTheLandingWithoutAnEngine(report, plane, landing, SinkWithoutEngineLow(plane));
            }

            report.AssertAllPassed();
        }

        /// <summary>The engine dies when the plane has climbed to 100 m, over the runway or past its end.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L51_EngineDiesHighInAGoAround(bool far)
        {
            const double BROKEN_OFF_AT = 50;
            const double DIES_AT       = 100;

            var report = new ScenarioReport(_output, $"L51 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                // it barely climbs, and comes down before it is so high: L50 and L64 are for it
                if (ScenarioReport.IsProp(plane))
                    continue;

                Landing landing = OnFinal(plane, far, MakeRunway(far));
                landing.Fly(report, now =>
                {
                    BreaksOffBelow(BROKEN_OFF_AT, now);
                    PlaneSimulator simulator = now.Flight.Simulator;
                    bool isHigh = now.Procedure.GoArounds > 0 && simulator.Wheels!.LowestHeight > DIES_AT;
                    if (isHigh)
                        simulator.EngineIsDead = true;
                });

                report.IsTrue(plane, "doesn't climb to 100 m", landing.Flight.Simulator.EngineIsDead);
                CheckTheLandingWithoutAnEngine(report, plane, landing, SinkWithoutEngineLow(plane));
            }

            report.AssertAllPassed();
        }

        /// <summary>The reversers stay closed on the engine after the go-around has begun: the plane has no thrust to fly with.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L43_ReversersThatNeverOpen(bool far)
        {
            const double BROKEN_OFF_AT = 50;

            var report = new ScenarioReport(_output, $"L43 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                var reversed = new ThrustTurnedRound(landing.Procedure);
                landing.Flight.Procedure = reversed;
                landing.Fly(report, now =>
                {
                    if (BreaksOffBelow(BROKEN_OFF_AT, now))
                        reversed.IsReversed = true;

                    // the engine of the simulator can't brake on the ground
                    if (now.Touched)
                        reversed.IsReversed = false;
                });

                CheckTheLandingWithoutAnEngine(report, plane, landing, SinkWithoutEngineLow(plane));
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The player asks for a go-around that the engine is too weak for: the plane flies on as far as it can, and touches down
        ///     gently.  It still stops on the runway.
        /// </summary>
        [PlaneTheory]
        [InlineData(false, -0.02)]
        [InlineData(true, -0.02)]
        [InlineData(false, -0.05)]
        [InlineData(true, -0.05)]
        public void L44_AskedForWithTooLittleThrust(bool far, double climb)
        {
            const double BROKEN_OFF_AT = 50;

            var report = new ScenarioReport(_output, $"L44 far {far} climb {climb}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                bool isWeak = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (!isWeak && simulator.Time > 1 && simulator.Wheels!.LowestHeight < WEAK_BELOW)
                    {
                        isWeak = true;
                        double thrust = DragInAGoAround(now, far) + climb * plane.Mass * PlaneSimulator.GRAVITY;
                        simulator.EngineShare = Max(thrust, 0) / simulator.ThrustAt(1);
                    }

                    BreaksOffBelow(BROKEN_OFF_AT, now);
                });

                CheckTheLandingWithoutAnEngine(report, plane, landing, SinkWithoutEngine(plane));
                landing.CheckTheSpeed(report);
                report.AtMost(plane, "stopping place", landing.Runway.Along(landing.Flight.Simulator.Place), landing.Runway.Length);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The player breaks the landing off just before the touchdown, with an engine that loses its thrust at the same moment.  The
        ///     plane comes down on its wheels and stops on the runway, as after any other landing.
        /// </summary>
        /// <param name="far"></param>
        /// <param name="height">Of the lowest wheel [m].</param>
        /// <param name="shareOfDrag">What is left of the thrust, over the drag of the plane in a go-around.</param>
        [PlaneTheory]
        [InlineData(false, 5, 0.8)]
        [InlineData(true, 5, 0.8)]
        [InlineData(false, 10, 0.8)]
        [InlineData(true, 10, 0.8)]
        [InlineData(false, 30, 0.8)]
        [InlineData(true, 30, 0.8)]
        [InlineData(false, 5, 0.1)]
        [InlineData(true, 5, 0.1)]
        [InlineData(false, 10, 0.1)]
        [InlineData(true, 10, 0.1)]
        [InlineData(false, 30, 0.1)]
        [InlineData(true, 30, 0.1)]
        public void L64_AskedForNearTheGroundWithTooLittleThrust(bool far, double height, double shareOfDrag)
        {
            // with less than half of it the plane comes down as without an engine
            bool isNearlyDead = shareOfDrag < 0.5;

            var report = new ScenarioReport(_output, $"L64 far {far} from {height} m with {shareOfDrag} of the drag");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    LandingPhase phase = now.Procedure.Phase;
                    bool isLanding = phase == LandingPhase.FINAL || phase == LandingPhase.FLARE;
                    bool isFirst = now.Procedure.GoArounds == 0 && simulator.Time > 1;
                    if (!isLanding || !isFirst || now.Touched || simulator.Wheels!.LowestHeight > height)
                        return;

                    simulator.EngineShare = shareOfDrag * DragInAGoAround(now, far) / simulator.ThrustAt(1);
                    now.Procedure.GoAround();
                });

                double highestSink = isNearlyDead ? SinkWithoutEngineLow(plane) : SinkWithoutEngine(plane);
                CheckTheLandingWithoutAnEngine(report, plane, landing, highestSink);
                landing.CheckTheSpeed(report);
                report.AtMost(plane, "stopping place", landing.Runway.Along(landing.Flight.Simulator.Place), landing.Runway.Length);
            }

            report.AssertAllPassed();
        }

        /// <summary>A strong plane that touches the runway for a moment, after a throw or a bounce, climbs away all the same.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L60_AStrongPlaneThatTouchesClimbsAway(bool far)
        {
            const double ASKED_AT   = 1;
            const double THROWN_BY  = -2;
            const double IS_AWAY    = 100;

            var report = new ScenarioReport(_output, $"L60 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    double height = simulator.Wheels!.LowestHeight;
                    bool isFlaring = now.Procedure.Phase == LandingPhase.FLARE && now.Procedure.GoArounds == 0;
                    if (isFlaring && height < ASKED_AT)
                    {
                        // thrown down, it touches before the pull can stop it
                        simulator.ThrowUp(THROWN_BY);
                        now.Procedure.GoAround();
                    }

                    now.EndsHere = now.Procedure.GoArounds > 0 && height > IS_AWAY;
                });

                report.Line(plane, $"lowest {landing.LowestInGoAround,5:F1} | {landing.Describe()}");
                report.IsTrue(plane, "doesn't touch the runway", landing.Touched);
                report.IsTrue(plane, "doesn't climb away", landing.EndsHere);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     In a go-around the engine comes and goes until the plane is down or away.  Low down the plane lands without it.  Higher up
        ///     it goes on climbing between the short breaks.  Either way it doesn't go around once more near the ground.
        /// </summary>
        /// <param name="far"></param>
        /// <param name="from">Of the lowest wheel, where that begins in the go-around [m].</param>
        /// <param name="period">Half of it the engine is off [s].</param>
        [PlaneTheory]
        [InlineData(false, 20, 2)]
        [InlineData(true, 20, 2)]
        [InlineData(false, 20, 4)]
        [InlineData(true, 20, 4)]
        [InlineData(false, 20, 8)]
        [InlineData(true, 20, 8)]
        [InlineData(false, 180, 2)]
        [InlineData(true, 180, 2)]
        [InlineData(false, 180, 4)]
        [InlineData(true, 180, 4)]
        [InlineData(false, 180, 8)]
        [InlineData(true, 180, 8)]
        public void L61_EngineComesAndGoesInAGoAround(bool far, double from, double period)
        {
            const double BROKEN_OFF_AT = 50;
            const double LASTS         = 40;

            var report = new ScenarioReport(_output, $"L61 far {far} from {from} m every {period} s");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                // it doesn't climb that high
                if (ScenarioReport.IsProp(plane) && from > BROKEN_OFF_AT)
                    continue;

                Landing landing = OnFinal(plane, far, MakeRunway(far));
                double begunAt = double.PositiveInfinity;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    BreaksOffBelow(BROKEN_OFF_AT, now);
                    bool isInIt = now.Procedure.Phase == LandingPhase.GO_AROUND && simulator.Wheels!.LowestHeight > from;
                    if (isInIt && double.IsInfinity(begunAt))
                        begunAt = simulator.Time;

                    double since = simulator.Time - begunAt;
                    bool isOff = since >= 0 && since < LASTS && since % period < period / 2;
                    simulator.EngineIsDead = isOff && !now.Touched;
                });
                report.IsTrue(plane, "never begins", !double.IsInfinity(begunAt));
                CheckTheLandingWithoutAnEngine(report, plane, landing, SinkWithoutEngineLow(plane));
            }

            report.AssertAllPassed();
        }

        /// <summary>The same on the final, down to the touchdown.  A plane whose engine is lost so low doesn't go around.</summary>
        [PlaneTheory]
        [InlineData(false, 120, 2)]
        [InlineData(true, 120, 2)]
        [InlineData(false, 120, 4)]
        [InlineData(true, 120, 4)]
        [InlineData(false, 120, 8)]
        [InlineData(true, 120, 8)]
        [InlineData(false, 250, 2)]
        [InlineData(true, 250, 2)]
        [InlineData(false, 250, 8)]
        [InlineData(true, 250, 8)]
        public void L62_EngineComesAndGoesOnTheFinal(bool far, double from, double period)
        {
            const double HIGHEST_BANK = 5;

            var report = new ScenarioReport(_output, $"L62 far {far} from {from} m every {period} s");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                double begunAt = double.PositiveInfinity;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    bool isBelow = simulator.Time > 1 && simulator.Wheels!.LowestHeight < from;
                    if (isBelow && double.IsInfinity(begunAt))
                        begunAt = simulator.Time;

                    double since = simulator.Time - begunAt;
                    bool isOff = since >= 0 && since % period < period / 2;
                    simulator.EngineIsDead = isOff && !now.Touched;
                });
                report.Line(plane, landing.Describe());
                report.IsTrue(plane, $"{landing.Procedure.GoArounds} go-arounds", landing.Procedure.GoArounds == 0);
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
                report.IsTrue(plane, "never stopped", landing.HasStopped);
                report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngineLow(plane));
                report.AtMost(plane, "bank", Abs(landing.Bank), HIGHEST_BANK);
            }

            report.AssertAllPassed();
        }

        /// <summary>One physics step without thrust changes nothing: a landing lands, and a go-around climbs away and lands after it.</summary>
        [PlaneTheory]
        [InlineData(false, 100, false)]
        [InlineData(true, 100, false)]
        [InlineData(false, 25, false)]
        [InlineData(true, 25, false)]
        [InlineData(false, 40, true)]
        [InlineData(true, 40, true)]
        public void L63_OneStepWithoutThrust(bool far, double height, bool goesAround)
        {
            const double BROKEN_OFF_AT = 60;

            var report = new ScenarioReport(_output, $"L63 far {far} at {height} m goes around {goesAround}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(far));
                int steps = 0;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (goesAround)
                        BreaksOffBelow(BROKEN_OFF_AT, now);
                    bool isThere = simulator.Time > 1 && simulator.Wheels!.LowestHeight < height;
                    simulator.EngineIsDead = isThere && steps == 0;
                    if (isThere)
                        steps++;
                });
                report.Line(plane, landing.Describe());
                report.IsTrue(plane, $"{landing.Procedure.GoArounds} go-arounds", landing.Procedure.GoArounds == (goesAround ? 1 : 0));
                landing.CheckAll(report);
            }

            report.AssertAllPassed();
        }

        /// <summary>The player breaks the first landing off when the wheels are below this height [m].</summary>
        /// <returns>He does it now.</returns>
        private static bool BreaksOffBelow(double height, Landing landing)
        {
            PlaneSimulator simulator = landing.Flight.Simulator;
            bool isOnItsFirstFinal = landing.Procedure.Phase == LandingPhase.FINAL && landing.Procedure.GoArounds == 0;
            if (!isOnItsFirstFinal || simulator.Time < 1 || simulator.Wheels!.LowestHeight > height)
                return false;

            landing.Procedure.GoAround();
            return true;
        }

        private static void CheckTheLandingWithoutAnEngine(ScenarioReport report, Plane plane, Landing landing, double highestSink)
        {
            const double HIGHEST_BANK = 5;

            report.Line(plane, $"lowest {landing.LowestInGoAround,5:F1} gear for {landing.TimeWithGear,5:F1} s | {landing.Describe()}");
            report.IsTrue(plane, "one go-around", landing.Procedure.GoArounds == 1);
            report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
            report.IsTrue(plane, $"the gear is down for {landing.TimeWithGear:F1} s only", landing.TimeWithGear >= GEAR_NEEDS);
            report.IsTrue(plane, "never stopped", landing.HasStopped);
            report.AtMost(plane, "sink", landing.Sink, highestSink);
            report.AtMost(plane, "bank", Abs(landing.Bank), HIGHEST_BANK);
        }
    }
}
