using System;
using ImpactLab;
using UnityEngine;
using UnityEngine.Rendering;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// (108) Our blood in the game's thermal scope (owner: "our blood isnt visible through the new thermal scope added in the newest
/// update"). The scope (ImpactLab.Thermal1086, game 0.10.148b) draws heat into the alpha of its camera's picture right before
/// its image effect, from the game's own pools and stains (which we only hide), and the composite (Thermal1086.Composite86, called
/// from its Post86.OnRenderImage and the drone's feed) turns that alpha into warm. A prefix on Composite86 draws our blood's heat into
/// the same alpha first: one GL quad a patch (live or settled) over where its box falls on the picture, shader Hidden/CarlFlow/Heat
/// (CarlFlowHeat.shader), which finds what the camera saw at each pixel and warms it where it lies on the patch's floor or wall with
/// blood on it, cooling with the blood's age as the game cools its pools (BloodHeat x exp(-age / BloodTau)).
/// Not in VR (the picture is a texture array there).
/// </summary>
internal sealed partial class FlowCore
{
    private Material heatMat;
    internal static int ThermalHook, HeatMarkHook, HeatMarksSkipped;
    private bool thermalBroken;
    private int thermalErrors, thermalFramesSinceLog, thermalQuadsSinceLog, thermalMostQuads, thermalSkippedSinceLog, thermalLogs;
    private string thermalSkipWhy = "";
    private float thermalHot = -1f, thermalTau = -1f;
    private readonly float[] heatVP = new float[16];
    private readonly Vector3[] heatBox = new Vector3[8];

    // (GameHooks.ThermalPrefix) the scope's picture is about to be turned into heat colours
    internal static void OnThermal(Thermal1086.Cam86 v, RenderTexture src)
    {
        var s = self;
        if (s == null || s.thermalBroken || s.heatMat == null || src == null || !s.ready) return;
        var prev = RenderTexture.active;
        try { s.DrawHeat(v, src); }
        catch (Exception e)
        {
            if (++s.thermalErrors < 3) Plugin.L.LogWarning($"Sanguine: blood's heat in the thermal scope: {(s.thermalErrors == 1 ? e.ToString() : e.Message)}");
            else { s.thermalBroken = true; Plugin.L.LogWarning("Sanguine: blood isn't drawn in the thermal scope (it failed)"); }
        }
        try { RenderTexture.active = prev; } catch { }
    }

    private void DrawHeat(Thermal1086.Cam86 v, RenderTexture src)
    {
        var cam = v != null ? v.cam : null;
        if (cam == null) { HeatSkip("no camera"); return; }
        if (cam.stereoEnabled) { HeatSkip("VR: its picture is two"); return; }
        float hot = 0.6f, tau = 90f;
        try { hot = Thermal1086.BloodHeat; tau = Thermal1086.BloodTau; } catch { }
        if (!(hot > 0.01f) || hot > 4f) hot = 0.6f;
        if (!(tau > 1f)) tau = 90f;
        thermalHot = hot; thermalTau = tau;
        float now = Time.time, cold = tau * 5f;

        // the camera: world -> clip on our side for the boxes, and its projection and place for the shader
        // (cameraToWorldMatrix and Material.SetMatrix are stripped in the game: the camera's frame is read off worldToCameraMatrix's rows,
        // right, up and back, and its place = -(rows^T x its last column))
        UnityEngine.Matrix4x4 P = cam.projectionMatrix, W = cam.worldToCameraMatrix;
        HeatMul(P, W, heatVP);
        heatMat.SetVector(Id("_CFHeatProj"), new UnityEngine.Vector4(P.m00, P.m11, P.m02, P.m12));
        var rr = new Vector3(W.m00, W.m01, W.m02); var ru = new Vector3(W.m10, W.m11, W.m12); var rb = new Vector3(W.m20, W.m21, W.m22);
        var cp = (rr * W.m03 + ru * W.m13 + rb * W.m23) * -1f;
        heatMat.SetVector(Id("_CFHeatCamP"), new UnityEngine.Vector4(cp.x, cp.y, cp.z, 0f));
        heatMat.SetVector(Id("_CFHeatCamR"), new UnityEngine.Vector4(rr.x, rr.y, rr.z, 0f));
        heatMat.SetVector(Id("_CFHeatCamU"), new UnityEngine.Vector4(ru.x, ru.y, ru.z, 0f));
        heatMat.SetVector(Id("_CFHeatCamF"), new UnityEngine.Vector4(-rb.x, -rb.y, -rb.z, 0f));
        heatMat.SetVector(Id("_CFHeatK"), new UnityEngine.Vector4(hot, tau, ThermalFlip(src) ? 1f : 0f, 0f));

        RenderTexture.active = src;
        int quads = 0;
        // live patches
        if (slots != null && sCur != null && bedRT != null)
        {
            heatMat.SetTexture(Id("_CFHeatState"), sCur);
            heatMat.SetTexture(Id("_CFHeatBed"), bedRT);
            heatMat.SetVector(Id("_CFHeatAtlas"), new UnityEngine.Vector4(A, invA, 0f, 0f));
            foreach (var t in slots)
            {
                if (t == null || !t.Ready || t.View == null || now - t.LastFed > cold) continue;
                if (HeatQuad(t, t.View.Rect)) quads++;
            }
        }
        // settled ones, drawn from their store
        if (settled.Count > 0 && stState != null && stBed != null)
        {
            heatMat.SetTexture(Id("_CFHeatState"), stState);
            heatMat.SetTexture(Id("_CFHeatBed"), stBed);
            float px = stPerRow * R;
            heatMat.SetVector(Id("_CFHeatAtlas"), new UnityEngine.Vector4(px, 1f / px, 0f, 0f));
            foreach (var st in settled)
            {
                var t = st.T;
                if (t == null || st.View == null || now - t.LastFed > cold) continue;
                if (HeatQuad(t, SettledRect(st.Slot))) quads++;
            }
        }
        thermalFramesSinceLog++;
        thermalQuadsSinceLog += quads;
        thermalMostQuads = Math.Max(thermalMostQuads, quads);
        if (Settings.DebugLog.Value && thermalLogs < 3 && quads > 0)
        {
            thermalLogs++;
            Plugin.L.LogInfo($"Sanguine: blood's heat drawn for the thermal scope ('{cam.name}', picture {src.width} x {src.height}, msaa {src.antiAliasing}{(ThermalFlip(src) ? ", stored upside down" : "")}): {quads} patches, fresh blood {hot:0.00} cooling over {tau:0} s");
        }
    }

    private void HeatSkip(string why)
    {
        thermalSkippedSinceLog++;
        if (why != thermalSkipWhy && Settings.DebugLog.Value) Plugin.L.LogInfo($"Sanguine: blood's heat not drawn for the thermal scope: {why}");
        thermalSkipWhy = why;
    }

    // (the picture comes upside down only with MSAA on Direct3D-like APIs; the bench shows which, see CLAUDE.md item 108)
    private static bool ThermalFlip(RenderTexture src) => false;

    private bool HeatQuad(Tile t, UnityEngine.Vector4 rect)
    {
        float lo = t.Lo - 0.03f, hi = t.Hi + 0.05f;
        if (!(hi > lo) || hi - lo > 3f) { lo = -0.1f; hi = 0.2f; }
        Vector3 o, u, vv, n;
        if (t.IsWall) { o = t.Origin; u = t.U; vv = t.V; n = t.N; }
        else { o = new Vector3(t.X0, t.BaseY, t.Z0); u = new Vector3(1f, 0f, 0f); vv = new Vector3(0f, 0f, 1f); n = new Vector3(0f, 1f, 0f); }
        int k = 0;
        for (int a = 0; a < 2; a++)
            for (int b = 0; b < 2; b++)
                for (int c = 0; c < 2; c++)
                    heatBox[k++] = o + u * (a * S) + vv * (b * S) + n * (c == 0 ? lo : hi);
        // where it can be on the picture
        float x0 = 1f, y0 = 1f, x1 = 0f, y1 = 0f;
        int behind = 0, left = 0, right = 0, below = 0, above = 0;
        for (int i = 0; i < 8; i++)
        {
            var p = heatBox[i];
            float cx = heatVP[0] * p.x + heatVP[1] * p.y + heatVP[2] * p.z + heatVP[3];
            float cy = heatVP[4] * p.x + heatVP[5] * p.y + heatVP[6] * p.z + heatVP[7];
            float cw = heatVP[12] * p.x + heatVP[13] * p.y + heatVP[14] * p.z + heatVP[15];
            if (cw <= 1e-4f) { behind++; continue; }
            float sx = cx / cw * 0.5f + 0.5f, sy = cy / cw * 0.5f + 0.5f;
            if (sx < 0f) left++; else if (sx > 1f) right++;
            if (sy < 0f) below++; else if (sy > 1f) above++;
            x0 = Math.Min(x0, sx); x1 = Math.Max(x1, sx); y0 = Math.Min(y0, sy); y1 = Math.Max(y1, sy);
        }
        if (behind == 8 || left == 8 || right == 8 || below == 8 || above == 8) return false;
        if (behind > 0) { x0 = 0f; y0 = 0f; x1 = 1f; y1 = 1f; }        // (round the camera: all of the picture, the shader sorts it out)
        x0 = Math.Clamp(x0, 0f, 1f); x1 = Math.Clamp(x1, 0f, 1f); y0 = Math.Clamp(y0, 0f, 1f); y1 = Math.Clamp(y1, 0f, 1f);
        if (x1 - x0 < 1e-5f || y1 - y0 < 1e-5f) return false;
        heatMat.SetVector(Id("_CFHeatScreen"), new UnityEngine.Vector4(x0, y0, x1 - x0, y1 - y0));
        heatMat.SetVector(Id("_CFHeatRect"), rect);
        heatMat.SetVector(Id("_CFHeatO"), new UnityEngine.Vector4(o.x, o.y, o.z, S));
        heatMat.SetVector(Id("_CFHeatU"), new UnityEngine.Vector4(u.x, u.y, u.z, 0f));
        heatMat.SetVector(Id("_CFHeatV"), new UnityEngine.Vector4(vv.x, vv.y, vv.z, 0f));
        heatMat.SetVector(Id("_CFHeatN"), new UnityEngine.Vector4(n.x, n.y, n.z, t.IsWall ? 1f : 0f));
        if (!heatMat.SetPass(0)) { thermalBroken = true; Plugin.L.LogWarning("Sanguine: the heat shader can't run on this GPU (blood isn't drawn in the thermal scope)"); return false; }
        GL.Begin(GLQuads);
        GL.Vertex3(0f, 0f, 0f);
        GL.Vertex3(1f, 0f, 0f);
        GL.Vertex3(1f, 1f, 0f);
        GL.Vertex3(0f, 1f, 0f);
        GL.End();
        return true;
    }

    // a = P x W, row-major into m (m[r * 4 + c])
    private static void HeatMul(UnityEngine.Matrix4x4 a, UnityEngine.Matrix4x4 b, float[] m)
    {
        float[] A_ = { a.m00, a.m01, a.m02, a.m03, a.m10, a.m11, a.m12, a.m13, a.m20, a.m21, a.m22, a.m23, a.m30, a.m31, a.m32, a.m33 };
        float[] B_ = { b.m00, b.m01, b.m02, b.m03, b.m10, b.m11, b.m12, b.m13, b.m20, b.m21, b.m22, b.m23, b.m30, b.m31, b.m32, b.m33 };
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 4; c++)
                m[r * 4 + c] = A_[r * 4] * B_[c] + A_[r * 4 + 1] * B_[4 + c] + A_[r * 4 + 2] * B_[8 + c] + A_[r * 4 + 3] * B_[12 + c];
    }

    private string ThermalStatus()
    {
        string s = thermalFramesSinceLog == 0 && thermalSkippedSinceLog == 0
            ? $"thermal scope: not in use (hook {ThermalHook}{(heatMat == null ? ", NO heat shader" : "")})"
            : $"thermal scope: blood's heat drawn in {thermalFramesSinceLog} frames (patches at most {thermalMostQuads}, fresh blood {thermalHot:0.00}, cooling over {thermalTau:0} s; not drawn {thermalSkippedSinceLog}x{(thermalSkipWhy != "" ? $": {thermalSkipWhy}" : "")}{(thermalBroken ? ", BROKEN" : "")}; the game's hidden blood left cold {HeatMarksSkipped}x, hook {HeatMarkHook})";
        thermalFramesSinceLog = thermalQuadsSinceLog = thermalMostQuads = thermalSkippedSinceLog = 0;
        HeatMarksSkipped = 0;
        return s;
    }
}
