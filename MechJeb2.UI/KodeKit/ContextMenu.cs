using System;
using System.Collections.Generic;
using KodeKit.Headless;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace KodeKit
{
    /// <summary>
    /// Opens a context menu (<see cref="ContextMenus"/>) on a right-click: a press and release of the right button without a drag.
    /// A right drag stays the camera's (KSP orbits it on a right drag over a window, rule 57) and opens nothing. The object, or a
    /// child, must catch the pointer (a <see cref="RaycastArea"/> or a raycast-target text). Disabled: no menu.
    /// </summary>
    public sealed class ContextMenuTrigger : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>The menu's entries, built at each open (null or no action: no menu).</summary>
        public Func<List<MenuEntry>> Entries;

        /// <summary>What the menu is about (its first caption and the model's label), or null.</summary>
        public Func<string> Label;

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Right || !IsClick(e)) return;
            ContextMenus.Open(this, Displays.Pointer(e.position), KodeWindow.Pointer);
        }

        /// <summary>
        /// Whether a release is a click, not the end of a drag: uGUI sends the click after a drag when the pressed object is also the
        /// one dragged (a title bar), or when nothing under it takes drags, so the press point and the drag flag are checked here.
        /// </summary>
        public static bool IsClick(PointerEventData e)
        {
            if (e.dragging) return false;
            EventSystem es = EventSystem.current;
            float t = es != null ? es.pixelDragThreshold : 10;
            return (e.position - e.pressPosition).sqrMagnitude <= t * t;
        }

        void OnDisable() => ContextMenus.OwnerGone(this);
    }

    /// <summary>
    /// The one open context menu, drawn from <see cref="Model"/> on its own overlay canvas (above the drop-downs, under the toasts and
    /// dialogs), placed at the pointer by <see cref="PopupPlacer"/> at the scale of the window it was opened on, in that window's theme,
    /// and a layer of the popup stack (<see cref="Popups.Layers"/>: a scene change or its owner closing closes it). Pointer-only: it
    /// takes no keyboard lock and reads no key. Each frame it tells the model where the pointer is, whether a button went down outside
    /// it (that press still reaches what is under it: there is no blocker) and whether any key went down (the key still does what it
    /// does: Escape pauses KSP). No entry is ever the EventSystem's selected object (navigation off), so uGUI's arrow keys can't move
    /// to one. A window hovered by the pointer takes the usual click-through lock (the panel's <see cref="WindowBehaviour"/>, or the
    /// host's: <see cref="Hovered"/>), which keeps the flight keys. A submenu entry (<see cref="MenuEntry.Sub"/>) opens a panel beside
    /// it, drawn the same way (<see cref="MenuPopup"/>).
    /// </summary>
    public static class ContextMenus
    {
        /// <summary>The menu: its entries, its close rules, its last close reason (for tests and the agent bridge).</summary>
        public static readonly MenuModel Model = new MenuModel();

        // the open menu drawn: its panel, its entries' buttons (interactable from the part props' Disabled), and its open submenus'
        static MenuPopup popup;

        /// <summary>The trigger the open menu belongs to (null: none open).</summary>
        public static ContextMenuTrigger Trigger { get; private set; }

        /// <summary>The open menu's panel (null: none open): its box, its scale.</summary>
        public static RectTransform Panel => popup?.Panel;

        /// <summary>The open menu's layer on the popup stack (null: none open).</summary>
        public static PopupLayer Layer => popup?.Layer;

        /// <summary>Where the open menu was placed (canvas units of its overlay).</summary>
        public static PopupPlacement Placement => popup != null ? popup.Placement : default(PopupPlacement);

        /// <summary>The open menu's row of each entry, by entry index (null for a separator; a caption's is its label's object).</summary>
        public static IReadOnlyList<GameObject> Rows => popup != null ? popup.Rows : NoRows;

        /// <summary>The open menu's button of each entry, by entry index (null where the entry is no action).</summary>
        public static IReadOnlyList<Button> Buttons => popup != null ? popup.Buttons : NoButtons;

        /// <summary>The open menu's open submenu, drawn (null: none).</summary>
        internal static MenuPopup Submenu => popup?.Child;

        /// <summary>The overlay canvas's rect, the space of <see cref="Placement"/> (null: none open).</summary>
        public static RectTransform CanvasRect => popup?.CanvasRect;

        /// <summary>Whether the pointer is over the open menu or its submenu (a host that owns the click-through lock reads it).</summary>
        public static bool Hovered => popup != null && popup.Hovered;

        /// <summary>For tests: the pointer's screen position, instead of the mouse's, for the leave and press rules (null: the mouse).</summary>
        public static Vector2? PointerOverride;

        /// <summary>How many menus opened since the game started (for tests).</summary>
        public static int OpenCount { get; private set; }

        static readonly GameObject[] NoRows = new GameObject[0];
        static readonly Button[] NoButtons = new Button[0];
        static int openedFrame = -1;
        static bool hooked;

        static double Now => Time.unscaledTime;

        /// <summary>Opens <paramref name="t"/>'s menu at screen point <paramref name="screen"/>, for the program; false when it has no action.</summary>
        public static bool Open(ContextMenuTrigger t, Vector2 screen) => Open(t, screen, KodeWindow.Source(ChangeSource.Program));

        /// <summary>
        /// Opens <paramref name="t"/>'s menu at screen point <paramref name="screen"/>; <paramref name="source"/> is the gesture that
        /// opened it (the model's <see cref="MenuModel.OpenChanged"/>). False when it has no action.
        /// </summary>
        public static bool Open(ContextMenuTrigger t, Vector2 screen, ChangeSource source)
        {
            if (t == null || !t.isActiveAndEnabled) return false;
            if (!hooked)
            {
                hooked = true;
                Model.Closed += _ => Teardown();
                var go = new GameObject("KodeKit.ContextMenus");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<Driver>();
            }
            List<MenuEntry> entries;
            try
            {
                entries = t.Entries?.Invoke();
            }
            catch (Exception e)
            {
                KodeLog.Error("a context menu's entries threw; the menu doesn't open:", e);
                return false;
            }
            string label = t.Label?.Invoke();
            Model.Label = label;
            if (!Model.Open(t, entries, Now, source)) return false;
            OpenCount++;
            Trigger = t;
            openedFrame = Time.frameCount;
            Build(t, screen);
            return true;
        }

        /// <summary>Closes the open menu (its host's close: <see cref="MenuClose.Program"/>).</summary>
        public static void Close() => Model.Close(MenuClose.Program);

        /// <summary>Picks entry <paramref name="index"/> of the open menu as a click on it does (for tests and the agent bridge).</summary>
        public static bool Pick(int index) => Model.Pick(index, KodeWindow.Pointer);

        internal static void OwnerGone(ContextMenuTrigger t)
        {
            if (t == null || t != Trigger || !Model.IsOpen) return;
            if (Layer != null && Layer.IsOpen) Layer.Dismiss(PopupDismiss.OwnerClosed);
            else Model.Close(MenuClose.OwnerClosed);
        }

        static void Build(ContextMenuTrigger t, Vector2 screen)
        {
            popup = new MenuPopup(Model, t.transform, t.GetComponentInParent<WindowBehaviour>(), null, "ContextMenu") { Order = OrderFor(t) };
            Canvas root = Overlay.RootFor(t);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.transform, screen, Displays.CameraOf(root), out Vector2 local);
            // below-right of the pointer (a point anchor), flipped above or left when there is no room, kept on screen
            popup.Build(new FrameBox(local.x, local.y, local.x, local.y), PopupSide.Below, PopupAlign.Start, null, t.gameObject);
        }

        /// <summary>
        /// The sorting order of the menu of <paramref name="t"/>: <see cref="Overlay.MenuOrder"/>, or one above its own canvas when that
        /// draws over it (a trigger in a dialog, at <see cref="Overlay.DialogOrder"/>), so the menu is never under its owner.
        /// </summary>
        internal static int OrderFor(Component t)
        {
            Canvas own = t != null ? t.GetComponentInParent<Canvas>() : null;
            Canvas root = Overlay.RootFor(t);
            if (own == null || root == null || !own.overrideSorting) return Overlay.MenuOrder;
            // own's order holds this copy's offset already (Overlay.Setup adds it again)
            return Mathf.Max(Overlay.MenuOrder, own.sortingOrder - root.sortingOrder - KodeKitHost.OverlayOrderOffset + 1);
        }

        // a point of the open menu's display in its canvas's units
        static Vector2 Local(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRect, screen, popup.Camera, out Vector2 local);
            return local;
        }

        static void Teardown()
        {
            MenuPopup p = popup;
            popup = null;
            p?.Teardown();
            Trigger = null;
        }

        static bool AnyMouseDown()
        {
            for (int b = 0; b < 7; b++)
                if (Input.GetMouseButtonDown(b)) return true;
            return false;
        }

        /// <summary>Feeds the open menu the pointer, the presses and the keys, once a frame.</summary>
        sealed class Driver : MonoBehaviour
        {
            void Update()
            {
                if (!Model.IsOpen || popup == null || CanvasRect == null) return;
                if (Trigger == null || !Trigger.isActiveAndEnabled)
                {
                    OwnerGone(Trigger);
                    if (Model.IsOpen) Model.Close(MenuClose.OwnerClosed);
                    return;
                }
                // the right-click that opened it went down frames ago; nothing of this frame is about the new menu yet
                if (Time.frameCount == openedFrame) return;
                // its window was rescaled (MechJeb's UI scale): drawn at the new scale, placed again at the same point
                popup.Rescale();

                // the pointer on the menu's display; on another one it is away from the menu (a press there is outside it)
                Vector2 screen = PointerOverride ?? (Displays.On(Input.mousePosition, CanvasRect, out Vector2 on) ? on : Displays.Away);
                Vector2 local = Local(screen);
                bool mouse = AnyMouseDown();
                // a press outside: the popup stack closes the menu (the top layer); the press goes on to what is under it
                if (mouse && !popup.Holds(local.x, local.y))
                {
                    Popups.Layers.OutsidePress(local.x, local.y);
                    if (!Model.IsOpen) return;
                    Model.Press(local.x, local.y);
                    return;
                }
                // a key (any but a mouse button): the menu closes, and the key is left to whatever reads it; Escape closes it as the popup
                // layer's Escape (the reason Escape), the others as a key press
                if (Input.anyKeyDown && !mouse)
                {
                    if (!(KeyboardScope.EscapeWentDown && popup.DismissEscape())) Model.KeyDown();
                    return;
                }
                popup.Repaint();
                popup.Hover(screen, local, Now);
                Model.PointerAt(local.x, local.y, Now);
            }
        }
    }
}
