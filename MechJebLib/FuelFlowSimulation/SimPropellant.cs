/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using MechJebLib.FuelFlowSimulation.PartModules;

namespace MechJebLib.FuelFlowSimulation
{
    public readonly struct SimPropellant
    {
        public readonly int id;
        public readonly bool ignoreForIsp;
        public readonly double ratio;
        public readonly SimFlowMode FlowMode;
        public readonly double density;

        // KSP's Propellant.ignoreForThrustCurve: the thrust curve is not read at this propellant's fill
        public readonly bool ignoreForThrustCurve;

        public SimPropellant(int id, bool ignoreForIsp, double ratio, SimFlowMode flowMode, double density, bool ignoreForThrustCurve = false)
        {
            this.id = id;
            this.ignoreForIsp = ignoreForIsp;
            this.ratio = ratio;
            FlowMode = flowMode;
            this.density = density;
            this.ignoreForThrustCurve = ignoreForThrustCurve;
        }
    }
}
