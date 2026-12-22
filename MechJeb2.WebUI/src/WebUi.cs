using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using KodeKit.Agent;
using UnityEngine;

namespace MuMech.WebUI
{
    /// <summary>
    /// Serves the web page (web/, compiled in) at <see cref="Prefix"/> on the agent bridge, once, when the game starts. The page
    /// reads the windows through the bridge's diff snapshot, with the bridge's token, which it takes from its URL's fragment
    /// (<c>http://127.0.0.1:&lt;port&gt;/ui/#token=…</c>) or asks for. The files are served whether or not the bridge runs; with it off
    /// (the default), nothing listens and nothing changes. The player turns it on in the Web UI window (<see cref="WebServer"/>).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class WebUi : MonoBehaviour
    {
        public const string Prefix = "/ui";

        // read once on the main thread, then only read on the bridge's workers
        static Dictionary<string, byte[]> files;

        void Awake()
        {
            files = Load(typeof(WebUi).Assembly);
            AgentServer.ServeFiles(Prefix, File);
            string port = AgentServer.PortArgument(Environment.GetCommandLineArgs());
            if (!string.IsNullOrEmpty(port))
                Debug.Log("[MechJeb2.WebUI] " + files.Count + " files at http://127.0.0.1:" + port + Prefix + "/ (the token: PluginData/agent-token)");
            Destroy(gameObject);
        }

        /// <summary>The page's files, by the path the page asks for ("index.html", "uisdk/web/button.js"), from the resources named web/&lt;path&gt;.</summary>
        public static Dictionary<string, byte[]> Load(Assembly assembly)
        {
            var d = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (string name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith("web/", StringComparison.Ordinal)) continue;
                using (Stream s = assembly.GetManifestResourceStream(name))
                using (var m = new MemoryStream())
                {
                    s.CopyTo(m);
                    // msbuild names a file in a subfolder with its folder's backslashes (web/uisdk\web\button.js)
                    d[name.Substring(4).Replace('\\', '/')] = m.ToArray();
                }
            }
            return d;
        }

        static byte[] File(string path, out string contentType)
        {
            if (path.Length == 0) path = "index.html";
            contentType = ContentType(path);
            return contentType != null && files.TryGetValue(path, out byte[] b) ? b : null;
        }

        /// <summary>The content type of a page file by its extension; null for one the page doesn't have.</summary>
        public static string ContentType(string path)
        {
            switch (Path.GetExtension(path))
            {
                case ".html": return "text/html; charset=utf-8";
                case ".js": return "text/javascript; charset=utf-8";
                case ".css": return "text/css; charset=utf-8";
                default: return null;
            }
        }
    }
}
