#nullable disable
using System;
using System.Collections.Generic;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>What an action does, for the lists that offer it (the shortcuts' Settings row, later the command palette).</summary>
    public enum UiActionKind
    {
        /// <summary>Shows or hides a window.</summary>
        ToggleWindow,

        /// <summary>Runs a command that is no window toggle (opens the command palette, engages an autopilot).</summary>
        Command
    }

    /// <summary>Whether a key bound to an action runs it on a second press (the first shows what it will do).</summary>
    public enum SecondPress
    {
        /// <summary>Never: it runs at once, and the player can't ask for a second press (a window toggle, Abort, Disengage, Off).</summary>
        Never,

        /// <summary>A second press by default; the player can turn it off for the key.</summary>
        OnByDefault,

        /// <summary>At once by default; the player can ask for a second press.</summary>
        OffByDefault
    }

    /// <summary>
    /// One thing the player can run by id: a window toggle or a command. Its id is stable across sessions (bindings are saved by it);
    /// its label is read when shown (it follows a language switch); whether it can run now is asked each time.
    /// <list type="bullet">
    /// <item>It can run when it is listed (<see cref="ListedWhen"/>: it has a meaning now) and its condition holds (the constructor's
    /// <c>available</c>, and <see cref="When"/>); <see cref="Reason"/> says why not, in the player's words, when its owner gave one.</item>
    /// <item>A command that changes the flight has a <see cref="Preview"/>: what it will do, shown before it runs (the palette's
    /// second Enter).</item>
    /// <item><see cref="Group"/> sorts the actions for the lists that offer them (null: none, a window toggle or the palette).</item>
    /// <item>A key runs it as <see cref="RunFromKey"/>: its own way when it has one (<see cref="ByKey"/>: a dialog that asks first),
    /// else as <see cref="Run"/>; <see cref="SecondPress"/> and <see cref="Repeatable"/> say what a key may do with it.</item>
    /// </list>
    /// </summary>
    [NotAWidget("data: one action of the action registry, run by a shortcut or the command palette")]
    public sealed class UiAction
    {
        private readonly Func<string> label;
        private readonly Func<bool>   available;
        private readonly Action       run;
        private          Func<bool>   listed;
        private          Func<string> notListed;
        private          Func<bool>   can;
        private          Func<string> why;
        private          Func<string> preview;
        private          Func<string> tag;
        private          Action       byKey;

        /// <param name="id">The stable id (<c>window:MechJebModuleAscentMenu</c>).</param>
        /// <param name="label">The label as shown now.</param>
        /// <param name="run">What it does.</param>
        /// <param name="available">Whether it can run now (null: always).</param>
        public UiAction(string id, UiActionKind kind, Func<string> label, Action run, Func<bool> available = null)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("an action needs an id", nameof(id));
            Id             = id;
            Kind           = kind;
            this.label     = label;
            this.run       = run;
            this.available = available;
        }

        public string       Id   { get; }
        public UiActionKind Kind { get; }

        /// <summary>The label as shown now (the id when it has none).</summary>
        public string Label
        {
            get
            {
                string s = label?.Invoke();
                return string.IsNullOrEmpty(s) ? Id : s;
            }
        }

        /// <summary>The group it is listed under (<c>smartass</c>, <c>nodes</c>); null for none.</summary>
        public string Group { get; private set; }

        /// <summary>A language-independent name it is also found by (<c>Smart ASS Prograde</c>); null for none.</summary>
        public string SearchKey { get; private set; }

        /// <summary>Whether it has a meaning now (Disengage while something is engaged); an action that isn't listed can't run.</summary>
        public bool Listed => listed == null || listed();

        /// <summary>Whether it can run now.</summary>
        public bool Available => Listed && (available == null || available()) && (can == null || can());

        /// <summary>Why it can't run now, in the player's words; null when it can, or when its owner gave no reason.</summary>
        public string Reason
        {
            get
            {
                if (!Listed) return notListed?.Invoke();
                if (available != null && !available()) return null;
                return can != null && !can() ? why?.Invoke() : null;
            }
        }

        /// <summary>Whether it changes the flight (it has a preview).</summary>
        public bool ChangesFlight => preview != null;

        /// <summary>What it will do, in the player's words (null: it doesn't change the flight).</summary>
        public string Preview => preview?.Invoke();

        /// <summary>A short tag for the lists (<c>autopilot</c>, <c>active</c>); null for none.</summary>
        public string Tag => tag?.Invoke();

        /// <summary>Puts it in a group, found also by a language-independent name.</summary>
        public UiAction InGroup(string group, string searchKey = null)
        {
            Group     = group;
            SearchKey = searchKey;
            return this;
        }

        /// <summary>Listed only while <paramref name="show"/> holds; <paramref name="whyNot"/> says why not (null: no reason).</summary>
        public UiAction ListedWhen(Func<bool> show, Func<string> whyNot = null)
        {
            listed    = show;
            notListed = whyNot;
            return this;
        }

        /// <summary>Runs only while <paramref name="condition"/> holds; <paramref name="reason"/> says why not.</summary>
        public UiAction When(Func<bool> condition, Func<string> reason)
        {
            can = condition;
            why = reason;
            return this;
        }

        /// <summary>It changes the flight: <paramref name="whatItDoes"/> is shown before it runs.</summary>
        public UiAction Previewing(Func<string> whatItDoes)
        {
            preview = whatItDoes;
            return this;
        }

        /// <summary>A short tag for the lists.</summary>
        public UiAction Tagged(Func<string> text)
        {
            tag = text;
            return this;
        }

        /// <summary>Whether a key bound to it runs it on a second press (<see cref="SecondPress.Never"/> by default).</summary>
        public SecondPress SecondPress { get; private set; }

        /// <summary>Whether a key bound to it may run it again while held (Translatron's speed steps).</summary>
        public bool Repeatable { get; private set; }

        /// <summary>A key may ask for a second press before it runs: by default when <paramref name="byDefault"/>.</summary>
        public UiAction PressedTwice(bool byDefault)
        {
            SecondPress = byDefault ? SecondPress.OnByDefault : SecondPress.OffByDefault;
            return this;
        }

        /// <summary>A key may run it again while held, when the player asks.</summary>
        public UiAction RepeatsWhileHeld()
        {
            Repeatable = true;
            return this;
        }

        /// <summary>What a key does instead of <see cref="Run"/>'s action (a dialog that asks before what can't be undone).</summary>
        public UiAction ByKey(Action action)
        {
            byKey = action;
            return this;
        }

        /// <summary>Runs it when it is available; false when it isn't.</summary>
        public bool Run()
        {
            if (!Available) return false;
            run?.Invoke();
            return true;
        }

        /// <summary>Runs it as a key does (<see cref="ByKey"/>'s action when it has one); false when it isn't available.</summary>
        public bool RunFromKey()
        {
            if (!Available) return false;
            (byKey ?? run)?.Invoke();
            return true;
        }
    }

    /// <summary>
    /// The actions the player can run by id, shared by the keyboard shortcuts (<see cref="ShortcutMap"/>) and the command palette.
    /// <list type="bullet">
    /// <item>An id is unique: adding an action with an id already there replaces it (a window's module recreated keeps its
    /// bindings).</item>
    /// <item>The order is the order of adding (the lists that show the actions show them in it).</item>
    /// <item>Removing or replacing an action changes <see cref="Version"/> and raises <see cref="Changed"/>; finding one allocates
    /// nothing.</item>
    /// </list>
    /// </summary>
    [NotAWidget("the registry of actions the shortcuts and the command palette run, not a widget")]
    public sealed class ActionRegistry
    {
        private readonly List<UiAction>               list = new List<UiAction>();
        private readonly Dictionary<string, UiAction> byId = new Dictionary<string, UiAction>(StringComparer.Ordinal);

        /// <summary>Called after an action is added, replaced or removed.</summary>
        public event Action Changed;

        /// <summary>Grows by one at every change.</summary>
        public int Version { get; private set; }

        /// <summary>The actions, in the order they were added.</summary>
        public IReadOnlyList<UiAction> All => list;

        public int Count => list.Count;

        /// <summary>Adds <paramref name="a"/>, or replaces the action with its id (in its place).</summary>
        public void Add(UiAction a)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (byId.TryGetValue(a.Id, out UiAction old))
                list[list.IndexOf(old)] = a;
            else
                list.Add(a);
            byId[a.Id] = a;
            Touch();
        }

        /// <summary>Removes the action with this id; false when there is none.</summary>
        public bool Remove(string id)
        {
            if (id == null || !byId.TryGetValue(id, out UiAction a)) return false;
            byId.Remove(id);
            list.Remove(a);
            Touch();
            return true;
        }

        /// <summary>Removes every action of <paramref name="kind"/>.</summary>
        public void RemoveAll(UiActionKind kind)
        {
            bool any = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Kind != kind) continue;
                byId.Remove(list[i].Id);
                list.RemoveAt(i);
                any = true;
            }
            if (any) Touch();
        }

        /// <summary>The action with this id (null: none).</summary>
        public UiAction Find(string id) => id != null && byId.TryGetValue(id, out UiAction a) ? a : null;

        private void Touch()
        {
            Version++;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Why an action can't run now, as a line under its row ("Not now: …"): <see cref="Text"/>, empty while it can run. The action is
    /// asked at most once per <see cref="Interval"/>; the line is formatted again only when the reason changes. An action with no
    /// reason of its own (null or empty) gets the whole fallback line ("Can't run now."), made once and not formatted. Read <see cref="Text"/> from both the line's text and its visible condition: a
    /// hidden line is never synced, so a condition that waits for the text to be read would keep it hidden.
    /// </summary>
    [NotAWidget("data: the reason line of a shortcut row, read by its label and its visible condition")]
    public sealed class ActionReasonLine
    {
        /// <summary>Seconds between two reads of the action.</summary>
        public const float Interval = 0.5f;

        private readonly UiAction             action;
        private readonly Func<float>          clock;
        private readonly Func<string>         cantRun;
        private readonly Func<string, string> format;
        private          string               fallback;
        private          string               reasonShown;
        private          string               text = "";
        private          float                nextRead = float.NegativeInfinity;

        /// <param name="action">The action.</param>
        /// <param name="clock">The time in seconds (unscaled).</param>
        /// <param name="cantRun">The whole line for an action that gives no reason ("Can't run now."), made on first use.</param>
        /// <param name="format">The line for a reason ("Not now: {0}").</param>
        public ActionReasonLine(UiAction action, Func<float> clock, Func<string> cantRun, Func<string, string> format)
        {
            this.action  = action ?? throw new ArgumentNullException(nameof(action));
            this.clock   = clock ?? throw new ArgumentNullException(nameof(clock));
            this.cantRun = cantRun;
            this.format  = format ?? throw new ArgumentNullException(nameof(format));
        }

        /// <summary>The line: empty while the action can run.</summary>
        public string Text
        {
            get
            {
                float now = clock();
                if (now < nextRead) return text;
                nextRead = now + Interval;
                // null: the action can run; "": it gives no reason
                string reason = action.Available ? null : action.Reason ?? "";
                if (reason == reasonShown) return text;
                reasonShown = reason;
                if (reason == null) text = "";
                else if (reason.Length > 0) text = format(reason);
                else text = fallback ??= cantRun?.Invoke() ?? "";
                return text;
            }
        }

        /// <summary>Whether there is a line to show.</summary>
        public bool Shown => Text.Length > 0;
    }
}
