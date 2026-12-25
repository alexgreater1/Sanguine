using System;
using System.Collections.Generic;
using System.IO;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (184, owner: "one last easter egg to each map, it could be a little harder to find, but it would be funny or cool in some way") Besides Token. Their shapes are a bundle of their own
/// (sanguine_eggs.bundle beside the maps, made by MapEggs.cs in the editor): one group a map, put in when that map is built. Nothing of them is solid but the girder and the board.
///   gas station     now and then (you out front) a saucer over the dark road takes a cow up; shot, it drops her and flees
///   slaughterhouse  a rubber chicken hangs among the carcasses at the back of the cold room (185: a cow in an apron before: too easy to see)
///   steel works     who sinks in the casting pit gives a thumb up (surely the first time, later now and then)
///   building site   five of them at lunch on a girder off the top floor's north edge; come close and they all turn their heads
///   subway          a rat drags a slice of pizza along the west track; it runs if you come near, and drops it
///   hospital        a board game on the director's sofa; touch it: BZZT, and the CARL nearest to you gets the shock
///   ski town        the yeti, far off among the trees; looked at for a moment it walks away
/// </summary>
internal sealed partial class FlowCore
{
    private const string EggFile = "sanguine_eggs.bundle";
    private static AssetBundle eggBundle; private static GameObject eggPrefab; private static bool eggNoFile;
    internal static bool EggLive;
    private static readonly List<ShotLine> eggShots = new();
    private IntPtr eggMap; private Transform egT, egA, egB, egC; private string egKey = "", egHow = "not on a map of ours"; private bool egBroken, egSaid;
    private Vector3 egO, egEye, egFwd, egAt, egFrom; private float egNext, egSince, egSeen, egSnd, egV, egYaw; private int egPhase, egShown, egFoundAll; private bool egFlag;
    private readonly List<Transform> egHeads = new(); private readonly List<Quaternion> egRest = new(); private readonly List<float> egSpin = new();
    private MachineButton egBtn; private int egBtnSeen; private readonly List<GameObject> egHold = new(); private MeshRenderer egNose; private MaterialPropertyBlock egBlock;
    private RagdollBody egMan; private float egManTo;
    private static float eggMelted = -99f; private static Vector3 eggMeltAt;

    internal static void EggMelt(Vector3 surface, float now) { if (now - eggMelted > 25f) { eggMelted = now; eggMeltAt = surface; } }

    private void UpdateEggs(float dt, float now)
    {
        if (egBroken) { EggLive = false; eggShots.Clear(); return; }
        try
        {
            var live = OurMaps.Now?.Live;
            if (live == null || live.WasCollected) { if (eggMap != IntPtr.Zero) DropEggs(); EggLive = false; eggShots.Clear(); return; }
            if (live.Pointer != eggMap) SetupEggs(live, now);
            EggLive = egT != null;
            if (egT == null) return;
            if (dt <= 0f || viewCam == null || viewCam.WasCollected) { eggShots.Clear(); return; }
            dt = Math.Min(dt, 0.05f);
            egEye = viewCam.transform.position; egFwd = viewCam.transform.forward;
            switch (egKey)
            {
                case "gasstation": StepSaucer(dt, now); break;
                case "slaughterhouse": StepChicken(dt, now); break;
                case "factory": StepThumb(now); break;
                case "construction": StepLunch(dt, now); break;
                case "subway": StepRat(dt, now); break;
                case "morgue": StepBoard(dt, now); break;
                case "snow": StepYeti(dt, now); break;
            }
            eggShots.Clear();
        }
        catch (Exception e) { egBroken = true; EggLive = false; Plugin.L.LogWarning($"Sanguine: the easter eggs switched off: {e}"); }
    }

    private void DropEggs()
    {
        eggMap = IntPtr.Zero; egT = egA = egB = egC = null; egHeads.Clear(); egRest.Clear(); egSpin.Clear(); egHold.Clear(); egBtn = null; egNose = null; egMan = null; eggMelted = -99f; egHow = "not on a map of ours"; eggShots.Clear();
    }

    private void SetupEggs(GameObject live, float now)
    {
        DropEggs();
        eggMap = live.Pointer; egO = live.transform.position; egPhase = 0; egShown = 0; egSaid = egFlag = false; egSeen = egSnd = egV = 0f; egSince = now;
        egKey = (OurMaps.Now.Key ?? "").Replace("sanguine_", "");
        if (eggNoFile) { egHow = "their file isn't there"; return; }
        if (eggPrefab == null)
        {
            var path = Path.Combine(OurMaps.FolderOf(EggFile), EggFile);
            if (!File.Exists(path)) { eggNoFile = true; egHow = "their file isn't there"; return; }        // (an older maps download)
            if (eggBundle == null) eggBundle = AssetBundle.LoadFromMemoryAsync(File.ReadAllBytes(path)).assetBundle;
            var p = eggBundle == null ? IntPtr.Zero : NativeLoad.LoadObject(eggBundle, "Map", Il2CppType.Of<GameObject>());
            if (p == IntPtr.Zero) { eggNoFile = true; egHow = "their file doesn't open"; Plugin.L.LogWarning("Sanguine: the easter eggs' bundle doesn't open"); return; }
            eggPrefab = new GameObject(p);
        }
        var go = new GameObject(Object.Instantiate((Object)eggPrefab, live.transform, false).Pointer) { name = "Eggs" };
        var all = go.transform;
        for (int i = all.childCount - 1; i >= 0; i--) { var c = all.GetChild(i); if (c.name == "Egg " + egKey) egT = c; else Object.Destroy(c.gameObject); }
        if (egT == null) { egHow = "none for this map"; return; }
        switch (egKey)
        {
            case "gasstation": egA = egT.Find("Saucer"); egB = egA.Find("Beam"); egC = egT.Find("Cow"); egA.gameObject.SetActive(false); egC.gameObject.SetActive(false); egNext = now + 70f + 50f * Rand(); break;
            case "slaughterhouse":
            {
                egA = egT.Find("Chicken"); if (egA == null) { egHow = "an older maps download"; egT = null; return; }
                egA.position = egO + new Vector3(13.95f, 3.03f, 8.46f); egYaw = -82f; chX = chZ = chVx = chVz = chQ = chQv = 0f; chReply = -1f; chHits = 0;      // (between two of the back row, its beak to the room)
                var had = ButtonsThere(egHold); egBtn = ButtonOn(egA.Find("Touch chicken"), had); egBtnSeen = egBtn.Presses;
                break;
            }
            case "factory": egA = egT.Find("Thumb"); egA.localScale = Vector3.one * 1.35f; egA.gameObject.SetActive(false); break;
            case "construction":
                egA = egT.Find("Lunch");
                for (int i = 0; i < 5; i++) { var h = egA.Find($"Worker head {i}"); if (h == null) continue; egHeads.Add(h); egRest.Add(h.localRotation); egSpin.Add(0f); }
                break;
            case "subway": egA = egT.Find("Rat"); egB = egT.Find("Slice"); egA.gameObject.SetActive(false); egB.gameObject.SetActive(false); egNext = now + 35f + 30f * Rand(); break;
            case "morgue":
            {
                egA = egT.Find("Board"); egA.position = egO + new Vector3(14.02f, 4.4f + 0.462f, 6.0f); egB = egA.Find("Nose");
                var had = ButtonsThere(egHold); var touch = egA.Find("Touch board");
                egBtn = ButtonOn(touch, had); egBtnSeen = egBtn.Presses; egNose = EggLook(egB);
                break;
            }
            case "snow": egA = egT.Find("Yeti"); egA.gameObject.SetActive(false); egNext = now + 40f + 40f * Rand(); break;
        }
        egHow = "ready";
        Plugin.L.LogInfo($"Sanguine: something is hidden on the {OurMaps.Now.Name}");
    }

    private static MeshRenderer EggLook(Transform t)
    {
        if (t == null) return null;
        IntPtr want = t.gameObject.Pointer;
        var all = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; all != null && i < all.Length; i++) { if (all[i] == null) continue; var r = new MeshRenderer(all[i].Pointer); if (r.gameObject.Pointer == want) return r; }
        return null;
    }

    private void EggFound(string words, string what)
    {
        if (egSaid) return;
        egSaid = true; egFoundAll++;
        SanguineMenu.Note(words, 4f);
        Plugin.L.LogInfo($"Sanguine: easter egg found on the {OurMaps.Now?.Name}: {what}");
    }
    private bool EggClear(Vector3 p) { var d = p - egEye; float l = d.magnitude; return l < 0.3f || !Rays.Cast(egEye, d * (1f / l), out _, l - 0.25f, SurfacesMask()); }
    // in the picture (with some room round it) and nothing before it
    private bool EggSeen(Vector3 p, float far, float cos = 0.42f) { var d = p - egEye; float l = d.magnitude; return l < far && Dot(d, egFwd) > l * cos && EggClear(p); }
    private bool EggShot(Vector3 p, float r) { foreach (var s in eggShots) { float t = Dot(p - s.From, s.Dir); if (t > 0f && t < s.Far + 1f && (s.From + s.Dir * t - p).sqrMagnitude < r * r) return true; } return false; }
    private static Quaternion Yaw(float deg) => Quaternion.Euler(0f, deg, 0f);
    private static float YawTo(Vector3 d) => MathF.Atan2(d.x, d.z) * 57.29578f;

    // ---------------------------------------------------------------- the gas station
    private void StepSaucer(float dt, float now)
    {
        const float High = 9.25f;
        float t = now - egSince;
        if (egPhase == 0)
        {
            if (now < egNext || egEye.z - egO.z > 12.5f) return;                 // (you're outside, out front)
            egAt = egO + new Vector3(egEye.x - egO.x > 0f ? -37f : 37f, High, -8.75f);
            egPhase = 1; egSince = now; egShown++; egSeen = 0f; egFlag = false;
            egA.gameObject.SetActive(true); egB.gameObject.SetActive(false); egC.gameObject.SetActive(true);
            egC.position = egAt - Vector3.up * High; egC.rotation = Yaw(360f * Rand()); egYaw = 0f;
            return;
        }
        Vector3 at = egAt + new Vector3(0.25f * MathF.Sin(now * 1.1f), 0.18f * MathF.Sin(now * 1.7f), 0.2f * MathF.Sin(now * 0.9f)), cow = egC.position;
        egYaw += dt * (egPhase == 4 ? 900f : 140f);
        if (now >= egSnd && egPhase < 4) { egSnd = now + 2.1f; HazSound(HazardSound.Warble, at, 0.34f, 75f, egPhase == 2 ? 1.12f : 0.95f); }
        bool hit = egPhase is 1 or 2 or 3 && (EggShot(at, 3.3f) || egPhase == 2 && EggShot(cow + Vector3.up, 1.0f));
        switch (egPhase)
        {
            case 1:
            {
                float u = Math.Clamp(t / 2.4f, 0f, 1f), e = (1f - u) * (1f - u) * (1f - u);
                at += new Vector3(MathF.Sign(egAt.x - egO.x) * 60f, 46f, 0f) * e;
                if (u >= 1f) { egPhase = 2; egSince = now; egB.gameObject.SetActive(true); HazSound(HazardSound.Charge, at, 0.4f, 60f, 0.6f); HazSound(HazardSound.Moo, cow, 0.55f, 60f); }
                break;
            }
            case 2:
            {
                float u = Math.Clamp((t - 0.8f) / 8.5f, 0f, 1f);
                egC.position = egAt + new Vector3(0.3f * MathF.Sin(now * 1.3f), -High + u * u * (3f - 2f * u) * (High - 1.3f), 0.25f * MathF.Sin(now * 1.9f));
                if (t > 0.8f) egC.rotation = Quaternion.Euler(16f * MathF.Sin(now * 2.3f), egYaw * 0.35f, 20f * MathF.Sin(now * 1.7f));
                if (!egFlag && u > 0.45f) { egFlag = true; HazSound(HazardSound.Moo, cow, 0.55f, 60f, 1.25f); }
                if (u >= 1f) { egC.gameObject.SetActive(false); egB.gameObject.SetActive(false); egPhase = 3; egSince = now; HazSound(HazardSound.Plop, at, 0.4f, 50f, 0.7f); }
                break;
            }
            case 3: if (t > 0.9f) { egPhase = 4; egSince = now; HazSound(HazardSound.Whoosh, at, 0.7f, 90f, 1.5f); } break;
            case 4:
                at += new Vector3(MathF.Sign(egAt.x - egO.x) * 90f, 130f, -20f) * (t * t * t);
                if (t > 1.15f) { egA.gameObject.SetActive(false); egPhase = egV != 0f ? 5 : 0; egSince = now; egNext = now + 120f + 110f * Rand(); }
                break;
        }
        // let go of: she comes down on her feet, and stays a while
        if (egV != 0f)
        {
            egV -= 9.81f * dt; cow = (Vector3)egC.position + Vector3.up * (egV * dt); float floor = egAt.y - High;
            if (cow.y <= floor) { cow.y = floor; if (egV < -1f) { HazSound(HazardSound.Thump, cow, 0.6f, 50f, 0.8f); HazSound(HazardSound.Moo, cow, 0.7f, 60f, 1.05f); } egV = -0.001f; }
            egC.position = cow; egC.rotation = Yaw(YawTo(egEye - cow));
            if (egPhase == 5 && t > 25f && !EggSeen(cow + Vector3.up, 90f)) { egC.gameObject.SetActive(false); egV = 0f; egPhase = 0; }
        }
        if (egPhase == 5) return;
        egA.position = at; egA.rotation = Quaternion.Euler(3f * MathF.Sin(now * 1.4f), egYaw, 3f * MathF.Cos(now * 1.2f));
        if (hit)
        {
            for (int i = 0; i < 24; i++) FxBit(1, at + RandomDir() * 2f, RandomDir() * (3f + 4f * Rand()), 0.5f + 0.6f * Rand(), 0.02f);
            HazSound(HazardSound.Zap, at, 0.8f, 80f, 0.6f); HazSound(HazardSound.Whoosh, at, 0.7f, 90f, 1.4f);
            egB.gameObject.SetActive(false); if (egC.gameObject.activeSelf) egV = -0.01f;
            egPhase = 4; egSince = now;
        }
        if (egPhase < 4 && EggSeen(at, 120f, 0.7f)) { egSeen += dt; if (egSeen > 1.8f) EggFound("You saw it too.", "the saucer and the cow"); }
    }

    // ---------------------------------------------------------------- the slaughterhouse
    // a rubber chicken by its feet between two carcasses of the back row; squeezed or shot it squawks, and now and then something answers
    private float chX, chZ, chVx, chVz, chQ, chQv, chNext, chReply = -1f; private int chHits;
    private void StepChicken(float dt, float now)
    {
        var top = (Vector3)egA.position; Vector3 body = top - Vector3.up * 1.42f;
        int p = egBtn != null && !egBtn.WasCollected ? egBtn.Presses : egBtnSeen;
        bool press = p > egBtnSeen; egBtnSeen = p;
        bool shot = EggShot(body, 0.13f) || EggShot(body - Vector3.up * 0.2f, 0.09f);
        if ((press || shot) && now >= chNext)
        {
            chNext = now + 0.16f; chHits++; egShown++;
            var d = body - egEye; d.y = 0f; d = Unit(d);
            float k = shot ? 3.4f : 1.3f; chVx += d.z * k; chVz -= d.x * k; chQv -= shot ? 9f : 6f;
            HazSound(HazardSound.Squawk, body, 0.6f, 26f, 0.92f + 0.2f * Rand());
            EggFound("SQUAWK!", "the rubber chicken");
            if (chHits > 1 && chReply < 0f && Rand() < 0.45f) chReply = now + 1.5f + 1.2f * Rand();
        }
        // (from somewhere behind you, in the dark)
        if (chReply > 0f && now >= chReply) { chReply = -1f; HazSound(HazardSound.Squawk, egEye - egFwd * 7f + RandomDir() * 2f, 0.34f, 30f, 0.62f); }
        // it swings by its string, and its rubber jiggles
        chVx += (-chX * 9.81f / 1.35f - chVx * 0.55f) * dt; chVz += (-chZ * 9.81f / 1.35f - chVz * 0.55f) * dt;
        chX = Math.Clamp(chX + chVx * dt, -1.1f, 1.1f); chZ = Math.Clamp(chZ + chVz * dt, -1.1f, 1.1f);
        chQv += (-chQ * 900f - chQv * 7f) * dt; chQ = Math.Clamp(chQ + chQv * dt, -0.30f, 0.30f);
        egA.rotation = Quaternion.Euler(chX * 57.3f, 0f, chZ * 57.3f) * Yaw(egYaw + 6f * MathF.Sin(now * 0.4f));
        egA.localScale = new Vector3(1f - chQ * 0.6f, 1f + chQ * 0.18f, 1f - chQ * 0.6f);
    }
    // ---------------------------------------------------------------- the steel works
    private void StepThumb(float now)
    {
        float t = now - eggMelted;
        if (egPhase == 0) { if (t > 3.4f && t < 6f && eggMelted > 0f) { egPhase = egShown == 0 || Rand() < 0.4f ? 1 : 2; if (egPhase == 1) { egShown++; egA.gameObject.SetActive(true); egYaw = YawTo(egEye - eggMeltAt) + 90f; egSince = now; HazSound(HazardSound.Plop, eggMeltAt, 0.5f, 22f, 0.55f); } } return; }
        if (egPhase == 2) { if (t > 30f || t < 3f) egPhase = 0; return; }
        t = now - egSince;
        float up = t < 1.6f ? t / 1.6f : t < 3.6f ? 1f : 1f - (t - 3.6f) / 4.2f;
        if (up <= 0f) { egA.gameObject.SetActive(false); egPhase = 2; return; }
        up = up * up * (3f - 2f * up);
        egA.position = eggMeltAt + new Vector3(0f, -0.72f + 0.72f * up, 0f); egA.rotation = Quaternion.Euler(4f * MathF.Sin(now * 2.1f), egYaw, 5f * MathF.Sin(now * 1.6f));
        if (Rand() < 0.3f) FxBit(1, eggMeltAt + new Vector3((Rand() - 0.5f) * 0.12f, 0.02f, (Rand() - 0.5f) * 0.12f), new Vector3((Rand() - 0.5f) * 0.6f, 0.8f + Rand(), (Rand() - 0.5f) * 0.6f), 0.4f + 0.4f * Rand(), 0.004f);
        if (t > 1.6f && EggSeen(eggMeltAt + Vector3.up * 0.4f, 26f)) EggFound("He'll be back.", "the thumb out of the molten metal");
    }

    // ---------------------------------------------------------------- the building site
    private void StepLunch(float dt, float now)
    {
        if (egHeads.Count == 0) return;
        Vector3 mid = egHeads[egHeads.Count / 2].position; float d = (mid - egEye).magnitude;
        if (d > 60f) return;
        bool near = d < (egFlag ? 6.5f : 4.6f) && MathF.Abs(mid.y - egEye.y) < 2.2f;
        if (near != egFlag) { egFlag = near; egSince = now; if (near) { egShown++; HazSound(HazardSound.Creak, mid, 0.22f, 14f, 1.5f); } }
        if (near && now - egSince > 1.1f) EggFound("You're not on the clock.", "lunch on the girder");
        float k = 1f - MathF.Exp(-dt * (near ? 7f : 2.5f));
        for (int i = 0; i < egHeads.Count; i++)
        {
            var h = egHeads[i]; Vector3 at = (Vector3)h.position + Vector3.up * 0.1f;
            if (EggShot(at, 0.16f)) { egSpin[i] = 1f; HazSound(HazardSound.Bonk, at, 0.7f, 40f, 1.2f); }
            Quaternion to = egRest[i];
            if (near && now - egSince > 0.25f) { var v = egEye - at; 
                // (185, owner: "their heads turn all the way around, they should only move where they could normally": over the shoulder and no farther)
                float yaw = Math.Clamp(YawTo(v), -72f, 72f), pitch = Math.Clamp(-MathF.Atan2(v.y, MathF.Sqrt(v.x * v.x + v.z * v.z)) * 57.3f, -28f, 28f);
                to = Quaternion.Euler(pitch, yaw, MathF.Abs(yaw) > 55f ? -MathF.Sign(yaw) * 7f : 0f);
            }

            else if (!near) to = Quaternion.Euler(6f * MathF.Max(0f, MathF.Sin(now * 1.3f + i * 2.1f)), 14f * MathF.Sin(now * 0.31f + i * 1.7f), 0f);      // (eating, looking about)
            if (egSpin[i] > 0f) { egSpin[i] = Math.Max(0f, egSpin[i] - dt * 0.8f); to = to * Quaternion.Euler(26f * egSpin[i] * MathF.Sin(egSpin[i] * 38f), 0f, 14f * egSpin[i] * MathF.Cos(egSpin[i] * 31f)); }      // (hit: it wags)
            h.localRotation = Quaternion.Slerp(h.localRotation, to, egSpin[i] > 0f ? 1f - MathF.Exp(-dt * 40f) : k);
        }
    }

    // ---------------------------------------------------------------- the subway
    private void StepRat(float dt, float now)
    {
        const float X = -5.30f;                       // (between the rails: nearer the platform its edge hides it)
        if (egPhase == 0)
        {
            if (now < egNext) return;
            float side = egEye.z - egO.z > 0f ? -1f : 1f;                    // (from the farther end, towards you)
            egFrom = egO + new Vector3(X, -0.6f, side * 40f); egV = -side; egAt = egFrom; egPhase = 1; egShown++; egFlag = false; egSeen = 0f; egSince = now + 1.5f; egYaw = 0f;
            egA.gameObject.SetActive(true); egB.gameObject.SetActive(true);
        }
        float gone = MathF.Abs(egAt.z - egFrom.z); var d = egAt - egEye; float l = d.magnitude;
        // it runs a bit, stops, sniffs
        bool scared = egFlag, sit = !scared && now < egSince && now > egSince - 0.9f;
        if (now >= egSince) egSince = now + 2.2f + 2.6f * Rand();
        if (!sit) { egAt.z += egV * dt * (scared ? 5.2f : 1.25f); egYaw += dt * (scared ? 34f : 15f); }
        if (Rays.Cast(new Vector3(egAt.x, egO.y - 0.35f, egAt.z), Vector3.down, out RaycastHit f, 1.4f, SurfacesMask())) egAt.y += (((Vector3)f.point).y - egAt.y) * (1f - MathF.Exp(-dt * 20f)); else egAt.y = egO.y - 1.15f;
        float hop = sit ? 0f : MathF.Abs(MathF.Sin(egYaw)) * 0.012f, yaw = egV > 0f ? 0f : 180f;
        egA.position = egAt + Vector3.up * hop; egA.rotation = Quaternion.Euler(sit ? -16f + 4f * MathF.Sin(now * 22f) : 5f * MathF.Sin(egYaw * 2f), yaw + 7f * MathF.Sin(egYaw), 0f);
        if (!scared) { egB.position = egAt + new Vector3(0f, 0.026f + hop + (sit ? 0.03f : 0f), egV * 0.115f); egB.rotation = Quaternion.Euler(-5f, yaw + 180f + 9f * MathF.Sin(egYaw), 0f); }
        if (l < 11f && EggSeen(egAt + Vector3.up * 0.08f, 11f, 0.8f)) { egSeen += dt; if (egSeen > 0.5f) EggFound("Pizza rat!", "the rat with the slice"); }
        bool hit = EggShot(egAt + Vector3.up * 0.05f, 0.11f);
        if (!scared && (l < 3.4f || hit || EggShot(egAt, 1.2f)))
        {
            // off it goes, away from you, without its dinner
            egFlag = true; egV = d.z >= 0f ? 1f : -1f; egB.position = egAt + new Vector3(0.02f, 0.004f, egV * -0.10f); egB.rotation = Yaw(360f * Rand()); HazSound(HazardSound.Squeak, egAt, 0.42f, 18f);
        }
        if (hit && Settings.BloodOn) { for (int i = 0; i < 12; i++) if (FlyBudget()) Droplets.Launch(egAt + Vector3.up * 0.05f, RandomDir() * 1.2f + Vector3.up, 0.002f + 0.002f * Rand(), BloodDroplets.Kind.Spray, 0.05f); egA.gameObject.SetActive(false); }
        if (MathF.Abs(egAt.z - egO.z) > 44f || !egA.gameObject.activeSelf || gone > 82f) { egA.gameObject.SetActive(false); if (!egFlag) egB.gameObject.SetActive(false); egPhase = 0; egNext = now + 55f + 70f * Rand(); }
    }

    // ---------------------------------------------------------------- the hospital
    private void StepBoard(float dt, float now)
    {
        if (egBtn == null || egBtn.WasCollected) return;
        int p = egBtn.Presses; Vector3 at = egB.position;
        if (p > egBtnSeen)
        {
            egBtnSeen = p; egShown++;
            if (egShown > 1 && Rand() < 0.18f) { HazSound(HazardSound.Ding, at, 0.6f, 16f, 1.4f); SanguineMenu.Note("Got the wishbone! Steady hands.", 2.5f); }
            else
            {
                egSince = now; egFlag = true; HazSound(HazardSound.Buzzer, at, 0.6f, 22f);
                // the CARL nearest to you feels it
                egMan = null; float best = 45f * 45f; IntPtr own = OwnBody();
                foreach (var b in bodies) { if (b == null || b.WasCollected || b.Pointer == own || b.Chest?.Body == null) continue; float d2 = ((Vector3)b.Chest.Body.worldCenterOfMass - egEye).sqrMagnitude; if (d2 < best) { best = d2; egMan = b; } }
                egManTo = now + 0.85f;
                if (egMan != null)
                {
                    Vector3 c = egMan.Chest.Body.worldCenterOfMass; HazSound(HazardSound.Zap, c, 0.5f, 30f);
                    for (int i = 0; i < 14; i++) FxBit(1, c + RandomDir() * 0.15f, RandomDir() * (1.5f + 2f * Rand()), 0.3f + 0.4f * Rand(), 0.004f);
                    foreach (var (_, rb, _, piece) in PartsOwn(egMan)) if (!piece) { rb.AddForce(new Vector3((Rand() - 0.5f) * 1.6f, 0.9f + 1.0f * Rand(), (Rand() - 0.5f) * 1.6f), ForceMode.VelocityChange); rb.WakeUp(); }
                }
                EggFound(egMan != null ? "BZZT! ...he felt that." : "BZZT! Butterfingers.", "the board game");
            }
        }
        if (egMan != null) { bool ok = now < egManTo; try { ok &= !egMan.WasCollected && !egMan.Dead; } catch { ok = false; } if (ok) Clench(egMan, 1f, 2f, dt); else egMan = null; }
        if (egFlag && egNose != null)
        {
            bool on = now - egSince < 0.8f; egBlock ??= new MaterialPropertyBlock();
            egBlock.SetColor(Id("_EmissionColor"), on && MathF.Sin(now * 60f) > -0.5f ? new Color(3.2f, 0.25f, 0.12f, 1f) : new Color(0.02f, 0f, 0f, 1f)); egNose.SetPropertyBlock(egBlock);
            if (!on) egFlag = false;
        }
    }

    // ---------------------------------------------------------------- the ski town
    private void StepYeti(float dt, float now)
    {
        if (egPhase == 0)
        {
            if (now < egNext) return;
            egNext = now + 0.7f;
            int mask = SurfacesMask();
            for (int i = 0; i < 6; i++)
            {
                float a = 6.2832f * Rand(), r = 19f + 23f * Rand();
                var q = new Vector3(egEye.x + MathF.Sin(a) * r, 0f, egEye.z + MathF.Cos(a) * r);
                if (!OnSnow(q)) continue;
                q.y = SlopeAt(q.x, q.z, out Vector3 n);
                if (n.y < 0.80f || MathF.Abs(q.y - egEye.y) > 24f || !Rays.Cast(q + Vector3.up * 3f, Vector3.down, out RaycastHit f, 4f, mask)) continue;
                float top = ((Vector3)f.point).y; if (MathF.Abs(top - q.y) > 0.35f) continue; q.y = top - 0.10f;
                if (EggSeen(q + Vector3.up * 1.8f, 200f, 0.25f) || Rays.Sphere(q + Vector3.up * 1.3f, 0.42f, mask)) continue;
                // where one could see him: nothing between but what trees leave
                if (!EggClear(q + Vector3.up * 2.0f)) continue;
                egAt = q; egPhase = 1; egSince = now; egSeen = 0f; egShown++; egFlag = false;
                egA.position = q; egA.rotation = Yaw(YawTo(egEye - q)); egA.gameObject.SetActive(true);
                break;
            }
            return;
        }
        Vector3 to = egEye - egAt; to.y = 0f; float d = to.magnitude, t = now - egSince; bool seen = EggSeen(egAt + Vector3.up * 1.8f, 120f);
        bool hit = EggShot(egAt + Vector3.up * 1.3f, 0.5f) || EggShot(egAt + Vector3.up * 1.9f, 0.3f);
        if (hit) HazSound(HazardSound.Growl, egAt + Vector3.up * 1.8f, 1f, 90f, 0.9f);
        if (egPhase == 1)
        {
            egA.rotation = Yaw(YawTo(to) + 3f * MathF.Sin(now * 0.8f));
            bool looked = seen && Dot(egAt + Vector3.up * 1.4f - egEye, egFwd) > (egAt + Vector3.up * 1.4f - egEye).magnitude * 0.975f;
            egSeen = Math.Max(0f, egSeen + (looked ? dt : -dt * 0.5f));
            if (egSeen > 1.3f || d < 13f || hit) { egPhase = 2; egSince = now; egYaw = YawTo(to * -1f) + (Rand() - 0.5f) * 50f; egV = hit || d < 13f ? 6.5f : 2.6f; egFrom = egAt; egSnd = 0f; if (!hit) HazSound(HazardSound.Growl, egAt + Vector3.up * 1.8f, 0.5f, 70f, 1.05f); if (seen) EggFound("...what was that?", "the yeti"); }
            else if (t > 50f && !seen) { egA.gameObject.SetActive(false); egPhase = 0; egNext = now + 15f; }
            return;
        }
        // away it walks
        if (hit) egV = 7.5f;
        float yaw = egYaw / 57.29578f; var w = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        var next = egAt + w * (egV * dt); float y2 = SlopeAt(next.x, next.z, out _);
        if (!OnSnow(next) || Rays.Cast(egAt + Vector3.up * 1.3f, w, out _, 0.8f, SurfacesMask())) { egYaw += 70f * dt * 6f; next = egAt; y2 = egAt.y + 0.10f; }
        egAt = new Vector3(next.x, egAt.y + (y2 - 0.10f - egAt.y) * (1f - MathF.Exp(-dt * 10f)), next.z);
        float step = t * egV * 2.4f, bob = MathF.Abs(MathF.Sin(step));
        egA.position = egAt + Vector3.up * (0.07f * bob); egA.rotation = Quaternion.Euler(egV > 5f ? 14f : 5f, egYaw, 6f * MathF.Sin(step));
        if ((int)(step / MathF.PI) != (int)egSnd) { egSnd = (int)(step / MathF.PI); float side = (int)egSnd % 2 == 0 ? 1f : -1f; Press(egAt + new Vector3(w.z, 0f, -w.x) * (0.2f * side) + Vector3.up * 0.1f, yaw, 0.15f, 0.27f, 0.85f); HazSound(HazardSound.SnowStep + rng.Next(HazardSound.SnowSteps), egAt, 0.5f, 40f, 0.6f); }
        if (t > 1.5f && !seen || t > 14f)
        {
            if (seen) { for (int i = 0; i < 40; i++) FxBit(3, egAt + new Vector3((Rand() - 0.5f) * 1.2f, 2.3f * Rand(), (Rand() - 0.5f) * 1.2f), RandomDir() * 0.8f + Vector3.up * 0.4f, 1.2f + Rand(), 0.25f + 0.2f * Rand()); HazSound(HazardSound.SnowBurst, egAt, 0.6f, 60f); }
            egA.gameObject.SetActive(false); egPhase = 0; egNext = now + 60f + 80f * Rand();
        }
    }

    private string EggStatus()
    {
        string s = $"easter egg: {egHow}{(egT != null ? $" (shown {egShown}x{(egSaid ? ", found" : "")})" : "")}, found in all {egFoundAll}";
        return egBroken ? "easter eggs broken (see the warning)" : s;
    }
}
