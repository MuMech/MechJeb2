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
    /// <summary>Landings that begin near the ground.</summary>
    public partial class GlideTests
    {
        /// <summary>
        ///     Too slow to glide, 100 m up: the plane falls until its wings carry it, and the ground comes first.  The gear is down and
        ///     the plane flares.
        /// </summary>
        [PlaneTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void U40_TooSlowAndLow(bool gearIsDown)
        {
            const double OVER_THE_RUNWAY = 100;
            const double SPEED_OVER_STALL = 1.05;

            LandFromLow($"U40 gear down {gearIsDown}", OVER_THE_RUNWAY, SPEED_OVER_STALL, gearIsDown);
        }

        /// <summary>The landing is asked for where the flare should already begin.</summary>
        [PlaneTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void U41_AskedForInTheHeightOfTheFlare(bool gearIsDown)
        {
            const double OVER_THE_RUNWAY = 15;
            const double SPEED_OVER_STALL = 1.3;

            LandFromLow($"U41 gear down {gearIsDown}", OVER_THE_RUNWAY, SPEED_OVER_STALL, gearIsDown);
        }

        private void LandFromLow(string name, double overTheRunway, double speedOverStall, bool gearIsDown)
        {
            const double BEFORE_THE_RUNWAY = 200;

            // the simulator knows the height of the wheels after its first step [s]
            const double HEIGHT_IS_KNOWN = 0.05;

            var report = new ScenarioReport(_output, name);
            RoundWorld world = RoundWorld.Kerbin();
            V3 place = PlaceFrom(world, Deg2Rad(270), BEFORE_THE_RUNWAY);
            foreach (Plane plane in ScenarioReport.Planes(false))
            {
                double height = RUNWAY_HEIGHT + overTheRunway;
                GlideTable table = SimulatedGlideTable.For(plane, false, 1);
                table.Prepare(plane.Mass, PlaneSimulator.GRAVITY);
                double overGlideSpeed = speedOverStall * table.StallSpeed(height) / table.GlideSpeed(height);
                var landing = new Landing(plane, false, world, place, Deg2Rad(90), height, 1, overGlideSpeed);
                landing.Flight.Simulator.GearDown = gearIsDown;

                bool hasFlared = false;
                bool wasUpWhenAsked = false;
                landing.Fly(report, now =>
                {
                    if (now.Flight.Simulator.Time < HEIGHT_IS_KNOWN)
                        return;
                    if (!now.Touched)
                        wasUpWhenAsked |= !now.Procedure.Configuration!.Value.GearDown;
                    hasFlared |= now.Procedure.Phase == LandingPhase.FLARE && !now.Touched;
                });

                report.Line(plane, landing.Describe());
                report.IsTrue(plane, "asked for the gear to be up", !wasUpWhenAsked);
                report.IsTrue(plane, "didn't flare", hasFlared);
                report.IsTrue(plane, "didn't touch down", landing.Touched);
            }

            report.AssertAllPassed();
        }
    }
}
