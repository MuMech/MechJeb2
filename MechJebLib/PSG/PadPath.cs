/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Functions;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using static System.Math;

namespace MechJebLib.PSG
{
    /// <summary>
    ///     The path a Solution computed on the ground plans from the top of its vertical rise to where guidance takes over: its
    ///     pitchover and its zero-lift gravity turn (Solution.PathPhase).  Guidance flies it by the vessel's speed relative to
    ///     the surface rather than by the clock, with no optimizer: at each speed it flies the pitch, heading and throttle the
    ///     plan has at that speed, so a vessel ahead of or behind the plan's clock still follows its path, and it hands over to
    ///     guidance at the plan's speed there.  The speed is |v - ω × r| with the Solution's ω (AeroModel.SurfaceVelocity), which
    ///     a vacuum Solution has none of: there it is the inertial speed.  Either grows all along the path.  Neither the speeds
    ///     nor the angles, which are local, change as RotateToLaunchSite turns the Solution about the pole.
    /// </summary>
    public sealed class PadPath
    {
        // samples of each phase of the path, its ends included
        private const int SAMPLES = 64;

        private readonly Solution _solution;

        // the plan's speed at each sampled time, every sample faster than the one before it
        private readonly double[] _speed;
        private readonly double[] _time;

        /// <summary>The pitchover, the path's first phase: the Solution's first after its vertical rise.</summary>
        public int PitchoverPhase { get; }

        /// <summary>The MET the pitchover ends at, in the plan.</summary>
        public double PitchoverEnd => _solution.EndTime(PitchoverPhase);

        /// <summary>The last phase of the path: the last of the gravity turn, or the pitchover in a vacuum.</summary>
        public int HandoverPhase { get; }

        /// <summary>The MET guidance takes over at, in the plan: the end of the path.</summary>
        public double HandoverTime => _solution.EndTime(HandoverPhase);

        /// <summary>The plan's speed where guidance takes over, the end of the path.</summary>
        public double HandoverSpeed => _speed[_speed.Length - 1];

        /// <summary>The path has a gravity turn after the pitchover.</summary>
        public bool HasGravityTurn => HandoverPhase > PitchoverPhase;

        /// <summary>
        ///     The plan's speed where the pitchover starts, the top of the vertical rise: the vessel flies straight up until it
        ///     reaches it, so the pitchover starts where its ramp does, whether the vessel is ahead of the plan or behind it.
        /// </summary>
        public double PitchoverSpeed => _speed[0];

        /// <summary>
        ///     The heading (radians) the rise and the pitchover's first instant, straight up, are flown at: the one its thrust
        ///     leaves straight up in (Solution.PitchoverHeading).
        /// </summary>
        public double PitchoverHeading => _solution.PitchoverHeading;

        private PadPath(Solution solution, int pitchoverPhase, int handoverPhase, double[] speed, double[] time)
        {
            _solution = solution;
            PitchoverPhase = pitchoverPhase;
            HandoverPhase = handoverPhase;
            _speed = speed;
            _time = time;
        }

        /// <summary>
        ///     The path of a Solution in SI units, or null for one with no pitchover (one computed in flight).  The path is the
        ///     pitchover, the first phase after the vertical rise (Solution.FirstSolved), and the zero-lift phases straight after
        ///     it.
        /// </summary>
        public static PadPath? From(Solution solution)
        {
            Check.False(solution.Normalized, "the pad path flies a DeNormalized() Solution");

            int pitchover = solution.FirstSolved;
            if (solution.Segments <= pitchover || !solution.Phases[pitchover].Pitchover)
                return null;

            Check.Finite(solution.PitchoverHeading, "the PitchoverHeading of a Solution with a pitchover");

            int last = pitchover;
            while (last + 1 < solution.Segments && solution.Phases[last + 1].ZeroLift)
                last++;

            var speed = new List<double>();
            var time = new List<double>();

            for (int p = pitchover; p <= last; p++)
            {
                double t0 = solution.StartTime(p);
                double t1 = solution.EndTime(p);

                for (int i = 0; i <= SAMPLES; i++)
                {
                    double t = t0 + (t1 - t0) * i / SAMPLES;
                    InterpolantLayout x = solution.State(p, t);
                    double s = solution.Aero.SurfaceVelocity(x.R, x.V).magnitude;

                    // a dip (a phase boundary's rounding) would make the speed name two times: keep the first
                    if (speed.Count > 0 && s <= speed[speed.Count - 1])
                        continue;

                    speed.Add(s);
                    time.Add(t);
                }
            }

            return new PadPath(solution, pitchover, last, speed.ToArray(), time.ToArray());
        }

        /// <summary>The speed the path is keyed on, of a vessel at r with velocity v (in the Solution's frame).</summary>
        public double Speed(V3 r, V3 v) => _solution.Aero.SurfaceVelocity(r, v).magnitude;

        /// <summary>The plan's MET where it has this speed, held at the path's ends.</summary>
        public double TimeAt(double speed)
        {
            int n = _speed.Length;
            if (n == 1 || speed <= _speed[0])
                return _time[0];
            if (speed >= _speed[n - 1])
                return _time[n - 1];

            // the last sample no faster than speed
            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_speed[mid] <= speed)
                    lo = mid;
                else
                    hi = mid;
            }

            double f = (speed - _speed[lo]) / (_speed[hi] - _speed[lo]);
            return _time[lo] + f * (_time[hi] - _time[lo]);
        }

        /// <summary>
        ///     What to fly at this speed: the plan's pitch and heading (radians) and KSP throttle there.  The pitchover's first
        ///     instant is straight up, with no heading of its own, and flies the heading its thrust leaves straight up in
        ///     (Solution.PitchoverHeading), which the plan's heading moves on from, so the heading flown is continuous.
        /// </summary>
        public (double pitch, double heading, double throttle) At(double speed, double engineMinThrottle)
        {
            double t = TimeAt(speed);
            int p = PhaseAt(t);

            InterpolantLayout x = _solution.State(p, t);
            (double pitch, double heading) = Astro.ECIToPitchHeading(x.R, x.U);

            if (p == PitchoverPhase && !(t > _solution.StartTime(p)))
                heading = PitchoverHeading;

            (_, double throttle) = _solution.InertialGuidance(p, t, engineMinThrottle);

            return (pitch, heading, throttle);
        }

        // the phase of the path at plan time t
        private int PhaseAt(double t)
        {
            for (int p = PitchoverPhase; p < HandoverPhase; p++)
                if (t < _solution.EndTime(p))
                    return p;
            return HandoverPhase;
        }
    }
}
