/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Control;
using MechJebLib.Primitives;
using Xunit;

namespace MechJebLibTest.ControlTests
{
    public class GimbalSquareTests
    {
        // v turned by the angle about n, as Unity's Quaternion.AngleAxis does it
        private static V3 Turn(V3 v, V3 n, double deg)
        {
            double a = deg * Math.PI / 180;
            return Math.Cos(a) * v + Math.Sin(a) * V3.Cross(n, v) + (1 - Math.Cos(a)) * V3.Dot(n, v) * n;
        }

        // An engine 5 m below the reference, at radius r and angle phi about the long axis (y), its gimbal frame turned with it
        // as radial symmetry turns it, plus an extra clock turn about its thrust axis.
        private static GimbalSquareInput Engine(double phi, double r, double clock = 0)
        {
            V3 y = V3.yaxis;
            V3 position = Turn(new V3(r, -5, 0), y, phi);
            return new GimbalSquareInput
            {
                Position = position,
                X = Turn(Turn(V3.xaxis, y, phi), y, clock),
                Y = Turn(Turn(V3.zaxis, y, phi), y, clock),
                Z = -y,
                ThrustDirection = y,
                Thrust = 1,
                RangeXP = 3, RangeXN = 3, RangeYP = 3, RangeYN = 3,
                XMult = 1, YMult = 1,
                EnablePitch = true, EnableYaw = true, EnableRoll = true,
                MinRollOffset = 0.1
            };
        }

        // Kerbal X's first stage: six boosters at 60° steps, 2.5 m out, and the core engine
        private static List<GimbalSquareInput> KerbalX()
        {
            var list = new List<GimbalSquareInput> { Engine(0, 0) };
            for (int i = 0; i < 6; i++) list.Add(Engine(60 * i, 2.5));
            return list;
        }

        [Fact]
        public void AlignAngleIsTheSmallestTurnOntoAnAxis()
        {
            V3 n = -V3.yaxis;
            foreach (double clock in new[] { 0.0, 10, 30, 44, 60, 100, -60, -170 })
            {
                V3 x = Turn(V3.xaxis, n, clock);
                Assert.True(GimbalSquare.AlignAngle(x, n, 1, out double angle));
                Assert.InRange(angle, -45.0000001, 45.0000001);

                V3 turned = Turn(x, n, angle);
                double onAxis = Math.Max(Math.Abs(turned.x), Math.Abs(turned.z));
                Assert.Equal(1, onAxis, 9);
            }
        }

        [Fact]
        public void AlignAngleRefusesACantedNormal()
        {
            V3 n = Turn(V3.yaxis, V3.xaxis, 5);
            Assert.False(GimbalSquare.AlignAngle(V3.xaxis, n, 1, out _));
            Assert.True(GimbalSquare.AlignAngle(V3.xaxis, n, 6, out _));
        }

        [Fact]
        public void AnAlignedGimbalKeepsAllItsTorque()
        {
            Assert.Equal(1, GimbalSquare.PitchYawFraction(new[] { Engine(0, 2.5) }, V3.zero), 9);
            Assert.Equal(1, GimbalSquare.PitchYawFraction(new[] { Engine(90, 2.5) }, V3.zero), 9);
        }

        [Fact]
        public void AGimbalAt45DegreesKeepsOneOverRootTwo()
        {
            // pitch + yaw is (√2, 0) on its axes, clipped to (1, 0): each vessel axis gets 1/√2
            Assert.Equal(1 / Math.Sqrt(2), GimbalSquare.PitchYawFraction(new[] { Engine(45, 0) }, V3.zero), 9);
        }

        [Fact]
        public void KerbalXLosesTorqueAndAlignmentGivesItBack()
        {
            List<GimbalSquareInput> engines = KerbalX();
            double before = GimbalSquare.PitchYawFraction(engines, V3.zero);
            Assert.InRange(before, 0.8, 0.97);

            for (int i = 0; i < engines.Count; i++)
            {
                GimbalSquareInput g = engines[i];
                Assert.True(GimbalSquare.AlignAngle(g.X, g.Z, 1, out double angle));
                g.X = Turn(g.X, g.Z, angle);
                g.Y = Turn(g.Y, g.Z, angle);
                engines[i] = g;
            }

            Assert.Equal(1, GimbalSquare.PitchYawFraction(engines, V3.zero), 9);
        }

        [Fact]
        public void AnAboveCoMGimbalFlipsButKeepsTheRatio()
        {
            GimbalSquareInput g = Engine(45, 0);
            g.Position = new V3(0, 5, 0);
            Assert.Equal(1 / Math.Sqrt(2), GimbalSquare.PitchYawFraction(new[] { g }, V3.zero), 9);
        }

        // Engine(), its whole frame canted outward by the angle, about the tangent of its circle (a tank tilted out)
        private static GimbalSquareInput Canted(double phi, double r, double cant, double clock = 0)
        {
            GimbalSquareInput g = Engine(phi, r, clock);
            V3 tangent = Turn(V3.zaxis, V3.yaxis, phi);
            g.X               = Turn(g.X, tangent, cant);
            g.Y               = Turn(g.Y, tangent, cant);
            g.Z               = Turn(g.Z, tangent, cant);
            g.ThrustDirection = Turn(g.ThrustDirection, tangent, cant);
            return g;
        }

        private static double Kept(GimbalSquareInput g) => GimbalSquare.PitchYawFraction(new[] { g }, V3.zero);

        [Fact]
        public void ACantedEngineInLineWithAnAxisIsAlreadyAtItsBestTurn()
        {
            foreach (double phi in new[] { 0.0, 90, 180, -90 })
            {
                GimbalSquareInput g = Canted(phi, 2, 22);
                Assert.False(GimbalSquare.AlignAngle(g.X, g.Z, 1, out _));
                Assert.Equal(0, GimbalSquare.BestTurn(g, V3.zero), 3);
                Assert.Equal(1, Kept(g), 6);
            }
        }

        [Fact]
        public void ACantedEngineTurnedAboutItsAxisIsTurnedBack()
        {
            foreach (double clock in new[] { 20.0, -30, 40 })
            {
                GimbalSquareInput g = Canted(90, 2, 22, clock);
                Assert.True(Kept(g) < 0.99);
                double turn = GimbalSquare.BestTurn(g, V3.zero);
                // the clock turned it about +y, the gimbal's z is -y: the turn back about z is +clock
                Assert.Equal(clock, turn, 2);
                Assert.Equal(1, Kept(GimbalSquare.Turned(g, turn)), 6);
            }
        }

        [Fact]
        public void ACantedEngineOffTheAxesGetsTheTurnThatKeepsTheMost()
        {
            // at 30° round, pitch and yaw don't reach its plane at right angles: no turn keeps everything, the best keeps the most
            GimbalSquareInput g = Canted(30, 2, 22);
            double turn = GimbalSquare.BestTurn(g, V3.zero);
            Assert.InRange(turn, -45.0, 45.0);
            double best = Kept(GimbalSquare.Turned(g, turn));
            for (int deg = -45; deg <= 45; deg++)
                Assert.True(best >= Kept(GimbalSquare.Turned(g, deg)) - 1e-9, $"{deg}° keeps more than the best turn {turn:F3}°");
        }

        [Fact]
        public void NoGimbalGivesNaN()
        {
            Assert.True(double.IsNaN(GimbalSquare.PitchYawFraction(new GimbalSquareInput[0], V3.zero)));
        }
    }
}
