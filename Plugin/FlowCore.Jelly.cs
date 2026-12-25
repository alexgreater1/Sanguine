using System;
using System.Collections.Generic;
using System.Threading;
using ImpactLab;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Jelly brain (0.6.4, owner's idea: "jelly brain matter after repeated or strong shots"). Shots shake his brain to a
/// soft mass: a strong one, or the third weaker one, throws blobs of it out of the wounds and squeezes one slowly out
/// of the biggest; a head broken open spills the rest, some of it sliding out of the open skull.
///
/// A blob is a small organ (FlowCore.Organs.cs: Gut with Jelly set, so it can be picked up, kicked, shot, mopped and
/// rinsed, smears, and goes with its body), much softer than those, with shapes of its own (OrganShapes.Jelly), a wobble
/// in the shader, and sticky: it clings to what it hits for some seconds (SoftBody.Cling), then slides down and drops.
/// </summary>
internal sealed partial class FlowCore
{
    private const int JellyKept = 40;      // (106: 28; more of it when his head and brain go: owner)
    private readonly OrganShape[] jellyShapes = new OrganShape[OrganShapes.Jellies];
    private readonly Mesh[] jellyMeshes = new Mesh[OrganShapes.Jellies];
    private Thread jellyThread;
    private volatile string jellyError;
    private bool jellyReady;
    private int jellyLogs, jellyOutSinceLog, jellyOozedSinceLog, jellyClungSinceLog;

    private static float JellyK => Math.Clamp(Settings.Gore(Settings.JellyBrain), 0f, 3f);
    private bool JellyOn => jellyReady && JellyK > 0f && organMat != null && !organsBroken;

    // its shapes, worked out once on a thread of their own
    private void ShapeJelly()
    {
        if (jellyReady || jellyError != null && jellyThread == null) return;
        if (jellyThread == null)
        {
            jellyThread = new Thread(() =>
            {
                try { for (int i = 0; i < jellyShapes.Length; i++) Volatile.Write(ref jellyShapes[i], OrganShapes.Jelly(i)); }
                catch (Exception e) { jellyError = e.Message; }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Sanguine jelly shapes" };
            jellyThread.Start();
            return;
        }
        if (jellyError != null)
        {
            jellyThread = null;
            Plugin.L.LogWarning("Sanguine: no jelly brain, its shapes failed: " + jellyError);
            return;
        }
        for (int i = 0; i < jellyShapes.Length; i++)
        {
            if (jellyMeshes[i] != null) continue;
            var s = Volatile.Read(ref jellyShapes[i]);
            if (s == null) return;
            jellyMeshes[i] = OrganMesh(s);
            jellyReady = i == jellyShapes.Length - 1;
            return;                                          // one a frame
        }
    }

    private Gut NewJelly(IntPtr body, int id, int i, float now)
    {
        var s = jellyShapes[i];
        var b = new SoftBody(s.Points, s.PointR) { Skin = s.Skin };
        // (the smaller the quicker, else its own weight presses it flat; it goes on wobbling for a while)
        b.Spring = (8.6f + 1.2f * Rand()) * MathF.Sqrt(0.034f / s.Radius);
        b.Damp = 4.5f;
        b.Give = 0.42f;
        b.Sink = 0.4f;
        b.Reach = s.Radius * 0.55f;
        b.Most = 0.45f;
        b.Grip = 0.6f;
        b.Stick = 20f;
        return new Gut
        {
            Kind = OrganKind.Brain, Jelly = true, Slot = i, Own = s, B = b, Body = body, Id = id, Radius = s.Radius, Born = now, FreeAt = now, TouchedAt = now - 1f, LookAt = now + 1f,
            Seed = 20f * Rand(), Coat = 0.30f + 0.55f * Rand(), Bleed = 2.5f + 3f * Rand(), Dirty = true
        };
    }

    private void SetDown(SoftBody b, Vector3 p, Vector3 v, float spin)
    {
        var ay = RandomDir();
        var ax = Unit(MathF.Abs(ay.y) < 0.9f ? Cross(ay, Vector3.up) : Cross(ay, Vector3.right));
        b.Place(p, ax, ay, Cross(ax, ay), v);
        var w = RandomDir() * spin;
        for (int i = 0; i < b.N; i++) b.V[i] = b.V[i] + Cross(w, b.X[i] - p);
    }

    // a blob thrown
    private void JellyAt(IntPtr body, int id, int i, Vector3 p, Vector3 v, float now)
    {
        if (!JellyOn || !IsFiniteV(p) || !IsFiniteV(v)) return;
        var g = NewJelly(body, id, Math.Clamp(i, 0, jellyShapes.Length - 1), now);
        SetDown(g.B, p, v, 9f * Rand());
        ShowGut(g, jellyMeshes[g.Slot]);
        jellyOutSinceLog++;
    }

    // .. or squeezed out of a hole (its middle p, out of it n, how wide: m), on a part it goes about with
    private bool JellyOoze(IntPtr body, int id, Transform part, Vector3 p, Vector3 n, float hole, float push, int i, float now)
    {
        if (!JellyOn || part == null || !IsFiniteV(p) || !(n.sqrMagnitude > 0.5f)) return false;
        var g = NewJelly(body, id, Math.Clamp(i, 0, jellyShapes.Length - 1), now);
        g.InWound = true;
        g.Hole = g.DrawHole = hole;
        g.Push = push;
        g.PushAt = now;
        g.P = p;
        g.N = Unit(n);
        g.T = Unit(MathF.Abs(n.y) < 0.9f ? Cross(g.N, Vector3.up) : Cross(g.N, Vector3.right));
        Hang(g, part);
        var b = g.B;
        SetDown(b, p - g.N * (g.Radius * 0.85f), Vector3.zero, 0f);
        b.RingP = p; b.RingN = g.N; b.RingR = hole; b.RingC = 0.088f; b.RingPush = push;
        ShowGut(g, jellyMeshes[g.Slot]);
        jellyOozedSinceLog++;
        return true;
    }

    private bool OozesNow(int id) { foreach (var g in guts) if (g.Jelly && g.Id == id && g.InWound) return true; return false; }

    // his head was shot (burstBuf: the wounds), and holds
    private void JellyFromShot(RagdollBody b, int id, HeadState h, float cc, float now)
    {
        h.Shots++;
        h.Cc += cc;
        if (!JellyOn) return;
        bool strong = cc >= 26f;
        if (!strong && !(h.Shots >= 3 && h.Cc >= 28f)) return;
        if (h.Done == 0 && InsidesOf(id, out _).Has(OrganKind.Brain)) return;            // (it came out whole)
        float k = JellyK;
        int left = (int)((h.Done > 0 ? 22f : 12f) * k) - h.Jelly;
        if (left <= 0) return;
        // the wound it comes out of: an exit rather than where the shot went in
        int at = -1;
        for (int i = 0; i < burstBuf.Count; i++)
        {
            var w = burstBuf[i];
            if (w.Head && (at < 0 || w.Cc * (w.Exit ? 2.5f : 1f) > burstBuf[at].Cc * (burstBuf[at].Exit ? 2.5f : 1f))) at = i;
        }
        if (at < 0) return;
        var o = burstBuf[at];
        int many = Math.Min(left, (int)(((strong ? 1.4f : 0.8f) + Math.Min(cc / 60f, 2f)) * k * (0.6f + 0.8f * Rand()) + 0.4f));
        for (int i = 0; i < many; i++)
        {
            var v = Unit(o.N + RandomDir() * 0.45f) * ((o.Exit ? 0.9f : 0.5f) + (o.Exit ? 2.2f : 1.3f) * Rand()) + Vector3.up * (0.3f + 0.5f * Rand());
            JellyAt(b.Pointer, id, 3 + rng.Next(3) - (strong && Rand() < 0.3f ? 1 : 0), o.P + o.N * 0.03f, v, now);
        }
        bool oozes = false;
        var head = b.Head;
        if (head != null && !OozesNow(id) && (h.Jelly == 0 || Rand() < 0.6f))
        {
            float r = MathF.Pow(o.Cc * 1e-6f / 2.09f, 1f / 3f);
            oozes = JellyOoze(b.Pointer, id, head.transform, o.P + o.N * 0.002f, o.N, Math.Clamp(r * 0.75f, 0.010f, 0.026f), 0.035f + 0.03f * Rand(), strong ? 1 + rng.Next(2) : 2 + rng.Next(2), now);
            if (oozes) many++;
        }
        h.Jelly += many;
        if (many > 0) GoreSound(GoreMix.Kind.Squish, o.P, 0.7f);
        if (Settings.DebugLog.Value && jellyLogs++ < 40)
            Plugin.L.LogInfo($"Sanguine: body {id}: shot {h.Shots} to the head ({cc:0.#} cc): {many} blobs of jelly brain out of {(o.Exit ? "the exit" : "the wound")}{(oozes ? ", one of them oozing" : "")} ({h.Jelly} so far)");
    }

    // blobs all ways
    private void JellySpill(IntPtr body, int id, Vector3 at, Vector3 dir, int many, float wide, float hard, float now)
    {
        if (!JellyOn) return;
        float far = Math.Clamp(Settings.FleshChunkThrow.Value, 0f, 2f);
        for (int i = 0; i < many; i++)
        {
            var side = RandomDir();
            var v = (dir * (0.5f + 1.7f * Rand()) + side * wide + Vector3.up * (0.4f + 0.9f * Rand())) * ((0.75f + 0.45f * hard) * far);
            JellyAt(body, id, rng.Next(OrganShapes.Jellies), at + side * 0.045f, v, now);
        }
    }

    // his head breaks open: what is left of it flies, and some slides out of the open skull later (JellyFromStump)
    private void JellyBurst(RagdollBody b, int id, HeadState h, Vector3 hc, Vector3 up, Vector3 way, bool burst, bool had, float hard, float now)
    {
        float k = JellyK;
        // (106: ~1.7x when the brain goes with it in bits, owner: "when his head is destroyed and his brain is too, there should be more brain matter")
        int many = Math.Min((int)((had ? burst ? 12f : 9f : 1.5f) * k * (0.8f + 0.4f * Rand()) + 0.5f), 22);
        JellySpill(b.Pointer, id, hc + up * 0.05f, way, many, burst ? 1.3f : 0.7f, hard, now);
        h.StumpJelly = had ? (int)((burst ? 4f : 3f) * Math.Min(k, 2f) + Rand()) : 0;
        h.Jelly += many;
    }

    // p, n: the flat cut the torn rim stands on, in the space of the bone that carries it
    private void JellyFromStump(int id, IntPtr body, Transform bone, Vector3 p, Vector3 n, float now)
    {
        if (!headStates.TryGetValue(id, out var h) || h.StumpJelly <= 0) return;
        int many = h.StumpJelly;
        h.StumpJelly = 0;
        Vector3 at = bone.TransformPoint(p), o = Unit(bone.TransformDirection(n)), t = Unit(MathF.Abs(o.y) < 0.9f ? Cross(o, Vector3.up) : Cross(o, Vector3.right)), u = Cross(o, t);
        float turn = 6.283f * Rand();
        for (int i = 0; i < many; i++)
        {
            float a = turn + 6.283f * i / many, r = many > 1 ? 0.030f + 0.012f * Rand() : 0f;
            if (JellyOoze(body, id, bone, at + (t * MathF.Cos(a) + u * MathF.Sin(a)) * r + o * 0.002f, o, 0.030f + 0.008f * Rand(), 0.03f + 0.07f * Rand(), i == 0 ? 0 : 1 + rng.Next(3), now)) h.Jelly++;
        }
    }

    // each frame, before it moves: how hard it sticks
    private void StickJelly(Gut g, float now)
    {
        var b = g.B;
        if (g.InWound || b.Held) { b.Cling = 0f; b.Restless = g.Jig > 0.04f; g.StuckAt = 0f; return; }
        bool touches = b.Touching > 0;
        float up = g.QR > 0f ? g.QN.y : 0f;
        if (touches && g.StuckAt <= 0f)
        {
            g.StuckAt = now;
            g.Cling0 = 18f + 16f * Rand();                   // (with its grip, over ~16 holds it on a wall)
            g.ClingT = 3.5f + 7f * Rand();
            if (g.QR > 0f && up < 0.5f) jellyClungSinceLog++;
        }
        float hold = g.StuckAt <= 0f ? 26f : g.Cling0 * MathF.Exp(-(now - g.StuckAt) / g.ClingT);
        b.Cling = touches && up > 0.6f ? 1f : hold < 4f ? 0f : hold;
        b.Restless = (touches && up < 0.5f) || g.Jig > 0.04f;
    }

    // .. and after: what shakes it sets its surface wobbling
    private static void WobbleJelly(Gut g, float dt)
    {
        float hit = (g.B.Speed - g.SpeedWas).magnitude;
        g.SpeedWas = g.B.Speed;
        g.Jig = Math.Min(1f, g.Jig * MathF.Exp(-2.6f * dt) + Math.Max(0f, hit - 11f * dt) * 0.35f);
    }

    // shot or blown apart: into smaller ones
    private void BreakJelly(Gut g, Vector3 dir, float k, float now)
    {
        int at = guts.IndexOf(g);
        if (at < 0) return;
        var b = g.B;
        Vector3 c = b.C, v = g.InWound ? g.Vel : b.Speed;
        int slot = g.Slot;
        IntPtr body = g.Body;
        int id = g.Id;
        DropGut(at);
        gutsBurstSinceLog++;
        for (int i = 0; slot < 4 && i < 2; i++) JellyAt(body, id, Math.Min(slot + 2, OrganShapes.Jellies - 1), c + RandomDir() * 0.012f, v * 0.5f + (dir * (0.5f + Rand()) + RandomDir() * 0.8f + Vector3.up * 0.7f) * k, now);
        for (int i = 0; i < 3; i++) Throw(c, v * 0.5f + (dir * Rand() + RandomDir() + Vector3.up * 0.6f) * k, 0.005f + 0.005f * Rand(), 1, body, id, now);
        for (int i = 0; i < 7 && FlyBudget(); i++)
            Droplets.Launch(c + RandomDir() * 0.01f, (RandomDir() + dir * 0.6f + Vector3.up * 0.3f) * ((0.6f + 1.6f * Rand()) * k), 0.0015f + 0.002f * Rand(), BloodDroplets.Kind.Spray, 0.04f + 0.08f * Rand());
        GoreSound(GoreMix.Kind.Squish, c, 0.8f, 1.1f);
    }

    // the oldest go
    private void KeepJelly()
    {
        int n = 0, most = (int)(JellyKept * Math.Max(1f, Math.Min(JellyK, 2f)));
        foreach (var g in guts) if (g.Jelly) n++;
        for (int i = 0; n > most && i < guts.Count;)
        {
            if (!guts[i].Jelly || guts[i].B.Held) { i++; continue; }
            DropGut(i);
            n--;
        }
    }
    private int JellyNow { get { int n = 0; foreach (var g in guts) if (g.Jelly) n++; return n; } }

    private string JellyStatus()
    {
        string s = jellyError != null ? "jelly brain can't run" : $"jelly brain {JellyNow} (thrown {jellyOutSinceLog}, oozed {jellyOozedSinceLog}, stuck to walls {jellyClungSinceLog}{(jellyReady || JellyK <= 0f ? "" : "; shapes not ready")})";
        jellyOutSinceLog = jellyOozedSinceLog = jellyClungSinceLog = 0;
        return s;
    }
}
