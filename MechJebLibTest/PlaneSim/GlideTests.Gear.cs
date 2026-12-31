/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using MechJebLib.Planes;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>When the gear of a glide goes down.</summary>
    public partial class GlideTests
    {
        /// <summary>
        ///     Out of reach of the runway.  The FAR orbiter glides so steeply that 300 m are gone in some seconds: its gear needs more
        ///     height.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U50_GearInTimeShortOfTheRunway(bool far)
        {
            const double HEIGHT     = 6000;
            const double AWAY       = 150_000;
            const double LEAST_TIME = 9;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U50 far {far}");
            foreach (Plane plane in GlidersAndTheOrbiter(far))
            {
                var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(200), AWAY), Deg2Rad(20), HEIGHT, 1);
                double sinkWithGear = double.NaN;
                landing.Fly(report, now =>
                {
                    if (double.IsNaN(sinkWithGear) && now.Flight.Simulator.GearDown)
                        sinkWithGear = now.Flight.Simulator.Velocity.z;
                });

                report.Line(plane, $"gear for {landing.TimeWithGear,4:F1} s, down at a sink of {sinkWithGear:F0} m/s | {landing.Describe()}");
                report.IsTrue(plane, $"the gear is down for {landing.TimeWithGear:F1} s only", landing.TimeWithGear >= LEAST_TIME);
                report.IsTrue(plane, "lost", !landing.Flight.Lost && landing.Touched);

                // As in U6, which is out of reach too.  With FAR's drag the orbiter can't end its sink without an engine: it is here for
                // its gear.
                bool canLand = !far || plane.Name != Fleet.Orbiter().Name;
                if (canLand)
                    report.AtMost(plane, "sink", landing.Sink, 3);
            }

            report.AssertAllPassed();
        }

        private static Plane[] GlidersAndTheOrbiter(bool far)
        {
            Plane[] planes = Gliders(far).ToArray();
            return far ? planes.Append(Fleet.Orbiter()).ToArray() : planes;
        }

        /// <summary>
        ///     The ground comes up to just below the path for a while.  The gear goes down there and in again: with its drag to the end the
        ///     plane would come down short.  The others glide so steeply that they pull out before they are that low, and land there.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void U51_GearGoesInAgainAfterARidge(bool far)
        {
            const double HEIGHT        = 3000;
            const double USE           = 0.3;
            const double TIME_TO_GO_IN = 5;

            RoundWorld world = RoundWorld.Kerbin();
            var report = new ScenarioReport(_output, $"U51 far {far}");
            foreach (Plane plane in GlidersThatGlideFlat(far))
            {
                double distance = DistanceFor(plane, far, HEIGHT, USE);
                var landing = new Landing(plane, far, world, PlaceFrom(world, Deg2Rad(270), distance), Deg2Rad(90), HEIGHT, 1);
                PlaneSimulator simulator = landing.Flight.Simulator;
                var ridge = new RidgeBelowThePlane(landing.Runway, simulator, 0.6 * distance, 0.5 * distance);
                simulator.Ground = ridge;

                bool wasDownOverTheRidge = false;
                double downAfterTheRidge = 0;
                landing.Fly(report, now =>
                {
                    wasDownOverTheRidge |= ridge.IsBelow(simulator.Place) && simulator.GearDown;
                    double toTheEnd = now.Procedure.PullOutX - landing.Runway.Along(simulator.Place);
                    bool isBeforeTheEnd = ridge.IsBehind(simulator.Place) && toTheEnd > 15 * simulator.Velocity.magnitude;
                    if (isBeforeTheEnd && simulator.GearDown)
                        downAfterTheRidge += simulator.Step;
                });

                report.Line(plane, $"down over the ridge {wasDownOverTheRidge}, {downAfterTheRidge:F1} s after it, {landing.Gear.Moves} moves | {landing.Describe()}");
                report.AtMost(plane, "gear down after the ridge", downAfterTheRidge, TIME_TO_GO_IN);
                report.AtMost(plane, "moves of the gear", landing.Gear.Moves, wasDownOverTheRidge ? 3 : 1);
                report.IsTrue(plane, "lands well", landing.IsGood);
            }

            report.AssertAllPassed();
        }

        private static Plane[] GlidersThatGlideFlat(bool far) => far ? new[] { Fleet.Glider() } : new[] { Fleet.Glider(), DeadFighter() };

        /// <summary>
        ///     Between two distances before the runway the ground is always some seconds of its sink below the plane: too near for the gear
        ///     to stay in, and not so near that the plane has to pull out.
        /// </summary>
        private sealed class RidgeBelowThePlane : ITerrain
        {
            private const double SECONDS_UNDER = 4;

            private readonly Runway         _runway;
            private readonly PlaneSimulator _simulator;
            private readonly double         _begins, _ends;

            public RidgeBelowThePlane(Runway runway, PlaneSimulator simulator, double begins, double ends)
            {
                _runway    = runway;
                _simulator = simulator;
                _begins    = begins;
                _ends      = ends;
            }

            public bool IsBelow(V3 place)
            {
                double before = -_runway.Along(place);
                return before < _begins && before > _ends;
            }

            public bool IsBehind(V3 place) => -_runway.Along(place) <= _ends;

            public double HeightAt(V3 place) => IsBelow(place) ? _simulator.Height - SECONDS_UNDER * _simulator.Velocity.z : _runway.HeightAt(_runway.Along(place));
        }
    }
}
