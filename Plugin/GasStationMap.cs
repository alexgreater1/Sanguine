using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using ImpactLab;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Vector3 = CarlFlow.V3;
using Object = UnityEngine.Object;

namespace CarlFlow;

/// <summary>
/// (131) Sanguine's own maps, built in the Unity editor (UnityProject/Assets/SanguineMaps/Editor: GasStation.cs, Slaughterhouse.cs), their light
/// baked there into textures of their own (the game can't give a renderer a lightmap). Each map is one prefab "Map" in maps/&lt;key&gt;.bundle beside
/// the DLL (with its light probes "Probes"); a small picture for the map list in &lt;key&gt;.thumb. Added to LabMaps.All; its Build puts a copy of the
/// prefab under the game's map root and sets the night: fog, ambient, more pixel lights, light probes. All of it is put back on any other map.
/// (136) Shared by every map: night, probes and Token for whichever is current; the slaughterhouse's fluorescent tubes flicker (FlickerFrame).
/// </summary>
internal sealed class OurMap
{
    internal string Key = "", Title = "", Short = "", Description = "", Name = "";
    internal Func<bool> Enabled = () => true;
    internal (float X, float Y, float Z, float Yaw)[] Spots = Array.Empty<(float, float, float, float)>();
    internal UnityEngine.Vector3 Start, ThumbEye, ThumbAt;
    internal float StartYaw, FarClip = 400f, ShadowDistance = 45f;
    internal Color FogColor, Ambient = new(0.03f, 0.03f, 0.04f), AmbientNoProbes = new(0.1f, 0.09f, 0.085f);
    internal float FogDensity = 0.024f, FogStart = 8f, FogEnd = 75f;
    internal int PixelLights = 14;
    internal float FogInside = -1f;              // (161) >= 0: the fog where the camera is inside InsideMin..InsideMax (easing over 5 m before it); FogDensity outside
    internal UnityEngine.Vector3 InsideMin, InsideMax;
    internal (UnityEngine.Vector3 Min, UnityEngine.Vector3 Max)[] Rooms;    // (178) .. or several of them (houses in a street)
    internal float FogEase = 5f;
    internal float LampNear = 8f;                  // how far past its reach from its room a lamp is out (it fades over the last 4 m) ..
    internal bool LampsBySight;                    // (178) .. and whether it is out too while nothing that it lights can be seen (OurMaps.SeeLamps)
    internal float CellFar;                        // (179) > 0: a house's rooms farther off than this aren't drawn: a glow in its windows stands for them ("Far windows ..")
    internal float PineNear;                       // (179) .. pines nearer than this with all their branches ("Pines N"), the others as pictures ("Far pines N")
    internal int SoakElse;                       // (178) the kind of ground everywhere outside its zones (FlowCore.Soak.cs)
    internal Vector2 GoreAir;                    // (158) our gore held to that much light: least, share of what is really there (0, 0: not held; CarlFlowGoreLight.cginc)
    internal bool Day;                           // (147) a map by daylight (what "night" sets is then its haze and sky light)
    internal Func<Vector3, List<FlowCore.SoakZone>> Zones = _ => new List<FlowCore.SoakZone>();

    private MapDefinition def;
    internal AssetBundle Bundle;
    private GameObject prefab;
    private bool failed, loadFailed, buildFailed;
    internal int Added, Built, TokensFound;
    internal GameObject Live;
    internal float BuiltAt = -99f;
    internal int Resets;

    /// <summary>(155) The game's "reset" clears its own things and mends its own maps; ours stayed as it was (a playtester: "glass doesn't respawn when you
    /// reset the gas station map"): glass, pumps, tanks, bars, the crane's load. Put up anew under the same root, before the game places its CARLs; everything of
    /// ours that runs a map finds the new one by itself.</summary>
    internal bool PutUpAnew()
    {
        if (Live == null || Live.WasCollected || prefab == null || Time.realtimeSinceStartup - BuiltAt < 2f) return false;
        var old = Live;
        var root = old.transform.parent;
        old.SetActive(false);
        Object.Destroy(old);
        Live = null;
        Build(root);
        if (Live == null) return false;
        Physics.SyncTransforms();
        Resets++;
        return true;
    }
    internal bool Ours;
    internal string Why = "";
    internal LightProbes Probes, ProbesDark;
    internal bool DarkLooked;
    internal bool ProbesBroken, ProbesLooked;
    internal IntPtr tokenSaidFor;
    internal string BundleName => Key + ".bundle";

    internal void Register()
    {
        if (failed || !Enabled()) return;
        try
        {
            var all = LabMaps.All;
            if (all == null || all.Length == 0) return;
            for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].Key == Key) return;
            if (!File.Exists(Path.Combine(OurMaps.FolderOf(BundleName), BundleName))) { failed = true; Why = $"not installed (Sanguine Maps: plugins/SanguineMaps/{BundleName} missing)"; Plugin.L.LogInfo($"Sanguine: the {Name} map isn't installed ({BundleName} not in {OurMaps.NewFolder} nor {OurMaps.OldFolder}): get the Sanguine Maps download"); return; }
            def ??= Make();
            var n = new Il2CppReferenceArray<MapDefinition>(all.Length + 1);
            for (int i = 0; i < all.Length; i++) n[i] = all[i];
            n[all.Length] = def;
            LabMaps.All = n;
            Added++;
            Plugin.L.LogInfo($"Sanguine: map '{Title}' ({Name}) added to the game's maps ({n.Length} now)");
        }
        catch (Exception e) { failed = true; Why = "couldn't be added"; Plugin.L.LogWarning($"Sanguine: the {Name} map couldn't be added: {e}"); }
    }

    private MapDefinition Make()
    {
        var lab = LabMaps.Lab;
        var m = new MapDefinition();
        m.Key = Key;
        m.Title = Title;
        m.Short = Short;
        m.Description = Description;
        m.ResetNotice = lab != null ? lab.ResetNotice : "";
        m.Thumbnail = Key;
        try { m.thumb = Thumb(); } catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the {Name}'s picture didn't load: {e.Message}"); }
        m.looked = true;
        m.ThumbEye = ThumbEye;
        m.ThumbAt = ThumbAt;
        m.Start = Start;
        m.StartYaw = StartYaw;
        m.Outdoors = false;                 // (its own sky and light: not the game's outdoor look)
        m.FarClip = FarClip;
        m.ShadowDistance = ShadowDistance;
        m.PrebuildNav = false;
        m.Modes = new Il2CppStructArray<GameMode>(new[] { GameMode.Sandbox });
        m.Build = (Il2CppSystem.Action<Transform>)(System.Action<Transform>)Build;
        m.Specimens = (Il2CppSystem.Action<Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3>, Il2CppSystem.Collections.Generic.List<Quaternion>>)
            (System.Action<Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3>, Il2CppSystem.Collections.Generic.List<Quaternion>>)Specimens;
        m.Props = (Il2CppSystem.Action<Il2CppSystem.Collections.Generic.List<GameObject>>)(System.Action<Il2CppSystem.Collections.Generic.List<GameObject>>)(_ => { });
        return m;
    }

    private void Specimens(Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3> at, Il2CppSystem.Collections.Generic.List<Quaternion> facing)
    {
        try
        {
            foreach (var s in Spots) { at.Add(new UnityEngine.Vector3(s.X, s.Y, s.Z)); facing.Add(Quaternion.Euler(0f, s.Yaw, 0f)); }
        }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the {Name}'s CARLs couldn't be placed: {e}"); }
    }

    private bool Load()
    {
        if (prefab != null) return true;
        if (loadFailed) return false;
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (Bundle == null)
            {
                Bundle = AssetBundle.LoadFromMemoryAsync(File.ReadAllBytes(Path.Combine(OurMaps.FolderOf(BundleName), BundleName))).assetBundle;   // (LoadFromFile / LoadFromFileAsync are stripped)
                if (Bundle == null) throw new Exception($"{BundleName} didn't open (made with another Unity version?)");
            }
            var p = NativeLoad.LoadObject(Bundle, "Map", Il2CppType.Of<GameObject>());
            if (p == IntPtr.Zero) throw new Exception("no 'Map' in it");
            prefab = new GameObject(p);
            Plugin.L.LogInfo($"Sanguine: the {Name} loaded in {sw.ElapsedMilliseconds} ms ('{prefab.name}')");
            return true;
        }
        catch (Exception e) { loadFailed = true; Why = "its bundle didn't load"; Plugin.L.LogWarning($"Sanguine: the {Name} map didn't load: {e}"); return false; }
    }

    private void Build(Transform root)
    {
        try
        {
            if (!Load()) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var go = new GameObject(Object.Instantiate((Object)prefab, root, false).Pointer);   // (the plain one: generic methods fail in this game, and (Object, Transform) is stripped)
            go.name = Title;
            Live = go;
            go.transform.localPosition = UnityEngine.Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            OurMaps.Switch(this);
            var o = root != null ? (Vector3)root.position : new Vector3(0f, 0f, 0f);
            var zones = Zones(o);
            FlowCore.SetSoakZones(zones, Key, SoakElse);
            Built++;
            BuiltAt = Time.realtimeSinceStartup;
            Plugin.L.LogInfo($"Sanguine: {Name} built in {sw.ElapsedMilliseconds} ms: {zones.Count} patches of ground that soak blood, {Spots.Length} CARLs; {OurMaps.NightSay}");
        }
        catch (Exception e) { if (!buildFailed) { buildFailed = true; Plugin.L.LogWarning($"Sanguine: the {Name} map couldn't be built: {e}"); } }
    }

    internal static FlowCore.SoakZone Zone(Vector3 o, float x0, float z0, float x1, float z1, float y, string name, int kind = 6)
        => new() { Min = new Vector3(o.x + x0, o.y + y - 0.06f, o.z + z0), Max = new Vector3(o.x + x1, o.y + y + 0.06f, o.z + z1), Kind = kind, Name = name };

    /// <summary>(147) As Zone, for ground that goes up and down: from height `y0` to `y1`.</summary>
    internal static FlowCore.SoakZone Deep(Vector3 o, float x0, float z0, float x1, float z1, float y0, float y1, string name, int kind = 6)
        => new() { Min = new Vector3(o.x + x0, o.y + y0, o.z + z0), Max = new Vector3(o.x + x1, o.y + y1, o.z + z1), Kind = kind, Name = name };

    internal string Status()
    {
        if (!Enabled()) return $"{Name} map off";
        if (Added == 0) return $"{Name} map not in the game's list{(Why.Length > 0 ? $": {Why}" : "")}";
        return $"{Name} map in the game's list (built {Built}x, put up anew by a reset {Resets}x{(Ours ? $", {OurMaps.NightSay}" : "")}; Token found {TokensFound}x)";
    }

    // the map list's picture: raw RGBA32 from the editor, "SGTH", width, height, then rows bottom up
    private Texture2D Thumb()
    {
        var path = Path.Combine(OurMaps.FolderOf(BundleName), Key + ".thumb");
        if (!File.Exists(path)) return null;
        var b = File.ReadAllBytes(path);
        if (b.Length < 12 || b[0] != (byte)'S' || b[1] != (byte)'G' || b[2] != (byte)'T' || b[3] != (byte)'H') return null;
        int w = BitConverter.ToInt32(b, 4), h = BitConverter.ToInt32(b, 8);
        if (w <= 0 || h <= 0 || b.Length < 12 + w * h * 4) return null;
        var px = new byte[w * h * 4];
        Buffer.BlockCopy(b, 12, px, 0, px.Length);
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = Title, wrapMode = TextureWrapMode.Clamp };
        var hd = GCHandle.Alloc(px, GCHandleType.Pinned);
        try { t.LoadRawTextureData(hd.AddrOfPinnedObject(), px.Length); t.Apply(false); }
        finally { hd.Free(); }
        return t;
    }
}

/// <summary>Every map of ours: registered, and the night / light probes / Token of the current one.</summary>
internal static class OurMaps
{
    // (138) The maps are a download of their own: BepInEx/plugins/SanguineMaps (bundles and list pictures only; the code that runs them is here).
    // The old place, plugins/Sanguine/maps, still works. The first folder holding that map's bundle is used for it.
    internal static string NewFolder => Path.Combine(Path.GetDirectoryName(Plugin.Folder ?? "") ?? "", "SanguineMaps");
    internal static string OldFolder => Path.Combine(Plugin.Folder ?? "", "maps");
    internal static string FolderOf(string bundle)
    {
        foreach (var d in new[] { NewFolder, OldFolder }) if (File.Exists(Path.Combine(d, bundle))) return d;
        return NewFolder;
    }

    internal static readonly OurMap Gas = new()
    {
        Key = "sanguine_gasstation", Title = "Last Stop", Short = "Gas station", Name = "gas station",
        Description = "A small gas station alone by a dark road at night: pumps under sodium lamps, the store glowing in neon, the propane cage out front.",
        Enabled = () => Settings.MapGasStation.Value,
        // CARLs: by the pumps, in an aisle, behind the counter, out front by the neon, one at the edge of the light (as GasStation.Spots in the editor)
        Spots = new[] { (-4.8f, 0.05f, 2.6f, 160f), (1.6f, 0.05f, 6.0f, 200f), (-2.6f, 0.2f, 18.5f, 180f), (4.4f, 0.2f, 17.8f, -90f), (-5.9f, 0.2f, 13.5f, 160f), (11.5f, 0.05f, 3.0f, 250f), (2.9f, 0.2f, 27.7f, 155f) },
        ThumbEye = new(-10.5f, 4.2f, -9f), ThumbAt = new(1.5f, 1.8f, 10f), Start = new(0f, 0.05f, -3.6f), StartYaw = 0f,
        FogColor = new(0.016f, 0.015f, 0.018f), FogDensity = 0.024f, FogStart = 8f, FogEnd = 75f, GoreAir = new(0.10f, 0.80f),      // (184: owner: brain unshaded, all wounds too bright here)
        Zones = o => new List<FlowCore.SoakZone>
        {
            OurMap.Zone(o, -60f, -5f, -16.15f, 70f, 0f, "grass W"), OurMap.Zone(o, 16.15f, -5f, 60f, 70f, 0f, "grass E"),
            OurMap.Zone(o, -16f, 32.15f, 16f, 70f, 0f, "grass N"), OurMap.Zone(o, -90f, -40f, 90f, -12.5f, 0f, "grass S"),
            OurMap.Zone(o, -15.85f, -4.85f, -9.65f, -3.75f, 0.11f, "planter W"), OurMap.Zone(o, 9.65f, -4.85f, 15.85f, -3.75f, 0.11f, "planter E"),
        },
    };

    internal static readonly OurMap Slaughter = new()
    {
        Key = "sanguine_slaughterhouse", Title = "Plant 4", Short = "Slaughterhouse", Name = "slaughterhouse",
        Description = "A run-down meat plant at night: a kill floor under failing fluorescent tubes, carcasses on the rail, a cold room, a scald tank and a band saw.",
        Enabled = () => Settings.MapSlaughterhouse.Value,
        // CARLs: two on the kill floor, two in the cold room and the office, one in the back hall, one in the yard (as Slaughterhouse.Spots in the editor)
        Spots = new[] { (-6f, 0.12f, 7.5f, 30f), (-8.5f, 0.12f, 13.2f, 120f), (9.5f, 0.12f, 6.4f, 270f), (9.6f, 0.12f, 16.9f, 0f), (-3f, 0.12f, 24f, 90f), (-5f, 0.02f, -4f, 200f) },
        ThumbEye = new(-6f, 1.8f, 1.2f), ThumbAt = new(-6f, 1.9f, 14f), Start = new(-3f, 0.05f, -7f), StartYaw = 0f,
        FarClip = 400f, ShadowDistance = 35f,          // (138: was 300 = the sky dome's radius: straight ahead the dome was cut off and the game's white sky showed)
        FogColor = new(0.018f, 0.018f, 0.02f), FogDensity = 0.03f, FogStart = 6f, FogEnd = 60f,
        Ambient = new(0.02f, 0.02f, 0.024f), AmbientNoProbes = new(0.06f, 0.062f, 0.066f), GoreAir = new(0.10f, 0.80f),      // (174: gore no longer glows in the dark corners)
        Zones = o => new List<FlowCore.SoakZone>
        {
            OurMap.Zone(o, -60f, -14f, -22f, 40f, -0.01f, "gravel W", 4), OurMap.Zone(o, 22f, -14f, 60f, 40f, -0.01f, "gravel E", 4),
        },
    };

    // (145) a steel works at night (UnityProject/Assets/SanguineMaps/Editor/Factory.cs); (146) its machines: FlowCore.Factory.cs
    internal static readonly OurMap Factory = new()
    {
        Key = "sanguine_factory", Title = "Night Shift", Short = "Factory", Name = "factory",
        Description = "A steel works at night, the shift gone home: a conveyor line into a hydraulic press, crusher rollers, a shredder, a big exhaust fan, molten metal, catwalks high over the floor. Its machines run: the operator's desk, the levers and the switches beside them start and stop them.",
        Enabled = () => Settings.MapFactory.Value,
        // CARLs: two by the conveyor, one by the press, one on the furnace's platform, one in the shop, one in the control room, one on the catwalk
        // across the hall, one in the yard (as Factory.Spots in the editor); those on the floor face the roller door
        Spots = new[] { (-8f, 0.12f, 6.6f, 187f), (-2.3f, 0.12f, 11.2f, 160f), (-3f, 0.12f, 15f, 197f), (-11.8f, 1.12f, 26.6f, 180f),
                        (8.3f, 0.12f, 16.4f, 270f), (9.2f, 4.52f, 14.2f, 270f), (-8f, 4.52f, 20.2f, 90f), (-6f, 0.02f, -4f, 240f) },
        ThumbEye = new(-9.5f, 2.3f, 1.2f), ThumbAt = new(-2.5f, 1.6f, 14f), Start = new(-9.5f, 0.05f, -6f), StartYaw = 0f,
        FarClip = 400f, ShadowDistance = 35f,
        FogColor = new(0.02f, 0.019f, 0.018f), FogDensity = 0.024f, FogStart = 8f, FogEnd = 75f,
        Ambient = new(0.02f, 0.02f, 0.022f), AmbientNoProbes = new(0.06f, 0.06f, 0.064f), GoreAir = new(0.10f, 0.80f),      // (185: owner: gore on Night Shift too bright)
        Zones = o => new List<FlowCore.SoakZone>
        {
            OurMap.Zone(o, -60f, -14f, -22f, 42f, -0.01f, "gravel W", 4), OurMap.Zone(o, 22f, -14f, 60f, 42f, -0.01f, "gravel E", 4),
            OurMap.Zone(o, -22f, 30f, 22f, 42f, -0.01f, "gravel N", 4),
            OurMap.Zone(o, -22f, 0f, -16f, 30f, -0.005f, "gravel W side", 4), OurMap.Zone(o, 16f, 0f, 22f, 30f, -0.005f, "gravel E side", 4),
        },
    };

    // (147) a building site, the first map by day (UnityProject/Assets/SanguineMaps/Editor/Construction.cs; its sun is a light in the prefab)
    internal static readonly OurMap Site = new()
    {
        Key = "sanguine_construction", Title = "Hard Hat Area", Short = "Construction site", Name = "building site",
        Description = "A building site on a bright day: a half-poured concrete frame in scaffolding, a foundation pit full of bare rebar, an open lift shaft, a load of blocks hanging from the crane.",
        Enabled = () => Settings.MapConstruction.Value,
        Day = true,
        // CARLs: four about the yard (one under the crane's load, one at the saw), one in the pit, one on each floor of the frame, one in the office
        // (as Construction.Spots in the editor)
        Spots = new[] { (3.2f, 0.06f, -2.6f, 207f), (-6.4f, 0.06f, 0.2f, 145f), (-9.4f, 0.06f, -3.4f, 121f), (7.3f, 0.06f, -1.6f, 218f), (-14.8f, -1.95f, 16.4f, 140f),
                        (4f, 0.17f, 12f, 200f), (3.4f, 3.47f, 7.4f, 190f), (-1.5f, 6.77f, 13.5f, 170f), (15.6f, 0.32f, -9.3f, 0f) },
        ThumbEye = new(4.5f, 3.4f, -10.5f), ThumbAt = new(-3.5f, 5.2f, 12f), Start = new(0f, 0.08f, -9f), StartYaw = 0f,
        FarClip = 400f, ShadowDistance = 60f, PixelLights = 6,
        FogColor = new(0.70f, 0.77f, 0.83f), FogDensity = 0.0052f, FogStart = 40f, FogEnd = 420f,
        Ambient = new(0.42f, 0.46f, 0.52f), AmbientNoProbes = new(0.42f, 0.46f, 0.52f),
        // (the ground is bumpy: its boxes are deep; they stop 2 cm under the slabs, and none may overlap another: the shader adds the kinds up)
        Zones = o => new List<FlowCore.SoakZone>
        {
            OurMap.Deep(o, -23.3f, -12.3f, 23.3f, 5.55f, -2.4f, 0.125f, "dirt S"), OurMap.Deep(o, -23.3f, 5.57f, -4.43f, 26.43f, -2.4f, 0.125f, "dirt W, the pit"),
            OurMap.Deep(o, 16.43f, 5.57f, 23.3f, 26.43f, -2.4f, 0.125f, "dirt E"), OurMap.Deep(o, -23.3f, 26.45f, 23.3f, 35.3f, -2.4f, 2.4f, "dirt N"),
            OurMap.Deep(o, -4.4f, 5.6f, 16.4f, 26.4f, 0.13f, 0.2f, "ground slab", 4), OurMap.Deep(o, -4.4f, 5.6f, 16.4f, 26.4f, 3.4f, 3.5f, "first floor", 4),
            OurMap.Deep(o, -4.4f, 5.6f, 5.99f, 26.4f, 6.7f, 6.8f, "second floor", 4), OurMap.Deep(o, 6.01f, 5.6f, 16.4f, 16f, 6.7f, 6.8f, "plywood deck", 3),
        },
    };

    // (153) a subway station at night (UnityProject/Assets/SanguineMaps/Editor/Subway.cs, SubwayParts.cs)
    internal static readonly OurMap Subway = new()
    {
        Key = "sanguine_subway", Title = "Mind the Gap", Short = "Subway station", Name = "subway station",
        Description = "A run-down subway station after the last train: a platform between two tracks, a parked train with its doors open, dark tunnels to walk into and a ticket hall up the stairs. An express comes through on the empty track, the third rails are live and the escalator runs.",
        Enabled = () => Settings.MapSubway.Value,
        // CARLs: four about the platform, one down on the west track, two in the parked train, one in the ticket hall, one in the crew room
        // (as Subway.Spots in the editor)
        Spots = new[] { (-2.4f, 0.03f, 1.6f, 160f), (2.5f, 0.03f, 5.4f, 200f), (-3.75f, 0.03f, 9.2f, 270f), (-5.63f, -1.12f, -2.0f, 90f), (5.6f, 0.03f, 1.6f, 270f), (5.6f, 0.03f, 14.6f, 180f),
                        (0.6f, 0.03f, 20.2f, 180f), (0.9f, 4.53f, -20.6f, 0f), (-1.2f, 0.03f, 30.5f, 180f), (-2.6f, 0.03f, -20f, 20f) },
        ThumbEye = new(-2.2f, 1.9f, -4.6f), ThumbAt = new(2.2f, 1.35f, 10f), Start = new(0f, 0.05f, -3.6f), StartYaw = 0f,
        FarClip = 400f, ShadowDistance = 35f, PixelLights = 14,
        FogColor = new(0.013f, 0.014f, 0.013f), FogDensity = 0.022f, FogStart = 12f, FogEnd = 110f,
        Ambient = new(0.02f, 0.02f, 0.021f), AmbientNoProbes = new(0.065f, 0.068f, 0.066f), GoreAir = new(0.20f, 0.72f),
        Zones = o => new List<FlowCore.SoakZone>
        {
            OurMap.Deep(o, -7.88f, -61.9f, -3.92f, 61.9f, -1.4f, -1.05f, "west track bed", 4), OurMap.Deep(o, 3.92f, -61.9f, 7.88f, 61.9f, -1.4f, -1.05f, "east track bed", 4),
            OurMap.Deep(o, -3.88f, 45.02f, 3.88f, 47.48f, -1.4f, -1.05f, "cross passage", 4),
        },
    };

    // (161) the county hospital, clean and white, two storeys, at sundown (162; in thick fog before) (UnityProject/Assets/SanguineMaps/Editor/Morgue*.cs; 159's morgue: dist/handoff/old-morgue-159)
    internal static readonly OurMap Morgue = new()
    {
        Key = "sanguine_morgue", Title = "Toe Tag", Short = "Hospital", Name = "hospital",
        Description = "Harrow County General at sundown: two white floors round a glass lobby, the last light coming in low through the front. Emergency, MRI and wards at the front; a mortuary, a crematory and a laundry at the back; upstairs an operating theatre whose surgeon needs no sleep. All of it spotless. For now.",
        Enabled = () => Settings.MapMorgue.Value, Day = true,
        LampsBySight = true,                                 // (182: its rooms look into one another through glass and doors: 9-15 lamps burned where 3-5 can be seen)
        // CARLs: the road, the lobby, emergency, the mortuary, the crematory, the laundry; upstairs the ward, the theatre, the laboratory, the canteen (as Morgue.Spots in the editor)
        Spots = new[] { (3.2f, -0.09f, -8.6f, 200f), (-1.4f, 0.03f, 4.4f, 180f), (-13.6f, 0.03f, 6.4f, 120f), (-10.9f, 0.03f, 18.0f, 200f), (-3.2f, 0.03f, 17.2f, 20f), (12.6f, 0.03f, 18.8f, 180f),
                        (-12.7f, 4.43f, 6.0f, 0f), (-17.3f, 4.43f, 17.8f, 110f), (11.5f, 4.43f, 7.4f, 250f), (12.4f, 4.43f, 20.2f, 180f) },
        ThumbEye = new(4.6f, 1.6f, -10.8f), ThumbAt = new(-3.4f, 3.0f, 0f), Start = new(0f, -0.07f, -14f), StartYaw = 0f,
        FarClip = 400f, ShadowDistance = 30f, PixelLights = 14,
        // the fog: Unity's own (his body, blood) as thick as the map's (MapLitFog) outside, next to none for who stands inside
        FogColor = new(0.385f, 0.315f, 0.380f), FogDensity = 0.013f, FogStart = 6f, FogEnd = 130f, FogInside = 0.003f, InsideMin = new(-20f, -1f, 3.2f), InsideMax = new(20f, 8.4f, 27f),
        Ambient = new(0.085f, 0.08f, 0.085f), AmbientNoProbes = new(0.42f, 0.41f, 0.42f),
        Zones = o => new List<FlowCore.SoakZone>
        {
            OurMap.Deep(o, 13.4f, 0.3f, 19.7f, 8f, 4.3f, 4.5f, "director's carpet", 1), OurMap.Deep(o, -24f, -19.6f, 24f, -5.5f, -0.2f, -0.05f, "road", 4),
        },
    };
    // (178, 179) a small ski town at the foot of a mountain, early on a winter morning: a street of shops up to a square with a big tree, the piste up to a lodge on the summit,
    // a frozen pond, a ski lift (UnityProject/Assets/SanguineMaps/Editor/Snow*.cs)
    internal static readonly OurMap Snow = new()
    {
        Key = "sanguine_snow", Title = "Slay Bells", Short = "Ski town", Name = "ski town",
        Description = "Hollowpine in the blue of a Christmas morning, the first sun low over the end of the street: a little town strung with lights, a market round a giant tree, a frozen pond, and over it all a mountain with a big log lodge on its top. Ride the lift up, send somebody down on a sled, or sound the avalanche siren. The groomer has nobody at the wheel: take it.",
        Enabled = () => Settings.MapSnow.Value, Day = true,
        // CARLs: the street, the square, the four shops, the lodge's hall, games room and kitchen, the pond, the lift, the chapel's lectern, the town hall, the store, a cottage,
        // two on the summit: at its edge and by the sleds (as Snow.Spots in the editor)
        Spots = new[] { (-2.2f, 0.05f, -7.2f, 160f), (6.9f, 0.05f, 6.6f, 250f), (-8.4f, 0.18f, -3.0f, 90f), (10.4f, 0.18f, -3.4f, 270f), (10.6f, 0.18f, -14.0f, 270f), (-8.9f, 0.18f, -16.4f, 60f),
                        (-2.6f, 44.63f, 135.2f, 160f), (12.2f, 44.63f, 136.4f, 200f), (-11.0f, 44.63f, 139.8f, 120f), (-24.4f, -0.09f, 12.6f, 110f), (24.6f, 0.05f, 0.4f, 200f), (29.25f, 0.36f, -41.28f, 0f),
                        (-15.0f, 0.18f, 28.4f, 120f), (14.6f, 0.18f, 27.4f, 240f), (-13.75f, 0.18f, -35.85f, 20f), (3.6f, 44.07f, 116.6f, 200f), (-17.6f, 44.07f, 116.2f, 60f) },
        ThumbEye = new(2.4f, 2.3f, -12f), ThumbAt = new(-0.6f, 8.5f, 20f), Start = new(0f, 0.08f, -13.4f), StartYaw = 0f,
        FarClip = 900f, ShadowDistance = 34f, PixelLights = 14, CellFar = 55f, PineNear = 40f,
        FogColor = new(0.29f, 0.44f, 0.84f), FogDensity = 0.0040f, FogStart = 40f, FogEnd = 700f, FogInside = 0.002f, FogEase = 1.6f,
        Rooms = new (UnityEngine.Vector3, UnityEngine.Vector3)[]
        {
            (new(-16f, -1f, -20f), new(-6f, 4f, -11f)), (new(-16f, -1f, -9f), new(-6f, 4f, 1f)), (new(6f, -1f, -20f), new(16f, 4f, -11f)), (new(6f, -1f, -9f), new(16f, 4f, 1f)),
            (new(-16f, 43f, 124.2f), new(16f, 52f, 142.3f)), (new(-30.2f, -1f, -15.2f), new(-23.8f, 3.2f, -9.2f)), (new(-21.6f, -1f, 21.4f), new(-9.6f, 5f, 32.4f)), (new(9.6f, -1f, 21.4f), new(21.6f, 5f, 32.4f)),
            (new(-19f, -1f, -41f), new(-10f, 4f, -33f)), (new(9f, -1f, -41f), new(18f, 4f, -33f)), (new(24.4f, -1f, -42.2f), new(31.2f, 9f, -31.6f)), (new(26.45f, -1f, -31.6f), new(29.15f, 4f, -29.0f)),
        },
        Ambient = new(0.25f, 0.36f, 0.66f), AmbientNoProbes = new(0.33f, 0.44f, 0.74f),
        SoakElse = 8, LampNear = -1f, LampsBySight = true,
        Zones = o => new List<FlowCore.SoakZone>
        {
            // (eight at the most: two houses share one where only their floors, 15 cm up, are in it)
            OurMap.Deep(o, -16.05f, -20.05f, -5.95f, 1.05f, -1f, 9f, "toy shop and bakery", 0), OurMap.Deep(o, 5.95f, -20.05f, 16.05f, 1.05f, -1f, 9f, "ski hire and tavern", 0),
            OurMap.Deep(o, -16.05f, 121.35f, 16.05f, 142.35f, 43f, 58f, "lodge", 0), OurMap.Deep(o, -30.25f, -15.25f, -23.75f, -9.15f, -1f, 9f, "cabin", 0),
            OurMap.Deep(o, -21.65f, 21.35f, 21.65f, 32.45f, 0.11f, 9f, "town hall and store", 0), OurMap.Deep(o, 24.25f, -42.35f, 31.35f, -28.95f, 0.05f, 12f, "chapel", 0),
            OurMap.Deep(o, -19.05f, -41.05f, 18.05f, -32.95f, 0.11f, 9f, "cottages", 0),
            OurMap.Deep(o, -32.6f, 4.9f, -17.4f, 18.1f, -3f, -0.04f, "pond", 0),
        },
    };
    internal static readonly OurMap[] All = { Gas, Slaughter, Factory, Site, Subway, Morgue, Snow };
    /// <summary>The map of ours that is current (null: none).</summary>
    internal static OurMap Now { get { foreach (var m in All) if (m.Ours) return m; return null; } }

    internal static void Register() { foreach (var m in All) m.Register(); }

    // what the night changed, to put back elsewhere
    private static OurMap nightFor;
    internal static bool LampsLight => nightFor != null;      // (158: _CFLampK)
    private static int pixelKept = -1, pixelSet = -1;
    private static IntPtr setFogDensity, setPixelLights;
    private static bool icallsLooked;
    private static string fogHow = "", lightsHow = "";
    internal static string NightSay => nightFor == null ? "night off" : $"{(nightFor.Day ? "daylight" : "night")} on: fog {fogHow}, pixel lights {lightsHow}, light probes {probesHow}; CARLs' skins seen {skinsSeen} (made to take probes {skinsMadeProbed}), {RenderersSay}; tubes flickering {flickerN} (switched {flickerSwitches}x){CellsSay}";

    /// <summary>Once a second: registered; night on for the map of ours that is current, off elsewhere.</summary>
    internal static void Tick(List<Camera> cams)
    {
        Register();
        if (probesMarkedAt >= 0f && Time.realtimeSinceStartup - probesMarkedAt > 3f)
        {
            probesMarkedAt = -1f;
            try { File.Delete(ProbesMarker); } catch { }
        }
        OurMap cur = null;
        string key = null;
        try { key = LabMaps.Current?.Key; } catch { }
        foreach (var m in All) { m.Ours = key != null && m.Key == key && m.Enabled(); if (m.Ours) cur = m; }
        Switch(cur);
        if (cur == null) return;
        try { LookAtSkins(); } catch { }
        try { LookForToken(cur, cams); } catch { }
    }

    /// <summary>(155) The game resets (GameHooks: LabSession.ResetLab85, before it).</summary>
    internal static void Reset()
    {
        string key = null;
        try { key = LabMaps.Current?.Key; } catch { }
        foreach (var m in All)
            if (key != null && m.Key == key && m.Enabled())
            {
                if (m.PutUpAnew()) Plugin.L.LogInfo($"Sanguine: the game was reset: the {m.Name} put up anew (its glass, machines and hazards as at the start)");
                return;
            }
    }

    /// <summary>Night and probes for `m` (null: the game's own back).</summary>
    // (173) the hospital's operating room dark: the map's second set of light probes (the same but for that room), our gore there with as little light
    internal static float[] GoreAirOver;
    internal static string DarkHow = "";
    private static bool probesDark;
    internal static void GoreAirNow() { if (nightFor != null) { var o = GoreAirOver; var g = nightFor.GoreAir; Shader.SetGlobalVector(Shader.PropertyToID("_CFGoreAir"), new Vector4(o != null ? o[0] : g.x, o != null ? o[1] : g.y, 0f, 0f)); } }
    internal static unsafe void SetDark(bool dark)
    {
        if (probesDark == dark) return;
        probesDark = dark;
        var m = probesFor;
        if (m == null || m.Probes == null || m.Bundle == null || setLightProbes == IntPtr.Zero) { DarkHow = "not ours now"; return; }
        try
        {
            if (!m.DarkLooked)
            {
                m.DarkLooked = true;
                var p = NativeLoad.LoadObject(m.Bundle, "ProbesDark", Il2CppType.Of<LightProbes>());
                if (p != IntPtr.Zero) m.ProbesDark = new LightProbes(p);
            }
            var set = dark && m.ProbesDark != null ? m.ProbesDark : m.Probes;
            IntPtr ours = set.GetCachedPtr();
            if (ours == IntPtr.Zero) { DarkHow = "didn't load"; return; }
            ((delegate* unmanaged[Cdecl]<IntPtr, void>)setLightProbes)(ours);
            DarkHow = !dark ? "as lit" : m.ProbesDark != null ? "for the dark room" : "as lit (none for the dark in the map)";
        }
        catch (Exception e) { DarkHow = "failed: " + e.Message; }
    }

    internal static void Switch(OurMap m)
    {
        if (m == null) { ProbesOff(); Night(null); return; }
        if (probesFor != null && probesFor != m) ProbesOff();
        ProbesOn(m);
        Night(m);                          // (again each second: in case the game sets its own fog or ambient after building the map)
    }

    // RenderSettings.fogDensity and QualitySettings.pixelLightCount's setters are stripped from the game's managed side (calling them can take the
    // game down): called as the engine's own functions where it has them, else left out (fog then linear)
    private static void LookForIcalls()
    {
        if (icallsLooked) return;
        icallsLooked = true;
        try { setFogDensity = IL2CPP.il2cpp_resolve_icall("UnityEngine.RenderSettings::set_fogDensity"); } catch { }
        try { setPixelLights = IL2CPP.il2cpp_resolve_icall("UnityEngine.QualitySettings::set_pixelLightCount"); } catch { }
    }

    private static unsafe void PixelLights(int n)
    {
        if (setPixelLights == IntPtr.Zero) return;
        ((delegate* unmanaged[Cdecl]<int, void>)setPixelLights)(n);
        pixelSet = n;
    }

    private static unsafe void Night(OurMap m)
    {
        LookForIcalls();
        if (m != null)
        {
            if (nightFor == null) { try { pixelKept = QualitySettings.pixelLightCount; } catch { pixelKept = -1; } }
            if (nightFor != m) { flickerFor = IntPtr.Zero; }
            nightFor = m;
            RenderSettings.fog = true;
            RenderSettings.fogColor = m.FogColor;
            if (setFogDensity != IntPtr.Zero)
            {
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                if (m.FogInside < 0f) ((delegate* unmanaged[Cdecl]<float, void>)setFogDensity)(m.FogDensity); else FogFrame(true);
                fogHow = m.Day ? "day haze (exp2)" : "night haze (exp2)";
            }
            else
            {
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogStartDistance = m.FogStart;
                RenderSettings.fogEndDistance = m.FogEnd;
                fogHow = "linear (the engine's fog density can't be set)";
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = probesFor == m ? m.Ambient : m.AmbientNoProbes;   // (without the probes: enough to see a CARL in the dark)
            Shader.SetGlobalFloat(Shader.PropertyToID("_CFLampK"), 1f);        // (141) organs, chunks and torn meat lit by the lamps (our maps have little else)
            GoreAirNow();
            Shader.SetGlobalFloat(Shader.PropertyToID("_CFProbeGamma"), 0f);   // (140: the maps' probes are linear again, as Unity and the game's skin read them; 139's 1 made our gore darker than his skin)
            try
            {
                if (setPixelLights == IntPtr.Zero) lightsHow = $"{pixelKept} (the game's; can't be set)";
                else if (pixelKept < m.PixelLights) { PixelLights(m.PixelLights); lightsHow = $"{m.PixelLights} (were {pixelKept})"; }
                else lightsHow = $"{pixelKept} (the game's)";
            }
            catch { lightsHow = "not set (failed)"; }
            return;
        }
        if (nightFor == null) return;
        nightFor = null; FarBack();
        Shader.SetGlobalFloat(Shader.PropertyToID("_CFProbeGamma"), 0f);
        Shader.SetGlobalFloat(Shader.PropertyToID("_CFLampK"), 0f);
        Shader.SetGlobalVector(Shader.PropertyToID("_CFGoreAir"), Vector4.zero);
        flickerFor = IntPtr.Zero;
        try { if (pixelSet >= 0 && pixelKept >= 0 && QualitySettings.pixelLightCount == pixelSet) PixelLights(pixelKept); } catch { }
        pixelSet = -1;
        // (fog and ambient: the game puts its own back when it builds the next map)
    }

    // (161) a map with fog outside and clear air inside: eased as the camera goes in or out
    private static float fogNow = -1f;
    internal static Vector3 EyeAt;
    internal static unsafe void FogFrame(bool again = false)
    {
        var m = nightFor;
        if (m == null || m.FogInside < 0f || setFogDensity == IntPtr.Zero) { fogNow = -1f; return; }
        var e = EyeAt;
        float From(UnityEngine.Vector3 lo, UnityEngine.Vector3 hi)
        {
            float dx = Mathf.Max(0f, Mathf.Max(lo.x - e.x, e.x - hi.x)), dy = Mathf.Max(0f, Mathf.Max(lo.y - e.y, e.y - hi.y)), dz = Mathf.Max(0f, Mathf.Max(lo.z - e.z, e.z - hi.z));
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        float far = m.Rooms == null ? From(m.InsideMin, m.InsideMax) : 1e9f;
        if (m.Rooms != null) foreach (var r in m.Rooms) far = Mathf.Min(far, From(r.Min, r.Max));
        float d = Mathf.Clamp01(far / m.FogEase);
        float f = Mathf.Lerp(m.FogInside, m.FogDensity, d * d * (3f - 2f * d));
        if (!again && Mathf.Abs(f - fogNow) < 0.0002f) return;
        fogNow = f;
        ((delegate* unmanaged[Cdecl]<float, void>)setFogDensity)(f);
    }

    // (161) rooms that can't be seen from where the camera is aren't drawn, their lamps are out (worked out in the editor: MapCells.cs; the map's "Cells")
    private sealed class Cell { public string Name; public Vector3 Min, Max; public HashSet<int> Sees = new(); public List<Renderer> R = new(); public List<CellLamp> L = new(); public bool Shown = true; }
    // (162) a lamp of it: lights nothing while no room it reaches is drawn, and fades out for who is far from its room (every live lamp has all it reaches drawn once more)
    private sealed class CellLamp { public Light L; public Vector3 At; public float Range, Full, K = 1f; public bool Lit = true; public Cell C; public bool Spot; public float Cos; public Vector3 Way; public List<Vector3> Pts; public int At0; public float SeenAt = -99f; }
    private static readonly List<CellLamp> lampList = new();
    private static readonly List<Cell> cells = new();
    private static readonly HashSet<int> cellsIn = new(), cellsLast = new();
    private static IntPtr cellsFor;
    private static int cellsShown, cellsSwitched, cellRends, cellLamps;
    internal static string CellsSay => cells.Count == 0 ? "" : $"; rooms drawn {cellsShown} of {cells.Count} (switched {cellsSwitched}x; {cellRends} things by room; lamps out {LampsOutNow()} of {cellLamps}{(lampsHidden > 0 ? $", {lampsHidden} of them as nothing they light is in sight" : "")}{(farHouses.Count > 0 ? $"; houses too far off for their rooms {farHouses.Count(h => h.Far)} of {farHouses.Count}" : "")}{(pines.Count > 0 ? $"; pines near {pinesNear} of {pines.Count}" : "")})";
    internal static void CellsFrame(List<Camera> cams, Vector3 eye)
    {
        var m = nightFor;
        if (m == null || m.Live == null || m.Live.WasCollected) { cells.Clear(); cellsFor = IntPtr.Zero; return; }
        if (m.Live.Pointer != cellsFor) { cellsFor = m.Live.Pointer; cellsLast.Clear(); FindCells(m); }
        if (cells.Count == 0) return;
        PinesNear(m, eye - (Vector3)m.Live.transform.position);
        try { SeeCells(m, cams, eye); } finally { var o = (Vector3)m.Live.transform.position; if (m.LampsBySight) SeeLamps(o, eye); FadeLamps(m, eye - o); }
    }
    // (178) a live lamp has all that it reaches drawn once more: with rooms that look into one another it is out while none of what it lights can be seen. 96 places it
    // lights are found once (rays from the lamp); a few of them are looked at each frame from the eye, whichever way it looks, so turning round changes nothing.
    // Glass and doors that open are seen through (the glass is asked once per collider), bodies and props are on other layers.
    private static readonly Dictionary<IntPtr, bool> clearCols = new();
    private static int lampsHidden;
    private static bool ClearCol(in RaycastHit h)
    {
        try
        {
            var c = h.collider; if (c == null) return true;
            if (clearCols.TryGetValue(c.Pointer, out bool k)) return k;
            var n = c.gameObject.name ?? ""; var q = c.transform.parent?.name ?? "";
            return clearCols[c.Pointer] = n.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("pane", StringComparison.OrdinalIgnoreCase) >= 0 || q.IndexOf("glass", StringComparison.OrdinalIgnoreCase) >= 0 || n.StartsWith("Door leaf") || c.attachedRigidbody != null;
        }
        catch { return true; }
    }
    // the first thing on the level from a towards b that one can't see through; false: nothing
    private static bool Blocked(Vector3 a, Vector3 b, out Vector3 at)
    {
        at = b; var d = b - a; float far = d.magnitude; if (far < 0.05f) return false; d /= far; float gone = 0f;
        for (int k = 0; k < 6 && far - gone > 0.02f; k++)
        {
            if (!Rays.Cast(a + d * gone, d, out var h, far - gone, 1)) return false;
            if (!ClearCol(h)) { at = h.point; return true; }
            gone += h.distance + 0.03f;
        }
        return false;
    }
    private static void SeeLamps(Vector3 o, Vector3 eye)
    {
        float now = Time.unscaledTime; lampsHidden = 0; bool made = false;
        foreach (var q in lampList)
        {
            if (q.Pts == null)
            {
                if (made) { q.SeenAt = now; continue; }        // (one lamp's places a frame)
                made = true; q.Pts = new List<Vector3>(); var r = new System.Random(lampList.IndexOf(q) + 7);
                for (int i = 0; i < 420 && q.Pts.Count < 96; i++)
                {
                    var d = new Vector3((float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f); float l = d.magnitude; if (l > 1f || l < 0.1f) continue; d /= l;
                    if (q.Spot && Vector3.Dot(d, q.Way) < q.Cos) continue;
                    var from = q.At + o + d * 0.12f; if (Blocked(from, from + d * (q.Range * 0.92f), out var hit)) q.Pts.Add(hit - d * 0.05f);
                }
                q.SeenAt = now; continue;
            }
            if (!q.Lit || q.Pts.Count == 0) continue;
            var c = q.C; var e = eye - o;
            // (182: too far off to be lit whatever one sees of it: not asked about. Up to six rays a lamp and frame for every lamp of the town was most of what
            // this mod cost there with nothing going on)
            if (q.Range + (c.Name.StartsWith("Out") ? 8f : nightFor.LampNear) + 5f < LampFar(c, e)) { if (now - q.SeenAt > 1.5f) lampsHidden++; continue; }
            if (!c.Name.StartsWith("Out") && e.x > c.Min.x - 0.3f && e.x < c.Max.x + 0.3f && e.y > c.Min.y - 0.3f && e.y < c.Max.y + 0.3f && e.z > c.Min.z - 0.3f && e.z < c.Max.z + 0.3f) { q.SeenAt = now; continue; }
            if (now - q.SeenAt > 0.4f || q.K <= 0f)          // (seen just now: no need to ask again yet)
                for (int i = 0, tries = q.K > 0f ? 6 : 3; i < tries; i++) { lampRays++; var p = q.Pts[q.At0 % q.Pts.Count]; if (!Blocked(eye, p, out _)) { q.SeenAt = now; break; } q.At0++; }
            if (now - q.SeenAt > 1.5f) lampsHidden++;
        }
    }
    private static int LampsOutNow() { int n = 0; foreach (var q in lampList) if (q.K <= 0f) n++; return n; }
    internal static int lampRays;
    private static float LampFar(Cell c, Vector3 eye)
    {
        float x = Math.Max(0f, Math.Max(c.Min.x - eye.x, eye.x - c.Max.x)), y = Math.Max(0f, Math.Max(c.Min.y - eye.y, eye.y - c.Max.y)), z = Math.Max(0f, Math.Max(c.Min.z - eye.z, eye.z - c.Max.z));
        return MathF.Sqrt(x * x + y * y + z * z);
    }
    private static void FadeLamps(OurMap m, Vector3 eye)
    {
        float t = Time.unscaledTime, dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
        foreach (var q in lampList)
        {
            float k = 0f;
            if (q.Lit && !(m.LampsBySight && t - q.SeenAt > 1.5f))
            {
                var c = q.C;
                k = Math.Clamp((q.Range + (c.Name.StartsWith("Out") ? 8f : m.LampNear) - LampFar(c, eye)) / 4f, 0f, 1f);
                k = k * k * (3f - 2f * k);
            }
            if (m.LampsBySight) k = k > q.K ? Mathf.Min(k, q.K + dt * 8f) : Mathf.Max(k, q.K - dt * 2.5f);      // (no light springs on or off)
            if (MathF.Abs(k - q.K) < 0.01f && (k > 0f) == (q.K > 0f) && !(k == 1f && q.K != 1f)) continue;
            bool was = q.K > 0f;
            q.K = k;
            try
            {
                if (q.L == null || q.L.WasCollected) continue;
                if (k > 0f) q.L.intensity = q.Full * k;
                if (was != k > 0f) q.L.enabled = k > 0f;
            }
            catch { }
        }
    }
    // (179) a big map: houses far off have a glow in their windows for their rooms, and pines are pictures of pines
    private sealed class FarHouse { public GameObject Go; public Vector3 Min, Max; public bool Far; public HashSet<int> In = new(); }
    private sealed class PineTile { public Renderer Near, Far; public float X, Z; public bool IsNear, Set; }
    private static readonly List<FarHouse> farHouses = new();
    private static readonly List<PineTile> pines = new();
    private static int pinesNear;
    private static void PinesNear(OurMap m, Vector3 eye)
    {
        if (pines.Count == 0) return;
        pinesNear = 0;
        foreach (var p in pines)
        {
            float dx = p.X - eye.x, dz = p.Z - eye.z, d = dx * dx + dz * dz, r = m.PineNear + (p.IsNear ? 2f : 0f);
            bool near = d < r * r;
            if (near) pinesNear++;
            if (p.Set && near == p.IsNear) continue;
            p.Set = true; p.IsNear = near;
            try { if (!p.Near.WasCollected) p.Near.forceRenderingOff = !near; if (!p.Far.WasCollected) p.Far.forceRenderingOff = near; } catch { }
        }
    }
    private static float From(Vector3 e, Vector3 lo, Vector3 hi) { float x = Mathf.Max(0f, Mathf.Max(lo.x - e.x, e.x - hi.x)), y = Mathf.Max(0f, Mathf.Max(lo.y - e.y, e.y - hi.y)), z = Mathf.Max(0f, Mathf.Max(lo.z - e.z, e.z - hi.z)); return Mathf.Sqrt(x * x + y * y + z * z); }
    private static bool FarOff(int cell) { foreach (var h in farHouses) if (h.Far && h.In.Contains(cell)) return true; return false; }
    private static void FindFar(Transform root, Vector3 o)
    {
        farHouses.Clear();
        void Walk(Transform t, int depth)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i); var n = c.name ?? "";
                if (n == "Far windows" || depth < 1) { Walk(c, depth + 1); continue; }
                if (!n.StartsWith("Far windows ")) continue;
                var h = new FarHouse { Go = c.gameObject }; h.Go.SetActive(true); farHouses.Add(h);
            }
        }
        Walk(root, 0);
        if (farHouses.Count == 0) return;
        var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; rs != null && i < rs.Length; i++)
        {
            if (rs[i] == null) continue; var r = new MeshRenderer(rs[i].Pointer); var go = r.gameObject;
            foreach (var h in farHouses) if (h.Go.Pointer == go.Pointer) { h.Min = (Vector3)r.bounds.min - o; h.Max = (Vector3)r.bounds.max - o; }
        }
        for (int k = 0; k < cells.Count; k++)
        {
            var c = cells[k]; if (c.Name.StartsWith("Out") || c.Name.StartsWith("all ")) continue;
            // (its windows may be at one side of it only: how far box is from box, the nearer middle if two touch it)
            var mid = (c.Min + c.Max) * 0.5f; FarHouse best = null; float d = 8f;
            foreach (var h in farHouses)
            {
                float x = Mathf.Max(0f, Mathf.Max(h.Min.x - c.Max.x, c.Min.x - h.Max.x)), y = Mathf.Max(0f, Mathf.Max(h.Min.y - c.Max.y, c.Min.y - h.Max.y)), z = Mathf.Max(0f, Mathf.Max(h.Min.z - c.Max.z, c.Min.z - h.Max.z));
                float gap = Mathf.Sqrt(x * x + y * y + z * z), q = gap * 10f + 0.02f * From(mid, h.Min, h.Max);
                if (gap < 0.7f && q < d) { d = q; best = h; }
            }
            best?.In.Add(k);
        }
        foreach (var h in farHouses) h.Go.SetActive(false);
    }

    private static void SeeCells(OurMap m, List<Camera> cams, Vector3 eye)
    {
        cellsIn.Clear();
        var o = (Vector3)m.Live.transform.position;
        bool all = !CellsAt(eye - o);
        foreach (var c in cams)
            try { if (c != null && !c.WasCollected && c.enabled && !CellsAt((Vector3)c.transform.position - o)) all = true; } catch { }
        if (all) { cellsIn.Clear(); cellsIn.Add(-1); }
        for (int k = 0; m.CellFar > 0f && k < farHouses.Count; k++) { var h = farHouses[k]; float d = From(eye - o, h.Min, h.Max); h.Far = d > m.CellFar + (h.Far ? 0f : 3f); if (h.Far) cellsIn.Add(-10 - k); }
        if (cellsIn.SetEquals(cellsLast)) return;
        cellsLast.Clear(); foreach (int i in cellsIn) cellsLast.Add(i);
        cellsShown = 0;
        foreach (var h in farHouses) try { if (h.Go != null && !h.Go.WasCollected && h.Go.activeSelf != h.Far) h.Go.SetActive(h.Far); } catch { }
        for (int i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            bool show = all; if (!all) foreach (int k in cellsIn) if (k >= 0 && cells[k].Sees.Contains(i)) { show = true; break; }
            if (show && farHouses.Count > 0 && FarOff(i)) show = false;
            if (show) cellsShown++;
            if (show == c.Shown) continue;
            c.Shown = show; cellsSwitched++;
            foreach (var r in c.R) try { if (r != null && !r.WasCollected) r.forceRenderingOff = !show; } catch { }
        }
        // a lamp burns while a room that is drawn is within its reach and can be seen from where it hangs (it shines out through the doors)
        for (int i = 0; i < cells.Count; i++)
            foreach (var lamp in cells[i].L)
            {
                bool lit = false; var at = lamp.At; float range = lamp.Range;
                for (int k = 0; !lit && k < cells.Count; k++)
                {
                    var q = cells[k];
                    if (!q.Shown || !cells[i].Sees.Contains(k)) continue;
                    float x = Mathf.Max(0f, Mathf.Max(q.Min.x - at.x, at.x - q.Max.x)), y = Mathf.Max(0f, Mathf.Max(q.Min.y - at.y, at.y - q.Max.y)), z = Mathf.Max(0f, Mathf.Max(q.Min.z - at.z, at.z - q.Max.z));
                    lit = x * x + y * y + z * z < range * range;
                }
                lamp.Lit = lit;
            }
    }
    // the rooms a point is in, or within half a metre of (doorways); false: in none
    private static bool CellsAt(Vector3 p)
    {
        bool any = false;
        for (int i = 0; i < cells.Count; i++) { var c = cells[i]; if (!c.Name.StartsWith("all ") && p.x > c.Min.x - 0.5f && p.x < c.Max.x + 0.5f && p.y > c.Min.y - 0.5f && p.y < c.Max.y + 0.5f && p.z > c.Min.z - 0.5f && p.z < c.Max.z + 0.5f) { cellsIn.Add(i); any = true; } }
        return any;
    }
    private static bool InLift(Transform t) { for (int k = 0; t != null && k < 8; k++, t = t.parent) if (t.name == "Lift car") return true; return false; }      // (its box and lamp go up and down with it)
    // (178) what goes about the ski town is no room's
    private static bool Wanders(Transform t) { for (int k = 0; t != null && k < 6; k++, t = t.parent) { var n = t.name ?? ""; if (n.StartsWith("Santa hat") || n.StartsWith("Groomer") || n.StartsWith("Blower") || n.StartsWith("Chair ") || n.StartsWith("Snowball") || (n.StartsWith("Sled ") && !n.StartsWith("Sled run"))) return true; } return false; }
    private static void FindCells(OurMap m)
    {
        cells.Clear(); lampList.Clear(); clearCols.Clear(); farHouses.Clear(); pines.Clear(); lampsHidden = 0; cellRends = cellLamps = 0;
        var root = m.Live.transform; Transform par = null;
        for (int i = 0; i < root.childCount; i++) if (root.GetChild(i).name == "Cells") par = root.GetChild(i);
        if (par == null) return;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        for (int i = 0; i < par.childCount; i++)
        {
            var s = par.GetChild(i).name.Split('|'); var b = s[1].Split(' ').Select(x => float.Parse(x, ci)).ToArray();
            var c = new Cell { Name = s[0], Min = new Vector3(b[0], b[1], b[2]), Max = new Vector3(b[3], b[4], b[5]) }; foreach (var x in s[2].Split(' ')) c.Sees.Add(int.Parse(x, ci)); cells.Add(c);
        }
        var o = (Vector3)root.position;
        Cell In(Vector3 lo, Vector3 hi) { Cell best = null; float v = float.MaxValue; foreach (var c in cells) { const float e = 0.32f; if (lo.x < c.Min.x - e || lo.y < c.Min.y - e || lo.z < c.Min.z - e || hi.x > c.Max.x + e || hi.y > c.Max.y + e || hi.z > c.Max.z + e) continue; var z = c.Max - c.Min; float q = z.x * z.y * z.z; if (q < v) { v = q; best = c; } } return best; }
        var near = new Dictionary<string, Renderer>(); var pics = new Dictionary<string, Renderer>();
        var rs = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; rs != null && i < rs.Length; i++)
        {
            if (rs[i] == null) continue; var r = new MeshRenderer(rs[i].Pointer); var n = r.name ?? "";
            if (m.PineNear > 0f && n.StartsWith("Pines ")) { near[n.Substring(6)] = r; continue; }
            if (m.PineNear > 0f && n.StartsWith("Far pines ")) { pics[n.Substring(10)] = r; continue; }
            if (n == "Window glass" || n == "Lift car" || n.StartsWith("Magnet ") || n.StartsWith("Oxygen bottle") || n.StartsWith("Lift door") || n.StartsWith("Door leaf") || !Under(r.transform, root) || InLift(r.transform) || Wanders(r.transform)) continue;
            var b = r.bounds; var c = In((Vector3)b.min - o, (Vector3)b.max - o); if (c == null) continue; c.R.Add(r); cellRends++;
        }
        var ls = Object.FindObjectsByType(Il2CppType.Of<Light>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; ls != null && i < ls.Length; i++)
        {
            if (ls[i] == null) continue; var l = new Light(ls[i].Pointer); if (!Under(l.transform, root) || InLift(l.transform) || (l.transform.parent?.name ?? "").StartsWith("Flicker ") || (l.name ?? "").StartsWith("Arc") || (l.name ?? "").StartsWith("Groomer")) continue;
            var p = (Vector3)l.transform.position - o; var c = In(p, p); if (c == null) continue; var q = new CellLamp { L = l, At = p, Range = l.range, Full = l.intensity, C = c, Spot = l.type == LightType.Spot }; if (q.Spot) { q.Way = l.transform.forward; q.Cos = Mathf.Cos(l.spotAngle * 0.5f * Mathf.Deg2Rad); } c.L.Add(q); lampList.Add(q); cellLamps++;
        }
        foreach (var kv in near) if (pics.TryGetValue(kv.Key, out var far)) { var b = kv.Value.bounds.center; pines.Add(new PineTile { Near = kv.Value, Far = far, X = b.x - o.x, Z = b.z - o.z }); }
        if (m.CellFar > 0f) try { FindFar(root, o); } catch (Exception e) { farHouses.Clear(); Plugin.L.LogWarning($"Sanguine: the {m.Name}'s far windows: {e.Message}"); }
        Plugin.L.LogInfo($"Sanguine: the {m.Name}'s rooms: {cells.Count}, {cellRends} things and {cellLamps} lamps of it drawn only where they can be seen from{(farHouses.Count > 0 || pines.Count > 0 ? $"; houses with a glow in their windows from afar {farHouses.Count}, patches of pines {pines.Count}" : "")}");
    }

    // ---- light probes: bodies lit by where they stand
    // The map's surfaces carry their light baked in, but a CARL only gets the scene's ambient and the real-time lamps (which point down), so
    // he stood near black. The editor bakes light probes with the map ("Probes" in the bundle); they're made the scene's with the engine's own
    // LightmapSettings.lightProbes setter (the managed one is stripped), the game's own put back on any other map.
    // Unity 6: set_lightProbes_Injected(native pointer), get_lightProbes_Injected() -> a GC handle (as NativeLoad's LoadAsset).
    private static OurMap probesFor;
    private static LightProbes probesGameObj;
    private static IntPtr probesGame;
    private static bool probesMarkerLooked;
    private static float probesMarkedAt = -1f;
    private static IntPtr setLightProbes, getLightProbes;
    private static string probesHow = "not set yet";
    private static int skinsSeen, skinsMadeProbed, skinsLogged;
    private static float skinsLookAt;
    private static string ProbesMarker => Path.Combine(Plugin.Folder ?? "", "probes-check.tmp");

    private static unsafe void ProbesOn(OurMap m)
    {
        if (probesFor == m || m.ProbesBroken || m.Bundle == null) return;
        if (!Settings.MapLightProbes.Value) { probesHow = "off (MapLightProbes)"; return; }
        try
        {
            if (!probesMarkerLooked)
            {
                probesMarkerLooked = true;
                if (File.Exists(ProbesMarker))
                {
                    // the last try never got past its first second: most likely it took the game down
                    File.Delete(ProbesMarker);
                    Settings.MapLightProbes.Value = false;
                    Settings.MarkDirty();
                    foreach (var x in All) x.ProbesBroken = true;
                    probesHow = "turned off: the game closed while they were set last time";
                    Plugin.L.LogWarning("Sanguine: the game closed while a map's light probes were being set last time, so MapLightProbes is now off (CARLs there get a plain ambient light instead)");
                    return;
                }
            }
            if (!m.ProbesLooked)
            {
                m.ProbesLooked = true;
                var p = NativeLoad.LoadObject(m.Bundle, "Probes", Il2CppType.Of<LightProbes>());
                if (p == IntPtr.Zero) { m.ProbesBroken = true; probesHow = "none in the map's bundle"; return; }
                m.Probes = new LightProbes(p);
            }
            if (setLightProbes == IntPtr.Zero || getLightProbes == IntPtr.Zero)
            {
                setLightProbes = IL2CPP.il2cpp_resolve_icall("UnityEngine.LightmapSettings::set_lightProbes_Injected");
                getLightProbes = IL2CPP.il2cpp_resolve_icall("UnityEngine.LightmapSettings::get_lightProbes_Injected");
                if (setLightProbes == IntPtr.Zero || getLightProbes == IntPtr.Zero) { foreach (var x in All) x.ProbesBroken = true; probesHow = "the engine has no way to set them"; return; }
            }
            if (m.Probes == null) return;
            File.WriteAllText(ProbesMarker, "Sanguine is setting a map's light probes; this file goes once that worked.");
            probesMarkedAt = Time.realtimeSinceStartup;
            // what the game had, to put back (only when none of ours is set now)
            if (probesFor == null)
            {
                probesGame = IntPtr.Zero; probesGameObj = null;
                IntPtr h = ((delegate* unmanaged[Cdecl]<IntPtr>)getLightProbes)();
                IntPtr o = h == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_gchandle_get_target(h);
                if (o != IntPtr.Zero) { probesGameObj = new LightProbes(o); probesGame = probesGameObj.GetCachedPtr(); }
            }
            IntPtr ours = m.Probes.GetCachedPtr();
            if (ours == IntPtr.Zero) { m.ProbesBroken = true; probesHow = "the map's probes didn't load"; return; }
            ((delegate* unmanaged[Cdecl]<IntPtr, void>)setLightProbes)(ours);
            // read back
            IntPtr h2 = ((delegate* unmanaged[Cdecl]<IntPtr>)getLightProbes)();
            IntPtr o2 = h2 == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_gchandle_get_target(h2);
            bool took = o2 != IntPtr.Zero && new LightProbes(o2).GetCachedPtr() == ours;
            probesFor = m;
            probesHow = took ? $"the map's own (the game had {(probesGame == IntPtr.Zero ? "none" : "its own")})" : "set, but not read back as ours";
            Plugin.L.LogInfo($"Sanguine: the {m.Name}'s light probes {(took ? "set" : "set (not read back as ours)")}: CARLs lit by the light round them; the game's {(probesGame == IntPtr.Zero ? "had none" : "kept to put back")}");
        }
        catch (Exception e) { m.ProbesBroken = true; probesHow = "failed"; Plugin.L.LogWarning($"Sanguine: the {m.Name}'s light probes couldn't be set: {e.Message}"); }
    }

    private static unsafe void ProbesOff()
    {
        if (probesFor == null) return;
        probesFor = null; probesDark = false;
        try { ((delegate* unmanaged[Cdecl]<IntPtr, void>)setLightProbes)(probesGame); probesHow = "the game's own put back"; }
        catch (Exception e) { Plugin.L.LogWarning($"Sanguine: the game's light probes couldn't be put back: {e.Message}"); }
    }

    // bodies' skins must take light probes: any that don't are made to (on our maps only), counted, the first logged
    private static void LookAtSkins()
    {
        if (Time.realtimeSinceStartup < skinsLookAt) return;
        skinsLookAt = Time.realtimeSinceStartup + 2f;
        Il2CppReferenceArray<Object> all = null;
        try { all = Object.FindObjectsByType(Il2CppType.Of<SkinnedMeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None); } catch { }
        if (all == null) return;
        for (int i = 0; i < all.Length; i++)
        {
            var o = all[i];
            if (o == null) continue;
            var r = new SkinnedMeshRenderer(o.Pointer);
            string n = r.name ?? "";
            if (!n.Contains("humanoid skin")) continue;
            skinsSeen++;
            var u = r.lightProbeUsage;
            if (skinsLogged < 2 && Settings.DebugLog.Value)
            {
                skinsLogged++;
                Plugin.L.LogInfo($"Sanguine: a CARL's skin '{n}' on {nightFor?.Name}: light probes {u}, reflection probes {r.reflectionProbeUsage}, layer {r.gameObject.layer}, light probes now {probesHow}");
            }
            if (probesFor != null && u == LightProbeUsage.Off) { r.lightProbeUsage = LightProbeUsage.BlendProbes; skinsMadeProbed++; }
        }
    }

    // (140) Owner: "he still partially flickers to being black in color, or an off tone of his normal skin". His skin takes the probes,
    // but the game's other renderers on him (its cut mesh and its second copy, his inside, torn skin, clothes, bone ends, cut linings) may
    // not: on our maps those got only the night's flat ambient (near black) beside his probe-lit skin, and the game makes some of them anew
    // as he is cut. Every frame (skinned ones every 0.25 s, the rest every 2 s) any renderer that isn't the map's or ours and takes no
    // probes is made to; the map's own and ours are remembered and skipped.
    private static readonly HashSet<IntPtr> rendSkip = new(), rendOk = new();
    private static float rendOkClearAt;
    private static int rendRaw;
    private static IntPtr rendSkipFor;
    private static float rendSmrAt, rendMrAt;
    internal static float WoundedAt = -99f;                    // (182) somebody's last new wound
    private static int rendsMadeProbed, rendsLogged;
    internal static string RenderersSay => $"other renderers of the game's made to take probes {rendsMadeProbed}, far outside the map not drawn {farHidden.Count}, {BoxSay}";

    internal static void RenderersFrame()
    {
        var m = probesFor;
        if (m == null || nightFor != m) return;
        var live = m.Live;
        if (live == null || live.WasCollected) return;
        float t = Time.realtimeSinceStartup;
        // (182: that often only for a few seconds after somebody was wounded: that is when the game makes such things)
        bool busy = Time.time - WoundedAt < 4f && Time.time >= WoundedAt;
        if (busy) { rendSmrAt = Math.Min(rendSmrAt, t + 0.1f); rendMrAt = Math.Min(rendMrAt, t + 0.2f); }
        bool smr = t >= rendSmrAt, mr = t >= rendMrAt;
        if (!smr && !mr) return;
        if (rendSkipFor != live.Pointer) { rendSkip.Clear(); rendOk.Clear(); rendBoxed.Clear(); rendSkipFor = live.Pointer; }
        var mt = live.transform;
        // (141: the game's wound decals on his skin ('Irregular wound', 'Wound marks (on the skin)') are made without probes and drew
        // near black until the next look, up to 2 s: "he flickers black when moved". Now 0.1 / 0.2 s, read as raw pointers so it stays cheap)
        if (t >= rendOkClearAt) { rendOk.Clear(); rendOkClearAt = t + 5f; }
        if (smr) { rendSmrAt = t + (busy ? 0.1f : 0.5f); ScanRenderers(Il2CppType.Of<SkinnedMeshRenderer>(), mt, true); }
        if (mr) { rendMrAt = t + (busy ? 0.2f : 1f); ScanRenderers(Il2CppType.Of<MeshRenderer>(), mt, false); }
    }

    private static void ScanRenderers(Il2CppSystem.Type type, Transform map, bool skinned)
    {
        Il2CppReferenceArray<Object> all = null;
        try { all = Object.FindObjectsByType(type, FindObjectsInactive.Exclude, FindObjectsSortMode.None); } catch { }
        if (all == null) return;
        int len = all.Length;
        if (rendRaw == 0 && len > 0)
        {
            try { var o0 = all[0]; rendRaw = o0 != null && System.Runtime.InteropServices.Marshal.ReadIntPtr(all.Pointer, IntPtr.Size * 4) == o0.Pointer ? 1 : -1; } catch { rendRaw = -1; }
        }
        IntPtr base0 = all.Pointer;
        for (int i = 0; i < len; i++)
        {
            IntPtr ptr;
            if (rendRaw == 1) ptr = System.Runtime.InteropServices.Marshal.ReadIntPtr(base0, IntPtr.Size * 4 + i * IntPtr.Size);
            else { var oi = all[i]; ptr = oi != null ? oi.Pointer : IntPtr.Zero; }
            if (ptr == IntPtr.Zero || rendSkip.Contains(ptr) || rendOk.Contains(ptr)) continue;
            var o = new Object(ptr);
            var r = new Renderer(ptr);
            if (skinned && !rendBoxed.Contains(ptr)) BoxBySkin(ptr, r, map);
            if (!skinned && FarOutside(r, map)) { rendSkip.Add(ptr); continue; }
            if (r.lightProbeUsage != LightProbeUsage.Off) { rendOk.Add(ptr); continue; }
            // the map's own (lit by its baked light) and ours (each sets what it wants) are left alone
            bool skip = false;
            try { skip = r.transform.IsChildOf(map); } catch { skip = true; }
            if (!skip)
            {
                string sh = "";
                try { var mat = r.sharedMaterial; sh = mat != null && mat.shader != null ? mat.shader.name ?? "" : ""; } catch { }
                string nm = r.name ?? "";
                skip = sh.StartsWith("Hidden/CarlFlow") || nm.StartsWith("CarlFlow") || sh.Length == 0 || sh.StartsWith("Hidden/") || sh.Contains("Unlit") || sh.Contains("UI/");
                if (!skip)
                {
                    r.lightProbeUsage = LightProbeUsage.BlendProbes;
                    rendsMadeProbed++;
                    if (rendsLogged < 16 && Settings.DebugLog.Value)
                    {
                        rendsLogged++;
                        string path = nm;
                        try { var p = r.transform.parent; if (p != null) path = $"{p.name}/{nm}"; } catch { }
                        Plugin.L.LogInfo($"Sanguine: '{path}' ({sh}) took no light probes on the {nightFor?.Name}: made to (it drew in the night's flat ambient, near black beside his probe-lit skin)");
                    }
                    continue;
                }
            }
            rendSkip.Add(o.Pointer);
        }
    }

    // (183, capture 20261224-193812: a flat grey slab on the horizon seen from the summit, not on the map in the editor) something of the game's, or another mod's, that lies wholly outside the
    // map's ground: not drawn while one of our maps is up. Big things only, and never what belongs to a body or the player
    private static readonly List<Renderer> farHidden = new();
    private static int farLogs;
    private static bool FarOutside(Renderer r, Transform map)
    {
        try
        {
            if (r.forceRenderingOff || nightFor == null) return false;
            var bx = r.bounds; Vector3 c = (Vector3)bx.center, e = (Vector3)bx.extents;
            if (Math.Max(e.x, Math.Max(e.y, e.z)) < 2f) return false;
            float far = nightFor == Snow ? 95f : 60f;
            float dx = Math.Max(0f, MathF.Abs(c.x) - e.x), dz = c.z > 0f ? c.z - e.z : -(c.z + e.z), dy = Math.Max(0f, Math.Max(c.y - e.y - 70f, -(c.y + e.y) - 8f));
            if (nightFor == Snow && c.z > 0f) dz -= 130f;
            if (dx < far && dz < far && dy <= 0f) return false;
            if (r.transform.IsChildOf(map) || (r.name ?? "").StartsWith("CarlFlow")) return false;
            r.forceRenderingOff = true;
            farHidden.Add(r);
            if (farLogs++ < 12)
            {
                string path = r.name ?? "";
                for (var p = r.transform.parent; p != null && path.Length < 160; p = p.parent) path = $"{p.name}/{path}";
                Plugin.L.LogInfo($"Sanguine: '{path}' lies far outside {nightFor.Name} (middle {c.x:0} {c.y:0} {c.z:0}, half size {e.x:0} {e.y:0} {e.z:0}): not drawn while that map is up");
            }
            return true;
        }
        catch { return false; }
    }
    private static void FarBack()
    {
        foreach (var r in farHidden) try { if (r != null && !r.WasCollected) r.forceRenderingOff = false; } catch { }
        farHidden.Clear();
    }

    // (142) A body lying flat went black, and flickered as he was moved, mostly in the yard (owner, capture 20261222-000017: the
    // probes there read 0.045, fine). Unity reads a renderer's probe light at the middle of its box, and a skinned mesh's box is
    // kept in its root bone's space as the game set it up standing: turned flat, its middle can lie under the floor or off to a
    // side, outside the probes, where Unity extrapolates from the hull's edge (black). Its box worked out from his bones each frame
    // (updateWhenOffscreen) puts that middle where he is. Every skinned renderer of the game's on our maps, once.
    private static readonly HashSet<IntPtr> rendBoxed = new();
    private static int rendsBoxed, boxLogs;
    private static void BoxBySkin(IntPtr ptr, Renderer r, Transform map)
    {
        rendBoxed.Add(ptr);
        try
        {
            if (r.transform.IsChildOf(map)) return;
            string nm = r.name ?? "";
            if (nm.StartsWith("CarlFlow")) return;
            // (149: not the player's own: he stands, and other mods pose and hide him camera by camera)
            var up = r.transform;
            for (int k = 0; k < 4 && up != null; k++, up = up.parent) { string un = up.name ?? ""; if (un.StartsWith("Player") || un.StartsWith("CARL player model") || un.StartsWith("Silly Cat")) return; }
            var s = new SkinnedMeshRenderer(ptr);
            if (s.updateWhenOffscreen) return;
            Vector3 before = (Vector3)r.bounds.center, root = default;
            bool hasRoot = false;
            try { var rb = s.rootBone; if (rb != null) { root = (Vector3)rb.position; hasRoot = true; } } catch { }
            s.updateWhenOffscreen = true;
            rendsBoxed++;
            if (Settings.DebugLog.Value && boxLogs < 12)
            {
                boxLogs++;
                Vector3 after = (Vector3)r.bounds.center;
                string path = nm;
                try { var p = r.transform.parent; if (p != null) path = $"{p.name}/{nm}"; } catch { }
                Plugin.L.LogInfo($"Sanguine: '{path}' on the {nightFor?.Name}: its box's middle (where its light is read) was at {Fmt(before)}" +
                                 $"{(hasRoot ? $", {(before - root).magnitude * 100f:0} cm from its root bone" : "")}; worked out from its bones now: {Fmt(after)}");
            }
        }
        catch { }
    }
    private static string Fmt(Vector3 v) => $"({v.x:0.00}, {v.y:0.00}, {v.z:0.00})";
    private static string BoxOf(Renderer r)
    {
        try
        {
            var s = new SkinnedMeshRenderer(r.Pointer);
            if (r.GetIl2CppType().Name != "SkinnedMeshRenderer") return "";
            var rb = s.rootBone;
            return $", box middle (its light read there) {Fmt((Vector3)r.bounds.center)}{(rb != null ? $", root bone {Fmt((Vector3)rb.position)}" : "")}, boxed by its bones {s.updateWhenOffscreen}";
        }
        catch { return ""; }
    }
    internal static string BoxSay => $"skinned meshes boxed by their bones {rendsBoxed}";

    /// <summary>For F9's info.txt: every renderer of the game's within `reach` of `at` (not the map's), how it takes light.</summary>
    internal static string LightReport(Vector3 at, float reach)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"renderers within {reach:0.0} m that aren't the map's, how they take light (light probes now {probesHow}, night {(nightFor != null ? "on" : "off")}, ambient {RenderSettings.ambientLight}):");
        Transform map = null;
        try { var live = (nightFor ?? probesFor)?.Live; if (live != null && !live.WasCollected) map = live.transform; } catch { }
        int n = 0;
        foreach (var type in new[] { Il2CppType.Of<SkinnedMeshRenderer>(), Il2CppType.Of<MeshRenderer>() })
        {
            Il2CppReferenceArray<Object> all = null;
            try { all = Object.FindObjectsByType(type, FindObjectsInactive.Exclude, FindObjectsSortMode.None); } catch { }
            for (int i = 0; all != null && i < all.Length && n < 80; i++)
            {
                if (all[i] == null) continue;
                var r = new Renderer(all[i].Pointer);
                try
                {
                    if (map != null && r.transform.IsChildOf(map)) continue;
                    var b = r.bounds;
                    if (((Vector3)b.center - at).magnitude > reach + ((Vector3)b.extents).magnitude) continue;
                    string sh = "";
                    try { var mat = r.sharedMaterial; sh = mat != null && mat.shader != null ? mat.shader.name ?? "" : ""; } catch { }
                    string path = r.name ?? "";
                    try { var p = r.transform.parent; if (p != null) path = $"{p.name}/{path}"; } catch { }
                    sb.AppendLine($"  '{path}' ({sh}, queue {(r.sharedMaterial != null ? r.sharedMaterial.renderQueue : -1)}): drawn {r.enabled && !r.forceRenderingOff}, light probes {r.lightProbeUsage}, reflection probes {r.reflectionProbeUsage}, layer {r.gameObject.layer}{BoxOf(r)}");
                    n++;
                }
                catch { }
            }
        }
        return sb.ToString();
    }

    // (owner's easter egg, one on every map) A little Token (Femtanyl's character) hidden on the map: found = within 1.8 m, looked at.
    private static void LookForToken(OurMap m, List<Camera> cams)
    {
        var live = m.Live;
        if (live == null || live.WasCollected || live.Pointer == m.tokenSaidFor) return;
        var tk = live.transform.Find("Token");
        if (tk == null) return;
        Vector3 p = (Vector3)tk.position + new Vector3(0f, 0.18f, 0f);
        foreach (var c in cams)
        {
            if (c == null || !c.isActiveAndEnabled) continue;
            var ct = c.transform;
            Vector3 d = p - (Vector3)ct.position;
            float dm = d.magnitude;
            if (dm > 1.8f || dm < 1e-3f || Vector3.Dot(d / dm, (Vector3)ct.forward) < 0.85f) continue;
            m.tokenSaidFor = live.Pointer;
            m.TokensFound++;
            SanguineMenu.Note("You found Token!", 4f);
            Plugin.L.LogInfo($"Sanguine: Token found on the {m.Name}");
            return;
        }
    }

    // ---- (136) flickering fluorescent tubes: "Flicker N" fittings in the map (their "Tube on" renderer over grey dead tubes, their "Light")
    private sealed class Flicker { public Light L; public Renderer R; public float Base, NextAt, Until; public bool On = true, Dying; public int Left; }
    private static readonly List<Flicker> flickers = new();
    private static IntPtr flickerFor;
    private static int flickerN, flickerSwitches;
    private static readonly System.Random frng = new(7);

    /// <summary>Every frame: tubes on the current map of ours stutter on and off in bursts.</summary>
    // (154) something draws all the current (the subway's third rail through somebody): until then the tubes gutter together
    internal static float SurgeUntil = -1f;
    private static float surgeNext;
    private static bool surged;
    internal static void FlickerFrame()
    {
        var m = nightFor;
        if (m == null || m.Live == null || m.Live.WasCollected) { flickers.Clear(); flickerN = 0; return; }
        if (m.Live.Pointer != flickerFor) FindFlickers(m);
        if (flickers.Count == 0) return;
        float now = Time.time;
        if (now < SurgeUntil && SurgeUntil - now < 5f)
        {
            surged = true;
            if (now < surgeNext) return;
            surgeNext = now + 0.03f + 0.07f * (float)frng.NextDouble();
            bool lit = frng.NextDouble() < 0.4;
            foreach (var f in flickers)
            {
                if (f.L == null || f.L.WasCollected || f.On == lit) continue;
                f.On = lit;
                try { f.L.enabled = lit; } catch { }
                try { if (f.R != null) f.R.enabled = lit; } catch { }
            }
            return;
        }
        bool slow = m == Factory;
        if (surged) { surged = false; foreach (var f in flickers) { f.Left = 0; f.NextAt = now; } }
        foreach (var f in flickers)
        {
            if (f.L == null || f.L.WasCollected) continue;
            if (now < f.NextAt) continue;
            bool on;
            if (f.Left > 0)
            {
                // inside a burst: quick on / off
                f.Left--;
                on = !f.On;
                f.NextAt = now + (on ? 0.03f + 0.12f * (float)frng.NextDouble() : 0.02f + 0.09f * (float)frng.NextDouble());
                if (slow) f.NextAt = now + (on ? 0.25f + 0.7f * (float)frng.NextDouble() : 0.12f + 0.3f * (float)frng.NextDouble());
            }
            else
            {
                on = true;
                f.Left = 2 + frng.Next(f.Dying ? 14 : 7);
                f.NextAt = now + (f.Dying ? 0.4f + 2.5f * (float)frng.NextDouble() : 1.5f + 7f * (float)frng.NextDouble());
                if (f.Dying && frng.NextDouble() < 0.25) { on = false; f.NextAt = now + 0.8f + 2f * (float)frng.NextDouble(); }
                // (174, owner: "The flickering light on Night Shift flickers a bit too much, it should be slower") a dip or two, then steady for a good while
                if (slow) { f.Left = 2 * (1 + frng.Next(2)) - 1; f.NextAt = now + 7f + 12f * (float)frng.NextDouble(); }
            }
            if (on != f.On)
            {
                f.On = on;
                flickerSwitches++;
                try { f.L.enabled = on; } catch { }
                try { if (f.R != null) f.R.enabled = on; } catch { }
            }
        }
    }

    private static bool Under(Transform t, Transform root) { for (int i = 0; t != null && i < 12; i++, t = t.parent) if (t.Pointer == root.Pointer) return true; return false; }

    private static void FindFlickers(OurMap m)
    {
        flickers.Clear();
        flickerFor = m.Live.Pointer;
        var root = m.Live.transform;
        Il2CppReferenceArray<Object> lights = null, rends = null;
        try { lights = Object.FindObjectsByType(Il2CppType.Of<Light>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None); } catch { }
        try { rends = Object.FindObjectsByType(Il2CppType.Of<MeshRenderer>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None); } catch { }
        var byFitting = new Dictionary<IntPtr, Flicker>();
        if (lights != null)
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                var l = new Light(lights[i].Pointer);
                var par = l.transform.parent;
                if (par == null || !(par.name ?? "").StartsWith("Flicker ") || !Under(par, root)) continue;
                var f = new Flicker { L = l, Base = l.intensity, NextAt = Time.time + 2f * (float)frng.NextDouble() };
                byFitting[par.Pointer] = f;
                flickers.Add(f);
            }
        if (rends != null)
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] == null) continue;
                var r = new MeshRenderer(rends[i].Pointer);
                if ((r.name ?? "") != "Tube on") continue;
                var par = r.transform.parent;
                if (par != null && byFitting.TryGetValue(par.Pointer, out var f)) f.R = r;
            }
        // the last one dies more than it lives
        if (flickers.Count > 1) flickers[^1].Dying = true;
        flickerN = flickers.Count;
        if (flickers.Count > 0) Plugin.L.LogInfo($"Sanguine: the {m.Name}'s flickering tubes found: {flickers.Count} ({byFitting.Values.Count(f => f.R != null)} with their tubes)");
    }
}

/// <summary>The gas station as the hazards (FlowCore.Hazards.cs) and the menu hooks see it.</summary>
internal static class GasStationMap
{
    internal static GameObject Live => OurMaps.Gas.Live;
    internal static bool Ours => OurMaps.Gas.Ours;
    internal static void Register() => OurMaps.Register();
    internal static void Tick(List<Camera> cams) => OurMaps.Tick(cams);
    internal static string Status() => $"{OurMaps.Gas.Status()}; {OurMaps.Slaughter.Status()}; {OurMaps.Factory.Status()}; {OurMaps.Site.Status()}; {OurMaps.Subway.Status()}; {OurMaps.Morgue.Status()}; {OurMaps.Snow.Status()}";
}
