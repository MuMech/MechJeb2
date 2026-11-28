#if !CSHARP_7_3
#nullable disable
#endif
using System;

namespace KodeKit.Headless
{
    /// <summary>How a <see cref="ValueScale"/> spaces the values along its track.</summary>
    public enum ScaleKind { Linear, Log }

    /// <summary>
    /// A mapping between a value and a position on a track from 0 to 1, without Unity: what a slider's handle does with a drag.
    /// A value type: nothing here allocates, so a drag can map every frame.
    /// <list type="bullet">
    /// <item>The ends are <see cref="Min"/> and <see cref="Max"/> (swapped when given the wrong way round), at positions 0 and 1.
    /// <see cref="Linear"/> spaces the values evenly; <see cref="Log"/> spaces their ratios evenly, so every decade has the same width
    /// (1 to 1,000,000 has six). A log scale needs <see cref="Min"/> above 0: the constructor throws otherwise.</item>
    /// <item><see cref="ToUnit"/> and <see cref="FromUnit"/> clamp: a value outside the ends is at 0 or 1, a position outside 0..1 is
    /// at an end, and the ends map exactly (no rounding error at the last position). A NaN gives a NaN. A scale whose ends are equal
    /// maps a value at or below them to 0 and one above them to 1.</item>
    /// <item><see cref="Snap"/> clamps a value and puts it on a step grid, in the scale's own space: a linear step is a distance in
    /// values, a log step a fraction of the track (so a key moves by an equal ratio). <see cref="Move"/> moves a value by an amount in
    /// the same space.</item>
    /// </list>
    /// </summary>
    public readonly struct ValueScale : IEquatable<ValueScale>
    {
        /// <summary>A scale of <paramref name="kind"/> from <paramref name="min"/> to <paramref name="max"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">A bound is not a number, or a log scale's lower end is not above 0.</exception>
        public ValueScale(ScaleKind kind, float min, float max)
        {
            if (float.IsNaN(min) || float.IsNaN(max)) throw new ArgumentOutOfRangeException(nameof(min));
            Kind = kind;
            Min = Math.Min(min, max);
            Max = Math.Max(min, max);
            if (kind == ScaleKind.Log && !(Min > 0)) throw new ArgumentOutOfRangeException(nameof(min), "a log scale needs a lower end above 0");
        }

        /// <summary>An even scale.</summary>
        public static ValueScale Linear(float min, float max) => new ValueScale(ScaleKind.Linear, min, max);

        /// <summary>A scale with an equal ratio per distance (min must be above 0).</summary>
        public static ValueScale Log(float min, float max) => new ValueScale(ScaleKind.Log, min, max);

        public ScaleKind Kind { get; }
        public float Min { get; }
        public float Max { get; }

        public bool IsLog => Kind == ScaleKind.Log;

        /// <summary>The position of <paramref name="v"/> on the track, 0 at <see cref="Min"/> to 1 at <see cref="Max"/>.</summary>
        public float ToUnit(float v)
        {
            if (v <= Min) return 0;
            if (v >= Max) return 1;
            if (float.IsNaN(v)) return float.NaN;
            return Kind == ScaleKind.Log
                ? (float)(Math.Log(v / (double)Min) / Math.Log(Max / (double)Min))
                : (float)((v - (double)Min) / ((double)Max - Min));
        }

        /// <summary>How close to 0 or 1 a position is taken as the end itself (a slider's float rounding can leave a drag a hair short).</summary>
        public const float EndTolerance = 1e-6f;

        /// <summary>The value at position <paramref name="u"/> of the track (clamped to 0..1; within <see cref="EndTolerance"/> of an end is that end).</summary>
        public float FromUnit(float u)
        {
            if (u <= EndTolerance) return Min;
            if (u >= 1 - EndTolerance) return Max;
            if (float.IsNaN(u)) return float.NaN;
            float v = Kind == ScaleKind.Log
                ? (float)(Min * Math.Pow(Max / (double)Min, u))
                : (float)(Min + (double)u * ((double)Max - Min));
            return v < Min ? Min : v > Max ? Max : v;
        }

        /// <summary>
        /// <paramref name="v"/> clamped to the ends and put on a grid of <paramref name="step"/> from <see cref="Min"/> (0: none). A
        /// linear grid is in values; a log grid is in positions on the track, so its points are an equal ratio apart.
        /// </summary>
        public float Snap(float v, float step)
        {
            if (step > 0)
            {
                if (Kind == ScaleKind.Log) return FromUnit((float)(Math.Round(ToUnit(v) / (double)step, MidpointRounding.AwayFromZero) * step));
                double n = Math.Round((v - (double)Min) / step, MidpointRounding.AwayFromZero);
                v = (float)(Min + n * step);
            }
            return v < Min ? Min : v > Max ? Max : v;
        }

        /// <summary>
        /// <paramref name="v"/> moved by <paramref name="amount"/> in this scale's space (values for a linear scale, a fraction of the
        /// track for a log one), not clamped on a linear scale.
        /// </summary>
        public float Move(float v, float amount) => Kind == ScaleKind.Log ? FromUnit(ToUnit(v) + amount) : v + amount;

        /// <summary>What one key moves by: <paramref name="step"/>, else a hundredth of the range (of the track on a log scale).</summary>
        public float KeyAmount(float step) => step > 0 ? step : Kind == ScaleKind.Log ? 0.01f : (Max - Min) / 100f;

        /// <summary>What a page key moves by: <paramref name="largeStep"/>, else ten keys' worth.</summary>
        public float PageAmount(float step, float largeStep) => largeStep > 0 ? largeStep : 10 * KeyAmount(step);

        public bool Equals(ValueScale o) => Kind == o.Kind && Min.Equals(o.Min) && Max.Equals(o.Max);

        public override bool Equals(object o) => o is ValueScale s && Equals(s);

        public override int GetHashCode() => (((int)Kind * 397) ^ Min.GetHashCode()) * 397 ^ Max.GetHashCode();
    }
}
