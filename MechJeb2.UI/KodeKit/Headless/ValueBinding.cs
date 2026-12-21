#if !CSHARP_7_3
#nullable disable
#endif
using System;

namespace KodeKit.Headless
{
    /// <summary>
    /// A value as a widget reads and writes it: its getter and its setter, the two a value factory takes (a switch's, a field's). A node
    /// drawn through <c>KodeWindow.Draw</c> carries one as its model, for a renderer that builds the widget through its factory
    /// (<see cref="ValueBinding.Of{T}"/> makes one with its type inferred).
    /// </summary>
    [NotAWidget("data: a getter and a setter a renderer passes to a value widget's factory; the widget's own model describes it")]
    public sealed class ValueBinding<T>
    {
        public ValueBinding(Func<T> get, Action<T> set)
        {
            Get = get ?? throw new ArgumentNullException(nameof(get));
            Set = set ?? throw new ArgumentNullException(nameof(set));
        }

        public Func<T> Get { get; }

        public Action<T> Set { get; }
    }

    /// <summary>Makes a <see cref="ValueBinding{T}"/> with its type inferred from the getter.</summary>
    public static class ValueBinding
    {
        public static ValueBinding<T> Of<T>(Func<T> get, Action<T> set) => new ValueBinding<T>(get, set);
    }
}
