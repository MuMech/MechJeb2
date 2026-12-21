using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;

namespace KodeKit
{
    // A headless window (HeadlessSpec): a window with no uGUI object, only its description. A view builds into it with the same code as
    // into a drawn window, through the factories' IPart overloads: in a headless window's part each records its node through
    // Headless.SpecRecorders (the model, its commit target on the window's path, its syncs) and builds nothing. A factory with no headless
    // form throws, naming itself. The agent bridge and the web page read and drive the window through its nodes' models.
    public partial class KodeWindow
    {
        // the headless windows open now, for the agent bridge (the drawn ones are found through their objects)
        static readonly List<KodeWindow> headlessOpen = new List<KodeWindow>();

        /// <summary>The headless windows made and not closed (<see cref="HeadlessSpec"/>, <see cref="CloseHeadless"/>), oldest first.</summary>
        public static IReadOnlyList<KodeWindow> HeadlessWindows => headlessOpen;

        KodeWindow(string title)
        {
            Commits = new CommitPath(title, () => UnityEngine.Time.frameCount) { Edited = () => Edited?.Invoke(), Describer = describeTarget, ShowLabel = showLabel };
            Commits.ObserverFailed += ObserverFailed;
            InitUndo(title);
            Commits.Committed += ReportAnyCommit;
            Commits.Settled += ReportAnySettled;
            spec = new WindowSpec(title, Commits);
            spec.SyncFailed += e => KodeLog.Error($"an update of headless window \"{title}\" threw (logged once, the others still run):", e);
            headlessOpen.Add(this);
        }

        /// <summary>
        /// A window with no uGUI object (<see cref="WindowSpec.Headless"/>): build its contents into <see cref="RootPart"/> with the IPart
        /// factories, run <see cref="Sync"/> each frame it is open, and <see cref="CloseHeadless"/> when it goes. Its parts are nodes with
        /// no view; a factory with no headless form throws <see cref="NotSupportedException"/> naming itself. Main thread.
        /// </summary>
        public static KodeWindow HeadlessSpec(string title) => new KodeWindow(title ?? "");

        // the window's name in a log line: its title as shown, its object's name, or a headless window's title
        string NameForLog => TitleText != null ? TitleText.tmpText.text : Root != null ? Root.name : Commits.Name;

        /// <summary>Whether it has no uGUI object (<see cref="HeadlessSpec"/>).</summary>
        public bool IsHeadlessWindow => spec != null && spec.Headless;

        /// <summary>
        /// Set by the host while a drawn window is shown only in a web page (built, but not on the game's screen: MechJeb's web-only
        /// windows). With <see cref="IsHeadlessWindow"/>, it makes <see cref="InPageOnly"/>.
        /// </summary>
        public bool ShownInPageOnly { get; set; }

        /// <summary>
        /// Whether the window is shown in a web page only, headless or drawn off the game's screen: a dialog an act on it raises is
        /// answered in the page (<see cref="Dialogs.InPageOnly"/>).
        /// </summary>
        public bool InPageOnly => IsHeadlessWindow || ShownInPageOnly;

        /// <summary>Whether it was closed (<see cref="CloseHeadless"/>; a drawn window: its object was destroyed).</summary>
        public bool IsGone => IsHeadlessWindow ? !headlessOpen.Contains(this) : Root == null;

        /// <summary>The window's own part, where a view builds its contents: its root object's, or a headless window's root node.</summary>
        public IPart RootPart => IsHeadlessWindow ? Spec.Root : PartOf(Root);

        /// <summary>
        /// Lets a headless window go: its targets leave its commit path (their groups end), its undo stack detaches, and the bridge no
        /// longer lists it. A drawn window is destroyed with its object instead.
        /// </summary>
        public void CloseHeadless()
        {
            if (!IsHeadlessWindow || !headlessOpen.Remove(this)) return;
            IReadOnlyList<CommitTarget> all = Commits.Targets;
            for (int i = all.Count - 1; i >= 0; i--) Commits.Remove(all[i]);
            Undo?.Detach();
        }

        /// <summary>Whether <paramref name="part"/> is in a headless window: a factory records its node there and builds nothing.</summary>
        public static bool InHeadless(IPart part) => part != null && part.Node.Spec.Headless;

        // the uGUI object a factory with no headless form builds in; in a headless window's part, the error naming that factory
        static UIObject UIOf(IPart parent, string factory)
        {
            if (InHeadless(parent)) throw SpecRecorders.Unsupported(factory);
            return UI(parent);
        }

        // ---- the factories' headless forms (KodeWindow.Parts.cs calls them in a headless window's part) ----

        static IPart HeaderHeadless(IPart parent, string text, bool always) => SpecRecorders.Header(parent, text, always || ShowHeaders);

        static IPart RuleHeadless(IPart parent) => SpecRecorders.Container(parent, SpecKinds.Rule);

        static IPart ButtonHeadless(IPart parent, string text, Action onClick, ButtonRole role, bool flexible) =>
            SpecRecorders.Button(parent, text, onClick, RolePartName(role), out _);

        static IPart ButtonHeadless(IPart parent, string text, Action onClick, bool flexible) =>
            SpecRecorders.Button(parent, text, onClick, StyleParts.Button, out _);

        static IPart ButtonHeadless(IPart parent, string text, Action onClick, bool flexible, out ButtonModel model) =>
            SpecRecorders.Button(parent, text, onClick, StyleParts.Button, out model);

        IPart SwitchHeadless(IPart parent, Func<bool> get, Action<bool> set, string label) =>
            SpecRecorders.Toggle(parent, "Switch", label, get, set, StyleParts.Switch);

        IPart SwitchRowHeadless(IPart parent, string text, Func<bool> get, Action<bool> set) =>
            SpecRecorders.Toggle(parent, "Switch", text, get, set, StyleParts.Switch);

        IPart ToggleHeadless(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            SpecRecorders.Toggle(parent, "Switch", text, get, set, StyleParts.Switch);

        IPart ToggleHeadless(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green) =>
            SpecRecorders.Toggle(parent, "Switch", text, get, set, StyleParts.Switch);

        IPart CheckBoxHeadless(IPart parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            SpecRecorders.Toggle(parent, "CheckBox", text, get, set, StyleParts.CheckBox);

        IPart CheckBoxHeadless(IPart parent, string text, Func<bool> get, Action<bool> set, Func<bool> green, string name) =>
            SpecRecorders.Toggle(parent, "CheckBox", string.IsNullOrEmpty(text) ? name : text, get, set, StyleParts.CheckBox);

        IPart GroupHeadless(IPart parent, string title, bool open)
        {
            if (!ShowHeaders) return SpecRecorders.Container(parent, SpecKinds.Column, title);
            return SpecRecorders.Fold(parent, SpecKinds.Group, title, sectionState, Commits.Name + "/" + title, open, out _);
        }

        IPart SectionHeadless(IPart parent, string title, bool open, string key) =>
            SpecRecorders.Fold(parent, SpecKinds.Section, title, sectionState, key ?? title, open, out _);

        // a segmented choice's model: its items' role and style as the drawn control's
        static void ChoiceLook(ChoiceStyle style, out PartRole role, out string itemStyle)
        {
            role = style == ChoiceStyle.Tabs ? PartRole.Tab : PartRole.Radio;
            itemStyle = style == ChoiceStyle.Joined ? StyleParts.Segment : style == ChoiceStyle.Tabs ? StyleParts.Tab : StyleParts.Pill;
        }

        IPart SegmentedHeadless(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, out ChoiceModel model, string label)
        {
            ChoiceLook(style, out PartRole role, out string itemStyle);
            return SpecRecorders.Choice(parent, "Segmented", items, get, set, label, role, itemStyle, out model);
        }

        IPart SegmentedHeadless(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, string label) =>
            SegmentedHeadless(parent, items, get, set, style, out _, label);

        // a tab's attention is its look only
        IPart SegmentedHeadless(IPart parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, Func<int, bool> attention, string label)
        {
            if (style != ChoiceStyle.Tabs) throw new ArgumentException("only Tabs have an attention look", nameof(style));
            return SegmentedHeadless(parent, items, get, set, style, out _, label);
        }

        IPart StepperHeadless(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid,
            bool repeat, string label, out StepperModel model) =>
            SpecRecorders.Stepper(parent, text, setText, add, step, valid, label, out model);

        IPart StepperHeadless(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width, Func<bool> valid,
            bool repeat, string label) =>
            StepperHeadless(parent, text, setText, add, step, width, valid, repeat, label, out _);

        IPart SliderHeadless(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, ScaleKind scale, out SliderModel model) =>
            SpecRecorders.Slider(parent, get, set, min, max, label, scale, out model);

        IPart SliderHeadless(IPart parent, Func<float> get, Action<float> set, float min, float max, string label, ScaleKind scale) =>
            SliderHeadless(parent, get, set, min, max, label, scale, out _);

        IPart SliderHeadless(IPart parent, Func<float> get, Action<float> set, float min, float max, string label) =>
            SliderHeadless(parent, get, set, min, max, label, ScaleKind.Linear, out _);

        IPart BadgeHeadless(IPart parent, string text, Tone tone) => SpecRecorders.Badge(parent, text);

        IPart StatusBarHeadless(IPart parent, Func<Tone> tone) => SpecRecorders.Status(parent, () => (StatusTone)tone(), out _);

        // a meter's handle is its uGUI parts: none here (the node carries the model)
        MeterHandle MeterHeadless(IPart parent, string label, GaugeModel model, string template)
        {
            SpecRecorders.Meter(parent, label, model);
            return null;
        }

        static IPart UniformGridHeadless(IPart parent, int columns, float spacing) => SpecRecorders.Container(parent, SpecKinds.Grid);

        static IPart FlowWrapHeadless(IPart parent, float spacing) => SpecRecorders.Container(parent, SpecKinds.Flow);

        PropertyGrid PropertiesHeadless(IPart parent) => new PropertyGrid(this, SpecRecorders.Container(parent, SpecKinds.Columns));

        static IPart PanelHeadless(IPart parent) => SpecRecorders.Container(parent, SpecKinds.Panel);

        static IPart ListBoxHeadless(IPart parent) => SpecRecorders.Container(parent, SpecKinds.Column);

        static IPart ParagraphHeadless(IPart parent, string text) => SpecRecorders.Label(parent, text, SpecKinds.Paragraph);

        static IPart RowHeadless(IPart parent) => SpecRecorders.Container(parent, SpecKinds.Row);

        static IPart BoxHeadless(IPart parent) => SpecRecorders.Container(parent, SpecKinds.Box);

        static void FlexibleSpaceHeadless(IPart parent) => SpecRecorders.Container(parent, SpecKinds.Space);

        static void SpaceHeadless(IPart parent, float w) => SpecRecorders.Container(parent, SpecKinds.Space);

        static IPart LabelHeadless(IPart parent, string text, bool flexible) => SpecRecorders.Label(parent, text);

        // a read-out filled with characters later (LiveText, a CharText's buffer)
        static IPart LiveLabelHeadless(IPart parent, string template, bool flexible) => SpecRecorders.Chars(parent, template, new CharBuffer());

        IPart BoundLabelHeadless(IPart parent, string template, Func<string> value, bool flexible) => SpecRecorders.Readout(parent, template, value);

        IPart BoundLabelHeadless(IPart parent, Func<string> value, bool flexible) => SpecRecorders.Readout(parent, null, value);

        // ---- parts with callbacks on parts (both kinds of window) ----

        /// <summary>
        /// A panel shown while <paramref name="visible"/> holds, its contents made the first time it shows, by <paramref name="build"/> on
        /// the panel's part: <see cref="LazyPanel(UIObject, Func{bool}, Action{Layout})"/> for a view that builds with parts, in a drawn or
        /// a headless window.
        /// </summary>
        public IPart LazyPanelPart(IPart parent, Func<bool> visible, Action<IPart> build)
        {
            if (!InHeadless(parent)) return LazyPanel(parent, visible, l => build(PartOf(l)));
            IPart panel = PanelHeadless(parent);
            panel.Node.AddVisible(visible);
            BuildHeadlessWhenShown(panel, build);
            return panel;
        }

        /// <summary>
        /// A collapsible section whose contents <paramref name="build"/> makes, on the section's part, the first time it is open:
        /// <see cref="Section(UIObject, string, bool, Action{Layout}, string)"/> for a view that builds with parts, in either kind of window.
        /// </summary>
        public IPart SectionPart(IPart parent, string title, bool open, Action<IPart> build, string key = null)
        {
            if (!InHeadless(parent)) return Section(parent, title, open, l => build(PartOf(l)), key);
            IPart section = SectionHeadless(parent, title, open, key);
            BuildHeadlessWhenShown(section, build);
            return section;
        }

        /// <summary>
        /// <see cref="SectionPart(IPart, string, bool, Action{IPart}, string)"/> with a <paramref name="summary"/> beside the title (read
        /// each frame: return cached strings), as <see cref="Section(UIObject, string, bool, Action{Layout}, string, Func{string})"/>: in a
        /// headless window a read-out node in the section's header, outside its body.
        /// </summary>
        public IPart SectionPart(IPart parent, string title, bool open, Action<IPart> build, string key, Func<string> summary)
        {
            if (!InHeadless(parent)) return Section(parent, title, open, l => build(PartOf(l)), key, summary);
            IPart section = SectionHeadless(parent, title, open, key);
            if (summary != null) section.Node.Add(SpecKinds.Readout).ReadsValue(summary);
            BuildHeadlessWhenShown(section, build);
            return section;
        }

        // builds now if shown, else in the first sync where it is, in its own scope (as BuildWhenShown)
        void BuildHeadlessWhenShown(IPart part, Action<IPart> build)
        {
            string scope = NextPanelScope();
            var lazy = new LazyBuild();
            SpecNode body = part.Node.Body;
            if (lazy.Take(body.Shown))
            {
                BuildInScope(scope, build, part);
                return;
            }
            AddSync(() =>
            {
                if (lazy.Built || !lazy.Take(body.Shown)) return;
                BuildInScope(scope, build, part);
                AnyContentsChanged?.Invoke(this);
            });
        }

        /// <summary>
        /// A read-out whose value is <paramref name="text"/>'s characters, filled by a sync (<see cref="CharText"/> on a live label): the
        /// cell's text in a drawn window, the node's characters in a headless one. Returns the text to fill and commit.
        /// </summary>
        public static CharText LiveText(IPart parent, string template, bool flexible) => LiveText(parent, template, flexible, out _);

        /// <summary><see cref="LiveText(IPart, string, bool)"/>, with the read-out's part.</summary>
        public static CharText LiveText(IPart parent, string template, bool flexible, out IPart cell)
        {
            cell = LiveLabel(parent, template, flexible);
            if (!InHeadless(parent)) return new CharText(TextOf(cell));
            var text = new CharText(null);
            cell.Node.ReadsChars(text.Chars);
            return text;
        }

        // ---- handles on button parts ----

        /// <summary>
        /// <see cref="TitleButton"/> in a drawn window; in a headless one, which has no title bar, a button where it is called in the
        /// root (call it first and it heads the window's description).
        /// </summary>
        public IPart TitleButtonPart(string text, Action onClick) =>
            IsHeadlessWindow ? Button(RootPart, text, onClick) : PartOf(TitleButton(text, onClick));

        /// <summary>
        /// <see cref="IconButton(IPart, UnityEngine.Sprite, Action)"/> in a drawn window; in a headless one, whose buttons have no picture,
        /// a button named by <paramref name="name"/> (a text or a '#key').
        /// </summary>
        public static IPart IconButtonPart(IPart parent, UnityEngine.Sprite icon, string name, Action onClick) =>
            InHeadless(parent) ? Button(parent, name, onClick) : IconButton(parent, icon, onClick);

        /// <summary>
        /// <see cref="TitleIcon"/> in a drawn window; in a headless one, which has no title bar, a button named by
        /// <paramref name="tooltip"/> (a text or a '#key') where it is called in the root, as <see cref="TitleButtonPart"/>.
        /// </summary>
        public IPart TitleIconPart(UnityEngine.Sprite icon, string tooltip, Action onClick) =>
            IsHeadlessWindow ? Button(RootPart, tooltip, onClick) : PartOf(TitleIcon(icon, tooltip, onClick));

        /// <summary>
        /// A table on <paramref name="model"/>: drawn, its <see cref="TableGrid"/> (<paramref name="grid"/>; the owner calls its
        /// <see cref="TableGrid.Draw"/> after a model sync); headless, the model's node alone, which the page draws, and
        /// <paramref name="grid"/> null. Returns the table's part.
        /// </summary>
        public static IPart TableGridPart(IPart parent, TableModel model, out TableGrid grid)
        {
            if (InHeadless(parent))
            {
                grid = null;
                return SpecRecorders.Table(parent, model);
            }
            grid = new TableGrid(UI(parent), model);
            return PartOf(grid.Root);
        }

        /// <summary>
        /// Runs <paramref name="relocalize"/> after a language switch relocalizes a drawn window (<see cref="WindowBehaviour.AddRelocalize"/>);
        /// nothing in a headless window, which its host builds again for the new language.
        /// </summary>
        public void OnRelocalize(Action relocalize)
        {
            if (!IsHeadlessWindow) Behaviour.AddRelocalize(relocalize);
        }

        /// <summary>A button part's padding (<see cref="Padded(UIButton, int)"/>); its look only, so nothing in a headless window.</summary>
        public static IPart Padded(IPart button, int padding = 8)
        {
            if (!InHeadless(button)) Padded(ObjectOf(button).GetComponent<UIButton>(), padding);
            return button;
        }

        /// <summary>A button part whose role follows a state (<see cref="BindRole(UIButton, Func{ButtonRole})"/>): in a headless window, its node's part.</summary>
        public void BindRole(IPart button, Func<ButtonRole> role)
        {
            if (!InHeadless(button))
            {
                BindRole(ObjectOf(button).GetComponent<UIButton>(), role);
                return;
            }
            SpecNode node = button.Node;
            ButtonRole shown = role();
            node.Part = RolePartName(shown);
            AddSync(() =>
            {
                ButtonRole r = role();
                if (r == shown) return;
                shown = r;
                node.Part = RolePartName(r);
            });
        }

        /// <summary>Names a button part for the agent bridge (<see cref="NameButton(UIButton, string)"/>).</summary>
        public static void NameButton(IPart button, string name)
        {
            if (button == null || string.IsNullOrEmpty(name)) return;
            if (InHeadless(button)) button.Node.Name = button.Node.Spec.Commits.NameScope + name;
            else NameButton(ObjectOf(button), name);
        }

        /// <summary>
        /// Takes input on <paramref name="part"/> and all it holds only while <paramref name="enabled"/> holds: a drawn part's
        /// <c>CanvasGroup</c> (its controls fade with their own disabled look), a headless part's node (its models refuse input).
        /// </summary>
        public void EnableWhen(IPart part, Func<bool> enabled)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (InHeadless(part))
            {
                part.Node.EnableWhen(enabled);
                return;
            }
            UnityEngine.GameObject go = ObjectOf(part);
            UnityEngine.CanvasGroup group = go.GetComponent<UnityEngine.CanvasGroup>() ?? go.AddComponent<UnityEngine.CanvasGroup>();
            bool shown = enabled();
            group.interactable = group.blocksRaycasts = shown;
            AddSync(() =>
            {
                bool on = enabled();
                if (on == shown) return;
                shown = on;
                group.interactable = group.blocksRaycasts = on;
            });
        }

        /// <summary>
        /// A control that takes input only while <paramref name="enabled"/> holds, in its skin's disabled look otherwise: a drawn part's
        /// <c>Selectable</c> (<paramref name="control"/>, else the first one in the part), a headless part's node (its models refuse
        /// input). Unlike <see cref="EnableWhen"/>, a drawn part gets no <c>CanvasGroup</c>: only that control changes. Pass a row as
        /// <paramref name="part"/> with the control in it when the control's own part isn't at hand (a field).
        /// </summary>
        public void Interactable(IPart part, Func<bool> enabled, UnityEngine.UI.Selectable control = null)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (enabled == null) throw new ArgumentNullException(nameof(enabled));
            if (InHeadless(part))
            {
                part.Node.EnableWhen(enabled);
                return;
            }
            UnityEngine.UI.Selectable s = control != null ? control : ObjectOf(part).GetComponentInChildren<UnityEngine.UI.Selectable>(true);
            if (s == null) throw new ArgumentException("no Selectable in the part", nameof(part));
            s.interactable = enabled();
            AddSync(() =>
            {
                bool e = enabled();
                if (s.interactable != e) s.interactable = e;
            });
        }

        /// <summary>
        /// <see cref="Interactable"/> on every button in <paramref name="part"/> (a drop-down's row, which holds three buttons while it is
        /// drawn as an arrow selector); a headless part's node.
        /// </summary>
        public void InteractableAll(IPart part, Func<bool> enabled)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (InHeadless(part))
            {
                part.Node.EnableWhen(enabled);
                return;
            }
            foreach (UIButton b in ObjectOf(part).GetComponentsInChildren<UIButton>(true))
                Interactable(part, enabled, b.GetComponent<UnityEngine.UI.Button>());
        }

        /// <summary>A label part's text flush right in its cell (a read-out's value); its look only, so nothing in a headless window.</summary>
        public static IPart AlignRight(IPart label)
        {
            if (!InHeadless(label)) TextOf(label).alignment = TMPro.TextAlignmentOptions.Right;
            return label;
        }

        /// <summary>A label part's text centred in its cell (a title over a list); its look only, so nothing in a headless window.</summary>
        public static IPart AlignCenter(IPart label)
        {
            if (!InHeadless(label)) TextOf(label).alignment = TMPro.TextAlignmentOptions.Center;
            return label;
        }

        /// <summary>
        /// Shows a label part's text only while <paramref name="visible"/> holds, its cell keeping its place in a drawn window (a live or
        /// bound label's text inside its fixed cell); in a headless window, the label's node.
        /// </summary>
        public void VisibleText(IPart label, Func<bool> visible)
        {
            if (label == null) throw new ArgumentNullException(nameof(label));
            if (InHeadless(label)) label.Node.AddVisible(visible);
            else Visible(TextOf(label).gameObject, visible);
        }

        /// <summary>Whether a part is shown now, read each frame: a drawn one's object is active in the hierarchy, a headless one's node is shown.</summary>
        public static Func<bool> ShownOf(IPart part)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (InHeadless(part))
            {
                SpecNode n = part.Node;
                return () => n.Shown;
            }
            UnityEngine.GameObject go = ObjectOf(part);
            return () => go.activeInHierarchy;
        }

        /// <summary>
        /// Whether a section or group part is open now, read each frame: a drawn one's body is active, a headless one's fold is open.
        /// </summary>
        public static Func<bool> OpenOf(IPart section)
        {
            if (section == null) throw new ArgumentNullException(nameof(section));
            if (InHeadless(section))
            {
                SpecNode n = section.Node;
                if (n.Model is FoldModel fold) return () => fold.IsOpen;
                SpecNode body = n.Body;
                return () => body.VisibleNow;
            }
            UnityEngine.GameObject go = UI(section).gameObject;
            return () => go.activeSelf;
        }

        /// <summary>
        /// A drop-down on a part (<see cref="ComboBox"/>): in a drawn window the combo, handed out as <paramref name="box"/> for its
        /// options; in a headless one its node, with a <see cref="ComboModel"/> on <paramref name="entries"/>, and <paramref name="box"/>
        /// null. <paramref name="enabled"/>: the combo takes input only while it holds (<see cref="ComboBox.Enabled"/>).
        /// </summary>
        public IPart Combo(IPart parent, Func<int> get, Action<int> set, Func<string[]> entries, out ComboBox box, string name = null,
            Func<bool> enabled = null, bool flexible = true, Func<int, UnityEngine.Color> dots = null)
        {
            if (InHeadless(parent))
            {
                box = null;
                SpecNode n = SpecRecorders.Combo(parent, get, set, entries, name, out _);
                if (enabled != null) n.EnableWhen(enabled);
                return n;
            }
            box = new ComboBox(this, UI(parent), get, set, entries, flexible, dots, name) { Enabled = enabled };
            return PartOf(box.Button);
        }

        /// <summary>A button part whose text follows <paramref name="text"/> (read each frame: return cached strings).</summary>
        public IPart BoundButton(IPart parent, Func<string> text, Action click, bool flexible = false)
        {
            if (InHeadless(parent))
            {
                IPart b = SpecRecorders.Button(parent, text(), click, StyleParts.Button, out _);
                SpecNode node = b.Node;
                AddSync(() =>
                {
                    string s = text();
                    if (!ReferenceEquals(s, node.Text)) node.Text = s;
                });
                return b;
            }
            IPart part = Button(parent, text(), click, flexible);
            UIButton button = ObjectOf(part).GetComponent<UIButton>();
            string last = text();
            AddSync(() =>
            {
                string s = text();
                if (s == last) return;
                last = s;
                button.Text(s);
            });
            return part;
        }
    }
}
