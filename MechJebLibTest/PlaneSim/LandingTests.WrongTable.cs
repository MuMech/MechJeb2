/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Gliding;
using MechJebLib.Planes.Paths;
using MechJebLib.Planes.Procedures;
using Xunit;

namespace MechJebLibTest.PlaneSim
{
    /// <summary>Landings whose predictions are always a little wrong, in the same direction.</summary>
    public partial class LandingTests
    {
        /// <summary>
        ///     The table lifts a tenth too much, so every landing is predicted to stop earlier than it does.  The plane goes around
        ///     for that once at most, and then lands.
        /// </summary>
        [PlaneTheory]
        [InlineData(1466)]
        [InlineData(1396)]
        [InlineData(1326)]
        public void L25_AWrongTableOnAShortRunway(double length)
        {
            const double LIFT_ERROR = 1.1;

            var report = new ScenarioReport(_output, $"L25 length {length}");
            Plane plane = Fleet.Airliner();
            GlideTable table = SimulatedGlideTable.For(plane, false, 1, LIFT_ERROR);
            Landing landing = OnFinal(plane, false, MakeRunway(false, itsLength: length), table: table);
            landing.Fly(report);

            MechJebLib.Planes.Procedures.Landing procedure = landing.Procedure;
            report.Line(plane, $"warning {procedure.RunwayIsTooShort} | {landing.Describe()}");
            report.IsTrue(plane, "lands", landing.HasStopped);
            report.AtMost(plane, "go-arounds", procedure.GoArounds, 1);
            report.AtMost(plane, "sink", landing.Sink, 1.5);
            bool stopsOnIt = landing.Runway.Along(landing.Flight.Simulator.Place) < length;
            report.IsTrue(plane, "stops on it, or warns", stopsOnIt || procedure.RunwayIsTooShort);

            bool triedAgain = procedure.LastReason == GoAroundReason.CANT_STOP;
            if (triedAgain)
                report.IsTrue(plane, "warns the second time", procedure.RunwayIsTooShort);
            report.AssertAllPassed();
        }

        /// <summary>
        ///     Two tries go wrong for other reasons, and the third for the stop alone.  That was the last one, and the plane lands all
        ///     the same instead of holding for ever.
        /// </summary>
        [PlaneFact]
        public void L25_LandsWhenOnlyTheStopIsWrong()
        {
            const double LENGTH      = 1466;
            const double LIFT_ERROR  = 1.1;
            const int    BROKEN_OFF  = 2;
            const double PUSH_BELOW  = 70;
            const double PUSHED_BY   = 40;

            int pushes = 0;
            var report = new ScenarioReport(_output, "L25 the last try");
            Plane plane = Fleet.Airliner();
            GlideTable table = SimulatedGlideTable.For(plane, false, 1, LIFT_ERROR);
            Landing landing = OnFinal(plane, false, MakeRunway(false, itsLength: LENGTH), table: table);
            landing.Fly(report, now =>
            {
                PlaneSimulator simulator = now.Flight.Simulator;
                bool isLow = now.Procedure.Phase == LandingPhase.FINAL && simulator.Wheels!.LowestHeight < PUSH_BELOW;
                bool isPushed = pushes > now.Procedure.GoArounds;
                if (!isLow || isPushed || pushes >= BROKEN_OFF)
                    return;

                pushes++;
                simulator.Shift(Globe.RightOf(simulator.Place, now.Runway.DirectionAt(simulator.Place)), PUSHED_BY);
            });

            report.Line(plane, $"warning {landing.Procedure.RunwayIsTooShort} | {landing.Describe()}");
            report.IsTrue(plane, "lands", landing.HasStopped);
            report.AtMost(plane, "sink", landing.Sink, 1.5);
            report.IsTrue(plane, "three go-arounds", landing.Procedure.GoArounds == BROKEN_OFF + 1);
            report.IsTrue(plane, "has given up", !landing.Procedure.HasGivenUp);
            report.IsTrue(plane, "the last one for the stop", landing.Procedure.LastReason == GoAroundReason.CANT_STOP);
            report.AssertAllPassed();
        }
    }
}
