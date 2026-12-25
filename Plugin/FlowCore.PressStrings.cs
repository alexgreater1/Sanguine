using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Il2CppInterop.Runtime;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (115) Strings of gore from where he was crushed up to the press's plate, stretching as it goes back up (owner: "strings of gore could come up
/// from where he was crushed and stretch as the press goes back up"). Where the plate pressed a part (PressOnPart: the game's contact point and
/// how hard) is remembered; once that plate has gone back up 6 mm from its lowest, strings of sinew and ropes of meat are stuck between the part
/// (its body's transform) and the plate's face above it (the platen's transform). They are the sinew strands of FlowCore.Strands.cs: they sag,
/// drip, are pulled thin and pale, and snap at uneven lengths, leaving ends hanging off him and off the plate. Blood drips off the plate's face too.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class PressTouch
    {
        public int Id, Part;
        public IntPtr Body;
        public Transform On;
        public HydraulicPress Press;
        public Vector3 At;
        public float C, LastAt, Low = 1e9f, FaceLow = 1e9f, Spread;
        public BodyRegion Region;
    }
    private sealed class PlateDrip { public Transform T; public Vector3 At; public float Next, Until; }
    private readonly List<PressTouch> pressTouches = new();
    private readonly List<PlateDrip> plateDrips = new();
    private int pressStringsSinceLog, pressRopesSinceLog, pressStrungSinceLog, plateDripsSinceLog, pressStringLogs;

    // (PressOnPart) the plate touched him here
    private void NotePressTouch(RagdollBody b, int id, HitZone z, Vector3 p, float c, float now)
    {
        if (StrandK <= 0f || strandsBroken || z?.Body == null || !IsFiniteV(p)) return;
        PressTouch t = null;
        foreach (var q in pressTouches) if (q.Id == id && q.Part == z.Index && q.Body == b.Pointer) { t = q; break; }
        if (t == null)
        {
            HydraulicPress press = null;
            try
            {
                var all = HydraulicPress.All;
                for (int i = 0; all != null && i < all.Count && press == null; i++)
                {
                    var hp = all[i];
                    var f = hp?.Face;
                    if (f == null || hp.Platen == null) continue;
                    var bb = f.bounds;
                    Vector3 lo = (Vector3)bb.min, hi = (Vector3)bb.max;
                    if (p.x < lo.x - 0.05f || p.x > hi.x + 0.05f || p.z < lo.z - 0.05f || p.z > hi.z + 0.05f || lo.y < p.y - 0.15f) continue;
                    press = hp;
                }
            }
            catch { }
            if (press == null) return;
            if (pressTouches.Count > 60) pressTouches.RemoveAt(0);
            var region = z.Region;
            pressTouches.Add(t = new PressTouch
            {
                Id = id, Part = z.Index, Body = b.Pointer, On = z.Body.transform, Press = press, Region = region,
                Spread = Trunkish(region) ? 0.10f : region == BodyRegion.Head ? 0.06f : region == BodyRegion.Hand || region == BodyRegion.Foot ? 0.035f : 0.045f
            });
        }
        t.At = p;
        t.C = Math.Max(t.C, c);
        t.LastAt = now;
    }

    private void StepPressStrings(float now)
    {
        StepPlateStains();
        if (pressTouches.Count == 0 && plateDrips.Count == 0) return;
        try
        {
            for (int i = pressTouches.Count - 1; i >= 0; i--)
            {
                var t = pressTouches[i];
                Rigidbody plate = null;
                BoxCollider face = null;
                try { plate = t.Press?.Platen; face = t.Press?.Face; } catch { }
                if (plate == null || face == null || t.On == null || t.On.WasCollected || now - t.LastAt > 12f) { pressTouches.RemoveAt(i); continue; }
                float y = plate.transform.position.y, fy = ((Vector3)face.bounds.min).y;
                if (y < t.Low) { t.Low = y; t.FaceLow = fy; }
                // going back up: string it, once
                if (y > t.Low + 0.006f && t.C >= 0.06f)
                {
                    pressTouches.RemoveAt(i);
                    StringToPlate(t, plate.transform, fy, now);
                }
            }
            for (int i = plateDrips.Count - 1; i >= 0; i--)
            {
                var d = plateDrips[i];
                if (d.T == null || d.T.WasCollected || now > d.Until) { plateDrips.RemoveAt(i); continue; }
                if (now < d.Next) continue;
                d.Next = now + 0.12f + 0.45f * Rand() + (now - (d.Until - 6f)) * 0.08f;
                Vector3 w = d.T.TransformPoint(d.At) + new Vector3((Rand() - 0.5f) * 0.03f, -0.002f, (Rand() - 0.5f) * 0.03f);
                if (!IsFiniteV(w) || !FlyBudget()) continue;
                Droplets.Launch(w, Vector3.zero, 0.0025f + 0.0025f * Rand(), BloodDroplets.Kind.Drip, 0.03f + 0.04f * Rand());
                plateDripsSinceLog++;
            }
        }
        catch (Exception e) { if (pressStringLogs++ < 4) Plugin.L.LogWarning($"Sanguine: strings to the press's plate: {e.Message}"); }
    }

    private void StringToPlate(PressTouch t, Transform plate, float faceNow, float now)
    {
        float k = StrandK, c = Math.Clamp(t.C, 0f, 1f);
        float many = (5f + 13f * c) * (Trunkish(t.Region) ? 1.4f : t.Region == BodyRegion.Head ? 1.2f : 0.8f) * Math.Min(k, 2f);
        StainPlate(t, plate, faceNow);
        StickToPlate(t, plate, faceNow, now);
        int count = Math.Min((int)(many * (0.75f + 0.5f * Rand()) + Rand()), MaxStrands - strands.Count - 8);
        if (count <= 0) return;
        // (his top was pressed flat against the face: the strings start there, the plate's face has gone up since)
        float onY = (t.FaceLow < 1e8f ? t.FaceLow : t.At.y) - 0.003f, rise = faceNow - onY;
        int made = 0, ropes = 0;
        for (int i = 0; i < count; i++)
        {
            float a = 6.2832f * Rand(), o = t.Spread * MathF.Sqrt(Rand());
            var on = new Vector3(t.At.x + MathF.Cos(a) * o, onY, t.At.z + MathF.Sin(a) * o);
            var up = new Vector3(on.x + (Rand() - 0.5f) * 0.02f, faceNow + 0.002f, on.z + (Rand() - 0.5f) * 0.02f);
            bool rope = Rand() < 0.28f + 0.12f * c;
            float big = Rand() * Rand();
            // (they let go at uneven heights: thin ones soon, ropes of meat pulled out far)
            // (116: owner, "they disappear before you can really see them": 167 of 170 snapped within 5 s. Now sinew 0.18-1 m, ropes 0.45-1.3 m)
            float extra = rope ? 0.45f + 0.85f * Rand() : 0.18f + 0.45f * Rand() + 0.40f * big;
            var s = AddStrand(t.On, t.On.InverseTransformPoint(on), plate, plate.InverseTransformPoint(up),
                              rope ? 0.0024f + 0.0026f * Rand() : 0.0005f + 0.0022f * big, extra, now + 25f + 35f * Rand(), rope ? (byte)1 : (byte)0,
                              rope && Rand() < 0.6f || Rand() < 0.2f ? 0.002f + 0.004f * Rand() : 0f, 0.25f + 0.5f * Rand(), now);
            if (s == null) continue;
            made++;
            if (rope) ropes++;
            // (blood on the plate where it held him drips off it as it goes up)
            if (i % 3 == 0 && plateDrips.Count < 40) plateDrips.Add(new PlateDrip { T = plate, At = plate.InverseTransformPoint(up), Next = now + 0.2f + 0.6f * Rand(), Until = now + 4f + 5f * Rand() });
        }
        pressStrungSinceLog++;
        pressStringsSinceLog += made - ropes;
        pressRopesSinceLog += ropes;
        if (Settings.DebugLog.Value && pressStringLogs++ < 16)
            Plugin.L.LogInfo($"Sanguine: body {t.Id}'s part {t.Part} ({t.Region}): the press's plate goes back up (crush {t.C:0.##}, {rise * 100f:0.0} cm up already): {made - ropes} strings of sinew and {ropes} ropes of meat stretch up to it");
    }

    // ---------------------------------------------------------------- (116) gore stuck under the plate
    // Owner: "Brain matter and other gore chunks could also stick to the top of the press". Pieces pressed onto the plate's face where it held him
    // (his brain where his head was crushed, flesh and bits of bone elsewhere) go up with it, drip, and drop off one by one
    private int plateChunksSinceLog, plateChunksOffSinceLog;
    // ---------------------------------------------------------------- (118) his blood on the plate's face
    // Owner: "our blood doesnt show up on the roof of the press". Blood landing on the plate is left out (113: it stayed in the air when the
    // plate went up), so where it held him a blot of his blood is put on its face (the footprint shader's Blot, _PrintInfo.x = 2): one big
    // squashed smear and a few smaller ones round it, going up and down with the plate, drying like the pools
    private sealed class PlateStain { public GameObject Go; public MeshRenderer Mr; public Transform Holder; public Vector3 Lp; public Quaternion Lr; }
    private readonly List<PlateStain> plateStains = new();
    private int plateStainNext, plateStainsSinceLog;
    private const int MaxPlateStains = 96;

    private void StainPlate(PressTouch t, Transform plate, float faceNow)
    {
        // (118, the same day: owner, "just preplaced blood stains, not our fluid blood": now his blood goes onto the plate's own moving
        // ceiling as fluid (FlowCore.PlateBlood.cs), a big squashed splat and a few round it; it hangs, gathers and drips. The blot decals
        // (PutPlateStain) are no longer laid)
        if (plate == null || !Settings.Blood(Settings.CeilingBlood) || !Settings.Blood(Settings.WallBlood)) return;
        var pl = PlatePlane(plate, faceNow);
        if (pl == null) return;
        bool head = t.Region == BodyRegion.Head, trunk = Trunkish(t.Region);
        float c = Math.Clamp(t.C, 0f, 1f);
        float ml = (head ? 12f + 18f * c : trunk ? 15f + 25f * c : 5f + 8f * c) * (0.8f + 0.4f * Rand());
        var mid = new Vector3(t.At.x, faceNow, t.At.z);
        RouteWall(pl, mid, ml * 0.55f);
        int k = 4 + rng.Next(5);
        for (int i = 0; i < k; i++)
        {
            float a = 6.2832f * Rand(), o = (t.Spread * 0.8f + 0.03f) * (0.3f + 0.7f * Rand());
            RouteWall(pl, new Vector3(t.At.x + MathF.Cos(a) * o, faceNow, t.At.z + MathF.Sin(a) * o), ml * 0.45f / k);
        }
        plateMlSinceLog += ml;
    }

    private void PutPlateStain(Transform plate, Vector3 at, float size, float amount) => PutStuckStain(plate, at, new Vector3(0f, -1f, 0f), size, amount, default);

    // (140) a blot of blood stuck on something that moves (a hanging carcass): faces out along n, drawn out the way it hit (vel along the face)
    private PlateStain PutStuckStain(Transform holder, Vector3 at, Vector3 n, float size, float amount, Vector3 vel)
    {
        n = Unit(n);
        var along = vel - n * Dot(vel, n);
        float am = along.magnitude;
        var f = am > 0.3f ? along * (1f / am) : Unit(Cross(n, MathF.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right));
        if (am <= 0.3f) { float turn = 6.2832f * Rand(); var g = Cross(n, f); f = f * MathF.Cos(turn) + g * MathF.Sin(turn); }
        float stretch = 1f + Math.Min(1.2f, am * 0.25f);
        PlateStain st;
        if (plateStains.Count < MaxPlateStains)
        {
            var go = new GameObject("CarlFlowPlateStain");
            go.transform.SetParent(root.transform, false);
            var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            mf.sharedMesh = printQuad ??= MakePrintQuad();
            var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = printMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            st = new PlateStain { Go = go, Mr = mr };
            plateStains.Add(st);
        }
        else { st = plateStains[plateStainNext]; plateStainNext = (plateStainNext + 1) % MaxPlateStains; }
        var p = at + n * 0.0015f;
        var rot = BasisRotation(Cross(n, f), n, f);
        st.Go.transform.SetPositionAndRotation(p, rot);
        st.Go.transform.localScale = new Vector3(size, 1f, size * (0.75f + 0.5f * Rand()) * stretch);
        st.Holder = holder;
        st.Lp = holder.InverseTransformPoint(p);
        st.Lr = Quaternion.Inverse(holder.rotation) * rot;
        printBlock ??= new MaterialPropertyBlock();
        printBlock.Clear();
        printBlock.SetVector(Id("_PrintInfo"), new Vector4(2f, 1f, amount, Rand() * 10f));
        printBlock.SetVector(Id("_PrintAge"), new Vector4(Time.timeSinceLevelLoad, 1f / Math.Max(1f, Settings.OxidiseTime()), 0f, 0f));
        st.Mr.SetPropertyBlock(printBlock);
        st.Go.SetActive(true);
        plateStainsSinceLog++;
        return st;
    }

    private void StepPlateStains()
    {
        foreach (var st in plateStains)
        {
            if (st.Holder == null) continue;
            if (st.Holder.WasCollected) { st.Holder = null; st.Go.SetActive(false); continue; }
            st.Go.transform.SetPositionAndRotation(st.Holder.TransformPoint(st.Lp), st.Holder.rotation * st.Lr);
        }
    }

    private void ClearPlateStains()
    {
        foreach (var st in plateStains) { st.Holder = null; if (st.Go != null) st.Go.SetActive(false); }
    }

    private void StickToPlate(PressTouch t, Transform plate, float faceNow, float now)
    {
        if (!ChunksOn || chunkMat == null) return;
        bool head = t.Region == BodyRegion.Head, trunk = Trunkish(t.Region);
        float k = Math.Min(1.6f, 0.5f + 0.5f * Settings.Gore(Settings.FleshChunks)), c = Math.Clamp(t.C, 0f, 1f);
        // (117: owner, "only a very small amount": was head 6-12, trunk 3-7, limbs 1-3 of 6-24 mm, 30 in all off a whole body)
        int n = (int)((head ? 16f + 14f * c : trunk ? 8f + 10f * c : 3f + 5f * c) * k + Rand());
        float lastA = 0f, lastO = 0f;
        for (int i = 0; i < n; i++)
        {
            // (in clumps: every third one starts a clump, the rest lie close to the last)
            float a = 6.2832f * Rand(), o = t.Spread * 1.1f * MathF.Sqrt(Rand());
            if (i % 3 != 0 && i > 0) { a = lastA + (Rand() - 0.5f) * 0.9f; o = Math.Max(0f, lastO + (Rand() - 0.5f) * 0.03f); }
            lastA = a; lastO = o;
            byte kind = head ? (Rand() < 0.7f ? (byte)1 : Rand() < 0.5f ? (byte)2 : (byte)0) : Rand() < 0.14f ? (byte)2 : (byte)0;
            float size = kind == 1 ? 0.010f + 0.018f * Rand() : kind == 2 ? 0.006f + 0.010f * Rand() : 0.008f + 0.018f * Rand();
            var p = new Vector3(t.At.x + MathF.Cos(a) * o, faceNow - 0.002f, t.At.z + MathF.Sin(a) * o);
            var bit = Throw(p, Vector3.zero, size, kind, t.Body, t.Id, now);
            if (bit == null) break;
            bit.State = ChunkState.Plate;
            bit.V = Vector3.zero;
            LieOn(bit, new Vector3(0f, -1f, 0f));
            bit.Holder = plate;
            bit.Lp = plate.InverseTransformPoint(bit.P);
            bit.Lr = Quaternion.Inverse(plate.rotation) * bit.Rot;
            // (most hang on a while; some fall off as it goes up)
            bit.Until = now + (Rand() < 0.3f ? 0.4f + 2.5f * Rand() : 6f + 40f * Rand() * Rand());
            bit.OozeAt = now + 0.3f + 1.5f * Rand();
            bit.Oozes = 3 + rng.Next(5);
            plateChunksSinceLog++;
        }
    }

    private void StepOnPlate(FleshBit c, float now)
    {
        var h = c.Holder;
        if (h == null || h.WasCollected) { LetGo(c, Vector3.zero); plateChunksOffSinceLog++; return; }
        c.P = h.TransformPoint(c.Lp);
        c.Rot = h.rotation * c.Lr;
        Place(c);
        if (c.Oozes > 0 && now >= c.OozeAt && FlyBudget())
        {
            c.Oozes--;
            c.OozeAt = now + 0.8f + 2.5f * Rand();
            Droplets.Launch(c.P + new Vector3(0f, -c.Size * 0.4f, 0f), Vector3.zero, 0.0022f + 0.002f * Rand(), BloodDroplets.Kind.Drip, 0.03f + 0.03f * Rand());
        }
        if (now >= c.Until)
        {
            c.Holder = null;
            c.N = new Vector3(0f, -1f, 0f);
            LetGo(c, new Vector3(0f, -0.05f, 0f));
            plateChunksOffSinceLog++;
        }
    }

    private string PressStringStatus()
    {
        string s = $"strings up to the press's plate: {pressStrungSinceLog} places (sinew {pressStringsSinceLog}, ropes of meat {pressRopesSinceLog}, drips off the plate {plateDripsSinceLog}; touches watched {pressTouches.Count}), gore stuck to it {plateChunksSinceLog} (fell off {plateChunksOffSinceLog}), {PlateBloodStatus()}";
        pressStrungSinceLog = pressStringsSinceLog = pressRopesSinceLog = plateDripsSinceLog = plateChunksSinceLog = plateChunksOffSinceLog = plateStainsSinceLog = 0;
        return s;
    }
}
