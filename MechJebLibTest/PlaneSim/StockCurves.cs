/*
 * Copyright Lamont Granquist, Sebastien Gaggini and the MechJeb contributors
 * SPDX-License-Identifier: LicenseRef-PD-hp OR Unlicense OR CC0-1.0 OR 0BSD OR MIT-0 OR MIT OR LGPL-2.1+
 */

namespace MechJebLibTest.PlaneSim
{
    /// <summary>
    ///     A curve through keys, cubic between two of them, constant outside: what KSP's FloatCurve does.
    /// </summary>
    public sealed class KeyCurve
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

        public KeyCurve(params Key[] keys)
        {
            _keys = keys;
        }

        public double Evaluate(double x)
        {
            if (x <= _keys[0].X)
                return _keys[0].Y;
            if (x >= _keys[_keys.Length - 1].X)
                return _keys[_keys.Length - 1].Y;

            int i = 0;
            while (x >= _keys[i + 1].X)
                i++;

            Key from = _keys[i];
            Key to = _keys[i + 1];
            double width = to.X - from.X;
            double t = (x - from.X) / width;
            double t2 = t * t;
            double t3 = t2 * t;

            double value = (2 * t3 - 3 * t2 + 1) * from.Y;
            value += (t3 - 2 * t2 + t) * width * from.SlopeOut;
            value += (-2 * t3 + 3 * t2) * to.Y;
            value += (t3 - t2) * width * to.SlopeIn;
            return value;
        }
    }

    /// <summary>
    ///     The curves of KSP 1.12.5's Physics.cfg that a plane needs.  Lift and drag take the sine of the angle between the
    ///     surface and the air.
    /// </summary>
    public static class StockCurves
    {
        public static readonly KeyCurve Lift = new KeyCurve(
            new KeyCurve.Key(0, 0, 0, 1.965926),
            new KeyCurve.Key(0.258819, 0.5114774, 1.990092, 1.905806),
            new KeyCurve.Key(0.5, 0.9026583, 0.7074468, -0.7074468),
            new KeyCurve.Key(0.7071068, 0.5926583, -2.087948, -1.990095),
            new KeyCurve.Key(1, 0, -2.014386, -2.014386));

        public static readonly KeyCurve LiftByMach = new KeyCurve(
            new KeyCurve.Key(0, 1, 0, 0),
            new KeyCurve.Key(0.3, 0.5, -1.671345, -0.8273422),
            new KeyCurve.Key(1, 0.125, -0.0005291355, -0.02625772),
            new KeyCurve.Key(5, 0.0625, 0, 0),
            new KeyCurve.Key(25, 0.05, 0, 0));

        public static readonly KeyCurve Drag = new KeyCurve(
            new KeyCurve.Key(0, 0.01, 0, 0),
            new KeyCurve.Key(0.3420201, 0.06, 0.1750731, 0.1750731),
            new KeyCurve.Key(0.5, 0.24, 2.60928, 2.60928),
            new KeyCurve.Key(0.7071068, 1.7, 3.349777, 3.349777),
            new KeyCurve.Key(1, 2.4, 1.387938, 0));

        public static readonly KeyCurve DragByMach = new KeyCurve(
            new KeyCurve.Key(0, 0.35, 0, -0.8463008),
            new KeyCurve.Key(0.15, 0.125, 0, 0),
            new KeyCurve.Key(0.9, 0.275, 0.541598, 0.541598),
            new KeyCurve.Key(1.1, 0.75, 0, 0),
            new KeyCurve.Key(1.4, 0.4, -0.3626955, -0.3626955),
            new KeyCurve.Key(1.6, 0.35, -0.1545923, -0.1545923),
            new KeyCurve.Key(2, 0.3, -0.09013031, -0.09013031),
            new KeyCurve.Key(5, 0.22, 0, 0),
            new KeyCurve.Key(25, 0.3, 0.00068, 0));

        /// <summary>Drag of a body's front and rear faces.</summary>
        public static readonly KeyCurve TipDragByMach = new KeyCurve(
            new KeyCurve.Key(0, 1, 0, 0),
            new KeyCurve.Key(0.85, 1.19, 0.6960422, 0.6960422),
            new KeyCurve.Key(1.1, 2.83, 0.730473, 0.730473),
            new KeyCurve.Key(5, 4, 0, 0));
    }
}
