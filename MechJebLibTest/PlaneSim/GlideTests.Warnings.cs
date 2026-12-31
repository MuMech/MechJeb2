/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>What a glide tells the player about its end.</summary>
    public partial class GlideTests
    {
        private static List<Plane> GlidersWithAndWithoutAirbrakes(bool far)
        {
            List<Plane> planes = Gliders(far);
            foreach (Plane plane in Gliders(far))
            {
                if (plane.AirbrakeArea > 0)
                    planes.Add(WithoutAirbrakes(plane));
            }

            return planes;
        }

        private static Landing StraightIn(Plane plane, bool far, double runwayLength)
        {
            const double HEIGHT = 5000;
            const double USE    = 0.45;

            RoundWorld world = RoundWorld.Kerbin();
            double distance = DistanceFor(plane, far, HEIGHT, USE);
            return new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1, runwayLength: runwayLength);
        }

        /// <summary>
        ///     Pushed down so far that its path costs much more than it has.  Until another plan is found, or none, it still flies that
        ///     path, and says all the time how far it will come down before the runway.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U53_AGlideThatIsTooLowForItsPathSaysSo(bool far)
        {
            const double PUSHED_AFTER  = 20;
            const double SHARE_LOST    = 0.5;
            const double SHORT_USE     = LandingPlanner.LEAST_USE_ON_THE_PATH;
            const double LEAST_MISSING = 100;

            var report = new ScenarioReport(_output, $"U53 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                Landing landing = StraightIn(plane, far, RUNWAY_LENGTH);
                PlaneSimulator simulator = landing.Flight.Simulator;
                bool isPushed = false;
                double shortOnItsPath = 0;
                double withoutSaying = 0;
                landing.Fly(report, now =>
                {
                    if (!isPushed && simulator.Time > PUSHED_AFTER)
                    {
                        isPushed = true;
                        simulator.Lift(-SHARE_LOST * simulator.Height);
                        return;
                    }

                    LandingPlan? plan = now.Procedure.Plan;
                    bool isShort = now.Procedure.Phase == LandingPhase.TO_THE_FINAL && plan != null && plan.Use < SHORT_USE;
                    if (!isShort)
                        return;

                    shortOnItsPath += simulator.Step;
                    if (now.Procedure.MissingDistance < LEAST_MISSING)
                        withoutSaying += simulator.Step;
                });

                report.Line(plane, $"short on its path for {shortOnItsPath:F1} s, {withoutSaying:F1} s without saying so | {landing.Describe()}");
                report.IsTrue(plane, "is never short on its path", shortOnItsPath > 0);
                report.AtMost(plane, "time without saying so", withoutSaying, 0);
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);

                // as in U6, which is out of reach too
                report.AtMost(plane, "sink", landing.Sink, 3);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     A plane that can't stop on the runway from the touchdown that it flies was warned before its final.  One without airbrakes
        ///     touches down later and faster than usual, and the plan knows that.  On a very long runway there is no warning.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U52_WarnsOfTheRunwayByTheTouchdownThatIsFlown(bool far)
        {
            const double VERY_LONG = 6000;

            // as for a landing with an engine, see LandingTests.Landing.AlongLimit and CheckTheSpeed
            const double FARTHER_ALLOWED         = 150;
            const double SECONDS_FARTHER_ALLOWED = 2;
            const double FASTER_ALLOWED          = 0.12;

            var report = new ScenarioReport(_output, $"U52 far {far}");
            foreach (Plane plane in GlidersWithAndWithoutAirbrakes(far))
            {
                double neededOnALongOne = double.NaN;
                foreach (double share in new[] { double.PositiveInfinity, 1, 0.9, 0.8 })
                {
                    bool isVeryLong = double.IsPositiveInfinity(share);
                    double length = isVeryLong ? VERY_LONG : share * neededOnALongOne;
                    Landing landing = StraightIn(plane, far, length);
                    TouchdownPrediction planned = TouchdownPrediction.None;
                    bool isWarned = false;
                    landing.Fly(report, now =>
                    {
                        if (now.Procedure.Phase != LandingPhase.TO_THE_FINAL)
                            return;

                        planned  = now.Procedure.Present;
                        isWarned = now.Procedure.RunwayIsTooShort;
                    });

                    Undercarriage wheels = landing.Flight.Autopilot.Undercarriage;
                    double toStop = Rollout.LengthToStop(landing.TouchdownSpeed, RUNWAY_HEIGHT, 0, landing.Table, wheels);
                    double needed = landing.Along + toStop;
                    if (isVeryLong)
                        neededOnALongOne = needed;

                    double faster = landing.TouchdownSpeed / planned.Speed - 1;
                    report.Line(plane, $"brakes {plane.AirbrakeArea}, {length:F0} m long, warned {isWarned}, planned {planned.Along:F0} m {planned.Speed:F1} m/s stops {planned.StopsAt:F0}, flown {landing.Along:F0} m {landing.TouchdownSpeed:F1} m/s stops {needed:F0} | {landing.Describe()}");
                    double fartherAllowed = Max(FARTHER_ALLOWED, SECONDS_FARTHER_ALLOWED * planned.Speed);
                    report.AtMost(plane, "farther than planned", landing.Along - planned.Along, fartherAllowed);
                    report.AtMost(plane, "faster than planned", faster, FASTER_ALLOWED);
                    report.AtMost(plane, "sink", landing.Sink, 1.5);
                    report.IsTrue(plane, $"no warning on {length:F0} m", needed <= length || isWarned);
                    if (isVeryLong)
                        report.IsTrue(plane, "a warning on a very long runway", !isWarned);
                }
            }

            report.AssertAllPassed();
        }
    }
}
