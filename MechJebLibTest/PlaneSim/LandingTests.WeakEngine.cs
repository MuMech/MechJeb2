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

namespace MechJebLibTest.PlaneSim
{
    /// <summary>A final with an engine that is too weak to climb away.</summary>
    public partial class LandingTests
    {
        /// <summary>
        ///     Too high at the first gate, for a runway that is just long enough, and with the thrust for a climb of 2 % only.  It can't go
        ///     around, so it lands, and says that it doesn't stop on the runway.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L46_WarnsWhenItCantGoAround(bool far)
        {
            const double CLIMB          = 0.02;
            const double SHARE_TO_SPARE = 1.02;
            const double LIFTED         = 50;
            const double LIFTED_AT      = 65;

            int planesWarned = 0;
            var report = new ScenarioReport(_output, $"L46 far {far}");
            foreach (Plane plane in ScenarioReport.LandingPlanes(far))
            {
                Landing usual = OnFinal(plane, far, MakeRunway(far, itsLength: LONG_RUNWAY));
                usual.Fly(report);

                double length = SHARE_TO_SPARE * LengthNeeded(usual);
                Landing landing = OnFinal(plane, far, MakeRunway(far, itsLength: length));
                bool isLifted = false;
                bool warnedInTheAir = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    warnedInTheAir |= !now.Touched && now.Procedure.RunwayIsTooShort;
                    if (isLifted || simulator.Time < 1 || simulator.Wheels!.LowestHeight > LIFTED_AT)
                        return;

                    isLifted = true;
                    double thrust = DragInAGoAround(now, far) + CLIMB * plane.Mass * PlaneSimulator.GRAVITY;
                    simulator.EngineShare = thrust / simulator.ThrustAt(1);
                    simulator.Lift(LIFTED);
                });

                double stopsAt = landing.Runway.Along(landing.Flight.Simulator.Place);
                planesWarned += warnedInTheAir ? 1 : 0;
                report.Line(plane, $"{length,5:F0} m long, warned {warnedInTheAir}, missing {landing.Procedure.MissingRunway:F0} m | {landing.Describe()}");
                report.IsTrue(plane, "went around", landing.Procedure.GoArounds == 0);
                report.AtMost(plane, "sink", landing.Sink, 1.5);
                report.IsTrue(plane, "runs off the end without a warning", stopsAt < length || warnedInTheAir);
            }

            Assert.True(planesWarned > 0);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Low and sinking before the runway: it would come down there if it went on like that.  A plane with the thrust to stay level
        ///     ends that sink and gets to the runway, also when it can't climb well enough to go around.
        /// </summary>
        [PlaneTheory]
        [InlineData(-0.02, false)]
        [InlineData(0.01, true)]
        [InlineData(0.03, true)]
        public void L47_GetsToTheRunwayWhenItCanStayLevel(double climb, bool getsThere)
        {
            const double BEFORE = 1000;
            const double HEIGHT = 25;
            const double SINK   = 5;

            Plane plane = Fleet.Airliner();
            Landing landing = OnFinal(plane, false, MakeRunway(false));
            FlyTheFirstSeconds(landing);
            Runway runway = landing.Runway;
            PlaneAutopilot autopilot = landing.Flight.Autopilot;
            GlideTable table = SimulatedGlideTable.For(plane, false, 1);

            PlaneState state = landing.Flight.Adapter.ReadState();
            var speeds = new SpeedsWithEngine(runway, table, new TouchdownPredictor(runway, table), Deg2Rad(3));
            const int MOST_STEPS = 1000;
            for (int i = 0; i < MOST_STEPS && !speeds.AreKnown; i++)
                speeds.Update(state, autopilot, false, true);
            Assert.True(speeds.AreKnown);

            double thrust = DragInAGoAround(landing, false) + climb * state.Mass * state.Gravity;
            double speed = speeds.TrueSpeedBeforeTheFinal(state);
            state.Place      = runway.PlaceAt(-BEFORE);
            state.Height     = runway.StartHeight + HEIGHT + autopilot.Undercarriage.StandingHeight;
            state.Velocity   = new V3(0, speed, SINK);
            state.FullThrust = thrust;

            var engine = new EngineOnTheFinal(runway, table, speeds);
            var context = new LandingContext(runway, table) { Autopilot = autopilot };
            engine.Start(state);
            engine.Watch(state);
            engine.LookAtIt(state, new FlightAngles(state), context);

            Assert.False(engine.CanClimb);
            Assert.Equal(getsThere, context.HasEngine);
            Assert.Equal(getsThere, context.ReachesTheRunway);
        }

        /// <summary>The last gate that says something counts: a plane that will stop after all isn't warned any more.</summary>
        [PlaneFact]
        public void L65_TheWarningOfTheEndGoesWhenItStopsAfterAll()
        {
            const double ALONG = 300;
            const double SPEED = 80;

            Runway runway = MakeRunway(false);
            GlideTable table = SimulatedGlideTable.For(Fleet.Airliner(), false, 1);
            var speeds = new SpeedsWithEngine(runway, table, new TouchdownPredictor(runway, table), Deg2Rad(3));
            var runsOff = new TouchdownPrediction(ALONG, SPEED, 1.1 * runway.Length, false, true);
            var stops = new TouchdownPrediction(ALONG, SPEED, 0.5 * runway.Length, false, true);
            var saysNothing = new TouchdownPrediction(ALONG, SPEED, 0.5 * runway.Length, false, false);

            speeds.WarnIfItRunsOff(stops);
            Assert.False(speeds.RunwayIsTooShort);
            speeds.WarnIfItRunsOff(runsOff);
            Assert.True(speeds.RunwayIsTooShort);
            speeds.WarnIfItRunsOff(saysNothing);
            Assert.True(speeds.RunwayIsTooShort);
            speeds.WarnIfItRunsOff(stops);
            Assert.False(speeds.RunwayIsTooShort);
        }
    }
}
