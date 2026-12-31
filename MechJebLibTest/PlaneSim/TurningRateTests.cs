/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.Planes;
using MechJebLib.Primitives;
using Xunit;
using static MechJebLib.Utils.Statics;
using static System.Math;

namespace MechJebLibTest.PlaneSim
{
    public class TurningRateTests
    {
        private const double STEP = 0.02;

        private static readonly V3 _error = Deg2Rad(1) * new V3(0.01, 0.025, -0.02);

        /// <summary>Turns a craft and gives the rate the corrector makes of a measured one with a constant error.</summary>
        private static V3 LastError(System.Func<double, V3> trueRate, double seconds)
        {
            var corrector = new TurningRate();
            Q3 attitude = Q3.identity;
            V3 left = V3.zero;
            for (int i = 0; i * STEP < seconds; i++)
            {
                double time = i * STEP;
                V3 rate = trueRate(time);
                left = corrector.Correct(time, STEP, attitude, rate + _error) - rate;

                V3 turn = trueRate(time + 0.5 * STEP) * STEP;
                double angle = turn.magnitude;
                if (angle > 0)
                    attitude = (attitude * Q3.AngleAxis(angle, turn / angle)).normalized;
            }

            return left;
        }

        [PlaneFact]
        public void AConstantErrorGoesInSteadyFlight()
        {
            V3 left = LastError(time => V3.zero, 20);
            Assert.True(Rad2Deg(left.magnitude) < 0.001, $"left {Rad2Deg(left.magnitude)} deg/s");
        }

        [PlaneFact]
        public void AConstantErrorGoesInATurnThatRolls()
        {
            V3 left = LastError(time => Deg2Rad(1) * new V3(10 * Sin(time), 2 + Cos(2 * time), 1), 20);
            Assert.True(Rad2Deg(left.magnitude) < 0.003, $"left {Rad2Deg(left.magnitude)} deg/s");
        }

        [PlaneFact]
        public void AnAttitudeThatJumpsDoesLittle()
        {
            var corrector = new TurningRate();
            corrector.Correct(0, STEP, Q3.identity, V3.zero);
            V3 after = corrector.Correct(STEP, STEP, Q3.AngleAxis(Deg2Rad(90), new V3(0, 1, 0)), V3.zero);
            Assert.True(Rad2Deg(after.magnitude) < 0.01, $"{Rad2Deg(after.magnitude)} deg/s");
        }
    }
}
