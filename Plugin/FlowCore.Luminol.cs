using System;
using System.Collections.Generic;
using UnityEngine;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Luminol (0.6.1). Holding LuminolKey sprays it where the player looks: a mist cone that wets
/// patches of floor and wall (spots, ~0.35 m each, at most MaxLumiSpots). Wherever blood has
/// EVER been there, the sprayed patch glows blue for about 30 s and then fades, like the real
/// chemiluminescence: also where the mop scrubbed it away, or where it dried to nothing. What
/// "ever been" means is the sim's TRACE pass (most blood each cell held, max-blended into traceRT,
/// kept until the tile is reused). Drawn by the surface shader (_CFLumi, _CFLumiSpots).
/// </summary>
internal sealed partial class FlowCore
{
    private const int MaxLumiSpots = 128;
    private const float LumiGlowSecs = 30f, LumiFadeSecs = 10f, LumiReach = 5f;
    private readonly List<Vector4> lumiSpots = new();      // xyz = where it landed, w = Time.time sprayed
    private Texture2D lumiTex;
    private float lumiSprayIn;
    private bool lumiDirty, lumiWasOn;
    private int lumiSprayedSinceLog;
    private Vector3 lumiLo, lumiHi;

    private void UpdateLuminol(float now)
    {
        try
        {
            // the spray
            var session = player != null ? player.Session : null;
            bool paused = session != null && (session.InMenu || session.Paused);
            if (!paused && viewCam != null && KeyIsHeld(MopKeyOf(Settings.LuminolKey.Value)) && CameraPos(out Vector3 cam))
            {
                lumiSprayIn -= Time.deltaTime;
                if (lumiSprayIn <= 0f)
                {
                    lumiSprayIn = 0.05f;
                    var ct = viewCam.transform;
                    int mask = SurfacesMask();
                    for (int k = 0; k < 2; k++)
                    {
                        // a cone of mist, ~9 degrees round the aim
                        var dir = (ct.forward + ct.right * Rnd(-0.16f, 0.16f) + ct.up * Rnd(-0.16f, 0.16f)).normalized;
                        if (!Physics.Raycast(cam, dir, out RaycastHit hit, LumiReach, mask, QueryTriggerInteraction.Ignore)) continue;
                        AddLumiSpot(hit.point + hit.normal * 0.01f, now);
                    }
                }
            }
            else lumiSprayIn = 0f;

            // spent spots go
            for (int i = lumiSpots.Count - 1; i >= 0; i--)
                if (now - lumiSpots[i].w > LumiGlowSecs + LumiFadeSecs) { lumiSpots.RemoveAt(i); lumiDirty = true; }

            bool on = lumiSpots.Count > 0;
            if (on || lumiWasOn)
            {
                if (lumiTex == null) lumiTex = MakeTex(MaxLumiSpots, 1, TextureFormat.RGBAFloat);
                if (lumiDirty)
                {
                    Vector3 lo = new(1e9f, 1e9f, 1e9f), hi = new(-1e9f, -1e9f, -1e9f);
                    for (int i = 0; i < lumiSpots.Count; i++)
                    {
                        var s = lumiSpots[i];
                        lumiTex.SetPixel(i, 0, new Color(s.x, s.y, s.z, s.w));
                        lo = new Vector3(Math.Min(lo.x, s.x), Math.Min(lo.y, s.y), Math.Min(lo.z, s.z));
                        hi = new Vector3(Math.Max(hi.x, s.x), Math.Max(hi.y, s.y), Math.Max(hi.z, s.z));
                    }
                    lumiTex.Apply(false);
                    // the shader only looks for spots inside this box (the rest of the map stays cheap)
                    Shader.SetGlobalVector(Id("_CFLumiMin"), new Vector4(lo.x - 0.5f, lo.y - 0.5f, lo.z - 0.5f, 0));
                    Shader.SetGlobalVector(Id("_CFLumiMax"), new Vector4(hi.x + 0.5f, hi.y + 0.5f, hi.z + 0.5f, 0));
                    lumiLo = lo; lumiHi = hi;
                    ghostBoxDirty = true;
                    lumiDirty = false;
                }
                Shader.SetGlobalTexture(Id("_CFLumiSpots"), lumiTex);
                Shader.SetGlobalVector(Id("_CFLumi"), new Vector4(lumiSpots.Count, now, Math.Clamp(Settings.LuminolGlow.Value, 0f, 3f), LumiGlowSecs));
            }
            lumiWasOn = on;
            ShowGhosts(on, lumiLo, lumiHi);                       // recycled patches glow too, near the spray
        }
        catch (Exception e)
        {
            lumiSpots.Clear();
            Shader.SetGlobalVector(Id("_CFLumi"), Vector4.zero);
            if (Settings.DebugLog.Value) Plugin.L.LogWarning($"Sanguine: luminol failed: {e.Message}");
        }
    }

    private void AddLumiSpot(Vector3 p, float now)
    {
        // a fresh spray over a patch already wet restarts it instead of piling up spots
        for (int i = 0; i < lumiSpots.Count; i++)
        {
            var s = lumiSpots[i];
            float dx = s.x - p.x, dy = s.y - p.y, dz = s.z - p.z;
            if (dx * dx + dy * dy + dz * dz < 0.15f * 0.15f)
            {
                if (now - s.w > 0.5f) { lumiSpots[i] = new Vector4(s.x, s.y, s.z, Math.Max(s.w, now - 0.5f)); lumiDirty = true; }
                return;
            }
        }
        if (lumiSpots.Count >= MaxLumiSpots) lumiSpots.RemoveAt(0);   // the oldest
        lumiSpots.Add(new Vector4(p.x, p.y, p.z, now));
        lumiDirty = true;
        lumiSprayedSinceLog++;
    }

    private void ClearLuminol()
    {
        lumiSpots.Clear();
        lumiDirty = true;
    }

    private static float Rnd(float a, float b) => a + (float)LumiRng.NextDouble() * (b - a);
    private static readonly System.Random LumiRng = new();

    private string LumiStatus()
    {
        string s = $"luminol: sprayed {lumiSprayedSinceLog} spots, {lumiSpots.Count} glowing";
        lumiSprayedSinceLog = 0;
        return s;
    }
}
