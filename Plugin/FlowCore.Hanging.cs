using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Skin HangSwing off holes and peeled flaps as he is moved about (158; owner: "the skin that hangs off carls seems to instantly swap
/// from HangSwing to staying on him as hes moved"). The whole wound was made anew once he had been turned by 45 degrees, at most every
/// 1.2 s, and the new one simply took the old one's place. Now only what stands on him round the hole is worked out again, beside the
/// game, as soon as he has been turned by ~9 degrees (FleshOpen.Turned: point for point the same as before), and its points swing
/// over to where they belong now, each on a soft spring.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class HangSwing
    {
        public Vector3[] P, N, V, To, ToN;                   // where its points are, how fast they go; where they belong
        public readonly List<int> Moves = new();
        public Il2CppStructArray<UnityEngine.Vector3> Pi, Ni;
        public List<Vector3> Tips;
        public bool Going;
    }
    private int turnsSinceLog, turnsNotSinceLog, turnsGoing;
    private float hangFarthest;

    private void HangSkins(float now, float dt)
    {
        turnsGoing = 0;
        foreach (var o in opens) if (o.Turn != null && !o.Turn.IsCompleted) turnsGoing++;
        foreach (var o in opens)
        {
            var r = o.Rim;
            if (o.Turn != null && o.Turn.IsCompleted)
            {
                var t = o.Turn;
                o.Turn = null;
                if (t.IsFaulted) turnsNotSinceLog++;
                else if (r != null && o.TurnOf == r && o.Made != null && o.Work == null && t.Result != null) { NoteDraped(o.Made); if (SwingTo(r, t.Result)) turnsSinceLog++; else { turnsNotSinceLog++; if (o.Pulled) { o.Hold = true; o.DueAt = Math.Min(o.DueAt, Math.Max(now, o.MadeAt + 0.4f)); } } o.Made.Down = o.TurnDown; }      // (169: a flap that was rolled up and hangs now, or the other way round: made anew)
            }
            if (r == null) continue;
            if (r.Hang != null && r.Hang.Going) SwingOn(r, dt);
            if (o.Turn != null || o.Work != null || o.Made == null || !o.Made.Hangs || o.Bone == null || r.Opening || now < o.TurnAt || turnsGoing >= 3) continue;
            Vector3 down = Unit(o.Bone.InverseTransformDirection(new Vector3(0f, -1f, 0f)));
            // (170: loose skin that lies on him: also when he has moved a limb under it)
            bool moved = false;
            if (o.Kind == 8 && now >= o.PoseNext) { o.PoseNext = now + 0.12f; moved = LimbsMoved(o, false); }
            if (!IsFiniteV(down) || (Dot(down, o.Made.Down) > 0.988f && !moved)) continue;
            o.TurnAt = now + 0.06f;
            o.TurnOf = r;
            o.TurnDown = down;
            var f = o.Made;
            bool ribs = o.MadeRibs;
            int bones = o.MadeBones;
            float seed = o.MadeSeed, hard = o.MadeHard;
            turnsGoing++;
            Func<FleshOpen.BodyNow> pose = null;
            if (o.Kind == 8) { var ix = o.OthersIx; pose = PoseNow(o, () => ix); LimbsMoved(o, true); }
            o.Turn = Task.Run(() => f.Turned(down, ribs, bones, seed, hard, pose));
        }
    }

    private static HangSwing HangOf(TornRim r)
    {
        var h = r.Hang;
        if (h != null) return h;
        int n = r.Part.P.Count;
        h = new HangSwing { P = r.Part.P.ToArray(), N = r.Part.N.ToArray(), V = new Vector3[n], Pi = new Il2CppStructArray<UnityEngine.Vector3>(n), Ni = new Il2CppStructArray<UnityEngine.Vector3>(n) };
        RawArraysOk(h.Pi);
        h.To = h.P; h.ToN = h.N;
        return r.Hang = h;
    }

    // false: not point for point the same (it stays as it was)
    private bool SwingTo(TornRim r, TornHead.Part to)
    {
        if (r.Part == null || r.Mesh == null || to.P.Count != r.Part.P.Count || to.T.Count != r.Part.T.Count) return false;
        var h = HangOf(r);
        h.To = to.P.ToArray(); h.ToN = to.N.ToArray();
        h.Tips = to.Tips;
        // (170: how freely each point swings: not where it lies on him)
        bool other = false;
        for (int i = 0; i < to.Uv2.Count && !other; i++) other = MathF.Abs(to.Uv2[i].x - r.Part.Uv2[i].x) > 0.02f;
        if (other)
        {
            for (int i = 0; i < to.Uv2.Count; i++) r.Part.Uv2[i] = to.Uv2[i];
            r.Mesh.uv2 = to.Uv2.ToArray().Il();
        }
        h.Moves.Clear();
        for (int i = 0; i < h.To.Length; i++)
        {
            if (!IsFiniteV(h.To[i])) { h.To[i] = h.P[i]; h.ToN[i] = h.N[i]; }
            float d = (h.To[i] - h.P[i]).sqrMagnitude;
            if (d > 1e-8f || h.V[i].sqrMagnitude > 1e-6f || (h.ToN[i] - h.N[i]).sqrMagnitude > 1e-3f) h.Moves.Add(i);
            if (d > hangFarthest * hangFarthest) hangFarthest = MathF.Sqrt(d);
        }
        h.Going = h.Moves.Count > 0;
        return true;
    }

    private static void SwingOn(TornRim r, float dt)
    {
        var h = r.Hang;
        if (r.Mesh == null) { h.Going = false; return; }
        if (dt <= 0f) return;
        float left = Math.Min(dt, 0.1f), far = 0f, turn = 1f - MathF.Exp(-12f * left);
        int steps = Math.Max(1, (int)MathF.Ceiling(left / 0.012f));
        float s = left / steps;
        foreach (int i in h.Moves)
        {
            Vector3 p = h.P[i], v = h.V[i], to = h.To[i];
            for (int k = 0; k < steps; k++) { v += ((to - p) * 110f - v * 13f) * s; p += v * s; }
            h.P[i] = p; h.V[i] = v;
            h.N[i] += (h.ToN[i] - h.N[i]) * turn;
            far = Math.Max(far, Math.Max((to - p).sqrMagnitude, v.sqrMagnitude * 0.004f));
        }
        if (far < 4e-8f)
        {
            // (there)
            h.Going = false;
            foreach (int i in h.Moves) { h.P[i] = h.To[i]; h.N[i] = h.ToN[i]; h.V[i] = default; }
            h.Moves.Clear();
        }
        CopyIn(h.P, h.Pi, h.P.Length);
        CopyIn(h.N, h.Ni, h.N.Length);
        r.Mesh.vertices = h.Pi;
        r.Mesh.normals = h.Ni;
        if (!h.Going)
        {
            for (int i = 0; i < h.P.Length; i++) { r.Part.P[i] = h.P[i]; r.Part.N[i] = h.N[i]; }
            if (h.Tips != null) r.Tips = new List<Vector3>(h.Tips);
        }
    }

    // the same hole made anew (the game's dent changed a little, shot again): what hung off it goes on from where it hung, if it can
    private void CarryHanging(TornRim r, TornRim was)
    {
        if (r.Burn || r.Caved || was.Part == null || r.Part == null || was.Part.P.Count != r.Part.P.Count || was.Part.T.Count != r.Part.T.Count || was.Bone != r.Bone) return;
        Vector3[] from = was.Hang != null ? (Vector3[])was.Hang.P.Clone() : was.Part.P.ToArray(), fromN = was.Hang != null ? was.Hang.N : was.Part.N.ToArray();
        var h = HangOf(r);
        // (171: as it was drawn: a held flap goes with the hand by how loose it is)
        Vector3 with = was.HeldAt != null && was.S.sqrMagnitude > 1e-8f ? was.Bone.InverseTransformDirection(was.S) : default;
        if (was.HeldAt != null) { r.S = r.Shown = default; r.Sv = default; }
        h.To = h.P; h.ToN = h.N;
        h.P = (Vector3[])h.P.Clone(); h.N = (Vector3[])h.N.Clone();
        for (int i = 0; i < h.P.Length; i++)
        {
            if (was.HeldAt != null) from[i] += with * was.Part.Uv2[i].x;
            float d = (from[i] - h.To[i]).sqrMagnitude;
            if (d < 1e-8f || d > 0.09f) continue;
            h.P[i] = from[i]; h.N[i] = fromN[i];
            if (was.Hang != null) h.V[i] = was.Hang.V[i];
            h.Moves.Add(i);
        }
        h.Going = h.Moves.Count > 0;
    }

    private string HangStatus()
    {
        string s = $"skin HangSwing off them swung over {turnsSinceLog}x as he was turned (farthest {hangFarthest * 100f:0.0} cm; not {turnsNotSinceLog}x); {DrapeStatus()}; {SkinStatus()}";
        turnsSinceLog = turnsNotSinceLog = 0; hangFarthest = 0f;
        return s;
    }
}