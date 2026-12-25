// (147) Sanguine's maps: open ground outdoors. As MapLit (the game's lighting, its bounced light baked into _MapLight), but three surfaces
// blended by the mesh's vertex colours: dirt (what is left), r = gravel, g = wet (dark, puddles where it is full), b = grass. The seams between
// them follow the textures' own light and dark, so stones stick out of the mud instead of fading. uv = metres; each texture has its own scale.
// Large soft patches of lighter and darker ground hide the textures' repeat.
Shader "Hidden/CarlFlow/MapGround"
{
    Properties
    {
        _Color ("Dirt tint", Color) = (1,1,1,1)
        _MainTex ("Dirt", 2D) = "white" {}
        _BumpMap ("Dirt normal", 2D) = "bump" {}
        _RoughMap ("Dirt roughness (R)", 2D) = "white" {}
        _Color2 ("Gravel tint", Color) = (1,1,1,1)
        _Main2 ("Gravel", 2D) = "white" {}
        _Bump2 ("Gravel normal", 2D) = "bump" {}
        _Color3 ("Grass tint", Color) = (1,1,1,1)
        _Main3 ("Grass", 2D) = "white" {}
        _Scales ("Repeats a metre: dirt, gravel, grass", Vector) = (0.4, 0.55, 0.8, 0)
        _MapLight ("Baked light (uv2)", 2D) = "black" {}
        _MapLightK ("Baked light on", Float) = 0
        _MapBoost ("Baked light scale", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf MapStd fullforwardshadows addshadow nolightmap nodynlightmap nodirlightmap noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"

        sampler2D _MainTex, _BumpMap, _RoughMap, _Main2, _Bump2, _Main3, _MapLight;
        fixed4 _Color, _Color2, _Color3;
        half4 _Scales;
        half _MapLightK, _MapBoost;

        struct Input
        {
            float2 uv_MainTex;
            float2 uv2_MapLight;
            float4 color : COLOR;
        };

        struct SurfaceOutputMap
        {
            fixed3 Albedo;
            float3 Normal;
            half3 Emission;
            half Metallic;
            half Smoothness;
            half Occlusion;
            fixed Alpha;
            half3 Baked;
            half BakedOn;
        };

        inline SurfaceOutputStandard Std(SurfaceOutputMap s)
        {
            SurfaceOutputStandard o;
            o.Albedo = s.Albedo; o.Normal = s.Normal; o.Emission = s.Emission; o.Metallic = s.Metallic;
            o.Smoothness = s.Smoothness; o.Occlusion = s.Occlusion; o.Alpha = s.Alpha;
            return o;
        }
        inline half4 LightingMapStd(SurfaceOutputMap s, float3 viewDir, UnityGI gi) { return LightingStandard(Std(s), viewDir, gi); }
        inline void LightingMapStd_GI(SurfaceOutputMap s, UnityGIInput data, inout UnityGI gi)
        {
            LightingStandard_GI(Std(s), data, gi);
            gi.indirect.diffuse = lerp(gi.indirect.diffuse, s.Baked, s.BakedOn);
            half lum = dot(s.Baked, half3(0.3, 0.59, 0.11));
            gi.indirect.specular *= lerp(1, saturate(0.15 + lum * 2.2), s.BakedOn);
        }

        float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
        float Noise(float2 p)
        {
            float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
        }

        void surf(Input IN, inout SurfaceOutputMap o)
        {
            float2 m = IN.uv_MainTex;                       // metres
            float2 u1 = m * _Scales.x, u2 = m * _Scales.y, u3 = m * _Scales.z;
            half3 dirt = tex2D(_MainTex, u1).rgb;
            // the same dirt again at another scale and turn, half and half: its repeat no longer shows
            half3 dirtB = tex2D(_MainTex, float2(u1.y, -u1.x) * 0.37 + 0.31).rgb;
            half big = Noise(m * 0.21) * 0.6 + Noise(m * 0.63 + 5.3) * 0.4;
            half3 a = lerp(dirt, dirtB, 0.45) * _Color.rgb;
            half3 b = tex2D(_Main2, u2).rgb * _Color2.rgb;
            half3 g = tex2D(_Main3, u3).rgb * _Color3.rgb;
            half la = dot(a, half3(0.3, 0.59, 0.11)), lb = dot(b, half3(0.3, 0.59, 0.11)), lg = dot(g, half3(0.3, 0.59, 0.11));
            half wb = saturate((IN.color.r * 1.35 - 0.5 + (lb - 0.25) * 1.6 + (big - 0.5) * 0.7) * 3.0 + 0.5) * step(0.02, IN.color.r);
            half wg = saturate((IN.color.b * 1.35 - 0.5 + (lg - 0.2) * 1.2 + (big - 0.5) * 0.6) * 3.5 + 0.5) * step(0.02, IN.color.b);
            half3 c = lerp(lerp(a, b, wb), g, wg);
            c *= lerp(0.84, 1.14, big);
            half3 na = UnpackNormal(tex2D(_BumpMap, u1)), nb = UnpackNormal(tex2D(_Bump2, u2));
            half3 n = normalize(lerp(na, nb, wb) * half3(1, 1, 1));
            half r = lerp(tex2D(_RoughMap, u1).r * 0.25 + 0.72, 0.9, max(wb, wg));
            // wet: darker and smoother; where it is wettest water stands in the low spots (its own flat, mirroring surface)
            half wet = saturate(IN.color.g * 1.5 + (big - 0.5) * 0.5) * step(0.01, IN.color.g);
            half lum = dot(c, half3(0.3, 0.59, 0.11));
            half pool = smoothstep(0.0, 0.16, IN.color.g * 1.3 - 0.62 - (lum - 0.3) * 0.7 + (big - 0.5) * 0.35);
            c *= lerp(1, 0.55, wet) * lerp(1, 0.85, pool);
            c = lerp(c, half3(0.27, 0.22, 0.165), pool * 0.7);
            r = lerp(lerp(r, 0.5, wet * 0.8), 0.05, pool);
            n = normalize(lerp(n, half3(0, 0, 1), saturate(pool * 0.97 + wet * 0.25)));
            o.Albedo = c;
            o.Alpha = 1;
            o.Normal = n;
            o.Smoothness = 1 - r;
            o.Metallic = 0;
            o.Occlusion = 1;
            o.Emission = 0;
            o.Baked = tex2D(_MapLight, IN.uv2_MapLight).rgb * _MapBoost;
            o.BakedOn = _MapLightK;
        }
        ENDCG
    }
    FallBack Off
}
