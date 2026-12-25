using System;
using System.Collections.Generic;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (148) The building site's bare reinforcing bars, and its open lift shaft (FlowCore.Site.cs).
/// A bar is the game's own impaler (ImpactLab.Impaler, what its spikes are made of): it goes into who falls on it, holds him, lets him slide down it
/// and comes out of his other side. The map has ~200 bars, so impalers are only put on a group of them while a CARL is near it (its mesh collider
/// is off meanwhile), a few a frame; they lie just inside the bars that are seen, so nothing of the game's shows on them.
/// Its wounds become holes of ours (SteelWounds, called by OpenShot): the bar's own as it went in, a torn one where it comes out. Our holes are
/// drawn after the level, so the bar in one would be painted over by its inside: its twin "Bar over" (drawn after them, reddened) is switched on.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Bar
    {
        public Vector3 Foot, Tip, Way;
        public float R, L;
        public GameObject Over; public MeshRenderer OverMr;
        public Impaler Imp;
        public float Red, RedTo, Shown = -1f, Sun = 1f, SunTo = 1f, SunShown = -1f, SunAt, Seen = -99f;
        public bool On;
    }
    private sealed class BarGroup
    {
        public string Name; public Collider Col; public Vector3 Lo, Hi;
        public readonly List<Bar> Bars = new();
        public bool On; public int Made; public float NearAt = -99f;
    }
    private sealed class Skewer
    {
        public Bar Bar; public Impaler.Embed E; public RagdollBody B; public IntPtr Body; public int Id; public HitZone Z; public string Part;
        public float At, WoundAt = -1f, DripAt, GoneAt = -1f, BleedAt;
        public bool Exit;
        public Vector3 LastIn;
        public int Look;
    }
    private readonly List<BarGroup> barGroups = new();
    private readonly Dictionary<IntPtr, Skewer> skewers = new();
    private readonly List<Bar> barsRed = new();
    private readonly List<IntPtr> skGone = new();
    private float barsLookAt;
    private bool barsBroken;
    private MaterialPropertyBlock barBlock;
    private Color barColor = Color.white;
    private int barsBuilt, skewersSL, skewersAll, barExitsSL, barDripsSL, barReleasesSL, steelHolesSL, steelQuietSL, barLogs;

    private string SetupBars(List<Transform> groups, Func<Transform, Collider> colOf, Func<Transform, MeshRenderer> rendOf)
    {
        int bars = 0, noCol = 0, noTwin = 0;
        foreach (var t in groups)
        {
            var g = new BarGroup { Name = t.name, Col = colOf(t), Lo = new Vector3(1e9f, 1e9f, 1e9f), Hi = new Vector3(-1e9f, -1e9f, -1e9f) };
            if (g.Col != null) siteLoose.Add(g.Col.Pointer); else noCol++;
            int n = t.childCount;
            for (int i = 0; i < n; i++)
            {
                var c = t.GetChild(i);
                string nm = c.name ?? "";
                if (nm == "Bar")
                {
                    Vector3 s = c.localScale, tip = c.position, way = c.up;
                    if (!(s.y > 0.1f && s.y < 5f)) continue;
                    var b = new Bar { Tip = tip, Way = Unit(way), R = s.x, L = s.y };
                    b.Foot = tip - b.Way * b.L;
                    g.Bars.Add(b);
                    foreach (var p in new[] { b.Foot, b.Tip })
                    {
                        g.Lo = new Vector3(Math.Min(g.Lo.x, p.x), Math.Min(g.Lo.y, p.y), Math.Min(g.Lo.z, p.z));
                        g.Hi = new Vector3(Math.Max(g.Hi.x, p.x), Math.Max(g.Hi.y, p.y), Math.Max(g.Hi.z, p.z));
                    }
                }
                else if (nm == "Bar over" && g.Bars.Count > 0)
                {
                    var b = g.Bars[^1];
                    b.Over = c.gameObject;
                    b.OverMr = rendOf(c);
                    if (b.OverMr == null) noTwin++;
                }
            }
            if (g.Bars.Count == 0) continue;
            bars += g.Bars.Count;
            barGroups.Add(g);
        }
        try { foreach (var g in barGroups) if (g.Bars[0].OverMr != null) { barColor = g.Bars[0].OverMr.sharedMaterial.GetColor("_Color"); break; } } catch { barColor = new Color(0.5f, 0.4f, 0.34f); }
        return bars == 0 ? "steel bars MISSING" : $"steel bars {bars} in {barGroups.Count} groups{(noCol > 0 ? $" ({noCol} without a collider)" : "")}{(noTwin > 0 ? $" ({noTwin} without a twin to show in a wound)" : "")}";
    }

    private void DropBars()
    {
        foreach (var g in barGroups)
            foreach (var b in g.Bars) { try { if (b.Imp != null && !b.Imp.WasCollected) Object.Destroy(b.Imp.gameObject); } catch { } b.Imp = null; }
        barGroups.Clear(); skewers.Clear(); barsRed.Clear();
        barsBuilt = 0;
    }

    // the game's impaler on one bar: a line from its foot to its tip, thinning over its last 2 cm (a cut bar's edge)
    private void BuildBar(Bar b)
    {
        // (in the map's own space: its holder lies at the world's origin, so the line's points are the world's, from the foot)
        float r = b.R * 0.84f;                                   // (just inside the bar that is seen: 6 flat sides)
        var line = new Il2CppStructArray<UnityEngine.Vector3>(3);
        line[0] = UnityEngine.Vector3.zero; line[1] = b.Way * (b.L - 0.02f); line[2] = b.Way * (b.L - 0.0005f);
        var rad = new Il2CppStructArray<float>(3);
        rad[0] = r; rad[1] = r; rad[2] = Math.Min(r, 0.0068f);
        Material mat = null;
        try { mat = b.OverMr?.sharedMaterial; } catch { }
        var imp = Impaler.Build("Sanguine bar", stHold, b.Foot, Quaternion.identity, line, rad, mat, null);
        if (imp == null) throw new InvalidOperationException("the game gave no impaler back");
        imp.transform.SetPositionAndRotation(b.Foot, Quaternion.identity);
        EasierIn(imp);
        b.Imp = imp;
        barsBuilt++;
        var cs = imp.Colliders;
        for (int i = 0; cs != null && i < cs.Count; i++) if (cs[i] != null) siteLoose.Add(cs[i].Pointer);
    }

    // (149) How hard he has to meet one (read from the game's code): his skin holds SkinPressure (8 MPa) over the point's area, ~1400 N on these blunt
    // cut bars, so his whole weight lying on one never went in, and a part had to come at it with ~7 J (5 kg at 1.7 m/s, within 50 degrees of its way).
    // Owner: "they need to impale him a little easier, you have to quite forcefully slam him onto them". On ours ~300 N / 1.5 J: falling over onto them,
    // or being pushed down on them, does it. His flesh gives way easier too, so he sinks on down them, and tears free of them less.
    private bool barWordsSaid;
    private void EasierIn(Impaler imp)
    {
        try
        {
            float skin = imp.SkinPressure, press = imp.PressForce, energy = imp.SkinEnergy, cavity = imp.CavityStress, tear = imp.TearStress;
            imp.SkinPressure = skin * 0.22f;
            imp.PressForce = press * 0.4f;
            imp.SkinEnergy = energy * 0.4f;
            imp.CavityStress = cavity * 0.6f;
            imp.TearStress = tear * 2.2f;
            if (!barWordsSaid && Settings.DebugLog.Value)
            {
                barWordsSaid = true;
                Plugin.L.LogInfo($"Sanguine: the steel bars go in easier: skin holds {skin / 1e6f:0.0} -> {imp.SkinPressure / 1e6f:0.0} MPa ({imp.PunctureForce():0} N on one), pressed in {press:0} -> {imp.PressForce:0} N, energy {energy:0.0} -> {imp.SkinEnergy:0.0} J, flesh {cavity / 1e6f:0.00} -> {imp.CavityStress / 1e6f:0.00} MPa, tears free {tear / 1e6f:0.00} -> {imp.TearStress / 1e6f:0.00} MPa");
            }
        }
        catch (Exception e) { if (!barWordsSaid) { barWordsSaid = true; Plugin.L.LogWarning($"Sanguine: the steel bars stay as hard to get onto as the game's spikes: {e.Message}"); } }
    }

    private void StepBars(float dt, float now)
    {
        if (barGroups.Count == 0) return;
        if (!barsBroken) try { BarsNear(now); WatchSkewers(now); }
        catch (Exception e)
        {
            barsBroken = true;
            Plugin.L.LogWarning($"Sanguine: the building site's bars can't run anybody through (the game's impaler): {e}");
            foreach (var g in barGroups) { try { if (g.Col != null) g.Col.enabled = true; } catch { } }
        }
        BleedOnBars(now);
        LookOfBars(dt, now);
    }

    // impalers on the groups somebody is near, off again a while after
    private void BarsNear(float now)
    {
        if (now >= barsLookAt || now < barsLookAt - 1f)
        {
            barsLookAt = now + 0.08f;
            IntPtr own = OwnBody();
            foreach (var b in bodies)
            {
                if (b == null || b.WasCollected || b.Pointer == own) continue;
                var ch = b.Chest;
                if (ch == null) continue;
                Vector3 p = ch.transform.position, v = default;
                try { v = ch.Body.linearVelocity; } catch { }
                foreach (var g in barGroups)
                {
                    if (g.NearAt >= now) continue;
                    // (thrown or falling: looked for where he will be in a third of a second, too)
                    if (InBox(p, g, 1.7f, 2.2f) || InBox(p + v * 0.35f, g, 1.5f, 2.2f) || (v.y < -2f && p.y > g.Hi.y && InBox(new Vector3(p.x + v.x * 0.5f, g.Hi.y, p.z + v.z * 0.5f), g, 1.7f, 9f))) g.NearAt = now;
                }
            }
        }
        int budget = 6;
        foreach (var g in barGroups)
        {
            bool near = now - g.NearAt < 3f && now >= g.NearAt;
            if (near && !g.On)
            {
                if (g.Made < g.Bars.Count)
                {
                    while (budget > 0 && g.Made < g.Bars.Count) { BuildBar(g.Bars[g.Made]); g.Made++; budget--; }
                    if (g.Made < g.Bars.Count) continue;
                }
                else foreach (var b in g.Bars) if (b.Imp != null && !b.Imp.WasCollected) b.Imp.gameObject.SetActive(true);
                if (g.Col != null) g.Col.enabled = false;
                g.On = true;
            }
            else if (!near && g.On)
            {
                bool held = false;
                foreach (var s in skewers.Values) if (g.Bars.Contains(s.Bar) && s.GoneAt < 0f) { held = true; break; }
                if (held) { g.NearAt = now; continue; }
                foreach (var b in g.Bars) if (b.Imp != null && !b.Imp.WasCollected) b.Imp.gameObject.SetActive(false);
                if (g.Col != null) g.Col.enabled = true;
                g.On = false;
            }
        }
    }
    private static bool InBox(Vector3 p, BarGroup g, float side, float up)
        => p.x > g.Lo.x - side && p.x < g.Hi.x + side && p.z > g.Lo.z - side && p.z < g.Hi.z + side && p.y > g.Lo.y - 1f && p.y < g.Hi.y + up;

    // who is on them now: what the game's impalers hold
    private void WatchSkewers(float now)
    {
        int frame = Time.frameCount;
        foreach (var g in barGroups)
        {
            if (!g.On) continue;
            foreach (var bar in g.Bars)
            {
                if (bar.Imp == null || bar.Imp.WasCollected) continue;
                var es = bar.Imp.Embeds;
                int n = es != null ? es.Count : 0;
                for (int i = 0; i < n; i++)
                {
                    var e = es[i];
                    if (e == null) continue;
                    if (!skewers.TryGetValue(e.Pointer, out var s))
                    {
                        var b = e.Owner;
                        var z = e.Part;
                        if (b == null || b.WasCollected || z == null) continue;
                        int id = 0; try { id = b.Id; } catch { }
                        skewers[e.Pointer] = s = new Skewer { Bar = bar, E = e, B = b, Body = b.Pointer, Id = id, Z = z, Part = z.name ?? "", At = now };
                    }
                    s.Look = frame;
                    if (s.WoundAt < 0f && (e.Wounded || e.PastSkin)) RunThrough(s, now);
                    if (!s.Exit && s.WoundAt >= 0f && e.ExitMade) OutOtherSide(s, now);
                    if (s.WoundAt >= 0f) bar.Seen = now;
                }
            }
        }
        if (skewers.Count == 0) return;
        skGone.Clear();
        foreach (var kv in skewers)
        {
            var s = kv.Value;
            if (s.Look == frame) { s.GoneAt = -1f; continue; }
            if (s.GoneAt < 0f)
            {
                s.GoneAt = now;
                if (s.WoundAt >= 0f)
                {
                    barReleasesSL++;
                    GoreSound(GoreMix.Kind.Pull, s.LastIn, 0.7f, 0.9f + 0.15f * Rand());
                    HeadBlood(s.LastIn, s.Bar.Way, 0.6f, 14, now);
                    if (Settings.DebugLog.Value && barLogs++ < 80) { string why = ""; try { why = s.E.Why; } catch { } Plugin.L.LogInfo($"Sanguine: body {s.Id}'s {s.Part} came off the steel bar after {now - s.At:0.0} s{(string.IsNullOrEmpty(why) ? "" : $" ({why})")}"); }
                }
            }
            else if (now - s.GoneAt > 2.5f) skGone.Add(kv.Key);      // (his wounds are still being booked for a moment)
        }
        foreach (var k in skGone) skewers.Remove(k);
    }

    // where the bar goes into him / comes out, as he hangs on it now
    private bool BarAt(Skewer s, bool exit, out Vector3 p)
    {
        p = default;
        try
        {
            Vector3 rest = exit ? s.E.ExitRest : s.E.EntryRest;
            if (s.Z == null || s.Z.WasCollected) return false;
            if (IsFiniteV(rest) && rest.sqrMagnitude > 1e-6f) p = HumanoidTissue.FromRest60(s.Z, rest);
            // (it has to lie on the bar: else, where his part is on it)
            float t = Dot(p - s.Bar.Foot, s.Bar.Way);
            if (!IsFiniteV(p) || p.sqrMagnitude < 1e-9f || (p - s.Bar.Foot - s.Bar.Way * t).magnitude > 0.09f)
            {
                var rb = s.E.Rb;
                if (rb == null) return false;
                t = Dot((Vector3)rb.worldCenterOfMass - s.Bar.Foot, s.Bar.Way) + (exit ? 0.05f : -0.05f);
            }
            p = s.Bar.Foot + s.Bar.Way * Math.Clamp(t, 0.02f, s.Bar.L);
            return true;
        }
        catch { return false; }
    }

    private void RunThrough(Skewer s, float now)
    {
        s.WoundAt = now;
        s.DripAt = now + 0.15f;
        skewersSL++; skewersAll++;
        WoundsTouched = true;
        BodyBlowAt = now;                                       // (his wounds are looked at every frame for a while)
        if (!BarAt(s, false, out var p)) p = s.Bar.Tip;
        s.LastIn = p;
        s.Bar.RedTo = 1f;
        if (!barsRed.Contains(s.Bar)) barsRed.Add(s.Bar);
        float speed = 2f;
        try { speed = Impaler.LastApproachSpeed; } catch { }
        HazSound(HazardSound.Skewer, p, Math.Clamp(0.5f + 0.08f * speed, 0.5f, 0.95f), 26f, 0.9f + 0.2f * Rand());
        GoreSound(GoreMix.Kind.Squish, p, 0.6f, 0.8f + 0.1f * Rand());
        HeadBlood(p, Unit(s.Bar.Way * -0.35f + RandomDir() * 0.8f), 0.8f, 14 + (int)Math.Min(16f, speed * 3f), now);
        NoteBleeding(p);
        if (Settings.DebugLog.Value && barLogs++ < 80)
            Plugin.L.LogInfo($"Sanguine: body {s.Id}'s {s.Part} RUN THROUGH ON A STEEL BAR at ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}), {speed:0.0} m/s, the bar {s.Bar.R * 200f:0.0} cm thick and {s.Bar.L * 100f:0} cm long");
    }

    private void OutOtherSide(Skewer s, float now)
    {
        s.Exit = true;
        barExitsSL++;
        WoundsTouched = true;
        BodyBlowAt = now;
        if (!BarAt(s, true, out var p)) return;
        HeadBlood(p, s.Bar.Way, 0.45f, 26, now);
        GoreSound(GoreMix.Kind.Hit, p, 0.75f, 0.85f + 0.1f * Rand());
        NoteBleeding(p);
        int bones = 0;
        try { bones = s.E.Bones; } catch { }
        if (Settings.Gore(Settings.FleshChunks) > 0f)
            for (int i = 0; i < 3 + (bones > 0 ? 2 : 0); i++)
                Throw(p + s.Bar.Way * 0.02f, (s.Bar.Way * (0.8f + 1.4f * Rand()) + RandomDir() * 0.7f) * Math.Clamp(Settings.FleshChunkThrow.Value, 0.3f, 2f), 0.004f + 0.007f * Rand(), i >= 3 ? (byte)2 : (byte)0, s.Body, s.Id, now);
        // shreds pushed out along with it hang off round the bar
        try { if (s.Z.Body != null) HangFlesh(s.Z.Body.transform, p, s.Bar.Way, 3, 0.02f, now); } catch { }
        if (Settings.DebugLog.Value && barLogs++ < 80) Plugin.L.LogInfo($"Sanguine: the steel bar came out of body {s.Id}'s {s.Part} on its other side ({(p - s.LastIn).magnitude * 100f:0} cm on{(bones > 0 ? $", {bones} bones in its way" : "")})");
    }

    // blood running out down the bar: a pool at its foot
    private void BleedOnBars(float now)
    {
        foreach (var s in skewers.Values)
        {
            if (s.WoundAt < 0f || s.GoneAt >= 0f) continue;
            if (now < s.DripAt) continue;
            float age = now - s.WoundAt;
            s.DripAt = now + (age < 6f ? 0.07f : age < 25f ? 0.2f : age < 90f ? 0.6f : 2f) * (0.6f + 0.8f * Rand());
            if (age > 240f || !BarAt(s, false, out var p)) continue;
            s.LastIn = p;
            // (off the bar's side a little under where it goes in)
            var side = Unit(Cross(s.Bar.Way, RandomDir()));
            var at = p - s.Bar.Way * (0.03f + 0.10f * Rand()) + side * (s.Bar.R + 0.004f);
            if (at.y < s.Bar.Foot.y + 0.02f) at.y = s.Bar.Foot.y + 0.02f;
            float ml = age < 6f ? 0.25f + 0.5f * Rand() : 0.08f + 0.2f * Rand();
            if (Droplets.Launch(at, s.Bar.Way * -0.35f + side * 0.05f, 0.0024f + 0.002f * Rand(), age < 6f ? BloodDroplets.Kind.Spurt : BloodDroplets.Kind.Drip, ml, 0x3D800000 + rng.Next(0x7FFFF))) barDripsSL++;
            if (now > s.BleedAt) { s.BleedAt = now + 0.8f; NoteBleeding(p); }
        }
    }

    // the twins of the bars somebody is or was on: red with his blood, in the sun or not (Unity's shadows don't reach what is drawn that late)
    private void LookOfBars(float dt, float now)
    {
        if (barsRed.Count == 0) return;
        for (int i = barsRed.Count - 1; i >= 0; i--)
        {
            var b = barsRed[i];
            if (b.OverMr == null || b.Over == null || b.Over.WasCollected) { barsRed.RemoveAt(i); continue; }
            if (!b.On) { b.On = true; b.Red = 0.25f; b.Over.SetActive(true); }
            b.Red = Approach(b.Red, b.RedTo, dt * 0.8f);
            // (it dries darker long after)
            float age = now - b.Seen;
            if (now >= b.SunAt)
            {
                b.SunAt = now + 0.35f + 0.1f * Rand();
                b.SunTo = SunReaching(b.Foot + b.Way * (b.L * 0.8f), b.Way, 0f);
            }
            b.Sun += (b.SunTo - b.Sun) * Math.Min(1f, dt * 5f);
            float dry = Math.Clamp((age - 20f) / 120f, 0f, 1f), look = b.Red + dry * 10f;
            if (MathF.Abs(look - b.Shown) < 0.02f && MathF.Abs(b.Sun - b.SunShown) < 0.02f) continue;
            b.Shown = look; b.SunShown = b.Sun;
            barBlock ??= new MaterialPropertyBlock();
            barBlock.Clear();
            var blood = Color.Lerp(new Color(0.42f, 0.035f, 0.03f), new Color(0.20f, 0.045f, 0.035f), dry);
            barBlock.SetColor(Id("_Color"), Color.Lerp(barColor, blood, 0.92f * b.Red));
            barBlock.SetFloat(Id("_SunK"), b.Sun);
            b.OverMr.SetPropertyBlock(barBlock);
        }
    }

    // ---------------------------------------------------------------- their wounds: ours (OpenShot asks as it looks at his new wounds)
    // Of this look's new wounds (burstBuf), those at a bar he is on are kept, told apart as going in or coming out; the others (his fall on the
    // floor under them) are made small. true: only the bar's are left in burstBuf
    private bool SteelWounds(RagdollBody b, int id)
    {
        bool drilled = HospitalLive && DrillLately(b.Pointer);       // (161: the surgeon's drill)
        if (!drilled && (!SiteLive || skewers.Count == 0)) return false;
        bool any = drilled;
        foreach (var s in skewers.Values) if (s.Body == b.Pointer && s.WoundAt >= 0f) { any = true; break; }
        if (!any) return false;
        steelBuf.Clear(); otherBuf.Clear();
        foreach (var w in burstBuf)
        {
            Bar at = null;
            foreach (var s in skewers.Values)
            {
                if (s.Body != b.Pointer || s.WoundAt < 0f) continue;
                float t = Math.Clamp(Dot(w.P - s.Bar.Foot, s.Bar.Way), 0f, s.Bar.L + 0.05f);
                if ((w.P - s.Bar.Foot - s.Bar.Way * t).magnitude < 0.045f) { at = s.Bar; break; }
            }
            if (at == null && drilled && Drilled(b.Pointer, w.P)) { var d = w; d.Exit = false; steelBuf.Add(d); continue; }
            if (at == null) { otherBuf.Add(w); continue; }
            var q = w;
            q.Exit = Dot(w.N, at.Way) > 0f;                      // (his skin faces the way the bar goes there: it came out)
            steelBuf.Add(q);
        }
        if (steelBuf.Count == 0) return false;
        if (otherBuf.Count > 0)
        {
            burstBuf.Clear(); burstBuf.AddRange(otherBuf);
            try { QuietWounds(b, id); } catch { }
            steelQuietSL += otherBuf.Count;
        }
        burstBuf.Clear(); burstBuf.AddRange(steelBuf);
        bladeBuf.Clear();
        foreach (var w in burstBuf) bladeBuf.Add((false, w.RestP, w.RestP, 0f));
        steelHolesSL += steelBuf.Count;
        return true;
    }
    private readonly List<(Vector3 P, Vector3 N, float Cc, bool Head, bool Exit, bool Trunk, Vector3 In, HitZone Zone, Vector3 RestP)> steelBuf = new(), otherBuf = new();
    // .. and after it made or grew holes for them: as wide as the bar at least, torn a little wider where it came out
    private void SteelHoles(int id, IntPtr body, float now)
    {
        foreach (var o in opens)
        {
            if (o.Id != id || o.Body != body || o.LastAt != now) continue;
            bool exit = o.Kind == 7;
            o.Why = HospitalLive ? "the surgeon's drill" : exit ? "a steel bar coming out" : "a steel bar";
            // (the game books its shaft in him again and again as he slides on it: the hole stays about as wide as the bar)
            float least = o.HeadHole ? 1f : exit ? 0.85f : 1.7f;
            if (o.SteelMost <= 0f) o.SteelMost = Math.Max(least * 1.4f, o.Hits > 1 ? o.Total : 0f);
            o.Total = exit || o.Bullet || o.HeadHole ? Math.Clamp(o.Total, least, o.SteelMost) : Math.Max(o.Total, least);
        }
    }

    private string BarStatus()
    {
        int on = 0, held = 0, groups = 0;
        foreach (var g in barGroups) if (g.On) { groups++; on += g.Bars.Count; }
        foreach (var s in skewers.Values) if (s.WoundAt >= 0f && s.GoneAt < 0f) held++;
        string s1 = $"steel bars{(barsBroken ? " (BROKEN, see the warning)" : "")}: ready to run through {on} ({groups} groups near somebody, made in all {barsBuilt}), run through {skewersSL} (in all {skewersAll}, on them now {held}), came out the other side {barExitsSL}, came off them {barReleasesSL}, holes of ours for them {steelHolesSL} (other wounds then made small {steelQuietSL}), drips down them {barDripsSL}";
        skewersSL = barExitsSL = barReleasesSL = steelHolesSL = steelQuietSL = barDripsSL = 0;
        return s1;
    }

    // ======================================================================== the lift shaft
    private static bool shOk;
    private static Vector3 shMin, shMax;
    private static float shWaterY, shBlood;
    private Material shWaterMat;
    private Color shWater0;
    private float shRed, shRedShown = -1f, shSplashAt;
    private readonly HashSet<IntPtr> shUnder = new();
    private sealed class ShaftBoard { public Transform T; public Collider Col; public Vector3 C, X, Y, Z; public float Half; public bool Off; }
    private readonly List<ShaftBoard> shBoards = new();
    private int shSplashSL, shBoardsSL;

    private string SetupShaft(Transform min, Transform max, Transform water, List<Transform> boards, Func<Transform, Collider> colOf, Func<Transform, MeshRenderer> rendOf)
    {
        if (min == null || max == null) return "lift shaft MISSING";
        Vector3 a = min.position, b = max.position;
        shMin = new Vector3(Math.Min(a.x, b.x), Math.Min(a.y, b.y), Math.Min(a.z, b.z));
        shMax = new Vector3(Math.Max(a.x, b.x), Math.Max(a.y, b.y), Math.Max(a.z, b.z));
        shWaterY = shMin.y + 0.09f;
        shOk = true;
        if (rendOf(water) is { } wr) { try { shWaterMat = wr.material; shWater0 = shWaterMat.GetColor("_Color"); } catch { shWaterMat = null; } }
        foreach (var t in boards)
        {
            var q = new ShaftBoard { T = t, Col = colOf(t), C = t.position, X = Unit((Vector3)t.right), Y = Unit((Vector3)t.up), Z = Unit((Vector3)t.forward), Half = 0.9f };
            if (q.Col != null) { siteLoose.Add(q.Col.Pointer); siteStainOn[q.Col.Pointer] = t; }
            shBoards.Add(q);
        }
        return $"lift shaft {(shMax.x - shMin.x):0.0} x {(shMax.z - shMin.z):0.0} m down to {shMin.y:0.0}, {shBoards.Count} boards across it{(shWaterMat != null ? "" : " (its water not found)")}";
    }
    private void DropShaft()
    {
        shOk = false; shBlood = 0f; shRed = 0f; shRedShown = -1f; shWaterMat = null;
        shBoards.Clear(); shUnder.Clear();
    }

    private void StepShaft(float dt, float now)
    {
        if (!shOk) return;
        // blood in its water
        if (shBlood > 0f)
        {
            float to = 1f - MathF.Exp(-shBlood / 160f);
            shRed += (to - shRed) * Math.Min(1f, dt * 0.8f);
            if (shWaterMat != null && MathF.Abs(shRed - shRedShown) > 0.01f)
            {
                shRedShown = shRed;
                try { shWaterMat.SetColor("_Color", Color.Lerp(shWater0, new Color(0.20f, 0.02f, 0.016f, shWater0.a), 0.9f * shRed)); } catch { shWaterMat = null; }
            }
        }
        IntPtr own = OwnBody();
        foreach (var b in bodies)
        {
            if (b == null || b.WasCollected || b.Pointer == own) continue;
            var ch = b.Chest;
            if (ch == null) continue;
            Vector3 cp = ch.transform.position;
            if (cp.x < shMin.x - 2.6f || cp.x > shMax.x + 2.6f || cp.z < shMin.z - 2.6f || cp.z > shMax.z + 2.6f) continue;
            var parts = b.Parts;
            for (int i = 0; parts != null && i < parts.Count; i++)
            {
                var z = parts[i];
                var rb = z?.Body;
                if (rb == null || !rb.detectCollisions) continue;
                Vector3 p = rb.worldCenterOfMass;
                // into the water at the bottom
                if (p.y < shWaterY + 0.12f && p.x > shMin.x && p.x < shMax.x && p.z > shMin.z && p.z < shMax.z)
                {
                    if (shUnder.Add(rb.Pointer))
                    {
                        float vy = -rb.linearVelocity.y;
                        if (vy > 1.2f && now >= shSplashAt) { shSplashAt = now + 0.1f; shSplashSL++; Splash(new Vector3(p.x, shWaterY + 0.01f, p.z), vy, now, false); }
                    }
                }
                else if (shUnder.Count > 0) shUnder.Remove(rb.Pointer);
                // at a board: knocked out of its nails
                if (shBoards.Count == 0) continue;
                Vector3 v = rb.linearVelocity;
                float sp = v.magnitude;
                if (sp < 2.2f) continue;
                foreach (var q in shBoards)
                {
                    if (q.Off) continue;
                    var d = p - q.C;
                    float across = Dot(d, q.Z), vn = Dot(v, q.Z);
                    if (MathF.Abs(vn) < 1.8f || MathF.Abs(across) > 0.32f + MathF.Abs(vn) * 0.02f || across * vn > 0f) continue;
                    if (MathF.Abs(Dot(d, q.X)) > q.Half + 0.1f || MathF.Abs(Dot(d, q.Y)) > 0.26f) continue;
                    KnockBoard(q, p, v * 0.6f, $"body {b.Id}'s {z.name} thrown at it, {sp:0.0} m/s", now);
                }
            }
        }
        if (shUnder.Count > 300) shUnder.Clear();
    }

    private void ShotAtBoards(ShotLine s, float now)
    {
        foreach (var q in shBoards)
        {
            if (q.Off) continue;
            if (LineToStretch(s.From, s.Dir, s.Far, q.C - q.X * (q.Half - 0.07f), q.C + q.X * (q.Half - 0.07f), out var at) > 0.075f) continue;
            if (Physics.Raycast(s.From, s.Dir, out RaycastHit hit, Math.Max(0f, (at - s.From).magnitude - 0.12f), unchecked((int)0xFFFFFDFB), QueryTriggerInteraction.Ignore) && !IsPlayersOwn(hit.collider)) continue;
            // (a pellet or two only holes it)
            if (s.Pellet && Rand() < 0.6f) continue;
            KnockBoard(q, at, s.Dir * 2.2f, "shot", now);
        }
    }

    private void KnockBoard(ShaftBoard q, Vector3 at, Vector3 v, string why, float now)
    {
        q.Off = true;
        shBoardsSL++;
        try
        {
            // snapped in two where it was hit (whole it would jam across the doorway: it is wider than that, nailed on outside)
            float s = Math.Clamp(Dot(at - q.C, q.X), -0.55f * q.Half, 0.55f * q.Half);
            var rot = q.T.rotation;
            var other = new GameObject(Object.Instantiate((Object)q.T.gameObject, stHold, false).Pointer);
            if (q.Col != null) { siteLoose.Remove(q.Col.Pointer); siteStainOn.Remove(q.Col.Pointer); }
            for (int i = 0; i < 2; i++)
            {
                var go = i == 0 ? q.T.gameObject : other;
                float len = i == 0 ? q.Half + s : q.Half - s;
                Vector3 mid = q.C + q.X * (i == 0 ? -q.Half + 0.5f * len : q.Half - 0.5f * len), way = v * (0.7f + 0.4f * Rand());
                var t = go.transform;
                t.localScale = new Vector3(len / (2f * q.Half), 1f, 1f);
                t.SetPositionAndRotation(mid + Unit(v) * 0.03f, Quaternion.AngleAxis((i == 0 ? 1f : -1f) * (5f + 7f * Rand()) * (Dot(v, q.Z) > 0f ? -1f : 1f), q.Y) * rot);
                var rb = new Rigidbody(go.AddComponent(Il2CppType.Of<Rigidbody>()).Pointer);
                rb.mass = 2.5f;
                rb.linearVelocity = way;
                rb.angularVelocity = Cross(at - mid, v) * 1.6f + RandomDir() * 1.2f;
                siteBlockOf[rb.Pointer] = t;
            }
        }
        catch (Exception e) { if (stLogs++ < 20) Plugin.L.LogWarning($"Sanguine: a board couldn't be knocked loose: {e.Message}"); return; }
        for (int i = 0; i < 8; i++) ThrowGob("Dust", rng.Next(2), at + RandomDir() * 0.03f, v * 0.3f + RandomDir() * 1.4f, now);
        HazSound(HazardSound.WoodKnock, at, 0.7f, 22f);
        if (Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: a board across the lift shaft broken out ({why})");
    }

    private string ShaftStatus()
    {
        if (!shOk) return "lift shaft MISSING";
        int left = 0;
        foreach (var q in shBoards) if (!q.Off) left++;
        string s = $"lift shaft: boards across it {left} (knocked out {shBoardsSL}), splashes {shSplashSL}, blood in its water {shBlood:0} ml ({shRed * 100f:0}% red)";
        shSplashSL = shBoardsSL = 0;
        return s;
    }
}
