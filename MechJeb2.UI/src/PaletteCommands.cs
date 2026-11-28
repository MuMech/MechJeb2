using System.Collections.Generic;
using KodeKit;
using KodeKit.Headless;
using KSP.Localization;
using UnityEngine;

namespace MuMech.UI
{
    /// <summary>
    /// MechJeb's commands for KodeKit's command palette (<see cref="CommandPalette"/>): every window of the menu (from the shortcuts'
    /// action registry), and in flight MechJeb's flight commands, from the same registry (<see cref="MechJebCommands"/>, which a key
    /// can run too). A command that changes the flight runs only on a second Enter (<see cref="PaletteCommand.Confirm"/>), the first
    /// showing what it will do. A command that can't run now is listed, greyed, with its reason (a locked one "not unlocked yet"); a
    /// command with no meaning now (Disengage while nothing is engaged) is not listed.
    /// <para>The palette opens from the menu's "Command palette" button, or from a keyboard shortcut bound to its action
    /// (<see cref="OpenId"/>, in Settings > Keyboard shortcuts); no key is bound by default.</para>
    /// </summary>
    internal static class PaletteCommands
    {
        /// <summary>The shortcut action that opens the palette.</summary>
        public const string OpenId = "palette:open";

        /// <summary>The core the commands act on (the active vessel's, or the editor ship's); null between scenes.</summary>
        static MechJebCore core;

        static bool registered;

        /// <summary>Once, at the host's start: the "open the palette" action in the shortcuts' registry.</summary>
        public static void Start()
        {
            if (registered) return;
            registered = true;
            Shortcuts.Actions.Add(new UiAction(OpenId, UiActionKind.Command, () => Localizer.Format("#MechJeb_NewUI_Palette"), OpenByKey, () => Shown));
        }

        /// <summary>
        /// Each frame, from the host: the core the commands act on. A palette open when the core changes (a vessel switch, the pod
        /// destroyed) closes, running nothing: its commands were made for the other core. The "open" action goes after the windows
        /// in the shortcuts' list (the windows are registered again whenever the menu's list changes).
        /// </summary>
        public static void Follow(MechJebCore c)
        {
            if (!ReferenceEquals(c, core) && CommandPalette.IsOpen) CommandPalette.Model.Close(PaletteClose.OwnerClosed);
            core = c;
            IReadOnlyList<UiAction> all = Shortcuts.Actions.All;
            if (all.Count < 2 || all[all.Count - 1].Id == OpenId) return;
            UiAction open = Shortcuts.Actions.Find(OpenId);
            if (open == null) return;
            Shortcuts.Actions.Remove(OpenId);
            Shortcuts.Actions.Add(open);
        }

        /// <summary>The host is gone: no core held across the scene change, and the palette closed.</summary>
        public static void Stop()
        {
            core = null;
            if (CommandPalette.IsOpen) CommandPalette.Close();
        }

        static bool Shown =>
            core != null && core.ShowGui && (HighLogic.LoadedSceneIsEditor || core.vessel == FlightGlobals.ActiveVessel && core.part.State != PartStates.DEAD);

        /// <summary>Opens the palette on the commands of now, from the menu's button (a click, or the source a host imposes).</summary>
        public static void Open() => Open(KodeWindow.Pointer);

        // the shortcut's action: a key press (or the source a host imposes)
        static void OpenByKey() => Open(KodeWindow.Source(ChangeSource.Keyboard));

        /// <summary>Opens the palette on the commands of now; <paramref name="source"/> is the gesture that opened it.</summary>
        public static void Open(ChangeSource source)
        {
            if (core == null) return;
            texts.Clear();
            MechJebCommands.ForgetTexts();
            CommandPalette.Open(Commands(), source);
        }

        /// <summary>
        /// Every command, in the order an empty query lists them: the flight commands first (the registry's, <see cref="MechJebCommands"/>:
        /// the autopilots, the nodes, Translatron, landing, PANIC), which the windows would otherwise push past the first rows, then the
        /// windows. Outside flight only the windows are listed. A row shows the key bound to its command.
        /// </summary>
        public static List<PaletteCommand> Commands()
        {
            var list = new List<PaletteCommand>();
            Flight(list);
            Windows(list);
            return list;
        }

        // a flight command of the registry as a palette row: listed while it has a meaning, greyed with its reason while it can't run,
        // run on a second Enter (each changes the flight)
        static void Flight(List<PaletteCommand> list)
        {
            IReadOnlyList<UiAction> actions = Shortcuts.Actions.All;
            for (int i = 0; i < actions.Count; i++)
            {
                UiAction a = actions[i];
                if (!MechJebCommands.IsFlightCommand(a)) continue;
                string id = a.Id;
                var c = new PaletteCommand(id, () => a.Label, a.SearchKey, s => a.Run())
                    .ListedWhen(() => a.Listed)
                    .When(() => a.Available, () => a.Reason)
                    .Tagged(() => a.Tag)
                    .Hinted(() => Shortcuts.HintOf(id));
                if (a.ChangesFlight) c.Confirm(() => a.Preview);
                list.Add(c);
            }
        }

        // the texts read once per opening (a row's tag is asked at every keystroke; a language switch shows at the next opening)
        static readonly Dictionary<string, string> texts = new Dictionary<string, string>();

        static string L(string key)
        {
            if (!texts.TryGetValue(key, out string s)) texts[key] = s = Localizer.Format(key);
            return s;
        }

        // ---- windows ----

        static DisplayModule Find(string id)
        {
            if (core == null) return null;
            List<DisplayModule> modules = core.GetDisplayModules(MechJebModuleMenu.DisplayOrder.instance);
            for (int i = 0; i < modules.Count; i++)
                if (WindowShortcuts.IdOf(modules[i]) == id) return modules[i];
            return null;
        }

        // the language-independent name a window is also found by: its module's type name without MechJebModule, or a custom window's name
        static string WindowKey(string id)
        {
            if (id.StartsWith("window:custom:")) return id.Substring("window:custom:".Length);
            string n = id.StartsWith("window:") ? id.Substring("window:".Length) : id;
            return n.StartsWith("MechJebModule") ? n.Substring("MechJebModule".Length) : n;
        }

        static void Windows(List<PaletteCommand> list)
        {
            IReadOnlyList<UiAction> actions = Shortcuts.Actions.All;
            for (int i = 0; i < actions.Count; i++)
            {
                UiAction a = actions[i];
                if (a.Kind != UiActionKind.ToggleWindow) continue;
                string id = a.Id;
                // the module found once per opening: the palette asks whether it is listed twice a second, and a search by id makes strings
                DisplayModule m = Find(id);
                if (m == null) continue;
                list.Add(new PaletteCommand(id, () => a.Label, WindowKey(id), s => a.Run())
                    .ListedWhen(() => Shown && WindowShortcuts.InMenu(m))
                    .Tagged(() => L(m.Enabled ? "#MechJeb_NewUI_PaletteTagClose" : "#MechJeb_NewUI_PaletteTagOpen"))
                    .Hinted(() => Shortcuts.HintOf(id)));
            }
        }
    }
}
