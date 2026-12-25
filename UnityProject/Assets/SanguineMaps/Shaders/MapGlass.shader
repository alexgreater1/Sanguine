// Sanguine's maps: window glass. Premultiplied, so the room's reflection (Fresnel) shows on it while what is behind shows
// through. A faint smudge texture breaks up the reflections.
Shader "Hidden/CarlFlow/MapGlass"
{
    Properties
    {
        _Color ("Tint (a = how much it shows itself)", Color) = (0.55, 0.65, 0.64, 0.08)
        _Smooth ("Smoothness", Range(0,1)) = 0.95
        _Smudge ("Smudges (R)", 2D) = "black" {}
        _SmudgeK ("Smudges", Range(0,1)) = 0.25
        _ProbeGain ("The reflection probes' own dimming taken back (see MapLit)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 300
        ZWrite Off
        Cull Off

        CGPROGRAM
        #pragma surface surf Pane alpha:premul nolightmap nodynlightmap nodirlightmap noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "UnityPBSLighting.cginc"

        fixed4 _Color;
        half _Smooth, _SmudgeK, _ProbeGain;

        inline half4 LightingPane(SurfaceOutputStandard s, float3 viewDir, UnityGI gi) { return LightingStandard(s, viewDir, gi); }
        inline void LightingPane_GI(SurfaceOutputStandard s, UnityGIInput data, inout UnityGI gi)
        {
            LightingStandard_GI(s, data, gi);
            gi.indirect.specular *= _ProbeGain;
        }
        sampler2D _Smudge;

        struct Input { float2 uv_Smudge; };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half s = tex2D(_Smudge, IN.uv_Smudge).r * _SmudgeK;
            o.Albedo = _Color.rgb;
            o.Alpha = saturate(_Color.a + s * 0.3);
            o.Smoothness = _Smooth - s * 0.5;
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack Off
}
