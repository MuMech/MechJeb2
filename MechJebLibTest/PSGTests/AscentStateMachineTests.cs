/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Linq;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using Xunit;
using static MechJebLibTest.PSGTests.AscentFlight;
using static MechJebLibTest.PSGTests.SolutionTests;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PSGTests
{
    /// <summary>
    ///     The AscentStateMachine flying stand-in rockets (AscentFlight) through synthetic Solutions.  These pin down the machine
    ///     as it was moved out of MechJebModulePSGAutopilot.  The Solutions' phases start at MET 4096 s and are given in whole
    ///     seconds, so a phase's start and end times are exact.
    /// </summary>
    public class AscentStateMachineTests
    {
        private const PlanEditor.CoastKind BEFORE    = PlanEditor.CoastKind.BEFORE;
        private const PlanEditor.CoastKind DURING    = PlanEditor.CoastKind.DURING;
        private const PlanEditor.CoastKind AFTER     = PlanEditor.CoastKind.AFTER;
        private const PlanEditor.CoastKind DEDICATED = PlanEditor.CoastKind.DEDICATED;

        // KSP stage 2 burns the booster (engine 3), stage 1 drops it and lights engine 2, and stage 0 drops that and lights the
        // last stage's engine 1.  The stage stats rows (and the flight plan's stages) are KSP stages 0, 1 and 2.
        private static AscentFlight ThreeStages(double booster = 60, double middle = 40, double last = 30)
        {
            var flight = new AscentFlight(2);
            flight.AddEngine(1, 0, -1, last);
            flight.AddEngine(2, 1, 0, middle);
            flight.AddEngine(3, 2, 1, booster);
            return flight;
        }

        // KSP stage 1 burns engine 2, and stage 0 drops it and lights the last stage's engine 1
        private static AscentFlight TwoStages(double first = 40, double last = 30)
        {
            var flight = new AscentFlight(1);
            flight.AddEngine(1, 0, -1, last);
            flight.AddEngine(2, 1, 0, first);
            return flight;
        }

        // a single stage with 100 s of propellant
        private static AscentFlight OneStage()
        {
            var flight = new AscentFlight(0);
            flight.AddEngine(1, 0, -1, 100);
            return flight;
        }

        // the MET of something that should happen at expected, up to early before it and late after it
        private static void AtAbout(double expected, double actual, double early = 0, double late = DT) =>
            Assert.InRange(actual, expected - early - 1e-9, expected + late + 1e-9);

        /*
         * Before guidance
         */

        // A solution computed on the ground starts its phases at the top of the vertical rise, which it planned at full
        // throttle (VerticalRise), so the vertical ascent flies full throttle whatever the first phase's throttle is, from the
        // pad (PRELAUNCH, awaiting liftoff) until the pitchover, at the plan's speed at the top of the rise, which flies the
        // planned throttle.  Without the rise there is none to fly: the pitchover starts at liftoff, at its throttle, and with
        // no path to fly guidance does.
        [Fact]
        public void TheVerticalRiseIsFlownAtFullThrottle()
        {
            AscentFlight flight = OnThePad();
            flight.Engage(PadSolution(flight.Plan(), 0.5));
            Solution pad = flight.Machine.Solution!;
            Assert.True(pad.HasRise);

            flight.Step();
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            AscentCommand cmd = flight.Log.Last().Command;
            Assert.Equal(AscentAttitude.VERTICAL, cmd.Attitude);
            Assert.Equal(AscentThrottle.GUIDED, cmd.Throttle);
            Assert.Equal(1, cmd.ThrottleValue);

            // off the pad, short of the plan's speed at the top of the rise (2 s up), still in the rise
            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Run(1);
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);
            Assert.All(flight.Log, t => Assert.Equal(1, t.Command.ThrottleValue));

            // the pitchover from where the vessel reaches it
            Assert.True(flight.RunUntil(PSGState.PITCHOVER, 2));
            AtAbout(pad.EndTime(0), flight.Log.Last().TrajectoryT);
            cmd = flight.Log.Last().Command;
            Assert.Equal(AscentThrottle.GUIDED, cmd.Throttle);
            cmd.ThrottleValue.ShouldEqual(0.5, 1e-12);

            foreach (bool path in new[] { true, false })
            {
                AscentFlight noRise = OnThePad();
                noRise.Engage(path
                    ? SolveWithRise(noRise.Plan(), double.NaN, MET0, 0.5, Pitchover(8), ZeroLift(20, true), Fixed(32), Fixed(40),
                        Fixed(30))
                    : SolveWithRise(noRise.Plan(), double.NaN, MET0, 0.5, Fixed(60), Fixed(40), Fixed(30)));
                Assert.False(noRise.Machine.Solution!.HasRise);

                noRise.Step();
                Assert.Equal(PSGState.PRELAUNCH, noRise.Machine.State);
                noRise.Log.Last().Command.ThrottleValue.ShouldEqual(0.5, 1e-12);

                noRise.Grounded = false;
                noRise.LiftedOff = true;
                noRise.Step();
                Assert.Equal(path ? "PRELAUNCH PITCHOVER" : "PRELAUNCH BURNING", noRise.Sequence());
                noRise.Log.Last().Command.ThrottleValue.ShouldEqual(0.5, 1e-12);
            }
        }

        // A Solution computed on the ground in an atmosphere, for the three stages: the vertical rise (2 s), the pitchover (8 s)
        // and the zero-lift gravity turn (20 s), which hands over to guidance in the booster's stage, for its last 30 s
        private static Solution PadSolution(FlightPlan plan, double throttle = 1) =>
            SolveWithRise(plan, MET0, MET0 + 2, throttle, Pitchover(8), ZeroLift(20, true), Fixed(30), Fixed(40), Fixed(30));

        // the pitch and heading (degrees) the plan has at MET t of its path (from the pitchover, after the rise), the pitchover's
        // first instant, straight up, at its PitchoverHeading (PadPath.At)
        private static (double pitch, double heading) PathAttitude(Solution solution, double t)
        {
            int o = solution.FirstSolved;
            int p = o;
            while (t >= solution.EndTime(p) && solution.PathPhase(p + 1))
                p++;

            InterpolantLayout x = solution.State(p, t);
            (double pitch, double heading) = Astro.ECIToPitchHeading(x.R, x.U);
            if (p == o && !(t > solution.StartTime(o)))
                heading = solution.PitchoverHeading;
            return (Rad2Deg(pitch), Rad2Deg(heading));
        }

        // The pitchover and the gravity turn are flown by the vessel's speed, with no optimizer (no Solution is taken): at each
        // speed the pitch, heading and throttle the plan has at that speed, and guidance takes over at the plan's speed where
        // it ends.  The vessel falls behind the plan's clock (0.9 s of the trajectory a second), so the path's states end at
        // the plan's points of the trajectory, well after the plan's times, the vertical rise's included.  The vertical ascent
        // flies at the pitchover's heading (Solution.PitchoverHeading), which its roll is left free of (the KSP side).
        [Fact]
        public void ThePathIsFlownBySpeed()
        {
            AscentFlight flight = OnThePad();
            flight.TrajectoryRate = 0.9;
            flight.Engage(PadSolution(flight.Plan()));
            Solution pad = flight.Machine.Solution!;

            flight.Run(1);
            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Run(2);
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);
            Assert.False(flight.Machine.TakesSolution);

            // straight up, at the kick's heading (the pitchover's first point, straight up, has none)
            double kick = Rad2Deg(pad.PitchoverHeading);
            kick.ShouldEqual(Rad2Deg(Astro.ECIToPitchHeading(pad.State(1, pad.StartTime(1)).R, pad.State(1, pad.EndTime(1)).U).heading), 1e-9);
            Assert.InRange(kick, 59, 61);
            Assert.All(flight.Log, t =>
            {
                Assert.Equal(AscentAttitude.VERTICAL, t.Command.Attitude);
                t.Command.Heading.ShouldEqual(kick, 1e-9);
            });

            // the pitchover from the plan's speed at the top of the rise, from straight up at its first tick, at about the kick's
            // heading, which this plan's thrust turns over at
            Assert.True(flight.RunUntil(PSGState.PITCHOVER, 1));
            Assert.False(flight.Machine.TakesSolution);
            AtAbout(pad.EndTime(0), flight.Log.Last().TrajectoryT, 1e-6, 0.9 * DT);
            Assert.InRange(flight.Log.Last().Command.Pitch, 89.5, 90);
            Assert.InRange(ClampPi(Deg2Rad(flight.Log.Last().Command.Heading - kick)), Deg2Rad(-2), Deg2Rad(2));
            Assert.True(flight.RunUntil(PSGState.GRAVITY_TURN, 60));
            Assert.False(flight.Machine.TakesSolution);
            Assert.True(flight.Machine.SpeedToHandover > 0);
            Assert.True(flight.RunUntil(PSGState.BURNING, 60));
            Assert.True(flight.Machine.TakesSolution);
            Assert.Equal(0, flight.Machine.SpeedToHandover);
            Assert.Equal("PRELAUNCH VERTICAL_ASCENT PITCHOVER GRAVITY_TURN BURNING", flight.Sequence());

            Tick turn = flight.Log.First(t => t.State == PSGState.GRAVITY_TURN);
            Tick guided = flight.Log.First(t => t.State == PSGState.BURNING);
            AtAbout(pad.EndTime(1), turn.TrajectoryT, 1e-6, 0.9 * DT);
            AtAbout(pad.EndTime(2), guided.TrajectoryT, 1e-6, 0.9 * DT);
            Assert.True(turn.Met > pad.EndTime(1) + 0.5);
            Assert.True(guided.Met > pad.EndTime(2) + 2);

            Tick[] path = flight.Log.Where(t => t.State == PSGState.PITCHOVER || t.State == PSGState.GRAVITY_TURN).ToArray();
            Assert.All(path, t =>
            {
                Assert.Equal(AscentAttitude.PITCH_HEADING, t.Command.Attitude);
                (double pitch, double heading) = PathAttitude(pad, t.TrajectoryT);
                t.Command.Pitch.ShouldEqual(pitch, 1e-6);
                t.Command.Heading.ShouldEqual(heading, 1e-6);
                Assert.Equal(AscentThrottle.GUIDED, t.Command.Throttle);
                Assert.Equal(1, t.Command.ThrottleValue);
            });
            Assert.InRange(path.First().Command.Pitch, 85, 90);
            Assert.InRange(path.Last().Command.Pitch, 0, 10);

            // guidance flies the guided rest of the booster's stage, by the clock: never the rise (phase 0), which it is past
            pad.Phases[0].Rise.ShouldBeTrue();
            Assert.Equal(AscentAttitude.INERTIAL, guided.Command.Attitude);
            guided.Command.Direction.ShouldEqual(pad.InertialGuidance(3, guided.Met, 0).Item1, 1e-12);
            flight.Machine.CurrentPhaseTgo.ShouldEqual(pad.Tgo(flight.Log.Last().Met, 3), 1e-12);
        }

        // In a vacuum the pitchover hands straight over to guidance, at the plan's speed at its end.  From in flight (as the
        // stand-in rockets start) the first tick goes on through the vertical ascent to the pitchover.
        [Fact]
        public void InAVacuumThePitchoverHandsOver()
        {
            AscentFlight flight = ThreeStages();
            flight.TrajectoryRate = 0.9;
            flight.Engage(Solve(flight.Plan(), MET0, Pitchover(8), Fixed(52), Fixed(40), Fixed(30)));
            Solution pad = flight.Machine.Solution!;

            Assert.True(flight.RunUntil(PSGState.BURNING, 20));
            Assert.Equal("PRELAUNCH PITCHOVER BURNING", flight.Sequence());

            Tick guided = flight.Log.First(t => t.State == PSGState.BURNING);
            AtAbout(pad.EndTime(0), guided.TrajectoryT, 1e-6, 0.9 * DT);
            Assert.True(guided.Met > pad.EndTime(0) + 0.5);
            Assert.Equal(AscentAttitude.INERTIAL, guided.Command.Attitude);
            guided.Command.Direction.ShouldEqual(pad.InertialGuidance(1, guided.Met, 0).Item1, 1e-12);
        }

        // A gravity turn carried up the rocket (Ascent.SplitForGuidance) goes on through the staging, and hands over in the
        // stage after it, at the plan's speed there.
        [Fact]
        public void TheGravityTurnGoesOnThroughTheStaging()
        {
            AscentFlight flight = ThreeStages();
            flight.Engage(Solve(flight.Plan(), MET0, Pitchover(8), ZeroLift(52), ZeroLift(10, true), Fixed(30), Fixed(30)));
            Solution pad = flight.Machine.Solution!;

            Assert.True(flight.RunUntil(PSGState.BURNING, 100));
            Assert.Equal("PRELAUNCH PITCHOVER GRAVITY_TURN BURNING", flight.Sequence());

            Assert.Single(flight.Stagings);
            AtAbout(pad.EndTime(1), flight.Stagings[0].Met, 0, 1);
            Tick guided = flight.Log.First(t => t.State == PSGState.BURNING);
            Assert.Equal(1, guided.Stage);
            AtAbout(pad.EndTime(2), guided.TrajectoryT, 1e-6, DT);
            guided.Command.Direction.ShouldEqual(pad.InertialGuidance(3, guided.Met, 0).Item1, 1e-12);
        }

        // A vessel so far behind the plan (half a second of the trajectory a second) that the stage guidance takes over in burns
        // out short of the plan's speed there: once it has burned out (gone from the stage stats), there is no more of the path
        // to fly, and guidance takes over, before autostaging stages it off.
        [Fact]
        public void GuidanceTakesOverWhenTheHandoverStageBurnsOut()
        {
            AscentFlight flight = ThreeStages();
            flight.TrajectoryRate = 0.5;
            flight.Engage(Solve(flight.Plan(), MET0, Pitchover(8), ZeroLift(40, true), Fixed(12), Fixed(40), Fixed(30)));
            Solution pad = flight.Machine.Solution!;

            Assert.True(flight.RunUntil(PSGState.BURNING, 100));
            Assert.Equal("PRELAUNCH PITCHOVER GRAVITY_TURN BURNING", flight.Sequence());

            // the booster's 60 s of propellant, and the stage stats' refresh
            Tick guided = flight.Log.First(t => t.State == PSGState.BURNING);
            Assert.Equal(2, guided.Stage);
            AtAbout(MET0 + 60, guided.Met, 0, flight.StatsPeriod + DT);
            Assert.True(guided.TrajectoryT < pad.EndTime(1) - 10);
        }

        // the closed loop threshold the Q tests fly to, in Pa
        private const double Q_GUIDANCE = 2500;

        // A dynamic pressure along the trajectory (Pa at an MET of it), linear between the points and constant past either end.
        private static Func<double, double> QProfile(params (double t, double q)[] points) => t =>
        {
            if (t <= points[0].t)
                return points[0].q;
            for (int i = 1; i < points.Length; i++)
                if (t <= points[i].t)
                    return points[i - 1].q + (points[i].q - points[i - 1].q) * (t - points[i - 1].t) / (points[i].t - points[i - 1].t);
            return points[points.Length - 1].q;
        };

        // PadSolution flown from the pad, through the dynamic pressure q, to guidance at Q_GUIDANCE, the vessel on the plan's
        // trajectory as it flies: the pitchover from MET0 + 2 to + 10 of the trajectory, the gravity turn to + 30
        private static AscentFlight FlownThroughQ(Func<double, double> q, out Solution pad)
        {
            AscentFlight flight = OnThePad();
            flight.Engage(PadSolution(flight.Plan()));
            pad = flight.Machine.Solution!;
            flight.QGuidance = Q_GUIDANCE;
            flight.DynamicPressureAt = q;

            flight.Run(1);
            flight.Grounded = false;
            flight.LiftedOff = true;
            Assert.True(flight.RunUntil(PSGState.BURNING, 60));
            return flight;
        }

        // The real dynamic pressure falling past max Q to the closed loop threshold hands the gravity turn over to guidance,
        // ahead of the plan's speed (the plan's own Q, from its model atmosphere, can fall to it far later), and guidance flies
        // the guided rest of the stage from there.  Under the threshold before max Q, at the gravity turn's start, it doesn't.
        [Fact]
        public void GuidanceTakesOverAtTheThresholdPastMaxQ()
        {
            double tq = MET0 + 22;
            Func<double, double> q = QProfile((MET0, 0), (MET0 + 12, 2000), (MET0 + 16, 3 * Q_GUIDANCE), (tq, Q_GUIDANCE),
                (MET0 + 30, Q_GUIDANCE / 2));
            AscentFlight flight = FlownThroughQ(q, out Solution pad);

            Assert.Equal("PRELAUNCH VERTICAL_ASCENT PITCHOVER GRAVITY_TURN BURNING", flight.Sequence());
            Tick turn = flight.Log.First(t => t.State == PSGState.GRAVITY_TURN);
            Assert.True(q(turn.TrajectoryT) < Q_GUIDANCE);

            Tick guided = flight.Log.First(t => t.State == PSGState.BURNING);
            AtAbout(tq, guided.TrajectoryT, 1e-6, DT);
            Assert.True(guided.TrajectoryT < pad.EndTime(2) - 7);
            Assert.True(flight.Machine.TakesSolution);
            Assert.Equal(AscentAttitude.INERTIAL, guided.Command.Attitude);
            guided.Command.Direction.ShouldEqual(pad.InertialGuidance(3, guided.Met, 0).Item1, 1e-12);
        }

        // A max Q under the threshold hands over just past it, once the dynamic pressure has fallen 1 % from it (the optimizer's
        // handover, Q̇ ≤ 0 under the threshold, is at max Q or after it).
        [Fact]
        public void AMaxQUnderTheThresholdHandsOverJustPastIt()
        {
            double peak = MET0 + 16;
            double qMax = Q_GUIDANCE / 2;
            Func<double, double> q = QProfile((MET0, 0), (peak, qMax), (MET0 + 30, 0));
            AscentFlight flight = FlownThroughQ(q, out _);

            Assert.Equal("PRELAUNCH VERTICAL_ASCENT PITCHOVER GRAVITY_TURN BURNING", flight.Sequence());
            Tick guided = flight.Log.First(t => t.State == PSGState.BURNING);
            Assert.True(guided.TrajectoryT > peak);
            AtAbout(peak + 0.01 * 14, guided.TrajectoryT, DT, DT);
        }

        // A dynamic pressure past max Q but still over the threshold hands over at the plan's speed, as without one.
        [Fact]
        public void ThePlansSpeedStillHandsOverFirst()
        {
            Func<double, double> q = QProfile((MET0, 0), (MET0 + 16, 3 * Q_GUIDANCE), (MET0 + 30, 2 * Q_GUIDANCE));
            AscentFlight flight = FlownThroughQ(q, out Solution pad);

            Assert.Equal("PRELAUNCH VERTICAL_ASCENT PITCHOVER GRAVITY_TURN BURNING", flight.Sequence());
            AtAbout(pad.EndTime(2), flight.Log.First(t => t.State == PSGState.BURNING).TrajectoryT, 1e-6, DT);
        }

        // The pitchover is flown to its end whatever the dynamic pressure: under the threshold and past max Q in it, the gravity
        // turn hands over as it starts.
        [Fact]
        public void ThePitchoverNeverHandsOverOnQ()
        {
            Func<double, double> q = QProfile((MET0, 0), (MET0 + 4, Q_GUIDANCE / 2), (MET0 + 30, 0));
            AscentFlight flight = FlownThroughQ(q, out Solution pad);

            Assert.Equal("PRELAUNCH VERTICAL_ASCENT PITCHOVER BURNING", flight.Sequence());
            Tick pitchover = flight.Log.Last(t => t.State == PSGState.PITCHOVER);
            Assert.True(q(pitchover.TrajectoryT) < 0.9 * Q_GUIDANCE / 2);
            AtAbout(pad.EndTime(1), flight.Log.First(t => t.State == PSGState.BURNING).TrajectoryT, 1e-6, DT);
        }

        // The launch site guidance flies a Solution computed on the ground from (RotateToLaunchSite) is where the vessel left
        // the ground: on the pad it follows the vessel round with the planet, and from liftoff on it holds, so the plan isn't
        // turned to follow the vessel downrange.  Engaged in flight there is none.
        [Fact]
        public void TheLaunchSiteHoldsFromLiftoff()
        {
            AscentFlight flight = OnThePad();
            flight.Engage(PadSolution(flight.Plan()));
            flight.Run(1);
            V3 site = flight.Machine.LaunchSite;
            site.ShouldEqual(ExpectedR(flight.Log.Last().TrajectoryT), 1e-15);

            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Run(5);
            Assert.Equal(PSGState.PITCHOVER, flight.Machine.State);
            Assert.Equal(site, flight.Machine.LaunchSite);
            Assert.True((ExpectedR(flight.TrajectoryT) - site).magnitude > 1000);

            AscentFlight inFlight = ThreeStages();
            inFlight.Engage(PadSolution(inFlight.Plan()));
            inFlight.Run(1);
            Assert.Equal(V3.zero, inFlight.Machine.LaunchSite);
        }

        // the three stages on the pad, the countdown's prelaunch done
        private static AscentFlight OnThePad()
        {
            AscentFlight flight = ThreeStages();
            flight.Grounded = true;
            flight.LiftedOff = false;
            return flight;
        }

        [Fact]
        public void PadHoldsInPrelaunchUntilThereIsASolution()
        {
            AscentFlight flight = OnThePad();
            flight.Machine.Start();

            // the prelaunch done isn't driven again: the vessel waits with the throttle off and the axes let go
            flight.Run(1);
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            Assert.All(flight.Log, t => Assert.False(t.Command.DrivePrelaunch));
            AscentCommand cmd = flight.Log.Last().Command;
            Assert.Equal(AscentThrottle.OFF, cmd.Throttle);
            Assert.Equal(AscentAttitude.OFF, cmd.Attitude);
            Assert.Equal("ENABLED", flight.Machine.GuidanceStatus);

            // the first solve arrives: straight up under the guidance throttle, awaiting liftoff
            Assert.True(flight.Machine.SetSolution(PadSolution(flight.Plan())));
            flight.Step();
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            cmd = flight.Log.Last().Command;
            Assert.Equal(AscentThrottle.GUIDED, cmd.Throttle);
            Assert.Equal(AscentAttitude.VERTICAL, cmd.Attitude);
            Assert.Equal("BURNING", flight.Machine.GuidanceStatus);

            // liftoff
            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Step();
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);
            Assert.Equal("BURNING", flight.Machine.GuidanceStatus);
        }

        [Fact]
        public void PadHoldsInPrelaunchThroughTheCountdown()
        {
            AscentFlight flight = OnThePad();
            flight.CountdownActive = true;
            flight.Engage(PadSolution(flight.Plan()));

            // a Solution, but no throttle and no autostaging until T-0
            flight.Run(1);
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            AscentCommand cmd = flight.Log.Last().Command;
            Assert.Equal(AscentThrottle.OFF, cmd.Throttle);
            Assert.Equal(AscentAttitude.OFF, cmd.Attitude);
            Assert.Equal(-1, cmd.AutostageLimit);
            Assert.Equal("INITIALIZED", flight.Machine.GuidanceStatus);

            // T-0 stages and ends the countdown: the throttle up while the clamps hold the vessel
            flight.CountdownActive = false;
            flight.Step();
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            cmd = flight.Log.Last().Command;
            Assert.Equal(AscentThrottle.GUIDED, cmd.Throttle);
            Assert.Equal(AscentAttitude.VERTICAL, cmd.Attitude);
            Assert.Equal("BURNING", flight.Machine.GuidanceStatus);

            // the clamps let go
            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Step();
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);
        }

        // Released on the pad (a Solution, and no countdown), the vessel waits in PRELAUNCH at full throttle and pointed up until
        // it leaves the ground: for the player to stage, then for the clamps to let go.  It takes Solutions until then, so the one
        // flown from liftoff is as new as the pad's last solve.
        [Fact]
        public void TheClampsHoldInPrelaunch()
        {
            AscentFlight flight = OnThePad();
            flight.Engage(PadSolution(flight.Plan(), 0.5));

            flight.Run(10);
            Assert.All(flight.Log, t =>
            {
                Assert.Equal(PSGState.PRELAUNCH, t.State);
                Assert.Equal(AscentAttitude.VERTICAL, t.Command.Attitude);
                Assert.Equal(AscentThrottle.GUIDED, t.Command.Throttle);
                Assert.Equal(1, t.Command.ThrottleValue);
            });

            Assert.True(flight.Machine.TakesSolution);
            Solution resolved = PadSolution(flight.Plan(), 0.5);
            Assert.True(flight.Machine.SetSolution(resolved));

            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Step();
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);
            Assert.False(flight.Machine.TakesSolution);
            Assert.Same(resolved, flight.Machine.Solution);
            Assert.Equal("PRELAUNCH VERTICAL_ASCENT", flight.Sequence());

            // guidance's phase is the guided rest of the stage after the path: never the rise (phase 0), which VERTICAL_ASCENT
            // flies, nor the pitchover and the gravity turn (1 and 2)
            resolved.Phases[0].Rise.ShouldBeTrue();
            flight.Machine.CurrentPhaseTgo.ShouldEqual(resolved.Tgo(flight.Log.Last().Met, 3), 1e-12);
        }

        // The player stages by hand (solid boosters) before the first solve arrives: nothing flies without a Solution, so the
        // vessel waits in PRELAUNCH off the pad with the throttle off and the axes let go, and takes the Solution when it comes.
        [Fact]
        public void LiftoffWithoutASolutionHoldsInPrelaunch()
        {
            AscentFlight flight = OnThePad();
            flight.Machine.Start();
            flight.Run(1);
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);

            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Run(1);
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            AscentCommand cmd = flight.Log.Last().Command;
            Assert.Equal(AscentThrottle.OFF, cmd.Throttle);
            Assert.Equal(AscentAttitude.OFF, cmd.Attitude);
            Assert.True(flight.Machine.TakesSolution);
            Assert.Equal("ENABLED", flight.Machine.GuidanceStatus);

            // the first solve, started on the pad, plans the rise from there
            Assert.True(flight.Machine.SetSolution(PadSolution(flight.Plan())));
            flight.Step();
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);
            Assert.Equal("PRELAUNCH VERTICAL_ASCENT", flight.Sequence());
        }

        [Fact]
        public void ASolutionDroppedOnThePadHoldsTheLaunch()
        {
            AscentFlight flight = OnThePad();
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(60), Fixed(40), Fixed(30)));
            flight.Step();
            Assert.Equal(AscentThrottle.GUIDED, flight.Log.Last().Command.Throttle);

            // a countdown started on the pad (PSGSimulation.FlushSolution): the autopilot runs the prelaunch again
            flight.Machine.ResetGuidance();
            flight.PrelaunchDone = false;
            flight.CountdownActive = true;
            flight.Step();
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            AscentCommand cmd = flight.Log.Last().Command;
            Assert.True(cmd.DrivePrelaunch);
            Assert.Equal(AscentThrottle.OFF, cmd.Throttle);
            Assert.Equal(AscentAttitude.OFF, cmd.Attitude);
            Assert.Equal("PRELAUNCH", flight.Sequence());
        }

        // Only FlushSolution drops a Solution, which is for the ground, but a climb that lost its Solution goes back to waiting
        // for one with the throttle off, as nothing flies without one.
        [Fact]
        public void ASolutionDroppedInTheClimbGoesBackToPrelaunch()
        {
            AscentFlight flight = ThreeStages();
            flight.Engage(PadSolution(flight.Plan()));
            flight.Step();
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);

            flight.Machine.ResetGuidance();
            flight.Step();
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            AscentCommand cmd = flight.Log.Last().Command;
            Assert.Equal(AscentThrottle.OFF, cmd.Throttle);
            Assert.Equal(AscentAttitude.OFF, cmd.Attitude);
            Assert.Equal("PRELAUNCH VERTICAL_ASCENT PRELAUNCH", flight.Sequence());
        }

        // In-flight engagement isn't supported, but it doesn't fly without a Solution: the countdown's prelaunch skips itself off
        // the pad, and the vessel waits in PRELAUNCH with the throttle off and the axes let go until one arrives.
        [Fact]
        public void EngagedInFlightHoldsUntilASolution()
        {
            AscentFlight flight = OneStage();
            flight.PrelaunchDone = false;
            flight.Machine.Start();

            flight.Step();
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            AscentCommand cmd = flight.Log.Last().Command;
            Assert.True(cmd.DrivePrelaunch);
            Assert.Equal(AscentThrottle.OFF, cmd.Throttle);
            Assert.Equal(AscentAttitude.OFF, cmd.Attitude);

            flight.PrelaunchDone = true;
            flight.Run(1);
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            Assert.All(flight.Log, t =>
            {
                Assert.Equal(AscentThrottle.OFF, t.Command.Throttle);
                Assert.Equal(AscentAttitude.OFF, t.Command.Attitude);
            });
            Assert.True(flight.Machine.TakesSolution);

            // with no path to fly (nor a rise), it goes on through the vertical ascent to guidance in one tick
            Assert.True(flight.Machine.SetSolution(Solve(flight.Plan(), MET0, Fixed(100))));
            flight.Step();
            Assert.Equal("PRELAUNCH BURNING", flight.Sequence());
        }

        // The vertical ascent, the pitchover and the gravity turn fly the pad Solution to guidance, so a Solution that arrives in
        // them (a solve still running at liftoff) is refused: the path is flown with no optimizer.  On the pad they are taken
        // until liftoff.
        [Fact]
        public void ClimbRefusesALateSolution()
        {
            AscentFlight flight = OnThePad();
            flight.Engage(PadSolution(flight.Plan()));

            flight.Step();
            Assert.Equal(PSGState.PRELAUNCH, flight.Machine.State);
            Assert.True(flight.Machine.TakesSolution);
            Solution pad = PadSolution(flight.Plan());
            Assert.True(flight.Machine.SetSolution(pad));

            // off the pad, short of the plan's speed at the top of the rise
            flight.Grounded = false;
            flight.LiftedOff = true;
            flight.Step();
            Assert.Equal(PSGState.VERTICAL_ASCENT, flight.Machine.State);
            Assert.False(flight.Machine.TakesSolution);
            Assert.False(flight.Machine.SetSolution(PadSolution(flight.Plan())));

            // past it
            Assert.True(flight.RunUntil(PSGState.PITCHOVER, 3));
            Assert.False(flight.Machine.TakesSolution);
            Assert.False(flight.Machine.SetSolution(PadSolution(flight.Plan())));

            Assert.Same(pad, flight.Machine.Solution);
        }

        /*
         * The last stage
         */

        [Fact]
        public void PreciseLastStageFliesTerminalGuidance()
        {
            AscentFlight flight = OneStage();
            Solution solution = Solve(flight.Plan(), MET0, Cut(60));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING TERMINAL FINISHED", flight.Sequence());
            AtAbout(solution.Tf - 10, flight.EnteredAt(PSGState.TERMINAL), DT);
            // cut on the target's angular momentum, a tick ahead
            AtAbout(solution.Tf, flight.EnteredAt(PSGState.FINISHED), 2 * DT);
            Assert.Equal(1, flight.Count(AscentEvents.TERMINAL_STARTED));
            AtAbout(solution.Tf - 10, flight.At(AscentEvents.TERMINAL_STARTED), DT);
            Assert.Equal(1, flight.Count(AscentEvents.FINISHED));
            Assert.All(flight.In(PSGState.TERMINAL), t =>
            {
                // out of time warp for the last 5 s before the cut
                Assert.Equal(solution.Tf - t.Met <= 5 ? AscentWarp.REALTIME : AscentWarp.NONE, t.Command.Warp);
                Assert.Equal(AscentThrottle.GUIDED, t.Command.Throttle);
            });
            Assert.Equal(0, flight.Throttle);
            Assert.InRange(flight.EngineOf(1).Fuel, 39.9, 40.1);
        }

        [Fact]
        public void RcsTrimsAfterTheEnginesCut()
        {
            AscentFlight flight = OneStage();
            flight.RcsThrust = 1;
            flight.RCSGroup = true;
            Solution solution = Solve(flight.Plan(), MET0, Cut(60));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING TERMINAL TERMINAL_RCS FINISHED", flight.Sequence());
            // the engines are cut two ticks ahead of the target, and the RCS trims the last one
            AtAbout(solution.Tf - 2 * DT, flight.EnteredAt(PSGState.TERMINAL_RCS), 2 * DT);
            Assert.Single(flight.In(PSGState.TERMINAL_RCS));
            Assert.All(flight.In(PSGState.TERMINAL_RCS), t =>
            {
                Assert.Equal(AscentThrottle.RCS_FORWARD, t.Command.Throttle);
                Assert.Equal(AscentWarp.REALTIME, t.Command.Warp);
            });
            // terminal guidance started once, as TERMINAL was entered
            Assert.Equal(1, flight.Count(AscentEvents.TERMINAL_STARTED));
            AtAbout(flight.EnteredAt(PSGState.TERMINAL), flight.At(AscentEvents.TERMINAL_STARTED));
            Assert.Equal(1, flight.Count(AscentMessages.RCS_TRIM));
            Assert.DoesNotContain(flight.Log, t => t.Command.RCSGroupOn);
        }

        [Fact]
        public void TgoAndVgoStayFrozenAsTheTrimEnds()
        {
            AscentFlight flight = OneStage();
            flight.RcsThrust = 1;
            flight.RCSGroup = true;
            // a slow trim, which ends well past the end of the Solution
            flight.RcsTrajectoryRate = 0.1;
            Solution solution = Solve(flight.Plan(), MET0, Cut(60));
            flight.Engage(solution);

            // frozen at the engine cut
            Assert.True(flight.RunUntil(PSGState.TERMINAL_RCS));
            double tgo = flight.Machine.Tgo;
            double vgo = flight.Machine.Vgo;
            double phaseTgo = flight.Machine.CurrentPhaseTgo;

            flight.Fly();

            Assert.True(flight.In(PSGState.TERMINAL_RCS).Count() > 1);
            Assert.True(flight.EnteredAt(PSGState.FINISHED) > solution.Tf);
            // the tick the trim ends doesn't read the Solution past its end
            Assert.Equal(tgo, flight.Machine.Tgo);
            Assert.Equal(vgo, flight.Machine.Vgo);
            Assert.Equal(phaseTgo, flight.Machine.CurrentPhaseTgo);
            Assert.True(flight.Machine.Tgo >= 0);
        }

        [Fact]
        public void RcsGroupOffSkipsTheTrim()
        {
            AscentFlight flight = OneStage();
            flight.RcsThrust = 1;
            Solution solution = Solve(flight.Plan(), MET0, Cut(60));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING TERMINAL FINISHED", flight.Sequence());
            AtAbout(solution.Tf, flight.EnteredAt(PSGState.FINISHED), 2 * DT);
            // it says the RCS is off, and leaves it off
            Assert.Equal(1, flight.Count(AscentMessages.RCS_OFF));
            AtAbout(solution.Tf - 10, flight.Log.First(t => (t.Command.Messages & AscentMessages.RCS_OFF) != 0).Met, DT);
            Assert.DoesNotContain(flight.Log, t => t.Command.RCSGroupOn);
            Assert.False(flight.RCSGroup);
        }

        [Fact]
        public void RcsGroupSwitchedOffEndsTheTrim()
        {
            AscentFlight flight = OneStage();
            flight.RcsThrust = 1;
            flight.RCSGroup = true;
            // the trim never reaches the target
            flight.RcsTrajectoryRate = 0;
            flight.Engage(Solve(flight.Plan(), MET0, Cut(60)));

            Assert.True(flight.RunUntil(PSGState.TERMINAL_RCS));
            flight.Run(0.5);
            Assert.Equal(PSGState.TERMINAL_RCS, flight.Machine.State);

            flight.RCSGroup = false;
            flight.Step();

            Assert.Equal(PSGState.FINISHED, flight.Machine.State);
        }

        [Fact]
        public void RcsRunningDryEndsTheTrim()
        {
            AscentFlight flight = OneStage();
            flight.RcsThrust = 1;
            flight.RCSGroup = true;
            flight.RcsTrajectoryRate = 0;
            flight.RcsFuel = 0.5;
            flight.Engage(Solve(flight.Plan(), MET0, Cut(60)));

            Assert.True(flight.RunUntil(PSGState.TERMINAL_RCS));
            double trim = flight.Log.Last().Met;

            flight.Fly();

            // out of RCS propellant after 0.5 s, and spent a second later
            AtAbout(trim + 1.5, flight.EnteredAt(PSGState.FINISHED), DT, 2 * DT);
        }

        [Fact]
        public void FixedLastStageFlameoutPastItsEndFinishes()
        {
            AscentFlight flight = OneStage();
            AscentFlight.Engine engine = flight.EngineOf(1);
            engine.Fuel = 50;
            engine.FailAt = MET0 + 45;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(40)));

            flight.Fly();

            // it burns on into its residuals past its end, and a second without thrust after that is the end, with the
            // propellant the stage stats still show
            Assert.Equal("PRELAUNCH BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 46, flight.EnteredAt(PSGState.FINISHED), DT, 2 * DT);
            Assert.InRange(engine.Fuel, 4.9, 5.1);
        }

        [Fact]
        public void FixedLastStageRunningDryEarlyFinishes()
        {
            AscentFlight flight = OneStage();
            flight.EngineOf(1).Fuel = 30;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(40)));

            flight.Fly();

            // the stage stats show it empty at their next run
            Assert.Equal("PRELAUNCH BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 30, flight.EnteredAt(PSGState.FINISHED), 0, flight.StatsPeriod + 2 * DT);
        }

        [Fact]
        public void FixedLastStageWaitingToLightDoesNotFinish()
        {
            AscentFlight flight = OneStage();
            AscentFlight.Engine engine = flight.EngineOf(1);
            engine.Fuel = 40;
            engine.LightAt = MET0 + 5;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(40)));

            // no thrust with its propellant, before its end
            flight.Run(5);
            Assert.Equal(PSGState.BURNING, flight.Machine.State);
            Assert.Equal(0, engine.Burns);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING FINISHED", flight.Sequence());
            Assert.Equal(1, engine.Burns);
            AtAbout(MET0 + 45, flight.EnteredAt(PSGState.FINISHED), 0, flight.StatsPeriod + 2 * DT);
        }

        [Fact]
        public void LastStageWaitingToLightPastItsEndDoesNotFinish()
        {
            // a 2 s kick stage, staged on time, whose engine waits 5 s for its propellant to settle
            AscentFlight flight = TwoStages(40, 2);
            AscentFlight.Engine engine = flight.EngineOf(1);
            engine.LightAt = MET0 + 45;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(40), Fixed(2)));

            flight.Fly();

            // past its end, it has not lit since the vessel staged into it
            Assert.Equal("PRELAUNCH BURNING FINISHED", flight.Sequence());
            Assert.Equal(1, engine.Burns);
            Assert.Equal(0, engine.Fuel);
            AtAbout(MET0 + 47, flight.EnteredAt(PSGState.FINISHED), 0, flight.StatsPeriod + 2 * DT);
        }

        [Fact]
        public void LastStageFailingToLightFinishes()
        {
            // a 2 s kick stage whose engine never lights
            AscentFlight flight = TwoStages(40, 2);
            AscentFlight.Engine engine = flight.EngineOf(1);
            engine.FailAt = MET0;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(40), Fixed(2)));

            flight.Fly();

            // unlit for IGNITION_TIMEOUT (10 s) after the vessel staged into it, past its end, and a second without thrust
            Assert.Equal("PRELAUNCH BURNING FINISHED", flight.Sequence());
            Assert.Equal(0, engine.Burns);
            AtAbout(MET0 + 51, flight.EnteredAt(PSGState.FINISHED), 0, 2 * DT);
        }

        /*
         * How burns end
         */

        // the BurnEnd of each phase of a Solution, "-" for its coast, and "skip" for a phase guidance never flies
        private static string BurnEnds(AscentFlight flight, Solution solution)
        {
            flight.Engage(solution);
            return string.Join(" ", solution.Phases.Select((phase, p) =>
                phase.Skip ? "skip" : phase.Coast ? "-" : flight.Machine.BurnEndOf(p).ToString()));
        }

        [Fact]
        public void EachBurnEndsOneWay()
        {
            // the rows of the table in the AscentStateMachine doc
            AscentFlight flight = ThreeStages();
            Assert.Equal("JETTISON DEPLETION BURNOUT", BurnEnds(flight, Solve(flight.Plan(), MET0, Cut(50), Fixed(40), Fixed(30))));

            flight = ThreeStages();
            Assert.Equal("DEPLETION DEPLETION TERMINAL", BurnEnds(flight, Solve(flight.Plan(), MET0, Fixed(60), Fixed(40), Cut(30))));

            flight = ThreeStages();
            Assert.Equal("COAST - DEPLETION BURNOUT",
                BurnEnds(flight, Solve(flight.Plan(BEFORE, 1), MET0, Cut(50), Coast(30), Fixed(40), Fixed(30))));

            flight = TwoStages(80);
            Assert.Equal("COAST - DEPLETION BURNOUT",
                BurnEnds(flight, Solve(flight.Plan(DURING, 1), MET0, Cut(30), Coast(20), Fixed(50), Fixed(30))));

            flight = TwoStages();
            Assert.Equal("COAST - BURNOUT", BurnEnds(flight, Solve(flight.Plan(AFTER, 1), MET0, Cut(30), Coast(20), Fixed(30))));

            // boosters around a sustainer
            flight = new AscentFlight(1);
            flight.AddEngine(2, 1, -1, 100);
            flight.AddEngine(31, 1, 0, 40);
            flight.AddEngine(32, 1, 0, 40);
            Assert.Equal("JETTISON BURNOUT", BurnEnds(flight, Solve(flight.Plan(), MET0, Cut(30), Fixed(70))));

            // an optimized burn the optimizer burns out
            flight = TwoStages();
            Assert.Equal("DEPLETION TERMINAL", BurnEnds(flight, Solve(flight.Plan(), MET0, Optimized(40), Cut(30))));

            // Phases the optimizer shrank to nothing are skipped.  A coast-during shrunk to nothing takes the burn before it
            // with it (the zero coast constraint), and its stage is one burn.
            flight = TwoStages(80);
            Assert.Equal("skip skip DEPLETION BURNOUT",
                BurnEnds(flight, Solve(flight.Plan(DURING, 1), MET0, Cut(0), Coast(0), Fixed(80), Fixed(30))));

            // without its coast the burn cut before a coast-before is cut before a fixed upper stack
            flight = ThreeStages();
            Assert.Equal("JETTISON skip DEPLETION BURNOUT",
                BurnEnds(flight, Solve(flight.Plan(BEFORE, 1), MET0, Cut(50), Coast(0), Fixed(40), Fixed(30))));

            // without the burn before a coast-during, the booster is the last burn before the coast
            flight = ThreeStages();
            Assert.Equal("COAST skip - DEPLETION BURNOUT",
                BurnEnds(flight, Solve(flight.Plan(DURING, 1), MET0, Fixed(60), Cut(0), Coast(20), Fixed(40), Fixed(30))));
        }

        /*
         * JETTISON
         */

        [Fact]
        public void BoosterBeforeAFixedStackIsJettisoned()
        {
            AscentFlight flight = ThreeStages();
            flight.Engage(Solve(flight.Plan(), MET0, Cut(50), Fixed(40), Fixed(30)));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 50, flight.EnteredAt(PSGState.JETTISON));

            // a tick with the throttle off: the stage drops the booster's engine at once
            Tick jettison = Assert.Single(flight.In(PSGState.JETTISON));
            Assert.Equal(AscentThrottle.OFF, jettison.Command.Throttle);
            Assert.Equal(AscentStaging.IMMEDIATE, jettison.Command.Staging);

            Assert.Equal(2, flight.Stagings.Count);
            Assert.Equal(StagedBy.IMMEDIATE, flight.Stagings[0].By);
            Assert.Equal(2, flight.Stagings[0].From);
            Assert.Equal(StagedBy.AUTOSTAGING, flight.Stagings[1].By);
            Assert.Equal(1, flight.Stagings[1].From);

            // dropped with its propellant, and no engine lit twice
            Assert.InRange(flight.EngineOf(3).Fuel, 9.9, 10.1);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));

            // out of time warp for the last 5 s before the cut
            double cut = MET0 + 50;
            Assert.All(flight.In(PSGState.BURNING), t =>
                Assert.Equal(t.Met < cut && cut - t.Met <= 5 ? AscentWarp.REALTIME : AscentWarp.NONE, t.Command.Warp));
            Assert.Contains(flight.Log, t => t.Command.Warp == AscentWarp.REALTIME);
        }

        // a cut planned 0.005 s past a tick is made on that tick, and one 0.015 s past it on the next
        [Theory]
        [InlineData(0.005, 0)]
        [InlineData(0.015, DT)]
        public void JettisonCutsOnTheNearestTick(double offset, double late)
        {
            AscentFlight flight = ThreeStages();
            flight.Engage(Solve(flight.Plan(), MET0, Cut(50 + offset), Fixed(40), Fixed(30)));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 50 + late, flight.EnteredAt(PSGState.JETTISON), 1e-6, 1e-6);
        }

        [Fact]
        public void JettisonStagesThroughAFairing()
        {
            // KSP stage 2 drops a fairing (held by its conditions) between the booster and its decoupler: the stats rows are KSP
            // stages 0-3, the booster's in stage 2, and stage 3 has its engine with no delta-v
            var flight = new AscentFlight(3) { HoldFairings = true };
            flight.AddEngine(1, 0, -1, 30);
            flight.AddEngine(2, 1, 0, 40);
            flight.AddEngine(3, 3, 1, 60);
            flight.AddPart(100, 2, true);
            flight.Engage(Solve(flight.Plan(), MET0, Cut(50), Fixed(40), Fixed(30)));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 50, flight.EnteredAt(PSGState.JETTISON));

            // two stages, the second when KSP's staging cooldown allows it, with the throttle off throughout
            var guidance = flight.Stagings.Where(s => s.By == StagedBy.IMMEDIATE).ToList();
            Assert.Equal(new[] { 3, 2 }, guidance.Select(s => s.From));
            AtAbout(MET0 + 50, guidance[0].Met);
            AtAbout(guidance[0].Met + flight.StagingCooldown, guidance[1].Met, 0, 2 * DT);
            Assert.True(flight.StagingRefusals > 0);
            Assert.All(flight.In(PSGState.JETTISON), t => Assert.Equal(AscentThrottle.OFF, t.Command.Throttle));
            Assert.Equal(1, flight.EngineOf(3).Burns);
        }

        [Fact]
        public void JettisonWaitsForKSPToStage()
        {
            AscentFlight flight = ThreeStages();
            flight.RefuseStagingUntil = MET0 + 52;
            flight.Engage(Solve(flight.Plan(), MET0, Cut(50), Fixed(40), Fixed(30)));

            flight.Fly();

            // it asks every tick, with the throttle off, until KSP stages
            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            Assert.InRange(flight.In(PSGState.JETTISON).Count(), 100, 102);
            Assert.All(flight.In(PSGState.JETTISON), t =>
            {
                Assert.Equal(AscentThrottle.OFF, t.Command.Throttle);
                Assert.Equal(AscentStaging.IMMEDIATE, t.Command.Staging);
            });
            Assert.InRange(flight.StagingRefusals, 99, 101);
            Assert.Equal(StagedBy.IMMEDIATE, flight.Stagings[0].By);
            AtAbout(MET0 + 52, flight.Stagings[0].Met);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        // A solve started before the cut lands while JETTISON waits for KSP to stage, its booster ending 3 s later (the vessel
        // was behind when it started).  Flown, it would take guidance back to BURNING and throttle the cut booster up again (a
        // RealFuels engine with no relights lost), so it is refused and the jettison goes on (#2782).
        [Fact]
        public void JettisonRefusesALateSolution()
        {
            AscentFlight flight = ThreeStages();
            flight.RefuseStagingUntil = MET0 + 51;
            Solution pad = Solve(flight.Plan(), MET0, Cut(50), Fixed(40), Fixed(30));
            flight.Engage(pad);

            Assert.True(flight.RunUntil(PSGState.JETTISON, 100));
            flight.Run(0.4);
            Assert.Equal(PSGState.JETTISON, flight.Machine.State);
            Assert.False(flight.Machine.TakesSolution);

            Assert.False(flight.Machine.SetSolution(Solve(flight.FlownPlan, MET0 + 39, Cut(14), Fixed(40), Fixed(30))));
            Assert.Same(pad, flight.Machine.Solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        [Fact]
        public void JettisonDropsTheBoostersOfASustainer()
        {
            // two boosters (engines 31, 32) burn with the sustainer (engine 2) in KSP stage 1, and stage 0 drops them: the plan's
            // stages are the sustainer alone (KSP stage 0) and the three together (KSP stage 1)
            var flight = new AscentFlight(1);
            flight.AddEngine(2, 1, -1, 100);
            flight.AddEngine(31, 1, 0, 40);
            flight.AddEngine(32, 1, 0, 40);
            flight.Engage(Solve(flight.Plan(), MET0, Cut(30), Fixed(70)));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 30, flight.EnteredAt(PSGState.JETTISON));
            // the boosters leave and the sustainer burns on (FlightPlan.PartsJettisonedWith)
            Assert.Single(flight.In(PSGState.JETTISON));
            Assert.Equal(1, flight.EngineOf(31).Burns);
            Assert.Equal(1, flight.EngineOf(32).Burns);
            Assert.InRange(flight.EngineOf(31).Fuel, 9.9, 10.1);
            // the sustainer burns on through the jettison at the next burn's throttle: a cut would shut it down
            Assert.All(flight.In(PSGState.JETTISON), t => Assert.Equal(AscentThrottle.GUIDED, t.Command.Throttle));
            Assert.Equal(1, flight.EngineOf(2).Burns);
        }

        [Fact]
        public void JettisonAtTheAutostageLimitGivesUp()
        {
            // the first burn's engine (3) is never dropped, and KSP stage 1 only lights the last stage's (2): hot staging keeps
            // autostaging from lighting it early, and the stats rows are KSP stage 0 (empty), 1 and 2
            var flight = new AscentFlight(2) { HotStaging = true };
            flight.AddEngine(2, 1, -1, 40);
            flight.AddEngine(3, 2, -1, 60);
            flight.Engage(Solve(flight.Plan(), MET0, Cut(50), Fixed(40)));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            // one stage takes it to the last stage's KSP stage, where autostaging stops, with the engine still on the vessel:
            // guidance gives up on it (with a warning) and the next burn's throttle relights it
            Staging staging = Assert.Single(flight.Stagings);
            Assert.Equal(StagedBy.IMMEDIATE, staging.By);
            Assert.Equal(2, staging.From);
            Assert.Single(flight.In(PSGState.JETTISON));
            Assert.Equal(2, flight.EngineOf(3).Burns);
            Assert.Equal(1, flight.EngineOf(2).Burns);
        }

        [Fact]
        public void BurnedOutBoosterIsNotJettisoned()
        {
            AscentFlight flight = ThreeStages();
            flight.Engage(Solve(flight.Plan(), MET0, Optimized(60), Fixed(40), Fixed(30)));

            flight.Fly();

            // autostaging drops the empty stages, and guidance never stages
            Assert.Equal("PRELAUNCH BURNING FINISHED", flight.Sequence());
            Assert.All(flight.Log, t => Assert.Equal(AscentStaging.NONE, t.Command.Staging));
            Assert.Equal(2, flight.Stagings.Count);
            Assert.All(flight.Stagings, s => Assert.Equal(StagedBy.AUTOSTAGING, s.By));
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        /*
         * Coasts
         */

        // the ullage of a flight with 1 kN of RCS: 1 m/s at 1 m/s² (AscentFlight.UllageDeltaV), and the second over it
        private const double ULLAGE_LEAD = 2;

        [Fact]
        public void CoastBefore()
        {
            AscentFlight flight = ThreeStages();
            flight.RcsThrust = 1;
            // BURN:0 BURN:1 COAST_BEFORE:1 BURN:2
            Solution solution = Solve(flight.Plan(BEFORE, 1), MET0, Cut(50), Coast(30), Fixed(40), Fixed(30));
            double coastStart = solution.StartTime(1);
            double coastEnd = solution.EndTime(1);
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            AtAbout(coastStart, flight.EnteredAt(PSGState.COASTING));
            Assert.Equal(1, flight.Count(AscentEvents.COAST_STARTED));
            AtAbout(coastStart, flight.At(AscentEvents.COAST_STARTED));
            Assert.Equal(1, flight.Count(AscentEvents.COAST_ENDED));
            AtAbout(coastEnd, flight.At(AscentEvents.COAST_ENDED));

            // the RCS group is turned on for the coast
            Assert.Equal(1, flight.Count(AscentMessages.RCS_COAST));
            Assert.Equal(1, flight.Log.Count(t => t.Command.RCSGroupOn));
            AtAbout(coastStart, flight.Log.First(t => t.Command.RCSGroupOn).Met);

            // COASTING stages the cut booster off, into the coast's KSP stage, whose engine waits for the burn after the coast
            Assert.Equal(StagedBy.STAGE, flight.Stagings[0].By);
            Assert.Equal(2, flight.Stagings[0].From);
            AtAbout(coastStart, flight.Stagings[0].Met);
            Assert.InRange(flight.EngineOf(3).Fuel, 9.9, 10.1);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));

            // the ullage RCS for the last ULLAGE_LEAD seconds of the coast
            Assert.All(flight.In(PSGState.COASTING), t =>
                Assert.Equal(coastEnd - t.Met < ULLAGE_LEAD ? AscentThrottle.RCS_FORWARD : AscentThrottle.OFF, t.Command.Throttle));
            Assert.Contains(flight.Log, t => t.Command.Throttle == AscentThrottle.RCS_FORWARD);

            // autostaging stops at the coast's KSP stage until the coast is over, then at the last stage's
            Assert.All(flight.Log.Where(t => t.State != PSGState.FINISHED), t =>
                Assert.Equal(t.Met < coastEnd ? 1 : 0, t.Command.AutostageLimit));

            // out of time warp for the last 5 s before the coast starts, and from 5 s before its ullage
            double ullage = coastEnd - ULLAGE_LEAD;
            Assert.All(flight.In(PSGState.BURNING), t =>
                Assert.Equal(t.Met < coastStart && coastStart - t.Met <= 5 ? AscentWarp.REALTIME : AscentWarp.NONE, t.Command.Warp));
            Assert.All(flight.In(PSGState.COASTING), t =>
                Assert.Equal(ullage - t.Met <= 5 ? AscentWarp.REALTIME : AscentWarp.NONE, t.Command.Warp));
            Assert.Contains(flight.In(PSGState.BURNING), t => t.Command.Warp == AscentWarp.REALTIME);
            Assert.Contains(flight.In(PSGState.COASTING), t => t.Command.Warp == AscentWarp.REALTIME);
        }

        // a coast planned to start and end 0.005 s past a tick does so on that tick, and 0.015 s past it on the next
        [Theory]
        [InlineData(0.005, 0)]
        [InlineData(0.015, DT)]
        public void CoastCutsOnTheNearestTick(double offset, double late)
        {
            AscentFlight flight = ThreeStages();
            flight.Engage(Solve(flight.Plan(BEFORE, 1), MET0, Cut(50 + offset), Coast(30), Fixed(40), Fixed(30)));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 50 + late, flight.EnteredAt(PSGState.COASTING), 1e-6, 1e-6);
            AtAbout(MET0 + 80 + late, flight.At(AscentEvents.COAST_ENDED), 1e-6, 1e-6);
        }

        [Fact]
        public void CoastDuring()
        {
            AscentFlight flight = TwoStages(80);
            // BURN:0 BURN:1 COAST_DURING:1 BURN:1
            Solution solution = Solve(flight.Plan(DURING, 1), MET0, Cut(30), Coast(20), Fixed(50), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            AtAbout(solution.StartTime(1), flight.EnteredAt(PSGState.COASTING));
            AtAbout(solution.EndTime(1), flight.At(AscentEvents.COAST_ENDED));
            Assert.Equal(1, flight.Count(AscentEvents.COAST_STARTED));
            Assert.Equal(1, flight.Count(AscentEvents.COAST_ENDED));

            // the coast is in the KSP stage the vessel is in: guidance stages nothing, and the stage's engine lights again after it
            Assert.All(flight.Log, t => Assert.Equal(AscentStaging.NONE, t.Command.Staging));
            Staging staging = Assert.Single(flight.Stagings);
            Assert.Equal(StagedBy.AUTOSTAGING, staging.By);
            Assert.Equal(2, flight.EngineOf(2).Burns);
        }

        // The spin-up is asked for in the coast's last SpinupLeadTime seconds, then held through an unguided burn after it (a
        // spin-stabilised upper stage), not through a guided one
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SpinupHeldThroughTheUnguidedBurnAfterTheCoast(bool unguided)
        {
            AscentFlight flight = TwoStages();
            flight.SpinupStage = 1;
            // BURN:0 COAST_AFTER:1 BURN:1
            Solution solution = Solve(flight.Plan(AFTER, 1), MET0, Cut(30), Coast(20), Fixed(30));
            solution.Phases[2].Unguided = unguided;
            double spinFrom = solution.EndTime(1) - flight.SpinupLeadTime;
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING JETTISON BURNING FINISHED", flight.Sequence());
            Assert.All(flight.In(PSGState.COASTING).Where(t => t.Met < spinFrom - DT), t => Assert.False(t.Command.Spinup));
            Assert.All(flight.In(PSGState.COASTING).Where(t => t.Met > spinFrom + DT), t => Assert.True(t.Command.Spinup));
            Assert.Contains(flight.In(PSGState.COASTING), t => t.Command.Spinup);
            Assert.All(flight.Log.Where(t => t.Met < flight.EnteredAt(PSGState.COASTING)), t => Assert.False(t.Command.Spinup));
            double after = flight.EnteredAt(PSGState.JETTISON);
            Assert.All(flight.Log.Where(t => t.Met >= after && t.State != PSGState.FINISHED), t => Assert.Equal(unguided, t.Command.Spinup));
            Assert.All(flight.In(PSGState.FINISHED), t => Assert.False(t.Command.Spinup));
        }

        // two unguided burns after the spin-up coast (a spin-stabilised upper stack): the spin is asked for every tick through
        // both, and the staging between them
        [Fact]
        public void SpinupHeldThroughTwoUnguidedBurns()
        {
            var flight = new AscentFlight(2);
            flight.AddEngine(1, 0, -1, 30);
            flight.AddEngine(2, 1, 0, 30);
            flight.AddEngine(3, 2, 1, 40);
            flight.SpinupStage = 2;
            // BURN:0 BURN:1 COAST_AFTER:2 BURN:2
            Solution solution = Solve(flight.Plan(AFTER, 2), MET0, Cut(30), Coast(20), Fixed(30), Fixed(30));
            solution.Phases[2].Unguided = true;
            solution.Phases[3].Unguided = true;
            flight.Engage(solution);

            flight.Fly();

            double after = flight.EnteredAt(PSGState.JETTISON);
            Assert.All(flight.Log.Where(t => t.Met >= after && t.State != PSGState.FINISHED), t => Assert.True(t.Command.Spinup));
            Assert.Equal(2, flight.Log.Where(t => t.Met >= after).Select(t => t.Stage).Distinct().Count(s => s < 2));
        }

        // the spin-up on each kind of coast before the unguided burns (a spin-stabilised upper stack): asked in the coast's last
        // SpinupLeadTime seconds in its KSP stage, and held from the coast's end to the end of the ascent.  (A coast during a
        // stage isn't one: the rest of its stage burns guided after it.)
        [Theory]
        [InlineData(BEFORE)]
        [InlineData(AFTER)]
        [InlineData(DEDICATED)]
        public void SpinupOnEachKindOfCoast(PlanEditor.CoastKind kind)
        {
            AscentFlight flight;
            Solution     solution;
            // the plan as the window makes it: the last burn (KSP stage 0) unguided and full, the coast before it with the spin-up
            switch (kind)
            {
                case BEFORE:
                    flight = ThreeStages();
                    // BURN:0 BURN:1 COAST_BEFORE:0 BURN:2
                    solution = Solve(flight.Plan(BEFORE, 0, unguided: 1, spinup: true), MET0, Fixed(60), Cut(30), Coast(20), Fixed(30));
                    break;
                case AFTER:
                    flight = ThreeStages();
                    // BURN:0 BURN:1 COAST_AFTER:1 BURN:2
                    solution = Solve(flight.Plan(AFTER, 1, unguided: 1, spinup: true), MET0, Fixed(60), Cut(30), Coast(20), Fixed(30));
                    break;
                default:
                    // KSP stage 1 only drops the booster
                    flight = new AscentFlight(2);
                    flight.AddEngine(1, 0, -1, 30);
                    flight.AddEngine(3, 2, 1, 60);
                    // BURN:0 COAST_DEDICATED:1 BURN:2
                    solution = Solve(flight.Plan(DEDICATED, 1, unguided: 1, spinup: true), MET0, Cut(50), Coast(20), Fixed(30));
                    break;
            }

            int coast = Enumerable.Range(0, solution.Phases.Count).Single(p => solution.Phases[p].Coast);
            Assert.True(solution.Phases[solution.Phases.Count - 1].Unguided);
            flight.SpinupStage = solution.Phases[coast].KSPStage;
            double coastEnd = solution.EndTime(coast);
            double spinFrom = coastEnd - flight.SpinupLeadTime;
            flight.Engage(solution);

            flight.Fly();

            Assert.Contains("COASTING", flight.Sequence());
            Assert.All(flight.Log.Where(t => t.Met < spinFrom - DT), t => Assert.False(t.Command.Spinup));
            Assert.All(flight.Log.Where(t => t.Met > spinFrom + DT && t.State != PSGState.FINISHED), t => Assert.True(t.Command.Spinup));
            Assert.Contains(flight.Log, t => t.Met > coastEnd + 10 && t.Command.Spinup);
            Assert.All(flight.In(PSGState.FINISHED), t => Assert.False(t.Command.Spinup));
            // the spin may start only in the coast: past it, it is held, never started under thrust
            Assert.All(flight.In(PSGState.COASTING), t => Assert.False(t.Command.SpinupHoldOnly));
            Assert.All(flight.Log.Where(t => t.Command.Spinup && t.State != PSGState.COASTING), t => Assert.True(t.Command.SpinupHoldOnly));
        }

        [Fact]
        public void CoastAfterJettisonsTheCarriedBurn()
        {
            AscentFlight flight = TwoStages();
            // BURN:0 COAST_AFTER:1 BURN:1
            Solution solution = Solve(flight.Plan(AFTER, 1), MET0, Cut(30), Coast(20), Fixed(30));
            double coastEnd = solution.EndTime(1);
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING JETTISON BURNING FINISHED", flight.Sequence());
            AtAbout(solution.StartTime(1), flight.EnteredAt(PSGState.COASTING));

            // the coast is in the KSP stage of the burn it carries, which JETTISON drops as the coast ends
            AtAbout(coastEnd, flight.EnteredAt(PSGState.JETTISON));
            Assert.Single(flight.In(PSGState.JETTISON));
            Assert.Equal(1, flight.Count(AscentEvents.COAST_ENDED));
            AtAbout(coastEnd, flight.At(AscentEvents.COAST_ENDED));

            Staging staging = Assert.Single(flight.Stagings);
            Assert.Equal(StagedBy.IMMEDIATE, staging.By);
            Assert.Equal(1, staging.From);
            AtAbout(coastEnd, staging.Met);

            // dropped with its propellant, never relit
            Assert.InRange(flight.EngineOf(2).Fuel, 9.9, 10.1);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        [Fact]
        public void DedicatedCoast()
        {
            // KSP stage 1 only drops the booster
            var flight = new AscentFlight(2);
            flight.AddEngine(1, 0, -1, 30);
            flight.AddEngine(3, 2, 1, 60);
            // BURN:0 COAST_DEDICATED:1 BURN:2
            Solution solution = Solve(flight.Plan(DEDICATED, 1), MET0, Cut(50), Coast(20), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());

            // COASTING stages the cut booster off into the coast's stage, and autostaging lights the last stage as it ends
            Assert.Equal(2, flight.Stagings.Count);
            Assert.Equal(StagedBy.STAGE, flight.Stagings[0].By);
            Assert.Equal(2, flight.Stagings[0].From);
            AtAbout(solution.StartTime(1), flight.Stagings[0].Met);
            Assert.Equal(StagedBy.AUTOSTAGING, flight.Stagings[1].By);
            Assert.Equal(1, flight.Stagings[1].From);
            AtAbout(solution.EndTime(1), flight.Stagings[1].Met);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        /*
         * Phases the optimizer shrank to nothing, which guidance skips (Phase.Skip)
         */

        // a skipped coast is no coast: no events, no RCS, and the autostaging stops at the last stage
        private static void NoCoast(AscentFlight flight)
        {
            Assert.Equal(0, flight.Count(AscentEvents.COAST_STARTED));
            Assert.Equal(0, flight.Count(AscentEvents.COAST_ENDED));
            Assert.Equal(0, flight.Count(AscentMessages.RCS_COAST));
            Assert.DoesNotContain(flight.Log, t => t.Command.RCSGroupOn);
            Assert.All(flight.Log.Where(t => t.State != PSGState.FINISHED), t => Assert.Equal(0, t.Command.AutostageLimit));
            Assert.False(flight.Machine.HasCoasted);
        }

        // A coast-during in the last stage the optimizer shrank to nothing, with the burn before it (the zero coast constraint):
        // the stage is one burn, never cut and relit, and terminal guidance ends it at the end of the burn after the coast.
        [Fact]
        public void ZeroCoastDuringIsOneBurn()
        {
            AscentFlight flight = OneStage();
            // BURN:0 COAST_DURING:0 BURN:0
            Solution solution = Solve(flight.Plan(DURING, 0), MET0, Cut(0), Coast(0), Cut(60));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING TERMINAL FINISHED", flight.Sequence());
            AtAbout(solution.Tf - 10, flight.EnteredAt(PSGState.TERMINAL), DT);
            AtAbout(solution.Tf, flight.EnteredAt(PSGState.FINISHED), 2 * DT);
            NoCoast(flight);
            // the stage of the burn before the coast is still there, and a solve may make the coast long enough to fly
            Assert.Equal(0, flight.Count(AscentEvents.COAST_SKIPPED));
            Assert.Equal(1, flight.EngineOf(1).Burns);
            Assert.InRange(flight.EngineOf(1).Fuel, 39.9, 40.1);
        }

        // the same before the last stage: the stage burns out into the last stage, which autostaging lights
        [Fact]
        public void ZeroCoastDuringBeforeTheLastStage()
        {
            AscentFlight flight = TwoStages(80);
            // BURN:0 BURN:1 COAST_DURING:1 BURN:1
            Solution solution = Solve(flight.Plan(DURING, 1), MET0, Cut(0), Coast(0), Fixed(80), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING FINISHED", flight.Sequence());
            NoCoast(flight);
            // the coast is in the burn's own stage, which takes it along as it goes (FlightPlan.ReconcileStages)
            Assert.Equal(0, flight.Count(AscentEvents.COAST_SKIPPED));
            Assert.True(flight.FlownPlan.Stages[2].Done);
            Assert.All(flight.Log, t => Assert.Equal(AscentStaging.NONE, t.Command.Staging));
            Staging staging = Assert.Single(flight.Stagings);
            Assert.Equal(StagedBy.AUTOSTAGING, staging.By);
            AtAbout(MET0 + 80, staging.Met, 0, flight.StatsPeriod + 2 * DT);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        // A coast-before the optimizer shrank to nothing: the burn cut before it is cut before a fixed upper stack, which JETTISON
        // drops at its planned end.
        [Fact]
        public void ZeroCoastBeforeJettisons()
        {
            AscentFlight flight = ThreeStages();
            // BURN:0 BURN:1 COAST_BEFORE:1 BURN:2
            Solution solution = Solve(flight.Plan(BEFORE, 1), MET0, Cut(50), Coast(0), Fixed(40), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 50, flight.EnteredAt(PSGState.JETTISON));
            NoCoast(flight);
            Assert.Equal(StagedBy.IMMEDIATE, flight.Stagings[0].By);
            Assert.Equal(2, flight.Stagings[0].From);
            Assert.InRange(flight.EngineOf(3).Fuel, 9.9, 10.1);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        // Once the booster is gone, cut or burned out, a skipped coast after it is behind the vessel.  The next solve starts at the
        // first stage that isn't done, as PSGSimulation's do, and would give a coast that is still there a second: the burning
        // stage would be cut for it, and relit.
        [Theory]
        [InlineData(BEFORE, true)]
        [InlineData(BEFORE, false)]
        [InlineData(AFTER, true)]
        [InlineData(AFTER, false)]
        [InlineData(DEDICATED, true)]
        [InlineData(DEDICATED, false)]
        public void SkippedCoastIsBehindTheVesselOnceTheBoosterIsGone(PlanEditor.CoastKind kind, bool cut)
        {
            AscentFlight flight;
            Solution solution;
            Leg booster = cut ? Cut(50) : Fixed(60);
            if (kind == DEDICATED)
            {
                // KSP stage 1 only drops the booster
                flight = new AscentFlight(2);
                flight.AddEngine(1, 0, -1, 30);
                flight.AddEngine(3, 2, 1, 60);
                // BURN:0 COAST_DEDICATED:1 BURN:2
                solution = Solve(flight.Plan(DEDICATED, 1), MET0, booster, Coast(0), Fixed(30));
            }
            else
            {
                flight = ThreeStages();
                // BURN:0 BURN:1 COAST_BEFORE:1 BURN:2 or BURN:0 BURN:1 COAST_AFTER:2 BURN:2
                solution = Solve(flight.Plan(kind, kind == BEFORE ? 1 : 2), MET0, booster, Coast(0), Fixed(40), Fixed(30));
            }

            flight.Engage(solution);
            flight.Run(65);
            Assert.Equal(PSGState.BURNING, flight.Machine.State);

            FlightPlan plan = flight.FlownPlan;
            int start = plan.Stages.FindLastIndex(s => !s.Done);
            Leg[] legs = plan.Stages.Take(start + 1).Reverse()
               .Select(s => s.StageType == StageType.BURN ? Fixed(s.FuelStats.DeltaTime) : Coast(1)).ToArray();
            Assert.True(flight.Machine.SetSolution(Solve(plan, flight.Met, start, legs)));

            flight.Fly();

            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
            NoCoast(flight);
            Assert.Equal(1, flight.Count(AscentEvents.COAST_SKIPPED));
            AtAbout(flight.Stagings[0].Met, flight.At(AscentEvents.COAST_SKIPPED), DT, flight.StatsPeriod + 2 * DT);
        }

        // a skipped coast is still ahead while the booster before it burns: a later solve that makes it long enough has it flown
        [Fact]
        public void SkippedCoastComesBackWhileTheBoosterBurns()
        {
            AscentFlight flight = ThreeStages();
            // BURN:0 BURN:1 COAST_BEFORE:1 BURN:2
            flight.Engage(Solve(flight.Plan(BEFORE, 1), MET0, Cut(50), Coast(0), Fixed(40), Fixed(30)));
            flight.Run(20);

            Solution solution = Solve(flight.FlownPlan, flight.Met, Cut(30), Coast(20), Fixed(40), Fixed(30));
            Assert.True(flight.Machine.SetSolution(solution));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            Assert.Equal(0, flight.Count(AscentEvents.COAST_SKIPPED));
            AtAbout(solution.EndTime(1), flight.At(AscentEvents.COAST_ENDED));
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        // The burn before a coast-during shrunk to nothing, with a coast that isn't: the coast starts as the booster before it
        // ends, and the coast's stage lights once, after it.
        [Fact]
        public void SkippedBurnBeforeACoast()
        {
            AscentFlight flight = ThreeStages();
            // BURN:0 BURN:1 COAST_DURING:1 BURN:1 BURN:2
            Solution solution = Solve(flight.Plan(DURING, 1), MET0, Fixed(60), Cut(0), Coast(20), Fixed(40), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 60, flight.EnteredAt(PSGState.COASTING));
            Assert.Equal(1, flight.Count(AscentEvents.COAST_STARTED));
            AtAbout(solution.EndTime(2), flight.At(AscentEvents.COAST_ENDED));
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        [Fact]
        public void BoosterRunningDryStartsTheCoastEarly()
        {
            AscentFlight flight = ThreeStages(45);
            // the stage stats see it empty at once
            flight.StatsPeriod = DT;
            Solution solution = Solve(flight.Plan(BEFORE, 1), MET0, Cut(50), Coast(30), Fixed(40), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            // the coast starts when the burn before it runs dry, 5 s before its planned start, and still ends on time
            AtAbout(MET0 + 45, flight.EnteredAt(PSGState.COASTING), 0, 2 * DT);
            AtAbout(solution.EndTime(1), flight.At(AscentEvents.COAST_ENDED));
            Assert.Equal(StagedBy.STAGE, flight.Stagings[0].By);
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        [Fact]
        public void BoosterOverburnIsNotStagedOffByTheCoast()
        {
            // the booster burns 40 s past its planned end, 10 s past the planned start of the coast before the last stage
            AscentFlight flight = ThreeStages(100);
            // BURN:0 COAST_BEFORE:0 BURN:1 BURN:2
            Solution solution = Solve(flight.Plan(BEFORE, 0), MET0, Fixed(60), Cut(30), Coast(20), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            // the coast waits for the booster to burn out (to under a m/s), and the burn before the coast, past its time, is cut
            // before it lights: the coast stages both off into its KSP stage
            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            AtAbout(MET0 + 100, flight.EnteredAt(PSGState.COASTING), 0, flight.StatsPeriod + 2 * DT);
            AtAbout(solution.EndTime(2), flight.At(AscentEvents.COAST_ENDED));
            Assert.InRange(flight.EngineOf(3).Fuel, 0, 1e-9);
            Assert.Equal(2, flight.Stagings.Count);
            Assert.All(flight.Stagings, s => Assert.Equal(StagedBy.STAGE, s.By));
            Assert.Equal(2, flight.Stagings[0].From);
            AtAbout(flight.EnteredAt(PSGState.COASTING), flight.Stagings[0].Met);
            Assert.Equal(1, flight.EngineOf(3).Burns);
            Assert.Equal(0, flight.EngineOf(2).Burns);
            Assert.Equal(1, flight.EngineOf(1).Burns);
        }

        /*
         * The burnout checks look at the stage the vessel is in.  After a booster below burns out, the vessel waits in the
         * booster's empty stage until autostaging drops it (its pre-delay, or the RCS settling the next stage's propellant), and
         * stage stats run in that wait show the current stage empty: that is not the end of the burn after it.
         */

        [Fact]
        public void BoosterBurnoutDoesNotStartACoastDuring()
        {
            // the booster burns out at its planned end, 30 s before the coast during the middle stage
            AscentFlight flight = ThreeStages(middle: 80);
            flight.AutostagePreDelay = 0.5;
            // BURN:0 BURN:1 COAST_DURING:1 BURN:1 BURN:2
            Solution solution = Solve(flight.Plan(DURING, 1), MET0, Fixed(60), Cut(30), Coast(20), Fixed(50), Fixed(30));
            flight.Engage(solution);

            flight.Fly();

            // the coast starts on time, after the burn before it
            AtAbout(solution.StartTime(2), flight.EnteredAt(PSGState.COASTING));
            Assert.All(flight.Engines, e => Assert.Equal(e.Id == 2 ? 2 : 1, e.Burns));
        }

        [Fact]
        public void BoosterBurnoutDoesNotSpendTheLastStage()
        {
            // the booster burns out at its planned end, and autostaging waits 1.5 s to light the last stage
            AscentFlight flight = TwoStages();
            flight.AutostagePreDelay = 1.5;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(40), Fixed(30)));

            flight.Fly();

            // the last stage lights, and burns out
            Assert.Equal(1, flight.EngineOf(1).Burns);
            AtAbout(MET0 + 71.5, flight.EnteredAt(PSGState.FINISHED), 0, flight.StatsPeriod + 3 * DT);
        }

        /*
         * Solutions and stage stats
         */

        [Fact]
        public void SolutionsSolvedInFlight()
        {
            AscentFlight flight = ThreeStages();
            Solution pad = Solve(flight.Plan(BEFORE, 1), MET0, Cut(50), Coast(30), Fixed(40), Fixed(30));
            flight.Engage(pad);

            Assert.True(flight.RunUntil(PSGState.COASTING));
            flight.Run(5);

            // solved in the coast: the rest of it, from the coast's flight plan stage (2), then the burns after it
            double now = flight.Met;
            Assert.True(flight.Machine.SetSolution(Solve(flight.FlownPlan, now, 2, Coast(pad.EndTime(1) - now), Fixed(40), Fixed(30))));

            Assert.True(flight.RunUntil(PSGState.BURNING));
            AtAbout(pad.EndTime(1), flight.Log.Last().Met);
            flight.Run(10);

            // solved after it: the burns from flight plan stage 1
            now = flight.Met;
            Assert.True(flight.Machine.SetSolution(Solve(flight.FlownPlan, now, 1, Fixed(pad.EndTime(2) - now), Fixed(30))));

            flight.Fly();

            Assert.Equal("PRELAUNCH BURNING COASTING BURNING FINISHED", flight.Sequence());
            Assert.Equal(1, flight.Count(AscentEvents.COAST_STARTED));
            Assert.Equal(1, flight.Count(AscentEvents.COAST_ENDED));
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        [Fact]
        public void StaleStatsAfterTheJettison()
        {
            AscentFlight flight = ThreeStages();
            // the stage stats show the booster for up to 5 s after it is gone
            flight.StatsPeriod = 5;
            flight.Engage(Solve(flight.Plan(), MET0, Cut(50), Fixed(40), Fixed(30)));

            flight.Fly();

            // JETTISON sees the booster's engine leave the vessel, and guidance moves on to the next stage without the stats
            Assert.Equal("PRELAUNCH BURNING JETTISON BURNING FINISHED", flight.Sequence());
            Assert.Single(flight.In(PSGState.JETTISON));
            Assert.Equal(StagedBy.IMMEDIATE, flight.Stagings[0].By);
            Assert.All(flight.Stagings.Skip(1), s => Assert.Equal(StagedBy.AUTOSTAGING, s.By));
            Assert.All(flight.Engines, e => Assert.Equal(1, e.Burns));
        }

        [Fact]
        public void StagedPastTheLastStageFinishes()
        {
            AscentFlight flight = ThreeStages();
            // the plan ends with the middle stage: BURN:1 BURN:2
            flight.Engage(Solve(flight.Plan(planned: 2), MET0, Fixed(60), Fixed(40)));

            Assert.True(flight.RunUntil(f => f.Met >= MET0 + 80));
            Assert.Equal(PSGState.BURNING, flight.Machine.State);

            // staged by hand: the last stage is gone from the stage stats at their next run
            double staged = flight.Met;
            flight.StageByHand();
            Assert.Equal(StagedBy.HAND, flight.Stagings.Last().By);

            Assert.True(flight.RunUntil(PSGState.FINISHED, 1));
            AtAbout(staged, flight.EnteredAt(PSGState.FINISHED), 0, flight.StatsPeriod + 2 * DT);
        }

        [Fact]
        public void BoosterOverburnCascadesIntoTheRcsTrim()
        {
            // a fixed booster (engine 2) that burns 15 s past its planned end, past the end of the last stage's planned 10 s burn
            var flight = new AscentFlight(1) { RcsThrust = 1, RCSGroup = true };
            flight.AddEngine(1, 0, -1, 100);
            flight.AddEngine(2, 1, 0, 75);
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(60), Cut(10)));

            flight.Fly();

            // the last stage is past the target as it starts: one tick from BURNING through TERMINAL to TERMINAL_RCS, which
            // still says terminal guidance started
            Assert.Equal("PRELAUNCH BURNING TERMINAL_RCS FINISHED", flight.Sequence());
            Assert.Equal(1, flight.Count(AscentEvents.TERMINAL_STARTED));
            Assert.Equal(1, flight.Count(AscentMessages.RCS_TRIM));
            AtAbout(MET0 + 75, flight.EnteredAt(PSGState.TERMINAL_RCS), 0, flight.StatsPeriod + 2 * DT);
        }

        /*
         * Auto-warp
         */

        private const AscentWarp NONE     = AscentWarp.NONE;
        private const AscentWarp REALTIME = AscentWarp.REALTIME;
        private const AscentWarp PHYSICS  = AscentWarp.PHYSICS;
        private const AscentWarp TO_UT    = AscentWarp.TO_UT;

        // every tick from MET from (included) to MET to (left out) asks for the warp, and there are some
        private static void AssertWarp(AscentFlight flight, AscentWarp warp, double from, double to)
        {
            Tick[] ticks = flight.Log.Where(t => t.Met >= from - 1e-6 && t.Met < to - 1e-6).ToArray();
            Assert.NotEmpty(ticks);
            Tick wrong = ticks.FirstOrDefault(t => t.Command.Warp != warp);
            Assert.True(ticks.All(t => t.Command.Warp == warp),
                $"{wrong.Command.Warp} at {wrong.Met - MET0:F2} in {wrong.State}, not {warp} from {from - MET0:F2} to {to - MET0:F2}");
        }

        private static double FirstWarp(AscentFlight flight, AscentWarp warp, double after = 0) =>
            flight.Log.Where(t => t.Met >= after && t.Command.Warp == warp).Select(t => t.Met).DefaultIfEmpty(double.NaN).First();

        // The rise and the pitchover are never warped, nor the first 5 s of the gravity turn, and guidance taking over is out of
        // time warp for 5 s, as the plan's thrust may turn there.
        [Fact]
        public void AutoWarpStartsInTheGravityTurn()
        {
            AscentFlight flight = OnThePad();
            flight.Autowarp = true;
            flight.Engage(PadSolution(flight.Plan()));

            flight.Run(1);
            flight.Grounded = false;
            flight.LiftedOff = true;
            Assert.True(flight.RunUntil(f => f.Stage == 1, 100));

            Assert.All(flight.Log.Where(t => t.State == PSGState.PRELAUNCH || t.State == PSGState.VERTICAL_ASCENT || t.State == PSGState.PITCHOVER),
                t => Assert.Equal(NONE, t.Command.Warp));

            double turn = flight.EnteredAt(PSGState.GRAVITY_TURN), guided = flight.EnteredAt(PSGState.BURNING), staged = flight.Stagings[0].Met;
            AssertWarp(flight, REALTIME, turn, turn + 5);
            AssertWarp(flight, PHYSICS, turn + 5, guided);
            AssertWarp(flight, REALTIME, guided, guided + 5);
            AssertWarp(flight, PHYSICS, guided + 5, staged - 5.5);
            AssertWarp(flight, REALTIME, staged - 4.5, staged + DT);
        }

        // Burns are flown in physics warp but for 5 s before they burn out, and 5 s after the staging and the spool-up
        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        public void AutoWarpDropsAroundTheStagings(double spool)
        {
            AscentFlight flight = ThreeStages();
            flight.Autowarp = true;
            flight.SpoolTime = spool;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(60), Fixed(40), Fixed(30)));

            flight.Fly();

            double first = flight.Stagings[0].Met, second = flight.Stagings[1].Met, end = flight.EnteredAt(PSGState.FINISHED);
            double settle = 5 + spool + 2 * DT;
            AssertWarp(flight, REALTIME, MET0, MET0 + 5 + spool - DT);
            AssertWarp(flight, PHYSICS, MET0 + settle, first - 5.5);
            AssertWarp(flight, REALTIME, first - 4.5, first + 5 + spool - DT);
            AssertWarp(flight, PHYSICS, first + settle + DT, second - 5.5);
            AssertWarp(flight, REALTIME, second - 4.5, second + 5 + spool - DT);
            AssertWarp(flight, PHYSICS, second + settle + DT, MET0 + 125 - DT);
            AssertWarp(flight, REALTIME, MET0 + 125, end);
        }

        // a booster 10 s short of the plan's burn is out by the stage stats first
        [Fact]
        public void AutoWarpDropsForABoosterAheadOfThePlan()
        {
            AscentFlight flight = ThreeStages(50);
            flight.Autowarp = true;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(60), Fixed(40), Fixed(30)));

            Assert.True(flight.RunUntil(f => f.Stage == 1, 100));

            AtAbout(MET0 + 50, flight.Stagings[0].Met, 0, 0.5);
            AssertWarp(flight, PHYSICS, MET0 + 6, MET0 + 44.5);
            AssertWarp(flight, REALTIME, MET0 + 45.5, flight.Stagings[0].Met + DT);
        }

        // guidance is on to the next burn as soon as the booster is out, but the booster is only dropped 8 s later
        [Fact]
        public void AutoWarpWaitsForALateStaging()
        {
            AscentFlight flight = ThreeStages();
            flight.Autowarp = true;
            flight.AutostagePreDelay = 8;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(60), Fixed(40), Fixed(30)));

            Assert.True(flight.RunUntil(f => f.Stage == 1, 100));
            flight.Run(10);

            double staged = flight.Stagings[0].Met;
            Assert.True(staged > MET0 + 67);
            AssertWarp(flight, REALTIME, MET0 + 55.5, staged + 5);
            AssertWarp(flight, PHYSICS, staged + 5.2, staged + 9);
        }

        // A fairing held through the start of the burn leaves the vessel a KSP stage short of the burn's own, and its jettison is
        // no staging to settle after.
        [Fact]
        public void AutoWarpGoesOnThroughAFairing()
        {
            var flight = new AscentFlight(4) { HoldFairings = true, Autowarp = true };
            flight.AddEngine(1, 0, -1, 30);
            flight.AddEngine(2, 3, 0, 60);
            flight.AddEngine(3, 4, 3, 40);
            flight.AddPart(100, 2, true);
            flight.AddPart(101, 1);
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(40), Fixed(60), Fixed(30)));

            Assert.True(flight.RunUntil(f => f.Stage == 3, 100));
            double staged = flight.Stagings[0].Met;
            flight.Run(20);
            Assert.Equal(3, flight.Stage);
            AssertWarp(flight, PHYSICS, staged + 5.2, staged + 20);

            flight.HoldFairings = false;
            Assert.True(flight.RunUntil(f => f.Stage == 2, 1));
            double fairing = flight.Stagings[1].Met;
            AssertWarp(flight, PHYSICS, staged + 5.2, fairing + DT);
            flight.Run(0.4);
            AssertWarp(flight, PHYSICS, staged + 5.2, fairing + 0.4);

            // the part under it is no fairing
            Assert.True(flight.RunUntil(f => f.Stage == 1, 2));
            double other = flight.Stagings[2].Met;
            flight.Run(6);
            AssertWarp(flight, REALTIME, other + DT, other + 5);
            AssertWarp(flight, PHYSICS, other + 5.2, other + 6);
        }

        [Fact]
        public void AutoWarpDropsForTheJettison()
        {
            AscentFlight flight = ThreeStages();
            flight.Autowarp = true;
            flight.RefuseStagingUntil = MET0 + 52;
            flight.Engage(Solve(flight.Plan(), MET0, Cut(50), Fixed(40), Fixed(30)));

            Assert.True(flight.RunUntil(f => f.Stage == 1, 100));
            flight.Run(7);

            AssertWarp(flight, PHYSICS, MET0 + 5.1, MET0 + 45 - DT);
            AssertWarp(flight, REALTIME, MET0 + 45, MET0 + 57);
            AssertWarp(flight, PHYSICS, MET0 + 57.2, MET0 + 58);
        }

        // terminal guidance starts 10 s before the cut, but only its last 5 s are out of time warp
        [Fact]
        public void AutoWarpDropsBeforeTheTerminalCut()
        {
            AscentFlight flight = OneStage();
            flight.Autowarp = true;
            flight.Engage(Solve(flight.Plan(), MET0, Cut(60)));

            flight.Fly();

            AtAbout(MET0 + 50, flight.EnteredAt(PSGState.TERMINAL), DT);
            AssertWarp(flight, PHYSICS, MET0 + 5.1, MET0 + 55 - DT);
            AssertWarp(flight, REALTIME, MET0 + 55, flight.EnteredAt(PSGState.FINISHED));
        }

        // a vessel well ahead of the plan meets the target straight out of physics warp: the ascent drops it as it ends
        [Fact]
        public void AutoWarpEndsWithTheAscent()
        {
            AscentFlight flight = OneStage();
            flight.Autowarp = true;
            flight.TrajectoryRate = 1.3;
            flight.Engage(Solve(flight.Plan(), MET0, Cut(60)));

            flight.Fly();

            Tick[] last = flight.Log.Skip(flight.Log.Count - 2).ToArray();
            Assert.Equal(PHYSICS, last[0].Command.Warp);
            Assert.Equal(PSGState.FINISHED, last[1].State);
            Assert.Equal(REALTIME, last[1].Command.Warp);
            Assert.False(flight.Machine.Warping);
        }

        // Switched off, it drops the warp it started, once, and leaves the player's alone from then on
        [Fact]
        public void AutoWarpSwitchedOffDropsItsWarpOnce()
        {
            AscentFlight flight = ThreeStages();
            flight.Autowarp = true;
            flight.Engage(Solve(flight.Plan(), MET0, Fixed(60), Fixed(40), Fixed(30)));

            flight.Run(20);
            Assert.True(flight.Machine.Warping);
            flight.Autowarp = false;
            flight.Run(60);

            AssertWarp(flight, PHYSICS, MET0 + 5.1, MET0 + 20);
            AssertWarp(flight, REALTIME, MET0 + 20, MET0 + 20 + DT);
            AssertWarp(flight, NONE, MET0 + 20 + DT, MET0 + 80);
            Assert.False(flight.Machine.Warping);
        }

        // the planet's rotation in the coasts, some 500 m/s at the top of the atmosphere, so that the wind isn't along the orbit
        private static readonly V3 _spin = new V3(0, 0, 7e-5);

        // the first tick of a coast is still in the burn's KSP stage: it is staged off on it, and settles from the next one
        private const double SETTLED = 5 + 2 * DT;

        // the first stage is cut after 20 s and coasts in the second's KSP stage, with 1 kN of RCS (ULLAGE_LEAD)
        private static AscentFlight CoastFlight(double coast, out double start, out double end, Action<AscentFlight>? setup = null)
        {
            AscentFlight flight = ThreeStages();
            flight.Autowarp = true;
            flight.RcsThrust = 1;
            setup?.Invoke(flight);
            Solution solution = SolveRotating(flight.Plan(BEFORE, 1), MET0, _spin, Cut(20), Coast(coast), Fixed(40), Fixed(30));
            start = solution.StartTime(1);
            end = solution.EndTime(1);
            flight.Engage(solution);
            Assert.True(flight.RunUntil(PSGState.COASTING, 100));
            return flight;
        }

        // Above the atmosphere the coast is warped on rails to 5 s before the ullage (or the spin-up), 5 s after it starts,
        // pointed as the next burn lights
        [Theory]
        [InlineData(-1, 2)]
        [InlineData(1, 5)]
        public void AVacuumCoastIsWarpedToItsUllage(int spinupStage, double lead)
        {
            AscentFlight flight = CoastFlight(100, out double start, out double end, f => f.SpinupStage = spinupStage);
            Solution solution = flight.Machine.Solution!;
            Assert.True(flight.RunUntil(PSGState.BURNING, 200));
            flight.Run(7);

            double to = end - lead - 5;
            AssertWarp(flight, REALTIME, start - 5, start + 5);
            AssertWarp(flight, TO_UT, start + SETTLED, to);
            AssertWarp(flight, REALTIME, to, end + 5);
            AssertWarp(flight, PHYSICS, end + 5.2, end + 7);

            double ut = flight.Time - flight.Met + to;
            Assert.All(flight.Log.Where(t => t.Command.Warp == TO_UT), t => t.Command.WarpUT.ShouldEqual(ut, 1e-6));
            V3 burn = solution.InertialGuidance(2, end, 0).Item1;
            Assert.All(flight.In(PSGState.COASTING), t => t.Command.Direction.ShouldEqual(burn, 1e-12));
        }

        // The ullage lasts as long as the RCS takes to give the coasting vessel the push the next burn's engines need, and a second
        // more, and the coast is warped to 5 s before it.  There is none with the switch off, engines that need none (no RealFuels),
        // or no RCS.
        [Theory]
        [InlineData(1, 1, 1, true, 2)]
        [InlineData(0.25, 0.1, 2, true, 6)]
        [InlineData(0.25, 0.01, 1, true, 26)]
        [InlineData(1, 1, 1, false, 0)]
        [InlineData(0, 1, 1, true, 0)]
        [InlineData(1, 0, 1, true, 0)]
        public void TheUllageLastsAsLongAsTheRcsNeeds(double push, double thrust, double mass, bool on, double lead)
        {
            AscentFlight flight = CoastFlight(100, out double start, out double end, f =>
            {
                f.UllageDeltaV = push;
                f.RcsThrust = thrust;
                f.StageMass = s => mass;
                f.RCSUllage = on;
            });
            Assert.True(flight.RunUntil(PSGState.BURNING, 200));

            AssertUllage(flight, end, lead);
            AssertWarp(flight, TO_UT, start + SETTLED, end - lead - 5);
            AssertWarp(flight, REALTIME, end - lead - 5, end);
        }

        // the RCS pushes for the last seconds of the coast, and only then
        private static void AssertUllage(AscentFlight flight, double end, double lead)
        {
            Assert.All(flight.In(PSGState.COASTING), t =>
                Assert.Equal(end - t.Met < lead - 1e-6 ? AscentThrottle.RCS_FORWARD : AscentThrottle.OFF, t.Command.Throttle));
            Assert.Equal(lead > 0, flight.In(PSGState.COASTING).Any(t => t.Command.Throttle == AscentThrottle.RCS_FORWARD));
        }

        // A dedicated coast, and one that carries the burn before it, still have what is dropped before the next burn: its mass
        // (4 t with it, 1 t without) and its thrusters (2 kN, and none without it) are what settles the next burn's propellant
        [Theory]
        [InlineData(DEDICATED)]
        [InlineData(AFTER)]
        public void TheUllageIsThatOfTheCoastingVessel(PlanEditor.CoastKind kind)
        {
            AscentFlight flight;
            if (kind == AFTER)
            {
                flight = TwoStages();
            }
            else
            {
                flight = new AscentFlight(2);
                flight.AddEngine(1, 0, -1, 30);
                flight.AddEngine(3, 2, 1, 60);
            }

            flight.RcsThrust = 2;
            flight.StageMass = s => s == 0 ? 1 : s == 1 ? 4 : 50;
            flight.StageRcs = s => s == 1 ? 2 : 0;
            // BURN:0 then COAST_DEDICATED:1 BURN:2 or COAST_AFTER:1 BURN:1
            Solution solution = Solve(flight.Plan(kind, 1), MET0, Cut(30), Coast(20), Fixed(30));
            flight.Engage(solution);
            flight.Fly();

            AssertUllage(flight, solution.EndTime(1), 3);
        }

        // the cut booster is still on for the first 5 s of the coast: its mass isn't the coast's
        [Fact]
        public void ABoosterNotStagedOffYetDoesNotStretchTheUllage()
        {
            AscentFlight flight = CoastFlight(20, out double start, out double end, f =>
            {
                f.AutostagePreDelay = 5;
                f.StageMass = s => s == 2 ? 100 : 1;
            });
            Assert.True(flight.RunUntil(PSGState.BURNING, 100));

            AtAbout(start + 5, flight.Stagings[0].Met, 0, 2 * DT);
            AssertUllage(flight, end, ULLAGE_LEAD);
        }

        // From 5 s before it starts the ullage is what it was planned to be: stage stats that fail, or that change as the RCS burns,
        // neither stop it nor start the warp again.  A failed run before that changes nothing either.
        [Theory]
        [InlineData(true, 0.1)]
        [InlineData(false, 100)]
        [InlineData(false, 0)]
        public void TheUllageGoesOnWhateverTheStatsSay(bool fail, double rcs)
        {
            // 11 s of it
            AscentFlight flight = CoastFlight(100, out double start, out double end, f => f.StageRcs = s => 0.1);

            flight.RunUntil(f => f.Met >= start + 30, 100);
            flight.StatsFail = true;
            flight.Run(1);
            flight.StatsFail = false;

            flight.RunUntil(f => f.Met >= end - 14, 100);
            flight.StatsFail = fail;
            flight.StageRcs = s => rcs;
            Assert.True(flight.RunUntil(PSGState.BURNING, 100));

            AssertUllage(flight, end, 11);
            AssertWarp(flight, TO_UT, start + SETTLED, end - 16);
            AssertWarp(flight, REALTIME, end - 16, end);
            double ut = flight.Time - flight.Met + end - 16;
            Assert.All(flight.Log.Where(t => t.Command.Warp == TO_UT), t => t.Command.WarpUT.ShouldEqual(ut, 1e-6));
        }

        // the warp on rails waits for the vessel to point the right way and stop turning, and points it again when it has drifted
        // more than 10° off
        [Fact]
        public void TheRailsWaitForTheAttitude()
        {
            AscentFlight flight = CoastFlight(400, out double start, out _);
            V3 burn = flight.Axis;

            // 90° off, at 1° a second
            flight.Axis = V3.Cross(burn, V3.northpole).normalized;
            flight.SlewRate = Deg2Rad(1);
            flight.Run(100);
            double warp = FirstWarp(flight, TO_UT, start);
            AtAbout(start + 90, warp, 0.1, 0.1);
            AssertWarp(flight, REALTIME, start, warp);
            AssertWarp(flight, TO_UT, warp, start + 100);

            // 5° off it goes on
            V3 side = V3.Cross(burn, V3.northpole).normalized;
            flight.SlewRate = 0;
            flight.Axis = V3.Slerp(burn, side, 5.0 / 90);
            double drift = flight.Met;
            flight.Run(1);
            AssertWarp(flight, TO_UT, drift, drift + 1);

            // 20° off it stops, until it is pointed again
            flight.SlewRate = Deg2Rad(1);
            flight.Axis = V3.Slerp(burn, side, 20.0 / 90);
            double off = flight.Met;
            flight.Run(25);
            double again = FirstWarp(flight, TO_UT, off);
            AtAbout(off + 20, again, 0.1, 0.1);
            AssertWarp(flight, REALTIME, off, again);
        }

        // the warp on rails waits for the optimizer to solve the coast, for 30 s at most
        [Theory]
        [InlineData(12, 12)]
        [InlineData(1000, 30)]
        public void TheRailsWaitForTheSolve(double solved, double warped)
        {
            AscentFlight flight = CoastFlight(200, out double start, out _, f => f.CoastSolved = false);
            flight.RunUntil(f => f.Met >= start + solved - 1e-6, 100);
            flight.CoastSolved = true;
            flight.Run(1);

            AssertWarp(flight, REALTIME, start, start + warped);
            AtAbout(start + warped, FirstWarp(flight, TO_UT, start), 0, 2 * DT);
        }

        // the burn before the coast is cut and only staged off 20 s into it
        [Fact]
        public void TheCoastIsNotWarpedBeforeItsStaging()
        {
            AscentFlight flight = CoastFlight(200, out double start, out _, f => f.AutostagePreDelay = 20);
            flight.Run(30);

            double staged = flight.Stagings[0].Met;
            AtAbout(start + 20, staged, 0, 2 * DT);
            AssertWarp(flight, REALTIME, start, staged + 5);
            AssertWarp(flight, TO_UT, staged + 5.2, start + 30);
        }

        // the top of the atmosphere the coasts below fly in and out of
        private const double TOP = 7.0e6;

        // the direction of the velocity relative to the surface, this long into the coast
        private static V3 Wind(AscentFlight flight, double r0, double up, double across, double seconds)
        {
            (V3 r, V3 v) = MechJebLib.TwoBody.Shepperd.Solve(flight.Machine.Solution!.Mu, seconds, new V3(r0, 0, 0), new V3(up, across, 0));
            return (v - V3.Cross(_spin, r)).normalized;
        }

        // Wholly in the atmosphere the coast is flown at zero angle of attack in physics warp, then turned to the burn 5 s before
        // the ullage
        [Fact]
        public void AnAtmosphericCoastIsFlownIntoTheWind()
        {
            AscentFlight flight = CoastFlight(100, out double start, out double end, f =>
            {
                f.AtmosphereRadius = TOP + 1e6;
                f.CoastOrbit = (new V3(TOP, 0, 0), new V3(100, 6000, 0));
            });
            Assert.True(flight.RunUntil(f => f.Met >= end - 1, 200));

            double lead = end - ULLAGE_LEAD - 5;
            AssertWarp(flight, REALTIME, start, start + 5);
            AssertWarp(flight, PHYSICS, start + SETTLED, lead);
            AssertWarp(flight, REALTIME, lead, end - 1);

            V3 burn = flight.Machine.Solution!.InertialGuidance(2, end, 0).Item1;
            foreach (Tick t in flight.In(PSGState.COASTING).Where(t => t.Met > start))
                t.Command.Direction.ShouldEqual(t.Met >= lead - 1e-6 ? burn : Wind(flight, TOP, 100, 6000, t.Met - start), 1e-9);
        }

        // Out of the atmosphere, back into it, and a burn there: into the wind in physics warp to the way out, on rails pointed
        // into the wind at the way in, to 5 s before it, then into the wind as it is until 5 s before the ullage
        [Fact]
        public void ACoastOutAndBackIntoTheAtmosphere()
        {
            const double R0 = TOP - 2e4, UP = 900, ACROSS = 6800;
            AscentFlight flight = CoastFlight(1200, out double start, out double end, f =>
            {
                f.AtmosphereRadius = TOP;
                f.CoastOrbit = (new V3(R0, 0, 0), new V3(UP, ACROSS, 0));
            });
            Assert.True(flight.RunUntil(f => f.Met >= end - 1, 2000));

            double mu = flight.Machine.Solution!.Mu;
            var r0 = new V3(R0, 0, 0);
            var v0 = new V3(UP, ACROSS, 0);
            double Radius(double met) => MechJebLib.TwoBody.Shepperd.Solve(mu, met - start, r0, v0).rf.magnitude;
            double way = flight.In(PSGState.COASTING).First(t => Radius(t.Met) > TOP).Met;
            double entry = flight.In(PSGState.COASTING).First(t => t.Met > way && Radius(t.Met) <= TOP).Met;
            double lead = end - ULLAGE_LEAD - 5;
            Assert.True(way > start + 10 && entry > way + 100 && lead > entry + 100, $"{way - start} {entry - start} {lead - start}");

            AssertWarp(flight, PHYSICS, start + SETTLED, way);
            AssertWarp(flight, REALTIME, way, way + DT);
            AssertWarp(flight, TO_UT, way + 2 * DT, entry - 5 - DT);
            AssertWarp(flight, PHYSICS, entry - 5, lead);
            AssertWarp(flight, REALTIME, lead, end - 1);

            V3 wayIn = Wind(flight, R0, UP, ACROSS, entry - start);
            foreach (Tick t in flight.Log.Where(t => t.Met > way + DT && t.Met < entry - 5 - DT))
            {
                t.Command.Direction.ShouldEqual(wayIn, 1e-4);
                t.Command.WarpUT.ShouldEqual(flight.Time - flight.Met + entry - 5, DT + 1e-3);
            }

            foreach (Tick t in flight.Log.Where(t => (t.Met > start && t.Met < way) || (t.Met > entry && t.Met < lead - DT)))
                t.Command.Direction.ShouldEqual(Wind(flight, R0, UP, ACROSS, t.Met - start), 1e-9);
        }

        // out of the atmosphere for good, as far as the coast goes: once out, it is pointed at the burn and warped to it
        [Fact]
        public void ACoastOutOfTheAtmosphereIsWarpedToTheBurn()
        {
            AscentFlight flight = CoastFlight(300, out double start, out double end, f =>
            {
                f.AtmosphereRadius = TOP;
                f.CoastOrbit = (new V3(TOP - 1e4, 0, 0), new V3(500, 7600, 0));
            });
            Assert.False(flight.Machine.CoastPointsAtBurn);
            Assert.True(flight.RunUntil(f => f.Machine.CoastPointsAtBurn, 100));
            double way = flight.Log.Last().Met;
            AssertWarp(flight, PHYSICS, start + SETTLED, way);
            Assert.True(flight.StateNow().r.magnitude > TOP);

            double lead = end - ULLAGE_LEAD - 5;
            Assert.True(flight.RunUntil(f => f.Met >= end - 1, 400));
            AssertWarp(flight, TO_UT, way + 2 * DT, lead);
            V3 burn = flight.Machine.Solution!.InertialGuidance(2, end, 0).Item1;
            Assert.All(flight.Log.Where(t => t.Met >= way), t => t.Command.Direction.ShouldEqual(burn, 1e-12));
        }

        // without Auto-warp the coast is pointed the same way, and only its end is taken out of the player's time warp
        [Fact]
        public void ACoastPointsTheSameWayWithoutAutoWarp()
        {
            AscentFlight flight = CoastFlight(100, out double start, out double end, f =>
            {
                f.Autowarp = false;
                f.AtmosphereRadius = TOP + 1e6;
                f.CoastOrbit = (new V3(TOP, 0, 0), new V3(100, 6000, 0));
            });
            Assert.True(flight.RunUntil(f => f.Met >= end - 1, 200));

            double lead = end - ULLAGE_LEAD - 5;
            AssertWarp(flight, NONE, start, lead);
            AssertWarp(flight, REALTIME, lead, end - 1);
            foreach (Tick t in flight.In(PSGState.COASTING).Where(t => t.Met > start && t.Met < lead - DT))
                t.Command.Direction.ShouldEqual(Wind(flight, TOP, 100, 6000, t.Met - start), 1e-9);
        }
    }
}
