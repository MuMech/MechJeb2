// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    // forms: fields edited as drafts and written together (Headless.FormModel), and the builder that lays them out
    public partial class KodeWindow
    {
        /// <summary>
        /// A form in <paramref name="parent"/>: its fields (<see cref="FormView.Field"/>, <see cref="FormView.Stepper"/>,
        /// <see cref="FormView.Switch"/>, <see cref="FormView.Slider"/>, or any existing widget given <c>.InForm(this, form, name)</c>)
        /// write a draft that shows, with an error line under each field, until the footer's Apply
        /// (<see cref="FormView.Footer"/>) writes them all as one change. The model is on the window's commit path (one undo step per Apply).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public FormView Form(UIObject parent, out Headless.FormModel model, string label = null)
        {
            model = new Headless.FormModel(Commits);
            var view = new FormView(this, parent, model);
            if (label != null)
            {
                model.Label = ShownLabel(label);
                LabelTarget(model.Target, label);
            }
            model.Target.Control = view.Body;
            // the body is where the fields go: they nest in it
            Record(parent, view.Body.gameObject, model.Target.Kind, model, target: model.Target);
            return view;
        }

        /// <summary>The builder <see cref="Form"/> returns: rows of labelled fields, each with its error line, and the footer.</summary>
        public sealed class FormView
        {
            readonly KodeWindow w;
            int fields;

            internal FormView(KodeWindow w, UIObject parent, Headless.FormModel model)
            {
                this.w = w;
                Model = model;
                Body = parent.Add<Layout>("Form");
                Body.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(2);
                Body.FlexibleLayout(true, false);
                Body.Finish();
            }

            /// <summary>The form's model: fields, rules, Apply, Revert, Defaults.</summary>
            public Headless.FormModel Model { get; }

            /// <summary>The column the rows go in.</summary>
            public Layout Body { get; }

            /// <summary>The window.</summary>
            public KodeWindow Window => w;

            // a row with its label, and the error line that goes under it once the field is made
            Layout RowFor(string label)
            {
                Layout row = Row(Body);
                if (label != null) Label(row, label);
                return row;
            }

            string NameOf(string name, string label) => name ?? (label != null ? label.TrimStart('#') : "field" + fields);

            // the error line under a field: a bad-toned text, there only while the field's error is shown
            void ErrorLine(Headless.FieldError error) => w.FieldErrorLine(Body, error);

            /// <summary>
            /// A text field (<see cref="EditFields.Field"/>) in the form: its typing is a draft. <paramref name="validate"/> gives the
            /// error of a text (null: valid), <paramref name="defaults"/> the text Defaults drafts. Its error shows once the player leaves it.
            /// </summary>
            public TMP_InputField Field(string label, Func<string> get, Action<string> set, float width, string name = null,
                Func<string, string> validate = null, Func<string> defaults = null, FieldKind kind = FieldKind.Text)
            {
                Layout row = RowFor(label);
                TMP_InputField input = EditFields.Field(w, row, get, set, width, null, 14, label, kind);
                Attach(input, name, label, validate, defaults);
                return input;
            }

            /// <summary>
            /// A stepper in the form. It has no value model of its own (its model is text and nudges), so the form keeps the draft text
            /// and the nudges: − and + (and Up/Down, reported as Keyboard) add <paramref name="step"/> to the number in the draft
            /// (<paramref name="parse"/> and <paramref name="format"/>: invariant culture by default, 15 significant digits) and the text
            /// typed is the draft as it is, with reason Typing. A nudge touches the field, typing does not (its focus loss does).
            /// </summary>
            public Layout Stepper(string label, Func<string> text, Action<string> setText, Func<double> step, float width, string name = null,
                Func<string, string> validate = null, Func<string> defaults = null, Func<string, double?> parse = null,
                Func<double, string> format = null)
            {
                parse = parse ?? ParseNumber;
                format = format ?? FormatNumber;
                string field = NameOf(name, label);
                // the form's Apply writes the draft through the stepper's commit target (a commit nested in the form's, as a switch's is);
                // the draft's own edits go to the cell alone and make no commit
                Headless.CommitTarget<string> target = null;
                var cell = new Headless.ValueModel<string>(() => text() ?? "", (s, source) =>
                {
                    if (target != null) target.Set(s, source);
                    else setText(s);
                });
                Headless.FieldError error = cell.Draft(Model, field, validate, defaults);
                Layout row = RowFor(label);
                // a nudge is a draft set with the source of the button or key that made it
                Layout box = w.Stepper(row, () => text() ?? "", setText, null, step, width, () => validate == null || validate(cell.Value) == null,
                    false, label, cell, (d, source) =>
                    {
                        double? now = parse(cell.Value);
                        if (now.HasValue) cell.Set(format(now.Value + d), source, Headless.ChangeReason.Step);
                    }, out _);
                target = w.Commits.Find(box) as Headless.CommitTarget<string>;
                if (target != null)
                {
                    // the draft makes no commit and Apply's is the form's: nothing here for an undo stack to record
                    target.Undoable = false;
                    target.FormError = error;
                }
                TMP_InputField input = box.GetComponentInChildren<TMP_InputField>(true);
                if (input != null) input.onDeselect.AddListener(_ => error.Touch());
                // a nudge is a visit; typing is not (the field's focus loss is), so no error shows while the player is still typing
                cell.ValueChanged += c =>
                {
                    if (c.Reason == Headless.ChangeReason.Step) error.Touch();
                };
                ErrorLine(error);
                fields++;
                return box;
            }

            static double? ParseNumber(string s) =>
                double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) &&
                !double.IsNaN(d) && !double.IsInfinity(d) ? d : (double?)null;

            // 15 significant digits: 0.1 + 0.2 is 0.3, not 0.30000000000000004
            static string FormatNumber(double d) => d.ToString("G15", System.Globalization.CultureInfo.InvariantCulture);

            /// <summary>A switch in the form: its flip is a draft.</summary>
            public Toggle Switch(string label, Func<bool> get, Action<bool> set, string name = null, Func<bool, string> validate = null,
                Func<bool> defaults = null)
            {
                Layout row = RowFor(label);
                Toggle toggle = w.Switch(row, get, set, label);
                Attach(toggle, name, label, validate, defaults);
                return toggle;
            }

            /// <summary>A slider in the form: its drag is a draft.</summary>
            public Slider Slider(string label, Func<float> get, Action<float> set, float min, float max, string name = null,
                Func<float, string> validate = null, Func<float> defaults = null)
            {
                Layout row = RowFor(label);
                Slider slider = w.Slider(row, get, set, min, max, label);
                Attach(slider, name, label, validate, defaults);
                return slider;
            }

            void Attach<V>(Component control, string name, string label, Func<V, string> validate, Func<V> defaults)
            {
                Headless.FieldError error = w.AttachField(control, Model, NameOf(name, label), validate, defaults);
                ErrorLine(error);
                fields++;
            }

            /// <summary>
            /// The form-wide error (the failing rule, once a field was touched or the form submitted) and the footer: Defaults, Revert and
            /// Apply. Apply is disabled while nothing was edited or the form is invalid.
            /// </summary>
            public ActionBarRow Footer()
            {
                UIText line = w.BoundLabel(Body, () => Model.FormErrorShown ?? "", true);
                ToneText(line, Tone.Bad);
                w.Visible(line, () => Model.FormErrorShown != null);

                Model.ApplyLabel = ShownLabel(KodeKitHost.LocPrefix + "Form_Apply");
                Model.RevertLabel = ShownLabel(KodeKitHost.LocPrefix + "Form_Revert");
                Model.DefaultsLabel = ShownLabel(KodeKitHost.LocPrefix + "Form_Defaults");
                ActionBarRow bar = ActionBar(Body, w);
                UIButton defaults = bar.Normal(KodeKitHost.LocPrefix + "Form_Defaults", () => Model.Press(Headless.FormModel.DefaultsSlot, 0, Pointer));
                UIButton revert = bar.Normal(KodeKitHost.LocPrefix + "Form_Revert", () => Model.Press(Headless.FormModel.RevertSlot, 0, Pointer));
                UIButton apply = bar.Primary(KodeKitHost.LocPrefix + "Form_Apply", () => Model.Press(Headless.FormModel.ApplySlot, 0, Pointer));
                // the buttons' enabled state is the model's parts: Apply while dirty, valid and writable, Revert while dirty, Defaults while a
                // field has one (the binder sets each Selectable's interactable from Disabled, at every PartsChanged)
                var binder = new Headless.PartBinder(Model);
                binder.Bind(Headless.FormModel.DefaultsSlot, 0, (StyledPart)null, defaults.GetComponent<Button>());
                binder.Bind(Headless.FormModel.RevertSlot, 0, (StyledPart)null, revert.GetComponent<Button>());
                binder.Bind(Headless.FormModel.ApplySlot, 0, (StyledPart)null, apply.GetComponent<Button>());
                // a value that changed from outside, or a rule that now fails, moves the parts at the next sync
                w.AddSync(() => Model.Sync());
                return bar;
            }
        }

        // makes the control's value a field of the form and ties its error to the control and to the player's visit
        internal Headless.FieldError AttachField<V>(Component control, Headless.FormModel form, string name, Func<V, string> validate, Func<V> defaults,
            UIObject errorParent = null)
        {
            Headless.CommitTarget t = Commits.Find(control);
            if (t == null) throw new ArgumentException("the control is no widget of this window's commit path", nameof(control));
            Headless.ValueModel<V> value = FormFields.ValueOf<V>(t.Model);
            if (value == null) throw new ArgumentException(t.Kind + " has no value model of " + typeof(V).Name + " to draft: a stepper goes through FormView.Stepper", nameof(control));
            Headless.FieldError error = value.Draft(form, name, validate, defaults);
            t.FormError = error;
            if (control is TMP_InputField input)
            {
                // a text field is visited when the player leaves it (typing is no visit)
                input.onDeselect.AddListener(_ => error.Touch());
            }
            else
            {
                // a switch, a slider and the like have no focus: the player's first change is the visit
                value.ValueChanged += c =>
                {
                    if (c.Source != Headless.ChangeSource.Program) error.Touch();
                };
            }
            if (errorParent != null) FieldErrorLine(errorParent, error);
            return error;
        }

        // the error line of a field: a bad-toned text, there only while the field's error is shown
        internal void FieldErrorLine(UIObject parent, Headless.FieldError error)
        {
            UIText line = BoundLabel(parent, () => error.Shown ?? "", true);
            ToneText(line, Tone.Bad);
            Visible(line, () => error.Shown != null);
        }
    }

    /// <summary>
    /// <c>.InForm</c>: makes a widget a field of a <see cref="Headless.FormModel"/> (its set writes a draft until the form's Apply). Covers the widgets on a
    /// <see cref="Headless.ValueModel{T}"/>: <c>Switch</c>, <c>Toggle</c>, <c>CheckBox</c> (bool), <c>Slider</c> (float), <c>EditFields.Field</c> (the text),
    /// <c>RangeSlider</c> (a <see cref="Headless.FloatRange"/>), <c>EditFields.TimeField</c> (seconds) and <c>Switch3</c> (the position). A stepper's model is
    /// text and nudges with no value model: use <see cref="KodeWindow.FormView.Stepper"/>.
    /// </summary>
    public static class FormFields
    {
        /// <summary>
        /// <paramref name="control"/> as a field of <paramref name="form"/> called <paramref name="name"/>, with no validator and no default.
        /// Returns the control. The field's error is <c>form.ErrorOf(name)</c>; it is drawn nowhere unless <paramref name="errorParent"/> is
        /// given: the layout (a column, the row's parent) that gets the same bad-toned error line <see cref="KodeWindow.FormView"/>'s
        /// rows have, there only while the error shows. Without a line a validator can disable Apply with nothing on screen saying why.
        /// </summary>
        public static TC InForm<TC>(this TC control, KodeWindow w, Headless.FormModel form, string name, UIObject errorParent = null) where TC : Component
        {
            Headless.CommitTarget t = w.Commits.Find(control);
            switch (t?.Model)
            {
                case Headless.ToggleModel _: w.AttachField<bool>(control, form, name, null, null, errorParent); break;
                case Headless.SliderModel _: w.AttachField<float>(control, form, name, null, null, errorParent); break;
                case Headless.RangeSliderModel _: w.AttachField<Headless.FloatRange>(control, form, name, null, null, errorParent); break;
                case Headless.TimeFieldModel _: w.AttachField<double>(control, form, name, null, null, errorParent); break;
                case Headless.Switch3Model _: w.AttachField<int>(control, form, name, null, null, errorParent); break;
                case Headless.TextFieldModel _: w.AttachField<string>(control, form, name, null, null, errorParent); break;
                default: throw new ArgumentException("the control has no value model to draft: a stepper goes through FormView.Stepper", nameof(control));
            }
            return control;
        }

        /// <summary>
        /// <paramref name="control"/> as a field of <paramref name="form"/> with a validator (the error text of a value, null: valid) and a
        /// default for the form's Defaults. <typeparamref name="V"/> is the value's type (bool, float, string, double, FloatRange, int).
        /// <paramref name="errorParent"/> gets the error line, as in <see cref="InForm{TC}"/>.
        /// </summary>
        public static TC InForm<TC, V>(this TC control, KodeWindow w, Headless.FormModel form, string name, Func<V, string> validate,
            Func<V> defaults = null, UIObject errorParent = null) where TC : Component
        {
            w.AttachField(control, form, name, validate, defaults, errorParent);
            return control;
        }

        internal static Headless.ValueModel<V> ValueOf<V>(object model)
        {
            object value;
            switch (model)
            {
                case Headless.ToggleModel m: value = m.Value; break;
                case Headless.SliderModel m: value = m.Value; break;
                case Headless.RangeSliderModel m: value = m.Value; break;
                case Headless.TimeFieldModel m: value = m.Store; break;
                case Headless.Switch3Model m: value = m.Value; break;
                case Headless.TextFieldModel m: value = m.Store; break;
                default: return null;
            }
            return value as Headless.ValueModel<V>;
        }
    }
}
