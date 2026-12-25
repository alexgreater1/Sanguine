using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using Vector2 = CarlFlow.V2;
using Vector3 = CarlFlow.V3;
using Vector4 = CarlFlow.V4;

namespace CarlFlow;

/// <summary>
/// Capture key (0.6.4, CaptureKey, default F9): one press saves what the owner sees and the numbers
/// behind it, so a look problem can be checked against real data instead of guessed at.
/// Into BepInEx/Sanguine captures/&lt;time&gt;/: view.png (the player camera rendered into a texture,
/// read back without a stall, written by a small PNG encoder here: the game's ScreenCapture and
/// ImageConversion calls are not used), info.txt (camera, what the crosshair is on, the patch
/// there, the last status line) and cells.csv (the fluid under the crosshair: a 64 x 64 cell
/// window of depth, stain, age, oxidation, drawn depth / residue and floor height, in mm and s).
/// Plus a copy of the config file.
/// </summary>
internal sealed partial class FlowCore
{
    private string lastStatusLine = "";
    private RenderTexture capRT, capCells;
    private Texture2D capCpu;
    private AsyncGPUReadbackRequest capReq;
    private bool capPending;
    private string capDir;
    private int capW, capH;
    private float capStarted;
    private int capturesTaken;

    private void UpdateCapture()
    {
        if (capPending) { FinishViewCapture(); return; }
        if (!KeyPressed(MopKeyOf(Settings.CaptureKey.Value))) return;
        try
        {
            capDir = Path.Combine(BepInEx.Paths.BepInExRootPath, "Sanguine captures", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(capDir);
            var sb = new StringBuilder();
            sb.AppendLine($"Sanguine {Plugin.Version} capture {DateTime.Now:yyyy-MM-dd HH:mm:ss}, game time {Time.time:0.0} s, frame {Time.frameCount}");
            WriteCaptureInfo(sb);
            try { var cc = viewCam != null ? viewCam : Camera.main; if (cc != null) sb.AppendLine().Append(OurMaps.LightReport((Vector3)cc.transform.position, 3.5f)); } catch (Exception e) { sb.AppendLine($"renderers' light: {e.Message}"); }
            File.WriteAllText(Path.Combine(capDir, "info.txt"), sb.ToString());
            try { File.Copy(Path.Combine(BepInEx.Paths.ConfigPath, "carlflow.bloodfluid.cfg"), Path.Combine(capDir, "carlflow.bloodfluid.cfg"), true); } catch { }
            StartViewCapture();
            capturesTaken++;
            Plugin.L.LogInfo($"Sanguine: capture saved to {capDir}");
            SanguineMenu.Note($"Sanguine: capture saved (BepInEx/Sanguine captures/{Path.GetFileName(capDir)})");
            StartLagTest();
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning($"Sanguine: capture failed: {e.Message}");
            SanguineMenu.Note("Sanguine: capture failed (see the log)");
        }
    }

    private void WriteCaptureInfo(StringBuilder sb)
    {
        CameraPos(out Vector3 cam);
        Vector3 fwd = Vector3.forward;
        try { if (viewCam != null) fwd = viewCam.transform.forward; } catch { }
        sb.AppendLine($"camera at ({cam.x:0.###}, {cam.y:0.###}, {cam.z:0.###}) looking ({fwd.x:0.###}, {fwd.y:0.###}, {fwd.z:0.###}); " +
                      $"tile size {S} m, {R} cells ({cell * 1000f:0.##} mm each); live tiles {LiveTileCount()}/{T * T}; draw layer {drawLayer}");
        if (!Physics.Raycast(cam, fwd, out RaycastHit hit, 40f, SurfacesMask(), QueryTriggerInteraction.Ignore))
        {
            sb.AppendLine("crosshair: on nothing within 40 m");
        }
        else
        {
            string cn = "?"; int cl = -1;
            try { var go = hit.collider.gameObject; cn = go.name; cl = go.layer; } catch { }
            var p = hit.point;
            sb.AppendLine($"crosshair: ({p.x:0.###}, {p.y:0.###}, {p.z:0.###}) normal ({hit.normal.x:0.##}, {hit.normal.y:0.##}, {hit.normal.z:0.##}), " +
                          $"{hit.distance:0.##} m away, on '{cn}' layer {cl} '{LayerMask.LayerToName(Math.Max(cl, 0))}'");
            // what a ray on every layer (triggers too) hits first: things blood ignores that may still be drawn on the floor
            if (Physics.Raycast(cam, fwd, out RaycastHit any, hit.distance + 0.05f, ~0, QueryTriggerInteraction.Collide) && any.distance < hit.distance - 0.0005f)
            {
                string an = "?"; int al = -1;
                try { var go = any.collider.gameObject; an = go.name; al = go.layer; } catch { }
                sb.AppendLine($"  first hit on any layer: '{an}' layer {al} '{LayerMask.LayerToName(Math.Max(al, 0))}' trigger {any.collider.isTrigger}, " +
                              $"{(hit.distance - any.distance) * 1000f:0.#} mm before the blood's surface, at y {any.point.y:0.####}");
            }
            else sb.AppendLine("  nothing on other layers in front of it (a renderer with no collider can't be seen this way)");
            var t = TileContaining(p, out var st);
            if (t == null) sb.AppendLine("  no fluid patch there");
            else
            {
                float now = Time.time;
                sb.AppendLine($"  {(st != null ? $"SETTLED patch (store slot {st.Slot}, settled {now - st.At:0} s ago, dried to {now - st.DriedAt:0.0} s ago, liquid {st.Liquid})" : $"live patch {t.Index}")}: " +
                              $"{(t.IsWall ? (t.IsCeiling ? "ceiling" : "wall") : "floor")}, ready {t.Ready}, deepest {t.MaxDepth * 1000f:0.###} mm, " +
                              $"wet {now - t.LastWet:0.0} s ago, fed {now - t.LastFed:0.0} s ago, corner ({t.Origin.x:0.##}, {t.Origin.y:0.##}, {t.Origin.z:0.##})");
                int cx = Math.Clamp((int)(t.LocalU(p) / cell), 0, R - 1), cz = Math.Clamp((int)(t.LocalV(p) / cell), 0, R - 1);
                sb.AppendLine($"  crosshair cell ({cx}, {cz}); cells.csv: the 64 x 64 window round it");
                WriteCells(t, st, cx, cz);
            }
        }
        WriteLooseInfo(sb);
        GunCaptureInfo(sb);
        sb.AppendLine();
        sb.AppendLine("last status line (DebugLog):");
        sb.AppendLine(lastStatusLine.Length > 0 ? lastStatusLine : "(none yet: DebugLog is off or 5 s haven't passed)");
    }

    private int LiveTileCount()
    {
        int n = 0;
        foreach (var t in slots) if (t != null) n++;
        return n;
    }

    // the live or settled tile whose square holds p (walls: within 15 cm of its plane)
    private Tile TileContaining(Vector3 p, out SettledTile st)
    {
        st = null;
        foreach (var t in slots) if (t != null && Holds(t, p)) return t;
        foreach (var s in settled) if (Holds(s.T, p)) { st = s; return s.T; }
        return null;
    }

    private bool Holds(Tile t, Vector3 p)
    {
        float u = t.LocalU(p), v = t.LocalV(p);
        if (u < 0f || v < 0f || u >= S || v >= S) return false;
        if (t.IsWall) return MathF.Abs(Vector3.Dot(p - t.Origin, t.N)) < 0.15f;
        return MathF.Abs(p.y - t.BaseY) < 0.9f;
    }

    // the tile's state and drawn depth, read back (a one-off stall), round the crosshair cell
    private void WriteCells(Tile t, SettledTile st, int cx, int cz)
    {
        capCells ??= MakeRT(R, R, RenderTextureFormat.ARGBFloat, FilterMode.Point, "CarlFlowCaptureCells");
        if (capCpu == null || capCpu.width != R) capCpu = MakeTex(R, R, TextureFormat.RGBAFloat);
        Vector4 rect = st != null ? SettledRect(st.Slot) : TileRect(t.Index);
        var prev = RenderTexture.active;
        CopyRect(st != null ? stState : sCur, rect, capCells, FullRect);
        var state = ReadNow(capCells, capCpu, R, R);
        var stateC = new Color[R * R];
        for (int i = 0; i < R * R; i++) stateC[i] = state[i];
        CopyRect(st != null ? stShow : showRT, rect, capCells, FullRect);
        var show = ReadNow(capCells, capCpu, R, R);
        RenderTexture.active = prev;
        var sb = new StringBuilder();
        sb.AppendLine("cx,cz,depth_mm,stain_mm,age_s,oxidation,show_depth_mm,show_residue_mm,floor_mm_over_base,crosshair");
        int x0 = Math.Clamp(cx - 32, 0, R - 64), z0 = Math.Clamp(cz - 32, 0, R - 64);
        for (int z = z0; z < z0 + 64; z++)
            for (int x = x0; x < x0 + 64; x++)
            {
                int i = z * R + x;
                var s = stateC[i];
                var w = show[i];
                float bed = t.Bed[i];
                string b = MathF.Abs(bed) > 500f ? (bed > 0 ? "blocked" : "dropoff") : $"{((t.IsWall ? t.Off[i] : bed - t.BaseY) * 1000f):0.##}";
                sb.Append(x).Append(',').Append(z).Append(',')
                  .Append((s.r * 1000f).ToString("0.####")).Append(',').Append((s.g * 1000f).ToString("0.####")).Append(',')
                  .Append(s.b.ToString("0.#")).Append(',').Append(s.a.ToString("0.###")).Append(',')
                  .Append((w.r * 1000f).ToString("0.####")).Append(',').Append((w.g * 1000f).ToString("0.####")).Append(',')
                  .Append(b).Append(',').Append(x == cx && z == cz ? "1" : "").AppendLine();
            }
        File.WriteAllText(Path.Combine(capDir, "cells.csv"), sb.ToString());
    }

    // the player camera, rendered once more into a texture and read back over the next frames
    private void StartViewCapture()
    {
        if (viewCam == null) return;
        try
        {
            capW = Math.Max(16, viewCam.pixelWidth);
            capH = Math.Max(16, viewCam.pixelHeight);
            if (capRT == null || capRT.width != capW || capRT.height != capH)
            {
                if (capRT != null) { try { capRT.Release(); UnityEngine.Object.Destroy(capRT); } catch { } }
                capRT = new RenderTexture(capW, capH, 24, RenderTextureFormat.ARGB32) { name = "CarlFlowCaptureView" };
                capRT.Create();
            }
            var keep = viewCam.targetTexture;
            viewCam.targetTexture = capRT;
            viewCam.Render();
            viewCam.targetTexture = keep;
            capReq = AsyncGPUReadback.Request(capRT, 0, (Il2CppSystem.Action<AsyncGPUReadbackRequest>)null);
            capPending = true;
            capStarted = Time.unscaledTime;
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: capture: no picture ({e.Message})"); }
    }

    private void FinishViewCapture()
    {
        try
        {
            if (!capReq.done)
            {
                if (Time.unscaledTime - capStarted > 5f) { capPending = false; Plugin.L.LogWarning("Sanguine: capture: the picture never came back"); }
                return;
            }
            capPending = false;
            if (capReq.hasError) { Plugin.L.LogWarning("Sanguine: capture: reading the picture back failed"); return; }
            int bytes = capW * capH * 4;
            if (capReq.layerDataSize < bytes) { Plugin.L.LogWarning($"Sanguine: capture: picture came back {capReq.layerDataSize} bytes, expected {bytes}"); return; }
            var px = new byte[bytes];
            Marshal.Copy(capReq.GetDataRaw(0), px, 0, bytes);
            File.WriteAllBytes(Path.Combine(capDir, "view.png"), Png(px, capW, capH));
        }
        catch (Exception e) { capPending = false; Plugin.L.LogWarning($"Sanguine: capture: picture not written ({e.Message})"); }
    }

    // RGBA32 rows bottom-up (as read back) -> PNG (RGB, rows top-down)
    private static byte[] Png(byte[] rgba, int w, int h)
    {
        var raw = new byte[(w * 3 + 1) * h];
        int o = 0;
        for (int y = h - 1; y >= 0; y--)
        {
            raw[o++] = 0;
            int r = y * w * 4;
            for (int x = 0; x < w; x++, r += 4) { raw[o++] = rgba[r]; raw[o++] = rgba[r + 1]; raw[o++] = rgba[r + 2]; }
        }
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        BE(ihdr, 0, (uint)w); BE(ihdr, 4, (uint)h);
        ihdr[8] = 8; ihdr[9] = 2;                                    // 8 bits, RGB
        Chunk(ms, "IHDR", ihdr);
        using (var z = new MemoryStream())
        {
            using (var zs = new ZLibStream(z, System.IO.Compression.CompressionLevel.Fastest, true)) zs.Write(raw, 0, raw.Length);
            Chunk(ms, "IDAT", z.ToArray());
        }
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    private static void BE(byte[] b, int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }

    private static uint[] crcTable;

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        BE(len, 0, (uint)data.Length);
        s.Write(len);
        var td = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, 0, 4, td, 0);
        Buffer.BlockCopy(data, 0, td, 4, data.Length);
        s.Write(td);
        if (crcTable == null)
        {
            crcTable = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                crcTable[n] = c;
            }
        }
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in td) crc = crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        var cb = new byte[4];
        BE(cb, 0, crc ^ 0xFFFFFFFFu);
        s.Write(cb);
    }
}
