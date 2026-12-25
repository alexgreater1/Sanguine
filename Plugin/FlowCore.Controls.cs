using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (163) What the maps' machines are worked with (owner: the bright yellow boxes should be "more immersive"): levers, turned handles, keys, sticks, paddles, buttons, laid out by
/// UnityProject/Assets/SanguineMaps/Editor/Controls.cs and found by name here for the steel works, the building site and the subway:
///   "Switch NAME on / off / flip / turn" = a box collider with the game's own MachineButton put on it (so the game's grab presses it as it presses the game's machines); flip = one thing
///        that both starts and stops, turn = the other way round. Its child "Cap" is pushed in by the game; "Over" = how it stands while the machine runs; "Spring" = how far it
///        goes when pressed, and comes back.
///   "Lamp NAME" lights while it runs (its own dim glow x 64; with a child "Flash" it flashes); "Needle NAME" = a dial, up towards its "Over" with the machine's load.
/// Several may have the same name (a stop at each end). The yellow boxes of an older maps download ("Switch X on" / "off") work as before.
/// </summary>
internal sealed partial class FlowCore
{
    private enum Does { On, Off, Flip, Turn }
    private sealed class Control
    {
        public Station S;
        public Does What;
        public Transform T;
        public MachineButton B;
        public int Seen;
        public bool Pending, Turns, Springs;
        public Quaternion Rest, Over;
        public float K, Flick = -9f;
    }
    private sealed class Dial { public Station S; public Transform T; public Quaternion Rest, Over; public float K, Want, At; }
    private sealed class ControlBoard
    {
        public readonly List<Station> Stations = new();
        public readonly List<Control> All = new();
        public readonly List<Dial> Dials = new();
        public readonly Dictionary<IntPtr, Control> Cols = new();
        public bool Ok, CanTurn;
        public int PressedSL, OwnSL;
        public string How = "none";
        public Station Of(string n) { foreach (var s in Stations) if (s.Name == n) return s; return null; }
        public string Status() { string s = $"switched {PressedSL}x{(OwnSL > 0 ? $" (by a ray of ours {OwnSL}x)" : "")}"; PressedSL = OwnSL = 0; return s; }
        public void Clear()
        {
            // (switched off and on again in the menu the map is still there: back to how it was built)
            foreach (var c in All) if (c.Turns) try { if (c.T != null && !c.T.WasCollected) c.T.localRotation = c.Rest; } catch { }
            foreach (var d in Dials) try { if (d.T != null && !d.T.WasCollected) d.T.localRotation = d.Rest; } catch { }
            foreach (var s in Stations) LampTo(s, false);
            Stations.Clear(); All.Clear(); Dials.Clear(); Cols.Clear(); Ok = CanTurn = false; How = "none";
        }
    }
    private void ReadControls(ControlBoard bd, Transform root)
    {
        bd.Clear();
        var sw = new List<(string N, Does D, Transform T)>();
        var lamps = new List<(string N, Transform T)>();
        void Walk(Transform t, int depth)
        {
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm.StartsWith("Switch "))
                {
                    int k = nm.LastIndexOf(' ');
                    if (k <= 7) continue;
                    string how = nm.Substring(k + 1), of = nm.Substring(7, k - 7);
                    if (how == "on") sw.Add((of, Does.On, c));
                    else if (how == "off") sw.Add((of, Does.Off, c));
                    else if (how == "flip") sw.Add((of, Does.Flip, c));
                    else if (how == "turn") { sw.Add((of, Does.Turn, c)); bd.CanTurn = true; }
                    continue;
                }
                if (nm.StartsWith("Lamp ")) { lamps.Add((nm.Substring(5), c)); continue; }
                if (nm.StartsWith("Needle "))
                {
                    var o = c.Find("Over");
                    if (o != null) { var d = new Dial { T = c, Rest = c.localRotation }; d.Over = d.Rest * o.localRotation; d.S = Station0(nm.Substring(7)); bd.Dials.Add(d); }
                    continue;
                }
                if (nm == "Hazard parts") continue;
                if (depth < 7) Walk(c, depth + 1);
            }
        }
        Station Station0(string n)
        {
            var s = bd.Of(n);
            if (s == null) { s = new Station { Name = n }; bd.Stations.Add(s); }
            return s;
        }
        Walk(root, 0);

        // their colliders and the lamps' renderers (no GetComponent in this game: listed, matched by their object). hold: a wrapper let go of may come back at another
        // address, so those compared are all kept till the end
        var hold = new List<GameObject>();
        IntPtr Obj(GameObject g) { hold.Add(g); return g.Pointer; }
        var had = ButtonsThere(hold);
        var want = new Dictionary<IntPtr, Control>();
        int fails = 0;
        string why = "";
        foreach (var (n, d, t) in sw)
        {
            var c = new Control { S = Station0(n), What = d, T = t };
            c.S.On ??= t;
            var over = t.Find("Over");
            var spring = over == null ? t.Find("Spring") : null;
            if (over != null || spring != null) { c.Turns = true; c.Springs = over == null; c.Rest = t.localRotation; c.Over = c.Rest * (over ?? spring).localRotation; }
            IntPtr go = Obj(t.gameObject);
            want[go] = c;
            try
            {
                var mb = ButtonOn(t, had);
                c.B = mb;
                c.Seen = mb.Presses;
            }
            catch (Exception e) { fails++; why = e.Message; }
            bd.All.Add(c);
        }
        try
        {
            var all = Object.FindObjectsByType(Il2CppType.Of<BoxCollider>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; all != null && i < all.Length; i++) { if (all[i] == null) continue; var col = new Collider(all[i].Pointer); if (want.TryGetValue(Obj(col.gameObject), out var c)) bd.Cols[col.Pointer] = c; }
        }
        catch { }
        try
        {
            var wantR = new Dictionary<IntPtr, (string N, Transform T)>();
            foreach (var l in lamps) if (bd.Of(l.N) != null) wantR[Obj(l.T.gameObject)] = l;
            var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; rs != null && i < rs.Length; i++)
            {
                if (rs[i] == null) continue;
                var r = new MeshRenderer(rs[i].Pointer);
                if (!wantR.TryGetValue(Obj(r.gameObject), out var l)) continue;
                var s = bd.Of(l.N);
                if (s.Lamp != null) continue;
                try { s.Lamp = r.material; s.Lamp0 = s.Lamp.GetColor("_EmissionColor"); s.Flash = l.T.Find("Flash") != null; } catch { s.Lamp = null; }
            }
        }
        catch { }
        GC.KeepAlive(hold);
        bd.Ok = sw.Count > 0 && fails == 0;
        int turned = 0;
        foreach (var c in bd.All) if (c.Turns) turned++;
        bd.How = $"controls {bd.All.Count} for {bd.Stations.Count} machines ({(turned > 0 ? $"levers, handles, keys {turned}, dials {bd.Dials.Count}; " : "the old yellow boxes; ")}{(bd.Ok ? "the game's own buttons on them" : $"pressed by a ray of ours: {fails} of the game's buttons couldn't be made: {why}")})";
    }

    /// <summary>The game's buttons that are there already. (The machines switched off and on again in the menu: those put on them the first time are still on them; a second one
    /// would never be pressed.) hold: keeps what is compared where it is.</summary>
    private static Dictionary<IntPtr, MachineButton> ButtonsThere(List<GameObject> hold)
    {
        var had = new Dictionary<IntPtr, MachineButton>();
        try
        {
            var bs = Object.FindObjectsByType(Il2CppType.Of<MachineButton>(), FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; bs != null && i < bs.Length; i++) { if (bs[i] == null) continue; var b = new MachineButton(bs[i].Pointer); var g = b.gameObject; hold.Add(g); had[g.Pointer] = b; }
        }
        catch { }
        return had;
    }
    private static MachineButton ButtonOn(Transform t, Dictionary<IntPtr, MachineButton> had)
    {
        var go = t.gameObject;
        if (!had.TryGetValue(go.Pointer, out var mb))
        {
            mb = new MachineButton(go.AddComponent(Il2CppType.Of<MachineButton>()).Pointer);
            var cap = t.Find("Cap");
            if (cap != null) { mb.Cap = cap; mb.Rest = cap.localPosition; }
        }
        mb.Local = true;
        mb.PushedAt = -1f;
        return mb;
    }

    /// <summary>Those pressed since the last frame (press: machine, 1 start / -1 stop / 2 turn round, by what), and what of them moves.</summary>
    private void StepControls(ControlBoard bd, float dt, float now, Action<Station, int, string> press)
    {
        for (int i = 0; i < bd.All.Count; i++)
        {
            var c = bd.All[i];
            if (c.T == null || c.T.WasCollected) continue;
            bool hit = c.Pending;
            string by = hit ? ", a ray of ours" : "";
            c.Pending = false;
            if (bd.Ok) try { if (c.B != null && !c.B.WasCollected) { int p = c.B.Presses; if (p > c.Seen) { c.Seen = p; hit = true; by = ""; } } } catch { }
            if (hit)
            {
                c.Flick = now;
                bd.PressedSL++;
                c.S.Switched++;
                int want = c.What switch { Does.On => 1, Does.Off => -1, Does.Turn => 2, _ => c.S.Running ? -1 : 1 };
                bool lever = c.Turns && !c.Springs;
                HazSound(HazardSound.Switch, (Vector3)c.T.position, lever ? 0.6f : 0.42f, 12f, lever ? (want > 0 ? 0.62f : 0.55f) : c.Springs ? 1.3f : want > 0 ? 1f : 0.9f);
                press(c.S, want, (lever ? "its lever" : want == 2 ? "its button for the other way round" : c.Springs ? "its key, stick or paddle" : want > 0 ? "its green button" : "its red button") + by);
                if (bd.All.Count == 0) return;
            }
            if (!c.Turns) continue;
            float to = c.Springs ? (now - c.Flick < 0.2f ? 1f : 0f) : c.S.Running ? 1f : 0f;
            if (c.K == to) continue;
            c.K = Approach(c.K, to, dt * (c.Springs ? 8f : 4.2f));
            c.T.localRotation = Quaternion.Slerp(c.Rest, c.Over, c.K * c.K * (3f - 2f * c.K));
        }
        foreach (var d in bd.Dials)
        {
            if (d.T == null || d.T.WasCollected) continue;
            // (it swings about its load while the machine runs, kicks up as it starts)
            if (now >= d.At || now < d.At - 5f) { d.At = now + 0.12f + 0.35f * Rand(); d.Want = d.S.Running ? (d.K < 0.2f ? 0.92f : 0.46f + 0.22f * Rand()) : 0f; }
            if (MathF.Abs(d.Want - d.K) < 0.002f) continue;
            d.K += (d.Want - d.K) * MathF.Min(1f, dt * 6f);
            d.T.localRotation = Quaternion.Slerp(d.Rest, d.Over, Math.Clamp(d.K, 0f, 1f));
        }
        foreach (var s in bd.Stations) if (s.Flash && s.Shown >= 0) { bool lit = (s.Lit ?? s.Running) && now % 0.86f < 0.42f; if (s.Shown != (lit ? 1 : 0)) LampTo(s, lit); }
    }

    /// <summary>A ray of ours from the grab, when the game's MachineButton couldn't be put on them (GameHooks.GrabPrefix).</summary>
    private void PressBoard(ControlBoard bd)
    {
        if (bd.Ok || bd.Cols.Count == 0 || viewCam == null) return;
        try
        {
            var t = viewCam.transform;
            if (!Physics.Raycast(t.position, t.forward, out RaycastHit hit, 4f, unchecked((int)0xFFFFFDFB), QueryTriggerInteraction.Ignore)) return;
            var c = hit.collider;
            if (c != null && bd.Cols.TryGetValue(c.Pointer, out var sw)) { sw.Pending = true; bd.OwnSL++; }
        }
        catch { }
    }

    private static void ShowLamp(Station s) => LampTo(s, s.Lit ?? s.Running);
    private static void LampTo(Station s, bool lit)
    {
        if (s.Lamp == null) return;
        s.Shown = lit ? 1 : 0;
        try { s.Lamp.SetColor("_EmissionColor", lit ? new Color(s.Lamp0.r * 64f, s.Lamp0.g * 64f, s.Lamp0.b * 64f, 1f) : s.Lamp0); } catch { s.Lamp = null; }
    }
}