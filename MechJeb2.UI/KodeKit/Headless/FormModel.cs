#if !CSHARP_7_3
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;

namespace KodeKit.Headless
{
    /// <summary>
    /// What a <see cref="FormModel"/> needs of one of its fields (a <see cref="ValueModel{T}"/> given a form implements it through its
    /// binding): the live and the effective value, the draft, the error, and the writes. Values are boxed: a form's Apply, Revert,
    /// Defaults and undo run once per gesture, never per frame.
    /// </summary>
    public interface IFormField
    {
        /// <summary>The name the form knows the field by (its error part is "error.&lt;name&gt;").</summary>
        string Name { get; }

        /// <summary>Whether the field holds a draft not written yet.</summary>
        bool Dirty { get; }

        /// <summary>Whether the field can be written now (enabled, not read-only).</summary>
        bool Writable { get; }

        /// <summary>Whether the form's Defaults has a value for the field.</summary>
        bool HasDefault { get; }

        /// <summary>The value the getter has now.</summary>
        object Live { get; }

        /// <summary>The draft while dirty, else <see cref="Live"/>.</summary>
        object Effective { get; }

        /// <summary>The error text of the <see cref="Effective"/> value (null: valid).</summary>
        string Validate();

        /// <summary>Whether two values are one for this field (its comparer).</summary>
        bool SameAs(object a, object b);

        /// <summary>Writes <paramref name="value"/> through the setter and drops the draft. The value is the field's type.</summary>
        void Write(object value, ChangeSource source, ChangeReason reason);

        /// <summary>Drops the draft. True when there was one. Doesn't tell the form.</summary>
        bool Revert(ChangeSource source);

        /// <summary>Drops the draft when the getter's value has come to equal it. True when it did. Doesn't tell the form.</summary>
        bool DropSettled();

        /// <summary>Drafts the default. True when the draft or the dirty state changed. Doesn't tell the form.</summary>
        bool SetDefault(ChangeSource source);

        /// <summary>The field's error and whether the player has been to it.</summary>
        FieldError Error { get; }
    }

    /// <summary>
    /// One field's error in a form: its validator's text for the value the field shows, which is <see cref="Shown"/> only once the
    /// field is <see cref="Touched"/> (the player left it, or the form's first Apply attempt touched every field).
    /// </summary>
    [NotAWidget("data: a form field's error and whether it is touched; the form's parts show it")]
    public sealed class FieldError
    {
        readonly FormModel form;
        IFormField field;

        internal FieldError(FormModel form, string name)
        {
            this.form = form;
            Name = name;
        }

        internal void Attach(IFormField f) => field = f;

        /// <summary>The field's name in the form.</summary>
        public string Name { get; }

        /// <summary>Whether the player has left the field, or the form was submitted.</summary>
        public bool Touched { get; private set; }

        /// <summary>The validator's text for the value the field has now (null: valid), touched or not. Allocates what the validator does.</summary>
        public string Error => field?.Validate();

        /// <summary>The error a view shows: <see cref="Error"/> once <see cref="Touched"/>, else null.</summary>
        public string Shown => Touched ? Error : null;

        /// <summary>The player has been to the field (its first focus loss; a field with no focus: its first change). True the first time.</summary>
        public bool Touch()
        {
            if (Touched) return false;
            Touched = true;
            form.Notify();
            return true;
        }

        internal bool Untouch()
        {
            if (!Touched) return false;
            Touched = false;
            return true;
        }

        internal bool MarkTouched()
        {
            if (Touched) return false;
            Touched = true;
            return true;
        }
    }

    /// <summary>The values of a form's fields at one moment, with value equality: what the form's commit asks and reads back.</summary>
    [NotAWidget("data: the values of a form's fields in the order they were added; the form's commit target reads and writes it")]
    public sealed class FormSnapshot : IEquatable<FormSnapshot>
    {
        internal FormSnapshot(object[] values) => Values = values;

        /// <summary>The fields' values, in the order the fields were added.</summary>
        public object[] Values { get; }

        public bool Equals(FormSnapshot o)
        {
            if (o == null || o.Values.Length != Values.Length) return false;
            for (int i = 0; i < Values.Length; i++)
                if (!Equals(Values[i], o.Values[i])) return false;
            return true;
        }

        public override bool Equals(object o) => Equals(o as FormSnapshot);

        public override int GetHashCode()
        {
            int h = Values.Length;
            for (int i = 0; i < Values.Length; i++) h = h * 397 ^ (Values[i]?.GetHashCode() ?? 0);
            return h;
        }

        public override string ToString()
        {
            var parts = new string[Values.Length];
            for (int i = 0; i < parts.Length; i++) parts[i] = Convert.ToString(Values[i], CultureInfo.InvariantCulture);
            return string.Join(", ", parts);
        }
    }

    /// <summary>The binding of a <see cref="ValueModel{T}"/> to a form: its draft, validator and default.</summary>
    [NotAWidget("the binding of a value model to a form: the draft and what the form asks of the field")]
    internal sealed class FormBinding<T> : IFormField
    {
        readonly ValueModel<T> model;
        readonly Func<T, string> validate;
        readonly Func<T> defaults;

        internal FormBinding(ValueModel<T> model, FormModel form, string name, Func<T, string> validate, Func<T> defaults)
        {
            this.model = model;
            Form = form;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            this.validate = validate;
            this.defaults = defaults;
            Error = new FieldError(form, name);
            Error.Attach(this);
        }

        internal FormModel Form { get; }

        internal bool HasDraft;
        internal T Draft;

        public string Name { get; }
        public FieldError Error { get; }
        public bool Dirty => HasDraft;
        public bool Writable => model.Enabled && !model.ReadOnly;
        public bool HasDefault => defaults != null;
        public object Live => model.Live;
        public object Effective => model.Value;

        public string Validate() => validate?.Invoke(model.Value);

        public bool SameAs(object a, object b) => a is T x && b is T y ? model.Same(x, y) : Equals(a, b);

        // a set: the draft is the value unless it is the one the getter has
        internal void SetDraft(T v, ChangeSource source, ChangeReason reason)
        {
            if (model.Same(v, model.Live)) HasDraft = false;
            else
            {
                Draft = v;
                HasDraft = true;
            }
            model.Republish(source, reason);
            Form.Notify();
        }

        public void Write(object value, ChangeSource source, ChangeReason reason) => model.WriteThrough((T)value, source, reason);

        internal void Write(T value, ChangeSource source, ChangeReason reason)
        {
            model.WriteThrough(value, source, reason);
            Form.Notify();
        }

        public bool DropSettled()
        {
            if (!HasDraft || !model.Same(Draft, model.Live)) return false;
            HasDraft = false;
            return true;
        }

        public bool Revert(ChangeSource source)
        {
            bool was = HasDraft;
            HasDraft = false;
            model.Republish(source, ChangeReason.Programmatic);
            return was;
        }

        public bool SetDefault(ChangeSource source)
        {
            if (defaults == null) return false;
            T d = defaults();
            if (!model.CanSet(d, source)) return false;
            bool was = HasDraft;
            T before = model.Value;
            if (model.Same(d, model.Live)) HasDraft = false;
            else
            {
                Draft = d;
                HasDraft = true;
            }
            model.Republish(source, ChangeReason.Programmatic);
            return was != HasDraft || !model.Same(before, model.Value);
        }
    }

    /// <summary>
    /// A set of fields that are edited as drafts and written together: ui-sdk's form, over any <see cref="ValueModel{T}"/>
    /// (<see cref="ValueModel{T}.Draft(FormModel, string, Func{T, string}, Func{T})"/> makes one a field).
    /// <list type="bullet">
    /// <item>A field's set writes its draft, not the module: <see cref="Dirty"/> is true while any field holds one. A field shows its
    /// draft while dirty, else the live value, so a change from outside shows until the player edits that field.</item>
    /// <item><see cref="Valid"/> holds while every field's validator (on the value it shows) and every rule
    /// (<see cref="AddRule"/>: a cross-field check that returns an error text or null) accept. A field's error
    /// (<see cref="FieldError"/>) is shown once the player has left the field; a rule's error (<see cref="FormErrorShown"/>) once any
    /// field is touched or the form was submitted.</item>
    /// <item><see cref="Apply"/> is the first attempt that marks <see cref="Submitted"/> and touches every field. It is refused, with
    /// nothing written, while the form is invalid, clean, or a dirty field can't be written now (disabled, read-only). Otherwise it
    /// writes every draft through the fields' setters as one change: with a <see cref="CommitPath"/> the form is one commit target
    /// (kind "Form", whose value is a <see cref="FormSnapshot"/> of the live values), so one undo step puts every field back; the
    /// fields' own commits inside it are nested, which an undo stack leaves out. An Apply writes only the fields that held a draft
    /// when it started, so a clean field that an earlier setter changed (a preset that sets a gain) keeps that change; an undo or a
    /// redo writes every field whose live value differs from its snapshot.</item>
    /// <item><see cref="Revert"/> drops every draft and the touched marks. <see cref="Defaults"/> drafts each field's default (a field
    /// with none keeps its value): <see cref="Apply"/> is still needed.</item>
    /// <item>Parts: <c>form</c> (a group, Invalid while not valid), <c>error</c> (the form-wide error) and <c>error.&lt;field&gt;</c> (a
    /// status each, there only while the error is shown), <c>apply</c>, <c>revert</c> and <c>defaults</c> (buttons; Apply is Disabled
    /// while clean or invalid, Revert while clean, Defaults while no field has a default).</item>
    /// <item>A draft the field's live value has come to equal is dropped (by <see cref="Sync"/>, by <see cref="ValueModel{T}.Sync"/> and by
    /// <see cref="Apply(ChangeSource)"/>, which leaves no such field dirty): a form with nothing to write is clean, and a later change
    /// of the module shows. A field whose commit target is removed (its control destroyed) leaves the form, with its draft and error; a
    /// window rebuilt makes a new form, and the drafts of the old one go.</item>
    /// <item><see cref="Sync"/>, once a frame, moves <see cref="PartsVersion"/> when a validator's answer moved, or a dirty field turned
    /// read-only or disabled (Apply is then disabled: <see cref="BlockedField"/>). A form with no fields
    /// is clean and valid. Nothing here allocates per frame beyond what the validators and rules do.</item>
    /// </list>
    /// </summary>
    public sealed class FormModel : IPartProps, IAgentControl
    {
        // ---- the agent bridge: a form, clean or dirty as the value (validity is in the error, and in Apply's refusal), the form-wide
        // error when shown, else the first field's; apply (every draft as one change, or why not), revert, defaults ----

        string IAgentControl.Kind(CommitTarget target) => "form";

        void IAgentControl.Read(CommitTarget target, ControlInfo into)
        {
            into.Kind = "form";
            into.Label = Label;
            into.Value = Dirty ? "dirty" : "clean";
            into.Error = FormErrorShown ?? FirstShownError();
            into.Actions = AgentControl.FormActions;
        }

        // the first field's shown error (null: none)
        string FirstShownError()
        {
            for (int i = 0; i < Fields.Count; i++)
            {
                string e = Fields[i].Error.Shown;
                if (e != null) return e;
            }
            return null;
        }

        bool IAgentControl.Run(CommitTarget target, string action, string[] args, ChangeSource source, out string refusal)
        {
            refusal = null;
            switch (action)
            {
                case "apply":
                    if (Apply(source)) return true;
                    if (!Valid) refusal = "the form is not valid" + (FormErrorShown != null ? ": " + FormErrorShown : "");
                    else if (!Dirty) refusal = "nothing to apply";
                    else refusal = BlockedField is string blocked ? "the field " + blocked + " can't be written now (disabled or read-only)" : "refused";
                    return true;
                case "revert":
                    refusal = Revert(source) ? null : "nothing to revert";
                    return true;
                case "defaults":
                    refusal = Defaults(source) ? null : "no default changes anything";
                    return true;
                default:
                    return false;
            }
        }

        readonly List<IFormField> fields = new List<IFormField>();
        readonly List<Func<string>> rules = new List<Func<string>>();
        readonly CommitTarget<FormSnapshot> target;

        // the source and reason of the Apply running now (an undo or an agent's write of the form's target has none)
        bool applying;
        ChangeSource applySource;
        ChangeReason applyReason;
        // the fields that held a draft when the Apply running now started: the only ones it writes
        bool[] applyDrafted;

        /// <summary>A form of fields, with no commit path: Apply writes the fields at once.</summary>
        public FormModel() : this(null)
        {
        }

        /// <summary>
        /// A form on <paramref name="path"/> (the window's): it is a commit target of kind "Form" whose model it is, so one Apply is one
        /// commit and one undo step.
        /// </summary>
        public FormModel(CommitPath path)
        {
            errorSlot = new PartSlot("error", PartRole.Status, true, false, null, ErrorName);
            if (path == null) return;
            target = path.Target<FormSnapshot>("Form", Take, WriteSnapshot);
            target.Model = this;
            path.TargetRemoved += Forget;
        }

        // a field whose commit target went (its control was destroyed) leaves the form with its draft and error: a field is its control's
        void Forget(CommitTarget t)
        {
            if (t == null || t.FormError == null) return;
            for (int i = 0; i < fields.Count; i++)
            {
                if (fields[i].Error != t.FormError) continue;
                fields.RemoveAt(i);
                Notify();
                return;
            }
        }

        /// <summary>The form's commit target (null without a path): a view sets its control and label.</summary>
        public CommitTarget Target => target;

        /// <summary>The fields, in the order they were added.</summary>
        public IReadOnlyList<IFormField> Fields => fields;

        /// <summary>What the form is called, as shown.</summary>
        public string Label { get; set; }

        /// <summary>The Apply button's text, set by its view (localized).</summary>
        public string ApplyLabel { get; set; } = "Apply";

        /// <summary>The Revert button's text.</summary>
        public string RevertLabel { get; set; } = "Revert";

        /// <summary>The Defaults button's text.</summary>
        public string DefaultsLabel { get; set; } = "Defaults";

        /// <summary>Counts the changes of what the form shows (a draft, a touch, a submit).</summary>
        public int Version { get; private set; }

        /// <summary>Something the form shows changed: a draft, a touched field, a submit, a revert.</summary>
        public event Action Changed;

        /// <summary>Whether the form was submitted (<see cref="Apply"/> was tried since the last <see cref="Revert"/>): every field is touched.</summary>
        public bool Submitted { get; private set; }

        /// <summary>The source of the last Apply, Revert or Defaults.</summary>
        public ChangeSource LastSource { get; private set; } = ChangeSource.Program;

        /// <summary>The reason of the last Apply, Revert or Defaults.</summary>
        public ChangeReason LastReason { get; private set; } = ChangeReason.Programmatic;

        /// <summary>The number of Applies that wrote.</summary>
        public int Applies { get; private set; }

        internal void Add(IFormField field)
        {
            for (int i = 0; i < fields.Count; i++)
                if (fields[i].Name == field.Name) throw new ArgumentException("the form has a field named " + field.Name, nameof(field));
            fields.Add(field);
            Notify();
        }

        /// <summary>A rule across fields: the error text while it fails, else null. It reads the fields' values as they are shown.</summary>
        public void AddRule(Func<string> rule)
        {
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            rules.Add(rule);
            Notify();
        }

        /// <summary>The error object of the field named <paramref name="name"/> (null: no such field).</summary>
        public FieldError ErrorOf(string name)
        {
            for (int i = 0; i < fields.Count; i++)
                if (fields[i].Name == name) return fields[i].Error;
            return null;
        }

        /// <summary>
        /// The value the field named <paramref name="name"/> shows (its draft while dirty, else the live value): what a rule reads
        /// (<see cref="AddRule"/>). Throws when the form has no such field or its type is not <typeparamref name="T"/>.
        /// </summary>
        public T ValueOf<T>(string name)
        {
            for (int i = 0; i < fields.Count; i++)
                if (fields[i].Name == name) return (T)fields[i].Effective;
            throw new ArgumentException("the form has no field named " + name, nameof(name));
        }

        /// <summary>The name of the first field that holds a draft it can't write now (disabled, read-only); null when none.</summary>
        public string BlockedField
        {
            get
            {
                for (int i = 0; i < fields.Count; i++)
                    if (fields[i].Dirty && !fields[i].Writable) return fields[i].Name;
                return null;
            }
        }

        /// <summary>Whether any field holds a draft.</summary>
        public bool Dirty
        {
            get
            {
                for (int i = 0; i < fields.Count; i++)
                    if (fields[i].Dirty) return true;
                return false;
            }
        }

        /// <summary>Every field's validator and every rule accept the values shown.</summary>
        public bool Valid
        {
            get
            {
                for (int i = 0; i < fields.Count; i++)
                    if (fields[i].Validate() != null) return false;
                return RuleError() == null;
            }
        }

        public bool Invalid => !Valid;

        /// <summary>The first rule that fails now (its text), shown or not; null when all accept.</summary>
        public string RuleError()
        {
            for (int i = 0; i < rules.Count; i++)
            {
                string e = rules[i]();
                if (e != null) return e;
            }
            return null;
        }

        /// <summary>Whether the player has been to any field.</summary>
        public bool AnyTouched
        {
            get
            {
                for (int i = 0; i < fields.Count; i++)
                    if (fields[i].Error.Touched) return true;
                return false;
            }
        }

        /// <summary>The form-wide error a view shows: <see cref="RuleError"/> once a field is touched or the form submitted, else null.</summary>
        public string FormErrorShown => Submitted || AnyTouched ? RuleError() : null;

        /// <summary>Whether any field has a default for <see cref="Defaults"/>.</summary>
        public bool HasDefaults
        {
            get
            {
                for (int i = 0; i < fields.Count; i++)
                    if (fields[i].HasDefault) return true;
                return false;
            }
        }

        /// <summary>Whether <see cref="Apply"/> would write now: dirty, valid, and every dirty field writable.</summary>
        public bool CanApply
        {
            get
            {
                bool dirty = false;
                for (int i = 0; i < fields.Count; i++)
                {
                    if (!fields[i].Dirty) continue;
                    if (!fields[i].Writable) return false;
                    dirty = true;
                }
                return dirty && Valid;
            }
        }

        // ---- the verbs ----

        /// <summary>
        /// Writes every draft as one change (see the model's rules). The first attempt submits the form and touches every field. False,
        /// with nothing written, while the form is invalid or clean or a dirty field can't be written. The commit's reason is a click's
        /// (<see cref="ChangeReason.ItemPress"/>) for the pointer, Enter's for the keyboard, else the source's own.
        /// </summary>
        public bool Apply(ChangeSource source) =>
            Apply(source, source == ChangeSource.Pointer ? ChangeReason.ItemPress : source == ChangeSource.Keyboard ? ChangeReason.Enter : ChangeReasons.Of(source));

        /// <summary><see cref="Apply(ChangeSource)"/> with the gesture's reason.</summary>
        public bool Apply(ChangeSource source, ChangeReason reason)
        {
            LastSource = source;
            LastReason = reason;
            bool touched = Submit();
            if (!CanApply)
            {
                if (touched) Notify();
                return false;
            }
            var values = new object[fields.Count];
            var drafted = new bool[fields.Count];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = fields[i].Effective;
                drafted[i] = fields[i].Dirty;
            }
            var snapshot = new FormSnapshot(values);
            applyDrafted = drafted;
            applying = true;
            applySource = source;
            applyReason = reason;
            try
            {
                if (target != null)
                {
                    using (CommitPath.Because(reason))
                        target.Set(snapshot, source);
                }
                else WriteSnapshot(snapshot);
            }
            finally
            {
                applying = false;
                applyDrafted = null;
            }
            // a draft the module already had (its live value equals it) was not written: it is no draft now
            SettleDrafts();
            Applies++;
            Notify();
            return true;
        }

        // the first attempt: submitted, every field touched
        bool Submit()
        {
            bool changed = !Submitted;
            Submitted = true;
            for (int i = 0; i < fields.Count; i++) changed |= fields[i].Error.MarkTouched();
            return changed;
        }

        /// <summary>Drops every draft, and the touched marks and the submit. True when a draft was dropped.</summary>
        public bool Revert(ChangeSource source)
        {
            LastSource = source;
            LastReason = ChangeReasons.Of(source);
            bool changed = Submitted, dropped = false;
            Submitted = false;
            for (int i = 0; i < fields.Count; i++)
            {
                dropped |= fields[i].Revert(source);
                changed |= fields[i].Error.Untouch();
            }
            if (changed || dropped) Notify();
            return dropped;
        }

        /// <summary>Drafts each field's default (<see cref="Apply(ChangeSource)"/> is still needed). True when a field changed.</summary>
        public bool Defaults(ChangeSource source)
        {
            LastSource = source;
            LastReason = ChangeReasons.Of(source);
            bool changed = false;
            for (int i = 0; i < fields.Count; i++) changed |= fields[i].SetDefault(source);
            if (changed) Notify();
            return changed;
        }

        // ---- the form's commit target ----

        // the live values: what an undo restores and compares
        FormSnapshot Take()
        {
            var values = new object[fields.Count];
            for (int i = 0; i < values.Length; i++) values[i] = fields[i].Live;
            return new FormSnapshot(values);
        }

        void WriteSnapshot(FormSnapshot s)
        {
            ChangeSource source = applying ? applySource : CommitPath.Resolve(ChangeSource.Undo);
            ChangeReason reason = applying ? applyReason : ChangeReason.Undo;
            WriteSnapshot(s, source, reason, applying ? applyDrafted : null);
        }

        // every field whose value differs from the snapshot's is written, so a field the snapshot leaves as it is calls nothing; with
        // only (an Apply), only the fields it marks: a clean field changed by another field's setter is not written back. An undo or
        // a redo (no only) passes again over the fields while a pass wrote one that a later field's setter changed back, at most once
        // per field, so the snapshot holds whatever the fields' order (a preset after the gain it sets)
        void WriteSnapshot(FormSnapshot s, ChangeSource source, ChangeReason reason, bool[] only)
        {
            int n = Math.Min(s.Values.Length, fields.Count);
            for (int pass = 0; pass < Math.Max(1, n); pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    if (only != null && (i >= only.Length || !only[i])) continue;
                    if (!fields[i].SameAs(fields[i].Live, s.Values[i])) fields[i].Write(s.Values[i], source, reason);
                }
                if (only != null || AllAsIn(s, n)) break;
            }
            Notify();
        }

        bool AllAsIn(FormSnapshot s, int n)
        {
            for (int i = 0; i < n; i++)
                if (!fields[i].SameAs(fields[i].Live, s.Values[i])) return false;
            return true;
        }

        // ---- change and parts ----

        internal void Notify()
        {
            Version++;
            clock.Bump();
            Changed?.Invoke();
        }

        /// <summary>
        /// Once a frame: moves <see cref="PartsVersion"/> when what the parts show changed without a call (a field's value from outside
        /// changed its error, or a rule's answer).
        /// </summary>
        public bool Sync()
        {
            SettleDrafts();
            return clock.Touch(State());
        }

        // drops the drafts the modules' values have come to equal; tells the listeners when one went
        void SettleDrafts()
        {
            bool dropped = false;
            for (int i = 0; i < fields.Count; i++) dropped |= fields[i].DropSettled();
            if (dropped) Notify();
        }

        int State()
        {
            int h = 0;
            bool valid = true, blocked = false;
            for (int i = 0; i < fields.Count; i++)
            {
                string e = fields[i].Validate();
                if (e != null) valid = false;
                if (fields[i].Error.Touched && e != null) h = PartsClock.Mix(PartsClock.Mix(h, i), e.GetHashCode());
                bool dirty = fields[i].Dirty;
                h = PartsClock.Mix(h, dirty ? 1 : 0);
                // a dirty field that turned read-only or disabled: Apply is disabled with it
                if (dirty && !fields[i].Writable) blocked = true;
            }
            string rule = RuleError();
            if (rule != null) valid = false;
            h = PartsClock.Mix(h, valid ? 1 : 0);
            h = PartsClock.Mix(h, blocked ? 1 : 0);
            string shown = Submitted || AnyTouched ? rule : null;
            return PartsClock.Mix(h, shown != null ? shown.GetHashCode() : 0);
        }

        public void Describe(List<PartDescription> into) => PartProps.Describe(this, into);

        // ---- part props ----

        public const int FormSlot = 0, ErrorSlot = 1, ApplySlot = 2, RevertSlot = 3, DefaultsSlot = 4;

        static readonly PartSlot[] Slots =
        {
            new PartSlot("form", PartRole.Group),
            null,
            new PartSlot("apply", PartRole.Button, style: StyleParts.Button),
            new PartSlot("revert", PartRole.Button, style: StyleParts.Button),
            new PartSlot("defaults", PartRole.Button, style: StyleParts.Button)
        };

        readonly PartsClock clock = new PartsClock();
        readonly PartSlot errorSlot;

        public int PartsVersion => clock.Version;

        public event Action PartsChanged
        {
            add => clock.Changed += value;
            remove => clock.Changed -= value;
        }

        public int SlotCount => Slots.Length;

        public PartSlot Slot(int slot)
        {
            if (slot != ErrorSlot) return Slots[slot];
            // the name of an item is the shown error's field: "error" for the form-wide one, "error.<field>"
            return errorSlot;
        }

        // the shown errors in order: the form-wide one first, then the fields', each counted once
        int ShownErrors()
        {
            int n = FormErrorShown != null ? 1 : 0;
            for (int i = 0; i < fields.Count; i++)
                if (fields[i].Error.Shown != null) n++;
            return n;
        }

        // the text and the field (null: the form-wide one) of the n-th shown error
        string ShownError(int n, out string name)
        {
            name = null;
            string form = FormErrorShown;
            if (form != null)
            {
                if (n == 0) return form;
                n--;
            }
            for (int i = 0; i < fields.Count; i++)
            {
                string e = fields[i].Error.Shown;
                if (e == null) continue;
                if (n-- == 0)
                {
                    name = fields[i].Name;
                    return e;
                }
            }
            return null;
        }

        string ErrorName(int item)
        {
            ShownError(item, out string name);
            return name == null ? "error" : "error." + name;
        }

        public int ItemCount(int slot) => slot == ErrorSlot ? ShownErrors() : slot >= 0 && slot < Slots.Length ? 1 : 0;

        public PartFlags Flags(int slot, int item)
        {
            switch (slot)
            {
                case FormSlot: return PartProps.If(!Valid, PartFlags.Invalid);
                case ErrorSlot: return PartFlags.Invalid;
                case ApplySlot: return PartProps.If(!CanApply, PartFlags.Disabled);
                case RevertSlot: return PartProps.If(!Dirty, PartFlags.Disabled);
                case DefaultsSlot: return PartProps.If(!HasDefaults, PartFlags.Disabled);
                default: return PartFlags.None;
            }
        }

        public string LabelOf(int slot, int item)
        {
            switch (slot)
            {
                case FormSlot: return Label;
                case ErrorSlot: return ShownError(item, out _);
                case ApplySlot: return ApplyLabel;
                case RevertSlot: return RevertLabel;
                case DefaultsSlot: return DefaultsLabel;
                default: return null;
            }
        }

        /// <summary>A click on Apply, Revert or Defaults. Apply attempted on a form that can't write still submits it (errors show).</summary>
        public bool Press(int slot, int item, ChangeSource source)
        {
            switch (slot)
            {
                case ApplySlot: return Apply(source);
                case RevertSlot: return Dirty && Revert(source);
                case DefaultsSlot: return Defaults(source);
                default: return false;
            }
        }

        public bool Hover(int slot, int item, bool inside, ChangeSource source) => false;

        /// <summary>The form takes no key: its fields do.</summary>
        public bool Key(int slot, int item, PartKey key, ChangeSource source) => false;
    }
}
