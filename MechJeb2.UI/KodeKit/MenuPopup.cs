// KodeKit's own uGUI factories build on each other: their [Obsolete] (for other mods' views) is not for KodeKit itself
#pragma warning disable CS0618
using System;
using System.Collections.Generic;
using KodeKit.Headless;
using KodeUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// One level of an open menu drawn from its <see cref="MenuModel"/>: the panel on its own overlay canvas (above the drop-downs,
    /// under the toasts and dialogs), its entries as list rows (a check mark for a checked or radio entry that is on, a hint as key
    /// chips at the right, an arrow for a submenu), placed by <see cref="PopupPlacer"/> at its window's scale and in its window's
    /// theme, and a layer of the popup stack. The submenu the model opens (<see cref="MenuModel.Submenu"/>) is a popup of its own on
    /// a layer opened from this one, placed beside its entry; it follows the model's parts (<see cref="MenuModel.PartsChanged"/>).
    /// A host (<see cref="ContextMenus"/>, <see cref="Menubars"/>) feeds the root popup the pointer once a frame (<see cref="Hover"/>).
    /// Pointer only: no entry is ever the EventSystem's selected object (navigation off), so uGUI's arrow keys can't move to one.
    /// </summary>
    internal sealed class MenuPopup
    {
        readonly MenuModel model;
        readonly Transform scaleSource;
        readonly WindowBehaviour themeOwner;
        readonly MenuPopup parentPopup;
        readonly PartBinder parts;
        readonly List<GameObject> rows = new List<GameObject>();
        readonly List<Button> buttons = new List<Button>();
        readonly List<RectTransform> rects = new List<RectTransform>();
        GameObject popup;
        WindowBehaviour behaviour;
        MenuPopup child;
        FrameBox anchor;
        PopupSide side;
        PopupAlign align;

        readonly string name;

        /// <summary>
        /// The sorting order above <see cref="Overlay.Root"/> the popup's canvas takes: <see cref="Overlay.MenuOrder"/>, or above its
        /// owner's canvas when that is a dialog's (set before <see cref="Build"/>; its submenus follow).
        /// </summary>
        public int Order { get; set; } = Overlay.MenuOrder;

        public MenuPopup(MenuModel model, Transform scaleSource, WindowBehaviour themeOwner, MenuPopup parent = null, string name = "Menu")
        {
            this.name = name;
            this.model = model;
            this.scaleSource = scaleSource;
            this.themeOwner = themeOwner;
            parentPopup = parent;
            // an open submenu's entry (Expanded) is painted as Highlighted: the menu entry's rules give it the open look
            parts = new PartBinder(model, StyleStates.FromModel, StyleFlags.Highlighted);
        }

        /// <summary>
        /// Paints the entries from the model's flags again (an entry's enabled and checked functions are the host's, asked live), and
        /// the open submenu's. A host calls it once a frame while the menu is open; it allocates nothing.
        /// </summary>
        public void Repaint()
        {
            if (Panel == null) return;
            parts.Repaint();
            child?.Repaint();
        }

        /// <summary>
        /// Escape: dismisses this popup's layer with <see cref="PopupDismiss.Escape"/> (the layers of its submenus go with it, as
        /// ParentClosed), so the menu closes with the reason Escape. False when it isn't open.
        /// </summary>
        public bool DismissEscape()
        {
            if (Layer == null || !Layer.IsOpen) return false;
            Layer.Dismiss(PopupDismiss.Escape);
            return true;
        }

        public MenuModel Model => model;

        /// <summary>The panel (null once torn down): its box, its scale.</summary>
        public RectTransform Panel { get; private set; }

        /// <summary>The overlay canvas's rect, the space of <see cref="Placement"/>.</summary>
        public RectTransform CanvasRect { get; private set; }

        /// <summary>The camera that maps screen points on <see cref="CanvasRect"/> (none on an overlay canvas).</summary>
        public Camera Camera { get; private set; }

        /// <summary>The popup's layer on the stack (null once torn down).</summary>
        public PopupLayer Layer { get; private set; }

        /// <summary>Where it was placed (canvas units of its overlay).</summary>
        public PopupPlacement Placement { get; private set; }

        /// <summary>The row of each entry, by entry index (a separator's rule, a caption's label).</summary>
        public IReadOnlyList<GameObject> Rows => rows;

        /// <summary>The button of each entry, by entry index (null where the entry is no action).</summary>
        public IReadOnlyList<Button> Buttons => buttons;

        /// <summary>The open submenu's popup (null: none).</summary>
        public MenuPopup Child => child;

        /// <summary>Whether the pointer is over this popup or one of its submenus (the click-through lock a hovered window takes).</summary>
        public bool Hovered => behaviour != null && behaviour.Hovered || child != null && child.Hovered;

        /// <summary>
        /// Draws the model's entries in a panel placed by <paramref name="anchor"/> (canvas units of the overlay): <paramref name="side"/>
        /// and <paramref name="align"/> as <see cref="PopupPlacer.Place"/> takes them.
        /// </summary>
        public void Build(FrameBox anchor, PopupSide side, PopupAlign align, PopupLayer parentLayer, object layerOwner)
        {
            this.anchor = anchor;
            this.side = side;
            this.align = align;
            // the windows' canvas, or the owner's own on another display
            Canvas root = Overlay.RootFor(scaleSource);
            Camera = Displays.CameraOf(root);
            var canvasRt = (RectTransform)root.transform;
            // on the UI layer: UIMainCamera culls the others (raycasts would still work, so that fails silently)
            popup = new GameObject(name, typeof(RectTransform)) { layer = root.gameObject.layer };
            var rt = (RectTransform)popup.transform;
            rt.SetParent(canvasRt, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            Overlay.Setup(popup.AddComponent<Canvas>(), root, Order);
            popup.AddComponent<GraphicRaycaster>();
            CanvasRect = rt;

            // the window's look, its theme (a custom window's own Compact) and its scale
            LayoutPanel panel = UIKit.CreateUI<LayoutPanel>(rt, "Menu");
            panel.Vertical().ControlChildSize(true, true).ChildForceExpand(true, false).Spacing(0).Padding(3);
            panel.PreferredSizeFitter(true, true).Anchor(AnchorPresets.TopLeft).Pivot(PivotPresets.TopLeft);
            panel.Finish();
            behaviour = panel.gameObject.AddComponent<WindowBehaviour>(); // the click-through lock while hovered
            if (themeOwner != null) behaviour.ThemeOverride = () => themeOwner.Theme;
            // opaque whatever the windows' opacity and the skin's sprite (its entries sit over a window's values): the panel's own
            // image is a dark opaque backing of the look's shape, and the window's look is drawn over it by a child, under the entries
            Theme theme = KodeWindow.ThemeOf(panel.gameObject);
            var lookGo = new GameObject("Look", typeof(RectTransform)) { layer = root.gameObject.layer };
            var look = (RectTransform)lookGo.transform;
            look.SetParent(panel.transform, false);
            look.anchorMin = Vector2.zero;
            look.anchorMax = Vector2.one;
            look.offsetMin = look.offsetMax = Vector2.zero;
            lookGo.AddComponent<LayoutElement>().ignoreLayout = true;
            var lookImage = lookGo.AddComponent<Image>();
            lookImage.raycastTarget = false;
            theme.Window.ApplyImage(lookImage);
            theme.Window.ApplyImage(panel.BackGround);
            panel.BackGround.color = new Color(0.06f, 0.07f, 0.08f, 1);
            Panel = panel.rectTransform;
            panel.gameObject.AddComponent<LayoutElement>().minWidth = 120;

            rows.Clear();
            buttons.Clear();
            rects.Clear();
            parts.Clear();
            IReadOnlyList<MenuEntry> entries = model.Entries;
            for (int i = 0; i < entries.Count; i++) BuildEntry(panel, entries[i], i);

            float scale = Scale();
            Panel.localScale = new Vector3(scale, scale, 1);
            LayoutRebuilder.ForceRebuildLayoutImmediate(Panel);

            Layer = Popups.Push(layerOwner, false, parentLayer);
            Place();
            PopupLayer layer = Layer;
            Layer.Dismissed += d =>
            {
                if (Layer == layer)
                {
                    // a press outside the whole chain closes the root, which closes its submenus first with their owner's reason
                    if (parentPopup != null && d == PopupDismiss.OutsidePress)
                    {
                        model.Root.Close(CloseReason.OutsidePress, KodeWindow.Source(OpenState.SourceOf(CloseReason.OutsidePress)));
                        return;
                    }
                    // the dismissal's gesture, or the source a host imposes; a submenu whose parent closed was closed by its owner
                    CloseReason r = parentPopup != null ? CloseReasons.From(MenuModel.FromDismiss(d)) : OpenState.FromDismiss(d);
                    model.Close(r, KodeWindow.Source(OpenState.SourceOf(r)));
                }
            };
            model.PartsChanged += SyncChild;
            SyncChild();
        }

        void BuildEntry(LayoutPanel panel, MenuEntry e, int i)
        {
            switch (e.Kind)
            {
                case MenuEntryKind.Separator:
                    rows.Add(KodeWindow.Rule(panel).gameObject);
                    buttons.Add(null);
                    rects.Add(null);
                    break;
                case MenuEntryKind.Caption:
                    UIText caption = KodeWindow.Header(panel, e.Label, true);
                    caption.tmpText.raycastTarget = false;
                    rows.Add(caption.gameObject);
                    buttons.Add(null);
                    rects.Add(null);
                    break;
                default:
                    int k = i;
                    UIButton b = KodeWindow.ListRow(panel, e.Label, () => model.Press(MenuModel.EntrySlot, k, KodeWindow.Pointer));
                    var button = b.GetComponent<Button>();
                    // never the EventSystem's selected object: uGUI's navigation would move it with the arrow keys (rule 54)
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    // the entry's states are the model's part flags, painted by the binder: Disabled (not interactable, dimmed by the
                    // skin), On (a checked entry: its text and its bar) and Expanded (a submenu's entry while its menu is open)
                    StyledPart part = b.GetComponent<StyledPart>();
                    part.Part = StyleParts.MenuEntry;
                    var barGo = b.transform.Find("SelectBar").gameObject;
                    barGo.SetActive(true); // a list row's own bar follows its selected state, which a menu entry doesn't use
                    StyledPart bar = StyledPart.Add(barGo, StyleParts.MenuBar, barGo.GetComponent<Image>());
                    parts.Bind(MenuModel.EntrySlot, i, part, button);
                    parts.Bind(MenuModel.EntrySlot, i, bar);
                    TMP_Text label = b.GetComponentInChildren<TMP_Text>();
                    label.raycastTarget = false;
                    string hint = e.Hint;
                    if (e.Kind == MenuEntryKind.Submenu || !string.IsNullOrEmpty(hint))
                    {
                        // the label takes the room, the hint's chips or the submenu's arrow sit at the right
                        label.GetComponent<UIObject>()?.FlexibleLayout(true, false);
                        b.Content.Spacing(8);
                    }
                    if (!string.IsNullOrEmpty(hint)) KodeWindow.KbdChip(b.Content, hint);
                    if (e.Kind == MenuEntryKind.Submenu)
                    {
                        Image arrow = KodeWindow.AddIcon(b, Sprites.Arrow(Sprites.Direction.Right), false);
                        arrow.raycastTarget = false;
                        KodeWindow.Styled(arrow.gameObject, th => arrow.color = th.Dim);
                    }
                    rows.Add(b.gameObject);
                    buttons.Add(button);
                    rects.Add((RectTransform)b.transform);
                    break;
            }
        }

        // the menu is drawn at its trigger's window's scale (the overlay canvas is at scale 1 while a window can be at 1.5)
        float Scale()
        {
            float scale = scaleSource.lossyScale.x / CanvasRect.lossyScale.x;
            return scale > 0 ? scale : 1;
        }

        /// <summary>Draws it again at its window's scale when that changed (MechJeb's UI scale); true when it did.</summary>
        public bool Rescale()
        {
            if (Panel == null) return false;
            bool changed = false;
            float scale = Scale();
            if (scale != Panel.localScale.x)
            {
                Panel.localScale = new Vector3(scale, scale, 1);
                Place();
                changed = true;
            }
            if (child != null && child.Rescale()) changed = true;
            return changed;
        }

        // the placement by the anchor: below-right of a point (flipped above or left when there is no room), or beside an entry
        void Place()
        {
            Vector2 size = Panel.rect.size;
            Placement = PopupPlacer.Place(anchor, size.x, size.y, Popups.Box(CanvasRect.rect), Panel.localScale.x, side, align, 0, 4);
            Popups.Put(Panel, Placement.Box);
            model.Place(Placement.Box);
            Layer?.Place(Placement.Box);
        }

        /// <summary>Whether a point (the overlay's units) is on this popup's layer or on one of its submenus'.</summary>
        public bool Holds(float x, float y) => Layer != null && Layer.Contains(x, y) || child != null && child.Holds(x, y);

        /// <summary>The index of the entry under a screen point (-1: none, a caption and a separator included).</summary>
        public int EntryAt(Vector2 screen)
        {
            if (Panel == null) return -1;
            for (int i = 0; i < rects.Count; i++)
                if (rects[i] != null && RectTransformUtility.RectangleContainsScreenPoint(rects[i], screen, Camera)) return i;
            return -1;
        }

        /// <summary>
        /// The pointer is at <paramref name="screen"/> (<paramref name="local"/> in the overlay's units) at <paramref name="now"/>:
        /// tells this level's model which entry it is on, then the open submenu's.
        /// </summary>
        public void Hover(Vector2 screen, Vector2 local, double now)
        {
            if (Panel == null || !model.IsOpen) return;
            model.HoverEntry(EntryAt(screen), local.x, local.y, now, KodeWindow.Pointer);
            child?.Hover(screen, local, now);
        }

        // the submenu the model has open is drawn beside its entry, and one it closed is torn down
        void SyncChild()
        {
            if (Panel == null) return;
            MenuModel sub = model.Submenu;
            if (child != null && child.model != sub)
            {
                child.Teardown();
                child = null;
            }
            if (sub == null || child != null || !model.IsOpen) return;
            int entry = model.OpenSubIndex;
            if (entry < 0 || entry >= rects.Count || rects[entry] == null) return;
            child = new MenuPopup(sub, scaleSource, themeOwner, this, name) { Order = Order };
            FrameBox row = Popups.BoxIn(rects[entry], CanvasRect);
            child.Build(row, PopupSide.Right, PopupAlign.Start, Layer, scaleSource.gameObject);
        }

        /// <summary>Destroys the popup and its submenus and dismisses its layer.</summary>
        public void Teardown()
        {
            model.PartsChanged -= SyncChild;
            child?.Teardown();
            child = null;
            PopupLayer layer = Layer;
            Layer = null;
            if (layer != null && layer.IsOpen) layer.Dismiss(PopupDismiss.Program);
            if (popup != null) UnityEngine.Object.Destroy(popup);
            popup = null;
            Panel = null;
            CanvasRect = null;
            behaviour = null;
            rows.Clear();
            buttons.Clear();
            rects.Clear();
            // this popup's binder is gone with it: the model (a context menu's, a submenu's) lives on and is drawn again
            parts.Detach();
        }
    }
}
