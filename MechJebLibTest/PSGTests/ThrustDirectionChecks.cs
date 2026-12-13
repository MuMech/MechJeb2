/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.PSG;
using MechJebLib.Utils;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.PSGTests
{
    /// <summary>
    ///     The thrust direction a solved Solution gives guidance at every time, not only at its collocation points: the ends of
    ///     its nodes, and the ends of its phases, are where a control known only at the collocation points has to be
    ///     extrapolated to.
    /// </summary>
    internal static class ThrustDirectionChecks
    {
        /// <summary>
        ///     On the pitchover the thrust is its ramp from straight up to the kick (AscentProblem.PitchoverDirection), and on
        ///     the zero-lift gravity turn it is along the velocity relative to the surface, exactly, from end to end, so the
        ///     gravity turn never heads away from the kick.  A steered burn's thrust is continuous at its nodes
        ///     (SolutionBuilder.MarchControl).  Between phases it may jump: the optimizer ties a phase's thrust to the one
        ///     before it at a collocation point, if at all.  The largest errors are logged before anything is checked, and how
        ///     far a steered burn's thrust strays from unit length.
        /// </summary>
        public static void ShouldFollowThePlan(Solution solution)
        {
            double rampError = 0, aoaError = 0, headingAway = 0, nodeJump = 0, offUnit = 0;

            for (int p = solution.FirstSolved; p < solution.Segments; p++)
            {
                Phase phase = solution.Phases[p];
                double t0 = solution.StartTime(p);
                double tf = solution.EndTime(p);

                if (phase.Pitchover)
                {
                    V3 up = solution.State(p, t0).R.normalized;
                    V3 kick = solution.State(p, tf).U.normalized;

                    foreach (double t in SampleTimes(solution, p))
                    {
                        V3 ramp = AscentProblem.PitchoverDirection(up, kick, (t - t0) / (tf - t0));
                        rampError = Math.Max(rampError, (solution.State(p, t).U - ramp).magnitude);
                    }
                }
                else if (phase.ZeroLift)
                {
                    foreach (double t in SampleTimes(solution, p))
                    {
                        InterpolantLayout x = solution.State(p, t);
                        aoaError = Math.Max(aoaError, solution.Aero.AngleOfAttack(x.R, x.V, x.U));
                        if (!double.IsNaN(solution.PitchoverHeading))
                        {
                            double heading = Astro.ECIToPitchHeading(x.R, x.U).heading;
                            headingAway = Math.Max(headingAway, Math.Abs(ClampPi(heading - solution.PitchoverHeading)));
                        }
                    }
                }
                else if (Steered(phase) && tf > t0)
                {
                    var nodes = new List<double>();
                    solution.NodeBoundaries(p, nodes);
                    double delta = 1e-9 * (tf - t0);

                    for (int i = 1; i < nodes.Count - 1; i++)
                    {
                        V3 left = solution.State(p, nodes[i] - delta).U;
                        V3 right = solution.State(p, nodes[i] + delta).U;
                        nodeJump = Math.Max(nodeJump, (left - right).magnitude);
                    }

                    foreach (double t in SampleTimes(solution, p))
                        offUnit = Math.Max(offUnit, Math.Abs(solution.State(p, t).U.magnitude - 1));
                }
            }

            Logger.Print($"thrust direction: pitchover ramp error {rampError:E2}, gravity turn angle of attack {Rad2Deg(aoaError):E2}°, " +
                $"gravity turn heading up to {Rad2Deg(headingAway):F1}° from the kick's, steered thrust jumping {nodeJump:E2} at its nodes and " +
                $"off unit length by up to {offUnit:E2}");

            rampError.ShouldBeZero(1e-9);
            aoaError.ShouldBeZero(1e-9);
            Assert.InRange(headingAway, 0, Math.PI / 2);
            nodeJump.ShouldBeZero(1e-6);
        }

        // a burn with a control at each collocation point
        private static bool Steered(Phase phase) => !phase.FixedControl && !phase.NoControl && !phase.Coast;

        // each node's ends, collocation points and the halfway points between them, in phase p
        private static IEnumerable<double> SampleTimes(Solution solution, int p)
        {
            var times = new List<double>();
            solution.NodeBoundaries(p, times);
            solution.Knots(p, times);
            times.Sort();

            for (int i = 0; i < times.Count; i++)
            {
                yield return times[i];
                if (i + 1 < times.Count)
                    yield return 0.5 * (times[i] + times[i + 1]);
            }
        }
    }
}
