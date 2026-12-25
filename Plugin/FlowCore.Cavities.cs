using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Blood pooling in wounds, built on the game's own wound craters (0.5.7+, for game 0.10.64+).
///
/// The game cuts every wound into the body's mesh as a crater and keeps a record of each one
/// (HumanoidTissue.Craters): centre and outward normal in the body's rest pose, radius, the body
/// part carrying it. Craters on a body that overlap (a shotgun blast, a burst) are one hollow, and
/// a hollow is what holds blood. Its shape comes from the game: the game models each chain of the
/// body as a column round an axis up its rest pose with the skin at a radius per height and angle
/// (HumanoidTissue.AxisAt45 / RestRadius47), and cuts move the skin in toward the axis by the depth
/// it draws (DrawnAtRest60, every crater's share included). A grid laid round that column over the
/// hollow gives its skin and floor (0.5.7's first try guessed the skin's curve and put the rim
/// almost at the floor), and HumanoidTissue.FromRest60 carries it onto the body as it lies now.
/// Blood stands level in it, from the floor's lowest point up to the lowest level at which it would
/// run out over the rim (filled outward from the lowest point, SpillLevel), and how much it holds
/// at a level is what lies between the floor and that level.
///
/// The blood is the game's own bleeding: drips the game starts in a hollow that holds blood stay in
/// it (the game skips them) until it is full; then the same amount runs over the rim's lowest point,
/// and when the body is turned so the hollow no longer holds it, it pours out. Shots go clean
/// through, and a body lying on its back bleeds from the exits underneath; that end of the wound is
/// pressed against the floor, so drips leaving the body near a hollow that holds blood
/// (ChannelReach) well up into it while it fills, and half of them still do once it is full.
/// Spilled blood is thrown as the game's droplets, which land and join the floor fluid.
///
/// Drawn as a level surface over the part of the hollow below it (CarlFlowBlob.shader): a mesh on
/// the same grid, each point where the level crosses that point's line from the skin down to the
/// floor, fading out where the floor comes up through the surface. The surface moves: rings where
/// blood falls in, sloshing when the body moves (Slosh), slow ripples all the time; with the
/// camera's depth texture it thins out where it meets the flesh and is hidden where nothing is
/// close under it.
/// </summary>
internal sealed partial class FlowCore
{
    // one of the game's craters
    private sealed class Wound
    {
        public RagdollBody Body;
        public HumanoidTissue Tissue;
        public HitZone Zone;
        public IntPtr BodyPtr;
        public int BodyId, Part, Chain;
        public Vector3 Rest, RestN;          // crater centre on the skin and its outward normal, rest pose
        public float Radius, Amount;         // rim radius (m); the game's amount (to see it grow)
        public bool Seen, Changed;           // in the game's list at the last read; new or grown since the one before
        public int Group;
    }

    private const int HollowGrid = 13;                  // points across a hollow's grid (13 x 13)
    private const float HoleDepth = 0.003f;             // the game cuts deeper than this: inside the hollow

    // one hollow (overlapping craters on one body) and the blood in it
    private sealed class Hollow
    {
        public RagdollBody Body;
        public HumanoidTissue Tissue;
        public HitZone Zone;                            // the biggest crater's body part: carries the grid
        public IntPtr BodyPtr;
        public int BodyId;
        public readonly List<Wound> Members = new();
        // the hollow in the rest pose: centre and outward normal of its craters, half width (m),
        // how much wider than its craters the grid had to be to take it all in
        public Vector3 C, N;
        public float E, Grow = 1f;
        // the grid lies on the skin as the game models it (HumanoidTissue.RestRadius47): the
        // biggest crater's chain is a column round an axis running up the rest pose, and the grid
        // runs round it (angle) and along it (height). Per point: the skin and the floor of the cut
        // (the skin moved in toward the axis by the game's cut depth there), as offsets from the
        // grid's centre S0 along T (round), up the axis and D (out)
        public int Chain;
        public float Th0, ThHalf, Rc, SkinScale = 1f;
        public Vector3 S0, T, D;
        public readonly Vector3[] SkinL = new Vector3[HollowGrid * HollowGrid];
        public readonly Vector3[] BotL = new Vector3[HollowGrid * HollowGrid];
        public readonly float[] Depth = new float[HollowGrid * HollowGrid];
        public bool Resample = true, Sampled;
        public float Deepest;
        public int Inside;                              // grid points inside the hollow
        // as the body lies now
        public float PoseAt;
        public Vector3 Mouth, Normal;                   // grid centre on the skin; outward normal
        public readonly Vector3[] Skin = new Vector3[HollowGrid * HollowGrid];
        public readonly Vector3[] Bottom = new Vector3[HollowGrid * HollowGrid];
        public readonly float[] Area = new float[HollowGrid * HollowGrid];     // m² each point's floor covers, seen from above
        public readonly bool[] Basin = new bool[HollowGrid * HollowGrid];      // under the rim's level and joined to the lowest point
        public float Floor, Rim;                        // lowest floor, and the level blood runs out at (world y)
        public Vector3 RimAt;                           // where it runs out
        public Vector3 BasinC;                          // the middle of what it holds, seen from above, and how far that reaches
        public float BasinR;
        public bool Holds;
        public float Cap;                               // ml it holds up to the rim
        public float Fill, SpillAcc, ShownFill, Level;  // ml, ml, ml (eased), world y of the surface
        public bool Matched, Logged;
        public GameObject View;
        public MeshRenderer Rend;
        public readonly VisState Vis = new();                    // FlowCore.Seen.cs
        public Mesh Mesh;
        public Vector3[] Verts;
        public Vector2[] Wet;
        // (0.6.4) the mesh's il2cpp arrays, filled by one memory copy (CopyIn), and what it was last
        // built for: unchanged level and pose = no rebuild
        public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3> VertsIl;
        public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector2> WetIl;
        public float BuiltLevel = float.NaN;
        public Vector3 BuiltMouth;
        // (0.6.4) where the body part was when last posed: still = posed only every 0.1 s
        public Vector3 ZonePos;
        public Quaternion ZoneRot;
        public Vector3 PrevMouth, Vel;                  // for sloshing
        public float PrevAt = -1f;
        public float TiltX, TiltZ, TiltVX, TiltVZ;      // the surface's slope from sloshing (rise per metre along x, z)
        public readonly Vector4[] Rip = new Vector4[4]; // drops fallen in: x, z, when (shader time), strength (m)
        public int RipNext;
        public float Seed;
        public Vector3 SurfC;                           // middle of the wet surface, and about how wide it is
        public float SurfR;
    }

    private readonly List<Wound> wounds = new();
    private readonly List<Hollow> hollows = new();
    private readonly Dictionary<int, RagdollBody> bodyById = new();
    private readonly List<Wound> groupBuf = new();
    private int[] groupOf = new int[128];
    private bool woundsBroken, zoneMissLogged, bowlsLogged;
    private float woundsReadAt;
    private int woundsLogged, hollowsLogged;
    private int capturedSinceLog, spillDropsSinceLog, openingsSinceLog;
    private float capturedMlSinceLog;
    private float spillTokens = 40f, spillRefillAt;

    private const int MaxWounds = 128;
    private const float MinCraterRadius = 0.008f;   // smaller craters hold next to nothing

    // called from ListBodies each time the scene's bodies are listed
    private void IndexBodies()
    {
        bodyById.Clear();
        vesselOf.Clear();                                      // (124: body ids are reused)
        bodyParts.Clear();
        smearParts.Clear();
        listedBodies.Clear();
        foreach (var b in bodies)
        {
            try
            {
                listedBodies.Add(b.Pointer);
                bodyById[b.Id] = b;
                var parts = b.Parts;
                if (parts == null) continue;
                var items = parts._items;
                int count = Math.Min(parts.Count, items != null ? items.Length : 0);
                for (int i = 0; i < count; i++)
                {
                    var z = items[i];
                    if (z == null) continue;
                    bodyParts.Add(z.transform);               // every limb: tells wound drips from pool drips
                    smearParts.Add(new SmearPart { Zone = z, Key = z.Pointer, Radius = LimbRadius(z.Region) });
                }
            }
            catch { /* skip this body */ }
        }
    }

    // ---------------------------------------------------------------- the game's drips

    /// Called for every droplet the game throws (not Sanguine's own). A slow drip that starts in a
    /// hollow holding blood stays in it (returns true: the game then skips the droplet).
    internal static bool OnGameDrop(Vector3 position, Vector3 velocity, float volume, BloodDroplets.Kind kind, int source, int part)
    {
        var core = self;
        if (core == null || core.woundsBroken || !Settings.Blood(Settings.CavityPooling) || volume <= 0f || core.hollows.Count == 0) return false;
        if (kind == BloodDroplets.Kind.Spray || kind == BloodDroplets.Kind.Puff) return false;   // impact spray, mist
        if (velocity.sqrMagnitude > 1.5f * 1.5f) return false;                                   // flung out: not seeping
        try { return core.KeepInWound(position, volume, source, part); }
        catch (Exception e) { core.BreakWounds(e); return false; }
    }

    private const float ChannelReach = 0.4f;     // a drip leaving the body this close to a hollow holding blood comes from its wound channel
    private int dripsNearUpSinceLog, dripsInSinceLog, dripsBelowSinceLog, dripsMovedSinceLog, dripsLogged;

    private bool KeepInWound(Vector3 p, float ml, int source, int part)
    {
        bool known = bodyById.ContainsKey(source);
        Hollow inIt = null, nearest = null;
        float bestIn = float.MaxValue, bestNear = float.MaxValue;
        foreach (var h in hollows)
        {
            if (!h.Holds || (known && h.BodyId != source)) continue;
            // in it: over the part that holds blood, between its floor and a little above where it runs out
            float bx = p.x - h.BasinC.x, bz = p.z - h.BasinC.z, b2 = bx * bx + bz * bz, inR = h.BasinR + 0.03f;
            if (b2 < inR * inR && p.y > h.Floor - 0.03f && p.y < h.Rim + 0.05f && b2 < bestIn) { bestIn = b2; inIt = h; }
            float d2 = (p - h.Mouth).sqrMagnitude;
            float nearR = ChannelReach + Math.Min(h.E, 0.15f);
            if (d2 < nearR * nearR && d2 < bestNear) { bestNear = d2; nearest = h; }
        }
        if (nearest == null && inIt == null) return false;                // no hollow holding blood near where it leaves
        dripsNearUpSinceLog++;
        var into = inIt ?? nearest;
        bool full = into.Fill >= into.Cap;
        string what;
        if (inIt != null) { dripsInSinceLog++; what = full ? "started in it, full: runs over the rim" : "started in it: kept"; }
        else
        {
            // The rest of the wound channel: the exit in the back of a body lying on it (or the
            // entry, lying face down). That end is pressed against the floor, so while the hollow
            // fills, the blood wells up into it; once it is full, half still comes up and runs
            // over its rim, the other half seeps out underneath.
            dripsBelowSinceLog++;
            if (full && rng.NextDouble() < 0.5) { what = "left through the channel, hollow full: let fall"; into = null; }
            else { dripsMovedSinceLog++; what = full ? "left through the channel: welled up and over the rim" : "left through the channel: welled up into it"; }
        }
        if (Settings.DebugLog.Value && dripsLogged < 8)
        {
            dripsLogged++;
            var h = inIt ?? nearest;
            Plugin.L.LogInfo($"Sanguine: drip from body {source}{(known ? "" : " (not a known body id)")}, part {part}, {ml:0.###} ml, " +
                             $"hollow ({h.Members.Count} craters) {Vector3.Distance(p, h.Mouth) * 100f:0} cm away, " +
                             $"{(h.Mouth.y - p.y) * 100f:0} cm below its mouth: {what}");
        }
        if (into == null) return false;
        if (full) Spill(into, ml);                              // full: the same amount runs over the rim
        else into.Fill += ml;
        // rings where it falls in; blood welling up from below surfaces somewhere in the pool
        AddRipple(into, inIt != null ? p : into.SurfC + new Vector3(((float)rng.NextDouble() - 0.5f) * into.SurfR, 0f, ((float)rng.NextDouble() - 0.5f) * into.SurfR), ml);
        capturedSinceLog++;
        capturedMlSinceLog += ml;
        return true;
    }

    private int putsTakenSinceLog, putsLogged;
    private float putMlSinceLog;

    /// Called for the game's body bleeding reaching a surface (BodyBlood.Put: most of what a body
    /// lying still bleeds goes this way, not as droplets; 0.5.7's first hollows only got the
    /// droplets, ~0.05 ml each, and stayed low). Blood leaving the body near a hollow of the same
    /// body that holds blood comes from its wound channel and wells up into it while it fills;
    /// once it is full, half still comes up and runs over the rim. Returns true: the game skips it.
    internal static bool OnBodyPut(BodyBlood blood, Vector3 p, float ml)
    {
        var core = self;
        if (core == null || core.woundsBroken || !Settings.Blood(Settings.CavityPooling) || !(ml > 0f) || core.hollows.Count == 0) return false;
        try
        {
            // cheap test first: a hollow holding blood anywhere near
            bool any = false;
            foreach (var h in core.hollows)
            {
                float r = ChannelReach + Math.Min(h.E, 0.15f);
                if (h.Holds && (p - h.Mouth).sqrMagnitude < r * r) { any = true; break; }
            }
            if (!any) return false;
            var body = blood.Body;
            if (body == null) return false;
            return core.TakeBodyPut(p, ml, body.Id);
        }
        catch (Exception e) { core.BreakWounds(e); return false; }
    }

    // (0.6.4) bleeding the clothes soaked up: 60 % of it also wells up into a hollow of the same
    // body that isn't full yet (the clothes keep theirs; nothing runs over the rim from here)
    internal static void OnClothTake(BodyBlood blood, Vector3 p, float ml)
    {
        var core = self;
        if (core == null || core.woundsBroken || !Settings.Blood(Settings.CavityPooling) || core.hollows.Count == 0) return;
        try
        {
            bool any = false;
            foreach (var h in core.hollows)
            {
                float r = ChannelReach + Math.Min(h.E, 0.15f);
                if (h.Holds && h.Fill < h.Cap && (p - h.Mouth).sqrMagnitude < r * r) { any = true; break; }
            }
            if (!any) return;
            var body = blood.Body;
            if (body == null) return;
            int id = body.Id;
            Hollow into = null;
            float best = float.MaxValue;
            foreach (var h in core.hollows)
            {
                if (!h.Holds || h.BodyId != id || h.Fill >= h.Cap) continue;
                float d2 = (p - h.Mouth).sqrMagnitude, r = ChannelReach + Math.Min(h.E, 0.15f);
                if (d2 < r * r && d2 < best) { best = d2; into = h; }
            }
            if (into == null) return;
            float add = Math.Min(ml * 0.6f, into.Cap - into.Fill);
            into.Fill += add;
            core.clothWelledSinceLog++;
            core.clothWelledMlSinceLog += add;
            if (rng.NextDouble() < 0.3) AddRipple(into, into.SurfC, add);
        }
        catch (Exception e) { core.BreakWounds(e); }
    }

    private int clothWelledSinceLog;
    private float clothWelledMlSinceLog;

    private bool TakeBodyPut(Vector3 p, float ml, int source)
    {
        Hollow into = null;
        float best = float.MaxValue;
        foreach (var h in hollows)
        {
            if (!h.Holds || h.BodyId != source) continue;
            float d2 = (p - h.Mouth).sqrMagnitude, r = ChannelReach + Math.Min(h.E, 0.15f);
            if (d2 < r * r && d2 < best) { best = d2; into = h; }
        }
        if (into == null) return false;
        bool full = into.Fill >= into.Cap;
        if (full && rng.NextDouble() < 0.5) return false;          // seeps out underneath
        if (Settings.DebugLog.Value && putsLogged < 4)
        {
            putsLogged++;
            Plugin.L.LogInfo($"Sanguine: body {source} bleeding {ml:0.###} ml onto a surface {Vector3.Distance(p, into.Mouth) * 100f:0} cm from its wound hollow " +
                             $"({into.Fill:0}/{into.Cap:0} ml): {(full ? "wells up and over the rim" : "wells up into it")}");
        }
        if (full) Spill(into, ml);
        else into.Fill += ml;
        AddRipple(into, into.SurfC + new Vector3(((float)rng.NextDouble() - 0.5f) * into.SurfR, 0f, ((float)rng.NextDouble() - 0.5f) * into.SurfR), ml);
        putsTakenSinceLog++;
        putMlSinceLog += ml;
        return true;
    }

    // a ring on the pool where blood falls in (at most one new ring every 0.3 s, so none cuts off)
    private static void AddRipple(Hollow h, Vector3 at, float ml)
    {
        float now = Time.timeSinceLevelLoad;
        int slot = h.RipNext & 3;
        var last = h.Rip[(slot + 3) & 3];
        if (last.w > 0f && now - last.z < 0.3f) return;
        h.Rip[slot] = new Vector4(at.x, at.z, now, Math.Clamp(0.00025f + ml * 0.0005f, 0.00025f, 0.0009f));
        h.RipNext = (slot + 1) & 3;
    }

    // ---------------------------------------------------------------- the game's craters

    // read twice a second; matched to last time's by body, part and place (craters grow and merge)
    private void ReadWounds(float now)
    {
        if (now < woundsReadAt) return;
        woundsReadAt = now + 0.5f;
        foreach (var w in wounds) { w.Seen = false; w.Changed = false; }
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected) continue;
            var t = HumanoidTissue.Of(b);
            if (t == null) continue;
            var items = GameWounds.Of(t);
            if (!items.There) continue;
            int n = items.Count;
            for (int i = 0; i < n; i++) NoteCrater(b, t, items[i]);
        }
        for (int i = wounds.Count - 1; i >= 0; i--)
            if (!wounds[i].Seen) wounds.RemoveAt(i);
        GroupWounds();
    }

    private void NoteCrater(RagdollBody b, HumanoidTissue t, GameWound c)
    {
        float r = c.Radius;
        if (!(r >= MinCraterRadius && r < 0.4f)) return;
        Vector3 nr = c.Normal;
        float nl = nr.magnitude;
        if (!(nl > 0.5f && nl < 1.5f) || !IsFiniteV(c.Rest)) return;
        nr /= nl;
        IntPtr bp = b.Pointer;
        Wound w = null;
        foreach (var k in wounds)
        {
            if (k.Seen || k.BodyPtr != bp || k.Part != c.Part) continue;
            float reach = Math.Max(Math.Max(k.Radius, r), 0.015f);
            if ((k.Rest - c.Rest).sqrMagnitude < reach * reach) { w = k; break; }
        }
        bool isNew = w == null;
        if (isNew)
        {
            if (wounds.Count >= MaxWounds) return;
            var zone = ZoneFor(b, c);
            if (zone == null) return;
            w = new Wound { Body = b, Zone = zone, BodyPtr = bp, BodyId = b.Id, Part = c.Part };
            wounds.Add(w);
            openingsSinceLog++;
        }
        w.Changed = isNew || Math.Abs(r - w.Radius) > 0.001f || Math.Abs(c.Amount - w.Amount) > 0.01f * Math.Max(Math.Abs(w.Amount), 0.001f)
                    || (w.Rest - c.Rest).sqrMagnitude > 0.002f * 0.002f;
        w.Seen = true;
        w.Tissue = t;
        w.Chain = c.Chain;
        w.Rest = c.Rest;
        w.RestN = nr;
        w.Radius = r;
        w.Amount = c.Amount;
        if (isNew && Settings.DebugLog.Value && woundsLogged < 6) LogCrater(w, c);
    }

    // the body part carrying a crater: the HitZone whose Index is the crater's Part (else the
    // Part-th of the body's parts), checked by carrying the crater onto it
    private HitZone ZoneFor(RagdollBody b, GameWound c)
    {
        // (182: the same few parts are asked for over and over while his wounds are gone through)
        int f = Time.frameCount;
        if (f != zoneKnownAt) { zoneKnownAt = f; zoneKnown.Clear(); }
        var key = (b.Pointer, c.Part);
        if (zoneKnown.TryGetValue(key, out var z0)) return z0;
        var z1 = ZoneOf(b, c);
        if (z1 != null) zoneKnown[key] = z1;
        return z1;
    }
    private int zoneKnownAt = -1;
    private readonly Dictionary<(IntPtr, int), HitZone> zoneKnown = new();
    private HitZone ZoneOf(RagdollBody b, GameWound c)
    {
        var parts = b.Parts;
        if (parts == null) return null;
        var items = parts._items;
        int count = Math.Min(parts.Count, items != null ? items.Length : 0);
        HitZone byIndex = null;
        HitZone byPos = c.Part >= 0 && c.Part < count ? items[c.Part] : null;
        for (int i = 0; i < count && byIndex == null; i++)
        {
            var z = items[i];
            if (z != null && z.Index == c.Part) byIndex = z;
        }
        if (Fits(byIndex, c.Rest, out float d1)) return byIndex;
        if (Fits(byPos, c.Rest, out float d2)) return byPos;
        if (!zoneMissLogged && Settings.DebugLog.Value)
        {
            zoneMissLogged = true;
            Plugin.L.LogInfo($"Sanguine: wound crater on part {c.Part} of body {b.Id}: no body part fits it " +
                             $"(by index {(byIndex != null ? $"{d1:0.00} m off" : "none")}, by position {(byPos != null ? $"{d2:0.00} m off" : "none")})");
        }
        return null;
    }

    private static bool Fits(HitZone z, Vector3 rest, out float off)
    {
        off = -1f;
        if (z == null) return false;
        Vector3 p = HumanoidTissue.FromRest60(z, rest);
        if (!IsFiniteV(p)) return false;
        off = (p - z.transform.position).magnitude;
        return off < 0.7f;
    }

    private static bool IsFiniteV(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    private void LogCrater(Wound w, GameWound c)
    {
        woundsLogged++;
        float drawn = -1f;
        try { drawn = w.Tissue.DrawnAtRest60(c.Chain, c.Rest); } catch { }
        Vector3 m = HumanoidTissue.FromRest60(w.Zone, w.Rest);
        Vector3 n = HumanoidTissue.FromRest60(w.Zone, w.Rest + w.RestN * 0.05f) - m;
        float ny = n.sqrMagnitude > 1e-8f ? n.normalized.y : 0f;
        string facing = ny > 0.3f ? "up" : ny < -0.3f ? "down" : "sideways";
        Plugin.L.LogInfo($"Sanguine: wound crater on body {w.BodyId}, part {c.Part} ({w.Zone.Region}), chain {c.Chain}: " +
                         $"radius {c.Radius * 100f:0.0} cm, cut {drawn * 100f:0.0} cm deep at its centre, amount {c.Amount:0.###}, " +
                         $"cap {c.Cap:0.###}, exit {c.Exit}; {(m - w.Zone.transform.position).magnitude * 100f:0} cm from its part's centre, facing {facing} ({ny:0.00})");
    }

    // ---------------------------------------------------------------- hollows

    // Craters on one body close enough to overlap make one hollow. Each hollow keeps its blood
    // from one read to the next (found again by place); hollows that join pour theirs together.
    private void GroupWounds()
    {
        int n = wounds.Count;
        if (groupOf.Length < n) groupOf = new int[n * 2];
        for (int i = 0; i < n; i++) groupOf[i] = i;
        for (int i = 0; i < n; i++)
        {
            var a = wounds[i];
            for (int j = i + 1; j < n; j++)
            {
                var b = wounds[j];
                if (b.BodyPtr != a.BodyPtr) continue;
                float reach = (a.Radius + b.Radius) * 1.4f + 0.01f;
                if ((a.Rest - b.Rest).sqrMagnitude < reach * reach) Join(i, j);
            }
        }
        for (int i = 0; i < n; i++) wounds[i].Group = Root(i);
        foreach (var h in hollows) h.Matched = false;

        for (int g = 0; g < n; g++)
        {
            if (wounds[g].Group != g) continue;
            groupBuf.Clear();
            for (int i = g; i < n; i++) if (wounds[i].Group == g) groupBuf.Add(wounds[i]);

            // the grid's frame in the rest pose: centred on the craters, facing their way, wide
            // enough to take in their rims
            Vector3 c = Vector3.zero, ns = Vector3.zero;
            float wsum = 0f;
            Wound big = null;
            bool grown = false;
            foreach (var m in groupBuf)
            {
                float wt = m.Radius * m.Radius;
                c += m.Rest * wt;
                ns += m.RestN * wt;
                wsum += wt;
                if (big == null || m.Radius > big.Radius) big = m;
                grown |= m.Changed;
            }
            c /= wsum;
            Vector3 nrm = ns.sqrMagnitude > 1e-6f ? ns.normalized : big.RestN;
            float e = 0f;
            foreach (var m in groupBuf)
            {
                Vector3 d = m.Rest - c;
                d -= nrm * Vector3.Dot(d, nrm);
                e = Math.Max(e, d.magnitude + m.Radius * 1.6f);
            }
            e = Math.Clamp(e, 0.02f, MaxHollowE);

            // the hollow this was last time (the fullest, if it joined others: they pour into it)
            Hollow hol = null;
            foreach (var h in hollows)
            {
                if (h.Matched || h.BodyPtr != big.BodyPtr) continue;
                float reach = Math.Max(h.E, e);
                if ((h.C - c).sqrMagnitude > reach * reach) continue;
                if (hol == null) { hol = h; continue; }
                var keep = h.Fill > hol.Fill ? h : hol;
                var gone = keep == h ? hol : h;
                keep.Fill += gone.Fill;
                keep.SpillAcc += gone.SpillAcc;
                gone.Fill = gone.SpillAcc = gone.ShownFill = 0f;
                hol = keep;
            }
            bool isNew = hol == null;
            if (isNew)
            {
                hol = new Hollow { PoseAt = -1f, Seed = (float)rng.NextDouble() * 100f };
                hollows.Add(hol);
            }
            e = Math.Clamp(e * hol.Grow, 0.02f, MaxHollowE);             // as wide as the cut turned out to be last time
            bool moved = isNew || hol.Members.Count != groupBuf.Count || (hol.C - c).sqrMagnitude > 0.002f * 0.002f
                         || Math.Abs(hol.E - e) > 0.002f || Vector3.Dot(hol.N, nrm) < 0.999f;
            hol.Members.Clear();
            hol.Members.AddRange(groupBuf);
            hol.Body = big.Body;
            hol.Tissue = big.Tissue;
            hol.Zone = big.Zone;
            hol.BodyPtr = big.BodyPtr;
            hol.BodyId = big.BodyId;
            if (moved)
            {
                hol.C = c;
                hol.N = nrm;
                hol.E = e;
            }
            if (moved || grown || !hol.Sampled) hol.Resample = true;
            hol.Matched = true;
        }
        for (int i = hollows.Count - 1; i >= 0; i--)
            if (!hollows[i].Matched) RemoveHollow(i, true);
    }

    private int Root(int i)
    {
        while (groupOf[i] != i) { groupOf[i] = groupOf[groupOf[i]]; i = groupOf[i]; }
        return i;
    }

    private void Join(int a, int b)
    {
        a = Root(a); b = Root(b);
        if (a == b) return;
        if (a < b) groupOf[b] = a; else groupOf[a] = b;          // the lowest index is the root
    }

    private const float MaxHollowE = 0.3f;              // half width of the widest hollow grid (m)
    private readonly List<int> chainBuf = new();
    private int grewLogged;

    // The hollow's grid on the skin, and how deep the game cuts the flesh at each point. The skin
    // is the game's own model of it (HumanoidTissue.RestRadius47): each chain of the body is a
    // column round an axis running up its rest pose (AxisAt45), the skin this far out from it at
    // each height and angle round it, and a cut moves the skin in toward the axis by the depth
    // the game draws there (DrawnAtRest60). The grid runs round the column (angle) and along it
    // (height), centred on the hollow's craters. Where the cut still runs off the grid's edge, the
    // grid is made wider for the next look, until the hollow fits (MaxHollowE).
    private void SampleHollow(Hollow h)
    {
        h.Resample = false;
        if (h.Tissue == null || h.Zone == null || h.Members.Count == 0) return;
        var t = h.Tissue;
        Wound big = h.Members[0];
        chainBuf.Clear();
        foreach (var w in h.Members)
        {
            if (w.Radius > big.Radius) big = w;
            if (!chainBuf.Contains(w.Chain)) chainBuf.Add(w.Chain);
        }
        h.Chain = big.Chain;

        // the skin's radius the game gives, checked against the biggest crater's centre (which is
        // on the skin): scaled to fit if the two disagree
        Vector3 axB = t.AxisAt45(h.Chain, big.Rest);
        Vector3 db = big.Rest - axB; db.y = 0f;
        float rBig = db.magnitude;
        float rGame = SkinRadius(t, h.Chain, big.Rest);
        h.SkinScale = rGame > 0.005f && rBig > 0.005f ? Math.Clamp(rBig / rGame, 0.5f, 2f) : 1f;
        h.Rc = rBig > 0.02f ? rBig : 0.1f;

        // the grid's centre: the craters' middle, seen from the axis
        Vector3 ax0 = t.AxisAt45(h.Chain, h.C);
        Vector3 dc = h.C - ax0; dc.y = 0f;
        if (dc.sqrMagnitude < 1e-6f) dc = db;
        if (dc.sqrMagnitude < 1e-6f) dc = Vector3.right;
        h.Th0 = MathF.Atan2(dc.z, dc.x);
        h.ThHalf = Math.Min(h.E / h.Rc, 2.8f);                       // never all the way round
        h.T = new Vector3(-MathF.Sin(h.Th0), 0f, MathF.Cos(h.Th0));
        h.D = new Vector3(MathF.Cos(h.Th0), 0f, MathF.Sin(h.Th0));
        h.S0 = SkinRest(h, t, h.C.y, h.Th0, out _);

        float deepest = 0f;
        int inside = 0;
        bool edgeCut = false;
        for (int iy = 0, k = 0; iy < HollowGrid; iy++)
        {
            float y = h.C.y + (iy * 2f / (HollowGrid - 1) - 1f) * h.E;
            Vector3 ax = t.AxisAt45(h.Chain, new Vector3(0f, y, 0f));
            for (int ix = 0; ix < HollowGrid; ix++, k++)
            {
                float th = h.Th0 + (ix * 2f / (HollowGrid - 1) - 1f) * h.ThHalf;
                var dir = new Vector3(MathF.Cos(th), 0f, MathF.Sin(th));
                Vector3 s = SkinAt(h, t, ax, y, dir);
                // the depth drawn there: the deepest any of the hollow's chains cuts it
                float d = 0f;
                foreach (int ch in chainBuf)
                {
                    float dd;
                    try { dd = t.DrawnAtRest60(ch, s); } catch { dd = 0f; }
                    if (dd > d && dd < 0.5f) d = dd;
                }
                h.Depth[k] = d;
                h.SkinL[k] = Local(h, s);
                h.BotL[k] = Local(h, s - dir * d);
                if (d > HoleDepth) inside++;
                if (d > 0.005f && (ix == 0 || iy == 0 || ix == HollowGrid - 1 || iy == HollowGrid - 1)) edgeCut = true;
                deepest = Math.Max(deepest, d);
            }
        }
        if (inside == 0)
        {
            // the game said nothing is cut here (shouldn't happen): a bowl under each crater, as
            // deep as 0.7 x its radius
            if (!bowlsLogged && Settings.DebugLog.Value)
            {
                bowlsLogged = true;
                Plugin.L.LogInfo($"Sanguine: the game gives no cut depth across a wound hollow on body {h.BodyId} ({h.Members.Count} craters): guessing bowls");
            }
            for (int k = 0; k < h.Depth.Length; k++)
            {
                Vector3 s = h.S0 + h.T * h.SkinL[k].x + Vector3.up * h.SkinL[k].y + h.D * h.SkinL[k].z;
                float d = 0f;
                foreach (var w in h.Members)
                {
                    float f = 1f - (w.Rest - s).sqrMagnitude / (w.Radius * w.Radius);
                    if (f > 0f) d = Math.Max(d, 0.7f * w.Radius * f);
                }
                Vector3 dir = s - h.S0 + h.D * h.Rc;                     // (about) out from the axis
                dir.y = 0f;
                dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : h.D;
                h.Depth[k] = d;
                h.BotL[k] = Local(h, s - dir * d);
                if (d > HoleDepth) inside++;
                deepest = Math.Max(deepest, d);
            }
        }
        h.Deepest = deepest;
        h.Inside = inside;
        h.Sampled = true;

        // the cut runs off the grid: look again over a wider one
        if (edgeCut && h.E < MaxHollowE - 0.005f)
        {
            float wider = Math.Min(MaxHollowE, h.E * 1.5f);
            h.Grow *= wider / h.E;
            h.E = wider;
            h.Resample = true;
            if (Settings.DebugLog.Value && grewLogged < 6)
            {
                grewLogged++;
                Plugin.L.LogInfo($"Sanguine: wound hollow on body {h.BodyId} is cut past its grid's edge: looking again {wider * 200f:0} cm across");
            }
        }
    }

    private static float SkinRadius(HumanoidTissue t, int chain, Vector3 rest)
    {
        float r;
        try { r = t.RestRadius47(chain, rest); } catch { r = -1f; }
        return float.IsFinite(r) ? r : -1f;
    }

    // the skin (rest pose) at this height, out this way from the axis
    private static Vector3 SkinAt(Hollow h, HumanoidTissue t, Vector3 axis, float y, Vector3 dir)
    {
        Vector3 a = new Vector3(axis.x, y, axis.z);
        float r = SkinRadius(t, h.Chain, a + dir * 0.1f) * h.SkinScale;
        if (!(r > 0.01f && r < 0.6f)) r = h.Rc;
        return a + dir * r;
    }

    private static Vector3 SkinRest(Hollow h, HumanoidTissue t, float y, float th, out Vector3 dir)
    {
        dir = new Vector3(MathF.Cos(th), 0f, MathF.Sin(th));
        return SkinAt(h, t, t.AxisAt45(h.Chain, new Vector3(0f, y, 0f)), y, dir);
    }

    // a rest-pose point as an offset from the grid's centre: round (T), up the axis, out (D)
    private static Vector3 Local(Hollow h, Vector3 p)
    {
        Vector3 r = p - h.S0;
        return new Vector3(Vector3.Dot(r, h.T), r.y, Vector3.Dot(r, h.D));
    }

    // Where the hollow is as the body lies now: its skin and floor at every grid point, the floor's
    // lowest point, the rim's lowest point (where blood would run out), and how much it holds.
    private static void PoseHollow(Hollow h)
    {
        // the rest pose to the world near the hollow (the game's own mapping, at four points)
        var z = h.Zone;
        Vector3 m = HumanoidTissue.FromRest60(z, h.S0);
        Vector3 mt = (HumanoidTissue.FromRest60(z, h.S0 + h.T * 0.05f) - m) * 20f;
        Vector3 my = (HumanoidTissue.FromRest60(z, h.S0 + Vector3.up * 0.05f) - m) * 20f;
        Vector3 md = (HumanoidTissue.FromRest60(z, h.S0 + h.D * 0.05f) - m) * 20f;
        h.Mouth = m;
        h.Normal = md.sqrMagnitude > 1e-8f ? md.normalized : Vector3.up;
        const int G = HollowGrid;
        float floor = float.MaxValue;
        int seed = -1;
        for (int k = 0; k < G * G; k++)
        {
            Vector3 s = h.SkinL[k], b = h.BotL[k];
            h.Skin[k] = m + mt * s.x + my * s.y + md * s.z;
            h.Bottom[k] = m + mt * b.x + my * b.y + md * b.z;
            if (h.Depth[k] > HoleDepth && h.Bottom[k].y < floor) { floor = h.Bottom[k].y; seed = k; }
        }
        // how much floor each point stands for, seen from above
        for (int iy = 0, k = 0; iy < G; iy++)
            for (int ix = 0; ix < G; ix++, k++)
            {
                int x0 = Math.Max(ix - 1, 0), x1 = Math.Min(ix + 1, G - 1), y0 = Math.Max(iy - 1, 0), y1 = Math.Min(iy + 1, G - 1);
                Vector3 du = (h.Bottom[iy * G + x1] - h.Bottom[iy * G + x0]) / (x1 - x0);
                Vector3 dv = (h.Bottom[y1 * G + ix] - h.Bottom[y0 * G + ix]) / (y1 - y0);
                h.Area[k] = Math.Abs(du.x * dv.z - du.z * dv.x);
            }
        h.Floor = floor;
        h.Holds = false;
        h.Cap = 0f;
        if (seed < 0) return;
        // The level blood runs out at: rising from the floor's lowest point, the lowest level at
        // which it reaches the grid's edge (outside the hollow) - the lowest gap in the rim.
        float spill = SpillLevel(h, seed, out int rimK);
        h.Rim = spill - 0.002f;                                       // the surface stays a little under it
        h.RimAt = h.Skin[rimK];
        if (h.Rim - floor <= 0.003f) return;
        // the points under that level, joined to the lowest one
        MarkBasin(h, seed, h.Rim);
        // where it lies, seen from above (drips starting there are in it)
        float bx = 0f, bz = 0f;
        int bn = 0;
        for (int k = 0; k < G * G; k++) if (h.Basin[k]) { bx += h.Bottom[k].x; bz += h.Bottom[k].z; bn++; }
        h.BasinC = new Vector3(bx / bn, floor, bz / bn);
        float br = 0f;
        for (int k = 0; k < G * G; k++)
            if (h.Basin[k])
            {
                float ddx = h.Bottom[k].x - h.BasinC.x, ddz = h.Bottom[k].z - h.BasinC.z;
                br = Math.Max(br, ddx * ddx + ddz * ddz);
            }
        h.BasinR = MathF.Sqrt(br);
        h.Holds = true;
        h.Cap = Volume(h, h.Rim) * 1e6f * CavityScale();
    }

    private static readonly float[] floodH = new float[HollowGrid * HollowGrid];
    private static readonly int[] floodQ = new int[HollowGrid * HollowGrid];
    private static readonly bool[] floodSeen = new bool[HollowGrid * HollowGrid];

    // Fills from the seed, always over the lowest point next to what is filled so far; the
    // highest point it had to fill over before it reached the grid's edge is where it runs out.
    private static float SpillLevel(Hollow h, int seed, out int rimK)
    {
        const int G = HollowGrid;
        Array.Clear(floodSeen, 0, floodSeen.Length);
        int qn = 0;
        floodQ[qn++] = seed;
        floodSeen[seed] = true;
        float most = float.MinValue;
        rimK = seed;
        while (qn > 0)
        {
            // the lowest point waiting (a plain search: at most 169)
            int bi = 0;
            for (int i = 1; i < qn; i++) if (h.Bottom[floodQ[i]].y < h.Bottom[floodQ[bi]].y) bi = i;
            int k = floodQ[bi];
            floodQ[bi] = floodQ[--qn];
            float y = h.Bottom[k].y;
            if (y > most) { most = y; rimK = k; }
            int ix = k % G, iy = k / G;
            if (ix == 0 || iy == 0 || ix == G - 1 || iy == G - 1) return most;
            for (int dir = 0; dir < 4; dir++)
            {
                int j = dir == 0 ? k + 1 : dir == 1 ? k - 1 : dir == 2 ? k + G : k - G;
                if (floodSeen[j]) continue;
                floodSeen[j] = true;
                floodQ[qn++] = j;
            }
        }
        return most;
    }

    private static void MarkBasin(Hollow h, int seed, float level)
    {
        const int G = HollowGrid;
        Array.Clear(h.Basin, 0, h.Basin.Length);
        int qn = 0;
        floodQ[qn++] = seed;
        h.Basin[seed] = true;
        while (qn > 0)
        {
            int k = floodQ[--qn];
            int ix = k % G, iy = k / G;
            for (int dir = 0; dir < 4; dir++)
            {
                int jx = ix + (dir == 0 ? 1 : dir == 1 ? -1 : 0), jy = iy + (dir == 2 ? 1 : dir == 3 ? -1 : 0);
                if (jx < 0 || jy < 0 || jx >= G || jy >= G) continue;
                int j = jy * G + jx;
                if (h.Basin[j] || h.Bottom[j].y >= level) continue;
                h.Basin[j] = true;
                floodQ[qn++] = j;
            }
        }
    }

    private static float CavityScale() => Math.Clamp(Settings.CavitySize.Value, 0.1f, 5f);

    // m³ of blood standing in the hollow up to this height
    private static float Volume(Hollow h, float level)
    {
        float sum = 0f;
        for (int k = 0; k < h.Depth.Length; k++)
            if (h.Basin[k] && level > h.Bottom[k].y) sum += (level - h.Bottom[k].y) * h.Area[k];
        return sum;
    }

    // the height blood stands at with this much in the hollow
    private static float LevelFor(Hollow h, float ml)
    {
        float want = ml * 1e-6f / CavityScale();
        float lo = h.Floor, hi = h.Rim;
        if (want <= 0f) return lo;
        if (Volume(h, hi) <= want) return hi;
        for (int i = 0; i < 22; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (Volume(h, mid) < want) lo = mid; else hi = mid;
        }
        return 0.5f * (lo + hi);
    }

    private void LogHollow(Hollow h)
    {
        h.Logged = true;
        hollowsLogged++;
        int basin = 0;
        foreach (bool b in h.Basin) if (b) basin++;
        Plugin.L.LogInfo($"Sanguine: wound hollow on body {h.BodyId}: {h.Members.Count} crater(s) on chain {h.Chain}, grid {h.E * 200f:0} cm across " +
                         $"({h.ThHalf * 2f * 57.3f:0} degrees round a skin {h.Rc * 100f:0.0} cm from its axis, the game's skin radius x{h.SkinScale:0.00}), " +
                         $"{h.Inside} of {HollowGrid * HollowGrid} points cut, up to {h.Deepest * 100f:0.0} cm deep; " +
                         $"{(h.Rim - h.Floor) * 100f:0.0} cm from its floor up to where it runs out, {basin} points under that, holds {h.Cap:0} ml, facing up {h.Normal.y:0.00}");
    }

    // ---------------------------------------------------------------- per frame

    private void UpdateCavities(float dt)
    {
        if (woundsBroken || !Settings.Blood(Settings.CavityPooling))
        {
            if (wounds.Count > 0 || hollows.Count > 0) ClearWounds();
            return;
        }
        float now = Time.time;
        try
        {
            ReadWounds(now);
            // the shape of one hollow that changed a frame (each is 169 questions to the game; 0.6.3
            // asked up to 3 in one frame every 0.5 s: hitches)
            foreach (var hs in hollows)
                if (hs.Resample) { SampleHollow(hs); samplesSinceLog++; break; }
            for (int i = hollows.Count - 1; i >= 0; i--)
            {
                var h = hollows[i];
                if (h.Body == null || h.Body.WasCollected || h.Zone == null || h.Zone.WasCollected) { RemoveHollow(i, false); continue; }
                if (!h.Sampled) continue;
                // empty hollows only need to know now and then whether they face up
                // (0.6.4) and filled ones only when their body part moved (else every 0.1 s too)
                bool due = now >= h.PoseAt;
                if (!due && (h.Fill > 0f || h.ShownFill > 0.01f))
                {
                    var zt = h.Zone.transform;
                    Vector3 zp = zt.position;
                    Quaternion zr = zt.rotation;
                    due = (zp - h.ZonePos).sqrMagnitude > 1e-6f || Quaternion.Dot(zr, h.ZoneRot) < 0.99999f;
                    if (due) { h.ZonePos = zp; h.ZoneRot = zr; }
                }
                if (due) { h.PoseAt = now + 0.1f; PoseHollow(h); posesSinceLog++; }
                if (h.Fill > 0f || h.ShownFill > 0.01f) Slosh(h, now);
                if (h.Holds)
                {
                    if (h.Fill > h.Cap) { Spill(h, h.Fill - h.Cap); h.Fill = h.Cap; }   // tipped a little, or cut shallower: the excess runs over
                }
                else if (h.Fill > 0f)
                {
                    // turned over: it all runs out within about a second
                    float pour = Math.Min(h.Fill, Math.Max(h.Fill * 2.5f, 3f) * dt);
                    h.Fill -= pour;
                    Spill(h, pour);
                }
                if (h.SpillAcc >= 0.15f) Spill(h, 0f);                                     // what is still running over
                h.ShownFill += (Math.Min(h.Fill, h.Cap) - h.ShownFill) * Math.Min(1f, dt * 2.5f);   // the level rises smoothly
                ShowHollow(h);
                if (!h.Logged && h.Holds && h.Fill > 0.5f && Settings.DebugLog.Value && hollowsLogged < 6) LogHollow(h);
            }
        }
        catch (Exception e) { BreakWounds(e); }
    }

    // The surface leans against the body's acceleration (level under gravity minus acceleration)
    // and swings back, damped: it sloshes when the body is moved, dropped or hit. Thick blood
    // barely swings.
    private static void Slosh(Hollow h, float now)
    {
        float dt = now - h.PrevAt;
        if (h.PrevAt < 0f || dt <= 0f || dt > 0.12f)
        {
            h.PrevAt = now; h.PrevMouth = h.Mouth; h.Vel = Vector3.zero;
            return;
        }
        Vector3 vel = (h.Mouth - h.PrevMouth) / dt;
        Vector3 acc = (vel - h.Vel) / dt;
        h.PrevAt = now; h.PrevMouth = h.Mouth; h.Vel = vel;
        float tx = -acc.x / 9.81f, tz = -acc.z / 9.81f;
        float tl = MathF.Sqrt(tx * tx + tz * tz);
        if (tl > 0.35f) { tx *= 0.35f / tl; tz *= 0.35f / tl; }
        float omega = MathF.PI * 2f * 2.2f, zeta = 0.12f + 0.6f * Settings.Jelly;
        float step = Math.Min(dt, 0.05f);
        h.TiltVX += (omega * omega * (tx - h.TiltX) - 2f * zeta * omega * h.TiltVX) * step;
        h.TiltVZ += (omega * omega * (tz - h.TiltZ) - 2f * zeta * omega * h.TiltVZ) * step;
        h.TiltX += h.TiltVX * step;
        h.TiltZ += h.TiltVZ * step;
    }

    private float woundSeenAt = -99f;

    // the pools' soft edges use the camera's depth texture: wanted while one is in view
    private bool WoundPoolInView()
    {
        if (Time.unscaledTime - woundSeenAt < 3f) return true;
        bool known = CameraPos(out Vector3 eye);
        foreach (var h in hollows)
        {
            if (h.Rend == null || h.View == null || !h.View.activeSelf) continue;
            if (known && (h.View.transform.position - eye).sqrMagnitude > MirrorNear * MirrorNear) continue;
            bool seen;
            if (visWorking) seen = SeenLately(h.Vis);
            else try { seen = h.Rend.isVisible; }
            catch { seen = true; }
            if (!seen) continue;
            woundSeenAt = Time.unscaledTime;
            return true;
        }
        return false;
    }

    private void RemoveHollow(int i, bool pour)
    {
        var h = hollows[i];
        float ml = h.Fill + h.SpillAcc;
        if (pour && ml > 0.05f)
        {
            // its craters are gone from the game's list: joined a neighbour (it takes the blood),
            // else healed over or cut away (the blood falls)
            Hollow into = null;
            float best = 0.12f * 0.12f;
            foreach (var k in hollows)
            {
                if (k == h || !k.Matched || k.BodyPtr != h.BodyPtr) continue;
                float d2 = (k.Mouth - h.Mouth).sqrMagnitude;
                if (d2 < best) { best = d2; into = k; }
            }
            if (into != null) into.Fill += ml;
            else DropToFloor(h.Mouth + h.Normal * 0.01f, ml);
        }
        DestroyHollowView(h);
        hollows.RemoveAt(i);
    }

    private static void DestroyHollowView(Hollow h)
    {
        if (h.View != null) Object.Destroy(h.View);
        if (h.Mesh != null) Object.Destroy(h.Mesh);
        h.View = null;
        h.Mesh = null;
        h.Rend = null;
    }

    private void ClearWounds()
    {
        foreach (var h in hollows) DestroyHollowView(h);
        hollows.Clear();
        wounds.Clear();
    }

    private void BreakWounds(Exception e)
    {
        woundsBroken = true;
        ClearWounds();
        Plugin.L.LogWarning($"Sanguine: pools in wounds are off in this game build: {e.Message}");
    }

    // ---------------------------------------------------------------- spilling

    // down the skin from the hollow: the way its rim is lowest
    private static Vector3 Downhill(Vector3 n)
    {
        Vector3 g = new Vector3(0f, -1f, 0f) + n * n.y;
        if (g.sqrMagnitude < 1e-4f) g = Vector3.Cross(n, Vector3.forward);
        return g.sqrMagnitude > 1e-6f ? g.normalized : Vector3.right;
    }

    private void Spill(Hollow h, float ml)
    {
        h.SpillAcc += ml;
        float now = Time.time;
        if (now > spillRefillAt) { spillTokens = Math.Min(40f, spillTokens + (now - spillRefillAt) * 40f); spillRefillAt = now; }

        // over the lowest point of the rim and on down the body; turned over, it pours out of the mouth
        Vector3 down = Downhill(h.Normal);
        Vector3 from = h.Holds ? h.RimAt + down * 0.005f + h.Normal * 0.004f : h.Mouth + h.Normal * 0.006f;
        Vector3 dir = (down + Vector3.down * 0.6f).normalized;

        // a few drops a frame; bigger drops when a lot pours at once
        float chunk = Math.Max(0.15f, h.SpillAcc / 6f);
        for (int k = 0; k < 6 && h.SpillAcc >= 0.15f; k++)
        {
            float ml1 = Math.Min(chunk, h.SpillAcc);
            h.SpillAcc -= ml1;
            var v = dir * (0.25f + 0.2f * (float)rng.NextDouble()) + Vector3.down * 0.25f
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

    // ---------------------------------------------------------------- drawing

    private MaterialPropertyBlock woundBlock;

    private static void HideHollow(Hollow h)
    {
        if (h.View != null && h.View.activeSelf) h.View.SetActive(false);
    }

    private void ShowHollow(Hollow h)
    {
        if (blobMat == null) return;                       // shader missing: hollows still fill and spill
        if (!h.Holds || h.Cap <= 0f || h.ShownFill < 0.2f) { HideHollow(h); return; }
        if (opens.Count > 0 && FillsWound(h)) { HideHollow(h); return; }      // (our own hole is there: it stands in that, FlowCore.Open.cs)
        float level = LevelFor(h, h.ShownFill);
        if (level <= h.Floor + 0.0005f) { HideHollow(h); return; }
        h.Level = level;
        if (h.View == null) MakeHollowView(h);
        else if (MathF.Abs(level - h.BuiltLevel) < 0.0002f && (h.Mouth - h.BuiltMouth).sqrMagnitude < 1e-6f)
        {
            SetHollowLook(h);                              // same surface: only the slosh / ripples move
            return;
        }

        // Each grid point's surface point: where the level crosses its line from the skin down to
        // the floor. Wet where the floor there is under the level, fading out over the last 2.5 mm
        // (the floor coming up through the surface); dry outside the hollow.
        var origin = new Vector3(h.Mouth.x, level, h.Mouth.z);
        float sx = 0f, sz = 0f, wetArea = 0f;
        int wetN = 0;
        for (int k = 0; k < h.Depth.Length; k++)
        {
            Vector3 s = h.Skin[k], b = h.Bottom[k];
            float span = s.y - b.y;
            float t = span > 1e-4f ? Math.Clamp((s.y - level) / span, 0f, 1f) : 1f;
            Vector3 p = s + (b - s) * t;
            p.y = level;
            // how deep the blood stands over the floor here (below 0 outside it: the shader puts the
            // edge where this crosses 0 between points)
            float under = level - b.y;
            float wet = h.Basin[k] ? under : Math.Min(under, -0.002f);
            h.Verts[k] = p - origin;
            h.Wet[k] = new Vector2(wet, 0f);
            if (wet > 0.001f) { sx += p.x; sz += p.z; wetN++; wetArea += h.Area[k]; }
        }
        h.SurfC = wetN > 0 ? new Vector3(sx / wetN, level, sz / wetN) : origin;
        h.SurfR = Math.Max(0.005f, MathF.Sqrt(wetArea / MathF.PI));
        CopyIn(h.Verts, h.VertsIl, h.Verts.Length);
        CopyIn(h.Wet, h.WetIl, h.Wet.Length);
        h.Mesh.vertices = h.VertsIl;
        h.Mesh.uv = h.WetIl;
        h.BuiltLevel = level;
        h.BuiltMouth = h.Mouth;
        meshBuildsSinceLog++;
        h.Mesh.bounds = new Bounds(Vector3.zero, new Vector3(h.E * 3.2f, 0.2f, h.E * 3.2f));
        var t0 = h.View.transform;
        t0.position = origin;
        t0.rotation = Quaternion.identity;
        t0.localScale = Vector3.one;
        SetHollowLook(h);
    }

    private void SetHollowLook(Hollow h)
    {
        float level = h.Level;
        // sloshing may lean it no more than keeps its edge in the blood
        float depth = level - h.Floor;
        float tilt = MathF.Sqrt(h.TiltX * h.TiltX + h.TiltZ * h.TiltZ), most = Math.Min(0.4f, 0.6f * depth / h.SurfR);
        float k1 = tilt > most ? most / tilt : 1f;
        var blk = woundBlock ??= new MaterialPropertyBlock();
        blk.Clear();
        blk.SetVector(Id("_CFPoolC"), new Vector4(h.SurfC.x, level, h.SurfC.z, h.SurfR));
        // x: hidden where nothing is this close under it (it would hang in the air): a little more than it is deep
        blk.SetVector(Id("_CFPool"), new Vector4(Math.Clamp(depth + 0.03f, 0.03f, 0.4f), Math.Clamp(h.ShownFill / h.Cap, 0f, 1f), h.Seed, depth));
        blk.SetVector(Id("_CFSlosh"), new Vector4(h.TiltX * k1, h.TiltZ * k1, 0f, 0f));
        blk.SetVector(Id("_CFRip0"), h.Rip[0]);
        blk.SetVector(Id("_CFRip1"), h.Rip[1]);
        blk.SetVector(Id("_CFRip2"), h.Rip[2]);
        blk.SetVector(Id("_CFRip3"), h.Rip[3]);
        h.Rend.SetPropertyBlock(blk);
        if (!h.View.activeSelf) h.View.SetActive(true);
    }

    // the surface mesh: the hollow's grid, two triangles per square (both sides drawn)
    private void MakeHollowView(Hollow h)
    {
        const int G = HollowGrid;
        h.Verts = new Vector3[G * G];
        h.Wet = new Vector2[G * G];
        var nrm = new Vector3[G * G];
        var tan = new Vector4[G * G];
        for (int i = 0; i < nrm.Length; i++) { nrm[i] = Vector3.up; tan[i] = new Vector4(1, 0, 0, 1); }
        var tri = new int[(G - 1) * (G - 1) * 6];
        int q = 0;
        for (int iy = 0; iy < G - 1; iy++)
            for (int ix = 0; ix < G - 1; ix++)
            {
                int a = iy * G + ix, b = a + 1, c = a + G, d = c + 1;
                tri[q++] = a; tri[q++] = c; tri[q++] = b;
                tri[q++] = b; tri[q++] = c; tri[q++] = d;
            }
        h.VertsIl = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3>(G * G);
        h.WetIl = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector2>(G * G);
        RawArraysOk(h.VertsIl);
        h.BuiltLevel = float.NaN;
        var m = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        m.vertices = h.VertsIl;
        m.uv = h.WetIl;
        m.normals = nrm.Il();
        m.tangents = tan.Il();
        m.triangles = tri;
        m.bounds = new Bounds(Vector3.zero, Vector3.one);
        h.Mesh = m;

        var go = new GameObject("CarlFlowWoundPool");
        go.transform.SetParent(root.transform, false);
        var mf = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
        mf.sharedMesh = m;
        var mr = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
        mr.sharedMaterial = blobMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;
        mr.lightProbeUsage = LightProbeUsage.BlendProbes;   // (0.6.4) lit by the level's probes (AirLight)
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        h.View = go;
        h.Rend = mr;
    }

    private string WoundStatus()
    {
        int up = 0, holding = 0;
        float fullest = 0f, fullCap = 0f, level = 0f, rim = 0f;
        foreach (var h in hollows)
        {
            if (h.Holds) up++;
            if (h.Fill >= 0.2f) holding++;
            if (h.Fill > fullest)
            {
                fullest = h.Fill; fullCap = h.Cap;
                level = h.Level > h.Floor ? h.Level - h.Floor : 0f;
                rim = h.Rim - h.Floor;
            }
        }
        string state = woundsBroken ? "broken" : Settings.Blood(Settings.CavityPooling) ? "on" : "off";
        return $"wound pools {state}: craters {wounds.Count} (new {openingsSinceLog}), hollows {hollows.Count} (facing up {up}, holding blood {holding}, " +
               $"fullest {fullest:0.#}/{fullCap:0.#} ml, {level * 100f:0.0} of {rim * 100f:0.0} cm deep), drips from bodies with hollows facing up {dripsNearUpSinceLog} " +
               $"(started in one {dripsInSinceLog}, elsewhere in its wound channel {dripsBelowSinceLog}, {dripsMovedSinceLog} of those welled up into it), " +
               $"drips kept in wounds {capturedSinceLog} ({capturedMlSinceLog:0.#} ml), body bleeding welled up into them {putsTakenSinceLog} ({putMlSinceLog:0.#} ml), " +
               $"soaked into clothes and welled up {clothWelledSinceLog} ({clothWelledMlSinceLog:0.#} ml), spill drops {spillDropsSinceLog}, shapes sampled {samplesSinceLog}, posed {posesSinceLog}, surfaces rebuilt {meshBuildsSinceLog}";
    }

    private int samplesSinceLog, posesSinceLog, meshBuildsSinceLog;

    private void ResetWoundCounters()
    {
        samplesSinceLog = posesSinceLog = meshBuildsSinceLog = clothWelledSinceLog = 0;
        clothWelledMlSinceLog = 0f;
        dripsNearUpSinceLog = dripsInSinceLog = dripsBelowSinceLog = dripsMovedSinceLog = 0;
        capturedSinceLog = spillDropsSinceLog = openingsSinceLog = putsTakenSinceLog = 0;
        capturedMlSinceLog = putMlSinceLog = 0f;
    }
}
