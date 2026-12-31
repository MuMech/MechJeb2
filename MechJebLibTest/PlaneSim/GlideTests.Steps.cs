/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Procedures;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    public partial class GlideTests
    {
        /// <summary>A circle flown 2.3 times counts down to 0, and there are no rounds before it and on the final.</summary>
        [PlaneFact]
        public void U15_CountsTheRounds()
        {
            const double ROUNDS       = 2.3;
            const double RADIUS       = 2000;
            const double FINAL        = 3000;
            const double LINE         = 5000;
            const int    CIRCLE_STEPS = 230;

            var path = new GlidePath();
            path.Start(0, FINAL);
            for (int i = 0; i < CIRCLE_STEPS; i++)
                path.AddStep(ROUNDS * TAU * RADIUS / CIRCLE_STEPS, 1 / RADIUS);
            path.EndCircle();
            double course = path.Course;
            double startX = path.X;
            double startY = path.Y;
            path.AddLine(LINE, ClampPi(course));
            path.StartToFollow();

            path.Follow(startX - 0.5 * LINE * Cos(course), startY - 0.5 * LINE * Sin(course));
            Assert.False(path.IsOnTheCircle);
            Assert.True(path.IsStraightHere);
            Assert.Equal(0, path.RoundsLeft);

            // it turns to the right, about a point beside the start of the final
            const double CENTER_X = -FINAL;
            const double CENTER_Y = RADIUS;
            for (double left = ROUNDS - 0.01; left > 0.01; left -= 0.01)
            {
                double courseHere = -left * TAU;
                path.Follow(CENTER_X + RADIUS * Sin(courseHere), CENTER_Y - RADIUS * Cos(courseHere));
                Assert.True(path.IsOnTheCircle);
                Assert.False(path.IsStraightHere);
                Assert.Equal(left, path.RoundsLeft, 2);
            }

            path.Follow(-0.5 * FINAL, 0);
            Assert.Equal(0, path.RoundsLeft);
        }

        /// <summary>
        ///     High over the runway a plane has to spiral down: the landing says so, and counts the rounds that the plane really flies.
        ///     Which path each plane takes is up to the planner.
        /// </summary>
        [PlaneFact]
        public void U14_SaysThatItSpirals()
        {
            const double HEIGHT           = 10000;
            const double DISTANCE         = 2000;
            const double ALLOWED_MISCOUNT = 0.2;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, "U14");
            bool oneSpirals = false;
            foreach (Plane plane in Gliders(false))
            {
                var landing = new Landing(plane, false, world, PlaceFrom(world, Deg2Rad(200), DISTANCE), Deg2Rad(90), HEIGHT, 1);
                var steps = new List<LandingStep>();
                double roundsFlown = 0;
                double lastCourse = 0;
                double largestMiscount = 0;
                int plans = 0;
                double roundsAtStart = 0;
                bool reachesTheFinal = false;
                landing.Fly(report, now =>
                {
                    reachesTheFinal |= now.Procedure.Phase == LandingPhase.FINAL;
                    if (now.Procedure.Phase != LandingPhase.TO_THE_FINAL)
                        return;

                    LandingStep step = now.Procedure.Step;
                    double course = Atan2(now.Flight.Simulator.Velocity.y, now.Flight.Simulator.Velocity.x);
                    bool begins = steps.Count == 0 || steps[steps.Count - 1] != step;
                    if (begins)
                        steps.Add(step);

                    bool isNewPath = now.Procedure.Plans != plans;
                    if (step == LandingStep.SPIRAL && (begins || isNewPath || now.Procedure.IsPlanning))
                    {
                        plans         = now.Procedure.Plans;
                        roundsAtStart = now.Procedure.RoundsLeft;
                        roundsFlown   = 0;
                    }
                    else if (step == LandingStep.SPIRAL)
                    {
                        roundsFlown += Abs(ClampPi(course - lastCourse)) / TAU;
                        double counted = roundsAtStart - now.Procedure.RoundsLeft;
                        largestMiscount = Max(largestMiscount, Abs(counted - roundsFlown));
                    }

                    lastCourse = course;
                });

                report.Line(plane, string.Join(", ", steps)
                    + $" | miscount {largestMiscount:F3}");
                report.IsTrue(plane, "it plans first", steps[0] == LandingStep.PLANNING);
                oneSpirals |= steps.Contains(LandingStep.SPIRAL);
                if (reachesTheFinal)
                    report.IsTrue(plane, "the turn onto the final comes last", steps[steps.Count - 1] == LandingStep.LAST_TURN);
                report.AtMost(plane, "rounds miscounted", largestMiscount, ALLOWED_MISCOUNT);
            }

            report.AssertAllPassed();
            Assert.True(oneSpirals, "no plane spiralled");
        }
    }
}
