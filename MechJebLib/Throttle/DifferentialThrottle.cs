/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;
using MechJebLib.Utils;

namespace MechJebLib.Throttle
{
    // MechJebModuleThrustController.DifferentialThrottleStatus lists the same names in the same order: the module casts one to the other
    public enum DifferentialThrottleStatus { SUCCESS, ALL_ENGINES_OFF, MORE_ENGINES_REQUIRED, SOLVER_FAILED }

    /// <summary>One engine for the differential throttle, in the vessel's frame (Unity's axes: up is (0, 1, 0)).</summary>
    public struct DiffEngine
    {
        /// <summary>The torque the engine gives whatever its throttle.</summary>
        public V3 ConstantTorque;

        /// <summary>The torque the engine adds between its minimum and full thrust.</summary>
        public V3 MaxVariableTorque;

        /// <summary>The force the engine adds between its minimum and full thrust.</summary>
        public V3 MaxVariableForce;

        /// <summary>The engine's throttle can't change (a solid booster): it is left out of the solve.</summary>
        public bool ThrottleLocked;
    }

    /// <summary>
    ///     The differential throttle: a thrust ratio per engine, from a quadratic program that gives the torque asked for while keeping the
    ///     thrust along up that the throttle gives. The solver and its buffers are reused from call to call.
    /// </summary>
    public sealed class DifferentialThrottle
    {
        // the up of the engines' frame, Unity's (V3.up is MechJebLib's)
        private static readonly V3 _up = new V3(0, 1, 0);

        // the indices in the caller's list of the engines in the solve, those not throttle-locked
        private int[] _free = new int[0];

        private double[,] _a     = new double[0, 0];
        private double[]  _b     = new double[0];
        private double[]  _lower = new double[0];
        private double[]  _upper = new double[0];

        // the solver, its solution and its report, made again with the arrays above when the number of engines in the solve changes:
        // alglib's state has a fixed size
        private          alglib.minqpstate? _state;
        private          double[]           _x      = new double[0];
        private readonly alglib.minqpreport _report = new alglib.minqpreport();

        /// <summary>
        ///     Solves for the thrust ratios. On SUCCESS ratios holds one per engine of engines, in order: the engine's thrust limit as a
        ///     fraction of 1, NaN for a throttle-locked engine, which keeps its own. On any other status no ratio is written.
        /// </summary>
        /// <param name="engines">The vessel's engines.</param>
        /// <param name="demandedTorque">The torque the attitude control asks of the differential throttle.</param>
        /// <param name="mainThrottle">The vessel's throttle. At 0 the solve is for full throttle with no torque.</param>
        /// <param name="ratios">Filled with the ratios, at least as long as engines.</param>
        public DifferentialThrottleStatus Solve(IReadOnlyList<DiffEngine> engines, V3 demandedTorque, double mainThrottle, double[] ratios)
        {
            int nbEngines = engines.Count;
            Check.CanContain(ratios, nbEngines);

            V3 torque = demandedTorque;
            if (mainThrottle == 0)
            {
                torque       = V3.zero;
                mainThrottle = 1;
            }

            double torqueScale = 0;
            double forceScale  = 0;
            var    force       = new V3();

            if (_free.Length < nbEngines)
                _free = new int[nbEngines];

            // the scales and the thrust to keep count every engine, the throttle-locked ones too
            int n = 0;
            for (int i = 0; i < nbEngines; i++)
            {
                DiffEngine e = engines[i];
                torque      -= e.ConstantTorque;
                torqueScale += e.MaxVariableTorque.magnitude;

                force      += V3.Dot(mainThrottle * e.MaxVariableForce, _up) * _up;
                forceScale += e.MaxVariableForce.magnitude * 10;

                if (!e.ThrottleLocked)
                    _free[n++] = i;
            }

            if (nbEngines == 0)
                return DifferentialThrottleStatus.ALL_ENGINES_OFF;

            if (nbEngines == 1 || n == 0)
                return DifferentialThrottleStatus.MORE_ENGINES_REQUIRED;

            // No variable torque or force: the matrix would be 0/0 and minqpsetquadraticterm would throw
            if (torqueScale <= 0 || forceScale <= 0)
                return DifferentialThrottleStatus.SOLVER_FAILED;

            if (_b.Length != n || _state == null)
            {
                _a     = new double[n, n];
                _b     = new double[n];
                _lower = new double[n];
                _upper = new double[n];
                _x     = new double[n];
                alglib.minqpcreate(n, out _state);
                alglib.minqpsetalgodensegenipm(_state, 0.0);
            }

            for (int i = 0; i < n; i++)
            {
                DiffEngine ei = engines[_free[i]];
                for (int j = 0; j < n; j++)
                {
                    DiffEngine ej = engines[_free[j]];
                    _a[i, j] = V3.Dot(ei.MaxVariableTorque, ej.MaxVariableTorque) / (torqueScale * torqueScale)
                        + V3.Dot(ei.MaxVariableForce, ej.MaxVariableForce) / (forceScale * forceScale);
                }

                _b[i] = -V3.Dot(ei.MaxVariableTorque, torque) / (torqueScale * torqueScale)
                    - V3.Dot(ei.MaxVariableForce, force) / (forceScale * forceScale);

                _lower[i] = 0;
                _upper[i] = mainThrottle;
            }

            alglib.minqpsetquadraticterm(_state, _a, false);
            alglib.minqpsetlinearterm(_state, _b);
            alglib.minqpsetbc(_state, _lower, _upper);
            alglib.minqpoptimize(_state);
            alglib.minqpresultsbuf(_state, ref _x, _report);

            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(_x[i]))
                    return DifferentialThrottleStatus.SOLVER_FAILED;
            }

            for (int i = 0; i < nbEngines; i++)
                ratios[i] = double.NaN;

            for (int i = 0; i < n; i++)
                ratios[_free[i]] = _x[i] / mainThrottle;

            return DifferentialThrottleStatus.SUCCESS;
        }

        /// <summary>
        ///     The torque the pilot's (or another mod's) pitch, yaw and roll ask of the differential throttle: the controls scale half its
        ///     torque at the throttle. Their order is swapped to the torque's axes (pitch about x, roll about y, yaw about z).
        /// </summary>
        /// <param name="pitchYawRoll">The control state's pitch, yaw and roll.</param>
        /// <param name="diffThrottleTorque">The torque available from the differential throttle at full throttle.</param>
        /// <param name="mainThrottle">The throttle.</param>
        /// <remarks>Negated as 0 - x, as KSP's Vector3d negates, so that a zero has the same sign.</remarks>
        public static V3 DemandedTorque(V3 pitchYawRoll, V3 diffThrottleTorque, double mainThrottle) =>
            V3.zero - V3.Scale(pitchYawRoll.xzy, diffThrottleTorque * mainThrottle * 0.5);
    }
}
