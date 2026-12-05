/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;
using MechJebLib.Primitives;

namespace MechJebLib.PSG
{
    public struct IndirectLayout
    {
        public const int INDIRECT_LAYOUT_LEN = 13;

        public V3 R;
        public V3 V;
        public double M;
        public V3 Pv;
        public V3 Pr;

        public void CopyTo(IList<double> other)
        {
            R.CopyTo(other);
            V.CopyTo(other, 3);
            other[6] = M;
            Pv.CopyTo(other, 7);
            Pr.CopyTo(other, 10);
        }

        public void CopyFrom(IList<double> other)
        {
            R.CopyFrom(other);
            V.CopyFrom(other, 3);
            M = other[6];
            Pv.CopyFrom(other, 7);
            Pr.CopyFrom(other, 10);
        }

        public static IndirectLayout CreateFrom(IList<double> other)
        {
            var a = new IndirectLayout();

            a.CopyFrom(other);

            return a;
        }
    }
}

