using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// Blood pooling in chest and abdominal wounds.
///
/// Wound openings are found from the game's own bleeding: every droplet the game throws passes
/// through Droplets.EmitPrefix, which hands slow ones (drips, flings, spurts) to OnGameDrop. A
/// drip starting on a body's chest or pelvis marks a wound opening there, kept in that body
/// part's own space so it follows the body (openings within ~7 cm merge, so a shotgun blast makes
/// one pool). (The game's per-wound records can't be read: in this build every field of them
/// reads back the same memory.)
///
/// While an opening faces up, its drips are kept in the wound (the game skips them) and the pool
/// grows, drawn level in the wound. When full, the excess spills over the lowest point of the
/// rim; when the body is turned so the opening no longer faces up, it pours out. Spilled blood is
/// thrown as the game's own droplets, which land and join the floor fluid. Openings facing down
/// (such as exits in the back of a body lying on its back) bleed normally.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Cavity
    {
        public RagdollBody Body;
        public HitZone Zone;
        public Transform Part;
        public IntPtr BodyPtr, ZonePtr;
        public Vector3 LocalMouth, LocalNormal;   // where drips start (inside the wound), in the body part's space
        public bool Opening;                      // the wound is a crater open to the sky (it can hold blood)
        public float TopY, Depth;                 // the body's top surface over it, and how deep the crater is
        public float Fill, SpillAcc, SeenAt, Drips, ProbeAt;
        public Vector3 Mouth, Normal;             // world, this frame: where drips start; outward across the body
        public GameObject View;
    }

    private struct TorsoPart
    {
        public HitZone Zone;
        public Transform Tf;
        public Rigidbody Rb;
    }

    private readonly List<Cavity> cavities = new();
    private readonly Dictionary<int, RagdollBody> bodyById = new();
    private readonly Dictionary<IntPtr, List<TorsoPart>> torsoOf = new();
    private Mesh blobMesh;
    private bool cavityBroken;
    private int capturedSinceLog, spillDropsSinceLog, openingsSinceLog;
    private float spillTokens = 40f, spillRefillAt;

    private const float MergeReach = 0.12f;      // openings closer than this are one wound (a shotgun blast)
    private const float PartReach = 0.32f;       // a drip this close to a torso part's centre starts on it

    private float Capacity() => 25f * Math.Clamp(Settings.CavitySize.Value, 0.1f, 5f);   // ml a wound holds

    // called from ListBodies each time the scene's bodies are listed
    private void IndexBodies()
    {
        bodyById.Clear();
        torsoOf.Clear();
        bodyParts.Clear();
        smearParts.Clear();
        foreach (var b in bodies)
        {
            try
            {
                bodyById[b.Id] = b;
                var list = new List<TorsoPart>(4);
                var parts = b.Parts;
                if (parts != null)
                {
                    var items = parts._items;
                    int count = Math.Min(parts.Count, items != null ? items.Length : 0);
                    for (int i = 0; i < count; i++)
                    {
                        var z = items[i];
                        if (z == null) continue;
                        bodyParts.Add(z.transform);               // every limb: tells wound drips from pool drips
                        var region = z.Region;
                        smearParts.Add(new SmearPart { Zone = z, Key = z.Pointer, Radius = LimbRadius(region) });
                        if (region != BodyRegion.Chest && region != BodyRegion.Pelvis) continue;
                        list.Add(new TorsoPart { Zone = z, Tf = z.transform, Rb = z.Body });
                    }
                }
                torsoOf[b.Pointer] = list;
            }
            catch { /* skip this body */ }
        }
    }

    // ---------------------------------------------------------------- the game's drips

    /// Called for every droplet the game throws (not Sanguine's own). Notes wound openings on the
    /// torso, and keeps a drip inside its wound when that wound is collecting blood (returns true:
    /// the game then skips the droplet).
    internal static bool OnGameDrop(Vector3 position, Vector3 velocity, float volume, BloodDroplets.Kind kind, int source)
    {
        var core = self;
        if (core == null || core.cavityBroken || !Settings.CavityPooling.Value || volume <= 0f) return false;
        if (kind == BloodDroplets.Kind.Spray || kind == BloodDroplets.Kind.Puff) return false;   // impact spray, mist
        float speed2 = velocity.sqrMagnitude;
        if (speed2 > 2.5f * 2.5f) return false;                                              // flung hard: not seeping
        try { return core.NoteDrip(position, speed2, volume, source); }
        catch (Exception e)
        {
            core.cavityBroken = true;
            Plugin.L.LogWarning($"Sanguine: pools in wounds are off in this game build: {e.Message}");
            return false;
        }
    }

    private bool NoteDrip(Vector3 position, float speed2, float volume, int source)
    {
        // which body, and which of its torso parts, the drip starts on
        RagdollBody body = null;
        if (bodyById.TryGetValue(source, out var b0) && b0 != null && !b0.WasCollected) body = b0;
        TorsoPart part = default;
        bool found = false;
        float best = PartReach * PartReach;
        if (body != null) found = NearestPart(body, position, ref part, ref best);
        else
            foreach (var b in bodies)
                if (b != null && !b.WasCollected && NearestPart(b, position, ref part, ref best)) { body = b; found = true; }
        if (!found || body == null) return false;

        Vector3 centre = part.Rb != null ? part.Rb.worldCenterOfMass : part.Tf.position;
        Vector3 local = part.Tf.InverseTransformPoint(position);
        Vector3 outward = position - centre;
        Vector3 localN = part.Tf.InverseTransformDirection(outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.up).normalized;

        Cavity c = null;
        foreach (var k in cavities)
            if (k.ZonePtr == part.Zone.Pointer && (k.LocalMouth - local).sqrMagnitude < MergeReach * MergeReach) { c = k; break; }
        float now = Time.time;
        if (c == null)
        {
            if (cavities.Count >= 24) return false;
            c = new Cavity
            {
                Body = body, Zone = part.Zone, Part = part.Tf, BodyPtr = body.Pointer, ZonePtr = part.Zone.Pointer,
                LocalMouth = local, LocalNormal = localN
            };
            cavities.Add(c);
            openingsSinceLog++;
            UpdateCavityPose(c);
            ProbeOpening(c);
            c.ProbeAt = now + 0.1f;
            if (Settings.DebugLog.Value)
                Plugin.L.LogInfo($"Sanguine: wound opening on {part.Zone.Region} of body {body.Id}: " +
                                 (c.Opening ? $"open upward, crater {c.Depth * 100f:0.#} cm deep" : "not open upward (drains normally)"));
        }
        else
        {
            // drips from the same wound refine where its opening is
            c.LocalMouth = Vector3.Lerp(c.LocalMouth, local, 0.2f);
            c.LocalNormal = Vector3.Lerp(c.LocalNormal, localN, 0.2f).normalized;
        }
        c.SeenAt = now;
        c.Drips++;

        // keep it inside if this opening is collecting blood; once the pool is full, the same
        // amount overflows from the pool's rim instead of dripping from the wound itself
        if (speed2 > 1.5f * 1.5f) return false;
        if (!c.Opening) return false;
        if (c.Fill >= Capacity()) Spill(c, volume);
        else c.Fill += volume;
        capturedSinceLog++;
        return true;
    }

    // The game cuts a real crater into the body's mesh for a wound, and its drips start deep
    // inside it, but the body's colliders keep the original smooth shape. So: a ray straight down
    // from above finds the body's top surface over the wound. If that is just above where the
    // drips start, the wound is a crater open to the sky, as deep as the gap; turned over, the ray
    // finds the back instead, far away, and the wound no longer holds anything.
    private void ProbeOpening(Cavity c)
    {
        int bodyLayer = BloodDroplets.BodyLayer;
        int mask = bodyLayer > 0 ? 1 << bodyLayer : ~(1 << 2);
        c.Opening = false;
        if (Physics.Raycast(c.Mouth + Vector3.up * 0.4f, Vector3.down, out RaycastHit hit, 0.45f, mask, QueryTriggerInteraction.Ignore))
        {
            float depth = hit.point.y - c.Mouth.y;
            if (depth > -0.04f && depth < 0.13f)
            {
                c.Opening = true;
                c.TopY = hit.point.y;
                c.Depth = Math.Clamp(depth, 0.012f, 0.08f);
            }
        }
    }

    // this frame's world position (where drips start) and the outward direction across the body
    private static void UpdateCavityPose(Cavity c)
    {
        c.Mouth = c.Part.TransformPoint(c.LocalMouth);
        c.Normal = c.Part.TransformDirection(c.LocalNormal).normalized;
    }

    private bool NearestPart(RagdollBody body, Vector3 p, ref TorsoPart best, ref float bestD2)
    {
        if (!torsoOf.TryGetValue(body.Pointer, out var parts)) return false;
        bool any = false;
        foreach (var tp in parts)
        {
            if (tp.Zone == null || tp.Zone.WasCollected) continue;
            Vector3 centre = tp.Rb != null ? tp.Rb.worldCenterOfMass : tp.Tf.position;
            float d2 = (p - centre).sqrMagnitude;
            if (d2 < bestD2) { bestD2 = d2; best = tp; any = true; }
        }
        return any;
    }

    // ---------------------------------------------------------------- per frame

    private void UpdateCavities(float dt)
    {
        if (cavityBroken || !Settings.CavityPooling.Value || dt <= 0f)
        {
            if (cavityBroken || !Settings.CavityPooling.Value) HideAllCavities();
            return;
        }
        float now = Time.time;
        try
        {
            float cap = Capacity();
            for (int i = cavities.Count - 1; i >= 0; i--)
            {
                var c = cavities[i];
                bool gone = c.Body == null || c.Body.WasCollected || c.Zone == null || c.Zone.WasCollected || c.Part == null;
                if (gone || (now - c.SeenAt > 60f && c.Fill <= 0.01f))
                {
                    if (c.View != null) Object.Destroy(c.View);
                    cavities.RemoveAt(i);
                    continue;
                }
                UpdateCavityPose(c);
                if (now >= c.ProbeAt) { c.ProbeAt = now + 0.1f; ProbeOpening(c); }

                // openings that have come together on the same body part are one pool
                for (int j = 0; j < i; j++)
                {
                    var o = cavities[j];
                    if (o.ZonePtr != c.ZonePtr || o.Part == null) continue;
                    if ((o.Part.TransformPoint(o.LocalMouth) - c.Mouth).sqrMagnitude > MergeReach * MergeReach) continue;
                    o.Fill += c.Fill;
                    o.Drips += c.Drips;
                    o.SeenAt = Math.Max(o.SeenAt, c.SeenAt);
                    c.Fill = 0f;
                    if (c.View != null) { Object.Destroy(c.View); c.View = null; }
                    c.SeenAt = -999f;                                   // removed next frame
                    break;
                }
                if (c.SeenAt < -900f) continue;

                bool holds = c.Opening;
                if (holds)
                {
                    if (c.Fill > cap) { Spill(c, c.Fill - cap); c.Fill = cap; }
                }
                else if (c.Fill > 0f)
                {
                    // turned over: it all runs out within about a second
                    float pour = Math.Min(c.Fill, Math.Max(c.Fill * 2.5f, 3f) * dt);
                    c.Fill -= pour;
                    Spill(c, pour);
                }
                ShowCavity(c, cap, holds);
            }
        }
        catch (Exception e)
        {
            cavityBroken = true;
            HideAllCavities();
            Plugin.L.LogWarning($"Sanguine: pools in wounds are off in this game build: {e.Message}");
        }
    }

    // ---------------------------------------------------------------- spilling

    private void Spill(Cavity c, float ml)
    {
        c.SpillAcc += ml;
        float now = Time.time;
        if (now > spillRefillAt) { spillTokens = Math.Min(40f, spillTokens + (now - spillRefillAt) * 40f); spillRefillAt = now; }

        // over the crater's rim at the body's top surface, out towards the nearer side of the
        // body so it runs off it; a turned-over wound just pours from where it is
        Vector3 side = new Vector3(c.Normal.x, 0f, c.Normal.z);
        side = side.sqrMagnitude > 1e-4f ? side.normalized : new Vector3(1f, 0f, 0f);
        Vector3 from = c.Opening
            ? new Vector3(c.Mouth.x, c.TopY + 0.004f, c.Mouth.z) + side * PoolRadius(c)
            : c.Mouth + Vector3.down * 0.01f;
        Vector3 downhill = (side + Vector3.down * 0.6f).normalized;

        // a few drops a frame; bigger drops when a lot pours at once
        float chunk = Math.Max(0.15f, c.SpillAcc / 6f);
        for (int k = 0; k < 6 && c.SpillAcc >= 0.15f; k++)
        {
            float ml1 = Math.Min(chunk, c.SpillAcc);
            c.SpillAcc -= ml1;
            var v = downhill * (0.25f + 0.2f * (float)rng.NextDouble()) + Vector3.down * 0.25f
                    + new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 0.1f;
            bool flew = false;
            if (spillTokens >= 1f && Droplets.Available)
            {
                spillTokens -= 1f;
                flew = Droplets.Launch(from, v, 0.0035f + 0.0015f * (float)rng.NextDouble(), BloodDroplets.Kind.Drip, ml1);
            }
            if (!flew) DropToFloor(from, ml1);
            spillDropsSinceLog++;
        }
    }

    private void DropToFloor(Vector3 from, float ml)
    {
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 3f, bakeMask, QueryTriggerInteraction.Ignore))
            Route(hit.point, ml);
    }

    // the pool's surface is wider than the crater; the skin around hides what is outside it
    private float PoolRadius(Cavity c) =>
        Math.Clamp(0.04f + 0.03f * c.Fill / Math.Max(Capacity(), 1e-3f), 0.04f, 0.08f);

    // ---------------------------------------------------------------- drawing

    private void ShowCavity(Cavity c, float cap, bool holds)
    {
        if (blobMat == null) return;                       // shader missing: pools still fill and spill
        if (!holds || c.Fill < 0.3f)
        {
            if (c.View != null && c.View.activeSelf) c.View.SetActive(false);
            return;
        }
        if (c.View == null)
        {
            var go = new GameObject("CarlFlowWoundPool");
            go.transform.SetParent(root.transform, false);
            var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            mf.sharedMesh = BlobMesh();
            var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = blobMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            c.View = go;
        }
        // A level liquid surface inside the crater, rising from near its floor to just under its
        // rim as it fills. It is wider than the crater: the body's own skin hides every part of
        // it except what shows through the hole, so you see blood filling the wound.
        float frac = Math.Clamp(c.Fill / Math.Max(cap, 1e-3f), 0f, 1f);
        float r = PoolRadius(c);
        float bottom = c.TopY - c.Depth, top = c.TopY - 0.003f;
        float level = bottom + (top - bottom) * (0.15f + 0.85f * frac);
        var t = c.View.transform;
        t.position = new Vector3(c.Mouth.x, level, c.Mouth.z);
        t.rotation = Quaternion.identity;
        t.localScale = new Vector3(r, 0.0015f, r);
        if (!c.View.activeSelf) c.View.SetActive(true);
    }

    private int HoldingCount()
    {
        int n = 0;
        foreach (var c in cavities) if (c.Opening) n++;
        return n;
    }

    private float MaxFill()
    {
        float m = 0f;
        foreach (var c in cavities) m = Math.Max(m, c.Fill);
        return m;
    }

    private void HideAllCavities()
    {
        foreach (var c in cavities)
            if (c.View != null && c.View.activeSelf) c.View.SetActive(false);
    }

    // A pool on the skin: a low dome, height 1 at the centre (unit size), falling as 1 - 2r^2 so
    // it crosses the skin at r ~0.7 and its rim dips under the skin (to -1 at r = 1), hiding where
    // a curved body falls away beneath it. Unit radius; scaled per pool (radius, height).
    private Mesh BlobMesh()
    {
        if (blobMesh != null) return blobMesh;
        const int seg = 32, rings = 8;
        var v = new List<Vector3>();
        var nrm = new List<Vector3>();
        var tri = new List<int>();
        v.Add(new Vector3(0, 1f, 0)); nrm.Add(Vector3.up);
        for (int r = 1; r <= rings; r++)
        {
            float rr = (float)r / rings;
            for (int s = 0; s < seg; s++)
            {
                float a = s * MathF.PI * 2f / seg;
                var dir = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
                v.Add(dir * rr + Vector3.up * (1f - 2f * rr * rr));
                nrm.Add(new Vector3(dir.x * 4f * rr, 1f, dir.z * 4f * rr).normalized);   // object space; Unity fixes it for the scale
            }
        }
        for (int s = 0; s < seg; s++)
        {
            int a = 1 + s, b = 1 + (s + 1) % seg;
            tri.Add(0); tri.Add(b); tri.Add(a);
        }
        for (int r = 1; r < rings; r++)
        {
            int i0 = 1 + (r - 1) * seg, i1 = 1 + r * seg;
            for (int s = 0; s < seg; s++)
            {
                int s1 = (s + 1) % seg;
                tri.Add(i0 + s); tri.Add(i0 + s1); tri.Add(i1 + s);
                tri.Add(i0 + s1); tri.Add(i1 + s1); tri.Add(i1 + s);
            }
        }
        var tan = new Vector4[v.Count];
        for (int i = 0; i < tan.Length; i++) tan[i] = new Vector4(1, 0, 0, 1);
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        m.vertices = v.ToArray();
        m.normals = nrm.ToArray();
        m.tangents = tan;
        m.triangles = tri.ToArray();
        m.bounds = new Bounds(Vector3.zero, new Vector3(2.2f, 2.4f, 2.2f));
        blobMesh = m;
        return m;
    }
}
