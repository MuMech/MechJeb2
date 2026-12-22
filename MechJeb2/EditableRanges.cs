using System.Runtime.CompilerServices;

namespace MuMech
{
    /// <summary>
    /// The range a setting's field takes, declared where the setting is declared:
    /// <c>public readonly EditableDouble UllageLeadTime = EditableRanges.Min(new EditableDouble(20), 0);</c>.
    /// The field checks it (MechJeb2.UI's <c>EditUi</c>); the editable itself doesn't, and code that sets its value isn't held to it.
    /// Bounds are in the stored (multiplied) unit. KSP's loader fills the existing editable, so the range survives loading. The range
    /// is the instance's: a field given a new editable (<c>x = 5</c> through an implicit operator) has none, so code sets <c>.Val</c>.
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

        private static readonly ConditionalWeakTable<IEditable, Range> _ranges = new ConditionalWeakTable<IEditable, Range>();

        private static void Put(IEditable ed, double min, double max)
        {
            _ranges.Remove(ed);
            _ranges.Add(ed, new Range(min, max));
        }

        /// <summary>Gives <paramref name="ed"/> the range [<paramref name="min"/>, <paramref name="max"/>] and returns it.</summary>
        public static T Of<T>(T ed, double min, double max) where T : EditableDoubleMult
        {
            Put(ed, min, max);
            return ed;
        }

        /// <summary>Gives <paramref name="ed"/> a minimum and returns it.</summary>
        public static T Min<T>(T ed, double min) where T : EditableDoubleMult => Of(ed, min, double.PositiveInfinity);

        /// <summary>Gives a whole number the range [<paramref name="min"/>, <paramref name="max"/>] and returns it.</summary>
        public static EditableInt Of(EditableInt ed, int min, int max)
        {
            Put(ed, min, max);
            return ed;
        }

        /// <summary>Gives a whole number a minimum and returns it.</summary>
        public static EditableInt Min(EditableInt ed, int min)
        {
            Put(ed, min, double.PositiveInfinity);
            return ed;
        }

        /// <summary>
        /// Gives an angle's parts their ranges and returns it: the degrees −<paramref name="maxDegrees"/>..<paramref name="maxDegrees"/>
        /// (90 for a latitude, 180 for a longitude), the minutes and seconds −60..60. A minus in any part is the other hemisphere, so
        /// each part takes negatives. The parts are checked one by one: 90° 30' passes.
        /// </summary>
        public static EditableAngle Of(EditableAngle angle, double maxDegrees)
        {
            Put(angle.Degrees, -maxDegrees, maxDegrees);
            Put(angle.Minutes, -60, 60);
            Put(angle.Seconds, -60, 60);
            return angle;
        }

        /// <summary>The range of <paramref name="ed"/>; false when it has none.</summary>
        public static bool TryGet(IEditable ed, out double min, out double max)
        {
            if (ed != null && _ranges.TryGetValue(ed, out Range r))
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
