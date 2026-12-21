#nullable disable
using System;

namespace KodeKit.Headless
{
    /// <summary>
    /// Counts the changes of a value that a client fetches again when it changes (the agent bridge's theme stamp counts the window
    /// tint a host's opacity slider sets in place), but only once the value has settled: while it keeps changing (the slider dragged)
    /// the count stays, and the value it had for <see cref="Settle"/> seconds counts once. A value that goes back to the one counted
    /// last counts nothing. A new owner (another theme, which brings its own value and is fetched for itself) starts from its value,
    /// uncounted. Unity-free and allocation-free.
    /// </summary>
    [NotAWidget("helper: the agent bridge's count of a theme's tint changes, each counted once it has settled")]
    public sealed class SteadyChanges<T> where T : IEquatable<T>
    {
        /// <summary>How long, in seconds, a value must stay before it counts.</summary>
        public readonly double Settle;

        object owner;
        T counted, last;
        double lastChange;

        public SteadyChanges(double settle) { Settle = settle; }

        /// <summary>How many settled changes were counted so far.</summary>
        public int Count { get; private set; }

        /// <summary>Sees the owner's value at <paramref name="now"/> (seconds, any clock that only goes forward), and gives <see cref="Count"/>.</summary>
        public int Observe(object owner, T value, double now)
        {
            if (!ReferenceEquals(owner, this.owner))
            {
                this.owner = owner;
                counted = last = value;
                lastChange = now;
                return Count;
            }
            if (!value.Equals(last))
            {
                last = value;
                lastChange = now;
            }
            if (!last.Equals(counted) && now - lastChange >= Settle)
            {
                counted = last;
                Count++;
            }
            return Count;
        }
    }
}
