using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// Bloody footprints. The player's own body has two feet (RagdollBody.Feet) and the game says
/// when each is on the ground (LabPlayer.StepGrounded). A foot planted in a pool soaks up blood;
/// every time it lands again on dry floor it leaves a print, a little fainter and patchier each
/// time, until after a dozen or so steps it has run dry. Prints are cat paws when CARL Silly Cat
/// is installed (its anthro cat has paws), shoe soles otherwise; the Footprints setting can
/// force either or turn them off.
/// </summary>
internal sealed partial class FlowCore
{
    private const int MaxPrints = 160;
    private Material printMat;
    private Mesh printQuad;
    private readonly List<(GameObject Go, MeshRenderer Renderer)> prints = new();
    private MaterialPropertyBlock printBlock;
    private int nextPrint;
    // each print's place and look, kept so the mop can wipe them (MopWipePrints)
    private readonly Vector3[] printAt = new Vector3[MaxPrints];
    private readonly Vector4[] printInfo = new Vector4[MaxPrints], printAgeOf = new Vector4[MaxPrints];
    private readonly bool[] printOn = new bool[MaxPrints];
    private int printsWipedSinceLog;

    private LabPlayer player;
    private float playerLookAt = -99f;
    private bool printsBroken;
    private readonly float[] footLoad = new float[2];
    private readonly bool[] footDown = new bool[2];
    private readonly Vector3[] lastPrintAt = new Vector3[2];
    private Vector3 lastHeading = new(0, 0, 1);
    private int printsSinceLog;

    private static int catMod = -1;                 // -1 not looked yet, 0 no, 1 yes

    // The game draws footprints of its own (LabEffects.Footprint), human ones. Near the player's
    // feet Sanguine's prints replace them (so a cat leaves only paws); anyone else keeps theirs,
    // drawn as Sanguine's shoe prints when all blood is fluid (FlowCore.AllBlood).
    private static readonly Vector3[] playerFeet = new Vector3[2];
    private static float playerFeetAt = -99f;
    internal static int GamePrintsStopped;

    internal static bool IsPlayerFootprint(Vector3 point)
    {
        if (failed || self == null || self.printMat == null || self.printsBroken || FootprintsOff()) return false;
        if (Time.time - playerFeetAt > 1f) return false;              // not following the player's feet
        for (int i = 0; i < 2; i++)
        {
            float dx = point.x - playerFeet[i].x, dz = point.z - playerFeet[i].z;
            if (dx * dx + dz * dz < 0.5f * 0.5f && MathF.Abs(point.y - playerFeet[i].y) < 0.5f) { GamePrintsStopped++; return true; }
        }
        return false;
    }

    // paws with CARL Silly Cat installed (looked up once, after every plugin has loaded)
    private static bool UsePaws()
    {
        string style = (Settings.Footprints.Value ?? "Auto").Trim();
        if (style.Equals("Paws", StringComparison.OrdinalIgnoreCase)) return true;
        if (style.Equals("Shoes", StringComparison.OrdinalIgnoreCase)) return false;
        if (catMod < 0)
        {
            catMod = 0;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                    if (asm.GetType("SillyCatPlugin", false) != null) { catMod = 1; break; }
            }
            catch { /* treat as not installed */ }
            Plugin.L.LogInfo(catMod == 1 ? "Sanguine: CARL Silly Cat found: footprints are cat paws"
                                         : "Sanguine: footprints are shoe prints");
        }
        return catMod == 1;
    }

    private static bool FootprintsOff() =>
        (Settings.Footprints.Value ?? "").Trim().Equals("Off", StringComparison.OrdinalIgnoreCase);

    private void UpdateFootprints(float now)
    {
        if (printsBroken || printMat == null || FootprintsOff()) return;
        try
        {
            if (player == null || player.WasCollected || now >= playerLookAt) FindPlayer(now);
            if (player == null) return;
            var body = player.mine;
            if (body == null) return;
            var feet = body.Feet;
            if (feet == null || feet.Length < 2) return;
            var grounded = player.StepGrounded;

            // which way the player is heading (prints point that way)
            var wv = player.WalkVelocity;
            if (wv.x * wv.x + wv.z * wv.z > 0.04f) lastHeading = Unit(new Vector3(wv.x, 0f, wv.z));
            Vector3 pelvis = body.Pelvis != null ? body.Pelvis.position : player.transform.position;

            for (int i = 0; i < 2; i++)
            {
                var zone = feet[i];
                if (zone == null) continue;
                Vector3 p = zone.transform.position;
                playerFeet[i] = p;
                playerFeetAt = now;
                bool hasFloor = Physics.Raycast(new Vector3(p.x, p.y + 0.15f, p.z), Vector3.down, out RaycastHit hit, 0.45f, bakeMask, QueryTriggerInteraction.Ignore)
                                && hit.normal.y > 0.7f;
                if (!hasFloor) { footDown[i] = false; continue; }
                Vector3 fp = hit.point;
                float above = p.y - fp.y;
                bool down = grounded != null && grounded.Length > i ? grounded[i] && above < 0.25f : above < 0.11f;

                // standing in a pool: the foot soaks up blood (and leaves no print in it)
                var t = FindNear(Cell(fp.x), Cell(fp.z), fp.y, 0.3f);
                float wet = t != null && t.Ready && !t.IsWall ? WetAt(t, fp) : 0f;
                if (above < 0.2f && wet > 0.0004f)
                {
                    footLoad[i] = 1f;
                    lastPrintAt[i] = fp;
                }
                else if (down && !footDown[i] && footLoad[i] > 0.06f)
                {
                    float dx = fp.x - lastPrintAt[i].x, dz = fp.z - lastPrintAt[i].z;
                    if (dx * dx + dz * dz > 0.03f)
                    {
                        // which side of the body this foot is on: right foot prints are mirrored
                        var right = new Vector3(lastHeading.z, 0f, -lastHeading.x);
                        float side = (p.x - pelvis.x) * right.x + (p.z - pelvis.z) * right.z >= 0f ? 1f : -1f;
                        PlacePrint(fp, hit.normal, lastHeading, side, footLoad[i]);
                        footLoad[i] *= 0.8f;                       // a dozen or so prints, fading
                        lastPrintAt[i] = fp;
                    }
                }
                footDown[i] = down;
            }
        }
        catch (Exception e)
        {
            printsBroken = true;
            Plugin.L.LogWarning($"Sanguine: footprints are off in this game build: {e.Message}");
        }
    }

    private void FindPlayer(float now)
    {
        playerLookAt = now + 2f;
        player = null;
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<LabPlayer>());
        if (all == null) return;
        for (int i = 0; i < all.Length; i++)
        {
            var o = all[i];
            if (o == null) continue;
            var p = new LabPlayer(o.Pointer);                  // no casts (see NativeLoad)
            if (p.gameObject == null || !p.gameObject.activeInHierarchy) continue;
            var session = p.Session;
            var me = session != null ? session.Player : null;
            if (me != null && me.Pointer == p.Pointer) { player = p; return; }
            player ??= p;                                       // no session yet: the only one there is
        }
    }

    // `paws`/`size`: given for other characters' prints (shoes, at the game's own print size);
    // the player's follow the Footprints setting and the measured paw and shoe sizes.
    private void PlacePrint(Vector3 at, Vector3 normal, Vector3 heading, float side, float amount, bool? pawsWanted = null, Vector3? size = null)
    {
        if (portalHoles.Count > 0 && PortalAt(at) != null) { portalPrintsSkipped++; return; }   // not on an open portal
        bool paws = pawsWanted ?? UsePaws();
        GameObject go;
        MeshRenderer mr;
        int slot;
        if (prints.Count < MaxPrints)
        {
            go = new GameObject("CarlFlowPrint");
            go.transform.SetParent(root.transform, false);
            var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            mf.sharedMesh = printQuad ??= MakePrintQuad();
            mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = printMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            prints.Add((go, mr));
            slot = prints.Count - 1;
        }
        else
        {
            slot = nextPrint;
            (go, mr) = prints[nextPrint];                       // the oldest one moves here
            nextPrint = (nextPrint + 1) % MaxPrints;
        }

        var n = Unit(normal);
        var f = Unit(heading - n * Dot(heading, n));               // along the floor
        go.transform.position = at + n * 0.0015f;
        go.transform.rotation = BasisRotation(Cross(n, f), n, f);
        // the Silly Cat's paws are big (~17 cm across, measured off the model); a shoe ~11 x 28 cm
        go.transform.localScale = size ?? (paws ? new Vector3(0.2f, 1f, 0.22f) : new Vector3(0.11f, 1f, 0.28f));
        printBlock ??= new MaterialPropertyBlock();
        printBlock.Clear();
        printInfo[slot] = new Vector4(paws ? 1f : 0f, side, amount, (float)rng.NextDouble() * 10f);
        printAgeOf[slot] = new Vector4(Time.timeSinceLevelLoad, 1f / Math.Max(1f, Settings.OxidiseTime()), 0f, 0f);
        printAt[slot] = at;
        printOn[slot] = true;
        printBlock.SetVector(Id("_PrintInfo"), printInfo[slot]);
        printBlock.SetVector(Id("_PrintAge"), printAgeOf[slot]);
        mr.SetPropertyBlock(printBlock);
        go.SetActive(true);
        printsSinceLog++;
    }

    private static Mesh MakePrintQuad()
    {
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        m.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
        m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.bounds = new Bounds(Vector3.zero, new Vector3(1f, 0.1f, 1f));
        return m;
    }

    private void ClearPrints()
    {
        foreach (var pr in prints) if (pr.Go != null) pr.Go.SetActive(false);
        Array.Clear(footLoad, 0, 2);
        Array.Clear(printOn, 0, printOn.Length);
    }

    // The mop on the floor, moved from a to b this frame: prints under its head fade (a print's
    // amount is how solid and how patchy it is drawn) and go once wiped thin; a print takes about
    // a second under a still mop, less when scrubbed. Returns the blood taken up (ml).
    private float MopWipePrints(Vector3 a, Vector3 b, float dt, float speed, float reach)
    {
        if (printMat == null || printsBroken || dt <= 0f) return 0f;
        float rate = dt * (1.1f + 2.6f * Math.Min(speed, 1.5f)), taken = 0f;
        float abx = b.x - a.x, abz = b.z - a.z, ab2 = abx * abx + abz * abz;
        for (int i = 0; i < prints.Count; i++)
        {
            if (!printOn[i]) continue;
            var p = printAt[i];
            if (MathF.Abs(p.y - b.y) > 0.15f) continue;
            float s = ab2 > 1e-8f ? Math.Clamp(((p.x - a.x) * abx + (p.z - a.z) * abz) / ab2, 0f, 1f) : 1f;
            float dx = p.x - (a.x + abx * s), dz = p.z - (a.z + abz * s);
            float d2 = dx * dx + dz * dz;
            if (d2 > reach * reach) continue;
            float k = 1f - 0.6f * d2 / (reach * reach);                  // fullest under the middle of the head
            var info = printInfo[i];
            float was = info.z;
            info.z = Math.Max(0f, info.z - rate * k);
            taken += (was - info.z) * 1.5f;
            var (go, mr) = prints[i];
            if (go == null || mr == null) { printOn[i] = false; continue; }
            if (info.z < 0.05f)
            {
                go.SetActive(false);
                printOn[i] = false;
                printsWipedSinceLog++;
                continue;
            }
            printInfo[i] = info;
            printBlock ??= new MaterialPropertyBlock();
            printBlock.Clear();
            printBlock.SetVector(Id("_PrintInfo"), info);
            printBlock.SetVector(Id("_PrintAge"), printAgeOf[i]);
            mr.SetPropertyBlock(printBlock);
        }
        return taken;
    }
}
