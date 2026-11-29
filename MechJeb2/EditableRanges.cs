using System.Runtime.CompilerServices;

namespace MuMech
{
    /// <summary>
    /// The range a setting's field takes, declared where the setting is declared:
    /// <c>public readonly EditableDouble UllageLeadTime = EditableRanges.Min(new EditableDouble(20), 0);</c>.
    /// The field checks it (MechJeb2.UI's <c>EditUi</c>); the editable itself doesn't, and code that sets its value isn't held to it.
    /// Bounds are in the stored (multiplied) unit. KSP's loader fills the existing editable, so the range survives loading.
    /// </summary>
    public static class EditableRanges
    {
        private sealed class Range
        {
            public readonly double Min, Max;

            public Range(double min, double max)
            {
                Min = min;
                Max = max;
            }
        }

        private static readonly ConditionalWeakTable<EditableDoubleMult, Range> _ranges = new ConditionalWeakTable<EditableDoubleMult, Range>();

        /// <summary>Gives <paramref name="ed"/> the range [<paramref name="min"/>, <paramref name="max"/>] and returns it.</summary>
        public static T Of<T>(T ed, double min, double max) where T : EditableDoubleMult
        {
            _ranges.Remove(ed);
            _ranges.Add(ed, new Range(min, max));
            return ed;
        }

        /// <summary>Gives <paramref name="ed"/> a minimum and returns it.</summary>
        public static T Min<T>(T ed, double min) where T : EditableDoubleMult => Of(ed, min, double.PositiveInfinity);

        /// <summary>The range of <paramref name="ed"/>; false when it has none.</summary>
        public static bool TryGet(IEditable ed, out double min, out double max)
        {
            if (ed is EditableDoubleMult m && _ranges.TryGetValue(m, out Range r))
            {
                min = r.Min;
                max = r.Max;
                return true;
            }
            min = double.NegativeInfinity;
            max = double.PositiveInfinity;
            return false;
        }
    }
}
