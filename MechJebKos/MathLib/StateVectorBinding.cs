/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using kOS.Safe.Encapsulation;
using kOS.Safe.Encapsulation.Suffixes;
using kOS.Safe.Utilities;
using kOS.Suffixed;

namespace MuMech.MechJebKos
{
    // A position from the center of a body and an orbital velocity, both raw kOS vectors. The ADDONS:MJLIB functions take one
    // wherever they take a position and a velocity.
    [KOSNomenclature("MechJebStateVector")]
    public class StateVectorBinding : Structure
    {
        public Vector Position { get; }
        public Vector Velocity { get; }

        public StateVectorBinding(Vector position, Vector velocity)
        {
            // kOS's vectors can be changed in place, and the script may still hold these
            Position = new Vector(position.X, position.Y, position.Z);
            Velocity = new Vector(velocity.X, velocity.Y, velocity.Z);
            RegisterInitializer(InitializeSuffixes);
        }

        private void InitializeSuffixes()
        {
            AddSuffix(new[] { "POSITION", "POS" }, new Suffix<Vector>(() => new Vector(Position.X, Position.Y, Position.Z),
                "Position from the center of the body (m)."));
            AddSuffix(new[] { "VELOCITY", "VEL" }, new Suffix<Vector>(() => new Vector(Velocity.X, Velocity.Y, Velocity.Z),
                "Orbital velocity (m/s)."));
        }

        public override string ToString() => $"STATEVECTOR({Position}, {Velocity})";
    }
}
