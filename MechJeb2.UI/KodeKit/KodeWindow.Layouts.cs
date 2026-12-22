// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using SpecKinds = KodeKit.Headless.SpecKinds;
using SpecNode = KodeKit.Headless.SpecNode;
using IPart = KodeKit.Headless.IPart;
using SpecRecorders = KodeKit.Headless.SpecRecorders;

namespace KodeKit
{
    /// <summary>How a one-of-many choice is drawn: a joined bar, underlined tabs, or pills that wrap.</summary>
    public enum ChoiceStyle { Joined, Tabs, Pills }

    /// <summary>The eight places around the centre of a <see cref="KodeWindow.Compass"/>, and the centre.</summary>
    public enum Dir { NW, N, NE, W, C, E, SW, S, SE }

    /// <summary>
    /// The layout widgets (LAYOUTS.md): switches, segmented choices, steppers, chips, badges, section headers, status
    /// bars, meters, action bars, uniform grids, the compass, flow wrap, property grids, tabs and master-detail. Like the other
    /// widgets, all of them follow the theme and make no garbage once built.
    /// </summary>
    public partial class KodeWindow
    {
        /// <summary>The section headers the views add (read when a window is built).</summary>
        public static bool ShowHeaders = true;

        Theme Th => Behaviour.Theme ?? T;

        /// <summary>The theme a widget is drawn with: its window's (a custom window's own Compact setting) or Theme.Current.</summary>
        public static Theme ThemeOf(GameObject go) => go.GetComponentInParent<WindowBehaviour>()?.Theme ?? T;

        /// <summary>A bare child object on the UI layer (KodeUI's own objects are UIObjects; these are plain graphics).</summary>
        static GameObject Child(Transform parent, string name, params Type[] components)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            foreach (Type t in components) go.AddComponent(t);
            return go;
        }

        /// <summary>
        /// A selectable painted from the skin's rules as <paramref name="part"/> (<see cref="Headless.StyleParts"/>): its sprite, fill
        /// and state tints, and the colour of <paramref name="texts"/> and <paramref name="icons"/> (<see cref="StyledPart"/>). The
        /// widget sets the part's On flag from its model; the pointer, the selection and <c>interactable</c> set the others.
        /// </summary>
        static StyledPart Part(Selectable s, Image img, string part, TMP_Text[] texts = null, Image[] icons = null) =>
            StyledPart.Add(s.gameObject, part, img, s, texts, icons);

        static Color Alpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        // ---- headers and rules ----

        /// <summary>The name of a <see cref="Header"/>'s object: the agent bridge's layout tells a header from a label by it.</summary>
        public const string HeaderName = "Header";

        /// <summary>
        /// A section header: small, upper case, in the theme's header colour. Hidden when <see cref="ShowHeaders"/> is off
        /// (the setting "Section headers"), unless <paramref name="always"/>.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIText Header(UIObject parent, string text, bool always = false)
        {
            // labels that become headers often end in a colon ("Mode:"); a header doesn't need it
            UIText t = Label(parent, text, true);
            t.gameObject.name = HeaderName;
            string Trimmed() => Loc(text)?.TrimEnd(':', ' ', '\u00A0');
            t.tmpText.text = Trimmed();
            if (text != null && text.Length > 1 && text[0] == '#') t.GetComponentInParent<WindowBehaviour>()?.AddRelocalize(() => t.tmpText.text = Trimmed());
            t.tmpText.margin = new Vector4(0, 5, 0, 1);
            Styled(t.gameObject, th =>
            {
                th.ApplyText(t.tmpText, th.Header);
                t.tmpText.fontSize = Mathf.Round(th.FontSize * th.HeaderScale);
                t.tmpText.fontStyle = th.HeaderUpper ? FontStyles.Bold | FontStyles.UpperCase : FontStyles.Bold;
            });
            t.gameObject.SetActive(always || ShowHeaders);
            // the label's own node becomes a header's
            UnrecordIn(parent, t.gameObject);
            TMP_Text shownText = t.tmpText;
            SpecNode n = RecordIn(parent, t.gameObject, SpecKinds.Header, text: text)?.ReadsValue(() => shownText != null ? shownText.text : null);
            // shown as built: always, or while the "Section headers" setting is on
            bool shown = always || ShowHeaders;
            n?.AddVisible(() => shown);
            return t;
        }

        /// <summary>A hairline across the parent, in the theme's rule colour.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static Image Rule(UIObject parent)
        {
            GameObject go = Child(parent.transform, "Rule", typeof(Image), typeof(LayoutElement));
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 1;
            le.flexibleWidth = 1;
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            Styled(go, th => img.color = th.Rule);
            RecordIn(parent, go, SpecKinds.Rule);
            return img;
        }

        // ---- buttons with a role ----

        /// <summary>A button whose look says what it does: the main action, a destructive one, or a selected choice.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIButton Button(UIObject parent, string text, Action onClick, ButtonRole role, bool flexible = false) =>
            Role(Button(parent, text, onClick, flexible), role);

        /// <summary>Gives a button a fixed role (primary, danger).</summary>
        public static UIButton Role(UIButton b, ButtonRole role)
        {
            if (role != ButtonRole.Normal)
            {
                RolePart(b, role);
                PartIn(b, b.gameObject, RolePartName(role));
            }
            return b;
        }

        static string RolePartName(ButtonRole role) =>
            role == ButtonRole.Primary ? Headless.StyleParts.ButtonPrimary : role == ButtonRole.Danger ? Headless.StyleParts.ButtonDanger
            : role == ButtonRole.Selected ? Headless.StyleParts.ButtonSelected : Headless.StyleParts.ButtonNormal;

        // the skin's button by role, its labels and the icons it has now in the role's text colour
        static StyledPart RolePart(UIButton b, ButtonRole role)
        {
            var icons = new System.Collections.Generic.List<Image>();
            foreach (Transform c in b.Content.transform)
                if (c.name == "Icon")
                    icons.Add(c.GetComponent<Image>());
            return Part(b.GetComponent<Button>(), b.GetComponent<Image>(), RolePartName(role), b.GetComponentsInChildren<TMP_Text>(true), icons.ToArray());
        }

        /// <summary>A button whose role follows a state (a state button that turns "selected" while its mode is on).</summary>
        public void BindRole(UIButton b, Func<ButtonRole> role)
        {
            ButtonRole shown = role();
            StyledPart part = RolePart(b, shown);
            SpecNode node = NodeOf(b.gameObject);
            if (node != null) node.Part = RolePartName(shown);
            syncs.Add(() =>
            {
                ButtonRole r = role();
                if (r == shown) return;
                shown = r;
                part.Part = RolePartName(r);
                if (node != null) node.Part = RolePartName(r);
            });
        }

        // ---- switch ----

        /// <summary>
        /// An on/off switch: a pill track in the accent colour when on, with a knob that moves across. <paramref name="label"/> names it
        /// (a '#key' or a text; null: the label right before it in its row, <see cref="LabelBefore"/>).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Toggle Switch(UIObject parent, Func<bool> get, Action<bool> set, string label = null)
        {
            label = label ?? LabelBefore(parent);
            GameObject go = Child(parent.transform, "Switch", typeof(Image), typeof(Toggle), typeof(LayoutElement));
            var le = go.GetComponent<LayoutElement>();
            var track = go.GetComponent<Image>();
            var toggle = NoSelect(go.GetComponent<Toggle>());
            GameObject knobGo = Child(go.transform, "Knob", typeof(Image));
            var knob = knobGo.GetComponent<Image>();
            knob.sprite = Sprites.Circle;
            knob.raycastTarget = false;
            var krt = (RectTransform)knobGo.transform;
            toggle.graphic = null;

            Headless.CommitTarget<bool> target = Target("Switch", get, set);
            target.Control = toggle;
            // the behaviour: a click (uGUI's toggle) and an agent's flip both set the model, which calls the setter once
            var model = new Headless.ToggleModel(Headless.ToggleKind.Switch, get, target.Set);
            target.Model = model;
            LabelTarget(target, label);
            toggle.SetIsOnWithoutNotify(model.On);
            StyledPart trackPart = Part(toggle, track, Headless.StyleParts.Switch);
            trackPart.Follower(knobGo, Headless.StyleParts.SwitchKnob, knob);
            // the track's On (and Disabled) from the model's part props; the knob's place is drawn here
            new Headless.PartBinder(model).Bind(0, 0, trackPart, toggle);
            Record(parent, go, target.Kind, model, Headless.StyleParts.Switch, target: target);

            void Look(Theme th)
            {
                bool on = model.On;
                krt.anchorMin = krt.anchorMax = krt.pivot = new Vector2(on ? 1 : 0, 0.5f);
                krt.anchoredPosition = new Vector2(on ? -2 : 2, 0);
            }

            // what the model holds now: a refused or kept value puts back the toggle uGUI moved
            void Show()
            {
                if (toggle.isOn != model.On) toggle.SetIsOnWithoutNotify(model.On);
                Look(Th);
            }
            toggle.onValueChanged.AddListener(v =>
            {
                // drawn again after every set: a refused set, or a setter that keeps the old value (the model's Shown doesn't change
                // then, so no ValueChanged), puts back the control uGUI moved
                model.Set(v, Pointer);
                Show();
            });
            model.Value.ValueChanged += _ => Show();
            Styled(go, th =>
            {
                float h = Mathf.Round(th.FontSize + 1);
                le.minWidth = le.preferredWidth = Mathf.Round(h * th.Metrics.SwitchAspect);
                le.minHeight = le.preferredHeight = h;
                krt.sizeDelta = new Vector2(h - 4, h - 4);
                Look(th);
            });
            syncs.Add(() => model.Sync());
            return toggle;
        }

        /// <summary>
        /// A switch with three positions: a pill track with a knob at the left, middle or right, and the position's name beside it.
        /// A click on a third of the track moves the knob there. The right position is "on", in the accent colour.
        /// </summary>
        /// <param name="label">Its name (a '#key' or a text; null: the label right before it in its row).</param>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Button Switch3(UIObject parent, string[] names, Func<int> get, Action<int> set, string label = null)
        {
            label = label ?? LabelBefore(parent);
            GameObject go = Child(parent.transform, "Switch3", typeof(Image), typeof(Button), typeof(LayoutElement), typeof(ThirdsClick));
            var le = go.GetComponent<LayoutElement>();
            var track = go.GetComponent<Image>();
            var button = NoSelect(go.GetComponent<Button>());
            GameObject knobGo = Child(go.transform, "Knob", typeof(Image));
            var knob = knobGo.GetComponent<Image>();
            knob.sprite = Sprites.Circle;
            knob.raycastTarget = false;
            var krt = (RectTransform)knobGo.transform;
            Headless.CommitTarget<int> target = Target("Switch3", get, set);
            target.Control = button;
            // the behaviour: a click on a third and an agent's pick both go through the model (the knob's own third does nothing)
            var model = new Headless.Switch3Model(names, get, target.Set, () => button.IsInteractable());
            target.Model = model;
            LabelTarget(target, label);
            StyledPart trackPart = Part(button, track, Headless.StyleParts.Switch);
            trackPart.Follower(knobGo, Headless.StyleParts.SwitchKnob, knob);
            // the track is On with the right position's part (and Disabled with the switch); the knob's place is drawn here. Bound
            // without its button: the model's enabled reads the button, so a binder writing Disabled back to the button would keep
            // it off after a parent group turns interaction back on
            new Headless.PartBinder(model).Bind(Headless.Switch3Model.PositionSlot, 2, trackPart, (Selectable)null);

            void Look(Theme th)
            {
                int shown = model.Shown;
                bool on = shown == 2;
                krt.anchorMin = krt.anchorMax = krt.pivot = new Vector2(shown * 0.5f, 0.5f);
                krt.anchoredPosition = new Vector2(shown == 0 ? 2 : on ? -2 : 0, 0);
            }

            var thirds = go.GetComponent<ThirdsClick>();
            thirds.Clicked = i => model.Press(Headless.Switch3Model.PositionSlot, i, Pointer);
            thirds.Submitted = () => model.Step(Source(Headless.ChangeSource.Keyboard));
            model.Value.ValueChanged += _ => Look(Th);
            Styled(go, th =>
            {
                float h = Mathf.Round(th.FontSize + 1);
                le.minWidth = le.preferredWidth = Mathf.Round(h * th.Metrics.Switch3Aspect);
                le.minHeight = le.preferredHeight = h;
                krt.sizeDelta = new Vector2(h - 4, h - 4);
                Look(th);
            });
            syncs.Add(() => model.Sync());
            Record(parent, go, target.Kind, model, Headless.StyleParts.Switch, target: target);
            BoundLabel(parent, () => model.ShownName);
            return button;
        }

        /// <summary>Tells which third of a control a click landed on, from the left.</summary>
        sealed class ThirdsClick : MonoBehaviour, IPointerClickHandler, ISubmitHandler
        {
            public Action<int> Clicked;
            public Action Submitted;

            public void OnSubmit(BaseEventData e)
            {
                var button = GetComponent<Button>();
                if (button != null && !button.IsInteractable()) return;
                Submitted?.Invoke();
            }

            public void OnPointerClick(PointerEventData e)
            {
                var button = GetComponent<Button>();
                if (button != null && !button.IsInteractable()) return;
                var rt = (RectTransform)transform;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, Displays.Pointer(e.position), e.pressEventCamera, out Vector2 p))
                    Clicked?.Invoke(Mathf.Clamp(Mathf.FloorToInt(3 * (p.x / rt.rect.width + rt.pivot.x)), 0, 2));
            }
        }

        /// <summary>A switch on the left and its label (a click on the label flips it too).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Toggle SwitchRow(UIObject parent, string text, Func<bool> get, Action<bool> set) => SwitchToggle(parent, text, get, set, null);

        /// <summary>
        /// <see cref="Toggle(UIObject, string, Func{bool}, Action{bool}, Func{bool})"/>: a switch and its label, green while
        /// <paramref name="green"/> holds. The label flips it through ToggleLabelClick, as the checkbox's does, so code that
        /// looks up a toggle's label works with both.
        /// </summary>
        Toggle SwitchToggle(UIObject parent, string text, Func<bool> get, Action<bool> set, Func<bool> green)
        {
            Layout row = Row(parent);
            Toggle t = Switch(row, get, set);
            UIText label = Label(row, text, true);
            LabelFlips(label, t);
            Labelled(t, text);
            if (green != null) ToneText(label, () => green() ? Tone.Good : Tone.Normal);
            // one node for the row: the switch it holds recorded its own, and the label is a part of the row
            Headless.CommitTarget target = Commits.Find(t);
            UnrecordIn(parent, row.gameObject);
            if (target != null) Record(parent, row.gameObject, target.Kind, target.Model, Headless.StyleParts.Switch, target: target);
            else Record(parent, row.gameObject, SpecKinds.Row);
            return t;
        }

        // the label of the control's commit target, its id from the label, for an observer that names controls, and the label of
        // the model that draws it (as shown), for its description
        void Labelled(object control, string label)
        {
            Headless.CommitTarget target = Commits.Find(control);
            LabelTarget(target, label);
            // a widget named after it was built: its node takes the name
            SpecNode n = NodeOfTarget(target);
            if (n != null && string.IsNullOrEmpty(n.Text)) n.Text = target.Label;
        }

        /// <summary>
        /// Names <paramref name="control"/> (a KodeKit widget on this window's commit path) for its description and an observer, as a
        /// labelled row does: its target's label and id, and its model's label. For a widget that has no label of its own (a
        /// drop-down or a segmented bar after a text). Returns the control.
        /// </summary>
        public T Named<T>(T control, string label) where T : class
        {
            Labelled(control, label);
            return control;
        }

        /// <summary>
        /// <see cref="Named{T}"/> on a control's part (its node's target), in a drawn or a headless window: for a control built with no
        /// label of its own (a switch alone in a grid cell). Returns the part.
        /// </summary>
        public IPart Named(IPart part, string label)
        {
            SpecNode n = part.Node;
            if (InHeadless(part))
            {
                SpecRecorders.Labelled(n, n.Target, label);
                return part;
            }
            LabelTarget(n.Target, label);
            if (n.Target != null && string.IsNullOrEmpty(n.Text)) n.Text = n.Target.Label;
            return part;
        }

        static void LabelFlips(UIText label, Toggle t)
        {
            label.tmpText.raycastTarget = true;
            label.gameObject.AddComponent<ToggleLabelClick>().Toggle = t;
        }

        // ---- folding groups ----

        /// <summary>
        /// A folding group the views add to long windows: a header with a chevron that shows or hides the panel it
        /// returns, remembered per window and title for the session. With the "Section headers" setting off there is no
        /// header, and the panel always shows.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Group(UIObject parent, string title, bool open = true)
        {
            if (ShowHeaders) return FoldSection(parent, title, open, Root.name + "/" + title, false, null, SpecKinds.Group);
            Layout panel = Panel(parent);
            // no header, so no fold model: a column that carries the group's title
            UnrecordIn(parent, panel.gameObject);
            Record(parent, panel.gameObject, SpecKinds.Column, text: title);
            return panel;
        }

        /// <summary>
        /// The look of <see cref="Section"/> and <see cref="Group"/>: a chevron (down: open, right: folded) and a header. With a
        /// <paramref name="summary"/>, the header ends in that line, cut with "…" where the header ends.
        /// </summary>
        Layout FoldSection(UIObject parent, string title, bool open, string key, bool lazy, Func<string> summary = null, string kind = SpecKinds.Section)
        {
            var fold = new Headless.FoldModel(sectionState, key, open) { Label = ShownLabel(title) };
            // a localized title follows a language switch in the model too (the header's text is relocalized by Header)
            if (title != null && title.Length > 1 && title[0] == '#') Behaviour.AddRelocalize(() => fold.Label = ShownLabel(title));
            open = fold.IsOpen;
            Layout header = Row(parent);
            GameObject chevGo = Child(header.transform, "Chevron", typeof(Image), typeof(LayoutElement));
            var cle = chevGo.GetComponent<LayoutElement>();
            UIText label = Header(header, title, true);
            UIText summaryText = null;
            if (summary != null)
            {
                // the title keeps its width and the summary takes the rest, never widening the window
                label.GetComponent<LayoutElement>().flexibleWidth = 0;
                summaryText = BoundLabel(header, summary, true);
                summaryText.tmpText.margin = label.tmpText.margin;
            }
            Layout content = Panel(parent);
            content.gameObject.SetActive(open || !lazy);

            // the chevron's size; its sprite (right: folded, down: open) and colour are its part's, painted from the header's Expanded
            Styled(chevGo, th => cle.minWidth = cle.preferredWidth = cle.minHeight = cle.preferredHeight = Mathf.Round(th.FontSize * 0.75f));
            StyledPart chevron = StyledPart.Add(chevGo, Headless.StyleParts.FoldHeader, chevGo.GetComponent<Image>());
            new Headless.PartBinder(fold, expandedAs: Headless.StyleFlags.Highlighted).Bind(Headless.FoldModel.HeaderSlot, 0, chevron);
            ExpectBound(fold, "FoldSection");

            // the view follows the model: the panel shows what it says
            SpecNode node = null;
            fold.Changed += (o, source) =>
            {
                // shown open, unless the section is hidden whole (Visible on its part)
                content.gameObject.SetActive(o && (node == null || node.VisibleNow));
                ReportFold(header, title, o, source);
            };

            void Flip() => fold.Toggle(Pointer);

            // for a host that folds sections (the agent bridge): view state, no commit
            Disclosure d = header.gameObject.AddComponent<Disclosure>();
            d.Title = title;
            d.Content = content.gameObject;
            d.Model = fold;
            d.Flip = Flip;
            if (!open && !lazy) FoldInFirstSync(content, fold, null);
            label.tmpText.raycastTarget = true;
            label.gameObject.AddComponent<ClickHandler>().Click = Flip;
            chevGo.AddComponent<ClickHandler>().Click = Flip;
            if (summaryText != null)
            {
                summaryText.tmpText.raycastTarget = true;
                summaryText.gameObject.AddComponent<ClickHandler>().Click = Flip;
            }
            // one node for the section, standing on its header (shown folded or not), with its summary line and its body inside: the
            // body is where its children go, shown while the fold is open
            UnrecordIn(parent, header.gameObject);
            UnrecordIn(parent, content.gameObject);
            node = Record(parent, header.gameObject, kind, fold, Headless.StyleParts.FoldHeader, title);
            if (summaryText != null) Record(header, CellOf(summaryText), SpecKinds.Readout).ReadsValue(() => fold.IsOpen ? "" : summary()); // drawn folded only
            SpecNode body = Record(header, content.gameObject, SpecKinds.Panel);
            body.AddVisible(() => fold.IsOpen);
            node.Body = body;
            return content;
        }

        /// <summary>A folding header's handle for a host: its title, whether it is open, and the click that flips it.</summary>
        public sealed class Disclosure : MonoBehaviour
        {
            /// <summary>The header's text or '#key'.</summary>
            public string Title;

            /// <summary>The panel it shows and hides.</summary>
            public GameObject Content;

            /// <summary>Folds or unfolds, as a click on the header.</summary>
            public Action Flip;

            /// <summary>The section's model, which says whether it is open.</summary>
            public Headless.FoldModel Model;

            public bool Open => Model != null ? Model.IsOpen : Content != null && Content.activeSelf;
        }

        // ---- segmented choices ----

        /// <summary>
        /// One choice out of several, drawn as one control: a joined bar, underlined tabs, or pills that wrap to the
        /// window's width. MechJeb's rule: <see cref="ChoiceStyle.Tabs"/> for navigation (a choice that only changes what
        /// the window shows, like SmartASS's mode or Waypoint Help's topics), <see cref="ChoiceStyle.Joined"/> for the
        /// rest (modes, settings, values).
        /// </summary>
        /// <param name="label">The choice's name (a '#key' or a text; null: the label right before it in its row, <see cref="LabelBefore"/>).</param>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Segmented(UIObject parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style = ChoiceStyle.Joined, string label = null) =>
            Segmented(parent, items, get, set, style, out _, label);

        /// <summary>A <see cref="Segmented"/> that also hands out the model it draws (Tabs shows its pages from it).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Segmented(UIObject parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, out Headless.ChoiceModel model,
            string label = null) => SegmentedCore(parent, items, get, set, style, out model, out _, label);

        /// <summary>
        /// A <see cref="Segmented"/> in <see cref="ChoiceStyle.Tabs"/> whose tabs can ask for attention: while
        /// <paramref name="attention"/> is true for a tab, its text takes the warn tone (<see cref="Headless.StyleParts.TabAttention"/>),
        /// as a page with something to fix. Read at every sync. Tabs only: the other styles have no attention look.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Segmented(UIObject parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, Func<int, bool> attention,
            string label = null)
        {
            if (style != ChoiceStyle.Tabs) throw new ArgumentException("only Tabs have an attention look", nameof(style));
            return SegmentedCore(parent, items, get, set, style, out _, out _, label, attention);
        }

        Layout SegmentedCore(UIObject parent, string[] items, Func<int> get, Action<int> set, ChoiceStyle style, out Headless.ChoiceModel model,
            out Headless.CommitTarget<int> commit, string label, Func<int, bool> attention = null)
        {
            string rowLabel = label ?? LabelBefore(parent);
            ChoiceStyle s = style;
            Layout box;
            UIObject cells;
            if (s == ChoiceStyle.Joined)
            {
                LayoutPanel bar = parent.Add<LayoutPanel>("Segmented");
                var grid = bar.gameObject.AddComponent<UniformGridLayout>();
                grid.Columns = items.Length;
                grid.Spacing = 1;
                grid.padding = new RectOffset(1, 1, 1, 1);
                bar.FlexibleLayout(true, false);
                bar.Finish();
                Styled(bar.gameObject, th => th.Field.ApplyImage(bar.BackGround));
                box = bar;
                cells = bar;
            }
            else if (s == ChoiceStyle.Tabs)
            {
                box = Panel(parent);
                box.Spacing(0);
                Layout row = Row(box);
                row.Spacing(Th.Metrics.TabGap);
                Rule(box);
                cells = row;
            }
            else
            {
                box = FlowWrap(parent, 4);
                cells = box;
            }

            // the behaviour (what is selected, what a click does) is Headless.ChoiceModel, tested without KSP; this draws it
            // every pick is a commit on the window's path, with the source the model records
            Headless.CommitTarget<int> target = Target("Segmented", get, set);
            target.Control = box;
            commit = target;
            var choice = new Headless.ChoiceModel(items.Length, get, target.Set)
            {
                ItemLabels = new string[items.Length], ItemRole = s == ChoiceStyle.Tabs ? Headless.PartRole.Tab : Headless.PartRole.Radio,
                ItemStyle = s == ChoiceStyle.Joined ? Headless.StyleParts.Segment : s == ChoiceStyle.Tabs ? Headless.StyleParts.Tab : Headless.StyleParts.Pill
            };
            model = choice;
            void ItemLabels()
            {
                for (int i = 0; i < items.Length; i++) choice.ItemLabels[i] = ShownLabel(items[i]) ?? "";
            }
            ItemLabels();
            target.Model = choice;
            LabelTarget(target, rowLabel);
            // the items follow a language switch, like their buttons
            Behaviour.AddRelocalize(ItemLabels);
            // the cells' On from the model's part props (and Disabled, with their buttons' interactable)
            var binder = new Headless.PartBinder(choice);
            var bars = new Image[items.Length];
            StyledPart[] tabCells = attention != null ? new StyledPart[items.Length] : null;
            for (int i = 0; i < items.Length; i++)
            {
                int k = i;
                UIButton b = Button(cells, items[i], () => choice.Press(Headless.ChoiceModel.ItemSlot, k, Pointer));
                if (s == ChoiceStyle.Pills) Pad(b.Content, Th.Metrics.PillPadding);
                if (s == ChoiceStyle.Tabs)
                {
                    Pad(b.Content, Th.Metrics.TabPadding);
                    bars[i] = Overlay(b, "Underline", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 2));
                }
                // a choice needs no flash: its new fill already says it happened
                UnityEngine.Object.Destroy(b.GetComponent<ClickFlash>());
                StyledPart cell = Part(b.GetComponent<Button>(), b.GetComponent<Image>(), choice.ItemStyle, new[] { b.GetComponentInChildren<TMP_Text>() });
                if (bars[i] != null) cell.Follower(bars[i].gameObject, Headless.StyleParts.TabLine, bars[i]);
                // the chosen cell is On: the skin's rules have its look (the selected role, the accent pill, the bold tab and its underline)
                binder.Bind(Headless.ChoiceModel.ItemSlot, i, cell, b.GetComponent<Button>());
                if (tabCells != null) tabCells[i] = cell;
                // the cells are the choice's items, not buttons of their own
                UnrecordIn(cells, b.gameObject);
            }
            // one node for the control: what a style built in it (tab row, rule, flow) is its parts
            UnrecordIn(parent, box.gameObject);
            Record(parent, box.gameObject, target.Kind, choice, target: target);

            // a pick (which syncs the model itself) and a change from outside both repaint at once, through the binder
            syncs.Add(() => choice.Sync());
            // a tab asking for attention is its own part (the warn tone); a part name that doesn't change repaints nothing
            if (tabCells != null)
                syncs.Add(() =>
                {
                    for (int i = 0; i < tabCells.Length; i++)
                        tabCells[i].Part = attention(i) ? Headless.StyleParts.TabAttention : Headless.StyleParts.Tab;
                });
            return box;
        }

        // ---- stepper ----

        /// <summary>
        /// A value with its nudges as one control: [−][value][+]. − and + call <paramref name="add"/> with ∓step()
        /// (×10 with Right Shift or Left Alt held: Left Shift is KSP's throttle up, AltGr sends Left Ctrl, its throttle down); with <paramref name="repeat"/> they repeat while held. The step is a separate choice, made
        /// once (a <see cref="Segmented"/> "Step" row). <paramref name="label"/> names it (a '#key' or a text; null: the label right before
        /// it in its row, <see cref="LabelBefore"/>).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Stepper(UIObject parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width,
            Func<bool> valid = null, bool repeat = false, string label = null) =>
            Stepper(parent, text, setText, add, step, width, valid, repeat, label, out _);

        /// <summary>
        /// <see cref="Stepper(UIObject, Func{string}, Action{string}, Action{double}, Func{double}, float, Func{bool}, bool, string)"/> that
        /// also gives the model it draws. The opt-in extras, <c>.Scrub()</c>, <c>.Wheel()</c> and <c>.Percent()</c>
        /// (<see cref="StepperViews"/>), are called on what this returns; none is on unless asked for.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout Stepper(UIObject parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width,
            Func<bool> valid, bool repeat, string label, out Headless.StepperModel model) =>
            Stepper(parent, text, setText, add, step, width, valid, repeat, label, null, null, out model);

        // draft: the value of a form's field (FormView.Stepper), over this stepper's text. The stepper's edits (a nudge, typing) then
        // set the draft and make no commit, as a switch's or a slider's draft is refused before its commit target; text and setText
        // are the module's, which the target writes (a commit) when the form's Apply writes the draft. A nudge goes to draftAdd with its
        // source (a button: Pointer, Up/Down: Keyboard) in place of add; typed text is a draft set with reason Typing
        internal Layout Stepper(UIObject parent, Func<string> text, Action<string> setText, Action<double> add, Func<double> step, float width,
            Func<bool> valid, bool repeat, string label, Headless.ValueModel<string> draft, Action<double, Headless.ChangeSource> draftAdd,
            out Headless.StepperModel model)
        {
            string rowLabel = label ?? LabelBefore(parent);
            LayoutPanel box = parent.Add<LayoutPanel>("Stepper");
            box.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, true).Spacing(0).Padding(1);
            box.Finish();

            // the behaviour (what a nudge or a key adds) is Headless.StepperModel, tested without KSP; this draws it
            // one commit target for the nudges and the typing: its value is the text, a nudge's asked value the delta
            Headless.CommitTarget<string> target = Target("Stepper", text, setText);
            target.Control = box;
            Headless.StepperModel made = draft == null
                ? new Headless.StepperModel(text, target.Set, (d, source) => target.Apply(d, add, source), step, valid,
                    () => target.BeginGroup(true), target.EndGroup)
                : new Headless.StepperModel(() => draft.Value ?? "", (s, source) => draft.Set(s ?? "", source, Headless.ChangeReason.Typing),
                    draftAdd, step, valid);
            model = made;
            target.Model = made;
            LabelTarget(target, rowLabel);
            // the box is the stepper's node; its two buttons and its field are recorded inside it while built, and dropped at the end
            SpecNode node = Record(parent, box.gameObject, target.Kind, made, target: target);
            // its parts' version follows a change from outside (the text no longer parses, an owner turned it off)
            syncs.Add(() => made.Sync());
            UIButton dec = StepButton(box, "-", () => made.PressButton(-1, Modifiers(), Pointer), repeat, target, out StyledPart decPart);
            // its field is a text field written as typed, through the stepper's rules (Allow, the source); it shows the stepper's text,
            // which is the model's own unless the stepper shows a percentage
            Headless.TextFieldModel fieldModel = null;
            TMP_InputField field = EditFields.Field(this, box, target, width, FieldKind.Centred, (begin, end) => fieldModel =
                new Headless.TextFieldModel(() => made.Text, (s, source) => made.Type(s, source), Headless.TextCommit.AsTyped, null, () => made.Valid, null, null,
                    () => { made.BeginEdit(); begin(); }, () => { end(); made.EndEdit(); }));
            // the field is the stepper's: it has the stepper's name
            LabelPart(fieldModel, target);
            // a number centred between - and + (FieldKind.Centred), in the middle of the stepper's box, which is taller than the text
            EditFields.SetAlignment(field.textComponent, TextAlignmentOptions.Center);
            EditFields.SetAlignment((TMP_Text)field.placeholder, TextAlignmentOptions.Center);
            UIButton inc = StepButton(box, "+", () => made.PressButton(1, Modifiers(), Pointer), repeat, target, out StyledPart incPart);
            // while the field has the keyboard (and KodeKit's keyboard lock: these keys don't reach KSP), Up/Down nudge
            field.gameObject.AddComponent<StepperKeys>().Init(made, field, () => made.Text);
            box.gameObject.AddComponent<StepperHandle>().Init(made, field);

            Image fieldBg = field.GetComponent<Image>();
            Styled(box.gameObject, th => th.Field.ApplyImage(box.BackGround));
            // the field draws on the stepper's background
            StyledPart fieldPart = Part(field, fieldBg, Headless.StyleParts.StepperField);
            // each part's flags from the model, and the buttons' and the field's interactable from its Disabled (an owner turned it off);
            // each part fades from there. The field's text takes its bad tone from the field's own model (EditFields.Field)
            var binder = new Headless.PartBinder(made);
            binder.Bind(Headless.StepperModel.DecSlot, 0, decPart, dec.GetComponent<Button>());
            // the field's Focus and Invalid are its own model's (EditFields.Field binds them): this binder leaves those two alone
            new Headless.PartBinder(made, Headless.StyleStates.FromModel & ~(Headless.StyleFlags.Focus | Headless.StyleFlags.Invalid))
                .Bind(Headless.StepperModel.FieldSlot, 0, fieldPart, field);
            binder.Bind(Headless.StepperModel.IncSlot, 0, incPart, inc.GetComponent<Button>());
            ClearChildren(node);
            return box;
        }

        // the modifiers held; Headless.StepperModel decides which of them make a ×10 step on a button or a key. Either Alt counts,
        // but Left Alt is the one to name: on Windows, AltGr (the right Alt of AZERTY or QWERTZ layouts) also sends Left Ctrl,
        // KSP's throttle down, which a pointer over a window leaves live
        internal static Headless.StepperModifiers Modifiers()
        {
            Headless.StepperModifiers m = Headless.StepperModifiers.None;
            if (Input.GetKey(KeyCode.LeftShift)) m |= Headless.StepperModifiers.LeftShift;
            if (Input.GetKey(KeyCode.RightShift)) m |= Headless.StepperModifiers.RightShift;
            // the small step's key (Left Ctrl is KSP's throttle down)
            if (Input.GetKey(KeyCode.RightControl)) m |= Headless.StepperModifiers.RightCtrl;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr)) m |= Headless.StepperModifiers.Alt;
            return m;
        }

        /// <summary>
        /// Up/Down (×10 with either Shift or Alt: the field's keyboard lock keeps Left Shift from KSP's throttle) and PageUp/PageDown
        /// (×10) on a stepper's focused field, routed by the field's keyboard scope (nothing runs per frame). The field shows the new
        /// value at once: a focused field isn't refreshed by its sync.
        /// </summary>
        sealed class StepperKeys : MonoBehaviour
        {
            Headless.StepperModel model;
            TMP_InputField field;
            FieldText shown;
            Func<string> text;

            /// <summary>The model the keys nudge (for tests).</summary>
            public Headless.StepperModel Model => model;

            public void Init(Headless.StepperModel m, TMP_InputField f, Func<string> t)
            {
                model = m;
                field = f;
                shown = f.GetComponent<FieldText>();
                text = t;
                f.GetComponent<FieldKeyboardLock>().Route(Headless.ScopeKeys.Up | Headless.ScopeKeys.Down | Headless.ScopeKeys.PageUp | Headless.ScopeKeys.PageDown, Key);
            }

            void Key(Headless.ScopeKeys k)
            {
                if (this == null || field == null || !field.isFocused) return;
                Headless.ChangeSource src = Source(Headless.ChangeSource.Keyboard);
                bool handled = k == Headless.ScopeKeys.Up ? model.Key(Headless.PartKey.Up, Modifiers(), src)
                    : k == Headless.ScopeKeys.Down ? model.Key(Headless.PartKey.Down, Modifiers(), src)
                    : k == Headless.ScopeKeys.PageUp ? model.Key(Headless.PartKey.PageUp, src)
                    : k == Headless.ScopeKeys.PageDown && model.Key(Headless.PartKey.PageDown, src);
                if (!handled) return;
                // the nudge set the model: the field shows its text without typing it again (one setter call per key)
                string s = text();
                shown.Show(s);
                // the caret at the end of the number: before a percent stepper's "%", so a digit typed next goes into the number
                int at = model.Percent && s.EndsWith("%", StringComparison.Ordinal) ? s.Length - 1 : s.Length;
                field.caretPosition = at;
                if (model.Percent)
                {
                    field.selectionAnchorPosition = at;
                    field.selectionFocusPosition = at;
                }
            }
        }

        // a flat − or + at least a row high and wide: the 15 px "-" buttons of IMGUI are too small to hit
        static UIButton StepButton(UIObject parent, string text, Action onClick, bool repeat, Headless.CommitTarget target, out StyledPart part)
        {
            UIButton b = repeat ? RepeatButton(parent, text, onClick) : Button(parent, text, onClick);
            // a hold is one commit
            if (repeat) b.GetComponent<RepeatTrigger>().Group = target;
            b.Content.Padding(4, 4, 0, 0);
            var le = b.GetComponent<LayoutElement>();
            TMP_Text label = b.GetComponentInChildren<TMP_Text>();
            Styled(b.gameObject, th => le.minWidth = th.RowHeight);
            part = Part(b.GetComponent<Button>(), b.GetComponent<Image>(), Headless.StyleParts.StepperButton, new[] { label });
            return b;
        }

        // ---- chips and badges ----

        /// <summary>
        /// An on/off chip: a pill with an optional colour dot and a label, filled when on, outlined and dim when off
        /// (recorder series, Delta-V options). Put several in a <see cref="FlowWrap"/>.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public UIButton Chip(UIObject parent, string text, Func<bool> get, Action<bool> set, Color? dot = null)
        {
            Headless.CommitTarget<bool> target = Target("Chip", get, set, text);
            // the behaviour: a click and an agent's flip both go through the model, which calls the setter once
            var model = new Headless.ToggleModel(Headless.ToggleKind.Chip, get, target.Set);
            target.Model = model;
            LabelTarget(target, text);
            UIButton b = Button(parent, text, () => model.Flip(Pointer));
            target.Control = b;
            // a pill; with a dot, it starts 3 px closer to the round dot
            Headless.Insets pill = Th.Metrics.PillPadding;
            b.Content.Padding(dot.HasValue ? Mathf.Max(0, pill.Left - 3) : pill.Left, pill.Right, pill.Top, pill.Bottom);
            b.Content.Spacing(4);
            UnityEngine.Object.Destroy(b.GetComponent<ClickFlash>());
            Image dotImg = null;
            if (dot.HasValue)
            {
                dotImg = AddIcon(b, Sprites.Circle, true);
                dotImg.name = "Dot";
            }
            TMP_Text label = b.GetComponentInChildren<TMP_Text>();
            StyledPart part = Part(b.GetComponent<Button>(), b.GetComponent<Image>(), Headless.StyleParts.Chip, new[] { label });
            // the pill's On from the model's part props, and the dot's: its series colour is its own fill, the skin dims it while off
            var binder = new Headless.PartBinder(model).Bind(0, 0, part);
            if (dotImg != null)
            {
                StyledPart dotPart = StyledPart.Add(dotImg.gameObject, Headless.StyleParts.ChipDot, dotImg);
                dotPart.OwnFill = Alpha(dot.Value, 1);
                binder.Bind(0, 0, dotPart);
                var le = dotImg.GetComponent<LayoutElement>();
                Styled(b.gameObject, th => le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = Mathf.Round(th.FontSize * 0.6f));
            }

            syncs.Add(() => model.Sync());
            // the button's own node (a plain button's) is replaced by the chip's
            UnrecordIn(parent, b.gameObject);
            Record(parent, b.gameObject, target.Kind, model, Headless.StyleParts.Chip, target: target);
            return b;
        }

        /// <summary>
        /// An on/off chip that shows a sprite in place of its label (a toolbar over a picture). <paramref name="textOrKey"/> still names it for
        /// agents and is its tooltip; its behaviour is <see cref="Chip(IPart, string, Func{bool}, Action{bool}, Color?)"/>'s. In a headless
        /// window it is that chip, with its label.
        /// </summary>
        public IPart IconChip(IPart parent, Sprite icon, string textOrKey, Func<bool> get, Action<bool> set)
        {
            IPart chip = Chip(parent, textOrKey, get, set);
            // null in a headless window, or for a chip another renderer draws, which keeps its label
            UIButton b = ObjectOf(chip)?.GetComponent<UIButton>();
            if (b != null)
            {
                b.GetComponentInChildren<TMP_Text>(true).gameObject.SetActive(false);
                AddIcon(b, icon, true);
                b.Content.Padding(5, 5, 3, 3);
            }

            Tooltip(chip, textOrKey);
            return chip;
        }

        /// <summary>
        /// A text coloured by a state (MechJeb's green, yellow and red labels). Normal is the plain text colour, or a
        /// button's text colour with <paramref name="button"/>. Call it after the widget is built: its restyle runs later and wins.
        /// </summary>
        public void ToneText(TMP_Text t, Func<Tone> tone, bool button = false)
        {
            // named by the text it colours, as shown; "Status" while that text is empty (in the function, so it follows a language
            // switch; the model's own label set is not used here)
            var model = new Headless.StatusModel((Headless.StatusTone)tone(), () => (t != null ? ShownLabel(t.text) : null) ?? ShownLabel(StatusLabelKey));
            StyledPart part = TonePart(t, (Tone)model.Tone, button);
            string kind = button ? Headless.StyleParts.ButtonToneText : Headless.StyleParts.ToneText;
            model.Changed += tn => part.Part = Headless.StyleParts.Toned(kind, tn);
            syncs.Add(() => model.Sync((Headless.StatusTone)tone()));
        }

        public void ToneText(UIText t, Func<Tone> tone) => ToneText(t.tmpText, tone);

        /// <summary>A text in a fixed state colour (warnings, dim notes): restyled with the theme, no per-frame binding.</summary>
        public static void ToneText(TMP_Text t, Tone tone) => TonePart(t, tone);

        /// <summary>
        /// The part that paints <paramref name="t"/>'s colour in <paramref name="tone"/> (the skin's tone-text, or button-tone-text with
        /// <paramref name="button"/>: Normal is then a button's text colour), on a holder under the text: a part on a raycast text
        /// would take a press from the button or toggle around it. Its <see cref="StyledPart.OwnText"/> gives a colour of the text's own
        /// (data) over the tone's.
        /// </summary>
        public static StyledPart TonePart(TMP_Text t, Tone tone, bool button = false)
        {
            string kind = button ? Headless.StyleParts.ButtonToneText : Headless.StyleParts.ToneText;
            return StyledPart.Add(StyledPart.Holder(t.transform), Headless.StyleParts.Toned(kind, (Headless.StatusTone)tone), null, null, new[] { t });
        }

        public static void ToneText(UIText t, Tone tone) => ToneText(t.tmpText, tone);

        /// <summary>
        /// A small upper-case pill of text in a tone's colour ("LIMITING", "ON"), as tall as its text and a pixel above and below it,
        /// the text centred. Show it with <see cref="Visible"/>.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public LayoutPanel Badge(UIObject parent, string text, Tone tone)
        {
            const float pad = 1;
            LayoutPanel p = parent.Add<LayoutPanel>("Badge");
            p.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).ChildAlignment(TextAnchor.MiddleCenter).Padding(6, 6, (int)pad, (int)pad);
            p.Finish();
            // its height, over the image's (a layout element of a higher priority wins); its width stays the text's and padding
            LayoutElement size = p.GetComponent<LayoutElement>();
            if (size == null) size = p.gameObject.AddComponent<LayoutElement>();
            size.layoutPriority = 1;
            // the pill is the badge's node; its text is a part of it
            SpecNode node = Record(parent, p.gameObject, SpecKinds.Badge, text: text);
            UIText t = Label(p, text);
            ClearChildren(node);
            // the pill and the text's colour are the skin's (badge, its tone's variant); added first, so its sprite is there to measure
            Image pill = p.BackGround;
            StyledPart.Add(p.gameObject, Headless.StyleParts.Toned(Headless.StyleParts.Badge, (Headless.StatusTone)tone), pill, null, new[] { t.tmpText });
            Styled(p.gameObject, th =>
            {
                if (th.Font != null && t.tmpText.font != th.Font) t.tmpText.font = th.Font;
                float fontSize = Mathf.Round(th.FontSize * 0.8f);
                t.tmpText.fontSize = fontSize;
                t.tmpText.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
                t.GetComponent<LayoutElement>().minHeight = 0;
                // a sliced sprite is as tall as its two ends at least (the pill's 10 + 10 px), and the badge takes the tallest of its
                // image and its text: drawn at the text's height instead, the ends stay round (half the height each)
                // the height the rect gets (whole pixels), so the ends are exactly half of it
                float height = Mathf.Ceil(TextMeasure.MeasureStyled(t.tmpText.text, th, fontSize, FontStyles.Bold | FontStyles.UpperCase).y + 2 * pad);
                Vector4 border = pill.sprite != null ? pill.sprite.border : Vector4.zero;
                float ends = border.y + border.w;
                pill.pixelsPerUnitMultiplier = ends > 0 && height > 0 ? Mathf.Max(1, ends / height) : 1;
                size.minHeight = size.preferredHeight = height;
            });
            return p;
        }

        // ---- status bar ----

        /// <summary>
        /// A strip for state, across the window: a coloured edge on the left, a tint of the same colour behind, and the
        /// rows added to it. At the bottom (added last) it says who is in control; at the top it lists what is wrong.
        /// The tone is read every frame.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout StatusBar(UIObject parent, Func<Tone> tone)
        {
            LayoutPanel p = parent.Add<LayoutPanel>("StatusBar");
            p.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(1).Padding(9, 6, 3, 3);
            p.FlexibleLayout(true, false);
            p.Finish();
            Image edge = Overlay(p, "Edge", new Vector2(0, 0), new Vector2(0, 1), new Vector2(3, 0));
            // named by the first text its rows show (added after this returns), read when the label is asked for; the "Status"
            // fallback is in the function, so it follows a language switch (the model's own label set is not used here)
            var model = new Headless.StatusModel((Headless.StatusTone)tone(), () => FirstText(p) ?? ShownLabel(StatusLabelKey));
            p.gameObject.AddComponent<StatusBarView>().Model = model;

            // the tint and the edge are the skin's (status, status-edge), in the tone's variant
            StyledPart back = StyledPart.Add(p.gameObject, Headless.StyleParts.Toned(Headless.StyleParts.Status, model.Tone), p.BackGround);
            StyledPart edgePart = StyledPart.Add(edge.gameObject, Headless.StyleParts.Toned(Headless.StyleParts.StatusEdge, model.Tone), edge);
            model.Changed += tn =>
            {
                back.Part = Headless.StyleParts.Toned(Headless.StyleParts.Status, tn);
                edgePart.Part = Headless.StyleParts.Toned(Headless.StyleParts.StatusEdge, tn);
            };
            syncs.Add(() => model.Sync((Headless.StatusTone)tone()));
            Record(parent, p.gameObject, SpecKinds.Status, model);
            return p;
        }

        /// <summary>What a status with no text is called (a status bar whose rows show none now, an empty tone text): "Status".</summary>
        internal const string StatusLabelKey = KodeKitHost.LocPrefix + "Label_Status";

        /// <summary>
        /// The first text under <paramref name="o"/> that <paramref name="o"/> shows (no object between it and <paramref name="o"/> is
        /// hidden; <paramref name="o"/> itself may be), as a model shows it (<see cref="ShownLabel"/>); null when none has text, so a
        /// bar is never named by a row the player can't see. It allocates: read it when a label is asked for, never per frame.
        /// </summary>
        internal static string FirstText(UIObject o)
        {
            if (o == null) return null;
            Transform root = o.transform;
            foreach (TMP_Text t in o.GetComponentsInChildren<TMP_Text>(true))
            {
                bool shown = true;
                for (Transform x = t.transform; x != null && x != root; x = x.parent)
                    if (!x.gameObject.activeSelf)
                    {
                        shown = false;
                        break;
                    }
                if (!shown) continue;
                string s = ShownLabel(t.text);
                if (s != null) return s;
            }
            return null;
        }

        /// <summary>A status bar's Unity side: its model, for tests (the agent bridge does not read it).</summary>
        public sealed class StatusBarView : MonoBehaviour
        {
            /// <summary>The tone it draws and the rule for when it draws again.</summary>
            public Headless.StatusModel Model;
        }

        // ---- meter ----

        /// <summary>A meter's Unity side: its model and what it draws, for the agent bridge and tests.</summary>
        public sealed class MeterHandle : MonoBehaviour
        {
            public Headless.GaugeModel Model;

            /// <summary>The label as given (a '#key' or a text).</summary>
            public string Label;

            /// <summary>The fill: its anchorMax.x is the fraction drawn.</summary>
            public RectTransform Fill;

            /// <summary>The marks of the low and high bounds (inactive when that bound isn't set).</summary>
            public RectTransform LowMark, HighMark;

            /// <summary>The value's text (pushed as a char array: read it with GetParsedText).</summary>
            public TMP_Text Text;

            /// <summary>The meter's sentence in the current language (allocates).</summary>
            public string Describe() => Model.Describe(MeterWords, ShownLabel(Label));
        }

        static Headless.GaugeWords meterWords;
        static string meterWordsLanguage;

        /// <summary>
        /// The words of the meters' sentences and of their bars, from the localization keys (<see cref="KodeKitHost.LocPrefix"/> and <c>Meter_*</c>), read again
        /// after a language switch; a key that is missing keeps its English word.
        /// </summary>
        public static Headless.GaugeWords MeterWords
        {
            get
            {
                string language = KSP.Localization.Localizer.CurrentLanguage;
                if (meterWords != null && language == meterWordsLanguage) return meterWords;
                Headless.GaugeWords d = Headless.GaugeModel.DefaultWords;
                meterWords = new Headless.GaugeWords
                {
                    Reading = Tag("Reading", d.Reading), Scale = Tag("Scale", d.Scale), LowBound = Tag("LowBound", d.LowBound),
                    HighBound = Tag("HighBound", d.HighBound), ZoneRated = Tag("ZoneRated", d.ZoneRated), OffScale = Tag("OffScale", d.OffScale),
                    NotAvailable = Tag("NotAvailable", d.NotAvailable), Missing = Tag("Missing", d.Missing), Low = Tag("Low", d.Low),
                    Mid = Tag("Mid", d.Mid), High = Tag("High", d.High), Good = Tag("Good", d.Good), Fair = Tag("Fair", d.Fair), Poor = Tag("Poor", d.Poor),
                    BusySentence = Tag("Busy", d.BusySentence), BusyText = Tag("BusyText", d.BusyText)
                };
                meterWordsLanguage = language;
                return meterWords;
            }
        }

        // the raw text of a key, its <<1>> placeholders kept for GaugeWords.Fill
        static string Tag(string name, string fallback) =>
            KSP.Localization.Localizer.TryGetStringByTag(KodeKitHost.LocPrefix + "Meter_" + name, out string s) && !string.IsNullOrEmpty(s) ? s : fallback;

        /// <summary>
        /// label [bar] value: a value on a scale (<see cref="Headless.GaugeModel"/>, HTML's meter) as a filled bar, with marks at its
        /// low and high bounds and the value as text. The fill's colour is the rating's (good green, fair yellow, poor red, a plain bar
        /// the accent), and a fair or poor value also says its zone in words ("low", "high"), so colour is never the only sign. With
        /// no value or no scale the bar is empty and the text says so. The tooltip is the model's sentence. The model is read every
        /// frame while the meter is shown (a hidden one is not read), and the bar, marks and text are written only when what they show
        /// changed: no garbage. The meter owns the model's <see cref="Headless.GaugeModel.Sync"/>: others read it as drawn.
        /// <paramref name="template"/> is the widest value text expected, which sizes its cell. Several meters one under the other
        /// line up their bars in a grid: <see cref="PropertyGrid.Meter"/>.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public MeterHandle Meter(UIObject parent, string label, Headless.GaugeModel model, string template = "000 % high")
        {
            Layout row = parent.Add<Layout>("Meter");
            row.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(6).ChildAlignment(TextAnchor.MiddleLeft);
            row.FlexibleLayout(true, false);
            row.Finish();
            // the row is the meter's node; its label, bar and value text are its parts
            SpecNode node = Record(parent, row.gameObject, SpecKinds.Meter, model, text: label);
            MeterHandle made = MeterIn(row, label, model, template);
            ClearChildren(node);
            return made;
        }

        // the meter's cells (label, bar, value) in a row of its own or a grid's
        MeterHandle MeterIn(Layout row, string label, Headless.GaugeModel model, string template)
        {
            if (model.Label == null) model.Label = label;
            Label(row, label);

            UIEmpty bar = row.Add<UIEmpty>("Bar");
            bar.Finish();
            LayoutElement barLe = bar.gameObject.GetComponent<LayoutElement>() ?? bar.gameObject.AddComponent<LayoutElement>();
            barLe.flexibleWidth = 1;
            barLe.minWidth = 60;
            Image track = Overlay(bar, "Track", Vector2.zero, Vector2.one, Vector2.zero);
            track.raycastTarget = true; // the tooltip's target
            Image fill = Overlay(bar, "Fill", Vector2.zero, new Vector2(0, 1), Vector2.zero);
            Image lowMark = Overlay(bar, "LowMark", Vector2.zero, new Vector2(0, 1), new Vector2(2, 0));
            Image highMark = Overlay(bar, "HighMark", Vector2.zero, new Vector2(0, 1), new Vector2(2, 0));
            // the sliding segment is built the first time the meter is busy: a meter that never is has no overlay for it
            BusyBarDriver busyBar = null;

            UIEmpty cell = row.Add<UIEmpty>("MeterValue");
            UIText t = cell.Add<UIText>();
            t.Text("").Anchor(AnchorPresets.StretchAll);
            t.Finish();
            t.tmpText.enableWordWrapping = false;
            t.tmpText.alignment = TextAlignmentOptions.Right;
            t.tmpText.overflowMode = TextOverflowModes.Ellipsis;
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
            LayoutElement cellLe = cell.gameObject.GetComponent<LayoutElement>() ?? cell.gameObject.AddComponent<LayoutElement>();
            cell.Finish();
            var text = new CharText(t.tmpText);

            MeterHandle h = row.gameObject.AddComponent<MeterHandle>();
            h.Model = model;
            h.Label = label;
            h.Fill = fill.rectTransform;
            h.LowMark = lowMark.rectTransform;
            h.HighMark = highMark.rectTransform;
            h.Text = t.tmpText;
            Tooltips.Add(track.gameObject, h.Describe);

            Headless.GaugeRating shownRating = model.Rating;
            bool shownAvailable = model.Available;

            void Look(Theme th)
            {
                th.ApplyText(t.tmpText);
                Vector2 size = TextMeasure.Measure(template, th);
                cellLe.preferredWidth = size.x + 8;
                cellLe.preferredHeight = Mathf.Max(size.y, th.LineHeight);
                barLe.preferredHeight = barLe.minHeight = Mathf.Max(6, Mathf.Round(th.FontSize * 0.6f));
                track.sprite = fill.sprite = Sprites.Rounded;
                track.type = fill.type = Image.Type.Sliced;
                track.color = Alpha(th.Text, 0.12f);
                Color c = RatingColor(th, shownRating);
                fill.color = c;
                lowMark.color = highMark.color = Alpha(th.Text, 0.7f);
                t.tmpText.color = !shownAvailable ? th.Dim : shownRating == Headless.GaugeRating.Fair || shownRating == Headless.GaugeRating.Poor ? c : th.Text;
            }

            void Draw()
            {
                fill.rectTransform.anchorMax = new Vector2((float)model.Fraction, 1);
                Mark(lowMark, model.Available && model.Zoned && model.HasLow, model.FractionOf(model.Low));
                Mark(highMark, model.Available && model.Zoned && model.HasHigh, model.FractionOf(model.High));
                Headless.GaugeWords words = MeterWords;
                if (busyBar == null && model.Busy) busyBar = BusyBarIn(bar);
                busyBar?.SetBusy(model.Busy);
                model.FormatValue(text.Chars);
                if (model.Busy) text.Append(words.BusyText);
                else if (!model.Available) text.Append(words.Missing);
                else if (model.Rating == Headless.GaugeRating.Fair || model.Rating == Headless.GaugeRating.Poor) text.Append(' ').Append(words.Of(model.Zone));
                text.Commit();
                if (model.Rating == shownRating && model.Available == shownAvailable) return;
                shownRating = model.Rating;
                shownAvailable = model.Available;
                Look(Th);
            }

            Styled(row.gameObject, Look);
            Draw();
            GameObject go = row.gameObject;
            syncs.Add(() =>
            {
                // hidden (its setting off, a folded section): not read
                if (!go.activeInHierarchy) return;
                if (model.Sync()) Draw();
            });
            return h;
        }

        static void Mark(Image mark, bool shown, double at)
        {
            if (mark.gameObject.activeSelf != shown) mark.gameObject.SetActive(shown);
            if (!shown) return;
            RectTransform rt = mark.rectTransform;
            var a = new Vector2((float)at, 0);
            if (rt.anchorMin == a) return;
            rt.anchorMin = a;
            rt.anchorMax = new Vector2((float)at, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
        }

        static Color RatingColor(Theme th, Headless.GaugeRating r) =>
            r == Headless.GaugeRating.Good ? th.Good : r == Headless.GaugeRating.Fair ? th.Warn : r == Headless.GaugeRating.Poor ? th.Bad : th.Accent;

        // ---- action bar ----

        /// <summary>The bottom of a window: destructive actions on the left, the others on the right, the primary last.</summary>
        public class ActionBarRow
        {
            public readonly Layout Left, Right;

            /// <summary>The bar's parts: its buttons with their emphasis, label, enabled state and visibility, read from the buttons.</summary>
            public readonly Headless.ToolbarModel Model = new Headless.ToolbarModel();

            // the buttons in the order added, with their emphasis and the part each one is painted with (null: none)
            readonly System.Collections.Generic.List<Headless.ToolbarEmphasis> emphases = new System.Collections.Generic.List<Headless.ToolbarEmphasis>();
            readonly System.Collections.Generic.List<GameObject> buttons = new System.Collections.Generic.List<GameObject>();
            readonly System.Collections.Generic.List<StyledPart> parts = new System.Collections.Generic.List<StyledPart>();
            readonly Headless.PartBinder binder;

            internal ActionBarRow(Layout left, Layout right)
            {
                Left = left;
                Right = right;
                // each button's part from the model's flags (Disabled, read from the button itself, so no control is bound): an item is
                // a button among the shown ones of its emphasis, as the model counts them
                binder = new Headless.PartBinder(Model);
                for (int slot = 1; slot <= 3; slot++)
                {
                    var emphasis = (Headless.ToolbarEmphasis)(slot - 1);
                    binder.BindRows(slot, k => PartAt(emphasis, k));
                }
            }

            // the part of the shown button at a position among the shown ones of an emphasis (null: none)
            StyledPart PartAt(Headless.ToolbarEmphasis emphasis, int item)
            {
                int n = 0;
                for (int i = 0; i < buttons.Count; i++)
                {
                    if (emphases[i] != emphasis || buttons[i] == null || !buttons[i].activeInHierarchy) continue;
                    if (n++ == item) return parts[i];
                }
                return null;
            }

            // a headless window's bar: its two button rows' parts (Left and Right are null, and so is the binder: the bar has no look)
            readonly IPart leftPart, rightPart;

            internal ActionBarRow(IPart left, IPart right)
            {
                leftPart = left;
                rightPart = right;
            }

            /// <summary>Whether the bar is a headless window's: its buttons are parts only (<see cref="DangerPart"/>…).</summary>
            public bool IsHeadless => leftPart != null;

            public UIButton Danger(string text, Action onClick) => Added(Button(Drawn(Left), text, onClick, ButtonRole.Danger), Headless.ToolbarEmphasis.Danger);
            public UIButton Normal(string text, Action onClick) => Added(Button(Drawn(Right), text, onClick, ButtonRole.Normal), Headless.ToolbarEmphasis.Normal);
            public UIButton Primary(string text, Action onClick) => Added(Button(Drawn(Right), text, onClick, ButtonRole.Primary), Headless.ToolbarEmphasis.Primary);

            // a uGUI button needs a drawn bar: a headless one has its parts only
            Layout Drawn(Layout row) => IsHeadless ? throw SpecRecorders.Unsupported("ActionBarRow's UIButton") : row;

            /// <summary><see cref="Danger"/> as a part, in a drawn or a headless window's bar.</summary>
            public IPart DangerPart(string text, Action onClick) =>
                IsHeadless ? AddedPart(leftPart, text, onClick, ButtonRole.Danger, Headless.ToolbarEmphasis.Danger) : PartOf(Danger(text, onClick));

            /// <summary><see cref="Normal"/> as a part, in a drawn or a headless window's bar.</summary>
            public IPart NormalPart(string text, Action onClick) =>
                IsHeadless ? AddedPart(rightPart, text, onClick, ButtonRole.Normal, Headless.ToolbarEmphasis.Normal) : PartOf(Normal(text, onClick));

            /// <summary><see cref="Primary"/> as a part, in a drawn or a headless window's bar.</summary>
            public IPart PrimaryPart(string text, Action onClick) =>
                IsHeadless ? AddedPart(rightPart, text, onClick, ButtonRole.Primary, Headless.ToolbarEmphasis.Primary) : PartOf(Primary(text, onClick));

            // a headless button: the model reads its node (its text, enabled and shown as the description has them) and clicks it
            // through the node's enabled state, as a drawn bar reads and invokes its button
            IPart AddedPart(IPart row, string text, Action onClick, ButtonRole role, Headless.ToolbarEmphasis emphasis)
            {
                IPart b = Button(row, text, onClick, role);
                SpecNode n = b.Node;
                // its text localized when it changes only: the bar's sync reads every label each frame
                string key = null, shown = "";
                Model.Add(emphasis, () =>
                {
                    if (!ReferenceEquals(n.Text, key))
                    {
                        key = n.Text;
                        shown = Loc(key ?? "");
                    }
                    return shown;
                }, () => n.EnabledNow, () => n.Shown, () =>
                {
                    if (n.EnabledNow) onClick?.Invoke();
                });
                Model.Sync();
                return b;
            }

            // the model reads the button itself, so whatever else enables, hides or relabels it stays the truth
            UIButton Added(UIButton b, Headless.ToolbarEmphasis emphasis)
            {
                var button = b.GetComponent<Button>();
                TMP_Text label = b.GetComponentInChildren<TMP_Text>();
                GameObject go = b.gameObject;
                // as drawn: a folded section or a blocking CanvasGroup reads as hidden or disabled; a destroyed button reads as no part
                Model.Add(emphasis, () => label != null ? label.text : "", () => button != null && button.IsInteractable(),
                    () => go != null && go.activeInHierarchy, () =>
                    {
                        if (button != null) button.onClick.Invoke();
                    });
                emphases.Add(emphasis);
                buttons.Add(go);
                parts.Add(go.GetComponent<StyledPart>());
                // the model reads the bar now, so the window's next sync sees what changes after this (a button turned off once built);
                // its first read only takes a stamp, and then the binder paints the button here
                if (!Model.Sync()) binder.Repaint();
                return b;
            }
        }

        [Obsolete("use the IPart overload; see USING Changes")]
        public static ActionBarRow ActionBar(UIObject parent) => ActionBar(parent, null);

        /// <summary>The action bar of <paramref name="window"/>: its model follows the buttons from the window's sync.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static ActionBarRow ActionBar(UIObject parent, KodeWindow window)
        {
            ActionBarRow bar = ActionBarLayout(parent);
            if (window != null) window.AddSync(() => bar.Model.Sync());
            return bar;
        }

        // a headless window's bar: a rule, then the bar's node (its model) holding its two button rows
        static ActionBarRow ActionBarHeadless(IPart parent, KodeWindow window)
        {
            SpecRecorders.Container(parent, SpecKinds.Rule);
            SpecNode node = SpecRecorders.Container(parent, SpecKinds.Bar);
            var bar = new ActionBarRow(SpecRecorders.Container(node, SpecKinds.Row), SpecRecorders.Container(node, SpecKinds.Row));
            node.Model = bar.Model;
            if (window != null) window.AddSync(() => bar.Model.Sync());
            return bar;
        }

        static ActionBarRow ActionBarLayout(UIObject parent)
        {
            Rule(parent);
            Layout row = Row(parent);
            // the row is the bar's node (its model is made below); its two button rows are inside it
            UnrecordIn(parent, row.gameObject);
            SpecNode node = RecordIn(parent, row.gameObject, SpecKinds.Bar);
            Layout left = Row(row), right = Row(row);
            left.FlexibleLayout(false, false);
            FlexibleSpace(row);
            right.transform.SetAsLastSibling();
            right.FlexibleLayout(false, false);
            var bar = new ActionBarRow(left, right);
            if (node != null) node.Model = bar.Model;
            return bar;
        }

        // ---- grids ----

        /// <summary>Rows of <paramref name="columns"/> cells, all the same size (<see cref="UniformGridLayout"/>).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static Layout UniformGrid(UIObject parent, int columns, float spacing = 2)
        {
            Layout g = parent.Add<Layout>("UniformGrid");
            var lg = g.gameObject.AddComponent<UniformGridLayout>();
            lg.Columns = columns;
            lg.Spacing = spacing;
            g.FlexibleLayout(true, false);
            g.Finish();
            RecordIn(parent, g.gameObject, SpecKinds.Grid);
            return g;
        }

        /// <summary>Children left to right, wrapping at the window's width (<see cref="FlowLayout"/>).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static Layout FlowWrap(UIObject parent, float spacing = 4)
        {
            Layout g = parent.Add<Layout>("FlowWrap");
            var lg = g.gameObject.AddComponent<FlowLayout>();
            lg.Spacing = spacing;
            lg.LineSpacing = spacing;
            g.FlexibleLayout(true, false);
            g.Finish();
            RecordIn(parent, g.gameObject, SpecKinds.Flow);
            return g;
        }

        /// <summary>A 3×3 grid of slots around a centre; put a widget in a slot, leave the others empty.</summary>
        public class CompassGrid
        {
            readonly Layout[] slots;
            public readonly Layout Grid;

            internal CompassGrid(Layout grid, Layout[] slots)
            {
                Grid = grid;
                this.slots = slots;
            }

            public Layout this[Dir d] => slots[(int)d];
        }

        /// <summary>
        /// Up to eight cells around a centre, all the same size (the SmartASS navball cross, the landing nudge pad).
        /// <paramref name="cell"/>: the smallest cell size (0: the widgets' own).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static CompassGrid Compass(UIObject parent, float cell = 0)
        {
            Layout grid = UniformGrid(parent, 3);
            var slots = new Layout[9];
            for (int i = 0; i < 9; i++)
            {
                Layout slot = grid.Add<Layout>("Slot" + (Dir)i);
                slot.Vertical().ControlChildSize(true, true).ChildForceExpand(true, true);
                slot.Finish();
                if (cell > 0)
                {
                    var le = slot.gameObject.AddComponent<LayoutElement>();
                    le.minWidth = le.minHeight = cell;
                }
                slots[i] = slot;
            }
            return new CompassGrid(grid, slots);
        }

        // ---- property grid ----

        /// <summary>
        /// Option rows in shared columns, [switch] label [field] unit, so the fields of a block line up (Utilities,
        /// Ascent Settings). The label column takes the extra width. A row whose switch is off dims its field and unit.
        /// </summary>
        public class PropertyGrid
        {
            readonly KodeWindow w;
            public readonly Layout Table;

            internal PropertyGrid(KodeWindow w, Layout table)
            {
                this.w = w;
                Table = table;
            }

            // a headless window's grid: its rows are nodes in the grid's node, and its methods return no Layout (LastRow is the row's part)
            readonly SpecNode grid;

            internal PropertyGrid(KodeWindow w, SpecNode node)
            {
                this.w = w;
                this.grid = node;
            }

            bool IsHeadless => grid != null;

            /// <summary>The grid's own part (its node).</summary>
            public IPart Part => grid ?? PartOf(Table);

            /// <summary>The part of the row made last (a switch row to hide, a value row): the same in a drawn and a headless window.</summary>
            public IPart LastRow { get; private set; }

            IPart HeadlessRow()
            {
                LastRow = SpecRecorders.Container(grid, SpecKinds.Row);
                return LastRow;
            }

            /// <summary>The column that takes the extra width: 1, the label, for [switch] label [field] unit rows; 0 for rows without a switch.</summary>
            public int FlexibleColumn
            {
                get => IsHeadless ? grid.FlexColumn : Table.GetComponent<TableLayout>().FlexibleColumn;
                set
                {
                    if (IsHeadless)
                    {
                        grid.FlexColumn = value;
                        return;
                    }
                    Table.GetComponent<TableLayout>().FlexibleColumn = value;
                    SpecNode node = w.NodeOf(Table.gameObject);
                    if (node != null) node.FlexColumn = value;
                }
            }

            /// <summary>An empty row: add its cells in column order (switch, label, field, unit).</summary>
            public Layout Row()
            {
                if (IsHeadless) throw SpecRecorders.Unsupported("PropertyGrid.Row");
                Layout row = Table.Add<Layout>("GridRow");
                row.gameObject.AddComponent<TableRow>();
                row.Finish();
                RecordIn(Table, row.gameObject, SpecKinds.Row);
                LastRow = PartOf(row);
                return row;
            }

            /// <summary>An empty row as a part, in a drawn or a headless window: add its cells in column order with the IPart factories.</summary>
            public IPart RowPart() => IsHeadless ? HeadlessRow() : PartOf(Row());

            // an empty cell keeps its column: a node, so the row's cells are its nodes
            static void Empty(UIObject row)
            {
                UIEmpty e = row.Add<UIEmpty>("Empty");
                e.Finish();
                RecordIn(row, e.gameObject, SpecKinds.Space);
            }

            /// <summary>
            /// [switch] label [field] unit; without a field, [switch] label. <paramref name="tone"/> colours the label (a
            /// limiter that is acting now). <paramref name="suffix"/>: a short word at the right end of the label cell, next to
            /// the field column ("Lo" of a Lo/Hi pair); it flips the switch and takes the tone like the label, and is not part of
            /// the switch's name. <paramref name="range"/>: a number field's range (<see cref="EditFields.Field"/>).
            /// </summary>
            public Layout Switch(string label, Func<bool> get, Action<bool> set, Func<string> text = null, Action<string> setText = null,
                float width = 60, string unit = null, Func<bool> valid = null, Func<Tone> tone = null, FieldKind kind = FieldKind.Number,
                string suffix = null, Headless.NumberRange range = null)
            {
                if (IsHeadless)
                {
                    IPart r = HeadlessRow();
                    SpecRecorders.Toggle(r, "Switch", label, get, set, Headless.StyleParts.Switch);
                    SpecRecorders.Label(r, label);
                    if (suffix != null) SpecRecorders.Label(r, suffix);
                    if (text == null) return null;
                    SpecRecorders.Field(r, text, setText, valid, label, range);
                    SpecRecorders.Label(r, unit ?? "");
                    return null;
                }
                Layout row = Row();
                Toggle t = w.Switch(row, get, set);
                UIText l;
                if (suffix == null) l = Label(row, label);
                else
                {
                    // one cell: the label takes the space, the suffix keeps its width at the right
                    Layout cell = KodeWindow.Row(row);
                    l = Label(cell, label, true);
                    UIText s = Label(cell, suffix);
                    LabelFlips(s, t);
                    if (tone != null) w.ToneText(s, tone);
                }
                LabelFlips(l, t);
                w.Labelled(t, label);
                if (tone != null) w.ToneText(l, tone);
                if (text == null) return row;
                TMP_InputField f = EditFields.Field(w, row, text, setText, width, valid, kind: kind, range: range);
                w.Labelled(f, label);
                UIText u = Label(row, unit ?? "");
                Dim(f.gameObject, u.gameObject, () => !get());
                return row;
            }

            /// <summary>
            /// label [bar] value: a meter (<see cref="KodeWindow.Meter"/>) in a grid of its own, so the bars of the meters under one
            /// another start at one column (make the grid with <see cref="FlexibleColumn"/> 1, the bar).
            /// </summary>
            public MeterHandle Meter(string label, Headless.GaugeModel model, string template = "000 % high")
            {
                if (IsHeadless)
                {
                    LastRow = SpecRecorders.Meter(grid, label, model);
                    return null;
                }
                Layout row = Row();
                // the row is the meter's node; its label, bar and value text are its parts
                KodeWindow.UnrecordIn(Table, row.gameObject);
                SpecNode node = w.Record(Table, row.gameObject, SpecKinds.Meter, model, text: label);
                MeterHandle made = w.MeterIn(row, label, model, template);
                ClearChildren(node);
                return made;
            }

            /// <summary>A row of one cell across the grid: a sub-heading, a note, a button.</summary>
            public UIText Note(string text)
            {
                if (IsHeadless)
                {
                    SpecRecorders.Label(HeadlessRow(), text);
                    return null;
                }
                Layout row = Row();
                UIText t = Label(row, text);
                Styled(t.gameObject, th => th.ApplyText(t.tmpText, th.Dim));
                return t;
            }

            /// <summary><see cref="Note"/> as a part, its label's, in a drawn or a headless window (<see cref="LastRow"/> is its row).</summary>
            public IPart NotePart(string text)
            {
                if (!IsHeadless) return PartOf(Note(text));
                return SpecRecorders.Label(HeadlessRow(), text);
            }

            /// <summary>
            /// label [field] unit, no switch. <paramref name="kind"/>: what the field holds (<see cref="EditFields.Align"/>);
            /// <paramref name="range"/>: a number field's range (<see cref="EditFields.Field"/>).
            /// </summary>
            public Layout Field(string label, Func<string> text, Action<string> setText, float width = 60, string unit = null, Func<bool> valid = null,
                FieldKind kind = FieldKind.Number, Headless.NumberRange range = null)
            {
                if (IsHeadless)
                {
                    IPart r = HeadlessRow();
                    SpecRecorders.Container(r, SpecKinds.Space);
                    SpecRecorders.Label(r, label);
                    SpecRecorders.Field(r, text, setText, valid, label, range);
                    SpecRecorders.Label(r, unit ?? "");
                    return null;
                }
                Layout row = Row();
                Empty(row);
                Label(row, label);
                w.Labelled(EditFields.Field(w, row, text, setText, width, valid, kind: kind, range: range), label);
                Label(row, unit ?? "");
                return row;
            }

            /// <summary>
            /// label [read-out] unit: the value as text in the field column, edited in place when clicked
            /// (<see cref="EditFields.InlineEdit"/>). Its cells are a field row's.
            /// </summary>
            public Layout InlineEdit(string label, Func<string> text, Action<string> setText, float width = 60, string unit = null,
                Func<string, bool> parses = null, Func<bool> enabled = null, Func<Color?> readOutColor = null, Func<string, string> normalise = null,
                FieldKind kind = FieldKind.Number)
            {
                if (IsHeadless)
                {
                    // the field on an InlineEditModel, as drawn; the read-out's colour is a look (LastRow is the row)
                    IPart r = HeadlessRow();
                    SpecRecorders.Container(r, SpecKinds.Space);
                    SpecRecorders.Label(r, label);
                    SpecRecorders.InlineEdit(r, text, setText, parses, enabled, normalise, label);
                    SpecRecorders.Label(r, unit ?? "");
                    return null;
                }
                Layout row = Row();
                Empty(row);
                Label(row, label);
                w.Labelled(EditFields.InlineEdit(w, row, text, setText, width, parses, enabled, readOutColor, normalise, kind: kind), label);
                Label(row, unit ?? "");
                return row;
            }

            /// <summary>
            /// label value [unit]: a read-out in the label and field columns, its unit in the unit column as a field's. The value's
            /// cell is sized from <paramref name="template"/> (its longest text) when given, else from the value when the row is made.
            /// </summary>
            public Layout Value(string label, Func<string> value, string unit = null, string template = null)
            {
                if (IsHeadless)
                {
                    IPart r = HeadlessRow();
                    SpecRecorders.Container(r, SpecKinds.Space);
                    SpecRecorders.Label(r, label);
                    SpecRecorders.Readout(r, template, value);
                    if (unit != null) SpecRecorders.Label(r, unit);
                    return null;
                }
                Layout row = Row();
                Empty(row);
                Label(row, label);
                UIText v = template != null ? w.BoundLabel(row, template, value) : w.BoundLabel(row, value);
                v.tmpText.alignment = TextAlignmentOptions.Right;
                if (unit != null) Label(row, unit);
                return row;
            }

            /// <summary>
            /// Fade some cells while a condition holds (the field of a switched-off option). A control with a part of its own (a field, a
            /// button) takes the dim through that part (<see cref="StyledPart.HostAlpha"/>), which keeps its own disabled fade with it.
            /// </summary>
            public void Dim(GameObject a, GameObject b, Func<bool> dim)
            {
                // a fade is the drawn cells' look
                if (IsHeadless || a == null) return;
                Action<float> fa = Fader(a);
                Action<float> fb = b == null ? null : Fader(b);
                bool shown = !dim();
                void Apply()
                {
                    float alpha = shown ? 1 : 0.4f;
                    fa(alpha);
                    fb?.Invoke(alpha);
                }
                Apply();
                w.AddSync(() =>
                {
                    bool v = !dim();
                    if (v == shown) return;
                    shown = v;
                    Apply();
                });
            }

            /// <summary><see cref="Dim(GameObject, GameObject, Func{bool})"/> on parts (a cell's part, or null); a fade is a drawn cell's look only.</summary>
            public void Dim(IPart a, IPart b, Func<bool> dim)
            {
                if (IsHeadless || a == null || InHeadless(a)) return;
                Dim(ObjectOf(a), b == null ? null : ObjectOf(b), dim);
            }

            // the part's group when the cell has a part (one writer for both fades), else a group of the dim's own
            static Action<float> Fader(GameObject go)
            {
                StyledPart part = go.GetComponent<StyledPart>();
                if (part != null) return alpha => part.HostAlpha = alpha;
                CanvasGroup g = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
                return alpha => g.alpha = alpha;
            }
        }

        [Obsolete("use the IPart overload; see USING Changes")]
        public PropertyGrid Properties(UIObject parent)
        {
            Layout table = parent.Add<Layout>("PropertyGrid");
            var lg = table.gameObject.AddComponent<TableLayout>();
            lg.FlexibleColumn = 1;
            lg.ColumnSpacing = 6;
            table.FlexibleLayout(true, false);
            table.Finish();
            Styled(table.gameObject, th => lg.RowSpacing = Mathf.Max(1, th.Spacing));
            SpecNode node = RecordIn(parent, table.gameObject, SpecKinds.Columns);
            if (node != null) node.FlexColumn = lg.FlexibleColumn;
            return new PropertyGrid(this, table);
        }

        // ---- tabs and master-detail ----

        /// <summary>
        /// One window, several pages: underlined tabs over one panel per page, only the selected one shown. Returns the
        /// pages. Without get/set the window keeps the selection itself. The tabs are a <see cref="Headless.ChoiceModel"/> (tab
        /// items); the pages follow its shown entry, so a pick shows its page in the same frame.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout[] Tabs(UIObject parent, string[] titles, Func<int> get = null, Action<int> set = null, string label = null) =>
            Tabs(parent, titles, get, set, out _, label);

        /// <summary>A <see cref="Tabs"/> that also hands out its model.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout[] Tabs(UIObject parent, string[] titles, Func<int> get, Action<int> set, out Headless.ChoiceModel model, string label = null) =>
            Tabs(parent, titles, get, set, out _, out model, label);

        /// <summary>A <see cref="Tabs"/> that also hands out its <see cref="Headless.TabPanelModel"/> (the shown page and the parts).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout[] Tabs(UIObject parent, string[] titles, Func<int> get, Action<int> set, out Headless.TabPanelModel tabs, out Headless.ChoiceModel model,
            string label = null)
        {
            if (get == null || set == null)
            {
                var own = new Headless.TabIndex();
                get = get ?? own.Get;
                set = set ?? own.Set;
            }
            Layout strip = SegmentedCore(parent, titles, get, set, ChoiceStyle.Tabs, out Headless.ChoiceModel choice, out Headless.CommitTarget<int> target, label);
            model = choice;
            // the tab list and the shown page are one model: the control's description (and the bridge's) has the page's panel
            var panels = new Headless.TabPanelModel(choice);
            target.Model = panels;
            tabs = panels;
            SpecNode stripNode = NodeOf(strip.gameObject);
            if (stripNode != null) stripNode.Model = panels;
            var pages = new Layout[titles.Length];
            for (int i = 0; i < titles.Length; i++)
            {
                pages[i] = Panel(parent);
                // a page is a panel node shown while its tab is
                int shownPage = i;
                NodeOf(pages[i].gameObject)?.AddVisible(() => panels.IsShown(shownPage));
            }
            void Pages()
            {
                for (int i = 0; i < pages.Length; i++)
                {
                    bool on = panels.IsShown(i);
                    if (pages[i].gameObject.activeSelf != on) pages[i].gameObject.SetActive(on);
                }
            }
            Pages();
            panels.PageChanged += _ => Pages();
            return pages;
        }

        /// <summary>
        /// A list on the left, the selected item's details on the right (the planner's operations). Consecutive items
        /// with the same group are listed under its header. Returns the details panel. The list is a
        /// <see cref="Headless.ChoiceModel"/> of options (nothing selected is allowed): a click picks through it, and its shown
        /// entry marks the row.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout MasterDetail(UIObject parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group,
            Func<int> get, Action<int> set) => MasterDetail(parent, listWidth, height, count, name, group, get, set, out _);

        /// <summary>A <see cref="MasterDetail"/> that also hands out its list's model.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout MasterDetail(UIObject parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group,
            Func<int> get, Action<int> set, out Headless.ChoiceModel model)
        {
            // the label before the row is added: Row(parent) is the last thing in the parent then, not the text
            string label = MasterLabel(parent, count, group);
            Layout row = Row(parent);
            row.ChildAlignment(TextAnchor.UpperLeft);
            MasterList(label, row, listWidth, height, count, name, group, get, set, false, out model);
            Layout detail = Panel(row);
            detail.FlexibleLayout(true, false);
            return detail;
        }

        /// <summary>
        /// A <see cref="MasterDetail"/> whose list and details sit in a <see cref="Split"/>: a drag on the handle between them
        /// resizes the two, and a double-click on it collapses the list (<paramref name="minList"/> is its least width, and a drag
        /// below half of it collapses the list) or restores it. The list starts <paramref name="listWidth"/> wide unless
        /// <paramref name="load"/> gives saved sizes under <paramref name="id"/> (<paramref name="save"/> is told each drag). Hands out
        /// the list's model and the split's. Returns the details panel.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout MasterDetail(UIObject parent, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group,
            Func<int> get, Action<int> set, out Headless.ChoiceModel model, out Headless.SplitModel split, float minList = 80, float minDetail = 120,
            string id = null, Func<string, float[]> load = null, Action<string, float[], Headless.ChangeSource, Headless.ChangeReason> save = null)
        {
            string label = MasterLabel(parent, count, group);
            SplitView view = Split(parent, 2, true, height, out split, null, id, load, save);
            split.Limit(0, minList, float.PositiveInfinity, true).Limit(1, minDetail).Initial(0, listWidth);
            MasterList(label, view.PanelOf(0), listWidth, height, count, name, group, get, set, true, out model);
            return view.PanelOf(1);
        }

        // a master-detail list's name: the text before it in its parent, else its first group's header, else the window's title; read before
        // the row or split that holds the list is added to the parent (LabelBefore reads what is last in it)
        string MasterLabel(UIObject parent, int count, Func<int, string> group) =>
            LabelBefore(parent) ?? (count > 0 ? group?.Invoke(0) : null) ?? Behaviour.Frame.Label;

        // the list of a master-detail in <host>: its scroll list, rows and model; fill: the list takes its panel's width, else it is listWidth wide
        void MasterList(string label, UIObject host, float listWidth, float height, int count, Func<int, string> name, Func<int, string> group,
            Func<int> get, Action<int> set, bool fill, out Headless.ChoiceModel model)
        {
            ScrollView sv = ScrollList(host, height, out Layout list);
            ScrollAreaView.ModelOf(sv).Label = label;
            var sle = sv.GetComponent<LayoutElement>();
            if (fill)
            {
                sle.minWidth = 0;
                sle.preferredWidth = -1;
                sle.flexibleWidth = 1;
            }
            else
            {
                sle.flexibleWidth = 0;
                sle.minWidth = sle.preferredWidth = listWidth;
            }

            // a selection rather than a setting: a commit, but not an edit for the owner to save
            Headless.CommitTarget<int> target = Target("MasterDetail", get, set, null, false);
            target.Control = list;
            var choice = new Headless.ChoiceModel(count, get, target.Set)
            {
                ItemLabels = new string[count], ItemRole = Headless.PartRole.Option, ItemStyle = Headless.StyleParts.ListRow
            };
            target.Model = choice;
            LabelTarget(target, label);
            model = choice;
            // the list is the choice's node, inside its scroll node; the group headers and rows made in it are its items
            SpecNode choiceNode = Record(sv, list.gameObject, target.Kind, choice, target: target);
            var rows = new UIButton[count];
            string lastGroup = null;
            for (int i = 0; i < count; i++)
            {
                string g = group?.Invoke(i);
                if (g != null && g != lastGroup)
                {
                    UIText h = Header(list, g, true);
                    h.tmpText.margin = new Vector4(6, 5, 0, 1);
                }
                lastGroup = g;
                int k = i;
                string text = name(i);
                choice.ItemLabels[i] = Loc(text);
                rows[i] = ListRow(list, text, () => choice.Select(k, Pointer));
            }
            void Mark()
            {
                for (int i = 0; i < rows.Length; i++) SetSelected(rows[i], choice.IsOn(i));
            }
            Mark();
            // a pick (which syncs the model itself) and a change from outside both mark the row, at once
            choice.ValueChanged += _ => Mark();
            syncs.Add(() => choice.Sync());
            ClearChildren(choiceNode);
        }

        // ---- title bar ----

        /// <summary>
        /// A flat icon button in the title bar, before the close button (the custom windows' edit and copy). The tooltip
        /// is a text or a '#key', and names the icon's entry in the title's context menu.
        /// </summary>
        public UIButton TitleIcon(Sprite icon, string tooltip, Action onClick)
        {
            UIButton b = IconButton(TitleRow, icon, onClick);
            FlatIcon(b, false);
            b.transform.SetSiblingIndex(CloseButton.transform.GetSiblingIndex());
            NodeOf(b.gameObject)?.MoveBefore(NodeOf(CloseButton.gameObject)); // the description in the same order
            if (!string.IsNullOrEmpty(tooltip)) Tooltips.Add(b.gameObject, tooltip); // a '#key' is localized when shown
            NameButtonByKey(b, tooltip);
            AddTitleMenuEntry(b, tooltip);
            return b;
        }

        /// <summary>A borderless square title-bar button showing an icon or a short text ("?"); the close button turns red on hover.</summary>
        static void FlatIcon(UIButton b, bool close)
        {
            UnityEngine.Object.Destroy(b.GetComponent<ClickFlash>());
            b.Content.Padding(2);
            var le = b.gameObject.GetComponent<LayoutElement>() ?? b.gameObject.AddComponent<LayoutElement>();
            Transform iconT = b.Content.transform.Find("Icon");
            Image icon = iconT != null ? iconT.GetComponent<Image>() : null;
            TMP_Text text = icon == null ? b.GetComponentInChildren<TMP_Text>() : null;
            Styled(b.gameObject, th =>
            {
                float size = th.FontSize + 3;
                le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = size;
                if (icon == null) return;
                var ile = icon.GetComponent<LayoutElement>();
                ile.minWidth = ile.preferredWidth = ile.minHeight = ile.preferredHeight = Mathf.Round(th.FontSize * 0.75f);
            });
            // nothing at rest, a light box under the pointer (red for the close button); the icon or text dimmed, bold
            string part = close ? Headless.StyleParts.TitleClose : Headless.StyleParts.TitleIcon;
            Part(b.GetComponent<Button>(), b.GetComponent<Image>(), part, text != null ? new[] { text } : null, icon != null ? new[] { icon } : null);
            SpecNode n = WindowOf(b.transform)?.NodeOf(b.gameObject);
            if (n != null) n.Part = part; // the node in step with the repaint, as the bridge reads its style from it
        }
    }
}
