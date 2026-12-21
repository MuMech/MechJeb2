using System.Collections.Generic;
using KodeKit.Agent;
using KSP.Localization;

namespace MuMech.UI
{
    /// <summary>
    /// The menu's windows for a web page served by the agent bridge, which draws its own menu from them: GET /windows lists them
    /// (as the game's menu does, grouped by task), POST /windows/open?id=&lt;id&gt;&amp;open=true|false opens or closes one. A window
    /// opened here is shown only in the page (<see cref="DisplayModule.WebOnly"/>), so the page's menu never opens one on the game's
    /// screen, and needs no game menu open. Each window's <c>id</c> is the one the snapshot gives it.
    /// </summary>
    internal static class WebMenu
    {
        static System.Func<MechJebCore> core;
        static object owner;
        static bool added;

        /// <summary>The scene's host gives the core it shows; the routes are added once, for every scene.</summary>
        public static void Start(object host, System.Func<MechJebCore> current)
        {
            owner = host;
            core = current;
            if (added) return;
            added = true;
            AgentServer.AddRoute("/windows", false, List);
            AgentServer.AddRoute("/windows/open", true, Open);
            AgentServer.AddRoute("/windows/webonly", true, WebOnly);
        }

        /// <summary>The host is gone: no core until the next scene's (a host destroyed after the next one started changes nothing).</summary>
        public static void Stop(object host)
        {
            if (owner != host) return;
            owner = null;
            core = null;
        }

        /// <summary>The snapshot's id of the module's window (<see cref="KodeView"/>'s AgentName).</summary>
        static string IdOf(DisplayModule m) => m is MechJebModuleCustomInfoWindow w ? "CustomInfoWindow:" + w.id : m.GetType().Name;

        // the menu's windows; with all, the ones shown on the game's screen only too (listed as such, never opened from the page)
        static IEnumerable<DisplayModule> Listed(MechJebCore c, bool all = false)
        {
            foreach (DisplayModule m in c.GetDisplayModules(MechJebModuleMenu.DisplayOrder.instance))
                if (MenuView.InMenu(m) && (all || KodeView.CanBeWebOnlyFor(m)))
                    yield return m;
        }

        // an open window the page can close or move: the menu's, and one opened from another window (Waypoint Help from Rover's "?"),
        // which the menu doesn't list
        static IEnumerable<DisplayModule> OpenOnes(MechJebCore c, bool webOnlyCapable)
        {
            foreach (DisplayModule m in c.GetDisplayModules(MechJebModuleMenu.DisplayOrder.instance))
                if (m.Enabled && (MenuView.InMenu(m) || KodeView.CanBeWebOnlyFor(m)) && (!webOnlyCapable || KodeView.CanBeWebOnlyFor(m)))
                    yield return m;
        }

        static string Answer(DisplayModule m, string id) =>
            new JsonWriter().Open().Prop("version", UiAgent.Version).Prop("id", id).Prop("open", m.Enabled)
                .Prop("webOnly", m.Enabled && m.WebOnly).Close().ToString();

        static string Err(string m) => new JsonWriter().Open().Prop("version", UiAgent.Version).Prop("error", m).Close().ToString();

        static string List(IDictionary<string, string> query, string body)
        {
            MechJebCore c = core?.Invoke();
            var j = new JsonWriter().Open().Prop("version", UiAgent.Version);
            j.OpenArray("groups");
            foreach (string k in MenuView.GroupKeys) j.Value(Localizer.Format(k));
            j.CloseArray();
            j.OpenArray("windows");
            if (c != null)
                foreach (DisplayModule m in Listed(c, true))
                {
                    j.Open().Prop("id", IdOf(m)).Prop("name", m.GetName()).Prop("group", MenuView.Group(m)).Prop("open", m.Enabled)
                        .Prop("webOnly", m.Enabled && m.WebOnly);
                    // a window shown on the game's screen only (its view doesn't build headless): listed, not openable here
                    if (!KodeView.CanBeWebOnlyFor(m)) j.Prop("gameOnly", true);
                    j.Close();
                }
            j.CloseArray();
            return j.Close().ToString();
        }

        static string Open(IDictionary<string, string> query, string body)
        {
            MechJebCore c = core?.Invoke();
            if (c == null) return Err("no MechJeb on the active vessel");
            if (!query.TryGetValue("id", out string id) || string.IsNullOrEmpty(id)) return Err("id: a window's id from GET /windows");
            bool open = !query.TryGetValue("open", out string o) || o != "false";
            foreach (DisplayModule m in open ? Listed(c) : OpenOnes(c, false))
            {
                if (IdOf(m) != id) continue;
                if (open)
                {
                    // shown only in the page; a window already open on the game's screen stays there
                    if (!m.Enabled) m.WebOnly = true;
                    m.Enabled = true;
                }
                else m.Enabled = false; // closing clears WebOnly (KodeHost)

                return Answer(m, id);
            }

            return Err("no window " + id + " in the menu");
        }

        /// <summary>
        /// POST /windows/webonly?id=&lt;id&gt;&amp;on=true|false: an open window shown in the page only ("web only"), or on the game's
        /// screen again ("show in game"). The window stays open either way.
        /// </summary>
        static string WebOnly(IDictionary<string, string> query, string body)
        {
            MechJebCore c = core?.Invoke();
            if (c == null) return Err("no MechJeb on the active vessel");
            if (!query.TryGetValue("id", out string id) || string.IsNullOrEmpty(id)) return Err("id: a window's id from GET /windows");
            bool on = !query.TryGetValue("on", out string o) || o != "false";
            foreach (DisplayModule m in Listed(c))
            {
                if (IdOf(m) != id) continue;
                if (!m.Enabled) return Err(id + " is closed: open it first");
                m.WebOnly = on;
                return Answer(m, id);
            }

            // an open window the menu doesn't list
            foreach (DisplayModule m in OpenOnes(c, true))
            {
                if (IdOf(m) != id) continue;
                m.WebOnly = on;
                return Answer(m, id);
            }

            foreach (DisplayModule m in c.GetDisplayModules(MechJebModuleMenu.DisplayOrder.instance))
                if (IdOf(m) == id && !m.Enabled && KodeView.CanBeWebOnlyFor(m))
                    return Err(id + " is closed: open it first");
            return Err("no window " + id + " that can be shown in the page only");
        }
    }
}
