using System;
using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (166) What the surgeon has to say is on the surgeon (owner: "a sort of indicator telling you what tool youre using (preferably not a text box for more immersion)
/// ... it could maybe even say it on the machine instead"): a display on its forearm, seen from above while you work it (a picture of the tool in its hand, how deep
/// it is, his heart and blood, what just happened), and the message window in the head of the touch screen. The map has a dark plate for each ("Surgeon screen",
/// "Surgeon message", their picture mk2.png = letters 64 x 80 in 16 columns from the space on, under them the tools' pictures 256 x 256: the same numbers as in
/// tools/maps/morgue-signs.ps1); here the letters are laid on it as a mesh, made anew when what it says changes.
/// </summary>
internal sealed partial class FlowCore
{
    private sealed class Display { public Transform At; public GameObject Go; public Mesh M; public float W, H; public string Shown = ""; public int Quads; }
    private readonly List<V3> dpP = new();
    private readonly List<V2> dpUv = new();
    private Display dpArm, dpWall;
    private string sgMsg = "";
    private float sgMsgUntil, dpNext;
    private int displaysMade, messagesSL;

    private string SetupDisplays()
    {
        DropDisplays();
        dpArm = MakeDisplay("Surgeon screen", 0.240f, 0.150f);
        dpWall = MakeDisplay("Surgeon message", 0.587f, 0.0458f);
        return $"displays on it {(dpArm != null ? 1 : 0) + (dpWall != null ? 1 : 0)} of 2";
    }
    private Display MakeDisplay(string name, float w, float h)
    {
        var at = HpAt(name);
        var was = HpRend(at);
        if (at == null || was == null) return null;
        try
        {
            // (172: that picture is taller now; an older maps download's isn't)
            try { var pic = was.sharedMaterial?.mainTexture; if (pic != null && pic.height > 64 && pic.width > 64) dpTall = 1024f * pic.height / pic.width; } catch { }      // (173: its shape, not its height: Unity had made it smaller, 512 x 1024, and every letter was read from the wrong row)
            var d = new Display { At = at, W = w, H = h, Go = new GameObject("Sanguine display") };
            d.Go.transform.SetParent(at, false);
            d.Go.layer = at.gameObject.layer;
            var mf = new MeshFilter(d.Go.AddComponent(Il2CppType.Of<MeshFilter>()).Pointer);
            var mr = new MeshRenderer(d.Go.AddComponent(Il2CppType.Of<MeshRenderer>()).Pointer);
            mr.sharedMaterial = was.sharedMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.lightProbeUsage = was.lightProbeUsage;
            mr.reflectionProbeUsage = was.reflectionProbeUsage;
            d.M = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            mf.sharedMesh = d.M;
            was.enabled = false;                                // (its own plate shows only without the mod)
            displaysMade++;
            return d;
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the surgeon's display: {e.Message}"); return null; }
    }
    private void DropDisplays()
    {
        foreach (var d in new[] { dpArm, dpWall })
            if (d != null) try { if (d.Go != null && !d.Go.WasCollected) Object.Destroy(d.Go); if (d.M != null) Object.Destroy(d.M); } catch { }
        dpArm = dpWall = null;
        sgMsg = "";
    }

    // said by the surgeon: on its displays (a maps download from before they were there: in the game's own note)
    private void SgNote(string text, float seconds)
    {
        if (string.IsNullOrEmpty(text)) return;
        messagesSL++;
        if (dpArm == null && dpWall == null) { SanguineMenu.Note(text, seconds); return; }
        sgMsg = text;
        sgMsgUntil = Time.time + seconds + 2.5f;
        dpNext = 0f;
    }

    private static readonly string[] DpTools = { "SAW", "SCALPEL", "GRIPPER", "DRILL", "ALIVE", "LETHAL", "READY", "CLAW", "CAUTERY", "ACID", "NITRO", "STAPLER", "NEEDLE", "HAMMER", "SHOCK" };      // (.. their pictures: 8-11)
    private void StepDisplays(float now)
    {
        if (dpArm == null && dpWall == null || now < dpNext && now > dpNext - 1f) return;
        dpNext = now + 0.12f;
        bool hand = drOn == Drives.Surgeon;
        string msg = now < sgMsgUntil && now > sgMsgUntil - 60f ? sgMsg : "";
        if (dpWall != null)
        {
            string say = msg.Length > 0 ? msg : hand ? "You have it. X hands it back" : sgDoing.Length > 0 ? sgDoing : clNow >= 0 ? ClWords[clNow] : tbMan == null ? "Touch STRAP DOWN with a CARL beside the table" : "Touch what should be done, or do it yourself";
            if (dpWall.Shown != say) { Begin(dpWall); Lines(dpWall, say, 0.008f, 0.0025f, 0.0116f, 0.0205f, 48, 2); End(dpWall, say); }
        }
        if (dpArm == null) return;
        // the tool it works with: by hand as chosen, by itself what it holds
        int tool = hand ? mhTool >= Hand.Hammer ? 13 + (int)(mhTool - Hand.Hammer) : mhTool >= Hand.Iron ? 8 + (int)(mhTool - Hand.Iron) : mhTool == Hand.Claw ? 7 : mhTool == Hand.Lethal ? 5 : mhTool == Hand.Alive ? 4 : (int)mhTool : sgOp == null ? 6 : sgTool == 0 ? 0 : sgTool == 1 ? 3 : sgSub == 0 ? 5 : sgSub == 1 ? 4 : sgSub == 2 ? 1 : sgSub >= 8 ? 5 + sgSub : sgSub >= 4 ? 4 + sgSub : 2;
        string deep = hand && mhDeep > 0.0015f && tool != 2 ? $"{mhDeep * 100f:0.0} CM DEEP" : hand ? $"TOOL {(int)mhTool + 1}/{ToolCount()}" : sgOp != null ? "WORKING" : "", him = "NO PATIENT", dose = "";
        if (tbMan != null)
            try
            {
                var inj = tbMan.Injuries;
                him = tbMan.Dead ? "NO PULSE" : $"HR{(inj.HeartRate < 99.5f ? " " : "")}{inj.HeartRate:0} BL{(inj.BloodFraction < 0.995f ? " " : "")}{Math.Clamp(inj.BloodFraction, 0f, 1.5f) * 100f:0}%";
                float left = DoseLeft(tbMan, now);
                if (left > 0f) dose = $"HELD {left:0} S";
            }
            catch { him = ""; }
        string low = msg.Length > 0 ? msg : sgDoing, all = $"{tool}|{deep}|{him}|{dose}|{low}";
        if (dpArm.Shown == all) return;
        Begin(dpArm);
        Picture(dpArm, tool == 7 ? 2 : tool, 0.006f, 0.006f, 0.094f);
        Lines(dpArm, DpTools[tool], 0.106f, 0.007f, 0.0178f, 0.030f, 7, 1);
        Lines(dpArm, deep, 0.106f, 0.041f, 0.0102f, 0.0178f, 12, 1);
        Lines(dpArm, him, 0.106f, 0.060f, 0.0102f, 0.0178f, 12, 1);
        Lines(dpArm, dose, 0.106f, 0.079f, 0.0102f, 0.0178f, 12, 1);
        Lines(dpArm, low, 0.007f, 0.106f, 0.0094f, 0.0185f, 24, 2);
        End(dpArm, all);
    }

    // ---------------------------------------------------------------- letters: places in m from its upper left corner
    private void Begin(Display d) { dpP.Clear(); dpUv.Clear(); Cell(d, 0f, 0f, d.W, d.H, 20f, 20f, 24f, 40f, 0f); }
    private float dpTall = 1024f;
    private void Cell(Display d, float x, float y, float w, float h, float px, float py, float pw, float ph, float z = 0.0006f)
    {
        float l = d.W * 0.5f - x, t = d.H * 0.5f - y;
        dpP.Add(new V3(l, t, z)); dpP.Add(new V3(l - w, t, z)); dpP.Add(new V3(l - w, t - h, z)); dpP.Add(new V3(l, t - h, z));
        float u0 = px / 1024f, u1 = (px + pw) / 1024f, v0 = 1f - py / dpTall, v1 = 1f - (py + ph) / dpTall;
        dpUv.Add(new V2(u0, v0)); dpUv.Add(new V2(u1, v0)); dpUv.Add(new V2(u1, v1)); dpUv.Add(new V2(u0, v1));
    }
    private void Picture(Display d, int i, float x, float y, float size) => Cell(d, x, y, size, size, (i % 4) * 256f + 4f, 512f + (i / 4) * 256f + 4f, 248f, 248f);
    private void Lines(Display d, string text, float x, float y, float adv, float high, int wide, int most)
    {
        text = text.ToUpperInvariant();
        for (int line = 0; line < most && text.Length > 0; line++)
        {
            int n = text.Length;
            if (n > wide)
            {
                n = text.LastIndexOf(' ', wide);
                if (n < wide / 2) n = wide;
            }
            for (int i = 0; i < n; i++)
            {
                int c = text[i] - 32;
                if (c <= 0) continue;
                if (c > 95) c = '?' - 32;
                Cell(d, x + i * adv, y + line * high, adv, high, (c % 16) * 64f + 9f, (c / 16) * 80f, 46f, 80f);
            }
            text = text.Substring(n).TrimStart();
        }
    }
    private void End(Display d, string shown)
    {
        d.Shown = shown;
        int n = dpP.Count;
        var p = new UnityEngine.Vector3[n]; var nr = new UnityEngine.Vector3[n]; var uv = new UnityEngine.Vector2[n]; var tan = new UnityEngine.Vector4[n]; var tri = new int[n / 4 * 6];
        for (int i = 0; i < n; i++) { p[i] = dpP[i]; nr[i] = new UnityEngine.Vector3(0f, 0f, 1f); uv[i] = dpUv[i]; tan[i] = new UnityEngine.Vector4(-1f, 0f, 0f, 1f); }
        for (int q = 0; q < n / 4; q++) { int v = q * 4, t = q * 6; tri[t] = v; tri[t + 1] = v + 1; tri[t + 2] = v + 2; tri[t + 3] = v; tri[t + 4] = v + 2; tri[t + 5] = v + 3; }
        try
        {
            d.M.Clear();
            d.M.vertices = p; d.M.normals = nr; d.M.uv = uv; d.M.tangents = tan; d.M.triangles = tri;
            d.M.bounds = new Bounds(new UnityEngine.Vector3(0f, 0f, 0f), new UnityEngine.Vector3(d.W, d.H, 0.01f));
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the surgeon's display: {e.Message}"); if (d == dpArm) dpArm = null; else dpWall = null; }
    }
}