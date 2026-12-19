using System;

namespace MuMech
{
    /// <summary>
    /// A Map window scene's signature: the numbers its lines are made from (the patches' elements and spans, the bodies and vessels shown,
    /// the focus, the target), each with how far it may move before the lines look different. Two signatures that are <see cref="Same"/>
    /// make the same lines, so the scene is not built again. No allocation once its arrays have grown to the scene's size. No Unity type:
    /// tested in MechJebLibTest.
    /// </summary>
    internal sealed class MapShape
    {
        /// <summary>The default tolerance: a share of the larger value's size, or this much below 1.</summary>
        internal const double TOLERANCE = 1e-6;

        private double[] _values;
        private double[] _absolute; // a value's own absolute tolerance, or 0 for the relative default

        public MapShape(int capacity)
        {
            _values   = new double[Math.Max(1, capacity)];
            _absolute = new double[_values.Length];
        }

        public int Count { get; private set; }

        public double this[int i] => _values[i];

        public void Clear() => Count = 0;

        /// <summary>A value compared within <see cref="TOLERANCE"/> of its size (absolute below 1).</summary>
        public void Add(double v) => Add(v, 0);

        /// <summary>A value compared within <paramref name="absolute"/> (a time in seconds, a unit vector's component).</summary>
        public void Add(double v, double absolute)
        {
            if (Count == _values.Length)
            {
                Array.Resize(ref _values, _values.Length * 2);
                Array.Resize(ref _absolute, _values.Length);
            }

            _absolute[Count] = absolute;
            _values[Count++] = v;
        }

        /// <summary>The same count, and each value within its tolerance.</summary>
        public bool Same(MapShape other) => FirstDifference(other) < 0;

        /// <summary>The index of the first value not within its tolerance of the other's, the shorter count if the counts differ, or -1.</summary>
        public int FirstDifference(MapShape other)
        {
            if (other == null) return 0;
            int n = Math.Min(Count, other.Count);
            for (int i = 0; i < n; i++)
            {
                double a = _values[i], b = other._values[i];
                if (a.Equals(b)) continue;
                double tol = _absolute[i] > 0 ? _absolute[i] : TOLERANCE * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
                if (Math.Abs(a - b) > tol) return i;
            }

            return Count == other.Count ? -1 : n;
        }

        public void CopyFrom(MapShape other)
        {
            if (_values.Length < other.Count)
            {
                _values   = new double[other._values.Length];
                _absolute = new double[other._values.Length];
            }

            Array.Copy(other._values, _values, other.Count);
            Array.Copy(other._absolute, _absolute, other.Count);
            Count = other.Count;
        }
    }
}
