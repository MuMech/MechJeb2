/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Primitives;
using MechJebLib.Throttle;
using Xunit;
using static MechJebLib.Utils.Statics;

namespace MechJebLibTest.ThrottleTests
{
    public class DifferentialThrottleTests
    {
        // an engine at x along the vessel's x axis, thrusting force kN along Unity's up (0, 1, 0): its torque is x × force, about z
        private static DiffEngine Engine(double x, double force = 100, bool locked = false) =>
            new DiffEngine
            {
                ConstantTorque    = V3.zero,
                MaxVariableForce  = new V3(0, force, 0),
                MaxVariableTorque = V3.Cross(new V3(x, 0, 0), new V3(0, force, 0)),
                ThrottleLocked    = locked
            };

        private static List<DiffEngine> TwoSymmetric() => new List<DiffEngine> { Engine(1), Engine(-1) };

        [Fact]
        public void Solve_NoEngines_AllOff()
        {
            var ratios = new double[0];
            Assert.Equal(DifferentialThrottleStatus.ALL_ENGINES_OFF, new DifferentialThrottle().Solve(new List<DiffEngine>(), V3.zero, 1, ratios));
        }

        [Fact]
        public void Solve_OneEngine_MoreRequired()
        {
            double[] ratios = { 0.25 };
            Assert.Equal(DifferentialThrottleStatus.MORE_ENGINES_REQUIRED,
                new DifferentialThrottle().Solve(new List<DiffEngine> { Engine(1) }, V3.zero, 1, ratios));
            Assert.Equal(0.25, ratios[0]); // no ratio written
        }

        [Fact]
        public void Solve_AllLocked_MoreRequired()
        {
            double[] ratios = { 0.25, 0.5 };
            Assert.Equal(DifferentialThrottleStatus.MORE_ENGINES_REQUIRED,
                new DifferentialThrottle().Solve(new List<DiffEngine> { Engine(1, locked: true), Engine(-1, locked: true) }, V3.zero, 1, ratios));
            Assert.Equal(0.25, ratios[0]);
            Assert.Equal(0.5, ratios[1]);
        }

        [Fact]
        public void Solve_NoVariableThrust_SolverFailed()
        {
            double[] ratios = { 0.25, 0.5 };
            Assert.Equal(DifferentialThrottleStatus.SOLVER_FAILED,
                new DifferentialThrottle().Solve(new List<DiffEngine> { Engine(1, 0), Engine(-1, 0) }, V3.zero, 1, ratios));
            Assert.Equal(0.25, ratios[0]);
        }

        [Fact]
        public void Solve_TwoSymmetric_NoTorque_EqualRatios()
        {
            var ratios = new double[2];
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(TwoSymmetric(), V3.zero, 1, ratios));
            Assert.Equal(ratios[0], ratios[1], 6);
            // the interior-point solver stops short of the bound (0.99905 here)
            Assert.InRange(ratios[0], 0.99, 1);
        }

        [Fact]
        public void Solve_TwoSymmetric_PitchDemand_Unequal()
        {
            var ratios = new double[2];
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(TwoSymmetric(), new V3(0, 0, 20), 0.5, ratios));
            Assert.True(Math.Abs(ratios[0] - ratios[1]) > 0.1, $"ratios {ratios[0]} {ratios[1]}");
            Assert.True(ratios[0] > ratios[1]); // engine 0's torque is about +z
            foreach (double r in ratios)
                Assert.InRange(r, -1e-9, 1 + 1e-9);
        }

        [Fact]
        public void Solve_LockedEngine_NaNAndLeftOut()
        {
            var ratios = new double[3];
            var engines = new List<DiffEngine> { Engine(1), Engine(0, locked: true), Engine(-1) };
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(engines, V3.zero, 1, ratios));
            Assert.True(double.IsNaN(ratios[1]));
            Assert.Equal(ratios[0], ratios[2], 6);
        }

        [Fact]
        public void Solve_ZeroThrottle_SolvesAtFullWithNoTorque()
        {
            var ratios = new double[2];
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(TwoSymmetric(), new V3(0, 0, 50), 0, ratios));
            Assert.True(IsFinite(ratios[0]) && IsFinite(ratios[1]));
            Assert.Equal(ratios[0], ratios[1], 6);
        }

        [Fact]
        public void Solve_EngineCountChanges_SolvesAgain()
        {
            var solver = new DifferentialThrottle();
            var ratios = new double[3];
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, solver.Solve(TwoSymmetric(), V3.zero, 1, ratios));
            Assert.Equal(DifferentialThrottleStatus.SUCCESS,
                solver.Solve(new List<DiffEngine> { Engine(1), Engine(0), Engine(-1) }, new V3(0, 0, 20), 0.5, ratios));
            Assert.True(ratios[0] > ratios[2]);
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, solver.Solve(TwoSymmetric(), V3.zero, 1, ratios));
            Assert.Equal(ratios[0], ratios[1], 6);
            Assert.InRange(ratios[0], 0.99, 1);

            // the reused solver answers as a fresh one does on the same inputs
            var fresh = new DifferentialThrottle();
            var freshRatios = new double[3];
            var threeEngines = new List<DiffEngine> { Engine(1), Engine(0), Engine(-1) };
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, solver.Solve(threeEngines, new V3(0, 0, 20), 0.5, ratios));
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, fresh.Solve(threeEngines, new V3(0, 0, 20), 0.5, freshRatios));
            Assert.Equal(freshRatios, ratios);
        }

        // Three engines at x = 1, 0 and -1 under a torque of 20 about z at half throttle: the one nearest +x has the most, as the torque is
        // about +z. The interior-point solver stops short of the bound.
        [Fact]
        public void Solve_ThreeEngines_RatiosMatchGolden()
        {
            var ratios = new double[3];
            var engines = new List<DiffEngine> { Engine(1), Engine(0), Engine(-1) };
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(engines, new V3(0, 0, 20), 0.5, ratios));
            Assert.Equal(0.99998268339083907, ratios[0], 9);
            Assert.Equal(0.99996451581046242, ratios[1], 9);
            Assert.Equal(0.60175285499649434, ratios[2], 9);
        }

        // The QP worked by hand (minimise 0.5 x'Ax + b'x on [0, throttle]): engines at x = 1 and -1, 100 along up, a torque of 20 about z
        // at half throttle. Scales 200 and 2000, thrust to keep 100: the optimum without bounds is (0.6, 0.4), so engine 0 sits on its
        // bound and engine 1 is (0.2475 0.5 - 0.0475) / 0.2525 = 0.30198, a ratio of 0.60396.
        private const double TWO_ENGINE_RATIO = 0.60396039603960394;

        // An engine's constant torque is taken off the torque asked for: +20 about z of constant torque with none asked for is the same
        // solve as -20 asked for with none constant, which favours the engine at x = -1 (its torque is about -z)
        [Fact]
        public void Solve_ConstantTorque_TakenOffTheDemand()
        {
            List<DiffEngine> engines = TwoSymmetric();
            DiffEngine e = engines[0];
            e.ConstantTorque = new V3(0, 0, 20);
            engines[0]       = e;
            var ratios = new double[2];
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(engines, V3.zero, 0.5, ratios));
            Assert.Equal(TWO_ENGINE_RATIO, ratios[0], 3);
            Assert.InRange(ratios[1], 0.999, 1);

            var asked = new double[2];
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(TwoSymmetric(), new V3(0, 0, -20), 0.5, asked));
            Assert.Equal(asked[0], ratios[0], 9);
            Assert.Equal(asked[1], ratios[1], 9);
        }

        // A throttle-locked engine counts in the scales and the thrust to keep. With a locked engine at x = 0 (100 along up, no torque) the
        // scales are 200 and 3000 and the thrust to keep 150: engine 0 on its bound, engine 1 (0.24889 0.5 - 0.04833) / 0.25111 = 0.30310,
        // a ratio of 0.60619 (0.60396 if the locked engine were left out)
        [Fact]
        public void Solve_LockedEngine_CountsInTheScales()
        {
            var engines = new List<DiffEngine> { Engine(1), Engine(0, locked: true), Engine(-1) };
            var ratios = new double[3];
            Assert.Equal(DifferentialThrottleStatus.SUCCESS, new DifferentialThrottle().Solve(engines, new V3(0, 0, 20), 0.5, ratios));
            Assert.InRange(ratios[0], 0.999, 1);
            Assert.True(double.IsNaN(ratios[1]));
            Assert.Equal(0.60619469026548667, ratios[2], 4);

            var two = new double[2];
            new DifferentialThrottle().Solve(TwoSymmetric(), new V3(0, 0, 20), 0.5, two);
            Assert.Equal(TWO_ENGINE_RATIO, two[1], 3);
        }

        // alglib allocates this much per solve on .NET Framework (Release, the two engines and the torque below): 6,400 bytes on the second
        // call, 6,480 on each call after, inside minqpoptimize and minqpresultsbuf. The solver's own buffers are reused.
        private const long ALGLIB_BYTES = 6480;

        [Fact]
        public void Solve_Repeated_AllocatesOnlyAlglibsBytes()
        {
            // ALGLIB_BYTES is alglib's allocation on .NET Framework; Mono's (CI's runtime) can be sized differently
            if (AssertionExtensions.OnMono) return;

            var solver = new DifferentialThrottle();
            List<DiffEngine> engines = TwoSymmetric();
            var ratios = new double[2];
            var torque = new V3(0, 0, 20);
            solver.Solve(engines, torque, 0.5, ratios);
            solver.Solve(engines, torque, 0.5, ratios);

            long bytes = long.MaxValue;
            for (int pass = 0; pass < 3 && bytes > ALGLIB_BYTES; pass++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                solver.Solve(engines, torque, 0.5, ratios);
                bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            }

            Assert.True(bytes <= ALGLIB_BYTES, $"{bytes} bytes against alglib's {ALGLIB_BYTES}");
        }

        [Fact]
        public void DemandedTorque_ScalesTheSwizzledInput()
        {
            V3 t = DifferentialThrottle.DemandedTorque(new V3(0.5, 0.25, -1), new V3(10, 0, 20), 0.8);
            // act.xzy = (0.5, -1, 0.25); torque * 0.8 * 0.5 = (4, 0, 8)
            Assert.Equal(-2, t.x);
            Assert.Equal(0, t.y);
            Assert.Equal(-2, t.z);
        }

        // KSP's Vector3d negates with IL neg, so a zero component comes out as -0, which the demanded torque keeps
        [Fact]
        public void DemandedTorque_ZeroIsNegated()
        {
            V3 t = DifferentialThrottle.DemandedTorque(new V3(0.5, 0.25, 0), new V3(10, 0, 20), 0.8);
            Assert.Equal(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits(t.y));
        }
    }
}
