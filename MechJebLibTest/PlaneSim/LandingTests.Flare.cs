/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    // An elevator takes lift away before it turns the plane.  The flare asks for more load, gets less at first, and must not begin
    // to swing around it, whatever the plane and its elevator are like.
    public partial class LandingTests
    {
        /// <summary>What a full pull takes away at once, at the approach speed [g].</summary>
        private static readonly double[] _lostLoads = { 0, 0.1, 0.2, 0.3, 0.4 };

        /// <summary>
        ///     FAR or stock, the angular acceleration of a full pull at the approach speed [rad/s²], and the lag of the surfaces [s].
        ///     Those of stock turn at a speed of their own, and have no lag.
        /// </summary>
        public static IEnumerable<object[]> Elevators()
        {
            foreach (double turning in new[] { 0.25, 0.5, 1 })
            {
                yield return new object[] { false, turning, 0.0 };
                foreach (double lag in new[] { 0.05, 0.15, 0.25 })
                    yield return new object[] { true, turning, lag };
            }
        }

        [PlaneTheory]
        [MemberData(nameof(Elevators))]
        public void L29_TheElevatorTakesLiftAway(bool far, double turning, double lag)
        {
            var report = new ScenarioReport(_output, $"L29 far {far} turning {turning} lag {lag}");
            foreach (double lostLoad in _lostLoads)
            foreach (Plane plane in ScenarioReport.PoweredPlanes(far))
            {
                ChangeTheElevator(plane, far, lostLoad, turning, lag);
                CheckTheFlare(report, OnFinal(plane, far, MakeRunway(far)), lostLoad, MostSwings(plane, far, lostLoad, turning, lag));
            }

            report.AssertAllPassed();
        }

        /// <summary>The autopilot's model has the lift of the elevator wrong.</summary>
        [PlaneTheory]
        [InlineData(0.7)]
        [InlineData(1.3)]
        public void L30_TheLiftOfTheElevatorIsNotAsPredicted(double error)
        {
            const double LOST_LOAD = 0.3;
            const double TURNING   = 0.25;
            const double LAG       = 0.15;

            var report = new ScenarioReport(_output, $"L30 error {error}");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(true))
            {
                ChangeTheElevator(plane, true, LOST_LOAD, TURNING, LAG);
                Landing landing = OnFinal(plane, true, MakeRunway(true));
                landing.Flight.Adapter.ErrorOfElevatorLift = error;
                CheckTheFlare(report, landing, LOST_LOAD, MostSwings(plane, true, LOST_LOAD, TURNING, LAG));
            }

            report.AssertAllPassed();
        }

        [PlaneTheory]
        [MemberData(nameof(Elevators))]
        public void L31_TheElevatorOfAGliderTakesLiftAway(bool far, double turning, double lag)
        {
            const double HEIGHT = 2000;
            const double USE    = 0.3;

            var report = new ScenarioReport(_output, $"L31 far {far} turning {turning} lag {lag}");
            foreach (double lostLoad in _lostLoads)
            foreach (Plane plane in GlideTests.Gliders(far))
            {
                ChangeTheElevator(plane, far, lostLoad, turning, lag);
                double distance = GlideTests.DistanceFor(plane, far, HEIGHT, USE);
                V3 place = GlideTests.PlaceFrom(_world, Deg2Rad(270), distance);
                var landing = new GlideTests.Landing(plane, far, _world, place, Deg2Rad(90), HEIGHT, 1);
                var swings = new LoadSwings();
                landing.Fly(report, now =>
                {
                    if (now.Procedure.Phase == LandingPhase.FLARE && !now.Touched)
                        swings.Watch(now.Flight);
                });
                CheckTheLoad(report, plane, swings, lostLoad, MostSwings(plane, far, lostLoad, turning, lag), landing.Touched, landing.Sink);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     How often the load may go across 1 g.  Three landings with the elevator that costs the most load and turns the plane the
        ///     least swing a little longer, and still end softly.
        /// </summary>
        private static int MostSwings(Plane plane, bool far, double lostLoad, double turning, double lag)
        {
            const int USUAL              = 2;
            const int OF_THE_ORBITER     = 4;
            const int OF_THE_WHEEL_HEAVY = 3;

            bool isWorstElevator = lostLoad >= 0.4 && turning <= 0.25;
            if (!isWorstElevator)
                return USUAL;

            if (plane.Name == Fleet.Orbiter().Name && !far)
                return OF_THE_ORBITER;
            if (plane.Name == Fleet.WheelHeavy().Name && far && lag >= 0.15)
                return OF_THE_WHEEL_HEAVY;
            return USUAL;
        }

        private static void CheckTheFlare(ScenarioReport report, Landing landing, double lostLoad, int mostSwings)
        {
            var swings = new LoadSwings();
            landing.Fly(report, now =>
            {
                now.EndsHere = now.Touched;
                if (now.Procedure.Phase == LandingPhase.FLARE && !now.Touched)
                    swings.Watch(now.Flight);
            });
            CheckTheLoad(report, landing.Flight.Simulator.Plane, swings, lostLoad, mostSwings, landing.Touched, landing.Sink);
        }

        private static void CheckTheLoad(ScenarioReport report, Plane plane, LoadSwings swings, double lostLoad, int mostSwings, bool touched,
            double sink)
        {
            const double HARDEST_SINK = 1.5;

            report.Line(plane, $"loses {lostLoad:F1} g | load {swings.Least:F2} to {swings.Most:F2} g, across 1 g {swings.Count} times | sink {sink:F2}");
            report.IsTrue(plane, "never touched", touched);
            report.AtMost(plane, $"sink when it loses {lostLoad:F1} g", sink, HARDEST_SINK);
            report.AtMost(plane, $"times across 1 g when it loses {lostLoad:F1} g", swings.Count, mostSwings);
        }

        /// <summary>Counts how often the load goes from one side of 1 g to the other.</summary>
        private sealed class LoadSwings
        {
            /// <summary>It has to go this far to each side [g].</summary>
            private const double MARGIN = 0.15;

            private int _side;

            public int    Count { get; private set; }
            public double Least { get; private set; } = double.PositiveInfinity;
            public double Most  { get; private set; } = double.NegativeInfinity;

            public void Watch(TestFlight flight)
            {
                double load = flight.Record[flight.Record.Count - 1].LoadFactor;
                Least = Min(Least, load);
                Most  = Max(Most, load);

                double beyond = load - 1;
                if (Abs(beyond) <= MARGIN)
                    return;

                int side = Sign(beyond);
                if (_side != 0 && side != _side)
                    Count++;
                _side = side;
            }
        }

        /// <summary>
        ///     Gives the plane an elevator that costs this load at once and turns it by this much, for a full pull at its approach speed.
        ///     The moments of the air stay as they are, and the mass is spread more, or less.
        /// </summary>
        private static void ChangeTheElevator(Plane plane, bool far, double lostLoad, double turning, double lag)
        {
            const double APPROACH_OVER_STALL = 1.3;
            const double SMALL               = 0.1;

            Aerodynamics aerodynamics = far ? (Aerodynamics)new FarLikeAerodynamics(plane) : new StockAerodynamics(plane);
            var analysis = new PlaneAnalysis(plane, aerodynamics) { PitchShare = 0.8, HighestAngle = far ? 13.5 : 27 };
            double speed = APPROACH_OVER_STALL * analysis.StallSpeed();
            PlaneAnalysis.Trim trim = analysis.Level(speed);
            var trimmed = new V3(0, trim.PitchCommand, 0);
            var pull = new V3(0, trim.PitchCommand + SMALL, 0);
            analysis.Loads(speed, trim.AngleOfAttack, trimmed, V3.zero, out double liftBefore, out _, out V3 momentBefore);
            analysis.Loads(speed, trim.AngleOfAttack, pull, V3.zero, out double liftAfter, out _, out V3 momentAfter);

            double liftOfPull = (liftAfter - liftBefore) / SMALL;
            double momentOfPull = (momentAfter.y - momentBefore.y) / SMALL;
            double wantedLift = -lostLoad * plane.Mass * PlaneSimulator.GRAVITY;
            double pressure = 0.5 * Atmosphere.At(0).Density * speed * speed / 1000;

            plane.ExtraLiftOfPull = (wantedLift - liftOfPull) / pressure;
            plane.Inertia         = new V3(plane.Inertia.x, momentOfPull / turning, plane.Inertia.z);
            plane.SurfaceLag      = lag;
        }
    }
}
