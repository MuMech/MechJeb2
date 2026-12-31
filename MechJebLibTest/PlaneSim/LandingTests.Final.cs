/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes.Procedures;
using Xunit;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    public partial class LandingTests
    {
        /// <summary>The final that is searched for obstacles is the one the plane then flies.</summary>
        [PlaneFact]
        public void L11_FliesTheFinalItAnnounces()
        {
            const double NEAREST = 500;
            const double ALLOWED = 12;

            var report = new ScenarioReport(_output, "L11");
            foreach (Plane plane in ScenarioReport.PoweredPlanes(false))
            {
                Landing landing = OnFinal(plane, false, MakeRunway(false), 15000);
                double farthestOff = 0;
                double longest = 0;
                landing.Fly(report, now =>
                {
                    double before = -now.Runway.Along(now.Flight.Simulator.Place);
                    longest = Max(longest, now.Procedure.FinalLeft);
                    bool isSteady = now.Procedure.Phase == LandingPhase.FINAL && now.Flight.Simulator.Time > 20 && before > NEAREST;
                    if (isSteady)
                        farthestOff = Max(farthestOff, Abs(now.Flight.Simulator.Height - now.Procedure.HeightOnFinal(-before)));
                });
                report.Line(plane, $"off by {farthestOff:F1} m, longest final {longest:F0} m, left at the end {landing.Procedure.FinalLeft:F0} m");
                report.AtMost(plane, "height off the final", farthestOff, ALLOWED);
                report.IsTrue(plane, "the final is longer than 5 km", longest > 5000);
                report.IsTrue(plane, "nothing is left of it on the runway", landing.Procedure.FinalLeft == 0);
            }

            report.AssertAllPassed();
        }
    }
}
