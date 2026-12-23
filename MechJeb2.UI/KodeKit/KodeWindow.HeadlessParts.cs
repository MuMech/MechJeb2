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

        /// <summary>The window's name in a log line: its title as shown, its object's name, or a headless window's title.</summary>
        public string NameForLog => TitleText != null ? TitleText.tmpText.text : Root != null ? Root.name : Commits.Name;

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

        // a node that takes the width left in its row when its factory was told so
        static SpecNode Placed(SpecNode n, bool grow)
        {
            n.Grow = grow;
            return n;
        }

        static Func<StatusTone> StatusOf(Func<Tone> tone) => tone == null ? null : (Func<StatusTone>)(() => (StatusTone)tone());

        static Func<StatusTone> StatusOf(Func<bool> green) => green == null ? null : (Func<StatusTone>)(() => green() ? StatusTone.Good : StatusTone.Normal);

        // a toggle with its text beside it (none: the box or switch alone)
        static SpecNode WithText(SpecNode n, string text, Func<StatusTone> tone)
        {
            n.ShowsText = !string.IsNullOrEmpty(text);
            // a drawn one is a row, which takes the width left in the row it is in
            n.Grow = n.ShowsText;
            n.Tone = tone;
            return n;
        }

        // ---- parts with callbacks on parts (both kinds of window) ----

        /// <summary>
        /// A panel shown while <paramref name="visible"/> holds, its contents made the first time it shows, by <paramref name="build"/> on
        /// the panel's part: <see cref="LazyPanel(IPart,Func{bool}, Action{Layout})"/> for a view that builds with parts, in a drawn or
        /// a headless window.
        /// </summary>
        public IPart LazyPanelPart(IPart parent, Func<bool> visible, Action<IPart> build)
        {
            IPart panel = Panel(parent);
            Visible(panel, visible);
            BuildPartWhenShown(panel, build);
            return panel;
        }

        /// <summary>
        /// A collapsible section whose contents <paramref name="build"/> makes, on the section's part, the first time it is open:
        /// <see cref="Section(IPart, string, bool, Action{Layout}, string)"/> for a view that builds with parts, in either kind of window.
        /// </summary>
        public IPart SectionPart(IPart parent, string title, bool open, Action<IPart> build, string key = null) =>
            SectionPart(parent, title, open, build, key, null);

        /// <summary>
        /// <see cref="SectionPart(IPart, string, bool, Action{IPart}, string)"/> with a <paramref name="summary"/> beside the title (read
        /// each frame: return cached strings), as <see cref="Section(IPart, string, bool, Action{Layout}, string, Func{string})"/>: in a
        /// headless window a read-out node in the section's header, outside its body.
        /// </summary>
        public IPart SectionPart(IPart parent, string title, bool open, Action<IPart> build, string key, Func<string> summary)
        {
            SpecNode n = SpecRecorders.Fold(parent, SpecKinds.Section, title, sectionState, key ?? title, open, out _, summary);
            IPart section = Render(n, new SpecArgs { Open = open, Key = key, Lazy = true });
            BuildPartWhenShown(section, build);
            return section;
        }

        // builds now if shown, else in the first sync where it is, in its own scope (as BuildWhenShown). A drawn body is shown while its
        // object is on screen, which TMP needs to set up (a window's root is inactive while it is made; its node says shown)
        void BuildPartWhenShown(IPart part, Action<IPart> build)
        {
            string scope = NextPanelScope();
            var lazy = new LazyBuild();
            SpecNode body = part.Node.Body;
            bool Shown() => body.View is UnityEngine.GameObject drawn ? drawn.activeInHierarchy : body.Shown;
            if (lazy.Take(Shown()))
            {
                BuildInScope(scope, build, part);
                return;
            }
            AddSync(() =>
            {
                if (lazy.Built || !lazy.Take(Shown())) return;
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
            return new CharText(null, cell.Node.Chars);
        }

        // ---- handles on button parts ----

        /// <summary>
        /// <see cref="TitleButton"/> in a drawn window; in a headless one, a button of the root marked as its title bar's
        /// (<see cref="SpecNode.InTitle"/>), which a page draws there.
        /// </summary>
        public IPart TitleButtonPart(string text, Action onClick) =>
            Render(TitleRecorded(text, null, onClick), new SpecArgs { Click = onClick, Title = true });

        /// <summary>
        /// <see cref="IconButton(IPart, UnityEngine.Sprite, Action)"/> in a drawn window; in a headless one, a button named by
        /// <paramref name="name"/> (a text or a '#key'), with the icon on its node for a page.
        /// </summary>
        public static IPart IconButtonPart(IPart parent, UnityEngine.Sprite icon, string name, Action onClick)
        {
            SpecNode n = SpecRecorders.Button(parent, name, onClick, StyleParts.Button, out _);
            n.Icon = icon;
            return Render(n, new SpecArgs { Click = onClick, Icon = icon });
        }

        /// <summary>
        /// <see cref="TitleIcon"/> in a drawn window; in a headless one, a button named by <paramref name="tooltip"/> (a text or a
        /// '#key') with the icon on its node, marked as the title bar's as <see cref="TitleButtonPart"/>.
        /// </summary>
        public IPart TitleIconPart(UnityEngine.Sprite icon, string tooltip, Action onClick) =>
            Render(TitleRecorded(tooltip, icon, onClick), new SpecArgs { Click = onClick, Icon = icon, Title = true });

        // a title-bar button's node: a text, or an icon named by it; in the title row, or in the root of a window that has none
        SpecNode TitleRecorded(string text, UnityEngine.Sprite icon, Action onClick)
        {
            SpecNode n = SpecRecorders.Button(TitleNode ?? Spec.Root, text, onClick, icon != null ? StyleParts.TitleIcon : StyleParts.Button, out _);
            n.InTitle = true;
            n.Icon = icon;
            return n;
        }

        /// <summary>
        /// A table on <paramref name="model"/>: its owner syncs the model at its rate, and the table follows each sync. Drawn, it is a
        /// <see cref="TableGrid"/>, each row with a hover card that <paramref name="rowCard"/> fills (null: none); a page draws the
        /// model's node. Returns the table's part.
        /// </summary>
        public static IPart TableGridPart(IPart parent, TableModel model, Action<int, HoverCard> rowCard = null) =>
            Render(SpecRecorders.Table(parent, model), new SpecArgs { RowCard = rowCard });

        /// <summary>
        /// <see cref="TableGridPart(IPart, TableModel, Action{int, HoverCard})"/> with the grid it is drawn as, null in a headless window or
        /// where a replaced renderer makes none.
        /// </summary>
        public static IPart TableGridPart(IPart parent, TableModel model, out TableGrid grid)
        {
            var args = new SpecArgs();
            IPart table = Render(SpecRecorders.Table(parent, model), args);
            grid = args.TableGrid;
            return table;
        }

        /// <summary>
        /// Runs <paramref name="relocalize"/> after a language switch relocalizes a drawn window (<see cref="WindowBehaviour.AddRelocalize"/>);
        /// nothing in a headless window, which its host builds again for the new language.
        /// </summary>
        public void OnRelocalize(Action relocalize) => Behaviour?.AddRelocalize(relocalize);

        // runs apply with the window's theme, now and at each change of it; nothing in a window with no object, which has no theme
        internal void OnStyle(Action<Theme> apply)
        {
            if (Behaviour != null) Styled(Root.gameObject, apply);
        }

        /// <summary>A button part's padding.</summary>
        public static IPart Padded(IPart button, int padding = 8)
        {
            button.Node.Padding = padding;
            return button;
        }

        /// <summary>A button part whose role follows a state (<see cref="BindRole(UIButton, Func{ButtonRole})"/>): its node's part, which its object is painted as.</summary>
        public void BindRole(IPart button, Func<ButtonRole> role)
        {
            SpecNode node = button.Node;
            ButtonRole shown = role();
            node.SetRole(RolePartName(shown));
            AddSync(() =>
            {
                ButtonRole r = role();
                if (r == shown) return;
                shown = r;
                node.SetRole(RolePartName(r));
            });
        }

        /// <summary>Names a button part for the agent bridge (<see cref="NameButton(UIButton, string)"/>).</summary>
        public static void NameButton(IPart button, string name)
        {
            if (button == null || string.IsNullOrEmpty(name)) return;
            button.Node.SetName(button.Node.Spec.Commits.NameScope + name);
        }

        /// <summary>
        /// Takes input on <paramref name="part"/> and all it holds only while <paramref name="enabled"/> holds: its controls fade
        /// with their own disabled look, its models refuse input, and the pointer goes through it.
        /// </summary>
        public void EnableWhen(IPart part, Func<bool> enabled)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            part.Node.GateWhen(enabled, Gate.Group);
        }

        /// <summary>
        /// A control that takes input only while <paramref name="enabled"/> holds, in its skin's disabled look otherwise: the part's
        /// control (<paramref name="control"/>, else the first one in the part), and its node, whose models refuse input. Unlike
        /// <see cref="EnableWhen"/>, only that control changes its look. Pass a row as <paramref name="part"/> with the control in it
        /// when the control's own part isn't at hand (a field).
        /// </summary>
        public void Interactable(IPart part, Func<bool> enabled, UnityEngine.UI.Selectable control = null)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (enabled == null) throw new ArgumentNullException(nameof(enabled));
            part.Node.GateWhen(enabled, Gate.Control, control);
        }

        /// <summary>
        /// <see cref="Interactable"/> on every button in <paramref name="part"/> (a drop-down's row, which holds three buttons while it is
        /// drawn as an arrow selector).
        /// </summary>
        public void InteractableAll(IPart part, Func<bool> enabled)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (enabled == null) throw new ArgumentNullException(nameof(enabled));
            part.Node.GateWhen(enabled, Gate.Buttons);
        }

        /// <summary>A label part's text flush right in its cell (a read-out's value).</summary>
        public static IPart AlignRight(IPart label)
        {
            label.Node.Align = TableAlignment.Right;
            return label;
        }

        /// <summary>A label part's text centred in its cell (a title over a list).</summary>
        public static IPart AlignCenter(IPart label)
        {
            label.Node.Align = TableAlignment.Center;
            return label;
        }

        /// <summary>
        /// Shows a label part's text only while <paramref name="visible"/> holds, its cell keeping its place (a live or bound label's
        /// text inside its fixed cell).
        /// </summary>
        public void VisibleText(IPart label, Func<bool> visible)
        {
            if (label == null) throw new ArgumentNullException(nameof(label));
            label.Node.ShowWhen(visible, true);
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
        /// Whether a section or group part is open now, read each frame: its fold is open, whether or not the section itself is shown. A
        /// part that doesn't fold is open while its body's conditions hold.
        /// </summary>
        public static Func<bool> OpenOf(IPart section)
        {
            if (section == null) throw new ArgumentNullException(nameof(section));
            SpecNode n = section.Node;
            if (n.Model is FoldModel fold) return () => fold.IsOpen;
            SpecNode body = n.Body;
            return () => body.VisibleNow;
        }

        /// <summary>
        /// A drop-down on a part (<see cref="ComboBox"/>): in a drawn window the combo, handed out as <paramref name="box"/> for its
        /// options; in a headless one its node, with a <see cref="ComboModel"/> on <paramref name="entries"/>, and <paramref name="box"/>
        /// null (as it is when a replaced renderer draws no <see cref="ComboBox"/>). <paramref name="enabled"/>: the combo takes input only while it holds (<see cref="ComboBox.Enabled"/>).
        /// <paramref name="group"/>: each entry's group, shown as headings (<see cref="ComboBox.Group"/>); <paramref name="filter"/>: a
        /// filter field over the entries; <paramref name="keys"/>: more words the filter matches per entry (<see cref="ComboBox.Keys"/>,
        /// the drawn list's).
        /// </summary>
        public IPart Combo(IPart parent, Func<int> get, Action<int> set, Func<string[]> entries, out ComboBox box, string name = null,
            Func<bool> enabled = null, bool flexible = true, Func<int, UnityEngine.Color> dots = null, Func<int, string> group = null,
            bool filter = false, Func<string[]> keys = null)
        {
            SpecNode n = Placed(SpecRecorders.Combo(parent, get, set, entries, name, out ComboModel model), flexible);
            if (enabled != null) n.EnableWhen(enabled);
            if (group != null) model.Group = group;
            if (filter) model.Filterable = true;
            var args = new SpecArgs
            {
                Int = ValueBinding.Of(get, set), Entries = entries, Flexible = flexible, Dots = dots, Enabled = enabled, GroupOf = group, Filter = filter, Keys = keys
            };
            IPart drawn = Render(n, args);
            box = args.ComboBox;
            return drawn;
        }

        /// <summary>
        /// A stepper (<see cref="Stepper(IPart, Func{string}, Action{string}, Action{double}, Func{double}, float, Func{bool}, bool, string)"/>)
        /// whose typed value takes effect when the edit ends: <paramref name="typed"/> runs then, if the text is valid. In a drawn field
        /// that is the end of the edit (Enter, or the field loses focus), as a commit of the stepper's target, so the undo stack sees
        /// the state before and after it and the typing itself is no undo step. In a headless one a set is the whole edit, and
        /// <paramref name="typed"/> runs in the same commit.
        /// </summary>
        public IPart StepperTyped(IPart parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width,
            Func<bool> valid, bool repeat, Action typed)
        {
            if (typed == null) throw new ArgumentNullException(nameof(typed));
            SpecNode node = null;
            IPart stepper = Stepper(parent, text, s =>
            {
                setText(s);
                // with no field drawn no edit ends: the set is the whole edit
                if (node != null && node.View == null && (valid == null || valid())) typed();
            }, add, step, width, valid, repeat);
            node = stepper.Node;
            var target = (CommitTarget<string>)TargetOf(stepper);
            node.OnEditEnd(() =>
            {
                if (valid == null || valid()) target.Apply(text(), t => typed(), Source(ChangeSource.Keyboard));
            });
            return stepper;
        }

        /// <summary>A button part whose text follows <paramref name="text"/> (read each frame: return cached strings).</summary>
        public IPart BoundButton(IPart parent, Func<string> text, Action click, bool flexible = false)
        {
            IPart part = Button(parent, text(), click, flexible);
            string last = text();
            AddSync(() =>
            {
                string s = text();
                if (s == last) return;
                last = s;
                SetRawText(part, s);
            });
            return part;
        }
    }
}
