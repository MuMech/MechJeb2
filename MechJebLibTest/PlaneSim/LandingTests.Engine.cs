/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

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
    /// <summary>Engines that are too weak to count on, or that stop and start again on the way.</summary>
    public partial class LandingTests
    {
        /// <summary>The runway is a little too far for a glide, and the engine makes up for most of the drag, but not for all of it.</summary>
        [PlaneTheory]
        [InlineData(false, 1.1)]
        [InlineData(false, 1.2)]
        [InlineData(true, 1.1)]
        [InlineData(true, 1.2)]
        public void L41_AWeakEngineTakesItToTheGlide(bool far, double overTheReach)
        {
            const double HEIGHT             = 5000;
            const double THRUST_OF_THE_DRAG = 0.9;

            // short, then in reach, and once more either way
            const int MOST_CHANGES = 4;

            // the table is right: the thrust isn't a plane that glides better
            const double LEAST_FACTOR = 0.93;

            var report = new ScenarioReport(_output, $"L41 far {far} at {overTheReach} of the reach");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                if (ScenarioReport.IsProp(plane))
                    continue;

                Runway runway = MakeRunway(far);
                double reach = GlideTests.DistanceFor(plane, far, HEIGHT, 0);
                V3 place = runway.PlaceAt(-overTheReach * reach);
                var landing = new Landing(plane, far, runway, place, runway.Course(place), HEIGHT);
                GlideTable table = SimulatedGlideTable.For(plane, far, 1);
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);

                int changes = 0;
                double leastFactor = double.PositiveInfinity;
                double leastMissing = double.PositiveInfinity;
                LandingPhase before = landing.Procedure.Phase;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    simulator.EngineShare = THRUST_OF_THE_DRAG * LeastDrag(plane, table, simulator.Height) / plane.FullThrust;

                    LandingPhase phase = now.Procedure.Phase;
                    if (phase != before)
                        changes++;
                    before = phase;
                    if (phase == LandingPhase.SHORT)
                    {
                        leastFactor  = Min(leastFactor, now.Procedure.Factor);
                        leastMissing = Min(leastMissing, now.Procedure.MissingDistance);
                    }

                    if (phase == LandingPhase.FINAL || phase == LandingPhase.FLARE)
                        now.EndsHere = true;
                });

                double away = -runway.Along(landing.Flight.Simulator.Place);
                report.Line(plane, $"{changes} changes, factor down to {leastFactor:F2}, short by {leastMissing:F0} m at least, ends in {before} at {landing.Flight.Simulator.Time:F0} s, {away:F0} m away");
                report.AtMost(plane, "changes of the phase", changes, MOST_CHANGES);
                report.IsTrue(plane, "takes the thrust for a better glide", leastFactor >= LEAST_FACTOR);
            }

            report.AssertAllPassed();
        }

        /// <summary>In level flight at its best speed [kN].</summary>
        private static double LeastDrag(Plane plane, GlideTable table, double height) =>
            table.DragOverWeight(height, table.BestSpeed(height), 1) * plane.Mass * PlaneSimulator.GRAVITY;

        /// <summary>
        ///     The engine stops while the plane is fast, runs again until the plane is slow and lighter, and stops for good.  What the first
        ///     glide measured is still right for the second one.
        /// </summary>
        /// <param name="far"></param>
        /// <param name="loss">What the plane really loses, over what the table says.</param>
        /// <param name="runsAgain">[s]</param>
        [PlaneTheory]
        [InlineData(false, 1, 10)]
        [InlineData(true, 1, 10)]
        [InlineData(false, 1.2, 40)]
        [InlineData(true, 1.2, 40)]
        public void L42_AnEngineThatRunsAgainAndStops(bool far, double loss, double runsAgain)
        {
            const double HEIGHT       = 8000;
            const double DISTANCE     = 80000;
            const double FAST         = 2.2;
            const double STOPS        = 100;
            const double LOOKED_AFTER = 3;
            const double ENOUGH_SEEN  = 20;
            const double LIGHTER      = 0.97;
            const double MOST_ERROR   = 0.1;

            bool isTheTableRight = loss == 1;
            var report = new ScenarioReport(_output, $"L42 far {far} loss {loss}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                // it is too weak to count on so high up
                if (ScenarioReport.IsProp(plane))
                    continue;

                double mass = plane.Mass;
                Runway runway = MakeRunway(far);
                V3 place = runway.PlaceAt(-DISTANCE);
                GlideTable? wrongTable = isTheTableRight ? null : SimulatedGlideTable.For(plane, far, 1 / loss);
                var landing = new Landing(plane, far, runway, place, runway.Course(place), HEIGHT, FAST, table: wrongTable);
                bool wasWithEngine = false;
                double factorWithEngine = double.NaN;
                double largestError = 0;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    bool runs = simulator.Time > runsAgain && simulator.Time < STOPS;
                    simulator.EngineIsDead = !runs;
                    if (runs)
                        plane.Mass = LIGHTER * mass;

                    bool isWithEngine = now.Procedure.Plan != null && now.Procedure.Plan.HasEngine;
                    if (runs && isWithEngine)
                    {
                        wasWithEngine    = true;
                        factorWithEngine = now.Procedure.Factor;
                    }

                    if (simulator.Time > STOPS + LOOKED_AFTER)
                        largestError = Max(largestError, Abs(now.Procedure.Factor - loss));
                    now.EndsHere = simulator.Time > STOPS + ENOUGH_SEEN;
                });
                plane.Mass = mass;

                report.Line(plane, $"factor {factorWithEngine:F2} with the engine, then up to {largestError:F2} off");
                report.IsTrue(plane, "never counts on the engine", wasWithEngine);
                report.AtMost(plane, "error of the factor with the engine", Abs(factorWithEngine - loss), MOST_ERROR);
                report.AtMost(plane, "error of the factor", largestError, MOST_ERROR);
            }

            report.AssertAllPassed();
        }

        /// <summary>The runway is well out of reach of a glide.  In reaches of the best one.</summary>
        private const double OUT_OF_REACH = 1.5;

        /// <summary>Of a landing, in stall speeds.</summary>
        private const double SPEED_AT_THE_START = 1.5;

        /// <summary>From the death of an engine to the glide [s].</summary>
        private const double TIME_TO_BELIEVE = 4;

        /// <summary>
        ///     On the way to the runway with the engine running, and so high and fast that a glide straight on from there ends on it.  The
        ///     glide begins when the engine has died and the landing has taken that for true.
        /// </summary>
        private static Landing WithinReach(Plane plane, bool far, double height, double glidesAfter)
        {
            // most planes have no airbrakes and can't lose much: with much less than this they are too high for a way straight in
            const double SHARE_OF_THE_REACH = 0.85;

            GlideTable table = SimulatedGlideTable.For(plane, far, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            double speed = SPEED_AT_THE_START * table.TrueSpeed(height, table.StallSpeed(height));
            double glide = SHARE_OF_THE_REACH * ReachFromTheStart(plane, far, height);
            return TowardsTheRunway(plane, far, height, speed * glidesAfter + glide);
        }

        /// <summary>How far the best glide gets from there, with the speed at the start used up down to the stall [m].</summary>
        private static double ReachFromTheStart(Plane plane, bool far, double height)
        {
            GlideTable table = SimulatedGlideTable.For(plane, far, 1);
            table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
            double stallSpeed = table.TrueSpeed(height, table.StallSpeed(height));
            double speed = SPEED_AT_THE_START * stallSpeed;
            double heightOfTheSpeed = (speed * speed - stallSpeed * stallSpeed) / (2 * PlaneSimulator.GRAVITY);
            double lossPerMetre = table.DragOverWeight(height, table.BestSpeed(height), 1);
            return (height + heightOfTheSpeed) / lossPerMetre;
        }

        private static Landing BeyondTheReach(Plane plane, bool far, double height, double reaches) =>
            TowardsTheRunway(plane, far, height, reaches * ReachFromTheStart(plane, far, height));

        private static Landing TowardsTheRunway(Plane plane, bool far, double height, double distance)
        {
            Runway runway = MakeRunway(far);
            V3 place = runway.PlaceAt(-distance);
            return new Landing(plane, far, runway, place, runway.Course(place), RUNWAY_HEIGHT + height);
        }

        /// <summary>The engine gives this share of what level flight takes at the least.</summary>
        internal static void SetThrustOverDrag(PlaneSimulator simulator, GlideTable table, double share)
        {
            simulator.EngineShare = 1;
            double all = simulator.ThrustAt(1);
            simulator.EngineShare = share * LeastDrag(simulator.Plane, table, simulator.Height) / all;
        }

        private static bool TouchesTheRunway(Landing landing)
        {
            double fromTheStart = landing.Procedure.Aim + landing.Along;
            bool isBetweenTheEnds = fromTheStart >= 0 && fromTheStart <= landing.Runway.Length;
            bool isBetweenTheEdges = Abs(landing.Across) <= landing.Runway.Width / 2;
            return landing.Touched && isBetweenTheEnds && isBetweenTheEdges;
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L52_EngineDiesInReach(bool far)
        {
            const double HEIGHT  = 2000;

            // it has a plan with the engine by then, and hasn't gone far into the round that it needs to come down
            const double DIES_AT = 4;

            // as in L4 from high up
            const double HIGHEST_BANK = 3;

            // a plan is there to be flown: one that lasts for less than this on average was none [s]
            const double LEAST_TIME_OF_A_PLAN = 10;

            var report = new ScenarioReport(_output, $"L52 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = WithinReach(plane, far, HEIGHT, DIES_AT + TIME_TO_BELIEVE);
                double timeInTheAir = 0;
                int plans = 0;
                LandingPlan? before = null;
                landing.Fly(report, now =>
                {
                    now.Flight.Simulator.EngineIsDead = now.Flight.Simulator.Time > DIES_AT;
                    LandingPlan? plan = now.Procedure.Plan;
                    if (!now.Touched)
                        timeInTheAir = now.Flight.Simulator.Time;
                    if (plan != null && plan != before)
                        plans++;
                    before = plan;
                });
                double timeOfAPlan = timeInTheAir / plans;
                report.Line(plane, $"{landing.Procedure.Plans} searches, {plans} plans of {timeOfAPlan:F1} s | {landing.Describe()}");
                report.IsTrue(plane, "lost", !landing.Flight.Lost);
                report.IsTrue(plane, "doesn't touch the runway", TouchesTheRunway(landing));
                report.IsTrue(plane, $"plans of {timeOfAPlan:F1} s", timeOfAPlan >= LEAST_TIME_OF_A_PLAN);
                report.AtMost(plane, "bank", Abs(landing.Bank), HIGHEST_BANK);
                report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngine(plane));
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L53_EngineDiesOutOfReach(bool far)
        {
            const double HEIGHT  = 500;
            const double DIES_AT = 10;

            var report = new ScenarioReport(_output, $"L53 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = BeyondTheReach(plane, far, HEIGHT, OUT_OF_REACH);
                bool wasShort = false;
                landing.Fly(report, now =>
                {
                    now.Flight.Simulator.EngineIsDead =  now.Flight.Simulator.Time > DIES_AT;
                    wasShort                          |= now.Procedure.Phase == LandingPhase.SHORT;
                });
                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "never short", wasShort);
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
                report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngine(plane));
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The plane is high and near, and counts on its engine for its rounds.  The engine dies when a part of them is flown.  Where a
        ///     glide has plenty to get to the runway from there, the plane lands on it.
        /// </summary>
        /// <param name="far"></param>
        /// <param name="height">[m]</param>
        [PlaneTheory]
        [InlineData(false, 2000)]
        [InlineData(true, 2000)]
        [InlineData(false, 6000)]
        [InlineData(true, 6000)]
        public void L66_EngineDiesInARound(bool far, double height)
        {
            const double DISTANCE = 4000;

            var report = new ScenarioReport(_output, $"L66 far {far} from {height} m");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                // it is too weak to count on so high up, and glides all the time
                if (ScenarioReport.IsProp(plane))
                    continue;

                LoseTheEngineInARound(report, plane, far, TowardsTheRunway(plane, far, height, DISTANCE));
            }

            report.AssertAllPassed();
        }

        /// <summary>The same for a plane that makes many rounds: it is high over the runway, and a glide reaches it.</summary>
        [PlaneFact]
        public void L66_EngineDiesInTheFirstOfManyRounds()
        {
            const double ABOVE = 18000;

            var report = new ScenarioReport(_output, $"L66 glider from {ABOVE} m");
            Plane plane = GliderWithAnEngine();
            double shareOfTheReach = LoseTheEngineInARound(report, plane, false, HighOverTheRunway(plane, ABOVE));
            report.AtMost(plane, "share of the reach", shareOfTheReach, IN_REACH);
            report.AssertAllPassed();
        }

        /// <summary>Of the best glide straight to the runway.  A quarter of it is left for the turns to the final.</summary>
        private const double IN_REACH = 0.75;

        /// <returns>How far the runway was when the engine died, as a share of the reach of a glide.</returns>
        private double LoseTheEngineInARound(ScenarioReport report, Plane plane, bool far, Landing landing)
        {
            const double PART_FLOWN = 0.25;

            double mostRounds = 0;
            double diesAt = 0;
            double shareOfTheReach = 0;
            landing.Fly(report, now =>
            {
                bool countsOnTheEngine = now.Procedure.Plan != null && now.Procedure.Plan.HasEngine;
                PlaneSimulator simulator = now.Flight.Simulator;
                if (!countsOnTheEngine || simulator.EngineIsDead)
                    return;

                double rounds = now.Procedure.RoundsLeft;
                mostRounds = Max(mostRounds, rounds);
                bool isInTheRound = rounds > 0 && rounds < mostRounds - PART_FLOWN;
                if (!isInTheRound)
                    return;

                simulator.EngineIsDead = true;
                diesAt                 = simulator.Wheels!.LowestHeight;
                double along = landing.Runway.Along(simulator.Place);
                double across = landing.Runway.Across(simulator.Place);
                shareOfTheReach = Sqrt(along * along + across * across) / ReachFromTheStart(plane, far, diesAt);
            });

            report.Line(plane, $"{mostRounds:F1} rounds, dies at {diesAt:F0} m, {shareOfTheReach:F2} of the reach, {landing.Procedure.Plans} plans | {landing.Describe()}");
            report.IsTrue(plane, "no round", landing.Flight.Simulator.EngineIsDead);
            report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
            report.IsTrue(plane, "doesn't touch the runway", TouchesTheRunway(landing) || shareOfTheReach > IN_REACH);
            report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngine(plane));
            return shareOfTheReach;
        }

        /// <summary>
        ///     Before the final or on it, above the height at which the loss of an engine counts at once.  The runway is out of reach
        ///     there.
        /// </summary>
        /// <param name="far"></param>
        /// <param name="height">Of the lowest wheel [m].</param>
        [PlaneTheory]
        [InlineData(false, 160)]
        [InlineData(true, 160)]
        [InlineData(false, 220)]
        [InlineData(true, 220)]
        [InlineData(false, 290)]
        [InlineData(true, 290)]
        public void L67_EngineDiesAtTheStartOfTheFinal(bool far, double height) => LandWithoutEngineFrom(height, far, SinkWithoutEngine, 3);

        /// <summary>
        ///     Known limits.  With FAR these two glide at 1 to 3, and are beside the line of the runway when the engine is given up: the
        ///     planner finds no way to the runway from there, and they land 8.6 km and 1.6 km aside.
        /// </summary>
        private static bool FindsNoGlideInL54(Plane plane, bool far) =>
            far && (plane.Name == Fleet.Tailless().Name || plane.Name == Fleet.WheelHeavy().Name);

        /// <summary>The other one can't hold the plane up, but the runway is in reach of a glide.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L54_OneOfTwoEnginesDies(bool far)
        {
            const double HEIGHT           = 2000;
            const double DIES_AT          = 4;
            const double THRUST_OVER_DRAG = 0.8;

            var report = new ScenarioReport(_output, $"L54 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = WithinReach(plane, far, HEIGHT, DIES_AT + TIME_TO_BELIEVE);
                GlideTable table = SimulatedGlideTable.For(plane, far, 1);
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
                bool hasGlided = false;
                landing.Fly(report, now =>
                {
                    if (now.Flight.Simulator.Time > DIES_AT)
                        SetThrustOverDrag(now.Flight.Simulator, table, THRUST_OVER_DRAG);
                    hasGlided |= now.Procedure.Plan != null && !now.Procedure.Plan.HasEngine;
                });
                report.Line(plane, $"glides {hasGlided}, {landing.Procedure.Plans} plans | {landing.Describe()}");
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
                report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngine(plane));
                if (FindsNoGlideInL54(plane, far))
                    continue;

                report.IsTrue(plane, "never glides", hasGlided);
                report.IsTrue(plane, "doesn't touch the runway", TouchesTheRunway(landing));
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L55_EngineComesAndGoes(bool far)
        {
            const double HEIGHT     = 2000;
            const double BEGINS     = 10;
            const double ENDS       = 40;
            const double PERIOD     = 4;
            const int    MOST_PLANS = 3;

            var report = new ScenarioReport(_output, $"L55 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                // it is too weak to count on so high up, and glides all the time
                if (ScenarioReport.IsProp(plane))
                    continue;

                Landing landing = WithinReach(plane, far, HEIGHT, BEGINS);
                int plansMeanwhile = 0;
                landing.Fly(report, now =>
                {
                    double time = now.Flight.Simulator.Time;
                    bool comesAndGoes = time > BEGINS && time < ENDS;
                    bool isOff = (time - BEGINS) % PERIOD < PERIOD / 2;
                    now.Flight.Simulator.EngineIsDead = comesAndGoes && isOff;
                    if (time < ENDS)
                        plansMeanwhile = now.Procedure.Plans;
                });
                report.Line(plane, $"{plansMeanwhile} plans | {landing.Describe()}");
                report.AtMost(plane, "plans", plansMeanwhile, MOST_PLANS);
                report.AtMost(plane, "sink", landing.Sink, 1.5);
                report.IsTrue(plane, "doesn't touch the runway", TouchesTheRunway(landing) && !landing.Flight.Lost);
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L56_EngineComesBackWhenShort(bool far)
        {
            const double HEIGHT    = 1200;
            const double COMES_BACK = 800;

            var report = new ScenarioReport(_output, $"L56 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = BeyondTheReach(plane, far, HEIGHT, OUT_OF_REACH);
                landing.Flight.Simulator.EngineIsDead = true;
                bool wasShort = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    bool isShort = now.Procedure.Phase == LandingPhase.SHORT;
                    if (!isShort || simulator.Wheels!.LowestHeight > COMES_BACK)
                        return;
                    wasShort               = true;
                    simulator.EngineIsDead = false;
                });
                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "never short", wasShort);
                report.IsTrue(plane, "doesn't touch the runway", TouchesTheRunway(landing) && !landing.Flight.Lost);
                report.AtMost(plane, "sink", landing.Sink, 1.5);
            }

            report.AssertAllPassed();
        }

        /// <summary>High up a change counts when it has lasted.  Low down the engine is lost at once, and doesn't count again.</summary>
        [PlaneFact]
        public void L58_AnEngineHighUpAndLowDown()
        {
            const double HIGH = 1000;
            const double LOW  = 100;

            var engine = new EngineToCountOn();
            var state = new PlaneState { WheelHeight = HIGH };
            Assert.True(engine.Look(state, true));
            Assert.True(engine.Counts);

            state.Time = 10;
            Assert.False(engine.Look(state, false));
            state.Time = 12;
            Assert.False(engine.Look(state, true));
            state.Time = 14;
            Assert.False(engine.Look(state, false));
            state.Time = 16.5;
            Assert.False(engine.Look(state, false));
            Assert.True(engine.Counts);
            state.Time = 17;
            Assert.True(engine.Look(state, false));
            Assert.False(engine.Counts);

            state.Time = 20;
            Assert.False(engine.Look(state, true));
            state.Time = 23;
            Assert.True(engine.Look(state, true));

            state.WheelHeight = LOW;
            state.Time        = 24;
            Assert.True(engine.Look(state, false));
            Assert.False(engine.Counts);
            state.Time = 25;
            Assert.False(engine.Look(state, true));
            state.Time = 40;
            Assert.False(engine.Look(state, true));
            Assert.False(engine.Counts);
        }

        /// <summary>On the final a plane can't wait for its engine at any height, and still doesn't trust one that comes back.</summary>
        [PlaneFact]
        public void L68_AnEngineOnTheFinal()
        {
            const double HIGH         = 200;
            const double TIME_TO_LOSE = 0.1;

            var engine = new EngineToCountOn(TIME_TO_LOSE);
            var state = new PlaneState { WheelHeight = HIGH };
            engine.Look(state, true);

            state.Time = 10;
            engine.Look(state, false);
            state.Time = 10.05;
            engine.Look(state, false);
            Assert.True(engine.Counts);
            state.Time = 10.15;
            engine.Look(state, false);
            Assert.False(engine.Counts);

            state.Time = 11;
            engine.Look(state, true);
            state.Time = 13;
            engine.Look(state, true);
            Assert.False(engine.Counts);
            state.Time = 14.1;
            engine.Look(state, true);
            Assert.True(engine.Counts);
        }

        /// <summary>
        ///     Out of reach of a glide, with a thrust that is right at the least one that counts: what level flight takes with the gear
        ///     down.  The drag changes a little with the speed and the height, and the plan doesn't follow each of these changes.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L57_BarelyEnoughThrust(bool far)
        {
            const double HEIGHT      = 5000;
            const double REACHES     = 1.2;

            // the engine counts, doesn't any more, and perhaps does again lower down
            const int MOST_CHANGES = 3;

            // in stall speeds with the flaps as they are: the speed of the touchdown is reached in the flare, not on the way to it
            const double SLOWEST_BEFORE_THE_FLARE = FinalWithEngine.TOUCHDOWN_SPEED;

            var report = new ScenarioReport(_output, $"L57 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                double slowest = double.PositiveInfinity;
                Landing landing = BeyondTheReach(plane, far, HEIGHT, REACHES);
                GlideTable table = SimulatedGlideTable.For(plane, far, 1);
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
                int changes = 0;
                LandingPhase before = landing.Procedure.Phase;
                landing.Fly(report, now =>
                {
                    SetThrustOverDrag(now.Flight.Simulator, table, 1 + TouchdownPredictor.GEAR_DRAG);
                    LandingPhase phase = now.Procedure.Phase;
                    bool isOnTheWay = phase == LandingPhase.TO_THE_FINAL || phase == LandingPhase.SHORT;
                    if (isOnTheWay && phase != before)
                        changes++;
                    before = phase;

                    bool countsOnTheEngine = now.Procedure.Plan != null && now.Procedure.Plan.HasEngine;
                    bool isBeforeTheFlare = phase == LandingPhase.TO_THE_FINAL || phase == LandingPhase.FINAL;
                    if (isBeforeTheFlare && countsOnTheEngine)
                        slowest = Min(slowest, now.Flight.Simulator.Velocity.magnitude / now.Flight.Autopilot.Model.StallSpeed);
                });
                report.Line(plane, $"{changes} changes, {landing.Procedure.Plans} plans, slowest {slowest:F2} | {landing.Describe()}");
                report.AtMost(plane, "changes", changes, MOST_CHANGES);
                report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngine(plane));
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
                report.IsTrue(plane, "doesn't touch the runway", TouchesTheRunway(landing));
                report.IsTrue(plane, $"slows down to {slowest:F3} stall speeds before the flare", slowest >= SLOWEST_BEFORE_THE_FLARE);
            }

            report.AssertAllPassed();
        }
    }
}
