/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     The model the game's adapter fills, against the simulator's own form of the same rules.  The two are written apart, so
    ///     a wrong sign in one shows here.
    /// </summary>
    public class StockPlaneModelTests
    {
        private static readonly StockWingCurves _curves = new StockWingCurves(
            Copy(StockCurves.Lift), Copy(StockCurves.LiftByMach), Copy(StockCurves.Drag), Copy(StockCurves.DragByMach));

        /// <summary>The simulator's curve through close straight pieces: its keys are private.</summary>
        private static HermiteCurve Copy(KeyCurve curve)
        {
            const double STEP = 0.002;
            var keys = new List<HermiteCurve.Key>();
            for (double x = 0; x < 3; x += STEP)
            {
                double before = (curve.Evaluate(x) - curve.Evaluate(x - STEP)) / STEP;
                double after = (curve.Evaluate(x + STEP) - curve.Evaluate(x)) / STEP;
                keys.Add(new HermiteCurve.Key(x, curve.Evaluate(x), before, after));
            }

            return new HermiteCurve(keys);
        }

        internal static StockPlaneModel ModelOf(Plane plane, StockAerodynamics simulated)
        {
            var model = new StockPlaneModel { InverseInertia = V3.Divide(V3.one, plane.Inertia) };
            model.Airless.Torque = plane.ReactionWheels;
            foreach (Surface surface in plane.Surfaces)
            {
                Effector? control = null;
                if (surface.Moves)
                    control = new SteadyEffector(surface.Speed)
                    {
                        Mix             = simulated.Mix(surface), Authority = surface.Authority, Deployed = surface.Deployed,
                        IsFlap          = surface.DeployedWhenOut != 0,
                        DeployedWhenOut = surface.DeployedWhenOut
                    };

                model.Add(new StockWing(_curves, control)
                {
                    Position    = surface.Position,
                    LiftPoint   = surface.Position,
                    DragPoint   = surface.Position,
                    Normal      = surface.Normal,
                    Hinge       = -surface.Hinge,
                    LiftSize    = 36 * surface.Size,
                    DragSize    = 15 * surface.Size,
                    MovingShare = surface.MovingShare,
                    Range       = surface.Range
                });
            }

            return model;
        }

        /// <summary>
        ///     Two rudders side by side that turn away from each other, by 20° and by 35°, or the same way.  At 35° they are past their
        ///     stall, and don't steer.
        /// </summary>
        [PlaneTheory]
        [InlineData(0.57, -0.57, true)]
        [InlineData(1, -1, false)]
        [InlineData(0.57, 0.57, false)]
        public void ASplitRudderBrakesOnlyWhenItIsBalancedAndSteers(double left, double right, bool brakes)
        {
            Plane plane = Fleet.Airliner();
            StockPlaneModel model = ModelOf(plane, new StockAerodynamics(plane));
            Assert.Equal(0, model.DragOfBrakes(0.5));

            AddRudderHalf(model, -0.3, left);
            AddRudderHalf(model, 0.3, right);
            double drag = model.DragOfBrakes(0.5);
            Assert.Equal(brakes, drag > 0.1);

            foreach (Effector effector in model.Effectors)
                if (effector.IsBrake)
                    Assert.Equal(0, effector.Deployed);
        }

        private static void AddRudderHalf(StockPlaneModel model, double side, double deployedWhenOut)
        {
            var place = new V3(-12, side, -3);
            var control = new SteadyEffector(1) { Mix = new V3(0, 0, 1), IsBrake = true, DeployedWhenOut = deployedWhenOut };
            model.Add(new StockWing(_curves, control)
            {
                Position    = place,
                LiftPoint   = place,
                DragPoint   = place,
                Normal      = new V3(0, 1, 0),
                Hinge       = new V3(0, 0, 1),
                LiftSize    = 36,
                DragSize    = 15,
                MovingShare = 1,
                Range       = Deg2Rad(35)
            });
        }

        private static readonly AirState _slowFlight = new AirState(new V3(80, 0, 8), V3.zero, 1, 340);

        private static void Loads(StockPlaneModel model, Deployment deployment, out V3 force, out V3 moment) =>
            model.SettledLoads(_slowFlight, V3.zero, deployment, out force, out moment);

        private static void AssertSameLoads(StockPlaneModel expected, Deployment asExpected, StockPlaneModel model, Deployment asked)
        {
            Loads(expected, asExpected, out V3 expectedForce, out V3 expectedMoment);
            Loads(model, asked, out V3 force, out V3 moment);
            Assert.Equal(expectedForce, force);
            Assert.Equal(expectedMoment, moment);
        }

        /// <summary>The airliner with two pairs of flaps, the first of them out.</summary>
        private static StockPlaneModel WithOneFlapPairOut()
        {
            Plane plane = FlapTests.AirlinerWithTwoFlapPairs();
            plane.Surfaces[plane.Surfaces.Count - 3].Deployed = 1;
            plane.Surfaces[plane.Surfaces.Count - 4].Deployed = 1;
            StockPlaneModel model = ModelOf(plane, new StockAerodynamics(plane));
            model.Present = new Deployment(FlapPosition.PARTLY_OUT, false);
            return model;
        }

        /// <summary>The same surfaces, each of which stands as it does whatever is asked.</summary>
        private static StockPlaneModel AsTheyStand(StockPlaneModel model)
        {
            foreach (Effector effector in model.Effectors)
            {
                effector.IsFlap  = false;
                effector.IsBrake = false;
            }

            return model;
        }

        [PlaneFact]
        public void FlapsPartlyOutCountAsTheyStand()
        {
            StockPlaneModel model = WithOneFlapPairOut();
            AssertSameLoads(AsTheyStand(WithOneFlapPairOut()), model.Present, model, model.Present);
        }

        /// <summary>Out and in are all of them.</summary>
        [PlaneTheory]
        [InlineData(FlapPosition.OUT, 1)]
        [InlineData(FlapPosition.IN, 0)]
        public void FlapsPartlyOutAreAllMovedWhenAsked(FlapPosition asked, double share)
        {
            StockPlaneModel all = WithOneFlapPairOut();
            foreach (Effector effector in all.Effectors)
                if (effector.IsFlap)
                    effector.Deployed = share * effector.DeployedWhenOut;

            AssertSameLoads(AsTheyStand(all), Deployment.Clean, WithOneFlapPairOut(), new Deployment(asked, false));
        }

        /// <summary>The airliner with a split rudder, one half of which is open.</summary>
        private static StockPlaneModel WithOneRudderHalfOpen()
        {
            Plane plane = Fleet.Airliner();
            StockPlaneModel model = ModelOf(plane, new StockAerodynamics(plane));
            AddRudderHalf(model, -0.3, 0.57);
            AddRudderHalf(model, 0.3, -0.57);
            Effector half = model.Effectors[model.Effectors.Count - 1];
            half.Deployed = half.DeployedWhenOut;
            model.Present = new Deployment(FlapPosition.IN, true);
            return model;
        }

        [PlaneFact]
        public void BrakesPartlyOpenCountAsTheyStand()
        {
            StockPlaneModel model = WithOneRudderHalfOpen();
            AssertSameLoads(AsTheyStand(WithOneRudderHalfOpen()), model.Present, model, model.Present);
        }

        /// <summary>A glide table is filled so.</summary>
        [PlaneFact]
        public void ShutBrakesAreShutWhenOnlySomeStandOpen()
        {
            Plane plane = Fleet.Airliner();
            StockPlaneModel shut = ModelOf(plane, new StockAerodynamics(plane));
            AddRudderHalf(shut, -0.3, 0.57);
            AddRudderHalf(shut, 0.3, -0.57);

            AssertSameLoads(shut, Deployment.Clean, WithOneRudderHalfOpen(), Deployment.Clean);
        }

        [PlaneFact]
        public void TheDragOfTheBrakesDoesntDependOnWhatStandsOpen()
        {
            Plane plane = Fleet.Airliner();
            StockPlaneModel shut = ModelOf(plane, new StockAerodynamics(plane));
            AddRudderHalf(shut, -0.3, 0.57);
            AddRudderHalf(shut, 0.3, -0.57);
            double drag = shut.DragOfBrakes(0.5);

            Assert.True(drag > 0.1);
            Assert.Equal(drag, WithOneRudderHalfOpen().DragOfBrakes(0.5), 9);
        }

        /// <summary>The airliner with an airbrake under its belly.</summary>
        private static StockPlaneModel WithAirbrake(bool isOpen)
        {
            const double WHEN_OPEN = 1.4;
            Plane plane = Fleet.Airliner();
            StockPlaneModel model = ModelOf(plane, new StockAerodynamics(plane));
            var place = new V3(-2, 0, 1);
            model.Add(new StockWing(_curves, null)
            {
                Position       = place,
                LiftPoint      = place,
                DragPoint      = place,
                Normal         = new V3(0, 0, -1),
                Hinge          = new V3(0, 1, 0),
                LiftSize       = 36,
                DragSize       = 15,
                MovingShare    = 1,
                Range          = Deg2Rad(35),
                IsAirbrake     = true,
                ActionWhenOpen = WHEN_OPEN,
                FixedAction    = isOpen ? WHEN_OPEN : 0
            });
            model.Present = new Deployment(FlapPosition.IN, isOpen);
            return model;
        }

        private static double DragOf(StockPlaneModel model, Deployment deployment)
        {
            Loads(model, deployment, out V3 force, out _);
            return -V3.Dot(force, _slowFlight.Velocity.normalized);
        }

        [PlaneFact]
        public void OpenAirbrakesAskedShutHaveNoDrag()
        {
            var open = new Deployment(FlapPosition.IN, true);
            AssertSameLoads(WithAirbrake(false), Deployment.Clean, WithAirbrake(true), Deployment.Clean);
            Assert.True(DragOf(WithAirbrake(true), open) > DragOf(WithAirbrake(true), Deployment.Clean) + 1);
        }

        [PlaneFact]
        public void ShutAirbrakesAskedOpenHaveTheirDrag()
        {
            var open = new Deployment(FlapPosition.IN, true);
            AssertSameLoads(WithAirbrake(true), open, WithAirbrake(false), open);
            Assert.True(DragOf(WithAirbrake(false), open) > DragOf(WithAirbrake(false), Deployment.Clean) + 1);
        }

        /// <summary>Its own drag is added to that of the airbrakes, so it has none of theirs.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheDragOfTheBrakesLeavesTheAirbrakesOut(bool isOpen)
        {
            StockPlaneModel model = WithAirbrake(isOpen);
            Assert.Equal(0, model.DragOfBrakes(0.5), 9);

            AddRudderHalf(model, -0.3, 0.57);
            AddRudderHalf(model, 0.3, -0.57);
            Plane plane = Fleet.Airliner();
            StockPlaneModel rudderAlone = ModelOf(plane, new StockAerodynamics(plane));
            AddRudderHalf(rudderAlone, -0.3, 0.57);
            AddRudderHalf(rudderAlone, 0.3, -0.57);

            Assert.Equal(rudderAlone.DragOfBrakes(0.5), model.DragOfBrakes(0.5), 9);
        }

        [PlaneFact]
        public void WingsGiveTheSimulatorsLoads()
        {
            var air = new AirState(new V3(170, 6, 20), new V3(0.2, 0.05, -0.03), 0.9, 320);
            var sample = new AirSample(air.Density, air.SpeedOfSound);
            var command = new V3(0.3, -0.4, 0.2);

            foreach (Plane plane in Fleet.All())
            {
                var simulated = new StockAerodynamics(plane);
                StockPlaneModel model = ModelOf(plane, simulated);

                V3 expectedForce = V3.zero;
                V3 expectedMoment = V3.Scale(command, plane.ReactionWheels);
                for (int i = 0; i < plane.Surfaces.Count; i++)
                {
                    double action = plane.Surfaces[i].Moves ? simulated.Target(plane.Surfaces[i], command) : 0;
                    expectedForce  += simulated.ForceOfSurface(i, air.Velocity, air.Rate, sample, action);
                    expectedMoment += simulated.MomentOfSurface(i, air.Velocity, air.Rate, sample, action);
                }

                model.SettledLoads(air, command, Deployment.Clean, out V3 force, out V3 moment);

                // the simulator takes the Mach number at each surface, the game that of the craft
                double tolerance = 0.03 * expectedForce.magnitude;
                Assert.True((force - expectedForce).magnitude < tolerance, $"{plane.Name}: force {force}, expected {expectedForce}");
                Assert.True((moment - expectedMoment).magnitude < tolerance, $"{plane.Name}: moment {moment}, expected {expectedMoment}");
            }
        }

        [PlaneFact]
        public void TheOrderOfTheQuestionsDoesntMatter()
        {
            Plane plane = FlapTests.AirlinerWithFlaps();
            StockPlaneModel model = ModelOf(plane, new StockAerodynamics(plane));
            var air = new AirState(new V3(80, 0, 8), V3.zero, 1, 340);
            var flapsOut = new Deployment(FlapPosition.OUT, false);

            model.SettledLoads(air, V3.zero, flapsOut, out V3 firstForce, out V3 firstMoment);
            model.SettledLoads(air, V3.zero, Deployment.Clean, out V3 cleanForce, out _);
            model.SettledLoads(air, V3.zero, flapsOut, out V3 thirdForce, out V3 thirdMoment);

            Assert.True((firstForce - cleanForce).magnitude > 1, $"the flaps change nothing: {firstForce}");
            Assert.Equal(firstForce, thirdForce);
            Assert.Equal(firstMoment, thirdMoment);
        }

        [PlaneFact]
        public void TheTableOfTheBodyGivesItsEntriesBack()
        {
            var body = new BodyLoads();
            for (int i = 0; i < BodyLoads.COUNT; i++)
                body.Set(i, new V3(-i, 0, 0), new V3(0, 2 * i, 0));

            for (int i = 0; i < BodyLoads.COUNT; i++)
            {
                var air = new AirState(100 * BodyLoads.Direction(i), V3.zero, 1, 340);
                V3 force = V3.zero;
                V3 moment = V3.zero;
                body.AddLoads(air, ref force, ref moment);
                Assert.Equal(-i * air.DynamicPressure, force.x, 9);
                Assert.Equal(2 * i * air.DynamicPressure, moment.y, 9);
            }
        }

        [PlaneFact]
        public void ACurveGoesThroughItsKeysAndStaysFlatOutside()
        {
            var curve = new HermiteCurve(new[] { new HermiteCurve.Key(1, 2, 0, 1), new HermiteCurve.Key(3, 4, 1, 0) });
            Assert.Equal(2, curve.Evaluate(0), 12);
            Assert.Equal(2, curve.Evaluate(1), 12);
            Assert.Equal(3, curve.Evaluate(2), 12);
            Assert.Equal(4, curve.Evaluate(3), 12);
            Assert.Equal(4, curve.Evaluate(9), 12);
        }

        [PlaneFact]
        public void ARudderIsNotSentPastItsStall()
        {
            const double RANGE = 35;
            var rudder = new SteadyEffector(1) { Mix = new V3(0, 0, 1), Slope = new V3(0, 0, 1) };
            var solver = new CommandSolver(new List<Effector> { rudder });

            rudder.FindUsefulActions(new V3(200, 0, 0), V3.right, V3.forward, Deg2Rad(RANGE));
            double most = solver.CommandForChange(V3.zero, CommandSolver.YAW, 10);
            Assert.Equal(30 / RANGE, most, 6);

            // Already past it, it comes back when less is wanted.
            rudder.Action = 1;
            double back = solver.CommandForChange(new V3(0, 0, 1), CommandSolver.YAW, -0.1);
            Assert.Equal(30 / RANGE - 0.5 * (1 - 30 / RANGE) - 0.1, back, 3);
        }

        [PlaneFact]
        public void AOneSidedWingLiftsForAirFromOneSideOnly()
        {
            var wing = new StockWing(_curves, null) { Normal = V3.down, LiftSize = 36, OneSided = true };
            Assert.True(ForceAt(wing, Deg2Rad(5)).z < 0);
            Assert.Equal(0, ForceAt(wing, -Deg2Rad(5)).z, 12);
        }

        private static V3 ForceAt(StockWing wing, double angle)
        {
            var air = new AirState(new V3(100 * Cos(angle), 0, 100 * Sin(angle)), V3.zero, 1, 340);
            V3 force = V3.zero;
            V3 moment = V3.zero;
            wing.AddLoads(air, 0, ref force, ref moment);
            return force;
        }
    }
}
