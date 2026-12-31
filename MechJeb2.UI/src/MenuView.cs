using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KodeKit;
using KodeKit.Headless;
using KodeUI;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// MechJebModuleMenu in KodeKit: the "MechJeb" button on a screen edge and the panel that slides out of it,
    /// with one toggle per window (green while the window's module is active).
    /// There is no title bar. The panel is the KodeWindow itself, placed every frame by BeforeSync at the position
    /// MechJebModuleMenu.displayedPos gives (so the slide animation, side, column count and hPos/vPos all work as in IMGUI);
    /// while hidden it sits below the screen. The button is a child of the window that ignores its layout and is placed by
    /// MechJebModuleMenu.buttonPos (rotated 90 degrees on the left and right edges). When the window list or the column count
    /// changes the view asks the host for a rebuild (checked twice a second).
    /// </summary>
    [KodeViewFor(typeof(MechJebModuleMenu))]
    public class MenuView : KodeView
    {
        readonly MechJebModuleMenu menu;

        public MenuView(MechJebModuleMenu menu) : base(menu) => this.menu = menu;

        protected override float MinWidth => 200; // colWidth

        const float ButtonHeight = 25;

        // the dev builds' label is longer
        float buttonWidth = 100;

        const string DevPrefix = "Dev #";

        /// <summary>
        /// The edge button's text: "DevJeb #2224" on a dev build (the build workflow stamps "Dev #2224" as the version), else "MechJeb".
        /// </summary>
        internal static string ButtonLabel(string version) =>
            version != null && version.StartsWith(DevPrefix, StringComparison.Ordinal)
                ? "DevJeb #" + version.Substring(DevPrefix.Length)
                : "MechJeb";

        MechJebCore Core => menu.Core;

        // ---- structure ----

        // PSG Solution only while the ascent is a PSG one: under Classic it has nothing to show
        internal static bool InMenu(DisplayModule m) => m.ShowInMenu && !m.TechLocked && m.ShowInCurrentScene &&
                                               !(m is MechJebModulePSGSolutionGraph && m.Core.AscentSettings.AscentType != AscentType.PSG);

        int builtSignature;
        float nextCheck;

        /// <summary>Changes when the toggles to show or the column count change.</summary>
        int Signature()
        {
            unchecked
            {
                int h = menu.columns;
                // a shortcut bound, changed or cleared shows in its entry
                h = h * 31 + KodeKit.Shortcuts.Map.Version;
                h = h * 31 + (KSP.Localization.Localizer.CurrentLanguage?.GetHashCode() ?? 0);
                List<DisplayModule> modules = Core.GetDisplayModules(MechJebModuleMenu.DisplayOrder.instance);
                for (int i = 0; i < modules.Count; i++)
                {
                    DisplayModule m = modules[i];
                    if (!InMenu(m)) continue;
                    h = h * 31 + RuntimeHelpers.GetHashCode(m);
                    // custom windows can be renamed
                    if (m is MechJebModuleCustomInfoWindow) h = h * 31 + (m.GetName()?.GetHashCode() ?? 0);
                }

                return h;
            }
        }

        static KodeWindow.Tone ModuleTone(DisplayModule m)
        {
            try { return m.IsActive() ? KodeWindow.Tone.Good : KodeWindow.Tone.Normal; }
            catch (Exception) { return KodeWindow.Tone.Normal; }
        }

        // the "MechJeb" button on the screen edge
        IPart edge;

        protected override void BuildContents(KodeWindow w)
        {
            IPart r = w.RootPart;
            // IMGUI's menu window is titled "MechJeb <version>", without a close button; the menu places itself, so no dragging
            w.PlacedByHost("MechJeb " + Core.version);
            builtSignature = Signature();
            nextCheck = Time.unscaledTime + 0.5f;

            // the small button at the top left of the panel that closes it when the big button is hidden
            IPart close = KodeWindow.FloatAt(KodeWindow.Button(r, "", menu.ShowHideWindow), new FloatPlace(0, 1, 2, -2) { Width = 16, Height = 16 });
            w.Visible(close, () => menu.HideMenuButton);

            // columns of toggles, the online manual button ends the last one
            List<DisplayModule> modules = Core.GetDisplayModules(MechJebModuleMenu.DisplayOrder.instance);
            GroupedColumns(w, KodeWindow.ColumnsRow(r), modules);
            BuildEdge(w, r);
        }

        /// <summary>The locked-modules note and the "MechJeb" button on the screen edge.</summary>
        void BuildEdge(KodeWindow w, IPart r)
        {
            IPart locked = GuidanceUi.Wrapped(r, "#MechJeb_ModuleAreLocked"); //"Some modules are disabled until you unlock the proper node in the R&D tree or upgrade the tracking station."
            w.Visible(locked, () => Core.someModuleAreLocked);

            // the "MechJeb" button on the edge, "DevJeb #<build>" on a dev build
            // "▲ MechJeb ▲": the arrows are sprites, KSP's fonts have no ▲▼
            string label = ButtonLabel(Core.version);
            buttonWidth = label == "MechJeb" ? 100 : 140;
            edge = KodeWindow.SideArrows(KodeWindow.Button(r, label, menu.ShowHideWindow), ArrowDirection);
            // placed every frame in BeforeSync, not by the layout; its size, like the text inside, scales with the canvas
            KodeWindow.FloatAt(edge, new FloatPlace(0.5f, 0.5f, 0, 0) { Width = buttonWidth, Height = ButtonHeight });
            // a right press starts moving it (MechJebModuleMenu.OnMenuUpdate follows the mouse while it is held)
            KodeWindow.OnRightPress(edge, () =>
            {
                if (!menu.movingButton) menu.movingButton = true;
            });
            w.Visible(edge, () => !menu.HideMenuButton);
        }

        // the way the panel goes at a click: out of its edge while hidden, back into it otherwise
        Sprites.Direction ArrowDirection() =>
            (menu.windowStat == MechJebModuleMenu.WindowStat.HIDDEN) ^
            (menu.windowSide == MechJebModuleMenu.WindowSide.TOP || menu.windowSide == MechJebModuleMenu.WindowSide.LEFT)
                ? Sprites.Direction.Up
                : Sprites.Direction.Down;

        // ---- the windows grouped by task ----

        internal static readonly string[] GroupKeys =
        {
            "#MechJeb_NewUI_MenuLaunch", "#MechJeb_NewUI_MenuManeuvers", "#MechJeb_NewUI_MenuRendezvous", "#MechJeb_NewUI_MenuControl",
            "#MechJeb_NewUI_MenuInfo", "#MechJeb_NewUI_MenuTools"
        };

        /// <summary>The task a window belongs to (an index in GroupKeys), from its module type.</summary>
        internal static int Group(DisplayModule m)
        {
            if (m is MechJebModuleCustomInfoWindow) return 4;
            string n = m.GetType().Name;
            if (n.Contains("Ascent") || n.Contains("PSG") || n.Contains("Landing") || n.Contains("Hoverslam") || n.Contains("Spaceplane") ||
                n.Contains("PlaneAutopilot") || n.Contains("PlaneRoute") || n.Contains("Rover") || n.Contains("Waypoint")) return 0;
            if (n.Contains("Maneuver") || n.Contains("NodeEditor") || n.Contains("Warp") || n.Contains("MapWindow")) return 1;
            if (n.Contains("Rendezvous") || n.Contains("Docking")) return 2;
            if (n.Contains("SmartASS") || n.Contains("SmartRcs") || n.Contains("Translatron") || n.Contains("Attitude") || n.Contains("RCSBalancer") ||
                n.Contains("ThrustWindow")) return 3;
            return 5;
        }

        /// <summary>How many columns the groups take, each whole, with at most <paramref name="step"/> rows a column; the manual button last.</summary>
        static int ColumnsFor(List<DisplayModule>[] groups, int header, int step)
        {
            int columns = 1, inColumn = 0;
            foreach (List<DisplayModule> g in groups)
            {
                if (g.Count == 0) continue;
                int size = g.Count + header;
                if (inColumn > 0 && inColumn + size > step)
                {
                    columns++;
                    inColumn = 0;
                }

                inColumn += size;
            }

            return columns;
        }

        /// <summary>The same toggles under one header per task, the groups in order, split into the menu's columns.</summary>
        void GroupedColumns(KodeWindow w, IPart columns, List<DisplayModule> modules)
        {
            var groups = new List<DisplayModule>[GroupKeys.Length];
            for (int g = 0; g < groups.Length; g++) groups[g] = new List<DisplayModule>();
            foreach (DisplayModule m in modules)
                if (InMenu(m)) groups[Group(m)].Add(m);

            // a group is never split between columns: a column is as tall as its share of the rows, or as the largest group
            int header = KodeWindow.ShowHeaders ? 1 : 0;
            int rows = 2, largest = 0; // the command palette and online manual buttons
            foreach (List<DisplayModule> g in groups)
                if (g.Count > 0)
                {
                    rows += g.Count + header;
                    largest = Math.Max(largest, g.Count + header);
                }

            // whole groups leave gaps at the column ends: a taller column until they fit in the menu's columns
            int step = Math.Max(Mathf.CeilToInt((float)rows / menu.columns), largest);
            while (ColumnsFor(groups, header, step) > Math.Max(menu.columns, 1)) step++;

            IPart column = KodeWindow.Panel(columns);
            int inColumn = 0;
            for (int g = 0; g < groups.Length; g++)
            {
                if (groups[g].Count == 0) continue;
                int size = groups[g].Count + header;
                // the whole group in the next column when it doesn't fit in this one
                if (inColumn > 0 && inColumn + size > step)
                {
                    column = KodeWindow.Panel(columns);
                    inColumn = 0;
                }

                KodeWindow.Header(column, GroupKeys[g]);
                foreach (DisplayModule module in groups[g])
                {
                    DisplayModule m = module;
                    IPart box = w.CheckBox(column, m.GetName(), () => m.Enabled, v => m.Enabled = v, () => ModuleTone(m)); // checkboxes, as proposal 10A
                    ShortcutLabel(w, box, m);
                    if (KodeView.CanBeWebOnlyFor(m)) WebOnlyEntry(w, box, m);
                }

                inColumn += size;
            }
            // the command palette: type to find a window, an autopilot or a node command (a shortcut can open it too, none by default)
            IPart palette = KodeWindow.Button(column, "#MechJeb_NewUI_PaletteMenu", PaletteCommands.Open); //Command palette…
            KodeWindow.ObjectName(palette, "PaletteButton");
            KodeWindow.Tooltip(palette, "#MechJeb_NewUI_PaletteMenu_tooltip");
            KodeWindow.Button(column, "#MechJeb_OnlineManualbutton", () => Application.OpenURL("https://github.com/MuMech/MechJeb2/wiki")); //"Online Manual"
        }

        /// <summary>
        /// A window open in the web page only (<see cref="DisplayModule.WebOnly"/>): its entry is ticked as open, and a "Show in game"
        /// button after it brings it back to the game's screen. Shown only while the bridge serves a page.
        /// </summary>
        static void WebOnlyEntry(KodeWindow w, IPart row, DisplayModule m)
        {
            if (row == null) return;
            IPart show = KodeWindow.Button(row, "#MechJeb_NewUI_WebOnly_ShowInGame", () => m.WebOnly = false); //Show in game
            KodeWindow.Tooltip(show, "#MechJeb_NewUI_WebOnly_ToGame");
            w.Visible(show, () => m.Enabled && m.WebOnly && KodeKit.Agent.AgentServer.ServesPages);
        }

        /// <summary>
        /// The window's keyboard shortcut after its entry, dimmed, when one is bound (Settings > Shortcuts); in the Bad colour when
        /// KSP now reads one of its keys, with the reason in its tooltip.
        /// </summary>
        static void ShortcutLabel(KodeWindow w, IPart row, DisplayModule m)
        {
            KodeKit.Headless.ShortcutBinding b = KodeKit.Shortcuts.Map.Find(WindowShortcuts.IdOf(m));
            if (b == null) return;
            // the check box's part: its row
            if (row == null) return;
            IPart chord = KodeWindow.CatchPointer(KodeWindow.Label(row, KodeKit.Shortcuts.Show(b.Chord)));
            w.ToneText(chord, () => b.Live.Ok ? KodeWindow.Tone.Dim : KodeWindow.Tone.Bad);
            KodeWindow.Tooltip(chord, () => b.Live.Ok
                ? KSP.Localization.Localizer.Format("#MechJeb_NewUI_ShortcutMenuTip")
                : KSP.Localization.Localizer.Format("#MechJeb_NewUI_ShortcutConflict", KodeKit.Shortcuts.Describe(b.Live, b.Chord)));
        }

        // ---- per frame ----

        MechJebModuleMenu.WindowStat lastStat;

        protected override void BeforeSync()
        {
            // before the bindings
            menu.AdvanceAnimation();

            if (Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + 0.5f;
                if (Signature() != builtSignature) RebuildRequested = true;
            }

            // a freshly opening menu goes above the other windows (IMGUI: GUI.depth = -99)
            if (menu.windowStat == MechJebModuleMenu.WindowStat.OPENING && lastStat != MechJebModuleMenu.WindowStat.OPENING)
                Window.Behaviour.BringToFront();
            lastStat = menu.windowStat;

            float scale = GuiUtils.Scale;
            // IMGUI units (screen pixels / MechJeb scale) per local unit
            float k = Window.PixelsPerUnit / scale;
            Vector2 size = Window.LaidOutSize;
            menu.SetMeasuredSize(size.x * k, size.y * k);
            menu.SetButtonSize(buttonWidth * k, ButtonHeight * k);

            // the panel: displayedPos, or just below the screen while hidden (like IMGUI's "so the mouse can't hover it")
            Rect pos = menu.windowStat == MechJebModuleMenu.WindowStat.HIDDEN
                ? new Rect(GuiUtils.ScaledScreenWidth, GuiUtils.ScaledScreenHeight, 0, 0)
                : menu.displayedPos;
            // the screen is the display the menu's canvas is on
            float height = Window.ScreenHeight;
            Window.PlaceAt(new Vector2(pos.x * scale, height - pos.y * scale));

            // the button: buttonPos is in the rotated space of the left and right edges (GUI.matrix = rotate -90 degrees),
            // where a point (x, y) is at the screen position (y, -x)
            Rect bp = menu.buttonPos;
            bool vertical = menu.windowSide == MechJebModuleMenu.WindowSide.LEFT || menu.windowSide == MechJebModuleMenu.WindowSide.RIGHT;
            Rect box = vertical ? new Rect(bp.y, -bp.x - bp.width, bp.height, bp.width) : bp;
            var center = new Vector2((box.x + box.width * 0.5f) * scale, height - (box.y + box.height * 0.5f) * scale);
            Window.PlaceAt(edge, center, vertical ? 90 : 0);
        }

        // ---- the Menu Position item of the Settings window ----

        static readonly string[] sideNames = Enum.GetNames(typeof(MechJebModuleMenu.WindowSide));

        /// <summary>
        /// MechJebModuleMenu's "Menu Position" general info item (MenuPosition) for a KodeKit window: [side] [-] columns [+].
        /// SettingsView can call this instead of hosting the IMGUI item.
        /// </summary>
        public static void BuildMenuPosition(KodeWindow w, IPart parent, MechJebModuleMenu menu)
        {
            IPart row = KodeWindow.Row(parent);
            KodeWindow.Label(row, "#MechJeb_MenuPos"); //Pos:
            MiscViewKit.BoundButton(w, row, () => sideNames[(int)menu.windowSide], menu.CycleSide, null, true);
            KodeWindow.Label(row, "#MechJeb_MenuCol"); //Col
            KodeWindow.Button(row, "-", () => menu.SetColumns(menu.columns - 1));
            IPart count = w.BoundLabel(row, "99", () => InfoText.Int(menu.columns));
            // a label's cell leaves room for longer text, which two digits don't need: just wide enough, centred between the buttons
            KodeWindow.WidthOfTexts(KodeWindow.AlignCenter(count), 2, "99");
            KodeWindow.Button(row, "+", () => menu.SetColumns(menu.columns + 1));
        }
    }
}
