using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Flesh chunks (0.6.4). When a wound opens or grows (HumanoidTissue's craters, looked at right after
/// the game adds a round or a blast, else 4x a second), the volume it gained is thrown out as bits of
/// flesh; out of heads also brain and bits of skull. Very hard falls throw some too. Each piece flies
/// on its own arc, and
///  - sticks to a wall or ceiling with a splat, hangs on, slides down leaving a bloody trail in the
///    wall fluid, and mostly drops off again with another splat;
///  - skids over a floor leaving a smear, then lies there and oozes a little.
/// The player walking into one, the mop and the rinse water push them. The oldest go past
/// FleshChunksKept, and all of a body's go with it when it is deleted. Drawn as small meshes of torn
/// muscle, brain and skull (OrganShapes.Lump, made once on a thread of its own), shader Hidden/CarlFlow/Chunk,
/// which presses each flat against what it lies on (_ChunkN).
/// </summary>
internal sealed partial class FlowCore
{
    private enum ChunkState : byte { Fly, Wall, Ceiling, Skid, Rest, Plate }      // (Plate, 116: stuck under a press's plate, going up with it)

    private sealed class FleshBit
    {
        public GameObject Go;
        public MeshFilter Mf;
        public MeshRenderer Mr;
        public ChunkState State;
        public Vector3 P, V, N, SpinAxis, LastLaid, LastLook;
        public Quaternion Rot;
        public float Born, Seed;
        public float Size, Spin, Ml, Hold, Until, Slid, MaxSlide, Pace, PaceUntil, OozeAt, Age;
        public int Oozes, Landings, BodyHits;
        public bool Dropped;                               // has come off a wall: doesn't stick again
        public WallPlane Pl;
        public byte Kind;                                  // 0 flesh, 1 brain, 2 bone, 3 a tooth, 4 a piece of scalp and skull (FlowCore.Torn.cs)
        public Mesh Own;                                   // (4: its own mesh, thrown away with it)
        public Color Skin;
        public float Lo, Hi, Lift;                         // (4: its lowest and highest point); its middle above what it lies on
        public IntPtr Body;                                // the RagdollBody it came out of: goes when that does
        public int Id;                                     // (the game may use the object again for another CARL, with another Id)
        public Transform Holder; public Vector3 Lp; public Quaternion Lr;      // (116) stuck to a press's plate: where on it (its own space)
        public float SqTo; public Vector3 SqMin, SqMax, Kick;      // (113) squeezed out from under a press's plate: flies flat along the gap until out from under it (SqMin/Max: the plate's footprint), then Kick
        public LampLit Lit; public bool Lies;              // (158) the lamps' light on it (FlowCore.Lamps.cs); pressed flat on what it lies on
        public float IceW = 1f, IceAt;                     // (172; 6: a frozen piece) how frozen it is still, when that was last shown
        public bool Quiet;                                 // (140) the grinder's mince: lands without the gore squish (it has its own sounds)
    }

    private struct CraterSeen { public Vector3 Rest; public float R; public int Part; }

    internal static bool WoundsTouched;                    // the game just made or grew a wound (GameHooks.CraterPostfix)
    internal static int CraterHooks, BladeHooks;
    internal static float BladeWoundAt = -9f;              // a blade's cut just booked (GameHooks.BladeSetPostfix)
    internal static bool ChunksOn => self != null && self.ready && !failed && Settings.Gore(Settings.FleshChunks) > 0f;

    private Material chunkMat;
    private readonly List<FleshBit> chunks = new();
    private readonly Stack<FleshBit> chunkPool = new();
    private readonly Dictionary<int, List<CraterSeen>> cratersSeen = new();
    private readonly List<CraterSeen> craterBuf = new();
    private readonly List<(Vector3 P, Vector3 N, float Cc, bool Head, bool Exit, bool Trunk, Vector3 In, HitZone Zone, Vector3 RestP)> burstBuf = new();     // In: the way the shot went in
    // (84) beside each of burstBuf: a blade's cut (the game's Crater.Look.x = 3, IsBlade56), the line it runs along (rest space)
    // and how deep the game makes it
    private readonly List<(bool Cut, Vector3 A, Vector3 B, float Deep)> bladeBuf = new();
    private int bladeLogs;
    private Mesh[] chunkMeshes;
    private GameObject chunkRoot;
    private MaterialPropertyBlock chunkBlock;
    private float cratersReadAt, chunkSoundAt;
    private bool chunksBroken, chunkCamKnown;
    private Vector3 chunkCam;
    private int burstsLogged;
    private float bladeCcSinceLog;                             // cc of blade cuts left out of the bits thrown (status: GashStatus)
    private int chunksThrownSinceLog, chunksStuckSinceLog, chunksSlidSinceLog, chunksDroppedSinceLog, woundBurstsSinceLog, chunksGoneSinceLog, chunksOffBodiesSinceLog;
    private float bodiesCheckedAt;
    private readonly HashSet<(IntPtr, int)> bodiesHere = new();
    private readonly OrganShape[] chunkShapes = new OrganShape[OrganShapes.Lumps];
    private System.Threading.Thread chunkThread;
    private volatile string chunkShapeError;

    private float blowWatchTo = -1f;                          // a blow on a head: the cut the game books for it is looked for every frame till then

    private void UpdateChunks(float dt, float now)
    {
        if (skullHits.Count > 0) blowWatchTo = now + 0.5f;
        // (a blade went in: its cut comes over a few frames of the swing, each looked at in its own frame)
        if (now - BladeWoundAt < 0.1f && now >= BladeWoundAt) blowWatchTo = Math.Max(blowWatchTo, now + 0.35f);
        if (now - BodyBlowAt < 0.1f && now >= BodyBlowAt) blowWatchTo = Math.Max(blowWatchTo, now + 0.5f);
        NewExplosions(now);
        if (chunksBroken || chunkMat == null) return;
        try
        {
            ShapeChunks();
            float amount = Math.Clamp(Settings.Gore(Settings.FleshChunks), 0f, 3f);
            if ((amount > 0f || OrgansOn || BlastSprayK > 0f || HeadsOn || LimbsK > 0f || OpenK > 0f) && (WoundsTouched || now >= cratersReadAt || skullHits.Count > 0 || (now < blowWatchTo && now > blowWatchTo - 1f)))
            {
                WoundsTouched = false;
                cratersReadAt = now + 0.25f;
                LookForNewWounds(amount, now);
            }
            if (chunks.Count == 0) { chunkCamKnown = false; return; }
            ChunksOfGoneBodies(now);
            Shader.SetGlobalVector(Id("_CFChunkT"), new Vector4(now, Math.Max(20f, Settings.OxidiseTime()), 0f, 0f));
            if (dt <= 0f) return;
            KickChunks(dt, now);
            dt = Math.Min(dt, 0.05f);
            for (int i = 0; i < chunks.Count; i++) StepChunk(chunks[i], dt, now);
            int keep = Math.Clamp(Settings.FleshChunksKept.Value, 10, 600);
            while (chunks.Count > keep) { PutAway(chunks[0]); chunks.RemoveAt(0); }
        }
        catch (Exception e)
        {
            chunksBroken = true;
            ClearChunks();
            Plugin.L.LogWarning($"Sanguine: flesh chunks turned off: {e}");
        }
    }

    // A CARL deleted from the level takes the flesh that came out of him along (looked at 4x a second).
    private void ChunksOfGoneBodies(float now)
    {
        if (now >= bodiesCheckedAt && now - bodiesCheckedAt < 0.25f) return;
        bodiesCheckedAt = now;
        ListBodiesHere();
        for (int i = chunks.Count - 1; i >= 0; i--)
        {
            if (chunks[i].Body == IntPtr.Zero || bodiesHere.Contains((chunks[i].Body, chunks[i].Id))) continue;
            PutAway(chunks[i]);
            chunks.RemoveAt(i);
            chunksGoneSinceLog++;
        }
    }

    // the bodies still on the level (`bodies` is listed once a second: one deleted since doesn't count)
    private void ListBodiesHere()
    {
        bodiesHere.Clear();
        foreach (var b in bodies)
        {
            try { if (b != null && !b.WasCollected && b.gameObject.activeInHierarchy) bodiesHere.Add((b.Pointer, b.Id)); }
            catch { /* being deleted */ }
        }
    }

    // the body nearest p (none within `within` m: zero)
    private (IntPtr, int) BodyNear(Vector3 p, float within)
    {
        var best = (IntPtr.Zero, 0);
        float bd = within * within;
        foreach (var b in bodies)
        {
            try
            {
                if (b == null || b.WasCollected) continue;
                var pelvis = b.Pelvis;
                var chest = b.Chest;
                var head = b.Head;
                if (pelvis != null) Nearer(pelvis.transform.position, b);
                if (chest != null) Nearer(chest.transform.position, b);
                if (head != null) Nearer(head.transform.position, b);
            }
            catch { }
        }
        return best;

        void Nearer(Vector3 q, RagdollBody b)
        {
            float d = (q - p).sqrMagnitude;
            if (d < bd) { bd = d; best = (b.Pointer, b.Id); }
        }
    }

    // ---------------------------------------------------------------- where they come from

    private readonly HashSet<int> bodiesWatched = new();
    private float woundsWatchFrom = -1f;

    private void LookForNewWounds(float amount, float now)
    {
        if (woundsWatchFrom < 0f) woundsWatchFrom = now;
        // (166: one body's trouble is his alone: an error on the operating table had switched every wound of ours off)
        for (int bi = 0; bi < bodies.Count; bi++)
            try { LookForWoundsOn(bodies[bi], amount, now); }
            catch (Exception e) { if (woundErrors++ < 3) Plugin.L.LogWarning($"Sanguine: a body's new wounds: {e}"); }
        if (cratersSeen.Count > 64) cratersSeen.Clear();
    }
    private int woundErrors, dentsLeftSinceLog;
    private readonly Dictionary<int, int> dentChanges = new();                    // body -> how often holding its dents changed any of the game's wounds
    private readonly Dictionary<int, (long Sig, int Changes)> dentBackSeen = new();
    private void LookForWoundsOn(RagdollBody b, float amount, float now)
    {
        {
            if (b == null || b.WasCollected) return;
            int id = b.Id;
            bool known = cratersSeen.TryGetValue(id, out var seen);
            if (!known) cratersSeen[id] = seen = new List<CraterSeen>();
            // (one never seen before, a while after the level began: spawned and shot at once, his wounds are new ones)
            if (!known && bodiesWatched.Add(id) && woundsWatchFrom >= 0f && now - woundsWatchFrom > 3f) known = true;
            // (or shot just now, whenever the level began)
            if (!known && roundAt.TryGetValue(b.Pointer, out float shotAt) && now - shotAt < 1.5f && now >= shotAt) known = true;
            var t = HumanoidTissue.Of(b);
            var items = GameWounds.Of(t);
            if (!items.There) return;
            int n = items.Count;
            craterBuf.Clear();
            burstBuf.Clear();
            bladeBuf.Clear();
            float cc = 0f;
            bool putBack = false;
            long backSig = 17;
            for (int i = 0; i < n; i++)
            {
                var c = items[i];
                float r = c.Radius;
                if (!(r > 0.003f && r < 0.4f)) continue;
                Vector3 rest = c.Rest, rn = c.Normal;
                craterBuf.Add(new CraterSeen { Rest = rest, R = r, Part = c.Part });
                if (!known) continue;                              // wounds he came with
                if (PutBack(id, rest, r)) { putBack = true; backSig = backSig * 31 + i * 7919L + BitConverter.SingleToInt32Bits(r); continue; }      // (one we made smaller, as it was again: FlowCore.Open.Dent.cs)
                float was = 0f;
                foreach (var s in seen)
                {
                    float reach = Math.Max(Math.Max(s.R, r), 0.015f);
                    if (s.Part == c.Part && (s.Rest - rest).sqrMagnitude < reach * reach) was = Math.Max(was, s.R);
                }
                if (r < was + 0.001f) continue;
                float gained = 2.09f * (r * r * r - was * was * was) * 1e6f;      // half a ball, in cc
                bool cut = c.Look.x > 2.5f && c.Look.x < 3.5f;
                if (gained < 0.5f && !cut) continue;
                if (cut) gained = Math.Max(gained, 0.5f);
                var zone = ZoneFor(b, c);
                if (zone == null) continue;
                Vector3 p = HumanoidTissue.FromRest60(zone, rest);
                Vector3 o = HumanoidTissue.FromRest60(zone, rest + rn * 0.05f);
                var nw = o - p;
                if (!IsFiniteV(p) || !IsFiniteV(nw) || nw.sqrMagnitude < 1e-8f) continue;
                nw = nw.normalized;
                Vector3 way = (Vector3)HumanoidTissue.FromRest60(zone, rest + (Vector3)c.Axis * 0.05f) - p;
                float into = IsFiniteV(way) && way.sqrMagnitude > 1e-6f ? Dot(Unit(way), nw) : 0f;
                way = MathF.Abs(into) > 0.2f ? Unit(way) * (into > 0f ? -1f : 1f) : nw * -1f;
                var region = zone.Region;
                burstBuf.Add((p, nw, gained, region == BodyRegion.Head, c.Exit, region == BodyRegion.Chest || region == BodyRegion.Pelvis, way, zone, rest));
                bladeBuf.Add(cut ? BladeLine(c, rest, r, id, zone) : (false, rest, rest, 0f));
                cc += gained;
            }
            seen.Clear();
            seen.AddRange(craterBuf);
            // (182: looked at and left as it is the last time, it isn't one put back: another of his wounds lies within 2 mm of one we made smaller. All of
            // his holes were gone through again at every look for it, a thousand times in 5 s with nothing to do: the lag of shooting his head)
            int dc = dentChanges.TryGetValue(id, out int dcv) ? dcv : 0;
            if (!putBack) dentBackSeen.Remove(id);
            else if (dentBackSeen.TryGetValue(id, out var bs) && bs.Sig == backSig && bs.Changes == dc) { putBack = false; dentsLeftSinceLog++; }
            else dentBackSeen[id] = (backSig, dc);
            if (putBack)
            {
                dentsPutBackSinceLog++;
                foreach (var o in opens) if (o.Id == id && o.Body == b.Pointer && o.Rim != null) o.Hold = true;
                // (112: one of the game's cuts we made small (a machine's, a split, a fall's, a hammer's) put back as it was: small again)
                if (crushed.TryGetValue(id, out var cq) && cq.Quiet.Count > 0) { Requiet(t, cq); requietSinceLog++; }
            }
            if (burstBuf.Count == 0) return;
            OurMaps.WoundedAt = now;
            if (colds.Count > 0) { FrozenWounds(b, now); if (burstBuf.Count == 0) return; }      // (172)
            if (rims.Count > 0)
            {
                foreach (var w in burstBuf) BloodyRims(w.P, w.Cc);
                foreach (var q in rims) if (q.Id == id && q.Body == b.Pointer) { SmoothWounds(b, id, now); break; }
            }
            // (a blade's cut isn't flesh blown out: no bits thrown, no organs worn, no spray. Owner: sawing his head off "sends tons
            // of bits flying everywhere, which it shouldn't, as it's cutting him")
            float bladeCc = 0f;
            for (int i = 0; i < bladeBuf.Count && i < burstBuf.Count; i++) if (bladeBuf[i].Cut) bladeCc += burstBuf[i].Cc;
            if (bladeCc < cc - 0.01f && !InBlast(b, id, now))
                try { OrgansStruck(b, id); }
                catch (Exception e) { if (organErrors++ < 3) Plugin.L.LogWarning($"Sanguine: organs on a shot's path: {e.Message}"); }
            cc -= bladeCc;
            if (bladeCc > 0f) bladeCcSinceLog += bladeCc;
            if (TakeBlast(b, id, cc, now)) return;         // (158: an explosion's: all of it one thing, FlowCore.Grenade.cs)
            BlastSpray(id, cc, now);
            if (HeadsOn) try { HeadShot(b, id, now); } catch (Exception e) { HeadsFail(e); }
            if (LimbsK > 0f && !limbsBroken) try { LimbShot(b, id, now); } catch (Exception e) { LimbsFail(e); }
            int had = burstBuf.Count;
            if (OpenK > 0f && !opensBroken) try { OpenShot(b, id, now); } catch (Exception e) { OpensFail(e); }
            // (166: it may have taken wounds out that aren't flesh thrown about: the surgeon's, a steel bar's)
            if (burstBuf.Count < had)
            {
                cc = 0f;
                for (int i = 0; i < burstBuf.Count; i++) if (i >= bladeBuf.Count || !bladeBuf[i].Cut) cc += burstBuf[i].Cc;
            }
            if (amount > 0f && cc > 0.4f && burstBuf.Count > 0) Burst(id, b.Pointer, cc, amount, now);
        }
    }

    // The flesh one hit took out, thrown out of the wounds it made: the more, the bigger they are.
    // A pistol round's small hole mostly throws nothing, a rifle a bit or two, a shotgun a handful.
    private void Burst(int body, IntPtr bodyPtr, float cc, float amount, float now)
    {
        float want = 0f;
        bool head = false;
        foreach (var w in burstBuf) head |= w.Head;
        want = MathF.Pow(cc / 14f, 0.8f) * (head ? 1.7f : 1f) * amount;
        int n = Math.Min((int)(want + Rand()), (int)(16 * Math.Max(1f, amount)));
        if (Settings.DebugLog.Value && burstsLogged < 12)
        {
            burstsLogged++;
            Plugin.L.LogInfo($"Sanguine: body {body} wounded: {burstBuf.Count} wounds new or grown, {cc:0.#} cc of flesh{(head ? " (head)" : "")} -> {n} chunks");
        }
        if (n <= 0) return;
        woundBurstsSinceLog++;
        float each = Math.Max(1.5f, cc * 0.7f / n);
        bool empty = head && insides.TryGetValue(body, out var inside) && inside.Has(OrganKind.Brain);     // no brain left in it
        for (int i = 0; i < n; i++)
        {
            // out of one of them, the bigger the likelier
            float pick = Rand() * cc;
            var w = burstBuf[burstBuf.Count - 1];
            foreach (var q in burstBuf) { pick -= q.Cc; if (pick <= 0f) { w = q; break; } }
            float size = MathF.Pow(each * 1e-6f * 0.239f, 1f / 3f) * (0.5f + 0.75f * Rand());     // a ball's radius
            byte kind = 0;
            if (w.Head) { float k = Rand(); kind = k < 0.55f ? (empty ? (byte)0 : (byte)1) : k < 0.72f ? (byte)2 : (byte)0; }
            // it comes out and drops close by: most within a metre, a few out of exits ~2 m off
            // (was 2-11 m/s: pieces landed all over the room, owner's test)
            float r = Rand(), far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
            float speed = ((w.Exit ? 0.9f : 0.5f) + (w.Exit ? 2.2f : 1.4f) * r * r + Math.Min(cc / 400f, 0.7f)) * far;
            var v = Unit(w.N + RandomDir() * 0.65f) * speed;
            v.y += (0.2f + 0.6f * Rand()) * Math.Min(far, 1.5f);
            Throw(w.P + w.N * 0.02f, v, size, kind, bodyPtr, body, now);
        }
    }

    // a body hitting the ground very hard (FlowCore.Slams.cs; k 0 at ~5 m, 1 at ~45 m)
    private void SlamChunks(Vector3 p, Vector3 n, float k)
    {
        float amount = Math.Clamp(Settings.Gore(Settings.FleshChunks), 0f, 3f);
        if (chunksBroken || chunkMat == null || amount <= 0f || k < 0.3f) return;
        int count = Math.Min((int)((k - 0.25f) * 16f * amount + Rand()), 30);
        var (body, id) = count > 0 ? BodyNear(p, 2f) : (IntPtr.Zero, 0);
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 4f);
        for (int i = 0; i < count; i++)
        {
            var side = RandomDir();
            side = side - n * Dot(side, n);
            var v = (side * (0.5f + 1.7f * Rand()) + n * (0.7f + 1.5f * Rand())) * ((0.6f + 0.5f * k) * far);
            float f = Rand();
            Throw(p + n * 0.06f + side * 0.08f, v, 0.006f + 0.014f * Rand() * Rand(), f < 0.12f ? (byte)2 : f < 0.22f ? (byte)1 : (byte)0, body, id, Time.time);
        }
    }

    private Vector3 RandomDir()
    {
        var d = new Vector3(Rand() * 2f - 1f, Rand() * 2f - 1f, Rand() * 2f - 1f);
        return d.sqrMagnitude > 1e-4f ? Unit(d) : Vector3.up;
    }

    private FleshBit Throw(Vector3 p, Vector3 v, float size, byte kind, IntPtr body, int id, float now, float most = 0.028f)
    {
        int shape = OrganShapes.LumpFor(kind, rng);
        if (chunkMat == null || chunksBroken || chunkMeshes[shape] == null) return null;
        if (kind == 2) size *= 0.75f;
        size = Math.Clamp(size, 0.004f, most);
        var c = chunkPool.Count > 0 ? chunkPool.Pop() : NewChunk();
        c.SpinAxis = RandomDir();
        c.Spin = 300f + 900f * Rand();
        c.Rot = Quaternion.AngleAxis(Rand() * 360f, c.SpinAxis);
        c.Lift = size * 0.35f;
        c.Mf.sharedMesh = chunkMeshes[shape];
        c.Mr.sharedMaterial = chunkMat;
        Launch(c, p, v, size, kind, body, id, now);
        return c;
    }

    // a piece of a head blown open: scalp on skull, in its own mesh (1 across its radius)
    private FleshBit ThrowShard(TornHead.Part m, Vector3 p, Quaternion rot, Vector3 v, Tear t, float now)
    {
        if (tornMat == null || chunkMat == null || chunksBroken) return null;
        var c = chunkPool.Count > 0 ? chunkPool.Pop() : NewChunk();
        c.SpinAxis = RandomDir();
        c.Spin = 200f + 700f * Rand();
        c.Rot = rot;
        c.Own = PartMesh(m);
        c.Lo = m.Lo;
        c.Hi = m.Hi;
        c.Lift = m.R * 0.3f;
        c.Skin = t.Skin;
        c.Mf.sharedMesh = c.Own;
        c.Mr.sharedMaterial = tornMat;
        Launch(c, p, v, m.R, 4, t.B.Pointer, t.Id, now);
        return c;
    }

    private void Launch(FleshBit c, Vector3 p, Vector3 v, float size, byte kind, IntPtr body, int id, float now)
    {
        c.Kind = kind;
        c.IceW = 1f; c.IceAt = 0f;
        c.SqTo = 0f;
        c.Quiet = false;
        c.Body = body;
        c.Id = id;
        c.Size = size;
        c.P = p;
        c.V = v;
        c.State = ChunkState.Fly;
        c.Ml = Math.Clamp(size * 260f, 0.8f, 6f) * (kind == 2 ? 0.4f : kind == 3 ? 0.05f : 1f);      // blood it carries
        c.Age = 0f;
        c.Landings = 0;
        c.Oozes = 0;
        c.Dropped = false;
        c.Pl = null;
        c.Seed = (float)rng.NextDouble() * 20f;
        c.Born = now;
        c.N = default;
        c.Lit = default;
        if (kind != 4 && chunksStill && lamps.Count > 0) Relight(p, default, ref c.Lit);
        ChunkLook(c, false);
        if (drawLayer >= 0) c.Go.layer = drawLayer;
        c.Go.transform.localScale = new Vector3(size, size, size);
        Place(c);
        c.Go.SetActive(true);
        chunks.Add(c);
        chunksThrownSinceLog++;
    }

    // lies: pressed flat against what is under it, 0.35 of its size from its middle
    private void ChunkLook(FleshBit c, bool lies)
    {
        if (c.Kind == 4) { TornLook(c.Mr, c.Seed, c.Size * 100f, c.Born, c.Skin, default); return; }
        if (c.Kind == 6) lies = false;                       // (172: a frozen piece isn't pressed flat on what it lies on)
        c.Lies = lies;
        chunkBlock ??= new MaterialPropertyBlock();
        LampBlock(chunkBlock, c.Lit);
        chunkBlock.SetVector(Id("_Chunk"), new Vector4(c.Kind, c.Seed, c.Born, c.Size));
        if (c.Kind == 6) { c.IceW = Math.Clamp(1f - (Time.time - c.Born - 9f) / 24f, 0f, 1f); chunkBlock.SetVector(Id("_ChunkSkin"), new Vector4(c.Skin.r, c.Skin.g, c.Skin.b, c.IceW)); }
        chunkBlock.SetVector(Id("_ChunkN"), lies ? new Vector4(c.N.x, c.N.y, c.N.z, c.Size * -0.35f) : new Vector4(0f, 0f, 0f, 0f));
        c.Mr.SetPropertyBlock(chunkBlock);
    }

    private static void Place(FleshBit c) => c.Go.transform.SetPositionAndRotation(c.P, c.Rot);

    private void PutAway(FleshBit c)
    {
        if (c.Go != null) c.Go.SetActive(false);
        if (c.Own != null) { UnityEngine.Object.Destroy(c.Own); c.Own = null; }
        if (chunkPool.Count < 200) chunkPool.Push(c);
        else if (c.Go != null) UnityEngine.Object.Destroy(c.Go);
    }

    // ---------------------------------------------------------------- one piece, one frame

    private void StepChunk(FleshBit c, float dt, float now)
    {
        c.Age += dt;
        if (c.Kind == 6 && c.IceW > 0f && now - c.Born > 9f && now - c.IceAt > 0.8f) { c.IceAt = now; ChunkLook(c, false); if (c.IceW is > 0f and < 0.5f && Rand() < 0.25f && c.State == ChunkState.Rest) BleedChunk(c, c.P - c.N * c.Lift, 0.02f + c.Size, Vector3.zero); }
        switch (c.State)
        {
            case ChunkState.Fly: StepFlying(c, dt, now); break;
            case ChunkState.Wall: StepOnWall(c, dt, now); break;
            case ChunkState.Ceiling: if (now >= c.Until) LetGo(c, new Vector3(0f, -0.1f, 0f)); break;
            case ChunkState.Plate: StepOnPlate(c, now); break;
            case ChunkState.Skid: StepSkid(c, dt, now); break;
            case ChunkState.Rest:
                // oozes for a few seconds
                if (c.Oozes > 0 && now >= c.OozeAt)
                {
                    c.Oozes--;
                    c.OozeAt = now + 0.6f + 1.2f * Rand();
                    BleedChunk(c, c.P - c.N * (c.Lift * 0.85f), c.Ml * 0.025f, Vector3.zero);
                }
                break;
        }
    }

    // Blood off a piece lying on a floor: a few small drops beside it, unevenly, and a lick the way it came. (Laid
    // under its middle each time, they ran together into a neat round pool with the piece in the middle of it.)
    private void BleedChunk(FleshBit c, Vector3 at, float ml, Vector3 v)
    {
        if (ml < 0.004f) return;
        var along = new Vector3(v.x, 0f, v.z);
        float go = along.magnitude;
        if (go > 0.4f)
        {
            along = along / go;
            float len = Math.Min(0.012f + go * 0.018f, 0.07f);
            var from = at + along * (c.Size * 0.5f) + new Vector3(along.z, 0f, -along.x) * ((Rand() - 0.5f) * c.Size);
            SmearLine(from, from + along * len + new Vector3(along.z, 0f, -along.x) * ((Rand() - 0.5f) * len * 0.5f), ml * 0.4f, 0.0025f + 0.002f * Rand());
            ml *= 0.6f;
        }
        int n = ml < 0.06f ? 1 : 2 + rng.Next(3);
        float turn = Rand() * 6.283f, sum = 0f;
        Span<float> share = stackalloc float[4];
        for (int i = 0; i < n; i++) sum += share[i] = 0.15f + Rand() * Rand();
        for (int i = 0; i < n; i++)
        {
            turn += 0.9f + 1.9f * Rand();
            float out0 = c.Size * (0.5f + 1.3f * Rand());
            Route(at + new Vector3(MathF.Cos(turn) * out0, 0f, MathF.Sin(turn) * out0), ml * share[i] / sum, 0f, 0.0025f + 0.003f * Rand());
        }
    }

    private void StepFlying(FleshBit c, float dt, float now)
    {
        // (113) squeezed out between a press's plates: along the gap, no fall, the plates not in its way, until it is out from under the
        // plate; then it flies on (owner: the brain "gets blocked by the press, which keeps it from flying out")
        if (c.SqTo > 0f)
        {
            bool under = c.P.x > c.SqMin.x && c.P.x < c.SqMax.x && c.P.z > c.SqMin.z && c.P.z < c.SqMax.z;
            if (now < c.SqTo && under)
            {
                c.P += c.V * dt;
                c.Rot = Quaternion.AngleAxis(c.Spin * dt, c.SpinAxis) * c.Rot;
                Place(c);
                return;
            }
            c.SqTo = 0f;
            // (114: only once it is out from under it. Kicked up while still under the plate it flew into it and fell back: in the owner's test 35 of
            // 66 got out, owner: the brain "still seems to be blocked by the press")
            if (!under) { c.V += c.Kick; squeezedOutFromUnderSinceLog++; } else squeezedStuckSinceLog++;
        }
        c.V.y -= 9.81f * dt;
        var step = c.V * dt;
        float L = step.magnitude;
        if (c.Age > 12f || c.P.y < -500f) { c.State = ChunkState.Rest; c.Oozes = 0; return; }      // off the level
        if (L < 1e-6f) return;
        // (bodies too, once it is out of the one it came from: owner, head gore "clips into him". It never rests on one, he
        // moves: it glances off, and after a few it falls through to what is under him)
        int mask = SurfacesMask(), bl = BloodDroplets.BodyLayer;
        bool bodies = bl >= 0 && bl < 32 && c.Age > 0.12f && c.BodyHits < 3;
        if (bodies) mask |= 1 << bl;
        bool met = Physics.Raycast(c.P, step / L, out RaycastHit hit, L + c.Size * 0.4f, mask, QueryTriggerInteraction.Ignore);
        // (114: a press's plate never stops it: what was squeezed out from under it went up into its side and fell back)
        if (met && platensKnown && IsPlaten(hit.collider?.attachedRigidbody)) { met = false; platenPassedSinceLog++; }
        if (!met)
        {
            c.P += step;
            c.Rot = Quaternion.AngleAxis(c.Spin * dt, c.SpinAxis) * c.Rot;
            Place(c);
            return;
        }
        Vector3 at = SnowFloor(hit.point), n = hit.normal;
        float speed = c.V.magnitude, into = -Dot(c.V, n);
        if (into <= 0f) { c.P += step; Place(c); return; }         // leaving it already
        if (bodies && hit.collider != null && hit.collider.gameObject.layer == bl)
        {
            c.BodyHits++;
            c.P = at + n * (c.Lift + c.Size * 0.3f);
            c.V = (c.V + n * into) * 0.55f + n * (into * 0.2f + 0.25f);
            c.Spin *= 0.7f;
            if (into > 1.2f && c.Kind != 3 && !c.Quiet) ChunkSound(at, Math.Clamp(0.12f + c.Size * 12f, 0.12f, 0.4f) * Math.Clamp(into / 4f, 0.3f, 1f), now);
            chunksOffBodiesSinceLog++;
            Place(c);
            return;
        }
        c.P = at + n * c.Lift;
        c.N = n;
        c.Landings++;
        if (c.Kind == 3) { ToothLands(c, at, n, into, now); return; }
        if (c.Kind == 6) { IceLands(c, at, n, into, now); return; }

        if (n.y > 0.6f)
        {
            // onto a floor: a splat, then it skids on the way it was going
            float ml = c.Ml * (c.Dropped ? 0.25f : 0.14f) / c.Landings;
            float left = ml;
            if (into > 2.5f) left -= FallSplash(at, ml, into, c.Size * 1.2f, 0f);
            BleedChunk(c, at, left, c.V);
            if (!c.Quiet) ChunkSound(at, Math.Clamp(0.15f + c.Size * 18f, 0.15f, 0.6f) * Math.Clamp(into / 4f, 0.3f, 1.2f), now);
            c.V = (c.V + n * into) * 0.45f;
            if (into > 3.5f && c.Landings < 3)                     // meat hardly bounces
            {
                c.V += n * (into * 0.14f);
                c.Spin *= 0.6f;
                Place(c);
                return;
            }
            c.State = ChunkState.Skid;
            c.LastLaid = c.P;
            c.LastLook = c.P;
            LieOn(c, n);
            return;
        }

        bool ceiling = n.y < -0.4f;
        bool sticks = !c.Dropped && c.Kind != 2 && into > 0.5f && (c.Kind == 4 ? !ceiling && Rand() < 0.35f : ceiling ? Rand() < 0.6f : Rand() < 0.9f);
        if (!sticks)
        {
            // glances off it
            c.V = (c.V + n * into) * 0.6f + n * (into * 0.12f + 0.15f);
            if (into > 1f) WallSplat(c, at, n, 0.15f);
            Place(c);
            return;
        }
        var pl = WallSplat(c, at, n, 0.3f);
        for (int i = 0; i < 3 && into > 1.6f; i++)                   // blood thrown off as it slaps on
        {
            float d = 0.0015f + 0.002f * Rand();
            Droplets.Launch(at + n * 0.02f, Unit(n + RandomDir() * 1.1f) * (0.8f + 1.8f * Rand()), d, BloodDroplets.Kind.Spray, 0.01f + 0.04f * Rand());
        }
        if (!c.Quiet) ChunkSound(at, Math.Clamp(0.2f + c.Size * 20f, 0.2f, 0.7f), now);
        chunksStuckSinceLog++;
        c.V = Vector3.zero;
        LieOn(c, n);
        if (ceiling || pl == null)
        {
            c.State = ChunkState.Ceiling;
            c.Until = now + (ceiling ? 0.6f + 6f * Rand() * Rand() : 0.3f);
            return;
        }
        c.State = ChunkState.Wall;
        c.Pl = pl;
        c.Hold = now + 0.2f + 3.5f * Rand() * Rand();              // hangs on a moment before it starts to slide
        c.MaxSlide = 0.15f + 1.6f * Rand();
        c.Slid = 0f;
        c.Pace = 0f;
        c.PaceUntil = 0f;
        c.Until = now + 25f;
        c.LastLaid = c.LastLook = c.P;
    }

    // a tooth: small, hard and dry, it skips over a floor with a tick and a red speck, and lies there
    private void ToothLands(FleshBit c, Vector3 at, Vector3 n, float into, float now)
    {
        if (into > 0.45f) TickSound(at, Math.Clamp(into * 0.19f, 0.08f, 0.7f), n.y > 0.6f ? 1f : 1.12f, now);
        if (c.Landings <= 2 && n.y > 0.6f) Route(at, 0.008f + 0.015f * Rand(), 0f, 0.0022f);
        if (n.y <= 0.6f || (into > 0.45f && c.Landings < 9))
        {
            float up = n.y > 0.6f ? 0.28f + 0.22f * Rand() : 0.35f;
            c.V = (c.V + n * into) * (0.6f + 0.2f * Rand()) + n * (into * up + (n.y > 0.6f ? 0f : 0.1f)) + RandomDir() * (into * 0.12f);
            c.SpinAxis = RandomDir();
            c.Spin *= 0.8f;
            Place(c);
            return;
        }
        c.V = (c.V + n * into) * 0.5f;
        c.State = ChunkState.Skid;
        // its last small hops, too small to fly: a rattle
        if (Rand() < 0.75f) GoreSound(GoreMix.Kind.Settle, at, 0.16f + 0.1f * Rand(), 0.9f + 0.25f * Rand());
        c.Oozes = 0;
        c.LastLaid = c.LastLook = c.P;
        LieOn(c, n);
    }

    // pressed flat against what it landed on
    private void LieOn(FleshBit c, Vector3 n)
    {
        c.N = n;
        if (c.Kind == 4)
        {
            // on whichever side it came down
            Vector3 y = c.Rot * UnityEngine.Vector3.up;
            bool over = Dot(y, n) < 0f;
            c.Rot = Quaternion.FromToRotation(y, over ? n * -1f : n) * c.Rot;
            float lift = Math.Max(0.002f, (over ? c.Hi : -c.Lo) * c.Size - 0.002f);
            c.P += n * (lift - c.Lift);
            c.Lift = lift;
        }
        else c.Rot = Quaternion.FromToRotation(UnityEngine.Vector3.up, n) * Quaternion.AngleAxis(Rand() * 360f, UnityEngine.Vector3.up);
        ChunkLook(c, true);
        Place(c);
    }

    // its blood where it hit a wall or ceiling (with the walls' fluid on); returns that plane
    private WallPlane WallSplat(FleshBit c, Vector3 at, Vector3 n, float share)
    {
        bool on = n.y < -0.4f ? Settings.Blood(Settings.CeilingBlood) : Settings.Blood(Settings.WallBlood);
        if (!on) return null;
        var pl = PlaneFor(at, n);
        if (pl == null) return null;
        RouteWall(pl, at, c.Ml * share);
        float r = c.Size * 1.6f;
        for (int i = 0; i < 3; i++)
            RouteWall(pl, at + pl.U * ((Rand() - 0.5f) * 2f * r) + pl.V * ((Rand() - 0.5f) * 2f * r), c.Ml * share * 0.15f);
        return pl;
    }

    private void LetGo(FleshBit c, Vector3 v)
    {
        c.State = ChunkState.Fly;
        c.Dropped = true;
        c.Landings = 0;
        c.Age = 0f;
        c.V = v;
        c.Spin = 120f + 200f * Rand();
        c.P += c.N * 0.015f;
        ChunkLook(c, false);
        chunksDroppedSinceLog++;
    }

    // Slides down in fits and starts, leaving blood behind; most come off in the end, some stay.
    private void StepOnWall(FleshBit c, float dt, float now)
    {
        if (now < c.Hold) return;
        if (c.Slid >= c.MaxSlide || now > c.Until)
        {
            if (Rand() < 0.65f) LetGo(c, c.N * 0.25f);
            else { c.State = ChunkState.Rest; c.Oozes = 0; }
            return;
        }
        if (now >= c.PaceUntil)
        {
            c.PaceUntil = now + 0.15f + 0.7f * Rand();
            c.Pace = Rand() < 0.22f ? 0f : 0.02f + 0.16f * Rand() * Rand() + c.Slid * 0.04f;
        }
        if (c.Pace <= 0f) return;
        var n = c.N;
        var down = Unit(new Vector3(n.x * n.y, n.y * n.y - 1f, n.z * n.y));     // straight down, in the wall
        float move = c.Pace * dt;
        c.P += down * move + Vector3.Cross(n, down) * (move * 0.35f * MathF.Sin(c.Slid * 23f + c.Size * 900f));
        c.Slid += move;
        Place(c);

        if ((c.P - c.LastLaid).sqrMagnitude > 0.012f * 0.012f)
        {
            // (narrower than the piece, uneven, broken in places: an even band read as paint)
            float len = (c.P - c.LastLaid).magnitude, press = Along01(c.Seed * 91f + c.Slid * 14f), width = c.Size * (0.22f + 0.2f * press);
            // thick enough to run a little itself (0.35 mm), thinner as it goes
            float ml = len * width * 2.5f * 0.00035f * 1e6f / Math.Max(0.05f, Settings.VolumeScale.Value) * Math.Max(0.35f, 1f - 0.5f * c.Slid / c.MaxSlide) * Math.Max(0f, press * 2.2f - 0.5f);
            var skin = n * (c.Size * 0.3f);
            if (ml > 0f) RouteWallStreak(c.Pl, c.LastLaid - skin, c.P - skin, ml, width);
            c.LastLaid = c.P;
            chunksSlidSinceLog++;
        }
        if ((c.P - c.LastLook).sqrMagnitude > 0.03f * 0.03f)
        {
            c.LastLook = c.P;
            int mask = SurfacesMask();
            // off the wall's lower edge, or down at the floor
            bool wall = Physics.Raycast(c.P + n * 0.04f, n * -1f, out RaycastHit _, 0.09f, mask, QueryTriggerInteraction.Ignore);
            bool floor = Physics.Raycast(c.P + n * 0.02f, Vector3.down, out RaycastHit _, c.Size + 0.035f, mask, QueryTriggerInteraction.Ignore);
            if (!wall || floor) LetGo(c, n * (floor ? 0.12f : 0.2f));
        }
    }

    private void StepSkid(FleshBit c, float dt, float now)
    {
        float speed = MathF.Sqrt(c.V.x * c.V.x + c.V.z * c.V.z);
        float slower = speed - 7f * dt;
        if (slower <= 0.03f)
        {
            c.State = ChunkState.Rest;
            c.V = Vector3.zero;
            if (c.Oozes == 0 && c.Age < 12f && c.Kind != 3) { c.Oozes = 2 + rng.Next(3); c.OozeAt = now + 0.3f; }
            return;
        }
        c.V = new Vector3(c.V.x, 0f, c.V.z) * (slower / speed);
        c.P += c.V * dt;
        if ((c.P - c.LastLaid).sqrMagnitude > 0.01f * 0.01f)
        {
            var under = c.N * (c.Lift * 0.85f);
            if (c.Kind != 3) SmearLine(c.LastLaid - under, c.P - under, c.Ml * 0.02f, Math.Min(c.Size * 0.3f, 0.009f));
            c.LastLaid = c.P;
            // still floor under it?
            if (Physics.Raycast(c.P + Vector3.up * 0.06f, Vector3.down, out RaycastHit h, 0.06f + Math.Max(c.Size, c.Lift) + 0.03f, SurfacesMask(), QueryTriggerInteraction.Ignore))
                c.P.y = h.point.y + c.Lift;
            else { LetGo(c, c.V); c.Dropped = true; }
        }
        Place(c);
    }

    // ---------------------------------------------------------------- things moving them

    // pieces lying within r of `at` are shoved along at `v` (the mop, the rinse water, a foot)
    private void PushChunks(Vector3 at, float r, Vector3 v, float now)
    {
        float vh = MathF.Sqrt(v.x * v.x + v.z * v.z);
        if (vh < 0.05f) return;
        if (vh > 2.5f) { v = v * (2.5f / vh); }
        foreach (var c in chunks)
        {
            if (c.State != ChunkState.Rest && c.State != ChunkState.Skid) continue;
            if (c.N.y < 0.6f || MathF.Abs(c.P.y - at.y) > 0.12f) continue;
            float dx = c.P.x - at.x, dz = c.P.z - at.z;
            if (dx * dx + dz * dz > r * r) continue;
            if (c.State == ChunkState.Rest) c.LastLaid = c.LastLook = c.P;
            c.State = ChunkState.Skid;
            c.V = new Vector3(v.x * (0.8f + 0.4f * Rand()), 0f, v.z * (0.8f + 0.4f * Rand()));
        }
    }

    // the player walking through them
    private void KickChunks(float dt, float now)
    {
        if (!CameraPos(out Vector3 cam)) { chunkCamKnown = false; return; }
        var v = chunkCamKnown ? (cam - chunkCam) / dt : Vector3.zero;
        chunkCam = cam;
        if (!chunkCamKnown) { chunkCamKnown = true; return; }
        float vh2 = v.x * v.x + v.z * v.z;
        if (vh2 < 0.5f || vh2 > 400f) return;
        foreach (var c in chunks)
        {
            if (c.State != ChunkState.Rest || c.N.y < 0.6f) continue;
            float dx = c.P.x - cam.x, dz = c.P.z - cam.z, below = cam.y - c.P.y;
            if (below < 0.4f || below > 2.2f || dx * dx + dz * dz > 0.16f * 0.16f) continue;
            PushChunks(c.P, 0.02f, new Vector3(v.x * 0.5f + (Rand() - 0.5f) * 0.8f, 0f, v.z * 0.5f + (Rand() - 0.5f) * 0.8f), now);
        }
    }

    private void ChunkSound(Vector3 at, float vol, float now)
    {
        if (now < chunkSoundAt) return;
        chunkSoundAt = now + 0.07f;
        // small bits slap higher than big ones (they are also the quieter ones)
        GoreSound(GoreMix.Kind.Squish, at, vol, Math.Clamp(1.35f - 0.6f * vol, 0.85f, 1.25f));
    }

    // ---------------------------------------------------------------- meshes and objects

    private void ShapeChunks()
    {
        if (chunkThread == null)
        {
            chunkMeshes = new Mesh[OrganShapes.Lumps];
            chunkThread = new System.Threading.Thread(() =>
            {
                try { for (int i = 0; i < chunkShapes.Length; i++) System.Threading.Volatile.Write(ref chunkShapes[i], OrganShapes.Lump(i)); }
                catch (Exception e) { chunkShapeError = e.Message; }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Sanguine chunk shapes" };
            chunkThread.Start();
            return;
        }
        if (chunkShapeError != null) throw new Exception("their shapes failed: " + chunkShapeError);
        for (int i = 0; i < chunkMeshes.Length; i++)
        {
            if (chunkMeshes[i] != null) continue;
            var s = System.Threading.Volatile.Read(ref chunkShapes[i]);
            if (s != null) chunkMeshes[i] = OrganMesh(s);
            return;                                          // (one a frame)
        }
    }

    private FleshBit NewChunk()
    {
        if (chunkRoot == null)
        {
            chunkRoot = new GameObject("CarlFlowChunks");
            UnityEngine.Object.DontDestroyOnLoad(chunkRoot);
        }
        var go = new GameObject("CarlFlowChunk");
        go.transform.SetParent(chunkRoot.transform, false);
        var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mr.sharedMaterial = chunkMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;
        mr.lightProbeUsage = LightProbeUsage.BlendProbes;
        go.SetActive(false);
        return new FleshBit { Go = go, Mf = mf, Mr = mr };
    }

    // (level: false = only the clear-blood key: who is there, and what wounds he has, is known as before. It used to be forgotten
    // too, and what was shot into somebody new within 3 s of the key counted as wounds he came with: the game's gore stayed)
    private void ClearChunks(bool level = true)
    {
        foreach (var c in chunks) PutAway(c);
        chunks.Clear();
        if (!level) { chunkCamKnown = false; return; }
        cratersSeen.Clear();
        bodiesWatched.Clear();
        woundsWatchFrom = -1f;
        cratersReadAt = 0f;
        chunkCamKnown = false;
    }

    // (128) the game's own bits of skull and brain (TissueChunks.Spawn: its skull / brain shapes off a head wound) left out while ours
    // are thrown (owner: "the base game's skull/small brain fragments are visible"); the rest of its chunks stay
    internal static int GameChunkHook, gameHeadBitsStopped;
    internal static bool GameHeadBitHidden(RagdollBody body, int part, bool skull)
    {
        if (Settings.Gore(Settings.FleshChunks) <= 0f) return false;
        bool head = skull;
        if (!head && body != null)
        {
            var ps = body.Parts;
            if (ps != null && part >= 0 && part < ps.Count) { var z = ps[part]; head = z != null && z.Region == BodyRegion.Head; }
        }
        if (!head) return false;
        gameHeadBitsStopped++;
        return true;
    }

    private string ChunkStatus()
    {
        int wall = 0, air = 0;
        foreach (var c in chunks) { if (c.State == ChunkState.Wall || c.State == ChunkState.Ceiling) wall++; else if (c.State == ChunkState.Fly) air++; }
        string s = chunksBroken || chunkMat == null ? "flesh chunks can't run" :
            $"flesh chunks {chunks.Count} (thrown {chunksThrownSinceLog} from {woundBurstsSinceLog} wounds, stuck to walls {chunksStuckSinceLog}, slide steps {chunksSlidSinceLog}, dropped off {chunksDroppedSinceLog}, gone with their body {chunksGoneSinceLog}, glanced off bodies {chunksOffBodiesSinceLog}; in the air {air}, on walls {wall}; wound hooks {CraterHooks} of 3; the game's own skull and brain bits left out {gameHeadBitsStopped}, hook {GameChunkHook})";
        gameHeadBitsStopped = 0;
        chunksThrownSinceLog = woundBurstsSinceLog = chunksStuckSinceLog = chunksSlidSinceLog = chunksDroppedSinceLog = chunksGoneSinceLog = chunksOffBodiesSinceLog = 0;
        return s;
    }
}
