/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

using System.Collections.Generic;

namespace MechJebLib.Planes
{
    /// <summary>
    ///     A curve through keys, cubic between two of them and constant outside: what KSP's FloatCurve gives, without a call
    ///     into Unity.
    /// </summary>
    public sealed class HermiteCurve
    {
        public readonly struct Key
        {
            public readonly double X, Y, SlopeIn, SlopeOut;

            public Key(double x, double y, double slopeIn, double slopeOut)
            {
                X        = x;
                Y        = y;
                SlopeIn  = slopeIn;
                SlopeOut = slopeOut;
            }
        }

        private readonly Key[] _keys;

        /// <param name="keys">In rising order of X, at least one.</param>
        public HermiteCurve(IReadOnlyList<Key> keys)
        {
            _keys = new Key[keys.Count];
            for (int i = 0; i < _keys.Length; i++)
                _keys[i] = keys[i];
        }

        public double Evaluate(double x)
        {
            Key first = _keys[0];
            Key last = _keys[_keys.Length - 1];
            if (x <= first.X)
                return first.Y;
            if (x >= last.X)
                return last.Y;

            int i = 0;
            while (x >= _keys[i + 1].X)
                i++;

            return Between(_keys[i], _keys[i + 1], x);
        }

        private static double Between(in Key from, in Key to, double x)
        {
            double width = to.X - from.X;
            double t = (x - from.X) / width;
            double t2 = t * t;
            double t3 = t2 * t;

            double shareOfFrom = 2 * t3 - 3 * t2 + 1;
            double shareOfSlopeOut = t3 - 2 * t2 + t;
            double shareOfTo = -2 * t3 + 3 * t2;
            double shareOfSlopeIn = t3 - t2;

            return shareOfFrom * from.Y
                + shareOfSlopeOut * width * from.SlopeOut
                + shareOfTo * to.Y
                + shareOfSlopeIn * width * to.SlopeIn;
        }
    }
}
