using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using KSP.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace MuMech
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    internal class InstallChecker : MonoBehaviour
    {
        protected void Start()
        {
            var assemblies = AssemblyLoader.loadedAssemblies
               .Where(a => a.assembly.GetName().Name == Assembly.GetExecutingAssembly().GetName().Name)
               .Where(a => a.url != "MechJeb2/Plugins")
               .ToList();
            if (assemblies.Any())
            {
                IEnumerable<string> badPaths = assemblies.Select(a => a.path).Select(p =>
                    Uri.UnescapeDataString(new Uri(Path.GetFullPath(KSPUtil.ApplicationRootPath)).MakeRelativeUri(new Uri(p)).ToString()
                       .Replace('/', Path.DirectorySeparatorChar)));
                PopupDialog.SpawnPopupDialog(
                    new MultiOptionDialog("InstallCheckerA",
                        null, Localizer.Format("#MechJeb_InstallCheckA_title"), //"Incorrect MechJeb2 Installation"
                        HighLogic.UISkin,
                        new Rect(0.5f, 0.5f, 100f, 100f),
                        new DialogGUIContentSizer(ContentSizeFitter.FitMode.PreferredSize, ContentSizeFitter.FitMode.MinSize),
                        new DialogGUILabel(Localizer.Format("#MechJeb_InstallCheckA_msg") +
                            string.Join("\n",
                                badPaths
                                   .ToArray())), //"MechJeb2 has been installed incorrectly and will not function properly.\nAll MechJeb2 files should be located in KSP like this \n<KSP>\n\tGameData\n\t\tMechJeb2\n\t\t\tParts\n\t\t\tPlugins\n\nDo not move any files from inside the MechJeb2 folder.\n\nIncorrect path(s):\n"
                        new DialogGUIButton("OK", () => { }, true)
                    ), false, HighLogic.UISkin);
            }

            assemblies = AssemblyLoader.loadedAssemblies
               .Where(a => a.assembly.GetName().Name == "MechJebMenuToolbar")
               .ToList();
            if (assemblies.Any())
            {
                IEnumerable<string> badPaths = assemblies.Select(a => a.path).Select(p =>
                    Uri.UnescapeDataString(new Uri(Path.GetFullPath(KSPUtil.ApplicationRootPath)).MakeRelativeUri(new Uri(p)).ToString()
                       .Replace('/', Path.DirectorySeparatorChar)));
                PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "InstallCheckerB",
                    Localizer.Format("#MechJeb_InstallCheckB_title"),
                    Localizer.Format("#MechJeb_InstallCheckB_msg") + string.Join("\n", badPaths.ToArray()), "OK", false,
                    HighLogic.UISkin); //"Redundant MechJebMenuToolbar Installation""MechJebMenuToolbar is installed but this version of MechJeb2 already includes support for Blizzy78 Toolbar Plugin.\nPlease delete this dll:\n"
            }

            if (AssemblyLoader.loadedAssemblies.All(a => a.assembly.GetName().Name != "MechJeb2.UI"))
            {
                PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "InstallCheckerC",
                    Localizer.Format("#MechJeb_InstallCheckC_title"), Localizer.Format("#MechJeb_InstallCheckC_msg"), "OK", false,
                    HighLogic.UISkin); //"MechJeb2.UI is missing""MechJeb2.UI.dll is not in GameData/MechJeb2/Plugins."
            }

            CheckBuilds();
        }

        // MechJeb's DLLs share internals, so one left over from another build fails in ways that are hard to trace back to it
        private static void CheckBuilds()
        {
            string build = BuildOf(Assembly.GetExecutingAssembly());
            if (build == null) return; // built by hand, without a stamp

            List<string> others = AssemblyLoader.loadedAssemblies
               .Where(a => a.url == "MechJeb2/Plugins")
               .Select(a => a.assembly)
               .Where(a => a.GetName().Name.StartsWith("MechJeb", StringComparison.Ordinal) || a.GetName().Name == "alglib")
               .Where(a => BuildOf(a) != build)
               .Select(a => $"{a.GetName().Name}.dll: {BuildOf(a) ?? "?"}")
               .ToList();
            if (others.Count == 0) return;

            string list = string.Join("\n", others);
            Debug.LogWarning($"[MechJeb2] MechJeb2.dll is from build {build}, but these are not:\n{list}");
            PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "InstallCheckerD",
                Localizer.Format("#MechJeb_InstallCheckD_title"), Localizer.Format("#MechJeb_InstallCheckD_msg", build) + "\n\n" + list, "OK", false,
                HighLogic.UISkin); //"MechJeb2's files are from different builds""MechJeb2.dll is from build <<1>>, but the files below are not..."
        }

        // the build an assembly was stamped with (MechJebBuild in Directory.Build.targets), or null
        private static string BuildOf(Assembly assembly) =>
            assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false)
               .Cast<AssemblyMetadataAttribute>()
               .FirstOrDefault(a => a.Key == "MechJebBuild")?.Value;
    }
}
