using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds MechJeb's shader bundles, one per desktop player, into <c>MechJeb2-Unity/Build/Bundles</c>: <c>shaders_win.bundle</c>,
/// <c>shaders_osx.bundle</c> and <c>shaders_linux.bundle</c>. A bundle holds a shader's programs only for the graphics APIs of
/// the player it was built for, so each player gets its own, with an explicit API list (set here before its build, and logged).
/// Batch use: <c>Unity.exe -batchmode -nographics -quit -projectPath MechJeb2-Unity -executeMethod CreateAssetBundles.BuildAll -logFile build.log</c>;
/// <c>MechJeb2-Unity/build-bundles.ps1</c> runs it and copies the bundles into <c>Bundles/</c>. Loaded by MechjebBundlesManager.cs.
/// </summary>
public static class CreateAssetBundles
{
    private const string OutDir = "Build/Bundles";

    private static readonly string[] Shaders =
    {
        "Assets/Shaders/MJ_DiffuseAmbiant.shader",
        "Assets/Shaders/MJ_DiffuseAmbiantIgnoreZ.shader"
    };

    private struct Target
    {
        public BuildTarget          Build;
        public string               Tag;
        public GraphicsDeviceType[] Apis;
    }

    // Every API a desktop player can take, whether or not KSP's own players start with it: D3D11 (KSP's default on Windows),
    // D3D12, GL Core (the default on macOS and Linux), Metal and Vulkan. KSP 1.12.5's Windows player crashes at start with
    // -force-vulkan; the Vulkan programs stay in its bundle anyway. Each build target takes only its own platform's APIs.
    private static readonly Target[] Targets =
    {
        new Target
        {
            Build = BuildTarget.StandaloneWindows64, Tag = "win",
            Apis  = new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12, GraphicsDeviceType.OpenGLCore, GraphicsDeviceType.Vulkan }
        },
        new Target { Build = BuildTarget.StandaloneOSX, Tag     = "osx", Apis   = new[] { GraphicsDeviceType.Metal, GraphicsDeviceType.OpenGLCore } },
        new Target { Build = BuildTarget.StandaloneLinux64, Tag = "linux", Apis = new[] { GraphicsDeviceType.OpenGLCore, GraphicsDeviceType.Vulkan } }
    };

    [MenuItem("MechJeb/Build AssetBundles")]
    public static void BuildAll()
    {
        try
        {
            Run();
            Debug.Log("[CreateAssetBundles] DONE");
        }
        catch (Exception e)
        {
            Debug.LogError("[CreateAssetBundles] FAILED: " + e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    private static void Run()
    {
        PlayerSettings.colorSpace = ColorSpace.Gamma; // as KSP
        foreach (Target t in Targets)
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(t.Build, false);
            PlayerSettings.SetGraphicsAPIs(t.Build, t.Apis);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

        foreach (string path in Shaders)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null) throw new Exception("shader not found: " + path);
            CheckMessages(shader, path);
        }

        Directory.CreateDirectory(OutDir);
        var made = new List<string>();
        foreach (Target t in Targets)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(t.Build), t.Build))
                throw new Exception("the build support module for " + t.Build + " is not installed");

            GraphicsDeviceType[] apis = PlayerSettings.GetGraphicsAPIs(t.Build);
            Debug.Log($"[CreateAssetBundles] {t.Build}: auto graphics API {PlayerSettings.GetUseDefaultGraphicsAPIs(t.Build)}, APIs {string.Join(", ", apis)}");
            if (PlayerSettings.GetUseDefaultGraphicsAPIs(t.Build) || !Same(apis, t.Apis))
                throw new Exception("the graphics APIs of " + t.Build + " did not stick");

            string name = "shaders_" + t.Tag + ".bundle";
            string dir = Path.Combine("Build", t.Tag);
            Directory.CreateDirectory(dir);
            var map = new[] { new AssetBundleBuild { assetBundleName = name, assetNames = Shaders } };
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(dir, map,
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode | BuildAssetBundleOptions.DeterministicAssetBundle, t.Build);
            if (manifest == null) throw new Exception("the bundle build for " + t.Build + " failed");

            string from = Path.Combine(dir, name), to = Path.Combine(OutDir, name);
            if (!File.Exists(from)) throw new Exception("no bundle at " + from);
            File.Copy(from, to, true);
            made.Add($"{to} ({new FileInfo(to).Length} bytes)");
        }

        foreach (string m in made) Debug.Log("[CreateAssetBundles] built " + m);
    }

    private static bool Same(GraphicsDeviceType[] a, GraphicsDeviceType[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i])
                return false;
        return true;
    }

    // a shader that does not compile still goes into a bundle, as the pink error shader: fail the build on any compile error instead
    private static void CheckMessages(Shader shader, string path)
    {
        ShaderMessage[] messages = ShaderUtil.GetShaderMessages(shader);
        int errors = 0;
        foreach (ShaderMessage m in messages)
        {
            Debug.Log($"[CreateAssetBundles] {path}: {m.severity} {m.platform} line {m.line}: {m.message} {m.messageDetails}");
            if (m.severity == ShaderCompilerMessageSeverity.Error) errors++;
        }

        if (errors > 0) throw new Exception(path + " has " + errors + " compile errors");
        Debug.Log($"[CreateAssetBundles] {shader.name}: {messages.Length} messages, no error");
    }
}
