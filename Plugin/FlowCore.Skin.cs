using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (171) Loose skin in the player's own hands. Owner: "The skin should also maybe be interactable with the player after its partially torn,
/// you could tear it off yourself." A flap that hangs off him is taken hold of with the game's own grab, as the organs are (a small
/// ball put where it is aimed at: FlowCore.Organs.Hold.cs); pulled, more of his skin comes loose, along the way it is pulled, and past
/// what will come, or with a jerk, it tears off (TearSkin). What is torn off is a sheet of its own (Pelt): it falls, folds over what it
/// lies on (him too: FleshOpen.SkinDistance), and can be picked up and thrown. The surgeon's gripper tears it off the same way.
/// </summary>
internal sealed partial class FlowCore
{
    private const int MostPelts = 12;
    internal static int SkinOut;                             // flaps and pieces of skin the player could take hold of

    // ======================================================================== a piece of his skin torn off him
    private sealed class Pelt
    {
        public TornRim R; public GameObject Root; public RagdollBody B; public IntPtr Body; public int Id;
        public SkinCloth S; public Il2CppStructArray<UnityEngine.Vector3> Mpi, Mni;
        public float Left, Born, DripAt, LookAt; public bool OnHim;
        // whom it may lie on, how he lies (in the space of one of his parts)
        public RagdollBody On; public Transform OnT; public SkinDistance Skin; public Task<SkinDistance> Work; public Transform WorkT; public Vector3 OnAt, OnUp, SkinMid;
    }
    private readonly List<Pelt> pelts = new();
    private int peltsMadeSL, peltsByHandSL, skinHeldSL, skinMissedSL, skinLogs, peltsAwake;
    private bool looseSkinBroken;

    // the flap torn off where it hangs on. hand: where it is held (null: it isn't)
    private Pelt TearSkin(OpenWound o, PeelStrip s, Vector3? hand, string by, float now)
    {
        var lay = s.Laid.Now;
        var r = o.Rim;
        Pelt p = null;
        if (r != null && r.Bone != null && lay != null && lay.Space == r.Bone.Pointer.ToInt64() && lay.Flat != null && lay.Sk != null)
        {
            var at = new Vector3[lay.X.Length]; var nn = new Vector3[lay.X.Length];
            var to = new Pose3(r.Bone.localToWorldMatrix);
            for (int i = 0; i < at.Length; i++) { at[i] = to.Point(lay.X[i]) + (lay.Sf != null ? r.S * lay.Sf[i] : default); nn[i] = Unit(to.Way(lay.N[i])); }
            HideFlap(r, lay);
            if (Settings.Gore(Settings.FleshChunks) > 0f) p = MakePelt(o, s, r, lay, at, nn, now);
            // blood along the line it hung on at
            for (int c = 0; c < lay.FC; c += Math.Max(1, lay.FC / 5))
            {
                var h = at[c * lay.FR];
                if (!IsFiniteV(h)) continue;
                HeadBlood(h, Unit((hand ?? h + Vector3.up) - h + Vector3.up * 0.1f), 0.8f, 3, now);
                NoteBleeding(h);
            }
            GoreSound(GoreMix.Kind.Pull, at[lay.FC / 2 * lay.FR], 0.9f, 0.85f + 0.15f * Rand());
        }
        s.Off = true; s.Held = false; s.ByHand = false;
        o.Hold = true; o.Looks = 0;
        o.DueAt = Math.Min(o.DueAt, now);
        peltsMadeSL++;
        if (by == "the player") peltsByHandSL++;
        if (Settings.DebugLog.Value && skinLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {o.Id}'s skin TORN OFF his {o.Zone.name} by {by}: {s.Half * 200f:0} x {s.Free * 100f:0} cm of it{(p == null ? " (no piece of it made)" : $", a piece of {p.S.C} x {p.S.N} points")}");
        return p;
    }

    // that flap's triangles out of the wound's mesh at once (the wound is made anew without it a moment later)
    private static void HideFlap(TornRim r, FleshOpen.LaidFlap lay)
    {
        if (r.Mesh == null || r.Part == null || lay.To <= lay.From || lay.To > r.Part.P.Count) return;
        var left = new List<int>(r.Part.T.Count);
        for (int t = 0; t + 2 < r.Part.T.Count; t += 3)
        {
            int a = r.Part.T[t], b = r.Part.T[t + 1], c = r.Part.T[t + 2];
            if (a >= lay.From && a < lay.To && b >= lay.From && b < lay.To && c >= lay.From && c < lay.To) continue;
            left.Add(a); left.Add(b); left.Add(c);
        }
        var tri = new Il2CppStructArray<int>(left.Count);
        CopyIn(left.ToArray(), tri, left.Count);
        r.Mesh.triangles = tri;
    }

    private Pelt MakePelt(OpenWound o, PeelStrip s, TornRim from, FleshOpen.LaidFlap lay, Vector3[] at, Vector3[] nn, float now)
    {
        while (pelts.Count >= MostPelts) DropPelt(0);
        var cloth = SkinCloth.Of(lay, at, nn, new System.Random((int)(from.Seed * 1000f) + o.Id));
        if (cloth == null) return null;
        Vector3 mid = cloth.Mid;
        var p = new Pelt { S = cloth, B = o.B, Body = o.Body, Id = o.Id, Born = now, DripAt = now, Root = new GameObject("CarlFlowPelt") };
        if (organRoot == null) { organRoot = new GameObject("CarlFlowOrgans"); UnityEngine.Object.DontDestroyOnLoad(organRoot); }
        p.Root.transform.SetParent(organRoot.transform, false);
        p.Root.transform.position = mid;
        p.Root.layer = from.Bone.gameObject.layer;
        var m = cloth.Build(mid);
        p.Mpi = new Il2CppStructArray<UnityEngine.Vector3>(m.P.Count); p.Mni = new Il2CppStructArray<UnityEngine.Vector3>(m.P.Count);
        m.Tips.Clear(); m.Tips.Add(default);
        var rim = p.R = new TornRim
        {
            JawPiece = true, Of = o.B, Body = o.Body, Id = o.Id, Bone = p.Root.transform, Bind = Matrix4x4.identity, At = default, Out = Vector3.up, Way = Vector3.up, Seed = from.Seed, Born = now, Skin = from.Skin, Soak = Math.Max(0.35f, from.Soak * 0.8f),
            Down = new Vector3(0f, -1f, 0f), DripAt = 9e9f, Char = from.Char, ShownChar = from.ShownChar, Dim = from.Dim
        };
        MakeRim(rim, m);
        RimLook(rim, 0f);
        pelts.Add(p);
        return p;
    }

    private void DropPelt(int i)
    {
        var p = pelts[i];
        pelts.RemoveAt(i);
        for (int k = skinGrips.Count - 1; k >= 0; k--) if (skinGrips[k].P == p) EndSkinGrip(k, Time.time);
        if (p.R != null) { rims.Remove(p.R); if (!p.R.Dropped) DropRim(p.R); }
        if (p.Root != null) UnityEngine.Object.Destroy(p.Root);
    }
    private void ClearSkin()
    {
        ClearBars();
        for (int i = skinGrips.Count - 1; i >= 0; i--) { if (skinGrips[i].Go != null) UnityEngine.Object.Destroy(skinGrips[i].Go); if (skinGrips[i].S != null) { skinGrips[i].S.Held = false; skinGrips[i].S.ByHand = false; } }
        skinGrips.Clear();
        TakeSkinBack();
        while (pelts.Count > 0) DropPelt(pelts.Count - 1);
        SkinOut = 0;
    }

    // ======================================================================== each frame
    private void UpdateSkin(float dt, float now)
    {
        if (looseSkinBroken) return;
        try
        {
            StepSkinGrips(dt, now);
            peltsAwake = 0;
            for (int i = pelts.Count - 1; i >= 0; i--)
            {
                var p = pelts[i];
                if (p.R.Dropped || p.Root == null || p.R.Mesh == null || !rims.Contains(p.R)) { DropPelt(i); continue; }
                StepPelt(p, dt, now);
            }
            int n = pelts.Count;
            foreach (var o in opens) if (o.Pulled && o.Rim != null && o.Into == null) foreach (var s in o.Peels) if (!s.Off && s.Way.Count > 1) n++;
            SkinOut = n;
        }
        catch (Exception e)
        {
            looseSkinBroken = true;
            Plugin.L.LogWarning($"Sanguine: loose skin can't be taken hold of any more: {e}");
            try { ClearSkin(); } catch { }
        }
    }

    private void StepPelt(Pelt p, float dt, float now)
    {
        if (dt <= 0f) return;
        // ---- whom it may lie on
        if (now >= p.LookAt || now < p.LookAt - 1f)
        {
            p.LookAt = now + (p.S.Asleep ? 0.35f : 0.15f);
            Vector3 mid = p.S.Mid;
            RagdollBody best = null; Transform bestT = null;
            float most = 0.55f;
            IntPtr own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                var parts = b.Parts;
                for (int i = 0; parts != null && i < parts.Count; i++)
                {
                    var z = parts[i];
                    if (z == null || z.WasCollected || z.Body == null) continue;
                    var t = z.Body.transform;
                    float d = ((Vector3)t.position - mid).magnitude;
                    if (d < most) { most = d; best = b; bestT = t; }
                }
            }
            if (best == null) { p.On = null; p.Skin = null; p.OnT = null; if (p.S.Asleep && p.OnHim) p.S.Wake(); p.OnHim = false; }
            else
            {
                Vector3 at = bestT.position, up = bestT.up;
                bool moved = p.On == null || p.OnT == null || p.OnT.Pointer != bestT.Pointer || (at - p.OnAt).sqrMagnitude > 3.6e-5f || Dot(up, p.OnUp) < 0.9994f || (mid - p.SkinMid).sqrMagnitude > 0.0064f;
                if (moved && p.Work == null)
                {
                    if (p.S.Asleep) p.S.Wake();
                    ReadBodySkin(best, now);
                    var pose = bodySkin != null ? PoseOf(best, GripOf(best), bestT.worldToLocalMatrix, out _) : null;
                    if (pose != null)
                    {
                        Vector3 c = bestT.InverseTransformPoint(mid);
                        float reach = Math.Clamp(p.S.Down[1] * p.S.N * 0.75f + p.S.Side[p.S.N] * p.S.C * 0.4f, 0.14f, 0.36f) + 0.06f;
                        p.WorkT = bestT; p.On = best; p.OnAt = at; p.OnUp = up; p.SkinMid = mid;
                        p.Work = Task.Run(() =>
                        {
                            var tris = pose();
                            if (tris.Count < 30) return null;
                            Vector3 lo = c - new Vector3(reach, reach, reach), hi = c + new Vector3(reach, reach, reach), a = new(9e9f, 9e9f, 9e9f), b = a * -1f;
                            foreach (var q in tris) { a = new Vector3(Math.Min(a.x, q.x), Math.Min(a.y, q.y), Math.Min(a.z, q.z)); b = new Vector3(Math.Max(b.x, q.x), Math.Max(b.y, q.y), Math.Max(b.z, q.z)); }
                            lo = new Vector3(Math.Max(lo.x, a.x - 0.03f), Math.Max(lo.y, a.y - 0.03f), Math.Max(lo.z, a.z - 0.03f)); hi = new Vector3(Math.Min(hi.x, b.x + 0.03f), Math.Min(hi.y, b.y + 0.03f), Math.Min(hi.z, b.z + 0.03f));
                            return hi.x - lo.x < 0.02f || hi.y - lo.y < 0.02f || hi.z - lo.z < 0.02f ? null : new SkinDistance(tris, lo, hi, 0.0095f);
                        });
                    }
                }
            }
        }
        if (p.Work != null && p.Work.IsCompleted) { if (!p.Work.IsFaulted) { p.Skin = p.Work.Result; p.OnT = p.WorkT; } p.Work = null; }
        if (p.S.Asleep) return;
        peltsAwake++;

        // ---- moved, in steps of 1/90 s
        const float H = 1f / 90f;
        p.Left = Math.Min(p.Left + dt, 3.2f * H);
        int steps = 0;
        bool body = p.Skin != null && p.OnT != null && !p.OnT.WasCollected;
        p.OnHim = body;
        float[] into = null, back = null;
        if (body) { into = new Pose3(p.OnT.worldToLocalMatrix).Rows(); back = new Pose3(p.OnT.localToWorldMatrix).Rows(); }
        int mask = SurfacesMask();
        bool Ray(Vector3 from, Vector3 dir, float len, out Vector3 at, out Vector3 nn)
        {
            if (Rays.Cast(from, dir, out RaycastHit hit, len, mask)) { at = hit.point; nn = hit.normal; return true; }
            at = nn = default;
            return false;
        }
        while (p.Left >= H && !p.S.Asleep)
        {
            p.Left -= H; steps++;
            p.S.Step(H, body ? p.Skin : null, into, back, Ray);
            // (it slaps down)
            if (p.S.Lies > 3 && !p.S.Fell)
            {
                p.S.Fell = true;
                if (p.S.Fastest > 0.012f && p.S.Hold == null) { GoreSound(GoreMix.Kind.Squish, p.S.Mid, Math.Clamp(p.S.Fastest * 25f, 0.25f, 0.8f), 0.8f + 0.2f * Rand()); HeadBlood(p.S.Mid + Vector3.up * 0.01f, Vector3.up, 1.2f, 5, now); }
            }
            else if (p.S.Lies == 0 && p.S.Fastest > 0.02f) p.S.Fell = false;
        }
        if (steps == 0) return;
        // ---- drawn
        Vector3 o = p.S.Mid;
        if (!IsFiniteV(o)) { p.R.Dropped = true; DropRim(p.R); return; }
        p.S.Pose(o);
        Vector3 lo2 = new(9e9f, 9e9f, 9e9f), hi2 = lo2 * -1f;
        foreach (var q in p.S.Mp) { lo2 = new Vector3(Math.Min(lo2.x, q.x), Math.Min(lo2.y, q.y), Math.Min(lo2.z, q.z)); hi2 = new Vector3(Math.Max(hi2.x, q.x), Math.Max(hi2.y, q.y), Math.Max(hi2.z, q.z)); }
        p.Root.transform.position = o;
        p.R.Go.transform.position = o;
        CopyIn(p.S.Mp, p.Mpi, p.S.Mp.Length); CopyIn(p.S.Mn, p.Mni, p.S.Mn.Length);
        p.R.Mesh.vertices = p.Mpi; p.R.Mesh.normals = p.Mni;
        p.R.Mesh.bounds = new Bounds((lo2 + hi2) * 0.5f, hi2 - lo2 + new Vector3(0.02f, 0.02f, 0.02f));
        // ---- it drips a while
        if (now >= p.DripAt && now - p.Born < 25f)
        {
            p.DripAt = now + (0.07f + 0.02f * (now - p.Born)) * (0.5f + Rand());
            var low = p.S.X[0];
            foreach (var q in p.S.X) if (q.y < low.y) low = q;
            if (FlyBudget()) Droplets.Launch(low, default, 0.0026f + 0.0014f * Rand(), BloodDroplets.Kind.Drip, 0.08f + 0.10f * Rand());
        }
    }
    // ======================================================================== in the hand
    private sealed class SkinGrip
    {
        public int By;                                       // 0 the grab or the physics gun, 1 and 2 a VR hand, 3 the surgeon's gripper
        public GameObject Go; public Rigidbody Rb; public SphereCollider Col;
        public Vector3 Off, Last, V;                         // from the ball to what is held
        public Pelt P; public OpenWound O; public PeelStrip S;
        public float Next, MadeFree, Over, SoundAt, Got; public Vector3 MadeAt; public bool Stuck;
    }
    private SkinGrip skinOffered;
    private readonly List<SkinGrip> skinGrips = new();

    internal static void OfferSkin(LabPlayer pl, int by, Vector3 palm)
    {
        if (self == null || self.looseSkinBroken || self.offered != null || pl == null) return;
        try { self.OfferSkinTo(pl, by, palm); }
        catch (Exception e) { self.looseSkinBroken = true; self.TakeSkinBack(); Plugin.L.LogWarning($"Sanguine: loose skin can't be taken hold of: {e}"); }
    }
    private void TakeSkinBack()
    {
        if (skinOffered == null) return;
        if (skinOffered.Go != null) UnityEngine.Object.Destroy(skinOffered.Go);
        skinOffered = null;
    }
    private void OfferSkinTo(LabPlayer pl, int by, Vector3 palm)
    {
        TakeSkinBack();
        if (player == null || player.WasCollected || pl.Pointer != player.Pointer) return;
        if (by == 0 && pl.grabbed != null) return;
        Vector3 from = palm, dir = default;
        float reach = 0f;
        if (by == 0)
        {
            var view = pl.View;
            if (view == null) return;
            from = view.transform.position; dir = view.transform.forward;
            reach = LabPlayer.GrabReach is > 0.5f and < 20f ? LabPlayer.GrabReach : 3f;
        }
        // (the nearest along the way he looks, within 2.4 cm of it; or to his hand)
        float best = by == 0 ? reach : 0.07f;
        Vector3 at = default;
        Pelt pelt = null; OpenWound wound = null; PeelStrip strip = null;
        bool Try(Vector3 q)
        {
            if (by != 0) { float d = (q - palm).magnitude; if (d >= best) return false; best = d; at = q; return true; }
            var to = q - from;
            float along = Dot(to, dir);
            if (along < 0.15f || along >= best || (to - dir * along).sqrMagnitude > 0.024f * 0.024f) return false;
            best = along; at = q;
            return true;
        }
        foreach (var p in pelts) foreach (var q in p.S.X) if (Try(q)) { pelt = p; wound = null; strip = null; }
        foreach (var o in opens)
        {
            if (!o.Pulled || o.Rim == null || o.Rim.Bone == null || o.Into != null || o.Made == null) continue;
            Pose3 to = default; bool posed = false;
            foreach (var s in o.Peels)
            {
                var lay = s.Laid.Now;
                if (s.Off || s.Held || lay == null || lay.Space != o.Rim.Bone.Pointer.ToInt64()) continue;
                if (!posed) { to = new Pose3(o.Rim.Bone.localToWorldMatrix); posed = true; }
                for (int i = 0; i < lay.X.Length; i++) if (i % lay.FR > 2 && Try(to.Point(lay.X[i]))) { pelt = null; wound = o; strip = s; }
            }
        }
        if (pelt == null && strip == null) return;
        // (in front of whatever the game would take there instead: his chest's collider is bigger than his chest)
        var ball = at;
        if (by == 0)
        {
            if (Rays.Cast(from, dir, out RaycastHit wall, best - 0.05f, SurfacesMask())) return;
            float d = best;
            if (Rays.Cast(from + dir * 0.12f, dir, out RaycastHit first, best, ~(1 << 2))) d = Math.Min(d, first.distance + 0.12f);
            ball = from + dir * Math.Max(d - 0.04f, 0.16f);
        }
        var go = new GameObject("CarlFlowSkinGrip");
        go.transform.position = ball;
        var col = new SphereCollider(go.AddComponent(Il2CppType.Of<SphereCollider>()).Pointer) { radius = by == 0 ? 0.03f : 0.05f };
        var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer) { mass = 0.7f, useGravity = false, interpolation = RigidbodyInterpolation.Interpolate };
        skinOffered = new SkinGrip { By = by, Go = go, Rb = rb, Col = col, Off = at - ball, Last = at, P = pelt, O = wound, S = strip };
    }

    internal static void TookSkin(LabPlayer pl, int by, Rigidbody got)
    {
        if (self == null || self.skinOffered == null) return;
        var g = self.skinOffered;
        try
        {
            if (got == null || got.Pointer != g.Rb.Pointer)
            {
                self.skinMissedSL++;
                if (Settings.DebugLog.Value && self.skinLogs++ < 60) Plugin.L.LogInfo($"Sanguine: the grab reached for loose skin but took {(got == null ? "nothing" : $"'{got.name}'")}");
                self.TakeSkinBack();
                return;
            }
            self.skinOffered = null;
            g.Col.enabled = false;
            g.Rb.inertiaTensor = new UnityEngine.Vector3(0.002f, 0.002f, 0.002f);
            self.BeginSkinGrip(g, Time.time);
        }
        catch (Exception e) { self.looseSkinBroken = true; self.TakeSkinBack(); Plugin.L.LogWarning($"Sanguine: loose skin can't be taken hold of: {e}"); }
    }
    private void BeginSkinGrip(SkinGrip g, float now)
    {
        g.Got = now; g.SoundAt = now + 0.2f;
        skinHeldSL++;
        skinGrips.Add(g);
        if (g.P != null) g.P.S.Take(g.Last);
        else
        {
            g.S.Held = true; g.S.ByHand = true; g.S.Jaws = g.S.JawNow = g.Last;
            g.MadeFree = g.S.Free; g.MadeAt = g.Last;
            PeelMark(g.O, g.S, now);
        }
        GoreSound(GoreMix.Kind.Squish, g.Last, 0.35f, 1.1f);
        if (Settings.DebugLog.Value && skinLogs++ < 60) Plugin.L.LogInfo($"Sanguine: {(g.P != null ? $"a piece of body {g.P.Id}'s skin" : $"body {g.O.Id}'s loose skin on his {g.O.Zone.name} ({g.S.Half * 200f:0} x {g.S.Free * 100f:0} cm)")} taken hold of with {(g.By == 0 ? "the grab" : g.By == 3 ? "the gripper" : "a VR hand")}");
    }
    private void EndSkinGrip(int i, float now)
    {
        var g = skinGrips[i];
        skinGrips.RemoveAt(i);
        if (g.Go != null) UnityEngine.Object.Destroy(g.Go);
        if (g.P != null) g.P.S.Drop();
        else if (g.S != null && g.S.Held)
        {
            g.S.Held = false; g.S.ByHand = false;
            var o = Into(g.O);
            if (o != null && !g.S.Off) { PeelMark(o, g.S, now); o.DueAt = Math.Min(o.DueAt, now); }
        }
    }
    private OpenWound Into(OpenWound o) { for (int k = 0; k < 6 && o != null && o.Into != null; k++) o = o.Into; return o != null && opens.Contains(o) ? o : null; }

    private void StepSkinGrips(float dt, float now)
    {
        for (int i = skinGrips.Count - 1; i >= 0; i--)
        {
            var g = skinGrips[i];
            Vector3 hand;
            if (g.By == 3)
            {
                if (JawsOut is not { } jaws) { EndSkinGrip(i, now); continue; }
                hand = jaws;
            }
            else
            {
                if (g.Go == null || !SkinStillHeld(g)) { EndSkinGrip(i, now); continue; }
                // (what it was off the ball at first comes to the ball: it was in front of him)
                g.Off *= MathF.Exp(-dt * 2.5f);
                hand = (Vector3)g.Go.transform.position + g.Off;
            }
            if (!IsFiniteV(hand)) { EndSkinGrip(i, now); continue; }
            if (dt > 0f) { var v = (hand - g.Last) / dt; if (v.magnitude < 30f) g.V += (v - g.V) * (1f - MathF.Exp(-dt / 0.05f)); }
            g.Last = hand;
            if (g.P != null) { if (!pelts.Contains(g.P)) { EndSkinGrip(i, now); continue; } g.P.S.Hold = hand; if (g.P.S.Asleep) g.P.S.Wake(); continue; }
            g.O = Into(g.O);
            if (g.O == null || g.S.Off || !g.S.Held || !g.O.Peels.Contains(g.S) || g.O.B == null || g.O.B.WasCollected || g.O.Zone.WasCollected) { g.S.Held = false; EndSkinGrip(i, now); continue; }
            if (g.O.Rim != null && g.O.Made != null) HandPull(g, hand, dt, now);
        }
    }
    private bool SkinStillHeld(SkinGrip g)
    {
        var pl = player;
        if (pl == null || pl.WasCollected) return false;
        Rigidbody held = null;
        if (g.By == 0) held = pl.grabbed;
        else { var hands = pl.VrHands; if (hands != null && g.By - 1 < hands.Length) held = hands[g.By - 1]?.Drag; }
        return held != null && held.Pointer == g.Rb.Pointer;
    }

    // his skin comes loose as it is pulled, on the way the hand goes over him (pulled straight off him: on as it went last)
    private void HandPull(SkinGrip g, Vector3 hand, float dt, float now)
    {
        var o = g.O; var s = g.S;
        Vector3 At(Vector3 rest) => HumanoidTissue.FromRest60(o.Zone, rest);
        Vector3 front = At(s.Way[^1]), d = hand - front;
        if (!IsFiniteV(front)) return;
        float dist = d.magnitude, budget = 0.75f * dt;
        g.Stuck = false;
        bool came = false;
        for (int k = 0; k < 12 && budget > 1e-5f && dist > s.Free + 0.002f; k++)
        {
            Where(o, s.Way[^1], o.MadeTh, o.MadeY, o.MadeRc, out float u, out float v);
            const float E = 0.012f;
            Vector3 eu = (At(PlaceOf(o, u + E, v)) - At(PlaceOf(o, u - E, v))) / (2f * E), ev = (At(PlaceOf(o, u, v + E)) - At(PlaceOf(o, u, v - E))) / (2f * E);
            float x = Dot(d, eu) / Math.Max(eu.sqrMagnitude, 0.2f), y = Dot(d, ev) / Math.Max(ev.sqrMagnitude, 0.2f), l = MathF.Sqrt(x * x + y * y);
            // (the way it went last)
            int j = s.Way.Count - 1;
            float px = 0f, py = 0f;
            while (j > 0 && px * px + py * py < 0.0002f) { j--; Where(o, s.Way[j], o.MadeTh, o.MadeY, o.MadeRc, out float ju, out float jv); px = u - ju; py = v - jv; }
            float pl = MathF.Sqrt(px * px + py * py);
            if (pl < 1e-5f) { g.Stuck = true; break; }
            px /= pl; py /= pl;
            if (l > 0.25f * dist && (x * px + y * py) / l > -0.2f) { float a = 1f - MathF.Exp(-0.006f / Math.Max(0.013f, s.Half * 0.6f)); px += (x / l - px) * a; py += (y / l - py) * a; pl = MathF.Sqrt(px * px + py * py); px /= pl; py /= pl; }
            float step = Math.Min(Math.Min(budget, 0.006f), Math.Max(dist - s.Free, 0.001f));
            u += px * step; v += py * step;
            var rest = PlaceOf(o, u, v);
            if (s.Free + step > PeelMost || o.Made.Theirs2(u, v) > 0.45f || !IsFiniteV(rest) || BaredBy(o, s, rest)) { g.Stuck = true; break; }
            if (s.Way.Count < 3 || (s.Way[^1] - s.Way[^2]).magnitude > 0.007f) s.Way.Add(rest); else s.Way[^1] = rest;
            s.Free += step; budget -= step; came = true;
            var to = At(rest);
            s.Dir = Unit(to - front + s.Dir * 0.01f);
            front = to; d = hand - front; dist = d.magnitude;
        }
        g.Over = dist - s.Free;
        // ---- off with it: nothing more would come, or a jerk
        float tearAt = 0.045f + 0.35f * s.Half;
        bool jerk = s.Free > 0.03f && g.Over > 0.035f && Dot(g.V, d) / Math.Max(dist, 0.01f) > 2.0f;
        if ((g.Stuck && g.Over > tearAt) || g.Over > 0.24f || jerk)
        {
            var p = TearSkin(o, s, hand, g.By == 3 ? "the gripper" : "the player", now);
            g.S = null; g.O = null; g.P = p;
            if (p != null) { p.S.Take(p.S.End); p.S.Hold = hand; }
            else { int i = skinGrips.IndexOf(g); if (i >= 0) EndSkinGrip(i, now); }
            return;
        }
        s.JawNow = front + d * Math.Min(1f, (s.Free + 0.012f) / Math.Max(dist, 0.01f));
        if (came)
        {
            pulledLongest = Math.Max(pulledLongest, s.Free);
            if (now >= g.SoundAt) { g.SoundAt = now + 0.4f + 0.3f * Rand(); GoreSound(GoreMix.Kind.Pull, front, 0.45f, 0.95f + 0.2f * Rand()); HeadBlood(front, Unit(d + Vector3.up * 0.1f), 0.7f, 3, now); NoteBleeding(front); }
        }
        if (now < g.Next || (s.Free - g.MadeFree < 0.005f && (s.JawNow - g.MadeAt).magnitude < 0.03f)) return;
        g.Next = now + 0.10f; g.MadeFree = s.Free; g.MadeAt = s.JawNow;
        PeelMark(o, s, now);
    }

    // the wound made anew, with that strip as it is now
    private void PeelMark(OpenWound o, PeelStrip s, float now)
    {
        if (s.Held) s.Jaws = s.JawNow;
        o.Places.Clear(); o.Places.Add((s.Way[^1], 20f));
        o.Cc = 40f; o.Total = 4f; o.Score = 2f; o.Hits++; o.LastAt = now; o.Hold = true; o.Looks = 0;
        o.DueAt = Math.Min(o.DueAt, Math.Max(now, o.MadeAt + 0.07f));
    }

    private string SkinStatus()
    {
        string s = looseSkinBroken ? "loose skin: FAILED" : $"loose skin: torn off {peltsMadeSL} (by hand {peltsByHandSL}), pieces of it {pelts.Count} (moving {peltsAwake}), taken hold of {skinHeldSL} (missed {skinMissedSL}), in hand {skinGrips.Count}, to be had {SkinOut}; bars slipped off faces {barsSlidSL}";
        peltsMadeSL = peltsByHandSL = skinHeldSL = skinMissedSL = barsSlidSL = 0;
        return s;
    }
}
