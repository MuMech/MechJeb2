#if !CSHARP_7_3
#nullable disable
#endif
using System;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>What a list that is filled from somewhere shows: its rows, or one status row in their place.</summary>
    public enum ListState
    {
        /// <summary>The rows are there (the default).</summary>
        Loaded,

        /// <summary>The rows are being fetched: a status row says so.</summary>
        Loading,

        /// <summary>The fetch failed: a status row says so.</summary>
        Failed,

        /// <summary>The fetch worked and returned no row: a status row says so.</summary>
        Empty
    }

    /// <summary>
    /// The state of a list's rows (ui-sdk's async list states), kept by the models that draw one (<see cref="ComboModel"/>,
    /// <see cref="VirtualListModel"/>).
    /// <list type="bullet">
    /// <item><see cref="ListState.Loaded"/> is the default: the list shows its rows and has no status row. Any other state replaces the
    /// rows by one status row, whose text is <see cref="Text"/> (null: the view's own text for the state).</item>
    /// <item>The host sets the state (it knows when its fetch starts and ends); nothing here reads time or a source.</item>
    /// <item>A call that changes neither the state nor the text does nothing; a change bumps <see cref="Version"/> and fires
    /// <see cref="Changed"/>.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the state of a list's rows (the list's model describes the status row)")]
    public sealed class ListStatus
    {
        /// <summary>Bumped at every change.</summary>
        public int Version { get; private set; }

        public ListState State { get; private set; }

        /// <summary>The status row's text (null: the view's text for <see cref="State"/>).</summary>
        public string Text { get; private set; }

        /// <summary>The text a view localizes for a state that has no <see cref="Text"/> (null: <see cref="English"/>).</summary>
        public Func<ListState, string> DefaultText { get; set; }

        /// <summary>What the status row says: <see cref="Text"/>, else <see cref="DefaultText"/> for the state, else <see cref="English"/> (null while loaded).</summary>
        public string ShownText => State == ListState.Loaded ? null : Text ?? DefaultText?.Invoke(State) ?? English(State);

        /// <summary>The model's own words for a state, when no view gave others.</summary>
        public static string English(ListState state)
        {
            switch (state)
            {
                case ListState.Loading: return "Loading...";
                case ListState.Failed: return "Could not load";
                case ListState.Empty: return "Nothing here";
                default: return null;
            }
        }

        /// <summary>A status row replaces the rows.</summary>
        public bool ShowsStatus => State != ListState.Loaded;

        /// <summary>The state or the text changed.</summary>
        public event Action Changed;

        /// <summary>Sets the state and its text. True when either changed.</summary>
        public bool Set(ListState state, string text = null)
        {
            if (state == State && string.Equals(text, Text, StringComparison.Ordinal)) return false;
            State = state;
            Text = text;
            Version++;
            Changed?.Invoke();
            return true;
        }
    }
}
