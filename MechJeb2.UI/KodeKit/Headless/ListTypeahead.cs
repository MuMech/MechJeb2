#if !CSHARP_7_3
#nullable disable
#endif
using System;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>
    /// The typing glue of a list (ui-sdk's typeahead over a listbox), without Unity: a <see cref="TypeaheadModel"/> for letters that
    /// jump and a <see cref="FuzzyFilter"/> for a filter field, both moving a <see cref="ListNav"/>.
    /// <list type="bullet">
    /// <item><see cref="Type"/>: the row the typed prefix finds, searching from the row after the highlight; it is highlighted
    /// (reason Typeahead). A letter that finds nothing, or finds a row that can't be highlighted, is dropped with the buffer, so the
    /// next one starts afresh (a digit typed by mistake, then a letter).</item>
    /// <item><see cref="Query"/>: a new filter text ranks the items again; the owner rebuilds its rows from
    /// <see cref="Filter"/>'s results (its rebuild delegate), then the highlight goes to the first row, or to the selected row when
    /// the text is blank (reason Filter). The same text does nothing.</item>
    /// <item>A keystroke allocates nothing: the delegates are made once by the owner.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: typeahead and filtering over a list (the model that holds it describes the list)")]
    public sealed class ListTypeahead
    {
        static readonly string[] None = new string[0];

        readonly ListNav nav;
        readonly TypeaheadModel typeahead;
        readonly Action rebuild;
        readonly Func<int> selectedRow;

        /// <param name="nav">The highlight it moves.</param>
        /// <param name="rebuild">Rebuilds the owner's rows from <see cref="Filter"/>'s results after a new query.</param>
        /// <param name="selectedRow">The row of the selected entry, highlighted when the filter is cleared (-1: none).</param>
        /// <param name="timeout">Seconds after which typed letters are forgotten.</param>
        public ListTypeahead(ListNav nav, Action rebuild, Func<int> selectedRow, double timeout = 1.0)
        {
            this.nav = nav ?? throw new ArgumentNullException(nameof(nav));
            this.rebuild = rebuild ?? throw new ArgumentNullException(nameof(rebuild));
            this.selectedRow = selectedRow ?? throw new ArgumentNullException(nameof(selectedRow));
            typeahead = new TypeaheadModel(timeout);
        }

        /// <summary>The filter over the items (label and key), ranked best first.</summary>
        public FuzzyFilter Filter { get; } = new FuzzyFilter(None);

        /// <summary>The typed letters kept now.</summary>
        public string Buffer => typeahead.Buffer;

        /// <summary>Forgets the typed letters.</summary>
        public void Reset() => typeahead.Reset();

        /// <summary>
        /// A typed character at <paramref name="now"/> (seconds) over <paramref name="count"/> rows: the row highlighted, or -1 (the
        /// letter dropped with the buffer).
        /// </summary>
        public int Type(char c, double now, int count, Func<int, string> labelOf, Func<int, string> keyOf = null)
        {
            int r = typeahead.Type(c, now, count, labelOf, nav.Highlight, keyOf);
            if (r < 0 || !nav.CanHighlight(r))
            {
                typeahead.Reset();
                return -1;
            }
            nav.Set(r, ChangeReason.Typeahead);
            return r;
        }

        /// <summary>A new filter text: the items ranked, the rows rebuilt, the highlight moved. False when the text didn't change the filter.</summary>
        public bool Query(string text)
        {
            if (!Filter.Apply(text ?? "")) return false;
            rebuild();
            nav.Set(IsBlank(Filter.Query) ? selectedRow() : nav.FirstRow(), ChangeReason.Filter);
            return true;
        }

        /// <summary>Whether a text is empty or only white space (a blank filter lists every item in its order).</summary>
        public static bool IsBlank(string s)
        {
            for (int i = 0; i < s.Length; i++)
                if (!char.IsWhiteSpace(s[i])) return false;
            return true;
        }
    }
}
