/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using kOS.Safe.Encapsulation;
using kOS.Safe.Encapsulation.Suffixes;
using kOS.Safe.Utilities;
using static MechJebLib.Utils.Statics;

namespace MuMech.MechJebKos
{
    // Keplerian elements of an orbit. The angles are in degrees for scripts and in radians for the bindings.
    [KOSNomenclature("MechJebOrbitalElements")]
    public class ElementsBinding : Structure
    {
        internal readonly double Sma;
        internal readonly double Ecc;
        internal readonly double Inc;
        internal readonly double Lan;
        internal readonly double Argp;
        internal readonly double Nu;
        internal readonly double L;

        internal ElementsBinding((double sma, double ecc, double inc, double lan, double argp, double nu, double l) elements)
        {
            (Sma, Ecc, Inc, Lan, Argp, Nu, L) = elements;
            RegisterInitializer(InitializeSuffixes);
        }

        private void InitializeSuffixes()
        {
            AddSuffix("SMA", new Suffix<ScalarValue>(() => Sma,
                "Semi-major axis (m), negative for a hyperbola."));
            AddSuffix("ECC", new Suffix<ScalarValue>(() => Ecc,
                "Eccentricity."));
            AddSuffix("INC", new Suffix<ScalarValue>(() => Rad2Deg(Inc),
                "Inclination in degrees."));
            AddSuffix("LAN", new Suffix<ScalarValue>(() => Rad2Deg(Lan),
                "Longitude of the ascending node in degrees, from SOLARPRIMEVECTOR as kOS's (0 for an equatorial orbit)."));
            AddSuffix("ARGP", new Suffix<ScalarValue>(() => Rad2Deg(Argp),
                "Argument of periapsis in degrees (0 for a circular orbit)."));
            AddSuffix("NU", new Suffix<ScalarValue>(() => Rad2Deg(Nu),
                "True anomaly in degrees, from 0 to 360, also for a hyperbola."));
            AddSuffix("L", new Suffix<ScalarValue>(() => L,
                "Semi-latus rectum (m), which unlike SMA is finite for a parabola."));
        }

        public override string ToString() =>
            $"ELEMENTS(sma={Sma}, ecc={Ecc}, inc={Rad2Deg(Inc)}, lan={Rad2Deg(Lan)}, argp={Rad2Deg(Argp)}, nu={Rad2Deg(Nu)})";
    }
}
