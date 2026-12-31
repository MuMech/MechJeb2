/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Checks of the simulator itself, before any autopilot flies in it.</summary>
    public class PlaneSimulatorTests
    {
        /// <summary>Plane, stall speed, best glide ratio, least stable pitch pole, roll and pitch slope at 1.5 times the stall speed.</summary>
        /// <remarks>Computed by the Python prototype of the design, written separately.</remarks>
        [PlaneTheory]
        [InlineData("prop", 37, 5.1, -1.6, 14.0, 8.4)]
        [InlineData("airliner", 67, 7.1, -1.1, 7.6, 0.64)]
        [InlineData("fighter", 37, 5.7, 0.9, 6.1, 1.6)]
        [InlineData("fighter, too unstable", 69, 3.8, 3.6, 13.0, 2.7)]
        [InlineData("orbiter", 45, 3.5, -0.5, 4.2, 0.76)]
        [InlineData("glider", 28, 10.5, -1.5, 5.2, 5.1)]
        [InlineData("tailless", 59, 4.5, -0.7, 6.4, 4.7)]
        [InlineData("weak controls", 62, 6.3, -0.7, 0.6, 0.20)]
        [InlineData("one elevon pair reversed", 35, 4.1, -0.6, 0.7, 1.2)]
        [InlineData("wheel heavy", 33, 5.2, -0.6, 0.4, 0.9)]
        public void PlanesMatchThePrototype(string name, double stallSpeed, double glideRatio, double pole, double rollSlope, double pitchSlope)
        {
            Plane plane = Fleet.All().Single(p => p.Name == name);
            var analysis = new PlaneAnalysis(plane, new StockAerodynamics(plane));
            double stall = analysis.StallSpeed();
            double speed = 1.5 * stall;

            AssertNear(stallSpeed, stall, 0.05, 0.5);
            AssertNear(glideRatio, analysis.BestGlideRatio(stall), 0.05, 0.05);
            AssertNear(pole, analysis.LeastStablePole(speed), 0.05, 0.1);
            AssertNear(rollSlope, analysis.SurfaceSlope(speed, 0), 0.05, 0.05);
            AssertNear(pitchSlope, analysis.SurfaceSlope(speed, 1), 0.05, 0.05);
        }

        [PlaneFact]
        public void EnergyAndAngularMomentumAreKeptWithoutAir()
        {
            var plane = new Plane("stone", 3, new V3(9, 14, 16), 0, 0);
            var simulator = new PlaneSimulator(plane, new StockAerodynamics(plane));
            simulator.Start(50000, 100, 0);
            simulator.Disturb(Q3.identity, new V3(0.3, 0.2, -0.1));
            double energy = Energy(simulator);
            V3 momentum = AngularMomentum(simulator);

            for (int i = 0; i < 3000; i++)
                simulator.Advance();

            // The semi-implicit step is of first order: its own error on the energy is 2.4e-4.
            Assert.InRange(Energy(simulator) / energy, 1 - 5e-4, 1 + 5e-4);
            Assert.InRange((AngularMomentum(simulator) - momentum).magnitude / momentum.magnitude, 0, 1e-9);
        }

        [PlaneFact]
        public void StableTrimmedPlanesStayTrimmed()
        {
            foreach (Plane plane in new[] { Fleet.Prop(), Fleet.Airliner(), Fleet.Tailless() })
            {
                var analysis = new PlaneAnalysis(plane, new StockAerodynamics(plane), 1000);
                double speed = 1.5 * analysis.StallSpeed();
                PlaneAnalysis.Trim trim = analysis.Level(speed);
                PlaneSimulator simulator = InLevelFlight(plane, new StockAerodynamics(plane), speed, trim);

                for (int i = 0; i < 250; i++)
                    simulator.Advance();

                V3 velocity = simulator.BodyVelocity;
                double angle = Atan2(velocity.z, velocity.x);
                Assert.InRange(Rad2Deg(angle - trim.AngleOfAttack), -0.5, 0.5);
            }
        }

        [PlaneFact]
        public void AnUnstablePlaneRunsAwayAsItsPoleSays()
        {
            Plane plane = Fleet.TooUnstable();
            var analysis = new PlaneAnalysis(plane, new StockAerodynamics(plane), 1000);
            double speed = 1.5 * analysis.StallSpeed();
            PlaneAnalysis.Trim trim = analysis.Level(speed);
            PlaneSimulator simulator = InLevelFlight(plane, new StockAerodynamics(plane), speed, trim);
            simulator.Disturb(Q3.AngleAxis(Deg2Rad(0.05), V3.yaxis), V3.zero);

            // The fast mode has died out after half a second; what is left grows by e^(pole t).
            while (simulator.Time < 0.5)
                simulator.Advance();
            double early = simulator.Rate.y;
            while (simulator.Time < 0.9)
                simulator.Advance();
            double growth = Log(simulator.Rate.y / early) / 0.4;

            Assert.InRange(growth / analysis.LeastStablePole(speed), 0.85, 1.15);
        }

        [PlaneFact]
        public void SurfacesMoveAtTheirOwnSpeed()
        {
            Plane plane = Fleet.Prop();
            int elevator = plane.Surfaces.FindIndex(s => s.Axes == Axes.PITCH);

            // Stock: 20 degrees at 30 degrees per second, from the step of the command on.
            var stock = new PlaneSimulator(plane, new StockAerodynamics(plane));
            stock.Start(1000, 60, 0.05);
            stock.Command = new V3(0, 1, 0);
            stock.Advance();
            Assert.Equal(-0.03, stock.Actions[elevator], 9);
            for (int i = 0; i < 9; i++)
                stock.Advance();
            Assert.Equal(-0.3, stock.Actions[elevator], 9);

            // FAR: 63 % of the way after its lag.
            var far = new PlaneSimulator(plane, new FarLikeAerodynamics(plane));
            far.Start(1000, 60, 0.05);
            far.Command = new V3(0, 1, 0);
            while (far.Time < FarLikeAerodynamics.SURFACE_LAG - 1e-9)
                far.Advance();
            Assert.InRange(far.Actions[elevator], -(1 - Exp(-1.08)), -(1 - Exp(-1)) + 1e-9);
        }

        /// <summary>
        ///     The swept aileron at the tip of the stock Stearwing A300 and the straight one of the Aeris 4A, with the angles read
        ///     in the game for 5 % of roll.
        /// </summary>
        [PlaneTheory]
        [InlineData(-7.3, 14.8, -0.6, 15, 18.2, 4.21)]
        [InlineData(-3.3, 4.5, -0.1, 20, 0, 2.27)]
        public void AileronsGoWhereTheGamePutsThem(double x, double y, double z, double range, double sweep, double angle)
        {
            Plane plane = new Plane("ailerons", 49, V3.one, 1, 1).ControlPair(x, y, z, 1, range, 30, Axes.ROLL, sweep: sweep);
            var aerodynamics = new StockAerodynamics(plane);
            var roll = new V3(0.05, 0, 0);

            Assert.InRange(-range * aerodynamics.Target(plane.Surfaces[0], roll), angle - 0.05, angle + 0.05);
            Assert.InRange(range * aerodynamics.Target(plane.Surfaces[1], roll), angle - 0.05, angle + 0.05);
        }

        /// <summary>Against values read in the game between two rows of the table.</summary>
        [PlaneFact]
        public void TheAtmosphereIsTheGames()
        {
            Assert.InRange(Atmosphere.At(2500).Density / 0.92904, 0.995, 1.005);
            Assert.InRange(Atmosphere.At(12500).Density / 0.22960, 0.995, 1.005);
            Assert.InRange(Atmosphere.At(37500).Density / 0.0030580, 0.995, 1.005);
            Assert.InRange(Atmosphere.At(7500).SpeedOfSound, 306, 307);
        }

        [PlaneFact]
        public void CommandsTurnThePlaneTheRightWay()
        {
            foreach (Plane plane in Fleet.All().Where(p => p.Name != Fleet.ReversedPair().Name))
            {
                bool hasRudder = plane.Surfaces.Any(s => s.Axes == Axes.YAW);
                AssertTurns(plane, new StockAerodynamics(plane), hasRudder);
                AssertTurns(plane, new FarLikeAerodynamics(plane), hasRudder);
            }
        }

        /// <summary>
        ///     Stock's mixing gives the outer, reversed pair more of a small command than the inner one.  Once it is at its end the
        ///     inner pair wins.
        /// </summary>
        [PlaneFact]
        public void TheReversedPairRollsTheWrongWayForSmallCommandsOnly()
        {
            Plane plane = Fleet.ReversedPair();
            var analysis = new PlaneAnalysis(plane, new StockAerodynamics(plane));

            analysis.Loads(90, 0.05, new V3(0.1, 0, 0), V3.zero, out _, out _, out V3 small);
            analysis.Loads(90, 0.05, new V3(1, 0, 0), V3.zero, out _, out _, out V3 full);

            Assert.True(small.x < 0);
            Assert.True(full.x > 0);
        }

        [PlaneFact]
        public void TheStallOfTheFarLikeFormRemembers()
        {
            Plane plane = Fleet.Prop();
            var aerodynamics = new FarLikeAerodynamics(plane);
            var actions = new double[plane.Surfaces.Count];

            double before = Lift(aerodynamics, 13);
            aerodynamics.RememberStall(Air(25), V3.zero, actions);
            double stalled = Lift(aerodynamics, 13);
            aerodynamics.RememberStall(Air(8), V3.zero, actions);
            double after = Lift(aerodynamics, 13);

            Assert.InRange(stalled / before, 0.55, 0.65);
            Assert.Equal(before, after, 9);
        }

        [PlaneFact]
        public void TwoRunsAreIdentical()
        {
            Assert.Equal(PositionAfterARoll(), PositionAfterARoll());
        }

        private static V3 PositionAfterARoll()
        {
            Plane plane = Fleet.Fighter();
            var simulator = new PlaneSimulator(plane, new FarLikeAerodynamics(plane));
            simulator.Start(1000, 90, 0.08);
            simulator.Command = new V3(0.2, 0.05, 0);
            for (int i = 0; i < 100; i++)
                simulator.Advance();
            return simulator.Position;
        }

        private static void AssertTurns(Plane plane, Aerodynamics aerodynamics, bool hasRudder)
        {
            var analysis = new PlaneAnalysis(plane, aerodynamics);
            const double SPEED = 90;
            const double ANGLE = 0.05;

            analysis.Loads(SPEED, ANGLE, V3.zero, V3.zero, out _, out _, out V3 still);
            analysis.Loads(SPEED, ANGLE, new V3(0.1, 0, 0), V3.zero, out _, out _, out V3 roll);
            analysis.Loads(SPEED, ANGLE, new V3(0, 0.1, 0), V3.zero, out _, out _, out V3 pitch);
            analysis.Loads(SPEED, ANGLE, new V3(0, 0, 0.1), V3.zero, out _, out _, out V3 yaw);

            Assert.True(roll.x > still.x, plane.Name + " rolls the wrong way");
            Assert.True(pitch.y > still.y, plane.Name + " pitches the wrong way");
            if (hasRudder)
                Assert.True(yaw.z > still.z, plane.Name + " yaws the wrong way");
        }

        public static PlaneSimulator InLevelFlight(Plane plane, Aerodynamics aerodynamics, double speed, PlaneAnalysis.Trim trim)
        {
            var simulator = new PlaneSimulator(plane, aerodynamics) { Command = new V3(0, trim.PitchCommand, 0) };
            simulator.Start(1000, speed, trim.AngleOfAttack);
            return simulator;
        }

        private static double Lift(Aerodynamics aerodynamics, double angle)
        {
            V3 force = aerodynamics.ForceOfSurface(0, Air(angle), V3.zero, Atmosphere.At(0), 0);
            return -force.z * Cos(Deg2Rad(angle)) + force.x * Sin(Deg2Rad(angle));
        }

        private static V3 Air(double angle) => 60 * new V3(Cos(Deg2Rad(angle)), 0, Sin(Deg2Rad(angle)));

        private static double Energy(PlaneSimulator simulator) =>
            0.5 * simulator.Velocity.sqrMagnitude + PlaneSimulator.GRAVITY * simulator.Height;

        private static V3 AngularMomentum(PlaneSimulator simulator) =>
            simulator.Attitude * V3.Scale(simulator.Plane.Inertia, simulator.Rate);

        private static void AssertNear(double expected, double actual, double relative, double absolute)
        {
            double tolerance = Max(Abs(expected) * relative, absolute);
            Assert.InRange(actual, expected - tolerance, expected + tolerance);
        }
    }
}
