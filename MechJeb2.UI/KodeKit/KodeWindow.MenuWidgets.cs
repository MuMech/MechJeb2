// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>The menus widgets (LAYOUTS.md, "Menus"): a menu bar, a split button, a popover, key chips and a button that needs a hold.</summary>
    public partial class KodeWindow
    {
        // ---- key chips ----

        /// <summary>
        /// A shortcut's keys as small framed chips, one per key (<c>RCtrl+F8</c> is <c>RCtrl</c> and <c>F8</c>): a hint's look in a menu
        /// entry, and usable alone. Each chip is one <see cref="StyledPart"/> (<see cref="StyleParts.Kbd"/>) over a label that is no
        /// layout driver, in the row's own height.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public static Layout KbdChip(UIObject parent, string text)
        {
            Layout row = parent.Add<Layout>("Kbd");
            row.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).Spacing(2).ChildAlignment(TextAnchor.MiddleCenter);
            row.Finish();
            row.FlexibleLayout(false, false);
            // one node: a badge with the key text; its key chips are its own
            SpecNode node = RecordIn(parent, row.gameObject, SpecKinds.Badge, text: text);
            if (string.IsNullOrEmpty(text)) return row;
            string[] keys = text.Split('+');
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i].Length == 0) continue;
                LayoutPanel chip = row.Add<LayoutPanel>("Key");
                chip.Horizontal().ControlChildSize(true, true).ChildForceExpand(false, false).ChildAlignment(TextAnchor.MiddleCenter).Padding(4, 4, 0, 0);
                chip.Finish();
                UIText label = Label(chip, keys[i]);
                label.tmpText.raycastTarget = false;
                Image frame = chip.BackGround;
                frame.enabled = true;
                frame.raycastTarget = false;
                StyledPart part = StyledPart.Add(chip.gameObject, StyleParts.Kbd, frame, null, new[] { label.tmpText });
                Styled(chip.gameObject, th =>
                {
                    th.ApplyText(label.tmpText);
                    label.tmpText.fontSize = Mathf.Round(th.FontSize * 0.8f);
                    label.GetComponent<LayoutElement>().minHeight = 0;
                    part.Restyle();
                });
            }
            if (node != null) ClearChildren(node);
            return row;
        }

        // ---- menu bar ----

        /// <summary>
        /// A menu bar (<see cref="Headless.MenubarModel"/>): a row of triggers, each opening a menu under it (<see cref="MenubarView.Add"/>).
        /// While a menu is open, resting the pointer on another trigger moves it there. Pointer only: the arrows are not routed (they
        /// would be KSP's camera keys while the window is only hovered).
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public MenubarView Menubar(UIObject parent, out Headless.MenubarModel model, string label = null)
        {
            string shown = label ?? LabelBefore(parent);
            Layout row = Row(parent);
            row.Spacing(0);
            var m = model = new Headless.MenubarModel { Label = ShownLabel(shown), Clock = () => Time.unscaledTime };
            var view = row.gameObject.AddComponent<MenubarView>();
            view.Window = this;
            view.Model = m;
            view.Row = row;
            Behaviour.AddRelocalize(() => m.Label = ShownLabel(shown));
            // each trigger's Disabled and its open look (Expanded, painted as Highlighted) are the model's part flags, painted by one
            // binder; a trigger's enabled function is the host's, so the binder paints again every frame (no allocation)
            view.Binder = new Headless.PartBinder(m, Headless.StyleStates.FromModel, Headless.StyleFlags.Highlighted);
            syncs.Add(view.Binder.Repaint);
            // the row is the bar's node (a custom kind: no bar of triggers among the named ones); its triggers nest in it as added
            UnrecordIn(parent, row.gameObject);
            Record(parent, row.gameObject, SpecKinds.Custom, m, text: label);
            return view;
        }

        // ---- split button ----

        /// <summary>
        /// A split button (<see cref="Headless.SplitButtonModel"/>): a main action and an arrow that opens a menu of all the entries
        /// under the two. The main part shows the default entry's label and runs it; with <paramref name="remembersLast"/> an entry
        /// picked from the menu becomes the default.
        /// </summary>
        [Obsolete("use the IPart overload; see USING Changes")]
        public Layout SplitButton(UIObject parent, IEnumerable<MenuEntry> entries, out Headless.SplitButtonModel model, bool remembersLast = false,
            int defaultIndex = 0, string label = null)
        {
            Layout row = Row(parent);
            row.Spacing(1);
            row.FlexibleLayout(false, false);
            var split = model = new Headless.SplitButtonModel(entries, defaultIndex) { RemembersLast = remembersLast, Label = label, Clock = () => Time.unscaledTime };
            string ArrowText() => Loc(KodeKitHost.LocPrefix + "SplitButtonMore");
            split.ArrowLabel = ArrowText();

            UIButton main = Button(row, split.DefaultEntry?.Label ?? "", () => split.PressMain(Pointer));
            // the click runs the split model's main part (the default entry's action under the click's source)
            TMP_Text mainLabel = main.GetComponentInChildren<TMP_Text>();
            UIButton arrow = IconButton(row, Sprites.ChevronDown, () => split.Press(Headless.SplitButtonModel.ArrowSlot, 0, Pointer));
            NameButton(arrow, KodeKitHost.LocPrefix + "SplitButtonMore");
            Tooltips.Add(arrow.gameObject, KodeKitHost.LocPrefix + "SplitButtonMore");
            // the label is the default entry's: set again when the default changes, and on a language switch (one relocalize, made here)
            split.DefaultChanged += i => mainLabel.text = Loc(split.Entries[i].Label);
            Behaviour.AddRelocalize(() =>
            {
                split.ArrowLabel = ArrowText();
                if (split.DefaultEntry != null) mainLabel.text = Loc(split.DefaultEntry.Label);
            });

            // the main part's Disabled (the default can't be picked) and the arrow's open look (Expanded, painted as Highlighted) are the
            // model's part flags, painted by one binder; the default entry's enabled function is the host's, so it paints again every
            // frame (no allocation)
            UnityEngine.UI.Button mainButton = main.GetComponent<UnityEngine.UI.Button>();
            var binder = new Headless.PartBinder(split, Headless.StyleStates.FromModel, Headless.StyleFlags.Highlighted);
            binder.Bind(Headless.SplitButtonModel.ButtonSlot, 0, RolePart(main, ButtonRole.Normal), mainButton);
            binder.Bind(Headless.SplitButtonModel.ArrowSlot, 0, RolePart(arrow, ButtonRole.Normal), (UnityEngine.UI.Selectable)null);
            syncs.Add(binder.Repaint);

            var host = arrow.gameObject.AddComponent<MenuHost>();
            host.Menu = split.Menu;
            host.AnchorRect = (RectTransform)row.transform;
            host.Exempt = new[] { (RectTransform)arrow.transform };
            host.Window = this;
            host.Attach();
            // the row is the split button's node; its main part and arrow are the model's slots, not buttons of their own
            UnrecordIn(parent, row.gameObject);
            Record(parent, row.gameObject, SpecKinds.Custom, split, text: label);
            return row;
        }

        // ---- popover ----

        /// <summary>
        /// A popover (<see cref="Headless.PopoverModel"/>) on <paramref name="trigger"/> (a button): a press opens a panel under it that
        /// <paramref name="build"/> fills with widgets (once, at the first open: the panel is shown and hidden after that), and a press
        /// outside, the trigger's own press, its window closing or a scene change closes it. While open, its widgets are controls of this
        /// window for the agent bridge. It opens no keyboard scope: the fields in it take the keyboard as they are edited. The trigger
        /// keeps its pressed tint while the panel is open (the model's Expanded, painted by a binder).
        /// </summary>
        public Headless.PopoverModel Popover(UIButton trigger, Action<UIObject> build, bool closeOnOutside = true, bool modal = false,
            float minWidth = 0, string label = null)
        {
            var model = new Headless.PopoverModel { CloseOnOutside = closeOnOutside, Modal = modal, Label = ShownLabel(label ?? ButtonText(trigger)) };
            Behaviour.AddRelocalize(() => model.Label = ShownLabel(label ?? ButtonText(trigger)));
            // the trigger's open look: the model's Expanded, painted as Highlighted onto the trigger's part (a role part when it has none)
            StyledPart triggerPart = trigger.GetComponent<StyledPart>() ?? RolePart(trigger, ButtonRole.Normal);
            new Headless.PartBinder(model, Headless.StyleStates.FromModel, Headless.StyleFlags.Highlighted)
                .Bind(Headless.PopoverModel.TriggerSlot, 0, triggerPart, (UnityEngine.UI.Selectable)null);
            var host = trigger.gameObject.AddComponent<PopoverHost>();
            popovers.Add(host);
            host.Window = this;
            host.Model = model;
            host.Build = build;
            host.MinWidth = minWidth;
            host.Attach();
            trigger.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() => model.Toggle(trigger.gameObject, Pointer));
            return model;
        }

        static string ButtonText(UIButton b)
        {
            TMP_Text t = b.GetComponentInChildren<TMP_Text>();
            return t != null ? t.text : null;
        }

        // the syncs the popover's content added to the window, to take out again when it closes
        internal List<Action> AddedSyncs(int from)
        {
            var added = syncs.GetRange(from, syncs.Count - from);
            return added;
        }

        internal int SyncCount => syncs.Count;

        // the popovers of this window, built or not (the agent bridge lists the widgets of an open panel as this window's)
        internal readonly List<PopoverHost> popovers = new List<PopoverHost>();

        internal void RemoveSyncs(List<Action> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++) syncs.Remove(list[i]);
        }

        internal void AddSyncs(List<Action> list)
        {
            if (list != null) syncs.AddRange(list);
        }

        /// <summary>Whether the pointer is over a menu a menu bar or a split button has open, or over an open popover's panel (the click-through lock a host owns).</summary>
        public static bool MenusHovered => MenuHost.AnyHovered || PopoverHost.AnyHovered;

        // ---- hold to confirm ----

        /// <summary>
        /// Makes <paramref name="b"/> (made with <c>Button(..., out ButtonModel)</c>) need a hold: a press fills the button under its
        /// label over <paramref name="seconds"/> and the action runs once when it is full; a release, the pointer leaving or KSP losing
        /// the focus (no pointer-up comes after an alt-tab) cancels. One frame counts at most a quarter of the hold, and at most a
        /// quarter second (<see cref="Headless.ButtonModel.MaxTickStep"/>), so a long frame that also holds the release can't complete
        /// it. A click does nothing and no key presses it, so nothing but a held pointer confirms. While not held nothing runs per frame.
        /// </summary>
        public static UIButton HoldToConfirm(UIButton b, Headless.ButtonModel model, float seconds = 1f)
        {
            model.HoldSeconds = seconds;
            model.MaxTickStep = Math.Min(0.25, model.HoldSeconds / 4.0);
            model.HoldToConfirm = true;
            HoldTrigger trigger = b.gameObject.GetComponent<HoldTrigger>() ?? b.gameObject.AddComponent<HoldTrigger>();
            trigger.Model = model;
            if (trigger.Fill == null)
            {
                var go = new GameObject("HoldFill", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = b.gameObject.layer };
                go.transform.SetParent(b.transform, false);
                go.transform.SetAsFirstSibling();
                go.GetComponent<LayoutElement>().ignoreLayout = true;
                var rt = (RectTransform)go.transform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(0, 1);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                trigger.Fill = rt;
                // shown while the model holds (the hold part's On); only its width, an amount rather than a state, is set by hand per tick
                StyledPart fill = StyledPart.Add(go, StyleParts.HoldFill, img);
                new Headless.PartBinder(model, StyleFlags.On).Bind(Headless.ButtonModel.HoldSlot, 0, fill);
            }
            return b;
        }
    }

    /// <summary>The menu bar's view: its triggers, each with the menu it opens drawn as a popup under it.</summary>
    public sealed class MenubarView : MonoBehaviour
    {
        internal KodeWindow Window;
        internal Headless.MenubarModel Model;
        internal Layout Row;

        /// <summary>The binder that paints each trigger from the model's parts (<see cref="KodeWindow.Menubar"/> makes it).</summary>
        internal Headless.PartBinder Binder;

        /// <summary>The trigger buttons, in the order they were added.</summary>
        public readonly List<UIButton> Triggers = new List<UIButton>();

        /// <summary>
        /// Adds a trigger <paramref name="label"/> (a text or a '#key') whose menu lists <paramref name="entries"/> (asked at each open).
        /// Returns its index.
        /// </summary>
        public int Add(string label, Func<IEnumerable<MenuEntry>> entries, Func<bool> enabled = null)
        {
            int index = Model.AddMenu(label, entries, enabled);
            UIButton b = KodeWindow.ListRow(Row, label, () => Model.Press(Headless.MenubarModel.TriggerSlot, index, KodeWindow.Pointer));
            b.FlexibleLayout(false, false);
            b.Content.Padding(8, 8, 1, 1);
            UnityEngine.UI.Button button = KodeWindow.NoSelect(b.GetComponent<UnityEngine.UI.Button>());
            Triggers.Add(b);
            // the trigger is a menu entry's look: Expanded while its menu is open (painted as Highlighted), Disabled while it can't open
            StyledPart part = b.GetComponent<StyledPart>();
            part.Part = StyleParts.MenuEntry;
            Binder.Bind(Headless.MenubarModel.TriggerSlot, index, part, button);
            var hover = b.gameObject.AddComponent<TriggerHover>();
            hover.Enter = () => Model.Hover(Headless.MenubarModel.TriggerSlot, index, true, KodeWindow.Pointer);
            var host = b.gameObject.AddComponent<MenuHost>();
            host.Menu = Model.MenuAt(index);
            host.AnchorRect = (RectTransform)b.transform;
            host.Window = Window;
            host.Attach();
            // a press on any trigger of the bar is its own click's to decide, not an outside press
            hosts.Add(host);
            for (int i = 0; i < hosts.Count; i++) hosts[i].Exempt = TriggerRects();
            return index;
        }

        readonly List<MenuHost> hosts = new List<MenuHost>();

        RectTransform[] TriggerRects()
        {
            var r = new RectTransform[Triggers.Count];
            for (int i = 0; i < r.Length; i++) r[i] = (RectTransform)Triggers[i].transform;
            return r;
        }

        void OnDisable() => Model?.Close(CloseReason.OwnerClosed, ChangeSource.Program);
    }

    /// <summary>Tells a trigger's model the pointer entered it.</summary>
    sealed class TriggerHover : MonoBehaviour, IPointerEnterHandler
    {
        public Action Enter;

        public void OnPointerEnter(PointerEventData e) => Enter?.Invoke();
    }

    /// <summary>
    /// Draws a <see cref="MenuModel"/> that opens under a control (a menu bar's trigger, a split button's arrow) as a
    /// <see cref="MenuPopup"/> and feeds it the pointer, the presses and the keys once a frame while it is open, as
    /// <see cref="ContextMenus"/> does for a context menu. A press on one of <see cref="Exempt"/> (the controls that open it) is left
    /// to that control's own click, so it doesn't close the menu just to open it again.
    /// </summary>
    sealed class MenuHost : MonoBehaviour
    {
        public MenuModel Menu;
        public RectTransform AnchorRect;
        public RectTransform[] Exempt;
        public KodeWindow Window;

        MenuPopup popup;
        int openedFrame = -1;
        bool hooked;

        // the hosts with a menu drawn now: a host that owns the click-through lock asks whether the pointer is over one
        static readonly List<MenuHost> Drawn = new List<MenuHost>();

        /// <summary>Whether the pointer is over a menu (or its submenu) a menu bar or a split button has open.</summary>
        public static bool AnyHovered
        {
            get
            {
                for (int i = 0; i < Drawn.Count; i++)
                    if (Drawn[i] != null && Drawn[i].popup != null && Drawn[i].popup.Hovered) return true;
                return false;
            }
        }

        /// <summary>The menus a menu bar or a split button has open (their roots), for the agent bridge.</summary>
        internal static void OpenMenus(List<MenuModel> into)
        {
            for (int i = 0; i < Drawn.Count; i++)
                if (Drawn[i] != null && Drawn[i].Menu != null && Drawn[i].Menu.IsOpen) into.Add(Drawn[i].Menu);
        }

        /// <summary>Starts following the menu's opening and closing (once its fields are set).</summary>
        public void Attach()
        {
            if (hooked || Menu == null) return;
            hooked = true;
            Menu.Opened += Build;
            Menu.Closed += _ => Teardown();
            if (Menu.IsOpen) Build();
        }

        void Build()
        {
            if (popup != null) Teardown();
            openedFrame = Time.frameCount;
            Drawn.Add(this);
            popup = new MenuPopup(Menu, transform, GetComponentInParent<WindowBehaviour>());
            var canvas = (RectTransform)Overlay.RootFor(this).transform;
            FrameBox anchor = Popups.BoxIn(AnchorRect, canvas);
            popup.Build(anchor, PopupSide.Below, PopupAlign.Start, null, gameObject);
        }

        void Teardown()
        {
            MenuPopup p = popup;
            popup = null;
            Drawn.Remove(this);
            p?.Teardown();
        }

        void OnDisable()
        {
            if (popup == null || !Menu.IsOpen) return;
            if (popup.Layer != null && popup.Layer.IsOpen) popup.Layer.Dismiss(PopupDismiss.OwnerClosed);
            else Menu.Close(CloseReason.OwnerClosed, ChangeSource.Program);
        }

        bool OverExempt(Vector2 screen)
        {
            if (Exempt == null) return false;
            // the triggers are on the menu's canvas (the windows' canvas, or their own on another display)
            Camera cam = popup.Camera;
            for (int i = 0; i < Exempt.Length; i++)
                if (Exempt[i] != null && RectTransformUtility.RectangleContainsScreenPoint(Exempt[i], screen, cam)) return true;
            return false;
        }

        void Update()
        {
            if (popup == null || !Menu.IsOpen || popup.CanvasRect == null) return;
            // the press that opened it went down this frame or the one before; nothing of that frame is about the new menu yet
            if (Time.frameCount == openedFrame) return;
            popup.Rescale();
            // the pointer on the menu's display; on another one it is away from the menu (a press there is outside it)
            Displays.On(PointerInput.Position, popup.CanvasRect, out Vector2 screen);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(popup.CanvasRect, screen, popup.Camera, out Vector2 local);
            bool mouse = PointerInput.AnyButtonDown();
            if (mouse && !popup.Holds(local.x, local.y))
            {
                // on a control that opens it: its click decides (a press on the open one closes it)
                if (OverExempt(screen)) return;
                Popups.Layers.OutsidePress(local.x, local.y);
                if (Menu.IsOpen) Menu.Press(local.x, local.y);
                return;
            }
            if (Input.anyKeyDown && !mouse)
            {
                // Escape closes it as the popup layer's Escape (the reason Escape), any other key as a key press
                if (!(KeyboardScope.EscapeWentDown && popup.DismissEscape())) Menu.KeyDown();
                return;
            }
            popup.Repaint();
            double now = Time.unscaledTime;
            popup.Hover(screen, local, now);
            Menu.PointerAt(local.x, local.y, now);
        }
    }

    /// <summary>The press-and-hold of a button that needs a hold (<see cref="KodeWindow.HoldToConfirm"/>): it fills the button and ticks the model only while held.</summary>
    sealed class HoldTrigger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Headless.ButtonModel Model;
        public RectTransform Fill;
        Selectable button;
        HoldTicker ticker;

        void Awake() => button = GetComponent<Selectable>();

        public void OnPointerDown(PointerEventData e)
        {
            // the left button only, and nothing while the button is disabled (a right drag turns the camera)
            if (e.button != PointerEventData.InputButton.Left || Model == null) return;
            if (button != null && !button.IsInteractable()) return;
            if (!Model.BeginHold(Time.unscaledTime, KodeWindow.Pointer)) return;
            // the fill is shown by the model's hold part (a binder paints it); its width starts at 0
            SetFill(0);
            // the ticker runs only while held: nothing per frame otherwise
            if (ticker == null)
            {
                ticker = gameObject.AddComponent<HoldTicker>();
                ticker.Owner = this;
            }
            ticker.enabled = true;
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) Stop();
        }

        public void OnPointerExit(PointerEventData e) => Stop();

        void OnDisable() => Stop();

        // KSP lost the focus (an alt-tab): Unity sends no pointer-up for the press, so the hold ends here
        void OnApplicationFocus(bool focused)
        {
            if (!focused) Stop();
        }

        void Stop()
        {
            if (Model == null) return;
            Model.CancelHold();
            End();
        }

        internal void End()
        {
            if (ticker != null) ticker.enabled = false;
            if (Fill == null) return;
            SetFill(0);
        }

        internal void SetFill(float progress) => Fill.anchorMax = new Vector2(progress, 1);
    }

    /// <summary>Ticks a hold while one runs (enabled only then): the fill from the model's progress, the action once at the end.</summary>
    sealed class HoldTicker : MonoBehaviour
    {
        public HoldTrigger Owner;

        void Awake() => enabled = false;

        void Update()
        {
            Headless.ButtonModel model = Owner.Model;
            if (model == null || !model.Holding)
            {
                Owner.End();
                return;
            }
            if (model.Tick(Time.unscaledTime))
            {
                Owner.End();
                return;
            }
            Owner.SetFill(model.Progress);
        }
    }

    /// <summary>A popover's opening, its panel under the trigger and its close rules (<see cref="KodeWindow.Popover"/>).</summary>
    sealed class PopoverHost : MonoBehaviour
    {
        public KodeWindow Window;
        public Headless.PopoverModel Model;
        SpecNode panelNode;
        public Action<UIObject> Build;
        public float MinWidth;

        // the panel is built once, at the first open, and shown and hidden after that: the widgets `Build` makes register with the
        // window (their commit targets, their relocalizing), and a panel built at every open would add them again each time
        GameObject popup, blocker;
        PopupLayer layer;
        RectTransform panelRt;
        WindowBehaviour panelBehaviour;
        List<Action> added = new List<Action>();
        bool hooked, built;

        // the popovers open now: a host that owns the click-through lock asks whether the pointer is over one
        static readonly List<PopoverHost> Shown = new List<PopoverHost>();

        /// <summary>Whether the pointer is over an open popover's panel.</summary>
        public static bool AnyHovered
        {
            get
            {
                for (int i = 0; i < Shown.Count; i++)
                    if (Shown[i] != null && Shown[i].panelBehaviour != null && Shown[i].panelBehaviour.Hovered) return true;
                return false;
            }
        }

        /// <summary>Starts following the model's opening and closing (once its fields are set).</summary>
        public void Attach()
        {
            if (hooked || Model == null) return;
            hooked = true;
            Model.Opened += Show;
            Model.Closed += _ => Hide();
        }

        void CreatePanel()
        {
            // the windows' canvas, or the trigger's own on another display
            Canvas root = Overlay.RootFor(this);
            var canvasRt = (RectTransform)root.transform;
            popup = new GameObject("Popover", typeof(RectTransform)) { layer = root.gameObject.layer };
            var rt = (RectTransform)popup.transform;
            rt.SetParent(canvasRt, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            Overlay.Setup(popup.AddComponent<Canvas>(), root, Overlay.PopupOrder);
            popup.AddComponent<GraphicRaycaster>();

            // a full-screen transparent blocker: a press outside is the popup stack's (it closes the popover, or a modal one takes it)
            blocker = new GameObject("Blocker", typeof(RectTransform)) { layer = root.gameObject.layer };
            var brt = (RectTransform)blocker.transform;
            brt.SetParent(rt, false);
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = brt.offsetMax = Vector2.zero;
            blocker.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            KodeWindow.NoSelect(blocker.AddComponent<UnityEngine.UI.Button>()).transition = Selectable.Transition.None;
            blocker.AddComponent<Popups.OutsidePressCatcher>();

            // the panel: the window's look, its theme and its scale
            WindowBehaviour owner = GetComponentInParent<WindowBehaviour>();
            LayoutPanel panel = UIKit.CreateUI<LayoutPanel>(rt, "Panel");
            panel.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(4).Padding(8);
            panel.PreferredSizeFitter(true, true).Anchor(AnchorPresets.TopLeft).Pivot(PivotPresets.TopLeft);
            panel.Finish();
            panelBehaviour = panel.gameObject.AddComponent<WindowBehaviour>(); // the click-through lock while hovered
            if (owner != null) panelBehaviour.ThemeOverride = () => owner.Theme;
            // the window's look: painted again on a skin switch (the panel is kept between opens, so it can hold an old skin's background)
            KodeWindow.Styled(panel.gameObject, th => th.Window.ApplyImage(panel.BackGround));
            panelRt = panel.rectTransform;
            if (MinWidth > 0) panel.gameObject.AddComponent<LayoutElement>().minWidth = MinWidth;

            // spec: the panel is a node under the trigger's; it lives on the overlay canvas, so what a static factory builds in it (no
            // window found from there) is not recorded, and what a window's own factories build in it nests in this node
            UIButton triggerButton = GetComponent<UIButton>();
            // shown while open; a panel made again (after a scene change) takes the old one's place
            panelNode?.Remove();
            panelNode = triggerButton != null ? Window.Record(triggerButton, panel.gameObject, SpecKinds.Panel, Model) : null;
            panelNode?.AddVisible(() => IsOpen);

            int before = Window.SyncCount;
            Build(panel);
            added = Window.AddedSyncs(before);
            built = true;
        }

        void Show()
        {
            // the panel of an earlier scene's canvas is gone: built again
            if (!built || popup == null)
            {
                added.Clear();
                CreatePanel();
            }
            else
            {
                popup.SetActive(true);
                Window.AddSyncs(added);
            }
            var canvasRt = (RectTransform)popup.transform.parent;
            // a press outside is taken by the blocker only while it is the popover's rule (closes it, or a modal one keeps it); a popover
            // that closes on no outside press and is not modal lets the press through to what is under it, and its trigger stays reachable
            blocker.SetActive(Model.ClosesOnOutside || Model.Modal);
            Shown.Add(this);

            float scale = Scale(canvasRt);
            panelRt.localScale = new Vector3(scale, scale, 1);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);

            layer = Popups.Push(gameObject, Model.Modal);
            PopupLayer mine = layer;
            layer.Dismissed += d =>
            {
                if (layer != mine) return;
                CloseReason r = OpenState.FromDismiss(d);
                Model.Close(r, KodeWindow.Source(OpenState.SourceOf(r)));
            };
            Place(canvasRt, scale);
        }

        // the panel is drawn at its trigger's window's scale (the overlay canvas is at scale 1 while a window can be at 1.5)
        float Scale(RectTransform canvasRt)
        {
            float scale = transform.lossyScale.x / canvasRt.lossyScale.x;
            return scale > 0 ? scale : 1;
        }

        void Place(RectTransform canvasRt, float scale)
        {
            FrameBox anchor = Popups.BoxIn((RectTransform)transform, canvasRt);
            PopupPlacement placed = PopupPlacer.Place(anchor, panelRt.rect.width, panelRt.rect.height, Popups.Box(canvasRt.rect), scale, PopupSide.Below, PopupAlign.Start, 0, 4);
            Popups.Put(panelRt, placed.Box);
            layer.Place(placed.Box);
        }

        // while open, drawn again at its window's scale when that changed (MechJeb's UI scale), placed again under the trigger; runs only while open
        void Update()
        {
            if (layer == null || panelRt == null || !Model.IsOpen) return;
            var canvasRt = (RectTransform)popup.transform.parent;
            float scale = Scale(canvasRt);
            if (scale == panelRt.localScale.x) return;
            panelRt.localScale = new Vector3(scale, scale, 1);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            Place(canvasRt, scale);
        }

        /// <summary>The panel (null before its first open): its widgets are controls of <see cref="Window"/> for the agent bridge.</summary>
        internal RectTransform Panel => panelRt;

        /// <summary>Whether the panel is open now.</summary>
        internal bool IsOpen => Model != null && Model.IsOpen && popup != null && popup.activeSelf;

        void Hide()
        {
            Shown.Remove(this);
            PopupLayer l = layer;
            layer = null;
            if (l != null && l.IsOpen) l.Dismiss(PopupDismiss.Program);
            // the widgets' syncs stop running while the panel is hidden; they are put back at the next open
            Window?.RemoveSyncs(added);
            if (popup != null) popup.SetActive(false);
        }

        // its window, or the trigger, went away or was hidden: the popover goes with it
        void OnDisable()
        {
            if (Model != null && Model.IsOpen) Model.Close(CloseReason.OwnerClosed, ChangeSource.Program);
        }

        void OnDestroy()
        {
            Shown.Remove(this);
            if (popup != null) Destroy(popup);
        }
    }
}
