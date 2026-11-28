#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// The value side every input widget's model shares, without Unity: a value read by a getter and written by a setter that takes
    /// the change's source (KodeKit passes its commit target's <see cref="CommitTarget{T}.Set"/>), what the widget shows of it, and who
    /// may change it. The widget's own model (<see cref="ToggleModel"/>, <see cref="Switch3Model"/>, <see cref="SliderModel"/>,
    /// <see cref="TextFieldModel"/>) adds its thin rules on top and describes the control.
    /// <list type="bullet">
    /// <item><see cref="Set"/> calls the setter every time it is allowed, also with the value it already has: some setters act when
    /// called. It is refused, with nothing called, while the value is disabled (<see cref="Enabled"/> false), read-only
    /// (<see cref="ReadOnly"/>) or when <see cref="Allow"/> says no.</item>
    /// <item><see cref="Shown"/> is what the widget draws: the value as last read, by <see cref="Sync"/> (once a frame) or right after
    /// a set. A setter that keeps another value (clamped, refused by the module) shows that value at once. A set whose setter keeps
    /// the value as it was returns true with <see cref="Shown"/> and <see cref="Version"/> unchanged and no
    /// <see cref="ValueChanged"/>: a host whose control already moved (uGUI's toggle or slider) draws it again after every set.</item>
    /// <item><see cref="Version"/> counts the changes of <see cref="Shown"/>, and <see cref="ValueChanged"/> fires on each, whoever
    /// made it: the host repaints on it, so a click shows at once and a change from outside on the next sync.</item>
    /// <item><see cref="LastSource"/> and <see cref="LastReason"/> are those of the last set that reached the setter: the commit it
    /// made has the same ones. A change seen by a sync is reported as Program and Programmatic.</item>
    /// <item>A <see cref="ValueChanged"/> handler that sets the value again raises the second change at once, inside the first: the
    /// subscribers after it hear the second change before the first, and <see cref="LastSource"/> and <see cref="LastReason"/> are
    /// already the second's. A handler reads <see cref="Shown"/> (the value now), not only the change it is given.</item>
    /// <item>Nothing allocates: a sync is a getter call and a compare.</item>
    /// <item>A form (<see cref="Draft(FormModel, string, Func{T, string}, Func{T})"/>, opt-in; a model never given one behaves exactly
    /// as above) turns a set into a draft: it checks the same refusals, then keeps the value in the form's buffer and calls no
    /// setter. <see cref="Value"/> and <see cref="Shown"/> are the draft while the field is <see cref="Dirty"/>, else the getter's
    /// value, so a live change shows until the player edits. A set of the value the getter has now drops the draft.
    /// <see cref="Revert"/> drops it; <see cref="ApplyDraft"/>, or the form's Apply, writes it through the setter and drops it. A draft
    /// the getter's value has come to equal (the module changed under it) is dropped by <see cref="Sync"/> and by the form's Apply and
    /// Sync: a field never stays dirty with nothing to write.</item>
    /// <item>A set of a form field reports its own source and reason in <see cref="LastSource"/> and <see cref="LastReason"/> (a draft
    /// makes no commit); the write of the draft (Apply, <see cref="ApplyDraft"/>) reports the write's.</item>
    /// </list>
    /// </summary>
    [NotAWidget("the value side the input widgets' models share; each widget's model describes the control")]
    public sealed class ValueModel<T>
    {
        readonly Func<T> get;
        readonly Action<T, ChangeSource> set;
        readonly Func<bool> enabled;
        readonly IEqualityComparer<T> comparer;

        // the form this value is a field of (null: none, every rule above as before)
        FormBinding<T> binding;

        /// <summary>
        /// The value read by <paramref name="get"/> and written by <paramref name="set"/>, editable while <paramref name="enabled"/>
        /// holds (always when null), compared with <paramref name="comparer"/> (the type's default when null).
        /// </summary>
        public ValueModel(Func<T> get, Action<T, ChangeSource> set, Func<bool> enabled = null, IEqualityComparer<T> comparer = null)
        {
            this.get = get ?? throw new ArgumentNullException(nameof(get));
            this.set = set ?? throw new ArgumentNullException(nameof(set));
            this.enabled = enabled;
            this.comparer = comparer ?? EqualityComparer<T>.Default;
            Shown = get();
        }

        /// <summary>A value whose setter takes no source.</summary>
        public ValueModel(Func<T> get, Action<T> set, Func<bool> enabled = null, IEqualityComparer<T> comparer = null)
            : this(get, Plain(set), enabled, comparer)
        {
        }

        static Action<T, ChangeSource> Plain(Action<T> set)
        {
            if (set == null) throw new ArgumentNullException(nameof(set));
            return (v, source) => set(v);
        }

        /// <summary>When set, asked before each set with the value and the source; false refuses it.</summary>
        public Func<T, ChangeSource, bool> Allow;

        /// <summary>
        /// When set, the value is read-only while it returns true (an autopilot owns the setting): shown and readable, every set
        /// refused. Unlike <see cref="Enabled"/> false, the widget still looks usable.
        /// </summary>
        public Func<bool> ReadOnlyWhen;

        /// <summary>The value now: the draft while the field of a form is <see cref="Dirty"/>, else a getter call.</summary>
        public T Value => binding != null && binding.HasDraft ? binding.Draft : get();

        /// <summary>What the widget draws: the value as last read.</summary>
        public T Shown { get; private set; }

        /// <summary>The number of changes of <see cref="Shown"/> since the model was made.</summary>
        public int Version { get; private set; }

        /// <summary>Whether the value can be changed now.</summary>
        public bool Enabled => enabled == null || enabled();

        /// <summary>Whether the value is read-only now (<see cref="ReadOnlyWhen"/>).</summary>
        public bool ReadOnly => ReadOnlyWhen != null && ReadOnlyWhen();

        /// <summary>The source of the last set that reached the setter (a field of a form: the last draft set, or the write of a draft).</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The reason of the last set that reached the setter (a field of a form: the last draft set, or the write of a draft).</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>The number of setter calls this model made.</summary>
        public int Writes { get; private set; }

        /// <summary>
        /// <see cref="Shown"/> changed (by a set or by <see cref="Sync"/>): the old and new shown values, and the set's
        /// source and reason (Program and Programmatic for a change seen by <see cref="Sync"/>).
        /// </summary>
        public event Action<ValueChange<T>> ValueChanged;

        /// <summary>Whether <paramref name="v"/> could be set now with <paramref name="source"/>, without setting it.</summary>
        public bool CanSet(T v, ChangeSource source) => Enabled && !ReadOnly && (Allow == null || Allow(v, source));

        /// <summary>
        /// Calls the setter with <paramref name="v"/> and shows what the value is then. False, with nothing called, while disabled or
        /// read-only or when <see cref="Allow"/> refuses. Its reason is the one <paramref name="source"/> implies
        /// (<see cref="ChangeReasons.Of"/>).
        /// </summary>
        public bool Set(T v, ChangeSource source) => Set(v, source, ChangeReasons.Of(source));

        // the set being made: the sync it ends with reports its source and reason
        bool setting;

        /// <summary>
        /// <see cref="Set(T, ChangeSource)"/> with the gesture that made it (a click: <see cref="ChangeReason.ItemPress"/>, a drag:
        /// <see cref="ChangeReason.Drag"/>), given to <see cref="ValueChanged"/> and to the commit (<see cref="CommitPath.Because"/>).
        /// </summary>
        public bool Set(T v, ChangeSource source, ChangeReason reason)
        {
            if (!CanSet(v, source)) return false;
            LastSource = source;
            LastReason = reason;
            if (binding != null)
            {
                binding.SetDraft(v, source, reason);
                return true;
            }
            Writes++;
            setting = true;
            try
            {
                using (CommitPath.Because(reason))
                    set(v, source);
                Sync();
            }
            finally
            {
                setting = false;
            }
            return true;
        }

        /// <summary>Reads the value. True when <see cref="Shown"/> changed (<see cref="ValueChanged"/> fired).</summary>
        public bool Sync()
        {
            // a draft the getter's value has come to equal is no draft: the form is clean for that field and later live changes show
            if (binding != null && binding.DropSettled()) binding.Form.Notify();
            return setting ? Publish(LastSource, LastReason) : Publish(ChangeSource.Program, ChangeReason.Programmatic);
        }

        // shows the value now (the draft or the getter's) and tells the listeners when it is not what was shown
        bool Publish(ChangeSource source, ChangeReason reason)
        {
            T v = Value;
            if (comparer.Equals(v, Shown)) return false;
            T old = Shown;
            Shown = v;
            Version++;
            ValueChanged?.Invoke(new ValueChange<T>(old, v, source, reason));
            return true;
        }

        // ---- a field of a form (opt-in) ----

        /// <summary>Whether this value is a field of a form (<see cref="Draft(FormModel, string, Func{T, string}, Func{T})"/>).</summary>
        public bool InForm => binding != null;

        /// <summary>Whether the field of a form holds a draft that is not written yet (always false outside a form).</summary>
        public bool Dirty => binding != null && binding.HasDraft;

        /// <summary>The field's error as its form keeps it (null outside a form).</summary>
        public FieldError FormError => binding?.Error;

        /// <summary>
        /// Makes this value a field of <paramref name="form"/>: a set then writes a draft (the rules above) until the form's Apply or
        /// <see cref="ApplyDraft"/>. <paramref name="validate"/> gives the error text of a value (null: valid); <paramref name="defaults"/>
        /// the value the form's Defaults drafts (null: the field has no default). Once only; the name is the field's in the form.
        /// </summary>
        public FieldError Draft(FormModel form, string name, Func<T, string> validate = null, Func<T> defaults = null)
        {
            if (form == null) throw new ArgumentNullException(nameof(form));
            if (binding != null) throw new InvalidOperationException("the value is a field of a form already");
            var made = new FormBinding<T>(this, form, name, validate, defaults);
            form.Add(made);
            binding = made;
            return made.Error;
        }

        /// <summary>Drops the draft: the field shows the getter's value again. True when there was one.</summary>
        public bool Revert(ChangeSource source = ChangeSource.Program)
        {
            if (binding == null || !binding.Revert(source)) return false;
            binding.Form.Notify();
            return true;
        }

        /// <summary>
        /// Writes the draft through the setter now, as a set outside a form would (this field alone: the form's Apply writes all its
        /// drafts as one change). False, with the draft kept, when there is none or the value can't be written now.
        /// </summary>
        public bool ApplyDraft(ChangeSource source = ChangeSource.Keyboard)
        {
            if (binding == null || !binding.HasDraft || !binding.Writable) return false;
            binding.Write(binding.Draft, source, ChangeReasons.Of(source));
            return true;
        }

        // what the binding reads and does
        internal T Live => get();

        internal bool Same(T a, T b) => comparer.Equals(a, b);

        // shows the value now after the binding changed the draft, as the given source's change
        internal bool Republish(ChangeSource source, ChangeReason reason)
        {
            LastSource = source;
            LastReason = reason;
            return Publish(source, reason);
        }

        // the setter, for a form's write: the draft goes, then the value shown is what the setter kept
        internal void WriteThrough(T v, ChangeSource source, ChangeReason reason)
        {
            LastSource = source;
            LastReason = reason;
            Writes++;
            setting = true;
            try
            {
                using (CommitPath.Because(reason))
                    set(v, source);
                binding.HasDraft = false;
                Sync();
            }
            finally
            {
                setting = false;
            }
        }
    }
}
