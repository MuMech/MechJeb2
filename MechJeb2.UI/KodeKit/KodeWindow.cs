// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeUI;
using KSP.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using SpecKinds = KodeKit.Headless.SpecKinds;
using SpecNode = KodeKit.Headless.SpecNode;

namespace KodeKit
{
    /// <summary>
    /// A scroll list's width from its rows (<see cref="KodeWindow.ScrollList"/> with fitWidth): their preferred width and the
    /// scrollbar's room, read at each layout of the window. The rows are laid out first (uGUI computes a child's sizes before its
    /// parent's), and the other sizes are left to the list's LayoutElement (-1: not set here).
    /// </summary>
    sealed class ScrollFitWidth : UIBehaviour, ILayoutElement
    {
        public RectTransform Content;
        public float Inset;
        float width = -1;

        public void CalculateLayoutInputHorizontal() => width = Content != null ? LayoutUtility.GetPreferredWidth(Content) + Inset : -1;

        public void CalculateLayoutInputVertical() { }

        public float minWidth => width;
        public float preferredWidth => width;
        public float flexibleWidth => -1;
        public float minHeight => -1;
        public float preferredHeight => -1;
        public float flexibleHeight => -1;
        public int layoutPriority => 1;

        protected override void OnEnable()
        {
            base.OnEnable();
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
        }
    }

    /// <summary>
    /// A short highlight after a click, so an action with no visible result still shows it happened. Disabled between
    /// flashes, so the hundreds of idle buttons of the open windows cost no Update call: the button's onClick starts it.
    /// </summary>
    public class ClickFlash : MonoBehaviour
    {
        public Image Target;
        public static Color FlashColor = new Color(0.55f, 1f, 0.55f, 1f);
        // the timing is the model's: the view keeps the colours
        readonly Headless.PressFlash timing = new Headless.PressFlash();
        Color baseColor, written;

        /// <summary>Adds a flash to the button, started by its onClick, so a click of a disabled button shows none.</summary>
        public static ClickFlash Add(Button button, Image target)
        {
            var flash = button.gameObject.AddComponent<ClickFlash>();
            flash.Target = target;
            flash.enabled = false;
            // a view may destroy the flash (segmented bars, chips): the listener stays on the button
            button.onClick.AddListener(() => { if (flash != null) flash.Flash(); });
            return flash;
        }

        public void Flash()
        {
            if (Target == null || !gameObject.activeInHierarchy) return;
            if (timing.Begin(Time.unscaledTime)) written = baseColor = Target.color;
            enabled = true;
        }

        void Update()
        {
            if (!timing.Active)
            {
                enabled = false;
                return;
            }
            // repainted since the last frame (a selection turning green, a role change): fade back to the new colour
            if (Target.color != written) baseColor = Target.color;
            float weight = timing.Step(Time.unscaledTime);
            if (weight < 0)
            {
                Target.color = baseColor;
                enabled = false;
                return;
            }
            Target.color = written = Color.Lerp(FlashColor, baseColor, weight);
        }

        void OnDisable()
        {
            if (!timing.Active || Target == null) return;
            Target.color = baseColor;
            timing.End();
        }
    }

    /// <summary>
    /// A window's root. KodeKit windows have their own title row and drag through DragHandle only, which keeps the clamp,
    /// the window lock and the position save.
    /// </summary>
    public class KodeRootWindow : LayoutPanel
    {
    }

    /// <summary>Holds the <see cref="Headless.ButtonModel"/> of a list row, so <see cref="KodeWindow.SetSelected"/> finds it.</summary>
    public class ButtonPart : MonoBehaviour
    {
        /// <summary>The row's model: its click, its selected state and its part props.</summary>
        public Headless.ButtonModel Model;
    }

    /// <summary>Calls Click when the object is clicked (labels that act like buttons).</summary>
    public class ClickHandler : MonoBehaviour, IPointerClickHandler
    {
        public Action Click;
        public void OnPointerClick(PointerEventData e) => Click?.Invoke();
    }

    /// <summary>
    /// Hold-to-repeat behaviour for GUILayout.RepeatButton parity: fires on the press, then every 0.2 s while held. The
    /// first action runs from the press itself, so a press and release in the same frame (a tap, a low frame rate) still
    /// counts. Real time, so it repeats at the same rate in time warp.
    /// </summary>
    public class RepeatTrigger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Action Action;

        /// <summary>When set, a hold is one commit on this target (its first action and every repeat).</summary>
        public Headless.CommitTarget Group
        {
            get => hold.Group;
            set => hold.Group = value;
        }

        /// <summary>The hold-to-repeat timer (the button model's <see cref="Headless.ButtonModel.Hold"/>).</summary>
        public Headless.HoldRepeat Hold => hold;

        /// <summary>
        /// When set and true, the press does nothing and a hold that runs ends at its next repeat (a button whose action is already
        /// under way: <see cref="KodeWindow.RepeatButton(Headless.IPart, string, Action, out Headless.ButtonModel)"/> sets it to the model's
        /// <see cref="Headless.ButtonModel.IsPending"/>).
        /// </summary>
        public Func<bool> Refuse;

        Headless.HoldRepeat hold;
        Selectable button;

        /// <summary>Runs <paramref name="timer"/> in place of its own (a button drawn from a node whose model has its hold).</summary>
        internal void Use(Headless.HoldRepeat timer) => hold = timer;

        public RepeatTrigger() => hold = new Headless.HoldRepeat(() => Action?.Invoke());

        void Awake() => button = GetComponent<Selectable>();

        public void OnPointerDown(PointerEventData e)
        {
            // like Unity's Button: the left button only, and nothing while the button is disabled (a right drag turns the camera)
            if (e.button != PointerEventData.InputButton.Left) return;
            if (button != null && !button.IsInteractable()) return;
            if (Refuse != null && Refuse()) return;
            hold.Begin(Time.unscaledTime, KodeWindow.Pointer);
        }

        // another button's release (a right click during the hold) leaves the left button's repeat running
        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) hold.Release();
        }
        public void OnPointerExit(PointerEventData e) => hold.Release();
        void OnDisable() => hold.Release();

        // idle (nothing held): nothing is read; held but not due yet: only the time
        void Update()
        {
            if (!hold.Held) return;
            float now = Time.unscaledTime;
            if (!hold.Due(now)) return;
            hold.Repeat(now, (button == null || button.IsInteractable()) && (Refuse == null || !Refuse()));
        }
    }

    /// <summary>
    /// Makes a press-and-drag on its object one gesture of <see cref="Slider"/>: one commit. It
    /// begins on the press, taking in the change the press itself made (uGUI's slider moves before this hears the press), and ends on
    /// the release or when hidden.
    /// </summary>
    public class CommitGroupHandle : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>The slider's model, whose drag the press begins and the release ends.</summary>
        public Headless.SliderModel Slider;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || Slider == null) return;
            Slider.EndDrag();
            Slider.BeginDrag();
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) Release();
        }

        void OnDisable() => Release();

        void Release() => Slider?.EndDrag();
    }

    /// <summary>
    /// A retained window plus the bindings that push model changes into it. MechJeb-style widgets
    /// (toggled text box, numeric field, arrow selector, selection grid) are built on KodeUI here,
    /// because KodeUI has none of them. Every widget follows Theme.Current and re-localizes on a
    /// language switch; text starting with '#' is a localization key.
    /// </summary>
    public partial class KodeWindow
    {
        public KodeRootWindow Root;
        readonly List<Action> syncs = new List<Action>();

        static Theme T => Theme.Current ?? SetDefaultTheme();

        /// <summary>The theme now (Theme.Current, KodeKit's default until one is set): the theme of a widget outside a window.</summary>
        internal static Theme ThemeNow => T;

        static Theme SetDefaultTheme()
        {
            Theme.Set(Theme.KodeDefault());
            return Theme.Current;
        }

        /// <summary>Register a per-frame update for a custom widget.</summary>
        public void AddSync(Action sync)
        {
            // a headless window's updates are its description's, in one list with its recorders' (in the order made)
            if (spec != null && spec.Headless) spec.AddSync(sync);
            else syncs.Add(sync);
        }

        /// <summary>Called after the user changes a value through a widget, so the owner can persist it.</summary>
        public Action Edited;

        /// <summary>
        /// The path every widget edit of this window takes (<see cref="Headless.CommitPath"/>): the widget's setter, then
        /// <see cref="Edited"/>, then a commit with its source for the observers (<see cref="AnyCommit"/>, an undo stack, the agent
        /// bridge). Each widget that takes a setter is one target on it.
        /// </summary>
        public Headless.CommitPath Commits { get; }

        // AnyCommit's observers, replaced on each change so one may unsubscribe while being called
        static Action<KodeWindow, Headless.Commit>[] anyCommit = new Action<KodeWindow, Headless.Commit>[0];

        /// <summary>
        /// Every commit of every KodeKit window, with its window: one subscription for an observer of the whole UI. An observer
        /// that throws is logged and the others are still called. It is static: an observer unsubscribes when it goes (in its
        /// OnDestroy), and copies what it keeps, since a kept commit or window keeps the window's controls alive.
        /// </summary>
        public static event Action<KodeWindow, Headless.Commit> AnyCommit
        {
            add
            {
                if (value == null) return;
                var a = new Action<KodeWindow, Headless.Commit>[anyCommit.Length + 1];
                Array.Copy(anyCommit, a, anyCommit.Length);
                a[anyCommit.Length] = value;
                anyCommit = a;
            }
            remove
            {
                int i = Array.LastIndexOf(anyCommit, value);
                if (i < 0) return;
                var a = new Action<KodeWindow, Headless.Commit>[anyCommit.Length - 1];
                Array.Copy(anyCommit, a, i);
                Array.Copy(anyCommit, i + 1, a, i, anyCommit.Length - i - 1);
                anyCommit = a;
            }
        }

        // AnySettled's observers, as AnyCommit's
        static Action<KodeWindow, Headless.Commit>[] anySettled = new Action<KodeWindow, Headless.Commit>[0];

        /// <summary>
        /// Every settled commit of every KodeKit window (<see cref="Headless.CommitPath.Settled"/>), with its window: what an observer of
        /// the whole UI keeps (the agent bridge's change feed). The same rules as <see cref="AnyCommit"/>.
        /// </summary>
        public static event Action<KodeWindow, Headless.Commit> AnySettled
        {
            add
            {
                if (value == null) return;
                var a = new Action<KodeWindow, Headless.Commit>[anySettled.Length + 1];
                Array.Copy(anySettled, a, anySettled.Length);
                a[anySettled.Length] = value;
                anySettled = a;
            }
            remove
            {
                int i = Array.LastIndexOf(anySettled, value);
                if (i < 0) return;
                var a = new Action<KodeWindow, Headless.Commit>[anySettled.Length - 1];
                Array.Copy(anySettled, a, i);
                Array.Copy(anySettled, i + 1, a, i, anySettled.Length - i - 1);
                anySettled = a;
            }
        }

        void ReportAnySettled(Headless.Commit c)
        {
            Action<KodeWindow, Headless.Commit>[] called = anySettled;
            for (int i = 0; i < called.Length; i++)
            {
                try
                {
                    called[i](this, c);
                }
                catch (Exception e)
                {
                    ObserverFailed(c, e);
                }
            }
        }

        static int serials;

        /// <summary>This window's number among the windows made since the game started (1 for the first): an agent's name for it.</summary>
        public int Serial { get; } = ++serials;

        /// <summary>
        /// The window's name in every language, for the agent bridge (its "module", which a step's "within" matches whole,
        /// case-insensitive): a display module's type name ("MechJebModuleManeuverPlannerWindow"), or "CustomInfoWindow:" and a custom
        /// window's saved id. Null: the window has none (it is named by its title or its ref only).
        /// </summary>
        public string ModuleName { get; set; }

        void ReportAnyCommit(Headless.Commit c)
        {
            Action<KodeWindow, Headless.Commit>[] called = anyCommit;
            for (int i = 0; i < called.Length; i++)
            {
                try
                {
                    called[i](this, c);
                }
                catch (Exception e)
                {
                    ObserverFailed(c, e);
                }
            }
        }

        // an observer of a commit threw: the setter has run and the widget goes on, so the failure is only logged
        static void ObserverFailed(Headless.Commit c, Exception e)
        {
            KodeLog.Error($"an observer of the commit {c} threw (the change was made, the other observers still ran):", e);
        }

        /// <summary>A widget's setter as a target on <see cref="Commits"/>. <paramref name="persist"/>: its edits call <see cref="Edited"/>.</summary>
        internal Headless.CommitTarget<T> Target<T>(string kind, Func<T> get, Action<T> set, string label = null, bool persist = true) =>
            Commits.Target(kind, get, set, label, null, persist);

        /// <summary>
        /// Removes the commit targets whose controls are under <paramref name="root"/> (a row about to be destroyed, a list rebuilt in
        /// place): the window's path keeps no closure of a destroyed control, and its undo stack drops their entries.
        /// </summary>
        public void ForgetTargets(Transform root)
        {
            if (root == null) return;
            IReadOnlyList<Headless.CommitTarget> all = Commits.Targets;
            for (int i = all.Count - 1; i >= 0; i--)
                if (all[i].Control is Component c && c != null && c.transform.IsChildOf(root)) Commits.Remove(all[i]);
            ForgetNodes(root);
        }

        /// <summary>The source a widget's own handler reports: <paramref name="own"/>, or the one a host imposes (<see cref="Headless.CommitPath.As"/>).</summary>
        internal static Headless.ChangeSource Source(Headless.ChangeSource own) => Headless.CommitPath.Resolve(own);

        /// <summary>A click's source: Pointer, or the one a host imposes.</summary>
        internal static Headless.ChangeSource Pointer => Headless.CommitPath.Resolve(Headless.ChangeSource.Pointer);

        HashSet<Action> failed; // the syncs that threw, so each is logged once

        // the models made since the last sync that a binder must paint, with the factory that made each (debug builds only)
        List<KeyValuePair<Headless.IPartProps, string>> expected;

        /// <summary>
        /// A debug build's check that a factory's model is painted through a <see cref="Headless.PartBinder"/>: at the next
        /// <see cref="Sync"/>, a model no binder was made for is logged once, naming the factory (Spike 274 reads that line). A
        /// factory whose model's view paints no flag (describe-only) doesn't call it.
        /// </summary>
        [System.Diagnostics.Conditional("DEBUG")]
        internal void ExpectBound(Headless.IPartProps model, string factory)
        {
            if (model == null) return;
            if (expected == null) expected = new List<KeyValuePair<Headless.IPartProps, string>>();
            expected.Add(new KeyValuePair<Headless.IPartProps, string>(model, factory));
        }

        // how many of the window's commit targets were looked at: the model of each widget made on one (most of them) is expected to be
        // painted, with the target's kind as the factory. New targets are added at the end and a removal keeps the order, so the ones
        // looked at are the first checkedTargets; a removed one that was looked at takes one off (CountRemovedTarget)
        int checkedTargets;
        HashSet<Headless.CommitTarget> checkedSet;

        void ExpectTargetsBound()
        {
            IReadOnlyList<Headless.CommitTarget> all = Commits.Targets;
            if (checkedSet == null) checkedSet = new HashSet<Headless.CommitTarget>();
            for (int i = checkedTargets; i < all.Count; i++)
            {
                checkedSet.Add(all[i]);
                if (all[i].Model is Headless.IPartProps m)
                    // a tab panel has no flags of its own: its tabs are its choice's, bound with it
                    ExpectBound(m is Headless.TabPanelModel panel ? panel.Tabs : m, all[i].Kind);
            }
            checkedTargets = all.Count;
        }

        void CountRemovedTarget(Headless.CommitTarget t)
        {
            if (checkedSet != null && checkedSet.Remove(t)) checkedTargets--;
        }

        /// <summary>The prefix of the line <see cref="ExpectBound"/> logs.</summary>
        internal const string UnboundModelLog = "model never bound";

        void CheckBound()
        {
            foreach (KeyValuePair<Headless.IPartProps, string> e in expected)
                if (!Headless.PartBinder.Paints(e.Key))
                    KodeLog.Warning($"{UnboundModelLog}: {e.Value} made a {e.Key.GetType().Name} in window \"{Root.name}\" that no binder paints");
            expected = null;
        }

        /// <summary>
        /// Runs the per-frame updates. One that throws is logged the first time and the others still run, so a broken
        /// readout does not freeze the rest of the window. It is still called every frame: it recovers when its cause
        /// goes (a target that comes back).
        /// </summary>
        public void Sync()
        {
#if DEBUG
            if (Root != null && Commits.Targets.Count != checkedTargets) ExpectTargetsBound();
#endif
            if (expected != null) CheckBound();
            // a headless window: its recorders' and its view's updates (no binder paints its models)
            if (spec != null && spec.Headless) spec.Sync();
            for (int i = 0; i < syncs.Count; i++)
            {
                try
                {
                    syncs[i]();
                }
                catch (Exception e)
                {
                    if (failed == null) failed = new HashSet<Action>();
                    if (!failed.Add(syncs[i])) continue;
                    KodeLog.Error($"an update of window \"{NameForLog}\" threw (logged once, the others still run):", e);
                }
            }
            RenderSync();
        }

        public KodeWindow(RectTransform canvas, string title, float minWidth, Vector2 pos)
        {
            Root = UIKit.CreateUI<KodeRootWindow>(canvas, title);
            Commits = new Headless.CommitPath(title, () => Time.frameCount) { Edited = () => Edited?.Invoke(), Describer = describeTarget, ShowLabel = showLabel };
            Commits.ObserverFailed += ObserverFailed;
#if DEBUG
            Commits.TargetRemoved += CountRemovedTarget;
#endif
            Root.Vertical().ControlChildSize(true, true).ChildForceExpand(false, false);
            Root.PreferredSizeFitter(true, true).Anchor(AnchorPresets.TopLeft).Pivot(PivotPresets.TopLeft);
            Root.Finish();
            // the undo stack first: an AnyCommit observer that reads the history sees the commit recorded
            InitUndo(title);
            Commits.Committed += ReportAnyCommit;
            Commits.Settled += ReportAnySettled;
            Root.gameObject.AddComponent<LayoutElement>().minWidth = minWidth;
            Root.rectTransform.anchoredPosition = new Vector2(pos.x, -pos.y);

            Behaviour = Root.gameObject.AddComponent<WindowBehaviour>();
            Behaviour.Window = this;
            Behaviour.Frame.Label = Loc(title);
            Behaviour.AddRelocalize(Relabel);
            KodeRootWindow root = Root;
            Styled(Root.gameObject, t =>
            {
                t.Window.ApplyImage(root.BackGround);
                root.Padding(t.Padding, t.Padding, 2, t.Padding).Spacing(t.Spacing);
            });

            Layout titleRow = Row(Root);
            TitleRow = titleRow;
            TitleNode = NodeOf(titleRow.gameObject);
            titleRow.gameObject.AddComponent<DragHandle>().Target = Behaviour;
            // the rest of the window drags too (GUI.DragWindow), unless MechJeb's "titlebar only" setting is on
            BodyDrag = Root.gameObject.AddComponent<DragHandle>();
            BodyDrag.Target = Behaviour;
            BodyDrag.Enabled = () => !TitleBarOnly();
            UIText titleText = Label(titleRow, title, true);
            // the title on the left, where the eye starts, and the title-bar buttons as icons
            titleText.tmpText.alignment = TextAlignmentOptions.Left;
            titleText.tmpText.raycastTarget = true; // so the title bar catches drags
            TitleText = titleText;
            Action close = () => (OnClose ?? (() => Root.gameObject.SetActive(false)))();
            CloseButton = IconButton(titleRow, Sprites.Cross, close);
            NameButton(CloseButton, "Close");
            FlatIcon(CloseButton, true);
            // a right-click on the title: the title bar's actions in a menu (its icons' and Close)
            InitTitleMenu(titleRow, close);
            // made on screen: an observer hears it opened (its OnEnable ran before the window was bound to it)
            Behaviour.ReportShown();
        }

        /// <summary>The title label (a window can show something other than its module's name, e.g. the menu's version).</summary>
        public UIText TitleText { get; }

        /// <summary>The font of the window's title, for a text drawn on a picture of the window (null in a headless window).</summary>
        public TMP_FontAsset TitleFont => TitleText != null ? TitleText.tmpText.font : null;

        /// <summary>The title bar's node in <see cref="Spec"/> (its title, Close and the title-bar buttons inside it).</summary>
        public SpecNode TitleNode { get; }

        /// <summary>The title bar's close button.</summary>
        public UIButton CloseButton { get; }

        public WindowBehaviour Behaviour { get; }

        /// <summary>What the close button does; hides the window when null.</summary>
        public Action OnClose;

        /// <summary>The drag handle on the window body (dragging anywhere but a control moves the window).</summary>
        public DragHandle BodyDrag { get; }

        /// <summary>True when only the title bar drags windows (MechJeb's "Use only the titlebar for window dragging").</summary>
        public static Func<bool> TitleBarOnly = () => false;

        /// <summary>The title bar (title text and close button); also the drag handle.</summary>
        public Layout TitleRow { get; }

        /// <summary>
        /// A small flat button in the title bar, before the close button, like the title-bar icons.
        /// </summary>
        public UIButton TitleButton(string text, Action onClick) => TitleButton(text, onClick, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal UIButton TitleButton(string text, Action onClick, SpecNode from)
        {
            UIButton b = from != null ? ButtonFrom(TitleRow, from) : Button(TitleRow, text, onClick);
            FlatIcon(b, false);
            b.transform.SetSiblingIndex(CloseButton.transform.GetSiblingIndex());
            NodeOf(b.gameObject)?.MoveBefore(NodeOf(CloseButton.gameObject)); // the description in the same order
            return b;
        }

        /// <summary>
        /// GUILayout.HorizontalSlider: a flexible-width slider bound to a value. <paramref name="label"/> names it (a '#key' or a text; null:
        /// the label right before it in its row, <see cref="LabelBefore"/>).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Slider Slider(UIObject parent, Func<float> get, Action<float> set, float min = 0, float max = 1, string label = null) =>
            Slider(parent, get, set, min, max, label, Headless.ScaleKind.Linear, out _, null);

        /// <summary>
        /// <see cref="Slider(UIObject, Func{float}, Action{float}, float, float, string)"/> on a <paramref name="scale"/>, with the
        /// model it draws. A <see cref="Headless.ScaleKind.Log"/> scale spaces the values by ratio along the track (min must be above 0).
        /// </summary>
        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal Slider Slider(UIObject parent, Func<float> get, Action<float> set, float min, float max, string label, Headless.ScaleKind scale,
            out Headless.SliderModel model, SpecNode from)
        {
            if (from == null) label = label ?? LabelBefore(parent);
            GameObject go = DefaultControls.CreateSlider(new DefaultControls.Resources());
            go.transform.SetParent(parent.transform, false);
            // DefaultControls builds on layer 0, which UIMainCamera culls (FINDINGS rule 9)
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = parent.gameObject.layer;
            var le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1;
            le.minWidth = 40;
            var slider = NoSelect(go.GetComponent<Slider>());
            // a log scale moves uGUI's slider along the track (0 to 1) and the model maps that to values; a linear one is in values
            bool log = scale == Headless.ScaleKind.Log;
            slider.minValue = log ? 0 : min;
            slider.maxValue = log ? 1 : max;
            // uGUI's navigation would move a selected slider with the arrow keys, which are KSP's camera keys: the slider's keys are its
            // model's, for a host that routes them through a keyboard scope
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            Headless.CommitTarget<float> target = TargetOf(from, "Slider", get, set);
            target.Control = slider;
            // the behaviour: a drag (one commit, with the click on the track that may start it: uGUI's slider moves before the handle
            // hears the press) and an agent's moves both go through the model
            Headless.SliderModel made = from?.Model as Headless.SliderModel
                                        ?? new Headless.SliderModel(get, target.Set, min, max, 0, () => target.BeginGroup(true), target.EndGroup, null, scale);
            model = made;
            target.Model = made;
            LabelTarget(from, target, label);
            Headless.ValueScale along = made.Scale;
            float Position(float v) => log ? along.ToUnit(v) : v;
            slider.SetValueWithoutNotify(Position(made.Shown));
            void Show()
            {
                if (!Mathf.Approximately(slider.value, Position(made.Shown))) slider.SetValueWithoutNotify(Position(made.Shown));
            }
            slider.onValueChanged.AddListener(v =>
            {
                // drawn again after every set: a refused set, or a setter that keeps the old value (the model's Shown doesn't change
                // then, so no ValueChanged), puts back the control uGUI moved
                made.Set(log ? along.FromUnit(v) : v, Pointer);
                Show();
            });
            made.Value.ValueChanged += _ => Show();
            go.AddComponent<CommitGroupHandle>().Slider = made;
            // thin track with a round handle: DefaultControls' 10 px bar and 20 px square handle are too heavy
            Image[] images = go.GetComponentsInChildren<Image>(true);
            foreach (Image img in images)
            {
                var rt = img.rectTransform;
                switch (img.gameObject.name)
                {
                    case "Background":
                        rt.anchorMin = new Vector2(0, 0.5f);
                        rt.anchorMax = new Vector2(1, 0.5f);
                        rt.sizeDelta = new Vector2(0, 3);
                        break;
                    case "Fill":
                        rt.parent.GetComponent<RectTransform>().anchorMin = new Vector2(0, 0.5f);
                        rt.parent.GetComponent<RectTransform>().anchorMax = new Vector2(1, 0.5f);
                        rt.parent.GetComponent<RectTransform>().sizeDelta = new Vector2(-12, 3);
                        rt.sizeDelta = new Vector2(6, 0);
                        break;
                    case "Handle":
                        img.sprite = Sprites.Circle;
                        break;
                }
                if (img.gameObject.name != "Handle") img.sprite = null;
            }
            Styled(go, th =>
            {
                le.preferredHeight = th.FontSize;
                foreach (Image img in images)
                {
                    if (img.gameObject.name == "Handle")
                    {
                        img.rectTransform.sizeDelta = new Vector2(th.FontSize - 2, 0);
                        img.rectTransform.parent.GetComponent<RectTransform>().sizeDelta = new Vector2(-(th.FontSize - 2), 0);
                    }
                    else img.color = img.gameObject.name == "Fill" ? th.Good * 0.8f : new Color(1, 1, 1, 0.25f);
                }
            });
            // the handle takes the skin's range thumb colours (hover and press tints), painted from the slider's root: the whole slider
            // takes the pointer, and a part on the handle would take the press from the slider. The root's part also fades the whole
            // slider while it is disabled
            Image handleImage = slider.handleRect.GetComponent<Image>();
            StyledPart sliderPart = StyledPart.Add(go, Headless.StyleParts.Slider, handleImage, slider);
            // the model's flags on that part; its disabled look comes from the slider (a CanvasGroup above it), so no control is bound
            new Headless.PartBinder(made).Bind(0, 0, sliderPart, (Selectable)null);
            syncs.Add(() => made.Sync());
            Recorded(from, parent, go, target.Kind, made, Headless.StyleParts.Slider, target: target);
            return slider;
        }

        // ---- panels and lists ----

        /// <summary>A vertical group that fills the width (GUILayout.BeginVertical): rows stacked, each as wide as the panel.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static Layout Panel(UIObject parent) => Panel(parent, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static Layout Panel(UIObject parent, SpecNode from)
        {
            Layout l = parent.Add<Layout>("Panel");
            l.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false);
            l.FlexibleLayout(true, false);
            l.Finish();
            RecordedIn(from, parent, l.gameObject, SpecKinds.Panel);
            return l;
        }

        // the viewport's room on the right for a scroll list's scrollbar
        const float ScrollBarRoom = 12;

        /// <summary>
        /// A vertical scroll list of a fixed height (GUILayout.BeginScrollView) on the dark list backdrop, with a scrollbar
        /// shown when needed. Rows go in <paramref name="content"/>; text changes inside relayout only the list.
        /// With <paramref name="fitWidth"/>, the list asks for its rows' preferred width (and the scrollbar's room) as its own
        /// width at each layout of its window, so a row's text widens the window instead of running under the next cell. Without
        /// it, the list takes what width the window gives. Give the rows a width that doesn't change with what is shown, or the
        /// window follows it.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static ScrollView ScrollList(UIObject parent, float height, out Layout content, int spacing = 0, bool fitWidth = false)
        {
            ScrollView sv = BuildScroll(parent, height, out content, spacing, fitWidth);
            RecordIn(parent, sv.gameObject, SpecKinds.Scroll);
            return sv;
        }

        // a scroll list's object; nothing recorded
        internal static ScrollView BuildScroll(UIObject parent, float height, out Layout content, int spacing, bool fitWidth)
        {
            ScrollView sv = parent.Add<ScrollView>("Scroll");
            sv.PreferredHeight(height);
            sv.FlexibleLayout(true, false);
            sv.Horizontal(false);
            sv.Vertical(true);

            sv.BackgroundColor(ListBackground);
            ScrollRect sr = sv.ScrollRect;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = false;

            content = sv.Content;
            content.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(spacing);
            content.PreferredSizeFitter(true, false);
            RectTransform c = content.rectTransform;
            c.anchorMin = new Vector2(0, 1);
            c.anchorMax = new Vector2(1, 1);
            c.pivot = new Vector2(0.5f, 1);
            c.sizeDelta = Vector2.zero;
            c.anchoredPosition = Vector2.zero;

            // the viewport (which masks the rows) leaves room for the scrollbar on the right
            sv.Viewport.rectTransform.offsetMin = Vector2.zero;
            sv.Viewport.rectTransform.offsetMax = new Vector2(-ScrollBarRoom, 0);
            if (fitWidth)
            {
                ScrollFitWidth fit = sv.gameObject.AddComponent<ScrollFitWidth>();
                fit.Content = c;
                fit.Inset = ScrollBarRoom;
            }

            UIScrollbar bar = sv.Add<UIScrollbar>("Bar");
            bar.Direction(Scrollbar.Direction.BottomToTop);
            RectTransform br = bar.rectTransform;
            br.anchorMin = new Vector2(1, 0);
            br.anchorMax = new Vector2(1, 1);
            br.pivot = new Vector2(1, 1);
            br.sizeDelta = new Vector2(10, 0);
            br.anchoredPosition = Vector2.zero;
            sv.VerticalScrollbar = bar;
            NoSelect(bar.GetComponent<Scrollbar>());
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            Image barImage = bar.GetComponent<Image>();
            Image handleImage = bar.scrollbar.handleRect.GetComponent<Image>();
            Styled(bar.gameObject, th =>
            {
                barImage.color = new Color(0, 0, 0, 0.35f);
                handleImage.color = new Color(th.Text.r, th.Text.g, th.Text.b, 0.6f);
            });
            ScrollAreaView.Attach(sv); // the model of the scroll area; its wheel step is the ScrollRect's sensitivity
            return sv;
        }

        // ---- lists ----

        /// <summary>A dark backdrop for a vertical list of rows (ListRow), like IMGUI's scroll views.</summary>
        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static Layout ListBox(UIObject parent, SpecNode from)
        {
            LayoutPanel box = parent.Add<LayoutPanel>("List");
            box.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(0).Padding(0);
            box.FlexibleLayout(true, false);
            box.Finish();
            box.BackGround.sprite = null;
            box.BackGround.color = ListBackground;
            box.BackGround.enabled = true;
            RecordedIn(from, parent, box.gameObject, SpecKinds.Column);
            return box;
        }

        public static Color ListBackground = new Color(0.07f, 0.08f, 0.09f, 0.85f);

        /// <summary>
        /// A flat, left-aligned clickable row for lists (item pickers, help topics): no button frame, a hover highlight
        /// and a hairline separator. SetSelected marks the selected row (yellow text and a bar on the left).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIButton ListRow(UIObject parent, string text, Action onClick) => ListRow(parent, text, onClick, out _, null);

        /// <summary>What a list row with no text is called: "Empty row".</summary>
        internal const string EmptyRowLabelKey = KodeKitHost.LocPrefix + "Label_EmptyRow";

        /// <summary>A <see cref="ListRow(UIObject, string, Action)"/> and its <see cref="Headless.ButtonModel"/> (its click, its selected state).</summary>
        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static UIButton ListRow(UIObject parent, string text, Action onClick, out Headless.ButtonModel model, SpecNode from)
        {
            UIButton b = parent.Add<UIButton>("ListRow");
            Button button = null;
            TMP_Text label = null;
            // named by its text; a row with none yet (a virtual list's row not bound to an entry) is "Empty row"
            Func<bool> on = () => button != null && button.IsInteractable();
            Func<string> shown = () => label != null && !string.IsNullOrEmpty(label.text) ? label.text : ShownLabel(EmptyRowLabelKey);
            Headless.ButtonModel m = model = from?.Model as Headless.ButtonModel ?? new Headless.ButtonModel(onClick, on, shown);
            m.Style = Headless.StyleParts.ListRow;
            // a node's model is off while its node is, and called what its node shows: both follow the row's object
            from?.ReadsShownText(shown).EnableWhen(on);
            m.Pressed += s => ReportPress(b, s);
            b.Text("").OnClick(() => m.Activate(Pointer));
            b.gameObject.AddComponent<ButtonPart>().Model = m;
            b.FlexibleLayout(true, false);
            b.Finish();
            Pad(b.Content, ThemeOf(b.gameObject).Metrics.ListRowPadding);
            // the text fills the row, less its padding
            b.ChildText.FlexibleLayout(true, true);
            b.Content.ChildAlignment(TextAnchor.MiddleLeft);
            label = b.GetComponentInChildren<TMP_Text>();
            label.alignment = TextAlignmentOptions.Left;
            SetText(label, text);
            NameButtonByKey(b, text);
            button = NoSelect(b.GetComponent<Button>());
            var img = b.GetComponent<Image>();

            // separator and selection bar: drawn over the row, outside its layout
            Image line = Overlay(b, "Separator", new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1));
            Image bar = Overlay(b, "SelectBar", new Vector2(0, 0), new Vector2(0, 1), new Vector2(3, 0));
            bar.color = new Color(0.95f, 0.82f, 0.35f);
            bar.gameObject.SetActive(false);

            Styled(b.gameObject, th =>
            {
                th.ApplyText(label);
                line.color = new Color(1, 1, 1, 0.07f);
            });
            // a wash under the pointer; the selected row's text in its bar's colour (On)
            StyledPart part = StyledPart.Add(b.gameObject, Headless.StyleParts.ListRow, img, button, new[] { label });
            // the selected state is the model's: the bar follows it, and the row's On comes from its part props
            m.SelectedChanged += on => bar.gameObject.SetActive(on);
            new Headless.PartBinder(m, Headless.StyleFlags.On).Bind(0, 0, part);
            RecordedIn(from, parent, b.gameObject, SpecKinds.Button, m, Headless.StyleParts.ListRow, text);
            return b;
        }

        /// <summary>Mark a ListRow as selected or not (its <see cref="Headless.ButtonModel.SetSelected"/>); nothing changes when it is in that state.</summary>
        public static void SetSelected(UIButton row, bool selected)
        {
            ButtonPart part = row.GetComponent<ButtonPart>();
            if (part != null) part.Model.SetSelected(selected);
        }

        /// <summary>A flat clickable column header (stage stats): dim text that brightens on hover, no button frame.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIButton HeaderButton(UIObject parent, string text, Action onClick) => HeaderButton(parent, text, onClick, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static UIButton HeaderButton(UIObject parent, string text, Action onClick, SpecNode from)
        {
            UIButton b = ListRow(parent, text, onClick, out _, from);
            b.FlexibleLayout(false, false);
            b.Content.Padding(2, 2, 1, 1);
            b.Content.ChildAlignment(TextAnchor.MiddleRight);
            TMP_Text label = b.GetComponentInChildren<TMP_Text>();
            label.alignment = TextAlignmentOptions.Right;
            b.GetComponent<StyledPart>().Part = Headless.StyleParts.HeaderButton;
            PartIn(parent, b.gameObject, Headless.StyleParts.HeaderButton);
            Styled(b.gameObject, th =>
            {
                b.transform.Find("Separator").GetComponent<Image>().color = new Color(1, 1, 1, 0.25f);
                // one line of the main font plus the padding, whatever the text: Δ and Σ come from a fallback font with a
                // taller line, and headers sit side by side
                b.LayoutElement.preferredHeight = TextMeasure.Measure("0", th).y + 2;
            });
            return b;
        }

        static Image Overlay(UIObject parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent.transform, false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0, 0);
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            return img;
        }

        // the folding sections by window and title for the session: a section folded or opened keeps that, the others their default
        static readonly Headless.Disclosure<string> sectionState = new Headless.Disclosure<string>(remembersClosed: true);

        // a folded section's content is filled while active (TMP needs an active parent, FINDINGS rule 4) and folded in
        // the window's first sync, which runs before the window is first drawn
        void FoldInFirstSync(Layout content, Headless.FoldModel fold, Action folded)
        {
            bool done = false;
            syncs.Add(() =>
            {
                if (done) return;
                done = true;
                content.gameObject.SetActive(fold.IsOpen);
                folded?.Invoke();
            });
        }

        // builds now if the panel is on screen, else in the first sync where it is (TMP needs active parents to set up,
        // FINDINGS rule 4): a lazy panel inside a folded section waits for the section too. Its fields are named in its own scope,
        // numbered now, so they have the same names in a rebuilt window whichever panel is shown first (focus recovery)
        void BuildWhenShown(Layout panel, Action<Layout> build)
        {
            string scope = NextPanelScope();
            var lazy = new Headless.LazyBuild();
            if (lazy.Take(panel.gameObject.activeInHierarchy))
            {
                BuildInScope(scope, build, panel);
                return;
            }
            syncs.Add(() =>
            {
                if (lazy.Built || !lazy.Take(panel.gameObject.activeInHierarchy)) return;
                BuildInScope(scope, build, panel);
                AnyContentsChanged?.Invoke(this);
            });
        }

        /// <summary>
        /// A window's widgets changed after its build: a lazy panel or section built the first time it is shown, or a button named
        /// again (<see cref="NameButton(GameObject, string)"/>). For a reader that keeps a window's list of widgets (the agent bridge).
        /// </summary>
        public static event Action<KodeWindow> AnyContentsChanged;

        /// <summary>A static text that wraps to the window width (help texts, long descriptions).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIText Paragraph(UIObject parent, string text) => Paragraph(parent, text, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static UIText Paragraph(UIObject parent, string text, SpecNode from)
        {
            UIText t = WrapToWidth(BuildLabel(parent, text, true));
            TMP_Text shownText = t.tmpText;
            RecordedIn(from, parent, t.gameObject, SpecKinds.Paragraph, text: text)?.ReadsValue(() => shownText != null ? shownText.text : null);
            return t;
        }

        /// <summary>A label wraps in the width its parent gives it: its text no longer widens the window, which it would on one line.</summary>
        public static UIText WrapToWidth(UIText t)
        {
            t.tmpText.enableWordWrapping = true;
            var le = t.GetComponent<LayoutElement>() ?? t.gameObject.AddComponent<LayoutElement>();
            le.minWidth = 0;
            le.preferredWidth = 0;
            le.flexibleWidth = 1;
            return t;
        }

        // ---- theme and localization plumbing ----

        /// <summary>Apply a theme-dependent look now and again on every theme change (via the owning window).</summary>
        public static void Styled(GameObject go, Action<Theme> apply)
        {
            WindowBehaviour wb = go.GetComponentInParent<WindowBehaviour>();
            apply(wb != null ? wb.Theme ?? T : T);
            // a destroyed object's closure stays on the window's list: it is skipped, not run into a destroyed component
            wb?.AddRestyle(() =>
            {
                if (go == null) return;
                apply(wb.Theme ?? T);
            });
        }

        /// <summary>Sets a layout's padding from a theme's metric token (<see cref="Headless.ThemeMetrics"/>).</summary>
        public static Layout Pad(Layout l, Headless.Insets p) => l.Padding(p.Left, p.Right, p.Top, p.Bottom);

        /// <summary>Text, or the localized string when it is a '#key'.</summary>
        public static string Loc(string text) => KeepLastLine(text != null && text.Length > 1 && text[0] == '#' ? Localizer.Format(text) : text);

        // TMP's preferred height ignores a trailing empty line, IMGUI shows it ("\nRestore factory default settings\n" is
        // a 3-line button): a space after the last newline keeps the line
        static string KeepLastLine(string s) => s != null && s.Length > 0 && s[s.Length - 1] == '\n' ? s + " " : s;

        /// <summary>
        /// Tooltip text for a localization key (null: none). Every label, toggle and button whose text is a '#key'
        /// gets that tooltip automatically, so tooltips can be added for a whole UI from one table.
        /// </summary>
        public static Func<string, string> TooltipFor;

        /// <summary>Set a text from a literal or a '#key'; keys are re-applied on a language switch.</summary>
        public static void SetText(TMP_Text t, string textOrKey)
        {
            t.text = Loc(textOrKey);
            if (textOrKey == null || textOrKey.Length < 2 || textOrKey[0] != '#') return;
            if (TooltipFor?.Invoke(textOrKey) != null && t.GetComponent<TooltipTrigger>() == null)
            {
                t.raycastTarget = true;
                // looked up when shown, so it follows a language switch like the label
                Tooltips.Add(t.gameObject, () => TooltipFor?.Invoke(textOrKey));
            }
            WindowBehaviour wb = t.GetComponentInParent<WindowBehaviour>();
            if (wb == null) return;
            wb.AddRelocalize(() => t.text = Loc(textOrKey));
            wb.TextKeys[t] = textOrKey;
            wb.Window?.KeyIn(t, textOrKey);
        }

        // ---- layout ----

        [Obsolete("use the IPart overload; see USING Changes")]
        public static Layout Row(UIObject parent)
        {
            Layout row = BuildRow(parent);
            RecordIn(parent, row.gameObject, SpecKinds.Row);
            return row;
        }

        // a row's object; nothing recorded
        internal static Layout BuildRow(UIObject parent)
        {
            Layout row = parent.Add<Layout>("Row");
            row.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(4).ChildAlignment(TextAnchor.MiddleLeft);
            row.FlexibleLayout(true, false);
            row.Finish();
            return row;
        }

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static LayoutPanel Box(UIObject parent, SpecNode from)
        {
            LayoutPanel box = parent.Add<LayoutPanel>("Box");
            box.Vertical().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(2).Padding(4);
            box.FlexibleLayout(true, false);
            box.Finish();
            Styled(box.gameObject, t => t.Box.ApplyImage(box.BackGround));
            RecordedIn(from, parent, box.gameObject, SpecKinds.Box);
            return box;
        }

        [Obsolete("use the IPart overload; see USING Changes")]
        public static void FlexibleSpace(UIObject parent) => FlexibleSpace(parent, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static GameObject FlexibleSpace(UIObject parent, SpecNode from)
        {
            UIEmpty e = parent.Add<UIEmpty>();
            e.FlexibleLayout(true, false).Finish();
            RecordedIn(from, parent, e.gameObject, SpecKinds.Space);
            return e.gameObject;
        }

        [Obsolete("use the IPart overload; see USING Changes")]
        public static void Space(UIObject parent, float w) => Space(parent, w, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static GameObject Space(UIObject parent, float w, SpecNode from)
        {
            UIEmpty e = parent.Add<UIEmpty>();
            e.PreferredWidth(w).Finish();
            RecordedIn(from, parent, e.gameObject, SpecKinds.Space);
            return e.gameObject;
        }

        // ---- widgets ----

        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIText Label(UIObject parent, string text, bool flexible = false)
        {
            UIText t = BuildLabel(parent, text, flexible);
            ShowsItsText(RecordIn(parent, t.gameObject, SpecKinds.Label, text: text), t.tmpText);
            return t;
        }

        // a text's node reads its value from the text as shown now (a view may set it as it runs)
        internal static void ShowsItsText(SpecNode n, TMP_Text shown) => n?.ReadsValue(() => shown != null ? shown.text : null);

        // a label's object; nothing recorded
        internal static UIText BuildLabel(UIObject parent, string text, bool flexible)
        {
            UIText t = parent.Add<UIText>();
            if (flexible) t.FlexibleLayout(true, false);
            t.Finish();
            t.tmpText.enableWordWrapping = false;
            t.tmpText.alignment = TextAlignmentOptions.Left; // middle-left: rows are taller than the text, keep it centred like IMGUI
            SetText(t.tmpText, text);
            var lineLe = t.gameObject.GetComponent<LayoutElement>() ?? t.gameObject.AddComponent<LayoutElement>();
            Styled(t.gameObject, th =>
            {
                th.ApplyText(t.tmpText);
                lineLe.minHeight = th.LineHeight; // IMGUI pads labels to a fixed row height
            });
            return t;
        }

        /// <summary>
        /// A layout cell of fixed height (and fixed or flexible width) whose child text does not drive layout.
        /// Size it from a template string as wide as the widest expected value; it re-sizes on theme change.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIText LiveLabel(UIObject parent, string template, bool flexible) => IsolatedLabel(parent, template, flexible);

        const string LiveCellName = "LiveCell";

        /// <summary>The object that holds a label's place in its row: the fixed-size cell of a live or bound label, else the label.</summary>
        public static GameObject CellOf(UIText t)
        {
            Transform p = t.transform.parent;
            return p != null && p.name == LiveCellName ? p.gameObject : t.gameObject;
        }

        /// <summary>The row of a toggle made by Toggle, CheckBox or SwitchRow: its box or switch and its label.</summary>
        public static GameObject RowOf(Toggle t) => t.transform.parent.gameObject;

        static UIText IsolatedLabel(UIObject parent, string text, bool flexible, SpecNode from = null)
        {
            UIText t = BuildLiveLabel(parent, text, flexible);
            // a read-out: its value is what the cell shows now; its width comes from the template
            SpecNode n = RecordedIn(from, parent, CellOf(t), SpecKinds.Readout);
            if (n != null)
            {
                n.Template = text;
                ShowsItsText(n, t.tmpText);
            }
            return t;
        }

        // a read-out's cell and its text; nothing recorded
        internal static UIText BuildLiveLabel(UIObject parent, string text, bool flexible)
        {
            UIEmpty cell = parent.Add<UIEmpty>(LiveCellName);
            UIText t = cell.Add<UIText>();
            t.Text(text).Anchor(AnchorPresets.StretchAll);
            t.Finish();
            t.tmpText.enableWordWrapping = false;
            t.tmpText.alignment = TextAlignmentOptions.Left; // middle-left
            t.tmpText.overflowMode = TextOverflowModes.Ellipsis;
            t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;

            var le = cell.gameObject.AddComponent<LayoutElement>();
            if (flexible) le.flexibleWidth = 1;
            cell.Finish();
            Styled(cell.gameObject, th =>
            {
                th.ApplyText(t.tmpText);
                // measure the template on a copy of the settings, not on the live text (KSP's TMP overwrites the buffer)
                Vector2 size = TextMeasure.Measure(text, th);
                le.preferredHeight = Mathf.Max(size.y, th.LineHeight);
                if (!flexible) le.preferredWidth = size.x + 24;
            });
            return t;
        }

        /// <summary>
        /// A label that changes, in a cell sized from <paramref name="template"/> (the longest text it shows), so the text
        /// never drives the layout. The getter is called every frame: return cached strings.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public UIText BoundLabel(UIObject parent, string template, Func<string> value, bool flexible = false) =>
            BoundLabel(parent, template, value, flexible, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal UIText BoundLabel(UIObject parent, string template, Func<string> value, bool flexible, SpecNode from)
        {
            UIText t = IsolatedLabel(parent, template, flexible, from);
            string last = value();
            t.Text(last);
            syncs.Add(() =>
            {
                string s = value();
                if (s == last) return;
                last = s;
                t.Text(s);
            });
            return t;
        }

        [Obsolete("use the IPart overload; see USING Changes")]
        public UIText BoundLabel(UIObject parent, Func<string> value, bool flexible = false) => BoundLabel(parent, value, flexible, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal UIText BoundLabel(UIObject parent, Func<string> value, bool flexible, SpecNode from)
        {
            // a fixed-size box with no layout group: a text change stops LayoutRebuilder.MarkLayoutForRebuild at the
            // label instead of rebuilding the whole window
            UIText t = IsolatedLabel(parent, value(), flexible, from);
            string last = t.tmpText.text;
            syncs.Add(() =>
            {
                string s = value();
                if (s == last) return;
                last = s;
                t.Text(s);
            });
            return t;
        }

        /// <summary>
        /// Let a flexible BoundLabel wrap onto more lines when its text is wider than its cell, as IMGUI's labels do (an
        /// autopilot's status), instead of ending in an ellipsis. The cell grows in height. The text is measured at the
        /// cell's width only when the text or the width changes, and the layout is touched only when the line count does,
        /// so a value that keeps its lines costs no layout. For string texts (BoundLabel), not CharText ones.
        /// </summary>
        public UIText Wrap(UIText t)
        {
            GameObject cell = CellOf(t);
            var le = cell.GetComponent<LayoutElement>() ?? cell.AddComponent<LayoutElement>();
            var rt = (RectTransform)cell.transform;
            t.tmpText.enableWordWrapping = true;
            t.tmpText.overflowMode = TextOverflowModes.Overflow;
            string measured = null;
            float measuredWidth = -1;
            // a theme change sizes the cell from its first text again: measure again
            Behaviour.AddRestyle(() => measured = null);
            syncs.Add(() =>
            {
                float width = rt.rect.width;
                string s = t.tmpText.text;
                if (width <= 0 || s == measured && width == measuredWidth) return;
                measured = s;
                measuredWidth = width;
                Theme th = ThemeOf(cell);
                float height = Mathf.Max(TextMeasure.Measure(s ?? "", th, width).y, th.LineHeight);
                if (Mathf.Abs(height - le.preferredHeight) > 0.5f) le.preferredHeight = height;
            });
            return t;
        }

        /// <summary>
        /// Keeps uGUI's selection off a widget: a click doesn't select it (uGUI selects on pointer down only when the
        /// navigation mode isn't None), so a later Enter or Space (uGUI's Submit) doesn't click it again and the arrows
        /// don't move it. Every KodeKit button, toggle, switch, slider and scrollbar takes this; only text fields take
        /// uGUI's selection, and KodeKit's keyboard handling goes through its own scopes. A click on one of these still
        /// takes the selection off a focused field (the input module deselects whatever the press isn't on).
        /// </summary>
        public static T NoSelect<T>(T s) where T : Selectable
        {
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            return s;
        }

        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIButton Button(UIObject parent, string text, Action onClick, bool flexible = false) =>
            Button(parent, text, onClick, flexible, out _);

        /// <summary>A <see cref="Button(UIObject, string, Action, bool)"/> and its <see cref="Headless.ButtonModel"/> (its click and its part).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIButton Button(UIObject parent, string text, Action onClick, bool flexible, out Headless.ButtonModel model)
        {
            Button button = null;
            TMP_Text label = null;
            Headless.ButtonModel m = model = new Headless.ButtonModel(onClick, () => button != null && button.IsInteractable(), () => label != null ? label.text : null);
            UIButton made = BuildButton(parent, text, flexible, m);
            button = made.GetComponent<Button>();
            label = made.GetComponentInChildren<TMP_Text>();
            RecordIn(parent, made.gameObject, SpecKinds.Button, m, Headless.StyleParts.Button, text);
            return made;
        }

        // a button drawn from its node: pressed through the node's model, off while its object is, called what it shows now (a view may
        // set the text on the object as it runs), painted as the role its style part names
        internal static UIButton ButtonFrom(UIObject parent, SpecNode n)
        {
            UIButton made = BuildButton(parent, n.Text ?? "", n.Grow, (Headless.ButtonModel)n.Model);
            Button button = made.GetComponent<Button>();
            n.EnableWhen(() => button != null && button.IsInteractable());
            TMP_Text label = made.GetComponentInChildren<TMP_Text>();
            n.ReadsShownText(() => label != null ? label.text : null);
            PaintRole(made, n.Part);
            WindowOf(parent)?.Bind(n, made.gameObject);
            return made;
        }

        // a button's objects, pressed through m; nothing recorded
        internal static UIButton BuildButton(UIObject parent, string text, bool flexible, Headless.ButtonModel m)
        {
            UIButton b = parent.Add<UIButton>();
            Button button;
            TMP_Text label;
            // the report and the action of a click are the model's: report, action, then the flash (added to onClick below)
            m.Pressed += s => ReportPress(b, s);
            b.Text("").OnClick(() => m.Activate(Pointer));
            if (flexible) b.FlexibleLayout(true, false);
            b.Finish();
            Pad(b.Content, ThemeOf(b.gameObject).Metrics.ButtonPadding);
            // the text at its preferred width, so an icon stays beside it: a wide button centres the two
            b.Content.ChildAlignment(TextAnchor.MiddleCenter);
            label = b.GetComponentInChildren<TMP_Text>();
            label.alignment = TextAlignmentOptions.Center; // like GUILayout.Button
            SetText(label, text);
            NameButtonByKey(b, text);
            button = NoSelect(b.GetComponent<Button>());
            var img = b.GetComponent<Image>();
            ClickFlash.Add(button, img);
            var buttonLe = b.gameObject.GetComponent<LayoutElement>() ?? b.gameObject.AddComponent<LayoutElement>();
            Styled(b.gameObject, th =>
            {
                th.Button.ApplySelectable(button, img);
                th.ApplyText(label, th.Button.TextColor);
                buttonLe.minHeight = th.LineHeight;
            });
            // its look is the theme's (above); the skin's "button" rules fade it whole while it is disabled. Registered after the
            // theme's restyle: a role (Role, BindRole) makes this same part whole, which must repaint after the theme's look
            StyledPart.Fade(b.gameObject, Headless.StyleParts.Button, button);
            return b;
        }

        /// <summary>
        /// Names a button for the agent bridge: its id is <paramref name="name"/> (a '#key', or a text that is the same in every
        /// language) in its window's build scope (<see cref="Headless.CommitPath.NameScope"/>), numbered when the window has another
        /// button of the name (<see cref="Headless.ControlMatch.ButtonIds"/>). The button factories name a button whose text is a
        /// '#key' by it; a view names the others (an icon button). Stored once, on the button; read only when the bridge lists the window.
        /// </summary>
        public static void NameButton(UIButton b, string name)
        {
            if (b == null || string.IsNullOrEmpty(name)) return;
            Rename(b.gameObject, ScopeOf(b.transform) + name);
        }

        internal static void Rename(GameObject go, string name)
        {
            ButtonName n = go.GetComponent<ButtonName>();
            if (n != null && n.Name == name) return;
            if (n == null) n = go.AddComponent<ButtonName>();
            n.Name = name;
            SpecNode node = NodeIn(go);
            if (node != null) node.Name = name;
            // named again after the build (a pooled row showing another item): its window's ids changed
            if (AnyContentsChanged != null && go.GetComponentInParent<WindowBehaviour>() is WindowBehaviour wb && wb.Window != null) AnyContentsChanged(wb.Window);
        }

        /// <summary><see cref="NameButton(UIButton, string)"/> for a button that is no <c>UIButton</c> (a check box, a ×); a name given again replaces it.</summary>
        public static void NameButton(GameObject go, string name)
        {
            if (go == null || string.IsNullOrEmpty(name)) return;
            Rename(go, ScopeOf(go.transform) + name);
        }

        static void NameButtonByKey(UIButton b, string textOrKey)
        {
            if (textOrKey != null && textOrKey.Length > 1 && textOrKey[0] == '#') NameButton(b, textOrKey);
        }

        // the build scope of the window being built under t (a lazy panel's "p3/"); "" outside a window. Walks up with GetComponent,
        // which also finds an inactive window's behaviour (GetComponentInParent doesn't)
        static string ScopeOf(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                WindowBehaviour wb = t.GetComponent<WindowBehaviour>();
                if (wb != null) return wb.Window != null ? wb.Window.Commits.NameScope ?? "" : "";
            }
            return "";
        }

        /// <summary>A button showing only a sprite (e.g. <see cref="Sprites.Arrow"/>), sized like a one-character button.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIButton IconButton(UIObject parent, Sprite icon, Action onClick) => IconButton(parent, icon, onClick, null);

        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static UIButton IconButton(UIObject parent, Sprite icon, Action onClick, SpecNode from)
        {
            UIButton b = from != null ? ButtonFrom(parent, from) : Button(parent, "", onClick);
            b.GetComponentInChildren<TMP_Text>().gameObject.SetActive(false);
            AddIcon(b, icon, false);
            return b;
        }

        /// <summary>
        /// A sprite inside a button, before or after its label, tinted with the button's text colour and as high as a
        /// capital letter (themes re-apply both).
        /// </summary>
        public static Image AddIcon(UIButton b, Sprite icon, bool before)
        {
            var go = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = b.gameObject.layer };
            go.transform.SetParent(b.Content.transform, false);
            if (before) go.transform.SetSiblingIndex(0);
            var img = go.GetComponent<Image>();
            img.sprite = icon;
            img.raycastTarget = false;
            img.preserveAspect = true;
            var le = go.GetComponent<LayoutElement>();
            Styled(go, th =>
            {
                float size = Mathf.Round(th.FontSize * 0.8f);
                le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = size;
                img.color = th.Button.TextColor;
            });
            return img;
        }

        /// <summary>
        /// IMGUI's big state buttons: a GUIStyle with padding 8 on every side (SmartASS, SmartRcs, Translatron), so the
        /// button is the text's height plus 16.
        /// </summary>
        public static UIButton Padded(UIButton b, int padding = 8)
        {
            b.Content.Padding(padding, padding, padding, padding);
            return b;
        }

        /// <summary>The row's children take the height of the tallest one (GUILayout.ExpandHeight in a horizontal group).</summary>
        public static Layout EqualHeights(Layout row)
        {
            row.ChildForceExpand(false, true);
            return row;
        }

        [Obsolete("use the IPart overload; see USING Changes")]
        public static UIButton RepeatButton(UIObject parent, string text, Action action) => RepeatButton(parent, text, action, out _, null);

        /// <summary>A <see cref="RepeatButton(UIObject, string, Action)"/> and its model: its <see cref="Headless.ButtonModel.Hold"/> is the hold-repeat, its part Pressed while held.</summary>
        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal static UIButton RepeatButton(UIObject parent, string text, Action action, out Headless.ButtonModel model, SpecNode from)
        {
            UIButton b;
            if (from != null)
            {
                b = ButtonFrom(parent, from);
                model = (Headless.ButtonModel)from.Model;
            }
            else b = Button(parent, text, () => { }, false, out model);
            RepeatTrigger trigger = b.gameObject.AddComponent<RepeatTrigger>();
            trigger.Action = action;
            // a pending button refuses the pointer's hold as the model refuses a press (ButtonModel.Pending)
            Headless.ButtonModel m = model;
            trigger.Refuse = () => m.IsPending;
            // the hold its recorder gave the model is the one the pointer runs
            if (model.Hold != null) trigger.Use(model.Hold);
            else model.AttachHold(trigger.Hold);
            return b;
        }

        /// <summary>A state shown by a text colour (Theme.ToneColor): Normal, green, yellow, red, dimmed, or orange (Caution).</summary>
        public enum Tone
        {
            Normal = (int)Headless.StatusTone.Normal,
            Good = (int)Headless.StatusTone.Good,
            Warn = (int)Headless.StatusTone.Warn,
            Bad = (int)Headless.StatusTone.Bad,
            Dim = (int)Headless.StatusTone.Dim,
            Caution = (int)Headless.StatusTone.Caution
        }

        /// <summary>A toggle whose label colour follows a state (MechJeb's Green/Yellow/RedToggle styles).</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Toggle Toggle(UIObject parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            ToneLabel(Toggle(parent, text, get, set), tone);

        // a toggle, a switch row or a check box drawn from its node, its label in a tone or green while a state holds
        internal Toggle ToggleFrom(UIObject parent, SpecNode from, string text, Func<bool> get, Action<bool> set, Func<Tone> tone, Func<bool> green,
            bool checkBox, string name, bool select)
        {
            Toggle t = checkBox ? CheckBox(parent, text, get, set, green, name, select, from) : SwitchToggle(parent, text, get, set, green, from);
            return tone != null ? ToneLabel(t, tone) : t;
        }

        /// <summary>A checkbox whose label colour follows a state.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Toggle CheckBox(UIObject parent, string text, Func<bool> get, Action<bool> set, Func<Tone> tone) =>
            ToneLabel(CheckBox(parent, text, get, set), tone);

        Toggle ToneLabel(Toggle toggle, Func<Tone> tone)
        {
            ToneText(LabelOf(toggle), tone);
            return toggle;
        }

        /// <summary>The label of a toggle made by Toggle, CheckBox or SwitchToggle (the text that flips it).</summary>
        public static TMP_Text LabelOf(Toggle toggle) => toggle.transform.parent.GetComponentInChildren<ToggleLabelClick>().GetComponent<TMP_Text>();

        /// <summary>A switch and its label. The label flips it too.</summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Toggle Toggle(UIObject parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null) =>
            SwitchToggle(parent, text, get, set, green);

        /// <summary>A checkbox and its label (the menu's window list keeps checkboxes; <see cref="Toggle(UIObject, string, Func{bool}, Action{bool}, Func{bool})"/> is a switch).</summary>
        /// <param name="name">Its name when <paramref name="text"/> is empty (a check box in a table's cell; null: the label right before it).</param>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Toggle CheckBox(UIObject parent, string text, Func<bool> get, Action<bool> set, Func<bool> green = null, string name = null) =>
            CheckBox(parent, text, get, set, green, name, false);

        /// <summary>
        /// A selection check box (a row's in a toggle column: <see cref="SelectionColumn"/>; or a
        /// list's "all" box): named <paramref name="name"/> (a '#key' or a text), with no label unless <paramref name="text"/> is given,
        /// in a row that doesn't stretch. Its changes are view state, not a setting: its commits neither save the window's settings nor
        /// go on its undo stack. No key or modifier is read: a click toggles it.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Toggle SelectBox(UIObject parent, Func<bool> get, Action<bool> set, string name, string text = null) =>
            CheckBox(parent, text, get, set, null, name, true);

        Toggle CheckBox(UIObject parent, string text, Func<bool> get, Action<bool> set, Func<bool> green, string name, bool select, SpecNode from = null)
        {
            if (from == null && string.IsNullOrEmpty(text)) name = name ?? LabelBefore(parent);
            Layout row = Row(parent);
            if (select) row.FlexibleLayout(false, false);
            UIToggle t = row.Add<UIToggle>();
            t.PreferredSize(16, 16).Finish();
            t.CheckMark.Scale(0.625f);
            // a selection box without a text has no label: a row's own text is its label
            UIText label = select && string.IsNullOrEmpty(text) ? null : Label(row, text ?? "", !select);

            Toggle toggle = NoSelect(t.GetComponent<Toggle>());
            // a selection box ticks at once (no fade): a row's state is read at a glance, and a shot shows it
            if (select) toggle.toggleTransition = UnityEngine.UI.Toggle.ToggleTransition.None;
            if (label != null) label.gameObject.AddComponent<ToggleLabelClick>().Toggle = toggle;
            Headless.CommitTarget<bool> target = TargetOf(from, "CheckBox", get, set, null, !select);
            target.Control = toggle;
            // the behaviour: a click (uGUI's toggle, or its label) and an agent's flip both set the model, which calls the setter once
            Headless.ToggleModel model = from?.Model as Headless.ToggleModel ?? new Headless.ToggleModel(Headless.ToggleKind.CheckBox, get, target.Set);
            target.Model = model;
            LabelTarget(from, target, string.IsNullOrEmpty(text) ? name : text);
            toggle.SetIsOnWithoutNotify(model.On);
            void Show()
            {
                if (toggle.isOn != model.On) toggle.SetIsOnWithoutNotify(model.On);
            }
            toggle.onValueChanged.AddListener(v =>
            {
                // drawn again after every set: a refused set, or a setter that keeps the old value (the model's Shown doesn't change
                // then, so no ValueChanged), puts back the control uGUI moved
                model.Set(v, Pointer);
                Show();
            });
            model.Value.ValueChanged += _ => Show();

            var box = t.GetComponent<Image>();
            var check = (Image)toggle.graphic;
            Styled(t.gameObject, th =>
            {
                th.Toggle.ApplySelectable(toggle, box);
                th.Check.ApplyImage(check);
                t.PreferredSize(th.FontSize + 2, th.FontSize + 2);
            });
            // its look is the theme's (above); the skin's "check-box" rules fade the box with its tick while it is disabled
            StyledPart boxPart = StyledPart.Fade(t.gameObject, Headless.StyleParts.CheckBox, toggle);
            // the model's flags on that part (On has no rule: the tick is the toggle's); its disabled look comes from the toggle and the
            // CanvasGroups above it, so no control is bound
            new Headless.PartBinder(model).Bind(0, 0, boxPart, (Selectable)null);

            syncs.Add(() => model.Sync());
            if (green != null) ToneText(label, () => green() ? Tone.Good : Tone.Normal);
            // one node for the row: the check box and its label are parts of it
            UnrecordIn(parent, row.gameObject);
            Recorded(from, parent, row.gameObject, target.Kind, model, Headless.StyleParts.CheckBox, target: target);
            return toggle;
        }

        // a fixed count reads no function each frame
        internal GameObject ArrowCore(UIObject parent, Func<int> get, Action<int> set, int fixedCount, Func<int> countOf, Func<string> label, string name,
            SpecNode from = null)
        {
            if (from == null) name = name ?? LabelBefore(parent);
            Layout row = Row(parent);
            Headless.CommitTarget<int> target = TargetOf(from, "ArrowSelector", get, set);
            target.Control = row;
            // the behaviour: the wrapping step, and the entry count a host's select by "#n" is checked against
            // the entries are not drawn one by one: their number, as a host's select takes it, is their name
            Headless.ChoiceModel choice = from?.Model as Headless.ChoiceModel;
            if (choice == null)
            {
                choice = countOf != null
                    ? new Headless.ChoiceModel(countOf, get, target.Set)
                    : new Headless.ChoiceModel(Math.Max(0, fixedCount), get, target.Set);
                choice.ItemLabel = i => "#" + i;
                choice.Listing = Headless.ChoiceListing.Cycle;
                // its entries have no part of their own on screen
                choice.ItemStyle = null;
            }
            target.Model = choice;
            LabelTarget(from, target, name);
            // the row is the selector's node, recorded before its two buttons and its label so they stay inside it
            UnrecordIn(parent, row.gameObject);
            Recorded(from, parent, row.gameObject, target.Kind, choice, target: target);
            Button(row, "<", () => choice.Step(-1, true, Pointer));
            // the entry it is on: the read-out its recorder made, when drawn from its node
            SpecNode entry = from != null && from.Children.Count > 0 ? from.Children[0] : null;
            BoundLabel(row, label, true, entry).tmpText.alignment = TextAlignmentOptions.Center;
            Button(row, ">", () => choice.Step(1, true, Pointer));
            syncs.Add(() => choice.Sync());
            return row.gameObject;
        }

        /// <summary>GUILayout.SelectionGrid with one row: a button per item, the selected one tinted green (<see cref="Segmented"/> is the joined control).</summary>
        /// <param name="padding">0: normal buttons; else like <see cref="Padded"/>.</param>
        /// <param name="label">The choice's name (a '#key' or a text; null: the label right before it in its row).</param>
        // from: the node it is drawn from (its recorder made it); null: its node is recorded here
        internal GameObject SelectionGrid(UIObject parent, string[] items, Func<int> get, Action<int> set, out Headless.ChoiceModel model,
            int padding, string label, SpecNode from)
        {
            if (from == null) label = label ?? LabelBefore(parent);
            Headless.CommitTarget<int> target = TargetOf(from, "SelectionGrid", get, set);
            // the behaviour (what is selected, what a click does) is Headless.ChoiceModel, which this draws
            Headless.ChoiceModel choice = from?.Model as Headless.ChoiceModel ?? new Headless.ChoiceModel(items.Length, get, target.Set)
            {
                ItemLabels = new string[items.Length], ItemStyle = Headless.StyleParts.ButtonChosen, Listing = Headless.ChoiceListing.Grid
            };
            model = choice;
            void ItemLabels()
            {
                for (int i = 0; i < items.Length; i++) choice.ItemLabels[i] = ShownLabel(items[i]) ?? "";
            }
            ItemLabels();
            target.Model = choice;
            LabelTarget(from, target, label);
            // the items follow a language switch, like their buttons
            Behaviour.AddRelocalize(ItemLabels);
            // the cells' interactable from the model's Disabled (the choice's EnabledWhen), and their parts' On: each cell's own part fades
            // it while disabled and fills the chosen one green (StyleParts.ButtonChosen), its sprite and tints staying the theme's
            var binder = new Headless.PartBinder(choice);
            GameObject firstCell = null;
            for (int i = 0; i < items.Length; i++)
            {
                int k = i;
                UIButton b = Button(parent, items[i], () => choice.Press(Headless.ChoiceModel.ItemSlot, k, Pointer), true);
                if (i == 0) target.Control = b;
                if (i == 0) firstCell = b.gameObject;
                if (padding > 0) Padded(b, padding);
                StyledPart cell = b.GetComponent<StyledPart>().PaintFill(b.GetComponent<Image>());
                cell.Part = Headless.StyleParts.ButtonChosen;
                binder.Bind(Headless.ChoiceModel.ItemSlot, i, cell, b.GetComponent<Button>());
                // the cells are the choice's, not buttons of their own: one node stands for the grid, on its first cell
                UnrecordIn(parent, b.gameObject);
            }
            // spec: the grid has no container object (its cells sit in the parent), so its node's view is its first cell
            // with no item there is no cell: a node drawn from its recorder still stands on an object, an empty one
            if (firstCell == null && from != null)
            {
                UIEmpty none = parent.Add<UIEmpty>("NoItems");
                none.Finish();
                firstCell = none.gameObject;
            }
            Recorded(from, parent, firstCell, target.Kind, choice, target: target);

            syncs.Add(() => choice.Sync());
            return firstCell;
        }

        /// <summary>Shows a live or bound label's cell (or a plain label) while <paramref name="visible"/> holds.</summary>
        public void Visible(UIText t, Func<bool> visible) => Visible(CellOf(t), visible);

        /// <summary>Shows a toggle's whole row while <paramref name="visible"/> holds.</summary>
        public void Visible(Toggle t, Func<bool> visible) => Visible(RowOf(t), visible);

        public void Visible(GameObject go, Func<bool> visible)
        {
            RecordVisible(go, visible);
            Show(go, visible);
        }

        // the object follows the condition, which its node holds already
        internal void Show(GameObject go, Func<bool> visible)
        {
            bool shown = visible();
            go.SetActive(shown);
            syncs.Add(() =>
            {
                bool v = visible();
                if (v == shown) return;
                shown = v;
                go.SetActive(v);
            });
        }
    }

    /// <summary>
    /// Measures text with a hidden TMP object: KSP's TMP overwrites an object's own text buffer in
    /// GetPreferredValues(string), so visible texts must never be used for measuring.
    /// </summary>
    public static class TextMeasure
    {
        static TextMeshProUGUI measurer;

        public static Vector2 Measure(string text, Theme theme)
        {
            if (measurer == null)
            {
                var go = new GameObject("KodeKit.TextMeasure", typeof(RectTransform));
                UnityEngine.Object.DontDestroyOnLoad(go);
                measurer = go.AddComponent<TextMeshProUGUI>();
                measurer.enableWordWrapping = false;
                measurer.enabled = false; // never drawn
            }
            theme.ApplyText(measurer);
            measurer.fontStyle = FontStyles.Normal; // ApplyText leaves the style alone: a styled measure must not leak
            return measurer.GetPreferredValues(text);
        }

        /// <summary>The size of text at the theme's font, with a font size and style of its own. A new name, so a float never binds to the word-wrap overload's maxWidth.</summary>
        public static Vector2 MeasureStyled(string text, Theme theme, float fontSize, FontStyles style)
        {
            Measure("", theme);
            measurer.fontSize = fontSize;
            measurer.fontStyle = style;
            return measurer.GetPreferredValues(text);
        }

        /// <summary>The size of text word-wrapped at maxWidth.</summary>
        public static Vector2 Measure(string text, Theme theme, float maxWidth)
        {
            Measure("", theme);
            measurer.enableWordWrapping = true;
            Vector2 size = measurer.GetPreferredValues(text, maxWidth, 0);
            measurer.enableWordWrapping = false;
            return size;
        }
    }
}
