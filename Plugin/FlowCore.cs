using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>One square of simulated floor or wall.</summary>
internal sealed class Tile
{
    public int Index, Ix, Iz;
    public float X0, Z0, BaseY;
    public float[] Bed;
    public float[] Off;                                // walls: how far each cell's surface stands out from the plane (m)
    public int BakeRow;
    public bool Ready;
    public float LastWet;                              // last time it held any liquid
    public float LastFed = Time.time;                  // last time blood was laid on it (0.6.3)
    public int PushQuietUntil;                         // frame: nothing movable was over it, look again then
    public float MaxDepth;                             // deepest liquid in the tile at the last stats read
    public readonly int BornFrame = Time.frameCount;   // a GPU read asked for before this saw the slot's old tile
    public TileView View;
    public readonly Tile[] Nb = new Tile[4];          // L(-x) R(+x) D(-z) U(+z); on walls -U +U down up
    public readonly List<PendingDrop> Pending = new(); // deposits that arrived before the bake finished
    // (0.6.3) the parts of splats on a neighbour that reach over onto this tile before it is scanned
    // (dropped before, so blood near a new tile's edge was cut off in a straight line)
    public readonly List<PendingPart> Parts = new();

    // A wall tile lies in a wall's plane: Origin is its corner, U runs along the wall, V up it
    // and N out of it; its cells are (U, V) instead of (x, z). Floors: U = +x, V = +z, N = up.
    public bool IsWall;
    public bool IsCeiling;                             // a wall tile facing down: blood hangs in drops and drips
    public WallPlane Plane;
    public Vector3 Origin, U = new(1, 0, 0), V = new(0, 0, 1), N = new(0, 1, 0);

    // position of p across the tile, in metres from its corner
    public float LocalU(Vector3 p) => IsWall
        ? (p.x - Origin.x) * U.x + (p.y - Origin.y) * U.y + (p.z - Origin.z) * U.z
        : p.x - X0;
    public float LocalV(Vector3 p) => IsWall
        ? (p.x - Origin.x) * V.x + (p.y - Origin.y) * V.y + (p.z - Origin.z) * V.z
        : p.z - Z0;
}

internal struct PendingPart
{
    public Vector3 P, End;
    public float SigPx, Amp, Froth, Ox;
    public bool Line;
}

internal struct PendingDrop
{
    public Vector3 P;
    public float Ml, Froth;
    public float Sigma;                                 // landing radius (m); 0 = from the volume
}

internal sealed class TileView
{
    public GameObject Go;
    public MeshRenderer Renderer;
    public MeshFilter Filter;
    public int Lod = -1;                               // which grid mesh it draws with (0 = full detail)
    public Vector4 Rect, Info;                         // its _TileRect / _TileInfo (Info.z = mesh spacing)
    public int SettledSlot = -1;                       // (0.6.4) drawing a settled tile from the settled store
}

/// <summary>
/// Plain C# core (not injected into IL2CPP). Drives the fluid: routes the game's blood deposits into tiles, scans the floor
/// under new tiles, runs the GPU simulation and keeps the tile renderers in place.
/// </summary>
internal sealed partial class FlowCore
{

    private const float Wall = 1000f, Void = -1000f;
    private const float BakeUp = 0.3f, BakeDown = 1.0f;   // floor scan: from 0.3 m above the landing height to 1 m below it
    private const int MaxSplats = 1024;                   // per frame; sorted by tile, so each cell only tests its own tile's (sim shader MAX_SPLATS)

    // Shader property names are looked up once: the string overloads made a new IL2CPP string
    // (garbage for the game's collector) on every one of the ~60 calls a frame.
    private static readonly Dictionary<string, int> ids = new();
    internal static int Id(string name)
    {
        if (!ids.TryGetValue(name, out int id)) ids[name] = id = Shader.PropertyToID(name);
        return id;
    }
    private static readonly int[] Dx = { -1, 1, 0, 0 };
    private static readonly int[] Dz = { 0, 0, -1, 1 };

    // ---- state shared with the Harmony hooks ----
    private static readonly List<Vector4> deposits = new();
    private static bool clearRequested, failed;
    private static int depositsSeen;
    private static FlowCore self;

    // ---- setup ----
    private bool initTried, ready, linearColor;
    private int R, A, T;                // tile res, atlas size, tiles per row
    private float S, cell, invA;
    private Material simMat, surfMat, blobMat;
    private RenderTexture sCur, sNext, fCur, fNext, bedRT, statsRT, showRT, wCur, wNext, coverRT, frCur, frNext, drCur, drNext, skCur, skNext, traceRT;
    private bool skinOn;                                // clot skin pass runs (ClotSkin > 0)
    private Texture2D coverCpu;
    private float[] coverage;                           // deepest liquid per 1/16-tile block, read back from the GPU
    private float coverTimer;
    private const int CoverBlocks = 16;
    private Texture2D nbrTex, splatTex, statsCpu, pushTex, tileTex, splatRangeTex, pushMaskTex;
    private float[] splatData, rangeData, pushMaskData, stagingData;
    private int[] tileRun;
    private Mesh grid;
    private int gridQuads;
    // Tiles further from the camera draw with coarser grids: the pool's outline is worked out per
    // pixel anyway, only its 3 mm of thickness is shaped by the mesh. One full-detail tile is
    // 16k vertices, each reading ~20 texels.
    private readonly Mesh[] lodMesh = new Mesh[4];
    private readonly float[] lodStep = new float[4];
    private static readonly float[] LodFrom = { 4.5f, 10f, 20f };   // metres to the tile's nearest part
    private Camera viewCam;
    private readonly List<Vector4> simRects = new();   // one quad per ready tile, in atlas uv
    private MaterialPropertyBlock mpb;
    private GameObject root;

    // ---- tiles ----
    private Tile[] slots;
    private readonly Stack<int> free = new();
    private readonly Dictionary<long, List<Tile>> map = new();
    private readonly List<Tile> bakeQueue = new();
    private readonly Stack<TileView> viewPool = new();
    private readonly List<int> clearOps = new();
    // Scanned tiles waiting to be copied into bedRT this frame, each from its own staging texture,
    // so a burst of new tiles (a shotgun's spray over fresh floor) all go live in the same frame.
    private const int MaxBedOps = 8;
    private readonly List<(Tile T, Texture2D Tex)> bedOps = new();
    private readonly List<Texture2D> stagingPool = new();
    private readonly List<Vector4> splatA = new();
    private readonly List<Vector4> splatB = new();     // (tile index, froth, segment end px x, y)
    private bool frothActive;                           // any froth spilled yet (runs the froth pass)
    private const int PassFroth = 7, PassCover = 8, PassDrain = 9, PassSkin = 10, PassTrace = 11;   // sim shader pass order
    private bool simMeshDirty = true, nbrDirty = true;
    private int bakeMask;

    // ---- timing ----
    private float acc, statsTimer, logTimer, maxDepthSeen, maxShownSeen;
    private IntPtr lastFx = IntPtr.Zero;
    private int stepsSinceLog;

    // =====================================================================
    //  Hooks
    // =====================================================================

    internal static void QueueDeposit(Vector3 point, Vector3 normal, Collider surface, float ml)
    {
        if (failed || ml <= 0f || float.IsNaN(ml)) return;
        // floors and ramps; walls and steep slopes (normal.y < 0.5) run as wall fluid; ceilings and
        // undersides (normal.y < -0.4) hang in drops and drip
        bool wall = normal.y < 0.5f;
        if (wall && !Settings.WallBlood.Value) return;
        if (normal.y < -0.4f && !Settings.CeilingBlood.Value) return;
        if (surface != null)
        {
            int layer = surface.gameObject.layer;
            int body = BloodDroplets.BodyLayer, player = BloodDroplets.PlayerLayer;
            if ((body > 0 && layer == body) || (player > 0 && layer == player)) return;
            var rb = surface.attachedRigidbody;
            if (rb != null && !rb.isKinematic) return;      // loose props move; skip them
            if (wall && rb != null) return;                 // doors and other moving walls
            if ((uint)layer < 32u) floorLayerSeen[layer]++;
        }
        depositsSeen++;
        if (wall && wallDepositsSeen++ == 0 && Settings.DebugLog.Value)
            Plugin.L.LogInfo($"Sanguine: first blood on a wall at ({point.x:0.##}, {point.y:0.##}, {point.z:0.##}), facing ({normal.x:0.##}, {normal.y:0.##}, {normal.z:0.##}), {ml:0.###} ml");
        if (deposits.Count < 4096)
        {
            deposits.Add(new Vector4(point.x, point.y, point.z, ml));
            depositNormals.Add(normal);
        }
    }

    private static void ClearDeposits()
    {
        deposits.Clear();
        depositNormals.Clear();
    }

    internal static void RequestClear() => clearRequested = true;

    internal static void Fail(string where, Exception e)
    {
        if (failed) return;
        failed = true;
        Plugin.L.LogError($"Sanguine stopped ({where}); game blood restored. {e}");
        try { self?.RestoreGame(); } catch { /* best effort */ }
    }

    // =====================================================================
    //  Unity
    // =====================================================================

    public void Update()
    {
        if (failed) return;
        self = this;
        if (!ready && !TryInit()) return;
        try { Tick(); }
        catch (Exception e) { Fail("update", e); }
    }

    public void LateUpdate()
    {
        if (failed || !ready) return;
        try
        {
            var fx = LabEffects.Live;
            if (fx != null && Settings.HideGamePools.Value) SetGamePoolsHidden(fx, true);
        }
        catch (Exception e) { Fail("late update", e); }
    }

    // =====================================================================
    //  Init
    // =====================================================================

    private bool TryInit()
    {
        if (initTried) return ready;
        initTried = true;
        try
        {
            var bundle = AssetBundle.LoadFromMemoryAsync(ReadBundleBytes()).assetBundle;
            if (bundle == null) throw new Exception("could not open carlflow.bundle (built with a different Unity version?)");
            var simShader = NativeLoad.LoadShader(bundle, "CarlFlowSim", "Hidden/CarlFlow/Sim");
            var surfShader = NativeLoad.LoadShader(bundle, "CarlFlowSurface", "Hidden/CarlFlow/Surface");
            if (simShader == null || surfShader == null) throw new Exception("carlflow.bundle is missing its shaders");
            if (!simShader.isSupported || !surfShader.isSupported)
                throw new Exception("the shaders in carlflow.bundle do not run on this graphics API; rebuild the bundle with Direct3D11/12 and Vulkan");
            simMat = new Material(simShader) { hideFlags = HideFlags.HideAndDontSave };
            surfMat = new Material(surfShader) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var blobShader = NativeLoad.LoadShader(bundle, "CarlFlowBlob", "Hidden/CarlFlow/Blob");
                if (blobShader == null) Plugin.L.LogWarning("Sanguine: wound pool shader not found in carlflow.bundle (pools in wounds won't show)");
                else if (!blobShader.isSupported) Plugin.L.LogWarning("Sanguine: wound pool shader can't run on this GPU (pools in wounds won't show)");
                else blobMat = new Material(blobShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: no pools in wounds (shader did not load): {e.Message}"); }
            try
            {
                var printShader = NativeLoad.LoadShader(bundle, "CarlFlowPrint", "Hidden/CarlFlow/Print");
                if (printShader == null || !printShader.isSupported) Plugin.L.LogWarning("Sanguine: footprint shader missing or unsupported (no footprints)");
                else printMat = new Material(printShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: no footprints (shader did not load): {e.Message}"); }
            try
            {
                var dropShader = NativeLoad.LoadShader(bundle, "CarlFlowDrops", "Hidden/CarlFlow/Drops");
                if (dropShader == null || !dropShader.isSupported) Plugin.L.LogWarning("Sanguine: droplet shader missing or unsupported (flying drops keep the game's look)");
                else dropMat = new Material(dropShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: flying drops keep the game's look (shader did not load): {e.Message}"); }
            try
            {
                var mopShader = NativeLoad.LoadShader(bundle, "CarlFlowMop", "Hidden/CarlFlow/Mop");
                if (mopShader == null || !mopShader.isSupported) Plugin.L.LogWarning("Sanguine: mop shader missing or unsupported (no mop)");
                else mopMat = new Material(mopShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: no mop (shader did not load): {e.Message}"); }
            try
            {
                var ghostShader = NativeLoad.LoadShader(bundle, "CarlFlowGhost", "Hidden/CarlFlow/Ghost");
                if (ghostShader == null || !ghostShader.isSupported) Plugin.L.LogWarning("Sanguine: ghost shader missing or unsupported (luminol only on live tiles)");
                else ghostMat = new Material(ghostShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: luminol only on live tiles (ghost shader did not load): {e.Message}"); }
            try
            {
                var stainShader = NativeLoad.LoadShader(bundle, "CarlFlowStain", "Hidden/CarlFlow/Stain");
                if (stainShader == null || !stainShader.isSupported) Plugin.L.LogWarning("Sanguine: stain shader missing or unsupported (recycled patches lose their blood)");
                else stainMat = new Material(stainShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: recycled patches lose their blood (stain shader did not load): {e.Message}"); }
            bundle.Unload(false);

            R = Pow2(Math.Clamp(Settings.TileRes.Value, 32, 256));
            A = Pow2(Math.Clamp(Settings.AtlasSize.Value, 512, 4096));
            if (A < R * 2) A = R * 2;
            T = A / R;
            S = Math.Max(0.25f, Settings.TileSize.Value);
            cell = S / R;
            invA = 1f / A;

            sCur = MakeRT(A, A, RenderTextureFormat.ARGBFloat, FilterMode.Bilinear, "CarlFlowStateA");
            sNext = MakeRT(A, A, RenderTextureFormat.ARGBFloat, FilterMode.Bilinear, "CarlFlowStateB");
            fCur = MakeRT(A, A, RenderTextureFormat.ARGBFloat, FilterMode.Point, "CarlFlowFluxA");
            fNext = MakeRT(A, A, RenderTextureFormat.ARGBFloat, FilterMode.Point, "CarlFlowFluxB");
            bedRT = MakeRT(A, A, RenderTextureFormat.RGFloat, FilterMode.Point, "CarlFlowBed");     // r = height, g = wall offset
            showRT = MakeRT(A, A, RenderTextureFormat.RGFloat, FilterMode.Point, "CarlFlowShow");   // r = depth, g = residue
            wCur = MakeRT(A, A, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowWaveA");      // visual ripples
            wNext = MakeRT(A, A, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowWaveB");
            // r = lung froth, g = oxygen (-1 venous .. +1 arterial)
            frCur = MakeRT(A, A, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowFrothA");
            frNext = MakeRT(A, A, RenderTextureFormat.RGHalf, FilterMode.Point, "CarlFlowFrothB");
            // clot skin 0..1, full float: it grows by ~1e-4 a step, which half floats round away
            // once it passes ~0.13 (the skin stalled there and barely showed)
            skCur = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowSkinA");
            skNext = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowSkinB");
            drCur = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowDrainA");   // blood gone over edges
            drNext = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowDrainB");
            // most blood each cell ever held (mm), for luminol (FlowCore.Luminol.cs); max-blended, one target
            traceRT = MakeRT(A, A, RenderTextureFormat.RHalf, FilterMode.Point, "CarlFlowTrace");
            int coverSize = T * CoverBlocks;
            coverRT = MakeRT(coverSize, coverSize, RenderTextureFormat.ARGBFloat, FilterMode.Point, "CarlFlowCover");
            coverCpu = MakeTex(coverSize, coverSize, TextureFormat.RGBAFloat);
            try { linearColor = QualitySettings.activeColorSpace == ColorSpace.Linear; }
            catch { linearColor = false; }                    // the game measured as gamma space
            Settings.LinearColorSpace = linearColor;
            statsRT = MakeRT(2 * T, T, RenderTextureFormat.ARGBFloat, FilterMode.Point, "CarlFlowStats");

            nbrTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            tileTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            pushTex = MakeTex(MaxPushers, 3, TextureFormat.RGBAFloat);
            splatTex = MakeTex(MaxSplats, 2, TextureFormat.RGBAFloat);
            splatRangeTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            pushMaskTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            stagingPool.Add(MakeTex(R, R, TextureFormat.RGBAFloat));   // more are made when several tiles finish at once
            statsCpu = MakeTex(2 * T, T, TextureFormat.RGBAFloat);

            gridQuads = Math.Max(8, R);                       // one mesh point per cell, so rims are round
            grid = MakeGridMesh(gridQuads);
            for (int k = 0; k < lodMesh.Length; k++)
            {
                int q = Math.Max(8, gridQuads >> k);
                lodMesh[k] = k == 0 ? grid : q == Math.Max(8, gridQuads >> (k - 1)) ? lodMesh[k - 1] : MakeGridMesh(q);
                lodStep[k] = 1f / q;
            }
            mpb = new MaterialPropertyBlock();

            root = new GameObject("CarlFlowTiles");
            Object.DontDestroyOnLoad(root);

            slots = new Tile[T * T];
            for (int i = T * T - 1; i >= 0; i--) free.Push(i);
            ClearTextures();

            ready = true;
            Plugin.L.LogInfo($"Sanguine ready: {T * T} tiles of {S:0.##} m at {cell * 1000f:0.#} mm cells, atlas {A}px, {(linearColor ? "linear" : "gamma")} colour space. {Settings.LookSummary()}");
        }
        catch (Exception e) { Fail("start-up", e); }
        return ready;
    }

    // A carlflow.bundle next to the DLL wins (handy for testing new shaders); otherwise use the copy built into the DLL.
    private static byte[] ReadBundleBytes()
    {
        string path = Path.Combine(Plugin.Folder ?? "", "carlflow.bundle");
        if (File.Exists(path)) return File.ReadAllBytes(path);
        using var s = typeof(FlowCore).Assembly.GetManifestResourceStream("carlflow.bundle");
        if (s == null) throw new Exception("Sanguine.dll was built without its shader bundle");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static int Pow2(int v)
    {
        int p = 1;
        while (p * 2 <= v) p *= 2;
        return (v - p) > (p * 2 - v) ? p * 2 : p;
    }

    private static RenderTexture MakeRT(int w, int h, RenderTextureFormat f, FilterMode fm, string name)
    {
        var rt = new RenderTexture(w, h, 0, f)
        {
            name = name, filterMode = fm, wrapMode = TextureWrapMode.Clamp,
            useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave
        };
        rt.Create();
        return rt;
    }

    private static Texture2D MakeTex(int w, int h, TextureFormat f)
    {
        return new Texture2D(w, h, f, false)
        {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
        };
    }

    // =====================================================================
    //  GPU drawing
    //  The game strips CommandBuffer (its wrapper fails to load), Graphics.DrawMeshNow,
    //  SetRenderTarget and GL.TexCoord, so passes are drawn as immediate-mode GL quads into
    //  RenderTexture.active. The sim shader writes clip space itself, so no matrices matter.
    // =====================================================================

    private const int GLQuads = 7;
    private static readonly List<Vector4> UnitRect = new() { new Vector4(0, 0, 1, 1) };
    private static readonly Vector4 FullRect = new(0, 0, 1, 1);

    // quads given as (x, y, w, h) in 0..1 space inside `rect`
    private void DrawQuads(RenderTexture target, int pass, Vector4 rect, List<Vector4> quads)
    {
        RenderTexture.active = target;
        simMat.SetVector(Id("_CFRect"), rect);
        if (!simMat.SetPass(pass)) throw new Exception($"sim shader pass {pass} cannot run on this GPU");
        GL.Begin(GLQuads);
        foreach (var q in quads)
        {
            GL.Vertex3(q.x, q.y, 0);
            GL.Vertex3(q.x + q.z, q.y, 0);
            GL.Vertex3(q.x + q.z, q.y + q.w, 0);
            GL.Vertex3(q.x, q.y + q.w, 0);
        }
        GL.End();
    }

    private void DrawPass(RenderTexture target, int pass, int rectIdx) =>
        DrawQuads(target, pass, rectIdx < 0 ? FullRect : TileRect(rectIdx), UnitRect);

    private Mesh MakeGridMesh(int g)
    {
        int n = g + 1;
        var v = new Vector3[n * n];
        var uv = new Vector2[n * n];
        var nor = new Vector3[n * n];
        var tan = new Vector4[n * n];
        // Reach half a cell past the tile on every side so neighbouring tiles overlap and no
        // seam shows between them; the shader clamps the overhang to the tile's edge cells.
        float pad = cell * 0.5f, span1 = S + 2f * pad;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float px = -pad + x * span1 / g, pz = -pad + z * span1 / g;
                v[i] = new Vector3(px, 0, pz);
                uv[i] = new Vector2(px / S, pz / S);
                nor[i] = Vector3.up;
                tan[i] = new Vector4(1, 0, 0, 1);
            }
        var tri = new int[g * g * 6];
        int k = 0;
        for (int z = 0; z < g; z++)
            for (int x = 0; x < g; x++)
            {
                int i = z * n + x;
                tri[k++] = i; tri[k++] = i + n; tri[k++] = i + 1;
                tri[k++] = i + 1; tri[k++] = i + n; tri[k++] = i + n + 1;
            }
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        m.vertices = v;
        m.uv = uv;
        m.normals = nor;
        m.tangents = tan;
        m.triangles = tri;
        float span = BakeUp + BakeDown + 0.5f;
        m.bounds = new Bounds(new Vector3(S / 2, 0, S / 2), new Vector3(span1, span * 2, span1));
        return m;
    }

    // =====================================================================
    //  Per frame
    // =====================================================================

    private void Tick()
    {
        GameHooks.NewFrame();
        Settings.ReloadIfChanged(Time.unscaledDeltaTime);
        var fx = LabEffects.Live;
        if (fx == null)
        {
            if (lastFx != IntPtr.Zero) { ClearAll(); lastFx = IntPtr.Zero; }
            ClearDeposits();
            ClearAllBloodQueues();
            return;
        }
        if (fx.Pointer != lastFx) { ClearAll(); lastFx = fx.Pointer; tilesPlayer = IntPtr.Zero; ComputeBakeMask(); DrawAfterGameBlood(); ResetGameMarks(); }
        FollowGameBloodMask(fx);
        if (clearRequested)
        {
            clearRequested = false;
            // the clear-blood key keeps the tiles (luminol still finds the blood); a clear with a
            // different player than the tiles were made under (a level the game loaded without a new
            // LabEffects) clears all. (SceneManager's scene name/handle are stripped in this game.)
            bool same = player != null && !player.WasCollected && player.Pointer == tilesPlayer;
            if (same) ClearBlood(); else { ClearAll(); tilesPlayer = IntPtr.Zero; }
        }
        if (tilesPlayer == IntPtr.Zero && player != null && !player.WasCollected) tilesPlayer = player.Pointer;

        PerfBegin();
        if (Settings.HideGamePools.Value) SetGamePoolsHidden(fx, true);
        UpdateGameMarks(fx);                                  // "all blood is fluid": the game's own stains hidden
        Lap(Sec.Marks);
        StepFlights(Time.deltaTime);                          // droplets hitting walls become wall deposits
        Lap(Sec.Flights);

        bool froth = frothSources.Count > 0 && Settings.LungFroth.Value > 0f;
        for (int i = 0; i < deposits.Count; i++)
        {
            var d = deposits[i];
            var at = new Vector3(d.x, d.y, d.z);
            var n = i < depositNormals.Count ? depositNormals[i] : new Vector3(0, 1, 0);
            float f = froth ? FrothFor(at) : 0f;
            splatOx = OxAt(at);                               // arterial / venous, from the drops that were here
            if (n.y < 0.5f) { SpatterWall(at, n, d.w, default, f); continue; }
            Spatter(at, d.w, f);
        }
        splatOx = 0f;
        Lap(Sec.Deposits);
        ProcessAllBlood();                                    // mist, body smears, others' footprints
        Lap(Sec.AllBlood);
        bool needBodies = Settings.LungFroth.Value > 0f || Settings.CavityPooling.Value || Settings.HideGamePools.Value || Settings.MouthBlood.Value > 0f;
        if (needBodies) { ListBodies(Time.time); RefreshPartPositions(Time.time); }
        Lap(Sec.Bodies);
        GatherPushers(Time.deltaTime);
        Lap(Sec.Pushers);
        ProcessBulletHits();
        Lap(Sec.Bullets);
        UpdateWallSmears(Time.deltaTime, Time.time);
        Lap(Sec.WallSmears);
        UpdateFootprints(Time.time);
        Lap(Sec.Footprints);
        UpdateMop(Time.deltaTime, Time.time);                 // the player's mop
        UpdateLuminol(Time.time);                             // and luminol spray
        UpdatePortals(Time.deltaTime, Time.time);             // blood goes through the game's portals
        UpdateSlams(Time.time);                               // bodies hitting the ground hard burst blood
        Lap(Sec.Mop);
        UpdateCavities(Time.deltaTime);
        Lap(Sec.Cavities);
        UpdateMouthBlood(Time.deltaTime, Time.time);          // coughing / vomiting blood
        ClearDeposits();
        Lap(Sec.Mouths);

        BakeStep();
        Lap(Sec.Bake);
        if ((drawLayerTimer += Time.unscaledDeltaTime) > 1f) { drawLayerTimer = 0f; UpdateDrawLayer(); }
        UpdateSettledWake();
        UpdateCapture();
        Simulate();
        Lap(Sec.Sim);
        UpdateDrops(fx);
        Lap(Sec.Drops);
        ProcessDrains();
        ProcessCeilingDrips();
        Lap(Sec.Drains);
        PerfEnd(Time.unscaledDeltaTime);

        if (Settings.DebugLog.Value && (logTimer += Time.unscaledDeltaTime) > 5f)
        {
            logTimer = 0;
            int readyCount = 0, total = 0;
            foreach (var t in slots) if (t != null) { total++; if (t.Ready) readyCount++; }
            lastStatusLine = $"Sanguine: deposits seen {depositsSeen} (on walls {wallDepositsSeen}: from pools {GameHooks.FromPools}, from effects {GameHooks.FromEffects}; effects calls on floors {GameHooks.EffectsOnFloors}; hanging drops {GameHooks.Hangs}, on walls {GameHooks.HangsOnWalls}), tiles {readyCount}/{total} ready (full atlas: wet tiles frozen into stains {tilesFrozenWet}, new tiles refused {tilesRefused}; wall tiles {wallTiles.Count} on {planes.Count} walls, {bareWall.Count} spots with no wall), baking {bakeQueue.Count}, splats waiting {splatA.Count}, sim steps {stepsSinceLog}, deepest {maxDepthSeen * 1000f:0.###} mm, deepest drawn (smoothed) {maxShownSeen * 1000f:0.###} mm, droplets followed {flightsSinceLog} (in flight {flights.Count}, slow drips not followed {dripsNotFollowed}), wall hits by droplets {wallHitsSinceLog}, spills over edges {spillsSinceLog} (down a face {faceSpillsSinceLog}), drips off walls and ledges {dripsSinceLog} ({drippedMlSinceLog:0.##} ml), game pool-overflow drips stopped {overflowDropsStopped}, bullet splashes {bulletSplashesSinceLog}, explosion splashes {blastSplashesSinceLog}, splash fingers {splashFingersSinceLog}, hardest splash {splashMostK:0.#}, drops landing hard {fallSplashesSinceLog},ceiling tiles {CeilingTiles()}, ceiling drips {ceilingDripsSinceLog}, wall smears {wallSmearsSinceLog} (body parts touching walls {wallContactsSinceLog}, of them ceilings {ceilingContactsSinceLog}, bloody parts {BloodyLimbs()}),game footprints replaced {GamePrintsStopped}, footprints {printsSinceLog} (player {(player != null ? "found" : "not found")}, blood on feet {footLoad[0]:0.##}/{footLoad[1]:0.##}), most objects pushing blood at once {pushersSinceLog} ({PushStatus()}), splashes {splashesSinceLog}, smear lines {smearDropsSinceLog}, flying droplets launched {Droplets.Launched}{(coverage == null ? " (no wetness map)" : "")}, lung-wounded bodies {frothSources.Count}, frothy drops {frothDropsSinceLog}, bodies {bodies.Count}, {MouthStatus()}, {OxStatus()}, {WoundStatus()}, {SlamStatus()}, {MopStatus()}, {PortalStatus()}, {LumiStatus()} (blood cleared keeping tiles {clearedKeepingTiles}x, {SettledStatus()}, {GhostStatus()}), {AllBloodStatus()}, {DropsStatus()}, {PerfStatus()}, {CpuStatus()}";
            Plugin.L.LogInfo(lastStatusLine);
            ResetAllBloodCounters();
            maxDepthSeen = maxShownSeen = 0f;
            tilesFrozenWet = tilesRefused = 0;
            pushersSinceLog = splashesSinceLog = smearDropsSinceLog = frothDropsSinceLog = 0; splashMostK = 0f; pushLooksSinceLog = pushCollidersSinceLog = pushMovableSinceLog = 0; pushFramesSinceLog = 0;
            ResetWoundCounters();
            ResetMouthCounters();
            dripsSinceLog = spillsSinceLog = faceSpillsSinceLog = wallHitsSinceLog = flightsSinceLog = printsSinceLog = bulletSplashesSinceLog = blastSplashesSinceLog = splashFingersSinceLog = fallSplashesSinceLog = wallSmearsSinceLog = wallContactsSinceLog = ceilingContactsSinceLog = ceilingDripsSinceLog = 0;
            drippedMlSinceLog = 0f;
            Droplets.Launched = 0;
            dripsNotFollowed = 0;
            stepsSinceLog = 0;
        }
    }

    private void ComputeBakeMask()
    {
        int mask = ~(1 << 2);                                 // Ignore Raycast
        int body = BloodDroplets.BodyLayer, player = BloodDroplets.PlayerLayer;
        if (body > 0) mask &= ~(1 << body);
        if (player > 0) mask &= ~(1 << player);
        bakeMask = mask & GameBloodMask;
    }

    // The layers the game's own blood droplets land on (BloodDroplets.mask; all until it is
    // known). Sanguine's rays use only these too, so blood never sticks to what the game's blood
    // passes through, such as invisible barriers round a platform (0.5.9: blood hung in the air there).
    internal static int GameBloodMask = ~0;

    private void FollowGameBloodMask(LabEffects fx)
    {
        int gm;
        try { var dd = fx.Droplets; gm = dd != null ? dd.mask : 0; } catch { return; }
        if (gm == 0 || gm == GameBloodMask) return;
        GameBloodMask = gm;
        ComputeBakeMask();
        if (Settings.DebugLog.Value)
        {
            var names = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 32; i++)
                if ((gm & (1 << i)) == 0) { string n = LayerMask.LayerToName(i); if (!string.IsNullOrEmpty(n)) names.Add($"{i} {n}"); }
            Plugin.L.LogInfo($"Sanguine: the game's blood lands on layers 0x{gm:X8}; Sanguine skips the others too ({string.Join(", ", names)})");
        }
    }

    // Draw pools right after the game's blood marks (spatter, speckles), so a pool covers the
    // marks under it. Otherwise the marks draw over the pool and it looks see-through.
    private void DrawAfterGameBlood()
    {
        int gameMax = -1, found = 0;
        try
        {
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>());
            for (int i = 0; i < all.Length; i++)
            {
                try
                {
                    var o = all[i];
                    if (o == null) continue;
                    var m = new Material(o.Pointer);              // no casts: see NativeLoad
                    if (m.Pointer == surfMat.Pointer || m.Pointer == simMat.Pointer) continue;
                    var sh = m.shader;
                    string n = sh != null ? sh.name : null;
                    if (n == null || n.IndexOf("Blood", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (n.Contains("Skin") || n.Contains("CarlFlow")) continue;   // blood on bodies is not floor
                    found++;
                    gameMax = Math.Max(gameMax, m.renderQueue);
                }
                catch { /* one odd material: skip it */ }
            }
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: could not look up the game's blood materials: {e.Message}"); }

        int queue = gameMax >= 0 ? gameMax + 1 : 2020;
        surfMat.renderQueue = queue;
        if (blobMat != null) blobMat.renderQueue = Math.Max(queue, 2990);   // see-through edges: after everything solid
        if (printMat != null) printMat.renderQueue = queue + 1;      // footprints over the floor's blood
        // (0.6.3) flying drops and the mop just before the pools, so the pools' GrabPass holds them
        // (their reflections had mirrored the floor behind a stream instead: white / orange patches)
        if (dropMat != null) dropMat.renderQueue = queue - 1;
        if (mopMat != null) mopMat.renderQueue = queue - 1;
        Plugin.L.LogInfo($"Sanguine: pools draw at render queue {queue} ({found} game blood materials, highest queue {gameMax})");
    }

    private void SetGamePoolsHidden(LabEffects fx, bool hidden)
    {
        var pools = fx.Pools;
        if (pools == null) return;
        var chunks = pools.chunks;
        if (chunks == null) return;
        var items = chunks._items;
        int count = Math.Min(chunks.Count, items?.Length ?? 0);
        for (int i = 0; i < count; i++)
        {
            var c = items[i];
            if (c == null) continue;
            var r = c.Renderer;
            if (r != null && r.forceRenderingOff != hidden) r.forceRenderingOff = hidden;
        }
    }

    private void RestoreGame()
    {
        try { DepthTextureFor(false, true); } catch { /* best effort: the cameras as the game set them */ }
        var fx = LabEffects.Live;
        if (fx != null) SetGamePoolsHidden(fx, false);
        if (fx != null) ShowGameMarksAgain(fx);
        RestoreGameDrops();
        if (slots != null) foreach (var t in slots) if (t?.View != null) t.View.Go.SetActive(false);
        ClearPrints();
    }

    // =====================================================================
    //  Tiles
    // =====================================================================

    private static long Key(int ix, int iz) => ((long)ix << 32) ^ (uint)iz;
    private int Cell(float v) => (int)MathF.Floor(v / S);

    private float BedAt(Tile t, Vector3 p)
    {
        int x = Math.Clamp((int)((p.x - t.X0) / cell), 0, R - 1);
        int z = Math.Clamp((int)((p.z - t.Z0) / cell), 0, R - 1);
        return t.Bed[z * R + x];
    }

    private Tile FindTile(Vector3 p)
    {
        if (!map.TryGetValue(Key(Cell(p.x), Cell(p.z)), out var list)) return null;
        foreach (var t in list)
        {
            if (p.y > t.BaseY + BakeUp + 0.05f || p.y < t.BaseY - BakeDown) continue;
            if (t.Ready)
            {
                float b = BedAt(t, p);
                if (b > Wall - 1f) continue;                      // something tall here: needs its own tile
                if (b > Void + 1f && MathF.Abs(b - p.y) > 0.08f) continue;
            }
            return t;
        }
        return null;
    }

    private Tile FindNear(int ix, int iz, float y, float within)
    {
        if (!map.TryGetValue(Key(ix, iz), out var list)) return null;
        Tile best = null;
        float bestD = within;
        foreach (var t in list)
        {
            float d = MathF.Abs(t.BaseY - y);
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }

    private Tile CreateTile(int ix, int iz, float baseY)
    {
        int idx = AllocIndex();
        if (idx < 0) return null;
        var t = new Tile
        {
            Index = idx, Ix = ix, Iz = iz, BaseY = baseY,
            X0 = ix * S, Z0 = iz * S, Bed = new float[R * R], Off = new float[R * R], LastWet = Time.time,
            Origin = new Vector3(ix * S, baseY, iz * S)
        };
        slots[idx] = t;
        if (!map.TryGetValue(Key(ix, iz), out var list)) map[Key(ix, iz)] = list = new List<Tile>(1);
        list.Add(t);
        bakeQueue.Add(t);
        clearOps.Add(idx);
        bool revived = SettledRevive(t);                      // (0.6.4) a settled tile here comes back whole
        if (!revived) GhostRevive(t);
        ResetDrains(idx);
        for (int d = 0; d < 4; d++)
        {
            var nb = FindNear(ix + Dx[d], iz + Dz[d], t.BaseY, 0.9f);
            if (nb != null && nb.Nb[d ^ 1] == null) { t.Nb[d] = nb; nb.Nb[d ^ 1] = t; }
        }
        nbrDirty = true;
        if (revived) { bakeQueue.Remove(t); FinishBake(t); }  // its scan was kept: ready at once
        return t;
    }

    private int AllocIndex()
    {
        if (free.Count > 0) return free.Pop();
        // Full: recycle the tile that has been dry the longest (its blood stays on show as a stain,
        // FlowCore.Ghosts.cs). 0.6.3: with blood all over the map every tile still held some liquid
        // (pools take minutes to dry), so none was ever given up: new blood was lost and flows
        // stopped dead at the edge of a tile that couldn't be made. Now, with none dry, the one
        // left alone (nothing laid on it) longest and furthest from the view goes, its liquid
        // frozen into its stain.
        float now = Time.time;
        Vector3 eye = default;
        bool haveEye = false;
        try { if (viewCam != null) { eye = viewCam.transform.position; haveEye = true; } } catch { }
        Tile best = null;
        float bestScore = float.MinValue;
        foreach (var t in slots)
        {
            if (t == null || !t.Ready) continue;
            float dry = now - t.LastWet, quiet = now - t.LastFed;
            float score;
            if (dry >= 1f) score = 1e6f + dry;
            else if (quiet >= 2f)
            {
                float dist = 0f;
                if (haveEye)
                {
                    var c = t.IsWall ? t.Origin + (t.U + t.V) * (S * 0.5f) : new Vector3(t.X0 + S * 0.5f, t.BaseY, t.Z0 + S * 0.5f);
                    dist = Vector3.Distance(c, eye);
                }
                score = Math.Min(quiet, 60f) + dist * 2f;
            }
            else continue;
            if (score > bestScore) { bestScore = score; best = t; }
        }
        if (best == null) { tilesRefused++; return -1; }
        if (now - best.LastWet < 1f) tilesFrozenWet++;
        Release(best);
        return best.Index;
    }

    private int tilesRefused, tilesFrozenWet;

    private void Release(Tile t)
    {
        // (0.6.4) kept whole in the settled store (FlowCore.Settled.cs), else a ghost stain that
        // luminol still finds (FlowCore.Ghosts.cs)
        if (!TrySettle(t)) MakeGhost(t);
        if (t.IsWall)
        {
            if (t.Plane != null && wallTiles.TryGetValue((t.Plane.Id, t.Ix, t.Iz), out var w) && w == t)
            {
                wallTiles.Remove((t.Plane.Id, t.Ix, t.Iz));
                t.Plane.Tiles--;
            }
        }
        else if (map.TryGetValue(Key(t.Ix, t.Iz), out var list)) { list.Remove(t); if (list.Count == 0) map.Remove(Key(t.Ix, t.Iz)); }
        for (int d = 0; d < 4; d++)
        {
            if (t.Nb[d] != null) t.Nb[d].Nb[d ^ 1] = null;
            t.Nb[d] = null;
        }
        if (t.View != null) { t.View.Go.SetActive(false); viewPool.Push(t.View); t.View = null; }
        bakeQueue.Remove(t);
        for (int i = splatB.Count - 1; i >= 0; i--)
            if ((int)splatB[i].x == t.Index) { splatB.RemoveAt(i); splatA.RemoveAt(i); }
        slots[t.Index] = null;
        nbrDirty = simMeshDirty = true;
    }

    private void ClearAll()
    {
        if (slots == null) return;
        foreach (var t in slots)
            if (t?.View != null) { t.View.Go.SetActive(false); viewPool.Push(t.View); t.View = null; }
        Array.Clear(slots, 0, slots.Length);
        map.Clear();
        wallTiles.Clear();
        planes.Clear();
        bareWall.Clear();
        drains.Clear();
        flights.Clear();
        launched.Clear();
        mouths.Clear();
        limbs.Clear();
        ceilingDrips.Clear();
        if (hangFor != null) Array.Clear(hangFor, 0, hangFor.Length);
        ClearPrints();
        slamLandings.Clear();
        ClearLuminol();
        ClearPortals();
        ClearSettled();
        ClearGhosts();
        if (drainSeen != null) { Array.Clear(drainSeen, 0, drainSeen.Length); Array.Clear(drainPending, 0, drainPending.Length); }
        bakeQueue.Clear();
        clearOps.Clear();
        splatA.Clear();
        splatB.Clear();
        frothActive = oxActive = false;
        readEpoch++;                                          // GPU reads still on their way are of the old level
        ClearDeposits();
        bedOps.Clear();
        free.Clear();
        for (int i = T * T - 1; i >= 0; i--) free.Push(i);
        ClearTextures();
        nbrDirty = simMeshDirty = true;
        acc = 0;
    }

    // The game's clear-blood key (BloodPools.Clear): only the blood goes. The scanned tiles stay, and
    // with them the luminol trace (traceRT) of every stain they held, so luminol still finds blood
    // that was "cleaned up" (owner's idea). A new level still clears everything (ClearAll).
    private void ClearBlood()
    {
        if (slots == null) return;
        foreach (var t in slots)
        {
            if (t == null) continue;
            t.Pending.Clear();
            t.Parts.Clear();
            t.MaxDepth = 0f;
        }
        drains.Clear();
        flights.Clear();
        launched.Clear();
        mouths.Clear();
        limbs.Clear();
        ceilingDrips.Clear();
        if (hangFor != null) Array.Clear(hangFor, 0, hangFor.Length);
        ClearPrints();
        SettledOnClearBlood();                                // settled tiles: unstained ghosts (luminol still finds them)
        ClearGhostStains();                                   // (luminol still finds them)
        ClearPortals();
        slamLandings.Clear();
        if (drainSeen != null) { Array.Clear(drainSeen, 0, drainSeen.Length); Array.Clear(drainPending, 0, drainPending.Length); }
        splatA.Clear();
        splatB.Clear();
        frothActive = oxActive = false;
        readEpoch++;                                          // GPU reads still on their way show the old blood
        ClearDeposits();
        var prev = RenderTexture.active;
        try
        {
            foreach (var rt in new[] { sCur, sNext, fCur, fNext, showRT, wCur, wNext, frCur, frNext, drCur, drNext, skCur, skNext })
            {
                RenderTexture.active = rt;
                GL.Clear(false, true, Color.clear);
            }
        }
        finally { RenderTexture.active = prev; }
        acc = 0;
        clearedKeepingTiles++;
    }
    private int clearedKeepingTiles;
    private IntPtr tilesPlayer;                          // the player the tiles were scanned under

    private void ClearTextures()
    {
        var prev = RenderTexture.active;
        try
        {
            foreach (var rt in new[] { sCur, sNext, fCur, fNext, bedRT, showRT, wCur, wNext, frCur, frNext, drCur, drNext, skCur, skNext, traceRT })
            {
                RenderTexture.active = rt;
                GL.Clear(false, true, Color.clear);
            }
        }
        finally { RenderTexture.active = prev; }
    }

    private Tile SpawnNeighbour(Tile t, int d)
    {
        if (t.Nb[d] != null) return t.Nb[d];
        if (t.IsWall) return WallNeighbour(t, d);
        float y = EdgeMean(t, d);
        var nb = FindNear(t.Ix + Dx[d], t.Iz + Dz[d], y, 0.9f);
        if (nb != null)
        {
            if (nb.Nb[d ^ 1] == null) { t.Nb[d] = nb; nb.Nb[d ^ 1] = t; nbrDirty = true; }
            return t.Nb[d];
        }
        return CreateTile(t.Ix + Dx[d], t.Iz + Dz[d], y);
    }

    private float EdgeMean(Tile t, int d)
    {
        if (!t.Ready) return t.BaseY;
        float sum = 0; int n = 0;
        for (int j = 0; j < R; j++)
        {
            int x = d == 0 ? 0 : d == 1 ? R - 1 : j;
            int z = d == 2 ? 0 : d == 3 ? R - 1 : j;
            float b = t.Bed[z * R + x];
            if (b > Void + 1f && b < Wall - 1f) { sum += b; n++; }
        }
        return n > 0 ? sum / n : t.BaseY;
    }

    // =====================================================================
    //  Deposits -> splats
    // =====================================================================

    // Real drops are never all the same: each deposit the game reports gets a random size (a few
    // tiny, most medium, some several times larger) and breaks into one main drop plus a few
    // small satellite droplets thrown around it. Small drops are too thin to flow and stay as
    // separate spots; big ones spread and merge into pools.
    private static readonly System.Random rng = new();

    private static float Gauss()
    {
        double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
        return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
    }

    private float avgMl;                                // running average deposit size

    private void Spatter(Vector3 p, float ml, float froth = 0f)
    {
        float vary = Math.Clamp(Settings.SplatterVariation.Value, 0f, 2f);
        if (vary <= 0f) { Route(p, ml, froth); return; }

        // sizes from tiny specks (6 %) up to 3.5x; the -s^2/2 keeps the average at exactly the
        // game's own amount (without it, random sizes added ~50 % extra blood on average)
        float s = 0.9f * vary;
        float total = ml * Math.Clamp(MathF.Exp(Gauss() * s - 0.5f * s * s), 0.06f, 3.5f);
        float mainShare = 1f - vary * (0.15f + 0.4f * (float)rng.NextDouble());   // 45-85 % at 1
        mainShare = Math.Clamp(mainShare, 0.3f, 1f);
        float mainMl = total * mainShare;

        // A big gush hitting the floor throws short fingers of blood outward from where it
        // lands, so the pool it starts has tendrils instead of being a round blob.
        float tendrils = Math.Clamp(Settings.PoolTendrils.Value, 0f, 1f) * (1f - 0.7f * Settings.Jelly);
        if (tendrils > 0f && mainMl > 0.4f && rng.NextDouble() < 0.75 * tendrils)
        {
            int fingers = 2 + rng.Next(3);
            float each = mainMl * 0.07f;
            float landR = Settings.SplatRadius.Value + Settings.SplatRadiusPerSqrtMl.Value * MathF.Sqrt(mainMl);
            float a0 = (float)(rng.NextDouble() * Math.PI * 2);
            for (int f = 0; f < fingers; f++)
            {
                float a = a0 + f * MathF.PI * 2f / fingers + Gauss() * 0.5f;
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                float len = Math.Clamp(0.035f + 0.05f * MathF.Sqrt(mainMl), 0.03f, 0.16f) * (0.6f + 0.8f * (float)rng.NextDouble());
                SmearLine(p + dir * (landR * 0.8f), p + dir * (landR + len), each);
            }
            mainMl -= each * fingers;
        }
        // a drop that fell from high up bursts where it lands instead of just pooling
        float impact = ImpactAt(p);
        if (impact > 0f)
            mainMl -= FallSplash(p, mainMl, impact, Settings.SplatRadius.Value + Settings.SplatRadiusPerSqrtMl.Value * MathF.Sqrt(mainMl), froth);
        Route(p, mainMl, froth);

        // Big drops landing throw a crown of fine droplets that fly out and land around them,
        // giving pools a ring of spray (as in a headshot pool) instead of a clean blob.
        avgMl = avgMl <= 0f ? ml : avgMl * 0.98f + ml * 0.02f;
        if (total > avgMl * 2.5f && rng.NextDouble() < 0.6 * vary)
        {
            int crown = 2 + rng.Next(5);
            float baseDir = (float)(rng.NextDouble() * Math.PI * 2);
            for (int i = 0; i < crown && FlyBudget(); i++)
            {
                float a = baseDir + Gauss() * 1.4f;
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                var v0 = dir * (0.5f + 1.1f * (float)rng.NextDouble()) + Vector3.up * (0.5f + 0.8f * (float)rng.NextDouble());
                float d = 0.0006f + 0.0012f * (float)rng.NextDouble();      // 0.6-1.8 mm
                Droplets.Launch(p + Vector3.up * 0.005f, v0, d, BloodDroplets.Kind.Spray);
            }
        }

        float rest = total - total * mainShare;
        if (rest <= 0f) return;
        int n = Math.Clamp(1 + (int)(rng.NextDouble() * (3.0 + 4.0 * Math.Sqrt(total)) * vary), 1, 10);
        float mainSigma = Settings.SplatRadius.Value + Settings.SplatRadiusPerSqrtMl.Value * MathF.Sqrt(total * mainShare);
        float throwDir = (float)(rng.NextDouble() * Math.PI * 2);     // satellites lean one way, like real spatter
        Span<float> w = stackalloc float[10];
        float wsum = 0f;
        // squared weights: a couple of medium satellites and several fine specks
        for (int i = 0; i < n; i++) { float r = (float)rng.NextDouble(); w[i] = 0.05f + r * r; wsum += w[i]; }
        for (int i = 0; i < n; i++)
        {
            float a = throwDir + Gauss() * 1.1f;
            float dist = mainSigma * (1.8f + 6f * (float)rng.NextDouble());
            var q = new Vector3(p.x + MathF.Cos(a) * dist, p.y, p.z + MathF.Sin(a) * dist);
            Route(q, rest * w[i] / wsum, froth);
        }
    }

    private int fallSplashesSinceLog;

    // A drop that falls from high up (or lands fast) doesn't just pool: it bursts into a stain with
    // short spines round its rim and satellite specks thrown out around it, wider the harder it hits
    // (from about 2 m/s, a 20 cm fall; full at 5 m/s, about 1.3 m). `impact`: its speed (ImpactAt),
    // `landR`: the stain's radius. Returns the blood it used, to be taken from the drop itself.
    private float FallSplash(Vector3 p, float ml, float impact, float landR, float froth)
    {
        float vary = Math.Clamp(Settings.SplatterVariation.Value, 0f, 2f);
        float k = Math.Clamp((impact - 2f) / 3f, 0f, 1.5f) * (1f - 0.6f * Settings.Jelly);
        if (k <= 0.02f || vary <= 0f || !(ml > 0f) || float.IsNaN(k)) return 0f;
        float boost = (0.5f + 0.5f * vary) * MathF.Sqrt(Math.Max(0.25f, SpatterBoost));
        landR = Math.Clamp(landR, cell, 0.05f);
        float used = 0f;

        // spines: short streaks out from the rim
        int spines = (int)MathF.Round((3f + 5f * (float)rng.NextDouble()) * Math.Min(k, 1f) * boost);
        if (spines > 0)
        {
            float spineMl = ml * Math.Min(0.2f / spines, 0.03f * (0.5f + k));
            float a0 = (float)(rng.NextDouble() * Math.PI * 2);
            for (int i = 0; i < spines; i++)
            {
                float a = a0 + i * MathF.PI * 2f / spines + Gauss() * 0.35f;
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                float len = landR * (0.5f + 1.3f * k) * (0.5f + 0.9f * (float)rng.NextDouble());
                SmearLine(p + dir * (landR * 0.6f), p + dir * (landR * 0.6f + len), spineMl);
                used += spineMl;
            }
        }

        // satellites: fine specks thrown out around it, most close in, a few far
        int sats = Math.Clamp((int)((3f + 9f * k) * boost * (0.6f + 0.8f * (float)rng.NextDouble())), 0, 24);
        if (sats > 0)
        {
            float satMl = ml * Math.Min(0.35f, 0.12f + 0.15f * k);
            float fine = Math.Clamp(landR * 0.18f, cell * 0.45f, 0.006f);
            Span<float> w = stackalloc float[24];
            float wsum = 0f;
            for (int i = 0; i < sats; i++) { float r = (float)rng.NextDouble(); w[i] = 0.1f + r * r; wsum += w[i]; }
            for (int i = 0; i < sats; i++)
            {
                float a = (float)(rng.NextDouble() * Math.PI * 2);
                float far = (float)rng.NextDouble();
                float dist = landR * (1.6f + (3f + 6f * k) * far * far);
                var q = new Vector3(p.x + MathF.Cos(a) * dist, p.y, p.z + MathF.Sin(a) * dist);
                Route(q, satMl * w[i] / wsum, froth, fine * (0.6f + 0.8f * (float)rng.NextDouble()));
            }
            used += satMl;
        }

        // a hard hit throws a few fine droplets back up; they land a little further out
        if (k > 0.5f)
        {
            int up = 1 + rng.Next(3);
            for (int i = 0; i < up && FlyBudget(); i++)
            {
                float a = (float)(rng.NextDouble() * Math.PI * 2);
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                var v0 = dir * (impact * (0.08f + 0.12f * (float)rng.NextDouble())) + Vector3.up * (impact * (0.1f + 0.12f * (float)rng.NextDouble()));
                Droplets.Launch(p + dir * landR + Vector3.up * 0.004f, v0, 0.0005f + 0.0008f * (float)rng.NextDouble(), BloodDroplets.Kind.Spray);
            }
        }
        fallSplashesSinceLog++;
        return Math.Min(used, ml * 0.6f);
    }

    // `sigma`: the landing radius (m) when it is known (the game's own splat size); 0 = from ml
    private void Route(Vector3 p, float ml, float froth = 0f, float sigma = 0f)
    {
        if (PortalTake(p, ml)) return;                         // onto an open portal: it goes through (FlowCore.Portals.cs)
        var t = FindTile(p) ?? CreateTile(Cell(p.x), Cell(p.z), p.y);
        if (t == null) return;
        t.LastWet = Time.time;
        if (!t.Ready)
        {
            if (t.Pending.Count < 1024) t.Pending.Add(new PendingDrop { P = p, Ml = ml, Froth = froth, Sigma = sigma });
            return;
        }
        Splat(t, p, ml, froth, sigma);
    }

    private void Splat(Tile t, Vector3 p, float ml, float froth = 0f, float sigmaWanted = 0f)
    {
        float vol = ml * 1e-6f * Settings.VolumeScale.Value;
        float sigma = sigmaWanted > 0f ? sigmaWanted : Settings.SplatRadius.Value + Settings.SplatRadiusPerSqrtMl.Value * MathF.Sqrt(ml);
        sigma *= Settings.SplatSpreadScale();                          // thick blood lands as compact beads, thin splashes out
        if (t.IsWall) sigma *= WallSplatScale;                         // drops stay compact on a wall
        sigma = Math.Clamp(sigma, cell * 0.45f, 0.1f);                // down to about one cell
        float amp = vol / (2f * MathF.PI * sigma * sigma);
        float sigPx = sigma / cell;
        AddSplat(t, p, sigPx, amp, froth);

        float reach = 3f * sigma, spawnReach = reach + 0.15f;
        float lx = t.LocalU(p), lz = t.LocalV(p);
        float[] dist = { lx, S - lx, lz, S - lz };
        for (int d = 0; d < 4; d++)
        {
            if (dist[d] > spawnReach) continue;
            var nb = SpawnNeighbour(t, d);
            if (nb != null && dist[d] < reach) SplatOnto(nb, p, sigPx, amp, froth, null);
        }
    }

    // A splat is a Gaussian around p, or along the segment p..end when an end is given.
    private void AddSplat(Tile t, Vector3 p, float sigPx, float amp, float froth = 0f, Vector3? end = null)
    {
        int tx = t.Index % T, tz = t.Index / T;
        float cx = tx * R + t.LocalU(p) / cell;
        float cz = tz * R + t.LocalV(p) / cell;
        float ex = cx, ez = cz;
        if (end is Vector3 e)
        {
            ex = tx * R + t.LocalU(e) / cell;
            ez = tz * R + t.LocalV(e) / cell;
        }
        splatA.Add(new Vector4(cx, cz, sigPx, amp));
        if (amp > 0f) t.LastFed = Time.time;
        splatB.Add(new Vector4(t.Index, PackFrothOx(froth), ex, ez));
        if (froth > 0.01f) frothActive = true;
    }

    // A splat's part on a neighbouring tile: now if it is scanned, else once it is (0.6.3).
    private int partsWaitingSinceLog, partsLaidSinceLog;
    private void SplatOnto(Tile nb, Vector3 p, float sigPx, float amp, float froth, Vector3? end)
    {
        if (nb.Ready) { AddSplat(nb, p, sigPx, amp, froth, end); return; }
        if (amp <= 0f || nb.Parts.Count >= 512) return;            // (the mop and splash hollows don't wait)
        nb.Parts.Add(new PendingPart { P = p, End = end ?? p, Line = end.HasValue, SigPx = sigPx, Amp = amp, Froth = froth, Ox = splatOx });
        partsWaitingSinceLog++;
    }

    // A continuous streak of blood from a to b (smears): one splat along the whole segment, given
    // to every ready tile it crosses, so even a fast drag leaves an unbroken line.
    // `sigmaWanted`: the streak's half-width (m); 0 = a fine line.
    private void SmearLine(Vector3 a, Vector3 b, float ml, float sigmaWanted = 0f)
    {
        float lx = b.x - a.x, lz = b.z - a.z;
        float len = MathF.Sqrt(lx * lx + lz * lz);
        if (len < 0.002f || ml <= 0f) { if (ml > 0f) Route(a, ml); return; }
        if (PortalTake(new Vector3((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, (a.z + b.z) * 0.5f), ml)) return;
        float vol = ml * 1e-6f * Settings.VolumeScale.Value;
        float sigma = sigmaWanted > 0f ? Math.Clamp(sigmaWanted, cell * 0.45f, 0.03f)
                                       : Math.Clamp(Settings.SplatRadius.Value * 0.8f, cell * 0.45f, 0.02f);
        float amp = vol / (2f * MathF.PI * sigma * sigma + len * MathF.Sqrt(2f * MathF.PI) * sigma);
        float reach = 3f * sigma;
        int x0 = Cell(Math.Min(a.x, b.x) - reach), x1 = Cell(Math.Max(a.x, b.x) + reach);
        int z0 = Cell(Math.Min(a.z, b.z) - reach), z1 = Cell(Math.Max(a.z, b.z) + reach);
        bool any = false;
        float now = Time.time;
        for (int ix = x0; ix <= x1; ix++)
            for (int iz = z0; iz <= z1; iz++)
            {
                var t = FindNear(ix, iz, a.y, 0.6f);
                if (t == null || !t.Ready) continue;
                AddSplat(t, a, sigma / cell, amp, 0f, b);
                t.LastWet = now;
                any = true;
            }
        if (!any) Route(Vector3.Lerp(a, b, 0.5f), ml);           // no wetted tile there yet
    }

    // =====================================================================
    //  Floor scan
    //  A new floor tile is scanned coarse first: every 8th cell both ways (a 17 x 17 lattice).
    //  Each 8 x 8 block between four lattice cells is then filled in from its corners when it is
    //  plain open floor (all four corners floor and level, and one box test finds nothing standing
    //  on the block), or left empty when nothing at all is there (all four corners drop-off and
    //  the whole column is clear); anything else (a step, an edge, a wall's foot, a body or a
    //  weapon lying there) is scanned cell by cell. A bare floor tile takes ~850 physics queries
    //  instead of ~33,000, so a shotgun's spray over fresh floor goes live within a frame or two
    //  instead of tile after tile over seconds. The budget counts physics queries and time.
    //  (0.5.3 and before: every cell, 4 frames per tile, and only one tile could go live per frame.)
    // =====================================================================

    private const int BakeBlock = 8;
    private const float FlatBlock = 0.006f;     // corners this close in height: one level piece of floor
    private const double BakeMsPerFrame = 3.0;
    private readonly System.Diagnostics.Stopwatch bakeWatch = new();
    private int bakeTilesDone, bakeBlocksFilled, bakeBlocksScanned, bakeQueries, bakeWaitMax;
    private double bakeMsMax, bakeMsNow = BakeMsPerFrame;
    private bool boxBroken;

    private int LatticeCell(int j) => Math.Min(j * BakeBlock, R - 1);
    private bool IsLatticeCell(int x) => x % BakeBlock == 0 || x == R - 1;

    private void BakeStep()
    {
        if (bakeQueue.Count == 0) return;
        if (bakeQueue.Count > bakeWaitMax) bakeWaitMax = bakeQueue.Count;
        bakeWatch.Restart();
        int budget = Math.Max(R, Settings.BakeRaysPerFrame.Value);
        // only tiles made ahead (no blood waiting on any): a third of the time (0.6.1)
        bool waiting = false;
        for (int i = 0; i < bakeQueue.Count && !waiting; i++) waiting = bakeQueue[i].Pending.Count > 0;
        bakeMsNow = waiting ? BakeMsPerFrame : BakeMsPerFrame / 3.0;
        while (budget > 0 && bakeQueue.Count > 0 && bedOps.Count < MaxBedOps
               && bakeWatch.Elapsed.TotalMilliseconds < bakeMsNow)
        {
            // tiles that blood is waiting on go first; ones made ahead (next to a splat) after
            int pick = 0;
            for (int i = 0; i < bakeQueue.Count; i++)
                if (bakeQueue[i].Pending.Count > 0) { pick = i; break; }
            var t = bakeQueue[pick];
            if (!BakeTile(t, ref budget)) break;
            bakeQueue.RemoveAt(pick);
            if (t.IsWall && !FinishWallScan(t)) continue;       // no wall there to hold blood
            FinishBake(t);
            bakeTilesDone++;
        }
        double ms = bakeWatch.Elapsed.TotalMilliseconds;
        if (ms > bakeMsMax) bakeMsMax = ms;
    }

    // As much of one tile's scan (floor, wall or ceiling) as the budget allows; true once it is
    // complete. t.BakeRow counts its progress: the lattice cells first, then the blocks.
    private bool BakeTile(Tile t, ref int budget)
    {
        int nb = (R + BakeBlock - 1) / BakeBlock, side = nb + 1, lattice = side * side;
        while (t.BakeRow < lattice)
        {
            if (budget <= 0 || bakeWatch.Elapsed.TotalMilliseconds >= bakeMsNow) return false;
            int j = t.BakeRow++;
            int x = LatticeCell(j % side), z = LatticeCell(j / side);
            int q = t.IsWall ? ScanWallCell(t, x, z) : ScanCell(t, x, z);
            budget -= q;
            bakeQueries += q;
        }
        while (t.BakeRow < lattice + nb * nb)
        {
            if (budget <= 0 || bakeWatch.Elapsed.TotalMilliseconds >= bakeMsNow) return false;
            int b = t.BakeRow++ - lattice;
            int q = t.IsWall ? BakeWallBlock(t, b % nb, b / nb) : BakeFloorBlock(t, b % nb, b / nb);
            budget -= q;
            bakeQueries += q;
        }
        return true;
    }

    // One 8 x 8 block of a floor tile; returns the physics queries it took.
    private int BakeFloorBlock(Tile t, int bx, int bz)
    {
        int x0 = bx * BakeBlock, z0 = bz * BakeBlock;
        int x1 = Math.Min(x0 + BakeBlock, R) - 1, z1 = Math.Min(z0 + BakeBlock, R) - 1;   // the block's own cells
        int cx0 = LatticeCell(bx), cx1 = LatticeCell(bx + 1), cz0 = LatticeCell(bz), cz1 = LatticeCell(bz + 1);   // its corners
        float h00 = t.Off[cz0 * R + cx0], h10 = t.Off[cz0 * R + cx1], h01 = t.Off[cz1 * R + cx0], h11 = t.Off[cz1 * R + cx1];
        float lo = Math.Min(Math.Min(h00, h10), Math.Min(h01, h11));
        float hi = Math.Max(Math.Max(h00, h10), Math.Max(h01, h11));
        float top = t.BaseY + BakeUp + cell * 0.3f;                    // as high as the per-cell wall test looks
        float cxw = t.X0 + (x0 + x1 + 1) * 0.5f * cell, czw = t.Z0 + (z0 + z1 + 1) * 0.5f * cell;
        float hx = (x1 + 1 - x0) * 0.5f * cell, hz = (z1 + 1 - z0) * 0.5f * cell;
        int queries = 0;

        if (lo > Void + 1f && hi < Wall - 1f && hi - lo <= FlatBlock)
        {
            // level floor at the corners: is anything standing on the block, from just above it up?
            float bottom = hi + 0.003f;
            if (top - bottom < 0.002f) top = bottom + 0.002f;
            queries++;
            if (!BoxBlocked(new Vector3(cxw, (bottom + top) * 0.5f, czw), new Vector3(hx, (top - bottom) * 0.5f, hz)))
            {
                float sx = cx1 > cx0 ? 1f / (cx1 - cx0) : 0f, sz = cz1 > cz0 ? 1f / (cz1 - cz0) : 0f;
                for (int z = z0; z <= z1; z++)
                {
                    float fz = (z - cz0) * sz, wz = t.Z0 + (z + 0.5f) * cell;
                    for (int x = x0; x <= x1; x++)
                    {
                        float fx = (x - cx0) * sx;
                        float a = h00 + (h10 - h00) * fx, b = h01 + (h11 - h01) * fx;
                        float drawn = a + (b - a) * fz;
                        t.Off[z * R + x] = drawn;
                        t.Bed[z * R + x] = drawn + Relief(t.X0 + (x + 0.5f) * cell, wz);   // as ScanCell
                    }
                }
                bakeBlocksFilled++;
                return queries;
            }
        }
        else if (hi < Void + 1f)
        {
            // a drop-off at every corner: if nothing at all is in the column, every cell is one
            float bottom = t.BaseY - BakeDown;
            queries++;
            if (!BoxBlocked(new Vector3(cxw, (bottom + top) * 0.5f, czw), new Vector3(hx, (top - bottom) * 0.5f, hz)))
            {
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) { t.Bed[z * R + x] = Void; t.Off[z * R + x] = Void; }
                bakeBlocksFilled++;
                return queries;
            }
        }

        // a step, an edge, a wall's foot, something lying there: every cell (the corners are done)
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                if (!IsLatticeCell(x) || !IsLatticeCell(z)) queries += ScanCell(t, x, z);
        bakeBlocksScanned++;
        return queries;
    }

    private bool BoxBlocked(Vector3 center, Vector3 half) => BoxBlocked(center, half, NoRotation());

    private bool BoxBlocked(Vector3 center, Vector3 half, Quaternion rot)
    {
        if (boxBroken) return true;
        try { return Physics.CheckBox(center, half, rot, bakeMask, QueryTriggerInteraction.Ignore); }
        catch (Exception e)
        {
            boxBroken = true;                                          // scan every cell, as before
            Plugin.L.LogWarning($"Sanguine: box test unavailable, floors are scanned cell by cell: {e.Message}");
            return true;
        }
    }

    // One floor cell; returns the physics queries it took.
    private int ScanCell(Tile t, int x, int z)
    {
        var o = new Vector3(t.X0 + (x + 0.5f) * cell, t.BaseY + BakeUp, t.Z0 + (z + 0.5f) * cell);
        float v = Void, drawn = Void;
        int queries = 1;
        if (Physics.CheckSphere(o, cell * 0.3f, bakeMask, QueryTriggerInteraction.Ignore)) v = drawn = Wall;
        else
        {
            // Look down for the floor, passing through loose objects (weapons, bodies, props):
            // they move, and a floor scanned on top of them would leave blood hanging in the air.
            float bottom = t.BaseY - BakeDown;
            for (int k = 0; k < 6 && o.y > bottom; k++)
            {
                queries++;
                if (!Physics.Raycast(o, Vector3.down, out RaycastHit hit, o.y - bottom, bakeMask, QueryTriggerInteraction.Ignore)) break;
                if (!IsLoose(hit))
                {
                    drawn = hit.point.y;                      // where the floor really is: pools are drawn on it
                    v = drawn + Relief(o.x, o.z);             // the sim also feels the tiny unevenness
                    break;
                }
                o.y = hit.point.y - 0.002f;
            }
        }
        t.Bed[z * R + x] = v;
        t.Off[z * R + x] = drawn;
        return queries;
    }

    // Tiny unevenness added to scanned floors (like Hemoflow's "relief"), so blood gathers in
    // low spots and runs along them: pools get uneven, lobed outlines instead of circles.
    // World-space, so it lines up across tiles and stays the same when a tile is rescanned.
    private static float Relief(float x, float z)
    {
        float amp = Settings.Relief.Value;
        if (amp <= 0f) return 0f;
        float n = 0.55f * ValueNoise(x / 0.12f, z / 0.12f)       // 12 cm undulation
                + 0.30f * ValueNoise(x / 0.045f + 31.7f, z / 0.045f + 17.3f)   // 4.5 cm
                + 0.15f * ValueNoise(x / 0.018f + 5.1f, z / 0.018f + 63.9f);   // 1.8 cm grain
        return amp * (n - 0.5f);
    }

    private static float Hash(int x, int z)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)z * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
        }
    }

    private static float ValueNoise(float x, float z)
    {
        int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
        float fx = x - ix, fz = z - iz;
        fx = fx * fx * (3f - 2f * fx);
        fz = fz * fz * (3f - 2f * fz);
        float a = Hash(ix, iz), b = Hash(ix + 1, iz), c = Hash(ix, iz + 1), d = Hash(ix + 1, iz + 1);
        return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fz;
    }

    private static bool looseCheckBroken;

    private static bool IsLoose(RaycastHit hit)
    {
        if (looseCheckBroken) return false;
        try
        {
            var rb = hit.collider?.attachedRigidbody;
            return rb != null && !rb.isKinematic;
        }
        catch (Exception e)
        {
            // If this build strips what that needs, scan as before rather than stopping the mod.
            looseCheckBroken = true;
            Plugin.L.LogWarning($"Sanguine: can't tell loose objects apart in this build; floor scans include them. {e.Message}");
            return false;
        }
    }

    private void FinishBake(Tile t)
    {
        // r = surface height (or blocked / drop-off), g = walls: how far the surface stands out from the plane
        stagingData ??= new float[R * R * 4];
        for (int i = 0; i < R * R; i++)
        {
            stagingData[i * 4] = t.Bed[i];
            stagingData[i * 4 + 1] = t.Off != null ? t.Off[i] : 0f;
        }
        // each tile finishing this frame gets its own staging texture (copied into bedRT by RunPasses)
        Texture2D tex;
        if (bedOps.Count < stagingPool.Count) tex = stagingPool[bedOps.Count];
        else { tex = MakeTex(R, R, TextureFormat.RGBAFloat); stagingPool.Add(tex); }
        UploadRaw(tex, stagingData);
        bedOps.Add((t, tex));
        t.Ready = true;
        ShowTile(t);
        simMeshDirty = nbrDirty = true;
        foreach (var d in t.Pending) Splat(t, d.P, d.Ml, d.Froth, d.Sigma);
        t.Pending.Clear();
        if (t.Parts.Count > 0)
        {
            float keepOx = splatOx;
            foreach (var q in t.Parts) { splatOx = q.Ox; AddSplat(t, q.P, q.SigPx, q.Amp, q.Froth, q.Line ? (Vector3?)q.End : null); }
            splatOx = keepOx;
            partsLaidSinceLog += t.Parts.Count;
            t.Parts.Clear();
        }
    }

    // (0.6.4) Sanguine's renderers go on the layer of the surfaces blood lands on: a light only lights
    // (and shadows) the layers in its culling mask, and the game's sun skipped the Default layer the
    // tiles were on, so blood got no sun and no shadow (the player's shadow on it came only from the
    // floor's brightness read under it, so its thin parts, a cat's ears, were lost)
    private static readonly int[] floorLayerSeen = new int[32];
    private int drawLayer = -1;
    private float drawLayerTimer;

    private void UpdateDrawLayer()
    {
        int best = -1, most = 0;
        for (int i = 0; i < 32; i++) if (floorLayerSeen[i] > most) { most = floorLayerSeen[i]; best = i; }
        if (best < 0 || best == drawLayer) return;
        drawLayer = best;
        foreach (var t in slots) if (t?.View != null) t.View.Go.layer = best;
        try { if (dropGo != null) dropGo.layer = best; } catch { }
        if (Settings.DebugLog.Value)
            Plugin.L.LogInfo($"Sanguine: blood drawn on layer {best} '{LayerMask.LayerToName(best)}' (where blood lands most, {most} times), so the level's lights and shadows reach it");
    }

    private void ShowTile(Tile t)
    {
        TileView view = TakeView();
        view.SettledSlot = -1;
        // a wall tile stands in its wall's plane: local x along the wall, y out of it, z up it
        if (drawLayer >= 0) view.Go.layer = drawLayer;
        view.Go.transform.position = t.IsWall ? t.Origin : new Vector3(t.X0, t.BaseY, t.Z0);
        view.Go.transform.rotation = t.IsWall ? BasisRotation(t.U, t.N, t.V) : NoRotation();
        int tx = t.Index % T, tz = t.Index / T;
        view.Rect = new Vector4(tx * R * invA, tz * R * invA, R * invA, R * invA);
        view.Info = new Vector4(t.IsWall ? 1f : 0f, t.IsCeiling ? 1f : 0f, 0, 0);
        view.Lod = -1;
        SetLod(view, LodFor(t, view, CameraPos()));
        view.Go.SetActive(true);
        t.View = view;
    }

    private TileView TakeView()
    {
        TileView view;
        if (viewPool.Count > 0) view = viewPool.Pop();
        else
        {
            var go = new GameObject("CarlFlowTile");
            go.transform.SetParent(root.transform, false);
            // Generic AddComponent<T> is broken by the game's protection (il2cpp cannot build
            // the generic method); the Type overload works. Wrap the pointer, no cast needed.
            var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = surfMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            // per-renderer probes made neighbouring tiles differ in colour: use the level's
            // global ambient and reflections for every tile
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            view = new TileView { Go = go, Renderer = mr, Filter = mf };
        }
        return view;
    }

    // ---- mesh detail by distance ----

    private bool CameraPos(out Vector3 c)
    {
        c = default;
        if (viewCam == null) return false;
        try { c = viewCam.transform.position; return true; }
        catch { viewCam = null; return false; }
    }

    private Vector3? CameraPos()
    {
        if (!CameraPos(out Vector3 c)) return null;
        return c;
    }

    private int LodFor(Tile t, TileView v, Vector3? cam)
    {
        if (cam is not Vector3 c) return 0;
        float h = S * 0.5f;
        Vector3 mid = t.IsWall
            ? new Vector3(t.Origin.x + (t.U.x + t.V.x) * h, t.Origin.y + (t.U.y + t.V.y) * h, t.Origin.z + (t.U.z + t.V.z) * h)
            : new Vector3(t.X0 + h, t.BaseY, t.Z0 + h);
        float dx = mid.x - c.x, dy = mid.y - c.y, dz = mid.z - c.z;
        float d = Math.Max(0f, MathF.Sqrt(dx * dx + dy * dy + dz * dz) - h * 1.41f);   // to its nearest corner, about
        int lod = 0;
        for (int k = 0; k < LodFrom.Length; k++)
        {
            // a little hysteresis, so a tile right at the distance doesn't flip back and forth
            if (d > LodFrom[k] * (v.Lod > k ? 0.9f : 1.1f)) lod = k + 1;
            else break;
        }
        return lod;
    }

    private void SetLod(TileView v, int lod)
    {
        if (lod == v.Lod) return;
        v.Lod = lod;
        v.Filter.sharedMesh = lodMesh[lod];
        v.Info.z = lodStep[lod];
        mpb.Clear();
        mpb.SetVector(Id("_TileRect"), v.Rect);
        mpb.SetVector(Id("_TileInfo"), v.Info);
        if (v.SettledSlot >= 0) SettledProperties(v);         // drawn from the settled store
        v.Renderer.SetPropertyBlock(mpb);
    }

    private void UpdateLods()
    {
        var cam = CameraPos();
        if (cam == null) return;
        foreach (var t in slots)
            if (t?.View != null) SetLod(t.View, LodFor(t, t.View, cam));
        UpdateSettledLods(cam);
    }

    // =====================================================================
    //  Simulation
    // =====================================================================

    private Vector4 TileRect(int idx) => new(idx % T * R * invA, idx / T * R * invA, R * invA, R * invA);

    private void Simulate()
    {
        float step = 1f / Math.Clamp(Settings.StepRate.Value, 30f, 600f);
        acc += Math.Min(Time.deltaTime, 0.1f);

        if (nbrDirty) UploadNeighbours();
        if (simMeshDirty) RebuildSimMesh();
        if (Time.unscaledTime - camScanAt > 1f) ScanCameras();
        PollReadbacks();

        var prevTarget = RenderTexture.active;
        try { RunPasses(step); }
        finally { RenderTexture.active = prevTarget; }
        UpdateLods();

        Shader.SetGlobalTexture(Id("_CFStateTex"), sCur);
        Shader.SetGlobalTexture(Id("_CFBedTex"), bedRT);
        Shader.SetGlobalTexture(Id("_CFShowTex"), showRT);
        // drawn thickness follows Thickness (jelly stands tall) and Pool height
        float jelly = Settings.Jelly;
        float thick = Math.Max(0f, Settings.PoolThickness.Value) * Math.Max(0f, Settings.DepthExaggeration.Value) * Settings.LookThickScale();
        Shader.SetGlobalVector(Id("_CFDepth"), new Vector4(thick, Math.Max(1e-5f, Settings.PoolRoundness.Value * (1f - 0.3f * jelly)), 0, 0));
        Shader.SetGlobalFloat(Id("_CFCell"), cell);
        Shader.SetGlobalVector(Id("_CFLook"), new Vector4(600f, 0.0002f, 0.0004f, Math.Max(0f, Settings.DepthExaggeration.Value)));
        // w = opacity (CARL Blood Colors' "stain and droplet opacity" slider; 1 = solid)
        Shader.SetGlobalVector(Id("_CFTint"), new Vector4(Math.Clamp(Settings.Brightness.Value, 0f, 4f),
            Math.Clamp(Settings.Shine.Value, 0f, 1f), Math.Clamp(Settings.Variation.Value, 0f, 2f), ColorModLink.Opacity()));
        var bloodColor = Settings.BloodColorForShader();
        if (ColorModLink.TryGetColor(bloodColor, out var picked)) bloodColor = picked;   // CARL Blood Colors
        Shader.SetGlobalVector(Id("_CFColor"), bloodColor);
        float refl = Math.Clamp(Settings.Reflections.Value, 0f, 1f);
        Shader.SetGlobalVector(Id("_CFReflect"), new Vector4(refl, DepthTextureFor((refl > 0f && WetPoolInView()) || WoundPoolInView()) ? 1f : 0f, 0, 0));
        // jelly barely ripples and keeps smooth, rounded outlines
        // (0.6.4: owner found jelly at 25 still too ripply / watery: drop ripples 0.05x at full jelly,
        // and the shader also stills the broad undulation and flattens what ripples are left)
        // (then: ripples a bit lower at every thickness: x 0.7, the broad undulation 0.025 -> 0.017)
        Shader.SetGlobalVector(Id("_CFRipple"), new Vector4(Math.Clamp(Settings.Ripples.Value, 0f, 3f) * 0.7f * (1f - 0.95f * jelly),
            Math.Clamp(Settings.EdgeDetail.Value, 0f, 2f) * (1f - 0.6f * jelly), jelly, 0));
        // how brightly the room lights the blood (CarlFlowRoom.cginc): x = strength, y = floor
        // brightness that reads as full light, z/w = darkest/brightest
        Shader.SetGlobalVector(Id("_CFRoom"), new Vector4(Math.Clamp(Settings.RoomLight.Value, 0f, 1f),
            Math.Clamp(Settings.RoomLightLevel.Value, 0.05f, 1f), 0.06f, 1.6f));
        Shader.SetGlobalFloat(Id("_CFGridStep"), 1f / gridQuads);
    }

    // The cameras that draw the world (checked once a second, since the game may swap cameras),
    // and the one the player looks through (for how detailed each tile's mesh needs to be).
    private readonly List<Camera> cams = new();
    private float camScanAt = -99f;

    private void ScanCameras()
    {
        camScanAt = Time.unscaledTime;
        cams.Clear();
        viewCam = null;
        try
        {
            // (Camera.allCameras is stripped from this game: list them like bodies)
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Camera>());
            if (all != null)
                for (int i = 0; i < all.Length; i++)
                {
                    var o = all[i];
                    if (o == null) continue;
                    var c = new Camera(o.Pointer);                 // no casts (see NativeLoad)
                    if (c.gameObject != null && c.gameObject.activeInHierarchy && c.enabled && c.targetTexture == null) cams.Add(c);
                }
        }
        catch { /* fall back to the main camera */ }
        try
        {
            var m = Camera.main;
            if (cams.Count == 0 && m != null) cams.Add(m);
            if (m != null && m.enabled) viewCam = m;
        }
        catch { /* no main camera */ }
        if (viewCam == null)
            foreach (var c in cams)
                if (viewCam == null || c.depth > viewCam.depth) viewCam = c;   // drawn last: the view
    }

    // Mirror reflections in pools are found on screen, which needs the camera's depth texture.
    // This game's camera has none, and turning it on makes Unity draw the whole level a second
    // time each frame (a depth pre-pass), so it is only on while wet blood is in view and taken
    // off again a few seconds after (cameras that had one already are left alone).
    private float depthCheckAt = -99f, wetSeenAt = -99f;
    private bool depthOk, depthBroken, depthLogged, depthWanted;
    private readonly HashSet<IntPtr> depthAddedTo = new();

    private bool WetPoolInView()
    {
        float now = Time.time;
        if (Time.unscaledTime - wetSeenAt < 3f) return true;          // keep it a while: no flicker
        foreach (var t in slots)
        {
            if (t?.View == null || !t.Ready) continue;
            if (t.MaxDepth < 2e-5f && now - t.LastWet > 1f) continue;   // dry: nothing mirrors in it
            bool seen;
            try { seen = t.View.Renderer.isVisible; }
            catch { seen = true; }
            if (!seen) continue;
            wetSeenAt = Time.unscaledTime;
            return true;
        }
        return false;
    }

    private bool DepthTextureFor(bool want, bool force = false)
    {
        if (depthBroken) return false;
        float now = Time.unscaledTime;
        if (!force && want == depthWanted && now - depthCheckAt < 1f) return depthOk;
        depthCheckAt = now;
        depthWanted = want;
        try
        {
            if (force || now - camScanAt > 1f) ScanCameras();
            bool any = false;
            foreach (var cam in cams)
            {
                if (cam == null || !cam.enabled || cam.targetTexture != null) continue;
                var mode = cam.depthTextureMode;
                bool has = (mode & DepthTextureMode.Depth) != 0, ours = depthAddedTo.Contains(cam.Pointer);
                if (want && !has)
                {
                    cam.depthTextureMode = mode | DepthTextureMode.Depth;
                    depthAddedTo.Add(cam.Pointer);
                    if (!depthLogged) Plugin.L.LogInfo($"Sanguine: turned on the depth texture of camera '{cam.name}' for reflections in pools (only while wet blood is in view)");
                    depthLogged = true;
                    any = true;
                }
                else if (!want && has && ours)
                {
                    cam.depthTextureMode = mode & ~DepthTextureMode.Depth;
                    depthAddedTo.Remove(cam.Pointer);
                }
                else if (has)
                {
                    if (!depthLogged && !ours) Plugin.L.LogInfo($"Sanguine: camera '{cam.name}' already has a depth texture; reflections in pools use it");
                    depthLogged = true;
                    any = true;
                }
            }
            if (force && !want) depthAddedTo.Clear();
            depthOk = any;
        }
        catch (Exception e)
        {
            depthBroken = true;
            depthOk = false;
            Plugin.L.LogWarning($"Sanguine: can't use the camera's depth texture, so pools reflect only the room: {e.Message}");
        }
        return depthOk;
    }

    // Every texture/value a pass reads is set before its SetPass, which binds them.
    private void RunPasses(float step)
    {
        float damp = Math.Max(0f, Settings.FlowDamping.Value);
        // Thickness: how viscous blood is. Flow is that many times slower, and thin films need
        // more depth before they move freely, so pools stay rounder and runs creep.
        // (0.25 runs like water, 25 barely moves, like jelly: the menu's fun range)
        // Above real blood it also holds together (Settings.Jelly): edges hold deeper, it takes a
        // steeper surface to move at all and walls hold on to more; below, it runs out flat.
        float thick = Settings.ThickNow;
        var atlas = new Vector4(A, invA, R, T);
        Shader.SetGlobalVector(Id("_CFAtlas"), atlas);
        Shader.SetGlobalVector(Id("_CFSim"), new Vector4(step, Math.Clamp(Settings.Gravity.Value, 0f, 100f) / thick, cell, MathF.Exp(-damp * step)));
        // clotting, drying and darkening all follow DryingSpeed (0 = blood stays fresh forever)
        float clot = Settings.ClotTime();
        Shader.SetGlobalVector(Id("_CFFluid"), new Vector4(Settings.YieldDepth.Value * Settings.YieldScale(),
            Math.Max(1e-5f, Settings.FrontDepth.Value * MathF.Sqrt(thick)), Math.Max(0.1f, Settings.MobilityPower.Value), clot));
        // a pool's edge only creeps onto dry floor this deep (a third of that on floor wetted before);
        // on walls, blood only runs on (down, or off an edge) once it has gathered WallStick deep;
        // jelly does not reach out in tendrils
        Shader.SetGlobalVector(Id("_CFHold"), new Vector4(Math.Max(0f, Settings.SpreadDepth.Value) * Settings.HoldScale(), 0.35f,
            Math.Max(0f, Settings.WallStick.Value) * Settings.StickScale(),
            Math.Clamp(Settings.PoolTendrils.Value, 0f, 1f) * (1f - 0.7f * Settings.Jelly)));
        Shader.SetGlobalVector(Id("_CFDry"), new Vector4(Settings.EvaporationNow(), Settings.DryRateNow(),
            Settings.StainPerWetting.Value, Settings.OxidiseTime()));
        Shader.SetGlobalVector(Id("_CFStatsSize"), new Vector4(2 * T, T, 0, 0));
        // clot skin starts forming an eighth of the way to a full clot (~30 s at the default 240)
        // and covers fully about 40 s later
        float skinK = Math.Clamp(Settings.ClotSkin.Value, 0f, 2f);
        skinOn = skinK > 0f;
        Shader.SetGlobalVector(Id("_CFSkinP"), new Vector4(clot * 0.12f, clot * 0.17f, skinK, 0));
        // serum ring round old pools: from a full clot, fully out at 2.5 clots
        Shader.SetGlobalVector(Id("_CFSerum"), new Vector4(Math.Clamp(Settings.SerumSeparation.Value, 0f, 2f), clot, clot * 1.5f, 0));

        // new tiles: wipe their region, then copy in the scanned floor
        foreach (int idx in clearOps)
            foreach (var rt in new[] { sCur, sNext, fCur, fNext, showRT, wCur, wNext, frCur, frNext, drCur, drNext, skCur, skNext, traceRT })
                DrawPass(rt, 3, idx);
        clearOps.Clear();
        RunGhostRestores();                                   // tiles made where a ghost lay take its trace back
        RunSettledRestores();                                 // (0.6.4) settled tiles woken: all of their state back
        DrySettled();                                         // and the ones still settled dry on the same clock
        foreach (var (bt, tex) in bedOps)
        {
            if (slots[bt.Index] != bt) continue;                       // released again since its scan
            Shader.SetGlobalTexture(Id("_CFSrc"), tex);
            DrawPass(bedRT, 2, bt.Index);
        }
        bedOps.Clear();

        Shader.SetGlobalTexture(Id("_CFBed"), bedRT);
        Shader.SetGlobalTexture(Id("_CFNbr"), nbrTex);
        Shader.SetGlobalTexture(Id("_CFSplats"), splatTex);
        Shader.SetGlobalTexture(Id("_CFSplatRange"), splatRangeTex);
        Shader.SetGlobalTexture(Id("_CFTiles"), tileTex);
        Shader.SetGlobalTexture(Id("_CFPush"), pushTex);
        Shader.SetGlobalTexture(Id("_CFPushMask"), pushMaskTex);
        Shader.SetGlobalFloat(Id("_CFPushCount"), UploadPushers());

        int steps = 0, maxSteps = Math.Clamp(Settings.MaxStepsPerFrame.Value, 1, 32);
        bool anyTiles = simRects.Count > 0;
        bool ripples = Settings.Ripples.Value > 0f;
        // ripples travel ~0.3 m/s and fade within about half a second
        Shader.SetGlobalVector(Id("_CFWaveP"), new Vector4(0.3f, 0.35f, MathF.Exp(-step / 0.35f), 0));
        // froth bubbles pop over a couple of minutes
        Shader.SetGlobalVector(Id("_CFFrothP"), new Vector4(MathF.Exp(-step / 120f), 0, 0, 0));
        int splatCount = 0;
        if (anyTiles && acc >= step) splatCount = UploadSplats();

        while (anyTiles && acc >= step && steps < maxSteps)
        {
            Shader.SetGlobalFloat(Id("_CFSplatCount"), steps == 0 ? splatCount : 0);

            Shader.SetGlobalTexture(Id("_CFState"), sCur);
            Shader.SetGlobalTexture(Id("_CFFlux"), fCur);
            DrawQuads(fNext, 0, FullRect, simRects);

            Shader.SetGlobalTexture(Id("_CFFlux"), fNext);
            DrawQuads(sNext, 1, FullRect, simRects);

            // what this step sent over edges (carried on by the plugin: down faces, drips)
            Shader.SetGlobalTexture(Id("_CFDrain"), drCur);
            DrawQuads(drNext, PassDrain, FullRect, simRects);
            (drCur, drNext) = (drNext, drCur);

            // visual ripples, excited by how the depth just changed
            Shader.SetGlobalTexture(Id("_CFStateOld"), sCur);
            Shader.SetGlobalTexture(Id("_CFState"), sNext);
            if (ripples)
            {
                Shader.SetGlobalTexture(Id("_CFWave"), wCur);
                DrawQuads(wNext, 6, FullRect, simRects);
                (wCur, wNext) = (wNext, wCur);
            }

            // lung froth and oxygen, carried along by this step's flow (only once any has been spilled)
            if (frothActive || oxActive)
            {
                Shader.SetGlobalTexture(Id("_CFFlux"), fNext);
                Shader.SetGlobalTexture(Id("_CFFroth"), frCur);
                DrawQuads(frNext, PassFroth, FullRect, simRects);
                (frCur, frNext) = (frNext, frCur);
            }

            // clot skin: forms on settled, ageing pools; torn where blood moves or something passes
            if (skinOn)
            {
                Shader.SetGlobalTexture(Id("_CFSkin"), skCur);
                DrawQuads(skNext, PassSkin, FullRect, simRects);
                (skCur, skNext) = (skNext, skCur);
            }

            (sCur, sNext) = (sNext, sCur);
            (fCur, fNext) = (fNext, fCur);
            acc -= step;
            steps++;
        }
        Shader.SetGlobalFloat(Id("_CFSplatCount"), 0);
        if (steps >= maxSteps) acc = 0;                       // running behind: drop the backlog
        if (steps > 0 && splatCount > 0)
        {
            splatA.RemoveRange(0, splatCount);
            splatB.RemoveRange(0, splatCount);
        }
        stepsSinceLog += steps;

        // smoothed depth and residue for drawing (pool outlines and the rounded rim)
        if (anyTiles)
        {
            Shader.SetGlobalTexture(Id("_CFState"), sCur);
            DrawQuads(showRT, 5, FullRect, simRects);
            if (steps > 0) DrawQuads(traceRT, PassTrace, FullRect, simRects);   // luminol's memory of every stain
        }
        Shader.SetGlobalTexture(Id("_CFTraceTex"), traceRT);
        Shader.SetGlobalTexture(Id("_CFShowTex"), showRT);
        Shader.SetGlobalTexture(Id("_CFWaveTex"), wCur);
        Shader.SetGlobalTexture(Id("_CFFrothTex"), frCur);
        Shader.SetGlobalTexture(Id("_CFSkinTex"), skCur);
        Shader.SetGlobalVector(Id("_CFFrothLook"), new Vector4(frothActive ? Math.Clamp(Settings.LungFroth.Value, 0f, 2f) : 0f,
                                                                       oxActive ? OxStrength : 0f, 0, 0));
        Shader.SetGlobalFloat(Id("_CFOx"), OxStrength);

        // coarse wetness map for the CPU (splashes only in pools; smears pick up blood); not
        // drawn again while the last one is still on its way back
        if (anyTiles && !coverPending && (coverTimer += Time.unscaledDeltaTime) > 0.25f)
        {
            coverTimer = 0;
            Shader.SetGlobalTexture(Id("_CFState"), sCur);
            Shader.SetGlobalTexture(Id("_CFDrain"), drCur);
            Shader.SetGlobalVector(Id("_CFCoverSize"), new Vector4(T * CoverBlocks, CoverBlocks, 0, 0));
            DrawQuads(coverRT, PassCover, FullRect, UnitRect);
            RequestCoverage();
        }

        if (anyTiles && !statsPending && (statsTimer += Time.unscaledDeltaTime) > 0.5f)
        {
            statsTimer = 0;
            Shader.SetGlobalTexture(Id("_CFState"), sCur);
            DrawPass(statsRT, 4, -1);
            RequestStats();
        }
    }

    // =====================================================================
    //  Things moving through the blood
    //  Every frame, bodies, limbs, props and the player touching the floor over a wet tile
    //  become "pushers": a footprint (centre, radius) and a velocity, measured from how far
    //  each collider moved since the last frame (works for ragdolls, held props and the
    //  character controller alike). The sim carries blood under them along at that velocity.
    // =====================================================================

    private const int MaxPushers = 32;

    private struct Pusher
    {
        public float X, Z, Radius, Strength, Vx, Vz, FloorY, Press, Speed, PX, PZ;   // PX/PZ: contact last frame
    }

    private readonly List<Pusher> pushers = new();
    // where each movable collider was when last looked at, and when (0.6.1: kept across frames, so a
    // tile can be looked at every few frames while what is on it lies still)
    private struct Seen { public Vector3 C; public Vector2 Contact; public float T; public bool HasContact; }
    private readonly Dictionary<IntPtr, Seen> seenAt = new();
    private readonly Dictionary<IntPtr, float> splashReadyAt = new();
    private readonly HashSet<IntPtr> seenCols = new(), movingCols = new();
    // what each collider is (0.6.0: asked once, not every frame): 0 scenery, 1 moves (rigidbody), 2 the player
    private readonly Dictionary<IntPtr, byte> colKind = new();
    private float colKindClearAt;
    private Il2CppReferenceArray<Collider> overlapBuf;
    private bool overlapNonAllocBroken, overlapRawChecked, overlapRawOk;
    private bool pushBroken;
    private int pushersSinceLog, splashesSinceLog, smearDropsSinceLog;
    private long pushLooksSinceLog, pushCollidersSinceLog, pushMovableSinceLog;
    private int pushFramesSinceLog;
    private static readonly List<IntPtr> staleKeys = new();

    // blood a collider has picked up, and its streak lines (offsets across its footprint, -1..1)
    private struct Carry { public float Ml, O0, O1, O2, O3; public int Lines; }
    private readonly Dictionary<IntPtr, Carry> carry = new();

    // element i of an il2cpp object array, read straight from its memory (header: klass, monitor,
    // bounds, length = 4 pointers on 64-bit; checked once against the indexer before it is used)
    private static IntPtr RawElement(Il2CppReferenceArray<Collider> a, int i)
        => System.Runtime.InteropServices.Marshal.ReadIntPtr(a.Pointer, IntPtr.Size * 4 + i * IntPtr.Size);

    private string PushStatus()
    {
        int f = Math.Max(1, pushFramesSinceLog);
        return $"pusher checks a frame: {pushLooksSinceLog / (float)f:0.#} tiles, {pushCollidersSinceLog / (float)f:0} colliders " +
               $"({pushMovableSinceLog / (float)f:0.#} movable), colliders known {colKind.Count}";
    }

    private void GatherPushers(float dt)
    {
        pushers.Clear();
        float strength = Math.Max(0f, Settings.DragPush.Value);
        float carryK = Math.Max(0f, Settings.SmearCarry.Value);
        float frothK = frothBroken ? 0f : Math.Max(0f, Settings.LungFroth.Value);
        bool splashes = Settings.Splashes.Value;
        if (pushBroken || (strength <= 0f && !splashes && carryK <= 0f && frothK <= 0f) || dt <= 1e-5f) return;   // off, or game paused

        try
        {
            seenCols.Clear();
            movingCols.Clear();
            float now = Time.time;
            int frame = Time.frameCount;
            int playerLayer = BloodDroplets.PlayerLayer;
            int mask = ~(1 << 2);                                   // everything but Ignore Raycast
            if (now > colKindClearAt || colKind.Count > 8192)
            {
                colKind.Clear();
                colKindClearAt = now + 10f;
                staleKeys.Clear();
                foreach (var kv in seenAt) if (now - kv.Value.T > 2f) staleKeys.Add(kv.Key);
                foreach (var k in staleKeys) seenAt.Remove(k);
            }
            overlapBuf ??= new Il2CppReferenceArray<Collider>(256);
            pushFramesSinceLog++;

            foreach (var t in slots)
            {
                if (t == null || !t.Ready || t.IsWall || now - t.LastWet > 120f) continue;
                if (frame < t.PushQuietUntil) continue;            // nothing moving over it lately: not every frame
                var center = new Vector3(t.X0 + S * 0.5f, t.BaseY + 0.25f, t.Z0 + S * 0.5f);
                var half = new Vector3(S * 0.5f + 0.3f, 0.45f, S * 0.5f + 0.3f);
                Il2CppReferenceArray<Collider> cols;
                int found;
                bool raw = false;
                if (!overlapNonAllocBroken)
                {
                    try
                    {
                        found = Physics.OverlapBoxNonAlloc(center, half, overlapBuf, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                        cols = overlapBuf;
                    }
                    catch (Exception e)
                    {
                        overlapNonAllocBroken = true;
                        Plugin.L.LogWarning($"Sanguine: falling back to allocating overlap queries: {e.Message}");
                        continue;
                    }
                    // the colliders' addresses straight from the array (0.6.1): scenery, most of what a
                    // box finds, never gets a managed wrapper made for it. Checked once against the indexer.
                    if (!overlapRawChecked && found > 0)
                    {
                        overlapRawChecked = true;
                        var c0 = cols[0];
                        overlapRawOk = c0 != null && RawElement(cols, 0) == c0.Pointer;
                        if (!overlapRawOk) Plugin.L.LogInfo("Sanguine: overlap results read through wrappers (array layout differs)");
                    }
                    raw = overlapRawOk;
                }
                else
                {
                    cols = Physics.OverlapBox(center, half, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                    found = cols != null ? cols.Length : 0;
                }
                if (cols == null) continue;
                pushLooksSinceLog++;
                pushCollidersSinceLog += found;

                bool moving = false;
                for (int i = 0; i < found; i++)
                {
                    IntPtr key;
                    Collider col = null;
                    if (raw) key = RawElement(cols, i);
                    else
                    {
                        col = cols[i];
                        key = col != null ? col.Pointer : IntPtr.Zero;
                    }
                    if (key == IntPtr.Zero) continue;
                    if (!colKind.TryGetValue(key, out byte kind))
                    {
                        col ??= new Collider(key);
                        bool pl = playerLayer > 0 && col.gameObject.layer == playerLayer;
                        kind = pl ? (byte)2 : col.attachedRigidbody != null ? (byte)1 : (byte)0;
                        colKind[key] = kind;
                    }
                    if (kind == 0) continue;                        // static scenery
                    if (!seenCols.Add(key))
                    {
                        if (movingCols.Contains(key)) moving = true;
                        continue;
                    }
                    pushMovableSinceLog++;
                    col ??= new Collider(key);
                    bool isPlayer = kind == 2;

                    var bb = col.bounds;
                    Vector3 c = bb.center;
                    bool known = seenAt.TryGetValue(key, out var was) && now - was.T < 0.25f && now - was.T > 1e-5f;
                    var rec = new Seen { C = c, T = now };
                    float dtc = known ? now - was.T : dt;
                    Vector3 vel = known ? (c - was.C) / dtc : Vector3.zero;
                    // still: lying where it was (a body at rest, a prop on the floor). A tile with only
                    // still things on it is looked at again in a few frames, like an empty one.
                    bool still = known && vel.x * vel.x + vel.z * vel.z < 0.0009f && Math.Abs(vel.y) < 0.05f;
                    if (!still) { moving = true; movingCols.Add(key); }
                    seenAt[key] = rec;
                    if (!known || vel.sqrMagnitude > 900f) continue; // first look, or teleported

                    // the floor under it, from the scanned floor of the tile it is over
                    var tile = TileOver(c, t);
                    float fy = BedAt(tile, c);
                    if (fy > Wall - 1f || fy < Void + 1f) continue;
                    if (bb.min.y > fy + 0.05f) continue;            // not touching the floor

                    float speed = MathF.Sqrt(vel.x * vel.x + vel.z * vel.z);
                    float press = Math.Clamp(-vel.y / 1.5f, 0f, 1f);
                    Vector3 cp = new Vector3(c.x, fy, c.z);
                    // where exactly it touches only matters while it moves (a body lying still in a
                    // pool only soaks blood up, for which its centre will do)
                    if (speed > 0.04f || press > 0.05f)
                        try { cp = col.ClosestPoint(cp); } catch { /* non-convex collider: use the centre */ }

                    var ext = bb.extents;
                    float radius = Math.Clamp(Math.Min(ext.x, ext.z) * 1.1f, 0.025f, 0.3f);

                    // where it touched when last looked at: the push sweeps the whole path in between
                    var here = new Vector2(cp.x, cp.z);
                    var before = here;
                    if (was.HasContact && (was.Contact - here).sqrMagnitude < 1f) before = was.Contact;
                    rec.Contact = here;
                    rec.HasContact = true;
                    seenAt[key] = rec;

                    if (strength > 0f && (speed > 0.04f || press > 0.05f))
                        pushers.Add(new Pusher
                        {
                            X = cp.x, Z = cp.z, Radius = radius, Strength = isPlayer ? strength * 1.5f : strength,
                            Vx = vel.x, Vz = vel.z, FloorY = fy, Press = press, Speed = speed + press,
                            PX = before.x, PZ = before.y
                        });

                    float wetHere = WetAt(tile, cp);              // liquid under/near it (~6 cm)

                    // something hitting a pool hard throws droplets out of it
                    if (splashes && vel.y < -1.5f && wetHere > 0.0003f &&
                        (!splashReadyAt.TryGetValue(key, out float ready) || now >= ready))
                    {
                        splashReadyAt[key] = now + 0.4f;
                        // the player lands with their whole weight: as big as a heavy body
                        Splash(new Vector3(cp.x, fy, cp.z), vel, isPlayer ? Math.Max(radius, 0.22f) : radius, wetHere, tile);
                    }

                    // Smears: things moving through a pool pick blood up and paint it behind them
                    // as a few thin parallel streaks. Each streak is a continuous line from where it
                    // was last frame to where it is now, so fast drags leave unbroken smears; the
                    // carried blood runs out over roughly half a metre to a metre.
                    if (carryK > 0f)
                    {
                        if (!carry.TryGetValue(key, out var cs))
                        {
                            cs.Lines = 2 + rng.Next(3);
                            cs.O0 = (float)rng.NextDouble() * 2f - 1f; cs.O1 = (float)rng.NextDouble() * 2f - 1f;
                            cs.O2 = (float)rng.NextDouble() * 2f - 1f; cs.O3 = (float)rng.NextDouble() * 2f - 1f;
                        }
                        // the player tramples through: picks up more and drags it much further
                        float cap = 10f * Math.Clamp(radius / 0.1f, 0.3f, 2f) * (isPlayer ? 2f : 1f);
                        float runOut = isPlayer ? 1.5f : 0.45f;            // metres to give most of it back
                        if (wetHere > 0.0002f)
                            cs.Ml = Math.Min(cap, cs.Ml + (0.4f + speed) * 1.8f * carryK * dtc * (isPlayer ? 2f : 1f));
                        float moved = (here - before).magnitude;
                        if (speed > 0.12f && moved > 0.002f && cs.Ml > 0.005f)
                        {
                            float dxn = vel.x / speed, dzn = vel.z / speed;      // direction of motion
                            float give = cs.Ml * (1f - MathF.Exp(-moved / runOut));
                            float back = radius * 0.3f;
                            for (int j = 0; j < cs.Lines; j++)
                            {
                                float off = (j == 0 ? cs.O0 : j == 1 ? cs.O1 : j == 2 ? cs.O2 : cs.O3) * radius * 0.8f;
                                var a = new Vector3(before.x - dxn * back - dzn * off, fy, before.y - dzn * back + dxn * off);
                                var b2 = new Vector3(here.x - dxn * back - dzn * off, fy, here.y - dzn * back + dxn * off);
                                SmearLine(a, b2, give / cs.Lines);
                            }
                            cs.Ml -= give;
                            smearDropsSinceLog += cs.Lines;
                        }
                        cs.Ml *= MathF.Exp(-dtc / 20f);               // wipes off / dries over time
                        carry[key] = cs;
                    }
                }
                // nothing moving over it (empty, or only things lying still): look again in 3-5
                // frames (spread so tiles take turns)
                if (!moving) t.PushQuietUntil = frame + 3 + (t.Index % 3);
            }
            if (seenAt.Count > 4096) seenAt.Clear();
            if (splashReadyAt.Count > 512) splashReadyAt.Clear();
            if (carry.Count > 1024) carry.Clear();
            if (frothK > 0f) RefreshFrothSources(now);

            if (pushers.Count > MaxPushers) pushers.Sort((a, b) => b.Speed.CompareTo(a.Speed));
            pushersSinceLog = Math.Max(pushersSinceLog, pushers.Count);
        }
        catch (Exception e)
        {
            // If this game build strips something this needs, keep the rest of the blood running.
            pushBroken = true;
            pushers.Clear();
            Plugin.L.LogWarning($"Sanguine: blood reacting to moving objects is off in this game build: {e.Message}");
        }
    }

    // =====================================================================
    //  Lung froth
    //  Once a second every RagdollBody in the scene is listed, and the ones whose lungs or
    //  airway are wounded (HumanoidInjuries.lungHit / airwayHit / BlastLung) become froth
    //  sources at their chest and head (positions refreshed four times a second). Blood landing
    //  close below those comes out frothy, and the sim carries the froth along as it flows.
    //  (The game strips GetComponent(Type), so bodies are listed rather than looked up from
    //  colliders.)
    // =====================================================================

    private struct FrothBody
    {
        public RagdollBody Body;
        public float Strength;
        public Vector3 Chest, Head;
    }

    private readonly List<RagdollBody> bodies = new();
    private readonly List<FrothBody> frothSources = new();
    private bool frothBroken;
    private float frothRefreshAt, bodiesListedAt = -99f;
    private int frothDropsSinceLog;

    // every body in the scene, listed once a second (froth and cavities use it)
    private bool bodiesBroken, findByTypeBroken;
    private void ListBodies(float now)
    {
        if (bodiesBroken || now - bodiesListedAt < 1f) return;
        bodiesListedAt = now;
        try
        {
            bodies.Clear();
            // the scene's active bodies only, unsorted (0.6.0; FindObjectsOfTypeAll also scans every
            // loaded asset, a hitch once a second); the old way if this game build lacks it
            Il2CppReferenceArray<Object> all = null;
            if (!findByTypeBroken)
            {
                try { all = Object.FindObjectsByType(Il2CppType.Of<RagdollBody>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None); }
                catch (Exception e)
                {
                    findByTypeBroken = true;
                    Plugin.L.LogWarning($"Sanguine: listing bodies the slow way: {e.Message}");
                }
            }
            if (findByTypeBroken) all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<RagdollBody>());
            if (all != null)
                for (int i = 0; i < all.Length; i++)
                {
                    var o = all[i];
                    if (o == null) continue;
                    var b = new RagdollBody(o.Pointer);           // no casts (see NativeLoad)
                    if (b.gameObject != null && b.gameObject.activeInHierarchy) bodies.Add(b);   // not prefabs
                }
            IndexBodies();
        }
        catch (Exception e)
        {
            bodiesBroken = true;
            bodies.Clear();
            Plugin.L.LogWarning($"Sanguine: cannot list bodies in this game build (no lung froth or wound pools): {e.Message}");
        }
    }

    private void RefreshFrothSources(float now)
    {
        if (now < frothRefreshAt) return;
        frothRefreshAt = now + 0.25f;
        try
        {
            frothSources.Clear();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected) continue;
                float s = LungDamage(b);
                if (s <= 0f) continue;
                var fb = new FrothBody { Body = b, Strength = s };
                var chest = b.Chest;
                var head = b.Head;
                fb.Chest = chest != null ? chest.transform.position : b.transform.position;
                fb.Head = head != null ? head.transform.position : fb.Chest;
                frothSources.Add(fb);
            }
        }
        catch (Exception e) { FrothOff(e); }
    }

    private static float LungDamage(RagdollBody body)
    {
        var inj = body.Injuries;
        if (inj == null) return 0f;
        float s = 0f;
        var lungs = inj.lungHit;
        if (lungs != null)
            for (int i = 0; i < lungs.Length; i++)
                if (lungs[i]) s = 1f;
        if (inj.airwayHit) s = Math.Max(s, 0.8f);
        if (inj.BlastLung > 0.05f) s = Math.Max(s, 0.6f);
        return s;
    }

    // how frothy blood landing at p is: close below the chest (lung wounds) or head (coughed up)
    // of a body with lung or airway wounds
    private float FrothAt(Vector3 p)
    {
        float best = 0f;
        foreach (var fb in frothSources)
        {
            best = Math.Max(best, Near(fb.Chest, 0.45f) * fb.Strength);
            best = Math.Max(best, Near(fb.Head, 0.35f) * fb.Strength * 0.9f);
        }
        return Math.Max(best, CoughFrothAt(p));                // coughed up, wherever it landed

        float Near(Vector3 src, float r)
        {
            if (p.y > src.y + 0.25f) return 0f;
            float dx = p.x - src.x, dz = p.z - src.z;
            float d = MathF.Sqrt(dx * dx + dz * dz);
            return Math.Clamp(1.15f - d / r, 0f, 1f);
        }
    }

    // How frothy blood leaving at p is. Only some of a lung wound's blood comes out foamy, so
    // froth forms islands rather than covering everything.
    private float FrothFor(Vector3 p)
    {
        if (frothSources.Count == 0 || Settings.LungFroth.Value <= 0f) return 0f;
        float f = FrothAt(p);
        if (f > 0f) f *= rng.NextDouble() < 0.5 ? 0.6f + 0.4f * (float)rng.NextDouble() : 0.12f * (float)rng.NextDouble();
        if (f > 0.01f) frothDropsSinceLog++;
        return f;
    }

    private void FrothOff(Exception e)
    {
        frothBroken = true;
        frothSources.Clear();
        Plugin.L.LogWarning($"Sanguine: lung froth is off in this game build: {e.Message}");
    }

    private Tile TileOver(Vector3 p, Tile guess)
    {
        if (p.x >= guess.X0 && p.x < guess.X0 + S && p.z >= guess.Z0 && p.z < guess.Z0 + S) return guess;
        var other = FindNear(Cell(p.x), Cell(p.z), guess.BaseY, 0.9f);
        return other != null && other.Ready ? other : guess;
    }

    // Something hit a pool: throw a ring of droplets up and out of it. They are the game's own
    // airborne droplets when possible (they fly, land and feed back in); otherwise the same
    // blood is placed straight on the floor around the impact.
    // How hard (k), how big (size) and how deep the pool is (pool) set how much is thrown: a
    // light tap flicks a few droplets, a body or the player landing in a deep pool blasts out a
    // crown of droplets several centimetres to half a metre, and that blood comes out of the pool.
    private void Splash(Vector3 at, Vector3 vel, float radius, float wetHere = 0.001f, Tile tile = null)
        => SplashK(at, Math.Clamp(-vel.y / 3.5f, 0.4f, 4f), new Vector3(vel.x, 0f, vel.z) * 0.3f, radius, wetHere, tile);

    // k = how hard: ~0.4 a tap, 1 a body dropped in, 2-4 a long fall or a rifle round, 5 a blast
    // (0.6.3, owner: harder hits should splash much more, and not only fine droplets). Besides the
    // ring of drops (now up to ~2 cm blobs as k grows), hard hits throw fingers: a few drops in a
    // line with their own stream key, drawn as one jet that stretches and breaks up in the air,
    // and streaks flung across the floor round the pool. All of it comes out of the pool.
    private int splashSource, splashFingersSinceLog;
    private float splashMostK;
    private void SplashK(Vector3 at, float k, Vector3 drift, float radius, float wetHere, Tile tile)
    {
        float size = Math.Clamp(radius / 0.12f, 0.6f, 3f);
        float pool = Math.Clamp(wetHere / 0.0015f, 0.3f, 1.6f);
        splashMostK = Math.Max(splashMostK, k);
        // what the pool round it can give (it can't throw more than it holds)
        float reach = Math.Clamp(radius + 0.1f + 0.06f * k, 0.1f, 0.6f);
        float avail = wetHere * MathF.PI * reach * reach * 1e6f / Math.Max(Settings.VolumeScale.Value, 1e-3f);
        float budget = Math.Max(0.5f, avail * 0.6f);
        float thrown = 0f;

        // the ring: mostly small drops, bigger ones the harder it hit
        int n = Math.Min(90, (int)((8 + 12 * k) * size * pool) + rng.Next(5));
        float dMax = Math.Min(0.0045f + 0.0025f * k, 0.02f);
        for (int i = 0; i < n && thrown < budget; i++)
        {
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            float r = (float)rng.NextDouble();
            float d = 0.0015f + dMax * r * r * r;                                  // mostly small, a few blobs
            float ml = d * d * d * 5.2e5f;                                         // a sphere of that size, in ml
            thrown += ml;
            float kk = Math.Min(k, 2.5f);                                          // past that: more, not faster
            if (FlyBudget())
            {
                var p0 = at + dir * (radius * 0.7f) + Vector3.up * 0.01f;
                var v0 = dir * ((0.8f + 2.2f * (float)rng.NextDouble()) * kk)
                       + Vector3.up * ((1.0f + 2.0f * (float)rng.NextDouble()) * kk) + drift;
                if (Droplets.Launch(p0, v0, d, d > 0.006f ? BloodDroplets.Kind.Spurt : BloodDroplets.Kind.Spray, ml)) continue;
            }
            // no droplet to spare: put it straight where it would have landed
            float dist = radius + 0.03f + (float)rng.NextDouble() * 0.4f * kk;
            Route(at + dir * dist + drift * 0.3f, ml);
        }

        // fingers: jets of blood thrown up and out
        if (k >= 0.9f)
        {
            int fingers = Math.Min(12, (int)((1f + 2.2f * (k - 0.9f)) * MathF.Sqrt(size) * pool + (float)rng.NextDouble()));
            for (int f = 0; f < fingers && thrown < budget; f++)
            {
                float a = (float)(rng.NextDouble() * Math.PI * 2);
                var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                float up = 0.6f + 0.9f * (float)rng.NextDouble();                 // 30-55 degrees up
                float speed = (1.3f + 1.3f * (float)rng.NextDouble()) * MathF.Pow(Math.Min(k, 4f), 0.6f);
                var v = (dir + Vector3.up * up).normalized * speed + drift;
                int src = 0x3C000000 + (splashSource++ & 0xFFFFF);                // its own stream key
                int beads = 3 + rng.Next(3);
                var p0 = at + dir * (radius * 0.5f) + Vector3.up * 0.008f;
                for (int j = 0; j < beads; j++)
                {
                    if (!FlyBudget()) break;
                    // the front of the jet goes out first and fastest; the tip is the heaviest bead
                    float d = j == 0 ? 0.004f + 0.002f * Math.Min(k, 3f) : 0.0025f + 0.0015f * (float)rng.NextDouble();
                    float ml = d * d * d * 5.2e5f;
                    thrown += ml;
                    var pj = p0 + v.normalized * (0.012f * (beads - 1 - j));
                    var vj = v * (1f - 0.1f * j);
                    if (!Droplets.Launch(pj, vj, d, BloodDroplets.Kind.Spurt, ml, src)) { Route(at + dir * (radius + 0.1f * k), ml); break; }
                }
                splashFingersSinceLog++;
            }
        }

        // a hard hit also flings streaks across the floor past the pool's edge
        if (k >= 1.4f && thrown < budget)
        {
            int streaks = Math.Min(10, 1 + (int)((k - 1.2f) * 2.5f * pool));
            float streakMl = Math.Min(budget - thrown, 0.4f * k * streaks) / streaks;
            float a0 = (float)(rng.NextDouble() * Math.PI * 2);
            for (int i = 0; i < streaks; i++)
            {
                float a = a0 + i * MathF.PI * 2f / streaks + Gauss() * 0.4f;
                float len = (0.05f + 0.07f * Math.Min(k, 5f)) * (0.5f + (float)rng.NextDouble());
                var cur = at + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * (radius + 0.02f);
                var dir = Vector3.zero;
                for (int s = 0; s < 3; s++)
                {
                    a += Gauss() * 0.15f;
                    dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                    var next = cur + dir * (len / 3f);
                    SmearLine(cur, next, streakMl * (0.4f - 0.1f * s), 0.009f - 0.002f * s);
                    cur = next;
                }
                Route(cur + dir * 0.006f, streakMl * 0.1f, 0f, 0.006f);
                thrown += streakMl;
            }
        }
        // the blood thrown out leaves a brief hollow in the pool where it hit
        if (tile != null && tile.Ready && thrown > 0f)
        {
            float sigma = Math.Clamp(radius * 0.6f, cell, 0.15f);
            float vol = thrown * 1e-6f * Settings.VolumeScale.Value;
            AddSplat(tile, at, sigma / cell, -vol / (2f * MathF.PI * sigma * sigma));
        }
        splashesSinceLog++;
    }

    // A bullet hitting a pool blasts a small crater: a burst of droplets thrown up and out, a
    // hollow and ripples where it struck. (Bullets into dry floor do nothing here.)
    private int bulletSplashesSinceLog;
    private void ProcessBulletHits()
    {
        var hits = GameHooks.BulletHits;
        var blasts = GameHooks.Blasts;
        if (hits.Count == 0 && blasts.Count == 0) return;
        if (Settings.Splashes.Value)
        {
            // (0.6.3) how hard: the player's gun's muzzle energy per round (per pellet for shotguns),
            // 9 mm (~500 J) about as before; NPC shots are taken as the player's gun too
            float k = hits.Count > 0 ? BulletSplashK() : 0f;
            foreach (var p in hits)
            {
                var t = FindNear(Cell(p.x), Cell(p.z), p.y, 0.3f);
                if (t == null || !t.Ready || t.IsWall) continue;
                float wet = WetAt(t, p);
                if (wet < 0.0003f) continue;
                SplashK(p, k * (0.85f + 0.3f * (float)rng.NextDouble()), Vector3.zero, 0.03f + 0.01f * k, wet, t);
                bulletSplashesSinceLog++;
            }
            // explosions: every pool within 1.5 m bursts, harder the closer
            foreach (var b in blasts)
            {
                for (int i = 0; i < 13; i++)
                {
                    float r = i == 0 ? 0f : (i < 7 ? 0.5f : 1.1f);
                    float a = i * 1.047f + (i < 7 ? 0f : 0.52f);
                    var p = b + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
                    var t = FindNear(Cell(p.x), Cell(p.z), p.y, 0.6f);
                    if (t == null || !t.Ready || t.IsWall) continue;
                    float wet = WetAt(t, p);
                    if (wet < 0.0003f) continue;
                    var outward = r > 0f ? new Vector3(p.x - b.x, 0f, p.z - b.z).normalized * 1.5f : Vector3.zero;
                    SplashK(p, r == 0f ? 5f : (r < 1f ? 4f : 2.8f), outward, 0.12f, wet, t);
                    blastSplashesSinceLog++;
                }
            }
        }
        hits.Clear();
        blasts.Clear();
    }
    private int blastSplashesSinceLog;

    private float BulletSplashK()
    {
        float e = 500f; int pellets = 1;
        try
        {
            var w = player != null && !player.WasCollected ? player.CurrentWeapon : null;
            if (w != null) { e = w.MuzzleEnergy; pellets = Math.Max(1, w.Pellets); }
            if (Settings.DebugLog.Value && w != null && (w.Pointer != loggedWeapon))
            {
                loggedWeapon = w.Pointer;
                Plugin.L.LogInfo($"Sanguine: gun {w.DisplayName}: muzzle energy {w.MuzzleEnergy:0.#}, pellets {w.Pellets} -> pool splash strength {1.7f * MathF.Sqrt(Math.Max(e, 1f) / pellets / 500f):0.##}");
            }
        }
        catch { /* no gun: as a pistol */ }
        if (!(e > 0f) || float.IsNaN(e)) e = 500f;
        return Math.Clamp(1.7f * MathF.Sqrt(e / pellets / 500f), 0.8f, 4f);
    }
    private IntPtr loggedWeapon;

    // at most ~90 extra flying droplets a second from CarlFlow (150 at once), so it never floods
    // the game's droplet system (and droplets landing can never set off an endless chain of new ones)
    private float flyTokens = 150f, flyRefillAt;
    private bool FlyBudget()
    {
        float now = Time.time;
        if (now > flyRefillAt) { flyTokens = Math.Min(150f, flyTokens + (now - flyRefillAt) * 90f); flyRefillAt = now; }
        if (!Droplets.Available || flyTokens < 1f) return false;
        flyTokens -= 1f;
        return true;
    }

    private int UploadPushers()
    {
        int n = Math.Min(MaxPushers, pushers.Count);
        if (n == 0) return 0;
        for (int i = 0; i < n; i++)
        {
            var p = pushers[i];
            pushTex.SetPixel(i, 0, new Color(p.X, p.Z, p.Radius, p.Strength));
            pushTex.SetPixel(i, 1, new Color(p.Vx, p.Vz, p.FloorY, p.Press));
            pushTex.SetPixel(i, 2, new Color(p.PX, p.PZ, 0, 0));
        }
        pushTex.Apply(false);

        // Which pushers come near which floor tile this frame (bits 0-15 in r, 16-31 in g): the
        // sim's cells only test those. The box covers the path since last frame and a little
        // more than the widest reach the shader gives a pusher (1.2x its radius, in SKIN).
        pushMaskData ??= new float[T * T * 4];
        Array.Clear(pushMaskData, 0, pushMaskData.Length);
        for (int i = 0; i < n; i++)
        {
            var p = pushers[i];
            float r = p.Radius * 1.25f + cell;
            float x0 = Math.Min(p.X, p.PX) - r, x1 = Math.Max(p.X, p.PX) + r;
            float z0 = Math.Min(p.Z, p.PZ) - r, z1 = Math.Max(p.Z, p.PZ) + r;
            float bit = 1 << (i & 15);
            foreach (var t in slots)
            {
                if (t == null || !t.Ready || t.IsWall) continue;
                if (x1 < t.X0 || x0 > t.X0 + S || z1 < t.Z0 || z0 > t.Z0 + S) continue;
                pushMaskData[t.Index * 4 + (i < 16 ? 0 : 1)] += bit;
            }
        }
        UploadRaw(pushMaskTex, pushMaskData);
        return n;
    }

    // This frame's splats, grouped by tile, with each tile's (first, count) in splatRangeTex: a
    // cell of the sim only goes through its own tile's splats (it went through all 64 before).
    private int UploadSplats()
    {
        int n = Math.Min(MaxSplats, splatA.Count);
        if (n == 0) return 0;
        int tiles = T * T;
        splatData ??= new float[MaxSplats * 2 * 4];
        rangeData ??= new float[tiles * 4];
        tileRun ??= new int[tiles];
        Array.Clear(tileRun, 0, tiles);
        Array.Clear(rangeData, 0, rangeData.Length);
        for (int i = 0; i < n; i++)
        {
            int ti = (int)splatB[i].x;
            if ((uint)ti < (uint)tiles) tileRun[ti]++;
        }
        int at = 0;
        for (int ti = 0; ti < tiles; ti++)
        {
            int c = tileRun[ti];
            if (c == 0) continue;
            rangeData[ti * 4] = at;
            rangeData[ti * 4 + 1] = c;
            tileRun[ti] = at;                                   // from here: the next free place in its run
            at += c;
        }
        Array.Clear(splatData, 0, splatData.Length);
        for (int i = 0; i < n; i++)
        {
            var b = splatB[i];
            int ti = (int)b.x;
            if ((uint)ti >= (uint)tiles) continue;
            int k = tileRun[ti]++;
            var a = splatA[i];
            int o0 = k * 4, o1 = (MaxSplats + k) * 4;          // row 0, row 1 of the 2-row texture
            splatData[o0] = a.x; splatData[o0 + 1] = a.y; splatData[o0 + 2] = a.z; splatData[o0 + 3] = a.w;
            splatData[o1] = b.x; splatData[o1 + 1] = b.y; splatData[o1 + 2] = b.z; splatData[o1 + 3] = b.w;
        }
        UploadRaw(splatTex, splatData);
        UploadRaw(splatRangeTex, rangeData);
        return n;
    }

    // A whole float texture from a CPU array in one copy (no per-pixel calls, no IL2CPP garbage).
    private bool rawBroken;

    private void UploadRaw(Texture2D tex, float[] data)
    {
        if (!rawBroken)
        {
            var h = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                tex.LoadRawTextureData(h.AddrOfPinnedObject(), data.Length * 4);
                tex.Apply(false);
                return;
            }
            catch (Exception e)
            {
                rawBroken = true;
                Plugin.L.LogWarning($"Sanguine: can't upload textures in one copy in this build; doing it pixel by pixel: {e.Message}");
            }
            finally { h.Free(); }
        }
        int w = tex.width, ht = tex.height;
        for (int y = 0; y < ht; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                tex.SetPixel(x, y, new Color(data[i], data[i + 1], data[i + 2], data[i + 3]));
            }
        tex.Apply(false);
    }

    private void UploadNeighbours()
    {
        nbrDirty = false;
        var none = new Color(-1, -1, -1, -1);
        for (int i = 0; i < T * T; i++)
        {
            var t = slots[i];
            Color c = none;
            if (t != null && t.Ready)
            {
                c = new Color(NbIndex(t, 0), NbIndex(t, 1), NbIndex(t, 2), NbIndex(t, 3));
            }
            nbrTex.SetPixel(i % T, i / T, c);
            tileTex.SetPixel(i % T, i / T, t != null ? new Color(t.X0, t.Z0, t.BaseY, t.IsCeiling ? 2f : t.IsWall ? 1f : 0f) : Color.clear);
        }
        nbrTex.Apply(false);
        tileTex.Apply(false);
    }

    private static float NbIndex(Tile t, int d) => t.Nb[d] != null && t.Nb[d].Ready ? t.Nb[d].Index : -1f;

    private void RebuildSimMesh()
    {
        simMeshDirty = false;
        simRects.Clear();
        foreach (var t in slots)
            if (t != null && t.Ready) simRects.Add(TileRect(t.Index));
    }

    // =====================================================================
    //  Reading the GPU's results back (wetness map 4x a second, tile stats 2x a second)
    //  AsyncGPUReadback hands them over a frame or two later without stalling anything.
    //  ReadPixels, the fallback, makes the CPU wait until the GPU has finished all the work
    //  queued so far: a small hitch every time (that was 6 times a second before 0.5.3).
    // =====================================================================

    private bool coverBroken, asyncRead = true, readOrientKnown, readFlip;
    private AsyncGPUReadbackRequest coverReq, statsReq;
    private bool coverPending, statsPending;
    private int coverReqFrame, statsReqFrame, coverReqEpoch, statsReqEpoch, readEpoch, readErrors;
    private float[] coverRaw, statsRaw;
    private float coverUsedAt = -1f;

    private void RequestCoverage()
    {
        if (asyncRead && !coverBroken)
        {
            try
            {
                coverReq = AsyncGPUReadback.Request(coverRT, 0, (Il2CppSystem.Action<AsyncGPUReadbackRequest>)null);
                coverPending = true;
                coverReqFrame = Time.frameCount;
                coverReqEpoch = readEpoch;
                return;
            }
            catch (Exception e) { AsyncReadFailed(e); }
        }
        ReadCoverageNow();
    }

    private void RequestStats()
    {
        // (which way up rows come back is learnt from the wetness map first)
        if (asyncRead && readOrientKnown)
        {
            try
            {
                statsReq = AsyncGPUReadback.Request(statsRT, 0, (Il2CppSystem.Action<AsyncGPUReadbackRequest>)null);
                statsPending = true;
                statsReqFrame = Time.frameCount;
                statsReqEpoch = readEpoch;
                return;
            }
            catch (Exception e) { AsyncReadFailed(e); }
        }
        ReadStatsNow();
    }

    private void PollReadbacks()
    {
        if (!coverPending && !statsPending) return;
        try
        {
            if (coverPending && coverReq.done)
            {
                coverPending = false;
                int size = T * CoverBlocks;
                if (coverReqEpoch == readEpoch && TakeData(coverReq, ref coverRaw, size * size * 4))
                {
                    // (coverRT has not been drawn to since: no new map while one is on its way)
                    if (!readOrientKnown) CheckReadOrientation(coverRaw);
                    UseCoverage(coverRaw, coverReqFrame, readFlip);
                }
            }
            if (statsPending && statsReq.done)
            {
                statsPending = false;
                if (statsReqEpoch == readEpoch && TakeData(statsReq, ref statsRaw, 2 * T * T * 4))
                    UseStats(statsRaw, statsReqFrame, readFlip);
            }
        }
        catch (Exception e) { AsyncReadFailed(e); }
    }

    private bool TakeData(AsyncGPUReadbackRequest req, ref float[] raw, int floats)
    {
        if (req.hasError)
        {
            if (++readErrors >= 5) throw new Exception("the GPU read kept failing");
            return false;                                       // try again with the next one
        }
        readErrors = 0;
        int bytes = req.layerDataSize;
        if (bytes < floats * 4) throw new Exception($"got {bytes} bytes back, expected {floats * 4}");
        raw ??= new float[floats];
        Marshal.Copy(req.GetDataRaw(0), raw, 0, floats);
        return true;
    }

    private void AsyncReadFailed(Exception e)
    {
        if (!asyncRead) return;
        asyncRead = false;
        coverPending = statsPending = false;
        Plugin.L.LogWarning($"Sanguine: can't read the GPU back without stalling in this game build; using ReadPixels (small hitches): {e.Message}");
    }

    // Which way up the rows come back is checked once against ReadPixels of the same texture.
    // Until there is blood on the map the two look the same either way: checked again next time.
    private void CheckReadOrientation(float[] raw)
    {
        int size = T * CoverBlocks;
        var px = ReadNow(coverRT, coverCpu, size, size);
        bool same = true, flipped = true, symmetric = true;
        for (int y = 0; y < size && (same || flipped); y++)
        {
            int fy = size - 1 - y;
            for (int x = 0; x < size; x++)
            {
                float a = raw[(y * size + x) * 4], s = px[y * size + x].r, f = px[fy * size + x].r;
                if (a != s) same = false;
                if (a != f) flipped = false;
                if (s != f) symmetric = false;
            }
        }
        if (!same && !flipped) throw new Exception("the wetness map came back different from what ReadPixels shows");
        if (symmetric) return;
        readFlip = !same;
        readOrientKnown = true;
        Plugin.L.LogInfo($"Sanguine: reading the wetness map back without stalls{(readFlip ? " (rows come back flipped)" : "")}");
    }

    private static Il2CppStructArray<Color> ReadNow(RenderTexture rt, Texture2D cpu, int w, int h)
    {
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        cpu.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
        RenderTexture.active = prev;
        return cpu.GetPixels();
    }

    private void ReadCoverageNow()
    {
        if (coverBroken) return;
        try
        {
            int size = T * CoverBlocks;
            var px = ReadNow(coverRT, coverCpu, size, size);
            coverRaw ??= new float[size * size * 4];
            int n = Math.Min(size * size, px.Length);
            for (int i = 0; i < n; i++)
            {
                var c = px[i];
                coverRaw[i * 4] = c.r; coverRaw[i * 4 + 1] = c.g; coverRaw[i * 4 + 2] = c.b; coverRaw[i * 4 + 3] = c.a;
            }
            UseCoverage(coverRaw, int.MaxValue, false);
        }
        catch (Exception e)
        {
            coverBroken = true;
            coverage = null;
            Plugin.L.LogWarning($"Sanguine: no wetness map in this game build (splashes and smears use whole-tile wetness): {e.Message}");
        }
    }

    // `askedFrame`: when the read was asked for. Tiles set up in a slot since then: their part of
    // it is the slot's old tile, so it is left out this time.
    private void UseCoverage(float[] raw, int askedFrame, bool flip)
    {
        int size = T * CoverBlocks, n = size * size;
        coverageAskedFrame = askedFrame;                       // (the mop's tally of what it took is older than this)
        coverageReads++;                                       // (portals drain once per reading)
        coverage ??= new float[n];
        drainNow ??= new float[n];
        drainCell ??= new float[n];
        deepCell ??= new float[n];
        for (int y = 0; y < size; y++)
        {
            int src = (flip ? size - 1 - y : y) * size * 4, dst = y * size;
            for (int x = 0; x < size; x++, src += 4)
            {
                coverage[dst + x] = raw[src];                   // deepest liquid
                drainNow[dst + x] = raw[src + 1];               // all blood that has drained off an edge here
                drainCell[dst + x] = raw[src + 2];              // the cell most of it drained into
                deepCell[dst + x] = raw[src + 3];               // the cell where it is deepest
            }
        }
        foreach (var t in slots)
            if (t != null && t.BornFrame >= askedFrame) ForgetBlocks(t.Index);
        float now = Time.unscaledTime;
        float interval = coverUsedAt < 0f ? 0.25f : Math.Clamp(now - coverUsedAt, 0.01f, 1f);
        coverUsedAt = now;
        CollectDrains();
        CollectCeilingDrips(interval);
    }

    private void ForgetBlocks(int idx)
    {
        int size = T * CoverBlocks, tx = idx % T, tz = idx / T;
        for (int z = 0; z < CoverBlocks; z++)
            for (int x = 0; x < CoverBlocks; x++)
            {
                int i = (tz * CoverBlocks + z) * size + tx * CoverBlocks + x;
                coverage[i] = deepCell[i] = drainCell[i] = 0f;
                drainNow[i] = drainSeen != null ? drainSeen[i] : 0f;   // nothing new drained
            }
    }

    // deepest liquid near a point (within one block, ~6 cm, of it); falls back to the tile's deepest
    private float WetAt(Tile t, Vector3 p)
    {
        if (coverage == null) return t.MaxDepth;
        int size = T * CoverBlocks;
        int bx = (int)MathF.Floor((p.x - t.X0) / S * CoverBlocks);
        int bz = (int)MathF.Floor((p.z - t.Z0) / S * CoverBlocks);
        int tx = t.Index % T, tz = t.Index / T;
        float mx = 0f;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = Math.Clamp(bx + dx, 0, CoverBlocks - 1), z = Math.Clamp(bz + dz, 0, CoverBlocks - 1);
                int i = (tz * CoverBlocks + z) * size + tx * CoverBlocks + x;
                if (i >= 0 && i < coverage.Length) mx = Math.Max(mx, coverage[i]);
            }
        return mx;
    }

    private void ReadStatsNow()
    {
        int w = 2 * T;
        var px = ReadNow(statsRT, statsCpu, w, T);
        statsRaw ??= new float[w * T * 4];
        int n = Math.Min(w * T, px.Length);
        for (int i = 0; i < n; i++)
        {
            var c = px[i];
            statsRaw[i * 4] = c.r; statsRaw[i * 4 + 1] = c.g; statsRaw[i * 4 + 2] = c.b; statsRaw[i * 4 + 3] = c.a;
        }
        UseStats(statsRaw, int.MaxValue, false);
    }

    // Per tile, two pixels: even x = deepest liquid along its L R D U edges (spreads onto new
    // tiles), odd x = (volume, deepest liquid, most stain, deepest drawn).
    private void UseStats(float[] raw, int askedFrame, bool flip)
    {
        int w = 2 * T;
        float now = Time.time, edge = Settings.SpawnEdgeDepth.Value;
        int spawned = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            var t = slots[i];
            if (t == null || !t.Ready || t.BornFrame >= askedFrame) continue;   // the slot's old tile
            int tx = i % T, tz = i / T;
            int row = (flip ? T - 1 - tz : tz) * w;
            int e = (row + 2 * tx) * 4, m = (row + 2 * tx + 1) * 4;
            float deepest = raw[m + 1];
            if (deepest > 1e-5f) t.LastWet = now;
            t.MaxDepth = deepest;
            maxDepthSeen = Math.Max(maxDepthSeen, deepest);
            maxShownSeen = Math.Max(maxShownSeen, raw[m + 3]);
            if (spawned >= 8) continue;
            // (0.6.3) walls from a third of it: films there are thin (held by WallStick), and one
            // reaching the edge waited, cut off straight, until 0.2 mm had backed up against it
            float need = t.IsWall ? edge * 0.3f : edge;
            for (int d = 0; d < 4 && spawned < 8; d++)
            {
                if (raw[e + d] > need && t.Nb[d] == null)
                {
                    if (SpawnNeighbour(t, d) != null) spawned++;
                }
            }
        }
    }

    // for the debug line
    private string PerfStatus()
    {
        int[] n = new int[lodMesh.Length];
        foreach (var t in slots)
            if (t?.View != null && t.View.Lod >= 0 && t.View.Lod < n.Length) n[t.View.Lod]++;
        string reads = asyncRead ? (readOrientKnown ? "async" : "async (checking)") : "ReadPixels";
        string scan = $"tiles scanned {bakeTilesDone} (blocks filled in {bakeBlocksFilled}, scanned cell by cell {bakeBlocksScanned}, " +
                      $"queries {bakeQueries}, slowest frame {bakeMsMax:0.0} ms, most waiting {bakeWaitMax}{(boxBroken ? ", no box test" : "")}; " +
                      $"splat parts over a tile edge waited for its scan {partsWaitingSinceLog}, laid {partsLaidSinceLog})";
        partsWaitingSinceLog = partsLaidSinceLog = 0;
        bakeWaitMax = 0;
        bakeTilesDone = bakeBlocksFilled = bakeBlocksScanned = bakeQueries = 0;
        bakeMsMax = 0;
        return $"tile meshes by detail full {n[0]}/half {n[1]}/quarter {n[2]}/eighth {n[3]}, " +
               $"depth texture for reflections {(depthWanted && depthOk ? "on" : "off")}, GPU reads {reads}, {scan}";
    }
}
