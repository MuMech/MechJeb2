/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using System.Linq;
using kOS.Safe.Encapsulation;
using kOS.Safe.Encapsulation.Suffixes;
using kOS.Safe.Exceptions;
using kOS.Safe.Utilities;

namespace MuMech.MechJebKos
{
    // What a solver of ADDONS:MJLIB returns: several named values, or why there are none.
    //
    // A kerboscript program can't catch an exception, so a solver that throws would end a script that only wants to know which
    // of many transfers work. A failure is a result with SUCCESS false and the reason in MESSAGE instead, and it is reading one
    // of its values that throws.
    [KOSNomenclature("MechJebSolveResult")]
    public class SolveResultBinding : Structure
    {
        private readonly (string name, string description)[] _names;
        private readonly Structure[]?                        _values;
        private readonly string                              _message = "";

        /// <summary>Runs the solver, which returns one value for each of the names.</summary>
        internal SolveResultBinding((string name, string description)[] names, Func<Structure[]> solve)
        {
            _names = names;

            try
            {
                Structure[] values = solve();
                if (values.All(MathLib.IsFinite))
                    _values = values;
                else
                    _message = "There is no solution for these arguments.";
            }
            catch (Exception e)
            {
                _message = MathLib.MessageOf(e);
            }

            RegisterInitializer(InitializeSuffixes);
        }

        private void InitializeSuffixes()
        {
            AddSuffix("SUCCESS", new Suffix<BooleanValue>(() => _values != null,
                "True if there is a solution. Check it before reading the values: they throw without one."));
            AddSuffix("MESSAGE", new Suffix<StringValue>(() => _message,
                "Why there is no solution (\"\" if there is one)."));

            for (int i = 0; i < _names.Length; i++)
            {
                int index = i;
                AddSuffix(_names[i].name, new Suffix<Structure>(
                    () => _values == null ? throw new KOSException($"There is no {_names[index].name}: {_message}") : _values[index],
                    _names[i].description));
            }
        }

        public override string ToString() => _values == null
            ? $"NO SOLUTION: {_message}"
            : string.Join(", ", _names.Select((n, i) => $"{n.name}={_values[i]}"));
    }
}
