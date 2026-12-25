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
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>One square of simulated floor or wall.</summary>
internal sealed class Tile
{
    public int Index, Ix, Iz;
    public float X0, Z0, BaseY;
    public float[] Bed;
    public float[] Off;                                // walls: how far each cell's surface stands out from the plane (m)
    public int BakeRow;
    public int Rough = 1;                              // (157) scanned every 2nd / 4th cell where the floor is uneven (many patches waited): done in full later (FlowCore.Rays.cs)
    public bool Ready;
    private static int madeN; public readonly int Made = ++madeN;      // (181) which of two patches at one place was there first
    public bool Heated;                                // (128) fire reached its blood: charred crust breaks under feet (pushers even when long dry)
    public float LastWet;                              // last time it held any liquid
    public float LastFed = Time.time;                  // last time blood was laid on it (0.6.3)
    public int PushQuietUntil;                         // frame: nothing movable was over it, look again then
    public float MaxDepth;                             // deepest liquid in the tile at the last stats read
    public int EdgeWet;                                // bit d: liquid deep enough at edge d to flow on over it (last stats read)
    public float Lo, Hi;                               // lowest / highest surface over BaseY (walls: out of the plane); MeasureTile
    public bool Asleep;                                // nothing goes on here: left out of the flow (FlowCore.Doze.cs)
    public float StirredAt = Time.time, DozedAt;       // last time something happened on it; asleep: dried up to then
    public float StatAt = -99f, Moves, Ripple;         // last stats read of it: when, blood changing place (ml/s), highest ripple (m)
    public float LastUsed;                             // last time a splat beside it asked for it (not given up then: AllocIndex)
    public bool Flat;                                  // level, with nothing standing on it: a coarse mesh fits it as well (MeasureTile)
    public int Fit;                                    // (158) not level: the coarsest mesh that still follows its ground (FlowCore.Detail.cs)
    public bool Thin = true;                           // its blood stands too low to see any relief (dried stain, films; UseStats)
    public bool Frothy;                                // lung froth was laid on it: heaped up in mounds
    public float MaxStain;                             // its darkest dried stain (m) at the last stats read
    public bool Wet;                                   // rinse water lies on it or beside it: its passes run here (FlowCore.Rinse.cs)
    public float WaterAt = -99f;                       // last time there was rinse water on it
    public float RinsedAt = -99f;                      // last time some landed on it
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
    public Carrier Carry;                              // (162) the moving thing it lies on: the lift's car, a door of it (FlowCore.Carried.cs)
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
    public Vector4 Rect, Info;                         // its _TileRect / _TileInfo (Info.z = mesh spacing, w = rinse water on it)
    public Vector3 Move;                               // (162) how far what it lies on has carried it (_TileMove, FlowCore.Carried.cs)
    public int SettledSlot = -1;                       // (0.6.4) drawing a settled tile from the settled store
    public bool Stored;                                // .. with that store's material
    public bool Twice;                                 // (170) a wall's: its soft outline drawn after it
    public readonly FlowCore.VisState Vis = new();     // whether it can be seen at all (FlowCore.Seen.cs)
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
    // (170) the soft pixel round what is on walls, drawn after all of it and without depth (CarlFlowSurface, _SoftPass)
    private Material surfSoft, settledSoft;
    private static Material SoftOf(Material m)
    {
        var s = new Material(m) { hideFlags = HideFlags.HideAndDontSave };
        s.enableInstancing = true;
        s.SetFloat(Id("_SoftPass"), 1f);
        s.SetFloat(Id("_ZWr"), 0f);
        s.SetFloat(Id("_Off"), -1f);                           // (behind the blood itself: not worked out again under it)
        s.renderQueue = m.renderQueue + 1;
        return s;
    }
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
    private readonly Mesh[] lodMesh = new Mesh[5];
    private readonly float[] lodStep = new float[5];                            // which one each patch gets: FlowCore.Detail.cs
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
    private const int PassFroth = 7, PassCover = 8, PassDrain = 9, PassSkin = 10, PassTrace = 11, PassWick = 21;   // sim shader pass order
    private bool simMeshDirty = true, nbrDirty = true, showStale = true;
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
        if (!Settings.BloodOn) return;                         // (183) the game's own blood lies there
        // floors and ramps; walls and steep slopes (normal.y < 0.5) run as wall fluid; ceilings and
        // undersides (normal.y < -0.4) hang in drops and drip
        bool wall = normal.y < 0.5f;
        if (wall && !Settings.Blood(Settings.WallBlood)) return;
        if (normal.y < -0.4f && !Settings.Blood(Settings.CeilingBlood)) return;
        if (surface != null)
        {
            if (SiteDeposit(point, normal, surface, ml)) return;    // (148) the building site's bars, blocks, drum, wet concrete, the water in its shaft
            if (FactoryDeposit(point, surface, ml)) return;    // (146) on the steel works' machines: the belt carries it, the molten metal hisses
            int layer = surface.gameObject.layer;
            int body = BloodDroplets.BodyLayer, player = BloodDroplets.PlayerLayer;
            if ((body > 0 && layer == body) || (player > 0 && layer == player)) return;
            var rb = surface.attachedRigidbody;
            if (rb != null && IsPlaten(rb)) { platenDepositsSinceLog++; return; }   // (113) on a press's plate: it goes up again, the blood would hang there
            if (rb != null && !rb.isKinematic) return;      // loose props move; skip them
            if (wall && rb != null && CarrierOf(surface) == null) return;                 // doors and other moving walls (162: but the lift's, whose blood goes along)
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
            if (fx != null && Settings.Blood(Settings.HideGamePools)) SetGamePoolsHidden(fx, true);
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
            // (0.6.4) patches drawing with the same mesh go to the GPU in one call: 256 of them took the
            // processor 1.8 ms a frame one by one, 0.5 together
            surfMat.enableInstancing = true;
            surfSoft = SoftOf(surfMat);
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
                var speckShader = NativeLoad.LoadShader(bundle, "CarlFlowSpeck", "Hidden/CarlFlow/Speck");
                if (speckShader == null || !speckShader.isSupported) Plugin.L.LogWarning("Sanguine: fine spray shader missing or unsupported (small drops on walls go into the fluid)");
                else speckMat = new Material(speckShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: no fine spray on walls (shader did not load): {e.Message}"); }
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
            try
            {
                var visShader = NativeLoad.LoadShader(bundle, "CarlFlowVis", "Hidden/CarlFlow/Vis");
                if (visShader == null || !visShader.isSupported) { visWhyNot = "can't run: shader missing or unsupported"; Plugin.L.LogWarning("Sanguine: out-of-sight shader missing or unsupported (blood behind walls is drawn too)"); }
                else visMat = new Material(visShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: blood behind walls is drawn too (shader did not load): {e.Message}"); }
            try
            {
                // (98) Unity's own sun shadow on his skin round our wounds (FlowCore.SunProbe.cs)
                var probeShader = NativeLoad.LoadShader(bundle, "CarlFlowSunProbe", "Hidden/CarlFlow/SunProbe");
                if (probeShader == null || !probeShader.isSupported) Plugin.L.LogWarning("Sanguine: sun probe shader missing or unsupported (our wounds' shade goes by rays towards the sun)");
                else probeMat = new Material(probeShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: our wounds' shade goes by rays towards the sun (sun probe shader did not load): {e.Message}"); }
            try
            {
                // (98) bubbles of blood drawn as see-through films (FlowCore.Sucking.cs: the sucking wounds' and the choking mouths')
                var bubbleShader = NativeLoad.LoadShader(bundle, "CarlFlowBubble", "Hidden/CarlFlow/Bubble");
                if (bubbleShader == null || !bubbleShader.isSupported) Plugin.L.LogWarning("Sanguine: bubble shader missing or unsupported (bubbles drawn as beads)");
                else bubbleMat = new Material(bubbleShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3000 };
                var smokeShader = NativeLoad.LoadShader(bundle, "CarlFlowSmoke", "Hidden/CarlFlow/Smoke");
                if (smokeShader == null || !smokeShader.isSupported) Plugin.L.LogWarning("Sanguine: smoke shader missing or unsupported (no smoke off burns)");
                else smokeMat = new Material(smokeShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3001 };
                // (127) blood settling in the dead (FlowCore.Livor.cs)
                frostShader = NativeLoad.LoadShader(bundle, "CarlFlowFrost", "Hidden/CarlFlow/Frost");
        if (frostShader == null || !frostShader.isSupported) { frostShader = null; Plugin.L.LogWarning("Sanguine: frost shader missing or unsupported (frozen parts aren't white)"); }
        livorShader = NativeLoad.LoadShader(bundle, "CarlFlowLivor", "Hidden/CarlFlow/Livor");
                if (livorShader == null || !livorShader.isSupported) { livorShader = null; Plugin.L.LogWarning("Sanguine: livor shader missing or unsupported (blood doesn't settle in the dead)"); }
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: bubbles drawn as beads (bubble shader did not load): {e.Message}"); }
            try
            {
                // (108) blood's heat for the game's thermal scope (FlowCore.Thermal.cs)
                var heatShader = NativeLoad.LoadShader(bundle, "CarlFlowHeat", "Hidden/CarlFlow/Heat");
                if (heatShader == null || !heatShader.isSupported) Plugin.L.LogWarning("Sanguine: heat shader missing or unsupported (blood isn't drawn in the thermal scope)");
                else heatMat = new Material(heatShader) { hideFlags = HideFlags.HideAndDontSave };
                var stampShader = NativeLoad.LoadShader(bundle, "CarlFlowSnowStamp", "Hidden/CarlFlow/SnowStamp");
                if (stampShader == null || !stampShader.isSupported) Plugin.L.LogWarning("Sanguine: snow stamp shader missing or unsupported (no tracks in the ski town's snow)");
                else snStampMat = new Material(stampShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: blood isn't drawn in the thermal scope (heat shader did not load): {e.Message}"); }
            try
            {
                // (158: the one drawn once, whatever lamps there are: FlowCore.Lamps.cs)
                Shader chunkShader = null;
                try { chunkShader = NativeLoad.LoadShader(bundle, "CarlFlowChunkStill", "Hidden/CarlFlow/ChunkStill"); } catch { }
                chunksStill = chunkShader != null && chunkShader.isSupported;
                if (!chunksStill) chunkShader = NativeLoad.LoadShader(bundle, "CarlFlowChunk", "Hidden/CarlFlow/Chunk");
                if (chunkShader == null || !chunkShader.isSupported) Plugin.L.LogWarning("Sanguine: flesh shader missing or unsupported (no flesh chunks)");
                else chunkMat = new Material(chunkShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: no flesh chunks (shader did not load): {e.Message}"); }
            try
            {
                Shader organShader = null;
                try { organShader = NativeLoad.LoadShader(bundle, "CarlFlowOrganStill", "Hidden/CarlFlow/OrganStill"); } catch { }
                organsStill = organShader != null && organShader.isSupported;
                if (!organsStill) organShader = NativeLoad.LoadShader(bundle, "CarlFlowOrgan", "Hidden/CarlFlow/Organ");
                if (organShader == null || !organShader.isSupported) Plugin.L.LogWarning("Sanguine: organ shader missing or unsupported (no organs fall out)");
                else organMat = new Material(organShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: no organs fall out (shader did not load): {e.Message}"); }
            try
            {
                var gutShader = NativeLoad.LoadShader(bundle, "CarlFlowGut", "Hidden/CarlFlow/Gut");
                if (gutShader == null || !gutShader.isSupported) Plugin.L.LogWarning("Sanguine: intestine shader missing or unsupported (the game's own come out)");
                else
                {
                    bowelMat = new Material(gutShader) { hideFlags = HideFlags.HideAndDontSave };
                    bowelInMat = new Material(gutShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2503 };
                    bowelInMat.SetFloat("_SeenRef", 64f); bowelInMat.SetFloat("_SeenComp", 3f);
                }
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: no intestines of ours (shader did not load): {e.Message}"); }
            try
            {
                var hollowShader = NativeLoad.LoadShader(bundle, "CarlFlowHollow", "Hidden/CarlFlow/Hollow");
                if (hollowShader == null || !hollowShader.isSupported) Plugin.L.LogWarning("Sanguine: skull shader missing or unsupported (a cut head keeps the game's painted brain)");
                else hollowMat = new Material(hollowShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: a cut head keeps the game's painted brain (shader did not load): {e.Message}"); }
            try
            {
                var tornShader = NativeLoad.LoadShader(bundle, "CarlFlowTorn", "Hidden/CarlFlow/Torn");
                if (tornShader == null || !tornShader.isSupported) Plugin.L.LogWarning("Sanguine: torn flesh shader missing or unsupported (broken heads keep the game's flat cuts)");
                else tornMat = new Material(tornShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: broken heads keep the game's flat cuts (shader did not load): {e.Message}"); }
            try
            {
                var pitShader = NativeLoad.LoadShader(bundle, "CarlFlowPit", "Hidden/CarlFlow/Pit");
                if (pitShader == null || !pitShader.isSupported) Plugin.L.LogWarning("Sanguine: wound shader missing or unsupported (flesh doesn't tear open)");
                else
                {
                    // (after the game's own insides, which it draws after everything solid (2500): so they needn't be left out on
                    // his body, which turned its other wounds into dark pits: owner: "black patches where the game's exit wounds are")
                    pitMat = new Material(pitShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2502 };
                    // (his organs seen in a deep hole: drawn only where the hole is, CarlFlowPit leaves bit 64 of the stencil there for them)
                    var endShader = NativeLoad.LoadShader(bundle, "CarlFlowPitEnd", "Hidden/CarlFlow/PitEnd");
                    if (organMat != null && endShader != null && endShader.isSupported)
                    {
                        pitEndMat = new Material(endShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2504 };
                        insideMat = new Material(organMat) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2503 };
                        insideMat.SetFloat(Id("_SeenRef"), 64f);
                        insideMat.SetFloat(Id("_SeenComp"), 3f);
                    }
                    if (tornMat != null) woundMat = new Material(tornMat) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2503 };
                    // (86: a sheet of his skin laid over him, a gash's or a caved-in head's: its outer band is the game's own picture, no outline)
                    try
                    {
                        var seamShader = NativeLoad.LoadShader(bundle, "CarlFlowTornSeam", "Hidden/CarlFlow/TornSeam");
                        if (seamShader != null && seamShader.isSupported)
                        {
                            seamMat = new Material(seamShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2503 };
                            // (103) burnt skin: among the solid things (Unity's sun shadow on it), nothing written to the depth (the game's blood
                            // on his skin, 2498, over it; his wounds of ours after 2500 too)
                            burnMat = new Material(seamShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2460 };
                            burnMat.SetFloat(Id("_ZWr"), 0f);
                        }
                        else Plugin.L.LogWarning("Sanguine: seam shader missing or unsupported (gashes and caved-in heads end in a line)");
                    }
                    catch (Exception e) { Plugin.L.LogWarning($"Sanguine: gashes and caved-in heads end in a line (seam shader did not load): {e.Message}"); }
                    // (87) his skin sunk in round a hole: a guard over it at 2500 (the game's ribs can't come in front of it), the depth
                    // put back at 2501 (CarlFlowPitGuard.shader)
                    try
                    {
                        var guardShader = NativeLoad.LoadShader(bundle, "CarlFlowPitGuard", "Hidden/CarlFlow/PitGuard");
                        if (guardShader != null && guardShader.isSupported)
                        {
                            guardMat = new Material(guardShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2500 };
                            guardBackMat = new Material(guardShader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2501 };
                            guardBackMat.SetFloat(Id("_GuardBack"), 1f);
                            guardBackMat.SetFloat(Id("_GuardZTest"), 8f);      // (Always)
                            guardBackMat.SetFloat(Id("_GuardComp"), 3f);       // (Equal)
                            guardBackMat.SetFloat(Id("_GuardPass"), 0f);       // (Keep)
                        }
                        else Plugin.L.LogWarning("Sanguine: guard shader missing or unsupported (the game's ribs may show through skin sunk in round a hole)");
                    }
                    catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the game's ribs may show through skin sunk in round a hole (guard shader did not load): {e.Message}"); }
                    // (before the guard over his sunk-in skin (2500): the holes they may lie in are drawn after them and mark where they are)
                    if (organMat != null) organMat.renderQueue = 2499;
                    if (chunkMat != null) chunkMat.renderQueue = 2499;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning($"Sanguine: flesh doesn't tear open (shader did not load): {e.Message}"); }
            LoadStillShaders(bundle);                        // (187)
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
            statsRT = MakeRT(StatsPerTile * T, T, RenderTextureFormat.ARGBFloat, FilterMode.Point, "CarlFlowStats");

            nbrTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            tileTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            pushTex = MakeTex(MaxPushers, 3, TextureFormat.RGBAFloat);
            splatTex = MakeTex(MaxSplats, 2, TextureFormat.RGBAFloat);
            splatRangeTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            pushMaskTex = MakeTex(T, T, TextureFormat.RGBAFloat);
            stagingPool.Add(MakeTex(R, R, TextureFormat.RGBAFloat));   // more are made when several tiles finish at once
            statsCpu = MakeTex(StatsPerTile * T, T, TextureFormat.RGBAFloat);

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
        m.vertices = v.Il();
        m.uv = uv.Il();
        m.normals = nor.Il();
        m.tangents = tan.Il();
        m.triangles = tri;
        float span = BakeUp + BakeDown + 0.5f;
        m.bounds = new Bounds(new Vector3(S / 2, 0, S / 2), new Vector3(span1, span * 2, span1));
        return m;
    }

    // =====================================================================
    //  Per frame
    // =====================================================================

    // (183) blood only, gore only, maps only: from this level on
    private void TakeModeNow()
    {
        bool blood = Settings.BloodOn;
        Settings.TakeMode();
        if (!blood || Settings.BloodOn) return;
        if (mopOut) { mopOut = false; try { UpdateMop(0f, Time.time); } catch { } }
        try { var fx = LabEffects.Live; if (fx != null) SetGamePoolsHidden(fx, false); } catch { }
    }

    private void Tick()
    {
        FreezeBegin();
        Fast.NewFrame();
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
        if (fx.Pointer != lastFx) { TakeModeNow(); ClearAll(); lastFx = fx.Pointer; tilesPlayer = IntPtr.Zero; ComputeBakeMask(); DrawAfterGameBlood(); ResetGameMarks(); }
        WatchOwnBody(Time.time);
        NewMap();                                             // (149) the game built a map: nothing of the old one stays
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
        UpdateDrive(Time.deltaTime);                          // (164) a machine driven by hand: the view is there (FlowCore.Drive.cs)
        if (Settings.Blood(Settings.HideGamePools)) SetGamePoolsHidden(fx, true);
        UpdateGameMarks(fx);                                  // "all blood is fluid": the game's own stains hidden
        Lap(Sec.Marks);
        MovePlates();                                         // (118) blood on a press's plate goes up and down with it
        MoveCarriers();                                       // (162) .. on the lift's car and doors too
        StepFlights(Time.deltaTime);                          // droplets hitting walls become wall deposits
        Lap(Sec.Flights);

        bool froth = frothSources.Count > 0 && Settings.Blood(Settings.LungFroth) > 0f;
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
        bool needBodies = Settings.GoreOn || OurMaps.Now != null || Settings.Blood(Settings.LungFroth) > 0f || Settings.Blood(Settings.CavityPooling) || Settings.Blood(Settings.HideGamePools) || Settings.Blood(Settings.MouthBlood) > 0f || Settings.Gore(Settings.FleshChunks) > 0f || Settings.Blood(Settings.BlastSpray) > 0f || Settings.Gore(Settings.OrgansFallOut) > 0f || Settings.Gore(Settings.HeadBreaking) > 0f || Settings.Gore(Settings.LimbTearing) > 0f || Settings.Gore(Settings.BodyCrushing) > 0f || Settings.Gore(Settings.FleshTearing) > 0f || Settings.Gore(Settings.TeethKnockedOut) > 0f || Settings.Gore(Settings.JawBreaking) > 0f || Settings.Gore(Settings.SinewStrands) > 0f || Settings.Gore(Settings.JellyBrain) > 0f || Settings.Gore(Settings.WeaponsStick) > 0f || chunks.Count > 0 || guts.Count > 0;
        if (needBodies) { ListBodies(Time.time); RefreshPartPositions(Time.time); }
        if (!Fast.Tested) TestFast();
        Lap(Sec.Bodies);
        GatherPushers(Time.deltaTime);
        Lap(Sec.Pushers);
        ProcessBulletHits();
        Lap(Sec.Bullets);
        UpdateWallSmears(Time.deltaTime, Time.time);
        Lap(Sec.WallSmears);
        UpdateFootprints(Time.time);
        Lap(Sec.Footprints);
        if (Settings.BloodOn) UpdateMop(Time.deltaTime, Time.time); Sub("Mop");                 // the player's mop
        if (Settings.BloodOn) UpdateRinse(Time.deltaTime, Time.time); Sub("Rinse");               // water to wash blood away
        UpdateHazards(Time.deltaTime, Time.time); Sub("Hazards"); UpdateSlaughter(Time.deltaTime, Time.time); Sub("Slaughter"); UpdateFactory(Time.deltaTime, Time.time); Sub("Factory"); UpdateSears(Time.time); Sub("Sears"); UpdateSite(Time.deltaTime, Time.time); Sub("Site"); UpdateSubway(Time.deltaTime, Time.time); Sub("Subway"); UpdateSnow(Time.deltaTime, Time.time); Sub("Snow"); UpdateHospital(Time.deltaTime, Time.time); Sub("Hospital"); UpdateEggs(Time.deltaTime, Time.time); Sub("Eggs"); StepPlayerHarm(Time.deltaTime, Time.time); Sub("PlayerHarm");   // (174: and what they do to the player) (133, 137, 146, 148) our maps' hazards and machines (FlowCore.Hazards.cs, .Slaughter.cs, .Factory.cs, .Site.cs)
        if (Settings.BloodOn) UpdateLuminol(Time.time); Sub("Luminol");                             // and luminol spray
        UpdatePortals(Time.deltaTime, Time.time); Sub("Portals");             // blood goes through the game's portals
        UpdateHeld(Time.time); Sub("Held");                                // (155) which of them the player has in hand
        UpdateLandings(Time.time); Sub("Landings");                            // (150) .. and what it does to him: our own gore
        UpdateSlams(Time.time); Sub("Slams");                               // bodies hitting the ground hard burst blood
        Lap(Sec.Mop);
        UpdateChunks(Time.deltaTime, Time.time); Sub("Chunks");              // bits of flesh thrown out of big wounds
        StepBlasts(Time.deltaTime, Time.time); Sub("Blasts");                // what an explosion does to him (FlowCore.Grenade.cs)
        Lap(Sec.Chunks);
        UpdateBowels(Time.deltaTime, Time.time); Sub("Bowels");              // (175) his intestines (FlowCore.Bowels.cs; before the organs, which empty the list of bullet marks)
        UpdateOrgans(Time.deltaTime, Time.time); Sub("Organs");              // the brain and organs out of gaping wounds
        Lap(Sec.Organs);
        UpdateHeads(Time.time); Sub("Heads");                               // heads split and burst, teeth knocked out
        UpdateTorn(Time.deltaTime, Time.time); Sub("Torn");                // the ragged rim of a head blown open
        UpdatePallor(Time.time); Sub("Pallor");                              // (108) his cut skin as pale as he is (FlowCore.Pallor.cs)
        UpdateBones(Time.time); Sub("Bones");                               // (151) broken bones out through his skin: ours, not the game's
        UpdateJaws(Time.time); Sub("Jaws");                                // his jaw torn loose, hanging off his face
        UpdateRips(Time.deltaTime, Time.time); Sub("Rips");                // (168) parts being pulled off him, in stages (FlowCore.Rip.cs)
        UpdateLimbs(Time.deltaTime, Time.time); Sub("Limbs");               // arms and legs torn off, or hanging by a strip
        UpdateLamps(Time.time); Sub("Lamps");                               // the lamps' light on bits of flesh and organs (FlowCore.Lamps.cs)
        UpdateSpines(Time.deltaTime, Time.time); Sub("Spines");              // his head torn off with his spine pulled out (FlowCore.Spine.cs)
        Lap(Sec.HeadGore);
        UpdateCrush(Time.time); Sub("Crush");                               // chests and limbs crushed by blunt weapons
        UpdatePress(Time.time); Sub("Press");                               // (110) .. and by the game's machines
        UpdateOpens(Time.time); Sub("Opens");                               // flesh peeled back from big wounds
        UpdateSlits(Time.deltaTime, Time.time); Sub("Slits");               // (176) his throat slit (FlowCore.Throat.cs)
        WatchHolesOff(Time.time); Sub("WatchHolesOff");                             // (102) a hole whose edge stands off his skin: made anew
        Lap(Sec.Crushing);
        UpdateBurns(Time.time); Sub("Burns");
        UpdateCrushSheets(Time.time); Sub("CrushSheets");
        WarpPressedRims(Time.time); Sub("WarpPressedRims");                           // (114) our torn ends pressed flat with him (FlowCore.Pressed.cs)                         // (113) crushed skin over what a machine pressed flat (FlowCore.Crushed.cs)
        UpdateBurnFx(Time.deltaTime, Time.time); Sub("BurnFx");              // (104) smoke, sparks and ash off charred skin (FlowCore.BurnFx.cs)                               // burnt skin: blisters, skin coming off, charred splits (FlowCore.Burns.cs)
        Lap(Sec.Sheets);
        UpdateStuck(Time.deltaTime, Time.time); Sub("Stuck");               // weapons stuck in him
        UpdateCastOff(Time.deltaTime, Time.time); Sub("CastOff");             // (126) blood flung off bloody melee weapons
        UpdateFireBlood(Time.deltaTime, Time.time); Sub("FireBlood");           // (127) blood boiling, cooking and charring in fire
        UpdateLivor(Time.time); Sub("Livor");                               // (127) blood settling in the dead
        try { UpdateSoak(Time.time); Sub("Soak, map upkeep"); } catch (Exception e) { if (!soakFailed) { soakFailed = true; Plugin.L.LogWarning($"Sanguine: soaking floors failed: {e}"); } }   // (128) floors that soak blood up
        UpdateBars(Time.time); Sub("Bars");                                // (171) the bar on a face without skin slips
        UpdateSkin(Time.deltaTime, Time.time); Sub("Skin");                // (171) loose skin in the hand, pieces of it torn off (FlowCore.Skin.cs)
        UpdateStrands(Time.deltaTime, Time.time); Sub("Strands");             // sinew between parts that come off
        Lap(Sec.Strands);
        UpdateCavities(Time.deltaTime);
        Lap(Sec.Cavities);
        UpdateMouthBlood(Time.deltaTime, Time.time); Sub("MouthBlood");          // coughing / vomiting blood
        UpdateChoke(Time.deltaTime, Time.time); Sub("Choke");               // and choking on it
        UpdateSucking(Time.deltaTime, Time.time); Sub("Sucking");             // holes in his chest sucking air (FlowCore.Sucking.cs)
        UpdateSpray(Time.deltaTime, Time.time); Sub("Spray");               // the mist a shotgun throws
        ClearDeposits(); Sub("ClearDeposits");
        Lap(Sec.Mouths);

        BakeStep();
        Lap(Sec.Bake);
        if ((drawLayerTimer += Time.unscaledDeltaTime) > 1f) { drawLayerTimer = 0f; UpdateDrawLayer(); Sub("DrawLayer"); }
        UpdateSettledWake(); Sub("SettledWake");
        UpdateCapture(); Sub("Capture");
        UpdateLag(); Sub("Lag"); UpdateVrBoard(Time.time);
        UpdateWarm(Time.unscaledTime); Sub("Warm");                         // (140) the gore's shaders made ready before the first wound
        if (!lagNoSim) Simulate();
        Lap(Sec.Sim);
        UpdateSpecks(Time.time); Sub("Specks");
        UpdateDrops(fx); Sub("Drops");
        Lap(Sec.Drops);
        ProcessDrains(); Sub("Drains");
        StepFalls(Time.deltaTime); Sub("Falls");                            // blood over edges: bodies of it, pours (FlowCore.Falls.cs)
        ProcessCeilingDrips(); Sub("CeilingDrips");
        Lap(Sec.Drains);
        PerfEnd(Time.unscaledDeltaTime);
        FreezeEnd(Time.unscaledTime);                         // (152) what had just happened when the game stood still

        if (Settings.DebugLog.Value && (logTimer += Time.unscaledDeltaTime) > 5f)
        {
            logTimer = 0;
            int readyCount = 0, total = 0;
            foreach (var t in slots) if (t != null) { total++; if (t.Ready) readyCount++; }
            lastStatusLine = $"Sanguine: deposits seen {depositsSeen} (on walls {wallDepositsSeen}: from pools {GameHooks.FromPools}, from effects {GameHooks.FromEffects}; effects calls on floors {GameHooks.EffectsOnFloors}; hanging drops {GameHooks.Hangs}, on walls {GameHooks.HangsOnWalls}), tiles {readyCount}/{total} ready (full atlas: wet tiles frozen into stains {tilesFrozenWet}, new tiles refused {tilesRefused}, old edges waiting {edgeSpawnsWaiting}; blood over a floor laid on it {fellToFloorBelow} (waiting for its scan {pendingDropped}), most patches at one place {MostStacked()} (another refused there {stackRefused}; floors left to the patch that had them first {floorsLeft} cells, blood kept on what stands above a floor {keptUp}; blocked cells scanned again {cellsRescanned}, free now {cellsFreed}; scans through the player or loose things {scansThroughMovers}); wall tiles {wallTiles.Count} on {planes.Count} walls, {bareWall.Count} spots with no wall), baking {bakeQueue.Count}, splats waiting {splatA.Count}, sim steps {stepsSinceLog}, deepest {maxDepthSeen * 1000f:0.###} mm, deepest drawn (smoothed) {maxShownSeen * 1000f:0.###} mm, droplets followed {flightsSinceLog} (in flight {flights.Count}, slow drips not followed {dripsNotFollowed}), wall hits by droplets {wallHitsSinceLog}, spills over edges {spillsSinceLog} (down a face {faceSpillsSinceLog}), drips off walls and ledges {dripsSinceLog} ({drippedMlSinceLog:0.##} ml), game pool-overflow drips stopped {overflowDropsStopped}, bullet splashes {bulletSplashesSinceLog}, explosion splashes {blastSplashesSinceLog}, splash fingers {splashFingersSinceLog}, hardest splash {splashMostK:0.#}, drops landing hard {fallSplashesSinceLog}, drops leaving drop marks {dropMarksSinceLog} (of them spurts {dropMarksSpurtSinceLog}, with spines ahead {dropMarkSpinesSinceLog}), ceiling tiles {CeilingTiles()}, ceiling drips {ceilingDripsSinceLog}, wall smears {wallSmearsSinceLog} (body parts touching walls {wallContactsSinceLog}, of them ceilings {ceilingContactsSinceLog}, bloody parts {BloodyLimbs()}),game footprints replaced {GamePrintsStopped}, footprints {printsSinceLog} (player {(player != null ? "found" : "not found")}, blood on feet {footLoad[0]:0.##}/{footLoad[1]:0.##}), most objects pushing blood at once {pushersSinceLog} ({PushStatus()}), splashes {splashesSinceLog}, smear lines {smearDropsSinceLog}, flying droplets launched {Droplets.Launched}{(coverage == null ? " (no wetness map)" : "")}, lung-wounded bodies {frothSources.Count}, frothy drops {frothDropsSinceLog}, bodies {bodies.Count}, {MouthStatus()}, {OxStatus()}, {SpeckStatus()}, {WoundStatus()}, {SlamStatus()}, {LandingStatus()}; {BonesStatus()}; {FallStatus()}, {MopStatus()}, {RinseStatus()}, {HazardStatus()}, {SlaughterStatus()}, {FactoryStatus()}, {SiteStatus()}, {SubwayStatus()}, {SnowStatus()}, {HospitalStatus()}, {PlayerHarmStatus()}, {SprayStatus()}, {ChokeStatus()}, {SuckStatus()}, {BurnStatus()}, {CrushSkinStatus()}, {PressedGoreStatus()}, {PressStringStatus()}, {SpineStatus()}, {ChunkStatus()}, {OrganStatus()}, {BowelStatus()}, {HeadStatus()}, {StuckStatus()}, {CastOffStatus()}, {FireBloodStatus()}, {LivorStatus()}, {CongestStatus()}, {SoakStatus()}, {PortalStatus()}, {LumiStatus()} (blood cleared keeping tiles {clearedKeepingTiles}x; {NumbersStatus()}{OwnBodyStatus()}; {SettledStatus()}, {GhostStatus()}), {SeenStatus()}, {AllBloodStatus()}, {DropsStatus()}, {VesselStatus()}, {PerfStatus()}, {LagStatus()}, {CpuStatus()}";
            Plugin.L.LogInfo(lastStatusLine);
            ResetAllBloodCounters();
            maxDepthSeen = maxShownSeen = 0f;
            tilesFrozenWet = tilesRefused = edgeSpawnsWaiting = fellToFloorBelow = pendingDropped = stackRefused = floorsLeft = keptUp = cellsRescanned = cellsFreed = scansThroughMovers = 0;
            pushersSinceLog = splashesSinceLog = smearDropsSinceLog = frothDropsSinceLog = 0; splashMostK = 0f; pushLooksSinceLog = pushCollidersSinceLog = pushMovableSinceLog = 0; pushFramesSinceLog = 0;
            ResetWoundCounters();
            ResetMouthCounters();
            dripsSinceLog = spillsSinceLog = faceSpillsSinceLog = wallHitsSinceLog = flightsSinceLog = printsSinceLog = bulletSplashesSinceLog = blastSplashesSinceLog = splashFingersSinceLog = fallSplashesSinceLog = dropMarksSinceLog = dropMarksSpurtSinceLog = dropMarkSpinesSinceLog = wallSmearsSinceLog = wallContactsSinceLog = ceilingContactsSinceLog = ceilingDripsSinceLog = 0;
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
                    if (m.Pointer == surfMat.Pointer || (surfSoft != null && m.Pointer == surfSoft.Pointer) || (settledSoft != null && m.Pointer == settledSoft.Pointer) || (settledMat != null && m.Pointer == settledMat.Pointer) || m.Pointer == simMat.Pointer) continue;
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
        if (settledMat != null) settledMat.renderQueue = queue;
        if (surfSoft != null) surfSoft.renderQueue = queue + 1;
        if (settledSoft != null) settledSoft.renderQueue = queue + 1;
        if (blobMat != null) blobMat.renderQueue = Math.Max(queue, 2990);   // see-through edges: after everything solid
        if (printMat != null) printMat.renderQueue = queue + 1;      // footprints over the floor's blood
        // (0.6.3) flying drops and the mop just before the pools, so the pools' GrabPass holds them
        // (their reflections had mirrored the floor behind a stream instead: white / orange patches)
        // (165) the fine spray on walls between them and the pools: a run covers the marks it goes over, and the grab they take has the drops in it
        if (dropMat != null) dropMat.renderQueue = queue - 2;
        if (mopMat != null) mopMat.renderQueue = queue - 2;
        if (speckMat != null) speckMat.renderQueue = queue - 1;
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
        SeenOff();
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
        var on = CarrierAt(p);
        Tile past = null;
        foreach (var t in list)
        {
            if (t.Carry != on || p.y > t.BaseY + BakeUp + 0.05f || p.y < t.BaseY - BakeDown) continue;
            if (t.Ready)
            {
                float b = BedAt(t, p);
                if (b > Wall - 1f) continue;                      // something tall here: needs its own tile
                if (b > Void + 1f && MathF.Abs(b - p.y) > 0.08f) continue;
                if (b <= Void + 1f) { past ??= t; continue; }     // (181) a drop there, or another patch's floor (LeaveFloors): that one first
            }
            return t;
        }
        return past;
    }

    // (123) Blood given at a point over a floor a patch here has already scanned (off a wound of somebody lying there, off a
    // chunk or an organ on him) falls onto that floor. Before, each such point got a NEW patch at its own height, whose scan
    // found the same floor 8+ cm under it, so the next one made another: 200+ patches stacked at one place in the owner's log,
    // all close by and so at full mesh detail (the lag), and the blood given to them lost (it lay on no cell).
    private Tile FloorBelow(ref Vector3 p)
    {
        if (!map.TryGetValue(Key(Cell(p.x), Cell(p.z)), out var list)) return null;
        Tile best = null;
        float bestB = float.MinValue, bestOff = float.MaxValue;
        var on = CarrierAt(p);
        foreach (var t in list)
        {
            if (!t.Ready || t.IsWall || t.Bed == null || t.Carry != on) continue;
            float b = BedAt(t, p);
            if (b <= Void + 1f || b >= Wall - 1f) continue;          // nothing scanned there, or something tall
            if (b > p.y + 0.08f || p.y - b > BakeDown) continue;     // a floor above it (it is under a table), or too far down
            float off = MathF.Abs(t.BaseY - b);
            if (best == null || b > bestB + 0.02f || (MathF.Abs(b - bestB) <= 0.02f && off < bestOff)) { best = t; bestB = b; bestOff = off; }
        }
        if (best == null) return null;
        // (181) blood ON something above that floor (a bench, a log, a chair) stays on it: it gets a patch of its own
        if (p.y - bestB > 0.10f && Rays.Cast(p + new Vector3(0f, 0.04f, 0f), new Vector3(0f, -1f, 0f), out RaycastHit under, 0.07f, bakeMask) && ((Vector3)under.normal).y > 0.6f && !LooseHit(under, on)) { keptUp++; return null; }
        p.y = bestB;
        return best;
    }

    private int fellToFloorBelow, pendingDropped, keptUp, floorsLeft;

    // (181, owner: blood on benches is bad and "blood on the floor around them glitches (i also noticed this on a carpet in the hospital map office)") A patch made for a bench's seat scans the
    // floor round it as well, a metre down, and so did another patch of that floor: two drawn in one place, fighting over which is on top, each with its own blood. Now a place that an
    // earlier patch already has is a drop to a later one: blood runs over the edge onto the patch whose floor it is.
    private void LeaveFloors(Tile t)
    {
        if (t.IsWall || t.Bed == null || !map.TryGetValue(Key(t.Ix, t.Iz), out var list) || list.Count < 2) return;
        foreach (var o in list)
        {
            if (o == t || !o.Ready || o.IsWall || o.Bed == null || o.Carry != t.Carry || o.Made >= t.Made) continue;
            for (int i = 0; i < R * R; i++)
            {
                float a = t.Bed[i];
                if (a <= Void + 1f || a >= Wall - 1f || MathF.Abs(o.Bed[i] - a) > 0.025f) continue;
                t.Bed[i] = Void; t.Off[i] = Void; floorsLeft++;
            }
        }
    }

    private int MostStacked()
    {
        int most = 0;
        foreach (var kv in map) if (kv.Value.Count > most) most = kv.Value.Count;
        return most;
    }

    /// <summary>The patch blood at p goes into: one that has p on its floor, else the floor under p, else a new one.</summary>
    private Tile FindOrMakeTile(ref Vector3 p)
    {
        OntoSnow(ref p);                                                    // (181)
        var t = FindTile(p);
        if (t != null) return t;
        // (124) a patch here scanned something standing at p (the player's legs, a body since moved): looked at again
        var w = BlockedAt(p);
        if (w != null && RescanAround(w, p)) { t = FindTile(p); if (t != null) return t; }
        t = FloorBelow(ref p);
        if (t != null) { fellToFloorBelow++; return t; }
        // never two patches at one place and height: a new one's scan would find the same as the old one's (they stacked,
        // 47 in the owner's capture). The blood goes to that one and lies where it fits.
        var on = CarrierAt(p);
        var same = FindNear(Cell(p.x), Cell(p.z), p.y, 0.2f, on);
        if (same != null && !same.IsWall) { stackRefused++; return same; }
        return CreateTile(Cell(p.x), Cell(p.z), p.y, on);
    }

    private int stackRefused, cellsRescanned, cellsFreed;
    private readonly Dictionary<int, float> rescanDue = new();

    private Tile BlockedAt(Vector3 p)
    {
        if (!map.TryGetValue(Key(Cell(p.x), Cell(p.z)), out var list)) return null;
        var on = CarrierAt(p);
        foreach (var t in list)
        {
            if (!t.Ready || t.IsWall || t.Bed == null || t.Carry != on) continue;
            if (p.y > t.BaseY + BakeUp + 0.05f || p.y < t.BaseY - BakeDown) continue;
            if (BedAt(t, p) > Wall - 1f) return t;
        }
        return null;
    }

    // cells round p that the scan found blocked, scanned again (at most twice a second a patch); true if any is floor now
    private bool RescanAround(Tile t, Vector3 p)
    {
        float now = Time.time;
        if (rescanDue.TryGetValue(t.Index, out float due) && now < due && now > due - 5f) return false;
        rescanDue[t.Index] = now + 0.5f;
        RefreshPlayerRoots();
        int cx = Math.Clamp((int)((p.x - t.X0) / cell), 0, R - 1), cz = Math.Clamp((int)((p.z - t.Z0) / cell), 0, R - 1);
        bool freed = false;
        for (int z = Math.Max(0, cz - 4); z <= Math.Min(R - 1, cz + 4); z++)
            for (int x = Math.Max(0, cx - 4); x <= Math.Min(R - 1, cx + 4); x++)
            {
                int i = z * R + x;
                if (t.Bed[i] < Wall - 1f) continue;
                ScanCell(t, x, z);
                cellsRescanned++;
                if (t.Bed[i] < Wall - 1f) { freed = true; cellsFreed++; }
            }
        if (freed)
        {
            UploadBed(t);
            MeasureTile(t);
            Stir(t, now);
            simMeshDirty = nbrDirty = true;
        }
        return freed;
    }

    // (123) blood waiting for a patch's scan, given above the floor that scan found: onto it (else it lay on no cell)
    private Vector3 OntoBed(Tile t, Vector3 p)
    {
        if (t.IsWall || t.Bed == null) return p;
        float b = BedAt(t, p);
        if (b <= Void + 1f || b >= Wall - 1f || b > p.y - 0.05f || p.y - b > BakeDown) return p;
        pendingDropped++;
        return new Vector3(p.x, b, p.z);
    }

    private Tile FindNear(int ix, int iz, float y, float within, Carrier on)
    {
        if (!map.TryGetValue(Key(ix, iz), out var list)) return null;
        Tile best = null;
        float bestD = within;
        foreach (var t in list)
        {
            if (t.Carry != on) continue;
            float d = MathF.Abs(t.BaseY - y);
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }

    private Tile CreateTile(int ix, int iz, float baseY, Carrier on = null)
    {
        int idx = AllocIndex();
        if (idx < 0) return null;
        var t = new Tile
        {
            Index = idx, Ix = ix, Iz = iz, BaseY = baseY,
            X0 = ix * S, Z0 = iz * S, LastWet = Time.time, Carry = on,
            Origin = new Vector3(ix * S, baseY, iz * S)
        };
        slots[idx] = t;
        if (!map.TryGetValue(Key(ix, iz), out var list)) map[Key(ix, iz)] = list = new List<Tile>(1);
        list.Add(t);
        bakeQueue.Add(t);
        clearOps.Add(idx);
        bool revived = on == null && SettledRevive(t);        // (0.6.4) a settled tile here comes back whole
        if (!revived) { t.Bed = new float[R * R]; t.Off = new float[R * R]; if (on == null) GhostRevive(t); }
        ResetDrains(idx);
        for (int d = 0; d < 4; d++)
        {
            var nb = FindNear(ix + Dx[d], iz + Dz[d], t.BaseY, 0.9f, on);
            if (nb != null && nb.Nb[d ^ 1] == null) { t.Nb[d] = nb; nb.Nb[d ^ 1] = t; }
        }
        nbrDirty = true;
        if (revived) { bakeQueue.Remove(t); FinishBake(t, true); }  // its scan was kept: ready at once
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
            // (dry = nothing of it wanted lately: a tile smeared with blood too thin to stay wet, or one
            // that splats beside it keep asking for, was given up first and asked for again at once:
            // ~85 swaps a second while smearing)
            float quiet = now - t.LastFed, dry = Math.Min(now - Math.Max(t.LastWet, t.LastUsed), quiet);
            // (after 0.6.3) its neighbour's blood stands at the shared edge: given up, it would be
            // asked for again at the next stats read. Two such tiles kept swapping places, ~16 swaps a second.
            bool needed = false;
            for (int d = 0; d < 4 && !needed; d++) needed = t.Nb[d] != null && (t.Nb[d].EdgeWet & (1 << (d ^ 1))) != 0;
            if (needed && edgeSpawnOnly) continue;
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
            if (needed) score -= 2e6f;
            if (t.Carry != null) score -= 5e5f;                 // (162: its blood would be gone: nothing keeps it)
            if (score > bestScore) { bestScore = score; best = t; }
        }
        if (best == null) { if (edgeSpawnOnly) edgeSpawnsWaiting++; else tilesRefused++; return -1; }
        if (now - best.LastWet < 1f) tilesFrozenWet++;
        Release(best);
        return best.Index;
    }

    private int tilesRefused, tilesFrozenWet, edgeSpawnsWaiting;
    private bool edgeSpawnOnly;                          // AllocIndex for a neighbour that old blood at an edge asks for: not worth a tile another edge needs

    private void Release(Tile t)
    {
        // (0.6.4) kept whole in the settled store (FlowCore.Settled.cs), else a ghost stain that
        // luminol still finds (FlowCore.Ghosts.cs)
        if (t.Plane?.Holder == null && t.Carry == null && !TrySettle(t)) MakeGhost(t);      // (118: a press's plate's tiles go: they move)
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
        if (t.View != null) { FreeView(t.View); t.View = null; }
        bakeQueue.Remove(t);
        for (int i = splatB.Count - 1; i >= 0; i--)
            if ((int)splatB[i].x == t.Index) { splatB.RemoveAt(i); splatA.RemoveAt(i); }
        slots[t.Index] = null;
        nbrDirty = simMeshDirty = true;
        if (t.Wet) waterSetDirty = true;
    }

    private void ClearAll()
    {
        DropLivors();                                      // (127) a new level: his skin renderers are gone
        heats.Clear();
        if (slots == null) return;
        foreach (var t in slots)
            if (t?.View != null) { FreeView(t.View); t.View = null; }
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
        ClearSpecks();
        slamLandings.Clear();
        ClearFalls();
        ClearLuminol();
        ClearPortals();
        ClearSettled();
        ClearGhosts();
        ClearWater();
        ClearChunks();
        ClearSpray();
        ClearOrgans(true); ClearSkin(); ClearBowels(true);
        ClearHeads();
        ClearSpines();
        ClearStrands();
        partsSeen.Clear();
        if (drainSeen != null) { Array.Clear(drainSeen, 0, drainSeen.Length); Array.Clear(drainPending, 0, drainPending.Length); }
        bakeQueue.Clear();
        refineQueue.Clear(); refining = null; bakesWaiting = 0;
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
            t.StirredAt = Time.time;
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
        ClearSpecks();
        ClearBlockBlood();
        SettledOnClearBlood();                                // settled tiles: unstained ghosts (luminol still finds them)
        ClearGhostStains();                                   // (luminol still finds them)
        ClearPortals();
        ClearWater();
        ClearChunks(false);
        haze.Clear();
        ClearOrgans(false); ClearSkin(); ClearBowels(false);
        ClearSpines();
        ClearStrands();
        slamLandings.Clear();
        ClearFalls();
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
        var nb = FindNear(t.Ix + Dx[d], t.Iz + Dz[d], y, 0.9f, t.Carry);
        if (nb != null)
        {
            if (nb.Nb[d ^ 1] == null) { t.Nb[d] = nb; nb.Nb[d ^ 1] = t; nbrDirty = true; }
            return t.Nb[d];
        }
        if (t.Carry != null && !t.Carry.Over(t.Ix + Dx[d], t.Iz + Dz[d], S)) return null;      // (its floor ends there)
        return CreateTile(t.Ix + Dx[d], t.Iz + Dz[d], y, t.Carry);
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
        // (124) a spurt's drop coming down at a slant leaves a drop's mark: round, drawn out the way it was going, a tail
        // and a fleck ahead of it (owner: a cut neck's blood on the floor "should be more droplet shaped", it was one lacy sheet)
        float impactV = ImpactVelAt(p, out Vector3 vIn, out bool spurtIn);
        if (MarksDrop(vIn, spurtIn) && DropMark(p, ml, vIn, froth, vary, spurtIn)) return;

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
        float impact = impactV;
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

    private int fallSplashesSinceLog, dropMarksSinceLog, dropMarksSpurtSinceLog, dropMarkSpinesSinceLog;

    // (124) The mark a drop leaves landing at a slant (a jet from a wound): a compact round stain (thicker, so its edge is
    // clean, not the lacy edge of a thin film), drawn out along the way it was going by as much as it came in flat
    // (1 / sin of the angle, up to 3.5x), a thin tail off its far end and now and then a fleck ahead. Each drop of a spurt
    // a mark of its own; where they keep landing on each other they still pool.
    // (126) which landings leave such a mark: a spurt's drop at a slant (124), and (SpatterMarks) any drop that lands fast and at a
    // slant, as real spatter does (owner picked "spatter marks for all drops"): more than 0.8 m/s along the floor and coming in at
    // under ~60 degrees. One falling near straight down keeps the round splat with its satellites
    private bool MarksDrop(Vector3 v, bool spurt)
    {
        float hs2 = v.x * v.x + v.z * v.z;
        if (spurt) return hs2 > 0.5f * 0.5f;
        float k = Math.Clamp(Settings.SpatterMarks.Value, 0f, 1f);
        if (k <= 0f || hs2 < 0.8f * 0.8f || hs2 < 0.36f * v.y * v.y) return false;
        return k >= 1f || rng.NextDouble() < k;
    }

    private bool DropMark(Vector3 p, float ml, Vector3 v, float froth, float vary, bool spurt = true)
    {
        if (!(ml > 0f)) return false;
        float hs = MathF.Sqrt(v.x * v.x + v.z * v.z);
        var h = new Vector3(v.x / hs, 0f, v.z / hs);
        float elong = Math.Clamp(hs / Math.Max(MathF.Abs(v.y), 0.35f), 1f, 3.5f);
        // the jet's drops are much alike: a little variation only
        float s = 0.35f * vary;
        float total = ml * Math.Clamp(MathF.Exp(Gauss() * s - 0.5f * s * s), 0.4f, 2f);
        float s0 = Math.Clamp((Settings.SplatRadius.Value + Settings.SplatRadiusPerSqrtMl.Value * MathF.Sqrt(total)) * 0.55f, cell * 0.55f, 0.03f);
        float body = total * (elong > 1.3f ? 0.62f : 0.8f);
        Route(p, body, froth, s0);
        float used = body;
        if (elong > 1.3f)
        {
            // drawn out: a second, smaller blot ahead of the first, overlapping it
            float m2 = total * 0.2f;
            Route(p + h * (s0 * (elong - 1f) * 0.9f), m2, froth, s0 * 0.85f);
            used += m2;
        }
        // the tail: a thin streak off the far end, longer the flatter it came in
        float tailMl = total * 0.08f;
        var t0 = p + h * (s0 * (0.6f + 0.9f * (elong - 1f)) + s0);
        var t1 = t0 + h * (s0 * (1.2f + 1.1f * elong) * (0.7f + 0.6f * (float)rng.NextDouble()));
        SmearLine(t0, t1, tailMl, s0 * 0.32f);
        used += tailMl;
        // a fleck thrown on ahead of it, sometimes two
        int flecks = rng.NextDouble() < 0.55 ? 1 : (rng.NextDouble() < 0.4 ? 2 : 0);
        for (int i = 0; i < flecks; i++)
        {
            float m = total * 0.04f;
            var side = new Vector3(-h.z, 0f, h.x) * (s0 * Gauss() * 0.4f);
            Route(t1 + h * (s0 * (1.0f + 2.0f * (float)rng.NextDouble())) + side, m, froth, s0 * 0.4f);
            used += m;
        }
        // (126) a drop that hits hard breaks up along its leading edge: a few short spines out of the front of the mark, pointing
        // the way it went (how the direction of real spatter is read). Not a spurt's: the jet's drops land soft, one on another
        float speed = v.magnitude;
        if (!spurt && speed > 3f && total > 0.004f)
        {
            int spines = 1 + (int)(Math.Min(speed - 3f, 4f) * 0.6f * (float)rng.NextDouble()) + (rng.NextDouble() < 0.4 ? 1 : 0);
            float each = total * 0.05f;
            var side = new Vector3(-h.z, 0f, h.x);
            var front = p + h * (s0 * (0.5f + 0.9f * (elong - 1f)) + s0 * 0.8f);
            for (int i = 0; i < spines; i++)
            {
                float a = Gauss() * 0.55f;
                var d = h * MathF.Cos(a) + side * MathF.Sin(a);
                float len = s0 * (0.5f + 0.6f * Math.Min(speed - 3f, 4f) * 0.25f) * (0.6f + 0.8f * (float)rng.NextDouble());
                var q = front + side * (s0 * 0.45f * MathF.Sin(a));
                SmearLine(q, q + d * len, each, s0 * 0.22f);
                used += each;
            }
            dropMarkSpinesSinceLog++;
        }
        if (total > used) Route(p, total - used, froth, s0);
        dropMarksSinceLog++;
        if (spurt) dropMarksSpurtSinceLog++;
        return true;
    }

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
    private int bakesWaiting;                                  // patches with blood waiting for their scan (last BakeStep)
    private void Route(Vector3 p, float ml, float froth = 0f, float sigma = 0f)
    {
        if (!Settings.BloodOn) return;
        if (PortalTake(p, ml)) return;                         // onto an open portal: it goes through (FlowCore.Portals.cs)
        if (snTracksOn) MeltIn(p, ml);                         // (178) warm blood sinks into the snow (FlowCore.Snow.Tracks.cs)
        // (157) a single fine drop far from everything doesn't get a patch of its own while a pile of them waits to be scanned
        if (ml < 0.35f && bakesWaiting > 30 && FindTile(p) == null) { specksSkipped++; return; }
        var t = FindOrMakeTile(ref p);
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

        // (a tile made ahead of time, 15 cm before blood gets to its edge, only while there are spare ones)
        float reach = 3f * sigma, spawnReach = reach + (free.Count > 0 ? 0.15f : 0f);
        float lx = t.LocalU(p), lz = t.LocalV(p);
        float[] dist = { lx, S - lx, lz, S - lz };
        for (int d = 0; d < 4; d++)
        {
            if (dist[d] > spawnReach) continue;
            var nb = SpawnNeighbour(t, d);
            if (nb != null) nb.LastUsed = t.LastWet;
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
        splatB.Add(new Vector4(t.Index + LevelOf(t, p), PackFrothOx(froth), ex, ez));
        if (froth > 0.01f) frothActive = t.Frothy = true;
    }

    // How high a splat lies, as the fraction of its tile number (0 = anywhere, walls): the sim lays it on
    // cells about that high only. A streak or a pool's rim over the edge of a step landed on the step below (0.6.4).
    private float LevelOf(Tile t, Vector3 p)
    {
        if (t.IsWall) return 0f;
        float y = p.y, b = BedAt(t, p);
        if (b > Void + 1f && b < Wall - 1f && MathF.Abs(b - y) < 0.1f && t.LocalU(p) >= 0f && t.LocalU(p) < S && t.LocalV(p) >= 0f && t.LocalV(p) < S) y = b;
        float k = (y - t.BaseY) / 2.1f + 0.5f;
        return k > 0.01f && k < 0.99f ? k : 0f;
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
        if (!Settings.BloodOn) return;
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
        var on = CarrierAt(a);
        for (int ix = x0; ix <= x1; ix++)
            for (int iz = z0; iz <= z1; iz++)
            {
                var t = FindNear(ix, iz, a.y, 0.6f, on);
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
        if (bakeQueue.Count == 0 && refineQueue.Count == 0 && refining == null) return;
        RefreshPlayerRoots();
        looseKnown.Clear(); looseKnownOn.Clear();
        if (bakeQueue.Count > bakeWaitMax) bakeWaitMax = bakeQueue.Count;
        bakeWatch.Restart();
        int budget = Math.Max(R, Settings.BakeRaysPerFrame.Value);
        // only tiles made ahead (no blood waiting on any): a third of the time (0.6.1)
        bool waiting = false;
        int wait = 0;
        for (int i = 0; i < bakeQueue.Count; i++) if (bakeQueue[i].Pending.Count > 0) wait++;
        bakesWaiting = wait;
        waiting = wait > 0;
        // (half of it while frames are slow anyway; 157: but not with a pile of them waiting: 240 patches at half speed took a minute, and all
        // blood falling meanwhile was refused: "it seems to instantly cap out the blood limit")
        bakeMsNow = wait > 12 ? BakeMsPerFrame * (Slow ? wait > 40 ? 0.9 : 0.6 : 1.2) : waiting ? (frameSmooth > 0.014f ? BakeMsPerFrame * 0.5 : BakeMsPerFrame) : BakeMsPerFrame / 3.0;
        if (bakeQueue.Count == 0) { if (frameSmooth < 0.022f || (Time.frameCount & 1) == 0) RefineStep(); return; }
        while (budget > 0 && bakeQueue.Count > 0 && bedOps.Count < MaxBedOps
               && bakeWatch.Elapsed.TotalMilliseconds < bakeMsNow)
        {
            // tiles that blood is waiting on go first; ones made ahead (next to a splat) after
            int pick = 0;
            for (int i = 0; i < bakeQueue.Count; i++)
                if (bakeQueue[i].Pending.Count > 0) { pick = i; break; }
            var t = bakeQueue[pick];
            if (t.BakeRow == 0) { t.Rough = wait > 24 ? 4 : wait > 6 ? 2 : 1; if (t.Rough > 1) roughSinceLog++; }
            if (!BakeTile(t, ref budget)) break;
            bakeQueue.RemoveAt(pick);
            if (t.IsWall && !FinishWallScan(t)) continue;       // no wall there to hold blood
            FinishBake(t);
            if (t.Rough > 1) refineQueue.Add(t);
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
                        float wx = t.X0 + (x + 0.5f) * cell, gr = SoakGroove(wx, wz, drawn, cell * 0.56f);   // (129) grout / plank seams: channels
                        t.Off[z * R + x] = drawn - gr * 0.5f;
                        t.Bed[z * R + x] = drawn - gr + Relief(wx, wz);   // as ScanCell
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
        // (157) with nothing as high as the rays start anywhere on the block, no cell needs that looked at by itself (half the questions)
        queries++;
        bool clear = !BoxBlocked(new Vector3(cxw, t.BaseY + BakeUp, czw), new Vector3(hx, cell * 0.3f, hz));
        int st = Math.Max(1, t.Rough);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (IsLatticeCell(x) && IsLatticeCell(z)) continue;
                int rx = (x - x0) % st, rz = (z - z0) % st;
                if (rx == 0 && rz == 0) { queries += ScanCell(t, x, z, clear); continue; }
                int from = (z - rz) * R + x - rx, to = z * R + x;
                t.Bed[to] = t.Bed[from]; t.Off[to] = t.Off[from];
            }
        bakeBlocksScanned++;
        return queries;
    }

    private bool BoxBlocked(Vector3 center, Vector3 half) => BoxBlocked(center, half, NoRotation());

    private bool BoxBlocked(Vector3 center, Vector3 half, Quaternion rot)
    {
        if (boxBroken) return true;
        try { return Rays.Box(center, half, rot, bakeMask); }
        catch (Exception e)
        {
            boxBroken = true;                                          // scan every cell, as before
            Plugin.L.LogWarning($"Sanguine: box test unavailable, floors are scanned cell by cell: {e.Message}");
            return true;
        }
    }

    // One floor cell; returns the physics queries it took.
    private int ScanCell(Tile t, int x, int z, bool clear = false)
    {
        var o = new Vector3(t.X0 + (x + 0.5f) * cell, t.BaseY + BakeUp, t.Z0 + (z + 0.5f) * cell);
        float v = Void, drawn = Void;
        int queries = clear ? 0 : 1;
        if (!clear && Rays.Sphere(o, cell * 0.3f, bakeMask) && !OnlyPlaten(o, cell * 0.3f, t.Carry)) v = drawn = Wall;
        else
        {
            // Look down for the floor, passing through loose objects (weapons, bodies, props):
            // they move, and a floor scanned on top of them would leave blood hanging in the air.
            float bottom = t.BaseY - BakeDown;
            for (int k = 0; k < 6 && o.y > bottom; k++)
            {
                queries++;
                if (!Rays.Cast(o, new Vector3(0f, -1f, 0f), out RaycastHit hit, o.y - bottom, bakeMask)) break;
                float hy = ((Vector3)hit.m_Point).y;
                if (!LooseHit(hit, t.Carry))
                {
                    drawn = hy;                      // where the floor really is: pools are drawn on it
                    float gr = SoakGroove(o.x, o.z, drawn, cell * 0.56f);   // (129) the test map's grout and plank seams: channels blood runs along
                    v = drawn - gr + Relief(o.x, o.z);        // the sim also feels the tiny unevenness
                    drawn -= gr * 0.5f;                       // (drawn half as deep: a pool over it stays level, as FLOOR_FLAT draws depth half)
                    break;
                }
                o.y = hy - 0.002f;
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
    private static bool scanning; private static Carrier scanOn;      // (162) a patch's scan is asking (LooseHit), and whose

    private static bool IsLoose(RaycastHit hit)
    {
        if (looseCheckBroken) return false;
        try
        {
            var col = hit.collider;
            if (carcassCols.Count > 0 && col != null && carcassCols.Contains(col.Pointer)) { carcassScansSL++; return true; }   // (140) a hanging carcass: it swings and goes round
            if (carrierOf.Count > 0 && CarrierOf(col) is { } cr) return scanning && cr != scanOn;      // (162) the lift's car and doors: only their own patches are scanned on them
            if (scanning && scanOn != null) return true;
            if (IsSiteLoose(col)) return true;                  // (148) the building site's bars, hanging load, mixer drum, wet concrete
            if (IsFactoryLoose(col)) return true;               // (146) the steel works' belt, rollers, shafts, fan, molten metal
            var rb = col?.attachedRigidbody;
            if (rb != null && IsPlaten(rb)) { platenScansSinceLog++; return true; }   // (113) a press's plate: never a floor or ceiling for blood, it goes up again
            if (rb != null && !rb.isKinematic) return true;
            // (124) the player (his capsule, his own body's parts) moves too: never a floor for blood
            if (playerRootPtr == IntPtr.Zero && playerBodyRootPtr == IntPtr.Zero) return false;
            IntPtr root = hit.collider.transform.root.Pointer;
            return root != IntPtr.Zero && (root == playerRootPtr || root == playerBodyRootPtr);
        }
        catch (Exception e)
        {
            // If this build strips what that needs, scan as before rather than stopping the mod.
            looseCheckBroken = true;
            Plugin.L.LogWarning($"Sanguine: can't tell loose objects apart in this build; floor scans include them. {e.Message}");
            return false;
        }
    }

    // keptBed: it comes back from the settled store, which still has its surface (RunSettledRestores
    // copies it on the GPU; scanning it anew or sending it up again isn't needed)
    private void FinishBake(Tile t, bool keptBed = false)
    {
        if (!keptBed) UploadBed(t);
        t.Ready = true;
        t.StirredAt = Time.time;
        showStale = true;
        MeasureTile(t);
        ShowTile(t);
        simMeshDirty = nbrDirty = true;
        foreach (var d in t.Pending) Splat(t, OntoBed(t, d.P), d.Ml, d.Froth, d.Sigma);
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

    private void UploadBed(Tile t)
    {
        LeaveFloors(t);
        // r = surface height (or blocked / drop-off), g = walls: how far the surface stands out from the plane
        stagingData ??= new float[R * R * 4];
        float down = t.Carry != null && !t.IsWall ? t.Carry.Moved.y : 0f;
        for (int i = 0; i < R * R; i++)
        {
            // (162: on what moves: as it stood when it was made)
            stagingData[i * 4] = MathF.Abs(t.Bed[i]) < 500f ? t.Bed[i] - down : t.Bed[i];
            stagingData[i * 4 + 1] = t.Off == null ? 0f : MathF.Abs(t.Off[i]) < 500f ? t.Off[i] - down : t.Off[i];
        }
        // each tile finishing this frame gets its own staging texture (copied into bedRT by RunPasses)
        Texture2D tex;
        if (bedOps.Count < stagingPool.Count) tex = stagingPool[bedOps.Count];
        else { tex = MakeTex(R, R, TextureFormat.RGBAFloat); stagingPool.Add(tex); }
        UploadRaw(tex, stagingData);
        bedOps.Add((t, tex));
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
        try { if (visGo != null) visGo.layer = best; } catch { }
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
        view.Move = t.Carry != null ? t.Carry.Moved : default;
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
        ResetSeen(view.Vis, view.Renderer);
        return view;
    }

    // ---- mesh detail by distance ----

    private float standThick = 0.005f, standRound = 0.0003f;   // the drawn thickness (as _CFDepth), for UseStats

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

    private void TileBlock(TileView v)
    {
        // (only these in the block: they are the instanced ones, anything else in it breaks the batch up)
        mpb.Clear();
        mpb.SetVector(Id("_TileRect"), v.Rect);
        mpb.SetVector(Id("_TileInfo"), v.Info);
        mpb.SetVector(Id("_TileMove"), new Vector4(v.Move.x, v.Move.y, v.Move.z, 0f));
        v.Renderer.SetPropertyBlock(mpb);
    }

    private void SetLod(TileView v, int lod)
    {
        if (lod == v.Lod) return;
        v.Lod = lod;
        v.Filter.sharedMesh = lodMesh[lod];
        v.Info.z = lodStep[lod];
        TileBlock(v);
        bool stored = v.SettledSlot >= 0;                      // drawn from the settled store
        bool wall = v.Info.x > 0.5f && lod <= 2 && (stored          // (far off, or while a lot is drawn: its outline hard, +1.4 ms for a wall full of blood otherwise)
             ? settledSoft : surfSoft) != null;
        if (stored != v.Stored || wall != v.Twice)
        {
            v.Stored = stored; v.Twice = wall;
            var m = stored ? settledMat : surfMat;
            // (one mesh part, two materials: drawn once with each)
            v.Renderer.sharedMaterials = wall ? new[] { m, stored ? settledSoft : surfSoft } : new[] { m };
        }
    }

    // =====================================================================
    //  Simulation
    // =====================================================================

    private Vector4 TileRect(int idx) => new(idx % T * R * invA, idx / T * R * invA, R * invA, R * invA);

    // (121) colour by thickness on floors (the same numbers in TempBench.LookGlobals)
    private const float AbsorbPerMm = 2.5f, AbsorbTintMm = 0.012f, AbsorbMost = 0.7f;   // (123: were 1.0 / 0.85: bright rims, neon on light floors)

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
        RebuildGhostGroups();
        UpdateSeen();
        UpdateLods();                                         // (after it: a patch just seen again gets its detail this frame)

        Shader.SetGlobalTexture(Id("_CFStateTex"), sCur);
        Shader.SetGlobalTexture(Id("_CFBedTex"), bedRT);
        Shader.SetGlobalTexture(Id("_CFShowTex"), showRT);
        // drawn thickness follows Thickness (jelly stands tall) and Pool height
        float jelly = Settings.Jelly;
        float thick = Math.Max(0f, Settings.PoolThickness.Value) * Math.Max(0f, Settings.DepthExaggeration.Value) * Settings.LookThickScale();
        Shader.SetGlobalVector(Id("_CFDepth"), new Vector4(thick, Math.Max(1e-5f, Settings.PoolRoundness.Value * (1f - 0.3f * jelly)), 0, 0));
        standThick = thick;
        standRound = Math.Max(1e-5f, Settings.PoolRoundness.Value * (1f - 0.3f * jelly));
        Shader.SetGlobalFloat(Id("_CFCell"), cell);
        Shader.SetGlobalVector(Id("_CFLook"), new Vector4(600f, 0.0002f, 0.0004f, Math.Max(0f, Settings.DepthExaggeration.Value)));
        // w = opacity (CARL Blood Colors' "stain and droplet opacity" slider; 1 = solid)
        Shader.SetGlobalVector(Id("_CFTint"), new Vector4(Math.Clamp(Settings.Brightness.Value, 0f, 4f),
            Math.Clamp(Settings.Shine.Value, 0f, 1f), Math.Clamp(Settings.Variation.Value, 0f, 2f), ColorModLink.Opacity()));
        var bloodColor = Settings.BloodColorForShader();
        if (ColorModLink.TryGetColor(bloodColor, out var picked)) bloodColor = picked;   // CARL Blood Colors
        bloodColNow = bloodColor;
        Shader.SetGlobalVector(Id("_CFColor"), bloodColor);
        // (121) floors coloured by how deep the blood is (CarlFlowSurface: x = on, y = light soaked up per mm whatever its colour,
        // z = mm in which the colours the blood lacks are soaked up, w = the most of the floor that ever shows through)
        Shader.SetGlobalVector(Id("_CFAbsorb"), new Vector4(Math.Clamp(Settings.ThicknessColour.Value, 0f, 1f), AbsorbPerMm, AbsorbTintMm, AbsorbMost));
        // (126) dried stains darker along their edges (x), clots in big pools (y)
        Shader.SetGlobalVector(Id("_CFReal"), new Vector4(Math.Clamp(Settings.DryingRings.Value, 0f, 2f), Math.Clamp(Settings.PoolClots.Value, 0f, 2f), 0f, 0f));
        float refl = Math.Clamp(Settings.Reflections.Value, 0f, 1f);
        bool depthTex = DepthTextureFor(!lagNoDepth && ((refl > 0f && !leanDepth && WetPoolInView()) || (!leanDepth && WoundPoolInView())));
        reflFade = depthTex ? Math.Min(1f, reflFade + Time.unscaledDeltaTime * 2f) : 0f;   // (they fade in: coming round a corner they popped up)
        Shader.SetGlobalVector(Id("_CFReflect"), new Vector4(refl * reflFade, depthTex ? 1f : 0f, 0, 0));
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
            Il2CppReferenceArray<Object> all = null;
            if (!findByTypeBroken)
            {
                try { all = Object.FindObjectsByType(Il2CppType.Of<Camera>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None); }
                catch { findByTypeBroken = true; }
            }
            if (all == null || all.Length == 0) all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Camera>());   // (a hidden one: the slow way)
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
    private float reflFade;
    private readonly HashSet<IntPtr> depthAddedTo = new();

    private const float MirrorNear = 8f, MirrorDepth = 2.5e-4f;

    private bool WetPoolInView()
    {
        if (Time.unscaledTime - wetSeenAt < 3f) return true;          // keep it a while: no flicker
        bool known = CameraPos(out Vector3 eye);
        foreach (var t in slots)
        {
            if (t?.View == null || !t.Ready) continue;
            // only for a real pool near enough to see what is mirrored in it: it costs a second drawing of the whole
            // level, and films, smears and far pools get the room's reflection anyway (0.6.4: any damp patch did it)
            if (t.IsWall || t.MaxDepth < MirrorDepth) continue;
            if (known)
            {
                float dx = t.X0 + S * 0.5f - eye.x, dy = t.BaseY - eye.y, dz = t.Z0 + S * 0.5f - eye.z;
                if (dx * dx + dy * dy + dz * dz > MirrorNear * MirrorNear) continue;
            }
            bool seen;
            if (visWorking) seen = SeenLately(t.View.Vis);           // really on screen, not just behind a wall in that direction
            else try { seen = t.View.Renderer.isVisible; }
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
        Shader.SetGlobalVector(Id("_CFStatsSize"), new Vector4(StatsPerTile * T, T, 0, 0));
        // clot skin starts forming an eighth of the way to a full clot (~30 s at the default 240)
        // and covers fully about 40 s later
        float skinK = Math.Clamp(Settings.ClotSkin.Value, 0f, 2f);
        skinOn = skinK > 0f;
        Shader.SetGlobalVector(Id("_CFSkinP"), new Vector4(clot * 0.12f, clot * 0.17f, skinK, 0));
        // serum ring round old pools: from a full clot, fully out at 2.5 clots
        Shader.SetGlobalVector(Id("_CFSerum"), new Vector4(Math.Clamp(Settings.SerumSeparation.Value, 0f, 2f), clot, clot * 1.5f, 0));

        // new tiles: wipe their region, then copy in the scanned floor
        foreach (int idx in clearOps)
        {
            foreach (var rt in new[] { sCur, sNext, fCur, fNext, showRT, wCur, wNext, frCur, frNext, drCur, drNext, skCur, skNext, traceRT })
                DrawPass(rt, 3, idx);
            foreach (var rt in WaterTextures()) DrawPass(rt, 3, idx);
            MapChanged(TileRect(idx));                      // (the slot's old tile is still in the maps)
        }
        clearOps.Clear();
        UpdateWaterSet(Time.time);                            // rinse water (FlowCore.Rinse.cs): which patches it is on
        bool water = waterOn && waterRects.Count > 0;
        Shader.SetGlobalVector(Id("_CFWater"), water ? WaterFlow(step) : Vector4.zero);
        Shader.SetGlobalVector(Id("_CFWaterDry"), WaterDrying(step));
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
        int pushing = UploadPushers();
        Shader.SetGlobalFloat(Id("_CFPushCount"), pushing);
        UpdateDoze(pushing > 0);                              // only where something goes on (FlowCore.Doze.cs)

        int steps = 0, maxSteps = StepCap();
        bool anyTiles = simRects.Count > 0;
        if (!anyTiles) acc = Math.Min(acc, step);             // (all asleep: no backlog for when one wakes)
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
            if (water)
            {
                // rinse water: flows over floor and blood, takes up the blood under it (HEIGHT below
                // takes the same amount off the blood)
                Shader.SetGlobalTexture(Id("_CFWaterState"), waCur);
                Shader.SetGlobalTexture(Id("_CFWaterFlux"), waFluxCur);
                DrawQuads(waFluxNext, PassWaterFlux, FullRect, waterRects);
                Shader.SetGlobalTexture(Id("_CFWaterFlux"), waFluxNext);
                DrawQuads(waNext, PassWaterHeight, FullRect, waterRects);
            }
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
            if (water)
            {
                Shader.SetGlobalTexture(Id("_CFWaterOld"), waCur);
                Shader.SetGlobalTexture(Id("_CFWaterState"), waNext);
                (waCur, waNext) = (waNext, waCur);
                (waFluxCur, waFluxNext) = (waFluxNext, waFluxCur);
            }
            if (ripples || water)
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

            // (128) floors that soak blood: liquid soaks in, what they hold wicks on (FlowCore.Soak.cs, sim pass 21 SOAK); its result goes straight into sCur
            if (soakZones.Count > 0 && SoakK > 0f)
            {
                Shader.SetGlobalTexture(Id("_CFState"), sNext);
                DrawQuads(sCur, PassWick, FullRect, simRects);
            }
            else (sCur, sNext) = (sNext, sCur);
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

        // smoothed depth and residue for drawing (pool outlines and the rounded rim): as they were if
        // nothing has changed since (no step this frame)
        if (anyTiles && (steps > 0 || showStale))
        {
            showStale = false;
            Shader.SetGlobalTexture(Id("_CFState"), sCur);
            if (water) Shader.SetGlobalTexture(Id("_CFWaterState"), waCur);
            DrawQuads(showRT, 5, FullRect, simRects);
            if (steps > 0) DrawQuads(traceRT, PassTrace, FullRect, simRects);   // luminol's memory of every stain
            if (water && steps > 0)
            {
                Shader.SetGlobalTexture(Id("_CFState"), waCur);                 // the water as drawn: the same smoothing
                DrawQuads(waShow, 5, FullRect, waterRects);
            }
        }
        if (waShow != null) Shader.SetGlobalTexture(Id("_CFWaterShow"), waShow);
        Shader.SetGlobalTexture(Id("_CFTraceTex"), traceRT);
        Shader.SetGlobalTexture(Id("_CFShowTex"), showRT);
        Shader.SetGlobalTexture(Id("_CFWaveTex"), wCur);
        Shader.SetGlobalTexture(Id("_CFFrothTex"), frCur);
        Shader.SetGlobalTexture(Id("_CFSkinTex"), skCur);
        Shader.SetGlobalVector(Id("_CFFrothLook"), new Vector4(frothActive ? Math.Clamp(Settings.Blood(Settings.LungFroth), 0f, 2f) : 0f,
                                                                       oxActive ? OxStrength : 0f, 0, 0));
        Shader.SetGlobalFloat(Id("_CFOx"), OxStrength);

        // coarse wetness map for the CPU (splashes only in pools; smears pick up blood); not
        // drawn again while the last one is still on its way back
        if ((anyTiles || coverRects.Count > 0) && !coverPending && (coverTimer += Time.unscaledDeltaTime) > CoverInterval(Time.time))
        {
            coverTimer = 0;
            Shader.SetGlobalTexture(Id("_CFState"), sCur);
            Shader.SetGlobalTexture(Id("_CFDrain"), drCur);
            Shader.SetGlobalVector(Id("_CFCoverSize"), new Vector4(T * CoverBlocks, CoverBlocks, 0, 0));
            DrawQuads(coverRT, PassCover, FullRect, MapRects(coverRects));
            RequestCoverage();
        }

        if ((anyTiles || statRects.Count > 0) && !statsPending && (statsTimer += Time.unscaledDeltaTime) > 0.5f)
        {
            statsTimer = 0;
            Shader.SetGlobalTexture(Id("_CFState"), sCur);
            Shader.SetGlobalTexture(Id("_CFFlux"), fCur);
            Shader.SetGlobalTexture(Id("_CFWave"), wCur);
            DrawQuads(statsRT, 4, FullRect, MapRects(statRects));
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
        float carryK = Math.Max(0f, Settings.Blood(Settings.SmearCarry));
        float frothK = frothBroken ? 0f : Math.Max(0f, Settings.Blood(Settings.LungFroth));
        bool splashes = Settings.Blood(Settings.Splashes);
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
                if (t == null || !t.Ready || t.IsWall || (now - t.LastWet > 120f && !t.Heated)) continue;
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
                        kind = pl ? (byte)2 : carrierOf.ContainsKey(key) ? (byte)0 : col.attachedRigidbody != null ? (byte)1 : (byte)0;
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
                    // (162) in the lift: only its own patches' business, and how it moves over its floor
                    var on = carriers.Count > 0 ? CarrierAt(c) : null;
                    if (on != t.Carry) { seenCols.Remove(key); continue; }
                    if (on != null) c = c - on.Moved;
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

                    if (on != null) c = c + on.Moved;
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
                    if (speed > 0.25f && wetHere > 0.0001f) shovedWetAt = now;
                    if (strength > 0f && speed > 0.3f && wetHere > 0.0002f) SweepOver(tile, cp, vel, speed, radius, wetHere, fy, dtc);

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
                        // (95: taken out of the pool, TakeUp: before, it was picked up and the pool kept it too)
                        if (wetHere > 0.0002f && cs.Ml < cap)
                            cs.Ml += TakeUp(tile, cp, Math.Min(cap - cs.Ml, (0.4f + speed) * 1.8f * carryK * dtc * (isPlayer ? 2f : 1f)), radius);
                        float moved = (here - before).magnitude;
                        // (130) owner: walking through burnt blood drew red lines through it. Over charred crust what is carried rubs off on it
                        // (the crust is trodden into soot by the sim), it isn't laid as fresh red streaks
                        if (moved > 0.002f && cs.Ml > 0.005f && CharAt(tile, cp) > 0.3f)
                        {
                            float rub = cs.Ml * (1f - MathF.Exp(-moved / 0.2f));
                            cs.Ml -= rub; charRubbed++; charRubbedMl += rub;
                        }
                        else if (speed > 0.12f && moved > 0.002f && cs.Ml > 0.005f)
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
    // A CARL shot within a second of being spawned wasn't on the list yet: his first wounds were taken for ones he came with
    // (owner: the game's own gore on the first shot). A wound on one not listed has him listed at once (GameHooks).
    private static readonly HashSet<IntPtr> listedBodies = new();
    private static bool relistSoon;
    internal static void NoteBodyWounded(IntPtr body)
    {
        if (body != IntPtr.Zero && !listedBodies.Contains(body)) relistSoon = true;
    }
    private int frothDropsSinceLog;

    // every body in the scene, listed once a second (froth and cavities use it)
    private bool bodiesBroken, findByTypeBroken;
    private void ListBodies(float now)
    {
        if (bodiesBroken || (now - bodiesListedAt < 1f && !(relistSoon && now - bodiesListedAt >= 0.2f))) return;
        bodiesListedAt = now;
        relistSoon = false;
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
            CheckNumbers();                                   // (149) numbers of earlier bodies given out again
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
        if (frothSources.Count == 0 || Settings.Blood(Settings.LungFroth) <= 0f) return 0f;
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
        var other = FindNear(Cell(p.x), Cell(p.z), guess.BaseY, 0.9f, guess.Carry);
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
        if (guts.Count > 0) foreach (var q in blasts) organBlasts.Add(q);
        if (bowels.Count > 0) foreach (var q in blasts) bowelBlasts.Add(q);
        if (Settings.Blood(Settings.Splashes))
        {
            // (0.6.3) how hard: the player's gun's muzzle energy per round (per pellet for shotguns),
            // 9 mm (~500 J) about as before; NPC shots are taken as the player's gun too
            float k = hits.Count > 0 ? BulletSplashK() : 0f;
            foreach (var p in hits)
            {
                var t = FindNear(Cell(p.x), Cell(p.z), p.y, 0.3f, CarrierAt(p));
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
                    var t = FindNear(Cell(p.x), Cell(p.z), p.y, 0.6f, CarrierAt(p));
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
            var w = GunInHand();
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

    // (107) the player's gun's muzzle energy for one pellet (J); 0 = no gun known
    private float GunPerShot()
    {
        try
        {
            var w = GunInHand();
            if (w == null) return 0f;
            float e = w.MuzzleEnergy;
            return e > 0f && !float.IsNaN(e) ? e / Math.Max(1, w.Pellets) : 0f;
        }
        catch { return 0f; }
    }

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

    private float[] nbrData, tileData;

    private void UploadNeighbours()
    {
        nbrDirty = false;
        nbrData ??= new float[T * T * 4];
        tileData ??= new float[T * T * 4];
        for (int i = 0; i < T * T; i++)
        {
            var t = slots[i];
            bool on = t != null && t.Ready;
            int o = i * 4;
            for (int d = 0; d < 4; d++) nbrData[o + d] = on ? NbIndex(t, d) : -1f;
            tileData[o] = t != null ? t.X0 : 0f;
            tileData[o + 1] = t != null ? t.Z0 : 0f;
            tileData[o + 2] = t == null ? 0f : t.Carry != null && !t.IsWall ? t.BaseY - t.Carry.Moved.y : t.BaseY;
            tileData[o + 3] = t == null ? 0f : t.IsCeiling ? 2f : t.IsWall ? 1f : 0f;
        }
        UploadRaw(nbrTex, nbrData);
        UploadRaw(tileTex, tileData);
    }

    private static float NbIndex(Tile t, int d) => t.Nb[d] != null && t.Nb[d].Ready ? t.Nb[d].Index + (t.Nb[d].Asleep ? 0.25f : 0f) : -1f;

    private readonly List<(int x0, int x1, int rect)> simRuns = new();

    private void RebuildSimMesh()
    {
        simMeshDirty = false;
        MergeTiles(simRects, false);
    }

    // Tiles side by side in the atlas go as one rectangle (a full atlas: one, not 256): every
    // corner of every quad of every pass is a call into the engine, ~1 ms a frame at 256 tiles.
    // wetOnly: only the ones with rinse water on or beside them.
    private void MergeTiles(List<Vector4> rects, bool wetOnly)
    {
        rects.Clear();
        simRuns.Clear();
        float w = R * invA;
        int above = 0;                                          // where the last row's runs start in simRuns
        for (int z = 0; z < T; z++)
        {
            int rowFrom = simRuns.Count;
            for (int x = 0; x < T; x++)
            {
                if (!Goes(slots[z * T + x])) continue;
                int x0 = x;
                while (x + 1 < T && Goes(slots[z * T + x + 1])) x++;
                int rect = -1;
                for (int k = above; k < rowFrom && rect < 0; k++)
                    if (simRuns[k].x0 == x0 && simRuns[k].x1 == x) rect = simRuns[k].rect;
                if (rect < 0) { rect = rects.Count; rects.Add(new Vector4(x0 * w, z * w, (x - x0 + 1) * w, w)); }
                else { var r = rects[rect]; r.w += w; rects[rect] = r; }
                simRuns.Add((x0, x, rect));
            }
            above = rowFrom;
        }
        bool Goes(Tile t) => t != null && t.Ready && (wetOnly ? t.Wet : !t.Asleep);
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
                if (statsReqEpoch == readEpoch && TakeData(statsReq, ref statsRaw, StatsPerTile * T * T * 4))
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
        charCell ??= new float[n];
        for (int y = 0; y < size; y++)
        {
            int src = (flip ? size - 1 - y : y) * size * 4, dst = y * size;
            for (int x = 0; x < size; x++, src += 4)
            {
                coverage[dst + x] = raw[src];                   // deepest liquid
                drainNow[dst + x] = raw[src + 1];               // all blood that has drained off an edge here
                drainCell[dst + x] = raw[src + 2];              // the cell most of it drained into
                float da = raw[src + 3];
                deepCell[dst + x] = MathF.Floor(da);            // the cell where it is deepest
                charCell[dst + x] = (da - MathF.Floor(da)) / 0.9f;   // (130) how much of the block is charred crust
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
                if (charCell != null) charCell[i] = 0f;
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

    // (130) how much of the block under a point is charred crust (0..1), from the last wetness map
    private float[] charCell;
    private static int charRubbed;
    private static float charRubbedMl;
    private float CharAt(Tile t, Vector3 p)
    {
        if (charCell == null || t == null) return 0f;
        int size = T * CoverBlocks;
        int bx = Math.Clamp((int)MathF.Floor((p.x - t.X0) / S * CoverBlocks), 0, CoverBlocks - 1);
        int bz = Math.Clamp((int)MathF.Floor((p.z - t.Z0) / S * CoverBlocks), 0, CoverBlocks - 1);
        int i = ((t.Index / T) * CoverBlocks + bz) * size + (t.Index % T) * CoverBlocks + bx;
        return i >= 0 && i < charCell.Length ? charCell[i] : 0f;
    }

    private void ReadStatsNow()
    {
        int w = StatsPerTile * T;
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

    // Per tile, three pixels: deepest liquid along its L R D U edges (spreads onto new tiles); (deepest
    // rinse water, deepest liquid, most stain, deepest drawn); (blood changing place, highest ripple).
    private void UseStats(float[] raw, int askedFrame, bool flip)
    {
        int w = StatsPerTile * T;
        float now = Time.time, edge = Settings.SpawnEdgeDepth.Value;
        int spawned = 0, waitingBefore = edgeSpawnsWaiting;
        for (int i = 0; i < slots.Length; i++)
        {
            var t = slots[i];
            if (t == null || !t.Ready || t.BornFrame >= askedFrame) continue;   // the slot's old tile
            int tx = i % T, tz = i / T;
            int row = (flip ? T - 1 - tz : tz) * w;
            int e = (row + 3 * tx) * 4, m = e + 4;
            float deepest = raw[m + 1];
            if (!t.Asleep) { t.StatAt = now; t.Moves = raw[m + 4]; t.Ripple = raw[m + 5]; }
            if (waterOn && raw[m] > 2e-6f) t.WaterAt = now;
            if (deepest > 1e-5f || (waterOn && raw[m] > 1e-5f)) t.LastWet = now;
            t.MaxDepth = deepest;
            t.MaxStain = raw[m + 2];
            // how high its blood stands as drawn (Disp in the surface shader; hanging drops on a ceiling bulge)
            float shown = raw[m + 3];
            float stands = t.Frothy || (t.IsCeiling && shown > 0.0003f) ? 1f
                : standThick * (t.IsWall ? 0.6f : 1f) * (1f - MathF.Exp(-Math.Max(0f, shown - 1e-5f) * 2.6f / standRound));
            t.Thin = stands < (t.Thin ? 0.0012f : 0.0008f);
            maxDepthSeen = Math.Max(maxDepthSeen, deepest);
            maxShownSeen = Math.Max(maxShownSeen, raw[m + 3]);
            float edgeNeed = t.IsWall ? edge * 0.3f : edge;
            t.EdgeWet = 0;
            for (int d = 0; d < 4; d++) if (raw[e + d] > edgeNeed) t.EdgeWet |= 1 << d;
            if (spawned >= 8 || t.EdgeWet == 0 || Time.deltaTime <= 0f) continue;   // (paused: nothing flows)
            bool old = now - Math.Max(t.LastFed, t.RinsedAt) > 5f;
            if (old && edgeSpawnsWaiting > waitingBefore) continue;   // no spare tile for old blood this time
            // (0.6.3) walls from a third of it: films there are thin (held by WallStick), and one
            // reaching the edge waited, cut off straight, until 0.2 mm had backed up against it
            float need = t.IsWall ? edge * 0.3f : edge;
            for (int d = 0; d < 4 && spawned < 8; d++)
            {
                if (raw[e + d] > need && t.Nb[d] == null)
                {
                    edgeSpawnOnly = old;
                    try { if (SpawnNeighbour(t, d) != null) spawned++; }
                    finally { edgeSpawnOnly = false; }
                }
            }
        }
    }

    // for the debug line
    private string PerfStatus()
    {
        string reads = asyncRead ? (readOrientKnown ? "async" : "async (checking)") : "ReadPixels";
        string scan = $"tiles scanned {bakeTilesDone} (blocks filled in {bakeBlocksFilled}, scanned cell by cell {bakeBlocksScanned}, " +
                      $"queries {bakeQueries}, slowest frame {bakeMsMax:0.0} ms, most waiting {bakeWaitMax}{(boxBroken ? ", no box test" : "")}; " +
                      $"splat parts over a tile edge waited for its scan {partsWaitingSinceLog}, laid {partsLaidSinceLog}; {ScanStatus()})";
        partsWaitingSinceLog = partsLaidSinceLog = 0;
        bakeWaitMax = 0;
        bakeTilesDone = bakeBlocksFilled = bakeBlocksScanned = bakeQueries = 0;
        bakeMsMax = 0;
        return $"{DozeStatus()}, sim drawn as {simRects.Count} blocks, {DetailStatus()}, " +
               $"depth texture for reflections {(depthWanted && depthOk ? "on" : "off")}, GPU reads {reads}, {scan}";
    }
}
