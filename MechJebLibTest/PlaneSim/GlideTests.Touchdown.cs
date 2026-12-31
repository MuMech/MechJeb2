/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>What goes wrong in the last seconds, as in <see cref="LandingTests" />.</summary>
    public partial class GlideTests
    {
        private static Landing OnTheFinal(Plane plane, bool far)
        {
            const double HEIGHT = 2500;
            const double USE    = 0.5;

            RoundWorld world = RoundWorld.Kerbin();
            double distance = DistanceFor(plane, far, HEIGHT, USE);
            return new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
        }

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U21_Bounce(bool far)
        {
            var report = new ScenarioReport(_output, $"U21 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                Landing landing = OnTheFinal(plane, far);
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
                report.AtMost(plane, "sink after the bounce", bounce.Sink, LandingTests.SINK_AFTER_A_BOUNCE);
                report.IsTrue(plane, "stopped", landing.Procedure.Phase == LandingPhase.LANDED);
                report.IsTrue(plane, "tail strike", !landing.TailStruck);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     The ground throws the plane up while it rolls, with its nose high, as KSP sometimes does: it flares with its fast loops.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U24_ThrownUpInTheRollout(bool far)
        {
            var report = new ScenarioReport(_output, $"U24 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                Landing landing = OnTheFinal(plane, far);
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

        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U22_WingLow(bool far)
        {
            var report = new ScenarioReport(_output, $"U22 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                Landing landing = OnTheFinal(plane, far);
                bool isPushed = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (isPushed || simulator.Time < 1 || simulator.Wheels!.LowestHeight > LandingTests.HEIGHT_OF_THE_GUST)
                        return;

                    isPushed = true;
                    simulator.Disturb(Q3.AngleAxis(LandingTests.BankOfTheGust, simulator.Velocity.normalized), V3.zero);
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "stopped", landing.Procedure.Phase == LandingPhase.LANDED);
                report.IsTrue(plane, "tail strike", !landing.TailStruck);
                report.AtMost(plane, "bank", Abs(landing.Bank), 3);
                report.AtMost(plane, "across", Abs(landing.Across), 5);
                report.AtMost(plane, "sink", landing.Sink, 2);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     Too slow just above the runway: it comes down a little harder.  The tails of these planes are high enough for any angle that
        ///     holds them up.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U23_TooSlowAboveTheRunway(bool far)
        {
            var report = new ScenarioReport(_output, $"U23 far {far}");
            foreach (Plane plane in Gliders(far))
            {
                Landing landing = OnTheFinal(plane, far);
                bool isSlower = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (isSlower || simulator.Time < 1 || simulator.Wheels!.LowestHeight > LandingTests.HEIGHT_WHEN_SLOW)
                        return;

                    isSlower = true;
                    simulator.SpeedUp(LandingTests.SLOWER);
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "stopped", landing.Procedure.Phase == LandingPhase.LANDED);
                report.IsTrue(plane, "tail strike", !landing.TailStruck);
                report.AtMost(plane, "sink", landing.Sink, LandingTests.SINK_WHEN_SLOW);
            }

            report.AssertAllPassed();
        }
    }
}
