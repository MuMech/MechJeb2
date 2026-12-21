/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Collections.Generic;
using MechJebLib.Primitives;
using static System.Math;

namespace MechJebLib.Control
{
    /// <summary>
    ///     One gimbal as stock's ModuleGimbal sees it, every vector in the frame of the vessel's reference transform (x pitch, y
    ///     the vessel's long axis and roll, z yaw), positions from that transform's origin.
    /// </summary>
    public struct GimbalSquareInput
    {
        /// <summary>The gimbal transform's position.</summary>
        public V3 Position;

        /// <summary>The gimbal transform's local x, y and z axes at rest.</summary>
        public V3 X, Y, Z;

        /// <summary>The direction of the engine's force, and its size (any unit: only ratios are taken).</summary>
        public V3 ThrustDirection;

        public double Thrust;

        /// <summary>The ranges in degrees, the gimbal limiter already applied.</summary>
        public double RangeXP, RangeXN, RangeYP, RangeYN;

        public double XMult, YMult;
        public bool EnablePitch, EnableYaw, EnableRoll;
        public double MinRollOffset;
    }

    /// <summary>
    ///     Stock clamps each gimbal's deflection on its own two axes (ModuleGimbal.GimbalRotation): a square in the gimbal's
    ///     frame. On an engine turned about its thrust axis that square is turned too, so pitch and yaw asked together saturate
    ///     it and each gets less torque than it gets alone. These say how far each gimbal is turned and how much pitch and yaw
    ///     torque that leaves.
    /// </summary>
    public static class GimbalSquare
    {
        private static readonly V3[] _axes = { V3.xaxis, V3.yaxis, V3.zaxis, -V3.xaxis, -V3.yaxis, -V3.zaxis };

        /// <summary>
        ///     The rotation about <paramref name="normal" /> (the gimbal's z, its clamp's normal) that puts the gimbal's
        ///     <paramref name="x" /> axis on the nearest vessel axis, between -45° and 45°: the smallest turn, so each gimbal axis
        ///     stays on the vessel axis it is nearest to and keeps its own range there. Rotating a vector v by the angle a about n
        ///     is v cos a + (n × v) sin a, which is Unity's Quaternion.AngleAxis. False when the normal is more than
        ///     <paramref name="toleranceDeg" /> off every vessel axis: such a square can't be lined up by a turn about it.
        /// </summary>
        public static bool AlignAngle(V3 x, V3 normal, double toleranceDeg, out double angleDeg)
        {
            angleDeg = 0;
            V3 n = normal.normalized;

            double best = -1;
            foreach (V3 a in _axes)
                best = Max(best, V3.Dot(a, n));
            if (best < Cos(toleranceDeg * PI / 180)) return false;

            V3 xIn = (x - V3.Dot(x, n) * n).normalized;
            V3 side = V3.Cross(n, xIn);
            double bestAbs = double.MaxValue;
            foreach (V3 a in _axes)
            {
                V3 t = a - V3.Dot(a, n) * n;
                if (t.magnitude < 0.5) continue; // the axis along the normal
                double angle = Atan2(V3.Dot(side, t), V3.Dot(xIn, t)) * 180 / PI;
                if (Abs(angle) < bestAbs)
                {
                    bestAbs = Abs(angle);
                    angleDeg = angle;
                }
            }

            return true;
        }

        /// <summary>
        ///     The turn about the gimbal's z, between -45° and 45°, that keeps the most pitch and yaw torque asked together
        ///     (<see cref="PitchYawFraction" /> of this gimbal alone), for a gimbal whose normal is off every vessel axis (an engine
        ///     canted outward): pitch and yaw then reach its square along their projections on its plane, which a turn can't put
        ///     both on its axes. The smallest such turn when several keep as much; the same convention as <see cref="AlignAngle" />.
        ///     0 when the gimbal gives no pitch or yaw torque.
        /// </summary>
        public static double BestTurn(GimbalSquareInput g, V3 com)
        {
            var one = new GimbalSquareInput[1];

            double Kept(double deg)
            {
                one[0] = Turned(g, deg);
                double f = PitchYawFraction(one, com);
                return double.IsNaN(f) ? 0 : f;
            }

            // the square repeats every 90°: a 1° sweep, then a golden-section search around the best step
            double best = 0, kept = Kept(0);
            for (int deg = -45; deg <= 45; deg++)
            {
                double k = Kept(deg);
                if (k > kept + 1e-9 || (k > kept - 1e-9 && Abs(deg) < Abs(best)))
                {
                    best = deg;
                    kept = k;
                }
            }

            double lo = best - 1, hi = best + 1;
            const double GOLD = 0.6180339887498949;
            double a = hi - GOLD * (hi - lo), b = lo + GOLD * (hi - lo), ka = Kept(a), kb = Kept(b);
            while (hi - lo > 1e-4)
                if (ka >= kb)
                {
                    hi = b;
                    b  = a;
                    kb = ka;
                    a  = hi - GOLD * (hi - lo);
                    ka = Kept(a);
                }
                else
                {
                    lo = a;
                    a  = b;
                    ka = kb;
                    b  = lo + GOLD * (hi - lo);
                    kb = Kept(b);
                }

            double found = (lo + hi) / 2;
            return Kept(found) > kept + 1e-9 ? found : best;
        }

        /// <summary>The gimbal turned by <paramref name="deg" /> about its z: x and y as <see cref="AlignAngle" /> turns them.</summary>
        public static GimbalSquareInput Turned(GimbalSquareInput g, double deg)
        {
            double a = deg * PI / 180, c = Cos(a), s = Sin(a);
            V3 n = g.Z.normalized;
            g.X = g.X * c + V3.Cross(n, g.X) * s + n * V3.Dot(n, g.X) * (1 - c);
            g.Y = g.Y * c + V3.Cross(n, g.Y) * s + n * V3.Dot(n, g.Y) * (1 - c);
            return g;
        }

        /// <summary>
        ///     The torque the gimbals give for the command <paramref name="pyr" /> (pitch, roll, yaw in x, y, z, each -1..1), as
        ///     stock deflects them: the sign flip for a gimbal above the CoM, roll added on x and z by the gimbal's side, the
        ///     clamp on the gimbal's own axes, then the ranges. Small angles: the force turns by the deflection, and the torque is
        ///     r × that change, r from <paramref name="com" />. Same frame as the inputs, x pitch, y roll, z yaw.
        /// </summary>
        public static V3 Torque(IReadOnlyList<GimbalSquareInput> gimbals, V3 com, V3 pyr)
        {
            V3 sum = V3.zero;
            for (int i = 0; i < gimbals.Count; i++)
            {
                GimbalSquareInput g = gimbals[i];
                var command = new V3(g.EnablePitch ? pyr.x : 0, g.EnableRoll ? pyr.y : 0, g.EnableYaw ? pyr.z : 0);

                double sign = com.y < g.Position.y ? -1 : 1;
                command.x *= sign;
                command.z *= sign;
                if (command.y != 0 && g.EnableRoll)
                {
                    if (g.Position.x > g.MinRollOffset) command.x += command.y;
                    else if (g.Position.x < -g.MinRollOffset) command.x -= command.y;
                    if (g.Position.z > g.MinRollOffset) command.z += command.y;
                    else if (g.Position.z < -g.MinRollOffset) command.z -= command.y;
                }

                double lx = Clamp(V3.Dot(command, g.X), -1, 1);
                double ly = Clamp(V3.Dot(command, g.Y), -1, 1);
                double ax = lx * (lx > 0 ? g.RangeXP : g.RangeXN) * PI / 180;
                double ay = ly * (ly > 0 ? g.RangeYP : g.RangeYN) * PI / 180;

                V3 turn = ax * g.XMult * g.X + ay * g.YMult * g.Y;
                V3 force = g.Thrust * V3.Cross(turn, g.ThrustDirection);
                sum += V3.Cross(g.Position - com, force);
            }

            return sum;
        }

        /// <summary>
        ///     The pitch and yaw torque left when both are asked at full together, against each asked alone: the lower of the two
        ///     ratios, for the worst of the four sign pairs. 1 when the squares are lined up with pitch and yaw. Roll is left out,
        ///     since stock adds it on the same axes whatever the alignment. An axis no gimbal turns about counts as 1; NaN when
        ///     neither has any torque.
        /// </summary>
        public static double PitchYawFraction(IReadOnlyList<GimbalSquareInput> gimbals, V3 com)
        {
            double pitchAlone = Torque(gimbals, com, V3.xaxis).x;
            double yawAlone = Torque(gimbals, com, V3.zaxis).z;
            bool pitch = Abs(pitchAlone) > 1e-9, yaw = Abs(yawAlone) > 1e-9;
            if (!pitch && !yaw) return double.NaN;

            double worst = 1;
            for (int sp = -1; sp <= 1; sp += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                V3 both = Torque(gimbals, com, new V3(sp, 0, sy));
                if (pitch) worst = Min(worst, both.x / (sp * pitchAlone));
                if (yaw) worst = Min(worst, both.z / (sy * yawAlone));
            }

            return worst;
        }

        private static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;
    }
}
