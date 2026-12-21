#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>How an edit of a text field ended, or why it didn't (<see cref="TextFieldModel.LastEnd"/>).</summary>
    public enum TextEditEnd
    {
        /// <summary>Nothing ended: no edit was open.</summary>
        None,

        /// <summary>The typed text was written to the value (at the end, once; or as typed).</summary>
        Committed,

        /// <summary>The text was the value's: nothing written.</summary>
        Unchanged,

        /// <summary>Escape (or the host) dropped the typed text: the value is what it was when the edit began.</summary>
        Cancelled,

        /// <summary>The typed text doesn't parse: nothing written. Enter keeps the edit open; a focus loss ends it.</summary>
        Refused,

        /// <summary>The value became read-only during the edit: the edit ended, nothing written.</summary>
        Disabled
    }

    /// <summary>When a text field's typing reaches its value.</summary>
    public enum TextCommit
    {
        /// <summary>Each typed text, at once (KodeKit's plain fields and the stepper's: MechJeb's editables parse as they are typed).</summary>
        AsTyped,

        /// <summary>Once, at Enter or a focus loss (the inline edit).</summary>
        AtEnd
    }

    /// <summary>
    /// A text field's edit, without Unity: the behaviour of KodeKit's fields (<c>EditFields.Field</c>, the stepper's field, the inline
    /// edit, a dialog's prompt), on a <see cref="ValueModel{T}"/> of the value's text. The value (a MechJeb editable) owns its text and
    /// its parsing; this holds the edit: when it opens, what is typed, when it reaches the value and how it ends.
    /// <list type="bullet">
    /// <item><see cref="Begin"/> (the field selected: a click, focus recovery's take-over, an agent) opens an edit whose
    /// <see cref="Draft"/> and <see cref="Original"/> start as the value's text, and the host's session (KodeKit's commit group: the
    /// edit is one commit). A read-only value opens no edit; an open edit is kept.</item>
    /// <item>Typing (<see cref="Type"/>) with <see cref="TextCommit.AsTyped"/> writes each typed text through the value model at once,
    /// in the session, and the draft becomes what the value kept (a setter that strips junk shows the cleaned text). Typing with no
    /// edit open (a host setting the text) is written too, as a commit of its own. With <see cref="TextCommit.AtEnd"/> only the draft
    /// changes (cleaned by the normaliser), and nothing is written while the edit is open.</item>
    /// <item><see cref="Submit"/> (Enter) and <see cref="Leave"/> (focus loss) end the edit. At the end, a valid, changed draft is
    /// written once; one equal to the value writes nothing (<see cref="TextEditEnd.Unchanged"/>); one that doesn't parse is
    /// <see cref="TextEditEnd.Refused"/>: Enter keeps the edit open, a focus loss ends it with the value as it was. As typed, both
    /// just end the edit: the value has the text already.</item>
    /// <item><see cref="Cancel"/> (Escape) ends the edit with the value as it was at <see cref="Begin"/>: at the end, nothing is
    /// written; as typed, the original text is written back once when the draft (typed, or shown by the host with
    /// <see cref="Shows"/>: a stepper's nudge) differs from it (in the session, so the edit's commit is
    /// from the original to the original). TMP's own Escape restore is not used: the model is the one that reverts.</item>
    /// <item>At the end, a write the value refuses (<see cref="ValueModel{T}.Allow"/>) ends the edit as
    /// <see cref="TextEditEnd.Refused"/>, with nothing written.</item>
    /// <item><see cref="Drop"/> ends an edit without writing anything (the field hidden before it had the keyboard).</item>
    /// <item><see cref="Sync"/>, once a frame: a value read-only now ends the edit (<see cref="TextEditEnd.Disabled"/>). At the end,
    /// a value that changed under a draft not typed in yet becomes the draft (the edit shows it, and Escape returns to it); under a
    /// typed draft it is kept and wins at Enter, and <see cref="Stale"/> says so. As typed, the open edit keeps the text typed and
    /// <see cref="Stale"/> says the value moved. With no edit open the shown text follows the value.</item>
    /// <item>Validity: at the end, the draft's parse, checked when the draft changes; as typed, the value's own check, read once a
    /// frame (the value parses what it was given).</item>
    /// <item><see cref="Shown"/> is what the field draws: the draft while an edit is open, else the value's text.</item>
    /// <item><see cref="MultiLine"/> (opt-in, off by default: every rule above holds for a single line): Enter inserts a line
    /// (<see cref="InsertLine"/>) and <see cref="Submit"/> is Ctrl+Enter (<see cref="Key(PartKey, bool, ChangeSource)"/> with the control
    /// key held; Cmd on the Mac is the host's Ctrl). Leaving the field commits, Escape reverts, as for one line. <see cref="MaxLines"/>
    /// (0: no limit) refuses a text with more lines: nothing is written and <see cref="Type"/> is false, so the host shows
    /// <see cref="Shown"/> again.</item>
    /// </list>
    /// </summary>
    public class TextFieldModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a text field (an inline edit: inline); set text, as one edit: open, the text, Enter; a text it doesn't
        // take ends the edit as Escape would ----

        string IAgentControl.Kind(CommitTarget target) => this is InlineEditModel ? "inline" : "text";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = ((IAgentControl)this).Kind(target);
            into.Label = Label;
            into.Value = Value;
            into.Invalid = !ParsesNow();
            into.Actions = AgentControl.SetActions;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            if (action != "set") return false;
            string s = args[0] ?? "";
            // more lines than a multi-line field takes: refused before any edit, as the field refuses that text when typed
            if (TooManyLines(s))
            {
                refusal = $"the field takes at most {MaxLines} lines";
                return true;
            }
            bool opened = Begin();
            Type(s, source);
            TextEditEnd end = Submit(source);
            if (Editing)
            {
                Cancel(source);
                refusal = $"the field does not accept \"{s}\"";
            }
            else if (!opened && end == TextEditEnd.None && (!Enabled || ReadOnly)) refusal = "the field is read-only";
            else if (!ParsesNow()) refusal = $"the field does not accept \"{s}\"";
            return true;
        }

        /// <summary>
        /// Whether the field takes several lines: Enter inserts a line and Ctrl+Enter submits (see the summary). The host sets it once,
        /// when it makes the field.
        /// </summary>
        public bool MultiLine { get; set; }

        /// <summary>
        /// Opt-in, off by default: an <see cref="TextCommit.AsTyped"/> field whose value says its text doesn't parse (the <c>valid</c>
        /// check) keeps its edit open at <see cref="Submit"/> (<see cref="TextEditEnd.Refused"/>, as an at-the-end field does), so a
        /// text that was typed or pasted is not lost. A focus loss ends the edit as before. Set by a field that draws another model's text
        /// (the time field).
        /// </summary>
        public bool KeepInvalidOpen { get; set; }

        /// <summary>The most lines a <see cref="MultiLine"/> field takes (0: no limit).</summary>
        public int MaxLines { get; set; }

        /// <summary>The lines of <paramref name="s"/>: the line breaks plus one (0 for a null text).</summary>
        public static int LineCount(string s)
        {
            if (s == null) return 0;
            int lines = 1;
            for (int i = 0; i < s.Length; i++)
                if (s[i] == '\n') lines++;
            return lines;
        }

        /// <summary>Whether <paramref name="s"/> is a text this field refuses for its lines.</summary>
        public bool TooManyLines(string s) => MultiLine && MaxLines > 0 && LineCount(s) > MaxLines;

        /// <summary>What the value is called, for <see cref="IDescribeParts"/> (null: the factory gave none).</summary>
        public string Label { get; set; }

        static readonly PartKey[] EditKeys = { PartKey.Enter, PartKey.Escape };

        /// <summary>The text box: focusable (Enter and Escape), Focus while an edit is open, Invalid, Disabled.</summary>
        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props: one part, the field (an inline edit adds its read-out) ----

        static readonly PartSlot[] FieldSlots = { new PartSlot("field", PartRole.TextBox, false, true, EditKeys, style: StyleParts.Field) };
        readonly PartsClock clock = new PartsClock();

        /// <summary>Takes a stamp of what the parts show; a subclass whose parts show more mixes its own state in.</summary>
        protected void Touch() =>
            clock.Touch(PartsClock.Mix(PartsClock.Mix(PartsClock.Mix(Editing ? 1 : 0, Valid ? 1 : 0), Enabled ? 1 : 0), ReadOnly ? 1 : 0));

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public virtual int SlotCount => 1;

        public virtual PartSlot Slot(int slot) => FieldSlots[slot];

        public virtual int ItemCount(int slot) => slot == 0 ? 1 : 0;

        /// <summary>Focus while edited, Invalid while its text is refused, Disabled and ReadOnly as its value.</summary>
        public virtual PartFlags Flags(int slot, int item) =>
            PartProps.If(Editing, PartFlags.Focus) | PartProps.If(!Valid, PartFlags.Invalid) | PartProps.If(!Enabled, PartFlags.Disabled) |
            PartProps.If(ReadOnly, PartFlags.ReadOnly);

        public string LabelOf(int slot, int item) => Label;

        /// <summary>A field has no click of its own: the view gives it the keyboard.</summary>
        public virtual bool Press(int slot, int item, ChangeSource source) => false;

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>Enter submits, Escape cancels the edit.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => Key(key, false, source);

        /// <summary>
        /// A key with whether the control key is held: Enter submits, Escape cancels; on a <see cref="MultiLine"/> field Enter alone
        /// inserts a line and Enter with the control key submits. True when handled; false while no edit is open.
        /// </summary>
        public bool Key(PartKey key, bool control, ChangeSource source)
        {
            if (!Editing) return false;
            switch (key)
            {
                case PartKey.Enter:
                    if (MultiLine && !control) InsertLine(source);
                    else Submit(source);
                    return true;
                case PartKey.Escape:
                    Cancel(source);
                    return true;
                default: return false;
            }
        }

        readonly Func<string, bool> parses;
        readonly Func<bool> valueValid;
        readonly Func<string, string> normalise;
        readonly Action beginSession, endSession;

        /// <summary>
        /// A field on the value read by <paramref name="text"/> and written by <paramref name="commit"/> (KodeKit's commit target),
        /// written <paramref name="mode"/>. Validity: <paramref name="parses"/> checks a draft at the end; <paramref name="valid"/> is the
        /// value's own check as typed (null: always valid). <paramref name="enabled"/>: editable while it holds (always when null).
        /// <paramref name="normalise"/> cleans a draft at the end as the value would keep it. <paramref name="beginSession"/> and
        /// <paramref name="endSession"/> open and close the host's group around an edit.
        /// </summary>
        public TextFieldModel(Func<string> text, Action<string, ChangeSource> commit, TextCommit mode, Func<string, bool> parses = null,
            Func<bool> valid = null, Func<bool> enabled = null, Func<string, string> normalise = null, Action beginSession = null,
            Action endSession = null)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (commit == null) throw new ArgumentNullException(nameof(commit));
            Mode = mode;
            Store = new ValueModel<string>(() => text() ?? "", commit, enabled);
            this.parses = parses;
            valueValid = valid;
            this.normalise = normalise;
            this.beginSession = beginSession;
            this.endSession = endSession;
            if (mode == TextCommit.AsTyped) Valid = valid == null || valid();
            Touch();
        }

        /// <summary>The value's text, its source and its refusals (<see cref="ValueModel{T}.Allow"/> refuses a write).</summary>
        public ValueModel<string> Store { get; }

        /// <summary>When the typing reaches the value.</summary>
        public TextCommit Mode { get; }

        /// <summary>Whether an edit is open.</summary>
        public bool Editing { get; private set; }

        /// <summary>The text being typed (null while no edit is open).</summary>
        public string Draft { get; private set; }

        /// <summary>The value's text the edit started from (or last followed): what Escape returns to.</summary>
        public string Original { get; private set; }

        /// <summary>Whether the text parses: the draft's (at the end) or the value's (as typed).</summary>
        public bool Valid { get; private set; } = true;

        /// <summary>Whether the text parses now: the value's own check called (as typed), or the draft's last check (at the end).</summary>
        public bool ParsesNow() => Mode == TextCommit.AsTyped ? valueValid == null || valueValid() : Valid;

        /// <summary>Whether the player typed during this edit (also when the draft is back to the text it started from).</summary>
        public bool Typed { get; private set; }

        /// <summary>Whether the value changed underneath a typed draft.</summary>
        public bool Stale { get; private set; }

        /// <summary>Whether the value can be edited now.</summary>
        public bool Enabled => Store.Enabled;

        /// <summary>The value's text now.</summary>
        public string Value => Store.Value;

        /// <summary>What the widget shows: the draft while editing, else the value's text.</summary>
        public string Shown => Editing ? Draft : Value;

        /// <summary>How the last edit ended.</summary>
        public TextEditEnd LastEnd { get; private set; }

        /// <summary>Whether the value is read-only now (<see cref="ValueModel{T}.ReadOnly"/>): shown, not editable.</summary>
        public bool ReadOnly => Store.ReadOnly;

        /// <summary>Whether the text doesn't parse: the negation of <see cref="Valid"/>.</summary>
        public bool Invalid => !Valid;

        /// <summary>The source of the last write.</summary>
        public ChangeSource LastSource => Store.LastSource;

        /// <summary>
        /// The reason of the last write: Typing for text typed as typed, Enter for a submit, FocusOut for a leave, Escape for the original
        /// written back.
        /// </summary>
        public ChangeReason LastReason => Store.LastReason;

        /// <summary>The value's text changed (<see cref="ValueModel{T}.ValueChanged"/>: by a write, or seen by a sync).</summary>
        public event Action<ValueChange<string>> ValueChanged
        {
            add => Store.ValueChanged += value;
            remove => Store.ValueChanged -= value;
        }

        // the value can't be edited now: disabled or read-only
        bool Locked => !Enabled || ReadOnly;

        /// <summary>
        /// Opens an edit with the value's text as the draft. False when one is open already (its draft is kept) or the value is disabled
        /// or read-only.
        /// </summary>
        public bool Begin()
        {
            if (Editing || Locked) return false;
            Editing = true;
            Stale = Typed = false;
            Original = Draft = Value;
            if (Mode == TextCommit.AtEnd) Valid = Check(Draft);
            beginSession?.Invoke();
            Touch();
            return true;
        }

        /// <summary>
        /// The text Escape returns to in the open edit (focus recovery: the text the edit had at focus in the window it came from).
        /// False when no edit is open.
        /// </summary>
        public bool Resume(string original)
        {
            if (!Editing || original == null) return false;
            Original = original;
            return true;
        }

        /// <summary>
        /// Text typed with <paramref name="source"/>: as typed, written at once (also with no edit open) and the draft becomes what the
        /// value kept; at the end, the new draft, cleaned by the normaliser. The host shows <see cref="Shown"/> when it differs from the
        /// text typed. False when nothing took the text (at the end with no edit open, or a write refused).
        /// </summary>
        public bool Type(string s, ChangeSource source)
        {
            s = s ?? "";
            if (TooManyLines(s)) return false;
            if (Mode == TextCommit.AsTyped)
            {
                bool written = Store.Set(s, source, ChangeReason.Typing);
                if (!Editing) return written;
                if (written) Typed = true;
                Draft = Value;
                return written;
            }
            if (!Editing) return false;
            if (normalise != null) s = normalise(s) ?? "";
            if (s == Draft) return true;
            Draft = s;
            Typed = true;
            Valid = Check(s);
            Touch();
            return true;
        }

        /// <summary>
        /// Enter on a <see cref="MultiLine"/> field: a line break at the end of the text (a host with a caret types the break itself and
        /// reports the text with <see cref="Type"/>). False when the field is not multi-line, no edit is open, or <see cref="MaxLines"/>
        /// refuses another line.
        /// </summary>
        public bool InsertLine(ChangeSource source) => MultiLine && Editing && Type((Shown ?? "") + "\n", source);

        /// <summary>
        /// The host shows <paramref name="s"/> in the open edit as the value's text, without typing it (a stepper's Up/Down set the value
        /// and show its text): as typed, it becomes the draft, so Escape writes the original back. Nothing is written. False when no
        /// edit is open or the edit is written at the end (its draft is the player's).
        /// </summary>
        public bool Shows(string s)
        {
            if (!Editing || Mode != TextCommit.AsTyped) return false;
            Draft = s ?? "";
            Stale = false;
            return true;
        }

        /// <summary>Enter: ends the edit; at the end, writes a valid, changed draft once, and refuses an invalid one (the edit stays open).</summary>
        public TextEditEnd Submit(ChangeSource source) => Finish(source, true);

        /// <summary>Focus loss: ends the edit in every case; at the end, writes a valid, changed draft once.</summary>
        public TextEditEnd Leave(ChangeSource source) => Finish(source, false);

        /// <summary>Escape: ends the edit with the value as it began (as typed, the original written back once if typing changed it).</summary>
        public TextEditEnd Cancel(ChangeSource source)
        {
            if (!Editing) return TextEditEnd.None;
            if (Mode == TextCommit.AsTyped && Draft != Original) Store.Set(Original, source, ChangeReason.Escape);
            return End(TextEditEnd.Cancelled);
        }

        /// <summary>Ends the edit without writing anything (the field hidden before it had the keyboard).</summary>
        public TextEditEnd Drop() => Editing ? End(TextEditEnd.Cancelled) : TextEditEnd.None;

        /// <summary>
        /// Once a frame: a value read-only now ends the edit (<see cref="TextEditEnd.Disabled"/>); at the end, a value that changed under
        /// a draft not typed yet becomes the draft; as typed, the value's check is read. True when the draft, the validity or the state
        /// changed (the host shows it), or with no edit open when the value's text changed.
        /// </summary>
        public bool Sync()
        {
            bool changed = SyncValue();
            Touch();
            return changed;
        }

        bool SyncValue()
        {
            bool changed = Store.Sync();
            if (Mode == TextCommit.AsTyped)
            {
                bool v = valueValid == null || valueValid();
                if (v != Valid)
                {
                    Valid = v;
                    changed = true;
                }
            }
            if (!Editing) return changed;
            if (Locked)
            {
                End(TextEditEnd.Disabled);
                return true;
            }
            string now = Value;
            if (Mode == TextCommit.AsTyped)
            {
                if (now != Draft) Stale = true;
                return changed;
            }
            if (now == Original) return false;
            if (Typed)
            {
                Stale = true;
                return false;
            }
            Original = Draft = now;
            Valid = Check(now);
            return true;
        }

        TextEditEnd Finish(ChangeSource source, bool stayIfInvalid)
        {
            if (!Editing) return TextEditEnd.None;
            if (Mode == TextCommit.AsTyped)
            {
                if (stayIfInvalid && KeepInvalidOpen && !ParsesNow())
                {
                    LastEnd = TextEditEnd.Refused;
                    return TextEditEnd.Refused;
                }
                return End(Value != Original ? TextEditEnd.Committed : TextEditEnd.Unchanged);
            }
            if (!Valid)
            {
                if (stayIfInvalid)
                {
                    LastEnd = TextEditEnd.Refused;
                    return TextEditEnd.Refused;
                }
                return End(TextEditEnd.Refused);
            }
            string draft = Draft;
            if (draft == Value) return End(TextEditEnd.Unchanged);
            // the edit is over before the write: a host that reads the shown text in the commit's observers sees the value. The
            // session closes after the write, so the write is the session's commit
            EndState(TextEditEnd.Committed);
            // refused by the value (read-only now, or its Allow): the edit is over with nothing written
            if (!Store.Set(draft, source, stayIfInvalid ? ChangeReason.Enter : ChangeReason.FocusOut)) LastEnd = TextEditEnd.Refused;
            endSession?.Invoke();
            return LastEnd;
        }

        TextEditEnd End(TextEditEnd how)
        {
            EndState(how);
            endSession?.Invoke();
            return how;
        }

        void EndState(TextEditEnd how)
        {
            Editing = false;
            Draft = null;
            Stale = Typed = false;
            if (Mode == TextCommit.AtEnd) Valid = true;
            LastEnd = how;
            Touch();
        }

        bool Check(string s) => parses == null || parses(s);
    }

    /// <summary>
    /// A read-out that turns into a text field when clicked, without Unity: the behaviour of KodeKit's <c>InlineEdit</c> (ui-sdk's
    /// <c>createInlineEdit</c>). It is a <see cref="TextFieldModel"/> written at the end (<see cref="TextCommit.AtEnd"/>): the same
    /// rules as every KodeKit field, with the read-out's state between edits.
    /// <list type="bullet">
    /// <item>Two states: the read-out shows the value's text; <see cref="TextFieldModel.Begin"/> (a click, the field taking the
    /// keyboard) opens an edit. A read-only value (<c>enabled</c> false) opens no edit.</item>
    /// <item>Typing changes the draft only; Enter and a focus loss write it once, Escape drops it, an invalid draft is refused
    /// (<see cref="TextFieldModel"/>).</item>
    /// <item>The value becoming read-only during the edit ends it without writing (<see cref="TextEditEnd.Disabled"/>).</item>
    /// <item>KodeKit draws it only on MechJeb's <c>IEditable</c>s.</item>
    /// </list>
    /// </summary>
    public sealed class InlineEditModel : TextFieldModel
    {
        /// <summary>
        /// An inline edit of the value read by <paramref name="text"/>, written by <paramref name="commit"/> (KodeKit's commit target),
        /// valid when <paramref name="parses"/> accepts the text (always when null), editable while <paramref name="enabled"/> holds
        /// (always when null). <paramref name="normalise"/> cleans a typed text as the value would keep it (MechJeb's editables throw
        /// junk characters away): the draft is the cleaned text, so the field shows what Enter would write.
        /// </summary>
        public InlineEditModel(Func<string> text, Action<string, ChangeSource> commit, Func<string, bool> parses = null, Func<bool> enabled = null,
            Func<string, string> normalise = null, Action beginSession = null, Action endSession = null)
            : base(text, commit, TextCommit.AtEnd, parses, null, enabled, normalise, beginSession, endSession)
        {
        }

        /// <summary>Text typed while the edit is open (the source is the write's, given at the end). False when no edit is open.</summary>
        public bool Type(string s) => Type(s, ChangeSource.Keyboard);

        /// <summary>Escape: ends the edit and drops the draft; nothing is written.</summary>
        public TextEditEnd Cancel() => Cancel(ChangeSource.Keyboard);

        static readonly PartKey[] ReadKeys = { PartKey.Enter, PartKey.Escape };

        /// <summary>The read-out (a button that opens the edit; disabled when read-only), or while editing the text box (invalid while the draft doesn't parse).</summary>
        // ---- part props: the read-out (slot 0) while not edited, the field (slot 1) while edited ----

        /// <summary>The slots of the read-out and of the field.</summary>
        public const int ReadoutSlot = 0, FieldSlot = 1;

        static readonly PartSlot[] Slots = { new PartSlot("readout", PartRole.Button), new PartSlot("field", PartRole.TextBox, false, true, ReadKeys, style: StyleParts.Field) };

        public override int SlotCount => Slots.Length;

        public override PartSlot Slot(int slot) => Slots[slot];

        public override int ItemCount(int slot) => slot == ReadoutSlot ? (Editing ? 0 : 1) : slot == FieldSlot ? (Editing ? 1 : 0) : 0;

        /// <summary>The read-out: Disabled and ReadOnly as the value; the field: Focus, and Invalid while its text is refused.</summary>
        public override PartFlags Flags(int slot, int item)
        {
            if (slot == FieldSlot) return PartFlags.Focus | PartProps.If(!Valid, PartFlags.Invalid);
            return PartProps.If(!Enabled, PartFlags.Disabled) | PartProps.If(ReadOnly, PartFlags.ReadOnly);
        }

        /// <summary>A click on the read-out starts the edit (<see cref="TextFieldModel.Begin"/>).</summary>
        public override bool Press(int slot, int item, ChangeSource source) => slot == ReadoutSlot && Begin();
    }
}
