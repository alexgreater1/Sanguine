using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime;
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
    public float LastWet;
    public float MaxDepth;                             // deepest liquid in the tile at the last stats read
    public TileView View;
    public readonly Tile[] Nb = new Tile[4];          // L(-x) R(+x) D(-z) U(+z); on walls -U +U down up
    public readonly List<PendingDrop> Pending = new(); // deposits that arrived before the bake finished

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

internal struct PendingDrop
{
    public Vector3 P;
    public float Ml, Froth;
}

internal sealed class TileView
{
    public GameObject Go;
    public MeshRenderer Renderer;
}

/// <summary>
/// Plain C# core (not injected into IL2CPP). Drives the fluid: routes the game's blood deposits into tiles, scans the floor
/// under new tiles, runs the GPU simulation and keeps the tile renderers in place.
/// </summary>
internal sealed partial class FlowCore
{

    private const float Wall = 1000f, Void = -1000f;
    private const float BakeUp = 0.3f, BakeDown = 1.0f;   // floor scan: from 0.3 m above the landing height to 1 m below it
    private const int MaxSplats = 64;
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
    private RenderTexture sCur, sNext, fCur, fNext, bedRT, statsRT, showRT, wCur, wNext, coverRT, frCur, frNext, drCur, drNext, skCur, skNext;
    private bool skinOn;                                // clot skin pass runs (ClotSkin > 0)
    private Texture2D coverCpu;
    private float[] coverage;                           // deepest liquid per 1/16-tile block, read back from the GPU
    private float coverTimer;
    private const int CoverBlocks = 16;
    private Texture2D nbrTex, splatTex, staging, statsCpu, pushTex, tileTex;
    private Mesh grid;
    private int gridQuads;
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
    private int bedOp = -1;
    private readonly List<Vector4> splatA = new();
    private readonly List<Vector4> splatB = new();     // (tile index, froth, segment end px x, y)
    private bool frothActive;                           // any froth spilled yet (runs the froth pass)
    private const int PassFroth = 7, PassCover = 8, PassDrain = 9, PassSkin = 10;   // sim shader pass order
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
            frCur = MakeRT(A, A, RenderTextureFormat.RHalf, FilterMode.Point, "CarlFlowFrothA");      // lung froth
            frNext = MakeRT(A, A, RenderTextureFormat.RHalf, FilterMode.Point, "CarlFlowFrothB");
            // clot skin 0..1, full float: it grows by ~1e-4 a step, which half floats round away
            // once it passes ~0.13 (the skin stalled there and barely showed)
            skCur = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowSkinA");
            skNext = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowSkinB");
            drCur = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowDrainA");   // blood gone over edges
            drNext = MakeRT(A, A, RenderTextureFormat.RFloat, FilterMode.Point, "CarlFlowDrainB");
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
            staging = MakeTex(R, R, TextureFormat.RGBAFloat);
            statsCpu = MakeTex(2 * T, T, TextureFormat.RGBAFloat);

            gridQuads = Math.Max(8, R);                       // one mesh point per cell, so rims are round
            grid = MakeGridMesh(gridQuads);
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
        simMat.SetVector("_CFRect", rect);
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
        if (fx.Pointer != lastFx) { ClearAll(); lastFx = fx.Pointer; ComputeBakeMask(); DrawAfterGameBlood(); ResetGameMarks(); }
        if (clearRequested) { clearRequested = false; ClearAll(); }

        if (Settings.HideGamePools.Value) SetGamePoolsHidden(fx, true);
        UpdateGameMarks(fx);                                  // "all blood is fluid": the game's own stains hidden
        StepFlights(Time.deltaTime);                          // droplets hitting walls become wall deposits

        bool froth = frothSources.Count > 0 && Settings.LungFroth.Value > 0f;
        for (int i = 0; i < deposits.Count; i++)
        {
            var d = deposits[i];
            var at = new Vector3(d.x, d.y, d.z);
            var n = i < depositNormals.Count ? depositNormals[i] : new Vector3(0, 1, 0);
            float f = froth ? FrothFor(at) : 0f;
            if (n.y < 0.5f) { SpatterWall(at, n, d.w, default, f); continue; }
            Spatter(at, d.w, f);
        }
        ProcessAllBlood();                                    // mist, body smears, others' footprints
        bool needBodies = Settings.LungFroth.Value > 0f || Settings.CavityPooling.Value || Settings.HideGamePools.Value;
        if (needBodies) { ListBodies(Time.time); RefreshPartPositions(Time.time); }
        GatherPushers(Time.deltaTime);
        ProcessBulletHits();
        UpdateWallSmears(Time.deltaTime, Time.time);
        UpdateFootprints(Time.time);
        UpdateCavities(Time.deltaTime);
        ClearDeposits();

        BakeStep();
        Simulate();
        ProcessDrains();
        ProcessCeilingDrips();

        if (Settings.DebugLog.Value && (logTimer += Time.unscaledDeltaTime) > 5f)
        {
            logTimer = 0;
            int readyCount = 0, total = 0;
            foreach (var t in slots) if (t != null) { total++; if (t.Ready) readyCount++; }
            Plugin.L.LogInfo($"Sanguine: deposits seen {depositsSeen} (on walls {wallDepositsSeen}: from pools {GameHooks.FromPools}, from effects {GameHooks.FromEffects}; effects calls on floors {GameHooks.EffectsOnFloors}; hanging drops {GameHooks.Hangs}, on walls {GameHooks.HangsOnWalls}), tiles {readyCount}/{total} ready (wall tiles {wallTiles.Count} on {planes.Count} walls, {bareWall.Count} spots with no wall), baking {bakeQueue.Count}, splats waiting {splatA.Count}, sim steps {stepsSinceLog}, deepest {maxDepthSeen * 1000f:0.###} mm, deepest drawn (smoothed) {maxShownSeen * 1000f:0.###} mm, droplets followed {flightsSinceLog} (in flight {flights.Count}), wall hits by droplets {wallHitsSinceLog}, spills over edges {spillsSinceLog} (down a face {faceSpillsSinceLog}), drips off walls and ledges {dripsSinceLog} ({drippedMlSinceLog:0.##} ml), game pool-overflow drips stopped {overflowDropsStopped}, bullet splashes {bulletSplashesSinceLog}, ceiling tiles {CeilingTiles()}, ceiling drips {ceilingDripsSinceLog}, wall smears {wallSmearsSinceLog} (body parts touching walls {wallContactsSinceLog}, bloody parts {BloodyLimbs()}),game footprints replaced {GamePrintsStopped}, footprints {printsSinceLog} (player {(player != null ? "found" : "not found")}, blood on feet {footLoad[0]:0.##}/{footLoad[1]:0.##}), most objects pushing blood at once {pushersSinceLog}, splashes {splashesSinceLog}, smear lines {smearDropsSinceLog}, flying droplets launched {Droplets.Launched}{(coverage == null ? " (no wetness map)" : "")}, lung-wounded bodies {frothSources.Count}, frothy drops {frothDropsSinceLog}, bodies {bodies.Count}, wound openings {cavities.Count} (new {openingsSinceLog}, holding {HoldingCount()}, fullest {MaxFill():0.#} ml), drips kept in wounds {capturedSinceLog}, spill drops {spillDropsSinceLog}, {AllBloodStatus()}");
            ResetAllBloodCounters();
            maxDepthSeen = maxShownSeen = 0f;
            pushersSinceLog = splashesSinceLog = smearDropsSinceLog = frothDropsSinceLog = 0;
            capturedSinceLog = spillDropsSinceLog = openingsSinceLog = 0;
            dripsSinceLog = spillsSinceLog = faceSpillsSinceLog = wallHitsSinceLog = flightsSinceLog = printsSinceLog = bulletSplashesSinceLog = wallSmearsSinceLog = wallContactsSinceLog = ceilingDripsSinceLog = 0;
            drippedMlSinceLog = 0f;
            Droplets.Launched = 0;
            stepsSinceLog = 0;
        }
    }

    private void ComputeBakeMask()
    {
        int mask = ~(1 << 2);                                 // Ignore Raycast
        int body = BloodDroplets.BodyLayer, player = BloodDroplets.PlayerLayer;
        if (body > 0) mask &= ~(1 << body);
        if (player > 0) mask &= ~(1 << player);
        bakeMask = mask;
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
        if (blobMat != null) blobMat.renderQueue = queue;
        if (printMat != null) printMat.renderQueue = queue + 1;      // footprints over the floor's blood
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
        var fx = LabEffects.Live;
        if (fx != null) SetGamePoolsHidden(fx, false);
        if (fx != null) ShowGameMarksAgain(fx);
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
        ResetDrains(idx);
        for (int d = 0; d < 4; d++)
        {
            var nb = FindNear(ix + Dx[d], iz + Dz[d], baseY, 0.9f);
            if (nb != null && nb.Nb[d ^ 1] == null) { t.Nb[d] = nb; nb.Nb[d ^ 1] = t; }
        }
        nbrDirty = true;
        return t;
    }

    private int AllocIndex()
    {
        if (free.Count > 0) return free.Pop();
        // full: recycle the tile that has been dry the longest
        Tile oldest = null;
        foreach (var t in slots)
            if (t != null && t.Ready && (oldest == null || t.LastWet < oldest.LastWet)) oldest = t;
        if (oldest == null || Time.time - oldest.LastWet < 5f) return -1;
        Release(oldest);
        return oldest.Index;
    }

    private void Release(Tile t)
    {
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
        limbs.Clear();
        ceilingDrips.Clear();
        if (hangFor != null) Array.Clear(hangFor, 0, hangFor.Length);
        ClearPrints();
        if (drainSeen != null) { Array.Clear(drainSeen, 0, drainSeen.Length); Array.Clear(drainPending, 0, drainPending.Length); }
        bakeQueue.Clear();
        clearOps.Clear();
        splatA.Clear();
        splatB.Clear();
        frothActive = false;
        ClearDeposits();
        bedOp = -1;
        free.Clear();
        for (int i = T * T - 1; i >= 0; i--) free.Push(i);
        ClearTextures();
        nbrDirty = simMeshDirty = true;
        acc = 0;
    }

    private void ClearTextures()
    {
        var prev = RenderTexture.active;
        try
        {
            foreach (var rt in new[] { sCur, sNext, fCur, fNext, bedRT, showRT, wCur, wNext, frCur, frNext, drCur, drNext, skCur, skNext })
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
        float tendrils = Math.Clamp(Settings.PoolTendrils.Value, 0f, 1f);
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

    private void Route(Vector3 p, float ml, float froth = 0f)
    {
        var t = FindTile(p) ?? CreateTile(Cell(p.x), Cell(p.z), p.y);
        if (t == null) return;
        t.LastWet = Time.time;
        if (!t.Ready)
        {
            if (t.Pending.Count < 1024) t.Pending.Add(new PendingDrop { P = p, Ml = ml, Froth = froth });
            return;
        }
        Splat(t, p, ml, froth);
    }

    private void Splat(Tile t, Vector3 p, float ml, float froth = 0f)
    {
        float vol = ml * 1e-6f * Settings.VolumeScale.Value;
        float sigma = Settings.SplatRadius.Value + Settings.SplatRadiusPerSqrtMl.Value * MathF.Sqrt(ml);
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
            if (nb != null && nb.Ready && dist[d] < reach) AddSplat(nb, p, sigPx, amp, froth);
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
        splatB.Add(new Vector4(t.Index, Math.Clamp(froth, 0f, 1f), ex, ez));
        if (froth > 0.01f) frothActive = true;
    }

    // A continuous streak of blood from a to b (smears): one splat along the whole segment, given
    // to every ready tile it crosses, so even a fast drag leaves an unbroken line.
    // `sigmaWanted`: the streak's half-width (m); 0 = a fine line.
    private void SmearLine(Vector3 a, Vector3 b, float ml, float sigmaWanted = 0f)
    {
        float lx = b.x - a.x, lz = b.z - a.z;
        float len = MathF.Sqrt(lx * lx + lz * lz);
        if (len < 0.002f || ml <= 0f) { if (ml > 0f) Route(a, ml); return; }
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
    // =====================================================================

    private void BakeStep()
    {
        int budget = Math.Max(R, Settings.BakeRaysPerFrame.Value);
        while (budget > 0 && bakeQueue.Count > 0 && bedOp < 0)
        {
            var t = bakeQueue[0];
            while (budget > 0 && t.BakeRow < R)
            {
                if (t.IsWall) BakeWallRow(t, t.BakeRow++);
                else BakeRow(t, t.BakeRow++);
                budget -= R;
            }
            if (t.BakeRow >= R)
            {
                bakeQueue.RemoveAt(0);
                if (t.IsWall && !FinishWallScan(t)) continue;   // no wall there to hold blood
                FinishBake(t);                                 // one upload per frame (shared staging texture)
            }
        }
    }

    private void BakeRow(Tile t, int z)
    {
        float r = cell * 0.3f;
        for (int x = 0; x < R; x++)
        {
            var o = new Vector3(t.X0 + (x + 0.5f) * cell, t.BaseY + BakeUp, t.Z0 + (z + 0.5f) * cell);
            float v = Void, drawn = Void;
            if (Physics.CheckSphere(o, r, bakeMask, QueryTriggerInteraction.Ignore)) v = drawn = Wall;
            else
            {
                // Look down for the floor, passing through loose objects (weapons, bodies, props):
                // they move, and a floor scanned on top of them would leave blood hanging in the air.
                float bottom = t.BaseY - BakeDown;
                for (int k = 0; k < 6 && o.y > bottom; k++)
                {
                    if (!Physics.Raycast(o, Vector3.down, out RaycastHit hit, o.y - bottom, bakeMask, QueryTriggerInteraction.Ignore)) break;
                    if (!IsLoose(hit))
                    {
                        drawn = hit.point.y;                  // where the floor really is: pools are drawn on it
                        v = drawn + Relief(o.x, o.z);         // the sim also feels the tiny unevenness
                        break;
                    }
                    o.y = hit.point.y - 0.002f;
                }
            }
            t.Bed[z * R + x] = v;
            t.Off[z * R + x] = drawn;
        }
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
        var cols = new Color[R * R];
        for (int i = 0; i < cols.Length; i++) cols[i] = new Color(t.Bed[i], t.Off != null ? t.Off[i] : 0f, 0, 0);
        staging.SetPixels(cols);
        staging.Apply(false);
        bedOp = t.Index;
        t.Ready = true;
        ShowTile(t);
        simMeshDirty = nbrDirty = true;
        foreach (var d in t.Pending) Splat(t, d.P, d.Ml, d.Froth);
        t.Pending.Clear();
    }

    private void ShowTile(Tile t)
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
            mf.sharedMesh = grid;
            var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = surfMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            // per-renderer probes made neighbouring tiles differ in colour: use the level's
            // global ambient and reflections for every tile
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            view = new TileView { Go = go, Renderer = mr };
        }
        // a wall tile stands in its wall's plane: local x along the wall, y out of it, z up it
        view.Go.transform.position = t.IsWall ? t.Origin : new Vector3(t.X0, t.BaseY, t.Z0);
        view.Go.transform.rotation = t.IsWall ? BasisRotation(t.U, t.N, t.V) : NoRotation();
        int tx = t.Index % T, tz = t.Index / T;
        mpb.Clear();
        mpb.SetVector("_TileRect", new Vector4(tx * R * invA, tz * R * invA, R * invA, R * invA));
        mpb.SetVector("_TileInfo", new Vector4(t.IsWall ? 1f : 0f, t.IsCeiling ? 1f : 0f, 0, 0));
        view.Renderer.SetPropertyBlock(mpb);
        view.Go.SetActive(true);
        t.View = view;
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

        var prevTarget = RenderTexture.active;
        try { RunPasses(step); }
        finally { RenderTexture.active = prevTarget; }

        Shader.SetGlobalTexture("_CFStateTex", sCur);
        Shader.SetGlobalTexture("_CFBedTex", bedRT);
        Shader.SetGlobalTexture("_CFShowTex", showRT);
        float thick = Math.Max(0f, Settings.PoolThickness.Value) * Math.Max(0f, Settings.DepthExaggeration.Value);
        Shader.SetGlobalVector("_CFDepth", new Vector4(thick, Math.Max(1e-5f, Settings.PoolRoundness.Value), 0, 0));
        Shader.SetGlobalFloat("_CFCell", cell);
        Shader.SetGlobalVector("_CFLook", new Vector4(600f, 0.0002f, 0.0004f, Math.Max(0f, Settings.DepthExaggeration.Value)));
        // w = opacity (CARL Blood Colors' "stain and droplet opacity" slider; 1 = solid)
        Shader.SetGlobalVector("_CFTint", new Vector4(Math.Clamp(Settings.Brightness.Value, 0f, 4f),
            Math.Clamp(Settings.Shine.Value, 0f, 1f), Math.Clamp(Settings.Variation.Value, 0f, 2f), ColorModLink.Opacity()));
        var bloodColor = Settings.BloodColorForShader();
        if (ColorModLink.TryGetColor(bloodColor, out var picked)) bloodColor = picked;   // CARL Blood Colors
        Shader.SetGlobalVector("_CFColor", bloodColor);
        float refl = Math.Clamp(Settings.Reflections.Value, 0f, 1f);
        Shader.SetGlobalVector("_CFReflect", new Vector4(refl, refl > 0f && EnsureDepthTexture() ? 1f : 0f, 0, 0));
        Shader.SetGlobalVector("_CFRipple", new Vector4(Math.Clamp(Settings.Ripples.Value, 0f, 3f),
            Math.Clamp(Settings.EdgeDetail.Value, 0f, 2f), 0, 0));
        Shader.SetGlobalFloat("_CFGridStep", 1f / gridQuads);
    }

    // Mirror reflections in pools are found on screen, which needs the camera's depth texture.
    // Many games have it on already; if not, it is turned on for the cameras that draw the
    // world (checked once a second, since the game may swap cameras).
    private float depthCheckAt = -99f;
    private bool depthOk, depthBroken, depthLogged;

    private bool EnsureDepthTexture()
    {
        if (depthBroken) return false;
        float now = Time.unscaledTime;
        if (now - depthCheckAt < 1f) return depthOk;
        depthCheckAt = now;
        try
        {
            bool any = false;
            var cams = new List<Camera>();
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
                        if (c.gameObject != null && c.gameObject.activeInHierarchy) cams.Add(c);
                    }
            }
            catch { /* fall back to the main camera */ }
            if (cams.Count == 0) { var m = Camera.main; if (m != null) cams.Add(m); }
            foreach (var cam in cams)
                {
                    if (cam == null || !cam.enabled || cam.targetTexture != null) continue;
                    var mode = cam.depthTextureMode;
                    if ((mode & DepthTextureMode.Depth) == 0)
                    {
                        cam.depthTextureMode = mode | DepthTextureMode.Depth;
                        if (!depthLogged) Plugin.L.LogInfo($"Sanguine: turned on the depth texture of camera '{cam.name}' for reflections in pools");
                    }
                    else if (!depthLogged) Plugin.L.LogInfo($"Sanguine: camera '{cam.name}' already has a depth texture; reflections in pools use it");
                    any = true;
                }
            if (any) depthLogged = true;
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
        float thick = Math.Clamp(Settings.Thickness.Value, 0.25f, 25f);
        var atlas = new Vector4(A, invA, R, T);
        Shader.SetGlobalVector("_CFAtlas", atlas);
        Shader.SetGlobalVector("_CFSim", new Vector4(step, Math.Clamp(Settings.Gravity.Value, 0f, 100f) / thick, cell, MathF.Exp(-damp * step)));
        // clotting, drying and darkening all follow DryingSpeed (0 = blood stays fresh forever)
        float clot = Settings.ClotTime();
        Shader.SetGlobalVector("_CFFluid", new Vector4(Settings.YieldDepth.Value, Math.Max(1e-5f, Settings.FrontDepth.Value * MathF.Sqrt(thick)),
            Math.Max(0.1f, Settings.MobilityPower.Value), clot));
        // a pool's edge only creeps onto dry floor this deep (a third of that on floor wetted before);
        // on walls, blood only runs on (down, or off an edge) once it has gathered WallStick deep
        Shader.SetGlobalVector("_CFHold", new Vector4(Math.Max(0f, Settings.SpreadDepth.Value), 0.35f,
            Math.Max(0f, Settings.WallStick.Value), Math.Clamp(Settings.PoolTendrils.Value, 0f, 1f)));
        Shader.SetGlobalVector("_CFDry", new Vector4(Settings.EvaporationNow(), Settings.DryRateNow(),
            Settings.StainPerWetting.Value, Settings.OxidiseTime()));
        Shader.SetGlobalVector("_CFStatsSize", new Vector4(2 * T, T, 0, 0));
        // clot skin starts forming an eighth of the way to a full clot (~30 s at the default 240)
        // and covers fully about 40 s later
        float skinK = Math.Clamp(Settings.ClotSkin.Value, 0f, 2f);
        skinOn = skinK > 0f;
        Shader.SetGlobalVector("_CFSkinP", new Vector4(clot * 0.12f, clot * 0.17f, skinK, 0));

        // new tiles: wipe their region, then copy in the scanned floor
        foreach (int idx in clearOps)
            foreach (var rt in new[] { sCur, sNext, fCur, fNext, showRT, wCur, wNext, frCur, frNext, drCur, drNext, skCur, skNext })
                DrawPass(rt, 3, idx);
        clearOps.Clear();
        if (bedOp >= 0)
        {
            Shader.SetGlobalTexture("_CFSrc", staging);
            DrawPass(bedRT, 2, bedOp);
            bedOp = -1;
        }

        Shader.SetGlobalTexture("_CFBed", bedRT);
        Shader.SetGlobalTexture("_CFNbr", nbrTex);
        Shader.SetGlobalTexture("_CFSplats", splatTex);
        Shader.SetGlobalTexture("_CFTiles", tileTex);
        Shader.SetGlobalTexture("_CFPush", pushTex);
        Shader.SetGlobalFloat("_CFPushCount", UploadPushers());

        int steps = 0, maxSteps = Math.Clamp(Settings.MaxStepsPerFrame.Value, 1, 32);
        bool anyTiles = simRects.Count > 0;
        bool ripples = Settings.Ripples.Value > 0f;
        // ripples travel ~0.3 m/s and fade within about half a second
        Shader.SetGlobalVector("_CFWaveP", new Vector4(0.3f, 0.35f, MathF.Exp(-step / 0.35f), 0));
        // froth bubbles pop over a couple of minutes
        Shader.SetGlobalVector("_CFFrothP", new Vector4(MathF.Exp(-step / 120f), 0, 0, 0));
        int splatCount = 0;
        if (anyTiles && acc >= step) splatCount = UploadSplats();

        while (anyTiles && acc >= step && steps < maxSteps)
        {
            Shader.SetGlobalFloat("_CFSplatCount", steps == 0 ? splatCount : 0);

            Shader.SetGlobalTexture("_CFState", sCur);
            Shader.SetGlobalTexture("_CFFlux", fCur);
            DrawQuads(fNext, 0, FullRect, simRects);

            Shader.SetGlobalTexture("_CFFlux", fNext);
            DrawQuads(sNext, 1, FullRect, simRects);

            // what this step sent over edges (carried on by the plugin: down faces, drips)
            Shader.SetGlobalTexture("_CFDrain", drCur);
            DrawQuads(drNext, PassDrain, FullRect, simRects);
            (drCur, drNext) = (drNext, drCur);

            // visual ripples, excited by how the depth just changed
            Shader.SetGlobalTexture("_CFStateOld", sCur);
            Shader.SetGlobalTexture("_CFState", sNext);
            if (ripples)
            {
                Shader.SetGlobalTexture("_CFWave", wCur);
                DrawQuads(wNext, 6, FullRect, simRects);
                (wCur, wNext) = (wNext, wCur);
            }

            // lung froth, carried along by this step's flow (only once any froth has been spilled)
            if (frothActive)
            {
                Shader.SetGlobalTexture("_CFFlux", fNext);
                Shader.SetGlobalTexture("_CFFroth", frCur);
                DrawQuads(frNext, PassFroth, FullRect, simRects);
                (frCur, frNext) = (frNext, frCur);
            }

            // clot skin: forms on settled, ageing pools; torn where blood moves or something passes
            if (skinOn)
            {
                Shader.SetGlobalTexture("_CFSkin", skCur);
                DrawQuads(skNext, PassSkin, FullRect, simRects);
                (skCur, skNext) = (skNext, skCur);
            }

            (sCur, sNext) = (sNext, sCur);
            (fCur, fNext) = (fNext, fCur);
            acc -= step;
            steps++;
        }
        Shader.SetGlobalFloat("_CFSplatCount", 0);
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
            Shader.SetGlobalTexture("_CFState", sCur);
            DrawQuads(showRT, 5, FullRect, simRects);
        }
        Shader.SetGlobalTexture("_CFShowTex", showRT);
        Shader.SetGlobalTexture("_CFWaveTex", wCur);
        Shader.SetGlobalTexture("_CFFrothTex", frCur);
        Shader.SetGlobalTexture("_CFSkinTex", skCur);
        Shader.SetGlobalVector("_CFFrothLook", new Vector4(frothActive ? Math.Clamp(Settings.LungFroth.Value, 0f, 2f) : 0f, 0, 0, 0));

        // coarse wetness map for the CPU (splashes only in pools; smears pick up blood)
        if (anyTiles && (coverTimer += Time.unscaledDeltaTime) > 0.25f)
        {
            coverTimer = 0;
            Shader.SetGlobalTexture("_CFState", sCur);
            Shader.SetGlobalTexture("_CFDrain", drCur);
            Shader.SetGlobalVector("_CFCoverSize", new Vector4(T * CoverBlocks, CoverBlocks, 0, 0));
            DrawQuads(coverRT, PassCover, FullRect, UnitRect);
            ReadCoverage();                                    // reads from coverRT, which is still active
        }

        if (anyTiles && (statsTimer += Time.unscaledDeltaTime) > 0.5f)
        {
            statsTimer = 0;
            Shader.SetGlobalTexture("_CFState", sCur);
            DrawPass(statsRT, 4, -1);
            ReadStats();                                       // reads from statsRT, which is still active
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
    private Dictionary<IntPtr, Vector3> prevPos = new(), nextPos = new();
    private readonly Dictionary<IntPtr, float> splashReadyAt = new();
    private readonly HashSet<IntPtr> seenCols = new();
    private bool pushBroken;
    private int pushersSinceLog, splashesSinceLog, smearDropsSinceLog;

    // blood a collider has picked up, and its streak lines (offsets across its footprint, -1..1)
    private struct Carry { public float Ml, O0, O1, O2, O3; public int Lines; }
    private readonly Dictionary<IntPtr, Carry> carry = new();
    private Dictionary<IntPtr, Vector2> prevContact = new(), nextContact = new();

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
            nextPos.Clear();
            nextContact.Clear();
            float now = Time.time;
            int playerLayer = BloodDroplets.PlayerLayer;
            int mask = ~(1 << 2);                                   // everything but Ignore Raycast

            foreach (var t in slots)
            {
                if (t == null || !t.Ready || t.IsWall || now - t.LastWet > 120f) continue;
                var center = new Vector3(t.X0 + S * 0.5f, t.BaseY + 0.25f, t.Z0 + S * 0.5f);
                var half = new Vector3(S * 0.5f + 0.3f, 0.45f, S * 0.5f + 0.3f);
                var cols = Physics.OverlapBox(center, half, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);
                if (cols == null) continue;

                for (int i = 0; i < cols.Length; i++)
                {
                    var col = cols[i];
                    if (col == null) continue;
                    IntPtr key = col.Pointer;
                    if (!seenCols.Add(key)) continue;

                    var rb = col.attachedRigidbody;
                    bool isPlayer = playerLayer > 0 && col.gameObject.layer == playerLayer;
                    if (rb == null && !isPlayer) continue;          // static scenery

                    var bb = col.bounds;
                    Vector3 c = bb.center;
                    nextPos[key] = c;
                    if (!prevPos.TryGetValue(key, out var prev)) continue;
                    Vector3 vel = (c - prev) / dt;
                    if (vel.sqrMagnitude > 900f) continue;          // teleported, not moved

                    // the floor under it, from the scanned floor of the tile it is over
                    var tile = TileOver(c, t);
                    float fy = BedAt(tile, c);
                    if (fy > Wall - 1f || fy < Void + 1f) continue;
                    if (bb.min.y > fy + 0.05f) continue;            // not touching the floor

                    Vector3 cp = new Vector3(c.x, fy, c.z);
                    try { cp = col.ClosestPoint(cp); } catch { /* non-convex collider: use the centre */ }

                    var ext = bb.extents;
                    float radius = Math.Clamp(Math.Min(ext.x, ext.z) * 1.1f, 0.025f, 0.3f);
                    float speed = MathF.Sqrt(vel.x * vel.x + vel.z * vel.z);
                    float press = Math.Clamp(-vel.y / 1.5f, 0f, 1f);

                    // where it touched last frame: the push sweeps the whole path in between
                    var here = new Vector2(cp.x, cp.z);
                    var before = here;
                    if (prevContact.TryGetValue(key, out var pc) && (pc - here).sqrMagnitude < 1f) before = pc;
                    nextContact[key] = here;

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
                        float cap = 6f * Math.Clamp(radius / 0.1f, 0.3f, 2f) * (isPlayer ? 2f : 1f);
                        float runOut = isPlayer ? 1.5f : 0.45f;            // metres to give most of it back
                        if (wetHere > 0.0002f)
                            cs.Ml = Math.Min(cap, cs.Ml + (0.4f + speed) * 1.2f * carryK * dt * (isPlayer ? 2f : 1f));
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
                        cs.Ml *= MathF.Exp(-dt / 20f);                // wipes off / dries over time
                        carry[key] = cs;
                    }
                }
            }
            (prevPos, nextPos) = (nextPos, prevPos);
            (prevContact, nextContact) = (nextContact, prevContact);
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
    private bool bodiesBroken;
    private void ListBodies(float now)
    {
        if (bodiesBroken || now - bodiesListedAt < 1f) return;
        bodiesListedAt = now;
        try
        {
            bodies.Clear();
            var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<RagdollBody>());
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
        return best;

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
    {
        float k = Math.Clamp(-vel.y / 3.5f, 0.4f, 2f);
        float size = Math.Clamp(radius / 0.12f, 0.6f, 2.5f);
        float pool = Math.Clamp(wetHere / 0.0015f, 0.3f, 1.6f);
        var drift = new Vector3(vel.x, 0f, vel.z) * 0.3f;
        int n = Math.Min(48, (int)((8 + 12 * k) * size * pool) + rng.Next(5));
        float thrown = 0f;
        for (int i = 0; i < n; i++)
        {
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            float r = (float)rng.NextDouble();
            float d = 0.0015f + 0.0045f * r * r;                                   // 1.5-6 mm, mostly small
            float ml = d * d * d * 5.2e5f;                                         // a sphere of that size, in ml
            thrown += ml;
            if (FlyBudget())
            {
                var p0 = at + dir * (radius * 0.7f) + Vector3.up * 0.01f;
                var v0 = dir * ((0.8f + 2.2f * (float)rng.NextDouble()) * k)
                       + Vector3.up * ((1.0f + 2.0f * (float)rng.NextDouble()) * k) + drift;
                if (Droplets.Launch(p0, v0, d, BloodDroplets.Kind.Spray, ml)) continue;
            }
            // no droplet to spare: put it straight where it would have landed
            float dist = radius + 0.03f + (float)rng.NextDouble() * 0.4f * k;
            Route(at + dir * dist + drift * 0.3f, ml);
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
        if (hits.Count == 0) return;
        if (Settings.Splashes.Value)
            foreach (var p in hits)
            {
                var t = FindNear(Cell(p.x), Cell(p.z), p.y, 0.3f);
                if (t == null || !t.Ready || t.IsWall) continue;
                float wet = WetAt(t, p);
                if (wet < 0.0003f) continue;
                Splash(p, new Vector3(0f, -6f, 0f), 0.03f, wet, t);
                bulletSplashesSinceLog++;
            }
        hits.Clear();
    }

    // at most ~60 extra flying droplets a second from CarlFlow, so it never floods the game's
    // droplet system (and droplets landing can never set off an endless chain of new ones)
    private float flyTokens = 60f, flyRefillAt;
    private bool FlyBudget()
    {
        float now = Time.time;
        if (now > flyRefillAt) { flyTokens = Math.Min(60f, flyTokens + (now - flyRefillAt) * 60f); flyRefillAt = now; }
        if (!Droplets.Available || flyTokens < 1f) return false;
        flyTokens -= 1f;
        return true;
    }

    private int UploadPushers()
    {
        int n = Math.Min(MaxPushers, pushers.Count);
        for (int i = 0; i < n; i++)
        {
            var p = pushers[i];
            pushTex.SetPixel(i, 0, new Color(p.X, p.Z, p.Radius, p.Strength));
            pushTex.SetPixel(i, 1, new Color(p.Vx, p.Vz, p.FloorY, p.Press));
            pushTex.SetPixel(i, 2, new Color(p.PX, p.PZ, 0, 0));
        }
        if (n > 0) pushTex.Apply(false);
        return n;
    }

    private int UploadSplats()
    {
        int n = Math.Min(MaxSplats, splatA.Count);
        if (n == 0) return 0;
        for (int i = 0; i < n; i++)
        {
            var a = splatA[i];
            splatTex.SetPixel(i, 0, new Color(a.x, a.y, a.z, a.w));
            var bb = splatB[i];
            splatTex.SetPixel(i, 1, new Color(bb.x, bb.y, bb.z, bb.w));
        }
        splatTex.Apply(false);
        return n;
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

    private bool coverBroken;

    private void ReadCoverage()
    {
        if (coverBroken) return;
        try
        {
            int size = T * CoverBlocks;
            var prev = RenderTexture.active;
            RenderTexture.active = coverRT;
            coverCpu.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
            RenderTexture.active = prev;
            var px = coverCpu.GetPixels();
            coverage ??= new float[size * size];
            drainNow ??= new float[size * size];
            drainCell ??= new float[size * size];
            deepCell ??= new float[size * size];
            int n = Math.Min(coverage.Length, px.Length);
            for (int i = 0; i < n; i++)
            {
                var c = px[i];
                coverage[i] = c.r;                              // deepest liquid
                drainNow[i] = c.g;                              // all blood that has drained off an edge here
                drainCell[i] = c.b;                             // the cell most of it drained into
                deepCell[i] = c.a;                              // the cell where it is deepest
            }
            CollectDrains();
            CollectCeilingDrips(0.25f);                         // (read every quarter second)
        }
        catch (Exception e)
        {
            coverBroken = true;
            coverage = null;
            Plugin.L.LogWarning($"Sanguine: no wetness map in this game build (splashes and smears use whole-tile wetness): {e.Message}");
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

    private void ReadStats()
    {
        var prev = RenderTexture.active;
        RenderTexture.active = statsRT;
        statsCpu.ReadPixels(new Rect(0, 0, 2 * T, T), 0, 0, false);
        RenderTexture.active = prev;

        var px = statsCpu.GetPixels();
        int w = 2 * T;
        float now = Time.time, edge = Settings.SpawnEdgeDepth.Value;
        int spawned = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            var t = slots[i];
            if (t == null || !t.Ready) continue;
            int tx = i % T, tz = i / T;
            Color e = px[tz * w + 2 * tx];
            Color m = px[tz * w + 2 * tx + 1];
            if (m.g > 1e-5f) t.LastWet = now;
            t.MaxDepth = m.g;
            maxDepthSeen = Math.Max(maxDepthSeen, m.g);
            maxShownSeen = Math.Max(maxShownSeen, m.a);
            if (spawned >= 8) continue;
            float[] edges = { e.r, e.g, e.b, e.a };
            for (int d = 0; d < 4 && spawned < 8; d++)
            {
                if (edges[d] > edge && t.Nb[d] == null)
                {
                    if (SpawnNeighbour(t, d) != null) spawned++;
                }
            }
        }
    }
}
