/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Linq;
using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Procedures;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    public partial class LandingTests
    {
        /// <summary>
        ///     F1: the same landing with flaps and with the same surfaces fixed in place.  The runway is so long that both touch down at
        ///     their usual speed.  <see cref="F1_FlapsOnAShortRunway" /> has one where only the plane with flaps does.
        /// </summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void F1_LandingWithFlaps(bool far)
        {
            const double LEAST_GAIN = 0.02;

            var report = new ScenarioReport(_output, $"F1 far {far}");
            foreach (Plane plane in FlapTests.PoweredPlanes(far))
            {
                Plane withFlapsFixed = FlapTests.PoweredPlanes(far, 0).Single(other => other.Name == plane.Name);
                Landing without = OnFinal(withFlapsFixed, far, MakeRunway(far, itsLength: LONG_RUNWAY), 15000);
                without.Fly(report);
                Landing with = OnFinal(plane, far, MakeRunway(far, itsLength: LONG_RUNWAY), 15000);
                with.Fly(report);

                report.Line(plane, "without " + without.Describe());
                report.Line(plane, "with    " + with.Describe());
                with.CheckAll(report);
                report.IsTrue(plane, "flaps are out", plane.FlapsOut);
                report.IsTrue(plane, "went around", with.Procedure.GoArounds == 0);
                report.AtMost(plane, "touchdown speed", with.Procedure.TouchdownSpeed, (1 - LEAST_GAIN) * without.Procedure.TouchdownSpeed);
            }

            report.AssertAllPassed();
        }

        /// <summary>
        ///     With FAR, on a runway of 3200 m the airliner without flaps is warned and touches down as slowly as it can.  With flaps
        ///     it isn't, and it stops with room to spare.
        /// </summary>
        [PlaneFact]
        public void F1_FlapsOnAShortRunway()
        {
            const double LENGTH = 3200;
            const double SPARE  = 200;

            var report = new ScenarioReport(_output, "F1 short runway");
            Landing without = OnFinal(FlapTests.AirlinerWithFlaps(0), true, MakeRunway(true, itsLength: LENGTH), 15000);
            without.Fly(report);
            Plane plane = FlapTests.AirlinerWithFlaps();
            Landing with = OnFinal(plane, true, MakeRunway(true, itsLength: LENGTH), 15000);
            with.Fly(report);

            report.Line(plane, $"without, warned {without.Procedure.RunwayIsTooShort} {without.Describe()}");
            report.Line(plane, $"with,    warned {with.Procedure.RunwayIsTooShort} {with.Describe()}");
            report.IsTrue(plane, "isn't warned without flaps", without.Procedure.RunwayIsTooShort);
            report.IsTrue(plane, "is warned with flaps", !with.Procedure.RunwayIsTooShort);
            with.CheckAll(report);
            report.AtMost(plane, "stopping place", with.Runway.Along(with.Flight.Simulator.Place), LENGTH - SPARE);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     With FAR the table is for the flaps as they were when it was filled.  Lifted far above its path at the first gate, a plane
        ///     still lands well on a long runway.  It knows that when the table was filled again for the flaps out, and else the limits
        ///     of its height send it round.
        /// </summary>
        [PlaneTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void F13_TheTableIsForTheFlapsAtTheGate(bool isFilledAgain)
        {
            const double LIFTED    = 60;
            const double LIFTED_AT = 65;

            var report = new ScenarioReport(_output, $"F13 filled again {isFilledAgain}");
            Plane plane = Fleet.AirlinerWithFlaps();
            GlideTable? onlyForFlapsIn = isFilledAgain ? null : SimulatedGlideTable.For(plane, true, 1);
            Landing landing = OnFinal(plane, true, MakeRunway(true, itsLength: LONG_RUNWAY), 15000, table: onlyForFlapsIn);
            bool isLifted = false;
            GoAroundReason firstReason = GoAroundReason.NONE;
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                if (!isLifted && simulator.Time > 1 && simulator.Wheels!.LowestHeight < LIFTED_AT)
                {
                    isLifted = true;
                    simulator.Lift(LIFTED);
                }

                if (now.Procedure.GoArounds == 1)
                    firstReason = now.Procedure.LastReason;
            });

            report.Line(plane, $"first {firstReason} | {landing.Describe()}");
            report.IsTrue(plane, "flaps are out", plane.FlapsOut);
            GoAroundReason expected = isFilledAgain ? GoAroundReason.NONE : GoAroundReason.WRONG_HEIGHT;
            report.IsTrue(plane, $"{firstReason}, and not {expected}", firstReason == expected);
            report.IsTrue(plane, "lands", landing.HasStopped);
            report.AtMost(plane, "sink", landing.Sink, 1.5);
            report.AssertAllPassed();
        }

        /// <summary>The flaps go in on the way up, and out again for the next try.</summary>
        [PlaneTheory]
        [InlineData(false)]
        [InlineData(true)]
        public void F1_GoAroundWithFlaps(bool far)
        {
            var report = new ScenarioReport(_output, $"F1 go-around far {far}");
            Plane plane = FlapTests.AirlinerWithFlaps();
            Landing landing = OnFinal(plane, far, MakeRunway(far));
            bool wereIn = false;
            landing.Fly(report, each =>
            {
                bool isLow = each.Procedure.Phase == LandingPhase.FINAL && each.Flight.Simulator.Wheels!.LowestHeight < 50;
                if (isLow && each.Procedure.GoArounds == 0)
                    each.Procedure.GoAround();
                wereIn |= each.Procedure.GoArounds > 0 && !plane.FlapsOut;
            });

            report.Line(plane, landing.Describe());
            landing.CheckAll(report);
            report.IsTrue(plane, "one go-around", landing.Procedure.GoArounds == 1);
            report.IsTrue(plane, "went in", wereIn);
            report.IsTrue(plane, "out at the end", plane.FlapsOut);
            report.AtMost(plane, "sinks in the go-around", -landing.LowestInGoAround, 0);
            report.AssertAllPassed();
        }
    }
}
