/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.PSG.Terminal;

namespace MechJebLib.PSG
{
    public class VariableProxy
    {
        private readonly List<PhaseProxy> _proxies = new List<PhaseProxy>();

        public readonly int TotalVariables;
        public readonly int TotalConstraints;

        public VariableProxy(PhaseCollection phases, ITerminal terminal, int n)
        {
            int idx = 0;
            int cons = 0;

            for (int p = 0; p < phases.Count; p++)
            {
                var proxy = new PhaseProxy(n, idx, p, phases[p]);
                _proxies.Add(proxy);
                idx += proxy.NumVars;
                cons += proxy.NumConstraints;
            }

            for (int p = 0; p < phases.Count; p++)
                if (phases.IsDuringCoast(p))
                    cons += 1; // coast vanishing constraint

            for (int p = 0; p < phases.Count; p++)
                if (phases.HandsOverToGuidance(p))
                    cons += 2; // the dynamic pressure and its rate at the handover to guidance

            for (int p = 0; p < phases.Count; p++)
                for (int k = 0; k < 3 * n + 1; k++)
                    if (phases.HoldsMinRadius(p, k))
                        cons += 1; // minimum radius

            cons += terminal.NumConstraints; // terminal constraints

            cons += 0;

            TotalVariables = idx;
            TotalConstraints = cons;
        }

        public PhaseProxy this[int index]
        {
            get
            {
                if (index < 0)
                    return _proxies[_proxies.Count + index];
                return _proxies[index];
            }
        }

        public void WrapVars(double[] vars)
        {
            foreach (PhaseProxy proxy in _proxies)
                proxy.WrapVars(vars);
        }
    }
}
