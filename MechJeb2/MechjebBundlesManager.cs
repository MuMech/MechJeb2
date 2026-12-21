using System.Collections;
using System.IO;
using UnityEngine;

namespace MuMech
{
    [KSPAddon(KSPAddon.Startup.MainMenu, false)]
    public class MechJebBundlesManager : MonoBehaviour
    {
        private const string diffuseAmbientName        = "Assets/Shaders/MJ_DiffuseAmbiant.shader";
        private const string diffuseAmbientIgnoreZName = "Assets/Shaders/MJ_DiffuseAmbiantIgnoreZ.shader";

        // null when the bundle is missing or fails to load, or when the running graphics API can't run the shader: the debug
        // arrows then keep their default material's shader
        public static Shader    diffuseAmbient;
        public static Shader    diffuseAmbientIgnoreZ;
        public static Texture2D comboBoxBackground;

        // set once the bundle is found unusable on this player (none for it, missing, unsupported shaders), so later main
        // menus don't try again
        private static bool unusable;

        private IEnumerator Start()
        {
            if (comboBoxBackground == null)
                MakeComboBoxBackground();

            // We do this in MainMenu because something is going on in that scene that kills anything loaded with a bundle
            if (diffuseAmbient && diffuseAmbientIgnoreZ)
            {
                MechJebCore.Print("Shaders already loaded");
                yield break;
            }

            if (unusable)
                yield break;

            // each player has its own bundle, holding the shader programs of its graphics APIs (MechJeb2-Unity/build-bundles.ps1)
            string file = BundleFile(Application.platform);
            if (file == null)
            {
                Unusable("there is no shader bundle for " + Application.platform);
                yield break;
            }

            string path = Path.Combine(Path.Combine(KSPUtil.ApplicationRootPath, "GameData/MechJeb2/Bundles"), file);
            if (!File.Exists(path))
            {
                Unusable("no shader bundle at " + path);
                yield break;
            }

            MechJebCore.Print("Loading shader bundle " + path);

            AssetBundleCreateRequest bundleLoadRequest = AssetBundle.LoadFromFileAsync(path);
            yield return bundleLoadRequest;

            AssetBundle assetBundle = bundleLoadRequest.assetBundle;
            if (assetBundle == null)
            {
                Unusable("the shader bundle " + path + " failed to load");
                yield break;
            }

            AssetBundleRequest assetLoadRequest = assetBundle.LoadAssetAsync<Shader>(diffuseAmbientName);
            yield return assetLoadRequest;
            Shader diffuse = assetLoadRequest.asset as Shader;

            assetLoadRequest = assetBundle.LoadAssetAsync<Shader>(diffuseAmbientIgnoreZName);
            yield return assetLoadRequest;
            Shader ignoreZ = assetLoadRequest.asset as Shader;

            assetBundle.Unload(false);

            if (diffuse == null || ignoreZ == null)
            {
                Unusable("the shader bundle " + file + " lacks a shader");
                yield break;
            }

            if (!diffuse.isSupported || !ignoreZ.isSupported)
            {
                Unusable("the shaders of " + file + " are not supported on " + SystemInfo.graphicsDeviceType);
                yield break;
            }

            diffuseAmbient        = diffuse;
            diffuseAmbientIgnoreZ = ignoreZ;
            MechJebCore.Print("Loaded shader bundle " + file + " on " + SystemInfo.graphicsDeviceType);
        }

        // a bundle holds the shader programs of its own player's graphics APIs only: null for a player without one
        private static string BundleFile(RuntimePlatform platform)
        {
            switch (platform)
            {
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.WindowsEditor:
                    return "shaders_win.bundle";
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.OSXEditor:
                    return "shaders_osx.bundle";
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.LinuxEditor:
                    return "shaders_linux.bundle";
                default:
                    return null;
            }
        }

        private static void Unusable(string why)
        {
            unusable = true;
            Debug.LogWarning("[MechJeb] " + why + ": the debug arrows use the default shader");
        }

        private static void MakeComboBoxBackground()
        {
            comboBoxBackground          = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            comboBoxBackground.wrapMode = TextureWrapMode.Clamp;

            for (int x = 0; x < comboBoxBackground.width; x++)
            for (int y = 0; y < comboBoxBackground.height; y++)
            {
                if (x == 0 || x == comboBoxBackground.width - 1 || y == 0 || y == comboBoxBackground.height - 1)
                    comboBoxBackground.SetPixel(x, y, new Color(0, 0, 0, 1));
                else
                    comboBoxBackground.SetPixel(x, y, new Color(0.05f, 0.05f, 0.05f, 0.95f));
            }

            comboBoxBackground.Apply();
        }
    }
}
