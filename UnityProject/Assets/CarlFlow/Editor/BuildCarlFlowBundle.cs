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
    private const string SpeckPath = "Assets/CarlFlow/Shaders/CarlFlowSpeck.shader";
    private const string PrintPath = "Assets/CarlFlow/Shaders/CarlFlowPrint.shader";
    private const string DropsPath = "Assets/CarlFlow/Shaders/CarlFlowDrops.shader";
    private const string MopPath = "Assets/CarlFlow/Shaders/CarlFlowMop.shader";
    private const string GhostPath = "Assets/CarlFlow/Shaders/CarlFlowGhost.shader";
    private const string StainPath = "Assets/CarlFlow/Shaders/CarlFlowStain.shader";
    private const string ChunkPath = "Assets/CarlFlow/Shaders/CarlFlowChunk.shader";
    private const string OrganPath = "Assets/CarlFlow/Shaders/CarlFlowOrgan.shader";
    private const string HollowPath = "Assets/CarlFlow/Shaders/CarlFlowHollow.shader";
    private const string PitPath = "Assets/CarlFlow/Shaders/CarlFlowPit.shader";
    private const string PitEndPath = "Assets/CarlFlow/Shaders/CarlFlowPitEnd.shader";
    private const string TornPath = "Assets/CarlFlow/Shaders/CarlFlowTorn.shader";
    private const string TornSeamPath = "Assets/CarlFlow/Shaders/CarlFlowTornSeam.shader";
    private const string VisPath = "Assets/CarlFlow/Shaders/CarlFlowVis.shader";
    private const string PitGuardPath = "Assets/CarlFlow/Shaders/CarlFlowPitGuard.shader";
    private const string SunProbePath = "Assets/CarlFlow/Shaders/CarlFlowSunProbe.shader";
    private const string BubblePath = "Assets/CarlFlow/Shaders/CarlFlowBubble.shader";
    private const string SmokePath = "Assets/CarlFlow/Shaders/CarlFlowSmoke.shader";
    private const string HeatPath = "Assets/CarlFlow/Shaders/CarlFlowHeat.shader";
    private const string FrostPath = "Assets/CarlFlow/Shaders/CarlFlowFrost.shader";
    private const string LivorPath = "Assets/CarlFlow/Shaders/CarlFlowLivor.shader";

    private const string ChunkStillPath = "Assets/CarlFlow/Shaders/CarlFlowChunkStill.shader";
    private const string OrganStillPath = "Assets/CarlFlow/Shaders/CarlFlowOrganStill.shader";

    private const string TornStillPath = "Assets/CarlFlow/Shaders/CarlFlowTornStill.shader";
    private const string TornSeamStillPath = "Assets/CarlFlow/Shaders/CarlFlowTornSeamStill.shader";
    private const string GutPath = "Assets/CarlFlow/Shaders/CarlFlowGut.shader";
    private const string SnowStampPath = "Assets/CarlFlow/Shaders/CarlFlowSnowStamp.shader";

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

        // (95) every shader and include imported anew first: a change to a .cginc alone left the shaders that include it as they were
        // imported, and the bundle came out byte for byte the same as before
        foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "CarlFlow", "Shaders")))
        {
            if (!f.EndsWith(".shader") && !f.EndsWith(".cginc")) continue;
            AssetDatabase.ImportAsset("Assets/CarlFlow/Shaders/" + Path.GetFileName(f), ImportAssetOptions.ForceUpdate);
        }
        string temp = Path.Combine(Path.GetTempPath(), "CarlFlowBundleBuild");
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        var build = new AssetBundleBuild
        {
            assetBundleName = "carlflow.bundle",
            assetNames = new[] { SimPath, SurfacePath, BlobPath, PrintPath, DropsPath, MopPath, GhostPath, StainPath, VisPath, ChunkPath, OrganPath, HollowPath, TornPath, PitPath, PitEndPath, TornSeamPath, PitGuardPath, SunProbePath, BubblePath, SmokePath, HeatPath, LivorPath, FrostPath, ChunkStillPath, OrganStillPath, SpeckPath, GutPath, SnowStampPath, TornStillPath, TornSeamStillPath },
            addressableNames = new[] { "CarlFlowSim", "CarlFlowSurface", "CarlFlowBlob", "CarlFlowPrint", "CarlFlowDrops", "CarlFlowMop", "CarlFlowGhost", "CarlFlowStain", "CarlFlowVis", "CarlFlowChunk", "CarlFlowOrgan", "CarlFlowHollow", "CarlFlowTorn", "CarlFlowPit", "CarlFlowPitEnd", "CarlFlowTornSeam", "CarlFlowPitGuard", "CarlFlowSunProbe", "CarlFlowBubble", "CarlFlowSmoke", "CarlFlowHeat", "CarlFlowLivor", "CarlFlowFrost", "CarlFlowChunkStill", "CarlFlowOrganStill", "CarlFlowSpeck", "CarlFlowGut", "CarlFlowSnowStamp", "CarlFlowTornStill", "CarlFlowTornSeamStill" }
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
