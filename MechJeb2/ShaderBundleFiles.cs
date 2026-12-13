#nullable enable

namespace MuMech
{
    /// <summary>
    ///     Which of MechJeb's shader bundles a player loads. A bundle holds the shader programs of its own player's graphics
    ///     APIs only, so <c>MechJeb2-Unity/build-bundles.ps1</c> builds one per desktop player. Free of Unity types so
    ///     MechJebLibTest can check it.
    /// </summary>
    public static class ShaderBundleFiles
    {
        /// <summary>
        ///     The bundle's file name for a player, given as the name of Unity's <c>RuntimePlatform</c>
        ///     (<c>Application.platform.ToString()</c>): <c>shaders_win.bundle</c>, <c>shaders_osx.bundle</c> or
        ///     <c>shaders_linux.bundle</c>, the editors included; null for any other platform.
        /// </summary>
        public static string? FileFor(string? platform)
        {
            switch (platform)
            {
                case "WindowsPlayer":
                case "WindowsEditor":
                    return "shaders_win.bundle";
                case "OSXPlayer":
                case "OSXEditor":
                    return "shaders_osx.bundle";
                case "LinuxPlayer":
                case "LinuxEditor":
                    return "shaders_linux.bundle";
                default:
                    return null;
            }
        }
    }
}
