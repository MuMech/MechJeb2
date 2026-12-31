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
    public partial class LandingTests
    {
        /// <summary>
        ///     The nose is knocked down close to a short runway, where the plane is slow and holds itself up with most of its elevator:
        ///     the rest has to bring it up again.
        /// </summary>
        [PlaneTheory]
        [InlineData(15)]
        [InlineData(5)]
        public void L10_NoseKnockedDownInTheFlare(double wheelHeight)
        {
            const double DEGREES_PER_SECOND = 3;
            const double SINK_LIMIT         = 2.5;

            var report = new ScenarioReport(_output, $"L10 {wheelHeight} m");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(true))
            {
                Landing usual = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY));
                usual.Fly(report);
                double length = SHARE_OF_LENGTH_NEEDED * LengthNeeded(usual);
                Landing landing = OnFinal(plane, true, MakeRunway(true, itsLength: length));
                bool isKnocked = false;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    if (isKnocked || simulator.Wheels!.LowestHeight > wheelHeight)
                        return;
                    isKnocked = true;
                    simulator.Knock(new V3(0, -Deg2Rad(DEGREES_PER_SECOND), 0));
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "lost", !landing.Flight.Lost);
                report.IsTrue(plane, "stopped", landing.HasStopped);
                report.AtMost(plane, "sink", landing.Sink, SINK_LIMIT);
            }

            report.AssertAllPassed();
        }

        /// <summary>In the game the height over the ground can be that of the terrain far below the runway.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void L15_MeasuresTheTerrainBelowTheRunway(bool far)
        {
            const double TERRAIN_BELOW = 20;
            const double SINK_LIMIT    = 1.5;

            var report = new ScenarioReport(_output, $"L15 far {far}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                Landing landing = OnFinal(plane, far, MakeRunway(false));
                landing.Fly(report, now =>
                {
                    bool isOverTheRunway = now.Runway.Along(now.Flight.Simulator.Place) > 0;
                    now.Flight.Adapter.WheelHeightError = isOverTheRunway ? TERRAIN_BELOW : 0;
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "stopped", landing.HasStopped);
                report.AtMost(plane, "sink", landing.Sink, SINK_LIMIT);
            }

            report.AssertAllPassed();
        }

        /// <summary>In the game the height over the ground can jump for one step, while the wheels roll on.</summary>
        [PlaneFact]
        public void L12_WrongHeightForAStepIsNoBounce()
        {
            const double SPEED_OF_THE_JUMP = 30;
            const double JUMP              = 5;

            Landing landing = OnFinal(Fleet.Airliner(), false, MakeRunway(false));
            bool hasJumped = false;
            bool wentBack = false;
            landing.Fly(new ScenarioReport(_output, "L12"), now =>
            {
                SimulatedAdapter adapter = now.Flight.Adapter;
                bool jumpsNow = !hasJumped && now.Procedure.Phase == LandingPhase.ROLLOUT
                                           && now.Flight.Simulator.Velocity.magnitude < SPEED_OF_THE_JUMP;
                adapter.WheelHeightError =  jumpsNow ? JUMP : 0;
                hasJumped                |= jumpsNow;
                wentBack                 |= hasJumped && now.Procedure.Phase == LandingPhase.FLARE;
            });

            Assert.True(hasJumped);
            Assert.False(wentBack);
            Assert.True(landing.HasStopped);
        }

        /// <summary>
        ///     The nose is knocked to a side while the plane brakes as hard as it may, on a runway that is too short.  A tyre that
        ///     brakes hard holds less to the side: the swing has to end, not to grow until the plane spins.
        /// </summary>
        [PlaneTheory]
        [InlineData(2)]
        [InlineData(5)]
        public void L9_KnockWhileBraking(double degreesPerSecond)
        {
            const double TIME_TO_BRAKE_FULLY = 4;
            const double TIME_TO_CALM_DOWN   = 5;

            var report = new ScenarioReport(_output, $"L9 {degreesPerSecond} deg/s");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(true))
            {
                // without a rudder it has only its front wheel, which hardly turns at speed: that can't end a swing
                if (plane.Name == Fleet.Tailless().Name)
                    continue;

                Landing usual = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY));
                usual.Fly(report);
                double length = SHARE_OF_LENGTH_NEEDED * LengthNeeded(usual);
                Landing landing = OnFinal(plane, true, MakeRunway(true, itsLength: length));

                double noseDownSince = double.PositiveInfinity;
                double knockedAt = double.PositiveInfinity;
                double speedThen = 0;
                double largestSwing = 0;
                double swingLater = 0;
                double slowest = 40;
                landing.Fly(report, now =>
                {
                    PlaneSimulator simulator = now.Flight.Simulator;
                    double time = simulator.Time;
                    if (double.IsInfinity(noseDownSince) && now.Procedure.Phase == LandingPhase.ROLLOUT && simulator.Wheels!.NoseTouches)
                        noseDownSince = time;
                    if (double.IsInfinity(knockedAt) && time > noseDownSince + TIME_TO_BRAKE_FULLY)
                    {
                        knockedAt = time;
                        speedThen = simulator.Velocity.magnitude;
                        simulator.Knock(new V3(0, 0, Deg2Rad(degreesPerSecond)));
                    }

                    if (time < knockedAt || simulator.Velocity.magnitude < slowest)
                        return;

                    V3 nose = simulator.Attitude * V3.forward;
                    double heading = Atan2(nose.y, nose.x);
                    double aside = Rad2Deg(Abs(ClampPi(heading - now.Runway.Course(simulator.Place))));
                    largestSwing = Max(largestSwing, aside);
                    if (time > knockedAt + TIME_TO_CALM_DOWN)
                        swingLater = Max(swingLater, aside);
                });

                report.Line(plane, $"at {speedThen,3:F0} m/s: swings {largestSwing,5:F2} deg, later {swingLater,5:F2} | {landing.Describe()}");
                report.AtMost(plane, "swing after five seconds", swingLater, 0.3);
                report.AtMost(plane, "beside the line on the ground", landing.FarthestAcross, 5);
                report.IsTrue(plane, "stopped", landing.HasStopped);
            }

            report.AssertAllPassed();
        }
    }
}
