#nullable disable
using System;
using System.Collections.Generic;

namespace KodeKit.Headless
{
    /// <summary>
    /// Sets up a node of a kind in a headless window, for <c>KodeWindow.Draw</c>: <paramref name="node"/> is recorded with the kind, model,
    /// text, style part and value Draw was given; the recorder makes what its uGUI renderer would make besides objects (a model on the
    /// window's commit path, its syncs). A kind needing nothing more (a label) records with <see cref="SpecRecorders.Plain"/>.
    /// </summary>
    public delegate void SpecRecorder(SpecNode node);

    /// <summary>
    /// The headless renderer: the factories' model setup with no Unity object. In a headless window (<see cref="WindowSpec.Headless"/>)
    /// each KodeKit factory a view calls records its node through one of these (the factory's own <c>IPart</c> overload does it: the
    /// view's code is the same for both), making the model, the commit target on the window's path and the per-frame syncs the uGUI
    /// widget would have, and nothing else. A factory with no headless form throws <see cref="Unsupported"/>, naming itself, so a view
    /// that can't be headless fails when it is built, never silently.
    /// <list type="bullet">
    /// <item>Containers (<see cref="Container"/>): row, column, panel, box, grid, flow, columns, space, rule.</item>
    /// <item>Texts: <see cref="Label"/>, <see cref="Header"/>, <see cref="Readout"/> (read when asked), <see cref="Chars"/> (filled
    /// by a sync), <see cref="Badge"/>.</item>
    /// <item>Controls: <see cref="Button"/>, <see cref="Toggle"/>, <see cref="Choice"/>, <see cref="Stepper"/>, <see cref="Field"/>,
    /// <see cref="Slider"/>, <see cref="Combo"/>, <see cref="Fold"/> (a section or a group, its body shown while open), <see cref="Meter"/>,
    /// <see cref="Pips"/>, <see cref="Status"/>. Each control's model takes input only while its node's <see cref="SpecNode.EnabledNow"/> holds.</item>
    /// </list>
    /// A mod's kind drawn with <c>KodeWindow.Draw</c> in a headless window needs a recorder here (<see cref="Register"/>), beside its uGUI
    /// renderer. Main thread.
    /// </summary>
    public static class SpecRecorders
    {
        static readonly SpecRegistry<SpecRecorder> recorders = new SpecRegistry<SpecRecorder>();

        /// <summary>A recorder that adds nothing to the node Draw recorded (a label, a row).</summary>
        public static void Plain(SpecNode node) { }

        static SpecRecorders()
        {
            foreach (string k in new[] { SpecKinds.Label, SpecKinds.Header, SpecKinds.Paragraph, SpecKinds.Rule, SpecKinds.Row, SpecKinds.Panel, SpecKinds.Box })
                Own(k, Plain);
            Own(SpecKinds.Readout, n =>
            {
                if (n.Value == null) throw new ArgumentException("a readout is drawn from its value (Draw's value:)");
            });
            Own(SpecKinds.Button, n =>
            {
                Action click = Input<Action>(n);
                SpecNode node = n;
                n.Model = new ButtonModel(click, node.EnabledNowFunc, () => Shown(node.Spec, node.Text));
                if (n.Text != null && n.Text.Length > 1 && n.Text[0] == '#') n.Name = PathOf(n).NameScope + n.Text;
                if (n.Part == null) n.Part = StyleParts.Button;
            });
            Own("Switch", n => DrawnToggle(n, ToggleKind.Switch, StyleParts.Switch));
            Own("CheckBox", n => DrawnToggle(n, ToggleKind.CheckBox, StyleParts.CheckBox));
            Own("Field", n =>
            {
                ValueBinding<string> b = Input<ValueBinding<string>>(n);
                CommitTarget<string> t = PathOf(n).Target("Field", b.Get, b.Set);
                var m = new TextFieldModel(b.Get, t.Set, TextCommit.AsTyped, null, null, n.EnabledNowFunc);
                t.Model = n.Model = m;
                n.Target = t;
                Labelled(n, t, n.Text);
                n.Part = StyleParts.Field;
                AddSync(n, m.Sync);
            });
        }

        static void DrawnToggle(SpecNode n, ToggleKind kind, string part)
        {
            ValueBinding<bool> b = Input<ValueBinding<bool>>(n);
            CommitTarget<bool> t = PathOf(n).Target(kind == ToggleKind.Switch ? "Switch" : "CheckBox", b.Get, b.Set);
            var m = new ToggleModel(kind, b.Get, t.Set, n.EnabledNowFunc);
            t.Model = n.Model = m;
            n.Target = t;
            Labelled(n, t, n.Text);
            n.Part = part;
            AddSync(n, m.Sync);
        }

        static void Own(string kind, SpecRecorder record) => recorders.Own(kind, record);

        static T Input<T>(SpecNode n) where T : class =>
            n.Model as T ?? throw new ArgumentException("a " + n.Kind + " is drawn from a " + typeof(T).Name + " as its model, not "
                                                        + (n.Model == null ? "none" : n.Model.GetType().Name));

        /// <summary>
        /// Registers how a node of a mod's <paramref name="kind"/> is set up in a headless window (<c>KodeWindow.Draw</c>), and what its nodes
        /// must carry (<see cref="SpecKinds.Register"/>). KodeKit's own kinds can't be taken; registering a kind again replaces its recorder.
        /// </summary>
        public static void Register(string kind, SpecNeeds needs, SpecRecorder record) => recorders.Register(kind, needs, record);

        /// <summary>Takes a mod's <paramref name="kind"/> off (KodeKit's own kinds stay).</summary>
        public static void Unregister(string kind) => recorders.Unregister(kind);

        /// <summary>Whether a node of <paramref name="kind"/> can be drawn in a headless window.</summary>
        public static bool Has(string kind) => recorders.Has(kind);

        /// <summary>The recorder of <paramref name="kind"/> (null: none).</summary>
        public static SpecRecorder Of(string kind) => recorders.Of(kind);

        /// <summary>The kinds that can be drawn in a headless window (KodeKit's and the mods').</summary>
        public static IEnumerable<string> Kinds => recorders.Kinds;

        /// <summary>
        /// What a factory with no headless form throws in a headless window: its name, so the view that called it is found at its
        /// build. The host then shows that window the way it can (a uGUI window kept hidden).
        /// </summary>
        public static NotSupportedException Unsupported(string factory) =>
            new NotSupportedException("KodeKit's " + factory + " has no headless form: a view that calls it can't be built into a headless window");

        // ---- where a node goes ----

        /// <summary>The headless window <paramref name="parent"/> is in, checked: its children go in its <see cref="SpecNode.Body"/>.</summary>
        static SpecNode In(IPart parent)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent), "no part (a popup's content has no window to record in)");
            return parent.Node.Body;
        }

        static CommitPath PathOf(SpecNode n) => n.Spec.Commits;

        // a label as a model shows it: the path's ShowLabel (KodeKit's: localized, without its trailing colon), else the text trimmed
        static string Shown(WindowSpec spec, string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            Func<string, string> show = spec.Commits?.ShowLabel;
            if (show != null) return show(label);
            string s = label.Trim().TrimEnd(':', ' ', '\u00A0');
            return s.Length > 0 ? s : null;
        }

        static void AddSync(SpecNode n, Func<bool> sync) => n.Spec.AddSync(() => sync());

        /// <summary>
        /// Gives <paramref name="target"/> its label (a '#key' or a text) unless it has one, an id from it, its model the label as shown
        /// unless it has one, and the node the label as its text unless it has one. As KodeKit's labelled factories do.
        /// </summary>
        public static void Labelled(SpecNode node, CommitTarget target, string label)
        {
            if (target == null || string.IsNullOrEmpty(label)) return;
            if (target.Label == null) target.Label = label;
            target.Path.NameTarget(target, label);
            if (target.Model is IDescribeParts m && string.IsNullOrEmpty(m.Label)) m.Label = Shown(node.Spec, label);
            if (node != null && string.IsNullOrEmpty(node.Text)) node.Text = target.Label;
        }

        /// <summary>
        /// The label a control about to be added to <paramref name="parent"/> takes when its factory is given none: the text of the label
        /// right before it (its last child: a label, a header or a paragraph, any text a drawn window holds as a plain text), as KodeKit's
        /// <c>LabelBefore</c> reads it in a drawn window; null when the last child is no such text.
        /// </summary>
        public static string LabelBefore(IPart parent)
        {
            if (parent == null) return null;
            IReadOnlyList<SpecNode> c = parent.Node.Body.Children;
            if (c.Count == 0) return null;
            SpecNode last = c[c.Count - 1];
            if (last.Kind != SpecKinds.Label && last.Kind != SpecKinds.Header && last.Kind != SpecKinds.Paragraph || string.IsNullOrEmpty(last.Text))
                return null;
            string t = last.Text;
            return t.Length > 1 && t[0] == '#' ? t : t.TrimEnd(':', ' ', '\u00A0');
        }

        // a node of the kind in parent's body, with its target and model
        static SpecNode Node(IPart parent, string kind, object model = null, CommitTarget target = null, string part = null, string text = null)
        {
            SpecNode n = In(parent).Add(kind);
            n.Model = model ?? target?.Model;
            n.Target = target;
            n.Part = part;
            n.Text = text ?? target?.Label;
            return n;
        }

        /// <summary>
        /// <c>KodeWindow.Draw</c> in a headless window: records a node of <paramref name="kind"/> in <paramref name="parent"/> with what Draw
        /// was given, then runs the kind's recorder (<see cref="Register"/>). A kind with no recorder throws <see cref="Unsupported"/>, so
        /// the host shows the window as a hidden uGUI one instead; a recorder that throws takes its node out again.
        /// </summary>
        public static SpecNode Draw(IPart parent, string kind, object model, string text, string part, Func<string> value)
        {
            SpecRecorder record = Of(kind) ?? throw Unsupported("Draw(\"" + kind + "\")");
            SpecNode n = Node(parent, kind, model, part: part, text: text);
            if (value != null) n.ReadsValue(value);
            try
            {
                record(n);
            }
            catch
            {
                n.Remove();
                throw;
            }
            return n;
        }

        // ---- the recorders ----

        /// <summary>A node that holds others, or none: a row, a column, a panel, a box, a grid, a flow, a property grid, a space, a rule.</summary>
        public static SpecNode Container(IPart parent, string kind, string text = null) => Node(parent, kind, text: text);

        /// <summary>A text: a label (<see cref="SpecKinds.Label"/>) or a paragraph, a '#key' or a literal.</summary>
        public static SpecNode Label(IPart parent, string text, string kind = SpecKinds.Label) => Node(parent, kind, text: text);

        /// <summary>A section header, shown while <paramref name="shown"/> (the "Section headers" setting, as the window was built).</summary>
        public static SpecNode Header(IPart parent, string text, bool shown)
        {
            SpecNode n = Node(parent, SpecKinds.Header, text: text);
            if (!shown) n.AddVisible(() => false);
            return n;
        }

        /// <summary>A read-out whose value is read when asked (a bound label), sized from <paramref name="template"/> (null: its value).</summary>
        public static SpecNode Readout(IPart parent, string template, Func<string> value)
        {
            SpecNode n = Node(parent, SpecKinds.Readout);
            n.Template = template;
            n.ReadsValue(value ?? throw new ArgumentNullException(nameof(value)));
            return n;
        }

        /// <summary>A read-out a sync fills with characters (a live label), sized from <paramref name="template"/>.</summary>
        public static SpecNode Chars(IPart parent, string template, CharBuffer chars)
        {
            SpecNode n = Node(parent, SpecKinds.Readout);
            n.Template = template;
            n.ReadsChars(chars);
            return n;
        }

        /// <summary>A small upper-case pill of text (its tone is the uGUI view's look only).</summary>
        public static SpecNode Badge(IPart parent, string text) => Node(parent, SpecKinds.Badge, text: text);

        /// <summary>
        /// A button: its <see cref="ButtonModel"/> runs <paramref name="onClick"/> on a press (an agent's), enabled while the node is
        /// (<see cref="SpecNode.EnableWhen"/>), named by its text as shown. <paramref name="part"/>: its style part (a role's).
        /// </summary>
        public static SpecNode Button(IPart parent, string text, Action onClick, string part, out ButtonModel model)
        {
            SpecNode n = Node(parent, SpecKinds.Button, part: part ?? StyleParts.Button, text: text);
            SpecNode node = n;
            model = new ButtonModel(onClick, node.EnabledNowFunc, () => node.ShownText != null ? node.ShownText() : Shown(node.Spec, node.Text));
            n.Model = model;
            if (text != null && text.Length > 1 && text[0] == '#') n.Name = n.Spec.Commits.NameScope + text;
            return n;
        }

        /// <summary>
        /// A button that repeats while held (<see cref="Button"/> with a <see cref="HoldRepeat"/> of <paramref name="action"/>): a press
        /// runs the action once.
        /// </summary>
        public static SpecNode RepeatButton(IPart parent, string text, Action action, string part, out ButtonModel model)
        {
            SpecNode n = Button(parent, text, () => { }, part, out model);
            model.AttachHold(new HoldRepeat(action));
            return n;
        }

        /// <summary>
        /// A switch with three positions (<paramref name="names"/>, the right one "on"): a <see cref="Switch3Model"/> on a target of
        /// kind "Switch3". The position's name beside it is a read-out of its own (the model's <see cref="Switch3Model.ShownName"/>).
        /// </summary>
        public static SpecNode Switch3(IPart parent, string[] names, Func<int> get, Action<int> set, string label, out Switch3Model model)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<int> t = In(parent).Spec.Commits.Target("Switch3", get, set);
            SpecNode n = Node(parent, "Switch3", null, t, StyleParts.Switch);
            var made = new Switch3Model(names, get, t.Set, n.EnabledNowFunc);
            model = made;
            t.Model = n.Model = made;
            Labelled(n, t, label);
            AddSync(n, made.Sync);
            return n;
        }

        /// <summary>
        /// A row or a grid of buttons, one chosen (a selection grid): a <see cref="ChoiceModel"/> listed as a grid, on a target of kind
        /// "SelectionGrid". <paramref name="columns"/>: its columns (0: one row).
        /// </summary>
        public static SpecNode Grid(IPart parent, string[] items, Func<int> get, Action<int> set, string label, int columns, out ChoiceModel model)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            label = label ?? LabelBefore(parent);
            CommitTarget<int> t = In(parent).Spec.Commits.Target("SelectionGrid", get, set);
            SpecNode n = Node(parent, "SelectionGrid", null, t);
            var choice = new ChoiceModel(items.Length, get, t.Set)
            {
                ItemLabels = new string[items.Length], ItemStyle = StyleParts.ButtonChosen, Listing = ChoiceListing.Grid
            };
            for (int i = 0; i < items.Length; i++) choice.ItemLabels[i] = Shown(n.Spec, items[i]) ?? "";
            if (columns > 0) choice.Columns = columns;
            choice.EnabledWhen = n.EnabledNowFunc;
            model = choice;
            t.Model = n.Model = choice;
            Labelled(n, t, label);
            AddSync(n, choice.Sync);
            return n;
        }

        /// <summary>
        /// [&lt;] entry [&gt;]: a <see cref="ChoiceModel"/> that steps through its entries (<paramref name="countOf"/>, read when asked;
        /// null: <paramref name="count"/>), wrapping around, on a target of kind "ArrowSelector". Its entries are named by their number;
        /// <paramref name="shown"/>, the text of the entry it is on, is a read-out inside it (null: none).
        /// </summary>
        public static SpecNode Arrows(IPart parent, Func<int> get, Action<int> set, int count, Func<int> countOf, Func<string> shown, string name,
            out ChoiceModel model)
        {
            name = name ?? LabelBefore(parent);
            CommitTarget<int> t = In(parent).Spec.Commits.Target("ArrowSelector", get, set);
            SpecNode n = Node(parent, "ArrowSelector", null, t);
            ChoiceModel choice = countOf != null ? new ChoiceModel(countOf, get, t.Set) : new ChoiceModel(Math.Max(0, count), get, t.Set);
            choice.ItemLabel = i => "#" + i;
            choice.Listing = ChoiceListing.Cycle;
            // its entries have no part of their own on screen
            choice.ItemStyle = null;
            choice.EnabledWhen = n.EnabledNowFunc;
            model = choice;
            t.Model = n.Model = choice;
            Labelled(n, t, name);
            AddSync(n, choice.Sync);
            if (shown != null) n.Add(SpecKinds.Readout).ReadsValue(shown);
            return n;
        }

        /// <summary>
        /// A group of toggle buttons: a <see cref="ToggleGroupModel"/> of <paramref name="items"/> (<paramref name="itemStyle"/>: their
        /// style part), on a target of kind "ToggleGroup" whose value is the names of the items that are on.
        /// </summary>
        public static SpecNode ToggleGroup(IPart parent, string[] items, bool multiple, bool deselectable, bool loop, int columns, string itemStyle,
            string label, out ToggleGroupModel model)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            label = label ?? LabelBefore(parent);
            SpecNode at = In(parent);
            var group = new ToggleGroupModel(items.Length)
            {
                Multiple = multiple, Deselectable = deselectable, Loop = loop, Columns = columns, ItemLabels = new string[items.Length], ItemStyle = itemStyle
            };
            for (int i = 0; i < items.Length; i++) group.ItemLabels[i] = Shown(at.Spec, items[i]) ?? "";
            model = group;
            // read and set by its items' names; a press makes no commit of its own (view state of the group)
            CommitTarget<string> t = at.Spec.Commits.Target("ToggleGroup", () => group.NamesText, s => group.SetNames(s, CommitPath.Resolve(ChangeSource.Pointer)));
            t.Model = group;
            SpecNode n = Node(parent, "ToggleGroup", group, t);
            group.EnabledWhen = n.EnabledNowFunc;
            Labelled(n, t, label);
            AddSync(n, group.Sync);
            return n;
        }

        /// <summary>
        /// An on/off control: a switch (<paramref name="kind"/> "Switch", a switch row's or a toggle's too) or a check box ("CheckBox"), a
        /// <see cref="ToggleModel"/> on a target of the window's path. <paramref name="persist"/>: its edits mark the settings changed.
        /// </summary>
        public static SpecNode Toggle(IPart parent, string kind, string label, Func<bool> get, Action<bool> set, string part, bool persist = true)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<bool> t = In(parent).Spec.Commits.Target(kind, get, set, null, null, persist);
            SpecNode n = Node(parent, kind, null, t, part);
            var m = new ToggleModel(kind == "CheckBox" ? ToggleKind.CheckBox : kind == "Chip" ? ToggleKind.Chip : ToggleKind.Switch, get, t.Set, n.EnabledNowFunc);
            t.Model = n.Model = m;
            Labelled(n, t, label);
            AddSync(n, m.Sync);
            return n;
        }

        /// <summary>
        /// One choice out of several (a segmented bar, tabs, pills): a <see cref="ChoiceModel"/> of <paramref name="items"/> (each a '#key'
        /// or a text, shown through the path's <see cref="CommitPath.ShowLabel"/>), on a target of <paramref name="kind"/>.
        /// </summary>
        public static SpecNode Choice(IPart parent, string kind, string[] items, Func<int> get, Action<int> set, string label, PartRole role,
            string itemStyle, out ChoiceModel model)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            label = label ?? LabelBefore(parent);
            CommitTarget<int> t = In(parent).Spec.Commits.Target(kind, get, set);
            SpecNode n = Node(parent, kind, null, t);
            var choice = new ChoiceModel(items.Length, get, t.Set) { ItemLabels = new string[items.Length], ItemRole = role, ItemStyle = itemStyle };
            for (int i = 0; i < items.Length; i++) choice.ItemLabels[i] = Shown(n.Spec, items[i]) ?? "";
            SpecNode node = n;
            choice.EnabledWhen = node.EnabledNowFunc;
            model = choice;
            t.Model = n.Model = choice;
            Labelled(n, t, label);
            AddSync(n, choice.Sync);
            return n;
        }

        /// <summary>
        /// The list of a master-detail, in its scroll: a <see cref="ChoiceModel"/> of <paramref name="count"/> options named by
        /// <paramref name="name"/> (a '#key' or a text), where nothing chosen is allowed. A selection rather than a setting: its commit
        /// is no edit for the owner to save.
        /// </summary>
        public static SpecNode MasterList(IPart parent, int count, Func<int, string> name, Func<int> get, Action<int> set, string label, out ChoiceModel model)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            CommitTarget<int> t = In(parent).Spec.Commits.Target("MasterDetail", get, set, null, null, false);
            SpecNode n = Node(parent, "MasterDetail", null, t);
            var choice = new ChoiceModel(count, get, t.Set) { ItemLabels = new string[count], ItemRole = PartRole.Option, ItemStyle = StyleParts.ListRow };
            for (int i = 0; i < count; i++) choice.ItemLabels[i] = Shown(n.Spec, name(i)) ?? "";
            choice.EnabledWhen = n.EnabledNowFunc;
            model = choice;
            t.Model = n.Model = choice;
            Labelled(n, t, label);
            AddSync(n, choice.Sync);
            return n;
        }

        /// <summary>A value with its nudges ([−][value][+]): a <see cref="StepperModel"/> whose nudges call <paramref name="add"/>.</summary>
        public static SpecNode Stepper(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, Func<bool> valid,
            string label, out StepperModel model)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<string> t = In(parent).Spec.Commits.Target("Stepper", text, setText);
            SpecNode n = Node(parent, "Stepper", null, t);
            var made = new StepperModel(text, t.Set, (d, source) => t.Apply(d, add, source), step, valid, () => t.BeginGroup(true), t.EndGroup)
            {
                EnabledWhen = n.EnabledNowFunc
            };
            model = made;
            t.Model = n.Model = made;
            Labelled(n, t, label);
            AddSync(n, made.Sync);
            return n;
        }

        /// <summary>
        /// A text field written as typed: a <see cref="TextFieldModel"/>, or with <paramref name="range"/> a <see cref="NumberModel"/> that
        /// writes only a number in it. Its model takes input only while the node is enabled.
        /// </summary>
        public static SpecNode Field(IPart parent, Func<string> get, Action<string> set, Func<bool> valid, string label, NumberRange range)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<string> t = In(parent).Spec.Commits.Target("Field", get, set);
            SpecNode n = Node(parent, "Field", null, t, StyleParts.Field);
            if (range != null)
            {
                NumberModel number = range.Make(get, t.Set, n.EnabledNowFunc);
                t.Model = n.Model = number;
                AddSync(n, number.Sync);
            }
            else
            {
                var text = new TextFieldModel(get, t.Set, TextCommit.AsTyped, null, valid, n.EnabledNowFunc);
                t.Model = n.Model = text;
                AddSync(n, text.Sync);
            }
            Labelled(n, t, label);
            return n;
        }

        /// <summary>
        /// An inline edit: a field node on an <see cref="InlineEditModel"/> (a target of kind "InlineEdit", as drawn), which writes a
        /// draft once when it parses (<paramref name="parses"/>, null: any text), cleaned by <paramref name="normalise"/>, and refuses
        /// while <paramref name="enabled"/> is false or the node is off.
        /// </summary>
        public static SpecNode InlineEdit(IPart parent, Func<string> get, Action<string> set, Func<string, bool> parses, Func<bool> enabled,
            Func<string, string> normalise, string label)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<string> t = In(parent).Spec.Commits.Target("InlineEdit", get, set);
            SpecNode n = Node(parent, "Field", null, t, StyleParts.Field);
            SpecNode node = n;
            Func<bool> on = enabled == null ? node.EnabledNowFunc : () => enabled() && node.EnabledNow;
            var made = new InlineEditModel(get, t.Set, parses, on, normalise);
            t.Model = n.Model = made;
            Labelled(n, t, label);
            AddSync(n, made.Sync);
            return n;
        }

        /// <summary>
        /// A time in seconds: a <see cref="TimeFieldModel"/> in <paramref name="calendar"/>, a duration or a date, where "-" is a value
        /// (NaN) with <paramref name="allowNone"/>. Its model takes input only while the node is enabled.
        /// </summary>
        public static SpecNode TimeField(IPart parent, string label, Func<double> get, Action<double> set, KspCalendar calendar, TimeFieldMode mode,
            bool allowNone, out TimeFieldModel model)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<double> t = In(parent).Spec.Commits.Target("TimeField", get, set);
            SpecNode n = Node(parent, "TimeField", null, t, StyleParts.Field);
            var made = new TimeFieldModel(get, t.Set, calendar, mode, n.EnabledNowFunc) { AllowNone = allowNone };
            model = made;
            t.Model = n.Model = made;
            Labelled(n, t, label);
            AddSync(n, made.Sync);
            return n;
        }

        /// <summary>
        /// A shortcut's key: a field node on a <see cref="ShortcutKeyModel"/> (a target of kind "ShortcutKey" whose value is the chord's
        /// key names), whose set binds the keys it names, as a drawn window's key capture binds the key pressed.
        /// </summary>
        public static SpecNode ShortcutKey(IPart parent, ShortcutKeyModel model, string label)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            label = label ?? LabelBefore(parent);
            CommitTarget<string> t = In(parent).Spec.Commits.Target("ShortcutKey", () => model.Text, model.Commit);
            SpecNode n = Node(parent, "Field", model, t, StyleParts.Field);
            t.Model = model;
            Labelled(n, t, label);
            return n;
        }

        /// <summary>
        /// A table: its <see cref="TableModel"/> (columns, rows, cells, selection, sort and hide), named by its label. Its owner syncs
        /// the model, as it does for a drawn table's grid.
        /// </summary>
        public static SpecNode Table(IPart parent, TableModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            return Node(parent, SpecKinds.Table, model, text: model.Label);
        }

        /// <summary>A slider from <paramref name="min"/> to <paramref name="max"/>: a <see cref="SliderModel"/>.</summary>
        public static SpecNode Slider(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, ScaleKind scale,
            out SliderModel model)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<float> t = In(parent).Spec.Commits.Target("Slider", get, set);
            SpecNode n = Node(parent, "Slider", null, t, StyleParts.Slider);
            var made = new SliderModel(get, t.Set, min, max, 0, () => t.BeginGroup(true), t.EndGroup, n.EnabledNowFunc, scale);
            model = made;
            t.Model = n.Model = made;
            Labelled(n, t, label);
            AddSync(n, made.Sync);
            return n;
        }

        /// <summary>
        /// A widget of its own (<see cref="SpecKinds.Custom"/>: a menu bar, a split button), which its <paramref name="model"/> describes;
        /// <paramref name="label"/>: the text its factory was given (null: none).
        /// </summary>
        public static SpecNode Custom(IPart parent, object model, string label)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            return Node(parent, SpecKinds.Custom, model, text: label);
        }

        /// <summary>A breadcrumb: a <see cref="SpecKinds.Custom"/> node on its model, whose enabled function is read once a frame.</summary>
        public static SpecNode Breadcrumb(IPart parent, BreadcrumbModel model)
        {
            SpecNode n = Custom(parent, model, null);
            AddSync(n, model.Sync);
            return n;
        }

        /// <summary>
        /// A slider with two thumbs from <paramref name="min"/> to <paramref name="max"/>: a <see cref="RangeSliderModel"/>, refusing while
        /// <paramref name="enabled"/> is false (null: never) or the node is off.
        /// </summary>
        public static SpecNode RangeSlider(IPart parent, Func<FloatRange> get, Action<FloatRange> set, float min, float max, float step, float minGap,
            string label, ScaleKind scale, Func<bool> enabled, out RangeSliderModel model)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<FloatRange> t = In(parent).Spec.Commits.Target("RangeSlider", get, set);
            SpecNode n = Node(parent, "RangeSlider", null, t, StyleParts.RangeSlider);
            Func<bool> on = enabled == null ? n.EnabledNowFunc : () => enabled() && n.EnabledNow;
            var made = new RangeSliderModel(get, t.Set, min, max, step, minGap, () => t.BeginGroup(true), t.EndGroup, on, scale);
            model = made;
            t.Model = n.Model = made;
            Labelled(n, t, label);
            AddSync(n, made.Sync);
            return n;
        }

        /// <summary>A drop-down: a <see cref="ComboModel"/> of <paramref name="entries"/> (read when asked), refusing while the node is off.</summary>
        public static SpecNode Combo(IPart parent, Func<int> get, Action<int> set, Func<string[]> entries, string label, out ComboModel model)
        {
            label = label ?? LabelBefore(parent);
            CommitTarget<int> t = In(parent).Spec.Commits.Target("ComboBox", get, set);
            SpecNode n = Node(parent, "ComboBox", null, t);
            SpecNode node = n;
            var made = new ComboModel(get, (i, source) =>
            {
                if (node.EnabledNow) t.Set(i, source);
            }, 1.0, entries) { EnabledWhen = node.EnabledNowFunc };
            model = made;
            t.Model = n.Model = made;
            Labelled(n, t, label);
            AddSync(n, made.Sync);
            return n;
        }

        /// <summary>
        /// A folding section or group (<paramref name="kind"/>): its <see cref="FoldModel"/> on <paramref name="store"/> under
        /// <paramref name="key"/> (a drawn window of the same title shares it), and its body, a panel shown while it is open, where its
        /// children go (<see cref="SpecNode.Body"/>). <paramref name="summary"/>: a read-out in its header, outside its body (null: none).
        /// </summary>
        public static SpecNode Fold(IPart parent, string kind, string title, Disclosure<string> store, string key, bool open, out FoldModel model,
            Func<string> summary = null)
        {
            SpecNode n = Node(parent, kind, part: StyleParts.FoldHeader, text: title);
            var fold = new FoldModel(store, key, open) { Label = Shown(n.Spec, title) };
            model = fold;
            n.Model = fold;
            SpecNode body = n.Add(SpecKinds.Panel);
            body.AddVisible(() => fold.IsOpen);
            n.Body = body;
            if (summary != null) n.Add(SpecKinds.Readout).ReadsValue(summary);
            return n;
        }

        /// <summary>
        /// The summary read-out in the header of a section <see cref="Fold"/> recorded (null: none), for its renderer: moved before the
        /// body, as the header is drawn, so an agent lists a drawn window's read-outs in the order they show.
        /// </summary>
        public static SpecNode HeaderSummary(SpecNode section)
        {
            SpecNode summary = null;
            foreach (SpecNode c in section.Children)
                if (c != section.Body && c.Kind == SpecKinds.Readout) summary = c;
            summary?.MoveBefore(section.Body);
            return summary;
        }

        /// <summary>A meter: its <see cref="GaugeModel"/>, synced each frame while shown (a hidden one is not read, as drawn).</summary>
        public static SpecNode Meter(IPart parent, string label, GaugeModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (model.Label == null) model.Label = label;
            SpecNode n = Node(parent, SpecKinds.Meter, model, text: label);
            SpecNode node = n;
            n.Spec.AddSync(() =>
            {
                if (node.Shown) model.Sync();
            });
            return n;
        }

        /// <summary>
        /// A split: a <see cref="SplitModel"/> of <paramref name="panels"/> panels, whose sizes are saved under <paramref name="id"/>
        /// and which takes input while <paramref name="enabled"/> holds (null: always) and its node is enabled. Its panels are nodes
        /// its renderer adds in it.
        /// </summary>
        public static SpecNode Split(IPart parent, int panels, bool horizontal, string id, Func<string, float[]> load,
            Action<string, float[], ChangeSource, ChangeReason> save, Func<bool> enabled, out SplitModel model)
        {
            SpecNode n = Node(parent, SpecKinds.Split);
            Func<bool> on = enabled == null ? n.EnabledNowFunc : () => enabled() && n.EnabledNow;
            model = new SplitModel(panels, horizontal, id, load, save, on);
            n.Model = model;
            return n;
        }

        /// <summary>
        /// A canvas, a picture drawn from its <paramref name="model"/>: a graph (its <see cref="ViewportModel"/>), a timeline, a node
        /// canvas, a 3D figure (its <see cref="OrbitModel"/>). What is drawn in it is its model's, no node. <paramref name="part"/>: the
        /// style part of its area (null: none).
        /// </summary>
        public static SpecNode Canvas(IPart parent, object model, string part = null)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            return Node(parent, SpecKinds.Canvas, model, part: part);
        }

        /// <summary>
        /// A form: a <see cref="FormModel"/> on the window's commit path (one Apply is one commit), named by <paramref name="label"/>.
        /// Its fields are nodes in it.
        /// </summary>
        public static SpecNode Form(IPart parent, string label, out FormModel model)
        {
            model = new FormModel(In(parent).Spec.Commits);
            SpecNode n = Node(parent, model.Target.Kind, model, model.Target);
            Labelled(n, model.Target, label);
            return n;
        }

        /// <summary>A row of pips: its <see cref="PipsModel"/>, synced each frame while shown, as <see cref="Meter"/>.</summary>
        public static SpecNode Pips(IPart parent, PipsModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            SpecNode n = Node(parent, SpecKinds.Pips, model, text: model.Label);
            SpecNode node = n;
            n.Spec.AddSync(() =>
            {
                if (node.Shown) model.Sync();
            });
            return n;
        }

        /// <summary>A status strip: its <see cref="StatusModel"/> of <paramref name="tone"/>, named by the first text inside it.</summary>
        public static SpecNode Status(IPart parent, Func<StatusTone> tone, out StatusModel model)
        {
            SpecNode n = Node(parent, SpecKinds.Status);
            SpecNode node = n;
            Func<string> shownText = () => FirstText(node);
            var made = new StatusModel(tone(), shownText);
            model = made;
            n.Model = made;
            n.Spec.AddSync(() => made.Sync(tone()));
            return n;
        }

        /// <summary>The first text a node shows (a label's, a read-out's), as a model shows it; null: none. Allocates: read it when asked.</summary>
        public static string FirstText(SpecNode n)
        {
            foreach (SpecNode d in n.Descendants())
            {
                if (d == n || !d.Shown) continue;
                string s = d.Value != null ? d.Value() : d.Kind == SpecKinds.Label || d.Kind == SpecKinds.Paragraph ? Shown(d.Spec, d.Text) : null;
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return null;
        }
    }
}
