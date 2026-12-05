using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Menu: Sanguine > Build Bundle
/// Builds carlflow.bundle (the two shaders) for 64-bit Windows and puts it in
/// ..\bundle, from where it is baked into Sanguine.dll, ready to drag into BepInEx\plugins.
/// </summary>
public static class BuildCarlFlowBundle
{
    private const string SimPath = "Assets/CarlFlow/Shaders/CarlFlowSim.shader";
    private const string SurfacePath = "Assets/CarlFlow/Shaders/CarlFlowSurface.shader";
    private const string BlobPath = "Assets/CarlFlow/Shaders/CarlFlowBlob.shader";
    private const string PrintPath = "Assets/CarlFlow/Shaders/CarlFlowPrint.shader";
    private const string DropsPath = "Assets/CarlFlow/Shaders/CarlFlowDrops.shader";
    private const string MopPath = "Assets/CarlFlow/Shaders/CarlFlowMop.shader";
    private const string GhostPath = "Assets/CarlFlow/Shaders/CarlFlowGhost.shader";
    private const string StainPath = "Assets/CarlFlow/Shaders/CarlFlowStain.shader";

    [MenuItem("Sanguine/Build Bundle")]
    public static void Build()
    {
        // The game is Windows-only; include every graphics API it might be running on.
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[]
        {
            GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12, GraphicsDeviceType.Vulkan
        });

        if (GraphicsSettings.defaultRenderPipeline != null)
        {
            if (Application.isBatchMode) throw new System.Exception("CarlFlow: project uses an SRP; set Default Render Pipeline to None.");
            EditorUtility.DisplayDialog("CarlFlow",
                "This project is using a Scriptable Render Pipeline (URP/HDRP).\n\n" +
                "Project Carl uses the Built-in Render Pipeline. Go to Edit > Project Settings > Graphics, " +
                "set Default Render Pipeline to None (and clear it under Quality too), then build again.", "OK");
            return;
        }

        string temp = Path.Combine(Path.GetTempPath(), "CarlFlowBundleBuild");
        Directory.CreateDirectory(temp);
        var build = new AssetBundleBuild
        {
            assetBundleName = "carlflow.bundle",
            assetNames = new[] { SimPath, SurfacePath, BlobPath, PrintPath, DropsPath, MopPath, GhostPath, StainPath },
            addressableNames = new[] { "CarlFlowSim", "CarlFlowSurface", "CarlFlowBlob", "CarlFlowPrint", "CarlFlowDrops", "CarlFlowMop", "CarlFlowGhost" }
        };
        var manifest = BuildPipeline.BuildAssetBundles(temp, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle,
            BuildTarget.StandaloneWindows64);
        if (manifest == null)
        {
            if (Application.isBatchMode) throw new System.Exception("CarlFlow: bundle build failed (shader errors?).");
            EditorUtility.DisplayDialog("CarlFlow", "Bundle build failed - check the Console for shader errors.", "OK");
            return;
        }

        // Written to ..\bundle; the dotnet build then bakes it into CarlFlow.dll.
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "bundle"));
        Directory.CreateDirectory(outDir);
        string target = Path.Combine(outDir, "carlflow.bundle");
        File.Copy(Path.Combine(temp, "carlflow.bundle"), target, true);
        Debug.Log("CarlFlow bundle written to " + target);
        if (Application.isBatchMode) return;
        EditorUtility.RevealInFinder(target);
        EditorUtility.DisplayDialog("CarlFlow", "Built:\n" + target + "\n\nNow build the DLL (build.bat) to bake it in.", "OK");
    }
}
