using System;
using System.Collections.Generic;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// What is seen in flesh torn open (FlowCore.Open.cs):
///  - nothing of the game's: it draws his insides (silvery ribs, its own organs) with a command buffer after everything
///    solid, so they lay over our hole and fought with its walls (owner's capture: "the old gore is visible through it,
///    it flickers"), and its torn skin (TornTissue1050) stood up out of it. Both are left out on a body with a hole of ours;
///  - now and then, in a deep one, a glimpse of one of his organs, ours: bloody, in the dark, most of it under the meat of
///    the hole's floor (all that lay behind it was shown at first: owner: "his organs are too visible"). A heart beats as
///    long as he lives. His gut is left out too as long as it stays in him.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class SeenOrgan { public OrganKind Kind; public int Slot; public GameObject Go; public MeshRenderer Mr; public Vector3 At, X, Y, Z; public float Seed; public Quaternion Was; public bool Set; public float SunShown = -1f; public LampLit Lit; public float LitAt; }

    internal static readonly HashSet<IntPtr> HoledBodies = new();      // RagdollBody: the game's own insides aren't drawn (GameHooks.InsideReadPostfix)
    internal static int InsideHook, InsidesLeftOut;
    // (left out on any body with a hole of ours, every other wound of his (the game's exits) showed as a dark pit: owner's
    // "black patches". Drawn on all of them, his ribs stood out of the skin we sink in round a hole. So: left out as long as
    // no other big wound of the game's is turned towards the eye)
    internal static readonly HashSet<IntPtr> InsidesOut = new();
    internal static readonly Dictionary<IntPtr, (bool Any, bool Open, bool Org)> InsidesWere = new();
    private float insidesLookAt;
    private readonly Dictionary<IntPtr, SkinnedMeshRenderer> tissueOff = new();
    private readonly List<IntPtr> tissueBack = new();
    private float gutQueueAt, gutLookAt;
    private readonly List<MeshRenderer> gutOff = new();     // guts that still lie in him, not drawn
    private int gutLogs;
    private int insideErrors, organsSeenSinceLog;
    private static readonly int[] seenIds = new int[6];

    // every frame
    private void UpdateInsides(float now)
    {
        if (insideErrors > 3) return;
        try
        {
            HoledBodies.Clear();
            foreach (var o in opens)
            {
                if (o.Rim == null && o.Work == null) continue;      // (also while it is being made: for a frame or two one saw his ribs)
                if (HoledBodies.Add(o.Body)) { HideTissue(o); if (now >= insidesLookAt || now < insidesLookAt - 1f) LookWhetherOut(o); }
                if (o.Rim != null) ShowOrgans(o, now);
            }
            // (88b) his trunk cut in two with our own ends on it: the game's insides and torn skin there are left out the same way
            foreach (var kv in cutOpen)
            {
                if (kv.Value == null || kv.Value.WasCollected) continue;
                if (HoledBodies.Add(kv.Key)) { HideTissue(kv.Value, kv.Key, kv.Value.Id); if (now >= insidesLookAt || now < insidesLookAt - 1f) LookWhetherOut(kv.Value, kv.Key, kv.Value.Id); }
            }
            // (108) his head's torn rims and the torn or cut ends of his limbs: the game's insides (the shell of his skull, his bones) and its
            // torn skin there are left out the same way. They stood over a head shot off as a faceted pink shell (owner, "the shapes are still
            // there", capture 20261218-205125)
            rimInsideBodies = 0;
            foreach (var r in rims)
            {
                if (!RimHidesInsides(r)) continue;
                var ob = r.Of;
                if (HoledBodies.Add(r.Body)) { rimInsideBodies++; HideTissue(ob, r.Body, r.Id); if (now >= insidesLookAt || now < insidesLookAt - 1f) LookWhetherOut(ob, r.Body, r.Id); }
            }
            // (176) .. heads a blade cut flat, emptied by us, and cuts part way through with walls of ours: the game's lips along them stood there
            foreach (var h in cutHeads.Values)
            {
                if (h.Holes.Count == 0 || HoledBodies.Contains(h.Body)) continue;
                foreach (var b in bodies) if (b != null && !b.WasCollected && b.Pointer == h.Body) { HoledBodies.Add(h.Body); HideTissue(b, h.Body, b.Id); break; }
            }
            foreach (var pc in partCuts) if (pc.B != null && !pc.B.WasCollected && HoledBodies.Add(pc.Body)) HideTissue(pc.B, pc.Body, pc.B.Id);
            if (now >= insidesLookAt || now < insidesLookAt - 1f) { insidesLookAt = now + 0.12f; InsidesOut.RemoveWhere(q => !HoledBodies.Contains(q)); if (InsidesWere.Count > 60) InsidesWere.Clear(); ForceInsides(); }
            if (tissueOff.Count > 0)
            {
                tissueBack.Clear();
                foreach (var kv in tissueOff) if (!HoledBodies.Contains(kv.Key)) tissueBack.Add(kv.Key);
                foreach (var b in tissueBack)
                {
                    var mr = tissueOff[b];
                    tissueOff.Remove(b);
                    try { if (mr != null && !mr.WasCollected) mr.forceRenderingOff = false; } catch { }
                }
            }
            if ((HoledBodies.Count > 0 || gutOff.Count > 0) && (now >= gutLookAt || now < gutLookAt - 1f)) { gutLookAt = now + 0.3f; HideGuts(); }
            // his gut, where it hangs out: after the hole, or the hole cuts it off
            if (HoledBodies.Count > 0 && now >= gutQueueAt)
            {
                gutQueueAt = now + 1f;
                // (87: 2499, before the guard over his sunk-in skin at 2500, which keeps the game's ribs from showing there)
                var m = HumanoidGut1040.material;
                if (m != null && m.renderQueue < 2499) m.renderQueue = 2499;
                else if (m != null && m.renderQueue == 2500) m.renderQueue = 2499;
                m = HumanoidGut1040.stripMat45;
                if (m != null && m.renderQueue < 2499) m.renderQueue = 2499;
                else if (m != null && m.renderQueue == 2500) m.renderQueue = 2499;
            }
        }
        catch (Exception e) { if (insideErrors++ < 3) Plugin.L.LogWarning($"Sanguine: what shows in torn open flesh: {(insideErrors == 1 ? e.ToString() : e.Message)}"); }
    }

    // (108) a torn head or limb end of ours on his own body (not a wound: those are in opens; not the jaw on a body of its own)
    private int rimInsideBodies, rimInsideMost;
    private static bool RimHidesInsides(TornRim r)
    {
        if (r.Wound || r.JawPiece || r.JawGap || r.Dropped || r.Of == null || r.Body == IntPtr.Zero) return false;
        try { return !r.Of.WasCollected && r.Of.Pointer == r.Body; } catch { return false; }
    }

    // does any other big wound of the game's on him face the eye? Then his insides have to be drawn behind it
    private void LookWhetherOut(OpenWound o) => LookWhetherOut(o.B, o.Body, o.Id);
    private void LookWhetherOut(RagdollBody ob, IntPtr body, int id)
    {
        var o = (B: ob, Body: body, Id: id);
        var t = HumanoidTissue.Of(o.B);
        var items = GameWounds.Of(t);
        bool bare = false;
        if (items.There && viewCam != null)
        {
            Vector3 eye = viewCam.transform.position;
            int n = items.Count;
            for (int i = 0; i < n && !bare; i++)
            {
                var c = items[i];
                if (!(c.Radius > 0.014f && c.Radius < 0.4f)) continue;
                var zone = ZoneFor(o.B, c);
                if (zone == null || !Trunkish(zone.Region) || IsQuiet(o.Id, c.Rest)) continue;
                bool ours = false;
                // (pellet wounds just beside a hole count as its own: they lie in the skin sunk in round it, and with the game's insides
                // drawn for them its ribs stood out of that skin: owner, "ribs still seem to show")
                foreach (var q in opens) if (q.Id == o.Id && q.Body == o.Body && q.Kind != 6 && q.Chain == c.Chain && q.Rim != null && Covers(q, c.Rest, c.Radius < 0.03f ? 0.07f : 0.02f)) { ours = true; break; }
                if (ours) continue;
                Vector3 p = HumanoidTissue.FromRest60(zone, c.Rest), q1 = HumanoidTissue.FromRest60(zone, (Vector3)c.Rest + (Vector3)c.Normal * 0.05f);
                bare = Dot(q1 - p, eye - p) > 0f && !cutOpen.ContainsKey(body);      // (160: never on one torn in two: his insides hung in the open halves)
                // (87: which of the game's wounds it is that lets his ribs be drawn, the first few times)
                if (bare && Settings.DebugLog.Value && InsidesOut.Contains(o.Body) && insideSayLogs < 16)
                {
                    insideSayLogs++;
                    float near = 9f;
                    foreach (var q in opens) if (q.Id == o.Id && q.Body == o.Body && q.Chain == c.Chain) near = Math.Min(near, ((Vector3)q.Rest - (Vector3)c.Rest).magnitude);
                    Plugin.L.LogInfo($"Sanguine: body {o.Id}'s insides drawn again for the game's {(c.Exit ? "exit " : "")}wound in his {zone.name}: {c.Radius * 100f:0.0} cm across{(near < 8f ? $", {near * 100f:0} cm from a hole of ours" : "")} (his skin sunk in round our holes is guarded: the ribs stay behind it)");
                }
            }
        }
        if (bare) InsidesOut.Remove(o.Body); else InsidesOut.Add(o.Body);
    }
    private int insideSayLogs;

    // Left out now, not only when the game next works his insides out (GameHooks.InsideReadPostfix): it does that only when
    // something of him has gone, and our hole comes 40-100 ms after the hit, so the record stayed "drawn" (log: "left out on 1
    // of 1 bodies (0x, hook in)"): owner, "ribs still seem to show"). Put back once no hole of ours wants them out.
    internal static int InsidesForced;
    private readonly Dictionary<IntPtr, RagdollBody> insideBodies = new();
    private readonly List<IntPtr> insideBack = new();
    private void ForceInsides()
    {
        Il2CppSystem.Collections.Generic.Dictionary<RagdollBody, OrganXRay.InsideRec> all = null;
        try { all = OrganXRay.live?.insideOf; } catch { }
        if (all == null) return;
        foreach (var o in opens) Force(o.B, o.Body);
        foreach (var kv in cutOpen) Force(kv.Value, kv.Key);
        foreach (var r in rims) if (RimHidesInsides(r)) Force(r.Of, r.Body);
        void Force(RagdollBody ob, IntPtr body)
        {
            if (ob == null || ob.WasCollected || !InsidesOut.Contains(body)) return;
            if (!all.TryGetValue(ob, out var rec) || rec == null || !(rec.Any || rec.Open)) return;
            InsidesWere[body] = (rec.Any, rec.Open, rec.OrgOn);
            insideBodies[body] = ob;
            rec.Any = false;
            rec.Open = false;
            rec.OrgOn = false;
            InsidesForced++;
        }
        if (insideBodies.Count == 0) return;
        insideBack.Clear();
        foreach (var kv in insideBodies) if (!InsidesOut.Contains(kv.Key)) insideBack.Add(kv.Key);
        foreach (var key in insideBack)
        {
            var b = insideBodies[key];
            insideBodies.Remove(key);
            if (!InsidesWere.TryGetValue(key, out var was)) continue;
            InsidesWere.Remove(key);
            if (b == null || b.WasCollected || !all.TryGetValue(b, out var rec) || rec == null || rec.Any || rec.Open) continue;
            rec.Any = was.Any; rec.Open = was.Open; rec.OrgOn = was.Org;
        }
    }

    // The game's gut is drawn as long as it hangs out of him; coiled up in the hole it isn't.
    private void HideGuts()
    {
        foreach (var mr in gutOff) try { if (mr != null && !mr.WasCollected) mr.forceRenderingOff = false; } catch { }
        gutOff.Clear();
        foreach (var o in opens)
        {
            if (o.Rim == null || o.Bone == null || o.Made == null || !Trunkish(o.Zone.Region)) continue;
            Look(HumanoidGut1040.all, "gut");
            Look(HumanoidGut1040.allLarge, "large gut");

            void Look(Il2CppSystem.Collections.Generic.Dictionary<RagdollBody, HumanoidGut1040> all, string what)
            {
                if (all == null || !all.TryGetValue(o.B, out var g) || g == null || g.WasCollected) return;
                var mr = g.DrawnRenderer49;
                if (mr == null) return;
                foreach (var q in gutOff) if (q.Pointer == mr.Pointer) return;
                // how far any of it is out of the hole
                Vector3 p = o.Bone.TransformPoint(o.Rim.At), n = Unit(o.Bone.TransformDirection(o.Rim.Out));
                int links = Math.Min(g.LinkCount, 80), outside = 0;
                for (int i = 0; i < links; i++)
                {
                    var rb = g.LinkBody(i);
                    if (rb == null) continue;
                    var d = (Vector3)rb.position - p;
                    float up = Dot(d, n), side = (d - n * up).magnitude;
                    if (up > 0.035f || (side > o.Mean + 0.03f && up > 0.015f - 0.5f * side * side / o.Rc) || side > o.Rc * 1.5f) outside++;
                }
                bool hide = outside < 2;
                if (hide) { mr.forceRenderingOff = true; gutOff.Add(mr); }
                if (Settings.DebugLog.Value && links > 0 && gutLogs < 12 && gutSaid.Add((o.Id, what, hide))) { gutLogs++; Plugin.L.LogInfo($"Sanguine: body {o.Id}'s {what}: {outside} of {links} links hang out of the hole in {o.Zone.name}: {(hide ? "not drawn" : "drawn")}"); }
            }
        }
    }
    private readonly HashSet<(int, string, bool)> gutSaid = new();

    private void HideTissue(OpenWound o) => HideTissue(o.B, o.Body, o.Id);
    private void HideTissue(RagdollBody ob, IntPtr body, int id)
    {
        var o = (B: ob, Body: body, Id: id);
        // (looked up again now and then: the game makes it anew, and the new one showed for a moment)
        bool again = (Time.frameCount + o.Id) % 12 == 0;
        if (tissueOff.TryGetValue(o.Body, out var known) && known != null && !known.WasCollected && !again) { if (!known.forceRenderingOff) known.forceRenderingOff = true; return; }
        // (120: never found once in the owner's logs, "its torn skin hidden on 0"; its lips along a cut stood past our leg ends as a pink
        // faceted sleeve, captures 20261220-1325..: looked for every way now, and why not said once a body)
        var mr = TornTissueOf(o.B, out string why);
        if (mr == null)
        {
            if (Settings.DebugLog.Value && tissueWhyLogs < 12 && tissueWhy.Add((o.Id, why))) { tissueWhyLogs++; Plugin.L.LogInfo($"Sanguine: body {o.Id}'s torn skin of the game's not hidden: {why}"); }
            return;
        }
        if (known != null && !known.WasCollected && known.Pointer == mr.Pointer) { if (!known.forceRenderingOff) known.forceRenderingOff = true; return; }
        mr.forceRenderingOff = true;
        tissueOff[o.Body] = mr;
    }
    // (176) every torn skin of the game's, met in its own LateUpdate (after ours or before it: it is hidden right there as well)
    internal static int TornTissueHook;
    private static readonly Dictionary<IntPtr, (IntPtr Body, TornTissue1050 T)> tissueMet = new();      // the thing itself: whose it is
    private static readonly Dictionary<IntPtr, TornTissue1050> tissueOf = new();                        // by body
    private static int tissueHiddenSL, tissueErrors;
    internal static void NoteTornTissue(TornTissue1050 t)
    {
        var s = self;
        if (s == null || t == null || tissueErrors > 3) return;
        try
        {
            if (!tissueMet.TryGetValue(t.Pointer, out var m))
            {
                var b = t.body;
                if (b == null) return;
                if (tissueMet.Count > 160) { tissueMet.Clear(); tissueOf.Clear(); }
                tissueMet[t.Pointer] = m = (b.Pointer, t);
                tissueOf[b.Pointer] = t;
            }
            if (!HoledBodies.Contains(m.Body)) return;
            var mr = t.smr;
            if (mr == null || mr.WasCollected) return;
            if (!mr.forceRenderingOff) { mr.forceRenderingOff = true; tissueHiddenSL++; }
            s.tissueOff[m.Body] = mr;
        }
        catch (Exception e) { if (++tissueErrors <= 3) Plugin.L.LogWarning($"Sanguine: the game's torn skin: {e.Message}"); }
    }
    private readonly HashSet<(int, string)> tissueWhy = new();
    private int tissueWhyLogs;
    // the game's torn skin of that body (its lips and flaps along cuts and round wounds): by its dictionary, else by looking through it
    private static SkinnedMeshRenderer TornTissueOf(RagdollBody b, out string why)
    {
        why = "";
        TornTissue1050 t = null;
        if (tissueOf.TryGetValue(b.Pointer, out var met) && met != null && !met.WasCollected)
        {
            SkinnedMeshRenderer mm = null;
            try { mm = met.smr; } catch { }
            if (mm != null && !mm.WasCollected) return mm;
        }
        var all = TornTissue1050.all;
        if (all == null) { why = "the game keeps no list of it"; return null; }
        try { if (!all.TryGetValue(b, out t)) t = null; } catch { t = null; }
        if (t == null || t.WasCollected) { why = $"none of his in its list ({all.Count} bodies in it)"; return null; }
        SkinnedMeshRenderer mr = null;
        try { mr = t.smr; } catch { }
        if (mr == null) try { mr = t.Renderer; } catch { }
        if (mr == null || mr.WasCollected) why = "it has no renderer";
        return mr;
    }

    // ---------------------------------------------------------------- his organs in it

    private void ShowOrgans(OpenWound o, float now)
    {
        if (o.Rim.PitGo == null || o.Made == null || !Trunkish(o.Zone.Region) || !OrgansOn || insideMat == null || o.Gash || o.Kind == 7 || o.Kind == 8) return;      // (a gash is too narrow to see them in; an exit wound too; skin peeled off is too shallow)
        if (now >= o.OrgansAt || now < o.OrgansAt - 1f) { o.OrgansAt = now + 0.25f; PlaceOrgans(o); }
        if (o.Organs.Count == 0 || o.Bone == null) return;
        bool show = o.Rim.PitGo.activeSelf;
        var turn = o.Bone.rotation;
        foreach (var g in o.Organs)
        {
            if (g.Go == null) continue;
            if (g.Go.activeSelf != show) g.Go.SetActive(show);
            if (!show) continue;
            g.Go.transform.position = o.Bone.TransformPoint(g.At);
            if (organsStill && now >= g.LitAt) { g.LitAt = now + 0.3f; if (Relight(g.Go.transform.position, Unit(o.Bone.TransformDirection(o.Made.Out)), ref g.Lit)) g.Set = false; }
            bool beats = g.Kind == OrganKind.Heart && o.Alive;
            if (g.Set && !beats && Math.Abs(Quaternion.Dot(turn, g.Was)) > 0.99999f && (o.Rim == null || MathF.Abs(o.Rim.Sun - g.SunShown) < 0.02f)) continue;
            g.Was = turn;
            g.Set = true;
            LookOfSeen(o, g, beats ? now : 0f);
        }
    }

    private void LookOfSeen(OpenWound o, SeenOrgan g, float beatAt)
    {
        if (seenIds[0] == 0) { for (int i = 0; i < 3; i++) seenIds[i] = Id("_OrgM" + i); seenIds[3] = Id("_Organ"); seenIds[4] = Id("_Organ2"); seenIds[5] = Id("_OrgMid"); }
        organBlock ??= new MaterialPropertyBlock();
        organBlock.Clear();
        Vector3 x = Unit(o.Bone.TransformDirection(g.X)), y = Unit(o.Bone.TransformDirection(g.Y)), z = Unit(o.Bone.TransformDirection(g.Z));
        organBlock.SetVector(seenIds[0], new Vector4(x.x, x.y, x.z, 0f));
        organBlock.SetVector(seenIds[1], new Vector4(y.x, y.y, y.z, 0f));
        organBlock.SetVector(seenIds[2], new Vector4(z.x, z.y, z.z, 0f));
        organBlock.SetVector(seenIds[3], new Vector4((int)g.Kind, g.Seed, o.Rim.Born, 1f));
        float beat = 0f;
        if (beatAt > 0f)
        {
            float ph = beatAt * 1.7f;
            ph -= MathF.Floor(ph);
            float a = ph / 0.12f - 1f, c = (ph - 0.26f) / 0.12f - 1f;
            beat = MathF.Exp(-a * a * 2f) * 0.6f + MathF.Exp(-c * c * 2f);
        }
        organBlock.SetVector(seenIds[4], new Vector4(0f, beat, 0f, 0.05f));     // (w: lies in his shadow; 0.5 drew it near black)
        var mid = (organShapes[g.Slot].Middle - organShapes[(int)g.Kind].Middle) * 100f;
        organBlock.SetVector(seenIds[5], new Vector4(mid.x, mid.y, mid.z, 0f));
        // (96: drawn after 2500, so the sun's shade is the hole's, from our rays)
        g.SunShown = o.Rim != null ? o.Rim.Sun : 1f;
        organBlock.SetVector(Id("_CFSunVis"), new Vector4(g.SunShown, o.Rim != null ? 1f : 0f, 0f, 0f));
        LampBlock(organBlock, g.Lit);
        g.Mr.SetPropertyBlock(organBlock);
    }

    // which of them lie behind this hole, and where they go (in the bone's space)
    private void PlaceOrgans(OpenWound o)
    {
        try { o.Alive = !o.B.Dead; } catch { o.Alive = false; }
        var s = InsidesOf(o.Id, out _);
        int sig = s.Taken * 31 + (int)(o.MadeAt * 100f);
        for (int k = 1; k < OrganShapes.Kinds; k++) sig = sig * 5 + (s.Wear[k] >= ShreddedAt ? 2 : s.Wear[k] >= TornAt ? 1 : 0) + (ModelTaken(s, o.Id, (OrganKind)k) ? 3 : 0);
        if (sig == o.OrganSig) return;
        o.OrganSig = sig;
        DropSeen(o);
        if (o.Bone == null || !Trunk(o.B, out var f)) return;
        var to = new Pose3(o.Bone.worldToLocalMatrix);
        Vector3 ax = Unit(to.Way(f.Right)), ay = Unit(to.Way(f.Up)), az = Unit(to.Way(f.Fwd)), p = o.Rim.At, n = o.Rim.Out;
        float floor = o.Deep, wide = o.Mean;
        // (not in every hole, and only once it goes that deep)
        if ((floor < 0.050f && !o.Surgical) || (Frac(o.Seed * 611.7f) > 0.80f && !o.Surgical) || (o.Bullet && wide < 0.022f)) return;      // (100: not in a bullet's narrow hole)
        var fits = new List<(float Front, SeenOrgan G)>();
        for (int k = 1; k < OrganShapes.Kinds; k++)
        {
            var kind = (OrganKind)k;
            if (s.Has(kind) || ModelTaken(s, o.Id, kind)) continue;
            bool other = false;
            foreach (var q in opens) if (q != o && q.Id == o.Id && q.Rim != null) foreach (var g in q.Organs) other |= g.Kind == kind;
            if (other) continue;
            if (s.Wear[k] >= ShreddedAt) continue;           // (nothing left of it one would know)
            int slot = k;
            var shape = organShapes[slot];
            if (shape == null || organMeshes[slot] == null) continue;
            var mid = shape.Middle - organShapes[k].Middle;
            Vector3 at = to.Point(OrganAt(o.B, kind, f)) + ax * mid.x + ay * mid.y + az * mid.z;
            // its nearest bit behind the hole
            float front = 9f, under = 9f;                    // (under: how far it keeps under his skin, which curves away to the sides)
            for (int i = 0; i < shape.Points.Length; i++)
            {
                var q = shape.Points[i];
                var w = at + ax * q.x + ay * q.y + az * q.z - p;
                float deep = -Dot(w, n), off = (w + n * deep).magnitude;
                if (off < wide * 0.85f + shape.PointR[i] * 0.5f) front = Math.Min(front, deep - shape.PointR[i]);
                if (off < wide + shape.PointR[i]) under = Math.Min(under, deep - shape.PointR[i] - off * off / (2f * o.Rc));
            }
            // (the skin over it was pressed or shot away: it lies deeper than the atlas has it, never out of the hole)
            if (front > floor + 0.004f) continue;
            // (2 cm out of the floor was buried by the torn-up floor and its gobs: owner "his organs aren't really visible")
            float push = Math.Max(floor - Math.Min(0.055f, floor * 0.45f) - front, 0.014f - under);
            if (push > 0.10f) continue;
            // (one that was seen before rather than another: they changed places when it was made anew)
            bool seen = (o.SeenOrgans >> k & 1) != 0;
            fits.Add((front - (seen ? 0.05f : 0f), new SeenOrgan { Kind = kind, Slot = slot, At = at - n * push, X = ax, Y = ay, Z = az, Seed = 3f + 1.7f * k + o.Seed * 9f }));
        }
        fits.Sort((a, b) => a.Front.CompareTo(b.Front));
        for (int i = 0; i < fits.Count && i < (o.Surgical ? 3 : 1); i++)
        {
            var g = fits[i].G;
            g.Go = new GameObject("CarlFlowInside");
            g.Go.transform.SetParent(organRoot.transform, false);
            var mf = new MeshFilter(g.Go.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<MeshFilter>()).Pointer);
            g.Mr = new MeshRenderer(g.Go.AddComponent(Il2CppInterop.Runtime.Il2CppType.Of<MeshRenderer>()).Pointer);
            mf.sharedMesh = organMeshes[g.Slot];
            g.Mr.sharedMaterial = insideMat;
            g.Mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            g.Mr.receiveShadows = false;
            g.Mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
            g.Go.layer = o.Bone.gameObject.layer;
            o.Organs.Add(g);
            o.SeenOrgans |= 1 << (int)g.Kind;
            organsSeenSinceLog++;
            o.OrgansSaid += (o.OrgansSaid.Length > 0 ? ", " : "") + OrganShapes.Name(g.Kind);
        }
        if (o.OrgansSaid.Length > 0 && Settings.DebugLog.Value && openLogs++ < 160) Plugin.L.LogInfo($"Sanguine: in the hole in body {o.Id}'s {o.Zone.name} one sees: {o.OrgansSaid}");
        o.OrgansSaid = "";
    }

    private static void DropSeen(OpenWound o)
    {
        foreach (var g in o.Organs) if (g.Go != null) UnityEngine.Object.Destroy(g.Go);
        o.Organs.Clear();
    }

    private string InsideStatus()
    {
        int n = 0;
        foreach (var o in opens) n += o.Organs.Count;
        rimInsideMost = Math.Max(rimInsideMost, rimInsideBodies);
        string s = $"his organs seen in them {n}, the game's insides left out on {InsidesOut.Count} of {HoledBodies.Count} bodies (of them for torn heads and limb ends of ours at most {rimInsideMost}; {InsidesLeftOut}x by the hook, {InsidesForced}x at once; hook {(InsideHook > 0 ? "in" : "MISSING")}), its torn skin hidden on {tissueOff.Count} ({tissueHiddenSL}x as it was drawn anew, hook {TornTissueHook})";
        InsidesLeftOut = InsidesForced = 0; tissueHiddenSL = 0;
        rimInsideMost = 0;
        organsSeenSinceLog = 0;
        return s;
    }
}