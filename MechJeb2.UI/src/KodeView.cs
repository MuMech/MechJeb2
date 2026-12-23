using KodeKit;
using KodeKit.Headless;
using KodeUI;
using KSP.Localization;
using TMPro;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// Marks a KodeView as the new-UI window of a DisplayModule type. The view needs a public constructor
    /// taking that module; KodeHost finds every marked view by reflection.
    /// </summary>
    [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true)]
    public class KodeViewForAttribute : System.Attribute
    {
        public readonly System.Type Module;
        public KodeViewForAttribute(System.Type module) => Module = module;

        /// <summary>
        /// The view builds into a headless window (<see cref="KodeWindow.HeadlessSpec"/>) as well as a drawn one: every factory it calls
        /// has a headless form. Shown only in a web page (<see cref="KodeView.CanBeWebOnly"/>), such a window has no uGUI object.
        /// </summary>
        public bool Headless { get; set; }
    }

    /// <summary>
    /// A KodeKit window for one DisplayModule. The module stays the source of truth for open/closed (Enabled),
    /// position (WindowVector in flight, WindowVectorEditor in the editor, in IMGUI units / GuiUtils.Scale), screen
    /// (WindowScreen, WindowScreenEditor: 1 is the main screen, 2 SideView's) and position on screen 2 (WindowVector2,
    /// WindowVector2Editor), window lock and persistence; the view only draws it.
    /// </summary>
    public abstract class KodeView
    {
        public readonly DisplayModule Module;
        public KodeWindow Window { get; private set; }
        /// <summary>Shown on the game's screen (not hidden, and not shown only in a web page).</summary>
        public bool Visible => Window != null && !IsHeadless && Window.Root.gameObject.activeSelf && !InWebOnly;

        /// <summary>Built headless (<see cref="BuildHeadless"/>): shown only in a web page, with no uGUI object.</summary>
        public bool IsHeadless => Window != null && Window.IsHeadlessWindow;

        /// <summary>Set when the window's structure must change; the host destroys and rebuilds the view.</summary>
        public bool RebuildRequested { get; protected set; }

        protected KodeView(DisplayModule module) => Module = module;

        protected abstract float MinWidth { get; }

        /// <summary>
        /// The window's name in every language for the agent bridge (<see cref="KodeWindow.ModuleName"/>): the module's type name. A view
        /// whose module type has several windows names each its own way.
        /// </summary>
        protected virtual string AgentName => Module.GetType().Name;

        /// <summary>Add the window's contents (called once).</summary>
        protected abstract void BuildContents(KodeWindow w);

        /// <summary>Per-frame model work of the module (runs before the bindings).</summary>
        protected virtual void BeforeSync() { }

        /// <summary>The last Build's cost in ms: creating the window's contents, and the canvas update that lays it out (for tests).</summary>
        public static double LastContentsMs, LastCanvasMs;

        // timestamps rather than a Stopwatch object: no allocation per build for numbers only tests read
        static double MsSince(long start) => (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        public void Build(RectTransform canvas)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Window = new KodeWindow(canvas, Module.GetName(), MinWidth, Vector2.zero);
            Window.ModuleName = AgentName;
            Window.OnClose = () => Module.Enabled = false;
            Window.Edited = () => Module.Dirty = true;
            // the screen it is built on: 1 for a window saved on 2 while SideView has no canvas, whose saved screen stays 2
            Screen = SideViewScreen.ScreenOf(canvas);
            BuildContents(Window);
            AddPlaceButton(Window);
            builtOverlay = Module.IsOverlay;
            if (builtOverlay) MakeOverlay();
            // the description drops what a view destroyed while building (gone by the first sync, Destroy being deferred)
            bool pruned = false;
            Window.AddSync(() =>
            {
                if (pruned) return;
                pruned = true;
                Window.PruneSpec();
            });
            LastContentsMs = MsSince(start);
            start = System.Diagnostics.Stopwatch.GetTimestamp();
            Canvas.ForceUpdateCanvases();
            LastCanvasMs = MsSince(start);
            ApplyScale();
            Vector4 v = StoredPosition;
            Window.Behaviour.SetImguiPosition(new Vector2(v.x, v.y), GuiUtils.Scale);
            Window.Behaviour.Moved = _ => StorePosition();
            Window.Behaviour.BringToFront();
            // rebuilt while one of its fields was being edited: that field keeps the keyboard and the edit
            KodeKit.Headless.FocusOutcome focus = Window.RecoverFocus(Module);
            if (focus != KodeKit.Headless.FocusOutcome.None)
                Debug.Log($"[MechJeb2.UI] the \"{Module.GetName()}\" window was rebuilt during an edit: {focus}");
        }

        /// <summary>
        /// Builds the window headless (<see cref="KodeWindow.HeadlessSpec"/>), for a web page only: the same <see cref="BuildContents"/>
        /// records its nodes, models and syncs, with no uGUI object. A factory with no headless form throws
        /// <see cref="System.NotSupportedException"/>, naming itself; the half-built window is let go first.
        /// </summary>
        public void BuildHeadless()
        {
            Window = KodeWindow.HeadlessSpec(Module.GetName());
            Window.ModuleName = AgentName;
            Window.OnClose = () => Module.Enabled = false;
            Window.Edited = () => Module.Dirty = true;
            try
            {
                BuildContents(Window);
            }
            catch
            {
                Window.CloseHeadless();
                Window = null;
                throw;
            }
        }

        public void ApplyScale()
        {
            if (Window != null && !IsHeadless) Window.Behaviour.Scale = GuiUtils.Scale;
        }

        /// <summary>
        /// A UI scale change, after KodeHost converted the stored positions to the new scale's units: the window grows or
        /// shrinks about its top-left corner and keeps its place on screen. A shown window stores the place it has, which the
        /// screen clamp may have moved; a hidden one is placed from the stored position when it is shown.
        /// </summary>
        public void Rescale()
        {
            if (Window == null || IsHeadless) return;
            ApplyScale();
            if (Window.Root.gameObject.activeSelf) StorePosition();
        }

        // the module keeps one position per scene and per screen
        Vector4 StoredPosition
        {
            get => Module.WindowVectorOn(Screen);
            set => Module.SetWindowVectorOn(Screen, value);
        }

        /// <summary>The screen the window is on now: 1, KSP's, or 2, SideView's.</summary>
        public int Screen { get; private set; } = 1;

        /// <summary>
        /// The screen the window was last put on, one per scene (DisplayModule.WindowScreenHere): the window is built there, or on
        /// screen 1 while SideView has no canvas.
        /// </summary>
        public int SavedScreen
        {
            get => Module.WindowScreenHere;
            private set => Module.WindowScreenHere = value;
        }

        /// <summary>Where the window is shown now: its screen's number, or <see cref="WindowPlace.Web"/>.</summary>
        public int Place => InWebOnly ? WindowPlace.Web : Screen;

        // where a press on the place button moves it
        int NextPlace => WindowPlace.Next(Place, SideViewScreen.Available, CanBeWebOnly && KodeKit.Agent.AgentServer.ServesPages);

        TMP_Text placeText;
        string placeTooltip;
        int shownPlace, shownNext;

        /// <summary>
        /// The title bar's place button: where the window is, a screen's number or W for the web page, in a 16:9 framed box, like a
        /// small monitor; a press moves the window to the next place there is (<see cref="WindowPlace"/>). Shown only while there is
        /// another one: SideView can hold a canvas, or a page is served. A window saved on screen 2 but built on 1 (SideView's canvas
        /// came later) moves there.
        /// </summary>
        void AddPlaceButton(KodeWindow w)
        {
            UIButton button = w.TitleButton(WindowPlace.Text(Place), MoveOn);
            IPart place = KodeWindow.PartOf(button);
            button.GetComponent<StyledPart>().Part = KodeKit.Headless.StyleParts.TitleBox;
            place.Node.Part = KodeKit.Headless.StyleParts.TitleBox; // the page draws it from its node
            // as tall as the other title-bar buttons (their size is set first, by the theme), 16:9 wide
            var size = button.GetComponent<UnityEngine.UI.LayoutElement>();
            KodeWindow.Styled(button.gameObject, _ => size.minWidth = size.preferredWidth = Mathf.Round(size.preferredHeight * 16f / 9f));
            KodeWindow.NameButton(button, "#MechJeb_NewUI_Label_Screen");
            placeText = button.GetComponentInChildren<TMP_Text>();
            ShowPlace(Place, NextPlace);
            KodeWindow.Tooltip(place, () => placeTooltip);
            w.Visible(place, () => SideViewScreen.Available || CanBeWebOnly && KodeKit.Agent.AgentServer.ServesPages);
            w.AddSync(() =>
            {
                if (SideViewScreen.Available && Screen == 1 && SavedScreen == 2) MoveToScreen(2);
                // the window moved, or SideView or the page came or went
                int now = Place, next = NextPlace;
                if (now != shownPlace || next != shownNext) ShowPlace(now, next);
            });
        }

        void ShowPlace(int place, int next)
        {
            shownPlace = place;
            shownNext = next;
            placeText.text = WindowPlace.Text(place);
            placeTooltip = next == WindowPlace.Web ? Localizer.Format("#MechJeb_NewUI_WebOnly_ToWeb") : Localizer.Format("#MechJeb_NewUI_ScreenMove", next);
        }

        // the place button's press. KodeHost moves the window to the page and back as the module's WebOnly says
        void MoveOn()
        {
            int next = NextPlace;
            if (next == WindowPlace.Web) Module.WebOnly = true;
            else if (InWebOnly)
            {
                // from the page to the first screen, whichever one it was sent from
                Screen = SavedScreen = next;
                Module.WebOnly = false;
            }
            else MoveToScreen(next);
        }

        /// <summary>
        /// Moves the window to <paramref name="screen"/> (1, KSP's, or 2, SideView's) at its stored position there, above the other
        /// windows, and saves that screen. Nothing happens when it is on that screen already, or SideView has no canvas for it, or
        /// only one not sized yet (<see cref="SideViewScreen.Settling" />).
        /// </summary>
        public void MoveToScreen(int screen)
        {
            // a window shown only in the web page has no place on a screen until it comes back
            if (Window == null || screen == Screen || InWebOnly) return;
            RectTransform target = screen == 2 ? SideViewScreen.Canvas : screen == 1 ? SideViewScreen.For(1) : null;
            // SideView's canvas, newly made, doesn't have its display's size yet: the window would land, and be saved, in the wrong place
            if (target == null || screen == 2 && SideViewScreen.Settling) return;
            if (Visible) StorePosition();
            Window.Root.transform.SetParent(target, false);
            Screen = screen;
            SavedScreen = screen;
            Module.Dirty = true;
            Vector4 v = StoredPosition;
            Window.Behaviour.SetImguiPosition(new Vector2(v.x, v.y), GuiUtils.Scale);
            Window.Behaviour.BringToFront();
        }

        // ---- shown only in a web page ----

        /// <summary>
        /// A window that can be shown only in a web page: one with a title bar (not an overlay), other than the menu, which the player
        /// always needs on the game's screen. A view that builds headless (<see cref="KodeViewForAttribute.Headless"/>) is built with
        /// no uGUI object there; any other is built as a hidden uGUI window (<see cref="InWebOnly"/>).
        /// </summary>
        public bool CanBeWebOnly => CanBeWebOnlyFor(Module);

        public static bool CanBeWebOnlyFor(DisplayModule m) => !m.IsOverlay && !(m is MechJebModuleMenu);

        static System.Collections.Generic.HashSet<System.Type> headlessModules;

        /// <summary>Whether the view of <paramref name="module"/> (a DisplayModule type) builds headless (<see cref="KodeViewForAttribute.Headless"/>).</summary>
        public static bool BuildsHeadless(System.Type module)
        {
            if (headlessModules == null)
            {
                headlessModules = new System.Collections.Generic.HashSet<System.Type>();
                foreach (System.Collections.Generic.KeyValuePair<System.Type, KodeViewForAttribute> v in Marked())
                    if (v.Value.Headless) headlessModules.Add(v.Value.Module);
            }
            return module != null && headlessModules.Contains(module);
        }

        /// <summary>
        /// Every view marked [KodeViewFor], with its mark: this assembly's, then those of the loaded assemblies that reference it
        /// (MechJeb2.WebUI's window). An assembly whose types don't load is logged and left out.
        /// </summary>
        internal static System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<System.Type, KodeViewForAttribute>> Marked()
        {
            System.Reflection.Assembly own = typeof(KodeView).Assembly;
            string name = own.GetName().Name;
            var assemblies = new System.Collections.Generic.List<System.Reflection.Assembly> { own };
            foreach (AssemblyLoader.LoadedAssembly loaded in AssemblyLoader.loadedAssemblies)
                if (loaded.assembly != own && System.Array.Exists(loaded.assembly.GetReferencedAssemblies(), r => r.Name == name))
                    assemblies.Add(loaded.assembly);
            foreach (System.Reflection.Assembly assembly in assemblies)
            {
                System.Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException e)
                {
                    Debug.LogError("[MechJeb2.UI] the views of " + assembly.GetName().Name + " could not be read: " + e.Message);
                    continue;
                }
                foreach (System.Type t in types)
                {
                    if (t.IsAbstract || !typeof(KodeView).IsAssignableFrom(t)) continue;
                    foreach (KodeViewForAttribute a in t.GetCustomAttributes(typeof(KodeViewForAttribute), false))
                        yield return new System.Collections.Generic.KeyValuePair<System.Type, KodeViewForAttribute>(t, a);
                }
            }
        }

        /// <summary>
        /// The window is shown only in a web page: built headless (<see cref="IsHeadless"/>), or, for a view that doesn't build headless
        /// or whose headless build failed, built and updated as a shown window, so the agent bridge reads and drives it, but moved under a holder whose canvas draws
        /// nothing and takes no pointer (<see cref="WebOnlyHolder"/>).
        /// </summary>
        public bool InWebOnly
        {
            get => inWebOnly || IsHeadless;
            private set => inWebOnly = value;
        }

        bool inWebOnly;

        /// <summary>
        /// Shows the window only in the web page, or on the game's screen again. In the page, it is under a holder on its own canvas
        /// with a disabled <see cref="Canvas"/>: its objects stay active, laid out and updated (the bridge reads them as a shown
        /// window's), while nothing of it is drawn and no click reaches it.
        /// </summary>
        public void SetWebOnly(bool webOnly)
        {
            if (Window == null || IsHeadless || webOnly == InWebOnly) return;
            RectTransform home = SideViewScreen.For(Screen);
            if (webOnly && Visible) StorePosition();
            InWebOnly = webOnly;
            Window.ShownInPageOnly = webOnly;
            Window.Root.transform.SetParent(webOnly ? WebOnlyHolder(home) : home, false);
            if (!webOnly)
            {
                Vector4 v = StoredPosition;
                Window.Behaviour.SetImguiPosition(new Vector2(v.x, v.y), GuiUtils.Scale);
                Window.Behaviour.BringToFront();
            }
        }

        const string WebOnlyHolderName = "MechJebWebOnly";

        /// <summary>
        /// The holder of the windows shown only in a web page, one per canvas: stretched over it, so a window keeps its size and
        /// place, on the UI layer, with its own canvas disabled, which draws nothing and leaves its graphics out of the canvas's
        /// raycaster.
        /// </summary>
        static RectTransform WebOnlyHolder(RectTransform canvas)
        {
            Transform found = canvas.Find(WebOnlyHolderName);
            if (found != null) return (RectTransform)found;
            var go = new GameObject(WebOnlyHolderName, typeof(RectTransform)) { layer = canvas.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(canvas, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.AddComponent<Canvas>().enabled = false;
            return rt;
        }

        void StorePosition()
        {
            Vector2 p = Window.Behaviour.GetImguiPosition(GuiUtils.Scale);
            Vector4 old = StoredPosition;
            StoredPosition = new Vector4(p.x, p.y, old.z, old.w);
            Module.Dirty = true;
        }

        /// <summary>
        /// Shows or hides the window. <paramref name="opened"/>: the player (or the menu, a shortcut, the palette) opened it, rather
        /// than the UI being shown again (F2, a scene change): it comes above the other windows.
        /// </summary>
        public void SetVisible(bool visible, bool opened = false)
        {
            // a headless window is shown in the page while it exists (the host lets it go when it closes)
            if (IsHeadless) return;
            if (visible && opened) Window.Behaviour.BringToFront();
            if (Window.Root.gameObject.activeSelf == visible) return;
            // shown again: the window may have been moved meanwhile (in IMGUI, or by code), so take the stored position
            if (visible)
            {
                Vector4 v = StoredPosition;
                Window.Behaviour.SetImguiPosition(new Vector2(v.x, v.y), GuiUtils.Scale);
            }
            Window.Root.gameObject.SetActive(visible);
        }

        bool builtOverlay;

        /// <summary>The background of the window in overlay mode (DisplayModule.IsOverlay): transparent unless overridden.</summary>
        protected virtual Color OverlayBackground => new Color(0, 0, 0, 0);

        /// <summary>
        /// Overlay mode, like IMGUI's: no title bar or close button, the background in OverlayBackground, dragged by
        /// any empty part of the window.
        /// </summary>
        void MakeOverlay()
        {
            Window.TitleRow.gameObject.SetActive(false);
            Window.NodeOf(Window.TitleRow.gameObject)?.AddVisible(() => false); // an overlay is built again when it stops being one
            Window.BodyDrag.Enabled = () => true; // IMGUI overlays drag anywhere, whatever the titlebar setting
            UnityEngine.UI.Image bg = Window.Root.BackGround;
            void Paint()
            {
                bg.sprite = null;
                bg.color = OverlayBackground;
            }
            Paint();
            Window.Behaviour.AddRestyle(Paint);
            Window.AddSync(() =>
            {
                if (bg.color != OverlayBackground) Paint(); // the editor's colour picker changes it live
            });
        }

        /// <summary>The window lets the pointer through to what's under it. Only the editor can turn this off again.</summary>
        protected virtual bool ClickThrough => false;

        CanvasGroup clickThroughGroup;

        void ApplyClickThrough()
        {
            if (clickThroughGroup == null)
            {
                if (!ClickThrough) return;
                clickThroughGroup = Window.Root.gameObject.AddComponent<CanvasGroup>();
            }
            clickThroughGroup.blocksRaycasts = !ClickThrough;
        }

        bool beforeSyncFailed;

        public void Sync()
        {
            if (!IsHeadless)
            {
                if (Module.IsOverlay != builtOverlay) RebuildRequested = true;
                Window.Behaviour.Draggable = !Module.WindowLocked;
                ApplyClickThrough();
            }
            // when the view's own per-frame work throws, the window's bindings still run (each isolated by KodeWindow.Sync)
            try
            {
                BeforeSync();
            }
            catch (System.Exception e)
            {
                if (!beforeSyncFailed)
                {
                    beforeSyncFailed = true;
                    Debug.LogError($"[MechJeb2.UI] the update of the \"{Module.GetName()}\" window threw (logged once, its bindings still update):");
                    Debug.LogException(e);
                }
            }
            Window.Sync();
        }

        /// <summary>
        /// Destroys the window. <paramref name="rebuilding"/>: the host builds this module's window again (a rebuild, a language or
        /// layout switch), so a field being edited keeps its edit for the rebuilt window; otherwise (closed, a vessel switch, the
        /// modules recreated) the edit ends with the window, as a focus loss, while its view and module are still there.
        /// </summary>
        public void Destroy(bool rebuilding = false)
        {
            // the undo stack leaves the history now: Object.Destroy is deferred to the end of the frame, and a history undo in
            // between would write through this view's setters
            Window?.Undo?.Detach();
            // a field being edited: its edit waits for the window built again for this module, or ends now
            if (rebuilding) Window?.RememberFocus(Module);
            else Window?.EndFocusedEdit();
            // a headless window has no object: it leaves the bridge's list
            if (IsHeadless) Window.CloseHeadless();
            // on a scene change the window can already be gone when the host is destroyed: Unity's null check covers that
            else if (Window != null && Window.Root != null) Object.Destroy(Window.Root.gameObject);
            Window = null;
            Destroyed();
        }

        /// <summary>After <see cref="Destroy"/>: a view lets go of what it handed its module.</summary>
        protected virtual void Destroyed() { }
    }
}
