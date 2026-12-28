/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System;
using kOS.Safe.Encapsulation;
using kOS.Suffixed;
using MechJebLib.Primitives;
using MechJebLib.Utils;
using MechJebLibBindings;

namespace MuMech.MechJebKos
{
    // Conversions between kOS's values and MechJebLib's, shared by the ADDONS:MJLIB bindings.
    //
    // Scripts use kOS's raw vectors: Unity's world axes, left-handed, y north. MechJebLib wants right-handed, inertial, z north
    // ones. Positions and velocities convert between the two. A cross product doesn't: VCRS(r, v) of raw vectors is the opposite
    // of the converted r x v. So no function here takes or returns an angular momentum.
    internal static class MathLib
    {
        internal static V3 ToV3(Vector raw) => raw.ToVector3D().WorldToV3Rotated();

        internal static Vector ToRaw(V3 v) => new Vector(v.V3ToWorldRotated());

        internal static StateVectorBinding ToRaw((V3 r, V3 v) state) => new StateVectorBinding(ToRaw(state.r), ToRaw(state.v));

        /// <summary>False for a scalar, vector or state vector with a NaN or an infinity in it, or elements that are no orbit.</summary>
        internal static bool IsFinite(Structure value)
        {
            switch (value)
            {
                case ScalarValue s:
                    return s.IsValid;
                case Vector v:
                    return Statics.IsFinite(v.ToVector3D().ToV3());
                case StateVectorBinding x:
                    return IsFinite(x.Position) && IsFinite(x.Velocity);
                case ElementsBinding e: // the SMA of a parabola is infinite
                    return Statics.IsFinite(e.L + e.Ecc + e.Inc + e.Lan + e.Argp + e.Nu);
                default:
                    return true;
            }
        }

        /// <summary>alglib's exceptions never pass their message to the base class, so their Message is useless.</summary>
        internal static string MessageOf(Exception e) => e is alglib.alglibexception a ? a.msg : e.Message;
    }
}
