using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (91) His jaw broken loose (owner's pick, with the peeled skin; setting [Interaction] JawBreaking, menu "Jaws torn loose").
/// Hits to his lower face add up: pellets cc / 120 (a shotgun close up does it at once), a blast cc / 90, a bullet at most ~34 %
/// (an AK ~3, a 9 mm ~4-5), blows J / 420 by how much of them struck his jaw (a sledgehammer ~2). At 1 it tears loose, if most of
/// that hit was his jaw. The game has no jaw in his skin to take off, so: its press pushes his lower face in (a Cave with Jaw set,
/// LayJaw: deep from under his upper lip down to the bottom of his head, the skull open there), our own sheet lies over that (the
/// head's Kind-6 OpenWound, made by FleshOpen.MakeJaw: his skin round it, the torn edge, the lining of his mouth, his upper teeth),
/// and what came off is ours too: a body of its own (Rigidbody, a box) on two joints to his head that let it drop ~3.5 cm and
/// swing, strings of sinew and ropes of meat across the gap, drawn as a TornRim (JawPiece) with his chin, lower lip, lower teeth and
/// tongue. It falls off when his head breaks, when it is pulled off, jerked (> 3 m/s on its strips) or its strips wear through (95: faster the harder it is swung), or after 20-45 s; lies 90 s more.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class HungJaw
    {
        public RagdollBody B; public IntPtr Body; public int Id;
        public GameObject Go; public Rigidbody Rb; public BoxCollider Box;
        public readonly List<BoxCollider> Boxes = new();     // (93) his chin and each side
        public int Touch;                                  // (94) the layers its boxes were told to hit (floors the game lets through)
        public ConfigurableJoint J1, J2;
        public Rigidbody Stay;                               // his head's own body
        public TornRim Rim;
        public float At, Until, LetGoAt, LookAt, Wear, WearAt, MostRel;      // (95: Wear 0..1 on the strips it hangs by)
        public bool Loose;                                   // let go: it fell off
        // parts of him it lay in: it may touch them once it is out of them (his head only then: it lay in it, and then hangs
        // against his face; before 93 never, owner: "it doesn't have collision with his face")
        public readonly List<(BoxCollider Mine, Collider His, bool Head)> Waits = new();
        public int HeadMet;
        public readonly List<GameObject> Face = new();       // (94) his head as it meets it: our own balls and his neck, on his head's body
        public readonly List<Collider> FaceCols = new();
        public string FaceSay = "";
    }

    private readonly List<HungJaw> jaws = new();
    private const float JawDrop = 0.085f;                    // how far the strips of skin it hangs by let it down
    private static float JawK => Math.Clamp(Settings.Gore(Settings.JawBreaking), 0f, 3f);
    private bool jawsBroken;
    private int jawsJerkedSinceLog, jawsWornSinceLog;
    private int jawsSinceLog, jawsByShotsSinceLog, jawsByBlowsSinceLog, jawsHungSinceLog, jawsFellSinceLog, jawStringsSinceLog, jawHitsSinceLog, jawHeadTouchSinceLog, jawCavesKeptSinceLog, jawLogs, jawHitLogs, jawErrors;

    private void JawFail(Exception e)
    {
        if (++jawErrors < 3) { Plugin.L.LogWarning($"Sanguine: jaws: {(jawErrors == 1 ? e.ToString() : e.Message)}"); return; }
        jawsBroken = true;
        Plugin.L.LogWarning($"Sanguine: jaws tearing loose turned off (it failed): {e.Message}");
    }

    private void JawSay(int id, string s)
    {
        if (Settings.DebugLog.Value && jawLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {id}'s {s}");
    }

    // how much of a place on his head is his jaw (0..1): under his mouth, across its width, in front of his head's middle
    private static float JawShare(Vector3 p, Vector3 lips, Vector3 hc, Vector3 fwd, Vector3 up, Vector3 right)
    {
        Vector3 d = p - lips;
        float y = Dot(d, up), x = Dot(d, right), z = Dot(p - hc, fwd);
        return Band(y, -0.095f, 0.012f, 0.015f) * Band(x, -0.08f, 0.08f, 0.025f) * Math.Clamp((z - 0.015f) / 0.03f, 0f, 1f);
        static float Band(float v, float lo, float hi, float soft) => Math.Clamp((v - lo) / soft, 0f, 1f) * Math.Clamp((hi - v) / soft, 0f, 1f);
    }

    private bool JawPlace(RagdollBody b, float now, out Vector3 lips, out Vector3 hc, out Vector3 fwd, out Vector3 up, out Vector3 right)
    {
        lips = hc = fwd = up = right = default;
        var head = b.Head;
        if (head == null || !MouthAt(b, out lips, out _, now)) return false;
        HeadFrame(b, head, out hc, out right, out up, out fwd);
        return IsFiniteV(lips) && IsFiniteV(hc);
    }

    // One look's new wounds on his head (burstBuf, from HeadShot). jawCc: how much of them hit his jaw (it doesn't break his skull).
    // true: it tore loose, the hit is spent on that.
    private bool JawShot(RagdollBody b, int id, float cc, bool pellets, bool blast, Vector3 way, float now, out float jawCc)
    {
        jawCc = 0f;
        if (JawK <= 0f || jawsBroken) return false;
        try
        {
            if (!JawPlace(b, now, out var lips, out var hc, out var fwd, out var up, out var right)) return false;
            Vector3 at = default;
            float most = 0f;
            foreach (var w in burstBuf)
            {
                if (!w.Head) continue;
                float s = JawShare(w.P, lips, hc, fwd, up, right);
                if (s <= 0f) continue;
                jawCc += w.Cc * s;
                if (w.Cc * s > most) { most = w.Cc * s; at = w.P; }
            }
            if (jawCc < 0.5f) { jawCc = 0f; return false; }
            var h = HeadOf(id);
            if (h.Done > 0 || h.Off || h.Hinged) { jawCc = 0f; return false; }
            if (h.Jaw) return false;                         // (into the gap: his throat, not his skull)
            float add = pellets ? jawCc / 120f : blast ? jawCc / 90f : Math.Min(0.08f + jawCc / 60f, 0.34f) + Math.Clamp((jawCc - 60f) / 70f, 0f, 0.8f);
            h.JawHurt += add * JawK;
            jawHitsSinceLog++;
            // (a shotgun's or a blast's: only when most of it was his lower face, else his head goes as before)
            bool tears = h.JawHurt >= 1f && jawCc >= cc * (pellets || blast ? 0.5f : 0.35f);
            if (Settings.DebugLog.Value && jawHitLogs++ < 60)
                Plugin.L.LogInfo($"Sanguine: body {id}'s jaw hit: {jawCc:0.#} cc of the {cc:0.#}{(pellets ? ", pellets" : blast ? ", a blast" : "")}; at {h.JawHurt * 100f:0}% of tearing loose{(tears ? " -> IT TEARS LOOSE" : h.JawHurt >= 1f ? " (most of that hit was higher up: not yet)" : "")}");
            return tears && TearJaw(b, id, at, way, pellets ? "a shotgun" : blast ? "an explosion" : "bullets", false, now);
        }
        catch (Exception e) { JawFail(e); return false; }
    }

    // A blow on his head (HeadBlows). jawS: how much of it struck his jaw (it hurts his skull less). true: it tore loose.
    private bool JawBlow(RagdollBody b, int id, Vector3 site, Vector3 way, float j, float now, out float jawS)
    {
        jawS = 0f;
        if (JawK <= 0f || jawsBroken) return false;
        try
        {
            if (!JawPlace(b, now, out var lips, out var hc, out var fwd, out var up, out var right)) return false;
            jawS = JawShare(site, lips, hc, fwd, up, right);
            if (jawS < 0.35f) { jawS = 0f; return false; }
            var h = HeadOf(id);
            if (h.Done > 0 || h.Off || h.Hinged) { jawS = 0f; return false; }
            if (h.Jaw || j <= 25f) return false;
            h.JawHurt += Math.Min(j / 420f, 0.6f) * jawS * JawK;
            jawHitsSinceLog++;
            bool tears = h.JawHurt >= 1f;
            if (Settings.DebugLog.Value && jawHitLogs++ < 60)
                Plugin.L.LogInfo($"Sanguine: body {id}'s jaw struck: {j:0} J, {jawS * 100f:0}% of it on his jaw; at {h.JawHurt * 100f:0}% of tearing loose{(tears ? " -> IT TEARS LOOSE" : "")}");
            return tears && TearJaw(b, id, site, way, $"a blow of {j:0} J", true, now);
        }
        catch (Exception e) { JawFail(e); return false; }
    }

    // His lower face pushed in, from his mouth to the bottom of his head, and our own gore over it (what came off follows in JawMade)
    private bool TearJaw(RagdollBody b, int id, Vector3 at, Vector3 way, string why, bool blunt, float now)
    {
        var h = HeadOf(id);
        var head = b.Head;
        if (head == null || h.Jaw || h.Done > 0 || h.Off || h.Hinged || cavesBroken || tornBroken || opensBroken || tornMat == null || pitMat == null) return false;
        var t = HumanoidTissue.For(b);
        if (t == null || HeadPieces(head) > 1) return false;
        int chain = HumanoidTissue.ChainOf(head);
        if (chain < 0 || chain > 4) return false;
        if (!MouthAt(b, out Vector3 lips, out Vector3 f, now)) return false;
        HeadFrame(b, head, out Vector3 hc, out _, out Vector3 up, out _);
        Vector3 mr = t.RestPoint(head, lips), mid = t.RestPoint(head, hc);
        if (!IsFiniteV(mr) || !IsFiniteV(mid)) return false;
        // his mouth's line, and the bottom of his head under it: the notch between
        float top = mr.y, bottom = top;
        for (float y = top - 0.005f; y > top - 0.0751f; y -= 0.005f) { if (HumanoidTissue.RegionOf(chain, y) != 4) break; bottom = y; }
        float high = Math.Clamp((top - bottom) * 0.5f, 0.022f, 0.0375f), cy = top - high;
        Vector2 ax = HumanoidTissue.AxisXZ(chain, cy);
        float dx = mr.x - ax.x, dz = mr.z - ax.y;
        if (dx * dx + dz * dz < 1e-6f) return false;
        float theta = MathF.Atan2(dz, dx), r = t.CoreTo(chain, cy, theta);
        if (!(r > 0.03f && r < 0.2f)) return false;
        var c = new Cave
        {
            Rest = new Vector3(ax.x + MathF.Cos(theta) * r, cy, ax.y + MathF.Sin(theta) * r), Theta = theta, Wide = Math.Clamp(0.62f * r, 0.045f, 0.07f), High = high,
            Deep = Math.Clamp(0.92f * r, 0.06f, 0.10f), Seed = Rand() * 50f, Jaw = true
        };
        c.In = new Vector3(-MathF.Cos(theta), 0f, -MathF.Sin(theta));
        h.Caves.Add(c);
        h.Jaw = true; h.JawCave = c;
        cavedIn[t.Pointer] = id;
        ShowCaves(t, chain, h);
        float drawn = t.SkullDepth51b(c.Rest, r, false);
        JawGore(b, id, head, chain, c, blunt, now);
        // what flies: teeth, blood
        var down = new Vector3(0f, -1f, 0f);
        if (TeethK > 0f) KnockTeeth(b, id, lips, f, f * 0.5f + down * 0.4f + way * 0.3f, 2.5f, now, "his jaw torn loose");
        HeadBlood(lips + down * 0.02f, Unit(f + down * 0.5f), 0.8f, 26, now);
        NoteBleeding(lips);
        GoreSound(GoreMix.Kind.Burst, lips, blunt ? 0.95f : 0.8f, 0.92f + 0.1f * Rand());
        jawsSinceLog++;
        if (blunt) jawsByBlowsSinceLog++; else jawsByShotsSinceLog++;
        JawSay(id, $"JAW TORN LOOSE by {why}: his lower face pushed in {c.Deep * 100f:0.0} cm, {c.Wide * 200f:0} cm across, {high * 200f:0.0} cm from his mouth down ({(top - bottom) * 100f:0.0} cm to the bottom of his head), {(drawn < -0.5f ? "the game can't say yet how far it draws that in" : $"the game draws it {drawn * 100f:0.0} cm in")}; {h.Caves.Count} dents in his head, {t.skullHoleN49} holes in his skull");
        return true;
    }

    // a Kind-6 wound of its own (93: it took over the head's caves' one, and their gore went: owner, "if his jaw comes off,
    // previously caved in gore disappears"); the caves' is made anew, so it leaves the jaw's side of his face to it
    private void JawGore(RagdollBody b, int id, HitZone head, int chain, Cave c, bool blunt, float now)
    {
        OpenWound o = null;
        foreach (var q in opens) if (q.IsJaw && q.Id == id && q.Body == b.Pointer) { o = q; break; }
        if (o == null)
        {
            float s = c.Seed * 0.618034f;
            opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = head.Index, Chain = chain, Zone = head, Rest = c.Rest, Seed = 0.05f + 0.9f * (s - MathF.Floor(s)), Kind = 6, Caved = c });
        }
        else { o.Caved = c; o.Rest = c.Rest; }
        foreach (var q in opens)
            if (q != o && q.Kind == 6 && !q.IsJaw && q.Id == id && q.Body == b.Pointer && (q.Rim == null || !q.Rim.Split)) { q.DueAt = Math.Min(q.DueAt, now + 0.05f); jawCavesKeptSinceLog++; }
        o.Blunt |= blunt;
        o.Why = blunt ? "blows" : "shots at his jaw";       // (not "bullets": no shot's sound again when it shows)
        o.Hits++;
        o.LastAt = now;
        o.Score = 1f;
        o.Total = c.Deep * 100f;
        o.DueAt = now;
        o.Looks = 0;
        o.WaitNext = true;                                   // (shown in the frame of the hit)
    }

    // OpenUp made it: the first time, what came off is hung on his face
    private void JawMade(OpenWound o, FleshOpen f, OpenMade m, bool again, string with, float now)
    {
        caveGoreMadeSinceLog++;
        if (!headStates.TryGetValue(o.Id, out var h)) return;
        if (m.Piece == null && !h.JawHung)
        {
            // (made as a plain dent before it was the jaw's: made again)
            o.DueAt = now;
            o.WaitNext = true;
            return;
        }
        bool first = !h.JawHung;
        if (first)
        {
            h.JawHung = true;
            bool alive;
            try { alive = !o.B.Dead; } catch { alive = false; }
            if (alive && o.Rim != null) { o.Rim.Pulses = Math.Max(o.Rim.Pulses, 5); o.Rim.PulseAt = now + 0.1f; }
            HangJaw(o, f, m.Piece, now);
        }
        if (Settings.DebugLog.Value && jawLogs++ < 60)
            Plugin.L.LogInfo($"Sanguine: body {o.Id}'s jaw gone from his face{(first ? "" : again ? " (made anew)" : "")}: a gap {f.JawUw * 200f:0.0} cm across, {f.JawHh * 200f:0.0} high, our skin over the game's dent {f.CaveDeep * 100f:0.0} cm deep reaching {f.CaveReach * 200f:0} cm across (on a lattice {o.Hu * 200f:0} x {o.Hv * 200f:0} cm{(f.CaveCut > 0.06f ? $", the dent still past its edge in {f.CaveCut * 100f:0}% of ways" : "")}), {f.JawTeeth} upper teeth showing; {m.Part.P.Count} points, {m.Part.T.Count / 3} triangles, his skin known {f.Seen * 100f:0}%, {(with.Length > 0 ? "bends with " + with : "on one bone")}; worked out in {m.Ms:0} ms, shown {(now - o.Began) * 1000f:0} ms after");
    }

    // what came off: a body of its own, hung on his head where it was
    private void HangJaw(OpenWound o, FleshOpen f, TornHead.Part piece, float now)
    {
        try
        {
            var b = o.B;
            var head = o.Zone;
            var stay = head != null ? head.Body : null;
            var bone = o.Bone;
            if (b == null || stay == null || bone == null || piece.T.Count < 60) { JawSay(o.Id, "jaw: nothing to hang on his face (no head body or no piece)"); return; }
            while (jaws.Count >= 8) { DropJaw(jaws[0]); jaws.RemoveAt(0); }
            if (organRoot == null) { organRoot = new GameObject("CarlFlowOrgans"); UnityEngine.Object.DontDestroyOnLoad(organRoot); }
            var go = new GameObject("CarlFlowJaw") { layer = 2 };
            go.transform.SetParent(organRoot.transform, false);
            go.transform.localScale = bone.lossyScale;
            go.transform.SetPositionAndRotation(bone.position, bone.rotation);
            // (boxes a little inside it, turned as it lies: round his chin and along each side; one box round all of it, if not)
            int floors = SurfacesMask();
            bool passes = false;
            for (int l = 0; l < 32; l++) if ((floors >> l & 1) != 0 && Physics.GetIgnoreLayerCollision(2, l)) passes = true;
            int touch = passes ? floors : 0;
            // (and bodies: his own and others', if the game lets that layer through them)
            int hisLayer = head.Shape != null ? head.Shape.gameObject.layer : -1;
            bool bodiesPass = hisLayer >= 0 && Physics.GetIgnoreLayerCollision(2, hisLayer);
            if (bodiesPass) touch |= 1 << hisLayer;
            var boxes = new List<(Vector3 C, Vector3 S, Vector3 X, Vector3 Y, Vector3 Z)>();
            foreach (var q in f.JawBoxes) boxes.Add((q.C, q.S, q.X, q.Y, q.Z));
            if (boxes.Count == 0) boxes.Add((f.JawBoxC, f.JawBoxS * 0.9f, f.JawBoxX, f.JawBoxY, f.JawBoxZ));
            var made = new List<BoxCollider>();
            foreach (var (bc, bs, bx, by, bz) in boxes)
            {
                var bgo = new GameObject("CarlFlowJawBox") { layer = 2 };
                bgo.transform.SetParent(go.transform, false);
                bgo.transform.localPosition = bc;
                bgo.transform.localRotation = Quaternion.LookRotation(bz, by);
                var bb = new BoxCollider(bgo.AddComponent(Il2CppType.Of<BoxCollider>()).Pointer) { size = new Vector3(Math.Max(bs.x, 0.02f), Math.Max(bs.y, 0.015f), Math.Max(bs.z, 0.012f)) };
                if (touch != 0) bb.includeLayers = touch;      // (the game lets that layer through some of them)
                made.Add(bb);
            }
            var box = made[0];
            var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = 0.35f, interpolation = RigidbodyInterpolation.Interpolate };
            rb.linearDamping = 0.4f;
            rb.angularDamping = 0.8f;
            rb.solverIterations = 16;
            rb.solverVelocityIterations = 4;
            Physics.SyncTransforms();
            var j = new HungJaw { B = b, Body = b.Pointer, Id = o.Id, Go = go, Rb = rb, Box = box, Stay = stay, At = now, Until = now + 20f + 25f * Rand(), LookAt = now + 0.3f, WearAt = now };
            j.Boxes.AddRange(made);
            j.Touch = touch;
            JawFace(j, b, head, stay);
            JawTouch(j, b, head);
            // two strips of skin at its top corners: it drops a little and swings about them
            ConfigurableJoint Hang(Vector3 p)
            {
                var jt = new ConfigurableJoint(go.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
                jt.autoConfigureConnectedAnchor = false;
                // (94: true. False kept it from touching his head's body at all, whatever else was set: owner, "his jaw still has no collision
                // with him". The game's own head collider, bigger than his face, is left out by JawTouch; ours fit inside his skin)
                jt.enableCollision = true;
                jt.anchor = p;
                jt.connectedBody = stay;
                jt.connectedAnchor = stay.transform.InverseTransformPoint(go.transform.TransformPoint(p));
                jt.xMotion = jt.yMotion = jt.zMotion = ConfigurableJointMotion.Limited;
                // (92: 3.5 cm held it in front of his face, owner: "it hangs on to his face": it dangles under his chin now)
                jt.linearLimit = new SoftJointLimit { limit = JawDrop };
                jt.angularXMotion = jt.angularYMotion = jt.angularZMotion = ConfigurableJointMotion.Free;
                jt.projectionMode = JointProjectionMode.None;
                return jt;
            }
            j.J1 = Hang(f.JawHingeA);
            j.J2 = Hang(f.JawHingeB);
            Vector3 mid = go.transform.TransformPoint(f.JawMid), down = new Vector3(0f, -1f, 0f), fw = Unit(bone.TransformDirection(f.Out));
            Vector3 ha = go.transform.TransformPoint(f.JawHingeA), hb = go.transform.TransformPoint(f.JawHingeB);
            rb.linearVelocity = (Vector3)stay.GetPointVelocity(mid) + down * (1.2f + 0.6f * Rand()) + fw * (0.4f + 0.3f * Rand());
            rb.angularVelocity = (Vector3)stay.angularVelocity + Unit(hb - ha) * ((Rand() < 0.5f ? 1f : -1f) * (1.5f + 2f * Rand()));
            rb.WakeUp();

            // drawn as a torn rim of his head's, on its own body
            var r = new TornRim
            {
                JawPiece = true, Of = b, Body = b.Pointer, Id = o.Id, Bone = go.transform, Bind = o.Bind, At = f.JawBoxC, Out = f.Out, Way = f.Out, Seed = o.Seed * 0.73f + 0.11f, Born = now,
                Skin = SkinColor(b), Down = go.transform.InverseTransformDirection(Vector3.down), Soak = 0.06f, DripAt = now + 0.1f
            };
            MakeRim(r, piece);
            r.Go.layer = bone.gameObject.layer;
            for (int i = 0; i < 3 && piece.Tips.Count > 0; i++) AddSpot(r, piece.Tips[rng.Next(piece.Tips.Count)], 0.008f + 0.012f * Rand());
            RimLook(r, 0f);
            j.Rim = r;
            jaws.Add(j);
            jawsHungSinceLog++;
            HangOffRim(r, 3, now);

            // strings of sinew across the gap, from round its edge, and ropes of meat out of his mouth to its inside
            int strings = 0, ropes = 0;
            float sk = StrandK;
            if (sk > 0f && !strandsBroken && f.JawEdge.Count == f.EdgeAt.Count && f.JawInner.Count == f.FloorAt.Count && f.EdgeAt.Count == 16)
            {
                int many = Math.Min((int)(9f * Math.Min(sk, 2f) + Rand()), MaxStrands - strands.Count - 4);
                for (int i = 0; i < many; i++)
                {
                    int k = (15 + rng.Next(11)) % 16;            // (its top and sides, not under it)
                    float big = Rand() * Rand();
                    if (AddStrand(bone, f.EdgeAt[k] + RandomDir() * 0.003f, go.transform, f.JawEdge[k] + RandomDir() * 0.003f, 0.0005f + 0.0022f * big, 0.05f + 0.12f * Rand() + 0.2f * big,
                                  now + 20f + 40f * Rand(), 0, big > 0.3f && Rand() < 0.4f ? 0.002f + 0.003f * Rand() : 0f, 0.25f + 0.5f * Rand(), now) != null) strings++;
                }
                int thick = Math.Min(1 + rng.Next(2), MaxStrands - strands.Count);
                for (int i = 0; i < thick; i++)
                {
                    int k = (15 + rng.Next(11)) % 16;
                    if (AddStrand(bone, f.FloorAt[k], go.transform, f.JawInner[k], 0.0025f + 0.002f * Rand(), 0.12f + 0.2f * Rand(), now + 20f + 40f * Rand(), 1,
                                  Rand() < 0.5f ? 0.0035f + 0.004f * Rand() : 0f, 0.3f + 0.4f * Rand(), now) != null) ropes++;
                }
                // (92: what it hangs by, seen: a thick strap of skin and meat at each top corner, stretched as it drops)
                for (int k = 0; k < 2; k++)
                {
                    Vector3 hp = k == 0 ? f.JawHingeA : f.JawHingeB;
                    if (AddStrand(bone, hp, go.transform, hp + RandomDir() * 0.002f, 0.0042f + 0.0015f * Rand(), JawDrop + 0.03f, j.Until, 1,
                                  Rand() < 0.4f ? 0.004f + 0.003f * Rand() : 0f, 0.4f + 0.3f * Rand(), now) != null) ropes++;
                }
                jawStringsSinceLog += strings + ropes;
            }
            // bits of it torn off (one of his jaw bone), some on strings
            if (Settings.Gore(Settings.FleshChunks) > 0f)
            {
                int bits = 2 + rng.Next(3);
                for (int i = 0; i < bits; i++)
                {
                    var p = mid + RandomDir() * 0.02f;
                    var c = Throw(p, (Vector3)stay.GetPointVelocity(p) + fw * (0.4f + 0.8f * Rand()) + down * 0.3f + RandomDir() * 0.4f, 0.005f + 0.009f * Rand(), i == 0 ? (byte)2 : (byte)0, b.Pointer, o.Id, now);
                    if (Rand() < 0.5f) TetherChunk(go.transform, p, c, now);
                }
            }
            JawSay(o.Id, $"jaw hangs off his face: {f.JawTeeth} upper teeth left in his face, {f.JawLower} lower ones on it, {piece.P.Count} points, {made.Count} boxes (the first {box.size.x * 100f:0.0} x {box.size.y * 100f:0.0} x {box.size.z * 100f:0.0} cm) of {rb.mass:0.00} kg on two joints to '{stay.name}' {(hb - ha).magnitude * 100f:0.0} cm apart; {strings} strings of sinew and {ropes} ropes of meat across; it touches him once out of what it lay in ({j.Waits.Count} of its boxes and parts of him, his head among them); {j.FaceSay}{(bodiesPass ? "; told to touch bodies" : "")}{(passes ? "; the game lets its layer through floors: told not to" : "")}");
        }
        catch (Exception e) { JawFail(e); }
    }

    // It touches his head once it is out of it (it lay in it: then it hangs against his face), the rest of him once it is out of
    // what it lay in; never the player, nor our own bumps on his torn rims
    private void JawTouch(HungJaw j, RagdollBody b, HitZone head)
    {
        var mine = new HashSet<IntPtr>();
        void Never(Collider c) { if (c == null || !mine.Add(c.Pointer)) return; foreach (var x in j.Boxes) Physics.IgnoreCollision(x, c, true); }
        void Look(Collider c, bool isHead)
        {
            if (c == null || !mine.Add(c.Pointer)) return;
            foreach (var x in j.Boxes)
                if (isHead || In(x, c)) { Physics.IgnoreCollision(x, c, true); j.Waits.Add((x, c, isHead)); }
        }
        foreach (var q in rims) if (q.Body == j.Body && q.Ball != null) Never(q.Ball);
        var own = player != null && !player.WasCollected ? player.ownCols : null;
        for (int i = 0; own != null && i < own.Count; i++) Never(own[i]);
        // (94: the game's head collider is ~29 x 28 x 27 cm, bigger than his face: against it the jaw hung in the air in front of him.
        // Never that; our own (JawFace) fit inside his skin. Without them, as before: his head's once it is out of it)
        int k = 0;
        if (j.Face.Count > 0)
        {
            Never(head.Shape);
            for (var q = head.Piece; q != null && k < 12; q = q.Next, k++) Never(q.Shape);
            foreach (var c in j.FaceCols) Look(c, true);
        }
        else
        {
            Look(head.Shape, true);
            for (var q = head.Piece; q != null && k < 12; q = q.Next, k++) Look(q.Shape, true);
        }
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            Look(z.Shape, false);
            int w = 0;
            for (var q = z.Piece; q != null && w < 12; q = q.Next, w++) Look(q.Shape, false);
        }
    }

    // (94) his head as the jaw meets it, on his head's own body: a ball inside his skull, one inside his face above the gap and his neck
    // under it, measured by rays at his skin (the game's RestHit) from round his head. They weigh nothing and touch only what is on
    // layer 2 (the jaw's boxes): not floors, not him, not the player
    private void JawFace(HungJaw j, RagdollBody b, HitZone head, Rigidbody stay)
    {
        try
        {
            var t = HumanoidTissue.Of(b);
            if (t == null || stay == null || head == null) { j.FaceSay = "his face not made solid (no tissue)"; return; }
            HeadFrame(b, head, out Vector3 hc, out Vector3 right, out Vector3 up, out Vector3 fwd);
            float Skin(Vector3 d)
            {
                d = Unit(d);
                try
                {
                    if (t.RestHit(head, hc + d * 0.30f, d * -1f, true, out var rest, out _, out _, out _, out _, out _))
                    {
                        Vector3 at = HumanoidTissue.FromRest60(head, rest);
                        float r = Dot(at - hc, d);
                        if (IsFiniteV(at) && r > 0.03f && r < 0.2f) return r;
                    }
                }
                catch { }
                return -1f;
            }
            float rUp = Skin(up), rBack = Skin(fwd * -1f), rR = Skin(right), rL = Skin(right * -1f), rUf = Skin(up + fwd), rUb = Skin(up - fwd), rF = Skin(fwd);
            float least = 9f;
            int hits = 0;
            foreach (float r in new[] { rUp, rBack, rR, rL, rUf, rUb }) if (r > 0f) { least = Math.Min(least, r); hits++; }
            if (hits < 3) { j.FaceSay = $"his face not made solid (his skin met by {hits} of 6 rays)"; return; }
            float rs = least * 0.90f;
            Vector3 com = stay.centerOfMass, inertia = stay.inertiaTensor;
            var turn = stay.inertiaTensorRotation;
            var st = stay.transform;
            Vector3 sc = st.lossyScale;
            float unit = Math.Max(1e-4f, Math.Max(Math.Abs(sc.x), Math.Max(Math.Abs(sc.y), Math.Abs(sc.z))));
            bool selfIgnored = Physics.GetIgnoreLayerCollision(2, 2);
            Collider Made(GameObject g, Collider c)
            {
                c.excludeLayers = ~(1 << 2);
                if (selfIgnored) c.includeLayers = 1 << 2;
                foreach (var q in rims) if (q.Body == j.Body && q.Ball != null) Physics.IgnoreCollision(c, q.Ball, true);
                j.Face.Add(g);
                j.FaceCols.Add(c);
                return c;
            }
            GameObject Go(string name, Vector3 at, Quaternion rot)
            {
                var g = new GameObject(name) { layer = 2 };
                g.transform.SetParent(st, false);
                g.transform.SetPositionAndRotation(at, rot);
                return g;
            }
            // his skull
            // (106: moved up and made smaller until none of the jaw's boxes lies in it. It lay in the ball from the start, and the jaw touches
            // his head only once it is out of what it lay in: hanging just under it, it never was (log: "came out of his head and lie against it
            // 0"), owner: "the jaw has collision with the rest of his body, but not his head")
            {
                var g = Go("CarlFlowJawSkull", hc, Quaternion.identity);
                var ball = new SphereCollider(g.AddComponent(Il2CppType.Of<SphereCollider>()).Pointer) { radius = rs / unit };
                Made(g, ball);
                for (int it = 0; it < 4; it++)
                {
                    Physics.SyncTransforms();
                    bool inIt = false;
                    foreach (var x in j.Boxes) if (In(x, ball, 0.001f)) { inIt = true; break; }
                    if (!inIt) break;
                    g.transform.position = (Vector3)g.transform.position + up * 0.007f;
                    rs *= 0.95f;
                    ball.radius = rs / unit;
                    jawFaceMovedSinceLog++;
                }
            }
            // his face above the gap (in front of the skull's ball)
            float rf = 0f;
            if (rF > 0f)
            {
                rf = Math.Clamp(0.35f * rs, 0.022f, 0.04f);
                float o = rF - rf - 0.004f;
                if (o > 0f && o + rf > rs + 0.004f)
                {
                    var g = Go("CarlFlowJawFace", hc + fwd * o + up * 0.004f, Quaternion.identity);
                    Made(g, new SphereCollider(g.AddComponent(Il2CppType.Of<SphereCollider>()).Pointer) { radius = rf / unit });
                }
                else rf = 0f;
            }
            // his neck, under the back of his skull
            float side = rR > 0f && rL > 0f ? Math.Min(rR, rL) : least, rn = Math.Clamp(0.5f * side, 0.035f, 0.055f);
            Vector3 n0 = hc - up * (rs * 0.7f) - fwd * 0.015f, n1 = hc - up * (rs + 0.10f) - fwd * 0.02f;
            {
                var g = Go("CarlFlowJawNeck", (n0 + n1) * 0.5f, Quaternion.LookRotation(Unit(n1 - n0), fwd));
                var cap = new CapsuleCollider(g.AddComponent(Il2CppType.Of<CapsuleCollider>()).Pointer) { radius = rn / unit, height = ((n1 - n0).magnitude + 2f * rn) / unit, direction = 2 };
                Made(g, cap);
                // (106: back and thinner until the jaw hanging in front of it is clear of it, as the skull's ball)
                for (int it = 0; it < 8; it++)
                {
                    Physics.SyncTransforms();
                    bool inIt = false;
                    foreach (var x in j.Boxes) if (In(x, cap, 0.001f)) { inIt = true; break; }
                    if (!inIt) break;
                    g.transform.position = (Vector3)g.transform.position - fwd * 0.008f;
                    rn = Math.Max(rn * 0.93f, 0.02f);
                    cap.radius = rn / unit;
                    jawFaceMovedSinceLog++;
                }
            }
            // (they weigh nothing)
            stay.centerOfMass = com;
            stay.inertiaTensor = inertia;
            stay.inertiaTensorRotation = turn;
            if (selfIgnored) foreach (var x in j.Boxes) x.includeLayers = j.Touch | (1 << 2);      // (Collider.get_includeLayers is stripped: never read it)
            Physics.SyncTransforms();
            j.FaceSay = $"his face made solid for it: skull a ball of {rs * 100f:0.0} cm (his skin {least * 100f:0.0} cm off at the least), face {(rf > 0f ? $"{rf * 100f:0.0} cm ({rF * 100f:0.0} cm to his skin in front)" : "none")}, neck {rn * 100f:0.0} cm round{(selfIgnored ? "; layer 2 told to touch itself" : "")}";
            jawFacesSinceLog++;
        }
        catch (Exception e) { j.FaceSay = $"his face not made solid ({e.Message})"; DropFace(j); }
    }
    private static void DropFace(HungJaw j)
    {
        j.Waits.RemoveAll(x => j.FaceCols.Contains(x.His));
        foreach (var g in j.Face) try { if (g != null && !g.WasCollected) UnityEngine.Object.Destroy(g); } catch { }
        j.Face.Clear();
        j.FaceCols.Clear();
    }
    private int jawFacesSinceLog, jawFaceMovedSinceLog;

    // every frame: it falls off when his head breaks, when pulled off, or after a while; taken away when he is
    private void UpdateJaws(float now)
    {
        if (jaws.Count == 0) return;
        try
        {
            for (int i = jaws.Count - 1; i >= 0; i--)
            {
                var j = jaws[i];
                string gone = null;
                headStates.TryGetValue(j.Id, out var h);
                if (j.B == null || j.B.WasCollected || j.B.Id != j.Id) gone = "he is gone";
                else if (j.Go == null || j.Go.WasCollected || j.Rb == null || j.Rb.WasCollected) gone = "its body is gone";
                else if (j.Rim == null || !rims.Contains(j.Rim)) gone = "its look was dropped";
                else if (j.Loose && now - j.LetGoAt > 90f) gone = "it lay long enough";
                else if (!j.Loose && h != null && h.Done == 0 && !h.Off && (h.JawCave == null || !h.Caves.Contains(h.JawCave))) gone = "he is whole again";
                if (gone != null) { JawSay(j.Id, $"jaw taken away: {gone}"); DropJaw(j); jaws.RemoveAt(i); continue; }
                if (!j.Loose)
                {
                    string why = null;
                    if (h == null || h.Done > 0 || h.Off || h.Hinged) why = "his head broke";
                    else if (j.Stay == null || j.Stay.WasCollected || (goneParts.Count > 0 && IsAway(j.Stay.transform))) why = "his head is gone";
                    else if (j.J1 == null || j.J1.WasCollected || j.J2 == null || j.J2.WasCollected) why = "torn off";
                    else if (now > j.Until) why = "the skin it hung by tore";
                    else
                    {
                        float most = Math.Max(Stretch(j.J1, j.Stay), Stretch(j.J2, j.Stay));
                        if (most > JawDrop + 0.025f) why = $"pulled off ({most * 100f:0} cm from where it hung)";
                        else
                        {
                            // (95) the strips wear through: a little while it just hangs on them, fast while it is swung about on them, at once
                            // when jerked. Owner: "it takes lots of throwing him around to get the dangling jaw off" (it only ever came off
                            // after its 40-90 s: the joints hold it at 8.5 cm, it needed 13.5)
                            float dt = Math.Clamp(now - j.WearAt, 0f, 0.1f);
                            j.WearAt = now;
                            float rel = ((Vector3)j.Rb.linearVelocity - (Vector3)j.Stay.GetPointVelocity(j.Rb.worldCenterOfMass)).magnitude;
                            float taut = Math.Clamp((most - 0.70f * JawDrop) / (0.28f * JawDrop), 0f, 1f);
                            if (float.IsFinite(rel))
                            {
                                j.Wear += dt * (0.03f + taut * 0.60f * Math.Max(0f, rel - 0.5f));
                                j.MostRel = Math.Max(j.MostRel, rel * taut);
                                if (taut > 0.5f && rel > 3.0f && now - j.At > 0.6f) { why = $"jerked off ({rel:0.0} m/s at the end of the strips it hung by)"; jawsJerkedSinceLog++; }
                                else if (j.Wear >= 1f) { why = $"the strips it hung by worn through (swung at most {j.MostRel:0.0} m/s on them)"; jawsWornSinceLog++; }
                            }
                        }
                    }
                    if (why != null) LetJawGo(j, why, now);
                }
                if (j.Waits.Count > 0 && now >= j.LookAt)
                {
                    j.LookAt = now + 0.3f;
                    for (int k = j.Waits.Count - 1; k >= 0; k--)
                    {
                        var (mine, w, isHead) = j.Waits[k];
                        if (w == null || w.WasCollected || mine == null || mine.WasCollected) { j.Waits.RemoveAt(k); continue; }
                        // (his head: only once it is out of it, however long that takes; the rest after 8 s anyway)
                        // (106: his head once it is no more than 1.2 cm in it, after its first 0.6 s: it hangs just under it, never quite out)
                        if (In(mine, w, isHead && now - j.At > 0.6f ? 0.012f : 0.002f) && (isHead || now - j.At < 8f)) continue;
                        Physics.IgnoreCollision(mine, w, false);
                        j.Waits.RemoveAt(k);
                        if (isHead) { j.HeadMet++; jawHeadTouchSinceLog++; }
                    }
                }
            }
        }
        catch (Exception e) { JawFail(e); }
        static float Stretch(ConfigurableJoint jt, Rigidbody stay) => ((Vector3)jt.transform.TransformPoint(jt.anchor) - (Vector3)stay.transform.TransformPoint(jt.connectedAnchor)).magnitude;
    }

    private void LetJawGo(HungJaw j, string why, float now)
    {
        j.Loose = true;
        j.LetGoAt = now;
        try { if (j.J1 != null && !j.J1.WasCollected) UnityEngine.Object.Destroy(j.J1); } catch { }
        try { if (j.J2 != null && !j.J2.WasCollected) UnityEngine.Object.Destroy(j.J2); } catch { }
        j.J1 = j.J2 = null;
        DropFace(j);
        try { if (j.Rb != null && !j.Rb.WasCollected) j.Rb.WakeUp(); } catch { }
        jawsFellSinceLog++;
        JawSay(j.Id, $"jaw fell off: {why} (it hung {now - j.At:0.0} s)");
    }

    private void DropJaw(HungJaw j)
    {
        if (j.Rim != null && rims.Remove(j.Rim)) DropRim(j.Rim);
        try { if (j.Go != null && !j.Go.WasCollected) UnityEngine.Object.Destroy(j.Go); } catch { }
        j.Go = null;
    }

    private void ClearJaws()
    {
        foreach (var j in jaws) DropJaw(j);
        jaws.Clear();
    }

    // (91) not in the gap where his jaw was: nothing there to push in any more
    private static bool InJawGap(Cave jaw, float theta, float r, float y)
    {
        float off = theta - jaw.Theta;
        off -= 6.2831853f * MathF.Round(off / 6.2831853f);
        return MathF.Abs(off) * r < jaw.Wide * 1.1f && y < jaw.Rest.y + jaw.High * 1.15f;
    }

    private string JawStatus()
    {
        int hanging = 0, loose = 0;
        foreach (var j in jaws) if (j.Loose) loose++; else hanging++;
        string s = jawsBroken ? "jaws can't tear loose" : $"jaws torn loose {jawsSinceLog} (by shots {jawsByShotsSinceLog}, by blows {jawsByBlowsSinceLog}; hits on jaws {jawHitsSinceLog}; hung on {jawsHungSinceLog}, fell off {jawsFellSinceLog} (jerked off {jawsJerkedSinceLog}, worn through {jawsWornSinceLog}), strings across {jawStringsSinceLog}, his face made solid for them {jawFacesSinceLog} (moved clear of the jaw {jawFaceMovedSinceLog} steps), came out of his head and lie against it {jawHeadTouchSinceLog}; caved-in gore kept beside the gap {jawCavesKeptSinceLog}; now hanging {hanging}, lying loose {loose})";
        jawsSinceLog = jawsByShotsSinceLog = jawsByBlowsSinceLog = jawsHungSinceLog = jawsFellSinceLog = jawStringsSinceLog = jawHitsSinceLog = jawHeadTouchSinceLog = jawFacesSinceLog = jawFaceMovedSinceLog = jawCavesKeptSinceLog = 0;
        return s;
    }

    // ================================================================ the press: his lower face pushed in

    // (from LayCave for a Cave with Jaw set) deep all the way from under his upper lip down to the bottom of his head, across his
    // mouth's width; none past his upper lip, nor on his neck. a: the game's pressShare.
    private static void LayJaw(HumanoidTissue t, int chain, Cave c, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> a)
    {
        var floors = t.floors;
        int lo = Math.Max(0, (int)((c.Rest.y - c.High * 1.6f) / SinkRow) - 1), hi = Math.Min(SinkRows - 1, (int)((c.Rest.y + c.High) / SinkRow) + 1);
        for (int row = lo; row <= hi; row++)
        {
            float y = (row + 0.5f) * SinkRow;
            int region = HumanoidTissue.RegionOf(chain, y), at = chain * 5 + region;
            if (region != 4) continue;                       // (his head only)
            float least = floors != null && at < floors.Length ? ((Vector4)floors[at]).x : 0f;
            float v = (y - c.Rest.y) / c.High;
            // (full up to near his lip: the rows are 2 cm, and where the last full one ended lower our skin under his lip lay nearly
            // flush, no room for his upper teeth: bench)
            float fv = (1f - Smooth01((v - 0.80f) / 0.40f)) * Math.Clamp((v + 1.6f) / 0.4f, 0f, 1f);
            if (fv <= 0f) continue;
            for (int way = 0; way < SinkWays; way++)
            {
                float th = (way + 0.5f) / SinkWays * 6.2831853f - MathF.PI, off = th - c.Theta;
                off -= 6.2831853f * MathF.Round(off / 6.2831853f);
                if (MathF.Abs(off) > 1.5f) continue;
                float r = t.CoreTo(chain, y, th);
                if (!(r > 0.02f)) continue;
                float u = MathF.Abs(off) * r / c.Wide, fu = 1f - Smooth01((u - 0.80f) / 0.35f);
                if (fu <= 0f) continue;
                float rough = MathF.Sin(row * 12.9898f + way * 78.233f + c.Seed) * 43758.547f;
                float d = c.Deep * fu * fv * (0.9f + 0.2f * (rough - MathF.Floor(rough)));
                d = Math.Min(d, Math.Max(0f, r * 0.98f - least));
                float shell = Math.Max(r - SinkShell, least), d1 = Math.Min(d, r - shell), d2 = Math.Min(d - d1, shell - least);
                int i = ((chain * SinkRows + row) * SinkWays + way) * 2;
                if (i + 1 >= a.Length) continue;
                float all1 = r * r - shell * shell, all2 = shell * shell - least * least;
                float s1 = all1 > 1e-8f ? (r * r - (r - d1) * (r - d1)) / all1 : 0f, s2 = d2 > 0f && all2 > 1e-8f ? (shell * shell - (shell - d2) * (shell - d2)) / all2 : 0f;
                if (a[i] < s1) a[i] = Math.Clamp(s1, 0f, 1f);
                if (a[i + 1] < s2) a[i + 1] = Math.Clamp(s2, 0f, 1f);
            }
        }
        // his skull open there (else the game holds his skin out 8 mm in): its middle, lower down, and to either side
        c.Holes.Clear();
        Vector2 ax = HumanoidTissue.AxisXZ(chain, c.Rest.y);
        float out1 = MathF.Sqrt((c.Rest.x - ax.x) * (c.Rest.x - ax.x) + (c.Rest.z - ax.y) * (c.Rest.z - ax.y)), turn = Math.Max(c.Wide - 0.020f, 0.015f) / Math.Max(out1, 0.05f);
        c.Holes.Add(new Vector4(ax.x + MathF.Cos(c.Theta) * out1, c.Rest.y, ax.y + MathF.Sin(c.Theta) * out1, 0.06f));
        float y2 = c.Rest.y - 0.7f * c.High;
        Vector2 ax2 = HumanoidTissue.AxisXZ(chain, y2);
        float r2 = t.CoreTo(chain, y2, c.Theta);
        if (r2 > 0.02f && r2 < 0.2f) c.Holes.Add(new Vector4(ax2.x + MathF.Cos(c.Theta) * r2, y2, ax2.y + MathF.Sin(c.Theta) * r2, 0.05f));
        for (int k = 0; k < 2; k++)
        {
            float th = c.Theta + (k == 0 ? turn : -turn);
            c.Holes.Add(new Vector4(ax.x + MathF.Cos(th) * out1, c.Rest.y, ax.y + MathF.Sin(th) * out1, 0.05f));
        }
        SkullHoles(t, c);
        static float Smooth01(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }
    }
}
