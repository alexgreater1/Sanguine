// Sanguine's maps: the game's own (Standard) lighting for its real-time lights, but the light that bounces round the place is
// baked in the editor into _MapLight (read by uv2, laid out by the map builder: the game can't set a renderer's lightmap), and
// replaces the flat ambient. _MapLightK 0 = nothing baked here (things that move): the scene's ambient as usual.
// Gamma colour space, as the game. Textures: albedo, normal (OpenGL), roughness (R), occlusion (R), emission.
// (161) ... and with a fog of the map's own: only outside "_FogMin.._FogMax" (the building), counted along the part of the line of sight that runs
// outside it: from a room one looks through clear air out into it, from the forecourt into bright rooms. Thicker near the ground, drifting, and it glows
// round up to 8 lamps. Unity's own fog (the game's bodies and blood) is set by the game side to match (OurMap.FogDensity / FogInside).
Shader "Hidden/CarlFlow/MapLitFog"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _RoughMap ("Roughness (R)", 2D) = "white" {}
        _Rough ("Roughness from the map: lerp(x, y, r)", Vector) = (0.5, 1, 0, 0)
        _Metallic ("Metallic", Range(0,1)) = 0
        _MetalMap ("Metallic (R) x _Metallic", 2D) = "white" {}
        _OpacityMap ("Opacity (R): cut below _Cutoff", 2D) = "white" {}
        _Cutoff ("Cut off", Range(0,1)) = 0
        _OccMap ("Occlusion (R)", 2D) = "white" {}
        _OccStrength ("Occlusion strength", Range(0,1)) = 1
        _EmissionMap ("Emission", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,0)
        _MapLight ("Baked light (uv2)", 2D) = "black" {}
        _MapLightK ("Baked light on", Float) = 0
        _MapBoost ("Baked light scale", Float) = 1
        _Ambient ("Light when nothing is baked", Color) = (0,0,0,0)
        _SunK ("The sun reaching it (148: drawn after 2500 it gets no shadow of Unity's: set by the game side)", Float) = 1
        _OffF ("Depth offset: factor", Float) = 0
        _OffU ("Depth offset: units", Float) = 0
        _Sink ("Pressed down along its normal (m; paint)", Float) = 0
        _ProbeGain ("The reflection probes' own dimming taken back (155: they are dim for bodies)", Float) = 1
        _VCol ("Points' colours on (177)", Float) = 0
        _Detail ("Uv of the detail maps: x scale, y on", Vector) = (1, 0, 0, 0)
        _FogCol ("Fog", Color) = (0.4,0.45,0.48,1)
        _FogUp ("Fog: looking up", Color) = (0.5,0.55,0.6,1)
        _FogMin ("The clear box: min; w fog per m", Vector) = (0,0,0,0)
        _FogMax ("The clear box: max; w more of it near the ground", Vector) = (0,0,0,0)
        _FogSun ("Towards the sun; w how much its fog takes the colour below", Vector) = (0,0,1,0)
        _FogSunC ("Fog towards the sun", Color) = (0.5,0.5,0.5,1)
        _FogG0 ("Lamp 0: place, size", Vector) = (0,-99,0,1)
        _FogC0 ("Lamp 0: glow", Vector) = (0,0,0,0)
        _FogG1 ("Lamp 1: place, size", Vector) = (0,-99,0,1)
        _FogC1 ("Lamp 1: glow", Vector) = (0,0,0,0)
        _FogG2 ("Lamp 2: place, size", Vector) = (0,-99,0,1)
        _FogC2 ("Lamp 2: glow", Vector) = (0,0,0,0)
        _FogG3 ("Lamp 3: place, size", Vector) = (0,-99,0,1)
        _FogC3 ("Lamp 3: glow", Vector) = (0,0,0,0)
        _FogG4 ("Lamp 4: place, size", Vector) = (0,-99,0,1)
        _FogC4 ("Lamp 4: glow", Vector) = (0,0,0,0)
        _FogG5 ("Lamp 5: place, size", Vector) = (0,-99,0,1)
        _FogC5 ("Lamp 5: glow", Vector) = (0,0,0,0)
        _FogG6 ("Lamp 6: place, size", Vector) = (0,-99,0,1)
        _FogC6 ("Lamp 6: glow", Vector) = (0,0,0,0)
        _FogG7 ("Lamp 7: place, size", Vector) = (0,-99,0,1)
        _FogC7 ("Lamp 7: glow", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        Offset [_OffF], [_OffU]

        CGPROGRAM
        #pragma surface surf MapStd vertex:vert finalcolor:MapFog nofog fullforwardshadows addshadow nolightmap nodynlightmap nodirlightmap noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "MapLitBody.cginc"
        #include "MapFog.cginc"
        ENDCG
    }
    FallBack Off
}
