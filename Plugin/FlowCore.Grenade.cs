using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// What an explosion does to him (158; owner: "The grenade explosions are also pretty buggy, i think we could also add custom gore there with
/// a feature or two"; setting BlastGore). The game books a grenade's harm over dozens of wounds of up to 1700 cc each in several looks. Each look
/// was taken for hits of its own: two limbs came off and the others stood there with the game's huge wounds ("another just went"), one hole grew
/// 46 cm wide over all of them, his jaw and his head went in the same moment. Now one explosion is one thing: for a second all it books on him is
/// taken in here and made small, and a moment after the first of it what it does is settled once, by how near he was and how much it booked:
///  - right at him: two or three limbs off, his head too about half the time, his trunk torn open on that side but whole (160, owner: "it
///    literally blows him into 10 or more pieces"); only something as big as a petrol pump still blows him apart (BurstApart);
///  - else the limb nearest to it is torn off, or two; his head takes it as before; one big hole towards it;
///  - shrapnel: small holes of their own all over the side that faced it;
///  - the parts nearest to it are flash-burnt (the game's own heat, our burnt skin follows), what was torn is blackened and smokes for a while.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class BlastPart { public HitZone Z; public float Cc, D; public Vector3 Rest; }
    private sealed class BlastCase
    {
        public RagdollBody B; public IntPtr Body; public int Id;
        public Vector3 At; public float T0, First = -1f, Near = 99f, Trunk = 99f, Cc, HeadCc, TrunkCc;
        public int Looks, Wounds; public bool Settled, Apart;
        public readonly Dictionary<int, BlastPart> Parts = new();
        public readonly List<(Vector3 Q, HitZone Z, float Cc, bool Head, bool Exit, bool Trunk)> Hits = new();
        public readonly List<(HitZone Z, int I)> Hot = new();
    }
    private sealed class RimSmoke { public TornRim R; public float From, To, Due, Size; }

    internal static readonly List<UnityEngine.Vector3> NewBlasts = new();       // (GameHooks.ExplosionPrefix)
    internal static float HugeBlastAt = -99f;                                   // (160: a pump of the gas station's went up)
    internal static float PlayerShotAt = -99f;                                 // (NoteShot: his own shot since: that one's wounds are its own)
    private readonly List<BlastCase> blastCases = new();
    private readonly List<RimSmoke> rimSmokes = new();
    private readonly List<(Vector3 P, Vector3 N, float Cc, bool Head, bool Exit, bool Trunk, Vector3 In, HitZone Zone, Vector3 RestP)> burstKept = new();
    private readonly List<(bool Cut, Vector3 A, Vector3 B, float Deep)> bladeKept = new();
    private int blastErrors, blastLogsG, blastsSL, blastApartSL, blastLimbsSL, blastHolesSL, shrapnelSL, blastQuietSL, blastSmokedSL, blastHeatSL;
    private bool blHeatBroken, blNoneMade;
    private Il2CppSystem.Nullable<UnityEngine.Vector3> blNone;
    private static float BlastK => Math.Clamp(Settings.Gore(Settings.BlastGore), 0f, 3f);

    // before the frame's look at his wounds
    private void NewExplosions(float now)
    {
        if (NewBlasts.Count == 0) return;
        try
        {
            IntPtr own = OwnBody();
            foreach (var at0 in NewBlasts)
            {
                Vector3 at = at0;
                if (BlastK <= 0f || blastErrors > 4 || !IsFiniteV(at)) continue;
                bool any = false;
                foreach (var b in bodies)
                {
                    if (b == null || b.WasCollected || b.Pointer == own) continue;
                    var c = new BlastCase { B = b, Body = b.Pointer, Id = b.Id, At = at, T0 = now };
                    var parts = b.Parts;
                    for (int i = 0; parts != null && i < parts.Count; i++)
                    {
                        var z = parts[i];
                        if (z == null || z.Body == null) continue;
                        float d = ((Vector3)z.Body.worldCenterOfMass - at).magnitude;
                        if (!float.IsFinite(d)) continue;
                        c.Near = Math.Min(c.Near, d);
                        if (z.Region == BodyRegion.Chest || z.Region == BodyRegion.Pelvis) c.Trunk = Math.Min(c.Trunk, d);
                    }
                    if (c.Near > 6f) continue;
                    // (a pump going up is several blasts in one moment: one thing)
                    var was = blastCases.Find(q => q.Body == c.Body && q.Id == c.Id && !q.Settled);
                    if (was != null) { if (c.Near < was.Near) { was.At = at; was.Near = c.Near; was.Trunk = c.Trunk; } any = true; continue; }
                    blastCases.Add(c);
                    any = true;
                }
                if (any) { blastsSL++; blowWatchTo = Math.Max(blowWatchTo, now + 0.6f); WoundsTouched = true; }
            }
        }
        catch (Exception e) { BlastFail(e); }
        NewBlasts.Clear();
    }

    private void BlastFail(Exception e)
    {
        if (blastErrors++ < 3) Plugin.L.LogWarning($"Sanguine: what an explosion does to him: {e}");
        else if (blastErrors == 5) Plugin.L.LogWarning("Sanguine: explosions are left to the game's wounds from here on");
    }

    // one look's new wounds of one body (burstBuf): true = an explosion's, taken in here
    private bool TakeBlast(RagdollBody b, int id, float cc, float now)
    {
        if (blastCases.Count == 0 || BlastK <= 0f || blastErrors > 4) return false;
        var c = blastCases.FindLast(q => q.Body == b.Pointer && q.Id == id);
        if (c == null || now - c.T0 > 1.1f || now < c.T0) return false;
        if (PlayerShotAt > c.T0 + 0.05f && now - PlayerShotAt < 0.35f) return false;
        try
        {
            if (c.First < 0f) c.First = now;
            c.Looks++;
            c.Cc += cc;
            foreach (var w in burstBuf)
            {
                c.Wounds++;
                if (w.Zone == null) continue;
                if (w.Head) c.HeadCc += w.Cc; else if (w.Trunk) c.TrunkCc += w.Cc;
                if (c.Hits.Count < 80) c.Hits.Add((w.RestP, w.Zone, w.Cc, w.Head, w.Exit, w.Trunk));
                if (w.Head || w.Trunk) continue;
                var z = LimbPart(b, w.Zone);
                if (z == null || z.Body == null) continue;
                if (!c.Parts.TryGetValue(z.Index, out var p)) c.Parts[z.Index] = p = new BlastPart { Z = z };
                p.Rest = (p.Rest * p.Cc + w.RestP * w.Cc) / Math.Max(p.Cc + w.Cc, 1e-3f);
                p.Cc += w.Cc;
            }
            // (blood and bits for the first of it; it went on for up to six looks)
            if (c.Looks <= 2) { BlastSpray(id, Math.Min(cc, 900f), now); if (Settings.Gore(Settings.FleshChunks) > 0f && !c.Apart) Burst(id, b.Pointer, Math.Min(cc, 260f), Math.Clamp(Settings.Gore(Settings.FleshChunks), 0f, 3f), now); }
            OrgansStruck(b, id);
            QuietWounds(b, id);
            QuietHead(b, id);
            blastQuietSL += burstBuf.Count;
            return true;
        }
        catch (Exception e) { BlastFail(e); return false; }
    }

    private bool InBlast(RagdollBody b, int id, float now) => blastCases.Count > 0 && BlastK > 0f && blastErrors <= 4 && blastCases.Exists(q => q.Body == b.Pointer && q.Id == id && now - q.T0 <= 1.1f) && !(PlayerShotAt > blastCases[^1].T0 + 0.05f && now - PlayerShotAt < 0.35f);

    private void StepBlasts(float dt, float now)
    {
        if (blastCases.Count > 0)
            for (int i = blastCases.Count - 1; i >= 0; i--)
            {
                var c = blastCases[i];
                try
                {
                    if (c.B == null || c.B.WasCollected || c.B.Id != c.Id || now < c.T0 || now - c.T0 > 4.5f) { blastCases.RemoveAt(i); continue; }
                    if (!c.Settled)
                    {
                        // (a moment after the first of it came in; nothing at all: it only knocked him about)
                        if (c.First >= 0f ? now - c.First >= 0.03f : now - c.T0 > 0.6f) { c.Settled = true; if (c.First >= 0f) Settle(c, now); }
                        continue;
                    }
                    Flash(c, dt, now);
                    foreach (var r in rims)
                    {
                        if (r.Id != c.Id || r.Body != c.Body || r.Char > 0f || r.Born < c.T0 || r.JawPiece || r.Burn || r.BoneOut) continue;
                        // black round the edges, and smoking
                        r.Char = r.ShownChar = (r.Wound && r.Wide < 0.02f ? 0.16f : 0.22f) + 0.18f * Rand();
                        r.Redo = true;
                        if (rimSmokes.Count < 10 && (!r.Wound || r.Wide > 0.02f || Rand() < 0.35f))
                            rimSmokes.Add(new RimSmoke { R = r, From = now, To = now + 5f + 7f * Rand(), Size = r.Wound && r.Wide < 0.02f ? 0.45f : 1f });
                    }
                }
                catch (Exception e) { blastCases.RemoveAt(i); BlastFail(e); }
            }
        if (rimSmokes.Count == 0 || dt <= 0f) return;
        float k = BurnFxK;
        for (int i = rimSmokes.Count - 1; i >= 0; i--)
        {
            var s = rimSmokes[i];
            var r = s.R;
            if (now > s.To || now < s.From || r.Dropped || r.Bone == null || r.Bone.WasCollected || k <= 0f) { rimSmokes.RemoveAt(i); continue; }
            float left = 1f - (now - s.From) / (s.To - s.From);
            s.Due += dt * 7f * k * left * s.Size;
            if (s.Due < 1f || r.Go == null || !r.Go.activeSelf) { s.Due = Math.Min(s.Due, 1.5f); continue; }
            s.Due -= 1f;
            Vector3 p = r.Tips.Count > 0 && Rand() < 0.6f ? r.Bone.TransformPoint(r.Tips[rng.Next(r.Tips.Count)]) : r.Bone.TransformPoint(r.Mid);
            if (FxBit(0, p, new Vector3((Rand() - 0.5f) * 0.12f, 0.20f + 0.15f * Rand(), (Rand() - 0.5f) * 0.12f) + r.V * 0.3f, 1.4f + 1.6f * Rand() * left, (0.016f + 0.018f * Rand()) * (0.6f + 0.4f * s.Size))) blastSmokedSL++;
        }
    }

    // the parts nearest to it burnt by the flash (the game's own heat for half a second: its burns, his pain; our burnt skin follows)
    private void Flash(BlastCase c, float dt, float now)
    {
        if (c.Hot.Count == 0 || dt <= 0f || blHeatBroken) return;
        if (now - c.T0 > 0.7f)
        {
            if (Settings.DebugLog.Value && blastLogsG++ < 60)
            {
                var depth = c.B.Injuries?.BurnDepth;
                Plugin.L.LogInfo($"Sanguine: body {c.Id} flash-burnt: {string.Join(", ", c.Hot.ConvertAll(q => q.Z.name + " " + (depth != null && q.I < depth.Length ? depth[q.I].ToString("0.00") : "?")))} (the game's burn depth)");
            }
            c.Hot.Clear();
            return;
        }
        try
        {
            var inj = c.B.Injuries;
            if (inj == null) return;
            if (!blNoneMade)
            {
                blNoneMade = true;
                if (Il2CppInterop.Runtime.Il2CppClassPointerStore<Il2CppSystem.Nullable<UnityEngine.Vector3>>.NativeClassPtr != IntPtr.Zero) blNone = new Il2CppSystem.Nullable<UnityEngine.Vector3>();
            }
            var depth = inj.BurnDepth;
            foreach (var (z, i) in c.Hot)
            {
                if (z == null || z.WasCollected || (depth != null && i < depth.Length && depth[i] >= 0.6f)) continue;
                inj.Heat(z, 2.6f, dt, false, blNone, blNone);
                blastHeatSL++;
            }
        }
        catch (Exception e) { blHeatBroken = true; Plugin.L.LogWarning($"Sanguine: explosions can't burn him (the game's Heat): {e.Message}"); }
    }

    private bool TornOffNow(int id, HitZone z) => tornStates.TryGetValue((id, z.Index), out var st) && st.Done > 0;

    // what it does to him, once
    private void Settle(BlastCase c, float now)
    {
        var b = c.B;
        var t = HumanoidTissue.Of(b);
        var parts = b.Parts;
        if (t == null || parts == null) return;
        float k = BlastK;
        BodyBlowAt = now;
        string said = "";
        var chest = b.Chest;
        Vector3 mid = chest?.Body != null ? (Vector3)chest.Body.worldCenterOfMass : c.At, away = Unit(mid - c.At + new Vector3(0f, 0.15f, 0f));
        // how near it is to each part now is no use any more (he flies): as it was when it went off, but for what the wounds say
        var f = FallOf(b, c.Id);
        bool canApart = LimbsK > 0f && !limbsBroken && !tornBroken && chest?.Body != null && !(f.Apart && now - f.ApartAt < 30f);
        bool huge = canApart && c.Trunk < 1.6f && now >= HugeBlastAt && now - HugeBlastAt < 2f, sent = false;
        c.Apart = canApart && (huge || (c.Cc > 700f / k && (c.Trunk < 0.50f + 0.10f * k || (c.Trunk < 0.95f && Rand() < 0.35f * k))));
        if (c.Apart)
        {
            // (he is thrown at 10 m/s and more: a cut of the game's lands beside where he is by then. Slowed down, cut, the pieces thrown)
            for (int i = 0; i < parts.Count; i++) { Slow(parts[i]?.Body); int g = 0; for (var q = parts[i]?.Piece; q != null && g < 12; q = q.Next, g++) Slow(q.Body); }
        }
        static void Slow(Rigidbody rb)
        {
            if (rb == null || rb.isKinematic) return;
            Vector3 v = rb.linearVelocity;
            float m = v.magnitude;
            if (m > 3.5f) rb.linearVelocity = v * (3.5f / m);
        }
        if (huge)
        {
            blastApartSL++;
            Vector3 p = mid;
            bool floor = Physics.Raycast(mid, Vector3.down, out RaycastHit hit, 2.4f, SurfacesMask(), QueryTriggerInteraction.Ignore) && hit.normal.y > 0.6f;
            if (floor) p = hit.point;
            fallWhy = "an explosion";
            try
            {
                BurstApart(b, c.Id, f, p, new Vector3(0f, 1f, 0f), 1.55f + 0.35f * Rand(), 0f, now);
                if (!floor && fallAparts.Count > 0) fallAparts[^1].Waves = 0;
            }
            finally { fallWhy = "the fall"; }
            HeadBlood(mid, away, 1.5f, 60, now);
            said = "BLOWN APART";
        }
        else
        {
            if (c.Apart)
            {
                // ---- right at him: blood and flesh all round, his head off about half the time, his trunk in one piece
                blastApartSL++;
                Vector3 p = mid;
                bool floor = Physics.Raycast(mid, Vector3.down, out RaycastHit hit, 2.4f, SurfacesMask(), QueryTriggerInteraction.Ignore) && hit.normal.y > 0.6f;
                if (floor) { p = hit.point; fallAparts.Add(new FallApart { B = b, Id = c.Id, P = p, N = Vector3.up, Big = 0.35f, At = now, Waves = 2, Stage = 9, Why = "an explosion" }); }
                HeadBlood(mid, away, 1.4f, 50, now);
                try { if (!b.Dead) b.Kill(); } catch { }
                said = "RIGHT AT HIM, ";
                var hz = b.Head;
                if (hz?.Body != null && HeadsOn && !headsBroken && HeadsK > 0f && !bladeFailed && !HeadOf(c.Id).Off && ((Vector3)hz.Body.worldCenterOfMass - c.At).magnitude < 1.3f && Rand() < 0.5f * MathF.Sqrt(k))
                {
                    HeadFrame(b, hz, out Vector3 hc, out _, out _, out _);
                    var from = Unit(hc - c.At);
                    HeadOf(c.Id).BlowAt = now;
                    BreakHead(b, c.Id, HeadBreak.Burst, hc - from * 0.06f, from, FallSide(hc, from), 1.5f, "an explosion", now, null, true, false, false);
                    sent = true;
                    said += "his head blown off, ";
                }
            }
            // ---- his arms and legs: the nearest and the worst hit, one a chain
            var order = new List<(float S, BlastPart P, int Chain)>();
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null || z.Body == null || TornOffNow(c.Id, z)) continue;
                var r = z.Region;
                if (r != BodyRegion.UpperArm && r != BodyRegion.Forearm && r != BodyRegion.Thigh && r != BodyRegion.Shin) continue;
                c.Parts.TryGetValue(z.Index, out var p);
                // (right at him: also one it booked nothing on, by how near it is)
                if (p == null && c.Apart) { Vector3 zc = z.Body.worldCenterOfMass, zr = t.RestPoint(z, zc); if (IsFiniteV(zr)) p = new BlastPart { Z = z, Rest = zr, Cc = 260f / (0.4f + (zc - c.At).magnitude) }; }
                if (p == null) continue;
                float share = r == BodyRegion.Thigh ? 1000f : r == BodyRegion.UpperArm ? 700f : 500f;
                order.Add((p.Cc / share * k * LimbsK, p, HumanoidTissue.ChainOf(z)));
            }
            order.Sort((x, y) => y.S.CompareTo(x.S));
            int off = 0, most = Math.Clamp((int)MathF.Round((c.Apart ? 2f + (Rand() < 0.5f ? 1f : 0f) : c.Near < 1.2f ? 2f : 1f) * MathF.Sqrt(k)), 1, 4);
            var chains = new HashSet<int>();
            if (LimbsK > 0f && !limbsBroken && !tornBroken && tornMat != null)
                foreach (var (s, p, chain) in order)
                {
                    if (off >= most || !chains.Add(chain)) continue;
                    if (s < 1f && !c.Apart && Rand() > (s - 0.35f) * 1.2f) continue;
                    var z = p.Z;
                    if (!tornStates.TryGetValue((c.Id, z.Index), out var st)) tornStates[(c.Id, z.Index)] = st = new TornState();
                    bool hang = s < 2.5f && Rand() < 0.35f;
                    st.Done = hang ? 1 : 2; st.Hurt = 1f;
                    limbCutAt[(c.Id, chain)] = now;
                    var way = Unit(Unit((Vector3)z.Body.worldCenterOfMass - c.At) + new Vector3(0f, 0.35f, 0f) + RandomDir() * 0.2f);
                    limbJobs.Add(new LimbJob { B = b, Zone = z, Id = c.Id, RestY = p.Rest.y, Way = way, Hard = 1.4f, Hang = hang, Burst = true, Why = "an explosion", Quick = true, Since = now, NotBefore = now + 0.06f * off, Fling = hang ? 0f : 1.6f + 2.2f * Rand() });
                    said += (off > 0 ? ", " : "") + "his " + z.name + (hang ? " off but for a strip" : " off");
                    off++;
                }
            blastLimbsSL += off;
            // ---- his head: as one hit of all it booked there
            if (c.HeadCc >= 12f && b.Head != null && !sent)
            {
                Look(c, b, true, now);
                try { if (HeadsOn) HeadShot(b, c.Id, now); if (OpenK > 0f && !opensBroken) OpenShot(b, c.Id, now); }
                finally { Unlook(); }
                said += (said.Length > 0 ? ", " : "") + "his head hit";
            }
            said += Holes(c, b, t, k, now);
        }
        // ---- the flash
        if (c.Near < 1.6f && Settings.Gore(Settings.BurnWounds) > 0f && b.Injuries != null)
        {
            var near = new List<(float D, HitZone Z, int I)>();
            for (int i = 0; i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null || z.Body == null || z.Region == BodyRegion.Head || TornOffNow(c.Id, z)) continue;
                near.Add((((Vector3)z.Body.worldCenterOfMass - c.At).magnitude, z, i));
            }
            near.Sort((x, y) => x.D.CompareTo(y.D));
            for (int i = 0; i < near.Count && i < (c.Near < 0.9f ? 3 : 2); i++) c.Hot.Add((near[i].Z, near[i].I));
        }
        GoreSound(GoreMix.Kind.Blast, mid, 1f, 0.92f);
        if (Settings.DebugLog.Value && blastLogsG++ < 60)
            Plugin.L.LogInfo($"Sanguine: body {c.Id} IN AN EXPLOSION {c.Near:0.0} m from it (his trunk {c.Trunk:0.0} m): the game booked {c.Cc:0} cc in {c.Wounds} wounds so far (head {c.HeadCc:0}, trunk {c.TrunkCc:0}), all made small -> {(said.Length > 0 ? said : "nothing torn")}{(c.Hot.Count > 0 ? $"; {c.Hot.Count} parts flash-burnt" : "")}");
    }

    // all it booked on his head as one look, where that is now
    private void Look(BlastCase c, RagdollBody b, bool head, float now)
    {
        burstKept.Clear(); burstKept.AddRange(burstBuf);
        bladeKept.Clear(); bladeKept.AddRange(bladeBuf);
        burstBuf.Clear(); bladeBuf.Clear();
        c.Hits.Sort((x, y) => y.Cc.CompareTo(x.Cc));
        float all = 0f;
        foreach (var h in c.Hits)
        {
            if (h.Head != head || h.Z == null || h.Z.WasCollected || burstBuf.Count >= 6) continue;
            Vector3 p = HumanoidTissue.FromRest60(h.Z, h.Q), at = h.Z.Body.worldCenterOfMass;
            if (!IsFiniteV(p)) continue;
            // (one blast at his head is a shotgun's worth or two, not the 1500 cc the game writes down)
            float cc = Math.Min(h.Cc, (c.Near < 0.6f ? 420f : 240f) - all);
            if (cc < 3f) break;
            all += cc;
            var n = Unit(p - at);
            burstBuf.Add((p, n, cc, true, h.Exit, false, Unit(at - p), h.Z, h.Q));
            bladeBuf.Add((false, h.Q, h.Q, 0f));
        }
        ExplodedAt = Math.Max(ExplodedAt, now - 0.1f);
    }
    private void Unlook()
    {
        burstBuf.Clear(); burstBuf.AddRange(burstKept);
        bladeBuf.Clear(); bladeBuf.AddRange(bladeKept);
    }

    // one big hole (two when it was very near) towards it, and shrapnel's own small ones round about
    private string Holes(BlastCase c, RagdollBody b, HumanoidTissue t, float k, float now)
    {
        if (OpenK <= 0f || opensBroken || pitMat == null || tornMat == null) return "";
        string said = "";
        var taken = new List<(int Chain, Vector3 At, float R)>();
        foreach (var o in opens) if (o.Id == c.Id && o.Body == c.Body && o.Kind != 9 && o.Kind != 11) taken.Add((o.Chain, o.Rest, o.Rim != null ? o.Mean + 0.02f : 0.03f));
        bool Free(int chain, Vector3 rest, float room) { foreach (var q in taken) if (q.Chain == chain && (q.At - rest).magnitude < q.R + room) return false; return true; }
        c.Hits.Sort((x, y) => y.Cc.CompareTo(x.Cc));
        int big = 0, wantBig = c.TrunkCc > 250f / k ? (c.Trunk < 1.1f && c.TrunkCc > 1500f / k ? 2 : 1) : 0;
        foreach (var h in c.Hits)
        {
            if (big >= wantBig) break;
            if (!h.Trunk || h.Head || h.Exit || h.Z == null || h.Z.WasCollected || h.Z.Region == BodyRegion.Head) continue;
            int chain = HumanoidTissue.ChainOf(h.Z);
            if (!Free(chain, h.Q, 0.12f)) continue;
            float total = Math.Clamp(c.TrunkCc / 260f, 3.5f, 8.5f) * MathF.Sqrt(k) * (big == 0 ? 1f : 0.6f);
            var o = New(h.Z, chain, h.Q, total, false);
            o.Kind = 1; o.Why = "an explosion"; o.Hard = 1.05f; o.Cc = Math.Min(c.TrunkCc, 80f * total);
            foreach (var q in c.Hits) if (q.Trunk && !q.Exit && o.Places.Count < 7 && q.Z != null && HumanoidTissue.ChainOf(q.Z) == chain && (q.Q - h.Q).magnitude is > 0.005f and < 0.07f) o.Places.Add((q.Q, Math.Min(q.Cc, 60f)));
            taken.Add((chain, h.Q, 0.10f));
            big++;
        }
        blastHolesSL += big;
        if (big > 0) said += $", {big} big hole{(big > 1 ? "s" : "")} in his trunk";
        // ---- shrapnel
        if (Settings.Gore(Settings.BodyBulletHoles))
        {
            int want = (int)MathF.Round((leanFrame > 0.012f ? 4f : 7f) * MathF.Sqrt(k) * Math.Clamp(1.25f - c.Near / 5f, 0.2f, 1f)), made = 0;
            // (his other wounds first: they are where it hit him)
            for (int tries = 0; tries < want * 5 && made < want; tries++)
            {
                HitZone z = null; Vector3 rest = default;
                if (tries < want && c.Hits.Count > 0)
                {
                    var h = c.Hits[rng.Next(c.Hits.Count)];
                    if (h.Head || h.Exit || h.Z == null || h.Z.WasCollected) continue;
                    z = h.Z; rest = h.Q;
                }
                else
                {
                    z = b.Parts[rng.Next(b.Parts.Count)];
                    if (z == null || z.Body == null) continue;
                }
                var r = z.Region;
                if (!Trunkish(r) && r != BodyRegion.UpperArm && r != BodyRegion.Forearm && r != BodyRegion.Thigh && r != BodyRegion.Shin) continue;
                if (TornOffNow(c.Id, z)) continue;
                if (rest.sqrMagnitude < 1e-9f)
                {
                    Vector3 to = (Vector3)z.Body.worldCenterOfMass + RandomDir() * (Trunkish(r) ? 0.11f : 0.05f), dir = Unit(to - c.At);
                    if (!SkinHit(t, z, to, dir, 0.45f, 0f, out rest, out _)) continue;
                }
                int chain = HumanoidTissue.ChainOf(z);
                if (!IsFiniteV(rest) || !Free(chain, rest, 0.035f)) continue;
                var o = New(z, chain, rest, 0.4f + 1.5f * Rand() * Rand(), true);
                o.Kind = 3; o.Why = "shrapnel"; o.Hard = 0.9f; o.Cc = 12f;
                o.DueAt = now + 0.02f * made;
                taken.Add((chain, rest, 0.015f));
                Vector3 p = HumanoidTissue.FromRest60(z, rest);
                if (IsFiniteV(p)) HeadBlood(p, Unit(p - (Vector3)z.Body.worldCenterOfMass), 0.6f, 4, now);
                made++;
            }
            shrapnelSL += made;
            if (made > 0) said += $", {made} shrapnel holes";
        }
        return said;

        OpenWound New(HitZone z, int chain, Vector3 rest, float total, bool small)
        {
            var o = new OpenWound { B = b, Body = c.Body, Id = c.Id, Part = z.Index, Chain = chain, Zone = z, Rest = rest, Seed = 0.05f + 0.9f * Rand(), Bullet = small, Score = 1f, Total = total, Hits = 1, LastAt = now, DueAt = now, Hold = true };
            o.Wide = small ? 0.012f : 0.04f;
            o.Places.Add((rest, small ? 12f : 60f));
            opens.Add(o);
            return o;
        }
    }

    private void ClearBlasts() { blastCases.Clear(); rimSmokes.Clear(); NewBlasts.Clear(); }

    private string BlastStatus()
    {
        string s = $"explosions near CARLs {blastsSL} (the game's wounds from them made small {blastQuietSL}; right at him {blastApartSL}, arms and legs torn off {blastLimbsSL}, big holes {blastHolesSL}, shrapnel holes {shrapnelSL}, flash burn part-frames {blastHeatSL}, puffs of smoke off torn ends {blastSmokedSL}{(blastErrors > 0 ? $", ERRORS {blastErrors}" : "")})";
        blastsSL = blastApartSL = blastLimbsSL = blastHolesSL = shrapnelSL = blastQuietSL = blastSmokedSL = blastHeatSL = 0;
        return s;
    }
}