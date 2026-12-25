using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (154) The subway's escalator (FlowCore.Subway.cs). Its steps (20 of them, one always on its way back under the floor) are bodies of their own, moved
/// round in the game's physics steps: what lies on them rides. Its panels: green (the key) runs it and then makes it faster (three speeds), red stops it, and stopped,
/// turns it round. Where the steps go under the floor the comb has teeth: a hand, a foot or his head that gets there first is caught, chewed and taken
/// in a slice at a time (the game's blade, cut ends of ours; his head breaks our way); his chest or belly is only ripped open, till he is shoved over it.
/// </summary>
internal sealed partial class FlowCore
{
    private const int EsN = 20;
    private const float EsD = 7.5f / 19f, EsRise = 4.5f, EsX0 = 0.21f, EsX1 = 1.40f, EsXM = 0.805f;
    private static readonly float[] EsSpeeds = { 0.5f, 1.5f, 3.8f };               // m/s along the slope
    private static readonly string[] EsWords = { "slow", "fast", "much too fast" };
    private readonly Transform[] esT = new Transform[EsN];
    private readonly Rigidbody[] esRb = new Rigidbody[EsN];
    private readonly float[] esU = new float[EsN];
    private readonly HashSet<IntPtr> esOf = new();
    private Vector3 esFoot, esTop;
    private bool esOk;
    private int esLevel, esDir = 1;                              // +1 up, -1 down
    private float esNow, esAt, esHumAt, esPlayerWas;
    private sealed class CombIn { public float T, BiteAt, Last, CrunchAt; public int Crushes, Fails, Bites, Rips; public float Since; }
    private readonly Dictionary<IntPtr, CombIn> esIn = new();
    private readonly HashSet<IntPtr> esEaten = new();
    private int esCarriedSL, esCaughtSL, esBitesSL, esTakenSL, esHeadsSL, esRipsSL, esShovedSL, esPlayerSL;
    private string esPlayerHow = "";

    // how high a step's top stands whose lower edge has come u slots up from the foot (as Subway.StepY in the editor)
    private static float StepY(float u)
    {
        const float w = 0.6f, all = 18f;
        u = Math.Clamp(u, 0f, all);
        float s = u < w ? u * u / (2f * w) : u > all - w ? all - w - (all - u) * (all - u) / (2f * w) : u - w * 0.5f;
        return EsRise * s / (all - w);
    }

    private string SetupEscalator(List<(int I, Transform T)> steps, Transform foot, Transform top, Func<Transform, Collider> colOf, Func<Transform, MeshRenderer> rendOf)
    {
        esOk = false;
        if (foot == null || top == null) return "escalator MISSING";
        if (steps.Count != EsN) return $"escalator with {steps.Count} steps, not {EsN}: it stands (an old bundle?)";
        esFoot = foot.position; esTop = top.position;
        foreach (var (i, t) in steps)
        {
            if (i < 0 || i >= EsN) return "escalator: its steps are misnumbered";
            esT[i] = t;
            var rb = new Rigidbody(t.gameObject.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            esRb[i] = rb;
            esOf.Add(rb.Pointer);
            esU[i] = i - 1;
            SubwayLoose(colOf(t), t);
            if (rendOf(t) is { } mr) blockBlood[t.Pointer] = new BlockBlood { Mr = mr };
        }
        esOk = true;
        esLevel = 0; esDir = 1; esAt = 0f;
        return $"escalator runs ({EsN} steps)";
    }

    private void DropEscalator()
    {
        for (int i = 0; i < EsN; i++) { if (esT[i] != null) blockBlood.Remove(esT[i].Pointer); esT[i] = null; esRb[i] = null; }
        esOf.Clear(); esIn.Clear(); esEaten.Clear();
        esOk = false; esNow = 0f;
    }

    private string EscalatorButton(int want)
    {
        if (!esOk) return "The escalator is broken";
        if (want == 2) { esDir = -esDir; return $"Escalator turned round: {(esDir > 0 ? "up" : "down")}{(esSt.Running ? "" : " (it is stopped)")}"; }
        if (want > 0)
        {
            if (!esSt.Running) { esSt.Running = true; return $"Escalator {(esDir > 0 ? "up" : "down")}, {EsWords[esLevel]}"; }
            esLevel = (esLevel + 1) % EsSpeeds.Length;
            return $"Escalator {(esDir > 0 ? "up" : "down")}, {EsWords[esLevel]}";
        }
        if (esSt.Running) { esSt.Running = false; return "Escalator stopped"; }
        if (sbBoard.CanTurn) return "The escalator is stopped already";      // (an older map's box has no button of its own for that)
        esDir = -esDir;
        return $"Escalator turned round: {(esDir > 0 ? "up" : "down")}";
    }

    private void StepEscalator(float dt, float now)
    {
        if (!esOk || esSt == null) return;
        esNow = Approach(esNow, esSt.Running ? esDir * EsSpeeds[esLevel] : 0f, dt * 1.6f);
        float speed = MathF.Abs(esNow);
        if (speed < 0.004f) return;
        float flat = esNow * 0.857f;                             // (what of it goes along the floor)
        esAt += flat * dt / EsD;
        if (esAt >= EsN) esAt -= EsN; else if (esAt < 0f) esAt += EsN;
        for (int i = 0; i < EsN; i++)
        {
            var t = esT[i]; var rb = esRb[i];
            if (t == null || t.WasCollected || rb == null) continue;
            float u = i + esAt;
            if (u >= EsN) u -= EsN;
            u -= 1f;
            var to = new UnityEngine.Vector3(EsXM, StepY(u), esFoot.z - EsD * (u + 0.5f));
            if (MathF.Abs(u - esU[i]) > 3f) { t.position = to; rb.position = to; }      // (round again, under the floor)
            else rb.MovePosition(to);
            esU[i] = u;
        }
        var mid = (esFoot + esTop) * 0.5f;
        if (now >= esHumAt)
        {
            esHumAt = now + 2.0f;
            var p = mid;
            if (CameraPos(out Vector3 cam)) { float f = Math.Clamp((esFoot.z - cam.z) / (esFoot.z - esTop.z), 0f, 1f); p = esFoot + (esTop - esFoot) * f; }
            HazSound(HazardSound.EscRun, p, 0.10f + 0.08f * esLevel, 14f, 0.85f + 0.22f * esLevel);
        }
        CarryPlayer(flat, dt, now);
        Comb(speed, dt, now);
    }

    // The player rides too: the game carries them on what they stand on if it takes our steps for such a thing; if not, we do
    private void CarryPlayer(float flat, float dt, float now)
    {
        if (player == null || player.WasCollected) return;
        Vector3 p = player.transform.position;
        if (p.x < EsX0 - 0.15f || p.x > EsX1 + 0.15f || p.z > esFoot.z + 0.1f || p.z < esTop.z - 0.1f) return;
        float u = (esFoot.z - p.z) / EsD - 0.5f, y = StepY(u);
        if (MathF.Abs(p.y - y) > 0.42f) return;
        try
        {
            var ride = player.RideBody1025();
            if (ride != null && esOf.Contains(ride.Pointer)) { esPlayerHow = "by the game"; esPlayerSL++; return; }
        }
        catch { }
        try
        {
            var cc = player.Controller;
            if (cc == null || !cc.enabled) return;
            float dz = -flat * dt, dy = StepY((esFoot.z - (p.z + dz)) / EsD - 0.5f) - y;
            cc.Move(new UnityEngine.Vector3(0f, Math.Max(dy, 0f), dz));
            esPlayerHow = "by us"; esPlayerSL++;
        }
        catch (Exception e) { esPlayerHow = $"not: {e.Message}"; }
    }

    // ======================================================================== the comb where the steps go under
    private void Comb(float speed, float dt, float now)
    {
        var nip = esNow > 0f ? esTop : esFoot;
        var t = new Vector3(0f, 0f, esNow > 0f ? -1f : 1f);         // the way the steps go there
        float pace = 0.7f + 0.5f * esLevel;
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest?.Body;
            if (ch == null || ((Vector3)ch.worldCenterOfMass - nip).magnitude > 2.0f) continue;
            int pulled = 0;
            foreach (var (z, rb, sh, piece) in PartsOwn(b))
            {
                if (esEaten.Contains(rb.Pointer)) continue;
                Vector3 c = rb.worldCenterOfMass;
                if (c.x < EsX0 - 0.1f || c.x > EsX1 + 0.1f || MathF.Abs(c.z - nip.z) > 0.6f || c.y > nip.y + 0.45f || c.y < nip.y - 0.4f) continue;
                esCarriedSL++;
                // its end that comes first, down where the teeth are
                Vector3 e = sh.ClosestPoint(new Vector3(c.x, nip.y - 0.02f, nip.z + t.z * 0.5f));
                float past = (e.z - nip.z) * t.z, over = e.y - nip.y;
                bool at = past > -0.06f && past < 0.10f && over < 0.085f;
                bool limb = !Trunkish(RegionOf(z));
                esIn.TryGetValue(rb.Pointer, out var had);
                bool held = had != null && had.T >= 0.12f;
                // the teeth pull at what comes near them, and don't let go of what they have
                if (limb && past > -0.30f && past < (held ? 0.32f : 0.16f) && over < (held ? 0.32f : 0.24f) && pulled < 2)
                {
                    pulled++;
                    var want = new Vector3(e.x, nip.y - 0.01f, nip.z + t.z * 0.02f) - e;
                    Vector3 pv = rb.linearVelocity;
                    Drive(rb, want * (held ? 260f : 90f) - pv * (held ? 12f : 5f), dt);
                    rb.WakeUp();
                    if (held) at = true;
                }
                if (!at) { if (esIn.TryGetValue(rb.Pointer, out var w)) { w.T = Math.Max(0f, w.T - dt); if (w.T <= 0f) esIn.Remove(rb.Pointer); } continue; }
                if (!esIn.TryGetValue(rb.Pointer, out var s)) esIn[rb.Pointer] = s = new CombIn { BiteAt = now + 0.9f / pace, Since = now };
                s.T += dt; s.Last = now;
                if (s.T < 0.12f) continue;
                if (CombHolds(b, z, rb, piece, s, e, nip, t, pace, dt, now)) return;                  // (cut: his pieces aren't what they were)
            }
        }
        if (esIn.Count > 300) esIn.Clear();
        if (esEaten.Count > 2000) esEaten.Clear();
    }

    private bool CombHolds(RagdollBody b, HitZone z, Rigidbody rb, bool piece, CombIn s, Vector3 e, Vector3 nip, Vector3 t, float pace, float dt, float now)
    {
        int id = b.Id;
        var region = RegionOf(z);
        bool trunk = Trunkish(region), head = region == BodyRegion.Head;
        // held by the teeth, drawn on in slowly, shaken
        Vector3 v = rb.linearVelocity;
        Drive(rb, (trunk ? new Vector3(-v.x * 6f, -6f, (t.z * 0.16f - v.z) * 26f) : default) + RandomDir() * 7f, dt);
        rb.WakeUp();
        if (s.CrunchAt <= 0f)
        {
            esCaughtSL++;
            if (Settings.DebugLog.Value && sbLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}{(piece ? " (a piece of it)" : "")} CAUGHT IN THE ESCALATOR'S TEETH at the {(esNow > 0f ? "top" : "foot")}");
        }
        var up = Unit(new Vector3(0f, 1f, 0f) + t * -0.5f);
        if (now >= s.CrunchAt)
        {
            s.CrunchAt = now + (0.38f + 0.2f * Rand()) / pace;
            HazSound(HazardSound.CombChew, e, 0.7f, 24f, (0.88f + 0.2f * Rand()) * (0.9f + 0.12f * esLevel));
            HeadBlood(e + up * 0.02f, up, 0.6f, 9, now);
            NoteBleeding(e);
            if (!piece && !head && PressK > 0f && s.Crushes < 4)
            {
                s.Crushes++;
                var inj = b.Injuries;
                float c = 0.12f + 0.15f * s.Crushes;
                if (inj != null) { NoteMachineCrush(inj.Pointer, z.Pointer, false, c, e, Vector3.up, true, 0.6f, 12000f); if (!trunk) NoteCrushOpen(inj.Pointer, z.Pointer, false, c, Vector3.up); }
            }
        }
        if (now < s.BiteAt) return false;
        s.BiteAt = now + (trunk ? 0.8f : head ? 0.9f : 0.62f) / pace;
        esBitesSL++;
        string how;
        bool cut = false;
        if (trunk)
        {
            // too thick for it: ripped open across, and after a while over it
            if (s.Rips < 4)
            {
                s.Rips++; esRipsSL++;
                bool g = !piece && SiteGash(b, z, e, Vector3.up, new Vector3(1f, 0f, 0f), 0.20f, 0.03f + 0.012f * s.Rips, "the escalator", now);
                how = g ? "ripped open across" : "only scraped";
                if (s.Rips == 3) { try { if (!b.Dead) b.Kill(); } catch { } }
            }
            else
            {
                foreach (var (_, q, _, _) in PartsOwn(b)) { q.AddForce(t * (1.6f + 0.8f * esLevel) + new Vector3(0f, 1.3f, 0f), ForceMode.VelocityChange); q.WakeUp(); }
                s.Rips = 1; esShovedSL++;
                how = "shoved over it";
            }
        }
        else if (head && !piece && HeadsK > 0f && !HeadOf(id).Off && GrindHead(b, id, e, t * -1f, 0.05f, now, out how, out bool broke, "the escalator"))
        {
            if (broke) { esHeadsSL++; cut = true; try { if (!b.Dead) b.Kill(); } catch { } }
        }
        else
        {
            Vector3 c = rb.worldCenterOfMass, n = c - e;
            float reach = n.magnitude;
            n = reach > 1e-3f ? n * (1f / reach) : t * -1f;
            float along = Dot(n, t * -1f);
            if (along < 0.45f) n = Unit(n + t * -(0.45f - along) * 1.2f);         // (lying across the teeth: still cut along them)
            const float slice = 0.075f;
            float size = 0.3f;
            foreach (var q in PartsOwn(b)) if (q.Rb.Pointer == rb.Pointer) { Vector3 x = q.Sh.bounds.size; size = Math.Max(x.x, Math.Max(x.y, x.z)); break; }
            if (reach < slice * 0.5f + 0.03f || size < slice + 0.05f || (++s.Bites > 4 && size < 0.3f))
            {
                CombTakes(b, z, rb);
                how = $"what was left of it ({size * 100f:0} cm) taken in"; cut = true;
            }
            else
            {
                string words = "";
                var p = e + n * slice;
                int made = Chop(b, rb, p, n, new Vector3(0f, -1f, 0f), 0.17f, true, false, ref words, 0.17f, true);
                if (made <= 0) made = Chop(b, rb, p, n, new Vector3(1f, 0f, 0f), 0.17f, false, true, ref words, 0.17f, true);
                int taken = 0;
                if (made > 0)
                {
                    cut = true;
                    ownChopAt = -9f; sawCutBody = b.Pointer; sawCutAt = now;       // (cut ends of ours on what stays)
                    var take = new List<Rigidbody>();
                    foreach (var (qz, q, _, _) in PartsOwn(b))
                    {
                        if (qz.Pointer != z.Pointer) continue;
                        Vector3 qc = q.worldCenterOfMass;
                        if (Dot(qc - p, n) < 0f && (qc - e).magnitude < 0.3f) take.Add(q);
                    }
                    foreach (var q in take) { CombTakes(b, z, q); taken++; }
                }
                else if (++s.Fails >= 3 && size < 0.27f) { CombTakes(b, z, rb); taken++; cut = true; }
                how = (made > 0 ? $"{slice * 100f:0} cm of it chewed off" : "not cut by the game") + $" ({words.Trim()}), {taken} piece(s) taken in";
            }
        }
        HeadBlood(e + up * 0.02f, up, 0.8f, cut ? 26 : 12, now);
        Route(e + new Vector3(0f, 0.02f, 0f) + t * 0.12f, cut ? 12f : 5f, 0f, 0.05f);
        GoreSound(cut ? GoreMix.Kind.Cave : GoreMix.Kind.Crunch, e, 0.7f, 0.95f + 0.1f * Rand());
        if (Settings.Gore(Settings.FleshChunks) > 0f)
            for (int i = 0; i < (cut ? 5 : 2); i++)
            {
                var bit = Throw(e + up * 0.04f + RandomDir() * 0.03f, (up * (0.8f + 1.4f * Rand()) + RandomDir() * 0.7f) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.004f + 0.008f * Rand(), i == 1 ? (byte)2 : (byte)0, b.Pointer, id, now);
                if (bit != null) bit.Quiet = true;
            }
        if (Settings.DebugLog.Value && sbLogs++ < 80) Plugin.L.LogInfo($"Sanguine: body {id}'s {z.name}{(piece ? " (a piece of it)" : "")} IN THE ESCALATOR'S TEETH ({now - s.Since:0.0} s): {how}");
        return true;
    }

    private void CombTakes(RagdollBody b, HitZone z, Rigidbody rb)
    {
        if (rb == null || !esEaten.Add(rb.Pointer)) return;
        KillIfVital(b, z, rb);
        var nip = esNow > 0f ? esTop : esFoot;
        PutPieceAway(rb, sbHold, nip + new Vector3(0f, -0.45f, esNow > 0f ? -0.4f : 0.4f), b);
        esTakenSL++;
    }

    private string EscalatorStatus()
    {
        if (!esOk) return "escalator NOT running";
        string s = $"escalator {(esSt?.Running == true ? $"{(esDir > 0 ? "up" : "down")} at {MathF.Abs(esNow):0.0} m/s" : "stopped")} (parts at its teeth {esCarriedSL} part-frames, caught {esCaughtSL}, bites {esBitesSL}, taken in {esTakenSL}, heads {esHeadsSL}, ripped open {esRipsSL}, shoved over {esShovedSL}; you carried {esPlayerSL} frames{(esPlayerHow.Length > 0 ? $" {esPlayerHow}" : "")})";
        esCarriedSL = esCaughtSL = esBitesSL = esTakenSL = esHeadsSL = esRipsSL = esShovedSL = esPlayerSL = 0;
        return s;
    }
}