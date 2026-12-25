using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (148) The building site's table saw and concrete mixer (FlowCore.Site.cs).
/// The saw: its blade stands 10 cm out of the table. What lies across it (it has to reach past the blade on both sides) is cut at the blade's plane by
/// the game's blade, with cut ends of ours: hands, arms, legs and his neck at once, his trunk first only as deep as the blade stands out (a gash of
/// ours along it), through after he has lain on it a while. Blood and bits are thrown at whoever stands before it, as its teeth come that way.
/// The mixer: its drum turns. What gets into its mouth is drawn in; an arm, a leg or his head caught on its paddles goes round with it (a joint to a
/// body that turns as the drum does) till it is wrenched off (our torn limbs, or his head torn off with his spine), is tumbled a while and comes out
/// of the mouth as red slop.
/// </summary>
internal sealed partial class FlowCore
{
    // ======================================================================== the table saw
    private Transform tsT;
    private Quaternion tsRot;
    private Vector3 tsC, tsRight, tsUp, tsFwd;
    private float tsSpin, tsAng, tsHumAt, tsSprayAt;
    private readonly Dictionary<IntPtr, float> tsIn = new(), tsNext = new();
    private readonly HashSet<IntPtr> tsGashed = new();
    private int tsTouchSL, tsCutsSL, tsGashSL, tsTriesSL, tsHeadsSL;
    private const float TsR = 0.155f, TsTable = 0.055f;          // the blade; the table's top over its middle

    private string SetupTableSaw(Transform blade)
    {
        if (blade == null) return "table saw MISSING";
        tsT = blade;
        tsRot = blade.rotation;
        tsC = blade.position;
        tsRight = Unit((Vector3)blade.right); tsUp = Unit((Vector3)blade.up); tsFwd = Unit((Vector3)blade.forward);
        return "table saw found";
    }

    private void StepTableSaw(float dt, float now)
    {
        if (tsT == null || tsT.WasCollected) return;
        bool run = tsSt != null && tsSt.Running;
        tsSpin = Approach(tsSpin, run ? 1f : 0f, dt * (run ? 0.9f : 0.3f));
        if (tsSpin <= 0.002f) return;
        // (its top comes towards who stands before it, -forward)
        tsAng = (tsAng + 360f * 9.3f * tsSpin * dt) % 360f;
        tsT.rotation = Quaternion.AngleAxis(-tsAng, tsRight) * tsRot;
        if (tsSpin > 0.08f && now >= tsHumAt) { tsHumAt = now + 1.95f; HazSound(HazardSound.TableSaw, tsC, 0.2f * (0.3f + 0.7f * tsSpin), 20f, 0.55f + 0.45f * tsSpin); }
        if (tsSpin < 0.5f) return;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null || ((Vector3)ch.transform.position - tsC).magnitude > 1.7f) continue;
            if (tsNext.TryGetValue(b.Pointer, out float bt) && now < bt) continue;
            var parts = b.Parts;
            bool done = false;
            for (int i = 0; parts != null && i < parts.Count && !done; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                done = AtBlade(b, z, z.Body, z.Shape, dt, now);
                int k = 0;
                for (var q = z.Piece; q != null && k < 12 && !done; q = q.Next, k++) done = AtBlade(b, z, q.Body, q.Shape, dt, now);
            }
        }
        if (tsIn.Count > 300) tsIn.Clear();
        if (tsNext.Count > 300) tsNext.Clear();
        if (tsGashed.Count > 300) tsGashed.Clear();
    }

    // does this part lie across the blade (some of it on either side)? where on the blade
    private bool AcrossBlade(Collider sh, out Vector3 hit)
    {
        hit = default;
        int n = 0;
        for (int s = 0; s < 5; s++)
        {
            // over the edge that stands out: its top, and down either way to the table
            float a = (s - 2) * 0.48f;
            var p = tsC + tsUp * (MathF.Cos(a) * (TsR - 0.012f)) + tsFwd * (MathF.Sin(a) * (TsR - 0.012f));
            var l = p - tsRight * 0.018f;
            var r = p + tsRight * 0.018f;
            if (((Vector3)sh.ClosestPoint(l) - l).sqrMagnitude > 1e-6f || ((Vector3)sh.ClosestPoint(r) - r).sqrMagnitude > 1e-6f) continue;
            hit += p;
            n++;
        }
        if (n == 0) return false;
        hit *= 1f / n;                                            // (the middle of what lies on it)
        return true;
    }

    private bool AtBlade(RagdollBody b, HitZone z, Rigidbody rb, Collider sh, float dt, float now)
    {
        if (rb == null || sh == null || !rb.detectCollisions) return false;
        Vector3 c = rb.worldCenterOfMass, d = c - tsC;
        if (MathF.Abs(Dot(d, tsRight)) > 0.45f || MathF.Abs(Dot(d, tsFwd)) > 0.5f || MathF.Abs(d.y) > 0.5f) return false;
        IntPtr key = rb.Pointer;
        // lying on the table beside it: drawn down onto it a little
        if (!AcrossBlade(sh, out var hit)) { if (tsIn.TryGetValue(key, out float was)) tsIn[key] = Math.Max(0f, was - dt * 0.5f); return false; }
        tsTouchSL++;
        tsIn.TryGetValue(key, out float t);
        tsIn[key] = t += dt;
        // its teeth drag him towards who stands before it, and shake him
        Drive(rb, tsFwd * -5f + new Vector3(0f, -4f, 0f) + RandomDir() * 9f, dt);
        rb.WakeUp();
        if (now >= tsSprayAt)
        {
            tsSprayAt = now + 0.07f;
            HeadBlood(hit, Unit(tsFwd * -1f + tsUp * (0.35f + 0.5f * Rand())), 0.3f, 5, now);
        }
        var region = RegionOf(z);
        bool trunk = Trunkish(region), head = region == BodyRegion.Head;
        if (trunk && !tsGashed.Contains(key) && t > 0.06f)
        {
            // as deep as the blade stands out: a gash of ours along it
            tsGashed.Add(key);
            bool cut = SiteGash(b, z, hit, tsUp, tsFwd, 0.24f, 0.075f, "the table saw", now);
            if (cut) tsGashSL++;
            HazSound(HazardSound.SawCut, hit, 0.8f, 24f, 1.1f + 0.1f * Rand());
            GoreSound(GoreMix.Kind.Squish, hit, 0.6f, 0.9f);
            NoteBleeding(hit);
            if (Settings.DebugLog.Value && stLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {b.Id}'s {z.name} ONTO THE TABLE SAW: {(cut ? "a gash of ours along it" : "no gash (his skin not found there, or gashes are off)")}; through him if he stays on it");
            return false;
        }
        if (t < (trunk ? 1.6f : head ? 0.35f : 0.14f)) return false;
        // through: at the blade's plane
        tsIn[key] = trunk ? 0.6f : 0f;
        tsNext[b.Pointer] = now + 0.45f;
        tsTriesSL++;
        float half = trunk ? 0.30f : head ? 0.17f : 0.14f, lead = trunk ? 0.42f : head ? 0.26f : 0.2f;
        string words = "";
        // (149) through his skull: our own head breaking (FlowCore.Heads.cs), as the grinder's bites. The game's cut there kept its own flat faces, and
        // its flaps and copies beside them (owner: "it shows the base game gore and also shows the shapes again"): cut ends of ours are only for his neck
        bool isPiece = z.Body == null || z.Body.Pointer != key;
        // (151: a piece of his head, or what is left of one that is off already: only bled on. Cut again it showed the game's flat faces and lips)
        if (head && HeadsK > 0f && (isPiece || HeadOf(b.Id).Off)) { HeadBlood(hit, Unit(tsFwd * -1f + tsUp * 0.45f), 0.4f, 14, now); return true; }
        if (head && HeadsK > 0f)
        {
            HeadFrame(b, z, out Vector3 hc, out _, out Vector3 hup, out _);
            float under = -Dot(hit - hc, hup);
            var ch = b.Chest;
            // (151: or its plane goes through his skull, wherever he lies on it: a head was cut flat 0.3 cm under its middle all the same)
            if ((under < 0.06f || MathF.Abs(Dot(hc - tsC, tsRight)) < 0.075f) && ch != null)
            {
                // (what goes is on the blade's side away from his chest)
                var toHim = Dot((Vector3)ch.transform.position - tsC, tsRight) >= 0f ? tsRight : tsRight * -1f;
                if (GrindHead(b, b.Id, hit, toHim, 0f, now, out string hh, out bool broke, "the table saw"))
                {
                    if (!broke) { tsIn[key] = 0.2f; return false; }
                    tsHeadsSL++;
                    tsNext[b.Pointer] = now + 1.3f;
                    HeadBlood(hit, Unit(tsFwd * -1f + tsUp * 0.45f), 0.45f, 50, now);
                    HazSound(HazardSound.SawCut, hit, 0.9f, 26f, 1.05f + 0.1f * Rand());
                    NoteBleeding(hit);
                    if (Settings.DebugLog.Value && stLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {b.Id}'s head INTO THE TABLE SAW ({t:0.0} s on it, {under * 100f:0} cm under its middle): {hh}");
                    return true;
                }
            }
        }
        // (his trunk: the blade's plane right across him, not only where he lies on it)
        var through = trunk ? c - tsRight * Dot(c - tsC, tsRight) : hit;
        int made = Chop(b, rb, through, tsRight, tsUp, half, true, false, ref words, lead, isPiece);
        if (made > 0)
        {
            ownChopAt = -9f;                                      // (a machine's blade: cut ends of ours)
            sawCutBody = b.Pointer; sawCutAt = now;
            tsCutsSL++;
            tsNext[b.Pointer] = now + 1.1f;
            // what is off kicked back towards who stands there
            rb.AddForce(tsFwd * -(1.2f + Rand()) + tsUp * (0.6f + 0.6f * Rand()), ForceMode.VelocityChange);
        }
        HeadBlood(hit, Unit(tsFwd * -1f + tsUp * 0.45f), 0.4f, made > 0 ? 46 : 12, now);
        HeadBlood(hit, Unit(tsUp + tsFwd * -0.2f), 0.7f, made > 0 ? 16 : 4, now);
        HazSound(HazardSound.SawCut, hit, 0.85f, 26f, 1.12f + 0.12f * Rand());
        if (made > 0)
        {
            GoreSound(GoreMix.Kind.Burst, hit, 0.65f, 1.05f);
            NoteBleeding(hit);
            if (Settings.Gore(Settings.FleshChunks) > 0f)
                for (int i = 0; i < 6; i++)
                {
                    var bit = Throw(hit + RandomDir() * 0.015f, (tsFwd * -(1.4f + 2.6f * Rand()) + tsUp * (0.6f + 1.4f * Rand()) + tsRight * (Rand() - 0.5f)) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.003f + 0.006f * Rand(), i > 3 ? (byte)2 : (byte)0, b.Pointer, b.Id, now);
                    if (bit != null) bit.Quiet = i > 0;
                }
        }
        if (Settings.DebugLog.Value && stLogs++ < 60) Plugin.L.LogInfo($"Sanguine: body {b.Id}'s {z.name} THROUGH THE TABLE SAW ({t:0.0} s on it): {(made > 0 ? "cut off" : "not cut by the game")} ({words})");
        return true;
    }

    // a gash of ours where something of the map's cuts him: from p (world, at his skin), `outwards` = off his skin towards what cuts him turned
    // round (into him), `along` its line, `len` long and `deep`
    private bool SiteGash(RagdollBody b, HitZone z, Vector3 p, Vector3 into, Vector3 along, float len, float deep, string why, float now)
    {
        if (!GashesOn) return false;
        var tissue = HumanoidTissue.Of(b);
        if (tissue == null) return false;
        int id = b.Id;
        if (tornStates.TryGetValue((id, z.Index), out var ts) && ts.Done > 0) return false;
        bool Skin(Vector3 at, out Vector3 r)
        {
            return SkinNear(tissue, z, at, into, out r);
        }
        if (!Skin(p, out var r0)) return false;
        Vector3 ra = r0, rb = r0;
        for (float k = 0.5f; k > 0.1f; k -= 0.1f) if (Skin(p + along * (len * k), out ra)) break;
        for (float k = 0.5f; k > 0.1f; k -= 0.1f) if (Skin(p - along * (len * k), out rb)) break;
        if (!IsFiniteV(ra) || ra.sqrMagnitude < 1e-9f) ra = r0;
        if (!IsFiniteV(rb) || rb.sqrMagnitude < 1e-9f) rb = r0;
        if ((ra - rb).magnitude < 0.02f || (ra - rb).magnitude > len * 1.8f) return false;
        int chain = HumanoidTissue.ChainOf(z);
        OpenWound o = null;
        foreach (var q in opens)
            if (q.Gash && q.Id == id && q.Body == b.Pointer && q.Chain == chain && q.Into == null && q.Kind != 6 && NearCuts(q, r0, ra, rb, 0.05f)) { o = q; break; }
        if (o == null)
        {
            opens.Add(o = new OpenWound { B = b, Body = b.Pointer, Id = id, Part = z.Index, Chain = chain, Zone = z, Rest = (ra + rb) * 0.5f, Seed = 0.05f + 0.9f * Rand(), Gash = true, Kind = 2, Why = why, Weapon = why });
            o.Cuts.Add((ra, rb, deep, 2));
        }
        else AddCut(o, ra, rb, deep, true);
        o.Wide = Math.Max(o.Wide, (ra - rb).magnitude * 0.5f);
        o.Places.Add((r0, 3f));
        if (o.Places.Count > 16) o.Places.RemoveAt(0);
        o.Hold = true;
        o.Hits++;
        o.Score = Math.Max(o.Score, 1f);
        o.Hard = 0.95f;
        o.LastAt = now;
        // (162: a new wound's time starts at never. Nothing set it here, so no gash asked for by a machine of the maps was ever made: the table saw's, the
        // escalator's, the surgeon's; owner: "with the cuts in surgery, no gore or cuts show up")
        o.DueAt = Math.Min(o.DueAt, o.Rim == null ? now : Math.Max(now, o.MadeAt + 0.09f));
        o.Looks = 0;
        return true;
    }

    private string SawStatus()
    {
        if (tsT == null) return "table saw MISSING";
        string s = $"table saw {(tsSt?.Running == true ? "on" : "off")} at {tsSpin * 100f:0}% (lain across {tsTouchSL} part-frames, gashes {tsGashSL}, cut through {tsCutsSL} of {tsTriesSL} tries, heads broken open on it {tsHeadsSL})";
        tsHeadsSL = tsTouchSL = tsGashSL = tsCutsSL = tsTriesSL = 0;
        return s;
    }

    // ======================================================================== the concrete mixer
    private Transform mxT;
    private Collider mxCol;
    private Quaternion mxRot;
    private Vector3 mxC, mxU, mxM;                               // the drum's middle, its way out, its mouth
    private float mxSpin, mxAng, mxHumAt, mxQueue, mxSlopAt, mxIdleAt, mxFreeAt;
    private GameObject mxGripGo;
    private Rigidbody mxGrip;
    private const float MxRev = 0.42f, MxMouth = 0.235f;
    private sealed class MixHold
    {
        public RagdollBody B; public int Id; public HitZone Z; public Rigidbody Rb; public ConfigurableJoint J; public Vector3 L0, L1;
        public float At, TearAt, CrunchAt; public int Tries; public bool Head;
        public readonly List<Collider> Through = new();
    }
    private MixHold mxHold;
    private readonly List<(Rigidbody Rb, RagdollBody B, HitZone Z, float At)> mxIn = new();
    private IntPtr mxBody;
    private int mxId, mxCaughtSL, mxTornSL, mxInSL, mxSlopSL, mxPulledSL, mxCaughtAll;

    private string SetupMixer(Transform drum, Transform mouth, Func<Transform, Collider> colOf)
    {
        if (drum == null || mouth == null) return "concrete mixer MISSING";
        mxT = drum;
        mxRot = drum.rotation;
        mxC = drum.position;
        mxU = Unit((Vector3)drum.up);
        mxM = mouth.position;
        mxCol = colOf(drum);
        if (mxCol != null) { siteLoose.Add(mxCol.Pointer); siteStainOn[mxCol.Pointer] = drum; }
        return $"concrete mixer found{(mxCol != null ? "" : " (its drum's collider not found)")}";
    }

    private void DropSawAndMixer()
    {
        tsT = null; tsSpin = 0f; tsIn.Clear(); tsNext.Clear(); tsGashed.Clear();
        mxT = null; mxCol = null; mxSpin = 0f; mxQueue = 0f; mxHold = null; mxIn.Clear(); mxGrip = null; mxGripGo = null;
    }

    // where p lies in the drum: how far out along its way from the mouth (< 0: inside), and how far from its axis
    private (float Out, float Off) InDrum(Vector3 p)
    {
        var d = p - mxM;
        float o = Dot(d, mxU);
        return (o, (d - mxU * o).magnitude);
    }

    private void StepMixer(float dt, float now)
    {
        if (mxT == null || mxT.WasCollected) return;
        bool run = mxSt != null && mxSt.Running;
        mxSpin = Approach(mxSpin, run ? 1f : 0f, dt * (run ? 0.6f : 0.5f));
        if (mxSpin > 0.002f)
        {
            mxAng = (mxAng + 360f * MxRev * mxSpin * dt) % 360f;
            var turn = Quaternion.AngleAxis(mxAng, mxU) * mxRot;
            mxT.rotation = turn;
            if (mxGrip != null && !mxGrip.WasCollected) mxGrip.MoveRotation(turn);
        }
        if (mxSpin > 0.1f && now >= mxHumAt) { mxHumAt = now + 1.95f; HazSound(HazardSound.Mixer, mxC, 0.22f * (0.4f + 0.6f * mxSpin), 22f, 0.7f + 0.3f * mxSpin); }
        MixOut(now);
        if (mxHold != null) { MixHeld(dt, now); }
        // what has come off in it tumbles a while, then it is slop
        for (int i = mxIn.Count - 1; i >= 0; i--)
        {
            var q = mxIn[i];
            if (q.Rb == null || q.Rb.WasCollected || q.B == null || q.B.WasCollected) { mxIn.RemoveAt(i); continue; }
            if (now - q.At < 0.9f || mxSpin < 0.3f) continue;
            float kg = 1f; try { kg = Math.Clamp(q.Rb.mass, 0.3f, 8f); } catch { }
            PutPieceAway(q.Rb, mxT, new Vector3(0f, -0.12f, 0f), q.B);
            KillIfVital(q.B, q.Z, q.Rb);
            mxQueue = Math.Min(mxQueue + 8f + kg * 7f, 90f);
            mxInSL++;
            GoreSound(GoreMix.Kind.Squish, mxM, 0.6f, 0.75f);
            mxIn.RemoveAt(i);
        }
        if (mxSpin < 0.6f || mxHold != null || now < mxFreeAt) return;
        IntPtr own = OwnBody();
        var aim = mxM - mxU * 0.16f;
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null || ((Vector3)ch.transform.position - mxM).magnitude > 1.7f) continue;
            var parts = b.Parts;
            HitZone best = null; Vector3 bestE = default; float bestIn = 0f;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                var rb = z?.Body;
                if (rb == null || z.Shape == null || !rb.detectCollisions || Trunkish(RegionOf(z))) continue;
                Vector3 e = z.Shape.ClosestPoint(aim);
                var (o, off) = InDrum(e);
                var to = aim - e;
                float dist = to.magnitude;
                if (dist > 0.42f || off > MxMouth + 0.12f || o > 0.3f) continue;
                // near its mouth: drawn in by what turns in it
                Vector3 v = rb.linearVelocity;
                Drive(rb, to * (1f / Math.Max(dist, 0.05f)) * 17f + Cross(mxU, e - mxM) * 14f - v * 2f + new Vector3(0f, 6f, 0f), dt);
                rb.WakeUp();
                mxPulledSL++;
                if (off < MxMouth - 0.02f && o < -0.035f && (best == null || o < bestIn)) { best = z; bestE = e; bestIn = o; }
            }
            if (best == null) continue;
            MixCatch(b, best, bestE, now);
            break;
        }
    }

    private void MixCatch(RagdollBody b, HitZone z, Vector3 e, float now)
    {
        if (mxGrip == null || mxGrip.WasCollected)
        {
            mxGripGo = new GameObject("Sanguine mixer grip") { layer = 2 };
            mxGripGo.transform.SetParent(stHold, false);
            mxGripGo.transform.SetPositionAndRotation(mxC, mxT.rotation);
            mxGrip = new Rigidbody(mxGripGo.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
            mxGrip.isKinematic = true;
            mxGrip.useGravity = false;
        }
        mxGripGo.transform.SetPositionAndRotation(mxC, mxT.rotation);
        var region = RegionOf(z);
        var h = new MixHold { B = b, Id = b.Id, Z = z, Rb = z.Body, At = now, CrunchAt = now + 0.3f, Head = region == BodyRegion.Head };
        h.TearAt = now + (h.Head ? 2.6f : 2.2f) + 1.3f * Rand();
        // the drum's shell is no wall for the arm (or neck) that is in it
        foreach (var q in ChainOut(b, z)) if (q.Shape != null) Through(h, q.Shape);
        var j = new ConfigurableJoint(h.Rb.gameObject.AddComponent(Il2CppType.Of<ConfigurableJoint>()).Pointer);
        j.autoConfigureConnectedAnchor = false;
        j.anchor = h.Rb.transform.InverseTransformPoint(e);
        j.connectedBody = mxGrip;
        h.L0 = mxGripGo.transform.InverseTransformPoint(e);
        // wound in to a paddle: 15 cm off the axis, down in the drum
        float a = MathF.Atan2(h.L0.z, h.L0.x);
        h.L1 = new Vector3(MathF.Cos(a) * 0.15f, h.Head ? 0.12f : 0.0f, MathF.Sin(a) * 0.15f);
        j.connectedAnchor = h.L0;
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
        j.enableCollision = false;
        h.J = j;
        mxHold = h;
        mxCaughtSL++; mxCaughtAll++;
        HeadBlood(mxM, mxU, 0.5f, 10, now);
        GoreSound(GoreMix.Kind.Crunch, mxM, 0.7f, 0.9f);
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {h.Id}'s {z.name} CAUGHT IN THE CONCRETE MIXER: wrenched off in {h.TearAt - now:0.0} s");
    }
    private void Through(MixHold h, Collider c)
    {
        if (mxCol == null || c == null) return;
        try { Physics.IgnoreCollision(c, mxCol, true); h.Through.Add(c); } catch { }
    }

    // the part and what it hangs on, on towards his trunk (without that)
    private List<HitZone> ChainOut(RagdollBody b, HitZone z)
    {
        var list = new List<HitZone> { z };
        var parts = b.Parts;
        var at = z;
        for (int k = 0; k < 3; k++)
        {
            var con = at.Joint != null && !at.Joint.WasCollected ? at.Joint.connectedBody : null;
            if (con == null) break;
            HitZone next = null;
            for (int i = 0; i < parts.Count; i++) if (parts[i]?.Body != null && parts[i].Body.Pointer == con.Pointer) { next = parts[i]; break; }
            if (next == null || Trunkish(RegionOf(next))) break;
            list.Add(next);
            at = next;
        }
        return list;
    }

    private void MixLetGo(float now, float wait)
    {
        var h = mxHold;
        mxHold = null;
        mxFreeAt = now + wait;
        if (h == null) return;
        try { if (h.J != null && !h.J.WasCollected) Object.Destroy(h.J); } catch { }
        foreach (var c in h.Through) { try { if (c != null && !c.WasCollected && mxCol != null) Physics.IgnoreCollision(c, mxCol, false); } catch { } }
    }

    private void MixHeld(float dt, float now)
    {
        var h = mxHold;
        if (h.B == null || h.B.WasCollected || h.Rb == null || h.Rb.WasCollected || !h.Rb.detectCollisions || h.J == null || h.J.WasCollected) { MixLetGo(now, 0.5f); return; }
        // off already (wrenched off, or shot off meanwhile)?
        bool off = false;
        try { off = ApartFrom(h.B, h.Rb.transform, h.B.Chest.Body.transform); } catch { }
        if (off)
        {
            mxTornSL++;
            string what = h.Z.name;
            Vector3 p = mxM;
            HeadBlood(p, mxU, 0.7f, 40, now);
            for (int i = 0; i < 6; i++) ThrowGob("Slop", rng.Next(3), p - mxU * 0.05f, mxU * (1.2f + 1.6f * Rand()) + RandomDir() * 0.6f, now);
            HazSound(HazardSound.GrindBite, p, 0.7f, 22f, 0.8f + 0.1f * Rand());
            NoteBleeding(p);
            // everything of him that hangs on it is in the drum now
            var parts = h.B.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                if (z == null) continue;
                Take(z, z.Body);
                int k = 0;
                for (var q = z.Piece; q != null && k < 16; q = q.Next, k++) Take(z, q.Body);
            }
            void Take(HitZone z, Rigidbody rb)
            {
                if (rb == null || !rb.detectCollisions) return;
                bool same = rb.Pointer == h.Rb.Pointer;
                Vector3 c = rb.worldCenterOfMass;
                if (!same && ((c - mxC).magnitude > 0.75f || !ApartFrom(h.B, rb.transform, h.B.Chest.Body.transform))) return;
                foreach (var q in mxIn) if (q.Rb.Pointer == rb.Pointer) return;
                mxIn.Add((rb, h.B, z, now + 0.35f * Rand()));
                var sh = FindShapeOf(z, rb);
                if (sh != null && mxCol != null) { try { Physics.IgnoreCollision(sh, mxCol, true); } catch { } }
            }
            mxBody = h.B.Pointer; mxId = h.Id;
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {h.Id}'s {what} WRENCHED OFF by the concrete mixer after {now - h.At:0.0} s: {mxIn.Count} piece(s) of him in its drum");
            // (it keeps going round in there on its joint till it is slop)
            mxHold = null;
            mxFreeAt = now + 1.6f;
            return;
        }
        if (mxSpin < 0.15f) { h.TearAt += dt; if (now - h.At > 2f) MixLetGo(now, 1.5f); return; }
        // wound in on its paddle
        float t = Math.Clamp((now - h.At) / 1.1f, 0f, 1f);
        h.J.connectedAnchor = h.L0 + (h.L1 - h.L0) * (t * t * (3f - 2f * t));
        h.Rb.WakeUp();
        if (now >= h.CrunchAt)
        {
            h.CrunchAt = now + 0.35f + 0.35f * Rand();
            Vector3 p = mxM - mxU * 0.04f;
            HeadBlood(p, Unit(mxU + RandomDir() * 0.4f), 0.6f, 9, now);
            GoreSound(Rand() < 0.6f ? GoreMix.Kind.Crunch : GoreMix.Kind.Squish, p, 0.55f, 0.8f + 0.25f * Rand());
            NoteBleeding(h.Rb.worldCenterOfMass);
            if (h.Head && now - h.At > 0.8f) { try { CaveIn(h.B, h.Id, h.Z, (Vector3)h.Rb.worldCenterOfMass + RandomDir() * 0.08f, RandomDir(), 0.03f, 0.05f, "the concrete mixer"); } catch { } }
        }
        if (now < h.TearAt) return;
        // wrenched off: his head at the neck (with his spine), a limb above what is caught
        h.Tries++;
        h.TearAt = now + 0.7f;
        if (h.Tries > (h.Head ? 9 : 3)) {      // (149: the vertebrae are made on a thread the first time, which takes seconds: heads were let go before they were ready)
            if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: body {h.Id}'s {h.Z.name} couldn't be wrenched off by the mixer: let go"); MixLetGo(now, 3f); return; }
        if (h.Head) { if (!TwistHeadOff(h.B, h.Id, now)) { h.Tries = 9; } return; }
        var up = ChainOut(h.B, h.Z);
        var cut = up.Count > h.Tries ? up[h.Tries] : up[^1];
        if (up.Count > 1 && h.Tries == 1) cut = up[1];
        var tissue = HumanoidTissue.Of(h.B);
        if (tissue == null || LimbsK <= 0f) { MixLetGo(now, 3f); return; }
        if (tornStates.TryGetValue((h.Id, cut.Index), out var ts) && ts.Done > 0) return;
        limbJobs.Add(new LimbJob
        {
            B = h.B, Zone = cut, Id = h.Id, RestY = ((Vector3)tissue.RestPoint(cut, cut.Body.worldCenterOfMass)).y,
            Way = Unit(Cross(mxU, (Vector3)cut.Body.worldCenterOfMass - mxC) + mxU * 0.2f), Hard = 1f, Hang = false, Burst = false, Why = "the concrete mixer"
        });
        if (!tornStates.TryGetValue((h.Id, cut.Index), out ts)) tornStates[(h.Id, cut.Index)] = ts = new TornState();
        ts.Done = 2;
    }

    // his head torn off at the neck, his spine out with it (as FlowCore.Spine.cs does for a blast)
    private bool TwistHeadOff(RagdollBody b, int id, float now, string why = "the concrete mixer twisting it round", Vector3? way = null)
    {
        if (spinesBroken || b.Head == null || b.Chest == null || b.Head.Body == null) return false;
        if (!headStates.TryGetValue(id, out var h)) headStates[id] = h = new HeadState();
        if (h.Off) return true;                                   // (on its way)
        if (h.Done > 0 || h.Hinged) return false;
        foreach (var j in headJobs) if (j.Id == id) return true;
        HeadFrame(b, b.Head, out Vector3 hc, out _, out Vector3 up, out _);
        bool alive = false;
        try { alive = !b.Dead; } catch { }
        spineJobs.Add(new SpineJob { B = b, Id = id, Way = way ?? mxU * -1f, At = hc, Sn = up, Holes = new List<(Vector3, float)>(), Hard = 0.8f, Chance = 1f, Alive = alive, Plain = SpineK <= 0f, Why = why });
        h.Off = true; h.SpineOff = true;
        h.Done = (int)HeadBreak.Burst;
        h.Hurt = 0f;
        h.BrokeAt = now;
        spineAt[id] = now;
        LetLooseOf(id);
        return true;
    }

    // out of its mouth: slop made of what is in it; by itself a gob of concrete now and then
    private void MixOut(float now)
    {
        if (mxSpin < 0.4f) return;
        if (mxQueue > 0f && now >= mxSlopAt)
        {
            mxSlopAt = now + 0.09f + 0.14f * Rand();
            mxQueue -= 1f;
            mxSlopSL++;
            float a = 6.2832f * Rand();
            var u = Unit(Cross(mxU, Vector3.up));
            var at = mxM + (u * MathF.Cos(a) + Cross(mxU, u) * MathF.Sin(a)) * (0.13f * Rand()) + mxU * 0.03f;
            var v = mxU * (0.7f + 1.5f * Rand()) + u * ((Rand() - 0.5f) * 1.2f) + new Vector3(0f, 0.3f * Rand(), 0f);
            ThrowGob(Rand() < 0.7f ? "Slop" : "Gob", rng.Next(3), at, v, now);
            if (Settings.Gore(Settings.FleshChunks) > 0f && Rand() < 0.45f)
            {
                var bit = Throw(at, v * (0.8f + 0.4f * Rand()), 0.006f + 0.010f * Rand(), Rand() < 0.2f ? (byte)2 : (byte)0, mxBody, mxId, now);
                if (bit != null) bit.Quiet = true;
            }
            for (int i = 0; i < 2; i++)
            {
                var dv = v + RandomDir() * 0.5f;
                float ml = 0.3f + 0.7f * Rand();
                if (Droplets.Launch(at, dv, 0.003f + 0.003f * Rand(), BloodDroplets.Kind.Spurt, ml, 0x3A000000 + rng.Next(0xFFFFF))) TrackDrop(at, dv, ml);
            }
        }
        else if (mxQueue <= 0f && now >= mxIdleAt)
        {
            mxIdleAt = now + 1.2f + 2.6f * Rand();
            var u = Unit(Cross(mxU, Vector3.up));
            ThrowGob("Gob", rng.Next(2), mxM + u * ((Rand() - 0.5f) * 0.25f), mxU * (0.5f + 0.8f * Rand()) + u * ((Rand() - 0.5f) * 0.7f), now);
        }
    }

    private string MixerStatus()
    {
        if (mxT == null) return "concrete mixer MISSING";
        string s = $"concrete mixer {(mxSt?.Running == true ? "on" : "off")} at {mxSpin * 100f:0}% (drawn to its mouth {mxPulledSL} part-frames, caught {mxCaughtSL} (in all {mxCaughtAll}), {(mxHold != null ? $"holding body {mxHold.Id}'s {mxHold.Z?.name}, " : "")}wrenched off {mxTornSL}, pieces made slop {mxInSL}, slop thrown out {mxSlopSL}, still in it {mxQueue:0})";
        mxPulledSL = mxCaughtSL = mxTornSL = mxInSL = mxSlopSL = 0;
        return s;
    }
}
