using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (161) The operating theatre (owner: "you can strap him to the operating table to do surgery or stuff to him, maybe with a button or two that controls a
/// robotic arm to kill or hurt him in some way"). Its STRAPS box: green = the CARL nearest the table is laid on it on his back, arms out on the boards, and
/// strapped down (carried there joint by joint, then each part held where it lies; he can struggle); red = let go. Its SURGEON box: each green press is an
/// operation, one after another: his knee drilled, his belly opened and something taken out, a leg off, an arm off, the other leg, an injection, his chest opened and
/// his heart taken out, his head drilled, his head off. Red = it stops and goes back. The robot's arm is two links on a turret (the same lengths and sums as PoseArm in the
/// editor's MorgueRooms.cs), with a saw, a drill and a needle round its hub; an operation is an iterator run a step a frame.
/// Cuts are the game's own blade with cut ends of ours (as the table saw's), openings our gashes, the drill a stab of the game's shown as our bullet hole.
/// </summary>
internal sealed partial class FlowCore
{
    // ======================================================================== strapped down
    private sealed class Strapped
    {
        public string Name; public HitZone Z; public Rigidbody Rb, Anchor; public GameObject Go; public ConfigurableJoint J;
        public Vector3 To; public int Strap; public float Far; public bool Off;
    }
    private RagdollBody tbMan;
    private int tbId;
    private float tbAt, tbTop, tbJerkAt;
    private bool tbDown, tbWasDead;
    private Vector3 tbMid, tbX, tbHandL, tbHandR;
    private readonly List<Strapped> tbHeld = new();
    private readonly GameObject[] tbStraps = new GameObject[TbStraps];
    private readonly bool[] tbShown = new bool[TbStraps];
    private const int TbStraps = 8;                            // (0 brow, 1 chest, 2 hips, 3 thighs, 4 shins, 5 / 6 wrists; 166: 7 ankles)
    // (166: owner, "his legs dont get strapped down": they were held, but those straps were made lower than his legs are, so they lay inside them. How wide (half) and
    // how high each is made, as in MorgueRooms.cs; fitted to him as it closes)
    private static readonly float[] TbHalf = { 0.17f, 0.265f, 0.255f, 0.24f, 0.22f, 0.095f, 0.095f, 0.20f }, TbHigh = { 0.16f, 0.27f, 0.24f, 0.20f, 0.16f, 0.115f, 0.115f, 0.18f };
    private readonly Vector3[] tbStrapAt = new Vector3[TbStraps];
    private string tbFitSay = "";
    private int tbStrappedAll, tbGaveSL;
    private const float TbLift = 0.7f, TbOver = 1.9f, TbLay = 2.8f;      // (s: raised, over the table, laid down)

    private string SetupTable()
    {
        var h = HpAt("Table head"); var f = HpAt("Table feet"); var l = HpAt("Table hand L"); var r = HpAt("Table hand R");
        if (h == null || f == null || l == null || r == null) { tbTop = 0f; return "operating table MISSING"; }
        Vector3 a = h.position, b = f.position;
        tbMid = (a + b) * 0.5f; tbX = Unit(a - b); tbTop = tbMid.y; tbHandL = l.position; tbHandR = r.position;
        int n = 0;
        for (int i = 0; i < TbStraps; i++) { var s = HpAt($"Strap {i}"); tbStraps[i] = s?.gameObject; tbShown[i] = false; if (s != null) { n++; s.localScale = Vector3.one; tbStrapAt[i] = s.position; s.gameObject.SetActive(false); } }
        return $"operating table found ({n} straps)";
    }
    private void DropTable() { LetGoTable(null, 0f); for (int i = 0; i < TbStraps; i++) { tbStraps[i] = null; tbTautMr[i] = null; tbTautMf[i] = null; } tbTop = 0f; }

    private string StrapsButton(bool on, float now)
    {
        if (tbTop == 0f) return "";
        if (!on)
        {
            if (tbMan == null) return "Nobody is strapped down";
            LetGoTable("the screen", now);
            return "The straps come off";
        }
        if (tbMan != null) return "He is strapped down already";
        var b = NearestTo(new Vector3(tbMid.x, tbTop - 0.3f, tbMid.z), 3.2f, 1.6f);
        if (b == null) return "Bring a CARL to the table first";
        string how = StrapDown(b, now);
        HpSay($"body {b.Id} laid on the operating table: {how}");
        return tbMan != null ? "Strapped to the table" : "He can't be strapped down";
    }

    // ---------------------------------------------------------------- laid down
    // (162: owner, "strapping him down doesn't fully work, and it usually rips his limbs off". Every part was pulled to its place by a spring of its own, up to
    // 900 N on a 2 kg forearm, his arms out past what a shoulder turns; the game's sums took that for being torn apart. Now nothing pulls at him: he is
    // carried there as one jointed thing, each part turned at its joint to how it lies (all of him kinematic meanwhile), let go of exactly where his
    // joints have him, and only then held there, gently)
    private sealed class Hoist
    {
        public HitZone Z; public Rigidbody Rb; public string Name; public bool Piece;
        public int Up = -1; public Vector3 A, UpA;            // its joint: in its own turned space, and in that of the part it hangs on (m)
        public Quaternion RFrom, RTo, R; public Vector3 P, PTo, Com;
    }
    private readonly List<Hoist> tbHoist = new();
    private Vector3 tbRootFrom;
    private float tbFreedAt = -99f;
    private IntPtr tbFreed;

    // which part hangs on which, from his pelvis (or his chest, where that is all there is) outwards
    private int BuildHoist(RagdollBody b)
    {
        tbHoist.Clear();
        var all = new List<(HitZone Z, Rigidbody Rb, bool Piece, Joint J)>();
        var ix = new Dictionary<IntPtr, int>();
        void Add(HitZone z, Rigidbody rb, bool piece, Joint j)
        {
            if (rb == null || !rb.detectCollisions || !ix.TryAdd(rb.transform.Pointer, all.Count)) return;
            all.Add((z, rb, piece, j));
        }
        var parts = b.Parts;
        for (int i = 0; parts != null && i < parts.Count; i++)
        {
            var z = parts[i];
            if (z == null) continue;
            Add(z, z.Body, false, z.Joint);
            int k = 0;
            for (var q = z.Piece; q != null && k < 12; q = q.Next, k++) Add(z, q.Body, true, q.Joint);
        }
        var links = new List<(int A, int B, Vector3 Pa, Vector3 Pb)>();
        for (int i = 0; i < all.Count; i++)
        {
            var j = all[i].J;
            try
            {
                var c = j != null && !j.WasCollected ? j.connectedBody : null;
                if (c == null || !ix.TryGetValue(c.transform.Pointer, out int k) || k == i) continue;
                var cj = new ConfigurableJoint(j.Pointer);
                if (jointsLetGo.Count > 0 && jointsLetGo.Contains(j.Pointer) && IsLetGo(cj)) continue;
                Vector3 pa = all[i].Rb.transform.TransformPoint(j.anchor), pb = c.transform.TransformPoint(j.connectedAnchor);
                if ((pa - pb).sqrMagnitude > 0.13f * 0.13f) continue;
                links.Add((i, k, pa, pb));
            }
            catch { }
        }
        // the root: whichever of pelvis and chest has more hanging on it
        int best = -1, most = 0;
        var up = new int[all.Count]; var order = new List<int>();
        List<int> Walk(int root)
        {
            Array.Fill(up, -2);
            var o = new List<int> { root };
            up[root] = -1;
            for (int n = 0; n < o.Count; n++)
                foreach (var l in links)
                {
                    int other = l.A == o[n] ? l.B : l.B == o[n] ? l.A : -1;
                    if (other < 0 || up[other] != -2) continue;
                    up[other] = o[n];
                    o.Add(other);
                }
            return o;
        }
        for (int i = 0; i < all.Count; i++)
        {
            string n = all[i].Z.name ?? "";
            if (all[i].Piece || (n != "Pelvis" && n != "Chest")) continue;
            int c = Walk(i).Count + (n == "Pelvis" ? 1 : 0);
            if (c > most) { most = c; best = i; }
        }
        if (best < 0) return 0;
        order = Walk(best);
        var at = new int[all.Count];
        for (int n = 0; n < order.Count; n++)
        {
            int i = order[n];
            at[i] = n;
            var (z, rb, piece, _) = all[i];
            Vector3 p = rb.transform.position; var r = rb.transform.rotation; var back = Quaternion.Inverse(r);
            var h = new Hoist { Z = z, Rb = rb, Name = z.name ?? "", Piece = piece, P = p, R = r, RFrom = r, Com = (Vector3)(back * ((Vector3)rb.worldCenterOfMass - p)) };
            if (n > 0)
            {
                int u = up[i];
                h.Up = at[u];
                foreach (var l in links)
                {
                    bool mine = l.A == i && l.B == u;
                    if (!mine && !(l.B == i && l.A == u)) continue;
                    var par = all[u].Rb.transform;
                    h.A = (Vector3)(back * ((mine ? l.Pa : l.Pb) - p));
                    h.UpA = (Vector3)(Quaternion.Inverse(par.rotation) * ((mine ? l.Pb : l.Pa) - (Vector3)par.position));
                    break;
                }
            }
            tbHoist.Add(h);
        }
        return tbHoist.Count;
    }

    // how each of them lies: on his back, arms out along the boards, legs straight; turned at his own joints
    private void PlanHoist(RagdollBody b, float front)
    {
        var up = Vector3.up;
        var lie = Quaternion.LookRotation(up * front, tbX);
        var side = Unit(Cross(tbX, up)) * front;              // (his right)
        bool lIsRight = Dot(tbHandL - tbMid, side) > 0f;
        // along a limb: d is the way it runs, away from his trunk (a part's own y runs up it)
        Quaternion Along(Vector3 d) { d = Unit(d); return Quaternion.LookRotation(Unit(up * front - d * Dot(up * front, d)), d * -1f); }
        var turned = new Dictionary<IntPtr, Quaternion>();
        for (int i = 0; i < tbHoist.Count; i++)
        {
            var h = tbHoist[i];
            var at = i == 0 ? default : tbHoist[h.Up].PTo + (Vector3)(tbHoist[h.Up].RTo * h.UpA);      // (its joint, where that ends up)
            float sgn = h.Name.StartsWith("Left") ? -1f : 1f;
            if (!turned.TryGetValue(h.Z.Pointer, out var rot))
            {
                string n = h.Name;
                rot = lie;
                if (i > 0 && (n.EndsWith("thigh") || n.EndsWith("shin")))
                {
                    bool th = n.EndsWith("thigh");
                    float L = th ? 0.41f : 0.39f, y = tbTop + (th ? 0.100f : 0.080f);
                    rot = Along(tbX * -1f + up * Math.Clamp((y - at.y) / L, -0.25f, 0.25f));
                }
                else if (i > 0 && (n.EndsWith("upper arm") || n.EndsWith("forearm") || n.EndsWith("hand")))
                {
                    var board = (sgn > 0f) == lIsRight ? tbHandL : tbHandR;
                    // (from his shoulder out to the board, as far as a shoulder turns: 84 degrees off his side)
                    Vector3 sh = at;
                    for (int u = i; u > 0; u = tbHoist[u].Up) if (tbHoist[u].Name.EndsWith("upper arm")) sh = tbHoist[tbHoist[u].Up].PTo + (Vector3)(tbHoist[tbHoist[u].Up].RTo * tbHoist[u].UpA);
                    var d = board - sh; d.y = 0f;
                    var outw = side * sgn;
                    float a = Math.Clamp(MathF.Atan2(Dot(d, tbX), Math.Max(Dot(d, outw), 0.05f)), -0.6f, -0.10f);
                    d = outw * MathF.Cos(a) + tbX * MathF.Sin(a);
                    bool ua = n.EndsWith("upper arm");
                    float y = tbTop + (ua ? 0.085f : 0.070f);
                    rot = Along(d + up * (n.EndsWith("hand") ? 0f : Math.Clamp((y - at.y) / 0.28f, -0.3f, 0.3f)));
                }
                turned[h.Z.Pointer] = rot;
            }
            h.RTo = rot;
            if (i == 0) h.PTo = tbMid + tbX * (h.Name == "Chest" ? 0.35f : 0.07f) + up * (h.Name == "Chest" ? 0.135f : 0.125f) - (Vector3)(rot * h.Com);
            else h.PTo = at - (Vector3)(rot * h.A);
        }
        tbRootFrom = tbHoist[0].P;
    }

    private string StrapDown(RagdollBody b, float now)
    {
        LetGoTable(null, now);
        float front = 1f;
        try { HeadFrame(b, b.Head, out _, out _, out _, out var hf); if (Dot(hf, (Vector3)b.Head.transform.forward) < 0f) front = -1f; } catch { }
        int n = 0;
        try { n = BuildHoist(b); if (n > 1) PlanHoist(b, front); }
        catch (Exception e) { tbHoist.Clear(); return $"his joints couldn't be read ({e.Message})"; }
        if (n < 2) { tbHoist.Clear(); return $"only {n} parts of him hang together"; }
        // (over the lamps, trolleys and the table's own arm boards: nothing touches him on his way)
        tbFree.Clear();
        foreach (var (_, _, sh, piece) in PartsOwn(b)) if (!piece) try { sh.excludeLayers = ~0; tbFree.Add(sh); } catch { }
        foreach (var h in tbHoist) try { h.Rb.linearVelocity = UnityEngine.Vector3.zero; h.Rb.angularVelocity = UnityEngine.Vector3.zero; h.Rb.isKinematic = true; } catch { }
        tbMan = b; tbId = b.Id; tbAt = now; tbDown = false; tbStrappedAll++;
        try { tbWasDead = b.Dead; } catch { tbWasDead = false; }
        HazSound(HazardSound.Servo, tbMid, 0.3f, 12f, 0.8f);
        int pieces = 0;
        foreach (var h in tbHoist) if (h.Piece) pieces++;
        return $"{n} parts of him carried there joint by joint from his {tbHoist[0].Name}{(pieces > 0 ? $" ({pieces} of them broken-off pieces)" : "")}, face {(front > 0f ? "along" : "against")} his head's own z";
    }

    // raised straight up, over the table, laid down on it: all of him at once
    private bool MoveHoist(float t)
    {
        static float Ease(float k) => k * k * (3f - 2f * k);
        float hi = 0.62f;
        float k0 = Ease(Math.Clamp(t / TbLift, 0f, 1f)), k1 = Ease(Math.Clamp((t - TbLift * 0.7f) / (TbOver - TbLift * 0.7f), 0f, 1f)), k2 = Ease(Math.Clamp((t - TbOver) / (TbLay - TbOver), 0f, 1f));
        for (int i = 0; i < tbHoist.Count; i++)
        {
            var h = tbHoist[i];
            h.R = Quaternion.Slerp(h.RFrom, h.RTo, k1);
            if (i == 0)
            {
                float y0 = Math.Max(tbRootFrom.y, h.PTo.y + hi), y = tbRootFrom.y + (y0 - tbRootFrom.y) * k0;
                y += (h.PTo.y - y) * k2;
                h.P = new Vector3(tbRootFrom.x + (h.PTo.x - tbRootFrom.x) * k1, y, tbRootFrom.z + (h.PTo.z - tbRootFrom.z) * k1);
            }
            else { var u = tbHoist[h.Up]; h.P = u.P + (Vector3)(u.R * h.UpA) - (Vector3)(h.R * h.A); }
            if (h.Rb == null || h.Rb.WasCollected) { if (i == 0) return false; continue; }
            h.Rb.MovePosition(h.P);
            h.Rb.MoveRotation(h.R);
        }
        return true;
    }

    // there: let go of where his joints have him, then held
    private void LayDown(float now)
    {
        foreach (var h in tbHoist)
        {
            if (h.Rb == null || h.Rb.WasCollected) continue;
            try { h.Rb.isKinematic = false; h.Rb.linearVelocity = UnityEngine.Vector3.zero; h.Rb.angularVelocity = UnityEngine.Vector3.zero; } catch { }
        }
        TouchAgain();
        int held = 0;
        foreach (var h in tbHoist)
        {
            if (h.Piece || h.Rb == null || h.Rb.WasCollected || !h.Rb.detectCollisions) continue;
            string n = h.Name;
            int strap = n == "Head" ? 0 : n == "Chest" ? 1 : n == "Pelvis" ? 2 : n.EndsWith("thigh") ? 3 : n.EndsWith("shin") ? 4 : n.EndsWith("forearm") ? h.PTo.z < tbMid.z ? 5 : 6 : n.EndsWith("upper arm") ? -1 : n.EndsWith("foot") ? 7 : -2;
            if (strap == -2) continue;
            try { tbHeld.Add(Strap(h, strap)); held++; }
            catch (Exception e) { HpSay($"body {tbId}'s {n} couldn't be strapped: {e.Message}"); }
        }
        tbHoist.Clear();
        tbDown = true;
        HpSay($"body {tbId} lies on the operating table: {held} parts of him held");
    }
    private void DropHoist()
    {
        foreach (var h in tbHoist) try { if (h.Rb != null && !h.Rb.WasCollected) { h.Rb.isKinematic = false; h.Rb.WakeUp(); } } catch { }
        tbHoist.Clear();
    }

    private Strapped Strap(Hoist h, int strap)
    {
        var rb = h.Rb;
        var go = new GameObject("Sanguine strap") { layer = 2 };
        go.transform.SetParent(hpHold, false);
        Vector3 c = rb.worldCenterOfMass;
        go.transform.SetPositionAndRotation(c, rb.rotation);
        var an = Kinematic(go.transform);
        var j = new ConfigurableJoint(rb.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
        j.autoConfigureConnectedAnchor = false;
        j.anchor = rb.transform.InverseTransformPoint(c);
        j.connectedBody = an;
        j.connectedAnchor = UnityEngine.Vector3.zero;
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Free;
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
        j.enableCollision = false;
        float m = Math.Clamp(rb.mass, 0.5f, 30f);
        // (soft, and never harder than his own joints bear: the trunk firmly, his limbs by no more than a strap would. 168: his arms were held by 130 - 160 N and, awake, he
        // drew them out of their straps on nearly every table (the log: "Left forearm torn out", 62 - 66 cm off): he lies as his joints have him now, so they can be held firmly)
        float most = strap == 1 || strap == 2 ? 900f : strap == 3 ? 620f : strap == 4 ? 420f : strap == 7 ? 260f : strap == 0 ? 260f : 420f;
        var d = new JointDrive { positionSpring = m * 700f, positionDamper = m * 45f, maximumForce = most };
        j.xDrive = d; j.yDrive = d; j.zDrive = d;
        j.rotationDriveMode = RotationDriveMode.Slerp;
        // (166: his legs kept straight as well: awake, he drew his knees up through the straps)
        float turn = strap == 3 || strap == 4 ? 30f : 12f;
        j.slerpDrive = new JointDrive { positionSpring = m * turn, positionDamper = m * turn / 15f, maximumForce = m * turn };
        rb.WakeUp();
        return new Strapped { Name = h.Name, Z = h.Z, Rb = rb, Anchor = an, Go = go, J = j, To = c, Strap = strap };
    }
    // laid over him as he lies: along the table to the middle of what it holds, and as high as he is under it
    private void FitStrap(int i)
    {
        try
        {
            var t = tbStraps[i].transform;
            Vector3 at = tbStrapAt[i];
            if (i == 3 || i == 4 || i == 7 || i == 0)
            {
                float x = 0f; int n = 0;
                foreach (var s in tbHeld) if (!s.Off && s.Strap == (i == 7 ? 4 : i)) { x += Dot(s.To - tbMid, tbX) - (i == 7 ? 0.150f : i == 4 ? 0.02f : i == 0 ? -0.045f : 0f); n++; }
                if (n > 0) at += tbX * (x / n - Dot(at - tbMid, tbX));
            }
            t.position = at;
            if (i == 5 || i == 6) return;                       // (along his forearm: they lie right)
            var side = Unit(Cross(tbX, SgUp));
            if ((i == 3 || i == 4 || i == 7) && TautStrap(i, at, side)) return;
            float most = 0f, top = 0f;
            for (float s = -0.86f; s <= 0.861f; s += 0.086f)
                for (int k = -1; k <= 1; k += 2)
                {
                    var p = at + side * (s * TbHalf[i]) + tbX * (k * 0.02f);
                    if (!HisTop(p.x, p.z, out _, out _, out _, out float y, out _, i == 3 || i == 4 || i == 7)) continue;
                    float arch = MathF.Pow(1f - s * s, 0.3f) * TbHigh[i] - 0.04f;
                    if (arch < 0.02f) continue;
                    most = Math.Max(most, (y + 0.004f - tbTop) / arch);
                    top = Math.Max(top, y - tbTop);
                }
            float k1 = most > 0f ? Math.Clamp(most, 0.75f, 2.4f) : 1f;
            t.localScale = new Vector3(1f, k1, 1f);
            HpSay($"the strap over his {(i == 0 ? "brow" : i == 1 ? "chest" : i == 2 ? "hips" : i == 3 ? "thighs" : i == 4 ? "shins" : "ankles")}: he is {top * 100f:0} cm high under it, made {k1 * 100f:0}% as high as it was");
        }
        catch (Exception e) { HpSay($"a strap couldn't be fitted: {e.Message}"); }
    }

    // (170) pulled tight over his legs as they lie (StrapBand.cs), and again when they have moved
    private readonly Vector3[] tbTautAt = new Vector3[TbStraps];
    private int tbTautSL, tbTautNext;
    private float tbTautLook;
    private Vector3 LegsAt(int i)
    {
        var m = new Vector3(0f, 0f, 0f); int n = 0;
        foreach (var s in tbHeld) if (!s.Off && s.Strap == (i == 7 ? 4 : i) && s.Rb != null && !s.Rb.WasCollected) { m += (Vector3)s.Rb.worldCenterOfMass; n++; }
        return n > 0 ? m * (1f / n) + new Vector3(0f, 0.5f * n, 0f) : m;      // (one of them gone counts as moved)
    }
    private bool TautStrap(int i, Vector3 at, Vector3 side)
    {
        const float half = 0.024f;
        var prof = new List<(float S, float Y)>();
        float reach = TbHalf[i] + 0.05f, top = 0f;
        for (float s = -reach; s <= reach + 1e-4f; s += 0.017f)
        {
            float y = 0f;
            for (int k = -1; k <= 1; k += 2)
            {
                var p = at + side * s + tbX * (k * half);
                if (HisTop(p.x, p.z, out _, out _, out _, out float h, out _, true)) y = Math.Max(y, h - tbTop);
            }
            if (y > 0.012f) { prof.Add((s, y)); top = Math.Max(top, y); }
        }
        tbTautAt[i] = LegsAt(i);
        var b = StrapBand.Make(prof, half, new Vector3(at.x, tbTop, at.z), side, tbX, SgUp, 0.005f, 0.005f);
        if (b == null) return false;
        var t = tbStraps[i].transform;
        var old = HpRend(t);                                  // (its stiff arch, not drawn any more; what it is made of)
        if (old == null) return false;
        t.localScale = Vector3.one;
        if (tbTautMr[i] == null || tbTautMr[i].WasCollected)
        {
            var go = new GameObject("CarlFlow strap") { layer = tbStraps[i].layer };
            go.transform.SetParent(t, false);
            tbTautMf[i] = new MeshFilter(go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            tbTautMr[i] = new MeshRenderer(go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            tbTautMr[i].sharedMaterials = old.sharedMaterials;
            tbTautMr[i].lightProbeUsage = old.lightProbeUsage;
        }
        int n = b.P.Count;
        var v = new Il2CppStructArray<UnityEngine.Vector3>(n); var nor = new Il2CppStructArray<UnityEngine.Vector3>(n); var uv = new Il2CppStructArray<UnityEngine.Vector2>(n);
        var vs = new Vector3[n]; var ns = new Vector3[n];
        for (int k = 0; k < n; k++) { vs[k] = t.InverseTransformPoint(b.P[k]); ns[k] = t.InverseTransformDirection(b.N[k]); }
        CopyIn(vs, v, n); CopyIn(ns, nor, n); CopyIn(b.Uv.ToArray(), uv, n);
        if (tbTaut[i] == null || tbTaut[i].WasCollected) tbTaut[i] = new Mesh { name = "CarlFlowStrap", hideFlags = HideFlags.HideAndDontSave };
        var m = tbTaut[i];
        m.Clear();
        m.vertices = v; m.normals = nor; m.uv = uv; m.uv2 = uv;
        bool two = old.sharedMaterials.Length > 1;
        m.subMeshCount = two ? 2 : 1;
        if (!two) b.Band.AddRange(b.Buckle);
        m.SetTriangles((Il2CppStructArray<int>)b.Band.ToArray(), 0);
        if (two) m.SetTriangles((Il2CppStructArray<int>)b.Buckle.ToArray(), 1);
        m.RecalculateBounds();
        tbTautMf[i].sharedMesh = m;
        old.enabled = false;
        if (!tbShown[i] || tbTautSL == 0) HpSay($"the strap over his {(i == 3 ? "thighs" : i == 4 ? "shins" : "ankles")} pulled tight: {b.Wide * 100f:0} cm wide, {b.High * 100f:0} cm high (he is {top * 100f:0} cm high under it)");
        tbTautSL++;
        return true;
    }
    private readonly Mesh[] tbTaut = new Mesh[TbStraps];
    private readonly MeshFilter[] tbTautMf = new MeshFilter[TbStraps];
    private readonly MeshRenderer[] tbTautMr = new MeshRenderer[TbStraps];
    // (one strap looked at every 0.4 s: laying one asks for his skin some 70 times)
    private void RetightenStraps(float now)
    {
        if (now < tbTautLook && now > tbTautLook - 1f) return;
        tbTautLook = now + 0.4f;
        int i = new[] { 3, 4, 7 }[tbTautNext++ % 3];
        if (tbStraps[i] == null || !tbShown[i] || (LegsAt(i) - tbTautAt[i]).magnitude < 0.010f) return;
        FitStrap(i);
    }

    // (166) blood wells up in what the surgeon cut: a fresh cut showed its pale skin and fat, brighter than he is
    private void BloodyCuts(float dt)
    {
        foreach (var o in opens)
        {
            if (o.Rim == null || !o.Gash || o.Id != tbId || o.Body != tbMan.Pointer || o.Why == null || !o.Why.StartsWith("the surgeon")) continue;
            // (169: a scalpel's: less over all of it, or its fat is all red; blood stands at the bottom of it instead)
            bool sawn = Sawn(o) || o.Kind == 2;
            if (!sawn) { o.Rim.Blood = Math.Max(o.Rim.Blood, 0.055f); o.Rim.BloodAt = Time.time; }
            float to = sawn ? 2.4f : 1.1f, was = o.Rim.PitSoak;
            if (was >= to) continue;
            o.Rim.PitSoak = Math.Min(to, was + dt * 2.2f);
            if ((int)(was * 12f) != (int)(o.Rim.PitSoak * 12f)) o.Rim.Redo = true;
        }
    }
    private void Unstrap(Strapped s)
    {
        s.Off = true;
        try { if (s.J != null && !s.J.WasCollected) Object.Destroy(s.J); } catch { }
        try { if (s.Go != null && !s.Go.WasCollected) Object.Destroy(s.Go); } catch { }
        try { if (s.Rb != null && !s.Rb.WasCollected) s.Rb.WakeUp(); } catch { }
    }

    private readonly List<Collider> tbFree = new();
    private void TouchAgain() { foreach (var c in tbFree) try { if (c != null && !c.WasCollected) c.excludeLayers = 0; } catch { } tbFree.Clear(); }

    private void LetGoTable(string why, float now)
    {
        if (clGrip != null && tbMan != null && clGrip.B != null && !clGrip.B.WasCollected && clGrip.B.Pointer == tbMan.Pointer && !clGrip.Off) ClawLetGo(false, "his straps came off", now);
        DropHoist();
        TouchAgain();
        if (tbMan != null) { tbFreed = tbMan.Pointer; tbFreedAt = now; }
        foreach (var s in tbHeld) if (!s.Off) Unstrap(s);
        tbHeld.Clear();
        for (int i = 0; i < TbStraps; i++) if (tbShown[i]) { tbShown[i] = false; try { tbStraps[i]?.SetActive(false); } catch { } }
        if (tbMan != null && why != null) HpSay($"body {tbId} off the operating table after {now - tbAt:0} s: {why}");
        tbMan = null;
    }

    private Strapped Held(string name) { foreach (var s in tbHeld) if (!s.Off && s.Name == name) return s; return null; }
    private bool OnTable => tbMan != null && tbDown;
    private bool Strapped162(IntPtr body, float now) => tbMan != null && !tbMan.WasCollected && tbMan.Pointer == body || (now - tbFreedAt < 1.5f && now >= tbFreedAt && tbFreed == body);

    private void StepTable(float dt, float now)
    {
        if (tbMan == null) return;
        bool gone = tbMan.WasCollected;
        if (!gone) try { gone = tbMan.Id != tbId || tbMan.Pelvis == null && tbMan.Chest == null; } catch { gone = true; }
        if (!gone) { gone = true; foreach (var b in bodies) if (b != null && b.Pointer == tbMan.Pointer) { gone = false; break; } }
        if (gone) { LetGoTable("he is gone", now); return; }
        float t = now - tbAt;
        if (tbHoist.Count > 0)
        {
            if (!MoveHoist(t)) { LetGoTable("he came apart on the way", now); return; }
            // (a moment longer: his bodies are where they were last sent only after the next step of the physics)
            if (t >= TbLay + 0.08f) LayDown(now);
            return;
        }
        BloodyCuts(dt);
        int left = 0;
        bool alive = false;
        try { alive = !tbMan.Dead; } catch { }
        foreach (var s in tbHeld)
        {
            if (s.Off) continue;
            if (s.Rb == null || s.Rb.WasCollected || !s.Rb.detectCollisions || s.J == null || s.J.WasCollected) { Unstrap(s); continue; }
            left++;
            // held by the grab or torn at hard enough, a strap gives
            float far = ((Vector3)s.Rb.worldCenterOfMass - s.To).magnitude;
            s.Far = far > 0.34f ? s.Far + dt : 0f;
            if (s.Far > 0.7f && now - tbAt > TbLay + 1.5f)
            {
                tbGaveSL++;
                HazSound(HazardSound.Snap, s.Rb.worldCenterOfMass, 0.5f, 14f, 1.2f);
                bool byHand = false; try { var gr = player?.grabbed; byHand = gr != null && (gr.Pointer == s.Rb.Pointer || HeldLately(tbMan.Pointer, now, 0.5f)); } catch { }
                HpSay($"body {tbId}'s {s.Name} torn out of its strap ({far * 100f:0} cm from where it was held, {now - tbAt - TbLay:0.0} s after he lay there{(byHand ? ", the player has hold of him" : "")}{(clGrip != null ? ", the claw too" : "")})");
                Unstrap(s);
            }
        }
        if (left == 0) { LetGoTable("nothing of him is held any more", now); return; }
        // the straps, one after another; gone with what they held
        if (tbDown)
            for (int i = 0; i < TbStraps; i++)
            {
                if (i < 3) continue;                            // (167: brow, chest and hips are held as before, but their straps lay over what is to be cut open: not shown)
                if (tbStraps[i] == null) continue;
                bool want = false;
                foreach (var s in tbHeld) if (!s.Off && s.Strap == i) { want = true; break; }
                if (want && !tbShown[i] && t < TbLay + 0.2f + 0.16f * ((i + 7) % 8)) continue;
                if (want == tbShown[i]) continue;
                tbShown[i] = want;
                if (want) FitStrap(i);
                tbStraps[i].SetActive(want);
                if (want) HazSound(HazardSound.Buckle, tbStraps[i].transform.position, 0.45f, 12f);
            }
        if (tbDown) RetightenStraps(now);
        // alive, he pulls at them
        if (alive && tbDown && now >= tbJerkAt)
        {
            bool cut = sgBites > now - 0.4f;
            tbJerkAt = now + (cut ? 0.05f + 0.12f * Rand() : 0.5f + 2.2f * Rand());
            bool awake = true;
            try { awake = tbMan.Motor == null || tbMan.Motor.Conscious; } catch { }
            if (awake || cut)
                foreach (var s in tbHeld)
                    if (!s.Off && Rand() < 0.4f) s.Rb.AddForce(RandomDir() * ((cut ? 0.9f : 0.5f) * (0.4f + Rand())), ForceMode.VelocityChange);
        }
    }

    // ======================================================================== the arm
    private Transform sgTurret, sgUpper, sgFore, sgHead, sgSaw, sgDrill, sgNeedle;
    private Vector3 sgBase, sgW, sgTo, sgV, sgHome;
    private Quaternion sgRot = Quaternion.identity;
    private float sgYaw, sgSpin, sgSpinTo, sgAng, sgSpeed, sgServoAt, sgRunAt, sgSprayAt, sgBites = -9f, sgSoundAt, sgOpAt;
    private int sgTool, sgNow = -1, sgOps, sgCutsSL, sgHolesSL, sgOpsSL, sgOrgansSL, sgSlitsSL, sgPulledSL;
    private readonly List<int> sgQueue = new();                // (the operations asked for on the screen, in the order they were touched)
    private readonly HashSet<int> sgDone = new();              // (.. and those that can't be done to him again)
    private string sgDoing = "";
    private IEnumerator<bool> sgOp;
    private RagdollBody sgMan;
    private Gut sgOrgan;
    private Vector3[] sgOff;
    private float[] sgFirm;
    // (162: longer, was 0.95 + 0.90: it reaches the arm on the far side of the table as well)
    private const float SgUpper = 1.03f, SgFore = 0.99f, SgShoulder = 1.12f, SgReach = 2.01f, SgSawR = 0.135f;
    private static readonly float[] SgLen = { 0.315f, 0.32f, 0.32f };     // (wrist to the tool's end: saw, drill, needle)

    private string SetupSurgeon()
    {
        sgTurret = HpAt("Surgeon turret"); sgUpper = HpAt("Surgeon upper"); sgFore = HpAt("Surgeon fore"); sgHead = HpAt("Surgeon head"); sgSaw = HpAt("Surgeon saw"); sgDrill = HpAt("Surgeon drill"); sgNeedle = HpAt("Surgeon needle");
        if (sgTurret == null || sgUpper == null || sgFore == null || sgHead == null || sgSaw == null) { sgTurret = null; return "the surgeon MISSING"; }
        sgBase = (Vector3)sgTurret.position - new Vector3(0f, 0.66f, 0f);
        // (what works on him goes into him: its hands don't push at anything, the rest of it can be shot and bled on)
        for (int i = 0; i < 3; i++) { sgMounts[i] = HpAt($"Surgeon mount {i}"); sgOut[i] = 1f; if (sgMounts[i] != null) { sgMounts[i].localScale = Vector3.one; sgMounts[i].gameObject.SetActive(true); } }
        foreach (var t in new[] { sgHead, sgSaw, sgDrill, sgNeedle, sgMounts[0], sgMounts[1], sgMounts[2] }) if (HpCol(t) is { } c) c.enabled = false;
        foreach (var t in new[] { sgTurret, sgUpper, sgFore }) { HospitalLoose(t); if (HpCol(t) is { } c) try { c.excludeLayers = ~0; } catch { } }
        foreach (var t in new[] { sgHead, sgSaw }) if (HpRend(t) is { } r) blockBlood[t.Pointer] = new BlockBlood { Mr = r };
        sgHome = sgW = sgTo = sgHead.position;
        sgRot = sgHead.rotation;
        sgSpeed = 0.8f;
        return $"the surgeon found (its hand at ({sgW.x:0.0}, {sgW.y:0.0}, {sgW.z:0.0}); {SetupHand()}; {SetupDisplays()})";
    }
    private void DropSurgeon() { if (drOn == Drives.Surgeon) EndDrive("the hospital is gone"); EndOp(); DropDisplays(); doses.Clear(); cutStabs.Clear(); mhParts.Clear(); sgSubs = new Transform[SgSubN]; sgMounts[0] = sgMounts[1] = sgMounts[2] = null; sgJaws[0] = sgJaws[1] = null; sgOverhead = null; sgTurret = sgUpper = sgFore = sgHead = sgSaw = sgDrill = sgNeedle = null; sgQueue.Clear(); sgDone.Clear(); sgMan = null; }

    // ---------------------------------------------------------------- the screen beside the table
    // (162: owner, "it shouldn't be in a set order, i think a way to make this look a lot better is a sort of screen there you can press on". A picture of him
    // with a tile for each thing that can be done; touched ones light up and are done in that order, touched again they are taken off the list)
    private static readonly string[] SgOpNames = { "KneeR", "KneeL", "LegR", "LegL", "ArmR", "ArmL", "Belly", "Chest", "Needle", "Drill", "Head", "Alive", "Peel", "Sear", "Acid", "Frost", "Staple", "Sew", "Shock" };
    private static readonly string[] SgOpWords =
    {
        "Drilling his right knee", "Drilling his left knee", "Taking his right leg off", "Taking his left leg off", "Taking his right arm off", "Taking his left arm off",
        "Opening his belly", "Opening his chest", "Something for the pain", "Drilling his head", "Taking his head off", "Something to keep him alive", "Peeling his skin back",
        "Stopping the bleeding", "Rinsing him with acid", "Cooling him down", "Closing him up", "Sewing a part on", "Starting his heart"
    };

    private string SurgeonTouch(string op, float now)
    {
        if (op == "Strap") return StrapsButton(true, now);
        if (op == "Release") return StrapsButton(false, now);
        if (op.StartsWith("Tear")) return ClawTouch(op.Substring(4), now);
        if (op == "Lights") return ToggleLights(now);
        if (sgTurret == null) return "";
        if (op == "Drive") return TakeOver(now);
        if (drOn == Drives.Surgeon) EndDrive("the screen");
        if (op == "Stop")
        {
            bool was = sgOp != null || sgQueue.Count > 0 || clOp != null || clQueue.Count > 0 || clGrip != null;
            sgQueue.Clear();
            EndOp();
            clQueue.Clear();
            EndClawOp();
            ClawLetGo(true, "stopped", now);
            return was ? "The surgeon stops" : "The surgeon waits";
        }
        int i = Array.IndexOf(SgOpNames, op);
        if (i < 0) return "";
        if (tbMan == null) return "Nobody on the table: strap somebody down first";
        NewPatient();
        if (sgQueue.Remove(i)) return $"Not that, then ({SgOpWords[i].ToLower()})";
        if (sgNow == i) return "It is doing that";
        if (tbDown && OpOn(i) == null) return "There is nothing left of that to operate on";
        sgQueue.Add(i);
        return sgOp != null || sgQueue.Count > 1 ? $"After that: {SgOpWords[i].ToLower()}" : "";
    }
    private void NewPatient() { if (tbMan != null && (sgMan == null || sgMan.WasCollected || sgMan.Pointer != tbMan.Pointer)) { sgMan = tbMan; sgDone.Clear(); sgQueue.Clear(); clQueue.Clear(); sgPeels = sgAcids = sgColds = 0; } }

    // what an operation is done to, as he lies there now (null: it can't be)
    private Strapped OpOn(int i)
    {
        if (tbMan == null || sgDone.Contains(i)) return null;
        switch (i)
        {
            case 0: return Held("Right shin");
            case 1: return Held("Left shin");
            case 2: return Held("Right thigh");
            case 3: return Held("Left thigh");
            case 4: return Held("Right upper arm");
            case 5: return Held("Left upper arm");
            case 6: return Held("Pelvis");
            case 7: return Held("Chest");
            case 8: { bool dead = true; try { dead = tbMan.Dead; } catch { } return dead ? null : Held("Chest"); }
            case 9: return HeadOf(tbId).Off || HeadOf(tbId).Done > 0 ? null : Held("Head");
            case 10: return HeadOf(tbId).Off ? null : Held("Head");
            case 11: { bool dead = true; try { dead = tbMan.Dead; } catch { } return dead || !HasSub(1) ? null : Held("Chest"); }
            case 13: return HasSub(4) && BurnK > 0f ? Held("Chest") ?? Held("Pelvis") : null;
            case 14: return HasSub(5) ? AcidOn() : null;
            case 15: return HasSub(6) ? ColdOn() : null;
            case 16: return HasSub(7) ? Held("Chest") ?? Held("Pelvis") : null;
            case 18: { bool dead = false; try { dead = tbMan.Dead; } catch { } return !HasSub(9) || dead && NoWayBack(tbMan) != null ? null : Held("Chest"); }
            case 17: return HasSub(7) ? Held("Chest") ?? Held("Pelvis") : null;
            case 12: return sgPeels > 3 || !HasSub(3) || !PeelOn ? null : Held(sgPeels < 2 ? "Chest" : sgPeels == 2 ? "Right thigh" : "Left thigh");
        }
        return null;
    }

    private float sgShowAt;
    private void ShowScreen(float now)
    {
        bool look = now >= sgShowAt || now < sgShowAt - 1f;
        if (look) sgShowAt = now + 0.35f;
        for (int i = 0; i < SgOpNames.Length; i++)
        {
            if (!hpTouch.TryGetValue("Op " + SgOpNames[i], out var t)) continue;
            TouchLit(t, sgNow == i ? now % 0.5f < 0.3f : sgQueue.Contains(i));
            if (look) TouchGone(t, OnTable && sgNow != i && OpOn(i) == null);
        }
        ShowTear(now, look);
        if (hpTouch.TryGetValue("Op Strap", out var st)) TouchLit(st, tbMan != null);
        if (hpTouch.TryGetValue("Op Stop", out var sp)) TouchLit(sp, sgOp != null || clOp != null);
        if (hpTouch.TryGetValue("Op Drive", out var dr)) TouchLit(dr, drOn == Drives.Surgeon);
    }
    private void EndOp()
    {
        if (sgOp != null) { try { sgOp.Dispose(); } catch { } sgOp = null; }
        DropHeldOrgan();
        sgSpinTo = 0f; sgDoing = ""; sgNow = -1;
        sgTool = 0; sgYaw = 0f; sgJawTo = 1f;
        sgTo = new Vector3(sgW.x, Math.Max(sgW.y, sgHome.y), sgW.z);
        sgSpeed = 0.7f;
    }

    private void StepSurgeon(float dt, float now)
    {
        if (sgTurret == null) return;
        bool hand = drOn == Drives.Surgeon;
        if (hand) StepHand(dt, now);
        else if (sgOp != null)
        {
            bool more = false;
            if (sgMan != null && tbMan != null && sgMan.Pointer == tbMan.Pointer && now - sgOpAt < 90f) more = sgOp.MoveNext();
            if (!more) EndOp();
        }
        else if (sgQueue.Count > 0 && tbMan == null) sgQueue.Clear();
        else if (sgQueue.Count > 0 && OnTable) NextOp(now);
        else if ((sgW - sgTo).sqrMagnitude < 1e-4f && (sgTo - sgHome).sqrMagnitude > 1e-4f) sgTo = Math.Abs(sgW.y - sgHome.y) < 0.02f ? sgHome : new Vector3(sgW.x, sgHome.y, sgW.z);
        // its wrist goes to where it is wanted (as far as it reaches), easing in and out
        {
            var sh = sgBase + new Vector3(0f, SgShoulder, 0f); var d = sgTo - sh;
            float L = d.magnitude;
            if (L > SgReach - 0.006f) sgTo = sh + d * ((SgReach - 0.006f) / L);
        }
        var gap = sgTo - sgW;
        float far = gap.magnitude;
        var want = far > 1e-4f ? gap * (Math.Min(sgSpeed, far * (hand ? 16f : 7f)) / far) : default;
        sgV += (want - sgV) * (1f - MathF.Exp((hand ? -28f : -9f) * dt));
        sgW += sgV * dt;
        sgSpin += (sgSpinTo - sgSpin) * (1f - MathF.Exp(-3.5f * dt));
        PoseSurgeon(dt);
        StepDisplays(now);
        float moving = sgV.magnitude;
        if (moving > 0.05f && now >= sgServoAt) { sgServoAt = now + 0.72f; HazSound(HazardSound.Servo, sgW, Math.Clamp(0.10f + 0.25f * moving, 0f, 0.3f), 11f, 0.85f + 0.35f * moving); }
        if (sgSpin > 0.25f && now >= sgRunAt)
        {
            sgRunAt = now + (sgTool == 1 ? 0.85f : 1.0f);
            HazSound(sgTool == 1 ? HazardSound.DrillRun : HazardSound.TableSaw, sgW, 0.30f * sgSpin, 14f, (sgTool == 1 ? 1f : 1.55f) * (0.55f + 0.45f * sgSpin) * (sgBites > now - 0.2f ? 0.86f : 1f));
        }
        CarryOrgan();
    }

    // as PoseArm in the editor (MorgueRooms.cs): change both together
    private void PoseSurgeon(float dt)
    {
        var sh = sgBase + new Vector3(0f, SgShoulder, 0f);
        var d = sgW - sh;
        float L = d.magnitude;
        if (L > SgReach) { d *= SgReach / L; sgW = sh + d; L = SgReach; }
        L = Math.Max(L, 0.25f);
        float flat = MathF.Sqrt(d.x * d.x + d.z * d.z);
        var fw = flat > 0.05f ? new Vector3(d.x / flat, 0f, d.z / flat) : new Vector3(0f, 0f, -1f);
        float elev = MathF.Atan2(d.y, flat), a = elev + MathF.Acos(Math.Clamp((SgUpper * SgUpper + L * L - SgFore * SgFore) / (2f * SgUpper * L), -1f, 1f));
        var ud = fw * MathF.Cos(a) + new Vector3(0f, MathF.Sin(a), 0f);
        var el = sh + ud * SgUpper;
        var fd = Unit(sgW - el);
        var rt = Unit(Cross(Vector3.up, fw));
        sgTurret.SetPositionAndRotation(sgBase + new Vector3(0f, 0.66f, 0f), Quaternion.LookRotation(fw, Vector3.up));
        sgUpper.SetPositionAndRotation(sh, Quaternion.LookRotation(Cross(rt, ud), ud));
        sgFore.SetPositionAndRotation(el, Quaternion.LookRotation(Cross(rt, fd), fd));
        // the hub: the tool that is wanted pointing down, its blade across (yaw 0: across the table; 90: along it), whatever way the arm comes from
        var to = SurgeonTurn();
        sgRot = Quaternion.RotateTowards(sgRot, to, 170f * dt);
        sgHead.SetPositionAndRotation(sgW, sgRot);
        DrawInTools(dt);
        sgAng = (sgAng + sgSpin * 2600f * dt) % 360f;
        sgSaw.localRotation = Quaternion.Euler(sgTool == 0 ? sgAng : 0f, 0f, 0f); PoseSmall(dt);
        if (sgDrill != null) sgDrill.localRotation = Quaternion.Euler(120f, 0f, 0f) * Quaternion.Euler(0f, sgTool == 1 ? sgAng : 0f, 0f);
    }
    // (167: the drill hid the scalpel, the saw the drill) while somebody is worked on, only the tool in use is out: the others are drawn into the hub
    // (made small about its middle: at a fifth of their size they are inside it). An older maps download has no mounts: as before
    private readonly Transform[] sgMounts = new Transform[3];
    private readonly float[] sgOut = { 1f, 1f, 1f };
    private int sgDrawnSL;
    private void DrawInTools(float dt)
    {
        bool busy = sgOp != null || drOn == Drives.Surgeon || tbMan != null;
        for (int i = 0; i < 3; i++)
        {
            var t = sgMounts[i];
            if (t == null || t.WasCollected) continue;
            float to = !busy || i == sgTool ? 1f : 0f, was = sgOut[i];
            if (was == to) continue;
            float k = sgOut[i] = was + Math.Clamp(to - was, -dt / 0.30f, dt / 0.30f);
            if (k <= 0f) { t.gameObject.SetActive(false); sgDrawnSL++; continue; }
            if (was <= 0f) t.gameObject.SetActive(true);
            t.localScale = Vector3.one * (0.2f + 0.8f * k * k * (3f - 2f * k));
        }
    }
    private Quaternion SurgeonTurn()
    {
        var x = Quaternion.AngleAxis(sgYaw, UnityEngine.Vector3.up) * (UnityEngine.Vector3)tbX;      // (the blade's own axis)
        return Quaternion.LookRotation(Cross((Vector3)x, Vector3.down), Vector3.down) * Quaternion.Euler(-120f * sgTool, 0f, 0f);
    }
    private bool There => (sgW - sgTo).sqrMagnitude < 2.5e-5f;
    private bool Turned => Quaternion.Angle(sgRot, SurgeonTurn()) < 2f;

    // ======================================================================== the operations
    private void NextOp(float now)
    {
        NewPatient();
        while (sgQueue.Count > 0)
        {
            int i = sgQueue[0];
            sgQueue.RemoveAt(0);
            var on = OpOn(i);
            var op = on == null ? null : i switch
            {
                0 or 1 => OpDrill(on, false),
                2 => OpOff(on, "Right shin", 2), 3 => OpOff(on, "Left shin", 3),
                4 => OpOff(on, "Right forearm", 4), 5 => OpOff(on, "Left forearm", 5),
                6 => OpOpen(on, false), 7 => OpOpen(on, true),
                8 => OpNeedle(on, false), 9 => OpDrill(on, true), 11 => OpNeedle(on, true), 12 => OpPeel(on, sgPeels),
                13 => OpSear(on), 14 => OpAcid(on), 15 => OpFrost(on), 16 => OpStaple(on), 17 => OpSew(on), 18 => OpShock(on), _ => OpHead(on)
            };
            if (op == null) { SgNote($"There is nothing left of that to operate on", 2f); continue; }
            sgOp = op; sgOpAt = now; sgNow = i; sgDoing = SgOpWords[i]; sgOps++; sgOpsSL++;
            SgNote(sgDoing, 3f);
            HpSay($"the surgeon and body {tbId}: {sgDoing}");
            return;
        }
    }

    // ---------------------------------------------------------------- his skin opening behind the blade
    // (162: the line it has cut so far, fitted again as it goes on (as the chainsaw's, FlowCore.Chainsaw.cs) and deeper as it goes in)
    // (168: a line as the hand went: FlowCore.Open.Strokes.cs. On: along a cut that is there already, made deeper)
    private sealed class Slit
    {
        public OpenWound O, OnO; public Stroke S, On; public float At = -9f, HurtLen, HurtDeep, OnDeep, OnWent;
        public bool Any; public int Chain = -1; public Vector3 Last, LastW; public Vector3? Join; public List<Vector3> Was;
    }
    private static readonly Vector3 SgUp = new(0f, 1f, 0f), SgDown = new(0f, -1f, 0f);
    private bool SkinUnder(HumanoidTissue t, HitZone z, Vector3 at, out Vector3 rest)
    {
        return SkinNear(t, z, at, SgDown, out rest);
    }

    // the cut pulled open: a hole of ours along it, wider with each pull, what is behind it to be seen
    private OpenWound PullOpen(OpenWound o, HitZone z, Vector3 a, Vector3 c, float add, float now)
    {
        var t = HumanoidTissue.Of(tbMan);
        if (t == null || Settings.Gore(Settings.FleshTearing) <= 0f) return null;
        if (tornStates.TryGetValue((tbId, z.Index), out var ts) && ts.Done > 0) return null;
        int chain = HumanoidTissue.ChainOf(z);
        if (o == null || o.Into != null || !opens.Contains(o))
        {
            o = null;
            var at = new List<Vector3>();
            for (int i = 0; i < 5; i++) if (SkinUnder(t, z, Vector3.Lerp(a, c, 0.10f + 0.20f * i), out var r)) at.Add(r);
            if (at.Count < 2) return null;
            var mid = at[at.Count / 2];
            foreach (var q in opens)
                if (!q.Gash && !q.Bullet && q.Kind != 6 && q.Kind != 7 && q.Id == tbId && q.Body == tbMan.Pointer && q.Chain == chain && q.Into == null && q.Rim != null && Covers(q, mid, 0.01f)) { o = q; break; }
            if (o == null) opens.Add(o = new OpenWound { B = tbMan, Body = tbMan.Pointer, Id = tbId, Part = z.Index, Chain = chain, Zone = z, Rest = mid, Seed = 0.05f + 0.9f * Rand(), Kind = 2, Wide = 0.04f });
            o.Surgical = true;
            foreach (var r in at) o.Places.Add((r, 30f));
            while (o.Places.Count > 16) o.Places.RemoveAt(0);
            sgPulledSL++;
        }
        o.Cc += 40f; o.Total += add; o.Score = 2f; o.Hits++; o.LastAt = now; o.Why = "the surgeon"; o.Hard = 1f; o.Hold = true; o.Looks = 0;
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));
        return o;
    }
    // up, over, down: never through him
    private IEnumerator<bool> Reach(Vector3 tip, int tool, float yaw, float down = 0.55f)
    {
        float safe = tbTop + 0.36f + SgLen[tool];
        var w = tip + new Vector3(0f, SgLen[tool], 0f);
        sgSpeed = 0.95f;
        if (sgW.y < safe - 0.02f) { sgTo = new Vector3(sgW.x, safe, sgW.z); while (!There) yield return true; }
        sgTool = tool; sgYaw = yaw;
        sgTo = new Vector3(w.x, safe, w.z);
        while (!There || !Turned) yield return true;
        sgSpeed = down;
        sgTo = w;
        while (!There) yield return true;
    }

    // his skin right under a point over him
    private static Vector3 TopOf(Collider c, Vector3 over) => (Vector3)c.ClosestPoint(over + new Vector3(0f, 1.2f, 0f));
    private Collider ShapeNow(Strapped s) { try { var c = s.Z.Shape; return c != null && !c.WasCollected ? c : null; } catch { return null; } }

    // what flies off the blade as it bites
    private void SawSprays(Vector3 at, Vector3 along, float hard, float now)
    {
        sgBites = now;
        if (now < sgSprayAt) return;
        sgSprayAt = now + 0.05f;
        HeadBlood(at, Unit(along * (Rand() < 0.75f ? 1f : -0.6f) + new Vector3(0f, 0.75f, 0f)), 0.35f, (int)(3 + 5 * hard), now);
        if (Rand() < 0.35f && Settings.Gore(Settings.FleshChunks) > 0f) { var bit = Throw(at, (along * (0.8f + 1.8f * Rand()) + new Vector3(0f, 0.9f + 1.2f * Rand(), 0f) + RandomDir() * 0.4f) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.002f + 0.005f * Rand(), Rand() < 0.3f ? (byte)2 : (byte)0, tbMan.Pointer, tbId, now); if (bit != null) bit.Quiet = Rand() < 0.8f; }
        NoteBleeding(at);
        SplatOn(sgHead, at + new Vector3(0f, 0.2f + 0.1f * Rand(), 0f), 0.012f + 0.02f * Rand());
        SplatOn(sgSaw, at, 0.02f + 0.03f * Rand());
        if (sgMounts[0] != null && Rand() < 0.5f) SplatOn(sgMounts[0], at + new Vector3(0f, 0.12f + 0.12f * Rand(), 0f), 0.010f + 0.015f * Rand());
        if (now >= sgSoundAt) { sgSoundAt = now + 0.7f; HazSound(HazardSound.SawCut, at, 0.55f, 18f, 1.25f + 0.15f * Rand()); }
    }

    // a limb sawn through: the blade down through it, the game's own cut with cut ends of ours
    private IEnumerator<bool> OpOff(Strapped s, string below, int what)
    {
        var sh = ShapeNow(s);
        if (sh == null) yield break;
        bool arm = s.Name.EndsWith("arm");
        // along the limb, away from his trunk
        Vector3 c = s.Rb.worldCenterOfMass, axis = Unit((Vector3)(s.Rb.rotation * UnityEngine.Vector3.up)) * -1f;
        var root = tbMan.Chest?.Body;
        if (root != null && Dot(axis, c - (Vector3)root.worldCenterOfMass) < 0f) axis *= -1f;
        axis = arm ? Unit(new Vector3(axis.x, 0f, axis.z)) : tbX * -1f;
        var site = c + axis * (arm ? 0.02f : 0.07f);
        var top = TopOf(sh, site);
        float thick = Math.Clamp(2f * (top.y - c.y), 0.08f, 0.24f), yaw = arm ? Signed(tbX, axis) : 0f;
        sgSpinTo = 1f;
        var r = Reach(new Vector3(site.x, top.y + 0.05f, site.z), 0, yaw);
        while (r.MoveNext()) yield return true;
        var across = Unit(Cross(axis, Vector3.up));
        var slit = new Slit();
        float half = arm ? 0.055f : 0.075f;
        float now, y0 = top.y;
        sgSpeed = 0.055f;
        sgTo = new Vector3(sgW.x, y0 - thick - 0.012f + SgLen[0], sgW.z);
        while (!There && sgW.y > sgTo.y + 0.004f)
        {
            now = Time.time;
            float deep = y0 + SgLen[0] - sgW.y;
            if (deep > 0f)
            {
                var at = new Vector3(site.x, y0 - Math.Min(deep, 0.02f), site.z) + across * (0.04f * (Rand() - 0.5f));
                SawSprays(at, across, 0.7f, now);
                // (wider and deeper as it goes in)
                if (deep > 0.004f) { float w = half * Math.Clamp(0.45f + deep / (thick * 0.45f), 0.45f, 1f); try { SlitAlong(slit, s.Z, new Vector3(site.x, y0, site.z) - across * w, new Vector3(site.x, y0, site.z) + across * w, Math.Clamp(deep, 0.006f, thick * 0.7f), now); } catch { } }
            }
            sgSpeed = deep > thick * 0.35f && deep < thick * 0.7f ? 0.035f : 0.06f;      // (his bone)
            yield return true;
        }
        now = Time.time;
        string words = "";
        var cp = new Vector3(site.x, c.y, site.z);
        int made = Chop(tbMan, s.Rb, cp, axis, Vector3.down, 0.15f, true, false, ref words, 0.17f, false);
        if (made > 0)
        {
            ownChopAt = -9f; sawCutBody = tbMan.Pointer; sawCutAt = now;      // (a machine's blade: cut ends of ours)
            sgCutsSL++;
            sgDone.Add(what); if (!arm) sgDone.Add(what - 2);
            GoreSound(GoreMix.Kind.Burst, cp, 0.6f, 1.05f);
            HeadBlood(cp, Unit(axis + new Vector3(0f, 0.5f, 0f)), 0.5f, 40, now);
            NoteBleeding(cp);
        }
        HpSay($"body {tbId}'s {s.Name} sawn at {thick * 100f:0} cm thick: {(made > 0 ? "off" : "not cut by the game")} ({words})");
        // off it: what was strapped below goes over the side
        sgSpeed = 0.7f; sgSpinTo = 0f;
        sgTo = new Vector3(sgW.x, tbTop + 0.7f + SgLen[0], sgW.z);
        float t0 = Time.time;
        while (Time.time - t0 < 0.7f) yield return true;
        if (made > 0)
        {
            var off = Held(below);
            var push = arm ? axis : Unit(Cross(tbX, Vector3.up)) * (Dot(c - tbMid, Unit(Cross(tbX, Vector3.up))) > 0f ? 1f : -1f);
            if (off != null)
            {
                var rb = off.Rb;
                Unstrap(off);
                rb.AddForce(push * 1.5f + new Vector3(0f, 1.2f, 0f), ForceMode.VelocityChange);
                HazSound(HazardSound.Buckle, rb.worldCenterOfMass, 0.4f, 12f, 0.8f);
            }
            if (!arm && Held(below.Replace("shin", "foot")) is { } foot) Unstrap(foot);
        }
        while (!There) yield return true;
    }
    private static float Signed(Vector3 a, Vector3 b) => MathF.Atan2(Cross(a, b).y, Dot(a, b)) * 57.29578f;

    // his neck
    private IEnumerator<bool> OpHead(Strapped s)
    {
        var ch = Held("Chest");
        Vector3 c = s.Rb.worldCenterOfMass;
        var neck = c - tbX * 0.185f;
        sgSpinTo = 1f;
        var r = Reach(new Vector3(neck.x, neck.y + 0.12f, neck.z), 0, 0f);
        while (r.MoveNext()) yield return true;
        var across = Unit(Cross(tbX, Vector3.up));
        float top = neck.y + 0.06f, now;
        var slit = new Slit();
        sgTo = new Vector3(sgW.x, neck.y - 0.085f + SgLen[0], sgW.z);
        while (!There && sgW.y > sgTo.y + 0.004f)
        {
            now = Time.time;
            float deep = top + SgLen[0] - sgW.y;
            sgSpeed = 0.06f;
            if (deep > 0f) SawSprays(new Vector3(neck.x, top - Math.Min(deep, 0.03f), neck.z), across, 1f, now);
            if (deep > 0.01f && ch != null) try { SlitAlong(slit, ch.Z, neck - across * 0.05f, neck + across * 0.05f, Math.Clamp(deep, 0.006f, 0.05f), now); } catch { }
            yield return true;
        }
        now = Time.time;
        string words = "";
        int made = Chop(tbMan, s.Rb, neck, tbX, Vector3.down, 0.15f, true, true, ref words, 0.17f, false);
        if (made > 0) { ownChopAt = -9f; sawCutBody = tbMan.Pointer; sawCutAt = now; sgCutsSL++; sgDone.Add(10); sgDone.Add(9); GoreSound(GoreMix.Kind.Burst, neck, 0.7f, 1f); }
        HeadBlood(neck, Unit(tbX + new Vector3(0f, 0.5f, 0f)), 0.4f, 60, now);
        NoteBleeding(neck);
        try { if (!tbMan.Dead) tbMan.Kill(); } catch { }
        HpSay($"body {tbId}'s neck sawn through: {(made > 0 ? "his head is off" : "not cut by the game")} ({words})");
        sgSpeed = 0.7f; sgSpinTo = 0f;
        sgTo = new Vector3(sgW.x, tbTop + 0.7f + SgLen[0], sgW.z);
        float t0 = Time.time;
        while (Time.time - t0 < 0.5f) yield return true;
        if (made > 0)
        {
            var rb = s.Rb;
            Unstrap(s);
            rb.AddForce(tbX * 1.3f + new Vector3(0f, 0.9f, 0f), ForceMode.VelocityChange);
        }
        while (!There) yield return true;
    }

    // drilled: a hole of ours where the game's stab went in
    private readonly List<(IntPtr Body, Vector3 P, float Until)> drillHoles = new();
    private IEnumerator<bool> OpDrill(Strapped s, bool head)
    {
        var sh = ShapeNow(s);
        if (sh == null) yield break;
        Vector3 c = s.Rb.worldCenterOfMass, over;
        if (head) over = c + tbX * 0.045f;
        else over = c + tbX * 0.20f;                            // (his kneecap: the shin's upper end)
        var top = TopOf(sh, over);
        if (!head && Held(s.Name.Replace("shin", "thigh")) is { } th && ShapeNow(th) is { } ts) { var t2 = TopOf(ts, over); if ((t2 - over).magnitude < 0.2f && t2.y > top.y) top = t2; }
        sgSpinTo = 1f;
        var r = Reach(top + new Vector3(0f, 0.05f, 0f), 1, 0f);
        while (r.MoveNext()) yield return true;
        float deepest = head ? 0.10f : 0.075f, now;
        bool holed = false;
        string stab = "no wound";
        sgTo = new Vector3(sgW.x, top.y - deepest + SgLen[1], sgW.z);
        while (!There)
        {
            now = Time.time;
            float deep = top.y + SgLen[1] - sgW.y;
            sgSpeed = deep < 0f ? 0.10f : deep < 0.02f ? 0.03f : 0.05f;
            if (deep > 0f)
            {
                sgBites = now;
                if (!holed && deep > 0.012f)
                {
                    holed = true;
                    stab = DrillInto(s.Z, top, deepest, now);
                    GoreSound(GoreMix.Kind.Crunch, top, 0.5f, 1.35f);
                }
                if (now >= sgSprayAt)
                {
                    sgSprayAt = now + 0.06f;
                    float a = 6.2832f * Rand();
                    HeadBlood(top + new Vector3(0f, 0.01f, 0f), Unit(new Vector3(MathF.Cos(a), 0.7f, MathF.Sin(a))), 0.2f, 3, now);
                    // (bone dust, and what is under it)
                    if (Settings.Gore(Settings.FleshChunks) > 0f && Rand() < 0.6f) { var bit = Throw(top + new Vector3(0f, 0.012f, 0f), new Vector3(MathF.Cos(a) * 0.7f, 0.8f + 0.7f * Rand(), MathF.Sin(a) * 0.7f), 0.0015f + 0.003f * Rand(), head && deep > 0.03f && Rand() < 0.6f ? (byte)1 : (byte)2, tbMan.Pointer, tbId, now); if (bit != null) bit.Quiet = true; }
                    SplatOn(sgMounts[sgTool] ?? sgHead, sgW - new Vector3(0f, 0.1f, 0f), 0.012f + 0.012f * Rand());
                    NoteBleeding(top);
                }
                if (now >= sgSoundAt) { sgSoundAt = now + 0.55f; HazSound(HazardSound.SawCut, top, 0.3f, 14f, 1.8f + 0.2f * Rand()); }
            }
            yield return true;
        }
        if (head)
        {
            try { tbMan.Injuries?.InjureBrain(BrainInjury.Destroyed, 1f); } catch { }
            try { if (!tbMan.Dead) tbMan.Kill(); } catch { }
        }
        HpSay($"body {tbId}'s {(head ? "forehead" : "knee")} drilled {deepest * 100f:0} cm deep: {stab}");
        float t0 = Time.time;
        while (Time.time - t0 < 0.35f) { sgBites = Time.time; yield return true; }
        sgSpeed = 0.25f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[1], sgW.z);
        HeadBlood(top, Vector3.up, 0.25f, head ? 26 : 14, Time.time);
        while (!There) { if (sgW.y > top.y + SgLen[1] + 0.1f) { sgSpeed = 0.8f; sgSpinTo = 0f; } yield return true; }
    }
    private string DrillInto(HitZone z, Vector3 p, float deep, float now)
    {
        drillHoles.Add((tbMan.Pointer, p, now + 0.8f));
        sgHolesSL++;
        NoteBodyWounded(tbMan.Pointer);
        try
        {
            int r = tbMan.Injuries.Stab(z, p, UnityEngine.Vector3.down, deep, deep, false, 1f, out float e, 0.009f, 0.004f);
            return $"the game's stab ({r}, energy {e:0.#}), shown as a hole of ours";
        }
        catch (Exception e) { return $"the game's stab couldn't be asked ({e.Message})"; }
    }
    // (FlowCore.Site.Bars.cs SteelWounds: is this wound the drill's?)
    private bool Drilled(IntPtr body, Vector3 p)
    {
        foreach (var d in drillHoles) if (d.Body == body && (p - d.P).magnitude < 0.09f) return true;
        return false;
    }
    private bool DrillLately(IntPtr body)
    {
        if (drillHoles.Count == 0) return false;
        float now = Time.time;
        drillHoles.RemoveAll(d => now > d.Until);
        foreach (var d in drillHoles) if (d.Body == body) return true;
        return false;
    }

    // opened along his middle, and something taken out of there
    private IEnumerator<bool> OpOpen(Strapped s, bool chest)
    {
        var sh = ShapeNow(s);
        if (sh == null) yield break;
        // from (nearer his head) to (nearer his feet), along his middle
        var from = tbMid + tbX * (chest ? 0.45f : 0.17f); var to = tbMid + tbX * (chest ? 0.20f : -0.02f);
        float len = (from - to).magnitude;
        var mid = (from + to) * 0.5f;
        var skin = TopOf(sh, mid);
        if (!chest && Held("Chest") is { } cs && ShapeNow(cs) is { } cc) { var t2 = TopOf(cc, mid); if ((new Vector3(t2.x, 0f, t2.z) - new Vector3(mid.x, 0f, mid.z)).magnitude < 0.03f && t2.y > skin.y) skin = t2; }
        sgSpinTo = 1f;
        var r = Reach(new Vector3(from.x, skin.y + 0.05f, from.z), 0, 90f);
        while (r.MoveNext()) yield return true;
        float now;
        bool any = false;
        var slit = new Slit();
        for (int pass = 0; pass < 2; pass++)
        {
            float deep = pass == 0 ? 0.035f : chest ? 0.075f : 0.065f;
            var a = pass == 0 ? from : to; var b = pass == 0 ? to : from;
            sgSpeed = 0.12f;
            sgTo = new Vector3(a.x, skin.y - deep + SgLen[0], a.z);
            while (!There) { if (sgW.y < skin.y + SgLen[0]) SawSprays(new Vector3(sgW.x, skin.y, sgW.z), tbX * -1f, 0.6f, Time.time); yield return true; }
            sgSpeed = chest ? 0.13f : 0.17f;
            sgTo = new Vector3(b.x, skin.y - deep + SgLen[0], b.z);
            while (!There)
            {
                now = Time.time;
                // (open as far as the blade has come; the second time along, down through what is under it)
                var tip = new Vector3(sgW.x, skin.y, mid.z);
                try { any |= pass == 0 ? SlitAlong(slit, s.Z, new Vector3(from.x, skin.y, mid.z), tip, 0.030f, now) : SlitAlong(slit, s.Z, new Vector3(from.x, skin.y, mid.z), new Vector3(to.x, skin.y, mid.z), 0.030f + 0.055f * Math.Clamp((tip - a).magnitude / len, 0f, 1f), now); } catch { }
                SawSprays(new Vector3(sgW.x, skin.y - 0.005f, sgW.z), pass == 0 ? tbX * -1f : tbX, 1f, now);
                if (chest && Rand() < 0.02f) GoreSound(GoreMix.Kind.Crunch, new Vector3(sgW.x, skin.y, sgW.z), 0.4f, 1.2f);
                yield return true;
            }
        }
        sgCutsSL++;
        sgSpeed = 0.5f; sgSpinTo = 0f;
        sgTo = new Vector3(mid.x, skin.y + 0.22f + SgLen[0], mid.z);
        while (!There) yield return true;
        // its hand goes in, takes hold and pulls
        sgTool = 2; sgSub = 3; sgJawTo = 1f;
        sgTo = new Vector3(mid.x, skin.y + 0.10f + SgHand, mid.z);
        while (!Turned || !There) yield return true;
        sgSpeed = 0.22f;
        sgTo = new Vector3(mid.x, skin.y - 0.02f + SgHand, mid.z);
        while (!There) yield return true;
        // (pulled apart, a bit more each time)
        sgJawTo = 0f;
        OpenWound hole = null;
        for (int k = 0; k < 3; k++)
        {
            now = Time.time;
            try { hole = PullOpen(hole, s.Z, new Vector3(from.x, skin.y, mid.z), new Vector3(to.x, skin.y, mid.z), k == 0 ? 0.8f : k == 1 ? 2.5f : 4.5f, now); } catch (Exception e) { HpSay($"the cut couldn't be pulled open: {e.Message}"); }
            GoreSound(k == 0 ? GoreMix.Kind.Pull : GoreMix.Kind.Squish, skin, 0.6f, 0.8f + 0.1f * k);
            HeadBlood(skin, SgUp, 0.5f, 8, now);
            if (chest && k == 1) GoreSound(GoreMix.Kind.Crunch, skin, 0.7f, 0.85f);
            sgTo = new Vector3(mid.x + tbX.x * (k == 1 ? 0.03f : -0.02f), skin.y - 0.02f - 0.012f * k + SgHand, mid.z);
            float t1 = now;
            while (Time.time - t1 < 0.38f) yield return true;
        }
        now = Time.time;
        var kind = TakeOut(s.Z, skin, chest, now, out string said);
        HpSay($"body {tbId}'s {(chest ? "chest" : "belly")} opened over {len * 100f:0} cm ({(any ? "a gash of ours behind the blade" : "no gash: his skin not found there, or gashes are off")}, {(hole != null ? "pulled open to a hole of ours" : "not pulled open")}); {said}");
        float t0 = now;
        while (Time.time - t0 < 0.35f) { HeadBlood(skin, Vector3.up, 0.5f, 1, Time.time); yield return true; }
        if (kind >= 0) TakeHold(now);
        if (chest && (kind == (int)OrganKind.Heart || DoseLeft(tbMan, now) <= 0f)) { try { if (!tbMan.Dead) tbMan.Kill(); } catch { } }      // (164: opened up he may live, held up by what keeps him alive; without his heart he doesn't)
        sgSpeed = 0.30f;
        sgTo = new Vector3(mid.x, skin.y + 0.34f + SgHand, mid.z);
        while (!There) { if (sgOrgan != null && Rand() < 0.3f) Droplets.Launch(sgW - new Vector3(0f, SgHand + 0.02f, 0f) + RandomDir() * 0.02f, new Vector3(0f, -0.2f, 0f), 0.003f + 0.002f * Rand(), BloodDroplets.Kind.Drip, 0.3f); yield return true; }
        // shown to whoever stands there, then dropped on the instruments' trolley at his feet
        t0 = Time.time;
        while (Time.time - t0 < 0.8f) yield return true;
        var side = Unit(Cross(tbX, Vector3.up));
        if (Dot(side, sgBase - tbMid) < 0f) side *= -1f;
        sgSpeed = 0.8f;
        var tray = tbMid - tbX * 1.25f + side * 0.30f;
        sgTo = new Vector3(tray.x, skin.y + 0.30f + SgHand, tray.z);
        while (!There) yield return true;
        sgJawTo = 1f;
        DropHeldOrgan();
        t0 = Time.time;
        while (Time.time - t0 < 0.4f) yield return true;
    }

    // his heart (its chest), or the biggest thing left behind his belly
    private int TakeOut(HitZone z, Vector3 w, bool chest, float now, out string said)
    {
        said = "nothing taken out (organs are off, or not made yet)";
        if (!OrgansOn || organMeshes[0] == null || !Trunk(tbMan, out var f)) return -1;
        var s = InsidesOf(tbId, out _);
        foreach (var kind in chest ? new[] { OrganKind.Heart, OrganKind.LungL, OrganKind.LungR } : new[] { OrganKind.Liver, OrganKind.Stomach, OrganKind.KidneyL, OrganKind.KidneyR, OrganKind.Spleen })
        {
            int k = (int)kind;
            if (organShapes[k] == null || organMeshes[k] == null || s.Has(kind) || ModelTaken(s, tbId, kind) || s.Wear[k] >= 1f) continue;
            Take(s, tbId, kind);
            var part = z.transform;
            Vector3 lp = part.InverseTransformPoint(w);
            organAsks.Add(new OrganAsk { B = tbMan, Body = tbMan.Pointer, Id = tbId, Kind = kind, At = now, Since = now, Part = part, LocP = lp, LocN = (Vector3)part.InverseTransformPoint(w + new Vector3(0f, 0.1f, 0f)) - lp, Hole = 0.07f, Curve = 0.145f, Push = 0.4f, Squeeze = 0.25f, Why = "taken out by the surgeon" });
            sgOrgansSL++;
            said = $"his {OrganShapes.Name(kind)} taken out";
            return k;
        }
        said = "nothing left in there to take out";
        return -1;
    }
    private void TakeHold(float since)
    {
        DropHeldOrgan();
        for (int i = guts.Count - 1; i >= 0; i--)
        {
            var g = guts[i];
            if (g.Id != tbId || g.Jelly || g.Born < since - 0.05f || g.Go == null || g.B == null) continue;
            HoldGut(g);
            return;
        }
    }
    private void HoldGut(Gut g)
    {
        DropHeldOrgan();
        sgOrgan = g;
        sgOff = new Vector3[g.B.N]; sgFirm = new float[g.B.N];
        Vector3 c = default;
        for (int k = 0; k < g.B.N; k++) c += g.B.X[k];
        c *= 1f / g.B.N;
        float hi = 0f;
        for (int k = 0; k < g.B.N; k++) hi = Math.Max(hi, g.B.X[k].y - c.y);
        g.B.Fist(c + new Vector3(0f, hi * 0.8f, 0f), sgOff, sgFirm);
        g.Parked = false; g.StuckFor = 0f; g.B.Wake();
    }
    private void CarryOrgan()
    {
        var g = sgOrgan;
        if (g == null) return;
        if (g.Go == null || g.B == null || g.B.N != sgOff.Length || !guts.Contains(g)) { sgOrgan = null; return; }
        g.B.Loose();
        var at = sgW - new Vector3(0f, SgHand + 0.015f, 0f);
        for (int k = 0; k < g.B.N; k++) if (sgFirm[k] > 0f) g.B.Grasp(k, at + sgOff[k], sgFirm[k]);
        g.B.Wake();
        g.Parked = false; g.LookAt = Time.time + 6f;
    }
    private void DropHeldOrgan() { var g = sgOrgan; sgOrgan = null; if (g?.B != null && g.Go != null) { try { g.B.Loose(); g.B.Wake(); } catch { } } }

    // an injection: every muscle clenches, then his heart stops; or (164) the other one, that keeps him alive a while (FlowCore.Surgeon.Hand.cs StepDoses)
    private IEnumerator<bool> OpNeedle(Strapped s, bool alive)
    {
        var sh = ShapeNow(s);
        if (sh == null) yield break;
        var top = TopOf(sh, (Vector3)s.Rb.worldCenterOfMass + tbX * 0.03f);
        sgSub = alive ? 1 : 0;
        var r = Reach(top + new Vector3(0f, 0.05f, 0f), 2, 0f, 0.4f);
        while (r.MoveNext()) yield return true;
        sgSpeed = 0.35f;
        sgTo = new Vector3(sgW.x, top.y - 0.07f + SgLen[2], sgW.z);
        while (!There) yield return true;
        HeadBlood(top, Vector3.up, 0.2f, 2, Time.time);
        HazSound(HazardSound.Hiss, top, 0.12f, 8f, 1.5f);
        float t0 = Time.time;
        while (Time.time - t0 < 1.3f) yield return true;
        sgSpeed = 0.6f;
        sgTo = new Vector3(sgW.x, tbTop + 0.6f + SgLen[2], sgW.z);
        SgNote(alive ? KeepAlive(tbMan, Time.time) : PutToDeath(tbMan, Time.time), 2.6f);
        if (!alive)
        {
            sgDone.Add(8);
            t0 = Time.time;
            while (Time.time - t0 < 6.8f) yield return true;
        }
        while (!There) yield return true;
    }

    private string SurgeonStatus()
    {
        string s = $"operating table: {(tbMan == null ? "empty" : $"body {tbId} on it ({tbHeld.FindAll(q => !q.Off).Count} parts held)")} (strapped in all {tbStrappedAll}, straps torn out of {tbGaveSL}, leg straps pulled tight {tbTautSL}x); tools drawn into its hub {sgDrawnSL}x (mounts {(sgMounts[0] == null ? 0 : 3)} of 3); surgeon: {(sgTurret == null ? "MISSING" : sgOp != null ? sgDoing.ToLower() : "waiting")} (operations {sgOpsSL}, in all {sgOps}; sawn {sgCutsSL}, cuts opened behind the blade {sgSlitsSL}, pulled open {sgPulledSL}, asked for and waiting {sgQueue.Count}, holes drilled {sgHolesSL}, organs taken out {sgOrgansSL}, displays {(dpArm != null ? 1 : 0) + (dpWall != null ? 1 : 0)} of 2 (said {messagesSL}x), places on his skin looked up {skinAskedSL} (not found {skinNoneSL}); {SurgeonHandStatus()})";
        tbGaveSL = sgCutsSL = sgHolesSL = sgOpsSL = sgOrgansSL = sgSlitsSL = sgPulledSL = messagesSL = skinAskedSL = skinNoneSL = tbTautSL = 0;
        return s;
    }
}