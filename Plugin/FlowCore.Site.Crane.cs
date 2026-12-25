using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (148) The load of concrete blocks hanging off the building site's crane (FlowCore.Site.cs). Its remote (163): the red button lets go of it, the right stick brings the next one
/// down once this one is gone; a shot through a sling or the rope over it lets go of it too. It falls as one, taking who stands under it down with it,
/// crushes what lies under it on the ground (Sanguine's machine-crushing gore: his trunk and limbs burst, his head crushed flat) and breaks up:
/// 58 whole and broken blocks and its pallet, made ready beforehand, thrown apart as they lay in the stack, with dust and blood out from under them.
/// Two sets of blocks take turns: a heap lies there until the load after the next is let down.
/// </summary>
internal sealed partial class FlowCore
{
    private enum LoadIs { None, Hangs, Falls, Gone, Comes, Fetches }      // (164, Fetches: the empty hook on its way up for the next one)
    private LoadIs crIs;
    private Transform crLoad, crSlings, crRope, crHook;
    private Collider crCol;
    private GameObject crEmpty;
    private Vector3 crAt, crHookAt, crRopeAt, crX, crZ;           // where they hang; the load's own two ways along the ground
    private float crRopeLen, crDy, crV, crGround;
    private Vector3 crFallV;                                    // (170) how it goes on along the ground once let go of: as it swung
    private const float LoadLow = 0.58f, LoadHigh = 0.74f, LoadHalfX = 0.64f, LoadHalfZ = 0.56f;      // from its pivot; half its footprint
    private sealed class SiteBlock { public GameObject Go; public Rigidbody Rb; public Vector3 Cell; public bool Pallet; public float LastSpeed; public int Knocks; }
    private readonly List<SiteBlock>[] crSets = { new(), new() };
    private int crSet, crSetsMade;
    private const int SetSize = 59;
    private readonly List<(RagdollBody B, int Id, HitZone Z, Rigidbody Rb)> crUnder = new();
    private float crCrushTo = -1f, crLandedAt = -9f, crKnockAt;
    private int crDropsSL, crDropsAll, crCrushedSL, crLoadsSL;
    private string crWhy = "";

    private string SetupCrane(Transform load, Transform slings, Transform rope, Transform hook, Transform top, Transform trolley, Func<Transform, Collider> colOf)
    {
        crIs = LoadIs.None;
        if (load == null || slings == null || rope == null || hook == null) return "crane load MISSING";
        crLoad = load; crSlings = slings; crRope = rope; crHook = hook;
        crAt = load.position; crHookAt = hook.position; crRopeAt = rope.position;
        crRopeLen = crRopeAt.y - (crHookAt.y + 0.42f);
        float a = 12f * MathF.PI / 180f;                          // (the stack is turned 12 degrees in its own mesh)
        crX = new Vector3(MathF.Cos(a), 0f, -MathF.Sin(a));
        crZ = new Vector3(MathF.Sin(a), 0f, MathF.Cos(a));
        crCol = colOf(load);
        if (crCol != null) { siteLoose.Add(crCol.Pointer); siteStainOn[crCol.Pointer] = load; }
        crIs = LoadIs.Hangs;
        crDy = 0f;
        if (crSt != null) crSt.Running = true;
        crRopeAt0 = crRopeAt; crPlaced = false;
        string drive;
        try { drive = SetupCraneDrive(top, trolley); } catch (Exception e) { crCanDrive = false; drive = $"can't be driven: {e.Message}"; }
        return $"crane load {crAt.y - LoadLow:0.0} m up on {crRopeLen:0.0} m of rope{(crCol != null ? "" : " (its collider not found)")}, {drive}";
    }

    private void DropCrane()
    {
        if (drOn == Drives.Crane) EndDrive("the building site is gone");
        CraneAsBuilt();
        crIs = LoadIs.None;
        crLoad = crSlings = crRope = crHook = null; crCol = null; crEmpty = null;
        crSets[0].Clear(); crSets[1].Clear(); crSet = 0; crSetsMade = 0;
        blockBlood.Clear(); blockRenderers = 0;
        crUnder.Clear(); crCrushTo = -1f;
    }

    private void CraneButton(bool next, string by, float now)
    {
        if (next)
        {
            if (crIs != LoadIs.Gone || now - crLandedAt < 1f) { if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the crane's {by}: nothing to bring, its load is {crIs}"); return; }
            // the other set's heap is taken away: this load will need it
            crSet = 1 - crSet;
            foreach (var q in crSets[crSet]) if (q.Go != null && !q.Go.WasCollected) q.Go.SetActive(false);
            crLoadsSL++;
            if (crCanDrive) crIs = LoadIs.Fetches; else BringLoad();
            if (crSt != null) { crSt.Running = true; ShowLamp(crSt); }
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the crane brings its next load ({by})");
        }
        else LetGo(by, now);
    }

    // there it is, on its way down
    private void BringLoad()
    {
        crIs = LoadIs.Comes;
        crDy = Math.Min(11f, crRopeLen - 1.5f);
        crLoad.gameObject.SetActive(true); crSlings.gameObject.SetActive(true);
        SetLoad(true);
        if (crCol != null) crCol.enabled = true;
        if (crEmpty != null) crEmpty.SetActive(false);
    }

    // where it hangs now (crDy over its place; coming down, the hook and rope with it)
    private void SetLoad(bool withHook)
    {
        if (crCanDrive && withHook) { PlaceCrane(true); return; }
        var up = new Vector3(0f, crDy, 0f);
        crLoad.position = crAt + up;
        crSlings.position = crAt + up;
        if (!withHook) return;
        crHook.position = crHookAt + up;
        crRope.localScale = new Vector3(1f, Math.Max(0.02f, (crRopeLen - crDy) / crRopeLen), 1f);
    }

    private bool ShotAtCrane(ShotLine s, float now)
    {
        if (crIs != LoadIs.Hangs && crIs != LoadIs.Comes) return false;
        var up = new Vector3(0f, crDy, 0f);
        Vector3 o = crAt + up, top = crHookAt + up + new Vector3(0f, -0.33f, 0f);
        Vector3 P(float x, float y, float z) => o + crX * x + crZ * z + new Vector3(0f, y, 0f);
        float best = 9f;
        Vector3 at = default;
        for (int i = 0; i < 4; i++)
        {
            float d = LineToStretch(s.From, s.Dir, s.Far, top, P((i & 1) == 0 ? -0.62f : 0.62f, 0.76f, i < 2 ? -0.36f : 0.36f), out var q);
            if (d < best) { best = d; at = q; }
        }
        bool rope = false;
        if (best > 0.05f)
        {
            float d = LineToStretch(s.From, s.Dir, s.Far, crHookAt + up + new Vector3(0f, 0.45f, 0f), crRopeAt, out var q);
            if (d < 0.18f) { best = 0f; at = q; rope = true; }
        }
        if (best > 0.05f) return false;
        if (Physics.Raycast(s.From, s.Dir, out RaycastHit hit, Math.Max(0f, (at - s.From).magnitude - 0.1f), unchecked((int)0xFFFFFDFB), QueryTriggerInteraction.Ignore) && !IsPlayersOwn(hit.collider)) return false;
        for (int i = 0; i < 8; i++) FxBit(1, at, RandomDir() * (1f + 2f * Rand()), 0.3f + 0.3f * Rand(), 0.004f);
        LetGo(rope ? "a shot through its rope" : "a shot through a sling", now);
        return true;
    }

    private void LetGo(string why, float now)
    {
        if (crIs != LoadIs.Hangs && crIs != LoadIs.Comes) return;
        crIs = LoadIs.Falls;
        crV = 0.3f;
        // (owner: "when you let go, it instantly loses momentum and drops straight down, it should drop in the direction its pulling")
        crFallV = crCanDrive ? CrLimit(new Vector3(crSwingV.x, 0f, crSwingV.z), 9f) : default;
        if (crCanDrive && crLift > 0f) crV = -Math.Min(crLift, 3f);
        crFallFrom = crAt;
        crHookDy = crDy;
        if (crPress.Count > 0) DropPressed();
        crWhy = why;
        crDropsSL++; crDropsAll++;
        HazSound(HazardSound.Snap, crAt + new Vector3(0f, crDy + 2f, 0f), 0.8f, 45f);
        if (crCol != null) crCol.enabled = false;                 // (what it meets is pushed down with it, below)
        crSlings.gameObject.SetActive(false);
        var h = (Vector3)crHook.position + new Vector3(0f, -0.33f, 0f);
        if (crEmpty == null) crEmpty = SitePart("Slings empty", h, Quaternion.identity);
        if (crEmpty != null) { crEmpty.transform.position = h; crEmpty.SetActive(true); }
        if (crSt != null) { crSt.Running = false; ShowLamp(crSt); }
        crGround = GroundUnderLoad(0f);
        if (!float.IsFinite(crGround)) crGround = crAt.y - 6.2f;
        while (crSets[crSet].Count < SetSize) if (!MakeBlock(crSet)) break;
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: the crane's load LET GO ({why}): {crAt.y + crDy - LoadLow - crGround:0.0} m to fall, going along at {crFallV.magnitude:0.0} m/s, {crSets[crSet].Count} blocks and bits ready");
    }
    private Vector3 crFallFrom;
    private float crFarthest;

    // the ground under it (the highest of five looks down)
    private float GroundUnderLoad(float above)
    {
        float g = float.NegativeInfinity;
        for (int i = 0; i < 5; i++)
        {
            var from = crAt + new Vector3(0f, crDy - LoadLow + above, 0f) + (i == 0 ? default : crX * ((i & 1) == 0 ? 0.45f : -0.45f) + crZ * (i < 3 ? 0.4f : -0.4f));
            if (Physics.Raycast(from, new Vector3(0f, -1f, 0f), out RaycastHit hit, 40f, SurfacesMask(), QueryTriggerInteraction.Ignore) && !IsLoose(hit)) g = Math.Max(g, hit.point.y);
        }
        return g;
    }

    // falling, it goes on the way it swung, till something stands in its way
    private void FallAlong(float dt)
    {
        if (crFallV.sqrMagnitude < 1e-4f) return;
        var at = new Vector3(crAt.x, crAt.y + crDy, crAt.z);
        var to = at + crFallV * dt;
        crLess = 0f;
        if (LoadHits(to))
        {
            if (LoadHits(at)) crFallV = default;                 // (in something already: straight down)
            else
            {
                bool x = !LoadHits(new Vector3(to.x, at.y, at.z)), z = !x && !LoadHits(new Vector3(at.x, at.y, to.z));
                if (now170 >= crBumpAt) { crBumpAt = now170 + 0.4f; HazSound(HazardSound.Clank, at, Math.Clamp(0.3f + 0.1f * crFallV.magnitude, 0.3f, 0.9f), 32f, 0.6f); }
                to = new Vector3(x ? to.x : at.x, at.y, z ? to.z : at.z);
                crFallV = new Vector3(x ? crFallV.x : -0.15f * crFallV.x, 0f, z ? crFallV.z : -0.15f * crFallV.z);
            }
        }
        if (crFallV.sqrMagnitude < 1e-4f) return;
        crAt = new Vector3(to.x, crAt.y, to.z);
        float g = GroundUnderLoad(0.25f);
        if (float.IsFinite(g)) crGround = g;
    }
    private float now170;

    // one more block of a set, put away until its load comes apart: the pallet (its bottom row still on it), 28 whole, 18 broken, 12 corners
    private bool MakeBlock(int set)
    {
        var list = crSets[set];
        int i = list.Count;
        if (i >= SetSize) return false;
        string part = i == 0 ? "Load pallet" : i <= 28 ? "Block whole" : i <= 46 ? "Block half" : "Block bit";
        var go = SitePart(part, crAt + new Vector3(0f, -200f, 0f), Quaternion.identity, false);
        if (go == null) return false;
        var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
        rb.mass = i == 0 ? 30f : i <= 28 ? 9f : i <= 46 ? 4.5f : 1.2f;
        rb.maxDepenetrationVelocity = 2.5f;
        // its place in the stack: 3 x 5 cells a row, 5 rows over the pallet's, taken in an order that spreads them out
        var cell = default(Vector3);
        if (i > 0)
        {
            int n = (i * 31 + set * 7) % 75;
            int row = n / 15, x = n % 15 / 5, z = n % 5;
            cell = new Vector3((x - 1) * 0.4f, -0.40f + 0.095f + (row + 1) * 0.19f, (z - 2) * 0.2f);
        }
        list.Add(new SiteBlock { Go = go, Rb = rb, Cell = cell, Pallet = i == 0 });
        siteBlockOf[rb.Pointer] = go.transform;
        crSetsMade++;
        if (list.Count == SetSize) FindBlockRenderers(list);      // (149: blood on them)
        return true;
    }

    private bool UnderLoad(Vector3 p, float more)
    {
        var d = p - crAt;
        return MathF.Abs(Dot(d, crX)) < LoadHalfX + more && MathF.Abs(Dot(d, crZ)) < LoadHalfZ + more;
    }

    private void StepCrane(float dt, float now)
    {
        if (crIs == LoadIs.None || crLoad == null || crLoad.WasCollected) return;
        StepCraneDrive(dt, now);                              // (164: moved by hand, swinging on)
        // the next set made ready a block a frame while it hangs there
        if (crIs == LoadIs.Hangs || crIs == LoadIs.Comes) { if (crSets[crSet].Count < SetSize && (Time.frameCount & 1) == 0) MakeBlock(crSet); }
        if (crIs == LoadIs.Comes)
        {
            float v = Math.Clamp(crDy * 1.1f + 0.15f, 0.15f, 2.6f);
            float dy = Math.Max(0f, crDy - v * dt);
            // (164: brought elsewhere, there may be a building under it)
            if (crCanDrive && LoadHits(new Vector3(crAt.x, crBaseY + dy, crAt.z))) crIs = LoadIs.Hangs;
            else crDy = dy;
            if (!crCanDrive) SetLoad(true);
            if (crDy <= 0f) crIs = LoadIs.Hangs;
        }
        else if (crIs == LoadIs.Falls)
        {
            now170 = now;
            FallAlong(dt);
            crV += 9.81f * dt;
            crDy -= crV * dt;
            float bottom = crAt.y + crDy - LoadLow;
            // who is under it goes down with it
            IntPtr own = OwnBody();
            bool thick = false;
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                var ch = b.Chest;
                if (ch == null || !UnderLoad(ch.transform.position, 1.6f)) continue;
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count; i++)
                {
                    var z = parts[i];
                    var rb = z?.Body;
                    if (rb == null || z.Shape == null || !rb.detectCollisions) continue;
                    Vector3 c = rb.worldCenterOfMass;
                    if (!UnderLoad(c, 0.05f) || c.y > bottom + 0.9f) continue;
                    if (Trunkish(RegionOf(z)) && c.y < crGround + 0.5f) thick = true;
                    var bb = z.Shape.bounds;
                    if (bb.max.y < bottom - crV * dt) continue;
                    Vector3 v = rb.linearVelocity;
                    if (v.y > -crV) { rb.linearVelocity = new Vector3(v.x * 0.6f + crFallV.x * 0.4f, -crV, v.z * 0.6f + crFallV.z * 0.4f); rb.WakeUp(); }
                }
            }
            if (bottom <= crGround + (thick ? 0.10f : 0.02f)) { crDy = crGround + (thick ? 0.10f : 0.02f) + LoadLow - crAt.y; LoadLands(now); ShowCrane(); return; }
            SetLoad(false);
        }
        ShowCrane();
        CrushUnder(now);
        KnocksOfBlocks(now);
    }

    // it comes down: who is under it is crushed, the stack flies apart
    private void LoadLands(float now)
    {
        crIs = LoadIs.Gone;
        crLandedAt = now;
        crFarthest = Math.Max(crFarthest, (crAt - crFallFrom).magnitude);
        float speed = crV;
        var mid = new Vector3(crAt.x, crGround, crAt.z);
        crLoad.gameObject.SetActive(false);
        crUnder.Clear();
        IntPtr own = OwnBody();
        int men = 0;
        string who = "";
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null || !UnderLoad(ch.transform.position, 1.6f)) continue;
            var parts = b.Parts;
            int hit = 0;
            bool vital = false;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                var rb = z?.Body;
                if (rb == null || !rb.detectCollisions) continue;
                Vector3 c = rb.worldCenterOfMass;
                if (!UnderLoad(c, 0.03f) || c.y > crGround + 1.0f || c.y < crGround - 0.4f) continue;
                crUnder.Add((b, b.Id, z, rb));
                hit++;
                var r = RegionOf(z);
                bool trunk = Trunkish(r), head = r == BodyRegion.Head;
                vital |= trunk || head;
                // blood and bits squeezed out flat from under it
                var o = new Vector3(c.x - mid.x, 0f, c.z - mid.z);
                var way = Unit((o.magnitude > 0.05f ? Unit(o) : default) + RandomDir() * 0.5f);
                way.y = 0.12f;
                var p = new Vector3(c.x, crGround + 0.06f, c.z);
                HeadBlood(p, Unit(way), 0.9f, trunk ? 34 : head ? 30 : 12, now);
                if (Settings.Gore(Settings.FleshChunks) > 0f)
                    for (int k = 0; k < (trunk ? 6 : head ? 6 : 2); k++)
                    {
                        float a = 6.2832f * Rand();
                        Throw(p, new Vector3(MathF.Cos(a), 0.15f + 0.3f * Rand(), MathF.Sin(a)) * ((1.2f + 2.6f * Rand()) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f)), 0.006f + 0.012f * Rand(), head && Rand() < 0.6f ? (byte)1 : Rand() < 0.25f ? (byte)2 : (byte)0, b.Pointer, b.Id, now);
                    }
                if (trunk || head) NoteSlam(new Vector3(c.x, crGround + 0.01f, c.z), Vector3.up, 24f, rb.Pointer);
                NoteBleeding(p);
            }
            if (hit == 0) continue;
            men++;
            crCrushedSL++;
            who += $"{(who.Length > 0 ? ", " : "")}body {b.Id} ({hit} parts of him)";
            if (vital) { try { if (!b.Dead) b.Kill(); } catch { } }
        }
        if (crUnder.Count > 0) { crCrushTo = now + 1.9f; crPressStep = 0; }
        // what lay there of the load before it: smashed under this one, or shoved aside
        foreach (var q in crSets[1 - crSet])
        {
            if (q.Go == null || q.Go.WasCollected || q.Rb == null || !q.Go.activeSelf) continue;
            Vector3 p = q.Go.transform.position;
            if (UnderLoad(p, 0.12f)) { q.Go.SetActive(false); continue; }
            if (!UnderLoad(p, 0.7f)) continue;
            var o = Unit(new Vector3(p.x - mid.x, 0f, p.z - mid.z));
            q.Rb.linearVelocity = o * (1.2f + 1.8f * Rand()) + new Vector3(0f, 0.8f * Rand(), 0f);
            q.Rb.WakeUp();
        }
        CleanBlocks(crSets[crSet]);
        // the stack: each block from where it lay in it, the outer ones thrown out
        int n = 0;
        foreach (var q in crSets[crSet])
        {
            if (q.Go == null || q.Go.WasCollected || q.Rb == null) continue;
            var c = q.Cell;
            float lift = crUnder.Count > 0 ? 0.16f : 0.02f;
            var p = q.Pallet ? new Vector3(crAt.x, crGround + 0.14f + lift, crAt.z) : new Vector3(crAt.x, crGround + LoadLow + lift, crAt.z) + crX * (c.x * 1.03f) + crZ * (c.z * 1.03f) + new Vector3(0f, c.y, 0f);
            var rot = BasisRotation(crX, Vector3.up, crZ);
            var t = q.Go.transform;
            t.SetPositionAndRotation(p, rot);
            q.Go.SetActive(true);
            q.Knocks = 0; q.LastSpeed = 0f;
            var o = crX * c.x + crZ * c.z;
            float om = o.magnitude;
            var dir = om > 0.05f ? o * (1f / om) : RandomDir();
            float high = Math.Clamp((c.y + 0.4f) / 1.1f, 0f, 1f);
            q.Rb.linearVelocity = q.Pallet ? default : new Vector3(dir.x, 0f, dir.z) * ((0.4f + 2.2f * Rand()) * (0.35f + om * 1.3f)) + crFallV * (0.55f + 0.45f * high) + new Vector3(0f, -1.5f * high + 1.6f * Rand() * (1f - high), 0f);
            q.Rb.angularVelocity = q.Pallet ? default : RandomDir() * (1f + 4f * Rand());
            q.Rb.WakeUp();
            n++;
        }
        // dust rolling out from under it
        for (int i = 0; i < 34; i++)
        {
            float a = 6.2832f * Rand(), o = 0.3f + 0.6f * Rand();
            var d = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            FxBit(3, mid + d * o + new Vector3(0f, 0.05f + 0.5f * Rand(), 0f), d * (0.5f + 1.6f * Rand()) + new Vector3(0f, 0.1f + 0.35f * Rand(), 0f), 1.4f + 1.8f * Rand(), 0.2f + 0.35f * Rand(), crGround);
        }
        for (int i = 0; i < 14; i++) { float a = 6.2832f * Rand(); ThrowGob("Gob", rng.Next(2), mid + new Vector3(MathF.Cos(a) * 0.6f, 0.1f, MathF.Sin(a) * 0.6f), new Vector3(MathF.Cos(a) * (1.5f + 3f * Rand()), 1f + 2.5f * Rand(), MathF.Sin(a) * (1.5f + 3f * Rand())), now); }
        HazSound(HazardSound.Blocks, mid, 1f, 60f, 0.92f + 0.1f * Rand());
        if (crUnder.Count > 0)
        {
            GoreSound(GoreMix.Kind.Burst, mid, 1f, 0.75f);
            GoreSoundLater(0.12f, GoreMix.Kind.Cave, mid, 0.8f, 0.8f);
            // his blood on the blocks that lay on him (149: in their own surface)
            crBloodied = BloodyBlocks(crSets[crSet], crGround);
        }
        Plugin.L.LogInfo($"Sanguine: the crane's load came down at {speed:0.0} m/s ({crWhy}): {(men > 0 ? $"CRUSHED UNDER IT {who}" : "on nobody")}, {n} blocks and bits of it apart{(crUnder.Count > 0 ? $", {crBloodied} patches of his blood on them" : "")}");
    }

    // crushed for a moment longer, so that all of it bursts (the machine-crushing gore goes in steps, FlowCore.Press.cs)
    private void CrushUnder(float now)
    {
        if (crUnder.Count == 0) return;
        if (now > crCrushTo)
        {
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: under the crane's load: {crUnder.Count} parts of him, pressed flat {crFlat} (the game's own flattening), the game's crushing done to {crReal}, colliders made flat {crThin}{(crThinWhy.Length > 0 ? $" (not: {crThinWhy})" : "")}{(crFlatWhy.Length > 0 ? $"; {crFlatWhy}" : "")}");
            crUnder.Clear();
            return;
        }
        // (149) flattened as the hydraulic press does it, in three steps, and the game's own harm of it (bones, bleeding, organs)
        float t = now - crLandedAt;
        if (crPressStep < 6 && t > crPressStep * 0.035f)
        {
            if (crPressStep == 0) { crFlat = crReal = crThin = 0; crFlatWhy = crThinWhy = ""; if (crThinned.Count > 200) crThinned.Clear(); }
            crPressStep++;
            foreach (var u in crUnder) FlattenUnder(u.B, u.Z, u.Rb, crPressStep / 6f, crPressStep % 2 == 0);
        }
        foreach (var u in crUnder)
        {
            try
            {
                if (u.B == null || u.B.WasCollected || u.Z == null || u.Z.WasCollected || u.Rb == null || u.Rb.WasCollected) continue;
                var inj = u.B.Injuries;
                if (inj == null) continue;
                Vector3 c = u.Rb.worldCenterOfMass;
                var at = c + new Vector3(0f, 0.07f, 0f);
                NoteMachineCrush(inj.Pointer, u.Z.Pointer, false, 0.95f, at, Vector3.up, false, 3f, 40000f);
                if (RegionOf(u.Z) != BodyRegion.Head) NoteCrushOpen(inj.Pointer, u.Z.Pointer, false, 0.95f, Vector3.up);
                // (held down under it)
                Vector3 v = u.Rb.linearVelocity;
                u.Rb.linearVelocity = new Vector3(v.x * 0.6f, Math.Min(v.y, 0f), v.z * 0.6f);
            }
            catch { }
        }
    }

    // (149) Owner: "it doesnt squish him enough, I feel like it should do more damage". Only our own gore was done to him before: he kept his shape. Now
    // what the game's press does to a part (read from HumanoidInjuries.CrushShapeIn): HumanoidTissue.Compress with the part's two ends, the way it is
    // pressed from, how wide and how deep; from above only, as his parts still lie on the ground with all their thickness (their colliders keep it).
    private int crPressStep, crFlat, crReal, crBloodied;
    private string crFlatWhy = "";
    // harm: the game's own bones, bleeding and organs of it too (177: not with every small step of a smooth press)
    private void FlattenUnder(RagdollBody b, HitZone z, Rigidbody rb, float share, bool harm = true, Vector3 side = default)
    {
        if (b == null || b.WasCollected || z == null || z.WasCollected || rb == null || rb.WasCollected) return;
        var region = RegionOf(z);
        Vector3 c = rb.worldCenterOfMass;
        try
        {
            var inj = b.Injuries;
            if (inj != null && harm) { inj.MachineCrush(z, false, 0.35f + 0.6f * share, c + new Vector3(0f, 0.07f, 0f), Vector3.up, false, 3f, 40000f, 2f); crReal++; }
        }
        catch (Exception e) { if (crFlatWhy.Length == 0) crFlatWhy = $"the game's crushing: {e.Message}"; }
        finally { InMachine = false; }
        if (share > 0.99f) ThinUnder(z, rb);
        if (region == BodyRegion.Head) return;                    // (crushed flat our way)
        try
        {
            int i = z.Index;
            if (i < 0 || i > 16) return;
            var t = HumanoidTissue.For(b);
            int chain = HumanoidTissue.ChainOf(z);
            if (t == null || chain < 0) return;
            Vector3 rest = t.RestPoint(z, c);
            if (!IsFiniteV(rest)) return;
            Vector2 ax = HumanoidTissue.AxisXZ(chain, rest.y);
            Vector3 e0 = HumanoidTissue.FromRest60(z, new Vector3(ax.x, rest.y, ax.y)), e1 = HumanoidTissue.FromRest60(z, new Vector3(ax.x, rest.y + 0.03f, ax.y));
            if (!IsFiniteV(e0) || !IsFiniteV(e1) || (e1 - e0).sqrMagnitude < 1e-6f) return;
            var way = Unit(e1 - e0);
            float up = 0.12f, down = 0.12f;
            if (z.Shape != null)
            {
                Vector3 pu = z.Shape.ClosestPoint(e0 + way), pd = z.Shape.ClosestPoint(e0 - way);
                up = Math.Clamp(Dot(pu - e0, way), 0.03f, 0.35f);
                down = Math.Clamp(Dot(e0 - pd, way), 0.03f, 0.35f);
            }
            float r = -1f;
            try { r = t.RestRadius47(chain, new Vector3(ax.x + 0.05f, rest.y, ax.y)); } catch { }
            if (!(r > 0.015f && r < 0.4f)) r = Trunkish(region) ? 0.13f : 0.05f;
            // (square to the part: what presses it lies flat on it)
            // (150: standing on its end it is squashed from the side instead: only 1 of 14 parts was pressed at all in the owner's log)
            var from = MathF.Abs(way.y) > 0.75f ? Unit(Cross(way, MathF.Abs(way.x) < 0.7f ? Vector3.right : Vector3.forward)) : Unit(Vector3.up - way * way.y);
            if (side.sqrMagnitude > 0.5f) { var sd = side - way * Dot(side, way); if (sd.sqrMagnitude > 0.1f) from = Unit(sd); }      // (177: rollers squeeze him from their sides)
            float deep = r * (Trunkish(region) ? 1.15f : 1.0f) * share;
            crNone ??= new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            bool did = false;
            for (int k = 0; k < 3 && !did; k++)
            {
                if (k == 1) from = Unit(Cross(way, from));
                if (k == 2) from = Vector3.up;
                did = Compress(b, z, i * 2, e0 + way * up, e0 - way * down, from, r * 2.8f, deep, 1f, from * -1f);
            }
            if (did) { if (share > 0.99f) crFlat++; }
            else if (share > 0.99f && crFlatWhy.Length < 400) crFlatWhy += $"{(crFlatWhy.Length > 0 ? ", " : "the game wouldn't press ")}{z.name} (chain {chain}, along {way.x:0.0} {way.y:0.0} {way.z:0.0}, r {r * 100f:0} cm)";
        }
        catch (Exception e) { if (crFlatWhy.Length == 0) crFlatWhy = $"flattening: {e.Message}"; }
    }
    private Il2CppSystem.Nullable<UnityEngine.Vector3> crNone;

    // the game's own press on a part. (154) By reflection: 0.10.152j has one parameter more, and a call compiled for the other version throws
    private static System.Reflection.MethodInfo compressM;
    private static object[] compressA;
    private bool Compress(RagdollBody b, HitZone z, int key, UnityEngine.Vector3 a, UnityEngine.Vector3 c, UnityEngine.Vector3 outward, float across, float deep, float bruise, UnityEngine.Vector3 way)
    {
        if (compressM == null)
        {
            foreach (var m in typeof(HumanoidTissue).GetMethods()) if (m.Name == "Compress" && m.IsStatic && m.GetParameters().Length >= 12) { compressM = m; break; }
            if (compressM == null) throw new MissingMethodException("HumanoidTissue.Compress");
            var ps = compressM.GetParameters();
            compressA = new object[ps.Length];
            for (int i = 12; i < ps.Length; i++) compressA[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
        }
        var q = compressA;
        q[0] = b; q[1] = z; q[2] = key; q[3] = a; q[4] = c; q[5] = outward; q[6] = across; q[7] = deep; q[8] = bruise; q[9] = crNone; q[10] = null; q[11] = way;
        return (bool)compressM.Invoke(null, q);
    }

    // his part's collider made as flat as he is now, from above (its underside stays where it lies): else the blocks lay on the thickness he had
    private readonly HashSet<IntPtr> crThinned = new();
    private void ThinUnder(HitZone z, Rigidbody rb)
    {
        var sh = z.Shape;
        if (sh == null || sh.WasCollected || !crThinned.Add(sh.Pointer)) return;
        try
        {
            var t = sh.transform;
            Vector3 down = t.InverseTransformDirection(UnityEngine.Vector3.down);
            string kind = sh.GetIl2CppType().Name;
            if (kind == "BoxCollider")
            {
                var b = new BoxCollider(sh.Pointer);
                Vector3 s = b.size, m = b.center;
                float ax = MathF.Abs(down.x), ay = MathF.Abs(down.y), az = MathF.Abs(down.z);
                const float keep = 0.45f;
                if (ax > ay && ax > az) { m = new Vector3(m.x + MathF.Sign(down.x) * s.x * 0.5f * (1f - keep), m.y, m.z); s = new Vector3(s.x * keep, s.y, s.z); }
                else if (ay > az) { m = new Vector3(m.x, m.y + MathF.Sign(down.y) * s.y * 0.5f * (1f - keep), m.z); s = new Vector3(s.x, s.y * keep, s.z); }
                else { m = new Vector3(m.x, m.y, m.z + MathF.Sign(down.z) * s.z * 0.5f * (1f - keep)); s = new Vector3(s.x, s.y, s.z * keep); }
                b.size = s; b.center = m;
            }
            else if (kind == "CapsuleCollider")
            {
                var c = new CapsuleCollider(sh.Pointer);
                float r = c.radius, to = r * 0.55f;
                Vector3 m = c.center;
                c.radius = to;
                c.center = m + down * (r - to);
            }
            else { crThinWhy = kind; return; }
            crThin++;
            rb.WakeUp();
        }
        catch (Exception e) { crThinWhy = e.Message; }
    }
    private int crThin;
    private string crThinWhy = "";

    // blocks knocking against each other and the ground as they come to lie
    private void KnocksOfBlocks(float now)
    {
        if (now - crLandedAt > 6f || now - crLandedAt < 0.12f) return;
        foreach (var q in crSets[crSet])
        {
            if (q.Go == null || q.Go.WasCollected || q.Rb == null || q.Pallet) continue;
            float sp = ((Vector3)q.Rb.linearVelocity).magnitude;
            if (q.LastSpeed - sp > 1.4f && q.Knocks < 2 && now >= crKnockAt)
            {
                q.Knocks++;
                crKnockAt = now + 0.05f;
                HazSound(HazardSound.BlockKnock, q.Go.transform.position, Math.Clamp(0.12f + 0.07f * q.LastSpeed, 0.1f, 0.5f), 24f, 0.85f + 0.35f * Rand());
            }
            q.LastSpeed = sp;
        }
    }

    private string CraneStatus()
    {
        if (crIs == LoadIs.None) return "crane load MISSING";
        string s = $"crane load {(crIs == LoadIs.Hangs ? "hanging" : crIs == LoadIs.Falls ? "falling" : crIs == LoadIs.Gone ? "let go (its remote's right stick brings the next)" : $"coming down, {crDy:0.0} m to go")}; {CraneDriveStatus()}; let go {crDropsSL} (in all {crDropsAll}; swung farthest {crFarthest:0.0} m along as it fell), bodies crushed under it {crCrushedSL}, next ones brought {crLoadsSL}, blocks made {crSetsMade} ({blockRenderers} can take blood, patches laid on them {blockSplatsSL})";
        blockSplatsSL = 0;
        crDropsSL = crCrushedSL = crLoadsSL = 0;
        return s;
    }
}
