// Sanguine's maps: the game's own (Standard) lighting for its real-time lights, but the light that bounces round the place is
// baked in the editor into _MapLight (read by uv2, laid out by the map builder: the game can't set a renderer's lightmap), and
// replaces the flat ambient. _MapLightK 0 = nothing baked here (things that move): the scene's ambient as usual.
// Gamma colour space, as the game. Textures: albedo, normal (OpenGL), roughness (R), occlusion (R), emission.
Shader "Hidden/CarlFlow/MapLit"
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
        _AmbSun ("The low sun on it, when nothing is baked (180)", Color) = (0,0,0,0)
        _AmbToSun ("Towards that sun", Vector) = (0,1,0,0)
        _SunK ("The sun reaching it (148: drawn after 2500 it gets no shadow of Unity's: set by the game side)", Float) = 1
        _OffF ("Depth offset: factor", Float) = 0
        _OffU ("Depth offset: units", Float) = 0
        _Sink ("Pressed down along its normal (m; paint)", Float) = 0
        _ProbeGain ("The reflection probes' own dimming taken back (155: they are dim for bodies)", Float) = 1
        _VCol ("Points' colours on (177)", Float) = 0
        _Detail ("Uv of the detail maps: x scale, y on", Vector) = (1, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        Offset [_OffF], [_OffU]

        CGPROGRAM
        #pragma surface surf MapStd vertex:vert fullforwardshadows addshadow nolightmap nodynlightmap nodirlightmap noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "MapLitBody.cginc"
        ENDCG
    }
    FallBack Off
}
