/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PlaneSim
{
    public class RolloutTests
    {
        private const double MASS    = 10;
        private const double GRAVITY = 9.81;

        /// <summary>For a plane without any drag.</summary>
        private static GlideTable TableWithoutDrag()
        {
            const double SPEED_OF_SOUND = 340;

            var table = new GlideTable();
            for (int row = 0; row < GlideTable.HEIGHTS; row++)
                table.SetAir(row, AirState.REFERENCE_DENSITY, SPEED_OF_SOUND);
            table.StartToPrepare(MASS, GRAVITY);
            return table;
        }

        /// <summary>For a plane with the same drag at all angles, and that of its airbrakes, over the dynamic pressure [m²].</summary>
        private static GlideTable TableWithDrag(double drag, double airbrakes)
        {
            const double LIFT_SLOPE = 100;

            GlideTable table = TableWithoutDrag();
            for (int row = 0; row < GlideTable.MachCount; row++)
            {
                for (int angle = 0; angle < GlideTable.ANGLES; angle++)
                    table.SetLoads(row, angle, LIFT_SLOPE * GlideTable.AngleOfAttack(angle), drag);
                table.SetBrakeDrag(row, airbrakes);
            }

            return table;
        }

        private static double LengthWithoutDrag(double speed, double slope, in Undercarriage wheels) =>
            Rollout.LengthToStop(speed, 0, slope, TableWithoutDrag(), wheels);

        /// <summary>With brakes that can slow the plane down this hard [m/s²].</summary>
        private static double LengthToStop(double speed, double braking)
        {
            var wheels = new Undercarriage { MainBrakingForce = 0.8 * MASS * braking, NoseBrakingForce = 0.2 * MASS * braking };
            return LengthWithoutDrag(speed, 0, wheels);
        }

        [Fact]
        public void NeverStopsWithoutBrakes()
        {
            Assert.Equal(double.PositiveInfinity, LengthToStop(50, 0));
        }

        /// <summary>Slow enough for the full brakes, the deceleration is the same all the way.</summary>
        [Fact]
        public void BrakesEvenlyWhenSlow()
        {
            const double SPEED         = 50;
            const double BRAKING       = 3;
            const double BEFORE_BRAKES = SPEED * Rollout.TIME_TO_BRAKE;
            const double WITH_BRAKES   = SPEED * SPEED / (2 * Rollout.SHARE_OF_BRAKES * BRAKING);

            Assert.Equal(BEFORE_BRAKES + WITH_BRAKES, LengthToStop(SPEED, BRAKING), 6);
        }

        /// <summary>A fast plane may brake only gently at first, and harder as it slows down.</summary>
        [Fact]
        public void BrakesHarderAsItSlowsDown()
        {
            const double FAST    = 140;
            const double SLOWER  = 100;
            const double BRAKING = 5;
            var wheels = new Undercarriage { MainBrakingForce = MASS * BRAKING };
            double brakingWhenFast = Rollout.SHARE_OF_BRAKES * Rollout.HardestBraking(FAST, MASS, GRAVITY, wheels);
            double gentlyToTheEnd = FAST * Rollout.TIME_TO_BRAKE + FAST * FAST / (2 * brakingWhenFast);
            double gentlyToSlower = (FAST - SLOWER) * Rollout.TIME_TO_BRAKE + (FAST * FAST - SLOWER * SLOWER) / (2 * brakingWhenFast);

            double length = LengthWithoutDrag(FAST, 0, wheels);

            Assert.True(length < 0.8 * gentlyToTheEnd);
            Assert.Equal(gentlyToSlower, length - LengthWithoutDrag(SLOWER, 0, wheels), 6);
        }

        [Fact]
        public void StopsEarlierWithDrag()
        {
            const double FAST      = 120;
            const double DRAG      = 2;
            const double AIRBRAKES = 1;
            var wheels = new Undercarriage { MainBrakingForce = 3 * MASS };

            double without = LengthWithoutDrag(FAST, 0, wheels);
            double withDrag = Rollout.LengthToStop(FAST, 0, 0, TableWithDrag(DRAG, 0), wheels);
            double withAirbrakes = Rollout.LengthToStop(FAST, 0, 0, TableWithDrag(DRAG, AIRBRAKES), wheels);

            Assert.InRange(withDrag, 0.5 * without, 0.9 * without);
            Assert.InRange(withAirbrakes, 0.5 * withDrag, 0.98 * withDrag);
        }

        /// <summary>
        ///     While the drag alone gives the wanted deceleration, weak brakes have to come on too: they can't make up for it once the
        ///     plane is slow and the drag gone.
        /// </summary>
        [Fact]
        public void WeakBrakesComeOnBeforeTheDragIsGone()
        {
            const double FAST              = 100;
            const double DRAG_WHEN_FAST    = 4;
            const double BRAKING           = 1;
            const double STEP              = 0.02;
            const double OVER_THE_SHORTEST = 1.05;

            var wheels = new Undercarriage { MainBrakingForce = BRAKING * MASS };
            double pressure = 0.5 * AirState.REFERENCE_DENSITY * FAST * FAST / 1000;
            double dragWithoutGear = DRAG_WHEN_FAST * MASS / (pressure * (1 + TouchdownPredictor.GEAR_DRAG));
            GlideTable table = TableWithDrag(dragWithoutGear, 0);
            double margin = TouchdownPrediction.StopMargin(FAST);
            double runway = OVER_THE_SHORTEST * Rollout.LengthWithBrakes(FAST, 0, 0, table, wheels) + margin;

            var rollout = new Rollout();
            var targets = new GuidanceTargets();
            var configuration = new PlaneConfiguration();
            double speed = FAST;
            double along = 0;
            while (!rollout.HasStopped && along < 2 * runway)
            {
                var state = new PlaneState
                {
                    Mass             = MASS,
                    Gravity          = GRAVITY,
                    Density          = AirState.REFERENCE_DENSITY,
                    Velocity         = new V3(speed, 0, 0),
                    Step             = STEP,
                    NoseWheelTouches = true
                };
                double shortestStop = Rollout.LengthWithBrakes(speed, 0, 0, table, wheels);
                rollout.Update(state, runway - along, shortestStop, wheels, ref targets, ref configuration);

                double drag = DRAG_WHEN_FAST * speed * speed / (FAST * FAST);
                double brakes = configuration.WheelBrakes * BRAKING;
                speed -= (drag + brakes) * STEP;
                along += speed * STEP;
            }

            Assert.InRange(along, 0, runway - margin);
        }

        /// <summary>A plane that stands level and rolls, with its nose where the test puts it.</summary>
        private sealed class RollingPlane
        {
            private const double SPEED = 70;
            private const double STEP  = 0.02;

            private readonly Rollout _rollout = new Rollout();

            private Undercarriage      _wheels        = new Undercarriage { MainBrakingForce = 3 * MASS };
            private GuidanceTargets    _targets       = new GuidanceTargets();
            private PlaneConfiguration _configuration = new PlaneConfiguration();

            /// <summary>[deg]</summary>
            private double _noseUp;

            public bool MainWheelsTouch = true;
            public bool NoseWheelTouches;

            /// <summary>How much the runway rises for each metre along it.</summary>
            public double Slope;

            /// <param name="noseUp">[deg]</param>
            /// <param name="standsNoseUp">[deg]</param>
            public RollingPlane(double noseUp, double standsNoseUp = 0)
            {
                _noseUp               = noseUp;
                _wheels.StandingAngle = Deg2Rad(standsNoseUp);
            }

            public bool Brakes          => _configuration.WheelBrakes > 0;
            public bool NoseRests       => _targets.NoseRests;
            public bool NoseGoesFarDown => _targets.PitchAngle < Deg2Rad(-10);

            /// <summary>Rolls while the nose turns up or down to an angle.</summary>
            /// <param name="noseUp">[deg]</param>
            /// <param name="time">[s]</param>
            public void TurnTo(double noseUp, double time)
            {
                double from = _noseUp;
                for (double done = STEP; done <= time; done += STEP)
                {
                    _noseUp = Lerp(from, noseUp, done / time);
                    Roll();
                }
            }

            public void Wait(double time) => TurnTo(_noseUp, time);

            private void Roll()
            {
                var state = new PlaneState
                {
                    Mass             = MASS,
                    Gravity          = GRAVITY,
                    Density          = AirState.REFERENCE_DENSITY,
                    Velocity         = new V3(SPEED, 0, -SPEED * Slope),
                    Attitude         = Q3.AngleAxis(Deg2Rad(_noseUp), V3.right),
                    Step             = STEP,
                    WheelsTouch      = MainWheelsTouch || NoseWheelTouches,
                    NoseWheelTouches = NoseWheelTouches
                };
                _rollout.Update(state, 0, double.PositiveInfinity, _wheels, ref _targets, ref _configuration);
            }
        }

        /// <summary>A bump lifts the nose, and it takes longer than <see cref="Rollout.NOSE_STOPS_TIME" /> to be as low as before.</summary>
        [Fact]
        public void DoesNotBrakeAfterABumpWithTheNoseHigh()
        {
            var plane = new RollingPlane(9);
            plane.TurnTo(8, 0.5);
            plane.TurnTo(11, 0.5);
            plane.TurnTo(2.5, 4.25);
            Assert.False(plane.Brakes);

            plane.TurnTo(0, 1.25);
            plane.Wait(Rollout.NOSE_STOPS_TIME + 0.1);
            Assert.True(plane.Brakes);
        }

        [Fact]
        public void WaitsWithTheBrakesWhileTheAirHoldsTheNoseUp()
        {
            var plane = new RollingPlane(8);
            plane.Wait(5);
            Assert.False(plane.Brakes);

            plane.TurnTo(0, 4);
            plane.NoseWheelTouches = true;
            plane.Wait(0.1);
            Assert.True(plane.Brakes);
        }

        /// <summary>The runway rises, and the nose rests at the same angle over it.</summary>
        [Fact]
        public void BrakesUphillWithABrokenNoseWheel()
        {
            var plane = new RollingPlane(5) { Slope = 0.05 };
            plane.TurnTo(Rad2Deg(0.05), 1);
            plane.Wait(Rollout.NOSE_STOPS_TIME + 0.1);
            Assert.True(plane.Brakes);
        }

        [Fact]
        public void TheNoseNoLongerRestsWhenItComesLower()
        {
            var plane = new RollingPlane(1);
            plane.Wait(Rollout.NOSE_STOPS_TIME + 0.1);
            Assert.True(plane.NoseRests);

            plane.TurnTo(0, 0.5);
            Assert.False(plane.NoseRests);
        }

        /// <summary>With a broken nose wheel the brakes press the nose a little farther into the ground.</summary>
        [Fact]
        public void TheBrakesMayPressARestingNoseDown()
        {
            var plane = new RollingPlane(0.5);
            plane.Wait(Rollout.NOSE_STOPS_TIME + 0.1);
            Assert.True(plane.NoseRests);

            for (int i = 0; i < 3; i++)
            {
                plane.TurnTo(0.3, 0.2);
                Assert.True(plane.NoseRests);
                plane.TurnTo(0.5, 0.2);
                Assert.True(plane.NoseRests);
            }
        }

        /// <summary>The time in the air doesn't count, and the nose is let down only on the ground.</summary>
        [Fact]
        public void AHopStartsTheWaitForTheNoseAnew()
        {
            var plane = new RollingPlane(0.1);
            plane.Wait(Rollout.NOSE_STOPS_TIME - 0.3);
            Assert.True(plane.NoseGoesFarDown);

            plane.MainWheelsTouch = false;
            plane.Wait(0.5);
            Assert.False(plane.NoseGoesFarDown);

            plane.MainWheelsTouch = true;
            plane.Wait(Rollout.NOSE_STOPS_TIME - 0.3);
            Assert.False(plane.Brakes);
            plane.Wait(0.5);
            Assert.True(plane.Brakes);
        }

        /// <summary>A target of 0 would lift a nose wheel that stands a little below level off the ground.</summary>
        [Fact]
        public void TheElevatorLeavesTheNoseWheelOnTheGround()
        {
            var plane = new RollingPlane(-0.5, -0.5) { NoseWheelTouches = true };
            plane.Wait(0.1);
            Assert.True(plane.NoseGoesFarDown);
        }

        /// <summary>The wheels ahead of the centre of mass count as nose wheels, and nothing keeps the propeller off the ground.</summary>
        [Fact]
        public void KeepsTheNoseUpOnATailWheel()
        {
            var plane = new RollingPlane(-0.5, 10) { NoseWheelTouches = true };
            plane.Wait(0.1);
            Assert.False(plane.NoseGoesFarDown);
        }

        [Fact]
        public void StopsEarlierUphill()
        {
            const double SPEED = 50;
            const double SLOPE = 0.02;
            var wheels = new Undercarriage { MainBrakingForce = 3 * MASS };

            double uphill = LengthWithoutDrag(SPEED, SLOPE, wheels);
            double level = LengthWithoutDrag(SPEED, 0, wheels);
            double downhill = LengthWithoutDrag(SPEED, -SLOPE, wheels);

            Assert.True(uphill < level);
            Assert.True(level < downhill);
        }

        /// <summary>Brakes weaker than the pull of the slope don't stop it.</summary>
        [Fact]
        public void NeverStopsOnTooSteepASlope()
        {
            const double STEEP = -0.1;
            var wheels = new Undercarriage { MainBrakingForce = 0.5 * MASS };
            Assert.Equal(double.PositiveInfinity, LengthWithoutDrag(50, STEEP, wheels));
        }

        /// <summary>The brakes of the nose wheels don't carry the main ones' share: without them a fast plane brakes less.</summary>
        [Fact]
        public void BrakesFastOnlyWithTheWeightOnItsBrakedWheels()
        {
            const double FAST  = 120;
            const double FORCE = 100;
            var onMain = new Undercarriage { MainBrakingForce = FORCE };
            var onBoth = new Undercarriage { MainBrakingForce = FORCE, NoseBrakingForce = FORCE };

            Assert.Equal(0.2 * 0.8 * GRAVITY, Rollout.HardestBraking(FAST, MASS, GRAVITY, onMain), 6);
            Assert.Equal(0.2 * 0.95 * GRAVITY, Rollout.HardestBraking(FAST, MASS, GRAVITY, onBoth), 6);
        }
    }
}
