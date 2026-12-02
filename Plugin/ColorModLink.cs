using System;
using System.Reflection;
using UnityEngine;

namespace CarlFlow;

/// <summary>
/// Follows CARL Blood Colors (finn.carl.bloodcolors) when it is installed: whatever blood colour
/// is picked there (a preset, Rainbow, or a custom colour from the F10 wheel) the fluid takes on
/// as well, live. Nothing is changed in that mod: its current choice is read from its plugin
/// object each frame (the fields `active`, `preset`, `customColor`, `rainbowTint` and `Colors`).
/// If the mod is missing, or a future version renames those, CarlFlow simply keeps its own
/// BloodColor.
/// </summary>
internal static class ColorModLink
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const int Original = 0, Black = 7, Rainbow = 9, Custom = 10;

    private static FieldInfo activeF, presetF, customF, rainbowF, colorsF, opacityF;

    /// The picker's "stain and droplet opacity" (1 = solid; also when the mod isn't there).
    /// It applies with every preset, Original included.
    internal static float Opacity()
    {
        if (broken || !Settings.FollowColorMod.Value || opacityF == null) return 1f;
        if (!found && !Find()) return 1f;
        try
        {
            object plugin = activeF.GetValue(null);
            if (plugin == null) return 1f;
            return Math.Clamp((float)opacityF.GetValue(plugin), 0f, 1f);
        }
        catch { opacityF = null; return 1f; }
    }
    private static bool found, broken;
    private static float lookAgainAt;
    private static int loggedPreset = -2;

    /// The colour the fluid should use now, in the shader's colour space, or false to keep Sanguine's own.
    internal static bool TryGetColor(Vector4 ownColor, out Vector4 color)
    {
        color = ownColor;
        if (broken || !Settings.FollowColorMod.Value) return false;
        if (!found && !Find()) return false;
        try
        {
            object plugin = activeF.GetValue(null);
            if (plugin == null) return false;
            int preset = (int)presetF.GetValue(plugin);
            if (preset != loggedPreset)
            {
                loggedPreset = preset;
                Plugin.L.LogInfo($"Sanguine: following CARL Blood Colors, preset {preset}{(preset == Original ? " (Original: Sanguine's own BloodColor)" : "")}");
            }
            if (preset == Original) return false;
            if (preset == Black) { color = new Vector4(0.05f, 0.05f, 0.05f, 1f); return true; }

            Color tint;
            if (preset == Rainbow) tint = (Color)rainbowF.GetValue(plugin);
            else if (preset == Custom) tint = (Color)customF.GetValue(plugin);
            else
            {
                var colors = (Color[])colorsF.GetValue(null);
                if (colors == null || preset < 0 || preset >= colors.Length) return false;
                tint = colors[preset];
            }
            color = FromTint(tint, ownColor, preset == Custom);
            return true;
        }
        catch (Exception e)
        {
            broken = true;
            Plugin.L.LogWarning($"Sanguine: can't read CARL Blood Colors' colour any more; using Sanguine's own BloodColor. {e.Message}");
            return false;
        }
    }

    // The fluid in the picked hue at the same depth of colour as Sanguine's own blood: the hue
    // scaled so its strongest channel matches the strongest channel of BloodColor (a little
    // under it: coloured blood read brighter than the rest). Light hues (white, yellow, pink,
    // green) are lifted a little so they still read as that colour instead of going muddy. A
    // custom colour keeps the darkness set with the picker's brightness slider.
    private static Vector4 FromTint(Color tint, Vector4 own, bool custom)
    {
        float peak = Math.Max(tint.r, Math.Max(tint.g, tint.b));
        if (peak <= 1e-4f) return new Vector4(0.05f, 0.05f, 0.05f, 1f);
        float r = tint.r / peak, g = tint.g / peak, b = tint.b / peak;
        float lum = 0.3f * r + 0.59f * g + 0.11f * b;
        float ownPeak = Math.Max(own.x, Math.Max(own.y, own.z));
        float k = ownPeak * 0.85f * (1f + 0.55f * Math.Clamp((lum - 0.32f) / 0.68f, 0f, 1f));
        if (custom) k *= peak;
        return new Vector4(Math.Min(1f, r * k), Math.Min(1f, g * k), Math.Min(1f, b * k), 1f);
    }

    private static bool Find()
    {
        if (Time.unscaledTime < lookAgainAt) return false;
        lookAgainAt = Time.unscaledTime + 5f;
        try
        {
            Type type = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = asm.GetType("BloodColorsPlugin", false);
                if (type != null) break;
            }
            if (type == null) return false;                     // not installed (or not loaded yet)
            activeF = type.GetField("active", Any);
            presetF = type.GetField("preset", Any);
            customF = type.GetField("customColor", Any);
            rainbowF = type.GetField("rainbowTint", Any);
            colorsF = type.GetField("Colors", Any);
            opacityF = type.GetField("opacity", Any);
            if (opacityF != null && opacityF.FieldType != typeof(float)) opacityF = null;   // optional
            if (activeF == null || presetF == null || customF == null || rainbowF == null || colorsF == null
                || presetF.FieldType != typeof(int) || customF.FieldType != typeof(Color) || colorsF.FieldType != typeof(Color[]))
            {
                broken = true;
                Plugin.L.LogWarning("Sanguine: found CARL Blood Colors but not the colour it uses (a different version?); using Sanguine's own BloodColor.");
                return false;
            }
            found = true;
            Plugin.L.LogInfo($"Sanguine: CARL Blood Colors found ({type.Assembly.GetName().Version}); the fluid follows its colour.");
            return true;
        }
        catch (Exception e)
        {
            broken = true;
            Plugin.L.LogWarning($"Sanguine: could not look for CARL Blood Colors: {e.Message}");
            return false;
        }
    }
}
