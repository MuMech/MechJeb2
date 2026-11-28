#if !CSHARP_7_3
#nullable disable
#endif
using System;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// A highlight over the rows of a list (ui-sdk's list navigation and roving focus), without Unity: the one place where "move by
    /// n rows", "page", "Home/End", wrap or clamp and rows that can't be highlighted are decided. A model holds one as a field and
    /// draws its own events from it (<see cref="ComboModel"/>, <see cref="PaletteModel"/>, <see cref="ChoiceModel"/>); a model whose
    /// highlight is stored elsewhere (a selected id, a focused stop) asks only for the target (<see cref="Target"/>).
    /// <list type="bullet">
    /// <item>Rows are 0 to the count the constructor's delegate gives; a row the skip delegate names (a group header, a disabled row)
    /// is never highlighted. -1 is "no highlight".</item>
    /// <item>Clamp (the default): a move goes to the row <c>by</c> away, kept inside the list; on a skipped row it goes on in the
    /// move's direction, and at the list's end back to the nearest row that can be highlighted, else it stays. At an end a move
    /// changes nothing (false), so a caller that stops there (the timeline) and one that clamps (the drop-down) read the same.</item>
    /// <item><see cref="Wrap"/>: a move is <c>|by|</c> steps of one row, each past the skipped rows, wrapping at the ends (a radio
    /// group, a dialog's buttons).</item>
    /// <item>From no highlight, a move goes to the first row that can be highlighted when <c>by</c> is positive and to the last
    /// when it is negative; with <see cref="FromNoneToFirst"/>, to the first either way (the palette).</item>
    /// <item>Page moves by <see cref="PageStep"/> rows (8); <see cref="First"/> and <see cref="Last"/> jump to the first and last
    /// rows that can be highlighted, only while <see cref="HomeEnd"/> (a filter field takes Home and End for its caret).</item>
    /// <item><see cref="Set"/> and the moves raise <see cref="HighlightChanged"/> with their reason when the row changed;
    /// <see cref="Reset"/> sets it without an event (a list rebuilt, closed or picked), so the model raises its own events in its
    /// own order.</item>
    /// <item>Nothing here allocates: the count and skip delegates are made once by the owner.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the highlight over a list's rows (the model that holds it describes the list)")]
    public sealed class ListNav
    {
        /// <summary>The rows Page Up and Page Down move by unless set otherwise.</summary>
        public const int DefaultPageStep = 8;

        readonly Func<int> count;
        readonly Func<int, bool> skip;

        /// <param name="count">The rows now (asked on each move).</param>
        /// <param name="skip">Rows that can't be highlighted (null: none).</param>
        public ListNav(Func<int> count, Func<int, bool> skip = null)
        {
            this.count = count ?? throw new ArgumentNullException(nameof(count));
            this.skip = skip;
        }

        /// <summary>A move wraps at the ends instead of clamping.</summary>
        public bool Wrap { get; set; }

        /// <summary>From no highlight, any move goes to the first row (else: the first going down, the last going up).</summary>
        public bool FromNoneToFirst { get; set; }

        /// <summary>The rows a page moves by.</summary>
        public int PageStep { get; set; } = DefaultPageStep;

        /// <summary>Whether <see cref="First"/> and <see cref="Last"/> move (Home and End).</summary>
        public bool HomeEnd { get; set; } = true;

        /// <summary>The rows now.</summary>
        public int Count => count();

        /// <summary>The highlighted row (-1: none).</summary>
        public int Highlight { get; private set; } = -1;

        /// <summary>Why the highlight last changed through <see cref="Set"/> or a move.</summary>
        public ChangeReason LastReason { get; private set; }

        /// <summary>The highlight moved (through <see cref="Set"/> or a move, not <see cref="Reset"/>), with the reason.</summary>
        public event Action<ChangeReason> HighlightChanged;

        /// <summary>Whether a row exists and isn't skipped.</summary>
        public bool CanHighlight(int row) => row >= 0 && row < count() && (skip == null || !skip(row));

        /// <summary>The first row that can be highlighted (-1: none).</summary>
        public int FirstRow()
        {
            int n = count();
            for (int r = 0; r < n; r++)
                if (skip == null || !skip(r)) return r;
            return -1;
        }

        /// <summary>The last row that can be highlighted (-1: none).</summary>
        public int LastRow()
        {
            for (int r = count() - 1; r >= 0; r--)
                if (skip == null || !skip(r)) return r;
            return -1;
        }

        /// <summary>
        /// Where a move of <paramref name="by"/> rows from <paramref name="from"/> (-1: none) goes, by the options; <paramref name="from"/>
        /// itself when it can't move (by 0, no row that can be highlighted, clamped at an end).
        /// </summary>
        public int Target(int from, int by)
        {
            int n = count();
            if (by == 0 || FirstRow() < 0) return from;
            if (from < 0 || from >= n) return FromNoneToFirst || by > 0 ? FirstRow() : LastRow();
            int step = by > 0 ? 1 : -1;
            int r;
            if (Wrap)
            {
                r = from;
                for (int moved = 0; moved < Math.Abs(by); moved++)
                    for (int k = 0; k < n; k++)
                    {
                        r = ((r + step) % n + n) % n;
                        if (skip == null || !skip(r)) break;
                    }
                return r;
            }

            int clamped = Math.Max(0, Math.Min(n - 1, from + by));
            // past skipped rows in the move's direction; at the list's end, back to the nearest row
            r = clamped;
            while (r >= 0 && r < n && skip != null && skip(r)) r += step;
            if (r < 0 || r >= n)
            {
                r = clamped;
                while (r >= 0 && r < n && skip != null && skip(r)) r -= step;
            }
            return r < 0 || r >= n ? from : r;
        }

        /// <summary>Moves the highlight by <paramref name="by"/> rows. True when it moved.</summary>
        public bool Move(int by, ChangeReason reason = ChangeReason.ListNavigation) => Set(Target(Highlight, by), reason);

        /// <summary>Moves by <paramref name="pages"/> pages of <see cref="PageStep"/> rows. True when it moved.</summary>
        public bool Page(int pages, ChangeReason reason = ChangeReason.ListNavigation) => Move(pages * PageStep, reason);

        /// <summary>Highlights the first row that can be (Home); false while not <see cref="HomeEnd"/>, or when nothing moved.</summary>
        public bool First(ChangeReason reason = ChangeReason.ListNavigation) => HomeEnd && Set(FirstRow(), reason);

        /// <summary>Highlights the last row that can be (End); false while not <see cref="HomeEnd"/>, or when nothing moved.</summary>
        public bool Last(ChangeReason reason = ChangeReason.ListNavigation) => HomeEnd && Set(LastRow(), reason);

        /// <summary>
        /// Highlights <paramref name="row"/> (-1: none) and raises <see cref="HighlightChanged"/>. False when it is the highlight
        /// already, or a row that can't be highlighted.
        /// </summary>
        public bool Set(int row, ChangeReason reason)
        {
            if (row == Highlight || row != -1 && !CanHighlight(row)) return false;
            Highlight = row;
            LastReason = reason;
            HighlightChanged?.Invoke(reason);
            return true;
        }

        /// <summary>Sets the highlight with no check and no event (-1: none): the owner's rows were rebuilt, closed or picked.</summary>
        public void Reset(int row = -1) => Highlight = row;
    }
}
