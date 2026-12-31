/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using LandingProcedure = MechJebLib.Planes.Procedures.Landing;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>After how many tries the landing is left to the player.</summary>
    public partial class LandingTests
    {
        private const int MOST_TRIES = 3;

        /// <summary>The player breaks off as many landings as the plane has tries.  That says nothing against the next one: it lands.</summary>
        [PlaneFact]
        public void L48_GoAroundsOfThePlayerAreNoTries()
        {
            const double BREAK_BELOW = 100;

            var report = new ScenarioReport(_output, "L48");
            Plane plane = Fleet.Airliner();
            Landing landing = OnFinal(plane, false, MakeRunway(false));
            bool hasGivenUp = false;
            landing.Fly(report, now =>
            {
                hasGivenUp |= now.Procedure.HasGivenUp;
                bool isLow = now.Procedure.Phase == LandingPhase.FINAL && now.Flight.Simulator.Wheels!.LowestHeight < BREAK_BELOW;
                if (isLow && now.Procedure.GoArounds < MOST_TRIES)
                    now.Procedure.GoAround();
                now.EndsHere = hasGivenUp;
            });

            report.Line(plane, landing.Describe());
            report.IsTrue(plane, "gives up", !hasGivenUp);
            report.IsTrue(plane, "doesn't land", landing.HasStopped);
            report.AtMost(plane, "sink", landing.Sink, 1.5);
            report.IsTrue(plane, "doesn't count them", landing.Procedure.GoArounds == MOST_TRIES);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Three tries fail, and the plane circles for the player.  Then its engine dies: it can't circle any more, and
        ///     glides down to land.
        /// </summary>
        [PlaneFact]
        public void L49_AGlideHasNotGivenUp()
        {
            const double PUSHED_AT  = 50;
            const double PUSHED_BY  = 40;
            const double TIME_ON_IT = 5;

            // it looks at its engine once a second
            const double TIME_TO_NOTICE = 5;

            // it circles too low to glide from there
            const double ENOUGH_TO_GLIDE = 3000;

            var report = new ScenarioReport(_output, "L49");
            Plane plane = Fleet.Airliner();
            Landing landing = OnFinal(plane, false, MakeRunway(false));
            int pushes = 0;
            double gaveUpAt = double.PositiveInfinity;
            bool givesUpInAGlide = false;
            double timeGliding = 0;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                LandingProcedure procedure = now.Procedure;
                bool isLow = procedure.Phase == LandingPhase.FINAL && simulator.Wheels!.LowestHeight < PUSHED_AT;
                if (isLow && pushes == procedure.GoArounds)
                {
                    pushes++;
                    simulator.Shift(Globe.RightOf(simulator.Place, now.Runway.DirectionAt(simulator.Place)), PUSHED_BY);
                }

                if (procedure.HasGivenUp && double.IsPositiveInfinity(gaveUpAt))
                    gaveUpAt = simulator.Time;
                if (!simulator.EngineIsDead && simulator.Time > gaveUpAt + TIME_ON_IT)
                {
                    simulator.EngineIsDead = true;
                    simulator.Lift(ENOUGH_TO_GLIDE);
                }

                double diedAt = gaveUpAt + TIME_ON_IT;
                bool isOnTheWay = procedure.Phase == LandingPhase.TO_THE_FINAL;
                if (!isOnTheWay || simulator.Time < diedAt + TIME_TO_NOTICE)
                    return;

                timeGliding += simulator.Step;
                givesUpInAGlide |= procedure.HasGivenUp;
            });

            report.Line(plane, $"gave up at {gaveUpAt:F0} s, glides to the final for {timeGliding:F0} s | {landing.Describe()}");
            report.IsTrue(plane, "never glides", timeGliding > 0);
            report.IsTrue(plane, "says that it circles while it glides", !givesUpInAGlide);
            report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);
            report.AtMost(plane, "sink", landing.Sink, SinkWithoutEngine(plane));
            report.AssertAllPassed();
        }
    }
}
