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
        ///     The pitch program of a pad start (AscentProblem.PitchoverDirection and OffsetDirection): the thrust is turned about
        ///     one horizontal axis, the one across the kick's heading where the pitchover starts, by an offset that grows
        ///     linearly through the pitchover to the kick, ΔΘ, from a direction moving from straight up to the velocity relative
        ///     to the surface, and decays from the kick in the gravity turns after it as exp(-t /
        ///     AscentProblem.PITCH_OFFSET_DECAY_TIME), from that velocity.  The thrust is continuous from the vertical rise
        ///     through the gravity turns, it leaves straight up at the heading the rise is flown at (Solution.PitchoverHeading),
        ///     and the gravity turn never heads away from the kick.  A steered burn's thrust is continuous at its nodes
        ///     (SolutionBuilder.MarchControl).  The largest errors are logged before anything is checked, with ΔΘ, the offset
        ///     left at the handover, how far the velocity has drifted off straight up at the top of the rise, the heading the
        ///     pitchover ends at, and how far a steered burn's thrust strays from unit length.
        /// </summary>
        public static void ShouldFollowThePlan(Solution solution)
        {
            double rampError = 0, decayError = 0, axisError = 0, turnJump = 0, headingAway = 0, nodeJump = 0, offUnit = 0, burnJump = double.NaN;
            double kick = double.NaN, handover = double.NaN, riseTurn = double.NaN, riseDrift = double.NaN, tiltHeading = 0, endHeading = double.NaN;

            int pitchover = solution.FirstSolved;
            if (pitchover < solution.Segments && solution.Phases[pitchover].Pitchover)
            {
                double t0 = solution.StartTime(pitchover);
                double tpo = solution.EndTime(pitchover);
                double tc = AscentProblem.PITCH_OFFSET_DECAY_TIME / (solution.Normalized ? solution.Scale.TimeScale : 1);

                V3 up = solution.State(pitchover, t0).R.normalized;
                V3 axis = solution.PitchoverOffset.normalized;
                double kickHeading = Astro.ECIToPitchHeading(up, V3.Cross(axis, up)).heading;

                // the heading the thrust leaves straight up in, which the rise and the pitchover's first instant are flown at
                double tilted = Astro.ECIToPitchHeading(up, solution.State(pitchover, t0 + 1e-7 * (tpo - t0)).U).heading;
                tiltHeading = Math.Abs(ClampPi(tilted - solution.PitchoverHeading));
                endHeading = ClampPi(Astro.ECIToPitchHeading(up, solution.State(pitchover, tpo).U).heading - kickHeading);
                kick = Offset(solution, pitchover, tpo, axis, ref axisError);
                InterpolantLayout top = solution.State(pitchover, t0);
                riseTurn = V3.Angle(top.U, up);
                riseDrift = V3.Angle(solution.Aero.SurfaceVelocity(top.R, top.V), up);

                foreach (double t in SampleTimes(solution, pitchover))
                {
                    double s = (t - t0) / (tpo - t0);
                    InterpolantLayout x = solution.State(pitchover, t);
                    V3 along = ((1 - s) * up + s * solution.Aero.SurfaceVelocity(x.R, x.V).normalized).normalized;
                    rampError = Math.Max(rampError, (x.U.normalized - Q3.AngleAxis(s * kick, axis) * along).magnitude);
                }

                for (int p = pitchover + 1; p < solution.Segments && solution.Phases[p].ZeroLift; p++)
                {
                    double start = solution.StartTime(p);
                    turnJump = Math.Max(turnJump, (solution.State(p - 1, start).U - solution.State(p, start).U).magnitude);

                    foreach (double t in SampleTimes(solution, p))
                    {
                        double offset = Offset(solution, p, t, axis, ref axisError);
                        decayError = Math.Max(decayError, Math.Abs(offset - kick * Math.Exp(-(t - tpo) / tc)));

                        InterpolantLayout x = solution.State(p, t);
                        double heading = Astro.ECIToPitchHeading(x.R, x.U).heading;
                        headingAway = Math.Max(headingAway, Math.Abs(ClampPi(heading - kickHeading)));
                    }

                    handover = Offset(solution, p, solution.EndTime(p), axis, ref axisError);
                }

                // a steered burn after the pitchover (in vacuum) is tied to its thrust at its first collocation point, and
                // extrapolated from there to its start (SolutionBuilder.MarchControl)
                if (pitchover + 1 < solution.Segments && Steered(solution.Phases[pitchover + 1]))
                    burnJump = (solution.State(pitchover, tpo).U - solution.State(pitchover + 1, tpo).U).magnitude;
            }

            for (int p = solution.FirstSolved; p < solution.Segments; p++)
            {
                Phase phase = solution.Phases[p];
                double t0 = solution.StartTime(p);
                double tf = solution.EndTime(p);

                if (!Steered(phase) || tf <= t0)
                    continue;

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

            Logger.Print($"thrust direction: kick {Rad2Deg(kick):F3}° from the surface velocity, {Rad2Deg(handover):E2}° left at the handover, " +
                $"the pitchover starting {Rad2Deg(riseTurn):E2}° from straight up with the velocity {Rad2Deg(riseDrift):E2}° from it; errors " +
                $"{rampError:E2} in the pitchover's ramp, {decayError:E2} " +
                $"in the gravity turn's decay, {axisError:E2} off its axis; jumping {turnJump:E2} into the gravity turn, {burnJump:E2} into a " +
                $"steered burn after the pitchover; leaving straight up {Rad2Deg(tiltHeading):E2}° from PitchoverHeading, ending the " +
                $"pitchover {Rad2Deg(endHeading):F2}° from the kick's heading; heading up to " +
                $"{Rad2Deg(headingAway):F1}° from the kick's; steered thrust jumping {nodeJump:E2} at its nodes and off unit length by up to " +
                $"{offUnit:E2}");

            if (!double.IsNaN(riseTurn))
                riseTurn.ShouldBeZero(1e-9);
            rampError.ShouldBeZero(1e-9);
            decayError.ShouldBeZero(1e-9);
            axisError.ShouldBeZero(1e-9);
            turnJump.ShouldBeZero(1e-6);
            tiltHeading.ShouldBeZero(1e-5);
            Assert.InRange(headingAway, 0, Math.PI / 2);
            nodeJump.ShouldBeZero(1e-6);
        }

        // The angle the thrust of phase p at t is turned from the velocity relative to the surface about axis, positive away
        // from straight up, toward the kick, from their parts across the axis.  A turn about the axis leaves the parts along it
        // as they are: axisError takes how far they differ.
        private static double Offset(Solution solution, int p, double t, V3 axis, ref double axisError)
        {
            InterpolantLayout x = solution.State(p, t);
            V3 v = solution.Aero.SurfaceVelocity(x.R, x.V).normalized;
            V3 u = x.U.normalized;
            V3 a = axis.normalized;

            axisError = Math.Max(axisError, Math.Abs(V3.Dot(u, a) - V3.Dot(v, a)));

            V3 vAcross = v - V3.Dot(v, a) * a;
            V3 uAcross = u - V3.Dot(u, a) * a;
            return Math.Atan2(V3.Dot(V3.Cross(vAcross, uAcross), a), V3.Dot(vAcross, uAcross));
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
